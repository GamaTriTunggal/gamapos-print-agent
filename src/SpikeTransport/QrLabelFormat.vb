' Gama Print Agent — label QR barang: bagian murni (tanpa System.Drawing).
'
' P-1226 (register repo Go, perintah pemilik 29 Des 2026): label barang berisi harga, QR(kode barang),
' lalu tanggal harga (artinya ditentukan server). Kode barang tidak lagi dicetak sebagai teks.
' Berkas ini sengaja hanya memakai System dan System.Globalization (serta kelas payload di Models.vb)
' supaya bisa ditautkan ke ci/SchemaGateTests (.NET 8, jalan di Linux). Bagian yang menggambar ada di
' QrLabelLayout.vb.

Option Strict On
Option Explicit On

Imports System
Imports System.Globalization

Module QrLabelFormat

    ' Tata letak label barang. Satuan = perseratus inci (satuan PrintDocument), BUKAN milimeter.
    ' Stiker 40 x 30 mm = kira-kira 157 x 118 satuan (lihat SelectLabelStock di QrLabel.vb).
    Friend Const LabelFontName As String = "Courier New"
    Friend Const LabelLeft As Single = 10.0F          ' tepi kiri harga, QR, dan tanggal
    Friend Const PriceTop As Single = 3.0F            ' baris harga (tempat baris pertama label lama)
    Friend Const PriceFontSize As Integer = 17        ' pt, tebal
    Friend Const QrTop As Single = 25.0F              ' QR naik 22 satuan dari letak lama (47)
    Friend Const QrBitmapSize As Integer = 70         ' piksel bitmap QR, sama dengan label lama
    Friend Const DateTop As Single = 95.0F            ' baris tanggal di bawah QR
    Friend Const DateFontSize As Integer = 12         ' pt, tebal

    ' Format harga di label: sama dengan format uang nota (ReceiptCommon.FmtAccounting) yang dipakai
    ' label lama. Pemisah ribuan mengikuti setelan Windows; harga 0 menjadi teks kosong.
    Friend Const LabelPriceFormat As String = "###,###"

    Private Const IsoDateLength As Integer = 10

    ' Tiga teks yang digambar di satu label barang, sudah siap cetak.
    Friend Structure ItemLabelTexts
        Public PriceText As String   ' baris harga, di atas QR
        Public QrValue As String     ' isi QR = kode barang
        Public DateText As String    ' baris tanggal di bawah QR; "" = tanpa baris tanggal
    End Structure

    ' Satu-satunya tempat payload `qr_item_label` diubah menjadi teks label. Jalur cetak
    ' (QrLabel.RenderQrItem) dan uji memanggil fungsi yang sama, supaya teks yang tertukar tempat
    ' (mis. kode barang tercetak sebagai harga) terlihat di uji, bukan baru di kertas.
    Friend Function BuildItemLabelTexts(p As QrItemLabelPayload) As ItemLabelTexts
        Dim texts As New ItemLabelTexts()
        texts.PriceText = p.salesPrice.ToString(LabelPriceFormat)
        texts.QrValue = If(p.itemId, "")
        texts.DateText = FormatPriceChangeDate(p.priceChangedOn)
        Return texts
    End Function

    ' Mengubah isian `priceChangedOn` (teks yyyy-MM-dd) menjadi teks yang dicetak (dd/MM/yyyy).
    ' Hanya menerima persis sepuluh huruf berpola angka4-angka2-angka2 yang merupakan tanggal sah.
    ' Selain itu (Nothing, kosong, tanggal berjam, tanggal bentuk lain, 2026-02-30) hasilnya "" =
    ' label dicetak tanpa baris tanggal. Fungsi ini tidak pernah melempar galat.
    Friend Function FormatPriceChangeDate(iso As String) As String
        If iso Is Nothing OrElse iso.Length <> IsoDateLength Then Return ""
        For i As Integer = 0 To IsoDateLength - 1
            Dim c As Char = iso(i)
            If i = 4 OrElse i = 7 Then
                If c <> "-"c Then Return ""
            ElseIf c < "0"c OrElse c > "9"c Then
                Return ""
            End If
        Next
        Dim parsed As Date
        If Not Date.TryParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
            Return ""
        End If
        ' Garis miring ditulis dalam tanda petik: tanpa itu "/" diganti pemisah tanggal setelan Windows.
        Return parsed.ToString("dd'/'MM'/'yyyy", CultureInfo.InvariantCulture)
    End Function

End Module
