' Aturan jendela GamaPOS (papan gamapos-go-2 `board-desktop-app`, Tahap 2: DA-10, DA-15, DA-16,
' DA-17, DA-22, DA-23).
'
' Modul ini MURNI: tanpa WinForms, tanpa WebView2, tanpa berkas, tanpa registry. Yang ada di sini
' hanya keputusan: alamat mana yang boleh tampil, tautan dibuka di mana, izin mana yang dijawab,
' bagaimana setelan uji dibaca. Karena itu teruji di ci/SchemaGateTests (.NET 8) dan
' ci/UpdateGateNet48Tests (.NET Framework 4.8, runtime jendela) — berbagi berkas, pola UpdateGate.vb.
'
' Jendela PERCOBAAN: alamat bawaannya staging, dan halaman utamanya hanya host staging itu, halaman
' depan gamapos.id, dan halaman bayar. Subdomain gamapos.id lain — termasuk host produksi — bukan
' halaman jendela percobaan (pagar papan: dari mesin uji tidak pernah masuk produksi). Alamat
' produksi sengaja tidak ditulis di proyek ini (dijaga langkah CI); cara build rilis menunjuk
' produksi ditetapkan di DA-30.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.Text

' Nasib satu navigasi halaman utama.
Friend Enum NavigationAction
    Allow           ' tidak dibatalkan: dimuat di jendela (atau diurus WebView2, mis. mailto:)
    OpenExternal    ' dibatalkan di jendela, dibuka di browser biasa
    Block           ' dibatalkan, tidak dibuka di mana pun
End Enum

' Nasib satu permintaan tab/jendela baru.
Friend Enum NewWindowAction
    OpenInside      ' jendela GamaPOS kedua, login yang sama
    OpenExternal    ' browser biasa
    Block
End Enum

' Jawaban jendela atas satu permintaan izin dari halaman.
Friend Enum PermissionAnswer
    Allow           ' dijawab "boleh" oleh jendela, tanpa dialog
    LeaveDefault    ' tidak dijawab: perilaku bawaan WebView2 (biasanya bertanya ke pengguna)
End Enum

' Hasil membaca alamat awal dari setelan uji.
Friend Enum StartUrlOverride
    NotSet          ' tidak diisi → alamat bawaan
    Accepted        ' https ke host yang boleh menjadi halaman utama jendela (IsMainHost)
    Rejected        ' terisi tetapi bukan alamat seperti itu → diabaikan
End Enum

' Tindakan sesudah satu proses WebView2 berakhir tak terduga.
Friend Enum RecoveryAction
    None            ' tidak perlu apa-apa (WebView2 memulihkan sendiri, atau hanya kabar)
    Reload          ' proses halaman mati: muat ulang
    Recreate        ' proses browser mati: komponennya dibuat ulang
    GiveUp          ' terlalu sering dalam waktu singkat: berhenti memulihkan sendiri, tanya pengguna
End Enum

' Hasil menjalankan pemasang resmi WebView2 dari pesan "komputer ini belum punya WebView2" (DA-25).
Friend Enum RuntimeInstallOutcome
    Ready           ' WebView2 siap: jendela boleh dibuat
    Failed          ' tidak terpasang: pesan dua tombol tampil lagi dan tombol pasang boleh ditekan lagi
    StillRunning    ' pemasang belum selesai dalam batas waktu dan masih berjalan: tombol pasang tidak dinyalakan lagi
End Enum

' Bagaimana pemasang resmi WebView2 berakhir, dilihat dari jendela. Kode keluar pemasang hanya berarti
' pada Exited; dua keadaan lain BUKAN kode keluar (dulu ditulis sebagai kode buatan -1 dan -2, yang
' bisa bertabrakan dengan kode keluar pemasang sungguhan).
Friend Enum InstallerRun
    Exited          ' pemasang berakhir sendiri; kode keluarnya berlaku
    NotStarted      ' pemasang tidak menyala
    TimedOut        ' pemasang belum berakhir dalam batas tunggu (masih berjalan)
End Enum

' Catatan sekali-per-jendela tentang halaman pertamanya (WindowRules.DecideFirstPageNote).
Friend Enum FirstPageNote
    None            ' tidak ada yang dicatat
    Loaded          ' halaman pertama BERHASIL dimuat
    Failed          ' navigasi selesai tanpa halaman (jaringan, server, dibatalkan)
End Enum

' Setelan UJI jendela (berkas `window-test-settings.txt`). Tanpa berkas itu semua bernilai bawaan.
Friend NotInheritable Class WindowTestSettings
    ' True bila berkas setelan uji ada (walau kosong): judul jendela menandainya.
    Friend Property Present As Boolean
    Friend Property StartUrl As String = ""
    Friend Property SimulateMissingRuntime As Boolean
    Friend Property LocalNetworkChecks As Boolean
    Friend Property DevTools As Boolean
    ' Sekian pembuatan komponen WebView2 PERTAMA di proses itu digagalkan dengan sengaja (0 = tidak ada).
    ' Kegagalannya dilempar SEBELUM lingkungan WebView2 diminta: tidak ada proses browser yang dibuat.
    Friend Property FailViewStarts As Integer
    ' Sekian permintaan halaman PERTAMA di proses itu digagalkan dengan sengaja (0 = tidak ada).
    ' Kegagalannya dilempar di tempat Navigate, SESUDAH lingkungan dan komponen sungguhan jadi.
    Friend Property FailNavigations As Integer
