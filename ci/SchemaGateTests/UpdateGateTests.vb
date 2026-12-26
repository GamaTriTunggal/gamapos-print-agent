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
        CheckIdleClock()
        CheckPathInsideFolder()
        CheckInstallFolderScan()
        CheckAlignInstallFolder()
        CheckUpdateUrl()
        Console.WriteLine("Update gate (DA-04/DA-08) on " & RuntimeInformation.FrameworkDescription & ": apply decision over every fact combination, reasons, failed-apply hold, idle clock, install-folder scan and loopback-only update URL passed (not a Windows update run).")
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
    ' (baru menyala: bukan dinyalakan ulang oleh Velopack | berkala: menganggur
    ' >= 10 menit DAN daftar proses terbaca).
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
                                            For Each scanOk In flags
                                                For Each others In counts
                                                    Dim facts As New UpdateApplyFacts With {
                                                        .Trigger = trigger, .IsPrimaryInstance = primary, .HasPendingUpdate = pending,
                                                        .RestartedByUpdater = restarted, .LastApplyFailed = failed,
                                                        .WithdrawnBySource = withdrawn, .DownloadInProgress = downloading,
                                                        .SetupRunning = setup, .IdleTime = idle, .ProcessScanOk = scanOk,
                                                        .OtherProcessCount = others}
                                                    Dim atStartup As Boolean = (trigger = UpdateApplyTrigger.Startup)
                                                    Dim timing As Boolean = If(atStartup, Not restarted, idle >= TimeSpan.FromMinutes(10))
                                                    Dim folderClear As Boolean = If(atStartup, others = 0, scanOk AndAlso others = 0)
                                                    Dim otherConditions As Boolean = primary AndAlso pending AndAlso Not failed AndAlso
                                                        Not withdrawn AndAlso Not downloading AndAlso Not setup AndAlso timing
                                                    Dim expected As Boolean = otherConditions AndAlso folderClear
                                                    Dim actual As UpdateApplyDecision = DecideUpdateApply(facts)
                                                    If (actual = UpdateApplyDecision.Apply) <> expected Then
                                                        Throw New InvalidOperationException("Syarat pasang salah: " & Describe(facts) & " -> " & actual.ToString())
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
        ' 2 pemicu x 2^7 x 6 lama menganggur x 2 x 3 = 9216. Yang boleh memasang: baru menyala 12
        ' (6 lama menganggur x 2 keadaan daftar; lama menganggur tidak dihitung) + berkala 6 (dua nilai
        ' "dinyalakan ulang" x tiga lama >= 10 menit). Yang membaca daftar proses: 36 + 36.
        If total <> 9216 OrElse applied <> 18 OrElse scanned <> 72 Then
            Throw New InvalidOperationException("Jumlah kombinasi syarat pasang berubah: " & total & " / " & applied & " / " & scanned)
        End If
        If RequiredIdle <> TimeSpan.FromMinutes(10) Then Throw New InvalidOperationException("Lama menganggur bukan 10 menit.")
        If DecideUpdateApply(Nothing) <> UpdateApplyDecision.NoPendingUpdate OrElse NeedsProcessScan(Nothing) Then
            Throw New InvalidOperationException("Fakta kosong tidak boleh memasang.")
        End If
        ' WithScan menyalin semua fakta lain apa adanya.
        Dim original As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        original.RestartedByUpdater = True
        original.OtherProcessCount = 2
        Dim copy As UpdateApplyFacts = original.WithScan(False, 5)
        If copy Is original OrElse copy.ProcessScanOk OrElse copy.OtherProcessCount <> 5 OrElse original.OtherProcessCount <> 2 OrElse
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
        ' Agen dinyalakan ulang Velopack dan paket 1.6.1 masih menunggu: pemasangan 1.6.1 gagal.
        Dim failedVersion As String = FailedApplyVersion(UpdateApplyTrigger.Startup, True, "1.6.1")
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
        Dim nextStart As String = FailedApplyVersion(UpdateApplyTrigger.Startup, False, "1.6.1")
        f = Safe(UpdateApplyTrigger.Startup)
        f.LastApplyFailed = IsHeldVersion(nextStart, "1.6.1")
        If nextStart <> "" Then Throw New InvalidOperationException("Agen yang dinyalakan biasa dianggap gagal memasang.")
        ExpectDecision("gagal: dicoba lagi saat agen dinyalakan berikutnya", f, UpdateApplyDecision.Apply)

        ' Bukan kegagalan: pemasangan berhasil (tidak ada paket menunggu), dan pemeriksaan berkala
        ' tidak pernah menetapkan kegagalan (paket yang terunduh SESUDAH pembaruan berhasil).
        For Each notFailed In {
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, ""),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, Nothing),
            FailedApplyVersion(UpdateApplyTrigger.Startup, True, "   "),
            FailedApplyVersion(UpdateApplyTrigger.Periodic, True, "1.6.1"),
            FailedApplyVersion(UpdateApplyTrigger.Periodic, False, "1.6.1")}
            If notFailed <> "" Then Throw New InvalidOperationException("Keadaan bukan kegagalan dianggap gagal: " & notFailed)
        Next
        If Not IsHeldVersion("1.6.1", " 1.6.1 ") OrElse Not IsHeldVersion("1.6.0-TEST.5.2", "1.6.0-test.5.2") OrElse
           IsHeldVersion("", "") OrElse IsHeldVersion(Nothing, Nothing) OrElse IsHeldVersion("", "1.6.1") OrElse
           IsHeldVersion("1.6.1", "") OrElse IsHeldVersion("1.6.1", "1.6.10") OrElse IsHeldVersion("1.6.1", "1.6.1-test.1") Then
            Throw New InvalidOperationException("Perbandingan versi yang ditahan salah.")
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
            .ProcessScanOk = True, .OtherProcessCount = 0}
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
            " idle=" & f.IdleTime.ToString() & " scanOk=" & f.ProcessScanOk & " others=" & f.OtherProcessCount
    End Function
End Module
