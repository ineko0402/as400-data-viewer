using System.Data.Odbc;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new Viewer());
    }
}

internal sealed partial class Viewer : Form
{
    private const int Limit = 100;
    private const string PageUrl = "https://viewer.local/index.html";
    private static readonly (string Field, string Label)[] Columns =
    [
        ("Qn", "QN"), ("Specification", "仕様番号"), ("", "客先コード"),
        ("Status", "状態"), ("PurchaseOrder", "注文書№"),
        ("OrderDate", "受注日"), ("DeliveryDate", "納期"),
        ("ChangedOrderDate", "変更受日"), ("ReceivedDate", "受入日付"),
        ("SalesDate", "売上日付"), ("ReturnDate", "変更・返品日付"),
        ("OrderQuantity", "受注数量"), ("RemainingQuantity", "受注残数")
    ];

    private readonly WebView2 web = new() { Dock = DockStyle.Fill };
    private List<string[]> rows = [];
    private bool busy;
    private bool a4LandscapeReport;
    private string[] exportHeaders = [];
    private string exportName = "受注残";
    private SignIn? signIn;
    private string? signInDsn;
    private bool signInFromStore;

    private sealed record SignIn(string UserId, string Password, bool Save = false);

    private static bool IsAuthenticationError(OdbcException exception) =>
        exception.Errors.Cast<OdbcError>().Any(error => error.SQLState == "28000");

