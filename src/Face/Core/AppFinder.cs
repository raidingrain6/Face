using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Face.Guard;
using Face.UI;

namespace Face;

/// <summary>Finds apps you could lock: the ones that are open now, the Start menu, and Store apps.</summary>
static partial class AppFinder
{
    [GeneratedRegex(@"--processStart[= ]""?([^""]+?\.exe)", RegexOptions.IgnoreCase)] private static partial Regex Squirrel();
    [GeneratedRegex(@"uninstall|readme|help|website|documentation|release notes", RegexOptions.IgnoreCase)] private static partial Regex Noise();

    public static List<LockedApp> Running()
    {
        var found = new Dictionary<string, LockedApp>();
        Native.EnumWindows((h, _) =>
        {
            if (Native.IsWindowVisible(h) && !Native.Cloaked(h) && Native.GetWindowRect(h, out var r) && (r.Width > 150 && r.Height > 100 || Native.IsIconic(h))
                && Native.PathOf(Native.OwnerOf(h)) is { } path) Add(found, path, null);
            return true;
        }, IntPtr.Zero);
        return Sorted(found);
    }

    public static List<LockedApp> Installed()
    {
        var found = new Dictionary<string, LockedApp>();
        foreach (var root in (Environment.SpecialFolder[])[Environment.SpecialFolder.CommonStartMenu, Environment.SpecialFolder.StartMenu])
            foreach (var lnk in Files(Environment.GetFolderPath(root), "*.lnk"))
            {
                string name = Path.GetFileNameWithoutExtension(lnk);
                if (!Noise().IsMatch(name) && Target(lnk) is { } exe) Add(found, exe, name);
            }
        StoreApps(found);
        return Sorted(found);
    }

    static IEnumerable<string> Files(string folder, string pattern) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, pattern, new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }) : [];
    static List<LockedApp> Sorted(Dictionary<string, LockedApp> d) => [.. d.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];

    static void Add(Dictionary<string, LockedApp> found, string path, string? name, byte[]? icon = null)
    {
        string exe = Path.GetFileName(path).ToLowerInvariant();
        if (found.ContainsKey(exe) || !LockedApp.CanLock(exe) || !File.Exists(path) || exe is "chrome_proxy.exe" or "msedge_proxy.exe" or "msiexec.exe" or "control.exe" or "mmc.exe") return;
        try { found[exe] = LockedApp.From(path, name, icon ?? Pictures.IconPng(path)); } catch (IOException) { }
    }

    static string? Target(string lnk)
    {
        if (Shortcut.Read(lnk) is not { } s || !s.Target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        if (!Path.GetFileName(s.Target).Equals("update.exe", StringComparison.OrdinalIgnoreCase)) return s.Target;
        // Discord, Slack and friends start through an updater; look for the real program next to it.
        if (Squirrel().Match(s.Arguments) is not { Success: true } m) return null;
        try { return Directory.EnumerateDirectories(Path.GetDirectoryName(s.Target)!, "app-*").OrderByDescending(Directory.GetLastWriteTimeUtc).Select(d => Path.Combine(d, m.Groups[1].Value)).FirstOrDefault(File.Exists); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    static void StoreApps(Dictionary<string, LockedApp> found)
    {
        try
        {
            foreach (var p in new Windows.Management.Deployment.PackageManager().FindPackagesForUser(""))
                try
                {
                    if (p.IsFramework || p.IsResourcePackage || p.SignatureKind == Windows.ApplicationModel.PackageSignatureKind.System) continue;
                    string dir = p.InstalledLocation.Path, manifest = Path.Combine(dir, "AppxManifest.xml"); if (!File.Exists(manifest)) continue;
                    var x = XDocument.Load(manifest);
                    foreach (var app in x.Descendants().Where(e => e.Name.LocalName == "Application"))
                    {
                        var look = app.Elements().FirstOrDefault(e => e.Name.LocalName == "VisualElements");
                        if (app.Attribute("Executable")?.Value is not { } exe || look?.Attribute("AppListEntry")?.Value == "none") continue;
                        string name = look?.Attribute("DisplayName")?.Value is { } n && !n.StartsWith("ms-resource") ? n : p.DisplayName;
                        Add(found, Path.Combine(dir, exe), name, Logo(dir, look?.Attribute("Square44x44Logo")?.Value));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Xml.XmlException or COMException) { }
        }
        catch (Exception e) { Log.Write("store apps", e); }
    }

    static byte[]? Logo(string dir, string? file)
    {
        if (file == null) return null;
        string folder = Path.Combine(dir, Path.GetDirectoryName(file) ?? ""), stem = Path.GetFileNameWithoutExtension(file);
        if (!Directory.Exists(folder)) return null;
        var best = Directory.EnumerateFiles(folder, stem + "*.png").Where(f => !f.Contains("contrast", StringComparison.OrdinalIgnoreCase))
            .OrderBy(f => f.Contains("targetsize-64") ? 0 : f.Contains("targetsize-48") ? 1 : f.Contains("scale-200") ? 2 : 3).ThenBy(f => f.Length).FirstOrDefault();
        return best == null ? null : File.ReadAllBytes(best);
    }
}
