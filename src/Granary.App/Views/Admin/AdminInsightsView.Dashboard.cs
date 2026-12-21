using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Granary.App.Views.Admin;

public sealed partial class AdminInsightsView
{
    private sealed record Pin(string Widget, string Title);
    private readonly List<WeakReference<Button>> _pinButtons = [];

    private async Task ReadPinsAsync(int visit)
    {
        await _model.ReadLayoutAsync();
        if (_active && _visit == visit)
        {
            ShowPins();
        }
    }

    private void AddPin(Panel actions, string widget, string title)
    {
        var button = new Button
        {
            Style = (Style)Resources["SiloSettingsGhostButtonStyle"],
            Tag = new Pin(widget, title), MinHeight = 28, Padding = new Thickness(8, 2, 8, 2),
            CornerRadius = new CornerRadius(8),
        };
        button.Click += OnPin;
        _pinButtons.RemoveAll(item => !item.TryGetTarget(out _));
        _pinButtons.Add(new(button));
        ShowPin(button);
        actions.Children.Add(button);
    }

    private void ShowPins()
    {
        foreach (var weak in _pinButtons)
        {
            if (weak.TryGetTarget(out var button))
            {
                ShowPin(button);
            }
        }
    }

    private void ShowPin(Button button)
    {
        var pin = (Pin)button.Tag;
        bool placed = _model.Placed(pin.Widget);
        button.Visibility = Show(placed || _model.CanPin);
        button.IsEnabled = placed || _model.CanPin;
        var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        line.Children.Add(new FontIcon { Glyph = placed ? "\uE73E" : "\uECA5", FontSize = 14, Foreground = Brush("Muted") });
        line.Children.Add(Label(Text(placed ? "addToDashboard.onDashboard" : "addToDashboard.add"), 12, "Medium"));
        button.Content = line;
        AutomationProperties.SetName(button, AppText.Get(
            placed ? "web.admin.insights.addToDashboard.onDashboardLabel" : "web.admin.insights.addToDashboard.addLabel",
            ("chart", pin.Title)));
        ToolTipService.SetToolTip(button, placed ? pin.Title : Text("addToDashboard.hint"));
    }

    private async void OnPin(object sender, RoutedEventArgs e)
    {
        if (!_active || sender is not Button { Tag: Pin pin })
        {
            return;
        }
        if (_model.Placed(pin.Widget))
        {
            DashboardRequested?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (!_model.CanPin)
        {
            return;
        }
        int visit = _visit;
        bool saved = false;
        try
        {
            var save = _model.PinAsync(pin.Widget, _range);
            ShowPins();
            saved = await save;
        }
        catch (Exception)
        {
            // The feedback below also covers a server that returned an unreadable layout.
        }
        if (_active && visit == _visit)
        {
            ShowPins();
            PinFeedback.Severity = saved ? InfoBarSeverity.Success : InfoBarSeverity.Warning;
            PinFeedback.Message = saved ? AppText.Get("web.admin.insights.addToDashboard.added", ("chart", pin.Title))
                : AppText.Get("granary.admin.insights.saveFailed");
            PinFeedback.IsOpen = true;
        }
    }

    internal static Border DashboardWidget(InsightSection section)
    {
        var stack = new StackPanel { Spacing = 16 };
        var title = Label(section.Title, 14, "Bold", "Foreground");
        AutomationProperties.SetHeadingLevel(title, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level2);
        stack.Children.Add(title);
        if (section.Plots is { Length: > 0 } plots)
        {
            stack.Children.Add(PlotContent(plots[0]));
        }
        else if (section.Heatmap && section.Rows.Length > 0)
        {
            stack.Children.Add(Heatmap(section.Rows, compact: true));
        }
        else
        {
            stack.Children.Add(RankedRows(section, null));
        }
        return Panel(stack, 20);
    }
}
