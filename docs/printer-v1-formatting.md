# Acuan Formatting Printer V1

> STATUS: RUJUKAN
> Telaah kode: 2–3 Oktober 2026, commit `11c95fa`.
> V1 merupakan baseline operasional yang sudah digunakan dan dinyatakan battle-tested oleh pemilik.

Dokumen ini menjelaskan formatting per printer. Perilaku lama, keterbatasan
kode, dan contoh pengembangan dibedakan agar pembaca tidak menganggap semuanya
sebagai izin perubahan.

Dokumen ini tidak mengizinkan perubahan v1, aktivasi v2, atau rilis agent.
Pengalaman operasional pemilik bukan klaim bahwa semua input ekstrem atau
seluruh printer telah diuji ulang dalam telaah ini.

## 1. Epson TM-U220IIB — Nota 40 Kolom

### Fungsi dan sumber kode

Digunakan untuk nota kasir, campuran, kasbon, retur, bukti piutang, ambil bon,
serta slip gaji/BPJS. Jenis cetakan dibedakan oleh `jobType`; model printer
bukan pengganti pemetaan peran printer.

Sumber utama:

- [ReceiptCommon.vb](../src/SpikeTransport/ReceiptCommon.vb)
- [CashierReceipt.vb](../src/SpikeTransport/CashierReceipt.vb),
  [SplitReceipt.vb](../src/SpikeTransport/SplitReceipt.vb),
  [KasbonReceipt.vb](../src/SpikeTransport/KasbonReceipt.vb)
- [ReturnReceipt.vb](../src/SpikeTransport/ReturnReceipt.vb),
  [ReceivableReceipt.vb](../src/SpikeTransport/ReceivableReceipt.vb),
  [AmountListSlip.vb](../src/SpikeTransport/AmountListSlip.vb)

### Font dan area formatting

| Bagian | Font | Area logis |
|---|---|---|
| Nama toko pada header penjualan | Courier New, 18 pt | 20 kolom |
| Alamat, kontak, isi penjualan | Courier New, 9 pt Bold | 40 kolom |
| Retur | Courier New, 10 pt Bold | 40 kolom |
| Nama toko pada bon terpilih | Courier New, 18 pt Bold | 20 kolom |
| Isi bon terpilih/bukti piutang biasa | Courier New, 9 pt Bold | 40 kolom |
| Judul “AMBIL BON” | Courier New, 18 pt Bold | 20 kolom |
| Isi “AMBIL BON” | Courier New, 10 pt Bold | 40 kolom |

Lebar kolom bukan satuan milimeter. Area 20 kolom pada font besar tidak boleh
disamakan dengan 20 kolom font isi. Header penjualan mengatur nama font dan
ukuran 18 pt sebelum mengganti font isi menjadi objek baru 9 pt Bold; jangan
menambahkan asumsi gaya font yang tidak ditetapkan eksplisit oleh jalur itu.

### Cara membuat teks tengah, kiri, dan kanan

V1 menggunakan posisi karakter melalui `TAB`, dibungkus helper `T(col)`.
Kolom pertama adalah **1**. Contoh berikut merupakan alternatif penempatan,
bukan tiga instruksi yang harus dijalankan sekaligus:

```vb
' Rata kiri
printer.Print(T(1), text)

' Rata tengah dalam area yang dipilih
Dim centerColumn As Integer = ((columnCount - text.Length) \ 2) + 1
printer.Print(T(centerColumn), text)

' Rata kanan
Dim rightColumn As Integer = columnCount - text.Length + 1
printer.Print(T(rightColumn), text)
```

Rumus tersebut untuk teks satu baris yang muat dalam area. Teks panjang harus
mengikuti aturan wrapping.

Contoh nama toko **TOKO** pada font 18 pt:

```text
Area: 20 kolom
Panjang: 4 karakter
Spasi kiri: (20 − 4) \ 2 = 8
Posisi awal: TAB(9)
```

Alamat dan kontak menggunakan area **40 kolom**, bukan 20.

Pembagian bilangan bulat dapat menghasilkan selisih setengah kolom ketika
sisa ruang ganjil. Patokan tengah adalah area isi cetakan, bukan otomatis
seluruh lebar kertas.

### Header dan pelanggan

Header penjualan: nama toko → alamat → kontak → satu baris kosong.

`PrintCentered` memotong teks panjang berdasarkan jumlah karakter, bukan
batas kata. Kode sekarang melanjutkan potongan berikutnya; perbaikan terhadap
pengulangan potongan awal sudah tercatat di kode sebagai perubahan yang
disetujui pada 20 Juni 2026.

Keterbatasan saat ini:

- Teks kosong menghasilkan `NO NAME`, termasuk ketika helper dipakai untuk
  alamat/kontak.
- Panjang tepat kelipatan lebar kolom menghasilkan iterasi terakhir dengan
  teks kosong.

Blok pelanggan: PEMBELI → ALAMAT → NO HP → PO. Alamat memiliki wrapping dengan
baris lanjutan sejajar setelah caption. Nama, telepon, dan PO tidak memiliki
wrapping eksplisit yang sama.

Retur tanpa PO bergantung pada payload PO kosong; helper bersama tidak
otomatis membuang PO.

### Nomor nota dan waktu

- `NO:` di kolom 1; nomor di kolom 4.
- Tanggal di kolom 19.
- Jam rata kanan hingga kolom 40.
- Kasir, campuran, dan kasbon mendukung baris `CETAK ULANG:` tambahan.

Penanda cetak ulang tidak mengganti nomor atau waktu transaksi asli. Posisi
jam rata kanan merupakan penyimpangan yang disetujui dan dicatat di kode;
jangan mengembalikannya ke posisi aplikasi asal tanpa keputusan pemilik.

