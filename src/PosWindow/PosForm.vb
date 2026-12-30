' Satu jendela GamaPOS: sebuah Form berisi kontrol WebView2 resmi Microsoft.
'
' Setelan jendela mengikuti tabel "Setelan jendela" papan gamapos-go-2 `board-desktop-app` bagian 4.
' Semua KEPUTUSAN (alamat, tautan, izin, pemulihan) ada di WindowRules.vb dan teruji tanpa jendela;
' berkas ini hanya menyambungkan keputusan itu ke kejadian WebView2.
'
' Yang dibiarkan bawaan WebView2: unduhan, dialog cetak browser, zoom, dan navigasi di dalam bingkai
' (halaman bayar Midtrans, DA-17).
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Drawing
Imports System.Threading.Tasks
Imports System.Windows.Forms
Imports Microsoft.Web.WebView2.Core
Imports Microsoft.Web.WebView2.WinForms

Friend NotInheritable Class PosForm
    Inherits Form

    ' Lama menunggu jawaban halaman saat jendela ditutup (DA-22). Halaman yang tidak menjawab tidak
    ' boleh menahan jendela.
    Private Const CloseCheckTimeoutMs As Integer = 1500

    Private ReadOnly _context As WindowContext
    Private ReadOnly _startAddress As String
    Private ReadOnly _isMain As Boolean
    Private ReadOnly _clock As Stopwatch = Stopwatch.StartNew()
    Private ReadOnly _recoveries As New List(Of Double)()

    Private _view As WebView2 = Nothing
    Private _environment As CoreWebView2Environment = Nothing
    ' "Siap" dan jatah coba-lagi-sendiri: aturannya di WindowRules.vb (ViewStartState), teruji tanpa jendela.
    Private ReadOnly _start As New ViewStartState()
    Private _starting As Boolean = False
    Private _closeAllowed As Boolean = False
    Private _closeCheckRunning As Boolean = False
    Private _documentTitle As String = ""

    ' Alamat halaman terakhir yang selesai dimuat. HANYA di ingatan program (untuk membuka lagi
    ' halaman yang sama sesudah proses browser mati); tidak pernah dicatat atau disimpan.
    Private _lastAddress As String = ""

    ' Alamat yang sedang dibuka komponen jendela ini. Hanya untuk judul selagi belum ada halaman.
    Private _pendingAddress As String = ""

    ' Catatan halaman pertama, masing-masing sekali per jendela (WindowRules.DecideFirstPageNote):
    ' berhasil dimuat (dengan "jendela aktif atau tidak", bukti DA-11 dan DA-13), atau gagal dimuat.
    Private _firstPageLoadedNoted As Boolean = False
    Private _firstPageFailedNoted As Boolean = False

    ' Pesan "Coba lagi / Tutup" sedang tampil di jendela ini: kabar gagal berikutnya tidak menumpuk
    ' pesan kedua di atasnya (satu kematian proses browser bisa datang sebagai beberapa kabar).
    Private _askingRetry As Boolean = False

    ' Letak dan keadaan jendela sebelum layar penuh; Nothing = tidak sedang layar penuh (DA-18).
    Private _beforeFullScreen As NativeMethods.WINDOWPLACEMENT? = Nothing

    Friend Sub New(context As WindowContext, startAddress As String, isMain As Boolean)
        _context = context
        _startAddress = startAddress
        _pendingAddress = startAddress
        _isMain = isMain
        AutoScaleMode = AutoScaleMode.Dpi
        BackColor = Color.White
        MinimumSize = New Size(640, 480)
        StartPosition = FormStartPosition.WindowsDefaultLocation
        If isMain Then
            Size = New Size(1280, 800)
            WindowState = FormWindowState.Maximized
        Else
            Size = New Size(1200, 780)
        End If
        Try
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        Catch
        End Try
        UpdateTitle()
    End Sub

    Friend ReadOnly Property IsMain As Boolean
        Get
            Return _isMain
        End Get
    End Property

    Protected Overrides Sub OnLoad(e As EventArgs)
        MyBase.OnLoad(e)
        StartView(_startAddress)
    End Sub

    ' ---------------------------------------------------------------- membuat komponen

    Private Async Sub StartView(address As String)
        If _starting Then Return
        _starting = True
        _start.MarkNotReady()
        _pendingAddress = address
        UpdateTitle()
        Dim failed As Boolean = False
        LeaveFullScreen()
        Try
            DisposeView()
            Dim view As New WebView2() With {.Dock = DockStyle.Fill}
            _view = view
            Controls.Add(view)
            ' Setelan uji `fail_view_starts` (hanya dari berkas setelan uji): kegagalan buatan, untuk
            ' membuktikan coba-lagi-sendiri di bawah. Tanpa berkas itu tidak pernah terjadi.
            If _context.TakeSimulatedStartFailure() Then Throw New InvalidOperationException("simulated view start failure")
            Dim environment As CoreWebView2Environment = Await _context.EnvironmentAsync()
            If IsDisposed OrElse view IsNot _view Then Return
            Await view.EnsureCoreWebView2Async(environment)
            If IsDisposed OrElse view IsNot _view Then Return
            _environment = environment
            Configure(view.CoreWebView2)
            ' "Siap" dan jatah coba-lagi baru dipulihkan SESUDAH halaman berhasil diminta; urutan itu
            ' dipegang ViewStartState.RequestPage, bukan urutan baris di sini. Bila Navigate yang gagal,
            ' percobaan ulang di bawah tetap berjalan dan jatahnya tetap berkurang sampai pengguna ditanya.
            _start.RequestPage(Sub()
                                   ' Setelan uji `fail_navigations` (hanya dari berkas setelan uji):
                                   ' kegagalan buatan di tempat Navigate, sesudah komponen sungguhan jadi.
                                   If _context.TakeSimulatedNavigationFailure() Then Throw New InvalidOperationException("simulated navigation failure")
                                   view.CoreWebView2.Navigate(address)
                               End Sub)
            FocusView()
        Catch ex As Exception
            WindowLog.WriteError("komponen WebView2 tidak bisa disiapkan", ex)
            failed = True
        Finally
            _starting = False
        End Try
        If Not failed OrElse IsDisposed Then Return
        ' Dicoba lagi sendiri dulu (WindowRules.MaxStartRetries kali, jeda membesar): WebView2 Runtime
        ' yang baru saja dipasang atau sedang diperbarui Windows bisa menolak sesaat. Sesudah jatah itu
        ' habis, tiap kegagalan langsung ditanyakan ke pengguna (ViewStartState.NoteFailure).
        Dim retryDelay As Integer = _start.NoteFailure()
        If retryDelay > 0 Then
            WindowLog.Write("komponen WebView2 dicoba lagi sendiri (" & _start.RetriesUsed.ToString() & " dari " &
                            WindowRules.MaxStartRetries.ToString() & ")")
            Await Task.Delay(retryDelay)
            If IsDisposed OrElse _starting OrElse _start.Ready Then Return
            ' Lingkungan dibuat dari awal di tiap percobaan ulang: lingkungan yang jadi tetapi komponennya
            ' gagal tidak dipakai lagi (keadaan asal fitur ini: 0x80004004 sesudah pemasang selesai).
            _context.ResetEnvironment()
            _environment = Nothing
            StartView(address)
            Return
        End If
        AskRetry("GamaPOS belum bisa dibuka.", address)
    End Sub

    Private Sub DisposeView()
        Dim old As WebView2 = _view
        _view = Nothing
        _start.MarkNotReady()
        If old Is Nothing Then Return
        Try
            Controls.Remove(old)
        Catch
        End Try
        Try
            old.Dispose()
        Catch
        End Try
    End Sub

    ' Setelan satu per satu: setelan yang belum dikenal Runtime lama di komputer itu melempar galat
    ' ("No such interface supported", panduan versi WebView2) dan tidak boleh membatalkan yang lain.
    Private Sub Apply(name As String, action As Action)
        Try
            action()
        Catch ex As Exception
            WindowLog.WriteError("setelan WebView2 tidak terpasang (" & name & ")", ex)
        End Try
    End Sub

    Private Sub Configure(core As CoreWebView2)
        Dim settings As CoreWebView2Settings = core.Settings
        Dim devTools As Boolean = _context.Settings.DevTools

        ' Keamanan (panduan "Develop secure WebView2 apps"): halaman tidak diberi jalan memanggil
        ' program di komputer. ExecuteScript dari jendela ke halaman tetap jalan tanpa keduanya.
        Apply("AreHostObjectsAllowed", Sub() settings.AreHostObjectsAllowed = False)
        Apply("IsWebMessageEnabled", Sub() settings.IsWebMessageEnabled = False)
        ' Alat pengembang mati, kecuali diminta setelan uji.
        Apply("AreDevToolsEnabled", Sub() settings.AreDevToolsEnabled = devTools)
        ' DA-12: tombol bawaan browser (F5 muat ulang, Ctrl+P, F3, F12, ...) dimatikan supaya tombolnya
        ' sampai ke halaman. Tombol sunting (Ctrl+C/V/X/A/Z) tidak ikut mati.
        Apply("AreBrowserAcceleratorKeysEnabled", Sub() settings.AreBrowserAcceleratorKeysEnabled = False)
        ' Usap kiri/kanan di layar sentuh = mundur/maju di riwayat (bawaan WebView2 menyala): dimatikan,
        ' supaya halaman Kasir tidak tertinggal karena usapan. Menggulir halaman tidak terpengaruh.
        ' Zoom (Ctrl+roda tetikus, cubit) dibiarkan bawaan.
        Apply("IsSwipeNavigationEnabled", Sub() settings.IsSwipeNavigationEnabled = False)
        ' Isi otomatis formulir dan simpan sandi mati: komputer kasir dipakai bergantian.
        Apply("IsGeneralAutofillEnabled", Sub() settings.IsGeneralAutofillEnabled = False)
        Apply("IsPasswordAutosaveEnabled", Sub() settings.IsPasswordAutosaveEnabled = False)
        ' Tanda aplikasi di belakang pengenal browser bawaan (kata "Windows" tetap, tanpa "Mobi").
        Apply("UserAgent", Sub()
                               Dim agent As String = WindowRules.BuildUserAgent(settings.UserAgent, Program.AppVersion())
                               If agent <> "" Then settings.UserAgent = agent
                           End Sub)

        AddHandler core.NavigationStarting, AddressOf OnNavigationStarting
        AddHandler core.NewWindowRequested, AddressOf OnNewWindowRequested
        AddHandler core.PermissionRequested, AddressOf OnPermissionRequested
        AddHandler core.ProcessFailed, AddressOf OnProcessFailed
        AddHandler core.NavigationCompleted, AddressOf OnNavigationCompleted
        AddHandler core.SourceChanged, AddressOf OnSourceChanged
        AddHandler core.DocumentTitleChanged, AddressOf OnDocumentTitleChanged
        ' Dua kejadian yang lahir sesudah WebView2 pertama: Runtime lama yang tidak mengenalnya tidak boleh
        ' menggagalkan jendela.
        Apply("ContainsFullScreenElementChanged", Sub() AddHandler core.ContainsFullScreenElementChanged, AddressOf OnFullScreenElementChanged)
        Apply("ContextMenuRequested", Sub() AddHandler core.ContextMenuRequested, AddressOf OnContextMenuRequested)

        If devTools AndAlso _isMain Then Apply("OpenDevToolsWindow", Sub() core.OpenDevToolsWindow())
    End Sub

    ' ---------------------------------------------------------------- alamat dan tautan (DA-16, DA-17)

    ' Menunda pekerjaan sampai kejadian WebView2 yang sedang berjalan selesai: jendela baru dan
    ' browser biasa tidak dibuka dari dalam penangan kejadian.
    Private Sub Later(action As Action)
        Try
            If IsDisposed OrElse Not IsHandleCreated Then Return
            BeginInvoke(action)
        Catch
        End Try
    End Sub

    Private Sub OnNavigationStarting(sender As Object, e As CoreWebView2NavigationStartingEventArgs)
        Dim address As String = e.Uri
        Select Case WindowRules.ClassifyNavigation(address)
            Case NavigationAction.Allow
                Return
            Case NavigationAction.OpenExternal
                e.Cancel = True
                Later(Sub() ExternalBrowser.Open(address))
            Case Else
                e.Cancel = True
        End Select
        ' Jendela kedua yang halaman pertamanya batal tidak dibiarkan kosong.
        If Not _isMain AndAlso _lastAddress = "" Then Later(Sub() CloseWithoutAsking())
    End Sub

    Private Sub OnNewWindowRequested(sender As Object, e As CoreWebView2NewWindowRequestedEventArgs)
        ' Selalu ditangani jendela: WebView2 tidak pernah membuka jendela pop-up bawaannya, yang
        ' tidak terkunci alamatnya.
        e.Handled = True
        Dim address As String = e.Uri
        Select Case WindowRules.ClassifyNewWindow(address, e.IsUserInitiated)
            Case NewWindowAction.OpenInside
                ' Jendela GamaPOS kedua dari lingkungan yang sama: login yang sama.
                Later(Sub() _context.OpenWindow(address, False))
            Case NewWindowAction.OpenExternal
                Later(Sub() ExternalBrowser.Open(address))
        End Select
    End Sub

    ' ---------------------------------------------------------------- izin (DA-15)

    Private Sub OnPermissionRequested(sender As Object, e As CoreWebView2PermissionRequestedEventArgs)
        Dim answer As PermissionAnswer = WindowRules.DecidePermission(e.PermissionKind.ToString(), e.Uri, _context.Start.PrimaryHost)
        If answer <> PermissionAnswer.Allow Then Return   ' tidak dijawab: perilaku bawaan WebView2
        e.State = CoreWebView2PermissionState.Allow
        Try
            ' Jawaban tidak disimpan di profil: tiap permintaan dijawab aturan jendela saat itu.
            e.SavesInProfile = False
        Catch
        End Try
    End Sub

    ' ---------------------------------------------------------------- menu klik kanan (DA-18)

    ' Menu bawaan WebView2 disaring (WindowRules.KeepContextMenuItem); tanpa butir tersisa = tanpa menu.
    Private Sub OnContextMenuRequested(sender As Object, e As CoreWebView2ContextMenuRequestedEventArgs)
        Try
            Dim target As CoreWebView2ContextMenuTarget = e.ContextMenuTarget
            Dim items As IList(Of CoreWebView2ContextMenuItem) = e.MenuItems
            For index As Integer = items.Count - 1 To 0 Step -1
                If Not WindowRules.KeepContextMenuItem(items(index).Name, target.IsEditable, target.HasSelection) Then items.RemoveAt(index)
            Next
            If items.Count = 0 Then e.Handled = True
        Catch ex As Exception
            WindowLog.WriteError("menu klik kanan tidak bisa disaring", ex)
            e.Handled = True
        End Try
    End Sub

    ' ---------------------------------------------------------------- layar penuh (DA-18)

    Private Sub OnFullScreenElementChanged(sender As Object, e As Object)
        SyncFullScreen()
    End Sub

    ' Jendela mengikuti halaman: halaman meminta layar penuh (tombol "Layar penuh") → jendela tanpa
    ' bingkai seluas layar; halaman keluar darinya (Esc, tombol) → kembali seperti semula.
    Private Sub SyncFullScreen()
        Dim wanted As Boolean = False
        Try
            If _view IsNot Nothing AndAlso _view.CoreWebView2 IsNot Nothing Then wanted = _view.CoreWebView2.ContainsFullScreenElement
        Catch
        End Try
        If wanted Then EnterFullScreen() Else LeaveFullScreen()
    End Sub

    Private Sub EnterFullScreen()
        If _beforeFullScreen.HasValue OrElse IsDisposed OrElse Not IsHandleCreated Then Return
        Dim before As NativeMethods.WINDOWPLACEMENT? = NativeMethods.ReadPlacement(Handle)
        If Not before.HasValue Then Return
        _beforeFullScreen = before
        Dim area As Rectangle = Screen.FromHandle(Handle).Bounds
        ' Keadaan "diperbesar" dilepas dulu: jendela yang diperbesar tidak menutupi taskbar.
        WindowState = FormWindowState.Normal
        FormBorderStyle = FormBorderStyle.None
        Bounds = area
    End Sub

    Private Sub LeaveFullScreen()
        If Not _beforeFullScreen.HasValue OrElse IsDisposed OrElse Not IsHandleCreated Then Return
        Dim before As NativeMethods.WINDOWPLACEMENT = _beforeFullScreen.Value
        _beforeFullScreen = Nothing
        FormBorderStyle = FormBorderStyle.Sizable
        ' Mengembalikan letak, ukuran biasa, dan keadaan diperbesar sekaligus.
        NativeMethods.SetWindowPlacement(Handle, before)
    End Sub

    ' ---------------------------------------------------------------- judul dan fokus (DA-13)

    Private Sub OnDocumentTitleChanged(sender As Object, e As Object)
        Try
            _documentTitle = If(_view.CoreWebView2.DocumentTitle, "")
        Catch
            _documentTitle = ""
        End Try
        UpdateTitle()
    End Sub

    ' Alamat halaman berganti (pindah situs atau pindah halaman): judul mengikuti host yang tampil.
    Private Sub OnSourceChanged(sender As Object, e As CoreWebView2SourceChangedEventArgs)
        UpdateTitle()
    End Sub

    ' Bila berkas setelan uji ada, judul memuat host halaman yang SEDANG tampil (WindowRules.TitleHost),
    ' bukan host alamat awal: potret layar bukti tidak boleh menyebut staging selagi halaman lain terlihat.
    Private Sub UpdateTitle()
        Text = WindowRules.BuildWindowTitle(_documentTitle, WindowRules.TitleHost(CurrentAddress(), _pendingAddress),
                                           _context.Settings.Present, _context.Start.OverrideResult)
    End Sub

    Private Sub OnNavigationCompleted(sender As Object, e As CoreWebView2NavigationCompletedEventArgs)
        Dim success As Boolean = e.IsSuccess
        Dim address As String = CurrentAddress()
        If success AndAlso WindowRules.IsAllowedTopLevel(address) Then _lastAddress = address
        UpdateTitle()
        ' Halaman yang dimuat ulang sesudah prosesnya mati tidak lagi layar penuh.
        SyncFullScreen()
        FocusView()
        Dim status As String = ""
        If Not success Then
            Try
                ' Nama jenis kegagalan menurut WebView2 (mis. ConnectionAborted); bukan alamat, bukan teks galat.
                status = e.WebErrorStatus.ToString()
            Catch
            End Try
        End If
        NoteFirstPage(success, address, status)
    End Sub

    ' Catatan halaman pertama jendela ini, TANPA alamat halaman (WindowRules.DecideFirstPageNote).
    ' "Dimuat" hanya ditulis bila navigasinya berhasil: halaman galat WebView2 (tanpa jaringan, server
    ' mati) dan navigasi yang dibatalkan ditulis "gagal dimuat", supaya catatan ini bisa dipakai sebagai
    ' bukti halaman benar-benar tampil. Pada "dimuat" ikut dicatat apakah jendela ini jendela aktif
    ' Windows: hanya bila aktif fokus dipindah ke halaman dan tombol F kasir langsung jalan; "tidak"
    ' berarti Windows tidak menaruh jendela di depan (tombol taskbar berkedip).
    Private Sub NoteFirstPage(success As Boolean, address As String, status As String)
        Dim which As String = If(_isMain, "jendela utama", "jendela kedua")
        Select Case WindowRules.DecideFirstPageNote(success, address, _firstPageLoadedNoted, _firstPageFailedNoted)
            Case FirstPageNote.Loaded
                _firstPageLoadedNoted = True
                Dim active As Boolean = False
                Try
                    active = (Form.ActiveForm Is Me)
                Catch
                End Try
                WindowLog.Write(WindowRules.FirstPageLoadedText & " (" & which & "); jendela aktif: " & If(active, "ya", "tidak"))
            Case FirstPageNote.Failed
                _firstPageFailedNoted = True
                WindowLog.Write(WindowRules.FirstPageFailedText & " (" & which & ")" & If(status = "", "", ": " & status))
        End Select
    End Sub

    Private Function CurrentAddress() As String
        Try
            If _start.Ready AndAlso _view IsNot Nothing AndAlso _view.CoreWebView2 IsNot Nothing Then Return If(_view.CoreWebView2.Source, "")
        Catch
        End Try
        Return ""
    End Function

    ' Fokus dikembalikan ke halaman, supaya tombol F kasir jalan tanpa mengeklik halaman dulu.
    Private Sub FocusView()
        Try
            If IsDisposed OrElse Not _start.Ready OrElse _view Is Nothing OrElse _view.IsDisposed Then Return
            If Form.ActiveForm IsNot Me Then Return
            _view.Focus()
        Catch
        End Try
    End Sub

    Protected Overrides Sub OnActivated(e As EventArgs)
        MyBase.OnActivated(e)
        _context.NoteActivated(Me)
        Later(Sub() FocusView())
    End Sub

    Protected Overrides Sub WndProc(ByRef m As Message)
        ' DA-12: F10 dan Alt sendirian membuat Windows masuk ke mode menu jendela, sehingga tombol
        ' berikutnya tidak sampai ke halaman. Jendela ini tidak punya menu; mode itu ditolak.
        ' Alt+Spasi (menu sistem: pindah, ukuran, tutup) tetap jalan.
        If m.Msg = NativeMethods.WM_SYSCOMMAND AndAlso (m.WParam.ToInt64() And &HFFF0L) = NativeMethods.SC_KEYMENU AndAlso
           m.LParam.ToInt64() <> 32L Then
            m.Result = IntPtr.Zero
            Return
        End If
        Dim activate As Integer = NativeMethods.ActivateMessage()
        If activate <> 0 AndAlso m.Msg = activate Then
            _context.BringToFront()
            m.Result = IntPtr.Zero
            Return
        End If
        MyBase.WndProc(m)
    End Sub

    ' ---------------------------------------------------------------- mesin browser mati (DA-23)

    Private Sub OnProcessFailed(sender As Object, e As CoreWebView2ProcessFailedEventArgs)
        Dim kind As String = e.ProcessFailedKind.ToString()
        Dim now As Double = _clock.Elapsed.TotalSeconds
        _recoveries.RemoveAll(Function(t) now - t >= WindowRules.RecoveryWindow.TotalSeconds)
        Dim action As RecoveryAction = WindowRules.DecideRecovery(kind, WindowRules.CountRecentRecoveries(_recoveries, now))
        ' Hanya jenis proses dan tindakannya; tanpa alamat halaman.
        WindowLog.Write("proses WebView2 berakhir: " & kind & " → " & action.ToString())
        Select Case action
            Case RecoveryAction.Reload
                _recoveries.Add(now)
                Later(Sub() ReloadPage())
            Case RecoveryAction.Recreate
                _recoveries.Add(now)
                Later(Sub() RecreateView())
            Case RecoveryAction.GiveUp
                Later(Sub() AskRetry("GamaPOS berhenti menampilkan halaman.", RecoveryAddress()))
        End Select
    End Sub

    Private Sub ReloadPage()
        Try
            If _start.Ready AndAlso _view IsNot Nothing AndAlso Not _view.IsDisposed Then
                _view.CoreWebView2.Reload()
                Return
            End If
        Catch ex As Exception
            WindowLog.WriteError("muat ulang gagal", ex)
        End Try
        RecreateView()
    End Sub

    ' Halaman yang dibuka lagi sesudah komponen dibuat ulang: halaman terakhir bila masih alamat yang
    ' diizinkan, selain itu alamat awal jendela.
    Private Function RecoveryAddress() As String
        If WindowRules.IsAllowedTopLevel(_lastAddress) Then Return _lastAddress
        Return _startAddress
    End Function

    Private Sub RecreateView()
        ' Satu kematian proses bisa datang sebagai beberapa kabar; komponen dibuat ulang sekali saja.
        If IsDisposed OrElse _starting Then Return
        _context.DiscardEnvironment(_environment)
        _environment = Nothing
        StartView(RecoveryAddress())
    End Sub

    Private Sub AskRetry(message As String, address As String)
        If IsDisposed OrElse _askingRetry Then Return
        Dim again As Boolean
        _askingRetry = True
        Try
            Using dialog As New ChoiceDialog(message, "Coba lagi", "Tutup")
                again = (dialog.ShowDialog(Me) = DialogResult.Yes)
            End Using
        Finally
            _askingRetry = False
        End Try
        If IsDisposed Then Return
        If again Then
            _recoveries.Clear()
            _context.ResetEnvironment()
            _environment = Nothing
            StartView(address)
        Else
            CloseWithoutAsking()
        End If
    End Sub

    ' ---------------------------------------------------------------- menutup jendela (DA-22)

    Private Sub CloseWithoutAsking()
        If IsDisposed Then Return
        _closeAllowed = True
        Close()
    End Sub

    Protected Overrides Sub OnFormClosing(e As FormClosingEventArgs)
        ' Hanya tombol tutup yang ditekan pengguna yang bertanya dulu. Windows dimatikan, program
        ' dihentikan, atau Velopack menutup program: tidak ditahan.
        If Not _closeAllowed AndAlso e.CloseReason = CloseReason.UserClosing Then
            If _closeCheckRunning Then
                e.Cancel = True
            ElseIf WindowRules.ShouldAskPageAboutCart(CurrentAddress(), _context.Start.PrimaryHost) Then
                e.Cancel = True
                _closeCheckRunning = True
                ConfirmClose()
            End If
        End If
        MyBase.OnFormClosing(e)
    End Sub

    ' Bertanya ke HALAMAN (satu arah, jendela → halaman) apakah ada troli atau baris isian kasir yang
    ' tersimpan; bila ada, bertanya ke kasir. Halaman tidak bisa memanggil apa pun di program ini.
    Private Async Sub ConfirmClose()
        Dim hasCart As Boolean = False
        Try
            Dim ask As Task(Of String) = _view.CoreWebView2.ExecuteScriptAsync(WindowRules.CartCheckScript)
            Dim finished As Task = Await Task.WhenAny(ask, Task.Delay(CloseCheckTimeoutMs))
            ' Asal halaman diperiksa LAGI saat jawaban diterima: selama menunggu, halaman bisa berpindah
            ' (panduan keamanan WebView2 untuk hasil ExecuteScript).
            If finished Is ask AndAlso ask.Status = TaskStatus.RanToCompletion AndAlso
               WindowRules.ShouldAskPageAboutCart(CurrentAddress(), _context.Start.PrimaryHost) Then
                hasCart = WindowRules.ParseCartCheckResult(ask.Result)
            End If
        Catch ex As Exception
            WindowLog.WriteError("pemeriksaan troli gagal", ex)
        End Try
        _closeCheckRunning = False
        If IsDisposed Then Return
        If hasCart Then
            Dim stay As Boolean
            ' Tombol bawaan (Enter) = tetap di kasir; menutup butuh memilih "Tutup".
            Using dialog As New ChoiceDialog("Masih ada troli yang belum dibayar.", "Kembali", "Tutup")
                stay = (dialog.ShowDialog(Me) <> DialogResult.No)
            End Using
            If IsDisposed Then Return
            If stay Then
                FocusView()
                Return
            End If
        End If
        CloseWithoutAsking()
    End Sub

    Protected Overrides Sub OnFormClosed(e As FormClosedEventArgs)
        MyBase.OnFormClosed(e)
        DisposeView()
        _context.OnWindowClosed(Me)
    End Sub

End Class
