using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// The closed group of last season on a season's first episode (the web's <c>LastSeasonGroup.tsx</c>). Closed, it names the
/// season and reads nothing of it, so nobody is told what they meant to skip; its bullets, and their translation, are
/// asked for only once the viewer opens it.
/// </summary>
public sealed partial class LastSeasonViewModel : ObservableObject
{
    private readonly CompanionScope _scope;
    private readonly RecapStarts _starts;
    private readonly Action _changed;
    private readonly CompanionQuery<CompanionRead> _opened;
    private RecapSection? _closed;
    private bool _isOnScreen;

    internal LastSeasonViewModel(CompanionScope scope, RecapStarts starts, Action changed)
    {
        _scope = scope;
        _starts = starts;
        _changed = changed;
        _opened = scope.Recaps(OnRead, opensLastSeason: true);
        Translation = new RecapTranslationViewModel(read => scope.Recaps(read, opensLastSeason: true, isOriginal: true), r => r.LastSeason, Show);
    }

    /// <summary>The title is a season's first episode and the library has a season before it.</summary>
    [ObservableProperty]
    public partial bool IsShown { get; private set; }

    [ObservableProperty]
    public partial string Title { get; private set; } = "";

    /// <summary>"Last 8 episodes · Show".</summary>
    [ObservableProperty]
    public partial string Meta { get; private set; } = "";

    [ObservableProperty]
    public partial bool IsOpen { get; private set; }

    [ObservableProperty]
    public partial CompanionNotice? Notice { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<RecapBulletRow> Bullets { get; private set; } = [];

    public RecapTranslationViewModel Translation { get; }

    /// <summary>A recap shows in the group: the section's note says where it comes from.</summary>
    internal bool ShowsRecap => IsShown && IsOpen && _closed?.IsReady == true;

    /// <summary>Follows the section as the read that does not open it tells it.</summary>
    internal void Update(RecapSection? section)
    {
        var before = _closed;
        _closed = section;
        IsShown = section is { State: not (CompanionStates.Empty or CompanionStates.Off) };
        // An opened read that found nothing started is not read on. Once the recap is asked for, it follows that.
        if (IsOpen && _isOnScreen && before is { IsNotStarted: true } && section is { IsNotStarted: false } && _opened.Data?.LastSeason is { IsNotStarted: true })
        {
            _ = _opened.RefreshAsync();
        }
        Show();
    }

    /// <summary>The section left the screen: it reads on when it is back.</summary>
    internal void Hide()
    {
        _isOnScreen = false;
        StopReading();
    }

    /// <summary>The viewer's access changed: the recap goes, and an open group on screen reads it again.</summary>
    internal void Reset()
    {
        Translation.Reset();
        _opened.Clear();
        if (_isOnScreen)
        {
            Resume();
        }
    }

    /// <summary>The section is on screen.</summary>
    internal void Resume()
    {
        _isOnScreen = true;
        if (IsOpen)
        {
            _ = _opened.RefreshAsync();
        }
        Show();
    }

    [RelayCommand]
    private void Toggle()
    {
        IsOpen = !IsOpen;
        if (IsOpen)
        {
            _ = _opened.RefreshAsync();
        }
        else
        {
            StopReading();
        }
        Show();
        _changed();
    }

    private void StopReading()
    {
        _opened.Stop();
        Translation.Reset();
    }

    private void OnRead()
    {
        Show();
        if (IsOpen && _isOnScreen && _scope.AttemptId is { } attempt
            && _opened.Data?.LastSeason is { IsReady: true, Translation: { State: CompanionStates.NotStarted } translation }
            && _scope.Claim($"{attempt}:{RecapKinds.LastSeason}:translation:{translation.Language}"))
        {
            _ = TranslateAsync();
        }
    }

    private async Task TranslateAsync()
    {
        if (await _scope.RequestRecapAsync(RecapKinds.LastSeason) == true && IsOpen && _isOnScreen)
        {
            await _opened.RefreshAsync();
        }
    }

    private void Show()
    {
        var range = _closed?.Range;
        Title = range is null ? AppText.Get("web.player.companion.lastSeason.title")
            : AppText.Get("web.detail.seasons.numbered", "season", range.Season);
        Meta = range is null ? ""
            : AppText.Get(IsOpen ? "web.player.companion.lastSeason.expandedMeta" : "web.player.companion.lastSeason.collapsedMeta",
                "count", range.LastEpisode - range.FirstEpisode + 1);
        var translated = _opened.Data?.LastSeason;
        var section = Translation.Original ?? translated;
        bool isRefused = _starts.IsUnwritable(RecapKinds.LastSeason, _closed);
        Notice = !IsOpen ? null
            : _opened.HasFailed ? CompanionNotice.Of("web.player.companion.state.failed")
            : section is null || RecapTexts.IsWaiting(section, isRefused) ? CompanionNotice.Busy("web.player.companion.state.preparingLastSeason")
            : RecapTexts.Notice(section, isLastSeason: true, isRefused);
        bool isReady = IsOpen && !_opened.HasFailed && section is { IsReady: true };
        Bullets = CompanionRowList.Keep(Bullets, isReady ? CompanionRowList.Bullets(section, showsSeason: true) : []);
        Translation.Update(isReady ? translated : null);
    }
}
