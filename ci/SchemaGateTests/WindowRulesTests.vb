' Tahap 2 papan gamapos-go-2 board-desktop-app: aturan jendela GamaPOS percobaan
' (src/PosWindow/WindowRules.vb) — alamat yang boleh tampil, tautan tab baru, izin ke agen
' cetak, setelan uji, pengenal browser, pertanyaan troli saat menutup, dan pemulihan mesin
' browser. Semuanya fungsi murni: tidak ada jendela dan tidak ada WebView2 di uji ini. Bukti
' di mesin uji Windows = butir papan DA-12 sampai DA-23 dan DA-25.
'
' Berkas ini dibangun DUA kali: ci/SchemaGateTests (.NET 8) dan ci/UpdateGateNet48Tests
' (.NET Framework 4.8 = runtime jendela; pengurai System.Uri berbeda antar keduanya).
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Runtime.InteropServices

Module WindowRulesTests

    Private Const Staging As String = "staging.gamapos.id"
    ' Host produksi: hanya ditulis di uji ini, untuk membuktikan jendela percobaan menolaknya.
    Private Const Production As String = "app.gamapos.id"

    Friend Sub Run()
        CheckHosts()
        CheckMainHosts()
        CheckNavigation()
        CheckNewWindow()
        CheckExternalAddress()
        CheckPermission()
        CheckTestSettings()
        CheckStartUrl()
        CheckUserAgent()
        CheckTitle()
        CheckCartQuestion()
        CheckRecovery()
        CheckInstallOutcome()
        CheckFirstPageNote()
        CheckViewStartState()
        Console.WriteLine("Window rules (DA-10/15/16/17/22/23) on " & RuntimeInformation.FrameworkDescription &
                          ": address lock, trial fence (production host is not a window page, not a start address, never the primary host), title shows the shown page's host, new-tab links, loopback permission for the primary host only, test settings, staging-only default, user agent token, taskbar id, cart question, process recovery, WebView2 installer outcome (a real exit code never means 'still running'), first-page note (loaded only on a successful navigation) and view start state (ready and retry budget only after the page request succeeded) passed (no window, no WebView2).")
    End Sub

    Private Sub Fail(message As String)
        Throw New InvalidOperationException(message)
    End Sub

    Private Sub CheckHosts()
        For Each host In {"gamapos.id", "staging.gamapos.id", "app.gamapos.id", "STAGING.GAMAPOS.ID", "a.b.gamapos.id"}
            If Not IsGamaposHost(host) Then Fail("Host GamaPOS ditolak: " & host)
        Next
        For Each host In {"", "evilgamapos.id", "gamapos.id.evil.com", "gamapos.id.", ".gamapos.id", "staging..gamapos.id",
                          "gamapos.idx", "localhost", "gamapos", "id", "midtrans.com"}
            If IsGamaposHost(host) Then Fail("Host bukan GamaPOS diterima: " & host)
        Next
        If IsGamaposHost(Nothing) Then Fail("Host kosong diterima.")
        For Each host In {"midtrans.com", "app.midtrans.com", "app.sandbox.midtrans.com", "api.sandbox.midtrans.com"}
            If Not IsPaymentHost(host) Then Fail("Host halaman bayar ditolak: " & host)
        Next
        For Each host In {"midtrans.com.evil.com", "evilmidtrans.com", "gamapos.id", ""}
            If IsPaymentHost(host) Then Fail("Host bukan halaman bayar diterima: " & host)
        Next
    End Sub

    ' Pagar papan "dari mesin uji tidak pernah masuk produksi": di jendela PERCOBAAN yang boleh menjadi
    ' halaman utama hanya host alamat bawaan (staging) dan gamapos.id persis. Aturan "gamapos.id dan
    ' semua subdomainnya" disimpan untuk build rilis (DA-30) dan dikunci di sini juga.
    Private Sub CheckMainHosts()
        If Not TrialBuild Then Fail("Uji ini untuk jendela percobaan; versi rilis diatur di DA-30.")
        If DefaultStartUrl <> "https://" & DefaultStartHost & "/" OrElse DefaultStartHost <> Staging Then Fail("Host alamat bawaan tidak sama dengan alamat bawaan.")
        For Each host In {Staging, "STAGING.GAMAPOS.ID", "gamapos.id", "GamaPOS.id"}
            If Not IsMainHostAllowed(host, True) OrElse Not IsMainHost(host) Then Fail("Host halaman utama jendela percobaan ditolak: " & host)
        Next
        For Each host In {Production, "APP.GAMAPOS.ID", "daftar.gamapos.id", "wa.gamapos.id", "x.staging.gamapos.id", "a.b.gamapos.id",
                          "staging.gamapos.id.evil.example", "evilgamapos.id", "midtrans.com", "app.sandbox.midtrans.com", "localhost", ""}
            If IsMainHostAllowed(host, True) OrElse IsMainHost(host) Then Fail("Host ini bukan halaman utama jendela percobaan: " & host)
        Next
        If IsMainHostAllowed(Nothing, True) OrElse IsMainHostAllowed(Nothing, False) Then Fail("Host kosong diterima sebagai halaman utama.")
        ' Build rilis: gamapos.id dan semua subdomainnya; di luar itu tetap ditolak.
        For Each host In {Staging, "gamapos.id", Production, "daftar.gamapos.id", "a.b.gamapos.id"}
            If Not IsMainHostAllowed(host, False) Then Fail("Aturan build rilis menolak host GamaPOS: " & host)
        Next
        For Each host In {"evilgamapos.id", "gamapos.id.evil.example", "midtrans.com", "localhost", ""}
            If IsMainHostAllowed(host, False) Then Fail("Aturan build rilis menerima host di luar GamaPOS: " & host)
        Next
    End Sub

    Private Sub CheckNavigation()
        Dim cases As (Address As String, Expected As NavigationAction)() = {
            ("https://staging.gamapos.id/", NavigationAction.Allow),
            ("https://staging.gamapos.id", NavigationAction.Allow),
            ("HTTPS://STAGING.GAMAPOS.ID/pos/cashier", NavigationAction.Allow),
            ("https://staging.gamapos.id/pos/cashier?tab=2#bayar", NavigationAction.Allow),
            ("https://staging.gamapos.id:443/login", NavigationAction.Allow),
            ("https://staging.gamapos.id/login?email=kasir@toko.example", NavigationAction.Allow),
            ("https://staging.gamapos.id/cari?q=a\b", NavigationAction.Allow),
            ("https://gamapos.id/ketentuan", NavigationAction.Allow),
            ("https://gamapos.id/", NavigationAction.Allow),
            ("https://app.sandbox.midtrans.com/snap/v4/redirection/abc", NavigationAction.Allow),
            ("https://api.sandbox.midtrans.com/v2/token/rba/redirect/abc", NavigationAction.Allow),
            ("https://app.midtrans.com/snap/v4/redirection/abc", NavigationAction.Allow),
            ("about:blank", NavigationAction.Allow),
            ("about:blank#blocked", NavigationAction.Allow),
            ("blob:https://staging.gamapos.id/5f0c1d2e-0000-4000-8000-000000000000", NavigationAction.Allow),
            ("mailto:halo@gamapos.id", NavigationAction.Allow),
            ("tel:+62811000000", NavigationAction.Allow),
            ("http://staging.gamapos.id/", NavigationAction.OpenExternal),
            ("https://staging.gamapos.id:8443/", NavigationAction.OpenExternal),
            ("https://" & Production & "/login", NavigationAction.OpenExternal),
            ("https://" & Production & "/user-account/create?src=web-nav", NavigationAction.OpenExternal),
            ("HTTPS://APP.GAMAPOS.ID/", NavigationAction.OpenExternal),
            ("https://daftar.gamapos.id/", NavigationAction.OpenExternal),
            ("https://x.staging.gamapos.id/", NavigationAction.OpenExternal),
            ("https://evil.example/", NavigationAction.OpenExternal),
            ("https://gamapos.id.evil.example/", NavigationAction.OpenExternal),
            ("https://evilgamapos.id/", NavigationAction.OpenExternal),
            ("https://wa.me/62811000000?text=halo", NavigationAction.OpenExternal),
            ("https://github.com/GamaTriTunggal/gamapos-print-agent/releases/latest/download/GamaPrintAgent-win-Setup.exe", NavigationAction.OpenExternal),
            ("https://kasir@staging.gamapos.id/", NavigationAction.Block),
            ("https://staging.gamapos.id@evil.example/", NavigationAction.Block),
            ("https://staging.gamapos.id\@evil.example/", NavigationAction.Block),
            ("https://staging.gamapos.id%2eevil.example/", NavigationAction.Block),
            ("https://[::1]/", NavigationAction.Block),
            ("https://staging.gamapos.id /", NavigationAction.Block),
            ("about:srcdoc", NavigationAction.Block),
            ("edge://settings", NavigationAction.Block),
            ("chrome://version", NavigationAction.Block),
            ("file:///C:/Windows/win.ini", NavigationAction.Block),
            ("data:text/html,<b>x</b>", NavigationAction.Block),
            ("javascript:alert(1)", NavigationAction.Block),
            ("blob:https://evil.example/5f0c1d2e", NavigationAction.Block),
            ("blob:https://" & Production & "/5f0c1d2e", NavigationAction.Block),
            ("blob:null/5f0c1d2e", NavigationAction.Block),
            ("ftp://staging.gamapos.id/", NavigationAction.Block),
            ("ms-settings:printers", NavigationAction.Block),
            ("staging.gamapos.id", NavigationAction.Block),
            ("", NavigationAction.Block),
            ("   ", NavigationAction.Block)}
        For Each scenario In cases
            Dim actual As NavigationAction = ClassifyNavigation(scenario.Address)
            If actual <> scenario.Expected Then Fail("Navigasi '" & scenario.Address & "': " & actual.ToString() & " != " & scenario.Expected.ToString())
        Next
        If ClassifyNavigation(Nothing) <> NavigationAction.Block Then Fail("Navigasi tanpa alamat tidak ditolak.")
        ' Yang boleh menjadi halaman utama hanya https ke host halaman utama atau ke halaman bayar terdaftar.
        If IsAllowedTopLevel("https://evil.example/") OrElse IsAllowedTopLevel("http://staging.gamapos.id/") OrElse
           IsAllowedTopLevel("about:blank") OrElse IsAllowedTopLevel(Nothing) OrElse
           Not IsAllowedTopLevel("https://staging.gamapos.id/x") Then Fail("IsAllowedTopLevel salah.")
        ' Jendela percobaan: halaman produksi tidak pernah menjadi halaman jendela, juga bukan halaman
        ' yang dibuka lagi sesudah pemulihan (PosForm memakai fungsi yang sama untuk alamat terakhir).
        If IsAllowedTopLevel("https://" & Production & "/") OrElse IsAllowedTopLevel("https://" & Production & "/pos/cashier") Then
            Fail("Halaman produksi boleh menjadi halaman jendela percobaan.")
        End If
        If PaymentHostSuffixes.Length <> 1 OrElse PaymentHostSuffixes(0) <> "midtrans.com" Then
            Fail("Daftar halaman bayar berubah: sesuaikan uji ini bersama catatan DA-17.")
        End If
    End Sub

    Private Sub CheckNewWindow()
        Dim cases As (Address As String, UserInitiated As Boolean, Expected As NewWindowAction)() = {
            ("https://staging.gamapos.id/master-item", True, NewWindowAction.OpenInside),
            ("https://gamapos.id/ketentuan", True, NewWindowAction.OpenInside),
            ("https://" & Production & "/login", True, NewWindowAction.OpenExternal),
            ("https://daftar.gamapos.id/", True, NewWindowAction.OpenExternal),
            ("blob:https://" & Production & "/5f0c1d2e", True, NewWindowAction.Block),
            ("https://" & Production & "/login", False, NewWindowAction.Block),
            ("https://app.sandbox.midtrans.com/snap/v4/redirection/abc", True, NewWindowAction.OpenInside),
            ("blob:https://staging.gamapos.id/5f0c1d2e", True, NewWindowAction.OpenInside),
            ("https://wa.me/62811000000", True, NewWindowAction.OpenExternal),
            ("https://shopee.co.id/product/1/2", True, NewWindowAction.OpenExternal),
            ("http://staging.gamapos.id/master-item", True, NewWindowAction.OpenExternal),
            ("https://gamapos.id.evil.example/", True, NewWindowAction.OpenExternal),
            ("about:blank", True, NewWindowAction.Block),
            ("", True, NewWindowAction.Block),
            ("mailto:halo@gamapos.id", True, NewWindowAction.Block),
            ("javascript:alert(1)", True, NewWindowAction.Block),
            ("file:///C:/x.html", True, NewWindowAction.Block),
            ("https://kasir@staging.gamapos.id/", True, NewWindowAction.Block),
            ("https://staging.gamapos.id/master-item", False, NewWindowAction.Block),
            ("https://wa.me/62811000000", False, NewWindowAction.Block)}
        For Each scenario In cases
            Dim actual As NewWindowAction = ClassifyNewWindow(scenario.Address, scenario.UserInitiated)
            If actual <> scenario.Expected Then Fail("Tab baru '" & scenario.Address & "' (" & scenario.UserInitiated & "): " & actual.ToString() & " != " & scenario.Expected.ToString())
        Next
        If ClassifyNewWindow(Nothing, True) <> NewWindowAction.Block Then Fail("Tab baru tanpa alamat tidak ditolak.")
    End Sub

    Private Sub CheckExternalAddress()
        ' Hanya http/https berbentuk baku yang boleh diserahkan ke Windows.
        If ExternalBrowserAddress("https://wa.me/62811000000?text=halo") <> "https://wa.me/62811000000?text=halo" OrElse
           ExternalBrowserAddress("http://example.com") <> "http://example.com/" OrElse
           ExternalBrowserAddress("  https://example.com/a b") <> "" Then Fail("Alamat browser biasa salah.")
        For Each address In {"", "calc.exe", "C:\Windows\System32\calc.exe", "file:///C:/x", "ms-settings:printers", "mailto:a@b.c",
                             "javascript:alert(1)", "https://user:sandi@example.com/", "https://[::1]/", "https://2130706433/",
                             "https://127.0.0.1/", "http://192.168.1.1/", "http://127.1/", "http://0x7f.1/",
                             "\\server\share\x.exe", "https:/example.com", "https://"}
            If ExternalBrowserAddress(address) <> "" Then Fail("Alamat tidak aman diterima untuk browser biasa: " & address)
        Next
        If ExternalBrowserAddress(Nothing) <> "" Then Fail("Alamat kosong diterima untuk browser biasa.")
    End Sub

    Private Sub CheckPermission()
        Dim cases As (Kind As String, Origin As String, Primary As String, Expected As PermissionAnswer)() = {
            ("LoopbackNetwork", "https://staging.gamapos.id/", Staging, PermissionAnswer.Allow),
            ("LoopbackNetwork", "https://staging.gamapos.id", Staging, PermissionAnswer.Allow),
            ("LoopbackNetwork", "https://STAGING.gamapos.id/", Staging, PermissionAnswer.Allow),
            ("LoopbackNetwork", "https://gamapos.id/", "gamapos.id", PermissionAnswer.Allow),
            ("LoopbackNetwork", "https://app.gamapos.id/", Production, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://daftar.gamapos.id/", "daftar.gamapos.id", PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://app.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://x.staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "http://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://staging.gamapos.id:8443/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://app.sandbox.midtrans.com/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://staging.gamapos.id.evil.example/", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "", Staging, PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://staging.gamapos.id/", "", PermissionAnswer.LeaveDefault),
            ("LoopbackNetwork", "https://evil.example/", "evil.example", PermissionAnswer.LeaveDefault),
            ("LocalNetwork", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("loopbacknetwork", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("Camera", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("Microphone", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("Geolocation", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("Notifications", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("ClipboardRead", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("FileReadWrite", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("UnknownPermission", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("17", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault),
            ("", "https://staging.gamapos.id/", Staging, PermissionAnswer.LeaveDefault)}
        For Each scenario In cases
            Dim actual As PermissionAnswer = DecidePermission(scenario.Kind, scenario.Origin, scenario.Primary)
            If actual <> scenario.Expected Then
                Fail("Izin " & scenario.Kind & " dari '" & scenario.Origin & "' (utama " & scenario.Primary & "): " & actual.ToString())
            End If
        Next
        If DecidePermission(Nothing, Nothing, Nothing) <> PermissionAnswer.LeaveDefault Then Fail("Izin tanpa fakta dijawab.")
        If LocalNetworkChecksArgument <> "--enable-features=msWebViewAllowLocalNetworkAccessChecks" Then Fail("Saklar pemeriksaan jaringan lokal berubah.")
    End Sub

    Private Sub CheckTestSettings()
        Dim missing As WindowTestSettings = ParseTestSettings(Nothing)
        If missing.Present OrElse missing.StartUrl <> "" OrElse missing.SimulateMissingRuntime OrElse
           missing.LocalNetworkChecks OrElse missing.DevTools OrElse missing.FailViewStarts <> 0 OrElse missing.FailNavigations <> 0 Then Fail("Tanpa berkas setelan uji harus semua bawaan.")
        Dim empty As WindowTestSettings = ParseTestSettings("")
        If Not empty.Present OrElse empty.StartUrl <> "" OrElse empty.SimulateMissingRuntime OrElse empty.LocalNetworkChecks OrElse empty.DevTools OrElse
           empty.FailViewStarts <> 0 OrElse empty.FailNavigations <> 0 Then
            Fail("Berkas setelan uji kosong salah dibaca.")
        End If
        Dim text As String = ChrW(&HFEFF) & "# setelan uji" & vbCrLf &
            "  START_URL = https://staging.gamapos.id/pos/cashier  " & vbCrLf &
            vbCrLf &
            "simulate_missing_webview2=1" & vbLf &
            "local_network_checks = TRUE" & vbCr &
            "devtools=ya" & vbCrLf &
            "tidak_dikenal=1" & vbCrLf &
            "baris tanpa sama dengan" & vbCrLf &
            "=tanpa nama" & vbCrLf
        Dim parsed As WindowTestSettings = ParseTestSettings(text)
        If Not parsed.Present OrElse parsed.StartUrl <> "https://staging.gamapos.id/pos/cashier" OrElse
           Not parsed.SimulateMissingRuntime OrElse Not parsed.LocalNetworkChecks OrElse Not parsed.DevTools OrElse
           parsed.FailViewStarts <> 0 OrElse parsed.FailNavigations <> 0 Then
            Fail("Berkas setelan uji salah dibaca.")
        End If
        ' fail_view_starts: hanya bilangan bulat 1 sampai 10 yang ditulis dengan angka; selain itu
        ' tidak berlaku (0), supaya salah ketik tidak membuat jendela gagal dibuka terus-menerus.
        If MaxSimulatedStartFailures <> 10 Then Fail("Batas kegagalan buatan berubah.")
        For Each scenario In {
            (Line:="fail_view_starts=2", Expected:=2), (Line:="FAIL_VIEW_STARTS = 4 ", Expected:=4),
            (Line:="fail_view_starts=1", Expected:=1), (Line:="fail_view_starts=10", Expected:=10),
            (Line:="fail_view_starts=007", Expected:=7), (Line:="fail_view_starts=0", Expected:=0),
            (Line:="fail_view_starts=11", Expected:=0), (Line:="fail_view_starts=9999", Expected:=0),
            (Line:="fail_view_starts=99999999999", Expected:=0), (Line:="fail_view_starts=-1", Expected:=0),
            (Line:="fail_view_starts=+2", Expected:=0), (Line:="fail_view_starts=2.0", Expected:=0),
            (Line:="fail_view_starts=dua", Expected:=0), (Line:="fail_view_starts=ya", Expected:=0),
            (Line:="fail_view_starts=", Expected:=0), (Line:="fail_view_starts=2 3", Expected:=0),
            (Line:="#fail_view_starts=2", Expected:=0), (Line:="fail_view_start=2", Expected:=0)}
            Dim counted As WindowTestSettings = ParseTestSettings(scenario.Line)
            If counted.FailViewStarts <> scenario.Expected Then
                Fail("Setelan uji '" & scenario.Line & "' terbaca " & counted.FailViewStarts.ToString() & ", seharusnya " & scenario.Expected.ToString())
            End If
            If counted.SimulateMissingRuntime OrElse counted.LocalNetworkChecks OrElse counted.DevTools OrElse counted.StartUrl <> "" OrElse
               counted.FailNavigations <> 0 Then
                Fail("Setelan fail_view_starts mengubah setelan lain: " & scenario.Line)
            End If
        Next
        ' fail_navigations: aturan angka yang sama, setelan tersendiri (kegagalan buatan di tempat
        ' Navigate, sesudah komponen jadi); keduanya bisa diisi bersama tanpa saling mengubah.
        For Each scenario In {
            (Line:="fail_navigations=1", Expected:=1), (Line:="FAIL_NAVIGATIONS = 3 ", Expected:=3),
            (Line:="fail_navigations=10", Expected:=10), (Line:="fail_navigations=0", Expected:=0),
            (Line:="fail_navigations=11", Expected:=0), (Line:="fail_navigations=-1", Expected:=0),
            (Line:="fail_navigations=ya", Expected:=0), (Line:="fail_navigations=", Expected:=0),
            (Line:="#fail_navigations=1", Expected:=0), (Line:="fail_navigation=1", Expected:=0)}
            Dim counted As WindowTestSettings = ParseTestSettings(scenario.Line)
            If counted.FailNavigations <> scenario.Expected Then
                Fail("Setelan uji '" & scenario.Line & "' terbaca " & counted.FailNavigations.ToString() & ", seharusnya " & scenario.Expected.ToString())
            End If
            If counted.FailViewStarts <> 0 OrElse counted.SimulateMissingRuntime OrElse counted.LocalNetworkChecks OrElse counted.DevTools OrElse
               counted.StartUrl <> "" Then
                Fail("Setelan fail_navigations mengubah setelan lain: " & scenario.Line)
            End If
        Next
        Dim both As WindowTestSettings = ParseTestSettings("fail_view_starts=2" & vbLf & "fail_navigations=1")
        If both.FailViewStarts <> 2 OrElse both.FailNavigations <> 1 Then Fail("Dua setelan kegagalan buatan saling mengubah.")
        Dim off As WindowTestSettings = ParseTestSettings("simulate_missing_webview2=0" & vbLf & "local_network_checks=tidak" & vbLf &
                                                          "devtools=" & vbLf & "#devtools=1" & vbLf & "start_url=")
        If off.SimulateMissingRuntime OrElse off.LocalNetworkChecks OrElse off.DevTools OrElse off.StartUrl <> "" Then
            Fail("Nilai mati di setelan uji terbaca menyala.")
        End If
        ' Nilai dengan "=" di dalamnya utuh (alamat dengan ?a=b).
        If ParseTestSettings("start_url=https://staging.gamapos.id/x?a=b").StartUrl <> "https://staging.gamapos.id/x?a=b" Then
            Fail("Nilai setelan uji terpotong di tanda sama dengan.")
        End If
    End Sub

    Private Sub CheckStartUrl()
        ' Pagar papan: jendela percobaan membuka staging, tidak pernah produksi.
        If DefaultStartUrl <> "https://staging.gamapos.id/" Then Fail("Alamat bawaan jendela percobaan bukan staging: " & DefaultStartUrl)
        If Not TrialBuild Then Fail("Uji ini untuk jendela percobaan; versi rilis diatur di DA-30.")

        Dim url As String = Nothing
        For Each raw In {Nothing, "", "   "}
            If ResolveStartUrl(raw, url) <> StartUrlOverride.NotSet OrElse url IsNot Nothing Then Fail("Alamat uji kosong harus NotSet.")
        Next
        Dim accepted As (Raw As String, Url As String)() = {
            ("https://staging.gamapos.id", "https://staging.gamapos.id/"),
            ("https://staging.gamapos.id/", "https://staging.gamapos.id/"),
            ("  https://staging.gamapos.id/pos/cashier  ", "https://staging.gamapos.id/pos/cashier"),
            ("HTTPS://Staging.GamaPOS.id/login", "https://staging.gamapos.id/login"),
            ("https://staging.gamapos.id:443/x?a=b", "https://staging.gamapos.id/x?a=b"),
            ("https://gamapos.id/", "https://gamapos.id/"),
            ("https://GamaPOS.id/ketentuan", "https://gamapos.id/ketentuan")}
        For Each scenario In accepted
            If ResolveStartUrl(scenario.Raw, url) <> StartUrlOverride.Accepted OrElse url <> scenario.Url Then
                Fail("Alamat uji '" & scenario.Raw & "' harus diterima sebagai " & scenario.Url & ", hasil: " & If(url, "(ditolak)"))
            End If
        Next
        ' Jendela percobaan: alamat produksi dan subdomain gamapos.id lain DITOLAK sebagai alamat awal.
        For Each raw In {"https://" & Production & "/", "https://" & Production, "https://" & Production & "/login", "HTTPS://APP.GAMAPOS.ID/",
                         "https://" & Production & ":443/", "https://daftar.gamapos.id/", "https://wa.gamapos.id/", "https://x.staging.gamapos.id/"}
            If ResolveStartUrl(raw, url) <> StartUrlOverride.Rejected OrElse url IsNot Nothing Then Fail("Alamat uji di luar staging harus ditolak jendela percobaan: " & raw)
        Next
        For Each raw In {"http://staging.gamapos.id/", "staging.gamapos.id", "//staging.gamapos.id/", "https://staging.gamapos.id.evil.example/",
                         "https://evilgamapos.id/", "https://gamapos.id./", "https://staging.gamapos.id:8443/", "https://kasir@staging.gamapos.id/",
                         "https://staging.gamapos.id@evil.example/", "https://evil.example\@staging.gamapos.id/",
                         "https://staging.gamapos.id/x?email=a@b.c", "https://staging.gamapos.id\x", "https://app.sandbox.midtrans.com/",
                         "https://localhost/", "https://127.0.0.1/", "https://[::1]/", "https://staging.gamapos.id/ x",
                         "file:///C:/x.html", "about:blank", "javascript:alert(1)", "https://gamapos.id" & ChrW(&H3002) & "evil.example/",
                         "https://staging.gamapos.id%2eevil.example/", "https://", "https://./", "ftp://staging.gamapos.id/"}
            If ResolveStartUrl(raw, url) <> StartUrlOverride.Rejected OrElse url IsNot Nothing Then Fail("Alamat uji harus ditolak: " & raw)
        Next

        Dim plain As WindowStart = ResolveStart(ParseTestSettings(Nothing))
        If plain.Url <> DefaultStartUrl OrElse plain.PrimaryHost <> Staging OrElse plain.OverrideResult <> StartUrlOverride.NotSet Then
            Fail("Alamat awal bawaan salah.")
        End If
        If ResolveStart(Nothing).Url <> DefaultStartUrl Then Fail("Alamat awal tanpa setelan salah.")
        Dim moved As WindowStart = ResolveStart(ParseTestSettings("start_url=https://gamapos.id/ketentuan"))
        If moved.Url <> "https://gamapos.id/ketentuan" OrElse moved.PrimaryHost <> "gamapos.id" OrElse moved.OverrideResult <> StartUrlOverride.Accepted Then
            Fail("Alamat uji yang diterima tidak dipakai.")
        End If
        ' Ditolak = alamat bawaan (staging) tetap dipakai, dan penolakannya terbaca untuk judul jendela.
        ' Alamat produksi di berkas setelan tidak menjadikan produksi host utama (izin ke agen cetak).
        For Each line In {"start_url=https://evil.example/", "start_url=https://" & Production & "/", "start_url=https://" & Production & "/pos/cashier"}
            Dim rejected As WindowStart = ResolveStart(ParseTestSettings(line))
            If rejected.Url <> DefaultStartUrl OrElse rejected.PrimaryHost <> Staging OrElse rejected.OverrideResult <> StartUrlOverride.Rejected Then
                Fail("Alamat uji yang ditolak tidak kembali ke alamat bawaan: " & line)
            End If
        Next
    End Sub

    Private Sub CheckUserAgent()
        Dim edge As String = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/159.0.0.0 Safari/537.36 Edg/159.0.0.0"
        Dim agent As String = BuildUserAgent(edge, "1.6.0")
        If agent <> edge & " GamaPOSDesktop/1.6.0" Then Fail("Pengenal browser salah: " & agent)
        ' Server menganggap "Mobi" = HP (gamapos-go-2 internal/features/auth/web.go); "Windows" harus tetap ada.
        If agent.IndexOf("Mobi", StringComparison.OrdinalIgnoreCase) >= 0 OrElse agent.IndexOf("Windows", StringComparison.Ordinal) < 0 Then
            Fail("Pengenal browser memuat Mobi atau kehilangan Windows.")
        End If
        If AppToken.IndexOf("Mobi", StringComparison.OrdinalIgnoreCase) >= 0 OrElse AppToken.IndexOf(" "c) >= 0 Then Fail("Tanda aplikasi tidak sah.")
        If BuildUserAgent(agent, "1.6.0") <> agent Then Fail("Tanda aplikasi ditambahkan dua kali.")
        If BuildUserAgent("", "1.6.0") <> "" OrElse BuildUserAgent(Nothing, "1.6.0") <> "" OrElse BuildUserAgent("   ", "1.6.0") <> "" Then
            Fail("Pengenal bawaan kosong harus dibiarkan.")
        End If
        If BuildUserAgent(edge, "1.6.0-trial.9.1") <> edge & " GamaPOSDesktop/0.0.0" OrElse BuildUserAgent(edge, Nothing) <> edge & " GamaPOSDesktop/0.0.0" Then
            Fail("Versi tidak sah harus menjadi 0.0.0.")
        End If
        If CleanAppVersion("1.6.0") <> "1.6.0" OrElse CleanAppVersion(" 1.6.0 ") <> "1.6.0" OrElse CleanAppVersion("1.6.0 Mobile") <> "0.0.0" Then
            Fail("CleanAppVersion salah.")
        End If
    End Sub

    Private Sub CheckTitle()
        If BuildWindowTitle("", Staging, False, StartUrlOverride.NotSet) <> "GamaPOS percobaan: staging.gamapos.id" Then Fail("Judul bawaan salah.")
        If BuildWindowTitle("GamaPOS", Staging, False, StartUrlOverride.NotSet) <> "GamaPOS percobaan: staging.gamapos.id" Then Fail("Judul halaman 'GamaPOS' tidak boleh diulang.")
        If BuildWindowTitle("Kasir", Staging, True, StartUrlOverride.Accepted) <> "Kasir — GamaPOS percobaan: staging.gamapos.id" Then Fail("Judul dengan nama halaman salah.")
        If BuildWindowTitle("Kasir", Staging, True, StartUrlOverride.Rejected) <> "Kasir — GamaPOS percobaan: staging.gamapos.id (alamat uji ditolak)" Then
            Fail("Judul tidak menandai alamat uji yang ditolak.")
        End If
        ' Judul halaman web sudah berakhiran nama aplikasi; nama itu tidak ditulis dua kali.
        For Each pageTitle In {"Masuk — GamaPOS", "Masuk - GamaPOS", "Masuk | GamaPOS", "Masuk – gamapos"}
            If BuildWindowTitle(pageTitle, Staging, False, StartUrlOverride.NotSet) <> "Masuk — GamaPOS percobaan: staging.gamapos.id" Then
                Fail("Nama aplikasi diulang di judul: " & BuildWindowTitle(pageTitle, Staging, False, StartUrlOverride.NotSet))
            End If
        Next
        If BuildWindowTitle(" — GamaPOS", Staging, False, StartUrlOverride.NotSet) <> "GamaPOS percobaan: staging.gamapos.id" Then Fail("Judul halaman tanpa nama halaman salah.")
        If BuildWindowTitle("Tentang GamaPOS", Staging, False, StartUrlOverride.NotSet) <> "Tentang GamaPOS — GamaPOS percobaan: staging.gamapos.id" Then Fail("Judul halaman tanpa tanda pisah terpotong.")
        Dim longTitle As String = BuildWindowTitle(New String("x"c, 500) & vbCrLf, Staging, False, StartUrlOverride.NotSet)
        If longTitle.Length > 80 + 60 OrElse longTitle.IndexOf(vbCr) >= 0 OrElse longTitle.IndexOf(vbLf) >= 0 Then Fail("Judul panjang tidak dipotong.")

        ' Host di judul = host halaman yang SEDANG tampil, bukan host alamat awal.
        Dim shown As (Current As String, Pending As String, Expected As String)() = {
            ("https://staging.gamapos.id/pos/cashier", "https://staging.gamapos.id/", Staging),
            ("https://gamapos.id/ketentuan", "https://staging.gamapos.id/", "gamapos.id"),
            ("https://GamaPOS.id/", "https://staging.gamapos.id/", "gamapos.id"),
            ("https://app.sandbox.midtrans.com/snap/v4/redirection/abc", "https://staging.gamapos.id/", "app.sandbox.midtrans.com"),
            ("https://" & Production & "/login", "https://staging.gamapos.id/", Production),
            ("blob:https://staging.gamapos.id/5f0c1d2e", "https://gamapos.id/", Staging),
            ("", "https://staging.gamapos.id/", Staging),
            ("   ", "https://gamapos.id/ketentuan", "gamapos.id"),
            ("about:blank", "https://staging.gamapos.id/pos/cashier", Staging),
            ("about:blank#blocked", "blob:https://staging.gamapos.id/5f0c1d2e", Staging),
            ("about:blank", "", ""),
            ("", "about:blank", ""),
            ("http://staging.gamapos.id/", "https://staging.gamapos.id/", UnknownHostLabel),
            ("https://kasir@staging.gamapos.id/", "https://staging.gamapos.id/", UnknownHostLabel),
            ("https://staging.gamapos.id:8443/", "https://staging.gamapos.id/", UnknownHostLabel),
            ("edge://crashes", "https://staging.gamapos.id/", UnknownHostLabel),
            ("data:text/html,x", "https://staging.gamapos.id/", UnknownHostLabel),
            ("chrome-error://chromewebdata/", "https://staging.gamapos.id/", UnknownHostLabel)}
        For Each scenario In shown
            Dim actual As String = TitleHost(scenario.Current, scenario.Pending)
            If actual <> scenario.Expected Then Fail("Host judul untuk '" & scenario.Current & "' (dibuka: '" & scenario.Pending & "'): '" & actual & "' != '" & scenario.Expected & "'")
        Next
        If TitleHost(Nothing, Nothing) <> "" OrElse TitleHost(Nothing, "https://staging.gamapos.id/") <> Staging Then Fail("Host judul tanpa alamat salah.")
        If UnknownHostLabel <> "alamat lain" Then Fail("Teks host tidak dikenal berubah.")
        ' Halaman gamapos.id di jendela kedua: judul tidak lagi menyebut staging.
        If BuildWindowTitle("Ketentuan — GamaPOS", TitleHost("https://gamapos.id/ketentuan", DefaultStartUrl), False, StartUrlOverride.NotSet) <>
           "Ketentuan — GamaPOS percobaan: gamapos.id" Then Fail("Judul tidak mengikuti host halaman yang tampil.")

        ' Pengenal taskbar = pengenal pintasan paket (nuspec shortcutAumid; dijaga ci/test-package.ps1).
        If TaskbarAppId <> "velopack.GamaPrintAgent" Then Fail("Pengenal taskbar jendela berubah: " & TaskbarAppId)
    End Sub

    Private Sub CheckCartQuestion()
        ' Awalan kunci = PREFIX dan ENTRY_PREFIX di cartMemory.ts web, tanpa nomor versinya.
        If CartKeyPrefix <> "gamapos:cashier-carts:" OrElse EntryKeyPrefix <> "gamapos:cashier-entries:" Then Fail("Awalan kunci troli berubah.")
        For Each needed In {"'gamapos:cashier-carts:'", "'gamapos:cashier-entries:'", "'sessionStorage'", "'localStorage'", "return true", "return false"}
            If CartCheckScript.IndexOf(needed, StringComparison.Ordinal) < 0 Then Fail("Skrip pemeriksa troli kehilangan: " & needed)
        Next
        ' Satu arah: skrip tidak memanggil program di komputer dan tidak membaca isi troli.
        For Each forbidden In {"chrome.webview", "postMessage", "hostObjects", "getItem", "fetch(", "XMLHttpRequest", "document.cookie"}
            If CartCheckScript.IndexOf(forbidden, StringComparison.OrdinalIgnoreCase) >= 0 Then Fail("Skrip pemeriksa troli memuat: " & forbidden)
        Next
        If Not ParseCartCheckResult("true") OrElse Not ParseCartCheckResult(" true ") Then Fail("Jawaban true tidak dikenali.")
        For Each answer In {"false", "null", "", """true""", "1", "TRUE", "{}", "undefined"}
            If ParseCartCheckResult(answer) Then Fail("Jawaban bukan true dianggap troli berisi: " & answer)
        Next
        If ParseCartCheckResult(Nothing) Then Fail("Jawaban kosong dianggap troli berisi.")

        If Not ShouldAskPageAboutCart("https://staging.gamapos.id/pos/cashier", Staging) OrElse
           Not ShouldAskPageAboutCart("https://staging.gamapos.id/master-item?x=1", Staging) Then Fail("Halaman host utama harus ditanyai.")
        For Each address In {"https://gamapos.id/", "https://app.sandbox.midtrans.com/snap/x", "http://staging.gamapos.id/", "about:blank", "",
                             "https://staging.gamapos.id.evil.example/", "edge://crashes"}
            If ShouldAskPageAboutCart(address, Staging) Then Fail("Halaman di luar host utama ditanyai: " & address)
        Next
        If ShouldAskPageAboutCart("https://staging.gamapos.id/", "") OrElse ShouldAskPageAboutCart(Nothing, Staging) Then Fail("Tanpa host utama / alamat tidak boleh bertanya.")
    End Sub

    ' Hasil pemasang resmi WebView2 (DA-25): di komputer yang sungguh tanpa WebView2 yang menentukan
    ' adalah Runtime yang terbaca sesudah pemasang; bila keadaan itu hanya ditiru, kode keluar 0; dan
    ' pemasang yang masih berjalan sesudah batas tunggu tidak menyalakan tombol pasang lagi.
    Private Sub CheckInstallOutcome()
        Const Exited As InstallerRun = InstallerRun.Exited
        Const NotStarted As InstallerRun = InstallerRun.NotStarted
        Const TimedOut As InstallerRun = InstallerRun.TimedOut
        For Each scenario In {
            (Run:=Exited, Code:=0, Found:=True, Simulated:=False, Expected:=RuntimeInstallOutcome.Ready),
            (Run:=Exited, Code:=0, Found:=True, Simulated:=True, Expected:=RuntimeInstallOutcome.Ready),
            (Run:=Exited, Code:=0, Found:=False, Simulated:=False, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=Exited, Code:=0, Found:=False, Simulated:=True, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=Exited, Code:=1, Found:=True, Simulated:=False, Expected:=RuntimeInstallOutcome.Ready),
            (Run:=Exited, Code:=-2147219187, Found:=True, Simulated:=False, Expected:=RuntimeInstallOutcome.Ready),
            (Run:=Exited, Code:=1, Found:=True, Simulated:=True, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=Exited, Code:=-2147219187, Found:=True, Simulated:=True, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=Exited, Code:=1, Found:=False, Simulated:=False, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=Exited, Code:=1, Found:=False, Simulated:=True, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=NotStarted, Code:=0, Found:=False, Simulated:=False, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=NotStarted, Code:=0, Found:=True, Simulated:=True, Expected:=RuntimeInstallOutcome.Failed),
            (Run:=NotStarted, Code:=0, Found:=True, Simulated:=False, Expected:=RuntimeInstallOutcome.Ready),
            (Run:=TimedOut, Code:=0, Found:=False, Simulated:=False, Expected:=RuntimeInstallOutcome.StillRunning),
            (Run:=TimedOut, Code:=0, Found:=False, Simulated:=True, Expected:=RuntimeInstallOutcome.StillRunning),
            (Run:=TimedOut, Code:=0, Found:=True, Simulated:=True, Expected:=RuntimeInstallOutcome.StillRunning),
            (Run:=TimedOut, Code:=0, Found:=True, Simulated:=False, Expected:=RuntimeInstallOutcome.Ready)}
            Dim actual As RuntimeInstallOutcome = DecideInstallOutcome(scenario.Run, scenario.Code, scenario.Found, scenario.Simulated)
            If actual <> scenario.Expected Then
                Fail("Hasil pemasang WebView2 (" & scenario.Run.ToString() & ", kode " & scenario.Code.ToString() & ", terbaca " & scenario.Found.ToString() &
                     ", ditiru " & scenario.Simulated.ToString() & "): " & actual.ToString() & ", seharusnya " & scenario.Expected.ToString())
            End If
        Next
        ' Kode keluar pemasang SUNGGUHAN berapa pun tidak pernah berarti "masih berjalan" atau "tidak
        ' menyala" (dulu -1 dan -2 kode buatan jendela): pemasang yang berakhir sendiri dan WebView2 belum
        ' terbaca = gagal, tombol pasang menyala lagi. Juga: pada dua keadaan tanpa kode keluar, angka
        ' di tempat kode keluar tidak dibaca sama sekali.
        For Each code In {-1, -2, -3, 1, 2, Integer.MinValue, Integer.MaxValue, -2147219187}
            For Each simulated In {False, True}
                If DecideInstallOutcome(Exited, code, False, simulated) <> RuntimeInstallOutcome.Failed Then
                    Fail("Pemasang berakhir dengan kode " & code.ToString() & " tanpa WebView2 terbaca harus gagal, bukan keadaan lain.")
                End If
                For Each found In {False, True}
                    If DecideInstallOutcome(NotStarted, code, found, simulated) <> DecideInstallOutcome(NotStarted, 0, found, simulated) OrElse
                       DecideInstallOutcome(TimedOut, code, found, simulated) <> DecideInstallOutcome(TimedOut, 0, found, simulated) Then
                        Fail("Angka di tempat kode keluar dibaca walau pemasang tidak berakhir sendiri: " & code.ToString())
                    End If
                Next
            Next
        Next
    End Sub

    ' Catatan "halaman pertama" (dipakai smoke CI sebagai bukti halaman dimuat): "dimuat" hanya untuk
    ' navigasi yang BERHASIL ke halaman yang boleh tampil di jendela; navigasi yang selesai tanpa
    ' berhasil (halaman galat WebView2, dibatalkan) dicatat "gagal dimuat" dan bukan bukti apa pun.
    Private Sub CheckFirstPageNote()
        Const page As String = "https://staging.gamapos.id/login"
        ' Berhasil ke halaman jendela: dimuat, sekali.
        If DecideFirstPageNote(True, page, False, False) <> FirstPageNote.Loaded Then Fail("Halaman pertama yang berhasil tidak dicatat dimuat.")
        If DecideFirstPageNote(True, page, False, True) <> FirstPageNote.Loaded Then Fail("Halaman yang berhasil sesudah satu kegagalan tidak dicatat dimuat.")
        ' Selesai TANPA berhasil: tidak pernah "dimuat", apa pun alamat yang tampil sesudahnya.
        For Each address In {page, "https://staging.gamapos.id/", "", "about:blank", "https://app.gamapos.id/", Nothing}
            If DecideFirstPageNote(False, address, False, False) <> FirstPageNote.Failed Then Fail("Navigasi gagal tidak dicatat gagal: " & If(address, "(kosong)"))
            If DecideFirstPageNote(False, address, False, True) <> FirstPageNote.None Then Fail("Navigasi gagal dicatat dua kali: " & If(address, "(kosong)"))
        Next
        ' Berhasil tetapi yang tampil bukan halaman jendela (dokumen kosong, alamat di luar daftar,
        ' host produksi di jendela percobaan): bukan "dimuat" dan bukan "gagal".
        For Each address In {"", "about:blank", "https://app.gamapos.id/", "https://example.com/", "http://staging.gamapos.id/", "edge://crashes", Nothing}
            For Each failedNoted In {False, True}
                If DecideFirstPageNote(True, address, False, failedNoted) <> FirstPageNote.None Then Fail("Alamat bukan halaman jendela dicatat: " & If(address, "(kosong)"))
            Next
        Next
        ' Sesudah "dimuat" tercatat tidak ada catatan lagi.
        For Each success In {False, True}
            For Each failedNoted In {False, True}
                If DecideFirstPageNote(success, page, True, failedNoted) <> FirstPageNote.None Then Fail("Halaman pertama dicatat lebih dari sekali.")
            Next
        Next
        ' Teks keduanya tidak saling memuat (smoke mencari teks "dimuat"), dan tanpa alamat.
        If FirstPageLoadedText <> "halaman pertama dimuat" OrElse FirstPageFailedText <> "halaman pertama gagal dimuat" OrElse
           FirstPageFailedText.IndexOf(FirstPageLoadedText, StringComparison.Ordinal) >= 0 OrElse
           FirstPageLoadedText.IndexOf(FirstPageFailedText, StringComparison.Ordinal) >= 0 Then Fail("Teks catatan halaman pertama berubah atau saling memuat.")
    End Sub

    ' Keadaan pembuatan komponen (ViewStartState): "siap" dan jatah coba-lagi baru berubah sesudah
    ' halaman BERHASIL diminta; kegagalan di langkah mana pun mengurangi jatah; jatah habis = tanya.
    Private Sub CheckViewStartState()
        Dim state As New ViewStartState()
        If state.Ready OrElse state.RetriesUsed <> 0 Then Fail("Keadaan awal pembuatan komponen salah.")

        ' Permintaan halaman yang MELEMPAR (Navigate gagal sesudah komponen jadi): galatnya sampai ke
        ' pemanggil, jendela TIDAK siap, dan jatah tidak pulih.
        Dim calls As Integer = 0
        Dim failing As Action = Sub()
                                    calls += 1
                                    Throw New InvalidOperationException("navigate failed")
                                End Sub
        Dim working As Action = Sub() calls += 1
        Dim thrown As Boolean = False
        Try
            state.RequestPage(failing)
        Catch ex As InvalidOperationException
            thrown = True
        End Try
        If Not thrown OrElse calls <> 1 Then Fail("Galat permintaan halaman tidak diteruskan.")
        If state.Ready Then Fail("Jendela dianggap siap walau permintaan halamannya gagal (percobaan ulang akan batal diam-diam).")

        ' Tiga kegagalan berturut-turut di langkah permintaan halaman: jeda 1, 2, 4 detik, jatah
        ' berkurang tiap kali (tidak pulih oleh permintaan yang gagal), lalu pengguna ditanya.
        Dim expectedDelays As Integer() = {1000, 2000, 4000}
        For index As Integer = 0 To expectedDelays.Length - 1
            Dim delay As Integer = state.NoteFailure()
            If delay <> expectedDelays(index) OrElse state.RetriesUsed <> index + 1 OrElse state.Ready Then
                Fail("Percobaan ulang ke-" & (index + 1).ToString() & " salah: jeda " & delay.ToString() & ", terpakai " & state.RetriesUsed.ToString())
            End If
            Try
                state.RequestPage(failing)
            Catch ex As InvalidOperationException
            End Try
            If state.Ready OrElse state.RetriesUsed <> index + 1 Then Fail("Permintaan halaman yang gagal mengubah keadaan (jatah pulih atau jendela siap).")
        Next
        ' Jatah habis: tiap kegagalan berikutnya langsung ditanyakan, jatah tidak bertambah.
        For round As Integer = 1 To 3
            If state.NoteFailure() <> 0 OrElse state.RetriesUsed <> MaxStartRetries OrElse state.Ready Then Fail("Sesudah jatah habis kegagalan harus langsung ditanyakan.")
        Next

        ' Halaman berhasil diminta ("Coba lagi" berhasil): siap, dan jatah pulih penuh.
        state.RequestPage(working)
        If Not state.Ready OrElse state.RetriesUsed <> 0 Then Fail("Halaman berhasil diminta tetapi jendela tidak siap atau jatah tidak pulih.")
        ' Kegagalan sesudah itu (komponen dibuat ulang lalu gagal): tidak siap lagi, dan jatahnya mulai
        ' dari awal — bukan langsung bertanya.
        If state.NoteFailure() <> 1000 OrElse state.Ready OrElse state.RetriesUsed <> 1 Then Fail("Jatah coba-lagi tidak pulih sesudah halaman berhasil diminta.")
        state.RequestPage(working)
        If Not state.Ready Then Fail("Jendela tidak siap sesudah halaman berhasil diminta.")
        ' Komponen dibuang / dibuat ulang: tidak siap, jatah tidak berubah.
        state.MarkNotReady()
        If state.Ready OrElse state.RetriesUsed <> 0 Then Fail("Komponen yang dibuang masih dianggap siap.")
    End Sub

    Private Sub CheckRecovery()
        If DecideRecovery("RenderProcessExited", 0) <> RecoveryAction.Reload OrElse
           DecideRecovery("BrowserProcessExited", 0) <> RecoveryAction.Recreate OrElse
           DecideRecovery("RenderProcessExited", MaxRecoveries - 1) <> RecoveryAction.Reload OrElse
           DecideRecovery("BrowserProcessExited", MaxRecoveries - 1) <> RecoveryAction.Recreate OrElse
           DecideRecovery("RenderProcessExited", MaxRecoveries) <> RecoveryAction.GiveUp OrElse
           DecideRecovery("BrowserProcessExited", MaxRecoveries + 5) <> RecoveryAction.GiveUp Then Fail("Pemulihan proses halaman/browser salah.")
        For Each kind In {"RenderProcessUnresponsive", "FrameRenderProcessExited", "UtilityProcessExited", "SandboxHelperProcessExited",
                          "GpuProcessExited", "PpapiPluginProcessExited", "PpapiBrokerProcessExited", "UnknownProcessExited", "", "42"}
            If DecideRecovery(kind, 0) <> RecoveryAction.None OrElse DecideRecovery(kind, 99) <> RecoveryAction.None Then Fail("Jenis proses ini tidak perlu dipulihkan jendela: " & kind)
        Next
        If DecideRecovery(Nothing, 0) <> RecoveryAction.None Then Fail("Jenis proses kosong dipulihkan.")
        If MaxRecoveries <> 3 OrElse RecoveryWindow <> TimeSpan.FromSeconds(60) Then Fail("Batas pemulihan berubah.")
        ' Komponen gagal dibuat: tiga percobaan ulang sendiri (1, 2, 4 detik), lalu pengguna ditanya.
        If MaxStartRetries <> 3 OrElse StartRetryDelayMs(1) <> 1000 OrElse StartRetryDelayMs(2) <> 2000 OrElse StartRetryDelayMs(3) <> 4000 OrElse
           StartRetryDelayMs(4) <> 0 OrElse StartRetryDelayMs(0) <> 0 OrElse StartRetryDelayMs(-1) <> 0 Then Fail("Jeda percobaan ulang komponen salah.")

        Dim stamps As New List(Of Double) From {10.0, 50.0, 69.9, 70.0, 200.0}
        ' Pada detik 70: 10.0 sudah tepat 60 detik lalu (tidak terhitung), 200.0 belum terjadi.
        If CountRecentRecoveries(stamps, 70.0) <> 3 OrElse CountRecentRecoveries(stamps, 9.0) <> 0 OrElse
           CountRecentRecoveries(stamps, 259.9) <> 1 OrElse CountRecentRecoveries(stamps, 260.0) <> 0 OrElse
           CountRecentRecoveries(Nothing, 5.0) <> 0 Then Fail("Hitungan pemulihan baru-baru ini salah.")
    End Sub

End Module
