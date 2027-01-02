using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Granary.Core.Api;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Requests;
using Granary.Core.Auth;
using Granary.Core.Texts;
using Microsoft.Extensions.Logging;

namespace Granary.Core.ViewModels.Detail;

/// <summary>What a season's missing episodes offer.</summary>
public enum SeasonRequestKind
{
    None,

    /// <summary>Their season can be asked for: requests name whole seasons.</summary>
    Requestable,

    /// <summary>A request of the viewer's own covers it, or one the server does not say whose it is.</summary>
    Requested,

    /// <summary>Someone else's request covers it: the viewer can hear when it lands.</summary>
    Followable,
}

/// <summary>
/// The chip on a season's missing episodes: Request, Requested, or Notify me for someone else's request, as the web's
/// <c>MissingRequestChip</c>. Every missing card of the season shows this one.
/// </summary>
public sealed partial class SeasonRequest : ObservableObject
{
    private readonly SeriesRequests _series;

    internal SeasonRequest(SeriesRequests series, string seasonId)
    {
        _series = series;
        SeasonId = seasonId;
    }

    /// <summary>Asking for the season, or for its news, did not work; with the words that say so.</summary>
    internal event EventHandler<string>? Failed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label), nameof(Hint))]
    [NotifyCanExecuteChangedFor(nameof(ActCommand))]
    public partial SeasonRequestKind Kind { get; private set; }

    /// <summary>The viewer's press is on its way.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label))]
    [NotifyCanExecuteChangedFor(nameof(ActCommand))]
    public partial bool IsPending { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Label), nameof(Hint))]
    public partial bool IsFollowing { get; private set; }

    /// <summary>"Request", "Requesting…", "Requested", "Notify me" or "Notifying"; empty for none.</summary>
    public string Label => Kind switch
    {
        SeasonRequestKind.Requestable => AppText.Get(IsPending ? "web.detail.missing.requesting" : "web.detail.missing.request"),
        SeasonRequestKind.Requested => AppText.Get("web.detail.missing.requested"),
        SeasonRequestKind.Followable => AppText.Get(IsFollowing ? "web.detail.missing.notifying" : "web.detail.missing.notifyMe"),
        _ => "",
    };

    /// <summary>What a press does: "Requests Season 2 for its missing episodes"; empty where there is nothing to press.</summary>
    public string Hint => Kind switch
    {
        SeasonRequestKind.Requestable => AppText.Get("web.detail.missing.requestHint", ("season", SeasonName)),
        SeasonRequestKind.Followable => AppText.Get(IsFollowing ? "web.detail.missing.stopNotifyHint" : "web.detail.missing.notifyHint", ("season", SeasonName)),
        _ => "",
    };

    internal string SeasonId { get; }

    /// <summary>The number the page shows the season under.</summary>
    internal int SeasonNumber { get; set; }

    /// <summary>The season is on screen: it is read again after a request; one that is not is read once it shows again.</summary>
    internal bool IsShown { get; set; }

    /// <summary>The server's last answer.</summary>
    internal SeasonRequestState? Answer { get; set; }

    /// <summary>The answer is from before a change, or the last read failed: nothing is offered until the next one answers.</summary>
    internal bool IsHeld { get; set; }

    /// <summary>A Notify me that failed keeps its chip as it was until a read answers.</summary>
    internal bool KeepsFollow { get; set; }

    /// <summary>Counts the reads: only the last one's answer counts.</summary>
    internal int Reads { get; set; }

    /// <summary>The read of the season's state on its way, for tests.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    private string SeasonName => AppText.Get("web.detail.seasons.numbered", ("season", SeasonNumber));

    /// <summary>Asks the server what the season offers, as each time it comes on screen: an administrator can change it any time.</summary>
    internal Task ReadAsync() => Reading = _series.ReadAsync(this);

    internal void Show(SeasonRequestKind kind, bool isPending = false, bool isFollowing = false)
    {
        IsFollowing = isFollowing;
        // Pending begins before the kind changes and ends after it: the button never takes a press in between.
        IsPending |= isPending;
        Kind = kind;
        IsPending = isPending;
    }

    internal void Fail(string message) => Failed?.Invoke(this, message);

    /// <summary>The chip's press: asks for the season, or turns the news of someone else's request on or off.</summary>
    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task ActAsync() => Kind == SeasonRequestKind.Requestable ? _series.RequestAsync(this) : _series.FollowAsync(this);

    private bool CanAct() => Kind is SeasonRequestKind.Requestable or SeasonRequestKind.Followable && !IsPending;
}

