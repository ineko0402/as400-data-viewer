using System.Text.Json;

internal sealed partial class Viewer
{
    private static bool CanForecast(LedgerRow row) => row.Outstanding != 0 && row.PendingDeduction is null;

    private void ShowPaymentForecast()
    {
        var (items, version) = ReadLedger();
        var preferences = ReadLedgerPreferences();
        var rules = preferences.Rules.ToDictionary(rule => NormalizePaymentCode(rule.Code));
        var details = items.Select((row, index) => (row, index)).Where(item => CanForecast(item.row))
            .Select(item =>
            {
                var row = item.row;
                DateOnly? date = row.ShipmentDate is { } shipment && rules.TryGetValue(NormalizePaymentCode(row.Code), out var rule)
                    ? rule.Calculate(shipment) : null;
                decimal? usd = row.AppliedAmount == 0 ? row.Dollars : null;
                return new { item.index, row.Code, row.Customer, row.Invoice, row.ShipmentDate,
                    date = row.ExpectedPaymentDate ?? date, manual = row.ExpectedPaymentDate, yen = row.Outstanding, usd };
            }).ToArray();

        var groups = details.GroupBy(row => (row.Code,
                Name: row.Code is "" or "QA" or "QB" or "QG" ? row.Customer : "",
                Month: row.date?.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture)))
            .OrderBy(group => LedgerMonthlyReport.CodeSortKey(group.Key.Code), StringComparer.Ordinal)
            .ThenBy(group => group.Key.Name, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Month is null)
            .ThenBy(group => group.Key.Month)
            .Select(group => new { group.Key.Code, group.First().Customer, group.Key.Month,
                yen = group.Sum(row => row.yen),
                usd = group.Any(row => row.usd.HasValue) ? group.Sum(row => row.usd) : null,
                usdIncomplete = group.Any(row => !row.usd.HasValue), details = group.OrderBy(row => row.date).ThenBy(row => row.Invoice) });
        Send(new { ledgerForecast = true, version, preferences.Rules, groups });
    }

    private void SavePaymentForecastDate(JsonElement request)
    {
        using (LockLedger())
        {
            var (items, version) = ReadLedger();
            if (version is null || request.GetProperty("version").GetString() != version)
                throw new InvalidOperationException("台帳が更新されました。入金予定を開き直してください。");
            var index = request.GetProperty("index").GetInt32();
            if (index < 0 || index >= items.Count || !CanForecast(items[index]))
                throw new ArgumentException("変更する明細を選び直してください。");
            DateOnly? date = request.GetProperty("date").GetString() is "" ? null : ParseSearchDate(request, "date");
            items[index] = items[index] with { ExpectedPaymentDate = date };
            WriteLedger(items, version);
        }
        ShowPaymentForecast();
    }

    private void CorrectLedgerShipment(JsonElement request)
    {
        using (LockLedger())
        {
            var (items, version) = ReadLedger();
            var index = request.GetProperty("index").GetInt32();
            if (version is null || request.GetProperty("version").GetString() != version ||
                index < 0 || index >= items.Count)
                throw new InvalidOperationException("台帳が更新されました。台帳一覧を開き直してください。");
            DateOnly? date = request.GetProperty("date").GetString() is "" ? null : ParseSearchDate(request, "date");
            items[index] = items[index] with { ShipmentDate = date };
            WriteLedger(items, version);
        }
        LoadLedger();
    }
}
