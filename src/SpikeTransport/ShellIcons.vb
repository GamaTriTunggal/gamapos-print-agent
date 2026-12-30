' Penyegar gambar ikon Windows (Explorer: Desktop, taskbar, menu Start).
'
' Explorer menyimpan gambar ikon per jalur berkas. Pembaruan mengganti exe di jalur yang sama, jadi tanpa
' pemberitahuan ini ikon lama tetap tampil walau isi berkasnya sudah baru (terlihat 30 Des 2026 di mesin
' uji: ikon 1.8.0 hijau, Desktop dan taskbar masih toska).

Option Strict On
Option Explicit On

Imports System
Imports System.Runtime.InteropServices

Friend Module ShellIcons

    Private Const ShcneAssocChanged As Integer = &H8000000
    Private Const ShcnfIdList As UInteger = 0UI

    <DllImport("shell32.dll")>
    Private Sub SHChangeNotify(eventId As Integer, flags As UInteger, item1 As IntPtr, item2 As IntPtr)
    End Sub

    ' Hanya tampilan: kegagalan tidak boleh menghalangi agen menyala.
    Friend Sub Refresh()
        Try
            SHChangeNotify(ShcneAssocChanged, ShcnfIdList, IntPtr.Zero, IntPtr.Zero)
        Catch
        End Try
    End Sub

End Module
