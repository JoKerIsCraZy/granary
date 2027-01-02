# Changelog

All notable changes to Granary are listed here, newest first, as [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)
writes them. Granary follows [Semantic Versioning](https://semver.org/). The app shows the two newest sections in About Granary, and a
release's section is what its update says it changes (docs/release.md).

## [Unreleased]

### Fixed

- **Updates** stay above the minimized player so you can choose Later or Restart now without first stopping playback.
- **Cards** keep their ⋮ button while its menu is open.

### Added

- **Settings → Playback → Sound:** choose the output device, stereo, 5.1 or 7.1, surround passthrough for a receiver or
  soundbar, and exclusive mode.
- **Watch Companion:** ask about the story, see what was just said and catch up on what happened so far, right in the player,
  when your Silo server offers it.
- **Countdown to the next episode:** choose how long it runs, from 5 to 30 seconds (Settings → Playback).

### Changed

- **Title pages** show the cover, the studio, the facts in chips and who directed, created or wrote the title. Their ⋮ menu has
  Media Info, Not Interested, Request Seasons for a series and, for a title stopped part way, Mark Unwatched.
- **Page backgrounds** now share the same soft glow in your server's accent, including Settings and Admin.
- **About Granary** is now directly below your profile in the main sidebar. Open it to check for updates or see what's new.

## [0.7.1] - 2027-01-02

### Added

- **Libraries:** a button at the bottom right takes you back to the top.
- **Show Next Up** can open as soon as the credits start and, if you like, count down to the next episode right there
  (Settings → Playback).

### Changed

- **Calendar:** on ultrawide windows the week stays in the middle with smaller posters.
- **Libraries** open faster: Granary reads them ahead, and the badges on the posters draw in half the time.
- **Going back** to Home or a library shows it at once.
- **Playing Next** slides to the middle once the episode has ended.
- **Settings → About** shows only the changes in this version and the one before it.
- **Search** shows the titles it found without waiting for people and box sets, and another season of a series shows at once.

### Fixed

- **Admin → Libraries:** switching between the sections of the library editor no longer closes Granary.
- **Scrolling** right after a page opened no longer stops for a moment, and Granary no longer gets slower the more often you
  open Settings.
- **Player:** a click on the picture also counts while the mouse moves, the ring that counts down to the next episode moves
  smoothly, the seek bar's line and preview no longer stay after the mouse left, and after a return from Playing Next, Skip
  Credits counts down to the next episode again.
- **Seasons:** the arrows beside a long series' seasons stop at the first and the last one.

## [0.7.0] - 2027-01-01

### Added

- **Live TV:** watch, pause and rewind channels, with a channel list in the player, a full guide and On Now rows on Home.
- **E-book reader** for books and comics, with bookmarks, notes, search and Windows voices.
- **Shuffle** for a library, series, season or collection.
- **AI subtitles:** translate a subtitle or make one from the audio, where your Silo server offers it.
- **Apps:** plugins with pages of their own, such as Movie Night, open from the sidebar.
- **Issues:** report a problem from the player and follow it. Administrators can answer and resolve it.
- **Settings → Home Screen:** choose, sort and hide the rows on Home and your library pages.
- **Card badges:** new styles, places and badges, your server's own ones, and episode counts on shows you haven't started.
- **Playback Info** says why your server is transcoding and copies a summary without personal details.
- **Settings → Playback:** Auto read-ahead, and a switch that turns Next Up off.
- **Change server** in the profile menu, once more than one server is saved.
- **Admin** now covers insights, libraries, requests, devices, downloads, logs, diagnostics and scheduled tasks,
  with the icons and the folding sidebar of Silo's web.

### Changed

- **Series pages** follow Silo's web: seasons as pills, their episodes in one row, each episode on the same page.
- **Missing and upcoming episodes** show their picture and date. Where your server allows it, you can request a missing one.
- **The player** looks like Silo's new web player: larger buttons in groups, a More menu and chapters on the seek bar.
- **Playing Next** has Silo's new screen and opens when you choose. The small Up Next card is gone.
- **Half stars:** drag across a title's stars, or press OK on a star again.
- **Silo's look** on more pages: Collections, Admin, Settings, page headings, the A–Z bar and the watched check.
- **Profile pictures:** choose from every picture your Silo server has.
- **Spoken language:** with none chosen, a title plays in its original language.
- **Faster:** the start, pages, pictures and the first Play. Posters you just saw are sharp at once, and posters stay
  sharp while you scroll. The download is about 30 MB larger.
- **Seeking** with quick presses shows a preview and jumps once.

### Fixed

- **Star ratings** are right again. Check titles you rated since mid-November 2026: some were saved at half their stars.
- **Narrow windows:** title pages, Settings, Admin and Home's banner are no longer cut off.
- **Card badges:** a change in Granary no longer removes what you set in Silo's web app.
- **Downloads** keep your place after an error, on Retry and when your phone starts them.
- **The player** shows seek-bar pictures your server makes while a title plays, no longer leaves the next title unopened
  and no longer reacts to a controller button held while a menu closes.
- Small fixes to text fields, sidebar scroll bars, admin tables and search.

## [0.6.5] - 2026-12-13

### Added

- **Subtitle brightness** in the player's Subtitle appearance panel, with a Silo server that has the setting: dim
  subtitles for SDR and for HDR pictures separately. PGS and other image subtitles dim in HDR only.
- **Multi-episode files:** a file that holds several episodes shows as one episode, such as S01E04–E05, where your Silo
  server lists it so.
- **Watched on posters:** posters in your libraries, on Home and in search show a check once watched, and a started
  series or season how many episodes are left.

### Changed

- **Calendar:** a day shows the whole posters of its titles while they fit the column. Episodes of one series that air
  the same day share a card, such as S38 · E14 – E15.
- **Add Subtitles** starts its search on your profile's subtitle language, and offers Serbian, Bosnian and Macedonian.
- **Profile pictures:** the profile editor offers Silo's farm avatars by category, where your Silo server has them. A
  picture an older server generated through a third-party service is no longer fetched; such a profile shows its initials.
- **Wording** follows Silo's newer web texts: Report an issue says who can see a report.

### Fixed

- **Settings → Title Pages:** the note under "Apply to all devices" is no longer cut off in a narrow window.
- **Explore all:** a Home row's page no longer invites you to filter it, which it cannot do.

## [0.6.4] - 2026-12-09

### Added

- **Report an issue** with a title from its ⋮ menu, when your Silo server takes reports.
- **Readable file names** (Settings → Downloads, off by default): finished downloads also show under their titles in a
  Readable folder, for other players. Needs an NTFS drive.
- **Paused too long:** the player says so when your server ends a title for it.

### Changed

- **Skip Recap and Skip Credits** stay 10 seconds, like Skip Intro.
- **Wording** follows Silo's newer web texts, such as Play Next Up.

## [0.6.3] - 2026-12-02

### Added

- **HDR:** HDR10, HLG and Dolby Vision play in real HDR when Windows HDR is on.

### Fixed

- **Sidebar:** steadier when it opens, and no line along the top of the page.

## [0.6.2] - 2026-11-30

### Added

- **Sign in with your server's provider** (such as Authentik or Keycloak) in your browser.
- **Your server's branding on the sign-in screen:** its logo, subtitle and login background.

### Fixed

- **Profile pictures** show on "Who's watching?" again.
- **The Watchlist** drops a removed title at once.

## [0.6.1] - 2026-11-26

### Added

- **The collections a title is in** show on a movie's or series' page, before More Like This: when one collection holds
  it, some of that collection's other titles under its name with Explore all; when several do, an "Also in" row with a
  card for each. It needs a Silo server that lists them.

### Changed

- **MKV plays directly again** on servers that ask players to report their video decoders in detail before they send a
  Matroska file as it is: Granary now names its graphics card's decoders, with the bit depths they take, and its own
  software decoders, instead of a plain list of codecs.

### Fixed

- **Downloads:** a film or episode played from its download and left in its end credits now counts as watched, on this
  PC and on your Silo server once its progress goes up, as your server counts a stream stopped there. Before, it stayed
  in Continue Watching until nine tenths of it had played.
- **Search:** deleting the last letter with Backspace no longer leaves Search for the page before it, and when the
  search field changes between the start page and the results, the cursor no longer shows at the left for a moment.

## [0.6.0] - 2026-11-22

### Added

- **Search, as on Silo's web:** a quiet page until you type, then an overview with your best matches, the titles you can
  request right after them under "Not in your library", and people. "In your library" and "Request to add" list each
  in full, and Search sorts by relevance and takes your library's filters.
- **Admin → Users:** every account on your Silo server, with Add User (account, access and limits), an account's own
  page to change it, reset its password, disable or delete it, and see where it is signed in.
- **Invitations and Invite Codes:** invite someone by email or with a link, and create signup codes, under Admin →
  Users.
- **Profiles:** the household's primary profile adds, edits and deletes profiles in Settings → Profiles, with a
  picture, a PIN, Kids and the limits your server allows. The profile picker offers Add profile too.
- **Chapter in the player:** the line under the title names the chapter that plays.
- **Previews offline:** downloads keep the seek bar's preview pictures.
- **Read-ahead buffer:** Settings → Playback → This PC sets how much Granary reads ahead, now 384 MB by default.
- **Date and time formats:** dates and times follow your profile's choice (Settings → Accessibility → Date & time).
- **Server logo in the narrow sidebar:** your Silo server's square logo, or Silo's mark, at the top.

### Changed

- **Calendar:** the week is a grid of seven days with each show's picture, time and badges; today is tinted with your
  Silo server's colour.
- The page beside the sidebar has a rounded corner, and no line crosses the sidebar.

### Fixed

- Typing in Search no longer jumps to Home.
- Downloads start only for the profile the dialog was opened in, and waiting episodes start as soon as the server
  allows.
- Your profile picture in the narrow sidebar is no longer cut off.

## [0.5.0] - 2026-11-17

### Added

- **Downloads:** download a film, an episode, a season or a whole series from its ⋯ menu, in the original quality or a
  smaller one your Silo server offers. The new Downloads page shows them as cards with size, progress, speed and time
  left, and pauses, resumes, retries and deletes them. Granary tells you when downloads finish, and Settings → Downloads
  sets the drive, simultaneous downloads, a storage limit, metered connections and notifications. Your Silo server has
  to allow downloads.
- **Choose what to download:** a series' dialog offers the next episode, its season or all episodes, as Silo's iPhone app
  does, and Only unwatched episodes leaves out what you have already seen.
- **Monitored series:** Monitor keeps new episodes coming to this PC as they air, with Delete after watching and a
  storage limit. The Downloads page lists your monitored series and what comes next.
- **Watch offline:** downloads play from this PC without your Silo server, with audio tracks, subtitles, chapters, Skip
  Intro and the next episode. What you watch offline is sent to your server once Granary reaches it again. Without a
  connection, Granary starts on your downloads instead of an error.
- **Server download limit:** when your Silo server's limit stops a season part-way, the rest waits on this PC and starts
  by itself once the server allows more.
- **Seven languages:** English, Spanish, German, French, Brazilian Portuguese, Japanese and Simplified Chinese, in the
  words of Silo's web and apps. Granary follows your profile's language; Settings → Accessibility → Language changes it.
- **Search in Settings:** a search box at the top of the Settings sidebar finds a setting by its name or description.
  Ctrl+F jumps to it.
- **Phone remote:** Silo's phone app can control what plays in Granary. Switch it on under Settings → Playback → This PC
  and scan the code once. It works on your local network only.
- **Your profile picture** shows at the bottom of the sidebar and in its menu.
- **Next episode:** a series' page says when its next episode airs, and an episode's page lists its season's missing
  and upcoming episodes.
- **Game controller switch** under Settings → Navigation & Cards, and **Close Granary?** when you press Back on Home's
  sidebar entry with a controller or a remote.

### Changed

- **Game controllers are off by default.** Turn them on under Settings → Navigation & Cards → Controller.
- Dates and numbers follow Windows' regional format, as Silo's web follows the browser's.
- Admin → Activity shows each stream's video and audio as "source → delivered" and its bitrate against the limit and
  the source, as on Silo's web.
- The server's name or logo at the top of the sidebar opens Home, and a row's title opens the same page as its Explore
  all.
- A TMDB score shows TMDB's logo.

### Fixed

- The player's mouse cursor no longer comes back by itself while a title plays.
- Player buttons show their grey box only while the mouse is on them.
- A title's page shows its IMDb and TMDB scores again.
- The next episode's picture on the Playing Next screen is sharp.
- The Settings sidebar scrolls in a short window.
- A row without Explore all no longer shows EXPLORE ALL after scrolling.
- Admin: IP Lookup from a stream works, and the status colours match Silo's web.
- Downloads ask your Silo server only as the account they belong to.

## [0.4.0] - 2026-11-14

### Added

- **Game controller:** browse and watch with an Xbox or PlayStation controller (DualShock 4, DualSense), where Cross
  is A, Circle is B, Square is X and Triangle is Y. The D-pad or the left stick moves, A picks, B goes
  back, X plays the card you are on, Y searches, Menu (or holding A) opens a card's menu, View goes to the sidebar, the
  bumpers switch tabs (also the pages of Settings, and Search between movies and series), the triggers page and the
  right stick scrolls. In the player A or X plays and pauses, Left and
  Right seek in steps that grow while you hold them, the triggers scrub, the bumpers jump chapters, the right stick sets
  the volume, Y opens audio and subtitles, Menu the settings and View the playback info; A takes Skip Intro and the next
  episode when they show. Granary listens to the pad only while its window is in front, and a pad that falls asleep
  never stops what plays. Typing with the pad (the search box) is not there yet.
- **Server activity:** an administrator sees a button at the top right of every page while something is going on on
  the server, as on Silo's web, with the number of things on it. It opens a panel that counts the streams playing now
  by play method and leads to Admin → Activity, and lists the scheduled tasks that run with their progress, the
  library scans that run or wait, and the downloads being prepared with their progress and time left. In the admin
  area the button is always there. It follows the server live and says so when the connection is away, and when it
  cannot know every scan it says "at least" rather than a number that may be too small. With a keyboard or a TV
  remote, Up at the top of a page reaches it, on a title's page by way of the Go back button. Settings → Navigation &
  Cards → Server activity turns it off for a profile on this PC: it then shows nowhere, and Granary no longer follows
  the server's activity for it.
- **Quality badges:** a movie's or episode's page shows the quality of its file after the facts under the title, as on
  Silo's web: the resolution, the HDR format and the best audio, such as 1080P, DV HDR10 and DD+ ATMOS. They follow the
  Version picker.
- **New Season:** a Continue Watching card for the first episode of a new season says New Season, as on Silo's web.
- **Full screen stays:** leave the player in full screen, and the next title opens in full screen again, also after a
  restart. Granary opens in full screen when you closed it in full screen.
- **Where a skip came from:** Settings → Playback → Skipping has Show marker confidence and Show marker source, as on
  Silo's web. Turned on, a line above Skip Intro (and Watch Intro, Skip Recap, Skip Credits and Skip Preview) says how
  confident the source of the marker is, such as 20%, and where the marker came from: Detected for Silo's own
  detection, Edited for a person, or the name of the provider that supplied it. Each source rates on its own scale, so
  a percentage is only comparable within one source. A marker nobody rated shows no percentage. Both are off until you
  turn them on, and a server that does not have these settings yet shows neither switch.
- **Hero size:** Settings → Navigation & Cards → Pages has a new choice. Full makes the picture at the top of Home, For
  You and Discover as tall as on Silo's web, with the rows under it; Compact, as before, shows the first row without
  scrolling.

### Changed

- The lines under a card are links, as on Silo's web: the mouse underlines the line it is on, together with the other
  lines that open the same page. On an episode's card the series' name opens the series, and the lines under it open the
  episode, as the picture does.
- A card's Play button and its other buttons show only while the pointer is on the picture, as on Silo's web, no longer
  over the lines under it.
- The details under the logo at the top of Home and For You name the title's IMDb rating (TMDB's without one) and its
  first two genres, as on Silo's web: 2006 · IMDb 8.4 · Drama · Crime · TV-PG.
