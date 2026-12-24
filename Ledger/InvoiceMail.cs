using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private void ShowInvoiceMail(JsonElement request)
    {
        var (rows, version) = ReadLedger();
        if (version is null || request.GetProperty("version").GetString() != version)
            throw new InvalidOperationException("台帳が変更されました。台帳一覧を開き直してください。");
        var index = request.GetProperty("index").GetInt32();
        if (index < 0 || index >= rows.Count) throw new ArgumentException("得意先を選び直してください。");
        var customer = rows[index];
        var key = LedgerMonthlyReport.CustomerKey(customer);
        var customerRows = rows.Where(row => LedgerMonthlyReport.CustomerKey(row) == key && !row.Advance).ToArray();
        var yen = request.TryGetProperty("currency", out var currency) && currency.GetString() == "JPY";
        customerRows = customerRows.Where(row => row.PendingDeduction is null).ToArray();
        string Format(decimal amount) => yen
            ? amount.ToString("N0", CultureInfo.InvariantCulture) + " JPY" : Usd(amount);
        var groups = customerRows.Where(row => !IsUnknownInvoice(row))
            .GroupBy(row => row.Invoice, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        var lines = new List<string> { customer.Customer };
        decimal total = 0;
        bool incomplete = false;
        bool hasConfirmedAmount = false;
        foreach (var group in groups)
        {
            var unpaid = group.Where(row => row.Outstanding != 0).ToArray();
            if (unpaid.Length == 0) continue;
            var latest = group.Max(row => row.ShipmentDate);
            bool missingAmount = !yen && unpaid.Any(row => row.Dollars is null || row.AppliedAmount != 0);
            var amount = unpaid.Sum(row => yen ? row.Outstanding : row.Dollars ?? 0);
            if (!missingAmount)
            {
                total += amount;
                hasConfirmedAmount = true;
            }
            incomplete |= missingAmount;
            var number = "#" + group.Key.TrimStart('#');
            var date = latest?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "出荷日未登録";
            lines.Add($"{number} {date} {(missingAmount ? "外貨残高要確認" : Format(amount))}");
        }
        foreach (var row in customerRows.Where(row => IsUnknownInvoice(row) && row.Outstanding != 0)
            .OrderBy(row => row.SalesDate).ThenBy(row => row.ShipmentDate))
        {
            var date = row.ShipmentDate?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "出荷日未登録";
            var salesDate = row.SalesDate.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture);
            var amount = "外貨額未登録";
            if (yen)
            {
                amount = Format(row.Outstanding);
                total += row.Outstanding;
                hasConfirmedAmount = true;
            }
            else if (row.AppliedAmount != 0) amount = "外貨残高要確認";
            else if (row.Dollars is decimal dollars)
            {
                amount = Usd(dollars);
                total += dollars;
                hasConfirmedAmount = true;
            }
            incomplete |= !yen && (row.Dollars is null || row.AppliedAmount != 0);
            lines.Add($"インボイス不明 {date} {amount}（売上日 {salesDate}）");
        }
        if (lines.Count == 1)
        {
            Send(new { invoiceMail = "", invoiceMailStatus = "未入金のインボイスはありません。" });
            return;
        }

        lines.Add((incomplete ? "合計（外貨残高が確定した分） " : "合計 ") + (hasConfirmedAmount ? Format(total) : "なし"));
        Send(new { invoiceMail = string.Join("\r\n", lines),
            invoiceMailStatus = incomplete ? "外貨残高が確定できないインボイスがあります。" : "" });
    }

    private static bool IsUnknownInvoice(LedgerRow row) => row.Invoice.Trim() is "" or "インボイス不明";

    private static string Usd(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture) + " USD";
}
