using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

record Entry(string Name, string Path, nint Handle = 0);
static class Shell
{
    delegate bool EnumProc(nint h, nint param);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, nint p);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint h);
    [DllImport("user32.dll")] static extern nint GetWindow(nint h, int cmd);
    [DllImport("user32.dll")] static extern int GetWindowLongW(nint h, int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint h, out int pid);
    [DllImport("user32.dll")] static extern int GetWindowTextW(nint h, [MarshalAs(UnmanagedType.LPWStr)] StringBuilder b, int n);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint h, int a, out int val, int len);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(nint h);
    [DllImport("user32.dll")] static extern bool IsIconic(nint h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint h, int cmd);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(nint h, int id, uint mod, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(nint h, int id);
    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Info
    {
        public nint icon; public int index; public uint attr;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string type;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern nint SHGetFileInfo(string path, uint attr, out Info info, int size, uint flags);
    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Images { [PreserveSig] int GetImage(SizeI size, int flags, out nint bitmap); }
    struct SizeI { public int w, h; }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHCreateItemFromParsingName(string path, nint ctx, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out Images item);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
    static Dictionary<string, ImageSource> cache = new(StringComparer.OrdinalIgnoreCase);
    public static ImageSource Icon(string file)
    {
        if (cache.TryGetValue(file, out var im)) return im;
        try
        {
            var iid = typeof(Images).GUID;
            if (SHCreateItemFromParsingName(file, 0, ref iid, out var item) == 0)
            {
                try
                {
                    if (item.GetImage(new SizeI { w = 96, h = 96 }, 4 | 1, out var bmp) == 0 && bmp != 0)
                    {
                        try { var src = Imaging.CreateBitmapSourceFromHBitmap(bmp, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); src.Freeze(); return cache[file] = src; }
                        finally { DeleteObject(bmp); }
                    }
                }
                finally { Marshal.ReleaseComObject(item); }
            }
        }
        catch { }
        if (SHGetFileInfo(file, 0, out Info info, Marshal.SizeOf<Info>(), 256) != 0 && info.icon != 0)
        {
            try { var src = Imaging.CreateBitmapSourceFromHIcon(info.icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions()); src.Freeze(); return cache[file] = src; } catch { } finally { DestroyIcon(info.icon); }
        }
        return null;
    }
    public static List<Entry> Windows()
    {
        var list = new List<Entry>();
        EnumWindows((h, _) =>
        {
            try
            {
                if (!IsWindowVisible(h) || GetWindow(h, 4) != 0 || (GetWindowLongW(h, -20) & 128) != 0) return true;
                GetWindowThreadProcessId(h, out int pid);
                if (pid == Environment.ProcessId) return true;
                var b = new StringBuilder(512); if (GetWindowTextW(h, b, 512) == 0 || b.ToString() == "Program Manager") return true;
                if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) == 0 && cloaked != 0) return true;
                using var p = Process.GetProcessById(pid);
                string file = p.MainModule.FileName;
                list.Add(new(b.ToString(), file, h));
            }
            catch { }
            return true;
        }, 0); return list;
    }
    public static void Focus(nint h, bool minimize = false)
    {
        if (minimize) { ShowWindowAsync(h, 6); return; }
        if (IsIconic(h)) ShowWindowAsync(h, 9);
        SetForegroundWindow(h);
    }
    public static void Start(string path)
    {
        try { if (path.StartsWith(@"shell:AppsFolder\", StringComparison.OrdinalIgnoreCase)) { Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true }); return; } Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception e) { MessageBox.Show(e.Message, "Luma Dock"); }
    }
    public static List<Entry> Apps()
    {
        var list = new List<Entry>();
        foreach (var f in new[] { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms, Environment.SpecialFolder.DesktopDirectory, Environment.SpecialFolder.CommonDesktopDirectory })
        {
            var dir = Environment.GetFolderPath(f); if (!Directory.Exists(dir)) continue;
            var opts = new EnumerationOptions { IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden, RecurseSubdirectories = f is Environment.SpecialFolder.Programs or Environment.SpecialFolder.CommonPrograms };
            foreach (var path in Directory.EnumerateFiles(dir, "*.lnk", opts))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!name.StartsWith("Деинстал", StringComparison.OrdinalIgnoreCase) && !name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) && !name.StartsWith("Удалить")) list.Add(new(name, path));
            }
        }
        return list.DistinctBy(x => x.Name, StringComparer.OrdinalIgnoreCase).OrderBy(x => x.Name).ToList();
    }

    [StructLayout(LayoutKind.Sequential)] struct Accent { public int State, Flags; public uint Color; public int Animation; }
    [StructLayout(LayoutKind.Sequential)] struct Data { public int Kind; public nint Value; public int Size; }
    [DllImport("user32.dll")] static extern bool SetWindowCompositionAttribute(nint h, ref Data data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint CreateWindowEx(int ex, string cls, string title, uint style, int x, int y, int w, int h, nint owner, nint menu, nint inst, nint param);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint h, nint after, int x, int y, int w, int height, int flags);
    [DllImport("gdi32.dll")] static extern nint CreateRoundRectRgn(int x, int y, int w, int h, int rx, int ry);
    [DllImport("user32.dll")] static extern int SetWindowRgn(nint h, nint r, bool draw);
    [DllImport("user32.dll")] public static extern bool DestroyWindow(nint h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint h, out RectI rect);
    struct RectI { public int X, Y, R, B; }
    public static nint Blur(Window window, int radius, int inset = 0, int bottom = 0)
    {
        var h = new WindowInteropHelper(window).Handle;
        GetWindowRect(h, out var r); r.Y += (int)(inset * VisualTreeHelper.GetDpi(window).DpiScaleY); int w = r.R - r.X, l = r.B - r.Y - (int)Math.Round(bottom * VisualTreeHelper.GetDpi(window).DpiScaleY);
        var bg = CreateWindowEx(0x080000A8, "STATIC", "", 0x80000000, r.X, r.Y, w, l, 0, 0, 0, 0);
        if (bg == 0) return 0;
        var a = new Accent { State = 4, Flags = 2, Color = 0x35252221 };
        var data = new Data { Kind = 19, Size = Marshal.SizeOf<Accent>() }; data.Value = Marshal.AllocHGlobal(data.Size);
        try
        {
            Marshal.StructureToPtr(a, data.Value, false);
            if (!SetWindowCompositionAttribute(bg, ref data)) { DestroyWindow(bg); return 0; }
            int d = (int)(2 * radius * VisualTreeHelper.GetDpi(window).DpiScaleX);
            SetWindowRgn(bg, CreateRoundRectRgn(1, 1, w, l, d, d), true);
            SetWindowPos(bg, h, r.X, r.Y, w, l, 0x50); return bg;
        }
        catch { DestroyWindow(bg); return 0; }
        finally { Marshal.FreeHGlobal(data.Value); }
    }
}

