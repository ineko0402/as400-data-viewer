using System.Text.Json;

internal sealed partial class Viewer
{
    private sealed record LedgerAllocation(decimal Yen, decimal? Usd, bool Pending, string? Reason, string? OriginalInvoice);

    private static LedgerAllocation?[] ReadLedgerAllocations(JsonElement request, int[] selected, LedgerRow[] candidates)
    {
        var results = new LedgerAllocation?[selected.Length];
        if (!request.TryGetProperty("allocations", out var allocations)) return results;
        foreach (var entry in allocations.EnumerateArray())
        {
            var position = Array.IndexOf(selected, entry.GetProperty("index").GetInt32());
            if (position < 0 || results[position] is not null)
                throw new ArgumentException("対象明細を選び直してください。");
            var row = candidates[position];
            var yen = entry.GetProperty("yen").GetDecimal();
            var usdValue = entry.GetProperty("usd");
            decimal? usd = usdValue.ValueKind == JsonValueKind.Null ? null : usdValue.GetDecimal();
            var pending = entry.GetProperty("pending").GetBoolean();
            if (yen <= 0 || yen >= row.BookAmount || yen != decimal.Truncate(yen))
                throw new ArgumentException("残す円額は1円以上、明細の帳簿残未満で入力してください。");
            if (row.Dollars is decimal total
                    ? usd is null || usd < 0 || usd > total || usd != decimal.Round(usd.Value, 2)
                    : usd.HasValue)
                throw new ArgumentException("残す外貨額を確認してください。");
            var reason = pending ? entry.GetProperty("reason").GetString()?.Trim() : null;
            var originalInvoice = pending ? entry.GetProperty("originalInvoice").GetString()?.Trim() : null;
            if (pending && (string.IsNullOrEmpty(reason) || string.IsNullOrEmpty(originalInvoice)))
                throw new ArgumentException("控除理由と元インボイス番号を入力してください。");
            results[position] = new(yen, usd, pending, reason, originalInvoice);
        }
        return results;
    }

    private static LedgerRow CashPortion(LedgerRow row, LedgerAllocation? allocation) => allocation is null
        ? row : row with { BookAmount = row.BookAmount - allocation.Yen, Dollars = row.Dollars - allocation.Usd };

    private static LedgerRow MergeLedgerPortions(LedgerRow target, LedgerRow other) => target with
    {
        BookAmount = target.BookAmount + other.BookAmount,
        Dollars = target.Dollars + other.Dollars,
        Sales = target.Sales ?? other.Sales,
        Freight = target.Freight ?? other.Freight,
        FreightRate = target.FreightRate ?? other.FreightRate,
        FreightDollars = target.FreightDollars ?? other.FreightDollars
    };

    private void ChangeLedgerDeduction(JsonElement request, string action)
    {
        using var writeLock = LockLedger();
        var (items, version) = ReadLedger();
        if (version is null || request.GetProperty("version").GetString() != version)
            throw new InvalidOperationException("台帳が更新されました。未入金台帳を開き直してください。");

        var index = request.GetProperty("index").GetInt32();
        if (index < 0 || index >= items.Count || items[index].PendingDeduction is null || items[index].SplitId is null)
            throw new ArgumentException("売り下げ待ちの明細を選び直してください。");
        var pending = items[index];
        if (action == "ledger-deduction-unmatch")
        {
            if (!pending.DeductionMatch.HasValue) throw new ArgumentException("照合済みの明細を選んでください。");
            items = items.Select(row => row.DeductionMatch == pending.DeductionMatch
                ? row with { DeductionMatch = null, PaymentDate = null, AppliedAmount = 0 } : row).ToList();
        }
        else if (pending.DeductionMatch.HasValue)
        {
            throw new ArgumentException("売り下げの照合を取り消してから変更してください。");
        }
        else if (action == "ledger-deduction-edit")
        {
            var yen = request.GetProperty("yen").GetDecimal();
            var paidIndex = items.FindIndex(row => row.SplitId == pending.SplitId && row.ReceiptId == pending.PendingDeduction);
            if (paidIndex < 0) throw new InvalidOperationException("対応する入金が見つかりません。");
            var paid = items[paidIndex];
            var newBook = paid.BookAmount + pending.BookAmount - yen;
            if (yen <= 0 || yen != decimal.Truncate(yen) || newBook <= 0)
                throw new ArgumentException("控除額は1円以上、入金と控除の合計未満で入力してください。");
            var voucherIndex = items.FindIndex(row => row.ReceiptId == paid.ReceiptId && row.Voucher is not null);
            items[index] = pending with { BookAmount = yen };
            items[paidIndex] = paid with { BookAmount = newBook, AppliedAmount = newBook };
            if (voucherIndex >= 0)
            {
                var voucher = items[voucherIndex].Voucher!;
                var book = voucher.Book + newBook - paid.BookAmount;
                var deposit = voucher.Mode == "usd" ? book - voucher.Discount : voucher.Deposit;
                if (deposit <= 0) throw new ArgumentException("変更後の預金額が0円以下になります。");
                var difference = deposit + voucher.Discount - book;
                items[voucherIndex] = items[voucherIndex] with { Voucher = voucher with
                {
                    Book = book, Deposit = deposit, ExchangeGain = Math.Max(difference, 0), ExchangeLoss = Math.Max(-difference, 0)
                } };
            }
        }
        else
        {
            var creditIndex = request.GetProperty("credit").GetInt32();
            if (creditIndex < 0 || creditIndex >= items.Count)
                throw new ArgumentException("売り下げ明細を選び直してください。");
            var credit = items[creditIndex];
            if (credit.BookAmount >= 0 || credit.Advance || credit.PaymentDate is not null || credit.AppliedAmount != 0 ||
                LedgerMonthlyReport.CustomerKey(credit) != LedgerMonthlyReport.CustomerKey(pending))
                throw new ArgumentException("同じ得意先の未消込のマイナス明細を指定してください。");
            if (pending.BookAmount != -credit.BookAmount)
                throw new ArgumentException($"円額に {pending.BookAmount + credit.BookAmount:N0} 円の差があります。金額を確認してください。");
            var paid = items.First(row => row.ReceiptId == pending.PendingDeduction && row.SplitId == pending.SplitId);
            var date = credit.SalesDate > paid.PaymentDate ? credit.SalesDate : paid.PaymentDate!.Value;
            items[index] = pending with { DeductionMatch = pending.SplitId, AppliedAmount = pending.BookAmount, PaymentDate = date };
            items[creditIndex] = credit with { DeductionMatch = pending.SplitId, AppliedAmount = credit.BookAmount, PaymentDate = date };
        }

        WriteLedger(items, version);
        var (saved, savedVersion) = ReadLedger();
        ShowLedger(saved, "控除の内容を更新しました。", false, savedVersion);
    }
}
