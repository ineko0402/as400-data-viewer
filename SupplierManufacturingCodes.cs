using System.Data.Odbc;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static string ManufacturingCodesPath(DatabaseSettings settings)
    {
        var source = Encoding.UTF8.GetBytes(settings.Dsn + "\n" + settings.Schema);
        var key = Convert.ToHexString(SHA256.HashData(source));
        return Path.Combine(LedgerDirectory, $"supplier-manufacturing-{key}.json");
    }

    private static Dictionary<string, string> ReadManufacturingOverrides(string path)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (File.Exists(path))
        {
            var saved = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
                ?? throw new IOException("保存済みの生産コードを読み込めませんでした。");
            foreach (var item in saved) result[item.Key] = item.Value;
        }
        return result;
    }

    private const string InHouseProductionCode = "01";
    private const string ProductionCodeSeparator = " / ";

    private static Dictionary<string, string> ReadManufacturingCodes(DatabaseSettings settings, OdbcConnection connection)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (code, value) in settings.Masters?.SupplierManufacturingCodes ?? [])
            result[code.Trim()] = value.Trim();

        var seed = Path.Combine(AppContext.BaseDirectory, "SupplierManufacturingCodes.Local.tsv");
        if (File.Exists(seed))
            foreach (var item in ParseManufacturingCodes(File.ReadAllText(seed)))
                result[item.Key] = item.Value;

        foreach (var item in ReadProductionConstants(connection, SqlIdentifier(settings.Schema)))
            result[item.Key] = item.Value;

        foreach (var item in ReadManufacturingOverrides(ManufacturingCodesPath(settings)))
            result[item.Key] = item.Value;
        return result;
    }

    private static Dictionary<string, string> ReadProductionConstants(OdbcConnection connection, string schema)
    {
        using var command = connection.CreateCommand();
        command.CommandTimeout = 30;
        command.CommandText = $"SELECT RXBAN, RXDATA FROM {schema}.SRX1800 " +
            "WHERE RXRECD = 'RX' AND RXJOCD = ' ' AND RXBAN LIKE 'PROD%'";
        var records = new List<(string Key, string Data)>();
        try
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
                records.Add((CellText(reader, 0), CellText(reader, 1)));
        }
        catch (OdbcException ex) when (ex.Errors.Cast<OdbcError>().Any(error =>
            error.SQLState is "42S02" or "42704"))
        {
            // Some deployments have only the existing local supplier-code settings.
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        return ParseProductionConstants(records);
    }

    private static Dictionary<string, string> ParseProductionConstants(IEnumerable<(string Key, string Data)> records)
    {
        var matches = new List<(string Production, string Supplier)>();
        foreach (var (key, data) in records)
        {
            if (!Regex.IsMatch(key, @"\APROD[0-9]{2}\z")) continue;
            var production = key[4..];
            if (production == InHouseProductionCode) continue;

            // The supplier and report codes are the trailing fields in RXDATA.
            var fields = Regex.Match(data, @"(?:^|\s)([0-9]{3})\s+[0-9]{2}\s*\z");
            if (fields.Success) matches.Add((production, fields.Groups[1].Value));
        }

        return matches.Distinct()
            .GroupBy(item => item.Production, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .SelectMany(group => group)
            .GroupBy(item => item.Supplier, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key,
                group => string.Join(ProductionCodeSeparator, group.Select(item => item.Production).Order(StringComparer.Ordinal)),
                StringComparer.OrdinalIgnoreCase);
    }

    private static Dictionary<string, string> ParseManufacturingCodes(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        using var reader = new StringReader(text);
        for (var lineNumber = 1; reader.ReadLine() is { } line; lineNumber++)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var cells = line.Split('\t');
            if (lineNumber == 1 && cells.Length == 2 &&
                (cells[0].Trim(), cells[1].Trim()) is ("仕入先コード", "生産コード") or ("SRBAN", "SRSZ"))
                continue;
            if (cells.Length != 2)
                throw new ArgumentException($"{lineNumber}行目は仕入先コードと生産コードのタブ区切りで指定してください。");

            var supplier = cells[0].Trim();
            var value = cells[1].Trim();
            if (supplier.Length == 0)
                throw new ArgumentException($"{lineNumber}行目の仕入先コードが空欄です。");
            ValidateManufacturingCode(supplier, value);
            if (value.Length > 0 && !result.TryAdd(supplier, value))
                throw new ArgumentException($"{lineNumber}行目の仕入先コードが重複しています。");
        }
        return result;
    }

    private static void ValidateManufacturingCode(string supplier, string code)
    {
        if (supplier.Length is < 1 or > 64 || code.Length > 64 ||
            supplier.Any(char.IsControl) || code.Any(char.IsControl))
            throw new ArgumentException("仕入先コードと生産コードは64文字以内で指定してください。");
    }

    private void SaveManufacturingCodes(JsonElement request, bool import)
    {
        if (exportName != "仕入先コード一覧")
            throw new InvalidOperationException("仕入先マスターを開いてから生産コードを編集してください。");

        Dictionary<string, string> changes;
        if (import)
        {
            var text = request.GetProperty("text").GetString() ?? "";
            if (text.Length > 100000) throw new ArgumentException("取り込めるテキストは10万文字までです。");
            changes = ParseManufacturingCodes(text);
            if (changes.Count == 0) throw new ArgumentException("取り込める生産コードがありません。");
        }
        else
        {
            var supplier = request.GetProperty("supplier").GetString()?.Trim() ?? "";
            var code = request.GetProperty("code").GetString()?.Trim() ?? "";
            ValidateManufacturingCode(supplier, code);
            if (!rows.Any(row => string.Equals(row[0], supplier, StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("一覧にある仕入先を選んでください。");
            changes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [supplier] = code };
        }

        var path = ManufacturingCodesPath(ReadSettings());
        Directory.CreateDirectory(LedgerDirectory);
        using (File.Open(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            var saved = ReadManufacturingOverrides(path);
            foreach (var item in changes) saved[item.Key] = item.Value;
            var temp = path + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(saved, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temp, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        foreach (var row in rows)
            if (changes.TryGetValue(row[0], out var code)) row[2] = code;
        SendMaster(false, exportHeaders.Skip(3), import ? $"{changes.Count:N0}件の生産コードを取り込みました。" : "生産コードを保存しました。");
    }
}
