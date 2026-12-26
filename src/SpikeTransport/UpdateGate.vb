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
' supaya teruji di ci/SchemaGateTests (berbagi berkas, pola StatusModel.vb).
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
    DownloadInProgress      ' unduhan/pembaruan Update.exe sedang berjalan
    SetupRunning            ' Pasang otomatis driver sedang berjalan
    NotIdle                 ' agen belum menganggur selama RequiredIdle
    ProcessScanFailed       ' daftar proses tidak terbaca: tidak tahu = tidak memasang
    OtherProcessRunning     ' ada program LAIN yang hidup dari folder pemasangan
End Enum

Friend NotInheritable Class UpdateApplyFacts
    Friend Property Trigger As UpdateApplyTrigger
    Friend Property IsPrimaryInstance As Boolean
    Friend Property HasPendingUpdate As Boolean
    Friend Property RestartedByUpdater As Boolean
    Friend Property DownloadInProgress As Boolean
    Friend Property SetupRunning As Boolean
    Friend Property IdleTime As TimeSpan
    Friend Property ProcessScanOk As Boolean
    Friend Property OtherProcessCount As Integer
End Class

' Satu proses yang hidup: nomor proses + jalur exe-nya.
Friend NotInheritable Class RunningProcess
    Friend Property ProcessId As Integer
    Friend Property ExePath As String
End Class

Friend NotInheritable Class InstallFolderScan
    ' True bila proses agen sendiri ditemukan di dalam folder pemasangan. False berarti
    ' daftar/jalur tidak bisa dipercaya (bentuk jalur berbeda, daftar kosong) → jangan memasang.
    Friend Property Ok As Boolean
    Friend Property Others As New List(Of RunningProcess)()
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

    ' Boleh memasang sekarang? Urutan pemeriksaan = urutan alasan yang dicatat.
    Friend Function DecideUpdateApply(facts As UpdateApplyFacts) As UpdateApplyDecision
        If facts Is Nothing Then Return UpdateApplyDecision.NoPendingUpdate
        If Not facts.IsPrimaryInstance Then Return UpdateApplyDecision.NotPrimaryInstance
        If Not facts.HasPendingUpdate Then Return UpdateApplyDecision.NoPendingUpdate
        ' Velopack menyalakan ulang agen juga bila pemasangan GAGAL; memasang lagi saat
        ' menyala = berputar tanpa henti. Percobaan berikutnya lewat pemeriksaan berkala.
        If facts.Trigger = UpdateApplyTrigger.Startup AndAlso facts.RestartedByUpdater Then
            Return UpdateApplyDecision.RestartedByUpdater
        End If
        If facts.DownloadInProgress Then Return UpdateApplyDecision.DownloadInProgress
        If facts.SetupRunning Then Return UpdateApplyDecision.SetupRunning
        If facts.Trigger <> UpdateApplyTrigger.Startup AndAlso facts.IdleTime < RequiredIdle Then
            Return UpdateApplyDecision.NotIdle
        End If
        If Not facts.ProcessScanOk Then Return UpdateApplyDecision.ProcessScanFailed
        If facts.OtherProcessCount > 0 Then Return UpdateApplyDecision.OtherProcessRunning
        Return UpdateApplyDecision.Apply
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

    ' DA-08 (b): variabel hanya diterima bila alamatnya http/https ke komputer ini sendiri —
    ' host persis localhost, 127.0.0.1, atau [::1]. Selain itu DIABAIKAN (bukan dipakai):
    ' komputer toko tidak boleh bisa diarahkan ke server lain lewat variabel ini.
    Friend Function ResolveUpdateUrlOverride(raw As String, ByRef url As String) As UpdateUrlOverride
        url = Nothing
        If String.IsNullOrWhiteSpace(raw) Then Return UpdateUrlOverride.NotSet
        Dim u As Uri = Nothing
        If Not Uri.TryCreate(raw.Trim(), UriKind.Absolute, u) Then Return UpdateUrlOverride.Rejected
        If u.Scheme <> "http" AndAlso u.Scheme <> "https" Then Return UpdateUrlOverride.Rejected
        If Not String.IsNullOrEmpty(u.UserInfo) Then Return UpdateUrlOverride.Rejected
        ' Cocokkan HOST persis (bukan awalan) → "localhost.evil.com" dan "127.0.0.1.evil.com" ditolak.
        Dim host As String = u.Host.Trim("["c, "]"c).ToLowerInvariant()
        If host <> "localhost" AndAlso host <> "127.0.0.1" AndAlso host <> "::1" Then Return UpdateUrlOverride.Rejected
        url = u.AbsoluteUri
        Return UpdateUrlOverride.Accepted
    End Function

End Module
