' Jendela GamaPOS (papan gamapos-go-2 `board-desktop-app`, DA-30).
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

    ' Kunci "satu proses jendela" dilepas begitu jendela TERAKHIR tertutup (WindowContext.OnWindowClosed),
    ' bukan saat proses berakhir. Proses yang sedang berakhir masih hidup sesaat (komponen WebView2
    ' dibereskan); ikon yang diklik pada saat itu dulu hilang: proses baru melihat kuncinya masih
    ' dipegang, mengirim "tampil ke depan" ke proses yang sudah tidak punya jendela, lalu keluar.
    ' Dipanggil di thread yang mengambil kuncinya (thread jendela).
    Friend Sub ReleaseInstanceLock()
        Dim held As Mutex = _instanceMutex
        _instanceMutex = Nothing
        If held Is Nothing Then Return
        Try
            held.ReleaseMutex()
        Catch
        End Try
        Try
            held.Dispose()
        Catch
        End Try
    End Sub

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
                               If(settings.SimulateMissingRuntime, ", tiru tanpa WebView2", "") &
                               If(settings.FailViewStarts > 0, ", tiru gagal membuat komponen " & settings.FailViewStarts.ToString() & " kali", "") &
                               If(settings.FailNavigations > 0, ", tiru gagal meminta halaman " & settings.FailNavigations.ToString() & " kali", "") & ")", ""))
            ' Satu baris di TIAP nyala. "terpasang" hanya ditulis bila Windows melaporkan balik pengenal
            ' yang sama (dibaca sesudah dipasang), supaya smoke CI bisa menuntut baris itu: tanpa
            ' pemanggilan di awal Main, baris ini tidak ada.
            Dim taskbarId As String = NativeMethods.ReadTaskbarAppId()
            If taskbarResult = 0 AndAlso taskbarId = WindowRules.TaskbarAppId Then
                WindowLog.Write("pengenal taskbar terpasang: " & taskbarId)
            Else
                WindowLog.Write("pengenal taskbar tidak terpasang, kode 0x" & taskbarResult.ToString("X8") &
                                If(taskbarResult = 0, If(taskbarId = "", " (tidak terbaca balik)", " (terbaca balik berbeda)"), ""))
            End If

            ' DA-31: agen mati → dinyalakan, sebelum WebView2 diperiksa (GamaPOS di browser biasa pun butuh agen).
            AgentStarter.EnsureRunning()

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
