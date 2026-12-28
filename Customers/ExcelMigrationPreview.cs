using System.Text.Json;

internal sealed partial class Viewer
{
    private static readonly string[] ExcelMigrationGroups = ["customers", "invoice_mail", "billing_reference", "invoice_issue_reference"];

    internal static Dictionary<string, Dictionary<string, JsonElement>[]> ReadExcelMigration(TextReader reader)
    {
        using var document = JsonDocument.Parse(reader.ReadToEnd());
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty("format", out var format) || format.ValueKind != JsonValueKind.String ||
            format.GetString() != "as400-viewer-excel-customer-migration" ||
            !root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.Number ||
            !version.TryGetInt32(out var versionNumber) || versionNumber != 1)
            throw new InvalidDataException("VBAで出力したExcel移行JSON v1を選んでください。");

        var result = new Dictionary<string, Dictionary<string, JsonElement>[]>();
        foreach (var group in ExcelMigrationGroups)
        {
            if (!root.TryGetProperty(group, out var items) || items.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException($"Excel移行JSONに {group} の一覧がありません。");

            var rows = new List<Dictionary<string, JsonElement>>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException($"Excel移行JSONの {group} に正しくない行があります。");
                var row = new Dictionary<string, JsonElement>();
                foreach (var field in item.EnumerateObject())
                {
                    bool valid = field.Name == "source_row"
                        ? field.Value.ValueKind == JsonValueKind.Number &&
                          field.Value.TryGetInt32(out int rowNumber) && rowNumber >= 2
                        : field.Value.ValueKind == JsonValueKind.String;
                    if (!valid || !row.TryAdd(field.Name, field.Value.Clone()))
                        throw new InvalidDataException($"Excel移行JSONの {group} の項目 {field.Name} を確認してください。");
                }
                if (!row.ContainsKey("source_row") || !row.ContainsKey("source_sheet"))
                    throw new InvalidDataException($"Excel移行JSONの {group} に元のシート名または行番号がありません。");
                rows.Add(row);
            }
            result.Add(group, rows.ToArray());
        }
        return result;
    }

    private void PreviewExcelMigration()
    {
        pendingExcelMigration = null;
        pendingAddressBook = null;
        pendingAddressBookPlan = null;
        using var dialog = new OpenFileDialog { Filter = "Excel移行JSON (*.json)|*.json", Title = "Excel移行JSONを選択" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { addressBookPreviewCancelled = true });
            return;
        }

        using var reader = new StreamReader(dialog.OpenFile());
        Dictionary<string, Dictionary<string, JsonElement>[]> groups;
        try { groups = ReadExcelMigration(reader); }
        catch (JsonException) { throw new InvalidDataException("Excel移行JSONを読み込めませんでした。JSONの形式を確認してください。"); }

        var profiles = ReadCustomerProfiles();
        var saved = ReadSavedAddressBook();
        RefreshExcelMigration(groups, profiles, saved);
    }

    private void RefreshExcelMigration(Dictionary<string, Dictionary<string, JsonElement>[]> groups,
        List<CustomerProfile> profiles, AddressBookImport.Snapshot saved, string? message = null)
    {
        var plan = PlanExcelMigration(groups, profiles, saved);
        pendingExcelMigration = new PendingExcelMigration(groups, plan,
            JsonSerializer.Serialize(profiles), JsonSerializer.Serialize(saved));
        SendExcelMigration(groups, profiles, saved, plan, message);
    }

    private void SendExcelMigration(Dictionary<string, Dictionary<string, JsonElement>[]> groups,
        List<CustomerProfile> profiles, AddressBookImport.Snapshot saved, ExcelMigrationPlan plan, string? message = null)
    {
        var postal = PlanExcelPostalDestinations(groups["customers"], profiles, saved);
        var groupsWithMatches = groups.ToDictionary(group => group.Key, group => group.Value.Select((fields, index) =>
        {
            var code = fields.TryGetValue("as400_code", out var codeField) ? codeField.GetString()?.Trim() ?? "" : "";
            var local = code.Length == 0 ? Array.Empty<string>() : profiles
                .Where(profile => string.Equals(profile.Code, code, StringComparison.OrdinalIgnoreCase))
                .Select(profile => profile.Fields.GetValueOrDefault("name") ?? "").ToArray();
            var addressMatches = saved.Customers.Where(customer => string.Equals(customer.As400Code, code, StringComparison.OrdinalIgnoreCase))
                .Select(customer => $"{customer.DisplayCode} ／ {customer.Name}").ToArray();
            var review = code.Length == 0 ? "コードなし・要確認"
                : code is "QA" or "QB" or "QG" ? "共通コード・要確認"
                : local.Length + addressMatches.Length > 1 ? "複数の照合候補・要確認"
                : local.Length + addressMatches.Length == 1 ? "コード一致"
                : customerReferences.ContainsKey(code) ? "AS400のコード一致" : "ローカルの照合候補なし";
            var destination = group.Key == "customers" ? postal[index] : null;
            return new { fields, postalIndex = destination?.Index, postalStatus = destination?.Status,
                postalCanAdd = destination?.Destination is not null, review = plan.Status.GetValueOrDefault(fields, review), local, addressMatches, as400 = customerReferences.GetValueOrDefault(code) };
        }));
        Send(new { excelMigrationPreview = groupsWithMatches, excelMigrationCanSave = plan.Changed > 0,
            excelMigrationPostalCount = postal.Count(item => item.Destination is not null),
            excelMigrationChanged = plan.Changed, excelMigrationMessage = message });
    }
}
