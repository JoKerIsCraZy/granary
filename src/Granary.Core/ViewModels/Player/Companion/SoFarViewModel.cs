using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>
/// "So far": what happened up to the point the viewer last paused at (the web's <c>SoFarTab.tsx</c> and <c>useSoFar.ts</c>).
/// The server's nearest earlier recap stands in while it writes the point's own, which is asked for once per 30 s of the
/// title, playback attempt and language, and only while the section is on screen: the web asks at each pause for its card on
/// pause, which Granary does not have yet. Replaying a moment moves the playhead, never the list.
/// </summary>
public sealed partial class SoFarViewModel : ObservableObject
{
    /// <summary>Earlier than this there is too little to tell.</summary>
    internal const int FloorSeconds = 120;

    private const int StepSeconds = 30;

    private readonly CompanionScope _scope;
    private readonly ICompanionPlayer _player;
    private readonly Action<double, double> _replay;
    private readonly bool _isSplitFilm;
    private readonly HashSet<string> _refused = [];
    private readonly Dictionary<string, int> _accepted = [];
    private CompanionQuery<CompanionRead>? _query;
    private int? _point;
    private int _openedAt;
    private bool _isOnScreen;

    internal SoFarViewModel(CompanionScope scope, ICompanionPlayer player, bool isSplitFilm, Action<double, double> replay)
    {
        _scope = scope;
        _player = player;
        _isSplitFilm = isSplitFilm;
        _replay = replay;
        Translation = new RecapTranslationViewModel(read => scope.Recaps(read, at: _point, isOriginal: true), r => r.SoFar, Update);
    }

    [ObservableProperty]
    public partial string Scope { get; private set; } = "";

