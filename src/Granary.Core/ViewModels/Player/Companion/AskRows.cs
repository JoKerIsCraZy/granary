using System.Globalization;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>A stretch of an answer: text, or the numbers of its sources with the punctuation that closes their sentence.</summary>
public sealed partial record AskAnswerPiece(string Text, IReadOnlyList<int> Pins)
{
    /// <summary>
    /// The answer in its order. The server writes a source as <c>[1]</c>, several in a row; the punctuation after them stays
    /// with them, so that it never starts a line.
    /// </summary>
    internal static IReadOnlyList<AskAnswerPiece> Split(string answer) =>
    [
        .. Citation().Split(answer)
            .Select((piece, index) => index % 2 == 0
                ? new AskAnswerPiece(piece, [])
                : new AskAnswerPiece(Pin().Replace(piece, ""), [.. Pin().Matches(piece).Select(Number)]))
            .Where(piece => piece.Text.Length > 0 || piece.Pins.Count > 0),
    ];

    private static int Number(Match pin) => int.Parse(pin.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    // Four digits at most: a longer number is no source, and would not fit. A bracket after the punctuation opens the next one.
    [GeneratedRegex(@"((?:\[[0-9]{1,4}\])+[\p{P}-[\[]]*)", RegexOptions.CultureInvariant)]
    private static partial Regex Citation();

    [GeneratedRegex(@"\[([0-9]{1,4})\]", RegexOptions.CultureInvariant)]
    private static partial Regex Pin();
}

/// <summary>A subtitle line an answer rests on: its number, the whole quote, and where and when it is said.</summary>
public sealed partial class AskSourceRow : ObservableObject
{
    private readonly AskSource _source;
    private readonly bool _isMovie;
    private readonly bool _isSameFile;
    private readonly Action<AskSource>? _replay;

    internal AskSourceRow(AskSource source, bool isMovie, bool isSameFile, Action<AskSource>? replay)
    {
        _source = source;
        _isMovie = isMovie;
        _isSameFile = isSameFile;
        // A line of an earlier episode would seek this one.
        _replay = isSameFile ? replay : null;
        Place = PlaceText(isReplaying: false);
    }

    public int Number => _source.N;

    public string NumberText => _source.N.ToString(CultureInfo.InvariantCulture);

    public string Text => _source.Text ?? "";

    public string Name => CanReplay
        ? AppText.Get("web.player.companion.justSaid.replayAria",
            "time", DetailFacts.Clock(AskViewModel.ReplayStart(_source)), "line", Text)
        : $"{NumberText}, {Text}, {Place}";

    public bool CanReplay => _replay is not null;

    /// <summary>"This episode · 12:34", and that it is being replayed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Name))]
    public partial string Place { get; private set; }

    /// <summary>Its number in the answer was chosen, or it is being replayed.</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; private set; }

    internal void Mark(bool isReplaying, bool isLit)
    {
        Place = PlaceText(isReplaying);
        IsCurrent = isReplaying || isLit;
    }

    [RelayCommand]
    private void Replay() => _replay?.Invoke(_source);

    private string PlaceText(bool isReplaying)
    {
        string time = DetailFacts.Clock(_source.StartSeconds);
        if (_source.Part is { } part)
        {
            return AppText.Get(isReplaying ? "web.player.companion.ask.sourcePartReplaying" : "web.player.companion.ask.sourcePart",
                "part", part, "time", time);
        }
        if (!_isSameFile)
        {
            return AppText.Get("web.player.companion.bullet.seasonEpisodeTime", ("season", RecapBulletRow.Code(_source.Season ?? 0)),
                ("episode", RecapBulletRow.Code(_source.Episode ?? 0)), ("time", time));
        }
        return AppText.Get((_isMovie, isReplaying) switch
        {
            (true, true) => "web.player.companion.ask.sourceMovieReplaying",
            (true, false) => "web.player.companion.ask.sourceMovie",
            (false, true) => "web.player.companion.ask.sourceEpisodeReplaying",
            _ => "web.player.companion.ask.sourceEpisode",
        }, "time", time);
    }
}
