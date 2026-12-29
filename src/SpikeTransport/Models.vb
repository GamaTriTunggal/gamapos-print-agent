' Model amplop job + payload — mirror docs/companion-print-agent/01-print-contract.md (repo gamapos).

Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq

Public Class PrintJob
    Public Property schemaVersion As Integer
    Public Property jobId As String
    Public Property jobType As String
    Public Property printerRole As String
    Public Property copies As Integer
    Public Property store As StoreInfo
    Public Property payload As JObject   ' beda per jobType → di-ToObject sesuai jobType
End Class

Public Class StoreInfo
    Public Property name As String
    Public Property address As String
    Public Property contact As String
End Class

Public Class CustomerInfo
    Public Property name As String
    Public Property address As String
    Public Property contact As String
    Public Property poNo As String
End Class

Public Class ReceiptItem
    Public Property name As String
    Public Property qty As Double
    Public Property qtyDisplay As String   ' opsional: teks qty persis nota lama (mis. "1/2"); kalau ada dipakai apa adanya
    Public Property unit As String
    Public Property price As Double
    Public Property total As Double
End Class

Public Class CashierReceiptPayload
    Public Property rcptNo As String
    <JsonProperty("date")> Public Property [date] As String   ' 'date' keyword VB → map via JsonProperty
    Public Property time As String
    Public Property customer As CustomerInfo
    Public Property items As List(Of ReceiptItem)
    Public Property shoppingTotal As Double
    Public Property discount As Double
    Public Property serviceCharge As Double
    Public Property grandTotal As Double
    Public Property paymentMethod As String
    Public Property isReceipt As Boolean
    Public Property reprintDate As String   ' opsional: bila diisi → cetak baris "CETAK ULANG: <date> <time>"
    Public Property reprintTime As String
End Class

' Kasbon: tanpa diskon; menampilkan BAYAR & SISA. Selalu nota (selalu cetak blok customer).
Public Class KasbonReceiptPayload
    Public Property rcptNo As String
    <JsonProperty("date")> Public Property [date] As String
    Public Property time As String
    Public Property customer As CustomerInfo
    Public Property items As List(Of ReceiptItem)
    Public Property shoppingTotal As Double
    Public Property serviceCharge As Double
    Public Property payment As Double
    Public Property reprintDate As String   ' opsional: penanda CETAK ULANG
    Public Property reprintTime As String
End Class

' Split payment: total spt nota kasir tapi urutan BIAYA LAYANAN→DISKON & nilai rata-kolom shopping-total.
Public Class SplitReceiptPayload
    Public Property rcptNo As String
    <JsonProperty("date")> Public Property [date] As String
    Public Property time As String
    Public Property customer As CustomerInfo
    Public Property items As List(Of ReceiptItem)
    Public Property shoppingTotal As Double
    Public Property discount As Double
    Public Property serviceCharge As Double
    Public Property reprintDate As String   ' opsional: penanda CETAK ULANG
    Public Property reprintTime As String
End Class

' Retur "NOTA KEMBALI BARANG": tanpa header toko, customer tanpa PO, 1 total (TOTAL BELANJA), footer khusus.
Public Class ReturnReceiptPayload
    Public Property rcptNo As String
    <JsonProperty("date")> Public Property [date] As String
    Public Property time As String
    Public Property customer As CustomerInfo
    Public Property items As List(Of ReceiptItem)
    Public Property total As Double
End Class

' Slip daftar-nominal — dipakai slip gaji & pembayaran BPJS (template VB.NET identik, beda hanya teks header):
' header → tanggal → garis → baris "nama ... nominal" (hanya nominal>0, rata-kanan) → garis → Total. Tanpa header toko/footer.
Public Class AmountRow
    Public Property name As String
    Public Property amount As Double
End Class

Public Class AmountListSlipPayload
    Public Property header As String
    Public Property printDate As String
    Public Property rows As List(Of AmountRow)
    Public Property grandTotal As Double
End Class

' Tanda terima bayar bon (piutang): layout sendiri (tanpa header toko/daftar item); nama toko & operator di bawah.
Public Class ReceivableProofPayload
    Public Property printDate As String
    Public Property custId As String
    Public Property custName As String
    Public Property custHP As String
    Public Property totalReceivable As Double
    Public Property nominal As Double
    Public Property serviceCharge As Double
    <JsonProperty("operator")> Public Property operatorName As String   ' 'operator' keyword VB → map via JsonProperty
End Class

