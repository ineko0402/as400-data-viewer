using System.Text.Json;
using static AddressBookImport;

internal sealed partial class Viewer
{
    private static string AddressBookPath => Path.Combine(LedgerDirectory, "invoice-address-book.json");
    private Snapshot? pendingAddressBook;
    private AddressBookMerge.Plan? pendingAddressBookPlan;

    private static Snapshot ReadSavedAddressBook() => File.Exists(AddressBookPath)
        ? JsonSerializer.Deserialize<Snapshot>(File.ReadAllBytes(AddressBookPath))
            ?? throw new IOException("保存済み住所録を読み込めませんでした。")
        : new Snapshot(2, [], [], []);

    private void ShowSavedAddressBook()
    {
        pendingExcelMigration = null;
        pendingAddressBook = null;
        pendingAddressBookPlan = null;
        SendAddressBook(ReadSavedAddressBook(), ReadCustomerProfiles(), null);
    }

    private void PreviewAddressBook()
    {
        pendingExcelMigration = null;
        pendingAddressBook = null;
        pendingAddressBookPlan = null;
        using var dialog = new OpenFileDialog { Filter = "住所録の移行JSON (*.json)|*.json", Title = "住所録の移行用JSONを選択" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { addressBookPreviewCancelled = true });
            return;
        }

