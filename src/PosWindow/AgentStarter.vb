' Jendela dibuka selagi agen cetak mati: agen dinyalakan (DA-31, papan gamapos-go-2 `board-desktop-app`).
'
' SEKALI per proses jendela, saat proses itu menyala; tidak ada pengawasan sesudahnya. Pengguna yang
' memilih "Keluar" dari ikon dekat jam karena itu tetap dihormati selama jendela yang sama terbuka.
' Yang diperiksa kunci agen tunggal, bukan port: kunci itu juga yang menjamin tidak pernah ada dua agen —
' bila dua nyala berbarengan, agen kedua keluar sendiri.
Option Strict On
Option Explicit On

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Threading
Imports System.Windows.Forms

Friend Module AgentStarter

    Friend Sub EnsureRunning()
        Try
            If IsAgentAlive() Then Return
            ' Hanya exe agen di folder exe jendela sendiri (`current\`); tanpa shell, tanpa jalur dari luar.
            Dim folder As String = Path.GetDirectoryName(Application.ExecutablePath)
            Dim exe As String = Path.Combine(folder, SharedInstall.AgentExeName)
            If Not File.Exists(exe) Then
                WindowLog.Write("agen cetak tidak hidup dan berkasnya tidak ada di folder jendela")
                Return
            End If
            Dim info As New ProcessStartInfo(exe, SharedInstall.StartedByWindowArgument) With {
                .UseShellExecute = False,
                .WorkingDirectory = folder}
            Using started As Process = Process.Start(info)
            End Using
            WindowLog.Write("agen cetak tidak hidup: dinyalakan")
        Catch ex As Exception
            ' Jendela tetap terbuka; halaman sendiri yang memberi tahu bila agen tidak menjawab.
            WindowLog.WriteError("agen cetak tidak bisa dinyalakan", ex)
        End Try
    End Sub

    Private Function IsAgentAlive() As Boolean
        Dim held As Mutex = Nothing
        Try
            If Not Mutex.TryOpenExisting(SharedInstall.AgentInstanceMutexName, held) Then Return False
        Catch ex As UnauthorizedAccessException
            Return True   ' kuncinya ada, hanya tidak boleh dibuka
        End Try
        held.Dispose()
        Return True
    End Function

End Module
