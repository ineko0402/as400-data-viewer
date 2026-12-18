internal sealed partial class Viewer
{
    private void PreviewAddressBook()
    {
        using var dialog = new OpenFileDialog { Filter = "住所録の移行JSON (*.json)|*.json", Title = "住所録の移行用JSONを選択" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { addressBookPreviewCancelled = true });
            return;
        }

        using var source = dialog.OpenFile();
        var snapshot = AddressBookImport.Read(source);
        var existing = ReadCustomerProfiles();
        var byCustomer = snapshot.Destinations.ToLookup(item => item.CustomerUuid);
        var history = snapshot.History.ToLookup(item => item.CustomerUuid);
        var companies = snapshot.Customers.Select(customer =>
        {
            var uuidMatch = existing.FirstOrDefault(profile => profile.Id == customer.CustomerUuid);
            var codeMatch = customer.SharedCode ? null : existing.FirstOrDefault(profile =>
                string.Equals(profile.Code, customer.As400Code, StringComparison.OrdinalIgnoreCase));
            var match = uuidMatch ?? codeMatch;
            string? matchLabel = uuidMatch is not null ? "UUID一致・要確認" : codeMatch is not null ? "専用コード一致・要確認" : null;
            return new
            {
                customer,
                matchLabel,
                existingName = match?.Fields.GetValueOrDefault("name"),
                existingCode = match?.Code,
                as400Name = customer.SharedCode ? null : customerReferences.GetValueOrDefault(customer.As400Code)?.Name,
                destinations = byCustomer[customer.CustomerUuid].Select(item => new { item, number = item.DisplayNumber(customer) }),
                history = history[customer.CustomerUuid]
            };
        });

        Send(new { addressBookPreview = new {
            companies, unclassified = byCustomer[null], destinationCount = snapshot.Destinations.Length,
            historyCount = snapshot.History.Length
        } });
    }
}
