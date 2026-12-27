' Dua penjaga unduhan paket pembaruan (register gamapos-go-2 P-1208 dan P-1209). Tanpa Velopack dan tanpa
' Windows Forms, supaya bisa diuji sebagai fungsi biasa (ci/SchemaGateTests/DownloadGuardTests.vb, juga di
' .NET Framework 4.8 lewat ci/UpdateGateNet48Tests).
'
' P-1209 — unduhan yang berhenti di tengah. Velopack 1.2.0 membaca isi paket dengan ReadAsync tanpa batas
' waktu (HttpClientFileDownloader.DownloadToStreamInternal); batas waktu HttpClient hanya berlaku sampai
' kepala jawaban diterima. Sambungan yang putus diam-diam membuat bacaan itu tidak pernah selesai, dan
' unduhan yang tidak selesai memegang kunci folder `packages` sampai agen dimatikan. Di sini tiap bacaan
' diberi batas: bila selama DownloadStallTimeout TIDAK ADA SATU BYTE PUN yang datang, unduhan diakhiri
' dengan DownloadStalledException. Yang dihitung adalah jeda tanpa data, bukan lama unduhan seluruhnya:
' sambungan lambat yang masih mengalir tidak pernah diputus.
'
' P-1208 — berkas paket yang sudah ada tetapi tidak terbaca (listrik padam sesaat sesudah unduhan selesai:
' 0 byte, terpotong, atau ujungnya berisi nol). Velopack melewati unduhan bila berkas bernama sama sudah ada,
' tanpa memeriksa isinya, dan tidak melaporkan berkas yang tidak bisa dibuka. Di sini berkas yang sudah ada
' dipakai bila Velopack membacanya sebagai versi yang ditawarkan; bila tidak, ukuran dan sidiknya (SHA-256,
' atau SHA-1 bila SHA-256 tidak ada) dicocokkan dengan sumber pembaruan sebagai pendapat kedua.

Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Security.Cryptography
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

' Unduhan diakhiri karena tidak ada data yang datang selama batas jeda.
Friend NotInheritable Class DownloadStalledException
    Inherits TimeoutException

    Friend ReadOnly Property BytesReceived As Long
    Friend ReadOnly Property StallTimeout As TimeSpan

    Friend Sub New(bytesReceived As Long, stallTimeout As TimeSpan)
        MyBase.New("tidak ada data dari sumber pembaruan selama " & DownloadGuard.DescribeDuration(stallTimeout))
        Me.BytesReceived = bytesReceived
        Me.StallTimeout = stallTimeout
    End Sub
End Class

' Sidik satu berkas, huruf heksadesimal besar. "" bila tidak dihitung.
Friend NotInheritable Class FileDigests
    Friend Property Length As Long
    Friend Property Sha1 As String = ""
    Friend Property Sha256 As String = ""
End Class

