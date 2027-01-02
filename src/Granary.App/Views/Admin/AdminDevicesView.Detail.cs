using System.Globalization;
using System.Text.Json;
using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminDevicesView
{
    private void DrawDetail()
    {
        var body = DetailBody.Children;
        body.Clear();
        if (ViewModel.Selected is not { } device)
        {
            string key = ViewModel.IsError ? "loadError" : "empty";
            var hint = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 10,
                Margin = new Thickness(4, 95, 4, 95),
            };
            hint.Children.Add(new FontIcon { Glyph = "\uE772", FontSize = 28, Foreground = Paint("SiloMutedBrush") });
            foreach (var line in new[] { Label(Text($"detail.{key}Title"), 16, strong: true), Label(Text($"detail.{key}Body"), muted: true) })
            {
                line.TextAlignment = TextAlignment.Center;
                hint.Children.Add(line);
            }
            body.Add(hint);
            return;
        }
        var now = App.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var row = ViewModel.CurrentRow ?? new RegisteredDevice(device, 0, now);
        var title = new StackPanel { Spacing = 5 };
        title.Children.Add(Label(row.Name, 17, strong: true));
        title.Children.Add(Label(string.Join(" · ", new[] { row.Owner, device.DevicePlatform, row.Version }
            .Where(part => !string.IsNullOrWhiteSpace(part))), 12, muted: true));
        var id = Label(device.DeviceId, 11, muted: true);
        id.FontFamily = new FontFamily("Consolas");
        id.IsTextSelectionEnabled = true;
        title.Children.Add(id);
        var user = AdminIcon.Put(ActionButton("", style: "AdminSmallOutlineButtonStyle"), "ArrowUpRight", Text("detail.openUser"), 12, trailing: true);
        user.Click += (_, _) => UserRequested?.Invoke(device.UserId);
        body.Add(Pair(title, user));

        var controls = new WrapPanel { HorizontalSpacing = 2 };
        var only = ActionButton(Text("settingsScope.overrides") + "   " + AdminText.Count(ViewModel.Overrides.Count));
        var all = ActionButton(Text("settingsScope.allSettings"));
        Highlight(only, !ViewModel.ShowAll);
        Highlight(all, ViewModel.ShowAll);
        only.IsEnabled = ViewModel.Overrides.Count > 0;
        all.IsEnabled = ViewModel.Profiles.Count > 0;
        only.Click += (_, _) => { ViewModel.SetScope(false); Draw(); };
        all.Click += (_, _) => { ViewModel.SetScope(true); Draw(); };
        controls.Children.Add(only);
        controls.Children.Add(all);
        body.Add(controls);
        if (!only.IsEnabled && all.IsEnabled)
        {
            body.Add(Label(Text("settingsScope.noOverrides"), 12, muted: true));
        }

        if (device.Connections.Count > 0)
        {
            var links = new StackPanel { Spacing = 10 };
            links.Children.Add(Label(AppText.Get("web.admin.common.deviceConnections.title"), 14, strong: true));
            foreach (var link in device.Connections)
            {
                var lines = new StackPanel { Spacing = 5 };
                lines.Children.Add(Label(DeviceConnectionText.Title(link.Connection), strong: true));
                foreach (string line in DeviceConnectionText.Lines(link, now))
                {
                    lines.Children.Add(Label(line, 12, muted: true));
                }
                if (link.LearnedLimit is null)
                {
                    links.Children.Add(lines);
                    continue;
                }
                var remove = ActionButton(AppText.Get("web.admin.common.deviceConnections.clearLimit"), style: "AdminSmallOutlineButtonStyle");
                remove.Click += async (_, _) =>
                {
                    if (ViewModel.Ready && await ConfirmAsync(link, now))
                    {
                        await ViewModel.ResetLimitAsync(link);
                    }
                };
                links.Children.Add(Pair(lines, remove));
            }
            body.Add(new ScrollViewer
            {
                Content = links,
                MaxHeight = 320,
                HorizontalScrollMode = ScrollMode.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            });
        }

        if (ViewModel.Profiles.Count == 0)
        {
            var key = ViewModel.IsError ? "loadError" : "noProfiles";
            body.Add(Label(Text($"detail.{key}Title"), 15, strong: true));
            body.Add(Label(Text($"detail.{key}Body"), muted: true));
            return;
        }
        int profiles = ViewModel.Profiles.Count;
        var readout = new WrapPanel { HorizontalSpacing = 14, VerticalSpacing = 12 };
        Metric("overrides", AdminText.Count(device.OverrideCount), AppText.Get("web.admin.devices.readout.acrossProfiles",
            ("count", profiles), ("count_text", AppText.Number(profiles))));
        Metric("profilesTouched", string.Join(", ", ViewModel.Profiles.Take(2).Select(p => p.ProfileName)),
            profiles > 2 ? AppText.Get("web.admin.devices.readout.moreProfiles", "count", profiles - 2)
                : string.Join(" / ", ViewModel.Profiles.Select(p => AdminText.Count(p.OverrideCount))));
        Metric("status", Text(row.Anomaly ? "readout.statusAnomaly" : "readout.statusNormal"),
            row.Anomaly ? Text("detail.anomalyBadge") : AppText.Get("web.admin.devices.readout.aligned", "platform", row.PlatformName));
        Metric("lastUpdate", row.LastUpdate, device.LastUpdated is { } date ? DateText.MediumDate(date.LocalDateTime) : AdminText.None);
        body.Add(new Border { Child = readout, Padding = new Thickness(0, 12, 0, 12),
            BorderBrush = Paint("SiloBorderBrush"), BorderThickness = new Thickness(0, 1, 0, 1) });
        if (row.Anomaly)
        {
            var reason = Label(row.Explanation, 12);
            reason.Foreground = Paint("SiloWarningBrush");
            body.Add(Warning(reason));
        }

        var tabs = new WrapPanel { HorizontalSpacing = 4 };
        foreach (var profile in ViewModel.Profiles)
        {
            string name = string.IsNullOrWhiteSpace(profile.ProfileName) ? profile.ProfileId : profile.ProfileName;
            var tab = ActionButton(name + "   " + AdminText.Count(profile.OverrideCount));
            Highlight(tab, profile.ProfileId == ViewModel.ProfileId);
            tab.Click += (_, _) =>
            {
                if (!ViewModel.Ready)
                {
                    return;
                }
                ViewModel.ChooseProfile(profile.ProfileId);
                DrawDetail();
            };
            tabs.Children.Add(tab);
        }
        AutomationProperties.SetName(tabs, AppText.Get("web.admin.common.deviceOverrides.tabs.label"));
        body.Add(tabs);
        int overrides = ViewModel.Overrides.Count;
        int inherited = ViewModel.Settings.Count - overrides;
        string summary = AppText.Get("web.admin.common.deviceOverrides.summary.overrides", ("count", overrides), ("count_text", AppText.Number(overrides)));
        if (inherited > 0)
        {
            summary += " · " + AppText.Get("web.admin.common.deviceOverrides.summary.inherited",
                ("count", inherited), ("count_text", AppText.Number(inherited)));
        }
        var reset = AdminIcon.Put(ActionButton(""), "RotateCcw", AppText.Get("web.admin.common.deviceOverrides.summary.resetAll"), 12, 4);
        reset.IsEnabled = overrides > 0;
        var selected = ViewModel.Profiles.First(p => p.ProfileId == ViewModel.ProfileId);
        reset.Click += async (_, _) =>
        {
            if (await ConfirmAsync(AppText.Get("web.admin.devices.resetProfile.title", "name", selected.ProfileName), "resetProfile"))
            {
                await ViewModel.ResetProfileAsync(device, selected.ProfileId);
            }
        };
        body.Add(Pair(Label(summary, 12, muted: true), reset));
        foreach (var setting in ViewModel.ShowAll ? ViewModel.Settings : ViewModel.Overrides)
        {
            body.Add(SettingControl(setting));
        }

        void Metric(string key, string value, string detail)
        {
            var stack = new StackPanel { Spacing = 4, MaxWidth = 140 };
            stack.Children.Add(Label(Text("readout." + key), 11, muted: true));
            stack.Children.Add(Label(value, 14, strong: true));
            stack.Children.Add(Label(detail, 11, muted: true));
            readout.Children.Add(stack);
        }
    }

    private static IconLine Warning(TextBlock text)
    {
        var line = AdminIcon.Line("AlertTriangle", text, 12, Paint("SiloWarningBrush"));
        line.IconTop = 2;
        return line;
    }

    private UIElement SettingControl(DeviceSettingRow row)
    {
        var box = new StackPanel
        {
            Spacing = 7,
            Padding = new Thickness(0, 12, 0, 6),
            BorderBrush = Paint("SiloSettingsHairlineBrush"),
            BorderThickness = new Thickness(0, 1, 0, 0),
        };
        var top = new StackPanel { Spacing = 4 };
        top.Children.Add(Label(row.Title, 13, strong: true));
        var source = Label(row.Source, 11, muted: true);
        if (row.Overridden)
        {
            source.Foreground = Paint("SiloInfoBrush");
        }
        top.Children.Add(source);
        if (row.Overridden)
        {
            var reset = AdminIcon.Put(ActionButton(""), "RotateCcw", AppText.Get("web.admin.common.deviceOverrides.reset"), 12, 4);
            reset.Click += async (_, _) =>
            {
                if (await ConfirmAsync(Text("resetSetting.title"), "resetSetting"))
                {
                    await ViewModel.ResetAsync(row);
                }
            };
            box.Children.Add(Pair(top, reset));
        }
        else
        {
            box.Children.Add(top);
        }
        if (row.Definition?.Description is { Length: > 0 } description)
        {
            box.Children.Add(Label(description, 12, muted: true));
        }
        if (row.Warning.Length > 0)
        {
            var warning = Label(row.Warning, 12);
            warning.Foreground = Paint("SiloWarningBrush");
            box.Children.Add(Warning(warning));
        }
        if (row.Definition is not { } definition)
        {
            var raw = Label(row.Raw, 12);
            raw.FlowDirection = FlowDirection.LeftToRight;
            box.Children.Add(raw);
            return box;
        }

        switch (definition.Type)
        {
            case "boolean":
                var toggle = new ToggleSwitch { IsOn = row.Value.ValueKind == JsonValueKind.True, OnContent = "", OffContent = "", MinWidth = 0 };
                AutomationProperties.SetName(toggle, row.Title);
                toggle.Toggled += async (_, _) =>
                {
                    if (!_building && ViewModel.Ready)
                    {
                        await ViewModel.SaveAsync(row, toggle.IsOn ? "true" : "false");
                    }
                };
                box.Children.Add(toggle);
                break;
            case "enum":
            case "integerChoice":
            case "language_tag":
                var options = definition.Options.ToList();
                if (definition.Nullable)
                {
                    options.Insert(0, "null");
                }
                if (!options.Contains(row.Raw, StringComparer.Ordinal))
                {
                    options.Add(row.Raw);
                }
                var select = new ComboBox
                {
                    MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Stretch,
                    ItemsSource = options.Select(key => key == "null" ? AppText.Get("web.admin.common.deviceOverrides.source.appDefault")
                        : definition.OptionName(key)).ToArray(),
                    SelectedIndex = options.IndexOf(row.Raw),
                };
                AutomationProperties.SetName(select, row.Title);
                select.SelectionChanged += async (_, _) =>
                {
                    if (!_building && ViewModel.Ready && select.SelectedIndex >= 0)
                    {
                        await ViewModel.SaveAsync(row, options[select.SelectedIndex]);
                    }
                };
                box.Children.Add(select);
                break;
            case "integer":
            case "number":
                var number = new NumberBox
                {
                    Minimum = (double)(definition.Minimum ?? -100000),
                    Maximum = (double)(definition.Maximum ?? 100000),
                    SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
                    SmallChange = definition.Type == "number" ? 0.05 : 1,
                    Value = row.Value.ValueKind == JsonValueKind.Number && row.Value.TryGetDouble(out var value) && double.IsFinite(value)
                        ? value : double.NaN,
                    MinWidth = 0,
                };
                AutomationProperties.SetName(number, row.Title);
                var save = ActionButton(AppText.Get("common.save"), style: "AdminSmallOutlineButtonStyle");
                save.Click += async (_, _) =>
                {
                    string input = double.IsNaN(number.Value) ? "" : number.Value.ToString("G12", CultureInfo.InvariantCulture);
                    await ViewModel.SaveAsync(row, input);
                };
                box.Children.Add(Pair(number, save));
                break;
            default:
                bool panel = row.Key is "playback.subtitle_appearance" or "playback.subtitle_brightness";
                var edit = ActionButton(definition.Type == "string" ? row.Title :
                    AppText.Get(panel ? "web.admin.common.deviceOverrides.edit.customize" : "web.admin.common.deviceOverrides.edit.json"),
                    style: "AdminSmallOutlineButtonStyle");
                edit.Click += async (_, _) => await EditAsync(row);
                box.Children.Add(edit);
                break;
        }
        return box;
    }
}