- A double click on the picture switches full screen also when the Full screen button is hidden in Settings → Playback →
  Player buttons, as F11 does.
- Skip Intro (and Skip Recap, Credits and Preview) and the next episode's Play Now take focus when they appear, as on
  Silo's TV app: Enter or a remote's OK presses them, also while the controls show, where OK went to Play/Pause before.
  A button you are on, an open menu and a seek you are making keep focus.
- With Hero size set to Compact, the picture at the top of Home, For You and Discover runs over the whole width too,
  behind the title and its text, where it filled only the right part. It is darkened behind the text, which stays
  readable on a bright picture. The hero is as low as before, so it shows less of the picture's height than Full.

### Fixed

- When an intro's marker changed while Skip Intro showed, for example after an edit, so that it no longer covered where
  you were, the button stayed and skipped past part of the episode. It now goes away until playback reaches the intro.
- A skip button pressed just after you seek away from its part no longer skips part of the episode, and Watch Intro,
  after you seek back to before the intro, no longer jumps ahead to it: the intro plays when you get there.
- Skip Intro no longer stays away for the rest of the intro once its 5 seconds have run out: while you are still in
  the intro, it comes back whenever the player's controls show, and hides again with them.
- An episode's More Episodes row, and a movie's box set row, open with a whole card at their start, as after their
  arrows, also for an episode near the season's end. They opened with the page's own card in the very middle, which cut
  the card at the row's start in two.
