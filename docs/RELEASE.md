# Ceklis rilis Gama Print Agent

Satu rilis = SELURUH armada PC kasir (≤ 6 jam + restart PC), tanpa jalan pulang otomatis.
Setiap butir wajib dicentang; hasilnya dicatat di `release-journal.md`.

Sejak 1.6.0 "≤ 6 jam" adalah waktu paket TERUNDUH. Paket baru terpasang saat aman: agen menganggur 10 menit dan
tidak ada program lain yang hidup dari folder pemasangan, atau saat agen dinyalakan (README §Pembaruan diri). Agen
1.5.1 dan sebelumnya memasang kira-kira semenit sesudah unduh — menurut kode Velopack 1.2.0; pengamatannya di mesin
uji adalah butir DA-02 papan `gamapos-go-2` `board-desktop-app` dan belum dikerjakan.

**1.6.0 tidak dirilis penuh.** Ia tetap pre-release dan digantikan 1.7.0 atas perintah pemilik 29 Des 2026 (label barang
P-1226 dimasukkan sebelum agen dirilis). 1.7.0 memuat seluruh isi 1.6.0, jadi bagi komputer toko semua kalimat "sejak
1.6.0" di dokumen ini mulai berlaku saat 1.7.0 terpasang.

**Menarik rilis (tandai pre-release lagi) bukan jalan mundur yang lengkap.** Karena jarak terunduh ke terpasang kini
bisa berjam-jam:

- Komputer yang BELUM mengunduh: tertahan.
- Komputer yang SUDAH mengunduh tetapi belum memasang: paketnya dibuang pada pemeriksaan berikutnya ke GitHub yang
  BERHASIL. Pemeriksaan berjalan tiap 6 jam; pemeriksaan yang gagal (tanpa jaringan, GitHub menolak) tidak membuang apa
  pun dan baru diulang 6 jam kemudian, jadi tidak ada batas waktu yang pasti. Bila agennya dinyalakan lagi sebelum
  pemeriksaan itu (komputer dimatikan lalu dinyalakan besok pagi), paket itu TETAP terpasang saat agen menyala.
- Yang dibuang hanya berkas paket (`.nupkg`). `Update.exe` di folder pemasangan sudah ditimpa dengan milik rilis itu
  begitu paketnya terunduh (Velopack `UpdateManager.DownloadUpdatesAsync`) dan TIDAK dikembalikan. Selama versi Velopack
  sama dengan rilis sebelumnya (1.6.0 dan 1.7.0: tetap 1.2.0) isinya sama. Untuk rilis yang menaikkan Velopack, menarik rilis
  meninggalkan `Update.exe` baru di komputer yang sudah mengunduh — hitung itu saat memutuskan menaikkan Velopack.
- Komputer yang sudah memasang: tetap di versi itu. Velopack tidak pernah menawarkan versi lebih rendah.

Obat yang pasti untuk rilis cacat = rilis perbaikan bernomor lebih tinggi. Rilis perbaikan hanya sampai bila pembaruan
diri versi yang cacat itu bekerja; karena itu butir "bukti mesin uji" di bawah wajib untuk rilis yang menyentuh jalur
pembaruan.

**Jalan mundur 1.7.0 (disiapkan sebelum 1.7.0 terbit untuk semua toko).** Bukan menarik rilis, melainkan menerbitkan
1.7.1 yang berisi kode 1.5.1. Nomornya harus di atas 1.7.0 karena Velopack tidak pernah menawarkan versi lebih rendah:

- Cabang `rollback-1.7.1-old-code` **BELUM dibuat** (keadaan 29 Des 2026). Isinya: main `faca712` (isi program sama
  persis dengan v1.5.1) + `<Version>` 1.7.1. Sebelum centang pre-release 1.7.0 dihapus, cabang itu harus ada di GitHub
  dan lulus build Release net48 + `SchemaGateTests` (ceklis Promosi di bawah); buktinya ditulis di sini.
- Format `printers.json` tidak berubah di 1.6.0 maupun 1.7.0, jadi kode lama membaca pemetaan yang ada;
  `printers.backup.json` dibiarkan dan tidak dibaca. Kode lama mengabaikan isian `priceChangedOn` dan mencetak label
  barang susunan lama (kode, harga, QR; P-1226); web tidak perlu diubah untuk jalan mundur ini.
