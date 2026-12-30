' Jalur data jendela GamaPOS (DA-14, papan gamapos-go-2 `board-desktop-app`).
'
' Data WebView2 (login) di %LOCALAPPDATA%\GamaPOS\window\: bukan di samping exe (`current\` DIGANTI tiap
' pembaruan) dan bukan di %LOCALAPPDATA%\GamaPrintAgent\ (dikosongkan Setup.exe yang dijalankan di atas
' pemasangan lama). Saat aplikasi dicopot folder itu dihapus kait copot agen (SharedInstall.RemoveWindowData).
' Setelan uji di sampingnya, supaya mesin uji tetap ke staging sejak nyala pertama sesudah Setup.exe.
' Catatan jendela tetap bersama catatan agen di %LOCALAPPDATA%\GamaPrintAgent\logs\.
Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Text

Friend Module WindowPaths

    Friend Const TestSettingsFileName As String = "window-test-settings.txt"

    Private Function LocalAppData() As String
        Return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)
    End Function

    ' Folder data WebView2 (kuki login, simpanan halaman).
    Friend Function UserDataFolder() As String
        Dim folder As String = SharedInstall.WindowDataFolder(LocalAppData())
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Friend Function LogFolder() As String
        Dim folder As String = Path.Combine(LocalAppData(), "GamaPrintAgent", "logs")
        Directory.CreateDirectory(folder)
        Return folder
    End Function

    Friend Function TestSettingsPath() As String
        Return Path.Combine(SharedInstall.WindowRoot(LocalAppData()), TestSettingsFileName)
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