- The picture at the top of Home, For You and Discover shows its upper part, as on Silo's web, where it was cut around
  its middle and took the heads off many pictures. With Hero size set to Full it runs over the whole width, as on the
  web.
- That picture is sharp on a wide window: Home and For You fetch it as wide as it is shown, where it was always 1280
  pixels wide.
- A Next Up card says Next Episode, as on Silo's web.
- Playback info names a Dolby Atmos track also when its title only holds a word such as "Atmospheric".
- A Continue Watching card's time left is rounded to the nearest minute, as on Silo's web and apps, where it could say a
  minute more.
- Playback no longer stops to buffer when your server or a proxy in front of it cuts the video connection now and then.
- A title's page shows where you stopped when you come back from the player, where Resume from kept the old time.
- In full screen the mouse cursor hides again after a few seconds, also where it rests at the edge of the screen, and
  also when the mouse lies still. It no longer comes back by itself, as it did a moment after the controls went or
  minutes into a pause: it stays hidden over the picture until you move the mouse or click. A click shows it with the
  controls, as a move does.
- With a TV remote, the arrows in the player go past the volume slider again on a display scaled above 100 %, such as a
  TV at 150 %. There focus stopped on the slider, every arrow changed the volume, and the buttons beside it (audio,
  subtitles and the rest) were out of reach.

