# Architecture

Granary is a native Windows client for Silo. This document describes how the code is organized and
the decisions behind it. The API it talks to is described in [api-contract.md](api-contract.md).

## Projects

```
src/Granary.Core     net10.0                       API client, auth, models, repositories, view models
src/Granary.Player   net10.0                       libmpv interop and the playback engine
src/Granary.App      net10.0-windows10.0.22621.0   WinUI 3 shell: windows, pages, controls, platform services
tests/Granary.Tests  net10.0-windows               unit tests and libmpv integration tests
spike/               Phase 1 spike (outside the product build)
```

Dependencies point inward only: `App → Player → Core`, and `App → Core`.

- **Core** has no UI dependency. View models use CommunityToolkit.Mvvm, which is UI-agnostic, so a
  later Avalonia front end could reuse Core unchanged (the role `shared` plays in the Android client).
  Core defines the ports the other layers implement: `IPlaybackEngine`, `IUiDispatcher`,
  `INavigationService`, `ISecretStore`, `ISystemMediaControls` for Windows' media keys and their overlay
  (`PlayerSystemMedia` decides what they show and maps their buttons to the player's commands; the App's
  `WindowsMediaControls` drives the main window's System Media Transport Controls), `IRichPresence` for Discord's
  status (see Discord status), and `IKeepAwake`, which keeps the display on while a title loads, plays or buffers
  (`PlayerKeepAwake`, made and disposed with `PlayerSystemMedia` by the player page, follows Android's player: not while
  paused, and only the system for sound without a picture, and asks again with the player's next change when Windows
  refused; mpv's `stop-screensaver` asks Windows only from a window of its own, which composition mode has not). The
  App's `WindowsKeepAwake` holds Windows' power requests (`PowerCreateRequest`, made once per reason and reused, then
  `PowerSetRequest` and `PowerClearRequest`), as Core's `KeepAwakeRequests` lays them out: the new ones set before the
  old ones are cleared, so nothing lapses. `powercfg /requests` then shows `Granary.exe` with "Playing video" under
  DISPLAY and SYSTEM, or with "Playing audio" under EXECUTION and SYSTEM. A request belongs to its object, not to a
  thread; a lock keeps the state whole if a call came from another thread. Should Windows make no request object, it
  falls back on `SetThreadExecutionState` (`ExecutionStateFlags`), which belongs to the calling thread, the UI's.
  `IThemeAudioOutput` plays title pages' theme music (see Theme music).
  For downloads (see Downloads): `IDiskSpace`, the free space where they go, which the App's `WindowsDiskSpace` reads with
  `GetDiskFreeSpaceExW` on the folder or its nearest parent that exists, network shares included (Core's own
  `DriveInfoDiskSpace` knows only lettered drives); and `INetworkLink.Changed`, which the App's `WindowsNetworkLink` raises
  with Windows' `NetworkStatusChanged`, joined with the first handler and left with the last, so the queue hears when the
  connection turns metered; `IFolderPicker` for Settings → Downloads' Change, which the App's `WindowsFolderPicker`
  answers with the Windows App SDK's `FolderPicker` over the main window (null when cancelled, or when it could not open);
  and `IDownloadOptionsDialog`, a title's download dialog, which the App's `DownloadOptionsDialog` shows as a
  `ContentDialog` over the main window, one at a time.
  `IRemoteListener`, `IServiceAdvertiser` and `ILanAddressSource` give the phone remote its one listening socket, its
  DNS-SD advertisement and the PC's LAN address; Core's stand-ins listen on nothing, advertise nothing and know no
  address, and the App's `TcpRemoteListener`, `DnssdServiceAdvertiser` and `LanAddressSource` replace them (see Phone
  remote, Windows).
  `IReleaseFiles` gives `SignedReleaseVerifier` a release's SHA256SUMS and its signature, and the package on disk to
  hash and read; Core's own `HttpReleaseFiles` implements it, and the tests fake it (docs/release.md, "Signed
  releases").
- **Player** implements `IPlaybackEngine` on libmpv and exposes the video side as
  `ICompositionVideoOutput`. It has no WinUI dependency either; the only Windows-specific code is the
  DXGI call in `Interop/DxgiSwapChain.cs`.
- **App** is the composition root (`App.xaml.cs`) and holds everything that needs WinUI: pages,
  `MpvVideoHost`, the DispatcherQueue-based dispatcher, the navigation service, and the file logger.

## Video

mpv renders with its own d3d11 backend in composition mode (`d3d11-output-mode=composition`). The
engine reads the swap chain from the `display-swapchain` property; `MpvVideoHost` sets it on a XAML
`SwapChainPanel`, reports the panel size in physical pixels (`d3d11-composition-size`) and applies the
inverse DPI scale. XAML controls draw over the video. The comparison with the render API and a child
HWND is in [spike/README.md](../spike/README.md).

While the player's cursor is hidden, an invisible child window of the main window lies over the picture (`CursorShield`;
docs/ui-design.md, Player): over WinUI content a hidden cursor does not hold (microsoft-ui-xaml issue 11942), while over
a plain window Windows asks its owner for the cursor each time. The class has no WinUI in it and is tested with real
windows and messages (`CursorShieldTests`); the page hands on what happens on the shield (`PlayerPage.Shield.cs`).

The panel shows the last presented picture unscaled, from its top-left corner, and mpv resizes its
buffers a little after the panel on its own thread. After a jump in size (the player minimized to its
bar or brought back, full screen, its place on the Playing Next screen), `MpvVideoHost` therefore hides the picture
in the layout pass that gives the panel its new size, and passes the new size to mpv only once the desktop
compositor has drawn that frame (`DwmFlush`, twice): the hidden panel and mpv's pictures reach the compositor
separately, and a heavy frame could otherwise arrive after mpv's first picture at the new size. It shows the picture again once mpv has presented
after its buffer took that size, or has presented nothing for 100 ms since (paused), and after 300 ms
at the latest (`CompositionResizeGate`, which reads the buffer size and the present count from DXGI).
Small steps, as while the window's edge is dragged, are passed on at once and keep the picture.

Because there is no window, mpv cannot query the monitor: Granary tells it whether the monitor is in HDR (HDR output,
below). On an SDR monitor, and for SDR titles, the output is SDR, and mpv tone-maps HDR and Dolby Vision originals onto it.
Where the GPU decodes the codec of the title's HDR files at 10 bits, Granary claims
that on direct play (`client_managed_dynamic_range_v1`, docs/api-contract.md 13.2), so the server sends HDR files
as they are instead of tone-mapping them in a transcode. `PlaybackStarter` builds the report for the files a start
may get, again when the viewer switches files in the player and after the server was reinstalled. Where the server
takes software decoders (`software_video_decode_v1`), the report attests the decoders at `platform_attested`: the GPU's
D3D11VA codecs with their probed bit depths and FFmpeg's from the pinned libmpv build (`PlaybackReportBuilder.Decoders`),
so servers that trust only probed evidence with Matroska still play MKV files directly.

### Ahead of the first Play

Loading libmpv, starting it with its d3d11 output, and asking the graphics card what it decodes (`MpvDeviceProbe`) happen
once per run, and the first Play used to wait for them, for the first two on the UI thread. `PlaybackWarmUp` (Core) does
them in the background a second after the first page a title is played from opens (a title, a box set, the downloads, a
Watch Party room); the window tells it each route. The container makes the engine once, so a Play that comes first makes
it as before and one that comes meanwhile waits only for the rest. Browsing alone starts no mpv and takes none of its
memory, and nothing that goes wrong with mpv or a driver can keep Granary from starting. A step that fails is logged and
left to the Play, which meets the same failure and says so.

### HDR output

An HDR title (HDR10, HLG, Dolby Vision) on a monitor with Windows HDR ("Use HDR") on is output as HDR: PQ/BT.2020 with the
monitor's peak. Everything else plays exactly as before.

- **Who switches the swap chain.** mpv makes the composition swap chain itself, and gpu-next hands it to libplacebo
  (mpv's `video/out/gpu_next/context.c`). Granary never makes or changes it. In composition mode mpv's d3d11 context
  reports no target colour space (`video/out/d3d11/context.c`, `d3d11_target_color_space`), so `target-colorspace-hint=auto`
  gives no hint, and libplacebo keeps the swap chain in sRGB. With `target-colorspace-hint=yes`, mpv hints the title's
  colour space (`video/out/vo_gpu_next.c`, "Assume HDR is supported"). libplacebo then sets the swap chain's colour space
  with `SetColorSpace1(DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020)` and `SetHDRMetaData` (libplacebo's
  `src/d3d11/swapchain.c`). Its buffers are `R10G10B10A2` in SDR already, so the format stays; libplacebo would change it
  with `ResizeBuffers` at the same size. Turned off again, the hint is sRGB's, and the swap chain goes back. None of this
  makes a new swap chain or a new video output. mpv's own resizes keep the format (`ResizeBuffers` with
  `DXGI_FORMAT_UNKNOWN`), and `CompositionResizeGate` reads only the size and the present count.
- **Per title.** Granary sets `target-colorspace-hint=yes` and `target-peak=<monitor peak>` only while an HDR title plays
  on a monitor in HDR (`HdrOutput`). Otherwise both stay at mpv's `auto`, today's output. A title is HDR when mpv decodes it
  as PQ or HLG, or as Dolby Vision (`video-params/gamma`, `video-params/colormatrix`). SDR titles never switch:
  `target-peak` on one would have libplacebo take the SDR target for a bright display and dim the picture
  (`pl_color_space_is_hdr`). They stay in the sRGB swap chain, which Windows composes at its SDR white level, like the rest
  of the app. mpv takes both options while it plays, from the next frame (`update_options`), paused too. Each title starts
  from `auto` before `loadfile`, so an SDR title after an HDR one never draws under the HDR one's peak. An HDR title can
  show its first picture or two in SDR before mpv names its colour. A new mpv (a changed mpv.conf, FailClosed) starts from
  `auto` too. While it starts, HDR options wait (`HoldHdr`): a monitor change then reaches it only after the start, or the
  mpv before if the start fails, so no option is left in it that Granary does not know it set.
- **The peak** is the monitor's `MaxLuminanceInNits`, rounded and capped at mpv's 10000. A peak of 203 nits (libplacebo's
  SDR white) or less, or none, leaves `target-peak` at `auto`: mpv then passes the title's own metadata, and the monitor
  tone-maps.
- **The monitor.** `MpvVideoHost` watches the window's monitor (`DisplayColorWatcher`) with the Windows App SDK's
  `DisplayInformation.CreateForWindowId` and `GetAdvancedColorInfo()` (`CurrentAdvancedColorKind == HighDynamicRange`,
  `MaxLuminanceInNits`). It reads them again on `AdvancedColorInfoChanged` (HDR turned on or off, another monitor) and when
  the window moves, and passes them to the engine (`ICompositionVideoOutput.SetDisplayColor`). If Windows cannot say, the
  monitor counts as SDR. The engine logs the monitor (`The player's monitor: HDR on, peak 1000 nits`).
- **Read back.** After each switch on, the engine reads what mpv renders (`video-target-params/gamma`). PQ logs
  `HDR output: on, peak … nits`. A picture drawn while playing that is not PQ means the swap chain did not take HDR (no PQ
  support on the driver, a failed `ResizeBuffers`). Both options then go back to `auto`, the log says so, and the title
  plays in SDR, until the monitor or the title changes. Nothing drawn yet, or paused, is looked at again after 3 s.
- **Subtitles on an HDR title** are drawn at mpv's reference white (203 nits), not at Windows' SDR white level, because
  mpv cannot read it without a window. Image subtitles (PGS, VobSub, DVB) are drawn at mpv's `image-subs-hdr-peak`
  instead, 1000 nits unless the viewer's mpv.conf says otherwise.
- **Subtitle brightness** (`playback.subtitle_brightness`, `SubtitleBrightness`; docs/api-contract.md 6.6): a percentage
  for SDR, for HDR and for Dolby Vision, and the engine dims by the one of the range that goes out: HDR while HDR
  output is on, SDR otherwise, also for an HDR title tone-mapped onto an SDR monitor. The engine owns that range and
  says it in every snapshot (`PlaybackSnapshot.SubtitleRange`), with one raised for each change, paused too, which is
  what the player's panel shows. The output is never Dolby Vision: mpv maps such a title to PQ and it goes out as HDR10, so the HDR value
  applies to it, as Silo's Android client picks the range its display shows; the Dolby Vision value is kept for the
  profile's other devices. Queued changes follow the profile across a title change. A late save cannot change
  the new title's picture. What is dimmed, and how (`MpvPlaybackEngine.SubtitleBrightness.cs`):
  - **Text subtitles** (those Granary styles): the red, green and blue of the look's colours are scaled and their alpha
    kept (`SubtitleOptions`), as the clients dim a caption, in SDR and HDR alike.
  - **Image subtitles**, only while HDR goes out: `image-subs-hdr-peak`, the level in nits mpv draws their white at on an
    HDR title (mpv's `DOCS/man/options.rst`; `video/out/gpu_next/video.c`, `bgra_overlay_color`), is lowered from where
    that white shows (mpv's level, or the monitor's peak below it) by the percentage to the power of 2.2, which is what
    scaling a colour's encoded values does to its light (`HdrOutput.ImageSubtitlePeak`): 50 % of 1000 nits is 218 nits.
    At 100 %, when HDR output ends and for a new mpv, mpv's own level is back. An mpv.conf that sets the option keeps it.
    On an SDR picture mpv has no brightness for image subtitles, so the SDR value leaves them as they are.
  - **Styled ASS** keeps its own colours, as it keeps its own look, and subtitles the server burns into the picture
    cannot be dimmed here at all.
  A server without the setting leaves everything at 100 %: no option is touched.
- **Tests** (`MpvHdrOutputTests`) play libavfilter's test picture tagged PQ/BT.2020 (`av://lavfi:testsrc2,…,setparams=…`)
  with the real libmpv. One test renders into mpv's real composition swap chain, which is shown nowhere: it becomes
  `R10G10B10A2` with a PQ target and goes back when the monitor leaves HDR. On an adapter whose swap chain refuses PQ, the
  test skips itself.

## Your own mpv.conf

Settings → Playback → This PC opens `mpv.conf` in the data directory's `mpv` folder (`MpvConfigFolder`,
`%LOCALAPPDATA%\Granary\mpv`), made with comments only when it is missing. mpv reads the file itself, so mpv's own
syntax holds: profiles, `profile-cond` (mpv's built-in `auto_profiles.lua`), `include`, and `~~/` for the folder
(`glsl-shaders=~~/shaders/…`). The file is the viewer's own and trusted as mpv trusts it, within the limits below.
Without it, mpv starts exactly as before: the same options in the same order (`MpvOwnOptions.Core`), `config=no`
(libmpv's default), and its log asked for after the start. An `audio-delay` in the file stays as long as the audio sync
offset is 0 and nothing in this run gave the engine another (`MpvPlaybackEngine.SetAudioDelay`); after that Granary's
value holds, 0 included.

**Start order** (`MpvPlaybackEngine.Start.cs`). Found with libmpv v0.41.0-dev (`player/main.c`, `mp_initialize`;
`player/loadfile.c`, `play_current_file`) and checked in a spike and in `MpvUserConfigTests`:

- With `config=yes` and `config-dir=<folder>`, mpv reads `mpv.conf` inside `mpv_initialize`, after every option set
  before it, so the file overrides them. `~~/` needs this: with `config=no` it resolves to nothing, so loading the file
  through `mpv_load_config_file`, `include` or the `load-config-file` command instead would lose it, and with
  `config=yes` mpv reads the file anyway.
- mpv acts on the file at once: its core thread leaves `mpv_initialize` straight into idle mode and makes the video
  output there, before any call after `mpv_initialize` can run. In the spike, `vo=gpu` in the file made a `gpu` output
  first, which setting `vo` back after the start replaced with a second one (a new swap chain); `idle=no` shut mpv down
  before the first call after the start. Setting Granary's options back after the start is therefore not enough.
- mpv applies the `pseudo-gui` profile right after the config files, inside `mpv_initialize`, over them, when
  `player-operation-mode=pseudo-gui` (an option client.h lists for setting before `mpv_initialize`). Granary puts its own
  options into that profile before the start, as config text through `mpv_load_config_file` with mpv's `memory://`.
  They win before scripts load, before the video output is made and before idle mode is decided: one `gpu-next` output
  in composition mode from the start, whatever the file says. The built-in `builtin-pseudo-gui` profile that comes with
  this mode sets only what Granary sets too (`force-window`, `idle`) or never uses (a screenshot folder).
- Three things in a file would undo that, and such a file is refused: mpv starts without it and the log says why.
  `player-operation-mode` set to anything but `pseudo-gui` turns the profile off. A `[pseudo-gui]` section of the file
  joins Granary's profile after Granary's entries (mpv adds a section's options to the profile of that name), so one
  that sets one of Granary's options to another value wins over it. And some options a file may not set anywhere, at
  the top, in any profile (`[pseudo-gui]`, `protocol.*`, `extension.*`, conditional ones) or in an include
  (`MpvOwnOptions.Refused`): mpv acts on each as soon as it is set, before any set-back. A looping profile that set
  `log-file` while a title played had mpv write its log, the stream's address among it, before Granary set it back
  (one test run in five, and once in ten live runs). These are the options that write the stream's address or its
  content out (`log-file`, `dump-stats`, `watch-later-dir`, `write-filename-in-watch-later-config`,
  `save-watch-history`, `watch-history-path`, `stream-record`, `stream-dump`, `demuxer-cache-dir`, `cache-on-disk`,
  `ao-pcm-file`, `vo-image-outdir`), send it through a proxy (`http-proxy`, `stream-lavf-o`, `demuxer-lavf-o`), hand it
  to other programs, scripts or commands (`input-ipc-server`, `input-ipc-client`, `scripts` and `script`,
  `load-scripts`, `input-commands`, `ytdl`, which runs a downloader with it), read key bindings (`input-conf`), or make
  mpv Windows' player for media files (`register`, `unregister`). A value that is Granary's own or mpv's default
  (`log-file=`, `load-scripts=no`) is no reason. Screenshots are left to the file: with no bindings, commands or
  scripts nothing can take one. The shader and ICC caches are left too: they hold compiled shaders, nothing of the
  stream.
- Granary reads the file before the start by mpv's rules (`MpvConfigText.Scan`), its includes too, the way mpv finds
  them: `~~/` is the folder, `~/` the user's home, any other relative path is opened from the working directory, and
  an include's own options count in the profile it stands in. A missing include is passed over, as mpv does. Includes
  that include each other are refused: libmpv v0.41 reads them over and over inside `mpv_initialize` and never starts
  (a test hung on it before the check). So are includes nested deeper than 8 (mpv's own limit), one Granary cannot
  read, and one it cannot follow, such as a stream URL. Anything unexpected while Granary reads the file makes mpv play
  without it: the file never stops playback. Once mpv started, Granary checks again what mpv read: the mode
  (`player-operation-mode`) and the profiles (`profile-list`; mpv's built-in ones, which set some of these options
  themselves, are passed over). Something found only then, or a check that fails, makes mpv start again without the
  file.
- Each title gets Granary's options as its own options too (`loadfile`, each value quoted by its length). mpv applies
  those after the file's `protocol.*` and `extension.*` profiles and before it opens the stream: a third line, should
  a profile that sets one reach mpv past both checks.
- Profiles that apply while mpv plays (`profile-cond`, or one applied by name) can still set one of the options Granary
  keeps that a file may set (`vo`, `gpu-api`, `gpu-context`, `d3d11-output-mode`, `keep-open`, `idle`, `osc`, `sub-auto`
  and the like). The engine observes those while mpv runs with a file and sets each back as mpv reports it
  (`KeepsOwn`), comparing the value as mpv writes it without regard to case. Between the profile and the set-back, mpv plays a moment with the
  file's value; it never holds server credentials, only the loopback address with the media proxy's secret (Server
  playback, "Media proxy"). `d3d11-composition-size` is kept at the start only, as the engine changes it itself.
- The viewer's kept volume and mute (Server playback, "Volume") are set back the same way once Granary has set them
  (`KeepsViewersSound`, `MpvPlaybackEngine.Volume.cs`): a profile's `volume=` or `mute=` as a file opens or while it
  plays gives way to them. That is the viewer's choice, not a protection: after `SetBackLimit` set-backs within a title
  the profile has its way for the rest of it, and the file stays in use. A notice older than Granary's latest value
  (what mpv holds now is Granary's) is passed over rather than set back. Before Granary sets either, a profile's stands.
- The protection fails closed (`MpvPlaybackEngine.FailClosed.cs`). A profile whose condition follows the option itself
  would set it again after every set-back; after five set-backs of one option within one title (`SetBackLimit`; the
  count starts again with each load, so a profile that changes it once per title never gets there), at the next change, or
  when mpv does not take Granary's value back, Granary stops the file at once, so nothing more is read or written under
  the file's value, and starts a new mpv without the file, the same start as when the file is refused, before it
  closes the one before, so the graphics device stays in use all along. The log says
  `mpv.conf keeps changing log-file; Granary stopped and plays without your mpv.conf`. The title that played ends as a
  failure (`PlaybackEndReason.Error`): a server playback reconnects by itself and loads it into the new mpv, and the
  player of a local file shows the failure with Retry. The engine's own settings carry over (volume, mute, speed,
  audio delay, subtitle look and delay, fill, the picture's size), and a new swap chain reaches `MpvVideoHost` through
  `SwapChainChanged`. A call that still reaches the old one finds it closed and does nothing (`MpvClient`). The new
  mpv starts on the thread pool, so a load can come between the stop and that start: the load then makes the start
  itself, under `_restartGate`, and its title plays in the new mpv (`StartWithoutConfig`, once per stop, counted by
  `_failClosedStops`); the start after the stop finds it done, raises the stopped title's failure, and leaves the new
  title's state alone. Until the new mpv runs (`_failingClosed`), the stopped file's own end is not passed on.
  Should even mpv without the file not start, the mpv before stays (`ReplaceMpv`, below), still holding the rejected
  file, the title stays stopped, and the log says `A new mpv did not start without mpv.conf; the one before plays on`.
  `_failingClosed` stays set then: no title goes into that mpv. The next load tries the plain start again, and when it
  fails too, that title ends as a failure without being loaded (`EndWithoutPlaying`).
- Compiled shaders are cached in `mpv\cache` (`gpu-shader-cache-dir`, `icc-cache-dir`), not in mpv's own folder under
  `%LOCALAPPDATA%\mpv`, where mpv puts them once `config=yes`.

**Granary's own options.** Always, and kept over the file: the video in Granary's window (`vo=gpu-next`, `gpu-api` and
`gpu-context` `d3d11`, `d3d11-output-mode=composition`, `d3d11-composition-size`, `force-window`), the player Granary
drives (`keep-open`, `idle`, `input-default-bindings`, `input-vo-keyboard`, `osc`, `ytdl`, `sub-auto`,
`rebase-start-time`, `media-controls`), no watch-later files (`resume-playback`, `save-position-on-quit`), and room for
the breaks of a long title that the media proxy gives up on (`curl-max-retries=20`; Server playback, "Media proxy"). With a
file also (`MpvOwnOptions.Guarded`; they are mpv's defaults, so without a file nothing could change them), behind the
refusal above: the stream's address stays out of mpv's own files and programs (`save-watch-history`, `watch-later-dir`,
`write-filename-in-watch-later-config`, `log-file`, `dump-stats`, `stream-record`, `stream-dump`, `input-ipc-server`),
goes through no proxy (`http-proxy`, `stream-lavf-o`, `demuxer-lavf-o`), mpv runs nothing of the file's (`load-scripts`,
`scripts`, `input-commands`) and reads no key bindings (`input-conf` is an empty one of Granary's, so the folder's
`input.conf` is not read), and it never makes itself Windows' player for media files (`register`, `unregister`). These
are set one by one, and one this mpv does not know is logged and left out, so an mpv that drops or renames one still
starts. All of them exist in v0.41.0-dev (`ThisMpv_KnowsEveryOptionGranaryKeepsWithAFile`). The server's track choice
and start position go with each title (`loadfile` options), over the file's own. Everything else is the file's to
change, `hwdec` included.

**Read-ahead buffer** (`MpvReadAhead`; Settings → Playback → This PC, `read_ahead` in `playback-device.json`). Not one of
Granary's kept options: each stream gets it as `loadfile` options as its title opens, so a change counts from the next
title. Every choice sets `cache=yes`, `demuxer-max-bytes` and `demuxer-max-back-bytes` (Default 384 MiB ahead and
64 MiB behind, then 150/50, 768/128, 1 GiB/192 MiB and 2 GiB/256 MiB) and `demuxer-readahead-secs=120`, as byte counts.
With the cache on, mpv's `cache-secs` stands over `demuxer-readahead-secs` and is very high by default, so
`demuxer-max-bytes` is the real limit. `demuxer-hysteresis-secs` stays at mpv's 0: mpv then tops the cache up all the time
while it plays, not in bursts, so the connection never sits idle long enough for a proxy before the server (nginx's
`send_timeout` of 60 s) to close it, which is what makes a large buffer safe; a mpv.conf that sets it has its way. The
viewer's mpv.conf wins: any of the four it names, at the top, in a profile or in an include (the pre-scan's entries), is
left out for the whole run of that mpv, and the log says so once. One that sets `cache` (`cache=no` keeps memory and
delay low) has all four left to it. A profile counts though it may never apply. A file on this PC (a download, `--play`) gets none of
them: mpv does not cache a local file by default, and the seek bar shows no cache for one.

**Auto read-ahead** (`auto`) uses the delivered recipe's kbit/s. When only the source rate is known, it applies
to original and remuxed streams. An unknown bitrate starts from the default size. At each stream load the target
is 45 seconds on Ethernet, 90 on Wi-Fi, 60 for an unknown connection and 120 when Silo has limited the connection
after buffering. Metered and cellular links take precedence with 20 seconds and at most 96 MiB ahead. The combined
limits are at most one sixteenth of the runtime's memory budget, capped at 1 GiB ahead and 128 MiB behind. These
are upper limits on cached data. Playback can start before the buffer fills. No additional network probe runs.

**Sound output** (`SoundOutput` in Core, `MpvSound` and `MpvPlaybackEngine.Sound.cs`; Settings → Playback → Sound, in
`playback-device.json`). Not one of Granary's kept options either: each of the four options a mpv.conf names anywhere is left
to it, one by one, and the log says so once. Without a choice, each holds mpv's default and nothing is set.

- `sound_device` is `audio-device` by mpv's name for it (`wasapi/{…}`), with `sound_device_name` for Settings while it is not
  connected; without one it is `auto`, Windows' default.
- `speakers` is `audio-channels`: `auto-safe`, `stereo`, `5.1,stereo` or `7.1,5.1,stereo`. mpv takes the layout nearest the
  title's, so stereo is not mixed up.
- `exclusive_sound` is `audio-exclusive`. WASAPI cannot be asked for a device's layout then, and `auto-safe` comes to stereo.
- `surround_passthrough` is `audio-spdif`: `ac3,eac3,truehd` for Dolby Only, with `dts` for DTS Core Only and `dts-hd` for
  Automatic. mpv tries the device with each and decodes what it refuses. Passthrough always has the device to itself, and
  the volume has no say over it. Silo's Android TV app, whose choices these are, starts on Automatic. Granary starts on Off,
  as most PCs play on their own speakers. The server is told nothing of it: the recipe stays `declared` audio.

The choices go to mpv as a title opens, and at once when one changes. mpv never leaves a device by itself, so Granary does:
with the chosen one not in mpv's list, or not opening (mpv's log says so, or the title ends with `MPV_ERROR_AO_INIT_FAILED`),
the title plays on Windows' default with no choice set, once per title, and the next one tries the choice again. At another
speed than 1× nothing goes out undecoded, as in the Android app (`PlaybackSpeedAudioPolicy`). Here the title then stays
decoded to its end, or until a choice changes at 1×: a Watch Party and a channel change the speed for moments, and a receiver
goes silent for a second or two at each change of format. For the same reason a speed that is back at 1× before mpv was asked
changes nothing. All of it runs off the UI thread, as opening a device takes its time. Settings asks for the list of
devices with an mpv of its own (`MpvSoundDevices`), for just that long, so that the page does not start the player.

**HDR output** (`HdrOutput`; Video, "HDR output"). Not one of Granary's kept options either, and found the same way: at
the top, in a profile or in an include. A file that names `target-colorspace-hint`, `target-trc`, `target-prim`,
`d3d11-output-csp` or `d3d11-output-format` has HDR output left to it as a whole: Granary turning the hint on beside the
file's transfer, say, could make an SDR target with an HDR peak. A file that names only `target-peak` keeps its peak, and
Granary still turns the hint on and off per title. Tone mapping (`tone-mapping`, `hdr-compute-peak`, `target-contrast`,
`hdr-reference-white`, `target-colorspace-hint-mode`, …) is the file's in any case. The log says once per start what the
file takes over (`mpv.conf sets target-trc; Granary leaves HDR output to it`).

**The log** says once per start which file mpv read (`mpv started with …`), names the options of Granary's that the file
sets (`mpv.conf sets vo; Granary keeps its own`, read from the file and its includes by mpv's rules for option names),
and passes on mpv's own messages about the file (an unknown option, a shader it cannot open),
which it asks for before `mpv_initialize`. When mpv does not start with the file, the log says whether mpv refused the
file (an option that only lists something, such as `audio-device=help`, with mpv's own words) or one of Granary's own
options for it, and mpv starts without the file. A folder named `mpv.conf` is said and passed over. The engine also
reports the outcome for the run to `IMpvConfigStatus` (a Core port, one for the app): used, used with options Granary
kept, not used, or stopped during playback, with the log's reason, which names options and included file names but no
stream address and no folder beyond the mpv folder. Settings → Playback → This PC shows it (docs/ui-design.md).

**Granary's editor** (Settings → Playback → This PC → Edit, `MpvConfigEditorViewModel`) edits the real file: it reads
`mpv.conf` as it is (or the template, written only on Save) and writes the text back whole through
`MpvConfigFolder.WriteConfig`, beside the file first under a name of its own and then moved over it, so a failed write
leaves the old file. Every write of the mpv folder goes through `IO/SafeFile`, which Granary's other JSON files use too:
a move that something reading the file holds up is tried again for a moment, and one whose file changed meanwhile is given up. Only a file that is not there counts as new: one that cannot be read (`File.Exists` says false for a
file Windows does not let Granary look at) leaves nothing to edit, so Save can never replace it. So does one that is not
strictly UTF-8, or that holds a NUL, as UTF-16 without a byte order mark does: decoded and saved, it would come back
damaged, so the editor sends the viewer to Open mpv.conf. The text is read-only while a save runs. A
text box hands lines back with a lone carriage return, which mpv would read as one line, so a save puts back the line
breaks the file had (CRLF for a new one), and line breaks alone are no change. The check under the text is the
engine's own pre-scan, behind the Core port `IMpvConfigCheck` (`MpvConfigCheck` in the player): `MpvConfigText` with
the same option lists and `Refusal` as a start, on the text alone, so an `include` is checked when mpv starts. It
never stops a save. Each save tells `MpvConfigChanges`, which the This PC row reads to say it applies to the next title
(below).

**Presets** (`MpvPresets`) are plain files, `mpv\presets\<name>.conf`, so the viewer can see and back them up. A typed
name is made a file name first (`SafeName`: no path separators or other characters Windows refuses, no spaces or dots at
the ends, at most 60 characters, no device name such as `CON` or `COM1`); every read, write and delete takes only a
name that is one file name in that folder, so no name reaches another path. Saving one copies mpv.conf as it is on
disk; loading one copies it to mpv.conf byte for byte, a change like a save (`MpvPresets.Active.cs`). The
first load keeps the viewer's own mpv.conf byte for byte in `presets\.before-preset.conf`, written whole like the rest,
or marks that there was none (`.before-preset.none`); later loads keep that first backup, so Unload always returns to
the file from before any preset, or removes mpv.conf. `presets\.active.json` holds the preset loaded last and the SHA-256
of its text as written; an mpv.conf with another hash shows the preset as "(changed)". Deleting the preset's file leaves both, and
Unload works from the backup. Files starting with a dot are Granary's own: never listed, never a preset's name.
`.active.json` is what makes a backup or a mark count: left without it, they are from a session that could not remove
them, and the next load replaces them with the viewer's file of now, or fails if it cannot. A load writes `.active.json`
first and replaces mpv.conf last, in one move: until then the viewer's file is in place, and after it nothing is left to
fail. One that fails takes the name back and drops a backup it just made; should the name stay, so does the backup, so
Unload stays true to what is there. Once mpv.conf is back Unload removes the backup and `.active.json`, each whatever becomes of the other: a
backup left behind is not trusted, so only `.active.json` staying is no success (`NotCleanedUp`), and Unload stays offered to finish.

**When it applies**: the engine is one libmpv instance for the whole run (`AddGranaryPlayer`), made ahead of the first Play
(see Video, "Ahead of the first Play") or, without that, when the player first opens, and mpv reads the file only in `mpv_initialize`. Reading it again before a title (`load-config-file`) would add
changed options but never undo one taken out or the file deleted, so a change applies when a new mpv starts, which the
next title does by itself.

**The next title** (`MpvPlaybackEngine.NextTitle.cs`, `MpvConfigChanges`). Every load compares what mpv would read with
what it last tried, and replaces mpv only when they differ. That holds for any change, made in Granary or outside it.
- `Load` hands out the load's id and its snapshot at once and queues the rest on one task chain (`_opens`), off the
  caller's thread, which is often the UI's: titles reach mpv in the order they were loaded, and one that a newer load or
  a `Stop` overtook does not open at all. The chain reads the files first, outside any gate, so a slow disk holds up that
  title and nothing else.
- What is compared is a fingerprint (`ReadConfigFingerprint`): the SHA-256 of `mpv.conf` and of the includes the pre-scan
  follows (`MpvConfigText.Scan`), each file's path and text in the order they are read, so a file that changed, appeared
  or went counts, whether Granary or another editor did it. Shaders are not in it. Writing the same text again is no
  change. Files that are not UTF-8 count byte by byte (`MpvConfigFolder.ReadForCheck`), and one that cannot be read is a
  state of its own.
- Unchanged, the load only sends `loadfile`: the same mpv, the same swap chain, nothing added to the start but the read.
  Changed, `ApplyChangedConfig` replaces the mpv through `ReplaceMpv`, which the fail-closed stop uses too: under
  `_restartGate`, the old mpv is detached, a new one starts as at any start (`Start`: the pre-scan, the pseudo-GUI profile
  with Granary's options, the check after the start, `NotUsed` when refused), the engine's settings are set again
  (`RestoreGlobals`: volume, mute, speed, fill, subtitles, `sub-pos`, and the picture's size now), and only then is the
  old one closed, so the graphics device stays in use throughout. mpv's pause carries over as it does across files. The
  window gets the new swap chain (`RefreshSwapChain`, so `SwapChainChanged`). The engine stops offering the old one as its
mpv closes: where no panel holds it, the new one can get its address, and that still counts as new. A call that still holds the old `MpvClient`
  finds it closed and does nothing. The start is a new run for Settings: `_stoppedThisRun` is cleared and the state
  reported afresh, `None` when there is no file any more, so the status line under the row says how the file fared.
- A title that plays is never cut: nothing starts a new mpv but a load, not a save, a stop or the player closing, and a
  load replaces the file that plays anyway. A reconnect or a switch of quality is a load too, so a change made meanwhile
  applies there, not only with another title.
- No retry storms: `_triedConfig` holds the fingerprint of the last try, set before the try, whatever came of it. A file
  that was refused, that Granary stopped using (fail closed) or that a new mpv failed to start for is not tried again:
  later titles play as they are, until the fingerprint changes.
- A start that fails (libmpv makes no new mpv, or anything after it fails) keeps the mpv before as it was, its handlers
  and Granary's options for it and the reported state too, and closes whatever the new start made (`ReplaceMpv`, for a
  change and the fail-closed stop alike). For a change the old mpv plays the title, the log says so, and Settings shows
  `MpvConfigUse.NotApplied`.
- Between the load and `loadfile` the file before still plays, so what mpv reports then is not the new title's:
  `_fileBefore` keeps its position, end, failure and refusal from reaching the new load's state. It ends just before
  `loadfile`, as the new file can fail at once. An end of the file before that is heard only after that is told by its
  playlist entry (`_entryBefore`, read just before `loadfile`; mpv numbers entries upwards) and counts as replaced, or it
  would stop the new title. A pause asked for meanwhile (`_pauseWaits`) is sent right after
  `loadfile`: the players unpause right after a load, and a file held at its end pauses itself again until the next file
  takes over. A `Stop` that overtakes the open sends `stop` again once it is done, as it may have reached mpv first. A
  fail-closed stop of the file before leaves the waiting title alone: it opens in the mpv without the file. So does a stop
  of a new mpv whose changed file goes too far as it starts. `OpenFile` looks for the stop's mark under the lock under
  which `FailClosed`, after setting that mark, looks at `_fileBefore`: the stop either finds the title waiting, and the
  title goes to the mpv without the file, or finds it on its way to mpv and ends it as a failure.
- The engine's settings go through `_globalsGate`, whose holder also sets them on mpv, so a change while mpv starts again
  reaches that mpv whichever comes first, and the latest value stays, on the new mpv or on the old one when the start
  fails. A new mpv says its own volume before it gets the viewer's, so `PlayerViewModel` takes a volume it is shown by
  the engine as no change of the viewer's.
- `MpvConfigChanges` (Core, on the UI thread) holds what the row says: `IsPending` from a change made in Granary until a
  title has started with it. The engine reports `TitleOpening` before a title reads the files and `TitleOpened` once it
  went to mpv (`IMpvConfigStatus`, any thread), so a save after the read stays pending for the title after. Before the
  engine is made there is nothing to compare: the first title reads the file anyway, and clears the line the same way
  (`MpvConfigChangesTests`, and `MpvConfigNextTitleTests` with libmpv: the new file's options in the next title, the
  settings carried over, no new mpv or swap chain without a change, a title never cut, a stop that starts nothing, a
  changed or new include, a removed file, no second try of a refused, stopped or failed file until it changes, a failed
  start keeping the mpv before, a load on a slow disk, the order of titles, a pause and a stop while a title waits, the
  file before ending meanwhile, the latest settings on whichever mpv stays, and no handles left after twenty changes).

## Threading

- libmpv events arrive on the engine's event thread; `IPlaybackEngine` raises its events there.
- `Load` returns at once: a task chain gives the titles to mpv in turn, off the caller's thread, after reading what mpv
  would read and starting a new mpv if it changed ("Your own mpv.conf", "The next title"). A failure that ends a title
  before mpv has it, and the window's new swap chain, come from that chain's thread.
- View models marshal to the UI thread through `IUiDispatcher`; they never block on it.
- The events stream's frames arrive on its lane's thread; `ServerActivity` takes them, its reads' answers (thread pool)
  and its timers under one lock and raises `Changed` outside it ("Server activity").
- `MpvVideoHost` re-enters the UI thread through its `DispatcherQueue` when the swap chain changes.
- Position updates are throttled to 4 per second; state changes are reported immediately.
- What mpv's cache holds (`demuxer-cache-state`) is observed without its value: the engine reads the property's
  string form (the node as compact JSON) at most 4 times a second and once more after the last change
  (`TrailingThrottle`, always on a timer's thread, so mpv's event thread never waits for the read; a failure is
  logged), takes its `seekable-ranges` (`MpvCacheState`, which reads anything else as no ranges) and reports them in
  `PlaybackSnapshot.Buffered`, in the time of `time-pos` (mpv applies the same offset to both). A load empties them
  at once, and a read of the file before is dropped by its load id. While `keep-open` holds the file at its end, its
  ranges stay, as on the web; they clear when the file ends (a stop, a failure or mpv's own end of the file), whose
  idle snapshot holds none. `PlayerViewModel.Buffered` moves them into the title's time with the timeline offset, as
  the position, and keeps them within the title's length. It holds them back once the plan's offset differs from the
  one the load began with: the plan is taken before its stream loads, and the engine plays the stream before
  meanwhile.
- The engine raises `StateChanged` from mpv's event thread, from the cache reads on a timer's thread and from the
  caller's thread of `Load`, each time after leaving its lock, so a snapshot can overtake another on the way. Every
  snapshot it raises is numbered under the lock (`PlaybackSnapshot.Sequence`), and its consumers (`PlayerViewModel`,
  `ServerPlayback`) drop one numbered below the newest they took: a cache read from before a stop never brings the
  stopped file back, and the position never goes back.
- Once mpv has opened a file, the engine reads whether a picture plays: a selected video track
  (`current-tracks/video`) that is not an audio file's cover (`albumart`). Without one, `PlaybackSnapshot.IsAudioOnly`
  is set, and `PlayerKeepAwake` keeps only the system awake. It is read again whenever mpv says its tracks or their
  choice changed (the property is observed without a value), so a stream that names its picture late, or a track
  switched on or off, counts too. A load clears it, so a title still loading counts as having a picture. The event and
  the tracks are read outside the lock, so what they say is kept only for the load that was playing when mpv said it
  (`MpvPlaybackEngine.Opened`, `Started`, `Retracked`): a newer load meanwhile is neither open nor started yet, and keeps
  its own state.

## Texts

Granary shows its texts from Silo's translation catalogs, used by key as Silo's web uses them (silo-server
`web/src/i18n/README.md` and `docs/architecture/i18n.md`), in English, Spanish, German, French, Brazilian Portuguese,
Japanese and Simplified Chinese. Arabic ships too but is held back until Granary lays out right to left (below). A text
the web has for the same place takes the web's key, and with it the web's English where Granary had worded it
differently; a text only Granary has keeps its English under a key of its own. All of it is in
`src/Granary.Core/Texts`.

- **Catalogs** (`Catalogs/`, embedded in Granary.Core, one file per language tag; `TextCatalog`):
  - `web/<tag>.json` holds the web's compiled catalogs (`web/src/locales/<tag>.json`), unchanged per key and trimmed
    to the keys Granary uses (`web-keys.txt`): each key maps to formatjs' compiled message, an array of elements.
  - `granary/<tag>.json` holds Granary's own texts: `granary.<area>.<thing>` keys with ICU MessageFormat source, parsed
    by formatjs' rules into the same elements (`IcuMessageParser`). English is their source; `@`-keys, as in an ARB
    file, are notes for translators and are skipped. Each other language's file holds every English key, in the
    English order, without notes. A Granary key never takes the place of a web key.
  - **Where Granary's own texts come from.** Where the web has no text for a place but Silo's Android and Apple apps do
    (their generated catalogs, `strings_catalog.xml` and `Localizable.xcstrings`, carry the same translations), Granary
    takes the apps' wording, English and translations, and its note names the app's key (`Silo apps: <key>`), in the
    web's sentence case where the apps write Apple's title case. An app text that calls the app "Silo" or names the
    device it runs on ("this Mac", "this Apple TV") is not taken as it is. Every other text Granary translates itself,
    in the terms, form of address and punctuation Silo's web and app catalogs use in each language. A translation keeps
    its English message's arguments, tags and select options and takes only its language's plural categories, and no
    text names Silo more often than its English, which names it only for the server or the project
    (`GranaryCatalogFilesTests`).
  - A missing file is an empty catalog. A message that cannot be read, such as an ordinal plural or a number with a
    style, which no upstream message has needed, is left out and logged when the language is loaded.
- **Formatting** (`MessageFormatter`, `PluralRules`) gives what react-intl gives for the same message: `{name}`; a
  number in the language's culture, without grouping in `{n}` and grouped in `#` and `{n, number}` (in Spanish from five
  digits on, as CLDR and the web have it); `select`; `plural`
  with CLDR's cardinal rules for the eight languages, an exact value (`=0`) first and the offset applied; and rich-text
  tags, whose children show as plain text (`AppText.Runs` keeps the tags, for inlines). In Arabic, printed values are
  wrapped in Unicode isolates as on the web, and numbers take the digits of the format locale (below): Arabic-Indic
  with Arabic marks where it writes them (`ar`, `ar-EG`), Latin with Latin marks where it does not (`ar-AE`), as the
  web's `ar-u-nu-…` locale; an English fallback keeps Latin digits. Strings are never changed.
- **Dates and numbers** (`FormatLocale`, `DateText`, `NumberText`) follow the web's format locale (`lib/appLocale.ts`,
  `formatLocale`): Windows' regional format, unless a language was chosen whose language Windows' format is not in,
  then the chosen tag's own (`AppLanguage.FormatCulture`, the web's `resolveAppLocale`), so nobody who did not choose
  sees other formats than Windows'. Tests get the language's own (`TextLanguage.Load(tag, formats: …)`).
  - `DateText` writes a date by the fields Intl is asked for, as an ICU skeleton (`yMd`, `yMMMd`, `jmm`, `MMMEd`, …),
    in the locale's best pattern for them, through ICU (`icu.dll`, which .NET's globalization loads too), as
    Intl.DateTimeFormat does: .NET's own patterns differ ("05.11.2026" for Intl's "5.11.2026"). Without ICU it writes
    .NET's nearest pattern. A value is written as it reads; callers convert to the viewer's zone first.
  - The profile's date and time formats (`DateTimePreferences`, `DateText.Preferences`; the web's `lib/datetime.ts`)
    set the order and the clock. A date in digits takes the exact pattern (`DD/MM/YYYY` is "12/09/2013", in Latin
    digits). A medium date and every date fragment with a month's name (`DateText.Format`, the web's
    `toLocaleDateString(preferredDateLocale(), …)`) take British or American English for DD/MM/YYYY and MM/DD/YYYY,
    unless the texts are in a language other than English and the format locale is of that language
    (`TextLanguage.LocalizedFormats`, the web's `pinnedLocaleUnlessLocalized`): German month names keep German order.
    YYYY-MM-DD writes medium dates in digits too; fragments without a year keep the format locale's order. The
    calendar's week and day labels keep the format locale whatever the format (`DateText.InFormatLocale`, as
    `lib/calendarWeek.ts`). The clock: 12h and 24h set the hour cycle, 24h with two-digit hours ("09:04"); auto is
    Windows' own clock, 12 or 24 hours as its time format says (a user's choice included). Auto in both changes nothing.
  - Those formats (`DateTimeFormatSetting`) are read with the app language, for every profile and each time Settings →
    Accessibility shows, and apply at once: every date written from then on follows them (pages open already follow
    once they word their rows again). They are kept on this PC (`date-time-format.json`, `DateTimeFormatFile`), which
    the next start applies before it knows who is watching, as the web seeds them from its storage. A failed read and
    signing out keep the formats in use.
  - `NumberText.Decimal` is the web's `formatDecimal` (no grouping, `toFixed`'s rounding of the binary value),
    `NumberText.Grouped` and `AppText.Number` its `toLocaleString(formatLocale())`, and `NumberText.Digits` its
    `numberText`, for clocks ("1:05:09") and years in the messages' digits. Codes such as "S01E05" keep Latin digits.
    The marks are .NET's for the culture; whether a four-digit number is grouped (Spanish and Polish write 1234,
    Mexican Spanish 1,234) is ICU's number formatter's, as Intl's.
  - Units and the words around numbers come from the web's catalog where it words them (`web.common.format.*`: sizes,
    rates, runtimes); where the web writes a unit in code ("Mbps", "ms", "3d 4h"), Granary does too.
  - What is sent, stored, compared, logged or handed to mpv stays invariant. WinUI's own controls (NumberBox, InfoBadge,
    the media flyout's timeline) and Discord write their numbers with Windows' settings.
- **Fallback** (`TextLanguage`): a message the language lacks comes in English with English rules. A key English lacks
  too shows as `[key]` in debug builds and as nothing in release, and each problem is logged once. A lookup never
  throws.
- **The API** (`AppText`): in XAML a static function with a constant key,
  `Text="{x:Bind t:AppText.Get('common.cancel')}"` with `xmlns:t="using:Granary.Core.Texts"`, and with up to two values
  `AppText.Get('key', 'name', ViewModel.Value)` (x:Bind tells overloads apart only by their number of arguments); in C#
  `AppText.Get(key, ("count", n), …)` and `AppText.Runs(…)`, which keeps an empty tag (`<match></match>`) as an empty
  run where the web puts a control, so `SentencePanel` (Granary.App) can place boxes where a language's sentence has
  them. `SentenceLayout` cuts such a sentence into words and boxes, with a gap only where the message has space (none in
  Japanese and Chinese, none before punctuation after a box), and works out the fewest changes from one sentence to the
  next: the panel moves a box only when a language puts it elsewhere, so a box keeps focus and an open menu its anchor,
  and it wraps the pieces like text. A line breaks only between pieces, never inside a word or a run without spaces,
  such as the Japanese between two boxes; a box the message leaves out stands at the end. A screen reader hears the
  panel as one group named by its sentence, with "…" where a box stands ("Show … from …", `SentencePlan.Spoken`), then
  the boxes in that order, each with its own name and value; the words are left out of its tree. `TextList.And` lists names
  ("Maya, Leo and Sam") by Granary's list patterns, as the web's `joinNames` does with `Intl.ListFormat`; `AppText.Upper`
  writes a text in capitals by the language's rules where the web upper-cases it in CSS, as the sidebar's section names. The class is not called
  `Texts`: inside `Granary.Core` that name is the namespace. The process has one language, which the app applies (`AppText.Apply`); until then, and
  in tests, it is English. A test that needs another language calls `AppText.Use(language)`, which holds for its own
  async flow only, so the tests xUnit runs beside it keep English; `AppTextTests` keeps `AppText.Apply` out of
  everything but the app. Text that is stored, sent or compared stays English, as Silo's rule is.
- **Text the server words** (`AppText.ServerText`, the web's `serverText`): a server text in English with the key of
  its catalog message, such as a row's `title` with `title_key` and `title_args`, shows the language's message when its
  own catalog has the key and the server's values fill every value the message uses; otherwise, and always in English,
  it shows as the server sent it. Home, library and Watch Party shelf rows take their titles this way (`SectionTitle`,
  as the web's `lib/sectionTitle.ts`), and the activity indicator its running tasks' names, by a key made of the task's
  own (`ServerActivityText.TaskName`, as the web's `lib/taskText.ts`).
- **Keys** (`TextKeysTests`): every key `src` gives `AppText.Get` or `AppText.Runs` as a literal, in C# or in an x:Bind,
  must be in the English catalog, the web's or Granary's, as the web's typecheck holds its keys to `en.json`.
- **Choosing the language** (`AppLanguage.Resolve`): the profile's `ui.app_language`, then Windows' preferred languages,
  then English, each matched only against the enabled languages (`AppLanguage.Enabled`), as in Silo's apps. A language is
  enabled as the web's `hasCatalog` decides it: each shipped language whose catalogs Granary carries (`TextCatalog.Ships`),
  except one written right to left, which is Arabic: the web sets `dir="rtl"` for it, which mirrors the whole layout, and
  Granary lays out only left to right. A profile that chose Arabic, and an Arabic Windows, get the next language in line,
  else English. Matching follows the web's `lib/appLocale.ts`: a tag selects the shipped language (`AppLanguage.Shipped`: en,
  es, de, fr, pt-BR, ja, zh-Hans, ar) with the same language and likely script, so `es-MX` is `es`, `pt` and `pt-PT` are
  `pt-BR`, `zh`, `zh-CN` and `zh-SG` are `zh-Hans`, and `zh-TW`, `zh-HK` and `zh-Hant` match nothing; English found in
  Windows' list ends the search. Each shipped language has its name in itself ("Español", "Português (Brasil)", "简体中文";
  `AppLanguage.Endonym`), from the web's fixed table rather than .NET's culture names, so every PC names them alike.
- **The profile's language** (`AppLanguageSetting`): `ui.app_language` is read for every profile, as the web's
  `LocaleProvider` reads it (the effective value, so this PC's own `profile_device` row wins), at sign-in, with every
  server or profile, and each time Settings → Accessibility shows; a read that a choice overtook is dropped and made again
  once the choice lands. A server from before settings contract revision 28 has no such setting: its profiles follow
  the device. What was read is kept on this PC (`app-language.json` in the data directory,
  `AppLanguageFile`), the last profile's language, as Silo's apps keep the language they last applied for the screens
  before sign-in; a failed read keeps what was kept, a profile that follows the device clears it. Signing out keeps it.
- **The picker** (Settings → Accessibility → Language, `AccessibilitySettingsViewModel`, as the web's
  `AccessibilitySettings.tsx`): Match device, then the enabled languages by their own names, and a stored tag Granary
  does not offer under its name, so a save never clears another app's choice. A choice writes the profile's value (Match
  device writes `null`), then clears this PC's own value when the read came from it (a `null` row of its own too), as
  the web and the apps write it; one choice at a time, each bound to the server and profile whose language showed when
  it was made, so none goes out for a profile that took over meanwhile. It is kept for the next start once it applies
  here: when saved, or, with a row of this PC's own, once that is cleared; a clear that lands only on Try again reads
  the profile's language again, as another device may have chosen one meanwhile. A file that could not be written is
  written by the next keep.
- **How a change applies**: at the next start. Silo's web and apps switch at once; Granary does not, because the texts
  are read when each element is made (x:Bind functions run once, view models word their rows as they load) and live
  elements would keep the old language: the shell, the sidebar, cached pages and their back stack, the player (also
  minimized, with its title playing), the taskbar buttons and Windows' media controls. Switching live would mean rebuilding
  all of them while a title may play. So the picker says "Applies after a restart." while the next start would show
  another language or other formats than this run (`AppLanguage.ForStart` of the value kept for the next start against
  that of the value the run started with).
- **At start-up** the app resolves the language from that kept value and Windows' list (`IDeviceLanguages`, read once:
  `GlobalizationPreferences.Languages`) and applies it before its first window (`App.ApplyLanguage`,
  `AppLanguage.ForStart`), with Windows' regional format (`CultureInfo.CurrentCulture`) for dates and numbers; the log says
  which. The language's catalog and English's are read at the same time (`TextLanguage.Load`), as the window waits for both.
  The texts load once, so a language read or chosen later shows from the next start. A debug build takes
  `--language <tag>` to show a shipped language, enabled or not, for checking converted texts; it counts as a chosen
  language for the formats. WinUI's own control texts (a text box's menu, for example) still follow Windows' display
  language.
- **`Accept-Language`**: `ClientIdentityHandler` puts the language on screen on every request to a Silo server
  (docs/api-contract.md, 6.4).

## Home Screen settings

`HomeScreenViewModel` binds a visit to one server, account and profile. Leaving Settings or changing the profile
discards its rows, candidates, previews and import plan. The view uses the editor's typed row models and the shared
`SmartRuleEditor` for custom filters. `HomeRecipe` keeps unrecognised fields while changing the selected parameters.
A normal write uses `HomeOverrides` to compare the complete settings list with the changed rows. It preserves
override IDs and untouched server defaults. Home and library listeners receive a viewer-state change even if a
write's reply was lost. The editor re-reads current values before allowing another edit.

`HomeLayoutTransfer` parses bounded files, matches libraries, separates portable personal rows from server-specific
overrides, and prepares a confirmation for the current visit. Files contain user-facing row names and filters.
A file from a different server cannot patch that server's defaults by reusing an ID. The native file picker opens
or saves local JSON only. The app never follows links in imported rows.

## Settings search

The search box of the settings' sidebar (docs/ui-design.md, Settings) finds what the pages show without a list of its own,
where Silo's web keeps one by hand (lib/userSettingsNav.ts):

- **The markup is the index.** The App embeds `Views/SettingsPage.xaml` and every `Views/Settings/*SettingsView.xaml` as
  resources. `SettingsMarkup` (Core) reads the sidebar's lists (each entry's tag and name) and each page's sections
  (`SettingsGroup` title and description), rows (`SettingsRow` label and description), headings below the page's title,
  controls named for screen readers, and the text under the title, all by the key of a text given as
  `{x:Bind t:AppText.Get('…')}`. A text from a view model names a state, not a setting, and what a template or the
  resources hold shows per item or not at all; both are left out, and `SettingsMarkupTests` says which rows are labelled
  otherwise. English keywords sit next to a setting or a sidebar entry (`controls:SearchKeywords.Terms`). `SettingsPage`
  names each page's view and markup in one table, and reads the markup once a run, on the thread pool as Settings first
  opens. The reading never fails: a markup that cannot be read is logged by the kind of failure and leaves its page found
  by its name alone, and an index that cannot be built leaves the search finding nothing rather than failing at every key.
- **As written, not as shown**: the index does not know which settings this profile or PC hides at the moment, so a
  hidden one still matches its page (docs/ui-design.md, Settings). Only the open page's elements are realized, so
  checking every page's visibility would mean making every view, with its view models and their reads.
- **In the language on screen**: `SettingsSearchIndex` writes every key in the language shown, and in another language
  adds the English text as a keyword, as the web's `englishTerms` does. `SettingsSearch` is the web's rule
  (settingsSearch.ts) unchanged; `SettingsSearchViewModel` holds the query, the pages that match and the line under the box.
- **Showing a match**: the page, once laid out, is searched for the element of the first setting that matched on its
  own, by its kind and text, outside anything collapsed; it comes to the page's top, and a press focuses it.

## Networking and security

- `HttpClient` instances come from `IHttpClientFactory`. The server probe uses a client without
  credentials and without redirects.
- JSON uses System.Text.Json source generation (`SiloJsonContext`): snake_case, optional members omitted
  on write, unknown members ignored on read. Errors are RFC 9457 Problem Details (`ApiProblem`,
  `SiloApiException`); code branches on the problem code, never on `detail`.
- Secrets live in one DPAPI-protected file per Windows user (`DpapiSecretStore`) in local app data. A file
  that can no longer be decrypted is set aside as `.unreadable-<time>`; the user signs in again.
- Logs go to `%LOCALAPPDATA%\Granary\logs`. Every line passes `LogRedactor`; mpv log lines that mention an
  `Authorization` header are dropped whole. Tokens never reach a log. A local path in an mpv line loses its folders,
  which can name the Windows user: a file mpv reads keeps its name (of a name with spaces, the last word), and a path
  that ends in no such file goes whole (`MpvLogClassifier.Redact`).
- Media requests of server playback go through the loopback media proxy (see Server playback), which adds
  the headers per request; mpv itself gets none. mpv reports a refused request only in its log (as end of
  file), so the engine watches the log and reports `PlaybackEndReason.AuthenticationFailed` instead of
  `EndOfFile`; the playback then reloads with a fresh token, which the proxy makes rare.
- **Local route** (docs/api-contract.md, 9.7): `LocalRouteMonitor` reads `system/connections` through the
  saved address (`SiloRequestOptions.SavedAddressOnly`), reduces `local_route.url` to private IPv4
  addresses and keeps the first that presents the pinned key over HTTPS on the same port and answers
  `system/identity` with the same server id (`LocalRouteProbe`, 3 s). It checks at start, when the session
  or the network changes, and every 15 minutes; only a saved HTTPS address without a path prefix
  qualifies, and at most 4 candidates within 15 s are tried. `LocalRouteHandler` then sends that
  address's requests over the route, as Android does, all but sign-in, token refresh and sign-out
  (`/api/v2/auth/`), after the authentication handler decided the credentials by the saved address: the API calls of
  `SiloHttp` and the media proxy's requests (never a proxy node's). The server keys what it knows of a device's
  connection by the path a request came over (a start on the LAN plans as a local one; speed readings and learned
  limits are the connection's), so writes come the way the media goes. A route that does not connect, or presents
  another key, is dropped and the same request goes to the saved address, which is safe for a write too: no
  connection was made, so it cannot have reached the server; a failure after connecting is not repeated; a dropped or replaced route closes its connections after 5
  minutes, so a stream on its way is not cut. An unreachable saved address keeps a route verified before.
- Proxy-node URLs are checked as they will be sent: written without dot segments or anything encoded
  that would become one, taken in canonical form, and never on this machine or a link-local address.
- **The one inbound port.** Granary listens on the network only for the phone remote, and only while it is switched on,
  a profile is signed in and the PC has a private IPv4 address: one TCP port (52817, or the next free one up to 52826,
  then any), on that one address, never on every address of the PC (see Phone remote, Windows). The loopback media
  proxy listens on loopback only. A peer that is not on a local network, or that opened 20 connections in the last
  minute, is closed unread. Any other peer gets an answer to one small plain frame only: a `sealed_hello` that names the
  pairing key's id is answered with the receiver's, anything else, or another key, with a plain `close unauthorized`.
  Only a phone with the key (the code it scanned) gets further, and every frame after is sealed under that key; a
  phone on another server stays connected but sees and controls nothing.

## Client diagnostics

`AdminDiagnosticsViewModel` keeps the applied query with its cursor stack. The view owns the draft and file picker.
`AdminPageModel` cancels the visit on a change of administrator, server or profile, including open report details.
The settings snapshot contributes only its validator, matched to the displayed switch value. No log line contains
the manifest, report or session IDs. A download stays on the authenticated proxy. Before replacing the selected
file Granary checks the media type, gzip header, 64 MiB limit, supplied size and optional SHA-256. It never opens
files from a report.

## Issue reports

`IssueReporting` supplies the profile's reporting capability to the sidebar and the report dialog. The profile's
`MyIssuesViewModel` reads it again on entry. `AdminIssuesViewModel` checks the account and primary profile instead
and reads only counts for the admin sidebar. The two clients use separate detail models. The viewer's model has no
place for other reporters, server paths, diagnostics or tracker errors. A notification addresses a profile's report.

`IssueQueueViewModel` and `IssueQueuePanel` share paging, the status tabs and timeline. Every read belongs to the
server, account and profile that opened the page. A different filter cancels an older read. A write takes one turn
at a time and uses the same account and profile checks in `SiloHttp`. Leaving clears drafts and private details. A
confirmation coming back after a profile change cannot send anything. After a reload, a targeted reply still belongs
to the report selected by id. If that report disappeared, the draft goes with it.

## A title's page

`ItemPageViewModel` is the page of any title (`AppRoute.Item`). Each item on it is an `ItemDetailViewModel` of its own, which
reads, shows and marks one movie, series, season or episode: `Main` (the movie or the series, whose sections and theme
music are the page's), `Episode` (the chosen one, null while the hero shows the series), `Season` (the one whose episodes
show) and every season opened before, so one picked again shows at once. `Hero` is `Episode`, else `Main`. A season's or an
episode's link reads that item and its series before the page shows. Choosing one swaps these in place and gives the page's
history entry the new link (`INavigationService.ReplaceParameter`), so Back and a restart of the page lead where the viewer
was, with one entry for the series.

- `Slides` is the shown range of the season (`SeriesNavigation.EpisodesPerRange`), one collection changed in place while
  season and range stay (`EpisodeSlides`): a watched mark replaces a card, and the keyboard focus and the scroll position
  of the others stay. `Repositioned` with `LeadingSlide` is the only thing that moves the row.
- A season picked from the pills shows from the series' list at once and asks for its episodes only; its own item is read
  when its panel opens (`ReadSeasonDetailsCommand`).
- Only the shown season follows the viewer's state; the others are suspended until they show again.
- The controls get their view models swapped, so every `x:Bind` through them is `Mode=OneWay`, commands included.

## Libraries

A library page reads the catalog through `ILibraryCatalog`. `KeptLibraryAnswers`, one for the whole app, answers with what
was read up to 5 minutes ago for the same server and profile: the titles at the top of a listing, the letters, the filters,
the rows, the rating sources, Shuffle and the sidebar's list of libraries. A kept answer is there without a wait, so a
library opened again shows its titles in its first frame and sends nothing. What was kept goes with the first change to the
viewer's state or the catalog (`ViewerStateChanges.Version`), with the session, with Retry and when the server refuses a
cursor. An answer asked for before such a change is not kept either. Titles far down a listing and listings by rules are
asked for each time.

`LibraryAhead` reads a library before it is opened: the sidebar's first four once the first page is ready, behind the intro,
and the one the pointer or the focus rests on. It opens a `LibraryViewModel` nobody sees, so tab, sort and filters are the
ones the page will ask for, and queues the first pictures.

## Calendar airings

The detail pages read the calendar (docs/api-contract.md 7.13) through `SeriesAirings`, one for the whole app: a season's
row places the episodes the season's listing lacks, on a server that does not list them itself (`SeasonGaps`,
`ItemDetailViewModel.Airings`), and the hero of a series and of its episodes names the series' next airing
(`NextAiring`, `ItemDetailViewModel.NextAiring`). A window's answer lists every series, so `KeptAnswers` keeps it by
server, profile, zone and window for 5 minutes and every page waiting for a window shares its one request. The hero reads
today's two windows, which every season asks too, and `CalendarNow` gives each reader the same moment, zone and day, so
they ask the same windows: while the answers are kept, a series, its season and an episode ask each of today's windows
once between them. The page's load waits for neither.

## Missing and upcoming episodes

- Both sources, the server's list and the calendar, give `UnavailableEpisode`s. `UnavailableEpisodeCards` makes the row's
  entries of them, folding included, from what the season lists at that moment, so a listing read again or a run unfolded
  only makes them anew; `EpisodeSlides` then changes the cards that differ.
- What a missing one offers is one `SeasonRequest` for each season, which every card of the season shows.
  `SeasonRequests`, one for the whole app, hands out the same for every page of the profile and holds a series only weakly:
  the page keeps it, and a request on its way does, so a page opened again meanwhile does not send it twice.
- The grey pictures are decoded at the size shown and changed off the UI thread (`GrayArtwork`, `UnavailableArtView`), as
  the spoiler blur is (`SpoilerArtwork`).
## Live TV

`LiveTvApi` (docs/api-contract.md, 7.21) is read by a page and by services that outlive it, all in `Core/LiveTv`:

- `LiveTvFeature` holds whether the profile has Live TV. The sidebar offers the entry from it, and a read the server turned
  down because its TV is off makes it ask again. A server that could not be asked is asked again after a minute.
- `LiveTvClock` keeps how far the server's clock is off this PC's. Everything that says what is on, how long it has left
  or what follows asks it, so a PC whose clock is wrong shows the right program.
- `LiveTvTimeZone` is the profile's zone (`tv.timezone`), this PC's until it picks one. `TvZone` writes times in it.
- `LiveTvChanges` carries the news of the events stream (docs/api-contract.md, 12) to the page and to Home. It counts them, and the viewer's
  own stars and hidden collections: a page that was off screen heard of none, and reads what it shows again when the count moved.
- `LiveTvChoices` keeps how each profile left the page: the view, the layout, favorites, the collection or group, and the guide's
  colors, row height, panel and column width, in `live-tv.json` in the data directory, by "server id/profile id". The program type
  and the search are not kept.

`LiveTvViewModel` is the page, in parts by area: its state and header, the filters, the lists, and the viewer's marks.
What a list shows is an `OnNowList`, one for the page or one per shelf:

- It reads a page of channels by its offset, as far as the viewer comes. A lineup can have thousands of channels and is
  never read through; the counts come from the lists' lengths.
- Its cards stay. A page that is read again gives each card its new program in place, so nothing jumps, and pictures of
  the same program are not loaded again.
- Only pages on screen are read again: when the first program on them ends (at most every 20 seconds, since clips can be
  seconds long), when the lineup's revision is another, or, for a search, every minute. One off screen waits until it is
  back. A failed refresh keeps the cards and waits longer each time; a failed first or next page says so and offers Try again.
- Between reads the cards count by themselves, every 20 seconds. A program that ran out before the answer came shows no
  time and no bar rather than a full one.

A favorite turns on every card of the channel at once and turns back if the server refuses. After a write of its own the page
forgets the revision it held, since the write moved it, and reads the lineup once. `ProgramDetailsViewModel` walks the
programs it read by the clock (`TvProgramTimes.PlayingAt`) and asks the server again only when that list has run out.

`ContinueChannelViewModel` follows the channel watched last (`LastTvChannel`, the setting `tv.last_channel`) in the same way,
with a read of its own, since that channel need not be in any list. The player lies over the page, which stays: the
page hears from `LastTvChannel.Changed` that another channel was watched.

**The guide** (`ViewModels/LiveTv/Guide`, `LiveTv/Guide`) is the page's other view, made when it is first shown:

- `GuideSheet` is one list over a stretch of time. The list's length places every row at once; the rows and the time on screen are
  read in blocks of 50 channels (`GuideBlocks`), then a little around them. A view that moves fast is read where it stops,
  at most four reads run at a time, and at most 64 blocks are held. What holds now is read again every five minutes and when the
  events stream says so. Blocks of another lineup are drawn until the new ones are in, and the channel at the top stays there.
- `GuideRows` joins what the blocks have of a channel to one row of cells, which are known by their program from read to read, so
  a cell keeps its place, its focus and what it drew.
- `GuideGridViewModel` holds the place in the list and in time, the size and the focus, and answers keys, drags and the wheel
  (`GuideMotion`) in pixels: all of it is tested without a window. `GuideViewModel` has the jumps, the selection, the matches of a
  search and the panel, `GuideHoverViewModel` the timing of the hover card.
- `GuideGridView` in the App draws only what is on screen, with elements it uses again, on canvases it moves itself: WinUI's
  scrolling goes one way at a time and cannot hold a column and a ruler still.
- Time without listings is one cell, up to all sixteen days wide. `GuideHatch` says which piece of its slanting lines is drawn: a
  little more than the screen, moved by whole steps of the pattern as the grid scrolls and drawn anew only for another size. The
  lines are `HatchPattern`'s, since text over a gradient that repeats fades (AGENTS.md).
- A page that needs the window's width says so with `IWantsRoom`, and `MainWindow` shows the sidebar as the rail meanwhile.
- `LiveTvGuideRouteParameter` opens the page on the guide at a channel and a time: from the player's Full guide button, and from a
  later program that the player's channel list found. The player becomes the bar first (`PlayerViewModel.MinimizeAsked`). A channel
  watched from the guide while another plays in the bar goes to that player (`ChannelWatchViewModel.Pick`), not to a new one.

**On Home** (`HomeOnNowViewModel`, `HomeViewModel.OnNow.cs`) each On Now row is an `OnNowList` of one page:

- `HomeViewModel.Places` is what the page lists: Home's own rows and these. Home's rows never wait for Live TV. The On Now rows
  come and go in the list one by one, so what is on screen stays where it is.
- The page's repeater tells a row that it is near the screen (`SetNear`), and only then are its channels read and kept up to date.
- `LiveTvChoices` keeps where rows with cards stood, and `HomeOnNowViewModel` holds those places until it knows the rows.
- `LiveTvOnNowRouteParameter` opens the Live page on a row's channels.

In the App, `OnNowChannels` and `OnNowShelf` tell their list which cards are on screen (`OnNowList.SetShown`) and have the next
page read as the end comes near. A channel without a color of its own takes one from its logo (`LogoPalette` in Core counts the
pixels `LogoPalettes` decodes), as the web does. The details lie over the page as `IPageOverlay`, which the window closes
first on every way back.

### Watching a channel

`ChannelOpener` is the way in: it asks a viewer in a Watch Party to leave it, then opens the player with `PlayRequest.Channel`.
The player's `ChannelWatchViewModel` follows the channel (`Core/LiveTv/Watch`), and `PlayerViewModel` plays what it is told:

- `ChannelTuner` asks the server what the channel plays, and again when that ends. One question is out at a time, and an answer
  counts only for the channel it was asked for. It turns errors into waits, so the viewer sees one state (`ChannelTune`).
- A **scheduled** channel answers with a file of the library and the place in it. It is an ordinary playback
  (`PlayRequest.OnChannel`) that leaves nothing in the history. `PlayerViewModel` keeps it from running ahead of the channel (`SeekLimitSeconds`).
- A **live** channel answers that it needs a session. `LiveSessionController` starts one, keeps it with heartbeats, hands the
  source's one stream over when the viewer changes the channel, tries again after a source fails, and stops it when the
  viewer leaves. The server ends a session by itself 45 seconds after it last heard of the player.
- `LiveChannelPlayback` plays the session's HLS stream. The stream's address is itself the right to watch it: mpv gets a loopback
  address from `MediaProxy` (`MediaRouteScope.SecretDirectory`), and `LogRedactor` takes the address out of any line. mpv
  seeks a live stream only in what it has cached, so `LiveTimeline` joins that to what the server still keeps, and going
  further back loads the stream again at that place.
- `ChannelLineup` reads the channels around the one that plays, for channel up and down, never the whole lineup.

The list of channels beside the picture is a `ChannelTrayViewModel`, made when it opens and gone when it closes. Its rows are a
`ChannelListWindow`: a stretch of a list that can be thousands long, opened at a channel, a number or an end, read on at both
ends and let go of at the far one. A row knows its place in the whole list, so `PlacedRowsLayout` in the App lays it out there:
pages read before the first row held move nothing on screen, and the scroll bar is true. WinUI's own scroll anchoring is off for
it; the list says itself where the view goes (`Moved`, `Shifted`).

The logo over a scheduled channel's picture is worked out in Core: `ScreenLogos` knows from the position in the program whether it
is up, and where it stands in a player of any size. `ChannelWatchViewModel` adds the visit to the channel, the controls and the
profile's setting (`LiveTvScreenLogos`), and `ChannelScreenLogoView` only draws. The picture's shape comes from mpv with the
engine's snapshots (`PlaybackSnapshot.PictureAspect`).

`ChannelWatchViewModel.Cover` says why there is no picture, and null once there is one. `ILiveSessionServer` stands between the
controller and the API, so its waits and retries are tested with a clock and no server.

## Artwork

`ArtworkLoader` (Granary.Core) loads every catalog image the app shows; the controls only decode its
bytes (`Controls/Artwork.cs`). Its work runs on the thread pool, never on the UI thread. Requests go out
over HTTP/2 without credentials (artwork URLs are presigned) and are not logged. A download has 30 seconds,
body included. One download serves every request for an image; a failed URL is not asked for again for a
minute (its renewed URL is), and the bitmap then tries the URL itself.

- Sizes: a page asks for its cards with the picture widths it draws, which it words as the server's image capabilities
  allow (`ImageParameterCache`, read once per server). Home cannot ask for its rows before that, so `ShellViewModel` starts
  the read as soon as the session is ready, while the start still looks for downloads or the page is being made; one
  that fails is forgotten and the page asks itself.
- Memory: the encoded bytes of the most recently used images, 96 MB, in 16 KB chunks (`ArtworkBytes`). As one array
  each, backdrops and large posters went on the large object heap, whose allocations start full collections; ordinary
  long-lived arrays the collector copies from generation to generation. So the chunks come from `ArtworkChunkPool`,
  allocated once on the pinned object heap, and go back to it (up to a sixth of the cache's size) when an image leaves
  the cache and nobody reads it any more: the bytes are counted out to their holders, the cache and each `ArtworkLease` that `GetAsync` lends. Measured
  on a 5,212-title grid scrolled 80 pages: large object heap allocations 68 MB to 4 MB, gen1 collections 6 to 1, GC
  pauses 225 to 190 ms.
- Decoding: the control copies an image's chunks into one native buffer (`Windows.Storage.Streams.Buffer`) and writes
  it once into an `InMemoryRandomAccessStream`, off the UI thread, before ending the lease. A .NET stream given to the
  decoder (`AsRandomAccessStream`) made a managed buffer as large as each of its reads, and every WinRT object .NET
  holds adds 1,000 bytes of memory pressure (CsWinRT's `IObjectReference`), enough of which starts blocking full
  collections: the remaining gen2 collections while scrolling are those.
- Avatars: the sidebar's profile avatar (`ProfileAvatar`) takes a picture once it is decoded (`Artwork.PictureAsync`, null
  when it cannot be had), never a bitmap still filling: an avatar's address is signed anew every 15 minutes and read
  again every 5, and the picture shown stays until the new one is ready, with only the newest load counting
  (`AvatarPicture`). It shows its letter at once when there is no picture. The presets a server offers today are PNG
  (`/api/v2/profile-avatars/farm-<id>.<revision>.png` with a signature, before that `/profile-avatars/farm-<id>.png`) and
  decode as any picture. An older server's own presets are SVG
  (`/profile-avatars/<id>.svg`), which the bitmap decoder cannot read. A preset from any other host is not fetched at
  all (`ProfileItemViewModel.From`): an older server's generated presets came from a third-party service, and Granary
  asks only the Silo server, so such a profile shows its initials. The server's own SVG presets alone are drawn as SVG,
  and only when everything holds:
  - the profile says `avatar_source: preset` and the address is on the active server's origin
    (`ProfileItemViewModel.IsPresetHost`);
  - the answer was labelled `image/svg+xml` (`ArtworkBytes.MediaType`, kept by the loader), never guessed from the bytes;
  - `AvatarSvg` lets the markup through: at most 256 KB of UTF-8, `<svg>` as its root after an optional `<?xml?>`
    declaration, no doctype or entity declarations, no script, foreign object or `@import`, and every `href` and `url()`
    a `#` fragment, so nothing is fetched from elsewhere; and no text, which Direct2D does not draw (such a drawing
    shows the avatar's own letter instead).

  Refused markup leaves the letter, as does markup Direct2D cannot read. The drawing's surface is the avatar's size
  (`RasterizePixelWidth`/`Height`), whatever size the markup declares. Every other picture goes to the bitmap decoder.
- Disk: images the server marks `immutable`, or whose name holds a revision while nothing forbids keeping them
  (`ArtworkCacheKey.IsRevisioned`; object storage says nothing on caching for what was stored before Silo Server 0.24), in `cache\artwork` under the data directory, 512 MB, the
  least recently used deleted first, in the background. File names are hashes of the URL without its
  signature. Temporary files of writes that never finished are swept on the first write of a run. A downloaded image is
  handed out first and written after that, so a slow disk (or a virus scanner that looks at each new file) never holds
  back a picture. Until its file is written, a request that finds it gone from memory waits for the file instead of
  downloading again, and an image forgotten meanwhile (`Invalidate`) loses its file as soon as it is there. A prefetch
  worker does wait for the file before it takes the next image: the disk sets the pace of a long queue.
- Prefetch: rows and grids queue the artwork of their cards as they arrive (`CardArtworkPrefetch`), and a
  series page queues the episode stills of every season, the season to play first, until the page is left. Four workers
  fetch them beside the downloads for images on screen, so a long queue never delays those. The episodes read for the
  stills show when their season is picked, unless the viewer's state changed since (`ItemDetailViewModel.TakeReadAhead`).

### Cards

Rows and grids (`MediaRow`, `MediaGrid`) are `ItemsRepeater`s that recycle their cards (`MediaCardView`): a card
scrolled out is given the next title, so what a card does per title is what scrolling costs. Every gen2 collection
also walks all live XAML that .NET holds (the reference tracker), so its pause grows with the cards alive.

- A card shows a title in this order: the thumbhash's blur at once, its badges, its texts, then its artwork. While a
  scroller moves fast the artwork waits (`ScrollMotion`); fast is told by the area of cards that passes each second
  (`ScrollPace`), not by pixels: a wide window brings 18 posters with each row, one 1,600 wide 8. Measured at 2,400 pixels
  a second in a window 3,840 wide and at 5,000 in one 1,900 wide: every poster sharp, where 32 % and 11 % were at the old
  limit of 1,500, and no more long frames. At 4,000 in the wide one the artwork would bring three times the frames over
  50 ms. A card just made also waits for its first measure, so the artwork is decoded at the height it shows (`DecodePixelHeight`), never a guess; a card whose width then changes by
  more than a tenth (another poster size, a breakpoint, a row's card given its width) decodes it again. Artwork
  that took longer than 100 ms fades in over its blur, in 300 ms, or in 150 ms when it was in the cache (a hidden still always in 300 ms). Artwork that
  fails, also such a decode after the artwork showed, leaves the blur, or without one the title, in its place.
- The artwork cards showed last stays decoded (`ReadyPictures`, 96 MB: about 350 posters at 100 %), so a library opened again shows its
  posters sharp in its first frame, without the blur (`MediaCardView.Ready.cs`). A `BitmapImage` held on to draws at once in
  another `Image`, also long after it left the screen, and raises no `ImageOpened` there. A kept picture serves cards up to a
  tenth wider and down to half as wide; while a page scrolls fast it waits as any artwork does. All are let go when the
  display's scale changes or the graphics card loses its surfaces. Measured switching between two libraries, 25 and 32 posters in view: sharp about 100 ms after the cards came and
  then 300 ms of fading before, in the cards' first frame after.
- A recycled card reuses what it has: badge views that draw the same badge only change their word
  (`CardBadgeViews.Reuse`), brushes are shared per colour, styles and brushes are looked up once, and its size,
  badge placement, subtitle style and caption colour are set only when they differ from the card before. Each new
  WinRT object would add memory pressure toward a blocking full collection (see Decoding above).
- A badge's shape (fill, border, corners, shadow) is a picture that every badge of that shape shares (`BadgePlate` in Core
  draws it, `BadgePlates` keeps it), stretched between its two ends to the badge's width; its icon and word are text on it, in
  a panel of their own (`BadgePanel`). A library shows four badges a card, and WinUI draws every border with round corners
  anew: as a `Border` with a `Grid` in it, badges took two thirds of the time a page of cards needs. The picture is made for
  the screen's own pixels, and the badge's size and place are rounded to them, so its edges are as sharp as a border's.
  Measured with 90 cards, their artwork left out: given other titles 103 to 53 ms, made anew 350 to 230 ms.
- Thumbhashes are decoded on the thread pool when a list arrives (`Thumbhashes.Warm`, from `CardArtworkPrefetch`);
  the UI thread only makes the 32 px bitmap, and keeps the latest 256.
- Repeaters make cards half a screen past the view on each side (`VerticalCacheLength`/`HorizontalCacheLength` 1, Home's
  rows too), not ItemsRepeater's default whole screen: on an ultrawide window that halves several hundred live cards.
- Switching pages sets the sidebar's pane mode only when it changes: NavigationView lays itself out again for every
  mode it is given.
- No repeater template has a Granary control as its root: the skeleton, the rows and the credit cards sit in a plain
  `Grid`. WinUI ties each element a repeater makes to its template (`RecyclePool.OriginTemplate`), the template to its
  recycle pool and the pool to the repeater, so the walk from a Granary control at the root took in the whole repeater.
  Placeholders never come back once their titles arrive, so each grid kept a pool of skeletons, and each of them walked
  the grid's thousands of references: 1.15 of 1.6 million references per collection. Guarded by `TemplateRootTests`.
- The lists of cards (`MediaGrid`, `MediaRow`, Home's rows, the episodes, the credits, Live TV's channels) take their
  elements from an `ElementPool`, not from the template itself. A plain root was not enough for them: each card's `Button`
  is held by .NET for as long as a handler ran on it, so after a library was scrolled 158 Buttons walked the whole grid of
  4,291 objects each, and the collection after it held the window 0.8 to 1.7 s. The pool loads the template itself, which
  leaves nothing on the element that leads back to the list, and keeps what the repeater lets go: an item that comes back
  gets its own element first, which then has nothing to change. Walk per collection 573 to 28 ms, references found
  912,927 to 38,928. One pool belongs to one repeater, and its properties are named as WinUI names them elsewhere
  (`ItemTemplate`): the XAML compiler writes empty accessors for one called `Template`.
  The pool knows its elements by weak references only. WinUI holds the pool where the collector cannot see that a waiting
  card leads back to it (pool, card, repeater, pool), so a title left while one waited kept its whole page for good: 8 of 12
  film pages, each of which made every later collection longer. The repeater keeps the cards as its children, and a weak
  reference finds the same native element even after .NET's object for it was collected.
- Home and the library stay in the window while another page shows (`PageStop`). A frame takes the page that is left out of
  the window and puts it back on Back, and WinUI then loads and lays out each of its cards anew, which was most of the wait:
  0.19 to 0.24 s to a library on a 3,840 px window, 0.07 to 0.1 s without it. So the frame goes to an empty page in their place, a
  stop, which shows and hides the page beside the frame. The stop is what the back stack and the page cache know;
  `MainWindow.ShownPage` is the page the viewer sees. Nothing on a hidden page is unloaded: what a control stops in
  `Unloaded`, such as loading pictures ahead, it also stops when `PageShows` tells it, and a page's own work in `Leave`.
- A page the frame does not keep and that shows a view model of the whole app, as Settings does with the sidebar's, calls
  `Bindings.StopTracking()` in `OnNavigatedFrom`. The bindings' listener stays with that view model and holds whatever else
  the page shows; Settings' search leads back to its page, so every Settings page opened stayed in memory (`LeftPageTests`).
- The watch status in a card's top right corner (`MediaCard.ShowsWatchedMark`, `EpisodesLeft`) is the watched mark or the
  count's pill, each made when a card first needs it (`x:Load`) and sized by Core's `WatchStatusLook` with the artwork
  (`MediaCardView.WatchStatus.cs`). They stand outside the badges' scaled layers, so that the status has the corner itself as
  on the web; the card's own status ("NEW") stands under it. What they show is
  Core's: the mark by the card's session state (`MediaCardActions.StateOf`), the count by `MediaCardActions.EpisodesLeft`
  (with `UnstartedCountSetting` on, also of a series or season not started, `MediaCard.UnstartedEpisodes`),
  which leaves out every card of a title the session marked watched or unwatched from a card (kept by content id beside
  the session's changes, also for a mark that failed, and dropped with them when the session or profile changes). A
  change that fails goes back to what the session had set before it, or to none: a state kept for it would stand over
  every later read of the title.
- A card's badges are two `CardBadgeLayer` panels, one for the foot, which fades under the pointer. Core decides everything
  that needs no text measured: which badges show and what they say (`CardBadges`), a style's sizes and colours with the
  profile's own changes in it (`OverlayPreset`), how a badge fits beside the watch status (`TopBadgeFit`) and where the
  foot's rows and a band's marks go (`BadgeLayout`). The layer makes its views (`CardBadgeViews`) in its own measure, once
  per layout however often a recycled card's badges, status and size changed before it, and keeps a view whose badge draws
  the same but for its word. Shadows are plain borders and copies of the word, not compositor blurs: a grid shows them by
  the hundred while it scrolls.
- The marks of a page's own title cost the other cards nothing: a movie's This film in its box set's row
  (`MediaCard.CurrentMark`) and the ring of a series page's current episode (`MediaCardView.IsCurrentEpisode`, which the
  row sets as it makes a card and when the episode changes) are made (`x:Load`) for the first marked card only. The rows go
  to that card once their list is laid out and the scroller's range reaches it (`RowCentring`: in the middle of the box
  set's row, one card before it at the start of the episodes'), following layout for at most 20 passes, so a row that
  stays hidden stops listening.
- A Continue Watching card's New Season pill (`MediaCard.CaptionBadge`) costs the other cards nothing: its line, a caption
  text of its own with the pill after it, is made (`x:Load`) for the first card that has one and stands in for the plain
  caption while it shows; a recycled card without one shows the plain caption again.
- The links under a card (`MediaCard.Links`, `CardLinks`, `MediaCardView.Links.cs`) add no element to a card, and no
  handler to a card no pointer has come to: the caption has a fill without colour (one brush for all cards), so the
  pointer handlers every card already has hear the pointer there. Each move reads the pointer's place once: above the
  caption it is on the artwork and nothing more is looked up; on the caption the line under it is found among the text
  blocks. Core decides what shows where (`CardHover`: the artwork's look or a link, never both), which lines go
  underlined together and what a title line opens; the card sets `TextDecorations` on the lines that change and, only
  while the pointer is on it, one of two shared cursors.
- A click on a card's title line stays the button's click. A card whose title opens a series gets, the first time a
  pointer comes to its caption, one handler for its own presses and two on the button around it (a key on its way
  there, the pointer's capture lost), and a `HeadingPress` that notes a press beginning on that line. When the button
  clicks, the row or grid asks the card first (`TryOpenHeading`, then `CardClick`, both rules in Core). Nothing is
  marked handled and no gesture event is waited for, so the click cannot be lost: the first version handled the press
  and opened the series on `Tapped`, which rested on WinUI still raising `Tapped` after a handled press.
- A hidden episode still (`MediaCard.BlursImage`, the profile's spoiler switches) costs the other cards nothing and itself
  less than a picture: its image is made (`x:Load`) for the first card that shows one, and it is a pre-blurred decode
  rather than an effect (Win2D, which a `GaussianBlurEffect` brush needs, is not in the app). `SpoilerArtwork` decodes the
  cached bytes an eighth as wide as the card shows them, on the thread pool, blurs them there with a Gaussian of 3 of those
  pixels, edges extended (`SpoilerBlur`: the web's 24 px at the card's size), and the card stretches the 30-odd pixels
  over its artwork, a tenth larger as the web's `scale-110`. The sharp picture is never decoded for it, nor shown when
  the blur fails: the thumbhash stays. The latest 48 blurs are kept by picture and width (`BlurredStills`), so a card
  shown again only makes its bitmap. Home's hero and banner take the same path for a hidden backdrop
  (`BrowseHeroTitle.BlursBackdrop`, `BackdropLayer`): at the hero's width the decode stops at 128 px (a 1,660 px backdrop
  is blurred by 1.9 of those pixels), stretched over the backdrop's box without the card's growth, and it fades in over
  the thumbhash as a sharp backdrop would; a wider window does not make it again (`BrowseHeroLayout.StepFor`). The hero
  takes a title whose blur changed as a new picture, so a switch fades the backdrop over while the logo stays; a picture
  that becomes hidden is let go at once rather than faded over. Until the profile's switches are read
  (`EpisodeSpoilerState.Loading`), Home makes the banner's and the hero's titles as if images were hidden
  (`HomeViewModel.TopSpoilers`), and it looks at the settings' state on the UI thread's next turn, after the switches the
  read brought, so a hidden still never shows sharp in between.
- A card whose look changes while it shows, as a download's progress, comes to a grid as a `LiveCard`, which `MediaGrid`
  shows with a template of its own (`MediaCardTemplateSelector.Live`) that follows `LiveCard.Card` in place: the same
  button and card, so the card keeps its place and the focus. Replacing a `MediaCard` in the list would have the repeater
  make the element anew and take the focus off it. A card given the same title again keeps what the pointer did on it
  (its play disc and buttons), and with the same picture its artwork (`MediaCardView.KeepsPicture`) rather than going back
  through its blur, unless that picture failed.
- A card that had the focus and leaves its grid's list (a download deleted from its menu) hands the focus to the card
  now in its place, or the last one (`MediaGrid.Focus.cs`): the grid sees the focused card cleared (`ElementClearing`;
  the repeater keeps a focused card it only scrolled away), takes its place from the repeater then, not from when it
  took the focus, since cards before it that came or went since have moved it, and, once the change is laid out, focuses
  that place when the focus went nowhere. Focus the repeater or the viewer put elsewhere stays there. A grid left
  without cards asks the page above it (`ICardFocusHost`; the Downloads page moves on to its other grid), and a series'
  downloads page moves on to the next season when one goes with its focused card.
- A card's bar is in percent (0 to 100), the value screen readers say. A card whose lines change as it shows names itself
  by `MediaCard.AccessibleLines` instead of them, so its name stays while its bar moves; `MediaCard.ToolTip` gives its
  whole status where its lines show it in parts, and `MediaCard.PlainSubtitle` sets a poster's second line in the
  caption's style, which holds more than the overline.
- A download's artwork comes from its file on this PC (`MediaCard.LocalImagePath`), read on the thread pool by
  `LocalArtwork` and decoded as wide as the card, never through a URI, which could misread a `#` in a folder's name.
  A file that cannot be read is reported once the card shows its bitmap, never before `LocalArtwork.Load` returned (the
  read always yields), so the card counts it as failed and its next look reads it again. A hidden still (`BlursImage`)
  is blurred from that file as a server's is (`SpoilerArtwork.LoadFileAsync`), never decoded sharp, and not kept with the
  server's blurs; one that fails is read again with the card's next look.
- Timers tick through `WeakTick`: a `DispatcherQueueTimer` is not a XAML object, so a Tick handler holding its control
  was a cycle the collector cannot see through. A grid's timer kept its page (through the page's scroller) after the
  frame let it go: with a small page cache, nine copies of a list page were alive. Every control with a timer, the
  player page's too, follows the same rule, guarded by `TimerTickTests`.
- The full collections XAML asks for come from WinUI itself: whenever the process's working set has grown 50 MB, and
  when XAML's own memory stops changing (`DisconnectUnusedReferenceSources`, microsoft-ui-xaml#12113); CsWinRT's memory
  pressure (1,000 bytes per wrapper, CsWinRT#2594) starts more. Neither has a switch, so each one has to be cheap, and
  those WinUI asks for wait for a quiet moment (below).
  Nearly all of a pause is the walk before the collection starts, and it grows with the XAML objects .NET holds: about
  25 per card (named parts, handlers), some 26,000 at a thousand cards.

Measured at 1920 px with compact posters, two runs each: share of time the UI thread stalled over 50 ms in fast
sidebar switches 32 % to 9 %, paging down a 5,215-title grid 78 % to 5 % (19 to 125 frames a second), paging back up
58 % to 3 %; GC pauses over the runs 4.1 s to 1.3 s, memory 760 to 565 MB. Maximized on a 3840 px ultrawide it is
not smooth yet: fast switches stall 81 % to 61 %, paging the grid 95 % to 89 %, GC pauses 50 s to 19 s over a run,
memory 1.6 to 1.05 GB, and single gen2 pauses that XAML starts (DisconnectUnusedReferenceSources) still take up to
5.5 s: the live cards of the cached pages are what each collection walks. With the plain template roots and the weak
timer ticks, a minute of fast switches and scrolling, maximized on the ultrawide: UI thread silent over 0.7 s 8 times to
4, the longest GC pause 2.8 to 1.9 s, GC pauses 20.8 to 13.3 s.

WinUI's full collections run while the viewer does nothing (`QuietCollections`). A title's page grows the app by more than
the 50 MB WinUI waits for, so the collection came right after the page opened and held the window while the viewer
already scrolled it. `CollectionHost` stands where WinUI asks for one (`IReferenceTrackerHost`, a public interface of the
Windows App SDK): a copy of .NET's own host that only notes the wish. `CollectionTiming` lets it run after three seconds
without mouse, keys, controller or a new page, also while another window is in front; one that waited a minute, or was
asked for eight times (400 MB), takes the next pause of 0.7 s. .NET has no public way to its host, so the copy is made
through its internal `ReferenceTrackerHost`; without that, WinUI's collections run as they come and the log says so
(`CollectionHostTests` fails first). The log names each one with the time it waited and took.

A card's own changes (`MediaCardActions`) show at once and are kept by content id; `ChangeStarted` tells of each with
the state before and after, and `ChangeAnswered` whether the server took it. The Watchlist follows both while it shows:
a title its card takes off the watchlist leaves the grid at once (`LibraryGridViewModel.Remove`), and the answer settles
it or puts it back (`Settle`, `Restore`); a card's other changes leave it. The grid loads by window at list positions
(the window cursor fences insertions only, so a seek after a removal counts the new places), so a title taken out or put
back moves those after it by a place (a title put back goes where it was among the others still out). Once every removal
was answered, while titles after the first moved place are still to load, or a page landed meanwhile at places the
server counted otherwise, the pages from there on are read again where they now stand. Each answer is matched to its own
change (`CardChange`), so another change of the title answering meanwhile settles nothing; a list read again while a
removal is on its way (another sort, a Retry, a refused cursor) loses the title when the removal goes through, and one
that lands only after the answer is read again on the next visit. Its own change needs no reload on the next visit when
it took the title out of the list shown and nothing else changed since the list was read (`ViewerStateChanges.Version` one ahead; the events lane takes the
server's news of it for its echo); a failed one is read again then, since a request lost on its way back may have gone
through.

## The server's branding

`ServerAccent` (Core) reads the active server's branding (docs/api-contract.md, 6.5.1) and offers its accent (`Palette`),
its wordmark (`Wordmark`) and its square mark (`Mark`). Both pictures are taken only from the server itself
(`OnTheServer`), the remembered ones too, and remembered with the server (`SavedBranding`), so they show at once on the
next start. Granary has its own name and logo; Silo's own wordmark and mark, which the web falls back on, are never shown
for a server.

- `MainWindow` draws the page glow once in `Stage`, behind both the frame and the Home and library pages kept beside
  it. `AccentPainter` recolours the same `SiloPageGlowBrush` when the server changes. `ShowChrome` uses the common 8 %
  strength from `PageGlow` and leaves room for Settings' or Admin's own sidebar. A new page with a clear background gets the
  glow without adding a brush or watching the server.
- **The sidebar's top** (`MainWindow.Wordmark.cs`) is the NavigationView's `PaneCustomContent`, not its `PaneHeader`:
  NavigationView collapses the header in the rail (`ListSizeCompact`), and the entries moved up and down under it as the
  rail opened and closed. The custom content stays in both, and holds one link with both looks in one cell: the name or
  wordmark for the open pane, the mark for the rail, in the entries' icon column. `ShowPaneParts` switches them with the
  pane, by opacity only (a 150 ms cross-fade, as the web's), so the top keeps its height. A server without a mark, or one
  whose picture failed, is shown by Silo's own mark (`SiloMarkFallback`, the brand file `silo-mark-flat.svg`, unaltered at
  26 px with its clear space; Assets/Brand/NOTICE.txt). With Server logo off the rail shows nothing there, and the link is
  then neither clickable nor read out.
- Each picture decodes at its shown height only; a load failure logs a warning without the address and falls back (the
  name for the wordmark, Silo's mark for the mark).

## Server playback

A title plays through one `ServerPlayback` (Granary.Core) per start of the player page; the page's
`PlayerViewModel` shows its state in the title's own time and passes seeks to it. The protocol is in
[api-contract.md](api-contract.md), sections 8 to 10.

- **Before the plan** (`PlaybackStarter`): watch detail, the file played last (else the first whole file), the
  start position (the resume point, minus this PC's Rewind on resume from 30 s on as Android rewinds (`ResumeRewind`,
  read at each start, 0 by default), 0 to start over, sent explicitly; restarts and file switches keep the exact
  position; a position handed over from outside, `PlayRequest.At`, which only a title a paired phone starts gives (see
  "Phone remote"), is taken as it is, unrewound, while it lies before the file's end, and past it the resume point
  decides; such a title is bound to the sign-in it was started for, `PlayRequest.OnlyFor`, and starts nothing for
  another), the profile's
  quality and bitrate cap (`PlaybackPreferencesReader`), the server's capabilities, and the device report:
  `MpvDeviceProbe` reads the GPU's D3D11VA decoder profiles, and logs them once; HEVC, VP9 and AV1 count only with
  hardware, unless this PC's choice of direct play without hardware decoding (`IPlaybackDevicePreferences`, read once when
  the title starts and kept through its file switches and new attempts) adds them for direct play and claims HDR tone
  mapping; HLS keeps the list without them. Each start and file switch logs what the report declares, and each plan the
  server's reason (`ServerPlayback.Diagnostics.cs`).
- **Starting a stream.** Settings, playback capabilities and watch detail can be read concurrently. The watch
  detail still waits for pending track choices. A failed watch read takes precedence over an unavailable capability.
  A decision waits for the reads. The local log records time spent preparing, obtaining the decision, setting up
  the stream, opening it in the player and reaching the first playback event. Only the first successful load of
  a title emits this line. The final two measurements use mpv's file-loaded and playback-restart notifications.
  If they arrive together the final interval can be zero. These timings describe playback startup and do not
  measure display hardware latency. Silo's existing `first_frame_ms` and route events keep their original meaning.
- **The detail page's pickers** (`PrePlayPickers`, `ItemDetailViewModel.PrePlay`): the Version, Audio and Subs of a
  movie or episode, shown from the catalog item with the same rules the start applies (`ChooseVersion`,
  `SubtitleAutoSelection`). Play passes the viewer's picks on as the `PlayRequest`'s `PrePlayChoice`; the starter takes
  its file (pinned with `allow_alternate_versions: false` when the version itself was picked, a Watch Party's
  `PinnedFileId` stays apart), starts with its audio as the version's `EffectiveAudioTrackIndex` and its subtitle as
  `SubtitlePick`, the same places the player's own picks go. Audio and subtitle picks are saved through
  `TrackChoiceWrites`, one app-wide queue in pick order that the starter settles before it reads the watch detail. A
  queued save belongs to the server and profile active when it was made: it goes out only while they still are, bound
  to that profile so the authentication handler sends it as no other (`SiloRequestOptions.Profile`), and a switch drops
  the old owner's saves, cancelling the one on its way. A Watch Party's start does not wait for the queue:
  `PrepareAsync` takes the `PlayRequest` and knows a room by it. A page reads its own item again once its own saves are
  done and takes only the newest answer, and a failed save puts its picker back on the choice the server kept; a menu
  fills its rows as it opens, so a read meanwhile does not rebuild an open one.
- **The plan**: its stream URL must lie beneath the saved server, or, where the server offers
  `authorized_media_origins_v1` and the start confirms it, be the session's own stream on a proxy node
  (`PlaybackUrl.ResolveStream`, Apple's rules). A node URL the client refuses, or a node stream that never
  shows a picture, goes back as `sourceRefused` (once per chain), and the server replays the plan at home. `MediaAuthorization` checks
  the login and profile before the load and hands out the bearer and profile headers. mpv plays through the
  media proxy (below) and gets no credential. The plan starts at its own `player_start_seconds`; positions shown, reported
  and sent are source time (`player + timeline_offset_seconds`). A direct play (`original_http`) is the file
  with all its audio tracks, so the load selects the plan's audio track (mpv `aid`, the ordinal plus 1);
  otherwise mpv would play the one the file marks as default. Streams the server makes carry only that track.
  Each load starts with no subtitle (`sid=no`): mpv would otherwise show a track the file marks as default, a
  second authority the Android client switches off as well. The plan's track follows once the stream plays.
- **Audio tracks** (Apple's and Android's behaviour, 8.8): the menu lists the playing file's tracks with the
  one that plays checked. In a direct play the pick switches in mpv (`aid`), checked by reading back the track
  that plays (a switch that did not take puts the track before back); otherwise, or when mpv refuses, a
  `track_change` replan asks for a stream with that track, from where the viewer is. A refused track change
  leaves the stream that plays alone. The pick then goes with every later replan and reload, a new attempt starts with it, and
  every load names its audio stream (`aid=auto` without one), so a switch never carries over to the next file.
  A pick made while the stream is being replaced or replanned applies once the new one plays, unless an edition
  fallback changed the file meanwhile. Only the viewer's picks are
  saved (`PUT /api/v2/audio-prefs/{series or title}` with the ordinal, the language when it is a tag the server
  takes, and the catalog's signature of the track), in order, and closing the app waits for them with the stop.
- **Subtitles** (8.8, 8.8.1, 9.6): the start sends the track `SubtitleAutoSelection` resolves from the watch
  detail's effective fields, Android's AutoSubtitleResolver ported (a saved series signature first, then
  language, forced and SDH rules; embedded before external before downloaded; burn-ins last), as a combined
  ordinal; leaving it out means none. Once a load's stream plays, its track shows: an embedded one of a direct
  play from the file itself (mpv's track with that FFmpeg index), anything else from its sidecar, opened as a
  media-proxy route of its own and read with `sub-add` off the UI thread, at a delay of
  `-timeline_offset_seconds` (cues are source time). A burn-in shows nothing in mpv. A pick switches in the
  player where Apple's client does (off, any sidecar, an embedded track of a direct play), and is replanned with
  `track_change` otherwise, for one to leave a burn-in; it goes with later replans, a new attempt starts with it,
  and it is saved to `/api/v2/subtitle-prefs` (never with `show_forced_subtitles`, which would pin the profile's
  forced setting on the series). A sidecar that arrives after another load or pick is not shown, and a new load
  closes the sidecar routes of the one before.
- **Added subtitles**. Add Subtitles stores one through `SubtitlesApi` (`/api/v2/subtitles/search`, `download`,
  `upload` as a form, `detect-language`, `providers/status`, all with the profile's headers). For a download,
  upload or finished AI job, `ShowAddedSubtitle` picks the stored track as Android does. It matches
  `stored_subtitle_id`, falling back to `sync_key` (`stored-{id}`) or an older server's `downloaded_subtitle_id`
  in the URL. A reused translation may already be listed. Otherwise it replans with `track_change` to refresh
  the inventory, reloading the stream where the viewer is. A plan already on its way may list it too. If it
  does not, one more is asked for after it. Another session or file drops the pick.
- **AI subtitles**. `SubtitleAiViewModel` follows a server playback while the subtitle menu is available.
  It reads capabilities once per file and session, and the viewer's quota on opening the dialog. Closing the
  dialog leaves the job running. As on Android the player follows its saved job, polling every 1.5 s with
  backoff on read failures. The viewer can retry the read after repeated failures or ask Silo to cancel.
  Changing the account, profile, server, playback session or file stops the reads and drops late replies.
  The app's `SubtitleAiApi` guards against repeating a create that might have succeeded (api-contract 9.9).
- **Marker edits** (`marker_edit`): `AccountPermissions` offers the button as Silo's web does (the permission, or
  an admin acting on the primary profile, read from the profile list once per page). Save sends only the kinds that
  changed to `PUT /api/v2/markers/files/{file_id}` (`MarkersApi`; a cleared kind as null, so a scanned marker is not
  rewritten as manual), through `ServerPlayback.SaveMarkersAsync`, which takes the server's answer as the playing
  file's markers at once: the skip pills and the seek bar follow; a marker read still on its way is dropped.
- **Issue reports** (api-contract 7.20). The title page and the player share `ReportProblemViewModel` and
  `ReportProblemPanel`. A server stream offers its `PlaybackReportSource` after the first frame and between plan
  changes, so a new session or version cannot be paired with the previous stream's time. Opening the form takes the
  source time and mpv's measurements once. The request keeps those values across retries. The form closes when the
  viewer leaves or a new title starts. `IssueReporter` ties the playback, capability check and submission to the
  original server, account and profile. The authentication handler checks the account and profile again on the wire.
  No stream address, file path, driver text or credentials enter the report.
- **Subtitle look in the player**: the Appearance panel edits a `SubtitleAppearanceEditor` (shared with Settings);
  each change goes to mpv at once and is saved through `IProfileSettings` as the profile's, one save after another
  and only the latest of those waiting, clearing this device's row once when it has one. "Use fallback style"
  resets both rows and reads the effective value back. A new title reads the profile's look afresh.
- **Quality, file and speed** (8.7, 8.11): the plan's `available_qualities` (an older server's `original` rung left
  out) and `active_quality` make the menu; a pick replans with `quality_change` from where the viewer is, and later
  replans and attempts ask with it too; it is not saved, as on the web. Another file of the title starts a new
  attempt (and session) at the position, with its own automatic subtitle choice. A quality or a file the server refuses
  leaves the stream that plays, and the one asked for before stays the one later attempts ask for; a pick made while
  the stream is being replaced goes out once that is done, as an audio pick does; so does a seek, and a stream that
  broke off meanwhile reconnects once the refusal is in. The speed is mpv's `speed`, read
  from this device's `player.playback_speed` and saved there once it settles for a second (a drag passes several
  stops), or at the stop.
- **Audio delay** (6.6): mpv's `audio-delay`, positive for later sound as Android's `DelayAudioProcessor` has it, from
  this device's `player.audio_sync_ms` (±5 s). `AudioDelay` is one for the app: the playback reads the value in a batch
  of its own, so a server that refuses the key keeps the other settings and plays without a delay (no row, no Sound); it
  takes the value unless a change made here is still on its way, keeps the one this run knows when the read failed if it
  is the acting profile's on this server (`AudioDelay` remembers whose value it holds) and plays with none otherwise,
  sets it at the start, and follows `Changed` until its stop, as Android's `SiloPlaybackService` does. Settings →
  Playback → Sound and the player's settings menu change it (a local file starts with the delay as far as this run knows
  it and follows a change made in Settings, and a step there goes only to the engine). A change belongs to the server
  and profile acting when it was made: it is saved at `profile_device` once it settles for a second, or as the window
  closes (`PlaybackStops`, which waits within its budget for every profile's saves still on their way,
  `SaveAllNowAsync`), to that server and bound to that profile (`SettingsApi.SetValueAsProfileAsync`), so a server
  switched to meanwhile does not lose it (the one before stays signed in) and a profile its server no longer acts as is
  never written for the new one. Saves of one profile go one after another, so the latest value is the one its server
  keeps; another profile's never wait for them, so a save that hangs on one server does not hold back the profile acting
  now. Switch Profile and Logout in the sidebar save a waiting change first, waiting 2 s at most; a save that fails or
  does not answer does not stop them. A timer that was due as a later change came saves nothing; a failed save is logged
  and the value holds for this run; a read that answers after a change made here, once another profile acts, after a
  newer read was taken or after a save of that profile went through, is dropped, as its answer is older than the value
  held. A title's read, which goes with its other playback settings, is numbered before they go out
  (`AudioDelay.StartRead`) and kept to the same rule, so a save done meanwhile is what the title plays. mpv moves only
  the sound: subtitles keep to the picture, so the subtitle delay and subtitle sync, both timed against the picture, are
  untouched.
- **Markers** (11.1, 11.2): the playing file's intro (its single projection, as Android takes it), recaps, credits
  and previews come from the watch detail, then from a second read that names the file once its first frame
  shows (`file_id`, which makes the server fill markers it finds on demand); a failed read changes nothing.
  `MarkerPrompts` follows the position: with `playback.intro_skip_mode` `ask` the intro offers "Skip Intro" for 10 s
  of playing time (Silo's apps' constant; the design on silo-server's main and the web still say 5 s) (a pause stops the clock, a stall only after 1.5 s), and after that, until playback leaves the
  intro, without a timer while the controls show (`FollowControls`, fed by the page through
  `PlayerViewModel.AreControlsShown`; the pill says `WithControls`, so the page gives it no focus and no keys from
  elsewhere), `always` skips it and offers "Watch Intro";
  a picked, turned away (Esc) or settled intro is not offered again in that playback. Recap, credits and preview
  get a pill on the same `ask` rules whatever the intro mode, as Silo's apps time them: 10 s with their own clock, then
  back without a timer with the controls; a pick or Esc resolves the part. The part's pill waits behind the intro's with
  its clock standing, and `PlayerViewModel` stands both clocks while the Playing Next screen covers them or a
  room's guest cannot seek. They skip themselves once where `playback.auto_skip_recap` or `auto_skip_credits` say so,
  as Apple's client does, which resolves them too. The settings are read as their own batch; an unknown mode neither prompts nor skips.
  Each part carries where its kind came from (`MarkerProvenance`, from the watch detail's or a save's singular range,
  and part of the part's equality, so a read that names another source is news); where
  `playback.show_marker_confidence` or `show_marker_source` say so, the pill has a line naming it, as the web's
  `lib/markerProvenance.ts` words it. The two are read as a batch of their own, so a server from before them keeps the
  line off and the rest. Both a read and a pick are judged by where playback is at that moment, which the player hands
  in (`SkipOrigin`: a seek on its way, else the position), not by the last update's position: the engine reports a
  seek only some time later. Another read keeps a showing pill, the recap's, credits' or preview's too, only while its
  part as measured now holds that position and does not skip itself; the next update offers it again where it is. The
  undo pill stays regardless, as its pick only goes back. A pick of Skip Intro or a part's pill seeks to the part's end
  only from inside it, one of Watch Intro to the intro's start only from that start on; otherwise the pill goes without
  a seek. Skip Intro pressed outside its intro leaves the intro unresolved, so playback entering it offers it again;
  Watch Intro pressed before the intro settles it, so it plays when playback reaches it. Either way a pick never seeks
  over what is not marked.
- **Next episode** (10.7): the playback names its episode (series, season, number); `UpNextSource` reads the
  current season's episodes, and when none is later, those of the lowest later season that is not specials, and the
  smallest (season, episode) after this one plays next. `NextUpFlow` decides what shows: the Playing Next screen (the
  web's post-roll) when playback crosses the length less `playback.next_up_prompt_seconds`, or, with
  `playback.auto_play_next_preview` on, the start of the end credits (`EndCredits`, the server's own rule, read from the
  markers known at that moment; not when the credits skip themselves), and at the end a countdown (10 s, or
  this PC's `next_up_countdown_seconds`), when
  `playback.auto_play_next` is on, the viewer did not turn the prompt away (Keep
  watching; Skip Credits or Skip Preview pressed after it takes that back, `NextUpFlow.SkipCredits`), and fewer episodes in a row started
  by themselves than Settings' Still watching prompt allows (`AutoPlayStreak`, Android's pass-out gate; 3 by default,
  Unlimited never holds back), and the sleep timer does not hold it (`NextUpFlow.Hold`). With `playback.next_up_enabled`
  off, read in a batch of its own at each start, an episode ends as a movie does; a shuffle keeps its screen. The next episode starts as a new playback
  from 0; the saved track preferences carry the picks over. The transport's previous and next episode buttons start
  theirs from the resume point, as the web player does for the viewer, and exactly there, never rewound, as Android
  changes episode (`PlayRequest.ResumeWithoutRewind`); the previous one is the largest episode before
  this one in the current season that has a readable file, as the web finds it, none before the season's first.
- **Shuffle** ([10.8](api-contract.md#108-shuffle)). `ShuffleAction` checks the scope for the page's server and
  profile. A page left, a different collection opened or another start of the player overlay invalidates a late
  reply. `PlayRequest.Shuffled` carries the server's shuffle and the sign-in that owns it. `ShufflePlayback` supplies
  the offer to `NextUpFlow` for movies and episodes alike. No neighbouring episode is resolved, so the transport,
  taskbar and phone remote have no sequential step. A read when the prompt opens can replace a missing title.
  Pick Another and Play Next Up supersede that read and exclude each other. A failed change pauses the countdown
  until the viewer retries. A successful Pick Another releases only that pause, so a sleep timer, the Still watching
  prompt or the viewer's own choice can still hold the next pick. Cancelling the prompt, leaving the player or
  choosing On Deck drops any outstanding change. As in Apple's `PlayerShuffleState`, a retry names the
  item that played, even if a read finds the server already on the next one. Only a successful automatic advance
  counts toward the Still watching prompt. As in Android's `PlaybackParts.kt`, a multi-part movie or split episode
  starts at its first part and plays each later part of the same edition before the next pick.
- **Volume** (`PlayerViewModel.Volume.cs`; the web's `player-volume` and `player-muted` in localStorage): this PC keeps the
  viewer's volume and mute (`IPlaybackDevicePreferences.Volume`, `volume` and `muted` in `playback-device.json`), and
  `PlayAsync` sets both on the engine as each title starts, a Watch Party's and a direct file included, since mpv keeps
  them across files but not past a start of Granary. Only the viewer's changes count (the slider, M, the volume keys, the
  minimized bar's): a volume the engine reports by itself, a new mpv's own or an administrator's `set_volume`
  (`ServerPlayback.Control.cs`), plays but is not kept, and Mute keeps the viewer's own level with it. The room of a Watch
  Party never changes either. Who set the value decides, not a comparison with the engine's: a value shown from an engine
  snapshot (`ShowVolume`) is the engine's, any other the viewer's, and it always goes to the engine, with an unmute when
  a mute shows or the engine has one, unless an unmute is on its way. mpv reports a volume or mute a moment after it was
  set, so what was asked of it (a change, a title's start) shows until mpv reports it, or for a second at most after it
  was asked (`RequestHolds`, for the volume and the mute each, so the slider moving keeps no mute waiting): a snapshot
  taken meanwhile does not move the slider back, and the next Mute toggles what shows, so quick presses take turns. A first
  Mute without a kept volume keeps the level the engine plays at. A change is saved once it has settled for 500 ms on
  the player's `TimeProvider`, and at once by `Leave`, which closing the player, the window and `Dispose` all go
  through. Set after mpv read the viewer's mpv.conf, and kept against its profiles ("Your own mpv.conf"), a kept volume
  and mute win over a `volume=` or `mute=` there; without a kept one nothing is set, so mpv.conf keeps its say. A
  `volume` that is not a number or a `muted` that is not true or false in the file only loses itself.
- **Sleep timer** (`PlayerViewModel.SleepTimer.cs`; the apps' `SleepTimer` and `SleepTimerController`, the web's
  `SleepTimerMenu`): a duration counts on the player's `TimeProvider` once a second, whatever plays, pauses or loads
  meanwhile, so it runs on into the next episode, and then pauses what plays, with no fade (a title already paused is left
  as it is). Run out while the next title loads, it pauses that title once it plays; at an episode's end, it stops the
  countdown to the next one; after a failure it just ends. In a Watch Party
  the viewer leaves the room instead, as Apple's player does; a room taking over, and leaving the player, end the timer.
  End of episode holds the next episode back (`NextUpFlow.Hold`: the card counts nothing and the end waits, as with
  auto-play off) for whatever plays when the end comes, and ends with that end; once a title has ended the menu does not
  offer it. The page hands the menu its rows as it opens and keeps them while it is open (as `DetailHero`'s pickers), so a
  change under it cannot take the focus out. The menu opens on this device's
  `player.sleep_timer_default_minutes` (read with the playback's settings, in a batch of its own; a start waits 150 ms
  for it at most, then takes the one last kept on this PC, or 30); a duration started is
  saved there, as Android keeps the last one (`ServerPlayback.SetSleepTimerDefault`, `profile_device`). Player buttons
  can hide the button (below): `PlayerViewModel.ShowsSleepTimer` goes false, a running timer ends as Turn off ends it,
  and a hold the timer left after the end lets go (`NextUpFlow.Hold(false)` then starts the countdown). A tick reads the
  latest bar the player was told of, so one that waits behind a change from another thread does not run out.
- **Watch Companion** (`ViewModels/Player/Companion`, `WatchCompanionApi`, `PlayerViewModel.Companion.cs`,
  `Controls/Companion`; the web's `player/companion`, docs/api-contract.md 9.10): the page owns one
  `WatchCompanionViewModel` and the player has it follow each title of the server (`IServerPlayback`) through
  `ICompanionPlayer`, the little it may know of the player. Everything for one file (`CompanionScope`) ends with the file, the
  title or the viewer; a new attempt for the same file only ends what was asked in the old one's name. `CompanionQuery` reads
  and reads on, `RecapStarts` asks for a recap once. A replay starts a moment before its line and a marked part that skips
  itself does not pass over it (`MarkerPrompts.Hear`). What a section tells goes once the playhead is back before the place it
  tells up to (`CompanionPlayhead`, `PausePoint`). With its button hidden in Settings nothing of it runs.
- **Player buttons** (`PlayerBar`, `PlayerButtonsLayout`, `PlayerViewModel.Buttons.cs`; Granary's own, Silo's clients
  have no such editor): which of the twelve buttons on the right of the bar and in its More menu may show, and in which order, for each server
  and profile on this PC (`player-buttons.json`, by "server id/profile id", as `SidebarLayout` keeps the sidebar; the
  server keeps nothing). A `PlayerBar` is immutable: every `PlayerButton` in the profile's order and the hidden ones. A
  profile's order names buttons by id (`volume`, `sleep_timer`, `audio`, `subtitles`, `chapters`, `watch_companion`, `settings`,
  `fill`, `playback_info`, `edit_markers`, `mini_view`, `full_screen`); an id this Granary does not know is left out, and a
  button the order lacks, one an update added, takes its own place, after the one before it in the bar's own order, and
  shows. The order is written only when it is not the bar's own. A file that cannot be read shows today's bar and is
  kept as `player-buttons.json.bak` before the next write; when that copy fails, nothing writes over the file in that
  run, and changes hold until Granary closes. A change shows at once and its save follows (one at a time,
  each writing the layouts as they are then, so the last change is what stays; a failed one is logged and the change
  holds for the run), so the editor's Move takes the next press at once, as the sidebar editor's does. This PC's Sleep
  timer switch from before the editor (`IPlaybackDevicePreferences.SleepTimerSwitchOff`, `sleep_timer_button: false` in
  `playback-device.json`) is taken over once, while there is no file yet: the file is written at once with
  `start_hidden: ["sleep_timer"]`, the bar of every profile without one of its own, and once that is on disk the switch
  is dropped (`ForgetSleepTimerSwitchAsync`), so a file deleted later does not hide the Sleep timer again; a write that
  failed leaves it for the next start, and one left beside an existing file is dropped then. A change gives the profile
  a bar of its own, and Reset gives it today's. The player reads `IPlayerButtonsLayout.Current` as it is made
  and follows `Changed` until it is disposed, so the minimized bar does too: a change on the UI thread applies at once,
  so work already queued there, such as the title's end, finds a hidden Sleep timer off; one from another thread is
  posted, and does nothing once the player is disposed. The player keeps the latest bar it was told of as well, on the
  telling thread, and a sleep tick reads that, so one queued ahead of a hide from another thread does not run out. Each change carries its own bar, so hidden and shown again before
  the UI thread gets to them still end the timer. Another profile acting raises `Changed` too. `PlayerBar.Rail` says what stands
  in the bar and `More` what the menu holds, both in that order: Fill screen, Playback info, Edit markers and Mini view are
  always More's, and in the compact layout the volume, the sleep timer, Audio and Chapters too (`IsInMore`). The page
  arranges its buttons and rows so (`PlayerPage.ArrangeBarButtons`) and shows each one while the bar does and, for one that
  needs something, while there is that (`ShowsButton`); a menu goes with its hidden button. A hidden button is off: the
  page asks `PlayerBar.AllowsKey` before a key of one (`PlayerKey`: M, the volume keys, C, the chapter keys, P and F;
  the minimized bar keeps its own Mute and the volume keys; a double click on the picture is no key of the Full screen
  button's and switches full screen either way, as F11 does), Down opens `PlayerBar.MenuOnDown`, the first
  of the audio, subtitle and settings menus that shows, and the view model's own commands check `Bar` too (C, the chapter
  keys, opening Playback info, filling, opening the marker panel). Hidden, Playback info closes and Fill screen ends,
  as the Sleep timer does; an open marker panel stays with its draft. F11 is the window's (`MainWindow.FullScreen.cs`)
  and always works.
- **The shape of the controls** is a pure function of the player's width (`PlayerHudLayout.For`, the web's breakpoints): what
  is labelled, whether the volume slider stands beside Mute, the compact layout, and whether the seek bar is cut at chapters. The
  page takes a new one from its `SizeChanged` and binds its parts (`PlayerPage.Hud.cs`); widths of the same step are equal,
  so dragging the window's edge changes nothing in between. `SeekBarSegments` cuts the track for the seek bar, whose layers
  keep their elements and set only what a tick changed (`SeekBar.Track.cs`).
- **Chapters** (11.3): the playing file's `chapters` from the watch detail (mpv reads none through a remux or a
  transcode), in order, empty ones left out, pictures resolved against the server, each with its `thumbnail_thumbhash`
  for the blur behind the picture; they make the Chapters menu, the
  seek bar's cuts and the chapter named in its bubble, and Ctrl+Left and Ctrl+Right go to their starts (`ChapterJump`,
  a pure function of the chapters and the position).
- **Repeated seek steps** (`PlayerViewModel.Seeking`) follow Apple's `queueSkipDebounce` and Android TV's quick
  skip accumulator. On a stream the arrow keys and large gamepad jumps preview one source-time target. The last
  step starts a 200 ms timer. A generation and load check on the UI thread discards a callback overtaken by a
  newer step, drag, chapter selection or title. Returning to the original position cancels the seek. A preview
  never becomes a progress report. The gamepad's D-pad and triggers already preview and commit once, so their
  existing timing stays in effect. Watch Parties, downloads and direct files keep their own seek paths.
- **Chapter and marker pictures** (11.3, 11.1): the server takes them once a file plays. Those made by the first frame
  come with the read that follows it, each later one with a control lane event (`ServerPlayback.Pictures.cs`), which is
  fetched into the artwork cache at once: its address expires long before some are shown. When the lane opens again while
  pictures are missing, the file is read again, as nothing sends those it missed. A read's addresses replace older ones, and
  a picture it does not have yet stays. The Chapters menu keeps its
  rows (`ChapterRow`) and only changes what they show, so the focus stays, and an open bubble shows the new picture at once.
- **Seek-bar previews** (11.4): for a file with `trickplay_available`, the manifest is read after its first frame and
  again 5 minutes before its sheets expire (a minute after a transient failure). A stream whose file has none, or gets a
  404, asks again every 5 minutes, as the server may make them while it plays; a download leaves it at that.
  `TrickplayReads` keeps these reads for one file, for a stream and for a download alike (see "Playing a download"); disposing it ends
  them, and calls off a read on its way. Thumbnail `i` of
  `interval_ms` sits on sheet `i / (cols·rows)`; the seek bar keeps three sheets decoded at the bubble's width and
  loads the next one ahead. Markers carry their segment's picture for the bubble; it plays no part in their equality.
- **Settings pages** (6.6): `ProfileSettings` reads the page's keys in one batch, key by key when an older server
  refuses one it does not know (422), and leaves those out. A save writes the profile's value and, when the value
  shown came from this device's row (`source: profile_device`), clears that row, which would otherwise keep shadowing
  it; a reset clears both. "No limit" and "Original language" are resets, not stored values. Show Next Up is
  three settings in one choice (`PlaybackSettingsViewModel.NextUp`, after the web's `nextUpPicker.ts`): Off writes
  `playback.next_up_enabled` alone and keeps the others; "When credits start" writes `playback.auto_play_next_preview` and
  turns it on, and keeps the stored time; a time writes `playback.next_up_prompt_seconds`, takes the credits' start back and
  turns it on. The time is always written, the other two only where the server knows them, and after a failed write all three
  are read again.
- **Test speed** (`connection_speed_v1`; the server's buffering-quality design, Connection speed test):
  `ConnectionSpeedTest` runs the accurate test only, never the automatic quick one, and sends no estimate on starts.
  It asks the advertised `bandwidth_probe_url` (resolved against the server) for `size=1000000000` through `SiloHttp`,
  so the bearer goes only beneath the server and a verified local route is taken, as media is. The capabilities that
  name it are read from the saved address: the server builds the URL from the address it was reached at, which over a
  local route is the private one, trusted only through the route. A redirect is
  followed once, by hand, through a client of its own with no credentials, no identity headers and no logging: the
  address carries a token. `BandwidthProbe` times the body: the clock starts at the first byte (abandoned when none
  comes within 10 s of asking), a ticker closes 500 ms windows on the clock so silence counts, and `SpeedTestMeter`
  (Android's, checked against the design's `probe_cases`) settles the rate over the last six windows of 10 s, or the
  whole transfer on a link too fast for one. The result goes to `bandwidth-probe/results` with `manual: true` and the
  link's transport from Windows (`INetworkLink`: Wi-Fi, mobile broadband, Ethernet by adapter type, else other); a
  cellular or metered link is not tested. A 429 holds the button's message for its `Retry-After` (30 s without one).
  A second press joins the test that runs; leaving Settings stops it, since that is the way to playback.
- **A new title plays**: mpv keeps `pause` across files and sets it itself at a file's end (`keep-open`), where the
  countdown starts the next episode from; the first load of a playback therefore unpauses, while its reloads (a
  replan, a reconnect) keep what the viewer chose.
- **While playing**: progress every 10 s, and once a pause has held for a second (`PlaybackProgress`: one
  sequence per sample, retried with the identical body). Leaving the page by any way stops the session with
  its final position and stops the engine (`PlayerViewModel.Leave`); before the session's first frame the stop
  sends 0, which the server never stores, so a quick look does not move the resume point. Closing the window
  waits up to 4 s for stops still on their way (`PlaybackStops`). An end within 30 s of the title's end
  finishes it; an earlier end is a stream that broke off.
- **Recovery**: headers the server refuses even after the proxy renewed them → the same plan reloaded where the
  viewer was, with a fresh token; a plan
  that never played (or showed no picture within 90 s) → `failure_recovery` replan with every key tried (at
  most 8); a connection lost after the plan's first frame → no-op `track_change` replans for about 2.5 minutes,
  the schedule going on while reloads break again; a session the server forgot (404), or one that refuses to go
  on → a new attempt at the position, and the old session is stopped; an administrator's stop (410) → leave; a
  seek outside a remux or transcode window → `seek_reanchor`. Replans that meet a busy or unreachable server
  are resent unchanged (1, 2, 4, 8 s). A start answered after the stop has its new session stopped at once.
- **Stalls** (`ServerPlayback.Stall.cs`): a stream that waits for data (mpv's `paused-for-cache`) for 90 s at one
  position, with what mpv holds ahead growing by no more than half a second of the title, while the viewer wants to
  play is stopped and reconnected like a lost connection, as Android gives a stalled load 90 s. A slow link whose
  cache still grows (a remote server, a high bitrate, a long `cache-pause-wait`) is left to fill it, as Apple's
  detector counts bytes, not time. Not while the viewer (or a Watch Party's room) has paused, also with a pause
  asked that mpv has not shown yet. The 90 s are above the server's longest hold of a request (a playlist 30 s, a
  segment 12 s plus 30 s after a seek; docs/api-contract.md, 9.5) and the media proxy's 60 s, after which the proxy
  resumes the body, or mpv asks again by itself, and the stream usually recovers in place. Buffering's start and end
  are logged with the position and what mpv holds ahead.
- **Play intent across reloads**: a reload (a replan, a reconnect) plays or pauses as last asked of the engine
  (`IPlaybackEngine.IsPauseAsked`: the viewer, a Watch Party's room, the control lane), as Apple's reconnect
  carries the viewer's play intent. A stream that broke off plays to the end of the data mpv had and mpv pauses
  itself there (keep-open, `PlaybackSnapshot.IsAtEnd`). Nobody asked for that pause, so the stream comes back
  playing; a pause asked meanwhile, also by a room while the stream was down, stays. The engine applies the last
  ask in one step with the asks (`ApplyAskedPause`), so one made in that moment is never undone by an older one.
- **One recovery at a time**: the server refuses a second replan while one is open, so what happens meanwhile
  (the replaced stream's end, a progress answer) is dropped or comes up again once the new stream plays, and a
  seek waits for that stream. Engine states and ends carry the id of their load (`PlaybackSnapshot.LoadId`):
  one raised before a reload can arrive after it and is ignored. A failure stops the engine; after the stop the
  playback leaves the engine alone, which may already play the next title.
- **Plan change** (`IServerPlayback.PlanChange`, the web's `replanning || replacing`): a recovery that replaces the
  stream that plays names what for (quality, version, audio, subtitles, seek, restart) as it starts; the recoveries
  it leads to (a failed load's `failure_recovery`, a reconnect, a fresh attempt) carry it on, and so does one that
  starts while its new stream is still on its way (a subtitle added meanwhile), so it keeps the name of the change the
  viewer asked for. A request made once a stream plays names its own. It ends at the new
  stream's first frame, when a recovery ends with no load on its way (a refusal leaves the old stream playing), on a
  failure and at the stop, so no path leaves it on. A reconnect on its own is no plan change. The player shows it
  (`PlayerViewModel.IsChangingPlan`, `IsWaiting`; docs/ui-design.md, Player).
- **Playback Info** (`PlayerViewModel.Picture.cs`, `PlaybackInfo.Report.cs`) reads `IServerPlayback.StreamInfo` for the
  plan mpv loaded. A pending or refused plan cannot replace its explanation. As in the Apple app’s `PlaybackStats`,
  the explanation comes from the decision reason. A quality, codec or warning alone cannot establish the cause.
  The copy preview builds a separate text from catalog strings, known stream types, codecs and decoders, dimensions,
  bitrate and dropped-frame counts. The live rows may contain private track titles. Their text, addresses, IDs,
  credentials and free-form server messages never enter the preview. The snapshot expires on a plan or title change
  and when the preview closes. Only an explicit Copy in that preview invokes `SecretClipboard`, with history and
  roaming disabled.
- After a refused request mpv runs to the end of what it had read and pauses there before it reports the end.
  The engine keeps the last real position and pause from the refusal until the next load, so the end of that
  data is never taken for the viewer's position.
- **Media proxy** (`MediaProxy`, the Apple client's design): an `HttpListener` on 127.0.0.1 between mpv and the
  server. Each load opens a route (`IMediaRoute`); mpv gets `http://127.0.0.1:{port}/{secret}/{route}/{the plan URL's
  path and query, byte for byte}`. The route forwards GET and HEAD with the range headers to its own stream only (a
  progressive stream: its exact URL; HLS: the playlist and what lies beside it, no dot segments), adds the headers per
  request, renews a token within 60 s of its end, and on a 401 renews it once and repeats the request, so mpv never
  sees an expiry. Redirects are not followed, and cookies and the upstream's other headers stay behind. A server that
  sends nothing for 60 s, before its answer (a token refresh included) or within its body (`UpstreamWatch`), is cut
  off: the server closes a stream a paused player stopped reading after 180 s, and word of that close may never
  arrive. Only waits for the server are timed, never a write the player is not taking.
- **Resume** (`UpstreamResume`, as Silo's Apple app reconnects its reader at the byte it had reached): a body that
  breaks off, is cut or ends early goes on from its next byte in the same answer, so mpv never sees the break. A
  server, or a proxy or firewall in front of it, that drops long downloads now and then otherwise ended the stream:
  mpv's reader counts every retry since the last seek against `curl-max-retries`, ones that brought data too, so five
  breaks anywhere in an episode made it give up, play out its cache and buffer. Only an answer that can be asked again
  from any byte, and checked, is resumed: a 206 with its `Content-Range`, or a 200 with `Accept-Ranges: bytes`, each
  with a length, not encoded, and with a strong `ETag` or a `Last-Modified` (with neither, a changed file of the same
  size would pass); a remux is not. The resume asks `Range: bytes=<next>-` (to the answer's own end when it ended
  before the file's) with the headers of the moment, none of the player's conditions, and the first answer's strong
  `ETag`, or else its `Last-Modified`, as `If-Range`, each sent back as the server wrote it. Only a 206 whose range
  starts at that byte and ends within the answer, with the same total and the validators the first answer had, is
  spliced in, and only up to the last byte it names, whatever its body sends past it. A 200 (the file changed),
  another range, a 416, no login, a refusal its one renewal did not cure (the Apple app's reader gives those a short
  ladder; here the player's own request meets the refusal and the playback reloads), or any other answer (a 404, a
  501) gives up at once. A busy or failing server (429, 500, 502, 503, 504, 509), a lost connection, a cut, or no token
  for now is asked again: at once after a break, then 1, 2, 4 and 8 s apart, longer for a `Retry-After` up to 15 s.
  Each broken or busy answer is let go before the next wait. It gives up after 12 resumes in a row that brought no
  data (a resume whose connection delivers starts that count again, as the Apple app's does), once a break has gone
  90 s without data whatever each try waits (Silo's Android app retries a load within 90 s, and the stall watch gives a
  stream as long), or after more than 30 resumes within 60 s, which a server that cuts every few kilobytes would have
  go on unpaced. The route's closing ends a resume at once, its waits too, and so does a newer GET of the same URL on
  the route: mpv reads a direct play file through one request at a time and cannot say when it left one for a seek, so
  an abandoned resume would hold one of the route's 16 places up to its 90 s. HLS segments have URLs of their own and
  are read side by side, untouched by this. Resumes and give-ups are logged with the byte, never the URL or headers.
- What cannot be resumed aborts the response, so mpv sees a lost connection, not an end. Its curl reader then asks
  again from its offset where the stream can seek, at once; mpv counts those retries since the last seek, so Granary
  allows 20 (`curl-max-retries=20`, its own option): room for the proxy's give-ups across a long title, but not for
  long on a server that is gone. A remux ends and the playback reconnects. Cuts and bodies that broke off are logged
  without URL or headers.
  The secret keeps other programs on the machine out; the log redactor masks it. A new load, the stop and a failure
  close the route and its requests. Before the proxy, mpv kept the headers for the whole load and would have sent them
  wherever a redirect or a playlist pointed.
- `--play <file or URL>` plays without the server and `--play-item <content id>` plays a title of the
  signed-in server, for development.

## Sessions and authentication

API calls pass through two handlers on the `SiloHttp` client:

```
SiloHttp ─▶ ClientIdentityHandler ─▶ AuthenticationHandler ─▶ SocketsHttpHandler (no redirects)
```

- API calls ask for HTTP/2 and take HTTP/1.1 where TLS offers no more (a plain HTTP address, the server's own local
  HTTPS): over HTTP/1.1 each of a page's reads at the same time needs a connection of its own, and every one past those
  kept open a new handshake. The connection stays open for 4 minutes without a request (.NET's default is 1, and 5 is
  the longest any connection is kept, to follow DNS changes), and an HTTP/2 ping every 20 seconds finds one that died
  silently. Files (`OpenAsProfileAsync`, `OpenAsAccountProfileAsync`, `OpenAsync`: downloads and the speed test) ask for
  HTTP/1.1, so each has a connection of its own and never stands in front of a page's reads. The media proxy does too.
- `SiloHttp` marks each request with its `SiloAuth` level and the server base URL it was built under.
  Both handlers act only when the request URL lies beneath that base, so neither identity headers nor
  credentials reach another origin.
- `ClientIdentityHandler` adds the `X-Silo-Device-*` / `X-Silo-Client*` headers, also on the public
  sign-in calls.
- `AuthenticationHandler` looks up the saved server for that base URL and its `SessionCredentials`
  (token pair, expiry, profile id and token, last known account), stored per server through
  `ICredentialStore` in the secret store. It refreshes a minute before expiry, refreshes once on a `401`
  and replays the request, signs out on `session_expired` or a rejected refresh, passes a refresh `503`
  (with `Retry-After`) to the caller instead of the `401`, and clears the profile on
  `profile_verification_required`. For a `SingleAttempt` request, such as creating an AI subtitle job,
  a 401 goes straight back to the caller. A dropped local route also leaves that request for the caller.
- A household write can go out as a profile that does not act (`ManagingProfile.Lent`, docs/api-contract.md 6.7): the
  picker's Add profile creates as the primary profile without picking it. Such a request is `SiloAuth.Account` with the
  lent profile in its options; the handler sends that profile's id and proof in place of the session's, and a refusal
  of it leaves the selected profile alone. A lent profile carries its server and account: the handler sends nothing
  (`ProfileChangedException`) when the request is for another server or URL, is not an account request, or another
  account is signed in, and checks the account again before the replay after a refresh. The headers live only on that
  request message, so a concurrent request, the refresh and later requests never see them, and the primary handler
  follows no redirect. The proof lives in memory for that one Add. The acting profile's household writes
  (`ManagingProfile.Acting`) are bound to the profile and its account as `SendAsAccountProfileAsync` binds any write.
- The profile editor (`ViewModels/Profiles/ProfileEditorViewModel*.cs`, shown by `Controls/ProfileEditorView`) takes a
  `ProfileEditorTarget`: the server, the `ManagingProfile` it writes as and the household as last read, whose flags decide
  which limits it offers and sends. Settings → Profiles makes it with the acting profile; the picker's Add profile with a
  lent one, made after the primary profile's PIN check from the server and account its list was read for, and dropped
  with the editor. A picture is checked by `AvatarUpload.Check` before it is kept and again before it is sent.
- `TokenRefresher` makes the refresh single-flight per server: a caller whose token was already replaced
  gets the new one without a network call, and a failed refresh answers everyone waiting until its
  `Retry-After` passes. The refresh runs on its own client (identity handler only); a caller can stop
  waiting, but the refresh itself completes, so new tokens are always stored.
- Every login has a local `SessionId`. Refresh results, sign-outs and profile resets caused by a response
  apply only to the login the request was sent with, so a late answer never touches a newer login to the
  same server. A replay keeps the original profile headers and swaps only the bearer token.
- Tokens, profile ids and profile tokens must be visible ASCII before they are stored, since they go back
  out as headers. Records that carry secrets print without them (`ToString`), and `LogRedactor` also masks
  record printouts and bare JWTs.
- Plain `http://` servers need the user's consent on the sign-in page before any credentials are sent.
- `SessionManager` derives the state (`NoServer`, `SignedOut`, `PasswordChangeRequired`,
  `ProfileRequired`, `Ready`) from the registry's active server and its credentials, and follows both
  through their `Changed` events. A sign-out caused by the handler therefore reaches the UI on the same
  path as one the user started.
- `ShellViewModel` navigates on state changes. Pages change the session; they do not navigate after
  sign-in themselves. A start that cannot reach the server opens the remembered profile's downloads instead of Home
  (Downloads, "Offline start").
- Admin → Logs ties the server, administrator and profile to one visit in `AdminLogsViewModel`. The stream
  keeps 100 distinct entries, batching appends over 75 ms. A new filter, history request or closed visit cancels
  the old receive loop. The detail sheet closes on access loss. Server messages, attributes and tickets remain
  out of Granary's own logs.
- Admin → Insights uses the existing Activity view for live streams. `InsightReportsViewModel` owns the page's
  administrator, available filters and current report. Changing tabs cancels ongoing reads. Each response is checked
  against the page's account and profile before it reaches the view. `InsightPresentation` turns typed API results
  into cards, ordered sections, chart series and rows. `AdminInsightsView` lays them out with native WinUI controls.
  A cell of more than one line is an `InsightCell` in the row's `Stacked` (the playback history, the Downloads tab).
  The Problems tab has its own `AdminInsightsViewModel` for the three cursor trails, group filters and session dialog.
  Each history dialog owns its cursor. Closing the dialog or opening another detail cancels the previous read.
  Refreshing the subtitle queue cancels pending pages. A failed continuation leaves its cursor available for retry.
  Live Activity consumes the existing server activity stream. Newer session events supersede an in-flight poll.
  Only the table or cards preference is saved to disk. Log excerpts are held in memory while their stream is selected.
  The dashboard layout is read and updated as the original admin. A pin keeps unknown layout fields and requires
  a fresh version. Granary reads the result again before showing it as placed.
- Admin → Downloads has one `AdminDownloadsViewModel` per visit. It binds the five server views to the acting administrator and uses separate cursors for devices and their nested copies. A filter or command invalidates the associated selection. Reference checks reject confirmations from a previous result or visit. The running queue follows `ServerActivity` readings for the same attempt, with a periodic full read while open. The queue badge uses the server counts even beyond the first 200 jobs. A disconnected command may have applied in part, so the view reloads authoritative data before offering another selection. Local downloads are separate.
- Admin → Requests uses `AdminRequestsApi` and an `AdminRequestsViewModel` per visit. The administrator, active
  profile and server are fixed on entry. Each filter change cancels the last read and resets the cursor trail. The
  queue can still load without counts or user names. A decision targets a row from the current page and disables
  competing changes until the page is read again. A lost response triggers a read without replaying the POST.
- Admin → Devices binds each request to an `AdminActor`. `AdminDevicesViewModel` keeps the account summary
  until a filter needs the whole list. `DeviceFleet` uses the platform median and the age of each customization
  to find outliers. Device IDs are unique only within the owning account. `DeviceSettingDefinition` projects
  Silo’s revision 39 device-scoped settings and value types. Canonical values supersede the legacy array on
  device details. Successful writes immediately replace the edited value, including partial resets.
- Admin → Users and its Invitations tab act as the account and profile they were opened as (`AdminActor`, taken by
  `AdminActors.Of` when the list, an account's page or the tab opens; their dialogs and the sessions panel are handed the
  page's), as the web captures its admin authority. Every call of `AdminUsersApi` and `AdminInvitationsApi`, and the
  library list they read (`AdminApi.ListLibrariesAsync(AdminActor)`), is bound to both (`SiloHttp.*AsAccountProfile*`), so once another account or
  profile acts the authentication handler sends none (`ProfileChangedException`); the pages catch it with
  `AdminFailures.IsExpected` and word it as a refusal. A reset or invitation link is shown only in its dialog, without text
  selection, leaves it only through `SecretClipboard` (off the clipboard's history and roaming) and is forgotten when the
  dialog closes.
- Admin → Libraries creates one `AdminLibrariesViewModel` per visit. The active actor owns all reads, scans,
  folder browsing and changes. Losing the profile or admin access closes open dialogs and clears the results.
  Scan updates come from the existing activity channel. Metadata refreshes use a separate cursor and job ID.
  The library form edits a private `LibraryDraft`. A create can carry provider priorities. An update sends the
  chain only after a successful library update and only if the administrator changed it. The local provider stays
  first. A failed second write leaves the saved library visible and reports the remaining error.
  Each catalog action uses the current row, library and result set. Another search invalidates earlier candidates.

### Signing in with a provider

A provider (OIDC) sign-in runs in the default browser and comes back through Silo's app redirect
`org.siloserver.silo:/auth/callback` (docs/api-contract.md, 4.3). `ExternalSignInFlow` (Core) runs it; the app gives it
`ISignInBrowser` (`WindowsSignInBrowser`) and `ISignInCallbacks` (`SignInCallbackPipe`).

- **The scheme.** `HKCU\Software\Classes\org.siloserver.silo` (`URL Protocol`, `DefaultIcon`,
  `shell\open\command` → `"<Granary.exe>" "%1"`, and Granary's mark `GranaryProgram` naming that exe), for the current
  user only (`WindowsSignInScheme`). It is written when a provider sign-in starts, never at a plain start, so a second build
  (a worktree, a debug run) only takes it over when someone signs in with it, and a start for tests writes nothing.
  `SignInSchemeRegistration.Decide` judges the registration Windows uses (`HKEY_CLASSES_ROOT`, the user's over the
  machine's) and writes in two cases only: there is none at all, or it is Granary's own, which means the key holds exactly
  what Granary writes and nothing more (no `DelegateExecute`, no `ddeexec`, no other verb, no default verb) and its mark
  names the very program its command starts. Another install's own counts, so of several Granary installs or builds the
  last one to start a sign-in holds it. A sign-in still waiting in another of them still gets its redirect: the Granary the
  browser starts hands it on by the flow's pipe, whose name depends only on the scheme and the flow's `app_state`, not on
  the install. Before writing, the user's key goes whole, so nothing of an older one stays beside Granary's values; if a
  write fails halfway, what was written is removed again, so the next sign-in finds no registration rather than a broken
  one. Everything else, a key that cannot be read included, is another program's: it is left alone, nothing on disk is
  probed to guess whether that program still exists, no browser opens, and the sign-in says another app opens these links
  (removing that app's handling and trying again works). An update keeps the path (Velopack's `current` folder), and each
  provider sign-in writes it again if the exe moved; uninstalling removes the user's key only when it is this install's own
  (`Program.Main`).
- **Back to the running Granary.** Granary runs no single instance (test runs and the debugger beside the installed app
  each have their own). The browser starts a new Granary with the redirect as its only argument; `Program.Main`, first of
  all (before Velopack's hooks, any window, log or data), hands it on through the named pipe
  `Granary.SignIn.<first 16 bytes of SHA-256(scheme + ":" + app_state), hex>` and ends. Only the flow that waits for that
  state listens there, and only while it waits; the pipe takes the current user's connections only
  (`PipeOptions.CurrentUserOnly`) and asks to be the first instance of its name (`FirstPipeInstance`): if any process
  created that name before (it would have to guess the hash of a random state), the listener fails and the sign-in does
  not start, instead of sharing the name. Any web page can open such a redirect, so a start that carries one anywhere on
  its command line never opens a window (`SignInLaunch`): it waits at most half a second for the flow's pipe, and a
  redirect for which nothing waits is dropped. The forwarding start lets the waiting process take the foreground
  (`AllowSetForegroundWindow` for the pipe's server), which then brings its window to the front.
- **Secrets.** The verifier and the state are kept only in the flow's memory, never stored or logged. The state travels
  in the start address (`app_state`) and comes back in the redirect; the start address carries the challenge, not the
  verifier, which is sent once, in the body of the code's redemption at the saved address.
  `NativeSignInCallback`, `CompleteOAuthLoginRequest` and `BrowserSignIn` print without their secrets, and `LogRedactor`
  masks `code`, `state`, `app_state`, `code_verifier` and `link_ticket` values. A redirect read by the wrong process is worth
  nothing without the verifier.

## Reading

`ReaderViewModel` owns a single visit. It chooses an explicit file, the saved version, EPUB or the first
readable version in that order. Only a movement by the reader queues progress. Position and settings share
a short debounce and a serialized flush on file changes or exit. A failed initial progress read disables
position writes. Leaving the active account or profile clears the document, annotations and pending edits.
Android page numbers, Android reflow locations and the web's fraction form are understood. For positions that
name a node in another renderer's document, the server's book fraction is the fallback.

`ReaderBook` reads ZIP members and RAR comics from memory. It never extracts a server path onto disk.
Member sizes, expanded text, XML depth and chapter counts have limits. The XML reader ignores DTDs and has
no external resolver. It follows an EPUB spine and navigation labels or FictionBook sections. A new tree
keeps a small set of formatting tags, encoded text, numbered local images and internal chapter links.
Author styles, scripts, frames and external references are discarded. This changes some publisher layouts.
Documents that require DRM, scripts or malformed HTML are outside this reader.

`ReaderPage` supplies the native controls. Only text layout uses the system WebView2 runtime, in an InPrivate
controller separate from trailers. The app answers a fixed local document address, the bundled
`Views/Reader/Surface.js` and image ids from the current book. Requests default to a local 404. A content
security policy, navigation checks and denied permissions also prevent external resource loads. Only messages
from the fixed origin and current chapter affect navigation. The reader never sends the server URL or the
profile's credentials to the web view.

Windows.Data.Pdf renders PDFs on demand. Comics use indexed page images. Only the most recent render can
replace the sheet. The reader releases its display request, speech synthesizer, audio player, browser and
file streams when leaving or switching books. A local copy is written only after the user picks a destination.

## Trailers

A title's YouTube trailers play in Granary, in YouTube's own embedded player inside a WebView2 (`TrailerOverlay` in
the App, `TrailerOverlayViewModel` and `Granary.Core.Trailers` in Core). Silo's Android and Apple apps hand trailers to the
YouTube app or the browser; Granary does as Silo's web (`TrailerModal`) instead. Never through mpv or a downloader: that
breaks YouTube's terms.

- **Runtime.** The WebView2 runtime is the system's: the Evergreen runtime that ships with Windows, not a fixed version
  bundled with Granary. Only the SDK's loader and projection come with Granary, through the Windows App SDK's WinUI
  package (THIRD_PARTY_NOTICES.md).
  Without the runtime, a trailer offers "Open on YouTube".
- **Data folder.** `WebView2` under the data directory (`AppPaths.WebView2Directory`), so it follows `GRANARY_DATA_DIR`.
  The runtime keeps its own files there (`EBWebView`). Each trailer's browser runs InPrivate, so YouTube's cookies, storage
  and cache last only as long as the trailer and are not kept in that folder. An environment is made for each trailer
  and let go with it, with `--autoplay-policy=no-user-gesture-required`, since the click that opened the trailer was in
  Granary, not in the page. Once a trailer closes, none of its `msedgewebview2` processes is left (checked in the running
  app).
- **The page.** The WebView never goes to the embed itself: without a Referer YouTube refuses it (error 153). It goes to
  `https://trailer.granary.example/player`, which Granary answers through `WebResourceRequested` (anything else on that
  host is a 404; `.example` never resolves). `TrailerPage` builds it from the validated key alone: the
  `youtube-nocookie.com` embed in an iframe with `referrerpolicy="strict-origin-when-cross-origin"`, and a script that
  speaks the IFrame Player API's postMessage channel itself, so no script of YouTube's runs in the one document that can
  message Granary. Its policy runs only that script and style (by hash) and frames only YouTube's two embed hosts; the
  page is not cached. No token, server address or title metadata goes into it. Its script and style have LF line ends
  only, whatever the checkout's: the browser hashes them that way, and a hash over CR LF would block the page.
- **Navigation.** `TrailerWebPolicy` decides, as pure functions: the WebView goes only to that page (`NavigationStarting`);
  the page's iframe loads only `https://www.youtube-nocookie.com/embed/<key>` or `https://www.youtube.com/embed/<key>`
  (the frame's own `NavigationStarting`, from `FrameCreated`); everything else is cancelled. Frames inside YouTube's player
  (its own, an ad's) are YouTube's and load as in any browser: they cannot navigate the page, open a window or reach
  Granary. Their hosts are logged at Debug. Addresses are taken only as https on the default port, without userinfo, with
  the host compared whole, and refused outright with a backslash, a space, a control or non-ASCII character.
- **New windows.** Never a WebView window: a link the viewer clicks in the player (its YouTube logo, the title) goes to the
  browser when it is https on `youtube.com`, `www.youtube.com`, `m.youtube.com` or `youtu.be`, and anything else, or
  anything the viewer did not click, is dropped.
- **Settings.** Developer tools, the default context menus and script dialogs, the status bar, zoom, browser accelerator
  keys, swipe navigation, general autofill, password saving and host objects are off. Permissions are refused, all but
  autoplay; downloads, external URI schemes and basic authentication are cancelled.
- **Messages.** In a fixed schema (`TrailerPageMessage`: ready, playing, an error code, close, or fullscreen; 128
  characters at most, no other member). From the page's own origin all of them; from the page's iframe, only while it is
  YouTube's embed, close and fullscreen alone (`TrailerWebPolicy.FromPage`, `FromEmbed`). Anything else is ignored.
- **Keys.** Once the viewer clicks into the video, the keyboard belongs to the browser, and Granary's Esc and Back never see
  it. So `TrailerPage.CloseKeysScript` is added to every document of the WebView
  (`AddScriptToExecuteOnDocumentCreatedAsync`). Esc, the Back key, Alt+Left and the mouse's back button post
  `{"kind":"close"}`; in full screen Esc only leaves full screen. F11 posts `{"kind":"fullscreen"}`, which toggles the
  window's full screen (Window modes); a held key's repeats post nothing, and whatever a frame posts, Granary takes at
  most one every 500 ms (`TrailerOverlayViewModel.FullScreenInterval`), as each toggle resizes the window. Checked with synthetic events in the page and in
  YouTube's frame; a frame can do no more with them than close the trailer or toggle full screen. The script runs beside
  the page's own and is not part of its policy hash.
- **States.** `TrailerOverlayViewModel`: Loading, Playing (the player answered), Unavailable with its reason (the player's
  errors 2, 5, 100, 101, 150, 153 and any other; no answer within 15 s of the page opening, or no page within 30 s of the
  start, both through `TimeProvider`; no runtime; the browser's, the page's or a frame's process gone), Closed. Closing
  closes the WebView2 once the WebView's own event that closed it has returned; that stops the video and ends its
  processes.
- **Full screen.** When the page asks for it (`ContainsFullScreenElementChanged`), the trailer tells `WindowModeService`
  (see Window modes): from a window the window goes full screen with it and back, in the app's full screen it stays as it
  is. The app under the trailer is hidden meanwhile. When the window leaves full screen another way (F11), the page is
  asked to leave its own.

## Plugin apps

A Silo server's plugins can bring pages of their own, which Silo's web lists under "Apps" in its sidebar. Granary lists
them the same way and opens them in a WebView2 (`PluginAppPage` in the App, `PluginAppViewModel` and
`Granary.Core.Plugins` in Core; docs/api-contract.md, 7.22). Silo's Android and Apple apps show no plugin pages, and Silo
means them for browsers (silo-server `docs/architecture/plugin-content.md`): here Granary follows the web alone.

- **The list.** `PluginApps` (a singleton) keeps the pages for viewers. `MainWindow` asks it to refresh on every navigation;
  it reads at most every 30 s per server and profile, keeps the list shown when a read fails, and tells the sidebar only
  when the list changed. `PluginAppGroup` puts them in the web's groups.
- **The launch.** `PluginAppViewModel` launches a page each time it opens: the server lets the profile in and answers with a
  cookie, which `SiloHttp.SendForCookiesAsProfileAsync` hands on. The request goes out only as the profile the page was
  opened for, and an answer that comes once another profile acts, or the page was left, opens nothing. The cookie is a
  credential: `PluginLaunch` and `PluginPageCookie` print without it, and it is in no log.
- **The browser** is made for each launch and closed with the page. It runs InPrivate in a data folder of its own,
  `WebView2Apps` under the data directory (WebView2 refuses the trailers' folder to a browser started with other options).
  The launch cookie is its only credential, limited to the plugins' pages (`…/api/v2/plugin-content`) of the server's one
  host; Granary's own tokens never go in. What a plugin stores in the browser lasts as long as its page, so nothing of one
  profile is there for the next. The page is asked for at the server's saved address, never over a local route.
- **Navigation.** `PluginWebPolicy` decides, as pure functions: the WebView goes only to the plugins' pages of that server, on
  its scheme, host and port and under its path. A link the viewer clicked that leads elsewhere opens in the browser if it
  is http or https, also from a new window; what the page tries by itself is dropped. A new window to a plugin's page
  opens in place. So a plugin that signs in through another site does that in the browser, not here. Frames inside the
  page load as in any browser.
- **Titles.** A link the viewer clicked to the web's player on the same server (`/watch/{id}`, the web's
  `pages/WatchRoute.tsx`) plays in Granary's player instead (`PluginWebPolicy.PlayOf`, `PluginAppViewModel.Play`), also from
  a new window or a redirect. As on the web, `t` starts at that second, else `restart=1` from the start, else the title
  resumes, and `fileId` names the version; `libraryId` and `line` are not read. Links with `room_id` or `shuffle` open in
  the browser. The page stays open under the player and is there again after it. A title plays only while the page shows
  and the sign-in it was launched for still acts; what the page starts without a click is dropped.
- **Settings.** Developer tools, host objects, browser accelerator keys, the status bar, autofill, password saving and
  WebView2's own error page are off; every permission is refused; external URI schemes and basic authentication are
  cancelled. Script dialogs, context menus and downloads stay as in a browser: they belong to the plugin.
- **Failures.** The first page has to be one: no answer or any HTTP error shows the web's "Unable to open the plugin. Please
  try again." with Retry, which launches anew. Later a plugin's own error page stays, but 401 or 403 (a launch that ran
  out: five minutes without a page asked for), a server that does not answer and a dead renderer show the same.
  The server renews the launch only for `/api/v2/plugin-content`: behind a reverse proxy that adds a path prefix and does
  not rewrite cookie paths, it runs out five minutes after the page was opened, and Retry gets a new one.
- **Keys.** The keyboard belongs to the browser while the page has it, so `PluginWebPolicy.KeysScript` hands on the window's
  keys: Alt+Left, the Back key and the mouse's back button go back within the plugin, then out of it; F11 toggles the
  window's full screen, at most every 500 ms; Esc does what it does on any page, unless the page has a use for it (it
  handled the key, a dialog of its own is open, a field has the focus, something fills the screen). A page can do no more
  with these messages than press those keys, and only the plugins' pages of the server are heard.

## Theme music

A title page plays its local theme music while Settings → Title Pages → Theme music is on (docs/api-contract.md, 6.6.4 and
7.19). Behaviour follows the apps (Android's `ThemeMusicCoordinator` and `ThemeMusicPlayer`, Apple's `ThemeMusicCenter` and
`ThemeMusicController`), which follow the web's `useThemeMusic.ts` and `lib/themeMusic.ts`.

- **`ThemeMusic`** (Core, a singleton) decides when. A title page's view model shows it a token of its own with the page's
  themes (none while it loads) and hides it as the page leaves; it never holds the page. Nothing plays unless the acting
  profile's own settings say so and the server's capability says themes are available (read again once a minute old; when
  they are routed, with whether the server authorizes media origins, which decides the proxy nodes a theme may come from,
  `ThemeOrigins`). A page that leaves or loads fades its theme out and pauses it; two seconds later (`ReleaseGrace`) the theme is let go, unless a
  page shows the same theme again, as a season with its series' set does, which goes on where it was. While the player
  holds a title, over the window or as its bar, or a trailer is open, the theme stops at once and starts over after
  (`OtherMediaPlaying`, which MainWindow sets once the window's turn is done, so a player taking over from a trailer does not
  let it start in between; a title replacing the one that played counts from its Play, while the old player lets the
  picture go, until it opens or fails to, the player closes, or 3 s have passed, a `DispatcherQueueTimer` through
  `WeakTick`). A minimized window counts as a page that left (`IsMinimized`, from `AppWindow.Changed`). A
  profile, server or sign-out stops it at once and forgets the capability.
- **`ThemeMusicPlayer`** (Core) plays one theme: the set's first, faded in to 35 % in 12 steps over 300 ms once it is heard and
  out the same way, on `TimeProvider` timers whose ticks go through `IUiDispatcher`. An original loops in place; a conversion
  ends and plays again from a new grant. A grant or download lost on the way (network, 5xx, timeout) or audio that fails
  is tried once more with a new grant, audio that plays earning the try back; a refusal (`ThemeFetch.Refused`) is not.
- **`ThemeAudioDownloader`** (Core) fetches the granted theme whole, without credentials, cookies or redirects, on the
  `theme-audio` client and its own handler, which logs nothing: the URL carries its own token and stays in Core. The
  handler's `ConnectCallback` connects a proxy node only to a resolved address the node's rule takes (`ThemeNode`, set on the
  request by `PlaybackUrl.ResolveTheme`), so a name that resolves to this PC or an unvouched private address is refused
  where the address is known. A node goes on the `theme-audio-node` client, whose handler never takes the system's proxy
  (the proxy would resolve the name out of the rule's sight); the server's own origin goes on `theme-audio`, which keeps
  the proxy and connects as it resolves.
- **`WindowsThemeAudio`** (App) implements the port on `Windows.Media.Playback.MediaPlayer` from the bytes (a light player beside
  mpv, not a second mpv), with its command manager off, so it stays out of Windows' media overlay and the media keys stay
  the player's. Its events come on Windows' threads; Core takes them to the UI thread.

## Window modes

The main window is a window (maximized or not), full screen, or the player's mini view (CompactOverlay), and that is one
state for the whole app: the title bar's button and F11, the player (F, its buttons, P, Esc) and a trailer's full
screen all go through `WindowModeService` (App, a singleton that MainWindow attaches to itself).

- **Decisions** are Core's `WindowModes`, without WinUI and unit-tested: which mode comes next. Leaving the mini view
  returns to where it was opened from; leaving the player or minimizing it ends only the mini view; a trailer's full
  screen takes the window only from a window and gives it back, and the viewer's own full screen outlasts it; leaving
  full screen ends a trailer's.
- **The window**: the service applies a change through the AppWindow presenters. It keeps the window as it is while it is
  a window, on every move and resize, and once more as it leaves (`WindowedPlacement`: the presenter, so a maximized
  window comes back maximized, and Core's `WindowPlaceKeeper`: the place and size it last had restored; while maximized,
  the place Windows restores it to, from `GetWindowPlacement`'s `rcNormalPosition` turned from workspace into screen
  coordinates by the work area's offset on the display that rect lies on (`DisplayArea.GetFromRect`, as Chromium uses
  `MonitorFromRect`; `WindowBounds.FromWorkspace`), so it follows a maximized window to another display
  (Win+Shift+Arrow). It is trusted only while its title bar lies on the display the maximized window is on
  (`WindowPlaceKeeper.KeepMaximized`); otherwise the last place stays, moved onto that display if it is not there, so a
  convention read the wrong way never sends the window elsewhere. Nothing of a minimized one, nor bounds that are no
  real place, empty or at -32000, as a window being destroyed may give); full screen and the mini view go to each other
  without it,
  so either returns to the window as it was before both. Coming back, a restored window keeps
  its place and size as long as its title bar (32 view px high, at least 120 wide) shows on some display's work area
  (`WindowBounds.OnDisplays` over `DisplayArea.FindAll`): across two displays, on one left of or above the primary, or
  flush with an edge. Only one whose title bar shows on none, its display unplugged or moved meanwhile, is moved onto
  the nearest display and made smaller only if it does not fit. A presenter the window took by itself is followed, and
  so is the window's real presenter when setting one fails (logged). Each start begins as a window, or in full screen
  when Granary closed in it (below).
- **Across starts**: the service saves that same windowed place to `window.json` in the data directory (Core's
  `WindowPlaceFile`): the restored bounds in pixels, the scale of the display they lie on (its effective DPI through
  `GetDpiForMonitor`), whether it was maximized, and whether it is full screen (`WindowModes.ReopensInFullScreen`: the
  viewer's own full screen, not a trailer's own, not the mini view, and not while minimized, `IsIconic`; read leniently,
  so a missing or odd value is a window and the place still holds):
  `{ "x": 312, "y": 140, "width": 1440, "height": 900, "scale": 1.5, "maximized": false, "full_screen": false }`. It saves once the window
  settles, 1 s after the last change it kept or the last change of mode, one the window made by itself included (a
  `DispatcherQueueTimer` through `WeakTick`), off the UI thread, so a crash,
  a kill or Windows shutting down keeps it too: asking for it swaps the place to write in (`Interlocked`) and never waits
  for a write in flight, which alone holds the file's lock. And as the window closes (`Window.Closed`, so also full
  screen's Close and a restart into an update), on the UI thread, after a write in flight (waited for at most 2 s,
  `AppUpdatesViewModel.SaveWaitAtExit`, as closing waits for the other saves; a write held longer, on a slow or network
  data folder, is logged and the close's save given up) and in place of one not yet written; that save is the last word: the service keeps nothing the closing window still reports (the presenter it
  leaves full screen for) and starts no settle save, and the file writes none that comes after it. A place the file
  holds already is not written again. Temporary files a Granary killed mid-save left (`window.json.<guid>.tmp`, older
  than a minute) are removed as the file is read at start. Closed in full screen or the mini view, that is the window it would have gone
  back to; closed minimized, the last place it had. MainWindow's constructor puts the window there while it is still
  hidden (`WindowModeService.OpenAtLastPlace`, Core's `WindowPlace.OpenOn`): on a display of another scale it keeps its
  size in view pixels, as Windows resizes a window moved between displays, and is fitted onto that display if it then
  does not fit; otherwise the rule above. Maximizing shows a window, so a maximized one is maximized in
  `WindowModeService.Show`, which App calls in place of `Activate`, right before the activation: the first frame is
  already maximized, and un-maximizing goes back to its bounds. Should the launcher's show command (a shortcut's) take
  the place of that first show, a window shown restored is maximized after the activation, and one shown minimized gets
  `WPF_RESTORETOMAXIMIZED`, so it comes back maximized from the taskbar and counts as maximized meanwhile (both logged
  at Debug; with `Start-Process -WindowStyle Normal` or `Minimized` the first show stayed maximized). One closed in full
  screen goes full screen in `Show` too, before the activation, so its first frame is full screen; it is placed at its
  windowed place first, which leaving full screen goes back to, and one also closed maximized is not maximized then
  (that would show it as a window) but on its way out of full screen (`WindowedPlacement.MaximizeOnRestore`), counting as
  maximized meanwhile; a window that is a restored window again before (kept so, or taken out of full screen by Windows
  itself) is not maximized later. Should a launcher's show command take full screen from it, a window shown as a window goes full
  screen after the activation, and one shown minimized as it comes back from the taskbar, as a window that is not
  minimized again, unless a mode change the app asks for (a title, F11, the mini view) came first (logged at Debug; with
  `Start-Process -WindowStyle Minimized` it opened in full screen, not minimized). Files
  are written as other small files are (a temporary file, then `File.Move`, tried again for a moment while something has
  the file open); a write that fails is logged. No file, or one that cannot be read (logged), and Windows places the
  window at 1440 × 900 px. Unreadable counts a file over 64 KiB, which is not read at all, and a place out of range:
  more than 65,536 px out or across, or a scale outside 0.5 to 5 (Windows' 100 % to 500 %, with room). The same check
  keeps such a place from being written.
- **The player's full screen** across titles (Core's `PlayerFullScreen`, unit-tested): as the player is left
  (`PlayerPage.Leave`, after the mini view ended, and `PlayerPage.LeaveWithWindow` as the window closes, which leaves the
  mini view as it is and hands back the save, which `MainWindow.OnClosing` waits for with the playback stops,
  `PlaybackStops.Track`) it keeps whether the window is in the viewer's full screen (`WindowModes.IsViewersFullScreen`: the
  mini view opened from full screen counts, a trailer's own full screen does not), in `playback-device.json`
  (`player_full_screen`, `IPlaybackDevicePreferences.PlayerFullScreen`, written only when it changes), and
  `PlayerPage.Start`, which only a title opened from the app reaches (`MainWindow.Open`: not the bar brought back, the
  mini view left or the next episode), asks `WindowModeService` for full screen when it is set. An Esc that took the full
  player out of full screen counts as full screen only for a leave by Esc (`PlayerPage.CloseByKey`, which the close
  runs within, down to `Leave`; `Left`'s `byEsc`) within `PlayerFullScreen.EscapeWindow` (5 s, on the injected
  `TimeProvider`); any other key or click in the player, an Esc something else took (a skip pill, the marker panel, a
  menu or panel), a window change or minimizing forgets it, and other leaves ignore it. The Esc is
  marked after `SetFullScreen(false)`, whose `Changed` (raised within the call) forgets it. Leaving changes nothing about
  the window.
- **Changed** tells MainWindow (its title bar buttons), the player (its `IsFullScreen` and `IsMiniView`) and the trailer.
- **Drag area**: the title bar's own buttons lie outside `SetTitleBar`'s element, so they take clicks. In full screen the
  window has no drag area at all (`InputNonClientPointerSource`'s caption region cleared); WinUI does not set it again
  while its element keeps its size, so MainWindow sets it once from the element on the way back. Checked by hit-testing
  the strip with `WM_NCHITTEST`.
- **Close** in full screen posts `SC_CLOSE` to the window, the command Windows' Close sends, so `AppWindow.Closing` and
  the player's stop run as on any close.
- **Logs.** The outcome only ("The trailer plays", "can't play in Granary: EmbedRefused"); a blocked navigation is logged
  without its address, its host only at Debug. A YouTube address carries the video's key and stays out of the log.

## Taskbar preview

The player's Previous episode, Play/Pause and Next episode under the window's taskbar preview (docs/ui-design.md, Player)
go through the port `ITaskbarToolbar` (Core): show or change the three buttons' state (`TaskbarToolbarState`: each
hidden, disabled or enabled, and Play/Pause's paused), hide them all, and a pressed event naming the button.

- **`PlayerTaskbarToolbar`** (Core, beside `PlayerSystemMedia` and made and disposed with it by the player page) follows
  the player: shown from a title's load until the player is left, Play or Pause by `IsPaused`. Each button is enabled by
  the rule Windows' media controls use, which `PlayerSystemMedia` shares: `PlayPauseWorks`, and `PreviousWorks` and
  `NextWorks` (its `CanChangeEpisode` and the player's `HasPreviousEpisode` or `HasNextEpisode`). Previous and Next
  show only while `MediaInfo.Kind` is an episode. Until a new title's details have come (`MediaInfo` is `None`) the
  kind it remembers holds while the phase is `Preparing`, so they grey, not vanish, while the next episode loads; a
  title that failed before its details came has none, and leaving the player forgets the kind. It shows only a change
  of that, never a position tick. A press is posted to the UI thread, so it runs after the window's message has
  returned, and runs the player's `PlayPreviousEpisodeCommand`, `TogglePauseCommand` or `PlayNextEpisodeCommand` if the
  rule still allows it. `PlayerViewModel` clears `HasLeft` on a new start only after the title before is cleared
  (`Phase`, `MediaInfo`), so nothing that follows the player shows that title again for a moment.
- **`TaskbarToolbarSender`** (Core) hands each state to the App's Explorer call and keeps it handed on. A failed send
  is sent again after 2 s, also when nothing changed (`PlayerTaskbarToolbar` sends only changes). It gives up only on
  three failures in a row spanning 10 s at least, and then hides the buttons as far as Explorer still takes it. Given
  up, a change at least a minute after the last failure tries again, and so does a new taskbar button. The clock is a
  `TimeProvider`, the retries run on the UI thread through `IUiDispatcher`.
- **`WindowsTaskbarToolbar`** (App) is the main window's thumbnail toolbar (`ITaskbarList3` through its vtable,
  `Interop/TaskbarList.cs`): ids 1, 2 and 3 for Previous, Play/Pause and Next, in that order. The window's messages come
  through `Interop/WindowMessageHook.cs`, the window's single comctl32 subclass, made with the window, which also takes a
  remote's WM_APPCOMMAND: Explorer's `TaskbarButtonCreated` (before it, `ITaskbarList3` is not called; after it, all
  three buttons are added in one `ThumbBarAddButtons`, again when Explorer restarts and makes a new taskbar button), a
  button's `WM_COMMAND` with `THBN_CLICKED` in the high word of wParam and its id in the low word, and `WM_DPICHANGED`,
  which remakes the icons. A toolbar's buttons can be neither added later nor removed, so `ThumbBarUpdateButtons` shows
  and hides them (`THBF_HIDDEN`) and greys them (`THBF_DISABLED`). The icons (`Interop/TaskbarIcons.cs`: ⏮, ▶, ⏸, ⏭)
  are drawn at `SM_CXSMICON` for the window's DPI into premultiplied BGRA and made with `CreateIconIndirect`; the taskbar
  copies them, and Granary destroys its own when they are replaced and when the window closes, with the COM object. A
  failed call drops the COM object, made again for the next try, and is the sender's to try again or give up on. Between
  the player's `Show` and its `Hide` it is `IsInUse` (`InUseChanged`), and the downloads' progress leaves the taskbar
  button alone meanwhile (Downloads, "Downloads in the shell").

## Watch Party

`WatchPartySession` (Core) is the room this profile is in, for the whole app: the hub, the room page and the player's
panel follow it. It joins or opens the room over HTTP and keeps the room socket (`WatchPartyConnection`) while it is in it.

- **The end.** `End` says why the room is over for this device, and stays until the room is left or another entered.
  The room's own close (`room_closed` with its reason: `host_left` when the host ended it or stayed away two minutes),
  an ended snapshot (`ended`), a refused socket ticket (`ended` on 409, `not_found` on 404, `forbidden` otherwise) and
  another device taking this profile's place (`connection_replaced`, `Replaced`) all end it. All but `forbidden` and a
  takeover say the room itself is over: it is marked ended among the recent rooms, and a title noted after that does
  not bring it back. A takeover can be claimed back (Rejoin).
- **The host's End.** `DELETE …/rooms/{id}`; the socket closes and `End` is `host_left`, as the others hear it. An
  answer that the room is over already (409 `conflict`, 404 `not_found`) ends it too, as `ended` or `not_found`, as
  Android's `WatchTogetherRepository.closeRoom` takes the 409. The room's own close may arrive while the End is on its
  way: an end that says the room is over is kept, one that said less (a refused proof, a takeover) gives way. Ends on
  their way are kept by room and entry (the session's generation): a second End of the same entry waits for the first,
  an End of another room or of the same room entered again goes out on its own, and a failed End is not waited for.
  An End that goes through, or finds the room over, marks it ended for the server and profile that entered it. If this
  device is in that room by then, entered again meanwhile included, that engagement ends too; if it left, or is in
  another room, nothing else changes.
- **To the hub.** A room that is over is not shown. The room page and the player each go on to the hub, unless it shows
  already, as a section (`ShowSection`), so Back does not return to the room; the player first leaves as on any exit,
  its position reported. The hub says why in the web's words (`WatchPartyText`) until it is dismissed, which leaves the
  room on this device. A room that only stopped playing is still on: the player closes, and the room page under it shows
  again.
- **From a title's page.** `StartPartyViewModel` (Core, one per detail hero) offers "Start a Watch Party" while the page
  has a title (`ItemDetailViewModel.WatchPartyRequest`), the server's capabilities say rooms with `staged_selection`, and
  the session is in no room. Its sheet creates the room through the session, so the session has the room's proof at
  once: it changes the pause policy where the switch says otherwise, stages the title or (in a vote) suggests it, and
  copies the invite before the room page opens, which says what happened on the way (`WatchPartyArrival`, the web's
  toasts). Each step is for the server and profile the sheet was opened for; a change of either ends it quietly, and a
  sheet put away or a page left mid-create still joins the room but neither copies the invite nor opens the room page.
  Its commands catch every failure, as an exception out of an `AsyncRelayCommand` ends the app: a failed create is said
  in the sheet, a failed step after it only logged once the room stands. The read of the server's rooms an attach
  starts is waited for by nobody, so it catches everything too, and `WatchPartyFeature` drops an answer read for the
  server and profile before.

## Scheduled tasks

`AdminTasksViewModel` keeps visible tasks separate from the activity indicator's internal workers. Its page reads
the list or the open task every 30 seconds, every 3 during a run. It keeps row identities across updates, suspends
polling during edits and cancels the visit on exit. Each command carries the opening account and profile and makes a
single attempt. Schedule edits require a strong ETag from a separate read. A conflict preserves the draft and requires
the administrator to review and accept a new revision before submitting again.

## Server activity

The administrator's activity indicator (docs/ui-design.md, "Activity indicator") is made of three parts.

- **`RealtimeEvents`** (Core) holds the one events connection. For an account whose role is `admin` it wants the
  administrator's channels too (the lane asks for those the server's `hello` offers) and hands every frame, and the connection's state (`EventsConnection`: connecting, live,
  disconnected), on to `ServerActivity`. Not for a profile that switched its indicator off (`ActivityIndicatorSetting`,
  below). With it off, visiting Admin → Libraries still asks for the `scans` channel alone alongside the viewer
  channels. The last library visit releases it, without opening a second lane or persisting an indicator preference.
  Without a complete snapshot the page blocks starts; it can stop known scans in a partial snapshot. The lane takes frames
  up to 1 MiB whole and cuts a larger one to its head
  (`EventsFrame.IsCut`), so a `sessions` frame with every running stream never costs the connection Home and the
  notification count live on (docs/api-contract.md, 12). A frame that is only a cue to read a list again (every
  `sessions` and `tasks` frame, the preparation queue's but its progress readings) never has its payload kept: past
  its first 4 KiB the socket drops the rest as it arrives (`FrameHeadFilter`, `EventsFrames.TakesWhole`), and a
  shorter one is parsed without its `data`.
- **`ServerActivity`** (Core, a singleton) keeps a `ServerActivityState`, a record that is replaced and never changed:
  the administrator's channels the server accepted, the connection's state, and each source's list or null (the
  streams, the tasks and the preparation queue are read; the scans come with the stream alone, with the libraries'
  names read for their rows). The server
  is the only judge of who is an acting administrator: nothing is read before a `subscribed` frame accepted a channel,
  and `access_changed` empties the state until the next one. The scans a new connection inherits are a guess until
  its snapshot confirms or replaces them: one that cannot be read, or has not come after 10 s while a scan of the
  last connection may still run, leaves them not known (`Scans` null and `ScansMayBeMore`), for that connection only;
  with no scan known to run, a snapshot that does not come leaves `Scans` null without it. A `scan.*` event that cannot
  be read (cut for its size, or no run) leaves them not known too: each of them brings a run, so a start or an end was
  missed. A snapshot of the server's full 500 keeps `ScansMayBeMore` until a
  smaller one, so neither a stale list nor a count that scans ending made "exact" is shown. The lists are read over REST when the stream says they
  changed, paced as the web's scheduler paces its own: the first news reads at once, more news during a read or within
  5 s of it makes one more read when that window closes. A list the server does not offer (its channel turned down, or
  403, 404, 501 or 503 on the read) is left out and not asked for again on that connection; another failure keeps what
  was shown, and the window after it grows with each failure in a row (5 s, 10, 20, 40, then 60, or the server's
  `Retry-After` up to five minutes), with one warning in the log per outage and a line when the list reads again.
  While preparation jobs are on their way, their list is also read again 60 s after its last read, whether that read
  answered or failed. A progress reading that comes while that list is being read is put into the answer too, which
  was made before it.
  `RealtimeEvents` tells it of every change of server, profile, role or sign-in under the lock it replaces
  its lane in (`Follow`), and gets a number its frames come under: frames under an older number are dropped, and each
  following has an object of its own that its reads are cancelled by and compared against, so a late answer is dropped
  too. Everything in it is guarded by one lock; `Changed` is raised outside it, on the lane's, a read's or a timer's
  thread, and what a listener throws there is logged and goes no further.
- **`ServerActivityViewModel`** (Core, a singleton) shows the state on the UI thread (`IUiDispatcher`), at most four
  times a second: a scan sends its progress as fast as it counts files, and each look groups the streams and syncs
  every section's rows. The first news after a quiet 250 ms is looked at at once, more news within it once it is up;
  a change of who may see the indicator at all never waits. Its rows are kept by key and updated in place (`ServerActivityRows.Sync`), so a
  row the keyboard is on keeps its focus while its numbers change. The shell says where it is (`ShowsWhenIdle` on the
  admin area's pages) and whether the panel is open; `IsVisible` is the web's rule, and also holds while there may
  be scans nobody knows of. What the shell's keys do around the button that needs no WinUI is in Core too
  (`ActivityIndicatorFocus`: Up at a page's top, and whether a button that goes gives focus back), as is where the
  button lies for a page that must keep clear of it (`ActivityIndicatorPlace`).
- **`ActivityIndicatorSetting`** (Core, a singleton) is the switch of Settings → Navigation & Cards → Server activity:
  the profiles that turned their indicator off, by "server id/profile id", in `activity-indicator.json` in the data
  directory, read and written as `BrowseHeroSetting` does its file. Both parts above follow it. The view model's
  `IsVisible` is false while it is off, whatever the state says, so the button goes with the switch and waits for
  nothing. `RealtimeEvents` cannot give the connection up, which Home's reloads and the notification count live on
  for everyone; it replaces it by one that asks for everyone's channels only and has `ServerActivity` follow nothing
  (`Follow(null)`), so no administrator's frame is sent and none of the lists is read while the switch is off, and the
  other way round when it goes on again. A connection replaced for the same profile on the same server (this switch,
  or an account made or unmade an administrator) costs the profile none of its own news: a reload that waited still
  comes, and when the new connection takes longer than `CatchUpAfter` to subscribe, the app reloads once for what was
  sent to nobody meanwhile, as after any gap that long (a new lane knows of no gap by itself).

## Discord status

An opt-in status in Discord while a title plays (Settings → Playback → This PC,
`IPlaybackDevicePreferences.DiscordStatus` in `playback-device.json`); docs/ui-design.md says what it shows.

- **`PlayerRichPresence`** (Core, beside `PlayerSystemMedia` and made and disposed with it by the player page) reads the
  player and the setting and shows the result on the port `IRichPresence`. Like `PlayerSystemMedia`, it sends only a
  change of what shows: Discord runs the timeline on by itself, so a position tick sends nothing, a jump of more than 3
  seconds does. Discord takes about 5 updates in 20 seconds, so one goes out at most every 4 seconds; a change that has
  to wait goes out on a timer as the player is by then. Clearing goes at once. While a title loads, `PlayerViewModel`
  still holds the position, length and pause of the title before, and it sets `Phase` to Playing before it reads the new
  stream's state. Its seek bar (`CanSeek`) goes off as a load starts (`PlayAsync`) and comes on from a started stream of
  that load, after the position, length and pause; so from a load on, a title shows once `CanSeek` was off and is on
  again while it plays, whichever of the player's changes comes first. A file played directly
  (`PlaybackMediaKind.Direct`) never shows, and a lookup's answer is taken only while its title still plays.
- **`TmdbTitleLookup`** (Core, a singleton) finds the poster and the TMDB page through the server, so Granary needs no
  TMDB key of its own: the catalog item's `tmdb_id` (the movie's, an episode's series'), then the requests detail's
  `poster_path` (docs/api-contract.md, 7.6 and 7.15). It runs only while the setting is on, once per title, server and
  profile (the session's, which the requests go out as: a child's profile may be refused what another sees), and keeps
  the answer for the run, none included; an answer read while the session went to another profile or server is dropped,
  and a server that could not be reached or was busy (429, 5xx) is asked again for the next title. Only TMDB's own
  addresses (`TmdbImages.Poster`, `www.themoviedb.org`) reach Discord: an address of the user's server would show it to
  everyone who looks at the profile.
- **`DiscordStatus`** (App) implements the port with the DiscordRichPresence library over Discord's local pipe, as
  Granary's Discord application (`DiscordStatus.ApplicationId`, whose Rich Presence assets hold the `granary` picture).
  It connects with the first status to show, sends only while Discord is connected, and the latest status again when
  Discord connects or restarts. Without Discord the library keeps trying in the background, which the log says once; a
  clear while Discord is not there stops it. It is disposed when the window closes. The library raises its events on its
  own thread, under the same lock as the UI thread's calls; a client is let go under the lock and disposed outside it.

## Downloads

Films and episodes kept on this PC as the server's managed downloads (docs/api-contract.md, 14). Everything lives in Core's
`Downloads` area; `Api/Downloads/DownloadsApi` speaks to the server, bound to the profile each download belongs to.

### The store

- **Scope.** A download belongs to a saved server's entry, the account signed in there and a profile (`DownloadScope`),
  as the server keeps it for one account, profile and PC. `DownloadScope.Of(session)` is the active one, none unless the
  session is ready.
- **Layout.** Each download has its own folder, `<root>\<server>\acct-<account>\<profile>\<download>\`
  (`DownloadPaths.Folder`). Every part is one folder name made by `DownloadPaths.Segment`: letters, digits, `.`, `_` and
  `-` stay, anything else becomes `_`, and a name that changed, ran over 40 characters, has a capital letter, is a device
  name (`CON`, `COM1`; set apart with a leading `_`), ends in a dot or ends as a hashed name does is cut to 40 characters and
  gets `-` and 16 hex digits of the value's SHA-256. So no id the server sends names another path, and two ids never share
  a folder, also where Windows ignores case. The folder holds `download.json` (the `DownloadRecord`, so the folder
  describes itself), `manifest.json` as the server sent it, `media.part` while the file arrives, then `media.<container>`,
  the artwork as `<kind>.<ext>`, the subtitles as `sub-<reference>.<format>` (the reference made a name as a folder is
  from an id, so a file holds the same subtitle whatever its place in the manifest) and the seek-bar previews as
  `trickplay.json` (their layout, the file and revision they were fetched for, the number of sheets and the set's
  generation) and `tp-<generation>-<n>.jpg`, one per sheet in the server's order; extensions are short plain names or a fallback, never what the server sent
  unchecked. A record's media file is used only when it is such a `media.<ext>` name.
- **Root.** `<root>` is the downloads folder chosen when the download started (`IDownloadPreferences.Folder`, in
  `download-settings.json`; `downloads` in the data folder by default). Choosing another applies to new downloads only:
  the ones there keep their folders. It is a full path below a drive's or a share's root, never the root itself.
- **Index.** `downloads.json` in the data folder lists each download's scope, id and folder, with its row's description
  (`media_item_id`, `title`, series, season and episode), the server deletes still to be sent (`pending_deletes`), the
  removed downloads' folders still to be deleted (`folder_deletes`) and the episodes waiting for the server's limit of
  downloads (`waiting_episodes`, below under "Waiting episodes"). At every start the `download.json` files four folders
  under the downloads folder and the data folder's own `downloads` are looked for, and one the index lacks (a write that did
  not get through, an index that was lost) is taken in. An index that cannot be read is set aside and made again from them.
  The downloads folder can be any folder, a media library too, so that look goes only into names the layout makes (a
  `Segment`'s, and `acct-` and one at the second level), skips the folders the index loaded without counting them (so
  however many downloads the index knows, one it lost is still found), and finds at most 2000 other such folders, each
  counted as it is found (a profile's folder of many downloads is many, not one), so it reads no more records than that;
  it says so in the log when it stops there. A folder's listing is read as it goes, never held whole.
- **What files say.** JSON can say null or anything for every member, so each is checked (`DownloadRecords`). An index
  entry without its scope, id or title, or whose folder is not laid out as above for its scope and id, is left out and
  logged; such a folder is never read, written or deleted. A record with a member missing or impossible (a negative size,
  an unknown state) is damaged; a validator `If-Range` does not take, or a media or artwork file name the store does not
  make, is dropped. A load that fails is tried again by the next call.
- **Missing folders.** A folder that is not there at the start, as on a drive that is not plugged in, keeps its row from
  the index as missing files (`StoredDownload.FilesMissing`), and its record is not written over meanwhile.
  `RecheckFolders` reads it again from its own record once it is back, and turns a folder that went into missing files; it
  reads the disk on the caller's thread, so the queue's loop calls it, never the UI thread. A folder that is there with a
  record that cannot be read is damaged (`StoredDownload.IsDamaged`, said in the log once): its row stays until it is
  deleted. Deleting such a row takes it off the index and queues the server's delete.
- **A missing media file.** Someone who deletes a finished download's media file by hand, as to make room, leaves its
  folder, record and subtitles behind. The load and every `RecheckFolders` look whether a finished download's media file
  is there (`StoredDownload.MediaMissing`), and a play that finds it gone says so at once (`MarkMediaMissing`), for the
  row as that play read it: when the server's new bytes were fetched meanwhile (another revision, or a file of another
  name), the read looked for a file the row no longer names, and the row is left alone. Such a
  download does not play from this PC (`CanPlay`), is not the next episode, counts no space and is not offered for
  deletion; the pages show it as they show missing files ("Missing file", the Android app's status for a finished file
  that is no longer on the device), with Delete alone. The file back in its place, or the download fetched again, ends
  it. The Downloads page asks for a look as it shows (`DownloadManager.LookAtFiles` → `DownloadQueue.RecheckSoon`), off
  the UI thread as every look.
- **Writes.** A change holds at once for `In`, `All` and `Find`, which answer snapshots, and `Changed` follows on the
  caller's thread. The files are written one at a time behind a `SemaphoreSlim`, off the caller's thread, each with the
  latest state, so the last write is the latest, and each is on the disk before it replaces the file. A new download starts
  in an empty folder; a delete still waiting for that very folder leaves the index before the folder is made, so a crash
  cannot delete it at the next start, and a folder whose record cannot be written goes again. A server delete not yet sent
  for that very download leaves with the same index write that keeps it (and a load drops one for a download it keeps), so
  the entry it now belongs to is never deleted under it. A record that cannot be
  written is logged; an index that cannot be written is written again with every following change. Either way the change
  holds for the run, so a full drive still shows a download as failed. A removed row goes first, so the queue lets go of its
  part; its folder goes once the index without it is on disk (each pass deletes only the folders of the index it wrote), and
  a folder something still holds, or whose drive is away, stays in `folder_deletes`, tried again at the next start and at a
  recheck a minute later, then twice as long each time up to `MaxFolderDeleteWait` (10 minutes), unless a row lives in
  that very folder again. A transfer that held its part past those tries (slow to stop, on a busy PC) has its folder tried
  again as it ends, as one not tried yet (`DownloadStore.DeleteFolderNow`, in a write's turn after the pass that found it
  held); the other folders keep their waits. An index the same as the one last written is not written again. A `Changed` handler that throws does not keep a change from being written. Only a folder laid out
  as above is ever deleted. The log names downloads by id: a file system error's message holds the full path, with the
  Windows user name, so only its kind and code are logged.
- **`SafeFile`** (`IO/SafeFile`) writes every one of these files, the settings and the mpv folder's: whole beside the
  file under a name of its own, then moved over it, tried again for a moment while a read holds the file, and given up
  when the file changed meanwhile. Nothing is written outside the data folder and the downloads folders.

### Long paths

A download's folder is the downloads folder and four names: the server entry's id (16 characters), `acct-` and the account,
the profile and the download, each at most 57 characters (`DownloadPaths.Segment`), then a file name such as `media.mkv`;
a file written whole goes first under its name with 37 more characters (`SafeFile`). Under the default downloads folder
(`%LOCALAPPDATA%\Granary\downloads`, about 45 characters) a usual path stays near 200 characters and the longest one the
names allow is near 300; a longer chosen folder adds its own length. So a path can pass Windows' usual 260.

- .NET's own file calls take such paths, which covers the store, the transfer and the page's artwork. `WindowsDiskSpace`
  asks Windows in the extended form (`\\?\`) for a path that long.
- `app.manifest` declares `longPathAware`: it costs nothing, and once the system's `LongPathsEnabled` is on, libmpv's and
  Windows' own calls in Granary take long paths too. Without that setting, File Explorer or a Windows dialog may not open
  such a folder: a shorter downloads folder avoids that.
- Playing does not depend on that setting. libmpv puts the path of the file it plays into the extended form itself, so a
  media file over 260 characters plays. It opens a subtitle file as given, which Windows refuses over 260, so
  `MpvPlaybackEngine.AddSubtitleAsync` hands such a path over in the extended form (`ExtendedPath`: `\\?\`, `\\?\UNC\` for
  a share). `MpvPlaybackEngineTests.AFileWhoseFullPathIsLongerThan260Characters_Plays_WithASubtitleFileBesideIt` holds
  both, in a test process that is not long-path aware, which is what the whole app is without `LongPathsEnabled`.
- The names are not made shorter: the layout keeps every id apart and is already on disk, and a long downloads folder
  could pass 260 whatever the names.

### The Readable folder

Readable file names (Settings → Downloads, `IDownloadPreferences.ReadableNames`, off by default) is Granary's own; no Silo
client has it. The id folders above stay exactly as they are: playback, subtitles, progress and the store's look for
download folders all depend on them. `ReadableFolder` keeps a second tree beside them instead, in `Readable` in the
downloads folder each download is in:

```
<root>\Readable\Movies\Heat (1995).mkv
<root>\Readable\Series\Breaking Bad\Season 01\S01E02 - Cat's in the Bag.mkv
```

- **Hard links.** Each name is an NTFS hard link to the download's `media.<container>` (`IHardLinks`, Windows'
  `CreateHardLinkW` in the app's `WindowsHardLinks`; Core's own `NoHardLinks` makes none), so it takes no space. A link
  cannot leave its volume, so each downloads folder has its own `Readable`, and a download's link is made there. A drive
  without hard links (FAT32, exFAT, most shares) gets none: the failure is logged with its code, the download stays as it
  is, and it is not tried again until the switch is turned on again or Granary starts again. A drive that tells no file
  apart (FAT32 and exFAT have no file ids) is known for one before any folder is made there. Any other failure (no
  access, a folder that could not be made) is tried again later.
- **When.** One run at a time on the thread pool compares the store's downloads with what it made, after each change of
  the downloads or the settings, once the store has read the disk. A change that leaves every download's state, media
  file and missing marks as they were (progress, a position) reads no disk. A run that left something to do (a link a
  program holds, a media file not there yet, a list that could not be read or written) runs again after a minute, then
  after twice as long each time up to 15 minutes, and not at the changes in between: a download that plays changes the
  store every few seconds. A download is linked once it can play (`StoredDownload.CanPlay`). Its link goes when it is
  deleted (also by a sign-out) or downloaded again (it leaves Completed, or comes with a new revision; a link would
  otherwise keep the old file's bytes). A listed link that is no longer there (deleted by hand, or listed just before
  Granary closed) is made again at the next change or start. A download on a drive that is away keeps its link. Turning
  the switch off takes every link away.
- **Never the only copy.** Two names of one file look like a file kept twice in File Explorer. Granary deletes a media
  file only with its download or to download it again; when the media file of a download that is still there is gone
  otherwise, it was deleted by hand, and its link is the copy that is left. That link is never deleted, with the switch
  on or off: it is no longer listed, so it is the user's own file from then on, also when the download's row is deleted
  later. The same holds when the download's whole folder was deleted by hand. It does not hang on the file's number of
  names: File Explorer's Delete moves a file into the drive's Recycle Bin, where it keeps a name. As a second guard,
  `IHardLinks.TryRemove` without `evenTheLastName` reads the number of names from the handle it deletes through and leaves
  a last one. Only a download that was deleted or downloaded again takes its last name along.
- **Only its own.** Two things are ever deleted, and nothing else:
  - *A link.* `readable-names.json` in the data folder lists every link made, with the media file's identity (volume
    serial number and file id) and the download's revision then; a link is listed before it is made, and only full paths
    without `..` are taken from the file. A listed link is deleted only at a path in the `Readable` folder of its
    download's own downloads folder, and only while the file there still has that identity:
    `IHardLinks.TryRemove` opens the file itself (never what a link there points at), reads its kind and identity from
    that handle and deletes the name through the same handle (`SetFileInformationByHandle`), so nothing put there in
    between is ever deleted. A file someone else put at a name stays, as does a folder or a junction there. The delete is
    Windows' POSIX form where the drive has it: the name goes at once, and a player that has the file open reads on. One a
    program holds without letting it be deleted is tried again later.
  - *An empty folder a link left.* When a link is taken away, or was planned and not made, its folder and the folders
    above it up to `Readable` are looked at, and each goes if it is empty. The delete is never recursive, so a folder with
    someone's files in it cannot go; a folder no link was in is never looked at. No list of folders is kept: after a
    start, an empty folder a crash left stays until a link leaves it again, and a series uses an empty folder of its
    title rather than making a second.
  - Neither through a junction or symbolic link: one on the way, or at `Readable` itself, makes and deletes nothing there.
  - A list that cannot be read is read again later rather than started over, as every link it names would be lost; one
    that is no list is kept aside as `readable-names.json.bad`. A name that already holds the download's own file (its
    link from before such a list) is taken back rather than made again with ` (2)`.
- **Names** (`ReadableNaming`). A colon becomes a dash, as do `/ \ |`; `"` becomes `'`; `? * < >` and control
  characters go; spaces are collapsed, trailing dots and spaces trimmed, a device name gets a leading `_`, and a title is
  cut to 100 characters between two characters, `Untitled` when nothing is left. A film is `Title (Year)`, the year from
  its `manifest.json`; an episode `S01E02 - Title` in `Season 01` of its series' folder (`E05 - Title` without a season).
  A name that is taken, by another download or a file of someone else, gets ` (2)`, ` (3)` and on; a series keeps the
  folder its first episode got, and another series of the same title gets ` (2)` (an episode's year is its own, not the
  series', so it does not tell two series apart), as does a series whose title is a file, a junction or a folder with
  someone's things in it.
- **What it is not.** A name is the download's own file, not a copy: what another program writes into it is written into
  the download. A downloads folder copied to another disk arrives with whole files in `Readable`, which are not the
  download's and so stay as they are. A link is not looked for on the disk between changes: no folder is watched.
- **English folder words.** `Readable`, `Movies`, `Series` and `Season` stay English in every language: names on disk do
  not move when the language changes, and other players recognise them.
- **Every profile.** The tree holds every profile's downloads on this PC, as the id folders beside it do; one that
  followed the active profile would be taken down and made again at each switch. The same title downloaded by two
  profiles shows twice, the second with ` (2)`.
- The store's look for download folders passes `Readable` by: it is no name `DownloadPaths.Segment` makes (its capital).

### The transfer

`DownloadTransfer.RunAsync` brings one media file into `media.part` and answers a `TransferOutcome`: its result, the
validator the bytes on disk came with, how long to wait when the server is busy, and the bytes on disk. The part is never
deleted here; every result but Completed keeps what was written.

- **Resume.** The part is cut back to the resume point (the queue's, kept within the part and the file), then written
  through one `FileStream` (shared for reading, asynchronous, 1 MiB reads). A resume asks `Range: bytes=<offset>-` with
  `If-Range` and the validator: the strong `ETag`, else `Last-Modified` in its HTTP form (`ByteRange.IsValidator`).
  Without a validator `If-Range` takes, a resume starts over, so two versions' bytes are never joined. A 206 must start
  exactly at the offset and end within the file, and its `ETag`, or else its `Last-Modified`, must be the validator's when
  it names one: the rest of another version empties the part (an integrity failure). A 200 means the file changed on the
  server (or there was nothing to resume): the part starts over from its first byte. A 416 on a part of exactly the file's
  length, when that length is known, is done. A part that cannot be cut back (another program has it mapped) is a local
  failure like a write that fails, never an exception. Offsets, `Content-Range` and sizes are `long` throughout, for files
  over 4 GB.
- **The validator first.** `RunAsync`'s `onValidator` is told the validator of the bytes in the part whenever it changes,
  as the answer arrives and before any of its bytes are written, and the queue keeps it in the record. So a transfer that
  is cancelled (a pause, a metered connection, a profile switch, Granary closing) or killed resumes with `If-Range` from
  its bytes. A part that starts over is emptied before the new validator is told: no crash pairs a new validator with old
  bytes.
- **Length.** `TransferJob.ExpectedBytes` is the file's exact length: the manifest's `integrity.expected_bytes` or the
  ready entry's size, never a preparing entry's estimate. A total from the server that is not it, a body that runs past it,
  or no known length at all is an integrity failure; nothing past the file's end is written.
- **On the disk.** The part is flushed to the disk (`FlushFileBuffers`) every 3 MiB, so with 1 MiB reads at most 4 MiB,
  the queue's resume margin after a restart, are ever written but not on the disk, and once more before it counts as done.
- **Space.** Nothing is sent when the folder's drive is not there (`IDiskSpace.FreeBytes` null: missing folder) or, the
  size known, the rest from the offset actually used does not fit beside `SpaceReserve` (256 MB). Every 64 MB written the
  free space is looked at again, and below the reserve the transfer stops; Windows' "disk full" errors stop it the same
  way, and a folder or drive that goes away on the way is a missing folder. Core's own `DriveInfoDiskSpace` measures
  lettered drives; the app's counts network shares too.
- **Stall.** Every read, and the wait for the answer, has `StallTimeout` (60 s) on a `CancellationTokenSource` on the
  `TimeProvider`: a connection that brings nothing for a minute is given up to be tried again.
- **Answers.** 200 and 206 bring bytes. 409 `prepared_file_expired` is Expired (the queue prepares it again); another 409,
  a 403 or another 4xx, and a
  request that cannot be made (an id or validator the API refuses) are Refused, since asking again gets the same answer;
  404 Gone; 429 and 503 Busy, with their `Retry-After` when they name one; 401, or 403 `profile_verification_required`, Signed out; a
  5xx, a lost connection or a body that ended before the file did is Unreachable, to try again later; a request the server
  would get as another profile is not sent (Profile changed). The log names the download and the status, and a problem
  code only when it is one Granary knows, never an address or a local path: a network error's message can name the
  server and a file error's the Windows user's folder, so only their kinds are logged.

### The queue

`DownloadQueue` (a singleton the app starts in `App.Launch`, after the local route, and stops when the window closes,
waiting `StopBudget` for it) runs the active profile's downloads, as many at once as Settings → Downloads' Simultaneous
Downloads says (`IDownloadPreferences.SimultaneousDownloads`, 1 to 4, two by default as Silo's Apple app), oldest first:
those queued or under way, not paused by the viewer, not gone from the server and not missing their folder, passing over
a monitored series' episode a storage limit holds ("Series monitoring").

- **One loop.** It decides what starts, on a wake: `Wake()`, a session change, `INetworkLink.Changed`, the download
  settings changing, the store changing, a transfer ending, the server work ending, or a timer at the earliest time
  something waits for (a retry, a status report, a delete or a registry read to try again, the next look at preparing
  copies, a folder recheck). Each pass starts a folder recheck when that is due, `FolderRecheck` (60 s) after the last one
  ended or when a transfer found its folder gone; it runs beside the loop, one at a time (none is due while one runs), since `RecheckFolders` reads the disk for
  every download, a slow drive's included, and wakes the loop when it ends. The pass then activates the scope with the server when it becomes the active one (below), starts transfers, and hands what the server is
  to hear to the server work. Work that fell due while a pass ran gets the next pass at once; nothing else does, so the loop
  never spins. An iteration that fails, the wait after the pass included, is logged and the loop carries on. The event
  handlers only cancel and wake, so nothing of a transfer ever runs on the UI thread; cancelling goes through `CancelAsync`.
- **The server work.** Reading the registry, refreshing manifests and sending deletes and status reports run in one task
  beside the loop, one at a time, which the loop does not wait for: a server slow to answer never holds a transfer back. It
  wakes the loop when it ends; one that fails unexpectedly waits a minute.
- **Stopping a transfer.** A transfer stops at once, keeping its bytes, when its download is deleted (the store's
  `Changed` comes before the folder is deleted, so the part is let go first; one that lets go later has the folder tried
  again as it ends), paused by the viewer or no longer to be
  fetched, when the connection turns metered without Settings → Downloads allowing it (`IsWaitingForUnmetered`; nothing
  starts then either), when the session's profile changes (only the active profile's downloads run; another profile's
  carry on when it is active again), when a sign-out took its account's downloads off this PC (below), and when the queue
  stops. A stopped transfer is queued again; one the queue's own stop ended stays Downloading.
- **A sign-out under way.** Once a sign-out has marked its account's downloads cleared (`DownloadStore.MarkCleared`), the
  queue starts nothing more for that scope while it is still the current one: no activation, transfer, registry read,
  delete or report, and server work under way stops between two requests. The queue takes the store's `ClearGeneration`
  whenever another scope (or none) becomes the current one, so the same account signed in again runs as before. The
  sign-out ends its clear once it was tried, whatever came of it (`EndClear`, raising `ClearEnded`). When the session is
  still that scope then (the sign-out failed), the queue takes the `ClearGeneration` too, unless another clear of the scope
  is under way, and runs its downloads again: the ones the sign-out took stay gone, new ones start.
- **Resume.** Within one run a transfer carries on from its whole part. One found Downloading at the start (Granary or
  Windows stopped in the middle) gives up `ResumeMargin` (4 MiB) of its part: the transfer flushes every 3 MiB of 1 MiB
  writes, so no more was written but not on the disk. The validator is in the record before the bytes it belongs to are
  written (`onValidator`, written with `UpdateAsync`), so a stop or a kill resumes with `If-Range`; a download deleted
  meanwhile ends its transfer as a stopped one.
- **Outcomes.** A lost connection, a server error or a folder whose drive does not answer is tried again after 1, 2, 4,
  8, 16, 32 and then every 60 s (`RetryDelays`), from the start again once a transfer got further. A busy server's
  `Retry-After` is waited for, from 1 s up to 5 minutes (`MaxBusyWait`); one that names no wait, or less than a second, gets
  the retry delays, longer with each busy answer in a row. 401, or a profile that wants its PIN again, stops the profile's
  downloads until the session changes from the one the transfer started in (a session that changed meanwhile has them run
  again at once); a request that would have gone as another profile does the same. A full drive fails the download as "not
  enough space", its bytes kept for Resume. A file of another length starts over from its first byte once, and fails the
  second time in a row. Refusals go to what the server says (below). A missing folder waits until a recheck finds it.
- **Status reports.** Turning Downloading or Completed records a `DownloadStatusEvent` with the time of the change in the
  record (`PendingReport`). The transfer takes the place of its download's report sender before it writes "downloading",
  then sends it itself before it asks for the file, waiting at most `ReportBudget` (15 s), and no longer once the transfer
  stops (a pause, a new revision, a delete). When the server work's send held
  the place first, the transfer waits for that one and then sends what it left, since it may have looked before
  "downloading" was written. "completed" goes with the server work, so a finished transfer frees its slot at once; while a
  "downloading" is still unsent, "completed" waits behind it (`NextReport`) and follows once it went or was refused. One
  that does not go is sent again as it is, time included, after the retry delays, whoever sends it; the loop is woken to
  know when, also when the transfer's own send ran out of time. A new report (a new transfer's "downloading", or none after
  a new revision) does not wait out the delay of the one it replaces. One the server will not take (another revision, an entry
  preparing again, a time it refuses) is dropped. A completed transfer renames `media.part` to its media name before the
  record says Completed.
- **Speed.** Each running transfer measures how fast its bytes come (`TransferRate`, kept under the queue's lock from the
  bytes each read reports, on the `TimeProvider`'s clock): the bytes of the last 5 s over the time they took. There is no
  speed before 2 s of bytes, so a first read says nothing it cannot know, and none once no bytes came for 3 s, as the
  Apple app drops its rate; bytes after such a gap, or fewer than before (a part that started over), start a new measure.
  Points under a quarter second after the one kept before are not kept, so a fast link's hundreds of reads a second
  cost nothing. The measure goes with the transfer. `DownloadManager.BytesPerSecond` reads it for a page, without the disk
  or the connection.
- **Stop.** `StopAsync` stops the loop, the transfers and the server work and waits up to `StopBudget` (2 s) for them to let
  go of their files, logging when they did not or when one failed; it never throws, also when a request was cancelled
  under way or `Dispose` came first. `Dispose` stops everything without waiting and lets go of the queue's cancellation
  source and its reconcile gate; twice is no change, and what still runs ends quietly.

### What the server says

The queue keeps the PC's downloads in line with the server's registry (`DownloadQueue.Server`), following the server's
client guide.

- **Scope activation.** When a profile's downloads become the active ones (a start, a profile switch, a sign-in that
  came back), the queue reads the capability once: `revoked_removes_local` lets a revoked download's files go, and one
  that cannot be read leaves it off. Files always come from `/file`, as Silo's apps take them, never through a proxy
  node. Then it
  reconciles, both before the scope's first transfer starts, and the server work reads completed downloads' manifests again
  that are a day old (`ManifestRefresh`). The scope counts as active only once that went through: an activation that
  failed is done again a minute later, or at once for another profile or a new session; a wake before then does not ask
  the server again. A pass that finds no scope to run (signed out, a sign-in that failed, a sign-out under way) drops that
  retry, so its time never has the loop look again pass after pass; the scope activates anew once it can run. A pass takes the scope, its server and the session's
  generation together, and starts no transfer once another scope is the active one.
- **Reconcile.** `ReconcileAsync` reads every page of the registry (the cursor until `has_more` is false) before anything
  counts as gone, and judges only the downloads kept before it started reading, so one created meanwhile is never taken
  for gone. A registry that does not end (no cursor, a cursor that comes back, over 1000 pages) is not whole: nothing
  counts as gone from it. A page whose `page` does not say `has_more` is no answer at all (`DownloadPageInfo`), never the
  last page, here as for the monitor list and the progress listing; a page without its `page` at all ends the reading
  with the registry not whole (Silo always writes it). Per entry: `preparing` makes a download that is under way Preparing, with the server's progress;
  `ready`, `downloading` or `completed` queues a preparing one, and takes the entry's size, which is exact once it is
  ready (a preparing entry's is an estimate, and a transfer against it would fail its integrity); a larger `revision`
  stops the transfer, deletes the media, the part and the manifest and queues the download again for the new bytes, with
  its subtitles fetched again, and wakes the loop once that is done; `revoked` with `revoked_removes_local` deletes the
  files, then the entry, and otherwise, like `cancelled`, keeps a completed download playable and fails one still to fetch,
  both "no longer available" and never fetched again; `failed` fails one under way. A larger revision that is `revoked`,
  `failed` or `cancelled` replaces nothing: the copy on this PC takes the status as it is. A download the whole registry no
  longer lists is no longer available unless it is completed: that one stays as it is. A registry that cannot be read
  changes nothing; a read that was asked for (a refusal, a report the server did not take) is asked for again after the
  retry delays. Failed downloads stay failed: only Resume tries them again, so a refusal never turns into a loop.
- **Preparing.** While a download of the scope is Preparing, the registry is read every `PreparingPoll` (10 s).
- **Refusals.** `409 prepared_file_expired` from the file route asks `POST /prepare` once for that answer and waits as
  Preparing until the registry says ready. A revoked entry, another 409 or a 404 fails the download and reconciles, which
  tells revoked, replaced and gone apart. A status report the server refuses for another revision reconciles too.
- **Assets.** Before a download's first transfer, `DownloadAssets.FetchAsync` reads the manifest and keeps it as sent
  (`manifest.json`; its `integrity.expected_bytes` becomes the file's exact length), then the `poster`, `backdrop` and
  `series_poster` artwork (`<kind>.<ext>`, named after the image type) and every subtitle (`sub-<n>.<format>`). Only paths
  that are this download's own artwork or subtitles are asked for (`DownloadsApi.AssetPath`), since they carry the
  profile's credentials. Artwork or a subtitle that does not come (404, a busy store's 503, a stall of 60 s, over 512 MiB)
  is logged and left out, to be tried at the next refresh; a manifest that does not come ends the attempt as the file
  would have. The record keeps the artwork's file names and each subtitle's revision; a refresh fetches the artwork the
  folder lacks and the subtitles whose revision changed. The seek-bar previews come apart from them
  (`DownloadAssets.FetchPreviewsAsync`, in `DownloadAssets.Previews.cs`): beside the media's first transfer, which they
  never hold back (the transfer ends with them, so a stop or a replacement stops them too), and after each refresh.
  They are the previews (11.4) of the kept manifest's `media_file_id`, read as the download's account and profile, their
  sheets fetched one after another without credentials through the artwork client (signed addresses, possibly on another
  host; never logged). The read and all sheets together have `PreviewDeadline` (60 s); a set slower than that is tried
  at the next refresh. Each set kept gets a generation of its own (8 hex digits) that its sheets are named after, so a
  new set never overwrites the sheets of the one before. Once all its sheets came, `trickplay.json` is written whole and
  names it. The set it named before stays beside it, since a play that began with that set reads its sheets only as it
  shows them; older generations go, with pieces of sheets that never came whole (`*.arriving`), as far as nothing holds
  them. A set that does not come whole leaves the one kept before as it was. A list with an empty entry, or a grid past
  the seek bar's bounds (`PlayerTrickplay.IsDrawableGrid`: thumbnails up to 4096 px a side, sheets up to 100 by 100,
  which streams' previews share), is not kept. A set is fetched again when the download's revision, the file or the
  server's layout differs from the kept one, or a sheet is missing; otherwise a refresh costs only the previews' read. A
  set over `MaxPreviewSetBytes` (64 MiB; a 2-hour film's takes a few), counted as its bodies arrive, is not kept, and its
  `trickplay.json` says so, so it is not fetched again while the layout stays the same. The set is kept under the file
  asked for. A 404 keeps a set of the same bytes and drops one of another revision or file (a replacement deletes only
  the media and the manifest); any other failure is logged and leaves the download as it is. A download made before
  this gets its previews at its next refresh (a day after its manifest was read). Deleting a download deletes its
  folder, previews included, and the space a scope's downloads take (`DownloadStore.BytesOnDisk`) counts every file. A refresh that finds the manifest of another revision than the
  finished media keeps nothing of it, since its tracks and subtitles describe other bytes, and reads the registry again,
  which replaces the download for the new ones (the Apple app's subtitle refresh passes such a manifest over too). A
  replacement stops a refresh of its download that is under way and waits for it to end before the old files go, as it
  waits for the old transfer: the refresh would write the old revision's artwork and subtitles after them. It waits
  `RefreshStopBudget` (5 s) at most, logging when that ran out: a refresh stuck in a write that does not observe its
  token (a file written whole on a disk that does not answer) can still finish that one file, an old manifest that no
  play takes for the new bytes (it compares the revisions) or a subtitle that stays until its revision changes. Before
  the first transfer a manifest of another revision than the record's is not kept either: an older one does not describe
  the file fetched next, and a newer one would leave the record behind the bytes it fetches (the server would refuse its
  reports, and the registry replace the download once the file came, fetching it again). The attempt ends as one whose
  manifest did not come and reads the registry again, whose larger revision replaces the download the usual way; the next
  attempt, at once after a replacement and after the retry delays otherwise, reads a manifest of its own revision. So
  the manifest beside a download is always of its record's revision. The finished file is named after the manifest's
  container.
- **Deletes.** The deletes still to send (`pending_deletes`) go out for the active scope, bound to its profile, each once
  its folder is gone (`DownloadStore.FolderBeingDeleted`; a folder on a drive that is not there does not hold it back): the
  files go first. The server work looks at the folder when it is about to send, and remembers one still there until the
  next folder recheck, so the loop never reads the disk for a delete. A removed download's folder that goes raises the
  store's `Changed`, so the delete it held back goes at once. While any removed download's folder is still there,
  with a delete to send or without (a sign-out), a recheck tries it again when its next try is due
  (`DownloadStore.NextFolderDeleteAt`): a minute after the first, then longer, up to ten minutes. One the server takes, or will
  never take (a client error), is forgotten; after one that cannot go now, they wait for the retry delays.

### Starting and deleting

`DownloadManager` is what the view models use; `DownloadsFeature` says whether downloads are offered.

- **Offered.** `DownloadsFeature` reads the capability once per server, account and profile (a failed read again after a
  minute, a cancelled one at the next refresh; a late answer for a profile that is no longer the active one is dropped,
  and a refresh that waited for the downloads to be read while another profile became the active one reads nothing,
  which would clear that profile's answer): `CanDownload` when it is `enabled && allowed`, as Silo's Apple app gates it, and `IsOffered` (the sidebar's
  entry) then or while the profile has downloads on this PC, which stay playable and deletable whatever the server says.
  Downloads on this PC show the entry before the capability is read, so it never waits for a server that cannot be
  reached, whose read can take the connection's whole timeout to fail.
- **One create.** `StartAsync` creates the server's entry for one film or episode: a film's `content_id` is its own id,
  an episode's its series with the episode as `episode_id`, the version the viewer chose, the preset, `caps` from this PC's
  playback report and `expected_revision: 0`. A second press while a create for the same title runs, or for a title the
  PC keeps, creates nothing (`AlreadyDownloading`). A create is never sent again: when its answer did not come, or was a
  conflict or a server error, the registry is read and the newest entry for that film or episode that is not over and not
  kept here is taken over; none is a failure. When the create was refused as a conflict and the title's entry ended
  (revoked, failed or cancelled), one explicit second create revives it: `expected_revision` the registry's revision of that
  entry and `expected_download_id` its id. Whatever that answers, nothing is sent again; a second conflict fails. An entry
  whose delete this PC still has to send is never taken over or revived (the delete would end it under the new download):
  that start fails, and works once the queue has sent the delete. The download dialog binds its start to the profile active
  as it opened, or as a card's dialog began its last read of the offer, so Try Again after a switch reads and downloads for
  the new one (`StartAsync`, `StartSeasonAsync` and `StartSeriesAsync` with `onlyFor`): with another profile active by the
  time Download is pressed it sends nothing (`Unavailable`; a season or a series counts nothing) and says it did not start,
  so a download never lands on a profile the dialog was not opened for. An answer for another title is a failure too. 403, 404 and 501, or a title the server passed over, are `Unavailable`. The entry is
  kept with the request's title, series, season and episode, queued, or Preparing while the server prepares a copy, and the
  queue is woken. Once the server made it, a cancel does not keep it from being kept. A download kept again takes its unsent
  server delete off the index in the same write. A create takes the store's `ClearGeneration` before anything else, and its
  entry is not kept when a sign-out cleared the account's downloads since (`AddUnlessClearedAsync`, checked in the same
  change that adds the row, so a sign-out either keeps it out or takes it with the rest): the start fails, nothing goes on
  the disk, and the server's entry stays, as any entry of an account that signed out. While a sign-out of the account is
  under way (`IsClearPending`, checked after the generation is taken), a start creates nothing and is `Unavailable`: its
  download would be kept after the sign-out took the account's along, and stay behind as a row of a signed-out account.
- **Seasons and series.** `StartSeasonAsync` sends one create per episode, in order, passing over the episodes this PC has
  or is fetching, and counts what started, what was there and what failed. `StartSeriesAsync` does the same for a whole
  series, season after season in the order its offer lists them (`DownloadOffers.ForSeries`: by number, the specials last),
  so the queue, which takes the oldest first, brings the first episode first. Both stop, with those counts, when they are
  cancelled (between two episodes: a create under way is not cut off, since one the server made is kept), the profile
  they started for is no longer the active one, or the server refused a create, or its revival, for the account's limit
  of downloads (429 `rate_limited`, `DownloadStartResult.Limited`, `SeasonStartResult.ReachedLimit`): every create after it
  would be refused alike, so that episode and the ones after it wait (`SeasonStartResult.Waiting`, below). An episode
  waiting already counts as there, so Download pressed again sends nothing for it. An episode the server will not let the
  profile have (403, 404, 501: a preset it
  cannot prepare from that episode's source) does not stop them, as the server's own batch skips such episodes and goes
  on. Silo's apps send a series as the server's batch (`series: true`, a page of 50 episodes at a time); Granary asks per
  episode, as for a season, so each episode gets the file the dialog's size counted (its first) and the create's guards
  above. Neither app caps a series or asks about it; Granary's dialog says how many episodes and how much space, and its
  free space check holds back one that does not fit. However many there are, the queue runs them as many at a time as Simultaneous Downloads says.
- **Waiting episodes.** The episodes a season's or a series' run could not register past the server's limit
  (`WaitingEpisode`: the profile, the series, the numbers and title, the file and quality the dialog chose) wait in line in
  the store, `waiting_episodes` in `downloads.json`, so they hold across starts. A sign-out takes its account's along, as
  it takes its downloads (`RemoveWhereAsync`, by the clear generation the run began at), and an episode that gets
  downloaded, however, leaves the line in the change that keeps its download. `DownloadManager.Waiting.cs` asks the active
  profile's line again, the first first, one create each through `StartAsync` and its guards, bound to the profile the line
  is for (and the create to its account and profile, as every create is; a season's run binds its creates to the profile
  it started for the same way): a switch to another profile leaves it waiting for its own, and the head is looked at again right before its
  create, so one the viewer took out of line is not asked for. The server's 429 says neither which limit it is nor when to
  come back, so one rule serves both: the line is asked again once one of the profile's downloads leaves Preparing while it
  is kept here (its file is ready on the server: an entry the server prepares holds a place of the limit at once), or its
  delete reached the server (the queue sent the pending delete: the server drops a device's deleted entry, which then
  counts toward neither limit; a download deleted here holds its place until then), or after a wait of 1, 2, 5, 10, then
  every 30 minutes while the server still refuses, or the server's `Retry-After` when it names a longer one, kept to 30
  minutes (a date years ahead included), as the sign-in's and the token refresh's are. A place freed while the head's
  create is under way is not lost to that create's refusal: a free count is taken before the create and compared after
  (`_freeGenerations`, per server and account, since the limit is the account's: a place another profile of the account
  frees counts, one another account frees does not). The same holds for a season's or a series' own create, before anything waits: a store change keeps
  what it compares with whether or not episodes wait, so a download leaving Preparing while that create is refused lets the
  line it starts be asked at once; a switch of profile takes the new profile's as that, so one of its downloads leaving
  Preparing before any store change counts too. Of two refusals, the later free count is kept: an older one, from a create sent earlier,
  would make a place freed before the later refusal look freed after it. A timer that fires before the wait is over (the clock stepped back) is set again for the rest of it.
  Then it goes on as far as the server takes them. Its outcomes:
  - taken, or the download is here already (found in the store): the episode leaves the line;
  - another start of it under way (the viewer's own Download, `AlreadyDownloading` from the create guard): it stays until
    that download is here, since that start can still fail or meet the limit, and the line waits;
  - an episode the server no longer offers the profile (403, 404, 501, skipped), or a refusal it would give again (another
    4xx but 401, 408, 409, 425 and 429; an answer for another title): it leaves the line, logged without its title or id;
  - no clear answer (none, a 5xx, a conflict the registry does not explain, an answer that is no Silo answer, which
    `SiloHttp` reports as unreachable): the line waits as after a refusal, and after 3 such tries in a row the head goes to
    the back of the line, since it may have reached the server but must not hold the others back;
  - a run that fails unexpectedly waits as a refusal does, so it is not tried again at every store change.
  At a start, and at a switch to the profile, the line is asked once, then waits. One run at a time: a store change only
  notes what it freed and starts one when episodes wait; a timer starts one when the wait is over.
  Its state sits under the manager's lock, which is never held while the store writes, a create runs or a timer fires. The
  store change's handler reads the profile's downloads and deletes under it, so two changes on two threads leave the later
  read as what the next one compares with: those reads take the store's own lock inside the manager's, never the other way
  round, as the queue's lock comes before the store's. So the store raises `Changed` under no lock of its own: its first
  load and the folder work a recheck starts begin on the thread pool, since work that is done at once would otherwise
  raise it on the thread holding the store's lock. The creates take no token of their own: `SiloHttp`'s client bounds each at 100 s. A season's
  or a series' run that the viewer cancels while its create is under way keeps nothing waiting when that create meets the
  limit; the cancel is looked at again in the store change that would put them in line (`AddWaitingUnlessClearedAsync`
  with the run's token), so one that comes just before it keeps none either. The run answers how many of the series'
  episodes wait as they went in line, not as the line is read after, which a place freed meanwhile may have shortened. A waiting episode counts as on its way wherever a download does: a season's or a series' offer leaves it out
  (`DownloadOfferReader`, the season page's `DownloadActions.StateOf`, which says "Queued" and opens the Downloads page),
  and the series dialog's This Episode cannot be chosen. The dialog's count is the series' whole line. The Downloads page
  says how many wait (`DownloadManager.WaitingCount`) with Cancel (`DropWaitingAsync` for the profile), and a series'
  Delete all episodes drops that series' line too, as Settings → Downloads → Remove all downloads drops the profile's:
  before the deletes, since a delete that reaches the server frees a place and would start one of them again.
  `DropWaitingAsync` never waits for a create of the line under way, which may hang on the network: such a create keeps
  its download only while its episode is still in line, asked in the store change that keeps it (`AddUnlessClearedAsync`
  with `onlyWhileWaiting`), so the download is either kept before the line went, and the deletes, which read the series'
  (or the profile's) downloads after it, take it along, or never kept, the server hearing the delete of the entry it
  made (`QueueServerDeleteAsync`, which queues each entry's delete once, and none for a download kept here). That read is
  for the profile the question was asked in (`DownloadIdsIn`), whichever is active by then. The store logs whether such a
  download was kept out because its episode left the line or because its account's downloads were cleared. The head is looked at again right before its create, too.
- **Pause and resume.** Pause marks a download paused by the viewer (it stays paused across starts), and the queue stops
  its transfer. Resume clears that, queues a failed download again from the bytes it has, unless the server no longer has
  it, and has one that waited out a retry delay tried at once.
- **Delete.** The files go first: the row leaves the store, the queue stops its transfer, the folder is deleted once the
  index without it is written; then the queue sends `DELETE`, bound to the download's profile, kept in `pending_deletes`
  while the server cannot be reached and sent while that profile is the active one. A row whose files are missing is taken
  off the index the same way, and the server still hears it.
- **Items.** `Items` lists the active profile's downloads newest first as `DownloadItem`s: the record, the bytes so far
  (the queue's count, the whole file once downloaded), whether the connection holds it back, and the poster's and the
  series poster's files as the record names them, so a page never reads the disk for them. `DownloadText` words their
  status, as the apps do. `Changed` follows the store, the queue's progress and the feature, on any thread; progress alone
  comes as `DownloadProgressedEventArgs` naming its download, whose bytes `BytesDone(id)` gives.
- **The title page.** `DownloadActions` gives a title its Download item from `ForItem` and the feature; a page follows it
  while it shows (`Follow`), which reads the capability and posts one refresh to the UI thread per burst of `Changed`; a
  transfer's progress (`DownloadProgressedEventArgs`) counts only for the title and the episodes the page lists, also
  once the page read them again after a playback (`ItemDetailViewModel.Spoilers.cs`). The
  download dialog's `DownloadOptionsViewModel` reads the free space once per dialog on the thread pool (`SpaceRead`) and
  shows it on the UI thread; Download waits for that read and does not start what would reach the transfer's reserve. A
  read that fails or takes longer than `SpaceReadTimeout` (5 s, a share that does not answer) leaves the space unknown,
  which holds nothing back: the transfer checks it again.
  The app shows the dialog through `IDownloadOptionsDialog`; until it registers its own, Core's `NoDownloadOptionsDialog`
  shows nothing, so the services resolve without it. The App's `DownloadOptionsDialog` keeps it open while Download's
  `StartAsync` runs and when it answers false: the click never closes it, and the dialog hides itself once the start
  answers true. A deferral of the click would hold Cancel and Esc back, since ContentDialog drops a button's click while
  another's deferral is out. Cancel or Esc meanwhile calls
  `StopStarting`, which cancels the token of a season's or a series' run (checked between two episodes; each create gets
  none, so one under way is kept), and `StartAsync` then answers true, which closes the dialog. `ItemDetailPage` follows
  from `OnNavigatedTo` and stops in `OnNavigatedFrom` and as it unloads, so the downloads never hold a page that left
  (`ItemDetailDownloadsTests`). The page and the cards offer a title the same way (`DownloadOffers`: the request, the
  version rows with their sizes, the runtime, a season's or a series' episodes with a file that are not on this PC, and
  of those the ones watched to their end with each one's size, `EpisodeFacts`). The offers stay whole: whether a season's
  Download season shows, and the "on this PC" words, go by every episode left; the dialog's "Only unwatched episodes"
  takes the watched ones out of what it counts and starts (`Unwatched()`), and starts nothing when none is left. A
  series' offer also carries the Apple app's This Episode and Season N (`SeriesDownloadOffer.Episode` and `Season`, from
  the series' `play_content_id` and `play_season_number`, else the Apple app's next episode), so its page, its card and
  the Downloads page give the same rows; whether This Episode is on this PC is the dialog's to word. A
  series' page lists one season's episodes at most, so its Download series reads them as a card does
  (`DownloadOfferReader`, through `DownloadActions.OfferReadAsync`) and stays whatever is on this PC.
- **The cards.** `CardDownloads` (one for the app) gives every film's, episode's, season's and series' card its entries,
  which `MediaCardView` asks for as its menu opens (not with every card it shows while a row scrolls) and puts before Not
  Interested: from `DownloadActions.StateOf` and `CanDownload` alone, so a menu never waits for the server. The menu items run the entries' commands on Click rather
  than binding them, since a command of the app's would hold every item a menu ever made. A card carries no files, so its
  Download opens the dialog at once (`DownloadActions.OfferReadAsync`, `DownloadOptionsViewModel.ForReading`) and
  `DownloadOfferReader` reads the title as its page reads it (`GET /api/v2/catalog/items/{id}`; a season with
  `GET /api/v2/catalog/items/{id}/episodes` beside it; a series with its seasons beside it, then each season's episodes,
  one list after another) on the thread pool, shown on the UI thread. A read that failed
  can be tried again; one the dialog closed on is cancelled and shows nothing; one that answers after another server,
  account or profile became the active one counts as failed (`ProfileChangedException`), so Try Again reads for the
  active one. Download from a card never throws at the menu: what fails is logged by its kind. No title page adds download
  entries to its cards: `ICardMenuHost` is left to the collections' grid and the Downloads pages.
- **The Downloads page.** `DownloadsViewModel` and a series' downloads, `DownloadedSeriesViewModel`, follow `Changed`
  between `Attach` and `Detach` through a `DownloadsFollower`, which posts one refresh to the UI thread per burst. Progress
  alone updates the cards of those downloads from `BytesDone(id)` and the space used from `BytesUsed()`, without reading
  every download again through `Items`. Anything else reads `Items` again. The cards are `MediaCard`s made by
  `DownloadCards` (a film's or a series' poster, an episode's still, from the artwork files the record names), each held
  by a `LiveCard` in an observable list: `LiveCard.Sync` brings the list in line by card id, in place, so a card that stays
  keeps its `LiveCard`, its element in the grid and the focus, and only takes its new look (a `MediaCard` compares by
  value, so an unchanged card tells nothing). What a card's click and its ⋮ menu do is `DownloadCardActions`, an
  `ICardMenuSource` the pages hand to their cards (`ICardMenuHost`); each entry acts on the download as it is when it is
  picked (`DownloadManager.Find`). Play on a card (its play disc, a remote's Play, a controller's X: the window's
  `PlayFocused`, through `MediaCardActions`) plays its `PlayContentId`: a whole download's own title, and on a series'
  card its next episode here (`DownloadCards.NextEpisode`). A whole download's card shows how much was watched from its record: `ResumeMs` (where
  a play from this PC left it, or the server's position read back when that is newer; see "Offline progress") over
  `DurationMs`, the title's length, which the manifest gives when it is read (before the first transfer, and again a day
  on) and a play from this PC keeps with each position, for a download kept before the record had it. So it needs no
  server and moves as the store's `Changed` comes with each position a play keeps. `IsWatched` gives the watched mark.
  While a download the page shows comes, the follower reads its speed once a second on the `TimeProvider`'s timer
  (`DownloadsFollower.RateInterval`), as the Apple app's row refreshes, and has the card say it with the time left
  from the bytes still to come, over its two lines and whole in its tip (`DownloadCards`); the timer runs only while
  one comes and the page shows, and a speed that stopped is noticed then though no progress comes. The free space is
  read on the thread pool when the page shows and when a download comes, goes or finishes, through
  `DiskSpaceReads.FreeBytesAsync` as the dialog reads it: a read that fails or takes longer than `DiskSpaceReads.Timeout` (5 s) leaves it unknown, and the top says
  only the space used. The App's `DownloadsPage` and `DownloadedSeriesPage` are cached; they attach in `OnNavigatedTo` and detach in `OnNavigatedFrom`
  and as they unload, and make their view models with `ActivatorUtilities`, since the root provider would keep a
  disposable transient, and the page with it, until exit. So `DownloadManager`, a singleton, never holds a page that left
  (`DownloadsViewModelTests`, `DownloadedSeriesViewModelTests`). The sidebar's entry follows `DownloadsFeature.IsOffered`,
  which the window refreshes with the sidebar's other features on every page change and shows through `IUiDispatcher`,
  since a refresh can end on another thread.
- **Settings → Downloads.** `DownloadSettingsViewModel` saves each switch as it turns (metered connections, Keep watched
  downloads, Notify when downloads finish) and each select as it is chosen (Simultaneous Downloads, which the queue reads
  at every pass and whose change wakes it), Monitoring Defaults (Delete after watching, and the storage limit a new monitor
  starts with, held to the Apple app's stepper: 0 to 1000 GB in fives) as they change, and the storage limit for downloads
  once its slider rests for `SliderRest` (half a second), on the `TimeProvider`, so a drag is one save. The Default
  quality's line is the Apple app's footer for the capability read at `LoadAsync`; Storage's Used is
  `DownloadManager.BytesUsed`, followed between `Attach` and `Detach` (the view's Loaded and Unloaded) through the
  manager's `Changed`, one refresh posted to the UI thread at a time, and Remove All Downloads, after asking, `DeleteAllAsync` over the downloads the question
  counted, in the profile it was asked in. It takes a folder only below a drive's or a share's root and once it
  made the folder and wrote and deleted `.granary-write-check` there, on the thread pool; Open makes the folder first.
  Windows' folder picker (`WindowsFolderPicker`) is a window of its own, so the window is not in front and reads no
  controller while it shows, and it takes none itself; the drives are a select a controller can work instead. They are
  read with `LoadAsync` on the thread pool (`DriveInfo`: ready disks and removable drives with their available free
  space, network drives without asking them anything, since a share that went away keeps `IsReady` waiting), for
  `DiskSpaceReads.Timeout` at most and shown after the qualities, so a slow drive holds nothing back; a list that fails is
  logged by its kind and leaves the select away. A drive's choice takes `<drive>\Granary\Downloads`, or the default folder
  on its own drive, through the same check as Change. Each choice (Change, a drive) is counted, and a check that ends
  after a newer choice changes nothing, so the last choice holds; a drive's choice that fails unexpectedly is logged, said
  as refused, and the select goes back. The
  App's `DownloadsSettingsView` makes it with `ActivatorUtilities` and loads it once through `SettingsViewLoad.RunAsync`,
  which reads the capability for the quality labels.

### Series monitoring

A monitor keeps a series downloaded on this PC (docs/api-contract.md, 14.8), as Silo's Apple app keeps one
(`DownloadManager.swift`, "Series monitoring"); only that app has it. The server registers a monitored series' episodes only
when the client syncs, so `SeriesMonitors` (a singleton the app starts in `App.Launch` and disposes as the window closes)
runs for the active profile; `MonitorBook` holds each profile's monitors as last read or written, for the run only, and the
titles of their series as a download dialog or a download named them.

- **A run.** It reads the capability (`series_monitoring`), sends the stops still to go, reads the whole monitor list (one
  that does not end whole changes nothing), syncs each active monitor page by page under the validator read before its
  first page, and takes what the server registered. A page that got no answer goes again as it was, a second and two
  seconds later; a monitor that changed under its sync (409) is read again and its sync starts over, twice at most; one the
  server no longer has (404, and 404 again when read) leaves the list. A server that cannot be reached, or asks to wait
  (429, 503), ends the run's syncs: the next monitors would meet the same. While the server does not monitor series, a run
  reads the list but syncs nothing, so a monitor that is there can still be stopped. A list that could not be read leaves
  the monitors as last read, which are synced, as the Apple app syncs its stored ones; but that run takes nothing and
  deletes nothing on their word, since another client may have stopped one or changed it.
- **When.** At the start, when another server, account or profile becomes the active one, every `SyncInterval` (4 hours,
  the Apple app's background refresh) while Granary runs, after a monitor is made or changed (that monitor alone), and when
  a new notification comes for the profile on the events connection (`RealtimeEvents.NotificationArrived`, on
  `notification.created`), as a push wakes the Apple app's sync: a new episode's notification is one (`SyncSoon`). While a
  profile's monitors were never read, a run that could not read them is followed by another a minute later (`UnreadRetry`),
  up to `UnreadRuns` (3) in a row, as the queue holds that profile's episodes until then (Storage limits, below).
  Wishes settle into one run `Settle` (2 s) after the first of them, so a stream of them never puts the run off; a wish
  while a run is under way is one more run after it. Signed out there is nothing to run, and the monitors stay on the
  server: they are the profile's.
- **Taking registered episodes.** After the syncs, the registry (14.3) is read whole and each entry of a monitored series
  (its `content_id` a monitor's series, an episode) that the PC neither keeps, by id or by episode, nor is deleting, whose
  status is preparing, ready, downloading or completed, is kept as a download, its title and numbers from its manifest,
  queued (Preparing while the server prepares it) in episode order with the specials last, so the queue brings the first
  first. A manifest that does not come ends the taking for that run; the next run takes the rest. The store's
  `ClearGeneration` is taken first and a sign-out under way takes nothing, as a create does (`AddUnlessClearedAsync`). The
  Apple app takes every entry it does not know; Granary only a monitored series'. Once kept, it downloads as any other:
  the queue's order, metered connections, the drive and pause all hold.
- **Make, change, stop.** `CreateAsync` sends the create once; no answer, a 409 or a 5xx reads the list, which tells whether
  the server made it (`Uncertain` when it does not); a stop of that series' monitor still waiting is then no longer sent,
  as the series is wanted again. When the monitor a create comes to is not what the viewer chose (the server's monitor as it
  was) and the change to it did not go, that monitor deletes no watched episode until a list shows it as the viewer
  asked, they save it, it goes, or its Delete after watching changes since (a newer word on it than the viewer's; any other
  change, as the server pausing it when its storage is revoked, leaves the choice waiting): Delete after watching the viewer
  turned off is not undone by the server's old word. The server answers a series this PC monitors already with that monitor
  as it is, so what differs from the choice goes as a change. `UpdateAsync` changes a monitor under the validator it was read
  with: a 412 or 409 reads it again and answers `Changed`, sending nothing more (the Apple app sends the same change again
  under the new validator; Granary leaves that to the viewer, who sees what changed), a 404 `Removed`. `StopAsync` takes the
  monitor off the list at once and sends its delete under its validator; a 412 or 409 sends it once more under the validator
  read again, as the Apple app does, also for a stop kept from before a restart: the server keeps a monitor per device, so
  only this PC or the server itself (pausing it when the storage is revoked) changes it; one that got no answer, or whose
  monitor changed again before that second try (409 or 412 once more), waits for the next run (that one under the
  validator it read, so each later try costs no refusal), and the list does not bring the monitor back meanwhile. Waiting stops are kept on disk (`MonitorPendingFile`, `monitor-pending.json` in the data folder: each one's
  profile, monitor id and validator), as the Apple app keeps them, so one that never reached the server before Granary
  closed goes after it starts again, and its monitor does not come back meanwhile. The file keeps a create's choices still
  waiting too (each one's profile, monitor id, validator and choice), so a restart does not let the monitor's old Delete
  after watching delete what the viewer chose to keep. It is read before the first run or write, written one save after
  another off the caller's thread and deleted once nothing is left; one that cannot be read now (another program holds it,
  or this user may not look at it, which `File.Exists` answers as no file, so the file is read without asking first)
  is read again with the next run or write, and never written over before; until then no run goes (as one that could not
  read the monitors) and a write fails, so nothing deletes on a monitor's old word, brings back a stopped one or is undone
  by what the file holds.
- **The dialog's Monitor.** `DownloadOptionsViewModel.Monitor.cs` gives a series' dialog (a `SeriesMonitorTarget` from its
  page or its card) the Apple app's One Time | Monitor while the capability has `series_monitoring` with a mode Granary
  offers, or the series has a monitor. It prefills from the series' monitor, else the Monitoring Defaults and the default
  quality; it creates through `SeriesMonitors.CreateAsync` or sends what changed through `UpdateAsync` (an unchanged mode or
  quality is never sent, as the server checks a quality's permission whenever it gets one), and shows a `Changed` monitor as
  the server has it now. A save goes over the monitor the dialog showed (`MonitorEdit.Etag`): one a run read anew while it
  showed, or that came meanwhile, is shown as it is now with the same words, and nothing is sent. Its sentence names the next airing the rule takes from `MonitorSchedule`, which reads the airing
  calendar (30 days, every airing, the viewer's zone) and each monitored series' title and poster, at most every 15
  minutes and only while something is monitored, as the Apple app's `AutoDownloadSchedule`. Those reads are bound to the
  account and profile the refresh began for (`CalendarApi.GetAsAccountProfileAsync`,
  `CatalogApi.GetItemAsAccountProfileAsync`), so a switch before they go out sends nothing and keeps no other profile's
  airings or titles for this one; nothing counts as failed, and the next refresh asks again.
- **The Monitored cards.** The Downloads page lists the active profile's monitors (`SeriesMonitors.Monitors`) as cards
  (`MonitorCards`), running ones first: the rule (`MonitorRules.Summary`) and the status the Apple app computes
  (`MonitorRules.StatusOf`: paused; a storage limit holding an episode, the one that holds the first held episode, its
  monitor's or Granary's, as the queue says (`DownloadHold`); one under way; one waiting; the next airing the rule
  takes that this PC does not have; up to date once the calendar was read), from the page's downloads and
  `MonitorSchedule`, which the page asks to read as it shows and whenever the monitors change while it shows (a run at the
  start fills them a moment later; the calendar itself is read only when due); the monitors' and the schedule's `Changed`
  refresh it through the page's follower. A card's click and Options open `DownloadActions.OfferReadAsync` for the series, on Monitor.
- **Delete after watching.** A monitor's `delete_watched` is the client's to carry out, as the Apple app does it
  (`retentionDeletions`): at the end of each run, once the server heard what was watched on this PC and its progress was
  read back (`OfflineProgressSync.FlushAsync`), the whole episodes of such a series that the profile watched for sure
  (`DownloadRecord.IsWatched`: the server says so, or a play here went to the end) are deleted as Delete deletes one
  (`DownloadManager.DeleteWatchedAsync`: looked at right before each, not one that plays now, and the server hears it). The
  server's sync, for its part, registers no episode the profile finished and none this PC deleted while the monitor was
  there, so a deleted episode does not come back. A monitor that changed under its sync (409) and could not be read
  again, or kept changing past the restarts, deletes nothing that run: what changed may be Delete after watching itself.
  As what goes is a series' episodes, a series is deleted from only when every monitor of it the book holds deletes watched
  ones and none of them is one the run could not be sure of.
  Nothing else deletes for a monitor.
- **Storage limits.** A monitor's `max_storage_bytes` is the client's to keep (the server only roughly holds registration
  back), as the Apple app keeps it (`exceedsStorageCap`), and Settings → Downloads has Granary's own limit for every
  download on this PC (`IDownloadPreferences.StorageLimitGb`, in GiB, none by default). The queue starts no episode of a
  monitored series (paused or not) whose size, or its bytes so far when more, would take its series' downloads past the
  monitor's limit, or all downloads past Granary's (`DownloadQueue.HoldOf`, `DownloadHold`): whole files count their size,
  a transfer under way the size it comes to, the rest the bytes they have, and missing files nothing. It starts once
  there is room, as a delete, a raised limit (the book's `Changed` and the settings' wake the queue) or another monitor
  makes; a transfer under way is never stopped for a limit, and nothing is deleted for one. Until a run read a profile's
  monitor list whole, or gave up on it (`MonitorBook.IsKnown`: the server offers no downloads, or did not answer
  `SeriesMonitors.UnreadRuns` (3) runs in a row, `UnreadRetry` (1 minute) apart), whether a limit holds its episodes is not
  known, which is not "not monitored": the queue holds them (`DownloadHold.PolicyUnknown`, shown as Queued), as at Granary's
  start, when the queue runs before monitoring's first run; the book becoming known wakes the queue. A create or a stop
  alone does not make it known, as the profile's other monitors are not known from one. What the downloads take is counted
  once for each pass and each list a page reads (`LimitTally`), and a pass adds each transfer it starts at the size it comes
  to, so the episodes it weighs after it count that one and a limit is not passed by several starting together. A held
  download whose retry falls due gives the loop no time to look again (`NextWake`): only what lifts the hold wakes it. Its card says "Series storage
  limit reached" (the Apple app's words) or "Storage limit for downloads reached", also one that was coming when Granary
  stopped, which then does not count as coming. Other downloads are never held: the
  download dialog does not start what would take the downloads past Granary's limit (`DownloadManager.BytesTaken` as the
  dialog opens and again as Download is pressed, and what the choice needs), and says so.
- **One at a time.** A run, a create, a change and a stop wait for each other (`_one`), so a list never misses a write that
  landed while it was read, which the Apple app keeps a ledger of; a save made during a long run waits for it, and the
  dialog's Cancel ends that wait (nothing is sent) but never a write that began. The book counts a monitor as changed when
  its id or validator did, which changes with every change to it. Everything
  runs on the thread pool, bound to the profile it began for: once another server, account or profile is the active one, it
  applies nothing more. For a sign-in between that look and the send, the run's list, syncs and reads again are bound to
  the account as well as the profile (`SiloRequestOptions.Account`; profile ids need not differ between accounts): the
  authentication handler sends none for another account (`ProfileChangedException`), and the run ends as when the server
  cannot be reached. A create, a change and a stop, and a stop's read of the monitor after a conflict, are bound the same
  way. The log names no series, title or profile.

### Downloads in the shell

`DownloadActivity` (a singleton the app starts in `App.Launch` and disposes as the window closes) follows the active
profile's downloads for the whole run, outside their page: `DownloadManager.Changed` and the session's `Changed`, on any
thread, are shown on the UI thread through `IUiDispatcher`, one refresh per burst, which reads `Items` and makes a
`DownloadTally` of them. A burst of transfers that only went further (`DownloadProgressedEventArgs`) reads just their bytes
(`BytesDone(id)`) into the downloads as last read, as the Downloads page does.

- **The sidebar's count.** `PendingCount` counts the downloads coming or waiting (`DownloadTally.IsPending`): preparing,
  queued or downloading, not paused by the viewer, their folder there and still on the server. One that waits for a
  connection that is not metered counts, since it comes by itself. The window binds it to the Downloads entry's
  `InfoBadge`, as Notifications' unread count, and its name for a screen reader (`EntryName`: "Downloads, 3 downloads in
  progress", the Apple app's words).
- **The pulse.** `IsTransferring` while one download comes now (`DownloadText.IsComing`: downloading, nothing pausing or
  holding it, a metered connection Settings → Downloads does not allow included: a download Granary stopped in the middle
  stays Downloading until it comes again, and says "Paused · metered connection" meanwhile). The window shows a 6 px dot in the accent before the count and has it breathe on the compositor
  (`MainWindow.Downloads.cs`, as `ServerActivityButton`'s count breathes): no timer, nothing on the UI thread. With
  Windows' animation effects off (`UISettings.AnimationsEnabled`, followed through `AnimationsEnabledChanged`) the dot
  stands still. The window lives as long as the app and lets go of Windows' settings as it closes.
- **The taskbar button.** `Progress` (`DownloadProgress`) is the downloads to come (preparing, queued or downloading, their
  folder there and still on the server, paused or not) as one bar: none without any; `Normal` while any is not paused by
  the viewer and does not wait for an unmetered connection, over those alone, so a paused download does not hold the bar
  back; `Paused` once every one is, over all of them. Done and total are their bytes so far (within each file) and their
  sizes; a size not known yet (a preparing copy) counts in neither. `WindowsTaskbarProgress` (App, started in
  `App.Launch`) sends it to the main window's taskbar button through `ITaskbarList3` (`Interop/TaskbarList.cs`:
  `SetProgressValue` in thousandths, then `SetProgressState` `TBPF_NORMAL` or `TBPF_PAUSED`; `TBPF_NOPROGRESS` for none),
  only when it changes by a thousandth or its state does, and only once Explorer made the taskbar button
  (`WindowMessageHook.HasTaskbarButton`); a new taskbar button (Explorer restarted) gets it again, with a COM object made
  again. While the player has its buttons in the preview (`WindowsTaskbarToolbar.IsInUse`, from `Show` until `Hide`), the
  downloads leave the taskbar button alone and show no bar; it comes back as the player is left. A send that fails drops
  the COM object, is logged once by its kind until one gets through, and the next change tries again. Explorer's side has
  no unit tests; `DownloadTallyTests` and `DownloadActivityTests` hold what the bar shows.
- **What finished or failed.** Each full refresh hands the downloads to `DownloadAnnouncements.Look` with the scope, read
  after them (a profile switched to in between then reads as a new scope). A download is news when it turned Completed or
  Failed since the look before; the first look, another scope's first look, and a download that shows up done (its
  folder came back) are not, nor one whose files were missing at the look before: a folder that was away as Granary
  started gives a queued row of what the index knew, and the state its record brings back with the folder is old. A film is said at once; an episode waits while another episode of its series is still to
  come (`IsPending`), so a season or a series that finishes together is one `DownloadAnnouncement`, its failures counted
  in it, and an episode paused or deleted does not hold the others back. What is said is looked at as it is then: an
  episode that finished while the others came is said ready, and played, only while it can still play (not once its drive
  went away or its file was deleted), and one that failed only while it still stands failed (not once Retry queued it
  again), each by its title, numbers and reason as they are then; with none left, nothing is said. The words are the Apple app's
  (`DownloadNotifications.swift`): "Example Movie is ready to watch offline", an episode "Example Series (S2E8)", "… didn't
  download: Not enough storage on this PC" with its reasons (storage, an incomplete file, no longer on the server), and
  none when Granary knows no reason; the Apple app says each episode alone, so a group's are Granary's after them ("8
  episodes of Example Series are ready to watch offline", "…; 1 didn't download", "2 episodes of Example Series didn't
  download"). `PlayDownloadId` is the first episode that finished by season and number, the specials last.
  `DownloadActivity.Announced` raises each on the UI thread.
- **Where it is said.** `DownloadNotices` (a singleton, made with the window) shows an announcement in the window while
  Granary is in front (`IAppNotifications.IsAppInFront`), unless Settings → Downloads turned them off
  (`IDownloadPreferences.NotifyWhenFinished`, on by default and for a `download-settings.json` from before it, saved as
  `notify_when_finished`; off, nothing is said either way), `NoticeText` for `NoticeShowsFor` (5 s, a newer one taking the
  place with its own time, on the `TimeProvider`), bound to a `PlaybackNoticeView` at the top of the window over the pages
  and the player, amber for a failure. Behind another window or minimized it goes to `IAppNotifications.TryShow`; when that
  answers false (no registration, notifications off in Windows' settings, a failure), it shows in the window all the same.
  `Act` is a click on a notification: Play plays the download from this PC (`PlayRequest.Resume` of its title, which the
  player plays locally) while the active profile has it whole; anything else, or a download no longer here, opens the
  Downloads page; nothing without a signed-in profile. Core's `NoAppNotifications` (in front, takes none) keeps every
  message in the window until the app registers its own.
- **Windows' notifications** (`WindowsAppNotifications`, App; `Microsoft.Windows.AppNotifications` of the Windows App SDK's
  Foundation part, which Granary ships already). The app is unpackaged, so it has no manifest entry for notification
  activation: `Register` runs at every start in `App.Launch`, once the window is made and before anything reads how Granary
  was started. It is skipped when `AppNotificationManager.IsSupported()` is false (Granary run as an administrator). It adds
  the `NotificationInvoked` handler first, which has a click while Granary runs come to this process, then
  `AppNotificationManager.Default.Register()`. For an unpackaged process that writes, per user under HKCU, the
  notification id (the process's AppUserModelID, which `VelopackApp.Run` sets to `velopack.GranaryApp`, the Start menu
  shortcut's, for the installed and the portable copy alike; a build Velopack did not lay out, such as a developer's, gets
  a GUID kept for its exe's path), its display name and icon (from that shortcut, else "Granary" and the exe's icon) and a
  COM activator whose `LocalServer32` is the exe with `----AppNotificationActivated:`. Velopack keeps the exe at the same
  path (`current\Granary.exe`) across updates; an installed and a portable copy share the id, and the one started last is
  the one a click starts. A click while Granary is closed starts the exe that way: after `Register`, `AppInstance.GetActivatedEventArgs()`
  is an `AppNotification` activation with the click's arguments, which go to `Act` at once. `Act` holds a click until
  `App.StartShell` calls `ShellStarted`, once the shell has started and routed (to Home, the offline Downloads page or
  sign-in, where it does nothing); of several held, the last is followed. A click while Granary runs comes on a COM thread
  and is posted to the UI thread, which restores a minimized window, brings it to the front and runs `Act`; one that comes
  while Granary still restores its sign-in waits for the shell the same way. `TryShow` builds the notification with `AppNotificationBuilder` (the text, Play with the
  download's id when something finished, Open Downloads; the body opens Downloads too) and shows it only while
  `AppNotificationManager.Setting` is `Enabled`; a notification Windows took has an id. As the window closes, `Unregister`
  lets go of the activator, so a later click starts Granary again. Uninstalling runs Velopack's
  `OnBeforeUninstallFastCallback`, which calls `UnregisterAll` (the registry entries and the cached icon). There is no
  single-instance handling: a click goes to the running Granary through the activator it serves. Windows' side has no
  unit tests (`DownloadAnnouncementsTests`, `DownloadNoticesTests` hold what is said, where, and what a click does).

### Signing out

`DownloadSignOut` takes a server's downloads along when the viewer signs out of it or removes it, as Silo's Apple app does.
The view models of the sign-out paths take it (optional, so they work without it).

- **Asking.** The profile menu's Sign out, Settings → Servers' Sign out and Change password's Sign out
  (`DownloadSignOut.SignOutAsync`) ask first when the account has downloads on this PC: "Sign out of NAS?" and "2
  downloads (3.0 GB) on this PC are deleted with it." (`Note`). Without any they sign out at once. Settings → Devices'
  Sign out this device asks already; its question adds the same line. The count covers every profile of the account on
  that server, and the size is what their folders take on the disk. `SummarizeAsync` reads both on the thread pool within
  `SummaryBudget` (5 s of the `TimeProvider`, as the pages wait for the free space), so a share that does not answer never
  keeps the question from coming: a size that does not come in time is left out ("2 downloads on this PC are deleted with
  it."), and so is the count when the downloads themselves cannot be read in time ("Its downloads on this PC are deleted
  with it."). Removing a server takes every account's downloads there (`ClearAsync(server, null)`); the app asks before it
  removes one. With the question, the deletes and the index, a confirmed sign-out can take up to `SummaryBudget` +
  `DeleteBudget` + `StoreBudget` (about 20 s) when a drive and the server do not answer, so the profile menu shows it as
  under way while `SidebarViewModel.SignOutCommand` runs (`IsRunning`; the command does not run twice at once) and shows
  `SignOutError` once it failed.
- **The account.** On the active server it is the session's; on another, the one its saved sign-in names
  (`AccountOfAsync`). A sign-out reads it once, so the downloads it asked about are the ones that go. When none is known
  (a sign-in whose account the server did not name), the sign-out takes no downloads along and asks nothing about them:
  a session without an account keeps none, so those on that server are other accounts', as one whose sign-in expired.
  Settings → Devices' question then ends with "Downloads on this PC are kept." while the server has any here
  (`SignOutNoteAsync`). Only removing a server takes every account's downloads there.
- **Order.** First the account's downloads are marked cleared (`MarkCleared`): a create that answers from then on keeps
  nothing, and the queue starts nothing more for them (see "The queue" and "Starting and deleting"). `ClearAsync` answers
  the clear, and each sign-out path disposes it once its sign-out was tried, which ends the clear (`EndClear`); removing a
  server ends it once the server is gone. A sign-out that fails leaves the account signed in with its downloads gone, and
  its new downloads run. Then every matching
  download of every profile goes from this PC, whatever the server answers later: its row, index entry and deletes still
  to send at once (`RemoveWhereAsync`), and the queue stops its transfer, so no byte is written that is deleted a moment
  later and no transfer asks the server for an entry it is deleting. The server hears next, while the session can still
  send: `DELETE` for each of the active profile's entries on that server and account (its downloads and the deletes still
  to send, as listed before they went), bound to that profile, one at a time, for at most `DeleteBudget` (10 s of the
  `TimeProvider`). The queue has none of those deletes left to send a second time. An entry the server refuses for itself
  (403, 404, …) does not stop the others; no answer, a sign-in the server no longer takes (401), a busy server (429), a
  profile switch or the end of the budget stops them all, since the next ones would fare no better. Then the sign-out, once the index
  without them is written, and with it what went out of the positions still to send and the kept playback settings (see
  "What was removed is noted"), or after `StoreBudget` (5 s) at most: those writes were started before the server was
  told, run beside each other and share the one budget. An index that is not
  written in time (a disk or a write before it that does not answer) is
  logged and written once it can be, and the sign-out goes on. If Granary closes before that write gets through, the index
  on disk still names the downloads, and they are back at the next start: clears hold only for the run. This is accepted;
  the next sign-out of that account takes them along. The folders go after the index, beside the sign-out
  (`DownloadStore.FolderWork`), so a share that does not answer holds nothing up; a folder that cannot go yet is tried again
  as any removed download's. What the sign-out does not wait for, the removal after a failure on the way and the folders'
  work, logs its own failure. Downloads that cannot even be read within `StoreBudget` go once they are read; the server hears
  nothing of them. The removal takes only downloads added before its clear (`RemoveWhereAsync` takes the clear's
  generation, and each row the `ClearGeneration` it was added at; rows read from the disk count as older than any clear),
  so a download the same account started after signing in again, while the drive was still being read, stays.
- **What was removed is noted.** A file that keeps entries for each server and account is never written before it was
  read, and a write can fail; a Granary that closed before the file could be written would find a signed-out account's
  entries in it again. So a removal is first noted beside the file (`RemovalNote`): `<file>.removed`, as
  `{ "version": 1, "removals": [ { "id": …, "server_entry_id": …, "account_id": … } ] }`, without `account_id` for a
  server's removal. It names the server's entry and the account, never a title, a position or a time. The note is
  written in the file's own chain of writes, before the file is touched. The sign-out waits for that write
  (`WaitForNotesAsync`: each file's `LatestSave`, read right after its `Remove`, is the write with the removal or one
  behind it in the same chain), beside the index and within the same `StoreBudget`, so a Granary that closes right after
  the sign-out finds the note, or the file without the entries, at its next start. Writes that do not come in time are
  logged, without whose or where, and the sign-out goes on. Downloads that could not be read leave no index to wait
  for; the notes are waited for all the same, so that sign-out takes up to two `StoreBudget`s. Every start reads the note before the file and leaves
  out what it names, before anything of the file is shown, sent or used; the file is then written without them, and the
  note is deleted. Each removal has an id of its own, and a file written without a removal names its id
  (`after_removals`): a note that could not be deleted takes nothing out of a file that names it, so what the same
  account records after it signed in again stays. No clock is compared, so one that was set back changes nothing. A
  removal while a note is there is written into the same note. A note that cannot be read now (something has it open)
  may name anyone: the file counts as unread until it can be, so nothing of it is used and it is not written. A note that
  no longer says whose entries were to go takes everything the file holds, since losing what was kept is the lesser harm
  than keeping what a sign-out was to take; a file written after it names it by its content, so the same damaged note
  does so once. A removal while such a note is still there writes it into the note too, as a removal without
  `server_entry_id` under the id the file names (`damaged-…`), and it is read back under that id: it still takes nothing
  that was recorded since. Any other removal without `server_entry_id` is not Granary's, and its note counts as damaged.
  A note of a newer `version` than this build writes is taken the same way, on purpose: a later Granary may
  mean more by it than this one reads out of it, so its removals are not taken for this version's. One that names no
  version is read as version 1; there is no earlier form. A note that cannot be written is logged, with the kind of failure only: the removal then holds for this
  run, and the entries are back at the next start unless the note or the file could be written before Granary closed.
  Nothing else may change such a file before that, least of all after a sign-out, so a write that ended with the removal
  in no note and the file not written (it could not be read, or its write failed) is tried again by itself
  (`RemovalNote.NotWritten`): after 5 s, then twice as long each time up to 5 minutes, for as long as Granary runs,
  until the note or the file is on the disk. The failure is logged once, not at every try. The queue of
  positions still to send keeps such a note (`offline-progress.json.removed`; see "Offline progress"), and so do the
  playback settings kept for a play without the server (`playback-settings.json.removed`; see "Playing a download").
  Two cases stay unprotected. When the note cannot be written, or not within the sign-out's budget, and Granary closes
  before a later try gets the note or the file through, the account's entries are back at the next start; the sign-out
  does not tell the viewer so, only the log does. And a note that can never
  be read keeps its file from being loaded or written for that run: nothing the file holds is shown, sent or used, and
  what is recorded or kept meanwhile holds for the run only.
- **Other profiles' entries stay on the server.** A delete goes only as the profile its entry belongs to, and only the
  active profile can be sent as. So the entries of the account's other profiles, and all of a server that is not the
  active one, stay in the server's registry; only their files go.
- **An expired sign-in.** When the server no longer takes the session, the authentication handler signs out by itself,
  without the viewer's command. Nothing comes here and the downloads stay, as the Android app keeps them: they show again
  when that account signs in there, and its next sign-out or the server's removal takes them along.

### Playing a download

A title whose download is whole on this PC plays from it, with the server or without: local first, as Silo's Android app
plays (`PlayerViewModel.tryLocalPlayback`), where the Apple app asks "Downloaded on This Device" or "Stream from Server"
while the server answers.

- **Which titles.** `PlayerViewModel.PlayAsync` asks `DownloadPlaybacks.TryCreateAsync` before it makes a server
  playback. It answers a `LocalPlayback` for a title of the active profile (`DownloadScope.Of`) whose record is completed
  with a media file, whose folder is there, and whose manifest and media file can be read. Everything else streams, as
  before: a title without such a download; a download whose media file or manifest is gone or unreadable (Android streams
  those without a word; the log says which); a Watch Party, whose room plays one file for everyone; and a version the
  viewer picked themselves on the title page (`PrePlayChoice.IsVersionPicked`) that is not the downloaded one (the
  record's `MediaFileId`, else the manifest's `media_file_id`). Android plays the download there too; Granary lets the
  pick win, so the Version picker stays the way to stream another file of a downloaded title. Picked tracks alone stay
  with the download. A download the server no longer has (`IsNoLongerAvailable`) still plays.
- **Reading the folder.** The store's rows answer in memory, so a title without a download costs no wait and no thread
  hop. A download's folder is read on the thread pool (its file names and `manifest.json`, a `LocalMedia`) within
  `DownloadPlaybacks.ReadBudget` (3 s of the `TimeProvider`): a share that does not answer lets the title stream. The
  read it gave up on runs on until the drive answers or fails, and a folder has one read at a time: Play or Retry
  pressed again meanwhile waits for that same read, so a dead share holds one thread, not one for each press. A title
  started before the downloads were first read waits for that read, within the same budget. `PlayerViewModel` counts its
  starts, so one that waited for a folder goes on only while it is still the latest and the viewer has not left; until
  its playback is there, the engine's state is not taken for the new title's (`PlaysDirectly`), since the engine may
  still report the title before. The read opens the media file too: a folder that lists a file does not say it can be
  opened, and one this account may not read, or that something holds for itself, streams. After the read the download
  is looked up once more for the profile that is active then: a profile switched to during the read gets no playback
  of the other profile's download, which would record that profile's progress. A read of other bytes than the download
  names by then (the server's new bytes fetched meanwhile: another revision, or a file of another name; the read may be
  an earlier start's) never pairs its manifest and files with the new record: the title streams, and the next play reads
  the folder again. Nor does a manifest of another revision than its record (an earlier build's day-old refresh could
  leave one beside the media): its length and tracks describe other bytes, and the title streams.
- **No server session.** `LocalPlayback` implements `IServerPlayback`, so the player page and everything that follows
  the player work as for a stream: the seek bar, chapters and skip pills, the next episode, the sleep timer, the kept
  volume, full screen kept for the next title, Windows' media controls, the taskbar's buttons and the Discord status. It
  loads the media file straight into the engine (`MediaSource.Local`, no proxy route, no headers) and opens no playback
  session, online or not, as both apps: the server's Activity page does not list it, and there is no quality, no other
  version, no subtitle sync, no Add Subtitles, no AI subtitles and no marker editing (`PlayingFileId` is null).
  `SessionId` is null. Seek-bar previews come from the set kept with the download, else from the server while it
  answers (see "Seek-bar previews"); pictures taken from the file itself, as the Apple app does, are not done: decoding
  stills costs CPU while the title plays (#169).
- **What comes from where.** The title's two lines, its length, its audio tracks, chapters and marked parts come from
  the manifest (`PlaybackStarter.EpisodeTitles` and `PlaybackMediaInfo.OfEpisode`/`OfTitle`, shared with a stream's; the
  first intro and every recap, credits and preview part, as `PlaybackMarker.Of` takes a stream's). Each chapter carries
  its picture's blur from the manifest (`thumbnail_thumbhash`; an older manifest without it shows the placeholder). Once
  the watch detail came (see "What the server adds"), its version whose `file_id` is the manifest's `media_file_id`
  (the file the download was made from, also for a copy the server converted, whose timeline is the same) lends a chapter
  its picture, `thumbnail_url`, where the two lists agree: the same index, and starts within a second of each other.
  After a rescan they can differ, and a chapter that does not match keeps only its blur. The picture for
  Windows' media controls is the poster or still kept in the folder, a `file:` address the app reads from the disk
  (`WindowsMediaControls`), as the Apple app shows its `posterFileURL`. The Discord status words the title from the same
  `PlaybackMediaInfo`; its poster and page come from TMDB through the server, so without a connection it shows without
  them.
- **What the server adds.** With a server signed in, the start reads the profile's playback settings
  (`PlaybackPreferencesReader`) and the title's watch detail side by side, within `LocalPlayback.PreferencesBudget`
  (3 s); what does not come in time is done without. Android reads the watch detail for a local play the same way. From
  the watch detail come the profile's subtitle preference, the tracks the title page's picks name, and where the profile
  left the title. Since the subtitle preference is kept in the download and the resume point is where it starts, the
  watch detail is read as the download's account and profile only (`WatchApi.GetWatchAsAccountProfileAsync`, bound as the
  settings saves are): once another profile, or another account whose profile has the same id, acts on the server, the
  read is refused unsent and the download starts with what this PC knows. The settings' read is the active profile's, as
  a stream's, and `DownloadPlaybacks` makes the playback only for the active scope; so when the download's own server,
  account and profile are no longer the active ones as it starts (another became active between the two), nothing is
  asked, since another server's ids may be the same too, and settings that answered for another profile that became
  active during the read are not taken: the download plays with the defaults.
- **Seek-bar previews.** The set kept in the folder (see "Assets") is read with the manifest, on the thread pool
  (`KeptPreviews.Read`, carried on `LocalMedia`). It is used when it is of the record's revision and the manifest's
  `media_file_id`, its layout can be drawn and every sheet is there; a set that does not fit or does not read is left
  aside and the title plays. A kept set shows from the start, online or not, and the server is not asked: it is the same
  pictures of the same file, without a read, an expiry or a swap mid-play. Its sheets are files
  (`PlayerTrickplay.SheetFiles`), which the seek bar reads on the thread pool as a download's artwork, never as
  addresses. Without a kept set, the server's are read as follows.
- **Seek-bar previews while the server answers.** When the watch detail came and its version whose `file_id` is the
  manifest's `media_file_id` has `trickplay_available`, `LocalPlayback` reads that file's previews (11.4) through
  `TrickplayReads`, as a stream does: again 5 minutes before their sheets expire, a minute after a transient failure,
  none after a 404. The file is the one the download was made from, also for a copy the server converted: the server
  cuts nothing when it prepares a download, so the timelines match. The reads are the download's account and profile's
  (`WatchApi.GetTrickplayAsAccountProfileAsync`), as the watch detail's: once another profile acts on the server, the
  next read is refused unsent and the reads end quietly, keeping the previews already read until the play ends. The stop
  (or a dispose) ends the reads and their timer. Without the server and without a kept set there is no watch detail, so
  nothing is asked and the seek bar's bubble shows the time only. Silo's apps show no server previews for a download: Android none, and the Apple
  app only stills it takes from the file (`PlayerViewModel.loadServerTrickplay` needs `trickplayAvailable`, which its
  offline `FileVersion` never sets).
- **Without the server.** The profile's own settings still hold, as this PC last read them. Every answer
  `PlaybackPreferencesReader` gets, for a stream or a download, is kept by `KeptPlaybackSettings` in
  `playback-settings.json` in the data folder, for the server's entry, the account and the profile, one batch of keys
  at a time and whole, as the server sent it; an answer that came after another profile became the active one is not
  kept. A download's start reads with `ReadOrKeptAsync`: a batch the server could not be asked for (no connection, no
  answer within the budget, a `5xx`) is the kept one, so the subtitle look, the subtitle and audio delays, the speed,
  the skips, the marker settings and the sleep timer's duration are the profile's; a batch the server refuses (`422`,
  a key it does not know) is its answer, and a profile whose settings were never read here gets the defaults. A
  stream's read never takes a kept batch. The file is never written before it was read: one that cannot be read
  now is read again before each write, so one profile's start does not write the other profiles' settings away, and
  before each look a start takes at it (`Find`), since a play without the server keeps nothing and so writes nothing. The
  title's subtitle preference is the title's own, since the server resolves
  it from the profile's preference and what the profile chose for the series: each start with the server keeps it in
  the download's record (`DownloadRecord.SubtitlePreference`), and a start without the server uses that. A sign-out
  that takes the downloads, and a server's removal, forget the kept settings of those accounts. That is noted in
  `playback-settings.json.removed` before the file is written ("Signing out", "What was removed is noted"), so they stay
  forgotten after the next start also when the file could not be read through the sign-out, or its write did not get
  through; settings the server answers for the same account after it signed in again are kept. The account is still
  signed in then, while the server hears the deletes, and a settings read that answers in that time would keep them
  anew: `Keep` keeps nothing for an account whose clear is under way (`DownloadStore.IsClearPending`, from `MarkCleared`
  to `EndClear`; see "Signing out"). After a sign-out that failed the clear has ended, and the account's next read is
  kept as ever.
- **Where it starts.** Start over starts at 0. A phone's explicit position inside the file wins over a saved
  position, as in both mobile apps. As for a stream, the player checks the sign-in before and after the reads and
  honours an explicit position without rewinding, even in the last five seconds. A resume uses the server's point when
  the watch detail came, else this PC's own (`DownloadRecord.ResumeMs`). This PC's own also holds while it has a position
  of the title the server has not answered for (`OfflineProgressQueue.HasUnsent`): that one is the newer, whatever the
  server still says. If the position was sent during the read, the player asks once more within the same three seconds,
  following Android's `tryLocalPlayback`. Without a fresh answer it uses the local position. A saved point within 5 s
  of the end starts over (the Apple app's `resolvedResumePosition`). This PC's Rewind on resume applies as for a stream
  (`ResumeRewind`, except on a change of episode), though neither mobile app rewinds a local play.
- **Audio.** The file holds every track. It starts with the title page's pick where that names a track of this file (the
  same ordinal for the same file, else the first track of that language, for a copy the server prepared with fewer
  tracks), else with the manifest's `selected_audio_track_index`. A pick in the player switches in the file
  (`SetAudioStream`); it is not saved for the series.
- **Subtitles.** The files kept beside the media are listed from the manifest (`local:sidecar:<n>`;
  `DownloadAssets.SubtitleFile` names each from its reference, and one that never arrived is left out, as in both apps).
  With the first frame the tracks the file carries itself join them (`local:stream:<id>`, from
  `IPlaybackEngine.ReadSubtitleTracks`, mpv's `track-list`), since no manifest lists those. A file beside the media is
  read into the player when it is picked (`AddSubtitleAsync`), once; a track of the file shows at once. The subtitle the
  title starts with is the one a stream would start with: the title page's pick (Off included), found among the tracks
  here by its language and its forced and hearing-impaired marks; else `SubtitleAutoSelection.Resolve` over the tracks
  here with the watch detail's preference. Without the watch detail the preference is the one the title had when the
  server last said (Without the server), and for a download never played with the server, the server's default, which
  shows none. A pick in the player is not saved for the series (Android saves none either; the Apple app queues them).
- **Settings changed while it plays.** The speed, the subtitle delay, auto-play and the sleep timer's duration hold in
  the player at once and are saved to the server under a stream's keys, as the download's account and profile only
  (`SetValueAsAccountProfileAsync`, bound as the progress is: see "Offline progress", Sending), when the download's own
  server was the active one as the title started. A save waits behind the one before it, each for up to 10 s, so another account can be
  signed in on that server by the time one goes out, and its profile may carry the same id: such a save is refused
  unsent. A save that does not arrive is logged and the change holds for that title. The stop sends what was just changed
  and waits for the saves within `StopSendBudget` (3 s), beside the last position's send and never ahead of it: one after
  another behind a server that takes them and does not answer, they would hold the stop 10 s each. Past the budget they go
  on by themselves. The audio delay is the device's shared `AudioDelay`, read with the settings and
  followed while the title plays, as a stream follows it.
- **The next episode.** `DownloadUpNext` is the player's `IUpNextSource`, over the server's `UpNextSource`. The server's
  answer comes first, so a series goes on in its order; the episode it names starts through `PlayAsync` as any title, so
  it plays from this PC when it is downloaded too and streams when it is not. When the server cannot be asked
  (`UpNextSource.FindNextAsync` says whether it answered), or does not answer within `DownloadUpNext.ServerBudget` (5 s
  of the `TimeProvider`), the active profile's finished downloads of the series answer: the next by season and episode
  after the playing one (the specials only from a special; after the last special the first season, as the server's
  lists are read), with its title and no still; an episode that is not on this PC is passed over. A server that answers
  "none" is taken at its word: the series ends there for this profile, also when a later episode is still on this PC,
  as one the profile may no longer see (a maturity limit, a library taken away) or the server dropped; that download
  still plays from its card on the Downloads page. A server that only takes
  longer than the budget is still waited for when no download follows, so a slow server names the next episode of a title
  that streams as before. The previous episode is the one
  before on this PC in the same season, as the web's button stays in the season. Neither app looks for a next episode on
  the device; Android plays a next episode from its download when the server named it. On Deck stays the server's.
- **A file that will not play.** The player says "This download can't be played. Try again, or delete it and download
  it again." with Retry, which tries the file again. Nothing streams in its place, as in both apps (Android: "Playback failed. Please try
  again."; Apple: its error wall with Retry). A file that ends more than 30 s before its length is such a file, not the
  title's end: it is not marked watched and nothing plays next, as the Apple app says "The downloaded video file ends
  early." The length is the longer of the player's own reading of the file and the manifest's: the file's alone would
  let a shorter file put in the download's place, which plays through by its own word, pass for the title. Where the
  viewer got to is kept either way, also past nine tenths, where a title left by choice would start over: Retry and the
  next play go on from where the file broke off.
- **The log.** mpv names the file it plays and each file it cannot open. `MpvLogClassifier.Redact` keeps a local file's
  name and drops its folder, which lies under the Windows user's own folder and names them; a path that ends in no name
  of a file mpv reads (media, subtitles, fonts, its configuration and scripts, by their extensions) is taken for a
  folder and goes whole, since a folder's name can hold a dot too ("elena.moreau"). An extension counts only where the
  name surely ends: the line's end, a colon, a closing quote or a last full stop, which no Windows name holds or ends in.
  A folder's name can go on after a space, a comma or a bracket ("jane.log backup"), and mpv's lines (info and above, as
  of the pinned build) put none of these right after a file they name last, so such a path goes whole, as does
  "elena.js.backup". mpv's "Failed to open … (not a file)." names a folder that way.
- **Diagnosis of a player that stops following.** A tester saw the player's time stand and its buttons do nothing while
  the picture played on and Space still paused it, after a download played right after a streamed episode. It could not
  be reproduced, so the log now says more: at each press on the player and each pause, `PlayerViewModel.CheckFollowsEngine`
  holds the time it shows against the engine's `Current` (in every pause path, before the engine pauses), and when they
  stand more than 3 s apart while the engine plays it logs what it holds (phase, can seek, the playback's kind and
  phase, the engine's load and the snapshot numbers), at every such moment, and once that the time follows again. Not
  while the player prepares a title or waits for a seek of its own: then they are apart by design. No timer runs for it:
  nothing ticks while a title plays. `PlayerPage` logs each press: what it landed on, the elements at that point from the
  top, and how the bottom bar stands; a press the hidden cursor's shield took says what lies under the pointer. Kinds and
  names of elements only, nothing of the title.

### Offline progress

A play from this PC has no server session to report through, so its progress takes the path the server has for offline
clients (docs/api-contract.md, 14.7), as Silo's Apple app does; the Android app keeps a download's progress on the
device.

- **Recording.** `LocalPlayback` records where the viewer is every `ProgressInterval` (10 s) once the first frame showed,
  at the stop, at the title's end and when the file breaks off, but only when the position moved by a second or more
  since the last record: a title left paused does not grow newer by itself and so cannot beat a position made on another
  device meanwhile. One record is made though the position stands: a file that breaks off where its position was just
  recorded as one left past nine tenths or in its end credits (Watched), since that record would have Retry start over. Nothing is recorded
  before the first frame; after it, 0 is a position too, as the Apple app records it: a viewer who goes back to the start
  and leaves there is left at 0, and the server takes a 0 (only a position above 0 and under its
  `playback.min_resume_threshold` is passed over, `userstore.ResolveProgressState`). A title's times never go backwards: a position is
  stamped in a later whole second than the one it replaces in the queue, than the last one this play recorded, and
  than the download's `ResumeAt`, which is what this PC last recorded or read from the server. What the viewer watches
  now is later than all of those, whatever the clock reads, so a clock that was set back, or runs behind, does not get
  the newest position passed over by the server as an old one. A whole second, because a server on SQLite keeps no more
  of a time (`userdb/progress.go`): it cuts a stamp to its second, passes over a position of the second it already has,
  and still answers success, after which the entry would leave the queue unheard. A stamp that has to be moved on is
  the start of the next second after what was known; one the clock already puts in a later second stays as the clock
  reads. Positions of one title that follow each other within a second therefore run a second ahead for each, in their
  order; a play records one every 10 s, so the clock is past them again with the next. Each record goes to two places. The download's own record
  takes `ResumeMs` and `ResumeAt`, which the next play from this PC starts from. `OfflineProgressQueue.Record` takes the
  position, the length and the time, in whole milliseconds, for the server.
- **Watched.** A title that played to its end (within 30 s of its length, or of unknown length), was left in its end
  credits, or was left past nine tenths of it, resumes from 0 next time, as the server sets a watched title's position
  back (the Apple app's latch). The end credits are found as the server finds them (`EndCredits.Start`, after
  `markers.CreditsLimits.EndCreditsStart`, silo-server 47a85e4): the last credits range of the manifest's
  `marker_segments` that starts in the file's tail window (the last 450 s or 40 % of an episode, the last 900 s or 25 % of
  a film) and before its end; one earlier in the file finishes nothing. The server marks a stream stopped there watched,
  but `/sync/progress` names no file, so a position in the credits goes to the queue as the title's whole length, which
  the server stores as watched, while the download keeps 0 (silo-apple 82b9bfab, silo-android 137fca310); below the
  credits the real position goes. A file that breaks off in the credits keeps its real position, in the queue too, so
  Retry goes on from there. It carries the position straight from the player, even after Start over, along with the
  original file and track choices and any phone binding. Before the first frame it repeats the original request.
  Once the file ends or breaks off, a later stop or timer tick records nothing.
  Whether it is watched (`DownloadRecord.IsWatched`) is another matter, since that mark is what
  gets a download suggested for deletion: it is set only by a play that reached the title's end or its end credits, or
  by the server, whose threshold an admin sets (`playback.watched_threshold`), when its progress is read back:
  `completed` with the position at 0. A
  play left past nine tenths is a guess and sets no mark; a server set to 95 % answers such a title with its position
  and no `completed`, and the download then resumes there. A title that is watched again loses the mark with the first
  position of the new watch, and the server's `completed`, which stays through a rewatch, does not bring it back while
  the row holds a position: the mark returns when that watch ends. The Downloads page suggests deleting
  the watched downloads that are whole and that the server still has (`DownloadItem.IsReclaimable`) unless this PC keeps
  them (`IDownloadPreferences.KeepWatched`); `DownloadManager.DeleteWatchedAsync` deletes the ones the viewer was asked
  about that are still watched, each as a single delete goes, in the profile the question was asked in
  (`DownloadManager.ActiveScope`, taken as a question opens, as every delete after a question does), whichever is active
  once it is answered. A download that plays is neither suggested nor deleted
  that way: `LocalPlayback` marks it in `PlayingDownloads` from the moment it is made until it is let go, since a title
  counts as watched while its credits still run and the player stays up, minimized, over the Downloads page (Silo's
  Android app keeps the same mark, `ActivePlaybackFile`). `DownloadPlaybacks` marks it already before it looks the
  download up the last time, and `DeleteWatchedAsync` looks again in the store's change that removes it (`RemoveAsync`
  with a condition), so a play that starts while the watched downloads go, on another thread, either keeps its download
  or finds it gone and streams. The card's own Delete download still deletes it.
- **The queue.** `offline-progress.json` in the data folder holds one entry for each title and profile
  (`DownloadScope`), the latest: a new position replaces the title's entry whatever its state. An entry is pending or on
  its way (`Sending`, claimed by a send); which, only the run knows, so after a Granary that closed during a send every
  entry is pending again and is sent. Every change is made under one lock and holds at once; the file follows, written
  whole (`SafeFile`) off the caller's thread, one write at a time with the state as it is then. The file is read once,
  on the thread pool as the sync starts (`LoadAsync`), else at its first use: an entry older than 90 days is let go (its
  server or profile is gone), and anything the file says that is no entry is left out.
- **The file is never written before it was read.** A file that cannot be read now (a virus scanner has it open at the
  start, a sharing violation) is left as it is: what this run records is kept in memory, each write tries the read again
  first, and once it works the file's entries join this run's, the newer of a title's two holding. Each run of the sync
  tries the read again too (`LoadAsync`), and while the file stays unread it runs again after `RetryInterval`, so what an
  earlier run left goes once the file can be read, without waiting for a new position or a removal. A file that is not a
  queue at all is moved aside as `offline-progress.json.bad` before a new one is written. A write that was cut off
  between its temporary file and the move leaves `offline-progress.json.<id>.tmp` behind; the read deletes those older
  than a minute.
- **Sending.** `OfflineProgressSync` runs one flush at a time on the thread pool. It sends only the active profile's
  entries, as that profile (`ProgressSyncApi`, `SiloRequestOptions.Profile`), so another profile's wait until it is used
  again, also behind a PIN. A run belongs to the session it began for: the server, the account and the profile are
  read once, and before every batch and every page of the read the run looks whether they are still the active ones,
  and ends when not. A run can last minutes, and a sign-out followed by another account's sign-in fits into that; the
  profile ids are the server's and need not differ between accounts. For a change between that look and the send, the
  requests are bound to the account as well as the profile (`SiloRequestOptions.Account`): the authentication handler
  refuses one whose server is signed in as another account (`ProfileChangedException`), as it refuses another profile. A flush claims up to 100 pending entries, sends them, and takes the answer as api-contract
  14.7 lists it. An entry leaves the queue only when the server answered for it with success, will never take it (the
  title is gone for the profile, or the server refuses the entry when it is sent alone), or is known to have it
  (Reading back). A batch the server refuses as a whole (400, 422) is sent again in halves until the entries it refuses
  stand alone, within `MaxSplitSends` requests a run: the server fails a whole request for one item it cannot read. Every other
  one is pending again and goes with the retry `RetryInterval` (5 minutes) on: an item the server failed on, a server
  that refuses or fails for now, a request that did not arrive, and one whose answer never came. That last kind may have
  been taken, and is sent again all the same: each position carries the time it was recorded, and the server passes over
  one that is not newer than what it has, so a second send changes nothing and counts no watch
  (`silo-server/internal/userstore/pgstore/progress.go`, `SetProgressIfNewer`). Silo's Apple app holds such an entry and
  lets it go after its next read of the server's progress; that loses the position whenever the request had not arrived.
  A batch with items to send again ends the run, so they are not claimed twice in it. A position recorded while its
  older one was on its way is another entry, which that answer does not touch. While a send hangs (a server that takes
  the request and does not answer holds it for the HTTP timeout), every further wish to flush joins the one run that
  waits; they do not pile up.
- **Clocks.** Which of two positions is the later one is decided by the time each device recorded it. A PC whose clock
  runs ahead can beat a position made a little later elsewhere, and one that runs behind can lose to an older one; the
  server only caps a time more than 2 minutes ahead of its own. A position sent a second time after such a cap can get a
  later time than the first send did. Granary does not correct for a wrong clock.
- **When.** After each record (`FlushSoon`, 2 s on, so one moment's changes go together), at the stop, at the app's
  start, when the session changes (a sign-in, a profile that becomes active), when the connection changes, at the
  retry, and as soon as Granary hears from the server again while positions wait. So while the server can be reached, a
  position arrives within seconds, as a session's sample would; without it, it waits.
- **The server back.** A server that comes back on the same network is none of the session's or the link's changes, so
  `ServerRecovery` says when Granary hears from it again: the Downloads page's Retry finding it (`OfflineStart`), the
  events connection subscribing after a connection of its lane that could not (`RealtimeEvents`; also when the lane was
  replaced meanwhile for the same profile with other channels; the server's end of a connection every five minutes, with
  the next one at once, is no recovery, nor is another profile's first connection), and the downloads capability read
  after a read of the same profile's that failed (`DownloadsFeature`). Each says so once per recovery; a listener that
  fails is logged by its kind and reaches neither the one that told it nor the other listeners. While the active profile has
  positions waiting or on their way, `OfflineProgressSync` then flushes through the same 2 s settle and reads back, so a
  recovery that several of them tell is one run, and one that comes while a send is on its way runs after it and sends
  again what that send could not; with nothing waiting it starts none. The retry stays the fallback: a send after a
  recovery that fails again waits for it as before.
- **Telling the pages.** Home's Continue Watching and Next Up and a title's page load again when a playback stops
  (`ViewerStateChanges`, raised by `PlaybackStops`). A stream's stop has told the server by then. A download's stop
  therefore waits for its last position to be sent (`LocalPlayback.StopAsync` flushes, for at most `StopSendBudget`, 3 s),
  so the pages read the server after it has the position; the page itself is left at once, as always. Whenever a flush
  reaches the server while no title plays, as once the connection is back, `OfflineProgressSync` reports the change
  itself (`ViewerStateChanges.Report`), also for a position the server turned out to have taken without its answer
  arriving. It reports nothing while a title plays: that title's stop does, so Home under a minimized player is not
  loaded again with each position. The server's own `progress` event for a send is this app's echo
  (`RealtimeEvents.EchoWindow`, or "while this app plays") and reloads nothing a second time.
- **Reading back.** After a flush, the server's whole progress listing is read (every page) when the caller wanted it
  (the stop, the start, a session or connection change, a retry), the profile has downloads, and either the flush sent
  something, or a flush before it did and no read followed (the position a title is left at usually goes with the play's
  last record, which asks for no read, so the stop's own flush sends nothing and still wants the server's word), or the
  last read is another profile's or `ReadBackInterval` (10 minutes, the Apple app's) old. The listing counts as whole
  only when a page says so (`has_more: false`): an answer without its `page`, or one that names more and gives no
  cursor, is taken for one that broke off. A position on
  the way asks for no read. For each download the listing names, the later of the server's `updated_at` and the record's
  `ResumeAt` holds, the server's on a tie (the Apple app's `mergeProgress`): its position becomes `ResumeMs`, its time
  `ResumeAt`, and `IsWatched` whether it is `completed` with no position on top. This PC's own position holds only
  while it still waits in the queue: once the server answered for it, the server's row is what became of it, also when
  that row is older (the server keeps no position under `playback.min_resume_threshold` and answers success all the
  same, so a title opened for a minute is still where it was). That is how a position made on another device reaches a download, how an older
  offline position never moves a newer one back (the entry went out with the time it was recorded, so the server kept its
  own), and how the server's word on watched arrives. A row that says what the download already has writes nothing and
  raises no change, so a read with nothing new leaves the pages alone. A listing that breaks off changes nothing. A
  complete one also settles what still waits in the queue (`OfflineProgressQueue.DropKnown`): a pending position whose
  title the server lists with a time at or after the position's own is there already, or beaten by a newer one, and
  leaves unsent; that is how a position whose send was taken while its answer got lost stops being sent. A server on
  SQLite keeps times in whole seconds, so there the entry's own row is up to a second older than the entry: a row on
  the entry's whole second with the entry's very position counts as that entry too, and any other position of that
  second does not, since it may be an older one. One the listing does not show that way stays pending. A row missing from the listing changes nothing, since the listing is
  live.
- **Closing.** `LocalPlayback.StopAsync` answers once the last position is in the queue's file and the download's record
  and its send was tried, and the window waits for a player's stop as it closes (`PlaybackStops`). The writes are waited
  for within `StopWriteBudget` (3 s): the record lies in the download's folder, and a drive or share that stops answering
  in the middle of a write would otherwise hold the stop, and with it the player's "still playing", for good. The send is
  tried all the same, from the queue, and the writes go on until the drive answers; the let-go after the stop
  (`DisposeAsync`) does not wait for them a second time. A position that did
  not go by then is in the file, and the next start sends it.
- **Signing out.** A sign-out the viewer asks for, and a server's removal, take the account's entries out of the queue
  and its file with the downloads (`DownloadSignOut` → `OfflineProgressQueue.Remove`): they name what was watched and
  when, and would otherwise lie in the data folder for up to 90 days. The removal is noted in
  `offline-progress.json.removed` before the file is written ("Signing out", "What was removed is noted"), so it holds
  after the next start also when the file could not be read through the sign-out, or its write did not get through; and
  the file is written whatever the run held, since it may hold more than the run does (an entry too old to be read in,
  or one an earlier write did not take out). First what can still be sent is sent: the active
  profile's entries, when it is a profile of that server and account, in one flush within a budget of its own
  (`SendBudget`, 3 s), so a server that does not answer it leaves the deletes their whole `DeleteBudget`. Another
  profile's entries cannot go out as this one, and another account's or server's not at all, so those are lost, as are
  the active profile's when the server does not take them in time. The question says so, after a first try to send
  (`SendBudget` again): "Progress in 2 titles is not on your Silo server yet and is lost with it." (`UnsentNote`), after
  the downloads' sentence in the sign-out's question, in Settings → Devices' question, and in the question before
  removing a server. A sign-out without downloads asks for this sentence alone, and asks nothing when the try sent
  everything or there was nothing to send. A play still open then records
  nothing more (`DownloadStore.IsClearedSince`). A sign-in that expired keeps them, as it keeps the downloads, and they
  go once the account is signed in again.

### Offline start

The session is restored from this PC alone, so a start is `Ready` with the remembered profile whether the server is
there or not, and Home then shows its "Couldn't reach the server". When that profile has downloads on this PC, the start
asks first and opens the Downloads page instead, as Silo's Android app opens its downloads. That is all of Granary's
offline mode: no app-wide offline state, no banner on other pages, and nothing switches back by itself.

- **When.** `ShellViewModel.StartAsync` asks `OfflineStart.CheckAtStartAsync` once, after the session is restored and
  only without a start route of its own (`--play`, `--play-item`). It answers no at once unless the session is `Ready`
  with an account and a profile (`DownloadScope.Of`): without a remembered profile Granary cannot know whose downloads
  to show, and the picker comes as ever. Then the store is read (`DownloadStore.LoadAsync`), and without a download of
  that server, account and profile the answer is no, with nothing asked of the server: a start without downloads costs
  no request and waits for none. Another profile's downloads do not count.
- **The question.** `GET /api/v2/capabilities/downloads` as that profile, the call the downloads make anyway, within
  what is left of `OfflineStart.Budget` (the request is cancelled when it runs out). Not reachable:
  - a transport error (`HttpRequestException`, which is also a 200 that is no Silo server's, as a network's sign-in page
    gives);
  - no answer in time;
  - an error status without a problem the server wrote (`SiloApiException.HasProblem` false: the body names no problem
    type under Silo's own origin, `ApiProblem.TypeOrigin`, under which the server writes every one), whatever the
    status: a proxy's or a filter's own 401, 403 or 404, also as a problem of its own (`about:blank`), a sign-in page's
    511. `SiloHttp` raises those from the status alone, and Home could only show an error for them;
  - 502, 503, 504, 520 to 527 and 530, which a reverse proxy or a tunnel says in the server's place, as Silo's Android
    app tells them (`isGatewayOrTunnelFailureStatus`), also with a problem body.

  Any other problem is a server that is there, also 401, 403, 429 and 500: Home opens and says what the server said.
- **One budget.** The read of the downloads and the question share `OfflineStart.Budget` (5 s), so the check ends
  within it and under the start screen's 6 s: what the read took, the server has less. The store's load also looks
  into the downloads folder, which can be a drive that sleeps or a share that does not answer; when the budget runs out
  on it, or the load fails, Granary starts as without downloads (the load itself goes on beside, for the pages). The
  check never throws: whatever goes wrong in it is logged by its kind and Home opens. A Retry has the whole budget for
  its answer.
- **Routing.** While the check runs, the shell holds its routing (`_holdsRoute`): the session says where it stands
  while it is restored, and that would open Home under the start screen ahead of the downloads. Offline, the shell
  shows the navigation (`IsSignedIn`), remembers the state as routed and resets to `AppRoute.Downloads`, so an account
  update that follows moves nobody; any other state change routes as ever. The start screen stays up while the check
  runs (docs/ui-design.md, the mark).
- **The note.** `OfflineStart.IsOffline` holds from then until a `RetryAsync` reaches the server, or the session leaves
  the server, account or profile the start was for (a sign-out, another profile, another server): it follows
  `ISessionManager.Changed` only while it is set. `DownloadsViewModel` shows it as `ShowsOfflineNote` between `Attach`
  and `Detach`, passing changes on through `IUiDispatcher`, since they come on any thread; it lets go of the
  `OfflineStart`, which lives as long as the app, when the page is left (`OfflineStartTests`).
- **Retry.** `RetryConnectionCommand` asks the same question again. Reachable, and the page still shown: Home opens
  with `INavigationService.ShowSection`, as the sidebar's Home does, not with a reset, which is a new start and would
  close a download playing in the minimized player. An answer that comes after the page was left moves nobody, also
  when the viewer is back on it by then (the page counts its showings); the note is gone all the same. The command stays executable while it asks (`IsRetrying` guards a second press), so the button
  is not disabled under the focus.
- **Not done.** The server coming back is noticed only by Retry: the note stays while the viewer browses pages that
  load again. With the server there, the capability is read twice at a start, once here and once by `DownloadsFeature`. Losing the server while Granary runs moves nobody and shows no note; the pages' own errors say it.
- **The sidebar's entry.** `DownloadsFeature.IsOffered` is set from the downloads on this PC before the capability is
  read ("Starting and deleting"), so Downloads is in the sidebar as its page opens.

## Game controller

What a pad does is in docs/ui-design.md ("Game controller"). How it gets there:

- **What WinUI does by itself: nothing to rely on.** Microsoft's guidance says a pad's D-pad, A and B reach XAML as
  `VirtualKey.Gamepad*` keys and move focus. That is how UWP works; in a Windows App SDK desktop app no such keys are
  reported to arrive, and nothing moves (microsoft-ui-xaml issue 6891). The controls still know those keys, so should
  an SDK deliver them, the window marks them handled on the way down (`OnPadKeyDown`, in menus and dialogs too) and
  nothing happens twice. `Windows.Gaming.Input` works in a desktop app as it is, and is what Granary reads.
- **`PadInterpreter`** (Core, `Controller/`) is the whole decision: it takes a reading (`PadReading`: buttons by
  position, both sticks, both triggers), the time from a `TimeProvider` and what the window knows (`PadContext`: pages
  or player, where focus is in the player, whether a prompt shows, whether the title can be sought and the profile's
  skip steps), and returns actions (`PadAction`). In it: the dead zones, the stick as a D-pad and the trigger as a
  button with their two thresholds, the long press, the repeats, the seek made of growing steps and sent once, and the
  triggers' scrub (`PadInterpreter.Seek.cs`); the numbers are `PadTuning`'s. It keeps no window and no pad, and its
  tests drive it with `ManualTimeProvider`. A button held while the pad is first read, after `Reset`, or while the pages
  and the player change places, does nothing until it is pressed again: A on a card opens the player and pauses nothing
  there. What was let go while they changed places is no release for the new one either: on the pages A acts when it is
  let go, and A on the player's Close, let go before the pages are first read, presses nothing behind the player.
  Entering or leaving a player menu ends the current direction's repeats. The triggers and volume stick used in
  the menu must return to rest before they can affect playback. A menu opening over a seek commits its preview
  once. Losing the ability to seek takes precedence and cancels the preview, even if the next stream is ready
  before the half-second delay ends.
- **`GamepadReader`** (App) lists the pads and reads them as one (`PadReading.Merge`), so any pad in the room works.
  Windows knows an Xbox pad, and any pad its maker registered with it as one (docs: "Registry data for game
  controllers"), as a `Gamepad`. A DualShock 4 or DualSense is only a `RawGameController` to it, a list of unnamed
  buttons and axes, unless a tool presents it as an Xbox pad. Core's `SonyPad` reads that list by position: the
  buttons' places are the ones Microsoft's own controller data labels for these pads (Square 0, Cross 1, Circle 2,
  Triangle 3, L1 4, R1 5, Share 8, Options 9, L3 10, R3 11, the D-pad as the first switch). The order of the last three
  axes, both triggers and the right stick's Y, is written down nowhere, so `SonyPad` learns it from the first reading
  with both triggers out: a trigger at rest reads 0, a stick in the middle a half. Until then the right stick counts as
  at rest and a pressed trigger as pulled home, so a wrong guess can never scrub or change the volume by itself; a
  reading short of those axes is read so too, also once the order is known. These
  pads report L2 and R2 as buttons too, down from the first bit of the way; the interpreter takes a trigger by its pull
  wherever a reading has one, and only a button without a pull as pulled home (`Pressure`), so a light pull scrubs
  slowly and a touch pages nothing. A pad that shows up twice, itself and as the Xbox pad a tool makes of it, still
  presses each button once, since the readings are merged before anything is decided. The merge takes each trigger as
  its pad means it, so one a pad only reports as pressed stays pulled home beside another pad's slight pull.
  A pad on its way out can fail its last readings. Such a reading is no pad at
  rest, which would let go of what was held and so press a short A on the pages: it is `PadReading.Failed`, and the
  interpreter forgets what was held as after `Reset` and calls off a seek under way (`SeekCancel`). `IsAtRest` is false
  for it, so the window hands it over also when the pad lay idle before, and a button found down when readings come
  back is no press.
  No PlayStation pad was at hand: `SonyPadTests` cover both orders, a real pad has not been tried.
- **Off by default.** Settings → Navigation & Cards → Game controller (`ControllerSetting`, Core, in `controller.json`
  in the data directory; missing or unreadable, it is off) decides whether any pad is read. Off, the timer below never
  runs and `GamepadReader` is not asked for a reading; it still follows which pads Windows lists, which reads nothing of
  them, so turning the switch on reads at once. A change goes through `FollowPads` with `forget`, as a pad that comes or
  goes does: `PadInterpreter.Reset` and `CancelPadSeek`, so nothing held or repeating outlives it and a button held when
  it comes back on is no press. A switch turned off by the pad's own A ends that reading's actions there. The window
  still marks a pad's virtual keys handled (`OnPadKeyDown`) either way. The debug remote's pad (`--remote`,
  `HoldDebugPad`) is no controller and works with the switch off, which a fresh data folder has; a real pad is merged
  into its readings only while the switch is on.
- **Reading costs nothing without a pad, and a tick with one at rest.** Windows tells of pads that come and go; a timer
  runs only while the switch is on, there is a pad and the window is active (`MainWindow.Controller.cs`, `FollowPads`),
  every 16 ms while the pad is in use and every 33 ms while it rests, which still catches the shortest press. So a pad that is attached
  and lies idle, with the window in front, does cost something: a tick on the UI thread every 33 ms, thirty a second,
  that asks Windows for each pad's reading, finds it at rest with nothing held or waiting (`PadInterpreter.IsAtRest`,
  `IsIdle`) and hands nothing over. `Update` is not called and nothing of the window is looked at, but the thread
  wakes for it, and the interpreter's clock moves on (`Skip`): the first reading in use then stands for one poll, not for
  the longest step a reading may stand for (`PadTuning.LongestStep`, a 220 px scroll or an 18 s scrub); it ends when the window is deactivated or the last pad goes. A pad that cannot be read is asked as
  often as one at rest. Windows documents that a UWP app gets no pad input out of focus and says nothing for desktop
  apps, so Granary does not ask: deactivated, it stops reading. The timer's tick goes through `WeakTick`.
- **Carrying out.** Nothing is typed or clicked for the pad. Focus moves through `FocusManager.FindNextElement` and is
  set as the keyboard's (`PadControls.Move`), after the window's own handling of an arrow and before its handling of an
  arrow nobody took, the same two methods the arrow keys call (`TakesArrowFirst`, `TakesArrowLast` in
  MainWindow.Remote.cs). A presses through the control's automation peer, as a screen reader does (`PadControls.Press`:
  Invoke, Toggle, SelectionItem, ExpandCollapse; a list's row through its list's peer; a link in a text has no peer and
  its Click cannot be raised, so its page says what A does on it, `PadControls.PressesWith`), B runs the remote's back ladder
  (`Back`, the player's `StepBack`; at the root, Home's entry in the sidebar, `BackStep.AskToClose` asks whether Granary
  closes, and Close posts the title bar's `SC_CLOSE`, so `OnClosing` runs as for Windows' own Close: `Window.Close` would
  destroy the window without `AppWindow.Closing`), and the player's actions call the commands its keys call
  (`Views/PlayerPage.Controller.cs`). The bumpers pick the next radio button of a row of tabs or pills; a page whose
  sections are something else (Settings' and Admin's lists, Search's `SelectorBar`) steps them itself
  (`Views/IPadSections.cs`), through the selection a click makes. The Downloads page and a series' downloads have no tabs
  but sections that all show at once (Movies and Series; the seasons), so theirs move focus to the first card of the section
  before or after the one focus is in; a series' season comes into view first, since its repeater makes it only near the
  view. A seek being made shows on the seek bar (`SeekBar.ShowTarget`) and is sent through
  `SeekBar.RequestSeek`, so a stream and a Watch Party's room get one request. Any other seek of the viewer's
  (`PlayerViewModel.ViewerSought`: a key, the mouse, a skip, a chapter, the seek bar's own step for the D-pad) replaces
  it: the page drops the preview and raises `PadSeekReplaced`, and the window calls `PadInterpreter.CancelSeek` and
  leaves what that reading still says of the seek undone. A bumper's chapter jump ends a seek inside the interpreter,
  which sends `SeekCancel` before the jump.
- **Presence.** Windows counts keys and the mouse as the viewer being there, not a pad. While the pad is in use the
  window sets the display's and the system's idle timers back (`SetThreadExecutionState` without `ES_CONTINUOUS`, at
  most every 10 s); nothing is held, and a title that plays keeps the display on by itself (`PlayerKeepAwake`).
- **Seams for what is not built yet.** Text fields: `PadControls.Press` returns false for them, where an on-screen
  keyboard would open. Button pictures: `GamepadReader` is where each pad's kind is known. A swap of confirm and back:
  one mapping, in `PadInterpreter.TakeButtons`.

## Phone remote

Silo's phone apps can control Granary's player over the local network: Granary is a receiver of the Roku type at level
`sealed` (docs/api-contract.md, 15). The code is in `Granary.Core/Remote`. The switch is
`IPlaybackDevicePreferences.PhoneRemote` (`phone_remote` in `playback-device.json`), off by default and kept on this PC,
not in a profile.

What the receiver requires of the code behind its ports (their XML docs say the same):

- `IRemotePlayer.Apply` range-checks and clamps every number a phone sends before it reaches the player: `seconds` into
  the title, `trackId` to a track it was sent for that the player still lists (else ignored), `speed` to the player's speeds, `volume` to 0 to
  1, `milliseconds` to the subtitle delay's limits; a value that is not finite is ignored. Nothing before it checks them.
- `IRemoteConnection.DisposeAsync` aborts every read and write in flight at once and never waits for the phone: a slow
  phone's end and the receiver's stop rely on it.
- `IRemoteListener.StopAsync` never hangs and never waits for accepted connections; it is safe to call twice.
- A start's `onFailed` (`IRemoteListener.StartAsync`) is called when that start's listener stopped taking connections
  by itself, and only then: a connection that fails as it is accepted never stops a listener, whatever a peer does. It
  belongs to its start, so a failure told late is never taken for a later listener's.

### Pairing

- **One key per PC.** `RemotePairing` draws a 16-byte key (`RandomNumberGenerator`) the first time the receiver needs
  one and keeps it until Reset Pairing Code: across restarts, the switch turned off and on, sign-out, and a change of
  server or profile. A new key at every start would make every phone scan again. Reset is the only way to take a
  phone's access away: all phones share the one key, so there is no list of phones and no removing one.
- **Where the key lives.** In `ISecretStore` under `phone-remote/pairing-key`, in base64, which `DpapiSecretStore`
  encrypts for the Windows user, and in memory; in no settings file, log or exception. `PairingMaterial.ToString` shows
  the receiver id only. Sign-out and the removal of a server remove only `server/{id}/…` keys (`CredentialStore`), so
  the key stays. When the store has no key, or none that is 16 bytes (another Windows user, a reset profile), a new one
  is drawn and phones scan again.
- **The receiver id** is a GUID made once per data folder, in `phone-remote.json` (`{ "receiver_id": "…" }`), written
  whole beside the file and moved over it. It is not the device id Granary sends to servers, and not a secret: phones
  keep the key under it and find the PC again by it. A file that holds no id is replaced by a new one; a disk that
  fails to read throws instead, so a passing lock never changes the id. The file is read at once, not looked for first:
  only a file or folder that is not there counts as no id, while a check whether it exists answers no for one Windows
  could not look at, too.
- **Why the two are kept apart.** With the id outside the secret store, a lost store means a new key under the old id: a
  phone then says the PC's pairing code has changed, instead of keeping a dead receiver beside a new one.
- Load, create and reset run one at a time, so two callers never draw two keys, and the material stays the same for
  the rest of the run. Nothing here logs a value.
- **A reset forgets the old key.** The replaced `PairingMaterial` is zeroed in memory once no handshake still reads it
  (readers hold it through `UseKey`, so it is never zeroed under one), and nothing reads it after. `UseKey` is the only
  way to read a key, the tests' included; a reader that lets go twice lets go once, so it cannot let go for another
  reader, and once it let go it reads the key no more. Whether the PC's key
  is still the one a session or the running receiver uses is asked of the material itself (`PairingMaterial.Same`),
  never of its key id: the id is 32 bits and public.

### A phone's connection

`RemoteController` is one phone's connection, in the order of events of silo-roku's `ControlTask.bs`. The receiver
decides what a message means; the controller carries it.

- **The handshake.** The first frame may be at most 1 KiB and has to come within 5 seconds. Only a `sealed_hello`
  under the key id of the pairing material *as it is at that moment* is answered, with the receiver's own `sealed_hello`
  and a fresh random nonce; the session keys come from the key and both nonces. Anything else (another key id, a plain
  `hello`, not JSON) gets the plain `close` with reason `unauthorized`, under the half-second close grace, and the
  connection ends. A first frame that announces more than 1 KiB, or no frame within 5 seconds, ends the connection
  without an answer. Because the receiver's nonce is new for every connection, a recorded session played back to it
  does not open.
- **Reading.** Every later frame may be at most 64 KiB and is opened as the next number from the phone, counting from
  0. The number advances only after a frame opened; a frame that does not open (tampered, replayed, reordered, from the
  other side, padding alone) ends the connection without an answer, and nothing ever skips ahead. A message that is
  not JSON with a known shape ends it with a bare `close`. `ping`, `pong` and the phone's `close` are handled here;
  every other message goes to the receiver, one at a time.
- **The write gate.** All writes go through one gate. Inside it the next number is taken, the frame sealed and written,
  so the frames arrive in the order of their numbers, which the phone requires. The status is not queued: the receiver
  offers a function that makes it, a newer offer replaces one still waiting, and it is made when its turn to be sealed
  comes, ahead of the next other frame. A slow phone gets the newest status, not every one.
- **The heartbeat.** A ping every 3 seconds; more than 3 unanswered in a row drops the phone. A pong counts only once a
  ping has left for the phone, as silo-roku's `pingSent` counts it, so a phone that reads nothing cannot keep itself
  connected by sending pongs. Until the receiver marks the phone's `hello` as said, the connection closes with reason
  `timeout` 5 seconds after the keys.
- **What drops a phone.** One write that waits 10 seconds, or more than 128 KiB waiting for it; no answer to pings; a
  frame over the limit or one that does not open; more frames or bytes than `FrameBudget` allows; its own `close` or
  its going away.
- **How much a phone may send.** Every frame is counted as it arrives, before it is opened (`FrameBudget`): 200 a
  second with bursts of 400, and 256 KiB a second with bursts of 1 MiB. Opening a frame (the tag check, the decryption,
  the parse) is the work a flood would make, and the heartbeat and the types Granary skips cost it as well, so they
  count too; the command budget comes after, for what a message does. A phone sends far less, so one over it is
  dropped. Granary's own: Silo's receivers have no such limit. A `close` from the PC carries its
  reason only to a phone that lists `close_reason`, and waits at most half a second to leave.
- **A reset code takes effect at the next frame.** Every frame in and out checks that the key the session was keyed
  under is still the PC's: the same key, not merely a key with the same id. A phone on a code that was reset is dropped at its next frame even if the news of the reset
  never reached the receiver.
- **The end.** A connection ends by closing its stream, never by cancelling a read (see ClientWebSocket under Gotchas
  in AGENTS.md). The end logs once, by number and reason ("Connection 3 closed: wrong pairing key"), then the session's
  keys are zeroed. A seal or open still under way on another thread keeps them whole until it is done
  (`SealedSessionKeys` counts its users), so no frame is sealed or opened under keys zeroed half way, and the end never
  waits for it.
- Every deadline runs on the `TimeProvider`; the tests move a `ManualTimeProvider` and join a `FakePhone` over a
  `DuplexPipe` in memory. The fake phone seals with its own copy of the construction, from the phones' source.

### The receiver

`RemoteReceiver` is one per app. It follows silo-roku's `receiver.bs`, `policy.bs` and `AppSceneControl.bs`, without
anything about borrowed identities; the pure decisions are `RemoteReceiverPolicy`.

- **Who may connect.** Only a private (10/8, 172.16/12, 192.168/16), link-local or loopback IPv4 address, also written
  as an IPv4-mapped IPv6 one, and at most 20 new connections a minute from one address; anything else is closed at once,
  unread.
- **Connections that have proven nothing.** Until its `hello` (the first frame that opens under the key) a connection
  has proven nothing: the key id it names in its `sealed_hello` is public in the advertisement. At most 4 such
  connections at a time, and 2 from one address. A newcomer beyond either limit closes the oldest such connection, of
  its own address first, unanswered; it is not the newcomer that is turned away, so one host cannot keep phones out.
- **Admission at the `hello`.** Only a phone's `hello` takes a place among the phones, weighed against the others that
  said theirs; a peer that has only named the key id never takes an authenticated phone's place. The phone's own older
  connections give theirs up first (closed as `replaced`). Below 4 it is let in; at 4 a phone makes room, oldest first:
  an unauthorized one, then a passive one. If all 4 are authorized phones that actively control, the newcomer gets
  `error too_many_controllers` and `close too_many_controllers`. A connection closed to make room while its `hello`
  waited its turn takes no place, replaces none of the phone's other connections and is not announced.
- **Authorization by server.** A phone's `hello` must say `role: "phone"`, list version 2 and name a server, or it gets
  `error version_unsupported` and `close unauthorized`. It is authorized when its server matches Granary's by id or by
  identity (`SiloCastServerId.ServersMatch`). A phone on another server stays connected but gets no status, and every
  command or launch gets `error unauthorized`. It stays so that its offer to start a title can be told why
  ("This PC plays from …"), as on Silo's Roku app, rather than a bare failure; it is also the first to go when the
  connections are full.
- **The budget.** Messages are handled one at a time per phone, and every one but `ping`, `pong` and `close` takes from
  one of the phone's two budgets. An offer, a launch and a command, also one that is only answered `unauthorized`, take
  from the commands' (`CommandBudget`: 40 at once, then 20 a second, as silo-roku's). The `hello`, a `presence` and the
  phone's own `handoff_cancel` take from a small one of their own (`CommandBudget.ForSignals`: 10 at once, then 5 a
  second; Granary's own): a phone sends each once, when something changed, and never again, so a burst of commands
  before one (a seek dragged along the timeline, then the app put away) must not drop it and leave the phone counted
  as active, or passive, for good. Over a budget a message is dropped unanswered and the phone is told `rate_limited`
  at most once a second for each budget, so a dropped signal is told even right after a command flood was; the player
  is not asked. Unknown types and controls are skipped before
  the budget, as they cause no more work than the frame they came in, which the connection's frame budget counts. A
  `presence` that changes nothing changes no phone.
- **Commands.** A command is posted to the UI thread and given to the open player (`IRemotePlayer.Apply`), which carries
  it out with the player's own commands. Just before, on the UI thread, the phone is asked about again: a phone let go
  while its command waited there (Disconnect Remote, a reset code, a newer connection, room made for another) is no
  longer connected, authorized and under the PC's key, and its command is dropped. After it is done every authorized
  phone is offered the new status. Without a player every command but `stop` gets `player_not_ready`.
- **The status tick.** While a player is attached, one timer for the receiver posts to the UI thread every 500 ms; the
  status is read from the player there, kept as the newest frame, and offered to every authorized phone. A change the
  player reports, an attach and a detach do the same at once. Without a player the idle status goes to a phone once,
  when it is authorized, and again only when it changes. Nothing is offered before authorization.
- **What the PC sees.** `Phones` lists the phones that said `hello`, by their cleaned names (the cleaning of discovered
  server names, cut to 64 characters); `PhonesChanged` and `PhoneConnected` (once for each phone that actively controls)
  come on the UI thread. `DisconnectAsync` closes one phone with `tv_disconnected`, `CloseAllAsync` every one.
- **Offers and launches** start a title on the PC ("Starting a title" below). docs/api-contract.md 15.5 and 15.6 list
  every answer.

| Limit | Value |
|---|---|
| Phones that said `hello` | 4; a fifth's `hello` takes an unauthorized or passive one's place, or is refused |
| Connections that have not said `hello` | 4, and 2 from one address; a newcomer closes the oldest such |
| New connections from one address | 20 a minute; more are closed unread |
| Frame size | 64 KiB; the first, plain frame 1 KiB |
| A `hello`'s texts | device id and server identity 128 characters, the phone's and the server's names 1024, the server id 2731, 32 features kept; longer ends the connection as malformed |
| Frames from one phone, every one counted before it is opened | 200 a second, bursts of 400, and 256 KiB a second, bursts of 1 MiB; more drops the phone |
| Time for the `sealed_hello`, and for the `hello` after it | 5 seconds each |
| Heartbeat | a ping every 3 seconds; more than 3 unanswered drops the phone |
| Commands, offers and launches | 20 a second, bursts of 40, per phone; `error rate_limited` at most once a second |
| `hello`, `presence` and the phone's `handoff_cancel` | 5 a second, bursts of 10, per phone, a budget of their own; `error rate_limited` at most once a second |
| Slow reader | dropped when one write waits 10 seconds or more than 128 KiB waits |
| Close | at most half a second for the `close` to leave |

None of these can be changed by a phone.

### Lifetime

The receiver exists only while all four hold: Granary runs (nothing survives the process), the switch is on, a profile
is signed in (`SessionState.Ready` with an active server and a profile), and the PC has a private IPv4 address
(`ILanAddressSource`). `RemoteReceiver.Start` follows the switch, the session, the address and the pairing key from
then on; `StopAsync` ends it for good when Granary closes.

- **One loop.** Every trigger (the switch, `ISessionManager.Changed`, `ILanAddressSource.Changed`,
  `RemotePairing.KeyChanged`, a change of whether a title plays) only asks the loop to look again; the loop compares
  what is wanted with what runs, under one gate, so starts and stops never overlap. It is started from the UI thread's
  queue, so changes made in one turn (on, off, on) are looked at together and make one start.
- **Start order: key, listener, advertisement, accepting.** The pairing code carries the address and port, and the
  phones keep them; the advertisement's SRV record names the port too. So the listener is bound first and everything
  else is written from what it got. Connections the listener hands over before the advertisement is done are closed
  unread. A key that cannot be read (`IOException`, `UnauthorizedAccessException`, `CryptographicException`), no free
  port, or an advertisement that throws leaves nothing listening; the status says `Failed` or `NoPort`.
- **Ports.** 52817, or the first free one up to 52826, then any port Windows gives (`RemoteReceiver.Ports`, the rule of
  Silo's Roku app), on the one LAN address the code names, IPv4 only. A second Granary on the same PC gets 52818.
- **Stop order: phones, advertisement, listener.** Every phone gets `close tv_disconnected` under its half-second grace,
  then the registration is removed, then the listener closed, each step by itself and bounded, so one that fails or
  hangs skips none of the rest. `StopAsync` takes at most `StopBudget` (2 seconds), a phone that reads nothing
  included, so the App can wait for it when its window closes.
- **What each change does.**
  - The switch off, sign-out, no profile, no LAN address: stop.
  - Another server: stop, then start for it, with its id, name and identity in the advertisement and the code. The
    key stays.
  - Another profile on the same server: nothing; phones stay connected, since control is not bound to a profile.
  - Another LAN address: the listener is bound there, on the same port when it is free, and the receiver registered
    anew; phones on the old address end with their heartbeat. The code changes, the key does not.
  - Whether a title plays (TXT `playing`): registered anew once the change has held for 2 seconds, so quick changes
    register once, and the status tick never does.
  - Windows did not take the advertisement (`RegisterAsync` false): it runs on, and the advertisement is asked for
    again after 30 seconds (`AdvertiseAgainAfter`), at most twice after a change, without waiting for another one. A
    removal Windows refused is given up half a minute after its first refusal, so the first of these makes the new
    registration, and the status says the PC is advertised once it is.
  - The listener fails by itself (its start's `onFailed`): stop, and the status says `Failed`. Nothing starts again
    until the switch, the session, the address or the key changes; a title that plays is no reason to. The changes are
    counted, and the stop is noted under the count it was decided at, so a change that comes as the loop decides or
    while it stops still starts the receiver again. Each listener
    bound has a number, and only the one running counts: one stopped or replaced meanwhile (the switch off, a new
    address) that tells of its failure late, even after the next one runs or is about to start, changes nothing. The
    failure is kept by number in one step that only moves on to a later listener, so such news never hides the
    failure of the one that runs either, and a change does not clear it: a session event that changes nothing, coming
    before the loop looks, would otherwise leave the dead listener advertised as listening.
  - Reset Pairing Code (`ResetPairingAsync`): a new key, then the loop is asked to look again by the receiver itself,
    not only through `KeyChanged`; it stops (every phone gets `close tv_disconnected`) and starts under the new `kid`.
    The outcome says whether every phone on the old code could be let go, or whether the new key could not be saved
    and the old one stays. Every handshake reads the key as it is at that moment, and every frame of a session checks
    that its key is still the PC's, so a phone on the old code is refused even if a notice was missed.
- **Status.** `Status` says `Off`, `NotSignedIn`, `NoLocalNetwork`, `NoPort`, `Failed` (a start that failed, or a listener
  that did) or `Listening` with the address,
  the port, whether Windows took the advertisement, and the server's address for the pairing panel's hint;
  `StatusChanged` comes on the UI thread, also when only the code changed (a new key under the same address and port).
  `PairingLink` exists only while it listens; it is made from the PC's key as it is now and is null between a reset and
  the restart under the new key, so a code that was taken back is never shown.

### The settings row

`PhoneRemoteViewModel` is Settings → Playback → This PC's "Control Granary from your phone" and its Connect a Phone
panel; `PlaybackSettingsViewModel.PhoneRemote` hands it to the page, which attaches it while it shows. Between `Attach`
and `Detach` it follows `StatusChanged` and `PhonesChanged`, on the UI thread; after `Detach` it follows nothing. The
page's view model makes it through a `Func<PhoneRemoteViewModel>` and disposes it with itself, which detaches it as a
second net: a disposable transient resolved from the root provider would be kept until Granary exits.

- The switch is `IPlaybackDevicePreferences.PhoneRemote`; the receiver follows it.
- The row's line names the phones that actively control (as silo-roku's `AppSceneControl.bs` lists them), says "No
  phone is connected.", or, when the receiver cannot run, "Remote control isn't available right now." with a second
  line that says why: no local network, no port, no profile, or a start that failed.
- **The code is read only while the panel is open.** `PairingLink` is the receiver's link, read when the panel opens
  and again at every change of the status or the code; closing the panel, switching off, `Detach` and a receiver that
  stops listening drop it. The last also closes the panel, so the code never comes back by itself when the receiver
  listens again. The view draws the code from it and keeps it nowhere else.
- Reset Pairing Code is asked first by the panel (its question's texts are the view model's), then
  `ResetPairingAnsweredAsync` resets through the receiver and says so when a phone could not be let go or the new key
  could not be saved (the old code then still works).
- Its texts are constants on the view model, each naming its source: the Roku app's Connect a Phone where it has one,
  with "TV" as "PC"; Silo's web has no wording for this. The description says, as design 5.8 has it, that a phone can
  control what plays and start titles here.
- **The App.** `PlaybackSettingsView` shows the row when the view model has one, attaches it on `Loaded` and detaches
  it on `Unloaded`. Connect a Phone is `Controls/ConnectPhonePanel` in a `ContentDialog`: it draws the code with QRCoder
  (error correction M) into a `BitmapImage` from memory, clears the PNG's bytes after, and drops the picture as the
  dialog closes; the dialog closes itself when the row closes the panel. Reset Pairing Code asks in a flyout of the
  panel and then calls `ResetPairingAnsweredAsync`, since a second `ContentDialog` cannot open over the first.

### What the PC shows

`RemoteIndicatorViewModel` follows `PhoneConnected` and `PhonesChanged` on the UI thread: "{name} connected" for four
seconds on the receiver's `TimeProvider`, a newer one with its own four, and `IsActive` while a phone on Granary's server
actively controls; `DisconnectCommand` lets every such phone go with `tv_disconnected`. The window has one for the app
(the notice in the player's notice card over pages and player alike, and a disc beside the activity indicator, shown
where that is); the player page makes its own for its bar's icon and disposes it with the page, so no page is kept
alive by the receiver's events. The page also makes `PlayerRemoteControl` beside `PlayerSystemMedia` and disposes it
where it disposes that one.

### What is logged

The phone remote logs events by connection number and a reason, never a value from a frame (design 6.3):

- **Logged:** "Connection 3 opened", "Connection 3: a phone on this server", "Connection 3: an offer to start a title
  was refused", "Connection 3 closed: wrong pairing key", "The phone remote listens on port 52817", "The phone remote
  stopped: another server", and failures by their exception's type and code only (`RemoteLog.Failure`), since a
  socket's or a file's message can name an address or a path. Every reason a connection's end, its refusal or a stop
  names is one of `RemoteLogReasons`.
- **Never logged:** the pairing key in any form (hex, base64, base32) and its link or QR text, either side's nonce,
  resume tokens, frames or any part of one, server addresses and server ids (an id is an address), server names and
  identities, profile ids and names, a phone's id and name, content ids and titles.
- `RemoteLoggingTests` guards it, under a logger that keeps every line at every level, with three runs on fake phones:
  everything a phone does (pairing, a wrong key, the hello, the status, commands, an offer made ready and one refused, a
  launch and launches refused, a reset, a change of server, the stop); everything that can fail (a key that cannot be read, a reset that cannot be saved, a listener
  of the reset, a player that fails a command or whose status cannot be read, Windows' advertisement throwing, a
  status that cannot be made, a message too large for a frame), each failure's message holding the key in every form,
  a pairing link, the server's address, a phone's name and a title; and every limit and every way a connection or the
  receiver ends. The App's accept loop runs with such messages as well. Each run finds none of the never-list and no
  `{`; every connection's end is logged with its number and a reason of the list; and together the runs meet every
  reason of `RemoteLogReasons`, so a reason added later needs a run that logs it. A line the test catches is fixed
  where it is written; the test is not weakened. Every line also passes `LogRedactor`, and this list does not rely on
  it.

### The player

`PlayerRemoteControl` (`ViewModels/Player`) is the open player as the receiver sees it (`IRemotePlayer`). The player
page makes it beside `PlayerSystemMedia` and disposes it where it disposes that one; it attaches to the receiver when it
is made and detaches when it is disposed, both on the UI thread. It is built as `PlayerSystemMedia` is: it reads the
`PlayerViewModel`'s properties and calls the view model's own commands, never the engine, so a Watch Party's rules hold
for a phone as for the PC's own buttons (silo-roku's `PlayerRemote.bs`: a command takes the path the viewer's own key
takes).

- **What a command becomes.** `play`, `pause` and `play_pause` are the pause button (`TogglePauseCommand`), pressed only
  when the state differs; `seek` is `SeekTo` in the title's own time; `set_volume` sets the slider's `Volume` (0 to 1
  becomes 0 to 100) and `set_muted` is the Mute button, so both are kept as the PC's own changes are; the tracks are
  `SelectAudio` and `SelectSubtitle`; `set_playback_speed` is `SetSpeed`, `set_quality` `SelectQuality`,
  `set_video_gravity` the Fill screen button, `set_subtitle_sync_ms` the subtitle delay, `play_next` the next-episode
  button, and `stop` the player's Exit, also while a title still loads. `set_subtitle_position` is not supported.
- **Every number is checked here** (security review 2): a seek is brought into the title (and a title of unknown length
  is not sought); a volume into 0 to 1; a speed to the nearest of the player's speeds, none at or below zero; a subtitle
  delay into ±10 seconds, the player's own limit; a track number has to name a track it was sent for that the player still lists. A value that is
  not finite, a command without its argument and a name Granary does not know are ignored without an answer.
- **When the player is not ready.** While a title loads or after it failed, only `stop`, the volume and mute are taken;
  the rest gets `player_not_ready`. In a Watch Party, play, pause and seek go to the room as the player's own buttons'
  requests do; a guest the room does not let gets `command_failed`, and so does a speed change, as the room plays at its
  own. `play_next` without a next episode gets `command_failed` too.
- **Track numbers.** The wire's `trackId` is an integer the phone only sends back. Every track's is a number of its own,
  given in the order the control first lists it and kept for as long as the player lives, never given to another track
  (as silo-roku names a subtitle by its plan's combined index), so it maps back to the track it was sent for also after
  a newer status went out. A subtitle's maps back to the track's own id, Off left out (no number turns subtitles off).
  An audio track has no id of its own, so its row stands for it (its place in the list, title, details, codec, channels
  and default), and the player's menu is then passed that track's ordinal. A track no longer in the player's list,
  another version's track in its place included, is ignored, so a number from an older list never picks another track.
- **What the status leaves out.** The session id, the poster and the overview, as Silo's Roku app leaves them out: no
  signed address belongs on this channel, and the phones look artwork up themselves from the content id. A movie's
  year is not sent as the episode line. A file played with `--play` shows as idle and takes no command: its name is
  nobody's business. Until a title's details are in, its status says "Loading", with its content id, as Silo's Roku
  app's does, so a phone that started it sees it at once.
- **When it changes.** `StateChanged` follows the properties the status is read from; the position alone is not among
  them, since the receiver's 500 ms tick carries it.

### Starting a title

A phone offers its server and profile (`handoff_offer`) and then sends `launch` (`RemoteReceiver.Launch.cs`, after
silo-roku's `AppSceneControl.bs` `controlOffer`, `controlReady` and `controlLaunch`, for the profile open on the
receiver only). docs/api-contract.md 15.6 has every answer and its text.

- **Only the PC's own profile.** An offer is ready at once when its profile is the one signed in on the PC, on the PC's
  own sign-in: nothing is asked of the server or the session, and the PC never changes server, account or profile for a
  phone (Stage C, borrowing the phone's sign-in, is not built). Another profile, another server, a Watch Party or a
  phone before its `hello` get a `handoff_cancel` that says why. The offer's addresses and token are dropped by the
  decoder, so nothing a phone names can be contacted; the profile id it names is its own claim, so the check is a
  courtesy rule, not a second boundary: the pairing key is that.
- **Readiness.** A ready offer is kept with its connection, with the profile it was for and the sign-in it was made
  under: the receiver follows `ISessionManager.Changed` for as long as it lives, and another state, server or profile
  (also the same one again later) voids every ready offer; a change that keeps all three (a token refreshed) does not.
  Readiness is one connection's alone, as on silo-roku: a newer ready offer voids the one before; a connection on its
  way out (replaced, closed to make room, let go) is asked about again first and readies nothing. The resume token is
  random, made once per connection, kept in memory only, and never read back.
- **The launch** runs on the UI thread, where the phone is asked about again (as for a command) and the checks go in
  silo-roku's order: a ready offer under the sign-in that is still the PC's, the launch's server (by id, or by the
  identity of the phone's `hello`), the PC's lock (`IPcLock`, the App's), a Watch Party (`WatchPartySession.IsInRoom`,
  the room page's and the player's own source), and a launch still opening. Then `RemoteReceiverPolicy.RequestFor` makes
  the `PlayRequest` (silo-roku's `launchIntent`: start over, `PlayRequest.At` the phone's position above 0, or resume; a
  version with its picks as a `PrePlayChoice`; picks without a version dropped; a content id that is not one Silo
  Server makes, 1 to 256 printable ASCII characters without the space and not `.` or `..`, refused), bound to the
  server entry and profile of the ready offer (`PlayRequest.OnlyFor`). `Launched` is raised with the phone's cleaned
  name and that request, and the player route opens it as a page's Play does, replacing what plays without asking. The
  server decides, under the PC's profile, what may play.
- **The sign-in, twice.** The receiver reads the session outside its gate and the playback reads it again as it starts,
  so a profile switched between the launch's checks and the start would otherwise play the phone's title for the new
  profile: `PlaybackStarter.PrepareAsync` refuses a bound request whose server or profile is no longer the session's,
  before it asks the server anything, and again once its reads are back, right before the start goes out with the
  profile read before them. The episode before or after that the player starts itself (its buttons, the
  phone's `play_next`, the next episode after the credits) is bound the same (`PlayRequest.BoundAs`); an On Deck pick
  is the viewer's own and is not. After a change of server the receiver still says the server before until its
  lifetime has caught up; an offer or a launch then is refused as "not ready", so no phone of that server is readied
  for the new one.
- **The status at once.** A phone gives up 30 seconds after its launch without its title in the status, and the player
  page takes a moment to open. So from the launch on the receiver's status shows the title loading (silo-roku's
  `state.loading`) until a player that attached after the launch shows it, and only such a player counts: the one
  before may show the same title, failed or playing. The launch is opening until that player shows the title no longer
  loading, or failed (the phone that launched it gets `launch_failed` with the player's message, as the status's `error`
  carries it: only one of Granary's own failure texts goes out, recognised in the language on screen and sent in English,
  `RemoteTexts.PlayerError`; anything else, a server's or an administrator's words among them, goes out as a fixed text),
  or closes after it
  showed the title, or `LaunchWait` (30 seconds, silo-roku's `CONTROL_LAUNCH_WAIT_MS`) passes on the receiver's
  `TimeProvider`; meanwhile another launch gets `launch_pending`.
- **The log** says "an offer to start a title is ready", "was refused (another profile)", "a launch opens the player",
  "a launch was refused (the PC is locked)" and the like, by connection number; never a profile, a title or a content id.

### Windows

The App implements the four ports in `Services/` (the listener, the advertiser, the address and the PC's lock) and
registers them in `App.ConfigureServices` before `AddGranaryCore`, whose do-nothing stand-ins they replace. `App.Launch` starts the receiver after the events
connection, and the main window's `Closed` waits `RemoteReceiver.StopBudget` (2 seconds) for its stop.

- **`LanAddressSource`** reads Windows' adapters (`NetworkInterface`) and chooses by `LanAddressRule`: of the adapters
  that are up and neither loopback nor a tunnel, a private IPv4 address (10/8, 172.16/12, 192.168/16) or a link-local one
  (169.254/16); first one on a wired or wireless adapter with an IPv4 default gateway (the home network), then one on
  another kind of adapter with a gateway (a VPN's, which Windows may list first), then the same two without a gateway (a
  static address; the virtual switches of Hyper-V and WSL, which Windows calls Ethernet, have none), and a link-local
  address only when nothing else is there; within each, the first listed. The adapter's IPv4 index goes along for the
  advertisement. Windows' interface metric would order them better still, but .NET does not read it. While the receiver follows it, it reads the adapters off the UI thread, once at the start and again at
  `NetworkChange.NetworkAddressChanged` (followed with the first handler and left with the last), and raises `Changed`
  only when the chosen address differs; `Current` answers what it read last, so the receiver's lifetime never waits on
  the adapters. The address is never logged.
- **`TcpRemoteListener`** is a `TcpListener` on that one address, IPv4 only and never `IPAddress.Any`, with a backlog of
  4, on the first port of the receiver's list that binds. It does not set `ExclusiveAddressUse`: for a socket bound to
  one address Windows answers a second bind the same with or without it (no process takes this address and port over),
  and with it the port could not be bound again until the connections it accepted had fully ended, so a quick switch
  off and on would move the remote off the port the phones were paired with. Its accept loop (`RemoteAcceptLoop`, apart from the socket so
  the tests run it without one) hands each connection over at once, with Nagle off, and never waits for it. A
  connection that fails as it is accepted is skipped, whatever a peer does, so no one on the network can stop the
  listener; failures back to back are waited out on the `TimeProvider`, from 50 ms doubling to at most a second, so
  none can make it spin either, and a run of them is logged once. Only a failure of the listening socket itself ends
  the loop: an error of its own, or a shortage of sockets or buffers that lasts 30 seconds from its own first failure,
  no connection getting through and at least 10 accepts in those 30 seconds failing for it (out of them for good); a
  peer's resets and broken connections never end it, however long they go on, nor start, keep or hide such a shortage,
  and a shortage now and then is none. It
  tells the start's `onFailed`, and the receiver stops (every phone told, the advertisement removed, the listener
  closed) and says `Failed`, so no port stays advertised that nobody answers. It does not start again by itself, only
  at the next change of the switch, the session, the PC's address or the key.
  `StopAsync` stops the loop and closes the listener and waits for nothing: neither a pending accept nor a connection
  handed over. A connection (`AcceptedConnection`) ends its sending first when it is disposed (`shutdown` with
  `SD_SEND`), then closes its socket itself, not only its stream, so a read or write in flight ends at once. Closed with
  bytes from the phone still unread, a socket would reset the connection and drop the `close` frame not sent yet; ended
  first, what was written leaves before the end. Neither waits for the phone. Whatever fails after an accept (a peer
  that connected and reset at once) closes that socket at once rather than leaving it to the finalizer.
- **`DnssdServiceAdvertiser`** registers with Windows' own DNS-SD (`DnsServiceConstructInstance`,
  `DnsServiceRegister`, `DnsServiceDeRegister` and `DnsServiceFreeInstance` from `dnsapi.dll`, `Interop/DnsService.cs`),
  over mDNS (`unicastEnabled` false) on the adapter of the chosen address. Windows' DNS client answers the queries, so
  Granary opens no UDP socket, and the registration ends with the process at the latest. Not a WinRT registration,
  which is tied to a WinRT socket listener, and not an mDNS library, which would bind UDP 5353 beside Windows' own
  responder and add a dependency. The API cannot change a registration: a new TXT value (`playing`, `kid`, the
  server) is a removal and a new registration, and replacing one waits up to 2 seconds for Windows to confirm the
  removal. A registration waits up to 5 seconds for Windows' word; without it, it counts as not advertised, and the next
  registration or removal first asks Windows to take it back and waits its 2 seconds, so two of one name do not overlap.
  A registration whose removal Windows does not take, answered or not, stays the current one and is asked again at the
  next removal or registration; a new one is not made beside it, so the receiver counts as not advertised. It is kept
  so for at most three refusals, or until a refusal half a minute after the first (`DnssdRefusals`): Windows may never
  take it (an adapter gone with a network change, a request it no longer knows, an answer that never comes), and kept
  for good it would leave the PC unadvertised while Granary runs. Then it is given up, its memory kept, and a new one is
  made, so two of one name may overlap, until Granary closes at the latest. The receiver asks again 30 seconds after
  a registration Windows did not take, so this happens without another change. Microsoft's page for
  `DnsServiceDeRegister` names no particular codes; `ERROR_NOT_FOUND` and `ERROR_INVALID_PARAMETER`, Windows' general
  words for a request it does not know or will not take, give it up at once. One not answered yet is watched for 30
  seconds more: a late success is removed then, while it is still the current one or was given up. Each
  registration owns its native memory (the names, the TXT pairs, the address, the instance Windows built and the
  request); the request stays at one address until
  Windows confirmed the registration's end, since removing takes the same request, and all of it is freed a moment
  after that. Memory Windows might still read is never freed. The completion callback is a static
  `UnmanagedCallersOnly` function, so no delegate can be collected under Windows; its context is a registration's
  number, so a late call finds nothing; it catches everything, frees an instance Windows hands it that is not the
  registration's own (the callback's to free, Microsoft's page says), and only completes a task. The registration keeps
  its instance's address after freeing it, so a call that found the registration just before cannot free it again. A
  word says nothing of whether it is about the registration or its removal, and may come before `DnsServiceDeRegister`
  returns, so one that comes while a removal is asked for is held (`DnssdAnswers`) until Windows says whether it took
  the removal: taken, it is the removal's; not taken, it is the registration's own, so a registration that went through
  just then is known to have. Taken for a registration answered before, every word is the removal's. Taken for one
  not answered yet, a word is either, and Microsoft's pages do not say in which order the two come: one stays
  undecided until a second comes (then the first is the registration's, the second the removal's), or counts as the
  removal's once the 2 seconds' wait for it ends. Such a registration is never freed, so no memory is freed on a guess.
  Only status numbers are logged.
- **The firewall.** The first time the switch is on and Granary listens, Windows may ask to let Granary through its
  firewall; the switch's description says so beforehand. Granary installs per user without administrator rights, so
  it cannot add the rule itself, and it does not read the firewall's rules. If the prompt was refused, phones still see
  the PC but cannot connect, which Granary cannot tell from its socket; the Connect a Phone panel always shows where to
  allow it.
- None of the first three has a test that touches the network: the accept loop, a connection's end and the address rule
  are tested apart from the socket and the adapters (`RemoteAcceptLoopTests`, `LanAddressRuleTests`); binding, the
  adapters and the DNS-SD calls are read by hand.
- **`WindowsPcLock`** (`IPcLock`) says whether Windows is locked, so a phone starts no title on a locked PC while it
  still controls what plays. `App.Launch` has it ask Windows for the session's notices for the main window
  (`WTSRegisterSessionNotification`, this session only) and takes them back as the window closes; their
  `WM_WTSSESSION_CHANGE` comes through the window's message hook (`WindowMessageHook.SessionChanged`). A PC still locked
  as Granary starts with Windows sends no notice, so the session's state is read once as the notices begin
  (`WTSQuerySessionInformationW` with `WTSSessionInfoEx`: `SessionFlags` `WTS_SESSIONSTATE_LOCK`, freed with
  `WTSFreeMemory`), and read again at a connect. A lock or a disconnect (console or remote: nobody sits at the session,
  and whoever connects again signs in first) counts as locked, an unlock as unlocked (`SessionLockState`, tested apart
  from Windows in `SessionLockStateTests`). It fails closed: should Windows not take the window for the notices, the
  session is read at each launch, and what Windows cannot say counts as locked, asked again at the next launch. The same
  once the window has closed and the notices ended: what they said last is not trusted any more. It reads
  only whether the session is locked and connected, and logs only "The PC locked" and "The PC unlocked". Core's `NoPcLock` is never locked. It depends on no window: the window depends on the receiver, which
  depends on the lock.
- **The "Starting" notice, and the window left where it is.** The receiver raises `Launched` with the phone's name and
  the request just before it opens the player; the window keeps it and, when it makes the player for that very request
  (it may wait for the player before to unload), calls `PlayerViewModel.NoteStartedFromPhone`. A phone's title changes
  nothing about where the window is: when the window is not in front (not the focused window: minimized, behind others,
  or visible but unfocused), no presenter is set or left on its way, since that would restore or raise it. The player
  before leaves without leaving the mini view, a trailer's own full screen becomes the title's, `PlayerPage.Start` does
  not set full screen, and the page goes full screen at the window's next `Activated` instead (`WindowCameToFront`),
  unless it became the bar or the mini view; a player left before that saves no full screen choice. An `Activated` that
  came while the player before unloaded, with no player to hear of it, is passed on as the new page starts: the window
  is in front by then. `Expand` only lays
  the player out inside the window. The player shows "Starting {title}" and "From {phone}" in its
  notice card for four seconds once the title's name is known, and only for that request.

## Windows App SDK

The App is unpackaged and self-contained (`WindowsPackageType=None`, `WindowsAppSDKSelfContained=true`): the Windows
App SDK's runtime files ship beside `Granary.exe`, and the app needs neither an installed Windows App Runtime nor the
bootstrapper. A self-contained build ships every part it references, so Granary references the parts it uses instead
of the `Microsoft.WindowsAppSDK` metapackage:

| Package | What Granary uses it for |
|---|---|
| `Microsoft.WindowsAppSDK.WinUI` | WinUI 3, its XAML compiler, and through it `Microsoft.Web.WebView2` for the trailers and plugins' pages |
| `Microsoft.WindowsAppSDK.InteractiveExperiences` | `Microsoft.UI.Composition`, `.Input`, `.Windowing` and `.Dispatching`, which WinUI is built on |
| `Microsoft.WindowsAppSDK.Foundation` | MRT Core for the app's resources (`Granary.pri`), the file pickers (`Microsoft.Windows.Storage.Pickers`), and the start-up that lets the app find the parts' classes without a package (undocked reg-free WinRT) |
| `Microsoft.WindowsAppSDK.Base` | The self-contained build: it copies each referenced part's runtime files and lists their classes in the app manifest. Nothing of it ships |

Left out, and so not shipped: AI, ML (DirectML, ONNX Runtime), DWriteCore (WinUI draws text with the system's
DirectWrite), Widgets, Search, and `Microsoft.WindowsAppSDK.Runtime`, whose framework packages only a
framework-dependent app installs. That keeps 67 files and about 60 MB out of the build. The versions in
`Directory.Packages.props` are the set one metapackage release pins in its `.nuspec`, and they move together (Dependabot
proposes them in one pull request). Using another part, for example the AI APIs, means adding its package; until then
its classes are missing at runtime ("class not registered"). Licenses and published source: THIRD_PARTY_NOTICES.md.

## Native dependency

`libmpv-2.dll` is the official mpv CI build (LGPL variant), pinned with its SHA-256 in
`native.lock.json` and fetched by `scripts/fetch-native.ps1` into `native/libmpv/` (not committed). The
upstream asset is replaced on every mpv master update, so a release must mirror the pinned archive. The pinned
asset has already been replaced upstream (its URL answers 404): until the pin points at a mirror, pass the pinned
archive with `./scripts/fetch-native.ps1 -ZipPath <zip>`, which still checks its SHA-256.
Licensing is in [THIRD_PARTY_NOTICES.md](../THIRD_PARTY_NOTICES.md).

## Decisions

| Decision | Reason |
|---|---|
| Native API `/api/v2` only | `/api/v1` is a frozen alpha bridge being retired; both reference clients are v2-only. |
| mpv composition mode on a `SwapChainPanel` | XAML over video, stable mpv line, least app code, no frame drops in the spike. |
| Own P/Invoke layer for libmpv | About 25 functions are needed; existing .NET bindings are unmaintained or lack the composition and D3D11 APIs. `LibraryImport` is trim- and AOT-safe. |
| LGPL libmpv build | 30 MB smaller than the GPL build and passed the same spike tests; Granary needs no GPL-only mpv feature. |
| The viewer's mpv.conf read by mpv itself, Granary's options in the `pseudo-gui` profile | mpv's syntax and `~~/` need mpv's own loader, which applies the file inside `mpv_initialize`; that profile is the one order libmpv offers that puts Granary's options after the file and before mpv acts on them. |
| Header-authenticated media (`header_authenticated_media_v1`) | No tokens in URLs or logs; same mode as the Apple client. |
| DPAPI file for tokens | The Credential Locker roams with the Microsoft account and is capped per app. |
| Session state derived from registry and credentials | One source of truth; handler-initiated sign-outs and user actions take the same path to the UI. |
| xUnit v3 with built-in asserts, no mocking library | FluentAssertions 8 is commercially licensed; fakes are small hand-written classes. |
| Trailers in YouTube's embedded player in WebView2 | YouTube's terms allow its player only; mpv or yt-dlp would break them. The web plays them the same way. |
| Plugins' pages in WebView2 | They are web pages for a browser that holds the launch cookie; Silo offers native clients no other form of them. |
| Central package management, warnings as errors | One place for versions; analyzers (including AOT/trim and platform checks) are enforced. |
| Windows App SDK parts instead of the metapackage | A self-contained app ships every part it references; the AI, ML, DWriteCore, Widgets and Search parts are about 60 MB Granary never calls. |

## Building and testing

```powershell
./scripts/fetch-native.ps1
dotnet build Granary.slnx
dotnet test --solution Granary.slnx
dotnet run --project src/Granary.App -- --play native/testmedia/sdr.mkv
```

Tests run on Microsoft Testing Platform (`global.json`). libmpv integration tests skip themselves when
`libmpv-2.dll` is missing. Coverage: `dotnet test --solution Granary.slnx --coverage
--coverage-settings tests/coverage.config` (generated code excluded).

Running the app for a test or a second instance: set `GRANARY_DATA_DIR` to an empty folder, so servers,
secrets, device id and logs stay out of the user's own `%LOCALAPPDATA%\Granary`.

Two scripts help with checks the unit tests cannot make:

- `scripts/capture-window.ps1` saves a screenshot of the app window, even when it is covered.
- `scripts/capture-debug-output.ps1` records `OutputDebugString`. A `XamlParseException` at runtime
  carries no detail; WinUI names the failing resource or element there.

XAML that compiles can still fail when a page is created (for example a `StaticResource` that only
exists inside WinUI's own templates), so every new page is opened once in the running app.
