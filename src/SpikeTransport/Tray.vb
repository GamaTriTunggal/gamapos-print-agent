' Konteks aplikasi tray: ikon di system tray + menu klik-kanan. Server HTTP berjalan di thread
' background (Program.RunAcceptLoop) sementara message loop WinForms menjaga app hidup + ikon tray.

Option Strict On
Option Explicit On

Imports System
Imports System.Diagnostics
Imports System.Drawing
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Windows.Forms

Friend Class TrayContext
    Inherits ApplicationContext

    Private ReadOnly _tray As NotifyIcon
    Private _serverThread As Thread
    Private _updateTimer As System.Windows.Forms.Timer

    Public Sub New()
        ' Server HTTP sudah dimulai di Program.Main (StartServer sukses). Loop accept di thread BG.
        _serverThread = New Thread(AddressOf Program.RunAcceptLoop) With {.IsBackground = True}
        _serverThread.Start()
        ' P-1222: satu permintaan ke diri sendiri sesudah putaran penerima berjalan (Program.StartWarmUp).
        Program.StartWarmUp()

        ' Menu tray.
        Dim menu As New ContextMenuStrip()
        menu.Items.Add("Status", Nothing, AddressOf OnStatus)
        menu.Items.Add("Buka folder data", Nothing, AddressOf OnOpenData)
        menu.Items.Add("Lihat log", Nothing, AddressOf OnViewLog)
        menu.Items.Add(New ToolStripSeparator())
        menu.Items.Add("Keluar", Nothing, AddressOf OnExit)

        _tray = New NotifyIcon() With {
            .Icon = LoadAppIcon(),
            .Text = "Gama Print Agent",
            .Visible = True,
            .ContextMenuStrip = menu
        }
        ' P-626: klik ganda ikon = jendela Status (pola tray Windows umum).
        AddHandler _tray.DoubleClick, AddressOf OnStatus
        Try
            _tray.ShowBalloonTip(3000, "Gama Print Agent", "Aktif — siap menerima cetak.", ToolTipIcon.Info)
        Catch
        End Try

        ' Auto-update: cek pertama ~15 dtk setelah start, lalu tiap 6 jam. Timer WinForms → Tick di UI
        ' thread (aman tampilkan balloon). Interval pertama pendek; di-reset ke 6 jam pada Tick pertama.
        _updateTimer = New System.Windows.Forms.Timer() With {.Interval = 15000}
        AddHandler _updateTimer.Tick, AddressOf OnUpdateTick
        _updateTimer.Start()

        ' DA-04 (c): syarat pasang ditanyakan tiap menit sejak agen menyala — bukan hanya sesudah
        ' unduhan di proses ini. Paket yang terunduh sebelum agen dimatikan ikut terlihat, karena
        ' keberadaannya dibaca dari Velopack (folder packages), bukan dari ingatan program.
        _applyTimer = New System.Windows.Forms.Timer() With {.Interval = 60000}
        AddHandler _applyTimer.Tick, AddressOf OnApplyTick
        _applyTimer.Start()
    End Sub

    ' Ikon = ikon exe (di-set via <ApplicationIcon> = gamapos.ico). Fallback ke ikon sistem.
    Private Function LoadAppIcon() As Icon
        Try
            Return Icon.ExtractAssociatedIcon(Application.ExecutablePath)
        Catch
            Return SystemIcons.Application
        End Try
    End Function

    ' P-626: jendela Status berbahasa toko; rincian teknis lewat tombol salin.
    Private Sub OnStatus(sender As Object, e As EventArgs)
        StatusWindow.ShowSingle()
    End Sub

    Private Sub OnOpenData(sender As Object, e As EventArgs)
        OpenFolder(AppPaths.DataDir())
    End Sub

    Private Sub OnViewLog(sender As Object, e As EventArgs)
        OpenFolder(AppPaths.LogDir())
    End Sub

    Private Sub OpenFolder(path As String)
        Try
            Process.Start("explorer.exe", path)
        Catch
        End Try
    End Sub

    Private Sub OnExit(sender As Object, e As EventArgs)
        Program.StopServer()
        If _updateTimer IsNot Nothing Then _updateTimer.Stop()
        If _applyTimer IsNot Nothing Then _applyTimer.Stop()
        If _tray IsNot Nothing Then
            _tray.Visible = False
            _tray.Dispose()
        End If
        ExitThread()
    End Sub

    ' Tick timer (UI thread). Reset interval ke 6 jam pada tick pertama, lalu cek update.
    Private Async Sub OnUpdateTick(sender As Object, e As EventArgs)
        If _updateTimer IsNot Nothing Then _updateTimer.Interval = 6 * 60 * 60 * 1000
        Await DoUpdateCheck()
    End Sub

    Private Async Function DoUpdateCheck() As Task
        ' PR-12: katalog resep disegarkan pada jadwal yang sama (15 dtk setelah start, lalu tiap 6 jam).
        Try
            Await RecipeCatalog.RefreshAsync()
        Catch ex As Exception
            Console.WriteLine("Katalog refresh error: " & ex.Message)
        End Try
        Dim msg As String = Await Updater.CheckAndStageAsync()
        If msg IsNot Nothing AndAlso _tray IsNot Nothing Then
            Try
                _tray.ShowBalloonTip(6000, "Gama Print Agent", msg, ToolTipIcon.Info)
            Catch
            End Try
        End If
    End Function

    Private _applyTimer As System.Windows.Forms.Timer = Nothing
    Private _lastApplyTickTimestamp As Long = Stopwatch.GetTimestamp()

    ' Tiap menit (UI thread): pasang paket terunduh bila aman. Seluruh syaratnya di
    ' UpdateGate.DecideUpdateApply — menganggur 10 menit (K-16 #7), Pasang otomatis tidak berjalan,
    ' dan tidak ada program lain yang hidup dari folder pemasangan (DA-04).
    Private Sub OnApplyTick(sender As Object, e As EventArgs)
        ' Detak yang datang jauh lebih lambat dari 60 detik = komputer baru bangun dari tidur. Waktu
        ' tidur bukan "agen menganggur": jarak detak itu dikeluarkan dari lama menganggur (waktu menyala
        ' sebelum tidur tetap terhitung), dan detak ini tidak memasang, supaya pembaruan tidak terpasang
        ' pada detik pertama kasir membuka komputer.
        Dim tickTimestamp As Long = Stopwatch.GetTimestamp()
        Dim sinceLastTick As TimeSpan = UpdateGate.ElapsedBetween(_lastApplyTickTimestamp, tickTimestamp, Stopwatch.Frequency)
        _lastApplyTickTimestamp = tickTimestamp
        If UpdateGate.IsResumeGap(sinceLastTick) Then
            Program.ExcludeFromIdle(sinceLastTick)
            Updater.WriteLog("pemeriksaan berkala terlambat " & CLng(Math.Floor(sinceLastTick.TotalMinutes)).ToString() &
                             " menit (komputer baru bangun) — waktu itu tidak dihitung; lama menganggur kini " &
                             CLng(Math.Floor(Program.IdleTime().TotalMinutes)).ToString() & " menit")
            Return
        End If
        Updater.TryApplyWhenSafe(UpdateApplyTrigger.Periodic)
    End Sub

End Class
