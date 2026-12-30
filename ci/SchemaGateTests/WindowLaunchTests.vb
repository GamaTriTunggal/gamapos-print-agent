' DA-11 (gamapos-go-2 papan board-desktop-app): kapan exe agen membuka jendela GamaPOS.
' Yang diuji fungsi murni WindowLaunchGate.vb atas SEMUA kombinasi fakta, lalu tujuh baris tabel
' DA-11 satu per satu. Bukti di mesin uji Windows (ikon sungguhan, Velopack sungguhan) = butir papan.
'
' Berkas ini dibangun DUA kali: ci/SchemaGateTests (.NET 8) dan ci/UpdateGateNet48Tests
' (.NET Framework 4.8 = runtime agen).
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Runtime.InteropServices

Module WindowLaunchTests

    Private Const Exe As String = "C:\Users\kasir\AppData\Local\GamaPrintAgent\current\GamaPrintAgent.SpikeTransport.exe"

    Friend Sub Run()
        CheckEveryCombination()
        CheckBoardTable()
        CheckAutoStartCommand()
        Console.WriteLine("Window launch gate (DA-11) on " & RuntimeInformation.FrameworkDescription &
                          ": every fact combination, the seven board rows, and the autostart entry with and without the window passed (not a Windows run).")
    End Sub

    Private Function Facts(installed As Boolean, restarted As Boolean, firstRun As Boolean, ParamArray extra As String()) As WindowLaunchFacts
        Dim args As New List(Of String) From {Exe}
        If extra IsNot Nothing Then args.AddRange(extra)
        Return New WindowLaunchFacts With {
            .WindowInstalled = installed, .RestartedByUpdater = restarted, .FirstRun = firstRun,
            .CommandLineArgs = args.ToArray()}
    End Function

    ' Aturan ditulis ulang secara terpisah: jendela dibuka HANYA bila exe jendela ada, tidak ada
    ' argumen apa pun, dan proses ini tidak dinyalakan ulang oleh Velopack.
    Private Sub CheckEveryCombination()
        Dim flags As Boolean() = {False, True}
        Dim argumentSets As String()() = {
            New String() {},
            New String() {""},
            New String() {"   "},
            New String() {"--autostart"},
            New String() {"--AutoStart"},
            New String() {"--update-attempted=1.6.1"},
            New String() {"--UPDATE-ATTEMPTED=1.6.0-trial.9.2"},
            New String() {"--update-attempted="},
            New String() {"--autostart", "--update-attempted=1.6.1"},
            New String() {"--veloapp-install", "1.6.0"},
            New String() {"--veloapp-updated", "1.6.0"},
            New String() {"--veloapp-obsolete", "1.5.1"},
            New String() {"--veloapp-uninstall", "1.6.0"},
            New String() {"--veloapp-install"},
            New String() {"--squirrel-firstrun"},
            New String() {"--hold"},
            New String() {"C:\berkas.txt"}}
        Dim total As Integer = 0
        Dim opened As Integer = 0
        For Each installed In flags
            For Each restarted In flags
                For Each firstRun In flags
                    For Each extra In argumentSets
                        Dim hasArgument As Boolean = False
                        For Each a As String In extra
                            If a.Trim() <> "" Then hasArgument = True
                        Next
                        Dim expected As Boolean = installed AndAlso Not restarted AndAlso Not hasArgument
                        Dim decision As WindowLaunchDecision = DecideWindowLaunch(Facts(installed, restarted, firstRun, extra))
                        If ShouldOpenWindow(decision) <> expected Then
                            Throw New InvalidOperationException("Keputusan buka jendela salah: installed=" & installed & " restarted=" & restarted &
                                " firstRun=" & firstRun & " args=[" & String.Join(" ", extra) & "] -> " & decision.ToString())
                        End If
                        ' Tanpa exe jendela alasannya selalu satu, apa pun fakta lainnya.
                        If Not installed AndAlso decision <> WindowLaunchDecision.SkipWindowNotInstalled Then
                            Throw New InvalidOperationException("Tanpa exe jendela alasannya harus SkipWindowNotInstalled: " & decision.ToString())
                        End If
                        If expected AndAlso decision <> If(firstRun, WindowLaunchDecision.OpenFirstRun, WindowLaunchDecision.OpenIconClick) Then
                            Throw New InvalidOperationException("Alasan membuka salah: " & decision.ToString())
                        End If
                        total += 1
                        If expected Then opened += 1
                    Next
                Next
            Next
        Next
        ' 2 x 2 x 2 x 17 = 136; yang membuka: exe ada, bukan nyala ulang, tiga set tanpa argumen
        ' (kosong, "", spasi) x dua nilai nyala pertama = 6.
        If total <> 136 OrElse opened <> 6 Then
            Throw New InvalidOperationException("Jumlah kombinasi keputusan jendela berubah: " & total & " / " & opened)
        End If
        If DecideWindowLaunch(Nothing) <> WindowLaunchDecision.SkipWindowNotInstalled OrElse
           DecideWindowLaunch(New WindowLaunchFacts With {.WindowInstalled = True}) <> WindowLaunchDecision.OpenIconClick OrElse
           DecideWindowLaunch(New WindowLaunchFacts With {.WindowInstalled = True, .CommandLineArgs = New String() {}}) <> WindowLaunchDecision.OpenIconClick Then
            Throw New InvalidOperationException("Fakta kosong atau tanpa argumen tidak diputuskan dengan benar.")
        End If
    End Sub

    ' Tujuh baris tabel DA-11. Keputusan agen sama untuk agen pertama dan kedua; "agen tetap satu"
    ' dan "jendela yang ada tampil ke depan" dijaga kunci agen tunggal dan kunci jendela tunggal.
    Private Sub CheckBoardTable()
        Dim rows As (Name As String, Facts As WindowLaunchFacts, Expected As WindowLaunchDecision)() = {
            ("agen hidup, ikon diklik", Facts(True, False, False), WindowLaunchDecision.OpenIconClick),
            ("agen mati, ikon diklik", Facts(True, False, False), WindowLaunchDecision.OpenIconClick),
            ("Windows baru masuk", Facts(True, False, False, "--autostart"), WindowLaunchDecision.SkipAutoStart),
            ("nyala ulang sesudah pembaruan (agen baru)", Facts(True, True, False, "--update-attempted=1.6.1"), WindowLaunchDecision.SkipRestartedByUpdater),
            ("nyala ulang sesudah pembaruan, tanda Velopack saja", Facts(True, True, False), WindowLaunchDecision.SkipRestartedByUpdater),
            ("nyala ulang sesudah pembaruan, titipan versi saja", Facts(True, False, False, "--update-attempted=1.6.1"), WindowLaunchDecision.SkipRestartedByUpdater),
            ("installer selesai", Facts(True, False, True), WindowLaunchDecision.OpenFirstRun),
            ("jendela sudah terbuka, ikon diklik lagi", Facts(True, False, False), WindowLaunchDecision.OpenIconClick),
            ("agen 1.5.1 diperbarui: dinyalakan ulang Velopack tanpa argumen", Facts(True, True, False), WindowLaunchDecision.SkipRestartedByUpdater),
            ("kait pasang Velopack", Facts(True, False, False, "--veloapp-install", "1.6.0"), WindowLaunchDecision.SkipLifecycleHook),
            ("kait copot Velopack", Facts(True, False, False, "--veloapp-uninstall", "1.6.0"), WindowLaunchDecision.SkipLifecycleHook),
            ("argumen lain", Facts(True, False, False, "--hold"), WindowLaunchDecision.SkipOtherArgument),
            ("masuk Windows sesudah pembaruan yang dipasang saat menyala", Facts(True, True, False, "--autostart"), WindowLaunchDecision.SkipRestartedByUpdater),
            ("paket tanpa jendela, ikon diklik", Facts(False, False, False), WindowLaunchDecision.SkipWindowNotInstalled),
            ("paket tanpa jendela, installer selesai", Facts(False, False, True), WindowLaunchDecision.SkipWindowNotInstalled)}
        For Each row In rows
            Dim actual As WindowLaunchDecision = DecideWindowLaunch(row.Facts)
            If actual <> row.Expected Then
                Throw New InvalidOperationException("DA-11 '" & row.Name & "': " & actual.ToString() & " != " & row.Expected.ToString())
            End If
        Next
        If WindowExeName <> "GamaPOS.exe" Then Throw New InvalidOperationException("Nama exe jendela berubah: " & WindowExeName)
    End Sub

    Private Sub CheckAutoStartCommand()
        ' Tanpa jendela: isi catatan nyala otomatis sama persis dengan agen 1.5.1 (jalur dalam tanda kutip).
        If AutoStartCommand(Exe, False) <> """" & Exe & """" Then
            Throw New InvalidOperationException("Catatan nyala otomatis tanpa jendela berubah: " & AutoStartCommand(Exe, False))
        End If
        Dim withWindow As String = AutoStartCommand(Exe, True)
        If withWindow <> """" & Exe & """ --autostart" Then
            Throw New InvalidOperationException("Catatan nyala otomatis dengan jendela salah: " & withWindow)
        End If
        ' Catatan itu, bila dijalankan Windows, menghasilkan argumen yang membuat jendela TIDAK dibuka.
        Dim tail As String = withWindow.Substring(("""" & Exe & """").Length).Trim()
        If DecideWindowLaunch(Facts(True, False, False, tail)) <> WindowLaunchDecision.SkipAutoStart Then
            Throw New InvalidOperationException("Tanda catatan nyala otomatis tidak dikenali keputusan jendela.")
        End If
        ' Catatan lama tanpa tanda (ditulis agen 1.5.1) = klik ikon: itu sebabnya ditulis ulang tiap menyala.
        If DecideWindowLaunch(Facts(True, False, False)) <> WindowLaunchDecision.OpenIconClick Then
            Throw New InvalidOperationException("Nyala tanpa tanda harus membuka jendela.")
        End If
    End Sub

End Module
