# GamaPOS untuk Windows: agen cetak + jendela kasir

Sejak 1.8.0 (belum dirilis) satu paket berisi DUA program: **Gama Print Agent** (program utama paket) dan **jendela
GamaPOS** (`GamaPOS.exe`, §Jendela GamaPOS). Judul paket GamaPOS; pengenal paket tetap `GamaPrintAgent`.

Gama Print Agent = program tray Windows (.NET Framework 4.8, VB.NET) di tiap PC kasir **GamaPOS** — server HTTP lokal di
`http://localhost:9111`. Web app mengirim *data terstruktur* nota (JSON), agent yang menata layout dan
mencetak ke printer Windows (dot matrix / thermal / label) dengan kode cetak VB.NET lama (PrintDocument /
PowerPacks) — "Opsi B". Tanpa dialog cetak browser.

> **Aturan & kontraknya diputuskan di repo utama `gamapos-go-2`** — repo ini hanya implementasi.
> Baca dulu [`CLAUDE.md`](CLAUDE.md) (7 aturan mutlak: amplop `/print` beku, TIDAK PERNAH uninstall/
> downgrade driver, perilaku cetak armada = ketok pemilik, versi satu sumber, tanpa PII).
> Kontrak: `gamapos-go-2/docs/reference/print-agent-contract.md` · papan kerja:
> `gamapos-go-2/docs/analysis/board-printer-onboarding.md` · register temuan `P-xxx`:
> `gamapos-go-2/docs/parity-bug-register.md`. Dokumen asal Juni 2026 (repo Laravel
> `docs/companion-print-agent/`) READ-ONLY dan tinggal sejarah.

## Status rilis

| Versi | Saluran | Keadaan |
|---|---|---|
| **1.4.0** (pre-release 11 Okt 2026; **rilis penuh 11 Okt 2026 08:06 WIB**) | rilis penuh — `releases/latest` | Putusan pemilik 11 Okt 2026 (mockup "Status Agen Cetak"): jendela **Status** berbahasa toko (printer per kegunaan, cetakan terakhir, pembaruan; rincian teknis lewat "Salin info untuk bantuan"; klik ganda ikon) — P-626. Salinan nota hasil konversi kasbon: DP 0 tanpa baris DP, DP positif `DP TUNAI/TRANSFER/EDC: nominal` (`depositSen` opsional, `/health` `supportedPrintFeaturesV2: ["sale_correction_deposit"]`) — P-625. Body JSON selalu dibaca UTF-8 (P-621). Amplop v1 tidak berubah. |
| **1.3.1** (pre-release 9 Okt 2026; **rilis penuh 9 Okt 2026 14:15 WIB**) | rilis penuh sebelumnya | Nota v2 ringkas (putusan pemilik 9 Okt 2026, P-604): baris barang penjualan dan retur v2 dicetak SATU baris bila muat — jumlah 1 = `1 NAMA … TOTAL`; selain itu kolom tetap v1 (` X ` kolom 23, harga rata kanan 32, total 40) atau satu baris rapat `NAMA X HARGA … TOTAL`; dua baris hanya bila tidak muat. `TOTAL NOTA` hanya dicetak bila berbeda dari `TOTAL BELANJA` (ada diskon/pembulatan). Satuan sudah dikosongkan server. Amplop v1 tidak berubah. |
| **1.3.0** (pre-release 9 Okt 2026; pilot PC Vin Jaya 9 Okt; **rilis penuh 9 Okt 2026 09:14 WIB**) | rilis penuh sebelumnya | D-024 putusan pemilik C: `/health` mengiklankan `supportedPrintSchemas:[1,2]` + tujuh jenis job v2 (nota tunai/kasbon/campuran, tiga bukti piutang, nota retur); `/print` merutekan schema 2 ke parser/renderer v2; amplop v1 tidak berubah. Perilaku cetak armada baru berubah saat server menyalakan `D024_NATIVE_CHECKOUT`. P-604 |
| **1.2.0** (pre-release 20 Sep 2026; **rilis penuh 20 Sep 2026 16:14 WIB**) | rilis penuh sebelumnya | residu PR-12: state `waiting_printer` (menunggu printer tercolok/online, WMI), auto-map peran dua tahap (`mapping: conflict` + `previousPrinter`, tidak menimpa), `POST /setup/cancel`, label QR tanpa peran QRLABEL → `warning: ROLE_UNMAPPED`; katalog `usbIds` |
| **1.1.0** (13 Sep 2026; promosi 15 Sep 2026 14:59 WIB) | rilis penuh sebelumnya | agent pembaca katalog resep dari server; PC uji pemilik lulus 13 Sep; pilot selesai 18 Sep (kedua toko 1.1.0, nota normal) |
| **1.0.2** (12 Jul 2026) | rilis lama | tetap tersedia di GitHub Releases |

Ceklis rilis: [`docs/RELEASE.md`](docs/RELEASE.md) · jurnal tiap rilis: [`docs/release-journal.md`](docs/release-journal.md).
Satu rilis penuh = SELURUH armada dalam ≤ 6 jam (+ saat PC dimulai ulang) tanpa jalan pulang otomatis —
karena itu pilot dulu lewat GitHub **pre-release** (armada dan `releases/latest` mengabaikannya).

Pengaman lokal D-024 DR-08/P-604 (belum dirilis): `POST /print` memeriksa
`schemaVersion` sebelum memilih formatter. Schema 2/future ditolak sebagai
`UNSUPPORTED_SCHEMA`; JSON duplikat/rusak ditolak sebagai `BAD_PAYLOAD`,
termasuk bila `jobType` sama dengan nota v1. `/health` tetap mengumumkan
`schemaVersion: 1`, `supportedPrintSchemas: [1]`, dan
`supportedPrintJobTypesV2: []`; tidak ada job v2 yang boleh dikirim.
Parser murni tiga nota penjualan schema 2 sudah ada dan diuji,
serta draf formatter terpisah sudah terhubung ke cabang dispatcher v2,
tetapi cabang itu **tidak terjangkau** selama konstanta kemampuan `/health`
masih schema 1; belum ada bukti cetak Windows/printer atau izin rilis.
Formatter memakai sen `Decimal`, baris pembulatan tersendiri, dan mengukur
lebar nama kasir serta item dengan `Printer.TextWidth` saat nanti dicetak.
Item dan footer dipreflight sebelum header dicetak; ini belum membuktikan
lebar sebenarnya atau keberhasilan driver. Uji murni
lintas platform:
`dotnet run --project ci/SchemaGateTests/SchemaGateTests.vbproj -c Release -- fixtures`
(11 kasus gerbang, 7 rute kemampuan, 18 fixture v1, varian/mutasi nota v2, baris jumlah untuk
tunai/diskon/pembulatan/EDC/campuran/DP, planner nama/item dan format uang).
Build Linux lulus;
smoke Windows dan printer fisik masih gerbang terpisah.
P-606: parser v2 juga menolak nama barang/kasir/pencetak ulang yang hanya
berisi spasi, kontrol, atau karakter format; nota tanpa identitas terlihat
tidak boleh lolos validasi meski string JSON-nya tidak kosong.
IC-15 / P-022 (papan gamapos-go-2 `board-number-space`, 1.5.1): kode pelanggan
(nota retur, koreksi pelanggan pada salinan nota jual) dan kode barang (nota
retur) diterima 1–12 huruf besar/angka — satu konstanta `CodeLength.vb`
(`MaxCodeLength = 12`, cermin `internal/platform/codelength` repo Go); dulu
1–6. Kode baru tumbuh sesudah `CS9999`/`VJ9999` menjadi `CS10000`/`VJ10000`;
kode lama tidak berubah. Nomor nota 9 digit (`yyMM` + 5 angka) sudah diterima
sejak 1.3.0 dan tetap dicetak mulai kolom 4. Susunan cetak tidak berubah.
DR-08: `copies` nota penjualan v2 sementara hanya `1`; salinan tambahan
memerlukan job cetak ulang teratribusi yang terpisah. Parser menolak `2`
baik pada nota asli maupun cetak ulang; formatter v1 tetap tidak berubah.
Draf renderer v2 kini merencanakan header toko, blok pelanggan, nomor/tanggal
nota, dan baris jumlah sebelum cetakan pertama. Layout v2 khusus menghindari
baris kosong tambahan pada panjang header tepat kelipatan lebar dan tulisan
"NO NAME" pada alamat/kontak kosong; helper v1 tidak diubah. Tes murni
bukan bukti font/driver/printer fisik Windows.

## Dua fungsi agent — jangan dicampur

| Fungsi | Printer apa pun? | Butuh "resep"? |
|---|---|---|
| **Mencetak** tanpa dialog browser (inti) | YA — merek/nama bebas, dipetakan per peran (`printers.json`) | tidak |
| Tombol **"Pasang Otomatis"** di web (bantu pasang driver + setelan) | hanya model yang punya resep | ya — sejak 1.1.0 resep = DATA katalog dari server (bukan kode); 1.0.2 hanya kenal `TM-U220` (tertanam) |

## Layout repo

