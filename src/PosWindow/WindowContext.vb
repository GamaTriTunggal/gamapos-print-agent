' Konteks aplikasi jendela GamaPOS: satu lingkungan WebView2 (satu folder data → satu login) untuk
' semua jendela, daftar jendela yang terbuka, dan "tampil ke depan" saat ikon diklik lagi.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Microsoft.Web.WebView2.Core

Friend NotInheritable Class WindowContext
    Inherits ApplicationContext

    Private ReadOnly _settings As WindowTestSettings
    Private ReadOnly _start As WindowStart
    Private ReadOnly _forms As New List(Of PosForm)()
    Private _lastActive As PosForm = Nothing
    Private _environmentTask As Task(Of CoreWebView2Environment) = Nothing
    ' Pesan "tampil ke depan" disiarkan ke semua jendela; tiap jendela proses ini menerimanya.
    ' Satu klik ikon ditangani sekali saja.
    Private ReadOnly _sinceActivation As New Stopwatch()
    ' Setelan uji `fail_view_starts`: sisa pembuatan komponen yang masih digagalkan dengan sengaja.
    Private _simulatedStartFailuresLeft As Integer = 0
    ' Setelan uji `fail_navigations`: sisa permintaan halaman yang masih digagalkan dengan sengaja.
    Private _simulatedNavigationFailuresLeft As Integer = 0
    ' Berapa kali lingkungan WebView2 dibuat di proses ini (untuk catatan).
    Private _environmentsCreated As Integer = 0

    Friend Sub New(settings As WindowTestSettings, start As WindowStart)
        _settings = settings
        _start = start
        If settings IsNot Nothing Then
            _simulatedStartFailuresLeft = settings.FailViewStarts
            _simulatedNavigationFailuresLeft = settings.FailNavigations
        End If
        OpenWindow(start.Url, True)
    End Sub

    Friend ReadOnly Property Settings As WindowTestSettings
        Get
            Return _settings
        End Get
    End Property

    Friend ReadOnly Property Start As WindowStart
        Get
            Return _start
        End Get
    End Property

    ' Lingkungan WebView2 bersama. Folder datanya di WindowPaths.UserDataFolder (DA-14): bawaan WebView2
    ' adalah folder di samping exe, yang diganti tiap pembaruan.
    Friend Function EnvironmentAsync() As Task(Of CoreWebView2Environment)
        If _environmentTask Is Nothing OrElse _environmentTask.IsFaulted OrElse _environmentTask.IsCanceled Then
            _environmentTask = CreateEnvironmentAsync()
        End If
        Return _environmentTask
    End Function

    Private Async Function CreateEnvironmentAsync() As Task(Of CoreWebView2Environment)
        ' Bahasa tampilan browser: kotak unduhan, dialog cetak, tombol pilih berkas, menu klik kanan. Ikut
        ' menentukan Accept-Language dan navigator.language; pengenal browser (User-Agent) tidak memuat bahasa.
        Dim options As New CoreWebView2EnvironmentOptions() With {.Language = WindowRules.UiLanguage}
        ' DA-15 (setelan uji): pemeriksaan jaringan lokal WebView2 masih mati secara bawaan; dinyalakan
        ' dengan saklar fitur ini supaya jawaban izin jendela bisa diuji sebelum Microsoft menyalakannya.
        If _settings.LocalNetworkChecks Then options.AdditionalBrowserArguments = WindowRules.LocalNetworkChecksArgument
        Dim environment As CoreWebView2Environment = Await CoreWebView2Environment.CreateAsync(Nothing, WindowPaths.UserDataFolder(), options)
        ' Satu baris tiap lingkungan jadi (hitungan saja, tanpa jalur): dari sini terbaca apakah percobaan
        ' ulang benar-benar membuat lingkungan baru, bukan memakai lagi yang lama (dituntut smoke CI).
        _environmentsCreated += 1
        WindowLog.Write("lingkungan WebView2 dibuat (ke-" & _environmentsCreated.ToString() & " di proses ini)")
        Return environment
    End Function

    ' Proses browser mati: lingkungan lama dibuang supaya jendela yang memulihkan diri memakai yang baru.
    ' Hanya bila yang dipakai jendela itu memang lingkungan yang sekarang (jendela lain mungkin sudah
    ' lebih dulu membuangnya).
    Friend Sub DiscardEnvironment(used As CoreWebView2Environment)
        If _environmentTask Is Nothing OrElse used Is Nothing Then Return
        If _environmentTask.Status = TaskStatus.RanToCompletion AndAlso _environmentTask.Result Is used Then _environmentTask = Nothing
    End Sub

    ' Setelan uji `fail_view_starts`: True = pembuatan komponen yang ini digagalkan dengan sengaja.
    ' Tanpa berkas setelan uji hitungannya nol dan jawabannya selalu False.
    Friend Function TakeSimulatedStartFailure() As Boolean
        If _simulatedStartFailuresLeft <= 0 Then Return False
        _simulatedStartFailuresLeft -= 1
        Return True
    End Function

    ' Setelan uji `fail_navigations`: True = permintaan halaman yang ini digagalkan dengan sengaja.
    ' Tanpa berkas setelan uji hitungannya nol dan jawabannya selalu False.
    Friend Function TakeSimulatedNavigationFailure() As Boolean
        If _simulatedNavigationFailuresLeft <= 0 Then Return False
        _simulatedNavigationFailuresLeft -= 1
        Return True
    End Function

    ' Komponen gagal disiapkan (percobaan ulang sendiri, atau pengguna memilih "Coba lagi"):
    ' lingkungan dibuat dari awal.
    Friend Sub ResetEnvironment()
        _environmentTask = Nothing
    End Sub

    Friend Function OpenWindow(address As String, isMain As Boolean) As PosForm
        Dim form As New PosForm(Me, address, isMain)
        _forms.Add(form)
        _lastActive = form
        form.Show()
        Return form
    End Function

    Private Function HasMainWindow() As Boolean
        For Each form As PosForm In _forms
            If form.IsMain AndAlso Not form.IsDisposed Then Return True
        Next
        Return False
    End Function

    Friend Sub NoteActivated(form As PosForm)
        _lastActive = form
    End Sub

    Friend Sub OnWindowClosed(form As PosForm)
        _forms.Remove(form)
        If _lastActive Is form Then _lastActive = If(_forms.Count > 0, _forms(_forms.Count - 1), Nothing)
        If _forms.Count = 0 Then
            ' Jendela terakhir tertutup: kunci "satu proses jendela" dilepas SEBELUM proses ini mulai
            ' berakhir, supaya ikon yang diklik selagi proses ini masih membereskan diri membuka
            ' jendela baru (Program.ReleaseInstanceLock).
            Program.ReleaseInstanceLock()
            ExitThread()
        End If
    End Sub

    ' Ikon diklik lagi selagi jendela terbuka: jendela yang terakhir dipakai tampil ke depan.
    ' Bila jendela utama sudah ditutup dan yang tersisa hanya jendela kedua (Ketentuan, Master Item),
    ' ikon GamaPOS membuka jendela utama BARU di alamat awal: ikon itu selalu berakhir di Kasir.
    Friend Sub BringToFront()
        If _forms.Count = 0 Then Return   ' proses sedang berakhir
        If _sinceActivation.IsRunning AndAlso _sinceActivation.ElapsedMilliseconds < 500 Then Return
        _sinceActivation.Restart()
        Dim target As PosForm = Nothing
        Dim reopened As Boolean = False
        Try
            If Not HasMainWindow() Then
                target = OpenWindow(_start.Url, True)
                reopened = True
            Else
                target = _lastActive
                If target Is Nothing OrElse target.IsDisposed Then target = _forms(0)
            End If
            If NativeMethods.IsIconic(target.Handle) Then NativeMethods.ShowWindow(target.Handle, NativeMethods.SW_RESTORE)
            ' False = Windows menolak menaruh jendela di depan (tombol taskbar berkedip). Dicatat
            ' sebagai bukti DA-11 baris "jendela sudah terbuka, ikon diklik lagi".
            Dim front As Boolean = NativeMethods.SetForegroundWindow(target.Handle)
            target.Activate()
            WindowLog.Write("ikon diklik lagi: " & If(reopened, "jendela utama dibuka lagi", "jendela yang ada diminta ke depan") &
                            "; di depan: " & If(front, "ya", "ditolak Windows"))
        Catch ex As Exception
            WindowLog.WriteError("jendela tidak bisa ditampilkan ke depan", ex)
        End Try
    End Sub

End Class
