' Gama Print Agent — Targeting printer per-role
'
' Aplikasi VB.NET lama TIDAK punya targeting (SetDefaultPrinter = stub kosong; semua ke default Windows).
' Ini infrastruktur BARU: peta role→nama printer dari printers.json (di %LOCALAPPDATA%\GamaPrintAgent; per-PC).
' - Nota PowerPacks (teks, hanya bisa cetak ke DEFAULT) → WithRolePrinter ganti default Windows sesaat (P/Invoke).
' - Label QR (PrintDocument) → AKAN set PrinterSettings.PrinterName = Resolve(role) langsung (Family B; belum di-wire).
' Fallback: role tak dipetakan / printers.json tak ada → pakai default Windows (perilaku sekarang; tes VM tetap jalan).

Option Strict On
Option Explicit On

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Runtime.InteropServices
Imports System.Drawing.Printing
Imports Newtonsoft.Json

Module Printers

    Private _map As Dictionary(Of String, String) = Nothing
    Private ReadOnly ConfigLock As New Object()

    Private Function Map() As Dictionary(Of String, String)
        SyncLock ConfigLock
            If _map IsNot Nothing Then Return _map
            Dim m As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Try
                Dim path As String = AppPaths.ConfigPath()
                If File.Exists(path) Then
                    ' Pembaca yang SAMA dengan penilai salinan (ConfigBackup.ParseRoleMap, DA-45); Nothing = tidak terbaca.
                    Dim d As Dictionary(Of String, String) = ConfigBackup.ParseRoleMap(File.ReadAllText(path))
                    If d IsNot Nothing Then m = d
                End If
            Catch
                ' abaikan parse/IO error → peta kosong → fallback default Windows
            End Try
            _map = m
            Return _map
        End SyncLock
    End Function

    ' Nama printer Windows utk role, atau "" bila tak dipetakan (→ caller pakai default Windows).
    Public Function Resolve(role As String) As String
        If String.IsNullOrEmpty(role) Then Return ""
        Dim name As String = Nothing
        If Map().TryGetValue(role, name) AndAlso Not String.IsNullOrEmpty(name) Then Return name
        Return ""
    End Function

    Public Function Installed() As List(Of String)
        Dim r As New List(Of String)()
        Try
            For Each p As String In PrinterSettings.InstalledPrinters
                r.Add(p)
            Next
        Catch
        End Try
        Return r
    End Function

    Public Function CurrentDefault() As String
        Try
            Return New PrinterSettings().PrinterName
        Catch
            Return ""
        End Try
    End Function

    ' Ringkasan config utk log saat start (apakah printers.json kebaca + peta role).
    Public Function ConfigSummary() As String
        Dim dir As String = AppPaths.DataDir()
        Dim path As String = AppPaths.ConfigPath()
        Dim parts As New List(Of String)()
        For Each role As String In New String() {"CASHIER", "DELIVERY", "QRLABEL", "REPORT"}
            Dim n As String = Resolve(role)
            parts.Add(role & "=" & If(n = "", "(default)", n))
        Next
        Return "Config dir : " & dir & Environment.NewLine &
               "printers.json: " & If(File.Exists(path), "FOUND", "TIDAK ADA") & "  |  " & String.Join("  ", parts) & Environment.NewLine &
               "Default printer: " & CurrentDefault()
    End Function

    ' JSON utk GET /printers: daftar printer terpasang + peta role saat ini + default Windows.
    Public Function StatusJson() As String
        Dim roles As New Dictionary(Of String, Object)()
        For Each role As String In New String() {"CASHIER", "DELIVERY", "QRLABEL", "REPORT"}
            Dim n As String = Resolve(role)
            roles(role) = If(n = "", Nothing, CObj(n))
        Next
        Dim obj As New Dictionary(Of String, Object) From {
            {"ok", True},
            {"installed", Installed()},
            {"roles", roles},
            {"default", CurrentDefault()}
        }
        Return JsonConvert.SerializeObject(obj)
    End Function

    ' Tulis printers.json dari body JSON (dict role→nama printer) — POST /printers/config.
    ' Nilai kosong/absen = role tak dipetakan. Nilai non-kosong WAJIB printer terpasang. Reset cache map.
    Public Function SaveConfig(body As String) As String
        Dim incoming As Dictionary(Of String, String) = Nothing
        Try
            incoming = JsonConvert.DeserializeObject(Of Dictionary(Of String, String))(body)
        Catch
            Return JsonConvert.SerializeObject(New Dictionary(Of String, Object) From {{"ok", False}, {"error", "BAD_PAYLOAD"}, {"message", "JSON tidak valid."}})
        End Try
        If incoming Is Nothing Then
            Return JsonConvert.SerializeObject(New Dictionary(Of String, Object) From {{"ok", False}, {"error", "BAD_PAYLOAD"}, {"message", "Payload kosong."}})
        End If

        Dim installedSet As New HashSet(Of String)(Installed(), StringComparer.OrdinalIgnoreCase)
        Dim outMap As New Dictionary(Of String, String)()
        For Each role As String In New String() {"CASHIER", "DELIVERY", "QRLABEL", "REPORT"}
            Dim name As String = Nothing
            If incoming.TryGetValue(role, name) AndAlso Not String.IsNullOrWhiteSpace(name) Then
                name = name.Trim()
                If Not installedSet.Contains(name) Then
                    Return JsonConvert.SerializeObject(New Dictionary(Of String, Object) From {{"ok", False}, {"error", "PRINTER_NOT_FOUND"}, {"message", "Printer '" & name & "' tidak terpasang."}})
                End If
                outMap(role) = name
            End If
        Next

        Try
            Dim path As String = AppPaths.ConfigPath()
            Dim json As String = JsonConvert.SerializeObject(outMap, Formatting.Indented)
            ' Tulis ATOMIK (tmp → replace) di bawah ConfigLock yang sama dgn Map() → cegah torn-read
            ' oleh cetak konkuren + cegah file korup bila crash di tengah tulis.
            SyncLock ConfigLock
                Dim tmp As String = path & ".tmp"
                File.WriteAllText(tmp, json)
                If File.Exists(path) Then
                    File.Replace(tmp, path, Nothing)
                Else
                    File.Move(tmp, path)
                End If
                _map = Nothing   ' invalidasi cache → cetak berikutnya pakai config baru
                RefreshConfigBackup(json)   ' DA-45: salinan di luar folder pemasangan; gagal = satu baris log, balasan tetap ok
            End SyncLock
            Return JsonConvert.SerializeObject(New Dictionary(Of String, Object) From {{"ok", True}})
        Catch ex As Exception
            Return JsonConvert.SerializeObject(New Dictionary(Of String, Object) From {{"ok", False}, {"error", "WRITE_FAILED"}, {"message", ex.Message}})
        End Try
    End Function

    ' Set SATU peran di printers.json tanpa mengubah peran lain (MERGE, bukan replace).
    ' Dipakai auto-map setelah pemasangan printer (PrinterSetup). Atomik (tmp→replace) + reset cache.
    Public Sub SetRole(role As String, printerName As String)
        If String.IsNullOrEmpty(role) Then Return
        SyncLock ConfigLock
            ' Muat map saat ini LANGSUNG dari file (bukan cache _map yang mungkin basi).
            Dim m As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            Try
                Dim cur As String = AppPaths.ConfigPath()
                If File.Exists(cur) Then
                    Dim d As Dictionary(Of String, String) = ConfigBackup.ParseRoleMap(File.ReadAllText(cur))
                    If d IsNot Nothing Then m = d
                End If
            Catch
                ' file korup/tak terbaca → mulai dari map kosong (kita hanya set 1 peran, aman)
            End Try

            If String.IsNullOrWhiteSpace(printerName) Then
                m.Remove(role)
            Else
                m(role) = printerName.Trim()
            End If

            Dim path As String = AppPaths.ConfigPath()
            Dim json As String = JsonConvert.SerializeObject(m, Formatting.Indented)
            Dim tmp As String = path & ".tmp"
            File.WriteAllText(tmp, json)
            If File.Exists(path) Then
                File.Replace(tmp, path, Nothing)
            Else
                File.Move(tmp, path)
            End If
            _map = Nothing   ' invalidasi cache → cetak berikutnya pakai config baru
            RefreshConfigBackup(json)   ' DA-45: salinan ikut diperbarui; gagal = satu baris log, peran tetap tersimpan
        End SyncLock
    End Sub

    ' ── Salinan printers.json di %APPDATA%\GamaPrintAgent (DA-45 papan gamapos-go-2 `board-desktop-app`, P-1202) ──
    ' Setup.exe yang dijalankan di atas agen terpasang mengosongkan %LOCALAPPDATA%\GamaPrintAgent, termasuk
    ' printers.json. Aturan dan langkah berkasnya di ConfigBackup.vb; di sini hanya jalur, kunci, dan log.

    ' Dipanggil SEKALI di Program.Main oleh agen pertama, sebelum pendengar HTTP mulai dan sebelum
    ' printers.json dibaca: printers.json tidak ada + salinan layak dipakai → dipulihkan; printers.json
    ' ada → isinya yang menang, salinan disamakan. Tidak pernah melempar galat: agen tetap menyala.
    Public Sub SyncConfigBackupAtStartup()
        Try
            SyncLock ConfigLock
                ConfigBackup.SyncAtStartup(AppPaths.ConfigPath(), AppPaths.ConfigBackupPath(), AddressOf LogConfig)
                _map = Nothing   ' peta dibaca ulang dari berkas yang (mungkin) baru dipulihkan
            End SyncLock
        Catch
        End Try
    End Sub

    ' Dipanggil di bawah ConfigLock sesudah printers.json BERHASIL ditulis. Tidak pernah melempar galat:
    ' salinan yang gagal ditulis tidak boleh menggagalkan penyimpanan pemetaan atau mengubah balasan HTTP.
    Private Sub RefreshConfigBackup(json As String)
        Try
            ConfigBackup.SaveBackup(AppPaths.ConfigBackupPath(), json, AddressOf LogConfig)
        Catch
        End Try
    End Sub

    ' Baris log berawalan tetap "Config: " (pola "Update: " di Updater.vb). Hanya jumlah peran dan
    ' jenis galat; tidak ada isi nota.
    Private Sub LogConfig(text As String)
        Try
            Console.WriteLine(DateTime.Now.ToString("HH:mm:ss") & " Config: " & text)
        Catch
        End Try
    End Sub

    <DllImport("winspool.drv", CharSet:=CharSet.Auto, SetLastError:=True)>
    Private Function SetDefaultPrinter(<MarshalAs(UnmanagedType.LPTStr)> name As String) As Boolean
    End Function

    ' Jalankan body() dgn default printer Windows di-set ke printer role, lalu dikembalikan.
    ' Role tak dipetakan → jalankan apa adanya (default sekarang). Dipakai utk nota PowerPacks.
    ' body() dijalankan SINKRON (mis. RunSta yg join) → default tetap ter-set selama cetak, baru dikembalikan.
    Private ReadOnly PrintLock As New Object()

    Public Sub WithRolePrinter(role As String, body As Action)
        SyncLock PrintLock   ' serialize pencetakan → lindungi default printer Windows global dari race antar-request
            Dim target As String = Resolve(role)
            If String.IsNullOrEmpty(target) Then
                body()
                Return
            End If
            ' Validasi printer target ADA → jangan cetak diam-diam ke printer SALAH.
            If Not PrinterInstalled(target) Then
                Throw New Exception("PRINTER_NOT_FOUND: printer '" & target & "' (role " & role & ") tidak terpasang.")
            End If
            Dim prev As String = CurrentDefault()
            WriteRestoreMarker(prev)   ' catat default lama → dipulihkan saat startup bila proses mati di tengah
            Dim switched As Boolean = SetDefaultPrinter(target)
            If Not switched Then
                ClearRestoreMarker()
                Throw New Exception("PRINTER_SET_FAILED: gagal set default printer ke '" & target & "'.")
            End If
            Console.WriteLine("   targeting role '" & role & "' → '" & target & "' | default skrg='" & CurrentDefault() & "' (sebelumnya '" & prev & "')")
            Try
                body()
            Finally
                If Not String.IsNullOrEmpty(prev) Then
                    If Not SetDefaultPrinter(prev) Then Console.WriteLine("WARN: gagal kembalikan default printer ke " & prev)
                End If
                ClearRestoreMarker()
            End Try
        End SyncLock
    End Sub

    ' Serialize sembarang aksi cetak (mis. label QR / test yg set PrinterName sendiri, tak lewat default
    ' Windows) di bawah lock yg sama → cegah dua PrintDocument.Print() konkuren saat request paralel.
    Public Sub Serialize(body As Action)
        SyncLock PrintLock
            body()
        End SyncLock
    End Sub

    Private Function PrinterInstalled(name As String) As Boolean
        For Each p As String In PrinterSettings.InstalledPrinters
            If String.Equals(p, name, StringComparison.OrdinalIgnoreCase) Then Return True
        Next
        Return False
    End Function

    Private Function RestoreMarkerPath() As String
        Return AppPaths.RestoreMarkerPath()
    End Function

    Private Sub WriteRestoreMarker(prev As String)
        Try
            File.WriteAllText(RestoreMarkerPath(), If(prev, ""))
        Catch
        End Try
    End Sub

    Private Sub ClearRestoreMarker()
        Try
            Dim p As String = RestoreMarkerPath()
            If File.Exists(p) Then File.Delete(p)
        Catch
        End Try
    End Sub

    ' Dipanggil di Main() startup: bila proses sebelumnya mati saat cetak (default printer belum
    ' dikembalikan), pulihkan dari penanda agar default printer user tidak berubah permanen.
    Public Sub RestoreDefaultPrinterIfNeeded()
        Try
            Dim p As String = RestoreMarkerPath()
            If Not File.Exists(p) Then Return
            Dim prev As String = File.ReadAllText(p).Trim()
            If Not String.IsNullOrEmpty(prev) Then
                SetDefaultPrinter(prev)
                Console.WriteLine("Pulihkan default printer ke '" & prev & "' (proses sebelumnya mati saat cetak).")
            End If
            File.Delete(p)
        Catch
        End Try
    End Sub

End Module
