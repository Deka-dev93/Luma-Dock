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

using System.Collections.Concurrent;
partial class Dock
{
    static readonly BlockingCollection<Action> work = new();
    static Dock()
    {
        var worker = new Thread(() => { foreach (var task in work.GetConsumingEnumerable()) task(); }) { IsBackground = true, Name = "Shell icons", Priority = ThreadPriority.BelowNormal };
        worker.SetApartmentState(ApartmentState.STA); worker.Start();
    }
    static Task<T> ShellJob<T>(Func<T> func)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        work.Add(() => { try { completion.SetResult(func()); } catch (Exception e) { completion.SetException(e); } }); return completion.Task;
    }
    readonly Dictionary<string, Task<ImageSource>> images = new(StringComparer.OrdinalIgnoreCase);
    Task<ImageSource> ImageFor(string path)
    {
        if (!images.TryGetValue(path, out var task)) images[path] = task = ShellJob(() => Shell.Icon(Target(path)));
        return task;
    }
    FrameworkElement Picture(string path, double size)
    {
        var icon = new Image { Width = size, Height = size, Stretch = Stretch.Uniform };
        var grid = new Grid { Width = size, Height = size };
        var placeholder = I("\uE8A5", size * .72); grid.Children.Add(placeholder); grid.Children.Add(icon);
        async void Load()
        {
            try { var image = await ImageFor(path); if (image != null) { icon.Source = image; placeholder.Visibility = Visibility.Collapsed; } } catch { }
        }
        Load(); return grid;
    }
    bool scanning;
    async void Scan()
    {
        if (scanning) return; scanning = true;
        try
        {
            var list = await Task.Run(Shell.Windows);
            if (!sliding && IsLoaded && panel == null && full == null && !IsMouseOver) Refresh(false, list);
        }
        catch (Exception e) { Debug.WriteLine(e); }
        finally { scanning = false; }
    }
    static BitmapImage Decode(Stream stream)
    {
        var img = new BitmapImage(); img.BeginInit(); img.DecodePixelWidth = 720; img.CacheOption = BitmapCacheOption.OnLoad; img.StreamSource = stream; img.EndInit(); img.Freeze(); return img;
    }
}