End Class

' Keadaan pembuatan komponen WebView2 satu jendela (PosForm.StartView): "siap" dan jatah
' coba-lagi-sendiri. Murni (tanpa WebView2, tanpa jam), supaya aturannya teruji tanpa jendela:
'   - "siap" baru benar sesudah halaman BERHASIL diminta (RequestPage), bukan sesudah komponen jadi:
'     bila permintaan halaman yang gagal, percobaan ulang tetap berjalan (dulu batal diam-diam karena
'     "siap" sudah benar, dan jendela kosong tanpa pesan);
'   - jatah coba-lagi dipulihkan pada saat yang sama, tidak lebih awal: kegagalan di langkah permintaan
'     halaman ikut mengurangi jatah sampai pengguna ditanya;
'   - tiap kegagalan mengurangi jatah (WindowRules.MaxStartRetries, jeda membesar); jatah habis =
'     pengguna ditanya, dan tiap kegagalan berikutnya langsung ditanyakan sampai halaman berhasil diminta.
Friend NotInheritable Class ViewStartState
    Private _ready As Boolean = False
    Private _retriesUsed As Integer = 0

    ' Komponen jadi DAN halamannya sudah diminta.
    Friend ReadOnly Property Ready As Boolean
        Get
            Return _ready
        End Get
    End Property

    ' Percobaan ulang sendiri yang sudah dipakai sejak halaman terakhir berhasil diminta.
    Friend ReadOnly Property RetriesUsed As Integer
        Get
            Return _retriesUsed
        End Get
    End Property

    ' Pembuatan komponen dimulai, atau komponennya dibuang.
    Friend Sub MarkNotReady()
        _ready = False
    End Sub

    ' Meminta halaman lewat `navigate` (CoreWebView2.Navigate). HANYA bila `navigate` tidak melempar:
    ' jendela siap dan jatah coba-lagi pulih. Bila melempar, galatnya diteruskan ke pemanggil dan
    ' keadaan tidak berubah.
    Friend Sub RequestPage(navigate As Action)
        navigate()
        _ready = True
        _retriesUsed = 0
    End Sub

    ' Pembuatan komponen (atau permintaan halamannya) gagal. Mengembalikan jeda sebelum dicoba lagi
    ' sendiri (milidetik; satu jatah terpakai), atau 0 = jatah habis, pengguna ditanya.
    Friend Function NoteFailure() As Integer
        _ready = False
        Dim delayMs As Integer = WindowRules.StartRetryDelayMs(_retriesUsed + 1)
        If delayMs > 0 Then _retriesUsed += 1
        Return delayMs
    End Function
End Class

' Alamat awal yang berlaku sesudah setelan uji diperiksa.
Friend NotInheritable Class WindowStart
    Friend Property Url As String = ""
    ' Host halaman utama jendela ini: satu-satunya asal yang izin jaringan lokalnya dijawab (DA-15).
    Friend Property PrimaryHost As String = ""
    Friend Property OverrideResult As StartUrlOverride
End Class

