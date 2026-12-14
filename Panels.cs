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

partial class Dock
{
    void ClosePanel() { var old = panel; panel = null; page = ""; Clean(ref pblur); old?.Close(); }
    void Open(string which)
    {
        if (page == which) { ClosePanel(); return; }
        ClosePanel(); if (hidden) Place();
        var w = panel = new Window { Owner = this, Width = 368, Height = Math.Min(which switch { "control" => 502, "settings" => 713, "music" => 536, "item" => 340, "discord" => 392, _ => 480 }, Area.Height - 120), Title = "Luma Dock" };
        Setup(w); page = which;
        body = new StackPanel { Margin = new(19, 17, 19, 17) };
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        w.Content = Glass(scroll, 29);
        w.Left = Math.Clamp(Left + (which == "apps" ? 0 : Width - w.Width), Area.Left + 5, Area.Right - w.Width - 5);
        w.Top = Top + Lift - w.Height - 11;
        w.Deactivated += (_, _) => { if (panel == w) ClosePanel(); };
        w.KeyDown += (_, e) => { if (e.Key == Key.Escape) ClosePanel(); };
        w.Show(); w.Activate(); Reveal(w);
        var tr = new TranslateTransform(); body.RenderTransform = tr;
        tr.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, TimeSpan.FromMilliseconds(190)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
        switch (which)
        {
            case "library": Library(); break;
            case "devices": Devices(); break;
            case "audio": Mixer(); break;
            case "timer": TimerPage(); break;
            case "system": PowerMenu(); break;
            case "apps": ShowApps(); break;
            case "calendar": Calendar(DateTime.Today); break;
            case "control": ControlPage(); break;
            case "music": Music(); break;
            case "settings": Settings(); break;
        }
    }
    void Head(string title, string back = "control")
    {
        var row = Row(); Add(row, Btn(I("\uE72B", 15), () => Open(back), 32, 32));
        var t = T(title, 20, true); t.Width = 230; Add(row, t, 0, 12);
        Add(row, Btn(I("\uE711", 13), ClosePanel, 32, 32)); Add(body, row);
    }
    void Run(string path) { ClosePanel(); Shell.Start(path); }
    void ItemMenu(Entry item, List<Entry> group)
    {
        Open("item"); if (panel == null) return; Head("Приложение", "apps");
        var row = Row(); Add(row, Picture(item.Path, 48)); var name = T(item.Name, 17, true); name.Width = 250; Add(row, name, 0, 14); Add(body, row, 22);
        Add(body, Btn(T(cfg.Pins.Contains(item.Path, StringComparer.OrdinalIgnoreCase) ? "Открепить от дока" : "Закрепить в доке"), () => Pin(item.Path), 324, 44), 20);
        Add(body, Btn(T("Открыть новое окно"), () => Run(item.Path), 324, 44), 8);
        foreach (var x in group) EntryRow(x);
    }
    void WindowsPage(List<Entry> entries) { Open("windows"); if (panel == null) return; Head("Окна", "apps"); foreach (var x in entries) EntryRow(x); }
    void EntryRow(Entry x)
    {
        var row = Row(); Add(row, Picture(x.Path, 26)); var title = T(x.Name); title.Width = 262; Add(row, title, 0, 10);
        var b = Btn(row, () => { ClosePanel(); if (x.Handle != 0) Shell.Focus(x.Handle); else Shell.Start(x.Path); }, 320, 44, x.Name);
        b.MouseRightButtonUp += (_, _) => ItemMenu(x, new()); Add(body, b, 7);
    }
    void ShowApps()
    {
        body.Children.Clear(); var row = Row(); Add(row, I("\uE721", 16));
        var input = new TextBox { Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderThickness = new(0), Width = 260, FontSize = 15, VerticalContentAlignment = V.Center };
        var hint = T("Поиск приложений", 15, false, .65); hint.IsHitTestVisible = false;
        var overlay = new Grid(); overlay.Children.Add(hint); overlay.Children.Add(input); Add(row, overlay, 0, 10); row.HorizontalAlignment = H.Center;
        var search = Box(row, 15); search.Height = 43; Add(body, search);
        var tiles = new WrapPanel { Width = 310 }; var sc = new ScrollViewer { Content = tiles, Height = 322, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden };
        Add(body, sc, 10);
        var foot = Row(); Add(foot, Btn(T("Система"), () => Open("system"), 161, 39));
        Add(foot, Btn(I("\uE701"), () => Open("devices"), 45, 39, "Подключения"), 0, 10);
        Add(foot, Btn(I("\uE713"), () => Open("settings"), 45, 39, "Настройки дока"), 0, 8);
        Add(foot, Btn(I("\uE9E9"), () => Open("control"), 45, 39, "Центр управления"), 0, 8); Add(body, foot, 10);
        List<Entry> results = new();
        int generation = 0; async void Filter()
        {
            int version = ++generation; var host = panel; hint.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            results = apps.Where(x => x.Name.Contains(input.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();
            tiles.Children.Clear(); sc.ScrollToTop();
            foreach (var x in results)
            {
                var col = new StackPanel(); var pic = Picture(x.Path, 41); pic.HorizontalAlignment = H.Center; Add(col, pic);
                var name = T(x.Name, 12); name.Width = 94; name.TextAlignment = TextAlignment.Center; Add(col, name, 8);
                var b = Btn(col, () => Run(x.Path), 103, 80, x.Name, "Transparent"); b.MouseRightButtonUp += (_, _) => ItemMenu(x, new()); Add(tiles, b);
                if (tiles.Children.Count % 15 == 0) { await Dispatcher.Yield(DispatcherPriority.Background); if (generation != version || panel != host || page != "apps") return; }
            }
            if (results.Count == 0) Add(tiles, T(apps.Count == 0 ? "Загрузка…" : "Ничего не найдено"), 20);
        }
        input.TextChanged += (_, _) => Filter(); input.KeyDown += (_, e) => { if (e.Key == Key.Enter && results.Count > 0) Run(results[0].Path); }; Filter(); input.Focus();
    }
    TextBlock calendarTime;
    void Calendar(DateTime month)
    {
        body.Children.Clear(); Head("Календарь"); var now = DateTime.Now;
        calendarTime = T(now.ToString("HH:mm"), 42, true); Add(body, calendarTime, 10); Add(body, T(now.ToString("dddd, d MMMM"), 15, false, .8));
        var nav = Row(); var title = T(CultureInfo.CurrentCulture.TextInfo.ToTitleCase(month.ToString("MMMM yyyy")), 17, true); title.Width = 248; Add(nav, title);
        foreach (int n in new[] { -1, 1 }) Add(nav, Btn(I(n < 0 ? "\uE76B" : "\uE76C", 13), () => Calendar(month.AddMonths(n)), 32, 32), 0, 5);
        Add(body, nav, 16); var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 7, Rows = 7, Height = 220 };
        var first = new DateTime(month.Year, month.Month, 1); var start = first.AddDays(-((int)first.DayOfWeek + 6) % 7);
        for (int i = -7; i < 42; i++)
        {
            var day = start.AddDays(i); var t = T(i < 0 ? "Пн Вт Ср Чт Пт Сб Вс".Split()[i + 7] : day.Day.ToString(), 13, i < 0 || day == now.Date, i < 0 ? .65 : day.Month == month.Month ? 1 : .32); t.HorizontalAlignment = H.Center;
            var cell = Box(t, 15, i >= 0 && day == now.Date ? "#418AFF" : "Transparent"); cell.Width = 31; grid.Children.Add(cell);
        }
        Add(body, grid, 6); Add(body, Btn(T("Сегодня"), () => Calendar(DateTime.Now), 324, 36), 6);
    }
}
