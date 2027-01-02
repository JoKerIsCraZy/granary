using System.Runtime.Versioning;
using Granary.Core.Abstractions;
using Granary.Core.Api;
using Granary.Core.Api.Accounts;
using Granary.Core.Api.Admin;
using Granary.Core.Api.Auth;
using Granary.Core.Api.Catalog;
using Granary.Core.Api.Discovery;
using Granary.Core.Api.Downloads;
using Granary.Core.Api.Ebooks;
using Granary.Core.Api.Events;
using Granary.Core.Api.Home;
using Granary.Core.Api.Images;
using Granary.Core.Api.LiveTv;
using Granary.Core.Api.Notifications;
using Granary.Core.Api.Playback;
using Granary.Core.Settings;
using Granary.Core.ViewModels.Settings;
using Granary.Core.Api.Profiles;
using Granary.Core.Api.Requests;
using Granary.Core.Api.Settings;
using Granary.Core.Api.Subtitles;
using Granary.Core.Api.Theme;
using Granary.Core.Api.WatchParty;
using Granary.Core.Artwork;
using Granary.Core.Auth;
using Granary.Core.Auth.External;
using Granary.Core.Controller;
using Granary.Core.Downloads;
using Granary.Core.Http;
using Granary.Core.LiveTv;
using Granary.Core.LiveTv.Watch;
using Granary.Core.Overlays;
using Granary.Core.Playback;
using Granary.Core.Playback.Themes;
using Granary.Core.Realtime;
using Granary.Core.Remote;
using Granary.Core.Security;
using Granary.Core.Servers;
using Granary.Core.Theme;
using Granary.Core.Updates;
using Granary.Core.ViewModels;
using Granary.Core.ViewModels.Admin;
using Granary.Core.ViewModels.Cards;
using Granary.Core.ViewModels.Reader;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Granary.Core.WatchParty;

namespace Granary.Core;

public static class CoreServiceCollectionExtensions
{
    /// <summary>Registers the UI-independent services and view models.</summary>
    public static IServiceCollection AddGranaryCore(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);

        // The probe talks to servers the user has not signed in to: no credentials, no redirects.
        services.AddHttpClient<IServerProbe, ServerProbe>()
            .ConfigurePrimaryHttpMessageHandler(CreateSocketsHandler);

