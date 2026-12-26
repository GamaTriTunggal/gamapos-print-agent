' Pembaruan diri lewat Velopack (sumber = GitHub Releases publik). Diperiksa berkala dari TrayContext.
'
' Sejak DA-04 (papan gamapos-go-2 `board-desktop-app`): mengunduh dan memasang DIPISAH.
'   - CheckAndStageAsync hanya memeriksa + mengunduh. Tidak ada panggilan pasang di sana.
'   - TryApplyWhenSafe = SATU-SATUNYA pintu pasang. Syaratnya satu fungsi murni
'     (UpdateGate.DecideUpdateApply), ditanyakan saat agen pertama baru menyala dan tiap menit.
'   - Pasang otomatis bawaan Velopack saat program dinyalakan dimatikan di Program.Main
'     (SetAutoApplyOnStartup(False)).
'
' Fakta Velopack 1.2.0 yang dipegang (dibaca dari paket NuGet 1.2.0 dan sumbernya, tag 1.2.0):
'   - UpdateManager.UpdatePendingRestart membaca folder `packages` tiap dipanggil: paket penuh
'     terbaru yang versinya di atas versi terpasang, atau Nothing. Bukan ingatan program.
'   - ApplyUpdatesAndRestart = menjalankan `Update.exe apply --waitPid <proses ini>` lalu
'     mengakhiri proses ini. Update.exe mematikan semua proses dari folder pemasangan
'     (force_stop_package), mengganti folder `current`, lalu menyalakan program utama.
'   - WaitExitThenApplyUpdates TIDAK menunggu tanpa batas: sesudah 60 detik Update.exe lanjut
'     memasang walau proses ini masih hidup. Karena itu tidak dipanggil sesudah unduh.
'   - Update.exe menyalakan ulang agen dengan tanda VELOPACK_RESTART baik sesudah berhasil maupun
'     sesudah GAGAL memasang (apply.rs). Sesudah berhasil, versi paket = versi terpasang, jadi
'     UpdatePendingRestart kosong; tanda itu + paket yang masih menunggu = pemasangan gagal.
'   - CheckForUpdatesAsync mengembalikan Nothing bila versi tertinggi di sumber TIDAK di atas versi
'     terpasang, tanpa melihat folder `packages`. Paket terunduh yang rilisnya sudah ditarik tetap
'     dilaporkan UpdatePendingRestart; membuangnya adalah pekerjaan agen (DiscardPendingNotOffered).

Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Threading
Imports System.Threading.Tasks
Imports Velopack
Imports Velopack.Locators
Imports Velopack.Sources

