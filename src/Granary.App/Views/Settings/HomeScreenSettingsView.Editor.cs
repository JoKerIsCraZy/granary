using System.Text.Json;
using Granary.Core.Api.Images;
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
    private async Task PickAsync()
    {
        int visit = _visit;
        if (ViewModel.CanAdd)
        {
            await ViewModel.LoadRecipesAsync();
        }
        if (visit != _visit || !ViewModel.CanEdit)
        {
            return;
        }
        List<RowPreset> presets = ViewModel.CanAdd ? ViewModel.Presets.ToList() : [];
        if (ViewModel.HasLive)
        {
            presets.Add(TvPreset());
        }
        if (presets.Count == 0)
        {
            await DialogAsync(Form("addRow"), Text(Form("catalogFailed")), readOnly: true);
            return;
        }
        RowPreset? selected = null;
        var search = new TextBox { PlaceholderText = Form("searchRowsPlaceholder"), MaxLength = 256 };
        AutomationProperties.SetName(search, Form("searchRows"));
        var groups = new WrapPanel { HorizontalSpacing = 6, VerticalSpacing = 6 };
        var cards = new StackPanel { Spacing = 12 };
        string? only = null;
        void Render()
        {
            groups.Children.Clear();
            cards.Children.Clear();
            var ordered = presets.GroupBy(p => p.Type)
                .OrderBy(g => Array.FindIndex(Kinds, item => item.Type == g.Key) is >= 0 and var index ? index : int.MaxValue)
                .GroupBy(g => Group(g.Key)).ToArray();
            void Filter(string? key)
            {
                var tab = ButtonFor(key is null ? Form("allRows") : Rows($"groups.{key}"), () =>
                {
                    only = key;
                    Render();
                    return Task.CompletedTask;
                }, only == key ? "AdminSmallPrimaryButtonStyle" : "AdminGhostButtonStyle");
                tab.CornerRadius = new CornerRadius(20);
                groups.Children.Add(tab);
            }
            Filter(null);
            string phrase = search.Text.Trim();
            foreach (var group in ordered)
            {
                Filter(group.Key);
                if (only is not null && only != group.Key)
                {
                    continue;
                }
                var tiles = new WrapPanel { HorizontalSpacing = 10, VerticalSpacing = 10 };
                foreach (var variants in group)
                {
                    var first = variants.First();
                    string label = Kind(first.Type);
                    string hint = Kind(first.Type, true);
                    if (!Kinds.Any(k => k.Type == first.Type))
                    {
                        label = first.Name;
                        hint = first.Help;
                    }
                    var match = variants.FirstOrDefault(v => (v.Name + " " + v.Help).Contains(phrase, StringComparison.CurrentCultureIgnoreCase));
                    if (match is null && !(label + " " + hint).Contains(phrase, StringComparison.CurrentCultureIgnoreCase))
                    {
                        continue;
                    }
                    var tile = ButtonFor(label, () =>
                    {
                        selected = match ?? first;
                        _dialog?.Hide();
                        return Task.CompletedTask;
                    });
                    tile.Width = Math.Max(210, Math.Min(326, (XamlRoot.Size.Width - 132) / (XamlRoot.Size.Width >= 676 ? 2 : 1)));
                    tile.Height = double.NaN;
                    tile.MinHeight = 100;
                    tile.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    tile.Padding = new Thickness(14);
                    tile.CornerRadius = new CornerRadius(16);
                    var description = Lines(label, hint);
                    if (ViewModel.Rows.Any(r => r.SectionType == first.Type))
                    {
                        description.Children.Add(Text(Form("picker.alreadyOn", ("page", PageLabel)), 12, muted: true));
                    }
                    tile.Content = Columns((0, Tile(first.Type)), (1, description));
                    AutomationProperties.SetName(tile, label);
                    tiles.Children.Add(tile);
                }
                if (tiles.Children.Count > 0)
                {
                    cards.Children.Add(Lines(Rows($"groups.{group.Key}"), Rows($"groups.{group.Key}Blurb")));
                    cards.Children.Add(tiles);
                }
            }
            if (cards.Children.Count == 0)
            {
                cards.Children.Add(Text(Form("picker.noMatch", ("query", phrase)), muted: true));
            }
        }
        search.TextChanged += (_, _) =>
        {
            if (search.IsLoaded && visit == _visit)
            {
                Render();
            }
        };
        Render();
        await DialogAsync(Form("addTitle", ("page", PageLabel)), Stack(Text(Form("pickDescriptionPhone", ("page", PageLabel)), muted: true),
            search, groups, cards), width: 760);
        if (visit == _visit && selected is not null && ViewModel.CanEdit)
        {
            await EditAsync(null, selected);
        }
    }

    private static RowPreset TvPreset() => new("tv_on_now", "new", "on_now", Kind("tv_on_now"), Kind("tv_on_now", true), null, false, false);

    private sealed class RowForm(string type, HomeRecipe recipe, TextBox title)
    {
        public string Type { get; } = type;
        public HomeRecipe Recipe { get; set; } = recipe;
        public TextBox Title { get; } = title;
        public StackPanel Parameters { get; } = new() { Spacing = 14 };
        public List<Func<bool>> Validators { get; } = [];
        public string LiveSource { get; set; } = "favorites";
        public string? LiveValue { get; set; }
    }

    private async Task EditAsync(HomeSection? row, RowPreset? selected)
    {
        int visit = _visit;
        string type = row?.SectionType ?? selected!.Type;
        bool live = type == "tv_on_now";
        if (type is "collection" or "collection_posters")
        {
            await ViewModel.LoadCollectionsAsync();
        }
        if (type == "seasonal_themed")
        {
            await ViewModel.LoadSeasonsAsync();
        }
        if (row is not null && !live && ViewModel.CanAdd && ViewModel.Presets.Count == 0)
        {
            await ViewModel.LoadRecipesAsync();
        }
        if (visit != _visit || !ViewModel.CanEdit)
        {
            return;
        }

        string initial = row?.DisplayTitle ?? (type == "collection" ? "" : selected!.Name);
        var title = new TextBox { Text = initial, Header = Form("form.rowName"), MaxLength = 255 };
        var form = new RowForm(type, new HomeRecipe(row?.Config ?? selected?.Config), title);
        var content = Stack(Columns((0, Tile(type)), (1, Lines(Kind(type), Kind(type, true)))), title);
        var variants = ViewModel.Presets.Where(p => p.Type == type).ToArray();
        if (variants.Length > 1)
        {
            var variant = Choice(Form("picker.kinds"), variants.Select(v => (v.Key, v.Name)), selected?.Key ??
                variants.FirstOrDefault(v => PresetMatches(v.Config, row?.Config))?.Key);
            variant.SelectionChanged += (_, _) =>
            {
                if (Key(variant) is not { } key || variants.FirstOrDefault(v => v.Key == key) is not { } next)
                {
                    return;
                }
                selected = next;
                if (string.IsNullOrWhiteSpace(title.Text) || title.Text == initial)
                {
                    title.Text = initial = next.Name;
                }
                form.Recipe = new HomeRecipe(next.Config);
                DrawParameters(form, row);
            };
            content.Children.Add(variant);
        }
        content.Children.Add(form.Parameters);
        DrawParameters(form, row);
        var more = Stack();
        int max = live ? 50 : ViewModel.MaxItems;
        var limit = new NumberBox
        {
            Header = Form("more.itemLimit"), SmallChange = 1, Minimum = 1, Maximum = Math.Max(max, row?.ItemLimit ?? 0),
            Value = row is { ItemLimit: > 0 } ? row.ItemLimit : Math.Min(max, 20),
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
        };
        if (type != "collection_posters")
        {
            more.Children.Add(limit);
            more.Children.Add(Text(Form("more.itemLimitHint"), 12, muted: true));
        }
        var hero = Switch(Form("more.heroBanner"), row?.Featured == true);
        bool canBeHero = !live && type != "collection_posters";
        if (canBeHero)
        {
            more.Children.Add(Columns((1, Lines(Form("more.heroBanner"), Form("more.heroHint"))), (0, hero)));
        }
        if (more.Children.Count > 0)
        {
            content.Children.Add(new Expander
            {
                Header = Form("more.title"), Content = more, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
            });
        }
        content.Children.Add(Text(Form("editDescriptionProfile"), 12, muted: true));
        var caption = row is null ? Form("addTitle", ("page", PageLabel)) : Form("editRow");
        await DialogAsync(caption, content, Form(row is null ? "addRow" : "save"), 732, async () =>
        {
            if (visit != _visit || (row is null && !live && !ViewModel.CanAdd) || !double.IsFinite(limit.Value) || string.IsNullOrWhiteSpace(title.Text) ||
                form.Validators.Any(validate => !validate()) || !ViewModel.CanEdit)
            {
                return false;
            }
            int size = type == "collection_posters" ? row?.ItemLimit ?? Math.Min(20, max) : (int)Math.Round(limit.Value);
            if (size > max && size != row?.ItemLimit)
            {
                return false;
            }
            var config = form.Recipe.Config;
            JsonElement? keep = row?.Config is null && config.GetRawText() == "{}" ? null : config;
            string name = row is not null && row.DisplayTitle == title.Text.Trim() ? row.Title : title.Text.Trim();
            var edit = new RowEdit(name, size, canBeHero && hero.IsOn, keep);
            if (live)
            {
                await ViewModel.SaveLiveAsync(row, edit, form.LiveSource, form.LiveValue);
            }
            else if (row is null)
            {
                await ViewModel.AddAsync(selected!, edit);
            }
            else
            {
                await ViewModel.EditAsync(row, edit);
            }
            // A save always refetches. Never submit the same old row again after an uncertain write.
            return true;
        });
    }

    private static bool PresetMatches(JsonElement? template, JsonElement? config) =>
        template is { ValueKind: JsonValueKind.Object } basis && config is { ValueKind: JsonValueKind.Object } current
        && basis.EnumerateObject().All(p => current.TryGetProperty(p.Name, out var value) && JsonElement.DeepEquals(value, p.Value));

    private async Task PreviewAsync(HomeSection row)
    {
        int visit = _visit;
        await ViewModel.PreviewAsync(row);
        if (visit != _visit || !ViewModel.Ready || ViewModel.Server is not { } server)
        {
            return;
        }
        var strip = new WrapPanel { HorizontalSpacing = 12, VerticalSpacing = 12 };
        foreach (var item in ViewModel.Preview)
        {
            var image = new Image
            {
                Width = 116, Height = 174, Stretch = Stretch.UniformToFill,
                Source = Artwork.Load(ArtworkUrl.Resolve(server, item.PosterUrl), 232),
            };
            var cover = new Border { Child = image, CornerRadius = new CornerRadius(10), Background = BrushFor("SiloSurfaceRaisedBrush") };
            var tile = Stack(cover, Lines(item.Title, item.Year is { } year ? AppText.Number(year) : null));
            tile.Width = 116;
            strip.Children.Add(tile);
        }
        await DialogAsync(Form("preview.label", ("title", row.DisplayTitle)), strip.Children.Count > 0 ? strip
            : Text(Form(ViewModel.IsError ? "preview.failed" : "preview.empty")), width: 850, readOnly: true);
    }
}
