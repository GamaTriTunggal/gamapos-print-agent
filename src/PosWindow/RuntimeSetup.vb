' Komputer tanpa WebView2 (DA-25, papan gamapos-go-2 `board-desktop-app`).
'
' Paket TIDAK menjadikan WebView2 prasyarat (Velopack memeriksa prasyarat juga saat pembaruan, dan
' komputer toko lama akan mendapat dialog di tengah pembaruan). Maka jendela sendiri yang memeriksa
' SEBELUM membuat komponennya. Bila tidak ada: satu pesan dengan dua tombol —
'   "Pasang WebView2"  : mengunduh pemasang resmi Microsoft (Evergreen Bootstrapper) dan menjalankannya
'                        TANPA hak admin, sehingga terpasang per pengguna;
'   "Buka di browser"  : membuka GamaPOS di browser biasa.
' Agen cetak tidak terlibat dan tidak terpengaruh.
'
' Fakta yang dipegang (Microsoft Learn, "Distribute your app and the WebView2 Runtime"):
'   - cara memeriksa: GetAvailableCoreWebView2BrowserVersionString; tidak ada versi = belum terpasang
'     (di .NET: CoreWebView2Environment.GetAvailableBrowserVersionString melempar
'     WebView2RuntimeNotFoundException);
'   - pemasang yang dijalankan bukan dari proses ber-hak admin memasang per pengguna;
'   - baris perintah pemasang yang didokumentasikan hanya satu: "MicrosoftEdgeWebview2Setup.exe /silent /install"
'     (bagian "Online-only deployment"; sama dengan contoh resmi AppWindow.cpp);
'   - alamat unduh pemasang = alamat yang dipakai contoh resmi Microsoft (MicrosoftEdge/WebView2Samples,
'     AppWindow.cpp). Pemakaian alamat itu tunduk pada ketentuan Microsoft di halaman unduh WebView2.
Option Strict On
Option Explicit On

Imports System
Imports System.Diagnostics
Imports System.IO
Imports System.Net
Imports System.Runtime.InteropServices
Imports System.Security.Cryptography.X509Certificates
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Microsoft.Web.WebView2.Core

