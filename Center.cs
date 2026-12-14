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
using System.Runtime.InteropServices;
using Windows.Devices.Radios;
using Windows.Devices.Enumeration;
using Windows.Devices.Bluetooth;

partial class Dock
{
    [StructLayout(LayoutKind.Sequential)] struct Bounds { public int x, y, r, b; }
    [StructLayout(LayoutKind.Sequential)] struct MI { public int size; public Bounds full, work; public int flags; }
    delegate bool Visit(nint h, nint dc, nint rect, nint l);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint h, nint clip, Visit cb, nint data);
    [DllImport("user32.dll")] static extern bool GetMonitorInfoW(nint h, ref MI info);
    List<(nint id, Rect work, Rect full)> Displays()
    {
        var result = new List<(nint, Rect, Rect)>();
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Rect To(Bounds b) => new(b.x / scale, b.y / scale, (b.r - b.x) / scale, (b.b - b.y) / scale);
        EnumDisplayMonitors(0, 0, (h, dc, r, l) => { MI m = new() { size = Marshal.SizeOf<MI>() }; if (GetMonitorInfoW(h, ref m)) { var item = (h, To(m.work), To(m.full)); if (m.flags == 1) result.Insert(0, item); else result.Add(item); } return true; }, 0);
        if (result.Count == 0) result.Add((0, SystemParameters.WorkArea, SystemParameters.WorkArea)); return result;
    }
    (nint id, Rect work, Rect full) ScreenInfo { get { var list = Displays(); return list[Math.Clamp(cfg.MonitorIndex, 0, list.Count - 1)]; } }
    Rect Area
    {
        get
        {
            var s = ScreenInfo;
            if (!hiding || test) return s.work;
            var a = s.work;
            if (s.full.Bottom > a.Bottom) a.Height = s.full.Bottom - a.Top;
            return a;
        }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Physical { public nint handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string name; }
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(nint h, out uint count);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(nint h, uint n, [Out] Physical[] physical);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint n, Physical[] physical);
    [DllImport("dxva2.dll")] static extern bool GetMonitorBrightness(nint h, out uint min, out uint current, out uint max);
    [DllImport("dxva2.dll")] static extern bool SetMonitorBrightness(nint h, uint value);
    static int Bright(nint screen, int value = -1)
    {
        try
        {
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(screen, out uint n) || n == 0) return -1;
            var p = new Physical[n]; if (!GetPhysicalMonitorsFromHMONITOR(screen, n, p)) return -1;
            try
            {
                var h = p[0].handle; if (!GetMonitorBrightness(h, out uint min, out uint current, out uint max) || max <= min) return -1;
                if (value < 0) return (int)(100 * (current - min) / (max - min));
                return SetMonitorBrightness(h, min + (uint)((max - min) * value / 100)) ? value : -1;
            }
            finally { DestroyPhysicalMonitors(n, p); }
        }
        catch { return -1; }
    }
    Border Capsule(string glyph, string label, Action action, int width = 157, string tint = "#28FFFFFF")
    {
        var row = Row(); var badge = Box(I(glyph, 16), 17, tint); badge.Width = badge.Height = 33; Add(row, badge);
        var t = T(label, 13, true); t.Width = width - 59; Add(row, t, 0, 9); return Btn(row, action, width, 51, "", "#1CFFFFFF", 23);
    }
    TextBlock liveTitle, liveSub;
    Border mini;
    async void ControlPage()
    {
        body.Children.Clear(); Head("Пункт управления", "apps");
        var links = new StackPanel();
        Add(links, Capsule("\uE701", "Wi-Fi", () => Open("devices"), 157, "#2286FE"));
        Add(links, Capsule("\uE702", "Bluetooth", () => Open("devices"), 157, "#2286FE"), 7);
        var row = Row(); Add(row, links);
        var music = new StackPanel(); liveTitle = T(song.Length == 0 ? "Музыка" : song, 13, true); liveTitle.Width = 130;
        liveSub = T(singer.Length == 0 ? "Открыть плеер" : singer, 11, false, .75); liveSub.Width = 130;
        Add(music, liveTitle); Add(music, liveSub, 1);
        var transport = Row(); foreach (int n in new[] { -1, 0, 1 }) Add(transport, Btn(I(n < 0 ? "\uE892" : n > 0 ? "\uE893" : playing ? "\uE769" : "\uE768", n == 0 ? 20 : 14), () => Media(n), 42, 36, "", "Transparent"));
        Add(music, transport, 8); mini = Btn(music, () => Open("music"), 157, 109, "Плеер", "#47615F97", 23); Add(row, mini, 0, 10); Add(body, row, 14);
        var strip = Row(); var icon = I("\uE706"); var gauge = Box(null, 12); gauge.Width = 212; gauge.Height = 22; gauge.Cursor = Cursors.Hand; var status = T("···", 12, true); status.Width = 42;
        Add(strip, Btn(icon, () => Run("ms-settings:display"), 36, 36, "Экран", "Transparent")); Add(strip, gauge, 0, 6); Add(strip, status, 0, 10); strip.HorizontalAlignment = H.Center;
        var back = Box(strip, 20); back.Height = 49; Add(body, back, 11); Sound();
        bool mute = false; bool mic = Audio(true, v => mute = v.Mute);
        row = Row(); Add(row, Capsule(mute ? "\uE74F" : "\uE720", !mic ? "Нет входа" : mute ? "Вкл. микро" : "Выкл. микро", () => { Audio(true, v => v.Mute = !v.Mute); ControlPage(); }, 157, mute ? "#E45753" : "#4478BFFF"));
        Add(row, Capsule("\uE9E9", "Микшер", () => Open("audio")), 0, 10); Add(body, row, 11);
        row = Row(); Add(row, Capsule("\uE916", "Таймер", () => Open("timer"), 157, "#E99431")); Add(row, Capsule("\uE8EA", "Телефон", Phone), 0, 10); Add(body, row, 8);
        row = Row(); Add(row, Capsule("\uE787", "Календарь", () => Open("calendar"))); Add(row, Capsule("\uE713", "Настройки", () => Open("settings")), 0, 10); Add(body, row, 8);
        var id = ScreenInfo.id;
        int level = await Task.Run(() => Bright(id)); if (!gauge.IsLoaded) return;
        void Display()
        {
            if (level < 0) { status.Text = "Экран"; gauge.Child = T("  Настройки яркости", 12); return; }
            status.Text = level + "%"; var brush = new LinearGradientBrush(); brush.StartPoint = new(0, 0); brush.EndPoint = new(1, 0); brush.GradientStops.Add(new(Colors.White, level / 100d)); brush.GradientStops.Add(new(Colors.Transparent, level / 100d)); gauge.Background = brush;
        }
        Display(); gauge.MouseLeftButtonDown += (_, e) => { if (level < 0) { Run("ms-settings:display"); return; } gauge.CaptureMouse(); level = (int)Math.Clamp(e.GetPosition(gauge).X / 2.12, 1, 100); Display(); };
        gauge.MouseMove += (_, e) => { if (gauge.IsMouseCaptured) { level = (int)Math.Clamp(e.GetPosition(gauge).X / 2.12, 1, 100); Display(); } };
        gauge.MouseLeftButtonUp += async (_, _) => { if (!gauge.IsMouseCaptured) return; gauge.ReleaseMouseCapture(); int value = level; level = await Task.Run(() => Bright(id, value)); Display(); };
    }
    void Phone() { Run(@"shell:AppsFolder\Microsoft.YourPhone_8wekyb3d8bbwe!App"); }
    void TimerPage()
    {
        body.Children.Clear(); Head("Таймер");
        timer = T("", 46, true); timer.HorizontalAlignment = H.Center; Add(body, timer, 37); UpdateTools();
        var row = Row(); foreach (int m in new[] { 1, 5, 15, 25 }) Add(row, Btn(T(m + " мин", 13), () => StartTimer(m), 75, 42), 0, m == 1 ? 0 : 8); Add(body, row, 28);
        var pick = new Slider { Minimum = 1, Maximum = 59, Value = 10, TickFrequency = 1, IsSnapToTickEnabled = true, IsMoveToPointEnabled = true };
        Add(body, pick, 25); var title = T("Начать  ·  10 мин", 15, true); pick.ValueChanged += (_, _) => title.Text = $"Начать  ·  {pick.Value} мин";
        Add(body, Btn(title, () => StartTimer((int)pick.Value), 324, 49, "", "#BD19AC67", 24), 20);
        Add(body, Btn(T("Остановить"), () => { end = null; UpdateTools(); Refresh(true); }, 324, 46, "", "#44DE5252", 23), 11);
    }
    void StartTimer(int minutes) { end = DateTime.Now.AddMinutes(minutes); UpdateTools(); Refresh(true); }
    void Mixer()
    {
        body.Children.Clear(); Head("Микшер"); Sound();
        Add(body, Btn(T("Выходы и входы Windows"), () => Run("ms-settings:sound"), 324, 42), 12);
        try
        {
            using var devices = new MMDeviceEnumerator(); using var dev = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            Add(body, T(dev.FriendlyName, 13, true, .8), 16); var sessions = dev.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++)
            {
                using var session = sessions[i]; uint pid = session.GetProcessID;
                string label = "Системные звуки"; try { if (pid > 0) { using var proc = Process.GetProcessById((int)pid); label = proc.ProcessName; } } catch { continue; }
                var slider = new Slider { Minimum = 0, Maximum = 1, Value = session.SimpleAudioVolume.Volume, IsMoveToPointEnabled = true };
                slider.ValueChanged += (_, _) => SetMix(pid, (float)slider.Value);
                Add(body, T(label, 14, true), 14); Add(body, slider, 4);
            }
            foreach (var output in devices.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (output)
                {
                    var name = output.FriendlyName; string id = output.ID; if (!name.Contains("Sonar", StringComparison.OrdinalIgnoreCase)) continue;
                    var slide = new Slider { Minimum = 0, Maximum = 1, Value = output.AudioEndpointVolume.MasterVolumeLevelScalar, IsMoveToPointEnabled = true };
                    slide.ValueChanged += (_, _) => { try { using var d = new MMDeviceEnumerator(); using var endpoint = d.GetDevice(id); endpoint.AudioEndpointVolume.MasterVolumeLevelScalar = (float)slide.Value; } catch { } };
                    Add(body, T(name, 13, true), 14); Add(body, slide, 4);
                }
            }
        }
        catch { Add(body, T("Микшер устройства недоступен"), 10); }
    }
    void SetMix(uint pid, float level)
    {
        try
        {
            using var devices = new MMDeviceEnumerator(); using var dev = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); var sessions = dev.AudioSessionManager.Sessions;
            for (int i = 0; i < sessions.Count; i++) { using var s = sessions[i]; if (s.GetProcessID == pid) s.SimpleAudioVolume.Volume = level; }
        }
        catch { }
    }
    async void Devices()
    {
        body.Children.Clear(); Head("Подключения"); var here = body;
        Add(body, Capsule("\uE701", "Сети Wi-Fi", () => Run("ms-availablenetworks:"), 324, "#2286FE"), 15);
        Add(body, Capsule("\uE702", "Устройства Bluetooth", () => Run("ms-settings:bluetooth"), 324, "#2286FE"), 9);
        Add(body, Capsule("\uE95B", "Выбор аудиовыхода", () => Run("ms-settings:sound"), 324), 9);
        try
        {
            var radios = await Radio.GetRadiosAsync(); if (here != body) return;
            foreach (var r in radios.Where(x => x.Kind == RadioKind.Bluetooth || x.Kind == RadioKind.WiFi))
            {
                var text = T("", 14, true); void Status() { text.Text = (r.Kind == RadioKind.WiFi ? "Wi-Fi" : "Bluetooth") + (r.State == RadioState.On ? "   ·   Выключить" : "   ·   Включить"); }
                Status(); Add(body, Btn(text, async () => { try { if (await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed && await r.SetStateAsync(r.State == RadioState.On ? RadioState.Off : RadioState.On) == RadioAccessStatus.Allowed) { await Task.Delay(500); Status(); return; } } catch { } Run(r.Kind == RadioKind.WiFi ? "ms-settings:network-wifi" : "ms-settings:bluetooth"); }, 324, 42), 10);
            }
            var info = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), new[] { "System.Devices.BatteryLife" }); if (here != body) return;
            Add(body, T("Подключено по Bluetooth", 14, true, .8), 18);
            if (info.Count == 0) Add(body, T("Нет подключённых устройств", 13, false, .7), 10);
            foreach (var dev in info) { dev.Properties.TryGetValue("System.Devices.BatteryLife", out object battery); Add(body, T(dev.Name + (battery == null ? "" : "   ·   " + battery + "%")), 12); }
        }
        catch { if (here == body) Add(here, T("Управление доступно в параметрах Windows", 13), 16); }
    }
}