```
src/SpikeTransport/      → seluruh kode agent (nama folder warisan spike Juni 2026; proyek SpikeTransport.vbproj)
  Program.vb             → HttpListener :9111 + router endpoint
  SchemaGate.vb, SaleV2Parser.vb → pagar schema v1 + parser nota v2 belum aktif
  SaleV2Receipt.vb, SaleV2Rows.vb, SaleV2Format.vb, ReceiptNameLayout.vb, SaleV2ItemLayout.vb → draf layout v2 belum aktif
  Printing.vb, *Receipt.vb, DeliveryOrder.vb, QrLabel.vb, AmountListSlip.vb → 14 jobType (layout nota)
  QrLabelFormat.vb, QrLabelLayout.vb → label QR barang (P-1226): angka letak + format tanggal (murni, teruji) dan gambar harga, QR, tanggal
  Printers.vb            → peta peran → printer Windows (printers.json), ganti default sesaat utk PowerPacks
  PrinterSetup.vb        → Pasang Otomatis: unduh paket golden (SHA-256), jalankan installer (apd | seagull)
  RecipeCatalog.vb       → katalog resep: benih → disk → server, verifikasi Ed25519, anti-rollback
  DeviceProbe.vb         → WMI: perangkat USB resep hadir? antrean online? (hanya alur Pasang Otomatis)
  Updater.vb, Tray.vb, AutoStart.vb, AppPaths.vb → auto-update Velopack, ikon tray, Run key HKCU, jalur data
  ConfigBackup.vb        → salinan printers.json di %APPDATA% + pemulihan saat menyala (DA-45; aturan murni + langkah berkas, teruji)
  UpdateGate.vb, InstallFolderProcesses.vb → syarat pasang pembaruan (fungsi murni, teruji) + daftar proses dari folder pemasangan
  WindowLaunchGate.vb, WindowLauncher.vb → kapan exe agen membuka jendela GamaPOS (fungsi murni, teruji) + menyalakan exe-nya (DA-11)
  SharedInstall.vb       → yang harus sama di kedua program: nama exe dan kunci agen, folder data jendela + penghapusannya saat dicopot
src/PosWindow/           → jendela GamaPOS (GamaPOS.exe, WebView2; lihat §Jendela GamaPOS)
  WindowRules.vb         → aturan jendela sebagai fungsi murni: alamat, tautan, menu klik kanan, izin, setelan uji (teruji tanpa jendela)
  AgentStarter.vb        → jendela dibuka selagi agen mati: agen dinyalakan sekali (DA-31)
  PosForm.vb, WindowContext.vb, Program.vb → jendela, lingkungan WebView2 bersama, satu proses jendela per pengguna
  RuntimeSetup.vb, ChoiceDialog.vb → komputer tanpa WebView2: pesan dua tombol + pemasang resmi Microsoft
fixtures/                → 18 sample JSON per jobType (uji Lapis 1 + smoke CI); fixtures/catalog/ = katalog uji v0 bertanda tangan
reference/               → PDF "kebenaran" hasil cetak app VB.NET lama (pembanding visual)
lib/                     → Microsoft.VisualBasic.PowerPacks.dll (di-vendor; bukan NuGet)
ci/smoke.ps1             → smoke di runner Windows (lihat §CI)
ci/SchemaGateTests/      → uji fungsi murni tanpa printer (schema, layout v2, jendela Status, syarat pasang pembaruan, salinan pemetaan printer) + daftar proses sungguhan di Windows
ci/UpdateGateNet48Tests/ → uji syarat pasang pembaruan yang sama (berkas dibagi) di .NET Framework 4.8, runtime agen; hanya di Windows
ci/LabelLayoutNet48Tests/ → uji tata letak label QR barang (P-1226): label digambar ke bitmap di .NET Framework 4.8; hanya di Windows; bukan bukti kertas
ci/install-vpk.ps1       → pasang CLI `vpk` pada versi paket NuGet Velopack di vbproj (satu tempat versi)
ci/test-package.ps1      → paket UJI tanpa rilis: tiga paket berversi pra-rilis lewat pack.ps1 (lihat §CI), isinya sama dengan paket rilis
ci/window-smoke.ps1      → smoke jendela (dan agen yang dinyalakannya) di runner Windows: WebView2 sungguhan, staging, tanpa masuk ke toko
docs/                    → RELEASE.md (ceklis), release-journal.md
pack.ps1                 → bangun installer + paket update (Velopack) berisi kedua program
printers.example.json    → contoh peta peran → printer
```

## Build & jalankan

- **Build** (lintas-platform berkat `Microsoft.NETFramework.ReferenceAssemblies`; exe tetap hanya jalan di Windows):

  ```sh
  dotnet build src/SpikeTransport/SpikeTransport.vbproj -c Release   # agen cetak
  dotnet build src/PosWindow/PosWindow.vbproj -c Release             # jendela GamaPOS
  ```

  Di Linux cukup .NET SDK 8 pengguna-lokal (`export PATH=$HOME/.dotnet:$PATH`). CI memakai SDK 8; VM pemilik SDK 9 — keduanya
  menghasilkan exe net48 yang sama.
- **Jalankan** (Windows): `src\SpikeTransport\bin\Release\net48\GamaPrintAgent.SpikeTransport.exe` — aplikasi tray (WinExe,
  tanpa jendela console; log ke berkas, lihat §Jalur data). Mutex tunggal: instance kedua langsung keluar.
- **"Access is denied"** saat start = HttpListener butuh URL ACL. Sekali saja sebagai Administrator:

  ```powershell
  netsh http add urlacl url=http://localhost:9111/ user=$env:USERNAME
  ```

### Uji cepat

```powershell
Invoke-RestMethod http://localhost:9111/health
Invoke-RestMethod -Uri http://localhost:9111/print -Method Post -ContentType application/json -InFile fixtures/cashier_receipt.sample.json
```

Dari browser (DevTools console) di mesin yang sama — `localhost` relatif ke tempat **browser** berjalan, jadi browser wajib
satu mesin dengan agent:

```js
fetch('http://localhost:9111/health').then(r => r.json()).then(console.log)
```

Body `/print` TIDAK disimpan kecuali debug di-opt-in (`GAMA_AGENT_DEBUG_JOBS=1` atau berkas `debug.flag` di folder data).

## Endpoints (v1.1.0 — kontrak: `gamapos-go-2/docs/reference/print-agent-contract.md`)

| Method  | Path                 | Balasan |
|---------|----------------------|---------|
| GET     | `/health`            | `{ ok, agentVersion, schemaVersion, mode, deviceId, osArch, catalogVersion, catalogSource, supportedPrintSchemas, supportedPrintJobTypesV2 }` — field cetak aditif build lokal masih `[1]`/`[]`; versi dibaca dari assembly (`<Version>` vbproj = satu sumber) |
| GET     | `/printers`          | `{ ok, installed[], roles{CASHIER,DELIVERY,QRLABEL,REPORT}, default }` |
| POST    | `/printers/config`   | simpan peta peran → `printers.json` |
| POST    | `/print`             | amplop job v1 (BEKU) → cetak ke printer peran. Label QR (`qr_item_label`/`qr_invoice`): balasan + `printer` yang dipakai; peran QRLABEL belum dipetakan → tetap dicetak ke default Windows + `warning:"ROLE_UNMAPPED"` & `message` (1.2.0). Label barang `qr_item_label` sejak 1.7.0 (P-1226, perintah pemilik 29 Des 2026): harga, QR berisi `itemId`, lalu tanggal harga; `itemId` tidak dicetak sebagai teks. Tanggal harga dipilih server: yang terbaru antara hari terakhir harga jual berubah dan tanggal barang (dibuat, terakhir masuk lewat Barang In, atau terakhir disimpan lewat Ubah Harga massal). Tanggal datang dari isian opsional payload `priceChangedOn` (teks persis `yyyy-MM-dd`, tanpa jam) dan dicetak `dd/MM/yyyy`; tanpa isian itu, atau isinya bukan tanggal `yyyy-MM-dd` yang sah, label dicetak harga dan QR saja dan cetak tidak gagal. Agen tidak menyaring tanggal; barang yang tidak punya tanggal (tidak pernah berubah harga jual DAN tanggal barangnya kosong) tidak dikirimi `priceChangedOn`. `schemaVersion` tetap 1; agen 1.6.0 ke bawah mengabaikan isian itu dan mencetak susunan lama (kode, harga, QR). Label faktur `qr_invoice` tidak berubah |
| POST    | `/print/test`        | tanpa body: halaman uji ke PDF; body `{printerRole}`: halaman uji ke printer PERAN (`{ok, printer, role}`; `ROLE_UNMAPPED` bila belum dipetakan) |
| GET     | `/recipes`           | model yang DIKENAL agent ini (dari katalog; resep `disabled` disembunyikan) — gerbang fakta tombol Pasang Otomatis (P-573) |
| POST    | `/setup/printer`     | `{model}` → mulai pemasangan (async); `UNSUPPORTED_MODEL` bila tak ada di katalog |
| GET     | `/setup/status`      | `{ ok, state, model, printer, role, message, error, waiting, mapping, previousPrinter, warning }` — `state` = `idle`\|`running`\|`waiting_printer`\|`done`\|`failed`; `error` = kode terstruktur saat `failed` (`DOWNLOAD_FAILED`, `HASH_MISMATCH`, `UAC_TIMEOUT`, `INSTALL_FAILED`, `INSTALL_START_FAILED`, `EXTRACT_FAILED`, `PACKAGE_INVALID`, `UNSUPPORTED_KIND`, `SETUP_FAILED`, `PRINTER_NOT_DETECTED`, `CANCELLED`); `waiting` = `WAITING_CABLE`\|`WAITING_ONLINE` saat `waiting_printer`; `mapping` = `applied`\|`conflict` (+`previousPrinter`) saat `done`; `warning` = `PRINTER_NOT_DETECTED` bila selesai tanpa printer terdeteksi (1.2.0) |
| POST    | `/setup/cancel`      | batalkan menunggu printer / pemasangan yang berjalan → `{ ok, state, cancelled }` (menunggu sebelum pemasangan → `idle`; saat pemasangan → `failed`/`CANCELLED`) (1.2.0) |
| POST    | `/catalog/refresh`   | segarkan katalog resep sekarang; body opsional `{url}` HANYA loopback (smoke CI) → `{ok, catalogVersion, source, error?}` |
| OPTIONS | *                    | CORS preflight (`Access-Control-Allow-Origin: *`) |