        // All Silo API calls. Credentials must never follow a redirect to another origin. The local route, when one
        // is verified, takes them after the credentials were decided by the saved address.
        services.AddTransient<ClientIdentityHandler>();
        services.AddTransient<AuthenticationHandler>();
        services.AddTransient<LocalRouteHandler>();
        services.AddHttpClient<SiloHttp>()
            .ConfigurePrimaryHttpMessageHandler(CreateApiHandler)
            .AddHttpMessageHandler<ClientIdentityHandler>()
            .AddHttpMessageHandler<AuthenticationHandler>()
            .AddHttpMessageHandler<LocalRouteHandler>();
        services.AddSingleton<LocalRoutes>();
        services.AddSingleton<ILocalNetwork, LocalNetwork>();
        services.AddSingleton<ILocalRouteProbe, LocalRouteProbe>();
        services.AddSingleton<LocalRouteMonitor>();
        // Servers advertised on this network (_silo._tcp): the app puts Windows' DNS-SD browser in first. A found
        // address is read on a client of its own, with nothing of this device's.
        services.TryAddTransient<ILanServiceBrowser, NoLanServiceBrowser>();
        services.AddHttpClient<ILanServerProbe, LanServerProbe>()
            .ConfigurePrimaryHttpMessageHandler(LanServerProbe.CreateHandler)
            .RemoveAllLoggers();
        services.AddTransient<LanServerDiscovery>();
        services.AddSingleton<LanAdvertWatch>();
        services.AddHttpClient(TokenRefresher.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(CreateSocketsHandler)
            .AddHttpMessageHandler<ClientIdentityHandler>();
        services.AddTransient<AuthApi>();
        services.AddTransient<DeviceLoginApi>();
        services.AddTransient<ProfilesApi>();
        services.AddTransient<SystemApi>();
        services.AddTransient<AccountApi>();
        services.AddTransient<DevicesApi>();
        services.AddTransient<CatalogApi>();
        services.AddTransient<VisibleLibraries>();
        services.AddTransient<WatchApi>();
        services.AddTransient<PlaybackApi>();
        services.AddTransient<PlaybackConnectionApi>();
        AddSpeedTest(services);
        services.AddTransient<TrackPreferencesApi>();
        services.AddTransient<SubtitlesApi>();
        // A lost AI job receipt still holds the request when the player opens again.
        services.AddSingleton<SubtitleAiApi>();
        services.AddSingleton<Granary.Core.Api.Companion.WatchCompanionApi>();
        services.AddTransient<SubtitleSyncApi>();
        services.AddTransient<MarkersApi>();
        services.AddTransient<AccountPermissions>();
        services.AddTransient<SettingsApi>();
        services.AddTransient<Api.Plugins.PluginsApi>();
        services.AddTransient<LibraryPageApi>();
        services.AddTransient<CollectionsApi>();
        services.AddTransient<BoxSetsApi>();
        services.AddTransient<ItemCollectionsApi>();
        services.AddTransient<Api.Issues.IssuesApi>();
        services.AddTransient<Api.Issues.IssueInboxApi>();
        services.AddTransient<AdminIssuesApi>();
        // Which libraries have box sets on, kept a few minutes across movie pages.
        services.AddSingleton<ViewModels.Detail.BoxSetLibraries>();
        services.AddTransient<RecommendationsApi>();
        services.AddTransient<CalendarApi>();
        services.AddTransient<EbookApi>();
        services.AddTransient<NotificationsApi>();
        services.AddTransient<RequestsApi>();
        services.AddTransient<BrandingApi>();
        services.AddTransient<AdminApi>();
        services.AddTransient<AdminInsightsApi>();
        services.AddTransient<InsightReportsApi>();
        services.AddTransient<AdminUsersApi>();
        services.AddTransient<AdminInvitationsApi>();
        services.AddTransient<AdminInviteCodesApi>();
        services.AddTransient<AdminRequestsApi>();
        services.AddSingleton<ServerAccent>();
        services.AddSingleton<CardOverlaySettings>();
        services.AddSingleton<UnstartedCountSetting>();
        services.AddSingleton<CardPresentationSettings>();
        services.AddSingleton<EpisodeSpoilerSettings>();
        services.AddSingleton<TitlePageSettings>();
        // The profile's app language, read with every profile and kept on this PC for the next start (docs/architecture.md, "Texts").
        services.AddSingleton(sp => new Texts.AppLanguageFile(Texts.AppLanguageFile.DefaultPath, sp.GetRequiredService<ILogger<Texts.AppLanguageFile>>()));
        services.AddSingleton<AppLanguageSetting>();
        // Its date and time formats, read with it, applied to every date from then on and kept for the next start.
        services.AddSingleton(sp => new Texts.DateTimeFormatFile(Texts.DateTimeFormatFile.DefaultPath, sp.GetRequiredService<ILogger<Texts.DateTimeFormatFile>>()));
        services.AddSingleton(sp => new DateTimeFormatSetting(sp.GetRequiredService<ISessionManager>(), sp.GetRequiredService<IProfileSettings>(),
            sp.GetRequiredService<SettingsApi>(), sp.GetRequiredService<Texts.DateTimeFormatFile>(), sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILogger<DateTimeFormatSetting>>(),
            Texts.DateText.Apply));
        AddThemeMusic(services);
        services.AddTransient<ImagesApi>();
        services.AddSingleton<ImageParameterCache>();
        AddArtwork(services);

        services.AddSingleton(_ => ClientIdentity.Load(ClientIdentity.DefaultDeviceIdFile));
        AddPlayback(services);
        AddDownloads(services);
        AddRealtimeEvents(services);

        if (OperatingSystem.IsWindows())
        {
            AddWindowsSecretStore(services);
        }

        services.AddSingleton<ICredentialStore, CredentialStore>();
        services.AddSingleton<TokenRefresher>();
        services.AddSingleton<ISessionManager, SessionManager>();

        services.AddServerManagement();
        services.AddDeviceSignIn();
        services.AddProfiles();

        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<SidebarViewModel>();
        services.AddSingleton(sp => new SidebarSections(SidebarSections.DefaultPath, sp.GetRequiredService<ILogger<SidebarSections>>()));
        services.AddSingleton(sp => new SidebarLayout(SidebarLayout.DefaultPath, sp.GetRequiredService<ISessionManager>(),
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILogger<SidebarLayout>>()));
        services.AddSingleton(sp => new LibraryTabs(LibraryTabs.DefaultPath, sp.GetRequiredService<ILogger<LibraryTabs>>()));
        // Granary's own title preview switch, kept on this PC by server and profile as the sidebar's layout is.
        services.AddSingleton(sp => new BrowseHeroSetting(BrowseHeroSetting.DefaultPath, sp.GetRequiredService<ISessionManager>(),
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILogger<BrowseHeroSetting>>()));
        // Granary's own Game controller switch, off by default, for the whole PC: the window reads no pad while it is off.
        services.AddSingleton(sp => new ControllerSetting(ControllerSetting.DefaultPath, sp.GetRequiredService<ILogger<ControllerSetting>>()));
        // The app brings its own updater (Velopack); without it nothing updates. It applies an update only once
        // SignedReleaseVerifier has verified its release as signed. Release files come on a client of their own, with
        // nothing of this device or of a server's sign-in, following GitHub's redirect to where downloads are served.
        services.TryAddSingleton<IAppUpdater, NoAppUpdater>();
        // HttpReleaseFiles bounds each file, body included, to HttpReleaseFiles.Timeout; the client's own timeout only backs it.
        services.AddHttpClient(HttpReleaseFiles.HttpClientName, client =>
            {
                client.Timeout = 2 * HttpReleaseFiles.Timeout;
                client.DefaultRequestHeaders.UserAgent.ParseAdd("Granary");
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                MaxAutomaticRedirections = 5,
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            })
            .RemoveAllLoggers();
        services.TryAddSingleton<IReleaseFiles, HttpReleaseFiles>();
        services.AddSingleton(sp => new SignedReleaseVerifier(sp.GetRequiredService<IReleaseFiles>(), UpdateSigningKey.Embedded,
            sp.GetRequiredService<ILogger<SignedReleaseVerifier>>()));
        // Automatic updates, on or off: the app's choice, in the data directory.
        services.AddSingleton<IUpdatePreferences>(sp =>
            new JsonUpdatePreferences(JsonUpdatePreferences.DefaultPath, sp.GetRequiredService<ILogger<JsonUpdatePreferences>>()));
        services.AddSingleton<AppUpdatesViewModel>();
        // This PC's playback choices, about its hardware: in the data directory, not in a server's profile.
        services.AddSingleton<IPlaybackDevicePreferences>(sp =>
            new JsonPlaybackDevicePreferences(JsonPlaybackDevicePreferences.DefaultPath, sp.GetRequiredService<ILogger<JsonPlaybackDevicePreferences>>()));
        // The phone remote's one pairing key for this PC, in the secret store, and the receiver's id beside it.
        services.AddSingleton(sp => new RemotePairing(sp.GetRequiredService<ISecretStore>(), RemotePairing.DefaultIdFilePath,
            sp.GetRequiredService<ILogger<RemotePairing>>()));
        // The phone remote's receiver, one for the app. The app puts in its listener, its DNS-SD advertiser and the PC's
        // LAN address first; without them nothing listens. Phones' connections are made by the receiver itself.
        services.TryAddSingleton<IRemoteListener, NoRemoteListener>();
        services.TryAddSingleton<IServiceAdvertiser, NoServiceAdvertiser>();
        services.TryAddSingleton<ILanAddressSource, NoLanAddressSource>();
        // Whether Windows is locked, when a phone starts a title: the app's follows the session's notices.
        services.TryAddSingleton<IPcLock, NoPcLock>();
        services.AddSingleton(sp => new RemoteReceiver(sp.GetRequiredService<IRemoteListener>(), sp.GetRequiredService<IServiceAdvertiser>(),
            sp.GetRequiredService<ILanAddressSource>(), sp.GetRequiredService<RemotePairing>(), sp.GetRequiredService<IPlaybackDevicePreferences>(),
            sp.GetRequiredService<ISessionManager>(), sp.GetRequiredService<ClientIdentity>(), sp.GetRequiredService<IUiDispatcher>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<RemoteReceiver>>(), sp.GetRequiredService<INavigationService>(),
            sp.GetRequiredService<IPcLock>(), sp.GetRequiredService<WatchPartySession>()));
        // Whether a title opens the player in full screen, as it was last left on this PC.
        services.AddSingleton<PlayerFullScreen>();
        // The player's buttons, for each profile on this PC; they take over the Sleep timer switch this PC had before, once.
        services.AddSingleton(sp => new PlayerButtonsLayout(PlayerButtonsLayout.DefaultPath, sp.GetRequiredService<ISessionManager>(),
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<IPlaybackDevicePreferences>(),
            sp.GetRequiredService<ILogger<PlayerButtonsLayout>>()));
        services.AddSingleton<IPlayerButtonsLayout>(sp => sp.GetRequiredService<PlayerButtonsLayout>());
        // The viewer's own mpv.conf, in the data directory; the player reads it when mpv starts, and compares it at each load.
        services.AddSingleton(sp => new MpvConfigFolder(MpvConfigFolder.DefaultDirectory, sp.GetRequiredService<ILogger<MpvConfigFolder>>()));
        // How the player fared with it in this run, for Settings to show.
        services.AddSingleton<IMpvConfigStatus, MpvConfigStatus>();
        // What Granary's editor wrote to it in this run, for Settings to say it applies to the next title.
        services.AddSingleton<MpvConfigChanges>();
        // Named copies of it, in its presets folder.
        services.AddSingleton<MpvPresets>();
        // Sign-in with a provider in the browser: the app puts in its browser, which also registers the redirect's scheme;
        // without it nothing opens. The redirect comes back through a pipe of the flow's own (SignInCallbackPipe).
        services.TryAddSingleton<ISignInBrowser, NoSignInBrowser>();
        services.TryAddSingleton<ISignInCallbacks, SignInCallbackPipe>();
        services.AddTransient<ExternalSignInFlow>();
        services.AddTransient<SignInViewModel>();
        services.AddSingleton<MediaCardActions>();
        // One per page that shows TMDB cards: each says its own cards' failed requests.
        services.AddTransient<CardRequestNotice>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<SectionViewModel>();
        services.AddTransient<SearchViewModel>();
        services.AddTransient<RequestToAddViewModel>();
        services.AddSingleton<KeptLibraryAnswers>();
        services.AddTransient<LibraryViewModel>();
        services.AddSingleton(sp => new LibraryAhead(sp.GetRequiredService<LibraryViewModel>, sp.GetRequiredService<IArtworkPrefetcher>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<LibraryAhead>>()));
        services.AddTransient<PersonalListViewModel>();
        services.AddTransient<ViewModels.Collections.CollectionEditorViewModel>();
        services.AddTransient<ViewModels.Collections.AddToCollectionViewModel>();
        services.AddTransient<WatchlistTitlesViewModel>();
        services.AddTransient<CollectionsViewModel>();
        services.AddTransient<ForYouViewModel>();
        services.AddTransient<RecommendationSectionViewModel>();
        services.AddTransient<PersonViewModel>();
        services.AddTransient<CalendarViewModel>();
        services.AddSingleton<NotificationBadge>();
        services.AddTransient<NotificationsViewModel>();
        services.AddSingleton<RequestsFeature>();
        AddLiveTv(services);
        services.AddSingleton<WatchPartyFeature>();
        // The sidebar's Apps, kept across pages; each app opened is a page and a launch of its own.
        services.AddSingleton<Plugins.PluginApps>();
        services.AddTransient<PluginAppViewModel>();
        services.AddTransient<Granary.Core.ViewModels.WatchParty.WatchPartyHubViewModel>();
        services.AddTransient<Granary.Core.ViewModels.WatchParty.WatchPartyRoomViewModel>();
        services.AddTransient<Granary.Core.ViewModels.WatchParty.StartPartyViewModel>();
        // Whether this profile may report issues with titles, kept five minutes across title pages.
        services.AddSingleton<Issues.IssueReporting>();
        services.AddTransient<Granary.Core.ViewModels.Issues.ReportProblemViewModel>();
        services.AddTransient<Granary.Core.ViewModels.Issues.MyIssuesViewModel>();
        services.AddTransient<AdminIssuesViewModel>();
        services.AddTransient<RequestsViewModel>();
        services.AddTransient<TitleViewModel>();
        services.AddTransient<RequestTitlesViewModel>();
        services.AddTransient<AddServerViewModel>();
        services.AddTransient<PlayerViewModel>();
        services.AddTransient<Granary.Core.ViewModels.Player.AddSubtitlesViewModel>();
        services.AddTransient<Granary.Core.ViewModels.Player.SubtitleAiViewModel>();
        services.AddTransient<Granary.Core.ViewModels.Player.Companion.WatchCompanionViewModel>();
        // A title's page, and the items it shows: a series, its seasons and the chosen episode are each read by one.
        services.AddTransient<ItemDetailViewModel>();
        services.AddSingleton<Func<ItemDetailViewModel>>(sp => () => sp.GetRequiredService<ItemDetailViewModel>());
        services.AddTransient<ItemPageViewModel>();
        services.AddTransient<ReaderViewModel>();
        services.AddTransient<BoxSetViewModel>();
        // One writer per title's stars for the whole app, so a title's page opened again joins the writes still on their way.
        services.AddSingleton<ViewModels.Detail.RatingWrites>();
        // Whether the server lists a season's missing and upcoming episodes, and what can be requested for them.
        services.AddSingleton<ViewModels.Detail.UnavailableEpisodesSupport>();
        services.AddSingleton<ViewModels.Detail.SeasonRequests>();
        services.AddTransient<ViewModels.Detail.RequestMissingSeasonsViewModel>();
        // For a server that does not list them: the calendar's airings a season's row places them by, and the double episodes'
        // files it checks them with, kept for a few minutes across pages.
        services.AddSingleton<ViewModels.Detail.SeriesAirings>();
        services.AddSingleton<ViewModels.Detail.EpisodeSpans>();
        // One trailer at a time, over the whole window: the title's page opens it, the window shows it.
        services.AddSingleton<ViewModels.Detail.TrailerOverlayViewModel>();
        services.AddTransient<IProfileSettings, ProfileSettings>();
        // Settings → Playback → This PC's phone remote row, one per page that shows it, made and disposed by the page: a
        // transient disposable resolved from the root provider would be kept until the app exits.
        services.AddSingleton<Func<PhoneRemoteViewModel>>(sp => () => ActivatorUtilities.CreateInstance<PhoneRemoteViewModel>(sp));
        // The shell's "connected" notice and indicator while a phone controls this PC; the player page makes its own.
        services.AddSingleton<RemoteIndicatorViewModel>();
        services.AddTransient<PlaybackSettingsViewModel>();
        services.AddTransient<LanguageSettingsViewModel>();
        services.AddSingleton<HomeScreenApi>();
        services.AddTransient<HomeScreenViewModel>();
        services.AddSingleton<AdminSidebarViewModel>();
        services.AddSingleton<ServerActivityViewModel>();
        services.AddTransient<AdminDashboardViewModel>();
        services.AddTransient<AdminTasksApi>();
        services.AddTransient<AdminTasksViewModel>();
        services.AddTransient<AdminActivityViewModel>();
        services.AddTransient<AdminInsightsViewModel>();
        services.AddTransient<AdminLogsApi>();
        services.AddTransient<AdminLogsViewModel>();
        services.AddTransient<InsightReportsViewModel>();
        services.AddTransient<AdminUsersViewModel>();
        services.AddTransient<AdminLibrariesApi>();
        services.AddTransient<AdminLibrariesViewModel>();
        services.AddTransient<AdminNewUserViewModel>();
        services.AddTransient<AdminRequestsViewModel>();
        services.AddTransient<AdminUserDeleteViewModel>();
        services.AddTransient<AdminDiagnosticsApi>();
        services.AddTransient<AdminDiagnosticsViewModel>();
        services.AddTransient<AdminUserDetailViewModel>();
        services.AddTransient<AdminPasswordResetViewModel>();
        services.AddTransient<AdminUserSessionsViewModel>();
        services.AddTransient<AdminInvitationsViewModel>();
        services.AddTransient<AdminDevicesApi>();
        services.AddTransient<AdminDevicesViewModel>();
        services.AddTransient<AdminNewInvitationViewModel>();
        services.AddTransient<AdminInviteCodesViewModel>();
        services.AddTransient<AdminDownloadsApi>();
        services.AddTransient<AdminDownloadsViewModel>();
        return services;
    }

