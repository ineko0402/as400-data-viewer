using System.Data.Odbc;
using System.Security.Cryptography;
using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record MasterSnapshot(DateTimeOffset SavedAt, MasterResult Result);

    private static string MasterSnapshotPath(DatabaseSettings settings, bool customer)
    {
        var source = new { settings.Dsn, settings.Schema, settings.Receivables?.CustomerTable,
            settings.Receivables?.CustomerColumns, settings.Masters?.CustomerUnavailable,
            settings.Masters?.CustomerClosingDay, settings.Masters?.SupplierTable, settings.Masters?.SupplierColumns,
            Extras = MasterExtras(settings, customer) };
        var key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(source)));
        return Path.Combine(LedgerDirectory, $"master-{(customer ? "customer" : "supplier")}-{key}.json");
    }

    private static MasterSnapshot? ReadMasterSnapshot(DatabaseSettings settings, bool customer)
    {
        if (settings.Masters is null) return null;
        try
        {
            var path = MasterSnapshotPath(settings, customer);
            return File.Exists(path) ? JsonSerializer.Deserialize<MasterSnapshot>(File.ReadAllBytes(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static void SaveMasterSnapshot(DatabaseSettings settings, bool customer, MasterResult result) =>
        WritePortableFile(MasterSnapshotPath(settings, customer),
            JsonSerializer.SerializeToUtf8Bytes(new MasterSnapshot(DateTimeOffset.Now, result)));

    private static void RefreshStartupMasters(DatabaseSettings settings, SignIn? credentials, DateTime today, List<string> failures)
    {
        if (settings.Masters is null) return;
        foreach (var customer in new[] { true, false })
        {
            try
            {
                if (ReadMasterSnapshot(settings, customer)?.SavedAt.LocalDateTime.Date == today) continue;
                SaveMasterSnapshot(settings, customer, ReadMaster(customer, settings, MasterExtras(settings, customer), credentials));
            }
            catch (Exception ex) when (ex is OdbcException or InvalidOperationException or IOException or
                UnauthorizedAccessException or ArithmeticException or JsonException)
            {
                failures.Add(customer ? "得意先マスター" : "仕入先マスター");
            }
        }
    }
}