Friend Module WindowRules

    ' Jendela percobaan (Tahap 2): judul jendela selalu menyebut host halaman yang sedang tampil, dan
    ' halaman utama dibatasi IsMainHostAllowed(…, True).
    Friend Const TrialBuild As Boolean = True

    ' Alamat bawaan jendela PERCOBAAN. Pagar papan: dari mesin uji tidak pernah masuk produksi.
    Friend Const DefaultStartUrl As String = "https://staging.gamapos.id/"

    ' Host alamat bawaan di atas (uji menjaga keduanya tetap sama).
    Friend Const DefaultStartHost As String = "staging.gamapos.id"

    Friend Const BaseDomain As String = "gamapos.id"

    ' Pengenal taskbar Windows (AppUserModelID) proses jendela = pengenal yang ditulis Velopack pada
    ' pintasan paket (`shortcutAumid` di nuspec: "velopack." + pengenal paket) dan dipasang agen lewat
    ' VelopackApp.Run. Dengan pengenal yang sama, tombol taskbar jendela menyatu dengan pintasan
    ' GamaPOS, dan pin yang dibuat dari tombol itu menunjuk pintasan (exe agen), bukan exe jendela.
    ' Dijaga ci/test-package.ps1 (isi nuspec) dan uji aturan jendela.
    Friend Const TaskbarAppId As String = "velopack.GamaPrintAgent"

    ' Tanda aplikasi di belakang pengenal browser (User-Agent): "<bawaan WebView2> GamaPOSDesktop/1.6.0".
    ' Tidak boleh memuat "Mobi" (server menganggapnya HP); kata "Windows" berasal dari pengenal bawaan.
    Friend Const AppToken As String = "GamaPOSDesktop"

    ' DA-17 — SATU tempat: alamat di LUAR gamapos.id yang boleh tampil sebagai halaman utama jendela.
    ' Akhiran host; "midtrans.com" berarti midtrans.com dan semua subdomainnya. Asalnya: alamat Snap
    ' dan API Midtrans di gamapos-go-2 `internal/platform/midtrans/client.go` (app.midtrans.com,
    ' app.sandbox.midtrans.com, api.midtrans.com, api.sandbox.midtrans.com). Tambah di sini sesudah uji
    ' DA-17 menunjukkan alamat lain yang ternyata dibutuhkan. Halaman bayar yang tampil sebagai bingkai
    ' DI DALAM halaman GamaPOS (Snap, halaman kode bank) tidak dibatasi daftar ini.
    Friend ReadOnly PaymentHostSuffixes As String() = {"midtrans.com"}

    ' Nama jenis izin WebView2 (CoreWebView2PermissionKind.ToString()) untuk layanan di komputer ini
    ' sendiri — agen cetak di http://localhost:9111. Sumber: catatan rilis SDK 1.0.4402.50.
    Friend Const LoopbackPermissionKind As String = "LoopbackNetwork"

    ' Saklar fitur WebView2 yang menyalakan pemeriksaan jaringan lokal (bawaannya masih mati).
    Friend Const LocalNetworkChecksArgument As String = "--enable-features=msWebViewAllowLocalNetworkAccessChecks"

    ' DA-22: awalan kunci simpanan troli dan baris isian kasir di web
    ' (gamapos-go-2 `resources/js/features/cashier/cartMemory.ts`: PREFIX dan ENTRY_PREFIX tanpa versinya).
    Friend Const CartKeyPrefix As String = "gamapos:cashier-carts:"
    Friend Const EntryKeyPrefix As String = "gamapos:cashier-entries:"

    ' Pemulihan sendiri paling banyak sekian kali dalam RecoveryWindow; lebih dari itu pengguna ditanya.
    Friend Const MaxRecoveries As Integer = 3
    Friend ReadOnly RecoveryWindow As TimeSpan = TimeSpan.FromSeconds(60)

    ' Komponen WebView2 gagal dibuat: dicoba lagi sendiri sekian kali, dengan jeda yang membesar,
    ' sebelum pengguna ditanya. Terlihat di run CI 51949717092: tepat sesudah pemasang resmi WebView2
    ' selesai (kode 0, Runtime naik 158 → 159) pembuatan komponen pertama gagal seketika (0x80004004).
    Friend Const MaxStartRetries As Integer = 3

    ' Setelan uji `fail_view_starts` dan `fail_navigations`: paling banyak sekian kegagalan buatan.
    Friend Const MaxSimulatedStartFailures As Integer = 10

    ' Jeda sebelum percobaan ulang ke-`attempt` (1, 2, 3 → 1, 2, 4 detik). 0 = tidak dicoba lagi.
    Friend Function StartRetryDelayMs(attempt As Integer) As Integer
        If attempt < 1 OrElse attempt > MaxStartRetries Then Return 0
        Return 1000 << (attempt - 1)
    End Function

    ' ---------------------------------------------------------------- alamat

    ' Host persis `domain` atau subdomainnya. Huruf besar/kecil diabaikan. Titik di ujung
    ' ("gamapos.id.") dan label kosong ditolak: bentuk lain dari host yang sama tidak diterima.
    Friend Function IsHostInDomain(host As String, domain As String) As Boolean
        If String.IsNullOrEmpty(host) OrElse String.IsNullOrEmpty(domain) Then Return False
        Dim h As String = host.ToLowerInvariant()
        Dim d As String = domain.ToLowerInvariant()
        If h.StartsWith(".", StringComparison.Ordinal) OrElse h.EndsWith(".", StringComparison.Ordinal) OrElse
           h.Contains("..") Then Return False
        If h = d Then Return True
        Return h.Length > d.Length + 1 AndAlso h.EndsWith("." & d, StringComparison.Ordinal)
    End Function

    Friend Function IsGamaposHost(host As String) As Boolean
        Return IsHostInDomain(host, BaseDomain)
    End Function

    ' Host yang boleh menjadi halaman utama jendela (di luar halaman bayar).
    '   percobaan : HANYA host alamat bawaan (staging) dan gamapos.id persis (halaman depan,
    '               ketentuan). Subdomain lain, termasuk host produksi, ditolak di sini; tautan ke
    '               sana dibuka di browser biasa seperti alamat luar (ClassifyNavigation).
    '   rilis     : gamapos.id dan semua subdomainnya (tabel "Setelan jendela" papan; DA-30).
    Friend Function IsMainHostAllowed(host As String, trial As Boolean) As Boolean
        If Not IsGamaposHost(host) Then Return False
        If Not trial Then Return True
        Return String.Equals(host, BaseDomain, StringComparison.OrdinalIgnoreCase) OrElse
               String.Equals(host, DefaultStartHost, StringComparison.OrdinalIgnoreCase)
    End Function

    Friend Function IsMainHost(host As String) As Boolean
        Return IsMainHostAllowed(host, TrialBuild)
    End Function

    Friend Function IsPaymentHost(host As String) As Boolean
        For Each suffix As String In PaymentHostSuffixes
            If IsHostInDomain(host, suffix) Then Return True
        Next
        Return False
    End Function

    ' Hanya huruf ASCII tercetak (tanpa spasi dan tanpa huruf kendali). Alamat yang diberikan WebView2
    ' sudah berbentuk baku seperti itu; selain itu ditolak.
    Private Function IsPrintableAscii(text As String) As Boolean
        If String.IsNullOrEmpty(text) Then Return False
        For Each c As Char In text
            If c < "!"c OrElse c > "~"c Then Return False
        Next
        Return True
    End Function

    ' Bagian host dari teks alamat sesudah "skema://": sampai "/", "?", atau "#" pertama. Hanya huruf,
    ' angka, titik, dan tanda hubung, dengan port angka opsional. Nama pengguna ("@"), "\", "%",
    ' dan alamat IPv6 membuat hasilnya Nothing — bentuk-bentuk itu ditafsirkan berbeda antar pengurai
    ' alamat (System.Uri .NET Framework 4.8, .NET modern, Chromium). "@" di bagian sesudah host
    ' (mis. ?email=a@b.c) tidak dipersoalkan.
    Private Function PlainAuthority(text As String, schemePrefix As String, ByRef host As String, ByRef port As String) As Boolean
        host = ""
        port = ""
        If Not text.StartsWith(schemePrefix, StringComparison.OrdinalIgnoreCase) Then Return False
        Dim rest As String = text.Substring(schemePrefix.Length)
        Dim cut As Integer = rest.IndexOfAny({"/"c, "?"c, "#"c})
        Dim authority As String = If(cut < 0, rest, rest.Substring(0, cut))
        Dim colon As Integer = authority.IndexOf(":"c)
        Dim hostText As String = If(colon < 0, authority, authority.Substring(0, colon))
        Dim portText As String = If(colon < 0, "", authority.Substring(colon + 1))
        If hostText.Length = 0 OrElse (colon >= 0 AndAlso portText.Length = 0) OrElse portText.Length > 5 Then Return False
        For Each c As Char In hostText
            Dim ok As Boolean = (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c) OrElse
                (c >= "0"c AndAlso c <= "9"c) OrElse c = "."c OrElse c = "-"c
            If Not ok Then Return False
        Next
        For Each c As Char In portText
            If c < "0"c OrElse c > "9"c Then Return False
        Next
        ' Host yang label terakhirnya angka (127.0.0.1, 2130706433, 127.1) atau berawalan "0x" adalah
        ' alamat IP dalam salah satu bentuknya; pengurai menormalkannya dengan cara berbeda. Ditolak.
        Dim lastLabel As String = hostText.Substring(hostText.LastIndexOf("."c) + 1)
        Dim numeric As Boolean = lastLabel.Length > 0
        For Each c As Char In lastLabel
            If c < "0"c OrElse c > "9"c Then numeric = False
        Next
        If numeric OrElse lastLabel.StartsWith("0x", StringComparison.OrdinalIgnoreCase) Then Return False
        host = hostText
        port = portText
        Return True
    End Function

    ' Alamat https biasa: teks ASCII, skema https, host polos, tanpa nama pengguna, port bawaan, dan
    ' host menurut pengurai System.Uri SAMA dengan host di teksnya. Selain itu Nothing.
    Friend Function ParseHttpsAddress(text As String) As Uri
        If text Is Nothing Then Return Nothing
        Dim trimmed As String = text.Trim()
        If Not IsPrintableAscii(trimmed) Then Return Nothing
        Dim host As String = Nothing
        Dim port As String = Nothing
        If Not PlainAuthority(trimmed, "https://", host, port) Then Return Nothing
        If port <> "" AndAlso port <> "443" Then Return Nothing
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(trimmed, UriKind.Absolute, u) Then Return Nothing
        If u.Scheme <> "https" OrElse Not String.IsNullOrEmpty(u.UserInfo) OrElse u.Port <> 443 Then Return Nothing
        If Not String.Equals(u.Host, host, StringComparison.OrdinalIgnoreCase) Then Return Nothing
        Return u
    End Function

    ' Alamat https ke host halaman utama (IsMainHost) atau ke halaman bayar yang terdaftar: boleh
    ' menjadi halaman utama jendela.
    Friend Function IsAllowedTopLevel(address As String) As Boolean
        Dim u As Uri = ParseHttpsAddress(address)
        If u Is Nothing Then Return False
        Return IsMainHost(u.Host) OrElse IsPaymentHost(u.Host)
    End Function

    Private Function SchemeOf(address As String) As String
        If address Is Nothing Then Return ""
        Dim text As String = address.Trim()
        Dim colon As Integer = text.IndexOf(":"c)
        If colon <= 0 Then Return ""
        Dim scheme As String = text.Substring(0, colon).ToLowerInvariant()
        For Each c As Char In scheme
            Dim ok As Boolean = (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "0"c AndAlso c <= "9"c) OrElse
                c = "+"c OrElse c = "-"c OrElse c = "."c
            If Not ok Then Return ""
        Next
        Return scheme
    End Function

    ' "blob:https://host/…" milik halaman yang diizinkan (berkas yang dibuat halaman itu sendiri).
    Private Function IsAllowedBlob(address As String) As Boolean
        Dim text As String = address.Trim()
        If Not text.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) Then Return False
        Return IsAllowedTopLevel(text.Substring(5))
    End Function

    ' Alamat http/https yang aman diserahkan ke browser biasa. Mengembalikan bentuk bakunya, atau ""
    ' — hanya itu yang boleh sampai ke Process.Start.
    Friend Function ExternalBrowserAddress(address As String) As String
        If address Is Nothing Then Return ""
        Dim text As String = address.Trim()
        If Not IsPrintableAscii(text) Then Return ""
        Dim host As String = Nothing
        Dim port As String = Nothing
        If Not PlainAuthority(text, "https://", host, port) AndAlso Not PlainAuthority(text, "http://", host, port) Then Return ""
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(text, UriKind.Absolute, u) Then Return ""
        If u.Scheme <> "http" AndAlso u.Scheme <> "https" Then Return ""
        If Not String.IsNullOrEmpty(u.UserInfo) OrElse Not String.Equals(u.Host, host, StringComparison.OrdinalIgnoreCase) Then Return ""
        Dim canonical As String = u.AbsoluteUri
        If Not canonical.StartsWith("http://", StringComparison.Ordinal) AndAlso
           Not canonical.StartsWith("https://", StringComparison.Ordinal) Then Return ""
        Return canonical
    End Function

    ' DA-16: halaman utama jendela dikunci. https ke host halaman utama / halaman bayar terdaftar →
    ' dimuat. Alamat web lain (di jendela percobaan juga subdomain gamapos.id lain) → dibuka di browser
    ' biasa, jendela tetap di halamannya. mailto:/tel: tidak dibatalkan (WebView2 sendiri yang bertanya
    ' sebelum menyerahkannya ke Windows). Selain itu ditolak.
    Friend Function ClassifyNavigation(address As String) As NavigationAction
        If String.IsNullOrWhiteSpace(address) Then Return NavigationAction.Block
        Dim text As String = address.Trim()
        If IsAllowedTopLevel(text) Then Return NavigationAction.Allow
        Select Case SchemeOf(text)
            Case "about"
                ' Dokumen kosong awal, dan "about:blank#blocked" milik Chromium.
                If text.StartsWith("about:blank", StringComparison.OrdinalIgnoreCase) Then Return NavigationAction.Allow
                Return NavigationAction.Block
            Case "blob"
                Return If(IsAllowedBlob(text), NavigationAction.Allow, NavigationAction.Block)
            Case "mailto", "tel"
                Return NavigationAction.Allow
            Case "http", "https"
                Return If(ExternalBrowserAddress(text) = "", NavigationAction.Block, NavigationAction.OpenExternal)
        End Select
        Return NavigationAction.Block
    End Function

    ' DA-16: tautan tab baru. Tanpa tindakan pengguna (jendela yang dibuka skrip sendiri) → ditolak,
    ' sama dengan penahan pop-up browser; di WebView2 penahan bawaannya mati.
    Friend Function ClassifyNewWindow(address As String, isUserInitiated As Boolean) As NewWindowAction
        If Not isUserInitiated OrElse String.IsNullOrWhiteSpace(address) Then Return NewWindowAction.Block
        Dim text As String = address.Trim()
        If IsAllowedTopLevel(text) OrElse IsAllowedBlob(text) Then Return NewWindowAction.OpenInside
        Dim scheme As String = SchemeOf(text)
        If (scheme = "http" OrElse scheme = "https") AndAlso ExternalBrowserAddress(text) <> "" Then Return NewWindowAction.OpenExternal
        Return NewWindowAction.Block
    End Function

    ' DA-15: izin ke layanan di komputer ini sendiri (agen cetak) dijawab "boleh" HANYA untuk asal
    ' https://<host utama jendela>. Subdomain gamapos.id lain, halaman bayar, dan jenis izin lain
    ' (kamera, lokasi, perangkat jaringan lokal, ...) tidak dijawab. Host utama yang bukan host
    ' halaman utama (di jendela percobaan: host produksi) tidak pernah dijawab.
    Friend Function DecidePermission(permissionKind As String, origin As String, primaryHost As String) As PermissionAnswer
        If Not String.Equals(permissionKind, LoopbackPermissionKind, StringComparison.Ordinal) Then Return PermissionAnswer.LeaveDefault
        If String.IsNullOrEmpty(primaryHost) OrElse Not IsMainHost(primaryHost) Then Return PermissionAnswer.LeaveDefault
        Dim u As Uri = ParseHttpsAddress(origin)
        If u Is Nothing Then Return PermissionAnswer.LeaveDefault
        If Not String.Equals(u.Host, primaryHost, StringComparison.OrdinalIgnoreCase) Then Return PermissionAnswer.LeaveDefault
        Return PermissionAnswer.Allow
    End Function

    ' ---------------------------------------------------------------- komputer tanpa WebView2 (DA-25)

    ' Hasil pemasang resmi WebView2. `run` = bagaimana pemasang berakhir; `exitCode` = kode keluarnya,
    ' hanya dibaca bila `run` = Exited (pemasang yang tidak menyala atau belum berakhir tidak punya kode
    ' keluar, dan kode keluar sungguhan berapa pun tidak pernah berarti "masih berjalan").
    ' `runtimeFound` = WebView2 Runtime terbaca SESUDAH pemasang berakhir (atau sesudah batas tunggunya lewat).
    '   - Komputer yang sungguh tanpa WebView2: yang menentukan adalah Runtime yang terbaca, apa pun kode
    '     keluar pemasangnya (kode bukan nol dengan Runtime terbaca tetap berarti jendela bisa dibuat).
    '   - Keadaan tanpa WebView2 yang hanya DITIRU (setelan uji): Runtime selalu terbaca, jadi buktinya
    '     pemasang berakhir dengan kode keluar 0.
    '   - Tidak siap dan pemasang masih berjalan (batas tunggu lewat): tombol pasang tidak dinyalakan
    '     lagi, supaya pemasang kedua tidak berjalan bersamaan dengan yang pertama.
    Friend Function DecideInstallOutcome(run As InstallerRun, exitCode As Integer, runtimeFound As Boolean,
                                         simulatedMissing As Boolean) As RuntimeInstallOutcome
        Dim cleanExit As Boolean = (run = InstallerRun.Exited AndAlso exitCode = 0)
        If runtimeFound AndAlso (cleanExit OrElse Not simulatedMissing) Then Return RuntimeInstallOutcome.Ready
        If run = InstallerRun.TimedOut Then Return RuntimeInstallOutcome.StillRunning
        Return RuntimeInstallOutcome.Failed
    End Function

    ' ---------------------------------------------------------------- setelan uji

    Private Function IsTruthy(value As String) As Boolean
        Dim v As String = If(value, "").Trim().ToLowerInvariant()
        Return v = "1" OrElse v = "true" OrElse v = "yes" OrElse v = "ya"
    End Function

    ' Bilangan bulat 0 sampai `max` yang ditulis dengan angka saja; selain itu (kosong, huruf, tanda,
    ' lebih dari `max`) = 0, yaitu setelannya tidak berlaku.
    Private Function ParseCount(value As String, max As Integer) As Integer
        Dim v As String = If(value, "").Trim()
        If v.Length = 0 OrElse v.Length > 4 Then Return 0
        Dim total As Integer = 0
        For Each c As Char In v
            If c < "0"c OrElse c > "9"c Then Return 0
            total = total * 10 + (AscW(c) - AscW("0"c))
        Next
        If total > max Then Return 0
        Return total
    End Function

    ' Isi berkas setelan uji: baris "nama=nilai"; baris kosong dan baris berawalan "#" dilewati; nama
    ' yang tidak dikenal diabaikan. `text` Nothing = berkasnya tidak ada.
    '   start_url=https://staging.gamapos.id/        alamat awal (hanya https ke host halaman utama:
    '                                                jendela percobaan = staging dan gamapos.id saja)
    '   simulate_missing_webview2=1                  tiru komputer tanpa WebView2 (DA-25)
    '   local_network_checks=1                       nyalakan pemeriksaan jaringan lokal WebView2 (DA-15)
    '   devtools=1                                   alat pengembang, untuk memeriksa halaman saat uji
    '   fail_view_starts=2                           gagalkan sekian pembuatan komponen WebView2 pertama
    '                                                (1 sampai 10), untuk menguji coba-lagi-sendiri
    '   fail_navigations=1                           gagalkan sekian permintaan halaman pertama (1 sampai
    '                                                10) SESUDAH komponennya jadi, untuk menguji bahwa
    '                                                kegagalan di langkah itu ikut dicoba lagi
    Friend Function ParseTestSettings(text As String) As WindowTestSettings
        Dim settings As New WindowTestSettings()
        If text Is Nothing Then Return settings
        settings.Present = True
        For Each rawLine As String In text.Replace(vbCr, vbLf).Split({vbLf}, StringSplitOptions.RemoveEmptyEntries)
            Dim line As String = rawLine.Trim().TrimStart(ChrW(&HFEFF))
            If line.Length = 0 OrElse line.StartsWith("#", StringComparison.Ordinal) Then Continue For
            Dim eq As Integer = line.IndexOf("="c)
            If eq <= 0 Then Continue For
            Dim name As String = line.Substring(0, eq).Trim().ToLowerInvariant()
            Dim value As String = line.Substring(eq + 1).Trim()
            Select Case name
                Case "start_url" : settings.StartUrl = value
                Case "simulate_missing_webview2" : settings.SimulateMissingRuntime = IsTruthy(value)
                Case "local_network_checks" : settings.LocalNetworkChecks = IsTruthy(value)
                Case "devtools" : settings.DevTools = IsTruthy(value)
                Case "fail_view_starts" : settings.FailViewStarts = ParseCount(value, MaxSimulatedStartFailures)
                Case "fail_navigations" : settings.FailNavigations = ParseCount(value, MaxSimulatedStartFailures)
            End Select
        Next
        Return settings
    End Function

    ' Alamat awal dari setelan uji: diterima HANYA bila https ke host halaman utama (IsMainHost; bukan
    ' halaman bayar, bukan alamat lain). Di jendela percobaan itu berarti staging atau gamapos.id:
    ' alamat produksi DITOLAK, jadi paket percobaan tidak bisa dijadikan aplikasi produksi lewat
    ' berkas setelan. Alamat di luar gamapos.id ditolak di build mana pun. Tiga lapis seperti
    ' UpdateGate.ResolveUpdateUrlOverride: teks mentah, hasil pengurai, lalu bentuk baku yang akan
    ' dibuka diperiksa lagi.
    Friend Function ResolveStartUrl(raw As String, ByRef url As String) As StartUrlOverride
        url = Nothing
        If String.IsNullOrWhiteSpace(raw) Then Return StartUrlOverride.NotSet
        ' Lebih ketat daripada alamat navigasi: "@" dan "\" tidak boleh ada di mana pun.
        If raw.IndexOf("@"c) >= 0 OrElse raw.IndexOf("\"c) >= 0 Then Return StartUrlOverride.Rejected
        Dim u As Uri = ParseHttpsAddress(raw)
        If u Is Nothing OrElse Not IsMainHost(u.Host) Then Return StartUrlOverride.Rejected
        Dim canonical As String = u.AbsoluteUri
        Dim again As Uri = ParseHttpsAddress(canonical)
        If again Is Nothing OrElse Not IsMainHost(again.Host) OrElse
           Not String.Equals(again.Host, u.Host, StringComparison.OrdinalIgnoreCase) Then Return StartUrlOverride.Rejected
        If Not canonical.StartsWith("https://" & again.Host.ToLowerInvariant() & "/", StringComparison.Ordinal) Then Return StartUrlOverride.Rejected
        url = canonical
        Return StartUrlOverride.Accepted
    End Function

    ' Alamat awal + host utama yang berlaku. Setelan yang ditolak = alamat bawaan dipakai.
    Friend Function ResolveStart(settings As WindowTestSettings) As WindowStart
        Dim start As New WindowStart With {.Url = DefaultStartUrl, .OverrideResult = StartUrlOverride.NotSet}
        If settings IsNot Nothing Then
            Dim url As String = Nothing
            start.OverrideResult = ResolveStartUrl(settings.StartUrl, url)
            If start.OverrideResult = StartUrlOverride.Accepted Then start.Url = url
        End If
        Dim parsed As Uri = ParseHttpsAddress(start.Url)
        start.PrimaryHost = If(parsed Is Nothing, "", parsed.Host.ToLowerInvariant())
        Return start
    End Function

    ' ---------------------------------------------------------------- tampilan

    ' Versi "X.Y.Z" dari teks versi; selain angka dan titik → "0.0.0".
    Friend Function CleanAppVersion(version As String) As String
        Dim text As String = If(version, "").Trim()
        If text.Length = 0 OrElse text.Length > 32 Then Return "0.0.0"
        For Each c As Char In text
            If Not ((c >= "0"c AndAlso c <= "9"c) OrElse c = "."c) Then Return "0.0.0"
        Next
        Return text
    End Function

    ' Pengenal browser jendela: pengenal bawaan WebView2 + " GamaPOSDesktop/<versi>". Pengenal bawaan
    ' kosong → "" (artinya: jangan diubah).
    Friend Function BuildUserAgent(defaultUserAgent As String, version As String) As String
        Dim baseText As String = If(defaultUserAgent, "").Trim()
        If baseText = "" Then Return ""
        Dim suffix As String = AppToken & "/" & CleanAppVersion(version)
        If baseText.IndexOf(AppToken & "/", StringComparison.Ordinal) >= 0 Then Return baseText
        Return baseText & " " & suffix
    End Function

    ' Teks pengganti host di judul bila halaman yang tampil bukan alamat https biasa.
    Friend Const UnknownHostLabel As String = "alamat lain"

    Private Function HostOfAddress(address As String) As String
        If address Is Nothing Then Return ""
        Dim text As String = address.Trim()
        If text.StartsWith("blob:", StringComparison.OrdinalIgnoreCase) Then text = text.Substring(5)
        Dim u As Uri = ParseHttpsAddress(text)
        If u Is Nothing Then Return ""
        Return u.Host.ToLowerInvariant()
    End Function

    ' Host yang ditulis di judul jendela: host halaman yang SEDANG tampil (CoreWebView2.Source), bukan
    ' host alamat awal — potret layar bukti harus menunjukkan halaman mana yang terlihat. Selagi belum
    ' ada halaman (komponen baru dibuat, "about:blank"): host alamat yang sedang dibuka jendela itu.
    ' Halaman yang alamatnya bukan https biasa tidak diberi nama host mana pun.
    Friend Function TitleHost(currentAddress As String, pendingAddress As String) As String
        Dim current As String = If(currentAddress, "").Trim()
        If current.Length = 0 OrElse current.StartsWith("about:", StringComparison.OrdinalIgnoreCase) Then
            Return HostOfAddress(pendingAddress)
        End If
        Dim host As String = HostOfAddress(current)
        If host = "" Then Return UnknownHostLabel
        Return host
    End Function

    ' Catatan "halaman pertama" (sekali per jendela), diputuskan tiap satu navigasi halaman utama selesai.
    ' `isSuccess` = CoreWebView2NavigationCompletedEventArgs.IsSuccess; `shownAddress` = alamat yang tampil
    ' sesudahnya (hanya untuk memutuskan; tidak pernah dicatat).
    '   - Loaded: navigasi BERHASIL dan yang tampil halaman yang boleh menjadi halaman utama jendela.
    '     Dicatat sekali; sesudah itu tidak ada catatan lagi. Hanya baris inilah bukti "halaman dimuat".
    '   - Failed: navigasi selesai TANPA berhasil (tanpa jaringan, server menolak, dibatalkan) sebelum
    '     ada halaman yang dimuat. Dicatat sekali; halaman yang berhasil sesudahnya tetap dicatat Loaded.
    '   - Navigasi berhasil ke alamat yang bukan halaman (dokumen kosong) tidak dicatat sama sekali.
    Friend Function DecideFirstPageNote(isSuccess As Boolean, shownAddress As String, loadedNoted As Boolean,
                                        failedNoted As Boolean) As FirstPageNote
        If loadedNoted Then Return FirstPageNote.None
        If isSuccess Then Return If(IsAllowedTopLevel(shownAddress), FirstPageNote.Loaded, FirstPageNote.None)
        Return If(failedNoted, FirstPageNote.None, FirstPageNote.Failed)
    End Function

    ' Teks kedua catatan itu, tanpa alamat halaman. Smoke CI menuntut FirstPageLoadedText sebagai bukti
    ' halaman dimuat dan tidak menerima FirstPageFailedText; keduanya sengaja tidak saling memuat.
    Friend Const FirstPageLoadedText As String = "halaman pertama dimuat"
    Friend Const FirstPageFailedText As String = "halaman pertama gagal dimuat"

    ' Judul jendela. Di jendela percobaan dan bila berkas setelan uji ada, host halaman yang tampil
    ' (TitleHost) selalu ditulis, supaya potret layar menunjukkan jendela itu sedang menampilkan apa.
    Friend Function BuildWindowTitle(documentTitle As String, shownHost As String, testSettingsPresent As Boolean,
                                     overrideResult As StartUrlOverride) As String
        Dim page As New StringBuilder()
        For Each c As Char In If(documentTitle, "")
            If page.Length >= 80 Then Exit For
            page.Append(If(Char.IsControl(c), " "c, c))
        Next
        Dim title As String = page.ToString().Trim()
        ' Judul halaman web berakhiran nama aplikasi sesudah tanda pisah ("Masuk — GamaPOS"); nama itu
        ' tidak diulang. "Tentang GamaPOS" (tanpa tanda pisah) dibiarkan utuh.
        If title.EndsWith("GamaPOS", StringComparison.OrdinalIgnoreCase) Then
            Dim head As String = title.Substring(0, title.Length - 7).TrimEnd()
            Dim separators As Char() = {"—"c, "–"c, "-"c, "|"c}
            If head.Length = 0 Then
                title = ""
            ElseIf Array.IndexOf(separators, head(head.Length - 1)) >= 0 Then
                title = head.TrimEnd(separators).Trim()
            End If
        End If
        Dim app As String = "GamaPOS"
        If TrialBuild OrElse testSettingsPresent Then
            app &= If(TrialBuild, " percobaan", " uji") & ": " & If(shownHost, "")
            If overrideResult = StartUrlOverride.Rejected Then app &= " (alamat uji ditolak)"
        End If
        If title = "" Then Return app
        Return title & " — " & app
    End Function

    ' ---------------------------------------------------------------- menutup jendela (DA-22)

    ' Skrip SATU ARAH (jendela → halaman) yang hanya menjawab true/false: adakah kunci simpanan troli
    ' atau baris isian kasir di simpanan tab (sessionStorage) atau simpanan tetap (localStorage).
    ' Web menghapus kunci itu saat ketiga troli kosong. Tidak membaca ISI troli.
    Friend ReadOnly CartCheckScript As String =
        "(function(){try{var p=['" & CartKeyPrefix & "','" & EntryKeyPrefix & "'];" &
        "var names=['sessionStorage','localStorage'];" &
        "for(var n=0;n<names.length;n++){var s=null;try{s=window[names[n]];}catch(e){s=null;}" &
        "if(!s)continue;for(var i=0;i<s.length;i++){var k=s.key(i);" &
        "if(typeof k==='string'&&(k.indexOf(p[0])===0||k.indexOf(p[1])===0))return true;}}}" &
        "catch(e){}return false;})()"

    ' Jawaban ExecuteScriptAsync (teks JSON). Hanya "true" persis yang berarti troli berisi; jawaban
    ' lain (null, galat, teks lain) = tidak tahu = jendela tertutup tanpa bertanya.
    Friend Function ParseCartCheckResult(json As String) As Boolean
        Return String.Equals(If(json, "").Trim(), "true", StringComparison.Ordinal)
    End Function

    ' Halaman yang boleh ditanyai soal troli: hanya halaman https di host utama jendela. Simpanan
    ' troli milik asal itu; halaman lain (halaman bayar, galat) tidak ditanyai.
    Friend Function ShouldAskPageAboutCart(currentAddress As String, primaryHost As String) As Boolean
        If String.IsNullOrEmpty(primaryHost) Then Return False
        Dim u As Uri = ParseHttpsAddress(currentAddress)
        Return u IsNot Nothing AndAlso String.Equals(u.Host, primaryHost, StringComparison.OrdinalIgnoreCase)
    End Function

    ' ---------------------------------------------------------------- mesin browser mati (DA-23)

    ' `failureKind` = CoreWebView2ProcessFailedKind.ToString(). `recentRecoveries` = pemulihan sendiri
    ' yang sudah dilakukan jendela ini dalam RecoveryWindow terakhir.
    '   RenderProcessExited   proses halaman mati → muat ulang
    '   BrowserProcessExited  proses browser mati, komponennya tertutup → dibuat ulang
    '   lainnya (GPU, utilitas, bingkai, tidak menanggapi) → WebView2 memulihkan sendiri / hanya kabar
    Friend Function DecideRecovery(failureKind As String, recentRecoveries As Integer) As RecoveryAction
        Dim action As RecoveryAction
        Select Case If(failureKind, "")
            Case "RenderProcessExited" : action = RecoveryAction.Reload
            Case "BrowserProcessExited" : action = RecoveryAction.Recreate
            Case Else : Return RecoveryAction.None
        End Select
        If recentRecoveries >= MaxRecoveries Then Return RecoveryAction.GiveUp
        Return action
    End Function

    ' Berapa pemulihan yang masih terhitung "baru saja". `timestamps` dan `now` dalam detik
    ' (penghitung waktu tetap); urutan bebas.
    Friend Function CountRecentRecoveries(timestamps As IEnumerable(Of Double), nowSeconds As Double) As Integer
        If timestamps Is Nothing Then Return 0
        Dim count As Integer = 0
        For Each t As Double In timestamps
            If t <= nowSeconds AndAlso nowSeconds - t < RecoveryWindow.TotalSeconds Then count += 1
        Next
        Return count
    End Function

End Module
