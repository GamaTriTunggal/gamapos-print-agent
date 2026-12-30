' Gama Print Agent — Transport Spike (Step 1)
'
' Tujuan: membuktikan browser <-> http://localhost:9111 berfungsi (CORS / mixed-content)
' TANPA mencetak apa pun. POST /print hanya menyimpan body JSON yang diterima ke file.
' Printing nyata (PowerPacks) menyusul di Step 2.
'
' Build/run di Windows (.NET Framework 4.8). Lihat README.md.
'
' Namespace: project memakai <RootNamespace>GamaPrintAgent.SpikeTransport</RootNamespace>,
' jadi Module Program di sini otomatis berada di namespace itu. JANGAN menambahkan deklarasi
' 'Namespace' eksplisit di file ini — VB akan menambahkan RootNamespace ke depannya (jadi ganda)
' sehingga StartupObject tidak ketemu dan build gagal.

Option Strict On
Option Explicit On

Imports System
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Threading
Imports System.Windows.Forms
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports Velopack

Module Program

    Private Const Prefix As String = "http://localhost:9111/"
    ' Versi SATU sumber (aturan mutlak 5, PR-12): <Version> vbproj → AssemblyVersion → "Major.Minor.Build".
    Private ReadOnly AgentVersion As String = AssemblyVersionString()
    Private Const SchemaVersion As Integer = 1

    ' Waktu aktivitas terakhir (cetak / pemasangan) — penerapan update saat MENGANGGUR (K-16 #7).
    ' Dicatat sebagai bacaan penghitung waktu tetap (Stopwatch), BUKAN jam dinding: jam Windows yang
    ' dimajukan atau dimundurkan tidak mengubah lama menganggur. Ditulis dari thread cetak dan dibaca
    ' dari thread UI, karena itu lewat Interlocked.
    Private _lastActivityTimestamp As Long = System.Diagnostics.Stopwatch.GetTimestamp()

    Friend Sub MarkActivity()
        Interlocked.Exchange(_lastActivityTimestamp, System.Diagnostics.Stopwatch.GetTimestamp())
    End Sub

    ' Mengeluarkan `duration` (waktu komputer tidur) dari lama menganggur: catatan aktivitas terakhir
    ' dimajukan sebesar itu, paling jauh sampai sekarang (UpdateGate.ShiftActivityTimestamp). Bila
    ' thread cetak mencatat aktivitas di sela hitungan ini, catatan cetak itu yang menang.
    Friend Sub ExcludeFromIdle(duration As TimeSpan)
        Dim current As Long = Interlocked.Read(_lastActivityTimestamp)
        Dim shifted As Long = UpdateGate.ShiftActivityTimestamp(current, System.Diagnostics.Stopwatch.GetTimestamp(),
                                                                duration, System.Diagnostics.Stopwatch.Frequency)
        Interlocked.CompareExchange(_lastActivityTimestamp, shifted, current)
    End Sub

    ' Sudah berapa lama tanpa cetak / Pasang otomatis. Salah satu fakta syarat pasang (UpdateGate, DA-04).
    Friend Function IdleTime() As TimeSpan
        Return UpdateGate.ElapsedBetween(Interlocked.Read(_lastActivityTimestamp),
                                         System.Diagnostics.Stopwatch.GetTimestamp(), System.Diagnostics.Stopwatch.Frequency)
    End Function

    Public Function AgentVersionString() As String
        Return AgentVersion
    End Function

    Private Function AssemblyVersionString() As String
        Try
            Dim v As Version = Reflection.Assembly.GetExecutingAssembly().GetName().Version
            Return v.Major & "." & v.Minor & "." & v.Build
        Catch
            Return "0.0.0"
        End Try
    End Function

    ' Arsitektur OS dari variabel lingkungan Windows (ARM64 memakai emulasi x64 → Is64BitOperatingSystem
    ' tidak cukup): PROCESSOR_ARCHITEW6432 (proses 32-bit di OS 64-bit) → PROCESSOR_ARCHITECTURE.
    Private Function OsArch() As String
        Dim a As String = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432")
        If String.IsNullOrEmpty(a) Then a = Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE")
        Select Case If(a, "").ToUpperInvariant()
            Case "AMD64" : Return "x64"
            Case "ARM64" : Return "arm64"
            Case "X86" : Return "x86"
            Case Else : Return If(Environment.Is64BitOperatingSystem, "x64", "x86")
        End Select
    End Function

    ' GUID perangkat (PR-12): dibuat sekali di %APPDATA%\GamaPrintAgent\device-id, bertahan lintas uninstall.
    Private _deviceId As String = Nothing

    Private Function DeviceId() As String
        If _deviceId IsNot Nothing Then Return _deviceId
        Dim p As String = AppPaths.DeviceIdPath()
        Try
            If File.Exists(p) Then
                Dim g As Guid
                If Guid.TryParse(File.ReadAllText(p).Trim(), g) Then
                    _deviceId = g.ToString("D")
                    Return _deviceId
                End If
            End If
        Catch
        End Try
        Dim fresh As String = Guid.NewGuid().ToString("D")
        Try
            File.WriteAllText(p, fresh & Environment.NewLine, New UTF8Encoding(False))
        Catch ex As Exception
            Console.WriteLine("device-id tidak bisa disimpan: " & ex.Message)
        End Try
        _deviceId = fresh
        Return _deviceId
    End Function

    Private _listener As HttpListener = Nothing
    Private _instanceMutex As Mutex = Nothing

    <STAThread()>
    Sub Main()
        ' Velopack: tangani lifecycle install/update — HARUS paling awal (saat dipanggil installer/updater
        ' ia memproses arg lalu keluar). Tanpa baris ini, install/auto-update tak berjalan benar.
        '
        ' DA-04 (b), papan gamapos-go-2 `board-desktop-app`: pasang otomatis bawaan Velopack saat program
        ' dinyalakan DIMATIKAN. Bawaannya menyala dan berjalan di sini — SEBELUM pemeriksaan agen kedua —
        ' sehingga exe agen mana pun yang dinyalakan memasang paket terunduh dan Update.exe mematikan
        ' semua program dari folder pemasangan. Pemasangan kini hanya lewat Updater.TryApplyWhenSafe.
        Dim restartedByUpdater As Boolean = False
        Dim firstRun As Boolean = False
        Dim lifecycle As VelopackApp = VelopackApp.Build()
        lifecycle.SetAutoApplyOnStartup(False)
        lifecycle.OnRestarted(Sub(installed As SemanticVersion)
                                  restartedByUpdater = True
                                  Updater.MarkRestartedByUpdater()
                              End Sub)
        ' Nyala pertama sesudah installer selesai (tanda VELOPACK_FIRSTRUN): dikenali untuk DA-11.
        lifecycle.OnFirstRun(Sub(installed As SemanticVersion) firstRun = True)
        ' Aplikasi dicopot (Update.exe menjalankan exe ini dengan --veloapp-uninstall dan menunggu paling lama
        ' 60 detik): catatan nyala otomatis dan folder data jendela (berisi login) dibuang; keduanya di luar
        ' folder pemasangan, jadi Velopack tidak menghapusnya. Kait ini TIDAK dipanggil saat Setup.exe
        ' dijalankan di atas pemasangan lama (catatan Velopack mesin uji: hanya --veloapp-install), jadi
        ' login selamat di sana. Pemetaan printer (%APPDATA%) sengaja tidak dibuang.
        lifecycle.OnBeforeUninstallFastCallback(Sub(installed As SemanticVersion)
                                                    AutoStart.Disable()
                                                    SharedInstall.RemoveWindowData(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                                                   TimeSpan.FromSeconds(20))
                                                End Sub)
        lifecycle.Run()
        If restartedByUpdater OrElse firstRun Then ShellIcons.Refresh()   ' ikon paket baru langsung tampil

        ' DA-11: ikon GamaPOS menunjuk exe agen. Dinyalakan tanpa tanda (klik ikon, atau nyala pertama
        ' sesudah installer) → exe jendela ikut dinyalakan, juga bila proses ini agen kedua. Nyala
        ' otomatis Windows, nyala ulang sesudah pembaruan, agen yang dinyalakan jendela (DA-31), dan kait
        ' Velopack tidak membuka jendela.
        ' Tanpa exe jendela di folder ini (paket tanpa jendela) keputusannya selalu "tidak" dan tidak
        ' ada yang berubah dari sebelumnya. Seluruh aturannya: WindowLaunchGate.DecideWindowLaunch.
        Dim windowInstalled As Boolean = WindowLauncher.IsWindowInstalled()
        Dim windowDecision As WindowLaunchDecision = WindowLaunchGate.DecideWindowLaunch(New WindowLaunchFacts With {
            .WindowInstalled = windowInstalled,
            .CommandLineArgs = Environment.GetCommandLineArgs(),
            .RestartedByUpdater = restartedByUpdater,
            .FirstRun = firstRun})

        ' Single-instance (per sesi user): cegah dua agent rebutan port 9111 + file log.
        Dim createdNew As Boolean = False
        _instanceMutex = New Mutex(True, SharedInstall.AgentInstanceMutexName, createdNew)
        If Not createdNew Then
            ' Sudah ada agen: proses ini tidak pernah memasang pembaruan dan tidak menulis ke log agen
            ' (berkasnya dipegang agen pertama). Yang dikerjakannya hanya membuka jendela bila ia
            ' dinyalakan klik ikon (DA-11), lalu keluar. Bila jendela tidak bisa dinyalakan, satu baris
            ' ditulis ke berkas tersendiri (WindowLauncher.LaunchFromSecondInstance) supaya ikon yang
            ' "tidak membuka apa-apa" meninggalkan jejak.
            If WindowLaunchGate.ShouldOpenWindow(windowDecision) Then WindowLauncher.LaunchFromSecondInstance()
            Return
        End If

        AppPaths.SetupLogging()   ' Console.WriteLine → file log (WinExe tak punya jendela console)
        If windowInstalled Then Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") & " Window: " & windowDecision.ToString())

        Updater.MarkPrimaryInstance()
        ' Satu-satunya argumen baris perintah yang dibaca agen: versi yang dititipkan proses sebelumnya
        ' saat menyerahkan pemasangan ke Velopack ("--update-attempted=<versi>"). Dibaca sesudah kunci
        ' agen tunggal, jadi agen kedua dan agen yang dinyalakan tanpa argumen berperilaku seperti dulu.
        Updater.NoteCommandLine(Environment.GetCommandLineArgs())

        ' DA-11 + DA-04 (c), SATU panggilan dengan urutan yang teruji (UpdateApplyRequest.RunPrimaryStartup,
        ' ci/SchemaGateTests): jendela dinyalakan lebih dulu bila keputusannya "buka"; hasilnya dibawa
        ' sebagai fakta syarat pasang; baru sesudah itu pintu pasang ditanya. Agen yang berhasil menyalakan
        ' jendela TIDAK memasang pada nyala ini (jawabannya WindowOpenedAtStartup, tanpa membaca daftar
        ' proses dan tanpa menunggu 3 detik) — paket terunduh menunggu, bukan terpasang pada klik ikon itu
        ' dan menutup jendelanya (DA-21). Tanpa jendela (nyala otomatis Windows, paket tanpa jendela): agen
        ' pertama yang baru menyala memasang paket terunduh SEKARANG bila syaratnya terpenuhi, tanpa
        ' menunggu 10 menit; proses lalu berakhir di dalam panggilan ini dan Velopack menyalakan versi baru.
        ' Jangan memanggil pintu pasang atau menyalakan jendela di luar panggilan ini: permintaan pasang
        ' saat menyala memang tidak bisa dibuat dari sini.
        UpdateApplyRequest.RunPrimaryStartup(windowDecision, AddressOf WindowLauncher.Launch, AddressOf Updater.TryApplyWhenSafe)

        ' DA-45 (papan gamapos-go-2 `board-desktop-app`; P-1202): Setup.exe yang dijalankan di atas agen
        ' terpasang mengosongkan %LOCALAPPDATA%\GamaPrintAgent, termasuk printers.json. Bila printers.json
        ' tidak ada dan salinannya di %APPDATA%\GamaPrintAgent layak dipakai, pulihkan SEKARANG; bila ada,
        ' salinan disamakan. Letaknya disengaja: sesudah lifecycle.Run() (kait Velopack --veloapp-* berakhir
        ' di sana dan tidak pernah sampai ke sini), sesudah kunci agen tunggal (agen kedua tidak menyentuh
        ' berkas), sesudah pintu pasang pembaruan (proses yang menyerahkan diri ke Update.exe tidak perlu
        ' memulihkan; versi baru yang dinyalakannya melakukannya), dan SEBELUM StartServer — pembaca pertama
        ' printers.json (Printers.ConfigSummary) dan pendengar HTTP. Tidak pernah melempar galat.
        Printers.SyncConfigBackupAtStartup()

        ' Daftar auto-start (HKCU Run) — agent jalan otomatis tiap login user. Dengan exe jendela di
        ' paket, catatannya diberi tanda --autostart supaya masuk Windows tidak membuka jendela (DA-11).
        AutoStart.Enable(windowInstalled)
        RecipeCatalog.Load()      ' PR-12: benih → salinan terakhir-berhasil; server disegarkan oleh timer tray
        Application.EnableVisualStyles()
        Application.SetCompatibleTextRenderingDefault(False)

        ' Start server DI SINI (bukan di constructor TrayContext) → kalau gagal, keluar BERSIH sebelum
        ' masuk message loop. (ExitThread di constructor tak ter-hook ThreadExit → zombie.)
        If Not StartServer() Then
            MessageBox.Show(
                "Gagal memulai Gama Print Agent." & Environment.NewLine &
                "Port 9111 mungkin dipakai aplikasi lain, atau perlu izin." & Environment.NewLine &
                "Lihat log: " & AppPaths.LogDir(),
                "Gama Print Agent", MessageBoxButtons.OK, MessageBoxIcon.Error)
            Return
        End If

        Application.Run(New TrayContext())   ' message loop + ikon tray; server HTTP di thread BG
    End Sub

    ' Mulai HttpListener. Return True bila sukses. Tanpa Console.ReadLine (WinExe tak punya console);
    ' kegagalan dilaporkan via return → TrayContext tampilkan MessageBox + keluar.
    Friend Function StartServer() As Boolean
        Try
            _listener = New HttpListener()
            _listener.Prefixes.Add(Prefix)
            _listener.Start()
        Catch ex As Exception
            Console.WriteLine("Gagal start HttpListener: " & ex.Message)
            Console.WriteLine("Jika 'Access is denied', jalankan sekali sebagai Administrator:")
            Console.WriteLine("  netsh http add urlacl url=" & Prefix & " user=" & Environment.UserName)
            Return False
        End Try

        Console.WriteLine("Gama Print Agent v" & AgentVersion & " listening on " & Prefix)
        Console.WriteLine("Endpoints: GET /health | GET /printers | GET /recipes | POST /print | POST /print/test | POST /printers/config | POST /setup/printer | GET /setup/status | POST /setup/cancel | POST /catalog/refresh")
        Console.WriteLine("Katalog resep: versi " & RecipeCatalog.Version() & " (" & RecipeCatalog.Source() & ") | deviceId " & DeviceId() & " | " & OsArch())
        Console.WriteLine(Printers.ConfigSummary())
        ' Bila proses sebelumnya mati saat cetak (default printer Windows belum dikembalikan), pulihkan.
        Printers.RestoreDefaultPrinterIfNeeded()
        Return True
    End Function

    ' Loop accept request — dijalankan TrayContext di thread background.
    Friend Sub RunAcceptLoop()
        While _listener IsNot Nothing AndAlso _listener.IsListening
            Dim ctx As HttpListenerContext = Nothing
            Try
                ctx = _listener.GetContext()
            Catch
                Exit While
            End Try

            ' GET/OPTIONS ringan → inline (selalu responsif). POST (berpotensi lambat/hang) → thread pool;
            ' pencetakan nyata tetap di-serialize via lock di Printers.
            If ctx.Request.HttpMethod.ToUpperInvariant() = "POST" Then
                ThreadPool.QueueUserWorkItem(Sub() SafeHandle(ctx))
            Else
                SafeHandle(ctx)
            End If
        End While
    End Sub

    Friend Sub StopServer()
        Try
            If _listener IsNot Nothing Then
                _listener.Stop()
                _listener.Close()
            End If
        Catch
        End Try
    End Sub

    ' Rincian teknis untuk "Salin info untuk bantuan" di jendela Status (P-626).
    Friend Function ListenPrefix() As String
        Return Prefix
    End Function

    Friend Function DeviceIdString() As String
        Return DeviceId()
    End Function

    Friend Function OsArchString() As String
        Return OsArch()
    End Function

    ' Bungkus HandleRequest + penangan error (dipakai inline & di thread pool).
    Private Sub SafeHandle(ctx As HttpListenerContext)
        Try
            HandleRequest(ctx)
        Catch ex As Exception
            Console.WriteLine("ERROR: " & ex.Message)
            Try
                WriteJson(ctx, 500, "{""ok"":false,""error"":""INTERNAL"",""message"":" & JsonString(ex.Message) & "}")
            Catch
                ' abaikan kegagalan saat menulis response error
            End Try
        End Try
    End Sub

    Private Sub HandleRequest(ctx As HttpListenerContext)
        Dim req As HttpListenerRequest = ctx.Request
        Dim method As String = req.HttpMethod.ToUpperInvariant()
        Dim path As String = req.Url.AbsolutePath.TrimEnd("/"c).ToLowerInvariant()
        If path.Length = 0 Then path = "/"

        Console.WriteLine($"{DateTime.Now:HH:mm:ss}  {method} {req.Url.AbsolutePath}")

        ' CORS preflight
        If method = "OPTIONS" Then
            WriteResponse(ctx, 204, "", "")
            Return
        End If

        ' Gerbang Origin SISI-SERVER: CORS hanya memblokir browser MEMBACA respons, bukan mencegah
        ' request diproses → endpoint state-changing (POST) rentan CSRF lintas-origin. Tolak origin terlarang.
        If method = "POST" Then
            Dim reqOrigin As String = req.Headers("Origin")
            If Not String.IsNullOrEmpty(reqOrigin) AndAlso Not IsOriginAllowed(reqOrigin) Then
                WriteJson(ctx, 403, "{""ok"":false,""error"":""FORBIDDEN_ORIGIN""}")
                Return
            End If
        End If

        Select Case method & " " & path

            Case "GET /health"
                ' Field lama tetap. Parser/formatter dormant tidak boleh teriklankan
                ' sebagai kemampuan cetak v2 sebelum uji Windows/printer dan rilis.
                Dim health As New Dictionary(Of String, Object) From {
                    {"ok", True}, {"agentVersion", AgentVersion}, {"schemaVersion", SchemaVersion}, {"mode", "spike"},
                    {"deviceId", DeviceId()}, {"osArch", OsArch()},
                    {"catalogVersion", RecipeCatalog.Version()}, {"catalogSource", RecipeCatalog.Source()}}
                For Each capability As KeyValuePair(Of String, Object) In HealthPrintCapabilities()
                    health.Add(capability.Key, capability.Value)
                Next
                WriteJson(ctx, 200, JsonConvert.SerializeObject(health))

            Case "GET /recipes"
                ' PR-12 / P-573: model yang benar-benar dikenal agent ini (gerbang fakta tombol Pasang Otomatis).
                WriteJson(ctx, 200, RecipeCatalog.RecipesJson())

            Case "POST /catalog/refresh"
                ' Segarkan katalog sekarang (tray juga melakukannya berkala). Body opsional {url} loopback (smoke).
                WriteJson(ctx, 200, RecipeCatalog.RefreshJson(ReadBody(req)))

            Case "GET /printers"
                ' Printer terpasang + peta role (printers.json) + default Windows.
                WriteJson(ctx, 200, Printers.StatusJson())

            Case "POST /print"
                MarkActivity()
                Dim body As String
                Try
                    body = ReadBody(req)
                Catch ex As Exception
                    WriteJson(ctx, 413, "{""ok"":false,""error"":""PAYLOAD_TOO_LARGE""}")
                    Return
                End Try
                ' Payload berisi PII tenant → JANGAN persist by default. Hanya bila debug di-opt-in.
                If DebugJobsEnabled() Then
                    Try
                        SaveJob(body)   ' debug-only; gagal-tulis tak menggagalkan cetak
                    Catch
                    End Try
                End If
                Dim reply As String = Dispatch(body)
                RecordPrintReply(body, reply)   ' P-626: waktu + peran + hasil saja, untuk jendela Status
                WriteJson(ctx, 200, reply)

            Case "POST /print/test"
                MarkActivity()
                ' Tanpa body = perilaku lama (PDF, PrintToFile). Body {printerRole} (PR-12/PR-14): cetak halaman
                ' uji ke printer PERAN lewat jalur cetak yang sama — bukti nyata "printer nota ini bekerja".
                Dim role As String = Nothing
                Dim tbody As String = ReadBody(req)
                If Not String.IsNullOrWhiteSpace(tbody) Then
                    Try
                        role = JObject.Parse(tbody).Value(Of String)("printerRole")
                    Catch
                        WriteJson(ctx, 200, "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""Body harus { ""printerRole"": ""CASHIER"" } atau kosong.""}")
                        Return
                    End Try
                End If
                If String.IsNullOrWhiteSpace(role) Then
                    Dim pdf As String = Nothing
                    Printers.Serialize(Sub() pdf = PrintTestPage())
                    Console.WriteLine("   printed -> " & pdf)
                    WriteJson(ctx, 200, $"{{""ok"":true,""printed"":{JsonString(pdf)}}}")
                Else
                    Dim target As String = Printers.Resolve(role.Trim().ToUpperInvariant())
                    If String.IsNullOrEmpty(target) Then
                        WriteJson(ctx, 200, "{""ok"":false,""error"":""ROLE_UNMAPPED"",""message"":""Belum ada printer yang dipilih untuk peran " & role.Trim().ToUpperInvariant() & ".""}")
                    Else
                        Try
                            Printers.Serialize(Sub() PrintTestPageTo(target))
                            Console.WriteLine("   test page -> " & target & " (" & role & ")")
                            RecordPrint(role, True, "")
                            WriteJson(ctx, 200, "{""ok"":true,""printer"":" & JsonString(target) & ",""role"":" & JsonString(role.Trim().ToUpperInvariant()) & "}")
                        Catch ex As Exception
                            Console.WriteLine("   PRINT_FAILED (test): " & ex.Message)
                            RecordPrint(role, False, "PRINT_FAILED")
                            WriteJson(ctx, 200, "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}")
                        End Try
                    End If
                End If

            Case "POST /printers/config"
                WriteJson(ctx, 200, Printers.SaveConfig(ReadBody(req)))

            Case "POST /setup/printer"
                ' Pasang driver + setting printer OTOMATIS (recipe per model). Body: {"model":"TM-U220"}.
                ' Async: memulai di background & langsung balas {state:"running"}.
                WriteJson(ctx, 200, PrinterSetup.HandleSetup(ReadBody(req)))

            Case "GET /setup/status"
                ' Status pemasangan terkini (dipoll web sampai done/failed; waiting_printer = menunggu printer, P-592).
                WriteJson(ctx, 200, PrinterSetup.StatusJson())

            Case "POST /setup/cancel"
                ' P-592: batalkan menunggu printer / pemasangan yang sedang berjalan → {ok, state, cancelled}.
                WriteJson(ctx, 200, PrinterSetup.HandleCancel())

            Case Else
                WriteJson(ctx, 404, "{""ok"":false,""error"":""NOT_FOUND""}")

        End Select
    End Sub

    ' Deserialize amplop job JSON lalu dispatch sesuai jobType. Mengembalikan body JSON response.
    Private Function Dispatch(body As String) As String
        ' Schema 2 harus memilih parser/formatter tersendiri. Jangan biarkan
        ' payload v2 bernama cashier_receipt jatuh ke formatter v1 (yang akan
        ' membaca field berbeda dan dapat mencetak total nol/salah).
        Dim schemaResult As String = RoutePrintSchema(body, MaxPrintSchema)
        If schemaResult = "V2" Then Return DispatchV2(body)
        If schemaResult <> "V1" Then
            If schemaResult = "BAD_PAYLOAD" Then
                Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""JSON nota tidak sah.""}"
            End If
            Return "{""ok"":false,""error"":""UNSUPPORTED_SCHEMA"",""message"":""Versi nota belum didukung oleh agent ini.""}"
        End If
        Dim job As PrintJob = Nothing
        Try
            job = JsonConvert.DeserializeObject(Of PrintJob)(body)
        Catch ex As Exception
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":" & JsonString(ex.Message) & "}"
        End Try

        If job Is Nothing OrElse String.IsNullOrEmpty(job.jobType) Then
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""jobType kosong""}"
        End If

        Select Case job.jobType.ToLowerInvariant()

            Case "cashier_receipt"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As CashierReceiptPayload = job.payload.ToObject(Of CashierReceiptPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintCashierReceipt(job.store, p))
                    Console.WriteLine("   printed cashier_receipt " & If(p.rcptNo, ""))
                    Return "{""ok"":true,""jobType"":""cashier_receipt"",""rcptNo"":" & JsonString(If(p.rcptNo, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "kasbon_receipt"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As KasbonReceiptPayload = job.payload.ToObject(Of KasbonReceiptPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintKasbonReceipt(job.store, p))
                    Console.WriteLine("   printed kasbon_receipt " & If(p.rcptNo, ""))
                    Return "{""ok"":true,""jobType"":""kasbon_receipt"",""rcptNo"":" & JsonString(If(p.rcptNo, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "split_receipt"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As SplitReceiptPayload = job.payload.ToObject(Of SplitReceiptPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintSplitReceipt(job.store, p))
                    Console.WriteLine("   printed split_receipt " & If(p.rcptNo, ""))
                    Return "{""ok"":true,""jobType"":""split_receipt"",""rcptNo"":" & JsonString(If(p.rcptNo, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "return_note"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As ReturnReceiptPayload = job.payload.ToObject(Of ReturnReceiptPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintReturnReceipt(p))
                    Console.WriteLine("   printed return_note " & If(p.rcptNo, ""))
                    Return "{""ok"":true,""jobType"":""return_note"",""rcptNo"":" & JsonString(If(p.rcptNo, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "receivable_proof"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As ReceivableProofPayload = job.payload.ToObject(Of ReceivableProofPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintReceivableProof(job.store, p))
                    Console.WriteLine("   printed receivable_proof " & If(p.custId, ""))
                    Return "{""ok"":true,""jobType"":""receivable_proof"",""custId"":" & JsonString(If(p.custId, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "salary_slip", "bpjs_slip"
                ' Template slip daftar-nominal identik; beda hanya teks header (dikirim web di payload).
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As AmountListSlipPayload = job.payload.ToObject(Of AmountListSlipPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintAmountListSlip(p))
                    Console.WriteLine("   printed " & job.jobType)
                    Return "{""ok"":true,""jobType"":" & JsonString(job.jobType) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "receivable_selected"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As ReceivableSelectedPayload = job.payload.ToObject(Of ReceivableSelectedPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintReceivableSelected(job.store, p))
                    Console.WriteLine("   printed receivable_selected " & If(p.custId, ""))
                    Return "{""ok"":true,""jobType"":""receivable_selected"",""custId"":" & JsonString(If(p.custId, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "receivable_selected_card"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As ReceivableSelectedCardPayload = job.payload.ToObject(Of ReceivableSelectedCardPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintReceivableSelectedCard(job.store, p))
                    Console.WriteLine("   printed receivable_selected_card " & If(p.custId, ""))
                    Return "{""ok"":true,""jobType"":""receivable_selected_card"",""custId"":" & JsonString(If(p.custId, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "receivable_paidoff"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As ReceivablePaidOffPayload = job.payload.ToObject(Of ReceivablePaidOffPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintReceivablePaidOff(job.store, p))
                    Console.WriteLine("   printed receivable_paidoff " & If(p.custId, ""))
                    Return "{""ok"":true,""jobType"":""receivable_paidoff"",""custId"":" & JsonString(If(p.custId, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "receivable_redeem"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As ReceivableRedeemPayload = job.payload.ToObject(Of ReceivableRedeemPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintReceivableRedeem(job.store, p))
                    Console.WriteLine("   printed receivable_redeem " & If(p.custId, ""))
                    Return "{""ok"":true,""jobType"":""receivable_redeem"",""custId"":" & JsonString(If(p.custId, "")) & "}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "delivery_order"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As DeliveryOrderPayload = job.payload.ToObject(Of DeliveryOrderPayload)()
                    WithRolePrinter(job.printerRole, Sub() PrintDeliveryOrder(job.store, p))
                    Console.WriteLine("   printed delivery_order")
                    Return "{""ok"":true,""jobType"":""delivery_order""}"
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "qr_item_label"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As QrItemLabelPayload = job.payload.ToObject(Of QrItemLabelPayload)()
                    Dim outcome As QrPrintOutcome = Nothing
                    Printers.Serialize(Sub() outcome = PrintQrItemLabel(p))   ' serialize cetak; targeting via PrinterSettings.PrinterName (QRLABEL)
                    Console.WriteLine("   printed qr_item_label " & If(p.itemId, "") & " -> " & outcome.Printer & If(outcome.FellBackToDefault, " (default Windows, QRLABEL belum dipetakan)", ""))
                    Return QrResultJson("qr_item_label", "itemId", If(p.itemId, ""), outcome)
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case "qr_invoice"
                If job.payload Is Nothing Then
                    Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""payload kosong""}"
                End If
                Try
                    Dim p As QrInvoicePayload = job.payload.ToObject(Of QrInvoicePayload)()
                    Dim outcome As QrPrintOutcome = Nothing
                    Printers.Serialize(Sub() outcome = PrintQrInvoice(p))
                    Console.WriteLine("   printed qr_invoice " & If(p.invoiceNo, "") & " -> " & outcome.Printer & If(outcome.FellBackToDefault, " (default Windows, QRLABEL belum dipetakan)", ""))
                    Return QrResultJson("qr_invoice", "invoiceNo", If(p.invoiceNo, ""), outcome)
                Catch ex As Exception
                    Console.WriteLine("   PRINT_FAILED: " & ex.Message)
                    Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":" & JsonString(ex.Message) & "}"
                End Try

            Case Else
                Return "{""ok"":false,""error"":""UNSUPPORTED_JOBTYPE"",""message"":" & JsonString(job.jobType) & "}"

        End Select
    End Function

    ' Semua keluarga v2 tetap tidak terjangkau saat /health schema 1.
    Private Function DispatchV2(body As String) As String
        Dim root As JObject
        Try
            root = JObject.Parse(body, New JsonLoadSettings With {
                .DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error})
        Catch
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""JSON v2 tidak sah.""}"
        End Try
        Dim kind As JToken = root("jobType")
        Dim family As String = SelectV2Family(If(kind IsNot Nothing AndAlso kind.Type = JTokenType.String, CStr(kind), ""))
        Select Case family
            Case "SALE"
                Return DispatchSaleV2(body)
            Case "RECEIVABLE"
                Return DispatchReceivableV2(body)
            Case "RETURN"
                Return DispatchReturnV2(body)
            Case "DELIVERY"
                Return DispatchDeliveryNoteV2(body)
            Case Else
                Return "{""ok"":false,""error"":""UNSUPPORTED_JOBTYPE"",""message"":""Jenis nota v2 belum didukung.""}"
        End Select
    End Function

    ' Rute ini tetap tidak terjangkau saat /health mengiklankan schema 1.
    ' Parser v2 memeriksa seluruh uang/aktor sebelum printer dipilih; v1
    ' tetap masuk formatter lama tanpa perubahan data atau bentuk respons.
    Private Function DispatchSaleV2(body As String) As String
        Dim root As JObject
        Try
            root = ParseSaleV2(body)
        Catch ex As Exception
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""Nota v2 tidak sah.""}"
        End Try
        Try
            Dim kind As String = CStr(root("jobType"))
            Dim receiptNo As String = CStr(root("payload")("receiptNo"))
            WithRolePrinter(CStr(root("printerRole")), Sub() PrintSaleV2Receipt(root))
            Return "{""ok"":true,""jobType"":" & JsonString(kind) & ",""rcptNo"":" & JsonString(receiptNo) & "}"
        Catch ex As Exception
            ' Jangan mengembalikan metadata nota ke log/respons galat.
            Console.WriteLine("   PRINT_FAILED v2: " & ex.GetType().Name)
            Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":""Cetak nota v2 gagal.""}"
        End Try
    End Function

    Private Function DispatchReceivableV2(body As String) As String
        Dim root As JObject
        Try
            root = ParseReceivableV2(body)
        Catch
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""Bukti piutang v2 tidak sah.""}"
        End Try
        Try
            Dim kind As String = CStr(root("jobType"))
            Dim transactionID As String = CStr(root("payload")("transactionId"))
            WithRolePrinter(CStr(root("printerRole")), Sub() PrintReceivableV2Receipt(root))
            Return "{""ok"":true,""jobType"":" & JsonString(kind) & ",""transactionId"":" & JsonString(transactionID) & "}"
        Catch ex As Exception
            Console.WriteLine("   PRINT_FAILED v2: " & ex.GetType().Name)
            Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":""Cetak bukti piutang v2 gagal.""}"
        End Try
    End Function

    Private Function DispatchReturnV2(body As String) As String
        Dim root As JObject
        Try
            root = ParseReturnV2(body)
        Catch
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""Retur v2 tidak sah.""}"
        End Try
        Try
            Dim transactionID As String = CStr(root("payload")("transactionId"))
            WithRolePrinter(CStr(root("printerRole")), Sub() PrintReturnV2Receipt(root))
            Return "{""ok"":true,""jobType"":""return_note"",""transactionId"":" & JsonString(transactionID) & "}"
        Catch ex As Exception
            Console.WriteLine("   PRINT_FAILED v2: " & ex.GetType().Name)
            Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":""Cetak retur v2 gagal.""}"
        End Try
    End Function

    ' P-645 (CO-11): surat jalan v2. Seluruh halaman/salinan direncanakan dan
    ' diperiksa sebelum printer peran dipilih; galat layout = tanpa kertas.
    Private Function DispatchDeliveryNoteV2(body As String) As String
        Dim root As JObject
        Try
            root = ParseDeliveryNoteV2(body)
        Catch
            Return "{""ok"":false,""error"":""BAD_PAYLOAD"",""message"":""Surat jalan v2 tidak sah.""}"
        End Try
        Try
            Dim deliveryNo As String = CStr(root("payload")("doNo"))
            Dim sequence As List(Of List(Of String)) = PlanDeliveryNoteV2(root)
            WithRolePrinter(CStr(root("printerRole")), Sub() PrintDeliveryNoteV2(sequence))
            Return "{""ok"":true,""jobType"":""delivery_note"",""doNo"":" & JsonString(deliveryNo) & "}"
        Catch ex As Exception
            Console.WriteLine("   PRINT_FAILED v2: " & ex.GetType().Name)
            Return "{""ok"":false,""error"":""PRINT_FAILED"",""message"":""Cetak surat jalan v2 gagal.""}"
        End Try
    End Function

    ' Balasan cetak label QR (P-592): field lama tetap (ok, jobType, itemId/invoiceNo); aditif `printer`
    ' (antrean yang dipakai) + `warning:"ROLE_UNMAPPED"` & `message` bila jatuh ke default Windows.
    Private Function QrResultJson(jobType As String, idKey As String, idVal As String, outcome As QrPrintOutcome) As String
        Dim o As New Dictionary(Of String, Object) From {
            {"ok", True}, {"jobType", jobType}, {idKey, idVal}, {"printer", If(outcome Is Nothing, "", outcome.Printer)}}
        If outcome IsNot Nothing AndAlso outcome.FellBackToDefault Then
            o("warning") = "ROLE_UNMAPPED"
            o("message") = "Printer label belum dipilih di komputer ini — label dicetak ke printer default Windows '" & outcome.Printer & "'. Pilih printer label di Pengaturan → Printer."
        End If
        Return JsonConvert.SerializeObject(o)
    End Function

    Private Const MaxBodyBytes As Long = 1024L * 1024L   ' 1 MB — cukup utk nota terbesar; cegah OOM/DoS

    ' Baca body dengan BATAS ukuran (buffered) → tolak body raksasa walau Content-Length berbohong.
    Private Function ReadBody(req As HttpListenerRequest) As String
        If Not req.HasEntityBody Then Return ""
        If req.ContentLength64 > MaxBodyBytes Then Throw New Exception("PAYLOAD_TOO_LARGE")
        Dim buf(8191) As Byte
        Dim total As Long = 0
        Using ms As New MemoryStream()
            Dim n As Integer
            Do
                n = req.InputStream.Read(buf, 0, buf.Length)
                If n <= 0 Then Exit Do
                total += n
                If total > MaxBodyBytes Then Throw New Exception("PAYLOAD_TOO_LARGE")
                ms.Write(buf, 0, n)
            Loop
            ' P-621: JSON selalu UTF-8 (RFC 8259). ContentEncoding tanpa charset
            ' jatuh ke ANSI Windows dan merusak É/Ñ; web lama tidak mengirim charset.
            Return New UTF8Encoding(False).GetString(ms.ToArray())
        End Using
    End Function

    ' Penyimpanan payload mentah ke jobs/ berisi PII tenant → DEFAULT OFF. Aktifkan HANYA utk
    ' diagnostik via env GAMA_AGENT_DEBUG_JOBS=1 atau file 'debug.flag' di folder data (%LOCALAPPDATA%).
    Private Function DebugJobsEnabled() As Boolean
        If String.Equals(Environment.GetEnvironmentVariable("GAMA_AGENT_DEBUG_JOBS"), "1", StringComparison.Ordinal) Then Return True
        Return File.Exists(AppPaths.DebugFlagPath())
    End Function

    Private Function SaveJob(body As String) As String
        Dim dir As String = AppPaths.JobsDir()
        PruneJobs(dir, 200)   ' rotasi: sisakan ~200 file debug terbaru (cegah tumbuh tanpa batas)
        Dim name As String = "job-" & DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") & "-" & Guid.NewGuid().ToString("N").Substring(0, 4) & ".json"
        Dim full As String = Path.Combine(dir, name)
        File.WriteAllText(full, body, New UTF8Encoding(False))
        Return full
    End Function

    ' Hapus file job lama, sisakan 'keep' terbaru.
    Private Sub PruneJobs(dir As String, keep As Integer)
        Try
            Dim files() As FileInfo = New DirectoryInfo(dir).GetFiles("job-*.json")
            If files.Length <= keep Then Return
            Array.Sort(files, Function(a As FileInfo, b As FileInfo) b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc))   ' terbaru dulu
            For i As Integer = keep To files.Length - 1
                Try
                    files(i).Delete()
                Catch
                End Try
            Next
        Catch
        End Try
    End Sub

    Private Sub WriteJson(ctx As HttpListenerContext, status As Integer, json As String)
        WriteResponse(ctx, status, json, "application/json")
    End Sub

    Private Sub WriteResponse(ctx As HttpListenerContext, status As Integer, body As String, contentType As String)
        Dim res As HttpListenerResponse = ctx.Response
        ' CORS: HANYA izinkan origin domain toko (gamapos.id) + localhost (dev) — BUKAN '*' →
        ' cegah situs web sembarang men-drive agent (drive-by print / enumerasi printer).
        Dim origin As String = ctx.Request.Headers("Origin")
        If IsOriginAllowed(origin) Then
            res.Headers("Access-Control-Allow-Origin") = origin
            res.Headers("Access-Control-Allow-Methods") = "GET, POST, OPTIONS"
            res.Headers("Access-Control-Allow-Headers") = "Content-Type"
            ' Private Network Access (Chrome): origin PUBLIK HTTPS → localhost butuh opt-in ini.
            res.Headers("Access-Control-Allow-Private-Network") = "true"
            res.Headers("Vary") = "Origin"
        End If
        res.StatusCode = status

        ' 204 (mis. CORS preflight): tanpa body / Content-Type.
        If status = 204 Then
            res.OutputStream.Close()
            Return
        End If

        res.ContentType = contentType
        Dim buffer As Byte() = Encoding.UTF8.GetBytes(body)
        res.ContentLength64 = buffer.LongLength
        res.OutputStream.Write(buffer, 0, buffer.Length)
        res.OutputStream.Close()
    End Sub

    ' Origin yang boleh akses agent: subdomain gamapos.id (HTTPS) + localhost/127.0.0.1 (dev).
    Private Function IsOriginAllowed(origin As String) As Boolean
        If String.IsNullOrEmpty(origin) Then Return False
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(origin.Trim(), UriKind.Absolute, u) Then Return False
        Dim host As String = u.Host.ToLowerInvariant()
        ' Cocokkan HOST persis (bukan StartsWith) → cegah bypass 'localhost.evil.com' / 'gamapos.id.evil.com'.
        If u.Scheme = "https" AndAlso (host = "gamapos.id" OrElse host.EndsWith(".gamapos.id", StringComparison.Ordinal)) Then Return True
        If host = "localhost" OrElse host = "127.0.0.1" Then Return True
        Return False
    End Function

    ' JSON string escaper minimal (cukup untuk path / pesan).
    Private Function JsonString(s As String) As String
        If s Is Nothing Then Return ChrW(34) & ChrW(34)
        Dim sb As New StringBuilder()
        sb.Append(ChrW(34))
        For Each ch As Char In s
            Select Case AscW(ch)
                Case 34 : sb.Append(ChrW(92)).Append(ChrW(34))   ' \"
                Case 92 : sb.Append(ChrW(92)).Append(ChrW(92))   ' \\
                Case 8 : sb.Append("\b")
                Case 9 : sb.Append("\t")
                Case 10 : sb.Append("\n")
                Case 12 : sb.Append("\f")
                Case 13 : sb.Append("\r")
                Case Else
                    If AscW(ch) < 32 Then
                        sb.Append("\u" & AscW(ch).ToString("x4"))
                    Else
                        sb.Append(ch)
                    End If
            End Select
        Next
        sb.Append(ChrW(34))
        Return sb.ToString()
    End Function

End Module
