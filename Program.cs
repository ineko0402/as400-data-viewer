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

internal sealed class Viewer : Form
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
            switch (request.GetProperty("action").GetString())
            {
                case "search":
                    rows = [];
                    var qn = request.GetProperty("qn").GetString()?.Trim() ?? "";
                    var customer = request.GetProperty("customer").GetString()?.Trim() ?? "";
                    if (qn.Length == 0 && customer.Length == 0)
                        throw new ArgumentException("QNか客先コードを入力してください。");
                    if (customer.Length != 0 && customer.Length != 2)
                        throw new ArgumentException("客先コードは仕様番号の先頭2文字です。");
                    rows = await Task.Run(() => Search(qn, customer));
                    bool truncated = rows.Count > Limit;
                    if (truncated) rows.RemoveAt(Limit);
                    Send(new { headers = Columns.Select(c => c.Label), rows, truncated });
                    break;
                case "csv":
                    if (rows.Count > 0) SaveCsv();
                    Send(new { done = true });
                    break;
                case "pdf":
                    if (rows.Count > 0)
                    {
                        using var dialog = new SaveFileDialog { Filter = "PDF|*.pdf", FileName = "受注残.pdf" };
                        if (dialog.ShowDialog(this) == DialogResult.OK &&
                            !await web.CoreWebView2.PrintToPdfAsync(dialog.FileName))
                            throw new IOException("PDFを保存できませんでした。");
                    }
                    Send(new { done = true });
                    break;
            }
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

    private void Send(object message) =>
        web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(message));

    private static List<string[]> Search(string qn, string customer)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "appsettings.Local.json");
        if (!File.Exists(path))
            throw new InvalidOperationException("appsettings.Local.json にODBCと列の設定を入力してください。");

        var settings = JsonSerializer.Deserialize<DatabaseSettings>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("接続設定が空です。");
        if (string.IsNullOrWhiteSpace(settings.Dsn))
            throw new InvalidOperationException("ODBCデータソース名を指定してください。");

        var table = SqlIdentifier(settings.Schema) + "." + SqlIdentifier(settings.Table);
        var columns = settings.Columns ?? new Dictionary<string, string>();

        string Column(string key) => columns.TryGetValue(key, out var value)
            ? SqlIdentifier(value)
            : throw new InvalidOperationException($"列の設定がありません ({key})。");

        var qnField = Column("Qn");
        var specification = Column("Specification");
        var customerField = $"SUBSTR({specification}, 1, 2)";
        var fields = Columns.Select(c => c.Field.Length == 0 ? customerField : Column(c.Field)).ToArray();
        var connectionString = new OdbcConnectionStringBuilder { Dsn = settings.Dsn };
        using var connection = new OdbcConnection(connectionString.ConnectionString);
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

    private sealed record DatabaseSettings(string? Dsn, string? Schema, string? Table,
        Dictionary<string, string>? Columns);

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

    private void SaveCsv()
    {
        using var dialog = new SaveFileDialog { Filter = "CSV|*.csv", FileName = "受注残.csv" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        using var writer = new StreamWriter(dialog.FileName, false, new UTF8Encoding(true));
        writer.WriteLine(string.Join(",", Columns.Select(c => CsvCell(c.Label))));
        foreach (var row in rows) writer.WriteLine(string.Join(",", row.Select(CsvCell)));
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
