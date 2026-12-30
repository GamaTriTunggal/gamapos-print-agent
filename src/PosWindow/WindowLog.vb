' Catatan jendela GamaPOS: %LOCALAPPDATA%\GamaPrintAgent\logs\window-YYYYMMDD.log (14 hari).
'
' Aturan mutlak 6 repo ini berlaku juga untuk jendela: TIDAK ada alamat halaman, isi halaman, atau
' data toko di catatan. Yang ditulis hanya kejadian program (menyala, versi, jenis proses WebView2
' yang mati, tindakan pemulihan) dan galat sebagai jenis + kode + urutan fungsi program — tanpa
' teks galat, karena teks galat WebView2/Windows bisa memuat jalur berkas atau alamat.
Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Text

Friend Module WindowLog

    Private ReadOnly Gate As New Object()
    Private _pruned As Boolean = False

    Friend Sub Write(text As String)
        Try
            SyncLock Gate
                Dim folder As String = WindowPaths.LogFolder()
                If Not _pruned Then
                    _pruned = True
                    Prune(folder, 14)
                End If
                Dim name As String = "window-" & DateTime.Now.ToString("yyyyMMdd") & ".log"
                File.AppendAllText(Path.Combine(folder, name),
                                   DateTime.Now.ToString("HH:mm:ss") & " " & text & Environment.NewLine, New UTF8Encoding(False))
            End SyncLock
        Catch
            ' gagal mencatat tidak boleh mengganggu jendela
        End Try
    End Sub

    Friend Sub WriteError(what As String, ex As Exception)
        Write(what & ": " & Describe(ex))
    End Sub

    ' Jenis galat + kode Windows + urutan fungsi program (tanpa teks galat).
    Friend Function Describe(ex As Exception) As String
        If ex Is Nothing Then Return "(tanpa galat)"
        Dim text As New StringBuilder()
        Dim current As Exception = ex
        Dim depth As Integer = 0
        While current IsNot Nothing AndAlso depth < 4
            If depth > 0 Then text.Append(" <- ")
            text.Append(current.GetType().Name).Append(" 0x").Append(current.HResult.ToString("X8"))
            current = current.InnerException
            depth += 1
        End While
        Try
            Dim trace As New System.Diagnostics.StackTrace(ex, False)
            Dim shown As Integer = 0
            For Each frame As System.Diagnostics.StackFrame In trace.GetFrames()
                Dim method As System.Reflection.MethodBase = frame.GetMethod()
                If method Is Nothing OrElse method.DeclaringType Is Nothing Then Continue For
                text.Append(If(shown = 0, " @ ", " < ")).Append(method.DeclaringType.Name).Append("."c).Append(method.Name)
                shown += 1
                If shown >= 6 Then Exit For
            Next
        Catch
        End Try
        Return text.ToString()
    End Function

    Private Sub Prune(folder As String, keepDays As Integer)
        Try
            Dim cutoff As DateTime = DateTime.Now.AddDays(-keepDays)
            For Each f As FileInfo In New DirectoryInfo(folder).GetFiles("window-*.log")
                If f.LastWriteTime < cutoff Then
                    Try
                        f.Delete()
                    Catch
                    End Try
                End If
            Next
        Catch
        End Try
    End Sub

End Module
