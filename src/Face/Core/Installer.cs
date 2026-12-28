using System.Diagnostics;
using Microsoft.Win32;

namespace Face;

/// <summary>Face is one file that installs, updates and removes itself, for this Windows user only, so it never needs administrator rights.</summary>
static class Installer
{
    static string In(Environment.SpecialFolder f, params string[] rest) => Path.Combine([Environment.GetFolderPath(f), .. rest]);
    public static readonly string Exe = In(Environment.SpecialFolder.LocalApplicationData, "Programs", "Face", "Face.exe");
    static readonly string Link = In(Environment.SpecialFolder.Programs, "Face.lnk");
    const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Face";
    public static bool RunningInstalled => string.Equals(Environment.ProcessPath, Exe, StringComparison.OrdinalIgnoreCase);
    public static bool Exists => File.Exists(Exe);

    /// <summary>Asks a running Face to close. It checks for the owner's face or PIN first. False if it's still running afterwards.</summary>
    public static async Task<bool> CloseRunning()
    {
        if (!Exists) return true;
        using var p = Process.Start(new ProcessStartInfo(Exe, "--quit") { UseShellExecute = false })!; await p.WaitForExitAsync(); return p.ExitCode == 0;
    }

    public static async Task Install()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Exe)!);
        await using (var from = File.OpenRead(Environment.ProcessPath!)) await using (var to = File.Create(Exe + ".new")) await from.CopyToAsync(to);
        for (int i = 0; ; i++) try { File.Move(Exe + ".new", Exe, true); break; } catch (Exception e) when (i < 20 && e is IOException or UnauthorizedAccessException) { await Task.Delay(250); }   // the old one may still be closing
        Shortcut.Write(Link, Exe, "Locks your apps and opens them with your face");
        using var k = Registry.CurrentUser.CreateSubKey(Key);
        foreach (var (n, v) in new (string, object)[] { ("DisplayName", "Face"), ("DisplayVersion", typeof(Installer).Assembly.GetName().Version!.ToString(3)), ("Publisher", "raidingrain6"), ("DisplayIcon", Exe), ("InstallLocation", Path.GetDirectoryName(Exe)!),
            ("UninstallString", $"\"{Exe}\" --uninstall"), ("URLInfoAbout", "https://github.com/raidingrain6/Face"), ("EstimatedSize", (int)(new FileInfo(Exe).Length / 1024)), ("NoModify", 1), ("NoRepair", 1) }) k.SetValue(n, v);
        Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = false })?.Dispose();
    }

    public static void Remove(string? dataToo)
    {
        Host.StartsWithWindows = false; File.Delete(Link); Registry.CurrentUser.DeleteSubKeyTree(Key, false);
        if (dataToo != null) foreach (var f in new[] { "face.dat", "face.dat.broken", "face.dat.new", "hidden.json", "face.log" }) File.Delete(Path.Combine(dataToo, f));
        if (dataToo != null && Directory.Exists(dataToo) && !Directory.EnumerateFileSystemEntries(dataToo).Any()) Directory.Delete(dataToo);
        // A program can't delete itself while it runs, so Windows does it a moment later.
        if (RunningInstalled) Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping -n 4 127.0.0.1 >nul & del /q \"{Exe}\" & rmdir \"{Path.GetDirectoryName(Exe)}\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })?.Dispose();
    }
}
