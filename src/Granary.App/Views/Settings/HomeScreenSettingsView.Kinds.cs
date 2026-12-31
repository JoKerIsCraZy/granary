using Granary.App.Controls;
using Granary.Core.Api.Home;
using Granary.Core.Texts;
using Granary.Core.ViewModels.Settings;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Granary.App.Views.Settings;

public sealed partial class HomeScreenSettingsView
{
    // Display groups and ordering in Silo's lib/homeRows/catalog.ts. Only the server's returned recipes may be added.
    private static readonly (string Type, string Group, string Suffix)[] Kinds =
    [
        ("continue_watching", "keep", "continueWatching"),
        ("next_up", "keep", "nextUp"),
        ("next_in_series", "keep", "nextInSeries"),
        ("watchlist", "keep", "watchlist"),
        ("favorites", "keep", "favorites"),
        ("requested_by_you", "keep", "requestedByYou"),
        ("recently_added", "new", "recentlyAdded"),
        ("recently_released", "new", "recentlyReleased"),
        ("new_to_library", "new", "newToLibrary"),
        ("returning_shows", "new", "returningShows"),
        ("recently_requested", "new", "recentlyRequested"),
        ("trending_on_server", "popular", "trendingOnServer"),
        ("most_watched", "popular", "mostWatched"),
        ("trending_discover", "popular", "trendingDiscover"),
        ("profile_activity_feed", "popular", "profileActivityFeed"),
        ("recommended_for_you", "picked", "recommendedForYou"),
        ("because_you_watched", "picked", "becauseYouWatched"),
        ("similar_users_liked", "picked", "similarUsersLiked"),
        ("taste_match", "picked", "tasteMatch"),
        ("mood_collection", "moods", "moodCollection"),
        ("seasonal_themed", "moods", "seasonalThemed"),
        ("editorial_spotlight", "moods", "editorialSpotlight"),
        ("format_showcase", "moods", "formatShowcase"),
        ("hidden_gems", "moods", "hiddenGems"),
        ("critically_acclaimed", "moods", "criticallyAcclaimed"),
        ("forgotten_favorites", "moods", "forgottenFavorites"),
        ("genre_roulette", "moods", "genreRoulette"),
        ("random", "moods", "random"),
        ("short_watches", "moods", "shortWatches"),
        ("anniversaries", "moods", "anniversaries"),
        ("award_winners", "moods", "awardWinners"),
        ("collection", "collections", "collection"),
        ("tv_on_now", "new", "tvOnNow"),
        ("collection_posters", "collections", "collectionPosters"),
        ("custom_filter", "collections", "customFilter"),
        ("genre", "collections", "genre"),
        ("admin_curated_list", "collections", "adminCuratedList"),
    ];

    private static string Group(string type) => Kinds.FirstOrDefault(k => k.Type == type).Group ?? "collections";

    private static string Kind(string type, bool sentence = false)
    {
        if (type == "tv_on_now")
        {
            return AppText.Get(sentence ? "granary.home.kindSentences.tvOnNow" : "granary.home.kinds.tvOnNow");
        }
        var suffix = Kinds.FirstOrDefault(k => k.Type == type).Suffix ?? "unknown";
        return Rows((sentence ? "kindSentences." : "kinds.") + suffix);
    }

    private static Border Tile(string type)
    {
        var glyph = type switch
        {
            "favorites" => "\uEB52", "watchlist" => "\uE8A4", "tv_on_now" => "\uE7F4",
            "recently_added" => "\uE710", "random" => "\uE8B1", "custom_filter" => "\uE71C",
            _ => Group(type) switch
            {
                "keep" => "\uE768", "new" => "\uE823", "popular" => "\uE9D2",
                "picked" => "\uE734", "moods" => "\uE899", _ => "\uE8B7",
            },
        };
        return new Border
        {
            Width = 36, Height = 36, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Center,
            Background = BrushFor("SiloSurfaceRaisedBrush"), Child = Icon(glyph, 16),
        };
    }
}
