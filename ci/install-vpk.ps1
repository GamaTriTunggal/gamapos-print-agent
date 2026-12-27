# Pasang CLI Velopack (`vpk`) pada versi yang SAMA dengan paket NuGet Velopack milik agen.
#
# SATU tempat versi (DA-09, papan gamapos-go-2 board-desktop-app):
#   <PackageReference Include="Velopack" Version="..."> di src/SpikeTransport/SpikeTransport.vbproj
# Pustaka di dalam agen dan alat pembuat paket harus seversi; alat tidak membaca angka itu dari tempat lain.
# Menaikkan angka itu mengganti Setup.exe dan Update.exe di semua toko: versi yang DISETUJUI dicatat di
# docs/release-journal.md (Catatan gerbang) dan langkah CI memerahkan bila vbproj berbeda dari catatan itu.
# Dipakai workflow ci (paket uji), workflow release, dan pemasangan manual di VM.
#
# Pakai:
#   .\ci\install-vpk.ps1               pasang (atau ganti) vpk ke versi itu
#   .\ci\install-vpk.ps1 -PrintOnly    hanya cetak versinya
param(
    [switch]$PrintOnly
)
$ErrorActionPreference = "Stop"

$proj = Join-Path $PSScriptRoot "..\src\SpikeTransport\SpikeTransport.vbproj"
$m = [regex]::Match((Get-Content $proj -Raw), '<PackageReference\s+Include="Velopack"\s+Version="([^"]+)"')
if (-not $m.Success) { throw "Versi paket NuGet Velopack tidak ditemukan di $proj" }
$wanted = $m.Groups[1].Value
if ($PrintOnly) { Write-Output $wanted; return }

$installed = ""
$listed = (dotnet tool list -g | Out-String)
$found = [regex]::Match($listed, '(?im)^vpk\s+(\S+)')
if ($found.Success) { $installed = $found.Groups[1].Value }

if ($installed -eq $wanted) {
    Write-Host "vpk $wanted sudah terpasang."
    return
}
if ($installed) {
    Write-Host "vpk $installed terpasang; diganti ke $wanted."
    dotnet tool uninstall -g vpk
    if ($LASTEXITCODE -ne 0) { throw "vpk $installed tidak bisa dilepas" }
}
Write-Host "== Pasang vpk $wanted (versi paket NuGet Velopack di vbproj) ==" -ForegroundColor Cyan
dotnet tool install -g vpk --version $wanted
if ($LASTEXITCODE -ne 0) { throw "Pemasangan vpk $wanted gagal" }