        using var source = dialog.OpenFile();
        var incoming = AddressBookImport.Read(source);
        var profiles = ReadCustomerProfiles();
        var plan = MakeAddressBookPlan(ReadSavedAddressBook(), incoming, profiles);
        pendingAddressBook = incoming;
        pendingAddressBookPlan = plan;
        SendAddressBook(incoming, profiles, plan);
    }

    private static AddressBookMerge.Plan MakeAddressBookPlan(Snapshot saved, Snapshot incoming, List<CustomerProfile> profiles) =>
        AddressBookMerge.Compare(saved, incoming, customer => profiles.Any(profile =>
            profile.Id == customer.CustomerUuid && !string.IsNullOrEmpty(profile.Code) &&
            !string.Equals(profile.Code, customer.As400Code, StringComparison.OrdinalIgnoreCase)));

    private static CustomerProfile? FindAddressBookProfile(Customer customer, List<CustomerProfile> profiles) =>
        profiles.FirstOrDefault(profile => profile.Id == customer.CustomerUuid) ??
        (customer.SharedCode || string.IsNullOrEmpty(customer.As400Code) ? null : profiles.FirstOrDefault(profile =>
            string.Equals(profile.Code, customer.As400Code, StringComparison.OrdinalIgnoreCase)));

    private static object ProfileInvoiceDestinations(Snapshot snapshot, List<CustomerProfile> profiles)
    {
        var destinations = snapshot.Destinations.Where(item => item.Use.HasFlag(DestinationUse.Invoice))
            .ToLookup(item => item.CustomerUuid);
        return snapshot.Customers.Select(customer => new
        {
            profileId = FindAddressBookProfile(customer, profiles)?.Id,
            code = customer.SharedCode ? null : customer.As400Code,
            name = customer.Name,
            destinations = destinations[customer.CustomerUuid].Select(item => new { item, number = item.DisplayNumber(customer) })
        }).ToArray();
    }

    private void CommitAddressBook()
    {
        var incoming = pendingAddressBook ?? throw new InvalidOperationException("先に住所録JSONを確認してください。");
        var reviewed = pendingAddressBookPlan!.Additions;
        Directory.CreateDirectory(LedgerDirectory);
        using var profileLock = new FileStream(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var addressLock = new FileStream(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

        var saved = ReadSavedAddressBook();
        var profiles = ReadCustomerProfiles();
        var plan = MakeAddressBookPlan(saved, incoming, profiles);
        var additions = plan.Additions;
        if (!reviewed.Customers.SequenceEqual(additions.Customers) ||
            !reviewed.Destinations.SequenceEqual(additions.Destinations) ||
            !reviewed.History.SequenceEqual(additions.History))
        {
            pendingAddressBookPlan = plan;
            SendAddressBook(incoming, profiles, plan, "保存状況が変わりました。最新の結果を確認してください。");
            return;
        }
        if (!plan.HasAdditions) throw new InvalidOperationException("追加できる新規データがありません。");

        var merged = new Snapshot(2, [..saved.Customers, ..additions.Customers],
            [..saved.Destinations, ..additions.Destinations], [..saved.History, ..additions.History]);
        WriteAddressBook(merged);

        pendingAddressBook = null;
        pendingAddressBookPlan = null;
        SendAddressBook(merged, profiles, null,
            $"追加しました。取引先 {additions.Customers.Length}件、送付先 {additions.Destinations.Length}件、履歴 {additions.History.Length}件");
    }

    private static void WriteAddressBook(Snapshot snapshot)
    {
        var temp = AddressBookPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(snapshot));
            if (File.Exists(AddressBookPath)) File.Replace(temp, AddressBookPath, AddressBookPath + ".bak");
            else File.Move(temp, AddressBookPath);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }

    }

    private static Destination ReadDestinationFields(Destination original, JsonElement submitted)
    {
        string Field(string key)
        {
            var value = submitted.GetProperty(key).GetString()?.Trim() ?? "";
            if (value.Length > 2000) throw new ArgumentException("入力項目は2,000文字以内にしてください。");
            return value;
        }

        var updated = original with {
            Label = Field("Label"), PostalCode = Field("PostalCode"), Address1 = Field("Address1"), Address2 = Field("Address2"),
            CompanyName = Field("CompanyName"), DepartmentName = Field("DepartmentName"), ContactName = Field("ContactName"),
            Honorific = Field("Honorific"), Notes = Field("Notes")
        };
        if (string.IsNullOrWhiteSpace(updated.Address1) && string.IsNullOrWhiteSpace(updated.CompanyName) &&
            string.IsNullOrWhiteSpace(updated.ContactName))
            throw new ArgumentException("住所または宛名を入力してください。");

        return updated;
    }

    private void EditAddressBookDestination(JsonElement request)
    {
        var original = request.GetProperty("original").Deserialize<Destination>()
            ?? throw new InvalidOperationException("送付先を選び直してください。");
        Directory.CreateDirectory(LedgerDirectory);
        using var writeLock = new FileStream(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var saved = ReadSavedAddressBook();
        int index = Array.FindIndex(saved.Destinations, item => item.DestinationUuid == original.DestinationUuid);
        if (index < 0 || saved.Destinations[index] != original)
            throw new InvalidOperationException("送付先が変更されています。住所録を開き直してください。");

        var updated = ReadDestinationFields(original, request.GetProperty("fields"));
        var profiles = ReadCustomerProfiles();
        saved.Destinations[index] = updated;
        WriteAddressBook(saved);
        SendAddressBook(saved, profiles, null, "送付先を保存しました。", destinationSaved: true);
    }

    private void RegisterAddressBookDestination(JsonElement request)
    {
        var target = request.GetProperty("customer");
        var id = target.GetProperty("id").GetString();
        var code = target.GetProperty("code").GetString() ?? "";
        Directory.CreateDirectory(LedgerDirectory);
        using var profileLock = new FileStream(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var addressLock = new FileStream(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var profiles = ReadCustomerProfiles();
        var saved = ReadSavedAddressBook();
        var profile = profiles.Find(item => item.Id.ToString() == id);
        if (!string.IsNullOrEmpty(id) && profile is null)
            throw new InvalidOperationException("得意先情報を開き直してください。");
        code = profile?.Code ?? code;
        if (code is "QA" or "QB" or "QG" || (code.Length == 0 && profile is null))
            throw new ArgumentException("送付先を登録する会社を選んでください。");

        var company = saved.Customers.FirstOrDefault(item => item.CustomerUuid == profile?.Id)
            ?? (code.Length == 0 ? null : saved.Customers.FirstOrDefault(item =>
                string.Equals(item.As400Code, code, StringComparison.OrdinalIgnoreCase)));
        var companies = saved.Customers;
        if (company is null)
        {
            var reference = customerReferences.GetValueOrDefault(code);
            var name = profile?.Fields.GetValueOrDefault("name");
            if (string.IsNullOrWhiteSpace(name)) name = reference?.FullName;
            if (string.IsNullOrWhiteSpace(name)) name = reference?.Name;
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("得意先情報を保存するか、AS400の得意先情報を更新してください。");
            company = new Customer(profile?.Id ?? Guid.NewGuid(), code, 1, name);
            companies = [..companies, company];
        }

        long number = checked(saved.Destinations.Where(item => item.CustomerUuid == company.CustomerUuid)
            .Select(item => item.DestinationNo ?? 0).DefaultIfEmpty(0).Max() + 1);
        var destination = ReadDestinationFields(
            new Destination(Guid.NewGuid(), number, company.CustomerUuid, null, null, null, null, null, null, null, null, null),
            request.GetProperty("fields"));
        if (string.IsNullOrWhiteSpace(destination.Address1) || string.IsNullOrWhiteSpace(destination.CompanyName) &&
            string.IsNullOrWhiteSpace(destination.ContactName))
            throw new ArgumentException("住所1と、会社名または担当者名を入力してください。");

        var updated = saved with { Customers = companies, Destinations = [..saved.Destinations, destination] };
        WriteAddressBook(updated);
        SendAddressBook(updated, profiles, null, "郵送先を登録しました。", destinationSaved: true);
    }

    private void SendAddressBook(Snapshot snapshot, List<CustomerProfile> profiles, AddressBookMerge.Plan? plan, string? message = null, bool destinationSaved = false)
    {
        var byCustomer = snapshot.Destinations.ToLookup(item => item.CustomerUuid);
        var history = snapshot.History.ToLookup(item => item.CustomerUuid);
        var companies = snapshot.Customers.Select(customer =>
        {
            var profile = FindAddressBookProfile(customer, profiles);
            string? matchLabel = profile is null ? null : profile.Id == customer.CustomerUuid ? "UUID一致" : "専用コード一致";
            return new
            {
                customer, matchLabel,
                state = plan?.Companies[customer.CustomerUuid].ToString(),
                existingName = profile?.Fields.GetValueOrDefault("name"),
                existingCode = profile?.Code,
                as400Name = customer.SharedCode ? null : customerReferences.GetValueOrDefault(customer.As400Code)?.Name,
                destinations = byCustomer[customer.CustomerUuid].Select(item => new {
                    item, number = item.DisplayNumber(customer), state = plan?.Destinations[item.DestinationUuid].ToString()
                }),
                history = history[customer.CustomerUuid]
            };
        });

        Send(new {
            profileInvoiceDestinations = destinationSaved ? ProfileInvoiceDestinations(snapshot, profiles) : null,
            addressBookPreview = new {
            companies, unclassified = byCustomer[null].Select(item => new { item, state = plan?.Destinations[item.DestinationUuid].ToString() }),
            destinationCount = snapshot.Destinations.Length, historyCount = snapshot.History.Length, message, destinationSaved,
            isPreview = plan is not null, canAdd = plan?.HasAdditions ?? false,
            newCompanies = plan?.Additions.Customers.Length ?? 0, newDestinations = plan?.Additions.Destinations.Length ?? 0,
            newHistory = plan?.Additions.History.Length ?? 0,
            reviewCount = plan is null ? 0 : plan.Companies.Values.Concat(plan.Destinations.Values).Count(state => state == AddressBookMerge.Result.Review)
        } });
    }
}
