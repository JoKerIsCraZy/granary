using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Api.Companion;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Detail;

namespace Granary.Core.ViewModels.Player.Companion;

/// <summary>"Just said": the last lines said before the place the panel opened at (the web's <c>JustSaidTab.tsx</c>). No AI is involved.</summary>
public sealed partial class JustSaidViewModel : ObservableObject
{
    // A replay starts this long before the line, so its first words are heard whole.
    private const double ReplayLeadSeconds = 1;

    private readonly CompanionScope _scope;
    private readonly ICompanionPlayer _player;
    private readonly Action<double, double> _replay;
    private CompanionQuery<DialogueLines>? _query;
    private int _at;
    private string? _language;

    internal JustSaidViewModel(CompanionScope scope, ICompanionPlayer player, Action<double, double> replay)
    {
        _scope = scope;
        _player = player;
        _replay = replay;
    }

    [ObservableProperty]
    public partial string Scope { get; private set; } = "";

    [ObservableProperty]
    public partial CompanionNotice? Notice { get; private set; }

    [ObservableProperty]
    public partial IReadOnlyList<CompanionLineRow> Lines { get; private set; } = [];

    [ObservableProperty]
    public partial string Footer { get; private set; } = "";

    /// <summary>Shows the lines before <paramref name="at"/>, in the language of the subtitles on screen or, for null, the profile's.</summary>
    internal void Show(int at, string? language)
    {
        if (_query is null || at != _at || language != _language)
        {
            _query?.Stop();
            _at = at;
            _language = language;
            _query = _scope.Lines(at, language, Update);
            _ = _query.RefreshAsync();
        }
        else if (_query.HasFailed || _query.Data is null or { State: CompanionStates.Preparing })
        {
            _ = _query.RefreshAsync();
        }
        Update();
    }

    internal void Hide() => _query?.Stop();

    /// <summary>The viewer's access changed: the lines go, and on screen they are read again.</summary>
    internal void Reset(bool isOnScreen)
    {
        _query?.Clear();
        if (isOnScreen)
        {
            _ = _query?.RefreshAsync();
        }
        Update();
    }

    internal void Update()
    {
        if (_query is not { } query)
        {
            return;
        }
        var answer = query.Data;
        string time = DetailFacts.Clock(_at);
        Scope = answer is { Fallback: true, Language: { Length: > 0 } language }
            ? AppText.Get("web.player.companion.justSaid.scopeFallback", "time", time, "language", TrackText.LanguageName(language))
            : AppText.Get("web.player.companion.justSaid.scope", "time", time);
        Notice = NoticeOf(query, answer);
        Lines = CompanionRowList.Keep(Lines, Notice is null ? [.. answer!.Lines!.Select(Row)] : []);
        Footer = Lines.Count == 0 ? ""
            : AppText.Get(_player.CanSeek ? "web.player.companion.justSaid.hint" : "web.player.companion.justSaid.guestNote");
    }

    private static CompanionNotice? NoticeOf(CompanionQuery<DialogueLines> query, DialogueLines? answer)
    {
        if (query.HasFailed || answer?.State == CompanionStates.Failed)
        {
            return CompanionNotice.Of("web.player.companion.justSaid.failed");
        }
        return answer switch
        {
            null or { State: CompanionStates.Preparing } => CompanionNotice.Busy("web.player.companion.justSaid.preparing"),
            { State: CompanionStates.NoSubtitles } => CompanionNotice.Of("web.player.companion.justSaid.noSubtitles"),
            { Lines: null or { Count: 0 } } => CompanionNotice.Of("web.player.companion.justSaid.empty"),
            _ => null,
        };
    }

    private CompanionLineRow Row(DialogueLine line)
    {
        string text = line.Text ?? "";
        string time = DetailFacts.Clock(line.StartSeconds);
        double start = line.StartSeconds;
        return new CompanionLineRow(text, time, AppText.Get("web.player.companion.justSaid.replayAria", "time", time, "line", text),
            _player.CanSeek ? () => _replay(Math.Max(0, start - ReplayLeadSeconds), start) : null);
    }
}