    // A server playback per start of the player; the device probe (IPlaybackDeviceProbe) comes from the player layer.
    // The player disposes its playbacks itself: made outside the container, they are not kept alive until the app
    // exits, as transient disposables resolved from the root provider would be.
    private static void AddPlayback(IServiceCollection services)
    {
        services.AddSingleton(sp => new KeptPlaybackSettings(KeptPlaybackSettings.DefaultPath, sp.GetRequiredService<ISessionManager>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<KeptPlaybackSettings>>(), sp.GetRequiredService<DownloadStore>()));
        services.AddTransient<PlaybackPreferencesReader>();
        services.AddSingleton<IMediaAuthorization, MediaAuthorization>();
        services.AddTransient<PlaybackStarter>();
        // The player layer's engine and device probe, ahead of the first Play.
        services.AddSingleton(sp => new PlaybackWarmUp(
            [() => _ = sp.GetRequiredService<IPlaybackEngine>(), () => _ = sp.GetRequiredService<IPlaybackDeviceProbe>().Facts],
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<PlaybackWarmUp>>()));
        // The detail page's track picks, which a start waits for (one queue for the whole app, in pick order).
        services.AddSingleton<TrackChoiceWrites>();
        // Each playback keeps its session's control lane: an administrator's pause, stop or message reaches the player.
        // Made outside the container, as the playback is: a transient disposable resolved from the root provider would be
        // kept until the app exits.
        services.AddTransient<PlaybackControlApi>();
        services.AddSingleton<Func<IRealtimeSocket>>(() => new WebSocketRealtimeSocket());
        services.AddSingleton<Func<PlaybackControlLane>>(sp => () => new PlaybackControlLane(sp.GetRequiredService<PlaybackControlApi>(),
            sp.GetRequiredService<Func<IRealtimeSocket>>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<PlaybackControlLane>>()));
        services.AddSingleton<PlaybackStops>();
        services.AddSingleton<ViewerStateChanges>();
        // The Watch Party this profile is in, for the room page and the player alike; its socket is made per engagement.
        services.AddTransient<WatchPartyApi>();
        services.AddSingleton<Func<WatchPartyConnection>>(sp => () => new WatchPartyConnection(sp.GetRequiredService<WatchPartyApi>(),
            sp.GetRequiredService<Func<IRealtimeSocket>>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<WatchPartyConnection>>()));
        services.AddSingleton<WatchPartyRecentRooms>();
        services.AddSingleton<WatchPartySession>();
        // Media of the saved address takes its local route too.
        services.AddSingleton<MediaProxy>(sp => new MediaProxy(
            new LocalRouteHandler(sp.GetRequiredService<LocalRoutes>(), sp.GetRequiredService<ILogger<LocalRouteHandler>>()) { InnerHandler = CreateMediaHandler() },
            sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<MediaProxy>>()));
        services.AddSingleton<IMediaProxy>(sp => sp.GetRequiredService<MediaProxy>());
        // This device's audio delay, one for the app: Settings changes it, and the title that plays follows.
        services.AddSingleton<AudioDelay>();
        services.AddSingleton<Func<IServerPlayback>>(sp => () => ActivatorUtilities.CreateInstance<ServerPlayback>(sp));
        // The next episode: the server's, and without it the next one downloaded to this PC.
        services.AddTransient<UpNextSource>();
        services.AddTransient<IUpNextSource, DownloadUpNext>();
        // The Discord status's TMDB page and poster of each title, kept as long as the app runs.
        services.AddSingleton<TmdbTitleLookup>();
        // The episodes that started by themselves count across player pages, as long as the app runs.
        services.AddSingleton(sp =>
        {
            var preferences = sp.GetRequiredService<IPlaybackDevicePreferences>();
            return new AutoPlayStreak(() => preferences.PassoutThreshold);
        });
    }

