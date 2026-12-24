using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record BusinessBackup(List<CustomerProfile>? Customers,
        AddressBookImport.Snapshot? AddressBook, List<LedgerRow>? Receivables,
        Dictionary<string, string>? SupplierCodes, string? SupplierCodeSeed,
        string[]? SupplierPrintExclusions, Dictionary<string, string>? SupplierConfiguredCodes, LedgerPreferences? ReceivablePreferences = null);
    private sealed record AutoBusinessBackup(int BackupVersion, BusinessBackup Business);
    private sealed record EnvironmentPackage(int Version, DatabaseSettings Settings, JsonElement? EnvelopeLayout, BusinessBackup? Business);

    private static readonly JsonSerializerOptions TransferJson = new() { WriteIndented = true };
    private static string SupplierCodeSeedPath => Path.Combine(AppContext.BaseDirectory, "SupplierManufacturingCodes.Local.tsv");

    private static BusinessBackup ReadBusinessBackup(DatabaseSettings? settings)
    {
        var supplierPath = settings is null ? null : ManufacturingCodesPath(settings);
        return new(File.Exists(CustomerProfilesPath) ? ReadCustomerProfiles() : null,
            File.Exists(AddressBookPath) ? ReadSavedAddressBook() : null,
            File.Exists(LedgerPath) ? ReadLedger().Rows : null,
            File.Exists(supplierPath) ? ReadManufacturingOverrides(supplierPath!) : null,
            File.Exists(SupplierCodeSeedPath) ? File.ReadAllText(SupplierCodeSeedPath) : null,
            settings?.Masters?.SupplierPrintExcludedCodes, settings?.Masters?.SupplierManufacturingCodes,
            File.Exists(LedgerPreferencesPath) ? ReadLedgerPreferences() : null);
    }

    private static void SaveStartupBusinessBackup()
    {
        DatabaseSettings? settings = null;
        if (File.Exists(LocalSettingsPath))
        {
            try { settings = ReadSettings(); }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
        }

        var data = ReadBusinessBackup(settings);
        if (data is { Customers: null, AddressBook: null, Receivables: null, SupplierCodes: null, SupplierCodeSeed: null,
            SupplierPrintExclusions: null, SupplierConfiguredCodes: null, ReceivablePreferences: null }) return;
        var folder = Path.Combine(LedgerDirectory, "business-backups");
        Directory.CreateDirectory(folder);
        using var updateLock = File.Open(Path.Combine(folder, "backup.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new AutoBusinessBackup(1, data), TransferJson);
        var latest = Directory.EnumerateFiles(folder, "business-*.json").OrderDescending(StringComparer.Ordinal).FirstOrDefault();
        if (latest is not null && File.ReadAllBytes(latest).AsSpan().SequenceEqual(bytes)) return;
        WritePortableFile(Path.Combine(folder, $"business-{DateTime.Now:yyyyMMdd-HHmmss-fffffff}.json"), bytes);
    }

    private static void WritePortableFile(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, bytes);
            if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
            else File.Move(temp, path);
        }
        finally { File.Delete(temp); }
    }

    private void ExportEnvironment(JsonElement request)
    {
        var settings = ReadSettings();
        var includeBusiness = request.GetProperty("business").GetBoolean();
        var layout = request.GetProperty("envelopeLayout");
        var package = new EnvironmentPackage(1, settings,
            layout.ValueKind == JsonValueKind.Object ? layout : null, includeBusiness ? ReadBusinessBackup(settings) : null);
        using var dialog = new SaveFileDialog { Title = "環境設定をエクスポート", Filter = "JSON (*.json)|*.json",
            DefaultExt = "json", AddExtension = true, FileName = $"as400-environment-{DateTime.Now:yyyyMMdd}.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) { Send(new { environmentTransfer = "キャンセルしました。" }); return; }
        var reserved = BusinessPaths(settings).Append(LocalSettingsPath).Select(Path.GetFullPath);
        if (reserved.Contains(Path.GetFullPath(dialog.FileName), StringComparer.OrdinalIgnoreCase))
            throw new InvalidOperationException("アプリの保存ファイルと別の名前を選んでください。");
        WritePortableFile(dialog.FileName, JsonSerializer.SerializeToUtf8Bytes(package, TransferJson));
        Send(new { environmentTransfer = "移行用ファイルを保存しました。" });
    }

    private static string[] BusinessPaths(DatabaseSettings settings) =>
        [CustomerProfilesPath, AddressBookPath, LedgerPath, ManufacturingCodesPath(settings), SupplierCodeSeedPath, LedgerPreferencesPath];

    private void ImportEnvironment(JsonElement request)
    {
        using var dialog = new OpenFileDialog { Title = "環境設定をインポート", Filter = "JSON (*.json)|*.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) { Send(new { environmentTransfer = "キャンセルしました。" }); return; }
        if (new FileInfo(dialog.FileName).Length > 128 * 1024 * 1024)
            throw new InvalidOperationException("移行用JSONのサイズが上限を超えています。");
        using var document = JsonDocument.Parse(File.ReadAllBytes(dialog.FileName));
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("AS400データ閲覧の移行用JSONまたは自動バックアップを選んでください。");
        var backupOnly = root.TryGetProperty("BackupVersion", out _);
        var includeBusiness = request.GetProperty("business").GetBoolean();
        EnvironmentPackage? package = null;
        BusinessBackup? data;
        DatabaseSettings settings;
        if (backupOnly)
        {
            var backup = root.Deserialize<AutoBusinessBackup>();
            if (backup?.BackupVersion != 1 || backup.Business is null || !includeBusiness)
                throw new InvalidOperationException("自動バックアップを取り込むには「業務データを含める」を選んでください。");
            data = backup.Business;
            settings = ReadSettings();
            if (settings.Masters is { } masters)
            {
                settings = settings with { Masters = masters with {
                    SupplierPrintExcludedCodes = data.SupplierPrintExclusions ?? masters.SupplierPrintExcludedCodes,
                    SupplierManufacturingCodes = data.SupplierConfiguredCodes ?? masters.SupplierManufacturingCodes
                } };
            }
        }
        else
        {
            package = root.Deserialize<EnvironmentPackage>();
            if (package?.Version != 1 || package.Settings is null)
                throw new InvalidOperationException("AS400データ閲覧の移行用JSON v1を選んでください。");
            settings = package.Settings;
            data = includeBusiness ? package.Business : null;
            if (data is null && includeBusiness)
                throw new InvalidOperationException("移行用JSONに業務データがありません。「業務データを含める」を外してください。");
        }
        var settingsBytes = JsonSerializer.SerializeToUtf8Bytes(settings, TransferJson);
        settings = ParseSettings(System.Text.Encoding.UTF8.GetString(settingsBytes));
        if (settings.Schema is not null) SqlIdentifier(settings.Schema);
        if (package?.EnvelopeLayout is { ValueKind: not JsonValueKind.Object })
            throw new InvalidOperationException("封筒印刷設定を読み込めませんでした。");

        var paths = BusinessPaths(settings);
        var files = new List<(string Path, byte[] Bytes, string Label)>();
        Add(paths[0], data?.Customers, "得意先情報");
        Add(paths[1], data?.AddressBook, "送付先住所録");
        Add(paths[2], data?.Receivables, "未入金台帳");
        Add(paths[3], data?.SupplierCodes, "仕入先の生産コード");
        if (data?.SupplierCodeSeed is string seed)
        {
            _ = ParseManufacturingCodes(seed);
            files.Add((paths[4], System.Text.Encoding.UTF8.GetBytes(seed), "仕入先の生産コード（初期値）"));
        }
        Add(LedgerPreferencesPath, data?.ReceivablePreferences, "未入金台帳の設定");
        if (files.Any(item => File.Exists(item.Path)))
            throw new InvalidOperationException("移行先に同じ種類の業務データが存在します。設定だけの取り込みに切り替えるか、未登録のPCで取り込んでください。");

        var current = File.Exists(LocalSettingsPath) ? File.ReadAllBytes(LocalSettingsPath) : null;
        string business = files.Count > 0 ? string.Join("、", files.Select(item => item.Label)) : "なし";
        var answer = MessageBox.Show(this,
            $"ODBCデータソース名：{settings.Dsn}\nライブラリー：{settings.Schema}\n業務データ：{business}\n\n" +
            (backupOnly ? "現在の接続先で業務データを復元します。仕入先の設定が含まれる場合は反映し、変更前の設定を .bak に保存します。" :
                current is null ? "接続設定を作成します。" : "接続設定を入れ替え、変更前の設定を .bak に保存します。"),
            "取り込み内容の確認", MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (answer != DialogResult.OK) { Send(new { environmentTransfer = "キャンセルしました。" }); return; }

        Directory.CreateDirectory(LedgerDirectory);
        using var settingsLock = File.Open(LocalSettingsPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var profileLock = File.Open(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var addressLock = File.Open(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var ledgerLock = LockLedger();
        using var supplierLock = File.Open(paths[3] + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        if (File.Exists(LocalSettingsPath) != (current is not null) ||
            current is not null && !File.ReadAllBytes(LocalSettingsPath).AsSpan().SequenceEqual(current))
            throw new InvalidOperationException("確認後に接続設定が変更されました。取り込みをやり直してください。");

        if (!backupOnly && !File.Exists(ArchiveSourceMarker))
        {
            // Legacy archives remain associated with the previous connection.
            var previousKey = "";
            if (current is not null)
            {
                try { previousKey = ArchiveSourceKey(ParseSettings(System.Text.Encoding.UTF8.GetString(current))); }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException) { }
            }
            WritePortableFile(ArchiveSourceMarker, System.Text.Encoding.ASCII.GetBytes(previousKey));
        }

        var written = new List<string>();
        try
        {
            foreach (var file in files)
            {
                var staged = file.Path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.WriteAllBytes(staged, file.Bytes);
                    File.Move(staged, file.Path);
                    written.Add(file.Path);
                }
                finally { File.Delete(staged); }
            }
            WritePortableFile(LocalSettingsPath, settingsBytes);
        }
        catch
        {
            foreach (var file in written) File.Delete(file);
            throw;
        }

        if (!backupOnly)
        {
            signIn = null;
            signInFromStore = false;
            signInDsn = null;
            customerReferences.Clear();
        }
        Send(new { environmentTransfer = backupOnly ? "自動バックアップを復元しました。" :
                $"DSN「{settings.Dsn}」の設定を取り込みました。「接続を確認」を押してください。",
            envelopeLayout = package?.EnvelopeLayout, environmentImported = !backupOnly });

        void Add<T>(string path, T? value, string label) where T : class
        {
            if (value is not null) files.Add((path, JsonSerializer.SerializeToUtf8Bytes(value, TransferJson), label));
        }
    }
}
