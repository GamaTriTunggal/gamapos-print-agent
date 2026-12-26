# Paket UJI tanpa rilis (DA-09, papan gamapos-go-2 board-desktop-app).
#
# Memanggil pack.ps1 yang sama dengan alur rilis, lalu memeriksa hasilnya. TIDAK membuat rilis,
# pre-release, atau tag: hasilnya hanya folder di disk, yang oleh workflow ci disimpan sebagai
# berkas hasil run (actions/upload-artifact) dan diambil dengan `gh run download`.
#
# Tanpa -Version: TIGA paket dari cabang yang sama. Isi programnya sama (kode cabang ini, versi
# assembly = <Version> vbproj, jadi /health melaporkan <Version>); yang berbeda hanya VERSI PAKET,
# yaitu yang dibandingkan Velopack. N = nomor run CI (0 di luar CI).
#   Releases\              X.Y.Z-test.N.1      pasang baru, atau paket penuh untuk ditaruh di packages\ agen lama
#   Releases-next\         X.Y.Z-test.N.2      "versi berikutnya": sumber pembaruan uji lewat GAMA_AGENT_UPDATE_URL
#   Releases-github-path\  0.0.1-test.N.0      di bawah semua rilis: dipasang TANPA variabel, agen berkode baru
#                                              memeriksa GitHub Releases, mengunduh rilis penuh terbaru, dan
#                                              memasangnya lewat pintu pasang baru (jalur yang dipakai toko)
# Mengapa berakhiran pra-rilis: menurut aturan SemVer X.Y.Z-test.N.M lebih RENDAH dari X.Y.Z. Komputer yang
# pernah dipasangi paket uji tidak tertahan di kode cabang: rilis X.Y.Z sungguhan menggantikannya sendiri.
# Paket dari run yang lebih baru (N lebih besar) juga lebih tinggi dari paket run sebelumnya.
#
# Dengan -Version X.Y.Z: SATU paket versi itu persis di Releases\ (versi assembly dicap). Versi polos seperti
# itu TIDAK tergantikan oleh rilis bernomor sama: komputer yang memasangnya wajib dikembalikan ke simpanan
# bersih sebelum dipakai membuktikan rilis.
#
# Paket uji TIDAK PERNAH diunggah sebagai rilis: versi percobaan bukan versi yang tercatat di jurnal rilis.
#
# Paket PERCOBAAN jendela GamaPOS (Tahap 2 papan, DA-10/DA-11): pemanggilan yang sama dengan judul GamaPOS,
# proyek jendela sebagai proyek tambahan, dan label "trial". Menurut aturan SemVer (label dibandingkan huruf
# demi huruf) X.Y.Z-test.N.M < X.Y.Z-trial.N.M < X.Y.Z, jadi paket percobaan berada DI ATAS semua paket uji
# berlabel "test" (dari run mana pun) dan tetap DI BAWAH rilis X.Y.Z sungguhan:
#   .\ci\test-package.ps1 -Label trial -WithoutGithubPath -PackTitle "GamaPOS" `
#       -ExtraProjects src/PosWindow/PosWindow.vbproj -MustContain GamaPOS.exe,Microsoft.Web.WebView2.Core.dll `
#       -MustNotContain WebView2Loader.dll
#
# Pakai (Windows, dari mana saja; vpk sudah terpasang lewat ci\install-vpk.ps1):
#   .\ci\test-package.ps1
#   .\ci\test-package.ps1 -Version 1.6.5
param(
    [string]$Version = "",
    [string]$PackTitle = "",
    [string[]]$ExtraProjects = @(),
    # Label pra-rilis versi paket: X.Y.Z-<label>.N.M. Huruf kecil dan angka, diawali huruf.
    [string]$Label = "test",
    # Tanpa paket ketiga (0.0.1-<label>.N.0, jalur GitHub Releases).
    [switch]$WithoutGithubPath,
    # Berkas (jalur relatif di dalam paket, pemisah "/") yang WAJIB ada di publish\ dan di paket penuh.
    [string[]]$MustContain = @(),
    # Berkas yang TIDAK boleh ada di publish\ maupun di paket penuh.
    [string[]]$MustNotContain = @()
)
$ErrorActionPreference = "Stop"

$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $root   # pack.ps1 memakai jalur relatif dari akar repo

