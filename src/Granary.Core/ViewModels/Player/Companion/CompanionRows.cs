using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>What a section says in place of its rows, or under them: a wait, a failure, nothing to show.</summary>
public sealed record CompanionNotice(string Text, string Detail = "", bool IsBusy = false)
{
    internal static CompanionNotice Of(string key) => new(AppText.Get(key));

    internal static CompanionNotice Busy(string key) => new(AppText.Get(key), IsBusy: true);
}

/// <summary>A subtitle line, or a moment of "So far": its text and its time. It plays from there where the viewer may seek.</summary>
public sealed partial class CompanionLineRow : ObservableObject
{
    private readonly Action? _select;

    internal CompanionLineRow(string text, string time, string name, Action? select)
    {
        Text = text;
        Time = time;
        Name = name;
        _select = select;
    }

    /// <summary>From a subtitle or the server's AI: shown as it is, never as markup.</summary>
    public string Text { get; }

    public string Time { get; }

    public string Name { get; }

    public bool CanSelect => _select is not null;

    internal (string, string, bool) Content => (Text, Time, CanSelect);

    [RelayCommand]
    private void Select() => _select?.Invoke();
}

/// <summary>A point of a recap. One that rests on a subtitle line opens in place to show it, so the viewer can check it.</summary>
public sealed partial class RecapBulletRow : ObservableObject
{
    internal RecapBulletRow(string text, RecapEpisode? episode, DialogueLine? line, bool showsSeason)
    {
        Text = text;
        HasLine = line is not null;
        Line = line?.Text ?? "";
        string? time = line is null ? null : DetailFacts.Clock(line.StartSeconds);
        Label = episode is null ? "" : EpisodeLabel(episode, time, showsSeason);
        Cited = time is null ? "" : CitedLabel(episode, time, showsSeason);
    }

    public string Text { get; }

    /// <summary>"E3 · 5:30", with the season on last season's; without a line the episode alone.</summary>
    public string Label { get; }

    /// <summary>It rests on a line. One without rests on the episode's description, and says so.</summary>
    public bool HasLine { get; }

    public string Line { get; }

    public string Cited { get; }

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    internal (string, string, string, bool) Content => (Text, Label, Line, HasLine);

    [RelayCommand]
    private void Toggle() => IsOpen = HasLine && !IsOpen;

    private static string EpisodeLabel(RecapEpisode episode, string? time, bool showsSeason) => (time, showsSeason) switch
    {
        ({ } at, true) => AppText.Get("web.player.companion.bullet.seasonEpisodeTime",
            ("season", Code(episode.Season)), ("episode", Code(episode.Number)), ("time", at)),
        ({ } at, false) => AppText.Get("web.player.companion.bullet.episodeTime", ("episode", Code(episode.Number)), ("time", at)),
        (null, true) => AppText.Get("web.player.hud.episode", ("season", Code(episode.Season)), ("episode", Code(episode.Number))),
        _ => AppText.Get("web.detail.episodes.partCode", ("episode", Code(episode.Number))),
    };

    private static string CitedLabel(RecapEpisode? episode, string time, bool showsSeason) => episode is not null && showsSeason
        ? AppText.Get("web.player.companion.bullet.citedLineSeason",
            ("season", Code(episode.Season)), ("episode", Code(episode.Number)), ("time", time))
        : AppText.Get("web.player.companion.bullet.citedLine", ("episode", episode is null ? "" : Code(episode.Number)), ("time", time));

    /// <summary>A number inside a code such as "E3": plain digits in every language, as the web's <c>codeNumber</c>.</summary>
    internal static string Code(int number) => number.ToString(CultureInfo.InvariantCulture);
}

internal static class CompanionRowList
{
    /// <summary>The rows on screen when <paramref name="next"/> says the same: a poll then closes no opened row and moves no focus.</summary>
    public static IReadOnlyList<RecapBulletRow> Keep(IReadOnlyList<RecapBulletRow> shown, IReadOnlyList<RecapBulletRow> next) =>
        shown.Select(r => r.Content).SequenceEqual(next.Select(r => r.Content)) ? shown : next;

    public static IReadOnlyList<CompanionLineRow> Keep(IReadOnlyList<CompanionLineRow> shown, IReadOnlyList<CompanionLineRow> next) =>
        shown.Select(r => r.Content).SequenceEqual(next.Select(r => r.Content)) ? shown : next;

    public static IReadOnlyList<RecapBulletRow> Bullets(RecapSection? section, bool showsSeason) =>
        [.. (section?.Bullets ?? []).Select(b => new RecapBulletRow(b.Text ?? "", b.Episode, b.Line, showsSeason))];
}
