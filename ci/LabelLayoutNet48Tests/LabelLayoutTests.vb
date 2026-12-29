' P-1226 (register repo Go, perintah pemilik 29 Des 2026): label QR barang = harga, QR(kode barang),
' tanggal harga. Kode barang tidak dicetak sebagai teks.
'
' Label digambar ke Bitmap dengan fungsi yang sama dengan jalur cetak (QrLabelLayout.DrawItemLabel).
' Kanvas memakai satuan perseratus inci seperti PrintDocument (lihat Render) dan lebih besar dari
' stiker, dengan ruang kosong di sekelilingnya, supaya tinta yang keluar dari stiker terlihat.
' Yang diukur di sini letak di bitmap, BUKAN hasil kertas: printer label, driver, dan ukuran stiker
' yang terpilih tetap harus dibuktikan dengan cetakan sungguhan.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Drawing
Imports System.Drawing.Imaging
Imports System.Drawing.Text
Imports System.Globalization
Imports System.IO
Imports System.Runtime.InteropServices

Module LabelLayoutTests

    ' Stiker 40 x 30 mm dalam perseratus inci; angka yang sama dicari SelectLabelStock (QrLabel.vb).
    Private Const LabelWidth As Integer = 157
    Private Const LabelHeight As Integer = 118
    ' Ruang kosong di sekeliling stiker pada kanvas (satuan sama).
    Private Const Margin As Integer = 20
    Private Const CanvasWidth As Integer = 200     ' >= LabelWidth + 2 * Margin
    Private Const CanvasHeight As Integer = 160    ' >= LabelHeight + 2 * Margin

    Private Const CanvasUnitDpi As Integer = 100   ' dpi kanvas: 1 piksel halaman = 1 satuan label (perseratus inci)
    Private Const MeasureDpi As Integer = 400      ' 4 piksel per satuan: dipakai semua pengukuran
    Private Const PrinterDpi As Integer = 203      ' printer label termal umumnya 203 dpi (8 titik per mm)
    Private Const InkLevel As Integer = 200        ' piksel = tinta bila salah satu warnanya di bawah angka ini

    ' Batas yang dijaga.
    Private Const MaxInkBottom As Double = 113.0   ' tinta terbawah label bertanggal
    Private Const QrInkTopMin As Double = 27.0     ' tinta QR mulai kira-kira y = 28 (label lama: kira-kira 50)
    Private Const QrInkTopMax As Double = 30.0
    Private Const QrInkLeftMin As Double = 12.0
    Private Const QrInkLeftMax As Double = 15.0
    Private Const MinQrToDateGap As Double = 1.0   ' jarak kosong antara QR dan tanggal
    ' Bitmap QR 70 piksel pada 96 dpi = 72,9 satuan; kotak hitamnya 21 kotak x 3 piksel = 63 piksel = 65,6 satuan.
    ' Batasnya longgar (tepi kotak melebar sedikit karena penghalusan gambar); salah satuan meleset jauh.
    Private Const QrInkSideMin As Double = 64.0
    Private Const QrInkSideMax As Double = 67.5
    ' Tinggi tinta angka "8" pada 17 pt (sel huruf 23,6 satuan): kira-kira 14 sampai 16 satuan.
    Private Const DigitInkHeightMin As Double = 11.0
    Private Const DigitInkHeightMax As Double = 18.0

    Private Const SamplePrice As String = "62,500"
    Private Const WidePriceComma As String = "9,999,999"
    Private Const WidePriceDot As String = "9.999.999"   ' pemisah ribuan setelan Indonesia
    Private Const ShortCode As String = "VJ1092"          ' 6 huruf
    Private Const LongCode As String = "VJ1234567890"     ' 12 huruf (batas panjang kode, CodeLength.vb)
    Private Const DatedFixture As String = "qr_item_label_price_date.sample.json"
    Private Const LegacyFixture As String = "qr_item_label.sample.json"   ' payload lama, tanpa `priceChangedOn`

    Private Structure InkBox
        Public HasInk As Boolean
        Public Left As Double
        Public Top As Double
        Public Right As Double
        Public Bottom As Double
    End Structure

    ' Salinan piksel satu gambar label. Letak dinyatakan dalam satuan label (0,0 = pojok kiri atas stiker).
    Private NotInheritable Class Raster
        Private ReadOnly _width As Integer
        Private ReadOnly _height As Integer
        Private ReadOnly _pixelsPerUnit As Double
        Private ReadOnly _pixels As Integer()

        Public Sub New(bmp As Bitmap, dpi As Integer)
            _width = bmp.Width
            _height = bmp.Height
            _pixelsPerUnit = dpi / 100.0
            _pixels = New Integer(_width * _height - 1) {}
            Dim data As BitmapData = bmp.LockBits(New Rectangle(0, 0, _width, _height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb)
            Try
                If data.Stride <> _width * 4 Then Throw New InvalidOperationException("Unexpected bitmap stride " & data.Stride & ".")
                Marshal.Copy(data.Scan0, _pixels, 0, _pixels.Length)
            Finally
                bmp.UnlockBits(data)
            End Try
        End Sub

        Private Function IsInk(x As Integer, y As Integer) As Boolean
            Dim v As Integer = _pixels(y * _width + x)
            Dim b As Integer = v And &HFF
            Dim g As Integer = (v >> 8) And &HFF
            Dim r As Integer = (v >> 16) And &HFF
            Return Math.Min(r, Math.Min(g, b)) < InkLevel
        End Function

        Private Function RowOf(labelY As Double) As Integer
            Return Math.Max(0, Math.Min(_height, CInt(Math.Ceiling((labelY + Margin) * _pixelsPerUnit))))
        End Function

        Private Function ColumnOf(labelX As Double) As Integer
            Return Math.Max(0, Math.Min(_width, CInt(Math.Ceiling((labelX + Margin) * _pixelsPerUnit))))
        End Function

        ' Kotak terkecil yang memuat semua tinta pada baris fromY (termasuk) sampai toY (tidak termasuk).
        Public Function InkBounds(fromY As Double, toY As Double) As InkBox
            Dim minX As Integer = Integer.MaxValue
            Dim minY As Integer = Integer.MaxValue
            Dim maxX As Integer = -1
            Dim maxY As Integer = -1
            For y As Integer = RowOf(fromY) To RowOf(toY) - 1
                For x As Integer = 0 To _width - 1
                    If IsInk(x, y) Then
                        If x < minX Then minX = x
                        If x > maxX Then maxX = x
                        If y < minY Then minY = y
                        If y > maxY Then maxY = y
                    End If
                Next
            Next
            Dim box As New InkBox()
            If maxX < 0 Then Return box
            box.HasInk = True
            box.Left = minX / _pixelsPerUnit - Margin
            box.Top = minY / _pixelsPerUnit - Margin
            box.Right = (maxX + 1) / _pixelsPerUnit - Margin
            box.Bottom = (maxY + 1) / _pixelsPerUnit - Margin
            Return box
        End Function

        Public Function WholeInkBounds() As InkBox
            Return InkBounds(-Margin, CanvasHeight - Margin)
        End Function

        ' Benar bila semua piksel di dalam kotak itu sama persis dengan gambar lain.
        Public Function SameRegion(other As Raster, fromX As Double, fromY As Double, toX As Double, toY As Double) As Boolean
            If other._width <> _width OrElse other._height <> _height Then Return False
            For y As Integer = RowOf(fromY) To RowOf(toY) - 1
                For x As Integer = ColumnOf(fromX) To ColumnOf(toX) - 1
                    If _pixels(y * _width + x) <> other._pixels(y * _width + x) Then Return False
                Next
            Next
            Return True
        End Function

        Public Function SameRows(other As Raster, fromY As Double, toY As Double) As Boolean
            Return SameRegion(other, -Margin, fromY, CanvasWidth - Margin, toY)
        End Function

        Public Function SameAs(other As Raster) As Boolean
            Return SameRows(other, -Margin, CanvasHeight - Margin)
        End Function
    End Class

    Friend Sub Run(fixturesFolder As String, outputFolder As String)
        Directory.CreateDirectory(outputFolder)
        Dim sampleDate As String = FormatPriceChangeDate("2026-12-29")
        If sampleDate <> "29/12/2026" Then Throw New InvalidOperationException("Sample date text is [" & sampleDate & "].")

        ' Gambar pratinjau disimpan LEBIH DULU supaya tetap terunggah walau pemeriksaan di bawah merah.
        SavePreviews(outputFolder, sampleDate)

        CheckFonts()
        CheckQrBitmap()
        CheckCanvasUnits()
        CheckLayout(ShortCode, sampleDate)
        CheckLayout(LongCode, sampleDate)
        CheckMissingDateTextDrawsNoDateLine()
        CheckWidePrice(WidePriceComma, sampleDate)
        CheckWidePrice(WidePriceDot, sampleDate)
        CheckQrReadable(sampleDate)
        CheckPayloadToLabel(fixturesFolder)
        Console.WriteLine("Item label layout (P-1226) on .NET Framework " & Environment.Version.ToString() &
                          ": fonts, canvas units, ink bounds, date line on/off, QR position, QR readability and " &
                          "payload-to-label wiring passed (bitmap only, not paper).")
    End Sub

    ' Menggambar satu label ke kanvas putih. Satuan gambar = perseratus inci, seperti PrintDocument.
    '
    ' Caranya: kanvas diberi resolusi 100 dpi dan satuan halaman piksel, sehingga 1 piksel halaman =
    ' perseratus inci. Dua hal yang menentukan ukuran di PrintDocument lalu berlaku sama di sini:
    ' huruf N pt menjadi N / 72 inci, dan DrawImage(qr, x, y) tanpa ukuran menggambar bitmap pada
    ' ukuran fisiknya (piksel bitmap / dpi bitmap). Pembesaran ke `dpi` piksel per inci memakai
    ' ScaleTransform, yang berlaku untuk huruf dan gambar sekaligus. Sengaja TIDAK memakai
    ' PageUnit Inch + PageScale 0.01: ukuran DrawImage tanpa ukuran di bawah PageScale tidak pernah
    ' dibuktikan di Windows. CheckCanvasUnits memerahkan uji bila kanvas ini pun tidak sesuai.
    Private Function Render(dpi As Integer, hint As TextRenderingHint, painter As Action(Of Graphics)) As Bitmap
        Dim scale As Double = dpi / 100.0
        Dim bmp As New Bitmap(CInt(Math.Ceiling(CanvasWidth * scale)), CInt(Math.Ceiling(CanvasHeight * scale)), PixelFormat.Format32bppArgb)
        Try
            bmp.SetResolution(CanvasUnitDpi, CanvasUnitDpi)
            Using g As Graphics = Graphics.FromImage(bmp)
                g.Clear(Color.White)
                g.PageUnit = GraphicsUnit.Pixel
                g.TextRenderingHint = hint
                g.ScaleTransform(CSng(scale), CSng(scale))
                g.TranslateTransform(Margin, Margin)
                painter(g)
            End Using
            bmp.SetResolution(dpi, dpi)   ' berkas pratinjau membawa dpi sebenarnya; tidak mengubah piksel
        Catch
            bmp.Dispose()
            Throw
        End Try
        Return bmp
    End Function

    Private Function Render(dpi As Integer, hint As TextRenderingHint, priceText As String, qrValue As String, dateText As String) As Bitmap
        Return Render(dpi, hint, Sub(g As Graphics) DrawItemLabel(g, priceText, qrValue, dateText))
    End Function

    Private Function RenderForMeasure(priceText As String, qrValue As String, dateText As String) As Bitmap
        Return Render(MeasureDpi, TextRenderingHint.AntiAlias, priceText, qrValue, dateText)
    End Function

    ' Huruf: GDI+ diam-diam mengganti huruf bila "Courier New" tidak terpasang; Font.Name lalu berisi
    ' nama pengganti.
    Private Sub CheckFonts()
        Using priceFont As Font = CreatePriceFont(), dateFont As Font = CreateDateFont()
            ExpectFont("price", priceFont, PriceFontSize)
            ExpectFont("date", dateFont, DateFontSize)
        End Using
    End Sub

    Private Sub ExpectFont(name As String, f As Font, points As Integer)
        If f.Name <> "Courier New" OrElse f.FontFamily.Name <> "Courier New" Then
            Throw New InvalidOperationException("The " & name & " font is '" & f.Name & "' (family '" & f.FontFamily.Name & "'), expected 'Courier New'.")
        End If
        If Not f.Bold OrElse f.Unit <> GraphicsUnit.Point OrElse Math.Abs(f.SizeInPoints - points) > 0.01F Then
            Throw New InvalidOperationException("The " & name & " font is not " & points & " pt bold: " & f.ToString())
        End If
    End Sub

    ' Ukuran QR di kertas = piksel bitmap dibagi dpi bitmap (DrawImage tanpa ukuran). Dicatat supaya
    ' terlihat bila Windows memberi dpi lain dari 96.
    Private Sub CheckQrBitmap()
        Using qr As Bitmap = EncodeQr(ShortCode, QrBitmapSize)
            Console.WriteLine("   QR bitmap: " & qr.Width & "x" & qr.Height & " px at " & Num(qr.HorizontalResolution) & "x" & Num(qr.VerticalResolution) & " dpi")
            If qr.Width <> QrBitmapSize OrElse qr.Height <> QrBitmapSize Then
                Throw New InvalidOperationException("QR bitmap is " & qr.Width & "x" & qr.Height & " px, expected " & QrBitmapSize & ".")
            End If
            If Math.Abs(qr.HorizontalResolution - 96.0F) > 0.5F OrElse Math.Abs(qr.VerticalResolution - 96.0F) > 0.5F Then
                Throw New InvalidOperationException("QR bitmap resolution is " & Num(qr.HorizontalResolution) & "x" & Num(qr.VerticalResolution) &
                                                    " dpi, not 96. This is a property of the machine running the test (display scaling), not of the label code; " &
                                                    "the printed QR size and every position checked below assume 96 dpi.")
            End If
        End Using
    End Sub

    ' Kanvas uji harus berperilaku seperti halaman PrintDocument sebelum angka lain dipercaya:
    ' kotak hitam QR kira-kira 65,6 x 65,6 satuan mulai (13,1 ; 28,1), dan angka 17 pt setinggi
    ' kira-kira 14 sampai 16 satuan. Merah di sini berarti KANVAS UJI yang salah satuan, bukan kode cetak.
    Private Sub CheckCanvasUnits()
        Using qrBmp As Bitmap = RenderForMeasure("", ShortCode, ""), digitBmp As Bitmap = RenderForMeasure("8", ShortCode, "")
            Dim qrBox As InkBox = New Raster(qrBmp, MeasureDpi).WholeInkBounds()
            Dim digitBox As InkBox = New Raster(digitBmp, MeasureDpi).InkBounds(-Margin, QrTop)
            Console.WriteLine("   canvas: QR ink " & Describe(qrBox) & "; digit 8 ink " & Describe(digitBox))
            If Not qrBox.HasInk Then Throw New InvalidOperationException("Test canvas: the QR-only label has no ink.")
            Dim qrWidth As Double = qrBox.Right - qrBox.Left
            Dim qrHeight As Double = qrBox.Bottom - qrBox.Top
            If qrWidth < QrInkSideMin OrElse qrWidth > QrInkSideMax OrElse qrHeight < QrInkSideMin OrElse qrHeight > QrInkSideMax Then
                Throw New InvalidOperationException("Test canvas does not reproduce print units: QR ink is " & Num(qrWidth) & " x " & Num(qrHeight) &
                                                    " units, expected about 65.6 x 65.6 (a 70 px bitmap at 96 dpi drawn in hundredths of an inch). " &
                                                    "Fix the canvas in Render, not the label code.")
            End If
            If Not digitBox.HasInk Then Throw New InvalidOperationException("Test canvas: the digit 8 has no ink above the QR.")
            Dim digitHeight As Double = digitBox.Bottom - digitBox.Top
            If digitHeight < DigitInkHeightMin OrElse digitHeight > DigitInkHeightMax Then
                Throw New InvalidOperationException("Test canvas does not reproduce print units: a 17 pt digit is " & Num(digitHeight) &
                                                    " units tall, expected about 14 to 16. Fix the canvas in Render, not the label code.")
            End If
        End Using
    End Sub

    Private Sub CheckLayout(code As String, sampleDate As String)
        Using datedBmp As Bitmap = RenderForMeasure(SamplePrice, code, sampleDate),
              plainBmp As Bitmap = RenderForMeasure(SamplePrice, code, ""),
              qrOnlyBmp As Bitmap = RenderForMeasure("", code, "")
            Dim dated As New Raster(datedBmp, MeasureDpi)
            Dim plain As New Raster(plainBmp, MeasureDpi)
            Dim qrOnly As New Raster(qrOnlyBmp, MeasureDpi)

            Dim whole As InkBox = dated.WholeInkBounds()
            Dim qrBox As InkBox = qrOnly.WholeInkBounds()
            If Not qrBox.HasInk Then Throw New InvalidOperationException(code & ": the QR-only label has no ink.")
            Dim priceBox As InkBox = dated.InkBounds(-Margin, QrTop)
            Dim dateBox As InkBox = dated.InkBounds(qrBox.Bottom + 0.25, CanvasHeight - Margin)
            Console.WriteLine("   " & code & ": all ink " & Describe(whole) & "; price " & Describe(priceBox) &
                              "; QR " & Describe(qrBox) & "; date " & Describe(dateBox))

            ' (1) Semua tinta di dalam stiker 157 x 118, dan tinta terbawah tidak lewat batas.
            ExpectInsideLabel(code & " dated label", whole)
            If whole.Bottom > MaxInkBottom Then
                Throw New InvalidOperationException(code & ": lowest ink at y=" & Num(whole.Bottom) & " is below " & Num(MaxInkBottom) & ".")
            End If

            ' (2) QR mulai kira-kira y = 28: baris kode barang di atas QR sudah tidak ada.
            If qrBox.Top < QrInkTopMin OrElse qrBox.Top > QrInkTopMax OrElse qrBox.Left < QrInkLeftMin OrElse qrBox.Left > QrInkLeftMax Then
                Throw New InvalidOperationException(code & ": QR ink starts at x=" & Num(qrBox.Left) & ", y=" & Num(qrBox.Top) & ", expected about x=13, y=28.")
            End If
            If qrBox.Bottom > DateTop Then
                Throw New InvalidOperationException(code & ": QR ink ends at y=" & Num(qrBox.Bottom) & ", inside the date line (y=" & Num(DateTop) & ").")
            End If
            ExpectInsideLabel(code & " QR", qrBox)

            ' (3) Urutan harga, QR, tanggal: harga di atas QR, tanggal di bawah QR dan tidak menempel.
            If Not priceBox.HasInk OrElse priceBox.Top < PriceTop Then
                Throw New InvalidOperationException(code & ": price ink above the QR is missing or starts above y=" & Num(PriceTop) & ".")
            End If
            If Not dateBox.HasInk Then Throw New InvalidOperationException(code & ": the dated label has no ink below the QR.")
            If dateBox.Top < DateTop OrElse dateBox.Top - qrBox.Bottom < MinQrToDateGap Then
                Throw New InvalidOperationException(code & ": date ink starts at y=" & Num(dateBox.Top) & ", QR ends at y=" & Num(qrBox.Bottom) & "; the gap is too small.")
            End If

            ' (4) Tanggal tidak menimpa QR: bagian dalam kotak QR sama persis dengan label yang hanya berisi QR.
            If Not dated.SameRegion(qrOnly, qrBox.Left + 1, qrBox.Top + 1, qrBox.Right - 1, qrBox.Bottom - 1) Then
                Throw New InvalidOperationException(code & ": something is drawn over the QR on the dated label.")
            End If

            ' (5) Tanpa tanggal: tidak ada tinta dari y = 95 ke bawah, dan bagian atasnya sama persis.
            If plain.InkBounds(DateTop, CanvasHeight - Margin).HasInk Then
                Throw New InvalidOperationException(code & ": the label without a date has ink at or below y=" & Num(DateTop) & ".")
            End If
            If Not plain.SameRows(dated, -Margin, DateTop) Then
                Throw New InvalidOperationException(code & ": price and QR differ between the label with and without a date.")
            End If
            ExpectInsideLabel(code & " label without date", plain.WholeInkBounds())
        End Using
    End Sub

    ' Teks tanggal Nothing digambar sama persis dengan teks tanggal kosong (tanpa baris tanggal).
    ' Penolakan bentuk tanggal diuji di QrLabelFormatTests; jalur dari payload di CheckPayloadToLabel.
    Private Sub CheckMissingDateTextDrawsNoDateLine()
        Using plainBmp As Bitmap = RenderForMeasure(SamplePrice, ShortCode, ""),
              nothingBmp As Bitmap = RenderForMeasure(SamplePrice, ShortCode, Nothing)
            If Not New Raster(plainBmp, MeasureDpi).SameAs(New Raster(nothingBmp, MeasureDpi)) Then
                Throw New InvalidOperationException("A Nothing date text does not draw the same label as an empty one.")
            End If
        End Using
    End Sub

    ' Harga tujuh angka dengan pemisah ribuan dan tanggal tetap di dalam lebar stiker.
    Private Sub CheckWidePrice(priceText As String, sampleDate As String)
        Using bmp As Bitmap = RenderForMeasure(priceText, LongCode, sampleDate)
            Dim raster As New Raster(bmp, MeasureDpi)
            Dim whole As InkBox = raster.WholeInkBounds()
            Dim priceBox As InkBox = raster.InkBounds(-Margin, QrTop)
            Dim dateBox As InkBox = raster.InkBounds(DateTop, CanvasHeight - Margin)
            Console.WriteLine("   price " & priceText & ": price ink right edge x=" & Num(priceBox.Right) & ", date ink right edge x=" & Num(dateBox.Right) &
                              " (label width " & LabelWidth & ")")
            ExpectInsideLabel("label with price " & priceText, whole)
            If Not priceBox.HasInk OrElse priceBox.Right > LabelWidth Then
                Throw New InvalidOperationException("Price " & priceText & " runs past the label width: x=" & Num(priceBox.Right) & ".")
            End If
            If Not dateBox.HasInk OrElse dateBox.Right > LabelWidth Then
                Throw New InvalidOperationException("The date runs past the label width: x=" & Num(dateBox.Right) & ".")
            End If
            If whole.Bottom > MaxInkBottom Then
                Throw New InvalidOperationException("Price " & priceText & ": lowest ink at y=" & Num(whole.Bottom) & " is below " & Num(MaxInkBottom) & ".")
            End If
        End Using
    End Sub

    ' QR dibaca kembali dari gambar label (bukan dari bitmap QR sebelum digambar), pada ukuran pengukuran
    ' dan pada 203 dpi hitam-putih yang mendekati printer label; isinya harus kode barang.
    Private Sub CheckQrReadable(sampleDate As String)
        For Each code As String In {ShortCode, LongCode}
            For Each dateText As String In {sampleDate, ""}
                Using bmp As Bitmap = RenderForMeasure(SamplePrice, code, dateText)
                    ExpectDecoded(bmp, MeasureDpi, code, MeasureDpi & " dpi, date [" & dateText & "]")
                End Using
                Using bmp As Bitmap = Render(PrinterDpi, TextRenderingHint.SingleBitPerPixelGridFit, SamplePrice, code, dateText)
                    ExpectDecoded(bmp, PrinterDpi, code, PrinterDpi & " dpi, date [" & dateText & "]")
                End Using
            Next
        Next
    End Sub

    ' QR dibaca dari gambar label UTUH: itu yang menunjukkan tulisan harga dan tanggal tidak
    ' mengganggu pembacaan (tinta tanggal hanya kira-kira satu kotak QR di bawah QR). Pada ukuran
    ' pengukuran (400 dpi) gagal baca dari label utuh = merah. Hanya pada 203 dpi hitam-putih, yang
    ' kotak QR-nya tidak jatuh tepat di piksel, pembaca boleh dicoba lagi pada daerah QR saja; itu
    ' DICATAT di keluaran sebagai WARNING dan berarti isi QR benar tetapi pencarian QR di label utuh
    ' pada ukuran itu tidak terbukti. Merah juga bila isinya bukan kode barang.
    Private Sub ExpectDecoded(bmp As Bitmap, dpi As Integer, code As String, context As String)
        Dim text As String = DecodeQr(bmp)
        Dim source As String = "whole label"
        If text Is Nothing Then
            If dpi <> PrinterDpi Then
                Throw New InvalidOperationException("QR for " & code & " was not found on the whole label image (" & context &
                                                    "); the price or date text may be too close to the QR.")
            End If
            Dim scale As Double = dpi / 100.0
            Dim side As Double = QrBitmapSize * 100.0 / 96.0   ' sisi bitmap QR dalam satuan label pada 96 dpi
            Dim area As New Rectangle(CInt(Math.Floor((LabelLeft + Margin) * scale)), CInt(Math.Floor((QrTop + Margin) * scale)),
                                      CInt(Math.Ceiling(side * scale)), CInt(Math.Ceiling(side * scale)))
            area.Intersect(New Rectangle(0, 0, bmp.Width, bmp.Height))
            Using qrArea As Bitmap = bmp.Clone(area, PixelFormat.Format32bppArgb)
                text = DecodeQr(qrArea)
            End Using
            source = "QR area only"
            Console.WriteLine("   WARNING: QR for " & code & " was not found on the whole label image (" & context & "); retried on the QR area.")
        End If
        If text Is Nothing Then Throw New InvalidOperationException("QR for " & code & " is not readable on the label (" & context & ").")
        If Not String.Equals(text, code, StringComparison.Ordinal) Then
            Throw New InvalidOperationException("QR for " & code & " reads [" & text & "] (" & context & ", " & source & ").")
        End If
        Console.WriteLine("   QR " & code & " read back from " & source & " (" & context & ")")
    End Sub

    ' Dari payload sampai gambar: fixture dibaca dengan cara baca agen, diubah menjadi teks label oleh
    ' BuildItemLabelTexts, lalu digambar lewat DrawItemLabel(g, texts) — tiga langkah yang sama dengan
    ' QrLabel.RenderQrItem. Bila teks tertukar tempat (kode barang tercetak sebagai harga, harga menjadi
    ' isi QR, tanggal di baris harga), QR tidak lagi berisi kode barang atau gambarnya tidak lagi sama
    ' dengan label yang digambar dari tiga teks yang ditulis tangan di sini.
    Private Sub CheckPayloadToLabel(fixturesFolder As String)
        ExpectFixtureLabel(fixturesFolder, DatedFixture, "VJ1092", 62500, "29/12/2026")
        ExpectFixtureLabel(fixturesFolder, LegacyFixture, "BRG-00123", 75000, "")
    End Sub

    Private Sub ExpectFixtureLabel(fixturesFolder As String, fixtureName As String, expectedCode As String,
                                   expectedPrice As Double, expectedDate As String)
        Dim payload As QrItemLabelPayload = ReadLabelPayload(File.ReadAllText(Path.Combine(fixturesFolder, fixtureName)))
        Dim texts As ItemLabelTexts = BuildItemLabelTexts(payload)
        ' Harga mengikuti pemisah ribuan mesin ini; yang dijaga di sini tempatnya, bukan pemisahnya.
        Dim expectedPriceText As String = expectedPrice.ToString("###,###")
        Using fromPayloadBmp As Bitmap = Render(MeasureDpi, TextRenderingHint.AntiAlias, Sub(g As Graphics) DrawItemLabel(g, texts)),
              byHandBmp As Bitmap = RenderForMeasure(expectedPriceText, expectedCode, expectedDate)
            Dim fromPayload As New Raster(fromPayloadBmp, MeasureDpi)
            ExpectDecoded(fromPayloadBmp, MeasureDpi, expectedCode, "fixture " & fixtureName)
            If Not fromPayload.SameAs(New Raster(byHandBmp, MeasureDpi)) Then
                Throw New InvalidOperationException(fixtureName & ": the label drawn from the payload differs from price [" & expectedPriceText &
                                                    "], QR [" & expectedCode & "], date [" & expectedDate & "] drawn directly.")
            End If
            Dim hasDateLine As Boolean = fromPayload.InkBounds(DateTop, CanvasHeight - Margin).HasInk
            If hasDateLine <> (expectedDate <> "") Then
                Throw New InvalidOperationException(fixtureName & ": date line present = " & hasDateLine.ToString() & ", expected " & (expectedDate <> "").ToString() & ".")
            End If
            If Not fromPayload.InkBounds(-Margin, QrTop).HasInk Then
                Throw New InvalidOperationException(fixtureName & ": no price ink above the QR.")
            End If
            Console.WriteLine("   fixture " & fixtureName & ": payload drawn as price [" & texts.PriceText & "], QR [" & texts.QrValue &
                              "], date [" & texts.DateText & "]")
        End Using
    End Sub

    Private Function DecodeQr(bmp As Bitmap) As String
        Dim reader As New ZXing.BarcodeReader()
        reader.Options.PossibleFormats = New List(Of ZXing.BarcodeFormat) From {ZXing.BarcodeFormat.QR_CODE}
        reader.Options.TryHarder = True
        Dim result As ZXing.Result = reader.Decode(bmp)
        If result Is Nothing Then Return Nothing
        Return result.Text
    End Function

    Private Sub ExpectInsideLabel(name As String, box As InkBox)
        If Not box.HasInk Then Throw New InvalidOperationException(name & ": no ink at all.")
        If box.Left < 0 OrElse box.Top < 0 OrElse box.Right > LabelWidth OrElse box.Bottom > LabelHeight Then
            Throw New InvalidOperationException(name & ": ink " & Describe(box) & " leaves the " & LabelWidth & " x " & LabelHeight & " label.")
        End If
    End Sub

    ' Pratinjau untuk dilihat mata (berkas hasil run CI): garis abu-abu = tepi stiker 157 x 118.
    Private Sub SavePreviews(outputFolder As String, sampleDate As String)
        SavePreview(outputFolder, "item-label-with-date.png", MeasureDpi, TextRenderingHint.AntiAlias, SamplePrice, ShortCode, sampleDate)
        SavePreview(outputFolder, "item-label-without-date.png", MeasureDpi, TextRenderingHint.AntiAlias, SamplePrice, ShortCode, "")
        SavePreview(outputFolder, "item-label-with-date-203dpi.png", PrinterDpi, TextRenderingHint.SingleBitPerPixelGridFit, SamplePrice, ShortCode, sampleDate)
        SavePreview(outputFolder, "item-label-without-date-203dpi.png", PrinterDpi, TextRenderingHint.SingleBitPerPixelGridFit, SamplePrice, ShortCode, "")
        SavePreview(outputFolder, "item-label-wide-price-long-code.png", MeasureDpi, TextRenderingHint.AntiAlias, WidePriceComma, LongCode, sampleDate)
    End Sub

    Private Sub SavePreview(outputFolder As String, fileName As String, dpi As Integer, hint As TextRenderingHint,
                            priceText As String, qrValue As String, dateText As String)
        Dim scale As Double = dpi / 100.0
        Using bmp As Bitmap = Render(dpi, hint, priceText, qrValue, dateText)
            Using g As Graphics = Graphics.FromImage(bmp)
                g.PageUnit = GraphicsUnit.Pixel
                Using edge As New Pen(Color.FromArgb(150, 150, 150), 1.0F)
                    ' Garis digambar tepat di LUAR stiker supaya tidak menutupi tinta di tepinya.
                    g.DrawRectangle(edge, CSng(Margin * scale) - 1.0F, CSng(Margin * scale) - 1.0F,
                                    CSng(LabelWidth * scale) + 1.0F, CSng(LabelHeight * scale) + 1.0F)
                End Using
            End Using
            Dim target As String = Path.Combine(outputFolder, fileName)
            bmp.Save(target, ImageFormat.Png)
            Console.WriteLine("   preview " & target & " (" & bmp.Width & "x" & bmp.Height & " px, " & dpi & " dpi)")
        End Using
    End Sub

    Private Function Describe(box As InkBox) As String
        If Not box.HasInk Then Return "(none)"
        Return "x " & Num(box.Left) & ".." & Num(box.Right) & ", y " & Num(box.Top) & ".." & Num(box.Bottom)
    End Function

    Private Function Num(value As Double) As String
        Return value.ToString("0.00", CultureInfo.InvariantCulture)
    End Function

End Module
