using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Abstractions;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.LiveTv;

/// <summary>What the list reads and tells the time with: the player's own.</summary>
internal sealed record ChannelTrayParts(LiveTvApi Api, Uri Server, LiveTvClock Clock, LiveTvTimeZone TimeZone, LiveTvChanges Changes, LiveTvChoices Choices,
    IUiDispatcher Dispatcher, TimeProvider Time, ILogger Logger);

/// <summary>
/// The lineup as a list beside the picture, to pick a channel from (the web's <c>components/tv/ChannelTray.tsx</c>): every channel
/// with what it shows now, narrowed by a group or a search. A search and a typed number look in the whole lineup whichever group
/// is chosen: a viewer who types "205" means that channel.
/// </summary>
/// <remarks>Used on the UI thread. One lasts from opening the list until it closes.</remarks>
public sealed partial class ChannelTrayViewModel : ObservableObject, IDisposable
{
    /// <summary>Typed digits stay one number for this long after the last.</summary>
    internal static readonly TimeSpan NumberEntry = TimeSpan.FromMilliseconds(1500);

    /// <summary>The list goes to a typed number, and a search is made, after this pause in typing.</summary>
    internal static readonly TimeSpan TypingPause = TimeSpan.FromMilliseconds(250);

    private const int LongestNumber = 8;

    private readonly ChannelTrayParts _parts;
    private readonly Action<string?> _done;
    private readonly Action<LiveTvGuideRouteParameter> _showInGuide;
    private readonly WatchTimer _tick;
    private readonly WatchTimer _typing;
    private readonly WatchTimer _numberTyping;
    private readonly WatchTimer _numberEntry;
    private readonly CancellationTokenSource _closing = new();
    // The search the list shows; it follows Search after a pause.
    private string _searched = "";

    /// <param name="current">The channel that plays, as far as it is known.</param>
    /// <param name="digit">A digit typed while watching: the list opens in number entry.</param>
    /// <param name="done">The viewer picked a channel, or closed the list (null).</param>
    /// <param name="showInGuide">The viewer picked a channel that a search found by a later program: that is in the guide, not on now.</param>
    internal ChannelTrayViewModel(ChannelTrayParts parts, string currentId, TvChannel? current, string digit, Action<string?> done,
        Action<LiveTvGuideRouteParameter> showInGuide)
    {
        _parts = parts;
        _done = done;
        _showInGuide = showInGuide;
        CurrentId = currentId;
        _tick = new WatchTimer(parts.Time, parts.Dispatcher);
        _typing = new WatchTimer(parts.Time, parts.Dispatcher);
        _numberTyping = new WatchTimer(parts.Time, parts.Dispatcher);
        _numberEntry = new WatchTimer(parts.Time, parts.Dispatcher);
        List = new ChannelListWindow(ReadAsync, item => new ChannelRowViewModel(item, this), parts.Clock, parts.Dispatcher, parts.Time, parts.Logger);
        InitializeGroups(digit.Length == 0 && parts.Choices.Current.ListsByGroup ? current?.Group : null);
        parts.Changes.Changed += OnChanged;
        List.LineupMoved += OnLineupMoved;
        List.PropertyChanged += OnListChanged;
        _tick.Set(LiveTvViewModel.TickInterval, Tick);
        // Opened by a digit, the list starts at that number; else around the channel that plays.
        if (ChannelNumber().IsMatch(digit))
        {
            TypedNumber = digit;
            _numberEntry.Set(NumberEntry, () => TypedNumber = "");
            List.Open(TvFilter.All, new TvListPlace(FromNumber: digit), ChannelListAlign.Start, takesFocus: true);
        }
        else
        {
            OpenGroup(takesFocus: true);
        }
    }

    public ChannelListWindow List { get; }

    /// <summary>The channel that plays: marked, and in view when the list opens.</summary>
    internal string CurrentId { get; }

    internal Uri Server => _parts.Server;

    internal DateTimeOffset Now => _parts.Clock.Now;

    internal TvZone Zone => _parts.TimeZone.Zone;

