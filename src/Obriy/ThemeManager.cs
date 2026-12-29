using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Obriy.Core;

namespace Obriy;

public static class ThemeManager
{
    private static readonly string[] Keys =
        ["Strip", "Surface", "Field", "Hover", "Line", "Text", "Muted", "Accent", "Danger"];

    private static readonly string[] Light =
        ["#D5DFE7", "#F6F8F9", "#E6ECF0", "#D9E2E8", "#CBD6DE", "#17242E", "#5A6B78", "#B4620A", "#B3261E"];
    private static readonly string[] Dark =
        ["#0E171F", "#1A2731", "#111C25", "#2A3A47", "#2C3C49", "#E6EDF2", "#92A5B3", "#F0A848", "#FF8A80"];
    private static readonly string[] Private =
        ["#17101F", "#271C33", "#1B1325", "#3A2B4A", "#3E2F4E", "#EFE8F5", "#AC9DBC", "#D59BF0", "#FF8A80"];

    public static bool IsDark(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Light => false,
        ThemeChoice.Dark => true,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0,
    };

    public static void Apply(ResourceDictionary target, bool dark) => Fill(target, dark ? Dark : Light);
    public static void ApplyPrivate(ResourceDictionary target) => Fill(target, Private);

    private static void Fill(ResourceDictionary target, string[] colors)
    {
        for (var i = 0; i < Keys.Length; i++)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colors[i]));
            brush.Freeze();
            target[Keys[i]] = brush;
        }
    }
}