    public Viewer()
    {
        Text = "AS400 受注残検索";
        Width = 1200;
        Height = 750;
        Controls.Add(web);
        FormClosed += (_, _) => { ClearFaxDocuments(); ClearInvoiceDispatch(); };
        Shown += async (_, _) =>
        {
            try
            {
                await web.EnsureCoreWebView2Async();
                var core = web.CoreWebView2;
                core.SetVirtualHostNameToFolderMapping("viewer.local",
                    Path.Combine(AppContext.BaseDirectory, "www"), CoreWebView2HostResourceAccessKind.Deny);
                core.NavigationStarting += (_, e) => e.Cancel = e.Uri != PageUrl;
                core.NewWindowRequested += (_, e) => e.Handled = true;
                core.WebMessageReceived += HandleMessage;
                core.Navigate(PageUrl);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "画面を初期化できませんでした");
            }
        };
    }

    private async void HandleMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (e.Source != PageUrl || busy) return;
        busy = true;
        string? action = null;
        try
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var request = message.RootElement;
            action = request.GetProperty("action").GetString();
            if (action is not ("csv" or "pdf" or "print" or "ledger-excel" or "customer-suggestions" or "supplier-suggestions" or "forget-sign-in" or "supplier-code-save" or "supplier-print-save" or "master-print-layout-save" or "master-columns-load" or "master-columns-save" or "billing-references-refresh" or "customer-profiles" or "customer-profile-save" or "address-book-preview" or "address-book-saved" or "address-book-add-new" or "excel-migration-preview" or "excel-migration-save" or "excel-migration-add-postal" or "address-book-edit" or "address-book-register" or "customer-backup" or "environment-export" or "environment-import" or "envelope-print" or "kana-print" or "envelope-closing-days" or "envelope-candidates" or "invoice-orders" or "fax-pick" or "fax-preview" or "fax-save" or "fax-clear")) a4LandscapeReport = false;
            if (offlineArchiveMode && await TrySearchStartupArchiveAsync(action, request)) return;
            switch (action)
            {
                case "startup-archive-refresh":
                case "archive-reconnect":
                    await InitializeArchivesAsync(action == "archive-reconnect");
                    break;
                case "forget-sign-in":
                    SavedSignIn.Delete(ReadSettings().Dsn!);
                    signIn = null;
                    signInFromStore = false;
                    Send(new { done = true, message = "保存したAS400サインオン情報を削除しました。" });
                    break;
                case "customer-suggestions":
                    await ShowCustomerSuggestionsAsync();
                    break;
                case "supplier-suggestions":
                    await ShowSupplierSuggestionsAsync();
                    break;
                case "search":
                case "order-lookup":
                    rows = [];
                    await ShowOrdersAsync(request, action == "order-lookup");
                    break;
                case "purchase-lookup":
                    rows = [];
                    await ShowPurchaseOrdersAsync(request);
                    break;
                case "environment-export":
                    ExportEnvironment(request);
                    break;
                case "environment-import":
                    ImportEnvironment(request);
                    break;
                case "customer-backup":
                    ExportCustomerDataBackup();
                    break;
                case "address-book-register":
                    RegisterAddressBookDestination(request);
                    break;
                case "address-book-edit":
                    EditAddressBookDestination(request);
                    break;
                case "address-book-saved":
                    ShowSavedAddressBook();
                    break;
                case "address-book-add-new":
                    CommitAddressBook();
                    break;
                case "excel-migration-add-postal":
                    CommitExcelPostalDestinations(request);
                    break;
                case "excel-migration-save":
                    CommitExcelMigration();
                    break;
                case "excel-migration-preview":
                    PreviewExcelMigration();
                    break;
                case "address-book-preview":
                    PreviewAddressBook();
                    break;
                case "billing-references-refresh":
                    await RefreshBillingReferencesAsync();
                    Send(new { billingReferenceCount = customerReferences.Count });
                    break;
                case "customer-profiles":
                    ShowCustomerProfiles();
                    break;
                case "customer-profile-save":
                    SaveCustomerProfile(request);
                    break;
                case "customer-master":
                case "supplier-master":
                    rows = [];
                    await ShowMasterAsync(action == "customer-master");
                    break;
                case "supplier-print-save":
                    SaveSupplierPrintExclusions(request);
                    break;
                case "master-print-layout-save":
                    SaveMasterPrintLayout(request);
                    break;
                case "master-columns-load":
                    await ShowMasterColumnsAsync(request);
                    break;
                case "master-columns-save":
                    await SaveMasterColumnsAsync(request);
                    break;
                case "supplier-production-audit":
                case "supplier-production-refresh":
                    rows = [];
                    await ShowUnregisteredProductionCodesAsync(action == "supplier-production-refresh");
                    break;
                case "supplier-code-save":
                    SaveManufacturingCodes(request);
                    break;
                case "receivable-archive-info":
                    ShowArchiveInfo(ArchiveKind(request));
                    break;
                case "receivable-archive-estimate":
                    await EstimateReceivableArchiveAsync(ArchiveKind(request));
                    break;
                case "receivable-archive-save":
                    await SaveReceivableArchiveAsync(ArchiveKind(request));
                    break;
                case "receivable-archive-search":
                    rows = [];
                    await SearchReceivableArchiveAsync(request);
                    break;
                case "receivables":
                case "invoice-sales-search":
                    rows = [];
                    await ShowReceivablesAsync(request, action == "invoice-sales-search");
                    break;
                case "payables":
                    rows = [];
                    await ShowPayablesAsync(request);
                    break;
                case "invoice-product-save":
                    CompleteProductDollars(request);
                    break;
                case "invoice-customer":
                    ShowInvoiceCustomer(request.GetProperty("code").GetString() ?? "");
                    break;
                case "invoice-register":
                    RegisterInvoice(request);
                    break;
                case "ledger-aging-save":
                    UpdateLedgerPreferences(request, aging: true);
                    break;
                case "ledger-forecast":
                    ShowPaymentForecast();
                    break;
                case "ledger-rules-save":
                    UpdateLedgerPreferences(request, aging: false);
                    break;
                case "ledger-forecast-date":
                    SavePaymentForecastDate(request);
                    break;
                case "ledger-shipment-date":
                    CorrectLedgerShipment(request);
                    break;
                case "ledger-excel":
                    SaveLedgerWorkbook(request);
                    break;
                case "ledger-report":
                    ShowLedgerReport(request);
                    break;
                case "ledger-edit":
                case "ledger-split":
                    EditLedgerRow(request, action == "ledger-split");
                    break;
                case "ledger-import-receipt-group":
                    ChangeImportedReceiptGroup(request, undo: false);
                    break;
                case "ledger-import-receipt-ungroup":
                    ChangeImportedReceiptGroup(request, undo: true);
                    break;
                case "ledger-deduction-edit":
                case "ledger-deduction-match":
                case "ledger-deduction-unmatch":
                    ChangeLedgerDeduction(request, action);
                    break;
                case "ledger-settle-undo":
                    UndoLedgerReceipt(request);
                    break;
                case "ledger-settle-preview":
                    SettleLedger(request, preview: true);
                    break;
                case "ledger-settle":
                    SettleLedger(request);
                    break;
                case "ledger-load":
                    LoadLedger();
                    break;
                case "ledger-preview":
                    PreviewLedger(request.GetProperty("text").GetString() ?? "");
                    break;
                case "ledger-save":
                    SaveLedger();
                    break;
                case "csv":
                    if (rows.Count > 0) SaveCsv(request);
                    Send(new { done = true });
                    break;
                case "pdf":
                    if (rows.Count > 0)
                    {
                        using var dialog = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = exportName + ".pdf" };
                        if (dialog.ShowDialog(this) == DialogResult.OK &&
                            !await web.CoreWebView2.PrintToPdfAsync(dialog.FileName, ReportPrintSettings()))
                            throw new IOException("PDFを保存できませんでした。");
                    }
                    Send(new { done = true });
                    break;
                case "envelope-closing-days":
                    if (customerReferences.Count == 0 || request.TryGetProperty("refresh", out var refresh) && refresh.ValueKind == JsonValueKind.True)
                        await RefreshBillingReferencesAsync();
                    ShowEnvelopeClosingDays();
                    break;
                case "order-delivery-report":
                    await ShowOrderDeliveryReportAsync(request);
                    break;
                case "gold-purchases":
                    await ShowGoldPurchasesAsync(request);
                    break;
                case "gold-mail-accounts":
                    ShowGoldMailAccounts();
                    break;
                case "gold-mail-draft":
                    CreateGoldMailDraft(request);
                    break;
                case "invoice-mail-preview":
                    ShowInvoiceMail(request);
                    break;
                case "invoice-mail-copy":
                    var invoiceMailText = request.GetProperty("text").GetString();
                    if (string.IsNullOrWhiteSpace(invoiceMailText)) throw new ArgumentException("メール本文がありません。");
                    Clipboard.SetText(invoiceMailText);
                    Send(new { invoiceMailCopied = true });
                    break;
                case "gold-copy":
                    var goldText = request.GetProperty("text").GetString();
                    if (string.IsNullOrWhiteSpace(goldText))
                        throw new ArgumentException("報告文がありません。");
                    Clipboard.SetText(goldText);
                    Send(new { goldCopied = true });
                    break;
                case "tax-sales":
                    await ShowTaxSalesAsync(request);
                    break;
                case "tax-sales-export":
                    SaveTaxSalesWorkbook();
                    break;
                case "invoice-orders":
                    await ShowInvoiceOrdersAsync(request);
                    break;
                case "envelope-candidates":
                    await ShowEnvelopeCandidatesAsync(request);
                    break;
                case "invoice-dispatch-signatures":
                    ShowInvoiceSignatures();
                    break;
                case "invoice-dispatch-pick":
                    PickInvoiceScan();
                    break;
                case "invoice-dispatch-preview":
                    PreviewInvoiceDispatch(request);
                    break;
                case "invoice-dispatch-save":
                case "invoice-dispatch-draft":
                    FinishInvoiceDispatch(request, action == "invoice-dispatch-draft");
                    break;
                case "fax-use-scan":
                    UseInvoiceScanForFax();
                    break;
                case "fax-pick":
                    PickFaxInvoice();
                    break;
                case "fax-preview":
                    await PreviewFaxAsync(request);
                    break;
                case "fax-save":
                    SaveFaxPdf();
                    break;
                case "fax-clear":
                    ClearFaxDocuments();
                    break;
                case "ledger-receipts-print":
                    web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                    break;
                case "kana-print":
                    web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                    Send(new { kanaPrint = true });
                    break;
                case "envelope-print":
                    web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                    Send(new { envelopePrint = true });
                    break;
                case "ledger-forecast-print":
                    web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                    Send(new { done = true });
                    break;
                case "print":
                    if (rows.Count > 0)
                        web.CoreWebView2.ShowPrintUI(CoreWebView2PrintDialogKind.Browser);
                    Send(new { done = true });
                    break;
            }
        }
        catch (OdbcException ex) when (IsAuthenticationError(ex))
        {
            Send(new { error = "AS400にサインオンできませんでした。ユーザーIDとパスワードを確認して、もう一度検索してください。" });
        }
        catch (OdbcException ex)
        {
            var states = string.Join(", ", ex.Errors.Cast<OdbcError>()
                .Select(error => error.SQLState).Distinct());
            Send(new { error = $"AS400への接続または検索に失敗しました（ODBC SQLSTATE: {states}）。" });
        }
        catch (OverflowException)
        {
            var operation = action switch
            {
                "master-columns-load" => "マスターの列定義の読み込み",
                "master-columns-save" => "マスターの表示項目の保存",
                "customer-master" => "得意先マスターの表示",
                "supplier-master" => "仕入先マスターの表示",
                "supplier-production-audit" or "supplier-production-refresh" => "未登録の生産コードの集計",
                _ => null
            };
            Send(new { error = operation is null ? "数値が処理できる範囲を超えています。"
                : $"{operation}で、数値が処理できる範囲を超えています。" });
        }
        catch (Exception ex)
        {
            Send(new { error = ex.Message });
        }
        finally
        {
            busy = false;
        }
    }

    private CoreWebView2PrintSettings? ReportPrintSettings()
    {
        if (!a4LandscapeReport) return null;
        var settings = web.CoreWebView2.Environment.CreatePrintSettings();
        settings.PageWidth = 210 / 25.4;
        settings.PageHeight = 297 / 25.4;
        settings.Orientation = CoreWebView2PrintOrientation.Landscape;
        settings.MarginTop = settings.MarginBottom = settings.MarginLeft = settings.MarginRight = 8 / 25.4;
        return settings;
    }

    private void Send(object message) =>
        web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));

    private async Task<T?> WithSignInAsync<T>(Func<SignIn?, T> search) where T : class
    {
        var dsn = ReadSettings().Dsn!;
        ReadSavedSignIn(dsn);
        var previous = signIn;
        var previousWasSaved = signInFromStore;
        try
        {
            return await Task.Run(() => search(previous));
        }
        catch (OdbcException ex) when (IsAuthenticationError(ex))
        {
            signIn = null;
            signInFromStore = false;
        }

        if (IsDisposed || Disposing) return null;
        var entered = PromptForSignIn(previous?.UserId);
        if (entered is null) return null;

        var result = await Task.Run(() => search(entered));
        signIn = entered;
        if (entered.Save || previousWasSaved)
        {
            try
            {
                if (entered.Save)
                {
                    SavedSignIn.Write(dsn, entered.UserId, entered.Password);
                    signInFromStore = true;
                }
                else SavedSignIn.Delete(dsn);
            }
            catch (System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, "接続できましたが、Windowsのサインオン情報を更新できませんでした。",
                    "AS400 サインオン", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        return result;
    }

    private void ReadSavedSignIn(string dsn)
    {
        if (!string.Equals(signInDsn, dsn, StringComparison.OrdinalIgnoreCase))
        {
            signInDsn = dsn;
            signIn = null;
            signInFromStore = false;
            try
            {
                if (SavedSignIn.Read(dsn) is { } saved)
                {
                    signIn = new SignIn(saved.UserId, saved.Password);
                    signInFromStore = true;
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Windowsの保存領域が使えなくても、通常のサインオンは続ける。
            }
        }
    }

    private SignIn? PromptForSignIn(string? previousUserId)
    {
        using var dialog = new Form
        {
            Text = "AS400 サインオン",
            ClientSize = new Size(400, 220),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.Font,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        using var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 7
        };
        using var userId = new TextBox { Text = previousUserId ?? "", Dock = DockStyle.Top };
        using var password = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Top };
        using var save = new CheckBox { Text = "このPCにサインオン情報を保存する", AutoSize = true };
        using var retry = new Button { Text = "接続して検索", AutoSize = true, DialogResult = DialogResult.OK };
        using var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
        using var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange([retry, cancel]);
        layout.Controls.Add(new Label { Text = "IBM iのユーザーIDとパスワードを入力してください。", AutoSize = true });
        layout.Controls.Add(new Label { Text = "ユーザーID", AutoSize = true });
        layout.Controls.Add(userId);
        layout.Controls.Add(new Label { Text = "パスワード", AutoSize = true });
        layout.Controls.Add(password);
        layout.Controls.Add(save);
        layout.Controls.Add(actions);
        dialog.Controls.Add(layout);
        dialog.AcceptButton = retry;
        dialog.CancelButton = cancel;
        dialog.ActiveControl = previousUserId is null ? userId : password;

        void UpdateRetryButton() =>
            retry.Enabled = !string.IsNullOrWhiteSpace(userId.Text) && password.TextLength > 0;

        userId.TextChanged += (_, _) => UpdateRetryButton();
        password.TextChanged += (_, _) => UpdateRetryButton();
        UpdateRetryButton();

        var result = dialog.ShowDialog(this) == DialogResult.OK
            ? new SignIn(userId.Text.Trim(), password.Text, save.Checked)
            : null;
        password.Clear();
        return result;
    }

    private static string LocalSettingsPath => Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json");

    private static DatabaseSettings ReadSettings()
    {
        if (!File.Exists(LocalSettingsPath))
            throw new InvalidOperationException("appsettings.Local.json にODBCと列の設定を入力してください。");

        return ParseSettings(File.ReadAllText(LocalSettingsPath));
    }

    private static DatabaseSettings ParseSettings(string json)
    {
        var settings = JsonSerializer.Deserialize<DatabaseSettings>(json)
            ?? throw new InvalidOperationException("接続設定が空です。");
        if (string.IsNullOrWhiteSpace(settings.Dsn))
            throw new InvalidOperationException("ODBCデータソース名を指定してください。");

        return settings;
    }

    private static OdbcConnection CreateConnection(string dsn, SignIn? signIn)
    {
        var connectionString = new OdbcConnectionStringBuilder { Dsn = dsn };
        if (signIn is not null)
        {
            connectionString["UID"] = signIn.UserId;
            connectionString["PWD"] = signIn.Password;
        }
        return new OdbcConnection(connectionString.ConnectionString);
    }

    private sealed record DatabaseSettings(string? Dsn, string? Schema, string? Table,
        Dictionary<string, string>? Columns, ReceivableSettings? Receivables, MasterSettings? Masters, string? PurchaseOrderTable, string? PayableTable)
    {
        public Dictionary<string, string>? InvoiceGroups { get; init; }
    }

    private static string SqlIdentifier(string? name)
    {
        if (name is null || !System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[A-Z][A-Z0-9_]*\z"))
            throw new InvalidOperationException("スキーマ名、テーブル名、列名は英大文字で始まる英大文字・数字・アンダースコアで指定してください。");
        return name;
    }

    private static string FormatBizDate(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ||
            number < 0 || number > 999999 || decimal.Truncate(number) != number)
            return value;
        if (number == 0) return "";

        int digits = (int)number;
        int year = 2000 + digits % 100;
        int month = digits / 10000;
        int day = digits / 100 % 100;
        // VBAのDateSerialと同じように、月と日の範囲外の値を繰り上げ・繰り下げする。
        return new DateTime(year, 1, 1).AddMonths(month - 1).AddDays(day - 1)
            .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private void SaveCsv(JsonElement request)
    {
        using var dialog = new SaveFileDialog { Filter = "CSV|*.csv", FileName = exportName + ".csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        using var writer = new StreamWriter(dialog.FileName, false, new UTF8Encoding(true));
        writer.WriteLine(string.Join(",", exportHeaders.Select(CsvCell)));
        var exportRows = request.TryGetProperty("indexes", out var indexes)
            ? indexes.EnumerateArray().Select(index => rows[index.GetInt32()])
            : rows;
        foreach (var row in exportRows) writer.WriteLine(string.Join(",", row.Select(CsvCell)));
    }

    private static string CsvCell(string value)
    {
        // Excelでセルの内容が数式として実行されることを防ぐ。
        var significant = value.TrimStart();
        if (significant.Length > 0 && "=+-@＝＋－＠".Contains(significant[0]) &&
            !decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out _))
            value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