### Barang dan angka

Lebar kuantitas mengikuti teks kuantitas terpanjang dalam daftar. Nama barang
dimulai setelah area kuantitas.

Renderer memilih format satu baris, dua baris, atau beberapa baris berdasarkan
panjang nama dan angka. Total barang diarahkan ke kolom 40. Pemisah antarbarang
berupa `-`; setelah barang terakhir berupa `=`. Jangan memaksakan satu baris
atau mengubah lebar kuantitas per barang tanpa pembandingan hasil lama.

`qtyDisplay` didahulukan. Jika kosong, helper memformat bilangan bulat, pecahan
umum (`1/2`, `1/4`, `3/4`), atau desimal dengan titik. Pecahan negatif perlu
pemeriksaan tersendiri sebelum helper digunakan untuk kebutuhan baru.

Uang v1 menggunakan `Double` dan format `###,###` mengikuti culture proses.
Nilai nol dapat menjadi teks kosong; beberapa pemanggil menanganinya dengan
literal `0`.

Ini catatan kompatibilitas v1, bukan anjuran menggunakan `Double` untuk
perhitungan uang baru.

Keputusan desain pemilik, ditegaskan 3 Oktober 2026 setelah uji fisik:
“UANG DITERIMA” dan “KEMBALIAN” **sengaja tidak dimasukkan** dalam desain
nota agar tampilan cetak sederhana. Nota penjualan menggambarkan total
nilai belanja setelah diskon/pembulatan dan komponen nota yang berlaku;
bukti piutang menggambarkan nilai pembayaran/alokasi piutang setelah
pengurangan yang berlaku. Ini bukan kekurangan v1 yang boleh “dilengkapi”
atas inisiatif implementer. Penambahan memerlukan keputusan pemilik.

V2 mengikuti keputusan tersebut: kedua baris tidak dicetak dan
`tenderSen`/`changeSen` tidak dikirim dalam kontrak printer penjualan/piutang.
Parser menolak kedua field sebagai field asing. Snapshot, data audit, dan
perhitungan uang diterima/kembalian tetap milik server aplikasi; penghapusan
dari proyeksi cetak tidak menghapus data tersebut atau mengubah pembayaran.
Nota v1, font, posisi kolom, dan renderer yang sudah teruji tidak diubah.

Riwayat kesalahan: `BuildReceivableAmountRows` sempat menambahkan kedua
baris untuk CASH dengan kembalian positif. Selected tunai bisa memakai
uang fisik lebih besar dari tagihan, tetapi pelunasan tetap sebesar tagihan
dan selisih dikembalikan; itu bukan izin melebihi saldo piutang.
FIFO membentuk tender sama dengan nominal kas dan kembalian nol, sehingga
baris tambahan tersebut tidak muncul pada hasil FIFO yang sah.
Kedua baris dihapus pada `7dbc4d2`; kemudian pengirim Go dan parser agent
diselaraskan untuk menghapus field dari kontrak cetak atas persetujuan pemilik.

### Perbedaan logika nota

| Jenis | Perilaku v1 |
|---|---|
| Kasir/campuran | Belanja → diskon → biaya layanan. Grand total muncul jika diskon atau biaya bukan nol. |
| Kasbon | Bayar yang ditampilkan termasuk biaya layanan; sisa = belanja − pembayaran. Renderer tidak memiliki diskon. |
| Retur | Tanpa header toko; satu total dari payload; footer khusus. |
| Piutang biasa | Sisa = total bon − nominal; biaya layanan ditambahkan pada grand total dan bayar. |
| Bon terpilih | Total terpilih dikurangi biaya transfer, materai, dan diskon. |
| Bon terpilih kartu | Perhitungan bon terpilih ditambah biaya EDC. |
| Gaji/BPJS | Mencetak baris nominal positif; grand total berasal dari payload. |
| Penawaran harga | Blok pelanggan/nomor diganti peringatan bukan nota pembayaran. |

Rumus renderer lama tidak otomatis menjadi aturan bisnis untuk versi baru.
Kasir v1 menghitung grand total dari komponen; jangan menganggap semua
properti model payload pasti digunakan oleh renderer.

Jika komentar berbeda dari implementasi, periksa kode yang dijalankan.
Misalnya komentar lama di model split tentang urutan biaya/diskon berbeda
dari pemakaian `PrintStandardTotals` sekarang, dan komentar header piutang
terpilih menyebut tidak bold padahal kode mengaktifkan bold.

### Footer dan nama pemroses

Footer penjualan:

```text
TAB(6)  : TANDA TERIMA
TAB(25) : HORMAT KAMI
Tiga baris ruang tanda tangan
Branding dengan spasi tetap
```

`HORMAT KAMI` menempati kolom 25–35.

Nama kasir di bawahnya adalah tambahan **v2**, bukan fitur footer penjualan
v1. Penempatannya harus memakai acuan caption yang sama, bukan asumsi
kesetaraan antara `TAB` dan `CurrentX`.

Kandidat penjualan v2 pada checkpoint 3 Oktober 2026 memakai
`LayoutSaleHeaderColumns`, `LayoutSaleOriginalNameColumns`, dan
`LayoutSaleReprintNameColumns` untuk menghasilkan teks dengan spasi kolom.
Caption tetap kolom 25; Siti dimulai pada kolom 28, dengan toleransi setengah
kolom karena panjang nama/caption genap-ganjil. Pemilik menerima hasil fisik
contoh penjualan tunai `a4e560d` pada 3 Oktober 2026. Ini tidak mengubah v1
atau membuktikan seluruh variasi v2; hasil dan batas uji dicatat di
[print-layout-validation.md](print-layout-validation.md).