' Tanda terima bayar bon — bayar beberapa nota terpilih (ada nama toko atas, ALAMAT, potongan TF/materai/diskon).
Public Class ReceivableSelectedPayload
    Public Property printDate As String
    Public Property custId As String
    Public Property custName As String
    Public Property custAddr As String
    Public Property custHP As String
    Public Property totalSelected As Double
    Public Property feeTransfer As Double
    Public Property feeMaterai As Double
    Public Property discount As Double
    <JsonProperty("operator")> Public Property operatorName As String
End Class

' Varian kartu: = selected + serviceCharge (BIAYA EDC) → GRAND TOTAL. Inherits agar tak duplikasi field.
Public Class ReceivableSelectedCardPayload
    Inherits ReceivableSelectedPayload
    Public Property serviceCharge As Double
End Class

' "AMBIL BON" pelunasan (nominal tunggal). Font Courier bold (dot-matrix); nama/alamat toko dari store envelope.
Public Class ReceivablePaidOffPayload
    Public Property custId As String
    Public Property custName As String
    Public Property printDate As String
    Public Property payTotal As Double
End Class

' Satu baris bon (utk redeem): nomor nota, tanggal, total.
Public Class BonRow
    Public Property rcptNo As String
    Public Property rcptDate As String
    Public Property total As Double
End Class

' "AMBIL BON" — daftar bon yang diambil pelanggan.
Public Class ReceivableRedeemPayload
    Public Property custId As String
    Public Property custName As String
    Public Property printDate As String
    Public Property bons As List(Of BonRow)
End Class

' Surat jalan (DELIVERY, 82 kolom). items pakai ReceiptItem (qty/qtyDisplay/unit/name; price/total diabaikan).
Public Class DeliveryOrderPayload
    Public Property printDate As String
    Public Property ref As String
    Public Property customer As CustomerInfo
    Public Property items As List(Of ReceiptItem)
End Class

' Label QR barang (QRLABEL/thermal): harga, QR(itemId), tanggal harga; `copies` salinan.
' P-1226 (register repo Go, perintah pemilik 29 Des 2026): itemId tidak lagi dicetak sebagai teks, hanya
' menjadi isi QR.
Public Class QrItemLabelPayload
    Public Property itemId As String
    Public Property salesPrice As Double
    Public Property copies As Integer
    ' Opsional (sejak 1.7.0): tanggal harga (artinya ditentukan server, docs/printer-v1-formatting.md), teks persis yyyy-MM-dd tanpa jam.
    ' Tidak ada, kosong, atau bentuk lain = label dicetak tanpa baris tanggal; cetak tidak gagal
    ' (QrLabelFormat.FormatPriceChangeDate). Jangan mengirim tanggal berjam: Newtonsoft menebak
    ' "2026-12-29T00:00:00" sebagai tanggal, bukan teks, sehingga tanggalnya tidak tercetak.
    <JsonConverter(GetType(OptionalTextConverter))>
    Public Property priceChangedOn As String
End Class

' Pembaca isian teks opsional yang tidak pernah menggagalkan pembacaan payload: nilai yang bukan
' teks (angka, benar/salah, objek, larik, tanggal hasil tebakan Newtonsoft, null) dibaca sebagai
' Nothing. Tanpa ini, objek atau larik di isian teks membuat ToObject melempar galat dan label
' tidak tercetak sama sekali (P-1226: isian tanggal yang salah tidak boleh menggagalkan cetak).
Public Class OptionalTextConverter
    Inherits JsonConverter

    Public Overrides ReadOnly Property CanWrite As Boolean
        Get
            Return False
        End Get
    End Property

    Public Overrides Function CanConvert(objectType As Type) As Boolean
        Return objectType Is GetType(String)
    End Function

    Public Overrides Function ReadJson(reader As JsonReader, objectType As Type, existingValue As Object,
                                       serializer As JsonSerializer) As Object
        If reader.TokenType = JsonToken.String Then Return TryCast(reader.Value, String)
        reader.Skip()   ' objek/larik: lewati seluruh isinya supaya isian sesudahnya tetap terbaca
        Return Nothing
    End Function

    Public Overrides Sub WriteJson(writer As JsonWriter, value As Object, serializer As JsonSerializer)
        Throw New NotSupportedException()
    End Sub
End Class

' Label QR invoice: invoiceNo + QR(invoiceNo).
Public Class QrInvoicePayload
    Public Property invoiceNo As String
End Class
