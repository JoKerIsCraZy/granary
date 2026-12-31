using System.Text.Json;
using System.Text.Json.Serialization;
using Granary.Core.Api.Accounts;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Discovery;
using Granary.Core.Api.Events;
using Granary.Core.Api.Images;
using Granary.Core.Api.Notifications;
using Granary.Core.Api.Profiles;
using Granary.Core.Api.Requests;
using Granary.Core.Api.Settings;
using Granary.Core.Api.Theme;

namespace Granary.Core.Api;

/// <summary>
/// Source-generated serializer settings for the Silo v2 wire format: snake_case members, optional
/// members omitted instead of sent as null, unknown members ignored on read.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    PropertyNameCaseInsensitive = false)]
[JsonSerializable(typeof(ApiProblem))]
[JsonSerializable(typeof(EventsTicket))]
[JsonSerializable(typeof(EffectiveSettings))]
[JsonSerializable(typeof(OverlayConfig))]
[JsonSerializable(typeof(SettingsContractCapabilities))]
[JsonSerializable(typeof(SettingValueRequest))]
[JsonSerializable(typeof(SystemInfo))]
[JsonSerializable(typeof(ServerIdentity))]
[JsonSerializable(typeof(ServerConnections))]
[JsonSerializable(typeof(SetupStatus))]
[JsonSerializable(typeof(Branding))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(TokenPair))]
[JsonSerializable(typeof(Account))]
[JsonSerializable(typeof(RefreshRequest))]
[JsonSerializable(typeof(RefreshedTokens))]
[JsonSerializable(typeof(AuthProviderCollection))]
[JsonSerializable(typeof(OAuthCapabilities))]
[JsonSerializable(typeof(CompleteOAuthLoginRequest))]
[JsonSerializable(typeof(DeviceLoginCapability))]
[JsonSerializable(typeof(StartDeviceLoginRequest))]
[JsonSerializable(typeof(DeviceLoginStart))]
[JsonSerializable(typeof(DeviceCodeRequest))]
[JsonSerializable(typeof(DeviceLoginPoll))]
[JsonSerializable(typeof(DeviceLoginCancel))]
[JsonSerializable(typeof(ProfileCollection))]
[JsonSerializable(typeof(ProfilePinCheck))]
[JsonSerializable(typeof(ProfileVerification))]
[JsonSerializable(typeof(ChangePasswordRequest))]
[JsonSerializable(typeof(AccountPasswordCapability))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(SectionCollection))]
[JsonSerializable(typeof(Section))]
[JsonSerializable(typeof(CatalogItem))]
[JsonSerializable(typeof(CatalogItemUserState))]
[JsonSerializable(typeof(CatalogItemOverlay))]
[JsonSerializable(typeof(CatalogItemCollection))]
[JsonSerializable(typeof(PageInfo))]
[JsonSerializable(typeof(HomeDismissalRequest))]
[JsonSerializable(typeof(HistoryRemoval))]
[JsonSerializable(typeof(LibraryCollection))]
[JsonSerializable(typeof(Library))]
[JsonSerializable(typeof(CatalogBrowseCollection))]
[JsonSerializable(typeof(CatalogEffectiveSort))]
[JsonSerializable(typeof(CatalogLetters))]
[JsonSerializable(typeof(JsonElement))]
[JsonSerializable(typeof(CatalogFilters))]
[JsonSerializable(typeof(CatalogTechnicalFilters))]
[JsonSerializable(typeof(CatalogItemDetail))]
[JsonSerializable(typeof(CatalogRating))]
[JsonSerializable(typeof(RatingsCapability))]
[JsonSerializable(typeof(UnavailableEpisodesCapability))]
[JsonSerializable(typeof(SeasonRequestState))]
[JsonSerializable(typeof(RatingSet))]
[JsonSerializable(typeof(CastCredit))]
[JsonSerializable(typeof(CrewCredit))]
[JsonSerializable(typeof(WatchRollup))]
[JsonSerializable(typeof(FileVersion))]
[JsonSerializable(typeof(ItemVideo))]
[JsonSerializable(typeof(ItemExtra))]
[JsonSerializable(typeof(SeasonCollection))]
[JsonSerializable(typeof(Season))]
[JsonSerializable(typeof(EpisodeCollection))]
[JsonSerializable(typeof(Episode))]
[JsonSerializable(typeof(SpannedEpisode))]
[JsonSerializable(typeof(EpisodeFile))]
[JsonSerializable(typeof(CatalogSearchCapabilities))]
[JsonSerializable(typeof(PersonCollection))]
[JsonSerializable(typeof(RecommendationRowCollection))]
[JsonSerializable(typeof(RecommendationRow))]
[JsonSerializable(typeof(TasteProfile))]
[JsonSerializable(typeof(CalendarWeek))]
[JsonSerializable(typeof(NotificationPage))]
[JsonSerializable(typeof(NotificationUnreadCount))]
[JsonSerializable(typeof(NotificationCapabilities))]
[JsonSerializable(typeof(NotificationPreferences))]
[JsonSerializable(typeof(NotifiedSeriesPage))]
[JsonSerializable(typeof(NotificationPreferencesChange))]
[JsonSerializable(typeof(NotificationReadAll))]
[JsonSerializable(typeof(RequestFeatureStatus))]
[JsonSerializable(typeof(MediaRequestPage))]
[JsonSerializable(typeof(MediaRequest))]
[JsonSerializable(typeof(RequestCancel))]
[JsonSerializable(typeof(DiscoverSectionCollection))]
[JsonSerializable(typeof(RequestMediaDetail))]
[JsonSerializable(typeof(MediaRequestCreate))]
[JsonSerializable(typeof(WatchlistTitleEntry))]
[JsonSerializable(typeof(DiscoverSection))]
[JsonSerializable(typeof(DiscoverBrandCollection))]
[JsonSerializable(typeof(DiscoverBrowsePage))]
[JsonSerializable(typeof(RequestMediaPage))]
[JsonSerializable(typeof(WatchlistTitleCollection))]
[JsonSerializable(typeof(ServerBranding))]
[JsonSerializable(typeof(Person))]
[JsonSerializable(typeof(PersonRefresh))]
[JsonSerializable(typeof(ImageCapabilities))]
[JsonSerializable(typeof(ImageSizeWidths))]
public sealed partial class SiloJsonContext : JsonSerializerContext;