/// <summary>
/// The seasons of one series and what can be requested for them, as the web's <c>useSeasonRequest</c>: while a request of the
/// series is on its way its other seasons offer nothing, and whatever became of it, every season is asked about again before
/// it offers anything. A request is never sent twice by itself.
/// </summary>
/// <remarks>Used on the page's thread.</remarks>
internal sealed class SeriesRequests(Uri server, string? profileId, CatalogApi catalog, RequestsApi requests, ISessionManager session, ILogger logger)
{
    private readonly Dictionary<string, SeasonRequest> _seasons = new(StringComparer.Ordinal);

    // The offers the server refused, by season and body: one it changes since is another.
    private readonly HashSet<string> _refused = new(StringComparer.Ordinal);

    // The season whose request is on its way, until the seasons are read again, and whether the server took it.
    private SeasonRequest? _requesting;
    private bool _requested;
    private bool _changesFollow;

    public SeasonRequest Season(string seasonId, int seasonNumber)
    {
        if (!_seasons.TryGetValue(seasonId, out var season))
        {
            _seasons[seasonId] = season = new SeasonRequest(this, seasonId);
        }
        season.SeasonNumber = seasonNumber;
        return season;
    }

    public async Task ReadAsync(SeasonRequest season)
    {
        int read = ++season.Reads;
        SeasonRequestState? answer = null;
        try
        {
            answer = await catalog.GetSeasonRequestStateAsync(server, season.SeasonId);
        }
        // ArgumentException: a season id the client refuses to put in a path.
        catch (Exception ex) when (ex is ArgumentException || ApiFailureText.IsRequestFailure(ex))
        {
            logger.LogWarning("Reading what can be requested for season {SeasonId} failed: {Failure}", season.SeasonId, ApiFailureText.Describe(ex));
        }
        if (read != season.Reads)
        {
            return;
        }
        season.IsHeld = answer is null;
        if (answer is not null)
        {
            season.Answer = answer;
            season.KeepsFollow = false;
        }
        Show(season);
    }

    public async Task RequestAsync(SeasonRequest season)
    {
        if (_requesting is not null || season.Answer?.Request is not { } offer || !Acts)
        {
            return;
        }
        _requesting = season;
        _requested = false;
        ShowAll();
        try
        {
            await requests.CreateOfferedAsync(server, offer);
            _requested = true;
        }
        // Whatever went wrong, the button's press must not fail.
        catch (Exception ex)
        {
            if (IsRefusal(ex))
            {
                _refused.Add(OfferKey(season, offer));
            }
            Log(ex, season, "Requesting");
            season.Fail(AppText.Get("requests.error.create"));
        }
        await ReadAgainAsync();
        _requesting = null;
        ShowAll();
    }

    public async Task FollowAsync(SeasonRequest season)
    {
        if (_changesFollow || season.Answer is not { TmdbId: { } tmdbId } answer || !Acts)
        {
            return;
        }
        _changesFollow = true;
        ShowAll();
        try
        {
            await requests.SetFollowAsync(server, "series", tmdbId, follow: !answer.Following, season.SeasonId);
        }
        catch (Exception ex)
        {
            foreach (var one in _seasons.Values)
            {
                one.KeepsFollow = true;
            }
            Log(ex, season, "Following the request of");
            season.Fail(AppText.Get("requests.error.follow"));
        }
        await ReadAgainAsync();
        _changesFollow = false;
        ShowAll();
    }

    private bool Acts => SeriesAirings.Acts(session, server.AbsoluteUri, profileId);

