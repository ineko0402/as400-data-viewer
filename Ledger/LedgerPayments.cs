using System.Globalization;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static bool CanSettle(LedgerRow row) => !NeedsProductDollars(row) && !row.Advance && row.PendingDeduction is null && row.PaymentDate is null &&
        row.AppliedAmount == 0 && row.Balance != 0 && row.Invoice is not ("" or "インボイス不明");

    private void SettleLedger(JsonElement request, bool preview = false)
    {
        var date = ParseSearchDate(request, "date");
        var expected = request.GetProperty("version").GetString();
        var selected = request.GetProperty("indexes").EnumerateArray().Select(item => item.GetInt32()).ToArray();
        if (selected.Length == 0 || selected.Length != selected.Distinct().Count())
            throw new ArgumentException("消し込む行を選択してください。");

        using (LockLedger())
        {
            var (items, version) = ReadLedger();
            if (version is null || expected != version)
                throw new InvalidOperationException("台帳が更新されました。未入金台帳を開き直してください。");
            if (selected.Any(index => index < 0 || index >= items.Count || !CanSettle(items[index])))
                throw new InvalidOperationException("消し込めるのは入金未登録のインボイス行です。");
            var candidates = selected.Select(index => items[index]).ToArray();
            var key = LedgerMonthlyReport.CustomerKey(candidates[0]);
            if (candidates.Any(row => LedgerMonthlyReport.CustomerKey(row) != key))
                throw new InvalidOperationException("同じ得意先の行を選択してください。");
            if (candidates.Any(row => row.SalesDate > date))
                throw new InvalidOperationException("入金日は選択行の売上日以降を指定してください。");

            var allocations = ReadLedgerAllocations(request, selected, candidates);
            var cash = candidates.Select((row, i) => CashPortion(row, allocations[i])).ToArray();
            if (cash.Sum(row => row.Balance) <= 0)
                throw new InvalidOperationException("今回消し込む円額の合計は0円より大きい必要があります。");
            var voucher = CalculateLedgerVoucher(request, cash);
            if (preview)
            {
                Send(new { ledgerVoucherPreview = voucher, voucherPreview = true });
                return;
            }

            var receiptId = Guid.NewGuid();
            for (var i = 0; i < selected.Length; i++)
            {
                var index = selected[i];
                var row = candidates[i];
                var paid = cash[i];
                if (allocations[i] is { } allocation)
                {
                    var splitId = row.SplitId ?? Guid.NewGuid();
                    items.Add(row with { SplitId = splitId, BookAmount = allocation.Yen, Dollars = allocation.Usd,
                        PendingDeduction = allocation.Pending ? receiptId : null,
                        DeductionReason = allocation.Reason, DeductionInvoice = allocation.OriginalInvoice });
                    paid = paid with { SplitId = splitId, Sales = null, Freight = null,
                        FreightRate = null, FreightDollars = null };
                }

                items[index] = paid with { AppliedAmount = paid.BookAmount, PaymentDate = date, ReceiptId = receiptId,
                    Voucher = i == 0 ? voucher : null };
            }
            WriteLedger(items, version);
            var (saved, savedVersion) = ReadLedger();
            var months = cash.GroupBy(row => row.SalesDate.ToString("yyyy-MM", CultureInfo.InvariantCulture))
                .OrderBy(group => group.Key)
                .Select(group => new[] { group.Key, group.Sum(row => row.Balance).ToString("N0", CultureInfo.InvariantCulture) })
                .ToArray();
            ShowLedger(saved, $"{date:yyyy-MM-dd} の入金として{selected.Length:N0}行を消し込みました。",
                false, savedVersion, months);
        }
    }

    private static object[] LedgerReceipts(IReadOnlyList<LedgerRow> items)
    {
        var oldestMonth = DateTime.Today.AddMonths(-4).ToString("yyyy-MM", CultureInfo.InvariantCulture);
        return items.Where(row => !row.Advance && row.DeductionMatch is null && row.PaymentDate.HasValue && row.AppliedAmount != 0)
            .GroupBy(row => (ID: row.ReceiptId ?? row.ImportedReceiptId, IsImportedGroup: row.ImportedReceiptId.HasValue,
                row.PaymentDate, Customer: LedgerMonthlyReport.CustomerKey(row),
                ImportedInvoice: row.ReceiptId is null && row.ImportedReceiptId is null ? row.Invoice : ""))
            .OrderByDescending(group => group.Key.PaymentDate)
            .ThenBy(group => LedgerMonthlyReport.CodeSortKey(group.Key.Customer.Code), StringComparer.Ordinal)
            .Select(group =>
            {
                var amount = group.Sum(row => row.AppliedAmount);
                decimal? dollars = group.All(row => row.Balance == 0 && row.Dollars.HasValue)
                    ? group.Sum(row => row.Dollars!.Value) : null;
                return (object)new
                {
                    id = group.Key.ID,
                    importedGroup = group.Key.IsImportedGroup,
                    deductions = items.Select((row, index) => (row, index))
                        .Where(entry => group.Key.ID.HasValue && entry.row.PendingDeduction == group.Key.ID)
                        .Select(entry => new { entry.index, invoice = entry.row.Invoice, yen = entry.row.BookAmount,
                            usd = entry.row.Dollars, matched = entry.row.DeductionMatch.HasValue,
                            reason = entry.row.DeductionReason, originalInvoice = entry.row.DeductionInvoice,
                            credit = entry.row.DeductionMatch.HasValue ? items
                                .Where(row => row.DeductionMatch == entry.row.DeductionMatch && row.BookAmount < 0)
                                .Select(row => new { invoice = row.Invoice, date = row.SalesDate, yen = row.BookAmount })
                                .FirstOrDefault() : null }),
                    voucher = group.Select(row => row.Voucher).FirstOrDefault(value => value is not null),
                    date = group.Key.PaymentDate!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    code = group.Key.Customer.Code,
                    customer = group.First().Customer,
                    invoices = string.Join("、", group.Select(row => row.Invoice).Where(invoice => invoice.Length > 0).Distinct().Order()),
                    salesMonths = ReceiptSalesMonths(group, null),
                    displayMonths = ReceiptSalesMonths(group, oldestMonth),
                    amountValue = amount,
                    usdValue = dollars,
                    amount = amount.ToString("N0", CultureInfo.InvariantCulture),
                    usd = dollars?.ToString("N2", CultureInfo.InvariantCulture),
                    rate = dollars is null or 0 ? null : (amount / dollars.Value).ToString("N2", CultureInfo.InvariantCulture)
                };
            }).ToArray();
    }

    private static object[] ReceiptSalesMonths(IEnumerable<LedgerRow> rows, string? oldestMonth)
    {
        return rows.GroupBy(row =>
            {
                var month = row.SalesDate.ToString("yyyy-MM", CultureInfo.InvariantCulture);
                return oldestMonth is not null && string.CompareOrdinal(month, oldestMonth) <= 0
                    ? oldestMonth + "以前" : month;
            })
            .OrderBy(month => month.Key, oldestMonth is null ? StringComparer.Ordinal :
                Comparer<string>.Create((left, right) => string.CompareOrdinal(right, left)))
            .Select(month =>
            {
                var amount = month.Sum(row => row.AppliedAmount);
                decimal? dollars = month.All(row => row.Balance == 0 && row.Dollars.HasValue)
                    ? month.Sum(row => row.Dollars!.Value) : null;
                return (object)new
                {
                    month = month.Key,
                    amount = amount.ToString("N0", CultureInfo.InvariantCulture),
                    usd = dollars?.ToString("N2", CultureInfo.InvariantCulture),
                    rate = dollars is null or 0 ? null : (amount / dollars.Value)
                        .ToString(oldestMonth is null ? "N0" : "N2", CultureInfo.InvariantCulture)
                };
            }).ToArray();
    }

    private static bool CanGroupImportedReceipt(LedgerRow row) => row.ReceiptId is null &&
        row.ImportedReceiptId is null && !row.Advance && row.PaymentDate.HasValue && row.AppliedAmount != 0;

    private void ChangeImportedReceiptGroup(JsonElement request, bool undo)
    {
        using var writeLock = LockLedger();
        var (items, version) = ReadLedger();
        if (version is null || request.GetProperty("version").GetString() != version)
            throw new InvalidOperationException("台帳が更新されました。未入金台帳を開き直してください。");

        string message;
        if (undo)
        {
            var id = request.GetProperty("id").GetGuid();
            if (!items.Any(row => row.ImportedReceiptId == id))
                throw new InvalidOperationException("解除する取込分を選び直してください。");
            items = items.Select(row => row.ImportedReceiptId == id ? row with { ImportedReceiptId = null } : row).ToList();
            message = "取込分のまとめを解除しました。";
        }
        else
        {
            var indexes = request.GetProperty("indexes").EnumerateArray().Select(item => item.GetInt32()).Distinct().ToArray();
            if (indexes.Length == 0 || indexes.Any(index => index < 0 || index >= items.Count || !CanGroupImportedReceipt(items[index])))
                throw new InvalidOperationException("取込分の明細を選び直してください。");
            var first = items[indexes[0]];
            var customer = LedgerMonthlyReport.CustomerKey(first);
            if (indexes.Any(index => items[index].PaymentDate != first.PaymentDate ||
                LedgerMonthlyReport.CustomerKey(items[index]) != customer))
                throw new InvalidOperationException("同じ入金日・得意先の明細を選んでください。");

            var id = Guid.NewGuid();
            foreach (var index in indexes) items[index] = items[index] with { ImportedReceiptId = id };
            message = $"{indexes.Length:N0}行を同じ入金としてまとめました。";
        }

        WriteLedger(items, version);
        var (saved, savedVersion) = ReadLedger();
        ShowLedger(saved, message, false, savedVersion);
    }

    private void UndoLedgerReceipt(JsonElement request)
    {
        var id = request.GetProperty("id").GetGuid();
        var expected = request.GetProperty("version").GetString();
        using var writeLock = LockLedger();
        var (items, version) = ReadLedger();
        if (version is null || version != expected)
            throw new InvalidOperationException("台帳が更新されました。未入金台帳を開き直してください。");

        var group = items.Where(row => row.ReceiptId == id).ToArray();
        if (group.Length == 0 || group.Any(row => row.Advance || row.PaymentDate is null || row.Balance != 0))
            throw new InvalidOperationException("取り消しできる消込を選び直してください。");
        if (items.Any(row => row.PendingDeduction == id && row.DeductionMatch.HasValue))
            throw new InvalidOperationException("売り下げの照合を取り消してから消込を取り消してください。");

        var restored = items.Where(row => row.ReceiptId != id && row.PendingDeduction != id).ToList();
        foreach (var paid in group)
        {
            var remainder = items.FirstOrDefault(row => row.PendingDeduction == id && row.SplitId == paid.SplitId);
            var undone = paid with { AppliedAmount = 0, PaymentDate = null, ReceiptId = null, Voucher = null };
            if (remainder is not null)
                undone = MergeLedgerPortions(remainder, undone) with { PendingDeduction = null, DeductionReason = null, DeductionInvoice = null };
            var openIndex = undone.SplitId.HasValue ? restored.FindIndex(row => row.SplitId == undone.SplitId &&
                row.PaymentDate is null && row.PendingDeduction is null) : -1;
            if (openIndex < 0) restored.Add(undone);
            else restored[openIndex] = MergeLedgerPortions(restored[openIndex], undone);
        }
        var activeSplits = restored.Where(row => row.SplitId.HasValue)
            .GroupBy(row => row.SplitId).Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        restored = restored.Select(row => row.SplitId.HasValue && !activeSplits.Contains(row.SplitId)
            ? row with { SplitId = null } : row).ToList();
        WriteLedger(restored, version);
        var (saved, savedVersion) = ReadLedger();
        ShowLedger(saved, $"消込を取り消し、{group.Length:N0}行を未入金に戻しました。", false, savedVersion);
    }

    private void ShowLedgerReport(JsonElement request)
    {
        var month = ParseSearchDate(request, "month");
        var (items, _) = ReadLedger();
        var report = LedgerMonthlyReport.Build(items, month);
        rows = report.Rows;
        exportHeaders = report.Headers;
        exportName = $"得意先別未入金残_{month:yyyy-MM}";
        a4LandscapeReport = true;
        Send(new { rows, headers = exportHeaders, report = true, cutoff = LedgerMonthlyReport.Cutoff(month).ToString("yyyy/MM/dd", CultureInfo.InvariantCulture) });
    }
}
