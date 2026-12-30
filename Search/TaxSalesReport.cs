using System.Data.Odbc;
using System.Text.Json;
using ClosedXML.Excel;

internal sealed partial class Viewer
{
    private sealed record TaxSalesRow(string Code, string Name, string Group, decimal[] Months, decimal Total);
    private sealed record TaxSalesResult(DateOnly Start, DateOnly End, string[] Months,
        TaxSalesRow[] Domestic, TaxSalesRow[] Overseas);
    private TaxSalesResult? taxSalesResult;

    private async Task ShowTaxSalesAsync(JsonElement request)
    {
        taxSalesResult = null;
        var start = ParseSearchDate(request, "start");
        var end = ParseSearchDate(request, "end");
        if (end < start) throw new ArgumentException("終了日は開始日以降を指定してください。");
        var overseasLimit = request.GetProperty("overseasLimit").GetInt32();
        if (overseasLimit is not (0 or 10)) throw new ArgumentException("海外の表示件数を選び直してください。");
        var settings = ReadSettings();
        var config = settings.Receivables ?? throw new InvalidOperationException("売掛残の接続設定が必要です。");
        taxSalesResult = await WithSignInAsync(credentials => ReadTaxSales(settings, config, credentials, start, end, overseasLimit))
            ?? throw new InvalidOperationException("サインオンをキャンセルしました。");
        Send(new { taxSales = taxSalesResult });
    }

    private static Dictionary<string, (string Name, string Group)> ReadSalesCustomerGroups(
        OdbcConnection connection, string schema, ReceivableSettings config)
    {
        var master = new Dictionary<string, (string Name, string Group)>(StringComparer.OrdinalIgnoreCase);
        using (var query = connection.CreateCommand())
        {
            query.CommandTimeout = 30;
            string Column(string key) => ConfiguredColumn(config.CustomerColumns, key);
            query.CommandText = $"SELECT {Column("Code")}, {Column("Name")}, TKGROP FROM {schema}.{SqlIdentifier(config.CustomerTable)} WHERE {Column("Status")} = ' '";
            using var reader = query.ExecuteReader();
            while (reader.Read())
            {
                var code = CellText(reader, 0).Trim();
                var record = (CellText(reader, 1).Trim().Replace('\uE0BE', '㈲'), CellText(reader, 2).Trim().ToUpperInvariant());
                if (master.TryGetValue(code, out var previous) && previous.Group != record.Item2)
                    throw new InvalidOperationException($"得意先 {code} の区分が重複しています。");
                master.TryAdd(code, record);
            }
        }

        return master;
    }

    private static bool IsOverseasGroup(string? group) => group is not ("F" or "K");

    private static TaxSalesResult ReadTaxSales(DatabaseSettings settings, ReceivableSettings config, SignIn? credentials,
        DateOnly start, DateOnly end, int overseasLimit)
    {
        using var connection = CreateConnection(settings.Dsn!, credentials);
        connection.Open();
        var schema = SqlIdentifier(settings.Schema);
        var master = ReadSalesCustomerGroups(connection, schema, config);
        var monthCount = (end.Year - start.Year) * 12 + end.Month - start.Month + 1;
        var months = Enumerable.Range(0, monthCount)
            .Select(offset => new DateOnly(start.Year, start.Month, 1).AddMonths(offset).ToString("yyyy-MM")).ToArray();
        var domestic = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
        var overseas = new Dictionary<string, decimal[]>(StringComparer.OrdinalIgnoreCase);
        using var sales = CreateReceivableQuery(connection, schema, config, start, end, []);
        foreach (var line in ReadReceivableRows(sales))
        {
            var code = line.Code.Trim().ToUpperInvariant();
            bool exported = IsOverseasGroup(master.GetValueOrDefault(code).Group);
            var target = exported ? overseas : domestic;
            if (!exported && code.StartsWith('A')) code = "A0";
            if (!target.TryGetValue(code, out var amounts)) target[code] = amounts = new decimal[monthCount];
            amounts[(line.Date.Year - start.Year) * 12 + line.Date.Month - start.Month] += line.BookAmount;
        }

        TaxSalesRow Row(KeyValuePair<string, decimal[]> entry)
        {
            var (name, group) = master.GetValueOrDefault(entry.Key);
            return new(entry.Key, name ?? "", group ?? "", entry.Value, entry.Value.Sum());
        }

        var ranked = overseas.Select(Row).OrderByDescending(row => row.Total)
            .ThenBy(row => LedgerMonthlyReport.CodeSortKey(row.Code), StringComparer.Ordinal);
        return new(start, end, months,
            domestic.Select(Row).OrderByDescending(row => row.Total).ThenBy(row => LedgerMonthlyReport.CodeSortKey(row.Code), StringComparer.Ordinal).ToArray(),
            (overseasLimit == 0 ? ranked : ranked.Take(overseasLimit)).ToArray());
    }

