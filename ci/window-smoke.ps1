# Smoke jendela GamaPOS di CI (windows-latest). Papan gamapos-go-2 board-desktop-app, DA-33.
#
# Menyalakan GamaPOS.exe hasil build di desktop runner dan memeriksa hal yang bisa dibuktikan TANPA
# masuk ke toko mana pun dan tanpa bergantung pada isi halaman. Programnya sama persis dengan yang
# dirilis; setelan uji (start_url) mengalihkannya ke staging, jadi runner tidak pernah membuka produksi:
#   1. komputer tanpa WebView2 (ditiru lewat setelan uji, atau sungguhan bila runner tidak punya):
#      pesan dengan dua tombol tampil, komponen WebView2 tidak dibuat, program tidak berhenti dengan
#      galat. Alamat uji di nyala ini sengaja di luar gamapos.id: catatan jendela harus menulisnya
#      ditolak, dan host utamanya kembali ke bawaan (app.gamapos.id; tidak ada halaman yang dibuka);
#   2. jendela terbuka dengan judul yang menyebut staging; proses WebView2 memakai folder data
#      %LOCALAPPDATA%\GamaPOS\window\ (bukan di samping exe, bukan di folder pemasangan agen);
#   3. exe dinyalakan kedua kali: proses kedua keluar, jendela tetap satu;
#   4. proses WebView2 dimatikan paksa: jendela tetap hidup dan membuat ulang komponennya;
#   5. tombol tutup: program berakhir dengan rapi;
#   6. saklar pemeriksaan jaringan lokal sampai ke proses WebView2;
#   8. pembuatan komponen WebView2 digagalkan dengan sengaja (setelan uji fail_view_starts): 2 kali =
#      jendela mencoba lagi sendiri dan terbuka tanpa tindakan pengguna; 4 kali = sesudah tiga
#      percobaan ulang pengguna ditanya "Coba lagi / Tutup", dan "Coba lagi" membuka halamannya.
#      Lalu permintaan halaman digagalkan sekali SESUDAH komponen sungguhan jadi (fail_navigations):
#      jendela mencoba lagi sendiri dengan lingkungan WebView2 yang dibuat ulang, dan halamannya dimuat;
#   9. tombol "Pasang WebView2" dijalankan lewat kode produk: pemasang resmi terunduh, tanda tangan
#      Microsoft lolos, pemasang dijalankan dengan "/silent /install", kode keluarnya dicatat. Runner
#      sudah punya WebView2, jadi ini BUKAN bukti pemasangan dari keadaan kosong;
#  10. kedua program di satu folder, agen mati: jendela dibuka langsung dan agen menyala, tepat satu
#      (DA-31). Agen dimatikan selagi jendela terbuka: tidak dinyalakan lagi. Lalu jendela dimatikan
#      paksa dan exe agen langsung dijalankan seperti Update.exe menjalankannya saat aplikasi dicopot
#      (--veloapp-uninstall): catatan nyala otomatis dan folder data jendela hilang.
# Di akhir: pengenal taskbar terpasang di TIAP nyala (satu baris catatan per nyala, dituntut jumlahnya).
# Yang TIDAK dibuktikan di sini: tombol kasir, login, cetak, bayar, layar penuh, menu klik kanan, ikon,
# Setup.exe, dan pembaruan (mesin uji).
# Halaman yang dibuka hanya halaman masuk staging; tidak ada yang diketik atau diklik di halaman.
#
# "Halaman dimuat" di langkah 8 dan 9 berarti catatan jendela memuat "halaman pertama dimuat": baris
# itu hanya ditulis untuk navigasi yang BERHASIL ke halaman yang boleh tampil di jendela. Navigasi yang
# selesai tanpa berhasil (staging tidak terjangkau dari runner, halaman galat WebView2, dibatalkan)
# ditulis "halaman pertama gagal dimuat" dan membuat langkah-langkah itu GAGAL. Jadi smoke ini merah
# bila staging tidak bisa dibuka dari runner: disengaja, karena tanpa itu "halaman dimuat" bukan bukti.
#
# Berkas ini sengaja ASCII saja (dijalankan Windows PowerShell 5.1).
#
# Pakai: .\ci\window-smoke.ps1 -Exe .\src\PosWindow\bin\Release\net48\GamaPOS.exe `
#            -AgentDir .\src\SpikeTransport\bin\Release\net48 -OutDir window-smoke
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$AgentDir,
    [string]$OutDir = "window-smoke"
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$exePath  = (Resolve-Path $Exe).Path
$dataDir  = Join-Path $env:LOCALAPPDATA "GamaPOS"
$settings = Join-Path $dataDir "window-test-settings.txt"
$userData = Join-Path $dataDir "window"
$logDir   = Join-Path $env:LOCALAPPDATA "GamaPrintAgent\logs"
$agentName = "GamaPrintAgent.SpikeTransport"
$staging  = "start_url=https://staging.gamapos.id/"
New-Item -ItemType Directory -Force -Path $dataDir, $OutDir | Out-Null
$script:fail = @()
# Hal yang disengaja BUKAN kegagalan uji tetapi juga tidak terbukti di run ini; dicetak ulang di akhir.
$script:unproven = @()
# Jumlah nyala proses jendela PERTAMA (yang memegang kunci dan menulis catatan); proses kedua tidak dihitung.
$script:starts = 0

function Fail($msg) { $script:fail += $msg; Write-Host "FAIL  $msg" -ForegroundColor Red }
function Ok($msg)   { Write-Host "ok    $msg" -ForegroundColor Green }
function Unproven($msg) { $script:unproven += $msg; Write-Host "TIDAK TERBUKTI  $msg" -ForegroundColor Yellow }

