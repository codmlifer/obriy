using System.Windows;
using System.Windows.Controls;

namespace Obriy;

/// <summary>Розкладає вкладки в ряд і звужує їх, коли бракує місця.</summary>
public sealed class TabsPanel : Panel
{
    private const double MaxTab = 228, MinTab = 34;

    private double TabWidth(double available)
    {
        var count = Math.Max(1, InternalChildren.Count);
        return double.IsInfinity(available) ? MaxTab : Math.Clamp(Math.Floor(available / count), MinTab, MaxTab);
    }

    protected override Size MeasureOverride(Size available)
    {
        var width = TabWidth(available.Width);
        double height = 0;
        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(width, available.Height));
            height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Math.Min(width * InternalChildren.Count, available.Width), height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var width = TabWidth(final.Width);
        for (var i = 0; i < InternalChildren.Count; i++)
            InternalChildren[i].Arrange(new Rect(i * width, 0, width, final.Height));
        return final;
    }
}

/// <summary>Двоє дітей: смуга вкладок і кнопка «+», яка завжди стоїть одразу за останньою вкладкою.</summary>
public sealed class StripPanel : Panel
{
    protected override Size MeasureOverride(Size available)
    {
        var tail = InternalChildren[1];
        tail.Measure(available);
        var tabs = InternalChildren[0];
        tabs.Measure(new Size(Math.Max(0, available.Width - tail.DesiredSize.Width), available.Height));
        return new Size(tabs.DesiredSize.Width + tail.DesiredSize.Width,
            Math.Max(tabs.DesiredSize.Height, tail.DesiredSize.Height));
    }

    protected override Size ArrangeOverride(Size final)
    {
        var tabs = InternalChildren[0];
        var tail = InternalChildren[1];
        var width = Math.Min(tabs.DesiredSize.Width, Math.Max(0, final.Width - tail.DesiredSize.Width));
        tabs.Arrange(new Rect(0, 0, width, final.Height));
        tail.Arrange(new Rect(width, 0, tail.DesiredSize.Width, final.Height));
        return final;
    }
}
