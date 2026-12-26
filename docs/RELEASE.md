# Ceklis rilis Gama Print Agent

Satu rilis = SELURUH armada PC kasir (≤ 6 jam + restart PC), tanpa jalan pulang otomatis.
Setiap butir wajib dicentang; hasilnya dicatat di `release-journal.md`.

Sejak 1.6.0 "≤ 6 jam" adalah waktu paket TERUNDUH. Paket baru terpasang saat aman: agen menganggur 10 menit dan
tidak ada program lain yang hidup dari folder pemasangan, atau saat agen dinyalakan (README §Pembaruan diri). Agen
1.5.1 dan sebelumnya memasang kira-kira semenit sesudah unduh — menurut kode Velopack 1.2.0; pengamatannya di mesin
uji adalah butir DA-02 papan `gamapos-go-2` `board-desktop-app` dan belum dikerjakan.

**Menarik rilis (tandai pre-release lagi) bukan jalan mundur yang lengkap.** Karena jarak terunduh ke terpasang kini
bisa berjam-jam:

- Komputer yang BELUM mengunduh: tertahan.
- Komputer yang SUDAH mengunduh tetapi belum memasang: paketnya dibuang pada pemeriksaan berikutnya ke GitHub (paling
  lama 6 jam sesudah pemeriksaan sebelumnya). Bila agennya dinyalakan lagi sebelum pemeriksaan itu (komputer dimatikan
  lalu dinyalakan besok pagi), paket itu TETAP terpasang saat agen menyala.
- Komputer yang sudah memasang: tetap di versi itu. Velopack tidak pernah menawarkan versi lebih rendah.

Obat yang pasti untuk rilis cacat = rilis perbaikan bernomor lebih tinggi. Rilis perbaikan hanya sampai bila pembaruan
diri versi yang cacat itu bekerja; karena itu butir "bukti mesin uji" di bawah wajib untuk rilis yang menyentuh jalur
pembaruan.

## Sebelum `pack.ps1`

- [ ] CI hijau di commit yang akan dirilis (`.github/workflows/ci.yml`).
- [ ] `<Version>` di `SpikeTransport.vbproj` dinaikkan (SATU sumber sejak 1.1.0 — `/health` membacanya
      dari assembly; smoke CI memeriksa keduanya sama).
- [ ] Tidak ada jalur kode uninstall/downgrade driver (aturan mutlak 2): `grep -ri "uninstall\|printui\|Remove-Printer" src/` hanya mengenai komentar.
- [ ] Pintu pasang pembaruan tetap satu (sejak 1.6.0; README §Pembaruan diri): di luar komentar, `ApplyUpdatesAndRestart`
      hanya dipanggil `Updater.TryApplyWhenSafe`, tidak ada `WaitExitThenApplyUpdates`, dan `SetAutoApplyOnStartup(False)`
      masih ada di `Program.Main` — dijaga langkah CI "Satu pintu pasang pembaruan".
- [ ] Versi Velopack di vbproj (`PackageReference Include="Velopack"`) sama dengan rilis sebelumnya. Angka itu juga
      menentukan versi CLI `vpk` (`ci/install-vpk.ps1`), jadi menaikkannya mengganti `Setup.exe` dan `Update.exe` di
      semua toko. Bila berubah: ada catatan keputusan bertanggal di `release-journal.md` §Catatan gerbang, baris "Versi
      Velopack yang disetujui untuk rilis" di sana sudah diganti (dijaga langkah CI), dan butir "Bukti mesin uji" di
      bawah dikerjakan.
- [ ] Perubahan endpoint dicatat di `gamapos-go-2/docs/reference/print-agent-contract.md` §C
      (delta berversi) + `P-xxx` register — commit repo Go menyebut commit repo ini.
- [ ] Perubahan perilaku cetak armada (aturan mutlak 3) sudah DIKETOK pemilik dan disebut di
      catatan rilis; bila belum, cabut dari rilis.