$mainExe = "GamaPrintAgent.SpikeTransport.exe"
$proj = "src/SpikeTransport/SpikeTransport.vbproj"
$declared = [regex]::Match((Get-Content $proj -Raw), '<Version>([^<]+)</Version>').Groups[1].Value
$pattern = '^([0-9]+)\.([0-9]+)\.([0-9]+)$'
if ($declared -notmatch $pattern) { throw "<Version> vbproj bukan X.Y.Z: '$declared'" }
if ($Version -and $Version -notmatch $pattern) { throw "Versi paket uji bukan X.Y.Z: '$Version'" }
if ($Label -cnotmatch '^[a-z][a-z0-9]*$') { throw "Label pra-rilis tidak sah: '$Label'" }
# Judul paket yang diharapkan tertulis di dalam paket (bawaan pack.ps1 bila -PackTitle kosong).
$expectedTitle = "Gama Print Agent"
if ($PackTitle) { $expectedTitle = $PackTitle }
# Pengenal taskbar pintasan paket harus sama dengan konstanta jendela GamaPOS (dibaca dari sumbernya).
$windowRules = Get-Content "src/PosWindow/WindowRules.vb" -Raw
$expectedAumid = [regex]::Match($windowRules, 'Friend Const TaskbarAppId As String = "([^"]+)"').Groups[1].Value
if ($expectedAumid -cne "velopack.GamaPrintAgent") { throw "WindowRules.TaskbarAppId tidak terbaca atau berubah: '$expectedAumid'" }
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Nomor run CI: naik tiap run, tanpa nol di depan (syarat SemVer untuk bagian angka).
$run = "0"
if ("$env:GITHUB_RUN_NUMBER" -match '^[1-9][0-9]*$') { $run = "$env:GITHUB_RUN_NUMBER" }

