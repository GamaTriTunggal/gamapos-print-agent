' Gama Print Agent — Label QR (qr_item_label & qr_invoice)
'
' Port modGlobalProcedure.printQrCode & printQrInv + encodeQrCode (modGlobalFunction).
' BEDA dari nota teks: pakai PrintDocument + GDI (DrawString/DrawImage) + ZXing.Net (BarcodeWriter → Bitmap).
' Targeting: set PrinterSettings.PrinterName = Resolve("QRLABEL") LANGSUNG (tak perlu SetDefaultPrinter).
' qr_item_label: harga (Courier 17 bold), QR(itemId), lalu tanggal harga (artinya ditentukan server)
'                (Courier 12 bold, dd/MM/yyyy; hanya bila payload membawa `priceChangedOn` yang sah);
'                `copies` salinan. itemId tidak dicetak sebagai teks (P-1226, perintah pemilik
'                29 Des 2026). Gambar: QrLabelLayout.vb; angka letak dan format tanggal: QrLabelFormat.vb.
' qr_invoice   : invoiceNo (Courier 8 bold) lalu QR(invoiceNo), 1 salinan.
' Run di thread STA (sama spt cetak PrintDocument lain). ZXing.Net 0.16.9 — API persis aplikasi lama.
' P-592 (residu PR-12): peran QRLABEL BELUM dipetakan → tetap dicetak ke printer default Windows
' (perilaku 1.0.2; menolak = K-1c, ditahan) TETAPI hasilnya membawa `warning: ROLE_UNMAPPED` + nama
' printer yang dipakai, supaya web bisa memberi tahu toko alih-alih diam.

Option Strict On
Option Explicit On

Imports System
Imports System.Drawing
Imports System.Drawing.Printing

' Hasil cetak label: printer yang dipakai + apakah jatuh ke default Windows karena peran belum dipetakan.
Public Class QrPrintOutcome
    Public Property Printer As String = ""
    Public Property FellBackToDefault As Boolean = False
End Class

Module QrLabel

    Public Function PrintQrItemLabel(p As QrItemLabelPayload) As QrPrintOutcome
        Dim outcome As QrPrintOutcome = Nothing
        RunSta(Sub() outcome = RenderQrItem(p))
        Return outcome
    End Function

    Private Function RenderQrItem(p As QrItemLabelPayload) As QrPrintOutcome
        ' Harga, isi QR, dan tanggal disusun di satu tempat yang juga dipanggil uji (P-1226).
        Dim texts As ItemLabelTexts = BuildItemLabelTexts(p)
        Dim copies As Integer = Math.Min(20, Math.Max(1, p.copies))   ' clamp [1..20]: cegah cetak massal + CShort overflow
        Return PrintViaDoc(Sub(e As PrintPageEventArgs) DrawItemLabel(e.Graphics, texts), copies)
    End Function

    Public Function PrintQrInvoice(p As QrInvoicePayload) As QrPrintOutcome
        Dim outcome As QrPrintOutcome = Nothing
        RunSta(Sub() outcome = RenderQrInvoice(p))
        Return outcome
    End Function

    Private Function RenderQrInvoice(p As QrInvoicePayload) As QrPrintOutcome
        Dim inv As String = If(p.invoiceNo, "")
        Return PrintViaDoc(Sub(e As PrintPageEventArgs) DrawOneLineQr(e, inv, inv, 8), 1)
    End Function

    ' Buat PrintDocument, target printer QRLABEL (atau default bila tak dipetakan — dilaporkan di
    ' hasil, P-592), cetak `copies` salinan.
    Private Function PrintViaDoc(painter As Action(Of PrintPageEventArgs), copies As Integer) As QrPrintOutcome
        Dim outcome As New QrPrintOutcome()
        Using doc As New PrintDocument()
            Dim target As String = Printers.Resolve("QRLABEL")
            If target <> "" Then
                doc.PrinterSettings.PrinterName = target
                If Not doc.PrinterSettings.IsValid Then
                    Throw New Exception("Printer QRLABEL '" & target & "' tidak ditemukan.")
                End If
            Else
                outcome.FellBackToDefault = True
            End If
            outcome.Printer = doc.PrinterSettings.PrinterName
            SelectLabelStock(doc)   ' pilih ukuran ~40×30 eksplisit (jangan bergantung default printer)
            doc.PrinterSettings.Copies = CShort(copies)
            Dim handler As PrintPageEventHandler =
                Sub(sender As Object, e As PrintPageEventArgs)
                    painter(e)
                    e.HasMorePages = False
                End Sub
            AddHandler doc.PrintPage, handler
            Try
                doc.Print()
            Finally
                RemoveHandler doc.PrintPage, handler
            End Try
        End Using
        Return outcome
    End Function

    ' Satu baris teks lalu QR (label invoice).
    Private Sub DrawOneLineQr(e As PrintPageEventArgs, lineA As String, qrValue As String, fontSize As Integer)
        Using f As New Font("Courier New", fontSize, FontStyle.Bold)
            Const x As Single = 10.0F
            Dim y As Single = 3.0F
            e.Graphics.DrawString(lineA, f, Brushes.Black, x, y)
            y += fontSize + 5
            Using qr As Bitmap = EncodeQr(qrValue, 70)
                e.Graphics.DrawImage(qr, x, y)
            End Using
        End Using
    End Sub

    ' Pilih ukuran kertas ~40mm × 30mm agar label tak bergantung DEFAULT printer. (Batasan driver Seagull:
    ' golden config membawa DAFTAR stock, tapi install baru tak menyetel default terpilih.) PaperSize.Width/
    ' Height dalam 1/100 inci → 40mm≈157, 30mm≈118 (toleransi ±8; cocokkan kedua orientasi).
    ' Tak ketemu → biarkan default printer (perilaku lama, aman).
    Private Sub SelectLabelStock(doc As PrintDocument)
        Try
            For Each ps As PaperSize In doc.PrinterSettings.PaperSizes
                If (NearHundredths(ps.Width, 157) AndAlso NearHundredths(ps.Height, 118)) OrElse
                   (NearHundredths(ps.Width, 118) AndAlso NearHundredths(ps.Height, 157)) Then
                    doc.DefaultPageSettings.PaperSize = ps
                    Return
                End If
            Next
        Catch
            ' abaikan → pakai default printer
        End Try
    End Sub

    Private Function NearHundredths(val As Integer, target As Integer) As Boolean
        Return Math.Abs(val - target) <= 8
    End Function

End Module
