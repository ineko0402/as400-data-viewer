using System.Data.Odbc;

internal sealed partial class Viewer
{
    private sealed record MasterSettings(string? CustomerClosingDay, string? CustomerUnavailable,
        string? SupplierTable, Dictionary<string, string>? SupplierColumns,
        string[]? ExcludedSupplierCodes, Dictionary<string, string>? SupplierManufacturingCodes);

    private async Task ShowMasterAsync(bool customer)
    {
        var result = await WithSignInAsync(credentials => ReadMaster(customer, credentials));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result;
        SendMaster(customer);
    }

    private void SendMaster(bool customer, string? message = null)
    {
        exportHeaders = customer ? ["コード", "社名", "締日"] : ["仕入先コード", "仕入先名", "生産コード"];
        exportName = customer ? "得意先名一覧表" : "仕入先コード一覧";
        a4LandscapeReport = true;
        Send(new { headers = exportHeaders, rows, master = true, supplierMaster = !customer, message, printTitle = exportName, printGroups = customer ? 8 : 4 });
    }

    private static List<string[]> ReadMaster(bool customer, SignIn? signIn)
    {
        var settings = ReadSettings();
        var config = settings.Masters ??
            throw new InvalidOperationException("appsettings.Local.json に Masters の設定を追加してください。");
        var schema = SqlIdentifier(settings.Schema);
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;

        if (customer)
        {
            var receivables = settings.Receivables ??
                throw new InvalidOperationException("売掛残と共通の得意先マスター設定が必要です。");
            string Column(string key) => ConfiguredColumn(receivables.CustomerColumns, key);
            var status = Column("Status");
            var unavailable = SqlIdentifier(config.CustomerUnavailable);
            command.CommandText = $"SELECT {Column("Code")}, {Column("Name")}, {SqlIdentifier(config.CustomerClosingDay)} " +
                $"FROM {schema}.{SqlIdentifier(receivables.CustomerTable)} WHERE {status} = ' ' AND {unavailable} = ' '";
        }
        else
        {
            string Column(string key) => ConfiguredColumn(config.SupplierColumns, key);
            var code = Column("Code");
            command.CommandText = $"SELECT {code}, {Column("Name")} FROM {schema}.{SqlIdentifier(config.SupplierTable)} " +
                $"WHERE {code} <> ' ' AND {Column("Rank")} = ' '";
        }

        var excluded = new HashSet<string>((config.ExcludedSupplierCodes ?? []).Select(code => code.Trim()),
            StringComparer.OrdinalIgnoreCase);
        var manufacturing = customer ? null : ReadManufacturingCodes(settings);

        connection.Open();
        using var reader = command.ExecuteReader();
        var result = new List<string[]>();
        while (reader.Read())
        {
            var code = CellText(reader, 0).Trim();
            if (!customer && excluded.Contains(code)) continue;
            var name = CellText(reader, 1).Trim().Replace('\uE0BE', '㈲');
            var value = customer ? CellText(reader, 2) : manufacturing!.GetValueOrDefault(code, "");
            if (customer && value == "0") value = "";
            result.Add([code, name, value]);
        }

        return result.OrderBy(row => LedgerMonthlyReport.CodeSortKey(row[0]), StringComparer.Ordinal).ToList();
    }
}
