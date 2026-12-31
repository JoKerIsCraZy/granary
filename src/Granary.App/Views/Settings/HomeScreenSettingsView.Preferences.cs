using Granary.App.Controls;
using Granary.Core.Api.Home;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

public sealed partial class HomeScreenSettingsView
{
    private static string Pref(string suffix, params (string Name, object? Value)[] arguments) =>
        AppText.Get($"web.home.preferences.{suffix}", arguments);

    private void DrawPreferences()
    {
        Preferences.Children.Clear();
        PreferencesCard.Visibility = Show(ViewModel.HasPreferences);
        if (!ViewModel.HasPreferences)
        {
            return;
        }
        if (ViewModel.HasPreference(HomeScreenApi.NextUp))
        {
            string combined = AppText.Get("settingsManifest.ui.next_up_mode.option.combined");
            string separate = AppText.Get("settingsManifest.ui.next_up_mode.option.separate");
            var mode = Choice(Pref("nextUpLabel"), [("combined", combined), ("separate", separate)], ViewModel.NextUp, false);
            mode.MaxWidth = 240;
            mode.SelectionChanged += async (_, _) =>
            {
                if (!_drawing && mode.IsLoaded && Key(mode) is { } selected && selected != ViewModel.NextUp)
                {
                    await SavePreferenceAsync(HomeScreenApi.NextUp, selected);
                }
            };
            AddPreference(HomeScreenApi.NextUp, "nextUp", mode, ViewModel.NextUp == "separate" ? separate : combined);
        }
        AddSwitch(HomeScreenApi.NewFirst, "newReleasesFirst", ViewModel.NewFirst);
        AddSwitch(HomeScreenApi.HideWatched, "hideWatched", ViewModel.HideWatched);

        void AddSwitch(string key, string label, bool value)
        {
            if (!ViewModel.HasPreference(key))
            {
                return;
            }
            var toggle = Switch(Pref(label + "Label"), value);
            toggle.Toggled += async (_, _) =>
            {
                if (!_drawing && toggle.IsLoaded)
                {
                    await SavePreferenceAsync(key, toggle.IsOn ? "true" : "false");
                }
            };
            AddPreference(key, label, toggle, Pref(value ? "valueOn" : "valueOff"));
        }
    }

    private void AddPreference(string key, string label, Control control, string value)
    {
        var content = Lines(Pref(label + "Label"), Pref(label + "Help"));
        var inputs = new WrapPanel { HorizontalSpacing = 8, VerticalSpacing = 6, VerticalAlignment = VerticalAlignment.Center };
        inputs.Children.Add(control);
        _focus[key] = control;
        if (ViewModel.OwnPreference(key))
        {
            inputs.Children.Add(SymbolButton("\uE777", Pref("useServerDefault"), () => SavePreferenceAsync(key, null)));
        }
        else
        {
            content.Children.Add(Text(Pref("inherited", ("value", value)), 12, muted: true));
        }
        Preferences.Children.Add(new Border
        {
            Padding = new Thickness(0, 20, 0, 20),
            BorderBrush = BrushFor("SiloBorderBrush"), BorderThickness = new Thickness(0, Preferences.Children.Count == 0 ? 0 : 1, 0, 0),
            Child = _narrow ? Stack(content, inputs) : Columns((1, content), (0, inputs)),
        });
    }

    private async Task SavePreferenceAsync(string key, string? value)
    {
        if (!ViewModel.Ready)
        {
            return;
        }
        _focusKey = key;
        await ViewModel.PreferenceAsync(key, value);
    }
}