- [ ] Hash SHA-256 paket golden yang dirujuk katalog dicatat di catatan rilis (sumber:
      `gamapos-go-2/internal/features/printagentcatalog/catalog.json`).
- [ ] Kunci publik katalog di `RecipeCatalog.vb` = `pubkey.go` server (kunci privat TIDAK pernah
      ikut repo; `fixtures/catalog/*.json` = katalog uji versi 0 bertanda tangan — bukan rahasia).

## `pack.ps1` + unggah

- [ ] `pack.ps1 -Version X` di Windows 64-bit: workflow **release** (Actions, runner windows-latest x64; sejak 1.3.0) atau VM pemilik.
      Tanpa parameter paket uji (`-StampVersion`, `-OutputDir`, `-PackTitle`, `-ExtraProjects`). CLI `vpk` dipasang
      `ci/install-vpk.ps1` pada versi paket NuGet Velopack di vbproj.
- [ ] Yang diunggah sebagai rilis HANYA hasil workflow release / `pack.ps1 -Version X` di atas, dengan `X` polos
      (`X.Y.Z`, tanpa akhiran `-test`). Berkas hasil run CI `test-package-*` (README §CI) adalah paket uji dan tidak
      pernah menjadi rilis.
- [ ] GitHub Release `vX` dibuat sebagai **PRE-RELEASE** (pilot) — seluruh aset `Releases\` (workflow release membuatnya otomatis).
- [ ] PC uji pemilik memasang `Setup.exe` pre-release; `/health` melaporkan versi baru.
- [ ] **Bukti mesin uji untuk rilis yang menyentuh jalur pembaruan** (`Updater.vb`, `UpdateGate.vb`,
      `InstallFolderProcesses.vb`, bagian Velopack di `Program.Main`, timer pasang di `Tray.vb`, atau versi Velopack). CI
      hanya menguji fungsi murni dan exe dari folder build, tempat Velopack melaporkan "tidak terpasang"; jalur pasang
      pada agen TERPASANG tidak pernah berjalan di CI. Sebelum promosi, dari agen versi ini yang dipasang lewat
      `Setup.exe` (bukan dijalankan dari folder build), dilampirkan log agen dan `velopack_GamaPrintAgent.log`:
      - baris `Update: memasang … (Startup)` dan `Update: memasang … (Periodic)`, masing-masing diikuti versi baru yang
        menyala — bukti agen versi ini masih bisa memperbarui diri lewat kedua pemicu;
      - sekali dinyalakan lewat ikon Start/Desktop (peluncur Velopack) dengan paket terunduh: terpasang tepat satu kali;
      - program kedua dari folder `current` hidup: tidak terpasang, dan log menyebut nama exe-nya (bukti daftar proses
        terbaca pada agen terpasang);
      - jalur GitHub Releases dengan kode baru: paket uji `test-package-github-path-*` (README §CI) dipasang tanpa
        variabel, lalu memperbarui diri ke rilis penuh terbaru.

## Pilot (papan printer PR-13)

- [ ] Vin Jaya: keadaan kedua PC dicatat SEBELUM disentuh; ganti di luar jam layanan; jalan
      kembali diuji (< 1 menit); N hari nota nyata.
- [ ] Hasil pilot ditulis di jurnal.

## Promosi

- [ ] Hapus centang pre-release (bit identik, tanpa rebuild).
- [ ] Jalan mundur ditulis di baris jurnal sesuai kenyataan (lihat "Menarik rilis" di atas): menandai pre-release lagi
      hanya menahan komputer yang belum memasang; sisanya butuh rilis bernomor lebih tinggi atau `Setup.exe` per komputer.
- [ ] Hapus pre-release lama yang menumpuk (feed Velopack membaca 10 rilis terakhir).
- [ ] Baris jurnal ditutup dengan tanggal promosi.
