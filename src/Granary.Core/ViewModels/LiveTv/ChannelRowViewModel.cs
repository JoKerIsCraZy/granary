using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What a row of the player's channel list says at one moment. A record, so a row whose words did not change tells its view nothing.</summary>
public sealed record ChannelRowText
{
    /// <summary>The program that is on, with its year; or that nothing is on, or that no guide lists it.</summary>
    public string Heading { get; private init; } = "";

    /// <summary>A program with a title is on.</summary>
    public bool HasProgram { get; private init; }

    public TvProgramMark Mark { get; private init; }

    /// <summary>"37m left"; empty for a channel nobody can play.</summary>
    public string TimeLeft { get; private init; } = "";

    /// <summary>How far the program is, 0 to 1 in steps of a hundredth.</summary>
    public double Position { get; private init; }

    /// <summary>The later program a search found the channel by, in place of what is on now, and when it begins; empty otherwise.</summary>
    public string LaterTitle { get; private init; } = "";

    public string LaterTime { get; private init; } = "";

    public DateTimeOffset? LaterStart { get; private init; }

    public bool IsLater => LaterStart is not null;

    /// <summary>Neither a program that is on nor a later one: the line is quiet.</summary>
    public bool IsQuiet => !HasProgram && !IsLater;

    internal static ChannelRowText Of(TvOnNowItem item, DateTimeOffset now, TvZone zone)
    {
        if (item.Channel.Matched is { By: "upcoming", ProgramTitle: { Length: > 0 } title, ProgramStartAt: { } start } && start > now)
        {
            return new ChannelRowText { LaterTitle = title, LaterTime = TvText.UpcomingTime(start, now, zone), LaterStart = start };
        }
        // Between reads the row is stepped on by the clock: a program that ended gives way to the next.
        var slot = TvProgramTimes.PlayingAt(item, now).Now;
        if (slot is null || slot.Program.IsUnlisted)
        {
            return new ChannelRowText { Heading = AppText.Get(slot is null ? "web.tv.cell.unavailable" : "tv.guide.noListings") };
        }
        var program = slot.Program;
        return new ChannelRowText
        {
            Heading = TvText.Heading(slot),
            HasProgram = true,
            Mark = OnNowText.MarkOf(program, isOn: true),
            TimeLeft = item.Channel.Unplayable is null ? TvText.LeftLabel(TvText.TimeLeft(program.EndAt, now)) : "",
            Position = Math.Round(TvProgramTimes.Progress(program.StartAt, program.EndAt, now), 2),
        };
    }
}

/// <summary>One channel of the player's list (the web's <c>ChannelTrayRow.tsx</c>).</summary>
public sealed partial class ChannelRowViewModel : ObservableObject
{
    private readonly ChannelTrayViewModel _tray;

    internal ChannelRowViewModel(TvOnNowItem item, ChannelTrayViewModel tray)
    {
        _tray = tray;
        Item = item;
        Channel = TvChannelLook.Of(item.Channel, tray.Server);
        IsFavorite = item.Channel.Favorite;
        IsCurrent = item.Channel.Id == tray.CurrentId;
        Text = ChannelRowText.Of(item, tray.Now, tray.Zone);
    }

    /// <summary>What the server said last.</summary>
    internal TvOnNowItem Item { get; private set; }

    public string Id => Item.Channel.Id;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial TvChannelLook Channel { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    public partial ChannelRowText Text { get; private set; }

    [ObservableProperty]
    public partial bool IsFavorite { get; private set; }

    /// <summary>The channel that plays.</summary>
    public bool IsCurrent { get; }

    /// <summary>The one row of the list Tab stops at.</summary>
    [ObservableProperty]
    public partial bool IsActive { get; internal set; }

    /// <summary>Its place in the whole list, from 0.</summary>
    [ObservableProperty]
    public partial int Place { get; internal set; }

    /// <summary>How many characters wide the list's column of numbers is: the same in every row.</summary>
    [ObservableProperty]
    public partial int NumberChars { get; internal set; } = 2;

    /// <summary>The whole row for a screen reader: the channel, what is on and how long it has left; or the way to the later program it was found by.</summary>
    public string Label => string.Join(TvText.Separator, new[]
    {
        Channel.Label,
        Text.IsLater ? AppText.Get("web.tv.search.showInGuide", ("title", Text.LaterTitle), ("time", Text.LaterTime)) : Text.Heading,
        Channel.IsUnplayable ? AppText.Get("web.tv.live.unplayable") : Text.TimeLeft,
    }.Where(part => part.Length > 0));

    internal void Update(TvOnNowItem item)
    {
        Item = item;
        Channel = TvChannelLook.Of(item.Channel, _tray.Server);
        IsFavorite = item.Channel.Favorite;
        Tick();
    }

    internal void Tick() => Text = ChannelRowText.Of(Item, _tray.Now, _tray.Zone);

    /// <summary>Goes to the channel.</summary>
    [RelayCommand]
    private void Pick() => _tray.Pick(this);
}