    /// <summary>What the viewer types to find a channel; the list follows after a pause.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching))]
    public partial string Search { get; set; } = "";

    public bool IsSearching => Search.Trim().Length > 0;

    /// <summary>The number being typed, for the moment it takes; empty otherwise.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTypedNumber))]
    public partial string TypedNumber { get; private set; } = "";

    public bool HasTypedNumber => TypedNumber.Length > 0;

    /// <summary>What stands in the place of the rows while there are none: what is the matter; empty while there are some.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; private set; } = AppText.Get("web.ui.loading");

    public bool HasMessage => Message.Length > 0;

    /// <summary>The message offers to clear the search.</summary>
    [ObservableProperty]
    public partial bool OffersClearSearch { get; private set; }

    /// <summary>The message offers to read the list again.</summary>
    [ObservableProperty]
    public partial bool OffersRetry { get; private set; }

    /// <summary>"Checking program titles…": the search may find more in a moment.</summary>
    [ObservableProperty]
    public partial bool IsCheckingPrograms { get; private set; }

    /// <summary>The search box is to take the focus: a letter typed in the list started a search.</summary>
    public event EventHandler? SearchStarted;

    /// <summary>Closes the list and goes on with the channel that plays.</summary>
    [RelayCommand]
    private void Close() => _done(null);

    internal void Pick(ChannelRowViewModel row)
    {
        if (row.Text.LaterStart is { } start)
        {
            _showInGuide(new LiveTvGuideRouteParameter(row.Id, start));
        }
        else
        {
            _done(row.Id);
        }
    }

    /// <summary>The best match of what was typed, once the search has answered.</summary>
    public void PickFirst()
    {
        if (List is { HasArrived: true, Rows: [var first, ..] } && _searched == Search.Trim())
        {
            Pick(first);
        }
    }

    /// <summary>Takes the search off again.</summary>
    [RelayCommand]
    private void ClearSearch() => Search = "";

    [RelayCommand]
    private void Retry() => List.Retry();

    /// <summary>The viewer went to a row.</summary>
    public void Activate(ChannelRowViewModel row) => List.Activate(row);

    /// <summary>Moves the focus along the rows; it stops at the ends of those read.</summary>
    public void Move(int by) => List.GoTo((List.Active?.Place ?? List.First) + by);

    /// <summary>To the first channel of the list shown, whichever it is, or to its last.</summary>
    public void GoToEnd(bool isLast)
    {
        if (isLast ? !List.HasNext : !List.HasPrevious)
        {
            List.GoTo(isLast ? List.Total - 1 : 0);
            return;
        }
        var place = new TvListPlace(Offset: isLast ? Math.Max(0, List.Total - ChannelListWindow.PageSize) : 0);
        List.Open(Shown, place, ChannelListAlign.Center, takesFocus: false, isLast);
    }

