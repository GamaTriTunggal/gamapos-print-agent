' Daftar proses yang hidup beserta jalur exe-nya (DA-04, papan gamapos-go-2
' `board-desktop-app`). Bagian I/O dari syarat pasang; keputusannya di UpdateGate.vb.
'
' Cara membaca jalur sengaja SAMA dengan Update.exe milik Velopack 1.2.0
' (src/bins/src/shared/util_windows.rs: OpenProcess + QueryFullProcessImageNameW), supaya
' yang terlihat di sini = yang akan dimatikan Velopack saat memasang. Proses yang tidak
' bisa dibuka (milik sistem / pengguna lain) dilewati: Velopack juga tidak bisa
' mematikannya. HANYA membaca — tidak ada proses yang dihentikan dari sini.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Text

Friend Module InstallFolderProcesses

    Private Const ProcessQueryLimitedInformation As UInteger = &H1000UI
    Private Const MaxPathChars As Integer = 32767

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Function OpenProcess(desiredAccess As UInteger, <MarshalAs(UnmanagedType.Bool)> inheritHandle As Boolean,
                                 processId As Integer) As IntPtr
    End Function

    <DllImport("kernel32.dll", SetLastError:=True, CharSet:=CharSet.Unicode, EntryPoint:="QueryFullProcessImageNameW")>
    Private Function QueryFullProcessImageName(processHandle As IntPtr, flags As UInteger, exeName As StringBuilder,
                                               ByRef size As UInteger) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    <DllImport("kernel32.dll", SetLastError:=True, CharSet:=CharSet.Unicode, EntryPoint:="GetLongPathNameW")>
    Private Function GetLongPathName(shortPath As String, longPath As StringBuilder, size As UInteger) As UInteger
    End Function

    <DllImport("kernel32.dll", SetLastError:=True)>
    Private Function CloseHandle(handle As IntPtr) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    ' Proses yang hidup dari folder `root` (di kedalaman berapa pun) selain proses ini. SATU fungsi
    ' untuk agen (root = folder pemasangan Velopack) dan uji CI (root = folder di atas exe uji),
    ' supaya yang diuji di .NET Framework 4.8 = yang dipakai agen terpasang. Melempar bila daftar
    ' proses gagal dibaca.
    Friend Function ScanFolder(root As String) As InstallFolderScan
        If String.IsNullOrEmpty(root) Then Return New InstallFolderScan()
        Dim ownId As Integer
        Dim ownLaunched As String = ""
        Using own As Process = Process.GetCurrentProcess()
            ownId = own.Id
            Try
                ' Cara yang sama dengan Velopack menentukan folder pemasangan (DefaultProcessImpl).
                ownLaunched = Path.GetFullPath(own.MainModule.FileName)
            Catch
            End Try
        End Using
        Dim processes As List(Of RunningProcess) = Snapshot()
        Dim ownListed As String = ""
        For Each p As RunningProcess In processes
            If p.ProcessId = ownId Then ownListed = p.ExePath
        Next
        Dim scanRoot As String = AlignInstallFolder(NormalizePath(root), NormalizePath(ownLaunched), ownListed)
        Dim scan As InstallFolderScan = ScanInstallFolder(processes, scanRoot, ownId)
        scan.ProcessCount = processes.Count
        scan.OwnPathRead = Not String.IsNullOrEmpty(ownListed)
        Return scan
    End Function

    ' Semua proses yang jalur exe-nya terbaca. Melempar bila daftar proses sendiri gagal dibaca.
    Friend Function Snapshot() As List(Of RunningProcess)
        Dim list As New List(Of RunningProcess)()
        Dim buffer As New StringBuilder(MaxPathChars)
        Dim longBuffer As New StringBuilder(MaxPathChars)
        For Each p As Process In Process.GetProcesses()
            Dim pid As Integer
            Try
                pid = p.Id
            Catch
                Continue For
            Finally
                p.Dispose()
            End Try
            Dim exePath As String = ReadExePath(pid, buffer)
            If exePath IsNot Nothing Then list.Add(New RunningProcess With {.ProcessId = pid, .ExePath = NormalizePath(exePath, longBuffer)})
        Next
        Return list
    End Function

    Private Function ReadExePath(pid As Integer, buffer As StringBuilder) As String
        Dim handle As IntPtr = OpenProcess(ProcessQueryLimitedInformation, False, pid)
        If handle = IntPtr.Zero Then Return Nothing
        Try
            buffer.Length = 0
            Dim size As UInteger = CUInt(buffer.Capacity)
            If Not QueryFullProcessImageName(handle, 0UI, buffer, size) Then Return Nothing
            Return buffer.ToString(0, CInt(size))
        Catch
            Return Nothing
        Finally
            CloseHandle(handle)
        End Try
    End Function

    ' Bentuk jalur diseragamkan (jalur penuh + nama panjang, bukan 8.3) supaya perbandingan
    ' teks di UpdateGate.IsPathInsideFolder tidak meleset. Gagal menyeragamkan = pakai apa adanya.
    Friend Function NormalizePath(value As String, Optional buffer As StringBuilder = Nothing) As String
        If String.IsNullOrWhiteSpace(value) Then Return value
        Dim full As String = value
        Try
            full = Path.GetFullPath(value)
        Catch
        End Try
        Try
            If buffer Is Nothing Then buffer = New StringBuilder(MaxPathChars)
            buffer.Length = 0
            Dim length As UInteger = GetLongPathName(full, buffer, CUInt(buffer.Capacity))
            If length > 0UI AndAlso length < CUInt(buffer.Capacity) Then Return buffer.ToString()
        Catch
        End Try
        Return full
    End Function

End Module
