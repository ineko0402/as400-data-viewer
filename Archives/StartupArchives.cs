using System.Data.Odbc;
using System.Globalization;
using Microsoft.Data.Sqlite;
using System.Text.Json;

internal sealed partial class Viewer
{
    private bool offlineArchiveMode;
    private static readonly string[] StartupArchiveKinds = ["receivables", "payables", "orders", "purchases"];
    private static bool HasStartupArchive() => StartupArchiveKinds.Any(kind => File.Exists(ArchivePath(kind)));

    private static bool ArchiveSavedToday(string kind, DateTime today)
    {
        var path = ArchivePath(kind);
        if (!File.Exists(path)) return false;
        try
        {
            using var database = OpenReceivableArchive(path, SqliteOpenMode.ReadOnly);
            var savedAt = ReadArchiveInfo(database, path).SavedAt;
            return DateTimeOffset.TryParse(savedAt, CultureInfo.InvariantCulture, DateTimeStyles.None, out var saved)
                && saved.LocalDateTime.Date == today;
        }
        catch (Exception ex) when (ex is SqliteException or IOException)
        {
            // A missing or unreadable snapshot can be rebuilt.
            return false;
        }
    }

    private async Task InitializeArchivesAsync(bool reconnect)
    {
        string? backupError = null;
        if (!reconnect)
        {
            try { SaveStartupBusinessBackup(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            { backupError = "業務データの自動バックアップに失敗しました。"; }
        }
        try
        {
            var settings = ReadSettings();
            var cached = ReadMasterSnapshot(settings, true);
            if (cached is not null) customerReferences = new(cached.Result.References, StringComparer.OrdinalIgnoreCase);
            ReadSavedSignIn(settings.Dsn!);
            var credentials = signIn;
            var failures = reconnect
                ? await WithSignInAsync(signIn => RefreshStartupArchives(settings, signIn))
                : await Task.Run(() => RefreshStartupArchives(settings, credentials));
            offlineArchiveMode = failures is null;
            var message = failures?.Count > 0
                ? $"控えの更新に失敗しました（{string.Join("、", failures)}）。前回の控えを保持しています。"
                : null;
            var refreshed = ReadMasterSnapshot(settings, true);
            if (refreshed is not null) customerReferences = new(refreshed.Result.References, StringComparer.OrdinalIgnoreCase);
            Send(new { archiveConnection = true, offline = offlineArchiveMode, available = HasStartupArchive(),
                message = string.Join(" ", new[] { message, backupError }.Where(item => item is not null)) });
        }
        catch (Exception ex) when (ex is OdbcException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException)
        {
            offlineArchiveMode = true;
            Send(new { archiveConnection = true, offline = true, available = HasStartupArchive(), message = "AS400に接続できないため、保存済みの控えを使用します。" + (backupError ?? "") });
        }
    }

    private static List<string> RefreshStartupArchives(DatabaseSettings settings, SignIn? credentials)
    {
        using var connection = CreateConnection(settings.Dsn!, credentials);
        connection.ConnectionTimeout = 5;
        connection.Open();

        var failures = new List<string>();
        var today = DateTime.Today;
        var (start, end) = ArchivePeriod();
        FileStream updateLock;
        try
        {
            Directory.CreateDirectory(LedgerDirectory);
            updateLock = File.Open(Path.Combine(LedgerDirectory, "startup-archive.lock"),
                FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }
        catch (IOException ex) when ((ex.HResult & 0xffff) is 32 or 33)
        {
            // A second app instance is already updating the same snapshots.
            return failures;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return StartupArchiveKinds.Select(ArchiveLabel).ToList();
        }

        using (updateLock)
        {
            RefreshStartupMasters(settings, credentials, today, failures);
            foreach (var kind in StartupArchiveKinds)
            {
                try
                {
                    if (ArchiveSavedToday(kind, today)) continue;
                    SaveArchiveSnapshot(connection, settings, kind, start, end);
                }
                catch (Exception ex) when (ex is OdbcException or SqliteException or
                    IOException or UnauthorizedAccessException or InvalidOperationException or ArithmeticException)
                {
                    failures.Add(ArchiveLabel(kind));
                }
            }
        }
        return failures;
    }

    private async Task<bool> TrySearchStartupArchiveAsync(string? action, JsonElement request)
    {
        var kind = action switch
        {
            "receivables" => "receivables", "payables" => "payables",
            "search" or "order-lookup" => "orders", "purchase-lookup" => "purchases", _ => null
        };
        if (kind is null) return false;

        string Term(string key) => request.TryGetProperty(key, out var value) ? value.GetString()?.Trim() ?? "" : "";
        var supplier = kind is "payables" or "purchases";
        var party = Term(supplier ? "supplier" : "customer");
        if (party.Length == 0) party = Term(supplier ? "supplierTerm" : "customerTerm");
        var start = Term("start");
        var end = Term("end");
        var qn = Term("qn");
        var number = Term(kind == "purchases" ? "purchaseNumber" : "orderNumber");
        if (kind is "receivables" or "payables" || start.Length > 0 && end.Length > 0)
        {
            var first = kind == "purchases" ? ParsePurchaseDate(start)!.Value : ParseSearchDate(request, "start");
            var last = kind == "purchases" ? ParsePurchaseDate(end)!.Value : ParseSearchDate(request, "end");
            if (last < first) throw new ArgumentException("終了日は開始日以降を指定してください。");
        }
        if (party.Length == 0 && qn.Length == 0 && number.Length == 0 && start.Length == 0 && end.Length == 0)
            throw new ArgumentException("検索条件を入力してください。");
        if (qn.Length > 0 && (qn.Length > 6 || !qn.All(char.IsAsciiDigit)))
            throw new ArgumentException("QNは6桁以内の数字で指定してください。");
        if (kind == "purchases" && (start.Length > 0 || end.Length > 0) && Term("dateField") != "HTNOKI")
            throw new ArgumentException("発注残の控えで期間を指定する場合は、日付の種類を「納期」にしてください。");
        rows = [];
        await ShowArchivedRowsAsync(kind, party, qn, number, start, end, exactNumber: kind == "purchases");
        return true;
    }
}