Footer retur hanya menggunakan `TANDA TERIMA`, keterangan nota merah, dan
ruang tanda tangan khusus. Bukti piutang biasa memiliki susunan lain: nama
toko dan operator di bagian bawah. Jangan menyeragamkan footer semua jenis.

Kandidat piutang/retur v2, checkpoint 3 Oktober 2026 setelah foto batch:

- Piutang mempertahankan `HORMAT KAMI` di kolom **1**, bukan 25 seperti
  penjualan. Retur mempertahankan `TANDA TERIMA` di kolom **25**.
- `LayoutOriginalNameColumns` memakai pusat caption masing-masing. Jika
  center tidak muat, nama rata kanan; lebih dari 40 kolom dibungkus tanpa
  membuang teks. `LayoutReprintNameColumns` merencanakan baris pencetak ulang
  terpisah dan rata kanan. Normalisasi whitespace tetap berlaku.
- Renderer mencetak baris nama melalui `printer.Print(T(1), line)` dengan
  spasi kolom. **Jangan memakai `CurrentX` hasil `TextWidth` untuk footer**:
  foto batch memperlihatkan `SYNTHETIC OWNER` menjadi `SYNTHETIC` dan
  `KASIR ASAL/AWAL` menjadi `KASIR`, walaupun tes metrik murni dahulu lulus.
- Font 9 pt piutang/10 pt retur, header, angka dan caption lainnya tetap.
  Branding retur tetap terakhir; piutang tidak mendapat branding tambahan.
  Hasil fisik setelah perbaikan belum dibuktikan; batch uji ulang hanya
  lima bukti piutang dan dua retur, bukan mengulang penjualan.

Tindak lanjut: foto `IMG_3927.HEIC` memperlihatkan ketujuh contoh dengan
nama utuh dan pemilik menerima pemeriksaan. Center/rata kanan mengikuti
anchor di atas. Ini bukti footer pada contoh, bukan semua payload/glyph.
Jalur browser staging terpisah memakai mode probe `--serve`; formatter
tetap sama, tetapi HTTP/role mapping agent terpasang belum dibuktikan.

### Catatan koreksi cetak ulang v2 — keputusan 3 Oktober 2026

Snapshot penerbitan mempertahankan identitas/angka asal, **bukan izin
mencetak seluruh audit**. Pemilik menyetujui draft ringkas setelah melihat
foto cetak ulang yang terlalu padat. Nota tanpa koreksi tidak memiliki
blok koreksi; nama asli tetap, kemudian “Dicetak ulang oleh: …” di footer.
Baris nomor/waktu CETAK ULANG yang sudah ada pada v1 tetap dipertahankan.

Untuk penjualan yang dikoreksi, blok sesudah jumlah hanya memuat:

```text
KOREKSI SETELAH NOTA DIBUAT:
Pelanggan: Andi
Diubah menjadi KASBON
Metode DP: TRANSFER

Angka di atas mengikuti nota asal.
```

Tampilkan hanya koreksi yang benar-benar ada. Koreksi metode yang bukan
konversi kasbon memakai “Metode: TUNAI/TRANSFER/EDC”, bukan METODE DP.
Nama pelanggan kosong memakai “Pelanggan: diperbarui”, tanpa mengarang nama
atau mencetak ID internal. Nilai DP/saldo terkini tidak direka dari nota
asal. ID pelanggan, waktu/pelaku setiap koreksi, dan “SALDO SEKARANG: LIHAT
RIWAYAT” tidak dicetak; data audit/snapshot dan validator tetap dipertahankan.
Nama panjang tetap dibungkus dengan helper pelanggan yang sama.

Fixture Unicode ekstrem tetap untuk regresi teknis; contoh penilaian
tampilan normal terpisah dari fixture tersebut. Jangan memperlakukan lolos
tes Unicode di Linux sebagai bukti glyph/posisi benar pada printer fisik.
Jangan menambahkan detail lain pada nota tanpa draft yang disetujui pemilik.

## 2. Epson LX-310 — Surat Jalan 82 Kolom

### Fungsi, kertas, dan font

Digunakan untuk `delivery_order`, dengan kertas surat jalan yang mendukung
area 82 kolom.

- Font: Courier New, 12 pt Regular.
- Lebar logis: 82 kolom.
- Maksimal 17 item per halaman.
- Sumber: [DeliveryOrder.vb](../src/SpikeTransport/DeliveryOrder.vb).

Kode tidak menetapkan ukuran kertas fisik tertentu dalam milimeter.
Pengaturan kertas dan kelayakan 82 kolom tetap harus diperiksa pada printer
sasaran. PDF A4 bukan bukti bahwa seluruh lebar cetak fisik sesuai.

### Cara membuat kalimat center, kiri, dan kanan

Gunakan prinsip kolom yang sama, tetapi dengan area **82**, bukan 40:

```vb
Dim text As String = "SURAT JALAN"
Dim centerColumn As Integer = ((82 - text.Length) \ 2) + 1
printer.Print(T(centerColumn), text)
```

Panjang `SURAT JALAN` adalah 11 karakter; posisi awal menjadi `TAB(36)`.
Rata kiri memakai `T(1)`; rata kanan memakai `T(82 - text.Length + 1)`.
Contoh ini berlaku untuk teks satu baris yang muat pada area tersebut.

**Ini contoh cara membuat teks center, bukan susunan judul v1 saat ini.**
Kode v1 mencetak judul di kolom 1. Dokumentasi tidak mengizinkan pemindahan
judul tersebut.

### Susunan dan pagination v1

