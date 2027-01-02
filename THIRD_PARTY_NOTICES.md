# Third-party notices

Granary is licensed under `AGPL-3.0-or-later`. This file lists the third-party components it uses
or distributes, their licenses, and where their source code is available. It is updated whenever a
dependency changes.

## libmpv (bundled native library)

| | |
|---|---|
| Component | libmpv (`libmpv-2.dll`), part of mpv |
| Version | `v0.42.0-dev-g6a9819831` (mpv commit `6a9819831`), FFmpeg `git-2026-11-29-bfce5ca` |
| Variant | **LGPL** (`-Dgpl=false`) |
| Origin | Official mpv CI build, release `git-release` of `mpv-player/mpv`, asset `libmpv-v0.42.0-dev-g6a9819831-46259886005-x86_64-w64-mingw32-lgpl.zip`, SHA-256 `ad1eb1015daaf7b2052671d5ea2e96f08ca4b6cd36420f98b35f421ff74ee585` (pinned in `native.lock.json`). Mirrored unchanged as the prerelease `deps-libmpv-v0.42.0-dev-g6a9819831-46259886005` of Granary's repository, since upstream replaces that asset on every mpv master update |
| Build | `ci/build-mingw64-full.sh` in the BtbN `win64-lgpl` FFmpeg build container; `-Dlibmpv=true -Dgpl=false`, dependencies linked statically |
| License | mpv: LGPL-2.1-or-later (`-Dgpl=false`); FFmpeg and its libraries in the BtbN LGPL variant are LGPL or more permissive. The library ships with its `LICENSE.LGPL`. |
| Enabled mpv dependencies | From `mpv-configuration`: LuaJIT, MuJS, lcms2, libbluray, libcurl, shaderc, SPIRV-Cross, Vulkan, zimg, VapourSynth, AMF, libsixel, plus libass and libplacebo. The complete per-library list follows the BtbN `win64-lgpl` recipe and is generated before the first release. |
| Source | mpv: <https://github.com/mpv-player/mpv> (commit `6a9819831`). FFmpeg: <https://git.ffmpeg.org/ffmpeg.git> (commit `bfce5ca`). Build recipe: <https://github.com/BtbN/FFmpeg-Builds>. The mpv and FFmpeg sources at those commits are offered beside the library in the same mirror release (`mpv-6a9819831.tar.gz`, `ffmpeg-bfce5ca.tar.gz`) |

Granary loads the library dynamically (`libmpv-2.dll` next to the executable), so users can replace it
as the LGPL requires. Distributing builds requires offering the corresponding source, so the exact
archive Granary ships and its sources live in the mirror release above, because the upstream asset is
replaced on every mpv master update.

The Phase 1 spike also ran the GPL variant of the same build (GPL-3.0-or-later, compatible with
AGPL-3.0-or-later via GPLv3/AGPLv3 section 13). Granary ships the LGPL variant: it is 30 MB smaller
and passed the same tests.

## .NET packages

Licenses as declared in each package's `.nuspec`:

