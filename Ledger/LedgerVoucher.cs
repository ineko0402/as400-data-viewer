using System.Globalization;
using System.Text.Json;

internal sealed record LedgerVoucher(string Mode, decimal Book, decimal? InvoiceUsd, decimal? DepositUsd,
    decimal UsdFee, decimal InternalRate, decimal JpyFee, decimal HandlingFee, decimal Deposit,
    decimal Discount, decimal ExchangeGain, decimal ExchangeLoss);

internal sealed partial class Viewer
{
    private static LedgerVoucher? CalculateLedgerVoucher(JsonElement request, LedgerRow[] rows)
    {
        if (!request.TryGetProperty("voucher", out var fields)) return null;
        var mode = fields.GetProperty("mode").GetString();
        if (mode == "") return null;
        if (mode is not ("usd" or "converted" or "jpy"))
            throw new ArgumentException("入金方法を選び直してください。");

        decimal Read(string name, bool required = false, bool whole = false)
        {
            var text = fields.GetProperty(name).GetString() ?? "";
            if (text.Length == 0 && !required) return 0;
            if (!decimal.TryParse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
                || value < 0 || value > 999999999999999m || whole && value != decimal.Truncate(value))
                throw new ArgumentException("入金額・手数料・社内レートを確認してください。円金額は整数で入力します。");
            return value;
        }

        var book = rows.Sum(row => row.Balance);
        decimal? invoiceUsd = rows.All(row => row.Dollars.HasValue) ? rows.Sum(row => row.Dollars!.Value) : null;
        var usdFee = mode == "jpy" ? 0 : Read("usdFee");
        var rate = mode == "jpy" ? 0 : Read("rate", required: usdFee != 0);
        if (usdFee != 0 && rate == 0) throw new ArgumentException("社内レートは0より大きい値を入力してください。");
        var feeYen = decimal.Truncate(usdFee * rate);
        decimal? depositUsd = null;
        decimal deposit, jpyFee = 0, handlingFee = 0;
        if (mode == "usd")
        {
            depositUsd = Read("depositUsd", required: true);
            if (invoiceUsd is null || depositUsd + usdFee != invoiceUsd)
                throw new ArgumentException("着金USDと銀行手数料USDの合計をインボイス外貨合計に合わせてください。差額を確認してから消し込めます。");
            deposit = book - feeYen;
        }
        else
        {
            deposit = Read("deposit", required: true, whole: true);
            jpyFee = Read("jpyFee", whole: true);
            if (mode == "jpy") handlingFee = Read("handlingFee", whole: true);
        }

        if (deposit <= 0) throw new ArgumentException("入金額は0より大きい値を入力してください。");
        var discount = feeYen + jpyFee + handlingFee;
        var difference = deposit + discount - book;
        return new(mode, book, invoiceUsd, depositUsd, usdFee, rate, jpyFee, handlingFee, deposit,
            discount, Math.Max(difference, 0), Math.Max(-difference, 0));
    }
}