- Judul di kiri, tanggal rata kanan.
- Identitas toko di kiri; pelanggan mulai kolom 52.
- QTY di kolom 2, UNIT di kolom 10, NAMA BARANG di kolom 20.
- Tidak mencetak harga atau total uang.
- Header diulang setiap halaman.
- Halaman terakhir diberi baris kosong hingga area 17 item terisi.
- `EndDoc` dipanggil setiap halaman.

Nama barang tidak memiliki wrapping eksplisit. Jangan menambah wrapping
tanpa mempertimbangkan tinggi baris dan pagination.

Perhitungan sisa item halaman terakhir memakai
`Math.Min(RowMax, itemTotal - startIdx)`, sehingga kelipatan 17 tetap mencetak
item halaman terakhir. Jangan mengembalikannya ke perhitungan `Mod` yang
dahulu menghasilkan halaman terakhir tanpa item.

### Surat jalan schema 2 (`delivery_note`) — P-645 / CO-11, 12 Oktober 2026

> **Status: diuji fisik 17 Okt 2026** di LX-310 dengan kertas 9,5 × 5,5 in
> (hasil dan setelan driver wajib di bawah); belum dirilis. Build, schema
> gate, smoke CI, dan respons sukses bukan bukti hasil kertas.

Dasar: amandemen K-02 12 Okt 2026 di `gamapos-go-2/docs/constitution.md`
(satu jenis cetak v2 baru untuk surat jalan pesanan pelanggan, peran
`DELIVERY`). Kontrak = validator Go
`internal/platform/printagent/v2_delivery.go`; keempat contoh
`testdata/delivery_note*.sample.json` disalin apa adanya ke `fixtures/v2/`.
Tata letak mengikuti mockup yang disetujui pemilik 12 Okt 2026.

`delivery_order` v1 (bagian di atas, [DeliveryOrder.vb](../src/SpikeTransport/DeliveryOrder.vb))
**tidak berubah**: amplop schema 1 tetap dirutekan ke formatter v1, 82
kolom, 17 item. Jalur v2 terpisah total: `SelectV2Family("delivery_note")`
= `DELIVERY`; `/health` mengiklankan `delivery_note` di
`supportedPrintJobTypesV2`.

Sumber:

- [DeliveryNoteV2Parser.vb](../src/SpikeTransport/DeliveryNoteV2Parser.vb) —
  parser seketat validator Go (kunci asing/hilang/ganda, tipe, panjang,
  `copies` 1..5, `pickedUp` tanpa sopir/kendaraan). Cacat = `BAD_PAYLOAD`.
- [DeliveryNoteV2Layout.vb](../src/SpikeTransport/DeliveryNoteV2Layout.vb) —
  fungsi murni `BuildDeliveryNotePages` (satu salinan),
  `BuildDeliveryNotePrintSequence` (diulang `copies` kali) dan preflight
  `CheckDeliveryNotePages`. Tanpa PowerPacks/`TextWidth`; diuji di
  `ci/SchemaGateTests/DeliveryNoteTests.vb`.
- [DeliveryNoteV2Renderer.vb](../src/SpikeTransport/DeliveryNoteV2Renderer.vb) —
  renderer PowerPacks.

Kertas, font, dan mekanisme:

- Kertas continuous form **9,5 × 5,5 in**, area logis **80 kolom × 32
  baris** per halaman. Tanpa harga/uang (K-19) dan **tanpa kolom satuan**
  (satuan ada di nama barang, sama dengan nota).
- Courier New **12 pt Regular**, sama dengan v1 (sasaran 10 cpi; 80 kolom ×
  0,1 in = 8,0 in).
- Mekanisme kolom v1 dipertahankan: tiap baris teks dicetak apa adanya lewat
  `printer.Print(T(1), line)`; penempatan kolom = spasi di dalam baris
  (setara `TAB` v1, Courier monospace), **bukan** `CurrentX`/`TextWidth`.
- `EndDoc` setiap halaman seperti v1; seluruh dokumen diulang `copies` kali
  (salinan 1: hal. 1..n, salinan 2: hal. 1..n, ...).
- Font: objek `Font` **baru** tiap halaman seperti v1; tidak ada objek Font
  yang disimpan atau dipakai ulang (aturan kepemilikan Font PowerPacks).
- Preflight sebelum printer peran dipilih dan sebelum `Printer.Print`
  pertama: setiap halaman tepat 32 baris, setiap baris ≤ 80 karakter dan
  tanpa karakter kendali. Gagal = `PRINT_FAILED` tanpa kertas.

Susunan per halaman (kolom 1-based; blok kiri header maksimal 45 kolom,
blok kanan mulai kolom 47; semua baris dipotong ≤ 80):

| Baris | Isi |
|---|---|
| 1 | `store.name`; judul rata kanan berakhir kolom 80: `SURAT JALAN` / `SURAT JALAN RETUR` / `SURAT JALAN PENGGANTI`, + `  CETAK ULANG` bila `reprint` |
| 2–3 | `store.address` / `store.contact`; kolom 47 `No. DO   : ` / `Tanggal  : DD-MM-YYYY` |
| 4 | 80 × `-` |
| 5 | `Kepada  : ` + nama pelanggan (maks 35); kolom 47 `No. SO   : ` + `soNo` (+ ` R<revisi>` bila revisi ≠ 0) |
| 6–8 | alamat pelanggan dipecah per kata ke lebar 35, maks 3 baris (`Alamat  : ` lalu indentasi 10); kolom 47 baris 6–7: `Sopir    : ` dan `Kendaraan: ` (kosong → 21 × `_`), atau `Sopir    : DIAMBIL SENDIRI` dan `Kendaraan: -` bila `pickedUp` |
| 9 | `Penerima: ` + nama + dua spasi + kontak; keduanya kosong → 30 × `_` |
| 10 | `No. PO  : ` + `poNo` utuh (maks 50; kosong → `-`) |
| 11–13 | 80 × `=`, ` No     QTY  NAMA BARANG`, 80 × `-` |
| 14–23 | 10 barang: nomor urut rata kanan lebar 3, qty rata kanan lebar 7, nama mulai kolom 14; halaman terakhir diisi baris kosong |
| 24–25 | 80 × `-`, `Catatan : ` + catatan (kosong → `-`) |
| 26–31 | Pengirim / Sopir / Penerima, tiga baris kosong ruang tanda tangan, kurung tanda tangan, `Tgl:` |
| 32 | `Barang diterima dalam keadaan baik dan jumlah sesuai.` + `Halaman i / n` rata kanan kolom 80 |

