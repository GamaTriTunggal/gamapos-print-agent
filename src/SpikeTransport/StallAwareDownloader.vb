' Pengunduh paket pembaruan dengan batas jeda tanpa data (register gamapos-go-2 P-1209).
'
' Turunan pengunduh bawaan Velopack 1.2.0 (HttpClientFileDownloader). Yang diganti HANYA cara isi berkas
' dibaca (DownloadToStreamInternal): permintaan, kepala, pengalihan alamat, dan pembacaan daftar rilis
' tetap milik Velopack. Bacaan isi diserahkan ke DownloadGuard.CopyWithStallGuardAsync: lima menit tanpa
' satu byte pun mengakhiri percobaan unduh itu dengan DownloadStalledException. Velopack lalu mencoba SEKALI
' lagi dengan alamat berhuruf kecil (HttpClientFileDownloader.TryDownloadThenLowercase, berlaku untuk galat
' apa pun); bila itu juga berhenti atau gagal, galat pertama sampai ke agen, Velopack melepas kunci folder
' `packages`, dan pemeriksaan berikutnya berjalan seperti biasa. Jadi baris log `unduhan … berhenti` muncul
' sekitar lima menit sesudah data terakhir bila percobaan kedua langsung gagal (alamat berhuruf kecil tidak
' dikenal sumber, jaringan mati), dan sekitar sepuluh menit bila percobaan kedua juga berhenti.
'
' Saat unduhan diakhiri karena jeda, sambungan dan jawabannya ditutup di thread lain dan TIDAK ditunggu:
' menutup sambungan yang mati bisa lama di .NET Framework, dan unduhan tidak boleh ikut tertahan olehnya.

Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks
Imports Velopack.Sources

Friend NotInheritable Class StallAwareDownloader
    Inherits HttpClientFileDownloader

    Private ReadOnly _stallTimeout As TimeSpan

    Friend Sub New()
        Me.New(DownloadGuard.DownloadStallTimeout)
    End Sub

    Friend Sub New(stallTimeout As TimeSpan)
        _stallTimeout = stallTimeout
    End Sub

    ' Batas jeda yang dipakai pengunduh ini (uji mengunci bahwa bawaan = DownloadGuard.DownloadStallTimeout).
    Friend ReadOnly Property StallTimeout As TimeSpan
        Get
            Return _stallTimeout
        End Get
    End Property

    Protected Overrides Async Function DownloadToStreamInternal(client As HttpClient, requestUri As String, destination As Stream,
                                                                Optional progress As Action(Of Integer) = Nothing,
                                                                Optional cancelToken As CancellationToken = Nothing) As Task
        Dim response As HttpResponseMessage =
            Await client.GetAsync(requestUri, HttpCompletionOption.ResponseHeadersRead, cancelToken).ConfigureAwait(False)
        Dim download As Stream = Nothing
        Dim stalled As Boolean = False
        Try
            response.EnsureSuccessStatusCode()
            Dim contentLength As Long? = response.Content.Headers.ContentLength
            download = Await response.Content.ReadAsStreamAsync().ConfigureAwait(False)
            Await DownloadGuard.CopyWithStallGuardAsync(download, destination, contentLength, progress, _stallTimeout, cancelToken).ConfigureAwait(False)
        Catch ex As DownloadStalledException
            stalled = True
            Throw
        Finally
            If stalled Then
                CloseInBackground(download, response)
            Else
                If download IsNot Nothing Then download.Dispose()
                response.Dispose()
            End If
        End Try
    End Function

    Private Shared Sub CloseInBackground(download As Stream, response As HttpResponseMessage)
        Task.Run(Sub()
                     Try
                         If download IsNot Nothing Then download.Dispose()
                     Catch
                     End Try
                     Try
                         response.Dispose()
                     Catch
                     End Try
                 End Sub)
    End Sub

End Class
