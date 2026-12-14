using System.Data.Odbc;
using System.Text;

internal sealed partial class Viewer
{
    private async Task ShowSupplierSuggestionsAsync()
    {
        var settings = ReadSettings();
        if (settings.Masters?.SupplierColumns is null)
        {
            Send(new { supplierSuggestions = Array.Empty<string[]>() });
            return;
        }

        var suggestions = await WithSignInAsync(signIn =>
        {
            using var connection = CreateConnection(settings.Dsn!, signIn);
            connection.Open();
            return ReadSupplierDirectory(connection, settings)
                .OrderBy(row => LedgerMonthlyReport.CodeSortKey(row[0]), StringComparer.Ordinal).ToList();
        });
        Send(new { supplierSuggestions = suggestions });
    }

    private static List<string[]> ReadSupplierDirectory(OdbcConnection connection, DatabaseSettings settings)
    {
        var config = RequireMasters(settings);
        string Column(string key) => ConfiguredColumn(config.SupplierColumns, key);
        var code = Column("Code");
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = $"SELECT {code}, {Column("Name")} " +
            $"FROM {SqlIdentifier(settings.Schema)}.{MasterTable(settings, false)} " +
            $"WHERE {code} <> ' ' AND {Column("Rank")} = ' '";
        using var reader = command.ExecuteReader();
        var suppliers = new List<string[]>();
        while (reader.Read())
            suppliers.Add([CellText(reader, 0).Trim(), CellText(reader, 1).Trim().Replace('\uE0BE', '㈲')]);
        return suppliers;
    }

    private static string[] ResolveSupplierCodes(OdbcConnection connection, DatabaseSettings settings, string term)
    {
        if (settings.Masters?.SupplierColumns is not null)
        {
            var matches = FindMasterCodes(ReadSupplierDirectory(connection, settings), term);
            if (matches.Length > 0) return matches;
        }

        var code = term.Normalize(NormalizationForm.FormKC);
        // Numeric codes can still be searched when a supplier is absent from the current master.
        if (code.All(char.IsAsciiDigit)) return [code];
        if (settings.Masters?.SupplierColumns is null)
            throw new InvalidOperationException("仕入先名で検索するには仕入先マスターの接続設定が必要です。");
        return [];
    }
    private static string SupplierSearchFilter(OdbcCommand command, OdbcConnection connection,
        DatabaseSettings settings, string field, string supplier, string term)
    {
        if (supplier.Length == 0 && term.Length == 0) return "";
        var codes = supplier.Length > 0 ? [supplier] : ResolveSupplierCodes(connection, settings, term);
        if (codes.Length == 0) return "1 = 0";
        foreach (var code in codes)
            command.Parameters.Add("supplier", OdbcType.VarChar, 64).Value = code;
        return $"{field} IN ({string.Join(", ", codes.Select(_ => "?"))})";
    }
}
