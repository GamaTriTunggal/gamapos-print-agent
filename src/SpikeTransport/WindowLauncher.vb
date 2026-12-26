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

    ' Mengapa Launch terakhir gagal ("" = berhasil atau belum dicoba). Tanpa jalur berkas.
    Private _lastFailure As String = ""

    ' Nyalakan exe jendela. Gagal menyalakan tidak boleh menggagalkan agen: hanya dicatat dan
    ' dikembalikan False. Catatannya lewat Console, yang di agen pertama sudah diarahkan ke log agen;
    ' agen kedua memakai LaunchFromSecondInstance.
    Friend Function Launch() As Boolean
        _lastFailure = ""
        Try
            Dim exe As String = WindowExePath()
            If exe = "" OrElse Not File.Exists(exe) Then
                ' Ada saat diperiksa di awal Main, hilang sekarang (mis. folder sedang diganti pembaruan).
                _lastFailure = "berkas jendela tidak ada"
                Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") & " Window: tidak bisa dinyalakan: " & _lastFailure)
                Return False
            End If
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
                _lastFailure = UpdateGate.DescribeError(ex.GetType().Name, ex.HResult, ex.Message)
                Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") & " Window: tidak bisa dinyalakan: " & _lastFailure)
            Catch
            End Try
            Return False
        End Try
    End Function

    ' Berkas catatan agen KEDUA: logs\agent-launch-YYYYMMDD.log. Berawalan "agent-" supaya ikut dibuang
    ' sesudah 14 hari oleh agen pertama (AppPaths.PruneLogs).
    Private Const SecondInstanceLogPrefix As String = "agent-launch-"

    ' Agen kedua (ikon diklik selagi agen sudah hidup — cara ikon paling sering dipakai) menyalakan
    ' jendela lalu keluar. Ia tidak punya log: Console-nya tidak diarahkan ke berkas, dan log harian agen
    ' dipegang agen pertama. Supaya ikon yang tidak membuka jendela (antivirus, berkas terkunci) tetap
    ' meninggalkan jejak, kegagalannya ditulis satu baris ke berkas tersendiri di folder log yang sama.
    ' Hanya saat gagal; isinya jam + jenis galat + kode, tanpa jalur berkas.
    Friend Sub LaunchFromSecondInstance()
        If Launch() Then Return
        Try
            Dim file As String = Path.Combine(AppPaths.LogDir(), SecondInstanceLogPrefix & DateTime.Now.ToString("yyyyMMdd") & ".log")
            Dim line As String = DateTime.Now.ToString("HH:mm:ss") & " Window: agen kedua tidak bisa menyalakan jendela: " &
                                 If(_lastFailure = "", "sebab tidak diketahui", _lastFailure) & Environment.NewLine
            System.IO.File.AppendAllText(file, line, New System.Text.UTF8Encoding(False))
        Catch
            ' gagal mencatat tidak boleh mengganggu agen kedua, yang sesudah ini keluar
        End Try
    End Sub

End Module
