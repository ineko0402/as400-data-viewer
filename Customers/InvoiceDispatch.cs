using System.Globalization;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

internal sealed partial class Viewer
{
    private sealed record InvoiceScan(byte[] Content, string Path, int PageCount);
    private sealed record InvoiceDispatchPreview(Guid Id, byte[] Content, string FileName, string Mode,
        string To, string Cc, string Subject, string Body);
    private InvoiceScan? invoiceScan;
    private InvoiceDispatchPreview? invoiceDispatchPreview;
    private string? invoiceDispatchDirectory;

    private void PickInvoiceScan()
    {
        using var dialog = new OpenFileDialog { Filter = "請求書PDF (*.pdf)|*.pdf", Title = "スキャンした請求書を選択" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { invoiceDispatch = true, cancelled = true });
            return;
        }

        var bytes = File.ReadAllBytes(dialog.FileName);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        if (document.PageCount == 0) throw new InvalidDataException("請求書PDFにページがありません。");
        invoiceScan = new(bytes, Path.GetFullPath(dialog.FileName), document.PageCount);
        invoiceDispatchPreview = null;
        Send(new { invoiceDispatch = true, file = Path.GetFileName(dialog.FileName), pageCount = document.PageCount });
    }

    private void UseInvoiceScanForFax()
    {
        var source = invoiceScan ?? throw new InvalidOperationException("先に原稿を選んでください。");
        faxSource = source.Content;
        faxSourcePath = source.Path;
        faxPreview = null;
        Send(new { fax = true, file = Path.GetFileName(source.Path), pageCount = source.PageCount });
    }

    internal static byte[] ExtractInvoicePages(byte[] bytes, int[] pages)
    {
        using var source = new MemoryStream(bytes, writable: false);
        using var input = PdfReader.Open(source, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        foreach (var page in pages) output.AddPage(input.Pages[page - 1]);
        using var result = new MemoryStream();
        output.Save(result, closeStream: false);
        return result.ToArray();
    }

    private void PreviewInvoiceDispatch(JsonElement request)
    {
        var source = invoiceScan ?? throw new InvalidOperationException("先に原稿を選んでください。");
        invoiceDispatchPreview = null;
        string Read(string key) => request.GetProperty(key).GetString()?.Trim() ?? "";
        var mode = Read("mode");
        if (mode is not ("billone" or "mail")) throw new ArgumentException("出力方法を選び直してください。");
        if (!DateOnly.TryParseExact(Read("month") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var month) || month.Year < 1900)
            throw new ArgumentException("請求書に記載された請求年月を入力してください。");

        var fileName = SafeInvoiceFileName(Read("fileName"));
        var pages = FaxPageNumbers(Read("pages"), source.PageCount);
        var to = "";
        var cc = "";
        var subject = "";
        var body = "";
        if (mode == "mail")
        {
            to = InvoiceMailAddresses(Read("to"));
            cc = InvoiceMailAddresses(Read("cc"));
            subject = Read("subject");
            body = Read("body");
            if (to.Length == 0 || subject.Length == 0 || body.Length == 0 || subject.Contains('\n') || subject.Contains('\r'))
                throw new ArgumentException("メールのTo・件名・本文を確認してください。");

            var signature = ReadInvoiceSignature(Read("signature"));
            if (signature.Length > 0) body += "\n\n" + signature;
        }

        var result = new InvoiceDispatchPreview(Guid.NewGuid(), ExtractInvoicePages(source.Content, pages), fileName,
            mode, to, cc, subject, body);
        var previewPath = Path.Combine(InvoiceDispatchFolder(), result.Id.ToString("N") + ".pdf");
        File.WriteAllBytes(previewPath, result.Content);
        OpenFaxPdf(previewPath);
        invoiceDispatchPreview = result;
        Send(new { invoiceDispatch = true, previewId = result.Id, fileName, pages = pages.Length });
    }

    internal static string SafeInvoiceFileName(string name)
    {
        var stem = name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
        stem = string.Concat(stem.Select(character => char.IsControl(character) || "\\/:*?\"<>|".Contains(character) ? '_' : character))
            .Trim().TrimEnd('.');
        if (stem.Length is 0 or > 180) throw new ArgumentException("ファイル名を180文字以内で入力してください。");
        var first = stem.Split('.')[0].TrimEnd();
        if (System.Text.RegularExpressions.Regex.IsMatch(first, @"\A(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³])\z",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant))
            throw new ArgumentException("別のファイル名を指定してください。");
        return stem + ".pdf";
    }

    private static string InvoiceMailAddresses(string value)
    {
        var addresses = value.Replace('；', ';').Replace('、', ';').ReplaceLineEndings(";")
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (addresses.Any(address => !MailAddress.TryCreate(address, out _)))
            throw new ArgumentException("メールアドレスを確認してください。複数の宛先はセミコロンで区切ります。");
        return string.Join("; ", addresses);
    }

    private static string InvoiceSignatureFolder() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Microsoft", "Signatures");

    private void ShowInvoiceSignatures()
    {
        var folder = InvoiceSignatureFolder();
        var names = Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "*.txt", SearchOption.TopDirectoryOnly)
                .Select(path => Path.GetFileNameWithoutExtension(path))
                .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.CurrentCultureIgnoreCase).ToArray()
            : [];
        Send(new { invoiceDispatch = true, signatures = names });
    }

    private static string ReadInvoiceSignature(string name)
    {
        if (name.Length == 0) return "";
        if (name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Outlookの署名名を入力してください。");
        var path = Path.Combine(InvoiceSignatureFolder(), name + ".txt");
        if (!File.Exists(path)) throw new InvalidOperationException("指定したOutlookの署名が見つかりません。署名名を確認してください。");
        using var reader = new StreamReader(path, Encoding.Unicode, detectEncodingFromByteOrderMarks: true);
        var signature = reader.ReadToEnd().Trim().TrimStart('\uFEFF');
        if (signature.Length == 0) throw new InvalidOperationException("指定したOutlookの署名が空です。");
        return signature;
    }

    private string InvoiceDispatchFolder() =>
        invoiceDispatchDirectory ??= Directory.CreateTempSubdirectory("as400-invoice-dispatch-").FullName;

    private void FinishInvoiceDispatch(JsonElement request, bool draft)
    {
        var preview = invoiceDispatchPreview;
        if (preview is null || request.GetProperty("previewId").GetGuid() != preview.Id ||
            (preview.Mode == "mail") != draft)
            throw new InvalidOperationException("出力内容をもう一度プレビューしてください。");

        if (draft)
        {
            var attachmentFolder = Path.Combine(InvoiceDispatchFolder(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(attachmentFolder);
            var attachment = Path.Combine(attachmentFolder, preview.FileName);
            try
            {
                File.WriteAllBytes(attachment, preview.Content);
                dynamic outlook = GoldOutlook();
                dynamic mail = outlook.CreateItem(0);
                mail.To = preview.To;
                mail.CC = preview.Cc;
                mail.Subject = preview.Subject;
                mail.BodyFormat = 1; // Outlook plain text keeps the configured signature intact.
                mail.Body = preview.Body.ReplaceLineEndings("\r\n");
                mail.Attachments.Add(attachment, 1);
                mail.Save();
                invoiceDispatchPreview = null;
                try { mail.Display(false); }
                catch (Exception ex) { throw new InvalidOperationException("保存しました。Outlookの下書きから開いてください。", ex); }
            }
            finally
            {
                try { Directory.Delete(attachmentFolder, recursive: true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        else
        {
            using var dialog = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", DefaultExt = "pdf", AddExtension = true,
                FileName = preview.FileName };
            if (dialog.ShowDialog(this) != DialogResult.OK)
            {
                Send(new { invoiceDispatch = true, cancelled = true });
                return;
            }
            if (string.Equals(Path.GetFullPath(dialog.FileName), invoiceScan?.Path, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("原稿と異なる名前で保存してください。");
            WritePortableFile(dialog.FileName, preview.Content);
        }

        invoiceDispatchPreview = null;
        Send(new { invoiceDispatch = true, saved = true, draft });
    }

    private void ClearInvoiceDispatch()
    {
        invoiceScan = null;
        invoiceDispatchPreview = null;
        if (invoiceDispatchDirectory is null) return;
        try { Directory.Delete(invoiceDispatchDirectory, recursive: true); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        invoiceDispatchDirectory = null;
    }
}
