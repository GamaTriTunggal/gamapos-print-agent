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
'     sesudah GAGAL memasang, dan juga bila paketnya tidak ditemukan (apply.rs, tiga cabang
'     start_package). Argumen `restartArgs` diteruskan apa adanya di ketiganya (sesudah "--" di baris
'     perintah Update.exe; pemecah argumen update.rs tidak menyentuh apa pun sesudah "--").
'   - Pada tiga jenis kegagalan Update.exe MENGHAPUS paketnya sendiri sebelum menyalakan ulang agen
'     (apply_windows_impl.rs: paket tidak terbuka, manifest tidak terbaca, gagal mengekstrak). Maka
'     "paket masih menunggu" bukan tanda gagal yang cukup: agen menitipkan versi yang dicoba lewat
'     `restartArgs` dan membandingkannya dengan versi terpasang saat menyala (UpdateGate.FailedApplyVersion).
'   - Yang TIDAK tertutup (sudah begitu sejak 1.5.1): bila Update.exe gagal sebelum sampai ke langkah
'     pasang, atau gagal menyalakan exe agen, agen tidak dinyalakan ulang sama sekali (docs/RELEASE.md).
'   - CheckForUpdatesAsync mengembalikan Nothing bila versi tertinggi di sumber TIDAK di atas versi
'     terpasang, tanpa melihat folder `packages`. Paket terunduh yang rilisnya sudah ditarik tetap
'     dilaporkan UpdatePendingRestart; membuangnya adalah pekerjaan agen (DiscardWithdrawnPackages).
'   - DownloadUpdatesAsync langsung kembali bila berkas paket bernama sama SUDAH ADA di `packages`, tanpa
'     memeriksa isinya; UpdatePendingRestart melewati berkas yang tidak bisa dibuka. Berkas yang rusak
'     (listrik padam sesaat sesudah unduhan selesai) karena itu diperiksa dan dibuang agen sebelum unduhan
'     (P-1208, DiscardUnusableExistingPackage).
'   - Paket yang dirakit dari paket delta (Update.exe patch) tidak sama byte demi byte dengan paket penuh di
'     sumber, dan Velopack tidak mencocokkan sidiknya. Karena itu berkas yang terbaca tidak dicocokkan sidiknya.
'   - Isi paket dibaca tanpa batas waktu; sambungan yang putus diam-diam menahan unduhan dan kunci folder
'     `packages` sampai agen dimatikan. Agen memberi Velopack pengunduh yang mengakhiri unduhan sesudah
'     lima menit tanpa data (P-1209, StallAwareDownloader).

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
    Private _lastApplyAnnouncement As String = ""
    Private _lastSkippedDownload As String = ""
    Private _lastShadowedDownload As String = ""
    Private _lastScanOk As Boolean = True

    ' Versi yang dititipkan proses sebelumnya lewat baris perintah saat ia menyerahkan pemasangan ke
    ' Velopack (UpdateGate.ParseAttemptedVersion). "" bila agen dinyalakan dengan cara lain.
    Private _attemptedVersion As String = ""

    ' Versi yang percobaan pasangnya gagal (ditetapkan saat agen baru menyala, UpdateGate.FailedApplyVersion).
    ' Selama proses ini hidup versi itu tidak diunduh dan tidak dipasang lagi; ingatan ini sengaja TIDAK
    ' disimpan ke berkas, supaya percobaan berikutnya terjadi saat agen dinyalakan lagi.
    Private _failedApplyVersion As String = ""

    ' Paling banyak sekian paket dibuang dalam satu pemeriksaan (DiscardWithdrawnPackages).
    Private Const MaxDiscardRounds As Integer = 8

    ' Versi terunduh yang pada pemeriksaan terakhir tidak ditawarkan sumber pembaruan dan berkasnya
    ' belum berhasil dibuang (DiscardWithdrawnPackages).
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

    ' Dipanggil Program.Main (agen pertama saja) dengan Environment.GetCommandLineArgs. Satu-satunya
    ' argumen yang dibaca agen: versi yang dititipkan proses sebelumnya saat memasang. Argumen lain,
    ' dan tidak adanya argumen (ikon, masuk Windows), tidak mengubah apa pun.
    Friend Sub NoteCommandLine(commandLineArgs As String())
        Try
            _attemptedVersion = ParseAttemptedVersion(commandLineArgs)
        Catch
            _attemptedVersion = ""
        End Try
    End Sub

    ' Galat untuk log: jenis + kode, teksnya hanya bila tidak memuat jalur berkas (UpdateGate.DescribeError).
    Private Function ErrorText(ex As Exception) As String
        Return DescribeError(ex.GetType().Name, ex.HResult, ex.Message)
    End Function

    ' Satu UpdateManager untuk seluruh umur proses. Sumbernya ditentukan sekali (DA-08 b):
    ' GAMA_AGENT_UPDATE_URL bila alamatnya komputer ini sendiri, selain itu GitHub Releases.
    Private Function Manager() As UpdateManager
        If _manager IsNot Nothing OrElse _managerFailed Then Return _manager
        Try
            _manager = New UpdateManager(ResolveSource())
        Catch ex As Exception
            _managerFailed = True
            WriteLog("tidak bisa disiapkan: " & ErrorText(ex))
        End Try
        Return _manager
    End Function

    Private Function ResolveSource() As IUpdateSource
        Dim url As String = Nothing
        Select Case ResolveUpdateUrlOverride(Environment.GetEnvironmentVariable(UpdateUrlVariable), url)
            Case UpdateUrlOverride.Accepted
                WriteLog("sumber pembaruan UJI " & url & " (" & UpdateUrlVariable & ") — bukan GitHub Releases")
                Return New SimpleWebSource(url, New StallAwareDownloader())
            Case UpdateUrlOverride.Rejected
                ' Nilainya sengaja tidak ditulis ke log.
                WriteLog(UpdateUrlVariable & " DIABAIKAN — hanya http/https ke localhost, 127.0.0.1, atau [::1]. Memakai GitHub Releases.")
        End Select
        Return New GithubSource(RepoUrl, Nothing, False, New StallAwareDownloader())
    End Function

    ' Periksa sumber pembaruan. Ada versi baru → UNDUH saja; pemasangannya menunggu
    ' TryApplyWhenSafe. Return pesan untuk balloon tray, atau Nothing.
    Public Async Function CheckAndStageAsync() As Task(Of String)
        If _downloading Then Return Nothing
        _downloading = True
        Dim offered As String = ""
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
            offered = OfferedVersionText(info)   ' "" = sumber tidak menawarkan versi di atas versi terpasang
            ' Sebelum unduhan, supaya paket versi lain tidak tersisa bila unduhannya gagal (P-1217).
            If info Is Nothing OrElse offered <> "" Then DiscardWithdrawnPackages(mgr, offered)
            If info Is Nothing Then
                _state = UpdateState.UpToDate
                Return Nothing
            End If

            ' Versi yang pemasangannya gagal di proses ini tidak diunduh lagi: Velopack mungkin sudah
            ' menghapus paketnya, dan unduhan ulang hanya berujung pada percobaan pasang yang sama.
            If Not ShouldDownloadOffered(offered, _failedApplyVersion) Then
                _pendingVersion = PendingVersionText(mgr.UpdatePendingRestart)
                ' Tidak ada teks jendela Status untuk keadaan ini; yang paling dekat: "dicoba lagi otomatis".
                _state = UpdateState.CheckFailed
                If offered <> _lastSkippedDownload Then
                    _lastSkippedDownload = offered
                    WriteLog(offered & " ditawarkan sumber pembaruan tetapi pemasangannya gagal di agen ini — tidak diunduh lagi sampai agen dinyalakan berikutnya")
                End If
                Return Nothing
            End If

            Dim before As String = _pendingVersion
            ' Sesudah unduhan selesai Velopack juga membuang paket lain dari folder `packages`
            ' (CleanPackagesExcept).
            ' P-1208: berkas paket versi ini yang sudah ada tetapi rusak dibuang dulu; kalau tidak,
            ' Velopack melewati unduhan dan versi ini tidak pernah terpasang.
            Await DiscardUnusableExistingPackage(mgr, info, offered)
            Await mgr.DownloadUpdatesAsync(info)
            ' DA-04 (a): TIDAK ada panggilan pasang di sini. Pemasangan hanya lewat TryApplyWhenSafe.
            _pendingVersion = PendingVersionText(mgr.UpdatePendingRestart)
            If offered <> "" AndAlso Not IsReadableAsOffered(_pendingVersion, offered) Then
                ' Unduhan kembali tanpa galat tetapi Velopack tidak melaporkan paket versi itu. Berkasnya
                ' diperiksa dengan aturan yang sama (P-1208): tidak terbukti utuh = dibuang supaya pemeriksaan
                ' berikutnya mengunduh lagi; utuh (Velopack sedang melaporkan paket lain) = dibiarkan.
                Await DiscardUnreadableDownload(info, offered)
                _state = UpdateState.CheckFailed
                Return Nothing
            End If
            If _pendingVersion = "" OrElse _pendingVersion = before Then Return Nothing
            WriteLog(_pendingVersion & " terunduh — menunggu saat aman untuk dipasang")
            Return "Update " & _pendingVersion & " siap — dipasang sesudah GamaPOS ditutup."
        Catch ex As DownloadStalledException
            ' P-1209: sambungan berhenti mengirim. Unduhan sudah diakhiri dan kunci folder `packages` lepas;
            ' pemeriksaan berikutnya mengunduh dari awal.
            WriteLog("unduhan " & If(offered = "", "paket", offered) & " berhenti: " & ex.Message & " (" &
                     ex.BytesReceived.ToString() & " byte diterima) — dicoba lagi pada pemeriksaan berikutnya")
            _state = UpdateState.CheckFailed
            Return Nothing
        Catch ex As Exception
            WriteLog("pemeriksaan gagal: " & ErrorText(ex))
            _state = UpdateState.CheckFailed
            Return Nothing
        Finally
            _downloading = False
        End Try
    End Function

    ' Jalur berkas paket satu rilis di folder `packages`, atau "" bila namanya bukan nama berkas .nupkg polos
    ' (aturan yang sama dengan TryDeletePackage). `plainName` diisi nama berkasnya untuk log.
    Private Function LocalPackagePath(asset As VelopackAsset, ByRef plainName As String) As String
        plainName = ""
        If asset Is Nothing Then Return ""
        Dim folder As String = VelopackLocator.Current.PackagesDir
        Dim name As String = If(asset.FileName, "")
        If String.IsNullOrEmpty(folder) OrElse name = "" OrElse name <> Path.GetFileName(name) OrElse
           name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 OrElse
           Not name.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase) Then Return ""
        plainName = name
        Return Path.Combine(folder, name)
    End Function

    ' P-1208. Berkas paket versi yang ditawarkan SUDAH ADA di `packages` tetapi Velopack tidak membacanya
    ' sebagai versi itu, dan ukuran atau sidiknya tidak cocok dengan sumber pembaruan
    ' (DownloadGuard.ExistingPackageUsable) = dibuang, lalu unduhan yang menyusul benar-benar mengunduh.
    ' Berkas yang tidak bisa diperiksa atau dibuang dibiarkan dan dicatat.
    Private Async Function DiscardUnusableExistingPackage(mgr As UpdateManager, info As UpdateInfo, offered As String) As Task
        Dim plainName As String = ""
        Try
            Dim asset As VelopackAsset = info.TargetFullRelease
            Dim filePath As String = LocalPackagePath(asset, plainName)
            If filePath = "" OrElse Not File.Exists(filePath) Then Return
            ' JANGAN diganti False: paket yang dirakit dari paket delta sah tetapi sidiknya tidak sama dengan
            ' sumber, dan akan dibuang di tiap pemeriksaan. Aturannya dikunci uji (DownloadGuardTests); baris
            ' penyambung ini tidak terjangkau uji karena Updater.vb tidak ikut proyek uji.
            Dim readable As Boolean = IsReadableAsOffered(PendingVersionText(mgr.UpdatePendingRestart), offered)
            ' Sidik hanya dihitung bila Velopack tidak membaca berkas itu (bukan tiap pemeriksaan 6 jam).
            Dim digests As FileDigests = Nothing
            If Not readable Then digests = Await Task.Run(Function() ReadFileDigests(filePath))
            If ExistingPackageUsable(readable, digests, asset.Size, asset.SHA256, asset.SHA1) Then Return
            File.Delete(filePath)
            WriteLog("paket " & offered & " yang sudah ada di komputer ini tidak terbaca — dibuang, diunduh lagi")
        Catch ex As Exception
            WriteLog("paket " & offered & " yang sudah ada tidak bisa diperiksa: " & ErrorText(ex) & If(plainName = "", "", " (" & plainName & ")"))
        End Try
    End Function

    ' P-1208. Unduhan selesai tanpa galat tetapi Velopack tidak melaporkan paket versi itu. Berkas yang
    ' ukuran dan sidiknya cocok dengan sumber dibiarkan: ia utuh, dan Velopack sedang melaporkan paket lain
    ' yang lebih tinggi di folder yang sama (ditulis sekali per versi). Selain itu berkasnya dibuang.
    Private Async Function DiscardUnreadableDownload(info As UpdateInfo, offered As String) As Task
        Dim plainName As String = ""
        Try
            Dim asset As VelopackAsset = info.TargetFullRelease
            Dim filePath As String = LocalPackagePath(asset, plainName)
            If filePath <> "" AndAlso File.Exists(filePath) Then
                Dim digests As FileDigests = Await Task.Run(Function() ReadFileDigests(filePath))
                If ExistingPackageUsable(False, digests, asset.Size, asset.SHA256, asset.SHA1) Then
                    Dim note As String = offered & "/" & _pendingVersion
                    If note <> _lastShadowedDownload Then
                        _lastShadowedDownload = note
                        WriteLog("paket " & offered & " utuh, tetapi paket terunduh lain" & If(_pendingVersion = "", "", " (" & _pendingVersion & ")") &
                                 " yang dilaporkan menunggu — dibiarkan")
                    End If
                    Return
                End If
                File.Delete(filePath)
            End If
            WriteLog("paket " & offered & " selesai diunduh tetapi tidak terbaca — berkasnya dibuang, diunduh lagi pada pemeriksaan berikutnya")
        Catch ex As Exception
            WriteLog("paket " & offered & " tidak terbaca dan tidak bisa dibuang: " & ErrorText(ex) & If(plainName = "", "", " (" & plainName & ")"))
        End Try
    End Function

    ' Pemeriksaan ke sumber BERHASIL, dan paket terunduh yang menunggu bukan versi yang ditawarkan sumber
    ' (`offered`; "" = sumber tidak menawarkan apa pun di atas versi terpasang): rilisnya sudah ditarik
    ' (ditandai pre-release lagi / dihapus), digantikan versi lain, atau sumbernya berganti
    ' (UpdateGate.IsWithdrawnPackage, P-1217). Paket itu dibuang supaya tidak terpasang belakangan — sejak DA-04 jarak
    ' terunduh ke terpasang bisa berjam-jam. Bila berkasnya tidak bisa dibuang, versinya ditahan lewat
    ' syarat pasang (WithdrawnBySource) selama proses ini hidup. Pemeriksaan yang GAGAL (tanpa jaringan)
    ' tidak sampai ke sini. Bila rilisnya ditawarkan lagi, pemeriksaan berikutnya mengunduhnya ulang.
    ' Batasnya: agen yang dinyalakan lagi SEBELUM pemeriksaan berikutnya tetap memasang paket itu saat
    ' menyala (docs/RELEASE.md).
    Private Sub DiscardWithdrawnPackages(mgr As UpdateManager, offered As String)
        Try
            ' Diulang selama Velopack masih melihat paket yang ditarik: bila `packages` berisi
            ' lebih dari satu (pembersihan Velopack pernah gagal), membuang yang tertinggi saja membuat
            ' yang di bawahnya menjadi "paket menunggu" dan terpasang.
            Dim discarded As New List(Of String)()
            For attempt As Integer = 1 To MaxDiscardRounds
                Dim pending As VelopackAsset = mgr.UpdatePendingRestart
                Dim versionText As String = PendingVersionText(pending)
                If Not IsWithdrawnPackage(versionText, offered) Then Exit For
                ' Ditahan dulu; dilepas di bawah hanya bila berkasnya terbukti terbuang.
                _withdrawnVersion = versionText
                If Not TryDeletePackage(mgr, pending, versionText) Then Exit For
                discarded.Add(versionText)
            Next
            ' Paket yang ditarik dan masih menunggu sesudah ini ditahan lewat syarat pasang.
            _pendingVersion = PendingVersionText(mgr.UpdatePendingRestart)
            _withdrawnVersion = If(IsWithdrawnPackage(_pendingVersion, offered), _pendingVersion, "")
            If discarded.Count > 0 Then
                WriteLog(String.Join(", ", discarded) & " tidak lagi ditawarkan sumber pembaruan — paket terunduh dibuang, tidak dipasang")
            End If
            If _withdrawnVersion <> "" Then
                WriteLog(_withdrawnVersion & " tidak lagi ditawarkan sumber pembaruan — tidak dipasang selama agen ini hidup")
            End If
        Catch ex As Exception
            WriteLog("pemeriksaan paket yang ditarik gagal: " & ErrorText(ex))
        End Try
    End Sub

    ' Membuang satu berkas paket dari folder `packages`. True hanya bila sesudahnya Velopack tidak lagi
    ' melaporkan berkas itu sebagai paket menunggu.
    Private Function TryDeletePackage(mgr As UpdateManager, pending As VelopackAsset, versionText As String) As Boolean
        Dim plainName As String = ""
        Try
            Dim folder As String = VelopackLocator.Current.PackagesDir
            Dim name As String = If(pending.FileName, "")
            ' Hanya berkas .nupkg bernama polos di dalam folder `packages`, cara yang sama dengan
            ' pembersihan Velopack sendiri saat program dinyalakan (VelopackApp.Run).
            If String.IsNullOrEmpty(folder) OrElse name = "" OrElse name <> Path.GetFileName(name) OrElse
               Not name.EndsWith(".nupkg", StringComparison.OrdinalIgnoreCase) Then Return False
            plainName = name
            File.Delete(Path.Combine(folder, name))
            Dim remaining As VelopackAsset = mgr.UpdatePendingRestart
            Return remaining Is Nothing OrElse Not String.Equals(If(remaining.FileName, ""), name, StringComparison.OrdinalIgnoreCase)
        Catch ex As Exception
            ' Nama berkas tanpa folder; teks galat Windows (berisi jalur profil pengguna) tidak ditulis.
            WriteLog("paket " & versionText & " tidak bisa dibuang: " & ErrorText(ex) & If(plainName = "", "", " (" & plainName & ")"))
            Return False
        End Try
    End Function

    ' SATU-SATUNYA pintu pasang (DA-04). Mengumpulkan fakta, bertanya ke UpdateGate, dan hanya
    ' bila jawabannya Apply menyerahkan ke Velopack — proses ini lalu berakhir di dalam panggilan.
    '
    ' `request` = kapan ditanyakan. Pemeriksaan berkala memakai UpdateApplyRequest.Periodic. Permintaan
    ' saat menyala hanya bisa dibuat UpdateApplyRequest.RunPrimaryStartup, yang lebih dulu menyalakan
    ' jendela GamaPOS dan membawa hasilnya di permintaan itu (DA-11): agen yang baru menyalakan jendela
    ' tidak memasang pada nyala itu, tidak membaca daftar proses, dan tidak menunggu 3 detik sebelum
    ' siap mencetak. Pemicu dan tanda jendela tidak ditulis di berkas ini (UpdateApplyRequest.NewFacts).
    Friend Function TryApplyWhenSafe(request As UpdateApplyRequest) As UpdateApplyDecision
        Dim decision As UpdateApplyDecision = UpdateApplyDecision.NoPendingUpdate
        Try
            ' Tanpa permintaan = pemeriksaan berkala (syaratnya lebih ketat daripada saat menyala).
            If request Is Nothing Then request = UpdateApplyRequest.Periodic
            Dim trigger As UpdateApplyTrigger = request.Trigger
            ' Agen kedua tidak menyentuh Velopack sama sekali.
            Dim mgr As UpdateManager = If(_isPrimaryInstance, Manager(), Nothing)

            ' Dinyalakan ulang Velopack dengan versi terpasang yang BUKAN versi yang dicoba = pemasangan
            ' versi itu gagal, walau paketnya sudah dihapus Velopack. Ditetapkan SEBELUM folder `packages`
            ' dibaca, supaya bacaan yang gagal tidak menghilangkan tanda ini.
            Dim installed As String = If(trigger = UpdateApplyTrigger.Startup, InstalledVersionText(mgr), "")
            NoteFailedApply(FailedApplyVersion(trigger, _restartedByUpdater, _attemptedVersion, installed, ""), installed)

            Dim pending As VelopackAsset = If(mgr Is Nothing, Nothing, mgr.UpdatePendingRestart)
            _pendingVersion = PendingVersionText(pending)

            ' Tanpa versi titipan (dinyalakan ulang oleh agen lama): paket yang masih menunggu = gagal.
            NoteFailedApply(FailedApplyVersion(trigger, _restartedByUpdater, _attemptedVersion, installed, _pendingVersion), installed)

            Dim others As New List(Of RunningProcess)()
            decision = GatherAndDecide(request, pending IsNot Nothing, others)
            If trigger = UpdateApplyTrigger.Startup Then
                Dim waitedMs As Integer = 0
                While ShouldRecheckAtStartup(trigger, decision, waitedMs, StartupLauncherGraceMs)
                    Thread.Sleep(StartupLauncherPollMs)
                    waitedMs += StartupLauncherPollMs
                    ' Bacaan ulang yang gagal sesudah program lain terlihat = masih menunggu, bukan
                    ' "pasang" (UpdateGate.StartupRecheckDecision); daftar nama untuk log tetap dari
                    ' bacaan terakhir yang berhasil.
                    Dim seen As New List(Of RunningProcess)()
                    decision = StartupRecheckDecision(GatherAndDecide(request, True, seen), _lastScanOk)
                    If _lastScanOk Then others = seen
                End While
            End If

            LogDecision(trigger, decision, others)
            If decision = UpdateApplyDecision.Apply Then
                ' Ditulis sekali per versi + pemicu: bila pemasangan tidak bisa dimulai (galat di bawah),
                ' baris ini tidak diulang tiap menit.
                Dim announcement As String = "memasang " & _pendingVersion & " (" & trigger.ToString() & ") — agent dimulai ulang"
                If announcement <> _lastApplyAnnouncement Then
                    _lastApplyAnnouncement = announcement
                    If Not _lastScanOk Then
                        WriteLog("daftar proses tidak terbaca saat agen baru menyala — dipasang tanpa pemeriksaan program lain")
                    End If
                    WriteLog(announcement)
                End If
                ' Versi yang dicoba dititipkan ke Velopack; agen yang dinyalakannya lagi membacanya
                ' (NoteCommandLine) dan membandingkannya dengan versi terpasang.
                Dim restartArgument As String = AttemptedVersionArgument(_pendingVersion)
                mgr.ApplyUpdatesAndRestart(pending, If(restartArgument = "", Nothing, New String() {restartArgument}))
            Else
                _lastApplyAnnouncement = ""
            End If
            _lastApplyError = ""
        Catch ex As Exception
            ' Hanya saat teksnya berubah: galat yang menetap tidak ditulis tiap menit.
            Dim text As String = ErrorText(ex)
            If text <> _lastApplyError Then
                _lastApplyError = text
                WriteLog("pemasangan tidak bisa dimulai: " & text)
            End If
        End Try
        Return decision
    End Function

    ' Mencatat versi yang pemasangannya gagal (sekali per versi).
    Private Sub NoteFailedApply(failed As String, installed As String)
        If failed = "" OrElse failed = _failedApplyVersion Then Return
        _failedApplyVersion = failed
        WriteLog("pemasangan " & failed & " GAGAL" & If(installed = "", "", " (versi terpasang tetap " & installed & ")") &
                 " (catatan Velopack: %LOCALAPPDATA%\velopack) — tidak diunduh atau dipasang lagi sampai agen dinyalakan berikutnya")
    End Sub

    ' Versi terpasang menurut Velopack, atau "" (bukan instalasi Velopack / tidak terbaca).
    Private Function InstalledVersionText(mgr As UpdateManager) As String
        Try
            If mgr Is Nothing OrElse mgr.CurrentVersion Is Nothing Then Return ""
            Return mgr.CurrentVersion.ToString()
        Catch
            Return ""
        End Try
    End Function

    ' Versi yang ditawarkan sumber pembaruan pada pemeriksaan ini, atau "".
    Private Function OfferedVersionText(info As UpdateInfo) As String
        If info Is Nothing OrElse info.TargetFullRelease Is Nothing OrElse info.TargetFullRelease.Version Is Nothing Then Return ""
        Return info.TargetFullRelease.Version.ToString()
    End Function

    ' Fakta saat ini → keputusan. Daftar proses Windows hanya dibaca bila semua syarat lain sudah
    ' terpenuhi (UpdateGate.NeedsProcessScan), bukan tiap menit selama ada paket terunduh.
    Private Function GatherAndDecide(request As UpdateApplyRequest, hasPending As Boolean,
                                     ByRef others As List(Of RunningProcess)) As UpdateApplyDecision
        ' Pemicu dan tanda "baru menyalakan jendela" datang dari permintaannya, tidak ditulis di sini.
        Dim facts As UpdateApplyFacts = request.NewFacts()
        facts.IsPrimaryInstance = _isPrimaryInstance
        facts.HasPendingUpdate = hasPending
        facts.RestartedByUpdater = _restartedByUpdater
        facts.LastApplyFailed = IsHeldVersion(_failedApplyVersion, _pendingVersion)
        facts.WithdrawnBySource = IsHeldVersion(_withdrawnVersion, _pendingVersion)
        facts.DownloadInProgress = _downloading
        facts.SetupRunning = PrinterSetup.IsRunning()
        facts.IdleTime = Program.IdleTime()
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
            ' Jenis galat saja bila teksnya memuat jalur (UpdateGate.DescribeError).
            LogScanError("daftar proses tidak terbaca: " & ErrorText(ex))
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
