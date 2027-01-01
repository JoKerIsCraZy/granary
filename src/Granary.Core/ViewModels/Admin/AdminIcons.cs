using Granary.Core.Api.Issues;

namespace Granary.Core.ViewModels.Admin;

/// <summary>
/// The icon a state, a kind or a choice has on the admin pages, as Silo's web gives it. The names are the shapes of the app's
/// <c>HudIcons</c>; an empty one is no icon.
/// </summary>
public static class AdminIcons
{
    /// <summary>A stream, beside its position (web: <c>LiveActivityTab.tsx</c>).</summary>
    public static string PlayState(bool isPaused) => isPaused ? "PauseLine" : "PlayLine";

    /// <summary>What an issue is about, in its badge (web: <c>issueParts.tsx</c>). A kind this client doesn't know is Other.</summary>
    public static string IssueCategory(string? category) => IssueCategories.KnownOrOther(category) switch
    {
        IssueCategories.Video => "Film",
        IssueCategories.Audio => "Volume",
        IssueCategories.Subtitles => "Captions",
        IssueCategories.Metadata => "Image",
        IssueCategories.Version => "Layers",
        _ => "AlertCircle",
    };

    /// <summary>A library's type (web: <c>libraryTypes.ts</c>); a folder for one this client doesn't know.</summary>
    public static string LibraryType(string type) => LibraryDraft.Canonical(type) switch
    {
        "movies" => "Film",
        "series" => "Tv",
        "mixed" => "Layers",
        "audiobooks" => "BookHeadphones",
        "ebooks" => "BookOpen",
        "manga" => "BookMarked",
        "podcasts" => "Podcast",
        _ => "FolderOpen",
    };

    /// <summary>A part of a library's editor (web: <c>LibraryEditorDialog.tsx</c>).</summary>
    public static string EditorSection(string section) => section switch
    {
        "general" => "Settings2",
        "folders" => "FolderOpen",
        "metadata" => "Database",
        "advanced" => "Sliders",
        _ => "",
    };

    /// <summary>The check of a library's folders, and what it last found (web: <c>LibraryRowParts.tsx</c>).</summary>
    public static string MountCheck(bool? healthy) => healthy switch
    {
        true => "CheckCircle",
        false => "AlertTriangle",
        null => "HardDrive",
    };

    /// <summary>A tile of the catalog's health (web: <c>LibraryCatalogHealthPanel.tsx</c>).</summary>
    public static string HealthArea(string area) => area switch
    {
        "unmatched-items" => "Search",
        "unlinked-episode-files" => "FileQuestion",
        "metadata-match-queue" => "Wrench",
        "roots" => "FolderOpen",
        "skipped-roots" => "AlertTriangle",
        "stale-ids" => "Unlink",
        _ => "",
    };

    /// <summary>A saved view of the devices (web: <c>DeviceFilters.tsx</c>).</summary>
    public static string DeviceView(string view) => view switch
    {
        "anomalies" => "AlertTriangle",
        "recent" => "Clock",
        "hdr" => "Sparkles",
        "heavyCustomizers" => "Captions",
        "dormant" => "Activity",
        _ => "",
    };

    /// <summary>A download's preparation that does not run, before its state; a running one has its bar.</summary>
    public static string Preparation(string state) => state switch
    {
        "queued" => "Clock",
        "retrying" => "RotateCw",
        "paused" => "PauseLine",
        "failed" => "AlertTriangle",
        _ => "",
    };

    /// <summary>A notice over the download locations: a warning when the location itself needs a change.</summary>
    public static string StorageWarning(StorageWarning warning)
    {
        ArgumentNullException.ThrowIfNull(warning);
        return warning.Action == "edit" ? "AlertTriangle" : "Info";
    }
}
