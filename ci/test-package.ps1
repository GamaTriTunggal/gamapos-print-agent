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
# Pakai (Windows, dari mana saja; vpk sudah terpasang lewat ci\install-vpk.ps1):
#   .\ci\test-package.ps1
#   .\ci\test-package.ps1 -Version 1.6.5
#   .\ci\test-package.ps1 -PackTitle "GamaPOS" -ExtraProjects src/Window/Window.vbproj
param(
    [string]$Version = "",
    [string]$PackTitle = "",
    [string[]]$ExtraProjects = @()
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
    $first  = "$declared-test.$run.1"
    $second = "$declared-test.$run.2"
    $third  = "0.0.1-test.$run.0"
    New-TestPackage $first  "Releases" $false
    New-TestPackage $second "Releases-next" $false
    New-TestPackage $third  "Releases-github-path" $false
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
