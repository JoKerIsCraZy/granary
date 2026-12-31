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
    private void CollectionsFields(RowForm form)
    {
        bool single = form.Type == "collection";
        var all = ViewModel.Collections;
        var original = form.Recipe.Collections();
        var chosen = original.Select(row => all.FirstOrDefault(c => c.Key == row.Key) ?? row).ToList();
        var available = new StackPanel { Spacing = 4 };
        var picked = new StackPanel { Spacing = 4 };
        var search = new TextBox { Header = Form("collection.search"), PlaceholderText = Form("collection.label") };
        form.Parameters.Children.Add(Stack(picked, search, available));
        form.Validators.Add(() =>
        {
            if (chosen.Count is < 1 or > 30 || (single && chosen.Count != 1))
            {
                return false;
            }
            if (!original.Select(c => c.Key).SequenceEqual(chosen.Select(c => c.Key)))
            {
                form.Recipe.SetCollections(chosen, single);
            }
            return true;
        });
        void Update()
        {
            picked.Children.Clear();
            if (chosen.Count == 0)
            {
                picked.Children.Add(Text(Form(single ? "collection.label" : "collections.empty"), muted: true));
            }
            foreach (var choice in chosen)
            {
                string title = choice.Title;
                var label = all.Any(c => c.Key == choice.Key)
                    ? Lines(title, Form(choice.Personal ? "collections.yours" : "collection.library"))
                    : Lines(title, Form("collection.missing"));
                if (single)
                {
                    picked.Children.Add(label);
                    continue;
                }
                picked.Children.Add(OrderLine(label, title, "collections", "collection", chosen, choice, Update));
            }
            Results();
        }
        void Results()
        {
            available.Children.Clear();
            string phrase = search.Text.Trim();
            var matches = all.Where(c => c.Title.Contains(phrase, StringComparison.CurrentCultureIgnoreCase)).ToArray();
            if (matches.Length == 0)
            {
                available.Children.Add(Text(all.Count == 0 ? Form("collection.none") : Form("collection.noMatch", ("query", phrase)), muted: true));
                return;
            }
            int visible = 0;
            void Append()
            {
                foreach (var choice in matches.Skip(visible).Take(24))
                {
                    bool exists = chosen.Any(c => c.Key == choice.Key);
                    var add = ButtonFor(Form(exists ? "collections.added" : "collections.add"), () =>
                    {
                        if (single)
                        {
                            if (string.IsNullOrWhiteSpace(form.Title.Text) || form.Title.Text.Trim() == chosen.FirstOrDefault()?.Title)
                            {
                                form.Title.Text = choice.Title;
                            }
                            chosen.Clear();
                        }
                        if (chosen.Count < 30 && !chosen.Any(c => c.Key == choice.Key))
                        {
                            chosen.Add(choice);
                        }
                        Update();
                        return Task.CompletedTask;
                    }, "AdminGhostButtonStyle", !exists && (single || chosen.Count < 30));
                    available.Children.Add(Columns((1, Lines(choice.Title, Form(choice.Personal ? "collections.yours" : "collection.library"))), (0, add)));
                    visible++;
                }
                if (visible < matches.Length)
                {
                    available.Children.Add(ButtonFor(AppText.Get("web.collections.page.loadMore"), () =>
                    {
                        available.Children.RemoveAt(available.Children.Count - 1);
                        Append();
                        return Task.CompletedTask;
                    }));
                }
            }
            Append();
        }
        search.TextChanged += (_, _) => Results();
        Update();
    }

    private Grid OrderLine<T>(FrameworkElement label, string title, string area, string argument, List<T> chosen, T row, Action refresh)
    {
        Button Move(int step)
        {
            string key = step switch { -1 => "moveUp", 1 => "moveDown", _ => "remove" };
            var button = SymbolButton(step switch { -1 => "\uE74A", 1 => "\uE74B", _ => "\uE711" },
                Form($"{area}.{key}", (argument, title)), () =>
                {
                    int index = chosen.IndexOf(row);
                    if (index >= 0 && index + step >= 0 && index + step < chosen.Count)
                    {
                        chosen.RemoveAt(index);
                        if (step != 0)
                        {
                            chosen.Insert(index + step, row);
                        }
                        refresh();
                    }
                    return Task.CompletedTask;
                });
            int target = chosen.IndexOf(row) + step;
            button.IsEnabled = target >= 0 && target < chosen.Count;
            return button;
        }
        return Columns((1, label), (0, Move(-1)), (0, Move(1)), (0, Move(0)));
    }

    private void CuratedFields(RowForm form)
    {
        var ids = form.Recipe.Strings("item_ids").Distinct().ToList();
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        var rows = Stack();
        var found = Stack();
        var search = new TextBox { PlaceholderText = Form("curated.searchPlaceholder"), MaxLength = 256 };
        AutomationProperties.SetName(search, Form("curated.search"));
        void Render()
        {
            foreach (var item in ViewModel.Titles)
            {
                names[item.ContentId] = item.Title;
            }
            rows.Children.Clear();
            foreach (string id in ids)
            {
                string title = names.GetValueOrDefault(id, id);
                rows.Children.Add(OrderLine(Text(title), title, "curated", "title", ids, id, Render));
            }
            found.Children.Clear();
            foreach (var item in ViewModel.Titles)
            {
                var add = ButtonFor(Form("curated.add"), () =>
                {
                    if (!ids.Contains(item.ContentId))
                    {
                        ids.Add(item.ContentId);
                        Render();
                    }
                    return Task.CompletedTask;
                }, enabled: !ids.Contains(item.ContentId));
                AutomationProperties.SetName(add, Form("curated.addTitle", ("title", item.Title)));
                found.Children.Add(Columns((1, Lines(item.Title, item.Year is { } year ? AppText.Number(year) : item.Type)), (0, add)));
            }
        }
        var run = ButtonFor(Form("curated.search"), async () =>
        {
            if (string.IsNullOrWhiteSpace(search.Text))
            {
                return;
            }
            found.Children.Clear();
            found.Children.Add(Text(Form("curated.searching")));
            await ViewModel.SearchTitlesAsync(search.Text);
            if (search.IsLoaded && ViewModel.Ready)
            {
                Render();
                if (found.Children.Count == 0)
                {
                    found.Children.Add(Text(Form(ViewModel.IsError ? "curated.searchFailed" : "curated.noMatch"), muted: true));
                }
            }
        });
        form.Parameters.Children.Add(Stack(rows, Columns((1, search), (0, run)), found));
        form.Validators.Add(() =>
        {
            form.Recipe.SetStrings("item_ids", ids);
            return ids.Count > 0;
        });
        Render();
    }
}
