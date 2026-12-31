using System.Text.Json;
using System.Text.Json.Nodes;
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
    private static string Season(string key, params (string Key, object? Value)[] args) => Form($"seasonal.{key}", args);

    private static string Read(JsonElement value, params string[] path)
    {
        foreach (string part in path)
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(part, out value))
            {
                return "";
            }
        }
        return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    private static TextBox DateField(string field, string label, string text) => new()
    {
        Header = Season(field, ("holiday", label)), PlaceholderText = Season("datePlaceholder"),
        Text = text, MaxLength = 5, FlowDirection = FlowDirection.LeftToRight,
    };

    private void SeasonalFields(RowForm form)
    {
        const string family = "family_movie_night";
        var recipe = form.Recipe;
        var body = form.Parameters.Children;
        if (ViewModel.Seasons is not { } catalog)
        {
            body.Add(Text(Season("failed"), muted: true));
            return;
        }
        var original = recipe.Config;
        var enabled = recipe.Strings("enabled_themes").ToHashSet(StringComparer.Ordinal);
        if (!original.TryGetProperty("enabled_themes", out _) && recipe.String("theme") is { Length: > 0 } legacy)
        {
            enabled.Add(legacy);
        }
        bool familyOnly = enabled.SetEquals([family]);
        var source = Choice(Season("picksFrom"), [("recommendations", Season("sourceRecommendations")), ("lists", Season("sourceLists"))],
            recipe.String("source") == "lists" ? "lists" : "recommendations");
        source.SelectionChanged += (_, _) => recipe.Set("source", Key(source));
        body.Add(source);
        if (!familyOnly)
        {
            body.Add(Lines(Season("holidays"), Season("inSeasonNote")));
        }

        var vibes = new Dictionary<string, ComboBox>();
        var titles = new Dictionary<string, TextBox>();
        var dates = new Dictionary<string, (TextBox Start, TextBox End)>();
        foreach (var theme in catalog.Themes.Where(t => (t.Key == family) == familyOnly))
        {
            var section = Stack();
            if (!familyOnly)
            {
                var toggle = new CheckBox { Content = theme.Name, IsChecked = enabled.Contains(theme.Key) };
                section.Visibility = Show(enabled.Contains(theme.Key));
                toggle.Click += (_, _) =>
                {
                    if (toggle.IsChecked == true)
                    {
                        enabled.Add(theme.Key);
                    }
                    else
                    {
                        enabled.Remove(theme.Key);
                    }
                    section.Visibility = Show(toggle.IsChecked == true);
                };
                body.Add(toggle);
            }
            if (theme.Vibes.Length > 1)
            {
                string current = Read(original, "vibes", theme.Key);
                var field = Choice(Season("vibeFor", ("holiday", theme.Name)), theme.Vibes.Select(v => (v.Key, v.Name)),
                    current.Length > 0 ? current : theme.Vibes[0].Key);
                vibes[theme.Key] = field;
                section.Children.Add(field);
            }
            if (!familyOnly)
            {
                var title = new TextBox
                {
                    Header = Season("rowNameDuring", ("holiday", theme.Name)), Text = Read(original, "theme_titles", theme.Key),
                    PlaceholderText = Season("nameInSeason", ("title", theme.Vibes.FirstOrDefault()?.Title ?? theme.Name)), MaxLength = 255,
                };
                titles[theme.Key] = title;
                section.Children.Add(title);
                if (theme.DatesEditable)
                {
                    var start = DateField("starts", theme.Name, Read(original, "theme_dates", theme.Key, "start"));
                    var end = DateField("ends", theme.Name, Read(original, "theme_dates", theme.Key, "end"));
                    dates[theme.Key] = (start, end);
                    section.Children.Add(Columns((1, start), (1, end)));
                    section.Children.Add(Text(Season("usualDates", ("when", theme.When)), muted: true));
                }
            }
            body.Add(section);
        }

        var custom = new List<(TextBox Name, TextBox Start, TextBox End, TextBox List)>();
        if (!familyOnly)
        {
            var panel = Stack();
            var add = new Button { Content = Season("addHoliday"), Style = (Style)Resources["AdminSmallOutlineButtonStyle"] };
            add.Click += (_, _) =>
            {
                if (ViewModel.Ready && custom.Count < catalog.MaxCustomHolidays)
                {
                    AddHoliday(default);
                }
            };
            void AddHoliday(JsonElement entry)
            {
                string name = Read(entry, "name");
                int n = custom.Count + 1;
                var title = new TextBox
                {
                    Header = Season("holidayName", ("number", n)), Text = name,
                    PlaceholderText = Season("holidayNamePlaceholder"), MaxLength = 255,
                };
                string label = name.Length == 0 ? Season("holidayNumber", ("number", n)) : name;
                var start = DateField("starts", label, Read(entry, "start"));
                var end = DateField("ends", label, Read(entry, "end"));
                var list = new TextBox
                {
                    Header = Season("listLabel", ("holiday", label)), Text = Read(entry, "list_url"),
                    MaxLength = 2048, FlowDirection = FlowDirection.LeftToRight,
                };
                custom.Add((title, start, end, list));
                var line = Stack(title, Columns((1, start), (1, end)), list);
                line.Children.Add(ButtonFor(Season("removeHoliday", ("holiday", label)), () =>
                {
                    custom.Remove((title, start, end, list));
                    panel.Children.Remove(line);
                    add.Visibility = Show(custom.Count < catalog.MaxCustomHolidays);
                    return Task.CompletedTask;
                }, "AdminGhostButtonStyle"));
                panel.Children.Add(line);
                add.Visibility = Show(custom.Count < catalog.MaxCustomHolidays);
            }
            if (original.TryGetProperty("custom_holidays", out var values) && values.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in values.EnumerateArray())
                {
                    AddHoliday(item);
                }
            }
            body.Add(Lines(Season("yourHolidays"), Season("yourHolidaysIntro")));
            body.Add(panel);
            add.Visibility = Show(custom.Count < catalog.MaxCustomHolidays);
            body.Add(add);
        }

        form.Validators.Add(() =>
        {
            if (enabled.Count == 0 && custom.Count == 0)
            {
                return false;
            }
            var holidays = new JsonArray();
            foreach (var entry in custom)
            {
                var data = new HomeHoliday(entry.Name.Text.Trim(), entry.Start.Text.Trim(), entry.End.Text.Trim(), entry.List.Text.Trim());
                if (!data.Valid)
                {
                    entry.Name.Focus(FocusState.Programmatic);
                    return false;
                }
                holidays.Add((JsonNode)new JsonObject { ["name"] = data.Name, ["start"] = data.Start, ["end"] = data.End, ["list_url"] = data.ListUrl });
            }
            var windows = new JsonObject();
            var labels = new JsonObject();
            var moods = new JsonObject();
            foreach (string key in enabled)
            {
                if (dates.TryGetValue(key, out var pair) && (pair.Start.Text.Length != 0 || pair.End.Text.Length != 0))
                {
                    if (!HomeHoliday.ValidDate(pair.Start.Text) || !HomeHoliday.ValidDate(pair.End.Text))
                    {
                        pair.Start.Focus(FocusState.Programmatic);
                        return false;
                    }
                    windows[key] = new JsonObject { ["start"] = pair.Start.Text, ["end"] = pair.End.Text };
                }
                if (titles.TryGetValue(key, out var name) && name.Text.Trim() is { Length: > 0 } text)
                {
                    labels[key] = text;
                }
                if (vibes.TryGetValue(key, out var choice) && Key(choice) is { } vibe)
                {
                    moods[key] = vibe;
                }
            }
            recipe.SetStrings("enabled_themes", enabled);
            recipe.Set("theme", "");
            recipe.Set("mode", "");
            recipe.Set("custom_holidays", holidays.Count == 0 ? null : holidays);
            recipe.Set("theme_dates", windows.Count == 0 ? null : windows);
            recipe.Set("theme_titles", labels.Count == 0 ? null : labels);
            recipe.Set("vibes", moods.Count == 0 ? null : moods);
            return true;
        });
    }
}