## [0.3.1] - 2026-11-09

### Added

- **Volume stays:** the player remembers its volume and mute on this PC, for the next title and after a restart.
- **Window place:** Granary opens where you closed it, at the same size, maximized if it was.

### Fixed

- Playback no longer buffers without end when you press Play after a long pause.

## [0.3.0] - 2026-11-08

### Added

- **Player buttons:** Settings → Playback → Player buttons shows, hides and orders the player's buttons. A hidden
  button's keys are off too, except F11 and the minimized player's own Mute and volume keys.
- **When it ends:** the player shows the clock time the title ends, such as "Ends 22:41".
- **Stream dot:** a dot in the player's gear is green for Direct Play or Direct Stream and amber while your Silo server
  transcodes.
- **Sleep timer:** the player's Sleep button pauses after 5 to 60 minutes, or stops at the end of the episode or movie
  instead of playing the next one.
- **Audio sync offset:** moves the sound up to 5 seconds earlier or later, in Settings → Playback or the player's menu.
- **Chapter keys:** Ctrl+Right and Ctrl+Left jump between chapters.
- **Taskbar preview:** Play/Pause, and Previous and Next episode, in the preview of Granary's taskbar button.
- **Discord status:** Settings → Playback → This PC can show what you're watching in Discord.
- **Theme music:** a title's page can play its theme quietly (Settings → Title Pages), when your Silo server has one.
- **Title art and advisory age:** Settings → Title Pages chooses a title's logo or its name, and can show an advisory
  age such as "Common Sense 13+".
