' Jalur data jendela GamaPOS (DA-14, papan gamapos-go-2 `board-desktop-app`).
'
' Semuanya di %LOCALAPPDATA%\GamaPrintAgent\ — folder pemasangan Velopack sekaligus folder data agen.
' Folder exe (`current\`) DIGANTI tiap pembaruan, jadi tidak ada yang disimpan di samping exe:
' tempat simpan bawaan WebView2 (di samping exe) sengaja tidak dipakai, supaya login bertahan lintas
' pembaruan. Karena masih di dalam folder pemasangan, data jendela ikut terhapus saat aplikasi dicopot.
Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Text

Friend Module WindowPaths

    Friend Const TestSettingsFileName As String = "window-test-settings.txt"

    Friend Function DataRoot() As String
        Return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GamaPrintAgent")
    End Function

    ' Folder data WebView2 (kuki login, simpanan halaman): %LOCALAPPDATA%\GamaPrintAgent\window\
    Friend Function UserDataFolder() As String
        Dim folder As String = Path.Combine(DataRoot(), "window")
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Friend Function LogFolder() As String
        Dim folder As String = Path.Combine(DataRoot(), "logs")
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Friend Function TestSettingsPath() As String
        Return Path.Combine(DataRoot(), TestSettingsFileName)
    End Function

    ' Setelan uji dibaca SEKALI saat jendela dinyalakan. Berkas tidak ada = semua bawaan. Berkas yang
    ' tidak terbaca atau terlalu besar diperlakukan sebagai "ada tetapi kosong" (judul tetap menandai).
    Friend Function LoadTestSettings() As WindowTestSettings
        Dim text As String = Nothing
        Try
            Dim file As New FileInfo(TestSettingsPath())
            If file.Exists Then
                text = ""
                If file.Length <= 16 * 1024 Then text = System.IO.File.ReadAllText(file.FullName, Encoding.UTF8)
            End If
        Catch
            text = ""
        End Try
        Return WindowRules.ParseTestSettings(text)
    End Function

End Module
