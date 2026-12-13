using System.Globalization;

internal static class LedgerMonthlyReport
{
    public static DateOnly Cutoff(DateOnly month) =>
        new(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));

    public static DateOnly? PaymentDate(LedgerRow row) => row.Advance ? null : row.PaymentDate;

    public static decimal OutstandingAt(LedgerRow row, DateOnly cutoff) =>
        row.Advance ? 0 : PaymentDate(row) > cutoff ? row.BookAmount : row.Balance;

    public static (string Code, string Name) CustomerKey(LedgerRow row) =>
        (row.Code, row.Code is "" or "QA" or "QB" or "QG" ? row.Customer : "");

    // 得意先コードの2文字目は半角カナを英字より先に並べる。
    public static string CodeSortKey(string code) =>
        code.Length >= 2 && code[1] is >= 'ｱ' and <= 'ﾝ' ? code[..1] + "0" + code[1..] :
        code.Length >= 2 ? code[..1] + "1" + code[1..] : code;

    public static (string[] Headers, List<string[]> Rows) Build(IEnumerable<LedgerRow> items, DateOnly month)
    {
        var current = new DateOnly(month.Year, month.Month, 1);
        var cutoff = Cutoff(month);
        var older = current.AddMonths(-12);
        var headers = new[] { "客先" }
            .Concat(Enumerable.Range(0, 12).Select(i => current.AddMonths(-i).ToString("yyyy-MM", CultureInfo.InvariantCulture)))
            .Append(older.ToString("yyyy-MM", CultureInfo.InvariantCulture) + "以前")
            .Append("客先別合計").ToArray();
        var totals = new decimal[13];
        var output = new List<string[]>();
        static IEnumerable<string> Format(decimal[] values) => values.Append(values.Sum())
            .Select(value => value.ToString(CultureInfo.InvariantCulture));
        var groups = items.Where(row => !row.Advance && row.SalesDate <= cutoff)
            .GroupBy(CustomerKey)
            .OrderBy(group => CodeSortKey(group.Key.Code), StringComparer.Ordinal)
            .ThenBy(group => group.Key.Name, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var amounts = new decimal[13];
            foreach (var row in group)
            {
                var offset = (current.Year - row.SalesDate.Year) * 12 + current.Month - row.SalesDate.Month;
                amounts[Math.Min(offset, 12)] += OutstandingAt(row, cutoff);
            }
            if (amounts.All(amount => amount == 0)) continue;
            for (var i = 0; i < totals.Length; i++) totals[i] += amounts[i];
            var name = group.First().Customer;
            var label = string.IsNullOrEmpty(group.Key.Code) ? name : group.Key.Code + "/" + name;
            output.Add(new[] { label }.Concat(Format(amounts)).ToArray());
        }

        output.Add(new[] { "合計" }.Concat(Format(totals)).ToArray());
        return (headers, output);
    }
}
