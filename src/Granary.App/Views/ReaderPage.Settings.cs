using System.Text.Json.Nodes;
using Granary.Core.Reader;
using Granary.Core.Texts;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Windows.System.Display;
using Windows.UI;

namespace Granary.App.Views;

public sealed partial class ReaderPage
{
    private DisplayRequest? _display;

    private void DrawSettings()
    {
        var prefs = _vm.Settings;
        var body = PanelBody.Children;
        bool text = _vm.Book?.IsText == true;
        bool comic = _vm.Book?.Format is "cbr" or "cbz";

        var reset = ActionButton(T("settings.reset"), () => Set(new(), refresh: true), outline: true);
        reset.HorizontalContentAlignment = HorizontalAlignment.Center;
        LabelControl(reset, T("settings.resetAria"));
        body.Add(reset);
        body.Add(Label(T("settings.theme"), bold: true));
        var themes = new Grid { ColumnSpacing = 6 };
        string[] keys = ["light", "sepia", "dark"];
        for (int i = 0; i < keys.Length; i++)
        {
            string key = keys[i];
            themes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var choice = ActionButton(T("theme." + key), () => Set(_vm.Settings with { Theme = key }, true), outline: true);
            choice.Background = Paper(key);
            choice.BorderThickness = new Thickness(key == prefs.Theme ? 2 : 1);
            if (key == prefs.Theme)
            {
                choice.BorderBrush = (Brush)Application.Current.Resources["SiloPrimaryBrush"];
            }
            choice.Foreground = new SolidColorBrush(key == "dark" ? Microsoft.UI.Colors.White : Microsoft.UI.Colors.Black);
            choice.Content = T("theme." + key);
            choice.Padding = new Thickness(1, 4, 1, 4);
            choice.FontSize = 12;
            choice.HorizontalContentAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(choice, i);
            themes.Children.Add(choice);
        }
        body.Add(themes);
        if (text)
        {
            body.Add(Label(T("settings.profile"), bold: true));
            foreach (string key in new[] { "comfortable", "accessible", "compact" })
            {
                var profile = ActionButton(T("profile." + key), () => Set(key switch
                {
                    "comfortable" => _vm.Settings with { FontFamily = ReaderSettings.Serif, FontSize = 112, LineHeight = 1.75, Margin = 28 },
                    "accessible" => _vm.Settings with { FontFamily = ReaderSettings.Sans, FontSize = 126, LineHeight = 1.9, Margin = 32 },
                    _ => _vm.Settings with { FontFamily = "inherit", FontSize = 96, LineHeight = 1.5, Margin = 16 },
                }, true), outline: true);
                var summary = new StackPanel { Spacing = 2 };
                summary.Children.Add(Label(T("profile." + key), bold: true));
                summary.Children.Add(Label(T("profile." + key + "Description"), muted: true));
                profile.Content = summary;
                body.Add(profile);
            }
        }

        Switch(T("settings.keepAwake"), _display is not null, KeepAwake);
        if (text)
        {
            DrawVoice();
            body.Add(Label(T("settings.typography"), bold: true));
            List<(string, string)> fonts = [("inherit", T("font.bookDefault")), (ReaderSettings.Serif, T("font.systemSerif")),
                (ReaderSettings.Sans, T("font.systemSans")), (ReaderSettings.Mono, T("font.monospace"))];
            if (!fonts.Any(f => f.Item1 == prefs.FontFamily))
            {
                fonts.Add((prefs.FontFamily, T("font.custom")));
            }
            Choice(T("settings.font"), prefs.FontFamily, fonts, font => Set(_vm.Settings with { FontFamily = font }));
            Range(T("settings.fontSize"), prefs.FontSize, 80, 180, 1, "%", n => Set(_vm.Settings with { FontSize = (int)n }));
        }
        // Images use opacity. Leave brighter text settings intact when opening an image version.
        int maximum = text ? 125 : 100;
        Range(T("settings.brightness"), Math.Min(maximum, prefs.FontBrightness), 70, maximum, 1, "%",
            n => Set(_vm.Settings with { FontBrightness = (int)n }));
        if (text)
        {
            Range(T("settings.lineHeight"), prefs.LineHeight, 1.1, 2.4, .05, "", n => Set(_vm.Settings with { LineHeight = n }));
        }
        Range(T("settings.margin"), prefs.Margin, 0, 64, 1, " px", n => Set(_vm.Settings with { Margin = (int)n }));
        if (text)
        {
            Range(T("settings.width"), prefs.MaxWidth, 42, 96, 1, " ch", n => Set(_vm.Settings with { MaxWidth = (int)n }));
            Switch(T("settings.hyphenation"), prefs.Hyphenation, on => Set(_vm.Settings with { Hyphenation = on }));
        }
        Switch(T("settings.rightToLeft"), prefs.Rtl, on => Set(_vm.Settings with { Rtl = on }));
        if (!comic)
        {
            Switch(T("settings.readingRuler"), prefs.ReadingRuler, on => Set(_vm.Settings with { ReadingRuler = on }, true));
            if (prefs.ReadingRuler)
            {
                Range(T("settings.rulerPosition"), prefs.ReadingRulerTop, 0, 100, 1, "%",
                    n => Set(_vm.Settings with { ReadingRulerTop = n }));
            }
        }
        if (text)
        {
            Choice(T("settings.writingMode"), prefs.WritingMode,
                [("auto", T("writingMode.auto")), ("horizontal-tb", T("writingMode.horizontal")), ("vertical-rl", T("writingMode.vertical"))],
                mode => Set(_vm.Settings with { WritingMode = mode }));
            if (prefs.Flow == "paginated")
            {
                Choice(T("settings.spread"), prefs.Spread, [("auto", T("spread.auto")), ("none", T("spread.single"))],
                    mode => Set(_vm.Settings with { Spread = mode }));
            }
            Choice(T("settings.flow"), prefs.Flow, [("paginated", T("flow.paginated")), ("scrolled", T("flow.scrolled"))],
                mode => Set(_vm.Settings with { Flow = mode }, true));
        }
    }

