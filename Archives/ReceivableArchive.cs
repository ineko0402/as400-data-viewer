using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

internal sealed partial class Viewer
{
    private static string ArchiveSourceMarker => Path.Combine(LedgerDirectory, "legacy-archive-source");
    private static string ArchiveSourceKey(DatabaseSettings settings) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new[] { settings.Dsn, settings.Schema })));

    private static string ArchivePath(string kind)
    {
        var folder = LedgerDirectory;
        if (File.Exists(ArchiveSourceMarker))
        {
            string key;
            try { key = ArchiveSourceKey(ReadSettings()); }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or JsonException)
            { key = "unconfigured"; }
            if (!string.Equals(key, File.ReadAllText(ArchiveSourceMarker), StringComparison.Ordinal))
                folder = Path.Combine(folder, "archives", key);
        }
        return Path.Combine(folder, $"{kind}-archive.sqlite3");
    }
    private static string ArchiveKind(JsonElement request) => request.GetProperty("archiveKind").GetString() switch
    {
        "receivables" => "receivables",
        "payables" => "payables",
        "orders" => "orders",
        "purchases" => "purchases",
        _ => throw new ArgumentException("控えの種類を指定してください。")
    };
    private static string ArchiveLabel(string kind) => kind switch
    {
        "receivables" => "売掛残", "payables" => "買掛残", "orders" => "受注残", _ => "発注残"
    };

    private static SqliteConnection OpenReceivableArchive(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path, Mode = mode, Pooling = false
        }.ToString());
        connection.Open();
        return connection;
    }

    private sealed record ReceivableArchiveInfo(string Start, string End, string SavedAt, long Count, long Bytes);
    private sealed record ReceivableArchiveEstimate(long Count, long Bytes, string Start, string End);

    private static (DateOnly Start, DateOnly End) ArchivePeriod()
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var month = new DateOnly(today.Year, today.Month, 1);
        return (month.AddMonths(-2), month.AddMonths(1).AddDays(-1));
    }

    private static string ArchiveDate(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static ReceivableArchiveInfo ReadArchiveInfo(SqliteConnection connection, string path)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT start_date, end_date, saved_at, row_count FROM snapshot";
        using var reader = command.ExecuteReader();
        if (!reader.Read()) throw new IOException("売掛残の控えに取得情報がありません。");
        return new(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetInt64(3),
            new FileInfo(path).Length);
    }

    private void ShowArchiveInfo(string kind, string? message = null)
    {
        var (start, end) = ArchivePeriod();
        ReceivableArchiveInfo? info = null;
        var path = ArchivePath(kind);
        if (File.Exists(path))
        {
            using var connection = OpenReceivableArchive(path, SqliteOpenMode.ReadOnly);
            info = ReadArchiveInfo(connection, path);
        }
        Send(new { archiveInfo = true, snapshot = info, start = ArchiveDate(start), end = ArchiveDate(end), message });
    }

    private async Task EstimateReceivableArchiveAsync(string kind)
    {
        var result = await WithSignInAsync(signIn =>
        {
            var (start, end) = ArchivePeriod();
            var settings = ReadSettings();
            using var connection = CreateConnection(settings.Dsn!, signIn);
            connection.Open();
            using var countCommand = CreateArchiveQuery(kind, connection, settings, start, end, countOnly: true);
            var count = long.Parse(Convert.ToString(countCommand.ExecuteScalar(), CultureInfo.InvariantCulture)!, CultureInfo.InvariantCulture);
            using var sample = CreateArchiveQuery(kind, connection, settings, start, end);
            sample.CommandText += " FETCH FIRST 100 ROWS ONLY";
            var sizes = ReadArchiveRows(kind, sample).Select(row => JsonSerializer.SerializeToUtf8Bytes(row.Cells).Length).ToList();
            // Allow for database pages, indexes and the saved customer names.
            var bytes = (long)Math.Ceiling(65536 + count * ((sizes.Count == 0 ? 256 : sizes.Average()) * 1.25 + 128));
            return new ReceivableArchiveEstimate(count, bytes, ArchiveDate(start), ArchiveDate(end));
        });
        Send(result is null ? new { error = "サインオンをキャンセルしました。" } : (object)new { archiveEstimate = result });
    }

    private async Task SaveReceivableArchiveAsync(string kind)
    {
        var result = await WithSignInAsync(signIn =>
        {
            var (start, end) = ArchivePeriod();
            var settings = ReadSettings();
            using var source = CreateConnection(settings.Dsn!, signIn);
            source.Open();
            SaveArchiveSnapshot(source, settings, kind, start, end);
            return new object();
        });
        if (result is null) Send(new { error = "サインオンをキャンセルしました。" });
        else ShowArchiveInfo(kind, $"{ArchiveLabel(kind)}の控えを保存しました。");
    }

    private static void SaveArchiveSnapshot(System.Data.Odbc.OdbcConnection source, DatabaseSettings settings,
        string kind, DateOnly start, DateOnly end)
    {
        var schema = SqlIdentifier(settings.Schema);
        var customers = kind is "payables" or "purchases"
            ? settings.Masters?.SupplierColumns is null ? [] : ReadSupplierDirectory(source, settings)
            : settings.Receivables is { } customerConfig ? ReadCustomerMaster(source, schema, customerConfig) : [];
        using var sales = CreateArchiveQuery(kind, source, settings, start, end);
        var destination = ArchivePath(kind);
        var folder = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(folder);
        var temp = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".sqlite3");
        try
        {
            WriteReceivableArchive(temp, ReadArchiveRows(kind, sales), customers, start, end);
            File.Move(temp, destination, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static void WriteReceivableArchive(string path, IEnumerable<ArchiveRow> sales, List<string[]> customers,
        DateOnly start, DateOnly end)
    {
        using var database = OpenReceivableArchive(path, SqliteOpenMode.ReadWriteCreate);
        using var transaction = database.BeginTransaction();
        using var command = database.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            CREATE TABLE sales (code TEXT NOT NULL, sale_date TEXT NOT NULL, qn TEXT NOT NULL, cells TEXT NOT NULL);
            CREATE TABLE customers (code TEXT NOT NULL, name TEXT NOT NULL, PRIMARY KEY (code, name));
            CREATE TABLE snapshot (start_date TEXT, end_date TEXT, saved_at TEXT, row_count INTEGER);
            """;
        command.ExecuteNonQuery();
        command.CommandText = "INSERT OR IGNORE INTO customers VALUES ($code, $name)";
        var code = command.Parameters.Add("$code", SqliteType.Text);
        var name = command.Parameters.Add("$name", SqliteType.Text);
        foreach (var customer in customers)
        {
            code.Value = customer[0];
            name.Value = customer[1];
            command.ExecuteNonQuery();
        }

        command.Parameters.Clear();
        command.CommandText = "INSERT INTO sales VALUES ($code, $date, $qn, $cells)";
        code = command.Parameters.Add("$code", SqliteType.Text);
        var date = command.Parameters.Add("$date", SqliteType.Text);
        var qn = command.Parameters.Add("$qn", SqliteType.Text);
        var cells = command.Parameters.Add("$cells", SqliteType.Text);
        long count = 0;
        foreach (var row in sales)
        {
            code.Value = row.Code;
            date.Value = row.Date;
            var rawQn = row.Qn.Trim();
            qn.Value = int.TryParse(rawQn, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                ? number.ToString(CultureInfo.InvariantCulture) : rawQn;
            cells.Value = JsonSerializer.Serialize(row.Cells);
            command.ExecuteNonQuery();
            count++;
        }

        command.Parameters.Clear();
        command.CommandText = """
            CREATE INDEX sales_by_date ON sales(sale_date);
            CREATE INDEX sales_by_qn ON sales(qn);
            CREATE INDEX sales_by_customer ON sales(code, sale_date);
            INSERT INTO snapshot VALUES ($start, $end, $saved, $count);
            """;
        command.Parameters.AddWithValue("$start", ArchiveDate(start));
        command.Parameters.AddWithValue("$end", ArchiveDate(end));
        command.Parameters.AddWithValue("$saved", DateTimeOffset.Now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$count", count);
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    private async Task SearchReceivableArchiveAsync(JsonElement request)
    {
        string Read(string key) => request.GetProperty(key).GetString()?.Trim() ?? "";
        var kind = ArchiveKind(request);
        var query = Read("archiveCustomer");
        var number = Read("archiveNumber");
        var qn = Read("qn");
        var start = Read("start");
        var end = Read("end");
        if (start.Length > 0) start = ArchiveDate(ParseSearchDate(request, "start"));
        if (end.Length > 0) end = ArchiveDate(ParseSearchDate(request, "end"));
        if (end.Length > 0 && string.CompareOrdinal(start, end) > 0)
            throw new ArgumentException("終了日は開始日以降を指定してください。");
        if (qn.Length > 0 && (qn.Length > 6 || !qn.All(char.IsAsciiDigit)))
            throw new ArgumentException("QNは6桁以内の数字で指定してください。");

        await ShowArchivedRowsAsync(kind, query, qn, number, start, end);
    }

    private async Task ShowArchivedRowsAsync(string kind, string query, string qn, string number, string start, string end,
        bool exactNumber = false)
    {
        var result = await Task.Run(() => ReadReceivableArchive(kind, query, qn, number, start, end, exactNumber));
        rows = result.Rows;
        var party = kind is "payables" or "purchases" ? "仕入先" : "得意先";
        exportHeaders = kind == "receivables"
            ? [.. ArchiveHeaders(kind), party + "コード", party + "名"]
            : [.. ArchiveHeaders(kind), party + "名"];
        exportName = ArchiveLabel(kind) + "の控え";
        Send(new { headers = exportHeaders, rows, sales = kind == "receivables", truncated = result.Truncated });
    }

    private static (List<string[]> Rows, bool Truncated) ReadReceivableArchive(string kind, string query, string qn, string number, string start, string end, bool exactNumber = false)
    {
        const int maxRows = 10000;
        var path = ArchivePath(kind);
        if (!File.Exists(path))
            throw new InvalidOperationException("保存済みの控えがありません。AS400に接続できるときに控えを保存してください。");

        using var connection = OpenReceivableArchive(path, SqliteOpenMode.ReadOnly);
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT code, name FROM customers";
        var customers = new List<string[]>();
        using (var reader = command.ExecuteReader())
            while (reader.Read()) customers.Add([reader.GetString(0), reader.GetString(1)]);
        var names = customers.ToLookup(item => item[0], item => item[1], StringComparer.OrdinalIgnoreCase);
        var filters = new List<string>();
        if (query.Length > 0)
        {
            var codes = FindMasterCodes(customers, query);
            if (codes.Length == 0) codes = [query.Normalize(System.Text.NormalizationForm.FormKC).ToUpperInvariant()];
            var parameters = codes.Select((code, index) => command.Parameters.AddWithValue("$code" + index, code).ParameterName);
            filters.Add($"code COLLATE NOCASE IN ({string.Join(", ", parameters)})");
        }
        if (qn.Length > 0)
        {
            // AS400 supplies a numeric QN, usually without the input's leading zeroes.
            filters.Add("qn=$qn");
            command.Parameters.AddWithValue("$qn", int.Parse(qn, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture));
        }
        if (number.Length > 0)
        {
            var index = kind switch { "receivables" => 1, "payables" => 1, "orders" => 4, _ => 0 };
            var field = $"json_extract(cells, '$[{index}]')";
            filters.Add(exactNumber ? $"TRIM({field}) = $number" : $"INSTR(UPPER({field}), UPPER($number)) > 0");
            command.Parameters.AddWithValue("$number", number);
        }
        if (start.Length > 0)
        {
            filters.Add("sale_date >= $start");
            command.Parameters.AddWithValue("$start", start);
        }
        if (end.Length > 0)
        {
            filters.Add("sale_date <= $end");
            command.Parameters.AddWithValue("$end", end);
        }
        command.CommandText = "SELECT code, cells FROM sales" +
            (filters.Count > 0 ? $" WHERE {string.Join(" AND ", filters)}" : "") +
            $" ORDER BY sale_date DESC, code, qn, rowid LIMIT {maxRows + 1}";
        var rows = new List<string[]>();
        using var sales = command.ExecuteReader();
        while (sales.Read())
        {
            if (rows.Count == maxRows) return (rows, true);
            var code = sales.GetString(0);
            var cells = JsonSerializer.Deserialize<string[]>(sales.GetString(1))
                ?? throw new IOException("控えの明細を読み込めませんでした。");
            var name = string.Join(" / ", names[code]);
            rows.Add(kind == "receivables" ? [.. cells, code, name] : [.. cells, name]);
        }

        return (rows, false);
    }
}
