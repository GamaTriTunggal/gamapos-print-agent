' Syarat pasang pembaruan + pemeriksa alamat pembaruan uji (papan gamapos-go-2
' `board-desktop-app`, butir DA-04 dan DA-08).
'
' Mengapa ada: saat memasang, Velopack mematikan SEMUA proses yang exe-nya berada di
' folder pemasangan lalu hanya menyalakan lagi program utama. Maka pembaruan hanya boleh
' dipasang saat tidak ada yang terganggu. Keputusan itu SATU fungsi, dipakai di dua
' tempat (agen pertama baru menyala, dan pemeriksaan tiap menit). Sejak DA-11 termasuk di
' dalamnya: agen yang baru menyalakan jendela GamaPOS tidak memasang pada nyala itu.
'
' Modul ini MURNI: tanpa pembaruan Velopack (yang dipakai dari pustakanya hanya pembanding nomor
' versi, SemanticVersion), tanpa daftar proses Windows, tanpa jam, tanpa berkas.
' Faktanya dikumpulkan Updater.vb / InstallFolderProcesses.vb; di sini hanya keputusan,
' supaya teruji di ci/SchemaGateTests (.NET 8) dan ci/UpdateGateNet48Tests (.NET Framework
' 4.8, runtime agen) — berbagi berkas, pola StatusModel.vb.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports Velopack

' Kapan syarat pasang ditanyakan.
Friend Enum UpdateApplyTrigger
    Startup     ' agen pertama baru menyala: belum melayani apa pun, tidak perlu menunggu menganggur
    Periodic    ' pemeriksaan tiap menit selama agen hidup
End Enum

' Jawaban syarat pasang. Selain Apply = TIDAK memasang, dengan alasannya (untuk log).
Friend Enum UpdateApplyDecision
    Apply
    NotPrimaryInstance      ' agen kedua tidak pernah memasang
    NoPendingUpdate         ' Velopack tidak melihat paket terunduh yang lebih baru
    RestartedByUpdater      ' baru saja dinyalakan Velopack sesudah (mencoba) memasang: jangan berputar
    LastApplyFailed         ' percobaan memasang versi ini GAGAL: tidak diunduh/dipasang lagi sampai agen dinyalakan berikutnya
    WithdrawnBySource       ' sumber pembaruan tidak lagi menawarkan versi ini (rilis ditarik) dan paketnya belum terbuang
    DownloadInProgress      ' unduhan/pembaruan Update.exe sedang berjalan
    SetupRunning            ' Pasang otomatis driver sedang berjalan
    NotIdle                 ' agen belum menganggur selama RequiredIdle
    WindowOpenedAtStartup   ' baru menyala DAN jendela GamaPOS baru dibuka pada nyala ini: tidak memasang
    ProcessScanFailed       ' pemeriksaan berkala: daftar proses tidak terbaca, tidak tahu = tidak memasang
    OtherProcessRunning     ' ada program LAIN yang hidup dari folder pemasangan
End Enum

Friend NotInheritable Class UpdateApplyFacts
    Friend Property Trigger As UpdateApplyTrigger
    Friend Property IsPrimaryInstance As Boolean
    Friend Property HasPendingUpdate As Boolean
    Friend Property RestartedByUpdater As Boolean
    ' Versi yang sedang menunggu = versi yang percobaan pasangnya gagal (lihat FailedApplyVersion).
    Friend Property LastApplyFailed As Boolean
    ' Versi yang sedang menunggu = versi yang tidak lagi ditawarkan sumber pembaruan.
    Friend Property WithdrawnBySource As Boolean
    Friend Property DownloadInProgress As Boolean
    Friend Property SetupRunning As Boolean
    Friend Property IdleTime As TimeSpan
    ' Jendela GamaPOS baru dibuka pada nyala ini: dinyalakan proses ini (ikon diklik selagi agen mati,
    ' DA-11), atau jendelalah yang menyalakan proses ini (DA-31). Tanpa exe jendela di paket selalu False.
    Friend Property WindowOpenedAtStartup As Boolean
    Friend Property ProcessScanOk As Boolean
    Friend Property OtherProcessCount As Integer

    ' Salinan dengan fakta daftar proses yang lain; fakta selebihnya sama.
    Friend Function WithScan(scanOk As Boolean, otherCount As Integer) As UpdateApplyFacts
        Dim copy As UpdateApplyFacts = DirectCast(MemberwiseClone(), UpdateApplyFacts)
        copy.ProcessScanOk = scanOk
        copy.OtherProcessCount = otherCount
        Return copy
    End Function
End Class

