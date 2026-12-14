using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Text.Json;
using System.Net.NetworkInformation;
using NAudio.CoreAudioApi;
using Windows.Media.Control;
using static System.Environment;
using H = System.Windows.HorizontalAlignment;
using V = System.Windows.VerticalAlignment;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
class Prefs
{
    public List<string> Pins { get; set; } = new();
    public int Density { get; set; } = 153;
    public bool Live { get; set; } = true;
    public int MonitorIndex { get; set; }
    public Dictionary<string, string> Lists { get; set; } = new();
    public int Size { get; set; } = 28;
    public int Tint { get; set; }
    public bool Zoom { get; set; } = true;
    public bool UseWin { get; set; } = true;
    public bool ClearDock { get; set; }
    public bool Blur { get; set; } = true;
    public bool HideWindows { get; set; } = true;
    public bool AutoHide { get; set; }
}
partial class Dock : Window
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--restore-taskbar") { TaskbarGuard.Watch(args); return; }
        using var mutex = new Mutex(true, args.Contains("--test") ? @"Local\LumaDock.Test" : @"Local\LumaDock.01", out bool first);
        if (!first) { MessageBox.Show("Luma Dock уже запущен. Закройте предыдущую версию через настройки дока.", "Luma Dock"); return; }
        CultureInfo.CurrentCulture = new("ru-RU");
        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        Sliders(app); app.Run(new Dock(args.Contains("--test")));
    }
    readonly string file = Path.Combine(GetFolderPath(SpecialFolder.LocalApplicationData), "LumaDock", "preferences.json");
    Prefs cfg = new();
    readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> targets = new(StringComparer.OrdinalIgnoreCase);
    string Target(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) return path;
        if (targets.TryGetValue(path, out var saved)) return saved;
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(path);
            string result = link.TargetPath;
            if (!string.IsNullOrEmpty(result) && File.Exists(result)) return targets[path] = result;
        }
        catch { }
        return targets[path] = path;
    }
    List<Entry> apps = new(), wins = new();
    Border launcher;
    int DockHeight => cfg.Size + 20;
    int DockRadius => DockHeight / 3;
    StackPanel bar;
    TextBlock time, date;
    Window panel;
    StackPanel body;
    nint blur, pblur, prior;
    string page = "", signature;
    bool test, hot, hidden;
    int ticks;
    DispatcherTimer pulse = new() { Interval = TimeSpan.FromSeconds(1) };
    static Brush C(string s) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(s));
    static StackPanel Row() => new() { Orientation = Orientation.Horizontal, VerticalAlignment = V.Center };
    static TextBlock T(string s, double size = 14, bool bold = false, double opacity = 1) => new() { Text = s, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = Brushes.White, Opacity = opacity, VerticalAlignment = V.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    static TextBlock I(string glyph, double size = 18) { var t = T(glyph, size); t.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); t.HorizontalAlignment = H.Center; return t; }
    static Border Box(UIElement el, double radius = 16, string color = "#19FFFFFF") => new() { Background = C(color), CornerRadius = new(radius), Child = el };
    static Border Btn(UIElement el, Action action, double width, double height, string tip = "", string color = "#19FFFFFF", double rad = 14)
    {
        var b = Box(el, rad, color); b.Width = width; b.Height = height; b.Cursor = Cursors.Hand; b.Focusable = true;
        if (el is FrameworkElement f) { f.HorizontalAlignment = H.Center; f.VerticalAlignment = V.Center; }
        if (tip != "") { b.ToolTip = tip; ToolTipService.SetInitialShowDelay(b, 400); }
        var normal = b.Background; b.MouseEnter += (_, _) => b.Background = C("#44FFFFFF"); b.MouseLeave += (_, _) => b.Background = normal;
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; action(); };
        b.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; action(); } }; return b;
    }
    static void Add(Panel p, FrameworkElement f, double top = 0, double left = 0) { f.Margin = new(left, top, 0, 0); p.Children.Add(f); }
    static void Setup(Window w) { w.WindowStyle = WindowStyle.None; w.ResizeMode = ResizeMode.NoResize; w.AllowsTransparency = true; w.Background = Brushes.Transparent; w.Topmost = true; w.ShowInTaskbar = false; w.FontFamily = new("Segoe UI Variable Text, Segoe UI"); w.UseLayoutRounding = true; }
    Border Glass(UIElement child, int r)
    {
        var b = Box(child, 31); b.Background = Paint(false); b.BorderBrush = Rim(); b.BorderThickness = new(1.4);
        return b;
    }
    void Save() { try { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, JsonSerializer.Serialize(cfg)); } catch (Exception e) { MessageBox.Show(e.Message, "Luma Dock"); } }
    Dock(bool testing)
    {
        test = testing; InitMotion(); Title = "Luma Dock"; Setup(this); ShowActivated = false; Width = 1; Height = 1;
        try
        {
            if (File.Exists(file)) cfg = JsonSerializer.Deserialize<Prefs>(File.ReadAllText(file)) ?? new();
            else cfg.Pins = new[] { Path.Combine(GetFolderPath(SpecialFolder.Windows), "explorer.exe"), Path.Combine(GetFolderPath(SpecialFolder.ProgramFiles), "Google", "Chrome", "Application", "chrome.exe"), Path.Combine(GetFolderPath(SpecialFolder.System), "notepad.exe"), Path.Combine(GetFolderPath(SpecialFolder.System), "calc.exe") }.Where(File.Exists).ToList();
        }
        catch { }
        cfg.Size = cfg.Size switch { 24 or 28 or 32 => cfg.Size, 34 => 24, 52 => 32, _ => 28 };
        AllowDrop = true; Drop += (_, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) foreach (var f in files) if (!cfg.Pins.Contains(f, StringComparer.OrdinalIgnoreCase) && new[] { ".lnk", ".exe" }.Contains(Path.GetExtension(f).ToLowerInvariant())) Pin(f); };
        MouseRightButtonUp += (_, e) => { if (!e.Handled) Open("settings"); };
        MouseEnter += (_, _) => { if (hidden) Place(); };
        MouseLeave += (_, _) => shownAt = Environment.TickCount64 - 400;
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (panel == null) return;
            if (launcher != null && e.OriginalSource is DependencyObject src && (src == launcher || launcher.IsAncestorOf(src))) return;
            ClosePanel();
        };
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            hot = Shell.RegisterHotKey(h, 1, 0x4003, 32);
            HwndSource.FromHwnd(h).AddHook((nint hwnd, int msg, nint wp, nint lp, ref bool handled) =>
            { // Keep the flyout active until the dock handles this click.
                if (msg == 0x21 && panel != null) { handled = true; return 3; } // WM_MOUSEACTIVATE, MA_NOACTIVATE
                if (msg == 786) { handled = true; Open("apps"); }
                return 0;
            });
        };
        Closed += (_, _) => { winTap?.Dispose(); StopGuard(); pulse.Stop(); ClosePanel(); Clean(ref blur); if (hot) Shell.UnregisterHotKey(new WindowInteropHelper(this).Handle, 1); };
        Loaded += async (_, _) =>
        {
            var initial = await Task.Run(Shell.Windows); if (!IsLoaded) return; SetGuard(); Refresh(true, initial); if (!test) ConfigureWin(); pulse.Tick += (_, _) => Tick(); pulse.Start();
            try { apps = await ShellJob(() => ExtendApps(Shell.Apps())); foreach (var app in apps.Take(15)) _ = ImageFor(app.Path); } catch { }
            if (page == "apps") ShowApps();
            try { manager = await Manager.RequestAsync(); } catch { }
            if (test) await Test();
        };
    }
    static void Clean(ref nint h) { if (h != 0) Shell.DestroyWindow(h); h = 0; }
    void Tick()
    {
        ticks++; if (voiceClock != null && voice.HasValue) voiceClock.Text = (DateTime.Now - voice.Value).ToString(@"hh\:mm\:ss"); if (time != null) { time.Text = DateTime.Now.ToString("HH:mm"); date.Text = DateTime.Now.ToString("ddd, d MMM").TrimEnd('.'); }
        if (!test && cfg.HideWindows && !hiding && ticks % 5 == 0) SetGuard();
        if (!sliding && ticks % 2 == 0 && panel == null && full == null && !IsMouseOver) Scan();
        if (cfg.AutoHide && full == null && panel == null && !IsMouseOver && !hidden && !test && !sliding && Environment.TickCount64 - shownAt > 1100) Slide(false);
        UpdateTools(); LiveTick();
    }
    void Pin(string path)
    {
        if (cfg.Pins.Contains(path, StringComparer.OrdinalIgnoreCase)) cfg.Pins.RemoveAll(x => string.Equals(x, path, StringComparison.OrdinalIgnoreCase));
        else cfg.Pins.Add(path);
        Save(); ClosePanel(); Refresh(true);
    }
    void Refresh(bool force, List<Entry> snapshot = null)
    {
        var list = (snapshot ?? wins).OrderBy(x => { var i = wins.FindIndex(e => e.Handle == x.Handle); return i < 0 ? int.MaxValue : i; }).ToList(); var key = string.Join(",", list.Select(x => x.Handle).Order());
        var area = Area; if (!force && signature == key && Math.Abs(Left + Width / 2 - (area.Left + area.Width / 2)) < 2 && (hidden || Math.Abs(Top + Height - area.Bottom) < 2)) return;
        bool keepHidden = hidden && !force; centers.Clear(); lenses.Clear(); signature = key; wins = list; bar = Row(); bar.HorizontalAlignment = H.Center;
        int s = cfg.Size;
        var grid = new LauncherGlyph { Width = s, Height = s, UseLayoutRounding = false, SnapsToDevicePixels = false };
        launcher = Btn(grid, () => Open("apps"), s, s, hot ? "Приложения  ·  Ctrl + Alt + Пробел" : "Приложения", cfg.ClearDock ? "Transparent" : "#66050916", s * .30);
        Add(bar, launcher); Lens(launcher);
        var all = cfg.Pins.Select(f => new Entry(Path.GetFileNameWithoutExtension(f), f)).Concat(wins.DistinctBy(x => x.Path).Where(x => !cfg.Pins.Any(p => string.Equals(Target(p), x.Path, StringComparison.OrdinalIgnoreCase)))).ToList();
        int limit = Math.Max(1, Math.Min(16, (int)((Area.Width - 475) / (s + 9))));
        foreach (var entry in all.Take(limit))
        {
            var group = wins.Where(x => string.Equals(x.Path, Target(entry.Path), StringComparison.OrdinalIgnoreCase)).ToList();
            var im = Picture(Target(entry.Path), s); var btn = Btn(im, () =>
            {
                if (group.Count == 0) Shell.Start(entry.Path);
                else if (group.Count == 1) Shell.Focus(group[0].Handle, prior == group[0].Handle);
                else WindowsPage(group);
            }, s + 6, s + 6, entry.Name, "Transparent");
            btn.MouseEnter += (_, _) => prior = Shell.GetForegroundWindow();
            btn.MouseRightButtonUp += (_, e) => { e.Handled = true; ItemMenu(entry, group); };
            Lens(btn, entry.Path); var cell = new Grid(); cell.Children.Add(btn);
            if (group.Count > 0) { var light = Box(null, 3, "White"); light.Width = group.Count > 1 ? 10 : 5; light.Height = 3; light.VerticalAlignment = V.Bottom; light.Margin = new(0, 0, 0, -4); cell.Children.Add(light); }
            Add(bar, cell, 0, 3);
        }
        if (all.Count > limit) Add(bar, Btn(I("\uE712"), () => WindowsPage(all), 32, 36, "Все приложения"));
        Add(bar, new Border { Width = 1, Height = s * .72, Background = C("#55FFFFFF") }, 0, 10);
        Add(bar, Btn(I("\uE8D6", 20), () => Open("music"), 31, 35, "Музыка", "Transparent"), 0, 6);
        AddLive(); var sys = Row(); Add(sys, I(NetworkInterface.GetIsNetworkAvailable() ? "\uE701" : "\uE839", 16)); Add(sys, I("\uE767", 17), 0, 7);
        var discord = wins.FirstOrDefault(x => Path.GetFileName(x.Path).Equals("Discord.exe", StringComparison.OrdinalIgnoreCase));
        if (discord != null)
        {
            voiceClock = T("00:00", 12, true); var call = Btn(voice.HasValue ? voiceClock : I("\uE717", 16), () =>
            {
                Open("discord"); if (panel == null) return; Head("Discord");
                var icon = Picture(discord.Path, 72); icon.HorizontalAlignment = H.Center; Add(body, icon, 30);
                Add(body, Btn(T("Вернуться в Discord", 16, true), () => { ClosePanel(); Shell.Focus(discord.Handle); }, 323, 58, "", "#D51DAD69"), 25);
                var mic = T("Микрофон Windows"); void Check() { Audio(true, v => mic.Text = v.Mute ? "Включить микрофон" : "Выключить микрофон"); }
                Check();
                Add(body, Btn(mic, () => { Audio(true, v => v.Mute = !v.Mute); Check(); }, 323, 52), 12); Sound(); Add(body, T("Микрофон и звук Windows", 13, false, .7), 16);
            }, voice.HasValue ? 68 : 36, 36, voice.HasValue ? "Активность микрофона Discord" : "Discord", cfg.ClearDock ? "Transparent" : voice.HasValue ? "#BB159960" : "#AA5865F2", 18); Add(bar, call, 0, 3);
        }
        var cc = Btn(sys, () => Open("control"), 50, 36, "Центр управления", "Transparent");
        cc.MouseWheel += (_, e) => Audio(false, v => v.MasterVolumeLevelScalar = Math.Clamp(v.MasterVolumeLevelScalar + Math.Sign(e.Delta) * .02f, 0, 1));
        Add(bar, cc);
        var clock = new StackPanel(); time = T(DateTime.Now.ToString("HH:mm"), 13, true); date = T(DateTime.Now.ToString("ddd, d MMM").TrimEnd('.'), 11, false, .82);
        time.HorizontalAlignment = date.HorizontalAlignment = H.Center; Add(clock, time); Add(clock, date);
        Add(bar, Btn(clock, () => Open("calendar"), 66, 36, "Календарь", "Transparent"), 0, 3);
        bar.Measure(new Size(9999, 100)); Width = Math.Ceiling(bar.DesiredSize.Width) + 20; SetSurface();
        if (!keepHidden) Place(); else { Left = area.Left + (area.Width - Width) / 2; Top = area.Bottom - Height; }
    }
}

