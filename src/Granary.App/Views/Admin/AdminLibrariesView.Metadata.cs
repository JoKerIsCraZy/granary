using System.Globalization;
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
    // Keep the order and regional translation choices of player/utils/languageNames.ts.
    private static readonly string[] Languages =
    [
        "en", "es", "fr", "de", "it", "pt", "pt-BR", "pt-PT", "nl", "pl", "ru", "zh", "ja", "ko", "ar",
        "tr", "sv", "da", "no", "fi", "hu", "cs", "ro", "he", "th", "vi", "el", "bg", "hr", "sk",
        "sl", "uk", "id", "ms", "hi", "ta", "te", "bn", "fa",
    ];

    private static string LanguageName(string code)
    {
        try
        {
            return CultureInfo.GetCultureInfo(code).DisplayName;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    private static string ProviderName(string slug) => slug?.ToLowerInvariant() switch
    {
        "tmdb" => "TMDB", "tvdb" => "TVDB", "imdb" => "IMDb", _ => slug ?? "—",
    };

    private void Metadata(EditorForm form)
    {
        var draft = form.Draft;
        var body = form.Content.Children;
        Action? updateOrder = null;
        var choices = Languages.Append(draft.MetadataLanguage).Where(code => code.Length == 2).Distinct()
            .Select(code => (code, LanguageName(code)));
        var language = Choices(choices, draft.MetadataLanguage, Editor("metadata.language"));
        language.Header = Editor("metadata.language");
        language.SelectionChanged += (_, _) =>
        {
            if (language.SelectedItem is ComboBoxItem { Tag: string code })
            {
                draft.MetadataLanguage = code;
            }
        };
        body.Add(language);
        body.Add(Label(Editor("metadata.languageHelp"), 12, true));
        if (form.Library is { } library)
        {
            body.Add(Setting(Editor("metadata.autoTranslate"), Editor("metadata.autoTranslateHelp"), draft.AutoTranslateMetadata,
                value => draft.AutoTranslateMetadata = value));
            if (ViewModel.TranslationsEnabled)
            {
                TranslationPanel(form, library);
            }
            if (draft.HasEpisodes && ViewModel.Support?.EpisodeOrdering != false)
            {
                updateOrder = EpisodeOrder(form, library);
            }
        }
        if (draft.HasMovies && ViewModel.Support?.BoxSets != false)
        {
            BoxSets(form);
        }
        if (draft.Video)
        {
            var options = Strip(10);
            AutomationProperties.SetName(options, Editor("metadata.trailerKindsGroup"));
            foreach (var kind in LibraryDraft.TrailerOptions)
            {
                string name = kind switch { "behind_the_scenes" => "behindTheScenes", "other" => "otherKind", _ => kind };
                var check = new CheckBox { Content = AppText.Get($"web.detail.extras.kind.{name}"), IsChecked = draft.TrailerKinds.Contains(kind) };
                check.Click += (_, _) =>
                {
                    if (check.IsChecked == true)
                    {
                        draft.TrailerKinds.Add(kind);
                    }
                    else
                    {
                        draft.TrailerKinds.Remove(kind);
                    }
                };
                options.Children.Add(check);
            }
            body.Add(Card(Stack(Lines(Editor("metadata.trailerKinds"), Editor("metadata.trailerKindsHelp")), options), 12));
        }
        body.Add(Lines(Editor("metadata.providerPriority"), Editor("metadata.providerPriorityHelp")));
        if (!ViewModel.ChainLoaded)
        {
            body.Add(Label(Editor("metadata.noProviders"), 12, true));
            return;
        }
        if (draft.HasLocal)
        {
            body.Add(Setting(Editor("metadata.localMetadata"), Editor("metadata.localMetadataDescription"),
                draft.LocalEnabled, draft.SetLocal));
        }
        var levels = draft.Levels.Where(level => draft.Remotes(level).Count > 0).ToArray();
        if (levels.Length == 0)
        {
            body.Add(Label(Editor(draft.HasLocal ? "metadata.noRemoteProviders" : "metadata.noProviders"), 12, true));
        }
        foreach (var level in levels)
        {
            body.Add(ProviderGroup(draft, level, level == "episode" ? updateOrder : null));
        }
    }

    private FrameworkElement ProviderGroup(LibraryDraft draft, string level, Action? updateOrder)
    {
        var entries = new StackPanel { Spacing = 4 };
        string key = level == "podcast_episode" ? "podcastEpisode" : level;
        Render();
        return Card(Stack(Label(Editor($"contentLevel.{key}"), bold: true), entries), 12);

        void Render()
        {
            entries.Children.Clear();
            var remotes = draft.Remotes(level);
            for (int i = 0; i < remotes.Count; i++)
            {
                int index = i;
                var provider = remotes[i];
                var name = ProviderName(provider.ProviderSlug);
                var toggle = new CheckBox { Content = name, IsChecked = provider.Enabled };
                toggle.Click += (_, _) =>
                {
                    // SetProvider replaces the value object. Always use the current entry at this position.
                    var current = draft.Remotes(level);
                    if (index < current.Count)
                    {
                        draft.SetProvider(level, current[index], toggle.IsChecked == true);
                        updateOrder?.Invoke();
                    }
                };
                Button Move(int step) => Named(Action("", () =>
                {
                    var current = draft.Remotes(level);
                    if (index < current.Count)
                    {
                        draft.MoveProvider(level, current[index], step);
                        updateOrder?.Invoke();
                    }
                    Render();
                    return Task.CompletedTask;
                }, index + step >= 0 && index + step < remotes.Count, "AdminGhostButtonStyle", step == -1 ? "ArrowUp" : "ArrowDown", 12),
                    Join(name, T(step == -1 ? "list.moveUp" : "list.moveDown")));
                entries.Children.Add(Columns((0, Label(AdminText.Count(i + 1), 12, true)), (1, toggle), (0, Move(-1)), (0, Move(1))));
            }
        }
    }

    private static Action EpisodeOrder(EditorForm form, ManagedLibrary library)
    {
        var draft = form.Draft;
        string current = draft.EpisodeOrderProvider is "tvdb" or "tmdb" ? draft.EpisodeOrderProvider :
            draft.Remotes("episode").FirstOrDefault(p => p.Enabled && p.ProviderSlug is "tvdb" or "tmdb")?.ProviderSlug ?? "tvdb";
        var select = Choices([("tvdb", "TVDB"), ("tmdb", "TMDB")], current, Editor("metadata.episodeOrder"));
        var description = Label("", 12, true);
        var changed = Label(Editor("metadata.episodeOrderChange"), 12);
        changed.Foreground = Amber;
        Update();
        select.SelectionChanged += (_, _) =>
        {
            if (select.SelectedItem is not ComboBoxItem { Tag: string code })
            {
                return;
            }
            draft.EpisodeOrderProvider = current = code;
            Update();
        };
        form.Content.Children.Add(Card(Stack(Lines(Editor("metadata.episodeOrder"), Editor("metadata.episodeOrderHelp")),
            select, description, Label(Editor("metadata.episodeOrderOverride"), 12, true), changed), 12));

        return Update;

        void Update()
        {
            var providers = draft.Remotes("episode");
            var other = current == "tvdb" ? "tmdb" : "tvdb";
            bool available = providers.Count == 0 || providers.Any(p => p.Enabled && p.ProviderSlug == other);
            description.Text = Editor(available ? "metadata.episodeOrderFallback" : "metadata.episodeOrderNoFallback",
                ("provider", ProviderName(current)), ("other", ProviderName(other)));
            changed.Visibility = Visible(library.EpisodeOrderProvider != draft.EpisodeOrderProvider);
        }
    }

    private static void BoxSets(EditorForm form)
    {
        var draft = form.Draft;
        var controls = new StackPanel { Spacing = 8, Visibility = Visible(draft.BoxSetsEnabled) };
        form.Content.Children.Add(Setting(Editor("boxSets.title"), Editor("boxSets.description"), draft.BoxSetsEnabled, enabled =>
        {
            draft.BoxSetsEnabled = enabled;
            controls.Visibility = Visible(enabled);
        }));
        if (draft.BoxSetMinMovies is < 2 or > 10)
        {
            draft.BoxSetMinMovies = 2;
        }
        var choices = new[] { 2, 3, 4, 5, draft.BoxSetMinMovies }.Distinct().Order()
            .Select(i => (i.ToString(CultureInfo.InvariantCulture), AdminText.Count(i)));
        var select = Choices(choices, draft.BoxSetMinMovies.ToString(CultureInfo.InvariantCulture), Editor("boxSets.minMovies"));
        select.Header = Editor("boxSets.minMovies");
        select.SelectionChanged += (_, _) =>
        {
            if (select.SelectedItem is ComboBoxItem { Tag: string value })
            {
                draft.BoxSetMinMovies = int.Parse(value, CultureInfo.InvariantCulture);
            }
        };
        controls.Children.Add(select);
        controls.Children.Add(Label(Editor("boxSets.minMoviesHelp"), 12, true));
        controls.Children.Add(Setting(Editor("boxSets.inSearch"), Editor("boxSets.inSearchHelp"), draft.BoxSetsInSearch, v => draft.BoxSetsInSearch = v));
        controls.Children.Add(Label(Editor("boxSets.lookupNote"), 12, true));
        form.Content.Children.Add(controls);
    }

    private void TranslationPanel(EditorForm form, ManagedLibrary library)
    {
        var host = new StackPanel { Spacing = 8 };
        var choices = Choices(Languages.Select(code => (code, LanguageName(code))), null, Editor("translate.language"));
        choices.PlaceholderText = Editor("translate.pickLanguage");
        var commands = new Grid();
        var start = Action(Editor("translate.translate"), async () =>
        {
            if (choices.SelectedItem is not ComboBoxItem { Tag: string code })
            {
                return;
            }
            await ViewModel.TranslateAsync(library, code);
            if (Editing(form))
            {
                Render();
            }
        }, enabled: false);
        choices.SelectionChanged += (_, _) => start.IsEnabled = choices.SelectedItem is not null;
        commands = Pair(choices, start);
        var heading = AdminIcon.Line("Languages", Lines(Editor("translate.title"), Editor("translate.description")), 16,
            Paint("SiloMutedBrush"), 8);
        heading.IconTop = 1;
        form.Content.Children.Add(Card(Stack(heading, host), 12));
        _translationChanged = Render;
        Render();

        void Render()
        {
            host.Children.Clear();
            if (ViewModel.IsError)
            {
                host.Children.Add(Label(ViewModel.Message, 12, true));
            }
            if (ViewModel.Translations.Count == 0)
            {
                host.Children.Add(commands);
            }
            foreach (var job in ViewModel.Translations)
            {
                double percent = Math.Clamp(100 * job.Progress, 0, 100);
                string status = Editor("translate.statusWithPercent", ("status", job.ProgressMessage ?? Editor("translate.queued")),
                    ("percent", AdminText.Count((long)Math.Round(percent))));
                var stop = Action(Editor("translate.stop"), async () =>
                {
                    await ViewModel.StopTranslationAsync(library, job);
                    if (Editing(form))
                    {
                        Render();
                    }
                });
                host.Children.Add(Pair(Lines(LanguageName(job.TargetLanguage ?? ""), status), stop));
                host.Children.Add(Bar(percent, status));
            }
        }
    }

    private void Advanced(EditorForm form)
    {
        var draft = form.Draft;
        var fields = form.Content.Children;
        var flags = form.Library ?? ViewModel.Libraries.FirstOrDefault();
        var support = ViewModel.Support;
        bool chapters = flags?.ChapterThumbnailsSupported ?? true;
        if (draft.Video)
        {
            fields.Add(Setting(Editor("advanced.chapterThumbnails"), Join(Editor("advanced.chapterThumbnailsDescription"),
                chapters ? null : Editor("advanced.chapterThumbnailsUnavailable")), draft.ChapterThumbnailsEnabled,
                value => draft.ChapterThumbnailsEnabled = value, chapters));
        }
        if (!draft.Titles)
        {
            return;
        }
        bool previews = flags?.TrickplaySupported ?? (support?.Trickplay == true && support.TrickplaySupported);
        var generate = Setting(Editor("advanced.trickplayGenerate"), Editor("advanced.trickplayGenerateDescription"),
            draft.TrickplayGenerate, value => draft.TrickplayGenerate = value);
        bool sidecars = support?.TrickplaySidecars == true || form.Library is not null;
        generate.Visibility = Visible(sidecars && draft.TrickplayEnabled);
        fields.Add(Setting(Editor("advanced.trickplay"), Join(Editor("advanced.trickplayDescription"),
            previews ? null : Editor("advanced.trickplayUnavailable")), draft.TrickplayEnabled, value =>
        {
            draft.TrickplayEnabled = value;
            generate.Visibility = Visible(value && sidecars);
        }, previews || draft.TrickplayEnabled));
        fields.Add(generate);
        string marker = draft.Kind switch
        {
            "movies" => "creditsDescription", "mixed" => "introCreditsMixedDescription", _ => "introCreditsDescription",
        };
        fields.Add(Setting(Editor(draft.Kind == "movies" ? "advanced.creditsTitle" : "advanced.introCreditsTitle"),
            Editor($"advanced.{marker}"), draft.IntroDetectionEnabled, value =>
        {
            draft.IntroDetectionEnabled = value;
            form.IntroChanged = true;
        }));
        if (ViewModel.TextProvider is null)
        {
            return;
        }
        bool unavailable = ViewModel.TextProvider == "none";
        string consent = unavailable
            ? AppText.Get(draft.DialogueProcessingEnabled
                ? "granary.admin.libraries.advanced.dialogueProcessingNoProviderEnabled"
                : "granary.admin.libraries.advanced.dialogueProcessingUnavailable")
            : ViewModel.TextProviderName is { Length: > 0 } provider
                ? AppText.Get("granary.admin.libraries.advanced.dialogueAskWithProviderDescription", "provider", provider)
                : AppText.Get("granary.admin.libraries.advanced.dialogueAskWithProviderUnnamedDescription");
        fields.Add(Setting(AppText.Get("granary.admin.libraries.advanced.dialogueProcessing"), consent,
            draft.DialogueProcessingEnabled, value => draft.DialogueProcessingEnabled = value, !unavailable || draft.DialogueProcessingEnabled));
    }
}
