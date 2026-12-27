' Uji penjaga unduhan paket pembaruan (register gamapos-go-2 P-1208 dan P-1209).
' Berkas ini dipakai dua proyek: ci/SchemaGateTests (.NET 8) dan ci/UpdateGateNet48Tests (.NET Framework 4.8,
' runtime agen). Bagian HTTP memakai pengunduh agen yang sebenarnya (StallAwareDownloader di atas pengunduh
' Velopack) melawan server TCP kecil di komputer ini sendiri.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.IO
Imports System.Net
Imports System.Net.Sockets
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks

Friend Module DownloadGuardTests

    Private Sub Fail(text As String)
        Throw New InvalidOperationException("DownloadGuard: " & text)
    End Sub

    Friend Sub Run()
        TestStallTimeoutConstant()
        TestExistingPackageRule()
        TestFileDigests()
        TestCopyComplete()
        TestCopySlowButFlowing()
        TestCopyStalls()
        TestHttpComplete()
        TestHttpSlowButFlowing()
        TestHttpStalls()
        Console.WriteLine("OK penjaga unduhan paket pembaruan (P-1208, P-1209)")
    End Sub

    ' Batas yang dipakai AGEN (bukan batas pendek uji di bawah): lima menit, dan pengunduh tanpa parameter
    ' memakainya. Mengubah angka ini = keputusan sadar: ubah uji ini dan docs/RELEASE.md bersama-sama.
    Private Sub TestStallTimeoutConstant()
        If DownloadStallTimeout <> TimeSpan.FromMinutes(5) Then Fail("batas jeda agen bukan 5 menit: " & DownloadStallTimeout.ToString())
        If New StallAwareDownloader().StallTimeout <> DownloadStallTimeout Then Fail("pengunduh bawaan tidak memakai batas jeda agen")
        If DescribeDuration(DownloadStallTimeout) <> "5 menit" OrElse DescribeDuration(TimeSpan.FromSeconds(45)) <> "45 detik" Then Fail("teks lama jeda salah")
    End Sub

    ' ------------------------------------------------------------------ P-1208: berkas yang sudah ada

    Private Function Digests(length As Long, sha1 As String, sha256 As String) As FileDigests
        Return New FileDigests With {.Length = length, .Sha1 = sha1, .Sha256 = sha256}
    End Function

    Private Sub TestExistingPackageRule()
        Dim good As FileDigests = Digests(1000, "AAAA", "BBBB")
        ' --- Pendapat kedua: ukuran dan sidik dari sumber pembaruan (DigestsMatch).
        If DigestsMatch(Nothing, 1000, "BBBB", "AAAA") Then Fail("berkas tak terbaca dianggap cocok")
        If Not DigestsMatch(good, 1000, "BBBB", "AAAA") Then Fail("berkas yang cocok ditolak")
        If Not DigestsMatch(good, 1000, "bbbb", "") Then Fail("SHA-256 huruf kecil ditolak")
        If Not DigestsMatch(good, 1000, " BBBB ", Nothing) Then Fail("SHA-256 berspasi ditolak")
        ' Ukuran berbeda: berkas terpotong atau 0 byte.
        If DigestsMatch(Digests(500, "AAAA", "BBBB"), 1000, "BBBB", "AAAA") Then Fail("berkas terpotong dianggap cocok")
        If DigestsMatch(Digests(0, "", ""), 1000, "BBBB", "AAAA") Then Fail("berkas 0 byte dianggap cocok")
        If DigestsMatch(Digests(0, "", ""), 0, "", "") Then Fail("berkas 0 byte tanpa keterangan sumber dianggap cocok")
        ' Ukuran sama, isi berbeda (blok berisi nol sesudah listrik padam).
        If DigestsMatch(Digests(1000, "AAAA", "CCCC"), 1000, "BBBB", "AAAA") Then Fail("SHA-256 berbeda dianggap cocok")
        ' SHA-256 dari sumber menang atas SHA-1; SHA-1 hanya dipakai bila SHA-256 tidak ada.
        If Not DigestsMatch(Digests(1000, "ZZZZ", "BBBB"), 1000, "BBBB", "AAAA") Then Fail("SHA-1 dipakai padahal SHA-256 ada")
        If Not DigestsMatch(good, 1000, "", "aaaa") Then Fail("SHA-1 yang cocok ditolak")
        If DigestsMatch(good, 1000, "", "DDDD") Then Fail("SHA-1 berbeda dianggap cocok")
        ' Sumber tanpa ukuran: sidik tetap dicocokkan. Sumber tanpa sidik: tidak bisa dibuktikan utuh.
        If Not DigestsMatch(good, 0, "BBBB", "") Then Fail("ukuran tak diketahui + sidik cocok ditolak")
        If DigestsMatch(good, 0, "CCCC", "") Then Fail("ukuran tak diketahui + sidik berbeda dianggap cocok")
        If DigestsMatch(good, 0, "", "") OrElse DigestsMatch(good, 1000, Nothing, Nothing) Then Fail("berkas tanpa sidik sumber dianggap terbukti utuh")

        ' --- Terbaca sebagai versi yang ditawarkan? (IsReadableAsOffered)
        If Not IsReadableAsOffered("1.6.1", "1.6.1") OrElse Not IsReadableAsOffered(" 1.6.1 ", "1.6.1") OrElse
           Not IsReadableAsOffered("1.6.1-beta.2", "1.6.1-BETA.2") OrElse Not IsReadableAsOffered("1.6.1+abc", "1.6.1") Then
            Fail("versi yang sama tidak dikenali sebagai terbaca")
        End If
        If IsReadableAsOffered("", "1.6.1") OrElse IsReadableAsOffered(Nothing, "1.6.1") OrElse IsReadableAsOffered("1.6.9", "1.6.1") OrElse
           IsReadableAsOffered("1.6.1", "") OrElse IsReadableAsOffered("1.6.1", Nothing) OrElse IsReadableAsOffered("", "") Then
            Fail("paket lain atau tanpa paket dianggap terbaca sebagai versi yang ditawarkan")
        End If

        ' --- Aturan pakai (ExistingPackageUsable): terbaca Velopack sebagai versi yang ditawarkan = dipakai,
        ' APA PUN sidiknya (paket yang dirakit dari delta sah tetapi sidiknya tidak sama dengan paket penuh).
        If Not ExistingPackageUsable(True, Digests(900, "XXXX", "YYYY"), 1000, "BBBB", "AAAA") Then Fail("paket terbaca (rakitan delta) dibuang karena sidiknya")
        If Not ExistingPackageUsable(True, Nothing, 1000, "BBBB", "AAAA") Then Fail("paket terbaca dibuang tanpa sidik dihitung")
        ' Tidak terbaca sebagai versi itu: dipakai hanya bila sidiknya membuktikan berkasnya utuh.
        If Not ExistingPackageUsable(False, good, 1000, "BBBB", "AAAA") Then Fail("paket utuh di samping paket lain yang lebih tinggi dibuang")
        If ExistingPackageUsable(False, Digests(0, "", ""), 1000, "BBBB", "AAAA") Then Fail("paket 0 byte dipakai")
        If ExistingPackageUsable(False, Digests(500, "AAAA", "BBBB"), 1000, "BBBB", "AAAA") Then Fail("paket terpotong dipakai")
        If ExistingPackageUsable(False, Digests(1000, "AAAA", "CCCC"), 1000, "BBBB", "AAAA") Then Fail("paket berisi nol dipakai")
        If ExistingPackageUsable(False, Nothing, 1000, "BBBB", "AAAA") Then Fail("paket tak terbaca tanpa sidik dipakai")
        If ExistingPackageUsable(False, good, 0, "", "") Then Fail("paket tak terbaca tanpa sidik sumber dipakai")
    End Sub

    Private Sub TestFileDigests()
        Dim folder As String = Path.Combine(Path.GetTempPath(), "gama-dg-" & Guid.NewGuid().ToString("N"))
        Directory.CreateDirectory(folder)
        Try
            Dim abc As String = Path.Combine(folder, "abc.nupkg")
            File.WriteAllBytes(abc, Encoding.ASCII.GetBytes("abc"))
            Dim d As FileDigests = ReadFileDigests(abc)
            If d.Length <> 3 OrElse d.Sha1 <> "A9993E364706816ABA3E25717850C26C9CD0D89D" OrElse
               d.Sha256 <> "BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD" Then
                Fail("sidik berkas abc salah: " & d.Length.ToString() & " " & d.Sha1 & " " & d.Sha256)
            End If

            ' Paket utuh, lalu tiga rupa kerusakan: 0 byte, terpotong separuh, ukuran sama tetapi separuh isinya nol.
            Dim whole(199999) As Byte
            For i As Integer = 0 To whole.Length - 1
                whole(i) = CByte((i * 31 + 7) Mod 251)
            Next
            Dim wholePath As String = Path.Combine(folder, "utuh.nupkg")
            File.WriteAllBytes(wholePath, whole)
            Dim expected As FileDigests = ReadFileDigests(wholePath)
            If Not DigestsMatch(ReadFileDigests(wholePath), expected.Length, expected.Sha256, expected.Sha1) Then Fail("paket utuh ditolak")

            Dim emptyPath As String = Path.Combine(folder, "kosong.nupkg")
            File.WriteAllBytes(emptyPath, New Byte() {})
            If ExistingPackageUsable(False, ReadFileDigests(emptyPath), expected.Length, expected.Sha256, expected.Sha1) Then Fail("paket 0 byte dianggap layak")

            Dim half(99999) As Byte
            Array.Copy(whole, half, half.Length)
            Dim halfPath As String = Path.Combine(folder, "separuh.nupkg")
            File.WriteAllBytes(halfPath, half)
            If ExistingPackageUsable(False, ReadFileDigests(halfPath), expected.Length, expected.Sha256, expected.Sha1) Then Fail("paket terpotong separuh dianggap layak")

            Dim zeroed(199999) As Byte
            Array.Copy(whole, zeroed, 100000)
            Dim zeroedPath As String = Path.Combine(folder, "nol.nupkg")
            File.WriteAllBytes(zeroedPath, zeroed)
            If ExistingPackageUsable(False, ReadFileDigests(zeroedPath), expected.Length, expected.Sha256, expected.Sha1) Then Fail("paket berisi nol separuh dianggap layak")
            If ExistingPackageUsable(False, ReadFileDigests(zeroedPath), expected.Length, "", expected.Sha1) Then Fail("paket berisi nol separuh lolos lewat SHA-1")
        Finally
            Try
                Directory.Delete(folder, True)
            Catch
            End Try
        End Try
    End Sub

    ' ------------------------------------------------------------------ P-1209: salinan dengan batas jeda

    ' Aliran uji: memberi `chunkSize` byte tiap `delay`, sampai `total` byte; bila `hangAfter` >= 0, bacaan
    ' sesudah byte ke-`hangAfter` tidak pernah selesai (seperti sambungan yang putus diam-diam).
    Private NotInheritable Class ScriptedStream
        Inherits Stream

        Private ReadOnly _total As Long
        Private ReadOnly _chunkSize As Integer
        Private ReadOnly _delay As TimeSpan
        Private ReadOnly _hangAfter As Long
        Private _sent As Long = 0
        Friend ReadOnly Never As New TaskCompletionSource(Of Integer)()

        Friend Sub New(total As Long, chunkSize As Integer, delay As TimeSpan, hangAfter As Long)
            _total = total
            _chunkSize = chunkSize
            _delay = delay
            _hangAfter = hangAfter
        End Sub

        Public Overrides Async Function ReadAsync(buffer As Byte(), offset As Integer, count As Integer, cancellationToken As CancellationToken) As Task(Of Integer)
            If _hangAfter >= 0 AndAlso _sent >= _hangAfter Then Return Await Never.Task.ConfigureAwait(False)
            If _sent >= _total Then Return 0
            If _delay > TimeSpan.Zero Then Await Task.Delay(_delay, cancellationToken).ConfigureAwait(False)
            Dim n As Integer = CInt(Math.Min(Math.Min(CLng(count), CLng(_chunkSize)), _total - _sent))
            If _hangAfter >= 0 Then n = CInt(Math.Min(CLng(n), _hangAfter - _sent))
            For i As Integer = 0 To n - 1
                buffer(offset + i) = CByte((_sent + i) Mod 251)
            Next
            _sent += n
            Return n
        End Function

        Public Overrides Function Read(buffer As Byte(), offset As Integer, count As Integer) As Integer
            Return ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult()
        End Function

        Public Overrides ReadOnly Property CanRead As Boolean
            Get
                Return True
            End Get
        End Property
        Public Overrides ReadOnly Property CanSeek As Boolean
            Get
                Return False
            End Get
        End Property
        Public Overrides ReadOnly Property CanWrite As Boolean
            Get
                Return False
            End Get
        End Property
        Public Overrides ReadOnly Property Length As Long
            Get
                Throw New NotSupportedException()
            End Get
        End Property
        Public Overrides Property Position As Long
            Get
                Throw New NotSupportedException()
            End Get
            Set(value As Long)
                Throw New NotSupportedException()
            End Set
        End Property
        Public Overrides Sub Flush()
        End Sub
        Public Overrides Function Seek(offset As Long, origin As SeekOrigin) As Long
            Throw New NotSupportedException()
        End Function
        Public Overrides Sub SetLength(value As Long)
            Throw New NotSupportedException()
        End Sub
        Public Overrides Sub Write(buffer As Byte(), offset As Integer, count As Integer)
            Throw New NotSupportedException()
        End Sub
    End Class

    Private Sub CheckPattern(bytes As Byte(), expectedLength As Long, what As String)
        If bytes.LongLength <> expectedLength Then Fail(what & ": panjang " & bytes.LongLength.ToString() & ", seharusnya " & expectedLength.ToString())
        For i As Integer = 0 To bytes.Length - 1
            If bytes(i) <> CByte(i Mod 251) Then Fail(what & ": isi salah di byte " & i.ToString())
        Next
    End Sub

    Private Sub TestCopyComplete()
        Dim source As New ScriptedStream(300000, 81920, TimeSpan.Zero, -1)
        Dim target As New MemoryStream()
        Dim seen As New List(Of Integer)()
        CopyWithStallGuardAsync(source, target, 300000L, Sub(p) seen.Add(p), TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult()
        CheckPattern(target.ToArray(), 300000, "salinan utuh")
        If seen.Count = 0 OrElse seen(seen.Count - 1) <> 100 Then Fail("kemajuan tidak berakhir di 100")
        For i As Integer = 1 To seen.Count - 1
            If seen(i) <= seen(i - 1) Then Fail("kemajuan tidak naik")
        Next
        ' Tanpa panjang isi: tetap tersalin, tanpa laporan kemajuan.
        Dim silent As New List(Of Integer)()
        Dim target2 As New MemoryStream()
        CopyWithStallGuardAsync(New ScriptedStream(5000, 700, TimeSpan.Zero, -1), target2, Nothing, Sub(p) silent.Add(p), TimeSpan.FromSeconds(5), CancellationToken.None).GetAwaiter().GetResult()
        CheckPattern(target2.ToArray(), 5000, "salinan tanpa panjang isi")
        If silent.Count <> 0 Then Fail("kemajuan dilaporkan tanpa panjang isi")
    End Sub

    ' Sambungan lambat yang masih mengalir: lama seluruhnya (±3 detik) di atas batas jeda (2 detik), tetapi
    ' tiap jeda (0,1 detik) jauh di bawahnya (jarak 20 kali, supaya mesin uji yang sibuk tidak memerahkannya).
    ' Tidak boleh diputus.
    Private Sub TestCopySlowButFlowing()
        Dim source As New ScriptedStream(3000, 100, TimeSpan.FromMilliseconds(100), -1)
        Dim target As New MemoryStream()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        CopyWithStallGuardAsync(source, target, 3000L, Nothing, TimeSpan.FromSeconds(2), CancellationToken.None).GetAwaiter().GetResult()
        watch.Stop()
        CheckPattern(target.ToArray(), 3000, "salinan lambat")
        If watch.Elapsed < TimeSpan.FromMilliseconds(2500) Then Fail("uji sambungan lambat selesai terlalu cepat untuk membuktikan apa pun: " & watch.ElapsedMilliseconds.ToString() & " ms")
    End Sub

    Private Sub TestCopyStalls()
        Dim source As New ScriptedStream(100000, 500, TimeSpan.Zero, 1000)
        Dim target As New MemoryStream()
        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim stalled As DownloadStalledException = Nothing
        Dim work As Task = CopyWithStallGuardAsync(source, target, 100000L, Nothing, TimeSpan.FromMilliseconds(400), CancellationToken.None)
        ' Ditunggu dengan batas, supaya penjaga yang rusak memerahkan uji ini dan bukan menggantungkannya.
        If Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(30))).GetAwaiter().GetResult() IsNot work Then
            Fail("bacaan yang berhenti tidak diakhiri (salinan menggantung)")
        End If
        watch.Stop()
        If work.Exception IsNot Nothing Then stalled = TryCast(work.Exception.GetBaseException(), DownloadStalledException)
        If stalled Is Nothing Then Fail("bacaan yang berhenti tidak berakhir dengan DownloadStalledException")
        If stalled.BytesReceived <> 1000 Then Fail("jumlah byte diterima salah: " & stalled.BytesReceived.ToString())
        If watch.Elapsed < TimeSpan.FromMilliseconds(350) OrElse watch.Elapsed > TimeSpan.FromSeconds(10) Then Fail("lama sampai diakhiri tidak wajar: " & watch.ElapsedMilliseconds.ToString() & " ms")
        CheckPattern(target.ToArray(), 1000, "isi sebelum berhenti")
        If stalled.Message.IndexOf("\"c) >= 0 OrElse stalled.Message.IndexOf("/"c) >= 0 Then Fail("teks galat memuat jalur")
        ' Bacaan yang ditinggalkan boleh gagal belakangan tanpa mengganggu apa pun.
        source.Never.TrySetException(New IOException("sambungan ditutup"))
    End Sub

    ' ------------------------------------------------------------------ P-1209: pengunduh agen melawan server sungguhan

    ' Server TCP kecil: tiap sambungan dijawab kepala HTTP berpanjang `total`, lalu isi menurut `mode`:
    '   "full"  seluruh isi sekaligus;
    '   "slow"  isi dicicil `chunk` byte tiap `pause` (mengalir terus);
    '   "stall" `sendBeforeStall` byte lalu diam, sambungan dibiarkan terbuka.
    Private NotInheritable Class TinyServer
        Implements IDisposable

        Private ReadOnly _listener As TcpListener
        Private ReadOnly _open As New List(Of TcpClient)()
        Private ReadOnly _mode As String
        Private ReadOnly _total As Integer
        Private ReadOnly _chunk As Integer
        Private ReadOnly _pause As TimeSpan
        Private ReadOnly _sendBeforeStall As Integer
        Private _stopped As Boolean = False
        Friend Connections As Integer = 0

        Friend Sub New(mode As String, total As Integer, chunk As Integer, pause As TimeSpan, sendBeforeStall As Integer)
            _mode = mode
            _total = total
            _chunk = chunk
            _pause = pause
            _sendBeforeStall = sendBeforeStall
            _listener = New TcpListener(IPAddress.Loopback, 0)
            _listener.Start()
            Dim worker As New Thread(AddressOf AcceptLoop)
            worker.IsBackground = True
            worker.Start()
        End Sub

        Friend ReadOnly Property Url As String
            Get
                Return "http://127.0.0.1:" & DirectCast(_listener.LocalEndpoint, IPEndPoint).Port.ToString() & "/Paket-Uji-1.6.1-full.nupkg"
            End Get
        End Property

        Private Sub AcceptLoop()
            While Not _stopped
                Dim client As TcpClient = Nothing
                Try
                    client = _listener.AcceptTcpClient()
                Catch
                    Return
                End Try
                Interlocked.Increment(Connections)
                SyncLock _open
                    _open.Add(client)
                End SyncLock
                Dim captured As TcpClient = client
                Dim serve As New Thread(Sub() ServeOne(captured))
                serve.IsBackground = True
                serve.Start()
            End While
        End Sub

        Private Sub ServeOne(client As TcpClient)
            Try
                Dim stream As NetworkStream = client.GetStream()
                ' Baca permintaan sampai baris kosong.
                Dim seen As New StringBuilder()
                Dim one(0) As Byte
                While seen.ToString().IndexOf(vbCrLf & vbCrLf, StringComparison.Ordinal) < 0
                    If stream.Read(one, 0, 1) <= 0 Then Return
                    seen.Append(ChrW(one(0)))
                End While
                Dim head As Byte() = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK" & vbCrLf & "Content-Type: application/octet-stream" & vbCrLf &
                                                             "Content-Length: " & _total.ToString() & vbCrLf & "Connection: close" & vbCrLf & vbCrLf)
                stream.Write(head, 0, head.Length)
                Dim body(_total - 1) As Byte
                For i As Integer = 0 To body.Length - 1
                    body(i) = CByte(i Mod 251)
                Next
                Select Case _mode
                    Case "full"
                        stream.Write(body, 0, body.Length)
                        client.Close()
                    Case "slow"
                        Dim sent As Integer = 0
                        While sent < _total AndAlso Not _stopped
                            Dim n As Integer = Math.Min(_chunk, _total - sent)
                            stream.Write(body, sent, n)
                            stream.Flush()
                            sent += n
                            Thread.Sleep(_pause)
                        End While
                        client.Close()
                    Case Else
                        stream.Write(body, 0, _sendBeforeStall)
                        stream.Flush()
                        ' Diam; sambungan ditutup saat server dibuang.
                End Select
            Catch
            End Try
        End Sub

        Public Sub Dispose() Implements IDisposable.Dispose
            _stopped = True
            Try
                _listener.Stop()
            Catch
            End Try
            SyncLock _open
                For Each c As TcpClient In _open
                    Try
                        c.Close()
                    Catch
                    End Try
                Next
            End SyncLock
        End Sub
    End Class

    Private Function TempTarget() As String
        Return Path.Combine(Path.GetTempPath(), "gama-dg-" & Guid.NewGuid().ToString("N") & ".partial")
    End Function

    Private Sub TestHttpComplete()
        Dim target As String = TempTarget()
        Try
            Using server As New TinyServer("full", 250000, 0, TimeSpan.Zero, 0)
                Dim seen As New List(Of Integer)()
                Dim downloader As New StallAwareDownloader(TimeSpan.FromSeconds(5))
                downloader.DownloadFile(server.Url, target, Sub(p) seen.Add(p), Nothing, 1.0).GetAwaiter().GetResult()
                CheckPattern(File.ReadAllBytes(target), 250000, "unduhan utuh")
                If seen.Count = 0 OrElse seen(seen.Count - 1) <> 100 Then Fail("kemajuan unduhan tidak berakhir di 100")
                If server.Connections <> 1 Then Fail("unduhan utuh memakai " & server.Connections.ToString() & " sambungan")
            End Using
        Finally
            Try
                File.Delete(target)
            Catch
            End Try
        End Try
    End Sub

    ' Sambungan lambat yang masih mengalir lewat HTTP sungguhan: ±5 detik seluruhnya, batas jeda 3 detik,
    ' jeda antar kiriman 0,2 detik.
    Private Sub TestHttpSlowButFlowing()
        Dim target As String = TempTarget()
        Try
            Using server As New TinyServer("slow", 25000, 1000, TimeSpan.FromMilliseconds(200), 0)
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Dim downloader As New StallAwareDownloader(TimeSpan.FromSeconds(3))
                downloader.DownloadFile(server.Url, target, Sub(p)
                                                            End Sub, Nothing, 1.0).GetAwaiter().GetResult()
                watch.Stop()
                CheckPattern(File.ReadAllBytes(target), 25000, "unduhan lambat")
                If watch.Elapsed < TimeSpan.FromSeconds(4) Then Fail("uji unduhan lambat selesai terlalu cepat: " & watch.ElapsedMilliseconds.ToString() & " ms")
                If server.Connections <> 1 Then Fail("unduhan lambat memakai " & server.Connections.ToString() & " sambungan")
            End Using
        Finally
            Try
                File.Delete(target)
            Catch
            End Try
        End Try
    End Sub

    ' Server mengirim sebagian lalu diam. Yang harus terjadi: panggilan unduh KEMBALI dengan
    ' DownloadStalledException (bukan menggantung), berkas tujuan tidak lagi dipegang, dan seluruhnya selesai
    ' dalam hitungan detik. Velopack mencoba sekali lagi dengan alamat huruf kecil, jadi dua sambungan.
    Private Sub TestHttpStalls()
        Dim target As String = TempTarget()
        Try
            Using server As New TinyServer("stall", 250000, 0, TimeSpan.Zero, 40000)
                Dim watch As Stopwatch = Stopwatch.StartNew()
                Dim stalled As DownloadStalledException = Nothing
                Dim downloader As New StallAwareDownloader(TimeSpan.FromMilliseconds(1500))
                Dim work As Task = downloader.DownloadFile(server.Url, target, Sub(p)
                                                                               End Sub, Nothing, 1.0)
                ' Ditunggu tanpa melempar galat tugasnya; galatnya dibaca di bawah.
                If Task.WhenAny(work, Task.Delay(TimeSpan.FromSeconds(60))).GetAwaiter().GetResult() IsNot work Then
                    Fail("unduhan yang berhenti tidak pernah kembali (menggantung)")
                End If
                watch.Stop()
                If work.Exception IsNot Nothing Then stalled = TryCast(work.Exception.GetBaseException(), DownloadStalledException)
                If stalled Is Nothing Then Fail("unduhan yang berhenti tidak berakhir dengan DownloadStalledException: " &
                                                If(work.Exception Is Nothing, "tanpa galat", work.Exception.GetBaseException().GetType().Name))
                If stalled.BytesReceived <> 40000 Then Fail("byte diterima sebelum berhenti: " & stalled.BytesReceived.ToString())
                If watch.Elapsed < TimeSpan.FromMilliseconds(1400) Then Fail("diakhiri sebelum batas jeda: " & watch.ElapsedMilliseconds.ToString() & " ms")
                If server.Connections < 1 OrElse server.Connections > 2 Then Fail("jumlah sambungan: " & server.Connections.ToString())
                ' Berkas tujuan sudah dilepas: bisa dibuka sendirian.
                Using probe As New FileStream(target, FileMode.Open, FileAccess.ReadWrite, FileShare.None)
                End Using
                Console.WriteLine("   unduhan berhenti → kembali sesudah " & watch.ElapsedMilliseconds.ToString() & " ms, " &
                                  server.Connections.ToString() & " sambungan")
            End Using
        Finally
            Try
                File.Delete(target)
            Catch
            End Try
        End Try
    End Sub

End Module
