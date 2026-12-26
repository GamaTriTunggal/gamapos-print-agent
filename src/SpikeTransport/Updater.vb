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
            Console.WriteLine("Update: tidak bisa disiapkan: " & ex.Message)
        End Try
        Return _manager
    End Function

    Private Function ResolveSource() As IUpdateSource
        Dim url As String = Nothing
        Select Case ResolveUpdateUrlOverride(Environment.GetEnvironmentVariable(UpdateUrlVariable), url)
            Case UpdateUrlOverride.Accepted
                Console.WriteLine("Update: sumber pembaruan UJI " & url & " (" & UpdateUrlVariable & ") — bukan GitHub Releases")
                Return New SimpleWebSource(url)
            Case UpdateUrlOverride.Rejected
                ' Nilainya sengaja tidak ditulis ke log.
                Console.WriteLine("Update: " & UpdateUrlVariable & " DIABAIKAN — hanya http/https ke localhost, 127.0.0.1, atau [::1]. Memakai GitHub Releases.")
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
            If info Is Nothing Then   ' sudah versi terbaru
                _state = UpdateState.UpToDate
                Return Nothing
            End If

            Dim before As String = _pendingVersion
            Await mgr.DownloadUpdatesAsync(info)
            ' DA-04 (a): TIDAK memanggil WaitExitThenApplyUpdates / ApplyUpdatesAndRestart di sini.
            _pendingVersion = PendingVersionText(mgr.UpdatePendingRestart)
            If _pendingVersion = "" OrElse _pendingVersion = before Then Return Nothing
            Console.WriteLine("Update: " & _pendingVersion & " terunduh — menunggu saat aman untuk dipasang")
            Return "Update " & _pendingVersion & " siap — dipasang saat agent menganggur."
        Catch ex As Exception
            Console.WriteLine("Update check error: " & ex.Message)
            _state = UpdateState.CheckFailed
            Return Nothing
        Finally
            _downloading = False
        End Try
    End Function

    ' SATU-SATUNYA pintu pasang (DA-04). Mengumpulkan fakta, bertanya ke UpdateGate, dan hanya
    ' bila jawabannya Apply menyerahkan ke Velopack — proses ini lalu berakhir di dalam panggilan.
    Friend Function TryApplyWhenSafe(trigger As UpdateApplyTrigger) As UpdateApplyDecision
        Dim decision As UpdateApplyDecision = UpdateApplyDecision.NoPendingUpdate
        Try
            ' Agen kedua tidak menyentuh Velopack sama sekali.
            Dim mgr As UpdateManager = If(_isPrimaryInstance, Manager(), Nothing)
            Dim pending As VelopackAsset = If(mgr Is Nothing, Nothing, mgr.UpdatePendingRestart)
            _pendingVersion = PendingVersionText(pending)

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
                Console.WriteLine("Update: memasang " & _pendingVersion & " — agent dimulai ulang")
                mgr.ApplyUpdatesAndRestart(pending)
            End If
        Catch ex As Exception
            Console.WriteLine("Update apply error: " & ex.Message)
        End Try
        Return decision
    End Function

    ' Fakta saat ini → keputusan. Daftar proses hanya dibaca bila memang ada paket terunduh.
    Private Function GatherAndDecide(trigger As UpdateApplyTrigger, hasPending As Boolean,
                                     ByRef others As List(Of RunningProcess)) As UpdateApplyDecision
        Dim facts As New UpdateApplyFacts With {
            .Trigger = trigger,
            .IsPrimaryInstance = _isPrimaryInstance,
            .HasPendingUpdate = hasPending,
            .RestartedByUpdater = _restartedByUpdater,
            .DownloadInProgress = _downloading,
            .SetupRunning = PrinterSetup.IsRunning(),
            .IdleTime = Program.IdleTime()}
        others = New List(Of RunningProcess)()
        If hasPending Then
            Dim scan As InstallFolderScan = ScanOwnInstallFolder()
            facts.ProcessScanOk = scan.Ok
            facts.OtherProcessCount = scan.Others.Count
            others = scan.Others
        End If
        Return DecideUpdateApply(facts)
    End Function

    Private Function PendingVersionText(pending As VelopackAsset) As String
        If pending Is Nothing OrElse pending.Version Is Nothing Then Return ""
        Return pending.Version.ToString()
    End Function

    ' Proses yang hidup dari folder pemasangan Velopack (folder yang sama yang disapu Update.exe).
    ' Gagal membaca = Ok False → tidak memasang.
    Private Function ScanOwnInstallFolder() As InstallFolderScan
        Try
            Dim root As String = VelopackLocator.Current.RootAppDir
            If String.IsNullOrEmpty(root) Then Return New InstallFolderScan()
            Dim ownId As Integer
            Dim ownLaunched As String = ""
            Using own As Process = Process.GetCurrentProcess()
                ownId = own.Id
                Try
                    ' Cara yang sama dengan Velopack menentukan folder pemasangan (DefaultProcessImpl).
                    ownLaunched = Path.GetFullPath(own.MainModule.FileName)
                Catch
                End Try
            End Using
            Dim processes As List(Of RunningProcess) = InstallFolderProcesses.Snapshot()
            Dim ownListed As String = ""
            For Each p As RunningProcess In processes
                If p.ProcessId = ownId Then ownListed = p.ExePath
            Next
            Dim scanRoot As String = AlignInstallFolder(InstallFolderProcesses.NormalizePath(root),
                                                        InstallFolderProcesses.NormalizePath(ownLaunched), ownListed)
            Return ScanInstallFolder(processes, scanRoot, ownId)
        Catch ex As Exception
            Console.WriteLine("Update: daftar proses tidak terbaca: " & ex.Message)
            Return New InstallFolderScan()
        End Try
    End Function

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
            Console.WriteLine("Update: " & _pendingVersion & " terunduh, belum dipasang (" & trigger.ToString() & "): " & detail)
        End If
    End Sub

End Module