function Wait-Until([scriptblock]$Condition, [int]$Seconds) {
    $deadline = (Get-Date).AddSeconds($Seconds)
    do {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 500
    } while ((Get-Date) -lt $deadline)
    return [bool](& $Condition)
}

# Cara resmi Microsoft memeriksa WebView2 Runtime: nilai "pv" di tiga tempat registry.
function Get-RuntimeVersion {
    $id = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}"
    foreach ($key in "HKLM:\SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\$id",
                     "HKLM:\SOFTWARE\Microsoft\EdgeUpdate\Clients\$id",
                     "HKCU:\Software\Microsoft\EdgeUpdate\Clients\$id") {
        $pv = (Get-ItemProperty -Path $key -Name pv -ErrorAction SilentlyContinue).pv
        if ($pv -and $pv -ne "0.0.0.0") { return [string]$pv }
    }
    return ""
}

function Get-WindowProcesses { @(Get-Process -Name "GamaPOS" -ErrorAction SilentlyContinue) }

# Start-Process -PassThru baru mengisi ExitCode bila pegangan prosesnya sudah diambil.
# -Second = dinyalakan selagi jendela lain hidup (proses kedua: keluar sendiri, tidak menulis catatan).
function Start-Window([switch]$Second) {
    if (-not $Second) { $script:starts++ }
    $p = Start-Process -FilePath $exePath -PassThru
    $null = $p.Handle
    return $p
}

# Proses WebView2 milik jendela ini: baris perintahnya memuat folder data jendela.
function Get-ViewProcesses {
    @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -like "*GamaPOS\window*" })
}

function Stop-Everything {
    Get-Process -Name $agentName -ErrorAction SilentlyContinue | ForEach-Object { try { $_.Kill() } catch { } }
    Get-WindowProcesses | ForEach-Object { try { $_.Kill() } catch { } }
    Get-ViewProcesses | ForEach-Object { try { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue } catch { } }
    [void](Wait-Until { (Get-WindowProcesses).Count -eq 0 -and (Get-ViewProcesses).Count -eq 0 } 20)
}

function Set-TestSettings([string[]]$Lines) {
    if ($null -eq $Lines -or $Lines.Count -eq 0) { Remove-Item $settings -Force -ErrorAction SilentlyContinue; return }
    Set-Content -Path $settings -Value $Lines -Encoding ASCII
}

function Get-Title($Process) {
    try { $Process.Refresh(); return [string]$Process.MainWindowTitle } catch { return "" }
}

# Potret layar hanya bahan lihat (berkas hasil run); gagal memotret bukan kegagalan uji.
function Save-Screen([string]$Name) {
    try {
        $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
        $bmp = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
        $g = [System.Drawing.Graphics]::FromImage($bmp)
        $g.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size)
        $g.Dispose()
        $bmp.Save((Join-Path $OutDir $Name), [System.Drawing.Imaging.ImageFormat]::Png)
        $bmp.Dispose()
    } catch { Write-Host "potret layar $Name tidak tersimpan: $($_.Exception.Message)" -ForegroundColor Yellow }
}

