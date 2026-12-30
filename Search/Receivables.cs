using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static readonly string[] ReceivableHeaders =
        ["QN", "注文番号", "数量", "単価", "型名", "発信周波数", "単位", "売上日", "売上金額"];

    private sealed record ReceivableSettings(string? SalesTable, string? CustomerTable,
        Dictionary<string, string>? SalesColumns, Dictionary<string, string>? CustomerColumns);

    private sealed record ReceivableResult(List<SaleCandidate> Sales, string[]? Balances, bool Truncated, string CustomerCode);

    private async Task ShowReceivablesAsync(JsonElement request, bool invoice)
    {
        var customer = request.GetProperty("customer").GetString()?.Trim() ?? "";
        if (customer.Length is not (0 or 2))
            throw new ArgumentException("得意先コードは2文字です。");
        var term = request.TryGetProperty("customerTerm", out var termValue) ? termValue.GetString()?.Trim() ?? "" : "";
        if (customer.Length == 0 && term.Length > 64)
            throw new ArgumentException("検索語は64文字以内で入力してください。");
        invoiceCandidates = [];
        int? qn = null;
        var qnText = request.TryGetProperty("qn", out var qnValue) ? qnValue.GetString()?.Trim() : null;
        if (!string.IsNullOrEmpty(qnText))
        {
            if (!int.TryParse(qnText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed > 999999)
                throw new ArgumentException("QNは6桁以内の数字で指定してください。");
            qn = parsed;
        }
        var start = ParseSearchDate(request, "start");
        var end = ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");

        if (invoice)
        {
            await SearchInvoiceCustomersAsync(request, start, end, qn, customer, term);
            return;
        }

        var result = await WithSignInAsync(credentials => ReadReceivables(customer, term, start, end, qn, credentials));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }
        rows = result.Sales.Select(sale => sale.Cells).ToList();
        exportHeaders = ReceivableHeaders;
        exportName = "売掛残";
        Send(new { headers = exportHeaders, rows, balances = result.Balances, customerCode = result.CustomerCode, truncated = result.Truncated, sales = true, invoice });
    }

    private static DateOnly ParseSearchDate(JsonElement request, string key)
    {
        if (!DateOnly.TryParseExact(request.GetProperty(key).GetString(), "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
            date.Year is < 1950 or > 2049)
            throw new ArgumentException("開始日・終了日は1950年から2049年の範囲で指定してください。");
        return date;
    }

    private static ReceivableResult ReadReceivables(string customer, string term, DateOnly start, DateOnly end, int? qn, SignIn? signIn)
    {
        const int maxRows = 10000;
        var settings = ReadSettings();
        var config = settings.Receivables
            ?? throw new InvalidOperationException("appsettings.Local.json に Receivables の設定を追加してください。");
        var schema = SqlIdentifier(settings.Schema);
        using var connection = CreateConnection(settings.Dsn!, signIn);
        connection.Open();
        var codes = ResolveCustomerCodes(connection, settings, customer, term);
        using var command = CreateReceivableQuery(connection, schema, config, start, end, codes, term.Length > 0, qn);

        var results = new List<SaleCandidate>();
        bool truncated = false;
        foreach (var sale in ReadReceivableRows(command))
        {
            if (results.Count == maxRows)
            {
                truncated = true;
                break;
            }
            results.Add(sale);
        }

        var customerCodeForBalances = codes.Length == 1 ? codes[0] : "";
        var balances = customerCodeForBalances.Length == 0
            ? null : ReadBalances(connection, schema, config, customerCodeForBalances);
        return new ReceivableResult(results, balances, truncated, customerCodeForBalances);
    }

    private static OdbcCommand CreateReceivableQuery(OdbcConnection connection, string schema, ReceivableSettings config,
        DateOnly start, DateOnly end, string[] codes, bool hasTerm = false, int? qn = null, bool countOnly = false)
    {
        string Sales(string key) => ConfiguredColumn(config.SalesColumns, key);
        var code = $"SUBSTR({Sales("Specification")}, 1, 2)";
        var raw = Sales("Date");
        var year = $"MOD({raw}, 100)";
        var dateKey = $"((CASE WHEN {year} < 50 THEN 2000 ELSE 1900 END + {year}) * 10000 + INT({raw} / 100))";
        string[] fields = ["Qn", "OrderNumber", "Quantity", "Price", "Model", "Frequency", "Unit", "Date"];
        var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.Parameters.Add("start", OdbcType.Int).Value = start.Year * 10000 + start.Month * 100 + start.Day;
        command.Parameters.Add("end", OdbcType.Int).Value = end.Year * 10000 + end.Month * 100 + end.Day;
        var customerFilter = CustomerFilter(command, code, codes, hasTerm);
        if (qn.HasValue) command.Parameters.Add("qn", OdbcType.Int).Value = qn.Value;
        var selection = countOnly ? "CAST(COUNT_BIG(*) AS VARCHAR(24))" : $"{string.Join(", ", fields.Select(Sales))}, {Sales("Specification")}";
        command.CommandText = $"SELECT {selection} FROM {schema}.{SqlIdentifier(config.SalesTable)} WHERE {dateKey} BETWEEN ? AND ?" +
            (customerFilter.Length == 0 ? "" : $" AND {customerFilter}") +
            (qn.HasValue ? $" AND {Sales("Qn")} = ?" : "") +
            (countOnly ? "" : $" ORDER BY {code}, {dateKey}, {Sales("Qn")}");
        return command;
    }

    private static IEnumerable<SaleCandidate> ReadReceivableRows(OdbcCommand command)
    {
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var encoded = Convert.ToInt32(reader.GetValue(7), CultureInfo.InvariantCulture);
            var year = encoded % 100;
            var dateText = $"{(year < 50 ? 2000 : 1900) + year:D4}-{encoded / 10000:D2}-{encoded / 100 % 100:D2}";
            if (!DateOnly.TryParseExact(dateText, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date)) continue;
            var row = new string[ReceivableHeaders.Length];
            for (int i = 0; i < 7; i++)
                row[i] = CellText(reader, i);
            row[7] = dateText;
            var quantity = Convert.ToDecimal(reader.GetValue(2), CultureInfo.InvariantCulture);
            var price = Convert.ToDecimal(reader.GetValue(3), CultureInfo.InvariantCulture);
            var amount = decimal.Truncate(quantity * price);
            row[8] = amount.ToString(CultureInfo.InvariantCulture);
            var specification = CellText(reader, 8);
            var customerCode = specification[..Math.Min(2, specification.Length)];
            yield return new SaleCandidate(row, customerCode, specification, date, amount);
        }
    }

    private static string[]? ReadBalances(OdbcConnection connection, string schema, ReceivableSettings config,
        string customer)
    {
        string Master(string key) => ConfiguredColumn(config.CustomerColumns, key);
        string[] fields = ["Name", "PriorBalance", "PreviousInvoice", "SecondPreviousInvoice", "OlderInvoices"];
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = $"SELECT {string.Join(", ", fields.Select(Master))} " +
            $"FROM {schema}.{SqlIdentifier(config.CustomerTable)} " +
            $"WHERE {Master("Code")} = ? AND {Master("Status")} = ' '";
        command.Parameters.Add("customer", OdbcType.VarChar, 2).Value = customer;
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;
        var balances = Enumerable.Range(0, fields.Length).Select(i => CellText(reader, i)).ToArray();
        balances[0] = balances[0].Replace('\uE0BE', '㈲');
        if (reader.Read())
            throw new InvalidOperationException("有効な得意先マスターが複数あります。得意先コードを確認してください。");
        return balances;
    }

    private static string ConfiguredColumn(Dictionary<string, string>? columns, string key) =>
        columns is not null && columns.TryGetValue(key, out var value)
            ? SqlIdentifier(value)
            : throw new InvalidOperationException($"売掛残の列の設定がありません ({key})。");

    private static string CellText(OdbcDataReader reader, int index) =>
        Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture)?.TrimEnd() ?? "";
}
