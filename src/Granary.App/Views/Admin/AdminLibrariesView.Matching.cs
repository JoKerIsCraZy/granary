using Granary.App.Controls;
using Granary.Core.Api.Admin;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Admin;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Admin;

public sealed partial class AdminLibrariesView
{
    private static NumberBox YearField(int year, string label) => new()
    {
        Header = label, Minimum = 1, Maximum = 9999, SmallChange = 1,
        Value = year is > 0 and <= 9999 ? year : double.NaN,
        SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact,
    };

    private static int? Year(NumberBox field) => double.IsFinite(field.Value) ? (int)Math.Round(field.Value) : null;
    private static string? Optional(TextBox field) => string.IsNullOrWhiteSpace(field.Text) ? null : field.Text.Trim();

    private async Task OverrideDialogAsync(CatalogIssue item)
    {
        var edit = AdminLibrariesViewModel.OverrideDraft(item);
        string? current = edit.ForcedType;
        var type = Choices([("", T("rootOverride.auto")), ("movie", T("rootOverride.movie")), ("series", T("rootOverride.series"))],
            current is "movie" or "series" ? current : "", T("rootOverride.type"));
        type.Header = T("rootOverride.type");
        var title = Field(T("rootOverride.titleLabel"), edit.ForcedTitle, T("rootOverride.titlePlaceholder"));
        var year = YearField(edit.ForcedYear ?? 0, T("rootOverride.year"));
        var tmdb = Field(T("rootOverride.tmdbId"), edit.ForcedTmdbId);
        var tvdb = Field(T("rootOverride.tvdbId"), edit.ForcedTvdbId);
        var imdb = Field(T("rootOverride.imdbId"), edit.ForcedImdbId);
        var note = Field(T("rootOverride.note"), edit.Note, T("rootOverride.notePlaceholder"));
        var form = Stack(Label(T("rootOverride.description", ("path", item.RootPath)), muted: true),
            Columns((2, type), (1, year)), title, Columns((1, tmdb), (1, tvdb), (1, imdb)), note);
        await DialogAsync(T("rootOverride.title"), form, T("rootOverride.save"), submit: async () =>
        {
            string? forced = (type.SelectedItem as ComboBoxItem)?.Tag as string;
            await ViewModel.OverrideAsync(item, new(string.IsNullOrEmpty(forced) ? null : forced, Optional(title),
                Year(year), Optional(tmdb), Optional(tvdb), Optional(imdb), Optional(note)));
            return !ViewModel.IsError;
        });
    }

    private async Task RemoveOverrideAsync(CatalogIssue item)
    {
        if (await DialogAsync(T("rootOverride.title"), PathLabel(item.RootPath ?? "—"), T("rootOverride.remove"), destructive: true))
        {
            await ViewModel.OverrideAsync(item, null);
        }
    }

    private async Task MatchDialogAsync(CatalogIssue item)
    {
        var title = Field(T("column.title"), item.Title);
        title.MaxLength = 2000;
        var year = YearField(item.Year, T("column.year"));
        var ids = new List<(TextBox Provider, TextBox Id)>();
        var providers = new StackPanel { Spacing = 6 };
        var results = new StackPanel { Spacing = 8 };
        var form = Stack(Lines(item.LibraryName ?? LibraryName(item.LibraryId), item.FilePath ?? item.RootPath),
            Columns((3, title), (1, year)), providers);
        if (!string.IsNullOrWhiteSpace(item.Provider))
        {
            AddId(item.Provider, item.ProviderId);
        }
        var commands = Strip();
        commands.Children.Add(Action(AppText.Get("web.item.match.addProviderId"), () =>
        {
            AddId(null, null);
            return Task.CompletedTask;
        }, style: "AdminGhostButtonStyle", icon: "Plus", iconSize: 16));
        commands.Children.Add(Action(AppText.Get("web.subtitles.search.search"), Search, style: "AdminSmallPrimaryButtonStyle",
            icon: "Search", iconSize: 16));
        form.Children.Add(commands);
        form.Children.Add(results);
        await DialogAsync(T("match"), form, width: AdminDialogs.Wide, fixedBody: true);

        void AddId(string? provider, string? id)
        {
            var key = Field(AppText.Get("web.item.match.provider"), provider);
            var value = Field(AppText.Get("web.item.match.providerId"), id);
            key.MaxLength = value.MaxLength = 512;
            ids.Add((key, value));
            var remove = Named(Action("", () =>
            {
                ids.Remove((key, value));
                if (key.Parent is Grid parent)
                {
                    providers.Children.Remove(parent);
                }
                return Task.CompletedTask;
            }, style: "AdminGhostButtonStyle", icon: "Close", iconSize: 16), AppText.Get("web.item.match.removeProviderId"));
            remove.VerticalAlignment = VerticalAlignment.Bottom;
            providers.Children.Add(Columns((1, key), (1, value), (0, remove)));
        }

        async Task Search()
        {
            results.Children.Clear();
            var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (provider, id) in ids)
            {
                if (Optional(provider) is null && Optional(id) is null)
                {
                    continue;
                }
                if (Optional(provider) is not { } key || Optional(id) is not { } value || !query.TryAdd(key, value))
                {
                    provider.Focus(FocusState.Programmatic);
                    return;
                }
            }
            if (Optional(title) is null && query.Count == 0)
            {
                title.Focus(FocusState.Programmatic);
                return;
            }
            results.Children.Add(Bar(null, T("match")));
            await ViewModel.SearchAsync(item, title.Text, Year(year), query.Count > 0 ? query : null);
            results.Children.Clear();
            if (!_active || _dialog is null)
            {
                return;
            }
            if (ViewModel.IsError || ViewModel.Candidates.Count == 0)
            {
                results.Children.Add(Label(ViewModel.IsError ? ViewModel.Message : AppText.Get("web.ui.select.noResults"), muted: true));
                return;
            }
            results.Children.Add(Label(AppText.Get("web.item.match.results"), 14, bold: true));
            if (ViewModel.Truncated)
            {
                results.Children.Add(Label(AppText.Get("web.item.match.truncated"), muted: true));
            }
            foreach (var match in ViewModel.Candidates)
            {
                string providerText = string.Join(" · ", match.ProviderIds.Select(p => p.Key + " " + p.Value));
                var heading = Lines(Join(match.Title, match.Year > 0 ? T("unmatched.year", ("year", match.Year)) : null),
                    Join(match.OriginalTitle, providerText));
                var failed = Label("", 12);
                failed.Foreground = Amber;
                failed.Visibility = Visibility.Collapsed;
                var apply = Action(AppText.Get("web.item.match.applyMatch"), async () =>
                {
                    await ViewModel.MatchAsync(item, match);
                    if (!_active || _dialog is null)
                    {
                        return;
                    }
                    if (ViewModel.IsError)
                    {
                        failed.Visibility = Visibility.Visible;
                        failed.Text = ViewModel.Message;
                    }
                    else
                    {
                        _dialog.Hide();
                    }
                });
                var candidate = Stack(Pair(heading, apply), failed);
                if (!string.IsNullOrWhiteSpace(match.Overview))
                {
                    candidate.Children.Add(Label(match.Overview, 12, true));
                }
                results.Children.Add(Card(candidate, 12));
            }
        }
    }
}
