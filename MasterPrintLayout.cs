using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class Viewer
{
    private sealed record MasterPrintLayout(int FontSize, int Groups, decimal RowHeight = 0,
        decimal CodeWidth = 0, decimal NameWidth = 0, decimal DetailWidth = 0)
    {
        public bool HasValidFontAndGroups => FontSize is >= 6 and <= 14 && Groups is >= 1 and <= 10;

        public bool FitsPaper => RowHeight is >= 2 and <= 15 &&
            CodeWidth is >= 3 and <= 281 && NameWidth is >= 3 and <= 281 && DetailWidth is >= 3 and <= 281 &&
            (CodeWidth + NameWidth + DetailWidth) * Groups + (Groups - 1) * 1.6m <= 281m;
    }

    private static MasterPrintLayout ReadMasterPrintLayout(DatabaseSettings settings, bool customer)
    {
        var layout = customer ? settings.Masters?.CustomerPrintLayout : settings.Masters?.SupplierPrintLayout;
        if (layout is not { HasValidFontAndGroups: true }) layout = customer ? new(7, 8) : new(8, 4);
        if (layout.FitsPaper) return layout;

        decimal FloorTenths(decimal value) => Math.Floor(value * 10) / 10;
        var groupWidth = (281m - (layout.Groups - 1) * 1.6m) / layout.Groups;
        var codeWidth = FloorTenths(groupWidth * (customer ? 0.19m : 0.22m));
        var detailWidth = FloorTenths(groupWidth * (customer ? 0.16m : 0.22m));
        return layout with
        {
            RowHeight = FloorTenths((layout.FontSize + 2) * 25.4m / 72),
            CodeWidth = codeWidth,
            NameWidth = FloorTenths(groupWidth - codeWidth - detailWidth),
            DetailWidth = detailWidth
        };
    }

    private void SaveMasterPrintLayout(JsonElement request)
    {
        var customer = IsCustomerMaster(request);
        if (exportName != (customer ? "得意先名一覧表" : "仕入先コード一覧"))
            throw new InvalidOperationException("対象のマスターを開き直してください。");

        var layout = new MasterPrintLayout(request.GetProperty("fontSize").GetInt32(), request.GetProperty("groups").GetInt32(),
            request.GetProperty("rowHeight").GetDecimal(), request.GetProperty("codeWidth").GetDecimal(),
            request.GetProperty("nameWidth").GetDecimal(), request.GetProperty("detailWidth").GetDecimal());
        if (!layout.HasValidFontAndGroups)
            throw new ArgumentException("文字サイズは6～14 pt、横の組数は1～10の整数で指定してください。");

        if (!layout.FitsPaper)
            throw new ArgumentException("行の高さは2～15 mm、各列は3 mm以上で、全組がA4横の印刷幅281 mmに収まるように指定してください。");

        var snapshot = File.ReadAllText(LocalSettingsPath);
        var root = JsonNode.Parse(snapshot)!.AsObject();
        root["Masters"]![customer ? "CustomerPrintLayout" : "SupplierPrintLayout"] =
            new JsonObject
            {
                ["FontSize"] = layout.FontSize, ["Groups"] = layout.Groups, ["RowHeight"] = layout.RowHeight,
                ["CodeWidth"] = layout.CodeWidth, ["NameWidth"] = layout.NameWidth, ["DetailWidth"] = layout.DetailWidth
            };
        ReplaceLocalSettings(snapshot, root);
        SendMaster(customer, exportHeaders.Skip(3), "印刷レイアウトを保存しました。", printLayoutSaved: true);
    }
}
