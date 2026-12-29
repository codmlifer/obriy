using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Obriy;

internal static class WindowBounds
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }

    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    /// <summary>Наскільки місце, відведене вмісту, виступає за видиму частину вікна з кожного боку.</summary>
    public static Thickness Overflow(Window window, FrameworkElement content, bool insideWorkArea)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var origin = new NativePoint();
        if (handle == IntPtr.Zero || VisualTreeHelper.GetParent(content) is not UIElement slot
            || PresentationSource.FromVisual(slot) is null
            || !GetClientRect(handle, out var visible) || !ClientToScreen(handle, ref origin))
            return new Thickness(0);
        visible = new Rect
        {
            Left = origin.X, Top = origin.Y, Right = origin.X + visible.Right, Bottom = origin.Y + visible.Bottom,
        };

        if (insideWorkArea)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            if (GetMonitorInfo(MonitorFromWindow(handle, 2), ref info))
                visible = new Rect
                {
                    Left = Math.Max(visible.Left, info.Work.Left),
                    Top = Math.Max(visible.Top, info.Work.Top),
                    Right = Math.Min(visible.Right, info.Work.Right),
                    Bottom = Math.Min(visible.Bottom, info.Work.Bottom),
                };
        }

        var start = slot.PointToScreen(new Point(0, 0));
        var end = slot.PointToScreen(new Point(slot.RenderSize.Width, slot.RenderSize.Height));
        var dpi = VisualTreeHelper.GetDpi(window);
        return new Thickness(
            Math.Max(0, visible.Left - start.X) / dpi.DpiScaleX,
            Math.Max(0, visible.Top - start.Y) / dpi.DpiScaleY,
            Math.Max(0, end.X - visible.Right) / dpi.DpiScaleX,
            Math.Max(0, end.Y - visible.Bottom) / dpi.DpiScaleY);
    }
}
