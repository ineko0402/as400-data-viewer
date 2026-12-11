using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static bool CanSettle(LedgerRow row) => !row.Advance && row.PaymentDate is null &&
        row.AppliedAmount == 0 && row.Balance != 0 && row.Invoice is not ("" or "インボイス不明");

    private static (string Code, string Name) CustomerKey(LedgerRow row) =>
        (row.Code, row.Code is "" or "QA" or "QB" or "QG" ? row.Customer : "");

    private void SettleLedger(JsonElement request)
    {
        var date = ParseSearchDate(request, "date");
        var expected = request.GetProperty("version").GetString();
        var selected = request.GetProperty("indexes").EnumerateArray().Select(item => item.GetInt32()).ToArray();
        if (selected.Length == 0 || selected.Length != selected.Distinct().Count())
            throw new ArgumentException("消し込む行を選択してください。");

        using (LockLedger())
        {
            var (items, version) = ReadLedger();
            if (version is null || expected != version)
                throw new InvalidOperationException("台帳が更新されました。「保存済みを表示」で開き直してください。");
            if (selected.Any(index => index < 0 || index >= items.Count || !CanSettle(items[index])))
                throw new InvalidOperationException("消し込めるのは入金未登録のインボイス行です。");
            var candidates = selected.Select(index => items[index]).ToArray();
            var key = CustomerKey(candidates[0]);
            if (candidates.Any(row => CustomerKey(row) != key))
                throw new InvalidOperationException("同じ得意先の行を選択してください。");
            if (candidates.Sum(row => row.Balance) <= 0)
                throw new InvalidOperationException("選択行の帳簿残の合計は0円より大きい必要があります。");
            if (candidates.Any(row => row.SalesDate > date))
                throw new InvalidOperationException("入金日は選択行の売上日以降を指定してください。");

            var receiptId = Guid.NewGuid();
            foreach (var index in selected)
            {
                var row = items[index];
                items[index] = row with { AppliedAmount = row.BookAmount, PaymentDate = date, ReceiptId = receiptId };
            }
            WriteLedger(items, version);
            var (saved, savedVersion) = ReadLedger();
            var months = candidates.GroupBy(row => row.SalesDate.ToString("yyyy-MM", CultureInfo.InvariantCulture))
                .OrderBy(group => group.Key)
                .Select(group => new[] { group.Key, group.Sum(row => row.Balance).ToString("N0", CultureInfo.InvariantCulture) })
                .ToArray();
            ShowLedger(saved, $"{date:yyyy-MM-dd} の入金として{selected.Length:N0}行を消し込みました。",
                false, savedVersion, months);
        }
    }

    private void ShowLedgerReport(JsonElement request)
    {
        var month = ParseSearchDate(request, "month");
        var (items, _) = ReadLedger();
        var report = LedgerMonthlyReport.Build(items, month);
        rows = report.Rows;
        exportHeaders = report.Headers;
        exportName = $"得意先別未入金残_{month:yyyy-MM}";
        a4LandscapeReport = true;
        Send(new { rows, headers = exportHeaders, report = true, month = month.ToString("yyyy-MM", CultureInfo.InvariantCulture) });
    }
}
