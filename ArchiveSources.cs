using System.Data.Odbc;

internal sealed partial class Viewer
{
    private sealed record ArchiveRow(string Code, string Qn, string Date, string[] Cells);

    private static IEnumerable<string> ArchiveHeaders(string kind) => kind switch
    {
        "receivables" => ReceivableHeaders,
        "payables" => PayableColumns.Select(column => column.Label).Append("仕入金額"),
        "orders" => Columns.Select(column => column.Label).Append("受注残金額"),
        _ => PurchaseColumns.Select(column => column.Label).Append("発注残金額")
    };

    private static OdbcCommand CreateArchiveQuery(string kind, OdbcConnection connection, DatabaseSettings settings,
        DateOnly start, DateOnly end, bool countOnly = false)
    {
        var schema = SqlIdentifier(settings.Schema);
        if (kind == "receivables")
            return CreateReceivableQuery(connection, schema, settings.Receivables ??
                throw new InvalidOperationException("売掛残の接続設定を確認してください。"), start, end, [], countOnly: countOnly);

        var columns = settings.Columns ?? new Dictionary<string, string>();
        string OrderColumn(string key) => SqlIdentifier(columns.TryGetValue(key, out var field) ? field : null);
        string table, date, selection;
        switch (kind)
        {
            case "payables":
                table = SqlIdentifier(settings.PayableTable ?? "KAIKAKE");
                date = "KENDAY";
                selection = string.Join(", ", PayableColumns.Select(column => column.Field));
                break;
            case "orders":
                table = SqlIdentifier(settings.Table);
                date = OrderColumn("OrderDate");
                var fields = Columns.Select(column => column.Field.Length == 0
                    ? $"SUBSTR({OrderColumn("Specification")}, 1, 2)" : OrderColumn(column.Field));
                var price = SqlIdentifier(columns.GetValueOrDefault("OrderUnitPrice", "JZTANC"));
                selection = $"{string.Join(", ", fields)}, CAST(({price} * {OrderColumn("RemainingQuantity")}) AS VARCHAR(64))";
                break;
            default:
                table = SqlIdentifier(settings.PurchaseOrderTable ?? "HACHUZAN");
                date = "HTNOKI";
                selection = $"{string.Join(", ", PurchaseColumns.Select(column => column.Field))}, CAST({PurchaseBalanceAmount} AS VARCHAR(64))";
                break;
        }

        var year = $"MOD({date}, 100)";
        var fullYear = kind == "payables" ? $"(CASE WHEN {year} < 50 THEN 2000 ELSE 1900 END + {year})" : $"(2000 + {year})";
        var dateKey = $"({fullYear} * 10000 + INT({date} / 100))";
        var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = $"SELECT {(countOnly ? "CAST(COUNT_BIG(*) AS VARCHAR(24))" : selection)} " +
            $"FROM {schema}.{table} WHERE {date} > 0 AND {dateKey} BETWEEN ? AND ?";
        command.Parameters.Add("start", OdbcType.Int).Value = start.Year * 10000 + start.Month * 100 + start.Day;
        command.Parameters.Add("end", OdbcType.Int).Value = end.Year * 10000 + end.Month * 100 + end.Day;
        return command;
    }

    private static IEnumerable<ArchiveRow> ReadArchiveRows(string kind, OdbcCommand command)
    {
        if (kind == "receivables")
        {
            foreach (var sale in ReadReceivableRows(command))
                yield return new ArchiveRow(sale.Code, sale.Cells[0], sale.Cells[7], sale.Cells);
            yield break;
        }

        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            var cells = kind switch
            {
                "payables" => ReadPayableCells(reader),
                "orders" => ReadOrderCells(reader),
                _ => ReadPurchaseCells(reader)
            };
            var (code, qn, date) = kind switch
            {
                "payables" => (0, 9, 4),
                "orders" => (2, 0, 5),
                _ => (3, 1, 5)
            };
            if (cells[date].Length > 0)
                yield return new ArchiveRow(cells[code], cells[qn], cells[date], cells);
        }
    }
}
