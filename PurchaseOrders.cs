using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private const string PurchaseBalanceAmount = "((HTJUQT - COALESCE(HTUKQT, 0)) * HTTANC)";

    private static readonly (string Field, string Label, bool Date)[] PurchaseColumns =
    [
        ("HTNO", "発注番号", false), ("HTQNNO", "QN", false), ("HTHNBN", "品目番号", false),
        ("HTSRNO", "仕入先コード", false), ("HTDAY", "発注日", true), ("HTNOKI", "納期", true),
        ("HTJUQT", "発注数量", false), ("HTUNIT", "単位", false), ("HTTANC", "発注単価", false),
        ("HTUKDT", "受入日付", true), ("HTUKQT", "受入数量", false),
        ("HTHNDT", "返品日付", true), ("HTHNQT", "返品数量", false),
        ("HTBUN", "分納回数", false), ("HTJOCD", "状態", false),
        ("HTSUMI", "仕入済マーク", false), ("HTBIKO", "摘要", false)
    ];

    private async Task ShowPurchaseOrdersAsync(JsonElement request)
    {
        string Term(string key) => request.TryGetProperty(key, out var value)
            ? value.GetString()?.Trim() ?? "" : "";

        var purchaseNumber = Term("purchaseNumber");
        var supplier = Term("supplier");
        var supplierTerm = Term("supplierTerm");
        var start = ParsePurchaseDate(Term("start"));
        var end = ParsePurchaseDate(Term("end"));
        if (start > end) throw new ArgumentException("終了日は開始日以降を指定してください。");
        var dateField = Term("dateField");
        if ((start.HasValue || end.HasValue) && !PurchaseColumns.Any(column => column.Date && column.Field == dateField))
            throw new ArgumentException("期間を指定する日付項目を選んでください。");

        if (purchaseNumber.Length == 0 && supplier.Length == 0 && supplierTerm.Length == 0 && start is null && end is null)
            throw new ArgumentException(request.TryGetProperty("supplier", out _)
                ? "仕入先コード、仕入先名、発注番号、期間のいずれかを入力してください。"
                : "発注番号を入力してください。");
        if (supplier.Length > 64 || (supplier.Length == 0 && supplierTerm.Length > 64))
            throw new ArgumentException("仕入先コード・仕入先名は64文字以内で入力してください。");
        if (purchaseNumber.Length > 64)
            throw new ArgumentException("発注番号は64文字以内で入力してください。");

        var result = await WithSignInAsync(credentials => SearchPurchaseOrders(purchaseNumber, supplier, supplierTerm, dateField, start, end, credentials));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result.Rows;
        exportName = "発注残";
        exportHeaders = [.. PurchaseColumns.Select(column => column.Label), "発注残金額"];
        Send(new { headers = exportHeaders, rows, matchedCount = result.Count, total = result.Total,
            amountLabel = "発注残金額", truncated = result.Count > rows.Count });
    }

    private static DateOnly? ParsePurchaseDate(string value)
    {
        if (value.Length == 0) return null;
        if (!DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
            date.Year is < 2000 or > 2099)
            throw new ArgumentException("期間は2000年から2099年の範囲で指定してください。");
        return date;
    }

    private static OrderSearchResult SearchPurchaseOrders(string purchaseNumber, string supplier, string supplierTerm,
        string dateField, DateOnly? start, DateOnly? end, SignIn? signIn)
    {
        var settings = ReadSettings();
        var table = SqlIdentifier(settings.Schema) + "." + SqlIdentifier(settings.PurchaseOrderTable ?? "HACHUZAN");
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        var filters = new List<string>();
        if (purchaseNumber.Length > 0)
        {
            filters.Add("TRIM(CAST(HTNO AS VARCHAR(64))) = CAST(? AS VARCHAR(64))");
            command.Parameters.Add("purchaseNumber", OdbcType.VarChar, 64).Value = purchaseNumber;
        }

        connection.Open();
        var supplierFilter = SupplierSearchFilter(command, connection, settings, "HTSRNO", supplier, supplierTerm);
        if (supplierFilter.Length > 0) filters.Add(supplierFilter);

        if (start.HasValue || end.HasValue)
        {
            // Purchase dates use MMDDYY, with 00–99 displayed as 2000–2099.
            var dateKey = $"(MOD({dateField}, 100) * 10000 + INT({dateField} / 100))";
            filters.Add($"{dateField} > 0");
            if (start is { } from)
            {
                filters.Add($"{dateKey} >= ?");
                command.Parameters.Add("start", OdbcType.Int).Value = from.Year % 100 * 10000 + from.Month * 100 + from.Day;
            }
            if (end is { } through)
            {
                filters.Add($"{dateKey} <= ?");
                command.Parameters.Add("end", OdbcType.Int).Value = through.Year % 100 * 10000 + through.Month * 100 + through.Day;
            }
        }

        command.CommandText = $"SELECT {string.Join(", ", PurchaseColumns.Select(column => column.Field))}, {OrderSummaryFields(PurchaseBalanceAmount)} " +
            $"FROM {table} WHERE {string.Join(" AND ", filters)} " +
            $"ORDER BY MOD(HTDAY, 100) DESC, INT(HTDAY / 100) DESC, HTNO, HTBUN " +
            $"FETCH FIRST {Limit} ROWS ONLY";
        using var reader = command.ExecuteReader();
        var results = new List<string[]>();
        long count = 0;
        var total = "0";
        while (reader.Read())
        {
            var row = ReadPurchaseCells(reader);
            if (results.Count == 0)
                (count, total) = ReadOrderSummary(reader, PurchaseColumns.Length + 1);
            results.Add(row);
        }
        return new OrderSearchResult(results, count, total);
    }
    private static string[] ReadPurchaseCells(OdbcDataReader reader)
    {
        var row = new string[PurchaseColumns.Length + 1];
        for (var i = 0; i < PurchaseColumns.Length; i++)
        {
            var value = CellText(reader, i);
            row[i] = PurchaseColumns[i].Date ? FormatBizDate(value)
                : PurchaseColumns[i].Field == "HTQNNO" && value == "0" ? "" : value;
        }
        row[^1] = CellText(reader, PurchaseColumns.Length);
        return row;
    }
}
