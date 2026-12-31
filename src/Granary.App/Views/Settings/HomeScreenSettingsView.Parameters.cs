using System.Globalization;
using Granary.Core.Api.Catalog;
using Granary.Core.ViewModels.Collections;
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
    private void DrawParameters(RowForm form, HomeSection? row)
    {
        var recipe = form.Recipe;
        var body = form.Parameters.Children;
        body.Clear();
        form.Validators.Clear();
        switch (form.Type)
        {
            case "tv_on_now":
                LiveFields(form, row);
                return;
            case "collection":
            case "collection_posters":
                CollectionsFields(form);
                break;
            case "admin_curated_list":
                CuratedFields(form);
                break;
            case "custom_filter":
            case "genre":
                RulesFields(form);
                return;
            case "recently_added":
            case "recently_released":
                if (ViewModel.LibraryId is null)
                {
                    LibraryFields(form);
                }
                break;
            case "favorites":
            case "watchlist":
                MediaTypes(true);
                LibraryFields(form);
                var orders = new (string Key, string Name)[]
                {
                    ("default", Form("params.orderList")), ("added_at:desc", Form("params.orderAddedDesc")),
                    ("added_at:asc", Form("params.orderAddedAsc")), ("title:asc", Form("params.orderTitleAsc")),
                    ("title:desc", Form("params.orderTitleDesc")), ("release_date:desc", Form("params.orderReleaseDesc")),
                    ("release_date:asc", Form("params.orderReleaseAsc")), ("rating_imdb:desc", Form("params.orderImdbDesc")),
                };
                string? sort = recipe.String("sort");
                string direction = recipe.String("order") ?? (sort == "title" ? "asc" : "desc");
                var order = Choice(Form("order"), orders, sort is null ? "default" : sort + ":" + direction);
                order.SelectionChanged += (_, _) =>
                {
                    if (Key(order) is { } key)
                    {
                        recipe.SetOrder(key);
                    }
                };
                body.Add(order);
                break;
            case "trending_discover":
                MediaTypes(false);
                break;
            case "returning_shows":
                Number("lookback_days", "lookBack", 30);
                break;
            case "short_watches":
                Number("max_minutes", "maxMinutes", 95);
                break;
            case "anniversaries":
                Number("milestone_years", "milestone", 5);
                break;
            case "taste_match":
                FreeText("genre", "genre", Form("params.genreHint"));
                break;
            case "editorial_spotlight":
                var rotate = Switch(Form("params.autoRotate"), recipe.Flag("auto_rotate") ?? string.IsNullOrWhiteSpace(recipe.String("subject")));
                var cadence = Choice(Form("params.howOften"), [("daily", Form("params.everyDay")),
                    ("weekly", Form("params.everyWeek")), ("monthly", Form("params.everyMonth"))], recipe.String("rotation_cadence") ?? "weekly");
                body.Add(Columns((1, Text(Form("params.autoRotate"))), (0, rotate)));
                body.Add(cadence);
                var subject = FreeText("subject", "subject", Form(recipe.String("subject_type") == "era" ? "params.subjectEra" : "params.subjectPerson"));
                void Update()
                {
                    subject.Visibility = Show(!rotate.IsOn);
                    cadence.Visibility = Show(rotate.IsOn);
                }
                Update();
                rotate.Toggled += (_, _) => { recipe.Set("auto_rotate", rotate.IsOn); Update(); };
                cadence.SelectionChanged += (_, _) => recipe.Set("rotation_cadence", Key(cadence));
                break;
            case "seasonal_themed":
                SeasonalFields(form);
                break;
        }

        void MediaTypes(bool list)
        {
            var options = new List<(string, string)>
            {
                ("all", Form("params.mediaEverything")), ("movie", Form("params.mediaMovies")), ("series", Form("params.mediaShows")),
            };
            if (list)
            {
                options.Add(("audiobook", Form("params.mediaAudiobooks")));
            }
            var type = Choice(Form(list ? "params.mediaType" : "params.trendingShow"), options, recipe.String("filter_type") ?? "all");
            type.SelectionChanged += (_, _) => recipe.Set("filter_type", Key(type) is { } key && key != "all" ? key : null);
            body.Add(type);
        }

        TextBox FreeText(string key, string label, string hint)
        {
            var input = new TextBox { Header = Form("params." + label), PlaceholderText = hint, Text = recipe.String(key) ?? "", MaxLength = 512 };
            input.TextChanged += (_, _) =>
            {
                if (input.IsLoaded)
                {
                    recipe.Set(key, string.IsNullOrWhiteSpace(input.Text) ? null : input.Text.Trim());
                }
            };
            body.Add(input);
            return input;
        }

        void Number(string key, string label, int fallback)
        {
            var input = new NumberBox
            {
                Header = Form("params." + label), Value = Math.Max(1, recipe.Integer(key) ?? fallback), Minimum = 1,
                Maximum = int.MaxValue, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
            };
            input.ValueChanged += (_, args) =>
            {
                if (double.IsFinite(args.NewValue))
                {
                    recipe.Set(key, (long)Math.Round(args.NewValue));
                }
            };
            body.Add(input);
            body.Add(Text(Form("params." + label + "Hint"), 12, muted: true));
        }
    }

    private void LibraryFields(RowForm form)
    {
        var available = ViewModel.Libraries.Where(library => long.TryParse(library.Id, CultureInfo.InvariantCulture, out _)).ToArray();
        if (available.Length == 0)
        {
            return;
        }
        var selected = form.Recipe.LibraryIds.ToHashSet();
        var picker = new WrapPanel { HorizontalSpacing = 12, VerticalSpacing = 6 };
        var all = new CheckBox { Content = Form("params.allLibraries"), IsChecked = selected.Count == 0 };
        var boxes = new List<CheckBox>();
        picker.Children.Add(all);
        all.Click += (_, _) =>
        {
            all.IsChecked = true;
            selected.Clear();
            foreach (var check in boxes)
            {
                check.IsChecked = false;
            }
            form.Recipe.SetLibraries([]);
        };
        foreach (var library in available)
        {
            long id = long.Parse(library.Id, CultureInfo.InvariantCulture);
            var check = new CheckBox { Content = library.Name, IsChecked = selected.Contains(id) };
            check.Click += (_, _) =>
            {
                if (check.IsChecked == true)
                {
                    selected.Add(id);
                }
                else
                {
                    selected.Remove(id);
                }
                all.IsChecked = selected.Count == 0;
                form.Recipe.SetLibraries(selected);
            };
            boxes.Add(check);
            picker.Children.Add(check);
        }
        form.Parameters.Children.Add(Stack(Lines(Form("params.from"), Form("params.fromHint")), picker));
    }

    private void RulesFields(RowForm form)
    {
        var rules = new SmartRulesViewModel();
        rules.Show(form.Recipe.Query, SmartSortConfig.Empty, ViewModel.Libraries);
        var editor = new SmartRuleEditor(rules, forRow: true);
        form.Parameters.Children.Add(editor);
        var order = Choice(AppText.Get("web.collections.fields.sortBy"), rules.Sorts.Select(c => (c.Value, c.Label)), rules.SortField.Value);
        var direction = Choice(AppText.Get("web.collections.fields.directionLabel"), rules.Directions.Select(c => (c.Value, c.Label)), rules.Direction.Value);
        order.SelectionChanged += (_, _) =>
        {
            if (rules.Sorts.FirstOrDefault(s => s.Value == Key(order)) is { } sort)
            {
                rules.SortField = sort;
                direction.SelectedItem = direction.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Tag as string == rules.Direction.Value);
            }
        };
        direction.SelectionChanged += (_, _) =>
        {
            if (rules.Directions.FirstOrDefault(d => d.Value == Key(direction)) is { } sort)
            {
                rules.Direction = sort;
            }
        };
        form.Parameters.Children.Add(Columns((1.5, order), (1, direction)));
        string initial = rules.ToQuery().RulesKey();
        string libraries = rules.ToQuery().LibrariesKey();
        form.Validators.Add(() =>
        {
            if (rules.HasIncompleteRule)
            {
                return false;
            }
            var edited = rules.ToQuery();
            if (edited.RulesKey() != initial || edited.LibrariesKey() != libraries || form.Recipe.Config.GetRawText() == "{}")
            {
                form.Recipe.SetRules(edited);
            }
            return true;
        });
    }

    private void LiveFields(RowForm form, HomeSection? row)
    {
        var (source, current) = row is null ? ("favorites", (string?)null) : HomeScreenViewModel.LiveSource(row);
        form.LiveSource = source;
        form.LiveValue = current;
        var kind = Choice(Tv("source"), [("favorites", Tv("favorites")), ("group", Tv("group")), ("collection", Tv("collection"))], source);
        var options = Stack();
        form.Parameters.Children.Add(kind);
        form.Parameters.Children.Add(options);
        form.Validators.Add(() => kind.IsEnabled && (form.LiveSource == "favorites" || !string.IsNullOrEmpty(form.LiveValue)));
        async Task UpdateAsync()
        {
            int visit = _visit;
            options.Children.Clear();
            string value = Key(kind) ?? "favorites";
            form.LiveSource = value;
            form.LiveValue = value == source ? current : null;
            if (value == "favorites")
            {
                return;
            }
            bool group = value == "group";
            kind.IsEnabled = false;
            options.Children.Add(Text(Tv("loading"), muted: true));
            await ViewModel.LoadChoicesAsync(group ? "groups" : "liveCollections");
            if (visit != _visit || !ViewModel.Ready)
            {
                return;
            }
            kind.IsEnabled = true;
            options.Children.Clear();
            var choices = ViewModel.Choices;
            if (choices.Count == 0)
            {
                options.Children.Add(Text(Tv(ViewModel.IsError ? "loadFailed" : group ? "noGroups" : "noCollections"), muted: true));
                return;
            }
            var choice = Choice(Tv(group ? "pickGroup" : "pickCollection"), choices.Select(c => (c.Value, c.DisplayName)), form.LiveValue);
            choice.SelectionChanged += (_, _) => form.LiveValue = Key(choice);
            options.Children.Add(choice);
        }
        kind.SelectionChanged += async (_, _) => await UpdateAsync();
        kind.Loaded += async (_, _) =>
        {
            if (options.Children.Count == 0 && source != "favorites")
            {
                await UpdateAsync();
            }
        };
    }
}
