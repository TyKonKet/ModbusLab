using System.Windows;

namespace ModbusLab.Services;

internal static class WindowPlacementService
{
    public static void Apply(
        Window window,
        bool isSaved,
        double left,
        double top,
        double width,
        double height,
        double defaultWidth,
        double defaultHeight)
    {
        var targetWidth = isSaved ? width : defaultWidth;
        var targetHeight = isSaved ? height : defaultHeight;
        window.Width = Math.Clamp(IsFinitePositive(targetWidth) ? targetWidth : defaultWidth, window.MinWidth, SystemParameters.VirtualScreenWidth);
        window.Height = Math.Clamp(IsFinitePositive(targetHeight) ? targetHeight : defaultHeight, window.MinHeight, SystemParameters.VirtualScreenHeight);

        if (isSaved && IsFinite(left) && IsFinite(top) && IsOnVirtualScreen(left, top, window.Width, window.Height))
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = left;
            window.Top = top;
        }
    }

    public static bool TryCapture(Window window, out Rect bounds)
    {
        bounds = default;
        if (window.WindowState == WindowState.Minimized)
        {
            return false;
        }

        bounds = window.RestoreBounds;
        return IsFinite(bounds.Left) &&
               IsFinite(bounds.Top) &&
               IsFinitePositive(bounds.Width) &&
               IsFinitePositive(bounds.Height);
    }

    public static bool IsFinite(double value)
    {
        return !double.IsNaN(value) && !double.IsInfinity(value);
    }

    public static bool IsFinitePositive(double value)
    {
        return IsFinite(value) && value > 0;
    }

    public static bool IsOnVirtualScreen(double left, double top, double width, double height)
    {
        return left + width > SystemParameters.VirtualScreenLeft &&
               top + height > SystemParameters.VirtualScreenTop &&
               left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth &&
               top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
    }
}
