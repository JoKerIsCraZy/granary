using Granary.Core.Auth;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Images;
using Granary.Core.Servers;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Cards;
using Microsoft.Extensions.Logging;

namespace Granary.Core.Playback;

/// <summary>What the player offers after an episode: the next one, and the profile's other titles in progress.</summary>
public interface IUpNextSource
{
    /// <summary>
    /// The episode after <paramref name="current"/>; null at the end of the series or when the server cannot say. Its still
    /// comes at <paramref name="images"/>' widths, null for the server's own.
    /// </summary>
    Task<NextEpisode?> NextEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken);

    /// <summary>
    /// The episode before <paramref name="current"/>; null at the start of the series or when the server cannot say. Asked
    /// with the next episode's <paramref name="images"/>, it shares that read of the season.
    /// </summary>
    Task<NextEpisode?> PreviousEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken);

    /// <summary>The profile's Continue Watching cards ("On Deck"), without those of <paramref name="exceptSeriesId"/>.</summary>
    Task<IReadOnlyList<MediaCard>> OnDeckAsync(string? exceptSeriesId, CancellationToken cancellationToken);
}

/// <summary>
/// What the server's lists say of the episode beside the playing one. <paramref name="Answered"/> is false when the server
/// could not be asked: no episode then says nothing about the series, where an answered "none" is its end or its start for
/// this profile.
/// </summary>
public readonly record struct EpisodeAnswer(NextEpisode? Episode, bool Answered);

