using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static bool CanEditLedgerRow(LedgerRow row) => row.Sales is not { Length: > 0 } && row.ReceiptId is null && row.ImportedReceiptId is null && row.SplitId is null && row.DeductionMatch is null;
    private static bool CanEditLedgerBook(LedgerRow row) => row.PaymentDate is null && !row.Advance && row.AppliedAmount == 0;
    private static bool CanSplitLedgerRow(LedgerRow row) => CanEditLedgerRow(row) && CanEditLedgerBook(row) &&
        row.BookAmount != 0;

    private void EditLedgerRow(JsonElement request, bool split)
    {
        var index = request.GetProperty("index").GetInt32();
        var expected = request.GetProperty("version").GetString();
        using (LockLedger())
        {
            var (items, version) = ReadLedger();
            if (version is null || version != expected)
                throw new InvalidOperationException("台帳が更新されました。「台帳一覧」を開き直してください。");
            if (index < 0 || index >= items.Count || !CanEditLedgerRow(items[index]))
                throw new InvalidOperationException("編集できる台帳明細を選択してください。");

            var original = items[index];
            var parts = request.GetProperty("parts");
            if (!split)
            {
                if (parts.GetArrayLength() != 1) throw new ArgumentException("編集する明細は1行です。");
                var edited = ReadLedgerEditPart(parts[0], original);
                if (!CanEditLedgerBook(original) && edited.BookAmount != original.BookAmount)
                    throw new ArgumentException("入金情報がある明細の帳簿額は変更できません。");
                items[index] = edited;
            }
            else
            {
                if (!CanSplitLedgerRow(original))
                    throw new InvalidOperationException("分割できるのは売上明細のひも付けがない未消込明細です。");
                var replacements = parts.EnumerateArray().Select(part => ReadLedgerEditPart(part, original)).ToArray();
                ValidateLedgerSplit(original, replacements);
                items.RemoveAt(index);
                items.InsertRange(index, replacements);
            }

            WriteLedger(items, version);
            var (saved, savedVersion) = ReadLedger();
            ShowLedger(saved, split ? "明細を分割しました。" : "明細を更新しました。", false, savedVersion);
        }
    }

    private static void ValidateLedgerSplit(LedgerRow original, LedgerRow[] parts)
    {
        if (parts.Length < 2 || parts.All(row => row.Invoice == "インボイス不明"))
            throw new ArgumentException("判明したインボイスを含めて2行以上指定してください。");
        if (parts.Count(row => row.Invoice == "インボイス不明") > 1)
            throw new ArgumentException("インボイス不明の残りは1行にまとめてください。");
        if (parts.Any(row => row.BookAmount == 0 || Math.Sign(row.BookAmount) != Math.Sign(original.BookAmount)) ||
            parts.Sum(row => row.BookAmount) != original.BookAmount)
            throw new ArgumentException("分割後の帳簿額は元の金額と同じ符号で、合計を元の帳簿額と一致させてください。");
        ValidateAllocation(original.Dollars, parts.Select(row => row.Dollars), "外貨額");
        ValidateAllocation(original.Freight, parts.Select(row => row.Freight), "運賃");
    }

    private static void ValidateAllocation(decimal? original, IEnumerable<decimal?> amounts, string label)
    {
        if (original is not { } total) return;
        if (amounts.Sum() != total || amounts.Any(amount =>
            amount.GetValueOrDefault() != 0 && Math.Sign(amount.GetValueOrDefault()) != Math.Sign(total)))
            throw new ArgumentException($"分割後の{label}は元の金額の範囲で配分し、合計を一致させてください。");
    }

    private static LedgerRow ReadLedgerEditPart(JsonElement request, LedgerRow original)
    {
        string Text(string key) => request.GetProperty(key).GetString()?.Trim() ?? "";
        decimal? Amount(string key, string label)
        {
            var value = Text(key);
            if (value.Length == 0) return null;
            if (decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out var number)) return number;
            throw new ArgumentException($"{label}を数値で入力してください。");
        }

        var customer = original.Customer;
        if (original.Code == "QG" && request.TryGetProperty("customer", out var name))
        {
            customer = name.GetString()?.Trim() ?? "";
            if (customer.Length is < 1 or > 120)
                throw new ArgumentException("QGの客先名を120文字以内で入力してください。");
        }

        var invoice = Text("invoice");
        var shipment = Text("shipment");
        return original with
        {
            Customer = customer,
            Invoice = invoice.Length == 0 ? "インボイス不明" : invoice,
            ShipmentDate = shipment.Length == 0 ? null : ParseSearchDate(request, "shipment"),
            BookAmount = Amount("book", "帳簿額") ?? throw new ArgumentException("帳簿額を入力してください。"),
            Dollars = Amount("dollars", "外貨"),
            Freight = Amount("freight", "運賃"),
            Notes = Text("notes")
        };
    }
}