    // Live TV (docs/api-contract.md, 7.21). The clock, the zone and the page's choices are the profile's for the whole app.
    private static void AddLiveTv(IServiceCollection services)
    {
        services.AddTransient<LiveTvApi>();
        services.AddSingleton<LiveTvClock>();
        services.AddSingleton<LiveTvChanges>();
        services.AddSingleton<LiveTvFeature>();
        services.AddSingleton<LiveTvTimeZone>();
        services.AddSingleton<LiveTvScreenLogos>();
        services.AddSingleton(sp => new LiveTvChoices(LiveTvChoices.DefaultPath, sp.GetRequiredService<ISessionManager>(),
            sp.GetRequiredService<ILogger<LiveTvChoices>>()));
        services.AddTransient<ViewModels.LiveTv.LiveTvViewModel>();
        services.AddTransient<ViewModels.LiveTv.HomeOnNowViewModel>();
        // Watching a channel. The address of a live stream is the right to it: its requests are not logged.
        services.AddSingleton<LastTvChannel>();
        services.AddSingleton<ChannelOpener>();
        services.AddSingleton<LiveHevcMarks>();
        services.AddHttpClient(LivePlaylistReader.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(10)).RemoveAllLoggers();
        services.AddTransient<LivePlaylistReader>();
        services.AddTransient<IChannelParts, ChannelParts>();
        // Made and disposed by the player: one resolved from the container would live as long as the app.
        services.AddSingleton<Func<ViewModels.LiveTv.ChannelWatchViewModel>>(sp =>
            () => ActivatorUtilities.CreateInstance<ViewModels.LiveTv.ChannelWatchViewModel>(sp));
    }