Friend Module RuntimeSetup

    Private Const BootstrapperAddress As String = "https://go.microsoft.com/fwlink/p/?LinkId=2124703"
    Private Const BootstrapperFileName As String = "MicrosoftEdgeWebview2Setup.exe"
    Private Const MaxBootstrapperBytes As Long = 20L * 1024L * 1024L
    Private Const InstallTimeoutMs As Integer = 15 * 60 * 1000

    ' Pustaka pemuat WebView2 (WebView2Loader.dll) dimuat LEBIH DULU dari folder exe sendiri, dengan jalur
    ' penuh. Microsoft.Web.WebView2.Core.dll mencarinya di runtimes\win-<arsitektur>\native\ dan, bila
    ' tidak ada, memintanya ke Windows tanpa jalur — Windows lalu mencari di PATH, dan pustaka bernama sama
    ' milik program lain bisa termuat (terlihat di run CI 51944435982). Sesudah dimuat dari sini, permintaan
    ' berikutnya atas nama itu memakai yang sudah termuat. False = pustakanya tidak ada di paket: jendela
    ' berhenti dengan pesan, tidak meneruskan dengan pustaka dari tempat lain.
    Friend Function LoadOwnLoader() As Boolean
        Try
            Dim arch As String
            Select Case RuntimeInformation.ProcessArchitecture
                Case Architecture.X64 : arch = "win-x64"
                Case Architecture.X86 : arch = "win-x86"
                Case Architecture.Arm64 : arch = "win-arm64"
                Case Else : Return False
            End Select
            Dim loader As String = Path.Combine(Path.GetDirectoryName(Application.ExecutablePath), "runtimes", arch, "native", "WebView2Loader.dll")
            If Not File.Exists(loader) Then
                WindowLog.Write("pustaka pemuat WebView2 tidak ada di paket (" & arch & ")")
                Return False
            End If
            If Not NativeMethods.LoadLibraryFromFullPath(loader) Then
                WindowLog.Write("pustaka pemuat WebView2 tidak bisa dimuat (" & arch & ")")
                Return False
            End If
            Return True
        Catch ex As Exception
            WindowLog.WriteError("pustaka pemuat WebView2 tidak bisa dimuat", ex)
            Return False
        End Try
    End Function

    ' WebView2 Runtime terpasang? "" = tidak. Galat lain (mis. pustaka pemuat tidak ikut di paket)
    ' dilempar ke pemanggil: itu bukan "belum terpasang".
    Friend Function InstalledRuntimeVersion() As String
        Try
            Return If(CoreWebView2Environment.GetAvailableBrowserVersionString(), "")
        Catch ex As WebView2RuntimeNotFoundException
            Return ""
        End Try
    End Function

    ' True = WebView2 siap dan jendela boleh dibuat. False = pengguna memilih browser biasa atau
    ' menutup pesannya: program berakhir tanpa galat.
    Friend Function EnsureRuntime(settings As WindowTestSettings, start As WindowStart) As Boolean
        Dim simulated As Boolean = settings IsNot Nothing AndAlso settings.SimulateMissingRuntime
        If Not simulated Then
            Dim version As String = InstalledRuntimeVersion()
            If version <> "" Then
                WindowLog.Write("WebView2 Runtime " & version)
                Return True
            End If
        End If
        WindowLog.Write(If(simulated, "WebView2 dianggap tidak ada (setelan uji)", "WebView2 Runtime tidak ditemukan"))
        Using dialog As New RuntimeMissingDialog(start.Url, simulated)
            dialog.ShowDialog()
            Return dialog.RuntimeReady
        End Using
    End Function

    ' Unduh pemasang resmi, periksa tanda tangannya, jalankan tanpa hak admin, tunggu selesai.
    ' Hasilnya diputuskan WindowRules.DecideInstallOutcome dari cara pemasang berakhir (berakhir sendiri
    ' dengan kode keluar, tidak menyala, atau belum selesai dalam batas tunggu) dan dari WebView2
    ' Runtime yang terbaca sesudahnya. Kode pemasang dicatat ("pemasang WebView2 selesai, kode N"): di
    ' mesin uji yang Runtime-nya sudah ada (keadaan tanpa WebView2 hanya ditiru, `simulated`), kode
    ' itulah buktinya, bukan terbukanya jendela; di komputer yang sungguh tanpa WebView2, Runtime yang
    ' terbaca sesudah pemasang berarti siap walau kode keluarnya bukan nol.
    Friend Async Function InstallAsync(simulated As Boolean) As Task(Of RuntimeInstallOutcome)
        Dim folder As String = Path.Combine(Path.GetTempPath(), "GamaPOS-WebView2-" & Guid.NewGuid().ToString("N"))
        Try
            Directory.CreateDirectory(folder)
            Dim target As String = Path.Combine(folder, BootstrapperFileName)
            Await Task.Run(Sub() Download(target))
            If Not IsSignedByMicrosoft(target) Then
                WindowLog.Write("pemasang WebView2 ditolak: tanda tangan bukan Microsoft")
                Return RuntimeInstallOutcome.Failed
            End If
            WindowLog.Write("pemasang WebView2 dijalankan")
            Dim result As InstallerResult = Await Task.Run(Function() RunInstaller(target))
            ' Kode keluar hanya ditulis bila pemasang memang berakhir; dua keadaan lain punya barisnya sendiri.
            Select Case result.Run
                Case InstallerRun.Exited : WindowLog.Write("pemasang WebView2 selesai, kode " & result.ExitCode.ToString())
                Case InstallerRun.NotStarted : WindowLog.Write("pemasang WebView2 tidak menyala")
                Case Else : WindowLog.Write("pemasang WebView2 masih berjalan sesudah batas tunggu")
            End Select
            Dim version As String = InstalledRuntimeVersion()
            WindowLog.Write("WebView2 Runtime sesudah pemasang: " & If(version = "", "tidak terbaca", version))
            Return WindowRules.DecideInstallOutcome(result.Run, result.ExitCode, version <> "", simulated)
        Catch ex As Exception
            WindowLog.WriteError("pemasangan WebView2 gagal", ex)
            Return RuntimeInstallOutcome.Failed
        Finally
            Try
                Directory.Delete(folder, True)
            Catch
                ' Pemasang yang masih berjalan memegang berkasnya. Tanpa jalur di catatan.
                WindowLog.Write("folder unduhan pemasang WebView2 tidak terhapus")
            End Try
        End Try
    End Function

    Private Sub Download(target As String)
        Dim request As HttpWebRequest = DirectCast(WebRequest.Create(BootstrapperAddress), HttpWebRequest)
        request.AllowAutoRedirect = True
        request.Timeout = 60000
        request.ReadWriteTimeout = 60000
        request.UserAgent = "GamaPOS"
        Using response As HttpWebResponse = DirectCast(request.GetResponse(), HttpWebResponse)
            ' Sesudah pengalihan, berkasnya harus tetap dari server Microsoft lewat https.
            Dim final As Uri = response.ResponseUri
            If final Is Nothing OrElse final.Scheme <> "https" OrElse Not WindowRules.IsHostInDomain(final.Host, "microsoft.com") Then
                Throw New InvalidOperationException("unexpected download host")
            End If
            Using source As Stream = response.GetResponseStream()
                Using file As New FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None)
                    Dim buffer(65535) As Byte
                    Dim total As Long = 0
                    Do
                        Dim read As Integer = source.Read(buffer, 0, buffer.Length)
                        If read <= 0 Then Exit Do
                        total += read
                        If total > MaxBootstrapperBytes Then Throw New InvalidOperationException("download too large")
                        file.Write(buffer, 0, read)
                    Loop
                End Using
            End Using
        End Using
    End Sub

    ' Bagaimana pemasang berakhir + kode keluarnya (hanya berarti bila Run = Exited).
    Private Structure InstallerResult
        Public Run As InstallerRun
        Public ExitCode As Integer
    End Structure

    Private Function RunInstaller(target As String) As InstallerResult
        ' Tanpa "runas": proses ini tidak ber-hak admin, jadi pemasangannya per pengguna.
        ' "/silent /install" = satu-satunya baris perintah di dokumen Microsoft; pemasang tidak
        ' menampilkan jendelanya sendiri, pesan "Memasang WebView2…" milik jendela ini yang terlihat.
        ' Pemasang yang tidak menyala dan pemasang yang belum selesai dalam batas waktu (masih berjalan)
        ' dilaporkan sebagai keadaan tersendiri, BUKAN sebagai kode keluar: kode keluar pemasang
        ' sungguhan berapa pun tidak bisa tertukar dengan keduanya (WindowRules.DecideInstallOutcome).
        Dim info As New ProcessStartInfo(target, "/silent /install") With {
            .UseShellExecute = False,
            .WorkingDirectory = Path.GetDirectoryName(target)}
        Using installer As Process = Process.Start(info)
            If installer Is Nothing Then Return New InstallerResult With {.Run = InstallerRun.NotStarted}
            If Not installer.WaitForExit(InstallTimeoutMs) Then Return New InstallerResult With {.Run = InstallerRun.TimedOut}
            Return New InstallerResult With {.Run = InstallerRun.Exited, .ExitCode = installer.ExitCode}
        End Using
    End Function

    ' ---- tanda tangan berkas (Authenticode): sah menurut Windows DAN penandatangannya Microsoft.

    <StructLayout(LayoutKind.Sequential, CharSet:=CharSet.Unicode)>
    Private Structure WINTRUST_FILE_INFO
        Public cbStruct As UInteger
        <MarshalAs(UnmanagedType.LPWStr)> Public pcwszFilePath As String
        Public hFile As IntPtr
        Public pgKnownSubject As IntPtr
    End Structure

    <StructLayout(LayoutKind.Sequential)>
    Private Structure WINTRUST_DATA
        Public cbStruct As UInteger
        Public pPolicyCallbackData As IntPtr
        Public pSIPClientData As IntPtr
        Public dwUIChoice As UInteger
        Public fdwRevocationChecks As UInteger
        Public dwUnionChoice As UInteger
        Public pFile As IntPtr
        Public dwStateAction As UInteger
        Public hWVTStateData As IntPtr
        Public pwszURLReference As IntPtr
        Public dwProvFlags As UInteger
        Public dwUIContext As UInteger
        Public pSignatureSettings As IntPtr
    End Structure

    <DllImport("wintrust.dll", ExactSpelling:=True, SetLastError:=False, CharSet:=CharSet.Unicode)>
    Private Function WinVerifyTrust(window As IntPtr, ByRef actionId As Guid, ByRef data As WINTRUST_DATA) As Integer
    End Function

    Private Const WTD_UI_NONE As UInteger = 2UI
    Private Const WTD_REVOKE_NONE As UInteger = 0UI
    Private Const WTD_CHOICE_FILE As UInteger = 1UI
    Private Const WTD_STATEACTION_IGNORE As UInteger = 0UI

    Friend Function IsSignedByMicrosoft(path As String) As Boolean
        Dim filePointer As IntPtr = IntPtr.Zero
        Try
            Dim fileInfo As New WINTRUST_FILE_INFO With {
                .cbStruct = CUInt(Marshal.SizeOf(GetType(WINTRUST_FILE_INFO))),
                .pcwszFilePath = path, .hFile = IntPtr.Zero, .pgKnownSubject = IntPtr.Zero}
            filePointer = Marshal.AllocHGlobal(Marshal.SizeOf(GetType(WINTRUST_FILE_INFO)))
            Marshal.StructureToPtr(fileInfo, filePointer, False)
            Dim data As New WINTRUST_DATA With {
                .cbStruct = CUInt(Marshal.SizeOf(GetType(WINTRUST_DATA))),
                .dwUIChoice = WTD_UI_NONE,
                .fdwRevocationChecks = WTD_REVOKE_NONE,
                .dwUnionChoice = WTD_CHOICE_FILE,
                .pFile = filePointer,
                .dwStateAction = WTD_STATEACTION_IGNORE}
            ' WINTRUST_ACTION_GENERIC_VERIFY_V2
            Dim action As New Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE")
            If WinVerifyTrust(IntPtr.Zero, action, data) <> 0 Then Return False
            Using signer As New X509Certificate2(X509Certificate.CreateFromSignedFile(path))
                Dim subject As String = If(signer.Subject, "")
                Return subject.IndexOf("O=Microsoft Corporation", StringComparison.OrdinalIgnoreCase) >= 0
            End Using
        Catch ex As Exception
            WindowLog.WriteError("pemeriksaan tanda tangan gagal", ex)
            Return False
        Finally
            If filePointer <> IntPtr.Zero Then
                Try
                    Marshal.DestroyStructure(filePointer, GetType(WINTRUST_FILE_INFO))
                Catch
                End Try
                Marshal.FreeHGlobal(filePointer)
            End If
        End Try
    End Function