Endpoint lain boleh tumbuh ADITIF (web wajib tetap bekerja melawan 1.0.2); amplop `POST /print` + 14 jobType BEKU.
Setiap rilis yang mengubah endpoint menambah bagian §C di kontrak (repo Go) + `P-xxx` — commit di sini menyebut `P-xxx`.

### Katalog resep (1.1.0; keputusan K-5 papan printer)

Resep "Pasang Otomatis" = DATA dari server, bukan kode: `GET https://app.gamapos.id/print-agent/catalog.json`
(amplop `{alg:"ed25519", keyId, payload(base64), signature}`), diverifikasi dengan kunci publik yang tertanam
(`RecipeCatalog.vb` — WAJIB sama dengan `pubkey.go` server; kunci privat hanya di laptop pemilik) SEBELUM dipakai; versi
tidak boleh mundur; salinan terakhir-berhasil di `%LOCALAPPDATA%\GamaPrintAgent\catalog\`; benih bawaan = TM-U220
(resep 1.0.2). Paket golden (R2 `installers.gamapos.id`) diverifikasi SHA-256 (cache maupun unduhan; 3 percobaan) —
objek yang tidak cocok katalog TIDAK dijalankan (`HASH_MISMATCH`). Resep boleh membawa `usbIds` (hardware ID
USB, mis. `USB\VID_04B8&PID_0202`) — dipakai 1.2.0 untuk menunggu printer tercolok (`waiting_printer`):
`apd` menunggu SESUDAH driver terpasang (≤10 mnt, lewat = `done` + `warning`), `seagull` menunggu SEBELUM
unduh/UAC (DriverWizard `/autodetect` butuh printer). Antrean yang sudah ada tidak pernah menunggu. Disegarkan 15 dtk setelah start lalu tiap 6 jam
(bersama cek update). Override alamat: env `GAMA_AGENT_CATALOG_URL` — loopback saja. `fixtures/catalog/` = katalog uji
versi 0 bertanda tangan kunci nyata (sah / diubah / rusak) untuk smoke CI — jangan naikkan versinya (armada menyimpan ≥ 1).

## Jalur data di PC (bertahan lintas update — jangan simpan apa pun di folder exe)

Exe berjalan dari folder berversi Velopack (`%LOCALAPPDATA%\GamaPrintAgent\current\…`) yang DIGANTI tiap update.

| Jalur | Isi |
|---|---|
| `%LOCALAPPDATA%\GamaPrintAgent\printers.json` | peta peran → nama printer Windows (per PC; `GET /printers` menampilkan nama persis, `POST /printers/config` atau halaman Pengaturan → Printer di web menyimpannya). Peran tak dipetakan → printer default Windows. Contoh: `printers.example.json` |
| `…\GamaPrintAgent\logs\agent-YYYYMMDD.log` | log harian (14 hari), termasuk galat cetak |
| `…\GamaPrintAgent\logs\agent-launch-YYYYMMDD.log` | hanya ada bila ikon GamaPOS diklik selagi agen sudah hidup dan jendela **tidak bisa dinyalakan**: satu baris per kejadian (jam, jenis galat, kode; tanpa jalur berkas). Agen kedua tidak bisa menulis ke log harian, yang dipegang agen pertama. Ikut dibuang sesudah 14 hari |
| `…\GamaPrintAgent\setup\` · `…\catalog\` | cache paket golden · katalog terakhir-berhasil |
| `…\GamaPrintAgent\jobs\` · `debug.flag` · `default-printer-restore.txt` | body job (hanya saat debug) · sakelar debug · penanda pemulihan printer default |
| `%LOCALAPPDATA%\GamaPOS\window\` | data jendela GamaPOS (login, simpanan halaman; sejak 1.8.0). Di luar folder pemasangan, jadi tidak dikosongkan `Setup.exe`; dihapus kait copot agen saat aplikasi dicopot |
| `%APPDATA%\GamaPrintAgent\device-id` | GUID perangkat (dibuat sekali, dilaporkan `/health`; bertahan lintas uninstall) |
| `%APPDATA%\GamaPrintAgent\printers.backup.json` | SALINAN `printers.json` (sejak 1.6.0, DA-45): hanya nama printer per peran. Ditulis ulang tiap kali `printers.json` berhasil disimpan; dipakai memulihkan `printers.json` saat agen menyala (lihat di bawah) |

**`Setup.exe` di atas agen yang sudah terpasang mengosongkan `%LOCALAPPDATA%\GamaPrintAgent\`** (versi lebih lama, sama, atau
lebih baru; terbukti di mesin uji Windows 11 — P-1202 register `gamapos-go-2`, butir DA-45 papan `board-desktop-app`).
Folder `%APPDATA%\GamaPrintAgent\` tidak ikut dikosongkan, dan pembaruan otomatis lewat `Update.exe` tidak menghapus apa
pun. Sejak 1.6.0 pemetaan printer bertahan lewat salinannya; letak `printers.json` sendiri tidak berpindah:

- Tiap kali `printers.json` berhasil disimpan (`POST /printers/config`, auto-map Pasang Otomatis), salinan ditulis dengan
  isi yang sama. Salinan yang gagal ditulis tidak menggagalkan penyimpanan dan tidak mengubah balasan HTTP.
- Saat agen pertama menyala (`Printers.SyncConfigBackupAtStartup` di `Program.Main`: sesudah kait Velopack, sesudah kunci
  agen tunggal, sebelum pendengar `:9111`): `printers.json` tidak ada dan salinan layak dipakai → salinan menjadi
  `printers.json`; `printers.json` ada → isinya yang menang dan salinan disamakan; selain itu tidak berbuat apa-apa.
  "Layak dipakai" = terbaca oleh pembaca yang sama dengan `printers.json` (`ConfigBackup.ParseRoleMap`) dan memetakan
  paling sedikit satu peran. Keputusannya fungsi murni (`ConfigBackup.DecideStartupAction`), diuji di `ci/SchemaGateTests`.
- Semua penulisan atomik (berkas sementara di folder yang sama, lalu ganti). Kegagalan apa pun = satu baris log; agen
  tetap menyala.
- Jejak: baris `HH:mm:ss Config: …` di log agen (`dipulihkan dari salinan (N peran)`, `disamakan dengan printers.json`,
  `diperbarui`, `GAGAL …` dengan jenis + kode galat saja).
- Yang TIDAK disalin dan ikut hilang saat `Setup.exe` dijalankan di atas agen terpasang: `logs\`, `jobs\`, `setup\`,
  `catalog\` (agen kembali ke benih lalu menyegarkan dari server), `debug.flag`, dan penanda pemulihan printer default.
- `Setup.exe` 1.6.0 di atas agen **1.5.1 ke bawah** tidak bisa memulihkan bila komputer itu belum pernah menjalankan
  1.6.0 ke atas: agen lama tidak pernah menulis salinan. Agen yang naik ke 1.6.0 lewat pembaruan otomatis menulis
  salinannya saat pertama menyala. Bila komputer itu PERNAH menjalankan 1.6.0 ke atas (lalu diturunkan dengan `Setup.exe`
  1.5.1), salinan lama dari masa itu yang dipulihkan, bukan pemetaan yang dibuat selama 1.5.1; karena itu turun ke 1.5.1
  disertai menghapus `printers.backup.json`.
- Salinan dipulihkan apa adanya, tanpa dicocokkan dengan printer yang terpasang (`%APPDATA%` = folder Roaming). Salinan
  dari komputer lain atau dari printer yang sudah dilepas membuat cetak peran itu DITOLAK (`PRINTER_NOT_FOUND`; label QR:
  `Printer QRLABEL … tidak ditemukan`) sampai dipetakan ulang di Pengaturan → Printer — bukan jatuh ke printer default
  Windows seperti peran yang tidak dipetakan.
- `printers.json` yang ada tetapi tidak terbaca (0 byte, JSON rusak) tidak menimpa salinan: saat agen menyala salinan
  yang layak dipakai dipulihkan menjadi `printers.json` (rincian: `docs/RELEASE.md` §Hal yang diketahui).
- Mengosongkan pemetaan dengan sengaja = simpan semua peran kosong (`POST /printers/config`; salinan ikut kosong dan
  tidak dipulihkan). Menghapus `printers.json` dengan tangan saja tidak cukup: salinan memulihkannya saat agen menyala
  berikutnya; hapus kedua berkas. Salinan bertahan lintas uninstall, seperti `device-id`.

**Saat aplikasi dicopot** (sejak 1.8.0), kait copot Velopack di `Program.Main` (`OnBeforeUninstallFastCallback`) membuang
yang berada di luar folder pemasangan dan tidak boleh tertinggal: catatan nyala otomatis (`HKCU\…\Run`, nilai
`GamaPrintAgent`) dan folder data jendela. Proses WebView2 bisa masih memegang berkasnya sesaat, jadi penghapusan dicoba
ulang paling lama 20 detik. Kait itu tidak dipanggil saat `Setup.exe` dijalankan di atas pemasangan lama: di catatan Velopack
mesin uji (26 sampai 30 Des 2026) tiap pemasangan ulang hanya memuat `--veloapp-install`; `--veloapp-uninstall` hanya muncul
pada pencopotan.

Nota teks (PowerPacks) dicetak dengan mengganti printer default Windows **sesaat** lalu dikembalikan; label QR (PrintDocument)
langsung menyasar printer peran.

## Pembaruan diri (1.6.0 — papan `gamapos-go-2` `board-desktop-app`, DA-04 dan DA-08)

Saat memasang pembaruan, Velopack mematikan **semua** proses yang exe-nya berada di folder pemasangan
(`%LOCALAPPDATA%\GamaPrintAgent\`, termasuk `current\` dan `setup\`) lalu hanya menyalakan lagi program utama. Karena itu
mengunduh dan memasang dipisah:

- **Periksa + unduh** (`Updater.CheckAndStageAsync`): 15 dtk sesudah agen menyala, lalu tiap 6 jam. Paket hanya diunduh ke
  `…\GamaPrintAgent\packages\`; tidak ada pemasangan di langkah ini.
- **Pasang** hanya lewat satu pintu, `Updater.TryApplyWhenSafe`, yang ditanyakan saat agen pertama baru menyala dan tiap
  menit sesudahnya. Syaratnya satu fungsi murni, `UpdateGate.DecideUpdateApply`, diuji di `ci/SchemaGateTests` (.NET 8)
  dan `ci/UpdateGateNet48Tests` (.NET Framework 4.8, runtime agen). Pertanyaan saat menyala hanya bisa dibuat
  `UpdateApplyRequest.RunPrimaryStartup`, yang lebih dulu menyalakan jendela GamaPOS (bila keputusannya "buka") lalu
  membawa hasilnya ke pintu pasang; urutan itu diuji di kedua proyek uji yang sama dengan penyala jendela dan pintu
  pasang tiruan. Pembaruan terpasang hanya bila SEMUA baris ini benar:

  | Syarat | Dibaca dari |
  |---|---|
  | Ada paket terunduh yang lebih baru dari versi terpasang | Velopack `UpdateManager.UpdatePendingRestart` (isi folder `packages`), bukan ingatan program — paket yang terunduh sebelum agen dimatikan ikut terlihat |
  | Proses ini agen pertama | kunci agen tunggal di `Program.Main`; agen kedua tidak pernah memasang |
  | Saat baru menyala: bukan dinyalakan ulang oleh Velopack | kait `OnRestarted`. Velopack menyalakan ulang agen juga bila pemasangan gagal; tanpa syarat ini agen berputar |
  | Pemasangan versi itu belum gagal di proses ini | saat memasang, agen menitipkan versi yang dicoba ke Velopack sebagai argumen `--update-attempted=<versi>` (`restartArgs`); `Update.exe` meneruskannya ke agen yang dinyalakannya lagi, baik sesudah berhasil maupun sesudah gagal. Dinyalakan ulang oleh Velopack dengan versi terpasang yang bukan versi yang dicoba = pemasangan gagal (`UpdateGate.FailedApplyVersion`) — juga bila paketnya sudah dihapus Velopack sendiri (paket tidak terbuka atau gagal diekstrak). Tanpa titipan (dinyalakan ulang oleh agen 1.5.1 ke bawah): paket yang masih menunggu = gagal. Versi itu tidak diunduh dan tidak dipasang lagi selama proses ini hidup — tiap percobaan mematikan agen dan menampilkan jendela kemajuan Velopack. Dicoba lagi sesudah agen dinyalakan berikutnya (masuk Windows berikutnya); versi lain yang terunduh kemudian tidak ikut tertahan. Yang tidak tertutup: `docs/RELEASE.md` §Hal yang diketahui |
  | Sumber pembaruan masih menawarkan versi itu | pemeriksaan terakhir yang berhasil. Bila sumber tidak lagi menawarkan versi di atas versi terpasang (rilis ditarik), semua paket terunduh di atas versi terpasang dibuang dari `packages\`; bila sumber menawarkan versi X, paket terunduh yang versinya BUKAN X dibuang sebelum X diunduh (P-1217, sejak 1.8.0; `UpdateGate.IsWithdrawnPackage`); yang berkasnya tidak bisa dibuang ditahan selama proses ini hidup. Pemeriksaan yang gagal (tanpa jaringan) tidak membuang apa pun |
  | Tidak sedang memeriksa/mengunduh | bendera di `Updater` (unduhan juga menulis ulang `Update.exe`) |
  | Pasang Otomatis driver tidak berjalan | `PrinterSetup.IsRunning()` |
  | Agen menganggur 10 menit (tanpa cetak / Pasang Otomatis) | hanya pemeriksaan berkala; saat baru menyala tidak menunggu. Diukur dengan penghitung waktu tetap (`Stopwatch`), bukan jam dinding: mengubah jam Windows tidak mengubah hitungan. Komputer yang baru bangun dari tidur (detak pemeriksaan terlambat 3 menit atau lebih): detak itu tidak memasang, dan jarak detak itu dikurangkan dari lama menganggur (`UpdateGate.ShiftActivityTimestamp`) — waktu menyala sebelum tidur tetap terhitung, waktu tidur tidak. Tidur yang lebih pendek dari 3 menit tidak dikenali dan terhitung menganggur |
  | Saat baru menyala: jendela GamaPOS tidak baru dibuka pada nyala itu (DA-11, DA-31) | hasil menyalakan `GamaPOS.exe` (ikon diklik selagi agen mati), atau agen yang dinyalakan jendela (`--started-by-window`), dibawa `UpdateApplyRequest.RunPrimaryStartup` dari penyala jendela ke fakta `UpdateApplyFacts.WindowOpenedAtStartup`; `Program.Main` dan `Updater` tidak menulis tanda itu sendiri. Agen itu tidak memasang pada nyala tersebut, **apa pun isi daftar proses** — juga bila daftarnya tidak terbaca, yang saat baru menyala berarti "pasang" (baris terakhir tabel ini) dan dulu membuat Velopack menutup jendela yang baru dibuka. Daftar proses tidak dibaca dan agen tidak menunggu 3 detik sebelum siap cetak. Hanya berlaku saat baru menyala: sesudahnya pemeriksaan berkala memutuskan dari daftar proses (jendela ditutup + agen menganggur 10 menit = pasang), dan nyala tanpa jendela (nyala otomatis Windows `--autostart`) tetap memasang saat menyala. Paket tanpa `GamaPOS.exe`: jendela tidak pernah dinyalakan, tanda ini selalu "tidak", perilakunya sama persis dengan sebelumnya |
  | Tidak ada program LAIN yang hidup dari folder pemasangan | daftar proses Windows (`InstallFolderProcesses.ScanFolder`): jalur exe tiap proses dibandingkan dengan folder pemasangan; agen sendiri dikecualikan lewat nomor prosesnya; folder pemasangan diseragamkan dulu ke bentuk jalur daftar proses (`UpdateGate.AlignInstallFolder`) supaya agen selalu mengenali dirinya. Daftar hanya dibaca bila semua syarat lain sudah terpenuhi (`UpdateGate.NeedsProcessScan`), bukan tiap menit. Saat baru menyala diperiksa ulang paling lama 3 detik selama jawabannya masih "ada program lain" (`UpdateGate.ShouldRecheckAtStartup`): peluncur Velopack (ikon → `Update.exe start`) masih hidup sesaat. Bacaan ulang yang gagal sesudah program lain terlihat dihitung "masih menunggu", bukan "aman" (`UpdateGate.StartupRecheckDecision`) |
  | Daftar proses terbaca | pemeriksaan berkala: tidak terbaca (atau agen tidak mengenali dirinya di daftar) = tidak memasang. **Saat baru menyala** daftar yang tidak terbaca TIDAK menahan pemasangan selama tidak ada program lain yang terlihat — sama dengan agen 1.5.1 saat menyala — kecuali proses itu baru menyalakan jendela GamaPOS (baris di atas). Alasannya: pasang otomatis bawaan Velopack sudah dimatikan, jadi komputer yang daftar prosesnya selalu gagal dibaca akan berhenti memperbarui diri selamanya dan hanya tertolong `Setup.exe` |

- Pasang otomatis bawaan Velopack saat program dinyalakan **dimatikan** (`SetAutoApplyOnStartup(False)` di `Program.Main`).
  Bawaannya menyala dan berjalan sebelum pemeriksaan agen kedua, sehingga exe agen mana pun yang dinyalakan akan memasang.
  Jangan dicabut, dan jangan menambah panggilan `ApplyUpdatesAndRestart` / `WaitExitThenApplyUpdates` di tempat lain.
  Program kedua di paket (jendela GamaPOS) tidak memakai `VelopackApp`. Keduanya dijaga langkah CI
  "Satu pintu pasang pembaruan", yang memindai semua berkas `.vb` di bawah `src\`.
- Versi 1.1.0 sampai 1.5.1 memanggil `WaitExitThenApplyUpdates` langsung sesudah unduh. Menurut kode Velopack 1.2.0,
  `Update.exe` menunggu proses agen paling lama 60 detik lalu tetap memasang, jadi pembaruan terpasang kira-kira semenit
  sesudah terunduh, bukan sesudah 10 menit menganggur. Pengamatannya di mesin uji = butir DA-02 papan.
- **Rilis yang ditarik.** Sejak 1.6.0 jarak terunduh ke terpasang bisa berjam-jam. Menandai rilis pre-release lagi
  menahan komputer yang belum mengunduh, dan komputer yang sudah mengunduh membuang paketnya pada pemeriksaan berikutnya
  yang BERHASIL. Pemeriksaan berjalan tiap 6 jam; yang gagal (tanpa jaringan, GitHub menolak) tidak diulang lebih cepat,
  jadi tidak ada batas waktu yang pasti. Yang TIDAK tertahan: komputer yang agennya dinyalakan lagi sebelum pemeriksaan
  itu (memasang saat menyala), dan komputer yang sudah memasang. Yang dibuang hanya berkas paketnya: `Update.exe` di
  folder pemasangan sudah ditimpa dengan milik rilis itu saat paket terunduh dan tidak dikembalikan (tidak berdampak
  selama versi Velopack sama). Obat yang pasti tetap rilis bernomor lebih tinggi (`docs/RELEASE.md`).
- **Unduhan yang berhenti di tengah** (P-1209 register `gamapos-go-2`). Velopack 1.2.0 membaca isi paket tanpa batas
  waktu; sambungan yang putus diam-diam menahan unduhan dan kunci folder `packages` sampai agen dimatikan. Agen memberi
  Velopack pengunduhnya sendiri (`StallAwareDownloader`, turunan pengunduh Velopack; hanya cara isi berkas dibaca yang
  diganti): **lima menit tanpa satu byte pun** mengakhiri percobaan unduh itu. Velopack lalu mencoba sekali lagi
  (perilaku bawaannya untuk galat apa pun: alamat yang sama berhuruf kecil); bila itu juga berhenti atau gagal, log
  menulis `Update: unduhan <versi> berhenti: tidak ada data dari sumber pembaruan selama 5 menit (N byte diterima) —
  dicoba lagi pada pemeriksaan berikutnya`, kunci folder `packages` lepas, dan pemeriksaan berikutnya (6 jam, atau saat
  agen dinyalakan) mengunduh dari awal. Baris itu jadi muncul sekitar lima menit sesudah data terakhir bila percobaan
  kedua langsung gagal (alamat berhuruf kecil tidak dikenal sumber, jaringan mati), dan sekitar sepuluh menit bila
  percobaan kedua juga berhenti. Yang dihitung jeda tanpa data, bukan lama unduhan: sambungan lambat yang masih mengalir tidak pernah
  diputus (`DownloadGuard.CopyWithStallGuardAsync`). Cetak tidak tersentuh: semua ini berjalan di luar jalur cetak.
  Kedua sumber pembaruan di `Updater.ResolveSource` wajib diberi pengunduh ini (dijaga langkah CI "Pengunduh ber-batas
  jeda"); batas lima menitnya dikunci uji.
- **Berkas paket yang tidak terbaca** (P-1208). Velopack melewati unduhan bila berkas paket bernama sama sudah ada di
  `packages\`, tanpa memeriksa isinya, dan tidak melaporkan berkas yang tidak bisa dibuka. Berkas yang rusak karena
  listrik padam sesaat sesudah unduhan selesai (0 byte, terpotong, atau ujungnya berisi nol) dulu membuat versi itu
  tidak pernah terpasang. Sekarang, sebelum mengunduh, berkas versi yang ditawarkan yang sudah ada diperiksa
  (`DownloadGuard.ExistingPackageUsable`): dipakai bila Velopack membacanya sebagai versi itu; bila tidak, dibiarkan hanya
  bila ukuran dan sidiknya cocok dengan sumber pembaruan (SHA-256, atau SHA-1 bila SHA-256 tidak ada; berkasnya utuh dan
  Velopack sedang melaporkan paket lain yang lebih tinggi di folder itu). Selain itu dibuang dan langsung diunduh lagi, log `Update: paket <versi> yang sudah ada di komputer ini tidak terbaca — dibuang, diunduh
  lagi`. Sidik berkas yang TERBACA sengaja tidak dicocokkan: paket yang dirakit Velopack dari paket delta sah tetapi
  tidak sama byte demi byte dengan paket penuh di sumber. Paket terbaca yang isinya rusak (blok berisi nol di tengah)
  tetap ditangkap jalur "pemasangan gagal" di atas.
- Jejak: baris `HH:mm:ss Update: …` di `logs\agent-YYYYMMDD.log` (alasan belum memasang ditulis tiap kali alasannya
  berubah, hanya nama berkas exe; galat yang menetap ditulis sekali; galat ditulis sebagai jenis + kode, dan teksnya
  hanya bila tidak memuat jalur berkas — `UpdateGate.DescribeError`), dan catatan Velopack di
  `%LOCALAPPDATA%\velopack\velopack_GamaPrintAgent.log`.

**Alamat pembaruan uji** (DA-08 b): variabel lingkungan `GAMA_AGENT_UPDATE_URL` mengalihkan sumber pembaruan dari GitHub
Releases ke alamat itu (Velopack `SimpleWebSource`: `releases.win.json` + berkas `.nupkg` di alamat yang sama). Diterima
HANYA bila alamatnya `http`/`https` dengan host persis `localhost`, `127.0.0.1`, atau `[::1]` — pola yang sama dengan
`GAMA_AGENT_CATALOG_URL`. Diperiksa tiga lapis (`UpdateGate.ResolveUpdateUrlOverride`): teks mentahnya (tanpa `@`, tanpa
`\`, hanya huruf ASCII, berawalan skema + host persis), hasil pengurai alamat, dan bentuk baku yang diserahkan ke
Velopack. Bentuk lain dari alamat yang sama (`127.1`, `2130706433`, `[0:0:0:0:0:0:0:1]`, `localhost.`) ditolak. Nilai
yang ditolak diabaikan (sumber tetap GitHub Releases) dan dicatat di log tanpa menulis nilainya.
Dibaca sekali saat agen menyala. Cara pakai di mesin uji: sajikan isi folder paket uji (§CI) dengan server berkas statis
di komputer itu sendiri, isi variabelnya, lalu nyalakan ulang agen. Komputer toko tidak bisa diarahkan ke server lain
lewat variabel ini.

## Jendela GamaPOS (papan `gamapos-go-2` `board-desktop-app`; sejak 1.8.0, belum dirilis)

`src/PosWindow/` membangun `GamaPOS.exe`: program kecil .NET Framework 4.8 yang menampilkan `https://app.gamapos.id/`
lewat kontrol WebView2 resmi Microsoft (NuGet `Microsoft.Web.WebView2` 1.0.4402.50). Ia program kedua di paket yang sama
dengan agen; program utama paket tetap agen, dan jendela tidak memuat Velopack. Tidak ada logika bisnis di dalamnya.
Mesin uji memakai program yang sama persis, dialihkan ke staging lewat berkas setelan uji (di bawah).

