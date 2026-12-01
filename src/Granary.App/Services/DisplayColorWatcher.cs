using Granary.Player;
using Microsoft.Extensions.Logging;
using Microsoft.Graphics.Display;
using Microsoft.UI;
using Microsoft.UI.Windowing;

namespace Granary.App.Services;

/// <summary>
/// Whether Windows HDR is on for the monitor a window is on, and that monitor's peak, for HDR output (docs/architecture.md,
/// "HDR output"). It reads the Windows App SDK's <c>DisplayInformation</c> for the window
/// (https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.graphics.display.displayinformation.createforwindowid)
/// and reads it again when Windows reports a change of the window's monitor's advanced colour (HDR turned on or off, or the
/// window on another monitor;
/// https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.graphics.display.displayinformation.advancedcolorinfochanged),
/// and, to be sure of a move, when the window moved. Made and used on the UI thread. Anything that fails reads as SDR.
/// </summary>
internal sealed class DisplayColorWatcher : IDisposable
{
    private readonly Action<DisplayColor> _changed;
    private readonly ILogger _logger;
    private readonly DisplayInformation? _display;
    private readonly AppWindow? _window;
    private DisplayColor? _current;

    public DisplayColorWatcher(WindowId window, Action<DisplayColor> changed, ILogger logger)
    {
        _changed = changed;
        _logger = logger;
        try
        {
            _display = DisplayInformation.CreateForWindowId(window);
            _display.AdvancedColorInfoChanged += OnAdvancedColorChanged;
            _window = AppWindow.GetFromWindowId(window);
            if (_window is not null)
            {
                _window.Changed += OnWindowChanged;
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Windows did not say whether the player's monitor is in HDR; the player stays in SDR");
        }
        Read();
    }

    private void OnAdvancedColorChanged(DisplayInformation sender, object args) => Read();

    private void OnWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        if (args.DidPositionChange)
        {
            Read();
        }
    }

    private void Read()
    {
        var next = DisplayColor.Sdr;
        try
        {
            if (_display?.GetAdvancedColorInfo() is { } info)
            {
                next = new DisplayColor(info.CurrentAdvancedColorKind == DisplayAdvancedColorKind.HighDynamicRange, info.MaxLuminanceInNits);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Reading the player's monitor's HDR state failed; the player stays in SDR");
        }
        if (next == _current)
        {
            return;
        }
        _current = next;
        _changed(next);
    }

    public void Dispose()
    {
        if (_window is not null)
        {
            _window.Changed -= OnWindowChanged;
        }
        if (_display is not null)
        {
            _display.AdvancedColorInfoChanged -= OnAdvancedColorChanged;
            _display.Dispose();
        }
    }
}