    // The server's events for the signed-in profile (docs/api-contract.md, 12): one connection for as long as the app runs.
    // Its lanes are made outside the container, as the playback control lanes are.
    private static void AddRealtimeEvents(IServiceCollection services)
    {
        services.AddTransient<EventsApi>();
        services.AddSingleton<Func<EventsLane>>(sp => () => new EventsLane(sp.GetRequiredService<EventsApi>(),
            () => new WebSocketRealtimeSocket(EventsLane.MaxFrameBytes, EventsLane.OversizeHeadBytes, EventsFrames.TakesWhole),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<EventsLane>>()));
        services.AddSingleton<ServerActivity>();
        // Granary's own switch for the administrator's activity indicator, kept on this PC by server and profile as the
        // title preview's is. The stream and the indicator both follow it.
        services.AddSingleton(sp => new ActivityIndicatorSetting(ActivityIndicatorSetting.DefaultPath, sp.GetRequiredService<ISessionManager>(),
            sp.GetRequiredService<IUiDispatcher>(), sp.GetRequiredService<ILogger<ActivityIndicatorSetting>>()));
        // The server answering again after it could not be reached: the stream, Retry and the downloads' capability say
        // so, and the positions recorded offline go at once.
        services.AddSingleton<ServerRecovery>();
        services.AddSingleton<RealtimeEvents>();
    }

