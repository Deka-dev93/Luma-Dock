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
    static void Sliders(Application app)
    {
        const string template = """
 <Style xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Slider">
 <Setter Property="Height" Value="28"/>
 <Setter Property="Template">
 <Setter.Value>
 <ControlTemplate TargetType="Slider">
 <Grid Background="Transparent">
 <Border Background="#48FFFFFF" CornerRadius="4" Height="6"/>
 <Track x:Name="PART_Track" VerticalAlignment="Center">
 <Track.DecreaseRepeatButton>
 <RepeatButton Command="Slider.DecreaseLarge"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border CornerRadius="3" Margin="0,0,-10,0" Background="#FFF9FBFF" Height="6"/></ControlTemplate></RepeatButton.Template></RepeatButton>
 </Track.DecreaseRepeatButton>
 <Track.Thumb><Thumb Width="23" Height="23" Cursor="Hand"><Thumb.Template><ControlTemplate TargetType="Thumb"><Ellipse Fill="White"><Ellipse.Effect><DropShadowEffect BlurRadius="5" ShadowDepth="1" Opacity=".35"/></Ellipse.Effect></Ellipse></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
 <Track.IncreaseRepeatButton><RepeatButton Command="Slider.IncreaseLarge"><RepeatButton.Template><ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
 </Track></Grid></ControlTemplate></Setter.Value></Setter></Style>
 """;
        app.Resources[typeof(Slider)] = System.Windows.Markup.XamlReader.Parse(template);
    }
    TextBlock voiceClock;
    static List<Entry> ExtendApps(List<Entry> apps)
    {
        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            dynamic folder = shell.NameSpace(@"shell:AppsFolder"); var names = apps.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (dynamic file in folder.Items())
            {
                string id = file.Path; string name = file.Name;
                if (id != null && id.Contains('!') && !id.Contains('\\') && name != null && names.Add(name)) apps.Add(new(name, @"shell:AppsFolder\" + id));
            }
            apps = apps.OrderBy(x => x.Name).ToList();
        }
        catch { }
        return apps;
    }
    void PowerMenu()
    {
        Head("Система", "apps");
        Add(body, Capsule("\uE8EA", "Связь с телефоном", Phone, 324), 18);
        Add(body, Capsule("\uE73F", "Все приложения", () => Run("shell:AppsFolder"), 324), 10);
        Add(body, Capsule("\uE7F4", "Уведомления", () => Run("ms-settings:notifications"), 324), 10);
        Add(body, Capsule("\uE713", "Панель задач Windows", () => Run("ms-settings:taskbar"), 324), 10);
        Add(body, Capsule("\uE708", "Питание и спящий режим", () => Run("ms-settings:powersleep"), 324), 10);
        Add(body, Capsule("\uE774", "Параметры Windows", () => Run("ms-settings:"), 324), 10);
    }
}
