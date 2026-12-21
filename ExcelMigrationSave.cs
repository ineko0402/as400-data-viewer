using System.Text;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record ExcelMigrationPlan(List<CustomerProfile> Profiles,
        Dictionary<Dictionary<string, JsonElement>, string> Status, int Changed);
    private sealed record PendingExcelMigration(Dictionary<string, Dictionary<string, JsonElement>[]> Groups,
        ExcelMigrationPlan Plan, string ProfileVersion, string AddressBookVersion);
    private PendingExcelMigration? pendingExcelMigration;

    private static string ExcelField(Dictionary<string, JsonElement> row, string key) =>
        row.TryGetValue(key, out var value) ? value.GetString()?.Trim() ?? "" : "";

    private static string ExcelNameKey(string name) => name.Trim().Normalize(NormalizationForm.FormKC).ToUpperInvariant();

    private ExcelMigrationPlan PlanExcelMigration(Dictionary<string, Dictionary<string, JsonElement>[]> input,
        List<CustomerProfile> existing, AddressBookImport.Snapshot addressBook)
    {
        var profiles = existing.ToList();
        var changed = new HashSet<Guid>();
        var status = new Dictionary<Dictionary<string, JsonElement>, string>();
        var heldCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var rows = input["customers"];
        string Key(Dictionary<string, JsonElement> row) => ExcelField(row, "as400_code") is { Length: > 0 } code
            ? "C:" + code.ToUpperInvariant() : "N:" + ExcelNameKey(ExcelField(row, "name"));
        var codedNames = rows.Where(row => ExcelField(row, "as400_code").Length > 0)
            .Select(row => ExcelNameKey(ExcelField(row, "name"))).ToHashSet();
        var duplicates = rows.GroupBy(Key).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();

        foreach (var row in rows)
        {
            var code = ExcelField(row, "as400_code");
            var name = ExcelField(row, "name");
            var matches = profiles.Where(profile => code.Length > 0
                ? string.Equals(profile.Code, code, StringComparison.OrdinalIgnoreCase)
                : name.Length > 0 && ExcelNameKey(profile.Fields.GetValueOrDefault("name") ?? "") == ExcelNameKey(name)).ToArray();
            var savedCustomers = addressBook.Customers.Where(customer => code.Length > 0 &&
                string.Equals(customer.As400Code, code, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (code.ToUpperInvariant() is "QA" or "QB" or "QG" || duplicates.Contains(Key(row)) ||
                matches.Length > 1 || savedCustomers.Length > 1 ||
                (code.Length == 0 && (name.Length == 0 || codedNames.Contains(ExcelNameKey(name)) || matches.Any(profile => profile.Code.Length > 0))) ||
                (code.Length > 0 && matches.Length == 0 && savedCustomers.Length == 0 && !customerReferences.ContainsKey(code)))
            {
                status[row] = "紐づけ先・要確認";
                heldCodes.Add(code);
                continue;
            }

            var previous = matches.SingleOrDefault();
            var fields = previous is null ? new Dictionary<string, string>() : new Dictionary<string, string>(previous.Fields);
            var conflicts = false;
            var updated = false;
            void Fill(string field, string value)
            {
                if (value.Length == 0) return;
                var old = fields.GetValueOrDefault(field);
                if (value.Length > 2000 || (!string.IsNullOrWhiteSpace(old) && old != value)) conflicts = true;
                else if (old != value) { fields[field] = value; updated = true; }
            }
            foreach (var (field, source) in new (string, string)[] {
                ("name", "name"), ("kana", "kana"), ("corporateNumber", "corporate_number"), ("phone", "phone"),
                ("fax", "fax"), ("paymentTerms", "payment_terms"), ("contact", "account_contact"),
                ("billingNotes", "billing_notes"), ("reconciliationDocument", "reconciliation_document"), ("notes", "notes")
            }) Fill(field, ExcelField(row, source));

            var billing = ExcelField(row, "excel_billing_method");
            if (billing is "一括請求" or "都度請求" or "検収のみ") Fill("billingCategory", billing);
            else if (billing is "郵送" or "メール" or "Bill One" or "BillOne" or "同梱" or "FAX")
                Fill("billingMethod", billing == "BillOne" ? "Bill One" : billing);

            var savedDestinations = addressBook.Destinations.Where(destination => savedCustomers.Any(customer =>
                destination.CustomerUuid == customer.CustomerUuid)).ToArray();
            if (savedDestinations.Length == 0)
            {
                (string Field, string Source)[] addressFields = [
                    ("recipient", "company_name"), ("department", "department_name"), ("honorific", "honorific"),
                    ("postalCode", "postal_code"), ("address", "address1"), ("address2", "address2")
                ];
                bool addressConflict = addressFields.Any(pair =>
                    fields.GetValueOrDefault(pair.Field) is { Length: > 0 } current &&
                    ExcelField(row, pair.Source) is { Length: > 0 } incoming && current != incoming);
                if (addressConflict) conflicts = true;
                else foreach (var (field, source) in addressFields) Fill(field, ExcelField(row, source));
            }
            var sourceAddress = ExcelField(row, "address1");
            bool addressReview = savedDestinations.Length > 0 && (sourceAddress.Length > 0 ||
                ExcelField(row, "company_name").Length > 0) &&
                !savedDestinations.Any(destination => sourceAddress.Length > 0 &&
                    ExcelNameKey(destination.Address1 ?? "") == ExcelNameKey(sourceAddress) &&
                    ExcelNameKey(destination.Address2 ?? "") == ExcelNameKey(ExcelField(row, "address2")) &&
                    ExcelNameKey(destination.CompanyName ?? "") == ExcelNameKey(ExcelField(row, "company_name")) &&
                    ExcelNameKey(destination.DepartmentName ?? "") == ExcelNameKey(ExcelField(row, "department_name")));
            if (updated)
            {
                var profile = (previous ?? new CustomerProfile(Guid.NewGuid(), code, fields)) with { Fields = fields };
                if (previous is null) profiles.Add(profile);
                else profiles[profiles.IndexOf(previous)] = profile;
                changed.Add(profile.Id);
            }
            status[row] = updated
                ? (conflicts || addressReview ? "新規項目を保存・一部要確認" : "保存対象")
                : (conflicts || addressReview ? "既存項目・要確認" : "変更なし");
        }

        foreach (var row in input["invoice_mail"])
        {
            var code = ExcelField(row, "as400_code");
            var profile = code.Length == 0 || heldCodes.Contains(code) ? null : profiles.SingleOrDefault(profile =>
                string.Equals(profile.Code, code, StringComparison.OrdinalIgnoreCase));
            if (profile is null)
            {
                status[row] = "メールの紐づけ先・要確認";
                continue;
            }
            var mail = new InvoiceMailTemplate(ExcelField(row, "mail_target"), ExcelField(row, "addressee"),
                ExcelField(row, "to"), ExcelField(row, "cc"), ExcelField(row, "subject"),
                row.TryGetValue("body", out var body) ? body.GetString() ?? "" : "", ExcelField(row, "notes"),
                ExcelField(row, "last_sent_date"), ExcelField(row, "formal_name"));
            if (profile.InvoiceMail.Contains(mail)) { status[row] = "変更なし"; continue; }
            if (profile.InvoiceMail.Any(item => item.Target == mail.Target && item.Addressee == mail.Addressee))
            {
                status[row] = "既存メール設定との差分・要確認";
                continue;
            }
            profiles[profiles.IndexOf(profile)] = profile with { InvoiceMail = [..profile.InvoiceMail, mail] };
            changed.Add(profile.Id);
            status[row] = "メール設定を保存";
        }

        return new ExcelMigrationPlan(profiles, status, changed.Count);
    }

    private void CommitExcelMigration()
    {
        var pending = pendingExcelMigration ?? throw new InvalidOperationException("先にExcel移行JSONを確認してください。");
        if (pending.Plan.Changed == 0) throw new InvalidOperationException("保存対象の得意先情報がありません。");

        Directory.CreateDirectory(LedgerDirectory);
        using var writeLock = new FileStream(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var profiles = ReadCustomerProfiles();
        var addressBook = ReadSavedAddressBook();
        if (JsonSerializer.Serialize(profiles) != pending.ProfileVersion ||
            JsonSerializer.Serialize(addressBook) != pending.AddressBookVersion)
        {
            pendingExcelMigration = null;
            throw new InvalidOperationException("得意先情報または住所録が変更されました。Excel移行JSONを選び直してください。");
        }

        WriteCustomerProfiles(pending.Plan.Profiles);
        pendingExcelMigration = null;
        var savedPlan = PlanExcelMigration(pending.Groups, pending.Plan.Profiles, addressBook);
        SendExcelMigration(pending.Groups, pending.Plan.Profiles, addressBook, savedPlan,
            $"得意先情報 {pending.Plan.Changed}件を保存しました。");
    }
}
