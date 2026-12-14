using System.Data.Odbc;
using System.Globalization;
using System.Text;
using System.Text.Json;

internal sealed partial class Viewer
{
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

        var qnText = Term("qn").Normalize(NormalizationForm.FormKC);
        var purchaseNumber = Term("purchaseNumber");
        var supplier = Term("supplier");
        var supplierTerm = Term("supplierTerm");
        if (qnText.Length == 0 && purchaseNumber.Length == 0 && supplier.Length == 0 && supplierTerm.Length == 0)
            throw new ArgumentException(request.TryGetProperty("supplier", out _)
                ? "仕入先コード、仕入先名、QN、発注番号のいずれかを入力してください。"
                : "QNか発注番号を入力してください。");
        if (supplier.Length > 64 || (supplier.Length == 0 && supplierTerm.Length > 64))
            throw new ArgumentException("仕入先コード・仕入先名は64文字以内で入力してください。");
        if (purchaseNumber.Length > 64)
            throw new ArgumentException("発注番号は64文字以内で入力してください。");

        int? qn = null;
        if (qnText.Length > 0)
        {
            if (qnText.Length > 6 ||
                !int.TryParse(qnText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
                throw new ArgumentException("QNは1～6桁の正の整数で指定してください。");
            qn = parsed;
        }

        var result = await WithSignInAsync(credentials => SearchPurchaseOrders(qn, purchaseNumber, supplier, supplierTerm, credentials));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result;
        exportName = "発注残";
        exportHeaders = PurchaseColumns.Select(column => column.Label).ToArray();
        var truncated = rows.Count > Limit;
        if (truncated) rows.RemoveAt(Limit);
        Send(new { headers = exportHeaders, rows, truncated });
    }

    private static List<string[]> SearchPurchaseOrders(int? qn, string purchaseNumber, string supplier, string supplierTerm, SignIn? signIn)
    {
        var settings = ReadSettings();
        var table = SqlIdentifier(settings.Schema) + "." + SqlIdentifier(settings.PurchaseOrderTable ?? "HACHUZAN");
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        var filters = new List<string>();
        if (qn.HasValue)
        {
            filters.Add("HTQNNO = ?");
            command.Parameters.Add("qn", OdbcType.Int).Value = qn.Value;
        }
        if (purchaseNumber.Length > 0)
        {
            filters.Add("TRIM(CAST(HTNO AS VARCHAR(64))) = CAST(? AS VARCHAR(64))");
            command.Parameters.Add("purchaseNumber", OdbcType.VarChar, 64).Value = purchaseNumber;
        }

        connection.Open();
        if (supplier.Length > 0 || supplierTerm.Length > 0)
        {
            var codes = supplier.Length > 0 ? [supplier] : ResolveSupplierCodes(connection, settings, supplierTerm);
            filters.Add(codes.Length == 0 ? "1 = 0" : $"HTSRNO IN ({string.Join(", ", codes.Select(_ => "?"))})");
            foreach (var code in codes)
                command.Parameters.Add("supplier", OdbcType.VarChar, 64).Value = code;
        }

        command.CommandText = $"SELECT {string.Join(", ", PurchaseColumns.Select(column => column.Field))} " +
            $"FROM {table} WHERE {string.Join(" AND ", filters)} " +
            $"ORDER BY MOD(HTDAY, 100) DESC, INT(HTDAY / 100) DESC, HTNO, HTBUN " +
            $"FETCH FIRST {Limit + 1} ROWS ONLY";
        using var reader = command.ExecuteReader();
        var results = new List<string[]>();
        while (reader.Read())
        {
            var row = new string[PurchaseColumns.Length];
            for (var i = 0; i < row.Length; i++)
            {
                var value = CellText(reader, i);
                row[i] = PurchaseColumns[i].Date ? FormatBizDate(value)
                    : PurchaseColumns[i].Field == "HTQNNO" && value == "0" ? "" : value;
            }
            results.Add(row);
        }
        return results;
    }
}
