using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

internal sealed partial class Viewer
{
    private sealed record CustomerProfile(Guid Id, string Code, Dictionary<string, string> Fields)
    {
        public InvoiceMailTemplate[] InvoiceMail { get; init; } = [];
        public FaxDestination[] FaxDestinations { get; init; } = [];
        public InvoiceSite[] InvoiceSites { get; init; } = [];
        public InvoiceMethods? InvoiceDeliveryMethods { get; init; }
    }

    private sealed record FaxDestination(string Label, string Recipient, string Department, string Honorific, string Number);
    private sealed record InvoiceMailTemplate(string Target, string Addressee, string To, string Cc, string Subject,
        string Body, string Notes, string LastSent, string FormalName);
    private sealed record CustomerReference(string Name, string FullName, string ClosingDay, string PaymentCategory, string PaymentDay);
    private Dictionary<string, CustomerReference> customerReferences = new(StringComparer.OrdinalIgnoreCase);
    private static string CustomerProfilesPath => Path.Combine(LedgerDirectory, "customer-profiles.json");
    private static readonly string[] CustomerProfileFields = [
        "name", "shortName", "kana", "region", "corporateNumber", "recipient", "postalCode", "address",
        "phone", "fax", "email", "closingDay", "paymentDay", "paymentTerms", "contact",
        "billingCategory", "billingMethod", "notes", "billingNotes", "reconciliationDocument", "address2", "department", "honorific"
    ];

    private static List<CustomerProfile> ReadCustomerProfiles() => File.Exists(CustomerProfilesPath)
        ? JsonSerializer.Deserialize<List<CustomerProfile>>(File.ReadAllBytes(CustomerProfilesPath))
            ?? throw new IOException("得意先の登録情報を読み込めませんでした。")
        : [];

    private void ShowCustomerProfiles()
    {
        var profiles = ReadCustomerProfiles();
        Send(new { customerProfiles = profiles, customerReferences,
            profileInvoiceDestinations = ProfileInvoiceDestinations(ReadSavedAddressBook(), profiles) });
    }

    private void SaveCustomerProfile(JsonElement request)
    {
        Directory.CreateDirectory(LedgerDirectory);
        using var writeLock = new FileStream(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate,
            FileAccess.Write, FileShare.None);
        var profiles = ReadCustomerProfiles();
        var idText = request.GetProperty("id").GetString();
        var existing = string.IsNullOrEmpty(idText) ? null : profiles.Find(profile => profile.Id.ToString() == idText)
            ?? throw new InvalidOperationException("対象の得意先情報を読み込めませんでした。");
        var code = (request.GetProperty("code").GetString() ?? "").Trim();
        if (!string.IsNullOrEmpty(existing?.Code) && !string.Equals(existing.Code, code, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("紐づけ済みの得意先コードは変更できません。");
        if (code.Length > 0 && !string.Equals(existing?.Code, code, StringComparison.OrdinalIgnoreCase))
        {
            if (code is "QA" or "QB" or "QG" || !customerReferences.ContainsKey(code))
                throw new ArgumentException("AS400に登録済みの専用コードを選んでください。");
            if (profiles.Any(profile => string.Equals(profile.Code, code, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("この得意先コードは別の会社情報に紐づいています。");
        }

        var submitted = request.GetProperty("fields");
        var fields = CustomerProfileFields.ToDictionary(key => key, key =>
            submitted.TryGetProperty(key, out var value) ? (value.GetString() ?? "").Trim() : "");
        if (code.Length == 0 && fields["name"].Length == 0)
            throw new ArgumentException("正式名称を入力してください。");
        if (fields.Values.Any(value => value.Length > 2000))
            throw new ArgumentException("入力項目は2,000文字以内にしてください。");

        var faxDestinations = existing?.FaxDestinations ?? [];
        if (request.TryGetProperty("faxDestinations", out var faxList))
        {
            var original = request.GetProperty("originalFaxDestinations").Deserialize<FaxDestination[]>();
            if (original is null || !faxDestinations.SequenceEqual(original))
                throw new InvalidOperationException("FAX送付先が変更されています。得意先情報を開き直してください。");
            faxDestinations = ReadFaxDestinations(faxList);
        }
        using var addressLock = request.TryGetProperty("invoiceSites", out _)
            ? new FileStream(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None) : null;
        var sites = ReadInvoiceSites(request, existing, code);
        var saved = new CustomerProfile(existing?.Id ?? Guid.NewGuid(), code, fields)
        {
            InvoiceMail = existing?.InvoiceMail ?? [],
            FaxDestinations = faxDestinations,
            InvoiceSites = sites,
            InvoiceDeliveryMethods = request.TryGetProperty("invoiceDeliveryMethods", out var methodValue)
                ? ReadInvoiceMethods(methodValue) : existing?.InvoiceDeliveryMethods
        };
        if (existing is null) profiles.Add(saved);
        else profiles[profiles.IndexOf(existing)] = saved;
        WriteCustomerProfiles(profiles);
        Send(new { customerProfiles = profiles, customerReferences, customerProfileSaved = true });
    }

    private static FaxDestination[] ReadFaxDestinations(JsonElement list)
    {
        return list.EnumerateArray().Select(item =>
        {
            string Read(string name) => item.GetProperty(name).GetString()?.Trim() ?? "";
            var label = Read("Label");
            var recipient = Read("Recipient");
            var department = Read("Department");
            var honorific = Read("Honorific");
            var number = Read("Number").Normalize(NormalizationForm.FormKC);
            if (label.Length is 0 or > 80 || recipient.Length == 0 || honorific.Length > 10 ||
                recipient.Length + department.Length + honorific.Length + (department.Length > 0 ? 1 : 0) + (honorific.Length > 0 ? 1 : 0) > 140)
                throw new ArgumentException("FAX送付先の表示名（80文字以内）と宛名（部署・敬称を含め140文字以内）を確認してください。");
            if (number.Length > 40 || !Regex.IsMatch(number, @"\A\+?[0-9() -]+\z") ||
                number.Count(char.IsAsciiDigit) < 6)
                throw new ArgumentException("FAX送付先の番号を確認してください。");
            return new FaxDestination(label, recipient, department, honorific, number);
        }).ToArray();
    }

    private static void WriteCustomerProfiles(List<CustomerProfile> profiles)
    {
        var temp = CustomerProfilesPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(profiles));
            if (File.Exists(CustomerProfilesPath))
                File.Replace(temp, CustomerProfilesPath, CustomerProfilesPath + ".bak");
            else
                File.Move(temp, CustomerProfilesPath);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
