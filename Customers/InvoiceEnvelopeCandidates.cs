using System.Data.Odbc;
using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record EnvelopeCustomer(string Code, string Name, string AsClosing,
        string BillingCategory, string Delivery, string Region, FaxDestination[] FaxDestinations, InvoiceSite[] InvoiceSites, string FormalName, InvoiceMailTemplate[] InvoiceMail, InvoiceMethods? InvoiceDeliveryMethods, string Email);

    private EnvelopeCustomer[] ReadEnvelopeCustomers()
    {
        var profiles = ReadCustomerProfiles().Where(item => item.Code.Length == 2)
            .ToLookup(item => item.Code, StringComparer.OrdinalIgnoreCase);
        return customerReferences.Select(pair =>
        {
            var profile = profiles[pair.Key].FirstOrDefault();
            string Field(string key) => profile?.Fields.GetValueOrDefault(key) ?? "";
            var name = Field("name");
            if (name.Length == 0) name = pair.Value.FullName.Length > 0 ? pair.Value.FullName : pair.Value.Name;
            var fax = profile?.FaxDestinations ?? [];
            if (fax.Length == 0 && Field("fax").Length > 0)
            {
                var recipient = Field("recipient");
                fax = [new("従来のFAX番号", recipient.Length > 0 ? recipient : name, "", "", Field("fax"))];
            }
            return new EnvelopeCustomer(pair.Key, name, NormalizeClosingDay(pair.Value.ClosingDay),
                Field("billingCategory"), Field("billingMethod"), Field("region"), fax, profile?.InvoiceSites ?? [], pair.Value.FullName.Length > 0 ? pair.Value.FullName : name,
                profile?.InvoiceMail ?? [], profile?.InvoiceDeliveryMethods, Field("email"));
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
            as400 = customers.Select(item => item.AsClosing).Where(day => day.Length > 0).Distinct().OrderBy(day => int.Parse(day)).ToArray()
        } });
    }

    private async Task ShowEnvelopeCandidatesAsync(JsonElement request)
    {
        var day = NormalizeClosingDay(request.GetProperty("closing").GetString() ?? "");
        if (day.Length == 0) throw new ArgumentException("締め日を選択してください。");
        var activeCustomers = ReadEnvelopeCustomers();
        var customers = activeCustomers
            .Where(item => item.AsClosing == day)
            .ToDictionary(item => item.Code, StringComparer.OrdinalIgnoreCase);
        if (customers.Count == 0)
        {
            Send(new { envelopeCandidates = Array.Empty<object>() });
            return;
        }

        var snapshot = ReadSavedAddressBook();
        var invoiceDestinations = snapshot.Destinations.Where(item => item.Use.HasFlag(AddressBookImport.DestinationUse.Invoice))
            .ToLookup(item => item.CustomerUuid);
        var profilesById = ReadCustomerProfiles().ToDictionary(item => item.Id);
        var destinations = snapshot.Customers.ToLookup(item => item.As400Code.Length > 0 ? item.As400Code :
            profilesById.GetValueOrDefault(item.CustomerUuid)?.Code ?? "", StringComparer.OrdinalIgnoreCase);
        var settings = ReadSettings();
        var config = settings.Receivables ?? throw new InvalidOperationException("売掛残の接続設定が必要です。");
        var billingGroups = activeCustomers
            .Where(customer => customer.AsClosing.Length > 0)
            .Select(customer => (customer.Code, Prefix: InvoiceGroupKey(settings, customer.Code)))
            .Where(group => !string.IsNullOrWhiteSpace(group.Prefix))
            .ToArray();
        var billingParents = billingGroups.Select(group => group.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = await WithSignInAsync(credentials =>
        {
            using var connection = CreateConnection(settings.Dsn!, credentials);
            connection.Open();
            var schema = SqlIdentifier(settings.Schema);
            var members = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var group in billingGroups)
                members.UnionWith(ReadInvoiceGroupCodes(connection, schema, group.Prefix, group.Code));
            members.ExceptWith(billingParents);

            var codes = customers.Keys.Where(code => !members.Contains(code)).ToArray();
            var balances = codes.Length == 0
                ? new Dictionary<string, (decimal? Current, decimal? Next, string Group)>(StringComparer.OrdinalIgnoreCase)
                : ReadEnvelopeInvoiceAmounts(connection, schema, config, codes);
            return new { codes, balances };
        });
        if (result is null) throw new InvalidOperationException("サインオンをキャンセルしました。");
        var groups = result.codes.Select(code => customers[code])
            .OrderBy(customer => LedgerMonthlyReport.CodeSortKey(customer.Code), StringComparer.Ordinal)
            .Select(customer =>
            {
                var balance = result.balances.GetValueOrDefault(customer.Code);
                return new
                {
                    customer,
                    groupKey = InvoiceGroupKey(settings, customer.Code),
                    overseas = customer.Code.Equals("QG", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(balance.Group, "G", StringComparison.OrdinalIgnoreCase) || customer.Region.Trim() == "海外",
                    nextAmount = balance.Next,
                    currentAmount = balance.Current,
                    candidate = balance.Next is not (null or 0) ? "次回請求高" :
                        balance.Current is not (null or 0) ? "今回請求高" : "",
                    destinations = destinations[customer.Code].SelectMany(company => invoiceDestinations[company.CustomerUuid]
                        .Select(item => new { item, number = item.DisplayNumber(company), company = company.Name }))
                };
            }).ToArray();
        Send(new { envelopeCandidates = groups });
    }

    private static string? InvoiceGroupKey(DatabaseSettings settings, string code) =>
        settings.InvoiceGroups is null
            ? code == "A0" ? "TKA " : null
            : settings.InvoiceGroups.GetValueOrDefault(code);

    private async Task ShowInvoiceOrdersAsync(JsonElement request)
    {
        var code = request.GetProperty("code").GetString() ?? "";
        if (!customerReferences.ContainsKey(code)) throw new ArgumentException("得意先を選び直してください。");
        var start = ParseSearchDate(request, "start");
        var end = ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");
        var settings = ReadSettings();
        var config = settings.Receivables ?? throw new InvalidOperationException("売掛残の接続設定が必要です。");
        var result = await WithSignInAsync(credentials =>
        {
            using var connection = CreateConnection(settings.Dsn!, credentials);
            connection.Open();
            var schema = SqlIdentifier(settings.Schema);
            var codes = ReadInvoiceGroupCodes(connection, schema, InvoiceGroupKey(settings, code), code);
            using var query = CreateReceivableQuery(connection, schema, config, start, end, codes, hasTerm: true);
            var lines = ReadReceivableRows(query).Take(10001).ToArray();
            if (lines.Length > 10000)
                throw new InvalidOperationException("売上明細が10,000件を超えます。期間を短くして再検索してください。");
            return new { codes, rows = lines.Select(line => new { code = line.Code, qn = line.Cells[0],
                order = line.Cells[1], date = line.Date.ToString("yyyy-MM-dd"), amount = line.BookAmount }).ToArray() };
        });
        if (result is null) throw new InvalidOperationException("サインオンをキャンセルしました。");
        Send(new { invoiceOrders = result });
    }

    private static string[] ReadInvoiceGroupCodes(OdbcConnection connection, string schema, string? prefix, string code)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return [code];
        if (!System.Text.RegularExpressions.Regex.IsMatch(prefix, @"\ATK[A-Z0-9][ A-Z0-9]?\z"))
            throw new InvalidOperationException("まとめ請求のSRX1800キーを確認してください。");
        using var query = connection.CreateCommand();
        query.CommandTimeout = 30;
        query.CommandText = $"SELECT RXDATA FROM {schema}.SRX1800 WHERE RXRECD = 'RX' AND RXJOCD = ' ' AND RXBAN LIKE ? ORDER BY RXBAN";
        query.Parameters.Add("prefix", OdbcType.VarChar).Value = prefix + "%";
        using var reader = query.ExecuteReader();
        var members = new List<string>();
        while (reader.Read())
        {
            var data = CellText(reader, 0).TrimEnd();
            if (data.Length >= 2 && System.Text.RegularExpressions.Regex.IsMatch(data[..2], @"\A[A-Z0-9ｦ-ﾟ]{2}\z"))
                members.Add(data[..2]);
        }
        if (members.Count == 0)
            throw new InvalidOperationException("SRX1800に有効なまとめ請求の得意先が見つかりませんでした。");
        return members.Prepend(code).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static Dictionary<string, (decimal? Current, decimal? Next, string Group)> ReadEnvelopeInvoiceAmounts(
        OdbcConnection connection, string schema, ReceivableSettings config, string[] codes)
    {
        var code = ConfiguredColumn(config.CustomerColumns, "Code");
        var status = ConfiguredColumn(config.CustomerColumns, "Status");
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        var filter = CustomerFilter(command, code, codes, true);
        command.CommandText = $"SELECT {code}, TKSEI4, TKSEI5, TKGROP FROM {schema}.{SqlIdentifier(config.CustomerTable)} " +
            $"WHERE {status} = ' ' AND {filter}";
        var result = new Dictionary<string, (decimal?, decimal?, string)>(StringComparer.OrdinalIgnoreCase);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            decimal? Amount(int index) => reader.IsDBNull(index) ? null : Convert.ToDecimal(reader.GetValue(index), CultureInfo.InvariantCulture);
            if (!result.TryAdd(CellText(reader, 0).Trim(), (Amount(1), Amount(2), CellText(reader, 3).Trim())))
                throw new InvalidOperationException("同じ得意先コードの有効なマスターが複数あります。");
        }
        return result;
    }
}