    // Settings → Test speed. A run outlives the page that started it, so a second press joins it. The probe may redirect
    // to a short-lived proxy address with a token of its own: that hop goes without credentials and stays out of the log.
    private static void AddSpeedTest(IServiceCollection services)
    {
        services.AddHttpClient(BandwidthProbeApi.HopClientName)
            .ConfigurePrimaryHttpMessageHandler(CreateSocketsHandler)
            .RemoveAllLoggers();
        services.AddTransient<BandwidthProbeApi>();
        services.AddTransient<BandwidthProbe>();
        services.AddSingleton<ConnectionSpeedTest>();
        // The app puts the system's view of the network in first.
        services.TryAddSingleton<INetworkLink, UnknownNetworkLink>();
    }

    // Offline downloads (docs/api-contract.md, 14). Their files come from the server itself through SiloHttp, as Silo's apps
    // take them: over the local route on the local network, never through a proxy node.
    private static void AddDownloads(IServiceCollection services)
    {
        services.AddTransient<DownloadsApi>();
        services.AddTransient<DownloadSubscriptionsApi>();
        // This PC's download settings, in the data directory; the downloads themselves, each in its own folder.
        services.AddSingleton<IDownloadPreferences>(sp =>
            new JsonDownloadPreferences(JsonDownloadPreferences.DefaultPath, sp.GetRequiredService<ILogger<JsonDownloadPreferences>>()));
        services.AddSingleton(sp => new DownloadStore(DownloadStore.DefaultIndexPath, sp.GetRequiredService<IDownloadPreferences>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<DownloadStore>>()));
        // The app puts Windows' own count of free space in first, which also measures network shares.
        services.TryAddSingleton<IDiskSpace, DriveInfoDiskSpace>();
        // Readable file names: hard links to finished downloads under their titles. The app puts in Windows' links; Core has none.
        services.TryAddSingleton<IHardLinks, NoHardLinks>();
        services.AddSingleton(sp => new ReadableFolder(sp.GetRequiredService<DownloadStore>(), sp.GetRequiredService<IDownloadPreferences>(),
            sp.GetRequiredService<IHardLinks>(), ReadableFolder.DefaultLedgerPath, sp.GetRequiredService<ILogger<ReadableFolder>>()));
        services.AddTransient<DownloadTransfer>();
        services.AddTransient<DownloadAssets>();
        // One queue runs the active profile's transfers; the app starts it and stops it when the window closes.
        services.AddSingleton<DownloadQueue>();
        services.AddSingleton<DownloadsFeature>();
        services.AddSingleton<PlayingDownloads>();
        services.AddSingleton<DownloadManager>();
        // Series monitors: their list for the queue's storage limits and the pages, and the runs that sync them with the server.
        services.AddSingleton<MonitorBook>();
        // The monitor writes the server has not taken yet (stops, and a create's choice), kept across starts.
        services.AddSingleton(sp => new MonitorPendingFile(MonitorPendingFile.DefaultPath, sp.GetRequiredService<ILogger<MonitorPendingFile>>()));
        services.AddSingleton<SeriesMonitors>();
        // The airing calendar and the monitored series' titles and posters, for the Monitored list and the download dialog.
        services.AddSingleton<ViewModels.Downloads.MonitorSchedule>();
        // The title pages' Download items, and a download dialog's view model per offer, which the app's dialog shows
        // (IDownloadOptionsDialog; one that shows nothing until the app registers its own).
        services.TryAddSingleton<IDownloadOptionsDialog, NoDownloadOptionsDialog>();
        services.AddSingleton<Func<ViewModels.Downloads.DownloadOptionsViewModel>>(sp =>
            () => ActivatorUtilities.CreateInstance<ViewModels.Downloads.DownloadOptionsViewModel>(sp));
        services.AddSingleton<DownloadActions>();
        // Every film's, episode's and season's card has Download in its menu; its dialog reads the title's files as it opens.
        services.AddSingleton<DownloadOfferReader>();
        services.AddSingleton<CardDownloads>();
        // The Downloads page's view model, one per page. Settings → Downloads makes its own with the app's folder picker.
        services.AddTransient<ViewModels.Downloads.DownloadsViewModel>();
        // The downloads outside their page, for the app's whole run: the sidebar's count and the taskbar's bar; the app starts
        // it. What finished or failed is said in the window, or as a Windows notification once the app registers its own
        // (IAppNotifications; until then everything shows in the window).
        services.AddSingleton<ViewModels.Downloads.DownloadActivity>();
        services.TryAddSingleton<IAppNotifications, NoAppNotifications>();
        services.AddSingleton<ViewModels.Downloads.DownloadNotices>();
        // What a sign-out or a server's removal does with the downloads; the sign-out paths' view models take it.
        services.AddSingleton<DownloadSignOut>();
        // What a download played from this PC recorded, kept in the data directory until the server took it, and the sync
        // that sends it and reads the server's progress back; the app starts it.
        services.AddTransient<ProgressSyncApi>();
        services.AddSingleton(sp => new OfflineProgressQueue(OfflineProgressQueue.DefaultPath, sp.GetRequiredService<TimeProvider>(),
            sp.GetRequiredService<ILogger<OfflineProgressQueue>>()));
        services.AddSingleton<OfflineProgressSync>();
        // A title whose download is on this PC plays from it: the player asks before it streams.
        services.AddSingleton<Func<LocalMedia, LocalPlayback>>(sp => media => ActivatorUtilities.CreateInstance<LocalPlayback>(sp, media));
        services.AddSingleton<DownloadPlaybacks>();
        // A start that cannot reach the server opens the downloads: the shell asks it once, and the Downloads page shows
        // its note and Retry.
        services.AddSingleton<OfflineStart>();
    }

