using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class Viewer
{
    private sealed record MasterPrintLayout(int FontSize, int Groups)
    {
        public bool IsValid => FontSize is >= 6 and <= 14 && Groups is >= 1 and <= 10;
    }

    private static MasterPrintLayout ReadMasterPrintLayout(DatabaseSettings settings, bool customer)
    {
        var layout = customer ? settings.Masters?.CustomerPrintLayout : settings.Masters?.SupplierPrintLayout;
        return layout is { IsValid: true } ? layout : customer ? new(7, 8) : new(8, 4);
    }

    private void SaveMasterPrintLayout(JsonElement request)
    {
        var customer = IsCustomerMaster(request);
        if (exportName != (customer ? "得意先名一覧表" : "仕入先コード一覧"))
            throw new InvalidOperationException("対象のマスターを開き直してください。");

        var layout = new MasterPrintLayout(request.GetProperty("fontSize").GetInt32(), request.GetProperty("groups").GetInt32());
        if (!layout.IsValid)
            throw new ArgumentException("文字サイズは6～14 pt、横の組数は1～10の整数で指定してください。");

        var snapshot = File.ReadAllText(LocalSettingsPath);
        var root = JsonNode.Parse(snapshot)!.AsObject();
        root["Masters"]![customer ? "CustomerPrintLayout" : "SupplierPrintLayout"] =
            new JsonObject { ["FontSize"] = layout.FontSize, ["Groups"] = layout.Groups };
        ReplaceLocalSettings(snapshot, root);
        SendMaster(customer, exportHeaders.Skip(3), "印刷レイアウトを保存しました。", printLayoutSaved: true);
    }
}
