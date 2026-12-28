using System;
using System.Collections;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace UsbRelayDesktop;

internal static class DesktopTheme
{
    private static readonly ResourceDictionary Light = Load("Palette");
    private static readonly ResourceDictionary Dark = Load("DarkPalette");
    private static bool darkCaption;

    private static ResourceDictionary Load(string name) =>
        new()
        {
            Source = new Uri($"pack://application:,,,/Resources/{name}.xaml")
        };

    internal static bool PalettesMatch() =>
        Light.Keys.Cast<string>().ToHashSet().SetEquals(Dark.Keys.Cast<string>());

    internal static void Refresh()
    {
        bool dark = Equals(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1), 0);
        Apply(dark, SystemParameters.HighContrast);
    }

    internal static void Apply(bool dark, bool highContrast)
    {
        var palette = dark ? Dark : Light;
        var resources = Application.Current.Resources;
        foreach (DictionaryEntry entry in palette)
            resources[entry.Key] = highContrast ? ContrastBrush((string)entry.Key) : entry.Value;
        resources["UploadDash"] = highContrast ? new DoubleCollection { 4, 3 } : new DoubleCollection();
        resources["HighContrast"] = highContrast;
        resources["SelectionOutline"] = highContrast ? SystemColors.WindowTextBrush : Brushes.Transparent;
        darkCaption = dark && !highContrast;
        foreach (Window window in Application.Current.Windows)
            ApplyCaption(window);
    }

    private static Brush ContrastBrush(string key) => key switch
    {
        "Accent" => SystemColors.HighlightBrush,
        "AccentForeground" => SystemColors.HighlightTextBrush,
        "Text" or "Muted" or "Outline" or "Warn" or "Error" => SystemColors.WindowTextBrush,
        _ => SystemColors.WindowBrush
    };

    internal static void ApplyCaption(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero)
            return;
        int value = darkCaption ? 1 : 0;
        DwmSetWindowAttribute(handle, 20, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr handle, int attribute, ref int value, int size);
}
