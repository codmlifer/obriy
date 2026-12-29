using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using Obriy.Core;

namespace Obriy;

public static class ThemeManager
{
    public static bool IsDark(ThemeChoice choice) => choice switch
    {
        ThemeChoice.Light => false,
        ThemeChoice.Dark => true,
        _ => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 1) is 0,
    };

    public static Palette Current(BrowserSettings settings) => Palettes.For(settings.Style, IsDark(settings.Theme));

    public static void Apply(ResourceDictionary target, Palette p, Place place)
    {
        target["StripTop"] = Brush(p.Strip);
        target["Strip"] = Gradient(p.Strip, p.StripEnd);
        target["Hill"] = Brush(p.Hill);
        target["Surface"] = Brush(p.Surface);
        target["Field"] = Brush(p.Field);
        target["Hover"] = Brush(p.Hover);
        target["Line"] = Brush(p.Line);
        target["Text"] = Brush(p.Text);
        target["Muted"] = Brush(p.Muted);
        target["Accent"] = Brush(p.Accent);
        target["Danger"] = Brush(p.Danger);
        target["Skyline"] = Skyline(place);
    }

    private static Brush Brush(string color)
    {
        var brush = new SolidColorBrush(Parse(color));
        brush.Freeze();
        return brush;
    }

    private static Brush Gradient(string from, string to)
    {
        var brush = new LinearGradientBrush(Parse(from), Parse(to), new Point(.35, 0), new Point(1, 0));
        brush.Freeze();
        return brush;
    }

    private static Color Parse(string color) => (Color)ColorConverter.ConvertFromString(color);

    /// <summary>Силует місця на смузі вкладок; полотно 420×32, низ — межа з панеллю.</summary>
    private static Geometry Skyline(Place place)
    {
        var geometry = Geometry.Parse(place switch
        {
            Place.Carpathians => "M0,32 L40,24 78,27 128,10 156,18 196,3 236,20 262,14 306,25 348,12 388,22 420,17 V32 Z",
            Place.Sea => "M0,32 V27 Q18,22 36,27 T72,27 T108,27 T144,27 T180,27 T216,27 T252,27 T288,27 T324,27 T360,27 T396,27 T432,27 L420,32 Z "
                         + "M236,23 L282,23 274,29 244,29 Z M257,21 V2 L278,21 Z M254,21 V7 L240,21 Z",
            Place.Polissia => "M0,32 V27 L14,27 22,12 30,27 38,27 48,6 58,27 70,27 77,15 84,27 104,27 116,3 128,27 138,27 146,13 154,27 "
                              + "182,28 192,10 202,28 212,28 224,5 236,27 246,27 253,14 260,27 286,28 298,7 310,28 322,28 330,15 338,28 "
                              + "352,28 364,4 376,28 388,28 396,13 404,28 420,28 V32 Z",
            Place.Kyiv => "M0,32 V25 H16 V14 H34 V25 H46 V9 H60 V20 H78 V26 H104 V18 Q104,12 111,9 L112,4 113,9 Q120,12 120,18 V26 "
                          + "H132 V13 Q132,6 141,3 L142,-2 143,3 Q152,6 152,13 V26 H164 V18 Q164,12 171,9 L172,4 173,9 Q180,12 180,18 V26 "
                          + "H206 V15 H224 V7 H238 V24 H262 V12 H280 V21 H300 V6 H316 V25 H338 V16 H356 V26 H372 V11 H390 V24 H420 V32 Z",
            _ => "M0,32 V28 Q70,18 140,24 T262,14 T346,22 T420,17 V32 Z",
        });
        geometry.Freeze();
        return geometry;
    }
}
