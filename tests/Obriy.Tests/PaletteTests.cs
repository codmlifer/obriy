using Obriy.Core;

namespace Obriy.Tests;

public class PaletteTests
{
    public static TheoryData<string, Palette> All()
    {
        var data = new TheoryData<string, Palette> { { "private", Palettes.Private } };
        foreach (var place in Enum.GetValues<Place>())
        {
            data.Add(place + " light", Palettes.For(place, false));
            data.Add(place + " dark", Palettes.For(place, true));
        }
        return data;
    }

    [Theory]
    [MemberData(nameof(All))]
    public void Text_is_readable(string name, Palette p)
    {
        void Check(string text, string background, double least, string what)
        {
            var ratio = Palettes.Contrast(text, background);
            Assert.True(ratio >= least, $"{name}: {what} {ratio:F2} < {least}");
        }
        Check(p.Text, p.Surface, 7, "text/surface");
        Check(p.Text, p.Hover, 7, "text/hover");
        Check(p.Muted, p.Surface, 4.5, "muted/surface");
        Check(p.Muted, p.Field, 4.5, "muted/field");
        Check(p.Muted, p.Strip, 4.5, "muted/strip");
        Check(p.Muted, p.StripEnd, 4.5, "muted/strip end");
        Check(p.Text, p.Hill, 7, "text/hill");
        Check(p.Accent, p.Surface, 4.5, "accent/surface");
        Check(p.Accent, p.Hover, 4.5, "accent/hover");
        Check(p.Danger, p.Field, 4.5, "danger/field");
    }
}
