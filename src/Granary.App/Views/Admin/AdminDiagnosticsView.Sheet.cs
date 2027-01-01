using Granary.App.Controls;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDiagnosticsView
{
    /// <summary>AdminDiagnostics.tsx opens a right sheet with a fixed heading and separately scrollable report.</summary>
    private void ShowDetail(DiagnosticRow row, Button opener)
    {
        var root = XamlRoot;
        var layout = new Grid
        {
            Background = BrushFor("SiloBackgroundBrush"),
            BorderBrush = BrushFor("SiloBorderBrush"),
            BorderThickness = new Thickness(1, 0, 0, 0),
            Padding = new Thickness(20),
            RowSpacing = 16,
            RequestedTheme = ElementTheme.Dark,
            TabFocusNavigation = Microsoft.UI.Xaml.Input.KeyboardNavigationMode.Cycle,
        };
        var sheet = new Popup
        {
            XamlRoot = root,
            Child = layout,
            IsLightDismissEnabled = true,
            LightDismissOverlayMode = LightDismissOverlayMode.On,
            ShouldConstrainToRootBounds = true,
        };
        _sheet = sheet;
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var heading = new Grid();
        var title = new StackPanel { Spacing = 5, Margin = new Thickness(0, 0, 52, 0) };
        title.Children.Add(Line(row.ShortId, 20, mono: true));
        title.Children.Add(Line(row.Caption, 13, muted: true));
        heading.Children.Add(title);
        var close = new Button
        {
            Content = new FontIcon { Glyph = "\uE711", FontSize = 14 },
            Style = (Style)Resources["AdminRowIconButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
        };
        AutomationProperties.SetName(close, AppText.Get("web.admin.requests.detail.close"));
        close.Click += (_, _) => sheet.IsOpen = false;
        heading.Children.Add(close);
        layout.Children.Add(heading);
        var body = new StackPanel { Spacing = 16, Padding = new Thickness(0, 0, 12, 24) };
        var scroller = new ScrollViewer
        {
            Content = body,
            HorizontalScrollMode = ScrollMode.Disabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        Grid.SetRow(scroller, 1);
        layout.Children.Add(scroller);

        var links = new List<HyperlinkButton>();
        var actions = new WrapPanel();
        var download = new Button { Style = (Style)Resources["AdminPrimaryButtonStyle"], IsEnabled = row.Ready };
        var delete = new Button { Style = (Style)Resources["AdminDestructiveButtonStyle"] };
        AdminIcon.Put(download, "Download", Text("download"), 16, 8);
        AdminIcon.Put(delete, "Trash", Text("delete"), 16, 8);
        var error = Line("", 13);
        error.Foreground = BrushFor("SiloDestructiveBrush");
        error.Visibility = Visibility.Collapsed;
        download.Click += async (_, _) => await CommandAsync(() => DownloadAsync(row));
        delete.Click += async (_, _) => await CommandAsync(() => DeleteAsync(row));
        actions.Children.Add(download);
        actions.Children.Add(delete);
        body.Children.Add(actions);
        body.Children.Add(error);
        if (!row.Ready)
        {
            body.Children.Add(Line(Text("onlyReadyDownloadable"), 12, muted: true));
        }
        body.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16),
            Background = BrushFor("SiloSurfaceBrush"),
            Child = Fields(("device", row.Device), ("os", row.OperatingSystem), ("app", row.App)),
        });
        body.Children.Add(Fields(("state", row.State), ("user", row.User), ("profile", row.Profile), ("captured", row.Captured),
            ("received", row.Received), ("formFactor", row.FormFactor), ("compressed", row.Bundle),
            ("uncompressed", row.Original), ("reportId", row.Id)));
        if (row.HasSummary)
        {
            body.Children.Add(Line(Text("crashSummary"), 15));
            body.Children.Add(Line(row.Summary, 13, mono: true));
        }
        body.Children.Add(Line(Text("playbackSessions"), 15));
        if (row.PlaybackSessions.Count == 0)
        {
            body.Children.Add(Line(Text("noPlaybackSessions"), muted: true));
        }
        foreach (string session in row.PlaybackSessions.Where(id => !string.IsNullOrWhiteSpace(id)))
        {
            var link = new HyperlinkButton { FontFamily = new FontFamily("Consolas"), Padding = new Thickness(0) };
            AdminIcon.Put(link, "ExternalLink", session, 12, trailing: true);
            link.Click += (_, _) =>
            {
                if (_active && ReferenceEquals(ViewModel.Selected, row))
                {
                    sheet.IsOpen = false;
                    SessionRequested?.Invoke(this, session);
                }
            };
            links.Add(link);
            body.Children.Add(link);
        }
        body.Children.Add(Line(Text("manifestJson"), 15));
        body.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12),
            Background = BrushFor("SiloSurfaceBrush"),
            Child = Line(row.Manifest, 12, mono: true),
        });

        void Fit()
        {
            layout.Width = Math.Min(768, root.Size.Width);
            layout.Height = root.Size.Height;
            sheet.HorizontalOffset = FlowDirection == FlowDirection.RightToLeft ? 0 : root.Size.Width - layout.Width;
        }
        void Resize(XamlRoot sender, XamlRootChangedEventArgs e) => Fit();
        Fit();
        layout.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape && sheet.IsLightDismissEnabled)
            {
                e.Handled = true;
                sheet.IsOpen = false;
            }
        };
        sheet.Opened += (_, _) =>
        {
            root.Changed += Resize;
            close.Focus(FocusState.Programmatic);
        };
        sheet.Closed += (_, _) =>
        {
            root.Changed -= Resize;
            _sheet = null;
            ViewModel.CloseDetail();
            if (_active && opener.IsLoaded)
            {
                opener.Focus(FocusState.Programmatic);
            }
        };
        sheet.IsOpen = true;

        async Task CommandAsync(Func<Task> command)
        {
            error.Visibility = Visibility.Collapsed;
            error.Text = "";
            foreach (var link in links)
            {
                link.IsEnabled = false;
            }
            sheet.IsLightDismissEnabled = false;
            close.IsEnabled = false;
            body.IsHitTestVisible = false;
            download.IsEnabled = delete.IsEnabled = false;
            try
            {
                await RunAsync(command);
                if (ViewModel.IsError)
                {
                    error.Text = ViewModel.Message;
                    error.Visibility = Visibility.Visible;
                }
            }
            finally
            {
                foreach (var link in links)
                {
                    link.IsEnabled = true;
                }
                body.IsHitTestVisible = true;
                sheet.IsLightDismissEnabled = true;
                close.IsEnabled = delete.IsEnabled = true;
                download.IsEnabled = row.Ready;
            }
        }
    }

    private static ColumnsPanel Fields(params (string Key, string Value)[] entries)
    {
        var grid = new ColumnsPanel { MinColumnWidth = 170, MaxColumns = 3, Spacing = 16 };
        foreach (var (key, value) in entries)
        {
            var pair = new StackPanel { Spacing = 4 };
            pair.Children.Add(Line(Text(key), 12, muted: true));
            pair.Children.Add(Line(string.IsNullOrEmpty(value) ? AdminText.None : value, mono: key is "profile" or "reportId"));
            grid.Children.Add(pair);
        }
        return grid;
    }

    private static Brush BrushFor(string key) => (Brush)Application.Current.Resources[key];

    private static string Text(string field) => AppText.Get($"web.admin.diagnostics.detail.{field}");

    private static TextBlock Line(string text, int size = 14, bool muted = false, bool mono = false) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = mono ? Microsoft.UI.Text.FontWeights.Normal : Microsoft.UI.Text.FontWeights.Medium,
        FontFamily = mono ? new FontFamily("Consolas") : (FontFamily)Application.Current.Resources["SiloFontMedium"],
        Foreground = BrushFor(muted ? "SiloMutedBrush" : "SiloForegroundBrush"),
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = true,
    };
}
