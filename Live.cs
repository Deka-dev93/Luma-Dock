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

using System.Net.Http;
using System.Text.RegularExpressions;
partial class Dock
{
    string song = "", singer = "", outputName = "", lastArt = "";
    BitmapImage cover;
    bool playing, reading, headset;
    TextBlock remaining, nowPlaying, studioClock, lyric, fullTitle, fullArtist, remotePlay;
    Window full;
    Border liveCover, album;
    Image wallpaper;
    DateTime? voice;
    List<(double sec, string text)> lines = new();
    void AddLive()
    {
        if (!cfg.Live) return;
        if (end != null) { remaining = T((end.Value - DateTime.Now).ToString(@"mm\:ss"), 13, true); Add(bar, Btn(remaining, () => Open("timer"), 58, 34, "Таймер", cfg.ClearDock ? "Transparent" : "#994F381A", 17), 0, 3); }
        if (headset) Add(bar, Btn(I("\uE95B", 17), () => Open("devices"), 33, 34, outputName, "Transparent"), 0, 2);
        if (playing && Area.Width > 950)
        {
            var r = Row(); liveCover = Box(null, 9); liveCover.Width = liveCover.Height = 26; Add(r, liveCover);
            nowPlaying = T(song, 12, true); nowPlaying.Width = 74; Add(r, nowPlaying, 0, 6); Add(bar, Btn(r, () => Open("music"), 116, 34, song, cfg.ClearDock ? "Transparent" : "#22000000", 18), 0, 3); SyncArt();
        }
    }
    void SyncArt()
    {
        if (liveCover != null && liveCover.Tag != cover) { liveCover.Tag = cover; liveCover.Background = cover == null ? C("#476287") : new ImageBrush(cover) { Stretch = Stretch.UniformToFill }; }
        if (nowPlaying != null) nowPlaying.Text = song;
        if (full == null) return;
        wallpaper.Source = cover; if (album.Tag != cover || album.Background == Brushes.Transparent) { album.Tag = cover; album.Background = cover == null ? C("#655398") : new ImageBrush(cover) { Stretch = Stretch.UniformToFill }; }
        fullTitle.Text = song.Length == 0 ? "Музыка" : song; fullArtist.Text = singer; remotePlay.Text = playing ? "\uE769" : "\uE768";
    }
    static (string name, bool headset, bool mic) DevicesNow()
    {
        try
        {
            using var en = new MMDeviceEnumerator(); using var dev = en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); string name = dev.FriendlyName; bool active = false;
            try
            {
                using var input = en.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications); var sessions = input.AudioSessionManager.Sessions;
                for (int i = 0; i < sessions.Count; i++) { using var s = sessions[i]; if ((int)s.State != 1) continue; using var p = Process.GetProcessById((int)s.GetProcessID); if (p.ProcessName.StartsWith("Discord", StringComparison.OrdinalIgnoreCase)) { active = true; break; } }
            }
            catch { }
            return (name, Regex.IsMatch(name, "науш|гарнит|head|airpods|buds", RegexOptions.IgnoreCase), active);
        }
        catch { return ("", false, false); }
    }
    async void LiveTick()
    {
        if (remaining != null && end != null) remaining.Text = (end.Value - DateTime.Now).ToString(@"mm\:ss");
        if (reading) return; reading = true;
        try
        {
            bool was = playing, had = headset, call = voice.HasValue;
            if (ticks % 5 == 1) { var d = await Task.Run(DevicesNow); headset = d.headset; outputName = d.name; if (d.mic) voice ??= DateTime.Now; else voice = null; }
            var session = manager?.GetCurrentSession();
            playing = session?.GetPlaybackInfo()?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (session == null) { song = singer = lastArt = ""; cover = null; lines.Clear(); }
            else if (ticks % 3 == 1 || was != playing || full != null && song == "")
            {
                var meta = await session.TryGetMediaPropertiesAsync(); song = meta.Title ?? ""; singer = meta.Artist ?? "";
                string key = song + "|" + singer;
                if (key != lastArt)
                {
                    lastArt = key; lines.Clear(); cover = null; if (lyric != null) lyric.Text = "";
                    if (meta.Thumbnail != null)
                    {
                        using var random = await meta.Thumbnail.OpenReadAsync(); using var stream = random.AsStreamForRead();
                        var img = await Task.Run(() => Decode(stream)); cover = img;
                    }
                }
            }
            if (page == "control" && liveTitle != null) { liveTitle.Text = song.Length == 0 ? "Музыка" : song; liveSub.Text = singer.Length == 0 ? "Открыть плеер" : singer; }
            if (was != playing || had != headset || call != voice.HasValue) signature = null;
            if (full != null)
            {
                studioClock.Text = DateTime.Now.ToString("HH:mm");
                if (lines.Count > 0 && session != null)
                {
                    var timeline = session.GetTimelineProperties(); double pos = timeline.Position.TotalSeconds; if (playing) pos += Math.Max(0, (DateTimeOffset.Now - timeline.LastUpdatedTime).TotalSeconds);
                    lyric.Text = lines.LastOrDefault(x => x.sec <= pos + .3).text ?? "";
                }
            }
            SyncArt();
        }
        catch { }
        finally { reading = false; }
    }
    void Library()
    {
        body.Children.Clear(); Head("Плейлисты", "music");
        Add(body, T("Скопируйте ссылку на плейлист Spotify", 14, false, .8), 18);
        var label = new TextBox { FontSize = 15, Background = Brushes.Transparent, Foreground = Brushes.White, CaretBrush = Brushes.White, BorderThickness = new(0), Padding = new(14, 11, 14, 11), Text = "Мой плейлист", MaxLength = 60 };
        label.GotFocus += (_, _) => label.SelectAll(); Add(body, Box(label), 12);
        var note = T("", 12, false, .85);
        Add(body, Btn(T("+   Добавить из буфера", 14, true), () =>
        {
            try
            {
                var url = Clipboard.GetText().Trim();
                if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" || u.Host != "open.spotify.com" || !Regex.IsMatch(u.AbsolutePath, @"^/(intl-[a-z]+/)?playlist/[a-zA-Z0-9]+/?$")) { note.Text = "Нужна ссылка open.spotify.com/playlist/…"; return; }
                cfg.Lists["https://open.spotify.com" + u.AbsolutePath] = label.Text.Trim().Length > 0 ? label.Text.Trim() : "Spotify"; Save(); Library();
            }
            catch { note.Text = "Не удалось прочитать буфер обмена"; }
        }, 324, 44, "", "#B41A9D58", 22), 9);
        Add(body, note, 7);
        foreach (var kv in cfg.Lists) { var row = Row(); var t = T(kv.Value, 14, true); t.MaxWidth = 241; Add(row, Btn(t, () => Run(kv.Key), 269, 45)); Add(row, Btn(I("\uE74D", 15), () => { cfg.Lists.Remove(kv.Key); Save(); Library(); }, 45, 45, "Удалить"), 0, 10); Add(body, row, 9); }
    }
    async void Lyrics()
    {
        if (song == "" || singer == "") { lyric.Text = "Не удалось определить трек и исполнителя"; return; }
        var key = lastArt; var view = lyric; view.Text = "Ищем текст…";
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(9), MaxResponseContentBufferSize = 1024 * 1024 }; client.DefaultRequestHeaders.UserAgent.ParseAdd("LumaDock/0.2");
            using var json = JsonDocument.Parse(await client.GetStringAsync("https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(singer) + "&track_name=" + Uri.EscapeDataString(song)));
            if (key != lastArt || view != lyric) return; string raw = json.RootElement.GetProperty("syncedLyrics").GetString() ?? "";
            lines.Clear(); foreach (Match m in Regex.Matches(raw, @"\[(\d+):(\d+(?:\.\d+)?)\](.*)"))
                lines.Add((int.Parse(m.Groups[1].Value) * 60 + double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture), m.Groups[3].Value.Trim()));
            view.Text = lines.Count == 0 ? "Синхронный текст недоступен" : "♪";
        }
        catch { if (key == lastArt) view.Text = "Текст недоступен"; }
    }
    void Theater()
    {
        ClosePanel(); if (full != null) { full.Activate(); return; }
        var screen = ScreenInfo.full; var w = full = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Topmost = true, Left = screen.X, Top = screen.Y, Width = screen.Width, Height = screen.Height, Background = C("#141629"), Title = "Luma Music" };
        w.Closed += (_, _) => { full = null; lines.Clear(); wallpaper = null; album = null; lyric = null; }; w.KeyDown += (_, e) => { if (e.Key == Key.Escape) w.Close(); else if (e.Key == Key.Space) { e.Handled = true; Media(0); } };
        var root = new Grid(); w.Content = root; wallpaper = new Image { Stretch = Stretch.UniformToFill, Opacity = .48, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 85 }, RenderTransformOrigin = new(.5, .5), RenderTransform = new ScaleTransform(1.23, 1.23) }; root.Children.Add(wallpaper);
        var stack = new StackPanel { HorizontalAlignment = H.Center, VerticalAlignment = V.Center }; var view = new Viewbox { StretchDirection = StretchDirection.DownOnly, Child = stack, Margin = new(44) }; root.Children.Add(view);
        studioClock = T(DateTime.Now.ToString("HH:mm"), 76, true); studioClock.HorizontalAlignment = H.Center; Add(stack, studioClock);
        album = Box(null, 44); album.Width = album.Height = 310; album.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 45, Opacity = .34, ShadowDepth = 12 }; Add(stack, album, 24);
        fullTitle = T("", 30, true); fullArtist = T("", 20, false, .79); lyric = T("", 25, true);
        foreach (var t in new[] { fullTitle, fullArtist, lyric }) { t.Width = 850; t.TextAlignment = TextAlignment.Center; Add(stack, t, t == fullArtist ? 4 : 18); }
        var row = Row(); row.HorizontalAlignment = H.Center; remotePlay = I("\uE768", 30);
        Add(row, Btn(I("\uE892", 25), () => Media(-1), 70, 70, "", "Transparent")); Add(row, Btn(remotePlay, () => Media(0), 78, 78, "", "#46FFFFFF", 39), 0, 20); Add(row, Btn(I("\uE893", 25), () => Media(1), 70, 70, "", "Transparent"), 0, 20); Add(stack, row, 17);
        var fetch = Btn(T("Текст  ·  LRCLIB"), Lyrics, 155, 42, "Отправить название и исполнителя в LRCLIB"); fetch.HorizontalAlignment = H.Left; fetch.VerticalAlignment = V.Top; Add(root, fetch, 27, 28);
        var exit = Btn(I("\uE711", 17), w.Close, 44, 44, "Esc", "#35FFFFFF", 22); exit.HorizontalAlignment = H.Right; exit.VerticalAlignment = V.Top; exit.Margin = new(0, 27, 28, 0); root.Children.Add(exit);
        SyncArt(); w.Show(); w.Activate(); LiveTick();
    }
}