    /// <summary>
    /// A key typed in the list. Digits are a channel's number until a pause; a letter starts a search with it and the digits before
    /// it: "3sat" is a name, not channel 3.
    /// </summary>
    /// <returns>False for a key that is neither.</returns>
    public bool Type(char key)
    {
        if (char.IsAsciiDigit(key) || key is '.' or '-')
        {
            string typed = TypedNumber + key;
            GoToNumber(typed.Length > LongestNumber ? typed[^LongestNumber..] : typed);
            return true;
        }
        if (char.IsControl(key) || char.IsWhiteSpace(key))
        {
            return false;
        }
        string search = Search + TypedNumber + key;
        // No longer than the box takes.
        Search = search.Length > LiveTvApi.MaxSearch ? search[..LiveTvApi.MaxSearch] : search;
        SearchStarted?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>Takes the last digit typed back; false when none is.</summary>
    public bool TakeBack()
    {
        if (!HasTypedNumber)
        {
            return false;
        }
        GoToNumber(TypedNumber[..^1]);
        return true;
    }

    public void Dispose()
    {
        _parts.Changes.Changed -= OnChanged;
        List.Dispose();
        foreach (var timer in new[] { _tick, _typing, _numberTyping, _numberEntry })
        {
            timer.Dispose();
        }
        _closing.Cancel();
    }

    // What the server takes as a channel number: 5, 5.1, 5-2.
    [GeneratedRegex(@"^[0-9]+(?:[.-][0-9]+)?$")]
    private static partial Regex ChannelNumber();

    // Which list the rows are of: a search of the whole lineup, or the group chosen.
    private TvFilter Shown => _searched.Length > 0 ? new TvFilter(Search: _searched) : Group.Filter;

    private async Task<TvOnNowPage> ReadAsync(TvFilter filter, TvListPlace place, int limit, CancellationToken cancellationToken)
    {
        // A row draws a logo and no other picture.
        var page = await _parts.Api.OpenOnNowAsync(Server, filter, place, limit, ImageParameters.None, cancellationToken);
        _parts.Clock.Note(page.ServerTime);
        return page;
    }

    partial void OnSearchChanged(string value)
    {
        LetGoOfNumber();
        IsPicking = false;
        MarkGroup();
        _typing.Set(TypingPause, () =>
        {
            string searched = Search.Trim();
            if (searched.Length > LiveTvApi.MaxSearch)
            {
                searched = searched[..LiveTvApi.MaxSearch];
            }
            if (searched == _searched)
            {
                return;
            }
            _searched = searched;
            if (searched.Length > 0)
            {
                List.Open(Shown, default, ChannelListAlign.Center, takesFocus: false);
            }
            else
            {
                OpenGroup(takesFocus: false);
            }
        });
        Tell();
    }

    // The whole lineup, at that number or the next after it. "12." is a number half typed: the list waits for the rest.
    private void GoToNumber(string typed)
    {
        TypedNumber = typed;
        _numberTyping.Clear();
        _numberEntry.Clear();
        if (typed.Length > 0)
        {
            _numberEntry.Set(NumberEntry, () => TypedNumber = "");
        }
        if (ChannelNumber().IsMatch(typed))
        {
            _numberTyping.Set(TypingPause, () => ShowNumber(typed));
        }
    }

    private void ShowNumber(string number)
    {
        _searched = "";
        if (Search.Length > 0)
        {
            string entry = TypedNumber;
            Search = "";
            _typing.Clear();
            TypedNumber = entry;
            _numberEntry.Set(NumberEntry, () => TypedNumber = "");
        }
        ShowAll();
        List.Open(TvFilter.All, new TvListPlace(FromNumber: number), ChannelListAlign.Start, takesFocus: false);
    }

    private void LetGoOfNumber()
    {
        TypedNumber = "";
        _numberTyping.Clear();
        _numberEntry.Clear();
    }

    private void OnChanged(object? sender, LiveTvChange change)
    {
        List.Invalidate();
        ReadGroups();
    }

    private void OnLineupMoved(object? sender, EventArgs e) => ReadGroups();

    private void OnListChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(ChannelListWindow.State) or nameof(ChannelListWindow.IsSearchPartial))
        {
            Tell();
        }
    }

    private void Tick()
    {
        List.Tick();
        _tick.Set(LiveTvViewModel.TickInterval, Tick);
    }

    // Still being read, could not be read, or the list is empty.
    private void Tell()
    {
        IsCheckingPrograms = List.HasArrived && List.IsSearchPartial;
        bool isFailed = List.State == LibraryLoadState.Error;
        bool isRefused = isFailed && List.IsSearchRefused;
        Message = List.Rows.Count > 0 || IsCheckingPrograms ? ""
            : AppText.Get(isRefused ? "web.tv.search.refused.title"
                : isFailed ? "web.tv.onNow.loadFailed"
                : !List.HasArrived ? "web.ui.loading"
                : IsSearching ? "web.tv.search.empty.title"
                : Group.Kind switch
                {
                    ChannelGroupKind.Source => "web.tv.groups.empty.title",
                    ChannelGroupKind.Favorites => "web.tv.guide.emptyFavorites.title",
                    _ => "web.tv.guide.emptyCollection.title",
                });
        OffersClearSearch = HasMessage && IsSearching && (isRefused || !isFailed);
        OffersRetry = HasMessage && isFailed && !isRefused;
    }
}
