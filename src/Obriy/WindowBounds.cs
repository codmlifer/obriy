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

    /// <summary>Наскільки вміст вікна виступає за робочу область монітора з кожного боку.</summary>
    public static Thickness Overflow(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        var origin = new NativePoint();
        if (handle == IntPtr.Zero || !GetClientRect(handle, out var client) || !ClientToScreen(handle, ref origin)
            || !GetMonitorInfo(MonitorFromWindow(handle, 2), ref info))
            return new Thickness(0);
        var dpi = VisualTreeHelper.GetDpi(window);
        return new Thickness(
            Math.Max(0, info.Work.Left - origin.X) / dpi.DpiScaleX,
            Math.Max(0, info.Work.Top - origin.Y) / dpi.DpiScaleY,
            Math.Max(0, origin.X + client.Right - info.Work.Right) / dpi.DpiScaleX,
            Math.Max(0, origin.Y + client.Bottom - info.Work.Bottom) / dpi.DpiScaleY);
    }
}
