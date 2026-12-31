using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Granary.Core.Overlays;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Cards;

namespace Granary.Core.ViewModels.Settings;

/// <summary>
/// The poster beside the badge settings, as the web's PosterCardPreview.tsx: a made-up title, never one of the viewer's own,
/// whose card draws the badges as they are set. A film, a series and a requested title take turns, as badges such as Network
/// or Request Status show on one of them only.
/// </summary>
public sealed partial class BadgePreviewViewModel : ObservableObject, IDisposable
{
    private const string RequestStatus = "request_status";
    private const string SampleHdr = "DV HDR10";
    private const int SamplePercent = 43;

    // The web's samples (lib/overlays/sample-data.ts) and their colours (from-sky-700 via-indigo-800, from-amber-600
    // via-rose-800, from-emerald-700 via-teal-900, each to-slate-950) as the blur a card shows without a picture.
    private const string FilmColors = "E+UFFQRveE+HZ4iIiHeIeKDACgVT";
    private const string SeriesColors = "UtkGLQZ/eG+IeIiIiHeIeI+f+PRB";
    private const string RequestedColors = "DYcFBQZveF+HaIeIiHeIeKDACgd3";

    private readonly CardOverlaySettings _overlays;
    private readonly (SettingsChoice Choice, Func<MediaCard> Card)[] _samples;

    public BadgePreviewViewModel(CardOverlaySettings overlays)
    {
        _overlays = overlays;
        _samples =
        [
            (Sample(0, () => AppText.Get("web.common.overlays.previewVariant.movie")), Film),
            (Sample(1, () => AppText.Get("web.common.overlays.previewVariant.show")), Series),
            (Sample(2, () => AppText.Get("web.common.overlays.previewVariant.requested")), Requested),
        ];
        Card = Film();
        _samples[0].Choice.IsSelected = true;
        ShowSamples();
        _overlays.PropertyChanged += OnOverlaysChanged;
    }

    /// <summary>Movie, Show, and Requested where the server knows that badge.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<SettingsChoice> Samples { get; private set; } = [];

    [ObservableProperty]
    public partial MediaCard Card { get; private set; }

    public void Dispose() => _overlays.PropertyChanged -= OnOverlaysChanged;

    private SettingsChoice Sample(int index, Func<string> label) => new(label, () =>
    {
        Pick(index);
        return Task.CompletedTask;
    });

    private void Pick(int picked)
    {
        for (int i = 0; i < _samples.Length; i++)
        {
            _samples[i].Choice.IsSelected = i == picked;
        }
        Card = _samples[picked].Card();
    }

    private void OnOverlaysChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(CardOverlaySettings.SupportsStyles) or nameof(CardOverlaySettings.Prefs))
        {
            ShowSamples();
        }
    }

    private void ShowSamples()
    {
        int count = OverlayRegistry.Find(RequestStatus) is { } def && _overlays.IsOffered(def) ? _samples.Length : _samples.Length - 1;
        if (count == Samples.Count)
        {
            return;
        }
        Samples = [.. _samples.Take(count).Select(sample => sample.Choice)];
        if (!Samples.Any(choice => choice.IsSelected))
        {
            Pick(0);
        }
    }

    // A watched film.
    private static MediaCard Film() => new("preview:movie", Api.Catalog.CatalogItemTypes.Movie, AppText.Get("web.settings.interface.preview.movieTitle"))
    {
        Subtitle = AppText.Get("web.settings.interface.preview.movieMeta"),
        PlainSubtitle = true,
        ImageThumbhash = FilmColors,
        ShowsWatchedMark = true,
        IsWatched = true,
        Overlay = SampleFile with
        {
            Resolution = "2160p",
            Hdr = SampleHdr,
            ReleaseType = "REMUX",
            Edition = "Extended",
            Runtime = 148,
            Studio = "A24",
        },
    };

    // A series with three episodes left.
    private static MediaCard Series() => new("preview:series", Api.Catalog.CatalogItemTypes.Series, AppText.Get("web.settings.interface.preview.showTitle"))
    {
        Subtitle = AppText.Get("web.settings.interface.preview.showMeta"),
        PlainSubtitle = true,
        ImageThumbhash = SeriesColors,
        ShowsWatchedMark = true,
        EpisodesLeft = 3,
        Overlay = SampleFile with
        {
            Resolution = "1080p",
            Hdr = "HDR10",
            Runtime = 55,
            Network = "HBO",
            ShowStatus = "returning",
            AvailabilityHave = 2,
            AvailabilityTotal = 3,
        },
    };

    // A watchlist title the library does not have yet: TMDB's data only.
    private static MediaCard Requested() => new("preview:requested", Api.Catalog.CatalogItemTypes.Movie, AppText.Get("web.settings.interface.preview.requestedTitle"))
    {
        Subtitle = AppText.Get("web.settings.interface.preview.requestedMeta"),
        PlainSubtitle = true,
        ImageThumbhash = RequestedColors,
        Overlay = new OverlayData
        {
            RatingTmdb = 8.1,
            ContentRating = "PG-13",
            Year = 2026,
            RequestStatus = AppText.Get("web.common.overlays.sampleDownloading", ("percent", SamplePercent)),
            RequestStatusIcon = "download",
        },
    };

    private static OverlayData SampleFile { get; } = new()
    {
        Audio = "Atmos",
        AudioChannels = "7.1",
        VideoCodec = "H.265",
        Container = "MKV",
        AspectRatio = "2.39:1",
        MultiAudio = true,
        MultiSub = true,
        RatingImdb = 8.7,
        RatingTmdb = 8.5,
        RatingRtCritic = 96,
        RatingRtAudience = 92,
        ContentRating = "PG-13",
        AdvisoryAge = 13,
        Year = 2024,
        OriginalLanguage = "EN",
    };
}
