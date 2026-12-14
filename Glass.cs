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

using System.Windows.Shapes;
using Path = System.IO.Path;
partial class Dock
{
    const int Lift = 34;
    readonly List<(Border button, ScaleTransform scale, TranslateTransform move, string path)> lenses = new();
    System.Windows.Shapes.Path surface;
    RadialGradientBrush gleam;
    double focusX, amount, targetX;
    bool anim, hoverTest;
    string drag;
    Point press;
    LinearGradientBrush Rim() => new()
    {
        StartPoint = new(0, 0),
        EndPoint = new(.22, 1),
        GradientStops = new(){
 new(Color.FromArgb(245,255,255,255),0),new(Color.FromArgb(70,248,255,255),.26),new(Color.FromArgb(33,255,255,255),.62),new(Color.FromArgb(183,225,240,255),1)}
    };
    Brush Paint(bool dock)
    {
        // One alpha step keeps the gaps clickable in a layered WPF window.
        if (dock && cfg.ClearDock) return C("#01000000");
        var color = (Color)ColorConverter.ConvertFromString(new[] { "#202533", "#432750", "#113E55", "#593222", "#174036", "#303038" }[Math.Clamp(cfg.Tint, 0, 5)]);
        byte a = (byte)Math.Clamp(cfg.Density + (dock ? -30 : 0) + (cfg.Blur ? 0 : 34), 62, 230);
        Color Mix(int v, int d) => Color.FromArgb((byte)Math.Clamp(a + d, 0, 255), (byte)(color.R + v), (byte)(color.G + v), (byte)(color.B + v));
        return new LinearGradientBrush
        {
            StartPoint = new(0, 0),
            EndPoint = new(.005, 1),
            GradientStops = new(){
 new(Mix(94,8),0),new(Mix(40,0),.09),new(Mix(7,15),.53),new(Mix(0,18),.91),new(Mix(24,18),1)}
        };
    }
    Grid Skin()
    {
        var root = new Grid(); surface = new() { Fill = Paint(true), Stroke = cfg.ClearDock ? null : Rim(), StrokeThickness = cfg.ClearDock ? 0 : 1.6 };
        if (cfg.ClearDock)
        {
            surface.Margin = new(0, Lift, 0, 0);
            surface.Stretch = Stretch.Fill;
            surface.Data = new RectangleGeometry(new Rect(0, 0, Width, DockHeight), DockRadius, DockRadius);
            bar.Margin = new(0, Lift, 0, 0);
            bar.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1, Direction = 270, Opacity = .9, Color = Colors.Black };
            root.Children.Add(surface);
            root.Children.Add(bar);
            draw = null;
            return root;
        }
        gleam = new RadialGradientBrush(Color.FromArgb(82, 255, 255, 255), Colors.Transparent) { MappingMode = BrushMappingMode.Absolute, RadiusX = 92, RadiusY = 60 };
        var shine = new System.Windows.Shapes.Path { Fill = gleam, IsHitTestVisible = false };
        root.Children.Add(surface); root.Children.Add(shine); bar.Margin = new(0, Lift, 0, 0); root.Children.Add(bar);
        void Draw()
        {
            double w = Width - 1, h = DockHeight - 1, r = DockRadius, y = Lift + 1, x = Math.Clamp(focusX, 30, w - 30);
            var g = new StreamGeometry(); using (var c = g.Open())
            {
                c.BeginFigure(new(1, y + r), true, true); c.QuadraticBezierTo(new(1, y), new(r, y), true, true);
                if (amount > .001) for (double i = Math.Max(r, x - 145); i < Math.Min(w - r, x + 145); i += 5) { double v = (i - x) / 52; double taper = Math.Clamp(Math.Min(i - r, w - r - i) / 28, 0, 1); c.LineTo(new(i, y - amount * 21 * Math.Exp(-v * v) * taper), true, true); }
                c.LineTo(new(w - r, y), true, true); c.QuadraticBezierTo(new(w, y), new(w, y + r), true, true);
                c.LineTo(new(w, y + h - r - 1), true, true); c.QuadraticBezierTo(new(w, y + h - 1), new(w - r, y + h - 1), true, true);
                c.LineTo(new(r, y + h - 1), true, true); c.QuadraticBezierTo(new(1, y + h - 1), new(1, y + h - r - 1), true, true);
            }
            g.Freeze(); surface.Data = shine.Data = g; gleam.Center = gleam.GradientOrigin = new(x, y - amount * 18); shine.Opacity = amount;
        }
        draw = Draw; Draw(); return root;
    }
    Action draw;
    long lastFrame; readonly Dictionary<Border, double> centers = new();
    void Motion()
    {
        if (anim || (!hoverTest && amount == 0 && (!cfg.Zoom || panel != null || targetX >= Width - 172))) return; anim = true; lastFrame = Stopwatch.GetTimestamp(); CompositionTarget.Rendering += Frame;
    }
    void Frame(object sender, EventArgs args)
    {
        double dt = Stopwatch.GetElapsedTime(lastFrame).TotalSeconds; lastFrame = Stopwatch.GetTimestamp();
        double k = 1 - Math.Exp(-Math.Min(.1, dt) * 22);
        double goal = (hoverTest || IsMouseOver) && cfg.Zoom && !hidden && panel == null && targetX < Width - 172 ? 1 : 0;
        if (amount < .01) focusX = targetX;
        focusX += (targetX - focusX) * k; amount += (goal - amount) * k;
        bool done = Math.Abs(amount - goal) < .003 && (goal == 0 || Math.Abs(targetX - focusX) < .2);
        if (done) { amount = goal; focusX = targetX; anim = false; CompositionTarget.Rendering -= Frame; }
        foreach (var q in lenses)
        {
            if (!centers.TryGetValue(q.button, out double x)) centers[q.button] = x = q.button.TranslatePoint(new Point(q.button.ActualWidth / 2, 0), this).X - q.move.X;
            double dist = (x - focusX) / (cfg.Size * 1.35); double mag = Math.Exp(-dist * dist) * amount;
            q.scale.ScaleX = q.scale.ScaleY = 1 + .39 * mag; q.move.Y = -9 * mag;
            q.move.X = amount * 10 * Math.Tanh(dist * 1.9) * Math.Exp(-dist * dist * .29) * Math.Clamp((x - 25) / 55, 0, 1);
        }
        draw?.Invoke();
    }
    void Lens(Border b, string path = null)
    {
        var s = new ScaleTransform(); var t = new TranslateTransform(); b.RenderTransform = new TransformGroup { Children = { s, t } }; b.RenderTransformOrigin = new(.5, .5);
        lenses.Add((b, s, t, path));
        if (path == null) return;
        b.PreviewMouseLeftButtonDown += (_, e) => { press = e.GetPosition(this); drag = path; };
        b.MouseMove += (_, e) =>
        {
            if (drag != path || e.LeftButton != MouseButtonState.Pressed || (e.GetPosition(this) - press).Length < 7) return;
            drag = null; var data = new DataObject("Luma.Pin", path); DragDrop.DoDragDrop(b, data, DragDropEffects.Move);
        };
        b.AllowDrop = true; b.DragOver += (_, e) => { if (e.Data.GetDataPresent("Luma.Pin")) { e.Effects = DragDropEffects.Move; e.Handled = true; } };
        b.Drop += (_, e) =>
        {
            if (e.Data.GetData("Luma.Pin") is not string source || source == path) return;
            e.Handled = true; int dest = cfg.Pins.IndexOf(path); cfg.Pins.Remove(source);
            cfg.Pins.Insert(dest < 0 ? cfg.Pins.Count : Math.Min(dest, cfg.Pins.Count), source); Save(); Refresh(true);
        };
    }
    void InitMotion()
    {
        MouseMove += (_, e) => { targetX = e.GetPosition(this).X; Motion(); }; MouseLeave += (_, _) => Motion();
        Closed += (_, _) => CompositionTarget.Rendering -= Frame;
    }
    void Reveal(Window w)
    {
        var el = (FrameworkElement)w.Content; el.RenderTransformOrigin = new(page == "apps" ? .17 : .78, 1);
        var scale = new ScaleTransform(); el.RenderTransform = scale;
        foreach (var prop in new[] { ScaleTransform.ScaleXProperty, ScaleTransform.ScaleYProperty })
        {
            var ani = new DoubleAnimation(prop == ScaleTransform.ScaleXProperty ? .64 : .42, 1, TimeSpan.FromMilliseconds(325)) { EasingFunction = new BackEase { Amplitude = .35, EasingMode = EasingMode.EaseOut } };
            scale.BeginAnimation(prop, ani);
        }
        el.BeginAnimation(OpacityProperty, new DoubleAnimation(.05, 1, TimeSpan.FromMilliseconds(130)));
        if (cfg.Blur) { var wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(235) }; wait.Tick += (_, _) => { wait.Stop(); if (w == panel && pblur == 0) pblur = Shell.Blur(w, 31); }; wait.Start(); }
    }
}
