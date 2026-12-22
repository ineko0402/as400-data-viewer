using System.Data.Odbc;

internal sealed partial class Viewer
{
    private sealed record MasterSettings(string? CustomerClosingDay, string? CustomerUnavailable,
        string? SupplierTable, Dictionary<string, string>? SupplierColumns,
        string[]? SupplierPrintExcludedCodes, Dictionary<string, string>? SupplierManufacturingCodes,
        MasterExtraColumn[]? CustomerExtraColumns, MasterExtraColumn[]? SupplierExtraColumns,
        MasterPrintLayout? CustomerPrintLayout, MasterPrintLayout? SupplierPrintLayout);

    private async Task ShowMasterAsync(bool customer)
    {
        var settings = ReadSettings();
        var extras = MasterExtras(settings, customer);
        var cached = offlineArchiveMode ? ReadMasterSnapshot(settings, customer) : null;
        var result = cached?.Result;
        if (result is null && !offlineArchiveMode)
            result = await WithSignInAsync(credentials => ReadMaster(customer, settings, extras, credentials));
        if (result is null)
        {
            Send(new { error = offlineArchiveMode ? "保存済みのマスターの控えがありません。" : "サインオンをキャンセルしました。" });
            return;
        }

        rows = result.Rows;
        if (customer) customerReferences = new(result.References, StringComparer.OrdinalIgnoreCase);
        SendMaster(customer, extras.Select(column => column.Label),
            cached is null ? null : $"マスターの控え（{cached.SavedAt.LocalDateTime:yyyy/MM/dd HH:mm} 取得）");
    }

    private async Task RefreshBillingReferencesAsync()
    {
        var settings = ReadSettings();
        var result = await WithSignInAsync(credentials => ReadMaster(true, settings, [], credentials))
            ?? throw new InvalidOperationException("サインオンをキャンセルしました。");
        customerReferences = result.References;
    }

    private static string[] MasterHeaders(bool customer) =>
        customer ? ["コード", "社名", "締日"] : ["仕入先コード", "仕入先名", "生産コード"];

    private void SendMaster(bool customer, IEnumerable<string> extraHeaders, string? message = null, bool columnsSaved = false, bool printLayoutSaved = false)
    {
        exportHeaders = [.. MasterHeaders(customer), .. extraHeaders];
        exportName = customer ? "得意先名一覧表" : "仕入先コード一覧";
        a4LandscapeReport = true;
        var settings = ReadSettings();
        var layout = ReadMasterPrintLayout(settings, customer);
        Send(new { headers = exportHeaders, rows, master = true, supplierMaster = !customer, message,
            columnsSaved, printLayoutSaved, printExcluded = customer ? [] : ReadSupplierPrintExclusions(settings),
            printTitle = exportName, printGroups = layout.Groups, printFontSize = layout.FontSize,
            printRowHeight = layout.RowHeight, printCodeWidth = layout.CodeWidth, printNameWidth = layout.NameWidth,
            printDetailWidth = layout.DetailWidth });
    }

    private sealed record MasterResult(List<string[]> Rows, Dictionary<string, CustomerReference> References);

    private static MasterResult ReadMaster(bool customer, DatabaseSettings settings, MasterExtraColumn[] extras, SignIn? signIn)
    {
        var config = RequireMasters(settings);
        var selection = string.Concat(extras.Select(column => $", \"{SqlIdentifier(column.Field)}\""));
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
            command.CommandText = $"SELECT {Column("Code")}, {Column("Name")}, {SqlIdentifier(config.CustomerClosingDay)}, \"TKNYU\", \"TKNYHI\"{selection} " +
                $"FROM {schema}.{SqlIdentifier(receivables.CustomerTable)} WHERE {status} = ' ' AND {unavailable} = ' '";
        }
        else
        {
            string Column(string key) => ConfiguredColumn(config.SupplierColumns, key);
            var code = Column("Code");
            command.CommandText = $"SELECT {code}, {Column("Name")}{selection} FROM {schema}.{SqlIdentifier(config.SupplierTable)} " +
                $"WHERE {code} <> ' ' AND {Column("Rank")} = ' '";
        }

        connection.Open();
        var fullNames = customer ? ReadCustomerFullNames(connection) : null;
        var manufacturing = customer ? null : ReadManufacturingCodes(settings, connection);
        using var reader = command.ExecuteReader();
        var result = new List<string[]>();
        var references = new Dictionary<string, CustomerReference>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
        {
            var code = CellText(reader, 0).Trim();
            var name = CellText(reader, 1).Trim().Replace('\uE0BE', '㈲');
            var value = customer ? CellText(reader, 2) : manufacturing!.GetValueOrDefault(code, "");
            if (customer && value == "0") value = "";
            if (customer && code.Length > 0)
                references[code] = new CustomerReference(name, fullNames!.GetValueOrDefault(code, ""),
                    value, CellText(reader, 3), CellText(reader, 4));
            var start = customer ? 5 : 2;
            var values = new string[3 + extras.Length];
            values[0] = code;
            values[1] = name;
            values[2] = value;
            for (var index = 0; index < extras.Length; index++)
                values[3 + index] = MasterDisplayValue(reader, start + index, extras[index].Field);
            result.Add(values);
        }

        return new MasterResult(result.OrderBy(row => LedgerMonthlyReport.CodeSortKey(row[0]), StringComparer.Ordinal).ToList(), references);
    }
    private static Dictionary<string, string> ReadCustomerFullNames(OdbcConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = """
            SELECT TRIM("TKBAN"), MIN(TRIM("TKNAM1"))
            FROM "HANDTALIB"."TOKFULL"
            WHERE TRIM("TKBAN") <> '' AND TRIM("TKNAM1") <> ''
            GROUP BY TRIM("TKBAN")
            HAVING COUNT(DISTINCT TRIM("TKNAM1")) = 1
            """;
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
                names[CellText(reader, 0).Trim()] = CellText(reader, 1).Trim().Replace('\uE0BE', '㈲');
        }
        catch (OdbcException ex) when (ex.Errors.Cast<OdbcError>().Any(error =>
            error.SQLState is "42704" or "42S02" or "42501"))
        {
            // Some connections can read TOKMAS but do not have access to TOKFULL.
            names.Clear();
        }
        return names;
    }

    private static string MasterDisplayValue(OdbcDataReader reader, int index, string field)
    {
        try
        {
            if (reader.GetFieldType(index) != typeof(decimal)) return CellText(reader, index);

            // Read Db2 DECIMAL as text so its full precision fits in the displayed value and CSV.
            // Checking IsDBNull first would make ODBC materialize the column as a .NET decimal.
            try { return reader.GetString(index).TrimEnd(); }
            catch (InvalidCastException) when (reader.IsDBNull(index)) { return ""; }
        }
        catch (OverflowException ex)
        {
            throw new InvalidOperationException($"マスターの項目 {field} の値が読み取り可能な範囲を超えています。", ex);
        }
    }
}
