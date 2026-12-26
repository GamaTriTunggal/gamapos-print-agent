# Ceklis rilis Gama Print Agent

Satu rilis = SELURUH armada PC kasir (≤ 6 jam + restart PC), tanpa jalan pulang otomatis.
Setiap butir wajib dicentang; hasilnya dicatat di `release-journal.md`.

Sejak 1.6.0 "≤ 6 jam" adalah waktu paket TERUNDUH. Paket baru terpasang saat aman: agen menganggur 10 menit dan
tidak ada program lain yang hidup dari folder pemasangan, atau saat agen dinyalakan (README §Pembaruan diri). Agen
1.5.1 dan sebelumnya memasang kira-kira semenit sesudah unduh.

## Sebelum `pack.ps1`

- [ ] CI hijau di commit yang akan dirilis (`.github/workflows/ci.yml`).
- [ ] `<Version>` di `SpikeTransport.vbproj` dinaikkan (SATU sumber sejak 1.1.0 — `/health` membacanya
      dari assembly; smoke CI memeriksa keduanya sama).
- [ ] Tidak ada jalur kode uninstall/downgrade driver (aturan mutlak 2): `grep -ri "uninstall\|printui\|Remove-Printer" src/` hanya mengenai komentar.
- [ ] Pintu pasang pembaruan tetap satu (sejak 1.6.0; README §Pembaruan diri): di luar komentar, `ApplyUpdatesAndRestart`
      hanya dipanggil `Updater.TryApplyWhenSafe`, tidak ada `WaitExitThenApplyUpdates`, dan `SetAutoApplyOnStartup(False)`
      masih ada di `Program.Main` — dijaga langkah CI "Satu pintu pasang pembaruan".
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
- [ ] Yang diunggah sebagai rilis HANYA hasil workflow release / `pack.ps1 -Version X` di atas. Berkas hasil run CI
      `test-package-*` (README §CI) adalah paket uji dan tidak pernah menjadi rilis.
- [ ] GitHub Release `vX` dibuat sebagai **PRE-RELEASE** (pilot) — seluruh aset `Releases\` (workflow release membuatnya otomatis).
- [ ] PC uji pemilik memasang `Setup.exe` pre-release; `/health` melaporkan versi baru.

## Pilot (papan printer PR-13)

- [ ] Vin Jaya: keadaan kedua PC dicatat SEBELUM disentuh; ganti di luar jam layanan; jalan
      kembali diuji (< 1 menit); N hari nota nyata.
- [ ] Hasil pilot ditulis di jurnal.

## Promosi

- [ ] Hapus centang pre-release (bit identik, tanpa rebuild).
- [ ] Hapus pre-release lama yang menumpuk (feed Velopack membaca 10 rilis terakhir).
- [ ] Baris jurnal ditutup dengan tanggal promosi.
