' Hal yang harus SAMA di dua program satu paket: agen cetak dan jendela GamaPOS (papan gamapos-go-2
' `board-desktop-app`, Tahap 3). Berkas ini dibangun ke dalam keduanya (PosWindow.vbproj menautkannya),
' jadi nama kunci, nama exe, dan jalur folder data jendela tidak ditulis dua kali.
'
' Tanpa WinForms, tanpa registry, tanpa Velopack: teruji di ci/SchemaGateTests dan ci/UpdateGateNet48Tests.
Option Strict On
Option Explicit On

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Threading

Friend Module SharedInstall

    ' Exe agen = program utama paket, di folder yang sama dengan exe jendela (`current\`).
    Friend Const AgentExeName As String = "GamaPrintAgent.SpikeTransport.exe"

    ' Kunci agen tunggal (per sesi pengguna Windows). Ada = agen hidup.
    Friend Const AgentInstanceMutexName As String = "GamaPrintAgent_SingleInstance_9111"

    ' DA-31: argumen yang diberikan jendela saat menyalakan agen (WindowLaunchGate.DecideWindowLaunch).
    Friend Const StartedByWindowArgument As String = "--started-by-window"

    ' Folder milik jendela: %LOCALAPPDATA%\GamaPOS. Sengaja DI LUAR folder pemasangan
    ' %LOCALAPPDATA%\GamaPrintAgent, yang dikosongkan Setup.exe bila dijalankan di atas pemasangan lama
    ' (P-1202): login kasir harus selamat. "" bila folder profil tidak diketahui.
    Friend Function WindowRoot(localAppData As String) As String
        If String.IsNullOrWhiteSpace(localAppData) Then Return ""
        Return Path.Combine(localAppData, "GamaPOS")
    End Function

    ' Folder data WebView2 (kuki login, simpanan halaman).
    Friend Function WindowDataFolder(localAppData As String) As String
        Dim root As String = WindowRoot(localAppData)
        If root = "" Then Return ""
        Return Path.Combine(root, "window")
    End Function

    ' Aplikasi dicopot: folder data jendela dihapus, karena berisi sesi login. Velopack sudah mematikan
    ' jendela sebelum kait copot, tetapi proses WebView2 (exe-nya di luar folder pemasangan) baru berakhir
    ' sesudahnya dan masih memegang berkasnya sesaat; karena itu dicoba ulang sampai `timeout`.
    ' Folder induknya ikut dihapus hanya bila sudah kosong. True = folder data tidak ada lagi.
    Friend Function RemoveWindowData(localAppData As String, timeout As TimeSpan) As Boolean
        Dim folder As String = WindowDataFolder(localAppData)
        If folder = "" Then Return False
        Dim clock As Stopwatch = Stopwatch.StartNew()
        Do
            Try
                If Directory.Exists(folder) Then Directory.Delete(folder, True)
                Exit Do
            Catch ex As Exception When TypeOf ex Is IOException OrElse TypeOf ex Is UnauthorizedAccessException
                If clock.Elapsed >= timeout Then Return False
            End Try
            Thread.Sleep(250)
        Loop
        Try
            Directory.Delete(WindowRoot(localAppData), False)
        Catch
            ' masih berisi hal lain (setelan uji mesin uji) atau memang tidak ada
        End Try
        Return True
    End Function

End Module
