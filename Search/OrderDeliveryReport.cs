using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record OrderDeliveryLine(string Customer, string Qn, string Due, string OrderNumber,
        string Specification, decimal Quantity);
    private sealed record OrderDeliveryRow(string Customer, string Qn, string[] DueDates, string[] OrderNumbers,
        string[] Specifications, decimal Quantity);

    private async Task ShowOrderDeliveryReportAsync(JsonElement request)
    {
        var start = ParseSearchDate(request, "start");
        var end = ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");
        var result = await WithSignInAsync(credentials => ReadOrderDeliveryReport(start, end, credentials))
            ?? throw new InvalidOperationException("サインオンをキャンセルしました。");
        Send(new { orderDelivery = result, start, end });
    }

    private static OrderDeliveryRow[] ReadOrderDeliveryReport(DateOnly start, DateOnly end, SignIn? credentials)
    {
        var settings = ReadSettings();
        var schema = SqlIdentifier(settings.Schema);
        var table = SqlIdentifier(settings.Table);
        var columns = settings.Columns ?? new Dictionary<string, string>();
        string Column(string key) => ConfiguredColumn(columns, key);
        var delivery = Column(columns.ContainsKey("CustomerDeliveryDate") ? "CustomerDeliveryDate" : "DeliveryDate");
        var spec = Column("Specification");
        var quantity = Column("RemainingQuantity");
        var year = $"MOD({delivery}, 100)";
        var dateKey = $"((2000 + {year}) * 10000 + INT({delivery} / 100))";
        static int Key(DateOnly date) => date.Year * 10000 + date.Month * 100 + date.Day;

        using var connection = CreateConnection(settings.Dsn!, credentials);
        using var query = connection.CreateCommand();
        query.CommandTimeout = 30;
        query.CommandText = $"SELECT {spec}, {Column("Qn")}, {delivery}, {Column("PurchaseOrder")}, {quantity} " +
            $"FROM {schema}.{table} WHERE {dateKey} BETWEEN ? AND ? AND {quantity} > 0";
        query.Parameters.Add("start", OdbcType.Int).Value = Key(start);
        query.Parameters.Add("end", OdbcType.Int).Value = Key(end);
        connection.Open();
        using var reader = query.ExecuteReader();
        var lines = new List<OrderDeliveryLine>();
        while (reader.Read())
        {
            // Check the converted value because the existing DateSerial conversion can roll a raw date into another month.
            var due = FormatBizDate(CellText(reader, 2));
            if (!DateOnly.TryParseExact(due, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date < start || date > end) continue;
            var specification = CellText(reader, 0).TrimEnd();
            lines.Add(new(specification[..Math.Min(2, specification.Length)], CellText(reader, 1).Trim(),
                due, CellText(reader, 3).TrimEnd(), specification, Convert.ToDecimal(reader.GetValue(4), CultureInfo.InvariantCulture)));
        }

        return lines.Select((line, index) => (line, index))
            .GroupBy(entry => (entry.line.Customer, entry.line.Qn,
                Individual: entry.line.Qn.Length == 0 || entry.line.Qn == "0" ? entry.index : -1))
            .Select(group => new OrderDeliveryRow(group.Key.Customer, group.Key.Qn,
                group.Select(entry => entry.line.Due).Distinct().Order().ToArray(),
                group.Select(entry => entry.line.OrderNumber).Where(value => value.Length > 0).Distinct().Order().ToArray(),
                group.Select(entry => entry.line.Specification).Where(value => value.Length > 0).Distinct().Order().ToArray(),
                group.Sum(entry => entry.line.Quantity)))
            .OrderBy(row => LedgerMonthlyReport.CodeSortKey(row.Customer), StringComparer.Ordinal)
            .ThenBy(row => long.TryParse(row.Qn, out long number) ? number : long.MaxValue)
            .ThenBy(row => row.Qn, StringComparer.Ordinal)
            .ThenBy(row => row.DueDates[0], StringComparer.Ordinal)
            .ToArray();
    }
}
