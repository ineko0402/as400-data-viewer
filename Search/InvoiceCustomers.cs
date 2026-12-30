using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record InvoiceCustomer(string Code, string Name, List<SaleCandidate> Sales);
    private List<InvoiceCustomer> invoiceCustomers = [];
    private bool invoiceUnregisteredOnly;

    private async Task SearchInvoiceCustomersAsync(JsonElement request, DateOnly start, DateOnly end,
        int? qn, string customer, string term)
    {
        invoiceCustomers = [];
        var overseas = request.GetProperty("overseasOnly").GetBoolean();
        invoiceUnregisteredOnly = request.GetProperty("unregisteredOnly").GetBoolean();
        var registered = invoiceUnregisteredOnly
            ? ReadLedger().Rows.SelectMany(row => row.Sales ?? []).Select(sale => sale.Key).ToHashSet()
            : null;
        var settings = ReadSettings();
        var config = settings.Receivables ?? throw new InvalidOperationException("売掛残の接続設定が必要です。");
        var schema = SqlIdentifier(settings.Schema);
        invoiceCustomers = await WithSignInAsync(credentials =>
        {
            using var connection = CreateConnection(settings.Dsn!, credentials);
            connection.Open();
            var master = ReadSalesCustomerGroups(connection, schema, config);
            using var command = CreateReceivableQuery(connection, schema, config, start, end, [], qn: qn);
            return ReadReceivableRows(command)
                .Where(sale => sale.Code.Length == 2 &&
                    (!overseas || IsOverseasGroup(master.GetValueOrDefault(sale.Code).Group)) &&
                    registered?.Contains(sale.Key) != true)
                .GroupBy(sale => sale.Code)
                .Select(group => new InvoiceCustomer(group.Key, master.GetValueOrDefault(group.Key).Name ?? "", group.ToList()))
                .OrderBy(group => LedgerMonthlyReport.CodeSortKey(group.Code), StringComparer.Ordinal).ToList();
        }) ?? throw new InvalidOperationException("サインオンをキャンセルしました。");

        if (customer.Length == 0 && term.Length > 0)
            customer = FindMasterCodes(invoiceCustomers.Select(group => new[] { group.Code, group.Name }).ToList(), term)
                .FirstOrDefault() ?? term;
        ShowInvoiceCustomer(customer);
    }

    private void ShowInvoiceCustomer(string code, string? message = null)
    {
        var current = invoiceCustomers.Find(group => group.Code == code);
        if (current is null && message is not null)
        {
            var key = LedgerMonthlyReport.CodeSortKey(code);
            current = invoiceCustomers.Find(group =>
                string.CompareOrdinal(LedgerMonthlyReport.CodeSortKey(group.Code), key) > 0)
                ?? invoiceCustomers.LastOrDefault();
        }
        if (code.Length == 0) current = invoiceCustomers.FirstOrDefault();
        invoiceCandidates = current?.Sales ?? [];
        rows = invoiceCandidates.Select(sale => sale.Cells).ToList();
        exportHeaders = ReceivableHeaders;
        exportName = "売掛残";
        Send(new { headers = exportHeaders, rows, sales = true, invoice = true,
            invoiceCustomers = invoiceCustomers.Select(group => new[] { group.Code, group.Name }),
            customerCode = current?.Code ?? "", invoiceCustomerName = current?.Name ?? "",
            invoiceSaved = message is not null, message });
    }
}