- **Spoilers:** Settings → Title Pages can blur the stills and hide the descriptions of episodes you haven't started.
- **Star ratings:** rate a movie or series from 1 to 5 stars on its page.
- **Box sets:** a film's page lists its box set, which has its own page and shows in Search.
- **Extras:** title pages show the featurettes, deleted scenes and other extras your Silo server has.
- **Missing and upcoming episodes:** a season marks missing episodes and lists the ones still to air.
- **Cast & Crew:** the row marks where the writers and the cast begin.
- **Watch Party from a title's page:** its ⋮ menu starts a party with that title and copies the invite.
- **Home's hero banner:** a Home row set as the hero banner on Silo's web slides through its titles at the top of Home.
- **Title preview switch:** Settings → Navigation & Cards can turn off the large title preview at the top of Home, For
  You and Discover. A hero banner set on Silo's web stays.

### Changed

- **Resume** starts exactly where you stopped instead of 7 seconds earlier. Settings → Playback → This PC → Rewind on
  resume brings a lead-in back.
- **Time left stays:** click the player's time to show the time left, and the player remembers it.
- **Player bar:** Audio and Subtitles sit side by side, and Audio has the sound-wave icon of Silo's web player.
- **More Episodes** shows the whole season, with the episode you're on marked Now Viewing.