/// <summary>
/// Reads the next episode as Android and Apple resolve it (docs/api-contract.md, 10.7): the current season's episodes,
/// and when it has none later, those of the lowest later season that is not specials. On Deck is the Home row
/// Continue Watching, as both apps take it.
/// </summary>
public sealed class UpNextSource(CatalogApi catalog, ISessionManager session, ImageParameterCache images, ILogger<UpNextSource> logger)
    : IUpNextSource
{
    // The season's episodes while a read of them is on its way: the next and the previous episode are asked for
    // together, and need the same list. It is taken when asked, before the server's image sizes are read, so the two
    // share it whatever thread each goes on on.
    private readonly Lock _gate = new();
    private (string Key, Task<SeasonRead> Read, CancellationToken Owner)? _seasonRead;
    public async Task<NextEpisode?> NextEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken) =>
        (await FindNextAsync(current, images, cancellationToken).ConfigureAwait(false)).Episode;

    public async Task<NextEpisode?> PreviousEpisodeAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken) =>
        (await FindPreviousAsync(current, images, cancellationToken).ConfigureAwait(false)).Episode;

    /// <summary>As <see cref="NextEpisodeAsync"/>, saying also whether the server answered.</summary>
    public async Task<EpisodeAnswer> FindNextAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (session.ActiveServer is not { } entry)
        {
            return default;
        }
        var server = entry.BaseUri;
        try
        {
            var (season, parameters) = await ReadSeasonAsync(entry, current, images, cancellationToken).ConfigureAwait(false);
            var next = NextEpisode.After(season.Items, current.SeasonNumber, current.EpisodeNumber);
            if (next is null)
            {
                var seasons = await catalog.ListSeasonsAsync(server, current.SeriesId, cancellationToken: cancellationToken).ConfigureAwait(false);
                if (seasons.Items.Where(s => s.IsSpecials != true && s.SeasonNumber > current.SeasonNumber).MinBy(s => s.SeasonNumber)
                    is { } later)
                {
                    var episodes = await catalog.ListEpisodesAsync(server, current.SeriesId, later.SeasonNumber, images: parameters,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                    next = NextEpisode.After(episodes.Items, current.SeasonNumber, current.EpisodeNumber);
                }
            }
            return new EpisodeAnswer(next is null ? null : NextEpisode.Of(next, server), Answered: true);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            logger.LogInformation("The next episode could not be read: {Failure}", ApiFailureText.Describe(ex));
            return default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nobody waits for this read: the player goes on without a next episode.
            logger.LogError(ex, "Reading the next episode failed unexpectedly");
            return default;
        }
    }

    /// <summary>
    /// As <see cref="PreviousEpisodeAsync"/>, saying also whether the server answered. The web player's previous-episode
    /// button: the one before in the current season, none before its first.
    /// </summary>
    public async Task<EpisodeAnswer> FindPreviousAsync(PlayingEpisode current, ImageSizes? images, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (session.ActiveServer is not { } entry)
        {
            return default;
        }
        var server = entry.BaseUri;
        try
        {
            var (season, _) = await ReadSeasonAsync(entry, current, images, cancellationToken).ConfigureAwait(false);
            var previous = NextEpisode.Before(season.Items, current.SeasonNumber, current.EpisodeNumber);
            return new EpisodeAnswer(previous is null ? null : NextEpisode.Of(previous, server), Answered: true);
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            logger.LogInformation("The previous episode could not be read: {Failure}", ApiFailureText.Describe(ex));
            return default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reading the previous episode failed unexpectedly");
            return default;
        }
    }

    // Sizes asked for are the server's parameters for them; without any, nothing is asked and the server's own sizes come.
    private async Task<ImageParameters> ParametersAsync(ServerEntry server, ImageSizes? sizes, CancellationToken cancellationToken) =>
        sizes is null ? ImageParameters.None : await images.GetAsync(server, sizes, cancellationToken).ConfigureAwait(false);

    private Task<SeasonRead> ReadSeasonAsync(ServerEntry server, PlayingEpisode current, ImageSizes? sizes, CancellationToken cancellationToken)
    {
        // The profile too: which episodes share a row is the profile's (a file it may not play folds nothing).
        string key = string.Join('|', server.BaseUri.AbsoluteUri, session.ProfileId, current.SeriesId,
            current.SeasonNumber.ToString(System.Globalization.CultureInfo.InvariantCulture), sizes?.ToString());
        TaskCompletionSource<SeasonRead> read;
        lock (_gate)
        {
            // Not one whose asker gave up: it ends with that asker's cancellation, not with the episodes.
            if (_seasonRead is { } pending && pending.Key == key && !pending.Read.IsCompleted && !pending.Owner.IsCancellationRequested)
            {
                return pending.Read;
            }
            read = new TaskCompletionSource<SeasonRead>(TaskCreationOptions.RunContinuationsAsynchronously);
            _seasonRead = (key, read.Task, cancellationToken);
        }
        // The read itself outside the lock: the sizes the server understands, then the episodes at those sizes.
        _ = FillAsync();
        return read.Task;

        async Task FillAsync()
        {
            try
            {
                var parameters = await ParametersAsync(server, sizes, cancellationToken).ConfigureAwait(false);
                var episodes = await catalog.ListEpisodesAsync(server.BaseUri, current.SeriesId, current.SeasonNumber, images: parameters,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                read.SetResult(new SeasonRead(episodes, parameters));
            }
            catch (OperationCanceledException ex)
            {
                read.SetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                read.SetException(ex);
            }
        }
    }

    // A season's episodes, and the image parameters they were read with, for a later season's read.
    private sealed record SeasonRead(EpisodeCollection Episodes, ImageParameters Parameters);

    public async Task<IReadOnlyList<MediaCard>> OnDeckAsync(string? exceptSeriesId, CancellationToken cancellationToken)
    {
        if (session.ActiveServer?.BaseUri is not { } server)
        {
            return [];
        }
        try
        {
            var sections = await catalog.ListHomeSectionsAsync(server, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (sections.Sections.FirstOrDefault(s => s.SectionType == SectionTypes.ContinueWatching) is not { } row)
            {
                return [];
            }
            if (row.Items.Count == 0 && row.TotalCount > 0)
            {
                row = await catalog.GetHomeSectionItemsAsync(server, row.Id, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            return
            [
                .. row.Items
                    .Where(item => HomeRowRules.Shows(row.SectionType, item) && (exceptSeriesId is null || (item.SeriesId != exceptSeriesId && item.ContentId != exceptSeriesId)))
                    // A click on an On Deck card plays it, so its lines are no links to its page or its series.
                    .Select(item => MediaCardFactory.ForSection(row, item, server) with { Links = CardLines.None, HeadingId = null }),
            ];
        }
        catch (Exception ex) when (ApiFailureText.IsRequestFailure(ex, cancellationToken))
        {
            logger.LogInformation("On Deck could not be read: {Failure}", ApiFailureText.Describe(ex));
            return [];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Reading On Deck failed unexpectedly");
            return [];
        }
    }
}
