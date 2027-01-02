# UI design: the Silo look

Granary looks like Silo's web client, not like a stock Windows app (decided 2026-10-24). The values
below were read from the web client of a Silo server. Light mode is not offered: Silo itself is dark.
Window chrome stays Windows: caption buttons, keyboard and focus behaviour, accessibility.

## Tokens (`src/Granary.App/Themes/Silo.xaml`)

| Token | Value | Use |
|---|---|---|
| `SiloBackgroundBrush` | `#0E0E10` | Window, pages, sidebar |
| `SiloSurfaceBrush` | `#161619` | Card and artwork placeholders, inputs |
| `SiloSurfaceRaisedBrush` | `#1C1C20` | Hover and selected surfaces |
| `SiloBorderBrush` | `#242428` at 70 % | Dividers, outlines |

The greys are a step darker than the web's (`#141417`, `#1C1C20`, `#232328`, `#2A2A2F`), as the user asked for a darker
app; the steps between them stay the web's. Gradients that fade to the page name `SiloBackgroundColor` rather than repeat it.
| `SiloForegroundBrush` | `#E8E8EC` | Text |
| `SiloMutedBrush` | `#A4A4AE` | Secondary text, overlines, section labels |
| `SiloPrimaryBrush` | The server's accent, or without one `#E8E8EC` | The only accent: Play, progress, selection, focus, as the web's `primary`, `ring` and `sidebar-primary`. The server's branding accent replaces it, as on the web (`ServerAccent`, `AccentPainter`); without one it is Cinema Dark's own near-white primary, as the web's. Its shades (`SiloPrimaryHoverBrush` at 90 % over the page, as the web's `hover:bg-primary/90`, `SiloPrimaryPressedBrush` at 80 %), tints (`SiloPrimaryTint10/15/20/40/60/75Brush`), labels (`SiloOnPrimaryBrush`, `SiloOnPrimaryBadgeBrush`: `#141417` on a light accent, white on a dark one) and the sign-in glow follow it. |
| `SiloDestructiveBrush` | `#EF4444` | The web's `destructive`: errors, and actions that delete or end something. Never the accent: it stays red whatever the server's accent. |
| `SiloBadgeBackgroundBrush` / `SiloBadgeBorderBrush` | `#14141E` at 70 % / white at 15 % | Pills on artwork |
| `SiloAttentionBrush` / `SiloAttentionDotBrush` | `#FCD34D` / `#FBBF24` | A watchlist title TMDB lost: its caption, the tab's dot |
| `SiloCardCornerRadius` | 16 | Cards, artwork, sidebar items |
| `SiloPillCornerRadius` | 999 | Badges, chips, buttons |

The Fluent theme brushes (accent, text fills, page and navigation backgrounds) point at these values,
so stock controls fit without per-page styling.

Typeface: Plus Jakarta Sans (SIL OFL 1.1), one file per weight in `Assets/Fonts`. XAML only loads the
face of the file it names, so use the `SiloFont<Weight>` resources together with the matching
`FontWeight`; never fake a weight on the regular face.

| Style | Font | Use |
|---|---|---|
| `SiloDisplayTextStyle` | 56 / ExtraBold / tight | Search's empty page ("Search", 60 px) |
| `SiloPageTitleTextStyle` | 32 / Bold, −0.035 em | Page titles (`PageHeader`) |
| `SiloPageSubtitleTextStyle` | 14 / Regular, line height 23, muted, 620 px at most | The line under a page title |
| `SiloRowTitleTextStyle` | 20 / SemiBold | Row titles ("Continue Watching") |
| `SiloBodyTextStyle` | 15 / Regular, line height 26 | Overviews |
| `SiloCardTitleTextStyle` | 14 / SemiBold, one line | Card titles |
| `SiloOverlineTextStyle` | 11 / Medium, spaced, muted | Card subtitles ("2021 · SERIES"); text arrives upper-cased |
| `SiloSectionLabelTextStyle` | 11 / SemiBold, wide spacing, muted | "LIBRARIES", "EXPLORE ALL", breadcrumbs |
| `SiloCaptionTextStyle` | 12 / Medium, muted | Third lines, meta text |
| `SiloBadgeTextStyle` | 10 / SemiBold, white | Badge text |

Buttons: `SiloPrimaryButtonStyle` (accent pill: Play, Resume), `SiloSecondaryButtonStyle` (dark pill:
Mark watched), `SiloIconButtonStyle` (round: favourite, more), `SiloLinkButtonStyle` ("EXPLORE ALL"). The title bar's
own buttons are drawn as Windows' caption buttons: `SiloTitleBarButtonStyle` (Full screen) and
`SiloTitleBarCloseButtonStyle` (Close in full screen, red under the pointer).
Chips: `SiloChipStyle` with `SiloChipTextStyle` (year, rating, runtime: the web's `metadata-badge`, a pill 26 high, the foreground at
8 %, 11.2 px semibold capitals), and `SiloAccentChipStyle` with `SiloAccentChipTextStyle` for one of them in the accent, a series'
status; `FactChips` lays them out, 8 apart and wrapping. `SiloQualityBadgeStyle`
with `SiloQualityBadgeTextStyle` is the web's `QualityBadges` look for a file's quality ("1080P", "DD+ ATMOS"): the accent
at 20 % round the accent at 10 %, radius 8, 8 px in and about 22 high, 11 px semibold capitals in the accent.

The player draws on the picture, not on these surfaces: `SiloPlayer*` brushes (white text, scrims, the
seek track), `SiloPlayerPlayButtonStyle` (accent disc), `SiloPlayerDiscButtonStyle` (glass disc: back,
skips), `SiloPlayerIconButtonStyle` (bare icon: mute, full screen) and `SiloPlayerTextButtonStyle`.

## Components (`src/Granary.App/Controls`)

- `MediaCardView` draws one `MediaCard` (`Granary.Core.ViewModels.Cards`): 2:3 poster or 16:9
  landscape artwork with radius 16, the profile's badges in three corners and on both sides, the card's own status ("NEW", "APPROVED")
  top right, a 3 px progress bar in the accent, then title, subtitle and an optional caption. The top right corner itself
  is the watch status's, as the web's `WatchStatusBadge` (silo-server `docs/architecture/card-overlays.md`): on the poster
  of a matched title (library grids and rows, Home's rows, search, a person's titles, a box set's films, More Like This;
  not a manga's, whose card has its own counts) and on a season's poster, a watched one has the watched mark, an
  emerald circle (`#10B981`, white 35 % edge) with a black check (white on that green is under 3:1), and a series or
  season that is started but not finished the episodes left in its place (`user_state.watched_count` and
  `unplayed_count`, a season's from its rollup: a pill, black 65 % with a white 20 % edge, the number Bold;
  read as "4 episodes left"); one not begun has neither, so a library of new shows is not covered in numbers, unless the
  profile turned on "Episode counts on unstarted shows" (Settings → Navigation & Cards → Badges;
  `ui.card_unstarted_episode_counts`), which shows all its episodes in the same pill. The status shows whether or not
  badges are on; a wide card (Continue Watching, Next Up) and an episode's still have
  the mark alone, never a count. Its sizes follow the artwork within bounds (`WatchStatusLook`), whatever the badges'
  scale: the mark 16–20 px on a poster (11 % of its width) and 18–24 px on a wide card (12.5 % of its height), the check
  70 % of it; the pill 20–24 px high (14 % of the width) with 11–13 px digits (8.5 %); 5–9 px from the edges (4.5 % of the
  shorter side); all of it larger with Windows' text size, up to 1.35 times. The badges top left end 3 px before it, and
  the card's own status stands under it. A mark set from a card's menu shows at once and takes the title's count away on every card of it,
  whether the server answered or not: the mark changes every episode there, and a stale "N left" must not stand beside
  the new state (as the Android app zeroes both counts on such a mark). A card does not say when it was read, so the
  title counts again with the next session or profile, not before. In a row or grid
  the lines under the artwork follow the profile's caption choice ([poster size and caption](api-contract.md#662-poster-size-and-caption)):
  all of them, the title only, or none (then nothing under the artwork, not even its 11 px gap); a card elsewhere (an
  episode on a title's page) keeps them all, as the web's. A Continue Watching or Next Up card for the first episode of a
  season that has just begun (`season_premiere` in its `badges`, api-contract 7.2) says "NEW SEASON" after its time left,
  as the web's `ContinueWatchingCard`: a pill 6 px after the text, 10 px semibold capitals in the accent on the accent at
  20 %, edged with it at 40 % (`MediaCard.CaptionBadge`). On a Next Up card it takes the place of "Next Episode" (the web's text). It is
  one of the caption's details, so the title-only and no-caption choices hide it with the time left. Poster cards never
  show it, as the web's `SectionItemCard` and catalog pages, nor does the player's On Deck, which has cards of its own. The badges are
  the web's CardOverlays (`Granary.Core.Overlays`): which ones, their place, colour, icon, images and style come from the
  profile's `ui.card_overlays` (or the server's defaults), at most three a corner and four a side (`CardBadges`), laid out by
  `CardBadgeLayer` and drawn by `CardBadgeViews` in the seven styles (Minimal, Classic, Vibrant, Pill, Square, Plate, Edge
  band; colours mixed as CSS `color-mix`), with the profile's own size, corners, weight, letters, border, shadow and colours
  on top (`OverlayPreset.With`, the web's `applyOverlayStyle`). A poster lays them out at the web's 185 px and scales them,
  insets and all, to its width; a wide card keeps them; their text follows Windows' text size up to 1.35 times.
  - The sides' badges stand in the middle of the height, at most 60 % of the width, as tabs flush with the edge (square
    there, no border on it); Minimal's keep the corners' 8 px.
  - At the foot a badge shares its width only with the one level with it, the shorter corner lined up with the foot; a pair
    too wide takes two lines (`BadgeLayout.BottomRows`). Over a progress bar they stand at twice the inset, at least 14 px
    up, clear of it.
  - Top left, beside the watch status or the card's own, a badge too long gets less padding, then letters condensed to 80 %
    at the least, then a combined badge its parts on lines of their own and a rating its source over its score, and only
    then an ellipsis (`TopBadgeFit`). A score standing alone is never cut.
  - Edge band is one strip along the top and one along the foot, the marks apart by thin dividers over a scrim; a mark
    without room for the whole of it is left out. Plate leads a rating with its source as a chip in the badge's colour.
  - An uploaded image stands in the icon's place, or for one value in the whole badge's; one that does not load leaves the
    badge as it is without it.
  - Icons are Segoe Fluent glyphs, Dolby Vision's half disc and the check drawn as the web's; HDR10, Atmos and AV1 are heavy
    words, as Silo writes them.

  Cards show no badges until the profile's are known, so no defaults flash.
  Without artwork, or when it fails (expired signature), the title stands in. An episode's poster
  reads as the web's grid card (`lib/episodeCardLabels.ts`): the series ("Tracker"), the episode's own title
  ("Safe Harbor"), then "S04E01". The play disc, the card's buttons and its menu are made on first need (the pointer,
  focus on the card's button, the context menu), the progress bar only for a card with progress (`x:Load`): made for
  every card, they cost a row of cards scrolling in 26–75 ms, now 10–23 ms, and most cards are never hovered. A card
  drops its hover look as it leaves the screen, so a card that opened a title is not still hovered when you come back
  to the page; the pointer's next move over it shows the look again.
  What a card shows under the pointer follows where the pointer is (`CardHover`), as on the web, whose overlay belongs to
  the artwork's box (`group/media`) and whose links to the caption: over the artwork the hover look (the zoom, the play
  disc, the card's buttons) and no underline; over the lines under it, or between them, only a link's underline and no
  hover look. The 11 px between the artwork and the caption belong to neither (they are the button's, not the card's):
  there the look is off and nothing is underlined, so the way from one to the other switches once and nothing blinks.
  Focus by keyboard or remote, an open ⋮ menu and a request being sent show what they did before, and the hero that
  follows the pointed card follows a card whose caption is pointed at too.
  The lines under a card are links for the pointer, as on the web's cards (`hover:underline`): under the mouse a line is
  underlined and the pointer becomes the hand, as over the web's links; a finger has no hover. A click or tap on the
  title line of an episode's card opens its series (`MediaCard.HeadingId`, the web's `headingHref`), where the server
  names it; every other line, like the artwork, opens the card itself, for an episode the episode's page.
  **Lines that open the same page are underlined together** (`CardLinks.Underlined`), also while the pointer is between
  two of them. This departs from the web, where each link is underlined alone; the owner asked for it, so a card shows
  what one click reaches. On a movie's, a series', a box set's, a TMDB title's and a watchlist title's card that is every
  link line at once; on an episode's card the title line alone (the series) and the lines under it together (the
  episode), on a poster and on a wide card alike. Which lines are links is the card's (`MediaCard.Links`), by its web twin:
  - A library title's poster (`ItemCard` in grids, search, a person's titles and a box set's films; `SectionItemCard` in
    the rows of Home, a library and For You): the title, an episode's own title and the line under them (year,
    "S04E01"). More Like This shows the same poster; the web's card there (`RecommendationGrid`) has the title only,
    also a link.
  - A Continue Watching or Next Up card (`ContinueWatchingCard`): the title, the episode's line and the time left or
    "Next Episode". The pointer is on the last only as far as its text reaches (the web's `w-fit`), though it is
    underlined with its group from the line above; the "NEW SEASON" pill is never part of it. A movie's year, a line
    the web's card does not have, opens the movie as its other lines do.
  - A box set's card (`BoxSetCard`), a title from TMDB on Requests and Discover (`RequestPosterCard`) and a watchlist
    title (`WatchlistTitleCard`): the title and the line under it; a watchlist title's status is plain text.
  - No links, as on the web, whose cards of these kinds underline nothing: a title page's seasons and episodes, More
    Episodes, collections and the calendar. Nor on a card that opens nothing (a film's own card in its box set's row, a
    TMDB title without a page), on the player's On Deck, where a click plays, and while a grid selects (History's
    Select), where a click picks.
  A line is a link over the whole width of the caption, as the web's block links. Underlining changes no size, so no
  text moves. A card that is recycled, left by a click or shown again never keeps an underline or the hand: they go
  when the pointer does, and the card then has no cursor of its own.
  A click on a link is the click of the card's button, with its pressed look, its focus and "release elsewhere cancels":
  the card only notes a press of the left button, a finger or a pen that begins on a title line that opens its series
  (`HeadingPress`), and the row or grid asks the card first when the button clicks (`MediaCardView.TryOpenHeading`,
  `CardClick`): such a click opens the series and leaves the page's own command and a pick alone. A card that is given
  an episode under a pointer that stays where it is (a recycled card, a row that changed) notes that press too, before
  the pointer moves. The press is
  forgotten when the pointer leaves or is cancelled, when the button lets go of the pointer, and before a key reaches
  the button or a game controller's A presses it, so Enter, a remote's Select and A always open the card itself.
  Artwork comes as on the Android app (`ThumbhashImage.kt`): the server's thumbhash (`poster_thumbhash`,
  `backdrop_thumbhash`, `still_thumbhash`) shows at once as a 32 px picture blurred over the box (`ThumbHash`,
  `Thumbhashes`), the title only without one; the artwork, decoded as large as its box shows it, fades in over it in
  300 ms, in 150 ms when it was in this PC's cache, or shows at once when it came within 100 ms. Artwork a card showed a moment ago is still
  decoded and shows from the first frame, without the blur (docs/architecture.md, "Cards"). While a page scrolls so fast that
  more than about 150 posters pass each second (`ScrollMotion`, `ScrollPace`: 6,200 pixels a second in a window 1,600 wide,
  2,800 in one 3,500 wide), cards hold their artwork back until it slows down or stops: decoding every poster that
  rushed past was half of what made a wide window stutter. The app collects garbage in `SustainedLowLatency` mode, so a
  full blocking collection does not land in a scroll.
  The still of an episode the profile has not started, while it hides those ([episode spoilers](api-contract.md#663-episode-spoilers),
  `MediaCard.BlursImage`), is drawn as the web's `scale-110 blur-xl`: blurred by 24 px at the size it shows, grown a tenth,
  and without the pointer's zoom; its thumbhash shows first as for any card, and the sharp picture is never loaded. The
  image for it is made only for a card that shows one (`x:Load`). The badges, the progress bar and the title stay.
  A box set's card (`MediaCard.BoxSetFilms`, the web's `BoxSetCard`) has two sleeves peeking 6 px above its poster that
  read as a stack of films (24 high, 12 px top corners; the back one `#28282E` 10 % in from each side, the front one
  `#232328` 5 % in and 3 px lower, both with the border colour's edge). Unlike the web's card, which grows 6 px for them,
  they stand above the card's own box, so it measures as a film card does and its poster lines up with theirs. "BOX SET"
  sits top left (the web's glass: the surface at 40 %, a 15 % white edge, 10 px semibold capitals 0.14 em apart) and its films bottom right ("3 films", 11 px bold on the page's
  dark at 60 %, 6 px corners; raised over a watched bar). Under it its name and "1 / 3 WATCHED" once one is watched, else
  its years ("2019 – 2028"), else its films; the watched share is its bar. It has no play disc, buttons or menu. Screen
  readers hear "Masterplan Box Set, box set of 3 films, 1 / 3 WATCHED". The sleeves and marks are made (`x:Load`) for the
  first box set card only.
- `MediaRow`: row title (a title Silo wrote in the language on screen, from its `title_key`, as the web's
  `lib/sectionTitle.ts`; a typed one as typed), optional "EXPLORE ALL" (on every Home and library row, as on the web, also when the row
  already holds all of it; For You and Requests rows only when a page lists more), and with it the title opens the same
  page on a click, in the accent under the mouse, as the web's `MediaCarousel` links its title (`titleHref`); for the mouse
  only, so keys, a remote and a controller keep Explore all as the row's one stop. Horizontally scrolling cards 20 px apart
  as wide as the web's for the profile's poster size at the window's breakpoint (posters 120 to 220 px, standard 185 from
  1024 px; wide cards 260 px, 315 from 640), arrows for mouse users. Sideways rows (`MediaRow`, `DetailShelf`, search's
  people) are `ScrollView`s that ignore the mouse wheel (`WheelScrollsPage`): the wheel scrolls the page, Shift or a
  tilting wheel the row. A `ScrollViewer` row that only caught the wheel's routed event still took quick turns
  sideways: WinUI handles the wheel as an inertial manipulation.
- `MediaGrid`: cards filling the width, posters in the web's columns for the profile's poster size at the window's
  breakpoint (standard: 3, 4 from 640 px, 5 from 768, 7 from 1024, 8 from 1280), 12 px apart across and down (16 for
  large), and never narrower than 64 px: a window too narrow for the columns beside the sidebar has one less. The basis
  is the window's width, as the web's breakpoints are its viewport's, sidebar included, so both show the same density at
  the same size; the columns change, and the realized cards are told, only when a resize crosses a breakpoint
  (`CardLook`, taken as the grid measures). Past that, a grid whose posters would be wider than a row's of the same size
  (160, 185 or 220 px from 1024) takes more columns (`CardPresentation.GridColumns(at, width)`): the web stops at `xl`
  and its posters keep growing, which on a wide or ultrawide window makes them several times a row's size. Landscape cards are
  at least 280 px. The grid is meant to sit
  in the page's own `ScrollViewer`; `LoadMoreCommand` runs near the end for cursor paging. A list loaded by
  window instead (the library and collection grids) holds `MediaCard.Placeholder` for titles not loaded
  yet, drawn as the web's pulsing skeleton (`MediaCardSkeleton`); the grid tells what it shows through
  `ViewportCommand` (a `GridViewport`, at most every 50 ms while it scrolls) and `ScrollToIndex` puts a
  card's row at the top. A uniform grid sizes every row by one freshly made first card when that one is
  far out of view, so `MediaCardView` sizes its artwork at measure time: a card that only learns its
  height after arrange shrinks every row and throws the scroll position off. For the same reason, once an episode's
  poster with its extra line is among the cards, every card keeps that line free at its foot, as the web's grid grows
  its rows to the tallest card.
- A row in full (`SectionPage`, the web's catalog page for a section): the row's name, with no line under it,
  its panel "Filters are locked to this source.", and the cards as posters, Continue Watching too. No count: a section's total is only a lower bound.
- Cards are buttons (`SiloCardButtonStyle`): Tab and Enter work, screen readers read
  `MediaCard.AccessibleName`. Card commands take the `MediaCard` as parameter. The links under a card are for the mouse,
  a pen and a finger only: for the keyboard, a remote and a screen reader the card stays one stop with one name, and
  Enter opens the card itself. A card's ⋮ menu, over which the card keeps its look and its buttons, is the web's
  (`MediaItemMenu.buildMediaItemMenuModel`), in its order: Play from Beginning (a movie or episode with a resume
  point, or watched), Mark Watched/Unwatched, Reset Progress (`DELETE /api/v2/progress/{id}/position`), Favorites,
  Watchlist, Download, Not Interested (`PUT`/`DELETE /api/v2/not-interested/{id}`, movies and series), then "Remove from
  Continue Watching" / "Next Up" when its `MediaRow` offers removal. Download is Granary's: the web's card menu has none,
  so it stands where the title page's ⋮ has it among the web's items (after the watchlist and Add to Collection, before
  Not Interested; on an episode, after Reset Progress). Every film's and episode's card has it wherever cards show
  (Home's rows, Continue Watching and Next Up, the libraries, search, collections, a title page's rows and episodes),
  with the title page's entries and rules (Detail pages, below): "Download" while your Silo server lets the profile
  download, or the download's status in the Downloads page's words, which opens the Downloads page, and "Delete download"
  under it; a season's card "Download season"; a series' card "Download series" (`CardDownloads`), whose dialog offers the
  episode the series plays next, its season and All episodes, as a series' page does (Detail pages, below); an episode
  waiting for your Silo server's download limit says "Queued", which opens the Downloads page. They come from what this PC
  knows, so opening the menu asks the server nothing. Below a line come the entries of the list a card is in, from the
  nearest grid above it (`ICardMenuHost`; none in a `MediaRow`), asked as the menu opens: a collection's own.
  Right-click, Shift+F10, the menu key and a controller's Menu open the same menu. The web's admin entries (play
  history, metadata) are not there yet.
- Page-specific pieces: `PersonCard` (search people, opening the person's page), `AlphabetJumpBar` (library A–Z: "#" and A–Z
  straight on the page, 26 px wide without a panel behind them, letters without titles at 35 %, the top row's letter in the
  accent with its label; a letter scrolls the grid to its first title, as the web's `LetterBar`),
  `ScrollToTopButton` (a library's three tabs: the web's 36 px button with an arrow up at the bottom right, past 600 px, on a
  ground of its own since posters can lie under it; the A–Z bar ends above it. It glides up from at most three pages down and
  jumps from further, and a keyboard's focus goes on to the top of the page),
  `DetailHero` with `DetailPoster`, `DetailTitleText`, `FactChips`, `FoldingText` and `HeroCrewLine`, `DetailActions`, `DetailShelf`, `EpisodesSection` with `SeasonPicker`, `EpisodePickerPanel` and
  `SeasonDetailsPanel`, `DetailEpisodeCard`, `DetailEpisodePlaceholderCard`, `MissingStackCard`, `DetailExtrasSection`, `DetailExtraCard`,
  `DetailInfoPanel`, `DetailTrailerCard`, `PeopleShelf`, `PersonCreditCard`, `CrewList`
  (detail pages; a card with a person opens their page, one without, as a TMDB title's cast, is only a card),
  `TrailerOverlay` (a trailer over the window, in YouTube's player),
  `SeekBar` and `MpvVideoHost` (player).
- Person (`PersonPage`, the web's `pages/PersonDetail.tsx`): a detail page, so the sidebar narrows to its rail as beside
  a title. The 2:3 photo (180 px, initials without one) beside the name (30 px) with Refresh metadata (an administrator's
  "Refresh now"; "Queueing..." while it is sent), the facts as the detail chips in capitals ("BORN APR 25, 1940",
  "86 YEARS OLD" or "DIED FEB 28, 2005 (AGE 84)", the birthplace), and the bio in muted 14 px at most 672 px wide; a
  line under them says "Person refresh queued", "Person metadata refreshed" or why it failed. Under a hairline
  "Filmography" with All, Movies and Series as the web's small outlined boxes (the picked one lighter), then the posters
  newest first, 60 at a time as the grid scrolls, or "No items found."; titles that fail say why with Retry (only the
  titles are read again), and a later page that fails says so under the grid with Try again (scrolling asks no more
  until then). A read that fails says "Couldn't load this person" with Retry; a person that is gone, "This person isn't
  available".
- `ItemsRepeater` sets no `DataContext` on elements of `x:Bind` templates: a click handler reads its item
  from the control it shows (`MediaCardView.Card`) or from `DataContext="{x:Bind}"` set on the element.
- `x:Bind` function bindings skip null arguments, so a recycled element would keep stale values:
  controls that show optional parts set them in code when their item changes (`MediaCardView`, and `MediaRow`'s Explore
  all and title link when its command changes).
- Artwork goes through `Artwork.Load`, which fills the bitmap from the app's artwork cache
  (docs/architecture.md, Artwork). `MediaRow` and `MediaGrid` prefetch their cards' artwork; a grid asks
  for the next page four rows ahead of its last realized card.

View models build `MediaCard`s with the texts already worded; the controls only lay them out.

## Layout

- A soft glow in the server's accent stays at the top of the page while its contents scroll, as in the web's
  `components/ShellGlow.tsx`. Granary uses the same 8 % strength throughout, including Settings, Downloads and Admin.
  The colour fades down over 280 px. In windows at least 1024 px wide it also fades out over the
  last 256 px beside the scrollbar. The sidebar keeps its own colour. A banner, a collection's artwork or a search result's
  backdrop lies over the glow. The title and box set pages keep their own backgrounds, as do sign-in, the profile
  picker, the reader, plugin apps and the player.
- Beside the sidebar the page's edge runs down its left and rounds off into the top with a 12 px corner, the sidebar's
  colour filling around it; no line runs along the top, so a title's picture reaches the title bar unbroken. The edge is
  opaque (#1D1D21, the border colour as it looks on the background), so a picture under it does not tint it. The title
  bar draws its own line across only where no sidebar shows.
- Sidebar (260 px): the server's wordmark at 112 x 48 px (`wordmark_url`, as the web's `SiloBrand`), else or with Server logo off its name,
  which opens Home on a click and fades a little under the mouse, as the web's sidebar logo links home (for the mouse only:
  keys, a remote and a controller have Home's entry). The rail (a title's, a person's or a box set's page) shows the
  server's square mark there instead, 36 x 36 px with rounded corners in the entries' icon column (`mark_url`, as the web's
  collapsed sidebar), cross-faded with the wordmark or name as the pane opens and closes; the top keeps its height, so the
  entries stay put. A server without a mark of its own shows Silo's mark there, unaltered at 26 px in the 36 px square, as
  the web's sidebar does (Assets/Brand/NOTICE.txt); with Server logo off the rail's top is empty, never the wordmark
  squeezed. The profile's avatar in the footer is 28 px in the open pane and 24 px in the rail, whose slot cut the
  larger one off. Then Home, Search (`Ctrl+K`), "LIBRARIES" with the libraries the profile browses (its hidden
  ones left out, in its library order: the web's Settings → Libraries), "DISCOVER" (For
  You, Requests while the server takes them, Calendar, Live while the profile has channels on the server's Live TV, Notifications with the
  unread count in the accent), "YOUR STUFF" (Favorites, Watchlist, Watch
  Party while the server offers rooms, Collections, History, Downloads while the server lets the profile download or the profile
  has downloads on this PC, with the count of its downloads coming or waiting in the accent as Notifications' count, and
  while one comes a 6 px dot in the accent before the count that slowly fades to a third and back every three seconds, and
  stands still while Windows' animation effects are off; the icon-only rail shows the count on the icon, without the
  dot), Issues while the profile can report. At the foot of the sidebar are Admin (an administrator's only, a shield),
  Settings, the profile and then About Granary with an information icon. As on the web (`components/AppSidebar.tsx`),
  the profile shows its avatar in place of an icon. The picture (`avatar_url`,
  through the artwork cache; an upload, or a preset the server offers: Silo's farm pictures, or an older server's own
  SVG drawings) fills the circle. While the picture loads, if it fails or if it comes from another host, the avatar
  shows the first letter of the profile's name (then the account's, then "?") in bold 12 px on the accent. The avatar's middle is on the other
  icons' line and the name on the other labels'. Its menu starts with the web's label: the 40 px avatar (a 14 px
  letter), the name in 14 px semibold and, when the account's name is another, that in 11 px muted under it; then Switch
  Profile and Logout, in the web's words. Between them, while more than one server is saved, Change server (the apps'
  words) opens Settings → Servers, with that page's icon; the web's menu has no such entry. The label takes no focus or click and
  is no menu item for a screen reader; the entry stays "Elena menu". Another profile shows its letter at once, then its
  picture; a picture changed elsewhere shows when the sidebar reads the profile again, five minutes at most; a picture
  whose address the server signed anew stays until the new one is decoded. While a sign-out runs, which can take about
  20 s when a drive or the server does not answer, the profile's entry reads "Signing out…" with a 16 px ring at its
  right and takes no clicks, as Granary's busy buttons do ("Signing in…"); one that failed says "Couldn't sign out. Try
  again." in red under the name until the next Logout or another profile shows. The web's menu has neither. Favorites, Watchlist and History
  are one page (`PersonalListPage`, the web's `pages/Catalog.tsx` for those
  sources): the list's name with "18 results" under it (the line stays blank until the count is known, so the grid does not
  move) and Shuffle beside it, the media menu (All Media, Movies & Series, Movies, Series,
  Episodes), the list's own order ("List Order", History's "Watch History") or one of six sorts (Title, Date Added,
  Release Date, Year, Duration, IMDb Rating), Filters (the library page's `CatalogFiltersButton`, every section of it,
  their options read for the list with `GET /api/v2/catalog/filters?source=…`, and the applied ones as badges under the
  bar as on the library page; another list starts unfiltered, and filters that leave nothing say "No items match your
  current filters." with Clear filters), and the posters by window. A collection's page has the same Filters, and a head of
  its own (`CollectionHero`, the web's `CollectionPageHero`): "COLLECTION" in tracked capitals, the name in 60 px extra bold
  (48 below 1024 px of window, 36 below 640, there without the word and with the buttons under the text), "by Mara ·
  Read-only" on another profile's, the description in three lines with its line breaks and More/Less, and at the right,
  level with its foot, Shuffle in the accent, Edit and a round ⋯ in glass. A server collection with a backdrop shows it
  behind the head and the menus (`CollectionBackdrop`): from the page's top, edge to edge, its upper part, a tenth darker
  and gone into the page at the foot and the left; the head is then 30 % of the page high, between 208 and 352 px, its text
  at the foot. "36 titles" stands after the menus, a small ring until it is known. The description and backdrop come from the
  Collections tab of the library it was opened in, else of one that lists it. The web's Add to my Home and the backdrop's slow
  pan are left out.
  A title taken off the watchlist from a card, on the Watchlist or in another row while it shows, leaves the grid at
  once and the count goes down, as the apps' watchlist screens drop it; titles still to load after it are read again
  at their new places. One the server refuses comes back in its place, with the web's "Failed to update your watchlist"
  in red over the posters until the next removal or another list. One taken off on the title's page shows when the
  watchlist shows again.
  While the server keeps watchlist titles the library does not have (`requests_enabled` and `watchlist_titles_supported`),
  the watchlist has the web's line tabs (`SiloLineTabStyle`, as Requests'): In your library, the list; and Not in your
  library yet (`WatchlistTitlesViewModel`, the web's `WatchlistTitlesTab`) with its count in a pill and an amber dot
  while TMDB lost one of them. That tab drops the count, menus and posters for: a panel with the hint (whether adding
  requested them) and Find more in Discover in the accent; the TMDB posters soonest first (downloading, then by release date,
  awaiting approval, not requested, TMDB lost), each with its state as the badge ("DOWNLOADING 43%", "OUT DEC 18",
  "AWAITING APPROVAL", "NOT REQUESTED", "NOT ON TMDB"), "MOVIE · 2020" and the state in words under it ("Out Dec 18 ·
  approved", amber for a lost one), and the watchlist toggle to take it off; "Could not load these titles." with
  Retry; or, empty, the web's dashed box: a bookmark, "Nothing waiting for the library", what goes there and Browse
  Discover. The titles are read on every visit, every 30 s while one downloads, and after a watchlist change; one that
  left (arrived, or taken off) reloads the library's list. Unlike the web source, these cards offer no Request action:
  requesting them is the title page's. History carries the web's Watch History panel: Select turns a
  card's click into a pick (a 32 px dark circle top left, the accent dot with a check once picked), with the count,
  Select Loaded, Clear, the red Remove Selected and Done; Remove asks first in the web's words ("Remove selected watch
  data?") and, done, says "Removed watch data for N items" and loads the list again. Detail pages shrink
  it to icons; the player hides it.
  Under them "APPS" lists the pages the server's plugins bring (`PluginApps`; the web's Apps in `components/AppSidebar.tsx`),
  only while there are any: the page's name with a puzzle piece, the plugin's id as its tooltip, in the server's order.
  Apps of two or more categories stand in groups under the category's name, by name with Other last; the names look like
  the section headers without a chevron and fold with APPS. The sidebar's settings do not list the apps: each server has
  its own.
  LIBRARIES, DISCOVER, YOUR STUFF and APPS fold away by their headers, a chevron before the capitals as on the web's
  LIBRARIES (down while open, right while folded, brighter under the pointer); unlike the web, all four fold and stay
  so across starts (`sidebar.json` in the data directory, the app's and not a profile's). A folded section still shows
  the entry of the page on screen. Each profile can hide entries and order each section's own (Settings → Navigation &
  Cards → Sidebar; `SidebarLayout`, `sidebar-layout.json`, kept on this PC by server and profile: the server's
  `nav.primary_menu` is shared with the Mac app and knows neither Requests nor the profile's lists). Home, Search,
  Settings, the profile and About Granary always show. A hidden entry still shows while its page is on screen. A section with nothing
  left loses its header. A library added since the order was set comes after the ordered ones. The icon-only rail of a detail page shows every entry, as the web's rail does, since
  it has no headers to open them by: the headers become the web's short dividers (20 × 1 px, `#2E2E35`), centred in the
  headers' 40 px, so every entry keeps its height when the rail opens. A mouse resting on the rail for 150 ms opens it
  over the page, which keeps its width, and leaving it closes it again; the pointer is still on the entry it rested on,
  as long as the sections above it are open (a folded section's entries show in the rail only, so those below move up). The sidebar has
  no back arrow, as on the web: a page opened from another (a title, a row in full, a collection, the servers) has the
  web's PageBack, a 36 px glass disc with a chevron at its top left; the sidebar's own pages have none, and neither
  has a Watch Party room, whose way out is Leave. Back (Alt+Left, the mouse's back button) still leads from them to
  Home.
  Between a title's page and any other the sidebar changes its width with the page; the new page is then there at once, at
  its full width and without the frame's slide, and only the pane moves beside it. Hidden until the pane stood, the page
  stayed empty for half a second on every way back.
- A plugin's page (`PluginAppPage`), from the sidebar's Apps: the page alone, from the sidebar to the window's edges, as the
  web hands it the whole tab. A 40 px ring in the middle until it shows; one that does not open says "Unable to open the
  plugin. Please try again." in muted text there, over Retry. Its links to other sites open in the browser; its links
  to Silo's web player, such as Movie Night's Start movie, play in Granary's player over the page. Back (Alt+Left, the
  mouse's back button) goes back within the plugin first, then Home; Esc leaves it as any page of the sidebar.
- Downloads (`DownloadsPage`, Granary's own after the list pages, since the web has no such page; the apps' words): the
  active profile's downloads on this PC. The page header: "Downloads"
  and under it the space they use and the space left on the drive of the downloads folder ("12.0 GB used · 200.0 GB
  free"; only the space used while the drive does not answer within 5 s). With none, the watchlist tab's dashed box: the
  download icon, "No downloads yet" and "Choose Download in a film's or episode's ⋯ menu to keep it on this PC and watch it
  without your Silo server.". While the profile has watched downloads that are whole on this PC, an outline
  button "Reclaim watched" (History's outline button, at the left) stands above the list. The words are the Android
  app's throughout, in the web's sentence case: the button and the title of its question ("Reclaim watched"), the
  question ("Delete 2 watched downloads and free 3.0 GB?", "Delete 1 watched download and free 2.0 GB?" for one) and its
  yes ("Reclaim"). The size is
  the media files', as both apps count it. A yes deletes the downloads the question counted that are still watched, as
  Delete deletes one. Watched is the server's word, as its progress was last read, or a play that reached the title's end
  or its end credits on this PC; a play left past nine tenths does not count until the server says so, and neither does a title that is
  being watched again. A download the server no longer has is never counted: it could not be downloaded again. Nor is the
  one that plays now, as during its credits under the minimized player. Settings → Downloads → Keep watched downloads
  hides the button. Beside it, or in its place when it does not show, "Download settings" with the settings gear before
  its label, in Reclaim watched's outline pill, opens Settings → Downloads
  over the page, as Settings always opens, so Back, a controller's B and a remote's Back lead here again. It comes after
  Retry and Reclaim watched and before the cards, for Tab and the arrows alike. Neither of Silo's apps has a way to its
  download settings on its Downloads screen (both keep them in Settings only), so this one is Granary's. The space left
  is the downloads folder's: when Settings → Downloads names another folder while the page is in memory, the line shows
  only the space used until the new folder's is read. Then, while the profile monitors a series, "Monitored" (the Apple app's
  title for its list, `downloads.monitored.title`): a poster card for each monitored series in the same grid, running ones
  first, then by title; its poster and title are the series' page's (read as the page shows, and every 15 minutes at most),
  else the title a download dialog or a download named. Under the title, in the caption's style: what it takes, the Apple
  app's rule line ("Future episodes", "All episodes", "Last season · Season 3 on", "Seasons 2 and 3", with " · 10 Mbps" for
  a quality that is not original), and what it does next, the Apple app's status line ("Episode 6 on Thursday", "Season 2
  starts tomorrow", "Downloading Episode 6 · 42%", "Episode 7 is next", "Preparing Episode 7", "Episode 7 waits for an
  unmetered connection" (its Wi-Fi line on a PC), "Out of space · 25 GB limit" in amber (the limit that holds its first
  held episode: the monitor's, or Settings → Downloads' for every download), "Paused", "Up to date", or "Monitoring"
  before the airing calendar was read). A click opens the series' download dialog on Monitor; its ⋮ menu
  has the Apple app's Go to series (the series' page) and Options (that dialog). A page with monitored series and no
  downloads shows no empty box. Then "Movies" and "Series" (the Apple app's names for them in its storage card,
  `downloads.storage.movies` and `.series`; the row titles' 20 px semibold), each a library's grid of Granary's own
  cards (`MediaGrid`, its columns and gaps for the profile's poster size), whose lines show whatever the profile chose under posters, since they say where
  each download stands: the films by title as posters, then a poster for each series by title. Artwork comes from the
  files on this PC (a film's poster, the series' poster), so the page works without the server; until it is there, the
  title stands in, as on any card. Every card has three lines, the two under the title in the caption's style (12 px,
  also on a poster, where a library's poster has its overline: they say more than an overline holds): the size ("8.0 GB",
  a series' all its episodes'; kept empty while the server has not said it, so the grid's rows stay even) and the status
  in the apps' words ("Preparing…", "Queued", "Paused", "Paused · metered connection", "Series storage limit reached" (the
  Apple app's, for a monitored series' episode its monitor's limit holds), "Storage limit for downloads reached" (Granary's,
  for one the limit in Settings → Downloads holds), "Downloaded", "Failed", "Failed · not enough space", "No longer available", "Missing file": also a finished download whose media file was deleted by
  hand, which then does not play; the page has the folders looked at as it shows), in amber for a failed one, missing
  files and one the server no longer has. While the file comes, its status takes both lines, each short enough for a
  compact poster in a 1920 px window (about 141 px of text; `DownloadCardsTests` measures them in the app's font):
  "Downloading · 42%" over the size until the speed can be measured, then the time left and the speed, as the Apple app's
  row says them, "42% · 4 min left" over "12.3 MB/s" ("under 1 min left", "1 hr 5 min left"), read once a second and gone
  again when no bytes came for 3 s. The pointer's tip on a card that is not whole says its whole status in one line:
  "Downloading · 42% · 12.3 MB/s · 4 min left". A whole download says instead how much of it was watched, as a
  Continue Watching card does: the bar at how far in and "18 min left" (to the nearest minute, as Continue Watching
  rounds it), or the watched mark (the check of the library's posters) and "Watched", or "Downloaded" before it
  was started; one whose files are gone or that the server no longer has says that first, and keeps its bar. The
  position is the newest this PC knows: where a play from this PC left it, or the server's progress once read back when
  that is newer, so it shows without the server and moves as a download plays; the length is the manifest's, or the
  play's for a download kept before Granary kept it. A series' card has the watched mark once every episode here is
  watched. A series' card says how many episodes it has here ("3 episodes",
  "1 episode"; "2 of 3 episodes" while some are not whole yet, the Android app's words). The card's bar (3 px, the
  accent) shows how much of the file is here while it comes or waits with bytes on this PC, and on a series' card how
  much of its episodes is once any of it came. Screen readers hear the card's title, size and status, "Example Movie, 8.0
  GB, Downloading", the same while it comes: the percentage is the bar's value (in percent, on every card).
  A click on a card: a whole download plays from this PC, from where the profile left it (the apps' tap on a download),
  as the card's play disc does under the pointer; any other opens the film's or the episode's page, as the list's row
  did. A series' card opens its downloads (below). Play on a card (its play disc under the pointer, a remote's Play, a
  controller's X) plays a whole download as the click does, and on a series' card its next episode here: the first whole
  one not watched, by season and episode with the specials last, else the first, as a series' card elsewhere plays its
  next episode; a card with nothing whole has no play disc and Play does nothing there. The card's ⋮ menu, also on right-click, Shift+F10, the menu key and a
  remote's or a controller's Menu, holds what the list's buttons did: Play (whole downloads; then Play from Beginning
  too, the web's card menu's, once it was started or watched), Pause, Resume or Retry
  (as the download stands when the menu opens), More Info (the title's page, as the web's hero names it) and Delete
  download, which asks first as the title page does. A series' card has More Info and the Apple app's Delete all
  episodes, which asks "Delete downloaded files?", "This removes the downloaded copies from this PC. Nothing is deleted
  from your Silo server." with "Delete 3 downloads" ("Delete download" for one); the series' episodes waiting for your
  Silo server's download limit go with them, at once: one that was just being asked for is not kept, and your Silo server
  hears its delete. Cards change in place as their
  downloads change, so the focus stays on a card while its download pauses, resumes or finishes; a card whose download
  was deleted goes, and the focus moves to the card now in its place (or the last one), so a keyboard, a controller or a
  remote carries on through the grid; after the last film the first series takes it, after the last series the last
  film, and with neither left Reclaim watched when it shows, else Download settings. A controller's bumpers go between
  Movies and Series, to the first card of the other (Game controller, below). The sidebar's page has no Back disc.
  When Granary starts and can't reach the server while the remembered profile has downloads on this PC, this page opens
  instead of Home (docs/architecture.md, "Offline start"), with the sidebar as ever and Downloads picked in it. Under
  the header, above Reclaim watched and the cards, an informational `InfoBar` that cannot be closed says "Can't reach
  your Silo server. Downloads on this PC still play." (Granary's own words: the web has no such page) with a "Retry"
  button. Retry asks the server again, for at most 5 s: the button stays as it is, so the focus stays on it, a 16 px
  ring shows in it before its word, and a second press asks nothing more. Once the server answers, the note goes and
  Home opens as from the sidebar, so a download that plays in the minimized player plays on, and what was watched offline
  goes to the server a moment later (docs/architecture.md, "Offline progress"); while it still can't be
  reached, the note stays. The note also goes with a sign-out and with another profile. Every other page keeps its own
  "Couldn't reach the server" error and Retry, and losing the server while Granary runs moves nobody.
  While episodes of a season or a series wait for your Silo server's download limit (docs/architecture.md, "Waiting
  episodes"), a second informational `InfoBar` under that one says "Your Silo server's download limit is reached. 6
  episodes wait on this PC and start once the server allows more." with Cancel, which takes them out of line without
  asking (nothing on this PC goes); the note follows the line as episodes start, and goes with the last of them. Such
  episodes keep the page from saying "No downloads yet". A waiting episode's own Download, on its card or its season's
  page, says "Queued" and opens this page, and its season's Download season leaves it out.
- A series' downloads (`DownloadedSeriesPage`, `AppRoute.DownloadedSeries`, opened from its card on the Downloads page, as
  the Apple app opens a series' downloads on a screen of their own): the page header with the series' name
  and "3 episodes · 12.0 GB" under it; then each season under its row title ("Season 1", by number;
  "Specials" last) with its episodes in a grid of 16:9 stills (`MediaGrid`'s landscape cards, from the stills on
  this PC), each named "S01E05 · Chapter Five" as its series' page names it, with its size and
  status and the Downloads page's click and menu. The still of an episode the profile has neither watched nor started is
  blurred while its spoiler switch hides those (`MediaCard.BlursImage`, as the apps' download rows), and follows the switch
  while the page shows; the switches are read from the server, so offline, before they were read, nothing is blurred.
  It has the Back disc; Back, a controller's B and a remote's Back lead
  to the Downloads page, which stays picked in the sidebar. A season goes with its last episode; had one of its cards the
  focus, the next season's first card takes it (the one before, after the last season). A controller's bumpers go from
  season to season, to its first card. Once the series has no downloads
  left on this PC (its last episode deleted), the page goes back by itself.
- Downloads outside their page (Granary's own, for a PC's taskbar and notifications): the sidebar's count (above), and Granary's taskbar button
  shows how far the downloads to come are, as one bar over their bytes: green while any of them is not paused, also while
  it waits its turn or for the server, then over those alone; yellow once every one is paused or waits for a connection
  that is not metered, over all of them; none once nothing comes (finished, failed or deleted). A size the server has not
  said yet adds nothing. While the player has its buttons in the preview, the taskbar button shows no bar.
  When downloads finish or fail, Granary says so in the Apple app's words: "Example Movie is ready to watch offline",
  "Example Series (S2E8) is ready to watch offline", "Example Movie didn't download: Not enough storage on this PC" (also
  "The file arrived incomplete" and "No longer available on the server"; "Example Movie didn't download" when the reason
  is not known). A season or a series that finishes together is one message, Granary's after them: "8 episodes of Example
  Series are ready to watch offline", "7 episodes of Example Series are ready to watch offline; 1 didn't download", "2
  episodes of Example Series didn't download". While Granary is in front, it is the player's notice card without a title
  (opaque near-black, sky blue at 15 % with its edge at 50 %, amber when something did not download), 576 px wide at most,
  at the top in the middle of the window, 80 px down, over the pages and the player alike, for five seconds; a newer one
  takes its place. Behind another window or minimized, it is a Windows notification from Granary with the same sentence,
  Play (when something finished: it plays that download from this PC, a season's or a series' first episode, specials
  last) and Open Downloads (the Downloads page), and its body opens the Downloads page too; either brings Granary to the
  front, and starts it when it was closed. A download that is no longer here opens the Downloads page instead. With
  notifications off for Granary in Windows' settings, the notice shows in the window instead. Settings → Downloads →
  Notify when downloads finish turns both off.
- Sideways rows (`MediaRow`, `BrandRow`, the detail pages' `DetailShelf`) reach the window's right edge as the web's
  carousels do: the track takes the page's 48 px right gutter and keeps it inside, so the next card shows in the gutter
  rather than stopping at an invisible wall (`RowBleed`; the player's On Deck stays within its column). On the left a row
  ends at the page's gutter, no cut-off card beside the sidebar, and the arrows page by as many whole cards as show, so a
  card starts right on the gutter after each click.
- A library (`LibraryPage`) opens on the view it was last left on, Recommended, Library or Collections, as the web's
  "Remember library view" (`ui.remember_library_page_state`, on by default) does: per server, profile and library in
  `library-tabs.json` in the data directory, since the web keeps it per device too. A library never left opens on
  Recommended. The Library view's sort, order and filters are kept with it, per server, profile and library, as the
  Apple app's "Preserve sort & filters" (`BrowsePrefsStore`) does, so the library opens sorted and filtered as it was
  left; a letter jumped to is not kept. A file from before holds only the tab, and the library then opens by title; one
  from before several genres were kept holds one genre, which opens picked. A sort the library's type does not offer
  opens by title.
- Shuffle sits beside the library tabs for movie, TV and mixed libraries. Open a collection on the Collections tab
  and the button moves to its heading and plays from that collection. A personal, shared or server collection's own
  page has Shuffle in its head, ahead of Edit and ⋯ where those show. A series with more than one episode and
  a season with two or more playable episodes have Shuffle first in ⋮, as in the web's `ActionBar`. Only the scopes
  the server offers this profile show the action. It plays the first pick immediately. Leaving the player returns
  to the page underneath.
- The Library view's bar (`LibraryBrowseViewModel`): the sort, the order and Filters with its count. The sorts are the
  web's (`lib/querySortOptions.ts`) in its words, each starting in its own order: Title (A to Z), Date Added, Release
  Date, Latest Episode Air Date and Latest Episode Added (a series library only), Year, Content Rating (A to Z), Duration,
  IMDb Rating, TMDB Rating, RT Critic Rating and RT Audience Rating (while the server shows that rating), Resolution,
  Bitrate, Progress, Date Viewed and Plays. The A–Z bar shows in Title order only. Filters (`CatalogFiltersButton`) opens
  a 400 px flyout whose sections scroll between its heading and Clear All / Apply, in the order and words of the web's
  guided filters: Genres, Decade (this decade back to the 1900s), Year From and Year To ("e.g. 2000", "e.g. 2025"),
  Content Rating, Video Quality (4K, HDR, DOVI), Original Language, Audio language and Subtitle language (the rule
  builder's words; the languages by their English names) as pills that turn on and off,
  and Watch Status (Any, Unwatched, In Progress, Watched). A facet the library has no values for is left out. Values of
  one facet are alternatives, as in Silo's apps, and the facets all apply. The count is one per picked value, one for the
  year range and one for a watch status. Arrow keys move between the pills, Tab from one section to the next. Under the
  bar the applied filters show as the web's badges (`ActiveFilterBadges`, its `ActiveFilterBadges.tsx`): a wrapping row
  of small rounded labels (#232328, 12 px medium), hidden while none is on, in the web's words and order ("Genre: Drama",
  the year range as one "Year: 1990–1999", "Year: >= 1990" or "Year: <= 1999", "Rated: R", "Language: French",
  "Watch: in progress", "4K", "HDR", "DOVI"), Granary's own facets worded the same and placed as the flyout has them
  ("Decade: 1990s" after the genres, "Audio: German" and "Subtitles: English" after the language). Each has an ✕
  ("Remove Genre: Drama") that takes out that one filter as Apply would and restarts the grid; Tab and the arrows reach
  every ✕, and after one is removed focus goes to the next badge's ✕, else the one before, else Filters; a double click's
  second click, or a held Enter's repeat, on the ✕ that moved into place removes nothing more. There is no
  Clear filters button beside the bar: the flyout's Clear and the ✕s remove filters.
- Collections (`CollectionsPage`, the web's `pages/Collections.tsx`): one wall of posters across the
  page: the profile's own ("Manual · 4 titles" under the name, and a sky "Shared" tag on one other profiles see), then the
  ones other profiles share ("by Mara" above that line), then the server's ("24 titles"). Pills above it (`PillSwitcher`,
  the web's: 34 px, the chosen one in the accent, the others outlined, each with its count) say what the wall shows: All,
  Mine, Shared, Server and, with several libraries, one for each behind a divider; there is no count where a collection
  could be counted twice. They go when there are only the profile's own. Pills without room start a second line, where the
  web scrolls its strip sideways. Load more, which the end of the wall presses by itself, reads one library's rest at a
  time. Eight skeleton cards hold the wall while it loads; with nothing to show, one line says so. The web's drag to
  reorder the profile's own is left out. A
  collection opens on the list page with its name and "Collection Order"; the sidebar keeps Collections picked. The
  New collection in the accent at the title opens the web's picker ("New collection", what
  decides what's in it, a card each for Manual and Smart with "Good for …"; synced lists are left out), and the card the
  collection editor (`CollectionEditorPage`, the web's `CollectionEditor` for a personal collection): "‹ Collections", the tags
  (Manual, Shared, Not created yet), the name and "3 titles", Open and ⋯ Delete… once it exists; then cards for Name,
  Description and Show only (watch state, content), Titles (search "Add a title" after a 250 ms pause with Add or
  "In this collection"; the list ten at first with Show all, × with "Removed …" and Undo for 6 s, moved by drag or
  Alt+Up/Down), and Where it shows (Show to other profiles, with who loses it when turned off, and Show on the
  Collections tab). The save bar at the foot: "Not created yet" with Cancel and Create collection, or "Name and
  description not saved · Titles are already saved." with Discard and Save. Titles save as they change; the rest at
  the version it was read at, merged when it changed elsewhere, with Use theirs / Keep mine for a field changed in both
  places. Leaving with something not saved asks "Discard unsaved changes?". A Smart collection has Rules instead of
  Show only and Titles, as the web's sentence: "Show [movies] from [all my libraries] that match [all] of these:" (its boxes
  where the language's sentence puts them, and a screen reader hears each line as a group named "Show … from …", then
  its boxes; the libraries box names one library, two as "Movies, Kids", or more as
  "Movies +2 more", as the web's library picker), one line
  per rule (field, condition, and a value control that fits: text, number with its unit, a range, Yes/No, a list, a
  facet or person with suggestions, a date or "in the last 30 days"), later groups joined by "and" or "or", Add rule and
  Add an "or" group; a rule these controls can't show reads "Not editable here" and stays as saved until removed. Then
  Order (sort, direction, max titles), a saved default sort with Clear, and the live preview under it ("Live preview ·
  40 titles match · showing 24" over posters, ghosts with "No titles match yet", or "The preview didn't load. You can
  still save."). Before Create the save bar says how many match now; the meta line adds "Updates itself as titles are
  added". Last comes Look, while the server takes artwork: closed, one line with the poster's thumbnail, "Poster: a
  collage of its titles" (an image, a new image, a collage once its titles have posters, none) and Change; open, the
  112 px tile with its pencil menu (Upload image… for a JPEG, PNG or WebP of 10 MiB at most, Paste a link… with the
  "Poster image link" box, Use the collage or Remove poster), the caption, and "The new poster saves when you press
  Save." with Undo. The poster is part of the draft ("Poster not saved"); it saves after the collection, and one that
  fails stays with "Couldn't save the poster. …" and Retry while the card opens by itself. After a save without a
  poster of its own, the collage is waited for a while. "Rows that show it" comes later.
- For You (`ForYouPage`, the web's `pages/Recommendations.tsx`): the title, "Personalized picks…" only when a row comes
  from the profile's history, the taste profile card on the right (top genres filled, favourite directors outlined),
  then a row per recommendation. A row's Explore all opens it in full (`RecommendationSectionPage`: name, "60 titles",
  the posters); the sidebar keeps For You picked. The sidebar reads the rows again behind the ones shown. Above it all
  the same hero as Home's (`BrowseHero`, below), fed by the recommendation rows: the first card of the first row until a
  card is pointed at. The title, the subtitle and the taste profile stay, under the hero and above the rows, and scroll up
  under its compact header with them; the hero's name is not read as a heading, so the page's "For You" stays first. Its
  cards are library titles, so they carry the same logo, backdrop and details as Home's; one without a logo shows its
  name in large type, one without a backdrop only the page's fade. With Title preview at the top off (Settings →
  Navigation & Cards → Pages) there is no hero: the title starts 56 px down, as on every page.
- Calendar (`CalendarPage`): Granary's own week grid, **the user's choice over the web's look** (the web's
  `pages/Calendar.tsx` lists a row per day; the user found it and the earlier copy of it ugly and picked this design
  from a mockup), so here, unlike the other pages, the web does not decide the look. The behaviour and the texts stay the
  web's. The page is at most 1900 px wide and stands in the middle of a wider window, where a column's poster would else be
  700 px high. On the page's background (#0E0E10): the title "Calendar" (32 px ExtraBold) with the week's summary under it
  ("9 episodes this week · 2 premieres · 1 finale", muted 14 px; movies counted apart, "2 movies this week" when there
  are no episodes; premieres are a series' first episodes, the cards that say PREMIERE, not NEW SEASON), and on the right
  the presets Following, Trending, All as pills in a dark pill-shaped track (the chosen one light with dark text) and
  "All Libraries" when there are several. The week bar: round 36 px previous and next buttons, the range ("Nov 16 –
  22, 2026", the web's words, 18 px Bold, tabular numbers), an outlined Today pill on the right. Then seven equal
  columns with 10 px between them, filling the rest of the page (#131316, 16 px corners, 12 px inside): the weekday
  ("THU", 12 px Bold, spaced, muted) beside the date ("1", 22 px ExtraBold), TODAY in the accent on today's column,
  which is tinted with the server's accent in a 1 px ring of it; past days' cards at 62 %. Each column scrolls on its own
  (so the headers stay in place and a busy day does not stretch the others); a day without airings shows "Nothing
  scheduled" in a dashed box. A card: a 16:9 still with 10 px corners, the middle of the airing's poster over its
  thumbhash (the calendar carries no still or backdrop, docs/api-contract.md 7.13), decoded at the card's width. While
  all of a day's cards fit its column as whole 2:3 posters, they show those instead (one card nearly always, two on a
  high window); a day with more than fit keeps the 16:9 stills for all its cards, since scrolling would cut the posters
  again, and so does the narrow list. A series' episodes that follow
  one another on a day share one card ("S38 · E14 – E15", Granary's own: the web lists each), with the badge of the first
  of them that has one, the first episode's air time, the check once all are watched and every episode's title in the tooltip; such
  a card counts as one when the posters are fitted. On the still: the
  air time on the viewer's clock in a dark chip bottom left; the badge top left, PREMIERE filled with the accent, FINALE
  outlined in it, NEW SEASON and a movie's release outlined plainly; a check in a dark circle top right once watched;
  under it the title (13 px Bold, cut with an ellipsis) and "S3 · E4" (12 px muted; "Season 3", "Movie"), the episode's
  title in the tooltip. A card presses in to 0.97 over 160 ms and opens the series (a movie itself); airings have no card
  menu. Screen readers hear each column's day as a heading ("Thursday, October 1st") and each card as the title and
  "S2 · E1 - TITLE". Arrow keys, a controller and a remote move up and down a column and across to the nearest card of
  the next column with airings. A grid narrower than 1070 px (a page of about 1150 px, where a card would be under about 120 px) lists the days one under another instead
  ("Thursday, October 1st", TODAY), their cards wrapping at least 200 px wide, and puts the presets and the library
  menu on a line of their own under the title. A week with no airings shows the web's
  empty box naming the other presets. The preset is kept while the app runs (the web keeps it in the browser).
- Live TV (`LiveTvPage`, the web's `pages/tv/LiveTV.tsx`; the web calls it "Live"): what every
  channel of the profile shows now, or, with the two buttons beside the title, On Now and Full guide, the whole schedule. "Live" (30 px Bold) over the day and the time ("Thu, Dec 31 · 2:14 PM", medium), " · 120
  channels" (muted) and the time zone in a few letters in an outlined pill, which opens the choice of the zone; on the right
  the search (320 px, 40 high, round), which finds channels by name and number and by what they show in the next 24 hours.
  A line of chips (36 px, the one in use on the primary fill, the others muted on #1C1C20): All and Favorites with their
  counts; at the right the program type (a menu of eight kinds, each beside its color), Collections and groups (a dialog; the
  chosen one takes the chip's place with a cross to take it off), Hide collection while one is chosen, Manage collections (a
  dialog with a switch for each) and the layout: Cards, Shelves or List. Below 1024 px the last ones show their pictures
  alone, below 820 px they take a line of their own. The search and the two buttons go under the title where they do not fit
  beside it in the viewer's language (`LiveTvHeaderFit`), and below 512 px each takes a whole line. Hiding a collection says so in a box over
  the channels, with Undo.
  - **Continue watching** (`ContinueChannel`, the web's `ContinueWatching.tsx`), above the channels, except in a search or with a
    program type: the channel this PC watched last, in a panel (radius 16, #1C1C20) with the program's picture over its right
    62 %, which dissolves into it. A chip with the words, the channel and the times; the title (24 px ExtraBold, two lines), its
    second line, what it is about (two lines), how far it is; at the right foot Resume, the page's one filled button, and
    Details. Below 960 px of width the buttons stand under the words, below 640 px the picture is behind all of it. The
    channel need not be in the lists shown; one the profile can no longer watch is not offered.
  - **Cards** (`OnNowCard`), at least 232 px wide and as many as fit, 20 px apart: the program's picture (16:9, radius 12;
    a poster stands whole over a blur of itself; without a picture the channel's color with its logo or letters), the
    time left at its top left, the star in a dark disc at its top right, a play mark (36 px, black 60 %) at its bottom right,
    white under the pointer and with the keyboard on the card, and a 4 px bar in the channel's color along its
    foot; under it the channel (logo tile, number, name) with Details, the title (16 px semibold, two lines) with LIVE or
    NEW, its second line, and "Next 9:00 PM Title". A card keeps the room of the lines it has not got, so a row's cards are as high as
    one another. A channel with nothing on shows a striped field (`HatchPattern`); one that cannot be played is dimmed and
    says so. Neither has the play mark; a channel made of the library's titles says when pointed at that it starts by itself.
  - **Shelves** (`OnNowShelf`): the favorites and each collection, its name (18 px Bold) with its count, See all when there
    are more, two arrows, and 296 px cards that scroll out to the window's edge; after them "Other channels" with those in no
    collection. A lineup of more than 40 channels opens so until the profile picks a layout; a filter or a search
    shows cards.
  - **List** (`OnNowRow`): one 56 px row per channel with a line between them: the channel, a 96 px picture, what is on, the
    time left with its bar, what follows where there is room, the star, Details and Watch.
  - A click watches the channel (see Player, "A channel of Live TV"), as OK and Play on a remote do. In a Watch Party it
    asks first: "Leave Watch Party", with what leaving means, and Leave and play.
  - **Details** opens the program's (`ProgramSheet`), a 448 px panel (#141417) from the right over the dimmed page: the
    picture with a round close button, ON NOW, the channel with its star, the times, the title (20 px Bold), Watch
    (filled; "Watch what's on now", quieter, for a program that has ended), Open in library when the library has it, its
    facts as small chips (type with its color, LIVE, NEW, rating, year, genres), how far it is,
    the description (four lines, then More), the credits (closed until pressed) and up to what is known next. Esc,
    Back, the button and a click beside it close it, and the focus returns to the channel. The panel keeps the arrow keys;
    where nothing more can take the focus, they scroll it.
  - The menu key or a right click on a card offers Watch, Details and the favorite, since the small buttons on it are the
    mouse's: the arrow keys go from channel to channel.
  - While it loads, places in the cards' or rows' size pulse. Nothing to show says why, with the way out (Clear search, All types,
    All groups); a failure says so with Try again. Without Live TV on the server the sidebar has no entry, and the page says
    that it is not available.
  - A search that found a card by a later program says so on a chip ("9:00 PM Title"), which opens the guide there; the card's
    menu has it too.
  - **Full guide** (`GuideView`, the web's `pages/tv/FullGuideView.tsx`) shows every channel as a row and time from left to
    right, two days back and two weeks ahead. The search, the chips and the filters above stay. The view fills the window: the
    sidebar is the rail meanwhile (`IWantsRoom`), and the grid scrolls in itself, not the page.
    - Over the grid: Now, the next hour, two hours after it and Tomorrow, two arrows for three hours back and on, and the day the
      grid is at. Now is lit while the grid goes on with the clock; a scroll away from it stops that. Below 640 px, or in a window
      under 500 px high, the times are one clock button with a menu. At the right Color by (program type with its legend,
      channel, or none), Compact rows and, from 1200 px on, Details, which shows and hides the panel. This PC keeps all of them for
      each profile.
    - The grid (`GuideGridView`): the ruler (36 px) with a time every half hour, 5 px to a minute, and a line through all rows at
      now. A row is 76 px high, 44 px when compact and 60 px in a low window. At its left the channel (`GuideRowHead`: number,
      logo, name, star), in a column of 304 px that a drag of its edge, or the arrow keys on it, makes 168 to 480 px wide;
      a double click sets it back.
    - A cell (`GuideCellView`, radius 8) has the title, the times and the episode, as much of it as fits, with LIVE or NEW, and a
      3 px edge of its kind's color at its start. What is on now is stronger, with a 2 px line for how far it is; what is over is
      quieter. The title stays in sight while its start is scrolled away. A run of short programs, which the server gives as one, is a dashed
      cell with their number. Time without listings is hatched (a slanting line of 1 px every 8 px, which
      stays in its place as the grid scrolls) and says so, its text as strong as elsewhere. A program type picked in the filter dims the others.
    - A click picks a program: the panel at the right (348 px, `ProgramPanel`) shows its details, and below 1200 px a bar under the
      grid shows its name with Watch and Details, which open the sheet On Now has. A double click watches the channel. The mouse on
      a cell's info mark opens a card (480 px) with the same details beside it, which stays while the mouse is on it. Any
      key or button of a controller puts it away, and it goes with its program.
    - A search keeps the channels it found, and lists what it found later in the schedule over the grid, at most twelve. A press
      goes to that program.
    - The wheel goes through the channels, with Shift or sideways through time; a drag goes both ways and glides on. The grid has no
      scroll bars, as on the web.
    - Keys: the arrows go from program to program and between the channels at the same time, at the left into the star and the
      channel; Page Up and Page Down by a screen of channels, Home to the channel, End to the last program in sight. Enter
      watches, Space opens the details. Up from the first row leaves the grid. A game controller does the same, and its right
      stick and triggers scroll.
    - Rows and time not read yet are grey places, read as they come on screen. A part that could not be read says so in its place,
      with Try again.
  - The page keeps the view, the layout, favorites and the collection or group for each profile on this PC, as the web does in its
    browser.
- Notifications (`NotificationsPage`, the web's `pages/Notifications.tsx`): the title with
  Mark all read while anything is unread and Preferences beside it (a flyout with the master switch and
  Favorites, Watchlist, Continue Watching, Next Up, read each time it opens and saved at once), then a column of the web's 1024 px at the page's margin: All and "Unread (3)",
  then the entries: poster, a dot in the accent and a lighter background while unread, title, "5m ago", what happened
  ("S4E2 — Blind Rooster"), the reasons as pills, a check button to mark it read; 25 at a time with Load more. An entry
  opens its episode, series or issue report and is read from then. The sidebar hides the entry when the server has no inbox and
  reads the count again on the way through the app, at most every half minute. Where the server lists them, Series
  joins All and Unread (and "See which series notify you" the Preferences and the empty inbox): the web's words with a
  Preferences link, a search box (after a 300 ms pause), "All reasons" and "Title (A–Z)" as outlined menus, then the
  series that notify ("Any new episode", "Any episode after S2E9") and under "Won't notify" the others, dimmed, with why
  ("Muted", "Watchlist notifications are off") and their reasons as pills, struck through when off; both lists load as
  the foot comes into view. Mute and Unmute sit at a row's right; "Muted Dark" with Undo stands above the lists, where
  the web shows a toast, and the lists are read again, dimmed until they come.
- Issues (`IssuesPage`, the web's `pages/Issues.tsx` and `IssueDetail.tsx`) shows the profile's own reports in a
  column up to 896 px wide at the page's margin. The title, with Refresh beside it, sits over All, Open, Resolved and Dismissed. The list shows
  each title, season or episode, category, date and status. Four blank rows hold its place while it loads. Load more
  adds another 25. An issue notification goes straight to the report it names.
  - A report opens in place. All issues leads back to the list. The report shows its title link, status and category
    badges, dates, version, playback position and whether playback details accompanied it. The viewer sees their
    description, an administrator's note and the timeline addressed to them.
  - Where comments are supported, a disclosure beside the editor says when they also go to an outside tracker.
    Fixed for me can leave the issue open if others reported it too. Closed reports offer Reopen. Withdraw asks
    first. For a title no longer accessible only a receipt with its category, status, dates and Withdraw remains.
- Requests (`RequestsPage`, the web's `pages/Requests.tsx`): the title and what the page is for, Discover and "Yours 2"
  as line tabs (the picked one white with a white bar under it). Discover: rows of TMDB posters with their state
  (AVAILABLE, APPROVED, …, or why they cannot be requested); a title in the library opens there. Above Discover, the
  same hero as Home's (`BrowseHero`): the first card of the first row until a card is pointed at. TMDB gives these titles
  no logo, so the name shows in large type; the line under it is the year, "Movie" or "Series", and where a request
  stands in the card badge's words ("2026 · Movie · Available", and "Pending" once a card's Request went through); the
  backdrop is TMDB's. The name is not read as a heading, so the page's "Requests" stays first. The title and the tabs
  scroll up under its compact header with the rows; Yours shows no hero, and neither does Discover with Title preview at
  the top off (Settings → Navigation & Cards → Pages): the title then starts 56 px down, as on every page, on both
  tabs. Another profile's Discover starts without one. Yours, up to the web's
  1024 px: "What the statuses mean", then Needs attention, On the way, In your library, Cancelled with their counts,
  each request a row with its poster, title and state badge (the web's variants, none in the accent: Failed destructive,
  approved, on their way and available filled, Pending outlined, closed ones outlined and muted), "Series · 2022 · Seasons 1–3",
  the download's bar and "Downloading · 43% · about 12 min left", when it was requested and changed, the error in red
  or the admin's reason, Open in library, and Cancel request behind the web's confirmation. A Discover row of several
  pages has EXPLORE ALL; under the rows come Studios, Networks and Genres as rows of 208 × 112 tiles (a logo on gray-800
  with a gray-700 ring, the name when there is none, a genre's name on its 135° gradient), empty tiles while they load,
  and "Could not load studios." beside Retry. Every TMDB title's card (on the hub, a row in full, a
  studio's page, More like this) has the web's watchlist toggle where library cards keep their menu, while the server
  keeps TMDB titles on the watchlist: the web's bookmark, in the accent with a check when on it (the TMDB title page's Add to
  Watchlist too; a library title keeps + and ✓); an add that requested the title shows the request's state on the card
  at once. While the viewer may request the title (`request.requestable`) and the server takes requests, the card has
  the web source's Request in its middle, where library cards keep Play (`RequestPosterCard`'s `RequestAction`): a 36 px
  pill in the accent, "+ Request", that grows a little under the pointer. It shows under the mouse, taking clicks once
  it has shown for 200 ms (past its fade, so a quick click opens the card), and with keyboard focus on the card, the
  web's focus-within, when Tab reaches it; a touch or pen shows it only on a card that already had focus, so a first tap
  opens the card. A click sends the title as TMDB gave it (a series without seasons, so the server takes its aired
  seasons still missing; the title page asks which), the pill then says "Sending" with a spinner and stays in view, and
  once the server answers the card shows the request's state (PENDING, APPROVED, …) and offers Request no more, until
  the title is read again (a cancelled or declined request offers it again). One that fails offers Request again, and the
  page says "Failed to submit request" above its cards for 4 s, the web's toast (`CardRequestNotice`: Discover, a row in
  full or a studio's titles, Search's Request to add, More Like This); another card's success does not hide it. One
  that went through reads Yours again. The deployed web of some servers shows no Request on these cards yet.
- A Discover row in full and a studio's, network's or genre's titles (`RequestTitlesPage`, the web's
  `RequestDiscoverSection.tsx` / `RequestBrowse.tsx`): the name (the row's key in words until the server names it), for a
  browse page a 112 × 64 tile with the logo or name and "Studio" under the name, Movies | Series pills for a genre and
  the sort (Popularity, Rating, Release date) on the right; then the poster grid, which reads the next page as its end
  comes into view, with Load more for the keyboard and "Couldn’t load more titles." beside Try again. The web's texts
  for a row that does not exist, TMDB not answering, and nothing matching.
- A title from TMDB (`TitlePage`, the web's `TitleDetail.tsx` / `ExternalTitleContent.tsx`): laid out like a library
  title (backdrop, poster, "MOVIE • DC STUDIOS", chips with a series' status in the accent, the TMDB score with its votes and TMDB's logo for its
  mark, the whole overview, "Directed by" or "Created by" with the genres in one line, whose names open nothing), with request actions in place of playback: Request movie / Request series, or the request's
  state greyed ("Requested", "Approved"), Open in library; Add to Watchlist / On Watchlist ("Adding it to your
  watchlist also requests it." when it does), Cancel request for the account's own while withdrawable, Notify me when
  available for someone else's open request, IMDb and TMDB in the browser, the download's progress; what an action did,
  or why it failed, under the buttons in the web's toast words ("Request submitted", "Failed to submit request", "Added
  to your watchlist" with the toast's second line on a line of its own); then Seasons (with "In library", "Requested",
  "Not aired yet"), Cast and More Like This. A series asks "Request seasons" first: a switch
  per season, the aired missing ones on, the others greyed; Latest season, Upcoming seasons and All seasons; an
  untouched pick leaves the seasons to the server. Discover cards and More Like This open it, or the library's title.
- Search's page (`SearchPage`, the web's `pages/Catalog.tsx` and `components/SearchBar.tsx`): with nothing searched, the
  web's empty search page in the middle: a 40 px magnifier, "Search" (60 px, extra bold), its line in 16 px, and the
  prominent box (576 px at most, 56 high, 22.4 px corners, 16 px text after a 20 px magnifier, a clear button while it
  holds text). Once a text is searched the box becomes the hero field across the width: no box, the text itself in
  48 px extra bold (36 px under 1024 px, 30 under 640) after a 28 px magnifier, on a hairline that takes the accent
  while it has focus, with a 36 px round clear button on the surface at its end; "Results for …" is the page's name
  for screen readers only. The two are one box to the viewer: typing moves the focus, the caret and the selection to
  the other as it appears, retried until it can take them, unless the viewer chose another control meanwhile. Under it the type menu (Movies & Series, Movies, Series), the sort, the order and Filters
  as pills. The web's Media / Audiobooks / All track is left out: Granary has no audiobooks. While the first titles
  come, twelve skeleton cards; while a new search comes, the last one's rows dim to 60 %. A failed search shows the
  web's card (a 20 px rounded border, 64 px above and below, "Could not load search results.", "The search request
  failed. Please retry." or why it failed, and Retry search); "No items found." is centred, 16 px, 48 px above and
  below. People are the web's CastCarousel cards: 110 px wide, a 2:3 photo with 12 px corners (initials on the surface
  without one), the name 10 px under it in 13 px medium, 12 px apart; a failed lookup says "Could not load people
  results." over Retry people search. Box sets and Request to add have 18 px headings; Request to add's note is 14 px.
- Search's overview and views (`SearchPage`, `SearchViewModel`, the web's `pages/SearchResults.tsx`): under the type
  menu the sort (Relevance first, the default for a search and without an order of its own; then the library's sorts,
  the personal ones too, with Ascending / Descending), and Filters with the library's facets and Watch Status, their
  badges under them. Then the views as pills, "Overview", "In your library" with its count ("60+" while the server has
  more) and "Request to add" with its count ("20+") while TMDB has titles to add; a new text returns to Overview, another
  sort, filters or type keep the view, and a view opens at its top. The overview: the box sets, "Best matches" over two
  rows of the library's titles, "Not in your library" (a row of up to 20 titles to request in a 20 px rounded band with
  a 60 % surface and border, Explore all opening the request view), People, "More results" over up to three more rows
  with "Show all results →", and a "Show all results" pill with the count under them; the rows follow the grid's
  columns. Under another sort the first rows say "In your library" with "Sorted by Year" and an underlined "Back to
  relevance" under it, "Show all results →" moves to that heading, the more rows go on without a heading, and People
  follow them. "In your library" shows "All results in your library" over every title, read on as the grid scrolls; the
  request view shows Request to add below. When scrolling has to restart a changed listing, the new first page
  replaces the overview's titles too. With no library titles, or a failed search, Request to add stands in on the
  overview, and paging it keeps the overview. A request view falls back to the overview once TMDB has nothing for the
  text (one character, no requests). "No items found." shows only when nothing at all was found: no titles, people,
  box sets or titles to request.
- Search's box sets (`SearchViewModel.BoxSets`, the web's `BoxSetSearchResults` as its catalog search shows it): at the
  top of the overview, "Box sets" as People's heading over the box set cards (`MediaCardView`) in the titles' own
  columns, up to five, best match first; each opens its box set's page. Only while the server has box
  sets, and for Movies & Series and Movies, not Series. A search that fails or takes over 1.5 s shows none; a new text,
  another type or an empty box clears them.
- Titles found show without the box sets and the people once those take over 150 ms more (`OthersGrace`), and both join
  them as they come. A text without titles waits for both before it says that nothing was found.
- Request to add (`SearchPage`, `RequestToAddViewModel`, the web's `RequestToAddSection` as its catalog search shows it):
  Search's request view, and the overview's answer while the library found nothing, while the server takes requests: the movies and series TMDB finds for a text of two characters
  or more that the library does not have, following the type menu. A heading like People's, "Nothing in your library
  matches “text”." under it when the library found nothing (the web's "No items
  found." shows only once TMDB found nothing to add either; the ring turns until it knows), then TMDB's posters in one grid. The
  web pages TMDB's twenty a page with Previous, "Page 1 of 2" and Next, even when the library's titles leave six of them;
  here the pages gather: a read takes TMDB's next pages until 20 titles came or 3 pages were read, and the grid's end
  coming into view reads on (Load more for the keyboard, a ring meanwhile), to TMDB's last page (at most 500). A title
  shows once. A first read that fails, or that finds only library titles on TMDB's only pages, leaves the section out;
  pages of only library titles with more to come say "Every title found so far is already in your library." over Load
  more; a later read that fails keeps what shows and says "Couldn’t load more titles." over Try again. The cards open
  the title's page, or the library's title.
- Search's backdrop (`FocusBackdrop`, `SearchViewModel.Backdrop`), a departure from the web, which has none: behind the search field, the backdrop of the result the pointer or the keyboard is on,
  a library title or one to request (TMDB's, without a blur). It covers the right 75 % and the top 70 % of the page,
  stays put while the results scroll and moves nothing: dark throughout (a quarter of the picture at most, at the top
  right) and gone into the page toward the text on the left and toward the bottom. A new picture fades in over the last
  one in 400 ms, its blur first, decoded as wide as its box needs; the first result pointed at shows at once, later ones
  after 150 ms of rest, as on Home. Nothing shows until a result is pointed at, and each new search starts without one,
  as does every visit but Back. The pictures are let go while Search is not shown.
- Pages: 48 px side margins, 56 px top (`SiloPagePadding`, the web's `pt-14`); rows 40 px apart. Home, For You and Requests
  without a hero start at the same height.
- A plain page opens with one header (`Controls/PageHeader`, the web's `components/page/PageHeader.tsx`), so moving between
  pages never moves the title: the title (32 px bold, letters −0.035 em), 8 px under it one muted line (14 px, 72
  characters wide at most) and the page's buttons at the right, level with the title. Buttons that don't fit beside the
  title with 24 px between them go 12 px under it, still at the right (`PageHeaderLayout`). The gap below is the page's. It
  is on For You, Requests, Notifications, Issues, Favorites, Watchlist, History, Collections, a row
  in full, Downloads, a series' downloads, Servers, every settings page and the admin area's pages but a user's.
  Left out: the Calendar (Granary's own look), a collection's page (`CollectionHero`), Search, libraries, title pages, and a studio's or genre's titles, whose
  header is a tile as on the web.
- Home's hero (`BrowseHero`, `BrowseHeroViewModel`, also on For You and Requests): while Home has no hero banner (below),
  the title of the card the pointer or the keyboard is on, in any row, at the top of the page, a deliberate departure from
  the web's Home, which then shows nothing there; with one, the banner's slides, as on the web. A page lays its rows under
  it with `BrowseHero.RowsViewMargin` and `RowsPadding` (with the hero's `Sizes`), and feeds it its rows' titles
  (`BrowseHeroViewModel.Follow`) and the card pointed at (`Point`); Home feeds it `HomeViewModel.HeroTitle`, Requests
  `RequestsViewModel.HeroTitle` (Discover's only). The rows' room follows `HasTitle` / `HasHeroTitle`, not the title:
  x:Bind calls a function again only for an argument that is not null, so a title that went left its room behind.
  - Title preview at the top (Settings → Navigation & Cards → Pages; `BrowseHeroSetting`), on by default, turns this
    hero off, Granary's own switch since Silo's clients have no such hero. Off, Home, For You and Discover show no hero,
    neither the picture nor the compact header, and start with their rows (For You and Requests with their title) 24 px
    down; a card pointed at changes nothing and starts no timer, and the hero holds no picture. Home's banner is not this
    switch's: a row marked as the hero on the web still shows as the banner. Focus still starts on the first row's first
    card. It is kept on this PC for each server and profile (`browse-hero.json` in the data directory, the profiles that
    turned it off); a page takes a change the next time it shows.
  - Hero size (Settings → Navigation & Cards → Pages; `BrowseHeroSetting.Size`, `BrowseHeroSize`), Compact by default,
    sets how tall this hero is: on Home, For You and Discover alike, and for both things it shows, the title preview and
    the slides of Home's banner. With Title preview at the top off, only Home's banner is left to follow it. Granary's own
    choice, kept beside the switch in `browse-hero.json` (`hidden_for` and `full_for`: the profiles that turned the
    preview off, and those that chose Full; a file without `full_for` means Compact). A page takes a change the next time
    it shows.
  - The backdrop fills its box showing its upper part, as the web's heroes place theirs (`object-[center_20%]`): a fifth
    of what the box cuts off its height goes at the top, the rest at the bottom, and its sides are cut evenly
    (`BrowseHeroLayout.PlaceBackdrop`, `BackdropFocus`). Cut around its middle, the box took the heads of most
    backdrops. An `Image` can only be cut around its top, middle or bottom, so the picture's layers have the picture's
    own size and lie in a clipped `Canvas` (`BrowseHero.PlacePicture`).
  - It runs over the hero's whole width at either size, as the web's banner's, from the sidebar's edge
    (`BrowseHeroLayout.BackdropBoxWidth`), dimmed a tenth, as the web's `brightness(0.9)`. Compact is the lower hero, so
    it shows less of the picture's height: on a 1920 × 1080 window (a page 1660 px wide) the picture is 1660 × 934 px,
    of which Compact shows 440 px, from 99 px down, and Full 686 px. On a window much wider than 16:9 either hero shows
    a strip of it (3580 × 643 px of 3580 × 2014 in Compact on a 3840 × 1600 screen, 3580 × 760 in Full), and a page
    wider than 2560 px stretches the widest picture asked for (below). A page narrower than the hero's height needs at
    16:9 cuts the picture's sides evenly (Compact's 440 px on a page under 783 px wide).
  - Full lies under the web's fades (`.hero-gradient-left` and `.hero-gradient` in its `app.css`); Compact under its own
    (the backdrop's point below). The web's ambient glow and its faint vignette are left out.
  - Home and For You ask the server for backdrops as wide as the hero draws them in the window
    (`BrowseHeroViewModel.Window`, `BrowseHeroLayout.BackdropDrawnWidth`, `ImageSizes.WithDrawnBackdrop`), as the web's
    `lib/artworkWidths.ts` does for its banner: 1280 px, as every page asks, looked soft over a wide hero. Every row
    is asked the same, since any card's title can be the hero's. A width within 5 % of a size the server keeps takes
    that size (the web's `RUNG_SLACK`), and the hero's width asks for 2560 px at most, the widest size: the web takes the 4K original for
    its banner on a very wide window, which here would come for every row's wide cards too. The window's size is read
    as the page shows. Home and For You load their rows again, behind the ones shown, when they show with a hero
    that needs its backdrops over 15 % wider than they were asked for (a much wider window). The
    hero fades the title shown over to its wider backdrop: it tells a title's pictures by the backdrop's address without
    its signature (`BrowseHeroTitle.Pictures`), so one only signed anew keeps its pictures. Discover's titles keep TMDB's 1280 px backdrop.
    - Compact is the hero as the points below describe it: the first row shows without scrolling.
    - Full is as tall as the banner of Silo's web (`HERO_BANNER_SIZE` in its `lib/design-system.ts`): 66 % of the page's
      height, at least 380 px and at most 760 px, in the same 8 px steps (686 px on a 1080 px window's page; 760 px from
      a page 1152 px high, which a 3840 × 1600 screen's is). The rows begin under it, rather than 300 px down. The web
      takes 66 % of the browser window's height on a wide layout and 54 % on a narrow one; Granary takes 66 % of the
      page's height at every width. On a page under about 580 px high the hero is at its least, 380 px, and a banner
      slide with a long overview can lose its last line there.
    - Full's text stands at the hero's foot, as the web's `HeroBanner` has it (`lg:pb-16`): the overview, or the details
      of a title without one, ends 64 px above the hero's bottom, so the logo stands higher for a title with more text.
      Under Home's banner the hero is no taller: Play and More Info end those 64 px above its bottom, with the counter,
      the rail and the pause button level beside them, and the text ends 28 px over the buttons (the web's `mb-7`).
    - Everything else is Compact's on the same page: the logo, the type, the picture and how wide it is, and the compact
      header.
    - Full folds into the same compact header over its longer way, the hero's height less the header's (536 px of
      scrolling on a 1080 px window's page). The text goes up with the rows themselves until it is where the header has
      it, and stays (`BrowseHeroLayout.TextLift`, from the text's height now); meanwhile the logo shrinks, the overview
      fades and the backdrop shortens as in Compact, its foot on the first row's top all the way. The banner's buttons
      scroll up under the header with the rows.
  - Its sizes below are Compact's on a page up to 1040 px high (a 1080 px window). A taller page has a taller hero, which grows with
    the window (`BrowseHeroLayout.For`, in 8 px steps of the page's height): the hero keeps its share of the page's
    height, up to 720 px (643 px on a 3840 × 1600 screen), and the first row moves down with it; the compact header, the
    logo and the text block grow half as much (on 3840 × 1600: header 185, logo 98 high and 492 wide), and the details
    and the overview a quarter (18 and 17 px). A page of another height lays the hero out again and gives the running
    fold its new numbers.
  - What it shows: its logo, 80 px high and at most 400 px wide (its name in 40 px bold when it has none or the logo
    does not load); a 16 px grey line of details; and the overview, at most three lines 570 px wide. All of it comes with
    the rows; nothing is read for the hero.
  - The details, one line that is cut with an ellipsis, in the order of the web's `formatHeroMetadata`
    (`components/heroMetadata.ts`): a movie's year, length, rating, genres and certificate
    ("2008 · 2h 32m · IMDb 9.0 · Action · Crime · PG-13"), and a series' the same without a length, which is an
    episode's ("2006 · IMDb 8.4 · Drama · Crime · TV-PG"). What a title lacks is left out.
    - The rating is the one the web's `primaryCardRating` picks: IMDb's, or TMDB's when there is no IMDb score
      (`CardRating.Primary`; a score counts over 0 up to 10, with one decimal place as a card's badge rounds it). It shows
      as the web's `RatingEntry`: the source's mark in smaller semi-bold type at 75 % (14 px beside the line's 16), then
      the score in bold. Both marks are text, "IMDb" as on the web and "TMDB" where the web has TMDB's logo; Granary
      draws every rating's source as text.
    - The genres are the first two, trimmed and each named once; the certificate is in capitals.
    - An episode, under its series' logo, reads "S1 · E1 · Kein Zufall · 25 min · TV-14": where it sits and its length in
      the web hero's words, its own title (which the web's line leaves out) and its certificate, and neither rating nor
      genres, as on the web.
    - A title of Discover keeps its own line ("2026 · Movie · Pending").
    - A screen reader reads the line whole, "2006 · IMDb 8.4 · Drama · Crime · TV-PG".
  - The backdrop runs over the page's whole width, from the top to behind the first row (440 px), behind the text, and
    fades into the page toward the rows over the lower 55 % of its height. The text hangs from the top, clear of the
    bottom fade that Full's text stands in, so a side shade alone keeps it readable on a bright picture, and it is
    measured on the text rather than on the hero's width (`BrowseHeroLayout.TextShadeWidth`, `TextShadeReach`): the
    values of the web's `.hero-gradient-left`, 88 % of the page's colour at the left edge and 58 % where the text block
    ends (688 px in), then 22 % and clear three eighths and three quarters of that further (clear from 1204 px), which
    falls as gently as Full's on a 1080 px window. It is as wide on any page: the right quarter of a 1920 × 1080
    window's picture is clear of it, and a page narrower than it is shaded to its right edge. A new title's backdrop
    shows its blur at once and fades in over the last one in 350 ms, which stays fully shown underneath until then; a
    title picked during a fade follows it. It is decoded as wide as it is shown, or as its height needs where the box's
    shape cuts its sides (783 px at 440 high), and again when the window grows it by more than 15 %.
    Folded, a new title shows only its blur until the hero unfolds. The pictures are let go while Home is not shown.
  - Spoilers, as the web's `HeroBanner` ([episode spoilers](api-contract.md#663-episode-spoilers)): a banner slide of an
    episode neither played nor started shows its backdrop blurred while the profile hides unwatched episode images, when
    that backdrop is the episode's own still (`backdrop_is_episode_still`), and no overview while it hides descriptions;
    its name and details stay. The hero that follows the cards does the same for the card pointed at, so pointing at a
    Next Up card does not show the still the card blurs (the web has no such hero). A started or watched episode, a movie,
    a series and an episode whose backdrop is its series' art stay sharp. The blur is the cards' 24 px at the size the
    backdrop shows, decoded at most 128 px wide and stretched over its box; the thumbhash shows first, as for any
    backdrop, and the sharp picture is never decoded, nor decoded again when the window grows. A change of a switch, or
    the episode started (with the reload that follows), shows in place: the banner keeps its slide, its countdown, hold and
    pause, and the hero its title; the logo stays, and the backdrop fades over to the sharp picture, while a picture that
    becomes hidden goes at once rather than fading out under its blur. Until the profile's switches are read, the banner
    and the hero show every unwatched episode's still blurred, since Home can load first; its overview waits for nothing.
    For You and Search have no episodes to hide: the server recommends movies and series only, and Search asks for those.
  - Which title, without a banner: the first card of the first row until a card is pointed at. The first card pointed at
    shows at once; after that a card has to keep the pointer for 150 ms, so a sweep across a row loads one backdrop, not
    one per card. The pointer leaving the rows keeps the title; a reload keeps it, and a card the pointer rests on, while
    the rows still have them. Another profile starts afresh, and so does the hero after a banner went.
  - The rows begin 300 px down (348 under a banner; under a Full hero, at its foot). Scrolling them folds the hero into a compact 150 px header that stays
    at the top and cuts the rows off at its edge: over the first 150 px of scrolling (198 under a banner) the logo shrinks
    to 45 px, the details move up under it, the overview fades and the backdrop shortens to the header. It follows the
    scroll on the compositor (`BrowseHeroLayout`; its numbers are a property set's, never text in the user's culture). A
    wheel (not a tilt or Ctrl with it) or a touch or pen drag over the header scrolls the rows. Without a hero (the title
    preview off, loading, empty, an error) the rows start 56 px down, at the side margins of other pages.
- Home's hero banner (`FeaturedBannerViewModel`, `FeaturedBannerControls`; the web's `components/HeroBanner.tsx`), shown
  in the hero above:
  - Which row: the first Home row the server marks as the hero (`featured`, docs/api-contract.md 7.1), as on the web
    (`pages/homeSectionState.ts`) and in the Mac app. Its cards are the slides, as many as the row's item limit, and it
    is no longer a row, as on the web and the Mac. A later featured row stays a row. A featured row without cards, or one
    that could not be fetched, leaves Home without a banner, and the hero follows the cards. A refresh that adds or drops
    the flag switches between the two; a refresh that keeps the slide shown keeps it, and its countdown.
  - Where it is set: in Silo's web, by an administrator (Admin → Sections) or for one profile (Settings → Home Screen),
    with "Use as hero banner" / "Stop using as hero banner" on a row. A banner an administrator keeps on the web ("Show in
    the apps" off, the row's `web_only`) never reaches Granary, which declares the `desktop` family. Granary has no
    setting for it; Title preview at the top (above) does not touch it.
  - What a slide shows: the web's eyebrow over the name, "FEATURED — NO. 01" (11.5 px semibold, tracked, white at 62 %,
    FEATURED at 92 %, read as "Featured — No. 01"), then the hero's logo or name, its details and overview, and its
    backdrop. The rows begin 48 px lower than under the card hero (not under a Full hero, which holds the buttons itself:
    Hero size, above), and the room between the compact header and the first
    row holds the buttons, which scroll up under the header with the rows: the Play pill in the accent and the glass More Info pill
    (44 px, 14 px bold, a play and an info icon) 48 px in and 26 px above the first row (64 px under a Full hero); on the right, level with them,
    "01 —— 05" (11 px monospaced, tracked, white at 68 %, the slide's number white), a 144 × 2 px rail that fills over
    the slide's 8 s, and a 28 px pause button ("Pause slideshow" / "Play slideshow"). Where the buttons leave them less
    room, as in a narrow window, the rail is 80 px, then goes, then the counter; the pause button always stays
    (`BannerIndicatorFit`). The arrows ("Previous slide",
    "Next slide": the 36 px glass discs of PageBack) stand 8 px in from the page's sides, half way down the banner, and
    show while the pointer or keyboard focus is on the banner, as the web's on a wide window. The arrows, the counter, the
    rail and the pause button show only with two slides or more. A click on an arrow or the pause button leaves focus
    where it was. Screen readers hear each new slide's name.
  - Play plays a movie or episode from where it was left, and a series or season the episode the server names for it; a
    slide with nothing to play has no Play, as in the Mac app. More Info opens the title.
  - Moving on: every 8 s to the next slide, from the last back to the first; an arrow starts a fresh 8 s, and a slide
    that waits shows the rail empty. The pointer on the banner's own room (the hero's strip above the rows' scroller, or
    the buttons' room; not the backdrop behind the first row) or keyboard focus on its buttons (a remote's arrows, Tab)
    holds the slide while it stays; letting go starts a fresh 8 s. Focus a click leaves on a button does not hold it, so a
    click on an arrow shows the next slide, held while the pointer rests there and running once it leaves. The pause
    button stops it until it is pressed again, whatever the pointer does, and
    also across visits to other pages; the pause and the hold go with the banner (a refresh without it, another
    profile). It holds while Home is not shown, once the rows fold the hero past half the way, and with Windows'
    animations off, where the rail stands full and only the arrows move it. While the banner is in view, the next slide's
    backdrop and logo are fetched ahead.
  - Remote and keyboard: Home still starts on the first row's first card, as Silo's Android TV app does (it shows the
    featured row as an ordinary row and has no hero to follow). Up from the first row reaches the banner's buttons and
    scrolls the rows back to the top; Left and Right move along the buttons, Down returns to the rows, OK presses, and the
    remote's Play key on any of them plays the slide. Keyboard focus on them holds the slide.
- On Now rows among Home's own (`HomeOnNowRow`, the web's `components/tv/HomeOnNowRow.tsx`), where the server's layout or the
  profile's (Settings → Home Screen) puts them: right after the row they name, also when that one has no cards, else at the top.
  - The title is "On Now" or the row's own name, 20 px semibold. "See all 34" at the right end, 14 px muted, opens the Live page
    on the same channels as On Now, which does not change how the profile left that page. 12 px under it stand the Live page's
    cards, 296 px wide and 20 px apart, as many as the row's limit (50 at most), without the Details button and its menu entry. A
    click watches the channel. The arrows for the mouse are those of Home's other rows.
  - A row's channels are read when it comes within half a screen of the view, and again as programs on it end while it is there.
  - Where cards stood the last time, four empty cards hold the place until the channels are read, so what follows does not
    move. A row that had none takes no room until it has cards. One without channels, or for a collection the profile does not
    see, is not drawn, and neither is any while the profile has no Live TV.
  - Channels that could not be read leave the title with "Couldn’t load what’s on." and Retry under it. A star that could not
    be saved turns back, and Home says so above its rows.
  - Home counts as empty only without rows of either kind. Pointing at one of these cards leaves the hero as it is.
- What happens on another device shows without a visit (`RealtimeEvents`, docs/api-contract.md 12): a title watched,
  favourited, put on the watchlist or taken off Home there, or a title the server added or changed, reloads Home in
  place once the changes have been quiet for 2 s (rows keep where they were scrolled to; other pages reload on their
  next visit); another device's playback moves Continue Watching at most every 30 s; a new or read notification sets
  the sidebar's count. Nothing shows the connection itself.
- Continue Watching and Next Up, on Home and in a library, blur the still of an episode neither played nor started while
  the profile hides unwatched episode images, as the web's `SectionRow` and `ContinueWatchingCard`: by the provenance of
  the picture the card shows (its backdrop, else its poster). An episode already started is not blurred, nor a movie, nor
  any other row's card, nor On Deck under the player's Playing Next screen, as on the web. A change of the switch shows in
  the rows as they are, without a reload; starting the episode lifts the blur with the reload that follows. The top of
  Home, its banner and its hero, follows the same rule (Home's hero, above).
- Detail pages: the backdrop behind the page and the buttons are Granary's own, a deliberate departure from the web's look (the
  user preferred it); what the head says, its order and its sizes are the web's (`pages/ItemDetail/DetailHero.tsx`). What stands
  under a series' hero, its seasons and episodes, looks and works as on the web. A series, a season and an episode open the
  same page, the series' (`ItemPageViewModel`; the web's `SeriesContent.tsx`): the hero shows the series or the episode
  chosen, and a choice changes the page in place, so Back leaves the series.
  - On black, the backdrop stands at the top right, 85 % of the page's height, and stays put while the hero and rows
    scroll over it. It fades to black toward the left (100 % → 92 % at a quarter → 25 % at 65 % → clear) and
    down (clear at 35 % → black at 82 %). Its thumbhash shows first, then the image fades in.
  - Hero, 48 px in and 100 from the top (84 below 1400 px of window), at least 72 % of the page high for a movie and 58 %,
    384 px or more, for a series and its episodes, its content at the foot (`DetailHeroLayout` in Core). It stops at 704 px, as
    the web's does for a series only: on a tall window most of a movie's stood empty. Over an episode
    the way back to its series stands first, "← Back to Lupin" (the web's glass pill: the surface at 70 %, 14 px semibold).
  - The cover stands at the left of the text, 220 × 330 and 24 before it, level with its foot (`DetailPoster`): its thumbhash until
    it is in, the title on grey where there is none. Below 1024 px of window it stands over a movie's text, as the web's; a series
    shows it beside the text only, so its episodes stay on the first screen. An episode has none, as on the web. The web's own
    series page left its cover out again in a later version; Granary keeps it.
  - The text, top to bottom: the series' next airing (below); the context line "MOVIE • AMAZON MGM STUDIOS", "SERIES • FOX"
    (12 semibold, spaced, the studio or network brighter; an episode has none; not a link, as Granary has no page of a studio's
    library titles); the logo, a movie's at most 112 high and a series' 80, 480 wide, taking no room until it is in (or the title in
    72 ExtraBold, also whenever Title Pages → Show title art is off; until the profile's choice is read, a title with a logo
    shows neither, for 1.5 s at most, then its logo). A series' title steps down to 60 and 48 until it fits in two lines, three at
    the smallest (`DetailTitleText`, the web's `DetailTitle`). An episode has its series' logo, at most 56 high, over its own title
    "S03E01 · Chapter 1" in 36 Bold. Below 1024 px a movie's logo is 80 high and its title 48, a series' and an episode's 30.
    Then the tagline in 13 italic, and the facts in chips (`FactChips`, the web's `MetadataBadges`) in its order: a movie's year,
    rating and runtime; a series' air years, rating, regular seasons and all its episodes, the specials' too; an episode's runtime
    and air date; with Title Pages → Show advisory age a movie's or series' suggested age after its rating in the web's words,
    "COMMON SENSE 13+", "MDBLIST 16+" or "13+", explained under the pointer;
    a movie's, series' or episode's scores, as the web's `ScoreRow` (`pages/ItemDetail/components/ScoreRow.tsx`) under
    its badges: every rating the server gives, in its order, each source's mark ("IMDb") in 13 SemiBold at 75 %
    beside its score in 15 Bold, both in the accent colour, 6 apart, and TMDB's approved logo, 10 high, for TMDB's mark,
    as the web's `RatingEntry` (no other source's logo may be used); 20 apart, wrapping 8 below at 768 px; the
    overview in 15/28, 672 wide (`FoldingText`, the web's `DetailOverview`): a movie's whole, a series' and an episode's cut after
    three lines with More and Less.
  - Under the overview the line of credits (`HeroCrewLine`, the web's component of that name) in 13: "Directed by A, B · Written by
    C, D · Crime · Drama", two people at most for a job and every genre; a series is "Created by" its creators, or its directors
    when it names none; an episode leaves the genres to its series; a book is "By" its authors. A name opens its person's page.
  - The series' next airing, Granary's own (no Silo client shows it on a title's page): the hero names
    when the series' next episode airs, the same over the series and over each episode, in a neutral chip (`SiloChipStyle`, a
    12 px calendar mark in muted grey 7 before 13 px text) above the logo or title. Its words are
    those Silo's Apple app gives a monitored series' next download: "Episode 6 on Thursday", "Episode 6 today",
    "Episode 6 tomorrow", and for a season's first episode "Season 4 starts on Oct 15", "… starts today", "… starts
    tomorrow". The day is the viewer's: today, tomorrow, the weekday within a week, else the month and day. It is the
    first airing of the calendar's next 62 days ([7.13](api-contract.md#713-calendar)) still to come, from any season but
    the specials: one with its time until that time, one with only its date from the day after on (today's may have
    aired). The page does not wait for it; with nothing to come in those days, or a calendar that does not answer, there
    is no chip. It changes when the page reads its data again (opening it, or the reading after the player or a mark),
    not with the clock; a later reading the calendar does not answer keeps the chip as it was. A screen reader reads its
    text.
  - Quality badges after a movie's or episode's chips, the web's `QualityBadges` after its `MetadataBadges`
    (`MovieContent.tsx`, `EpisodeContent.tsx`): up to three accent badges (`SiloQualityBadgeStyle`) for the file Play plays
    (the Version picker's, where a title has several), in the web's order and words: its resolution ("1080P", "2160P"), its range ("DV", "DV HDR10",
    "DV HDR10+", "DV HLG", "HDR10+", "HDR10", "HLG", "HDR"; none for SDR) and its best audio ("DD+ ATMOS",
    "TRUEHD ATMOS", "ATMOS", "TRUEHD", "DTS-HD", "DTS", "EAC3", "AAC", "FLAC"). The audio is the best of the file's
    tracks, not the one that will play: among tracks of one family the one that names Atmos (in its codec, profile or
    titles) gives the badge. As on the web, a resolution or an audio family it does not rank (4320p; AC3, Opus, MP3) has
    no badge. Another pick in the Version picker changes them (`QualityBadges` in Core, `ItemDetailViewModel.QualityBadges`).
    They stand 8 px after the chips and 8 apart, centred on their line; where the line leaves no room they go under it
    together (`WrapPanel`). A series or a season has none, as on the web. A screen reader reads each badge after the chips.
  - Granary's own buttons one size up: the Play pill in the accent ("Play", an episode's "Play Episode", or "Resume at
    1:02:33" for a movie or episode in the web's words: the saved point, which is also where playback starts unless
    Settings → Playback → This PC → Rewind on resume sets a lead-in), Play from Beginning (a round button),
    "Mark Watched", "Info", the heart, the stars and ⋮ (Mark Unwatched; below a line Watchlist, Add to Collection,
    Download and Delete download, Request Seasons and Not Interested, then Start a Watch Party below another, and last Media
    Info and Report an issue). Pills 50 high with 17 px labels, round buttons 50, 12 apart; what
    has no room goes on a second line, as the web's `flex-wrap`. An episode has no
    Watchlist, Add to Collection or Not Interested, a season neither, and Media Info is a movie's or an episode's; ⋮ shows
    while any of its items does. Under a single file's
    buttons "Available version: 1080P · H264 · EAC3 · 6.6 GB" in 14 at 45 % white: a line of Granary's own (the web has
    none), kept beside the quality badges for the video codec and the size they do not say.
  - While the page shows, it follows the viewer's state, as Silo's apps read their page again once the player is gone.
    It reads the title's state again 400 ms after the last of these (marking several cards reads once): the player's
    playback stopped (left full or from the minimized bar, or moved on to the next title), a card's watched mark, heart or
    Watchlist changed, a rating was saved, or the server's events tell of the profile's own state changed on another
    device (a mark once its burst has been quiet for 2 s, progress at most every 30 s, a connection back after a gap).
    The catalog's news alone (titles added or changed during a scan, the profile's access) reads nothing. While the
    player is up, full or minimized, a change only marks the page, which reads once when the playback's stop has reached
    the server; a change during the page's own load is read once the load, its rows included, is done. The page's own
    Mark Watched, heart and Watchlist read nothing. The read then shows where the viewer left off: the Play pill ("Resume
    at" the new point, a series' next episode), Mark Watched, the episodes' row, how far the season is
    ("4 of 8 episodes"), all from one reading for each title shown: if any of its reads fails, the page keeps all it shows and the next change reads
    again. A change that comes while the page's own Mark Watched is on its way is read once that is done. A page left
    meanwhile reads it all when it opens again.
  - Mark Unwatched is in ⋮ on a movie or an episode stopped part way, one watched before included (the web's
    `useDetailWatchedActions.ts`): the button then says Mark Watched, which records a play, and the entry drops the saved
    point and the watched mark.
  - Request Seasons (the web's `SeriesContent.tsx`) is in ⋮ on a library series while the server can fetch its missing seasons
    one by one. Its dialog is the one of a title outside the library (`RequestSeasonsPanel`), which reads the seasons as it
    opens: "Loading seasons…", or "Could not load the seasons of this series." It closes once the server took the request,
    and the green bar says "Request submitted"; a request that failed stays in it, with "Failed to submit request" below the
    seasons. The chips of missing episodes are read again after it.
  - Not Interested (the web's `ActionBar.tsx`, its thumbs-down) is in ⋮ on a movie or a series: the title leaves the
    profile's recommendations at once, a green bar under the buttons says "We won't recommend this", and the entry, its
    thumb filled (Windows 10 has only the outline), turns into Show in Recommendations. A refusal puts it back and says "Failed to update Not interested" in
    the bar of the other buttons' failures.
  - Media Info (the web's `MediaInfoDialog.tsx`) is in ⋮ on a movie or an episode with a file: a dialog 672 wide with the
    title's name under its own. One file shows its facts at once; several fold under their quality, the best first and the
    picked one open, with the size and the source beneath ("38.9 GB · Remux"). The facts stand in boxes: General (container,
    size, duration, bitrate, edition, when it was added, the path for a viewer the server tells it), then every video, audio
    and subtitle track (`DetailMediaInfo` in Core, as `mediaSpecSections.ts`); what the scan did not find is left out. Info
    beside it stays Granary's own summary of the title.
  - Report an issue (the web's `ActionBar.tsx` and `components/issues/ReportProblemDialog.tsx`, the flag icon) is last in ⋮
    on a movie, series, season or episode while the server takes reports from the profile (api-contract 7.20). It opens
    the web's dialog, 420 wide: "Report an issue", the title it is about ("Masterplan", "Lupin · Season 3", "Lupin ·
    S03E01 · Chapter 1"), "What's wrong?" with
    the server's categories as round chips that wrap (Video, Audio, Subtitles, Details or artwork, Wrong version or
    edition, Other; the chosen one in the accent, the others raised and outlined), Version for a movie or episode with
    two or more files (All versions, then each file as the web's report names it, such as "Director's Cut · 2160p ·
    HEVC", starting on the one picked on the page, else All versions; a single file, a series and a season have none and
    send no version), "Details (optional)", or "Details" with "Describe the issue to report it under Other." for Other, a
    note box with the web's example, and Cancel and "Report issue" ("Sending…"). Below the box, "Details about this
    title are included." in muted 12 px text. Once the server answers, it adds "Only you and the admins can see your
    report." or "Only you and the admins can see your report in Silo. It's also sent, with your name, to the issue
    tracker the admins use." while a tracker is connected. Over 2000 characters it says "Keep it
    under 2000 characters." and does not send. A refusal stays in the dialog in red: "You can't report more issues right
    now. Try again later." (the daily limit), "You have too many open issues. You can report more once some are
    resolved.", "This title isn't available to you anymore.", "Issues are turned off on this server." (the entry then
    goes), "Couldn't report this issue. Try again.", or the usual words for an unreachable server. Each opening reads
    again where the report goes; until that read is in, Report issue waits, and a failed read shows with Try again;
    reporting found off closes the dialog. Sent, it shows the accent check, "Issue reported", "Thanks. You'll be notified
    when an admin replies or updates it." and Done. The web's View issue is left out: Granary has no page of the viewer's
    reports yet.
  - Start a Watch Party (the web's `DetailWatchTogether.tsx` and `StartPartySheet.tsx`, the people icon) is on a movie
    with a file, a series, an episode, and a season once its episodes are listed, while the server hosts rooms that
    stage a title and the profile is in no room, as Android's detail page offers hosting; in a room it is not there,
    since a new room would leave that one.
    It opens the web's sheet as a dialog, 400 wide: "WATCH TOGETHER" over "Start a party with this", a 56 px poster
    (an unwatched episode's own still left out where the profile hides them) beside the title and "2026", "Series · 3
    seasons" or the season's name. A series, season or episode adds a raised row "EPISODE" `S3 E1 "Chapter 1"` with
    Change (Choose while none is): a movie and an episode put up themselves, a series its next episode (read when the
    sheet opens), a season its first unwatched episode with a file. Change opens the web's chooser in its place: the
    seasons as pills ("Season 1"…, "Specials" last, the chosen one white), the season's episodes with a file ("E1",
    the title, "watched"), "No playable episodes here.", and Keep the current pick; a picked episode closes it. Then "HOW
    TO PICK" as two of the hub's mode cards at radius 8, "Host picks" / "This is up next. You start it when everyone
    is here." and "Everyone votes" / "This is the first suggestion. Anyone can add and vote." ("Nothing" with no
    episode), Host picks chosen on every opening; "Allow guests to pause" / "Otherwise only you control playback" with a
    switch that shows the profile's saved choice; an error in the hub's red box; the "Create party & copy invite" button in the accent
    ("Creating…") across the width; and "You'll land in the room. Nothing plays until you start it. The room can see
    what members are mid-way through." Cancel closes it; a room already asked for is still made, set up and joined, but
    quietly: the invite is not copied, the room page does not open over the page the viewer stays on, and what it would
    have said on the way (such as "couldn't be queued") is not shown. The button waits while the saved choice or the next episode is read and while the chooser is open. It creates the room, sets the pause choice where the room has another (a
    flipped switch is sent even where it does not, so the server keeps it for the next party), stages the title (or, in
    a vote, makes it the first suggestion), copies the invite link and opens the room, which shows what the web toasts
    on the way for 4 seconds ("Invite copied. Room code ABCD1234", "Room created, but that item couldn't be queued.
    Pick it from the room.", "Guests can pause in this party. Change it from the room." when the saved choice could
    not be read). The room takes the title's name among the recent parties only once the title is up. A failed create,
    whatever failed, stays in the sheet with the server's words or "Could not create the room"; once the room is made,
    a step that fails is said in the room and the rest go on. A profile or server changed meanwhile closes it without a
    word, and nothing more is sent. A title playing in the minimized
    player plays on in the lobby until the host starts the room's, which takes its place, as from the hub. Keyboard
    focus moves into the chooser (the chosen season) as it opens and back to Change as it closes; Cancel returns it to ⋮.
  - Download, the web's overflow item (ActionBar.tsx, its download arrow), in ⋮ after Add to Collection: on a movie or an
    episode with a file while your Silo server lets the profile download (downloads on and allowed). A season has
    "Download season" instead, for its episodes with a file that are not on this PC yet, and none once all are. A series has
    the Android app's "Download series" (its series page's download menu) while your Silo server lets the profile download:
    every season's episodes with a file that are not on this PC yet. The page lists one season's episodes at most, so the
    item stays once all are here, and its dialog reads them as a card's does and says so. A title on
    this PC shows its status in the Downloads page's words instead ("Downloading · 42%", "Paused", "Downloaded", "No longer
    available"), which opens the Downloads page, and the Apple app's "Delete download" (the bin) under it, which asks first
    as the Downloads page does (the Apple app's "Delete this download?", "This removes the downloaded copy from this PC.
    Nothing is deleted from your Silo server.", Delete and Cancel); both stay whatever the server says now. While the page
    shows, the items follow the downloads: the title's progress, and its episodes' in the season's panel. Its cards (the
    episodes, More Like This) carry their own Download in their ⋮ menu, as
    every card does (Components, cards above); the page adds none to them.
  - The download dialog, the web's `DownloadVersionPicker.tsx` with its texts, 400 wide: the title "Download: Example
    Movie" ("Download: Example Series · S1 · E5" for an episode, "Download: Example Series · Season 1" for a season,
    "Download: Example Series · All episodes" for a series, the Apple app's name for a series' every episode), "Choose
    a file to download. Make sure you have enough disk space." in 14 px muted; with more than one file, VERSION over the
    files as the web's rows (radius 12, a hairline, a faint fill, 8 apart; a 36 px disc of the accent at a tenth with the
    download arrow, the quality line in 14 px medium and the size in 12 px muted), the highest resolution first, the one
    picked under the buttons chosen (from a card, the one Play would take), and the web's "Larger files require
    more storage space." at the foot. A card does not carry its files, so its dialog opens at once with the title
    "Download" and reads the title as its page does, as the web's card menu reads an item for its dialogs: "Loading the
    latest item details…" in place of the description and a 16 px ring with "Loading…", Download off; then the dialog as
    from the title page. A read that failed says "The item details could not be loaded." with "Please try again." and
    Try Again; a title without a file (or a season none of whose episodes has one) says the web's "No media files for this
    item.", a season whose episodes are all on this PC "Every episode of this season is on this PC." (a series' "Every
    episode of this series is on this PC."), and Download stays
    off. Cancel stops the read. A season's or a series' episodes, one of those left watched to its end, have Granary's
    "Only unwatched episodes" under the description, a switch as Monitor's Delete after watching: it leaves out the
    episodes watched (`user_data.played`) and keeps one in progress, so the viewer half-way through the seventh gets the
    seventh to the end, and the episodes and size below follow it. It starts on, unless every episode left is watched:
    then it starts off, so the dialog never opens on "0 episodes" with Download off (turned on then, it does leave that).
    Each row a series' dialog moves to starts it so, until the viewer sets it; from then on it stays as they set it.
    Without a watched episode there is no switch. It is One time's only: Monitor keeps its rules. A series' One time has Silo's Apple app's rows (its series sheet) above the switch,
    in the version rows' style, a title and its line: the episode the series' page plays next (`play_content_id`; without
    one, the episode in progress, else the first unwatched, else the first, the specials last), "S01E07 · Pilot" with "This
    episode only", or "On this PC" or "Downloading" when it is here already, then dimmed and not to be chosen; its season
    (`play_season_number`, else that episode's), "Season 2" with its episodes not on this PC ("3 episodes"; "On this PC",
    dimmed, when none); and "All episodes" with "Every season". The dialog opens on This Episode, as the Apple app's sheet
    does, else on the first row that can be chosen (its season, else All episodes). The title, the size and the switch
    follow the row ("Download: Example Series · S1 · E7", "… · Season
    2"); the switch applies to the season and to every episode, not to the one episode, which downloads its first file as a
    season's episodes do. Granary's own: QUALITY as pills, when your Silo server offers the profile more than
    Original, labelled as Settings → Downloads labels them, its Download quality chosen when offered, else Original; the
    size of what starts in 14 px medium ("8.0 GB"; "About 2.1 GB" for a preset, its bitrate over the runtime and a tenth
    more, never above the file; "10 episodes · 21.4 GB" for a season or a series in Original, each episode's first file,
    the one it asks for; the episodes alone for a preset) and under it the free space where
    downloads go, "200.0 GB free on this PC.", or in red "Not enough free space on this PC: 8.0 GB needed, 1.0 GB free.",
    which keeps Download off, as does "Over your storage limit for downloads: 8.0 GB needed, 5.0 GB left of 10.0 GB." when
    what starts would take the downloads on this PC past the limit in Settings → Downloads (Granary's own words). The space is read once as the dialog opens, for 5 s at most; unknown, it holds nothing back.
    Download (the primary button, also Enter) starts it and closes the dialog; while it starts, a 16 px ring turns beside
    the size and Download waits. A start that fails keeps the dialog open with the web's "Download could not be started.
    Check access and try again." in an error bar, until another version or quality is picked; a season or a series
    pressed again sends only the episodes not started yet. The dialog downloads for the profile it was opened in: after a
    switch to another profile while it shows, Download sends nothing and says the same error. A series starts season by season, the specials last, so the
    first episode comes first; neither app caps or asks about a long series, and neither does Granary beyond this dialog,
    whose size and free space hold back one that does not fit. Once your Silo server refuses one for the account's limit of
    downloads (429 `rate_limited`), that episode and the ones after it wait on this PC and start once the server allows
    more, and the dialog stays to say so as information, not as an error: "Your Silo server's download limit is reached. 6
    episodes wait on this PC and start once the server allows more." (Granary's own words; the server does not say when;
    the count is the series' whole line, episodes that waited from before included),
    with Done in place of Cancel; Done closes it and they wait all the same, and Download pressed again sends nothing for
    them. A film or an episode the limit refuses says "Your Silo server's download limit is reached. Try again later." in the
    error bar. Cancel
    closes it; while a start runs, Cancel and Esc stop a season's or a series' episodes after the one under way, whose
    download is kept, and close the dialog once that one ended (a film's or an episode's start ends first), so a download
    never starts after the dialog was closed on it.
  - **One time | Monitor** (a series' Download, from its page or its card): while your Silo server monitors series, or the
    series is monitored already, Silo's Apple app's choice heads the dialog as two pills, One time first, with its line
    under them ("Download now. Nothing else downloads later." / "Keep new episodes coming to this PC as they air."). One
    time is the dialog above; it opens on Monitor for a monitored series. Monitor, with the title "Download: Example
    Series": the rules the server offers as rows in the version rows' style, a title and its line (All episodes "Download
    every episode now, then new ones as they air", Future episodes "Only episodes that air from now on", the default, Last
    season "Season 3 and anything newer", or "The latest season and anything newer" before the seasons were read; another
    client's Custom, "Seasons 2 and 3", only for its own monitor); the qualities as pills when the server keeps a monitor's
    quality (else none, and monitors download originals); Delete after watching, a switch; Storage limit, a select of None,
    10, 25, 50 and 100 GB (and the monitor's own limit when it is another); the Monitoring defaults fill both in for a new
    monitor. Under them the Apple app's sentence on what comes: "Episode 6 downloads Thursday. Monitored episodes download
    at 10 Mbps." (the first part while the calendar names an airing the rule takes; "…in original quality."). The button
    says Start monitoring, or Save for a monitored series, which sends only what changed and only closes when nothing did.
    Stop monitoring, in red, asks in place, since a dialog cannot open over this one: "Stop monitoring Example Series?",
    "Episodes already on this PC stay until you delete them.", Keep and Stop; Stop closes the dialog. A save that did not
    go says why in the error bar: "Couldn't save monitoring", "Monitoring for this series changed on the server. Try
    again." (the dialog then shows the monitor as it is now), "This series is no longer monitored.", or "Granary couldn't
    confirm the monitoring change. Check this series again once you're back online."
  - The stars, the web's `StarRating` after the heart (ActionBar.tsx), on movies and series only, as on the web: five
    20 px stars (16 below 1400 px) 6 apart, filled by halves, in a dark pill as high as the buttons (82 % of the surface
    colour, a 30 % border, a faint light along its top). The profile's rating, 1 to 10 on Silo, is yellow and filled
    (`#FACC15`; 7 is three and a half stars), the other stars a muted outline at 65 %; the star under the pointer previews
    its value instead, until a click shows what it made and the pointer leaves the star. A click or a tap fills the whole
    star; on the star that is set it clears the rating, and the pointer there leaves only the stars' yellow outlines, with
    "Remove rating" as the tooltip. A sideways drag of 6 px or more sets half stars and rates when it ends, also past the
    pill's ends (`RatingScore`). The stars change at once and go back when the
    server refuses, with the web's "Failed to update rating" and the reason in the toggles' words in the hero's error bar
    ("Failed to update rating (error 500). Try again."). A title's page opened again while its stars are still being
    sent shows the newest click and follows it to its end; opened as they end, it shows what they left rather than an
    answer read before. Screen readers get the group
    "Rating" of radio buttons "1 star" to "5 stars", "3 of 5", with the star the rating ends in selected and named for the
    rating, such as "3.5 stars" (the web has a radio button for each half). One Tab stop, landing on the
    rating's star (the first without one), as the web's roving tab stop. Unlike the web, where each arrow changes the
    rating, the arrows only move between the stars, so a remote crossing the action bar rates nothing: the star they reach
    previews its value, and OK (Enter, Space or a gamepad's A) takes the whole star, OK again its half, once more no
    rating, so half stars need no mouse. A held OK rates once.
  - A movie's or episode's stream pickers under the buttons, the web's `VersionDropdown`, `AudioTracksPopover` and
    `SubtitlesPopover` (ActionBar.tsx): dark pills 38 high (34 below 1400 px), 10 apart, each an icon, its label
    ("Version", "Audio", "Subs"), what is chosen in 13 px muted text and a chevron. "Version 2160p · HEVC · HDR10 · DTS"
    shows only with more than one file; "Audio Auto: English · DTS · 5.1" with audio tracks; "Subs Auto: English · SRT"
    (or "Off", or a picked track's "English (SDH) · SRT") with subtitle tracks. Until the viewer picks, each shows what
    playback picks by itself: the file played last (else the first whole file), the audio track the profile's
    preferences pick, the subtitle the automatic choice makes for that audio; a subtitle remembered for the title shows
    without "Auto:", and its Auto row then says "Reset to profile defaults".
  - Each pill opens its list below it as a menu in the player's look, on near-solid dark grey with a hairline edge, the
    chosen row lit with a check in the accent at its right, keyboard focus on that row. Version rows: the quality ("2160p · HEVC ·
    DV HDR10+ · EAC3") with its dynamic range as a chip, the size and the source the release name tells ("38.9 GB ·
    Remux") under it, the edition first when the files differ in it (the web picks the edition in a picker of its own),
    the highest resolution first. Audio rows: Auto with the track it picks, then each track's language with chips for
    codec, channels and DEFAULT and its own title and layout, bitrate, sample rate and bit depth under it. Subs rows:
    Auto, Off, then "Embedded" and "External" headings over their tracks, each by language (forced first, the file's
    default first), with its format and FORCED, HI and DEFAULT chips, its own title (an external file's name without its
    folders) under it. Downloaded subtitles and
    "Search for Subtitles…" are left out before playback, as in Silo's apps; the player has them.
  - Play, Resume and Play from Beginning play the chosen file with the chosen tracks. Picking another file starts its audio and
    subtitles from Auto again. Audio and subtitle picks (Off included) are also saved for the title, for its series on an
    episode, and Auto forgets the saved one, as the web's detail page and Apple's client save them; the page then reads
    the item again. Until that answer is in, Auto shows as "Auto" alone (its row without a track), since what the server
    picks then is not known yet; a failed save or read ends the wait, and Auto then names what the item last read picks.
    A save that fails (a pick, Off or Auto) says so in the hero's error bar in the web's words ("Failed to save audio
    preference", "Failed to reset subtitle preference") and puts its picker back on the choice the server kept, so Play
    plays that, as the web's `usePrePlayAudioSelection` does: never a choice the server did not keep. A failure after a
    newer pick of the same kind changes nothing. An open menu keeps its rows while the item is read again; it shows the
    new ones the next time it opens. A series or season page has no pickers: it plays an episode.
  - Info opens a 980 wide dialog: Details (with the full overview, ratings, countries, studios, a series' regular seasons
    and episodes, a season's number and episodes), Cast, Crew by job and each file's facts (the played file's audio as
    its badge words it; "File", or "Version 1", "Version 2" as the web's Media Info numbers several), never a file's name
    or path. The labels are the web's for the same fields where it has them ("Original Title", "Content Rating", "File
    Size"). The web's chips, credits and version lines are there
    instead of in the hero. Its list is one keyboard stop that arrows and Page Down scroll; only the overview can be
    selected.
  - Granary's rows follow, 56 apart: a series' seasons and episodes, and under a chosen episode its own cast and crew;
    then the movie's or series' extras, trailers, cast and crew, a movie's box set, more like this.
  - Seasons and episodes (`EpisodesSection`, the web's `EpisodeCarousel`, `SeasonPicker`, `EpisodePicker` and
    `SeasonDetails` in `pages/ItemDetail`). One line, 12 apart, 12 above the episodes: "Episodes" (20 px bold); the seasons
    as pills in the server's order, "Specials" among them (at least 36 high, 14 px semibold, 6 apart; the chosen one in the
    text colour on 10 % of it, the others muted), none for a series of one season, with a chevron at each end once they do
    not all fit (the chosen one always comes into view); for a season of more than 50 cards its range as a round pill
    ("1–50" with a chevron) and Search (its word only from 1024 px of window on); on the right how far the profile is
    ("4 of 8 episodes", from 1024 px on), "…" for the season's panel, and two round 36 px arrows while the row has more than
    one card. The page opens on the season of the episode Play starts, else one in progress, one partly watched, the first
    regular one, the specials; a season's or an episode's link opens on its season.
    - The season's episodes stand in a sideways row 16 apart, cards a fifth of the window wide (224 to 352; under 1024 px
      64 % of it, at most 272): the still, "S03E01 · Chapter 1", "Oct 23, 2026 · 52m" and three lines of description. The
      chosen episode's card, or while the hero shows the series the one Play starts, has a 2 px accent ring 2 px outside
      its still and its title in the accent; screen readers hear it as selected, and each card's place in the season
      ("3 of 24"). The row opens with one card before it, and goes somewhere by itself only when the viewer picks a season,
      a range or an episode, never when a watched mark or a stop changes the cards; those change in place. A click on a
      card shows the episode in the hero, which keeps the last title until the episode is read and says so when it cannot
      be; picked from the series, the page goes up to the hero, from one episode to the next it stays. With the keyboard or
      a remote, focus goes on to the hero's Play. Play on a card, or its play disc, plays it.
    - The arrows page by whole cards, as every row's here (the web's go card by card), and past the row's end into the
      season's next range. The wheel scrolls the page. Up or Down into the row lands on the marked card.
    - A season of more than 50 cards has a line under the row, over a hairline: the range before, the code of the episode
      to play (back to it) and the range after. The range pill and Search, or "/" anywhere in the section, open a dialog
      "Episodes": a search field, "Next up S01E51" and "Latest episode S01E120", and the ranges four in a line (44 high,
      the shown one in the accent, a check on a watched one), which give way to what the search finds: a number ("12",
      "E12", "S02E12", "episode 12"), first of all, or part of a title or an air date, 20 at a time with Load more, "No
      matches" for none. Enter opens the first; focus returns to the button.
    - "…" opens the season's panel over the episodes, a card on the surface with a hairline (radius 16, 16 inside): its
      poster, 96 wide with the profile's badges, "Season 3" in 18 px semibold, its year and episodes in chips, three lines
      of its description with More, and its own buttons in the narrow window's size (Play First Episode, Mark Season Watched, Info with the
      whole description, and ⋮ with Shuffle, Download season, Start a Watch Party and Report an issue), then its cast and
      crew. Its details are read when it opens; another season closes it.
    - Another season picked leaves its pill where it was on the screen, whatever hero goes with it, and shows the series in
      the hero again.
    - While something is read, five cards' places pulse. Failed seasons say "Couldn't load this item", failed episodes
      "Couldn't load episodes.", a link's season the series does not have "Season not found", each with Try again; a season
      without episodes says so in muted text.
    - An episode's cast is a row "Cast" of its own, and its crew a card "Crew" with a line for each job (`CrewList`, as the
      web's): the job in 13 px muted, the names beside it, each opening its person's page. A long line wraps, where the web
      cuts it.
  - Theme music (Title Pages → Theme music, off by default): a movie's, series', season's or episode's page plays the
    first theme of the set the server names for it, quietly under the page (35 %, faded in and out over 300 ms), once,
    or again and again with Loop theme music. A page that follows with the same theme, a season with its series' set, goes
    on where it was; another theme takes over. Leaving the page, or minimizing the window, fades it out, and it ends two
    seconds later unless the same theme shows again. The player, also as its bar, and a trailer stop it at once; it starts
    over once they close. Nothing on the page shows it; a title without themes, or a server that does not serve them, is
    silent.
  - Spoilers, as the web's `EpisodeCarousel` and `EpisodeContent` (the profile's Title Pages
    switches, [episode spoilers](api-contract.md#663-episode-spoilers)): in the episodes' row an episode
    neither played nor started has its still blurred (only its own still: the series' art standing in for one stays) and
    its description left out; its title, details, badges and progress stay. The chosen episode's own card too.
    In an unwatched episode's hero the description gives way to the web's link, a struck-through eye and
    "Description hidden until you watch. Show it" in 14 px muted text; it shows the description until another episode
    is chosen, and keyboard focus moves on to Play. The Info dialog leaves the overview out meanwhile. The backdrop and
    the title stay, as on the web. While the page shows, a change of the switches shows at once, and a change of the
    viewer's state lifts a blur with the page's next reading of that state (above).
  - Missing and upcoming episodes, as the web's `UnavailableEpisodeCards.tsx` and `useUnavailableEpisodeCards.tsx`: a
    season's row also holds cards for the episodes the library has no file for, in their number's place, as the server lists
    them ([7.7](api-contract.md#77-series--seasons--episodes)), specials included. One that airs today or later is
    upcoming, an earlier one missing, by the viewer's day. Each is as large as an episode card, without colours in its
    picture: the episode's own still, unless the profile hides unwatched ones, else the season's poster, else the series',
    in the middle over a blurred copy of itself, else a calendar.
    - Upcoming (`DetailEpisodePlaceholderCard`): the picture at a quarter, thin diagonal lines over it (`HatchPattern`: a
      repeating gradient would fade what lies over it), a dashed 2 px frame, and in the middle an accent pill "Airs – Nov
      19, 2026" or "Airs today"; under it the title in muted italics, "UPCOMING" outlined in the accent, and "tomorrow" or
      "in 8 days".
    - Missing: the picture at two fifths in a 2 px amber frame (`#F59E0B` at 60 %), an amber pill "Aired Sep 15, 2026" (at the
      top once the picture is narrower than 224 px), under it the muted title and "MISSING" outlined in amber.
    - More than three missing ones with nothing shown between them are one card (`MissingStackCard`): the bottoms of two
      narrower cards behind it, "5 missing episodes" over "Aired Sep 1, 2026 – Sep 29, 2026", under it "S01E04–E08",
      "MISSING" and Show all. Pressed, it gives way to the run's cards, the first and last of which have Fold beside their
      tag. The row goes to the card that takes the pressed one's place, and the focus with it; another season and back
      starts folded.
    - In a missing card's or stack's corner a small pill (`MissingRequestChip`) offers what the server allows, for the whole
      season: Request, then "Requesting…" and "Requested"; for someone else's request Notify me, then "Notifying". Its
      tooltip says so ("Requests Season 2 for its missing episodes"). While a request is on its way, or the state could not
      be read since, the series' seasons offer nothing else. A failure says so in the hero's error bar. In Granary Down
      on a stack goes to its pill, for the keyboard and a remote.
    - The page does not wait for the cards: they come in among the episode cards, which stay as they are, so the keyboard
      focus and the scroll position stay too. A failed answer leaves the row as listed. A range of 50 counts them, a stack as
      one. A card itself is not a button: nothing plays or opens, and screen readers read it as a group, "S01E05 · Title,
      missing, aired Sep 15, 2026". Play, Resume, the watched toggles and the search know only the listed episodes.
    - An older server does not list them. There the calendar names them, Granary's own
      ([7.13](api-contract.md#713-calendar)), in the same cards without the request: one missing between the episodes the
      season lists or aired in the 31 days after its last, and one still to air in the next 62 days, after the last or in a
      season it has none of. A gap of more than 10 numbers (numbering, or a stray number) shows only the episodes the
      calendar names, one it does not name as "Episode 5" without a date, and a season at most 50 places. Specials get none.
  - A row of several episodes (a file such as S01E04-E05, which a newer server lists as one row for its first episode,
    [7.7](api-contract.md#77-series--seasons--episodes)), as the web's `lib/episodeRange.ts`, `EpisodeRangeBadge`,
    `EpisodeCardCaption`, `EpisodeParts` and `EpisodeContent`. Its card is named
    by the range and its first episode's title, "S01E04–E05 · Title", and its line of details starts with "2 episodes"
    (the web shows that as a small outlined badge with a layers mark; here it is text of the line). The episodes it plays
    are no gap: the row places no missing episode for them. The first episode's hero says
    "S1 E4–E5 · 2 episodes" at the start of its facts; where the episodes are described differently it has a
    tab for each over the one description shown ("E04 · Title", "E05 · Title", an episode without a title "Episode 5";
    the pills of `PillChoices`, read as "In this video"), opening on the first (a profile that hides unwatched episodes'
    descriptions hides every tab's until the page's episode is watched or the viewer asks once, as the web's `partsHidden`;
    the Info dialog keeps the first episode's out with them), and where they are described alike, or
    not at all, the one description as for any episode. The hero of a later episode of the row keeps its own title and
    facts and has the web's link under its title, "Part of S01E04–E05 · Title", which shows the row that plays it;
    that row's card is marked. In the player, a step back from such a later episode goes to the row
    before its own. A server that sends no ranges shows all of this as before. Not taken over: the range in the names
    of downloads and in the Watch Party sheet, and the spoken "Season 1, Episodes 4 to 5" of the web's cards.
  - "Extras" (the web's `ExtrasSection.tsx`): a movie's or series' local extras, when the server lists any, right before
    Trailers & More, as the web puts the extras that play in Silo before YouTube's videos. A group per kind in the
    server's order, headed by the web's label in 12 px semibold muted capitals, 0.05 em apart ("FEATURETTES", "DELETED
    SCENES", "OTHER" for a kind it does not know), 10 above a grid of 16:9 cards; groups 24 apart. The grid has as many 280 px cards as fit, stretched to
    the row and 20 apart, the rows 12 apart as the web's. A wide window takes more columns rather than the web's five
    larger cards. A card shows the still over its thumbhash (the cards' radius, the surface under both), or the thumbhash
    with a muted play mark (28 px at 40 %) when it has no still or the still fails to load, as the web's. Under the
    pointer the still grows 5 % over 300 ms and a 40 px play disc shows on the picture darkened by 30 %; while the
    keyboard or a remote is on the card the disc shows alone, as the web's focus-visible (not after a click). Under it, 8
    apart, the title in 13 px (without one, its group's label, as the web's card), and its length in 11 px muted
    ("12:22", "1:02:09"; nothing when unknown). Each card is a button: Tab and a remote's arrows go card by card, and a
    click or OK plays the extra in Granary's player from its start, as the Android and Apple apps play an extra; nothing
    offers to resume one, and as it is no episode nothing plays next. Screen readers hear "Making Of, Featurette, 12:22,
    plays the extra" (the kind left out on a card named by its group) and each group's label as a heading; the tooltip is
    the whole title.
  - "Trailers & More" (the web's `TrailersSection`): the title's YouTube videos in the server's order, each a 280 px card
    with YouTube's thumbnail, a play mark, its name and "Trailer · Official"; other sites are left out. A card is read as
    "Official Trailer, Trailer · Official, plays the trailer", and its tooltip says "Play trailer".
  - A trailer plays over the window (`TrailerOverlay`, the web's `TrailerModal`), not in the browser: the web dialog's
    black-at-half scrim over everything, title bar included, and on it a black dialog (16 px corners, a hairline border)
    with the trailer's name in the player's title style and its caption above YouTube's own player, and a round ✕
    (Close, Esc) at its right. The 16:9 frame is 896 px wide at most (the web's `max-w-4xl`) and shrinks with the window,
    keeping 16 px from its edges and clear of the title bar. A spinner shows until YouTube's player answers; the player
    then shows and plays at once. Esc, ✕, Back (Alt+Left, the Back key, the mouse's back button) and a click on the
    scrim close it, which stops the video; so does any other page, and a title that starts to play. Esc, Back and F11
    (the window's full screen) work after a click into the video too, when the keyboard is the browser's
    (docs/architecture.md, "Trailers"). Focus
    moves to ✕ as it opens and back to the trailer's card as it closes; Tab stays inside, ✕ first. YouTube's
    full-screen button fills the screen with the video alone (the window goes full screen, as the player's does, unless
    the app is in full screen already, which it then stays in; see Full screen), and Esc or the button bring the dialog
    back.
  - A trailer that can't play here (its owner allows it only on YouTube, it is gone, YouTube refused the embed, the
    player gave no answer within 15 seconds, or WebView2 is missing or failed) shows "This video can't play in
    Granary." in the frame with an "Open on YouTube" button in the accent, which opens YouTube's page in the browser and closes the
    dialog.
  - Granary's own player, minimized to its bar, pauses as a trailer opens, and stays paused once it closes; in a Watch
    Party it plays on. The keyboard's media keys still reach the bar meanwhile.
  - A trailer keeps the display on without Granary's help, which is fine: WebView2's Chromium holds a display wake lock
    of its own while a video plays on screen, as the web's `TrailerModal` leaves it to the browser. So the player's
    `PlayerKeepAwake` (see Player) is not involved, and a trailer, being short, needs nothing more.
  - "Cast & Crew", or "Cast" without crew (the web's `CastCarousel` and `castCrewGroups.ts`): the director (two at most)
    or every creator of a series, then the writers (three at most, none who has a director's card already), then the
    cast in billing order (12 for a movie or series, 20 otherwise); a season shows its cast only, and nobody shows twice
    in a group. The cards (120 px, the photo 180 px) stand 12 apart. Each group after the first starts with a separator:
    a 1 px line in the border colour, as tall as the photos, and the group's label turned to read bottom to top,
    "WRITERS" or "CAST" (10 px, semibold, 0.2 em apart, the muted colour at 70 %, centred on the line). The first group
    has none, so "Director" is never a label and a row of cast alone has no separator at all. Unlike the web, which puts
    the label before its line, where it read as part of the group before, the label comes after the line, right before
    the cards it names, with more room before the line than after the label: 24 px from the previous card to the line,
    10 to the label, 12 to the first card. The separator is not a stop for the keyboard or the remote, so the arrows
    move from card to card over it, and screen readers skip it, as the web's `aria-hidden`; a card is read with its role
    instead ("Elena Moreau, Writer"). A card with a person opens their page.
  - A movie's box set (the web's `MovieBoxSetRow`, where `MovieContent.tsx` puts it, before More Like This): a row
    titled with the box set's name ("Masterplan Box Set") and EXPLORE ALL, which opens the box set's page; its films in
    release order as the row's usual posters, with the profile's poster size, caption and badges, watched progress
    included. The movie on screen is marked as the web marks it: a 2 px ring in the text colour at 80 % (the artwork's
    hairline and a pixel inside it) and "THIS FILM" (10 px semibold capitals 0.14 em apart, on the page's dark at 85 %),
    centred with its top 32 px above the poster's foot; its corners keep their badges. While the card shows bottom badges
    (the profile's rating, say), the pill stands 4 px above them instead, a departure from the web, where the two overlap. Screen readers hear "Masterplan,
    2026, This film". The row opens scrolled at once so that card is as near its middle as it can stand with
    a whole card at the row's start (`RowCentring`), which is where the row's arrows leave it too; only for the row's very
    last cards does it go to the row's end. Up or Down into the row lands on it, as on the marked episode of a series;
    clicking it stays on the page, and as in the apps it has no play disc, buttons or menu, since the page's own buttons
    hold its state. Another film opens its page. It is asked for only while one of the profile's libraries has box sets
    on, as the web asks. The row shows nothing while it loads, for a movie in no box set, and on a server without box sets
    or when the read fails; a box set of one film shows that one (the server keeps sets of
    fewer than its minimum out).
  - The collections a movie or series is in (the web's `components/collections/ItemCollectionsRow.tsx`, after the box
    set and before More Like This, where `MovieContent.tsx` and `SeriesContent.tsx` put it). When one collection holds
    the title, the row is titled with the collection's name and has EXPLORE ALL, which opens the collection (a server
    collection in the library it names); it shows up to six of the collection's other titles as the row's usual
    posters, each opening its page without a library, as the apps open them. Otherwise, or when the one collection has no
    other title to show, the row is "Also in" without EXPLORE ALL and has a poster card for each collection, server
    collections first: the collection's poster, its name, and under it in plain small text (the web's `text-xs`, not
    an overline) "24 titles", or for a personal collection "User
    collection · 7 titles", or "by Mara · 2 titles" for another profile's shared one ("by Another profile" when the
    profiles cannot be read), as the web's `CollectionPosterCard` names them; Granary's collection cards carry the count
    in that line rather than a badge on the poster, as on the Collections page. A card opens the collection's titles. As
    Silo's apps, only a movie or series asks, and only a server whose search capabilities say `item_collections`. The row
    shows nothing while it loads, when no collection holds the title, or when the first read fails; after Add to a
    collection closes and its ticks on their way are answered, the row is read again, and a failed reread keeps the row as it was.
  - Below a 1400 px window the buttons and the space around them step down (hero 84 from the top, buttons 44, pickers 34, rows 44
    apart), so a 1280×800 window keeps it whole; the cover, the logo and the title follow the web's step at 1024. The step sets sizes, not styles, so a focused
    button keeps its focus when the window crosses it.
  - An episode without a backdrop of its own shows its thumbhash or black, never its poster stretched across.
- A box set (`BoxSetPage`, `BoxSetViewModel`, the web's `pages/BoxSetPage.tsx`): a detail page, so the sidebar narrows
  to its rail. Its hero is laid out as a title from TMDB's (the web's `DetailHero` with its poster): over the backdrop
  (its thumbhash first) the 220 px poster, "BOX SET" in the overline style, the name, the web's metadata badges in
  capitals ("3 FILMS", "2019 – 2028", "1 OF 3 WATCHED" once one is watched), the overview, and the Play pill in the accent for the
  film to watch next: the first in release order not played, or the first once all are, "Play Groundwork" or, once some
  are played and not all or that film is started, "Continue · Masterplan" (Android's label; the web looks at the count
  only), playing on from where it was left. A long title is cut rather than widen the hero. Then "Movies", its films as
  the library's posters, each opening its page. The page reads the box set again 400 ms after a change of the viewer's
  state while it shows (a film marked watched on its card, one played in the minimized player), so the badges and Play
  follow, as Android's page does; a newer reading or leaving the page cancels one on its way, a failed one keeps the
  page, and one that finds the box set gone (404) says it isn't available. A read that fails says "Couldn't load this box set"
  and "Something went wrong while loading it. Try again in a moment." with Try again; a 404 says "This box set isn't
  available" and "Box sets may be turned off for this library, or too few of its movies are here.". Keyboard and remote
  start on Play, and a remote's Play key plays the next film anywhere on the page.
- Watch Party (`WatchPartyPage`, the web's `pages/watchtogether/WatchPartyHub.tsx`): "WATCH PARTY", "Watch together,
  wherever everyone is." and "Open a room, share the code, and everyone plays in sync. The host picks what's on, or the
  whole room votes."; beside each other "Start a party" and "Join a party". Start a party has the web's accent glow at
  its top right and "How the room picks" as two cards: "Host picks" / "You choose, everyone watches." and "Everyone
  votes" / "Anyone suggests, the room votes." (radius 12; the chosen one on #232328 with a half-foreground border, its
  icon full, the other's muted at 60 %). Create Watch Party opens an empty room that picks so. Host picks is chosen on
  every visit, as the web keeps the choice only on its page. Under the button the web's hint in 12 px muted text,
  "Already know what you want to watch? Open its page and choose Start a party with this from the menu.", the name in
  the foreground: in the web's words, it names the start sheet's title, while the menu says Start a Watch Party (Detail
  pages, above). Join a party says "Got a code from
  the host? Enter it here, or paste the invite link." (the web's second sentence, "Invite links open straight into the
  room.", is not true here: links opened from outside the app do not reach it). Its code box is the web's (Consolas
  18 px, 0.3 em apart, a code in capitals as it is typed, a pasted link as it is), its text kept in the middle; Paste and
  Join Watch Party. A pasted invite link of this server joins by its token, a link to anywhere else not at all. An error
  shows in the web's red box ("Room not found.", "That room is no longer active."). In a room already, a line leads back
  to it. A room that is over shows at the top in the words of the web's end of a room: the people tile (48 px, radius
  12) beside "The room has ended." ("That watch party is no longer active.", "Room not found.", "You don't have access
  to this watch party.", "Room is unavailable.") over "Start a new watch party or join another room to keep watching
  together.", or "Watch Party joined on another device" over the server's reason with Rejoin Watch Party; its close
  button leaves the room on this device and puts it away. "YOUR RECENT PARTIES" lists the rooms of the last day: the
  title, Live / Checking… / Status unavailable / Ended, "Your room" or "Joined", the code, and Rejoin while it is on or
  ENDED once it is not. "How it works" has three steps ("Open a room / Create one here, or start from any movie or
  episode page.", "Share the code", "Watch in sync").
- The room (`WatchPartyRoomPage`, the web's `WatchTogetherRoomPage.tsx`): the status strip ("● Live · 1 here", "Voting
  · 1 here" or "Playing · 3 here"; the code chip, copied by a click; Invite link; the host's "Host picks · you ▾" menu
  with Everyone votes, a plain "Host picks" / "Everyone votes" chip for guests and while playing; "● Connected",
  Leave, and the host's red End room, asked first as the web asks, "End watch party?" / "End the watch party for
  everyone?" with End Party). The stage changes with the room: a card chosen from the shelf
  (its facts and "WHO'S SEEN IT" for a movie, a season and its episodes, "E3 · The Hollow · 44m", to pick for a series;
  "Stage it for the room" in a
  host-pick lobby for its host, "Suggest this" everywhere else, then "Suggested …" as the web's toast); "NOW PLAYING"
  with the room's clock ("12:04 · Playing · 3 here"), Rejoin playback and the host's Stop for everyone; the vote's
  hero ("FIRST SUGGESTION" or "LEADING · 2 OF 3 VOTES", "Evan Allmächtig (2007)", "1h 36m · PG · Fantasy, Komödie ·
  Start the leader, or play any suggestion below", the host's "▶ Play … for everyone"), or "VOTING IS OPEN / No
  suggestions yet"; "UP NEXT" with "2 of 3 ready", the host's "Start for everyone · 2/3 ready" and Change, the guests'
  "I'm ready" / "Ready ✓"; or "ROOM IS OPEN / Nothing on yet" with the host's "Open the floor to votes". Under it the
  suggestions ("SUGGESTIONS · RANKED BY VOTES" with "One vote each · change it any time": a round vote toggle, the
  poster, title and subtitle, who suggested it, LEADING, a vote bar and "2 votes", the host's "Play this" and a remove
  for the host or its suggester; in a host-pick lobby "SUGGESTIONS · 3" with the host's "Queue this"; while playing
  "AFTER THIS · STILL OPEN FOR SUGGESTIONS"), and the invite row ("INVITE", the link without its scheme, Link, Code,
  and the host's "Guests can pause" switch). Then the shelf: "Search movies, series, episodes…" with the pills All,
  Movies, Series, Together, Watchlists and Recent; "CONTINUE WATCHING TOGETHER · in progress for 2+ of you" and "ON YOUR
  WATCHLISTS · anyone in the room" with the members' badges (initials in their colour, two and "+n", the names on
  hover), the episode the room is on and its progress; Home's discovery rows ("TRENDING THIS WEEK"…); and "RECENTLY
  ADDED MOVIES / SERIES". It folds to one line ("Change what's up next", "Suggest something for after") for the host of
  a staged lobby and while playing. At the side, People (initials in the member's colour, name, HOST, (you),
  Connected / Ready ✓ / Watching / Buffering / Paused, a green or amber dot) and Activity ("now · Elena joined",
  "2m · Maya suggested Heat"), with the footer "If you drop, the room waits 2 minutes for you before it ends." or
  "Host: Elena · guests can pause". When the room starts a title the player opens by itself, once per start (leaving
  the player and coming back to the room does not open it again). The page sits in a column of at most 1180 px, centred
  beside the rail. A room that is over (it ended, its host ended it, or another device took this profile's place) is not
  shown, not even its status strip: the page goes on to Watch Party, which says why, as Silo's apps go back to their hub
  (the web shows its end in place of the room page instead).
- The player in a room plays the room's file from the start; play, pause and seek go to the room and the player
  follows its commands; a guest's seek, or pause while the host controls playback, shows the web's words as the
  player's notice ("Only the host can seek the room."). The speed and version settings are the room's, not offered.
  When the room stops the title the player closes back to the room; when the room is over, full or minimized to the
  bar, it closes as any exit does (its position reported) and goes on to Watch Party, with no end card of its own.
  No marked part skips itself: the host is offered Skip Intro (a room seek) unless the profile never skips intros,
  guests see no skip pill. When the host stops, the title finishes or the room ends, the player closes onto the room.
- Back: the navigation view's back arrow, `Alt+Left`, and the mouse back button. The sidebar's sections (Home,
  Search, each library) are the apps' tabs: picking one does not stack on the pages visited before, only Home stays
  under it, so Back walks the pages opened within a section and then goes Home (Android's tab switch pops to the
  anchor tab). Settings and Admin open over the page they came from and go back to it.
- TV remote and keyboard alone (a media PC), the behaviour of Silo's TV app (`MainWindow.Remote.cs`): remotes send keys,
  the arrows, Enter for OK, and Esc, Backspace or Browser Back for their Back button.
  - The arrows move focus on every page. Left at a page's edge goes to the section's own sidebar entry, not the nearest
    one (a title's page, which selects no entry, to the nearest); Right from the sidebar goes back to where focus was on
    the page, else its first card. A held arrow stops at the edge, and a row's last card keeps focus on Right, as the TV
    app's rows end (the arrows used to jump to the next "Explore all" link).
  - Radio buttons (the library's Recommended / Library / Collections, the Watch Party's Host picks / Everyone votes)
    keep only the arrows towards another of their group; the others leave the group where they point. A radio button
    takes every arrow itself, so Down used to switch tabs and never reach the page under them. OK checks the focused
    one, as Space does, every tab and pill in the window but the full player's: WinUI's radio buttons take Space and
    leave Enter, a remote's OK, unhandled. A held OK checks once. A dialog's keys do not reach the window, so the Watch
    Party start sheet's How to pick cards do the same themselves (`StartPartyPanel`).
  - A title's stars are five buttons, not radio buttons, so the arrows pass them as any other button and rate nothing:
    the star they reach previews its value, OK takes it whole, then half, then clears, and a held OK rates once. Left from
    the first star goes to the heart, Right from the last to ⋮.
  - The Menu key on a card opens the card's menu, as its ⋮ does.
  - With the player minimized, Down from the page's bottom goes to the bar's picture, OK on it brings the player back
    (focus on Play/Pause); in the bar Left and Right move along it and Up returns to the page.
  - A card the keyboard moves to comes to the middle of the page, so the row above and below show and a card in the
    lowest row is never cut off. Its focus ring goes round the whole card, artwork and every line under it, 3 px and
    rounded, 8 px out (12 below); sideways rows reach that far past their first card and below their highest one
    (`RowBleed`), so no ring is cut off.
  - Back (Esc, Backspace outside a text field, Browser Back): a page opened within a section goes back, focus on the card
    it was opened from (the same title wherever it moved, else the same place). On a section's own page Back first moves
    focus to its sidebar entry, from there it goes Home, focus on Home's entry; from there, the root, it asks "Close
    Granary?" with Close and Cancel, as Silo's TV apps leave at the root (`BackLadder`). Cancel is the default and has
    focus, so a stray OK or Enter closes nothing; Esc, Backspace and Browser Back cancel. Close closes the window as the
    title bar's Close does, the player's stop first. One question at a time, none while a menu or dialog is open (Back
    closes that first) and none over the full player; Back with focus on the title bar's buttons asks nothing. A menu,
    flyout or dialog closes on Browser Back and Backspace as on Esc.
  - A page opened with OK starts on its Play (a title, an episode) or Request (a TMDB title), else on its first card; a
    title's page returned to with Back, made again, starts there too. A section picked in the sidebar keeps focus on
    its entry, as the TV app's tabs do (the sidebar changing width used to move it to the page's first link). A page
    counts as opened with a key when focus shows as the keyboard's. A new start's page (Home after a profile picked or
    a sign-in) counts so too when the last input was a key (a click resets that), since the profile picker focuses its
    first tile in code and OK on it opened Home with no focus at all; it starts on its first card, as a page opened with
    OK. A section opened from elsewhere (Ctrl+K) places its own focus.
  - When the start screen goes, focus goes to the first page's start, Home's first card, as the TV app starts on its
    first row (nothing had focus, so the arrows reached nothing). It is placed quietly, so a mouse user sees no ring; the
    remote's first arrow or OK (Enter or Space) only shows the ring where it is and moves or opens nothing. A click, or
    focus moved anywhere else, ends that. After a key pressed during the start, which reached nothing, it shows at once;
    after a click during the start it is not placed. Not on the pages that place their own (`IOwnFocus`): a text box
    when adding a server, signing in or changing the password, the first profile's tile.
  - The player closed, or minimized, gives focus back to where it was on the page (a title's Play), not the sidebar's
    first entry; shown after a key, quiet after a click.
  - Play/Pause (a media key) on a card plays it, as its play disc does, an episode on a title's page too; anywhere else
    on a title's page it plays the title. A remote that sends Play as a window command (WM_APPCOMMAND, as Media Center
    remotes do; `Interop/WindowMessageHook.cs`) does the same. While something plays, full or as the bar, the key stays
    Windows' media session's and pauses that.
  - Episode cards on a title's page count as cards: they come to the middle, and Back returns to them. A title's page
    is made again when Back returns to it; its mark goes with its history entry and finds the card in the new lists.

## Game controller

A game controller works once Settings → Navigation & Cards → Controller → Game controller is on. It is off by default and
kept on this PC, not in a profile (`ControllerSetting`, `controller.json`); off, Granary reads no controller at all (see
Always, below). Switched on, an Xbox or PlayStation pad drives the whole app from the sofa (`MainWindow.Controller.cs`;
what a reading means is decided in Core's `PadInterpreter`). Buttons count by where they sit, not by their letter: **A**
is the bottom face button (Cross), **B** the right one (Circle), **X** the left one (Square) and **Y** the top one (Triangle); **View** is
Share or Create, **Menu** is Options, the bumpers are L1 and R1 and the triggers L2 and R2. The pad goes the way the
remote's keys go, through the same code, so what the TV remote does at a page's edges, in the sidebar and on the way
back holds for the pad too. Focus the pad moves shows its ring, as the keyboard's.

On the pages, and in the minimized player's bar:

| Pad | Does |
|---|---|
| D-pad, left stick | Move focus, as the arrows. Held, they step again after 0.4 s and then about nine times a second. Left and Right on a slider set it. |
| A | Presses what has focus, as OK, a link in a text too (Notifications' Preferences in the Series view). Held for half a second it opens a card's menu instead, so A acts when it is let go. A text field does nothing yet (see below). |
| B | Back, as the remote's: a menu, flyout or dialog closes first; a page opened within a section goes back; a section's page moves focus to the sidebar, and from there Home shows; on Home's entry it asks "Close Granary?". Cancel has focus, so A keeps Granary open, as B does; Close closes it as the title bar's Close does. |
| X | Plays or resumes the focused card, as a remote's Play: on the Downloads pages a whole download from this PC, and a series' card its next episode there. With the player minimized it plays or pauses that. |
| Y | Search. |
| Menu | The focused card's menu. |
| View | To the sidebar, on the section's entry, and back to where focus was. Beside a title's page the rail opens for it and closes again. |
| LB, RB | The tab or pill before or after the chosen one, focus with it, stopping at the ends: the row focus is on, else the page's own sections (Settings' and Admin's pages in their sidebar, through all its lists; Search's Movies & Series, Movies and Series; the Downloads page's Movies and Series and a series' downloads' seasons, where focus goes to the section's first card, a section without cards stepped over, and RB from above them or the sidebar goes to the first), else the page's first row of tabs (a library's Recommended, Library and Collections). On a page without any the row of cards moves on by as many cards as the row shows, less one. |
| LT, RT | Page up and down: focus goes on row by row until most of what showed has gone by, and the page follows. Where nothing takes focus, and where nothing more lies that way (a long text under the page's last button), the page itself scrolls and focus stays. Held, they page again; both held, the way of the one pulled last, and once that one is let go the other's. |
| Right stick | Scrolls the page, faster the further it is pushed. Focus stays. While a menu or dialog is open, the stick and the triggers scroll what it shows, never the page behind it. |
| Right stick's click | Full screen on and off. |

In the full player:

| Pad | Does |
|---|---|
| A | On the picture: plays or pauses, and the bar shows. While Skip Intro (or Recap, Credits, Preview) shows: that, rather than pausing; the prompt has focus from the moment it appears (Player, "Skip pill"), and A takes it also when it could not get focus. A pill that comes back with the controls after its 10 s takes no focus and A only while focus is on it. Left and Right still seek then, and Up and Down bring the bar. On a control: presses it. |
| X | Plays or pauses, wherever focus is. |
| B | An open menu or panel closes, then the shown bar hides, then the player closes, as a remote's Back (so paused, where a hidden bar would leave a still picture, it closes at once). |
| D-pad left and right, left stick | On the picture: a seek. Each press adds the profile's skip step; held, the steps grow (half a minute after 1.5 s, a minute after 3 s, three after 5 s, five after 8 s). The seek bar shows where it would land, as during a drag, and one seek is sent half a second after the last step. A seek stops at the title's start and at its end: held on, it stays there, and a step the other way counts from there at once, not after all that was pressed beyond it. On a control: move focus; on the seek bar, seek. |
| D-pad up and down | On the picture: the bar shows with focus on Play/Pause. On a control: move focus. The volume slider is passed by, as for a remote. |
| LT, RT | Scrub back and forward while held, from 5 to 180 seconds a second by how far the trigger is pulled; the seek bar shows the target, and one seek is sent when the trigger is let go. The scrub stops at the title's start and at its end likewise. |
| LB, RB | The chapter before (first this one's start) and the next one. Without chapters, or with the Chapters button hidden in Settings, five minutes back or on, no further than the title's start or end. A seek being made is called off first, so it never lands over the jump. |
| Right stick up and down | Volume by 5, again while held. |
| Y | The audio menu when there is a track to choose, else the subtitles', else the playback settings (what Down opens for a remote). Pressed while a menu is open it closes that. |
| Menu | The playback settings menu; likewise. |
| View | The playback info, on and off. |
| Left stick's click | Subtitles off and on. |
| Right stick's click | Full screen on and off. |

With focus on a control the bar waits as long as for a remote (5 s) and then hides, and focus goes back to the picture.
In a menu the D-pad moves, A picks and B closes. A held direction stops repeating when the menu opens or closes.
Release a trigger or centre the volume stick used in the menu before using it again in the player.
During a reload and on the Playing Next screen, the player drops any pending seek and ignores held triggers.
A seek being made when a menu opens (a trigger still pulled, or a step still waiting) is sent at once, to where the seek
bar showed it. A seek made otherwise meanwhile (a key, a click or drag on the seek bar, a skip button, a chapter, the
D-pad on the focused seek bar) replaces it: the pad's is dropped unsent, and a trigger or a direction still held does nothing more until it is let
go, as after a chapter jump. A that closes the player presses nothing on the page behind it, whether it is still held
when the page shows or was let go just before.

Always:

- Only while the Game controller switch is on. Off, no controller is read at all, so a pad, a wheel or a tool that
  presents a pad to Windows does nothing in Granary; keys such a tool sends from a pad still arrive as keys. Turned off
  while a button is held, what it was doing stops at once (a repeat, a scrub, a seek being made, dropped unsent); turned
  on again, it reads at once, without a restart, and a button still held then is no press.
- Only while Granary's window is in front. Behind another window the pad is not even read, so a game played with the same
  pad never moves Granary. Coming back, a button still held is not a press.
- A stick inside its dead zone is at rest (24 % of the left stick's way, 26.5 % of the right one's, 12 % of a trigger's)
  and no activity: a stick that drifts moves nothing and does not keep the bar up. A stick is a direction from 70 % of
  its way and until it falls under 50 %, on its stronger axis only; a trigger is pressed from half way and until it is
  nearly let go.
- A pad that sleeps, runs out of battery or is unplugged changes nothing: what plays goes on, a seek it was making is
  dropped rather than sent, a button it held presses nothing (a short A that ends with the pad is no press), a button
  found down when a pad that could not be read is read again is no press either, and any pad that comes (back) works at
  once. Several pads count as one, each trigger as far as the pad that pulls it furthest.
- Using the pad counts as being there: Windows' screen saver and display timers are set back as they are for a key.
- PlayStation pads (DualShock 4, its wireless adapter, DualSense and DualSense Edge) work by the same positions, by cable
  or Bluetooth, with nothing else installed. The PS button and the touchpad do nothing. L2 and R2 count by how far they
  are pulled, as an Xbox pad's triggers, though these pads also report them as buttons from the first bit of the way. A
  tool that presents the pad to Windows as an Xbox pad works too, and the pad still counts once.

Not yet: a keyboard on screen for the search box and other text fields (A on a text field does nothing), button
pictures that match the pad, and a way to swap A and B. The bumpers do not go from one season to the next: the pills
over a series' episodes do. A library's Sort,
order and Filters are menus, not a row to step through: A opens them. Windows' folder picker (Settings → Downloads →
Change) is a window of its own that takes no controller, and Granary reads none while it is in front; the Drive select
beside it chooses where downloads go with a controller.

## Signed-out screens

Adding a server and signing in look like Silo's web login (measured 2026-10-25). `SiloAuthShellStyle` centres a
448 px card (the surface, radius 12, 28 + 24 px inside) on the background with a glow in the accent at the top left and a
light one at the top right. Above it Granary's lockup, its mark (`Assets/Logo/granary-mark.svg`, 48 px) beside its
name (44 / Bold, plain tracking, apart from Silo's ExtraBold wordmark), and "A Silo client for Windows": Granary's
identity leads these screens, as Silo's developers asked (2026-10-26). Silo's mark, the official flat cut from
siloserver.org/brand (`Assets/Brand`, unmodified, 44 px tall), only refers to the server: beside "Connect to your Silo
server" and beside the server's name when signing in (`SiloAuthMarkStyle`; see the NOTICE there). When signing in, a
server with a mark of its own (`mark_url` in its public branding) shows that instead, 44 px, as the web's
`components/SiloBrand.tsx` falls back to Silo's mark only without one; the mark last seen shows until the server
answers. The line under the name is the administrator's login subtitle, else the web's translated default (the server's
English default counts as none, as in the web's `contexts/BrandingProvider.tsx`). A server's login background
(`login_bg_url`) fills the window behind the screen, cover-cropped under a 70 % scrim of the background, as the web's
`components/auth/AuthBackground.tsx`. Granary's logo and app icon must not look like Silo's; Silo's colours and the
three-bar motif are free to use in the interface.

Granary's mark (2026-10-26) is a "G" drawn as a ring from red (#EF4444) to gold (#F59E0B) around a light play
triangle: no slanted bars, no stack. The app icon (`Assets/Logo/granary-icon.svg`, rendered to `granary.ico` at 16 to
256 px) sets it on a dark rounded tile; the exe, the window and the taskbar carry it, and the title bar shows the mark
at 16 px before "Granary". The title bar is 32 px high, as Windows' caption buttons, so the title and the buttons share
one middle line; a 1 px line (the content's border colour) runs under it across the whole window, and beside the
sidebar the content keeps only its left edge, square at the top. Left of the caption buttons the title bar has a button
of its own, drawn as they are (`SiloTitleBarButtonStyle`, 46 by 32, the glyph light grey and dimmed with them while the
window is inactive): Full screen ("Full screen (F11)"; see Full screen, below). It is not part of the drag area, so it
takes clicks. Like the caption buttons it takes no keyboard focus, so it is never a page's first focus nor a Tab stop:
F11 is the keyboard's way, and screen readers still reach it.

The window opens where it was closed (Granary's own; Silo's clients have no desktop window): on the same display, at the
same place and size, and maximized if it was, with un-maximizing going back to the size it had before. A maximized
window moved to another display (Win+Shift+Arrow) opens maximized there, and un-maximizes on that display. Closed in full
screen, it opens in full screen again, already in its first frame, and leaving full screen goes back to the window it
would have gone back to, maximized if it was. Closed in the mini view, it opens as the window that would have gone back
to; closed minimized, where it was before, as a window.
On a display of another scale it keeps its size as the scale shows it, and fits onto that display; a display that is gone
or moved never leaves it off-screen: it opens on the nearest one, as after full screen. Kept for this PC
(`window.json` in the data directory), a second after the window last moved, changed size or was maximized, and as it
closes, so a crash or Windows shutting down keeps it too; the first time Windows places it, 1440 × 900 px.

The mark moves (2026-10-26; drafts as SVG in `Assets/Logo`: `granary-mark-intro.svg`, `-loading.svg`, `-ambient.svg`).
`GranaryMark` draws it on the compositor, so it stays smooth while the UI thread is busy: the ring is a circle trimmed
to the G (composition's circles start at 12 o'clock, so the trimming is offset to the G's lower end). At start the
window shows a start screen (`MainWindow.ShowStartup`): the intro in the middle, 132 px (the ring draws itself back
from its upper end with a quarter turn, play pops in, a glint runs round, 1.7 s), then the loading loop while the
first page still loads (Home's rows, `IStartupContent`), at most 6 s in all, then the app fades in (300 ms), focus on
the first page's start (TV remote, above). A profile with downloads on this PC also waits here, for at most 5 s, for
the server's first answer, and its Downloads page comes when there is none (Downloads, above). The
player shows the loading loop (a stretch of the ring runs clockwise round at an even pace, unseen across the G's opening,
so it slips out at the upper end as it comes back in at the lower one; play breathes; 1.4 s a round) on a dark disc
while a title prepares or buffers, and small in the corner while the stream is planned anew. With Windows' animations
off the mark stands still.

- In the card: the title (`SiloAuthTitleTextStyle`, 30 / ExtraBold) over a muted lead, labelled 36 px fields
  (`SiloAuthTextBoxStyle`, `SiloAuthPasswordBoxStyle`), full-width buttons rounded 10 (`SiloAuthButtonStyle` in the accent,
  `SiloAuthOutlineButtonStyle`), refusals in a red box (`SiloAuthErrorStyle`) and the consent to an unencrypted
  connection in an amber one (`SiloAuthWarningStyle`).
- The pages merge `Themes/SiloAuth.xaml`, which gives WinUI's text boxes the web's field: the page background, a
  faint outline, one in the accent when focused (instead of Fluent's accent underline), the placeholder muted.
- Add server: "Connect to your server" and "Type the address you use for Silo." as in the apps; progress and
  refusals below the button. Under the address, "Found nearby" as the apps list it once a server on this network is
  confirmed (nothing before): up to four rows in a rounded card with hairlines between them, each a 40 px disc with
  the name's letter, the name, "On this network · 192.168.1.6:8090", an amber open lock with "Not encrypted" (every
  found address is plain HTTP; sign-in's amber consent follows), and a chevron, a spinner while it connects; Cancel
  stops either way of connecting. A found server that matches a saved one, by id or address, is not offered. A typed
  address that is a saved server still signed in opens it again and asks who is watching, as the apps' server screens
  do ("Opening Living room…"), as long as it answers as the server it was saved as. A saved one without a session, or
  one that cannot confirm it is the same server, goes to sign-in as a new one does; one that answers as another server
  has its saved session forgotten first, without telling it, so the old tokens never reach it.
- Sign in: the server's name, a refusal, a button per sign-in provider, the password form, then "Use your phone
  instead". As on the web's Login page, each provider is an outline button "Sign in with Authentik" (the default one
  first), and a line with "or" in its middle parts them from the password form; a server whose providers take no password
  shows no form. While a provider's sign-in is open in the browser its button says "Waiting for sign-in…" (the apps'
  words) with Cancel under it, and "Signing in..." once the browser came back; Granary's window comes to the front then.
  Refusals show in the red box in the web's words (the apps' for a sign-in that did not finish or took too long, and for
  one that came back from a different server). As on the web, the QR code shows on "Show QR code" (at once when the
  server offers neither a password nor a provider), framed, with the address and the code below it; the page scrolls to
  it.

Profile picker (`ProfilePickerPage`): "Who's watching?", a tile per profile, and below them Add profile (a button with the
add-person icon) while the household has a primary profile and room, as the apps' picker offers it. It asks for the
primary profile's PIN first when it has one, with the web's line "Adding a profile needs the primary profile's PIN." in
the PIN dialog, then opens the profile editor (Settings, Profiles); the new profile shows in the list read again, and
the person still picks who is watching. A tile draws the profile's picture as the sidebar does (`ProfileAvatar`, 120 px,
through the artwork cache) in the web's 2 px ring (border), so an older server's preset pictures, which are SVG, show as on the
web's picker; without one the web's letter (`getInitial`, 36 px bold in the accent on the surface). A profile with a PIN
has the web's lock in a 32 px disc (surface, hairline) at the bottom end.

## Settings

Opened from the sidebar's Settings; as on Silo's web the app's sidebar gives way to the settings' own (260 px, a shade
darker, a hairline at its edge): "← Back to App", "Settings", the current profile (its initial in a 32 px disc), the
search box (below), then the pages by group: PLAYBACK (the profile's), APPEARANCE (Navigation & Cards, Home Screen, Title Pages, Accessibility), ACCOUNT (Profiles, for the household's primary profile only; Devices) and APP (Servers, Downloads). The page open is white 6 % with text and a
mark in the accent. As on the web, the head stays and the groups scroll below it in a window too short for them all, so
Servers and Downloads stay reachable; an arrow key or a controller's D-pad or bumper moves the focus from page to page
across the groups and scrolls the one it reaches into view. Pages scroll on the right, 48 px from the sides and 56 px down, in a column of at most 1120 px at the start of a frame of
at most 1560 px that is centred in a wider window, as the web's `PageFrame` and `PageColumn` (columns, not MaxWidth on the
host, which pushed a page of short lines off the right edge; Devices takes the whole frame): the page header, then sections between hairlines (`SettingsGroup`), their title
(15 px semibold) and description (13 px muted) in a 256 px column and their rows (`SettingsRow`: label 14 px medium,
description 13 px muted, the control on the right, hairlines between rows). Where a page gives a section less than 832 px,
the title stands above the rows, and a control whose text would keep less than 200 px goes under it (`SettingsFit`); the
rows of Profiles and Devices do the same with their actions, and choices go on a second line. Selects are 220 px and 36 px high on the
page background with a faint outline, in the accent when focused; switches are only their 40 px track, in the accent when on
(Themes/SiloSettings.xaml). Every value is the profile's and saves at once; a refused save puts the control back and
says why above the sections.

**Home Screen** under Appearance follows Silo's HomeRowsPage. A page switcher and shown count sit above the row
card. Each line has a drag handle, icon, title, origin, hero badge where applicable, visibility switch and menu.
Focus the handle, press Space, use Up or Down and press Space again. The menu also moves one position or all the
way to either end. Selection supports up to 100 rows. Removing a row and resetting a page require confirmation.

Add row opens a searchable picker grouped by the kinds offered by the server. An editor shows the fields for that
kind, title count and hero choice. The list can preview a saved row. Next Up, new episodes first and Hide watched
items apply to the profile. The More menu contains export and import. Review the affected pages, skipped rows and
new server defaults before confirming import. Editing an On Now slot changes where Home shows
that row and which channels are in it (On Now rows, above).

**Search** (`SettingsSearchViewModel`, `SettingsPage.Search.cs`), as the web's settings sidebar (SettingsSearchInput.tsx,
settingsSearch.ts): a 44 px box rounded 12 px, a 16 px muted magnifier at its start and "Search settings" as its hint and
its name; while something is typed a ✕ at its end, "Clear settings search", empties it, as Escape in the box does (on
an empty box Escape goes back, as anywhere). Ctrl+F puts focus in it with its text chosen. For the keyboard, a remote
and a controller the box is one stop between Back to App and the pages. Typing narrows the sidebar to the pages that
match under their groups' headings (a group with none goes; the first one left sits close under the box), and the page
open stays chosen while it is listed. Under the box, in 12 px muted, "1 match" or "3 matches" counts the pages, or "No
matching settings", which also stands where the pages were; nothing while the box is empty. A screen reader hears the
line each time its words change. A page matches when every word typed starts a word of its name, of the text under its
title, of its group's name, of the English keywords kept next to it, or of any of its settings (a section's title, a
row's label and description, a heading, a control's name), or sits inside one from four letters on; case, accents and
punctuation do not count, letters of any script do, and a group whose name matches keeps all its pages. The texts are
those on screen, read from the pages' markup; in another language their English wording matches too. A page opened from
the narrowed sidebar comes up at the first of its settings that matched on its own, 32 px under the top (one this
profile or PC does not show is passed over); a click, Enter or a remote's OK on its entry also puts focus on that
setting, and Right from the entry goes there. A page that matches only as a whole, by its name or its group's, opens at
its top.

The search knows the pages as written, not what this profile or PC shows at the moment: a setting that is hidden here
(Audio sync offset where the server lacks it, Control Granary from your phone where the page has no row for it, the
activity indicator for someone who is not an administrator) still matches its page, which counts in "N matches" and then
opens at its top, or at the next of its matches that shows. While the page that is open is not among those listed, no
entry is chosen, and a controller's bumpers, which go from the chosen entry, do nothing until one is.

- **Playback**: Quality (preferred quality, maximum bitrate with "No limit", lower quality when buffering, and this
  connection's learned limit with Reset), This PC ("Kept on this PC, not in your profile.": Direct play without
  hardware decoding, a switch, off by default, counting from the next title, its text saying a fixed Quality can still convert a file; Read-ahead buffer (Granary's own), a
  select labelled by the size read ahead in the language's numbers, Default (384 MB), 150 MB, 768 MB, 1 GB, 2 GB and
  Auto (bitrate and connection). Auto chooses a new limit at each stream load. The description reads
  "How much of a title Granary reads ahead. More helps on a slow or unsteady network or NAS, and takes as much more memory
  while a title plays. Cache settings in your mpv.conf come first. Counts from the next title you play."; search finds it
  by cache, buffer, stutter, network and NAS too (docs/architecture.md, "Read-ahead buffer"); Up and Down in the player, a select with
  Controls and menus (the default, as Silo's TV app) and Volume (the web player's keys), which the
  player follows at its next key; Rewind on resume, the contract's words ("Skip back this far when resuming a partly
  watched item, to re-establish context. 0 turns it off."), a number box from 0 to 30 in steps of 1 with "seconds"
  after it, counting from the next resume, 0 by default: a resume lands exactly where the viewer stopped. Silo's
  contract defaults to 7; Granary departs from it on purpose, the owner's choice, because viewers expect the exact
  point. As in the Android app, a set rewind applies only to resume points 30 s in or more, never to Start over, a Watch
  Party, a restart, another file or the player's previous and next episode; Still watching prompt, a select with Unlimited, 2 to 5 episodes (the Android app's
  choices, 3 by default) and Custom, which shows a number box from 1 to 20 (the contract's highest), counting from the
  next episode; mpv configuration, see below; Show what's playing in Discord, a switch, off by
  default ("Your Discord status shows the title, the episode and the time left while Granary plays. Needs the Discord app
  on this PC."), which a title that plays follows at once (the Discord status, under Player); and Control Granary from
  your phone at the group's end, see below. Granary's own and kept on the PC, so nothing saves to the server), Player buttons (see below), Sound ("Audio on this device", as the web's device settings group it: four of Granary's own, kept on the PC and
  followed at once by a title that plays (docs/architecture.md, "Sound output"): Output device, a select with Windows default
  and the devices that are connected, where the chosen one stays listed while it is not; Speakers, a select with Automatic,
  Stereo, 5.1 and 7.1; Surround Passthrough, the Android TV app's select with its words, Automatic, DTS Core Only, Dolby Only
  and Off (the default, unlike there), what the chosen one does in 13 px muted under it, and, unless it is Off, that the volume
  is set on the soundbar or receiver; and Exclusive mode, a switch, off by default. Then Audio
  sync offset, "Shift audio earlier or later to correct lip sync on this device.", a 160 px slider from −5000 to 5000 ms
  in the Android app's 50 ms steps with the value and its unit beside it, "-250 milliseconds" in 12 px muted, as the
  web's slider reads it out; off until this device's value was read; a read that failed shows "Couldn't load your audio
  sync offset. Try again." in 13 px muted in the slider's place with a Retry outline button, as the Devices page does,
  and a server that does not know the setting (422) has no such row; a title that plays, in the mini player too,
  follows a change at once, and it is saved as this device's `player.audio_sync_ms` once it settles for a second, or as
  the app closes, or before Switch Profile and Logout; an `audio-delay` of your own mpv.conf stays while the offset is
  0 and nothing changed it in this run), Connection (the latest speed reading and what Auto plays without converting), Skipping (skip
  intros; Show marker confidence, "Show how confident the source is above the Skip Intro button. Each source rates on
  its own scale, so the percentage is only comparable within one source; turn the source line on to see which one it
  is.", and Show marker source, "Show where the skip came from above the Skip Intro button: Silo's own detection, a
  person, or the provider that supplied the marker.", both switches off by default and left out on a server from before
  settings contract 24, as on the web; auto-skip recaps and credits), Next episode ("Show Next Up": Off, When credits
  start, At end, or 10 or 30 seconds, 1 or 2 minutes before end, and a time another client stored; Off only where the server
  knows `playback.next_up_enabled`, settings contract 33, and When credits start, which is Granary's own, where it knows
  `playback.auto_play_next_preview`; while that is chosen "Count down during the credits", a switch of Granary's own, off by
  default and kept on this PC (`counts_down_at_credits` in `playback-device.json`), which its description says; then
  auto-play, and while that is on "Countdown length", 5, 10, 15, 20 or 30 seconds, Granary's own and kept on this PC as well
  (`next_up_countdown_seconds`, 10 by default, as the web has it)), Live (`LiveTvSettingsViewModel`, the web's
  `LiveBufferSetting.tsx`; only for a profile that has Live TV, on a server that knows the settings: "Live TV buffer" with
  "Server default (Automatic)", Automatic, 5 and 10 seconds extra, and an amount another client stored, for a profile that has live
  channels; and the switch for channels' logos over the picture, which a channel that plays follows at once),
  Seek controls (rewind and fast-forward intervals).
- **Player buttons** (`PlayerButtonsSettingsViewModel` on `PlayerButtonsLayout`; Granary's own, Silo's clients have no
  such editor): which buttons the right of the player's bar shows, and in which order, laid out as Navigation & Cards →
  Sidebar, with Reset beside the title while the bar is not today's: "Which buttons the player shows on the right of its
  controls, and in which order, for this profile on this PC. Some show only when a title has what they need. A hidden
  button's keys do nothing too, such as C for Subtitles." A row for
  each button in the bar's order: its icon (the player's own; Audio for the audio tracks' lines) dimmed while hidden,
  its name and, in 12 px muted, a note (Volume "Mute and the volume slider.", Sleep timer "Hiding it ends a timer that's
  running.", Audio tracks "Shows when a title has audio tracks.", Subtitles "Shows for titles from your Silo server.",
  Chapters "Shows when a title has chapters.", Watch Companion "Shows when your Silo server offers it.", Playback settings "Speed, audio delay, version and quality.", Edit markers
  "In the player's More menu. Shows when your account may edit markers.", Fill screen, Playback info and Mini view "In the
  player's More menu.", Full screen "F11 still switches full screen."), Move up
  and Move down as 32 px ghost buttons (off at the ends, where they still take the keyboard, so a remote's Up and Down go
  along each column), and the switch. Today's bar, the default: Volume, Sleep timer,
  Audio tracks, Subtitles, Chapters, Watch Companion, Playback settings, Fill screen, Playback info, Edit markers, Mini view, Full screen,
  all shown. The bar's order and More's are both this one; More stands where the first of its own buttons does. A move shows at once, while it is saved, so a held key or a remote's quick presses all count; it keeps the
  keyboard on its row, on the button pressed or, once the row is at the end, on the other one, so a remote can go on;
  after Reset it goes to the first row's switch. Without a profile acting a switch goes back.
  An open player, the minimized one too, follows each change at once, and a hidden button is off, keys included (see
  Hidden buttons, under Player). Hiding everything is allowed: the right of the bar is then empty. The transport, the seek bar, Exit and Minimize, the time and title, and the minimized player's bar stay
  as they are.
- **This PC → mpv configuration**: "Use your own mpv options from mpv.conf, such as shaders, scaling or debanding.
  They apply from the next title you play. Granary keeps the options it
  needs to show the video and follow your Silo server's choices. A wrong option can make playback worse; delete the
  file to go back to normal." On the right an
  **Open folder** link (tooltip "For shaders and other files your mpv.conf uses"), an **Open mpv.conf** outline
  button and an **Edit** outline button (named "Edit mpv.conf" for screen readers). Open mpv.conf makes the `mpv` folder
  in the data directory and an `mpv.conf` of comments only when they are missing, then opens the file in the app Windows
  has for `.conf` files, or Notepad when there is none; Open folder makes the folder and shows it in File Explorer. When
  one fails, 13 px muted text under the row says so and where the folder is: "Couldn't open mpv.conf. You'll find it in
  …", "Couldn't create mpv.conf in …", "mpv.conf in … is a folder. Rename or remove it, then try again.", "Couldn't
  open …". The next try that works clears it. Above that line, in the same text, how the player fared with the file in
  this run (`IMpvConfigStatus`, read when the page is made, when it loads and as a title opens): "Your mpv.conf was not
  used: {reason}. The log has the details." (refused at the start, or mpv refused it), "Granary stopped using your
  mpv.conf: {reason}. The log has the details." (a profile kept changing one of Granary's options while a title played),
  "Couldn't apply your mpv.conf. Granary keeps playing with the one it started with. The log has the details." (the file
  changed and a new mpv did not start for it), or "Granary kept {n} of its own options from your mpv.conf. The log names
  them."; the reason is the log's, such as "it sets
  player-operation-mode, which Granary needs to keep its own options", "it sets log-file, which Granary does not let
  mpv.conf change", "mpv refused to start with it" or "it keeps changing keep-open". Nothing when the file was used as written, when there is none, or before the player first
  started. With that line, an **Open logs** link stands left of Open folder and shows Granary's log folder in File
  Explorer (the data folder before the first log). After Granary's editor or a preset wrote the file, or Unload put it
  back, another muted line says "Applies to the next title." until a title has started with it; the status line above
  then says how the file fared (for example "Granary kept 1 of its own options from your mpv.conf. The log names them.",
  or nothing when the file is used as written or is gone). There is no button: the next load compares the file with what
  mpv read and starts a new mpv when it changed, so a change made in another editor applies too, without the line. A
  title that plays, in the minimized player too, is never cut, and nothing restarts on a save, a stop or the player
  closing. How mpv reads the file and which options Granary keeps is in docs/architecture.md ("Your own mpv.conf").
- **This PC → mpv configuration → Edit** (`MpvConfigEditorView` on `MpvConfigEditorViewModel`; Granary's own, as Silo's
  clients have no player configuration): the editor opens in the Playback page's place, in the same column, scrolled to
  the top. "← Playback" (the settings' back button style, named "Back to Playback"), "mpv.conf" as the 32 px title, and
  "Your own mpv options for this PC, in mpv's syntax. Profiles, includes and comments stay as you write them. A change
  applies from the next title you play." in 14 px muted text. Then a 420 px multi-line text box in Consolas 14 px, without
  wrapping, spelling or text suggestions, holding the file's text exactly, or the comments a new `mpv.conf` starts with
  when there is none yet (nothing is written until Save). Under it "Check" (14 px semibold) and the player's own check
  of the text as it is typed, one 13 px muted line each: "Granary keeps its own vo.", "Granary keeps its own
  keep-open, which the profile hq sets.", "This file would not be used: it sets player-operation-mode, which Granary
  needs to keep its own options." (alone, as nothing else counts then), "Granary checks the files it includes only when
  the player starts.", or "Nothing in it changes the options Granary keeps."; an option at Granary's own value, such as
  `keep-open=yes`, is not named. The check never stops a save. On the
  right below, **Cancel** (outline) and **Save** (in the accent, 8 px corners, named "Save mpv.conf"). Save writes the file whole
  (beside it first, then over it) with the line breaks the file had, and goes back to Playback; a save that fails keeps
  the editor and says "Couldn't save mpv.conf in …" in an error bar above the text. A file changed outside Granary since the editor read it is not overwritten: the editor stays open with the edits and says "mpv.conf was changed outside Granary since you opened it, so this wasn't saved. Copy your edits, then close the editor and open it again.". The text is read-only while a save
  runs. A folder in mpv.conf's place says "mpv.conf in … is a folder. Rename or remove it, then try again.", a file that
  is there but cannot be read says "Couldn't read mpv.conf in …", and one that is not UTF-8 says "mpv.conf isn't UTF-8
  text, so Granary doesn't edit it here, where saving could damage it. Use Open mpv.conf to change it in another
  editor."; each leaves nothing to edit, and Save stays off.
  Remote and keyboard: focus starts in the text at its start; Down on the last line goes to Save, Up on the first line
  to "← Playback", Left and Right between Cancel and Save, Tab as usual. Esc and a remote's Back close the editor from
  anywhere in it (Backspace only outside the text), as do Cancel and "← Playback"; with unsaved edits each asks first:
  "Discard unsaved changes?" / "Your edits to mpv.conf were never saved. Leaving now throws them away." with Discard and
  Cancel (the default). Picking another settings page, or leaving Settings, asks the same; Cancel keeps the editor and
  Playback picked. Back in Playback, focus is on Edit.
- **This PC → mpv presets** (`MpvSettingsViewModel`, `MpvPresets`; Granary's own), a row under mpv configuration:
  "Copies of your mpv.conf under a name, kept as files in the presets folder. Loading one replaces mpv.conf." with a
  **Save as preset…** outline button (named "Save mpv.conf as a preset"). Below it each preset, by name ignoring case, as
  its name (14 px) with **Load** and **Delete** outline buttons ("Load the preset …", "Delete the preset …" for screen
  readers), or "No presets yet." in 13 px muted text. Save as preset… asks for the name first: "Save as preset" / "Keeps
  your mpv.conf as it is now under this name." with a name field ("Name", focused), a muted note as it is typed ("Saves
  as HQ night." when the name has to change to be a file name, "Enter a name.", "Windows keeps this name for itself.
  Choose another."), Save (the default, so Enter saves; off while no name is possible) and Cancel. A name loses path
  separators and the other characters Windows refuses, spaces and dots at its ends, and anything past 60 characters;
  CON, NUL, COM1 and the other device names are refused. A name that is taken asks "Replace the preset …?" / "A preset
  of that name is already saved. Saving replaces it with your mpv.conf." (Replace, Cancel). Load asks "Load the preset
  …?" / "It replaces your mpv.conf. Save mpv.conf as a preset first to keep it." (Load, Cancel), then writes it to
  mpv.conf as a save does, so the change line says "Applies to the next title." Delete asks "Delete the
  preset …?" / "Its file goes from the presets folder. This can't be undone." (Delete, Cancel), and focus moves to Save
  as preset…. Each question has Cancel as the default. Under the list a muted line says how the last action went:
  "Saved your mpv.conf as …", "Loaded … into mpv.conf.", "Deleted the preset ….", "There's no mpv.conf to save yet.",
  "Couldn't read your mpv.conf.", "Your mpv.conf isn't UTF-8 text, so Granary can't save it as a preset.", "Couldn't
  save the preset …", "Couldn't load the preset …" (the list is read again, and mpv.conf stays as it was),
  "Couldn't delete the preset …".
  While a preset is loaded, a line under the row names it, 14 px medium: "Preset: HQ" while mpv.conf still holds its
  text, "Preset: HQ (changed)" once it was edited since (in Granary's editor or outside); deleting the preset's file
  leaves the line. Beside it an **Unload** outline button ("Unload the preset"): it asks "Go back to your mpv.conf from
  before you loaded a preset?" / "Changes made since are lost." (Unload, Cancel), then puts back mpv.conf as it was
  before the first preset was loaded, after any number of loads, or removes it when there was none. The line and the
  button go, focus moves to Save as preset…, the change line says "Applies to the next title." as after a save, and the muted line
  says "Your mpv.conf from before the preset is back.", "You had no mpv.conf before the preset, so it is removed.",
  "Your mpv.conf from before the preset is back, but Granary couldn't finish tidying up. Try Unload again." (the line and
  the button stay), "There's nothing from before the preset to go back to, so your mpv.conf stays as it is." (the backup was gone; the preset is no longer named) or
  "Couldn't go back to your mpv.conf from before the preset." (everything stays for another try).
- **This PC → Control Granary from your phone** (`PhoneRemoteViewModel`; docs/architecture.md, "Phone remote"), the
  group's last row: Silo's phone app on the local network as a remote for this PC. Silo's web has no wording for this, so
  the texts follow Silo's Roku app's Connect a Phone (`locale/en_US/strings.json`, `connect.*`) with "TV" as "PC"; the
  ones marked *new* have no Silo source. In other languages they name Connect a Phone and Remote Control as Silo's phone
  apps do. The label is "Control Granary from your phone" (the Roku app's "Control Silo
  from your phone"), the switch off by default and kept on this PC (`phone_remote` in `playback-device.json`). The
  description, *new*: "Silo's phone app on this network can control what plays on this PC and start titles here.
  Windows may ask to let Granary through its firewall." and, on a line of its own, "While this is on, devices on this network can see this PC's
  name and your server's address." While it is on, a 13 px muted line under the row says what it does: "No phone is
  connected." or "Connected: Elena's phone and Elena's tablet" (the phones that actively control, as the Roku app lists
  them, in a list as the language writes one), and **Connect a Phone** as an outline button at its right while it listens. When it cannot run: "Remote control
  isn't available right now." (the Roku app's) with a second line why (*new*): "This PC is not on a local network.",
  "Windows did not give Granary a port.", "No profile is signed in on this PC." or "Granary couldn't start it. The log has
  the details." (the pairing key could not be read, Windows' advertisement failed, or the listener stopped). The row
  follows the receiver only while the view shows.
- **This PC → Connect a Phone** (`ConnectPhonePanel`), a dialog over the window titled "Connect a Phone" (the Roku
  app's screen, which the phones' messages name) with **Done** to close it. In it, top to bottom: "Scan this code with
  your phone's camera and open it in Silo. Then choose Elena's PC under Remote Control." (*new*, with this PC's name; the
  Roku app's "Scan this code in the Silo app" would mislead, as the Android app has no scanner of its own); the code,
  220 px on white with its own quiet zone (named "Code to connect a phone. Scan it with your phone's camera." for a screen
  reader); the address and port, "192.168.1.20:52817", 16 px monospace (shown as on the Roku app), and under it "The phone
  has to be on this network and signed in to https://silo.example." (*new*); the connected phones, as under the row;
  "Phones can connect through this code only: Windows did not advertise this PC." (*new*) when Windows did not take the
  advertisement; **Reset pairing code** (the Roku app's, in the web's sentence case) with "Every phone has to scan the new code." (*new*) under it;
  and "Phone can't connect? Allow Granary under Windows Security → Firewall & network protection → Allow an app through
  firewall." (*new*), always. Reset pairing code asks first in a flyout under the button, as no second dialog can open
  over this one: "Reset pairing code?" / "Every phone has to scan the new code. Phones that are connected now are
  disconnected." with Cancel and Reset; afterwards the code shows the new key, or a muted line says "The new code is in
  place, but a phone could not be disconnected. It can no longer control this PC." or "Couldn't reset the pairing code.
  The old code still works." The code holds the pairing key: it is drawn only while the dialog is open, from the link the
  receiver gives then, and goes as it closes; it is never saved, logged or copied. The dialog closes by itself when the
  receiver stops listening or the switch goes off, and the code never comes back by itself.
- **Connection** (with `connection_speed_v1`): "Connection speed" with the reading as its description ("400 Mbps ·
  measured just now on Ethernet", "Not measured yet") and **Test speed** as an outline button on the right, "Testing…"
  and disabled while it runs (about 10 s). Under the row, in 13 px muted text, what went wrong, in the web's words:
  "Try again in 12 seconds" (a rate limit; it hides itself after those seconds), "Couldn't save the speed test. Try
  again.", "Couldn't measure the connection speed. Try again.". On a cellular or metered link (Windows' metered
  connection) there is no button: the description says "Speed tests are skipped on cellular, and the Cellular quality
  settings apply." or "Speed tests are skipped on metered networks.", and the Auto budget line goes. Leaving Settings
  stops a test that still runs.
- **Language & Subtitles**: spoken and subtitle language ("Original language" / "None" clear the value; a stored
  `x-silo-original` shows as the first), subtitle behaviour, forced subtitles; a 16:9 preview of the look, edited as a draft
  with Save Appearance and Discard Changes, Reset back to the default; Text (size, family, colour swatches, opacity, outline and its colour), Background & Position (style,
  opacity and colour for the box, position); Timing (the profile's subtitle offset in 100 ms steps, Reset).
- **Navigation & Cards** (`InterfaceSettingsView` on `PosterSettingsViewModel`, `BadgeSettingsViewModel`,
  `BadgePreviewViewModel`, `TitlePreviewSettingsViewModel`, `ActivityIndicatorSettingsViewModel`,
  `ControllerSettingsViewModel` and `SidebarSettingsViewModel`, the web's page of that name): Posters first, with Reset beside the title while the desktop
  apps have their own choice: Size
  (Compact, Standard, Large) and "Under each poster" (Title and details, Title only, Nothing) as the web's choice buttons
  (`SiloSettingsChoiceButtonStyle`: 32 px, outlined, the chosen one filled in the accent). A change shows on every row
  and grid at once and saves for the desktop apps. While it loads the group says "Loading…"; a failed read or an older
  server shows the web's panel instead of the buttons ("Couldn't load your poster settings", "Your server needs an
  update"), and a value of this PC's own its notice with "Use synced desktop settings". Then Badges,
  with Reset beside the title while the profile has its own (asks first: "Reset badges?"). "Show badges on posters";
  under it "Episode counts on unstarted shows", which stays while badges are off: without its switch until the profile's
  choice is read, "Couldn't load this setting. Refresh the page to try again." when it cannot be, and no row on a server
  from before the setting; while badges are on, Style as 112 px tiles, in more rows where one is too narrow, each with its "4K" on
  a dark slate (the chosen one outlined and tinted in the accent; Plate and Edge band only on a server that takes them). Under
  the tiles, on such a server, the profile's own look on top of the style (`BadgeLookPanel` on `BadgeLookViewModel`, the web's
  `OverlayLookControls`): Size, a slider from 75% to 200% with its percent on the right, saved once it rests for 0.4 s;
  Shape, Weight, Letters and Shadow as choice buttons; Fill and Text as "Style default" (a 28 px pill) and 28 px colours,
  the see-through ones over a checkerboard, the chosen one in a 2 px ring of the accent; Border as choice buttons. "Style
  default", first in each, takes a change back, and "Reset to style defaults" (outline) all of them, while there is one.
  Then the categories as a flat accordion (Media Info, Ratings & Certifications, Content Metadata, Status &
  Awards, and last Custom, the badges the server's administrators made, while there are any), each header saying "None on" or "2 of 5 on" with a chevron, its rows flush with it between hairlines: name,
  description, a muted italic hint (hidden by a combined badge, or, for Show Status, data still to
  come), Adjust while on, and the switch. Adjust opens a popover (`SiloSettingsPopoverStyle`): Position, the place on an
  80 × 120 poster: three corners and the two sides, the chosen one filled with the accent and the others outlined, the
  watch status a dashed circle top right (an older server is offered no sides); Color as Default and the web's twelve swatches, Show icon for a badge that has
  one, and, while the server has uploaded images or the badge still names one, the images (`BadgeImagesPanel` on
  `BadgeImagesViewModel`): "Icon image", a select of "Built-in icon" and the images, each 16 px high before its name, and
  "Images for values" for a badge that says one: a line per value with its select and a remove button, then a line to add
  one, its box suggesting the badge's usual values as it takes the focus and as the viewer types. An image deleted on the
  server stays as "Removed image" until another is picked. Under the group's description, on the left, a poster shows the
  badges as they are set (`BadgePreviewPanel` on `BadgePreviewViewModel`, the web's `PosterCardPreview`): "Preview",
  "Updates as you change things", Movie, Show and Requested as choice buttons (Requested where the server has that badge),
  and in a bordered panel a made-up title's card, drawn as every card is, as wide as the profile's posters in a row, or as
  the panel has room for. The web shows all samples side by side; the column here has room for one. The panel stays in sight while the group scrolls
  (`StickyInScroll`, `StickyPlace`), 24 px under the top, down to the group's end. In a narrow window it stands above the settings and scrolls
  with them. Badges the server
  cannot store (an older manifest) or whose rating it does not show (Rotten Tomatoes) are not offered; a server without
  badge settings shows its own, and the page says so. Until the profile's own badges are read, and while they cannot be, the group is dimmed and takes no
  mouse or keyboard, as a change would save the server's badges over them. Every change saves to the profile at once. Then Pages, Granary's
  own group since Silo's clients have no such settings (`TitlePreviewSettingsViewModel` on `BrowseHeroSetting`): "The top
  of Home, For You and Discover, for this profile on this PC.", with Title preview at the top ("Home, For You and
  Discover open with a large picture of the title you point at. Off, they start with the rows."), on by default, and
  Hero size ("Compact shows the first row without scrolling. Full is as tall as on Silo's web."), Compact or Full as
  choice buttons, Compact by default; both saved on this PC at once and taken by each page the next time it shows
  (Home's hero, above). Then Server activity, only for an administrator's account (`Account.IsAdmin`, on a profile),
  and Granary's own, as the web's indicator cannot be turned off (`ActivityIndicatorSettingsViewModel` on
  `ActivityIndicatorSetting`): "What your Silo server is doing, for its administrators. Kept for this profile on this
  PC.", with Activity indicator ("A button at the top right shows the streams, tasks, scans and downloads being
  prepared. Off, it never shows."), on by default; the indicator follows it at once (Activity indicator, under Admin).
  The group comes and goes with the account's role while the page is open. Then Controller, Granary's own, as Silo's
  clients have no such switch (`ControllerSettingsViewModel` on `ControllerSetting`): "Xbox and PlayStation
  controllers. Kept on this PC.", with Game controller ("On, Granary takes a game controller's input. Off, it ignores
  game controllers."), off by default, for the whole PC rather than a profile; the window starts or stops reading at
  once (Game controller, above). Then Sidebar, with
  Reset beside the title while something is hidden or moved: Server logo ("Shows the logo your Silo server's admin set in
  place of the server's name. A server without one shows its name."), then Libraries, Discover and Your Stuff, each a list between
  hairlines of the entry's icon and name (Requests, Notifications, Watch Party, Issues and Downloads: "Shows while your server offers it."), up and down
  as 32 px ghost buttons (off at the ends), and the switch; a hidden entry is dimmed. Changes show in the sidebar at
  once.
- **Title Pages** (`TitlePagesSettingsView` on `TitlePagesSettingsViewModel`, the web's page of that name and its groups
  in its order): "What a movie or show page shows and plays when you open it.", then Title ("How a movie or show is named
  at the top of its page.", the web's `TitleArtSettingsGroup`) with "Show title art" ("Use logo artwork as the title when
  available.") and "Apply to all devices" ("Use this choice on every device signed into this profile."). Under them, in 13
  px: with Apply to all devices on, in a box of white 5 % with the info icon, "Title art is on on every device signed into
  this profile. Changing it here changes it everywhere. Turn off “Apply to all devices” to choose per device again."; with
  neither PC nor profile chosen, muted, "Using the server default (on). Change it here to choose for this PC."; with this
  PC's own choice "Only affects this PC. Your other devices keep their own setting." (the web says "browser" where
  Granary says "PC"). A chosen value has "Use server default" with the reset icon under it. A refused change says "Could
  not save the title art setting". Then Sound ("Plays while a title's page is open.") with "Theme music" ("Play local theme
  music while browsing movie and show detail pages.") and "Loop theme music" ("Repeat theme music while the detail page
  stays open."), saved to the profile, this PC's own value cleared with it. Then Spoilers ("Applies to
  episodes you have not started, on every device that uses this profile.") with "Blur unwatched episode images" ("Blur an
  episode's thumbnail until you start watching it.") and "Hide unwatched episode
  descriptions" ("Hide an episode's description until you start watching it."). Each switch saves to the profile at once and
  shows on every page that shows episodes: a series' episodes and an episode's hero, Continue
  Watching and Next Up on Home and in a library, Home's banner and hero, and the player's Playing Next screen. A
  switch the server refused goes back, and "Failed to save title page setting" (the web's words) shows above the group
  until the next change. While they load the group says "Loading…"; a failed read or an older server shows a panel instead
  ("Couldn't load spoiler settings from the server.", "Your server needs an update"). Age guidance follows, with "Show advisory age"
  ("Show a suggested minimum viewer age, such as Common Sense Media's, on a title's page. This only shows the age; a
  household manager can limit a profile by it in the profile's access settings."), saved to the profile at once; open title
  pages follow it. The other groups' switches are off until the profile's choice is read, and a group the server does not
  keep is left out.
- **Accessibility** (`AccessibilitySettingsView` on `AccessibilitySettingsViewModel`, the web's page of that name, an
  eye in the sidebar): the web's page holds text size, weight and contrast beside the language and the date and time
  formats; Granary has its Language and Date & time groups, so the page's line is the settings manifest's own ("Language
  of the app's menus, buttons and messages. Separate from the audio, subtitle and metadata languages."). Language: "The language this app
  uses, saved for the active profile. Match device follows your PC's language." (the web says browser), with App
  language, a select of Match device, then each language Granary offers by its own name, in the web's order: English,
  Español, Deutsch, Français, Português (Brasil), 日本語, 简体中文. A language another Silo app chose that Granary does not
  offer (Arabic, which needs a right-to-left layout, or one Silo does not ship) stays listed under its name, after Match
  device, so saving here never clears it, with "This language isn't available in Granary yet, so Granary follows your
  device." under the select. The select is off until the profile's choice is read, which the page reads again each time
  it shows, coming back from another settings page too. A choice saves at once for the profile, as the web's does, and
  this PC's own value is cleared after it; while it saves the select stays on and keeps the keyboard, and another choice
  goes back (one at a time, as on the web). Granary loads its texts as it starts, so while the next start would show
  another language, or other dates and numbers, than this run, "Applies after a restart." stands under the select (the
  web switches at once); a choice still saving, or one this PC's own value still outranks, does not count yet. Under the
  select too, in 13 px muted: "Couldn't load your app language. Try again." with Retry, a refused choice put back with
  "Couldn’t save the app language", or "Saved, but this PC still uses its own language. Try again." with Try again (the
  web's toasts, which say browser), which a refused choice after it leaves standing. A server too old for the setting
  shows "Your server needs an update" and "The app language can be chosen once your server runs a newer version of
  Silo." instead of the group. The signed-out screens have no language menu: the web's (`AuthLanguagePicker`) switches
  at once; Granary's would apply only after a restart, and Silo's apps have none. They show the language of the last
  profile, kept on this PC, else Windows'.
  **Date & time** follows ("Choose how dates and clock times are displayed across the app. Saved for the active
  profile."): Date format, with Match device, DD/MM/YYYY, MM/DD/YYYY and YYYY-MM-DD as choice buttons, and Time format,
  with Match device, 12-hour and 24-hour, the chosen one filled in the accent as the web's (the web's "Auto (browser)" is
  the settings manifest's "Match device" here). A choice saves at once for the profile and applies at once: dates written
  from then on follow it, and pages open already follow once they word their rows again. Under them, in 13 px muted,
  "Preview: 12/09/2013 · 12 Sept 2013 · 15:04", today in the formats chosen. The buttons are off until the profile's
  formats are read, which the page reads again each time it shows; a read that fails says "Couldn’t load preferences."
  with Retry, in 13 px muted, and a server that knows neither setting offers no choice. A refused choice goes back to
  what the server has, without a message, as on the web.
- **Profiles** (`ProfilesSettingsView` on `ProfilesSettingsViewModel`; the web's `ProfilesSettings`, without Use and the
  household streams): in the sidebar only while the household's primary profile acts. The title "Profiles" and "Manage
  profile names, PINs, and access rules." with New profile (outline, plus icon) on the right while the household has room;
  once it is full, "This account can have 5 profiles. An administrator can raise the limit." in its place. Then a line
  per profile between hairlines: a 40 px avatar (the picture, else the first letter on the accent), the name (15 px
  semibold) with outline pills Current, Primary, Kids and PIN, and the line of its limits in 13 px muted ("PG max ·
  Advisory age 9 max · 2 libraries · Standard quality · No requests"); on the right Edit and Delete (outline), Delete
  held back with the web's reason under it in 12 px muted ("The primary profile can only be removed by deleting the
  account.", "Switch to another profile before deleting this one.", "At least one profile is required."). Delete asks
  first in the web's words ("Delete profile "Mila"? This action cannot be undone."). What the last action did shows
  under the title in 13 px muted ("Profile created", "Profile updated", "Profile deleted", "Failed to delete"; a refusal
  by the server, a busy server or the network in the libraries' words), "No profiles yet" in a box for an empty
  household, and a list that could not be read says so with Retry.
- **The profile editor** (`ProfileEditorView` on `ProfileEditorViewModel`, a dialog up to 860 px wide, scrolling past
  640 px; the web's `ProfileEditorDialog`): "New profile" or "Edit profile", Cancel and Save profile ("Saving..."
  while it saves; the dialog stays open until the save went through). **Profile** (a hairline box, 8 px corners): a
  180 px preview card (96 px avatar, the name or "Preview", and "Initials fallback", the preset's name, "Custom upload"
  or "Custom upload selected"), beside it Name (64 characters) and the PIN box ("PIN (optional)", "New PIN" for a
  profile with one, "4 digits"; digits only) with Remove PIN / Keep existing PIN as a link for a profile with a PIN.
  Preset avatars, where the server takes Silo's farm pictures (`farm_avatars_supported`): "Select an avatar or leave it
  blank to show initials." (gone while an image of its own is the picture), the server's categories as pills (the web's
  small buttons) in its order and words, open on the stored picture's category, then that category's 72 px pictures, eight
  to a row, each with its name as the tooltip; a press picks one or puts it back. The one picked has a 2 px ring in the
  accent, 2 px off the picture, and a check in a 20 px disc at its bottom end; the pointer shows the ring at half. The
  section shows once the server listed the pictures, as on the web; a server from before the list offers the first forty
  (Animals, Farmers, Harvest, Buildings, Machines). A server that does not take them shows no presets, as
  the web and Silo's apps. A stored picture that is none of those listed (an older server's) shows in
  the preview as it is, over "Profile avatar", and stays until another is picked. Where the server keeps uploads, Custom
  upload with Choose image (JPEG, PNG or WebP; a file over 10 MB or of another kind says why and is not kept), Remove
  selected file and Delete image; elsewhere the web's "Custom uploads are unavailable" box. **Access**: Kids profile
  (seeds PG, limited libraries and no requests, leaving what was set by hand; off takes every limit away), Maximum
  content rating, Maximum advisory age with its help and Hide titles without an advisory age (only where the server
  takes them), Maximum playback quality, Library Access (the primary profile's note, else Restrict libraries and a
  check box per library, hidden ones included) and Allow requests (where the server takes it). Errors show under their
  field in the critical colour ("Enter a profile name.", "A profile with this name already exists", "PIN must be exactly
  4 digits.", "Choose at least one library."), a full household or a refused save at the bottom.
- **Devices** (`DevicesSettingsView` on `DevicesViewModel`; the web's Signed-in sessions and Your Devices on one page,
  without the household view and the per-device settings editor): the title and its line with Refresh (outline) on the
  right, then what the last action did in 13 px muted text ("Session signed out", "Couldn't forget"). **Signed-in
  sessions** (only for the household's primary profile, or an administrator without a profile, as on the web): "This
  device" with Granary's own sign-in, then "Other signed-in sessions", each a line between hairlines: a 36 px outlined
  icon by kind (computer, phone, TV, unknown), the name ("Chrome on Windows", or the name a client sent) with a "This
  device" pill on Granary's own, and "Active now" (green) or "Last seen 3 hr ago" · "Signed in 10/1/2026, 8:00 AM";
  on the right Sign out (outline; "Sign out this device" on Granary's own) and Details with a chevron, which opens the
  last seen, signed in, IP address at sign-in, expiry and User-Agent below. Sign out asks first in the web's words
  ("Sign out Chrome on Windows?" … "This client will lose access on its next authenticated request."); on Granary's own
  it signs Granary out of the server and back to sign-in, and the question ends with the downloads that go along when the
  account has some on this PC ("1 download (1.5 GB) on this PC is deleted with it."), and of progress watched from this
  PC that could not be sent ("Progress in 2 titles is not on your Silo server yet and is lost with it."). "No other signed-in sessions." when there are none, "Load more
  sessions" while the server has more, and the web's line on what Last seen records. The server without session
  management says "Signed-in session management is unavailable on this server."; a failed read "Couldn’t load sessions.
  Try again." with Retry. **Your Devices**: grouped as the web's list, USING NOW, THIS WEEK and EARLIER, a line per device:
  a 40 px disc with its kind's icon, its name (the profile's own, else the reported one), "Reports itself as Apple TV"
  under a name of the profile's own, and "TV · 2 days ago · 3 things set differently" ("Desktop · using now · nothing
  changed here" for this PC); on the right Rename (while the server names devices; the name becomes a 260 px box with
  Save and Cancel, and an empty name shows the reported one again), Use profile settings (while something is set
  differently; asks first) and Forget (not on this PC; asks first). "No devices yet. They appear here as you sign in on
  them." when the profile has none; a device the server no longer knows says "That device is no longer listed." and
  the list is read again. When another server or profile is picked while the page is kept, both lists are read again
  for it. An action started on the old lists sends nothing and says "The server or profile changed. The lists were read
  again."
- **Servers** (`ServersSettingsView` on `ServersViewModel`; the apps keep the server under Settings too): the title and
  its line with Add server (outline) on the right; then a line per saved server between hairlines: a 40 px disc, the
  name (15 px semibold) and "https://silo.example · Signed in as alex" (13 px muted, trimmed), the Active pill in the accent or
  Switch, and More (…) with Sign out and Remove… (asks first). Sign out, as the profile menu's and Change password's,
  asks first only when the account has downloads on this PC, which go with it, or progress watched here that could not
  be sent: "Sign out of NAS?", "2 downloads
  (3.0 GB) on this PC are deleted with it.", Sign out and Cancel. Remove asks "Remove NAS?", "Granary signs out of this
  server and forgets it. You can add it again later." and, when downloads of any account there are on this PC, a blank
  line and "2 downloads (3.0 GB) on this PC are deleted with it." (without the size when it does not come within 5 s,
  "Any downloads on this PC are deleted with it." when not even they can be read in time), then, when progress watched
  from this PC could not be sent to the server, "Progress in 2 titles is not on your Silo server yet and is lost with
  it." (the sign-out's question ends with the same sentence), Remove and Cancel. The sign-in screen's "Change server" (the apps' words) still
  opens the standalone servers page, which shares the question before removing.
- **Downloads** (`DownloadsSettingsView` on `DownloadSettingsViewModel`, Granary's own: the web has no downloads, and the apps
  keep these on the device): "Where downloads go and when they run, on this PC.", then This PC ("Kept on this PC, not in
  your profile."): Folder ("New downloads go here. Downloads you have stay where they are."), the full path in 13 px
  (selectable, wrapping at 360 px) over Open, a link that shows the folder in File Explorer (made first when nothing went
  there yet), and Change (outline), Windows' folder picker starting in Downloads; a folder Granary can't write to, or a
  drive's or a share's root, is refused with "Granary can't save downloads in that folder. Choose another one." in the
  error bar above the sections, and a folder that would not open says "Couldn't open <folder>." there. Drive, while the
  PC has more than one ("New downloads go to a Granary folder on the drive you choose. Change picks any folder."), a
  select of its disks and removable drives with their free space ("D: · 200.0 GB free") and its mapped network drives by
  letter alone ("Z:": asking a share that went away keeps Windows waiting), read for 5 s at most once the qualities show,
  and without them the row stays away; the folder's own drive chosen (none for a share), and a drive chosen while
  another is still being checked wins over it: another one takes
  `Granary\Downloads` on it, or the default folder on the default folder's drive, refused as Change refuses. It is how a
  controller chooses where downloads go: Windows' folder picker is a window of its own, which takes a mouse, a keyboard
  or touch but no controller, and Granary reads no controller while another window is in front (Game controller,
  above), so a controller's A on Change opens a picker only a keyboard or a mouse can close. Download on metered
  connections, a switch, off by default ("Off: downloads wait while Windows says the connection is metered, such as a
  phone's hotspot."). Simultaneous downloads, the Apple app's select of 1 to 4, two by default ("How many downloads come
  at once."): more start at once when it goes up, and the ones under way finish when it goes down. Storage limit for downloads, Granary's own (no
  Silo client has one): a slider from 0 to 4000 GB in steps of 10 with its value beside it ("No limit", "250 GB"), saved once
  it rests for half a second ("Downloads don't start past it, and a monitored series' new episodes wait at it. Nothing is
  deleted to make room."). Download quality (the settings contract's name for `downloads.default_quality`), a select of
  Original and the presets labelled as the apps label them ("10 Mbps · up
  to 1080p", with the tallest output your server names, else the server guide's), its line the Apple app's footer for what
  your server offers ("Original prefers source quality and may prepare a compatibility file if this device needs one.
  Bitrate presets are prepared on the server when the original is larger, at up to the resolution shown. This is the
  default for every download and monitor; the download dialog can change it.", its last sentence "This is the default for
  every download; the download dialog can change it. Monitored series download in original quality." on a server whose
  monitors keep no quality; the Apple app's "Download sheet" is the download dialog here). Keep watched downloads, a switch, off by default as in both apps, with the
  settings contract's own words for `downloads.keep_watched` ("Do not suggest reclaiming space from downloads you have
  finished."): on, the Downloads page suggests nothing. Notify when downloads finish, a switch, on by default, Granary's
  own ("A short message when a download finishes or fails: in Granary's window, or as a Windows notification while
  Granary is in the background."): off, neither the notice nor the notification comes (Downloads outside their page,
  Layout above). Readable file names, a switch, off by default, Granary's own ("Each finished download also shows under
  its title in a folder named Readable in the downloads folder, for other players. Takes no extra space; needs an NTFS drive."): on, each
  finished download gets a hard link under its title in `Readable` (docs/architecture.md, "The Readable folder"); off,
  they go again. Then Monitoring defaults, the Apple app's section ("What a new monitored series starts with. Each one
  keeps its own.", Granary's words): Delete after watching, a switch, off by default; and the storage limit, the Apple
  app's stepper as a number box with spin buttons, 0 to 1000 GB in steps of 5 (a number typed in is held to them), its
  row named as the Apple app names it ("Storage limit: 25 GB", "Storage limit: Unlimited" at 0). They only fill in the
  download dialog's Monitor for a series not monitored yet. Each saves on this PC at once (`download-settings.json`; the
  storage limit for downloads once its slider rests). Last, the Apple app's Storage: Used, what this profile's downloads
  take on this PC ("3.0 GB", as the queue counts them), and, while it has some, Remove all downloads ("Deletes this
  profile's downloads from this PC. Nothing is deleted from your Silo server.", Granary's words) with an outline Remove
  all in red, which asks the Apple app's "Remove all downloaded files?" with Remove all and Cancel, then deletes each as
  Delete does; the episodes waiting for your Silo server's download limit go first, so none of them starts again. It is
  offered also while only such episodes are there (the first of a season refused), and removes them.

## About Granary

The entry directly below the profile opens its own page in the main sidebar. The profile menu still offers Switch profile,
Change server when available and Sign out. The page uses the same scrolling column as Settings.

- **About Granary** (`AboutPage` on `AboutViewModel`, as the apps' About with Version and Acknowledgements): Granary's
  mark (64 px), name and "Version 0.2.0", what it is and that it is not an official Silo app. Updates: the state in one
  line ("Granary is up to date.", "Downloading Granary 0.3.0… 43%", "Granary 0.3.0 is ready. It installs when you
  restart or close Granary.", "The update to Granary 0.3.0 couldn't be verified, so it wasn't installed. Granary will
  try again later.", why a copy does not update) over "Last checked today at 2:05 PM" (the time as the format locale writes it), Check for updates (off
  while it looks, or when the copy cannot update) or Restart now once a release is ready, and "What's new in 0.3.0"
  from the notes its signed package carries. Below it the Automatic updates switch ("Look for new versions in the
  background and install them when Granary closes.", on by default, named by its row for screen readers), only for a
  copy that updates itself; a copy that doesn't shows what it showed before. Off, the section's description says
  "Granary looks for a new release only when you check, and installs it only once you choose to.", the state reads
  "Automatic updates are off." until a check, and a release found reads "Granary 0.3.0 is available." with Release
  notes (a link to its GitHub release; nothing of it is shown in the app before it is verified) and Download and
  install. Once downloaded and verified it reads as ready, with its notes and Restart to update, and stays so when the
  switch is used afterwards; a download that fails reads "Couldn't download Granary 0.3.0. Check the connection and
  try again." with Download and install still offered. An update downloaded before the switch was turned off is held
  back: it shows as available, Download and install readies it without a second download, and turning the switch on
  again readies it with the notice. What's new: this version and the one before it from CHANGELOG.md as shipped, a release per heading ("0.2.0 · Oct 27,
  2026"), its groups in small muted capitals and bulleted items. License and source: the license row names the AGPL with its platform
  library exception, which has a row of its own; View opens LICENSE, PLATFORM-EXCEPTION.md (shipped beside LICENSE)
  and THIRD_PARTY_NOTICES.md in Notepad, Open the repository. Troubleshooting: the data and logs folders in Explorer.

## Admin

For an administrator (`Account.IsAdmin`) the sidebar offers Admin above Settings, as the web's does. As Settings, the app's
sidebar gives way to the area's own (`AdminPage`, 260 px): "← Back to App", "Admin", MONITOR with Dashboard,
Activity (the web's "2 live" in red beside it while streams run), Insights and Logs, MANAGE with Libraries, Requests,
Issues, Users and Downloads, CONFIGURE with Scheduled Tasks, in the order of the web's topics, and BUILD at its foot
("1715 · 13ad7a74", "dev build", "load failed"). A page in it, as in Settings' (`SiloSideNavItemStyle`, the web's `SideNavItem`), is
a pill 12 px in from the edges with an icon and 13 px medium text, muted until the pointer is on it; the open one is in the accent
on a grey fill, with the accent's 3 px mark at the sidebar's edge. Logs (Server Log, Client Diagnostics) and Users (Users, Devices)
are topics (`SideNavTopic`, `AdminTopics`, the web's `SideNavTopic` and `useAdminNavTopics`), as every topic of the web with at least two
of its pages in Granary; a page alone is an entry of its own. A topic's heading is a pill as a page's, with a 14 px chevron at its end,
muted while folded; pressing it only opens or folds it. Its pages stand under it without icons, 12.5 px, along a hairline under the
heading's icon, the open one in the accent with a 2 px mark on that line. The open page's topic is open, also when a link leads
into one folded by hand. Any other opens beside it and folds again once a page outside the open one's topic opens, and each visit
starts anew. An opened topic scrolls into view, focus on a page that folds away goes to the heading, and a controller's bumpers
go through folded pages too, which opens their topic. A screen reader hears a heading expanded or collapsed. As in Settings, the head and
BUILD stay and the pages between them scroll in a window too short for them. Request integration settings open in Silo web. The pages switch inside
the area, not in the app's history, so Back to App leaves it in one step. Pages scroll in a centred column of at most
1560 px, 40 px from the sides and 56 px down, each under the page header. The same 8 % accent glow as on the other pages
stays at the top of this column. Cards use the surface colour with a hairline and 16 px corners. Administrators can send
commands on Activity, decide requests, handle issues and manage accounts, invitations and invite codes.

The accent stands where the web has it: the page open in the sidebar, primary buttons, a chosen time range and what waits for someone
(requests that need approval, an open issue). What is only chosen, such as a device or how devices are grouped, is grey. A badge
(`AdminWebBadgeStyle`) is 12 px medium with 10 px corners in one of the web's variants (`WebBadge`): the accent for what waits, grey for what
is settled, a border alone, red for what failed, or green, amber or red words on a tint. A text that names no font is in Silo's: the page's
host sets it.

- **Words**: the web's admin pages', by their keys, so they come in the language on screen: the area's sidebar, the
  Dashboard's widgets, Activity with its IP lookup and a stream's commands and answers, and the activity indicator
  below. A heading the web writes in mixed case and shows in capitals is put in capitals by the language's rules
  (MONITOR, BUILD, PLAYBACK METHOD, STREAMS). Granary's own, under keys of its own in all its languages: what only Granary
  has (Auto refresh and its "Every 10 s", the question before Terminate, "Scans may be running", the refusals of an
  account that is no administrator, Address and Look up in a stream's details) and the names a screen reader alone
  hears where the web has none (the address box, the filter box, a user's row, a method that filters). Dates, times,
  sizes and rates are written as the web writes them in the format locale (docs/architecture.md, "Texts"), their units
  as the web writes them in every language.
- **Icons**: the pages have the web's, in its sizes and colours: `HudIcon`, and `IconLine` where one stands beside a text, in markup;
  `AdminIcon` in the views built in code. Most are 12 to 16 px and muted or in the colour of their button's text; a warning is
  amber, a failure red. They are on buttons (Scan, Stop, Match, Ignore, Approve, Forward), in search boxes, before badges and
  notices, on a stream's lines, in the library editor's sections and type buttons (20 px over the name), in a 28 px tinted square
  on a tile of Catalog Health, and pale over the sentence of an empty list (32 px at 20 %). `AdminIcons` in Core says which one a
  state or a kind has. An icon stands at the middle of its text, or at the first line of a text that wraps; the text gets the room it
  leaves and wraps or is cut there. A screen reader passes all of them by, and a button keeps its text as its name. Where
  Granary already had a Segoe glyph in the same place (the Dashboard, menus, back links), that one stays.
- **Scheduled Tasks** in Configure follows the web's `AdminTasks.tsx` and `AdminTaskDetail.tsx`. Each category has a
  rounded panel with a row per task, its timing, outcome and Run Now or Stop. Progress replaces the timing during a
  run. A title opens its description, saved schedule, history and, for metadata refresh, queue health. Interval,
  daily, weekly and startup triggers have separate fields. A conflicting edit shows the current schedule beside
  the draft before another save. Manual tasks have no editor.
- **Dashboard** (`AdminDashboardView` on `AdminDashboardViewModel`, the web's default arrangement without Customize or
  Scan): "Dashboard" and its line, "Updated less than 1 minute ago" and Refresh ("Refreshing..."); read again once a
  minute while shown. Six tiles (Active Streams, Egress now, Profiles · 24h, Total Movies, Total Shows, Storage: label and
  icon, the value 28 px extra bold, a muted line, "Unavailable" in red when its source failed), 3 + 3 where six do not
  fit (`ColumnsPanel`). The health strip: Version, Uptime (amber with "restart required"), Postgres and Redis ("OK" and
  the latency, "Not configured" / optional, red "Unreachable"), Nodes (healthy of enabled, amber below all), Errors · 24h
  (red above none, with the warnings). Now Playing: a card a stream, two a row and four at most (the poster dimmed with
  "Paused", the title opening it, "S1 · E3 — Dark", the method tag in the web's colour, client and profile pills, the
  account's initial and name, "5m ago"), "View all 6 streams ›" and "+2 more active streams" opening Activity; "Nothing
  playing right now" when idle. Playback activity · last 24 h: stacked hour columns (direct play `#5F74EE`, direct stream
  `#169E88`, transcode `#BF7F22`, 2 px apart, rounded on top; a column's tooltip counts them) with the legend and the
  session count (`PlaybackChart`). Egress · last 24 h: the rate over gridlines at human numbers, a fill at 12 %, the line
  broken where the sampler wrote nothing, "Total 4.1 GB" and "Peak 133 Mbps" (`RateChart`). Top titles and Most active
  profiles · last 7 d: eight rows each, the rank, the name (a title opens), the plays and watch time over a bar of the
  busiest row's share. Libraries (an icon box, the name, "Movies · 1 path" with the kind in the web's words, a green or
  grey dot) and Users (the eight
  most recently active: initial, name, an "owner" or "admin" badge, the email, "Last active", Active or a red Disabled).
  Recent Activity: "alex (Kids) started watching Dark", "5m ago · Granary 0.3.0". Each card says its own failure in red.
- **Diagnostics** follows Silo Web's `AdminDiagnostics.tsx`. The client uploads switch and retention period sit
  beside the title. The six filters wrap above an eight-column list. Opening a row places the detail sheet at
  the right edge. The sheet includes device information, crash summary, links to correlated logs, report sizes
  and the original JSON manifest. Only ready reports offer a download. Deletion requires a second confirmation.
- **Activity** (`AdminActivityView` on `AdminActivityViewModel`, the web's Activity): "Activity", "2 active streams across
  1 node", the live badge, Refresh, and "AUTO REFRESH · Every 10 s" where the web says its realtime state (Granary
  reads the streams again every ten seconds). A notice bar for what a command or Refresh answered. IP Lookup (an
  expander): an address, Lookup or Enter, the accounts seen there over 30 days (User, First Seen, Last Seen, Requests),
  Load more. PLAYBACK METHOD: one bar of the methods' shares and their legend, each a toggle that filters (the others
  dim); BY ROUTING NODE with more than one node. The filter box ("Filter by user, media, client, or node..."), Movies,
  Series, Silo Direct with its count (only while a stream uses it or the filter is on), Clear filters, "Showing 1 of 2
  streams". A card a stream, newest first: poster, title, "S1E3 · Dark", the account, profile, method tag, the Silo Direct
  badge (`SiloDirectBadge`: 10 px on a tint of the primary colour, its meaning in the tooltip; also in Insights' cards and
  table and on the Dashboard's Now Playing) and client, "Silo for iOS 1.3.0 (31)"; then the web's two conversion lines (12 px), the video's behind lucide's Film
  and the audio's behind AudioLines: an untouched stream's source alone, muted ("HEVC 2160p", "TrueHD 7.1"), a converted
  one's "HEVC 2160p → H.264 1080p" in the text colour, and after a video transcode its encoder in a small outlined chip
  ("HW QSV", "SW"); a line too long for the column is cut with an ellipsis, the chip staying beside it. As on the web,
  the row no longer names the container or "Audio Transcode" (the audio line shows the
  conversion; the container is in Details). Beside them, in a column 140 px wide, the web's bitrate cell: the rate the
  viewer gets ("8.0 Mbps", 12 px), a muted line of what it is measured against ("limit 4.0 Mbps · source 20.0 Mbps", or
  either alone; 11 px, wrapping), and a bar 4 px high on a 128 px track of the delivered share of the source, shown while
  both rates are known: amber (the web's warning) while a transcode encodes to a limit, green (success) otherwise. On the
  right Terminate (which asks first) beside a menu of Pause or Resume and Message… (a player that takes live commands)
  and Stop, "Session active 5:00" as the web's row says it, the position and its bar. In a narrow window the rate and the
  actions go under the title and its lines (`SettingsRowPanel`). Details (an expander that stays open across reads): container,
  video, audio, Bitrate (the delivered rate, with the web's outlined "limit 4.0 Mbps" tag while a transcode has one),
  route, client with its build, and the address with Look up, which opens IP Lookup on that address and scrolls to it, as
  the web's. "No active streams" or "No streams match your filters" when nothing shows. The page's subtitle stays
  "2 active streams across 1 node": the web's summary line after it (video transcodes, the bandwidth out, remote and
  paused streams) is not taken yet.
- **Logs** follows Silo's `AdminLogs.tsx`. The stream indicator sits beside the title, above a shared playback
  filter, a session summary and the Application and Audit tabs. Each has its own filters and table. As the window
  narrows, some columns move into the end sheet where all fields and the full message remain selectable. The short ids of
  Session, Playback and Request get a column only once it shows them whole.
  Browse history pauses the stream. A filter or tab change returns to live results.
- **Insights** follows the web's `pages/admin-insights/AdminInsights.tsx`. The title, subtitle, History, Reset and Refresh
  sit above the underlined tabs, which start a second line in a narrow window. Activity opens first. Up to eight streams default to
  cards, larger groups to a table. An explicit layout choice sticks on this device. Both layouts show the connection
  state, search and method, type and node filters, a sort order and the controls for each session. Details include
  an on-demand FFmpeg log excerpt. The subtitle queue can page in either direction and cancel an active job.
  If a page fails, the current list and recent history stay visible. The same button retries that page.
  - The shared toolbar starts at 30 days and offers seven or 90 days, one year, all time and two inclusive dates.
    The chosen range is on the accent at 15 %. Library, account and timezone picks appear where the web offers them, at the
    toolbar's right end. The page keeps the filters between tabs.
  - Playback shows starts, watch time, completions and peak streams above the volume chart, weekday and hour heatmap,
    daily peaks, viewing patterns, active viewers and end reasons. Cards wrap, wide tables scroll horizontally, and
    hovering or focusing a chart bucket shows its counts. The web's chart choices use native selectors. A bar row
    draws its fill behind the rank, label, value and secondary counts, using the section's own colour.
  - Problems appears on supporting servers. Its cards, timeline, group breakdown and lists of sessions and refused
    attempts follow `ProblemsTab.tsx`. The three tables have separate page sizes and cursors. A session opens its
    playback details. The selected time zone applies to the charts, coverage, rows and session details. Groups
    without a key cannot be selected. Older servers show truncation notices. Filters last for the current view.
  - Titles ranks movies, shows and libraries by plays, watch time or viewers. Library shows coverage, genres, ratings,
    a column chart for decades and first-play waits. Coverage uses a fixed 0–100% scale across libraries.
    People searches and sorts accounts and expands their profiles. A person's detail opens the account, history,
    titles and clients scoped to a profile or the whole household. A title links back to its viewers, the media
    page and the history of the movie or series. History labels each session by its start time. Closing a dialog
    discards pending results. A library row narrows the current report.
  - Every app shows its build beside its version, "1.3.0 (31)", unless the build says the same: in the live streams, the
    history, Problems (a line of its own under the client), app versions, Devices and Issues. The history dialog has a
    Silo Direct button that reads only those sessions, and the badge under their method.
  - Downloads (`DownloadsTab.tsx`) appears on supporting servers, after Bandwidth: every file the server sent outside a
    playback session. All, Active or Playback speed (with a note that this is a hint, not proof) sit beside the
    heading. The table has the start over how long it took or "Active", the file over its episode and kind of request,
    the account over its address, the app over its version and user agent, what was sent over the number of requests,
    and the speed as a multiple of the file's own with an amber "At playback speed" badge. Longer lines are cut and
    show whole in a tooltip. Load more keeps the focus. Account and timezone apply, the library does not.
  - Devices shows client and codec compatibility, transcoding, resolution, app versions and track use. Bandwidth and
    AI use server-wide daily series with source, provider, model and feature breakdowns.
  - On servers with a versioned dashboard layout, Add to dashboard appends a supported report widget. The link
    for an existing widget goes to the native Dashboard. Granary shows the pinned reports below its regular cards.
    Refresh reloads both sets of cards and stays busy until both finish. Returning to a fresh dashboard still
    reads the saved layout so a newly pinned chart appears straight away.
- **Libraries** (`AdminLibrariesView`, following Silo's `AdminLibraries.tsx`) has a sortable list, Scan Activity and
  Catalog Health. Desktop rows have a type icon, name, folder link, status badges, last scan, scan or stop,
  edit and an overflow menu. Narrow windows use cards. Drag the grip or move by one position from the menu.
  A scan reads files. A separate dialog offers missing-only or full metadata refresh. Check Mount reports each
  root. Cleanup needs a current guard warning and confirmation. Deletion requires the library name.
  - The editor separates General, Folders, Metadata and Advanced. The folder picker browses the server, including
    multiple selections. The poster picker reads a local JPEG, PNG or WebP up to 10 MiB. The form explains AI
    access and offers only settings applicable to the media type. Save and Cancel stay below the scrolling form.
  - Activity groups scans by library, lists pending paths and shows metadata refresh history. A measured scan
    uses the number of processed files divided by the total. An unknown total uses an indeterminate bar.
  - If the server saves a match, override or ignore decision but the list fails to reload, the dialog closes.
    A warning asks for a refresh. The previous row is no longer actionable.
  - Health tiles open the unmatched list, unlinked episodes when supported, matcher backlog, ambiguous roots,
    skipped roots and stale IDs. Match shows provider candidates for an explicit selection before applying one.
- **Requests** (`AdminRequestsView`, following Silo's `admin-requests/RequestQueue.tsx`) opens on Needs approval
  when any requests await a decision. Otherwise it starts on In progress. Failed and Done have their own tabs.
  Counts cover the whole queue. Search by title, filter by media type or select a requester to see just their requests.
  Open a row for its history, progress and delivery targets. A pending request offers Approve and Decline. The dialog
  for declining or cancelling accepts an optional reason. A failed delivery offers Retry or Close. A reload keeps the
  chosen filters and reflects decisions already made by another administrator. Settings opens Silo web.
- **Downloads** (`AdminDownloadsView`) follows Silo's `AdminDownloads.tsx` and `admin-downloads/`. The storage page starts with five totals, actionable warnings and one card per location. The disk meter fits in-use, cached and untracked files into the measured directory, then shows other data and free space. A separate bar measures the configured budget. The preparation tab shows queue states, workers, progress, requesters, actions and the last 12 FFmpeg lines. Prepared files, device copies and history use filters and paged tables that become labelled cards in narrow windows. A device action names the profile and offers to pause monitors. Individual revocations never pause monitors. Including files still in use requires opting in. Server-wide settings and the full filtered FFmpeg log open on the server.
- **Issues** (`AdminIssuesView` on `AdminIssuesViewModel`, the web's `pages/admin-issues`) has the open count beside it
  in MANAGE for an acting administrator. The queue opens on Open, with counts on all three status tabs. Pick a
  category or search after a 300 ms pause. Each row has the poster, report count, latest description and tracker
  state. A notice when reporting is turned off links to the server's Issues settings. Existing reports stay available.
  - An issue opens in place with a card per reporter. Playback details, client observations and server paths expand
    separately. The tracker section shows the state, last check, error and external issue link where provided.
    Failed or unsupported submissions can be sent again while the issue is open.
  - The timeline names who can see each message and shows its relay status. Reply on a card selects just that
    reporter. The editor can also address everyone. Resolve and Dismiss ask for an optional note to reporters.
    Closed issues offer Reopen. Delete asks first. If the issue changed meanwhile, the detail reloads for review.
- **Devices** follows Silo’s `pages/AdminDevices.tsx`. A fleet summary, override density and grouping controls
  sit above saved views and filters, the device groups and a detail panel. On narrow windows the panels stack.
  Ctrl+F focuses search. Ctrl+K opens the available admin destinations. The profile tabs show which settings
  override the profile and which they inherit. A preview accompanies the subtitle appearance and brightness
  editors. Resetting one key and resetting a profile both require confirmation.
- **Users** (`AdminUsersView` on `AdminUsersViewModel`, the web's `pages/AdminUsers.tsx`): "Users", its line, and on
  the right the web's badge "Public signups on →" (emerald outline) or "Public signups off →" (secondary), shown once the
  settings are read, Access Groups (outline, small) and + Add User (small). The badge and Access Groups open those pages
  of the server's own web app in the browser (its sign-in settings, its Access Groups), which Granary does not have
  (`AdminWebLinks`: fixed paths of the server's address, http or https only); so do the links in the notes below (the
  Downloads, Email and General settings). "User administration is unavailable." (and every action off) on a server without it, "Could not load users."
  with Reload users when the read fails (a list read before stays up). Every account is read, 200 a page, as the web
  reads them; the search ("Search by username or email..."), the group filter (All groups, each group, No group; admins
  only under All groups) and the sort happen here. The table, in a card: Username (opens the account), Email, Role (the
  web's lowercase "owner", "admin" or "user" badge, filled for an admin), Group (muted "No group", a dash for an admin),
  Status (Active, or a red Disabled), Created and Last Active ("2d ago", "Never"; the full time in a tooltip), and the
  row's Edit and Delete where the viewer may (`AdminAccountRules`, the web's `lib/accountOwner.ts`: never the Owner's or
  one's own Delete). Each heading but Group sorts, and again turns its order round; dates start newest first, the never
  seen last. The table is never narrower than 960 px: a narrow window scrolls it sideways (`SidewaysTable`), as the web's
  `components/ui/table.tsx` does, and so do Invitations (1000 px), Invite Codes (840), Diagnostics (1000) and the tables of Insights. Below, 25, 50 or 100 rows a page: "Showing 1-25 of 140", the page size, Previous and Next. "No users match
  your search or filter." when nothing is left. Not taken: the web's View as and an account's playback history.
  - **The admin dialogs** are dressed as the web's `DialogContent` (`AdminDialogs`): 24 px padding, 12 px corners, a
    hairline, the page's #141417, 512 px wide (672 for Add User). The title (18 px semibold), its line (14 px muted) and
    the X top right are the dialog's own content, and so are its buttons, laid out as the web's: one full-width button, or
    Cancel (ghost) beside the action on the right. The title and the buttons always show: only the body between them scrolls, its scrollbar in a 16 px gutter of its own, and the dialog is capped at the window's height, fitted again when the window is resized. The fields follow the web's Tailwind values (`Themes/AdminForms.xaml`):
    labels 14 px medium, boxes and menus 36 px with 10 px corners, hints 12 px muted, bordered cards with 10 px corners,
    choice cards with 16 px corners that turn amber when picked.
  - **Add User** (the web's Create User, `components/admin/users/CreateUserForm.tsx`): the title and X, "Create a default
    profile" (with "(unavailable; ...)" where the server cannot), the line tabs Account, Access and Limits over a body
    that scrolls at one height, then a hairline and one full-width Save; the X and Esc close it, Enter in a box saves.
    Account: Username and Email side by side, Password with the small "Require change at first sign-in" switch under it
    (on the left, its label beside it) beside Role, a compact menu (User, or Admin for the Owner only, else the web's
    note). Access: Group (a full-width menu starting on the default group; off for an admin with "Admin accounts can't
    join groups."), the Marker Editing (on) and Metadata Curation (off) cards with their switch on the right, then the
    web's `PolicyAccessFields` (`AdminPolicyFieldsView` on `AdminPolicyForm`): Library Access with "Inherit from group"
    and its switch ("Inherited: 2 libraries" below, or a row a library, each with its switch, Disabled badge and kind),
    the web's info line where downloads or their conversion are off on the server, Downloads and Download transcodes side
    by side, and Media requests, each a card with a menu ("Inherited: Not allowed", Allowed, Not allowed); a card in half
    the width has its name and line on top and the menu under them, as the web's row wraps there. Limits: Max
    streams and Max transcodes, then the remote and local bitrate caps, two a row, each with Override and its switch on
    the right and the default in a dashed box ("Inherited: Unlimited") until overridden; a limit's box then starts from
    what it inherits, with the web's help line ("0 = unlimited"); a cap's menu offers Unlimited, 40 to 1 Mbps and Custom,
    which takes Mbps beside it. Video and Audio transcoding cards, Max playback quality (a full-width menu, the default
    "Inherited: Any", then Any, Standard, 4K, with the choice's line under it), and Max profiles. Each default names
    where it comes from and what it is now, following the role and group picked: the group's, "Admin default: …" for an
    admin, "Server default: …" without a group (`GET /api/v2/admin/users/policy-defaults`). Only what is overridden is
    sent. Save with a limit overridden but empty or invalid shows the Limits tab instead. Save says "Saving..." and stays
    open with the failure: the web's email check, "Username or email already in use" (409), or the words of
    docs/api-contract.md 7.16a.
  - **Delete** (`AdminUserDeleteDialog`, the web's AlertDialog, no X): the account is read fresh first; "Delete ana?",
    what goes with it, the blue note on Disable instead where offered, and "Type ana to confirm" (the name in a
    fixed-width face) before Delete account (red) does anything; Cancel, Disable instead and Delete account on the right.
    A change by another administrator meanwhile says "The user changed. Reload before trying again." with Reload current
    user.
  - **An account** (`AdminUserDetailView` on `AdminUserDetailViewModel`, the web's `pages/AdminUserDetail.tsx`), opened
    from its name or Edit in place of the list, Users staying picked in the sidebar: "Users › ana" leads back. The
    header: the initial in a 56 px circle, the name, the role badge, Active (green outline) or Disabled, "Temporary
    password" in amber when it holds one, and the web's line of facts ("ana@example.com · Group: Family · Joined Mar 2,
    2026 · Last active 2d ago · Password sign-in"). An account the viewer may not change says why in a blue notice
    (the Owner's, another admin's for a viewer who is not the Owner); a disabled one says it can't sign in, with Enable
    account. On the right Reset password (password sign-in) or Set password (a sign-in provider's account), and ⋯ with
    what the viewer may do: Make owner (the Owner, to another enabled admin; asked first), Disable account (asked
    first) or Enable account, and Delete account… (the delete dialog, with Disable instead). Below, two cards side by
    side, as the web's Access & limits tab has them first; each change goes at the version the account was read at, and
    Save and Cancel show once something changed:
    - **Sign-in & role**: Username, Email, Role (User or Admin, with the web's line under it: only the Owner grants
      admin, one's own role is fixed, and a user made admin leaves its group) and Can sign in (never the Owner's or
      one's own).
    - **Library access**: the access group (No group, or a group; "Admins don't use access groups" for an admin), the
      libraries (the group's, or the server default without one, or chosen for the account from the server's libraries,
      with "This account won't see any library." when none is ticked), Marker editing and Metadata curation. Until the
      libraries are read the account's own stay as they are. Only the Owner changes an admin's, with the web's note.
    A change by another administrator meanwhile keeps the edits and says so, with Reload and review, which keeps only
    the fields edited here and shows the others as they are now; "Saved" after a save, which keeps the other card's
    edits. A save the page could not read back says "Could not reload this account." with Reload and review, and nothing
    more is saved until it read the account again. A group made after the list was read shows as "#12" rather than
    No group. The web's other cards (playback, downloads, requests, the profile limit) and its Overview, Profiles,
    Activity, Downloads and Preferences tabs stay on the web; so does View as.
  - **Reset password** (`AdminPasswordResetDialog`, the web's, with its X): three choice cards, email a reset link (to the account's address, where
    email is set up), create a link to share (where the server has its public URL), or set a temporary password ("They
    must choose a new one at next sign-in" on by default); each signs the account out everywhere, and a disabled
    account gets only the temporary password. A link shows once in a box with whom to share it and until when, and Copy
    link (off the clipboard's history); it and the password are forgotten when the dialog closes. Set password opens the
    same dialog with only the temporary password. Cancel and the way's button (or Done) sit on the right.
  - **Signed-in sessions** (where the server offers them; `AdminUserSessionsViewModel`, the web's admin
    LoginSessionsPanel): the browsers and apps signed in to the account, 50 at a time with Load more sessions, each with
    its name, last seen, when it signed in and the address; Sign out on one, or Sign out everywhere, each asked first. A
    later page that fails says so and Load more sessions asks for it again.
    The Owner-only note for an account the viewer may not sign out.
  - **Tabs**: the web's line tabs under the header, each a third of the width: Users, Invitations and Invite Codes. A tab
    opens by itself where the admin area is asked for it (`AdminPages.Invitations`, `AdminPages.InviteCodes`, the web's
    `/admin/users?tab=invitations` and `?tab=invite-codes`), and Back into the area returns to the tab last shown; a pick
    of Users in the sidebar opens the Users tab.
  - **Invitations** (`AdminInvitationsView` on `AdminInvitationsViewModel`, the web's `InvitationsTab.tsx`,
    `InvitationList.tsx` and `CreateInvitationForm.tsx`): "Checking invitation settings…", "Couldn’t check invitation settings." with
    Try again, or "Invitations are not configured on this server." Then the web's intro and
    Invite someone, which waits, as do the new links, while the server has no public URL: the web's amber notice says
    "Set your server’s public URL in General settings to create invitation links." (its link opening General settings in the server's web app); settings that cannot
    be read block nothing. The history, 50 a page with Load more, in the web's bare table: Recipient (the address, or "Link
    invitation", with the web's details: "Joined by link · “note” · Invited by elena"), Role, Status (Pending filled with
    "expires …", Accepted, Expired, Revoked in outline), Delivery (Link created, Email sent, Email not confirmed in amber
    with the web's tooltip, or a dash), Created, and the row's actions: Replace with a new link (a link invitation) or
    Create a new link without emailing, Email a new link where email is set up, both while pending or expired and an
    admin's only for the Owner, and Revoke invitation while pending, asked first ("Revoke the invitation for …? Their link
    will stop working."). "No invitations yet. Invite someone to get started." when there are none. A resend or revoke
    that fails may still have happened: it says so with Reload history, and the rows' actions wait until the history is
    read again. A history that cannot be read says "Could not load invitation history. …" with Reload history.
    - **Invite someone** (a dialog, the web's `CreateInvitationForm.tsx`): the title, "Choose their access and how they
      get the invitation link." and the X; how they get it, two choice cards side by side with a radio dot (Create link,
      or Send email where email is set up, else the web's amber note linking its Email settings; the picked card in amber),
      the address for an email with its hint, then Access group and Role side by side as compact menus: Access group (the default group
      first, "Family (default)", or "Server default"; off for an admin), Role (Admin only for the Owner, else the web's
      note), Library access (Inherit from access group and its switch, or a row a library with its switch), the note (its label and hint for a
      link or an email), Create their first profile (only off where the server cannot make it, with the web's line) and
      the feature tour, each with its line and a switch on the right, and the footer: "Link expires in 7 days · single use" muted on the left, Cancel and Create link or Send invitation on the right; the button says "Creating..." or
      "Sending...". A failure stays on the dialog with the web's "Reload history before another deliberate attempt" and
      Reload history, and Create waits until the history was read.
    - **The link**, after Invite someone or a new link (New invitation link): what its delivery did, in the web's words
      ("Email sent to …", "Invitation link created. …", "New link created for …"), the link in a box, the web's fine
      print, and Copy link ("Copied to clipboard", off the clipboard's history), which is the only way it leaves the
      dialog; the link is forgotten when the dialog closes or the tab is left.
  - **Invite Codes** (`AdminInviteCodesView` on `AdminInviteCodesViewModel`, the web's `InviteCodesTab.tsx` and
    `InviteCodeList.tsx`): + Create code on the right; "Invite codes only work while public signups are on." (muted, its link on "public
    signups" opening the server's web app) or, with signups off, the web's amber notice; "Loading invite
    codes..." or "Unable to load invite codes." with Retry; then the web's bare table, 50 codes a page with Load more:
    Code (in a muted fixed-width chip, Copy code beside it, off the clipboard's history), Label (a muted dash for none),
    Usage ("3 / 10", red once used up), Status (its switch and an outline Active or secondary Disabled badge), Created,
    and Add Uses and Delete (asked first, "Delete invite code "…"? This action cannot be undone."). "No invite codes yet.
    Create one to get started." when there are none. What an action did shows in a line above the table, where the web
    shows a toast ("Invite code created", "Copied to clipboard"). Create invite code (a dialog): Code (a fresh 16-character
    one, upper case), Label and Max uses (10), and a full-width Create; Add uses to invite code: what the code has, Additional
    uses (1) and a full-width Add uses. A top-up that fails may still have counted: the list is read again either way.

### Activity indicator

For the acting administrator (whoever the server gives its administrator's channels, docs/api-contract.md 12.3), the
web's `ServerActivity` (`components/ServerActivity.tsx`): `ServerActivityButton` on `ServerActivityViewModel`, placed
by `MainWindow.Activity.cs`.

- **The button.** A 36 px glass disc as the way back's, over the page at its top right (20 px from the edge, 12 px
  down), with the web's pulse icon (lucide's Activity) in the accent while something is going on, muted otherwise. A
  red count on its corner ("3", "99+" past 99) fades to half and back every two seconds, standing still while
  Windows' animations are off (the setting is followed as it changes). The count is the web's: white, bold, 10 px on
  its `bg-red-500`, which the web's Tailwind 4 draws as #FB2C36, about 3.8:1 as on the web. A red dot of the same red
  at its foot once the events stream has had no connection for 4 s. Its name for a screen reader: "Server activity:
  3 active", or "Server activity" when idle.
- **Where it lies.** It floats: what scrolls up passes under it. While it shows, a page header's buttons end where its
  room begins (`ActivityIndicatorPlace`: 20 px from the edge, 36 wide, 18 px of room, the web's
  `clear-activity-button`), on a page whose header reaches that far. Home's banner has its arrows half way down and its
  counter at its foot.
- **When it shows.** As the web: on the admin area's pages always; on every other page only while something is going
  on, or while its panel is open. Also, without a count, while there may be scans nobody knows of (see Scans): with
  none of them known there is nothing to count, but hiding the button would say that nothing is going on. Never over
  the full player, which has the window to itself; over the pages while the
  player is its bar. Not on the signed-out screens.
- **Under a page's own panel:** while a page shows a panel over itself (Live TV's program details), the indicator and the
  phone's disc beside it step back (`IPageOverlay.IsOverlayOpen`), as a sheet lies over them on the web: the panel's ✕ is in
  the same corner.
- **Switched off** (Settings → Navigation & Cards → Server activity → Activity indicator; Granary's own, on by
  default, kept on this PC for each server and profile in `activity-indicator.json`, `hidden_for`, as the title
  preview's switch): the button shows nowhere, the admin area's pages included, so its panel cannot be opened; a
  panel that is open closes with it. Nothing is followed for it meanwhile (docs/architecture.md, "Server
  activity"). Switched on again it is back without a restart: in the admin area as soon as the server answered the
  new connection, elsewhere while something is going on.
- **The panel** opens under the button, right-aligned: 320 px wide, a header "Server Activity" with "Connecting…" or
  "Disconnected" at its right while the stream is not live, and at most 400 px of rows that scroll. With nothing going
  on it says "No active server activity". Otherwise a section each, a small uppercase title with its count beside it:
  - **Streams**: a row per play method in use, a dot in the method's colour and "2 Direct Play", in the order Direct
    Play, Remux, Direct Stream, Transcode, Unknown; "No active streams" without any. "View all ›" closes the panel and
    opens Admin → Activity (in place when the admin area shows, else the area opens on it and Back returns).
  - **Tasks**: a row per running scheduled task with its name: the web's for Silo's own tasks (by the task's key, as
    the web's `taskText`), else the server's. Once the task says how far it is,
    "42%" (or "12.5%", never "100.0%" while it runs) at the right and a 6 px bar under the name; until then a spinner
    and "Running" in the accent. "No running tasks" without any.
  - **Scans**: a row per library scan that is queued or running: a spinner (running) or the scan icon (queued), the
    library's name ("Library #3" while it is not known) with "Scanning…" or "Queued" at the right, under it "Full
    library", "Subtree" or "Single file" and " · " with the path where there is one, and once the scan counts files
    "Matching files · 1,200 / 4,800 (25%)" ("Processing files" when it does not say what it does). 25 rows at most,
    in the stream's order, then "3 more scans queued" for every scan past them, whether it waits or runs, as on the
    web. When the server's snapshot was full (500) there may be more scans than are known: the section's count and
    the button's then end in "+" ("12+"; "99+" stays), the button's name says "Server activity: at least 500
    active", and the line "At least 475 more scans queued". That lasts until a snapshot that is not full, however
    many of the known scans end (the web goes by the number it knows at the moment). The same when a connection's
    snapshot could not be read, or did not come while scans of the last connection may still run, and when a scan's
    event could not be read (it may have begun or ended a scan): the scans are then
    not known, and those the stream tells of since are the least there is. A snapshot that does not come with no
    scan known to run says nothing, so a server that sends none does not keep the button up. Without any: "No active scans" when the stream said so; while it is away, "Connecting…"
    or "Disconnected", since scans are known from the stream alone (the web says "No active scans" there too); and
    while there may be more than are known, "Scans may be running" (Granary's own words, for a state the web does
    not have). The big "No active server activity" waits for the scans to be known, all of them.
  - **Preparing downloads** (only on a server that prepares offline downloads): its count is the jobs still to
    finish, running, queued and waiting to retry; paused and failed ones do not count. A row for each of the first
    three running jobs: the title ("Dark S01E03" for an episode, else the movie's title, else "File #48211"), "42%"
    (rounded down) and a bar once its progress is known, a spinner with "Encoding" or "Remuxing" until then, and under
    it "Transcode 1080p H.264 · gpu-1 · about 12 min left": what is made ("Remux", "Transcode", or "Transcode" with
    the target when the video is encoded anew), the worker's name ("Node 3", "Node" or "Local server" without one)
    and the time left at the current speed ("under 1 min left", "about 12 min left", "about 2 h left", "about 2 h 5
    min left"), each part only when it is known. Under the rows, each line only when it has something to say: a
    clock and "2 more running · 4 queued · 1 waiting to retry", a pause sign and "2 paused", a warning sign and, in
    red, "1 failed in the last 24 hours". With none of it: "No downloads being prepared". A recent failure keeps the
    sections showing where the panel would otherwise say "No active server activity", though it does not count.
  A section whose list the server does not offer is left out; a hairline parts the sections that show.
- **Keyboard and remote.** The button comes after the page in the tab order and is never a page's first focus. Up at
  the page's top edge moves to it (a held key stops at the edge; from a row of tabs there too), Down or Left from it
  back to where focus was on the page. Where the way back lies above, Up goes to that, as on a page without the
  indicator, and Up from the way back goes on to the indicator (`ActivityIndicatorFocus` in Core). A button that goes
  while it has focus (its last activity ended, or its panel closed on a page where it shows only while open) gives
  focus back to the page first. Enter or Space opens the panel and moves into it, onto its first stop: "View all"
  beside Streams, or the first row on a server without the streams' list. Up
  and Down walk the link and the rows one by one in the order they are read and stop at the panel's ends, the scroller
  following the focused row (the panel takes the two keys itself: left to the scroller they scrolled by lines, past
  rows that never got focus). The rows are only read (`ReadingRow`: focus and one text for a screen reader, nothing
  happens on OK): a row is one text for a screen reader, and its spinner and icons are not read by themselves (the
  spinner is a `SilentProgressRing`: WinUI's own ring calls itself "Busy" and does not keep an accessibility view
  it is given). A section's heading is read with its count ("Streams, 3"). Esc or the remote's Back closes the
  panel, also while focus is still on the button, and focus is back on the button.
- **Left out for now:** the web's "View all" of the other sections and its row links (Granary has no pages for tasks,
  scans or the preparation queue).

## Phone remote

While Silo's phone app controls this PC (Settings → Playback → This PC → Control Granary from your phone;
`RemoteIndicatorViewModel`), as Silo's TV apps show it, but with no standby screen: a PC is used for other things.

- **The notice.** When a phone starts to control, "Elena's phone connected" (Silo's Roku app's "{name} connected"),
  for four seconds, in the player's notice card (16 px corners, sky blue at 15 %), at the top in the middle of the
  window, 80 px down, over the pages and over the full player alike. A phone that only watches (passive) gets none.
- **The indicator.** While a phone actively controls, a quiet glass disc with a phone icon left of the activity
  indicator at the top right of the page (20 px from the edge, 8 px from the activity disc when that shows), named and
  tooltipped "Remote control active" (the TV apps'). Its menu has one item, **Disconnect remote** (the TV apps'
  "Disconnect Remote", in the web's sentence case), which lets every phone that controls go; the phone then says it
  can't reach the PC and keeps it in its list. It shows where the activity indicator does: over the pages, also while
  the player is its bar, never over the full player, whose bar has the same icon and menu (under Player).
- **A title a phone starts** opens as a page's Play opens it, in place of what plays, without a question on the PC; the
  window is not brought to the front. Unless the window is the one in front (focused), it stays as it is, minimized,
  behind other windows or visible but unfocused on another display alike: the player opens inside it, a mini view stays
  the mini view, a trailer's full screen stays full screen, and when the player opens in full screen (as it was last
  left), it opens windowed and goes full screen only once the viewer brings the window to the front (clicks it, or
  brings it back from the taskbar); left before that, the player keeps its full screen choice as it was. The player's notice card (under Player, Notices) then says "Starting Example
  Movie" and, under it, "From Elena's phone" (Silo's own `cast_standby_starting` and `cast_standby_from`, which its TV
  apps show when a phone started a title), for four seconds, once the title's name is known; a series' title is its
  name, as the player's title line has it. Nothing shows while Windows is locked: a phone starts nothing then. Should the
  PC switch profile or server between the phone's Play and the start, the player's failed screen says "This title was
  started for a profile that is no longer signed in." (*new*), without Try again.

## Full screen

The whole app goes full screen (`WindowModeService` over Core's `WindowModes`, one state
for the window that the app, the player and a trailer share; `AppWindow`'s full-screen presenter).

- **On and off**: the title bar's Full screen button and F11 anywhere in the app, the player and its bar included, and
  with a menu open (a key pressed in a flyout reaches the window; the menu closes as the window changes size); in the
  player also F, its own full-screen button and a double click on the picture. A held F11 toggles once. Leaving full
  screen returns to the window as it was: maximized stays maximized, a restored window gets its place and size back.
  Closed in full screen, Granary opens in full screen again, and leaving it then returns to the window it would have
  gone back to; a trailer's own full screen does not count. Closed in the mini view or minimized, it opens as a window
  (see the main window's place, above). The player also keeps its full screen for the next title (below).
- **Look**: the title bar keeps its 32 px, the title on the left, so the pages keep their place under it. Windows shows
  no caption buttons in full screen: in their corner the title bar shows Exit full screen ("Exit full screen (F11)", the
  BackToWindow glyph) and Close (✕, "Close"; red under the pointer, as Windows' own). Close closes the window through the
  same command as Windows' Close (`SC_CLOSE`), so playback stops as on any close. Nothing in full screen is a drag area:
  the strip takes clicks as the page does.
- **The player**: full screen is the window's. Minimizing the player keeps it, the bar at the bottom of the full-screen
  app, and the bar's picture brings the full player back in full screen. Leaving the player (Exit, Stop, the bar's ✕,
  Back) keeps it too. Over the full player the title bar's buttons are away; in full screen the corner shows Exit full
  screen alone, fading with the player's controls and staying on the Playing Next screen, and the window's Close is left
  out: the player's own ✕ Exit sits right under it, and two crosses, one quitting Granary and one only leaving the
  player, would be mistaken for each other. The player's top bar, and the Playing Next screen's Close and, in a narrow window, its video,
  keep the place below the 32 px strip in full screen too. The mini view (P) from full screen goes back to full screen, from a window back to that window.
- **The next title** (Granary's own; Silo's web ends full screen with its player): a title that opens the player (Play,
  Resume, a card's play, Continue Watching, a Watch Party, `--play` and `--play-item`) opens it in full screen when the
  player was in full screen as it was last left on this PC, by any way (Exit, Back, Stop, the title's end, another page,
  closing Granary; the mini view counts as the full screen it goes back to), also after a restart (`player_full_screen`
  in `playback-device.json`, Core's `PlayerFullScreen`); left in a window, the next title opens in the window as it is.
  Bringing the bar back, leaving the mini view and the next episode in the same player keep the window as it is. Esc in
  full screen still leaves full screen first; an Esc that then leaves the player within 5 seconds counts as leaving in
  full screen, unless anything came in between (another key, a click, an Esc a skip pill, the marker panel or a menu
  took, a change of the window, minimizing). Only that Esc does: leaving another way soon after (Back, the title's end,
  another page, closing Granary) counts as the window it is in, and an Esc to watch on in the window does not count.
- **A trailer**: YouTube's full-screen button in a window takes the window full screen with the video and back with it.
  In the app's full screen the window stays as it is either way, and leaving the trailer's full screen leaves the app
  in full screen. While a trailer fills the screen the title bar's buttons are away (YouTube's button and Esc leave it);
  F11 there leaves full screen for both. F11 works with the keyboard in the trailer's page or YouTube's player too: the
  page hands it to the window (`TrailerPage.CloseKeysScript`), once per press and at most twice a second.

## E-book reader

Read on an ebook or manga detail page opens the reader in place of the library navigation. The top 56 px
strip follows Silo's `EbookReader.tsx`. Back, title, format and the version selector share the row with
selection highlighting, bookmark, ruler, panel, page controls and a File button for saving a copy.
The 40 px progress strip underneath remains available with the panel closed.

The 320 px panel has Contents, Search, Notes and Settings tabs. It docks on the right at 1024 px and above
and overlays narrower pages. Comics start with it closed. Contents lists the book sections or series
chapters. Page images have a page number control and zoom. While the next page loads, a bookmark still
refers to the visible page. Image brightness ranges from 70% to 100% and text brightness from 70% to 125%.
Text search returns up to 1000 matches.
Selecting text enables highlighting. Bookmarks and notes use the current position. A saved annotation can be
edited or deleted only with its version. The page can follow the next chapter of a manga series.

Text uses light, sepia or dark paper. Choose a reading profile or adjust font, size, spacing, width, brightness,
direction, writing mode, spread and scrolling. The reading ruler can be dragged or moved with Up and Down.
Windows voices can read a selection or the remaining chapter. PDF and comic pages are images, without text
search or speech. Page Up and Page Down turn pages. Left and Right follow reading direction. Back returns to
the previous page. An unsupported, encrypted or damaged file offers a retry and alternate versions when available.

## Player

`Views/PlayerPage` on `PlayerViewModel`, drawn as the server's web player (`web/src/player`, measured below).

- **Words**: the web player's, by its keys, so they come in the language on screen: the buttons and their menus, the
  subtitle menu with its timing and sync notices, Add Subtitles, AI subtitles, Subtitle appearance, the marker editor, the playback
  info, the skip pills, the Playing Next screen, the sleep timer, the Watch Party panel, the
  server's notices and the minimized bar ("Return to player", "Stop playback", as the web's player bar). A heading the
  web writes in mixed case and shows in capitals is put in capitals by the language's rules ("SOURCE FILE", "WATCH PARTY").
  Granary's own, under keys of its own in all its languages: what only Granary has (Mini view, the audio delay, End of
  episode and End of movie, the still watching prompt, "Ends 22:41", mpv's decoding in the playback info, a time spoken
  with hours), every tooltip that names a key ("Exit (Esc)", "Subtitles (C)", "Back 10 seconds (Left arrow)"), Full
  screen as the title bar and Settings say it (the web says "Fullscreen"), the Subtitles button (the web's says
  "Enable captions" or "Disable captions"), and the lines of the failure screen. Times, sizes, bitrates and speeds are
  written as the web's player writes them, in the format locale (docs/architecture.md, "Texts"); the names of languages
  stay as they were until they are converted.

- **Window**: the player is not a page of the frame but lies over the whole window (`PlayerHost`, MainWindow.Player.cs,
  `IPlayerOverlay`), the title bar included: the caption buttons float over the video; the top 32 px stay the drag
  area, so the top bar starts below them. In full screen the top bar keeps that place, and the strip's corner shows Exit
  full screen (see Full screen). The app under it is neither drawn nor reached and keeps the page the title was played
  from. Full screen is the whole window's (see Full screen): leaving the player stops playback and ends the mini view,
  whichever way it is left (Exit, Back, `Alt+Left`, `Ctrl+K`, another page, a session change), but keeps full screen;
  the page under it shows again, and the next title opens in full screen too (see Full screen, The next title).
- **A download** plays in the same player, from the file on this PC (docs/architecture.md, "Playing a download"): the
  title, the seek bar with its chapters and marked parts, the Chapters menu (each chapter's blur, and its picture while
  the server answers), the skip pills, the audio and subtitle menus (the subtitle files
  kept with the download, then the tracks inside the file), the speed, both delays, the sleep timer and the next episode
  are as for a stream. What needs the server's own stream is not there: the settings gear has no Quality and no Version
  rows, the subtitle menu has no Add Subtitles or AI subtitles, there is no Edit markers button and no subtitle sync. The seek bar's
  bubble shows the picture as for a stream while the server answers and the file the download was made from has
  previews; without the server it shows the time and chapter only. The playback info says "Play method: Offline file" (the Apple app's stats' word) and "Protocol:
  file" under Player, has no Playback Stream Info, and shows the file under Current Source File as the download's
  manifest describes it: Container, Size, Video codec, Video range type (HDR or SDR), and the codec and channels of the
  audio track that plays. A file that will not play shows the failed screen with Granary's own "This download can't be played. Try
  again, or delete it and download it again." and Retry: the words name what the button beside them does.
- **A channel of Live TV** (`PlayerPage.Channel.cs`, `Controls/LiveTv`, the web's `pages/tv/TVWatch.tsx` with
  `player/components/ChannelOverlay.tsx`, `LiveTuneCover.tsx` and `ChannelMessage.tsx`) plays in the same player. A scheduled one
  plays the library's titles one after the other, a live one a stream. What differs:
  - At the bottom left, over the seek bar, the channel (`ChannelHeader`): its number and name, the program (20 px) with LIVE or NEW,
    its times with the zone, the episode and the time left, and "Next 9:00 PM Title". The transport stands at the left
    edge of the row of buttons, without the title. On a live channel below 560 px the volume and the sleep timer are in More, so
    the row keeps its place for the rest.
  - At the top right a glass bar (`ChannelBar`): the star, the channel before and after, **Full guide** and **Channels**, whose
    words go below 768 px. Holding an arrow goes on through the channels and tunes the one it stops at.
  - **Full guide** opens the guide at this channel while the channel plays on as the bar at the bottom of the window, where the web
    docks the picture above its guide; it stands in Minimize's place, which a channel has not got. The bar shows the channel's name
    and what is on, or what is wrong with it, with the channel's logo while there is no picture. It has Play/Pause, mute and Stop,
    but no times, no seek bar and no skips. Watch in the guide opens the full player with that channel, and the remote's Channel up
    and down change it in the bar too.
  - **Seek bar**: on a scheduled channel the program's own, up to where the channel is now; a line marks that place, and the viewer
    can go back in the program, not ahead of the channel. On a live one (`LiveTimelineBar`) the bar is as long as the server
    keeps the picture, its right end is live, and what can be reached is lighter. "12s behind" stands at its left while the
    viewer is. Beside both, LIVE (`LiveButton`): lit at live, else the way back there.
  - **Cover** (`ChannelCoverView`): from the press to the first picture the channel's logo on a glow of its color, with the
    program and one line of what is happening ("Tuning…", "Reconnecting…"). A channel with nothing on, one that is gone or one
    that will not play says so on a card, with Try again where that can help, and with what comes next.
  - **Logo over the picture** (`ChannelScreenLogoView`, the web's `ChannelScreenLogo.tsx`): on a scheduled channel whose
    administrator set one up, in its corner of the picture without the bars, or of the player, as large and as strong as set,
    in its colors or white, with a thin dark edge. It comes up at its times in the program and, where set, once when the viewer
    comes to the channel; it fades for a second, stays off while the controls show and during intros and credits, and moves by
    a few pixels every three minutes to spare the screen. Subtitles are part of mpv's picture, so the logo lies over them.
  - A live channel with one track of captions has a button that turns them on and off instead of the subtitle menu. Speed, sleep at
    the end of the episode, Add Subtitles, AI subtitles, the marker editor, the next episode and Report an issue are not there, nor
    are the delays and the appearance of the subtitles on a live one.
  - **Channels** (`ChannelTray`, `PlayerPage.ChannelList.cs`, the web's `ChannelTray.tsx`) opens the list of channels beside the
    picture, which gets smaller and plays on. The list takes 48 % of the window, from 320 to 672 px; in an upright one 40 %, up
    to 416 px; and below 768 px it lies under the picture (`ChannelListPlace`). Its ground is the player's panel.
    - Over the list: Channels (16 px semibold), a number being typed in a chip, a round close button, and the search, which
      looks through every channel's name, number and programs, also those of the next 24 hours.
    - The groups: All channels, Favorites with a star, the collections, the group last picked, and "Groups" with the sources' own,
      which opens a list to pick from in the channels' place (`LiveTvPickerPanel`). From 1200 px on they are a 208 px column at
      the left, below that pills over the list, in two lines or, in a low window, in one that scrolls. The chosen one is light.
      The list opens on every channel, or on the playing one's group when it was last browsed by group.
    - A row (`ChannelTrayRow`, 64 px): the number, the logo (44 px, 32 in a narrow list), the channel with its star and the time
      left, the program with LIVE or NEW, and a 2 px bar in the channel's color. A row the search found by a later program
      shows that one with its time. The channel that plays has a light ground, a bar at its left and sound waves. A
      click tunes the channel and closes the list.
    - The list opens with the playing channel in the middle and reads more as it scrolls: 60 channels at a time, up to 480 held.
      The scroll bar is as long as the whole list, and pulled past what is held, the list reads there. A page that could not be read
      says so with Try again at that end; the rows held stay.
    - Up and Down, Page Up and Down, Home and End go along the rows, OK tunes. Digits go to that number, letters start a
      search, Backspace takes a digit back. Left goes to the groups, which the arrows choose at once, and Up from the first row
      to what stands above. A digit typed while watching opens the list at that number. Back, the close button and a click
      on the picture close it, and the focus returns to where it was; Back in the picker closes only that. A game controller does
      the same.
  - Keys: Page Up and Page Down, and a remote's Channel up and down (which come as WM_APPCOMMAND), change the channel; L and End go
    to live; on a live channel Left and Right skip in what can be reached, by the profile's skip times.
  - Nothing of it reaches Continue Watching or the history. The channel watched for five seconds is the one the Live page
    continues with.
- **Notices** (the web's PlaybackNoticeOverlay): a message from the server or an administrator (the control lane,
  api-contract 12.1) shows below the top bar, centred, at most 576 px wide: a card like the player's panels (radius 16, a
  hairline) with a 4 px rule along its leading edge, sky blue or amber while the server restarts or shuts down, the title
  14 px semibold and the message 14 px grey (`PlaybackNoticeView`). It goes
  after eight seconds, a newer one in its place. The same card says "Starting {title}" and "From {phone}" for four
  seconds when Silo's phone app started the title (see Phone remote). Minimized, the window shows it above the bar at the bar's left edge, 12 px
  up, where the web keeps it until the player opens again (Granary's bar still plays the picture); the mini view keeps it. An administrator's stop or terminate ends playback with their
  words on the failed screen ("An administrator ended this playback session."). A session the server ended because it
  stayed paused too long ends playback the same way, with the web's "Playback stopped because it was paused for too long."
- **Minimized** (the web's Minimize player, a 44 px glass disc with a chevron, top left beside Exit): the player becomes the bar
  at the bottom of the page, beside the sidebar, which goes on down to the window's edge; the page ends above the bar
  and the viewer browses on. Settings and Admin keep their own sidebar down to the window's edge too (`IDockSpace`):
  only their page ends above the bar. The update notice keeps its 24 px inset above the same reserved space on every
  page, so both Later and Restart now stay reachable. The full player still covers it.
  Unlike the web's bar, the picture plays on in it: a 160 by 90 box at its left, a click on
  which brings the full player back, its only way there (under the pointer, or the keyboard, the whole picture greys
  and shows a chevron up). Then the title, the episode line and the times, with the full player's end clock after them
  ("0:23:07 / 2:29:27 · Ends 22:41", 12 px, muted, not upper case: a bar too narrow for both leaves the end clock out
  rather than cut the times, and brings it back only with 12 px to spare, so it does not blink as the times gain a
  digit, `FittingRow` and `RowFit`; screen readers hear both from the times, "…, ends at 22:41"); previous episode, skip back, play/pause, skip forward and next episode; on the right mute and Stop playback (✕, as the web bar's). Along its top edge, right of the picture, the full player's seek bar (`DockSeekBar`): thicker under
  the pointer, with the bubble with the picture, time and chapter above the bar; a click or drag seeks. The bar keeps its controls and the pointer, and leaves the keyboard to the page.
  Minimizing keeps full screen, ends the mini view and closes the menus; a failure brings the full player back to
  say it. The rail of a title's page opens over the page: the bar's left edge moves aside with it (250 ms, easing
  out), so the pane is reached and the picture plays on beside it, and comes back as the rail closes. A new title replaces the one in the bar; Back and other pages work on the page under it; where the full player
  would leave at a title's end, the bar closes (`INavigationService.LeavePlayer`).
- **Layout** (the web's `PlayerControls`; `PlayerHudLayout`, `Themes/SiloHud.xaml`): black, the video filling the page.
  Top left the Minimize disc and "✕ Exit" beside it, glass (near-black at 62 %), 44 px high, 40 px down, below the title bar's
  strip (the web has no such strip and starts 24 px down). At the bottom the dock, 32 px from the sides and the bottom: the
  `SeekBar` across the width, and under it one row with the title on the left, the transport in the middle and the buttons
  on the right. Behind both a scrim: the top 18 % of the player and at least 128 px, the bottom 46 % and at least 272 px.
  Scrims take no clicks: the picture above the dock plays and pauses.
  - The colours are the web's: warm white (`SiloHudPaperBrush`) for text and icons, grey (`SiloHudAshBrush`) for what is
    secondary, near-black panels (93 %) with a 1 px hairline (white 12 %). The accent (`SiloHudLampBrush`, the server's
    accent made light enough to read on them, `AccentPalette`) marks what has played, what is chosen and the focus. The web blurs
    the picture behind glass and panels; here the picture is a surface of its own, which the page cannot blur.
  - The icons are lucide's, as on the web (`HudIcons`), 22 px in the row, 26 px for Play and the episodes, 28 px for the skips.
  - The title (18 px semibold), under it "S1 · E1 — Episode · The market" (13 px, grey, as written; a movie shows its year),
    and under that "31:55 / 48:41 · Ends 22:41". A click turns the end time into the time left ("31:55 / -16:46") and
    back; the minimized bar shows the same choice but is not clicked to change it. Granary's own: the web forgets the choice,
    this PC keeps it for the next player and after a restart (`time_left` in `playback-device.json`; the click is its only
    setting).
  - "Ends 22:41" is Granary's own, as none of Silo's clients has it: the clock time the title ends at the speed it plays,
    rounded to the minute, as the format locale writes a time (12 or 24 hours as Windows writes it, unless a language of
    another was chosen). It moves later while paused or waiting, and with a seek or another speed; it is not there without a
    known length (a stream without one included), for an end a day or more away, as it would not say which day, or once
    nothing is left to play: at the end, also while the player holds at the end of the file before the title is over, as it
    would only say the time it is now. Screen readers hear "Ends at 22:41".
  - With more than one chapter, the chapter that plays follows the episode, as in the web's `TitleBlock`: the one whose
    start to end holds the position (`findActiveChapterIndex`), so nothing before the first, in a gap or for an untitled
    one; it changes as playback or a seek crosses into another chapter. At most 260 px, cut with an ellipsis; a narrow line
    cuts the chapter first, leaves it out below 48 px, and only then cuts the episode, never the end clock behind it
    (`PlayerMetaRow` on Core's `MetaLineFit`); screen readers hear its title as written, and hovering the line shows
    episode, chapter and end clock whole, dot separated, as the web's tooltip.
  - The transport: skip back and skip forward (48 px glass discs, the profile's seconds inside a curved arrow) either side of
    Play/Pause (a 60 px white disc, its icon dark), for an episode with a previous or next one flanked by previous and next
    episode discs (both slots kept while one has an episode, so Play stays in the middle; a movie has none).
  - The buttons at the right (`PlayerRail`): bare 44 px icons, a white 10 % disc under the pointer and while their menu is
    open, in three groups with a hairline between them: the volume; the sleep timer, audio, subtitles, chapters and the
    Watch Companion (sparkles); the settings, More and full screen. While Silo's phone app controls this PC, a phone icon leads them, "Remote control active",
    with a menu of one item, Disconnect remote (see Phone remote). Settings → Playback → Player buttons shows and orders
    them (a hidden one is gone, and those after it close up). An order can part a group: a hairline then stands wherever one
    group ends and another begins. By default audio and subtitles stand side by side, where the web puts chapters between
    them, as the two track choices belong together.
  - The row (`PlayerDockRow`) keeps the transport in the middle while there is room. The buttons never lose any: in a
    narrower player the title gives way first, then the transport moves left.
  - Its shape follows the player's width, in the web's steps (`PlayerHudLayout`). From 1536 px audio, subtitles and chapters
    say what is on beside their icon ("English 5.1", "Off", "Chapters"); from 1280 px the volume has its slider beside Mute
    (72 px, 96 px from 1600 px) and the gear names the quality. Below 1024 px is the compact layout: the times stand beside
    the seek bar ("31:55" and "-16:46", 13 px semibold), the title is 20 px with the end clock behind the episode, and
    the volume, the sleep timer, audio and chapters are entries of More. Below 768 px the transport stands in the middle of the
    picture. Below 640 px the sides are 16 px, and the seek bar is not cut at chapters.
  - **More** (the web's `MoreMenu`): Fill screen, Playback info and Edit markers with a switch each, Mini view (the web's
    Picture in Picture), in the order of Player buttons, and last Report an issue. Fill screen leaves the menu open, so
    the viewer sees what it does; the others close it. In the compact layout the volume (with Mute and a slider), the sleep
    timer, audio and chapters come first; the last three open their menu in More's place. Up and Down move past the
    slider. Without an entry to show, the button is not there.
  - Every menu is a panel 12 px above its button (radius 16, a 15 px semibold heading, rows of 15 px with 10 px corners that
    lighten under the pointer), 432 px wide for audio, 384 px for subtitles, 352 px for chapters and settings, and 352 px for
    all in the compact layout. The chosen row has a check in the accent and heavier text, and the focus when the menu opens.
    A change of the layout's step closes an open menu.
  Previous and next start that episode from where the
  profile left it, as the web player does for the viewer; previous stays within the season and steps over episodes
  without a readable file.
- **Volume** (the web's `VolumeControl`; `PlayerPage.Volume.cs`): Mute and the slider (0 to 100), the mouse wheel over
  them (5 a notch), M, Up and Down where they set the volume, and the minimized bar's Mute and volume keys. Without room for
  the slider beside Mute it rises above it, on a pill of its own, under the pointer or with the focus. Muted, the slider
  shows none and the level is kept for Unmute, and the speaker is struck through, as at a volume of 0, which is not a mute;
  a change of the volume ends a mute, also one back to the kept level. As the web player keeps both for its browser, this PC keeps them (`volume` and
  `muted` in `playback-device.json`): every title starts with the viewer's last, the next episode, the player after a
  restart and a file played with `--play` alike. A change is kept once it settles, or at once when the player closes.
  Only the viewer's own changes are kept: a volume an administrator sends plays for that title only. A Watch Party's
  title starts with the kept volume and mute too, and the room never changes them. Until the viewer first changes
  either, the player starts at mpv's own volume, full unless their mpv.conf says otherwise; from then on the kept volume
  and mute win over a `volume=` or `mute=` in mpv.conf, its profiles included (one that keeps setting it has its way for
  the rest of the title). The slider and Mute show a change at once, also before mpv has taken it, so quick Mute presses
  take turns.
- **Sleep timer** (`SleepTimerOption`, the look and words of the web's `SleepTimerMenu`, which only its audiobook player
  has): by default the first after the volume, as in the web's audiobook bar (Player buttons can move it): the moon,
  and beside it "Sleep 29:59" while a duration counts down (tabular figures); in the compact layout an entry of More.
  Screen readers hear "Sleep timer" and, while it is on, the choice ("30 min",
  "End of episode"), not the seconds. Its menu: "Turn off" while the timer is on,
  "5 min", "15 min", "30 min", "45 min", "60 min", then "End of episode" ("End of movie" for a movie; not in a Watch Party,
  whose room decides what plays next, nor once the title has ended). A pick closes the menu and replaces the one before. The menu takes its rows as it opens and keeps
  them while it is open, as the title page's pickers do, so a timer that runs out or a title that ends meanwhile does not
  take the focus out of it; Turn off then finds the timer off, and the end of a title that has ended does nothing. While the timer is off the menu opens with the focus on this device's
  duration (`player.sleep_timer_default_minutes`, 30 by default; one that is none of the durations, such as 90, gets a row
  of its own in order, "90 min"; 0 none, so the first row), so OK starts it; while it is on, on Turn off. A duration
  started becomes this device's, as on Android.
  What it does is the apps': a duration counts on the clock whatever plays, pauses or loads, on into the next episode, and
  then pauses what plays, with no fade; the button says "Sleep" again. A title the viewer paused stays paused, and a
  reconnect or a new plan (quality, track, seek) leaves the countdown running. Run out while the next episode loads, it
  pauses that as it starts; during the Playing Next countdown, the countdown stops and the screen waits. Run out after
  playback failed, the timer just ends: Retry plays as usual. End of episode lets what
  plays run to its end and holds the next episode back: at the end the Playing
  Next screen waits with Play Next Up, as with auto-play off; the timer is off then, and an episode started from there
  plays on as usual. Another episode started before the end (next, previous) takes End of episode along. A movie's end leaves
  the player as always, which ends a duration still running. Leaving the player ends the timer; the minimized bar and the mini view have no button, and the
  timer runs on there. In a Watch Party, a duration that runs out leaves the room, which plays on for the others, as
  Apple's player does; a room that takes over ends a timer set before. Tab reaches the button, and so do the arrows of a
  remote moving through the controls (Right from Mute passes the slider); OK or Enter opens the menu, Up and Down move
  through it, OK picks, Esc or the remote's Back closes it.
  Hidden in Settings → Playback → Player buttons (Granary's own; Silo's clients always have it), the button
  goes and the buttons after it close up; the arrows go from Mute straight to the next button shown, and Tab from the
  slider. A timer that runs then ends, as Turn off ends it, and a Playing Next screen it left waiting (End of episode, or
  a duration that ran out at the end) counts down again, so the next episode starts by itself as usual; the duration
  this device starts on stays. The player follows at once, also as the minimized bar, and a player opened later starts
  without the button. This PC's Sleep timer switch from before the editor (`sleep_timer_button: false` in
  `playback-device.json`) is taken over once: every profile on this PC starts with the Sleep timer hidden.
- **Audio menu** (`AudioTrackOption`, wording in `TrackText` after the web's `AudioTrackMenu`): the button shows
  once the file has a track and opens with two or more ("Only one audio track" as its tooltip until then). A row per
  track with its name (its title, else the embedded title, else language, codec and channels, else "Track 2" by its
  place, as the web), under it the language, codec and details on one line (12 px, grey), and DEFAULT on the file's own.
  A pick closes it. Beside the icon, where labels show, the playing track's language and channels.
- **Chapters menu** (`ChapterRow`, after the web's `ChaptersMenu`): shown when the playing file has chapters;
  seven rows of 64 px, then it scrolls. A row per chapter: its picture (88 by 50, radius 6, over the
  picture's blur, and the placeholder without either; a download's chapters show the blur, and the picture while the
  server answers and lists the same chapter), or its number where no chapter of the title has a picture; the title (14 px;
  "Chapter 2" when it has none) and its start (12 px, grey). The chapter that plays has a 2 px edge in the accent around its
  picture and "Now playing" after its start; it has the focus when the
  menu opens. A row seeks to the chapter's start and closes the menu.
  Ctrl+Right and Ctrl+Left jump between chapters through the same seek, as ⌘→ and ⌘← on Silo's macOS app (`ChapterJump`,
  after Apple's `seekToAdjacentChapter`; the web has no chapter keys): Right to the start of the first chapter more than a
  second ahead, Left to the start of the last one more than a second behind. So Left goes back to the start of the
  chapter that plays, and within its first second on to the one before. They go from a seek on its way, as the skips do,
  so pressed again they go on to the next chapter. After the last chapter's start Right does nothing, and Left does
  nothing in the first chapter's first second or before the first chapter. A held key jumps once. Without chapters, while
  the title cannot be sought and on the Playing Next screen the keys pass on. A jump shows the controls as a skip does; in
  a Watch Party it is a seek like any other, asked of the room, and a guest's is refused with the web's words. They work
  in the full player, the mini view and the minimized bar, taken before the focused control: on the picture, the seek
  bar, the volume slider or a button, also while a remote's arrows move between the controls. The slider keeps the plain
  arrows for the volume while it has the focus from Tab or a click; while a remote's arrows move between the controls,
  they move on from it too.
- **Subtitle menu** (`SubtitleTrackOption`, after the web's `SubtitleMenu`): the button is there for every server
  title, tracks or not, since the menu also adds subtitles. The captions icon, struck through while none shows; where labels
  show, the language beside it, or "Off". C turns the subtitle off and back on to the track that showed last (both are
  picks, saved for the series). "Off" first, then the tracks embedded, external, downloaded: the
  language's name, on the right the format and the source ("SRT · Embedded", 12 px, grey), and the track's own label
  under it unless it only repeats the language or the format. The tracks scroll by themselves past 248 px, so what is
  below them stays in sight. Under a line, Delay with earlier and later (100 ms steps,
  up to 10 s either way; disabled while no subtitle shows), the value ("+300 ms") and Reset: subtitles move at once,
  and the profile's `player.subtitle_sync_ms` is saved once the nudges settle for 600 ms, as the web's, or at the
  stop; a value this device kept for itself is cleared, so the profile's counts, as the web does. Under a line
  "Add Subtitles…", the AI action where available and "Appearance…", each with its icon.
  Subtitle sync (`SubtitleSyncTracker`, `SubtitleTimingPanel`, the web's `TimingControls`; api-contract 9.8), where the
  server offers it: a stored or external track's row gets its timing as a third line (12 px, grey): "Syncing… 40%",
  "Synced −3.0 s", "Timing adjusted +1.0 s · 25→23.976 fps", "Already in sync", "Doesn't match this video", "Sync
  failed". Under Delay, for the subtitle that shows, a Timing row with "Sync to audio" ("Syncing…" while it runs) and
  "Reset timing" once its timing was changed (held while a request or a job runs); under it a running
  job's 4 px bar in the accent with its phase ("Listening to the audio…") and percentage, else the last
  result ("Synced to the audio: −3.0 s"; a mismatch or failure in amber), else what Sync does ("Matches the timing to
  the audio for everyone watching.", for a file next to the media "… The file itself isn't changed."). A refusal says
  "This server doesn't allow changing subtitle timing."; an error shows in red. Opening the menu reads the subtitles'
  sync again.
- **Subtitle sync indicator** (the web's `SubtitleSyncIndicator`, `SubtitleSyncFeedback`): a 288 px card at the
  top right (radius 12, black 80 %, 1 px edge: white 15 % while running, emerald for a success, sky for a note, amber for
  a warning), whether the controls show or not. It and the Watch Party panel stack there, the card first, 8 px
  apart, so neither covers the other; like the panel it is hidden in the mini view and when the player is docked as the
  bar. Screen readers hear its title, detail and percentage as one; when it goes while it had the keyboard, the player
  takes the focus back. A spinner or the tone's icon, the
  title (14 px medium), a detail (12 px, white 70 %), and while a job runs a 4 px bar with its percentage; ✕ dismisses a
  finished one. It follows a sync this viewer started (Sync to audio, or the automatic sync of a subtitle they just
  added): "Syncing German subtitles", then "Applying new timing…" until the subtitle that shows reads its new cues
  (8 s at most), "Subtitles synced"; for another subtitle "German subtitles synced", "… already match the audio",
  "… don't match the audio", "Couldn't sync … subtitles". Someone else's change to the subtitle that shows says
  "Subtitle timing updated" once it shows; an automatic sync lines up without a word. Notices leave after 6 s,
  warnings after 9 s. A job still running when following it gave up (5 minutes) ends its spinner with "Still syncing
  German subtitles" ("Open the subtitle menu later to see how it ended."), once; opening the menu follows it again.
- **Add Subtitles** (`AddSubtitlesPanel`, `AddSubtitlesViewModel`, the web's `SubtitleSearchModal` with the player's
  `SubtitleUploadForm`): a 480 px card (neutral 900, radius 8) on black 80 %, over everything; a click beside it, ✕
  or Esc closes it, Tab stays inside. "Upload subtitle" with the web's help line, a dashed drop zone (white 20 %,
  35 % under the pointer, 50 % while a file is dragged over it: "Drop subtitle file") that also opens the file
  picker; SRT, VTT, ASS, SSA and SUB up to 5 MB, read and sent to `detect-language`, whose answer selects the
  language ("Detected German from filename"; a language the viewer picks is sent as an override); Hearing impaired
  (HI); Upload ("Uploading…"); "Selected: name"; errors in red 900 at 40 %. Then "Search online" (hidden only when
  the server says its providers are off): a language and Search ("Searching…"), the server's warnings in yellow,
  "Select a language and press Search." until there are results, and a row per result: the score badge (green from
  70, yellow from 40, else red), the release, HI, "↓12,345" and the provider's badge (OS yellow, SDL blue, SS red,
  UP violet), a ring while it downloads. The languages are the web's subtitle list (its common languages and Serbian,
  Bosnian and Macedonian); the search starts on the profile's subtitle language where it is listed (its base language
  otherwise, Norwegian for Bokmål and Nynorsk, else English) for each title, until the viewer picks one, which stays
  while the page plays; the upload starts on the search's language each time, as the web's form. A stored subtitle closes
  the dialog and shows as the viewer's pick once a new plan lists it; the stream reloads where the viewer is.
- **AI subtitles** (`SubtitleAiPanel`, the web's `SubtitleTranslateModal`, Android's `AiTranslateSheet`,
  api-contract 9.9). "Translate with AI…" shows for supported text subtitles, "Generate subtitles with AI…"
  when only audio is available. The card (440 px, neutral 900, radius 8 on black 80 %) offers "From subtitles"
  and "From audio" when Silo supports both and the file has both. Choose embedded text or an external or
  downloaded SRT or WebVTT subtitle, or an audio track (the one playing first). The target starts on the
  profile's subtitle language where listed, else English. Matching the audio's language transcribes it.
  With transcription alone there is no language picker. The transcription allowance shows under the audio
  choices and turns amber when used up. While Silo works, the card and menu row show progress. Tab stays in
  the card. Esc, Back, ✕ or a click beside it closes it and leaves the job running. Cancel asks Silo to stop.
  The mini view and docked bar hide the card and take back the keys and controller. The card regains focus
  with its choices intact on returning to the full player, unless the job finished while it was hidden.
  Errors show in red or as a notice when the card is closed. Playback continues until the finished track
  shows as the viewer's pick, with a stream reload at the current position if needed.
- **Subtitle appearance** (`SubtitleAppearancePanel`, the web's `SubtitleAppearancePanelView`): a 640 px glass card
  (`#111114` at 95 %, radius 16, white 10 % edge) on black 70 %; "CAPTIONS" over "Subtitle appearance" and a round
  ✕; a 112 px preview strip ("The quick brown fox / jumps over the lazy dog." at the web player's cue sizes); BRIGHTNESS
  first, on a server that has `playback.subtitle_brightness` (the range that goes out in a pill, "Playing in HDR";
  Granary's own line on what is dimmed, since its player cannot dim every kind the web's does: "Dims text subtitles. PGS
  and other image subtitles dim only while the picture plays in HDR, and ASS subtitles keep their own brightness."; then
  SDR, HDR and Dolby Vision, each a percentage from 10 to 100, and the preview dimmed to the one that plays); TEXT
  (Size, Font as pills, the chosen one white; Color swatches; Opacity in %; Outline), BACKGROUND (Style pills; Opacity
  and Color for a box), POSITION (Vertical), scrolling past 52 % of the window. Each Opacity is the web's PercentField:
  a 56 px number box with its number at the right, on white 6 % with a faint edge, and "%" beside it. At the bottom
  "↺ Use fallback style"
  and "CHANGES SAVED AUTOMATICALLY" (or what went wrong). A change shows at once and is saved as the profile's
  `playback.subtitle_appearance`, the latest only while a save is on its way, clearing this device's look as the web
  does; fallback clears both and shows the server's default. A brightness dims at once too and is saved as the web
  saves it: the setting is read again, the changed ranges go over what it holds then, and the whole goes back where it
  came from, this device's own value when it has one, else the profile's. So a range changed elsewhere meanwhile stays
  (and shows), and so do a device's other ranges. Fallback clears the brightness after the look, each on its own: one
  the server did not clear stays on screen as unsaved. A number outside 10 to 100 is brought inside, and an emptied box
  gets its number back. The pill and the preview follow the range that goes out while the panel is open, paused too. A
  new title starts undimmed until its own start has read the setting, so a file played without a server is never
  dimmed. The brightness is in the player only; the Language & Subtitles settings page has none yet.
- **Edit markers** (`MarkerEditPanel`, `MarkerEditorViewModel`, the web's `MarkerEditPanel` and `useMarkerEditor`): an
  entry of More with a switch, for an account with `marker_edit`, or an admin acting on the primary profile (or with
  none selected). The panel: 352 px, bottom left above the controls
  (neutral 900 at 95 %, radius 16), moved by its header and kept inside the player; "Edit markers" and "Drag the
  timeline handles, or set points to the playhead."; a row per kind (Intro, Recap, Credits / Outro, Preview) with its
  dot (blue, orange, purple, cyan, as on the seek bar), name and range in mono ("0:03 – 0:12", "Not set"). The open row (white 6 %, a white
  10 % ring; the first kind that has a range at the start) has Set start and Set end at the playhead, Reset to saved
  and Clear. At the bottom the playhead's time, Reset all (while something changed), Cancel and Save (white, a ring
  while it saves). While it is open the controls stay, the seek bar shows the draft (every kind, brighter, 10 px, the
  open one 12 px with a white ring, the track uncut) with a white 6 by 16 px handle at each end of the open kind; dragging one moves that
  end, never past the other (0.5 s apart), with "Intro end 0:50" above it. A new part gets a minute on the other side.
  Esc closes the panel first; another title closes it.
- **Report an issue** (the web's `WatchIssueReport.tsx` and `ReportProblemDialog.tsx`). The flag is the last row of
  More while a movie or episode streams and the server accepts reports from this viewer. It opens the title
  page's dialog over the picture. Playback pauses and stays paused, except in a Watch Party where the room plays on.
  The subject includes the time at opening ("Severance · S01E05 · The You You Are · at 12:34"). The playing file is
  fixed, so the dialog has no Version picker. Below Details it says "Playback details (version and timestamp) are
  included." followed by who sees the report. Only "Report issue" sends it. Cancel, Esc and Back discard a draft.
- **Settings menu** (the web's QualityMenu): a gear that names the quality beside it ("Auto", "720p Medium"; from 1280 px,
  and between 960 and 1024 px, where the compact layout has the room), "…" while the plan changes, and, at a speed other than
  1×, a badge in the accent with it ("1.5×"). Granary's own, as the web shows none: a dot 7 px across fills the gear's inner
  circle and says how the server's stream plays: green (`SiloStreamDirectBrush`,
  Tailwind green-400) for the original video and audio, as direct play or direct stream (a new container, both
  copied), amber (`SiloStreamTranscodeBrush`, amber-400) while the server re-encodes either, also with the video copied:
  any transformation of the server's own but a Dolby Vision strip, tone mapping and ones Granary does not know included.
  It follows the stream the player loads: after a quality, version or audio switch or a restart it changes once the new
  stream plays, and a plan the player turns down before its stream loads never shows. A file played directly, and a
  title still loading (a retry too), failed or ended, show the plain gear. The button's name and tooltip add the method in the playback
  info's words: "Playback settings, Direct Play", "…, Direct Streaming", "…, Transcode"; the name has the quality before
  it and the speed after it ("Playback settings, 1080p, Transcode, 1.5×"). Speed: the value at the right, and under it a row
  of nine equal parts from 0.5 to 3 (0.25 apart up to 2, then 2.5 and 3), the chosen one white (`SpeedTrack`; Left, Right,
  Home and End step through it); it applies at once and is saved as this device's
  `player.playback_speed`. Audio delay (Silo's Android player has it on its Sync page), drawn as the
  subtitle menu's Delay: earlier and later in 50 ms steps up to 5 s either way, the value ("+150 ms", "−200 ms") and
  Reset; a server title follows it at once and it is saved as this device's `player.audio_sync_ms` (Settings → Playback
  → Sound shows the same value, and a change there shows here); a server that does not know the setting has no row, and
  its title plays with no delay, not another server's; a local file starts with the delay as far as this run knows it
  (none on a cold `--play`, which reads nothing from the server) and follows a change made in Settings, also in the
  docked or minimized player, and a step there is only the player's. SOURCE FILE with more than one ("2160p HEVC HDR",
  "Playing" / "Requested" chips): a pick plays that file from where the viewer is. STREAMING QUALITY when the plan offers rungs:
  Auto ("Auto · limited after buffering" under a learned limit), then the rungs with their bitrate grey at the right
  ("12 Mbps") and a check on the one the plan delivers; a pick asks for a new plan. A pick of a file or quality
  closes the menu.
- **Playback info** (the web's PlaybackInfoPanel): a 320 px panel, top left under Minimize and Exit; "Playback Info" with a
  close button, then PLAYER (mpv, the play method: Direct Play, Direct Streaming or Transcode, as the settings gear's dot
  has it, so a remux that converts the audio is a Transcode; the stream's protocol and type, and the file asked for when
  the server fell back to another; and "Sound output: Passthrough (DTS-HD)" only while the sound goes out undecoded, so a
  viewer with a receiver sees it took), VIDEO INFO (the picture's area and the video in pixels, hardware or software
  decoding, frames dropped by the output and by the decoder), PLAYBACK STREAM INFO (the codecs the plan delivers: direct,
  copy or transcoded, as its transformations say; tone mapping to SDR encodes the video, and where a transformation
  Granary does not know may have touched a stream, its line names the codec alone) and CURRENT SOURCE FILE (container,
  size in GiB, bitrates, codec and profile, range type, colour range, the playing audio track's codec, channels and
  sample rate). It describes the stream the player loaded, as the gear's dot does: during a switch the one
  before, until the new one loads. Section heads 11 px bold, rows 13 px, labels grey, values white on the right; read again every second while it
  shows; it stays while the controls fade, until closed.
  Above the rows, Direct Play and Direct Streaming explain what the server sends. A transcode instead asks
  “Why is it transcoding?” and gives the reason the server reported, such as a fixed quality or subtitles it needs to
  draw into the video. An unknown reason says so. When an unfamiliar server transformation alone makes a remux
  count as a transcode, both the panel and the preview say Transcode and leave the reason unknown. A local file
  has no server explanation.
  **Copy** beside Close opens a preview in the same panel. It holds the measurements still while the viewer reads
  them. Copy below the preview writes exactly that text to the clipboard and shows whether it succeeded. Back
  returns to the live rows. A new stream or title also leaves the preview.
- **Watch Party panel** (the web's WatchTogetherPanel), while the room plays its title and has not ended or gone to
  another device: 256 px, black at 80 %, a white 10 % border, radius 12, at the top right, fading with the
  controls (faded, it takes no clicks and no keyboard focus). "WATCH PARTY", the connection's dot (emerald connected,
  amber connecting, red disconnected) and its word; the room code in a monospace font with "2 viewers"; who controls
  playback ("Only you control playback" or "Guests can pause & resume" for the host, "Host controls playback" or "You
  can pause & resume" for a guest); each viewer, "(you)" after this one, with Buffering, Syncing, Ready or Connected,
  scrolling past 160 px. For a profile that manages the room (`self_can_manage_room`) a row under a line: Invite
  (copies the invite link, "Invite link is not ready yet." until the room has one), Allow Pause or Host Only, then Stop
  (for everyone, no question) and End in red, which asks "End watch party?" / "End the watch party for everyone?" with
  End Party and Cancel. One call at a time: the buttons wait while one is on its way. Invite and the policy say what they
  did as the player's notice in the web's toast words ("Invite copied. Room code ABCD1234", "Guests can now pause and
  resume"); Stop closes the player back to the room's lobby and End goes on to Watch Party, so they only say a failure.
- **Watch Companion** (the web's `CompanionPanel`), from the sparkles button, which is there when the server offers it for
  the title: a panel of 372 px at the right of the picture, 12 px from its edge, between the top bar and the controls (a
  narrow window gives it its own width less 12 px on either side). It stays while the controls come and go and never pauses or
  plays. The sync card, the skip pill and the Watch Party panel make room for it or wait. A 15 px heading and Close, a 12 px
  note, the section, and the tabs as pills on a rail, the chosen one paper with black words; words without room scroll and
  fade at the edge. It opens on Just said; with that alone there are no tabs, and a movie has no Previously on.
  - **Previously on**: the episodes before this one in a few lines, each with its episode and time; a line opens to show the
    subtitle it rests on, "Episode description" marks one without. Below them Earlier episodes, page by page with Back to
    recap, and on a season's first episode last season, closed until it is opened. "Translated from German" with Show original
    where the server translated it.
  - **So far**: what happened up to the moment of the last pause that lasted 2 s, from 2:00 on; a line jumps there. The
    server is asked to write it only while the section is on screen.
  - **Just said**: the last lines before the moment the panel opened; a line plays again.
  - **Ask**: a question of up to 300 characters, answered from what was said so far. Numbers in the answer lead to the sources
    under it; one from this episode plays again, with "Back to 20:41" to return. One from an earlier episode is only read.
  - While the server works, its words pulse, with grey rows in place of a recap to come. A guest of a Watch Party reads the
    lines and cannot jump to them.
  - Esc, Backspace (but in the question) and a remote's Back close it first, full screen or not, and the focus goes back to its
    button. The arrows stay inside, Tab goes through it and on to the controls; Left and Right on the tabs choose. It closes as Playing Next opens, and waits while
    the player is minimized or in the mini view.
  - Not here yet: the web's card on pause, its "Previously on" at the start and its Catch Me Up on title pages.
- **Previous, Play/Pause and Next in the taskbar preview** (`PlayerTaskbarToolbar`; Granary's own): hovering over
  Granary's taskbar button shows buttons under the window's preview, while the player has a title, from its load until
  the player is left (minimized to the bar, in the mini view and with the window minimized too). White at Windows'
  small-icon size, with the player's own words as tips:
  - **Previous episode** (a bar and a triangle pointing left), **Play/Pause** (two bars with "Pause" while it plays, a
    triangle with "Play" while paused) and **Next episode** (a triangle pointing right and a bar), in that order, for a
    series episode. A movie or a file played directly has Play/Pause alone.
  - Each is off (Windows greys it) by the media keys' rule below. Play/Pause while the title loads, after it failed or
    ended, and in a Watch Party for a guest the room does not let pause. Previous at the season's first episode, Next at
    the series' last, and both while the title loads or buffers, after it failed or ended, and in any Watch Party, where
    the room decides what plays. While the next episode loads they stay, greyed; they go once the new title is known to
    be a movie, or when it fails to load before that.
  - A press is the player's own button: Previous and Next start the episode before or after from where the profile left
    it, and Play/Pause in a Watch Party asks the room. A press while a button is off does nothing.
  - Leaving the player hides all three at once: Windows keeps buttons once added, so they are hidden, not removed. They
    change only with what they show, never as the position moves on.
  - While the player has them, the taskbar button shows no downloads' progress (Downloads, Layout above); it comes back
    once the player is left.
- **Media keys and Windows' media overlay** (System Media Transport Controls), while the player is open, minimized to the
  bar or in the mini view too: two lines as Silo's apps write them for the system (an episode's own title over "Dark — S1
  · E5", a movie's title over its year, a local file's name), the movie's poster or the episode's still (else the
  backdrop), given to Windows as bytes from the artwork cache, and the timeline in the title's own time, shown again at
  most every 2 seconds while it plays, at once on a pause or a seek. Play and Pause, Rewind and Fast forward (the skips
  by the profile's seconds), a place on the timeline, and Previous and Next where the player has those episodes and is
  neither loading nor buffering (one press, one load); no Stop, as in the apps' video players. They are the player's own
  commands: in a Watch Party play and pause ask the room and work for the host or a guest the room lets, seeking for the
  host only, and there are no episodes around. A key whose button is off does nothing, also one Windows sent before the
  room took a right away. Loading shows as changing, a failed title as stopped, and leaving the player (Exit, a movie's
  end, the room moving on) takes Granary off the overlay at once.
- **Discord status** (`PlayerRichPresence`; Granary's own), while Settings → Playback → This PC → Show what's playing in
  Discord is on and the Discord app runs on this PC, the player minimized to the bar or in the mini view too. Discord
  writes "Watching" itself, in the viewer's language, and the member list shows the first line ("Watching Dark", not
  "Watching Granary"). The lines are English: the series over "S01E03 · Secrets" (two digits at least, the code alone for
  an episode without a title), a film over its year (nothing without one), another kind of Silo title by the title the
  player shows; while paused " · Paused" after the second line, or "Paused" alone. Only Silo titles show: a file or URL
  played directly (`--play`) shows no status at all, as its name may be private, and neither does a title without a name.
  While it plays, a timeline with the time left, in real time at another speed; none while paused or before the length
  is known. The picture is the title's TMDB poster (a film's own, an episode's series'), with Granary's logo small in its
  corner ("Granary") and the first line as its tooltip; without a poster (Requests off on the server, another kind of
  title) Granary's logo alone. "View on TMDB" opens the film's or the series' TMDB page, when the server knows its TMDB
  id. Never anything of the server's address. A line is cut to Discord's 128 bytes with "…", and a one-letter title is
  padded so Discord takes it. It goes as soon as nothing plays (the player left, a title loading, failed or ended) or the
  switch is off, and shows again when it is turned on. A title that starts, the next episode too, shows once its own
  stream plays, never with the position, length or pause of the title before. Discord takes about 5 updates in 20
  seconds, so it changes only with what it shows (another title, a pause, a seek or stall of more than 3 seconds, the
  length once known, the speed), at most every 4 seconds with the latest state; playing on sends nothing.
- **The display stays on** (`PlayerKeepAwake`, as Android's player keeps the screen on) while a title loads, plays or
  buffers, minimized to the bar, in the mini view and with the window minimized too; `powercfg /requests` lists
  Granary.exe with "Playing video" under DISPLAY and SYSTEM then. Paused, ended, failed or left, Windows' own display
  and sleep timeouts apply again. Sound without a picture (an audio file played directly) keeps only the computer
  awake, not the display: "Playing audio" under EXECUTION and SYSTEM.
- **Fill screen** (the web's video fit): the picture fills the page and is cut where it does not fit (mpv `panscan`);
  a new title shows its whole picture again.
- **Mini view** (the web's Picture in Picture, P): the window becomes small (480 by 270), stays above the others
  (CompactOverlay) and shows only the picture, with play/pause in the middle and the way back top left, fading as the
  controls do once the mouse leaves it (a tap shows and hides them); the pills, the playback info and the Playing Next screen wait for the full window, the countdown runs
  on. Esc or P returns to where it was opened from: full screen, or the window as it was; full screen (F, F11) goes
  there from the mini view, and leaving the page returns first.
- **Subtitle look**: text subtitles follow the profile's `playback.subtitle_appearance` as the Android and Apple
  clients draw it (size at 1080 lines, font, colour and opacity, box, shadow or outline in the outline colour,
  bottom, lower third or top), mapped to mpv's `sub-*` options; styled ASS and image subtitles keep their own.
  While the controls show, subtitles at the bottom move up by the bar's height (`sub-pos`) and back when they fade.
- **Seek bar** (the web's `SeekBar`): a 6 px track (white 26 %), the played part in the accent, the marked parts tinted at
  45 % over it: blue (intro), orange (recap), purple (credits) and cyan (preview). The track is cut with a 2 px gap where
  each chapter starts (`SeekBarSegments`; none in the first and last half percent), but not below 640 px, nor while markers
  are edited. The thumb always shows, 16 px and white with a dark ring, so a paused picture says where it is. What the
  player holds of the stream is lighter (white 42 %), one stretch
  for each range mpv's cache keeps, as the web draws a video's buffered ranges: ahead of the position as the stream
  reads, and after a seek ahead the part read before too, while mpv keeps it. mpv counts a stretch once it holds a
  whole keyframe interval, so the ranges grow in those steps and a stretch left before that is dropped. They are in
  the title's time like the position, within its length, follow at most four times a second, and show only while
  the stream can be sought (none while one loads, is replaced or reconnects, nor without a known length); a local
  file has no cache and shows none. The minimized bar's seek bar shows them too.
  Under the pointer the track grows to 9 px and the thumb by a tenth, a hairline marks the place, and a bubble 12 px above
  the track shows the time there (14 px semibold), above it the part it
  lies in ("● Intro 0:03-0:12") and under it the chapter (12 px, grey). With a picture the bubble is the web's
  192 px card (radius 12, a caret under it): the trickplay thumbnail of that time, or while its
  sheet loads and without previews the part's or the chapter's picture, or a faint film frame on a gradient; the
  lines sit left under it. A download shows the previews kept with it, also without a connection; one made before
  they were kept gets them at its next refresh while the server answers. The part under the pointer gets a white 80 % ring.
  WinUI does not always say that the mouse left, so while it counts as over the bar Windows is asked five times a second
  where it is (`MouseWatch`, also for a channel's bar), and the line and the bubble go once it is elsewhere or the controls
  hide. It seeks on click and when a drag is released, never while dragging or when the
  position moves on, and keeps the target until playback has caught up, so the bar does not jump back. Keys:
  Left and Right by the skip intervals, Shift for 5 s, Home, End. On a server stream, a sequence of Left or Right
  presses moves the preview immediately and seeks once, 200 ms after the last press. The same applies to the
  gamepad's bumper jumps when chapters are unavailable. A drag replaces a pending preview and seeks on release.
  Local files, downloads, Watch Parties and explicit positions keep their existing controls. Screen readers get a
  slider whose value is the position in words.
- **Skip pill** (the web's `IntroSkipButton`): bottom right, 32 px from the side and 24 px from the bottom, and 8 px above
  the dock while the controls show; glass, 15 px semibold with lucide's skip icon after the words. Every pill fills from the
  left in white 20 % over its 10 s (Silo's apps' time; the web still has 5 s); after an automatic skip "Watch Intro" with
  "Intro skipped" above it (12 px on a small round card, so it reads on any picture, and read out). "Skip Recap",
  "Skip Credits" and "Skip Preview" are timed as "Skip Intro" is, and wait while it shows. Once its 10 s ran out, a
  pill comes back, without the fill, whenever the controls show while playback is still in its part, and hides again
  with them, focus on it or not (it holds them no longer than the web's does), as the web's untimed offer (Silo's design
  for intro skipping, `ask`); it is gone once playback leaves the part, and seeking back in offers it with its 10 s
  again. While the Playing Next screen shows, the pill is hidden and its time stands.
  That offer takes no focus and gives up the focus the timed pill had; Esc, a remote's Back and a pad's B are not its,
  nor are OK, Space and A from elsewhere: only with focus on it (Tab, or the arrows from the controls) do Enter, Space,
  OK and A press it, as on the web; without focus Space plays and pauses, and over every other pill and focused button
  of the full player it still does. Esc turns a timed pill away, for good, before it does anything else. A press is judged by where
  playback is then, a seek on its way included: Skip Intro and a part's pill skip only from inside their part, Watch
  Intro goes back only from the intro's start on; otherwise the pill just goes, so a press right after seeking away
  never skips what is not marked. From before the intro, Watch Intro lets playback reach the intro, which then plays.
  Where the profile turned on Show marker confidence or Show marker source (Settings → Playback), every pill (Watch Intro
  too) has a card like that above it, and above "Intro skipped", 6 px apart: the confidence
  as a whole percentage, where the marker came from, or both, "20% · Detected" (the web's `lib/markerProvenance.ts`).
  The source reads "Detected" for Silo's own detection, "Edited" for a person, and a provider by the name the web gives
  it (a plugin's by its capability, not its installation), else its own id; "Online" for an online source that names
  none. An unrated marker has no percentage, never 0 %; with nothing to say there is no line, and the pill keeps its
  shape. A later read of the markers that names another source changes the line of a showing pill at once; one that
  moves the part away from where playback is (a seek on its way included) takes Skip Intro or the part's pill away
  until playback reaches it, so a pick never skips what is no longer marked (Watch Intro stays, it only goes back).
  The two switches are read as a title starts, as the other skip settings, so a change applies from the next title.
  A pill takes focus when it appears (all but the Skip Intro back with the controls), as the intro pill of Silo's TV
  app (`TvIntroAutoSkipBanner`): Enter, a remote's OK and a game controller's A press what shows, with its ring after a key
  or the pad. Only from the picture: a control the viewer is on, an open menu, a panel and the marker editor keep focus,
  and so does a seek being made (a drag, a pad's seek). When the controls hide, focus leaves even a button the
  mouse pressed. A visible timed prompt takes it, otherwise it returns to the picture. The other keys
  go on as on the picture: Space plays and pauses, Left and Right skip, Up brings the controls. When the prompt goes,
  focus is the picture's again (`PlayerPage.SkipPrompt.cs`).
- **Plan change** (Granary's own; `PlayerViewModel.PlanChange`): while the stream is planned anew, Granary's mark runs
  its loading loop in the skip pill's corner: 32 px on a 44 px disc (black 45 %), above the bar
  while the controls show and above the skip pill, 12 px apart, when it shows; hidden in the
  mini view and the bar. It counts what the web counts as `replanning || replacing`: a quality, another file, an audio
  or subtitle track the stream cannot switch to itself (leaving a burn-in, a subtitle the viewer added), a seek outside
  what the stream holds, and a new attempt after the server lost the session. It shows from the request until the new
  stream's first frame, and goes when the server refuses (the stream plays on), on a failure or when the player is left.
  A reconnect is not one: it shows as buffering. The old stream plays on until the new one loads; meanwhile only the mark
  and the settings button's "…" show the change. Screen readers hear "Switching quality", "Switching version",
  "Switching audio", "Switching subtitles", "Seeking" or "Restarting playback" once per change, when it has lasted
  500 ms, in the mini view and the bar too.
- **Next episode** (the web's PlayingNextScreen):
  - As long before the end of an episode as Show Next Up says (30 s by default; "At end" only there), or, with "When credits
    start", as its end credits start (the time before the end for an episode without a credits marker, for a viewer who
    sought past their start, and when the credits skip themselves), the Playing Next screen takes the page, its still
    blurred at 15 % behind black 60 %. `PlayingNextLayout` places it:
    - From 1024 px on, the finishing episode stays large on the left: 48 px in, in the middle of the height, 44 % of the width
      and 832 px at most, 16:9, radius 16, a white 10 % edge. What comes next stands to its right, 48 px after it, up to 544 px
      wide, its texts at the left. The web's handle to size the video is not here. Once the episode has ended, its picture
      fades out (0.5 s) and the column slides to the middle as it is (0.6 s, from 0.35 s on; at once without Windows'
      animations), where the web leaves it at the side; a screen that opens at the end has it in the middle from the start.
    - Below that the episode plays in a 320 px window top left, and the column, up to 820 px wide, stands in the middle with
      its texts centred.
    - The video says "Still playing · click to return" at its foot; a click on it returns to it, and the end then
      waits for the viewer, unless they press Skip Credits or Skip Preview. It fades out at the end.
  - The column, top to bottom: "UP NEXT", or "STILL WATCHING?" where the Still watching prompt holds the countdown back
    (12 px semibold, wide spacing, the lamp); the still, as wide as the column and up to 30 % of the page high, 300 px at most, cut
    above and below beyond that ("No preview available" without one; asked of the server as wide as it can be drawn, as the
    web's `upNext` widths); the series (24 px semibold); "S1:E4 · Title", the title left out while it is only the "Episode 4" the server
    gives an untitled one; the air date and runtime; two lines of overview (left out for an episode not started while the profile
    hides descriptions, and its still blurred while it hides images, as on cards).
  - Then Play Next Up, a paper pill 56 px high with the focus on it, and beside it what happens without a click: "Starts on its
    own when the credits end" while it will, and once the episode has ended a 40 px ring in the lamp with "Starts in 8s"
    (10 s, or Settings' "Countdown length"; screen readers hear it once, as it starts). With Settings' "Count
    down during the credits" the ring runs as soon as
    the credits open the screen, beside the episode that plays on. A pause takes it away and playing on starts it anew; after a
    seek the line for the credits' end stands there again. The Auto-play switch under it is the profile's
    `playback.auto_play_next`.
  - On Deck (Continue Watching without this series) closes the column (`OnDeckRow`): three 16:9 cards beside each other, two
    in a narrow window, with a 3 px bar of what was watched, the title, "S2:E6 · Title" and "30 min left"; a mouse darkens the
    picture and shows Play on it. The arrows across from the heading page by as many cards as show and are there only when more
    do not fit.
  - Close (Esc), a glass disc, top right. Enter plays the next episode. With Show Next Up off there is no screen: the episode
    plays to its end and the player goes back, as after a movie.
  - Without a next episode the screen says "You've finished {series}" with Back. A movie's end goes back outside a shuffle.
  - During **Shuffle** the same screen offers the server's next pick for movies and episodes alike, also with Show Next
    Up off. The
    web's `ShufflePlayingNext` names the scope in a chip ("Shuffling Lupin · Season 2") above "UP NEXT AT RANDOM".
    A movie shows its title and backdrop. An episode shows its own series, still and code or air date with the
    profile's spoiler protection. Pick Another beside Play Next Up exchanges the pick and a new title gets the
    full countdown. A click on the video turns away the prompt until the end and stops auto-play
    for this pick. Stop shuffling under the buttons ends the shuffle and exits. With only this title left or
    nothing playable the screen says Finished and waits. A title chosen from On Deck plays normally. A pick streams
    even when this PC has its download: a download is one file and does not know the pick's other parts.
- **States**: preparing shows Minimize, Exit and the web's spinner (`HudRing`: a quarter ring that turns in 0.9 s, 36 px), no
  transport. A picture that stands still puts a larger one (56 px) on a dark disc over it once that has lasted 500 ms, as the web delays its spinner so brief stalls do not flash it: buffering,
  reconnecting, and during a plan change the wait for the new stream (the web's spinner comes from the video's
  `waiting` event, so a picture that still moves has none). It goes as soon as the picture moves. Failed shows a
  panel over the darkened player with the message, Retry when it can help and Back; keyboard focus moves to them. Ended keeps the controls up.
- **Auto-hide**: during playback the controls fade after 3 s without pointer
  movement or a key, wherever the pointer rests in the full player, on them or at the edge of the screen, as on the
  web; the cursor goes with them while it is over the picture, however they hide (the wait, a remote's Back, a tap).
  They stay while paused, preparing, buffering, failed or ended, during a seek drag, while a flyout or a subtitle
  panel is open, the markers are edited, a control in them has keyboard focus, or the mouse is over the mini view
  (`PlayerControlsIdle`; the log names the hold once). A real move of the pointer (the cursor's own test, below) or any
  key brings them back: the noise of a mouse lying still wakes neither the cursor nor the controls. The cursor
  follows the pointer only (`PlayerCursor`): it comes back with a real move of the mouse (5 view pixels or more within 300 ms, more screen pixels at a display scale above 100 %, so a mouse lying still
  that reports a knock or its sensor's noise of a few pixels does not wake it,
  measured on the screen: not the framework testing a still pointer again, not slow drift, not the page moving under a
  still pointer as the window goes full screen or changes scale), a press of a mouse button or a pen (a click that pauses
  brings the controls up, and they need the cursor), any move of a finger or a pen, and when the player closes, never
  with a key or the player's own changes, so a remote does not put it back over the picture; paused by a key, it too
  stays away until the mouse moves or clicks. A cursor the controls left showing because another window was under the
  pointer as they hid (a notification, the volume flyout) goes once it is over the picture again: on a pointer event
  that is no move (looked at no more than every 250 ms), when the window is activated or changes, and on a look every
  250 ms while it waits.
  A player button shows its highlight only while the pointer is on it or its menu is open; the highlight fades in and out
  over 0.1 s with the button's own state (`Themes/SiloHud.xaml`), also when the controls hide in between.
  Hidden controls take no clicks. The cursor goes as the page's `ProtectedCursor`, a blank one made at run time (`BlankCursor`):
  `ShowCursor` does not reach WinUI content, whose cursor WinUI's input stack sets per element.
  Moves count from where the pointer is as the cursor hides, not from where the page saw the mouse last: it does not see
  moves over an open menu or a window in front, and a pointer event without a move would else bring the cursor back.
  WinUI does not keep a hidden cursor, though. Whenever Windows works the cursor out again without the mouse having
  moved, as it does when any window changes, WinUI shows the arrow, and nothing an app sets shows until the mouse really
  moves: not an element's cursor, not the window's (`InputPointerSource.Cursor`), not `SetCursor`, whether from a timer
  or in answer to `WM_SETCURSOR` (microsoft-ui-xaml issue 11942; each of these was tried and measured here). A hidden
  cursor came back that way by itself, a moment after the controls went or minutes into a pause. So while the cursor is
  hidden in the full player, an invisible window of Granary's own lies over the picture (`CursorShield`, laid by
  `PlayerPage.KeepShield`): a child of the main window, layered and without a surface, as WinUI's own input window over
  the title bar is. Over it Windows asks Granary for the cursor each time (`WM_SETCURSOR`) and draws the blank one, also
  under a mouse that lies still. It covers the page without the title bar's strip in a window, so the title bar, the
  caption buttons and other windows keep their cursors, and it is taken away while a dialog, a menu or a flyout is
  open (seen at the next look, every 250 ms): one inside the window would lie under it. It is made at the place it covers, and made anew
  when that changes (the window's size or mode): Windows finds such a window under the pointer only where it was made.
  While it is up the pointer is not WinUI's, so the page does what WinUI did with it:
  - a move of the mouse or a pen is measured as any other, and a real one shows the cursor and the controls and takes
    the shield away;
  - a finger's drag shows them too, as a finger's move over WinUI does, once it went further than a tap may (the
    click's 16 px), and is then no tap wherever it ends; the move Windows makes to where a finger goes down, and a tap's
    small one, are none;
  - a press of a mouse button shows the cursor and the controls too, whichever button, and the shield goes with its
    release; only the left one clicks;
  - a double click is told from its two clicks (`PlayerClicks`, within Windows' double-click time): the first shows the
    cursor and takes the shield away, so the page sees only the second pressed and let go, a click of its own;
  - the click or tap goes to what WinUI had under the pointer as the press began, before the controls came up: the
    picture, which plays, pauses or goes full screen as ever, or a button (the skip pill),
    which is pressed as a screen reader presses it; anything else gets no click, the viewer having aimed at what they
    could not see;
  - a finger or a pen always shows the cursor, so what it touches next is WinUI's again;
  - the mouse's back button goes back.

  Uncovered or laid elsewhere during a press, the shield stays for the release, or the click would be lost between the
  two. The log says
  when the shield is laid and gone, should Windows ever draw one of its own cursors over it (with the window under the
  pointer), what brought a hidden cursor back (how far the mouse moved and how long it had lain still, or a finger or
  pen) and how far the mouse went while the cursor showed.

- **Mouse**: a click on the picture plays or pauses (after 250 ms, so a double click does not), a double
  click toggles full screen. Press and release make the click, however far the mouse moves between them, as in the web's
  player; WinUI's own tap is lost after a few pixels. On touch a tap shows or hides the controls.
- **Keyboard** (the web player's map, docs/api-contract.md 13.5): Space and K play/pause, F full screen (the window's,
  as F11, which works everywhere),
  P the mini view, Esc turns away an intro pill, else closes the marker panel, else leaves full screen or the mini
  view, else closes, M mute, C
  subtitles off and on, Left/Right skip, Ctrl+Right and Ctrl+Left jump to the next and previous chapter (see the
  Chapters menu). Up and Down do as Settings → Playback → This PC says. By default as on Silo's
  TV app (a remote has its own volume buttons; M mutes and the slider, reached with Tab, sets it): from the picture Up
  shows the controls with focus on Play/Pause and Down opens the audio menu when there is a track to choose, else the
  subtitles', else the playback settings (the TV app's panel opens on audio, else subtitles, else video; of those, the
  first Settings → Playback → Player buttons shows, and with none Down does nothing), and on a shown control they move
  from it. Set to Volume they set it ±5 as on the web, and move only off the seek
  bar. In the minimized bar, while the title loads and after it failed they always set the volume ±5. A remote's Back (Browser Back) and Backspace do as Esc
  does, but leave full screen alone (a media PC runs in it); OK (Enter) with focus on the picture only shows the
  controls, focus on Play/Pause, as on Silo's TV app, also when the pointer (an air mouse's) already shows them (so does
  OK on the minimized bar's picture); while a skip pill shows, OK on hidden
  controls does what the pill says instead (Skip Intro, Recap, Credits, Preview, or Watch Intro) and the controls stay
  away, and with the controls shown OK presses the pill too, which has focus since it appeared (see "Skip pill"; before,
  OK then went to Play/Pause); in the mini view OK lands
  on its own Play/Pause. From then until the controls hide, with focus on one of them,
  the arrows move between them (past the volume slider, which Tab still reaches; Down from the seek bar lands on
  Play/Pause); they hide after 5 s without a key, focus or not, as on Silo's TV app, and focus goes back to the picture.
  Silo's TV app has no volume control in its player (the TV's remote sets the volume), so the slider is no stop for the
  arrows: on it every arrow sets the volume, and a remote could not go on to the buttons beside it. A remote sets the
  volume with its own volume keys, M mutes, and Up and Down set it where Settings gives them the volume. For the move the
  slider is taken out of the tab stops, at every display scale; a rectangle for the arrows to leave out
  (`FindNextElementOptions.ExclusionRect`) held only at 100 %, since WinUI scales it and not the bounds it compares it
  with, so on a TV at 150 % focus landed on the slider (`FocusRectangleTests`).
  A button reached with Tab keeps the web's arrows and keeps the controls up, as on the web. Up and Down on a shown control move from it
  and turn the arrows over to the controls, however focus got there (an air mouse's click). The remote's Back and
  Backspace with the controls shown
  hide them, as the TV app's ladder has it, unless paused, a skip pill shows (Back turns it away; not the Skip Intro back
  with the controls, which hides with them) or the marker editor is
  open. Holding Back keeps the controls hidden until the next press. Esc keeps the web's
  keys. A held OK does not press the button it lands on. Space wins over a
  focused button, but for the Skip Intro back with the controls, which it presses (see "Skip pill"); arrows go to a focused slider first, Ctrl+Left and Ctrl+Right do not. Nothing applies while a text field, an open menu or a subtitle panel has focus
  (Esc, Backspace and the remote's Back close the panel, focus back on Subtitles), or with Ctrl, Alt, Shift or Windows
  held, but for Ctrl+Left and Ctrl+Right (Ctrl alone). The keys are handled on the page, not as keyboard
  accelerators, so no accelerator tooltip appears; the buttons announce them through
  `AutomationProperties.AcceleratorKey`.
- **Hidden buttons** (Settings → Playback → Player buttons, `PlayerBar.AllowsKey`): a hidden button is off, keys and
  remote included. Volume hidden: M does nothing, and with Up and Down in the player set to Volume, so do Up and Down
  (also while the title loads or after it failed, where they otherwise always set it); the minimized bar keeps its own
  Mute, and there M and the volume keys still work. Subtitles hidden: C does nothing; a subtitle that shows stays.
  Chapters hidden: Ctrl+Left and Ctrl+Right do nothing. Watch Companion hidden: its panel closes, and the server is asked
  nothing for it. Mini view hidden: P does nothing, so in the mini view P no
  longer leaves it; Esc and its own button still do. Full screen hidden: F does nothing; a double
  click on the picture and F11, the window's, still switch. Playback info hidden: its panel closes and does not
  open. Fill screen hidden: the whole picture shows again. Edit markers hidden: the marker panel does not open; one that
  is open stays, with its draft, until it is saved or closed. Sleep timer hidden: a running timer ends. Audio, Subtitles
  and Playback settings hidden: Down never opens their menu. Hiding Playback settings hides speed, audio delay, version
  and quality; Report an issue stays in More. Granary has no key for Playback info.

### The web player, measured

Read from the web's sources (`web/src/styles/player-hud.css` and `web/src/player/components`, silo-server `df1ec5d0`), 16 px
to the rem. The Apple and Android apps decide how the player behaves (track choice, switching, saving picks); the web decides
how it looks.

- **Colours**: paper `#F5F3EF`, ash `#BDBAB3`, ink `#0E0E11`, panel `rgb(16 16 19 / 0.93)`, glass `rgb(20 20 24 / 0.62)`,
  hairline white 12 %, hover white 10 %; the lamp is the theme's accent, lightened until it reads on the panel. Everything
  eases with `cubic-bezier(.22, 1, .36, 1)`; the controls fade in 300 ms and do not slide.
- **Focus**: a 2 px ring in the lamp, 2 px off, with a dark halo. A disabled icon is paper at 42 %, a disabled row at 45 %.
- **Buttons**: bare round icons of 44 px with a 22 px icon; glass discs of 48 px beside a 60 px paper disc with an ink icon;
  labels 13 px semibold, 6 px from the icon, 14 px of padding at the sides.
- **Panels**: 16 px corners, a hairline, 12 px above the button; a 15 px semibold heading; rows at least 40 px high with 10 px
  corners, 15 px text, what is secondary 12 px in ash, a check in the lamp.
- **Timeline**: a 6 px track, 9 px under the pointer or with the focus, 2 px gaps at chapters, a 16 px thumb that always shows,
  a 192 px preview card with a 12 by 6 px caret.
- **Differences**: Granary has no blur behind glass and panels, starts its top buttons below the title bar's strip, keeps
  a compact layout's menus above their button (the web pins them to the corner), and loads on black without the title's
  backdrop. The web's touch sheets, its upright-phone layout and the buffering pill have no
  counterpart here.

### Pills

Silo's web rounds pills with `rounded-full`: the radius is clamped to half the height, so the ends are half
circles and the sides straight. WinUI does not clamp a radius: 999 on a 44 px high button draws an oval.
`controls:Pill.IsEnabled` sets the radius to half the shorter side whenever the element is sized; every style that
uses `SiloPillCornerRadius` sets it, and so must any element that uses the radius directly.

### Text in fields

A browser centres the text of a one-line input. WinUI's fields put it at the top, with a padding made for the system font,
so text in Plus Jakarta Sans sat too high, most of all in a field stretched to the select beside it.
`controls:FieldText.IsCentered` centres the text and its placeholder. App-wide styles in `Themes/Silo.xaml` set it for text,
password, search and number boxes; a field style with a key takes their place and sets it itself. Paddings are the same above
and below. Fields of several lines start at the top (`FieldTextTests`).

### Scroll bars in the sidebars

The web's sidebars show their scroll bar only under the mouse (`.sidebar-scroll` in `app.css`). WinUI's bars go by time: one
stays for seconds after the mouse has left, and goes under a mouse that rests. `controls:HoverScrollBar.IsEnabled` ties the
bar of the app's sidebar, Settings' and Admin's to the mouse: it shows while the mouse is over the sidebar, fades out in the
web's 200 ms as it leaves, and stays while it is dragged (`HoverScrollBarTests`). It has WinUI's look, and it always shows with
Windows' "Always show scrollbars" on, which it follows as it changes. Pages keep Windows' bars, as the web's pages keep the
browser's.

## Accounts and permissions

The web client was inspected with an admin account, which shows more (file paths under "Media
locations", the Admin area). Granary renders what the API returns for the signed-in account and hides a
section when its data is absent; nothing is shown because an account is assumed to be an admin.
