using System.Data.Odbc;
using System.Globalization;
using System.Text;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record GoldTotal(string Code, string Name, bool Adjustment, decimal Quantity, decimal Amount);

    private async Task ShowGoldPurchasesAsync(JsonElement request)
    {
        var monthText = request.GetProperty("month").GetString();
        if (!DateOnly.TryParseExact(monthText + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var start) || start.Year is < 1950 or > 2049)
            throw new ArgumentException("対象月を指定してください。");
        var supplierText = request.GetProperty("suppliers").GetString()?.Normalize(NormalizationForm.FormKC) ?? "";
        var suppliers = supplierText.Split([',', '、', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (suppliers.Length > 100 || suppliers.Any(code => code.Length > 64))
            throw new ArgumentException("仕入先コードは1件64文字以内、100件まで指定できます。");

        var result = await WithSignInAsync(signIn => ReadGoldPurchases(start, suppliers, signIn))
            ?? throw new InvalidOperationException("サインオンをキャンセルしました。");
        var report = new StringBuilder($"Au {start.Year}年{start.Month}月仕入は以下の通りです。\r\n");
        foreach (var row in result)
        {
            report.Append($"　{row.Name}");
            if (row.Adjustment) report.Append("（返品・マイナス）");
            report.AppendLine($"：{row.Quantity:#,##0.############################}g　{row.Amount:#,##0}円");
        }
        if (result.Length == 0) report.AppendLine("　該当なし");
        report.Append("\r\n以上、よろしくお願いします。");
        Send(new { goldPurchases = result, goldReport = report.ToString() });
    }

    private static GoldTotal[] ReadGoldPurchases(DateOnly start, string[] suppliers, SignIn? signIn)
    {
        var settings = ReadSettings();
        var schema = SqlIdentifier(settings.Schema);
        var table = SqlIdentifier(settings.PayableTable ?? "KAIKAKE");
        using var connection = CreateConnection(settings.Dsn!, signIn);
        connection.Open();
        var names = settings.Masters?.SupplierColumns is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : ReadSupplierDirectory(connection, settings).Where(row => row[1].Length > 0)
                .ToLookup(row => row[0], row => row[1], StringComparer.OrdinalIgnoreCase)
                .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);

        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        static int DateKey(DateOnly date) => date.Year * 10000 + date.Month * 100 + date.Day;
        command.Parameters.Add("start", OdbcType.Int).Value = DateKey(start);
        command.Parameters.Add("end", OdbcType.Int).Value = DateKey(start.AddMonths(1));
        foreach (var supplier in suppliers)
            command.Parameters.Add("supplier", OdbcType.VarChar, 64).Value = supplier;
        var supplierFilter = suppliers.Length == 0 ? "" :
            $" AND KESRNO IN ({string.Join(", ", suppliers.Select(_ => "?"))})";
        command.CommandText = $"SELECT KESRNO, KENDAY, KESRQT, KETANC FROM {schema}.{table} " +
            $"WHERE {PayableDateKey} >= ? AND {PayableDateKey} < ? AND KEHNBN LIKE 'AU%'{supplierFilter}";

        var totals = new Dictionary<(string Code, bool Adjustment), (decimal Quantity, decimal Amount)>();
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            if (FormatPayableDate(CellText(reader, 1)).Length == 0) continue;
            var code = CellText(reader, 0).Trim();
            if (reader.IsDBNull(2) || reader.IsDBNull(3))
                throw new InvalidOperationException($"仕入先 {code} のAu明細に数量または単価がないため、集計できません。");
            var quantity = Convert.ToDecimal(reader.GetValue(2), CultureInfo.InvariantCulture);
            var amount = CalculatePayableAmount(quantity, Convert.ToDecimal(reader.GetValue(3), CultureInfo.InvariantCulture));
            var key = (code, quantity < 0 || amount < 0);
            var total = totals.GetValueOrDefault(key);
            totals[key] = (total.Quantity + quantity, total.Amount + amount);
        }
        return totals.OrderBy(row => LedgerMonthlyReport.CodeSortKey(row.Key.Code), StringComparer.Ordinal)
            .ThenBy(row => row.Key.Adjustment)
            .Select(row => new GoldTotal(row.Key.Code, names.GetValueOrDefault(row.Key.Code) ??
                (row.Key.Code.Length == 0 ? "仕入先コードなし" : row.Key.Code), row.Key.Adjustment,
                row.Value.Quantity, row.Value.Amount)).ToArray();
    }
}
