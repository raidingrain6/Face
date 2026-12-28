using System.Diagnostics;

namespace Face;

/// <summary>What a program file says about itself.</summary>
sealed record AppIdentity(string Exe, string? Product, string? Company, string? Original)
{
    public static AppIdentity Of(string path)
    {
        string exe = Path.GetFileName(path).ToLowerInvariant();
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            return new AppIdentity(exe, Clean(v.ProductName), Clean(v.CompanyName), Clean(v.OriginalFilename)?.ToLowerInvariant());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new AppIdentity(exe, null, null, null); }
    }
    static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}

sealed class LockedApp
{
    public required string Name { get; set; }
    public required string Exe { get; set; }            // file name in lower case; paths change when apps update
    public string? Path { get; set; }
    public string? Product { get; set; }
    public string? Company { get; set; }
    public string? Original { get; set; }
    public byte[]? Icon { get; set; }                   // PNG

    /// <summary>The same program, also after an update moved it or someone renamed a copy.</summary>
    public bool Is(AppIdentity a)
    {
        if (a.Exe == Exe) return Product == null || a.Product == null || Product == a.Product;
        return Original != null && Product != null && Company != null && a.Original == Original && a.Product == Product && a.Company == Company;
    }

    // Hiding these would break Windows itself, so they can't be locked.
    static readonly HashSet<string> Never = ["explorer.exe", "face.exe", "csrss.exe", "winlogon.exe", "dwm.exe", "lsass.exe", "services.exe", "svchost.exe", "sihost.exe",
        "applicationframehost.exe", "shellexperiencehost.exe", "startmenuexperiencehost.exe", "searchhost.exe", "searchapp.exe", "textinputhost.exe", "logonui.exe", "lockapp.exe",
        "consent.exe", "ctfmon.exe", "taskhostw.exe", "runtimebroker.exe", "shellhost.exe", "credentialuibroker.exe", "rundll32.exe", "dllhost.exe"];
    public static bool CanLock(string exe) => !Never.Contains(exe.ToLowerInvariant());

    public static LockedApp From(string path, string? name = null, byte[]? icon = null)
    {
        var id = AppIdentity.Of(path);
        return new LockedApp { Exe = id.Exe, Path = path, Product = id.Product, Company = id.Company, Original = id.Original, Icon = icon,
            Name = name ?? Friendly(path, id) };
    }

    static string Friendly(string path, AppIdentity id)
    {
        string? d = null; try { d = FileVersionInfo.GetVersionInfo(path).FileDescription; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return !string.IsNullOrWhiteSpace(d) && d.Length <= 40 ? d.Trim() : id.Product is { Length: <= 40 } p ? p : System.IO.Path.GetFileNameWithoutExtension(path);
    }
}
