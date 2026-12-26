' DA-04 / DA-08 (gamapos-go-2 papan board-desktop-app): pembaruan agen hanya
' terpasang saat aman, dan alamat pembaruan uji hanya boleh ke komputer itu
' sendiri. Yang diuji di sini fungsi murni UpdateGate.vb (tanpa Velopack, tanpa
' daftar proses Windows), ditambah satu uji daftar proses SUNGGUHAN di Windows
' (InstallFolderProcesses.vb). Bukti pembaruan di mesin uji Windows = butir papan
' tersendiri.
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
        CheckPathInsideFolder()
        CheckInstallFolderScan()
        CheckAlignInstallFolder()
        CheckUpdateUrl()
        Console.WriteLine("Update gate (DA-04/DA-08): apply decision over every fact combination, reasons, install-folder scan and loopback-only update URL passed (not a Windows update run).")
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
        Dim ownId As Integer = Environment.ProcessId
        Dim ownPath As String = InstallFolderProcesses.NormalizePath(Environment.ProcessPath)
        Dim folder As String = IO.Path.GetDirectoryName(ownPath)

        Dim snapshot As List(Of RunningProcess) = InstallFolderProcesses.Snapshot()
        Dim own As RunningProcess = snapshot.FirstOrDefault(Function(p) p.ProcessId = ownId)
        If own Is Nothing OrElse Not String.Equals(own.ExePath, ownPath, StringComparison.OrdinalIgnoreCase) Then
            Throw New InvalidOperationException("Jalur proses uji sendiri tidak terbaca: " & If(own Is Nothing, "(tidak ada)", own.ExePath) & " != " & ownPath)
        End If
        If snapshot.Count < 5 Then Throw New InvalidOperationException("Daftar proses terlalu pendek: " & snapshot.Count)
        If Not ScanInstallFolder(snapshot, folder, ownId).Ok Then
            Throw New InvalidOperationException("Proses uji sendiri tidak dikenali di foldernya: " & folder)
        End If

        ' Dijalankan lewat apphost (bawaan `dotnet run`) atau lewat dotnet.exe + dll.
        Dim startInfo As New ProcessStartInfo(Environment.ProcessPath) With {.UseShellExecute = False, .CreateNoWindow = True}
        If IO.Path.GetFileNameWithoutExtension(ownPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase) Then
            startInfo.ArgumentList.Add(Reflection.Assembly.GetEntryAssembly().Location)
        End If
        startInfo.ArgumentList.Add(HoldArgument)
        Dim childId As Integer
        Using child As Process = Process.Start(startInfo)
            childId = child.Id
            Try
                If Not WaitUntil(Function() OthersInFolder(folder, ownId).Contains(childId)) Then
                    Throw New InvalidOperationException("Program kedua dari folder yang sama tidak terlihat sebagai program lain.")
                End If
            Finally
                Try
                    child.Kill()
                    child.WaitForExit(10000)
                Catch
                End Try
            End Try
        End Using
        If Not WaitUntil(Function() Not OthersInFolder(folder, ownId).Contains(childId)) Then
            Throw New InvalidOperationException("Program kedua masih terhitung sesudah dimatikan.")
        End If
        Console.WriteLine("Install-folder process scan (DA-04): own process recognised, second process from the same folder seen and gone after exit (" & snapshot.Count & " processes read).")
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

    ' Seluruh kombinasi fakta dibandingkan dengan aturan papan yang ditulis ulang
    ' secara terpisah: memasang HANYA bila agen pertama, ada paket terunduh, tidak
    ' sedang mengunduh, Pasang otomatis diam, daftar proses terbaca, tidak ada
    ' program lain dari folder pemasangan, dan (baru menyala: bukan dinyalakan
    ' ulang oleh Velopack | berkala: menganggur >= 10 menit).
    Private Sub CheckEveryCombination()
        Dim flags As Boolean() = {False, True}
        Dim idles As TimeSpan() = {
            TimeSpan.Zero, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(10) - TimeSpan.FromMilliseconds(1),
            TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(11), TimeSpan.FromDays(3)}
        Dim counts As Integer() = {0, 1, 2}
        Dim total As Integer = 0
        Dim applied As Integer = 0
        For Each trigger In {UpdateApplyTrigger.Startup, UpdateApplyTrigger.Periodic}
            For Each primary In flags
                For Each pending In flags
                    For Each restarted In flags
                        For Each downloading In flags
                            For Each setup In flags
                                For Each idle In idles
                                    For Each scanOk In flags
                                        For Each others In counts
                                            Dim facts As New UpdateApplyFacts With {
                                                .Trigger = trigger, .IsPrimaryInstance = primary, .HasPendingUpdate = pending,
                                                .RestartedByUpdater = restarted, .DownloadInProgress = downloading,
                                                .SetupRunning = setup, .IdleTime = idle, .ProcessScanOk = scanOk,
                                                .OtherProcessCount = others}
                                            Dim timing As Boolean = If(trigger = UpdateApplyTrigger.Startup,
                                                                       Not restarted, idle >= TimeSpan.FromMinutes(10))
                                            Dim expected As Boolean = primary AndAlso pending AndAlso Not downloading AndAlso
                                                Not setup AndAlso scanOk AndAlso others = 0 AndAlso timing
                                            Dim actual As UpdateApplyDecision = DecideUpdateApply(facts)
                                            If (actual = UpdateApplyDecision.Apply) <> expected Then
                                                Throw New InvalidOperationException("Syarat pasang salah: " & Describe(facts) & " -> " & actual.ToString())
                                            End If
                                            total += 1
                                            If expected Then applied += 1
                                        Next
                                    Next
                                Next
                            Next
                        Next
                    Next
                Next
            Next
        Next
        ' 2 pemicu x 2^5 x 6 lama menganggur x 2 x 3 = 2304; yang boleh memasang:
        ' baru menyala 6 (lama menganggur tidak dihitung) + berkala 2 x 3 (dua nilai "dinyalakan ulang", tiga lama >= 10 menit).
        If total <> 2304 OrElse applied <> 12 Then
            Throw New InvalidOperationException("Jumlah kombinasi syarat pasang berubah: " & total & " / " & applied)
        End If
        If RequiredIdle <> TimeSpan.FromMinutes(10) Then Throw New InvalidOperationException("Lama menganggur bukan 10 menit.")
        If DecideUpdateApply(Nothing) <> UpdateApplyDecision.NoPendingUpdate Then
            Throw New InvalidOperationException("Fakta kosong tidak boleh memasang.")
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
            f.ProcessScanOk = False
            ExpectDecision("daftar proses tidak terbaca " & trigger.ToString(), f, UpdateApplyDecision.ProcessScanFailed)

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

        ' Dinyalakan ulang Velopack: tidak memasang saat menyala (anti berputar), tetapi
        ' pemeriksaan berkala tetap boleh mencoba lagi.
        Dim restarted As UpdateApplyFacts = Safe(UpdateApplyTrigger.Startup)
        restarted.RestartedByUpdater = True
        ExpectDecision("dinyalakan ulang Velopack, baru menyala", restarted, UpdateApplyDecision.RestartedByUpdater)
        restarted.Trigger = UpdateApplyTrigger.Periodic
        ExpectDecision("dinyalakan ulang Velopack, berkala", restarted, UpdateApplyDecision.Apply)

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
        many.DownloadInProgress = True
        many.SetupRunning = True
        many.IdleTime = TimeSpan.Zero
        many.ProcessScanOk = False
        many.OtherProcessCount = 3
        ExpectDecision("urutan: unduh dulu", many, UpdateApplyDecision.DownloadInProgress)
        many.DownloadInProgress = False
        ExpectDecision("urutan: Pasang otomatis", many, UpdateApplyDecision.SetupRunning)
        many.SetupRunning = False
        ExpectDecision("urutan: menganggur", many, UpdateApplyDecision.NotIdle)
        many.IdleTime = TimeSpan.FromHours(1)
        ExpectDecision("urutan: daftar proses", many, UpdateApplyDecision.ProcessScanFailed)
        many.ProcessScanOk = True
        ExpectDecision("urutan: program lain", many, UpdateApplyDecision.OtherProcessRunning)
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
        ' ... dan keadaan itu tidak memasang.
        Dim facts As UpdateApplyFacts = Safe(UpdateApplyTrigger.Periodic)
        Dim lost As InstallFolderScan = ScanInstallFolder({chrome}, root, 100)
        facts.ProcessScanOk = lost.Ok
        facts.OtherProcessCount = lost.Others.Count
        ExpectDecision("agen sendiri tidak terlihat", facts, UpdateApplyDecision.ProcessScanFailed)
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
            (Raw:="HTTP://LOCALHOST:9120/Feed", Url:="http://localhost:9120/Feed")}
            Dim url As String = Nothing
            If ResolveUpdateUrlOverride(scenario.Raw, url) <> UpdateUrlOverride.Accepted OrElse url <> scenario.Url Then
                Throw New InvalidOperationException("Alamat komputer sendiri ditolak: " & scenario.Raw & " -> " & If(url, "(kosong)"))
            End If
        Next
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
            "bukan alamat"}
            Dim url As String = "sisa"
            If ResolveUpdateUrlOverride(rejected, url) <> UpdateUrlOverride.Rejected OrElse url IsNot Nothing Then
                Throw New InvalidOperationException("Alamat di luar komputer sendiri diterima: " & rejected)
            End If
        Next
    End Sub

    ' Keadaan yang memenuhi semua syarat untuk pemicu itu.
    Private Function Safe(trigger As UpdateApplyTrigger) As UpdateApplyFacts
        Return New UpdateApplyFacts With {
            .Trigger = trigger, .IsPrimaryInstance = True, .HasPendingUpdate = True, .RestartedByUpdater = False,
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
            " restarted=" & f.RestartedByUpdater & " downloading=" & f.DownloadInProgress & " setup=" & f.SetupRunning &
            " idle=" & f.IdleTime.ToString() & " scanOk=" & f.ProcessScanOk & " others=" & f.OtherProcessCount
    End Function
End Module
