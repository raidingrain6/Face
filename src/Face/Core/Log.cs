namespace Face;

/// <summary>A small text log for when something goes wrong. Never holds a PIN or anything about a face.</summary>
static class Log
{
    static readonly Lock One = new();
    public static string? File { get; set; }

    public static void Write(string what, Exception? e = null)
    {
        if (File == null) return;
        lock (One)
            try
            {
                var f = new FileInfo(File);
                if (f.Exists && f.Length > 500_000) f.MoveTo(File + ".old", true);
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {what}{(e == null ? "" : $": {e.GetType().Name} 0x{e.HResult:X8} {e.Message}")}{Environment.NewLine}");
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
    }
}
