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
    bool firstShow = true, sliding;
    int slideId;
    long shownAt;
    Grid dockLayer;
    readonly TranslateTransform glide = new();
    void SetSurface()
    {
        var content = Skin(); content.Margin = new Thickness(0, 0, 0, 5);
        dockLayer = content; dockLayer.RenderTransform = glide;
        var frame = new Grid { ClipToBounds = true };
        // The edge stays interactive even when the visible part has slid offscreen.
        frame.Children.Add(new Border { Height = 5, VerticalAlignment = V.Bottom, Background = C("#01000000") });
        frame.Children.Add(content); Content = frame;
        if (hidden) content.Opacity = 0;
    }
    void Place()
    {
        bool animate = firstShow || hidden; firstShow = false;
        Height = DockHeight + Lift + 5;
        var area = Area; Left = Math.Round(area.Left + (area.Width - Width) / 2); Top = area.Bottom - Height;
        UpdateLayout(); Slide(true, animate);
    }
    void Slide(bool show, bool animate = true)
    {
        var surfaceNow = dockLayer; if (surfaceNow == null) return;
        var id = ++slideId;
        double start = glide.Y, opacity = surfaceNow.Opacity;
        if (show && !sliding && (hidden || shownAt == 0)) { start = DockHeight + 5; opacity = 0; }
        hidden = !show; sliding = animate; Clean(ref blur);
        if (show) shownAt = Environment.TickCount64;
        var destination = show ? 0 : DockHeight + 5;
        glide.BeginAnimation(TranslateTransform.YProperty, null); glide.Y = destination;
        surfaceNow.BeginAnimation(OpacityProperty, null); surfaceNow.Opacity = show ? 1 : 0;
        void Finish()
        {
            if (id != slideId || !IsLoaded) return;
            sliding = false;
            if (show && cfg.Blur && !cfg.ClearDock && blur == 0) blur = Shell.Blur(this, DockRadius, Lift, 5);
        }
        if (!animate) { Finish(); return; }
        var ease = new CubicEase { EasingMode = show ? EasingMode.EaseOut : EasingMode.EaseInOut };
        var slide = new DoubleAnimation(start, destination, TimeSpan.FromMilliseconds(show ? 340 : 235)) { EasingFunction = ease, FillBehavior = FillBehavior.Stop };
        slide.Completed += (_, _) => Finish();
        glide.BeginAnimation(TranslateTransform.YProperty, slide);
        surfaceNow.BeginAnimation(OpacityProperty, new DoubleAnimation(opacity, show ? 1 : 0, TimeSpan.FromMilliseconds(show ? 205 : 225)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut }, FillBehavior = FillBehavior.Stop });
    }
    async Task SlideTest()
    {
        await Task.Delay(400);
        Slide(false); await Task.Delay(320);
        if (!hidden || sliding || dockLayer.Opacity != 0) throw new Exception("hide");
        Place(); await Task.Delay(85); var mid = glide.Y;
        await Task.Delay(360);
        if (mid <= 0 || mid >= DockHeight + 5 || hidden || sliding || glide.Y != 0 || dockLayer.Opacity != 1) throw new Exception("show " + mid);
        Slide(false); await Task.Delay(90); Place(); await Task.Delay(425);
        if (hidden || sliding || glide.Y != 0) throw new Exception("reverse");
    }
}