    /// <summary>In place of the events, or under them while newer ones are written.</summary>
    [ObservableProperty]
    public partial CompanionNotice? Notice { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<CompanionLineRow> Events { get; private set; } = [];

    [ObservableProperty]
    public partial string Footer { get; private set; } = "";

    /// <summary>"Only the host can seek in a Watch Party.", for a guest.</summary>
    [ObservableProperty]
    public partial string GuestNote { get; private set; } = "";

    public RecapTranslationViewModel Translation { get; }

    /// <summary>The viewer paused somewhere else, or went back before the point (null).</summary>
    internal void Take(int? point)
    {
        if (point == _point)
        {
            return;
        }
        _point = point;
        _query?.Stop();
        _query = null;
        Translation.Reset();
        if (point >= FloorSeconds)
        {
            _query = _scope.Recaps(OnRead, at: point);
            _ = _query.RefreshAsync();
        }
        Update();
    }

    /// <summary>The panel opened at <paramref name="seconds"/>, which says whether "So far" could exist yet.</summary>
    internal void Open(int seconds)
    {
        _openedAt = seconds;
        Update();
    }

    /// <summary>The section is on screen.</summary>
    internal void Show()
    {
        _isOnScreen = true;
        OnRead();
    }

    /// <summary>The section left the screen: it shows the translation again when it is back.</summary>
    internal void Hide()
    {
        _isOnScreen = false;
        Translation.Reset();
        Update();
    }

    /// <summary>The viewer's access changed: the events go and are read again.</summary>
    internal void Reset()
    {
        Translation.Reset();
        _query?.Clear();
        _ = _query?.RefreshAsync();
        Update();
    }

    /// <summary>The library no longer offers recaps: nothing more is read or asked for.</summary>
    internal void Stop() => Take(null);

    /// <summary>The read answered, or another attempt plays the file: what is not written yet is asked for in its name.</summary>
    internal void OnRead()
    {
        Ask();
        Update();
    }

    internal void Update()
    {
        var translated = _query?.Data?.SoFar;
        var section = Translation.Original ?? translated;
        var events = section?.Events ?? [];
        bool isRefused = IsRefused(translated);
        bool isWriting = translated?.State == CompanionStates.Preparing
            || (translated is { IsNotStarted: true } && _scope.AttemptId is not null && !isRefused);
        Scope = events.Count > 0 ? ScopeText(section!)
            : isWriting && _query is not null ? AppText.Get(Worded("web.player.companion.soFar.writingEpisode",
                "web.player.companion.soFar.writingPart", "web.player.companion.soFar.writingMovie"))
            : "";
        Notice = _query is null ? TooSoon()
            : events.Count > 0 ? UnderEvents(section!, isWriting, isRefused)
            : InPlace(section, isWriting, isRefused);
        Events = CompanionRowList.Keep(Events, [.. events.Select(Row)]);
        Translation.Update(events.Count > 0 ? translated : null);
        Footer = events.Count == 0 ? ""
            : AppText.Get(_player.CanSeek ? "web.player.companion.footer.soFar" : "web.player.companion.footer.plain");
        GuestNote = events.Count == 0 || _player.CanSeek ? "" : AppText.Get("web.player.companion.justSaid.guestNote");
    }

    private CompanionNotice TooSoon() => CompanionNotice.Of((_point ?? _openedAt) < FloorSeconds
        ? "web.player.companion.soFar.tooEarly"
        : "web.player.companion.soFar.notStarted");

    private CompanionNotice? UnderEvents(RecapSection section, bool isWriting, bool isRefused)
    {
        if (isWriting)
        {
            string time = DetailFacts.Clock(_point!.Value / StepSeconds * StepSeconds);
            return new CompanionNotice(AppText.Get("web.player.companion.soFar.writingUpTo", "time", time), IsBusy: true);
        }
        return isRefused || section.State == CompanionStates.Failed ? CompanionNotice.Of("web.player.companion.state.failed") : null;
    }

    private CompanionNotice InPlace(RecapSection? section, bool isWriting, bool isRefused)
    {
        bool isLoading = _query!.Data is null && !_query.HasFailed;
        if (isWriting || isLoading)
        {
            return CompanionNotice.Busy("web.player.companion.state.preparingSoFar");
        }
        if (isRefused || _query.Data is null)
        {
            return CompanionNotice.Of("web.player.companion.state.failed");
        }
        return CompanionNotice.Of(section?.State switch
        {
            CompanionStates.Failed => "web.player.companion.state.failed",
            CompanionStates.Off => "web.player.companion.state.off",
            CompanionStates.Empty when section.Reason == RecapReasons.NoSubtitles => "web.player.companion.justSaid.noSubtitles",
            CompanionStates.Empty => "web.player.companion.state.nothingSoFar",
            _ => "web.player.companion.soFar.notStarted",
        });
    }

    private string ScopeText(RecapSection section) =>
        AppText.Get(Worded("web.player.companion.soFar.scopeEpisode", "web.player.companion.soFar.scopePart", "web.player.companion.soFar.scopeMovie"),
            "time", DetailFacts.Clock(section.UpToSeconds ?? _point!.Value));

    private string Worded(string episode, string part, string movie) =>
        _query?.Data?.IsMovie != true ? episode : _isSplitFilm ? part : movie;

    private CompanionLineRow Row(RecapEvent moment)
    {
        string text = moment.Text ?? "";
        if (moment.Line is not { } line)
        {
            return new CompanionLineRow(text, "", text, null);
        }
        string time = DetailFacts.Clock(line.StartSeconds);
        double start = line.StartSeconds;
        return new CompanionLineRow(text, time, AppText.Get("web.player.companion.soFar.seekAria", "time", time, "text", text),
            _player.CanSeek ? () => _replay(start, start) : null);
    }

    // Two pauses in one step share its request, so the answer is for both.
    private string? Step => _scope.AttemptId is { } attempt && _point is { } point ? $"{attempt}:so_far:{point / StepSeconds}" : null;

    private bool IsRefused(RecapSection? section)
    {
        string key = $"{Step}:{section?.Language}";
        return section is { IsNotStarted: true }
            && (_refused.Contains(key) || (_accepted.TryGetValue(key, out int readsBefore) && _query!.ReadAt > readsBefore));
    }

    private void Ask()
    {
        if (!_isOnScreen || Step is not { } step || _query?.Data?.SoFar is not { } section)
        {
            return;
        }
        string key = $"{step}:{section.Language}";
        if (section.IsNotStarted && _scope.Claim(key))
        {
            _ = AskAsync(step, key, _point!.Value);
        }
        else if (section is { IsReady: true, Translation: { State: CompanionStates.NotStarted } translation }
            && _scope.Claim($"{step}:translation:{translation.Language}"))
        {
            _ = TranslateAsync(step, _point!.Value);
        }
    }

    private async Task AskAsync(string step, string key, int point)
    {
        if (await _scope.RequestRecapAsync(RecapKinds.SoFar, point) is not { } isAccepted)
        {
            return;
        }
        if (isAccepted)
        {
            int readsBefore = _scope.Reads;
            await ReadAgainAsync(step);
            _accepted[key] = readsBefore;
        }
        else
        {
            _refused.Add(key);
        }
        Update();
    }

    // A refusal is final, and the events show as written.
    private async Task TranslateAsync(string step, int point)
    {
        if (await _scope.RequestRecapAsync(RecapKinds.SoFar, point) == true)
        {
            await ReadAgainAsync(step);
        }
    }

    // The answer for an earlier step belongs to that pause.
    private async Task ReadAgainAsync(string step)
    {
        if (step == Step && _query is { } query)
        {
            await query.RefreshAsync();
        }
    }
}