    // Title pages' theme music, one player for the app. Its audio URL carries its own token: fetched without credentials,
    // cookies or redirects, and kept out of the log. The app puts its own output in first; without it themes are silent.
    private static void AddThemeMusic(IServiceCollection services)
    {
        services.AddHttpClient(ThemeAudioDownloader.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => ThemeAudioDownloader.CreateHandler())
            .RemoveAllLoggers();
        // A proxy node's theme goes direct, never through the system's proxy, so its rule sees where its name resolves.
        services.AddHttpClient(ThemeAudioDownloader.NodeHttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => ThemeAudioDownloader.CreateNodeHandler())
            .RemoveAllLoggers();
        services.AddTransient<ThemesApi>();
        services.AddTransient<ThemeAudioDownloader>();
        services.TryAddSingleton<IThemeAudioOutput, NoThemeAudioOutput>();
        services.AddSingleton<ThemeMusic>();
    }

    // Artwork URLs are presigned and public: no credentials, no identity headers. HTTP/2 lets a page's images
    // share one connection, and their requests stay out of the log, where a page would add hundreds.
    private static void AddArtwork(IServiceCollection services)
    {
        // The loader times each download itself, body included (ArtworkLoaderOptions.DownloadTimeout). HTTP/2
        // pings notice a connection that died silently, as a NAS restart leaves it.
        services.AddHttpClient(ArtworkLoader.HttpClientName, client => client.Timeout = Timeout.InfiniteTimeSpan)
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                EnableMultipleHttp2Connections = true,
                KeepAlivePingDelay = TimeSpan.FromSeconds(20),
                KeepAlivePingTimeout = TimeSpan.FromSeconds(10),
                MaxAutomaticRedirections = 3,
            })
            .RemoveAllLoggers();
        services.AddSingleton(sp => new ArtworkDiskCache(
            ArtworkDiskCache.DefaultDirectory,
            ArtworkDiskCache.DefaultCapacityBytes,
            sp.GetRequiredService<ILogger<ArtworkDiskCache>>(),
            sp.GetRequiredService<TimeProvider>()));
        services.AddSingleton<ArtworkLoader>();
        services.AddSingleton<IArtworkPrefetcher>(sp => sp.GetRequiredService<ArtworkLoader>());
    }

    // The media proxy's way upstream: a stream can run for hours, so no timeout but the player's own, which ends the
    // request when it gives up. No redirects, cookies or decompression: the bytes go to mpv as the server sent them.
    private static SocketsHttpHandler CreateMediaHandler() => new()
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        AutomaticDecompression = System.Net.DecompressionMethods.None,
        ConnectTimeout = TimeSpan.FromSeconds(15),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    // The API's connections stay open while the user reads a page (.NET closes them after a minute), so the next click
    // needs no new handshake. HTTP/2 pings notice one that died silently, as for the artwork. No redirects, as below.
    internal static SocketsHttpHandler CreateApiHandler() => new()
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        PooledConnectionIdleTimeout = TimeSpan.FromMinutes(4),
        EnableMultipleHttp2Connections = true,
        KeepAlivePingDelay = TimeSpan.FromSeconds(20),
        KeepAlivePingTimeout = TimeSpan.FromSeconds(10),
    };

    // Long-lived services keep their typed clients, so connections are recycled to follow DNS changes. No redirect is
    // followed: the profile headers (a lent profile's proof among them) would go along to wherever it points.
    internal static SocketsHttpHandler CreateSocketsHandler() =>
        new() { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) };

    [SupportedOSPlatform("windows")]
    private static void AddWindowsSecretStore(IServiceCollection services) =>
        services.AddSingleton<ISecretStore>(sp =>
            new DpapiSecretStore(DpapiSecretStore.DefaultPath, sp.GetRequiredService<ILogger<DpapiSecretStore>>()));
}