# Teks tombol di jendela utama proses, dibaca langsung dari Windows (EnumChildWindows + GetWindowText).
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class GamaSmokeWindows {
    private delegate bool EnumProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    // Menekan satu tombol (BM_CLICK) yang teksnya persis sama. False bila tombolnya tidak ada.
    public static bool ClickChild(IntPtr parent, string classPart, string text) {
        IntPtr target = IntPtr.Zero;
        EnumChildWindows(parent, delegate(IntPtr window, IntPtr parameter) {
            var name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            if (name.ToString().IndexOf(classPart, StringComparison.OrdinalIgnoreCase) >= 0) {
                var caption = new StringBuilder(512);
                GetWindowText(window, caption, caption.Capacity);
                if (caption.ToString() == text) { target = window; return false; }
            }
            return true;
        }, IntPtr.Zero);
        if (target == IntPtr.Zero) { return false; }
        return PostMessage(target, 0x00F5, IntPtr.Zero, IntPtr.Zero);
    }
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    // Semua jendela tingkat atas yang terlihat milik satu proses (termasuk kotak pesan yang dimiliki jendela utama).
    private static List<IntPtr> TopWindows(int processId) {
        var found = new List<IntPtr>();
        EnumWindows(delegate(IntPtr window, IntPtr parameter) {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner == (uint)processId && IsWindowVisible(window)) { found.Add(window); }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static string[] ProcessChildTexts(int processId, string classPart) {
        var found = new List<string>();
        foreach (IntPtr top in TopWindows(processId)) { found.AddRange(ChildTexts(top, classPart)); }
        return found.ToArray();
    }
    public static bool ClickProcessChild(int processId, string classPart, string text) {
        foreach (IntPtr top in TopWindows(processId)) { if (ClickChild(top, classPart, text)) { return true; } }
        return false;
    }
    public static string[] ChildTexts(IntPtr parent, string classPart) {
        var found = new List<string>();
        EnumChildWindows(parent, delegate(IntPtr window, IntPtr parameter) {
            var name = new StringBuilder(256);
            GetClassName(window, name, name.Capacity);
            if (name.ToString().IndexOf(classPart, StringComparison.OrdinalIgnoreCase) >= 0) {
                var text = new StringBuilder(512);
                GetWindowText(window, text, text.Capacity);
                found.Add(text.ToString());
            }
            return true;
        }, IntPtr.Zero);
        return found.ToArray();
    }
}
"@

function Get-ButtonNames($Process) {
    try {
        $Process.Refresh()
        if ($Process.MainWindowHandle -eq [IntPtr]::Zero) { return @() }
        return @([GamaSmokeWindows]::ChildTexts($Process.MainWindowHandle, "BUTTON"))
    } catch {
        Write-Host "tombol tidak terbaca: $($_.Exception.Message)" -ForegroundColor Yellow
        return @()
    }
}

# Teks tombol di SEMUA jendela proses (kotak pesan yang dimiliki jendela utama bukan "jendela utama" proses).
function Get-ProcessButtonNames($Process) {
    try { return @([GamaSmokeWindows]::ProcessChildTexts($Process.Id, "BUTTON")) }
    catch {
        Write-Host "tombol proses tidak terbaca: $($_.Exception.Message)" -ForegroundColor Yellow
        return @()
    }
}

# Seluruh catatan jendela (logs\window-*.log) sebagai satu teks; "" bila belum ada.
function Get-WindowLog {
    $files = @(Get-ChildItem $logDir -Filter "window-*.log" -ErrorAction SilentlyContinue | Sort-Object Name)
    if ($files.Count -eq 0) { return "" }
    $parts = @($files | ForEach-Object { Get-Content $_.FullName -Raw -ErrorAction SilentlyContinue })
    return [string]($parts -join "`n")
}

# Berapa kali sebuah pola muncul di catatan jendela.
function Get-LogCount([string]$Pattern) { return [regex]::Matches((Get-WindowLog), $Pattern).Count }

# Teks catatan jendela untuk halaman pertama (WindowRules.FirstPageLoadedText / FirstPageFailedText).
# Yang pertama hanya ditulis untuk navigasi yang berhasil; hanya itu bukti "halaman dimuat".
$pageLoaded = "halaman pertama dimuat"
$pageFailed = "halaman pertama gagal dimuat"

# Untuk pesan gagal: baris "gagal dimuat" terakhir di catatan jendela (jenis kegagalan menurut WebView2,
# tanpa alamat), atau "" bila tidak ada.
function Get-PageFailureNote {
    $found = [regex]::Matches((Get-WindowLog), ($pageFailed + "[^\r\n]*"))
    if ($found.Count -eq 0) { return "" }
    return " [catatan jendela: $($found[$found.Count - 1].Value)]"
}

function Close-Gracefully($Process, [string]$What) {
    try { $Process.Refresh() } catch { }
    try { [void]$Process.CloseMainWindow() } catch { }
    if ($Process.WaitForExit(20000)) {
        if ($Process.ExitCode -eq 0) { Ok "$What tertutup rapi (kode 0)" } else { Fail "$What berakhir dengan kode $($Process.ExitCode)" }
    } else {
        Fail "$What tidak tertutup dalam 20 detik sesudah tombol tutup"
    }
}

$testTitle = "GamaPOS uji: staging.gamapos.id"

try {
    Stop-Everything
    Remove-Item (Join-Path $logDir "window-*.log") -Force -ErrorAction SilentlyContinue
    $runtime = Get-RuntimeVersion
    Write-Host "WebView2 Runtime di runner: $(if ($runtime) { $runtime } else { '(tidak ada)' })"

    # ---- 1) Komputer tanpa WebView2 (DA-25) -------------------------------------------------------
    $badStart = "start_url=https://staging.gamapos.id.example.com/"
    if ($runtime) { Set-TestSettings @($badStart, "simulate_missing_webview2=1") } else { Set-TestSettings @($badStart) }
    $missing = Start-Window
    if (Wait-Until { (Get-Title $missing) -eq "GamaPOS" } 45) {
        Ok "tanpa WebView2$(if ($runtime) { ' (ditiru)' }): pesan tampil"
    } else {
        Fail "tanpa WebView2: pesan tidak tampil (judul: '$(Get-Title $missing)', hidup: $(-not $missing.HasExited))"
    }
    Save-Screen "1-tanpa-webview2.png"
    $buttons = Get-ButtonNames $missing
    Write-Host "tombol pesan: $($buttons -join ' | ')"
    if (($buttons -contains "Pasang WebView2") -and ($buttons -contains "Buka di browser")) { Ok "pesan punya dua tombol: Pasang WebView2, Buka di browser" }
    else { Fail "tombol pesan tanpa WebView2 tidak lengkap: $($buttons -join ' | ')" }
    if ($missing.HasExited) { Fail "program berhenti saat WebView2 tidak ada (kode $($missing.ExitCode))" }
    if ((Get-WindowLog) -match "menyala; host utama app\.gamapos\.id; setelan uji ada \(alamat: Rejected") { Ok "alamat uji di luar gamapos.id ditolak, host utama kembali ke bawaan" }
    else { Fail "catatan jendela tidak menulis alamat uji yang ditolak dengan host utama bawaan" }
    if ((Get-ViewProcesses).Count -ne 0) { Fail "komponen WebView2 dibuat walau dianggap tidak ada" } else { Ok "komponen WebView2 tidak dibuat" }
    if (-not $missing.HasExited) { Close-Gracefully $missing "pesan tanpa WebView2" }
    Stop-Everything

    if (-not $runtime) {
        # Runner tanpa WebView2: pasang lewat pemasang resmi Microsoft supaya sisa uji tetap berjalan.
        Write-Host "memasang WebView2 Runtime di runner (pemasang resmi Microsoft)..."
        $setup = Join-Path $env:TEMP "MicrosoftEdgeWebview2Setup.exe"
        Invoke-WebRequest -Uri "https://go.microsoft.com/fwlink/p/?LinkId=2124703" -OutFile $setup -UseBasicParsing
        $installer = Start-Process -FilePath $setup -ArgumentList "/silent", "/install" -PassThru -Wait
        $runtime = Get-RuntimeVersion
        if (-not $runtime) { throw "WebView2 Runtime tidak terpasang di runner (kode pemasang $($installer.ExitCode)); sisa uji tidak bisa berjalan" }
        Write-Host "WebView2 Runtime terpasang: $runtime"
    }

    # ---- 2) Jendela terbuka, folder data di tempat yang benar (DA-10, DA-14) ----------------------
    Set-TestSettings @($staging)
    $window = Start-Window
    if (Wait-Until { (Get-Title $window) -like "*$testTitle*" } 60) { Ok "jendela terbuka, judul: '$(Get-Title $window)'" }
    else { Fail "jendela tidak terbuka dengan judul staging (judul: '$(Get-Title $window)', hidup: $(-not $window.HasExited))" }
    if (Wait-Until { (Get-ViewProcesses).Count -ge 1 } 60) { Ok "proses WebView2 hidup dengan folder data jendela ($((Get-ViewProcesses).Count) proses)" }
    else { Fail "tidak ada proses WebView2 yang memakai folder data jendela" }
    if (Test-Path (Join-Path $userData "EBWebView")) { Ok "folder data: $userData\EBWebView" } else { Fail "folder data $userData\EBWebView tidak terbentuk" }
    $beside = @(Get-ChildItem (Split-Path $exePath) -Directory -Filter "*.WebView2" -ErrorAction SilentlyContinue)
    if (Test-Path (Join-Path $env:LOCALAPPDATA "GamaPrintAgent\window")) { Fail "ada folder data jendela di dalam folder pemasangan agen" }
    if ($beside.Count -ne 0) { Fail "ada folder data WebView2 di samping exe: $($beside.Name -join ', ')" } else { Ok "tidak ada folder data di samping exe" }
    # Nyala pertama WebView2 dengan folder data baru lambat di runner: tunggu halaman pertama selesai,
    # berhasil atau gagal (paling lama semenit), supaya potret layar memuat halamannya. Bukan syarat
    # lulus di langkah ini; halaman yang BERHASIL dimuat dituntut di langkah 8 dan 9.
    [void](Wait-Until { (Get-WindowLog) -match "$pageLoaded|$pageFailed" } 60)
    Start-Sleep -Seconds 2
    Save-Screen "2-jendela-terbuka.png"
    Write-Host "judul sesudah halaman pertama selesai: '$(Get-Title $window)'$(Get-PageFailureNote)"
    # Pustaka pemuat WebView2: ketiga arsitektur ada di runtimes\, tidak ada salinan lepas di samping exe,
    # dan yang BENAR-BENAR dimuat proses jendela adalah milik folder exe (bukan pustaka bernama sama dari PATH).
    $exeDir = Split-Path $exePath
    $binFiles = @(Get-ChildItem $exeDir -Recurse -File | ForEach-Object { $_.FullName.Substring($exeDir.Length + 1) } | Sort-Object)
    Write-Host "isi folder exe ($($binFiles.Count)): $($binFiles -join ', ')"
    foreach ($arch in "win-x64", "win-x86", "win-arm64") {
        if ($binFiles -notcontains "runtimes\$arch\native\WebView2Loader.dll") { Fail "pemuat WebView2 $arch tidak ada di hasil bangun" }
    }
    if ($binFiles -contains "WebView2Loader.dll") { Fail "ada WebView2Loader.dll lepas di samping exe (hasil bangun bukan AnyCPU)" }
    $loaded = @()
    try { $window.Refresh(); $loaded = @($window.Modules | Where-Object { $_.ModuleName -like "WebView2Loader*" } | ForEach-Object { $_.FileName }) }
    catch { Write-Host "modul proses jendela tidak terbaca: $($_.Exception.Message)" -ForegroundColor Yellow }
    Write-Host "pemuat WebView2 yang dimuat proses jendela: $($loaded -join ', ')"
    if ($loaded.Count -eq 1 -and $loaded[0].StartsWith($exeDir, [StringComparison]::OrdinalIgnoreCase)) { Ok "pemuat WebView2 dimuat dari folder exe sendiri" }
    else { Fail "pemuat WebView2 tidak dimuat dari folder exe sendiri: $($loaded -join ', ')" }
    # ---- 3) Dinyalakan kedua kali: tetap satu jendela ---------------------------------------------
    $second = Start-Window -Second
    if ($second.WaitForExit(20000)) {
        if ($second.ExitCode -eq 0) { Ok "proses kedua keluar sendiri (kode 0)" } else { Fail "proses kedua keluar dengan kode $($second.ExitCode)" }
    } else {
        Fail "proses kedua tidak keluar"
        try { $second.Kill() } catch { }
    }
    if ((Get-WindowProcesses).Count -eq 1 -and -not $window.HasExited) { Ok "tetap satu proses jendela" }
    else { Fail "jumlah proses jendela sesudah dinyalakan kedua kali: $((Get-WindowProcesses).Count)" }

    # ---- 4) Proses WebView2 dimatikan paksa: jendela pulih (DA-23) --------------------------------
    $before = @(Get-ViewProcesses | ForEach-Object { $_.ProcessId })
    $before | ForEach-Object { Stop-Process -Id $_ -Force -ErrorAction SilentlyContinue }
    $recovered = Wait-Until {
        $now = @(Get-ViewProcesses | ForEach-Object { $_.ProcessId })
        ($now.Count -ge 1) -and (@($now | Where-Object { $before -contains $_ }).Count -eq 0)
    } 60
    if ($recovered -and -not $window.HasExited) { Ok "sesudah $($before.Count) proses WebView2 dimatikan: jendela hidup dan komponennya dibuat ulang" }
    else { Fail "jendela tidak pulih sesudah proses WebView2 dimatikan (hidup: $(-not $window.HasExited), proses WebView2: $((Get-ViewProcesses).Count))" }
    Start-Sleep -Seconds 6
    Save-Screen "4-sesudah-pulih.png"
    $logText = (Get-ChildItem $logDir -Filter "window-*.log" -ErrorAction SilentlyContinue | Get-Content -Raw -ErrorAction SilentlyContinue) -join "`n"
    if ($logText -match "BrowserProcessExited") { Ok "catatan jendela mencatat proses browser berakhir" }
    else { Fail "catatan jendela tidak mencatat BrowserProcessExited" }

    # ---- 5) Tombol tutup -------------------------------------------------------------------------
    if (-not $window.HasExited) { Close-Gracefully $window "jendela" }
    Stop-Everything

    # ---- 6) Saklar pemeriksaan jaringan lokal ------------------------------------------------------
    Set-TestSettings @($staging, "local_network_checks=1")
    $checked = Start-Window
    if (Wait-Until { @(Get-ViewProcesses | Where-Object { $_.CommandLine -like "*msWebViewAllowLocalNetworkAccessChecks*" }).Count -ge 1 } 60) {
        Ok "saklar pemeriksaan jaringan lokal sampai ke proses WebView2"
    } else { Fail "saklar pemeriksaan jaringan lokal tidak terlihat di proses WebView2" }
    if (-not $checked.HasExited) { Close-Gracefully $checked "jendela (pemeriksaan jaringan lokal)" }
    Stop-Everything

    # ---- 8) Komponen WebView2 gagal dibuat: coba lagi sendiri, lalu pengguna ditanya ----------------
    # Kegagalannya buatan (setelan uji fail_view_starts menggagalkan N pembuatan komponen pertama di
    # proses itu); yang dibuktikan adalah jalur sesudahnya, yang sama untuk kegagalan sungguhan.
    # 8a) dua kegagalan: dua percobaan ulang sendiri (jeda 1 dan 2 detik), lalu halaman dimuat TANPA
    #     tindakan pengguna dan tanpa pesan.
    Set-TestSettings @($staging, "fail_view_starts=2")
    $mark = (Get-WindowLog).Length
    $retried = Start-Window
    $sinceMark = { $all = Get-WindowLog; if ($all.Length -gt $mark) { $all.Substring($mark) } else { "" } }
    if (Wait-Until { (& $sinceMark) -match $pageLoaded } 120) {
        $part = & $sinceMark
        $failures = [regex]::Matches($part, "komponen WebView2 tidak bisa disiapkan").Count
        $selfRetries = [regex]::Matches($part, "komponen WebView2 dicoba lagi sendiri \([0-9]+ dari 3\)").Count
        if ($failures -eq 2 -and $selfRetries -eq 2 -and $part -match "dicoba lagi sendiri \(1 dari 3\)" -and $part -match "dicoba lagi sendiri \(2 dari 3\)") {
            Ok "komponen gagal dibuat 2 kali: jendela mencoba lagi sendiri 2 kali lalu memuat halaman tanpa tindakan pengguna: '$(Get-Title $retried)'"
        } else {
            Fail "coba-lagi-sendiri tidak berjalan seperti seharusnya (gagal: $failures, coba lagi sendiri: $selfRetries; seharusnya 2 dan 2)"
        }
        $asked = @(Get-ProcessButtonNames $retried)
        if ($asked -contains "Coba lagi") { Fail "pesan 'Coba lagi' tampil walau jatah coba-lagi-sendiri belum habis" }
        if ((Get-Title $retried) -notlike "*$testTitle*") { Fail "judul sesudah coba-lagi-sendiri bukan staging: '$(Get-Title $retried)'" }
    } else {
        Fail "komponen gagal dibuat 2 kali: jendela tidak berhasil memuat halaman dalam 120 detik (judul: '$(Get-Title $retried)', hidup: $(-not $retried.HasExited))$(Get-PageFailureNote)"
    }
    Save-Screen "8a-coba-lagi-sendiri.png"
    if (-not $retried.HasExited) { Close-Gracefully $retried "jendela sesudah coba-lagi-sendiri" }
    Stop-Everything

    # 8b) empat kegagalan: tiga percobaan ulang sendiri habis, kegagalan keempat ditanyakan ke pengguna
    #     ("Coba lagi" / "Tutup"); "Coba lagi" ditekan dan halaman dimuat.
    Set-TestSettings @($staging, "fail_view_starts=4")
    $mark = (Get-WindowLog).Length
    $exhausted = Start-Window
    $exhaustedClosable = $false
    if (Wait-Until { (Get-ProcessButtonNames $exhausted) -contains "Coba lagi" } 120) {
        $part = & $sinceMark
        $failures = [regex]::Matches($part, "komponen WebView2 tidak bisa disiapkan").Count
        $selfRetries = [regex]::Matches($part, "komponen WebView2 dicoba lagi sendiri \([0-9]+ dari 3\)").Count
        $buttons = @(Get-ProcessButtonNames $exhausted)
        Write-Host "tombol pesan sesudah jatah habis: $($buttons -join ' | ')"
        if ($failures -eq 4 -and $selfRetries -eq 3 -and $part -match "dicoba lagi sendiri \(3 dari 3\)" -and ($buttons -contains "Tutup") -and $part -notmatch "$pageLoaded|$pageFailed") {
            Ok "komponen gagal dibuat 4 kali: 3 percobaan ulang sendiri, lalu pengguna ditanya (Coba lagi / Tutup)"
        } else {
            Fail "jatah coba-lagi-sendiri tidak habis seperti seharusnya (gagal: $failures, coba lagi sendiri: $selfRetries; seharusnya 4 dan 3; tombol: $($buttons -join ' | '))"
        }
        Save-Screen "8b-pesan-coba-lagi.png"
        # Tombol ditekan paling banyak tiga kali: pesan yang belum aktif bisa mengabaikan tekanan pertama.
        $clicked = $false
        foreach ($attempt in 1..3) {
            if (-not [GamaSmokeWindows]::ClickProcessChild($exhausted.Id, "BUTTON", "Coba lagi")) { break }
            $clicked = $true
            if (Wait-Until { (Get-ProcessButtonNames $exhausted) -notcontains "Coba lagi" } 6) { break }
        }
        if ($clicked) {
            if (Wait-Until { (& $sinceMark) -match $pageLoaded } 120) {
                $exhaustedClosable = $true
                Ok "tombol Coba lagi ditekan: halaman berhasil dimuat: '$(Get-Title $exhausted)'"
            } else {
                Fail "tombol Coba lagi ditekan tetapi halaman tidak berhasil dimuat dalam 120 detik (judul: '$(Get-Title $exhausted)')$(Get-PageFailureNote)"
            }
        } else {
            Fail "tombol Coba lagi tidak bisa ditekan"
        }
    } else {
        Fail "komponen gagal dibuat 4 kali: pesan 'Coba lagi' tidak tampil dalam 120 detik (hidup: $(-not $exhausted.HasExited))"
    }
    # Selagi pesan masih tampil, tombol tutup jendela tidak berlaku; program dihentikan di bawah.
    if ($exhaustedClosable -and -not $exhausted.HasExited) { Close-Gracefully $exhausted "jendela sesudah tombol Coba lagi" }
    Stop-Everything

    # 8c) permintaan halaman (Navigate) digagalkan sekali SESUDAH lingkungan dan komponen WebView2
    #     sungguhan jadi (setelan uji fail_navigations). Yang dibuktikan: kegagalan di langkah itu ikut
    #     dicoba lagi sendiri (tidak batal diam-diam), percobaan ulangnya membuat lingkungan WebView2
    #     BARU (bukan memakai lagi yang lama), dan halamannya dimuat tanpa tindakan pengguna.
    #     Hitungannya sengaja "paling sedikit": membuat ulang komponen tepat sesudah komponen lama
    #     dibuang bisa gagal sesaat dengan sendirinya, dan itu ditanggung jatah coba-lagi yang sama.
    Set-TestSettings @($staging, "fail_navigations=1")
    $mark = (Get-WindowLog).Length
    $navigated = Start-Window
    $navigatedClosable = $false
    if (Wait-Until { (& $sinceMark) -match $pageLoaded } 120) {
        $navigatedClosable = $true
        $part = & $sinceMark
        $failures = [regex]::Matches($part, "komponen WebView2 tidak bisa disiapkan").Count
        $selfRetries = [regex]::Matches($part, "komponen WebView2 dicoba lagi sendiri \([0-9]+ dari 3\)").Count
        $environments = [regex]::Matches($part, "lingkungan WebView2 dibuat").Count
        Write-Host "permintaan halaman digagalkan sekali: gagal $failures kali, coba lagi sendiri $selfRetries kali, lingkungan WebView2 dibuat $environments kali"
        if ($failures -ge 1 -and $selfRetries -eq $failures) { Ok "permintaan halaman yang gagal sesudah komponen jadi dicoba lagi sendiri, lalu halaman berhasil dimuat: '$(Get-Title $navigated)'" }
        else { Fail "kegagalan permintaan halaman tidak dicoba lagi sendiri seperti seharusnya (gagal: $failures, coba lagi sendiri: $selfRetries)" }
        if ($environments -ge 2) { Ok "percobaan ulang membuat lingkungan WebView2 baru ($environments lingkungan untuk $failures kegagalan)" }
        else { Fail "percobaan ulang memakai lagi lingkungan WebView2 yang lama (lingkungan dibuat $environments kali, seharusnya paling sedikit 2)" }
        if (@(Get-ProcessButtonNames $navigated) -contains "Coba lagi") { Fail "pesan 'Coba lagi' tampil walau jatah coba-lagi-sendiri belum habis (langkah 8c)" }
        if ((Get-Title $navigated) -notlike "*$testTitle*") { Fail "judul sesudah permintaan halaman dicoba lagi bukan staging: '$(Get-Title $navigated)'" }
    } else {
        Fail "permintaan halaman digagalkan sekali: jendela tidak berhasil memuat halaman dalam 120 detik (judul: '$(Get-Title $navigated)', hidup: $(-not $navigated.HasExited), tombol: $(@(Get-ProcessButtonNames $navigated) -join ' | '))$(Get-PageFailureNote)"
    }
    Save-Screen "8c-permintaan-halaman-dicoba-lagi.png"
    # Bila halaman tidak dimuat, pesan "belum bisa dibuka" mungkin tampil dan tombol tutup tidak berlaku.
    if ($navigatedClosable -and -not $navigated.HasExited) { Close-Gracefully $navigated "jendela sesudah permintaan halaman dicoba lagi" }
    Stop-Everything

    # ---- 9) Tombol "Pasang WebView2" lewat kode produk (DA-25) ------------------------------------
    # Runner sudah punya WebView2: yang dibuktikan adalah JALURNYA (unduh pemasang resmi, tanda tangan
    # Microsoft, pemasang dijalankan dengan "/silent /install", kode keluar dicatat), bukan pemasangan
    # dari keadaan kosong. Kode keluar dan lamanya pemasang di runner dicetak sebagai catatan; yang
    # menjadi syarat lulus hanya hal yang diputuskan kode jendela sendiri.
    Set-TestSettings @($staging, "simulate_missing_webview2=1")
    $mark = (Get-WindowLog).Length
    $install = Start-Window
    $skipGracefulClose = $false
    $pagesBefore = Get-LogCount $pageLoaded
    if (Wait-Until { (Get-ButtonNames $install) -contains "Pasang WebView2" } 45) {
        $install.Refresh()
        if ([GamaSmokeWindows]::ClickChild($install.MainWindowHandle, "BUTTON", "Pasang WebView2")) { Ok "tombol Pasang WebView2 ditekan" }
        else { Fail "tombol Pasang WebView2 tidak bisa ditekan" }
        [void](Wait-Until { (Get-WindowLog) -match "pemasang WebView2 dijalankan|pemasang WebView2 ditolak|pemasangan WebView2 gagal" } 180)
        if ((Get-WindowLog) -match "pemasang WebView2 dijalankan") {
            Ok "pemasang resmi terunduh, tanda tangan Microsoft lolos, pemasang dijalankan"
            # Tiga akhir yang dicatat jendela: berakhir sendiri (dengan kode keluar), tidak menyala, atau
            # belum selesai dalam batas tunggu jendela (15 menit, di luar batas langkah ini).
            [void](Wait-Until { (& $sinceMark) -match "pemasang WebView2 selesai, kode -?[0-9]+|pemasang WebView2 tidak menyala" } 420)
            if ((& $sinceMark) -match "pemasang WebView2 tidak menyala") {
                Fail "pemasang WebView2 lolos pemeriksaan tetapi tidak menyala"
            } elseif ((& $sinceMark) -match "pemasang WebView2 selesai, kode -?[0-9]+") {
                $code = [regex]::Match((& $sinceMark), "pemasang WebView2 selesai, kode (-?[0-9]+)").Groups[1].Value
                Write-Host "kode keluar pemasang WebView2 (/silent /install) di runner yang sudah punya WebView2: $code"
                if ($code -eq "0") {
                    # Judul sudah ada sejak jendela dibuat; buktinya adalah halaman pertama yang BERHASIL
                    # dimuat TANPA tindakan pengguna (percobaan ulang membuat komponen dilakukan jendela sendiri).
                    if (Wait-Until { (Get-LogCount $pageLoaded) -gt $pagesBefore } 120) {
                        Ok "pemasang selesai dengan kode 0, lalu jendela terbuka dan berhasil memuat halaman: '$(Get-Title $install)'"
                    } else {
                        # Pesan "belum bisa dibuka" menutupi jendela; tombol tutup jendela tidak berlaku.
                        $skipGracefulClose = $true
                        Fail "pemasang selesai dengan kode 0 tetapi jendela tidak berhasil memuat halaman (judul: '$(Get-Title $install)')$(Get-PageFailureNote)"
                    }
                    $retries = [regex]::Matches((& $sinceMark), "komponen WebView2 dicoba lagi sendiri").Count
                    Write-Host "percobaan ulang membuat komponen WebView2 sesudah pemasang selesai: $retries kali (0 = komponen pertama langsung jadi)."
                } else {
                    Unproven "langkah 9: pemasang resmi berakhir dengan kode $code di runner ini; jendela memperlakukannya sebagai gagal, jadi 'jendela terbuka sesudah pemasang selesai' tidak terbukti di run ini (disengaja bukan kegagalan uji)"
                    Start-Sleep -Seconds 3
                    if ($install.HasExited) { Fail "program berhenti sesudah pemasang berakhir dengan kode $code" }
                    elseif ((Get-ButtonNames $install) -contains "Buka di browser") { Ok "sesudah pemasang gagal, pesan tetap tampil dengan kedua tombolnya" }
                    else { Fail "sesudah pemasang gagal, pesan dua tombol tidak tampil lagi" }
                }
            } else {
                $skipGracefulClose = $true
                Unproven "langkah 9: pemasang WebView2 belum selesai dalam 7 menit di runner ini; kode keluarnya dan 'jendela terbuka sesudah pemasang selesai' tidak terbukti di run ini (disengaja bukan kegagalan uji)"
            }
        } else {
            Fail "pemasang WebView2 tidak sampai dijalankan (unduhan atau tanda tangan; lihat catatan jendela di bawah)"
        }
    } else {
        Fail "pesan tanpa WebView2 tidak tampil untuk uji tombol pasang"
    }
    Start-Sleep -Seconds 3
    Save-Screen "9-sesudah-tombol-pasang.png"
    # Selagi pemasang masih berjalan, atau selagi pesan "belum bisa dibuka" tampil, tombol tutup jendela
    # tidak berlaku; program dihentikan di bawah.
    if (-not $skipGracefulClose -and -not $install.HasExited) { Close-Gracefully $install "jendela sesudah tombol pasang" }
    Stop-Everything

    # ---- 10) Jendela menyalakan agen yang mati; kait copot agen (DA-31, DA-32) ----------------------
    # Kedua program di satu folder, seperti `current\` pada pemasangan sungguhan.
    $pair = Join-Path $env:TEMP ("gamapos-pair-" + [guid]::NewGuid().ToString("N"))
    Copy-Item (Split-Path $exePath) $pair -Recurse
    Copy-Item (Join-Path (Resolve-Path $AgentDir).Path "*") $pair -Recurse -Force
    $exePath = Join-Path $pair "GamaPOS.exe"
    $agentExe = Join-Path $pair "$agentName.exe"
    Set-TestSettings @($staging)
    $paired = Start-Window
    if (Wait-Until { (Get-WindowLog) -match "agen cetak tidak hidup: dinyalakan" } 30) { Ok "jendela menyalakan agen yang mati" }
    else { Fail "jendela tidak mencatat menyalakan agen" }
    $script:health = $null
    [void](Wait-Until { try { $script:health = Invoke-RestMethod "http://localhost:9111/health" -TimeoutSec 5 } catch { }; $null -ne $script:health } 60)
    if ($script:health.ok) { Ok "agen menjawab /health, versi $($script:health.agentVersion)" } else { Fail "agen yang dinyalakan jendela tidak menjawab /health" }
    [void](Wait-Until { (Get-Title $paired) -like "*$testTitle*" } 60)
    if (@(Get-Process -Name $agentName -ErrorAction SilentlyContinue).Count -eq 1 -and (Get-WindowProcesses).Count -eq 1) { Ok "tepat satu agen dan satu jendela" }
    else { Fail "jumlah agen $(@(Get-Process -Name $agentName -ErrorAction SilentlyContinue).Count), jendela $((Get-WindowProcesses).Count); seharusnya 1 dan 1" }
    # Agen berakhir selagi jendela terbuka (seperti "Keluar" dari ikon dekat jam): tetap mati.
    Get-Process -Name $agentName -ErrorAction SilentlyContinue | ForEach-Object { try { $_.Kill() } catch { } }
    Start-Sleep -Seconds 15
    if (@(Get-Process -Name $agentName -ErrorAction SilentlyContinue).Count -eq 0 -and -not $paired.HasExited) { Ok "agen yang diakhiri tidak dinyalakan lagi selama jendela yang sama terbuka" }
    else { Fail "agen dinyalakan lagi oleh jendela yang sama (atau jendela berakhir)" }
    # Kait copot: perintah yang sama dengan yang dijalankan Update.exe saat aplikasi dicopot. Seperti di
    # sana, jendela dimatikan paksa dan proses WebView2-nya TIDAK dimatikan atau ditunggu di sini: kait
    # sendiri yang harus menunggu sampai folder datanya bisa dihapus (SharedInstall.RemoveWindowData).
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    $runValue = (Get-ItemProperty $runKey -ErrorAction SilentlyContinue).GamaPrintAgent
    if ($runValue -like '*--autostart') { Ok "catatan nyala otomatis tertulis dengan --autostart" }
    else { Fail "catatan nyala otomatis sebelum kait copot: '$runValue' (kunci Run ada: $(Test-Path $runKey)); seharusnya berakhiran --autostart" }
    if (-not (Test-Path $userData)) { Fail "folder data jendela tidak ada sebelum kait copot" }
    if (-not $paired.HasExited) { $paired.Kill(); [void]$paired.WaitForExit(10000) }
    $hook = Start-Process -FilePath $agentExe -ArgumentList "--veloapp-uninstall", "1.0.0" -PassThru
    $null = $hook.Handle
    if (-not $hook.WaitForExit(60000)) { Fail "kait copot agen tidak berakhir dalam 60 detik"; try { $hook.Kill() } catch { } }
    elseif ($hook.ExitCode -ne 0) { Fail "kait copot agen berakhir dengan kode $($hook.ExitCode)" }
    if ($null -eq (Get-ItemProperty $runKey -ErrorAction SilentlyContinue).GamaPrintAgent) { Ok "kait copot membuang catatan nyala otomatis" } else { Fail "catatan nyala otomatis masih ada sesudah kait copot" }
    if (Test-Path $userData) { Fail "folder data jendela masih ada sesudah kait copot" } else { Ok "kait copot menghapus folder data jendela" }
    Remove-Item $pair -Recurse -Force -ErrorAction SilentlyContinue

    # Pengenal taskbar (AppUserModelID) harus terpasang di TIAP nyala. Jendela menulis satu baris per
    # nyala, dan "terpasang" hanya bila Windows melaporkan balik pengenal itu; yang dituntut adalah
    # jumlah baris berhasilnya = jumlah nyala (bukan sekadar tidak adanya kabar gagal, yang tetap hijau
    # bila pemasangan pengenalnya dihapus dari program).
    $startLines = Get-LogCount "=== GamaPOS [0-9.]+ menyala"
    $taskbarOk = Get-LogCount "pengenal taskbar terpasang: velopack\.GamaPrintAgent"
    Write-Host "nyala proses jendela pertama: $($script:starts) dinyalakan uji, $startLines tercatat; pengenal taskbar terpasang: $taskbarOk"
    if ($script:starts -ne 8) { Fail "uji menyalakan jendela $($script:starts) kali (seharusnya 8: langkah 1, 2, 6, 8a, 8b, 8c, 9, 10): ada langkah yang tidak berjalan" }
    if ($startLines -ne $script:starts) { Fail "catatan jendela mencatat $startLines nyala, uji menyalakan $($script:starts) kali" }
    if ((Get-WindowLog) -match "pengenal taskbar tidak terpasang") { Fail "pengenal taskbar jendela tidak terpasang (ada kabar gagalnya)" }
    if ($taskbarOk -eq $script:starts -and $taskbarOk -gt 0) { Ok "pengenal taskbar jendela terpasang di tiap nyala ($taskbarOk dari $($script:starts))" }
    else { Fail "baris 'pengenal taskbar terpasang' ada $taskbarOk, seharusnya satu per nyala ($($script:starts))" }

    # Catatan jendela tidak boleh memuat alamat halaman (aturan mutlak 6): hanya nama host utama.
    $logText = (Get-ChildItem $logDir -Filter "window-*.log" -ErrorAction SilentlyContinue | Get-Content -Raw -ErrorAction SilentlyContinue) -join "`n"
    if ($logText -match "https?://") { Fail "catatan jendela memuat alamat halaman" } else { Ok "catatan jendela tanpa alamat halaman" }
    Write-Host "---- catatan jendela ----"
    Write-Host $logText
}
catch {
    Fail "smoke jendela terhenti: $($_.Exception.Message)"
}
finally {
    Stop-Everything
    Set-TestSettings $null
    Copy-Item (Join-Path $logDir "window-*.log") $OutDir -ErrorAction SilentlyContinue
}

if ($script:fail.Count -gt 0) {
    Write-Host ""
    Write-Host "Smoke jendela GAGAL ($($script:fail.Count)):" -ForegroundColor Red
    $script:fail | ForEach-Object { Write-Host "  - $_" -ForegroundColor Red }
    exit 1
}
Write-Host ""
if ($script:unproven.Count -gt 0) {
    Write-Host "Smoke jendela lulus, TETAPI $($script:unproven.Count) hal tidak terbukti di run ini:" -ForegroundColor Yellow
    $script:unproven | ForEach-Object { Write-Host "  - $_" -ForegroundColor Yellow }
}
Write-Host "Smoke jendela lulus (bukan uji kasir, login, cetak, atau pembaruan)." -ForegroundColor Green