- Cabang lama `rollback-1.6.1-old-code` (commit 9419c42, `<Version>` 1.6.1, disiapkan 27 Des 2026 untuk 1.6.0) tidak
  menolong komputer yang sudah 1.7.0: 1.6.1 lebih rendah dari 1.7.0. Cabang itu masih ada di GitHub; menghapusnya =
  izin pemilik.
- Langkah (tiap langkah izin pemilik): `gh workflow run release -f version=1.7.1 --ref rollback-1.7.1-old-code`
  (workflow `release` selama ini selesai ±1 sampai 2 menit) → periksa 6 aset + SHA-256 → hapus centang pre-release.
- Yang sampai dan kapan: komputer yang sudah di 1.7.0 mengunduh 1.7.1 dalam ≤ 6 jam dan memasangnya saat aman (agen
  menganggur 10 menit, atau saat agen dinyalakan) — lewat pembaruan diri milik 1.7.0 sendiri, jadi hanya menolong bila
  cacatnya bukan di jalur itu. Komputer yang masih di 1.5.1 langsung menerima 1.7.1.
- Menandai 1.7.0 pre-release lagi boleh dikerjakan bersamaan, tetapi itu hanya menahan komputer yang belum mengunduh.
  Satu lubang lama yang tercatat (register `gamapos-go-2` P-1217, bukan dari 1.6.0 atau 1.7.0): bila sumber masih
  menawarkan versi di atas versi terpasang, paket terunduh lain yang LEBIH TINGGI dari tawaran itu tidak dibuang dan bisa
  terpasang saat agen menganggur. Menerbitkan versi lebih tinggi tidak terkena lubang ini; menarik rilis terkena.
- Sesudah 1.7.0 terbukti baik di armada, cabang itu dihapus; nomor 1.7.1 tetap bebas dipakai rilis berikutnya selama
  belum pernah diterbitkan.

## Hal yang diketahui pada jalur pembaruan (1.6.0)

- **Pemasangan yang gagal.** Bila `Update.exe` menyalakan ulang agen sesudah gagal memasang, agen mengenalinya dari versi
  yang dititipkannya (`--update-attempted=<versi>`) dan tidak mengunduh atau memasang versi itu lagi sampai agen
  dinyalakan berikutnya; lalu satu percobaan lagi per penyalaan. Rilis yang paketnya tidak bisa dipasang di suatu komputer
  berarti satu percobaan (agen mati beberapa detik, jendela kemajuan Velopack tampil) tiap komputer itu dinyalakan,
  sampai rilis perbaikan terbit.
- **Tidak tertutup, sudah begitu sejak 1.5.1:** bila `Update.exe` gagal sebelum sampai ke langkah pasang (folder
  pemasangan tidak dikenali) atau gagal menyalakan exe agen, agen TIDAK dinyalakan ulang sama sekali — agen mati sampai
  pengguna masuk Windows lagi atau menyalakannya lewat ikon. Agen tidak bisa menjaga ini dari dalam; tandanya di
  `velopack_GamaPrintAgent.log`.
- **Pemasangan yang tidak bisa dimulai** (`Update.exe` tidak ada, tidak bisa dijalankan): agen tetap hidup, mencatatnya
  sekali, dan mencoba lagi tiap menit tanpa mengganggu kasir.
- **Unduhan yang berhenti di tengah** (P-1209): lima menit tanpa data mengakhiri percobaan unduh; Velopack mencoba
  sekali lagi dengan alamat berhuruf kecil, dan bila itu gagal atau juga berhenti, baris log `unduhan … berhenti`
  ditulis (sekitar lima menit sesudah data terakhir bila percobaan kedua langsung gagal, sekitar sepuluh bila ia juga
  berhenti) dan unduhan diulang dari awal pada pemeriksaan berikutnya (6 jam, atau saat agen dinyalakan). Unduhan tidak
  dilanjutkan dari tengah. Sambungan yang putus sebelum kepala jawaban diterima dibatasi Velopack sendiri (30 menit).