    // No answer from before now counts any more. The seasons on screen are read at once, the others once they show.
    public async Task ReadAgainAsync()
    {
        foreach (var season in _seasons.Values)
        {
            season.IsHeld = true;
            season.Reads++;
        }
        ShowAll();
        await Task.WhenAll([.. _seasons.Values.Where(s => s.IsShown).Select(s => s.ReadAsync())]);
    }

    private void ShowAll()
    {
        foreach (var season in _seasons.Values)
        {
            Show(season);
        }
    }

    private void Show(SeasonRequest season)
    {
        if (_requesting is { } asked)
        {
            season.Show(!ReferenceEquals(asked, season) ? SeasonRequestKind.None
                : _requested ? SeasonRequestKind.Requested : SeasonRequestKind.Requestable, isPending: ReferenceEquals(asked, season) && !_requested);
            return;
        }
        // An answer that does not say whose request it is reads plain Requested.
        bool followable = season.Answer is { State: "requested", RequestedByViewer: false, TmdbId: > 0 };
        bool keeps = followable && (_changesFollow || season.KeepsFollow);
        // An answer about another number is about a season renumbered since the page read it.
        if (season.Answer is not { } answer || (season.IsHeld && !keeps) || answer.SeasonNumber != season.SeasonNumber)
        {
            season.Show(SeasonRequestKind.None);
            return;
        }
        if (followable)
        {
            season.Show(SeasonRequestKind.Followable, _changesFollow, answer.Following);
            return;
        }
        season.Show(answer switch
        {
            { State: "requested" } => SeasonRequestKind.Requested,
            { State: "requestable", Request: { } offer } when !_refused.Contains(OfferKey(season, offer)) => SeasonRequestKind.Requestable,
            _ => SeasonRequestKind.None,
        });
    }

    // A refusal another try does not change: not a conflict, a rule that can be lifted, a sign-in or a server too busy.
    private static bool IsRefusal(Exception ex) => ex is SiloApiException { Status: >= 400 and < 500 and not (401 or 403 or 408 or 409 or 429) };

    private static string OfferKey(SeasonRequest season, System.Text.Json.JsonElement offer) => $"{season.SeasonId} {offer.GetRawText()}";

    private void Log(Exception ex, SeasonRequest season, string action)
    {
        if (ApiFailureText.IsRequestFailure(ex))
        {
            logger.LogWarning("{Action} season {SeasonId} failed: {Failure}", action, season.SeasonId, ApiFailureText.Describe(ex));
        }
        else
        {
            logger.LogError(ex, "{Action} season {SeasonId} failed", action, season.SeasonId);
        }
    }
}

/// <summary>
/// What every series' seasons offer for their missing episodes. A series is known while a page shows it or a request of it is
/// on its way, so a page opened again meanwhile does not offer it twice. One for the whole app.
/// </summary>
public sealed class SeasonRequests(CatalogApi catalog, RequestsApi requests, ISessionManager session, ILogger<SeasonRequests> logger)
{
    private readonly Dictionary<(string Server, string? Profile, string Series), WeakReference<SeriesRequests>> _series = [];

    /// <summary>The season's chip, the same one for every page of the profile.</summary>
    internal SeasonRequest Of(Uri server, string? profileId, string seriesId, string seasonId, int seasonNumber)
    {
        foreach (var gone in _series.Where(entry => !entry.Value.TryGetTarget(out _)).Select(entry => entry.Key).ToList())
        {
            _series.Remove(gone);
        }
        var key = (server.AbsoluteUri, profileId, seriesId);
        if (!_series.TryGetValue(key, out var known) || !known.TryGetTarget(out var series))
        {
            series = new SeriesRequests(server, profileId, catalog, requests, session, logger);
            _series[key] = new WeakReference<SeriesRequests>(series);
        }
        return series.Season(seasonId, seasonNumber);
    }

    /// <summary>Seasons of the series were requested elsewhere: what its chips offer is asked about again.</summary>
    internal Task ReadAgainAsync(Uri server, string? profileId, string seriesId) =>
        _series.TryGetValue((server.AbsoluteUri, profileId, seriesId), out var known) && known.TryGetTarget(out var series)
            ? series.ReadAgainAsync() : Task.CompletedTask;
}
