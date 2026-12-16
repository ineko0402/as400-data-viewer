using System.Data.Odbc;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class Viewer
{
    private sealed record MasterExtraColumn(string Field, string Label);
    private sealed record MasterCatalogColumn(string Field, string Description, string Type);

    private static MasterSettings RequireMasters(DatabaseSettings settings) => settings.Masters
        ?? throw new InvalidOperationException("appsettings.Local.json に Masters の設定を追加してください。");

    private static string MasterTable(DatabaseSettings settings, bool customer) =>
        SqlIdentifier(customer ? settings.Receivables?.CustomerTable : RequireMasters(settings).SupplierTable);

    private static MasterExtraColumn[] FixedMasterColumns(DatabaseSettings settings, bool customer)
    {
        var config = RequireMasters(settings);
        var columns = customer ? settings.Receivables?.CustomerColumns : config.SupplierColumns;
        var labels = MasterHeaders(customer);
        return
        [
            new(ConfiguredColumn(columns, "Code"), labels[0]),
            new(ConfiguredColumn(columns, "Name"), labels[1]),
            new(customer ? SqlIdentifier(config.CustomerClosingDay) : "", labels[2])
        ];
    }

    private static MasterExtraColumn[] MasterExtras(DatabaseSettings settings, bool customer)
    {
        var config = RequireMasters(settings);
        var fixedColumns = FixedMasterColumns(settings, customer);
        return ((customer ? config.CustomerExtraColumns : config.SupplierExtraColumns) ?? [])
            .Where(column => !fixedColumns.Any(fixedColumn =>
                string.Equals(column.Field?.Trim(), fixedColumn.Field, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(column.Label?.Trim(), fixedColumn.Label, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
    }

    private static bool IsCustomerMaster(JsonElement request) => request.GetProperty("masterType").GetString() switch
    {
        "customers" => true,
        "suppliers" => false,
        _ => throw new ArgumentException("得意先マスターか仕入先マスターを指定してください。")
    };

    private async Task ShowMasterColumnsAsync(JsonElement request)
    {
        var customer = IsCustomerMaster(request);
        var settings = ReadSettings();
        var catalog = await WithSignInAsync(signIn => ReadMasterCatalog(settings, customer, signIn));
        if (catalog is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        Send(new
        {
            masterColumns = catalog.Select(column => new { field = column.Field, description = column.Description, type = column.Type }),
            fixedColumns = FixedMasterColumns(settings, customer)
                .Select(column => new { field = column.Field, label = column.Label }),
            configuredColumns = MasterExtras(settings, customer)
                .Select(column => new { field = column.Field, label = column.Label }),
            table = $"{settings.Schema}.{MasterTable(settings, customer)}"
        });
    }

    private static List<MasterCatalogColumn> ReadMasterCatalog(DatabaseSettings settings, bool customer, SignIn? signIn)
    {
        var table = MasterTable(settings, customer);
        var schema = SqlIdentifier(settings.Schema);
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        // Both names have already passed SqlIdentifier. Returning bounded text keeps the
        // IBM i driver from having to transfer the catalog's native column types.
        command.CommandText = $"""
            SELECT CAST(COALESCE(TRIM(SYSTEM_COLUMN_NAME), '') AS CHAR(10)),
                   CAST(COALESCE(COLUMN_NAME, '') AS CHAR(128)),
                   CAST(COALESCE(COLUMN_TEXT, '') AS CHAR(128)),
                   CAST(COALESCE(DATA_TYPE, '') AS CHAR(32))
            FROM QSYS2.SYSCOLUMNS
            WHERE (TABLE_SCHEMA = '{schema}' OR SYSTEM_TABLE_SCHEMA = '{schema}')
              AND (TABLE_NAME = '{table}' OR SYSTEM_TABLE_NAME = '{table}')
            ORDER BY ORDINAL_POSITION
            """;
        var stage = "ODBC接続";
        var result = new List<MasterCatalogColumn>();
        try
        {
            connection.Open();
            stage = "カタログSQLの実行";
            using var reader = command.ExecuteReader();
            stage = "カタログの行の取得";
            while (reader.Read())
            {
                stage = "列名の読み取り";
                var field = reader.GetString(0).TrimEnd();
                if (field.Length == 0) field = reader.GetString(1).TrimEnd();
                stage = $"{field} の説明・型の読み取り";
                result.Add(new MasterCatalogColumn(field, reader.GetString(2).TrimEnd(), reader.GetString(3).TrimEnd()));
                stage = "カタログの行の取得";
            }
        }
        catch (OverflowException ex)
        {
            throw new InvalidOperationException($"{schema}.{table} の列定義を取得できませんでした（{stage}で数値が範囲外）。", ex);
        }
        if (result.Count == 0)
            throw new InvalidOperationException($"{schema}.{table} の列定義を取得できませんでした。");
        return result;
    }

    private async Task SaveMasterColumnsAsync(JsonElement request)
    {
        var customer = IsCustomerMaster(request);
        var extras = request.GetProperty("columns").Deserialize<MasterExtraColumn[]>(
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new ArgumentException("表示する項目を指定してください。");
        var snapshot = File.ReadAllText(LocalSettingsPath);
        var settings = ParseSettings(snapshot);
        var fixedColumns = FixedMasterColumns(settings, customer);
        var fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var labels = new HashSet<string>(MasterHeaders(customer), StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < extras.Length; i++)
        {
            var entry = extras[i] ?? throw new ArgumentException("項目の指定が無効です。");
            var field = SqlIdentifier(entry.Field?.Trim());
            var label = entry.Label?.Trim() ?? "";
            if (label.Length == 0 || label.Any(char.IsControl))
                throw new ArgumentException($"{field} の表示名を入力してください。");
            if (fixedColumns.Any(column => string.Equals(field, column.Field, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException($"{field} は常に表示される項目です。");
            if (!fields.Add(field) || !labels.Add(label))
                throw new ArgumentException("列名と表示名は重複しないように指定してください。");
            extras[i] = new MasterExtraColumn(field, label);
        }

        var result = await WithSignInAsync(signIn => ReadMaster(customer, settings, extras, signIn));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        var root = JsonNode.Parse(snapshot)!.AsObject();
        root["Masters"]![customer ? "CustomerExtraColumns" : "SupplierExtraColumns"] =
            JsonSerializer.SerializeToNode(extras);
        ReplaceLocalSettings(snapshot, root);

        rows = result.Rows;
        if (customer) customerReferences = result.References;
        SendMaster(customer, extras.Select(column => column.Label), "表示項目を保存しました。", columnsSaved: true);
    }

    private static void ReplaceLocalSettings(string snapshot, JsonObject root)
    {
        using (File.Open(LocalSettingsPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            if (!string.Equals(File.ReadAllText(LocalSettingsPath), snapshot, StringComparison.Ordinal))
                throw new IOException("設定ファイルは別の操作で更新されました。項目を読み込み直してください。");

            var temp = LocalSettingsPath + ".tmp";
            try
            {
                File.WriteAllText(temp, root.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                }) + Environment.NewLine);
                File.Replace(temp, LocalSettingsPath, LocalSettingsPath + ".bak");
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