| Hal | Yang dilakukan jendela | Tempatnya |
|---|---|---|
| Alamat | Halaman utama hanya `https` ke `gamapos.id`, subdomainnya, dan halaman bayar terdaftar (`*.midtrans.com`). Alamat web lain dibuka di browser biasa; skema lain ditolak. Bingkai di dalam halaman (Snap, halaman kode bank) tidak dibatasi | `WindowRules.ClassifyNavigation`; daftar halaman bayar satu tempat: `WindowRules.PaymentHostSuffixes` |
| Tautan tab baru | Ke halaman yang boleh tampil di jendela: jendela kedua dari lingkungan WebView2 yang sama (login sama). Ke luar: browser biasa. Tanpa tindakan pengguna: ditolak | `WindowRules.ClassifyNewWindow` |
| Tombol | Tombol bawaan browser mati (`AreBrowserAcceleratorKeysEnabled = False`); mode menu Windows dari F10/Alt ditolak di jendela | `PosForm.Configure`, `PosForm.WndProc` |
| Layar sentuh dan zoom | Usap kiri/kanan untuk mundur/maju di riwayat dimatikan (`IsSwipeNavigationEnabled = False`). Zoom dengan Ctrl+roda tetikus dan cubit masih bawaan WebView2 (menyala), sedangkan Ctrl+Plus/Minus ikut mati bersama tombol bawaan browser | `PosForm.Configure` |
| Izin ke agen cetak | Izin WebView2 `LoopbackNetwork` dijawab "boleh" hanya untuk `https://<host alamat awal>` (`app.gamapos.id`; di mesin uji host `start_url`); asal lain dan jenis izin lain tidak dijawab | `WindowRules.DecidePermission` |
| Login | Folder data `%LOCALAPPDATA%\GamaPOS\window\`: di luar `current\` (diganti tiap pembaruan) dan di luar folder pemasangan (dikosongkan `Setup.exe` di atas pemasangan lama), supaya login selamat dari keduanya. Saat aplikasi dicopot, kait copot agen menghapusnya, karena berisi sesi login | `SharedInstall.vb`, `WindowPaths.UserDataFolder`, kait di `Program.Main` agen |
| Layar penuh | Halaman meminta layar penuh: jendela tanpa bingkai menutupi seluruh layar, termasuk taskbar; halaman keluar darinya (Esc, tombol): letak, ukuran, dan keadaan diperbesar kembali seperti semula | `PosForm.SyncFullScreen` |
| Menu klik kanan | Hanya di kolom yang bisa diketik (potong, salin, tempel, pilih semua) dan di teks yang disorot (salin); di tempat lain tidak muncul apa pun | `WindowRules.KeepContextMenuItem`, `PosForm.OnContextMenuRequested` |
| Bahasa | Tampilan bawaan browser (kotak unduhan, dialog cetak, tombol pilih berkas, menu klik kanan) berbahasa Indonesia: `Language = "id"`. Ikut menentukan `Accept-Language` dan `navigator.language`; pengenal browser tidak berubah | `WindowRules.UiLanguage`, `WindowContext.CreateEnvironmentAsync` |
| Agen mati | Saat proses jendela menyala dan agen tidak hidup, agen dinyalakan dengan `--started-by-window`. Sekali saja, tanpa pengawasan: "Keluar" dari ikon dekat jam dihormati selama jendela yang sama terbuka. Agen tetap satu (kunci agen tunggal), dan agen yang dinyalakan jendela tidak memasang pembaruan pada nyala itu | `AgentStarter.vb`, `UpdateApplyRequest.RunPrimaryStartup` |
| Keamanan | Tanpa host object dan tanpa web message; alat pengembang, isi otomatis formulir, dan simpan sandi mati; tidak meminta hak admin | `PosForm.Configure`, `app.manifest`; dijaga langkah CI |
| Mesin browser mati | Proses halaman mati: muat ulang. Proses browser mati: komponen dibuat ulang. Lebih dari 3 kali dalam 60 detik: pengguna ditanya | `WindowRules.DecideRecovery` |
| Komponen gagal dibuat | Dicoba lagi sendiri tiga kali (jeda 1, 2, 4 detik), tiap kali dengan lingkungan WebView2 yang dibuat ulang, baru pengguna ditanya "Coba lagi" atau "Tutup"; sesudah jatah itu habis tiap kegagalan langsung ditanyakan. Jendela baru dianggap siap, dan jatahnya baru dipulihkan, sesudah halaman berhasil diminta (`Navigate`), jadi kegagalan di langkah itu ikut dicoba lagi dan ikut mengurangi jatah. Pesan "Coba lagi" tidak menumpuk: selagi satu tampil, kabar gagal berikutnya diabaikan. Asalnya run CI 51949717092: tepat sesudah pemasang resmi WebView2 selesai dengan kode 0, pembuatan komponen pertama gagal seketika (`0x80004004`). **Yang terkunci uji:** hitungan dan jeda coba-lagi, "siap dan jatah pulih hanya sesudah halaman berhasil diminta", dan "kegagalan mengurangi jatah sampai pengguna ditanya" = uji murni `ViewStartState` (`ci/SchemaGateTests`, `ci/UpdateGateNet48Tests`); jalannya di jendela sungguhan = `ci/window-smoke.ps1` langkah 8a dan 8b (kegagalan buatan sebelum lingkungan dibuat, `fail_view_starts`) dan 8c (kegagalan buatan di tempat `Navigate` sesudah komponen sungguhan jadi, `fail_navigations`: dicoba lagi, lingkungan dibuat ulang, halaman dimuat). **Yang tidak terkunci:** pesan "Coba lagi" yang tidak menumpuk (lihat daftar di bawah) | `WindowRules.StartRetryDelayMs`, `ViewStartState` (di `WindowRules.vb`), `PosForm.StartView`, `PosForm.AskRetry` |
| Menutup jendela | Jendela bertanya ke halaman (satu arah, `ExecuteScriptAsync`) apakah simpanan halaman punya kunci berawalan `gamapos:cashier-carts:` atau `gamapos:cashier-entries:`; bila ada, kasir ditanya dulu | `WindowRules.CartCheckScript`, `PosForm.ConfirmClose` |
| Komputer tanpa WebView2 | Diperiksa sebelum komponen dibuat; pesan dua tombol: pasang WebView2 (pemasang resmi Microsoft, tanpa hak admin) atau buka GamaPOS di browser. Pemasang dijalankan dengan `/silent /install`, satu-satunya baris perintah di dokumen Microsoft. Hasilnya satu fungsi murni (`WindowRules.DecideInstallOutcome`): di komputer yang sungguh tanpa WebView2, siap = WebView2 terbaca sesudah pemasang, apa pun kode keluarnya; bila keadaan itu hanya ditiru setelan uji (WebView2 selalu terbaca), siap = kode keluar 0. Pemasang yang belum selesai sesudah 15 menit dan WebView2 belum terbaca: pesan berganti menjadi "WebView2 masih dipasang…" dan tombol pasang **tidak** dinyalakan lagi, supaya pemasang kedua tidak berjalan bersamaan. "Tidak menyala" dan "belum selesai" adalah keadaan tersendiri (`InstallerRun`), bukan kode keluar: kode keluar pemasang sungguhan berapa pun (termasuk -1 dan -2) tidak bisa terbaca sebagai salah satunya. Catatan jendela memuat `pemasang WebView2 selesai, kode N`, `pemasang WebView2 tidak menyala`, atau `pemasang WebView2 masih berjalan sesudah batas tunggu` | `RuntimeSetup.vb`, `WindowRules.DecideInstallOutcome` |
| Pengenal browser | Pengenal bawaan WebView2 + ` GamaPOSDesktop/<versi>` | `WindowRules.BuildUserAgent` |
| Satu jendela | Satu proses jendela per pengguna; proses kedua hanya meminta jendela yang ada tampil ke depan. Bila jendela utama sudah ditutup dan yang tersisa jendela kedua, permintaan itu membuka jendela utama baru di alamat awal. Catatan jendela memuat hasilnya (`ikon diklik lagi: …; di depan: ya` atau `ditolak Windows`). Kunci "satu proses" dilepas begitu jendela terakhir tertutup, bukan saat proses berakhir, supaya ikon yang diklik selagi proses lama masih membereskan diri membuka jendela baru | `Program.vb` (`ReleaseInstanceLock`), `NativeMethods.vb`, `WindowContext.BringToFront`, `WindowContext.OnWindowClosed` |
| Pengenal taskbar | Proses jendela memasang AppUserModelID yang sama dengan pintasan paket (`velopack.GamaPrintAgent`, `shortcutAumid` di nuspec) sebelum ada jendela yang tampil, supaya tombol taskbar jendela menyatu dengan pintasan GamaPOS dan pin dari tombol itu menunjuk exe agen. Tiap nyala menulis satu baris catatan: `pengenal taskbar terpasang: velopack.GamaPrintAgent` hanya bila Windows melaporkan balik pengenal itu (dibaca sesudah dipasang), selain itu `pengenal taskbar tidak terpasang, kode …` | `WindowRules.TaskbarAppId`, `Program.vb`, `NativeMethods.ReadTaskbarAppId`; nilai di paket dijaga `ci/test-package.ps1`, baris catatannya dituntut `ci/window-smoke.ps1` (satu per nyala) |
| Pustaka pemuat WebView2 | Proyek dibangun AnyCPU dengan `PlatformTarget` tertulis, sehingga pemuat x86, x64, dan arm64 ikut di `runtimes\win-*\native\`. Jendela memuat pemuat dari jalur penuh di folder exe sebelum memakai WebView2; bila berkasnya tidak ada, jendela berhenti dengan pesan. Tanpa keduanya Windows mencari `WebView2Loader.dll` lewat PATH dan pustaka milik program lain bisa termuat (terjadi di run CI 51944435982) | `PosWindow.vbproj`, `RuntimeSetup.LoadOwnLoader`; dijaga `ci/window-smoke.ps1` |

Unduhan dan dialog cetak browser dibiarkan bawaan WebView2.
Versi jendela dibaca dari `<Version>` proyek agen (aturan mutlak 5); tidak ada angka versi kedua. Catatan jendela
(`logs\window-YYYYMMDD.log`) hanya berisi kejadian program dan jenis galat — tanpa alamat atau isi halaman. Halaman
pertama tiap jendela dicatat sekali: `halaman pertama dimuat (…); jendela aktif: ya/tidak` **hanya** bila navigasinya
berhasil ke halaman yang boleh tampil di jendela, atau `halaman pertama gagal dimuat (…): <jenis kegagalan WebView2>`
bila navigasinya selesai tanpa berhasil (tanpa jaringan, server tidak menjawab, dibatalkan). Hanya baris pertama itu
yang berarti halaman tampil (`WindowRules.DecideFirstPageNote`). Tiap lingkungan WebView2 yang dibuat juga dicatat
(`lingkungan WebView2 dibuat (ke-N di proses ini)`).

**Ikon membuka jendela (DA-11).** Ikon paket menunjuk exe agen. Exe agen yang dinyalakan tanpa argumen menyalakan
`GamaPOS.exe` dari foldernya sendiri — juga bila ia agen kedua, yang lalu keluar seperti biasa. Yang tidak membuka
jendela: nyala otomatis Windows (catatan `HKCU\…\Run` kini berakhiran `--autostart`), nyala ulang sesudah pembaruan
(kait `OnRestarted` Velopack atau argumen `--update-attempted=`), agen yang dinyalakan jendela (`--started-by-window`),
kait pasang/copot Velopack, dan argumen lain apa pun.
Nyala pertama sesudah installer (kait `OnFirstRun`) membuka jendela. Aturannya satu fungsi murni,
`WindowLaunchGate.DecideWindowLaunch`. **Tanpa `GamaPOS.exe` di folder exe agen (paket tanpa jendela) tidak ada yang
berubah**: jendela tidak dibuka dan catatan nyala otomatis ditulis tanpa tanda, persis seperti sebelumnya. Jendela
dinyalakan sebelum syarat pasang ditanyakan, dan agen yang berhasil menyalakannya tidak memasang pembaruan pada nyala
itu (§Pembaruan diri, baris "jendela GamaPOS tidak baru dibuka pada nyala itu"): paket yang sudah terunduh menunggu
sampai jendela ditutup dan agen menganggur 10 menit, atau sampai nyala tanpa jendela berikutnya (masuk Windows). Jendela
yang tidak bisa dinyalakan dicatat: oleh agen pertama di log harian (`Window: tidak bisa dinyalakan: …`), oleh agen
kedua — ikon diklik selagi agen sudah hidup — di `logs\agent-launch-YYYYMMDD.log`.

**Setelan uji** — berkas `%LOCALAPPDATA%\GamaPOS\window-test-settings.txt`, dibaca sekali saat jendela dinyalakan, satu
`nama=nilai` per baris (`#` = komentar). Letaknya di luar folder pemasangan, jadi bisa ditaruh **sebelum** `Setup.exe`
pertama dan selamat dari `Setup.exe` berikutnya: mesin uji tidak pernah membuka produksi. Tidak ikut terhapus saat
aplikasi dicopot. Selama berkas itu ada, judul jendela bertanda "uji" dan menyebut host halaman yang sedang tampil
(`Masuk — GamaPOS uji: staging.gamapos.id`). Di toko berkas itu tidak ada.

