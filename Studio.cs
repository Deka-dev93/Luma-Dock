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
    void Settings()
    {
        body.Children.Clear(); Head("Студия Luma", "apps");
        var row = Row(); foreach (int i in Enumerable.Range(0, 6))
        {
            var b = Btn(I(i == cfg.Tint ? "\uE73E" : "", 17), () => { cfg.Tint = i; ApplyLook(); }, 44, 44, new[] { "Графит", "Ирис", "Лёд", "Мёд", "Хвоя", "Дым" }[i], new[] { "#485268", "#9665C8", "#4299CA", "#DF8755", "#45AC94", "#85858C" }[i], 22);
            b.BorderThickness = new(i == cfg.Tint ? 2 : 1); b.BorderBrush = C(i == cfg.Tint ? "White" : "#52FFFFFF"); Add(row, b, 0, i == 0 ? 0 : 12);
        }
        Add(body, row, 17);
        row = Row(); Add(row, T(cfg.ClearDock ? "Плотность меню" : "Плотность стекла", 13, true)); var slider = new Slider { Minimum = 82, Maximum = 210, Value = cfg.Density, Width = 194, IsMoveToPointEnabled = true };
        slider.ValueChanged += (_, _) => { cfg.Density = (int)slider.Value; surface.Fill = Paint(true); if (panel?.Content is Border b) b.Background = Paint(false); }; slider.LostMouseCapture += (_, _) => Save(); slider.KeyUp += (_, _) => Save(); Add(row, slider, 0, 14); Add(body, row, 18);
        row = Row(); foreach (var s in new[] { 24, 28, 32 }) Add(row, Btn(T(s + " px", 13, true), () => { cfg.Size = s; ApplyLook(); }, 102, 35, "", cfg.Size == s ? "#604A9DFF" : "#19FFFFFF", 17), 0, s == 24 ? 0 : 9); Add(body, row, 14);
        void Toggle(string title, bool value, Action change)
        {
            var r = Row(); var t = T(title, 14); t.Width = 245; Add(r, t);
            var knob = Box(null, 11, "White"); knob.Width = knob.Height = 20; knob.HorizontalAlignment = value ? H.Right : H.Left; knob.Margin = new(3);
            var track = Box(knob, 14, value ? "#36C873" : "#44FFFFFF"); track.Width = 44; Add(r, track);
            Add(body, Btn(r, () => { change(); ApplyLook(); }, 324, 42, "", "#16FFFFFF", 18), 7);
        }
        Toggle("Пуск Luma по клавише Win", cfg.UseWin, () => cfg.UseWin = !cfg.UseWin);
        Toggle("Прозрачная панель", cfg.ClearDock, () => cfg.ClearDock = !cfg.ClearDock);
        Toggle(cfg.ClearDock ? "Увеличение значков" : "Волна под курсором", cfg.Zoom, () => cfg.Zoom = !cfg.Zoom); Toggle(cfg.ClearDock ? "Размытие меню" : "Размытие фона", cfg.Blur, () => cfg.Blur = !cfg.Blur);
        Toggle("Скрыть панели Windows", cfg.HideWindows, () => cfg.HideWindows = !cfg.HideWindows);
        Toggle("Автоскрытие Luma", cfg.AutoHide, () => cfg.AutoHide = !cfg.AutoHide); Toggle("Музыка и таймер в доке", cfg.Live, () => cfg.Live = !cfg.Live);
        var count = Displays().Count; Add(body, Btn(T($"Дисплей {cfg.MonitorIndex + 1} из {count}   ›"), () => { cfg.MonitorIndex = (cfg.MonitorIndex + 1) % count; ApplyLook(); }, 324, 40), 9);
        Add(body, T(hot ? "Ctrl + Alt + Пробел   ·   Приложения" : "Сочетание клавиш занято", 12, false, .8), 12);
        Add(body, T(cfg.UseWin && winTap?.Active != true ? "Win недоступна. Используйте кнопку меню." : "Перетяните значок, чтобы сменить его место", 12, false, .8), 4);
        Add(body, Btn(T("Завершить Luma Dock", 14, true), Close, 324, 41, "", "#58C34853", 20), 13);
    }
    void ApplyLook() { ConfigureWin(); SetGuard(); Save(); ClosePanel(); Refresh(true); Open("settings"); }
}
