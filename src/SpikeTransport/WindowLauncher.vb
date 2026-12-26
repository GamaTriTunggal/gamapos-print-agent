' Menyalakan exe jendela GamaPOS dari exe agen (DA-11, papan gamapos-go-2 `board-desktop-app`).
' Bagian I/O; keputusannya di WindowLaunchGate.vb.
'
' Exe jendela dicari HANYA di folder exe agen sendiri (`current\` pada pemasangan Velopack), dengan
' nama tetap. Tidak ada jalur dari luar, tidak ada argumen, tidak lewat shell. Agen tidak menunggu
' dan tidak mengawasi jendela: jendela program tersendiri, dan satu proses jendela per pengguna
' dijaga oleh jendela itu sendiri (jendela kedua hanya menampilkan yang sudah ada ke depan).
Option Strict On
Option Explicit On

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Windows.Forms

Friend Module WindowLauncher

    <DllImport("user32.dll", SetLastError:=True)>
    Private Function AllowSetForegroundWindow(processId As Integer) As <MarshalAs(UnmanagedType.Bool)> Boolean
    End Function

    Friend Function WindowExePath() As String
        Try
            Return Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), WindowLaunchGate.WindowExeName)
        Catch
            Return ""
        End Try
    End Function

    ' Exe jendela ada di folder exe agen? Paket tanpa jendela → False → agen berperilaku seperti dulu.
    Friend Function IsWindowInstalled() As Boolean
        Try
            Dim exe As String = WindowExePath()
            Return exe <> "" AndAlso File.Exists(exe)
        Catch
            Return False
        End Try
    End Function

    ' Nyalakan exe jendela. Gagal menyalakan tidak boleh menggagalkan agen: hanya dicatat (bila log
    ' sudah siap) dan dikembalikan False.
    Friend Function Launch() As Boolean
        Try
            Dim exe As String = WindowExePath()
            If exe = "" OrElse Not File.Exists(exe) Then Return False
            Dim info As New ProcessStartInfo(exe) With {
                .UseShellExecute = False,
                .WorkingDirectory = Path.GetDirectoryName(exe)}
            Using started As Process = Process.Start(info)
                If started IsNot Nothing Then
                    Try
                        ' Agen yang dinyalakan klik ikon boleh menaruh jendela di depan; hak itu
                        ' diteruskan ke proses jendela (cara yang sama dengan peluncur Velopack).
                        AllowSetForegroundWindow(started.Id)
                    Catch
                    End Try
                End If
            End Using
            Return True
        Catch ex As Exception
            Try
                ' Tanpa jalur berkas: jenis galat + kode saja bila teksnya memuat jalur.
                Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") & " Window: tidak bisa dinyalakan: " &
                                  UpdateGate.DescribeError(ex.GetType().Name, ex.HResult, ex.Message))
            Catch
            End Try
            Return False
        End Try
    End Function

End Module
