# Changelog

All notable changes to Granary are listed here, newest first, as [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)
writes them. Granary follows [Semantic Versioning](https://semver.org/). The app shows this file in Settings → About, and a
release's section is what its update says it changes (docs/release.md).

## [Unreleased]

### Added

- **Apps:** when your Silo server has plugins with pages of their own, such as Movie Night, the sidebar lists them under
  Apps, as Silo's web does. A page opens right in Granary, and a title started from it plays in Granary's player.
- **Admin → Scheduled Tasks** shows the next run, progress and history of each task. Start or stop a run, inspect
  the metadata refresh queue and edit a schedule without overwriting another administrator's changes.
- **Admin → Insights** opens with live streams and subtitle jobs. Explore playback, problems, titles, libraries,
  viewers, devices, bandwidth and AI usage by time range, with details for individual viewers, titles and problem sessions.
  Switch between stream cards and a sortable table, inspect a chart, follow a title back to its viewers or pin
  a report to the dashboard. Library coverage uses a 0–100% scale. Problem reports follow the selected time zone.
- **Admin → Insights → Downloads** lists the files your Silo server sent outside a playback session: who asked, with which
  app, how much was sent and how fast. Playback speed finds apps that stream through the download feature.
- **Silo Direct** has a badge wherever admins see a stream or its history, and a filter that shows only those streams.
- App versions in the admin pages show the build too, such as “1.3.0 (31)”.
- **Admin → Logs** shows application events and audit changes as they arrive. Follow a playback session into
  its FFmpeg logs or browse earlier results with the same filters.
- **Auto read-ahead** in Settings → Playback → This PC sizes the buffer for the stream and your connection.
  The default is still 384 MB. Your mpv.conf takes precedence.
- **Admin → Devices** groups the server’s devices by user, platform or last update. Inspect connection limits
  and overrides, compare settings with profile defaults and change or reset them for one device.
- **Playback Info** explains why your server is transcoding when the plan gives a clear reason. Choose Copy to preview
  a technical summary without titles, addresses, file paths or personal identifiers, then Copy to put it on the clipboard.
- **Admin → Diagnostics** lists client reports, including reports retained while uploads are disabled. Filter the
  list, inspect a manifest, follow a playback session, save a bundle or confirm deletion.
- **Report an issue** from the player's More menu while streaming a movie or episode. The report includes the version
  playing and the time you opened the form, so the admins can find the problem.
- **Admin → Downloads** shows prepared storage across the server and its nodes, the preparation queue, cached files, device copies and clean-up history. You can edit node storage, manage jobs, release disk space or revoke downloads for a specific device and profile.
- **Shuffle** plays movies and episodes from a library, series, season or collection. Pick Another changes what
  plays next. Stop shuffling takes you back to the page you started from.
- **E-book reader** opens books and comics from their title pages. Resume across Silo clients, add bookmarks
  and notes, and use search, highlighting, typography controls and Windows voices for reflowable text.
- **AI subtitles** in the player's subtitle menu, where your Silo server offers them. Translate a subtitle or generate
  one from audio in the spoken language or another language. Keep watching while Silo works, then the new subtitle
  shows on the video.
- **Admin → Libraries** lets you add and edit libraries, check their server folders, scan one or all of them
  and follow the work. Catalog Health helps you correct unmatched titles, ambiguous folders and stale provider IDs.
- **Admin → Requests** lets you review requests for films and series, approve them, decline with a reason,
  or retry a failed delivery. Open a request to see its history and delivery targets.
- **Settings → Home Screen** lets each profile choose the rows on Home and its library pages. Add rows,
  reorder or hide them, change the hero and choose how Next Up works. Export a layout or preview one before importing it.
- **Issues** lets you follow problems you reported, reply to an administrator, mark a fix or reopen a report.
  Administrators can search the queue, reply to one reporter or everyone and resolve or dismiss an issue.
- **Live** in the sidebar shows what the channels of your Silo server's Live TV have on now, as cards, as shelves by collection
  or as a list. Search by channel or program, filter by program type, collection or group, mark favorites and hide
  collections you don't need. Details tells you about the program and what comes next. Times can follow your PC or a
  time zone you pick.
- **Full guide** on the Live page shows every channel's schedule in a grid, from two days ago to two weeks ahead. Jump to a time,
  color programs by type or channel, make the rows compact, and pick a program for its details. The player's new **Full guide**
  button opens it while your channel plays on at the bottom of the window.
- **Watch a channel** by clicking it, whether it is a live stream or made of your library's titles. Pause live TV or go back
  in it as far as your server keeps it, and return with **LIVE**. Page Up and Page Down, or your remote's channel keys, change
  the channel. The Live page offers the channel you watched last. Channels leave your history and Continue Watching alone.
- **Channels** in the player lists what every channel has on now while yours plays on beside it. Browse by favorites,
  collection or group, search by channel or program, or type a channel's number.
- **On Now on Home:** rows with what your favorite channels, a collection or a group have on now show among Home's rows, where
  your Silo server or your own Home Screen settings put them. Click a card to watch, or See all to open the Live page.
- Channels made of your library's titles show their **logo over the picture** when your Silo server has one set up for them, in the
  corner and at the times chosen there.
- **Settings → Playback → Live** sets the extra buffer that live channels start with, for a connection that stalls, and whether
  channels' logos show over the picture.
- **Show Next Up** in Settings → Playback can be turned off. An episode then plays to its end, and the player closes
  unless a shuffle goes on.
- **Episode counts on unstarted shows:** a new switch under Settings → Navigation & Cards → Badges shows how many episodes
  a series or season has on its poster before you start it. It is off by default.
- **Card badges** go on the sides of a poster too, and come in Silo's two new styles, Plate and Edge band. Settings →
  Navigation & Cards has Silo's new choices: size, shape, letters, shadow, colours and border for all badges, and the images
  your server's admin uploaded in place of a badge or its icon. A sample poster beside them shows each change. New badges: resolution,
  HDR and audio in one, and how much of a series or season your library has.
- **Badges your server's admin made**, such as "Top 250 #14", show on posters. Turn each on or off, move it, or give it another
  colour or image in Settings → Navigation & Cards.
- **Change server** in the profile menu, under Switch Profile, opens Settings → Servers. It shows once more than one
  server is saved.

### Changed

- **Half stars:** drag sideways across a title's stars to rate in half stars, as on Silo's web app. With a keyboard or a
  remote, press OK on a star again for its half and once more to remove the rating.
- **A–Z bar:** the letters beside a library stand straight on the page, without a panel behind them, as on Silo's web app.
- **Watched check on cards:** its size follows the picture, as on Silo's web app, so it no longer covers a small poster or
  gets lost on a large one, and so does the number of episodes left. A watched title in Continue Watching shows the check too.
- **Settings → Language & Subtitles** names the spoken language you have not chosen "Original language", as Silo does now:
  a title plays in the language it was made in. An older server plays the file's default track instead.
- The player asks for settings, title details and playback capabilities in parallel when starting a stream.
- Rapid arrow presses and repeated gamepad bumper jumps without chapters preview the destination and seek once.
- Posters and backdrops show as soon as they are downloaded, before they are saved for the next start. A slow or busy
  drive no longer holds them back.
- Pages ask your server over one shared HTTP/2 connection where it, or the proxy in front of it, offers one. The
  connection stays open while you read a page, so the next click needs no new one.
- Home asks your server for its rows sooner after a start or a sign-in.
- Granary starts faster, and pages open faster the first time: releases now come compiled for your PC instead of being
  compiled while they run. The download is about 20 MB larger for it.
- The player gets ready in the background once you have looked at a title for a second, so the first Play after a start
  rarely makes the window pause.
- **Playing Next** opens when Show Next Up says: 10 seconds to 2 minutes before an episode's end, or only at the end. The
  small Up Next card at the credits is gone, as on Silo's web app. So is the setting "start next at preview", which no Silo
  app follows any more.
- **The player's controls** look like Silo's new web player: larger buttons in groups, the title and times on the left, and
  labels beside Audio, Subtitles, Chapters and quality in a wide window. Exit sits beside Minimize, top left. Fill screen,
  Playback info, Edit markers, Mini view and Report an issue moved into a **More** menu. In a narrow window the volume,
  the sleep timer, Audio and Chapters go there too. The buttons still follow Settings → Playback → Player buttons.
- **The seek bar** is cut where chapters start, shows what has played in your accent colour and always shows where you are.
  Intro, recap, credits and preview have Silo's new colours.
- **The player's menus** are wider and easier to read. Playback speed is a row of buttons, and subtitle and audio delay sit
  on one line. The mouse wheel over the volume changes it.
- **Playing Next** looks like Silo's new screen. In a wide window the episode that ends keeps playing large on the left, and
  the next one stands beside it with its still, its description and an Auto-play switch. It says whether the next episode
  starts on its own, and On Deck shows each title's episode and the time left.
- **Series pages** follow Silo's web: pick a season from the pills under the series and go through its episodes in one row,
  with the episode to play next marked. Picking an episode shows it at the top of the same page, with "← Back to" the
  series. A season of more than 50 episodes comes in ranges, with a search by number, title or date ("/"). "…" opens the
  season's own details, with Mark Season Watched, Download season, its cast and its crew. Season cards, season pages and
  More Episodes are gone.
- **Missing and upcoming episodes** look as in Silo's web: with a picture, an amber frame and the date for a missing one, and
  "Airs – …" with the days left for one still to air, specials included. More than three missing in a row are one card that
  opens in place. Where your server allows it, a missing episode has Request for its season, or Notify me when someone else
  already asked. An older server shows the cards without Request, by its calendar.
- **Card badges:** the top right corner of a poster belongs to the watched check. A badge you had there is now on the right
  side. Long badges beside the check stay readable instead of ending in "…".
- **Profile pictures:** the profile editor offers every picture your Silo server has, 72 today instead of 40, and pictures
  it adds later show without an update. The one you picked has a ring and a check, as on Silo's web app.
- **Admin and Settings** look closer to Silo's web app: the same sidebar, font and badges, and a soft glow of your server's
  accent color along the top of the admin pages.
- Every page now opens with the same heading, as on Silo's web: the title at one size and height, one line under it and the
  page's buttons at the right. Favorites, Watchlist and History show their count under the title.
  Notifications, issues and settings start at the page's left margin instead of being centred. The Calendar stays as it was.
- A collection's page opens as on Silo's web: its backdrop from edge to edge behind a large name, its description, whose it
  is when another profile shares it, and Shuffle, Edit and ⋯ at the right. The count stands after the menus.
- **Collections** is now one wall of posters across the page, as on Silo's web. Pills above it show all collections, yours,
  the shared ones, the server's or one library's, each with its count.

### Fixed

- **A title's buttons** go on a second line in a narrow window. The stars and "…" were cut off at its edge.
- **Settings** can be read in a narrow window. A section's title goes above its settings, and a control under its text
  where both don't fit side by side. Texts were squeezed to one letter per line, and some choices were cut off.
- **Home's featured banner:** the slide counter no longer covers **More Info** in a narrow window.
- **Admin pages** can be read in a narrow window. The tables of Users, Invitations, Invite Codes and Diagnostics scroll
  sideways instead of cutting their headings, a stream in Activity shows its title and user again, and the search
  boxes of Libraries and Downloads are as wide as their hint where the window has the room.
- **Admin → Insights:** the columns of a table stand under their headings. Each row had widths of its own, most visibly
  in the playback history.
- **Admin → Libraries:** a dialog's X is as large as in the other dialogs.
- **Star ratings** are right again on a Silo server since mid-November 2026, whose ratings go from 1 to 10. Five stars
  were saved as two and a half, and a rating of three stars or more showed as none. If you rated titles in Granary
  since your server's update, check them: they were saved at half their stars.
- **Card badges:** changing a badge in Granary no longer removes what you set for badges in Silo's web app: your own look,
  uploaded images and badges newer than Granary.
- **Card badges:** when your badges cannot be read, the keyboard can no longer change them and save the server's badges
  over your own.
- **Search and other text fields:** the text stands in the middle of its box, no longer too high.
- **Sidebars:** the scroll bar shows only while the mouse is over the sidebar, as on Silo's web. It used to stay for
  seconds after the mouse had left.
- **Next title:** a title no longer stays unopened when the one before ends or fails at the very moment it starts.
- Closing a download after a read error in the credits keeps your place and no longer marks the title watched.
- If your PC sends progress while a download opens, an older server reply can no longer take you back.
- Downloads start at the position sent by your phone, without rewinding.
- Retry continues where a download broke off, even if you originally chose Start over.
- Switching titles while subtitle brightness changes are saving keeps the last change.
- When a search expires while you scroll, the overview and the full results now show the same refreshed titles.
- **Player controls** release focus when they fade after a click or tap. Holding Back keeps them hidden.
- **Game controller** input held in a playback menu can no longer move the selection, scrub or change the volume
  when you close it. A pending seek is cancelled when the stream becomes unavailable.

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
