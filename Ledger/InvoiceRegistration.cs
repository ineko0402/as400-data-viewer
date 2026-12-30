using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

internal sealed record InvoiceSale(string Key, string Qn, string OrderNumber, DateOnly SalesDate,
    string Quantity, decimal BookAmount, decimal? Dollars);

internal sealed partial class Viewer
{
    private sealed record SaleCandidate(string[] Cells, string Code, string Specification, DateOnly Date,
        decimal BookAmount)
    {
        public string Key => Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(new { Specification, Cells })));
    }

    private List<SaleCandidate> invoiceCandidates = [];

    private void RegisterInvoice(JsonElement request)
    {
        var number = request.GetProperty("number").GetString()?.Trim() ?? "";
        var customerName = request.GetProperty("customerName").GetString()?.Trim() ?? "";
        var shipment = ParseSearchDate(request, "shipment");
        if (number.Length == 0 || customerName.Length == 0 || number == "インボイス不明")
            throw new ArgumentException("インボイス番号と客先名を入力してください。");

        var freight = ReadInvoiceNumber(request, "freight", true);
        var manualFreight = request.GetProperty("freightYen").GetString()?.Trim();
        var convertFreight = freight != 0 && string.IsNullOrEmpty(manualFreight);
        var rate = convertFreight ? ReadInvoiceNumber(request, "rate", false) : 0;
        var freightYen = convertFreight ? decimal.Round(freight * rate, 0, MidpointRounding.ToEven)
            : ReadInvoiceNumber(request, "freightYen", true);
        if (freight < 0 || decimal.Round(freight, 2) != freight || freightYen < 0 ||
            decimal.Truncate(freightYen) != freightYen || (convertFreight && rate <= 0))
            throw new ArgumentException("ドル運賃は小数第2位まで、円運賃は整数で入力してください。社内レートは0より大きい値を指定してください。");

        var selected = new List<(SaleCandidate Sale, decimal? Dollars)>();
        var indexes = new HashSet<int>();
        foreach (var entry in request.GetProperty("lines").EnumerateArray())
        {
            var index = entry.GetProperty("index").GetInt32();
            if (index < 0 || index >= invoiceCandidates.Count || !indexes.Add(index))
                throw new ArgumentException("選択した売上明細を確認してください。");
            decimal? dollars = string.IsNullOrWhiteSpace(entry.GetProperty("dollars").GetString())
                ? null : ReadProductDollars(entry);
            selected.Add((invoiceCandidates[index], dollars));
        }
        if (selected.Count == 0)
            throw new ArgumentException("インボイスに含める売上明細を選んでください。");

        var customer = selected[0].Sale.Code;
        if (selected.Any(line => line.Sale.Code != customer) || customer.Length != 2)
            throw new ArgumentException("同じ得意先コードの明細を選んでください。");
        var keys = selected.Select(line => line.Sale.Key).ToHashSet();
        if (invoiceCandidates.Count(sale => keys.Contains(sale.Key)) != keys.Count || keys.Count != selected.Count)
            throw new ArgumentException("表示項目が同じ売上明細が複数あるため、この画面では対象を区別できません。");

        var monthly = selected.OrderBy(line => line.Sale.Date).GroupBy(line => (line.Sale.Date.Year, line.Sale.Date.Month))
            .Select((month, index) =>
            {
                var sales = month.Select(line => new InvoiceSale(line.Sale.Key, line.Sale.Cells[0],
                    line.Sale.Cells[1], line.Sale.Date, line.Sale.Cells[2], line.Sale.BookAmount, line.Dollars)).ToArray();
                // 入力する各明細のドル額は商品代金。運賃は最初の売上月だけに加える。
                return new LedgerRow(customerName, customer, sales[0].SalesDate, sales.Sum(sale => sale.BookAmount),
                    number, shipment, ProductTotal(sales, index == 0 ? freight : 0),
                    index == 0 ? freightYen : 0, null, false, 0, "", sales,
                    index == 0 && convertFreight ? rate : null, index == 0 ? freight : null);
            }).ToArray();

        using (LockLedger())
        {
            var (saved, version) = ReadLedger();
            var registered = saved.Where(row => row.Code == customer &&
                (customer is not ("QA" or "QB" or "QG") || row.Customer == customer)).ToList();
            if (registered.Any(row => string.Equals(row.Invoice, number, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("このインボイス番号は台帳にあります。二重登録できません。");
            if (saved.SelectMany(row => row.Sales ?? []).Any(sale => keys.Contains(sale.Key)))
                throw new InvalidOperationException("選んだ売上明細には登録済みの明細が含まれます。");
            if (registered.Any(row => (row.Invoice is "" or "インボイス不明") &&
                monthly.Any(month => month.SalesDate.Year == row.SalesDate.Year &&
                    month.SalesDate.Month == row.SalesDate.Month)))
                throw new InvalidOperationException("同じ得意先・売上月にインボイス不明の台帳行があります。二重計上を避けるため、この画面からは追加できません。");

            saved.AddRange(monthly);
            WriteLedger(saved, version);
        }
        var message = $"{number} を売上月別に{monthly.Length}行登録しました。";
        if (monthly.Any(row => row.Dollars is null))
            message += "台帳一覧の「USD未入力」から商品代金を入力してください。";
        if (invoiceUnregisteredOnly)
        {
            invoiceCandidates.RemoveAll(sale => keys.Contains(sale.Key));
            invoiceCustomers.RemoveAll(group => group.Sales.Count == 0);
        }
        ShowInvoiceCustomer(customer, message);
    }

    private static decimal ReadProductDollars(JsonElement entry)
    {
        var amount = ReadInvoiceNumber(entry, "dollars", false);
        if (decimal.Round(amount, 2) != amount)
            throw new ArgumentException("各明細のドル額は小数第2位までで入力してください。");
        return amount;
    }

    private static decimal? ProductTotal(InvoiceSale[] sales, decimal freight) =>
        sales.Any(sale => sale.Dollars is null) ? null : sales.Sum(sale => sale.Dollars) + freight;

    private static bool NeedsProductDollars(LedgerRow row) =>
        row.Sales?.Any(sale => sale.Dollars is null) == true;

    private void CompleteProductDollars(JsonElement request)
    {
        using (LockLedger())
        {
            var (items, version) = ReadLedger();
            var index = request.GetProperty("index").GetInt32();
            if (version is null || version != request.GetProperty("version").GetString() ||
                index < 0 || index >= items.Count || !NeedsProductDollars(items[index]))
                throw new InvalidOperationException("台帳一覧を開き直してください。");
            var row = items[index];
            var sales = row.Sales!;
            var lines = request.GetProperty("lines");
            if (lines.GetArrayLength() != sales.Length)
                throw new ArgumentException("明細数を確認してください。");
            var updated = sales.Select((sale, i) => sale with { Dollars = ReadProductDollars(lines[i]) }).ToArray();
            items[index] = row with { Sales = updated, Dollars = ProductTotal(updated, row.FreightDollars ?? 0) };
            WriteLedger(items, version);
            var (saved, savedVersion) = ReadLedger();
            ShowLedger(saved, "商品代金を登録しました。", false, savedVersion);
        }
    }

    private static decimal ReadInvoiceNumber(JsonElement request, string key, bool optional)
    {
        var value = request.GetProperty(key).GetString()?.Trim() ?? "";
        if (optional && value.Length == 0) return 0;
        if (decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out var number))
            return number;
        throw new ArgumentException("外貨、運賃、社内レートを数値で入力してください。");
    }
}
