using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// "Previously on": the recap of the season's earlier episodes, the paged episodes before it and, on a season's first
/// episode, last season as a closed group (the web's <c>PreviouslyTab.tsx</c>).
/// </summary>
public sealed partial class PreviouslyViewModel : ObservableObject
{
    private readonly CompanionScope _scope;
    private readonly CompanionQuery<CompanionRead> _recaps;
    private readonly RecapStarts _starts;

    internal PreviouslyViewModel(CompanionScope scope, CompanionQuery<CompanionRead> recaps, RecapStarts starts)
    {
        _scope = scope;
        _recaps = recaps;
        _starts = starts;
        LastSeason = new LastSeasonViewModel(scope, starts, Update);
        Translation = new RecapTranslationViewModel(read => scope.Recaps(read, isOriginal: true), r => r.Previously, Update);
    }

    [ObservableProperty]
    public partial string Scope { get; private set; } = "";

    [ObservableProperty]
    public partial CompanionNotice? Notice { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<RecapBulletRow> Bullets { get; private set; } = [];

    /// <summary>The library has episodes before the recap's.</summary>
    [ObservableProperty]
    public partial bool HasEarlier { get; private set; }

    /// <summary>"AI summary of subtitles.", under a recap on screen.</summary>
    [ObservableProperty]
    public partial string Footer { get; private set; } = "";

    /// <summary>The paged earlier episodes, in place of the recap; null for the recap.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShowingEarlier))]
    public partial EarlierEpisodesViewModel? Earlier { get; private set; }

    public bool IsShowingEarlier => Earlier is not null;

    public LastSeasonViewModel LastSeason { get; }

    public RecapTranslationViewModel Translation { get; }

    internal void Update()
    {
        var read = _recaps.Data;
        LastSeason.Update(read?.LastSeason);
        var translated = read?.Previously;
        var section = Translation.Original ?? translated;
        bool isRefused = _starts.IsUnwritable(RecapKinds.Previously, translated);
        bool isReady = section is { IsReady: true };
        Scope = RecapTexts.Scope(section);
        Notice = section is not null
            ? RecapTexts.IsWaiting(section, isRefused)
                ? CompanionNotice.Busy("web.player.companion.state.preparingPreviously")
                : RecapTexts.Notice(section, isLastSeason: false, isRefused)
            : _recaps.HasFailed
                ? CompanionNotice.Of("web.player.companion.state.failed")
                : CompanionNotice.Busy("web.player.companion.state.preparingPreviously");
        Bullets = CompanionRowList.Keep(Bullets, isReady ? CompanionRowList.Bullets(section, showsSeason: false) : []);
        HasEarlier = read?.EarlierAvailable == true;
        Translation.Update(isReady ? translated : null);
        Footer = isReady || LastSeason.ShowsRecap ? AppText.Get("web.player.companion.footer.previously") : "";
    }

    /// <summary>The section is on screen.</summary>
    internal void Show()
    {
        LastSeason.Resume();
        Update();
    }

    /// <summary>The section left the screen: it opens on the recap again, translated.</summary>
    internal void Hide()
    {
        BackToRecap();
        Translation.Reset();
        LastSeason.Hide();
    }

    /// <summary>The viewer's access changed: what was read goes, and what is on screen is read again. The recap itself is read by <see cref="WatchCompanionViewModel"/>.</summary>
    internal void Reset()
    {
        Translation.Reset();
        LastSeason.Reset();
        if (IsShowingEarlier)
        {
            Earlier!.Leave();
            ShowEarlier();
        }
        Update();
    }

    [RelayCommand]
    private void ShowEarlier()
    {
        Earlier = new EarlierEpisodesViewModel(_scope);
        _ = Earlier.LoadMoreAsync();
    }

    [RelayCommand]
    private void BackToRecap()
    {
        Earlier?.Leave();
        Earlier = null;
    }
}
