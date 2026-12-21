using System.Data.Odbc;
using System.Text;
using System.Text.RegularExpressions;

internal sealed partial class Viewer
{
    private async Task ShowCustomerSuggestionsAsync()
    {
        if (ReadSettings().Receivables is null)
        {
            Send(new { customerSuggestions = Array.Empty<string[]>() });
            return;
        }
        var suggestions = await WithSignInAsync(ReadCustomerSuggestions);
        if (suggestions is null)
        {
            Send(new { customerSuggestionsCancelled = true });
            return;
        }
        Send(new { customerSuggestions = suggestions });
    }

    private static List<string[]> ReadCustomerSuggestions(SignIn? credentials)
    {
        var settings = ReadSettings();
        using var connection = CreateConnection(settings.Dsn!, credentials);
        connection.Open();
        return ReadCustomerMaster(connection, settings.Schema, settings.Receivables!)
            .OrderBy(row => LedgerMonthlyReport.CodeSortKey(row[0]), StringComparer.Ordinal).ToList();
    }

    private static List<string[]> ReadCustomerMaster(OdbcConnection connection, string? schema, ReceivableSettings master)
    {
        string Column(string key) => ConfiguredColumn(master.CustomerColumns, key);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = $"SELECT {Column("Code")}, {Column("Name")} " +
            $"FROM {SqlIdentifier(schema)}.{SqlIdentifier(master.CustomerTable)} " +
            $"WHERE {Column("Status")} = ' ' AND {Column("Code")} <> ' '";
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
            rows.Add([CellText(reader, 0), CellText(reader, 1).Replace('\uE0BE', '㈲')]);
        return rows;
    }

    private static string[] ResolveCustomerCodes(OdbcConnection connection, DatabaseSettings settings,
        string customer, string term)
    {
        if (customer.Length > 0) return [customer];
        if (term.Length == 0) return [];

        if (settings.Receivables is { } master)
        {
            var matches = FindMasterCodes(ReadCustomerMaster(connection, settings.Schema, master), term);
            if (matches.Length > 0) return matches;
        }

        var code = Regex.Replace(term, "[Ａ-Ｚａ-ｚ]", match => match.Value.Normalize(NormalizationForm.FormKC)).ToUpperInvariant();
        if (Regex.IsMatch(code, "^[A-Z][A-Zｱ-ﾝ]$")) return [code];
        if (settings.Receivables is null)
            throw new InvalidOperationException("社名で検索するには得意先マスターの接続設定が必要です。");
        return [];
    }

    private static string[] FindMasterCodes(List<string[]> rows, string term)
    {
        string Normalize(string value) => value.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant();
        var normalized = Normalize(term);
        var exact = rows.Where(row => Normalize(row[0]) == normalized)
            .Select(row => row[0]).Distinct().ToArray();
        return exact.Length > 0 ? exact : rows
            .Where(row => Normalize(row[1]).Contains(normalized, StringComparison.Ordinal))
            .Select(row => row[0]).Distinct().ToArray();
    }

    private static string CustomerFilter(OdbcCommand command, string field, string[] codes, bool hasTerm)
    {
        if (codes.Length == 0) return hasTerm ? "1 = 0" : "";
        foreach (var code in codes)
            command.Parameters.Add("customer", OdbcType.VarChar, 2).Value = code;
        var placeholders = string.Join(", ", codes.Select(_ => "?"));
        return $"{field} IN ({placeholders})";
    }
}
