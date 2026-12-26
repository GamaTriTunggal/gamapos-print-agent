' Jendela GamaPOS PERCOBAAN (papan gamapos-go-2 `board-desktop-app`, Tahap 2, DA-10).
'
' Program kecil .NET Framework 4.8 yang menampilkan halaman GamaPOS lewat WebView2. Tidak berisi
' logika bisnis (keputusan 1 papan): hanya alamat situs dan aturan jendela. Program tersendiri dari
' agen cetak — bila jendela macet atau ditutup, cetak tidak ikut mati.
'
' Yang SENGAJA tidak ada di sini:
'   - siklus hidup dan pembaruan Velopack. Hanya program utama paket (agen) yang menjalankannya;
'     jendela yang memasang pembaruan akan mematikan dirinya sendiri (DA-04 b). Dijaga langkah CI.
'   - jalan bagi halaman untuk memanggil program di komputer (tanpa host object, tanpa web message).
'   - catatan alamat atau isi halaman (aturan mutlak 6).
'
' Namespace: <RootNamespace>GamaPos.Window</RootNamespace> di vbproj — jangan menambah deklarasi
' Namespace di berkas (VB menambahkan RootNamespace di depannya).
Option Strict On
Option Explicit On

Imports System
Imports System.Threading
Imports System.Windows.Forms

Module Program

    ' Satu proses jendela per pengguna (per sesi Windows). Proses kedua hanya meminta jendela yang
    ' sudah ada tampil ke depan, lalu keluar.
    Private Const InstanceMutexName As String = "GamaPOS_Window_SingleInstance"
    Private _instanceMutex As Mutex = Nothing

    Friend Function AppVersion() As String
        Try
            Dim v As Version = Reflection.Assembly.GetExecutingAssembly().GetName().Version
            Return v.Major & "." & v.Minor & "." & v.Build
        Catch
            Return "0.0.0"
        End Try
    End Function

    <STAThread()>
    Sub Main()
        ' Sebelum ada jendela apa pun: pengenal taskbar proses ini disamakan dengan pintasan paket
        ' (WindowRules.TaskbarAppId). Tanpa ini tombol taskbar jendela terpisah dari pintasan GamaPOS,
        ' dan pin yang dibuat dari tombol itu menunjuk exe jendela langsung — melewati exe agen.
        Dim taskbarResult As Integer = NativeMethods.SetTaskbarAppId(WindowRules.TaskbarAppId)

        ' Paling awal: syarat penskalaan per layar WinForms (app.config DpiAwareness).
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        Dim createdNew As Boolean = False
        _instanceMutex = New Mutex(True, InstanceMutexName, createdNew)
        If Not createdNew Then
            NativeMethods.RequestExistingWindowToFront()
            Return
        End If

        ' Galat yang tidak tertangkap: satu pesan singkat, lalu berhenti dengan rapi. Tanpa ini
        ' WinForms menampilkan kotak galat teknis berbahasa Inggris.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException)
        AddHandler Application.ThreadException, AddressOf OnThreadException

        Try
            Dim settings As WindowTestSettings = WindowPaths.LoadTestSettings()
            Dim start As WindowStart = WindowRules.ResolveStart(settings)
            WindowLog.Write("=== GamaPOS " & AppVersion() & " menyala; host utama " & start.PrimaryHost &
                            If(settings.Present, "; setelan uji ada (alamat: " & start.OverrideResult.ToString() &
                               If(settings.LocalNetworkChecks, ", pemeriksaan jaringan lokal", "") &
                               If(settings.DevTools, ", alat pengembang", "") &
                               If(settings.SimulateMissingRuntime, ", tiru tanpa WebView2", "") & ")", ""))
            If taskbarResult <> 0 Then WindowLog.Write("pengenal taskbar tidak terpasang, kode 0x" & taskbarResult.ToString("X8"))

            ' Pustaka pemuat WebView2 milik paket ini dimuat dulu, dari jalur penuh (bukan lewat PATH).
            If Not RuntimeSetup.LoadOwnLoader() Then
                ShowFatal()
                Return
            End If

            ' DA-25: periksa WebView2 SEBELUM membuat komponennya.
            If Not RuntimeSetup.EnsureRuntime(settings, start) Then Return

            Application.Run(New WindowContext(settings, start))
        Catch ex As Exception
            WindowLog.WriteError("jendela berhenti", ex)
            ShowFatal()
        End Try
    End Sub

    Private Sub OnThreadException(sender As Object, e As ThreadExceptionEventArgs)
        WindowLog.WriteError("galat tidak tertangkap", e.Exception)
        ShowFatal()
        Application.Exit()
    End Sub

    Private Sub ShowFatal()
        Try
            MessageBox.Show("GamaPOS berhenti karena galat. Buka lagi dari ikon GamaPOS.", "GamaPOS",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning)
        Catch
        End Try
    End Sub

End Module
