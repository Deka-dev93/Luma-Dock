using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;

static class TaskbarGuard
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowEx(nint parent, nint prev, string cls, string title);
    [DllImport("user32.dll")] static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd, int show);
    [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out int owner);
    internal static IEnumerable<nint> Bars(nint monitor)
    {
        foreach (var cls in new[] { "Shell_TrayWnd", "Shell_SecondaryTrayWnd" })
        {
            nint bar = 0;
            while ((bar = FindWindowEx(0, bar, cls, null)) != 0)
                if (monitor == 0 || MonitorFromWindow(bar, 2) == monitor) yield return bar;
        }
    }
    public static void Watch(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[1], out var pid) || !long.TryParse(args[2], out var screen) || !long.TryParse(args[4], out var mock)) return;
        var changed = new Dictionary<nint, int>();
        try
        {
            using var parent = Process.GetProcessById(pid);
            if (!string.Equals(parent.MainModule.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase)) return;
            using var stop = EventWaitHandle.OpenExisting(args[3]);
            while (!parent.HasExited && !stop.WaitOne(0))
            {
                IEnumerable<nint> targets = mock == 0 ? Bars((nint)screen) : new nint[] { (nint)mock };
                foreach (var h in targets)
                {
                    GetWindowThreadProcessId(h, out int owner);
                    if (mock != 0 && owner != pid) continue;
                    if (!IsWindowVisible(h)) continue;
                    changed[h] = owner; ShowWindowAsync(h, 0);
                }
                if (stop.WaitOne(100)) break;
            }
        }
        catch { }
        finally
        {
            foreach (var pair in changed)
            {
                GetWindowThreadProcessId(pair.Key, out int current);
                if (current == pair.Value) ShowWindowAsync(pair.Key, 8);
            }
        }
    }
}

partial class Dock
{
    EventWaitHandle guardStop;
    Process guard;
    nint protectedMonitor;
    bool hiding => guard != null && !guard.HasExited;
    void StopGuard()
    {
        guardStop?.Set(); guardStop?.Dispose(); guardStop = null;
        guard?.Dispose(); guard = null;
    }
    void SetGuard(nint fake = 0, bool verify = false)
    {
        if (fake == 0 && !verify && (test || !cfg.HideWindows)) { StopGuard(); return; }
        nint screen = 0;
        if (hiding && protectedMonitor == screen) return;
        StopGuard();
        try
        {
            var name = @"Local\LumaRestore" + Guid.NewGuid().ToString("N");
            guardStop = new EventWaitHandle(false, EventResetMode.ManualReset, name);
            protectedMonitor = screen;
            var info = new ProcessStartInfo(Environment.ProcessPath) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
            foreach (string arg in new[] { "--restore-taskbar", Environment.ProcessId.ToString(), screen.ToString(), name, fake.ToString() }) info.ArgumentList.Add(arg);
            guard = Process.Start(info);
        }
        catch { StopGuard(); cfg.HideWindows = false; if (test) throw; MessageBox.Show("Не удалось запустить восстановление панели. Скрытие отключено.", "Luma Dock"); }
    }
    async Task TestGuard()
    {
        var dummy = new Window { Width = 10, Height = 10, Left = -10000, Top = -10000, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        dummy.Show(); var h = new WindowInteropHelper(dummy).Handle;
        try
        {
            SetGuard(h);
            for (int i = 0; i < 60 && TaskbarGuard.IsWindowVisible(h); i++) await Task.Delay(50);
            if (TaskbarGuard.IsWindowVisible(h)) throw new Exception("Taskbar simulation: hide");
            StopGuard();
            for (int i = 0; i < 60 && !TaskbarGuard.IsWindowVisible(h); i++) await Task.Delay(50);
            if (!TaskbarGuard.IsWindowVisible(h)) throw new Exception("Taskbar simulation: restore");
        }
        finally { StopGuard(); dummy.Close(); }
    }
}

partial class Dock
{
    async Task<string> VerifyTrays()
    {
        var bars = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(TaskbarGuard.Bars(0), TaskbarGuard.IsWindowVisible));
        if (bars.Length == 0) return "none";
        int checks = 0;
        try
        {
            SetGuard(0, true);
            for (int i = 0; i < 60; i++)
            {
                await Task.Delay(50);
                if (!System.Linq.Enumerable.Any(bars, TaskbarGuard.IsWindowVisible)) checks++; else checks = 0;
                if (checks >= 20) break;
            }
        }
        finally { StopGuard(); }
        for (int i = 0; i < 60 && !System.Linq.Enumerable.All(bars, TaskbarGuard.IsWindowVisible); i++) await Task.Delay(50);
        return $"{bars.Length}-hidden={checks >= 20}-restored={System.Linq.Enumerable.All(bars, TaskbarGuard.IsWindowVisible)}";
    }
}