### Fixed

- Granary takes your Silo server's accent colour and logo also when the server was out of reach at start, and
  remembers them. Without an accent set on the server it uses Silo's web light accent instead of red.
- The display no longer turns off while something plays.
- HDR and Dolby Vision films play directly on more graphics cards and servers.
- A TV remote works right after start and after picking a profile, its OK switches tabs and choices, and the mouse
  cursor hides over the picture while you use it.
- For You and Discover no longer keep an empty space or an old title where their preview was.
- A card you clicked no longer stays highlighted when you come back with the mouse's Back button.
- Saving mpv.conf or loading a preset no longer fails now and then.
- The Opacity boxes in Subtitle appearance and the badges in a card's right corners are no longer cut off.

## [0.2.1] - 2026-11-05

### Added

- **Still watching prompt:** Settings → Playback → This PC sets how many episodes auto-play in a row before Granary waits
  for you: 2 to 5, Unlimited, or a number of your own up to 20. The player's screen now says "Still watching?" when it
  waits.

### Changed

- Settings → Playback → This PC says that with a fixed Quality, your server can still convert a file, even with Direct
  play without hardware decoding on.

### Fixed

- Playback Info says "transcoded" when your Silo server re-encodes a video to HEVC, where it said "copy".

## [0.2.0] - 2026-11-04

### Added