End Module

' Pesan "komputer ini belum punya WebView2" dengan dua tombol (DA-25).
Friend NotInheritable Class RuntimeMissingDialog
    Inherits ChoiceDialog

    Private ReadOnly _browserAddress As String
    ' Keadaan tanpa WebView2 hanya ditiru setelan uji (WindowRules.DecideInstallOutcome).
    Private ReadOnly _simulated As Boolean
    Private _installing As Boolean = False

    Friend Property RuntimeReady As Boolean = False

    Friend Sub New(startAddress As String, simulated As Boolean)
        MyBase.New("GamaPOS butuh Microsoft Edge WebView2 untuk tampil di jendela ini.",
                   "Pasang WebView2", "Buka di browser")
        _browserAddress = startAddress
        _simulated = simulated
    End Sub

    Protected Overrides Async Sub OnPrimaryClick(sender As Object, e As EventArgs)
        If _installing Then Return
        _installing = True
        PrimaryButton.Enabled = False
        SecondaryButton.Enabled = False
        MessageLabel.Text = "Memasang WebView2…"
        Dim outcome As RuntimeInstallOutcome = RuntimeInstallOutcome.Failed
        Try
            outcome = Await RuntimeSetup.InstallAsync(_simulated)
        Catch ex As Exception
            WindowLog.WriteError("pemasangan WebView2 gagal", ex)
        End Try
        _installing = False
        If IsDisposed Then Return
        If outcome = RuntimeInstallOutcome.Ready Then
            RuntimeReady = True
            DialogResult = DialogResult.Yes
            Close()
            Return
        End If
        If outcome = RuntimeInstallOutcome.StillRunning Then
            ' Pemasang pertama masih berjalan: tombol pasang tetap mati supaya pemasang kedua tidak
            ' berjalan bersamaan. Pesan boleh ditutup; GamaPOS dibuka lagi dari ikonnya nanti.
            MessageLabel.Text = "WebView2 masih dipasang. Buka GamaPOS di browser dulu."
            SecondaryButton.Enabled = True
            Return
        End If
        MessageLabel.Text = "WebView2 belum terpasang. Coba lagi, atau buka GamaPOS di browser."
        PrimaryButton.Enabled = True
        SecondaryButton.Enabled = True
    End Sub

    Protected Overrides Sub OnSecondaryClick(sender As Object, e As EventArgs)
        ExternalBrowser.Open(_browserAddress)
        DialogResult = DialogResult.No
        Close()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        ' Selagi pemasang berjalan, pesan tidak ditutup pengguna (pemasangnya tetap berjalan sendiri).
        If _installing AndAlso e.CloseReason = CloseReason.UserClosing Then e.Cancel = True
        MyBase.OnFormClosing(e)
    End Sub

End Class

' Satu-satunya tempat jendela menyerahkan alamat ke browser biasa.
Friend Module ExternalBrowser

    Friend Sub Open(address As String)
        Try
            ' Hanya alamat http/https berbentuk baku yang sampai ke Windows (WindowRules).
            Dim safe As String = WindowRules.ExternalBrowserAddress(address)
            If safe = "" Then Return
            Process.Start(New ProcessStartInfo(safe) With {.UseShellExecute = True})
        Catch ex As Exception
            WindowLog.WriteError("browser biasa tidak bisa dibuka", ex)
        End Try
    End Sub

End Module
