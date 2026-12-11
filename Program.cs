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

    private sealed record SignIn(string UserId, string Password);

    private static bool IsAuthenticationError(OdbcException exception) =>
        exception.Errors.Cast<OdbcError>().Any(error => error.SQLState == "28000");

    public Viewer()
    {
        Text = "AS400 受注残検索";
        Width = 1200;
        Height = 750;
        Controls.Add(web);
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
        try
        {
            using var message = JsonDocument.Parse(e.WebMessageAsJson);
            var request = message.RootElement;
            var action = request.GetProperty("action").GetString();
            if (action is not ("csv" or "pdf" or "ledger-excel")) a4LandscapeReport = false;
            switch (action)
            {
                case "search":
                    rows = [];
                    var qn = request.GetProperty("qn").GetString()?.Trim() ?? "";
                    var customer = request.GetProperty("customer").GetString()?.Trim() ?? "";
                    if (qn.Length == 0 && customer.Length == 0)
                        throw new ArgumentException("QNか客先コードを入力してください。");
                    if (customer.Length != 0 && customer.Length != 2)
                        throw new ArgumentException("客先コードは仕様番号の先頭2文字です。");
                    var result = await WithSignInAsync(credentials => Search(qn, customer, credentials));
                    if (result is null)
                    {
                        Send(new { error = "サインオンをキャンセルしました。" });
                        break;
                    }

                    rows = result;
                    exportName = "受注残";
                    exportHeaders = Columns.Select(c => c.Label).ToArray();
                    bool truncated = rows.Count > Limit;
                    if (truncated) rows.RemoveAt(Limit);
                    Send(new { headers = exportHeaders, rows, truncated });
                    break;
                case "receivables":
                    rows = [];
                    await ShowReceivablesAsync(request);
                    break;
                case "invoice-register":
                    RegisterInvoice(request);
                    break;
                case "ledger-excel":
                    SaveLedgerWorkbook(request);
                    break;
                case "ledger-report":
                    ShowLedgerReport(request);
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
        var previous = signIn;
        try
        {
            return await Task.Run(() => search(previous));
        }
        catch (OdbcException ex) when (IsAuthenticationError(ex))
        {
            signIn = null;
        }

        if (IsDisposed || Disposing) return null;
        var entered = PromptForSignIn(previous?.UserId);
        if (entered is null) return null;

        var result = await Task.Run(() => search(entered));
        signIn = entered;
        return result;
    }

    private SignIn? PromptForSignIn(string? previousUserId)
    {
        using var dialog = new Form
        {
            Text = "AS400 サインオン",
            ClientSize = new Size(380, 190),
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            AutoScaleMode = AutoScaleMode.Font,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false
        };
        using var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 1, RowCount = 6
        };
        using var userId = new TextBox { Text = previousUserId ?? "", Dock = DockStyle.Top };
        using var password = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Top };
        using var retry = new Button { Text = "接続して検索", AutoSize = true, DialogResult = DialogResult.OK };
        using var cancel = new Button { Text = "キャンセル", AutoSize = true, DialogResult = DialogResult.Cancel };
        using var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill };
        actions.Controls.AddRange([retry, cancel]);
        layout.Controls.Add(new Label { Text = "IBM iのユーザーIDとパスワードを入力してください。", AutoSize = true });
        layout.Controls.Add(new Label { Text = "ユーザーID", AutoSize = true });
        layout.Controls.Add(userId);
        layout.Controls.Add(new Label { Text = "パスワード", AutoSize = true });
        layout.Controls.Add(password);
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
            ? new SignIn(userId.Text.Trim(), password.Text)
            : null;
        password.Clear();
        return result;
    }

    private static List<string[]> Search(string qn, string customer, SignIn? signIn)
    {
        var settings = ReadSettings();
        var table = SqlIdentifier(settings.Schema) + "." + SqlIdentifier(settings.Table);
        var columns = settings.Columns ?? new Dictionary<string, string>();

        string Column(string key) => columns.TryGetValue(key, out var value)
            ? SqlIdentifier(value)
            : throw new InvalidOperationException($"列の設定がありません ({key})。");

        var qnField = Column("Qn");
        var specification = Column("Specification");
        var customerField = $"SUBSTR({specification}, 1, 2)";
        var fields = Columns.Select(c => c.Field.Length == 0 ? customerField : Column(c.Field)).ToArray();
        using var connection = CreateConnection(settings.Dsn!, signIn);
        using var command = connection.CreateCommand();
        var filters = new List<string>();
        if (qn.Length > 0)
        {
            filters.Add($"{qnField} = ?");
            command.Parameters.Add("qn", OdbcType.VarChar, qn.Length).Value = qn;
        }
        if (customer.Length > 0)
        {
            filters.Add($"{customerField} = ?");
            command.Parameters.Add("customer", OdbcType.VarChar, 2).Value = customer;
        }
        command.CommandText = $"SELECT {string.Join(", ", fields)} FROM {table} " +
            $"WHERE {string.Join(" AND ", filters)} ORDER BY {qnField}, {specification} FETCH FIRST {Limit + 1} ROWS ONLY";
        command.CommandTimeout = 30;

        connection.Open();
        using var reader = command.ExecuteReader();
        var results = new List<string[]>();
        while (reader.Read())
        {
            var row = new string[Columns.Length];
            for (int index = 0; index < row.Length; index++)
            {
                var value = Convert.ToString(reader.GetValue(index), CultureInfo.InvariantCulture)?.TrimEnd() ?? "";
                row[index] = Columns[index].Field is "OrderDate" or "DeliveryDate" or "ChangedOrderDate" or "ReceivedDate" or "SalesDate" or "ReturnDate"
                    ? FormatBizDate(value) : value;
            }
            results.Add(row);
        }
        return results;
    }

    private static DatabaseSettings ReadSettings()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json");
        if (!File.Exists(path))
            throw new InvalidOperationException("appsettings.Local.json にODBCと列の設定を入力してください。");

        var settings = JsonSerializer.Deserialize<DatabaseSettings>(File.ReadAllText(path))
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
        Dictionary<string, string>? Columns, ReceivableSettings? Receivables);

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