' Satu pertanyaan "boleh memasang sekarang?" kepada pintu pasang (Updater.TryApplyWhenSafe): kapan
' ditanyakan, dan — untuk nyala agen pertama — apakah proses ini baru saja menyalakan jendela GamaPOS.
'
' DA-11: agen yang baru menyalakan jendela tidak memasang pada nyala itu. Supaya sambungan "jendela
' dinyalakan → fakta syarat pasang" tidak bergantung pada urutan baris di Program.Main, permintaan
' saat menyala HANYA bisa dibuat RunPrimaryStartup (pembuatnya Private): fungsi itu yang menyalakan
' jendela lebih dulu, mencatat hasilnya, baru bertanya ke pintu pasang. Pintu pasang membuat faktanya
' lewat NewFacts, jadi pemicu dan tanda jendela tidak pernah ditulis di luar berkas ini. Urutan dan
' keempat keputusannya diuji dengan I/O tiruan (UpdateGateTests.CheckPrimaryStartupSequence).
Friend NotInheritable Class UpdateApplyRequest
    Private ReadOnly _trigger As UpdateApplyTrigger
    Private ReadOnly _windowOpenedAtStartup As Boolean

    Private Sub New(trigger As UpdateApplyTrigger, windowOpenedAtStartup As Boolean)
        _trigger = trigger
        _windowOpenedAtStartup = windowOpenedAtStartup
    End Sub

    ' Pemeriksaan tiap menit selama agen hidup. Tanda jendela tidak berlaku di sini.
    Friend Shared ReadOnly Periodic As New UpdateApplyRequest(UpdateApplyTrigger.Periodic, False)

    Friend ReadOnly Property Trigger As UpdateApplyTrigger
        Get
            Return _trigger
        End Get
    End Property

    ' Jendela GamaPOS baru dibuka pada nyala ini (hanya mungkin True saat Startup).
    Friend ReadOnly Property WindowOpenedAtStartup As Boolean
        Get
            Return _windowOpenedAtStartup
        End Get
    End Property

    ' Fakta baru untuk pertanyaan ini: pemicu dan tanda jendela sudah terisi, daftar proses dianggap
    ' "terbaca dan kosong" sampai dibaca (WithScan). Fakta lain diisi pemanggil (Updater.GatherAndDecide).
    Friend Function NewFacts() As UpdateApplyFacts
        Return New UpdateApplyFacts With {
            .Trigger = _trigger,
            .WindowOpenedAtStartup = _windowOpenedAtStartup,
            .ProcessScanOk = True,
            .OtherProcessCount = 0}
    End Function

    ' Nyala agen pertama, dalam urutan yang tidak boleh berubah:
    '   1. jendela GamaPOS dinyalakan HANYA bila keputusannya "buka" (WindowLaunchGate.ShouldOpenWindow);
    '   2. hasilnya (berhasil dinyalakan atau tidak) menjadi tanda pada permintaan; agen yang dinyalakan
    '      jendela (DA-31) membawa tanda yang sama, karena jendelanya sudah terbuka;
    '   3. BARU pintu pasang ditanya, dengan permintaan itu.
    ' Dibalik (pasang dulu) = paket menunggu terpasang pada klik ikon dan jendelanya tidak pernah terbuka;
    ' tanda yang tidak diteruskan = Velopack menutup jendela yang baru dibuka; tanda tanpa jendela = nyala
    ' otomatis Windows ikut berhenti memasang. `launchWindow` = WindowLauncher.Launch, `applyWhenSafe` =
    ' Updater.TryApplyWhenSafe; di uji keduanya tiruan.
    Friend Shared Function RunPrimaryStartup(windowDecision As WindowLaunchDecision, launchWindow As Func(Of Boolean),
                                             applyWhenSafe As Func(Of UpdateApplyRequest, UpdateApplyDecision)) As UpdateApplyDecision
        Dim opened As Boolean = windowDecision = WindowLaunchDecision.SkipStartedByWindow OrElse
            (WindowLaunchGate.ShouldOpenWindow(windowDecision) AndAlso launchWindow())
        Return applyWhenSafe(New UpdateApplyRequest(UpdateApplyTrigger.Startup, opened))
    End Function
End Class

' Satu proses yang hidup: nomor proses + jalur exe-nya.
Friend NotInheritable Class RunningProcess
    Friend Property ProcessId As Integer
    Friend Property ExePath As String
End Class

Friend NotInheritable Class InstallFolderScan
    ' True bila proses agen sendiri ditemukan di dalam folder pemasangan. False berarti
    ' daftar/jalur tidak bisa dipercaya (bentuk jalur berbeda, daftar kosong): pemeriksaan berkala
    ' tidak memasang; saat baru menyala lihat DecideUpdateApply.
    Friend Property Ok As Boolean
    Friend Property Others As New List(Of RunningProcess)()
    ' Untuk log bila Ok False (tanpa jalur pengguna): berapa proses terbaca, dan apakah jalur
    ' proses ini sendiri terbaca dari daftar. Diisi InstallFolderProcesses.ScanFolder.
    Friend Property ProcessCount As Integer
    Friend Property OwnPathRead As Boolean
