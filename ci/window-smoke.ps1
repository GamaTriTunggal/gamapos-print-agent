# Smoke jendela GamaPOS PERCOBAAN di CI (windows-latest). Tahap 2 papan gamapos-go-2 board-desktop-app.
#
# Menyalakan GamaPOS.exe hasil build di desktop runner dan memeriksa hal yang bisa dibuktikan TANPA
# masuk ke toko mana pun dan tanpa bergantung pada isi halaman:
#   1. komputer tanpa WebView2 (ditiru lewat setelan uji, atau sungguhan bila runner tidak punya):
#      pesan dengan dua tombol tampil, komponen WebView2 tidak dibuat, program tidak berhenti dengan galat;
#   2. jendela terbuka dengan judul yang menyebut staging; proses WebView2 memakai folder data
#      %LOCALAPPDATA%\GamaPrintAgent\window\ (bukan folder di samping exe);
#   3. exe dinyalakan kedua kali: proses kedua keluar, jendela tetap satu;
#   4. proses WebView2 dimatikan paksa: jendela tetap hidup dan membuat ulang komponennya;
#   5. tombol tutup: program berakhir dengan rapi;
#   6. alamat uji di luar gamapos.id ditolak (judul menandainya) dan saklar pemeriksaan jaringan lokal
#      sampai ke proses WebView2;
#   7. alamat uji ke host PRODUKSI ditolak jendela percobaan: jendela tetap menampilkan staging (pagar
#      papan: dari mesin uji tidak pernah masuk produksi). Judul memuat host halaman yang sedang tampil;
#   8. tombol "Pasang WebView2" dijalankan lewat kode produk: pemasang resmi terunduh, tanda tangan
#      Microsoft lolos, pemasang dijalankan dengan "/silent /install", kode keluarnya dicatat. Runner
#      sudah punya WebView2, jadi ini BUKAN bukti pemasangan dari keadaan kosong.
# Yang TIDAK dibuktikan di sini: tombol kasir, login, cetak, bayar, ikon, dan pembaruan (mesin uji).
# Halaman yang dibuka hanya halaman masuk staging; tidak ada yang diketik atau diklik di halaman.
#
# Berkas ini sengaja ASCII saja (dijalankan Windows PowerShell 5.1).
#
# Pakai: .\ci\window-smoke.ps1 -Exe .\src\PosWindow\bin\Release\net48\GamaPOS.exe -OutDir window-smoke
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$OutDir = "window-smoke"
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Windows.Forms, System.Drawing

$exePath  = (Resolve-Path $Exe).Path
$dataDir  = Join-Path $env:LOCALAPPDATA "GamaPrintAgent"
$settings = Join-Path $dataDir "window-test-settings.txt"
$userData = Join-Path $dataDir "window"
$logDir   = Join-Path $dataDir "logs"
New-Item -ItemType Directory -Force -Path $dataDir, $OutDir | Out-Null
$script:fail = @()

function Fail($msg) { $script:fail += $msg; Write-Host "FAIL  $msg" -ForegroundColor Red }
function Ok($msg)   { Write-Host "ok    $msg" -ForegroundColor Green }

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
function Start-Window {
    $p = Start-Process -FilePath $exePath -PassThru
    $null = $p.Handle
    return $p
}

# Proses WebView2 milik jendela ini: baris perintahnya memuat folder data jendela.
function Get-ViewProcesses {
    @(Get-CimInstance Win32_Process -Filter "Name='msedgewebview2.exe'" -ErrorAction SilentlyContinue |
        Where-Object { $_.CommandLine -and $_.CommandLine -like "*GamaPrintAgent\window*" })
}

