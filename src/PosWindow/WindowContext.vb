' Konteks aplikasi jendela GamaPOS: satu lingkungan WebView2 (satu folder data → satu login) untuk
' semua jendela, daftar jendela yang terbuka, dan "tampil ke depan" saat ikon diklik lagi.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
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

    Friend Sub New(settings As WindowTestSettings, start As WindowStart)
        _settings = settings
        _start = start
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

    ' Lingkungan WebView2 bersama. Folder datanya %LOCALAPPDATA%\GamaPrintAgent\window\ (DA-14):
    ' bawaan WebView2 adalah folder di samping exe, yang diganti tiap pembaruan.
    Friend Function EnvironmentAsync() As Task(Of CoreWebView2Environment)
        If _environmentTask Is Nothing OrElse _environmentTask.IsFaulted OrElse _environmentTask.IsCanceled Then
            _environmentTask = CreateEnvironmentAsync()
        End If
        Return _environmentTask
    End Function

    Private Async Function CreateEnvironmentAsync() As Task(Of CoreWebView2Environment)
        Dim options As New CoreWebView2EnvironmentOptions()
        ' DA-15 (setelan uji): pemeriksaan jaringan lokal WebView2 masih mati secara bawaan; dinyalakan
        ' dengan saklar fitur ini supaya jawaban izin jendela bisa diuji sebelum Microsoft menyalakannya.
        If _settings.LocalNetworkChecks Then options.AdditionalBrowserArguments = WindowRules.LocalNetworkChecksArgument
        Return Await CoreWebView2Environment.CreateAsync(Nothing, WindowPaths.UserDataFolder(), options)
    End Function

    ' Proses browser mati: lingkungan lama dibuang supaya jendela yang memulihkan diri memakai yang baru.
    ' Hanya bila yang dipakai jendela itu memang lingkungan yang sekarang (jendela lain mungkin sudah
    ' lebih dulu membuangnya).
    Friend Sub DiscardEnvironment(used As CoreWebView2Environment)
        If _environmentTask Is Nothing OrElse used Is Nothing Then Return
        If _environmentTask.Status = TaskStatus.RanToCompletion AndAlso _environmentTask.Result Is used Then _environmentTask = Nothing
    End Sub

    ' Komponen gagal disiapkan dan pengguna memilih "Coba lagi": lingkungan dibuat dari awal.
    Friend Sub ResetEnvironment()
        _environmentTask = Nothing
    End Sub

    Friend Sub OpenWindow(address As String, isMain As Boolean)
        Dim form As New PosForm(Me, address, isMain)
        _forms.Add(form)
        _lastActive = form
        form.Show()
    End Sub

    Friend Sub NoteActivated(form As PosForm)
        _lastActive = form
    End Sub

    Friend Sub OnWindowClosed(form As PosForm)
        _forms.Remove(form)
        If _lastActive Is form Then _lastActive = If(_forms.Count > 0, _forms(_forms.Count - 1), Nothing)
        If _forms.Count = 0 Then ExitThread()
    End Sub

    ' Ikon diklik lagi selagi jendela terbuka: jendela yang terakhir dipakai tampil ke depan.
    Friend Sub BringToFront()
        Dim target As PosForm = _lastActive
        If target Is Nothing OrElse target.IsDisposed Then
            If _forms.Count = 0 Then Return
            target = _forms(0)
        End If
        Try
            If NativeMethods.IsIconic(target.Handle) Then NativeMethods.ShowWindow(target.Handle, NativeMethods.SW_RESTORE)
            NativeMethods.SetForegroundWindow(target.Handle)
            target.Activate()
        Catch
        End Try
    End Sub

End Class
