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
        var groups = rows.Where(row => LedgerMonthlyReport.CustomerKey(row) == key && !row.Advance &&
                row.Invoice is not ("" or "インボイス不明"))
            .GroupBy(row => row.Invoice, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        var lines = new List<string> { customer.Customer };
        decimal total = 0;
        bool incomplete = false;
        foreach (var group in groups)
        {
            var unpaid = group.Where(row => row.Outstanding != 0).ToArray();
            if (unpaid.Length == 0) continue;
            var latest = group.Max(row => row.ShipmentDate);
            bool missingAmount = unpaid.Any(row => row.Dollars is null || row.AppliedAmount != 0);
            var amount = unpaid.Sum(row => row.Dollars ?? 0);
            if (!missingAmount) total += amount;
            incomplete |= missingAmount;
            var number = "#" + group.Key.TrimStart('#');
            var date = latest?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "出荷日未登録";
            lines.Add($"{number} {date} {(missingAmount ? "外貨残高要確認" : Usd(amount))}");
        }
        if (lines.Count == 1)
        {
            Send(new { invoiceMail = "", invoiceMailStatus = "未入金のインボイスはありません。" });
            return;
        }

        lines.Add((incomplete ? "合計（外貨残高が確定した分） " : "合計 ") + Usd(total));
        Send(new { invoiceMail = string.Join("\r\n", lines),
            invoiceMailStatus = incomplete ? "外貨残高が確定できないインボイスがあります。" : "" });
    }

    private static string Usd(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture) + " USD";
}
