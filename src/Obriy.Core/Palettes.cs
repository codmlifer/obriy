namespace Obriy.Core;

/// <summary>Стиль браузера — місце, чий краєвид і кольори він бере.</summary>
public enum Place { Steppe, Carpathians, Sea, Polissia, Kyiv }

/// <summary>Кольори інтерфейсу у вигляді #RRGGBB.</summary>
public sealed record Palette(
    string Strip, string StripEnd, string Hill, string Surface, string Field, string Hover,
    string Line, string Text, string Muted, string Accent, string Danger);

public static class Palettes
{
    private sealed record Tone(double Hue, double EndHue, double Saturation, string AccentLight, string AccentDark);

    private static Tone ToneOf(Place place) => place switch
    {
        Place.Carpathians => new(226, 330, 38, "#9C2F68", "#FF9EC4"),
        Place.Sea => new(208, 180, 52, "#006273", "#4FE0EE"),
        Place.Polissia => new(110, 66, 24, "#476000", "#C6E36A"),
        Place.Kyiv => new(345, 24, 32, "#963A0B", "#FFA26B"),
        _ => new(206, 46, 48, "#7D5100", "#FFC84A"),
    };

    public static Palette For(Place place, bool dark) => Build(ToneOf(place), dark);

    /// <summary>Приватне вікно має власні кольори, щоб його не сплутати зі звичайним.</summary>
    public static Palette Private { get; } = Build(new(272, 300, 34, "#7A3FA0", "#DDA6F5"), dark: true);

    private static Palette Build(Tone t, bool dark)
    {
        string C(double hue, double share, double light) => Hsl(hue, t.Saturation * share, light);
        return dark
            ? new(C(t.Hue, 1, 9), C(t.EndHue, 1, 12), C(t.EndHue, .9, 18), C(t.Hue, .7, 14), C(t.Hue, .8, 9.5), C(t.Hue, .7, 22),
                C(t.Hue, .6, 24), C(t.Hue, .5, 94), C(t.Hue, .45, 72), t.AccentDark, "#FF9A90")
            : new(C(t.Hue, 1, 85), C(t.EndHue, 1, 86), C(t.EndHue, .9, 77), C(t.Hue, .7, 98), C(t.Hue, .7, 93), C(t.Hue, .7, 88),
                C(t.Hue, .5, 84), C(t.Hue, .8, 12), C(t.Hue, .5, 32), t.AccentLight, "#A8201A");
    }

    private static string Hsl(double hue, double saturation, double lightness)
    {
        double s = saturation / 100, l = lightness / 100, a = s * Math.Min(l, 1 - l);
        int Channel(double n)
        {
            var k = (n + hue / 30) % 12;
            return (int)Math.Round(255 * (l - a * Math.Max(-1, Math.Min(k - 3, Math.Min(9 - k, 1)))));
        }
        return $"#{Channel(0):X2}{Channel(8):X2}{Channel(4):X2}";
    }

    public static double Contrast(string first, string second)
    {
        double a = Luminance(first), b = Luminance(second);
        return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
    }

    private static double Luminance(string color)
    {
        double Part(int at)
        {
            var c = Convert.ToInt32(color.Substring(at, 2), 16) / 255.0;
            return c <= .04045 ? c / 12.92 : Math.Pow((c + .055) / 1.055, 2.4);
        }
        return .2126 * Part(1) + .7152 * Part(3) + .0722 * Part(5);
    }
}