Module Updater

    Private Const RepoUrl As String = "https://github.com/GamaTriTunggal/gamapos-print-agent"

    ' Agen yang dinyalakan lewat ikon dijalankan oleh berkas peluncur Velopack di folder pemasangan
    ' (rintisan exe → `Update.exe start` → exe agen; sumber 1.2.0: stub.rs, start_windows_impl.rs).
    ' Keduanya berakhir begitu agen dinyalakan, tetapi bisa masih hidup sepersekian detik saat syarat
    ' pasang ditanyakan. Saat baru menyala, "ada program lain" diperiksa ulang paling lama selama ini
    ' sebelum diputuskan; program yang benar-benar hidup (jendela) tetap hidup dan tetap menahan.
    Private Const StartupLauncherGraceMs As Integer = 3000
    Private Const StartupLauncherPollMs As Integer = 250

    ' Keadaan pemeriksaan terakhir untuk jendela Status (P-626). Ditulis/dibaca di thread UI.
    Private _state As UpdateState = UpdateState.NotChecked
    Private _checkedAt As DateTime? = Nothing

    ' Versi paket terunduh yang TERAKHIR TERBACA dari Velopack (TryApplyWhenSafe / sesudah unduh).
    ' Hanya untuk tampilan jendela Status; keputusan pasang selalu membaca ulang dari Velopack.
    Private _pendingVersion As String = ""

    Private _manager As UpdateManager = Nothing
    Private _managerFailed As Boolean = False
    Private _isPrimaryInstance As Boolean = False
    Private _restartedByUpdater As Boolean = False
    Private _downloading As Boolean = False
    Private _lastLoggedDecision As String = ""
    Private _lastScanError As String = ""
    Private _lastApplyError As String = ""
    Private _lastScanOk As Boolean = True

    ' Versi yang percobaan pasangnya gagal (dibaca saat agen baru menyala, UpdateGate.FailedApplyVersion).
    ' Selama proses ini hidup versi itu tidak dicoba lagi; ingatan ini sengaja TIDAK disimpan ke berkas,
    ' supaya percobaan berikutnya terjadi saat agen dinyalakan lagi.
    Private _failedApplyVersion As String = ""

    ' Versi terunduh yang pada pemeriksaan terakhir tidak ditawarkan sumber pembaruan dan berkasnya
    ' belum berhasil dibuang (DiscardPendingNotOffered).
    Private _withdrawnVersion As String = ""

    ' Semua baris log pembaruan lewat sini: jam + "Update: " (log agen sendiri tidak berjam per baris;
    ' bukti mesin uji DA-04 membaca jam keputusan dari sini).
    Friend Sub WriteLog(text As String)
        Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") & " Update: " & text)
    End Sub

    Friend Function CurrentState() As UpdateState
        If _pendingVersion <> "" Then Return UpdateState.Staged
        Return _state
    End Function

    Friend Function StagedVersion() As String
        Return _pendingVersion
    End Function

    Friend Function LastCheckedAt() As DateTime?
        Return _checkedAt
    End Function

    ' Dipanggil Program.Main sesudah kunci agen tunggal didapat. Agen kedua tidak pernah
    ' sampai ke sini, jadi tidak pernah memasang.
    Friend Sub MarkPrimaryInstance()
        _isPrimaryInstance = True
    End Sub

    ' Dipanggil kait OnRestarted Velopack: proses ini dinyalakan Update.exe sesudah memasang
    ' (atau sesudah gagal memasang — Update.exe menyalakan ulang di kedua keadaan).
    Friend Sub MarkRestartedByUpdater()
        _restartedByUpdater = True
    End Sub

    ' Satu UpdateManager untuk seluruh umur proses. Sumbernya ditentukan sekali (DA-08 b):
    ' GAMA_AGENT_UPDATE_URL bila alamatnya komputer ini sendiri, selain itu GitHub Releases.
    Private Function Manager() As UpdateManager
        If _manager IsNot Nothing OrElse _managerFailed Then Return _manager
        Try
            _manager = New UpdateManager(ResolveSource())
        Catch ex As Exception
            _managerFailed = True
            WriteLog("tidak bisa disiapkan: " & ex.Message)
        End Try
        Return _manager
    End Function

    Private Function ResolveSource() As IUpdateSource
        Dim url As String = Nothing
        Select Case ResolveUpdateUrlOverride(Environment.GetEnvironmentVariable(UpdateUrlVariable), url)
            Case UpdateUrlOverride.Accepted
                WriteLog("sumber pembaruan UJI " & url & " (" & UpdateUrlVariable & ") — bukan GitHub Releases")
                Return New SimpleWebSource(url)
            Case UpdateUrlOverride.Rejected
                ' Nilainya sengaja tidak ditulis ke log.
                WriteLog(UpdateUrlVariable & " DIABAIKAN — hanya http/https ke localhost, 127.0.0.1, atau [::1]. Memakai GitHub Releases.")
        End Select
        Return New GithubSource(RepoUrl, Nothing, False)
    End Function

    ' Periksa sumber pembaruan. Ada versi baru → UNDUH saja; pemasangannya menunggu
    ' TryApplyWhenSafe. Return pesan untuk balloon tray, atau Nothing.
    Public Async Function CheckAndStageAsync() As Task(Of String)
        If _downloading Then Return Nothing
        _downloading = True
        Try
            Dim mgr As UpdateManager = Manager()
            If mgr Is Nothing Then
                _state = UpdateState.CheckFailed
                Return Nothing
            End If

            ' Jalan dari bin/dev (bukan instalasi Velopack) → tak ada yang bisa di-update. Lewati.
            If Not mgr.IsInstalled Then
                _state = UpdateState.NotInstalled
                Return Nothing
            End If

            Dim info As UpdateInfo = Await mgr.CheckForUpdatesAsync()
            _checkedAt = DateTime.Now
            If info Is Nothing Then   ' sumber tidak menawarkan versi di atas versi terpasang
                _state = UpdateState.UpToDate
                DiscardPendingNotOffered(mgr)
                Return Nothing
            End If
            _withdrawnVersion = ""

            Dim before As String = _pendingVersion
            ' Bila versi yang ditawarkan berbeda dari paket yang sudah terunduh, Velopack mengunduh yang
            ' ditawarkan dan membuang paket lain dari folder `packages` (CleanPackagesExcept).
            Await mgr.DownloadUpdatesAsync(info)
            ' DA-04 (a): TIDAK ada panggilan pasang di sini. Pemasangan hanya lewat TryApplyWhenSafe.
            _pendingVersion = PendingVersionText(mgr.UpdatePendingRestart)
            If _pendingVersion = "" OrElse _pendingVersion = before Then Return Nothing
            WriteLog(_pendingVersion & " terunduh — menunggu saat aman untuk dipasang")
            Return "Update " & _pendingVersion & " siap — dipasang saat agent menganggur."
        Catch ex As Exception
            WriteLog("pemeriksaan gagal: " & ex.Message)
            _state = UpdateState.CheckFailed
            Return Nothing
        Finally
            _downloading = False
        End Try
    End Function

    ' Pemeriksaan ke sumber BERHASIL dan sumber tidak menawarkan versi di atas versi terpasang, padahal
    ' ada paket terunduh yang lebih baru: rilisnya sudah ditarik (ditandai pre-release lagi / dihapus),
    ' atau sumbernya berganti. Paket itu dibuang supaya tidak terpasang belakangan — sejak DA-04 jarak
    ' terunduh ke terpasang bisa berjam-jam. Bila berkasnya tidak bisa dibuang, versinya ditahan lewat
    ' syarat pasang (WithdrawnBySource) selama proses ini hidup. Pemeriksaan yang GAGAL (tanpa jaringan)
    ' tidak sampai ke sini. Bila rilisnya ditawarkan lagi, pemeriksaan berikutnya mengunduhnya ulang.
    ' Batasnya: agen yang dinyalakan lagi SEBELUM pemeriksaan berikutnya tetap memasang paket itu saat
    ' menyala (docs/RELEASE.md).
    Private Sub DiscardPendingNotOffered(mgr As UpdateManager)
        Try
            Dim pending As VelopackAsset = mgr.UpdatePendingRestart
            If pending Is Nothing Then
                _withdrawnVersion = ""
                Return
            End If
            Dim versionText As String = PendingVersionText(pending)
            _withdrawnVersion = versionText
            Dim removed As Boolean = False
            Try
                Dim folder As String = VelopackLocator.Current.PackagesDir
                Dim name As String = If(pending.FileName, "")
                ' Hanya berkas .nupkg bernama polos di dalam folder `packages`, cara yang sama dengan
                ' pembersihan Velopack sendiri saat program dinyalakan (VelopackApp.Run).
                If Not String.IsNullOrEmpty(folder) AndAlso name <> "" AndAlso name = Path.GetFileName(name) AndAlso
                   name.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase) Then
                    File.Delete(Path.Combine(folder, name))
                    removed = (mgr.UpdatePendingRestart Is Nothing)
                End If
            Catch ex As Exception
                WriteLog("paket " & versionText & " tidak bisa dibuang: " & ex.Message)
            End Try
            _pendingVersion = PendingVersionText(mgr.UpdatePendingRestart)
            If removed Then
                _withdrawnVersion = ""
                WriteLog(versionText & " tidak lagi ditawarkan sumber pembaruan — paket terunduh dibuang, tidak dipasang")
            Else
                WriteLog(versionText & " tidak lagi ditawarkan sumber pembaruan — tidak dipasang selama agen ini hidup")
            End If
        Catch ex As Exception
            WriteLog("pemeriksaan paket yang ditarik gagal: " & ex.Message)
        End Try
    End Sub

    ' SATU-SATUNYA pintu pasang (DA-04). Mengumpulkan fakta, bertanya ke UpdateGate, dan hanya
    ' bila jawabannya Apply menyerahkan ke Velopack — proses ini lalu berakhir di dalam panggilan.
    Friend Function TryApplyWhenSafe(trigger As UpdateApplyTrigger) As UpdateApplyDecision
        Dim decision As UpdateApplyDecision = UpdateApplyDecision.NoPendingUpdate
        Try
            ' Agen kedua tidak menyentuh Velopack sama sekali.
            Dim mgr As UpdateManager = If(_isPrimaryInstance, Manager(), Nothing)
            Dim pending As VelopackAsset = If(mgr Is Nothing, Nothing, mgr.UpdatePendingRestart)
            _pendingVersion = PendingVersionText(pending)

            ' Dinyalakan ulang Velopack padahal paketnya masih menunggu = pemasangan versi itu gagal.
            Dim failed As String = FailedApplyVersion(trigger, _restartedByUpdater, _pendingVersion)
            If failed <> "" AndAlso failed <> _failedApplyVersion Then
                _failedApplyVersion = failed
                WriteLog("pemasangan " & failed & " GAGAL (catatan Velopack: %LOCALAPPDATA%\velopack) — dicoba lagi saat agen dinyalakan berikutnya")
            End If

            Dim others As New List(Of RunningProcess)()
            decision = GatherAndDecide(trigger, pending IsNot Nothing, others)
            If trigger = UpdateApplyTrigger.Startup Then
                Dim waitedMs As Integer = 0
                While decision = UpdateApplyDecision.OtherProcessRunning AndAlso waitedMs < StartupLauncherGraceMs
                    Thread.Sleep(StartupLauncherPollMs)
                    waitedMs += StartupLauncherPollMs
                    decision = GatherAndDecide(trigger, True, others)
                End While
            End If

            LogDecision(trigger, decision, others)
            If decision = UpdateApplyDecision.Apply Then
                If Not _lastScanOk Then
                    WriteLog("daftar proses tidak terbaca saat agen baru menyala — dipasang tanpa pemeriksaan program lain")
                End If
                WriteLog("memasang " & _pendingVersion & " (" & trigger.ToString() & ") — agent dimulai ulang")
                mgr.ApplyUpdatesAndRestart(pending)
            End If
            _lastApplyError = ""
        Catch ex As Exception
            ' Hanya saat teksnya berubah: galat yang menetap tidak ditulis tiap menit.
            If ex.Message <> _lastApplyError Then
                _lastApplyError = ex.Message
                WriteLog("pemasangan tidak bisa dimulai: " & ex.Message)
            End If
        End Try
        Return decision
    End Function

    ' Fakta saat ini → keputusan. Daftar proses Windows hanya dibaca bila semua syarat lain sudah
    ' terpenuhi (UpdateGate.NeedsProcessScan), bukan tiap menit selama ada paket terunduh.
    Private Function GatherAndDecide(trigger As UpdateApplyTrigger, hasPending As Boolean,
                                     ByRef others As List(Of RunningProcess)) As UpdateApplyDecision
        Dim facts As New UpdateApplyFacts With {
            .Trigger = trigger,
            .IsPrimaryInstance = _isPrimaryInstance,
            .HasPendingUpdate = hasPending,
            .RestartedByUpdater = _restartedByUpdater,
            .LastApplyFailed = IsHeldVersion(_failedApplyVersion, _pendingVersion),
            .WithdrawnBySource = IsHeldVersion(_withdrawnVersion, _pendingVersion),
            .DownloadInProgress = _downloading,
            .SetupRunning = PrinterSetup.IsRunning(),
            .IdleTime = Program.IdleTime(),
            .ProcessScanOk = True,
            .OtherProcessCount = 0}
        others = New List(Of RunningProcess)()
        _lastScanOk = True
        If Not NeedsProcessScan(facts) Then Return DecideUpdateApply(facts)
        Dim scan As InstallFolderScan = ScanOwnInstallFolder()
        _lastScanOk = scan.Ok
        others = scan.Others
        Return DecideUpdateApply(facts.WithScan(scan.Ok, scan.Others.Count))
    End Function

    Private Function PendingVersionText(pending As VelopackAsset) As String
        If pending Is Nothing OrElse pending.Version Is Nothing Then Return ""
        Return pending.Version.ToString()
    End Function

    ' Proses yang hidup dari folder pemasangan Velopack (folder yang sama yang disapu Update.exe).
    ' Gagal membaca = Ok False: pemeriksaan berkala tidak memasang (UpdateGate.DecideUpdateApply).
    Private Function ScanOwnInstallFolder() As InstallFolderScan
        Try
            Dim scan As InstallFolderScan = InstallFolderProcesses.ScanFolder(VelopackLocator.Current.RootAppDir)
            If scan.Ok Then
                _lastScanError = ""
            Else
                ' Tanpa jalur pengguna: hanya apakah agen menemukan dirinya di daftar.
                LogScanError("agen tidak mengenali dirinya di daftar proses (" & scan.ProcessCount.ToString() & " proses terbaca, " &
                             If(scan.OwnPathRead, "jalur sendiri di luar folder pemasangan", "jalur sendiri tidak terbaca") & ")")
            End If
            Return scan
        Catch ex As Exception
            LogScanError("daftar proses tidak terbaca: " & ex.Message)
            Return New InstallFolderScan()
        End Try
    End Function

    ' Galat daftar proses ditulis hanya saat teksnya berubah, bukan tiap menit.
    Private Sub LogScanError(text As String)
        If text = _lastScanError Then Return
        _lastScanError = text
        WriteLog(text)
    End Sub

    ' Satu baris log tiap kali alasannya BERUBAH (bukan tiap menit). Hanya nama berkas exe yang
    ' dicatat, tanpa jalur pengguna.
    Private Sub LogDecision(trigger As UpdateApplyTrigger, decision As UpdateApplyDecision, others As List(Of RunningProcess))
        If decision = UpdateApplyDecision.NoPendingUpdate OrElse decision = UpdateApplyDecision.NotPrimaryInstance Then
            _lastLoggedDecision = ""
            Return
        End If
        Dim names As New List(Of String)()
        For Each p As RunningProcess In others
            Dim name As String = ""
            Try
                name = Path.GetFileName(p.ExePath)
            Catch
            End Try
            If name <> "" AndAlso Not names.Contains(name) Then names.Add(name)
        Next
        Dim detail As String = decision.ToString() & If(names.Count > 0, " — " & String.Join(", ", names), "")
        Dim text As String = _pendingVersion & " " & detail
        If text = _lastLoggedDecision Then Return
        _lastLoggedDecision = text
        If decision <> UpdateApplyDecision.Apply Then
            WriteLog(_pendingVersion & " terunduh, belum dipasang (" & trigger.ToString() & "): " & detail)
        End If
    End Sub

End Module
