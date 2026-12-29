' Gama Print Agent — label QR barang: bagian yang menggambar.
'
' P-1226 (register repo Go, perintah pemilik 29 Des 2026). Susunan dari atas ke bawah:
'   harga (Courier New 17 tebal) -> QR berisi kode barang -> tanggal harga
'   (Courier New 12 tebal, dd/MM/yyyy). Kode barang tidak dicetak sebagai teks.
' DrawItemLabel hanya menerima Graphics (bukan PrintPageEventArgs) supaya label yang sama bisa
' digambar ke Bitmap oleh ci/LabelLayoutNet48Tests tanpa printer. Angka letak ada di QrLabelFormat.vb.
' Bukti kertas di printer label BELUM ada (docs/printer-v1-formatting.md bagian label).

Option Strict On
Option Explicit On

Imports System
Imports System.Drawing

Module QrLabelLayout

    ' Port encodeQrCode (ZXing.Net) — Bitmap QR. Dipakai label barang dan label faktur.
    Friend Function EncodeQr(value As String, size As Integer) As Bitmap
        Dim writer As New ZXing.BarcodeWriter()
        writer.Format = ZXing.BarcodeFormat.QR_CODE
        writer.Options = New ZXing.Common.EncodingOptions()
        writer.Options.Height = size
        writer.Options.Width = size
        writer.Options.Margin = 0
        Return writer.Write(value)
    End Function

    Friend Function CreatePriceFont() As Font
        Return New Font(LabelFontName, PriceFontSize, FontStyle.Bold)
    End Function

    Friend Function CreateDateFont() As Font
        Return New Font(LabelFontName, DateFontSize, FontStyle.Bold)
    End Function

    ' Menggambar satu label barang. `g` memakai satuan perseratus inci (bawaan PrintDocument).
    ' `dateText` kosong = tidak ada baris tanggal; harga dan QR tetap di tempat yang sama.
    ' Tanggal digambar SESUDAH QR: bitmap QR punya tepi putih sampai kira-kira y = 98, melewati awal
    ' baris tanggal (y = 95), sehingga bila urutannya dibalik bagian atas tanggal bisa tertimpa putih.
    Friend Sub DrawItemLabel(g As Graphics, priceText As String, qrValue As String, dateText As String)
        Using priceFont As Font = CreatePriceFont()
            g.DrawString(priceText, priceFont, Brushes.Black, LabelLeft, PriceTop)
        End Using
        Using qr As Bitmap = EncodeQr(qrValue, QrBitmapSize)
            g.DrawImage(qr, LabelLeft, QrTop)
        End Using
        If Not String.IsNullOrEmpty(dateText) Then
            Using dateFont As Font = CreateDateFont()
                g.DrawString(dateText, dateFont, Brushes.Black, LabelLeft, DateTop)
            End Using
        End If
    End Sub

    ' Jalur cetak memakai bentuk ini: tiga teks datang dalam satu bungkus dari BuildItemLabelTexts,
    ' sehingga urutannya tidak bisa tertukar di pemanggil.
    Friend Sub DrawItemLabel(g As Graphics, texts As ItemLabelTexts)
        DrawItemLabel(g, texts.PriceText, texts.QrValue, texts.DateText)
    End Sub

End Module
