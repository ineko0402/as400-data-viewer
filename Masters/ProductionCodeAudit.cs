using System.Data.Odbc;
using System.Globalization;

internal sealed partial class Viewer
{
    private async Task ShowUnregisteredProductionCodesAsync(bool refresh)
    {
        var result = await WithSignInAsync(signIn => ReadUnregisteredProductionCodes(signIn, refresh));
        if (result is null)
        {
            Send(new { error = "サインオンをキャンセルしました。" });
            return;
        }

        rows = result;
        exportHeaders = ["生産コード", "受注残の明細数", "売掛残の明細数"];
        exportName = "未登録の生産コード";
        Send(new { headers = exportHeaders, rows, message = refresh ? "SRX1800を再取得し、照合しました。" : null });
    }

    private static List<string[]> ReadUnregisteredProductionCodes(SignIn? signIn, bool refresh)
    {
        var settings = ReadSettings();
        var schema = SqlIdentifier(settings.Schema);
        var sources = new[]
        {
            (Table: SqlIdentifier(settings.Table), Column: "JZPROD"),
            (Table: SqlIdentifier(settings.Receivables?.SalesTable ?? "URIKAKE"), Column: "UKPROD")
        };
        var missing = new SortedDictionary<string, long[]>(StringComparer.OrdinalIgnoreCase);
        using var connection = CreateConnection(settings.Dsn!, signIn);
        connection.Open();
        var registered = ReadManufacturingCodes(settings, connection, requireConstants: refresh).Values
            .SelectMany(value => value.Split(ProductionCodeSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Select(NormalizeProductionCode)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < sources.Length; index++)
        {
            var (table, column) = sources[index];
            var code = $"TRIM(CAST({column} AS VARCHAR(64)))";
            using var command = connection.CreateCommand();
            command.CommandTimeout = 30;
            command.CommandText = $"SELECT {code}, CAST(COUNT_BIG(*) AS VARCHAR(24)) FROM {schema}.{table} " +
                $"WHERE {code} <> '' GROUP BY {code}";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var value = NormalizeProductionCode(CellText(reader, 0));
                if (value.Length == 0 || value == InHouseProductionCode || registered.Contains(value)) continue;
                if (!missing.TryGetValue(value, out var counts))
                {
                    counts = new long[sources.Length];
                    missing.Add(value, counts);
                }
                counts[index] += long.Parse(CellText(reader, 1), CultureInfo.InvariantCulture);
            }
        }

        return missing.Select(item => new[]
        {
            item.Key,
            item.Value[0].ToString(CultureInfo.InvariantCulture),
            item.Value[1].ToString(CultureInfo.InvariantCulture)
        }).ToList();
    }
    private static string NormalizeProductionCode(string value)
    {
        var code = value.Trim();
        return code.Length == 1 && char.IsAsciiDigit(code[0]) ? code.PadLeft(2, '0') : code;
    }
}
