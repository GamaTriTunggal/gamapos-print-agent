# CLAUDE.md — gamapos-print-agent

Satu paket Velopack berisi DUA program (.NET Framework 4.8, VB.NET) di tiap PC kasir GamaPOS (sejak 1.8.0, belum
dirilis):

- **Gama Print Agent** (`src/SpikeTransport`): program tray, `http://localhost:9111`. Program UTAMA paket; hanya ia yang
  menjalankan siklus hidup Velopack.
- **Jendela GamaPOS** (`src/PosWindow`, `GamaPOS.exe`): menampilkan `https://app.gamapos.id/` lewat WebView2. Tanpa logika
  bisnis, tanpa jalan bagi halaman untuk memanggil program di komputer.

Judul paket GamaPOS; pengenal paket tetap `GamaPrintAgent` (mengubahnya = komputer toko punya dua agen); prasyarat paket
tetap .NET Framework 4.8 saja (WebView2 diperiksa jendela sendiri). Ikon GamaPOS menunjuk exe agen, yang membuka jendela.

Kontrak dan aturannya DIPUTUSKAN di repo utama `gamapos-go-2`; repo ini hanya implementasi. Lahir 5 Sep 2026 lewat item
PR-03 papan `gamapos-go-2/docs/analysis/board-printer-onboarding.md`; jendela lahir dari papan `board-desktop-app.md`.

## Dua fungsi agent — jangan dicampur

| Fungsi | Printer apa pun? | Butuh "resep"? |
|---|---|---|
| Mencetak tanpa dialog browser (INTI) | YA — merek/nama bebas, dipetakan per peran (`printers.json`) | tidak |
| Tombol "Pasang Otomatis" (bantu pasang driver) | hanya model yang punya resep | ya — sejak PR-12 resep = DATA katalog dari server, bukan kode |

Menambah printer yang didukung TIDAK boleh lagi menuntut rilis agent (setelah PR-12).

## ATURAN MUTLAK

1. **Amplop `POST /print` v1 + 14 jobType BEKU** (K-02 amandemen 5 Sep 2026). Bentuk nota tidak
   berubah. Mengubahnya = keputusan pemilik di `gamapos-go-2/docs/constitution.md` + naikkan
   `schemaVersion`. Sumber kontrak yang boleh ditulis:
   `gamapos-go-2/docs/reference/print-agent-contract.md` — setiap rilis yang mengubah endpoint
   lain WAJIB menambah bagian §C (delta berversi) di sana, di commit repo Go yang menyebut commit
   repo ini (kewajiban dua arah: commit di sini menyebut `P-xxx` register repo Go).
2. **Agent TIDAK PERNAH menghapus, menurunkan, atau meng-uninstall driver/antrean printer apa
   pun** (keputusan pemilik 5 Sep 2026, K-4 papan printer). Tidak boleh ada jalur kode
   `/s /uninstall`, `printui /dl`, `Remove-Printer`, atau padanannya. Obat resmi Epson bila
   driver lama menghalangi = UPDATE (APD4 ≥ 4.56), bukan hapus.
3. **Perubahan perilaku CETAK armada yang sudah berjalan = ketok pemilik terpisah** sebelum
   ditulis: menolak job saat printer offline, menolak cetak bila peran tidak dipetakan (hari ini
   jatuh ke printer default Windows — perilaku terdokumentasi), pemilihan stock label
   (`SelectLabelStock`, commit 72fc131). Endpoint/field baru yang ADITIF bebas, dengan syarat
   web tetap bekerja melawan agent v1.0.2. Pemeriksaan WMI (`DeviceProbe.vb`, 1.2.0) HANYA untuk alur
   Pasang Otomatis — jangan dipakai untuk menolak job cetak (itu K-1c).
4. **Kompatibilitas mundur adalah kontrak**: field lama tidak berubah arti; `state` lama
   (`idle|running|done|failed`) tetap; endpoint baru yang tidak ada di agent lama = web jatuh
   ke jalur lama.
5. **Versi SATU sumber** untuk kedua program: `<Version>` di `src/SpikeTransport/SpikeTransport.vbproj`. `AgentVersion`
   yang dilaporkan `/health` dibaca dari assembly (SELESAI PR-12, 13 Sep 2026 — `Program.AssemblyVersionString`);
   smoke CI memerahkan bila `/health` ≠ `<Version>`.
6. **Tidak ada telemetri/penyimpanan PII**: body `/print` berisi data pelanggan toko; hanya
   disimpan bila debug di-opt-in (`GAMA_AGENT_DEBUG_JOBS=1` / `debug.flag`). Jangan tambah log
   yang memuat isi nota. Jendela tidak mencatat alamat atau isi halaman.
7. **Identifier & komentar**: identifier BARU bahasa Inggris (aturan repo Go 17 Agt 2026);
   komentar boleh Indonesia. Nama berkas `.vb` baru = Inggris.

## Jalur data yang tidak boleh berpindah