Header (1–13) dan footer (24–32) diulang tiap halaman; n = ceil(barang/10),
maksimal 500 barang = 50 halaman per salinan.

Ralat susunan 17 Oktober 2026 (pemilik, sesudah cetak fisik pertama): No. PO
pindah dari blok kanan baris 6 ke baris 10 sendiri karena blok kanan hanya
muat 23 karakter (PO 50 karakter tercetak `PO/VJ2/2026-10/PABRIK-W`);
`DIAMBIL PELANGGAN` tanpa label di blok kanan terbaca sebagai lanjutan alamat,
diganti `Sopir    : DIAMBIL SENDIRI` + `Kendaraan: -`; baris kosong antara
Catatan dan Pengirim dihapus agar tetap 32 baris.

Aturan teks yang tidak tampak di mockup:

- Qty = `quantity100`/100, koma desimal tanpa nol di belakang dan tanpa
  pemisah ribuan (`79`, `2,5`, `0,25`). Angka **tidak pernah dipotong**:
  qty lebih dari 7 karakter menggeser nama barang ke kanan (lalu nama
  dipotong di kolom 80).
- Spasi/karakter kendali di dalam teks (tab, baris baru) menjadi satu spasi
  dan karakter format tak terlihat (mis. zero-width space) dibuang, agar
  jumlah baris tetap 32. Potongan kanan tidak memecah pasangan surrogate.
- Kata alamat lebih dari 35 karakter dipotong keras dan dilanjutkan di baris
  alamat berikutnya; sisa sesudah 3 baris dibuang.

Uji fisik LX-310 — 17 Oktober 2026 (PC uji pemilik: VM Windows 11 x64, driver
resmi `EPSON LX-310 ESC/P` port USB, agent kandidat dari cabang ini, contoh
`fixtures/v2/delivery_note*.sample.json`):

1. **Tinggi 32 baris bergantung setelan driver.** Dengan Print Quality bawaan
   driver, huruf dan jarak baris tercetak ±1,7× lebih tinggi (32 baris ≈
   10 in = dua lembar) sementara lebar tetap 10 cpi: PowerPacks memajukan
   baris menurut resolusi yang tidak persegi. Dengan **Print Quality
   120 x 144 dots per inch** (setelan toko sejak era VB.NET, tutorial
   pemilik "Installation guidelines") 32 baris muat satu lembar 5,5 in dan
   bentuk huruf normal. Setelan ini WAJIB di panduan pemasangan LX-310.
2. Lebar 80 kolom muat di kertas 9,5 in: judul `SURAT JALAN` berakhir di
   kolom 80 tanpa terpotong (pada setelan 120 x 144).
3. Form feed mengikuti form kustom 9,5 × 5,5 in yang dipasang di
   **Device Settings → Form To Tray Assignment → Tractor** dan dipilih di
   Printing preferences → Advanced → Paper Size. Contoh panjang (3 halaman ×
   3 salinan = 9 lembar) tidak bergeser dari lembar 1 sampai 9.
4. Cetakan pertama memperlihatkan PO 50 karakter terpotong dan
   `DIAMBIL PELANGGAN` menempel ke alamat → ralat susunan di atas. Cetak ulang
   contoh panjang dengan agent 9da84e4 (1 salinan, 3 lembar): PO 50 karakter
   utuh di baris 10, `Sopir    : DIAMBIL SENDIRI` / `Kendaraan: -`, tiap
   halaman satu lembar — diterima pemilik ("Sudah sesuai").

Setelan driver yang dipakai (Windows 11):

- `printui /s` → Forms → Create a new form → nama `SJ 9.5x5.5`, English,
  9.50 × 5.50 in, margin 0 → Save Form.
- Printer properties → Device Settings → Tractor = `SJ 9.5x5.5` (Manual Feed
  tetap A4).
- Printing preferences → Advanced → Paper Size `SJ 9.5x5.5`, Print Quality
  `120 x 144 dots per inch`, Print Speed High Speed.
- Periksa dari PowerShell: `System.Drawing.Printing.PrinterSettings`
  printer `EPSON LX-310` → `DefaultPageSettings.PaperSize` = 950 × 550.

`ci/V2PhysicalProbe` belum mendukung `delivery_note`; uji fisik memakai agent
kandidat (bukan rilis armada) dan contoh JSON lewat `POST /print`.

## 3. XPrinter — Label 4 × 3 cm

### Fungsi dan mekanisme

Label barang dan label invoice menggunakan area sekitar **40 × 30 mm**.

Sumber: [QrLabel.vb](../src/SpikeTransport/QrLabel.vb) (printer, ukuran
stiker, salinan, label invoice),
[QrLabelLayout.vb](../src/SpikeTransport/QrLabelLayout.vb) (gambar label
barang dan pembuat QR), dan
[QrLabelFormat.vb](../src/SpikeTransport/QrLabelFormat.vb) (angka letak label
barang dan format tanggal).

Berbeda dari dua printer sebelumnya:

