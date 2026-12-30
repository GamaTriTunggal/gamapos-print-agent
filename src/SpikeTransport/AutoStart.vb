' Auto-start saat login user via HKCU\...\Run. Velopack TIDAK mendaftarkan auto-start sendiri
' (hanya bikin shortcut + jalankan sekali setelah install), jadi agent mendaftarkan dirinya.
'
' Dipanggil tiap startup → nilai path selalu segar. Velopack menjalankan exe dari folder
' ...\current\ yang STABIL lintas-update, jadi Application.ExecutablePath tetap valid setelah update.

Option Strict On
Option Explicit On

Imports System
Imports System.Windows.Forms
Imports Microsoft.Win32

Module AutoStart

    Private Const RunSubKey As String = "Software\Microsoft\Windows\CurrentVersion\Run"
    Private Const ValueName As String = "GamaPrintAgent"

    ' Daftarkan agent agar jalan otomatis saat user login.
    '
    ' DA-11 (papan gamapos-go-2 `board-desktop-app`): bila paket memuat exe jendela, catatannya
    ' diberi tanda --autostart, supaya agen yang dinyalakan Windows saat masuk TIDAK membuka jendela
    ' (exe agen tanpa tanda = klik ikon = buka jendela). Catatan ini ditulis ulang tiap agen menyala,
    ' jadi komputer yang catatannya masih tanpa tanda (ditulis agen 1.5.1) berganti sendiri begitu
    ' agen baru menyala sekali. Tanpa exe jendela: isinya sama persis dengan sebelumnya.
    Public Sub Enable(Optional windowInstalled As Boolean = False)
        Try
            Dim command As String = WindowLaunchGate.AutoStartCommand(Application.ExecutablePath, windowInstalled)
            ' CreateSubKey, bukan OpenSubKey: pada akun Windows yang belum punya kunci Run, agen dulu
            ' diam-diam tidak pernah terdaftar. Kunci yang sudah ada hanya dibuka, isinya tetap.
            Using k = Registry.CurrentUser.CreateSubKey(RunSubKey)
                k.SetValue(ValueName, command)
            End Using
        Catch
            ' gagal daftar auto-start tak boleh menggagalkan agent
        End Try
    End Sub

    ' Hapus pendaftaran saat aplikasi dicopot (kait copot Velopack di Program.Main).
    Public Sub Disable()
        Try
            Using k = Registry.CurrentUser.OpenSubKey(RunSubKey, writable:=True)
                If k IsNot Nothing Then k.DeleteValue(ValueName, throwOnMissingValue:=False)
            End Using
        Catch
        End Try
    End Sub

End Module
