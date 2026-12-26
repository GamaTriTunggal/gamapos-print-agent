' Salinan pemetaan printer di luar folder pemasangan (papan gamapos-go-2 `board-desktop-app`
' butir DA-45; temuan P-1202 register repo Go).
'
' Mengapa ada: printers.json berada di %LOCALAPPDATA%\GamaPrintAgent, folder yang juga akar
' pemasangan Velopack. Setup.exe yang dijalankan di atas agen yang sudah terpasang (versi lebih
' lama, sama, atau lebih baru) MENGOSONGKAN folder itu, sehingga pemetaan peran → printer hilang
' dan toko harus memetakan printer lagi (terbukti tiga kali di mesin uji Windows 11). Folder
' %APPDATA%\GamaPrintAgent (tempat device-id) tidak dikosongkan Setup.exe; pembaruan otomatis
' lewat Update.exe tidak menghapus apa pun.
'
' Rancangan: letak printers.json TETAP. Yang ditambah hanya SALINANNYA di
' %APPDATA%\GamaPrintAgent\printers.backup.json (AppPaths.ConfigBackupPath):
'   - tiap kali printers.json berhasil disimpan, salinan diperbarui (Printers.vb);
'   - saat agen pertama menyala: printers.json tidak ada (atau tidak terbaca sebagai pemetaan) +
'     salinan layak dipakai → dipulihkan; printers.json ada dan terbaca → isinya yang menang dan
'     salinan disamakan; selain itu tidak berbuat apa-apa.
' Salinan hanya memuat nama printer per peran — tidak ada isi nota atau data pelanggan. jobs, logs,
' setup, catalog, debug.flag, dan penanda pulih default printer TIDAK disalin.
'
' Modul ini tidak mengenal AppPaths, Console, atau printer: keputusannya fungsi murni, dan langkah
' berkasnya menerima jalur + penulis log dari pemanggil. Karena itu teruji di ci/SchemaGateTests
' (.NET 8) terhadap berkas sungguhan di folder sementara — berbagi berkas, pola UpdateGate.vb.
' Tidak ada fungsi Friend di sini yang melempar galat ke pemanggil: salinan yang gagal ditulis tidak
' pernah menggagalkan penyimpanan pemetaan, dan agen tetap menyala seperti biasa.
Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports Newtonsoft.Json

' Apa yang dilakukan agen pertama saat menyala terhadap printers.json dan salinannya.
Friend Enum ConfigStartupAction
    None            ' tidak berbuat apa-apa
    RestoreConfig   ' printers.json tidak ada atau tidak terbaca, salinan layak dipakai → salinan menjadi printers.json
    RefreshBackup   ' printers.json ada → isinya yang menang; salinan belum ada atau berbeda → disamakan
End Enum