- Menggunakan `PrintDocument` dan GDI.
- Teks digambar melalui `DrawString`.
- QR dibuat dengan ZXing, lalu digambar melalui `DrawImage`.
- Tidak menggunakan grid `TAB` 40/82 kolom.
- Printer ditentukan melalui peran `QRLABEL`, bukan hardcode merek.

### Pemilihan ukuran label

`SelectLabelStock` mencari ukuran sekitar 40 × 30 mm dari daftar kertas
driver, termasuk orientasi terbalik.

`PaperSize.Width/Height` memakai satuan **1/100 inci**, bukan milimeter.
Target kode sekitar 157 × 118, dengan toleransi ±8.

Jika stock tidak ditemukan atau pencarian gagal, kode mempertahankan kertas
default printer. Karena itu, pemasangan printer belum membuktikan stock label
yang benar sudah terpilih. Penerimaan orientasi terbalik juga bukan bukti
layout otomatis diputar atau sudah lulus secara fisik.

### Format label saat ini

| Label | Teks | QR dan salinan |
|---|---|---|
| Barang (sejak agen 1.7.0, P-1226) | Harga, Courier New 17 pt Bold, di atas QR; tanggal harga (artinya di bagian berikut), Courier New 12 pt Bold, `dd/MM/yyyy`, di bawah QR. Kode barang tidak dicetak sebagai teks | QR berisi kode barang (`itemId`); salinan dari payload dibatasi 1–20 |
| Barang (agen 1.6.0 ke bawah) | ID dan harga, Courier New 17 pt Bold, dua baris di atas QR | QR berisi ID; salinan dari payload dibatasi 1–20 |
| Invoice | Nomor invoice, Courier New 8 pt Bold | QR berisi nomor invoice; satu salinan per pemanggilan |

Label invoice tidak berubah: teks dimulai pada koordinat `x = 10`, `y = 3`,
posisi vertikal maju `fontSize + 5`, lalu QR. QR kedua label dibuat sebagai
bitmap 70 × 70 dengan margin encoder nol.

### Label barang sejak agen 1.7.0 (P-1226, 29 Desember 2026)

Perintah pemilik 29 Desember 2026 (register `gamapos-go-2` P-1226): «Sebelum
rilis agent, saya ingin anda skalian ubah dulu desain print label. Saat ini
kan urutannya: A. Kode barang B. Harga C. QR. Nah saya ingin ini di update
sbb: A. Harga B.QR C. Tanggal terakhir harga diubah. Notice disini kode barang
tidak dipakai lagi karena saya jujur merasa itu tidak berguna dan tanggal
terakhir jauh lebih berguna.»

Susunan dari atas ke bawah, satuan GDI perseratus inci, semuanya `x = 10`:

| Bagian | `y` | Bentuk | Isi |
|---|---|---|---|
| Harga | 3 | Courier New 17 pt Bold | `salesPrice` dengan format `###,###` (pemisah ribuan mengikuti setelan Windows; harga 0 = teks kosong, sama seperti label lama) |
| QR | 25 | bitmap 70 × 70, `DrawImage(qr, x, y)` tanpa ukuran | `itemId` |
| Tanggal | 95 | Courier New 12 pt Bold | `priceChangedOn` ditulis `dd/MM/yyyy` (mis. `29/12/2026`), tanpa kata pengantar |

- Harga menempati tempat baris pertama label lama; QR naik 22 satuan (dari
  `y = 47` ke `y = 25`), sehingga jarak harga ke QR sama dengan jarak baris
  harga ke QR pada label lama. Tanggal digambar sesudah QR.
- Tanggal datang dari isian opsional payload `priceChangedOn`: teks persis
  `yyyy-MM-dd`, tanpa jam. `schemaVersion` tetap 1.
- Tanpa isian itu, atau isinya bukan tanggal `yyyy-MM-dd` yang sah (kosong,
  bentuk lain, tanggal berjam, `2026-02-30`, angka, objek), label dicetak
  harga dan QR saja di tempat yang sama, dan cetak tidak gagal
  (`QrLabelFormat.FormatPriceChangeDate`, pembaca `OptionalTextConverter` di
  `Models.vb`). Tanggal berjam seperti `2026-12-29T00:00:00` ditebak
  Newtonsoft sebagai tanggal, bukan teks, jadi tidak tercetak: server wajib
  mengirim tanggal saja.
- Arti tanggal ditentukan server, bukan agen (register `gamapos-go-2`
  P-1226, putusan pemilik 29 Desember 2026): tanggal = yang TERBARU antara
  (a) hari terakhir harga jual barang itu berubah (naik maupun turun) dan
  (b) tanggal barang, yaitu hari barang dibuat, hari terakhir barang masuk
  sebagai baris beli di Barang In walau harga jualnya sama, atau hari
  terakhir barang disimpan lewat Ubah Harga massal walau yang berubah hanya
  modal (kolom `list_item.mod_date`; nilai penanda `1000-01-01` berarti
  kosong dan tidak dihitung). Gunanya: pemilik toko yang melihat label bisa
  menilai apakah harganya masih berlaku. Nama isian `priceChangedOn` tetap
  walau artinya lebih luas dari namanya.
- Agen tidak menyaring tanggal: tanggal `yyyy-MM-dd` yang sah apa pun
  dicetak, termasuk tanggal penanda (`0001-01-01` tercetak `01/01/0001`,
  `1970-01-01` tercetak `01/01/1970`). Memilih tanggal adalah tugas server:
  barang yang tidak punya tanggal (tidak pernah berubah harga jual DAN
  tanggal barangnya kosong) tidak dikirimi `priceChangedOn`.
- Tulisan tanggal tidak mengikuti setelan wilayah Windows (kalender dan
  pemisah tanggal dikunci di kode).
