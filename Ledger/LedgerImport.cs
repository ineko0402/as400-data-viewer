using System.Globalization;
using Microsoft.VisualBasic.FileIO;

internal sealed record LedgerRow(string Customer, string Code, DateOnly SalesDate, decimal BookAmount,
    string Invoice, DateOnly? ShipmentDate, decimal? Dollars, decimal? Freight, DateOnly? PaymentDate,
    bool Advance, decimal AppliedAmount, string Notes, InvoiceSale[]? Sales = null, decimal? FreightRate = null, decimal? FreightDollars = null, Guid? ReceiptId = null, Guid? ImportedReceiptId = null, LedgerVoucher? Voucher = null, Guid? SplitId = null, Guid? PendingDeduction = null, Guid? DeductionMatch = null, string? DeductionReason = null, string? DeductionInvoice = null, DateOnly? ExpectedPaymentDate = null)
{
    public decimal Balance => BookAmount - AppliedAmount;
    public decimal Outstanding => Advance ? 0 : Balance;
    public decimal? Rate => Dollars is null or 0 ? null
        : decimal.Round((BookAmount + (Freight ?? 0)) / Dollars.Value, 0, MidpointRounding.ToEven);
}

internal static class LedgerImport
{
    public static List<LedgerRow> Parse(string text)
    {
        using var parser = new TextFieldParser(new StringReader(text));
        parser.SetDelimiters("\t");
        parser.HasFieldsEnclosedInQuotes = true;
        var header = parser.ReadFields() ?? [];
        string[] required = ["客先名", "コード", "売上日", "帳簿", "invoice", "出荷日",
            "外貨", "運賃", "入金日", "入金額", "備考"];
        var indexes = required.Select(name => Array.FindIndex(header,
            value => string.Equals(value.TrimStart('\uFEFF').Trim(), name, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (indexes.Contains(-1))
            throw new FormatException("Excelの見出し行も含めてコピーしてください。不足列：" +
                string.Join("、", required.Where((_, index) => indexes[index] < 0)));

        var rows = new List<LedgerRow>();
        while (!parser.EndOfData)
        {
            var line = parser.LineNumber;
            try
            {
                var cells = parser.ReadFields() ?? [];
                if (cells.All(string.IsNullOrWhiteSpace)) continue;
                string Cell(int index) => indexes[index] < cells.Length ? cells[indexes[index]].Trim() : "";
                var payment = Cell(8);
                var advance = payment == "仮受金";
                var book = ReadNumber(Cell(3), "帳簿") ?? throw new FormatException("帳簿が空欄です。");
                var row = new LedgerRow(Cell(0), Cell(1), ReadDate(Cell(2), "売上日")
                    ?? throw new FormatException("売上日が空欄です。"), book, Cell(4), ReadDate(Cell(5), "出荷日"),
                    ReadNumber(Cell(6), "外貨"), ReadNumber(Cell(7), "運賃"),
                    advance ? null : ReadDate(payment, "入金日"), advance, ReadNumber(Cell(9), "入金額") ?? 0, Cell(10));
                rows.Add(row);
            }
            catch (Exception ex) when (ex is FormatException or MalformedLineException)
            {
                throw new FormatException($"Excelの{line}行目：{ex.Message}", ex);
            }
        }
        if (rows.Count == 0) throw new FormatException("取り込める明細がありません。");
        return rows;
    }

    private static decimal? ReadNumber(string value, string label)
    {
        if (value.Length == 0) return null;
        var text = value.Replace("US$", "").Replace("$", "").Replace("＄", "")
            .Replace("¥", "").Replace("￥", "").Replace("円", "").Trim();
        if (decimal.TryParse(text, NumberStyles.Number | NumberStyles.AllowParentheses,
            CultureInfo.InvariantCulture, out var result))
            return result;
        throw new FormatException($"{label}を数値として読めません。");
    }

    private static DateOnly? ReadDate(string value, string label)
    {
        if (value.Length == 0) return null;
        // 台帳の2桁年は2000年代として扱う。
        if (value.Length >= 3 && value[2] is '/' or '-') value = "20" + value;
        string[] formats = ["yyyy/M/d", "yyyy-M-d"];
        if (DateOnly.TryParseExact(value, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return date;
        throw new FormatException($"{label}を日付として読めません。");
    }
}
