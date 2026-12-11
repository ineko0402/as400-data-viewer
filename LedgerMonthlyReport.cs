using System.Globalization;

internal static class LedgerMonthlyReport
{
    public static (string[] Headers, List<string[]> Rows) Build(IEnumerable<LedgerRow> items, DateOnly month)
    {
        var current = new DateOnly(month.Year, month.Month, 1);
        var first = current.AddMonths(-12);
        var next = current.AddMonths(1);
        var headers = new[] { "得意先コード", "客先名", "それ以前" }
            .Concat(Enumerable.Range(0, 13).Select(i => first.AddMonths(i).ToString("yyyy-MM", CultureInfo.InvariantCulture)))
            .Append("合計").ToArray();
        var totals = new decimal[14];
        var output = new List<string[]>();
        static IEnumerable<string> Format(decimal[] values) => values.Append(values.Sum())
            .Select(value => value.ToString(CultureInfo.InvariantCulture));
        var groups = items.Where(row => !row.Advance && row.SalesDate < next)
            .GroupBy(row => (row.Code, Name: row.Code is "" or "QA" or "QB" or "QG" ? row.Customer : ""))
            .OrderBy(group => group.Key.Code, StringComparer.Ordinal).ThenBy(group => group.Key.Name, StringComparer.Ordinal);

        foreach (var group in groups)
        {
            var amounts = new decimal[14];
            foreach (var row in group)
            {
                var net = row.PaymentDate is { } payment && payment >= next ? row.BookAmount : row.Balance;
                var offset = (row.SalesDate.Year - first.Year) * 12 + row.SalesDate.Month - first.Month;
                amounts[Math.Max(0, offset + 1)] += net;
            }
            if (amounts.All(amount => amount == 0)) continue;
            for (var i = 0; i < totals.Length; i++) totals[i] += amounts[i];
            output.Add(new[] { group.Key.Code, group.First().Customer }.Concat(Format(amounts)).ToArray());
        }

        output.Add(new[] { "", "合計" }.Concat(Format(totals)).ToArray());
        return (headers, output);
    }
}