- Payload diubah menjadi tiga teks label di satu tempat,
  `QrLabelFormat.BuildItemLabelTexts` (harga, isi QR, tanggal); jalur cetak
  dan uji memanggil fungsi yang sama.
- Agen 1.6.0 ke bawah mengabaikan isian baru dan mencetak susunan lama.
  Selama armada belum seluruhnya 1.7.0, label dari PC yang berbeda bisa
  berbeda susunan.
- Tanpa teks kode barang, label yang QR-nya rusak tidak lagi memuat kode yang
  bisa dibaca mata. Itu pilihan pemilik dalam perintah di atas.

Hitungan letak (BUKAN ukuran kertas; angka huruf dihitung dari tabel huruf
Liberation Mono Bold di laptop Linux, yang lebar hurufnya dibuat sama dengan
Courier New, dan QR dihitung untuk bitmap 96 dpi):

| Bagian | Dari `y` | Sampai `y` | Catatan |
|---|---|---|---|
| Sel harga 17 pt | 3 | ±29,8 | garis dasar ±22,7 |
| Bitmap QR | 25 | ±97,9 | kotak hitam ±28,1 sampai ±93,8 untuk kode sampai 12 huruf |
| Sel tanggal 12 pt | 95 | ±113,9 | garis dasar ±108,9 |

Tinggi stiker ±118, jadi sisa di bawah sel tanggal ±4 satuan (±1 mm). Label
lama memakai tinggi sampai ±115,8 (kotak hitam QR terbawah). Lebar: tanggal
10 huruf berakhir ±113 dari 157; harga 9 huruf (`9,999,999`) ±141,5; harga
10 huruf ±155,6 (pas-pasan); harga 11 huruf keluar stiker — batas lebar harga
ini sama dengan label lama.

Angka di tabel ini belum diganti angka Windows. `ci/LabelLayoutNet48Tests`
mencetak angka terukurnya (baris `all ink … price … QR … date …`) saat
berjalan di Windows; sesudah run pertama, angka itu disalin ke tabel ini dan
kalimat "dihitung dari Liberation Mono" di atas dihapus.

Tanggal di `y = 95`, bukan `y = 98` seperti usul awal pemetaan. Di 98 sel
tanggal berakhir ±116,9 dari tinggi stiker ±118 (sisa ±1 satuan, ±0,3 mm); di
95 sel berakhir ±113,9 (sisa ±4 satuan, ±1 mm), jadi tepi bawah lebih
longgar. Harganya: jarak kosong antara kotak hitam QR terbawah (±93,8) dan
tinta tanggal (mulai ±96,8) tinggal ±3 satuan — kurang dari 1 mm, kira-kira
satu kotak QR — tepat di bawah pola sudut kiri-bawah QR. Aturan QR meminta
tepi kosong empat kotak di sekeliling QR. Uji bitmap membaca QR dari gambar
label utuh, tetapi penentunya pemindai toko pada bukti kertas: bila QR sulit
terbaca, `y` tanggal digeser turun (ruangnya ±4 satuan) atau huruf tanggal
dikecilkan, lalu dibuktikan kertas lagi.

Perilaku lama yang terbawa (bukan akibat P-1226; jarak harga ke QR sama
dengan label lama): bitmap QR mulai `y = 25` dan digambar sesudah harga,
sedangkan ekor koma pada harga turun sampai kira-kira `y = 26` sampai 27.
Pada Windows berpemisah ribuan koma (mis. `62,500`) tepi putih bitmap QR
menimpa ±1 sampai 2 satuan ekor koma itu; pada pemisah titik (Windows
berbahasa Indonesia) tidak terjadi. Uji bitmap tidak mengukurnya (tinta harga
diukur hanya di atas `y = 25`). Kini harga adalah baris utama label, jadi
"koma harga utuh" ikut diperiksa pada bukti kertas. Mengubahnya (harga
digambar sesudah QR) = perubahan letak: butuh ketok pemilik dan kertas lagi.

Ukuran QR di kertas mengikuti dpi bitmap QR (`DrawImage` tanpa ukuran): pada
96 dpi, 70 piksel = ±72,9 satuan. Bila Windows memberi dpi lain kepada
proses agen, ukuran QR ikut berubah; ini berlaku juga untuk label lama dan
label invoice.

**Bukti yang ada dan yang belum ada:**

- Ada (bukan kertas): `ci/LabelLayoutNet48Tests` menggambar label ke bitmap di
  .NET Framework 4.8 dengan fungsi yang sama dengan jalur cetak, lalu
  memeriksa semua tinta di dalam 157 × 118, tinta terbawah label bertanggal
  ≤ 113, label tanpa tanggal tidak bertinta dari `y = 95` ke bawah dan bagian
  atasnya sama persis, tinta QR mulai ±`y = 28`, harga `9,999,999` dan tanggal
  tidak melewati lebar stiker, huruf yang dipakai benar Courier New, dan QR
  terbaca kembali (kode 6 dan 12 huruf). "QR terbaca kembali" berarti: pada
  gambar 400 dpi QR harus ditemukan dan terbaca dari gambar label UTUH
  (gagal = merah); pada gambar 203 dpi hitam-putih, bila QR tidak ditemukan
  di label utuh, pembaca dicoba lagi pada daerah QR saja dan itu tercatat
  sebagai `WARNING` di keluaran uji — lulus dengan `WARNING` berarti isi QR
  benar, tetapi pencarian QR di label utuh pada ukuran itu tidak terbukti.
  Uji yang sama menggambar kedua fixture label barang dari payload-nya lewat
  `BuildItemLabelTexts` (langkah yang sama dengan jalur cetak) dan memeriksa
  isi QR = `itemId` serta gambarnya sama dengan harga, kode, dan tanggal yang
  digambar langsung; teks yang tertukar tempat membuatnya merah. Kanvas uji
  beresolusi 100 dpi (1 piksel halaman = perseratus inci) dan diperbesar
  dengan `ScaleTransform`; uji lebih dulu memeriksa kanvas itu sendiri
  (ukuran kotak hitam QR dan tinggi angka 17 pt). Gambarnya tersimpan sebagai
  berkas hasil run CI `item-label-preview`. Angka letak dan penyusunan teks
  dari payload dikunci `ci/SchemaGateTests/QrLabelFormatTests.vb`. Saat bagian
  ini ditulis (29 Desember 2026, laptop Linux) proyek uji bitmap itu baru
  dikompilasi, **belum pernah dijalankan**: ia hanya jalan di Windows. Run
  Windows pertamanya bisa merah tanpa ada cacat di kode cetak (batasnya
  dihitung dari huruf Liberation Mono, bukan Courier New; uji menuntut bitmap
  QR 96 dpi); hasil dan nomor run-nya dicatat di `release-journal.md` baris
  1.7.0.