    private void Choice(string label, string selected, IEnumerable<(string Value, string Name)> options, Action<string> update)
    {
        var choice = new ComboBox { Header = label, HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var (value, name) in options)
        {
            choice.Items.Add(new ComboBoxItem { Content = name, Tag = value });
            if (value == selected)
            {
                choice.SelectedIndex = choice.Items.Count - 1;
            }
        }
        AutomationProperties.SetName(choice, label);
        choice.SelectionChanged += (_, _) =>
        {
            if (choice.IsLoaded && choice.SelectedItem is ComboBoxItem { Tag: string value })
            {
                update(value);
            }
        };
        PanelBody.Children.Add(choice);
    }

    private void Switch(string label, bool on, Action<bool> update)
    {
        var toggle = new ToggleSwitch { IsOn = on, OnContent = "", OffContent = "", MinWidth = 44, Width = 54 };
        AutomationProperties.SetName(toggle, label);
        toggle.Toggled += (_, _) => update(toggle.IsOn);
        var text = Label(label);
        text.VerticalAlignment = VerticalAlignment.Center;
        PanelBody.Children.Add(Line(text, toggle));
    }

    private void Range(string label, double value, double min, double max, double step, string suffix, Action<double> update)
    {
        var number = Label(Format(value), muted: true);
        var slider = new Slider { Minimum = min, Maximum = max, StepFrequency = step, SmallChange = step,
            LargeChange = step * 5, Value = value, IsThumbToolTipEnabled = false };
        AutomationProperties.SetName(slider, label);
        slider.ValueChanged += (_, e) =>
        {
            double adjusted = Math.Round(e.NewValue, 2);
            number.Text = Format(adjusted);
            update(adjusted);
        };
        var group = new StackPanel { Spacing = 1 };
        group.Children.Add(Line(Label(label), number));
        group.Children.Add(slider);
        PanelBody.Children.Add(group);

        string Format(double n) => n.ToString("0.##", AppText.Language.Culture) + suffix;
    }

    private void Set(ReaderSettings value, bool refresh = false)
    {
        _vm.ChangeSettings(value);
        if (refresh && _tab == SettingsTab)
        {
            var offset = PanelScroll.VerticalOffset;
            DrawPanel();
            PanelScroll.ChangeView(null, offset, null, disableAnimation: true);
        }
    }

    private static SolidColorBrush Paper(string theme) => new(theme switch
    {
        "dark" => Color.FromArgb(255, 17, 24, 39),
        "sepia" => Color.FromArgb(255, 244, 236, 216),
        _ => Microsoft.UI.Colors.White,
    });

    private void ApplySettings()
    {
        if (_vm.Book is not { } book)
        {
            return;
        }
        var settings = _vm.Settings;
        Viewport.Background = Paper(settings.Theme);
        if (book.IsText)
        {
            Post(new() { ["type"] = "settings", ["settings"] = JsonNode.Parse(settings.ForDisplay()) });
        }
        else
        {
            Sheet.Opacity = Math.Min(1, settings.FontBrightness / 100d);
            SizePicture();
        }
        PositionRuler();
    }

    private void OnRuler(object sender, RoutedEventArgs e) =>
        Set(_vm.Settings with { ReadingRuler = !_vm.Settings.ReadingRuler }, true);

    private void PositionRuler()
    {
        if (Band is null)
        {
            return;
        }
        var s = _vm.Settings;
        Band.Visibility = Show(s.ReadingRuler && _vm.Book is { Format: not ("cbr" or "cbz") });
        double height = Math.Max(44, 32 * s.FontSize / 100d * s.LineHeight);
        double y = Viewport.ActualHeight * s.ReadingRulerTop / 100 - height / 2;
        Band.Height = height;
        Band.Margin = new Thickness(0, Math.Clamp(y, 0, Math.Max(0, Viewport.ActualHeight - height)), 0, 0);
        AutomationProperties.SetHelpText(Grip, AppText.Get("web.reader.ruler.valueText", "percent", (int)Math.Round(s.ReadingRulerTop)));
    }

    private void OnDragRuler(object sender, ManipulationDeltaRoutedEventArgs e)
    {
        if (Viewport.ActualHeight > 0)
        {
            MoveRuler(100 * e.Delta.Translation.Y / Viewport.ActualHeight);
        }
        e.Handled = true;
    }

    private void MoveRuler(double delta) =>
        Set(_vm.Settings with { ReadingRulerTop = Math.Clamp(_vm.Settings.ReadingRulerTop + delta, 0, 100) });

    private void OnRulerKey(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Up or VirtualKey.Down)
        {
            MoveRuler(e.Key == VirtualKey.Up ? -2 : 2);
            e.Handled = true;
        }
    }

    private void KeepAwake(bool on)
    {
        if (on && _display is null)
        {
            try
            {
                var display = new DisplayRequest();
                display.RequestActive();
                _display = display;
            }
            catch (Exception)
            {
                DrawPanel();
            }
        }
        else if (!on)
        {
            ReleaseDisplay();
        }
    }

    private void ReleaseDisplay()
    {
        if (_display is { } display)
        {
            _display = null;
            try
            {
                display.RequestRelease();
            }
            catch (Exception)
            {
                // The system already reclaimed the display request.
            }
        }
    }
}
