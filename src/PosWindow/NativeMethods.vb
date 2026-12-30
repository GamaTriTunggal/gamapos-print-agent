' Panggilan Windows yang dibutuhkan jendela GamaPOS. Tidak ada yang menyentuh printer atau driver.
Option Strict On
Option Explicit On

Imports System
Imports System.Runtime.InteropServices

Friend Module NativeMethods

    Friend Const WM_SYSCOMMAND As Integer = &H112
    Friend Const SC_KEYMENU As Integer = &HF100
    Friend Const SW_RESTORE As Integer = 9
    Private Const ASFW_ANY As Integer = -1
    Private ReadOnly HWND_BROADCAST As New IntPtr(&HFFFF)

    <DllImport("user32.dll", CharSet:=CharSet.Unicode, SetLastError:=True)>
    Private Function RegisterWindowMessage(name As String) As UInteger
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Private Function PostMessage(window As IntPtr, message As UInteger, wParam As IntPtr, lParam As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Private Function AllowSetForegroundWindow(processId As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Function SetForegroundWindow(window As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Function IsIconic(window As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll")>
    Friend Function ShowWindow(window As IntPtr, command As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ' Letak, ukuran, dan keadaan (biasa/diperbesar) satu jendela, termasuk ukuran biasa di balik jendela
    ' yang sedang diperbesar. Dipakai untuk kembali persis dari layar penuh.
    <StructLayout(LayoutKind.Sequential)>
    Friend Structure WINDOWPLACEMENT
        Public length As Integer
        Public flags As Integer
        Public showCmd As Integer
        Public minX As Integer
        Public minY As Integer
        Public maxX As Integer
        Public maxY As Integer
        Public normalLeft As Integer
        Public normalTop As Integer
        Public normalRight As Integer
        Public normalBottom As Integer
    End Structure

    <DllImport("user32.dll", SetLastError:=True)>
    Private Function GetWindowPlacement(window As IntPtr, ByRef placement As WINDOWPLACEMENT) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("user32.dll", SetLastError:=True)>
    Friend Function SetWindowPlacement(window As IntPtr, ByRef placement As WINDOWPLACEMENT) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ' Nothing bila tidak terbaca.
    Friend Function ReadPlacement(window As IntPtr) As WINDOWPLACEMENT?
        Dim placement As New WINDOWPLACEMENT With {.length = Marshal.SizeOf(GetType(WINDOWPLACEMENT))}
        If Not GetWindowPlacement(window, placement) Then Return Nothing
        Return placement
    End Function

    <DllImport("shell32.dll", CharSet:=CharSet.Unicode, ExactSpelling:=True)>
    Private Function SetCurrentProcessExplicitAppUserModelID(<MarshalAs(UnmanagedType.LPWStr)> appId As String) As Integer
    End Function

    ' Pengenal taskbar proses ini. Menurut dokumen Windows harus dipanggil saat program baru menyala,
    ' sebelum ada jendela yang tampil. Mengembalikan kode Windows (0 = berhasil); galat = -1.
    Friend Function SetTaskbarAppId(appId As String) As Integer
        Try
            Return SetCurrentProcessExplicitAppUserModelID(appId)
        Catch
            Return -1
        End Try
    End Function

    <DllImport("shell32.dll", ExactSpelling:=True)>
    Private Function GetCurrentProcessExplicitAppUserModelID(<Out> ByRef appId As IntPtr) As Integer
    End Function

    ' Pengenal taskbar proses ini seperti yang DILAPORKAN Windows (dibaca balik sesudah dipasang).
    ' "" bila tidak ada pengenal yang terpasang atau tidak terbaca.
    Friend Function ReadTaskbarAppId() As String
        Dim pointer As IntPtr = IntPtr.Zero
        Try
            If GetCurrentProcessExplicitAppUserModelID(pointer) <> 0 OrElse pointer = IntPtr.Zero Then Return ""
            Return If(Marshal.PtrToStringUni(pointer), "")
        Catch
            Return ""
        Finally
            If pointer <> IntPtr.Zero Then
                Try
                    Marshal.FreeCoTaskMem(pointer)
                Catch
                End Try
            End If
        End Try
    End Function

    <DllImport("kernel32.dll", CharSet:=CharSet.Unicode, SetLastError:=True, EntryPoint:="LoadLibraryExW")>
    Private Function LoadLibraryEx(fileName As String, reserved As IntPtr, flags As UInteger) As IntPtr
    End Function

    Private Const LOAD_WITH_ALTERED_SEARCH_PATH As UInteger = &H8UI

    ' Memuat satu pustaka dari JALUR PENUH (tanpa pencarian di PATH). False bila gagal.
    Friend Function LoadLibraryFromFullPath(fullPath As String) As Boolean
        Try
            Return LoadLibraryEx(fullPath, IntPtr.Zero, LOAD_WITH_ALTERED_SEARCH_PATH) <> IntPtr.Zero
        Catch
            Return False
        End Try
    End Function

    ' Pesan jendela terdaftar: "jendela GamaPOS yang sudah terbuka, tampillah ke depan". Nomornya
    ' diberikan Windows per nama, sama untuk semua proses di sesi pengguna itu. 0 = gagal mendaftar.
    Private _activateMessage As Integer = -1

    Friend Function ActivateMessage() As Integer
        If _activateMessage >= 0 Then Return _activateMessage
        Try
            _activateMessage = CInt(RegisterWindowMessage("GamaPOS_Window_Activate_v1"))
        Catch
            _activateMessage = 0
        End Try
        Return _activateMessage
    End Function

    ' Dipanggil proses jendela KEDUA: minta jendela yang sudah ada tampil ke depan. Proses ini
    ' (dinyalakan klik ikon) punya hak menaruh jendela di depan; hak itu dilepas ke proses mana pun
    ' sesaat, lalu pesannya disiarkan. Tidak membawa data apa pun.
    Friend Sub RequestExistingWindowToFront()
        Try
            Dim message As Integer = ActivateMessage()
            If message = 0 Then Return
            AllowSetForegroundWindow(ASFW_ANY)
            PostMessage(HWND_BROADCAST, CUInt(message), IntPtr.Zero, IntPtr.Zero)
        Catch
        End Try
    End Sub

End Module
