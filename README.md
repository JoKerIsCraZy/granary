<div align="center">

<img src="src/Granary.App/Assets/Logo/granary-icon.svg" alt="Granary" width="112" height="112">

# Granary

A unofficial native Windows client for [Silo Server](https://siloserver.org), the self-hosted media server.

[![CI](https://github.com/JoKeRIsCraZy/granary/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/JoKeRIsCraZy/granary/actions/workflows/ci.yml)
[![Latest release](https://img.shields.io/github/v/release/JoKeRIsCraZy/granary?sort=semver)](https://github.com/JoKeRIsCraZy/granary/releases/latest)
[![Release date](https://img.shields.io/github/release-date/JoKeRIsCraZy/granary)](https://github.com/JoKeRIsCraZy/granary/releases)
[![License: AGPL-3.0-or-later](https://img.shields.io/badge/license-AGPL--3.0--or--later-blue)](LICENSE)
[![Windows 10 (2004+) and 11, x64](https://img.shields.io/badge/platform-Windows%2010%20%282004%2B%29%20%7C%2011%20x64-0078D6)](#requirements)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![WinUI 3](https://img.shields.io/badge/WinUI-3-0078D4)](https://learn.microsoft.com/windows/apps/winui/winui3/)

[Website](https://jokeriscrazy.github.io/granary/) · [Download](https://github.com/JoKeRIsCraZy/granary/releases/latest) · [Build from source](#building-from-source) · [Docs](#documentation) ·
[Contributing](CONTRIBUTING.md) · [Changelog](CHANGELOG.md) · [Security](SECURITY.md)

<sub>Granary is an independent project. It is not made, endorsed or supported by Silo Media L.L.C. "Silo" is a
trademark of Silo Media L.L.C.; Granary uses the name only to say which server it works with, as Silo's
[trademark policy](https://github.com/Silo-Server/siloserver.org/blob/main/TRADEMARK.md) allows.</sub>

</div>

Granary is built with C# / .NET 10, WinUI 3 (Windows App SDK) and libmpv. It plays as much as possible with
Direct Play, so the server rarely has to transcode. Its look follows Silo's web app and its behaviour follows
Silo's Android and Apple apps.

**Status:** early development. New versions come often; the [changelog](CHANGELOG.md) says what each one brings.

## Screenshots

![Home: a featured title with its logo and picture, then Continue Watching and Trending This Week](docs/screenshots/home.jpg)

| | |
|---|---|
| ![A movie's title page with Play, Mark Watched, Info, Favorite, a star rating, the audio and subtitle menus, and trailers](docs/screenshots/title.jpg) | ![A series' page with its season pills and the first season's episodes](docs/screenshots/series.jpg) |
| ![A movie library's poster grid, sorted by IMDb rating](docs/screenshots/library.jpg) | ![For You: personalized rows under a hero, with the taste profile](docs/screenshots/foryou.jpg) |
| ![The calendar's week with the episodes and movies of each day](docs/screenshots/calendar.jpg) | ![The player with the seek bar, skip buttons, volume, sleep timer and the player's menus](docs/screenshots/player.jpg) |

<sub>The player shows [Sintel](https://durian.blender.org), © Blender Foundation, under
[CC BY 3.0](https://creativecommons.org/licenses/by/3.0/). Posters and pictures come from the server the
screenshots were taken on.</sub>

## Features

- **Servers and sign-in:** password or a code approved on another device (with a QR code), household profiles
  with their PINs, and several servers to switch between. On the same network Granary talks to the server
  over its LAN address (the server's pinned local route), and media goes through the server's proxy nodes
  where the server says so.
- **Browsing:** Home with its rows, each library as rows, a poster grid with an A–Z bar, or collections,
  title pages for movies, series, seasons and episodes, Search including people, For You, and a Calendar of
  airings. Shuffle plays random picks from a library, series, season or collection.
- **Live TV:** watch, pause and rewind your server's channels, with a full guide, favorite channels, a channel list in
  the player and On Now rows on Home.
- **Reading** opens EPUB, FictionBook (FB2 or FBZ), PDF, CBZ and CBR files, and Kindle books when the server
  converts them to EPUB. The reader follows the active profile's position, notes and settings. Text chapters
  support search, highlighting, reading profiles and read-aloud. PDFs and comics use a zoomable page view.
- **Your lists:** Favorites, Watchlist and History (with Select to remove watch data), your own collections
  and the server's, and the Notifications inbox with which series notify you, Mute per series and the
  preferences.
- **Issues** lets you follow your reports and reply to administrators. Administrators can search reported problems,
  reply to one reporter or everyone and resolve, dismiss or reopen issues.
- **Requests:** Discover rows, studios, networks and genres, titles from TMDB with their seasons, Request to add
  from Search, your requests with their progress, and the watchlist's titles not in the library yet.
- **Apps:** the pages your server's plugins bring, such as Movie Night, listed in the sidebar and opened in Granary.
- **Player:** Direct Play and the server's streams, audio and subtitle tracks (including adding subtitles,
  AI translation and transcription where available, and subtitle appearance), intro and credits skipping and marker
  editing, the next episode, chapters, previews on the seek bar, playback info, a mini view (picture in picture)
  and a bar the player minimizes to. An administrator's pause, stop and messages reach the player.
- **Settings:** customize Home and library rows per profile, transfer a layout, choose Next Up and hide watched items.
  Settings also include playback, language and subtitles, card badges and the sidebar's entries per profile, the app's
  language, servers and downloads. Granary takes the server's accent colour.
- **About Granary** is just below your profile in the main sidebar. Check for updates, see what's new or open the logs.
- **Library administration** lets administrators manage server folders, run scans and correct catalog matches.
- **Languages:** English, Spanish, German, French, Brazilian Portuguese, Japanese and Simplified Chinese, in the
  translations of Silo's web and apps where they have the text, chosen per profile or from Windows' languages.
- **Admin** (for a server's administrators): the Dashboard, Activity with the streams playing now,
  Insights with live stream cards and tables, interactive playback and usage charts, dashboard pins, media requests, reported issues and Users.

- **Scheduled Tasks** lets an administrator run or stop server tasks, inspect their history and change their schedules.

Profiles hide libraries the same way they do on the web. The full description of each screen is in
[docs/ui-design.md](docs/ui-design.md).

## Requirements

- Windows 10 version 2004 (build 19041) or later, or Windows 11, on x64
- A server running Silo Server
- Microsoft's [WebP Image Extensions](https://apps.microsoft.com/detail/9pg2dk419drg) for posters and backdrops: Silo
  sends its artwork as WebP. They come with Windows 10 and 11 where the Microsoft Store is installed. Elsewhere
  (Windows LTSC, Windows Server, Windows Sandbox, a system whose Store apps were removed) install them with
  `winget install --id 9PG2DK419DRG --source msstore` where winget is available. Without them Granary shows only
  blurred placeholders.

## Install

Granary ships as a per-user setup (no administrator rights) and as a portable zip. Both update
themselves in the background with [Velopack](https://velopack.io), unless automatic updates are turned off in
About Granary. The packages are on the
[releases page](https://github.com/JoKeRIsCraZy/granary/releases/latest).
[docs/release.md](docs/release.md) describes what a release contains and how updates work.

## Building from source

You need the .NET 10 SDK (`global.json` pins the version) and PowerShell. No Visual Studio is needed; the
`dotnet` CLI builds everything. VS Code users get tasks and launch configurations in `.vscode/`.

```powershell
./scripts/fetch-native.ps1                                     # libmpv into native/libmpv; see the note below
dotnet build Granary.slnx
dotnet test --solution Granary.slnx
dotnet run --project src/Granary.App
```

**libmpv:** `native.lock.json` pins one libmpv build by URL and SHA-256, and `scripts/fetch-native.ps1` puts it
into `native/libmpv` after checking the hash. The URL is this repository's own mirror of the official mpv CI build,
next to the mpv and FFmpeg sources it was built from, because upstream replaces that asset on every mpv update. A
monthly workflow proposes newer builds, and with them the FFmpeg compiled into libmpv, as pull requests. With
a copy of the archive at hand, pass it with `-ZipPath` instead; the script still checks the hash. Without libmpv
everything builds (the app build warns) and the tests run, with the libmpv integration tests skipped, but playback
fails at runtime.

The app is x64 only. To build only the app project, pass the platform:
`dotnet build src/Granary.App/Granary.App.csproj -p:Platform=x64`. Warnings fail the build
(`TreatWarningsAsErrors` in `Directory.Build.props`).

For development:

- `--play <file or URL>` plays a video without a server:
  `dotnet run --project src/Granary.App -- --play C:\Videos\sample.mkv`.
- `--play-item <content id>` plays a title of the signed-in server.
- `--no-activate` (debug builds) shows the window behind the others without activating it, for a test run that must
  not take the keyboard or the screen from whoever is at the PC.
- `--page <route> [parameter]` (debug builds) starts on that page, such as `--page Calendar`.
- `--remote` (debug builds) shows a TV remote and a game controller on screen beside the window, to try Granary
  without them; VS Code's "Granary: with TV remote" starts it.
- `--language <tag>` (debug builds) shows Granary's texts in another of the languages it ships, such as `de`, to check
  translated texts; `ar` shows Arabic, which is not offered yet, left to right.
- Set `GRANARY_DATA_DIR` to an empty folder to keep servers, sign-ins, cache and logs out of your own
  `%LOCALAPPDATA%\Granary`, for example when you run a second copy.

Coverage: `dotnet test --solution Granary.slnx --coverage --coverage-settings tests/coverage.config`.

## Project layout

```
src/Granary.Core     API client, sign-in and sessions, playback logic, view models (no UI dependency)
src/Granary.Player   libmpv interop and the playback engine
src/Granary.App      the WinUI 3 app: windows, pages, controls, platform services
tests/Granary.Tests  unit tests and libmpv integration tests
spike/               the phase 1 libmpv-in-WinUI spike (outside the product build)
scripts/             native dependency, release packing, and screenshot / debug-output helpers
docs/                architecture, API contract, UI design, releases
```

## Documentation

- [docs/architecture.md](docs/architecture.md): projects, layers, threading, security and the decisions
  behind them
- [docs/api-contract.md](docs/api-contract.md): the Silo API as Granary uses it
- [docs/ui-design.md](docs/ui-design.md): the look and every screen
- [docs/release.md](docs/release.md): the installer, updates and how to make a release
- [spike/README.md](spike/README.md): how libmpv video gets into WinUI 3, with measurements
- [CHANGELOG.md](CHANGELOG.md): what changed

## Contributing

Read [CONTRIBUTING.md](CONTRIBUTING.md) first. Coding agents also read [AGENTS.md](AGENTS.md). Report security
problems privately as [SECURITY.md](SECURITY.md) describes, not in a public issue.

## License

AGPL-3.0-or-later with a platform library exception, like the Silo repositories; see [LICENSE](LICENSE) and
[PLATFORM-EXCEPTION.md](PLATFORM-EXCEPTION.md). The exception lets Granary ship with platform SDKs such as the
Windows App SDK. Parts of Granary are adapted from Silo's web, Android and Apple clients (Copyright (C) 2026 Silo
Media L.L.C. and contributors, AGPL-3.0-or-later with the same exception). Those parts, and the third-party components with their licenses, are listed in
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md). Silo's name and logo are not covered by the AGPL; Granary
shows Silo's mark only to refer to Silo.

## Acknowledgements

- [Silo](https://github.com/Silo-Server): the server Granary talks to, and the web, Android and Apple apps
  whose look and behaviour it follows.
- [mpv](https://mpv.io) and [FFmpeg](https://ffmpeg.org), which play the media.
- [Windows App SDK](https://github.com/microsoft/WindowsAppSDK),
  [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet), [Velopack](https://velopack.io),
  [QRCoder](https://github.com/codebude/QRCoder), [ThumbHash](https://github.com/evanw/thumbhash) and
  [Plus Jakarta Sans](https://github.com/tokotype/PlusJakartaSans).
