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

    private static MasterExtraColumn[] MasterExtras(MasterSettings config, bool customer) =>
        (customer ? config.CustomerExtraColumns : config.SupplierExtraColumns) ?? [];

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
            configuredColumns = MasterExtras(RequireMasters(settings), customer)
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
        command.CommandText = """
            SELECT SYSTEM_COLUMN_NAME, COLUMN_NAME, COLUMN_TEXT, DATA_TYPE
            FROM QSYS2.SYSCOLUMNS
            WHERE (TABLE_SCHEMA = ? OR SYSTEM_TABLE_SCHEMA = ?)
              AND (TABLE_NAME = ? OR SYSTEM_TABLE_NAME = ?)
            ORDER BY ORDINAL_POSITION
            """;
        foreach (var value in new[] { schema, schema, table, table })
            command.Parameters.Add("name", OdbcType.VarChar, 128).Value = value;
        connection.Open();
        using var reader = command.ExecuteReader();
        var result = new List<MasterCatalogColumn>();
        while (reader.Read())
        {
            var field = CellText(reader, 0);
            if (field.Length == 0) field = CellText(reader, 1);
            result.Add(new MasterCatalogColumn(field, CellText(reader, 2), CellText(reader, 3)));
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
        var fields = new HashSet<string>(StringComparer.Ordinal);
        var labels = new HashSet<string>(MasterHeaders(customer), StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < extras.Length; i++)
        {
            var entry = extras[i] ?? throw new ArgumentException("項目の指定が無効です。");
            var field = SqlIdentifier(entry.Field?.Trim());
            var label = entry.Label?.Trim() ?? "";
            if (label.Length == 0 || label.Any(char.IsControl))
                throw new ArgumentException($"{field} の表示名を入力してください。");
            if (!fields.Add(field) || !labels.Add(label))
                throw new ArgumentException("列名と表示名は重複しないように指定してください。");
            extras[i] = new MasterExtraColumn(field, label);
        }

        var snapshot = File.ReadAllText(LocalSettingsPath);
        var settings = ParseSettings(snapshot);
        var result = await WithSignInAsync(signIn => ReadMaster(customer, settings, extras, signIn));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        var root = JsonNode.Parse(snapshot)!.AsObject();
        root["Masters"]![customer ? "CustomerExtraColumns" : "SupplierExtraColumns"] =
            JsonSerializer.SerializeToNode(extras);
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

        rows = result;
        SendMaster(customer, extras.Select(column => column.Label), "表示項目を保存しました。", columnsSaved: true);
    }
}
