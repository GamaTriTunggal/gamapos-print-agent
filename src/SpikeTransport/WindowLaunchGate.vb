' Kapan exe agen membuka jendela GamaPOS (papan gamapos-go-2 `board-desktop-app`, butir DA-11).
'
' Ikon GamaPOS di Desktop dan Start menunjuk exe AGEN (program utama paket tetap agen cetak).
' Supaya ikon itu membuka jendela kasir, exe agen yang dinyalakan TANPA tanda apa pun menyalakan
' exe jendela — juga bila ia agen kedua, yang sesudah itu keluar seperti biasa. Nyala yang bukan
' karena pengguna mengeklik ikon dikenali dari tandanya dan tidak membuka jendela:
'   - masuk Windows: catatan nyala otomatis menjalankan agen dengan "--autostart" (AutoStart.vb);
'   - sesudah pembaruan: Velopack menyalakan ulang agen dengan tanda VELOPACK_RESTART (kait
'     OnRestarted), dan agen 1.6.0 ke atas juga menitipkan "--update-attempted=<versi>";
'   - jendela yang dibuka selagi agen mati menyalakan agen dengan "--started-by-window" (DA-31);
'   - kait pasang/copot Velopack ("--veloapp-…"): prosesnya berakhir di dalam VelopackApp.Run.
' Nyala pertama sesudah installer selesai (tanda VELOPACK_FIRSTRUN, kait OnFirstRun) tidak membawa
' argumen dan membuka jendela sekali.
'
' Bila exe jendela TIDAK ada di folder exe agen (paket tanpa jendela), tidak ada yang berubah:
' jendela tidak dibuka dan catatan nyala otomatis ditulis tanpa tanda, persis seperti sebelumnya.
'
' Modul ini MURNI (tanpa berkas, tanpa proses, tanpa registry): teruji di ci/SchemaGateTests dan
' ci/UpdateGateNet48Tests. Bagian I/O-nya di WindowLauncher.vb.
Option Strict On
Option Explicit On

Imports System

' Jawaban "buka jendela atau tidak", dengan alasannya (untuk log).
Friend Enum WindowLaunchDecision
    OpenIconClick           ' dinyalakan tanpa tanda: pengguna mengeklik ikon
    OpenFirstRun            ' nyala pertama sesudah installer selesai
    SkipWindowNotInstalled  ' exe jendela tidak ada di folder exe agen
    SkipAutoStart           ' dinyalakan catatan nyala otomatis Windows
    SkipRestartedByUpdater  ' dinyalakan ulang Velopack sesudah (mencoba) memasang pembaruan
    SkipStartedByWindow     ' dinyalakan jendela GamaPOS yang sudah terbuka (DA-31)
    SkipLifecycleHook       ' kait pasang/perbarui/copot Velopack
    SkipOtherArgument       ' argumen lain: bukan klik ikon
End Enum

Friend NotInheritable Class WindowLaunchFacts
    ' Exe jendela ada di folder exe agen.
    Friend Property WindowInstalled As Boolean
    ' Environment.GetCommandLineArgs() (unsur 0 = jalur exe, dilewati).
    Friend Property CommandLineArgs As String()
    ' Kait OnRestarted Velopack terpanggil di proses ini.
    Friend Property RestartedByUpdater As Boolean
    ' Kait OnFirstRun Velopack terpanggil di proses ini.
    Friend Property FirstRun As Boolean
End Class

Friend Module WindowLaunchGate

    ' Nama berkas exe jendela, di folder yang sama dengan exe agen (`current\`).
    Friend Const WindowExeName As String = "GamaPOS.exe"

    ' Tanda pada catatan nyala otomatis Windows (HKCU Run).
    Friend Const AutoStartArgument As String = "--autostart"

    Private ReadOnly LifecycleHookPrefixes As String() = {"--veloapp-", "--squirrel-"}

    ' Urutan pemeriksaan = urutan alasan yang dicatat. Tidak bergantung pada agen pertama/kedua.
    Friend Function DecideWindowLaunch(facts As WindowLaunchFacts) As WindowLaunchDecision
        If facts Is Nothing OrElse Not facts.WindowInstalled Then Return WindowLaunchDecision.SkipWindowNotInstalled
        Dim hasArgument As Boolean = False
        Dim hasAutoStart As Boolean = False
        Dim hasAttempted As Boolean = False
        Dim hasWindow As Boolean = False
        Dim hasHook As Boolean = False
        Dim args As String() = If(facts.CommandLineArgs, New String() {})
        For index As Integer = 1 To args.Length - 1
            Dim arg As String = If(args(index), "").Trim()
            If arg.Length = 0 Then Continue For
            hasArgument = True
            If String.Equals(arg, AutoStartArgument, StringComparison.OrdinalIgnoreCase) Then hasAutoStart = True
            If String.Equals(arg, SharedInstall.StartedByWindowArgument, StringComparison.OrdinalIgnoreCase) Then hasWindow = True
            If arg.StartsWith(UpdateGate.AttemptedVersionArgumentPrefix, StringComparison.OrdinalIgnoreCase) Then hasAttempted = True
            For Each prefix As String In LifecycleHookPrefixes
                If arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then hasHook = True
            Next
        Next
        If hasHook Then Return WindowLaunchDecision.SkipLifecycleHook
        If facts.RestartedByUpdater OrElse hasAttempted Then Return WindowLaunchDecision.SkipRestartedByUpdater
        If hasAutoStart Then Return WindowLaunchDecision.SkipAutoStart
        If hasWindow Then Return WindowLaunchDecision.SkipStartedByWindow
        If hasArgument Then Return WindowLaunchDecision.SkipOtherArgument
        If facts.FirstRun Then Return WindowLaunchDecision.OpenFirstRun
        Return WindowLaunchDecision.OpenIconClick
    End Function

    Friend Function ShouldOpenWindow(decision As WindowLaunchDecision) As Boolean
        Return decision = WindowLaunchDecision.OpenIconClick OrElse decision = WindowLaunchDecision.OpenFirstRun
    End Function

    ' Isi catatan nyala otomatis (HKCU Run). Tanpa jendela: jalur exe dalam tanda kutip saja, sama
    ' dengan agen 1.5.1. Dengan jendela: ditambah tanda, supaya masuk Windows tidak membuka jendela.
    Friend Function AutoStartCommand(exePath As String, windowInstalled As Boolean) As String
        Dim quoted As String = """" & If(exePath, "") & """"
        If Not windowInstalled Then Return quoted
        Return quoted & " " & AutoStartArgument
    End Function

End Module
