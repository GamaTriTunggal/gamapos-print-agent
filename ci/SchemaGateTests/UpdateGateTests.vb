' DA-04 / DA-08 (gamapos-go-2 papan board-desktop-app): pembaruan agen hanya
' terpasang saat aman, dan alamat pembaruan uji hanya boleh ke komputer itu
' sendiri. Yang diuji di sini fungsi murni UpdateGate.vb (tanpa Velopack, tanpa
' daftar proses Windows), ditambah satu uji daftar proses SUNGGUHAN di Windows
' (InstallFolderProcesses.vb). Bukti pembaruan di mesin uji Windows = butir papan
' tersendiri.
'
' Berkas ini dibangun DUA kali: ci/SchemaGateTests (.NET 8) dan
' ci/UpdateGateNet48Tests (.NET Framework 4.8 = runtime agen; pengurai System.Uri
' dan pembacaan jalur proses berbeda antar keduanya). Karena itu hanya memakai
' API yang ada di keduanya.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Linq
Imports System.Runtime.InteropServices

Module UpdateGateTests
    ' Argumen mode bantu di Program.Main: proses kedua yang hanya diam.
    Friend Const HoldArgument As String = "--hold-for-update-gate-test"

    Friend Sub Run()
        CheckEveryCombination()
        CheckReasons()
        CheckFailedApplyHold()
        CheckWithdrawnPackage()
        CheckAttemptedVersion()
        CheckIdleClock()
        CheckResumeIdle()
        CheckStartupRecheck()
        CheckPrimaryStartupSequence()
        CheckErrorText()
        CheckPathInsideFolder()
        CheckInstallFolderScan()
        CheckAlignInstallFolder()
        CheckUpdateUrl()
        Console.WriteLine("Update gate (DA-04/DA-08) on " & RuntimeInformation.FrameworkDescription & ": apply decision over every fact combination, reasons, no apply on the start that opened the window, primary start sequence (window first, its result carried to the apply gate), failed-apply hold, downloaded package other than the offered version discarded (P-1217), attempted-version argument, idle clock, sleep excluded from idle, startup recheck, path-free error text, install-folder scan and loopback-only update URL passed (not a Windows update run).")
        CheckLiveProcessScan()
    End Sub

    ' Bagian I/O syarat pasang terhadap proses sungguhan: proses uji ini dikenali sebagai
    ' "agen sendiri" di foldernya, dan salinan kedua yang dinyalakan dari folder yang sama
    ' terlihat sebagai program lain lalu hilang sesudah dimatikan. Hanya Windows (kernel32).
    Private Sub CheckLiveProcessScan()
        If Not RuntimeInformation.IsOSPlatform(OSPlatform.Windows) Then
            Console.WriteLine("Install-folder process scan: SKIPPED - Windows only (kernel32); it runs on the windows-latest CI job.")
            Return
        End If
        Dim ownId As Integer
        Dim ownPath As String
        Using own As Process = Process.GetCurrentProcess()
            ownId = own.Id
            ' Jalur modul utama: cara yang sama dengan agen dan Velopack mengenali exe-nya sendiri.
            ownPath = InstallFolderProcesses.NormalizePath(own.MainModule.FileName)
        End Using
        Dim folder As String = IO.Path.GetDirectoryName(ownPath)
        ' Tata letak pemasangan ditiru: folder di atas exe = "folder pemasangan", folder exe = `current`.
        Dim root As String = IO.Path.GetDirectoryName(folder)

        Dim snapshot As List(Of RunningProcess) = InstallFolderProcesses.Snapshot()
        Dim listed As RunningProcess = snapshot.FirstOrDefault(Function(p) p.ProcessId = ownId)
        If listed Is Nothing OrElse Not String.Equals(listed.ExePath, ownPath, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("Jalur proses uji sendiri tidak terbaca: " & If(listed Is Nothing, "(tidak ada)", listed.ExePath) & " != " & ownPath)
        End If
        If snapshot.Count < 5 Then Throw New InvalidOperationException("Daftar proses terlalu pendek: " & snapshot.Count)
        If Not ScanInstallFolder(snapshot, folder, ownId).Ok Then
            Throw New InvalidOperationException("Proses uji sendiri tidak dikenali di foldernya: " & folder)
        End If
        ' Fungsi yang SAMA dengan yang dipanggil agen terpasang (Updater.ScanOwnInstallFolder).
        Dim selfScan As InstallFolderScan = InstallFolderProcesses.ScanFolder(root)
        If Not selfScan.Ok OrElse Not selfScan.OwnPathRead OrElse selfScan.ProcessCount < 5 Then
            Throw New InvalidOperationException("ScanFolder tidak mengenali proses uji sendiri di " & root)
        End If
        If InstallFolderProcesses.ScanFolder(IO.Path.Combine(root, "tidak-ada")).Ok OrElse InstallFolderProcesses.ScanFolder("").Ok Then
            Throw New InvalidOperationException("ScanFolder mengenali proses uji di folder yang salah.")
        End If

        ' Dijalankan lewat apphost / exe langsung (bawaan `dotnet run`) atau lewat dotnet.exe + dll.
        Dim startInfo As New ProcessStartInfo(ownPath) With {.UseShellExecute = False, .CreateNoWindow = True}
        If IO.Path.GetFileNameWithoutExtension(ownPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase) Then
            startInfo.Arguments = """" & Reflection.Assembly.GetEntryAssembly().Location & """ " & HoldArgument
        Else
            startInfo.Arguments = HoldArgument
        End If
        Dim childId As Integer
        Using child As Process = Process.Start(startInfo)
            childId = child.Id
            Try
                If Not WaitUntil(Function() OthersInFolder(root, ownId).Contains(childId)) Then
                    Throw New InvalidOperationException("Program kedua dari folder yang sama tidak terlihat sebagai program lain.")
                End If
                If Not InstallFolderProcesses.ScanFolder(root).Others.Any(Function(p) p.ProcessId = childId) Then
                    Throw New InvalidOperationException("ScanFolder tidak melihat program kedua dari folder yang sama.")
                End If
            Finally
                Try
                    child.Kill()
                    child.WaitForExit(10000)
                Catch
                End Try
            End Try
        End Using
        If Not WaitUntil(Function() Not OthersInFolder(root, ownId).Contains(childId)) Then
            Throw New InvalidOperationException("Program kedua masih terhitung sesudah dimatikan.")
        End If
        Console.WriteLine("Install-folder process scan (DA-04) on " & RuntimeInformation.FrameworkDescription & ", " &
                          If(Environment.Is64BitProcess, "64-bit", "32-bit") & ": own process recognised, second process from the same folder seen and gone after exit (" & snapshot.Count & " processes read).")
    End Sub

    Private Function OthersInFolder(folder As String, ownId As Integer) As List(Of Integer)
        Return ScanInstallFolder(InstallFolderProcesses.Snapshot(), folder, ownId).Others.Select(Function(p) p.ProcessId).ToList()
    End Function

    Private Function WaitUntil(condition As Func(Of Boolean)) As Boolean
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Do
            If condition() Then Return True
            Threading.Thread.Sleep(200)
        Loop While watch.Elapsed < TimeSpan.FromSeconds(15)
        Return condition()
    End Function

    ' Seluruh kombinasi fakta dibandingkan dengan aturan yang ditulis ulang secara
    ' terpisah: memasang HANYA bila agen pertama, ada paket terunduh, versi itu
    ' tidak gagal dipasang dan tidak ditarik sumber, tidak sedang mengunduh,
    ' Pasang otomatis diam, tidak ada program lain dari folder pemasangan, dan
    ' (baru menyala: bukan dinyalakan ulang oleh Velopack DAN proses ini tidak baru
    ' menyalakan jendela GamaPOS | berkala: menganggur >= 10 menit DAN daftar
    ' proses terbaca).
    Private Sub CheckEveryCombination()
        Dim flags As Boolean() = {False, True}
        Dim idles As TimeSpan() = {
            TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(10) - TimeSpan.FromMilliseconds(1),
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(11), TimeSpan.FromDays(3)}
        Dim counts As Integer() = {0, 1, 2}
        Dim total As Integer = 0
        Dim applied As Integer = 0
        Dim scanned As Integer = 0
        For Each trigger In {UpdateApplyTrigger.Startup, UpdateApplyTrigger.Periodic}
            For Each primary In flags
                For Each pending In flags
                    For Each restarted In flags
                        For Each failed In flags
                            For Each withdrawn In flags
                                For Each downloading In flags
                                    For Each setup In flags
                                        For Each idle In idles
                                            For Each windowOpened In flags
                                                For Each scanOk In flags
                                                    For Each others In counts
                                                        Dim facts As New UpdateApplyFacts With {
                                                            .Trigger = trigger, .IsPrimaryInstance = primary, .HasPendingUpdate = pending,
                                                            .RestartedByUpdater = restarted, .LastApplyFailed = failed,
                                                            .WithdrawnBySource = withdrawn, .DownloadInProgress = downloading,
                                                            .SetupRunning = setup, .IdleTime = idle,
                                                            .WindowOpenedAtStartup = windowOpened, .ProcessScanOk = scanOk,
                                                            .OtherProcessCount = others}
                                                        Dim atStartup As Boolean = (trigger = UpdateApplyTrigger.Startup)
                                                        ' Baru menyala: tidak dinyalakan ulang Velopack, dan proses ini tidak baru
                                                        ' menyalakan jendela. Berkala: tanda jendela tidak dihitung sama sekali.
                                                        Dim timing As Boolean = If(atStartup, Not restarted AndAlso Not windowOpened, idle >= TimeSpan.FromMinutes(10))
                                                        Dim folderClear As Boolean = If(atStartup, others = 0, scanOk AndAlso others = 0)
                                                        Dim otherConditions As Boolean = primary AndAlso pending AndAlso Not failed AndAlso
                                                            Not withdrawn AndAlso Not downloading AndAlso Not setup AndAlso timing
                                                        Dim expected As Boolean = otherConditions AndAlso folderClear
                                                        Dim actual As UpdateApplyDecision = DecideUpdateApply(facts)
                                                        If (actual = UpdateApplyDecision.Apply) <> expected Then
                                                            Throw New InvalidOperationException("Syarat pasang salah: " & Describe(facts) & " -> " & actual.ToString())
                                                        End If
                                                        ' Agen yang baru menyalakan jendela tidak pernah memasang pada nyala itu, apa pun
                                                        ' isi daftar proses (terbaca atau tidak, ada program lain atau tidak).
                                                        If atStartup AndAlso windowOpened AndAlso actual = UpdateApplyDecision.Apply Then
                                                            Throw New InvalidOperationException("Agen yang baru menyalakan jendela memasang: " & Describe(facts))
                                                        End If
                                                        ' Tanda jendela hanya berlaku saat baru menyala: pemeriksaan berkala menjawab
                                                        ' sama dengan atau tanpa tanda itu (pembaruan tidak tertahan selamanya).
                                                        If Not atStartup Then
                                                            Dim flipped As UpdateApplyFacts = facts.WithScan(scanOk, others)
                                                            flipped.WindowOpenedAtStartup = Not windowOpened
                                                            If DecideUpdateApply(flipped) <> actual Then
                                                                Throw New InvalidOperationException("Tanda jendela mengubah jawaban berkala: " & Describe(facts))
                                                            End If
                                                        End If
                                                        ' Tanpa tanda jendela (paket tanpa jendela, nyala otomatis Windows) jawabannya
                                                        ' tidak pernah WindowOpenedAtStartup.
                                                        If Not windowOpened AndAlso actual = UpdateApplyDecision.WindowOpenedAtStartup Then
                                                            Throw New InvalidOperationException("Alasan jendela tanpa tanda jendela: " & Describe(facts))
                                                        End If
                                                        ' Daftar proses hanya dibaca bila semua syarat lain terpenuhi; bila tidak,
                                                        ' jawabannya harus sama dengan jawaban tanpa membaca daftar (terbaca, kosong).
                                                        If NeedsProcessScan(facts) <> otherConditions Then
                                                            Throw New InvalidOperationException("NeedsProcessScan salah: " & Describe(facts))
                                                        End If
                                                        If Not otherConditions AndAlso actual <> DecideUpdateApply(facts.WithScan(True, 0)) Then
                                                            Throw New InvalidOperationException("Jawaban tanpa daftar proses berbeda: " & Describe(facts))
                                                        End If
                                                        If otherConditions AndAlso actual <> UpdateApplyDecision.Apply AndAlso
                                                           actual <> UpdateApplyDecision.ProcessScanFailed AndAlso actual <> UpdateApplyDecision.OtherProcessRunning Then
                                                            Throw New InvalidOperationException("Alasan menolak bukan dari daftar proses: " & Describe(facts) & " -> " & actual.ToString())
                                                        End If
                                                        total += 1
                                                        If expected Then applied += 1
                                                        If otherConditions Then scanned += 1
                                                    Next
                                                Next
                                            Next
                                        Next
                                    Next
                                Next
                            Next
                        Next
                    Next
                Next
            Next
        Next
        ' 2 pemicu x 2^8 x 6 lama menganggur x 2 x 3 = 18432. Yang boleh memasang: baru menyala 12
        ' (6 lama menganggur x 2 keadaan daftar; lama menganggur tidak dihitung; HANYA tanpa tanda
        ' jendela) + berkala 12 (dua nilai "dinyalakan ulang" x dua nilai tanda jendela x tiga lama
        ' >= 10 menit). Yang membaca daftar proses: 36 + 72.
        If total <> 18432 OrElse applied <> 24 OrElse scanned <> 108 Then
            Throw New InvalidOperationException("Jumlah kombinasi syarat pasang berubah: " & total & " / " & applied & " / " & scanned)
        End If
        If RequiredIdle <> TimeSpan.FromMinutes(10) Then Throw New InvalidOperationException("Lama menganggur bukan 10 menit.")
        If DecideUpdateApply(Nothing) <> UpdateApplyDecision.NoPendingUpdate OrElse NeedsProcessScan(Nothing) Then
            Throw New InvalidOperationException("Fakta kosong tidak boleh memasang.")
        End If
        ' WithScan menyalin semua fakta lain apa adanya.
        Dim original As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        original.RestartedByUpdater = True
        original.WindowOpenedAtStartup = True
        original.OtherProcessCount = 2
        Dim copy As UpdateApplyFacts = original.WithScan(False, 5)
        If copy Is original OrElse copy.ProcessScanOk OrElse copy.OtherProcessCount <> 5 OrElse original.OtherProcessCount <> 2 OrElse
           Not copy.WindowOpenedAtStartup OrElse
           Not original.ProcessScanOk OrElse Describe(copy.WithScan(True, 2)) <> Describe(original) Then
            Throw New InvalidOperationException("WithScan mengubah fakta lain.")
        End If
    End Sub

    ' Alasan yang dicatat di log: satu perubahan dari keadaan aman = satu alasan,
    ' dan urutan pemeriksaan bila beberapa syarat gagal bersamaan.
    Private Sub CheckReasons()
        ExpectDecision("berkala aman", Safe(UpdateApplyTrigger.Periodic), UpdateApplyDecision.Apply)
        ExpectDecision("baru menyala aman", Safe(UpdateApplyTrigger.Startup), UpdateApplyDecision.Apply)

        ' Baru menyala: tidak menunggu menganggur.
        Dim startup As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        startup.IdleTime = TimeSpan.Zero
        ExpectDecision("baru menyala tanpa menunggu", startup, UpdateApplyDecision.Apply)

        For Each trigger In {UpdateApplyTrigger.Startup, UpdateApplyTrigger.Periodic}
            Dim f As UpdateApplyFacts = Safe(trigger)
            f.IsPrimaryInstance = False
            ExpectDecision("agen kedua " & trigger.ToString(), f, UpdateApplyDecision.NotPrimaryInstance)

            f = Safe(trigger)
            f.HasPendingUpdate = False
            ExpectDecision("tanpa paket " & trigger.ToString(), f, UpdateApplyDecision.NoPendingUpdate)

            f = Safe(trigger)
            f.DownloadInProgress = True
            ExpectDecision("sedang mengunduh " & trigger.ToString(), f, UpdateApplyDecision.DownloadInProgress)

            f = Safe(trigger)
            f.SetupRunning = True
            ExpectDecision("Pasang otomatis berjalan " & trigger.ToString(), f, UpdateApplyDecision.SetupRunning)

            f = Safe(trigger)
            f.LastApplyFailed = True
            f.IdleTime = TimeSpan.FromDays(3)
            ExpectDecision("pemasangan versi ini gagal " & trigger.ToString(), f, UpdateApplyDecision.LastApplyFailed)

            f = Safe(trigger)
            f.WithdrawnBySource = True
            ExpectDecision("versi ditarik sumber " & trigger.ToString(), f, UpdateApplyDecision.WithdrawnBySource)

            ' Daftar proses tidak terbaca: berkala tidak memasang; baru menyala tetap memasang
            ' selama tidak ada program lain yang terlihat (supaya komputer itu tidak berhenti
            ' memperbarui diri selamanya).
            f = Safe(trigger)
            f.ProcessScanOk = False
            ExpectDecision("daftar proses tidak terbaca " & trigger.ToString(), f,
                           If(trigger = UpdateApplyTrigger.Startup, UpdateApplyDecision.Apply, UpdateApplyDecision.ProcessScanFailed))
            f.OtherProcessCount = 1
            ExpectDecision("daftar tidak terpercaya tetapi program lain terlihat " & trigger.ToString(), f,
                           If(trigger = UpdateApplyTrigger.Startup, UpdateApplyDecision.OtherProcessRunning, UpdateApplyDecision.ProcessScanFailed))

            f = Safe(trigger)
            f.OtherProcessCount = 1
            ExpectDecision("program lain hidup " & trigger.ToString(), f, UpdateApplyDecision.OtherProcessRunning)

            ' Agen kedua menang atas segalanya: ia tidak pernah memasang walau semua syarat lain terpenuhi.
            f = Safe(trigger)
            f.IsPrimaryInstance = False
            f.OtherProcessCount = 0
            f.IdleTime = TimeSpan.FromDays(1)
            ExpectDecision("agen kedua, semua aman " & trigger.ToString(), f, UpdateApplyDecision.NotPrimaryInstance)
        Next

        ' Berkala: 9 menit 59 detik belum, 10 menit tepat sudah.
        Dim periodic As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        periodic.IdleTime = TimeSpan.FromSeconds(599)
        ExpectDecision("belum 10 menit", periodic, UpdateApplyDecision.NotIdle)
        periodic.IdleTime = TimeSpan.FromSeconds(600)
        ExpectDecision("tepat 10 menit", periodic, UpdateApplyDecision.Apply)
        ' Lama menganggur negatif (jam dimundurkan pada hitungan jam dinding lama) tidak memasang.
        periodic.IdleTime = TimeSpan.FromHours(-5)
        ExpectDecision("lama menganggur negatif", periodic, UpdateApplyDecision.NotIdle)

        ' Dinyalakan ulang Velopack: tidak memasang saat menyala (anti berputar). Pemeriksaan
        ' berkala boleh memasang versi LAIN yang terunduh kemudian (sesudah pembaruan yang
        ' berhasil), tetapi tidak versi yang pemasangannya gagal (CheckFailedApplyHold).
        Dim restarted As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        restarted.RestartedByUpdater = True
        ExpectDecision("dinyalakan ulang Velopack, baru menyala", restarted, UpdateApplyDecision.RestartedByUpdater)
        restarted.Trigger = UpdateApplyTrigger.Periodic
        ExpectDecision("dinyalakan ulang Velopack, berkala, versi lain", restarted, UpdateApplyDecision.Apply)
        restarted.LastApplyFailed = True
        ExpectDecision("dinyalakan ulang Velopack, berkala, versi yang gagal", restarted, UpdateApplyDecision.LastApplyFailed)

        ' Skenario mesin uji DA-04 (1)-(4) sebagai fakta.
        Dim windowOpen As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        windowOpen.OtherProcessCount = 1
        windowOpen.IdleTime = TimeSpan.FromMinutes(15)
        ExpectDecision("DA-04 (1) program kedua hidup 15 menit", windowOpen, UpdateApplyDecision.OtherProcessRunning)
        Dim second As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        second.IsPrimaryInstance = False
        second.OtherProcessCount = 2
        ExpectDecision("DA-04 (2) exe agen dinyalakan lagi", second, UpdateApplyDecision.NotPrimaryInstance)
        windowOpen.OtherProcessCount = 0
        ExpectDecision("DA-04 (3) program kedua ditutup", windowOpen, UpdateApplyDecision.Apply)
        Dim cold As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        cold.IdleTime = TimeSpan.Zero
        ExpectDecision("DA-04 (4) agen dinyalakan tanpa program kedua", cold, UpdateApplyDecision.Apply)
        cold.OtherProcessCount = 1
        ExpectDecision("agen dinyalakan saat program kedua hidup", cold, UpdateApplyDecision.OtherProcessRunning)

        CheckWindowOpenedAtStartup()

        ' Beberapa syarat gagal bersamaan: alasan pertama menurut urutan pemeriksaan.
        Dim many As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        many.LastApplyFailed = True
        many.WithdrawnBySource = True
        many.DownloadInProgress = True
        many.SetupRunning = True
        many.IdleTime = TimeSpan.Zero
        many.ProcessScanOk = False
        many.OtherProcessCount = 3
        ExpectDecision("urutan: pemasangan gagal dulu", many, UpdateApplyDecision.LastApplyFailed)
        many.LastApplyFailed = False
        ExpectDecision("urutan: ditarik sumber", many, UpdateApplyDecision.WithdrawnBySource)
        many.WithdrawnBySource = False
        ExpectDecision("urutan: unduh", many, UpdateApplyDecision.DownloadInProgress)
        many.DownloadInProgress = False
        ExpectDecision("urutan: Pasang otomatis", many, UpdateApplyDecision.SetupRunning)
        many.SetupRunning = False
        ExpectDecision("urutan: menganggur", many, UpdateApplyDecision.NotIdle)
        many.IdleTime = TimeSpan.FromHours(1)
        ExpectDecision("urutan: daftar proses", many, UpdateApplyDecision.ProcessScanFailed)
        many.ProcessScanOk = True
        ExpectDecision("urutan: program lain", many, UpdateApplyDecision.OtherProcessRunning)
    End Sub

    ' Pemasangan yang gagal tidak diulang tanpa batas. Jalan ceritanya dari awal sampai akhir,
    ' dengan fungsi yang dipakai Updater.TryApplyWhenSafe.
    Private Sub CheckFailedApplyHold()
        ' Agen lama (tanpa versi titipan): dinyalakan ulang Velopack dan paket 1.6.1 masih menunggu
        ' = pemasangan 1.6.1 gagal.
        Dim failedVersion As String = FailedApplyVersion(UpdateApplyTrigger.Startup, True, "", "1.6.0", "1.6.1")
        If failedVersion <> "1.6.1" Then Throw New InvalidOperationException("Pemasangan gagal tidak dikenali: " & failedVersion)

        Dim f As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        f.RestartedByUpdater = True
        f.LastApplyFailed = IsHeldVersion(failedVersion, "1.6.1")
        ExpectDecision("gagal: saat menyala tidak memasang", f, UpdateApplyDecision.RestartedByUpdater)
        ' Tiap menit sesudahnya, berapa lama pun menganggur: tidak dicoba lagi selama proses ini hidup.
        For Each idle In {TimeSpan.FromMinutes(10), TimeSpan.FromHours(8), TimeSpan.FromDays(30)}
            f = Safe(UpdateApplyTrigger.Periodic)
            f.RestartedByUpdater = True
            f.IdleTime = idle
            f.LastApplyFailed = IsHeldVersion(failedVersion, "1.6.1")
            ExpectDecision("gagal: berkala tidak mencoba lagi (" & idle.ToString() & ")", f, UpdateApplyDecision.LastApplyFailed)
            If NeedsProcessScan(f) Then Throw New InvalidOperationException("Versi yang gagal masih membaca daftar proses.")
        Next
        ' Versi lain yang terunduh kemudian tidak ikut tertahan.
        f = Safe(UpdateApplyTrigger.Periodic)
        f.RestartedByUpdater = True
        f.LastApplyFailed = IsHeldVersion(failedVersion, "1.6.2")
        ExpectDecision("gagal: versi berikutnya tetap dipasang", f, UpdateApplyDecision.Apply)
        ' Agen dinyalakan lagi tanpa tanda Velopack (masuk Windows berikutnya): dicoba lagi saat menyala.
        Dim nextStart As String = FailedApplyVersion(UpdateApplyTrigger.Startup, False, "", "1.6.0", "1.6.1")
        f = Safe(UpdateApplyTrigger.Startup)
        f.LastApplyFailed = IsHeldVersion(nextStart, "1.6.1")
        If nextStart <> "" Then Throw New InvalidOperationException("Agen yang dinyalakan biasa dianggap gagal memasang.")
        ExpectDecision("gagal: dicoba lagi saat agen dinyalakan berikutnya", f, UpdateApplyDecision.Apply)

        ' Bukan kegagalan: pemasangan berhasil (tidak ada paket menunggu), dan pemeriksaan berkala
        ' tidak pernah menetapkan kegagalan (paket yang terunduh SESUDAH pembaruan berhasil).
        For Each notFailed In {
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, "", "1.6.1", ""),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, Nothing, Nothing, Nothing),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, "", "1.6.1", "   "),
            FailedApplyVersion(UpdateApplyTrigger.Periodic, True, "", "1.6.0", "1.6.1"),
            FailedApplyVersion(UpdateApplyTrigger.Periodic, False, "", "1.6.0", "1.6.1")}
            If notFailed <> "" Then Throw New InvalidOperationException("Keadaan bukan kegagalan dianggap gagal: " & notFailed)
        Next
        If Not IsHeldVersion("1.6.1", " 1.6.1 ") OrElse Not IsHeldVersion("1.6.0-TEST.5.2", "1.6.0-test.5.2") OrElse
           IsHeldVersion("", "") OrElse IsHeldVersion(Nothing, Nothing) OrElse IsHeldVersion("", "1.6.1") OrElse
           IsHeldVersion("1.6.1", "") OrElse IsHeldVersion("1.6.1", "1.6.10") OrElse IsHeldVersion("1.6.1", "1.6.1-test.1") Then
            Throw New InvalidOperationException("Perbandingan versi yang ditahan salah.")
        End If

        ' --- Versi yang dicoba dititipkan lewat baris perintah (agen ini ke atas). ---
        ' Paket 1.6.1 tidak bisa diekstrak: Velopack MENGHAPUS paketnya lalu menyalakan ulang agen. Tidak
        ' ada paket menunggu, tetapi versi terpasang (1.6.0) bukan versi yang dicoba (1.6.1) = gagal.
        Dim attempted As String = ParseAttemptedVersion({"C:\Agen\current\agen.exe", AttemptedVersionArgument("1.6.1")})
        Dim deleted As String = FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "1.6.0", "")
        If deleted <> "1.6.1" Then Throw New InvalidOperationException("Gagal dengan paket terhapus tidak dikenali: " & deleted)
        ' Sama saja bila paketnya masih ada, atau paket LAIN yang menunggu: yang gagal = versi yang dicoba.
        If FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "1.6.0", "1.6.1") <> "1.6.1" OrElse
           FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "1.6.0", "1.6.2") <> "1.6.1" Then
            Throw New InvalidOperationException("Gagal dengan paket masih ada tidak dikenali.")
        End If
        ' Versi itu tidak diunduh lagi dan tidak dipasang lagi selama proses hidup; versi lain boleh.
        If ShouldDownloadOffered("1.6.1", deleted) OrElse ShouldDownloadOffered(" 1.6.1 ", deleted) OrElse
           Not ShouldDownloadOffered("1.6.2", deleted) OrElse Not ShouldDownloadOffered("1.6.1", "") OrElse
           Not ShouldDownloadOffered("1.6.1", Nothing) OrElse Not ShouldDownloadOffered("", deleted) Then
            Throw New InvalidOperationException("Aturan unduh ulang versi yang gagal salah.")
        End If
        f = Safe(UpdateApplyTrigger.Periodic)
        f.RestartedByUpdater = True
        f.IdleTime = TimeSpan.FromDays(2)
        f.LastApplyFailed = IsHeldVersion(deleted, "1.6.1")
        ExpectDecision("gagal (paket terhapus): paket yang muncul lagi tidak dipasang", f, UpdateApplyDecision.LastApplyFailed)
        ' Berhasil: versi terpasang = versi yang dicoba. Paket lebih baru yang kebetulan sudah ada tidak
        ' dianggap gagal (aturan lama akan salah menandainya).
        For Each succeeded In {
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "1.6.1", ""),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, " 1.6.1 ", ""),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "1.6.1+build.7", ""),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "1.6.1", "1.6.2"),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, "1.6.0-TEST.54.2", "1.6.0-test.54.2", "")}
            If succeeded <> "" Then Throw New InvalidOperationException("Pemasangan berhasil dianggap gagal: " & succeeded)
        Next
        ' Versi pra-rilis paket uji dibedakan dari rilisnya.
        If FailedApplyVersion(UpdateApplyTrigger.Startup, True, "1.6.0-test.54.2", "1.6.0-test.54.1", "") <> "1.6.0-test.54.2" OrElse
           FailedApplyVersion(UpdateApplyTrigger.Startup, True, "1.6.0", "1.6.0-test.54.1", "") <> "1.6.0" Then
            Throw New InvalidOperationException("Versi pra-rilis yang gagal tidak dikenali.")
        End If
        ' Tanpa tanda Velopack argumen tidak dipercaya; pemeriksaan berkala tidak pernah menetapkan gagal.
        For Each ignored In {
            FailedApplyVersion(UpdateApplyTrigger.Startup, False, attempted, "1.6.0", ""),
            FailedApplyVersion(UpdateApplyTrigger.Startup, False, attempted, "1.6.0", "1.6.1"),
            FailedApplyVersion(UpdateApplyTrigger.Periodic, True, attempted, "1.6.0", ""),
            FailedApplyVersion(UpdateApplyTrigger.Periodic, False, attempted, "1.6.0", "1.6.1")}
            If ignored <> "" Then Throw New InvalidOperationException("Versi titipan dipercaya di luar penyalaan ulang Velopack: " & ignored)
        Next
        ' Versi terpasang tidak terbaca: jatuh ke aturan lama (paket yang masih menunggu).
        If FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, "", "") <> "" OrElse
           FailedApplyVersion(UpdateApplyTrigger.Startup, True, attempted, Nothing, "1.6.1") <> "1.6.1" Then
            Throw New InvalidOperationException("Versi terpasang tidak terbaca: aturan cadangan salah.")
        End If
    End Sub

    ' P-1217: paket terunduh yang versinya bukan versi tawaran sumber (ditarik atau digantikan) dibuang.
    Private Sub CheckWithdrawnPackage()
        For Each scenario In {
            (Pending:="1.8.1", Offered:="1.8.0", Expected:=True),
            (Pending:="1.10.0", Offered:="1.9.0", Expected:=True),
            (Pending:="2.0.0", Offered:="1.99.99", Expected:=True),
            (Pending:="1.8.0", Offered:="1.8.0-test.9.2", Expected:=True),
            (Pending:="1.8.0-test.10.1", Offered:="1.8.0-test.9.2", Expected:=True),
            (Pending:="1.8.0", Offered:="1.8.0", Expected:=False),
            (Pending:="1.8.0+build5", Offered:="1.8.0", Expected:=False),
            (Pending:="1.8.0", Offered:="1.8.1", Expected:=True),
            (Pending:="1.9.0", Offered:="1.10.0", Expected:=True),
            (Pending:="1.8.0-test.9.2", Offered:="1.8.0", Expected:=True),
            (Pending:="1.8.1", Offered:="", Expected:=True),
            (Pending:="1.8.1", Offered:=CStr(Nothing), Expected:=True),
            (Pending:="", Offered:="1.8.0", Expected:=False),
            (Pending:="", Offered:="", Expected:=False),
            (Pending:=CStr(Nothing), Offered:="1.8.0", Expected:=False),
            (Pending:="bukan versi", Offered:="1.8.0", Expected:=False),
            (Pending:="1.8.1", Offered:="bukan versi", Expected:=False)}
            If IsWithdrawnPackage(scenario.Pending, scenario.Offered) <> scenario.Expected Then
                Throw New InvalidOperationException("Paket '" & scenario.Pending & "' dengan tawaran '" & scenario.Offered & "': dibuang harus " & scenario.Expected.ToString())
            End If
        Next
    End Sub

    ' Argumen baris perintah "--update-attempted=<versi>": bentuk yang dititipkan ke Velopack dan
    ' cara membacanya dari Environment.GetCommandLineArgs (unsur 0 = jalur exe).
    Private Sub CheckAttemptedVersion()
        If AttemptedVersionArgumentPrefix <> "--update-attempted=" Then Throw New InvalidOperationException("Nama argumen versi yang dicoba berubah.")
        Dim exe As String = "C:\Users\Kasir\AppData\Local\GamaPrintAgent\current\GamaPrintAgent.SpikeTransport.exe"
        For Each versionText In {"1.6.1", "1.6.0-test.54.2", "0.0.1-test.54.0", "2.0.0-rc.1+build.5", "10.20.30"}
            Dim argument As String = AttemptedVersionArgument(versionText)
            If argument <> "--update-attempted=" & versionText OrElse argument.Contains(" ") OrElse argument.Contains("""") Then
                Throw New InvalidOperationException("Argumen versi yang dicoba salah bentuk: " & argument)
            End If
            If ParseAttemptedVersion({exe, argument}) <> versionText OrElse
               ParseAttemptedVersion({exe, "--lain", argument, "x"}) <> versionText OrElse
               ParseAttemptedVersion({exe, argument.ToUpperInvariant()}) <> versionText.ToUpperInvariant() Then
                Throw New InvalidOperationException("Versi yang dicoba tidak terbaca kembali: " & versionText)
            End If
        Next
        If AttemptedVersionArgument("  1.6.1 ") <> "--update-attempted=1.6.1" Then Throw New InvalidOperationException("Versi tidak dirapikan.")
        ' Tanpa argumen (ikon, masuk Windows, agen kedua) dan argumen lain: tidak ada versi titipan.
        Dim none As String()() = {
            Nothing, Array.Empty(Of String)(), New String() {exe}, New String() {exe, ""}, New String() {exe, Nothing},
            New String() {exe, "--veloapp-updated", "1.6.1"}, New String() {exe, "1.6.1"}, New String() {exe, "--update-attempted"},
            New String() {exe, "--update-attempted="}, New String() {exe, "--update-attempted", "1.6.1"},
            New String() {exe, "-update-attempted=1.6.1"}, New String() {exe, "x--update-attempted=1.6.1"},
            New String() {"--update-attempted=1.6.1"}}
        For Each args In none
            If ParseAttemptedVersion(args) <> "" Then Throw New InvalidOperationException("Versi titipan terbaca dari baris perintah tanpa argumen itu.")
        Next
        ' Nilai yang tidak berbentuk versi ditolak (tidak masuk log, tidak menahan apa pun).
        For Each bad In {"", "   ", Nothing, "v1.6.1", "latest", "1.6.1 --x", "1.6.1;rm", "1.6.1/..", "..\..\x", "1.6.1" & vbCr & vbLf & "Update: palsu",
                         "1.6.1" & ChrW(&HE9), New String("1"c, 65)}
            If CleanVersionText(bad) <> "" OrElse AttemptedVersionArgument(bad) <> "" OrElse
               ParseAttemptedVersion({exe, "--update-attempted=" & If(bad, "")}) <> "" Then
                Throw New InvalidOperationException("Teks bukan versi diterima: " & If(bad, "(kosong)"))
            End If
        Next
        If CleanVersionText(New String("1"c, 64)).Length <> 64 Then Throw New InvalidOperationException("Batas panjang versi salah.")
        ' Argumen pertama yang cocok dipakai.
        If ParseAttemptedVersion({exe, "--update-attempted=1.6.1", "--update-attempted=1.6.2"}) <> "1.6.1" Then
            Throw New InvalidOperationException("Urutan argumen versi yang dicoba salah.")
        End If
        If Not IsSameVersion("1.6.1", " 1.6.1 ") OrElse Not IsSameVersion("1.6.1+a", "1.6.1+b") OrElse Not IsSameVersion("1.6.0-RC.1", "1.6.0-rc.1") OrElse
           IsSameVersion("1.6.1", "1.6.10") OrElse IsSameVersion("1.6.1", "1.6.1-test.1") OrElse IsSameVersion("", "") OrElse
           IsSameVersion(Nothing, "1.6.1") OrElse IsSameVersion("+a", "+b") Then
            Throw New InvalidOperationException("Perbandingan versi terpasang dengan versi yang dicoba salah.")
        End If
    End Sub

    ' Lama menganggur dari penghitung waktu tetap (bukan jam dinding), dan detak berkala yang
    ' terlambat sebagai tanda komputer baru bangun dari tidur.
    Private Sub CheckIdleClock()
        Dim frequency As Long = 10000000L
        For Each scenario In {
            (Name:="sepuluh menit", Start:=1000L, Later:=1000L + 600L * frequency, Expected:=TimeSpan.FromMinutes(10)),
            (Name:="setengah detik", Start:=0L, Later:=frequency \ 2L, Expected:=TimeSpan.FromMilliseconds(500)),
            (Name:="tidak bergerak", Start:=77L, Later:=77L, Expected:=TimeSpan.Zero),
            (Name:="mundur", Start:=5000L * frequency, Later:=1L, Expected:=TimeSpan.Zero),
            (Name:="tiga hari", Start:=5L, Later:=5L + 259200L * frequency, Expected:=TimeSpan.FromDays(3))}
            Dim elapsed As TimeSpan = ElapsedBetween(scenario.Start, scenario.Later, frequency)
            If elapsed <> scenario.Expected Then
                Throw New InvalidOperationException("Lama waktu (" & scenario.Name & "): " & elapsed.ToString() & " != " & scenario.Expected.ToString())
            End If
        Next
        If ElapsedBetween(0L, 100L, 0L) <> TimeSpan.Zero OrElse ElapsedBetween(0L, 100L, -1L) <> TimeSpan.Zero OrElse
           ElapsedBetween(0L, Long.MaxValue, 1L) <> TimeSpan.MaxValue Then
            Throw New InvalidOperationException("Lama waktu pada masukan tidak wajar salah.")
        End If
        ' Penghitung sungguhan komputer ini: tidak pernah negatif, dan maju.
        Dim first As Long = Stopwatch.GetTimestamp()
        Threading.Thread.Sleep(30)
        Dim real As TimeSpan = ElapsedBetween(first, Stopwatch.GetTimestamp(), Stopwatch.Frequency)
        If real < TimeSpan.FromMilliseconds(10) OrElse real > TimeSpan.FromMinutes(5) Then
            Throw New InvalidOperationException("Penghitung waktu tetap tidak wajar: " & real.ToString())
        End If

        ' Detak tiap 60 detik: jarak sampai di bawah 3 menit = biasa; 3 menit atau lebih = baru bangun.
        If ResumeGapThreshold <> TimeSpan.FromMinutes(3) Then Throw New InvalidOperationException("Ambang bangun dari tidur bukan 3 menit.")
        For Each normal In {TimeSpan.Zero, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(179)}
            If IsResumeGap(normal) Then Throw New InvalidOperationException("Detak biasa dianggap bangun dari tidur: " & normal.ToString())
        Next
        For Each resumed In {TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(11), TimeSpan.FromHours(9), TimeSpan.MaxValue}
            If Not IsResumeGap(resumed) Then Throw New InvalidOperationException("Bangun dari tidur tidak dikenali: " & resumed.ToString())
        Next
    End Sub

    ' Komputer baru bangun: jarak detak (waktu tidur) dikurangkan dari lama menganggur, bukan
    ' menolkannya. Waktu menyala sebelum tidur tetap terhitung.
    Private Sub CheckResumeIdle()
        Dim frequency As Long = 10000000L
        Dim minute As Long = 60L * frequency
        Dim start As Long = 5000L
        ' Menyala 6 menit tanpa cetak, tidur 2 jam; detak pertama sesudah bangun berjarak 2 jam dari
        ' detak sebelumnya. Lama menganggur sesudahnya = 6 menit, bukan 2 jam 6 menit, bukan nol.
        Dim wake As Long = start + 6L * minute + 120L * minute
        Dim shifted As Long = ShiftActivityTimestamp(start, wake, TimeSpan.FromHours(2), frequency)
        If ElapsedBetween(shifted, wake, frequency) <> TimeSpan.FromMinutes(6) Then
            Throw New InvalidOperationException("Lama menganggur sesudah bangun salah: " & ElapsedBetween(shifted, wake, frequency).ToString())
        End If
        ' Detak pertama sesudah bangun tidak memasang (Tray.OnApplyTick berhenti di IsResumeGap); empat
        ' menit menyala berikutnya menggenapkan 10 menit, dan baru saat itu syarat menganggur terpenuhi.
        If Not IsResumeGap(TimeSpan.FromHours(2)) Then Throw New InvalidOperationException("Jarak dua jam bukan tanda bangun.")
        Dim f As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        f.IdleTime = ElapsedBetween(shifted, wake + 3L * minute, frequency)
        ExpectDecision("bangun: 6 + 3 menit menyala belum cukup", f, UpdateApplyDecision.NotIdle)
        f.IdleTime = ElapsedBetween(shifted, wake + 4L * minute, frequency)
        ExpectDecision("bangun: 6 + 4 menit menyala cukup", f, UpdateApplyDecision.Apply)
        ' Dua kali tidur berturut-turut: 6 menit + 3 menit menyala terkumpul menjadi 9 menit.
        Dim secondWake As Long = wake + 3L * minute + 480L * minute
        Dim shiftedTwice As Long = ShiftActivityTimestamp(shifted, secondWake, TimeSpan.FromHours(8), frequency)
        If ElapsedBetween(shiftedTwice, secondWake, frequency) <> TimeSpan.FromMinutes(9) Then
            Throw New InvalidOperationException("Lama menganggur sesudah dua kali tidur salah.")
        End If
        ' Cetak terjadi sesudah detak terakhir sebelum tidur: jarak detak lebih panjang dari lama
        ' menganggur, hasilnya nol (tidak pernah negatif, tidak pernah melewati "sekarang").
        Dim printed As Long = wake - 30L * minute
        If ShiftActivityTimestamp(printed, wake, TimeSpan.FromHours(2), frequency) <> wake OrElse
           ShiftActivityTimestamp(start, wake, TimeSpan.MaxValue, frequency) <> wake OrElse
           ShiftActivityTimestamp(start, wake, TimeSpan.FromMinutes(126), frequency) <> wake Then
            Throw New InvalidOperationException("Waktu tidur lebih panjang dari lama menganggur harus menghasilkan nol.")
        End If
        ' Tidak ada yang dikeluarkan / masukan tidak wajar: catatan aktivitas tidak berubah.
        If ShiftActivityTimestamp(start, wake, TimeSpan.Zero, frequency) <> start OrElse
           ShiftActivityTimestamp(start, wake, TimeSpan.FromMinutes(-5), frequency) <> start OrElse
           ShiftActivityTimestamp(start, wake, TimeSpan.FromHours(2), 0L) <> start OrElse
           ShiftActivityTimestamp(wake, start, TimeSpan.FromHours(2), frequency) <> wake OrElse
           ShiftActivityTimestamp(start, start, TimeSpan.FromHours(2), frequency) <> start Then
            Throw New InvalidOperationException("Catatan aktivitas berubah pada masukan yang tidak mengeluarkan apa pun.")
        End If
        ' Hasilnya selalu di antara catatan lama dan "sekarang".
        For Each excluded In {TimeSpan.FromTicks(1), TimeSpan.FromSeconds(59), TimeSpan.FromMinutes(3), TimeSpan.FromMinutes(125),
                              TimeSpan.FromMinutes(126), TimeSpan.FromDays(400)}
            Dim result As Long = ShiftActivityTimestamp(start, wake, excluded, frequency)
            If result < start OrElse result > wake Then Throw New InvalidOperationException("Catatan aktivitas keluar batas: " & excluded.ToString())
        Next
    End Sub

    ' DA-11: agen yang baru menyalakan jendela GamaPOS (ikon diklik selagi agen mati) tidak memasang
    ' pada nyala itu — juga bila daftar proses tidak terbaca — dan pembaruannya tidak hilang: nyala
    ' tanpa jendela dan pemeriksaan berkala tetap memasang.
    Private Sub CheckWindowOpenedAtStartup()
        ' Skenario temuan: paket terunduh, agen mati, kasir mengeklik ikon, jendela dinyalakan, lalu
        ' daftar proses tidak terbaca (nol program terlihat). Dulu jawabannya Apply dan Velopack
        ' mematikan jendela yang baru dibuka.
        Dim iconClick As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        iconClick.IdleTime = TimeSpan.Zero
        iconClick.WindowOpenedAtStartup = True
        iconClick.ProcessScanOk = False
        ExpectDecision("ikon diklik, jendela dinyalakan, daftar tidak terbaca", iconClick, UpdateApplyDecision.WindowOpenedAtStartup)
        ' Daftar terbaca dan jendela terlihat, terbaca dan (belum) terlihat, tidak terbaca tetapi terlihat:
        ' jawabannya sama, dan daftar proses tidak perlu dibaca sama sekali.
        For Each scan In {(Ok:=True, Others:=1), (Ok:=True, Others:=0), (Ok:=False, Others:=1), (Ok:=False, Others:=0), (Ok:=True, Others:=3)}
            ExpectDecision("ikon diklik, jendela dinyalakan, daftar " & scan.Ok & "/" & scan.Others,
                           iconClick.WithScan(scan.Ok, scan.Others), UpdateApplyDecision.WindowOpenedAtStartup)
            If NeedsProcessScan(iconClick.WithScan(scan.Ok, scan.Others)) Then
                Throw New InvalidOperationException("Daftar proses dibaca walau agen baru menyalakan jendela.")
            End If
        Next
        ' Alasan lain yang lebih dulu tetap menang (urutan alasan di log tidak berubah).
        Dim noPackage As UpdateApplyFacts = iconClick.WithScan(True, 0)
        noPackage.HasPendingUpdate = False
        ExpectDecision("jendela dinyalakan, tanpa paket", noPackage, UpdateApplyDecision.NoPendingUpdate)
        Dim settingUp As UpdateApplyFacts = iconClick.WithScan(True, 0)
        settingUp.SetupRunning = True
        ExpectDecision("jendela dinyalakan, Pasang otomatis berjalan", settingUp, UpdateApplyDecision.SetupRunning)

        ' Pembaruan TIDAK menjadi "tidak pernah terpasang":
        ' (1) nyala tanpa jendela (nyala otomatis Windows "--autostart", atau paket tanpa jendela) tetap
        '     memasang saat menyala, juga bila daftar proses tidak terbaca — sama dengan sebelum DA-11;
        Dim autoStart As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        autoStart.IdleTime = TimeSpan.Zero
        ExpectDecision("nyala tanpa jendela, daftar terbaca", autoStart, UpdateApplyDecision.Apply)
        ExpectDecision("nyala tanpa jendela, daftar tidak terbaca", autoStart.WithScan(False, 0), UpdateApplyDecision.Apply)
        If Not NeedsProcessScan(autoStart) Then Throw New InvalidOperationException("Nyala tanpa jendela tidak membaca daftar proses.")
        ' (2) proses yang sama, pemeriksaan berkala: tandanya tidak lagi dihitung. Jendela masih terbuka =
        '     menunggu; jendela ditutup dan agen menganggur 10 menit = pasang.
        Dim later As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        later.WindowOpenedAtStartup = True
        later.OtherProcessCount = 1
        ExpectDecision("berkala, jendela yang tadi dinyalakan masih terbuka", later, UpdateApplyDecision.OtherProcessRunning)
        ExpectDecision("berkala, jendela sudah ditutup", later.WithScan(True, 0), UpdateApplyDecision.Apply)
        ExpectDecision("berkala, jendela sudah ditutup, daftar tidak terbaca", later.WithScan(False, 0), UpdateApplyDecision.ProcessScanFailed)
        If Not NeedsProcessScan(later) Then Throw New InvalidOperationException("Pemeriksaan berkala tidak membaca daftar proses sesudah jendela dinyalakan.")
    End Sub

    ' Masa tunggu saat agen baru menyala: bacaan ulang yang gagal sesudah program lain terlihat
    ' tidak berbalik menjadi "pasang".
    Private Sub CheckStartupRecheck()
        ' Bacaan pertama: program lain terlihat. Bacaan ulang gagal (daftar tidak terbaca, nol program):
        ' syarat pasang sendiri menjawab Apply saat baru menyala, dan itulah yang ditahan.
        Dim first As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        first.OtherProcessCount = 1
        ExpectDecision("tunggu: bacaan pertama melihat program lain", first, UpdateApplyDecision.OtherProcessRunning)
        Dim failedRecheck As UpdateApplyFacts = first.WithScan(False, 0)
        ExpectDecision("tunggu: bacaan ulang gagal menurut syarat pasang", failedRecheck, UpdateApplyDecision.Apply)
        If StartupRecheckDecision(DecideUpdateApply(failedRecheck), failedRecheck.ProcessScanOk) <> UpdateApplyDecision.OtherProcessRunning Then
            Throw New InvalidOperationException("Bacaan ulang yang gagal berbalik menjadi pasang.")
        End If
        ' Bacaan ulang yang berhasil dan kosong: boleh memasang (peluncur Velopack sudah berakhir).
        Dim cleared As UpdateApplyFacts = first.WithScan(True, 0)
        If StartupRecheckDecision(DecideUpdateApply(cleared), cleared.ProcessScanOk) <> UpdateApplyDecision.Apply Then
            Throw New InvalidOperationException("Bacaan ulang yang bersih tidak memasang.")
        End If
        ' Jawaban lain diteruskan apa adanya, terbaca atau tidak.
        For Each decision In {
            UpdateApplyDecision.OtherProcessRunning, UpdateApplyDecision.SetupRunning, UpdateApplyDecision.DownloadInProgress,
            UpdateApplyDecision.NoPendingUpdate, UpdateApplyDecision.LastApplyFailed, UpdateApplyDecision.WithdrawnBySource,
            UpdateApplyDecision.RestartedByUpdater, UpdateApplyDecision.NotPrimaryInstance,
            UpdateApplyDecision.WindowOpenedAtStartup, UpdateApplyDecision.ProcessScanFailed, UpdateApplyDecision.NotIdle}
            If StartupRecheckDecision(decision, True) <> decision OrElse StartupRecheckDecision(decision, False) <> decision Then
                Throw New InvalidOperationException("Jawaban bacaan ulang diubah: " & decision.ToString())
            End If
        Next

        ' Kapan daftar proses dibaca ulang sesudah jeda: hanya saat baru menyala, hanya selagi jawabannya
        ' "ada program lain", dan hanya sebelum batas tunggu habis (batas agen: 3000 ms, jeda 250 ms).
        Const grace As Integer = 3000
        For Each waited In {0, 250, 2750, 2999}
            If Not ShouldRecheckAtStartup(UpdateApplyTrigger.Startup, UpdateApplyDecision.OtherProcessRunning, waited, grace) Then
                Throw New InvalidOperationException("Program lain terlihat saat menyala tetapi tidak dibaca ulang pada " & waited & " ms.")
            End If
        Next
        For Each waited In {3000, 3250, Integer.MaxValue}
            If ShouldRecheckAtStartup(UpdateApplyTrigger.Startup, UpdateApplyDecision.OtherProcessRunning, waited, grace) Then
                Throw New InvalidOperationException("Bacaan ulang berlanjut melewati batas tunggu: " & waited & " ms.")
            End If
        Next
        If ShouldRecheckAtStartup(UpdateApplyTrigger.Startup, UpdateApplyDecision.OtherProcessRunning, 0, 0) Then
            Throw New InvalidOperationException("Batas tunggu nol tetap menunggu.")
        End If
        ' Jawaban lain mana pun langsung dipakai. Yang terpenting WindowOpenedAtStartup: agen yang baru
        ' menyalakan jendela tidak menunggu 3 detik sebelum siap mencetak (dan tidak memasang).
        For Each decision As UpdateApplyDecision In [Enum].GetValues(GetType(UpdateApplyDecision))
            Dim expected As Boolean = (decision = UpdateApplyDecision.OtherProcessRunning)
            If ShouldRecheckAtStartup(UpdateApplyTrigger.Startup, decision, 0, grace) <> expected Then
                Throw New InvalidOperationException("Bacaan ulang saat menyala salah untuk jawaban " & decision.ToString())
            End If
            ' Pemeriksaan berkala tidak pernah menunggu.
            If ShouldRecheckAtStartup(UpdateApplyTrigger.Periodic, decision, 0, grace) Then
                Throw New InvalidOperationException("Pemeriksaan berkala menunggu bacaan ulang: " & decision.ToString())
            End If
        Next
        ' Dari fakta sampai putaran tunggu: jendela baru dinyalakan → tidak ada bacaan ulang; program
        ' lain terlihat tanpa tanda jendela (peluncur Velopack) → dibaca ulang seperti sebelumnya.
        Dim opened As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        opened.WindowOpenedAtStartup = True
        opened.OtherProcessCount = 1
        If ShouldRecheckAtStartup(opened.Trigger, DecideUpdateApply(opened), 0, grace) Then
            Throw New InvalidOperationException("Agen yang baru menyalakan jendela menunggu bacaan ulang.")
        End If
        If Not ShouldRecheckAtStartup(first.Trigger, DecideUpdateApply(first), 0, grace) Then
            Throw New InvalidOperationException("Peluncur yang masih hidup saat menyala tidak ditunggu.")
        End If
    End Sub

    ' DA-11, SAMBUNGAN dari "jendela dinyalakan" ke syarat pasang (UpdateApplyRequest.RunPrimaryStartup):
    ' yang dijalankan di sini adalah fungsi yang sama yang dipanggil Program.Main, dengan penyala jendela
    ' dan pintu pasang tiruan. Pintu pasang tiruan menjawab seperti Updater: fakta dari
    ' UpdateApplyRequest.NewFacts, sisanya "paket menunggu, agen pertama, daftar proses tidak terbaca",
    ' lalu DecideUpdateApply. Yang dikunci:
    '   - jendela dinyalakan HANYA bila keputusannya "buka", dan SEBELUM pintu pasang ditanya;
    '   - tandanya True hanya bila jendela benar-benar berhasil dinyalakan, dan sampai ke faktanya;
    '   - pintu pasang ditanya tepat sekali, dengan pemicu Startup, apa pun keputusan jendelanya.
    Private Sub CheckPrimaryStartupSequence()
        Dim total As Integer = 0
        Dim held As Integer = 0
        For Each windowDecision As WindowLaunchDecision In [Enum].GetValues(GetType(WindowLaunchDecision))
            For Each launchWorks In {True, False}
                Dim calls As New List(Of String)()
                Dim seen As UpdateApplyRequest = Nothing
                Dim seenFacts As UpdateApplyFacts = Nothing
                Dim launch As Func(Of Boolean) =
                    Function()
                        calls.Add("launch")
                        Return launchWorks
                    End Function
                Dim apply As Func(Of UpdateApplyRequest, UpdateApplyDecision) =
                    Function(request)
                        calls.Add("apply")
                        seen = request
                        seenFacts = request.NewFacts()
                        seenFacts.IsPrimaryInstance = True
                        seenFacts.HasPendingUpdate = True
                        seenFacts.IdleTime = TimeSpan.Zero
                        ' Keadaan temuan: daftar proses tidak terbaca, nol program terlihat.
                        If NeedsProcessScan(seenFacts) Then
                            calls.Add("scan")
                            seenFacts = seenFacts.WithScan(False, 0)
                        End If
                        Return DecideUpdateApply(seenFacts)
                    End Function

                Dim name As String = windowDecision.ToString() & ", jendela " & If(launchWorks, "menyala", "gagal menyala")
                Dim answer As UpdateApplyDecision = UpdateApplyRequest.RunPrimaryStartup(windowDecision, launch, apply)

                Dim shouldOpen As Boolean = (windowDecision = WindowLaunchDecision.OpenIconClick OrElse windowDecision = WindowLaunchDecision.OpenFirstRun)
                Dim opened As Boolean = (shouldOpen AndAlso launchWorks) OrElse windowDecision = WindowLaunchDecision.SkipStartedByWindow
                ' Urutan: jendela dulu (hanya bila "buka"), lalu pintu pasang; daftar proses hanya
                ' dibaca bila jendela TIDAK baru dibuka.
                Dim expectedCalls As New List(Of String)()
                If shouldOpen Then expectedCalls.Add("launch")
                expectedCalls.Add("apply")
                If Not opened Then expectedCalls.Add("scan")
                If String.Join(",", calls) <> String.Join(",", expectedCalls) Then
                    Throw New InvalidOperationException("Urutan nyala agen pertama salah (" & name & "): " & String.Join(",", calls) &
                                                        ", seharusnya " & String.Join(",", expectedCalls))
                End If
                If seen Is Nothing OrElse seen.Trigger <> UpdateApplyTrigger.Startup OrElse seenFacts.Trigger <> UpdateApplyTrigger.Startup Then
                    Throw New InvalidOperationException("Pintu pasang saat menyala tidak ditanya dengan pemicu Startup (" & name & ").")
                End If
                If seen.WindowOpenedAtStartup <> opened OrElse seenFacts.WindowOpenedAtStartup <> opened Then
                    Throw New InvalidOperationException("Tanda 'baru menyalakan jendela' salah (" & name & "): permintaan " &
                                                        seen.WindowOpenedAtStartup & ", fakta " & seenFacts.WindowOpenedAtStartup & ", seharusnya " & opened)
                End If
                ' Jendela baru dinyalakan → tidak memasang. Selain itu (nyala otomatis Windows, nyala
                ' ulang, paket tanpa jendela, jendela gagal dinyalakan) → memasang seperti sebelum DA-11.
                Dim expectedAnswer As UpdateApplyDecision = If(opened, UpdateApplyDecision.WindowOpenedAtStartup, UpdateApplyDecision.Apply)
                If answer <> expectedAnswer Then
                    Throw New InvalidOperationException("Jawaban syarat pasang saat menyala salah (" & name & "): " & answer.ToString() &
                                                        ", seharusnya " & expectedAnswer.ToString())
                End If
                total += 1
                If opened Then held += 1
            Next
        Next
        ' 8 keputusan jendela x 2 hasil menyalakan; yang menahan pemasangan hanya dua keputusan "buka"
        ' dengan jendela yang berhasil dinyalakan, dan agen yang dinyalakan jendela (DA-31).
        If total <> 16 OrElse held <> 4 Then
            Throw New InvalidOperationException("Jumlah kombinasi urutan nyala berubah: " & total & " / " & held)
        End If

        ' Permintaan berkala: pemicu Periodic, tanda jendela tidak pernah ada; dan tiap NewFacts fakta
        ' baru (mengubah satu tidak mengubah permintaan atau fakta berikutnya).
        Dim periodic As UpdateApplyFacts = UpdateApplyRequest.Periodic.NewFacts()
        If UpdateApplyRequest.Periodic.Trigger <> UpdateApplyTrigger.Periodic OrElse UpdateApplyRequest.Periodic.WindowOpenedAtStartup OrElse
           periodic.Trigger <> UpdateApplyTrigger.Periodic OrElse periodic.WindowOpenedAtStartup OrElse
           Not periodic.ProcessScanOk OrElse periodic.OtherProcessCount <> 0 OrElse
           periodic.IsPrimaryInstance OrElse periodic.HasPendingUpdate Then
            Throw New InvalidOperationException("Fakta awal permintaan berkala salah.")
        End If
        periodic.WindowOpenedAtStartup = True
        periodic.Trigger = UpdateApplyTrigger.Startup
        Dim again As UpdateApplyFacts = UpdateApplyRequest.Periodic.NewFacts()
        If again Is periodic OrElse again.WindowOpenedAtStartup OrElse again.Trigger <> UpdateApplyTrigger.Periodic Then
            Throw New InvalidOperationException("NewFacts membagi satu objek fakta antar pertanyaan.")
        End If
    End Sub

    ' Galat di log pembaruan: jenis + kode; teksnya hanya bila tidak memuat jalur berkas.
    Private Sub CheckErrorText()
        Dim profile As String = "C:\Users\Budi Santoso\AppData\Local\GamaPrintAgent\packages\GamaPrintAgent-1.6.1-full.nupkg"
        For Each scenario In {
            (Kind:="UnauthorizedAccessException", Code:=&H80070005I, Message:="Access to the path '" & profile & "' is denied.",
             Expected:="UnauthorizedAccessException 0x80070005"),
            (Kind:="IOException", Code:=&H80070020I, Message:="The process cannot access the file '" & profile & "' because it is being used by another process.",
             Expected:="IOException 0x80070020"),
            (Kind:="FileNotFoundException", Code:=&H80070002I, Message:="Could not find file 'C:/Users/Budi/AppData/Local/GamaPrintAgent/Update.exe'.",
             Expected:="FileNotFoundException 0x80070002"),
            (Kind:="IOException", Code:=&H80070035I, Message:="The network path was not found: \\server\share",
             Expected:="IOException 0x80070035"),
            (Kind:="Win32Exception", Code:=&H80004005I, Message:="file:///D:/Profil/Kasir/x.exe",
             Expected:="Win32Exception 0x80004005"),
            (Kind:="HttpRequestException", Code:=&H80131500I, Message:="An error occurred while sending the request.",
             Expected:="HttpRequestException 0x80131500: An error occurred while sending the request."),
            (Kind:="WebException", Code:=&H80131509I, Message:="The remote name could not be resolved: 'api.github.com'",
             Expected:="WebException 0x80131509: The remote name could not be resolved: 'api.github.com'"),
            (Kind:="Exception", Code:=&H80131500I, Message:="Unable to load releases from https://api.github.com/repos/x/y/releases (403)",
             Expected:="Exception 0x80131500: Unable to load releases from https://api.github.com/repos/x/y/releases (403)"),
            (Kind:="InvalidOperationException", Code:=&H80131509I, Message:="baris satu" & vbCr & vbLf & "baris dua" & vbTab & "tiga",
             Expected:="InvalidOperationException 0x80131509: baris satu  baris dua tiga"),
            (Kind:="", Code:=0, Message:="", Expected:="Exception 0x00000000"),
            (Kind:=CType(Nothing, String), Code:=-1, Message:=CType(Nothing, String), Expected:="Exception 0xFFFFFFFF")}
            Dim text As String = DescribeError(scenario.Kind, scenario.Code, scenario.Message)
            If text <> scenario.Expected Then Throw New InvalidOperationException("Teks galat: " & text & " != " & scenario.Expected)
            If text.Contains("\") OrElse text.Contains("Budi") OrElse text.Contains("Users") Then
                Throw New InvalidOperationException("Teks galat memuat jalur pengguna: " & text)
            End If
        Next
        If DescribeError("X", 0, New String("a"c, 500)).Length <> "X 0x00000000: ".Length + 200 Then
            Throw New InvalidOperationException("Teks galat panjang tidak dipotong.")
        End If
        For Each withPath In {"C:\x", "\\server\x", "di D:/data/x", "a\b", "(C:/x)", "file:///C:/x"}
            If Not ContainsPath(withPath) Then Throw New InvalidOperationException("Jalur tidak dikenali: " & withPath)
        Next
        For Each withoutPath In {"", Nothing, "https://api.github.com/x", "http://localhost:9120/", "pukul 10:30", "a/b", "rasio 3:/", "x:", "C:"}
            If ContainsPath(withoutPath) Then Throw New InvalidOperationException("Bukan jalur dianggap jalur: " & If(withoutPath, "(kosong)"))
        Next
    End Sub

    Private Sub CheckPathInsideFolder()
        Dim root As String = "C:\Users\Kasir\AppData\Local\GamaPrintAgent"
        For Each inside In {
            root & "\current\GamaPrintAgent.SpikeTransport.exe",
            root & "\current\GamaPOS.exe",
            root & "\Update.exe",
            root & "\setup\TM-U220-golden.exe",
            root & "\current\sub\deep\tool.exe",
            "c:\users\kasir\appdata\local\gamaprintagent\CURRENT\gamapos.EXE",
            "C:/Users/Kasir/AppData/Local/GamaPrintAgent/current/GamaPOS.exe",
            "  " & root & "\current\GamaPOS.exe  "}
            If Not IsPathInsideFolder(inside, root) Then Throw New InvalidOperationException("Jalur di dalam folder tidak dikenali: " & inside)
            If Not IsPathInsideFolder(inside, root & "\") OrElse Not IsPathInsideFolder(inside, root.Replace("\"c, "/"c) & "/") Then
                Throw New InvalidOperationException("Folder dengan garis miring penutup tidak dikenali: " & inside)
            End If
        Next
        For Each outside In {
            "C:\Users\Kasir\AppData\Local\GamaPrintAgent2\current\GamaPOS.exe",
            "C:\Users\Kasir\AppData\Local\GamaPrintAgent.old\Update.exe",
            "C:\Users\Kasir\AppData\Local\GamaPrintAgent",
            "C:\Users\Kasir\AppData\Local\GamaPrintAgent\",
            "C:\Users\Kasir\AppData\Local\Google\Chrome\Application\chrome.exe",
            "C:\Windows\System32\spoolsv.exe",
            "D:\Users\Kasir\AppData\Local\GamaPrintAgent\current\GamaPOS.exe",
            "GamaPrintAgent\current\GamaPOS.exe",
            "", "   ", Nothing}
            If IsPathInsideFolder(outside, root) Then Throw New InvalidOperationException("Jalur di luar folder dianggap di dalam: " & If(outside, "(kosong)"))
        Next
        For Each emptyFolder In {"", "   ", "\", "/", Nothing}
            If IsPathInsideFolder(root & "\current\GamaPOS.exe", emptyFolder) Then
                Throw New InvalidOperationException("Folder kosong tidak boleh memuat apa pun.")
            End If
        Next
    End Sub

    Private Sub CheckInstallFolderScan()
        Dim root As String = "C:\Users\Kasir\AppData\Local\GamaPrintAgent"
        Dim agent As New RunningProcess With {.ProcessId = 100, .ExePath = root & "\current\GamaPrintAgent.SpikeTransport.exe"}
        Dim chrome As New RunningProcess With {.ProcessId = 200, .ExePath = "C:\Program Files\Google\Chrome\Application\chrome.exe"}
        Dim window As New RunningProcess With {.ProcessId = 300, .ExePath = root & "\current\GamaPOS.exe"}
        Dim secondAgent As New RunningProcess With {.ProcessId = 400, .ExePath = root & "\current\GamaPrintAgent.SpikeTransport.exe"}
        Dim installer As New RunningProcess With {.ProcessId = 500, .ExePath = root & "\setup\TM-U220-golden.exe"}
        Dim unreadable As New RunningProcess With {.ProcessId = 4, .ExePath = Nothing}

        ' Hanya agen sendiri: aman.
        Dim scan As InstallFolderScan = ScanInstallFolder({agent, chrome, unreadable, Nothing}, root, 100)
        If Not scan.Ok OrElse scan.Others.Count <> 0 Then Throw New InvalidOperationException("Agen sendiri terhitung program lain.")

        ' Program kedua, agen kedua, dan installer driver dari folder pemasangan = program lain.
        scan = ScanInstallFolder({chrome, agent, window, secondAgent, installer}, root, 100)
        If Not scan.Ok OrElse Not scan.Others.Select(Function(p) p.ProcessId).SequenceEqual({300, 400, 500}) Then
            Throw New InvalidOperationException("Program lain dari folder pemasangan tidak terhitung.")
        End If

        ' Agen sendiri dikenali dari nomor proses, bukan nama berkas.
        scan = ScanInstallFolder({agent, secondAgent}, root, 400)
        If Not scan.Ok OrElse scan.Others.Count <> 1 OrElse scan.Others(0).ProcessId <> 100 Then
            Throw New InvalidOperationException("Agen sendiri tidak dikenali dari nomor prosesnya.")
        End If

        ' Agen sendiri tidak ditemukan di folder (daftar kosong, jalur tidak cocok, folder salah): tidak bisa dipercaya.
        For Each untrusted In {
            ScanInstallFolder(Array.Empty(Of RunningProcess)(), root, 100),
            ScanInstallFolder(Nothing, root, 100),
            ScanInstallFolder({chrome, window}, root, 100),
            ScanInstallFolder({agent, window}, "", 100),
            ScanInstallFolder({agent, window}, "C:\Lain", 100)}
            If untrusted.Ok Then Throw New InvalidOperationException("Daftar proses tanpa agen sendiri dianggap terpercaya.")
        Next
        ' ... dan pada pemeriksaan berkala keadaan itu tidak memasang.
        Dim facts As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        Dim lost As InstallFolderScan = ScanInstallFolder({chrome}, root, 100)
        facts.ProcessScanOk = lost.Ok
        facts.OtherProcessCount = lost.Others.Count
        ExpectDecision("agen sendiri tidak terlihat, berkala", facts, UpdateApplyDecision.ProcessScanFailed)
        ' Saat baru menyala: tetap memasang bila tidak ada program lain yang terlihat; program lain
        ' yang terlihat di folder pemasangan tetap menahan walau agen tidak mengenali dirinya.
        facts.Trigger = UpdateApplyTrigger.Startup
        ExpectDecision("agen sendiri tidak terlihat, baru menyala", facts, UpdateApplyDecision.Apply)
        lost = ScanInstallFolder({chrome, window}, root, 100)
        facts.ProcessScanOk = lost.Ok
        facts.OtherProcessCount = lost.Others.Count
        ExpectDecision("agen sendiri tidak terlihat tetapi jendela terlihat, baru menyala", facts, UpdateApplyDecision.OtherProcessRunning)
    End Sub

    ' Folder pemasangan diseragamkan ke bentuk jalur daftar proses, supaya agen selalu
    ' mengenali dirinya (kalau tidak: daftar dianggap tidak terpercaya dan tidak pernah memasang).
    Private Sub CheckAlignInstallFolder()
        Dim root As String = "C:\Users\Kasir\AppData\Local\GamaPrintAgent"
        Dim launched As String = root & "\current\GamaPrintAgent.SpikeTransport.exe"
        For Each scenario In {
            (Name:="bentuk sama", Listed:=launched, Expected:=root),
            (Name:="beda huruf besar", Listed:=launched.ToUpperInvariant(), Expected:=root),
            (Name:="profil lewat tautan folder", Listed:="D:\Profil\Kasir\AppData\Local\GamaPrintAgent\current\GamaPrintAgent.SpikeTransport.exe",
             Expected:="D:\Profil\Kasir\AppData\Local\GamaPrintAgent"),
            (Name:="nama pendek", Listed:="C:\Users\KASIRT~1\AppData\Local\GamaPrintAgent\current\GamaPrintAgent.SpikeTransport.exe",
             Expected:="C:\Users\KASIRT~1\AppData\Local\GamaPrintAgent"),
            (Name:="ekor berbeda", Listed:="D:\Lain\agen.exe", Expected:=root),
            (Name:="hanya ekor", Listed:="\current\GamaPrintAgent.SpikeTransport.exe", Expected:=root),
            (Name:="tidak terbaca", Listed:="", Expected:=root),
            (Name:="tidak ada", Listed:=CType(Nothing, String), Expected:=root)}
            Dim aligned As String = AlignInstallFolder(root, launched, scenario.Listed)
            If aligned <> scenario.Expected Then
                Throw New InvalidOperationException("Folder pemasangan (" & scenario.Name & "): " & aligned & " != " & scenario.Expected)
            End If
            ' Sesudah diseragamkan, agen mengenali dirinya dan program kedua tetap terhitung.
            If Not String.IsNullOrEmpty(scenario.Listed) AndAlso scenario.Expected <> root Then
                Dim second As New RunningProcess With {.ProcessId = 2, .ExePath = scenario.Expected & "\current\GamaPOS.exe"}
                Dim scan As InstallFolderScan = ScanInstallFolder(
                    {New RunningProcess With {.ProcessId = 1, .ExePath = scenario.Listed}, second}, aligned, 1)
                If Not scan.Ok OrElse scan.Others.Count <> 1 Then
                    Throw New InvalidOperationException("Sesudah diseragamkan agen tidak mengenali dirinya: " & scenario.Name)
                End If
            End If
        Next
        ' Jalur agen "seperti dinyalakan" di luar folder pemasangan: tidak ada yang bisa diturunkan.
        If AlignInstallFolder(root, "E:\Lain\current\GamaPrintAgent.SpikeTransport.exe",
                              "D:\Profil\GamaPrintAgent\current\GamaPrintAgent.SpikeTransport.exe") <> root OrElse
           AlignInstallFolder(root, Nothing, launched) <> root Then
            Throw New InvalidOperationException("Folder pemasangan diturunkan dari jalur yang tidak berhubungan.")
        End If
    End Sub

    Private Sub CheckUpdateUrl()
        If UpdateUrlVariable <> "GAMA_AGENT_UPDATE_URL" Then Throw New InvalidOperationException("Nama variabel alamat pembaruan uji berubah.")
        For Each unset In {Nothing, "", "   ", vbTab}
            Dim url As String = "sisa"
            If ResolveUpdateUrlOverride(unset, url) <> UpdateUrlOverride.NotSet OrElse url IsNot Nothing Then
                Throw New InvalidOperationException("Variabel kosong tidak dianggap tidak terisi.")
            End If
        Next
        For Each scenario In {
            (Raw:="http://localhost:9120/", Url:="http://localhost:9120/"),
            (Raw:="http://127.0.0.1:9120/feed", Url:="http://127.0.0.1:9120/feed"),
            (Raw:="http://[::1]:9120/feed/", Url:="http://[::1]:9120/feed/"),
            (Raw:="https://localhost/releases", Url:="https://localhost/releases"),
            (Raw:="  http://127.0.0.1:9120  ", Url:="http://127.0.0.1:9120/"),
            (Raw:="HTTP://LOCALHOST:9120/Feed", Url:="http://localhost:9120/Feed"),
            (Raw:="http://127.0.0.1", Url:="http://127.0.0.1/"),
            (Raw:="https://[::1]/", Url:="https://[::1]/"),
            (Raw:="http://LocalHost:9120", Url:="http://localhost:9120/"),
            (Raw:="http://localhost:9120/paket/uji?a=1", Url:="http://localhost:9120/paket/uji?a=1")}
            Dim url As String = Nothing
            If ResolveUpdateUrlOverride(scenario.Raw, url) <> UpdateUrlOverride.Accepted OrElse url <> scenario.Url Then
                Throw New InvalidOperationException("Alamat komputer sendiri ditolak: " & scenario.Raw & " -> " & If(url, "(kosong)"))
            End If
            ' Teks yang diserahkan ke Velopack: selalu berawalan skema + host komputer sendiri, tanpa "@".
            If Not HasLoopbackPrefix(url) OrElse url.Contains("@") OrElse url.Contains("\") Then
                Throw New InvalidOperationException("Alamat keluaran bukan ke komputer sendiri: " & url)
            End If
        Next
        ' Ditolak. Daftar kedua berisi bentuk yang ditafsirkan BERBEDA antar pengurai alamat
        ' (.NET Framework 4.8 milik agen vs .NET modern vs pengurai lain): semuanya ditolak lewat
        ' pemeriksaan teks, jadi harapannya sama di runtime mana pun uji ini berjalan.
        Dim fullWidthL As String = ChrW(&HFF4C)          ' huruf "l" lebar-penuh
        Dim ideographicDot As String = ChrW(&H3002)      ' titik ideografis, disamakan dengan "." oleh aturan nama domain
        For Each rejected In {
            "https://github.com/GamaTriTunggal/gamapos-print-agent",
            "https://app.gamapos.id/update",
            "http://192.168.1.10:9120/",
            "http://10.0.0.5/",
            "http://localhost.evil.example/",
            "http://127.0.0.1.evil.example/",
            "http://evil.example/localhost",
            "http://evil.example/?host=127.0.0.1",
            "http://localhost@evil.example/",
            "http://user:pass@localhost:9120/",
            "http://127.0.0.2:9120/",
            "http://0.0.0.0:9120/",
            "http://mesin-kasir:9120/",
            "ftp://localhost/feed",
            "file:///C:/feed",
            "C:\feed",
            "\\server\feed",
            "localhost:9120",
            "//localhost:9120/",
            "/feed",
            "bukan alamat",
            "http://localhost\@evil.example/",
            "http://localhost:9120\@evil.example/",
            "http://localhost/\..\@evil.example",
            "http://@localhost/",
            "http://@localhost:9120/",
            "http://localhost:9120@evil.example/",
            "https://localhost:443@evil.example/",
            "http://localhost/feed@evil.example",
            "HTTP://LOCALHOST@EVIL.EXAMPLE/",
            "http://127.1/",
            "http://127.0.1/",
            "http://2130706433/",
            "http://0x7f.0.0.1/",
            "http://0x7f000001/",
            "http://0177.0.0.1/",
            "http://127.000.000.001/",
            "http://localhost./",
            "http://localhost.:9120/",
            "http://[::ffff:127.0.0.1]/",
            "http://[0:0:0:0:0:0:0:1]/",
            "http://[0000:0000:0000:0000:0000:0000:0000:0001]:9120/",
            "http://[::1%25eth0]/",
            "http://[::1].evil.example/",
            "http://[::1]evil.example/",
            "http://localhost:/",
            "http://localhost:80a/",
            "http://localhost:9120.evil.example/",
            "http://localhost:-1/",
            "http://localhost?x=1",
            "http://localhost#x",
            "http://localhost%2eevil.example/",
            "http://localhost%00.evil.example/",
            "http://127.0.0.1%2f.evil.example/",
            "http://127.0.0.1:9120 /feed",
            "http://localhost /",
            "http:/localhost/",
            "http:localhost",
            "http:///localhost/",
            "http://http://localhost/",
            "http://localhost" & vbTab & ".evil.example/",
            "http://localhost" & vbCr & vbLf & ".evil.example/",
            "http://" & fullWidthL & "ocalhost/",
            "http://localhost" & ideographicDot & "evil.example/",
            "http://localhost:9120/paket/" & ChrW(&HE9)}
            Dim url As String = "sisa"
            If ResolveUpdateUrlOverride(rejected, url) <> UpdateUrlOverride.Rejected OrElse url IsNot Nothing Then
                Throw New InvalidOperationException("Alamat di luar komputer sendiri diterima: " & rejected)
            End If
        Next

        ' Pemeriksaan teks itu sendiri (tanpa pengurai).
        For Each loopback In {
            "http://localhost", "http://localhost/", "http://localhost:1", "http://localhost:9120/x",
            "https://127.0.0.1", "HTTPS://127.0.0.1:443/", "http://[::1]", "http://[::1]:9120/feed/"}
            If Not HasLoopbackPrefix(loopback) Then Throw New InvalidOperationException("Awalan komputer sendiri tidak dikenali: " & loopback)
        Next
        For Each foreign In {
            Nothing, "", "localhost", "http://", "http://localhos", "http://localhostx/", "http://localhost.", "http://localhost:",
            "http://localhost:x", "http://localhost:12x", "http://localhost:12?x", "http://127.0.0.10/", "http://127.0.0.1.1/",
            "http://[::1", "http://[::12]/", "ws://localhost/", "ftp://127.0.0.1/"}
            If HasLoopbackPrefix(foreign) Then Throw New InvalidOperationException("Awalan asing dianggap komputer sendiri: " & If(foreign, "(kosong)"))
        Next
    End Sub

    ' Keadaan yang memenuhi semua syarat untuk pemicu itu.
    Private Function Safe(trigger As UpdateApplyTrigger) As UpdateApplyFacts
        Return New UpdateApplyFacts With {
            .Trigger = trigger, .IsPrimaryInstance = True, .HasPendingUpdate = True, .RestartedByUpdater = False,
            .LastApplyFailed = False, .WithdrawnBySource = False,
            .DownloadInProgress = False, .SetupRunning = False, .IdleTime = TimeSpan.FromMinutes(10),
            .WindowOpenedAtStartup = False, .ProcessScanOk = True, .OtherProcessCount = 0}
    End Function

    Private Sub ExpectDecision(name As String, facts As UpdateApplyFacts, expected As UpdateApplyDecision)
        Dim actual As UpdateApplyDecision = DecideUpdateApply(facts)
        If actual <> expected Then
            Throw New InvalidOperationException(name & ": " & actual.ToString() & " != " & expected.ToString() & " (" & Describe(facts) & ")")
        End If
    End Sub

    Private Function Describe(f As UpdateApplyFacts) As String
        Return f.Trigger.ToString() & " primary=" & f.IsPrimaryInstance & " pending=" & f.HasPendingUpdate &
            " restarted=" & f.RestartedByUpdater & " failed=" & f.LastApplyFailed & " withdrawn=" & f.WithdrawnBySource &
            " downloading=" & f.DownloadInProgress & " setup=" & f.SetupRunning &
            " idle=" & f.IdleTime.ToString() & " windowOpened=" & f.WindowOpenedAtStartup &
            " scanOk=" & f.ProcessScanOk & " others=" & f.OtherProcessCount
    End Function
End Module
