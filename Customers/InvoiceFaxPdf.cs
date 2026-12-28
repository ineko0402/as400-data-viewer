using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

internal sealed partial class Viewer
{
    private byte[]? faxSource;
    private string? faxSourcePath;
    private byte[]? faxPreview;
    private string? faxPreviewDirectory;

    private void PickFaxInvoice()
    {
        using var dialog = new OpenFileDialog { Filter = "請求書PDF (*.pdf)|*.pdf", Title = "スキャンした請求書を選択" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { fax = true, cancelled = true });
            return;
        }

        var source = File.ReadAllBytes(dialog.FileName);
        using var stream = new MemoryStream(source, writable: false);
        using var pdf = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        if (pdf.PageCount == 0) throw new InvalidDataException("請求書PDFにページがありません。");
        faxSource = source;
        faxSourcePath = dialog.FileName;
        faxPreview = null;
        Send(new { fax = true, file = Path.GetFileName(dialog.FileName), pageCount = pdf.PageCount });
    }

    internal static int[] FaxPageNumbers(string specification, int pageCount)
    {
        var pages = new List<int>();
        var usedPages = new HashSet<int>();
        int Page(string text)
        {
            if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int page) || page < 1 || page > pageCount)
                throw new ArgumentException($"原稿のページを1～{pageCount}の範囲で指定してください。");
            return page;
        }
        foreach (var part in specification.Split(','))
        {
            var range = part.Split('-');
            if (range.Length > 2) throw new ArgumentException("ページ指定を確認してください。例 1-3,5");
            int first = Page(range[0]);
            int last = range.Length == 1 ? first : Page(range[1]);
            if (last < first) throw new ArgumentException("範囲の終了ページは開始ページ以降にしてください。");
            for (int page = first; page <= last; page++)
            {
                if (!usedPages.Add(page)) throw new ArgumentException("同じページが複数指定されています。");
                pages.Add(page);
            }
        }
        return pages.ToArray();
    }

    internal static async Task<byte[]> ComposeFaxPageAsync(Stream coverStream, byte[] invoiceBytes, int pageNumber,
        int trimTop, int trimRight, int trimBottom, int trimLeft, double coverHeightMm = 105)
    {
        if (new[] { trimTop, trimRight, trimBottom, trimLeft }.Any(value => value is < 0 or > 99) ||
            trimLeft + trimRight >= 100 || trimTop + trimBottom >= 100)
            throw new ArgumentException("切り取り後に原稿が残るよう、上下左右の割合を確認してください。");

        // WebView2's print stream does not necessarily support seeking.
        using var coverBuffer = new MemoryStream();
        if (coverStream.CanSeek) coverStream.Position = 0;
        await coverStream.CopyToAsync(coverBuffer);
        coverBuffer.Position = 0;
        using var invoiceStream = new MemoryStream(invoiceBytes, writable: false);
        using var cover = XPdfForm.FromStream(coverBuffer);
        using var invoice = XPdfForm.FromStream(invoiceStream);
        if (cover.PageCount != 1)
            throw new InvalidOperationException("送付状が指定の範囲に収まりません。「上下半分」を選ぶか、文面を短くしてください。");
        if (pageNumber < 1 || pageNumber > invoice.PageCount)
            throw new ArgumentException("有効な原稿ページを1ページ指定してください。");
        invoice.PageNumber = pageNumber;
        using var output = new PdfDocument();
        output.Info.Title = "FAX送付状・請求書";
        var page = output.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        var coverHeight = XUnit.FromMillimeter(coverHeightMm).Point;
        var margin = XUnit.FromMillimeter(8).Point;
        using (var graphics = XGraphics.FromPdfPage(page))
        {
            DrawFaxSection(graphics, cover, new XRect(0, 0, page.Width.Point, coverHeight), 0, 0, 0, 0);
            DrawFaxSection(graphics, invoice, new XRect(margin, coverHeight + margin / 2, page.Width.Point - margin * 2,
                page.Height.Point - coverHeight - margin * 1.5), trimTop, trimRight, trimBottom, trimLeft);
        }
        using var result = new MemoryStream();
        output.Save(result, closeStream: false);
        return result.ToArray();
    }

    private static void DrawFaxSection(XGraphics graphics, XPdfForm source, XRect area,
        int trimTop, int trimRight, int trimBottom, int trimLeft)
    {
        var width = source.PointWidth;
        var height = source.PointHeight;
        var cropWidth = width * (100 - trimLeft - trimRight) / 100;
        var cropHeight = height * (100 - trimTop - trimBottom) / 100;
        var scale = Math.Min(area.Width / cropWidth, area.Height / cropHeight);
        var destination = new XRect(area.X + (area.Width - cropWidth * scale) / 2,
            area.Y + (area.Height - cropHeight * scale) / 2, cropWidth * scale, cropHeight * scale);
        var state = graphics.Save();
        graphics.IntersectClip(destination);
        graphics.DrawImage(source, destination.X - width * trimLeft / 100 * scale,
            destination.Y - height * trimTop / 100 * scale, width * scale, height * scale);
        graphics.Restore(state);
    }

    private async Task PreviewFaxAsync(JsonElement request)
    {
        if (faxSource is null) throw new InvalidOperationException("スキャンした請求書PDFを選択してください。");
        faxPreview = null;
        using var source = new MemoryStream(faxSource, writable: false);
        using var invoice = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        var pages = FaxPageNumbers(request.GetProperty("pages").GetString() ?? "", invoice.PageCount);
        if (pages.Length != 1) throw new ArgumentException("A4 1枚に載せる原稿ページを1つ指定してください。");
        int Trim(string key) => request.TryGetProperty(key, out var value) ? value.GetInt32() : 0;
        var settings = web.CoreWebView2.Environment.CreatePrintSettings();
        settings.PageWidth = 210 / 25.4;
        var coverHeightMm = request.TryGetProperty("layout", out var layout) && layout.GetString() == "half" ? 148.5 : 105;
        settings.PageHeight = coverHeightMm / 25.4;
        settings.MarginTop = settings.MarginBottom = settings.MarginLeft = settings.MarginRight = 0;
        settings.ShouldPrintHeaderAndFooter = false;
        using var cover = await web.CoreWebView2.PrintToPdfStreamAsync(settings);
        var preview = await ComposeFaxPageAsync(cover, faxSource, pages[0], Trim("top"), Trim("right"), Trim("bottom"), Trim("left"), coverHeightMm);
        faxPreviewDirectory ??= Directory.CreateTempSubdirectory("as400-invoice-fax-").FullName;
        var path = Path.Combine(faxPreviewDirectory, Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(path, preview);
        OpenFaxPdf(path);
        faxPreview = preview;
        Send(new { fax = true, previewed = true, pages = 1 });
    }

    private void SaveFaxPdf()
    {
        if (faxPreview is null) throw new InvalidOperationException("先にFAX用PDFをプレビューしてください。");
        using var dialog = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", DefaultExt = "pdf", AddExtension = true,
            FileName = $"fax-invoice-{DateTime.Now:yyyyMMdd-HHmmss}.pdf" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { fax = true, cancelled = true });
            return;
        }
        if (string.Equals(Path.GetFullPath(dialog.FileName), faxSourcePath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("原稿と異なる名前で保存してください。");
        var temp = dialog.FileName + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, faxPreview);
            File.Move(temp, dialog.FileName, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        Send(new { fax = true, saved = true });
    }

    private static void OpenFaxPdf(string path)
    {
        using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    private void ClearFaxDocuments()
    {
        faxSource = faxPreview = null;
        faxSourcePath = null;
        if (faxPreviewDirectory is null) return;
        try { Directory.Delete(faxPreviewDirectory, recursive: true); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        faxPreviewDirectory = null;
    }
}