- **Your own `mpv.conf`:** Settings → Playback → This PC. Edit it inside Granary, with the keyboard or a TV remote, or in
  your own editor. Presets keep configurations under a name, and Unload brings your own file back. A change applies from
  the next title, without a restart. Granary keeps the options it needs to show the video, a file with options that could
  send the stream's address elsewhere isn't used, and Settings and the log say why.
- **Choose what to play:** a movie's or episode's page has Version, Audio and Subs under its buttons, as on Silo's web
  app. Your audio and subtitle choices are remembered for the movie or the whole series.
- **Server logo:** the sidebar shows the logo your Silo server's admin set in place of the server's name, as on Silo's web
  app. Settings → Navigation & Cards → Sidebar → Server logo turns it off.
- **TV remote and keyboard:** the arrows move focus on every page, Back goes back a step at a time, and OK and the remote's
  Play button act on what has focus. In the player OK skips an intro or brings up the controls.
- **More filters** for libraries, Favorites, Watchlist, History and collections: several genres at once, decades, 4K, HDR,
  Dolby Vision, languages and Watch Status. Filters show as badges you can remove one by one, as on Silo's web app.
- **More sorts:** Latest Episode Air Date, Latest Episode Added, Content Rating, TMDB and Rotten Tomatoes ratings,
  Resolution, Bitrate, Progress, Date Viewed and Plays.
- **Direct play without hardware decoding:** Settings → Playback → This PC. Plays HEVC, VP9, AV1 and HDR files directly,
  decoded on the processor where your graphics card can't, rather than converted by your Silo server. Slower PCs can
  stutter, so it's off by default.
- The log says why a title is converted.

### Changed

- In the player, Up shows the controls and Down opens the audio menu, as on Silo's TV app. Settings → Playback → This PC →
  Up and Down in the player brings back the volume keys.
- The sorts are named as on Silo's web app: Date Added, Release Date, IMDb Rating and Duration.

### Fixed

- Switching quickly between sections and scrolling freezes the app less often and for shorter, most of all in a large
  window. Pages you left no longer stay in memory.

## [0.1.1] - 2026-11-01

### Added

- The player's seek bar shows which parts of the video are loaded, lighter on the timeline, as on Silo's web player.
- While the player switches quality, version or a track, or moves to a part the stream does not hold yet, a small
  loading ring shows at the bottom right until the new stream plays and the settings button shows "…" in place of the
  quality. The picture plays on meanwhile; once it stops for the new stream for more than half a second, the spinner in
  the middle shows too. Screen readers hear what the switch does ("Switching quality") once it has lasted half a second,
  also in the mini view and the minimized player.
- Full screen for the whole app: F11 (in a trailer too) or the button at the top right. In full screen the
  top right shows Exit full screen and Close.

### Changed

- The loading animation turns clockwise, at an even pace all the way round, instead of stopping at the G's opening.
- The player's spinner waits half a second before it shows, as on Silo's web, so short stalls no longer flash it. The
  settings button leaves the quality out in a narrow window.
- HDR and Dolby Vision files, 4K among them, play directly from the server when your graphics card decodes 10-bit
  video: Granary maps their picture onto your display itself, so the server sends the file as it is instead of
  converting it to SDR in a transcode.

### Fixed

- Minimizing or leaving the player no longer drops the app out of full screen, and the mini view goes back to full screen
  when it was opened from there.
- Back from full screen or the mini view, the window lands on a display, also when its own was unplugged meanwhile.
- Minimizing the player, bringing it back or switching full screen no longer flashes a corner of the picture for a
  moment.

## [0.1.0] - 2026-11-01

### Added

- Signing in to Silo servers with a password or a code on the phone, profiles with their PINs, and several servers to
  switch between.
- Silo servers on the local network show under "Found nearby" when you add a server, and their adverts give the
  local route at home another way in.
