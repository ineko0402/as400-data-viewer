using System.Text.Json;
using System.Text.RegularExpressions;

internal static class AddressBookImport
{
    // The source contract uses snake_case. The viewer uses its usual PascalCase for record properties.
    private static readonly JsonSerializerOptions ImportOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };
    private static readonly Regex As400Code = new(@"\A[A-Z0-9ｦ-ﾟ]{2}\z");

    internal sealed record Customer(Guid CustomerUuid, string As400Code, long Branch, string Name)
    {
        public bool SharedCode => As400Code is "QA" or "QB" or "QG";
        public string DisplayCode => SharedCode ? $"{As400Code}{Branch:D4}" : As400Code;
    }

    [Flags]
    internal enum DestinationUse { Invoice = 1, Shipping = 2 }

    internal sealed record Destination(Guid DestinationUuid, long? DestinationNo, Guid? CustomerUuid,
        string? Label, string? PostalCode, string? Address1, string? Address2, string? CompanyName,
        string? DepartmentName, string? ContactName, string? Honorific, string? Notes)
    {
        public DestinationUse Use { get; init; } = DestinationUse.Invoice;
        public string DisplayNumber(Customer customer) => customer.SharedCode
            ? $"{customer.DisplayCode}-{DestinationNo:D2}" : $"{customer.DisplayCode}{DestinationNo:D4}";
    }

    internal sealed record NameChange(Guid CustomerUuid, string OldName, string NewName, string ChangedAt);
    internal sealed record Snapshot(int Version, Customer[] Customers, Destination[] Destinations, NameChange[] History);

    internal static Snapshot Read(Stream source)
    {
        // StreamReader also accepts v2 files with a UTF-8 BOM.
        using var reader = new StreamReader(source);
        Snapshot? snapshot;
        try { snapshot = JsonSerializer.Deserialize<Snapshot>(reader.ReadToEnd(), ImportOptions); }
        catch (JsonException) { throw new InvalidDataException("住所録JSONの形式、項目の型、またはUUIDが正しくありません。"); }
        if (snapshot?.Version != 2)
            throw new InvalidDataException("住所録の移行用JSON v2を選んでください。");
        if (snapshot.Customers is null || snapshot.Destinations is null || snapshot.History is null)
            throw new InvalidDataException("住所録JSONに取引先・送付先・履歴の配列が必要です。");

        var customers = new HashSet<Guid>();
        var codes = new HashSet<(string, long)>();
        foreach (var item in snapshot.Customers)
        {
            if (item is null || item.CustomerUuid == Guid.Empty || !customers.Add(item.CustomerUuid))
                throw new InvalidDataException("取引先UUIDが空欄または重複しています。");
            if (item.As400Code is null || !As400Code.IsMatch(item.As400Code) ||
                string.IsNullOrWhiteSpace(item.Name) || item.Branch < 1 || (!item.SharedCode && item.Branch != 1))
                throw new InvalidDataException("取引先のコード・枝番・正式名称を確認してください。");
            if (!codes.Add((item.As400Code, item.Branch)))
                throw new InvalidDataException("同じ取引先コードと枝番の組み合わせが重複しています。");
        }

        var destinations = new HashSet<Guid>();
        var numbers = new HashSet<(Guid, long)>();
        foreach (var item in snapshot.Destinations)
        {
            if (item is null || item.DestinationUuid == Guid.Empty || !destinations.Add(item.DestinationUuid))
                throw new InvalidDataException("送付先UUIDが空欄または重複しています。");
            if (item.CustomerUuid is Guid customer)
            {
                if (!customers.Contains(customer) || item.DestinationNo is not > 0 ||
                    !numbers.Add((customer, item.DestinationNo.Value)))
                    throw new InvalidDataException("送付先の取引先、または送付先番号を確認してください。");
            }
            else if (item.DestinationNo is not null)
                throw new InvalidDataException("未分類の送付先に送付先番号があります。");
        }

        if (snapshot.History.Any(item => item is null || !customers.Contains(item.CustomerUuid) ||
            string.IsNullOrWhiteSpace(item.OldName) || string.IsNullOrWhiteSpace(item.NewName) ||
            string.IsNullOrWhiteSpace(item.ChangedAt)))
            throw new InvalidDataException("社名変更履歴の取引先・社名・日時を確認してください。");

        return snapshot with { Destinations = snapshot.Destinations.Select(item => item with { Use = DestinationUse.Invoice }).ToArray() };
    }
}