Friend Module DownloadGuard

    ' Jeda tanpa data yang berarti unduhan sudah mati. Lima menit tanpa satu byte pun bukan sambungan
    ' lambat; sambungan lambat tetap mengirim sesuatu.
    Friend ReadOnly DownloadStallTimeout As TimeSpan = TimeSpan.FromMinutes(5)

    ' Sama dengan Velopack (HttpClientFileDownloader): 80 KB per bacaan.
    Private Const CopyBufferSize As Integer = 81920

    Friend Function DescribeDuration(duration As TimeSpan) As String
        If duration.TotalSeconds < 60 Then Return CInt(Math.Round(duration.TotalSeconds)).ToString() & " detik"
        Return CInt(Math.Round(duration.TotalMinutes)).ToString() & " menit"
    End Function

    ' Menyalin `source` ke `destination` sampai habis. Tiap bacaan yang tidak menghasilkan data selama
    ' `stallTimeout` mengakhiri salinan dengan DownloadStalledException; bacaan yang ditinggalkan tidak
    ' ditunggu (ia bisa tidak pernah selesai). `progress` (boleh Nothing) menerima 0..100 seperti Velopack:
    ' hanya bila panjang isi diketahui, tiap naik 3 angka, dan 100 di akhir.
    Friend Async Function CopyWithStallGuardAsync(source As Stream, destination As Stream, contentLength As Long?,
                                                  progress As Action(Of Integer), stallTimeout As TimeSpan,
                                                  cancelToken As CancellationToken) As Task
        If source Is Nothing Then Throw New ArgumentNullException(NameOf(source))
        If destination Is Nothing Then Throw New ArgumentNullException(NameOf(destination))
        If stallTimeout <= TimeSpan.Zero Then Throw New ArgumentOutOfRangeException(NameOf(stallTimeout))

        Dim report As Boolean = progress IsNot Nothing AndAlso contentLength.HasValue AndAlso contentLength.Value > 0
        Dim buffer(CopyBufferSize - 1) As Byte
        Dim total As Long = 0
        Dim lastProgress As Integer = 0
        Do
            cancelToken.ThrowIfCancellationRequested()
            Dim readTask As Task(Of Integer) = source.ReadAsync(buffer, 0, buffer.Length, cancelToken)
            If Not readTask.IsCompleted Then
                Using delayStop As New CancellationTokenSource()
                    Dim winner As Task = Await Task.WhenAny(readTask, Task.Delay(stallTimeout, delayStop.Token)).ConfigureAwait(False)
                    If winner IsNot readTask Then
                        ObserveLater(readTask)
                        Throw New DownloadStalledException(total, stallTimeout)
                    End If
                    delayStop.Cancel()
                End Using
            End If
            Dim count As Integer = Await readTask.ConfigureAwait(False)
            If count = 0 Then Exit Do
            Await destination.WriteAsync(buffer, 0, count, cancelToken).ConfigureAwait(False)
            total += count
            If report Then
                Dim current As Integer = CInt(Math.Min(100.0, Math.Floor(CDbl(total) / CDbl(contentLength.Value) * 100.0)))
                If current - lastProgress >= 3 Then
                    lastProgress = current
                    progress(current)
                End If
            End If
        Loop
        If report AndAlso lastProgress < 100 Then progress(100)
    End Function

    ' Bacaan yang ditinggalkan bisa gagal belakangan (sambungan akhirnya ditutup); galatnya diambil supaya
    ' tidak menjadi galat tugas yang tak teramati.
    Friend Sub ObserveLater(abandoned As Task)
        If abandoned Is Nothing Then Return
        abandoned.ContinueWith(Sub(t)
                                   Dim ignored As Exception = t.Exception
                               End Sub, TaskContinuationOptions.OnlyOnFaulted Or TaskContinuationOptions.ExecuteSynchronously)
    End Sub

    ' Berkas paket versi yang ditawarkan SUDAH ADA di folder `packages`: boleh dipakai tanpa diunduh lagi?
    '   - Velopack membacanya sebagai versi yang ditawarkan (`readableAsOffered`): ya. Sidik TIDAK dicocokkan
    '     di sini, karena paket yang dirakit Velopack dari paket delta sah tetapi tidak sama byte demi byte
    '     dengan paket penuh di sumber. Paket terbaca yang isinya rusak ditangkap saat dipasang (jalur
    '     "pemasangan gagal", UpdateGate.FailedApplyVersion).
    '   - Tidak terbaca sebagai versi itu: ya hanya bila ukuran dan sidiknya cocok dengan sumber (berkasnya
    '     utuh; Velopack sedang melaporkan paket LAIN yang lebih tinggi). Selain itu tidak: dibuang.
    ' Velopack melaporkan paket menunggu versi `pendingVersion`; apakah itu versi yang ditawarkan sumber?
    Friend Function IsReadableAsOffered(pendingVersion As String, offeredVersion As String) As Boolean
        Dim offered As String = If(offeredVersion, "").Trim()
        If offered = "" Then Return False
        Return UpdateGate.IsSameVersion(pendingVersion, offered)
    End Function

    Friend Function ExistingPackageUsable(readableAsOffered As Boolean, actual As FileDigests, expectedSize As Long,
                                          expectedSha256 As String, expectedSha1 As String) As Boolean
        If readableAsOffered Then Return True
        Return DigestsMatch(actual, expectedSize, expectedSha256, expectedSha1)
    End Function

    ' Aturan = pemeriksaan Velopack atas berkas yang baru diunduh (UpdateManager.VerifyPackageChecksumAsync):
    ' ukuran sama; SHA-256 sama bila sumber memberinya, selain itu SHA-1 sama. Sumber yang tidak memberi
    ' sidik sama sekali tidak bisa dicocokkan: False (berkas yang tidak terbaca dan tidak bisa dibuktikan
    ' utuh dibuang; mengunduh lagi tidak merugikan).
    Friend Function DigestsMatch(actual As FileDigests, expectedSize As Long, expectedSha256 As String,
                                 expectedSha1 As String) As Boolean
        If actual Is Nothing Then Return False
        Dim sha256 As String = If(expectedSha256, "").Trim()
        Dim sha1 As String = If(expectedSha1, "").Trim()
        If expectedSize > 0 AndAlso actual.Length <> expectedSize Then Return False
        If actual.Length = 0 Then Return False
        If sha256 <> "" Then Return String.Equals(sha256, If(actual.Sha256, ""), StringComparison.OrdinalIgnoreCase)
        If sha1 <> "" Then Return String.Equals(sha1, If(actual.Sha1, ""), StringComparison.OrdinalIgnoreCase)
        Return False
    End Function

    ' Ukuran dan kedua sidik satu berkas. Galat baca dilempar ke pemanggil.
    Friend Function ReadFileDigests(filePath As String) As FileDigests
        Dim result As New FileDigests()
        Using stream As New FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read)
            result.Length = stream.Length
            Using sha1 As SHA1 = SHA1.Create()
                result.Sha1 = ToHex(sha1.ComputeHash(stream))
            End Using
            stream.Position = 0
            Using sha256 As SHA256 = SHA256.Create()
                result.Sha256 = ToHex(sha256.ComputeHash(stream))
            End Using
        End Using
        Return result
    End Function

    Friend Function ToHex(bytes As Byte()) As String
        If bytes Is Nothing Then Return ""
        Dim text As New StringBuilder(bytes.Length * 2)
        For Each b As Byte In bytes
            text.Append(b.ToString("X2"))
        Next
        Return text.ToString()
    End Function

End Module
