using System.Text.Json;
using static AddressBookImport;

internal sealed partial class Viewer
{
    [Flags]
    private enum InvoiceMethods { None = 0, Postal = 1, Fax = 2, Mail = 4, BillOne = 8 }

    private sealed record InvoiceSite(string Name, Guid? PostalId, FaxDestination? Fax, InvoiceSiteMail? Mail,
        InvoiceMethods? Methods = null);

    private static InvoiceMethods ReadInvoiceMethods(JsonElement value)
    {
        if (!value.TryGetInt32(out var methods) || methods is < 0 or > 15)
            throw new ArgumentException("請求書の送付方法を選び直してください。");
        return (InvoiceMethods)methods;
    }
    private sealed record InvoiceSiteMail(string To, string Cc, string Subject, string Body);

    private static InvoiceSite[] ReadInvoiceSites(JsonElement request, CustomerProfile? existing, string code)
    {
        var current = existing?.InvoiceSites ?? [];
        if (!request.TryGetProperty("invoiceSites", out var submitted)) return current;
        var original = request.GetProperty("originalInvoiceSites").Deserialize<InvoiceSite[]>();
        if (original is null || !current.SequenceEqual(original))
            throw new InvalidOperationException("拠点の設定が変更されています。得意先情報を開き直してください。");

        var snapshot = ReadSavedAddressBook();
        var companies = snapshot.Customers.Where(company => company.CustomerUuid == existing?.Id ||
            code.Length > 0 && string.Equals(company.As400Code, code, StringComparison.OrdinalIgnoreCase))
            .Select(company => company.CustomerUuid).ToHashSet();
        var postalIds = snapshot.Destinations.Where(item => item.Use.HasFlag(DestinationUse.Invoice)
            && item.CustomerUuid is { } id && companies.Contains(id)).Select(item => item.DestinationUuid).ToHashSet();

        var sites = submitted.EnumerateArray().Select(item =>
        {
            var name = item.GetProperty("Name").GetString()!.Trim();
            if (name.Length is 0 or > 80) throw new ArgumentException("拠点名を80文字以内で入力してください。");
            var postal = item.GetProperty("PostalId");
            Guid? postalId = postal.ValueKind == JsonValueKind.Null ? null : postal.GetGuid();
            if (postalId is { } selected && !postalIds.Contains(selected))
                throw new ArgumentException("この得意先に登録済みの郵送先を選んでください。");
            var faxInput = item.GetProperty("Fax");
            var fax = faxInput.ValueKind == JsonValueKind.Null ? null :
                ReadFaxDestinations(JsonSerializer.SerializeToElement(new[] { faxInput }))[0];
            var mail = item.GetProperty("Mail").Deserialize<InvoiceSiteMail>();
            if (mail is not null)
            {
                mail = new(mail.To.Trim(), mail.Cc.Trim(), mail.Subject.Trim(), mail.Body);
                if (mail.To.Length == 0 || new[] { mail.To, mail.Cc, mail.Subject, mail.Body }.Any(text => text.Length > 2000)
                    || mail.To.Contains('\n') || mail.To.Contains('\r') || mail.Cc.Contains('\n') || mail.Cc.Contains('\r'))
                    throw new ArgumentException("メールの宛先と入力項目（2,000文字以内）を確認してください。");
            }
            InvoiceMethods? methods = item.TryGetProperty("Methods", out var selection) && selection.ValueKind != JsonValueKind.Null
                ? ReadInvoiceMethods(selection) : null;
            return new InvoiceSite(name, postalId, fax, mail, methods);
        }).ToArray();
        if (sites.Select(site => ExcelNameKey(site.Name)).Distinct().Count() != sites.Length)
            throw new ArgumentException("同じ得意先の拠点名は重複できません。");
        return sites;
    }
}
