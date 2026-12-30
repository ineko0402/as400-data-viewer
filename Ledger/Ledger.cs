using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

internal sealed partial class Viewer
{
    private static readonly string LedgerDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "As400DataViewer");
    private static readonly string LedgerPath = Path.Combine(LedgerDirectory, "receivables-ledger.json");
    private static readonly string[] LedgerHeaders = ["客先名", "コード", "売上日", "帳簿（円）", "invoice",
        "出荷日", "外貨（USD）", "運賃（円）", "入金日", "消込額（円）", "帳簿残（円）", "備考", "レート", "未入金（円）", "ひも付けたQN"];

    private List<LedgerRow>? pendingLedger;
    private string? pendingVersion;

    private static (List<LedgerRow> Rows, string? Version) ReadLedger()
    {
        if (!File.Exists(LedgerPath)) return ([], null);
        var bytes = File.ReadAllBytes(LedgerPath);
        return (JsonSerializer.Deserialize<List<LedgerRow>>(bytes)
            ?? throw new IOException("保存済みの未入金台帳を読み込めませんでした。"),
            Convert.ToHexString(SHA256.HashData(bytes)));
    }

    private void LoadLedger()
    {
        pendingLedger = null;
        var (items, version) = ReadLedger();
        ShowLedger(items, "保存済み", false, version);
    }

    private void PreviewLedger(string text)
    {
        pendingLedger = null;
        var items = LedgerImport.Parse(text);
        var (saved, version) = ReadLedger();
        pendingLedger = items;
        pendingVersion = version;
        var label = saved.Count == 0 ? "保存前のプレビュー"
            : $"保存前のプレビュー（保存すると現行の{saved.Count:N0}行を置き換えます）";
        ShowLedger(items, label, true);
    }

    private void SaveLedger()
    {
        if (pendingLedger is not { } items)
            throw new InvalidOperationException("保存する前に取り込み内容を確認してください。");

        if (pendingVersion is not null &&
            MessageBox.Show(this, "保存済みの未入金台帳をプレビューの内容で置き換えますか？",
                "未入金台帳を保存", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
        {
            ShowLedger(items, "保存をキャンセルしました。プレビューを表示しています。", true);
            return;
        }

        using (LockLedger())
        {
            var (saved, version) = ReadLedger();
            if (version != pendingVersion)
                throw new IOException("別の画面で台帳が更新されました。もう一度プレビューしてください。");
            if (saved.Any(row => row.Sales is { Length: > 0 } || row.ReceiptId.HasValue || row.ImportedReceiptId.HasValue))
                throw new InvalidOperationException("ひも付けや消込を登録済みのため、Excelから台帳全体を上書きできません。");
            WriteLedger(items, version);
        }

        pendingLedger = null;
        var (committed, versionAfterSave) = ReadLedger();
        ShowLedger(committed, "保存しました", false, versionAfterSave);
    }

    private static FileStream LockLedger()
    {
        Directory.CreateDirectory(LedgerDirectory);
        return new FileStream(Path.Combine(LedgerDirectory, "ledger.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
    }

    private static void WriteLedger(List<LedgerRow> items, string? version)
    {
        var temp = Path.Combine(LedgerDirectory, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var stream = File.Create(temp))
            {
                JsonSerializer.Serialize(stream, items);
                stream.Flush(flushToDisk: true);
            }

            if (version is null) File.Move(temp, LedgerPath);
            else File.Replace(temp, LedgerPath, LedgerPath + ".bak");
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private void ShowLedger(List<LedgerRow> items, string message, bool preview, string? version = null, string[][]? receiptMonths = null)
    {
        static string Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
        static string Date(DateOnly? value) => value?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";
        var aging = ReadLedgerPreferences().Aging;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var shipmentConflicts = items.Select((row, index) => (row, index))
            .Where(item => !IsUnknownInvoice(item.row))
            .GroupBy(item => (LedgerMonthlyReport.CustomerKey(item.row), Invoice: item.row.Invoice.Trim().TrimStart('#').ToUpperInvariant()))
            .Where(group => group.Select(item => item.row.ShipmentDate).Distinct().Skip(1).Any())
            .SelectMany(group => group.Select(item => item.index)).ToHashSet();
        var details = items.Select(row => new[]
        {
            row.Customer, row.Code, Date(row.SalesDate), Number(row.BookAmount), row.Invoice,
            Date(row.ShipmentDate), Number(row.Dollars), Number(row.Freight),
            row.Advance ? "仮受金" : Date(row.PaymentDate), Number(row.AppliedAmount),
            Number(row.Balance), row.PendingDeduction.HasValue
                ? string.Join(" ／ ", new[] { row.DeductionMatch.HasValue ? "売り下げ照合済み" : "売り下げ待ち", row.Notes }.Where(note => note.Length > 0))
                : row.SplitId.HasValue && row.PaymentDate is null
                    ? string.Join(" ／ ", new[] { "回収待ち", row.Notes }.Where(note => note.Length > 0))
                    : row.Notes, Number(row.Rate), Number(row.Outstanding),
            string.Join("、", (row.Sales ?? []).Select(sale => sale.Qn))
        }).ToList();
        rows = preview ? [] : details;
        exportName = "未入金台帳";
        exportHeaders = LedgerHeaders;
        Send(new
        {
            headers = LedgerHeaders, rows = details, ledger = true, preview, message,
            aging, agingLevels = items.Select(row => row.Outstanding > 0 ? aging.Level(row.ShipmentDate, today) : 0),
            shipmentConflicts = items.Select((_, index) => shipmentConflicts.Contains(index)),
            version, receiptMonths, receipts = preview ? [] : LedgerReceipts(items), selectable = items.Select(CanSettle),
            pendingProducts = items.Select(row => NeedsProductDollars(row) ? new {
                freight = Number(row.FreightDollars),
                lines = row.Sales!.Select(sale => new { qn = sale.Qn, order = sale.OrderNumber,
                    date = Date(sale.SalesDate), book = Number(sale.BookAmount), dollars = Number(sale.Dollars) })
            } : null),
            groupableImports = items.Select(CanGroupImportedReceipt), editable = items.Select(CanEditLedgerRow), editableBook = items.Select(CanEditLedgerBook),
            splittable = items.Select(CanSplitLedgerRow), total = items.Sum(row => row.Outstanding).ToString("N0", CultureInfo.InvariantCulture)
        });
    }
}