End Class

' Hasil membaca variabel alamat pembaruan uji.
Friend Enum UpdateUrlOverride
    NotSet      ' variabel kosong → sumber tetap (GitHub Releases)
    Accepted    ' alamat http(s) ke komputer ini sendiri
    Rejected    ' terisi tetapi bukan alamat komputer ini → diabaikan, dicatat di log
End Enum

Friend Module UpdateGate

    ' Lama agen harus menganggur (tanpa cetak / Pasang otomatis) sebelum pemeriksaan berkala memasang.
    Friend ReadOnly RequiredIdle As TimeSpan = TimeSpan.FromMinutes(10)

    ' DA-08 (b): alamat pembaruan uji. Pola sama dengan GAMA_AGENT_CATALOG_URL (RecipeCatalog.vb).
    Friend Const UpdateUrlVariable As String = "GAMA_AGENT_UPDATE_URL"

    ' Jarak antar detak pemeriksaan berkala (60 detik) yang berarti komputer baru bangun dari tidur
    ' (atau program lama tidak berjalan): waktu itu bukan "agen menganggur".
    Friend ReadOnly ResumeGapThreshold As TimeSpan = TimeSpan.FromMinutes(3)

    ' Argumen baris perintah yang dititipkan agen ke Velopack saat memasang (`restartArgs` pada
    ' ApplyUpdatesAndRestart): versi yang sedang dicoba. Update.exe 1.2.0 meneruskannya apa adanya ke
    ' exe agen yang dinyalakannya lagi, baik sesudah berhasil, sesudah gagal, maupun bila paketnya
    ' tidak ditemukan (apply.rs, ketiga cabang `start_package`). Di agen yang dinyalakan itu bentuknya
    ' satu unsur Environment.GetCommandLineArgs: "--update-attempted=1.6.1".
    Friend Const AttemptedVersionArgumentPrefix As String = "--update-attempted="

    ' Boleh memasang sekarang? Urutan pemeriksaan = urutan alasan yang dicatat.
    Friend Function DecideUpdateApply(facts As UpdateApplyFacts) As UpdateApplyDecision
        If facts Is Nothing Then Return UpdateApplyDecision.NoPendingUpdate
        If Not facts.IsPrimaryInstance Then Return UpdateApplyDecision.NotPrimaryInstance
        If Not facts.HasPendingUpdate Then Return UpdateApplyDecision.NoPendingUpdate
        Dim atStartup As Boolean = (facts.Trigger = UpdateApplyTrigger.Startup)
        ' Velopack menyalakan ulang agen juga bila pemasangan GAGAL; memasang lagi saat
        ' menyala = berputar tanpa henti.
        If atStartup AndAlso facts.RestartedByUpdater Then Return UpdateApplyDecision.RestartedByUpdater
        ' ... dan pemeriksaan berkala pun tidak mencoba lagi versi yang gagal itu selama proses ini
        ' hidup: tiap percobaan mematikan agen dan menampilkan jendela kemajuan Velopack di layar
        ' kasir. Percobaan berikutnya = saat agen dinyalakan lagi (masuk Windows berikutnya).
        If facts.LastApplyFailed Then Return UpdateApplyDecision.LastApplyFailed
        If facts.WithdrawnBySource Then Return UpdateApplyDecision.WithdrawnBySource
        If facts.DownloadInProgress Then Return UpdateApplyDecision.DownloadInProgress
        If facts.SetupRunning Then Return UpdateApplyDecision.SetupRunning
        If Not atStartup AndAlso facts.IdleTime < RequiredIdle Then Return UpdateApplyDecision.NotIdle
        ' DA-11: agen yang baru saja menyalakan jendela GamaPOS tidak memasang pada nyala itu, APA PUN
        ' isi daftar proses. Jendela itu program dari folder pemasangan dan akan dimatikan Velopack;
        ' tanpa syarat ini, daftar proses yang tidak terbaca pada nyala itu berarti "pasang" (lihat di
        ' bawah) dan jendela yang baru dibuka pengguna tertutup. Hanya saat baru menyala: sesudahnya
        ' pemeriksaan berkala yang memutuskan dari daftar proses (jendela mungkin sudah ditutup).
        ' Komputer yang daftarnya selalu gagal dibaca tetap memperbarui diri pada nyala tanpa jendela
        ' (nyala otomatis Windows, "--autostart"). Diperiksa sebelum fakta daftar proses, jadi pada
        ' nyala seperti ini daftar proses tidak dibaca sama sekali (NeedsProcessScan).
        If atStartup AndAlso facts.WindowOpenedAtStartup Then Return UpdateApplyDecision.WindowOpenedAtStartup
        ' Fakta daftar proses SELALU diperiksa paling akhir (NeedsProcessScan bergantung pada ini).
        ' Daftar tidak terbaca: pemeriksaan berkala tidak memasang. Saat baru menyala tetap memasang
        ' selama tidak ADA program lain yang terlihat — sama dengan agen 1.5.1 saat menyala — supaya
        ' komputer yang daftarnya selalu gagal dibaca tidak berhenti memperbarui diri selamanya
        ' (pasang otomatis bawaan Velopack sudah dimatikan, jadi tidak ada jalur pasang lain).
        If Not atStartup AndAlso Not facts.ProcessScanOk Then Return UpdateApplyDecision.ProcessScanFailed
        If facts.OtherProcessCount > 0 Then Return UpdateApplyDecision.OtherProcessRunning
        Return UpdateApplyDecision.Apply
    End Function

    ' Perlukah daftar proses Windows dibaca? Hanya bila semua syarat LAIN sudah terpenuhi. Daftar
    ' proses seluruh komputer tidak dibaca tiap menit sepanjang hari selagi syarat lain (belum
    ' menganggur, sedang mengunduh, ...) sudah pasti menolak. Benar karena fakta daftar proses
    ' diperiksa paling akhir: bila jawaban dengan daftar "terbaca dan kosong" bukan Apply, jawaban
    ' dengan daftar apa pun sama.
    Friend Function NeedsProcessScan(facts As UpdateApplyFacts) As Boolean
        If facts Is Nothing Then Return False
        Return DecideUpdateApply(facts.WithScan(True, 0)) = UpdateApplyDecision.Apply
    End Function

    ' Teks versi yang aman ditaruh di baris perintah dan di log: diawali angka, hanya huruf ASCII,
    ' angka, ".", "-", "+", paling panjang 64 huruf. Selain itu "" (dianggap tidak ada).
    Friend Function CleanVersionText(version As String) As String
        Dim text As String = If(version, "").Trim()
        If text.Length = 0 OrElse text.Length > 64 Then Return ""
        If text(0) < "0"c OrElse text(0) > "9"c Then Return ""
        For Each c As Char In text
            Dim allowed As Boolean = (c >= "0"c AndAlso c <= "9"c) OrElse (c >= "a"c AndAlso c <= "z"c) OrElse
                (c >= "A"c AndAlso c <= "Z"c) OrElse c = "."c OrElse c = "-"c OrElse c = "+"c
            If Not allowed Then Return ""
        Next
        Return text
    End Function

    ' Argumen yang dititipkan ke Velopack untuk versi yang akan dipasang, atau "" bila teks versinya
    ' tidak layak (pemasangan tetap berjalan, hanya tanpa titipan).
    Friend Function AttemptedVersionArgument(version As String) As String
        Dim text As String = CleanVersionText(version)
        If text = "" Then Return ""
        Return AttemptedVersionArgumentPrefix & text
    End Function

    ' Versi yang dititipkan proses sebelumnya, dibaca dari Environment.GetCommandLineArgs (unsur 0 =
    ' jalur exe, dilewati). "" bila tidak ada: agen dinyalakan lewat ikon, lewat masuk Windows, atau
    ' oleh agen lama yang belum menitipkan versi. Argumen lain apa pun diabaikan.
    Friend Function ParseAttemptedVersion(commandLineArgs As String()) As String
        If commandLineArgs Is Nothing Then Return ""
        For index As Integer = 1 To commandLineArgs.Length - 1
            Dim arg As String = commandLineArgs(index)
            If arg Is Nothing Then Continue For
            If Not arg.StartsWith(AttemptedVersionArgumentPrefix, StringComparison.OrdinalIgnoreCase) Then Continue For
            Return CleanVersionText(arg.Substring(AttemptedVersionArgumentPrefix.Length))
        Next
        Return ""
    End Function

    ' Dua teks versi menunjuk versi yang sama? Huruf besar/kecil dan keterangan build sesudah "+"
    ' diabaikan (menurut SemVer keterangan build tidak membedakan versi).
    Friend Function IsSameVersion(first As String, second As String) As Boolean
        Dim a As String = StripBuildMetadata(first)
        Dim b As String = StripBuildMetadata(second)
        If a = "" OrElse b = "" Then Return False
        Return String.Equals(a, b, StringComparison.OrdinalIgnoreCase)
    End Function

    Private Function StripBuildMetadata(version As String) As String
        Dim text As String = If(version, "").Trim()
        Dim plus As Integer = text.IndexOf("+"c)
        If plus >= 0 Then text = text.Substring(0, plus)
        Return text
    End Function

    ' Versi yang percobaan pasangnya GAGAL, atau "" bila tidak ada. Dipanggil dengan fakta saat agen
    ' baru menyala, dan hanya berlaku bila agen dinyalakan ulang oleh Velopack (tanda itu hanya
    ' dipasang Update.exe, jadi argumen yang tersisa dari cara menyalakan lain tidak dipercaya).
    '   - Versi yang dicoba diketahui (dititipkan proses sebelumnya) dan versi terpasang terbaca:
    '     berbeda = pemasangan versi yang dicoba itu gagal, WALAU paketnya sudah tidak ada (Velopack
    '     menghapus paket yang tidak bisa dibuka/diekstrak); sama = berhasil.
    '   - Selain itu (agen lama tidak menitipkan versi): masih ada paket terunduh yang lebih baru =
    '     pemasangan paket itu gagal (sesudah pemasangan yang berhasil, versi paket = versi terpasang
    '     sehingga Velopack tidak lagi melihat paket terunduh).
    Friend Function FailedApplyVersion(trigger As UpdateApplyTrigger, restartedByUpdater As Boolean,
                                       attemptedVersion As String, installedVersion As String,
                                       pendingVersion As String) As String
        If trigger <> UpdateApplyTrigger.Startup OrElse Not restartedByUpdater Then Return ""
        Dim attempted As String = CleanVersionText(attemptedVersion)
        Dim installed As String = If(installedVersion, "").Trim()
        If attempted <> "" AndAlso installed <> "" Then
            If IsSameVersion(attempted, installed) Then Return ""
            Return attempted
        End If
        Return If(pendingVersion, "").Trim()
    End Function

    ' Versi yang ditawarkan sumber boleh diunduh? Tidak, bila itu versi yang pemasangannya gagal di
    ' proses ini: paketnya mungkin sudah dihapus Velopack, dan mengunduhnya lagi hanya berujung pada
    ' percobaan pasang yang sama (agen mati sebentar, jendela kemajuan Velopack tampil).
    Friend Function ShouldDownloadOffered(offeredVersion As String, failedApplyVersion As String) As Boolean
        Return Not IsHeldVersion(failedApplyVersion, offeredVersion)
    End Function

    ' Apakah versi yang sedang menunggu = versi yang ditahan (gagal dipasang / ditarik sumber)?
    ' Versi lain yang terunduh kemudian tidak ikut tertahan.
    Friend Function IsHeldVersion(heldVersion As String, pendingVersion As String) As Boolean
        If String.IsNullOrWhiteSpace(heldVersion) OrElse String.IsNullOrWhiteSpace(pendingVersion) Then Return False
        Return String.Equals(heldVersion.Trim(), pendingVersion.Trim(), StringComparison.OrdinalIgnoreCase)
    End Function

    ' P-1217: pemeriksaan ke sumber pembaruan BERHASIL. Apakah paket terunduh yang menunggu ini tidak lagi
    ' ditawarkan sumber (ditarik atau digantikan), sehingga dibuang dan tidak pernah dipasang?
    '   - Sumber tidak menawarkan versi di atas versi terpasang (`offeredVersion` kosong): ya.
    '   - Sumber menawarkan versi X: ya bila versi paketnya BUKAN X. Lebih tinggi = sudah tidak ada di sumber
    '     (Velopack selalu menawarkan yang tertinggi). Lebih rendah = digantikan X, dan mungkin rilis cacat
    '     yang ditarik; Velopack baru membuangnya sesudah unduhan X SELESAI, jadi unduhan yang gagal akan
    '     membiarkannya terpasang.
    ' Pembanding = SemanticVersion Velopack, sama dengan yang memilih paket menunggu.
    ' Teks versi yang tidak terbaca = tidak dibuang.
    Friend Function IsWithdrawnPackage(pendingVersion As String, offeredVersion As String) As Boolean
        If String.IsNullOrWhiteSpace(pendingVersion) Then Return False
        If String.IsNullOrWhiteSpace(offeredVersion) Then Return True
        Dim pending As SemanticVersion = Nothing
        Dim offered As SemanticVersion = Nothing
        If Not SemanticVersion.TryParse(pendingVersion, pending) OrElse Not SemanticVersion.TryParse(offeredVersion, offered) Then Return False
        Return pending.CompareTo(offered) <> 0
    End Function

    ' Selisih dua bacaan penghitung waktu tetap (Stopwatch.GetTimestamp) sebagai lama waktu. Lama
    ' menganggur dihitung dengan ini, bukan dari jam dinding: jam Windows yang dimajukan atau
    ' dimundurkan (dibetulkan pengguna, sinkron waktu) tidak mengubah hitungan. Tidak pernah negatif.
    Friend Function ElapsedBetween(startTimestamp As Long, nowTimestamp As Long, frequency As Long) As TimeSpan
        If frequency <= 0 OrElse nowTimestamp <= startTimestamp Then Return TimeSpan.Zero
        Dim seconds As Double = CDbl(nowTimestamp - startTimestamp) / CDbl(frequency)
        If seconds >= TimeSpan.MaxValue.TotalSeconds Then Return TimeSpan.MaxValue
        Return TimeSpan.FromSeconds(seconds)
    End Function

    ' Detak pemeriksaan berkala datang jauh lebih lambat dari jadwalnya → komputer baru bangun dari
    ' tidur. Detak itu tidak memasang, supaya pembaruan tidak terpasang pada detik pertama kasir
    ' membuka komputer, dan jarak itu dikeluarkan dari lama menganggur (ShiftActivityTimestamp).
    Friend Function IsResumeGap(sinceLastTick As TimeSpan) As Boolean
        Return sinceLastTick >= ResumeGapThreshold
    End Function

    ' Bacaan penghitung "aktivitas terakhir" yang baru sesudah waktu `excluded` (jarak detak saat
    ' komputer tidur) dikeluarkan dari lama menganggur: bacaan itu dimajukan sebesar `excluded`,
    ' paling jauh sampai `nowTimestamp`. Lama menganggur sesudahnya = lama sebelumnya dikurangi
    ' `excluded`, tidak pernah negatif — waktu menyala SEBELUM tidur tetap terhitung, waktu tidur
    ' tidak. Dulu hitungan dinolkan tiap bangun, sehingga komputer yang selalu ditidurkan sebelum
    ' 10 menit dan tidak pernah dimatikan tidak pernah memasang lewat pemeriksaan berkala.
    Friend Function ShiftActivityTimestamp(lastActivityTimestamp As Long, nowTimestamp As Long,
                                           excluded As TimeSpan, frequency As Long) As Long
        If frequency <= 0 OrElse excluded <= TimeSpan.Zero OrElse nowTimestamp <= lastActivityTimestamp Then Return lastActivityTimestamp
        ' Dihitung dalam Double: selisih dua bacaan Long bisa melampaui Long pada masukan tidak wajar.
        Dim idleTicks As Double = CDbl(nowTimestamp) - CDbl(lastActivityTimestamp)
        Dim excludedTicks As Double = excluded.TotalSeconds * CDbl(frequency)
        If excludedTicks >= idleTicks OrElse excludedTicks >= 9.0E+18 Then Return nowTimestamp
        Dim shifted As Long = lastActivityTimestamp + CLng(Math.Floor(excludedTicks))
        If shifted > nowTimestamp OrElse shifted < lastActivityTimestamp Then Return nowTimestamp
        Return shifted
    End Function

    ' Saat agen baru menyala dan jawabannya "ada program lain": perlukah daftar proses dibaca ULANG
    ' sesudah jeda (peluncur Velopack masih hidup sesaat)? Ya, selama jawabannya masih "ada program
    ' lain" dan lama menunggu belum mencapai batasnya. Jawaban lain apa pun — termasuk
    ' WindowOpenedAtStartup, yang tidak akan berubah dengan menunggu — langsung dipakai, sehingga agen
    ' yang baru menyalakan jendela tidak menunda siap cetak. Pemeriksaan berkala tidak pernah menunggu.
    Friend Function ShouldRecheckAtStartup(trigger As UpdateApplyTrigger, decision As UpdateApplyDecision,
                                           waitedMs As Integer, graceMs As Integer) As Boolean
        If trigger <> UpdateApplyTrigger.Startup Then Return False
        If decision <> UpdateApplyDecision.OtherProcessRunning Then Return False
        Return waitedMs < graceMs
    End Function

    ' Saat agen baru menyala, "ada program lain" diperiksa ulang beberapa kali (peluncur Velopack
    ' masih hidup sesaat). Fungsi ini dipakai untuk tiap bacaan ULANG, yaitu sesudah satu bacaan
    ' melihat program lain: bacaan ulang yang GAGAL (daftar tidak terbaca) tidak boleh berbalik
    ' menjadi "pasang" — program yang terlihat sepersekian detik sebelumnya akan dimatikan
    ' Velopack. Bacaan ulang yang gagal = masih menunggu.
    Friend Function StartupRecheckDecision(recheck As UpdateApplyDecision, recheckScanOk As Boolean) As UpdateApplyDecision
        If recheck = UpdateApplyDecision.Apply AndAlso Not recheckScanOk Then Return UpdateApplyDecision.OtherProcessRunning
        Return recheck
    End Function

    ' Galat untuk log pembaruan TANPA jalur berkas: jenis galat + kode Windows-nya, dan teks galat
    ' hanya bila teks itu tidak memuat jalur. Teks galat berkas dari Windows biasanya berisi jalur
    ' penuh di bawah profil pengguna (C:\Users\<nama>\...), yang tidak boleh masuk log.
    Friend Function DescribeError(typeName As String, hresult As Integer, message As String) As String
        Dim text As String = If(String.IsNullOrWhiteSpace(typeName), "Exception", typeName.Trim()) & " 0x" & hresult.ToString("X8")
        Dim detail As New System.Text.StringBuilder()
        For Each c As Char In If(message, "")
            detail.Append(If(c < " "c, " "c, c))
        Next
        Dim line As String = detail.ToString().Trim()
        If line = "" OrElse ContainsPath(line) Then Return text
        If line.Length > 200 Then line = line.Substring(0, 200)
        Return text & ": " & line
    End Function

    ' Apakah teks memuat sesuatu yang berbentuk jalur berkas Windows? Sengaja lebar: garis miring
    ' terbalik di mana pun, atau huruf drive + ":/" (bukan "://" milik alamat web).
    Friend Function ContainsPath(text As String) As Boolean
        If String.IsNullOrEmpty(text) Then Return False
        If text.IndexOf("\"c) >= 0 Then Return True
        For index As Integer = 0 To text.Length - 3
            Dim c As Char = text(index)
            Dim isLetter As Boolean = (c >= "a"c AndAlso c <= "z"c) OrElse (c >= "A"c AndAlso c <= "Z"c)
            If Not isLetter OrElse text(index + 1) <> ":"c OrElse text(index + 2) <> "/"c Then Continue For
            ' Huruf drive berdiri sendiri (bukan ekor kata seperti "https:/").
            If index > 0 Then
                Dim before As Char = text(index - 1)
                If (before >= "a"c AndAlso before <= "z"c) OrElse (before >= "A"c AndAlso before <= "Z"c) Then Continue For
            End If
            If index + 3 < text.Length AndAlso text(index + 3) = "/"c Then Continue For
            Return True
        Next
        Return False
    End Function

    ' Apakah jalur exe berada DI DALAM folder (di kedalaman berapa pun)? Huruf besar/kecil
    ' diabaikan, "/" disamakan dengan "\". Batas nama folder dijaga: "C:\App2\x.exe" bukan
    ' bagian dari "C:\App". Hanya membandingkan teks; penyeragaman bentuk jalur (nama pendek
    ' 8.3) dikerjakan pemanggil.
    Friend Function IsPathInsideFolder(exePath As String, folder As String) As Boolean
        If String.IsNullOrWhiteSpace(exePath) OrElse String.IsNullOrWhiteSpace(folder) Then Return False
        Dim candidate As String = exePath.Trim().Replace("/"c, "\"c)
        Dim parent As String = folder.Trim().Replace("/"c, "\"c).TrimEnd("\"c)
        If parent.Length = 0 Then Return False
        parent &= "\"
        If candidate.Length <= parent.Length Then Return False
        Return candidate.StartsWith(parent, StringComparison.OrdinalIgnoreCase)
    End Function

    ' Folder pemasangan dalam BENTUK JALUR yang sama dengan daftar proses. Folder pemasangan
    ' (dari Velopack) dan jalur agen "seperti dinyalakan" berasal dari sumber yang sama; jalur di
    ' daftar proses berasal dari Windows dan bisa berbentuk lain untuk berkas yang sama (folder
    ' profil lewat tautan folder, huruf drive pengganti, nama pendek). Bila berbeda, folder
    ' pemasangan diturunkan dari jalur agen di daftar proses dengan memotong bagian ekor yang sama
    ' ("\current\agen.exe"). Tanpa ini agen tidak mengenali dirinya di daftar, daftar dianggap
    ' tidak terpercaya, dan pembaruan tidak pernah terpasang di komputer itu.
    Friend Function AlignInstallFolder(installFolder As String, ownPathAsLaunched As String, ownPathInList As String) As String
        If IsPathInsideFolder(ownPathInList, installFolder) Then Return installFolder
        If Not IsPathInsideFolder(ownPathAsLaunched, installFolder) OrElse String.IsNullOrWhiteSpace(ownPathInList) Then Return installFolder
        Dim parent As String = installFolder.Trim().Replace("/"c, "\"c).TrimEnd("\"c)
        Dim tail As String = ownPathAsLaunched.Trim().Replace("/"c, "\"c).Substring(parent.Length)
        Dim listed As String = ownPathInList.Trim().Replace("/"c, "\"c)
        If listed.Length > tail.Length AndAlso listed.EndsWith(tail, StringComparison.OrdinalIgnoreCase) Then
            Return listed.Substring(0, listed.Length - tail.Length)
        End If
        Return installFolder
    End Function

    ' Dari daftar proses yang hidup: mana yang berasal dari folder pemasangan SELAIN agen
    ' ini sendiri (dikenali dari nomor prosesnya, bukan dari namanya — agen kedua yang
    ' sedang menyala terhitung "lain").
    Friend Function ScanInstallFolder(processes As IEnumerable(Of RunningProcess), installFolder As String,
                                      ownProcessId As Integer) As InstallFolderScan
        Dim result As New InstallFolderScan()
        If processes Is Nothing Then Return result
        For Each p As RunningProcess In processes
            If p Is Nothing OrElse Not IsPathInsideFolder(p.ExePath, installFolder) Then Continue For
            If p.ProcessId = ownProcessId Then
                result.Ok = True
            Else
                result.Others.Add(p)
            End If
        Next
        Return result
    End Function

    Private ReadOnly LoopbackPrefixes As String() = {
        "http://localhost", "http://127.0.0.1", "http://[::1]",
        "https://localhost", "https://127.0.0.1", "https://[::1]"}

    ' Pemeriksaan TEKS, tanpa pengurai alamat: skema + host persis (localhost, 127.0.0.1, [::1]),
    ' lalu akhir teks, "/", atau ":" + angka port + (akhir teks atau "/"). Hasilnya tidak bergantung
    ' pada pengurai System.Uri, yang berbeda antara .NET Framework 4.8 (agen) dan .NET modern.
    Friend Function HasLoopbackPrefix(address As String) As Boolean
        If String.IsNullOrEmpty(address) Then Return False
        For Each prefix As String In LoopbackPrefixes
            If Not address.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then Continue For
            Dim rest As String = address.Substring(prefix.Length)
            If rest.Length = 0 OrElse rest(0) = "/"c Then Return True
            If rest(0) <> ":"c Then Return False
            Dim index As Integer = 1
            While index < rest.Length AndAlso rest(index) >= "0"c AndAlso rest(index) <= "9"c
                index += 1
            End While
            Return index > 1 AndAlso (index = rest.Length OrElse rest(index) = "/"c)
        Next
        Return False
    End Function

    ' DA-08 (b): variabel hanya diterima bila alamatnya http/https ke komputer ini sendiri —
    ' host persis localhost, 127.0.0.1, atau [::1]. Selain itu DIABAIKAN (bukan dipakai):
    ' komputer toko tidak boleh bisa diarahkan ke server lain lewat variabel ini.
    ' Tiga lapis, semuanya harus lulus: (1) teks mentah — hanya huruf ASCII tercetak, tanpa "@"
    ' dan "\" (bentuk yang ditafsirkan berbeda antar pengurai), dan berawalan skema + host persis;
    ' (2) pengurai System.Uri — skema, tanpa nama pengguna, host persis; (3) bentuk baku keluaran
    ' pengurai, yaitu teks yang diserahkan ke Velopack, diperiksa lagi seperti (1). Bentuk lain
    ' dari alamat yang sama (127.1, 2130706433, [0:0:0:0:0:0:0:1], "localhost.") ditolak di (1).
    Friend Function ResolveUpdateUrlOverride(raw As String, ByRef url As String) As UpdateUrlOverride
        url = Nothing
        If String.IsNullOrWhiteSpace(raw) Then Return UpdateUrlOverride.NotSet
        Dim text As String = raw.Trim()
        For Each c As Char In text
            If c < "!"c OrElse c > "~"c OrElse c = "@"c OrElse c = "\"c Then Return UpdateUrlOverride.Rejected
        Next
        If Not HasLoopbackPrefix(text) Then Return UpdateUrlOverride.Rejected
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(text, UriKind.Absolute, u) Then Return UpdateUrlOverride.Rejected
        If u.Scheme <> "http" AndAlso u.Scheme <> "https" Then Return UpdateUrlOverride.Rejected
        If Not String.IsNullOrEmpty(u.UserInfo) Then Return UpdateUrlOverride.Rejected
        ' Cocokkan HOST persis (bukan awalan) → "localhost.evil.com" dan "127.0.0.1.evil.com" ditolak.
        Dim host As String = u.Host.Trim("["c, "]"c).ToLowerInvariant()
        If host <> "localhost" AndAlso host <> "127.0.0.1" AndAlso host <> "::1" Then Return UpdateUrlOverride.Rejected
        Dim canonical As String = u.AbsoluteUri
        If Not HasLoopbackPrefix(canonical) Then Return UpdateUrlOverride.Rejected
        url = canonical
        Return UpdateUrlOverride.Accepted
    End Function

End Module
