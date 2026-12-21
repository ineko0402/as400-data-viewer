using static AddressBookImport;

internal static class AddressBookMerge
{
    internal enum Result { New, Unchanged, Review }
    internal sealed record Plan(Snapshot Additions, Dictionary<Guid, Result> Companies, Dictionary<Guid, Result> Destinations)
    {
        public bool HasAdditions => Additions.Customers.Length + Additions.Destinations.Length + Additions.History.Length > 0;
    }

    internal static Plan Compare(Snapshot existing, Snapshot incoming, Func<Customer, bool> profileCollision)
    {
        var companyIds = existing.Customers.ToDictionary(item => item.CustomerUuid);
        var companyNumbers = existing.Customers.Select(item => (item.As400Code, item.Branch)).ToHashSet();
        var destinationIds = existing.Destinations.ToDictionary(item => item.DestinationUuid);
        var destinationNumbers = existing.Destinations.Where(item => item.CustomerUuid is not null)
            .Select(item => (item.CustomerUuid, item.DestinationNo)).ToHashSet();
        var companies = new Dictionary<Guid, Result>();
        var destinations = new Dictionary<Guid, Result>();

        foreach (var item in incoming.Customers)
        {
            companies[item.CustomerUuid] = companyIds.TryGetValue(item.CustomerUuid, out var previous)
                ? previous == item ? Result.Unchanged : Result.Review
                : companyNumbers.Contains((item.As400Code, item.Branch)) || profileCollision(item)
                    ? Result.Review : Result.New;
        }

        foreach (var item in incoming.Destinations)
        {
            var companyConflict = item.CustomerUuid is Guid id && companies[id] == Result.Review;
            destinations[item.DestinationUuid] = destinationIds.TryGetValue(item.DestinationUuid, out var previous)
                ? (previous with { Use = item.Use }) == item ? Result.Unchanged : Result.Review
                : companyConflict || destinationNumbers.Contains((item.CustomerUuid, item.DestinationNo))
                    ? Result.Review : Result.New;
        }

        return new Plan(new Snapshot(2,
            incoming.Customers.Where(item => companies[item.CustomerUuid] == Result.New).ToArray(),
            incoming.Destinations.Where(item => destinations[item.DestinationUuid] == Result.New).ToArray(),
            incoming.History.Where(item => companies[item.CustomerUuid] != Result.Review)
                .Except(existing.History).ToArray()), companies, destinations);
    }
}
