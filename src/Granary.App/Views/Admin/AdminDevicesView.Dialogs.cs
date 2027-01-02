using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Playback;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDevicesView
{
    private Task<bool> ConfirmAsync(string title, string key) =>
        DialogAsync(title, Label(Text(key + ".description")), Text(key + ".confirm"), AdminDialogs.Default);

    private Task<bool> ConfirmAsync(DeviceLink link, DateTimeOffset now)
    {
        string action = AppText.Get("web.admin.common.deviceConnections.clearLimit");
        var details = new StackPanel { Spacing = 6 };
        details.Children.Add(Label(DeviceConnectionText.Title(link.Connection), strong: true));
        foreach (string line in DeviceConnectionText.Lines(link, now))
        {
            details.Children.Add(Label(line, muted: true));
        }
        return DialogAsync(action, details, action, AdminDialogs.Default);
    }

    private async Task<bool> DialogAsync(string title, UIElement body, string primary, double width, Func<bool>? valid = null)
    {
        if (!_active || !ViewModel.Ready || _dialog is not null || XamlRoot is null)
        {
            return false;
        }
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = title,
            PrimaryButtonText = primary,
            CloseButtonText = AppText.Get("common.cancel"),
            DefaultButton = ContentDialogButton.Close,
            Content = new ScrollViewer
            {
                Content = body,
                MaxHeight = Math.Max(160, XamlRoot.Size.Height - 230),
                HorizontalScrollMode = ScrollMode.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            },
        };
        AdminDialogs.Dress(dialog, width);
        if (valid is not null)
        {
            dialog.PrimaryButtonClick += (_, args) => args.Cancel = !valid();
        }
        _dialog = dialog;
        try
        {
            var result = await dialog.ShowLocalizedAsync();
            return _active && ViewModel.Ready && result == ContentDialogResult.Primary;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return false;
        }
        finally
        {
            _dialog = null;
        }
    }

    private async Task EditAsync(DeviceSettingRow row)
    {
        if (row.Definition is null || !ViewModel.Ready)
        {
            return;
        }
        var content = new StackPanel { Spacing = 12, Padding = new Thickness(0, 0, 16, 0) };
        Func<string> read;
        if (row.Key == "playback.subtitle_appearance")
        {
            read = Appearance(content, row);
        }
        else if (row.Key == "playback.subtitle_brightness")
        {
            var initial = SubtitleBrightness.From(row.Value);
            var preview = new SubtitlePreview { IsCompact = true };
            content.Children.Add(preview);
            var sdr = Brightness("brightnessSdr", initial.Sdr);
            var hdr = Brightness("brightnessHdr", initial.Hdr);
            var dv = Brightness("brightnessDolbyVision", initial.DolbyVision);
            preview.Brightness = sdr.Value;
            read = () => new SubtitleBrightness((int)sdr.Value, (int)hdr.Value, (int)dv.Value).ToJson().GetRawText();

            Slider Brightness(string key, int number)
            {
                var slider = new Slider
                {
                    Header = AppText.Get($"web.settings.subtitlePanel.{key}"),
                    Minimum = SubtitleBrightness.Min, Maximum = SubtitleBrightness.Max, StepFrequency = 1, Value = number,
                };
                slider.ValueChanged += (_, args) => preview.Brightness = args.NewValue;
                content.Children.Add(slider);
                return slider;
            }
        }
        else
        {
            bool json = row.Definition.Type == "object";
            var editor = new TextBox
            {
                Text = row.Raw,
                FlowDirection = FlowDirection.LeftToRight,
                AcceptsReturn = json,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = json ? 180 : 36,
                MaxLength = json ? 0 : 64,
                FontFamily = new FontFamily("Consolas"),
            };
            AutomationProperties.SetName(editor, row.Title);
            content.Children.Add(editor);
            read = () => editor.Text;
        }
        var error = Label("", 12);
        error.Foreground = Paint("SiloDestructiveBrush");
        content.Children.Add(error);
        if (await DialogAsync(row.Title, content, Text("jsonEditor.save"), AdminDialogs.Wide, () =>
        {
            bool valid = row.Definition.TryValue(read(), out _);
            if (!valid)
            {
                error.Text = AppText.Get("web.admin.common.users.deviceOverrideSaveFailed");
            }
            return valid;
        }))
        {
            await ViewModel.SaveAsync(row, read());
        }
    }

    // A separate editor for a remote profile. No call to the current viewer's playback settings.
    private static Func<string> Appearance(StackPanel content, DeviceSettingRow row)
    {
        var editor = new SubtitleAppearanceEditor();
        editor.Show(SubtitleAppearance.From(row.Value));
        var preview = new SubtitlePreview { IsCompact = true, Appearance = editor.Appearance };
        content.Children.Add(preview);
        editor.Edited += (_, _) => preview.Appearance = editor.Appearance;
        Select("text.fontSize", editor.FontSizeChoices, editor.SelectedFontSize, v => editor.SelectedFontSize = v);
        Select("text.fontFamily", editor.FontFamilyChoices, editor.SelectedFontFamily, v => editor.SelectedFontFamily = v);
        Color("text.fontColor", editor.FontColorSwatches, editor.PickFontColor);
        Opacity("text.opacity", editor.TextOpacity, value => editor.TextOpacity = value);
        var outline = new CheckBox { Content = AppText.Get("web.settings.subtitleAppearance.text.outline"), IsChecked = editor.TextOutline };
        outline.Click += (_, _) => editor.TextOutline = outline.IsChecked == true;
        content.Children.Add(outline);
        Color("text.outlineColor", editor.OutlineColorSwatches, editor.PickOutlineColor);
        Select("background.style", editor.BackgroundStyleChoices, editor.SelectedBackgroundStyle, v => editor.SelectedBackgroundStyle = v);
        Color("background.color", editor.BackgroundColorSwatches, editor.PickBackgroundColor);
        Opacity("background.opacity", editor.BackgroundOpacity, value => editor.BackgroundOpacity = value);
        Select("background.position", editor.PositionChoices, editor.SelectedPosition, v => editor.SelectedPosition = v);
        return () => editor.Appearance.ToJson().GetRawText();

        void Select(string field, IReadOnlyList<SettingChoice> choices, SettingChoice? current, Action<SettingChoice> apply)
        {
            var select = new ComboBox
            {
                Header = AppText.Get($"web.settings.subtitleAppearance.{field}"),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                ItemsSource = choices.Select(v => v.Label).ToArray(),
                SelectedIndex = current is null ? -1 : choices.ToList().IndexOf(current),
            };
            select.SelectionChanged += (_, _) =>
            {
                if (select.SelectedIndex >= 0)
                {
                    apply(choices[select.SelectedIndex]);
                }
            };
            content.Children.Add(select);
        }

        void Color(string field, IReadOnlyList<ColorSwatch> swatches, Action<string> apply)
        {
            var options = swatches.Select(c => new SettingChoice(c.Hex, c.Label)).ToArray();
            Select(field, options, options.FirstOrDefault(v => v.Value == swatches.FirstOrDefault(c => c.IsSelected)?.Hex), v => apply(v.Value));
        }

        void Opacity(string field, double initial, Action<double> apply)
        {
            var range = new Slider { Header = AppText.Get($"web.settings.subtitleAppearance.{field}"), Minimum = 0, Maximum = 100, Value = initial };
            range.ValueChanged += (_, args) => apply(args.NewValue);
            content.Children.Add(range);
        }
    }
}
