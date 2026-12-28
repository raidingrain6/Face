using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Face;

/// <summary>Reads and writes Start menu shortcuts.</summary>
static class Shortcut
{
    [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink;
    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
    interface IShellLinkW
    {
        void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max, IntPtr data, uint flags);
        void GetIDList(out IntPtr id); void SetIDList(IntPtr id);
        void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max); void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max); void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max); void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string s);
        void GetHotkey(out short k); void SetHotkey(short k); void GetShowCmd(out int c); void SetShowCmd(int c);
        void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder s, int max, out int i); void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string s, int i);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string s, uint reserved); void Resolve(IntPtr h, uint flags); void SetPath([MarshalAs(UnmanagedType.LPWStr)] string s);
    }

    public static (string Target, string Arguments)? Read(string lnk)
    {
        object? o = null;
        try
        {
            o = new ShellLink(); ((IPersistFile)o).Load(lnk, 0); var path = new StringBuilder(1024); var args = new StringBuilder(2048);
            ((IShellLinkW)o).GetPath(path, path.Capacity, IntPtr.Zero, 0); ((IShellLinkW)o).GetArguments(args, args.Capacity); return (path.ToString(), args.ToString());
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or InvalidCastException) { return null; }
        finally { if (o != null) Marshal.FinalReleaseComObject(o); }
    }

    public static void Write(string lnk, string target, string about)
    {
        var o = new ShellLink(); var l = (IShellLinkW)o; l.SetPath(target); l.SetWorkingDirectory(Path.GetDirectoryName(target)!); l.SetDescription(about);
        ((IPersistFile)o).Save(lnk, true); Marshal.FinalReleaseComObject(o);
    }
}
