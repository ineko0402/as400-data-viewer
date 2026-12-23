using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record OrderDeliveryLine(string Customer, string Qn, string Due, string OrderNumber,
        string Specification, decimal Quantity, string Ordered, string Category, string Status, decimal OrderedQuantity);
    private sealed record OrderDeliveryRow(string Customer, string Qn, string[] DueDates, string[] OrderNumbers,
        string[] Specifications, decimal Quantity, string Name, string[] OrderedDates,
        string[] Categories, string[] Statuses, decimal OrderedQuantity);

    private async Task ShowOrderDeliveryReportAsync(JsonElement request)
    {
        bool byOrderDate = request.TryGetProperty("orderDate", out var dateValue) && !string.IsNullOrEmpty(dateValue.GetString());
        var start = ParseSearchDate(request, byOrderDate ? "orderDate" : "start");
        var end = byOrderDate ? start : ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");
        var result = await WithSignInAsync(credentials => ReadOrderDeliveryReport(start, end, byOrderDate, credentials))
            ?? throw new InvalidOperationException("サインオンをキャンセルしました。");
        Send(new { orderDelivery = result, start, end, byOrderDate });
    }

    private static OrderDeliveryRow[] ReadOrderDeliveryReport(DateOnly start, DateOnly end, bool byOrderDate, SignIn? credentials)
    {
        var settings = ReadSettings();
        var schema = SqlIdentifier(settings.Schema);
        var table = SqlIdentifier(settings.Table);
        var columns = settings.Columns ?? new Dictionary<string, string>();
        string Column(string key) => ConfiguredColumn(columns, key);
        var delivery = Column(columns.ContainsKey("CustomerDeliveryDate") ? "CustomerDeliveryDate" : "DeliveryDate");
        var spec = Column("Specification");
        var quantity = Column("RemainingQuantity");
        var ordered = Column("OrderDate");
        var category = SqlIdentifier(columns.GetValueOrDefault("OrderCategory", "JZJUCD"));
        var filteredDate = byOrderDate ? ordered : delivery;
        var year = $"MOD({filteredDate}, 100)";
        var dateKey = $"((2000 + {year}) * 10000 + INT({filteredDate} / 100))";
        static int Key(DateOnly date) => date.Year * 10000 + date.Month * 100 + date.Day;

        using var connection = CreateConnection(settings.Dsn!, credentials);
        using var query = connection.CreateCommand();
        query.CommandTimeout = 30;
        query.CommandText = $"SELECT {spec}, {Column("Qn")}, {delivery}, {Column("PurchaseOrder")}, {quantity}, {ordered}, {category}, {Column("Status")}, {Column("OrderQuantity")} " +
            $"FROM {schema}.{table} WHERE {dateKey} BETWEEN ? AND ? AND {quantity} <> 0 AND SUBSTR({spec}, 1, 2) NOT IN ('ZM', 'ZO', 'ZT') " +
            $"AND COALESCE(TRIM(CAST({category} AS VARCHAR(16))), '') <> '1'";
        query.Parameters.Add("start", OdbcType.Int).Value = Key(start);
        query.Parameters.Add("end", OdbcType.Int).Value = Key(end);
        connection.Open();
        var names = settings.Receivables is { } master
            ? ReadCustomerMaster(connection, settings.Schema, master).ToLookup(row => row[0].Trim(), row => row[1].Trim(), StringComparer.OrdinalIgnoreCase)
            : Enumerable.Empty<string[]>().ToLookup(row => row[0], row => row[1], StringComparer.OrdinalIgnoreCase);
        using var reader = query.ExecuteReader();
        var lines = new List<OrderDeliveryLine>();
        while (reader.Read())
        {
            // Check the converted value because the existing DateSerial conversion can roll a raw date into another month.
            var due = FormatBizDate(CellText(reader, 2));
            var orderDate = FormatBizDate(CellText(reader, 5));
            if (!DateOnly.TryParseExact(byOrderDate ? orderDate : due, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) || date < start || date > end) continue;
            var specification = CellText(reader, 0).TrimEnd();
            lines.Add(new(specification[..Math.Min(2, specification.Length)], CellText(reader, 1).Trim(),
                due, CellText(reader, 3).TrimEnd(), specification, Convert.ToDecimal(reader.GetValue(4), CultureInfo.InvariantCulture),
                orderDate, CellText(reader, 6).Trim(), CellText(reader, 7).Trim(),
                reader.IsDBNull(8) ? 0 : Convert.ToDecimal(reader.GetValue(8), CultureInfo.InvariantCulture)));
        }

        return lines.Select((line, index) => (line, index))
            .GroupBy(entry => (entry.line.Customer, entry.line.Qn,
                Individual: entry.line.Qn.Length == 0 || entry.line.Qn == "0" ? entry.index : -1))
            .Select(group => new OrderDeliveryRow(group.Key.Customer, group.Key.Qn,
                group.Select(entry => entry.line.Due).Distinct().Order().ToArray(),
                group.Select(entry => entry.line.OrderNumber).Where(value => value.Length > 0).Distinct().Order().ToArray(),
                group.Select(entry => entry.line.Specification).Where(value => value.Length > 0).Distinct().Order().ToArray(),
                group.Sum(entry => entry.line.Quantity), names[group.Key.Customer].FirstOrDefault() ?? "",
                group.Select(entry => entry.line.Ordered).Distinct().Order().ToArray(),
                group.Select(entry => entry.line.Category).Distinct().Order().ToArray(),
                group.Select(entry => entry.line.Status).Distinct().Order().ToArray(),
                group.Sum(entry => entry.line.OrderedQuantity)))
            .OrderBy(row => LedgerMonthlyReport.CodeSortKey(row.Customer), StringComparer.Ordinal)
            .ThenBy(row => long.TryParse(row.Qn, out long number) ? number : long.MaxValue)
            .ThenBy(row => row.Qn, StringComparer.Ordinal)
            .ThenBy(row => row.DueDates[0], StringComparer.Ordinal)
            .ToArray();
    }
}