- **Berkas paket yang tidak terbaca** (P-1208): berkas versi yang ditawarkan yang sudah ada di `packages\` tetapi tidak
  terbaca Velopack (0 byte, terpotong, ujungnya berisi nol) dibuang dan diunduh lagi saat itu juga. Paket yang terbaca
  tetapi isinya rusak di tengah tidak dikenali di sini; ia gagal saat dipasang dan ditangani butir "Pemasangan yang
  gagal" di atas.
- **Tidur.** Waktu komputer tidur tidak dihitung menganggur; waktu menyala sebelum dan sesudah tidur dijumlahkan. Tidur
  yang lebih pendek dari 3 menit tidak dikenali dan terhitung menganggur.

## Hal yang diketahui pada `Setup.exe` di atas agen terpasang (1.6.0)

`Setup.exe` yang dijalankan di atas agen yang sudah terpasang (versi lebih lama, sama, atau lebih baru) mengosongkan
`%LOCALAPPDATA%\GamaPrintAgent\`; `%APPDATA%\GamaPrintAgent\` tidak (P-1202 register `gamapos-go-2`, butir DA-45 papan
`board-desktop-app`). Pembaruan otomatis lewat `Update.exe` tidak menghapus apa pun.

- **Pemetaan printer bertahan sejak 1.6.0** lewat salinan `%APPDATA%\GamaPrintAgent\printers.backup.json`, yang dipulihkan
  agen saat pertama menyala (README §Jalur data di PC).
- **`Setup.exe` 1.6.0 di atas agen 1.5.1 ke bawah TIDAK memulihkan pemetaan bila komputer itu belum pernah menjalankan
  1.6.0 ke atas**: agen lama tidak pernah menulis salinan. Toko seperti itu memetakan printer sekali lagi. Agen yang naik
  ke 1.6.0 lewat pembaruan otomatis menulis salinannya saat pertama menyala, jadi sesudah itu `Setup.exe` aman.
- **Salinan lama bisa hidup lagi.** Bila komputer itu PERNAH menjalankan 1.6.0 ke atas lalu diturunkan dengan `Setup.exe`
  1.5.1, salinan dari masa 1.6.0 masih ada di `%APPDATA%` (tidak dikosongkan `Setup.exe`) dan agen 1.5.1 tidak pernah
  memperbaruinya. `Setup.exe` 1.6.0 ke atas yang dijalankan kemudian memulihkan salinan LAMA itu, bukan pemetaan yang
  dibuat selama 1.5.1: agen tidak bisa membedakan salinan basi (yang diperiksa hanya terbaca dan memetakan paling sedikit
  satu peran). Karena itu turun ke 1.5.1 selalu disertai menghapus `%APPDATA%\GamaPrintAgent\printers.backup.json`.
- **Salinan tidak dicocokkan dengan printer yang terpasang.** `%APPDATA%` adalah folder Roaming. Salinan dari komputer
  lain (profil berpindah, atau folder `AppData\Roaming` disalin ke PC baru) atau dari masa sebelum printer diganti atau
  dilepas dipulihkan apa adanya. Peran yang lalu menunjuk printer yang tidak terpasang membuat cetak DITOLAK
  (`PRINTER_NOT_FOUND` untuk nota, `Printer QRLABEL … tidak ditemukan` untuk label QR) sampai dipetakan ulang di
  Pengaturan → Printer; tanpa salinan, agen yang sama mencetak ke printer utama Windows. Salinan sengaja tidak disaring
  dengan daftar printer terpasang saat agen menyala: agen menyala saat login dan daftar itu bisa belum lengkap, sehingga
  pemetaan yang benar ikut terbuang. Perilaku lain = putusan pemilik (aturan mutlak 3 `CLAUDE.md`).
- **`printers.json` yang ADA tetapi tidak terbaca tidak menimpa salinan.** Berkas 0 byte atau JSON rusak (listrik padam
  tepat sesudah pemetaan disimpan — penulisan tidak dipaksa ke cakram; atau berkas disunting tangan dengan salah ketik)
  diperlakukan agen sebagai "tanpa pemetaan". Saat agen menyala teks begitu tidak pernah disalin ke salinan; bila
  salinannya layak dipakai, salinan itu dipulihkan menjadi `printers.json` (log `Config: printers.json tidak terbaca -
  dipulihkan dari salinan (N peran)`). Pemetaan yang sengaja dikosongkan (`{}`) terbaca, jadi tetap menang dan salinan
  ikut kosong.
- **Tetap hilang** (tidak disalin): `logs\`, `jobs\`, `setup\`, `catalog\`, `debug.flag`, penanda pemulihan printer default.
  Log yang hilang berarti jejak sebelum `Setup.exe` tidak ada lagi di komputer itu.
- Salinan bertahan lintas uninstall (folder yang sama dengan `device-id`): pasang lagi sesudah uninstall = pemetaan lama
  hidup lagi. Mengosongkan pemetaan dengan sengaja = menyimpan semua peran kosong (`POST /printers/config`), bukan
  menghapus `printers.json`.
- `CLAUDE.md` repo ini (bagian "Jalur data yang tidak boleh berpindah") memuat berkas salinan ini sejak 27 Des 2026
  (izin pemilik).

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
- [ ] **Bukti kertas label barang** (P-1226; wajib untuk rilis yang menyentuh `QrLabel.vb`, `QrLabelLayout.vb`, atau
      `QrLabelFormat.vb` — 1.7.0 menyentuh ketiganya). Dikerjakan SEBELUM pre-release dibuat. `ci/LabelLayoutNet48Tests`
      hanya menggambar ke bitmap; printer label, driver, dan stiker yang terpilih tidak pernah ikut di CI. Agennya =
      paket uji CI dari commit yang akan dirilis (berkas hasil run `ci` bernama `test-package-<versi>-test.<N>.1`,
      README §CI; untuk 1.7.0: `test-package-1.7.0-test.<N>.1`), bukan pre-release. Dari agen itu, ke printer label
      sasaran berstiker 40 × 30 mm, lewat `POST /print`: `fixtures/qr_item_label_price_date.sample.json` (harga, QR,
      tanggal) dan `fixtures/qr_item_label.sample.json` (harga dan QR saja). Yang diperiksa di kertas: tanggal
      `29/12/2026` utuh dan tidak terpotong di tepi bawah; tidak ada tulisan kode barang; QR terbaca pemindai toko dan
      isinya kode barang (tinta tanggal hanya ±1 kotak QR di bawah QR — bila sulit terbaca, `y` tanggal digeser dan
      butir ini diulang); harga terbaca dan koma atau titik pemisah ribuannya utuh (tepi putih QR bisa menimpa ekor
      koma, `printer-v1-formatting.md` bagian label). Hasil dan fotonya dicatat di baris jurnal dan di
      `printer-v1-formatting.md` bagian label. Tanpa butir ini pre-release tidak dibuat.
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
      `DownloadGuard.vb`, `StallAwareDownloader.vb`, `InstallFolderProcesses.vb`, bagian Velopack di `Program.Main`, timer pasang di `Tray.vb`, atau versi Velopack). CI
      hanya menguji fungsi murni dan exe dari folder build, tempat Velopack melaporkan "tidak terpasang"; jalur pasang
      pada agen TERPASANG tidak pernah berjalan di CI. Sebelum promosi, dari agen versi ini yang dipasang lewat
      `Setup.exe` (bukan dijalankan dari folder build), dilampirkan log agen dan `velopack_GamaPrintAgent.log`:
      - baris `Update: memasang … (Startup)` dan `Update: memasang … (Periodic)`, masing-masing diikuti versi baru yang
        menyala — bukti agen versi ini masih bisa memperbarui diri lewat kedua pemicu;
      - sekali dinyalakan lewat ikon Start/Desktop (peluncur Velopack) dengan paket terunduh: terpasang tepat satu kali;
      - program kedua dari folder `current` hidup: tidak terpasang, dan log menyebut nama exe-nya (bukti daftar proses
        terbaca pada agen terpasang);
      - jalur GitHub Releases dengan kode baru: paket uji `test-package-github-path-*` (README §CI) dipasang tanpa
        variabel, lalu memperbarui diri ke rilis penuh terbaru;
      - versi titipan sampai: sesudah tiap pemasangan di atas, `velopack_GamaPrintAgent.log` memuat
        `Exe Args: Some(["--update-attempted=<versi>"])`, dan log agen versi baru TIDAK memuat baris `GAGAL`;
      - pemasangan yang gagal dikenali walau paketnya terhapus: sumber uji `GAMA_AGENT_UPDATE_URL` menyajikan paket
        `test-package-next-*`; sesudah baris `terunduh`, agen dimatikan lewat menu Keluar, lalu berkas `.nupkg` di
        `packages\` dirusak di tengahnya (daftar isi zip tetap utuh, isinya tidak):
        `$p=(Get-ChildItem "$env:LOCALAPPDATA\GamaPrintAgent\packages\*-full.nupkg")[0].FullName; $b=[IO.File]::ReadAllBytes($p); $m=[int]($b.Length/2); for($i=0;$i -lt 65536;$i++){$b[$m+$i]=0}; [IO.File]::WriteAllBytes($p,$b)`,
        lalu agen dinyalakan lewat ikon. Yang harus terlihat: `Update: memasang … (Startup)`; di catatan Velopack
        `Deleting package … to prevent update loop`; agen menyala lagi di versi lama dengan baris
        `Update: pemasangan <versi> GAGAL (versi terpasang tetap …)`; ±15 detik kemudian `… tidak diunduh lagi sampai agen
        dinyalakan berikutnya`; folder `packages\` tetap tanpa paket itu, dan selama 30 menit agen dibiarkan menganggur
        tidak ada baris `memasang` kedua. Sesudah agen dimatikan dan dinyalakan lagi: paket diunduh ulang (berkas dari
        sumber uji utuh) dan terpasang sesudah agen menganggur 10 menit. Bila Velopack ternyata tidak menghapus paket yang dirusak dengan cara ini, catat
        apa yang tertulis di catatannya — baris `GAGAL` tetap harus muncul;
      - tidur tidak menolkan hitungan: agen dinyalakan dengan sumber uji `GAMA_AGENT_UPDATE_URL` (paket terunduh ±15 detik
        kemudian) dan dibiarkan menyala 6 menit tanpa cetak, lalu komputer ditidurkan (Sleep) ≥ 5 menit dan dibangunkan.
        Yang harus terlihat: baris `pemeriksaan berkala terlambat N menit (komputer baru bangun) — waktu itu tidak
        dihitung; lama menganggur kini M menit` dengan M = menit menyala sebelum tidur (bukan 0, bukan N); tidak ada
        `memasang` pada detak itu; dan `memasang … (Periodic)` muncul ±4 menit sesudah bangun (menit menyala sebelum dan
        sesudah tidur berjumlah 10), bukan 10 menit sesudah bangun.
      - berkas paket yang tidak terbaca (P-1208), tiga rupa, masing-masing: sesudah baris `terunduh` agen dimatikan,
        berkas `.nupkg` di `packages\` dirusak, lalu agen dinyalakan: (a) dijadikan 0 byte; (b) dipotong separuh;
        (c) ukuran tetap, separuh akhir diisi nol. Yang harus terlihat ±15 detik sesudah agen menyala: `Update: paket
        <versi> yang sudah ada di komputer ini tidak terbaca — dibuang, diunduh lagi`, lalu `<versi> terunduh —
        menunggu saat aman untuk dipasang`; berkas di `packages\` kembali berukuran penuh; paket itu lalu terpasang
        (sesudah menganggur 10 menit, atau saat agen dinyalakan lagi). Pembanding (d), berkas utuh: sesudah baris
        `terunduh`, agen dimatikan dan dinyalakan lagi dengan program kedua dari folder `current` hidup (pemasangan
        saat menyala tertahan): 30 detik kemudian TIDAK ada baris `tidak terbaca`, dan jam ubah berkas `.nupkg` sama
        seperti sebelumnya (paket yang sehat tidak dibuang dan tidak diunduh lagi);
      - unduhan yang berhenti (P-1209): sumber uji `GAMA_AGENT_UPDATE_URL` menyajikan sebagian paket lalu diam, juga
        pada permintaan kedua (Velopack mencoba sekali lagi dengan alamat berhuruf kecil). Yang harus terlihat: lima
        menit sesudah permintaan KEDUA diam (±sepuluh menit sesudah yang pertama; jamnya dari catatan sumber uji),
        `Update: unduhan <versi> berhenti: tidak ada data dari sumber pembaruan selama 5 menit (N byte diterima) —
        dicoba lagi pada pemeriksaan berikutnya`; nota yang dikirim ke `POST /print` sebelum, tepat saat, dan sesudah
        kedua batas lima menit itu tercetak; sesudah baris itu `packages\.velopack_lock` bisa dibuka sendirian
        (kunci lepas); sesudah agen dinyalakan lagi dengan sumber uji yang utuh, paket terunduh dan terpasang;
      - unduhan lambat yang mengalir (P-1209): sumber uji mencicil paket dengan jeda di bawah lima menit tetapi lama
        seluruhnya di atas lima menit: paket terunduh utuh, tanpa baris `berhenti`.
- [ ] **Bukti mesin uji untuk pemetaan printer yang bertahan** (DA-45; wajib untuk rilis yang menyentuh `ConfigBackup.vb`,
      penulisan `printers.json` di `Printers.vb`, `AppPaths.ConfigPath`/`ConfigBackupPath`, urutan awal `Program.Main`,
      atau versi Velopack). CI hanya meniru folder data yang kehilangan `printers.json` (smoke langkah 17); `Setup.exe`
      sungguhan tidak pernah berjalan di CI. Dilampirkan log agen dan hasil `GET /printers` sebelum dan sesudah:
      - `Setup.exe` versi ini di atas agen **versi ini** yang perannya sudah dipetakan: sesudah agen menyala lagi,
        `GET /printers` menunjukkan peran yang sama seperti sebelum `Setup.exe`, `printers.json` ada lagi, dan log baru
        memuat `Config: printers.json tidak ada - dipulihkan dari salinan (N peran).` dengan N = jumlah peran terpetakan;
      - `Setup.exe` versi ini di atas agen **1.5.1** yang perannya sudah dipetakan, di komputer yang belum pernah
        menjalankan 1.6.0 ke atas — atau sesudah `%APPDATA%\GamaPrintAgent\printers.backup.json` dihapus lebih dulu
        (mesin uji yang baru menjalankan butir di atas masih menyimpan salinan itu; `Setup.exe` 1.5.1 tidak
        menghapusnya, dan tanpa dihapus salinan lama itulah yang dipulihkan): pemetaan TIDAK pulih (semua peran kosong,
        tidak ada baris `dipulihkan`) — keterbatasan yang diketahui, dicatat apa adanya. Sesudah dipetakan lagi,
        `%APPDATA%\GamaPrintAgent\printers.backup.json` ada dan `Setup.exe` berikutnya memulihkan;
      - pembaruan otomatis dari 1.5.1 ke versi ini (lewat `Update.exe`), dengan syarat yang sama (komputer belum pernah
        menjalankan 1.6.0 ke atas, atau `printers.backup.json` dihapus lebih dulu — salinan lama yang kebetulan sama
        dengan `printers.json` membuat baris di bawah tidak muncul): pemetaan tetap, dan log pertama versi ini
        memuat `Config: salinan pemetaan printer disamakan dengan printers.json.` — bukti armada yang naik lewat
        pembaruan otomatis sudah punya salinan sebelum `Setup.exe` mana pun dijalankan;
      - sesudah menyimpan pemetaan dari web (Pengaturan → Printer): log memuat `Config: salinan pemetaan printer
        diperbarui.` dan isi `printers.backup.json` sama dengan `printers.json`.

## Pilot (papan printer PR-13)

- [ ] Vin Jaya: keadaan kedua PC dicatat SEBELUM disentuh; ganti di luar jam layanan; jalan
      kembali diuji (< 1 menit); N hari nota nyata.
- [ ] Hasil pilot ditulis di jurnal.

## Promosi

- [ ] Hapus centang pre-release (bit identik, tanpa rebuild).
- [ ] Jalan mundur ditulis di baris jurnal sesuai kenyataan (lihat "Menarik rilis" di atas): menandai pre-release lagi
      hanya menahan komputer yang belum memasang; sisanya butuh rilis bernomor lebih tinggi atau `Setup.exe` per komputer.
- [ ] Rilis bernomor lebih tinggi berisi kode rilis sebelumnya sudah SIAP sebelum centang pre-release dihapus: cabangnya
      ada di GitHub, lulus build + `SchemaGateTests`, dan perintah rilisnya tertulis di jurnal (1.7.0: "Jalan mundur
      1.7.0" di atas — cabang `rollback-1.7.1-old-code` dengan `<Version>` 1.7.1, BELUM dibuat per 29 Des 2026;
      perintahnya `gh workflow run release -f version=1.7.1 --ref rollback-1.7.1-old-code`).
- [ ] Hapus pre-release lama yang menumpuk (feed Velopack membaca 10 rilis terakhir).
- [ ] Baris jurnal ditutup dengan tanggal promosi.
