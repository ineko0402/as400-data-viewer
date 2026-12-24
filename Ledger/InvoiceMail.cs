using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record InvoiceMailEntry(int Index, string Label, decimal? Amount, string MissingAmount, string Detail = "")
    {
        public string Format(Func<decimal, string> amount) =>
            $"{Label} {(Amount.HasValue ? amount(Amount.Value) : MissingAmount)}{Detail}";
    }

    private void ShowInvoiceMail(JsonElement request)
    {
        var (rows, version) = ReadLedger();
        if (version is null || request.GetProperty("version").GetString() != version)
            throw new InvalidOperationException("台帳が変更されました。台帳一覧を開き直してください。");
        var index = request.GetProperty("index").GetInt32();
        if (index < 0 || index >= rows.Count) throw new ArgumentException("得意先を選び直してください。");
        var customer = rows[index];
        var key = LedgerMonthlyReport.CustomerKey(customer);
        var customerRows = rows.Select((row, index) => (Row: row, Index: index))
            .Where(item => LedgerMonthlyReport.CustomerKey(item.Row) == key &&
                !item.Row.Advance && item.Row.PendingDeduction is null).ToArray();
        var yen = request.TryGetProperty("currency", out var currency) && currency.GetString() == "JPY";
        string Format(decimal amount) => yen
            ? amount.ToString("N0", CultureInfo.InvariantCulture) + " JPY" : Usd(amount);
        static string Date(DateOnly? date) =>
            date?.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) ?? "出荷日未登録";

        var entries = new List<InvoiceMailEntry>();
        var groups = customerRows.Where(item => !IsUnknownInvoice(item.Row))
            .GroupBy(item => item.Row.Invoice, StringComparer.OrdinalIgnoreCase)
            .OrderBy(group => group.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var unpaid = group.Where(item => item.Row.Outstanding != 0).ToArray();
            if (unpaid.Length == 0) continue;
            decimal? amount = yen ? unpaid.Sum(item => item.Row.Outstanding)
                : unpaid.Any(item => item.Row.Dollars is null || item.Row.AppliedAmount != 0)
                    ? null : unpaid.Sum(item => item.Row.Dollars!.Value);
            entries.Add(new(unpaid[0].Index, $"#{group.Key.TrimStart('#')} {Date(group.Max(item => item.Row.ShipmentDate))}",
                amount, "外貨残高要確認"));
        }
        foreach (var item in customerRows.Where(item => IsUnknownInvoice(item.Row) && item.Row.Outstanding != 0)
            .OrderBy(item => item.Row.SalesDate).ThenBy(item => item.Row.ShipmentDate))
        {
            var row = item.Row;
            entries.Add(new(item.Index, $"インボイス不明 {Date(row.ShipmentDate)}",
                yen ? row.Outstanding : row.AppliedAmount != 0 ? null : row.Dollars,
                row.AppliedAmount != 0 ? "外貨残高要確認" : "外貨額未登録", $"（売上日 {Date(row.SalesDate)}）"));
        }

        var choices = entries.Select(entry => new { index = entry.Index, text = entry.Format(Format) }).ToArray();
        var selected = entries;
        if (request.TryGetProperty("selected", out var selection))
        {
            var indexes = selection.EnumerateArray().Select(value => value.GetInt32()).ToHashSet();
            selected = entries.Where(entry => indexes.Contains(entry.Index)).ToList();
            if (selected.Count != indexes.Count) throw new ArgumentException("メールに載せる明細を選び直してください。");
        }

        var message = "";
        var status = "";
        if (selected.Count == 0)
        {
            status = entries.Count == 0 ? "未入金のインボイスはありません。" : "メールに載せる明細を選んでください。";
        }
        else
        {
            var confirmed = selected.Where(entry => entry.Amount.HasValue).ToArray();
            var incomplete = confirmed.Length != selected.Count;
            var total = confirmed.Length == 0 ? "なし" : Format(confirmed.Sum(entry => entry.Amount!.Value));
            var label = incomplete ? "合計（外貨残高が確定した分） " : "合計 ";
            message = string.Join("\r\n", selected.Select(entry => entry.Format(Format)).Prepend(customer.Customer).Append(label + total));
            if (incomplete) status = "外貨残高が確定できないインボイスがあります。";
        }
        Send(new { invoiceMail = message, invoiceMailStatus = status, invoiceMailChoices = choices });
    }

    private static bool IsUnknownInvoice(LedgerRow row) => row.Invoice.Trim() is "" or "インボイス不明";

    private static string Usd(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture) + " USD";
}
