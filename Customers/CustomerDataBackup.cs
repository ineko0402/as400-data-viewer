using System.IO.Compression;

internal sealed partial class Viewer
{
    private void ExportCustomerDataBackup()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "得意先情報と送付先住所録のバックアップ",
            Filter = "ZIPファイル (*.zip)|*.zip", DefaultExt = "zip", AddExtension = true,
            FileName = $"as400-customer-backup-{DateTime.Now:yyyyMMdd-HHmmss}.zip"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            Send(new { customerBackup = true });
            return;
        }
        if (!string.Equals(Path.GetExtension(dialog.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("保存ファイル名の末尾を .zip にしてください。");

        Directory.CreateDirectory(LedgerDirectory);
        using var profileLock = new FileStream(CustomerProfilesPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        using var addressLock = new FileStream(AddressBookPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var sources = new[] { CustomerProfilesPath, AddressBookPath }.Where(File.Exists).ToArray();
        if (sources.Length == 0) throw new InvalidOperationException("バックアップできる得意先情報や送付先がありません。");

        WriteCustomerBackup(dialog.FileName, sources);
        Send(new { customerBackup = true, message = $"バックアップを保存しました（{sources.Length}ファイル）。" });
    }

    internal static void WriteCustomerBackup(string destination, string[] sources)
    {
        var temp = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                foreach (var source in sources)
                    zip.CreateEntryFromFile(source, Path.GetFileName(source), CompressionLevel.Optimal);
            File.Move(temp, destination, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