Module ConfigBackup

    ' SATU pembaca teks pemetaan (peran → nama printer), dipakai Printers.vb untuk printers.json dan
    ' di sini untuk menilai salinan. Nothing = teks tidak terbaca sebagai pemetaan (JSON rusak, bukan
    ' objek, nilai bukan teks, atau dua kunci yang hanya berbeda huruf besar/kecil). Kunci peran
    ' dicocokkan tanpa membedakan huruf besar/kecil, seperti sejak 1.0.0.
    Friend Function ParseRoleMap(text As String) As Dictionary(Of String, String)
        If text Is Nothing Then Return Nothing
        Try
            Dim parsed As Dictionary(Of String, String) = JsonConvert.DeserializeObject(Of Dictionary(Of String, String))(text)
            If parsed Is Nothing Then Return Nothing
            Return New Dictionary(Of String, String)(parsed, StringComparer.OrdinalIgnoreCase)
        Catch
            Return Nothing
        End Try
    End Function

    ' "Layak dipakai" untuk memulihkan: terbaca oleh pembaca yang sama dengan printers.json DAN
    ' memetakan paling sedikit satu peran ke nama printer. Salinan `{}` (semua peran sengaja
    ' dikosongkan) tidak dipulihkan: tanpa printers.json hasilnya sudah sama, yaitu printer utama Windows.
    Friend Function IsUsableBackup(text As String) As Boolean
        Return MappedRoleCount(ParseRoleMap(text)) > 0
    End Function

    Private Function MappedRoleCount(roles As Dictionary(Of String, String)) As Integer
        If roles Is Nothing Then Return 0
        Dim count As Integer = 0
        For Each entry As KeyValuePair(Of String, String) In roles
            If Not String.IsNullOrWhiteSpace(entry.Key) AndAlso Not String.IsNullOrWhiteSpace(entry.Value) Then count += 1
        Next
        Return count
    End Function

    ' Keputusan saat agen pertama menyala. Murni: faktanya (ada/tidaknya berkas dan teksnya)
    ' dikumpulkan SyncAtStartup. configText Nothing padahal berkasnya ada = isinya tidak diketahui →
    ' tidak berbuat apa-apa. backupText Nothing padahal berkasnya ada = salinan tidak terbaca →
    ' dianggap berbeda (ditulis ulang) bila printers.json ada, dan tidak layak dipakai bila tidak ada.
    ' printers.json yang ADA tetapi tidak terbaca sebagai pemetaan (0 byte sesudah listrik padam, JSON
    ' rusak) diperlakukan agen sebagai "tanpa pemetaan" (Printers.Map). Teks begitu TIDAK pernah
    ' disalin ke salinan; bila salinannya layak dipakai, salinan itu dipulihkan, sama seperti saat
    ' printers.json tidak ada. Pemetaan yang sengaja dikosongkan (`{}`) terbaca, jadi tetap menang.
    Friend Function DecideStartupAction(configExists As Boolean, configText As String,
                                        backupExists As Boolean, backupText As String) As ConfigStartupAction
        If configExists Then
            If configText Is Nothing Then Return ConfigStartupAction.None
            If ParseRoleMap(configText) Is Nothing Then
                If backupExists AndAlso IsUsableBackup(backupText) Then Return ConfigStartupAction.RestoreConfig
                Return ConfigStartupAction.None
            End If
            If Not backupExists Then Return ConfigStartupAction.RefreshBackup
            If Not String.Equals(configText, backupText, StringComparison.Ordinal) Then Return ConfigStartupAction.RefreshBackup
            Return ConfigStartupAction.None
        End If
        If backupExists AndAlso IsUsableBackup(backupText) Then Return ConfigStartupAction.RestoreConfig
        Return ConfigStartupAction.None
    End Function

    ' Langkah berkas saat agen pertama menyala (dipanggil Printers.SyncConfigBackupAtStartup, sebelum
    ' pendengar HTTP mulai dan sebelum printers.json dibaca siapa pun). Mengembalikan tindakan yang
    ' BERHASIL dijalankan; kegagalan apa pun = satu baris log + None, tanpa melempar galat.
    Friend Function SyncAtStartup(configPath As String, backupPath As String, log As Action(Of String)) As ConfigStartupAction
        Try
            If String.IsNullOrEmpty(configPath) OrElse String.IsNullOrEmpty(backupPath) Then Return ConfigStartupAction.None
            Dim configExists As Boolean = File.Exists(configPath)
            Dim backupExists As Boolean = File.Exists(backupPath)
            Dim configText As String = Nothing
            Dim backupText As String = Nothing
            ' printers.json ada tetapi tidak terbaca → galat ditangkap di bawah: tidak berbuat apa-apa.
            If configExists Then configText = File.ReadAllText(configPath)
            If backupExists Then
                Try
                    backupText = File.ReadAllText(backupPath)
                Catch
                    backupText = Nothing
                End Try
            End If

            Select Case DecideStartupAction(configExists, configText, backupExists, backupText)
                Case ConfigStartupAction.RestoreConfig
                    WriteAtomic(configPath, backupText)
                    Emit(log, "printers.json " & If(configExists, "tidak terbaca", "tidak ada") & " - dipulihkan dari salinan (" &
                              MappedRoleCount(ParseRoleMap(backupText)).ToString(Globalization.CultureInfo.InvariantCulture) & " peran).")
                    Return ConfigStartupAction.RestoreConfig
                Case ConfigStartupAction.RefreshBackup
                    WriteAtomic(backupPath, configText)
                    Emit(log, "salinan pemetaan printer disamakan dengan printers.json.")
                    Return ConfigStartupAction.RefreshBackup
                Case Else
                    If Not configExists AndAlso backupExists Then
                        Emit(log, "printers.json tidak ada; salinan kosong atau tidak terbaca - tidak ada yang dipulihkan.")
                    End If
                    Return ConfigStartupAction.None
            End Select
        Catch ex As Exception
            Emit(log, "pemeriksaan salinan pemetaan printer GAGAL (" & Describe(ex) & ") - agen tetap menyala.")
            Return ConfigStartupAction.None
        End Try
    End Function

    ' Dipanggil sesudah printers.json BERHASIL disimpan: salinan ditulis dengan teks yang sama.
    ' False = salinan tidak ditulis (satu baris log); pemanggil tidak mengubah apa pun karenanya.
    Friend Function SaveBackup(backupPath As String, text As String, log As Action(Of String)) As Boolean
        Try
            If String.IsNullOrEmpty(backupPath) OrElse text Is Nothing Then Return False
            WriteAtomic(backupPath, text)
            Emit(log, "salinan pemetaan printer diperbarui.")
            Return True
        Catch ex As Exception
            Emit(log, "salinan pemetaan printer GAGAL diperbarui (" & Describe(ex) & ") - pemetaan tetap tersimpan.")
            Return False
        End Try
    End Function

    ' Tulis ATOMIK: berkas sementara di folder tujuan yang sama, lalu ganti. Tidak pernah ada berkas
    ' tujuan setengah jadi. Gagal di tengah = berkas tujuan lama (atau tidak ada) tetap seperti semula,
    ' dengan satu pengecualian yang ditangani RecoverFailedWrite: penggantian yang gagal SESUDAH berkas
    ' tujuan lama hilang.
    Private Sub WriteAtomic(target As String, text As String)
        Dim folder As String = Path.GetDirectoryName(target)
        If Not String.IsNullOrEmpty(folder) Then Directory.CreateDirectory(folder)
        Dim temporary As String = target & ".tmp"
        ' True hanya sesudah berkas sementara tertulis UTUH dan berkas tujuan lama akan diganti.
        Dim replacing As Boolean = False
        Try
            File.WriteAllText(temporary, text, New UTF8Encoding(False))
            replacing = File.Exists(target)
            If replacing Then
                File.Replace(temporary, target, Nothing)
            Else
                File.Move(temporary, target)
            End If
        Catch
            If RecoverFailedWrite(temporary, target, replacing) Then Return
            Throw
        End Try
    End Sub

    ' Dipanggil WriteAtomic saat langkahnya gagal; tidak pernah melempar galat. True = berkas tujuan
    ' kini berisi teks baru (penulisan berhasil lewat jalan kedua).
    '
    ' File.Replace tanpa nama berkas cadangan bisa gagal SESUDAH berkas tujuan lama hilang (Win32
    ' ReplaceFile, galat 1176 ERROR_UNABLE_TO_MOVE_REPLACEMENT): tujuan tidak ada lagi dan teks baru
    ' masih bernama sementara. Membuang berkas sementara pada keadaan itu berarti tidak ada salinan sama
    ' sekali. Maka: `replacing` (berkas sementara sudah UTUH) + tujuan tidak ada → berkas sementara
    ' dijadikan tujuan; bila itu pun gagal, berkas sementara DIBIARKAN (satu-satunya teks yang utuh;
    ' penulisan berikutnya menimpanya). Selain itu berkas sementara dibuang. Berkas sementara yang
    ' mungkin setengah jadi (`replacing` False) tidak pernah dijadikan tujuan.
    Friend Function RecoverFailedWrite(temporary As String, target As String, replacing As Boolean) As Boolean
        Dim targetLost As Boolean = False
        Try
            targetLost = replacing AndAlso File.Exists(temporary) AndAlso Not File.Exists(target)
            If targetLost Then
                File.Move(temporary, target)
                Return True
            End If
        Catch
        End Try
        If targetLost Then Return False
        Try
            If File.Exists(temporary) Then File.Delete(temporary)
        Catch
        End Try
        Return False
    End Function

    ' Galat untuk log: jenis + kode saja. Teks galat berkas memuat jalur (nama pengguna Windows).
    Private Function Describe(ex As Exception) As String
        Return ex.GetType().Name & " 0x" & ex.HResult.ToString("X8", Globalization.CultureInfo.InvariantCulture)
    End Function

    Private Sub Emit(log As Action(Of String), text As String)
        If log Is Nothing Then Return
        Try
            log.Invoke(text)
        Catch
        End Try
    End Sub

End Module
