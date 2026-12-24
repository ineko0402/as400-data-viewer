using ClosedXML.Excel;
using System.Globalization;

internal static class LedgerWorkbook
{
    private const string WorkbookFont = "MS Pゴシック";
    private const string UsdAmountFormat = @"#,##0.00"" USD"";[Red]-#,##0.00"" USD""";

    public static void Write(Stream output, List<LedgerRow> items, DateOnly month, LedgerAging? aging = null)
    {
        aging ??= new();
        var cutoff = LedgerMonthlyReport.Cutoff(month);
        using var workbook = new XLWorkbook();
        var monthly = workbook.Worksheets.Add("得意先別・売上月別");
        var (headers, body) = LedgerMonthlyReport.Build(items, month);
        monthly.Cell(1, 1).Value = cutoff.ToDateTime(TimeOnly.MinValue);
        monthly.Cell(1, 1).Style.DateFormat.Format = @"yyyy/mm/dd""時点""";
        WriteHeaders(monthly, 3, headers);
        for (var i = 0; i < body.Count; i++)
        {
            monthly.Cell(i + 4, 1).Value = body[i][0];
            for (var j = 1; j < headers.Length; j++)
                monthly.Cell(i + 4, j + 1).Value = decimal.Parse(body[i][j], CultureInfo.InvariantCulture);
        }
        monthly.Style.Font.FontName = WorkbookFont;
        monthly.Style.Font.FontSize = 8;
        monthly.Column(1).Width = 25;
        monthly.Columns(2, headers.Length).Width = 9.2;
        monthly.Columns(2, headers.Length).Style.NumberFormat.Format = "#,##0;[Red]-#,##0";
        monthly.Row(body.Count + 3).Style.Font.Bold = true;
        monthly.PageSetup.PaperSize = XLPaperSize.A4Paper;
        monthly.PageSetup.PageOrientation = XLPageOrientation.Landscape;
        monthly.PageSetup.FitToPages(1, 1);
        monthly.PageSetup.PrintAreas.Add(1, 1, body.Count + 3, headers.Length);
        monthly.PageSetup.Margins.Left = monthly.PageSetup.Margins.Right = 0.25;
        monthly.PageSetup.Margins.Top = monthly.PageSetup.Margins.Bottom = 0.25;
        monthly.SheetView.FreezeRows(3);

        var outstanding = workbook.Worksheets.Add("未入金インボイスリスト");
        WriteHeaders(outstanding, 1, ["コード", "客先名", "invoice", "出荷日", "未入金", "外貨", "入金状況"]);
        var beforeClosing = items.Where(row => row.SalesDate <= cutoff &&
            LedgerMonthlyReport.OutstandingAt(row, cutoff) != 0);
        var rowNumber = 2;
        foreach (var group in SortInvoices(beforeClosing.GroupBy(InvoiceKey)))
        {
            var first = group.First();
            WriteInvoice(outstanding, rowNumber, first, group.Select(row => row.ShipmentDate));
            outstanding.Cell(rowNumber, 5).Value = group.Sum(row => LedgerMonthlyReport.OutstandingAt(row, cutoff));
            WriteNullableAmount(outstanding.Cell(rowNumber, 6), group.Select(row => row.Dollars));
            var statuses = group.Where(row => row.DeductionMatch is null && row.PaymentDate > cutoff && row.AppliedAmount != 0)
                .Select(row => row.PaymentDate!.Value).Distinct().Order()
                .Select(date => date.ToString("M/d", CultureInfo.InvariantCulture) +
                    (group.All(row => row.PaymentDate <= date && row.Balance == 0) ? "入金済" : "一部入金"));
            var level = aging.Level(group.Min(row => row.ShipmentDate), cutoff);
            if (level > 0)
                outstanding.Range(rowNumber, 1, rowNumber, 7).Style.Fill.BackgroundColor =
                    level == 2 ? XLColor.FromHtml("#FFC000") : XLColor.Yellow;
            outstanding.Cell(rowNumber++, 7).Value = string.Join("、", group.Any(row => row.PendingDeduction.HasValue) ? statuses.Append("売り下げ待ち・照合") : statuses);
        }
        FormatInvoiceSheet(outstanding, 7);
        outstanding.Column(5).Style.NumberFormat.Format = "#,##0;[Red]-#,##0";
        outstanding.Column(6).Style.NumberFormat.Format = UsdAmountFormat;
        outstanding.Column(6).Width = 22;
        outstanding.Column(7).Width = 27;

        var history = workbook.Worksheets.Add("入金履歴表");
        WriteHeaders(history, 1, ["コード", "客先名", "invoice", "出荷日", "入金日", "帳簿合計", "外貨合計"]);
        var paid = items.Where(row => !row.Advance && row.DeductionMatch is null && row.PaymentDate is { } date && date <= cutoff && row.Balance == 0);
        rowNumber = 2;
        foreach (var group in SortInvoices(paid.GroupBy(row => (Invoice: InvoiceKey(row), Date: row.PaymentDate!.Value))))
        {
            var first = group.First();
            WriteInvoice(history, rowNumber, first, group.Select(row => row.ShipmentDate));
            WriteDate(history.Cell(rowNumber, 5), group.Key.Date);
            history.Cell(rowNumber, 6).Value = group.Sum(row => row.BookAmount);
            WriteNullableAmount(history.Cell(rowNumber++, 7), group.Select(row => row.Dollars));
        }
        FormatInvoiceSheet(history, 7);
        history.Column(5).Style.DateFormat.Format = "yyyy/mm/dd";
        history.Column(6).Style.NumberFormat.Format = "#,##0;[Red]-#,##0";
        history.Column(7).Style.NumberFormat.Format = UsdAmountFormat;
        history.Column(7).Width = 22;
        workbook.SaveAs(output);
    }