    private void SaveTaxSalesWorkbook()
    {
        var report = taxSalesResult ?? throw new InvalidOperationException("先に集計を実行してください。");
        using var dialog = new SaveFileDialog { Filter = "Excel ブック|*.xlsx", DefaultExt = "xlsx",
            FileName = $"消費税申告用売上_{report.Start:yyyyMMdd}_{report.End:yyyyMMdd}.xlsx" };
        if (dialog.ShowDialog(this) != DialogResult.OK) { Send(new { taxSalesExport = "キャンセルしました。" }); return; }

        using var workbook = new XLWorkbook();
        WriteTaxSalesSheet(workbook.AddWorksheet("国内"), report, report.Domestic, false);
        WriteTaxSalesSheet(workbook.AddWorksheet("海外"), report, report.Overseas, true);
        var temp = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, $".{Guid.NewGuid():N}.xlsx");
        try
        {
            workbook.SaveAs(temp);
            File.Move(temp, dialog.FileName, overwrite: true);
        }
        finally { File.Delete(temp); }
        Send(new { taxSalesExport = "Excelを保存しました。" });
    }

    private static void WriteTaxSalesSheet(IXLWorksheet sheet, TaxSalesResult report, TaxSalesRow[] entries, bool overseas)
    {
        string[] headers = overseas
            ? ["RANK", "得意先コード", "得意先名", ..report.Months, "期間合計", "グループ"]
            : ["得意先コード", "得意先名", ..report.Months, "期間合計"];
        sheet.Cell(1, 1).Value = $"{report.Start:yyyy/MM/dd} ～ {report.End:yyyy/MM/dd}";
        sheet.Cell(2, 1).Value = overseas ? "海外（F・K以外）" : "国内（F・K、Aで始まるコードはA0に集約）";
        for (int i = 0; i < headers.Length; i++) sheet.Cell(3, i + 1).Value = headers[i];
        sheet.Range(3, 1, 3, headers.Length).Style.Font.Bold = true;
        int row = 4;
        int codeColumn = overseas ? 2 : 1;
        foreach (var entry in entries)
        {
            if (overseas) sheet.Cell(row, 1).Value = row - 3;
            sheet.Cell(row, codeColumn).Value = entry.Code;
            sheet.Cell(row, codeColumn + 1).Value = entry.Name;
            for (int i = 0; i < entry.Months.Length; i++)
                sheet.Cell(row, codeColumn + 2 + i).Value = entry.Months[i];
            sheet.Cell(row, codeColumn + 2 + entry.Months.Length).Value = entry.Total;
            if (overseas) sheet.Cell(row, headers.Length).Value = entry.Group;
            row++;
        }
        sheet.Columns(1, headers.Length).Width = 13;
        sheet.Column(codeColumn + 1).Width = 30;
        if (entries.Length > 0)
            sheet.Range(4, codeColumn + 2, row - 1, codeColumn + 2 + report.Months.Length).Style.NumberFormat.Format = "#,##0";
        sheet.SheetView.FreezeRows(3);
    }
}
