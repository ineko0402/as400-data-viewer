using System.Text.Json;
using static AddressBookImport;

internal sealed partial class Viewer
{
    private sealed record ExcelPostalCandidate(int Index, string Status, Customer? Company = null, Destination? Destination = null);

    private ExcelPostalCandidate[] PlanExcelPostalDestinations(Dictionary<string, JsonElement>[] rows,
        List<CustomerProfile> profiles, Snapshot saved)
    {
        var newCompanies = new Dictionary<string, Customer>();
        var additions = new List<Destination>();
        return rows.Select((row, index) =>
        {
            string Field(string key) => ExcelField(row, key);
            var address = Field("address1");
            var recipient = Field("company_name");
            if (address.Length == 0 || recipient.Length == 0)
                return new ExcelPostalCandidate(index, "住所1・宛名1が必要");
            if (new[] { address, recipient, Field("postal_code"), Field("address2"), Field("department_name"), Field("honorific") }
                .Any(value => value.Length > 2000))
                return new ExcelPostalCandidate(index, "住所・宛名の長さを要確認");

            var code = Field("as400_code").ToUpperInvariant();
            var codeKey = ExcelNameKey(code);
            if (codeKey is "" or "QA" or "QB" or "QG")
                return new ExcelPostalCandidate(index, "コードなし・共通コードは送付先を手動で登録");

            var companies = saved.Customers.Where(item => ExcelNameKey(item.As400Code) == codeKey).ToArray();
            var matchingProfiles = profiles.Where(item => ExcelNameKey(item.Code) == codeKey).ToArray();
            if (companies.Length > 1 || matchingProfiles.Length > 1 ||
                (matchingProfiles.Length == 1 && saved.Customers.Any(item => item.CustomerUuid == matchingProfiles[0].Id &&
                    ExcelNameKey(item.As400Code) != codeKey)))
                return new ExcelPostalCandidate(index, "得意先の照合先を要確認");

            var company = companies.SingleOrDefault();
            if (company is null)
            {
                var profile = matchingProfiles.SingleOrDefault();
                var reference = customerReferences.GetValueOrDefault(code);
                var name = new[] { profile?.Fields.GetValueOrDefault("name"), reference?.FullName, reference?.Name }
                    .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
                if (name is null) return new ExcelPostalCandidate(index, "得意先の照合先なし");
                // Reuse the same company for additional sites under this code.
                if (!newCompanies.TryGetValue(codeKey, out company))
                {
                    company = new Customer(profile?.Id ?? Guid.NewGuid(), profile?.Code ?? code, 1, name);
                    newCompanies.Add(codeKey, company);
                }
            }

            var destination = new Destination(Guid.NewGuid(), null, company.CustomerUuid, null,
                Field("postal_code"), address, Field("address2"), recipient, Field("department_name"), null,
                Field("honorific"), null);
            if (saved.Destinations.Any(existing => SamePostalDestination(existing, destination)))
                return new ExcelPostalCandidate(index, "登録済み");
            if (additions.Any(existing => SamePostalDestination(existing, destination)))
                return new ExcelPostalCandidate(index, "Excel内に同じ宛先あり");
            additions.Add(destination);
            return new ExcelPostalCandidate(index, "郵送先の追加候補", company, destination);
        }).ToArray();
    }

    private static bool SamePostalDestination(Destination existing, Destination candidate) =>
        existing.CustomerUuid == candidate.CustomerUuid && existing.Use.HasFlag(DestinationUse.Invoice) &&
        new[] { existing.Address1, existing.Address2, existing.CompanyName, existing.DepartmentName }
            .Select(NormalizePostalField)
            .SequenceEqual(new[] { candidate.Address1, candidate.Address2, candidate.CompanyName, candidate.DepartmentName }
                .Select(NormalizePostalField));

    private static string NormalizePostalField(string? text) =>
        string.Concat(ExcelNameKey(text ?? "").Where(character => !char.IsWhiteSpace(character)));

    private void CommitExcelPostalDestinations(JsonElement request)
    {
        var pending = pendingExcelMigration ?? throw new InvalidOperationException("先にExcel移行JSONを確認してください。");
        var selected = request.GetProperty("indexes").EnumerateArray().Select(item => item.GetInt32()).ToHashSet();
        if (selected.Count == 0) throw new ArgumentException("追加する郵送先を選択してください。");
        Directory.CreateDirectory(LedgerDirectory);
        using var profileLock = new FileStream(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var addressLock = new FileStream(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var profiles = ReadCustomerProfiles();
        var saved = ReadSavedAddressBook();
        if (JsonSerializer.Serialize(profiles) != pending.ProfileVersion || JsonSerializer.Serialize(saved) != pending.AddressBookVersion)
            throw new InvalidOperationException("保存内容が変更されました。Excel移行JSONを選び直してください。");

        var candidates = PlanExcelPostalDestinations(pending.Groups["customers"], profiles, saved)
            .Where(item => selected.Contains(item.Index) && item.Destination is not null).ToArray();
        if (candidates.Length != selected.Count)
            throw new ArgumentException("追加できる郵送先を選び直してください。");

        var companies = saved.Customers.ToList();
        var destinations = saved.Destinations.ToList();
        foreach (var item in candidates)
        {
            var company = item.Company!;
            if (companies.All(existing => existing.CustomerUuid != company.CustomerUuid)) companies.Add(company);
            var number = checked(destinations.Where(destination => destination.CustomerUuid == company.CustomerUuid)
                .Select(destination => destination.DestinationNo ?? 0).DefaultIfEmpty(0).Max() + 1);
            destinations.Add(item.Destination! with { DestinationNo = number });
        }
        var updated = saved with { Customers = companies.ToArray(), Destinations = destinations.ToArray() };
        WriteAddressBook(updated);
        RefreshExcelMigration(pending.Groups, profiles, updated, $"郵送先を{candidates.Length}件登録しました。");
    }
}
