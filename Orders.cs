using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private async Task ShowOrdersAsync(JsonElement request, bool lookup)
    {
        string ReadTerm(string key) => request.TryGetProperty(key, out var value)
            ? value.GetString()?.Trim() ?? "" : "";

        var qn = lookup ? ReadTerm("qn") : "";
        var orderNumber = lookup ? ReadTerm("orderNumber") : "";
        var customer = lookup ? "" : ReadTerm("customer");
        var customerName = lookup ? "" : ReadTerm("customerName");
        if (lookup && qn.Length == 0 && orderNumber.Length == 0)
            throw new ArgumentException("QNか注文書番号を入力してください。");
        if (!lookup && customer.Length == 0 && customerName.Length == 0)
            throw new ArgumentException("客先名か客先コードを入力してください。");
        if (customer.Length is not (0 or 2))
            throw new ArgumentException("客先コードは仕様番号の先頭2文字です。");
        if (qn.Length > 64 || orderNumber.Length > 64 || customerName.Length > 64)
            throw new ArgumentException("検索語は64文字以内で入力してください。");

        var selectedCode = lookup || customerName.Length == 0 ? "" : ReadTerm("customerNameCode");
        if (selectedCode.Length > 0)
        {
            if (selectedCode.Length != 2 || (customer.Length > 0 && customer != selectedCode))
                throw new ArgumentException("客先名の候補と客先コードが一致するように指定してください。");
            customer = selectedCode;
            customerName = "";
        }

        var result = await WithSignInAsync(credentials =>
            SearchOrders(qn, orderNumber, customer, customerName, newestFirst: !lookup, credentials));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result;
        exportName = lookup ? "QN検索" : "受注残";
        exportHeaders = Columns.Select(column => column.Label).ToArray();
        bool truncated = rows.Count > Limit;
        if (truncated) rows.RemoveAt(Limit);
        Send(new { headers = exportHeaders, rows, truncated });
    }

    private static List<string[]> SearchOrders(string qn, string orderNumber, string customer,
        string customerName, bool newestFirst, SignIn? signIn)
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
        if (customer.Length > 0)
        {
            filters.Add($"{customerField} = ?");
            command.Parameters.Add("customer", OdbcType.VarChar, 2).Value = customer;
        }
        if (orderNumber.Length > 0)
        {
            filters.Add($"LOCATE(UPPER(CAST(? AS VARCHAR(256))), UPPER(o.{Column("PurchaseOrder")})) > 0");
            command.Parameters.Add("orderNumber", OdbcType.VarChar, 256).Value = orderNumber;
        }
        if (customerName.Length > 0)
        {
            var master = settings.Receivables ?? throw new InvalidOperationException(
                "客先名で検索するには appsettings.Local.json に売掛残と共通の得意先マスター設定が必要です。");
            string CustomerColumn(string key) => ConfiguredColumn(master.CustomerColumns, key);
            filters.Add($"EXISTS (SELECT 1 FROM {schema}.{SqlIdentifier(master.CustomerTable)} c " +
                $"WHERE c.{CustomerColumn("Code")} = {customerField} AND c.{CustomerColumn("Status")} = ' ' " +
                $"AND LOCATE(UPPER(CAST(? AS VARCHAR(256))), UPPER(c.{CustomerColumn("Name")})) > 0)");
            command.Parameters.Add("customerName", OdbcType.VarChar, 256).Value = customerName;
        }
        var sort = $"{qnField}, {specification}";
        if (newestFirst)
        {
            // 受注日はMMDDYY。年と月日を分け、取得件数を制限する前に並べ替える。
            var orderDate = "o." + Column("OrderDate");
            sort = $"MOD({orderDate}, 100) DESC, INT({orderDate} / 100) DESC, {sort}";
        }
        command.CommandText = $"SELECT {string.Join(", ", fields)} FROM {table} o " +
            $"WHERE {string.Join(" AND ", filters)} ORDER BY {sort} FETCH FIRST {Limit + 1} ROWS ONLY";
        command.CommandTimeout = 30;

        connection.Open();
        using var reader = command.ExecuteReader();
        var results = new List<string[]>();
        while (reader.Read())
        {
            var row = new string[Columns.Length];
            for (int index = 0; index < row.Length; index++)
            {
                var value = Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture)?.TrimEnd() ?? "";
                row[index] = Columns[index].Field is "OrderDate" or "DeliveryDate" or "ChangedOrderDate" or "ReceivedDate" or "SalesDate" or "ReturnDate"
                    ? FormatBizDate(value) : value;
            }
            results.Add(row);
        }
        return results;
    }

}
