using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record OrderSearchResult(List<string[]> Rows, long Count, string Total);

    private static string OrderSummaryFields(string amount) =>
        $"CAST({amount} AS VARCHAR(64)), CAST(COUNT_BIG(*) OVER () AS VARCHAR(24)), " +
        $"CAST(SUM({amount}) OVER () AS VARCHAR(64))";

    private async Task ShowOrdersAsync(JsonElement request, bool lookup)
    {
        string ReadTerm(string key) => request.TryGetProperty(key, out var value)
            ? value.GetString()?.Trim() ?? "" : "";

        var qn = lookup ? ReadTerm("qn") : "";
        var orderNumber = lookup ? ReadTerm("orderNumber") : "";
        var customer = lookup ? "" : ReadTerm("customer");
        var customerTerm = lookup ? "" : ReadTerm("customerTerm");
        if (lookup && qn.Length == 0 && orderNumber.Length == 0)
            throw new ArgumentException("QNか注文書番号を入力してください。");
        if (!lookup && customer.Length == 0 && customerTerm.Length == 0)
            throw new ArgumentException("客先名か客先コードを入力してください。");
        if (customer.Length is not (0 or 2))
            throw new ArgumentException("客先コードは仕様番号の先頭2文字です。");
        if (qn.Length > 64 || orderNumber.Length > 64 || (customer.Length == 0 && customerTerm.Length > 64))
            throw new ArgumentException("検索語は64文字以内で入力してください。");

        var result = await WithSignInAsync(credentials =>
            SearchOrders(qn, orderNumber, customer, customerTerm, newestFirst: !lookup, credentials));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result.Rows;
        exportName = lookup ? "QN検索" : "受注残";
        exportHeaders = [.. Columns.Select(column => column.Label), "受注残金額"];
        Send(new { headers = exportHeaders, rows, matchedCount = result.Count, total = result.Total,
            amountLabel = "受注残金額", truncated = result.Count > rows.Count });
    }

    private static OrderSearchResult SearchOrders(string qn, string orderNumber, string customer,
        string customerTerm, bool newestFirst, SignIn? signIn)
    {
        var settings = ReadSettings();
        var schema = SqlIdentifier(settings.Schema);
        var table = schema + "." + SqlIdentifier(settings.Table);
        var columns = settings.Columns ?? new Dictionary<string, string>();

        string Column(string key) => columns.TryGetValue(key, out var value)
            ? SqlIdentifier(value)
            : throw new InvalidOperationException($"列の設定がありません ({key})。");

        var qnField = "o." + Column("Qn");
        var specification = "o." + Column("Specification");
        var customerField = $"SUBSTR({specification}, 1, 2)";
        var fields = Columns.Select(c => c.Field.Length == 0 ? customerField : "o." + Column(c.Field)).ToArray();
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        var filters = new List<string>();
        if (qn.Length > 0)
        {
            filters.Add($"{qnField} = ?");
            command.Parameters.Add("qn", OdbcType.VarChar, qn.Length).Value = qn;
        }
        if (orderNumber.Length > 0)
        {
            filters.Add($"LOCATE(UPPER(CAST(? AS VARCHAR(256))), UPPER(o.{Column("PurchaseOrder")})) > 0");
            command.Parameters.Add("orderNumber", OdbcType.VarChar, 256).Value = orderNumber;
        }
        connection.Open();
        var codes = ResolveCustomerCodes(connection, settings, customer, customerTerm);
        var customerFilter = CustomerFilter(command, customerField, codes, customerTerm.Length > 0);
        if (customerFilter.Length > 0) filters.Add(customerFilter);

        var sort = $"{qnField}, {specification}";
        if (newestFirst)
        {
            // 受注日はMMDDYY。年と月日を分け、取得件数を制限する前に並べ替える。
            var orderDate = "o." + Column("OrderDate");
            sort = $"MOD({orderDate}, 100) DESC, INT({orderDate} / 100) DESC, {sort}";
        }
        var price = "o." + SqlIdentifier(columns.GetValueOrDefault("OrderUnitPrice", "JZTANC"));
        var amount = $"({price} * o.{Column("RemainingQuantity")})";
        command.CommandText = $"SELECT {string.Join(", ", fields)}, {OrderSummaryFields(amount)} FROM {table} o " +
            $"WHERE {string.Join(" AND ", filters)} ORDER BY {sort} FETCH FIRST {Limit} ROWS ONLY";
        command.CommandTimeout = 30;

        using var reader = command.ExecuteReader();
        var results = new List<string[]>();
        long count = 0;
        var total = "0";
        while (reader.Read())
        {
            var row = ReadOrderCells(reader);
            if (results.Count == 0)
                (count, total) = ReadOrderSummary(reader, Columns.Length + 1);
            results.Add(row);
        }
        return new OrderSearchResult(results, count, total);
    }

    private static string[] ReadOrderCells(OdbcDataReader reader)
    {
        var row = new string[Columns.Length + 1];
        for (int index = 0; index < Columns.Length; index++)
        {
            var value = Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture)?.TrimEnd() ?? "";
            row[index] = Columns[index].Field is "OrderDate" or "DeliveryDate" or "ChangedOrderDate" or "ReceivedDate" or "SalesDate" or "ReturnDate"
                ? FormatBizDate(value) : value;
        }
        row[^1] = CellText(reader, Columns.Length);
        return row;
    }

    private static (long Count, string Total) ReadOrderSummary(OdbcDataReader reader, int countIndex)
    {
        var count = long.Parse(CellText(reader, countIndex), CultureInfo.InvariantCulture);
        var total = CellText(reader, countIndex + 1).Trim();
        return (count, total.Length == 0 ? "0" : total);
    }

}
