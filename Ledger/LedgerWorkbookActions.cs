using System.Text.Json;

internal sealed partial class Viewer
{
    private void SaveLedgerWorkbook(JsonElement request)
    {
        var month = ParseSearchDate(request, "month");
        var (items, _) = ReadLedger();
        using var dialog = new SaveFileDialog
        {
            Filter = "Excel ブック|*.xlsx",
            DefaultExt = "xlsx",
            FileName = $"未入金集計_{month:yyyy-MM}.xlsx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { done = true });
            return;
        }

        using var buffer = new MemoryStream();
        LedgerWorkbook.Write(buffer, items, month, ReadLedgerPreferences().Aging);
        var temp = Path.Combine(Path.GetDirectoryName(dialog.FileName)!, $".{Guid.NewGuid():N}.tmp");
        try
        {
            using (var output = File.Create(temp))
            {
                buffer.Position = 0;
                buffer.CopyTo(output);
            }
            File.Move(temp, dialog.FileName, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
        Send(new { done = true, message = "Excelファイルを保存しました。" });
    }
}
