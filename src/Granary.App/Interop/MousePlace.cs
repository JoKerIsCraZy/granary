using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Windows.Foundation;

namespace Granary.App.Interop;

/// <summary>Where the mouse is, asked from Windows rather than followed through WinUI's events.</summary>
internal static partial class MousePlace
{
    private const uint GaRoot = 2;

    /// <summary>
    /// Whether the mouse is over <paramref name="element"/>, in its own window and with no other window in front; null where
    /// Windows does not say.
    /// </summary>
    public static bool? IsOver(FrameworkElement element)
    {
        if (element.XamlRoot is not { ContentIslandEnvironment: { } environment } root || !GetCursorPos(out var mouse))
        {
            return null;
        }
        nint window = Win32Interop.GetWindowFromWindowId(environment.AppWindowId);
        if (GetAncestor(WindowFromPoint(mouse), GaRoot) != window)
        {
            return false;
        }
        if (!ScreenToClient(window, ref mouse))
        {
            return null;
        }
        var place = element.TransformToVisual(null).TransformBounds(new Rect(0, 0, element.ActualWidth, element.ActualHeight));
        double x = mouse.X / root.RasterizationScale;
        double y = mouse.Y / root.RasterizationScale;
        // A pixel more on each side: WinUI rounds its edges to whole ones.
        return x >= place.Left - 1 && x <= place.Right + 1 && y >= place.Top - 1 && y <= place.Bottom + 1;
    }

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out NativePoint point);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint WindowFromPoint(NativePoint point);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static partial nint GetAncestor(nint window, uint flags);

    [LibraryImport("user32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool ScreenToClient(nint window, ref NativePoint point);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }
}
