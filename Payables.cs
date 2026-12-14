using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static readonly (string Field, string Label)[] PayableColumns =
    [
        ("KESRNO", "仕入先コード"), ("KENO", "注文書番号"), ("KEBUN", "分納"),
        ("KEHNBN", "品目番号"), ("KENDAY", "納入日"), ("KEKDAY", "検収日"),
        ("KESRQT", "仕入数量"), ("KEUNIT", "単位"), ("KETANC", "仕入単価"),
        ("KEQNNO", "QN"), ("KEBIKO", "摘要"), ("KENHIN", "納品書№"),
        ("KENBAN", "納入番号"), ("KESRSM", "検収済マーク"), ("KESUMI", "仕入済マーク"),
        ("KEJOCD", "状態"), ("KEHEN", "変更"), ("KEBNRI", "分類番号"),
        ("KERECD", "識別"), ("KEAKI1", "空３桁")
    ];

    private async Task ShowPayablesAsync(JsonElement request)
    {
        const int maxRows = 10000;
        var supplier = request.GetProperty("supplier").GetString()?.Trim() ?? "";
        var term = request.TryGetProperty("supplierTerm", out var termValue) ? termValue.GetString()?.Trim() ?? "" : "";
        if (supplier.Length > 64 || (supplier.Length == 0 && term.Length > 64))
            throw new ArgumentException("仕入先コード・仕入先名は64文字以内で指定してください。");
        var start = ParseSearchDate(request, "start");
        var end = ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");

        var result = await WithSignInAsync(signIn => ReadPayables(supplier, term, start, end, maxRows, signIn));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result;
        var truncated = rows.Count > maxRows;
        if (truncated) rows.RemoveAt(maxRows);
        exportName = "買掛残";
        exportHeaders = PayableColumns.Select(column => column.Label).Append("仕入金額").ToArray();
        Send(new { headers = exportHeaders, rows, truncated });
    }

    private static List<string[]> ReadPayables(string supplier, string term, DateOnly start, DateOnly end, int maxRows, SignIn? signIn)
    {
        var settings = ReadSettings();
        var table = SqlIdentifier(settings.Schema) + "." + SqlIdentifier(settings.PayableTable ?? "KAIKAKE");
        const string year = "MOD(KENDAY, 100)";
        const string dateKey = $"((CASE WHEN {year} < 50 THEN 2000 ELSE 1900 END + {year}) * 10000 + INT(KENDAY / 100))";
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.Parameters.Add("start", OdbcType.Int).Value = start.Year * 10000 + start.Month * 100 + start.Day;
        command.Parameters.Add("end", OdbcType.Int).Value = end.Year * 10000 + end.Month * 100 + end.Day;
        connection.Open();
        var supplierFilter = SupplierSearchFilter(command, connection, settings, "KESRNO", supplier, term);
        command.CommandText = $"SELECT {string.Join(", ", PayableColumns.Select(column => column.Field))} " +
            $"FROM {table} WHERE {dateKey} BETWEEN ? AND ?" +
            (supplierFilter.Length > 0 ? $" AND {supplierFilter}" : "") +
            " ORDER BY KENO, KEBUN, KENDAY, KEHEN";
        using var reader = command.ExecuteReader();
        var results = new List<string[]>();
        var quantityIndex = Array.FindIndex(PayableColumns, column => column.Field == "KESRQT");
        var priceIndex = Array.FindIndex(PayableColumns, column => column.Field == "KETANC");
        var dateIndex = Array.FindIndex(PayableColumns, column => column.Field == "KENDAY");
        while (results.Count <= maxRows && reader.Read())
        {
            var row = new string[PayableColumns.Length + 1];
            for (var i = 0; i < PayableColumns.Length; i++)
                row[i] = PayableColumns[i].Field is "KENDAY" or "KEKDAY"
                    ? FormatPayableDate(CellText(reader, i)) : CellText(reader, i);
            if (row[dateIndex].Length == 0) continue;
            if (!reader.IsDBNull(quantityIndex) && !reader.IsDBNull(priceIndex))
            {
                var quantity = Convert.ToDecimal(reader.GetValue(quantityIndex), CultureInfo.InvariantCulture);
                var unitPrice = Convert.ToDecimal(reader.GetValue(priceIndex), CultureInfo.InvariantCulture);
                row[^1] = CalculatePayableAmount(quantity, unitPrice).ToString(CultureInfo.InvariantCulture);
            }
            else row[^1] = "";
            results.Add(row);
        }
        return results;
    }

    private static string FormatPayableDate(string value)
    {
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ||
            number is <= 0 or > 999999 || number != decimal.Truncate(number))
            return "";

        var encoded = (int)number;
        var year = encoded % 100;
        var text = $"{(year < 50 ? 2000 : 1900) + year:D4}-{encoded / 10000:D2}-{encoded / 100 % 100:D2}";
        return DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out _) ? text : "";
    }

    // Power Query rounded the inputs to two places before multiplying.
    private static decimal CalculatePayableAmount(decimal quantity, decimal unitPrice) =>
        decimal.Truncate(decimal.Round(quantity, 2) * decimal.Round(unitPrice, 2));
}
