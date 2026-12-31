using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Views.Admin;

/// <summary>The web's end sheet. The heading remains visible as the details scroll within the current window.</summary>
internal sealed class AdminSideSheet
{
    private readonly Popup _popup;
    private readonly Button _close;
    private readonly Grid _frame;

    public StackPanel Body { get; } = new() { Spacing = 16, Padding = new Thickness(0, 0, 12, 24) };

    public AdminSideSheet(FrameworkElement owner, Button opener, string title, string caption, double maximumWidth = 672)
    {
        var root = owner.XamlRoot;
        _frame = new Grid
        {
            Background = BrushFor("SiloBackgroundBrush"),
            BorderBrush = BrushFor("SiloBorderBrush"),
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(20),
            RowSpacing = 16,
            FlowDirection = owner.FlowDirection,
            RequestedTheme = ElementTheme.Dark,
            TabFocusNavigation = KeyboardNavigationMode.Cycle,
        };
        _popup = new Popup
        {
            XamlRoot = root,
            Child = _frame,
            IsLightDismissEnabled = true,
            LightDismissOverlayMode = LightDismissOverlayMode.On,
            ShouldConstrainToRootBounds = true,
        };
        _frame.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var top = new Grid();
        var labels = new StackPanel { Spacing = 5, Margin = new Thickness(0, 0, 44, 0) };
        labels.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 19,
            FontFamily = (FontFamily)Application.Current.Resources["SiloFontSemiBold"],
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 3,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        if (!string.IsNullOrEmpty(caption))
        {
            labels.Children.Add(new TextBlock
            {
                Text = caption,
                TextWrapping = TextWrapping.Wrap,
                Foreground = BrushFor("SiloMutedBrush"),
                FontSize = 13,
            });
        }
        top.Children.Add(labels);
        _close = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 14 },
            Style = (Style)owner.Resources["AdminRowIconButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(_close, AppText.Get("web.ui.close"));
        _close.Click += (_, _) => Close();
        top.Children.Add(_close);
        _frame.Children.Add(top);
        var scroller = new ScrollViewer
        {
            Content = Body,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Grid.SetRow(scroller, 1);
        _frame.Children.Add(scroller);

        void Fit()
        {
            _frame.Width = Math.Min(maximumWidth, root.Size.Width);
            _frame.Height = root.Size.Height;
            _popup.HorizontalOffset = owner.FlowDirection == FlowDirection.RightToLeft ? 0 : root.Size.Width - _frame.Width;
        }
        void Resize(XamlRoot sender, XamlRootChangedEventArgs e) => Fit();
        Fit();
        _frame.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape && _popup.IsLightDismissEnabled)
            {
                e.Handled = true;
                Close();
            }
        };
        _popup.Opened += (_, _) =>
        {
            root.Changed += Resize;
            _close.Focus(FocusState.Programmatic);
        };
        _popup.Closed += (_, _) =>
        {
            root.Changed -= Resize;
            Closed?.Invoke(this, EventArgs.Empty);
            if (opener.IsLoaded && owner.IsLoaded)
            {
                opener.Focus(FocusState.Programmatic);
            }
        };
    }

    public event EventHandler? Closed;

    public void Show() => _popup.IsOpen = true;
    public void Close() => _popup.IsOpen = false;

    private static Brush BrushFor(string name) => (Brush)Application.Current.Resources[name];
}
