using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class Viewer
{
    private static string[] ReadSupplierPrintExclusions(DatabaseSettings settings) =>
        (settings.Masters?.SupplierPrintExcludedCodes ?? [])
            .Select(code => code.Trim())
            .Where(code => code.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private void SaveSupplierPrintExclusions(JsonElement request)
    {
        if (exportName != "仕入先コード一覧")
            throw new InvalidOperationException("仕入先一覧を読み込んでから保存してください。");

        var requested = request.GetProperty("excluded").Deserialize<string[]>()
            ?? throw new ArgumentException("印刷対象外の仕入先を確認してください。");
        var snapshot = File.ReadAllText(LocalSettingsPath);
        var settings = ParseSettings(snapshot);
        var displayed = rows.Select(row => row[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (requested.Any(code => !displayed.Contains(code)))
            throw new ArgumentException("一覧に表示されている仕入先を指定してください。");

        var excluded = ReadSupplierPrintExclusions(settings)
            .Where(code => !displayed.Contains(code))
            .Concat(requested)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var root = JsonNode.Parse(snapshot)!.AsObject();
        root["Masters"]!["SupplierPrintExcludedCodes"] = JsonSerializer.SerializeToNode(excluded);
        ReplaceLocalSettings(snapshot, root);
        SendMaster(false, exportHeaders.Skip(3), "印刷対象を保存しました。");
    }
}
