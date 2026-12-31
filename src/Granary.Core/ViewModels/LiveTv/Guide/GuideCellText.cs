using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Guide;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv.Guide;

/// <summary>
/// What a cell of the guide says, and what of it at which width (the web's <c>components/tv/guideCell.ts</c> and
/// <c>GuideCellBody.tsx</c>). The guide has hundreds of cells: how much fits is decided by their width, not by measuring them.
/// </summary>
public sealed record GuideCellText
{
    /// <summary>A narrower cell says nothing: a channel of short clips would be a row of cut letters.</summary>
    public const double LeastWidth = 44;

    /// <summary>From here on the time stands under the title.</summary>
    public const double WidthForTime = 108;

    private const double WidthForEnd = 150;
    private const double WidthForMark = 170;
    private const double WidthForRating = 170;
    private const double WidthForYear = 180;
    private const double WidthForEpisodeAndTime = 260;

    // One line shows an episode's name only where this many of its letters fit: "· Re…" after the number tells nothing.
    private const int LeastOfName = 8;

    private GuideCellText()
    {
    }

    public GuideCellKind Kind { get; private init; }

    /// <summary>"The Glass Horizon (2024)", "18 short programs", or what there is instead of a program.</summary>
    public string Title { get; private init; } = "";

    /// <summary>The title without the year, for a cell that needs the room.</summary>
    public string ShortTitle { get; private init; } = "";

    /// <summary>"S2:E6"; the guide names a series, its number and name tell its episodes apart.</summary>
    public string EpisodeCode { get; private init; } = "";

    public string EpisodeName { get; private init; } = "";

    /// <summary>When the program itself starts, which a cell cut by the schedule's edge does not share.</summary>
    public string Start { get; private init; } = "";

    public string TimeRange { get; private init; } = "";

    /// <summary>How long a run of short programs is, "30m".</summary>
    public string Length { get; private init; } = "";

    public string Rating { get; private init; } = "";

    public TvProgramMark Mark { get; private init; }

    /// <summary>The cell read aloud, and shown where its text is cut.</summary>
    public string Label { get; private init; } = "";

    /// <summary>The cell is a program or a run of them: it has details.</summary>
    public bool IsDescribed => Kind is GuideCellKind.Program or GuideCellKind.Block;

    /// <summary>How many letters of the episode's name must fit for one line to show it.</summary>
    public int NameFloor => Math.Min(LeastOfName, EpisodeName.EnumerateRunes().Count());

    public static GuideCellText Of(GuideCell cell, bool isOn, TvZone zone)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(zone);
        // Time without a program is the cell's own; a program's may begin before it.
        var span = cell.Kind is GuideCellKind.Unlisted ? new GuideSpan(cell.Start, cell.End) : cell.Times;
        var (start, end) = TvText.Times(span.From, span.To, zone);
        var text = new GuideCellText { Kind = cell.Kind, Start = start, TimeRange = TvText.TimeRange(span.From, span.To, zone) };
        string Label(string title) => AppText.Get(isOn ? "web.tv.cell.labelNow" : "web.tv.cell.label", ("title", title), ("start", start), ("end", end));
        switch (cell.Kind)
        {
            case GuideCellKind.Block:
                string count = TvText.ShortPrograms(cell.Block!.ProgramCount);
                return text with { Title = count, ShortTitle = count, Length = TvText.SlotLength(span.From, span.To), Label = Label(count) };
            case GuideCellKind.Unavailable:
                string none = AppText.Get("web.tv.cell.unavailable");
                return text with { Title = none, ShortTitle = none, Label = AppText.Get("web.tv.cell.unavailableLabel", ("start", start), ("end", end)) };
            case GuideCellKind.Unlisted:
                string unlisted = AppText.Get("tv.guide.noListings");
                return text with { Title = unlisted, ShortTitle = unlisted, Label = AppText.Get("web.tv.cell.label", ("title", unlisted), ("start", start), ("end", end)) };
            default:
                var program = cell.Program!;
                string title = TvText.TitleWithYear(program.Title, cell.Summary?.Year);
                var (code, name) = TvText.EpisodeParts(program);
                string episode = TvText.EpisodeLine(new TvSlot(program));
                return text with
                {
                    Title = title, ShortTitle = program.Title, EpisodeCode = code, EpisodeName = name, Rating = program.Rating ?? "", Mark = OnNowText.MarkOf(program, isOn),
                    Label = Label(episode.Length > 0 ? title + TvText.Separator + episode : title),
                };
        }
    }

    /// <summary>The cell's lines where <paramref name="width"/> of it is in view.</summary>
    /// <param name="isCompact">The row has one line.</param>
    public GuideCellLines At(double width, bool isCompact)
    {
        if (width < LeastWidth)
        {
            return new GuideCellLines("", IsCut: true);
        }
        if (Kind is GuideCellKind.Unavailable or GuideCellKind.Unlisted)
        {
            return new GuideCellLines(Title);
        }
        bool isCut = isCompact || width < WidthForEpisodeAndTime;
        if (Kind == GuideCellKind.Block)
        {
            return new GuideCellLines(Title, isCompact ? "" : TimeRange + TvText.Separator + Length, HasBlockMark: width >= WidthForMark, IsCut: isCut);
        }
        if (width < WidthForTime)
        {
            return new GuideCellLines(ShortTitle, IsSmall: true, IsCut: isCut);
        }
        string title = width < WidthForYear ? ShortTitle : Title;
        if (isCompact)
        {
            return new GuideCellLines(title, Mark: Mark, IsCut: isCut);
        }
        string episode = EpisodeCode.Length > 0 && EpisodeName.Length > 0 ? EpisodeCode + TvText.Separator + EpisodeName : EpisodeCode + EpisodeName;
        return episode.Length > 0
            ? new GuideCellLines(title, episode, width >= WidthForEpisodeAndTime ? TvText.Separator + TimeRange : "", Mark: Mark, IsCut: isCut)
            : new GuideCellLines(title, width < WidthForEnd ? Start : TimeRange, Rating.Length > 0 && width >= WidthForRating ? TvText.Separator + Rating : "",
                IsAsideDropped: true, Mark: Mark, IsCut: isCut);
    }
}

/// <summary>What a cell shows at its width.</summary>
/// <param name="Title">Empty for a cell too narrow for any text.</param>
/// <param name="Second">The line under the title, cut where it does not fit; in one line there is none.</param>
/// <param name="Aside">What follows on that line and is not cut.</param>
/// <param name="IsAsideDropped">Where it does not fit it is left out, and the line before it is not cut for it.</param>
/// <param name="IsSmall">Only the title, in small letters on two lines.</param>
/// <param name="IsCut">Not everything may be seen: the cell's label is its tooltip.</param>
public sealed record GuideCellLines(string Title, string Second = "", string Aside = "", bool IsAsideDropped = false, bool IsSmall = false, bool HasBlockMark = false,
    TvProgramMark Mark = TvProgramMark.None, bool IsCut = false);
