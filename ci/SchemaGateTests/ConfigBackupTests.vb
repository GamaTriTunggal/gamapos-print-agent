' DA-45 (gamapos-go-2 papan board-desktop-app; register P-1202): Setup.exe yang
' dijalankan di atas agen terpasang mengosongkan %LOCALAPPDATA%\GamaPrintAgent,
' termasuk printers.json. Agen menyimpan salinan pemetaan di %APPDATA%\GamaPrintAgent
' dan memulihkannya saat pertama menyala. Yang diuji di sini ConfigBackup.vb: pembaca
' pemetaan bersama, aturan "salinan layak dipakai", keputusan saat menyala (fungsi
' murni), dan langkah berkasnya terhadap berkas SUNGGUHAN di folder sementara.
' Bukan bukti Setup.exe: itu butir "Bukti mesin uji" di docs/RELEASE.md.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text

Module ConfigBackupTests
    Private Const Mapped As String = "{""CASHIER"":""EPSON TM-U220 Receipt"",""QRLABEL"":""Xprinter XP-365B""}"
    Private Const OtherMapped As String = "{""CASHIER"":""EPSON LX-310""}"

    Friend Sub Run()
        CheckRoleMapReader()
        CheckUsableBackup()
        CheckStartupDecision()
        CheckFileSteps()
        CheckFailedWriteRecovery()
        Console.WriteLine("Config backup (DA-45): shared role-map reader, usable-backup rule, startup decision over every case, file steps on real files (save, wipe + restore, refresh, emptied mapping, stale temp file, failures swallowed), and failed-write recovery passed (not a Setup.exe run).")
    End Sub

    ' Pembaca yang dipakai Printers.vb untuk printers.json dan dipakai menilai salinan.
    Private Sub CheckRoleMapReader()
        Dim roles As Dictionary(Of String, String) = ConfigBackup.ParseRoleMap(Mapped)
        If roles Is Nothing OrElse roles.Count <> 2 OrElse roles("cashier") <> "EPSON TM-U220 Receipt" OrElse
           roles("QrLabel") <> "Xprinter XP-365B" Then
            Throw New InvalidOperationException("Pemetaan sah tidak terbaca, atau peran membedakan huruf besar/kecil.")
        End If
        ' Bentuk yang ditulis agen (JSON berindentasi, baris CRLF).
        Dim indented As String = "{" & vbCrLf & "  ""CASHIER"": ""A""," & vbCrLf & "  ""REPORT"": ""B""" & vbCrLf & "}"
        roles = ConfigBackup.ParseRoleMap(indented)
        If roles Is Nothing OrElse roles.Count <> 2 OrElse roles("REPORT") <> "B" Then
            Throw New InvalidOperationException("Pemetaan berindentasi tidak terbaca.")
        End If
        ' Terbaca tetapi tanpa peran terpetakan: pemetaan yang sengaja dikosongkan.
        roles = ConfigBackup.ParseRoleMap("{}")
        If roles Is Nothing OrElse roles.Count <> 0 Then Throw New InvalidOperationException("Pemetaan kosong `{}` tidak terbaca.")
        roles = ConfigBackup.ParseRoleMap("{""CASHIER"":null}")
        If roles Is Nothing OrElse roles.Count <> 1 OrElse roles("CASHIER") IsNot Nothing Then
            Throw New InvalidOperationException("Peran bernilai null tidak terbaca sebagai peran tanpa printer.")
        End If

        For Each unreadable As String In New String() {
            Nothing, "", "   ", "null", "[]", "[""CASHIER""]", """CASHIER""", "12", "{", "{""CASHIER"":", "bukan json",
            "{""CASHIER"":{""name"":""A""}}", "{""CASHIER"":[""A""]}", "{""CASHIER"":""A"",""cashier"":""B""}"}
            If ConfigBackup.ParseRoleMap(unreadable) IsNot Nothing Then
                Throw New InvalidOperationException("Teks yang bukan pemetaan terbaca: " & If(unreadable, "(Nothing)"))
            End If
        Next
    End Sub

    Private Sub CheckUsableBackup()
        For Each usable As String In New String() {
            Mapped, OtherMapped, "{""CASHIER"":"""",""REPORT"":""Microsoft Print to PDF""}", "{""report"":""A""}"}
            If Not ConfigBackup.IsUsableBackup(usable) Then Throw New InvalidOperationException("Salinan layak ditolak: " & usable)
        Next
        For Each unusable As String In New String() {
            Nothing, "", "null", "{}", "{""CASHIER"":""""}", "{""CASHIER"":""   ""}", "{""CASHIER"":null}", "{"""":""A""}",
            "[]", "bukan json", "{""CASHIER"":", "{""CASHIER"":""A"",""cashier"":""B""}"}
            If ConfigBackup.IsUsableBackup(unusable) Then
                Throw New InvalidOperationException("Salinan tidak layak diterima: " & If(unusable, "(Nothing)"))
            End If
        Next
    End Sub

    ' Tiga cabang keputusan saat agen pertama menyala, atas semua keadaan berkas.
    Private Sub CheckStartupDecision()
        ' printers.json ada → isinya yang menang.
        ExpectDecision("ada, salinan belum ada", True, Mapped, False, Nothing, ConfigStartupAction.RefreshBackup)
        ExpectDecision("ada, salinan sama", True, Mapped, True, Mapped, ConfigStartupAction.None)
        ExpectDecision("ada, salinan berbeda", True, Mapped, True, OtherMapped, ConfigStartupAction.RefreshBackup)
        ExpectDecision("ada, salinan tidak terbaca", True, Mapped, True, Nothing, ConfigStartupAction.RefreshBackup)
        ExpectDecision("ada dan dikosongkan, salinan lama berisi", True, "{}", True, Mapped, ConfigStartupAction.RefreshBackup)
        ' printers.json ada tetapi tidak terbaca sebagai pemetaan: tidak pernah disalin ke salinan; salinan
        ' yang layak dipakai dipulihkan (0 byte sesudah listrik padam = kasus nyatanya).
        ExpectDecision("ada tetapi rusak, salinan berisi", True, "bukan json", True, Mapped, ConfigStartupAction.RestoreConfig)
        ExpectDecision("ada tetapi 0 byte, salinan berisi", True, "", True, Mapped, ConfigStartupAction.RestoreConfig)
        ExpectDecision("ada tetapi rusak, salinan belum ada", True, "bukan json", False, Nothing, ConfigStartupAction.None)
        ExpectDecision("ada tetapi rusak, salinan kosong", True, "bukan json", True, "{}", ConfigStartupAction.None)
        ExpectDecision("ada tetapi rusak, salinan sama rusaknya", True, "bukan json", True, "bukan json", ConfigStartupAction.None)
        ExpectDecision("ada, isinya tidak terbaca, salinan berisi", True, Nothing, True, Mapped, ConfigStartupAction.None)
        ExpectDecision("ada, isinya tidak terbaca, salinan belum ada", True, Nothing, False, Nothing, ConfigStartupAction.None)
        ' printers.json tidak ada → dipulihkan hanya dari salinan yang layak dipakai.
        ExpectDecision("tidak ada, salinan layak", False, Nothing, True, Mapped, ConfigStartupAction.RestoreConfig)
        ExpectDecision("tidak ada, salinan kosong", False, Nothing, True, "{}", ConfigStartupAction.None)
        ExpectDecision("tidak ada, salinan tanpa nama printer", False, Nothing, True, "{""CASHIER"":""""}", ConfigStartupAction.None)
        ExpectDecision("tidak ada, salinan rusak", False, Nothing, True, "{""CASHIER"":", ConfigStartupAction.None)
        ExpectDecision("tidak ada, salinan tidak terbaca", False, Nothing, True, Nothing, ConfigStartupAction.None)
        ExpectDecision("keduanya tidak ada", False, Nothing, False, Nothing, ConfigStartupAction.None)
        ' Teks tanpa berkasnya tidak pernah dipakai.
        ExpectDecision("tidak ada, teks salinan tanpa berkas", False, Nothing, False, Mapped, ConfigStartupAction.None)
        ExpectDecision("ada, teks salinan sama tanpa berkas", True, Mapped, False, Mapped, ConfigStartupAction.RefreshBackup)
        ExpectDecision("tidak ada, teks lama tersisa", False, Mapped, True, OtherMapped, ConfigStartupAction.RestoreConfig)
    End Sub

    ' Langkah berkas terhadap dua folder sungguhan: `local` = %LOCALAPPDATA%\GamaPrintAgent (dikosongkan
    ' Setup.exe), `roaming` = %APPDATA%\GamaPrintAgent (tidak dikosongkan).
    Private Sub CheckFileSteps()
        Dim root As String = Path.Combine(Path.GetTempPath(), "gama-config-backup-" & Guid.NewGuid().ToString("N"))
        Try
            Dim localDir As String = Path.Combine(root, "local", "GamaPrintAgent")
            Dim roamingDir As String = Path.Combine(root, "roaming", "GamaPrintAgent")
            Dim config As String = Path.Combine(localDir, "printers.json")
            Dim backup As String = Path.Combine(roamingDir, "printers.backup.json")
            Dim logs As New List(Of String)()
            Dim log As Action(Of String) = AddressOf logs.Add
            Directory.CreateDirectory(localDir)

            ' Agen baru, belum pernah dipetakan: tidak berbuat apa-apa, tidak membuat berkas, tanpa log.
            ExpectAction("keduanya tidak ada", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.None)
            If File.Exists(config) OrElse File.Exists(backup) OrElse Directory.Exists(roamingDir) OrElse logs.Count <> 0 Then
                Throw New InvalidOperationException("Agen yang belum dipetakan membuat berkas atau menulis log.")
            End If

            ' Pemetaan disimpan: Printers.vb menulis printers.json lalu memanggil SaveBackup dengan teks yang sama.
            File.WriteAllText(config, Mapped, New UTF8Encoding(False))
            If Not ConfigBackup.SaveBackup(backup, Mapped, log) Then Throw New InvalidOperationException("Salinan tidak tertulis sesudah simpan.")
            ExpectText("salinan sesudah simpan", File.ReadAllText(backup), Mapped)
            ExpectLastLog("log simpan", logs, "salinan pemetaan printer diperbarui.")
            ExpectNoTemporaryFile(root)

            ' Nyala biasa: sama → tidak berbuat apa-apa, tanpa log baru.
            Dim logCount As Integer = logs.Count
            ExpectAction("nyala biasa", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.None)
            If logs.Count <> logCount Then Throw New InvalidOperationException("Nyala biasa menulis log: " & logs(logs.Count - 1))

            ' Setup.exe dijalankan di atas agen terpasang: folder data dikosongkan, salinan selamat.
            Directory.Delete(localDir, True)
            ExpectAction("sesudah folder data dikosongkan", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.RestoreConfig)
            ExpectText("printers.json pulih", File.ReadAllText(config), Mapped)
            ExpectText("salinan tetap", File.ReadAllText(backup), Mapped)
            ExpectLastLog("log pulih", logs, "printers.json tidak ada - dipulihkan dari salinan (2 peran).")
            Dim restored As Byte() = File.ReadAllBytes(config)
            If restored.Length <> Encoding.UTF8.GetByteCount(Mapped) OrElse restored(0) <> AscW("{"c) Then
                Throw New InvalidOperationException("printers.json hasil pulih bukan UTF-8 tanpa BOM yang sama dengan salinan.")
            End If
            ExpectNoTemporaryFile(root)
            ExpectAction("nyala sesudah pulih", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.None)

            ' printers.json berubah tanpa lewat agen ini (disunting tangan, atau agen 1.5.1 sesudah turun versi):
            ' isinya yang menang, salinan disamakan.
            File.WriteAllText(config, OtherMapped, New UTF8Encoding(False))
            ExpectAction("printers.json berubah", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.RefreshBackup)
            ExpectText("printers.json tidak disentuh", File.ReadAllText(config), OtherMapped)
            ExpectText("salinan disamakan", File.ReadAllText(backup), OtherMapped)
            ExpectLastLog("log disamakan", logs, "salinan pemetaan printer disamakan dengan printers.json.")

            ' Pembaruan dari 1.5.1 lewat Update.exe: printers.json ada, salinan belum pernah dibuat.
            File.Delete(backup)
            ExpectAction("salinan belum ada", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.RefreshBackup)
            ExpectText("salinan dibuat", File.ReadAllText(backup), OtherMapped)

            ' printers.json ber-BOM (Set-Content -Encoding UTF8 di Windows PowerShell): teksnya yang dibandingkan.
            File.WriteAllText(config, OtherMapped, New UTF8Encoding(True))
            ExpectAction("printers.json ber-BOM, teks sama", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.None)

            ' Semua peran sengaja dikosongkan lalu folder data dikosongkan: pemetaan lama TIDAK hidup lagi.
            File.WriteAllText(config, "{}", New UTF8Encoding(False))
            If Not ConfigBackup.SaveBackup(backup, "{}", log) Then Throw New InvalidOperationException("Salinan kosong tidak tertulis.")
            Directory.Delete(localDir, True)
            ExpectAction("pemetaan dikosongkan", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.None)
            If File.Exists(config) Then Throw New InvalidOperationException("Salinan kosong dipulihkan menjadi printers.json.")
            ExpectLastLog("log salinan kosong", logs, "printers.json tidak ada; salinan kosong atau tidak terbaca - tidak ada yang dipulihkan.")

            ' Salinan rusak: tidak dipulihkan, printers.json tidak dibuat.
            File.WriteAllText(backup, "{""CASHIER"":", New UTF8Encoding(False))
            ExpectAction("salinan rusak", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.None)
            If File.Exists(config) Then Throw New InvalidOperationException("Salinan rusak dipulihkan menjadi printers.json.")

            ' printers.json 0 byte (listrik padam sesudah simpan): salinan yang baik dipulihkan, bukan ditimpa.
            File.WriteAllText(backup, Mapped, New UTF8Encoding(False))
            Directory.CreateDirectory(localDir)
            File.WriteAllText(config, "", New UTF8Encoding(False))
            ExpectAction("printers.json 0 byte", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.RestoreConfig)
            If File.ReadAllText(config) <> Mapped Then Throw New InvalidOperationException("printers.json 0 byte tidak dipulihkan dari salinan.")
            If File.ReadAllText(backup) <> Mapped Then Throw New InvalidOperationException("Salinan berubah saat memulihkan printers.json 0 byte.")
            ExpectLastLog("log pulih dari 0 byte", logs, "printers.json tidak terbaca - dipulihkan dari salinan (2 peran).")
            File.Delete(config)

            ' Berkas sementara sisa proses yang mati di tengah tulis tidak menghalangi dan tidak tersisa.
            File.WriteAllText(backup, Mapped, New UTF8Encoding(False))
            Directory.CreateDirectory(localDir)
            File.WriteAllText(config & ".tmp", "{""CASHIER"":""SETENGAH JA", New UTF8Encoding(False))
            ExpectAction("berkas sementara lama", ConfigBackup.SyncAtStartup(config, backup, log), ConfigStartupAction.RestoreConfig)
            ExpectText("printers.json pulih utuh", File.ReadAllText(config), Mapped)
            ExpectNoTemporaryFile(root)

            ' Kegagalan ditelan: folder tujuan tidak bisa dibuat (namanya sudah dipakai sebuah BERKAS).
            Dim blocker As String = Path.Combine(root, "blocker")
            File.WriteAllText(blocker, "x")
            Dim blockedBackup As String = Path.Combine(blocker, "printers.backup.json")
            Dim blockedConfig As String = Path.Combine(blocker, "printers.json")
            If ConfigBackup.SaveBackup(blockedBackup, Mapped, log) Then Throw New InvalidOperationException("Salinan ke jalur buntu dilaporkan tertulis.")
            ExpectLogStart("log salinan gagal", logs, "salinan pemetaan printer GAGAL diperbarui (", ") - pemetaan tetap tersimpan.")
            ExpectAction("salinan gagal disamakan", ConfigBackup.SyncAtStartup(config, blockedBackup, log), ConfigStartupAction.None)
            ExpectLogStart("log samakan gagal", logs, "pemeriksaan salinan pemetaan printer GAGAL (", ") - agen tetap menyala.")
            ExpectAction("pulih ke jalur buntu", ConfigBackup.SyncAtStartup(blockedConfig, backup, log), ConfigStartupAction.None)
            ExpectLogStart("log pulih gagal", logs, "pemeriksaan salinan pemetaan printer GAGAL (", ") - agen tetap menyala.")
            ExpectText("printers.json utuh sesudah kegagalan", File.ReadAllText(config), Mapped)
            ExpectText("salinan utuh sesudah kegagalan", File.ReadAllText(backup), Mapped)
            ExpectText("berkas penghalang utuh", File.ReadAllText(blocker), "x")
            ' Gagal SESUDAH berkas sementara tertulis (nama tujuan sudah dipakai sebuah FOLDER): berkas
            ' sementara dibuang, folder itu tidak disentuh.
            Dim occupied As String = Path.Combine(roamingDir, "occupied.json")
            Directory.CreateDirectory(occupied)
            If ConfigBackup.SaveBackup(occupied, Mapped, log) Then Throw New InvalidOperationException("Salinan ke nama folder dilaporkan tertulis.")
            ExpectLogStart("log salinan ke nama folder", logs, "salinan pemetaan printer GAGAL diperbarui (", ") - pemetaan tetap tersimpan.")
            If Not Directory.Exists(occupied) Then Throw New InvalidOperationException("Folder bernama tujuan salinan hilang.")
            ExpectNoTemporaryFile(root)
            For Each line As String In logs
                If line.Contains(root) OrElse line.Contains("EPSON") Then
                    Throw New InvalidOperationException("Baris log memuat jalur atau nama printer: " & line)
                End If
            Next

            ' Jalur salinan tidak diketahui (AppPaths.ConfigBackupPath = ""): dilewati, tanpa log, tanpa galat.
            logCount = logs.Count
            If ConfigBackup.SaveBackup("", Mapped, log) OrElse ConfigBackup.SaveBackup(Nothing, Mapped, log) OrElse
               ConfigBackup.SaveBackup(backup, Nothing, log) Then
                Throw New InvalidOperationException("Salinan tanpa jalur atau tanpa teks dilaporkan tertulis.")
            End If
            ExpectAction("tanpa jalur salinan", ConfigBackup.SyncAtStartup(config, "", log), ConfigStartupAction.None)
            ExpectAction("tanpa jalur printers.json", ConfigBackup.SyncAtStartup(Nothing, backup, log), ConfigStartupAction.None)
            If logs.Count <> logCount Then Throw New InvalidOperationException("Jalur kosong menulis log: " & logs(logs.Count - 1))

            ' Penulis log yang tidak ada atau yang gagal tidak menggagalkan langkahnya.
            If Not ConfigBackup.SaveBackup(backup, OtherMapped, Nothing) OrElse
               Not ConfigBackup.SaveBackup(backup, Mapped, AddressOf FailingLog) Then
                Throw New InvalidOperationException("Salinan gagal karena penulis log.")
            End If
            ExpectText("salinan sesudah penulis log gagal", File.ReadAllText(backup), Mapped)
            ExpectNoTemporaryFile(root)
        Finally
            Try
                If Directory.Exists(root) Then Directory.Delete(root, True)
            Catch
            End Try
        End Try
    End Sub

    ' Langkah sesudah penulisan atomik gagal (ConfigBackup.RecoverFailedWrite). File.Replace bisa gagal
    ' SESUDAH berkas tujuan lama hilang (Win32 ReplaceFile galat 1176); keadaan itu tidak bisa dibuat
    ' di sini, jadi yang diuji keadaan berkas yang ditinggalkannya.
    Private Sub CheckFailedWriteRecovery()
        Dim root As String = Path.Combine(Path.GetTempPath(), "gama-config-recover-" & Guid.NewGuid().ToString("N"))
        Try
            Directory.CreateDirectory(root)
            Dim target As String = Path.Combine(root, "printers.backup.json")
            Dim temporary As String = target & ".tmp"

            ' Penggantian gagal sesudah tujuan lama hilang: teks baru yang utuh menjadi tujuan.
            File.WriteAllText(temporary, Mapped, New UTF8Encoding(False))
            If Not ConfigBackup.RecoverFailedWrite(temporary, target, True) Then
                Throw New InvalidOperationException("Berkas tujuan yang hilang saat penggantian tidak dipulihkan dari berkas sementara.")
            End If
            ExpectText("tujuan dari berkas sementara", File.ReadAllText(target), Mapped)
            ExpectNoTemporaryFile(root)

            ' Penggantian gagal dan tujuan lama masih ada: tujuan tidak disentuh, berkas sementara dibuang.
            File.WriteAllText(temporary, OtherMapped, New UTF8Encoding(False))
            If ConfigBackup.RecoverFailedWrite(temporary, target, True) Then
                Throw New InvalidOperationException("Penggantian yang gagal dilaporkan berhasil padahal tujuan lama masih ada.")
            End If
            ExpectText("tujuan lama utuh", File.ReadAllText(target), Mapped)
            ExpectNoTemporaryFile(root)

            ' Gagal sebelum berkas sementara dipastikan utuh, tujuan belum pernah ada: berkas sementara
            ' TIDAK dijadikan tujuan (tidak boleh ada berkas tujuan setengah jadi), hanya dibuang.
            File.Delete(target)
            File.WriteAllText(temporary, "{""CASHIER"":""SETENGAH JA", New UTF8Encoding(False))
            If ConfigBackup.RecoverFailedWrite(temporary, target, False) Then
                Throw New InvalidOperationException("Berkas sementara yang mungkin setengah jadi dilaporkan menjadi tujuan.")
            End If
            If File.Exists(target) Then Throw New InvalidOperationException("Berkas sementara yang mungkin setengah jadi dijadikan tujuan.")
            ExpectNoTemporaryFile(root)

            ' Tidak ada yang tersisa untuk diurus: tanpa galat, tanpa berkas baru.
            If ConfigBackup.RecoverFailedWrite(temporary, target, True) OrElse ConfigBackup.RecoverFailedWrite(temporary, target, False) Then
                Throw New InvalidOperationException("Pemulihan tanpa berkas sementara dilaporkan berhasil.")
            End If
            If File.Exists(target) OrElse File.Exists(temporary) Then Throw New InvalidOperationException("Pemulihan tanpa berkas sementara membuat berkas.")

            ' Tujuan hilang dan berkas sementara tidak bisa dijadikan tujuan (nama tujuan dipakai sebuah
            ' FOLDER): berkas sementara dibiarkan, karena hanya di situ teks yang utuh masih ada.
            File.WriteAllText(temporary, Mapped, New UTF8Encoding(False))
            Directory.CreateDirectory(target)
            If ConfigBackup.RecoverFailedWrite(temporary, target, True) Then
                Throw New InvalidOperationException("Berkas sementara dilaporkan menjadi tujuan padahal nama tujuan dipakai folder.")
            End If
            If Not Directory.Exists(target) Then Throw New InvalidOperationException("Folder bernama tujuan hilang.")
            ExpectText("berkas sementara dibiarkan", File.ReadAllText(temporary), Mapped)
        Finally
            Try
                If Directory.Exists(root) Then Directory.Delete(root, True)
            Catch
            End Try
        End Try
    End Sub

    Private Sub FailingLog(text As String)
        Throw New InvalidOperationException("log gagal: " & text)
    End Sub

    Private Sub ExpectDecision(name As String, configExists As Boolean, configText As String,
                               backupExists As Boolean, backupText As String, expected As ConfigStartupAction)
        ExpectAction(name, ConfigBackup.DecideStartupAction(configExists, configText, backupExists, backupText), expected)
    End Sub

    Private Sub ExpectAction(name As String, actual As ConfigStartupAction, expected As ConfigStartupAction)
        If actual <> expected Then
            Throw New InvalidOperationException("Salinan pemetaan, " & name & ": " & actual.ToString() & " != " & expected.ToString())
        End If
    End Sub

    Private Sub ExpectText(name As String, actual As String, expected As String)
        If Not String.Equals(actual, expected, StringComparison.Ordinal) Then
            Throw New InvalidOperationException("Salinan pemetaan, " & name & ": " & actual & " != " & expected)
        End If
    End Sub

    Private Sub ExpectLastLog(name As String, logs As List(Of String), expected As String)
        If logs.Count = 0 Then Throw New InvalidOperationException("Salinan pemetaan, " & name & ": tidak ada baris log.")
        ExpectText(name, logs(logs.Count - 1), expected)
    End Sub

    Private Sub ExpectLogStart(name As String, logs As List(Of String), prefix As String, suffix As String)
        If logs.Count = 0 Then Throw New InvalidOperationException("Salinan pemetaan, " & name & ": tidak ada baris log.")
        Dim last As String = logs(logs.Count - 1)
        If Not last.StartsWith(prefix, StringComparison.Ordinal) OrElse Not last.EndsWith(suffix, StringComparison.Ordinal) Then
            Throw New InvalidOperationException("Salinan pemetaan, " & name & ": " & last)
        End If
    End Sub

    Private Sub ExpectNoTemporaryFile(root As String)
        Dim leftovers As String() = Directory.GetFiles(root, "*.tmp", SearchOption.AllDirectories)
        If leftovers.Length <> 0 Then Throw New InvalidOperationException("Berkas sementara tersisa: " & leftovers(0))
    End Sub
End Module
