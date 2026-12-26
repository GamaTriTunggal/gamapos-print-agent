# Bangun installer + paket update (Velopack). Jalankan di Windows, dari ROOT repo.
#
# Prasyarat sekali-saja:
#   .\ci\install-vpk.ps1      (CLI Velopack `vpk`; versinya dibaca dari paket NuGet Velopack di vbproj)
#
# Pakai (rilis):
#   .\pack.ps1 -Version 1.0.0
#
# Hasil: folder .\Releases\ berisi GamaPrintAgent-...-Setup.exe (ikon GamaPOS) + paket update + manifest feed.
# Untuk rilis: upload isi .\Releases\ ke GitHub Releases (lihat README distribusi).
#
# Parameter tambahan (DA-09, papan gamapos-go-2 board-desktop-app). TANPA parameter ini perintah
# `dotnet publish` dan `vpk pack` yang dijalankan sama persis dengan sebelumnya, jadi alur rilis tidak berubah:
#   -PackTitle "GamaPOS"            judul paket (nama di daftar aplikasi Windows dan ikon)
#   -ExtraProjects a.vbproj,b.vbproj   proyek lain yang exe-nya ikut di paket; program utama TETAP agen
#   -OutputDir Releases-next        folder hasil selain Releases (dua paket uji berdampingan)
#   -StampVersion                   paket UJI: versi assembly ikut -Version tanpa mengubah vbproj.
#                                   JANGAN dipakai untuk rilis: versi rilis = <Version> di vbproj (aturan mutlak 5).
# -Version paket UJI boleh berakhiran pra-rilis (mis. 1.6.0-test.42.1): menurut aturan SemVer lebih RENDAH dari
# rilis bernomor sama, sehingga rilis sungguhan menggantikan paket uji dengan sendirinya. Rilis: selalu X.Y.Z polos.
# Contoh paket uji "versi berikutnya" untuk menguji pembaruan tanpa rilis: lihat ci\test-package.ps1.

param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$PackTitle = "Gama Print Agent",
    [string[]]$ExtraProjects = @(),
    [string]$OutputDir = "Releases",
    [switch]$StampVersion
)
$ErrorActionPreference = "Stop"

$proj = "src/SpikeTransport/SpikeTransport.vbproj"
$pub  = "publish"
$exe  = "GamaPrintAgent.SpikeTransport.exe"

$publishArgs = @("-c", "Release", "-o", $pub)
if ($StampVersion) {
    $publishArgs += "-p:Version=$Version"
} else {
    $declared = [regex]::Match((Get-Content $proj -Raw), '<Version>([^<]+)</Version>').Groups[1].Value
    # Akhiran pra-rilis paket uji (-test.N.M) tidak dihitung: yang dibandingkan angka X.Y.Z-nya.
    if ($declared -ne ($Version -split '-', 2)[0]) {
        Write-Warning "Versi paket $Version tidak sama dengan <Version> $declared di vbproj (aturan mutlak 5). /health akan melaporkan $declared."
    }
}

Write-Host "== 1/2 Publish v$Version ==" -ForegroundColor Cyan
if (Test-Path $pub) { Remove-Item $pub -Recurse -Force }
# Proyek tambahan lebih dulu, agen terakhir: bila ada berkas bernama sama, milik agen yang dipakai.
foreach ($extra in $ExtraProjects) {
    dotnet publish $extra @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish gagal: $extra" }
}
dotnet publish $proj @publishArgs
if ($LASTEXITCODE -ne 0) { throw "dotnet publish gagal: $proj" }

Write-Host "== 2/2 vpk pack v$Version ==" -ForegroundColor Cyan
# --framework net48 -> installer memastikan .NET Framework 4.8 ada di PC target.
# (Kalau suatu flag error, cek nama persisnya: vpk pack --help)
$packArgs = @(
    "pack",
    "--packId",      "GamaPrintAgent",
    "--packVersion", $Version,
    "--packDir",     $pub,
    "--mainExe",     $exe,
    "--icon",        "gamapos.ico",
    "--packTitle",   $PackTitle,
    "--framework",   "net48"
)
# Bawaan vpk = Releases; hanya disebut bila berbeda.
if ($OutputDir -ne "Releases") { $packArgs += @("--outputDir", $OutputDir) }
vpk @packArgs
if ($LASTEXITCODE -ne 0) { throw "vpk pack gagal" }

Write-Host "== Selesai. Artefak di .\$OutputDir\ ==" -ForegroundColor Green
Get-ChildItem $OutputDir | Select-Object Name, Length