- `%LOCALAPPDATA%\GamaPrintAgent\` = `printers.json`, `jobs/`, `logs/`, `setup/` (cache paket),
  penanda pulih default printer — bertahan lintas update Velopack. Folder exe (`...\current\`)
  DIGANTI tiap update; jangan simpan apa pun di sana.
- `device-id` (PR-12) di `%APPDATA%\GamaPrintAgent\` — di LUAR folder instalasi, bertahan
  lintas uninstall. Katalog resep terakhir-berhasil di `%LOCALAPPDATA%\GamaPrintAgent\catalog\`.
- `printers.backup.json` (1.6.0, P-1202) di `%APPDATA%\GamaPrintAgent\` = salinan `printers.json`:
  `Setup.exe` yang dijalankan di atas agen terpasang mengosongkan `%LOCALAPPDATA%\GamaPrintAgent\`, dan
  agen memulihkan pemetaan printer dari salinan ini saat pertama menyala (`ConfigBackup.vb`).
- Data jendela (login) di `%LOCALAPPDATA%\GamaPOS\window\` (1.8.0): di LUAR folder pemasangan, supaya login selamat dari
  `Setup.exe` di atas pemasangan lama. Dihapus kait copot agen (`SharedInstall.RemoveWindowData`), karena berisi sesi
  login. Setelan uji jendela di sampingnya: `%LOCALAPPDATA%\GamaPOS\window-test-settings.txt`, hanya di mesin uji.
- **Kunci publik katalog** (`RecipeCatalog.PublicKeyHex`) WAJIB sama dengan
  `gamapos-go-2/internal/features/printagentcatalog/pubkey.go`; kunci privat hanya di `.local/` laptop
  pemilik. Mengganti kunci = rilis agent.

## Build, uji, rilis

- Sebelum mengubah font, posisi, wrapping, pagination, preflight, atau renderer
  cetakan, wajib baca `docs/printer-v1-formatting.md` pada bagian printer terkait
  dan `docs/print-layout-validation.md`. V1 adalah baseline operasional yang
  sudah teruji. Pertahankan mekanisme kolom, font, dan susunannya pada bagian
  yang tidak perlu berubah; penggantian dengan koordinat atau pengukuran baru
  memerlukan pembandingan fisik, bukan asumsi kesetaraan. `ScaleWidth` saja tidak cukup untuk
  memutuskan ukuran font; hasil kertas pada printer sasaran adalah gerbangnya.
  PowerPacks membuang Font lama saat diganti: jangan cache/reuse objeknya;
  renderer v2 memakai `SetV2ReceiptFont`.
- Build lintas-platform: `dotnet build src/SpikeTransport/SpikeTransport.vbproj -c Release` dan
  `dotnet build src/PosWindow/PosWindow.vbproj -c Release` (paket `Microsoft.NETFramework.ReferenceAssemblies` membuatnya jalan di Linux/CI; exe tetap
  hanya jalan di Windows). PowerPacks di-vendor di `lib/`.
- **CI** (`.github/workflows/ci.yml`, `windows-latest`): build + smoke `ci/smoke.ps1` —
  menjalankan exe sebagai proses latar, menunggu `:9111`, memeriksa bentuk `/health`, `/printers`,
  `/setup/status`, `/print/test`, memutar 18 `fixtures/*.sample.json` ke `POST /print` dengan
  `printers.json` yang memetakan SEMUA peran ke printer virtual "Generic / Text Only" berport
  berkas (tanpa dialog; "Microsoft Print to PDF" memunculkan Save As pada jalur PowerPacks), lalu
  mematikan proses. Job `window-smoke` menyalakan jendela sungguhan terhadap staging; job `test-package`
  membuat paket uji berisi kedua program dengan `pack.ps1` yang sama dengan rilis.
  Merah = tidak boleh dirilis.
- **Rilis** = `pack.ps1 -Version X` di VM Windows → unggah isi `Releases\` ke GitHub Release
  `vX`. Ceklis WAJIB di `docs/RELEASE.md`; tiap rilis dicatat di `docs/release-journal.md`
  (siapa, kapan, versi, commit, isi, hasil pilot). **Saluran pilot = GitHub PRE-RELEASE**
  (armada Velopack dan `releases/latest/download` mengabaikannya); promosi = hapus centang
  pre-release, tanpa rebuild. Jangan menumpuk > 9 pre-release lebih baru dari rilis penuh.
- **Satu pintu pasang pembaruan (sejak 1.6.0):** paket yang terunduh hanya dipasang lewat
  `Updater.TryApplyWhenSafe` dengan syarat `UpdateGate.DecideUpdateApply` (agen menganggur 10 menit dan
  tidak ada program lain yang hidup dari folder pemasangan, atau saat agen dinyalakan); jangan menambah
  panggilan `ApplyUpdatesAndRestart` lain dan jangan mencabut `SetAutoApplyOnStartup(False)` — dijaga
  langkah CI "Satu pintu pasang pembaruan". Akibatnya pembaruan hanya terpasang saat jendela GamaPOS tertutup.
- **Mesin uji tidak pernah masuk ke toko di produksi.** Sebelum `Setup.exe` dijalankan di sana, taruh berkas setelan uji
  jendela berisi `start_url=https://staging.gamapos.id/` (README §Jendela GamaPOS).
- Rilis penuh = SELURUH armada dalam ≤ 6 jam + saat PC dimulai ulang, dan tidak ada jalan
  pulang otomatis (Velopack tidak pernah menawarkan versi lebih rendah). Karena itu: pilot dulu
  di PC uji pemilik + Vin Jaya (papan printer PR-13).

## Rujukan

- Format dan logika v1 per printer: [docs/printer-v1-formatting.md](docs/printer-v1-formatting.md).
- Bukti dan aturan layout fisik: `docs/print-layout-validation.md`.
- Papan: `gamapos-go-2/docs/analysis/board-printer-onboarding.md` (PR-xx, T-x, tabel skenario).
- Kontrak: `gamapos-go-2/docs/reference/print-agent-contract.md`.
- Keputusan: `gamapos-go-2/docs/constitution.md` K-02 + amandemen 5 Sep 2026.
- Register temuan: `gamapos-go-2/docs/parity-bug-register.md` (`P-xxx`).
- Dokumen asal (READ-ONLY): repo Laravel `docs/companion-print-agent/`.
