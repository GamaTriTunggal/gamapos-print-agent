' P-1226 (register repo Go, perintah pemilik 29 Des 2026): label QR barang membawa tanggal harga
' (artinya ditentukan server) lewat isian opsional `priceChangedOn` (teks yyyy-MM-dd), dicetak dd/MM/yyyy.
' Murni (tanpa System.Drawing): jalan di .NET 8 (ci/SchemaGateTests, Linux/Windows) dan ditautkan
' juga ke ci/LabelLayoutNet48Tests supaya cara baca Newtonsoft diuji di runtime agen (net48).
Option Strict On
Option Explicit On

Imports System
Imports System.Globalization
Imports System.IO
Imports Newtonsoft.Json

Module QrLabelFormatTests
    Friend Sub Run(fixturesFolder As String)
        CheckLayoutNumbers()
        CheckDateTable()
        CheckDateIgnoresWindowsRegion()
        CheckFixtures(fixturesFolder)
        CheckPayloadVariants()
        CheckItemLabelTexts()
        Console.WriteLine("Item label (P-1226): layout numbers, price-change date format under five Windows regions, " &
                          "priceChangedOn payload reading (old fixture, new fixture, malformed values), " &
                          "and payload-to-label texts passed.")
    End Sub

    ' Angka letak label yang disetujui pemilik lewat P-1226. Mengubahnya = perubahan cetakan armada
    ' (aturan mutlak 3): ubah angka di sini, docs/printer-v1-formatting.md, dan bukti kertasnya bersama-sama.
    Private Sub CheckLayoutNumbers()
        If LabelFontName <> "Courier New" OrElse LabelLeft <> 10.0F OrElse
           PriceTop <> 3.0F OrElse PriceFontSize <> 17 OrElse
           QrTop <> 25.0F OrElse QrBitmapSize <> 70 OrElse
           DateTop <> 95.0F OrElse DateFontSize <> 12 OrElse
           LabelPriceFormat <> "###,###" Then
            Throw New InvalidOperationException("Item label layout numbers changed without updating this test and the paper evidence.")
        End If
    End Sub

    Private Sub CheckDateTable()
        ' Tiga baris terakhir: agen tidak menyaring tanggal penanda. Bila barang tidak punya tanggal
        ' harga, server yang tidak mengirim `priceChangedOn` (docs/printer-v1-formatting.md bagian label).
        Dim accepted As (Iso As String, Printed As String)() = {
            ("2026-12-29", "29/12/2026"),
            ("2026-01-05", "05/01/2026"),
            ("2028-02-29", "29/02/2028"),
            ("2000-02-29", "29/02/2000"),
            ("1000-01-01", "01/01/1000"),
            ("0001-01-01", "01/01/0001"),
            ("1970-01-01", "01/01/1970")
        }
        For Each scenario In accepted
            Expect("date " & scenario.Iso, FormatPriceChangeDate(scenario.Iso), scenario.Printed)
        Next
        ' Semua bentuk lain = "" (label tanpa baris tanggal), tidak pernah galat.
        Dim rejected As String() = {
            Nothing, "", " ", "          ",
            "2026-12-29T00:00:00", "2026-12-29T00:00:00Z", "2026-12-29 00:00:00",
            "12/29/2026 00:00:00", "12/29/2026", "29/12/2026", "29-12-2026",
            "2026/12/29", "2026.12.29", "20261229", "2026-12-2", "2026-1-29", "26-12-29",
            " 2026-12-29", "2026-12-29 ", "2026-12-29Z", "2026-12-29" & vbLf,
            "2026-02-30", "2027-02-29", "1900-02-29", "2026-13-01", "2026-00-10", "2026-12-00", "2026-12-32",
            "0000-01-01", "+026-12-29", "-026-12-29", "2026-1a-29", "abcd-ef-gh",
            ChrW(&HFF12) & "026-12-29", "2026-12-2" & ChrW(&H669)   ' angka lebar penuh dan angka Arab
        }
        For Each iso In rejected
            Expect("rejected date [" & If(iso, "Nothing") & "]", FormatPriceChangeDate(iso), "")
        Next
    End Sub

    ' Hasil tidak boleh ikut setelan wilayah Windows: kalender Thailand menggeser tahun 543, kalender
    ' Arab Saudi memakai tahun Hijriah, dan beberapa wilayah mengganti "/" dengan tanda lain.
    Private Sub CheckDateIgnoresWindowsRegion()
        Dim before As CultureInfo = CultureInfo.CurrentCulture
        Try
            For Each name In {"id-ID", "en-US", "th-TH", "ar-SA", "de-DE"}
                CultureInfo.CurrentCulture = New CultureInfo(name)
                Expect("date under region " & name, FormatPriceChangeDate("2026-12-29"), "29/12/2026")
                Expect("rejected date under region " & name, FormatPriceChangeDate("29/12/2026"), "")
            Next
        Finally
            CultureInfo.CurrentCulture = before
        End Try
    End Sub

    ' Fixture lama (tanpa isian) tetap terbaca dan tidak bertanggal; fixture baru membawa tanggal.
    Private Sub CheckFixtures(fixturesFolder As String)
        Dim legacy As QrItemLabelPayload = ReadLabelPayload(File.ReadAllText(Path.Combine(fixturesFolder, "qr_item_label.sample.json")))
        Expect("old fixture itemId", legacy.itemId, "BRG-00123")
        If legacy.salesPrice <> 75000 OrElse legacy.copies <> 2 Then Throw New InvalidOperationException("Old label fixture: price or copies changed.")
        If legacy.priceChangedOn IsNot Nothing Then Throw New InvalidOperationException("Old label fixture: priceChangedOn should be Nothing.")
        Expect("old fixture printed date", FormatPriceChangeDate(legacy.priceChangedOn), "")
        Dim legacyTexts As ItemLabelTexts = BuildItemLabelTexts(legacy)
        Expect("old fixture label QR value", legacyTexts.QrValue, "BRG-00123")
        Expect("old fixture label price", legacyTexts.PriceText, legacy.salesPrice.ToString("###,###"))
        Expect("old fixture label date", legacyTexts.DateText, "")

        Dim dated As QrItemLabelPayload = ReadLabelPayload(File.ReadAllText(Path.Combine(fixturesFolder, "qr_item_label_price_date.sample.json")))
        Expect("new fixture itemId", dated.itemId, "VJ1092")
        If dated.salesPrice <> 62500 OrElse dated.copies <> 1 Then Throw New InvalidOperationException("New label fixture: wrong price or copies.")
        Expect("new fixture priceChangedOn", dated.priceChangedOn, "2026-12-29")
        Expect("new fixture printed date", FormatPriceChangeDate(dated.priceChangedOn), "29/12/2026")
        Dim datedTexts As ItemLabelTexts = BuildItemLabelTexts(dated)
        Expect("new fixture label QR value", datedTexts.QrValue, "VJ1092")
        Expect("new fixture label price", datedTexts.PriceText, dated.salesPrice.ToString("###,###"))
        Expect("new fixture label date", datedTexts.DateText, "29/12/2026")
    End Sub

    ' Isian yang salah bentuk tidak boleh menggagalkan pembacaan payload, dan isian lain tetap terbaca.
    ' `priceChangedOn` sengaja ditaruh di depan supaya terlihat bila pembacanya menelan isian sesudahnya.
    Private Sub CheckPayloadVariants()
        Dim variants As (Name As String, Json As String, Stored As String, Printed As String)() = {
            ("absent", "", Nothing, ""),
            ("null", """priceChangedOn"":null,", Nothing, ""),
            ("empty", """priceChangedOn"":"""",", "", ""),
            ("valid", """priceChangedOn"":""2026-12-29"",", "2026-12-29", "29/12/2026"),
            ("other shape", """priceChangedOn"":""29/12/2026"",", "29/12/2026", ""),
            ("with time", """priceChangedOn"":""2026-12-29T00:00:00"",", Nothing, ""),
            ("with time UTC", """priceChangedOn"":""2026-12-29T00:00:00Z"",", Nothing, ""),
            ("number", """priceChangedOn"":20261229,", Nothing, ""),
            ("boolean", """priceChangedOn"":true,", Nothing, ""),
            ("object", """priceChangedOn"":{""date"":""2026-12-29"",""deep"":{""a"":[1,2]}},", Nothing, ""),
            ("array", """priceChangedOn"":[""2026-12-29"",{""a"":1}],", Nothing, "")
        }
        For Each scenario In variants
            Dim body As String = "{""schemaVersion"":1,""jobId"":""t"",""jobType"":""qr_item_label"",""printerRole"":""QRLABEL"",""copies"":1," &
                                 """payload"":{" & scenario.Json & """itemId"":""VJ1092"",""salesPrice"":62500,""copies"":3}}"
            Dim payload As QrItemLabelPayload = ReadLabelPayload(body)
            Expect("payload " & scenario.Name & " itemId", payload.itemId, "VJ1092")
            If payload.salesPrice <> 62500 OrElse payload.copies <> 3 Then
                Throw New InvalidOperationException("payload " & scenario.Name & ": price or copies not read.")
            End If
            If Not String.Equals(payload.priceChangedOn, scenario.Stored, StringComparison.Ordinal) Then
                Throw New InvalidOperationException("payload " & scenario.Name & ": priceChangedOn = [" & If(payload.priceChangedOn, "Nothing") & "]")
            End If
            Expect("payload " & scenario.Name & " printed date", FormatPriceChangeDate(payload.priceChangedOn), scenario.Printed)
        Next
    End Sub

    ' Payload menjadi tiga teks label lewat fungsi yang dipakai jalur cetak (BuildItemLabelTexts):
    ' harga ke baris harga, kode barang ke isi QR, tanggal ke baris tanggal. Harga mengikuti pemisah
    ' ribuan setelan Windows (perilaku label lama); kode barang dan tanggal tidak.
    Private Sub CheckItemLabelTexts()
        Dim before As CultureInfo = CultureInfo.CurrentCulture
        Try
            Dim regions As (Name As String, Price As String)() = {("en-US", "62,500"), ("id-ID", "62.500")}
            For Each region In regions
                CultureInfo.CurrentCulture = New CultureInfo(region.Name)
                Dim full As New QrItemLabelPayload With {.itemId = "VJ1092", .salesPrice = 62500, .copies = 1, .priceChangedOn = "2026-12-29"}
                Dim texts As ItemLabelTexts = BuildItemLabelTexts(full)
                Expect("label price under " & region.Name, texts.PriceText, region.Price)
                Expect("label QR value under " & region.Name, texts.QrValue, "VJ1092")
                Expect("label date under " & region.Name, texts.DateText, "29/12/2026")
            Next

            CultureInfo.CurrentCulture = New CultureInfo("en-US")
            ' Tanpa tanggal, tanggal salah bentuk: harga dan isi QR tetap, baris tanggal kosong.
            For Each iso As String In {Nothing, "", "2026-12-29T00:00:00", "29/12/2026", "2026-02-30"}
                Dim noDate As New QrItemLabelPayload With {.itemId = "VJ1092", .salesPrice = 1250000, .copies = 1, .priceChangedOn = iso}
                Dim texts As ItemLabelTexts = BuildItemLabelTexts(noDate)
                Expect("label price, date [" & If(iso, "Nothing") & "]", texts.PriceText, "1,250,000")
                Expect("label QR value, date [" & If(iso, "Nothing") & "]", texts.QrValue, "VJ1092")
                Expect("label date, date [" & If(iso, "Nothing") & "]", texts.DateText, "")
            Next
            ' Perilaku label lama yang dipertahankan: kode barang kosong = isi QR kosong, harga 0 = teks kosong.
            Dim bare As ItemLabelTexts = BuildItemLabelTexts(New QrItemLabelPayload())
            Expect("label QR value without itemId", bare.QrValue, "")
            Expect("label price for 0", bare.PriceText, "")
            Expect("label date without priceChangedOn", bare.DateText, "")
        Finally
            CultureInfo.CurrentCulture = before
        End Try
    End Sub

    ' Cara baca yang sama dengan agen: amplop lewat JsonConvert.DeserializeObject(Of PrintJob), lalu
    ' payload lewat ToObject (src/SpikeTransport/Program.vb, Dispatch dan cabang "qr_item_label").
    ' Friend: dipakai juga ci/LabelLayoutNet48Tests untuk menggambar label dari fixture.
    Friend Function ReadLabelPayload(body As String) As QrItemLabelPayload
        Dim job As PrintJob = JsonConvert.DeserializeObject(Of PrintJob)(body)
        If job Is Nothing OrElse job.payload Is Nothing Then Throw New InvalidOperationException("Label envelope without payload.")
        Return job.payload.ToObject(Of QrItemLabelPayload)()
    End Function

    Private Sub Expect(name As String, actual As String, expected As String)
        ' String.Equals membedakan Nothing dari teks kosong.
        If Not String.Equals(actual, expected, StringComparison.Ordinal) Then
            Throw New InvalidOperationException(name & ": [" & If(actual, "Nothing") & "] != [" & If(expected, "Nothing") & "]")
        End If
    End Sub
End Module