    private static (string Code, string Name, string Invoice) InvoiceKey(LedgerRow row)
    {
        var (code, name) = LedgerMonthlyReport.CustomerKey(row);
        return (code, name, row.Invoice is "" or "インボイス不明" ? "インボイス不明" : row.Invoice);
    }

    private static IOrderedEnumerable<IGrouping<(string Code, string Name, string Invoice), LedgerRow>>
        SortInvoices(IEnumerable<IGrouping<(string Code, string Name, string Invoice), LedgerRow>> groups) =>
        groups.OrderBy(group => LedgerMonthlyReport.CodeSortKey(group.Key.Code), StringComparer.Ordinal)
            .ThenBy(group => group.Key.Invoice, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Name, StringComparer.Ordinal);

    private static IOrderedEnumerable<IGrouping<((string Code, string Name, string Invoice) Invoice, DateOnly Date), LedgerRow>>
        SortInvoices(IEnumerable<IGrouping<((string Code, string Name, string Invoice) Invoice, DateOnly Date), LedgerRow>> groups) =>
        groups.OrderBy(group => LedgerMonthlyReport.CodeSortKey(group.Key.Invoice.Code), StringComparer.Ordinal)
            .ThenBy(group => group.Key.Invoice.Invoice, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Invoice.Name, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Date);

    private static void WriteInvoice(IXLWorksheet sheet, int index, LedgerRow first, IEnumerable<DateOnly?> dates)
    {
        sheet.Cell(index, 1).Value = first.Code;
        sheet.Cell(index, 2).Value = first.Customer;
        sheet.Cell(index, 3).Value = InvoiceKey(first).Invoice;
        var shipments = dates.OfType<DateOnly>().Distinct().Order().ToArray();
        if (shipments.Length == 1) WriteDate(sheet.Cell(index, 4), shipments[0]);
        else if (shipments.Length > 1)
            sheet.Cell(index, 4).Value = string.Join("、", shipments.Select(date => date.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture)));
    }

    private static void WriteNullableAmount(IXLCell cell, IEnumerable<decimal?> values)
    {
        var amounts = values.OfType<decimal>().ToArray();
        if (amounts.Length > 0) cell.Value = amounts.Sum();
    }

    private static void WriteDate(IXLCell cell, DateOnly date)
    {
        cell.Value = date.ToDateTime(TimeOnly.MinValue);
        cell.Style.DateFormat.Format = "yyyy/mm/dd";
    }

    private static void WriteHeaders(IXLWorksheet sheet, int row, string[] headers)
    {
        for (var i = 0; i < headers.Length; i++) sheet.Cell(row, i + 1).Value = headers[i];
        var range = sheet.Range(row, 1, row, headers.Length);
        range.Style.Font.Bold = true;
        range.Style.Fill.BackgroundColor = XLColor.FromHtml("#E5F2F6");
    }

    private static void FormatInvoiceSheet(IXLWorksheet sheet, int columns)
    {
        sheet.Style.Font.FontName = WorkbookFont;
        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, columns).Width = 16;
        sheet.Column(2).Width = 32;
        sheet.Column(4).Width = 20;
    }
}
