using System.Runtime.InteropServices;
using System.Text;

namespace Face.Guard;

[StructLayout(LayoutKind.Sequential)] struct WinRect { public int Left, Top, Right, Bottom; public readonly int Width => Right - Left; public readonly int Height => Bottom - Top; }

static partial class Native
{
    public delegate void WinEvent(IntPtr hook, uint evt, IntPtr hwnd, int obj, int child, uint thread, uint time);
    public delegate bool EnumProc(IntPtr hwnd, IntPtr l);
    public const uint Foreground = 0x0003, Shown = 0x8002, Uncloaked = 0x8018;
    public const int Hide = 0, ShowNoActivate = 8, Restore = 9;

    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEvent cb, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32")] public static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr l);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr h, int cmd);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32")] public static extern bool BringWindowToTop(IntPtr h);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out WinRect r);
    [DllImport("user32")] public static extern IntPtr GetAncestor(IntPtr h, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("kernel32")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32", SetLastError = true)] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)] public static extern bool QueryFullProcessImageNameW(IntPtr p, uint flags, StringBuilder s, ref uint n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern uint PrivateExtractIconsW(string file, int index, int w, int h, IntPtr[] icons, uint[] ids, uint n, uint flags);
    [DllImport("user32")] public static extern bool DestroyIcon(IntPtr h);

    public static string ClassOf(IntPtr h) { var s = new StringBuilder(128); GetClassNameW(h, s, s.Capacity); return s.ToString(); }
    public static bool Cloaked(IntPtr h) => DwmGetWindowAttribute(h, 14, out int v, 4) == 0 && v != 0;

    public static string? PathOf(uint pid)
    {
        IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
        try { var s = new StringBuilder(1024); uint n = 1024; return QueryFullProcessImageNameW(p, 0, s, ref n) ? s.ToString() : null; }
        finally { CloseHandle(p); }
    }

    /// <summary>The program a window belongs to. Store apps sit inside a frame owned by Windows, so look at what is inside.</summary>
    public static uint OwnerOf(IntPtr h)
    {
        GetWindowThreadProcessId(h, out uint pid);
        if (ClassOf(h) != "ApplicationFrameWindow") return pid;
        uint inner = 0;
        EnumChildWindows(h, (c, _) =>
        {
            GetWindowThreadProcessId(c, out uint q);
            if (q != pid && ClassOf(c) == "Windows.UI.Core.CoreWindow") { inner = q; return false; }
            return true;
        }, IntPtr.Zero);
        return inner == 0 ? pid : inner;
    }

    /// <summary>Windows normally refuses to let a background program take the keyboard. Borrowing the front window's input gets around that.</summary>
    public static void Focus(IntPtr h)
    {
        uint front = GetWindowThreadProcessId(GetForegroundWindow(), out _), me = GetCurrentThreadId();
        bool joined = front != 0 && front != me && AttachThreadInput(me, front, true);
        BringWindowToTop(h); SetForegroundWindow(h);
        if (joined) AttachThreadInput(me, front, false);
    }
}