| Package | Version | License | Used by |
|---|---|---|---|
| Microsoft.WindowsAppSDK.WinUI | 2.7.2 | Microsoft Software License Terms (`license.txt` in the package) | App (WinUI 3 and its XAML compiler); its runtime files are redistributed because the app is self-contained |
| Microsoft.WindowsAppSDK.InteractiveExperiences | 2.7.2 | Microsoft Software License Terms (`license.txt` in the package) | App (composition, input, windowing, the DispatcherQueue); its runtime files are redistributed |
| Microsoft.WindowsAppSDK.Foundation | 2.7.2 | Microsoft Software License Terms (`license.txt` in the package) | App (MRT Core resources, file pickers, the self-contained start-up); its runtime files are redistributed |
| Microsoft.WindowsAppSDK.Base | 2.7.2 | Microsoft Software License Terms (`license.txt` in the package) | Build only: the MSBuild files of the self-contained build; nothing of it ships |
| Microsoft.Web.WebView2 | 1.0.3719.77 | BSD-3-Clause, © Microsoft Corporation (`LICENSE.txt` in the package; its `NOTICE.txt` lists the components it holds) | App (trailers and plugins' pages, docs/architecture.md); comes with Microsoft.WindowsAppSDK.WinUI rather than as a package reference of Granary's. `WebView2Loader.dll` and `Microsoft.Web.WebView2.Core*.dll` ship with every build |
| CommunityToolkit.Mvvm | 8.4.2 | MIT | Core |
| DiscordRichPresence | 1.6.1.70 | MIT, © Lachee (<https://github.com/Lachee/discord-rpc-csharp>) | App (the Discord status, docs/architecture.md); `DiscordRPC.dll` ships with every build |
| Newtonsoft.Json | 13.0.1 | MIT, © James Newton-King (<https://github.com/JamesNK/Newtonsoft.Json>) | App, through DiscordRichPresence, which writes Discord's messages with it; `Newtonsoft.Json.dll` ships with every build |
| QRCoder | 1.10.0 | MIT, © Raffael Herrmann, Shane Krueger (<https://github.com/Shane32/QRCoder>) | App (QR codes for device sign-in and Connect a Phone) |
| System.Drawing.Common | 8.0.34 | MIT, © .NET Foundation and Contributors (<https://github.com/dotnet/winforms>) | App, through QRCoder; `System.Drawing.Common.dll` ships with every build |
| Microsoft.Win32.SystemEvents | 8.0.0 | MIT, © .NET Foundation and Contributors (<https://github.com/dotnet/runtime>) | App, through System.Drawing.Common; `Microsoft.Win32.SystemEvents.dll` ships with every build |
| SharpCompress | 0.50.12 | MIT, © Adam Hathcock | Core (in-memory CBR comic pages) |
| Velopack | 1.2.161 | MIT | App (setup and updates, docs/release.md); its setup, updater and launcher (`Setup.exe`, `Update.exe`) ship with every release |
| Microsoft.Extensions.DependencyInjection(.Abstractions), .Http, .Logging(.Abstractions), and through them .Configuration, .Diagnostics, .Options, .Primitives and System.Diagnostics.DiagnosticSource | 11.0.1 | MIT | Core, Player, App |
| System.Security.Cryptography.ProtectedData | 11.0.1 | MIT | Core |
| xunit.v3 | 4.0.4 | Apache-2.0 | Tests only |
| Microsoft.Testing.Extensions.CodeCoverage | 18.12.0 | Microsoft .NET Library License (`License.txt`) | Tests only, not distributed |
| Vortice.Direct3D11, Vortice.DXGI | 3.9.0 | MIT | Tests and spike only, not distributed |

The WebView2 runtime that trailers and plugins' pages show in is not shipped: Granary uses the Evergreen runtime that
comes with Windows, as part of the operating system. Where it is missing, a trailer offers "Open on YouTube" and a
plugin's page does not open. Only the SDK's loader and projection
above ship with Granary.

The four `Microsoft.WindowsAppSDK.*` packages are parts of the Windows App SDK 2.7.2, at the versions its metapackage
`Microsoft.WindowsAppSDK` pins. Granary references them instead of the metapackage, so the other parts do not ship: AI
(`Microsoft.Windows.AI.*`, `Microsoft.Graphics.Imaging`), ML (DirectML, ONNX Runtime), DWriteCore, Widgets, Search, and
the Runtime package of framework-dependent apps. Each part's `license.txt` is the same text, the Microsoft Software
License Terms for the Windows App SDK; it allows redistributing the files the packages place beside the app, also in a
self-contained app. Microsoft publishes the source of each release under MIT: WinUI's at
<https://github.com/microsoft/microsoft-ui-xaml> (tag `winui3/release/<version>`, here `winui3/release/2.7.2`) and
Foundation's at <https://github.com/microsoft/WindowsAppSDK> (tag `v<version>`, here `v2.7.2`). WinUI's own build files
at that tag (`src/eng/versions.props`, `src/eng/productmetadata.props`) take some binaries in prebuilt from outside
that source, and they ship with Granary too: all of InteractiveExperiences (`CoreMessagingXP.dll`, `dcompi.dll`,
`dwmcorei.dll`, `DwmSceneI.dll`, `marshal.dll`, `Microsoft.DirectManipulation.dll`, `Microsoft.Graphics.Display.dll`,
`Microsoft.InputStateManager.dll`, `Microsoft.Internal.FrameworkUdk.dll`, `Microsoft.UI.Composition.OSSupport.dll`,
`Microsoft.UI.Designer.dll`, `Microsoft.UI.dll`, `Microsoft.UI.Input.dll`, `Microsoft.UI.Windowing.Core.dll`,
`Microsoft.UI.Windowing.dll`, `wuceffectsi.dll`), and WinUI's `Microsoft.UI.Xaml.Internal.dll` and `WinUIEdit.dll`,
which those files take from a package of Microsoft's own, `Microsoft.Internal.WinUIDetails`.

Licensing: the Windows App SDK is a Platform Library in the sense of the platform library exception, an additional
permission under section 7 of the AGPL that lets Granary combine its code with it and ship the result. Granary's
contributors grant it for their code in [PLATFORM-EXCEPTION.md](PLATFORM-EXCEPTION.md). The parts adapted from Silo carry
Silo's own permission, in the `PLATFORM-EXCEPTION.md` of each Silo repository: Silo Media L.L.C. grants it for the code
it holds copyright in, and Silo's contributors for their contributions, as that file sets out (see Silo below). Granary's
Corresponding Source therefore need not include the Windows App SDK's source.

## .NET runtime and the Windows projection

Granary is self-contained, so these ship with every build without being package references of its own. The .NET SDK that
builds a release picks their exact versions: `Granary.deps.json` beside the app names them.

| Component | Version | License | Used by |
|---|---|---|---|
| .NET runtime and its libraries (`Microsoft.NETCore.App`) | 10.0, the patch in `Granary.deps.json` | MIT, © .NET Foundation and Contributors (<https://github.com/dotnet/runtime>; its `THIRD-PARTY-NOTICES.TXT` lists the components it holds), but for `coreclr.dll` and `Microsoft.DiaSymReader.Native.amd64.dll`: [.NET Library License](https://dotnet.microsoft.com/dotnet_library_license.htm) | Core, Player, App |
| Windows SDK projection (`Microsoft.Windows.SDK.NET.Ref`) | 10.0.22621, the revision in `Granary.deps.json` | [Windows SDK License](https://aka.ms/WinSDKLicenseURL), © Microsoft Corporation; its `WinRT.Runtime.dll` is C#/WinRT (<https://github.com/microsoft/CsWinRT>, MIT) | App (Windows' own APIs); `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll` ship |

Which files of .NET on Windows are not under MIT is in Microsoft's
[license information](https://github.com/dotnet/core/blob/main/license-information-windows.md). Like the Windows App SDK
above, those files and the projection are Platform Libraries in the sense of
[PLATFORM-EXCEPTION.md](PLATFORM-EXCEPTION.md).

## SharpCompress

<https://github.com/adamhathcock/sharpcompress>

The MIT License (MIT)

Copyright (c) 2014  Adam Hathcock

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in
all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
THE SOFTWARE.

## Plus Jakarta Sans (bundled font)

| | |
|---|---|
| Component | Plus Jakarta Sans, the typeface of Silo's web client |
| Version | 2.7.1, static TTF files: Regular, Italic, Medium, SemiBold, Bold, ExtraBold |
| Origin | Release archive `PlusJakartaSans-2.7.1.zip` of <https://github.com/tokotype/PlusJakartaSans>, SHA-256 `4bfc5cdf97d750423bb3d1d40ed8e529bc92288924d9c65e18ff486acefac66c` |
| License | SIL Open Font License 1.1; the license ships next to the fonts (`src/Granary.App/Assets/Fonts/OFL.txt`). The OFL allows bundling the fonts with software under any license. |
| Website | `site/fonts/plus-jakarta-sans.woff2`, the variable font's Latin subset from the npm package `@fontsource-variable/plus-jakarta-sans` 6.0.2, with its license next to it |

## ThumbHash decoder

| | |
|---|---|
| Component | ThumbHash, the placeholder format of the server's artwork (`*_thumbhash`) |
| Origin | `src/Granary.Core/Artwork/ThumbHash.cs` is a C# port of the reference decoder `thumbHashToRGBA` of <https://github.com/evanw/thumbhash>; only the decode path is kept, with size checks added |
| License | MIT, Copyright (c) 2023 Evan Wallace; the license text follows |

```text
Copyright (c) 2023 Evan Wallace

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Lucide (icons)

The icons of the player and the admin pages (`src/Granary.App/Controls/HudIcons.cs` and `HudIcons.Admin.cs`) are Lucide's, as in
Silo's web, each stroke turned into its outline.

| | |
|---|---|
| Component | Lucide |
| Version | 0.576.0 |
| Origin | <https://github.com/lucide-icons/lucide> |
| License | ISC; parts from Feather, MIT |

```text
ISC License

Copyright (c) for portions of Lucide are held by Cole Bemis 2013-2026 as part of Feather (MIT). All other copyright (c) for Lucide are held by Lucide Contributors 2026.

Permission to use, copy, modify, and/or distribute this software for any
purpose with or without fee is hereby granted, provided that the above
copyright notice and this permission notice appear in all copies.

THE SOFTWARE IS PROVIDED "AS IS" AND THE AUTHOR DISCLAIMS ALL WARRANTIES
WITH REGARD TO THIS SOFTWARE INCLUDING ALL IMPLIED WARRANTIES OF
MERCHANTABILITY AND FITNESS. IN NO EVENT SHALL THE AUTHOR BE LIABLE FOR
ANY SPECIAL, DIRECT, INDIRECT, OR CONSEQUENTIAL DAMAGES OR ANY DAMAGES
WHATSOEVER RESULTING FROM LOSS OF USE, DATA OR PROFITS, WHETHER IN AN
ACTION OF CONTRACT, NEGLIGENCE OR OTHER TORTIOUS ACTION, ARISING OUT OF
OR IN CONNECTION WITH THE USE OR PERFORMANCE OF THIS SOFTWARE.

---

The MIT License (MIT) (for portions derived from Feather)

Copyright (c) 2013-2026 Cole Bemis

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Silo

Granary talks to Silo Server over its native API. It rebuilds the features of Silo's own clients, and
parts of it are adapted from them: behaviour, interface texts, layouts and code of Silo's web client
(`web/` of <https://github.com/Silo-Server/silo-server>), its Android app
(<https://github.com/Silo-Server/silo-android>) and its Apple app
(<https://github.com/Silo-Server/silo-apple>), translated to C# and XAML and changed for Windows since
2026. Those repositories are Copyright (C) 2026 Silo Media L.L.C. and contributors and licensed under
AGPL-3.0-or-later with Silo's platform library exception, as Granary is: the `PLATFORM-EXCEPTION.md` in each of
those repositories lets their code be combined with platform SDKs such as the Windows App SDK, and the result
shipped.

"Silo", the Silo logo and the Silo wordmark are trademarks of Silo Media L.L.C. and are not covered by
the AGPL (their `TRADEMARK.md`). Granary uses its own name and logo; the one Silo asset it includes, the
unmodified Silo mark, only refers to Silo (`src/Granary.App/Assets/Brand/NOTICE.txt`). Granary is an
independent client and not an official Silo product.

### Translations of Silo's web client

`src/Granary.Core/Texts/Catalogs/web/<tag>.json` hold interface texts of Silo's web client in English and 38
translations, as Silo publishes them for its web client. They are not translations Silo made for Granary.

| | |
|---|---|
| Source | `web/src/locales/<tag>.json` of <https://github.com/Silo-Server/silo-server> |
| Commit | `1f43696fd22d94ada6df81fa0697b0e57ec34cc7` (2027-01-01), with each file's SHA-256 pinned in `texts.lock.json` |
| Languages | `en`, `es`, `de`, `fr`, `pt-BR`, `pt-PT`, `nl`, `it`, `pl`, `tr`, `sv`, `da`, `nb`, `fi`, `cs`, `hr`, `hu`, `ro`, `sk`, `sl`, `ca`, `lt`, `lv`, `et`, `id`, `ms`, `vi`, `el`, `bg`, `ru`, `uk`, `hi`, `th`, `ja`, `ko`, `zh-Hans`, `zh-Hant`, `ar`, `he` |
| Changes | Trimmed to the keys Granary uses (`src/Granary.Core/Texts/Catalogs/web-keys.txt`); each message is unchanged |
| Copyright | Copyright (C) 2026 Silo Media L.L.C. and contributors |
| License | AGPL-3.0-or-later with Silo's platform library exception (`PLATFORM-EXCEPTION.md` of silo-server), as Granary is |

## TMDB logo

`src/Granary.App/Assets/Ratings/tmdb-logo.svg` is TMDB's approved logo from
<https://www.themoviedb.org/about/logos-attribution>, as Silo's web client ships it, its look unmodified (its gradient
is set as an attribute rather than through a stylesheet, which Windows' SVG renderer does not read). It is TMDB's trademark and not
covered by Granary's license. Granary shows it only beside a TMDB score, as TMDB's terms allow
(`src/Granary.App/Assets/Ratings/NOTICE.txt`). Granary uses TMDB's data through your Silo server and is not endorsed
or certified by TMDB.
