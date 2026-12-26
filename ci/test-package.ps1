# Paket UJI tanpa rilis (DA-09, papan gamapos-go-2 board-desktop-app).
#
# Memanggil pack.ps1 yang sama dengan alur rilis, lalu memeriksa hasilnya. TIDAK membuat rilis,
# pre-release, atau tag: hasilnya hanya folder di disk, yang oleh workflow ci disimpan sebagai
# berkas hasil run (actions/upload-artifact) dan diambil dengan `gh run download`.
#
# Tanpa -Version: DUA paket berurutan dari cabang yang sama, supaya "dari versi baru ke versi
# berikutnya" bisa diuji tanpa rilis (DA-07, DA-08):
#   Releases\        versi <Version> vbproj        (perintah pack yang sama dengan rilis)
#   Releases-next\   versi percobaan berikutnya    (patch + 1; versi assembly dicap, vbproj tidak diubah)
# Dengan -Version X.Y.Z: SATU paket versi itu di Releases\ (versi assembly dicap).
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
$next = "{0}.{1}.{2}" -f $Matches[1], $Matches[2], ([int]$Matches[3] + 1)
if ($Version -and $Version -notmatch $pattern) { throw "Versi paket uji bukan X.Y.Z: '$Version'" }

function New-TestPackage([string]$PackVersion, [string]$OutputDir, [bool]$Stamp) {
    Write-Host ""
    Write-Host "=== Paket uji $PackVersion -> $OutputDir ===" -ForegroundColor Cyan
    if (Test-Path $OutputDir) { Remove-Item $OutputDir -Recurse -Force }
    $packArgs = @{ Version = $PackVersion; OutputDir = $OutputDir }
    if ($Stamp) { $packArgs.StampVersion = $true }
    if ($PackTitle) { $packArgs.PackTitle = $PackTitle }
    if ($ExtraProjects.Count -gt 0) { $packArgs.ExtraProjects = $ExtraProjects }
    & (Join-Path $root "pack.ps1") @packArgs

    # Versi yang akan dilaporkan /health (versi assembly) harus sama dengan versi paket.
    $assembly = [System.Reflection.AssemblyName]::GetAssemblyName((Join-Path $root "publish\$mainExe")).Version
    $assemblyVersion = "{0}.{1}.{2}" -f $assembly.Major, $assembly.Minor, $assembly.Build
    if ($assemblyVersion -ne $PackVersion) { throw "Versi assembly $assemblyVersion != versi paket $PackVersion" }

    # Yang dibutuhkan mesin uji: installer, paket penuh (DA-08 a), dan daftar rilis (DA-08 b).
    $setup = @(Get-ChildItem $OutputDir -Filter "*-Setup.exe")
    $full  = @(Get-ChildItem $OutputDir -Filter "*-$PackVersion-full.nupkg")
    $feed  = @(Get-ChildItem $OutputDir -Filter "releases.*.json")
    if ($setup.Count -ne 1) { throw "$OutputDir tanpa tepat satu *-Setup.exe" }
    if ($full.Count -ne 1)  { throw "$OutputDir tanpa tepat satu *-$PackVersion-full.nupkg" }
    if ($feed.Count -lt 1)  { throw "$OutputDir tanpa releases.*.json" }
    if ($setup[0].Length -lt 1MB -or $full[0].Length -lt 1MB) { throw "Setup.exe atau paket penuh di $OutputDir terlalu kecil" }

    Get-ChildItem $OutputDir -File | ForEach-Object {
        "{0,12:N0} B  {1}  {2}" -f $_.Length, (Get-FileHash $_.FullName -Algorithm SHA256).Hash, $_.Name
    } | Write-Host
}

if ($Version) {
    New-TestPackage $Version "Releases" $true
    $first = $Version
    $second = ""
} else {
    New-TestPackage $declared "Releases" $false
    New-TestPackage $next "Releases-next" $true
    $first = $declared
    $second = $next
}

# Nama berkas hasil run untuk langkah unggah workflow.
if ($env:GITHUB_OUTPUT) {
    Add-Content -Path $env:GITHUB_OUTPUT -Value "version=$first"
    Add-Content -Path $env:GITHUB_OUTPUT -Value "next_version=$second"
}
Write-Host ""
Write-Host "Paket uji selesai: $first$(if ($second) { " dan $second" })." -ForegroundColor Green