| Nama | Arti |
|---|---|
| `start_url=https://…` | Alamat awal, mis. `https://staging.gamapos.id/`. Diterima HANYA bila `https` ke `gamapos.id` atau subdomainnya (tanpa `@`, tanpa `\`, port bawaan). Selain itu diabaikan: jendela memakai alamat bawaan (produksi) dan judul memuat "(alamat uji ditolak)". Host alamat ini menjadi host utama (izin ke agen cetak) |
| `simulate_missing_webview2=1` | Meniru komputer tanpa WebView2: pesan dua tombol tampil walau WebView2 terpasang (DA-25) |
| `local_network_checks=1` | Menyalakan pemeriksaan jaringan lokal WebView2 (`--enable-features=msWebViewAllowLocalNetworkAccessChecks`), yang bawaannya masih mati, supaya jawaban izin jendela bisa diuji (DA-15) |
| `devtools=1` | Menyalakan alat pengembang dan membukanya di jendela utama, untuk memeriksa halaman saat uji |
| `fail_view_starts=N` | Menggagalkan dengan sengaja `N` pembuatan komponen WebView2 pertama di proses itu (1 sampai 10; nilai lain tidak berlaku), untuk membuktikan coba-lagi-sendiri dan pesan "Coba lagi": `2` = jendela terbuka sendiri sesudah dua percobaan ulang, `4` = pengguna ditanya. Kegagalannya terjadi **sebelum** lingkungan WebView2 diminta (tidak ada proses browser yang dibuat). Hanya dibaca dari berkas ini; tanpa berkas tidak ada kegagalan buatan |
| `fail_navigations=N` | Menggagalkan dengan sengaja `N` permintaan halaman pertama di proses itu (1 sampai 10), **sesudah** lingkungan dan komponen WebView2 sungguhan jadi — di tempat `Navigate`. Untuk membuktikan bahwa kegagalan di langkah itu ikut dicoba lagi sendiri dan bahwa percobaan ulang membuat lingkungan baru. Hanya dibaca dari berkas ini |

**Yang diketahui belum tertutup** (dicatat, belum dibetulkan):

- Pesan "GamaPOS butuh Microsoft Edge WebView2…" tidak dibawa ke depan saat ikon diklik lagi: permintaan "tampil ke
  depan" hanya didengarkan jendela GamaPOS, dan pesan itu tampil sebelum ada jendela. Proses kedua tetap keluar; pesan
  yang tertutup jendela lain harus dicari pengguna di taskbar.
- Navigasi halaman utama yang dibatalkan jendela (alamat di luar daftar) masih bisa mengirim satu permintaan `GET` ke
  alamat itu sebelum batal — dokumen Microsoft untuk `CoreWebView2NavigationStartingEventArgs.Cancel`: "For performance
  reasons, GET HTTP requests may happen". Halamannya tidak tampil.
- Bila proses browser utama WebView2 mati, jendela pulih sendiri dan kasir tetap masuk, tetapi troli kosong (terlihat di
  mesin uji 30 Des 2026; dibiarkan atas putusan pemilik 30 Des 2026). Bila hanya proses halaman yang mati, troli tetap.
- Yang belum terbukti berjalan (kodenya ada, belum ada uji yang memaksanya):
  - **Baru di 1.8.0.** Terbukti di mesin uji 30 Des 2026 (paket uji run 76): login dan pilihan printer selamat dari
    `Setup.exe` selagi jendela terbuka, kait copot selagi jendela terbuka, layar penuh, menu klik kanan, dan tombol pilih
    berkas berbahasa Indonesia; agen yang dinyalakan jendela terbukti di CI. Belum dilihat: kotak unduhan dan dialog cetak
    berbahasa Indonesia, dan ikon Desktop yang langsung hijau sesudah pembaruan (`ShellIcons.Refresh`).
  - **Pesan "Coba lagi" yang tidak menumpuk** (`PosForm.AskRetry`, penjaga `_askingRetry`): butuh dua kabar gagal
    selagi satu pesan tampil, yaitu kabar ganda `ProcessFailed` saat jatah pemulihan habis. Tidak ada cara memaksa
    kabar ganda itu di runner, dan kegagalan buatan tidak melewatinya. Membuang penjaganya tidak memerahkan uji mana pun.
  - **Kunci "satu proses jendela" yang dilepas lebih awal** (`Program.ReleaseInstanceLock`): proses kedua memutuskan
    dari "apakah kunci bernama itu masih ADA", jadi yang membuat ikon berikutnya membuka jendela baru adalah pegangan
    kunci yang ditutup (`Dispose`), bukan `ReleaseMutex`. Kunci baru dilepas sesudah komponen WebView2 dibuang, dan
    masih dipegang selama jendela menunggu jawaban halaman soal troli (paling lama 1,5 detik): ikon yang diklik pada
    saat-saat itu tetap berakhir sebagai "tampil ke depan" ke jendela yang sedang ditutup. Celahnya menyempit, tidak
    hilang, dan smoke selalu menunggu proses lama hilang sebelum menyalakan yang baru, jadi jalur ini tidak teruji.
  - **Komputer yang sungguh tanpa WebView2**: semua nyala di CI yang sampai ke pemasang memakai keadaan yang ditiru
    (`simulate_missing_webview2=1`), jadi nilai "tidak ditiru" tidak pernah melewati `RuntimeSetup` (aturannya sendiri,
    `WindowRules.DecideInstallOutcome`, teruji untuk kedua nilai). Belum terbukti: pemasangan dari keadaan kosong,
    pemasang yang berakhir dengan kode bukan nol padahal WebView2 terbaca, dan pemasang yang melewati 15 menit.
  - **Pemasang kedua selagi yang pertama masih berjalan**: tombol pasang hanya ditahan selama pesan itu terbuka. Pesan
    ditutup lalu ikon diklik lagi = pesan baru dengan tombol pasang menyala. Folder unduhan pemasang pertama juga
    tertinggal di `%TEMP%` (dicatat tanpa jalur).
  - `Navigate` yang gagal **sungguhan** sesudah komponen jadi: yang dibuktikan smoke langkah 8c adalah kegagalan buatan
    di tempat yang sama.
- **Pembaruan menunggu selama jendela terbuka.** Agen yang baru menyalakan jendela tidak memasang pada nyala itu, dan
  pemeriksaan berkala tidak memasang selagi `GamaPOS.exe` hidup (Velopack mematikan jendela saat memasang). Paket
  terunduh baru terpasang pada salah satu dari dua saat: (a) nyala tanpa jendela, yaitu nyala otomatis Windows saat
  masuk (`--autostart`); (b) detak pemeriksaan berkala (tiap menit) yang jatuh sesudah jendela ditutup, selagi agen
  masih hidup dan cetakan terakhir sudah lewat 10 menit. Toko yang jendelanya terbuka sepanjang hari dan mematikan
  komputer begitu jendela ditutup praktis hanya memperbarui diri lewat (a). Maka pembaruan **tidak pernah terpasang** —
  di komputer yang daftar prosesnya sehat sekalipun — bila salah satu ini berlaku:
  - nyala otomatis agen dimatikan pengguna di Task Manager → Startup (agen menulis ulang catatan nyala otomatisnya
    tiap menyala, tetapi tidak membatalkan sakelar Task Manager itu) dan agen selalu dinyalakan lewat ikon: tiap nyala
    membuka jendela, jadi (a) tidak pernah terjadi, dan yang tersisa hanya (b);
  - komputer tidak pernah dimatikan dan jendela tidak pernah ditutup (hanya ditidurkan): (a) dan (b) sama-sama tidak
    terjadi.

  Tandanya di log agen: `Update: … belum dipasang (Startup): WindowOpenedAtStartup` tiap kali agen menyala lewat ikon,
  lalu `… belum dipasang (Periodic): NotIdle` atau `OtherProcessRunning — GamaPOS.exe`, **tanpa** baris `daftar proses
  tidak terbaca`. Obatnya: tutup jendela dan biarkan komputer menyala 10 menit tanpa mencetak, atau jalankan
  `Setup.exe`. Di komputer yang daftar prosesnya selalu gagal dibaca, (b) juga tidak pernah terjadi (baris `daftar
  proses tidak terbaca` ikut muncul), jadi hanya (a) yang tersisa. Seberapa sering nyala otomatis dimatikan di toko
  belum diukur; ini akibat rancangan "jendela terbuka = jangan pasang", bukan cacat satu commit.

## CI

`.github/workflows/ci.yml` (windows-latest, tiap push/PR): grep larangan uninstall driver (aturan mutlak 2) dan satu pintu
pasang pembaruan → `dotnet build` Release → `ci/SchemaGateTests` (.NET 8) → `ci/UpdateGateNet48Tests` (syarat pasang
pembaruan dan aturan jendela di .NET Framework 4.8, runtime agen). Sambungan "agen yang baru menyalakan jendela tidak
memasang pada nyala itu" (DA-11) diuji di kedua proyek itu sebagai fungsi biasa (`UpdateApplyRequest.RunPrimaryStartup`
dengan penyala jendela dan pintu pasang tiruan: jendela hanya dinyalakan bila keputusannya "buka", sebelum pintu pasang
ditanya, dan hasilnya sampai ke fakta syarat pasang). Yang tersisa sebagai pencocokan teks hanya kedua ujung sambungan
itu, yang tidak terjangkau uji di CI (agen di CI tidak dipasang lewat Velopack, dan `Updater.vb` tidak bisa dibangun
tanpanya): `Program.Main` memanggil fungsi itu tepat sekali dengan penyala jendela dan pintu pasang sungguhan, dan
`Updater` membuat fakta syarat pasang dari permintaannya (`NewFacts`) tanpa menulis pemicu atau tanda jendela sendiri.
Bukti berjalannya di mesin uji (DA-21). → `ci/LabelLayoutNet48Tests` (P-1226: label QR barang digambar ke bitmap
di .NET Framework 4.8 dengan fungsi yang sama dengan jalur cetak; memeriksa tinta di dalam stiker 157 × 118, baris tanggal
ada dan tidak ada, QR terbaca dari gambar label utuh pada 400 dpi (pada 203 dpi boleh hanya dari daerah QR, tercatat
`WARNING`), label dari payload kedua fixture; gambarnya disimpan sebagai berkas hasil run `item-label-preview`; bukan
bukti kertas) →
`ci/smoke.ps1`: jalankan exe sebagai proses latar, tunggu `:9111`, periksa bentuk `/health` (versi = `<Version>`),
`/printers`, `/setup/status`, `/print/test`, katalog uji (sah/diubah/rusak), lalu putar 18 fixture ke `POST /print` dengan
`printers.json` yang memetakan semua peran ke printer virtual "Generic / Text Only" berport berkas (tanpa dialog); 1.2.0
menambah: `waiting_printer`/`WAITING_CABLE` + `/setup/cancel` (resep uji `TEST-LABEL`), auto-map dua tahap conflict/applied
(`TEST-EXISTING` = antrean printer virtual), label QR tanpa QRLABEL → `warning`; 1.6.0 menambah (DA-45): salinan di
`%APPDATA%` harus BERUBAH tiap pemetaan disimpan — langkah 15: simpan tanpa REPORT → salinan kehilangan REPORT, auto-map →
REPORT ada lagi di salinan; langkah 17: simpan tanpa QRLABEL → salinan kehilangan QRLABEL, simpan empat peran → ada lagi
(salinan sudah memuat keempat peran sejak agen menyala, jadi "ada" saja bukan bukti) — lalu agen dimatikan,
`printers.json` dihapus, agen dinyalakan lagi → keempat peran pulih dan log memuat baris `Config: … dipulihkan dari
salinan`. Itu meniru folder data yang dikosongkan, bukan `Setup.exe` sungguhan (bukti mesin uji: `docs/RELEASE.md`).
**Merah = tidak boleh dirilis.**

**Paket uji tanpa rilis** (job `test-package`, DA-09 papan `board-desktop-app`): tiap PR dari cabang repo ini menjalankan
`ci/test-package.ps1`, yang memanggil `pack.ps1` yang sama dengan alur rilis, memeriksa isi paketnya (kedua program,
judul `GamaPOS`, pengenal `GamaPrintAgent`, program utama agen, prasyarat `.NET Framework 4.8` saja), dan menyimpan hasilnya sebagai **berkas
hasil run** — bukan rilis, pre-release, atau tag (job itu tidak punya izin menulis ke repo). Tiga paket dari cabang yang
sama. Isi programnya sama (kode cabang; `/health` melaporkan `<Version>` vbproj); yang berbeda **versi paket**, yaitu yang
dibandingkan Velopack. `N` = nomor run CI.

| Berkas hasil run | Versi paket | Kegunaan |
|---|---|---|
| `test-package-X.Y.Z-test.N.1` (`Releases\`) | `X.Y.Z-test.N.1` | pasang baru (`Setup.exe`), atau paket penuh `.nupkg` untuk ditaruh di `packages\` agen lama |
| `test-package-next-X.Y.Z-test.N.2` (`Releases-next\`) | `X.Y.Z-test.N.2` | sumber pembaruan uji lewat `GAMA_AGENT_UPDATE_URL`: "dari versi baru ke versi berikutnya" tanpa promosi |
| `test-package-github-path-0.0.1-test.N.0` (`Releases-github-path\`) | `0.0.1-test.N.0` | jalur yang dipakai toko, tanpa rilis apa pun: dipasang TANPA variabel, agen berkode baru memeriksa GitHub Releases, mengunduh rilis penuh terbaru, dan memasangnya lewat pintu pasang baru. Sesudahnya komputer itu berisi rilis resmi terbaru |

Versi paket uji berakhiran pra-rilis dengan sengaja: menurut aturan SemVer `X.Y.Z-test.N.M` lebih **rendah** dari `X.Y.Z`,
jadi komputer yang pernah dipasangi paket uji tidak tertahan di kode cabang — rilis `X.Y.Z` sungguhan menggantikannya
dengan sendirinya — dan paket dari run yang lebih baru lebih tinggi dari paket run sebelumnya. Karena isi programnya
sama, `/health` tidak membedakan ketiganya; bukti bahwa pembaruan terpasang dibaca dari `velopack_GamaPrintAgent.log`
dan log agen.

**Jendela di CI**: job `build-smoke` memeriksa alamat awal jendela (`https://app.gamapos.id/`) dan bahwa jendela tidak
memakai jalur halaman ke program; membangun proyeknya; dan menjalankan uji aturan jendela serta keputusan "buka jendela"
di .NET 8 dan .NET Framework 4.8. Job `window-smoke` (`ci/window-smoke.ps1`) menyalakan `GamaPOS.exe` sungguhan di desktop
runner, dialihkan ke staging lewat setelan uji: jendela terbuka dengan WebView2, folder datanya di
`%LOCALAPPDATA%\GamaPOS\window\`, proses kedua keluar, jendela pulih sesudah proses WebView2 dimatikan paksa, pesan "tanpa
WebView2" tampil dengan dua tombolnya, dan alamat uji di luar `gamapos.id` ditolak. Kedua program lalu ditaruh di satu
folder: jendela menyalakan agen yang mati (tepat satu), agen yang diakhiri tidak dinyalakan lagi oleh jendela yang sama,
dan kait copot agen (`--veloapp-uninstall`), dijalankan tepat sesudah jendela dimatikan paksa, membuang catatan nyala
otomatis serta folder data jendela. Komponen WebView2
digagalkan dengan sengaja (`fail_view_starts`): dua kali = jendela mencoba lagi sendiri dan terbuka tanpa tindakan
pengguna; empat kali = pesan "Coba lagi / Tutup" tampil dan "Coba lagi" membuka halamannya. Permintaan halaman digagalkan
sekali sesudah komponen sungguhan jadi (`fail_navigations`): jendela mencoba lagi sendiri, lingkungan WebView2 dibuat
ulang, dan halamannya dimuat. "Halaman
dimuat" di langkah-langkah itu berarti baris `halaman pertama dimuat` di catatan jendela, yang hanya ditulis untuk
navigasi yang berhasil; halaman galat WebView2 tidak dihitung. **Akibatnya job ini merah bila `staging.gamapos.id`
tidak bisa dibuka dari runner** — disengaja: tanpa itu "halaman dimuat" bukan bukti. Tombol "Pasang WebView2" ditekan lewat kode produk: pemasang resmi terunduh, tanda
tangannya lolos, dan ia dijalankan dengan `/silent /install`; kode keluarnya dicetak. Runner sudah punya WebView2, jadi
pemasangan dari keadaan kosong tidak terbukti di CI; bila pemasang di runner berakhir dengan kode bukan nol atau belum
selesai dalam 7 menit, run tetap hijau tetapi keluarannya ditutup dengan daftar "tidak terbukti di run ini". Di akhir,
baris `pengenal taskbar terpasang` dituntut ada satu per nyala jendela (delapan nyala). Halaman yang dibuka hanya halaman masuk staging;
tombol kasir, login, cetak, layar penuh, menu klik kanan, ikon, `Setup.exe`, dan pembaruan dibuktikan di mesin uji, bukan di CI.

Ambil dengan `gh run download <id-run> -n <nama berkas hasil run>`, **hanya dari run milik cabang repo ini** (job ini
tidak berjalan untuk PR dari fork; installer dari run lain bukan installer resmi). Versi persis: Actions → **ci** → Run
workflow dengan `test_version=X.Y.Z` (satu paket, versi assembly dicap), atau di Windows
`.\ci\test-package.ps1 -Version X.Y.Z`. Versi polos seperti itu TIDAK tergantikan oleh rilis bernomor sama: komputer
yang memasangnya wajib dikembalikan ke simpanan bersih sebelum dipakai membuktikan rilis. Paket uji tidak pernah diunggah
sebagai rilis: versi percobaan tidak tercatat di jurnal rilis.

## Rilis (pemilik memutuskan; sejak 1.3.0 dibangun otomatis)

Sejak 1.3.0 (9 Okt 2026): Actions → **release** → Run workflow `version=X.Y.Z` menjalankan `pack.ps1` di runner Windows x64
dan membuat GitHub **pre-release** berisi seluruh `Releases\`. Paket penuh saja (tanpa delta). Langkah manual di bawah tetap
berlaku sebagai cadangan.

1. Naikkan `<Version>` di `src/SpikeTransport/SpikeTransport.vbproj`; CI hijau; ceklis `docs/RELEASE.md`.
2. `.\ci\install-vpk.ps1` (sekali; memasang CLI `vpk` pada versi paket NuGet Velopack di vbproj — satu tempat versi, dipakai
   juga oleh workflow release dan ci), lalu dari root repo: `.\pack.ps1 -Version X.Y.Z` → folder `Releases\`
   (`GamaPrintAgent-win-Setup.exe`, paket `.nupkg`, `RELEASES`, `releases.win.json`, `assets.win.json`; `publish/` dan
   `Releases/` gitignored).
3. GitHub Release `vX.Y.Z` sebagai **PRE-RELEASE** dengan semua aset → PC uji pemilik → pilot Vin Jaya (PR-13) → promosi =
   hapus centang pre-release (bit identik, tanpa rebuild). Web menaut `releases/latest/download/GamaPrintAgent-win-Setup.exe`;
   agent mengunduh pembaruan dari `releases/latest` (Velopack, `GithubSource`) tiap 6 jam dan memasangnya saat aman
   (§Pembaruan diri).
4. Catat di `docs/release-journal.md` (siapa, kapan, versi, commit, isi, hasil pilot, promosi).

Installer belum bertanda tangan penerbit (SmartScreen "Unknown publisher" — T-5 papan printer): toko dipandu bergambar
"More info → Run anyway" di halaman Siapkan Printer. Rantai kepercayaan lengkap (akun GitHub, kunci katalog, R2):
`gamapos-go-2/docs/analysis/server-inventory.md` §Jalur eksekusi kode di PC toko.
