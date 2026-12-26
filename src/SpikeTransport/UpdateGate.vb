' Syarat pasang pembaruan + pemeriksa alamat pembaruan uji (papan gamapos-go-2
' `board-desktop-app`, butir DA-04 dan DA-08).
'
' Mengapa ada: saat memasang, Velopack mematikan SEMUA proses yang exe-nya berada di
' folder pemasangan lalu hanya menyalakan lagi program utama. Maka pembaruan hanya boleh
' dipasang saat tidak ada yang terganggu. Keputusan itu SATU fungsi, dipakai di dua
' tempat (agen pertama baru menyala, dan pemeriksaan tiap menit).
'
' Modul ini MURNI: tanpa Velopack, tanpa daftar proses Windows, tanpa jam, tanpa berkas.
' Faktanya dikumpulkan Updater.vb / InstallFolderProcesses.vb; di sini hanya keputusan,
' supaya teruji di ci/SchemaGateTests (.NET 8) dan ci/UpdateGateNet48Tests (.NET Framework
' 4.8, runtime agen) — berbagi berkas, pola StatusModel.vb.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic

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
    LastApplyFailed         ' percobaan memasang versi ini GAGAL: tidak dicoba lagi sampai agen dinyalakan berikutnya
    WithdrawnBySource       ' sumber pembaruan tidak lagi menawarkan versi ini (rilis ditarik) dan paketnya belum terbuang
    DownloadInProgress      ' unduhan/pembaruan Update.exe sedang berjalan
    SetupRunning            ' Pasang otomatis driver sedang berjalan
    NotIdle                 ' agen belum menganggur selama RequiredIdle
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

    ' Versi yang percobaan pasangnya GAGAL, atau "" bila tidak ada. Dipanggil dengan fakta saat agen
    ' baru menyala: dinyalakan ulang oleh Velopack DAN masih ada paket terunduh yang lebih baru =
    ' pemasangan paket itu gagal (sesudah pemasangan yang berhasil, versi paket = versi terpasang
    ' sehingga Velopack tidak lagi melihat paket terunduh).
    Friend Function FailedApplyVersion(trigger As UpdateApplyTrigger, restartedByUpdater As Boolean,
                                       pendingVersion As String) As String
        If trigger <> UpdateApplyTrigger.Startup OrElse Not restartedByUpdater Then Return ""
        Return If(pendingVersion, "").Trim()
    End Function

    ' Apakah versi yang sedang menunggu = versi yang ditahan (gagal dipasang / ditarik sumber)?
    ' Versi lain yang terunduh kemudian tidak ikut tertahan.
    Friend Function IsHeldVersion(heldVersion As String, pendingVersion As String) As Boolean
        If String.IsNullOrWhiteSpace(heldVersion) OrElse String.IsNullOrWhiteSpace(pendingVersion) Then Return False
        Return String.Equals(heldVersion.Trim(), pendingVersion.Trim(), StringComparison.OrdinalIgnoreCase)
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
    ' tidur. Detak itu dianggap aktivitas (lama menganggur mulai dari nol) dan tidak memasang, supaya
    ' pembaruan tidak terpasang pada detik pertama kasir membuka komputer.
    Friend Function IsResumeGap(sinceLastTick As TimeSpan) As Boolean
        Return sinceLastTick >= ResumeGapThreshold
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