- **BELUM ada: cetakan di printer label.** Tidak ada bukti kertas untuk
  susunan baru ini, dan dokumen ini juga tidak memuat bukti kertas untuk
  susunan lama. Yang belum terbukti: stiker 40 × 30 mm benar-benar terpilih
  di driver, tanggal tidak terpotong di tepi bawah (sisa ±1 mm), QR terbaca
  pemindai toko dengan tanggal ±1 kotak QR di bawahnya, koma harga utuh, dan
  huruf 12 pt terbaca mata. **Cetakan di printer label sasaran adalah gerbang
  sebelum PRE-RELEASE 1.7.0 dibuat** (ceklis `RELEASE.md` bagian "Sebelum
  `pack.ps1`"; agennya paket uji CI dari commit yang sama, bukan
  pre-release); uji bitmap dan build tidak menggantikannya. Bila tanggal
  terpotong, letaknya diubah lagi (mis. huruf tanggal 11 pt) dan dibuktikan
  kertas lagi; jarak QR ke tanggal hanya beberapa satuan, jadi menaikkan `y`
  tanggal hampir tidak punya ruang.

Angka koordinat GDI tersebut tidak boleh dibaca sebagai milimeter. Ukuran
bitmap bukan jaminan ukuran QR fisik 70 mm atau 70 unit kertas. Layout saat
ini bukan layout teks center; jangan menganggapnya otomatis ditengahkan pada
label.

Batas salinan label barang tidak boleh disalin sebagai aturan salinan nota.
Jika `QRLABEL` belum dipetakan, jalur lama memakai printer default Windows
dengan peringatan pada hasil; dokumentasi ini tidak mengubah fallback itu.

## 4. Aturan Bersama dan Perlindungan Baseline

1. **Pertahankan formatting v1 yang sudah bekerja** pada bagian yang tidak
   perlu berubah. Amplop v1 dan bentuk cetakan tetap mengikuti kontrak.
2. Pisahkan perubahan isi nota dari perubahan mekanisme penempatan.
3. Jangan menganggap `TAB` setara dengan `CurrentX` hasil `TextWidth` tanpa
   pembandingan fisik. Inspeksi DLL PowerPacks menunjukkan `TAB` membentuk
   teks dengan spasi, sedangkan `TextWidth` mengukur melalui GDI.
4. Jangan mengecilkan font atau mengganti driver hanya karena `ScaleWidth`
   bertentangan dengan hasil kertas.
5. PowerPacks membuang Font lama saat diganti; jangan memakai ulang objek
   tersebut. V2 menggunakan `SetV2ReceiptFont`.
6. Build, preflight, dan respons sukses bukan bukti hasil cetak sudah rapi.
7. Validasi memakai printer, stock, dan fixture yang sama; periksa posisi
   tengah, tepi kanan, wrapping, angka, footer, serta pagination.

Renderer yang dibahas menjalankan pekerjaan printer di thread STA. Pada
jalur bersama, batas tunggu adalah 30 detik; timeout bukan bukti pekerjaan
spooler sudah dibatalkan atau bahwa tidak ada kertas yang keluar.

Pada pengujian TM-U220IIB tanggal 2 Oktober 2026, 40 karakter 9 pt tercetak
utuh. Foto v2 berikutnya yang dikirim pemilik memperlihatkan nama Siti
bergeser ke kanan dari pusat “HORMAT KAMI”; alignment belum lulus. Header v2
juga memakai mekanisme posisi berbeda dari v1 dan belum boleh dinyatakan
setara berdasarkan rumus saja. Hasil ini tidak boleh dicatat sebagai masalah
desain v1. Pada 3 Oktober, pemilik menyatakan cetakan perbaikan `a4e560d`
sudah oke; penerimaan tersebut terbatas pada contoh penjualan tunai yang
dikirim, bukan seluruh variasi nama/cetak ulang/piutang/retur.

Bukti terperinci berada di
[print-layout-validation.md](print-layout-validation.md). Foto pelanggan dan
bukti privat tidak dimasukkan ke Git. Bukti pengujian satu printer tidak
otomatis berlaku untuk printer lain atau seluruh variasi payload.

### Cara menggunakan dokumen ini

1. Pilih bagian printer yang akan diubah; jangan memakai aturan printer lain.
2. Baca implementasi terbaru, bukan hanya komentar, ringkasan, atau dokumen.
3. Bedakan perilaku v1, contoh penempatan, dan tambahan v2.
4. Perbarui acuan ini bersama perubahan formatting yang sudah diizinkan,
   dengan sumber dan bukti baru; jangan mengganti catatan gagal dengan lulus
   berdasarkan asumsi.
