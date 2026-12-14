using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;

// Keep the nine centres on one coordinate system even at fractional DPI.
sealed class LauncherGlyph : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        double side = Math.Min(ActualWidth, ActualHeight);
        double pitch = side * .238, radius = side * .083;
        for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
                dc.DrawEllipse(Brushes.White, null, new Point(ActualWidth / 2 + x * pitch, ActualHeight / 2 + y * pitch), radius, radius);
    }
}

sealed class WinTap : IDisposable
{
    delegate nint Callback(int code, nint message, nint data);
    [DllImport("user32.dll", SetLastError = true)] static extern nint SetWindowsHookExW(int id, Callback callback, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint handle);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint handle, int code, nint message, nint data);
    [DllImport("kernel32.dll")] static extern nint GetModuleHandleW(nint name);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, Input[] inputs, int size);
    // INPUT layout on win-x64. Only keyboard input is used.
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint flags;
        [FieldOffset(24)] public nint marker;
    }
    const int Tag = 0x4C554D41, Left = 0x5B, Right = 0x5C;
    static Input Key(int key, bool up, bool own = true) => new() { type = 1, key = (ushort)key, flags = (uint)((up ? 2 : 0) | (key is Left or Right ? 1 : 0)), marker = own ? Tag : 0 };
    static bool Send(params Input[] data) => SendInput((uint)data.Length, data, Marshal.SizeOf<Input>()) == data.Length;
    static bool Held(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;
    readonly Action toggle;
    readonly Callback callback;
    nint handle;
    int pending, down; internal int taps;
    public bool Active => handle != 0;
    public WinTap(Action toggle)
    {
        this.toggle = toggle; callback = OnKey;
        handle = SetWindowsHookExW(13, callback, GetModuleHandleW(0), 0);
    }
    nint OnKey(int code, nint message, nint data)
    {
        if (code >= 0 && Marshal.ReadIntPtr(data, 16) != Tag)
        {
            int vk = Marshal.ReadInt32(data);
            bool release = message == 0x101 || message == 0x105;
            if (vk is Left or Right)
            {
                if (!release)
                {
                    if (down != vk) { pending = down != 0 || Held(16) || Held(17) || Held(18) || Held(vk == Left ? Right : Left) ? 0 : vk; down = vk; }
                }
                else
                {
                    bool tap = pending == vk; pending = 0; down = 0;
                    // Pass Win down and all shortcuts through. Mask only a solo release
                    // with an unassigned key so Explorer does not open its Start menu.
                    if (tap && Send(Key(0xE8, false), Key(0xE8, true), Key(vk, true)))
                    {
                        taps++; toggle(); return 1;
                    }
                }
            }
            else if (pending != 0) pending = 0;
        }
        return CallNextHookEx(handle, code, message, data);
    }
    internal static bool TestTap(bool right)
    {
        int key = right ? Right : Left;
        return Send(Key(key, false, false), Key(key, false, false), Key(key, true, false));
    }
    internal static bool TestChord() => Send(Key(Left, false, false), Key(0x87, false, false), Key(0x87, true, false), Key(Left, false, false), Key(Left, true, false)); public void Dispose() { if (handle != 0) UnhookWindowsHookEx(handle); handle = 0; pending = 0; }
}
partial class Dock
{
    WinTap winTap;
    void ConfigureWin()
    {
        if (!cfg.UseWin) { winTap?.Dispose(); winTap = null; return; }
        if (winTap?.Active == true) return;
        winTap = new WinTap(() => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
        {
            if (!IsLoaded) return;
            if (full != null) full.Close();
            Open("apps");
        })));
    }
    async Task TestWin()
    {
        if (!Environment.GetCommandLineArgs().Contains("--test-win")) return;
        cfg.UseWin = true; ConfigureWin();
        if (!winTap.Active) throw new Exception("Win handler unavailable");
        if (!WinTap.TestChord()) throw new Exception("Test chord"); await Task.Delay(350); if (winTap.taps != 0 || panel != null) throw new Exception("Win chord"); for (int i = 0; i < 4; i++)
        {
            if (!WinTap.TestTap(i >= 2)) throw new Exception("Win test input");
            await Task.Delay(530);
            if (i % 2 == 0 ? (page != "apps" || panel?.IsActive != true) : panel != null) throw new Exception("Win toggle " + i + " page=" + page + " taps=" + winTap.taps + " fg=" + Shell.GetForegroundWindow());
        }
    }
}


