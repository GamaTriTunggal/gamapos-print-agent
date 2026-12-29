' Uji tata letak label QR barang di .NET Framework 4.8 (runtime agen). Di sini hanya pintu masuknya;
' isi ujinya di LabelLayoutTests.vb (gambar) dan ci/SchemaGateTests/QrLabelFormatTests.vb (murni).
Option Strict On
Option Explicit On

Imports System
Imports System.IO

Module Program
    Function Main(args As String()) As Integer
        If args.Length <> 2 OrElse Not Directory.Exists(args(0)) Then
            Console.Error.WriteLine("Usage: LabelLayoutNet48Tests <fixtures folder> <preview output folder>")
            Return 2
        End If
        QrLabelFormatTests.Run(args(0))
        LabelLayoutTests.Run(args(0), args(1))
        Return 0
    End Function
End Module