function Stop-Everything {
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

# Seluruh catatan jendela (logs\window-*.log) sebagai satu teks; "" bila belum ada.
function Get-WindowLog {
    $files = @(Get-ChildItem $logDir -Filter "window-*.log" -ErrorAction SilentlyContinue)
    if ($files.Count -eq 0) { return "" }
    $parts = @($files | ForEach-Object { Get-Content $_.FullName -Raw -ErrorAction SilentlyContinue })
    return [string]($parts -join "`n")
}

function Close-Gracefully($Process, [string]$What) {
    try { [void]$Process.CloseMainWindow() } catch { }
    if ($Process.WaitForExit(20000)) {
        if ($Process.ExitCode -eq 0) { Ok "$What tertutup rapi (kode 0)" } else { Fail "$What berakhir dengan kode $($Process.ExitCode)" }
    } else {
        Fail "$What tidak tertutup dalam 20 detik sesudah tombol tutup"
    }
}

$trialTitle = "GamaPOS percobaan: staging.gamapos.id"

try {
    Stop-Everything
    Remove-Item (Join-Path $logDir "window-*.log") -Force -ErrorAction SilentlyContinue
    $runtime = Get-RuntimeVersion
    Write-Host "WebView2 Runtime di runner: $(if ($runtime) { $runtime } else { '(tidak ada)' })"

    # ---- 1) Komputer tanpa WebView2 (DA-25) -------------------------------------------------------
    if ($runtime) { Set-TestSettings @("simulate_missing_webview2=1") } else { Set-TestSettings $null }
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
    Set-TestSettings $null
    $window = Start-Window
    if (Wait-Until { (Get-Title $window) -like "*$trialTitle*" } 60) { Ok "jendela terbuka, judul: '$(Get-Title $window)'" }
    else { Fail "jendela tidak terbuka dengan judul staging (judul: '$(Get-Title $window)', hidup: $(-not $window.HasExited))" }
    if (Wait-Until { (Get-ViewProcesses).Count -ge 1 } 60) { Ok "proses WebView2 hidup dengan folder data jendela ($((Get-ViewProcesses).Count) proses)" }
    else { Fail "tidak ada proses WebView2 yang memakai folder data jendela" }
    if (Test-Path (Join-Path $userData "EBWebView")) { Ok "folder data: $userData\EBWebView" } else { Fail "folder data $userData\EBWebView tidak terbentuk" }
    $beside = @(Get-ChildItem (Split-Path $exePath) -Directory -Filter "*.WebView2" -ErrorAction SilentlyContinue)
    if ($beside.Count -ne 0) { Fail "ada folder data WebView2 di samping exe: $($beside.Name -join ', ')" } else { Ok "tidak ada folder data di samping exe" }
    # Nyala pertama WebView2 dengan folder data baru lambat di runner: tunggu halaman pertama selesai
    # (paling lama semenit) supaya potret layar memuat halamannya. Bukan syarat lulus.
    [void](Wait-Until { (Get-WindowLog) -match "halaman pertama selesai" } 60)
    Start-Sleep -Seconds 2
    Save-Screen "2-jendela-terbuka.png"
    Write-Host "judul sesudah halaman dimuat: '$(Get-Title $window)'"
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
    $second = Start-Window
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

    # ---- 6) Alamat uji di luar gamapos.id ditolak; saklar pemeriksaan jaringan lokal --------------
    Set-TestSettings @("start_url=https://staging.gamapos.id.example.com/", "local_network_checks=1")
    $rejected = Start-Window
    if (Wait-Until { (Get-Title $rejected) -like "*$trialTitle (alamat uji ditolak)*" } 60) { Ok "alamat uji di luar gamapos.id ditolak, jendela tetap membuka staging: '$(Get-Title $rejected)'" }
    else { Fail "judul tidak menandai alamat uji yang ditolak: '$(Get-Title $rejected)'" }
    if (Wait-Until { @(Get-ViewProcesses | Where-Object { $_.CommandLine -like "*msWebViewAllowLocalNetworkAccessChecks*" }).Count -ge 1 } 60) {
        Ok "saklar pemeriksaan jaringan lokal sampai ke proses WebView2"
    } else { Fail "saklar pemeriksaan jaringan lokal tidak terlihat di proses WebView2" }
    Save-Screen "6-alamat-uji-ditolak.png"
    if (-not $rejected.HasExited) { Close-Gracefully $rejected "jendela (alamat uji ditolak)" }
    Stop-Everything

    # ---- 7) Alamat uji ke host PRODUKSI ditolak jendela percobaan (pagar papan) -------------------
    # Judul memuat host halaman yang SEDANG tampil, jadi judul sesudah halaman dimuat adalah buktinya.
    Set-TestSettings @("start_url=https://app.gamapos.id/")
    $fenced = Start-Window
    if (Wait-Until { (Get-Title $fenced) -like "*$trialTitle (alamat uji ditolak)*" } 60) { Ok "alamat uji ke host produksi ditolak: '$(Get-Title $fenced)'" }
    else { Fail "alamat uji ke host produksi tidak ditolak (judul: '$(Get-Title $fenced)')" }
    Start-Sleep -Seconds 8
    $fencedTitle = Get-Title $fenced
    Write-Host "judul sesudah halaman dimuat: '$fencedTitle'"
    if (($fencedTitle -like "*(alamat uji ditolak)*") -and ($fencedTitle -notlike "*app.gamapos.id*")) { Ok "sesudah halaman dimuat, halaman yang tampil bukan host produksi" }
    else { Fail "judul sesudah halaman dimuat tidak membuktikan penolakan host produksi: '$fencedTitle'" }
    Save-Screen "7-alamat-produksi-ditolak.png"
    if (-not $fenced.HasExited) { Close-Gracefully $fenced "jendela (alamat produksi ditolak)" }
    Stop-Everything

    # ---- 8) Tombol "Pasang WebView2" lewat kode produk (DA-25) ------------------------------------
    # Runner sudah punya WebView2: yang dibuktikan adalah JALURNYA (unduh pemasang resmi, tanda tangan
    # Microsoft, pemasang dijalankan dengan "/silent /install", kode keluar dicatat), bukan pemasangan
    # dari keadaan kosong. Kode keluar dan lamanya pemasang di runner dicetak sebagai catatan; yang
    # menjadi syarat lulus hanya hal yang diputuskan kode jendela sendiri.
    Set-TestSettings @("simulate_missing_webview2=1")
    $install = Start-Window
    $skipGracefulClose = $false
    $pagesBefore = [regex]::Matches((Get-WindowLog), "halaman pertama selesai").Count
    if (Wait-Until { (Get-ButtonNames $install) -contains "Pasang WebView2" } 45) {
        $install.Refresh()
        if ([GamaSmokeWindows]::ClickChild($install.MainWindowHandle, "BUTTON", "Pasang WebView2")) { Ok "tombol Pasang WebView2 ditekan" }
        else { Fail "tombol Pasang WebView2 tidak bisa ditekan" }
        [void](Wait-Until { (Get-WindowLog) -match "pemasang WebView2 dijalankan|pemasang WebView2 ditolak|pemasangan WebView2 gagal" } 180)
        if ((Get-WindowLog) -match "pemasang WebView2 dijalankan") {
            Ok "pemasang resmi terunduh, tanda tangan Microsoft lolos, pemasang dijalankan"
            if (Wait-Until { (Get-WindowLog) -match "pemasang WebView2 selesai, kode -?[0-9]+" } 420) {
                $code = [regex]::Match((Get-WindowLog), "pemasang WebView2 selesai, kode (-?[0-9]+)").Groups[1].Value
                Write-Host "kode keluar pemasang WebView2 (/silent /install) di runner yang sudah punya WebView2: $code"
                if ($code -eq "0") {
                    # Judul sudah ada sejak jendela dibuat; buktinya adalah halaman pertama yang selesai
                    # dimuat TANPA tindakan pengguna (percobaan ulang membuat komponen dilakukan jendela sendiri).
                    if (Wait-Until { [regex]::Matches((Get-WindowLog), "halaman pertama selesai").Count -gt $pagesBefore } 120) {
                        Ok "pemasang selesai dengan kode 0, lalu jendela terbuka dan memuat halaman: '$(Get-Title $install)'"
                    } else {
                        # Pesan "belum bisa dibuka" menutupi jendela; tombol tutup jendela tidak berlaku.
                        $skipGracefulClose = $true
                        Fail "pemasang selesai dengan kode 0 tetapi jendela tidak memuat halaman (judul: '$(Get-Title $install)')"
                    }
                    $retries = [regex]::Matches((Get-WindowLog), "komponen WebView2 dicoba lagi sendiri").Count
                    Write-Host "CATATAN: percobaan ulang membuat komponen WebView2 sesudah pemasang selesai: $retries kali."
                } else {
                    Write-Host "CATATAN: pemasang resmi berakhir dengan kode $code di runner ini; jendela memperlakukannya sebagai gagal (bukan kegagalan uji)." -ForegroundColor Yellow
                    Start-Sleep -Seconds 3
                    if ($install.HasExited) { Fail "program berhenti sesudah pemasang berakhir dengan kode $code" }
                    elseif ((Get-ButtonNames $install) -contains "Buka di browser") { Ok "sesudah pemasang gagal, pesan tetap tampil dengan kedua tombolnya" }
                    else { Fail "sesudah pemasang gagal, pesan dua tombol tidak tampil lagi" }
                }
            } else {
                $skipGracefulClose = $true
                Write-Host "CATATAN: pemasang WebView2 belum selesai dalam 7 menit di runner ini (bukan kegagalan uji)." -ForegroundColor Yellow
            }
        } else {
            Fail "pemasang WebView2 tidak sampai dijalankan (unduhan atau tanda tangan; lihat catatan jendela di bawah)"
        }
    } else {
        Fail "pesan tanpa WebView2 tidak tampil untuk uji tombol pasang"
    }
    Start-Sleep -Seconds 3
    Save-Screen "8-sesudah-tombol-pasang.png"
    # Selagi pemasang masih berjalan, atau selagi pesan "belum bisa dibuka" tampil, tombol tutup jendela
    # tidak berlaku; program dihentikan di bawah.
    if (-not $skipGracefulClose -and -not $install.HasExited) { Close-Gracefully $install "jendela sesudah tombol pasang" }
    Stop-Everything

    # Pengenal taskbar (AppUserModelID) harus terpasang di tiap nyala: tidak boleh ada kabar gagalnya.
    if ((Get-WindowLog) -match "pengenal taskbar tidak terpasang") { Fail "pengenal taskbar jendela tidak terpasang" } else { Ok "pengenal taskbar jendela terpasang di tiap nyala" }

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
Write-Host "Smoke jendela lulus (bukan uji kasir, login, cetak, atau pembaruan)." -ForegroundColor Green
