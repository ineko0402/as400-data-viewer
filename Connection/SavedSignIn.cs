using System.ComponentModel;
using System.Runtime.InteropServices;

internal static class SavedSignIn
{
    private const uint Generic = 1;
    private const uint LocalMachine = 2;
    private const int NotFound = 1168;

    public static (string UserId, string Password)? Read(string dsn)
    {
        if (!CredRead(Target(dsn), Generic, 0, out var pointer))
        {
            CheckNotFound();
            return null;
        }
        try
        {
            var entry = Marshal.PtrToStructure<Credential>(pointer);
            if (string.IsNullOrEmpty(entry.UserName) || entry.BlobSize == 0 || entry.BlobSize % 2 != 0)
                return null;
            var password = Marshal.PtrToStringUni(entry.Blob, checked((int)entry.BlobSize / 2));
            return password is null ? null : (entry.UserName, password);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public static void Write(string dsn, string userId, string password)
    {
        var blob = Marshal.StringToCoTaskMemUni(password);
        try
        {
            var entry = new Credential
            {
                Type = Generic, TargetName = Target(dsn), UserName = userId, Persist = LocalMachine,
                Blob = blob, BlobSize = checked((uint)(password.Length * sizeof(char)))
            };
            if (!CredWrite(ref entry, 0)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(blob);
        }
    }

    public static void Delete(string dsn)
    {
        if (!CredDelete(Target(dsn), Generic, 0)) CheckNotFound();
    }

    private static string Target(string dsn) => "AS400DataViewer/ODBC/" + dsn.Trim().ToUpperInvariant();

    private static void CheckNotFound()
    {
        var error = Marshal.GetLastWin32Error();
        if (error != NotFound) throw new Win32Exception(error);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public string? TargetName;
        public string? Comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
        public uint BlobSize;
        public nint Blob;
        public uint Persist;
        public uint AttributeCount;
        public nint Attributes;
        public string? TargetAlias;
        public string? UserName;
    }

    [DllImport("advapi32.dll", EntryPoint = "CredReadW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CredRead(string target, uint type, uint flags, out nint credential);

    [DllImport("advapi32.dll", EntryPoint = "CredWriteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CredWrite(ref Credential credential, uint flags);

    [DllImport("advapi32.dll", EntryPoint = "CredDeleteW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool CredDelete(string target, uint type, uint flags);

    [DllImport("advapi32.dll")]
    private static extern void CredFree(nint buffer);
}
