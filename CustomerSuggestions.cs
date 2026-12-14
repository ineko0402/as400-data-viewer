using System.Data.Odbc;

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
        var master = settings.Receivables!;
        string Column(string key) => ConfiguredColumn(master.CustomerColumns, key);
        using var connection = CreateConnection(settings.Dsn!, credentials);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = $"SELECT {Column("Code")}, {Column("Name")} " +
            $"FROM {SqlIdentifier(settings.Schema)}.{SqlIdentifier(master.CustomerTable)} " +
            $"WHERE {Column("Status")} = ' ' AND {Column("Code")} <> ' '";
        connection.Open();
        using var reader = command.ExecuteReader();
        var rows = new List<string[]>();
        while (reader.Read())
            rows.Add([CellText(reader, 0), CellText(reader, 1).Replace('\uE0BE', '㈲')]);
        return rows.OrderBy(row => LedgerMonthlyReport.CodeSortKey(row[0]), StringComparer.Ordinal).ToList();
    }
}
