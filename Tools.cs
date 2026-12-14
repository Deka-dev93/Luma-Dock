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
partial class Dock
{
    Manager manager;
    DateTime? end;
    TextBlock timer, track, artist, play;
    Border art;
    bool busy;
    static bool Audio(bool mic, Action<AudioEndpointVolume> act)
    {
        try { using var devices = new MMDeviceEnumerator(); using var dev = devices.GetDefaultAudioEndpoint(mic ? DataFlow.Capture : DataFlow.Render, mic ? Role.Communications : Role.Multimedia); act(dev.AudioEndpointVolume); return true; } catch { return false; }
    }
    void Sound()
    {
        var r = Row(); var mute = I("\uE767", 18); var slider = Box(null, 12); slider.Width = 215; slider.Height = 23; slider.Cursor = Cursors.Hand;
        var fill = new GradientStop(Colors.White, 0); var empty = new GradientStop(Color.FromArgb(65, 255, 255, 255), 0);
        slider.Background = new LinearGradientBrush(new GradientStopCollection { new(Colors.White, 0), fill, empty, new(empty.Color, 1) }, 0);
        var count = T("", 13, true); count.Width = 42;
        void Sync() { if (!Audio(false, v => { fill.Offset = empty.Offset = v.MasterVolumeLevelScalar; count.Text = Math.Round(fill.Offset * 100) + "%"; mute.Text = v.Mute ? "\uE74F" : "\uE767"; })) { count.Text = "—"; slider.IsEnabled = false; } }
        Sync(); Add(r, Btn(mute, () => { Audio(false, v => v.Mute = !v.Mute); Sync(); }, 36, 36, "Звук", "Transparent"));
        void Set(double val) { val = Math.Clamp(val, 0, 1); Audio(false, v => { v.MasterVolumeLevelScalar = (float)val; v.Mute = false; }); count.Text = Math.Round(val * 100) + "%"; fill.Offset = empty.Offset = val; mute.Text = "\uE767"; }
        slider.MouseLeftButtonDown += (_, e) => { slider.CaptureMouse(); Set(e.GetPosition(slider).X / 215); };
        slider.MouseMove += (_, e) => { if (slider.IsMouseCaptured) Set(e.GetPosition(slider).X / 215); };
        slider.MouseLeftButtonUp += (_, _) => slider.ReleaseMouseCapture();
        slider.MouseWheel += (_, e) => { Set(fill.Offset + .02 * Math.Sign(e.Delta)); e.Handled = true; };
        Add(r, slider, 0, 6); Add(r, count, 0, 10); r.HorizontalAlignment = H.Center; var b = Box(r, 18); b.Height = 52; Add(body, b, 14);
    }
    void UpdateTools()
    {
        if (page == "calendar" && calendarTime != null) calendarTime.Text = DateTime.Now.ToString("HH:mm");
        if (end.HasValue && end <= DateTime.Now) { end = null; signature = null; System.Media.SystemSounds.Exclamation.Play(); MessageBox.Show(this, "Время вышло", "Luma Dock"); }
        if ((page == "timer" || page == "control") && timer != null) timer.Text = end.HasValue ? (end.Value - DateTime.Now).ToString(@"mm\:ss") : "00:00";
        if (page == "music") ReadMusic();
    }
    void Music()
    {
        Head("Музыка");
        art = Box(I("\uE8D6", 64), 30); art.Width = art.Height = 166; art.Cursor = Cursors.Hand; art.ToolTip = "На весь экран"; art.MouseLeftButtonUp += (_, _) => Theater(); art.Background = new LinearGradientBrush(Color.FromRgb(251, 127, 107), Color.FromRgb(105, 65, 215), 55); Add(body, art, 14);
        track = T("Нет активного трека", 19, true); artist = T("Запустите музыку в плеере", 14, false, .7);
        track.TextAlignment = artist.TextAlignment = TextAlignment.Center;
        Add(body, track, 10); Add(body, artist, 3);
        var row = Row(); row.HorizontalAlignment = H.Center; play = I("\uE768", 23); play.Foreground = C("#182035");
        Add(row, Btn(I("\uE892", 22), () => Media(-1), 52, 52, "Назад", "Transparent"));
        Add(row, Btn(play, () => Media(0), 60, 60, "Пауза / воспроизведение", "#F5FFFFFF", 30), 0, 24);
        Add(row, Btn(I("\uE893", 22), () => Media(1), 52, 52, "Далее", "Transparent"), 0, 24); Add(body, row, 16); Sound(); var links = Row(); Add(links, Btn(T("Плейлисты", 13, true), () => Open("library"), 155, 37)); Add(links, Btn(T("На весь экран", 13, true), Theater, 155, 37), 0, 11); Add(body, links, 10);
        var clips = Btn(T("Найти клип на YouTube  ↗", 12), () => { if (song.Length > 0) Run("https://www.youtube.com/results?search_query=" + Uri.EscapeDataString(song + " " + singer + " official video")); }, 322, 29, "Открыть поиск по названию и исполнителю", "Transparent"); Add(body, clips, 2); ReadMusic();
    }
    async void Media(int n) { try { var s = manager?.GetCurrentSession(); if (s == null) return; if (n == 0) await s.TryTogglePlayPauseAsync(); else if (n > 0) await s.TrySkipNextAsync(); else await s.TrySkipPreviousAsync(); ReadMusic(); } catch { } }
    async void ReadMusic()
    {
        if (busy || page != "music" || art == null) return; busy = true; var target = art;
        try
        {
            var session = manager?.GetCurrentSession();
            if (session == null) { track.Text = "Нет активного трека"; artist.Text = "Запустите музыку в плеере"; art.Child = I("\uE8D6", 64); art.Tag = null; play.Text = "\uE768"; return; }
            play.Text = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing ? "\uE769" : "\uE768";
            var meta = await session.TryGetMediaPropertiesAsync(); if (target != art || page != "music") return;
            track.Text = meta.Title; artist.Text = meta.Artist;
            string key = meta.Title + "|" + meta.Artist;
            if (target.Tag as string == key) return;
            target.Child = I("\uE8D6", 64); target.Tag = key;
            if (meta.Thumbnail == null) return;
            using var random = await meta.Thumbnail.OpenReadAsync(); using var stream = random.AsStreamForRead();
            var img = await Task.Run(() => Decode(stream));
            target.Child = Box(null, 29); ((Border)target.Child).Background = new ImageBrush(img) { Stretch = Stretch.UniformToFill };
        }
        catch { }
        finally { busy = false; }
    }
    async Task Test()
    {
        try
        {
            await SlideTest(); await TestWin(); bool original = cfg.ClearDock;
            cfg.ClearDock = true;
            Refresh(true);
            await Task.Delay(350);
            if (blur != 0 || surface.Stroke != null || surface.Fill is not SolidColorBrush clear || clear.Color.A > 1 || !launcher.IsLoaded) throw new Exception("Прозрачность панели");
            var clearShot = new RenderTargetBitmap((int)Width * 2, (int)Height * 2, 192, 192, PixelFormats.Pbgra32);
            clearShot.Render(this);
            var capture = new PngBitmapEncoder(); capture.Frames.Add(BitmapFrame.Create(clearShot));
            using (var file = File.Create("transparent.png")) capture.Save(file);
            var timings = new List<double>(); for (int i = 0; i < 4; i++)
            {
                var watch = Stopwatch.StartNew();
                launcher.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent });
                launcher.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                if (i % 2 == 0) { panel?.UpdateLayout(); timings.Add(watch.Elapsed.TotalMilliseconds); }
                await Task.Delay(275);
                if (i % 2 == 0 ? page != "apps" || panel == null : panel != null || page != "") throw new Exception($"Start toggle {i}");
            }
            cfg.ClearDock = false;
            Refresh(true);
            if (surface.Stroke == null) throw new Exception("Стеклянный режим");
            cfg.ClearDock = original;
            Refresh(true);
            foreach (string p in new[] { "dock", "apps", "control", "timer", "devices", "audio", "system", "library", "music", "calendar", "settings" })
            {
                if (p != "dock") Open(p); await Task.Delay(390);
                if (p != "dock" && panel == null) throw new Exception("Панель не открылась: " + p); Window w = panel ?? this; w.UpdateLayout();
                var bmp = new RenderTargetBitmap((int)w.Width * 2, (int)w.Height * 2, 192, 192, PixelFormats.Pbgra32);
                bmp.Render(w); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp)); using var fs = File.Create(p + ".png"); png.Save(fs);
            }
            ClosePanel(); StartTimer(5); cfg.Zoom = true; hoverTest = true; targetX = 154; Motion(); await Task.Delay(420);
            if (amount < .9 || remaining == null || !remaining.IsLoaded) throw new Exception("Проверка анимации и таймера");
            var snapshot = new RenderTargetBitmap((int)Width * 2, (int)Height * 2, 192, 192, PixelFormats.Pbgra32);
            snapshot.Render(this); var saved = new PngBitmapEncoder(); saved.Frames.Add(BitmapFrame.Create(snapshot)); using (var dest = File.Create("hover.png")) saved.Save(dest);
            hoverTest = false; end = null; Motion(); Refresh(true); Theater(); await Task.Delay(420); if (full?.IsVisible != true) throw new Exception("Music"); full.Close();
            await TestGuard(); string trays = Environment.GetCommandLineArgs().Contains("--check-bars") ? await VerifyTrays() : "skipped"; File.WriteAllText("result.txt", $"winTest={winTap?.Active} trays={trays} slide=ok transparent=ok glass=ok mockGuard=ok openMs={string.Join("/", timings)} height={DockHeight} toggle=ok monitors={Displays().Count} wave=ok timer=ok screens=12 apps={apps.Count} windows={wins.Count} blur={blur != 0} media={manager != null}");
        }
        catch (Exception e) { File.WriteAllText("result.txt", e.ToString()); }
        finally { Close(); }
    }
}


