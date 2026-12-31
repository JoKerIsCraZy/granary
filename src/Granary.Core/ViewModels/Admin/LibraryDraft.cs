using Granary.Core.Api.Admin;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Admin;

/// <summary>A private working copy of the editor, following useLibraryForm.ts and useLibrarySettings.ts.</summary>
public sealed class LibraryDraft
{
    public static IReadOnlyList<string> Kinds { get; } = ["movies", "series", "mixed", "audiobooks", "ebooks", "manga", "podcasts"];
    public static IReadOnlyList<string> TrailerOptions { get; } =
        ["trailer", "teaser", "featurette", "clip", "behind_the_scenes", "bloopers", "other"];

    private readonly Dictionary<string, List<LibraryProvider>> _providers = new(StringComparer.Ordinal);

    public string Name { get; set; } = "";
    public string Type { get; set; } = "movies";
    public string[] Paths { get; set; } = [];
    public string[] CleanPaths => Paths.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.Ordinal).ToArray();
    public bool Enabled { get; set; } = true;
    public string MetadataLanguage { get; set; } = "en";
    public bool AutoTranslateMetadata { get; set; }
    public bool ChapterThumbnailsEnabled { get; set; }
    public bool IntroDetectionEnabled { get; set; }
    public bool TrickplayEnabled { get; set; }
    public bool TrickplayGenerate { get; set; } = true;
    public bool DialogueProcessingEnabled { get; set; }
    public bool BoxSetsEnabled { get; set; }
    public int BoxSetMinMovies { get; set; } = 2;
    public bool BoxSetsInSearch { get; set; } = true;
    public HashSet<string> TrailerKinds { get; private init; } = new(TrailerOptions, StringComparer.Ordinal);
    public bool RealtimeMonitoring { get; set; } = true;
    public string EpisodeOrderProvider { get; set; } = "";
    public bool ChainEdited { get; private set; }
    public bool HasLocal => _providers.Values.Any(level => level.Any(entry => entry.Local));
    public bool LocalEnabled => _providers.Values.Any(level => level.Any(entry => entry.Local && entry.Enabled));
    public bool Video => Kind is not ("audiobooks" or "ebooks" or "manga" or "podcasts");
    public bool Titles => Kind is "movies" or "series" or "mixed";
    public bool HasMovies => Kind is "movies" or "mixed";
    public bool HasEpisodes => Kind is "series" or "mixed";
    public string Kind => Canonical(Type);

    public static string Canonical(string type) => type.Trim().ToLowerInvariant() switch
    {
        "movie" => "movies",
        "tv" or "show" or "tvshows" => "series",
        "audiobook" => "audiobooks",
        "ebook" => "ebooks",
        "podcast" => "podcasts",
        var other => other,
    };

    public static string TypeLabel(string type) => Kinds.Contains(Canonical(type))
        ? AppText.Get($"web.common.libraryType.{Canonical(type)}") : type;

    public IReadOnlyList<string> Levels => Kind switch
    {
        "movies" => ["movie"],
        "series" => ["series", "season", "episode"],
        "mixed" => ["movie", "series", "season", "episode", "audiobook", "ebook"],
        "audiobooks" => ["audiobook"],
        "ebooks" => ["ebook"],
        "manga" => ["manga"],
        "podcasts" => ["podcast", "podcast_episode"],
        _ => [],
    };

    public static LibraryDraft From(ManagedLibrary? row) => row is null ? new() : new()
    {
        Name = row.Name,
        Type = row.Type,
        Paths = [.. row.Paths],
        Enabled = row.Enabled,
        MetadataLanguage = row.MetadataLanguage,
        AutoTranslateMetadata = row.AutoTranslateMetadata,
        ChapterThumbnailsEnabled = row.ChapterThumbnailsEnabled,
        IntroDetectionEnabled = row.IntroDetectionEnabled,
        TrickplayEnabled = row.TrickplayEnabled,
        TrickplayGenerate = row.TrickplayGenerate,
        DialogueProcessingEnabled = row.DialogueProcessingEnabled,
        BoxSetsEnabled = row.BoxSetsEnabled,
        BoxSetMinMovies = row.BoxSetMinMovies,
        BoxSetsInSearch = row.BoxSetsInSearch,
        TrailerKinds = new(row.TrailerKinds, StringComparer.Ordinal),
        RealtimeMonitoring = row.RealtimeMonitoring,
        EpisodeOrderProvider = row.EpisodeOrderProvider,
    };

    public string? ValidationError => string.IsNullOrWhiteSpace(Name)
        ? AppText.Get("web.admin.common.libraryEditor.errors.nameRequired")
        : CleanPaths.Length == 0 ? AppText.Get("web.admin.common.libraryEditor.errors.pathsRequired") : null;

    internal void ResolveProviders(LibraryProviders defaults, LibraryProviders? stored)
    {
        _providers.Clear();
        ChainEdited = false;
        foreach (var level in (stored ?? defaults).Levels)
        {
            _providers[level.ContentLevel] = Ordered(level);
        }
        foreach (var key in Levels)
        {
            if (_providers.TryGetValue(key, out var entries) && entries.Count != 0)
            {
                continue;
            }
            var fallback = defaults.Levels.FirstOrDefault(l => l.ContentLevel == key);
            if (fallback is not null)
            {
                _providers[key] = Ordered(fallback);
            }
        }

        static List<LibraryProvider> Ordered(LibraryProviderLevel level) =>
            level.Entries.OrderByDescending(p => p.Local).ThenBy(p => p.Priority).ToList();
    }

    public void ClearProviders()
    {
        _providers.Clear();
        ChainEdited = false;
    }

    public IReadOnlyList<LibraryProvider> Remotes(string level) =>
        _providers.TryGetValue(level, out var list) ? list.Where(p => !p.Local).ToArray() : [];

    public void SetLocal(bool enabled)
    {
        foreach (var list in _providers.Values)
        {
            for (int i = 0; i < list.Count; i++)
            {
                if (!list[i].Local || list[i].Enabled == enabled)
                {
                    continue;
                }
                list[i] = list[i] with { Enabled = enabled };
                ChainEdited = true;
            }
        }
    }

    public void SetProvider(string level, LibraryProvider provider, bool enabled)
    {
        if (provider.Local || !_providers.TryGetValue(level, out var list))
        {
            return;
        }
        int i = list.FindIndex(p => ReferenceEquals(p, provider));
        if (i < 0 || list[i].Enabled == enabled)
        {
            return;
        }
        list[i] = list[i] with { Enabled = enabled };
        ChainEdited = true;
    }

    public void MoveProvider(string level, LibraryProvider provider, int delta)
    {
        if (provider.Local || !_providers.TryGetValue(level, out var list) || delta is not (-1 or 1))
        {
            return;
        }
        int i = list.FindIndex(p => ReferenceEquals(p, provider));
        int to = i + delta;
        if (i < 0 || to < 0 || to >= list.Count || list[to].Local)
        {
            return;
        }
        (list[i], list[to]) = (list[to], list[i]);
        ChainEdited = true;
    }

    // The API replaces the whole chain. Never send a partially loaded chain or move a local provider behind a plugin.
    internal LibraryChainWrite? ProviderBody => ChainEdited ? new(_providers.Select(pair =>
        new LibraryLevelWrite(pair.Key, pair.Value.Select((p, i) =>
            new LibraryProviderWrite(p.PluginInstallationId, p.CapabilityId, i, p.Enabled)).ToArray())).ToArray()) : null;

    internal LibraryWrite Body(ManagedLibrary? saved)
    {
        static bool? Changed(bool next, bool previous) => next == previous ? null : next;
        bool boxes = HasMovies && BoxSetsEnabled;
        return new(Name.Trim(), Type, CleanPaths, MetadataLanguage, saved is null ? null : Enabled,
            saved is null ? null : AutoTranslateMetadata, Video && ChapterThumbnailsEnabled, Titles && IntroDetectionEnabled,
            Changed(Titles && TrickplayEnabled, saved?.TrickplayEnabled ?? false),
            Changed(TrickplayGenerate, saved?.TrickplayGenerate ?? true),
            Changed(Titles && DialogueProcessingEnabled, saved?.DialogueProcessingEnabled ?? false),
            Changed(boxes, saved?.BoxSetsEnabled ?? false),
            boxes && BoxSetMinMovies != (saved?.BoxSetMinMovies ?? 2) ? BoxSetMinMovies : null,
            boxes ? Changed(BoxSetsInSearch, saved?.BoxSetsInSearch ?? true) : null,
            Video ? TrailerKinds.ToArray() : [], RealtimeMonitoring,
            saved is not null && HasEpisodes && saved.EpisodeOrderProvider != EpisodeOrderProvider ? EpisodeOrderProvider : null,
            saved is null ? ProviderBody : null);
    }
}
