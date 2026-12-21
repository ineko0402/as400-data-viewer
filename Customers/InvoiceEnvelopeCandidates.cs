using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record EnvelopeCustomer(string Code, string Name, string AsClosing, string ActualClosing,
        string BillingCategory, string Delivery);

    private EnvelopeCustomer[] ReadEnvelopeCustomers()
    {
        var profiles = ReadCustomerProfiles().Where(item => item.Code.Length == 2)
            .ToLookup(item => item.Code, StringComparer.OrdinalIgnoreCase);
        return customerReferences.Select(pair =>
        {
            var profile = profiles[pair.Key].FirstOrDefault();
            string Field(string key) => profile?.Fields.GetValueOrDefault(key) ?? "";
            var name = Field("name");
            return new EnvelopeCustomer(pair.Key, name.Length > 0 ? name : pair.Value.FullName.Length > 0
                ? pair.Value.FullName : pair.Value.Name, NormalizeClosingDay(pair.Value.ClosingDay),
                NormalizeClosingDay(Field("closingDay")), Field("billingCategory"), Field("billingMethod"));
        }).ToArray();
    }

    private static string NormalizeClosingDay(string value)
    {
        var text = value.Trim().Normalize(System.Text.NormalizationForm.FormKC);
        if (text is "月末" or "月末日") return "31";
        return int.TryParse(text.TrimEnd('日'), NumberStyles.None, CultureInfo.InvariantCulture, out int day) &&
            day is >= 1 and <= 31 ? day.ToString(CultureInfo.InvariantCulture) : "";
    }

    private void ShowEnvelopeClosingDays()
    {
        var customers = ReadEnvelopeCustomers();
        Send(new { envelopeClosingDays = new {
            as400 = customers.Select(item => item.AsClosing).Where(day => day.Length > 0).Distinct().OrderBy(day => int.Parse(day)).ToArray(),
            actual = customers.Select(item => item.ActualClosing).Where(day => day.Length > 0).Distinct().OrderBy(day => int.Parse(day)).ToArray()
        } });
    }

    private async Task ShowEnvelopeCandidatesAsync(JsonElement request)
    {
        var start = ParseSearchDate(request, "start");
        var end = ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");
        var day = NormalizeClosingDay(request.GetProperty("closing").GetString() ?? "");
        if (day.Length == 0) throw new ArgumentException("締め日を選択してください。");
        bool actual = request.GetProperty("source").GetString() == "actual";
        var customers = ReadEnvelopeCustomers()
            .Where(item => (actual ? item.ActualClosing : item.AsClosing) == day)
            .ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);
        if (customers.Count == 0)
        {
            Send(new { envelopeCandidates = Array.Empty<object>() });
            return;
        }

        var snapshot = ReadSavedAddressBook();
        var invoiceDestinations = snapshot.Destinations.Where(item => item.Use.HasFlag(AddressBookImport.DestinationUse.Invoice))
            .ToLookup(item => item.CustomerUuid);
        var destinations = snapshot.Customers.ToLookup(item => item.As400Code, StringComparer.OrdinalIgnoreCase);
        var settings = ReadSettings();
        var config = settings.Receivables ?? throw new InvalidOperationException("売掛残の接続設定が必要です。");
        var sales = await WithSignInAsync(credentials =>
        {
            using var connection = CreateConnection(settings.Dsn!, credentials);
            connection.Open();
            using var command = CreateReceivableQuery(connection, SqlIdentifier(settings.Schema), config, start, end,
                customers.Keys.ToArray(), hasTerm: true);
            return ReadReceivableRows(command).Take(10001).ToArray();
        });
        if (sales is null) throw new InvalidOperationException("サインオンをキャンセルしました。");
        if (sales.Length > 10000) throw new InvalidOperationException("売上明細が10,000件を超えます。期間を短くして再検索してください。");

        var groups = sales.Where(sale => customers.ContainsKey(sale.Code))
            .GroupBy(sale => sale.Code, StringComparer.OrdinalIgnoreCase)
            .Select(group => new {
                customer = customers[group.Key],
                destinations = destinations[group.Key].SelectMany(company => invoiceDestinations[company.CustomerUuid]
                    .Select(item => new { item, number = item.DisplayNumber(company), company = company.Name })),
                orders = group.Select((sale, index) => (sale, index)).GroupBy(entry =>
                {
                    var order = entry.sale.Cells[1];
                    var qn = entry.sale.Cells[0];
                    bool individual = group.Key.ToUpperInvariant() is "QA" or "QB" or "QG";
                    var qualifier = !individual && order.Length > 0 ? "" :
                        qn.Length > 0 && qn != "0" ? qn : $"行 {entry.index + 1}";
                    return (Order: order, Qualifier: qualifier);
                })
                    .Select(order => new {
                        order = order.Key.Order,
                        qns = string.Join(" / ", order.Select(entry => entry.sale.Cells[0]).Where(qn => qn.Length > 0 && qn != "0").Distinct()),
                        count = order.Count(),
                        start = order.Min(entry => entry.sale.Date).ToString("yyyy-MM-dd"),
                        end = order.Max(entry => entry.sale.Date).ToString("yyyy-MM-dd"),
                        amount = order.Sum(entry => entry.sale.BookAmount)
                    })
            }).ToArray();
        Send(new { envelopeCandidates = groups });
    }
}
