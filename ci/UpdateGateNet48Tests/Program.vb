' Uji syarat pasang pembaruan di .NET Framework 4.8 (runtime agen). Isi ujinya berkas yang sama
' dengan ci/SchemaGateTests/UpdateGateTests.vb; di sini hanya pintu masuknya.
Option Strict On
Option Explicit On

Imports System

Module Program
    Function Main(args As String()) As Integer
        ' Mode bantu UpdateGateTests: menjadi "program kedua dari folder yang sama" lalu diam
        ' sampai dimatikan induknya (paling lama semenit). Tidak menjalankan uji apa pun.
        If args.Length = 1 AndAlso args(0) = UpdateGateTests.HoldArgument Then
            Threading.Thread.Sleep(60000)
            Return 0
        End If
        UpdateGateTests.Run()
        DownloadGuardTests.Run()
        WindowLaunchTests.Run()
        WindowRulesTests.Run()
        Return 0
    End Function
End Module