- Home, the libraries, Search with people and Request to add, For You, Calendar, Notifications, Favorites, Watchlist,
  History and Collections, in the look of Silo's web app. Search's Request to add shows TMDB's titles in one grid that
  reads on as you scroll.
- Requests: Discover, studios, networks and genres, the titles from TMDB with their seasons, your requests and the
  watchlist's titles not in the library yet. A title from TMDB can be requested straight from its card: Request shows
  in the middle of the poster under the pointer.
- The player, built on mpv: direct play and the server's streams, audio and subtitle tracks with their look, intro and
  credits skipping, the next episode, chapters, trickplay previews and a mini view.
- Settings for playback and subtitles, the servers, and About with Check for updates.
- Posters with your profile's badges, as on Silo's web, chosen under Settings → Navigation & Cards; Granary takes the
  server's accent colour.
- The sidebar's entries can be hidden and put in another order, for each profile, under Settings → Navigation & Cards.
- Posters in three sizes, Compact, Standard and Large, as many to a row as on Silo's web at the same window size, with
  their title and details, the title only, or nothing under them; under Settings → Navigation & Cards → Posters. On a
  wide or ultrawide window a grid takes more columns, so its posters stay the size they are in the rows.
- Installing and updating with Velopack: a setup without administrator rights, and updates in the background. With
  automatic updates turned off in Settings → About, Granary checks only when you ask and installs once you choose to.
- The player minimizes to a bar at the bottom of the window that keeps playing while you browse.
- An administrator's pause, stop and messages reach Granary's player.
- Admin: the server's Dashboard and Activity, with the streams playing now, for its administrators.
- History: Select titles and remove their watch data.
- Notifications: the Series view shows which series notify you and why, with search, reasons, sort and Mute.
- Libraries a profile hides on the web are hidden in Granary too, in the profile's order.
- Home and the unread count follow what happens on your other devices, live.
- Collections of your own: make a manual collection, name it, fill it from a search, put its titles in order, share it
  with the other profiles on your account, and delete it; and Add to Collection from a movie's or series' page.
- A person's page from cast, crew and Search: their photo, life, and the titles they're in.
- Smart collections: titles that match your rules, with a live preview of what they find.
- Filters on Favorites, Watchlist, History and a collection's page; a library keeps its sort and filters.
- Watch Party: open a room in which the host picks or everyone votes, share its code or invite link, and play, pause and
  seek together.
- Watch Party in the player: a panel with the room's code, its viewers and who controls playback, and for the host
  Invite, Allow Pause, Stop and End, as on Silo's web player.
- The keyboard's media keys and Windows' media overlay control the player: play and pause, skip, seek, and the previous
  and next episode, with the title and its poster shown; in a Watch Party they go to the room.
- Subtitle timing in the player: Sync to audio and Reset timing in the subtitle menu, each track's timing under its
  name, and a card that follows a sync until the new timing shows, as on Silo's web player.
- Home, For You and Requests' Discover open with a large picture of a title, its logo (or name), details and overview,
  and follow the card under the mouse or in focus; while you scroll it folds into a slim header that stays at the top.
  On a tall window, such as an ultrawide, the picture grows with it.
- Search shows the result under the mouse or in focus as a dark picture behind its title and search box.
- Title pages: the backdrop stays put behind a large logo, one line of facts, the overview and bigger
  buttons; Info shows the full details, cast, crew and files.
- Settings → Devices: see where your account is signed in and sign out any session, and see the devices your profile
  watches on, rename them, set them back to your profile settings, or forget them.
- Trailers play in Granary, in YouTube's own player over the title's page; full screen works, Esc and Back close a
  trailer even after a click into the video, and a trailer that YouTube won't play here offers "Open on YouTube". The
  minimized player pauses for it and stays paused, unless it plays a Watch Party.

### Security

- Signed updates: Granary installs an update only when its release is signed with Granary's own key and the download
  is the file the release signed, and the notes it shows for an update are the ones that file carries. Settings → About
  says when an update couldn't be verified, and Granary tries again later.