function New-TestPackage([string]$PackVersion, [string]$OutputDir, [bool]$Stamp) {
    Write-Host ""
    Write-Host "=== Paket uji $PackVersion -> $OutputDir ===" -ForegroundColor Cyan
    if (Test-Path $OutputDir) { Remove-Item $OutputDir -Recurse -Force }
    $packArgs = @{ Version = $PackVersion; OutputDir = $OutputDir }
    if ($Stamp) { $packArgs.StampVersion = $true }
    if ($PackTitle) { $packArgs.PackTitle = $PackTitle }
    if ($ExtraProjects.Count -gt 0) { $packArgs.ExtraProjects = $ExtraProjects }
    & (Join-Path $root "pack.ps1") @packArgs

    # Versi yang akan dilaporkan /health (versi assembly): versi paket bila dicap, selain itu <Version> vbproj.
    $expectedAssembly = $declared
    if ($Stamp) { $expectedAssembly = ($PackVersion -split '-', 2)[0] }
    $assembly = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $root "publish\$mainExe")).Version
    $assemblyVersion = "{0}.{1}.{2}" -f $assembly.Major, $assembly.Minor, $assembly.Build
    if ($assemblyVersion -ne $expectedAssembly) { throw "Versi assembly $assemblyVersion != $expectedAssembly (paket $PackVersion)" }

    # Yang dibutuhkan mesin uji: installer, paket penuh (DA-08 a), dan daftar rilis (DA-08 b).
    $setup = @(Get-ChildItem $OutputDir -Filter "*-Setup.exe")
    $full  = @(Get-ChildItem $OutputDir -Filter "*-$PackVersion-full.nupkg")
    $feed  = @(Get-ChildItem $OutputDir -Filter "releases.*.json")
    if ($setup.Count -ne 1) { throw "$OutputDir tanpa tepat satu *-Setup.exe" }
    if ($full.Count -ne 1)  { throw "$OutputDir tanpa tepat satu *-$PackVersion-full.nupkg" }
    if ($feed.Count -lt 1)  { throw "$OutputDir tanpa releases.*.json" }
    if ($setup[0].Length -lt 1MB -or $full[0].Length -lt 1MB) { throw "Setup.exe atau paket penuh di $OutputDir terlalu kecil" }

    # Daftar rilis harus mendaftar versi paket itu PERSIS (akhiran pra-rilis tidak boleh hilang atau berubah).
    $listed = @((Get-Content $feed[0].FullName -Raw | ConvertFrom-Json).Assets |
                Where-Object { $_.Type -eq "Full" } | ForEach-Object { [string]$_.Version })
    if ($listed.Count -ne 1 -or $listed[0] -cne $PackVersion) {
        throw "$($feed[0].Name) di $OutputDir tidak mendaftar tepat satu paket penuh versi $PackVersion (isi: $($listed -join ', '))"
    }

    # Isi paket penuh: pengenal paket, judul, program utama, dan prasyarat dibaca dari paketnya sendiri.
    # Program utama HARUS tetap agen dan prasyarat HARUS tetap .NET Framework 4.8 saja: Velopack memeriksa
    # prasyarat juga saat pembaruan, jadi prasyarat baru (mis. webview2) memunculkan dialog di komputer toko.
    $zip = [System.IO.Compression.ZipFile]::OpenRead($full[0].FullName)
    try {
        $names = @($zip.Entries | ForEach-Object { $_.FullName.Replace('\', '/') })
        $nuspecEntry = @($zip.Entries | Where-Object { $_.FullName -notmatch '[\\/]' -and $_.FullName -like '*.nuspec' })
        if ($nuspecEntry.Count -ne 1) { throw "Paket $($full[0].Name) tanpa tepat satu berkas .nuspec di akarnya" }
        $reader = New-Object System.IO.StreamReader($nuspecEntry[0].Open())
        try { $nuspec = $reader.ReadToEnd() } finally { $reader.Dispose() }
    } finally { $zip.Dispose() }
    function Read-Meta([string]$name) { [regex]::Match($nuspec, "<$name>([^<]*)</$name>").Groups[1].Value }
    $meta = [ordered]@{ id = (Read-Meta "id"); title = (Read-Meta "title"); version = (Read-Meta "version")
                        mainExe = (Read-Meta "mainExe"); runtimeDependencies = (Read-Meta "runtimeDependencies")
                        shortcutAumid = (Read-Meta "shortcutAumid") }
    Write-Host ("Isi paket: " + (($meta.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join "; "))
    if ($meta.id -cne "GamaPrintAgent") { throw "Pengenal paket bukan GamaPrintAgent: '$($meta.id)'" }
    if ($meta.title -cne $expectedTitle) { throw "Judul paket '$($meta.title)' bukan '$expectedTitle'" }
    if ($meta.version -cne $PackVersion) { throw "Versi di dalam paket '$($meta.version)' bukan '$PackVersion'" }
    if ($meta.mainExe -cne $mainExe) { throw "Program utama paket '$($meta.mainExe)' bukan agen ($mainExe)" }
    if ($meta.runtimeDependencies -cne "net48") { throw "Prasyarat paket '$($meta.runtimeDependencies)' bukan 'net48' saja" }
    # Pengenal taskbar pintasan paket (AppUserModelID). Agen memasangnya lewat VelopackApp.Run; jendela GamaPOS
    # memasang pengenal yang SAMA sendiri (src/PosWindow/WindowRules.vb, TaskbarAppId), supaya tombol taskbar
    # jendela menyatu dengan pintasan GamaPOS dan pin dari tombol itu menunjuk exe agen. Bila vpk kelak menulis
    # nilai lain, konstanta itu dan uji aturan jendela harus ikut diubah.
    if ($meta.shortcutAumid -cne $expectedAumid) { throw "Pengenal taskbar pintasan paket '$($meta.shortcutAumid)' bukan '$expectedAumid'" }
    $published = @(Get-ChildItem (Join-Path $root "publish") -Recurse -File | ForEach-Object { $_.FullName.Substring((Join-Path $root "publish").Length + 1).Replace('\', '/') } | Sort-Object)
    Write-Host "Isi publish\ ($($published.Count)): $($published -join ', ')"
    foreach ($needed in @($mainExe) + $MustContain) {
        $relative = $needed.Replace('\', '/')
        if (-not (Test-Path (Join-Path $root ("publish\" + $relative.Replace('/', '\'))))) { throw "publish\ tidak memuat $relative" }
        $inPackage = @($names | Where-Object { $_ -ceq "lib/app/$relative" })
        if ($inPackage.Count -ne 1) { throw "Paket $($full[0].Name) tidak memuat lib/app/$relative" }
    }
    foreach ($unwanted in $MustNotContain) {
        $relative = $unwanted.Replace('\', '/')
        if ($published -ccontains $relative) { throw "publish\ memuat $relative, yang tidak boleh ada" }
        if (@($names | Where-Object { $_ -ceq "lib/app/$relative" }).Count -ne 0) { throw "Paket $($full[0].Name) memuat lib/app/$relative, yang tidak boleh ada" }
    }
    $appFiles = @($names | Where-Object { $_ -like 'lib/app/*' -and -not $_.EndsWith('/') })
    Write-Host "Berkas program di paket ($($appFiles.Count)): $(($appFiles | ForEach-Object { $_.Substring(8) } | Sort-Object) -join ', ')"

    Get-ChildItem $OutputDir -File | ForEach-Object {
        "{0,12:N0} B  {1}  {2}" -f $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash, $_.Name
    } | Write-Host
}

$first = ""
$second = ""
$third = ""
if ($Version) {
    New-TestPackage $Version "Releases" $true
    $first = $Version
} else {
    $first  = "$declared-$Label.$run.1"
    $second = "$declared-$Label.$run.2"
    New-TestPackage $first  "Releases" $false
    New-TestPackage $second "Releases-next" $false
    if (-not $WithoutGithubPath) {
        $third = "0.0.1-$Label.$run.0"
        New-TestPackage $third "Releases-github-path" $false
    }
}

# Nama berkas hasil run untuk langkah unggah workflow.
if ($env:GITHUB_OUTPUT) {
    Add-Content -Path $env:GITHUB_OUTPUT -Value "version=$first"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "next_version=$second"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "github_path_version=$third"
}
Write-Host ""
$made = (@($first, $second, $third) | Where-Object { $_ }) -join ", "
Write-Host "Paket uji selesai: $made." -ForegroundColor Green
