# Silo native API contract for the Windows client

This document describes the part of Silo's native API that the Windows client uses: discovery,
sign-in, tokens and profiles, the catalog, playback protocol v3, stream authentication, progress,
and intro-skip markers. It is derived from the current code, not from assumptions.

**Derived from** (2026-10-24):

| Repository | Commit |
|---|---|
| `Silo-Server/silo-server` | `dbf41c54` |
| `Silo-Server/silo-android` | `0545b85d` |
| `Silo-Server/silo-apple` | `e9ea909d` |

How it was checked: every section was fact-checked claim by claim against the server code, the
generated contract and the reference clients (about 800 claims). Each reported error was confirmed
by an independent second check before it was corrected. Nothing was run against a live server;
items that need one are marked "not verified" in the appendix or listed in 13.4.

The server is pre-1.0 and the API can still change. The code is the source of truth: when this
document and the server disagree, the server wins and this document gets fixed. Before implementing
an area, re-check it against the generated contract `silo-server/contracts/api/v2/openapi.json`
(and the fixtures in `silo-server/contracts/api/v2/fixtures/`). Paths in this document are relative
to the root of the named repository.

### Contents

1. [Which API: `/api/v2` only](#1-which-api-apiv2-only)
2. [Wire conventions](#2-wire-conventions)
3. [Adding a server](#3-adding-a-server)
4. [Sign-in](#4-sign-in)
5. [Tokens and refresh](#5-tokens-and-refresh)
6. [Profiles, profile headers, and client identification](#6-profiles-profile-headers-and-client-identification)
7. [Catalog](#7-catalog)
8. [Playback protocol v3](#8-playback-protocol-v3)
9. [Media delivery and stream authentication](#9-media-delivery-and-stream-authentication)
10. [Progress, resume, and completion](#10-progress-resume-and-completion)
11. [Markers, intro skip, chapters, and trickplay](#11-markers-intro-skip-chapters-and-trickplay)
12. [Realtime events](#12-realtime-events)
13. [Consequences for the Windows client](#13-consequences-for-the-windows-client)
14. [Downloads and offline sync](#14-downloads-and-offline-sync)
15. [Control from Silo's phone apps (SiloCast)](#15-control-from-silos-phone-apps-silocast)
- [Appendix: where docs and code disagree](#appendix-where-docs-and-code-disagree)

## 1. Which API: `/api/v2` only

The Windows client uses Silo's **native** API, not the Jellyfin-compatible one, and specifically
**`/api/v2`**:

- `/api/v1` is a frozen alpha contract, kept only through a pre-1.0 bridge and then retired; its
  routes will answer `410 Gone`, except the retained `/api/v1/health` and `/api/v1/ready` probes (`silo-server/docs/architecture/api-contract.md:11-41,1743-1766`).
- `/api/v2` is Silo 1.0's first stable native API and becomes additive-only at the 1.0 lock.
- The contract says updated native apps **require v2**: they confirm the server contract with
  `GET /api/v2/system/info`, show a clear "server update required" message on a v1-only server, and
  never fall back to v1 or replay a failed v2 request against v1
  (`api-contract.md:1314-1331`).
- Both reference clients follow this. Android calls `/api/v2` for everything except an
  unauthenticated root `GET /health` liveness call
  (`silo-android/docs/api-v2/android-migration-status.md`; that route does not exist on the server,
  see 3.1); Apple keeps exactly one v1 path, the `/api/v1/health` liveness probe
  (`silo-apple/docs/native-api-v2.md`).

The v2 operations are generated with Huma from Go types into OpenAPI 3.1. Every running server
serves its exact contract at `/api/v2/openapi.json` and a Swagger UI at `/api/v2/docs`.

### How to read this document

Sections 2–6 cover the rules every request follows and how a user gets signed in. Section 7 covers
browsing. Sections 8–11 cover playback end to end. Section 12 covers the realtime sockets. Section 13
turns all of it into concrete decisions for the Windows client. The appendix lists every place
where docs and code disagree.

Where a section says what Android or Apple does, that describes their current behaviour as a
reference, not a requirement.

## 2. Wire conventions

Source: `silo-server/docs/architecture/api-contract.md:596-773,922-1036`,
`silo-server/internal/apiv2/problem.go`.

### 2.1 Requests and responses

- Base path `/api/v2`. JSON member and query names are `snake_case`. Query booleans are lowercase
  `true`/`false`; arrays are repeated keys; no trailing slashes.
- JSON only: send `Accept: application/json` (or omit it; `*/*` and `application/*` also select
  JSON); an `Accept` that excludes JSON is `406 not_acceptable`. A JSON request body must carry
  `Content-Type: application/json` (`charset=utf-8` is the only allowed parameter) and no
  `Content-Encoding`, otherwise `415 unsupported_media_type`; bodies over 1 MiB are
  `413 payload_too_large`.
- **Omit optional request members; send `null` only where the schema declares the member
  nullable** (a PATCH "clear", e.g. `ProfileUpdate.pin`). Anywhere else an explicit `null` is
  `422 validation_failed` (fixture `login_provider_null.json`), so the serializer skips nulls by
  default.
- **Unknown query parameters are rejected** with `422 validation_failed` (`errors[].code`
  `unknown_parameter`). Parameters that a
  capability document gates (image widths, `include_items`, `type=video_with_episodes`, …) may
  only be sent after the document advertises them.
- Required response members are always present, but a member the schema declares nullable
  (`type: [..., "null"]`) can be an explicit `null`, the documented "known to have no value"
  state. Many of these are required, for example `Profile.max_advisory_age` (null = no limit),
  `ProfileVerification.expires_at` (null today, because profile tokens do not expire),
  `PlaybackConnection.learned_limit` and `LoginSession.last_seen_at`. Model them as nullable
  (`int?`, `DateTimeOffset?`, nullable references). Other optional members are **omitted** (not
  `null`) when unknown. Arrays are never `null`, except the admin access-policy allowlists
  (`library_ids`, an access group's `allowed_permissions`), where `null` means unrestricted.
  Response enums can gain values: always keep an "unknown" fallback when deserializing.
- A single resource is a bare object; a collection is `{ "items": [...], "page"?: { "has_more", "next_cursor"? } }`
  (`page` omitted for bounded lists). `201` carries `Location`; `204` has no body; async work is
  `202` with a job resource.
- IDs are opaque strings. Numeric keys (`library_id`, `file_id`, `person_id`) are canonical
  positive decimals; send them back unchanged. Content IDs look like `movie-tmdb-228064`,
  `episode-tvdb-296762-1-5`, or `local-<hex>`; URL-escape them in paths.
- Instants are RFC 3339 UTC with milliseconds (`...Z`); dates are `YYYY-MM-DD`. Durations normally
  carry the unit in the name (`position_seconds`); exceptions are listed in [7.9](#79-unit-and-shape-quirks).
- Pagination: `limit` (default 50, max 200 unless the operation declares its own default or a
  lower maximum, e.g. `listPeople` 20/100; above the maximum is `422`) plus an opaque `cursor`.
  Cursors are bound to the operation, viewer, filters, sort, page size and image parameters; a bad
  or stale cursor is `400 invalid_cursor` → restart from page 1. No offset paging.
- Sorting: `sort=field` (ascending), `sort=-field` (descending), several keys comma-separated. An
  unknown or repeated field is `422 validation_failed` with `errors[].code` `invalid_sort_field`
  at `query.sort`.
- Caching: JSON defaults to `Cache-Control: no-store`. Capability documents use
  `private, no-cache` with a strong `ETag`; revalidate with `If-None-Match` (→ `304`).
- Retry safety is per operation (natural idempotency, client-minted operation IDs such as
  `stop_id`, or "non-retryable"). There is no global `Idempotency-Key`.

### 2.2 Errors: RFC 9457 Problem Details

Every v2 error is `application/problem+json`:

```json
{
  "type": "https://siloserver.org/docs/api/v2/problems/validation_failed",
  "title": "Validation failed",
  "status": 422,
  "detail": "The request did not pass validation; see errors.",
  "instance": "urn:silo:request:000000000000000000000003",
  "errors": [{ "location": "header.x-profile-id", "code": "required", "detail": "..." }]
}
```

- The **problem code is the last path segment of `type`**. Branch on it, never on `detail`.
- `instance` matches the `X-Request-ID` response header (useful for support logs; it is not a
  secret).
- `Retry-After` accompanies `429` and applicable `503` responses.

Shared codes a client must handle (full catalog in `silo-server/internal/apiv2/problem.go:26-112`):

| Status | Code | Client reaction |
|---|---|---|
| 400 | `malformed_request`, `invalid_cursor` | Bug / restart paging from page 1 |
| 401 | `authentication_required`, `invalid_token` | Refresh the access token, retry once. Not on `POST /api/v2/auth/login` (wrong credentials, 4.1) or `POST /api/v2/auth/refresh` (sign in again, 5.1) |
| 401 | `token_refresh_required` | Refresh and retry; do **not** sign out |
| 401 | `session_expired` | Login session revoked: sign in again |
| 403 | `profile_verification_required` | Ask for the profile PIN |
| 403 | `password_change_required` | Account has a temporary password (see [4.1](#41-password-sign-in)) |
| 403 | `permission_denied` | Not allowed (also: disabled account at login) |
| 404 | `not_found` | Missing or hidden resource (also: unknown `X-Profile-Id`) |
| 409 | `capability_disabled`, `capability_not_configured`, `conflict` | Feature off / state conflict |
| 410 | `playback_session_ended` | An administrator ended the playback session: leave playback (sections 8.7, 9.5, 10.1) |
| 410 | `playback_session_paused_timeout` | The server ended the playback session because it stayed paused too long, for a start that listed `paused_timeout_v1`: leave playback with its own notice (sections 8.7, 8.9, 10.1) |
| 410 | `device_login_expired` | Only when approving another device's expired sign-in request (not in the MVP); a polling device sees `status: expired` instead |
| 410 | `client_upgrade_required` | Reserved for the retired `/api/v1` tombstone; no v2 handler emits it today |
| 422 | `validation_failed` | Bug (or a gated parameter sent without its capability) |
| 429 | `rate_limited` | Wait for `Retry-After` |
| 500 | `internal_error` | Server fault: show a generic error with the `instance`; keep tokens |
| 501 | `capability_unsupported` | Feature not built into this server |
| 503 | `dependency_unavailable` | Retry after `Retry-After` (bounded backoff when it is absent); keep tokens |

Problem codes are additive: handle a code the client does not know by its HTTP status.

### 2.3 Capability documents

Optional features are discovered through typed capability documents, never by version sniffing
(`server_version` and `contract_digest` are diagnostics only). Every document has an opaque
`revision`, a `state` (`available` | `disabled` | `not_configured` | `unsupported`; treat unknown
values as unavailable) and, when account/profile-scoped, an effective `allowed`. Refetch them after
sign-in, profile changes, app resume, and before feature-specific UI.

Documents the MVP reads: `GET /api/v2/playback/capabilities`, `GET /api/v2/home/capabilities`,
`GET /api/v2/user/libraries/capabilities`, `GET /api/v2/catalog/search/capabilities`,
`GET /api/v2/images/capabilities`, `GET /api/v2/progress/capabilities`,
`GET /api/v2/capabilities/personal-lists`, `GET /api/v2/auth/device/capability`.

## 3. Adding a server

### 3.1 Endpoints

| Operation | Auth | What matters |
|---|---|---|
| `GET /api/v2/system/info` (`getSystemInfo`) | public | `api_major` (2), `server_version` and `contract_digest` (diagnostics only), `links { openapi, capabilities, identity }` |
| `GET /api/v2/system/identity` (`getServerIdentity`) | public | `server_id`: UUID, stable per deployment across restarts and URL changes. Self-asserted; authorizes nothing |
| `GET /api/v2/system/setup` (`getSetupStatus`) | public | `needs_setup`, `wizard_completed` |
| `GET /api/v2/theme/branding` | public | `server_name` (display name), `accent_color`, `wordmark_url` (the sidebar's picture), `mark_url` (the collapsed sidebar's square picture); only pictures on the server itself are used |
| `GET /api/v2/auth/providers` (`listAuthProviders`) | public | `password_login` (bool; absent on older servers, read as true), `items[]` (`id`, `display_name`, `mode`, `default`, `installation_id`, `native_start_path`) |
| `GET /api/v2/auth/oauth/capabilities` (`getOAuthHandshakeCapabilities`) | public | `state`, `native` (the apps' browser sign-in is served) |
| `GET /api/v2/system/connections` (`getServerConnections`) | bearer, account only | `endpoints[]`, optional `local_route { spki_sha256, url? }` |

v2 has no health operation. The retained liveness probe is `GET /api/v1/health`
(`{ "status": "ok", ... }`). There is no root `/health` route on the server
(`silo-server/internal/api/router.go:3155-3157`): `GET /health` falls through to the web UI and
answers `200 text/html`, so it is not a liveness signal. Android's `HealthApi` still calls root
`/health`; do not copy it. A v2 client can simply use `system/info` for reachability.

### 3.2 Adding-a-server flow (as Android does it)

1. Build candidate URLs from the user input: a bare host is tried as `https://host`, then
   `http://host`, then `http://host:8090`; `host:port` without a scheme is tried as
   `https://host:port`, then `http://host:port`; an explicit scheme is tried only with that scheme
   (and the given port, if any), with no `:8090` fallback. Normalize
   (trim, drop trailing `/`, lower-case scheme and host, keep port and path).
2. `GET /api/v2/system/info` without credentials (3 s timeout):
   - `200` with `api_major == 2` → v2 server.
   - `404` whose body is exactly Go's plain `404 page not found`, optionally followed by a single
     `\n` (Go's `http.NotFound` writes `404 page not found\n`; any other text does not count, and
     `Content-Type` is ignored) → **v1-only server**: show "this server must be updated" and stop.
     (An updated client never falls back to v1.)
   - Anything else (timeout, TLS error, HTML page, other status) → no verdict. Android still calls
     `GET /api/v2/system/setup` on the same candidate: a successful v2 answer there accepts the
     candidate, and only a failed setup call moves on to the next candidate.
3. `GET /api/v2/system/setup`: if `needs_setup`, tell the user to finish setup in the web UI (the
   setup wizard is out of MVP scope).
4. Save the server (URL, display name from `theme/branding`, `server_id` from `system/identity`) and
   go to sign-in.

Plain `http://` origins require explicit user consent before credentials are sent (Android
`silo-android/shared/.../network/CleartextOriginConsent.kt:16-25`).

### 3.3 Addresses and discovery

- The client keeps the address the user saved. A matching `server_id` is never a reason to switch
  addresses automatically. Two saved URLs of the same deployment are two entries, linked by
  `server_id`.
- LAN discovery: every API process advertises DNS-SD `_silo._tcp` in `local.` with TXT `v=1` and
  `id=<server_id>` (the instance name is `branding.server_name`, cut to 56 bytes; the port speaks plain HTTP);
  confirm a candidate with `GET http://<addr>:<port>/api/v2/system/identity` matching the TXT `id`
  (`silo-server/docs/architecture/server-discovery.md:10-45`). Rules the apps follow: the `id` is a hint, anyone can
  advertise anything; connect by the resolved address, IPv4 first, IPv6 in brackets, never link-local; group by `id`;
  ignore unknown TXT keys; label with `server_name` from `GET /api/v2/theme/branding`. Android
  (`LanServerDiscovery.kt`) and Apple (`ServerDiscovery.swift`, "Found nearby") browse while the setup screen shows,
  confirm each advert twice 3 s apart with 4 s probes, re-check every 30 s and drop a listed row after three failed
  checks; their probes follow no redirect, send nothing of the device and read at most 64 KB. Granary does the same
  (`LanServerDiscovery`, `LanServerProbe`) with Windows' DNS-SD (`DeviceWatcher` over association-endpoint services,
  protocol `{4526e8c1-8aac-4153-9b16-55e86ada0e54}`); a picked server goes through Add server's checks and must still
  answer the advertised `id`. That proves nothing (the id is public, the name the answerer's), so Granary goes further
  than the apps: it probes only private addresses (RFC 1918 IPv4, fc00::/7 IPv6), follows at most 32 adverts (Windows
  64), checks an advert that keeps changing at most every 5 s, lists servers in the order they were found (a later flood
  cannot push one off the four rows), does not offer a found server that matches a saved one by id or address, and
  marks every found row "Not encrypted"; sign-in then asks before a password goes over plain HTTP (the apps ask at
  setup: "Connect without encryption?"). Labels lose control, format (bidi, zero-width) and separator characters and
  are NFKC-normalized. The overlay part of server-discovery.md (probing `http://silo`) is not built.
- "Local route" (optional, post-MVP): an HTTPS LAN shortcut to the same server, pinned by
  `local_route.spki_sha256` from `system/connections`
  (`silo-server/docs/architecture/server-identity.md:95-161`). It needs certificate pinning, also
  for media requests (see [9.7](#97-lan-local-route)).

## 4. Sign-in

Sign-in calls are **public** (no bearer, no profile headers) but carry the device headers from
[6.4](#64-client-identification-headers), because the server records them on the new login session.
Login, device start, device poll and verify-pin are **non-retryable**: never replay them
automatically after an uncertain outcome.

### 4.1 Password sign-in

`POST /api/v2/auth/login` (`login`)

Request: `{ "username": string (1..254), "password": string (1..1024) }`. Omit `provider`: without
it the server routes by account (local password, otherwise the LDAP plugin).

`200` returns `TokenPair`:

```json
{
  "access_token": "...",
  "refresh_token": "...",
  "expires_in": 28800,
  "user": {
    "id": "1", "username": "alex", "email": "", "role": "user",
    "permissions": [], "download_allowed": true, "password_change_required": false
  }
}
```

| Status / code | Meaning | Client action |
|---|---|---|
| `401 invalid_token` | Wrong username or password (there is no dedicated code) | "Wrong username or password" |
| `403 permission_denied` | Account disabled | Show message |
| `403 local_login_disabled` | Local password sign-in turned off | Hide the form; name the providers ([4.3](#43-provider-sign-in-in-the-browser)), else offer device sign-in |
| `403 not_permitted` / `password_expired` / `account_required`, `409 email_in_use` / `identity_linked_elsewhere`, `503 provider_unavailable` | Directory (LDAP) outcomes | Show message |
| `429 rate_limited` + `Retry-After` | 10 failed attempts in 15 min lock the name for 15 min; per-IP bucket 20/min | Show remaining time |
| `503 dependency_unavailable` (`Retry-After: 1`) | Server busy hashing passwords | Retry after the delay |
| `422 validation_failed` | Empty field or explicit `null` | Bug |

Temporary password: when `user.password_change_required` is true, the session may only call
`GET /api/v2/account/me`, `GET /api/v2/account/password/capability` (length limits for the new
password), `POST /api/v2/account/password` (`{ current_password, new_password }` → `204`) and
`POST /api/v2/auth/logout`; everything else is `403 password_change_required`. After the
change, refresh the tokens to drop the restriction. Change-password errors
(`silo-server/internal/apiv2/account.go`, `internal/api/handlers/auth_password.go`): `422` at
`body.current_password` (wrong current password; not a `401`, so the auth handler never replays it),
`422` at `body.new_password` (too short, too long, or the temporary password again), `403
permission_denied`, `409 conflict` (password sign-in disabled), `429` and `503`. (Android ignores this flag; the Windows client
should show a change-password screen.)

If `GET /api/v2/auth/providers` reports `password_login: false`, no listed provider takes a password: the form is
hidden. The provider buttons ([4.3](#43-provider-sign-in-in-the-browser)) remain, and device sign-in, which works for
any account because the approving device can sign in any way.

### 4.2 Device / QR sign-in

Source: `silo-server/internal/apiv2/device_login.go`, `silo-server/internal/auth/device_login.go`,
`silo-server/docs/architecture/device-login.md`.

1. `GET /api/v2/auth/device/capability` (public) → `{ state, cancel, opened_signal, protocol_versions: [2], revision, ... }`.
   Offer the flow only when `state == "available"`.
2. `POST /api/v2/auth/device/start` (public) → `201`. Body (all optional):
   `{ "device_name": "<PC name>" (≤128), "device_platform": "windows" (≤64) }`. Response:
   - `device_code`: secret, never displayed.
   - `user_code`: 8 digits as `4821-7730`; display as `4821 7730`.
   - `verification_uri` (`<base>/activate`) and `verification_uri_complete`
     (`<base>/activate?code=48217730`), which is the **QR payload**.
   - `expires_in` (900 s), `expires_at`, `interval` (3 s in code).
   - `match_code` (legacy words): do not display.
3. `POST /api/v2/auth/device/poll` (public) with `{ "device_code" }`. Every state answers `200`:
   `{ status, poll_after, opened, expires_at?, tokens?, profile_id, profile_token, ... }`, where
   `status` ∈ `pending`, `approved`, `denied`, `consumed`, `canceled`, `expired`.
   - `approved` carries `tokens` (a `TokenPair`) exactly once. The collecting poll consumes the
     request; if that response is lost, the next poll says `consumed` and the user must start over.
   - `opened: true` means someone opened the code on another device ("continue on your phone").
   - Poll every `poll_after` seconds. There are no OAuth-style `slow_down` errors; throttling is
     `429` (bucket 120/min). Unknown code → `404`.
4. `POST /api/v2/auth/device/cancel` with `{ "device_code" }` when the user leaves the screen
   (idempotent).

The approver opens `verification_uri_complete` in a browser (web `/activate` page) or types the code
in a signed-in Silo app, which calls `GET /api/v2/auth/device?code=` and then
`POST /api/v2/auth/device/approve` or `/deny`.

Android TV behaviour to mirror (`silo-android/shared/.../repository/DeviceSignInMachine.kt`,
`DeviceLoginRepository.kt`): poll immediately, then every `poll_after`; back off on network errors,
`5xx` and `429` (doubling, max 30 s); keep a local deadline from `expires_in` (moved by `expires_at`
on pending, corrected for clock skew); on `expired`, `consumed`, `canceled` or `404`, replace the code
in place; QR encodes `verification_uri_complete` (error correction M); show `<host>/activate` and the
spaced code.

### 4.3 Provider sign-in in the browser

Source: `silo-server/docs/auth-api.md` ("External sign-in", "OAuth sign-in flows"),
`silo-server/docs/architecture/external-sign-in.md` ("Native apps"); the apps' `ExternalSignIn.swift` (Apple) and
`NativeSignIn.kt`, `NativeSignInCoordinator.kt` (Android). Granary: `src/Granary.Core/Auth/External`.

What the screen offers: `listAuthProviders` and `getOAuthHandshakeCapabilities`, read together. An `oauth` provider gets a
button ("Sign in with {name}", the default one first) when the handshake document says `state: available` and
`native: true` and the provider has a `native_start_path` that ends in `/api/v2/auth/oauth/<id>/native/start`, the id of
unreserved characters and not a dot segment (a scheme, a host, `//`, `\` or a fragment refuse it). A 404 on either document is a server that predates it: password only. Other
modes (`network`) are not offered yet.

1. Confirm the saved server: `GET /api/v2/system/identity` on the saved address. A saved `server_id` it no longer
   answers, or no id at all, starts nothing.
2. Make a random `app_state` and a PKCE verifier (32 random bytes, unpadded base64url each); both stay in memory.
3. The start: the API path of `native_start_path` (anything before it is dropped) under the saved base, keeping its
   path prefix, with the server's query members and then `code_challenge` (S256), `code_challenge_method=S256` and
   `app_state`. Its origin must be the saved base's. It opens in the default browser.
4. The server redirects to `org.siloserver.silo:/auth/callback` with `code`, `state`, `server`, `iss`, or `error`. Windows
   starts Granary with it; that start hands it to the waiting Granary (docs/architecture.md, "Signing in with a provider")
   and ends.
5. A redirect counts only with this flow's `state` (fixed-time compare); any other leaves the flow waiting. Once it fits:
   `iss` must be the saved base's origin, written as a browser sends `Host` (lower case, punycode, IPv6 in RFC 5952 form
   and brackets, default port left out), and `server` the confirmed id; otherwise the code is dropped ("This sign-in came
   back from a different server. Nothing was signed in."). Only then are `error` or `code` read; `link=1` is no sign-in.
6. `POST /api/v2/auth/oauth/complete` (`completeOAuthLogin`) on the saved address only, public, non-retryable:
   `{ "code", "code_verifier" }` → the `TokenPair` (plus `next`, ignored). The session is stored as a password sign-in's.
7. The flow waits 10 minutes at most, as the server's. The saved server never changes because of a sign-in.

| Answer | Text |
|---|---|
| `error=` `not_permitted`, `account_required`, `email_in_use`, `identity_linked_elsewhere`, `account_disabled`, `provider_unavailable`, `already_linked`, else | the web's `web.auth.oauthFailure.*` |
| `error=state_invalid` / `session_expired`, the 10 minutes passed | the apps' (`granary.signIn.provider.stateInvalid` / `.sessionExpired`) |
| complete `400 invalid_grant` | as `state_invalid` |
| complete `401 invalid_token` / `session_expired` | as `session_expired` |
| complete `403 permission_denied` | account disabled |
| complete `429`, `503 dependency_unavailable` | as a password sign-in's |

Not done yet: `prompt=select_account` after an explicit sign-out (`select_account` in the handshake document), linking an
identity from Settings, and network identity sign-in (`signInWithNetworkIdentity`).

### 4.3a Not in the MVP

Network-identity sign-in, signup, invitations, password reset and first-run setup exist in v2 but are out of scope.

### 4.4 Signed-in sessions and devices

Settings → Devices (`DevicesApi`) shows two lists, as the web shows them on two pages: the account's live
sign-ins (the web's Signed-in sessions) and the profile's devices (its Your Devices).

| Call | Auth | What it does |
|---|---|---|
| `GET /api/v2/auth/sessions/capabilities` | account | `available`: the server lists and signs out sign-ins at all. |
| `GET /api/v2/auth/sessions?limit=50&cursor=` | account | One page of the account's live sign-ins, newest first: `id`, `device_name` (`X-Silo-Device-Name` at sign-in, else the User-Agent), `ip_address`, `created_at`, `expires_at`, `device_platform`, `last_seen_at` (at most once a minute; null until recorded), `current`. `current_session` is the caller's own, even on another page. |
| `DELETE /api/v2/auth/sessions/{id}` | account | Signs that sign-in out: it loses access on its next request (204; 404 when it is gone already). |
| `GET /api/v2/devices?scope=profile&limit=200&cursor=` | profile | The profile's devices: `device_id`, `device_name`, `custom_name`, `device_platform`, `last_seen_at`, `profile_id`, `profile_name`, `is_current_device` (by `X-Silo-Device-Id`), `changed_count`. Read page by page to the end. |
| `PATCH /api/v2/devices/{device_id}` | profile | `{"custom_name": "Living Room"}` names the device; `{"custom_name": null}` shows the reported name again. Returns the device. Offered only while `supports_device_rename` in `GET /api/v2/settings/contract/capabilities` is true. |
| `DELETE /api/v2/devices/{device_id}/settings` | profile | Removes the settings changed on the device; it stays listed (204). |
| `DELETE /api/v2/devices/{device_id}` | profile | Forgets the device: its settings go and it leaves the list until it is used again. Its sign-in stays (204). |

Rules Granary follows, as the web does:

- The sign-ins belong to the whole account, so only the household's primary profile, or an administrator
  without a profile, sees them (the web's `RequirePrimaryOrAdmin`).
- Granary's own sign-in is not signed out with `DELETE`: Sign out this device runs the ordinary sign-out
  (`POST /api/v2/auth/logout`, section 5), which also drops the saved credentials.
- A session's name follows the web's `lib/loginSessionDevice.ts`: a client that named itself keeps its
  name; a User-Agent reads as "Chrome on Windows".
- The device the request came from is not offered for Forget: the one marked `is_current_device`, or the one whose
  `device_id` is Granary's own (`X-Silo-Device-Id`).
- A `404` on Forget means the device is gone already, so it leaves the list. A `404` on Rename or Use profile
  settings reads the list again.
- Granary's own addition: every action goes to the server, and as the profile, that the lists were read for. When
  another server or profile is in use by then, it sends nothing and reads the lists again.
- The household view (`scope=household`) and the per-device settings editor are left out.

## 5. Tokens and refresh

### 5.1 Server behaviour

- Access and refresh tokens are HS256 JWTs; treat them as opaque. Defaults (admin-configurable):
  access **8 h**, refresh/login session **30 days**. Always use `expires_in` from the response.
- Every authenticated request re-checks the login session without caching, so revocation is
  immediate (`silo-server/internal/api/middleware/auth.go:79-202`).
- `POST /api/v2/auth/refresh` (`refreshSession`, public): body `{ "refresh_token" }` →
  `200 { access_token, refresh_token, expires_in }` (no `user`). The session's expiry slides to
  now + 30 days.
- **Rotation without reuse detection**: every refresh issues a new refresh token, but older refresh
  and access tokens stay valid until their own `exp` (no token hash is stored:
  `silo-server/internal/models/session.go:16-52`). Concurrent refreshes therefore all succeed.
  Always store the newest pair. This is inferred from code and may change before 1.0, so the client
  must still behave as if rotation were strict (single-flight).

| Refresh answer | Meaning | Client action |
|---|---|---|
| `200` | New pair | Store both tokens atomically |
| `401 session_expired` | Session revoked, expired, account disabled or deleted | Sign out (keep the server entry) |
| `401 invalid_token` | Refresh token invalid, expired or wrong type | Sign out |
| `400 malformed_request` | Body is not parseable JSON (client bug) | Sign out (both reference clients treat `400` as terminal) |
| `422 validation_failed` | `refresh_token` blank, missing or over 4096 chars, or an unknown member | Keep tokens and log a bug; never send a blank token (neither reference client signs out) |
| `503 dependency_unavailable` (`Retry-After: 5`) | Database unreachable | Keep tokens, retry later |
| `503 provider_unavailable` | External sign-in re-check failed | Keep tokens, retry later |

`POST /api/v2/auth/logout` (bearer, no body) → `204`; revokes the session together with its
access, refresh and profile tokens. Clear local credentials even if the call fails.

### 5.2 Client rules (from Android and Apple)

Android's Ktor `SiloAuthPlugin` (`silo-android/shared/src/commonMain/kotlin/org/siloserver/silo/network/AuthInterceptorImpl.kt`):

1. **Proactive refresh**: before sending, refresh when the access token expires within 60 s (margin
   capped at half the lifetime); expiry = save time + `expires_in` (lines 654-753,
   `ProactiveRefreshPolicy.kt:28-38`).
2. **Refresh on 401** for every same-origin request except `/auth/login` and `/auth/refresh`
   (lines 755-840). Replaying is safe: a `401` comes from the auth middleware before the handler
   runs, so the original request had no effect.
3. **Single-flight**: one refresh mutex per HTTP client (Android shares one client, and so one
   mutex, across all servers and checks the server id and origin inside the lock; a per-server
   mutex is equally correct). Inside the lock, compare the `Authorization` value the
   failed request sent with the stored token; if it already changed, retry with the new token
   without a network call. Otherwise refresh, store, and retry the original request **once**
   (lines 148-249). Abandon the refresh if the user switched server or signed out while waiting.
4. Refresh `400`/`401`/`403` → clear that server's tokens and profile, keep the server entry, go to
   sign-in. Any other failure keeps the credentials.
5. Media requests use the same rules with their own mutex (see [9.4](#94-token-lifetime-during-long-playback)).

Improvements the Windows client adopts:

- From Apple (`silo-apple/iosApp/iosApp/Networking/HTTPClient.swift:150-170,2453-2510`): on a
  refresh `503` (`provider_unavailable` or `dependency_unavailable`), fail the waiting requests
  with that `503` instead of the original `401`. Windows additionally forwards `Retry-After`.
- From the server's own 401 mapping, which neither reference client implements
  (`silo-server/internal/apiv2/gates.go:311-327`): branch on the 401 problem code
  (`token_refresh_required` → refresh and retry once, never sign out; `session_expired` → the
  refresh will fail, sign out).

### 5.3 Storage on Windows

Store per server: access token, refresh token, absolute access expiry, token lifetime, selected
profile id and profile token. Decided: use a DPAPI-protected file (`ProtectedData`, `CurrentUser` scope) in
local, non-roaming app data with one record per server. The Credential Locker (`PasswordVault`)
roams credentials with the Microsoft account and is capped per app, which does not suit
installation-bound session tokens. Never log tokens, `Authorization` headers, profile tokens or
`device_code`.

## 6. Profiles, profile headers, and client identification

An **account** is a login (`users` row); a **profile** is a household member on an account. Several
profiles share one account; `is_primary` marks the household parent, which is not the admin role.

### 6.1 Listing profiles

`GET /api/v2/profiles` (`listProfiles`): bearer required, profile headers optional (the picker runs
before a profile is chosen). Envelope `{ items[], avatar_upload_enabled, ... }`. Item fields the
picker needs: `id` (string), `name`, `is_primary`, `has_pin`, `is_child`, `avatar`,
`avatar_source` (`none` | `preset` | `upload`), `avatar_url?`. A `preset` is one of the server's farm pictures
(`/profile-avatars/farm-<id>.png`, a 256 px PNG on its origin). A server from before them answers an SVG (`image/svg+xml`), the
only picture Granary draws as SVG: its own drawing (`/profile-avatars/<id>.svg`, on its origin). Its generated presets
(`dicebear:<style>:<seed>`) point at a third-party service; Granary fetches a preset from the server's origin only, so such a
profile shows its initials, as it does in Silo's apps. Artwork requests carry no credentials. Further fields carry preferences
(`language`, `subtitle_language`, `subtitle_mode`, `quality_preference`, `max_playback_quality`,
`auto_skip_intro`, …) and restrictions (`max_content_rating`, `allowed_library_ids[]`, …).

### 6.2 Selecting the acting profile

- Send `X-Profile-Id: <id>` on every request, plus `X-Profile-Token: <token>` when that profile
  `has_pin`.
- Unknown or foreign id → `404 not_found`; PIN profile without a valid token → `403
  profile_verification_required`; a token sent for a profile without a PIN is ignored.
- 279 operations require `X-Profile-Id` (catalog, home, playback start, progress, …): a missing
  header is `422 validation_failed` at `header.x-profile-id`. 28 "household-gated" operations
  (`getWatchState`, trickplay, markers, subtitles, downloads) require it once any profile on the
  account has a PIN or restrictions. Account-only operations (`/account/me`, logout,
  `/system/connections`, device approve) take no profile header.
- Simplest correct rule: once a profile is selected, send the pair on **every** same-origin
  authenticated request (Android does this, media included), except `verify-pin`.

Sources: `silo-server/internal/api/middleware/viewer_access.go:36-107`,
`silo-server/internal/api/middleware/profile.go:15-40`,
`silo-server/docs/architecture/api-contract.md:836-883`.

### 6.3 PIN verification

`POST /api/v2/profiles/{id}/verify-pin` with `{ "pin": "1234" }` (1..72 bytes). Send it **without**
profile headers.

- `200 { "valid": true, "profile_token": "...", "expires_at": null }`; a wrong PIN is
  `200 { "valid": false }`.
- Profile without a PIN or unknown → `404`. 5 failures per profile per 5 min lock it for 5 min →
  `429 rate_limited` with `Retry-After`. Busy → `503` with `Retry-After: 1`. Non-retryable.
- The profile token has **no time expiry**. It is bound to the login session and the profile's PIN
  revision: it survives access-token refresh and app restarts, and dies on logout, session
  revocation, a PIN change or removal, or profile deletion
  (`silo-server/docs/architecture/profile-verification-tokens.md:11-50`). Store it with the
  session.
- When a request that carried `X-Profile-Id` gets `403 profile_verification_required`, clear the
  selected profile (not the account session) and return to the profile picker (Android:
  `silo-android/shared/.../repository/ProfileVerificationRecovery.kt:62-141`).
- A profile id and its token belong to one server's account: Granary applies a pick only to the server whose list it
  came from, and drops it when another server became active meanwhile.

### 6.4 Client identification headers

There is no device registration. At sign-in (including the device-code poll), the server records
`X-Silo-Device-Id`, `-Name` and `-Platform` on the login session, which the user's session list
shows. Playback start stores the `X-Silo-Client*` identity on each playback session (admin Activity
page, playback logs). The device id also keys per-device settings and the playback device registry,
and `X-Silo-Client-Family` selects a settings layer:

| Header | Windows value | Rules |
|---|---|---|
| `X-Silo-Device-Id` | Random UUID created once per installation, persisted | ≤128 chars `[A-Za-z0-9._:-]`; sent once (a repeated or invalid header is `422`) |
| `X-Silo-Device-Name` | Computer name | ≤120 chars |
| `X-Silo-Device-Platform` | `windows` | ≤40 chars |
| `X-Silo-Client` | App working title | Labels sessions; clamped, never rejected |
| `X-Silo-Client-Version` | App version | |
| `X-Silo-Client-Build` | Build number, if any | |
| `X-Silo-Client-Channel` | `release` / `dev` | |
| `X-Silo-Client-Family` | `desktop` | Selects the `profile_client` settings layer (`tv`, `mobile`, `tablet`, `desktop`, `web`) |

Send them on every request to the server origin, including the public sign-in and device-poll
calls; never to other origins (artwork CDNs, S3). Sources:
`silo-server/internal/auth/client_device.go:14-55`, `silo-server/internal/apiv2/device_header.go:24-57`,
`silo-server/docs/settings-api.md:724-781`.

The same requests carry `Accept-Language` with one tag, the language on screen (`AppText.Language`: `en`, `es`, `de`, `fr`,
`pt-BR`, `ja` or `zh-Hans`), as Silo's Android and Apple apps send it. It is a hint for text the server writes for that
request: no answer depends on it yet, so the server sends no `Vary: Accept-Language`, and its plugin route proxy
forwards it to plugins. Text the server writes for a profile rather than a request follows the profile's
`ui.app_language` instead (`silo-server/docs/architecture/i18n.md`, "`Accept-Language`").

### 6.5 Multiple servers

Android stores one registry entry per saved URL (`id`, `url`, display name, last profile id,
last used, contract verdict `UNKNOWN`/`V2`/`UPDATE_REQUIRED`, verified `server_id`) and a separate
credential slot per entry. Switching servers swaps the active slot and re-probes `system/info`.
Signing out keeps the entry but drops its tokens and profile; removing a server wipes its slot
(`silo-android/shared/src/androidMain/kotlin/org/siloserver/silo/network/AndroidServerRegistry.kt`,
`EncryptedTokenManagerImpl.kt`). A refresh in flight when the server changes is discarded.

### 6.5.1 Branding

`GET /api/v2/theme/branding` (public, no sign-in) → `{ "server_name", "login_subtitle", "accent_color"?,
"wordmark_url"?, "mark_url"?, "favicon_url"?, "login_bg_url"?, "storage_available" }`. The web paints `accent_color`
over its theme (`web/src/lib/accentColor.ts`): only `#rgb` or `#rrggbb` counts (the admin's setting is free text,
`branding.accent_color`); it recolours the primary actions, the focus ring and the selection, and labels on it turn
white when white contrasts more than the dark label `#141417`. Granary reads it for the active server
(`ServerAccent`) and paints it as the web does (`AccentPalette`, `AccentPainter`). The sign-in screen reads it too, for
the server it signs in to (`SignInViewModel`): `mark_url` beside the server's name, `login_subtitle` under it (the
server's English default `Sign in with an existing account.` shows the translated default, as the web does), and
`login_bg_url` behind the screen. Pictures count only on the server itself (`ServerAssets`).

- **Without an accent** (none set, anything but hex, a server never read, no server at all as on the sign-in pages)
  Granary uses what the web uses then: Cinema Dark's own primary `#e8e8ec` with the dark label `#141417`
  (`web/src/app.css`, `[data-theme="midnight-cinema"]`). A server that sets `#ef4444` gets exactly that red. Only what
  the web paints with `primary`, `ring` and `sidebar-primary` follows the accent; what it paints with `destructive`
  (`#ef4444`: errors, delete and end actions) stays red in Granary too (`SiloDestructiveBrush`). Hover is the accent at
  90 % over the page, as the web's `hover:bg-primary/90`, press at 80 %.
- **Remembered per server.** As Android and Apple keep each server's last branding (`ServerBrandingCache`), Granary keeps
  what the server last answered with its entry in `servers.json`: `"branding": { "accent": "#rrggbb" or "none",
  "wordmark": <its address on the server>?, "mark": <its address on the server>? }`. When the server becomes active, that is painted at once, before the read
  answers, and it stays while the read fails. A read that answers differently replaces it. Only a server never read, or
  one without an accent, shows the light default. A file from before has no `branding`; its servers are read as never
  read.
  When an address answers as another server when it is added again, its branding goes and it is read again at once; an
  answer of the server before is not saved for it.
- **A failed read** (no network yet after a wake or a VPN, a slow server) is tried again after 5 s, 15 s and a minute,
  then every 5 minutes; at once when the session signs in or becomes ready; and 2 s after the network changes
  (`ILocalNetwork`), which starts the waits over. An answer ends the retries, also one without an accent, and so does
  another server becoming active, which starts afresh. A streak of failures is logged once, with the status or the kind
  of failure only.
- **The wordmark and the mark** are shown only from the server itself, the remembered ones too: anywhere else is not
  the server's. A file from before the mark was kept has none; it comes with the next read.

### 6.6 Settings the client reads

Profile and device settings live on the server (manifest
`silo-server/contracts/settings/v1/manifest.json`, revision 24).

- Read: `GET /api/v2/settings/values/effective?keys=a&keys=b` with `X-Profile-Id` and
  `X-Silo-Device-Id` (needed for keys that allow `profile_device`; see [11.2](#112-intro-skip-mode)) →
  `{ items: [{ key, value, source, scope?, ... }], revision }`. A key the server's contract does not
  know fails the **whole batch** with `422`
  (`silo-server/internal/apiv2/settings.go:1027-1048`), so check keys against
  `GET /api/v2/settings/contract` first on older servers.
- Write: `PUT /api/v2/settings/values/{key}?scope=profile|profile_client|profile_device` with `{ "value": ... }`.
  `profile_client` is the profile in one client family's apps, the one `X-Silo-Client-Family` names ([6.4](#64-client-identification-headers));
  it sits between the device's value and the profile's.
- The preference columns in `GET /api/v2/profiles` (`subtitle_mode`, `quality_preference`, …) go
  stale after settings writes; use them only as a fallback for old servers.

| Key | Scopes | Default | Used for |
|---|---|---|---|
| `playback.preferred_quality` | profile, profile_device | `auto` | start/replan `quality_preference` (lower-case) |
| `playback.max_bitrate_kbps` | profile, profile_device | `null` (no cap) | start `bandwidth_cap_kbps` (omit when null) |
| `playback.audio_language`, `playback.subtitle_language`, `playback.subtitle_mode`, `playback.show_forced_subtitles` | profile, profile_device, profile_library, profile_series | –, –, `auto`, `true` | normally read through watch-detail `effective_*` ([8.8.1](#881-initial-track-selection-before-start)) |
| `playback.subtitle_appearance` | profile, profile_device | style object | text subtitle styling in mpv |
| `playback.subtitle_brightness` | profile, profile_device (the device's value replaces the profile's as a whole) | `{ "sdr": 100, "hdr": 100, "dolbyVision": 100 }` (settings revision 32; each a whole number from 10 to 100, a missing one 100) | how bright subtitles draw for the dynamic range that goes out (docs/architecture.md, "HDR output"); read in a batch of its own at each start, and a server from before it (it refuses the key, or answers without it) dims nothing and shows no brightness; the player's panel reads the value again before a save, puts the changed ranges over it and saves the whole object to the scope it came from, as the web's `useSubtitleBrightnessSetting`; its panel asks for it with the look at every opening |
| `playback.intro_skip_mode` | profile, profile_device | `ask` | [11.2](#112-intro-skip-mode) |
| `playback.show_marker_confidence`, `playback.show_marker_source` | profile, profile_device (resolved device, profile, default) | `false`, `false` | the line above the skip pill: the marker's confidence and where it came from ([11.1](#111-where-markers-come-from)); since revision 24, so read at each start in a batch of their own, and a server that refuses them (`422`) leaves the line off and keeps the other marker settings; Settings → Playback shows their switches only where the server knows them |
| `playback.auto_play_next`, `playback.next_up_prompt_seconds` | profile, profile_device | `true`, `30` | [10.7](#107-next-episode) |
| `playback.next_up_enabled` | profile, profile_device | `true` | off, an episode plays to its end without the next one being offered ([10.7](#107-next-episode)); since revision 33, so read at each start in a batch of its own, and a server that refuses it (`422`) offers the next episode; Settings → Playback has Off only where the server knows it |
| `playback.auto_play_next_preview` | profile, profile_device | `false` | on, the next episode is offered as the end credits start ([10.7](#107-next-episode)); since revision 1, read at each start in a batch of its own all the same, so a server that refuses it (`422`) costs no other setting; Settings → Playback has "When credits start" only where the server knows it |
| `player.video_skip_back_seconds`, `player.video_skip_forward_seconds` | profile | `10`, `30` | skip buttons, arrow keys, media keys ([13.5](#135-system-media-controls-and-input)) |
| `player.subtitle_sync_ms`, `player.playback_speed` | profile(_device) | – | player offsets and speed |
| `player.audio_sync_ms` | profile_device only | `0` (−5000 to 5000 ms) | this device's audio delay, positive for later sound (mpv's `audio-delay`, as Android's `DelayAudioProcessor` pads the start with silence); read at each start in a batch of its own, so a server that refuses the key (`422`) keeps the other playback settings and has no audio delay (no Sound in Settings, no row in the player); edited under Settings → Playback → Sound and in the player's settings menu, saved once it settles, bound to the profile it was made for |
| `player.sleep_timer_default_minutes` | profile_device only (a `profile` write is refused) | `30` (0 to 240; 0 none) | the duration the sleep timer's menu opens on; read in a batch of its own, a started duration saved back |
| `player.resume_rewind_seconds`, `player.passout_threshold` | **client_local** (never on the server) | `7`, `3` | resume rewind ([10.5](#105-resume); 0 to 30 s, Granary's default 0), auto-advance streak limit |
| `tv.timezone` | profile | `UTC` | The zone Live TV shows its times in; the default is nobody's choice (7.21) |
| `tv.last_channel` | profile_device | – | The channel watched last on this PC (7.21) |
| `tv.on_screen_logos` | profile, profile_device | `true` | The player draws channels' logos over the picture; none until the server has said so (7.21); edited under Settings → Playback → Live, where the server knows it |
| `tv.live_buffer_seconds` | profile, profile_device | the administrator's | Seconds a live channel starts further behind live than the server's own distance, 0 for Automatic; the server applies it as the channel is opened. Edited under Settings → Playback → Live, where `supported_modes` has `live` and `live_buffer_default_seconds` says what the server's default is |
| `ui.next_up_mode`, `ui.disabled_library_ids`, `ui.library_order` | profile | `combined`, –, – | Home row behaviour, hidden libraries, library order |
| `ui.card_overlays`, `ui.card_overlays_enabled` | profile | server defaults, `true` | card badges ([6.6.1](#661-card-badges)) |
| `ui.card_unstarted_episode_counts` | profile | `false` | the poster of a series or season not started counts its episodes ([6.6.1](#661-card-badges)); since revision 34, so read in a request of its own, and a server that refuses it (`422`) shows no count and no switch |
| `ui.custom_card_overlays` | profile | `null` | the profile's changes to badges administrators made; revision 38 ([6.6.1](#661-card-badges)) |
| `ui.card_presentation` | profile, profile_client, profile_device | `{ "poster_size": "standard", "caption": "title_metadata" }` | poster size and caption ([6.6.2](#662-poster-size-and-caption)) |
| `catalog.hide_unwatched_episode_images`, `catalog.hide_unwatched_episode_overviews` | profile | `false`, `false` | episode spoilers ([6.6.3](#663-episode-spoilers)) |
| `catalog.show_advisory_age` | profile | `false` | a title's suggested age on its page ([6.6.4](#664-title-pages)) |
| `ui.title_art` | profile, profile_device (the profile's wins) | `true`, or the administrator's | a title's page names it with its logo ([6.6.4](#664-title-pages)) |
| `ui.theme_music_enabled`, `ui.theme_music_loop` | profile, profile_device | `false`, `false` | title pages' theme music ([6.6.4](#664-title-pages), [7.19](#719-theme-music)) |
| `ui.app_language` | profile, profile_device (resolved device, profile, default) | `null` (follow the device) | the language Granary starts in ([6.6.5](#665-app-language)) |
| `ui.date_format`, `ui.time_format` | profile | `auto`, `auto` | how dates and times are written ([6.6.6](#666-date-and-time-formats)) |

#### 6.6.1 Card badges

The web's card overlays (`web/src/lib/overlays`, `hooks/useOverlayPrefs.ts`), which Granary reads and edits the same
way, so a profile's badges look alike in both.

- `ui.card_overlays` is the document `{ "version": 2, "preset": "classic|minimal|vibrant|pill|square|plate|band",
  "style"?: { size?, shape?, fontWeight?, uppercase?, borderWidth?, shadow?, background?, textColor?, borderColor? },
  "order": [ids], "items": { id: { enabled, position: "top-left|left-edge|right-edge|bottom-left|bottom-right",
  accentColor?, showIcon?, image?, valueImages? } } }`.
  Older values are a JSON string of it, or version 1: a flat map of id to `{ enabled, position }`. Read every form;
  write the object. A save replaces the whole document, so keep everything you do not draw, on every level: another
  client chose it. Granary writes back ids, places, a preset and members it does not know as they came
  (`CardOverlayPrefs.Kept`, `KeptItems`, `StoredPreset`, `OverlayItemConfig.StoredPosition`), a place until the viewer
  picks another and a preset until they pick a style.
- `style` is the profile's own on top of the preset: `size` 0.75–2, `shape` `pill|rounded|square`, `fontWeight`
  `regular|semibold|extrabold`, `borderWidth` 0–3, `background` and `borderColor` `#RRGGBBAA`, `textColor` `#RRGGBB`
  (`OverlayStyle`). A field of another form is left out when drawing and written back as it came.
- `image` is the reference of an uploaded image (64 hex digits and `.webp`) for the icon's place, `valueImages` up to 32 of
  them by the value they replace the whole badge for: the API's own (`2160p`, `DV HDR10`; joined by a space on a combined
  badge). Only an administrator uploads and deletes images, on Silo's web; a profile picks from them. A field set back to
  the style's own is left out, and an empty `style` or `valueImages` goes with its last member (`CardOverlayPrefs.WithStyle`,
  `OverlayItemConfig.WithImage`).
- A server below revision 25 refuses the edges, `plate`, `band`, `style` and images, so it is sent none of them, a side as the
  corner over it, as the web's `overlayPrefsForServer`, and the settings page offers none of them there. While the revision
  is unknown they go only to a server whose own stored document has one.
- Without a profile value, `GET /api/v2/settings/overlay-config` gives the server's: `{ defaults: JSON string | null,
  enabled, quick_actions_*, images?: [{ ref, name, url, width, height }] }`. The images are public and never change
  (`/api/v2/overlay-images/{ref}`); one no longer listed is not asked for. Reset deletes both keys, and `ui.custom_card_overlays` where the server has it
  (`DELETE /api/v2/settings/values/{key}?scope=profile`); a copy of the server's values would freeze the profile at them.
- Badges administrators make (the web's `lib/overlays/custom.ts`) come in the same answer: `custom_overlays: [{ id:
  "custom:<slug>", slug, name, description?, label?, source, label_mode: "static|rank", default_enabled, default_position,
  default_accent?, image?, value_images?, sort_order }]`. A card carries the ones it has in `custom_overlays [{ id, value?,
  rank? }]`. The badge says the card's `value`, else for `rank` "label #14", else `label`, else, with an image, its `name`;
  `value_images` go by the value, the rank as a number, or the label. A static badge with an image and no words is only the
  image. They stand after the built-in badges of their place, within its limit (`CustomOverlays`, `CustomBadge`).
- `ui.custom_card_overlays` (scope `profile`, default `null`) is what the profile changed of them: `{ "version": 1, "items":
  { "custom:<slug>": { enabled?, position?, accentColor?, image?, valueImages? } }, "order"?: [ids] }`. A missing member
  follows the server's badge; `null` takes its colour or image away, `{}` its images for values. A save sends the whole
  document without the badges deleted on the server (at most 64). It came with revision 38: read it in a request of its own
  and only while the capabilities say `supports_custom_overlays`, or an older server refuses the read (`422`). While it cannot
  be read, the server's badges show and the settings do not offer them.
- The server refuses the whole document over one id its settings manifest lacks. `GET
  /api/v2/settings/contract/capabilities` → `{ api_version: 1, manifest_revision }`: `advisory_age` came with revision
  13, `request_status` with 15, `resolution_hdr_audio` with 26, `availability` with 29. While the revision is unknown, send only ids the server stored before.
- A server whose effective-settings read refuses the keys (`422`) predates them: show its defaults, offer no editing.
- Since settings manifest revision 25 a poster's top right corner is the watch status's and no badge's (silo-server
  `docs/architecture/card-overlays.md`, the web's `CardWatchStatus`): a check on a watched title, the episodes left on a
  started series or season (`user_state.watched_count > 0` and `unplayed_count > 0`), and with
  `ui.card_unstarted_episode_counts` on every episode of one not started (`watched_count` 0, `unplayed_count > 0`);
  nothing otherwise. Every poster draws it whether or not badges are on, a wide card only the check. Granary draws it so;
  a badge a stored document places `top-right` moves to the right edge, as on the web.
- `availability` reads a card's `availability { have, total }`: a series' complete seasons of those that have aired, a
  season's episodes in the library of those it lists. The server sends it only while the profile's badges include it, so
  cards read before it was turned on show it once their page is read again.
- Rotten Tomatoes badges (`rating_rt`, `rating_rt_audience`) are offered only while `GET /api/v2/capabilities/ratings`
  lists their source (`rt_critic`, `rt_audience`); a server without the operation (`404`) shows none.

#### 6.6.2 Poster size and caption

The web's card presentation (`web/src/lib/uiCustomization.ts`, `pages/settings/InterfaceSettings.tsx`), manifest revision 5.
The web saves it for its browsers (`profile_client`, family `web`); Granary saves it for the desktop apps (family `desktop`,
shared with the other desktop clients), so a browser and Granary each keep their own.

- The value is `{ "poster_size": "compact|standard|large", "caption": "title_metadata|title|artwork" }`. Anything else,
  either field missing or unknown, reads as the default, as `parseCardPresentation` does.
- The effective item's `source` says where it comes from: `profile_client` is the desktop apps' own choice (Reset deletes it,
  `DELETE …?scope=profile_client`), `profile_device` this PC's value, which outranks it: editing is off until it is deleted
  ("Use synced desktop settings", `DELETE …?scope=profile_device`). `profile` or `default` apply when neither exists.
- A server whose effective read refuses the key (`422`) predates it: cards keep the default and nothing is editable.
- The sizes are the web's at its Tailwind breakpoints (`sm` 640, `md` 768, `lg` 1024, `xl` 1280 px), measured against
  Granary's window width as the web's against its viewport, sidebar included:

  | Size | Grid columns (base/sm/md/lg/xl) | Grid gap | Row card width (base/sm/lg) |
  |---|---|---|---|
  | compact | 3 / 5 / 6 / 8 / 10 | 12 | 120 / 140 / 160 |
  | standard | 3 / 4 / 5 / 7 / 8 | 12 | 140 / 160 / 185 |
  | large | 2 / 3 / 4 / 5 / 6 | 16 | 170 / 195 / 220 |

  Wide (16:9) row cards are 260 px, 315 from `sm`, at every size. `title` drops the details under the title (year, episode
  title and code, time left), `artwork` the whole caption.

#### 6.6.3 Episode spoilers

The web's Title Pages › Spoilers and the apps' spoiler switches (`web/src/lib/episodeSpoilers.ts`,
`hooks/useEpisodeSpoilerPrefs.ts`; Apple's `EpisodeSpoilerPreferences.swift`), manifest revision 17, catalog-api.md "Episode
spoiler protection". The server never changes catalog answers for them: the client hides.

- `catalog.hide_unwatched_episode_images` blurs the still of an episode the profile has not started,
  `catalog.hide_unwatched_episode_overviews` leaves out its description. Both are booleans at `profile` scope only
  (`PUT …?scope=profile`), default `false`; anything but `true` reads as off. They are read together, at start, with every
  server or profile, and when the settings page opens; until a profile's are read nothing is hidden, never the previous
  profile's choice. A change shows at once and saves in order; a refused one, or one made as the session ends, goes back to
  what was saved.
- A server whose effective read refuses the keys (`422`) predates them: nothing is hidden and the switches are not offered.
- Unwatched: `user_data` missing, or `played` false, `is_in_progress` not true and no positive `position_seconds`. Cards of
  Continue Watching and Next Up carry `user_state.played` and `position_seconds` instead.
- Only the episode's own still is blurred. `still_is_episode_still` on episode rows, `poster_is_episode_still` and
  `backdrop_is_episode_still` on cards and details say whether the picture is the episode's still (`true`) or other
  artwork, such as the series' standing in (`false`), for the picture actually shown; absent means unknown, an older server,
  and is treated as a still. `GET /api/v2/images/capabilities` reports `episode_still_provenance: true`.
- Titles stay; movies, series and seasons are never hidden.

#### 6.6.4 Title pages

The rest of the web's Title Pages (`web/src/pages/settings/TitlePagesSettings.tsx`). `TitlePageSettings` reads them in one
batch, at start, with every server or profile, and when the settings page opens; until a profile's are read every one is at
its default, never the previous profile's. A change shows at once and saves in order; a refused one goes back. A key the
server's contract does not know (`422`, then read one by one, `ProfileSettings`) offers no switch and stays at its default.
Every write and clear of a change goes out as the server and profile it was made for (`SettingsApi.SetValueAsProfileAsync`,
`ClearValueAsProfileAsync`, `SiloHttp.SendAsProfileAsync`), also the second of two: should the profile change between
them, the next one is refused unsent and the change counts as not saved, so it never writes or clears the next profile's
value.

- `catalog.show_advisory_age` (revision 10, `profile` only, default `false`): a movie's or series' page names its
  `advisory_age` beside the rating ([7.6](#76-item-detail-get-apiv2catalogitemsid)), as the web's `useShowAdvisoryAge` and
  `MetadataBadges`. It only shows the age; the profile's `max_advisory_age` limit is the server's.
- `ui.title_art` (revision 16, default `true`, `admin_default`): a title's page names it with its `logo_url` rather than its
  name in text. Its resolution order is `profile`, then `profile_device`, then the default: a profile value is "Apply to all
  devices" and wins on every device (the manifest's notes, the web's `useTitleArtSetting`). Anything but `false` reads as on;
  a server without the key, or a failed first read, shows logos. Until the profile's value is read, a page with a logo holds
  its title, neither logo nor text, for 1.5 s at most; then the logo shows until the answer comes. Writes:
  - Show title art: `PUT …?scope=profile_device`, or `…?scope=profile` while the source is `profile`.
  - Apply to all devices on: `PUT …?scope=profile` with the current value. Off: `PUT …?scope=profile_device` with the
    current value, then `DELETE …?scope=profile` (refused unsent once another profile acts), so this PC keeps its look and the
    others go back to their own or the default.
  - Use server default (shown while the source is not `default`): `DELETE …?scope=profile_device`, and `…?scope=profile`
    while that is the source, then read the effective value again; a `404` means there was nothing to clear.

  Only a title's page follows it, as on the web; Home's hero keeps the logo.
- `ui.theme_music_enabled` and `ui.theme_music_loop` (revision 11, `profile` and `profile_device`, this device's value first,
  default `false`; the manifest lists them for `web` only, which the server does not enforce, and the apps read them too):
  title pages play their theme music ([7.19](#719-theme-music)), and repeat it. Saved as the web's `useProfileDefaultWriter`
  writes them: `PUT …?scope=profile`, then `DELETE …?scope=profile_device` when the effective value came from this device.
  Only the acting profile's own read turns theme music on, never the previous profile's while the next one is read.

#### 6.6.5 App language

`ui.app_language` (revision 28; silo-server `docs/settings-api.md`, "App language", and `docs/architecture/i18n.md`): the
language of a client's menus, buttons and messages, a nullable open language tag (`"de"`, `"pt-BR"`); `null` follows the
device. A client applies a value only when it ships that language, matched as it matches the device's list, and otherwise
acts as if it were `null`.

- Read: the effective value, with `X-Silo-Device-Id`, so this PC's own row wins over the profile's. Granary reads it at
  sign-in, with every server or profile, and each time Settings → Accessibility shows, and keeps the last value read on this PC for its next
  start: its texts load once, as it starts. A server whose effective read refuses the key (`422`) predates it: the
  profile follows the device.
- Write (Settings → Accessibility → Language, as the web's `AccessibilitySettings.tsx` and the apps write it):
  `PUT …/ui.app_language?scope=profile` with the tag, or `null` for Match device, so the choice follows the person to
  every device; then, when the effective value came from this PC, `DELETE …?scope=profile_device` (a `404` means there was
  nothing to clear), so it applies here too. A `DELETE` that only lands on Try again is followed by a read of the
  effective value, as the profile's may have changed since. Both go out as the profile the choice was made for
  (`SettingsApi.SetValueAsProfileAsync`, `ClearValueAsProfileAsync`). A stored tag Granary does not offer is shown, not
  rewritten.

#### 6.6.6 Date and time formats

`ui.date_format` (`auto`, `DD/MM/YYYY`, `MM/DD/YYYY`, `YYYY-MM-DD`) and `ui.time_format` (`auto`, `12h`, `24h`): enums of
the profile alone (settings manifest, `scopes: ["profile"]`), default `auto`. A value Granary does not know reads as
`auto`, as the web parses it (`lib/datetime.ts`).

- Read: both effective values in one request, with the app language's reads: at sign-in, with every server or profile,
  and each time Settings → Accessibility shows. They apply at once and are kept on this PC for the next start. A read
  that fails keeps the formats in use; a server that knows neither key (each `422`) offers no choice.
- Write (Settings → Accessibility → Date & time, as the web's `DateTimeFormatProvider`): `PUT …/ui.date_format?scope=profile`
  or `…/ui.time_format?scope=profile` with the value, applied before it lands; a refused write goes back to what the
  server has and reads the values again. Each goes out as the profile it was made for (`SettingsApi.SetValueAsProfileAsync`).
  The values carry no version, so the writes send no `If-Match`.

### 6.7 Managing the household's profiles

Settings → Profiles, and Add profile on the picker, create, change and delete profiles as the web's
`ProfileEditorDialog` and `ProfilesSettings.tsx` do (silo-server `internal/apiv2/profiles.go`,
`internal/api/handlers/profiles.go`).

- **Who may.** After an account's first profile, only the household manager writes: the request's acting profile must be
  the account's primary profile, verified with its token when it has a PIN (`handlers.householdManagerAs`). Anyone else
  gets `403 forbidden`; an unverified PIN-locked primary gets `403 profile_verification_required`. The first profile is
  created by anyone signed in, without access members, and becomes the primary. Granary shows Settings → Profiles only to
  the acting primary profile, as the web's `RequirePrimaryOrAdmin`, and Add profile on the picker only while the
  household has a primary profile and room, as Android's picker (`canManageProfiles`); it does not create an account's
  first profile.
- **Refusals.** A `401`, `403`, `404`, `429` or `503` and a network failure are worded as the libraries word them
  (`LibraryErrors.Describe`); any other refusal of a save or delete as the web's toast ("Failed to save profile", "Failed
  to delete"). A picture that fails after the profile was saved keeps the save and says "Failed to upload avatar".
- **As whom.** In Settings the writes go out as the acting profile, bound to it and its account (`ManagingProfile.Acting`),
  so a write made for it never goes out as another profile or account. The picker's and the menu's Add profile verify the primary profile's PIN first
  (when it has one) and send its id and that proof with the write (`ManagingProfile.Lent`), as the web's picker creates a
  profile through `captureProfileRequestContextAs` without picking the primary. The lent id and proof go only on that
  Add's requests, only to the server and account the picker's list came from, and never on any other request; the proof
  stays in memory for that Add only; a refusal of a lent profile never clears the selected one.
- `POST /api/v2/profiles` (`createProfile`, 201 → `Profile`): `name` (1..64, trimmed) required. Granary sends what the
  web's `buildProfileRequestFromDraft` sends: `name`, `is_child`, `library_restrictions_enabled`, `allowed_library_ids`
  (strings) always; `avatar` (`preset:farm-<id>`), `pin`, `max_content_rating`, `max_playback_quality` (`1080p` | `2160p`),
  `max_advisory_age` (1..21), `require_advisory_age` and `requests_allowed: false` only when set. No member takes `null`.
- `PATCH /api/v2/profiles/{id}` (`updateProfile` → `Profile`): omitted is unchanged, `null` clears (`avatar`, `pin`,
  `max_content_rating`, `max_advisory_age`, `max_playback_quality`). Granary sends every member the editor owns, a cleared
  one as `null`; `pin` only to set (`"1234"`) or remove (`null`), never `""`; `avatar` only after a preset was picked or
  put back (the web's `avatarChanged`), and not while an uploaded picture stays or goes through its own call. The primary
  profile takes no library limit (`library_restrictions_enabled: true` or a
  non-empty list is `422`).
- `DELETE /api/v2/profiles/{id}` (`deleteProfile`, 204): the primary profile answers `409`, one already gone `404`.
- `PUT /api/v2/profiles/{id}/avatar` (`uploadProfileAvatar` → `Profile`): multipart, part `avatar`, JPEG, PNG or WebP, at
  most 10 MiB (the whole request at most 11 MiB); the server decodes the bytes and resizes them. Granary sends only a
  picture whose first bytes are a JPEG, PNG or WebP and that fits, with the type its bytes name (`AvatarUpload.Check`). `503` when the server keeps no uploads (`avatar_upload_enabled: false`, when the web
  shows "Custom uploads are unavailable"). `DELETE …/avatar` (204) removes an upload and leaves a preset.
- The editor's libraries: `GET /api/v2/user/libraries?include_hidden=true` as the manager, so libraries the primary hid
  for itself can still be given to another profile.
- `listProfiles` reports what a write may carry: `max_advisory_age_supported`, `require_advisory_age_supported`,
  `requests_allowed_supported` (send those members only when true; an older server rejects unknown members),
  `farm_avatars_supported` (the preset pictures are offered only when true) and `max_profiles` (absent: no known limit). A profile's `requests_allowed` is absent on an older server and means allowed.
- **Errors.** `409` is `conflict` for a taken name, a full household and the primary's delete alike (`serviceProblem`
  keeps no finer code), so Granary checks the name (case-insensitive, trimmed) and the limit itself first, as Android's
  `hasProfileNamed` does; a `409` that still comes is the web's "Failed to save profile". `422 validation_failed` names the member in
  `errors[].location` (`body.name`, `body.pin`, `body.allowed_library_ids`).
- **No versions.** None of these operations takes `If-Match` or sends an `ETag`: the last write wins, as on the web.
- **The acting profile's own PIN.** Setting, changing or removing a profile's PIN advances its PIN revision and ends its
  tokens. When the acting profile's own PIN changes, Granary checks the new PIN once (`verify-pin`) and selects the same
  profile with the new token, as the web's `onSaveSuccess` does for a newly set one; a removed PIN needs no token.
- **Preset pictures** (silo-server `docs/images-api.md`, "Profile avatars"). A server that reports
  `farm_avatars_supported` takes `preset:farm-<id>` and answers the same reference with `avatar_source: preset` and an
  `avatar_url`: a signed link `/api/v2/profile-avatars/farm-<id>.<revision>.png?exp=…&sig=…` (the same for up to 72
  hours, loaded without credentials and cached without its signature), on a server from before them
  `/profile-avatars/farm-<id>.png`. `GET /api/v2/profiles/avatar-catalog?locale=<tag>` (`getAvatarCatalog`) lists what
  the editor offers, 72 pictures today: `{ categories: [{ id, label, presets: [{ id, label, url, image_url? }] }] }`,
  in the order to show them and named in the language asked for, read as the managing profile when the editor opens. A
  picture loads from `image_url`; without one, or when it is not the server's own `/api/v2/profile-avatars/<id>.`
  path, from `url`, which must be the public path. A catalog that is empty or has any part missing, doubled or
  elsewhere is not used in parts. Then, on `404` (a server from before the catalog) and on any other failure Granary
  offers the first forty with its own names, as the web does. Their ids, by the web's categories
  (`lib/profile-avatars.ts`): Animals `cow`, `hen`, `pig`, `sheep`, `horse`, `sheepdog`, `cat`, `duck`, `goat`,
  `donkey`, `rabbit`, `alpaca`; Farmers `bea`, `otis`, `june`, `kit`, `dev`, `rosa`, `max`, `malik`, `hana`, `samir`,
  `lou`, `amina`, `tala`, `luis`, `mei`, `arun`; Harvest `corn`, `pumpkin`, `apple`, `carrot`; Buildings `barn`,
  `silo`, `windmill`, `farmhouse`; Machines `tractor`, `harvester`, `pickup`, `loader`. Such a server maps the presets
  from before (`dicebear:<style>:<seed>`, `avatar-1` … `avatar-8`) to an animal by profile id, on reads and writes.
  Without the flag Granary offers no presets, as the web and Silo's apps hide the picker; a profile's stored picture
  still shows from its `avatar_url` where that is on the server's origin (its own drawings), and a generated one from
  elsewhere shows the initials.

## 7. Catalog

Every operation in this section needs the bearer token and, unless noted, `X-Profile-Id` (plus
`X-Profile-Token` for a PIN-locked profile). A missing required profile header is
`422 validation_failed` at `header.x-profile-id`. Exceptions: `listUserLibraries` and
`getImageCapabilities` (profile optional), `getWatchState` (required once any profile on the account
has a PIN or access limits), and `getArtwork` (public, signed URL).

### 7.1 Home

| Operation | Request | Response |
|---|---|---|
| `listHomeSections` | `GET /api/v2/home/sections` + image params | `{ "sections": Section[] }`: every row with its cards |
| `getHomeSectionItems` | `GET /api/v2/home/sections/{id}/items` + image params | bare `Section`; unknown/hidden id → `404` |
| `getHomeLayout` | `GET /api/v2/home/layout?include_items=0..4` | `{ "sections": SectionLayoutEntry[], "included_sections": Section[] }` (send `include_items` only if `getHomeCapabilities` reports `include_items_max`) |
| `dismissHomeItem` / `undismissHomeItem` | `PUT` / `DELETE /api/v2/home/dismissals/{surface}/{item_id}` | `204` |

`Section`: `id` (opaque), `section_type` (open string set), `title`, `featured`, `item_limit`,
`is_custom`, `customized`, `total_count` (lower bound), `items: CatalogItem[]`, and optionally `title_key` and
`title_args` (below). Section rows take no
`limit`/`cursor`; a row returns up to `item_limit` cards (Home default 100). "See all" is
`GET /api/v2/catalog?source=section&scope=home&section_id=<id>` (cursor-paged; a library row uses
`scope=library&library_id=<id>`, and `scope` defaults to `library`). A section listing keeps the
section's own order and accepts only `limit`, `cursor`, `skip_total`, `seek`, `group` and image
params besides the scope ids: `q`, `name_prefix`, `type`, `genre`, `sort`, `match` and the other
filters are `422`, so a "See all" grid hides the browse grid's sort, filter and A–Z controls.

- **Continue Watching**: `section_type == "continue_watching"`. The same type also backs "Continue
  Listening/Reading", so filter cards by `type` (movie/episode/series). With the default profile
  setting `ui.next_up_mode = combined` the row merges in-progress and next-up cards (one per series);
  with `separate` the server adds a `next_up` row. Row-specific card fields: `item_source`
  (`in_progress` | `next_up`), `position_seconds`, `duration_seconds` (progress bar),
  `progress_updated_at` (needed for dismissal).
- **Recently Added**: `section_type == "recently_added"` (default rows "Recently Added Movies" and
  "Recently Added TV"; TV groups arrivals by show, returning an `episode` card for a single episode
  and a `series` card otherwise).
- Never key logic on a section `id`; admins can rename and add rows.
- **Title keys**: `title_key` (string) and `title_args` (object, string values by placeholder name) name the message of
  Silo's shared translation catalog whose English is `title`. They are present only while `title` is Silo's own
  wording:
  - a built-in row, such as `home.section.continueWatching`;
  - a generated library row, such as `home.section.recentlyAddedIn` with `{"library": "Movies"}`;
  - Next Up, and Because You Watched (`home.section.becauseYouWatchedTitle` with `title`);
  - a For You or taste-match row that shows another row, such as `home.section.topGenre` with `genre`;
  - a seasonal row's built-in title, `home.section.seasonal.<theme>.<vibe>`.

  Both are absent when someone typed the title, and `title_args` is absent when the message has no placeholders. A
  translated interface shows the message filled from `title_args`, else `title`; English shows `title` as sent. An
  empty key counts as none (`silo-server/web/src/lib/sectionTitle.ts`). Granary reads them into `Section.TitleKey`
  and `TitleArgs` and shows Home, library and Watch Party shelf rows by that rule, and For You's and Requests' Discover
  rows alike (7.12, 7.15; `SectionTitle`,
  `AppText.ServerText`); the messages come from the web's catalogs (docs/release.md, "Translations"). `default_title_key` and `default_title_args` come only with a profile's section settings
  (`getProfileSectionSettings`), which Granary does not read. `getHomeCapabilities` reports `section_title_keys`,
  which is informational. Sources: `silo-server/internal/apiv2/library_views.go` (`SectionTitleKey`),
  `internal/sections/title_keys.go` and `docs/catalog-api.md`, "Section titles", at `0e95e55b6`.
- **Hero banner**: `featured` marks the page's hero banner, set in Silo's web by an administrator or for one profile
  ("Use as hero banner"). The server keeps one per page, but a profile's own featured row can follow an administrator's,
  so the first one counts: Home shows it as its banner instead of as a row, as the web does
  (`silo-server/web/src/pages/homeSectionState.ts:21-22`), and a later one stays a row. An administrator's banner kept on
  the web (`web_only`) is sent only to `X-Silo-Client-Family: web`
  (`silo-server/internal/sections/resolver_test.go:257-299`); Granary sends `desktop` and never sees it.
- Dismissal: choose the surface **per card**, not per row. A card with `progress_updated_at` uses
  `continue_watching` (body `{ "progress_updated_at" }`); a card without it but with `series_id`
  (a next-up card, also inside a combined Continue Watching row) uses `next_up` (body
  `{ "series_id" }`); sending `continue_watching` for it is `422`. A card with neither has no
  remove action. Dismissing an episode or series card drops the whole show from both rows until
  the profile watches it again, so remove every card of that series locally.

Android calls only `GET /home/sections` (decoded off the UI thread; 100-card rows are ~1 MB),
refetches rows that came back empty with `total_count > 0` via `getHomeSectionItems` (max 4
concurrent), hides rows with `total_count == 0`, and renders `continue_watching`/`next_up` rows as
backdrop cards with a progress bar
(`silo-android/shared/.../apiv2/HomeSectionsV2Api.kt:32-58`,
`silo-android/shared/.../viewmodel/HomeSectionHydrator.kt:22-52`).

#### 7.1.1 Edit Home for this profile

The editor uses the current profile on every read and write. Paths below start with `/api/v2/`.

- Read `user/libraries`, `home/capabilities` and `profile/sections/flags`. For each page read the complete row list
  from `profile/sections/settings` and the saved overrides from `profile/sections`. Both take the same scope and
  library ID. The editor checks the IDs and refuses incomplete pages.
- `PUT profile/sections` sends overrides for the changed page. With `scoped_override_replace`, old and new IDs in
  `listed_ids` scope edits to the rows the profile saw. Other servers receive a whole-page replacement including
  unlisted saved overrides and tombstones, without `listed_ids`. A removed server row gets a tombstone. A deleted
  personal row leaves the list. Changing or resetting Next Up reloads the page before more edits are accepted.
  A confirmed reset uses DELETE. `sections/recipes`, `sections/seasonal-themes`, `collections` and
  `library/{id}/collections` supply the choices. Previews read the saved home or library row's items.
- When `tv/capabilities` allows Home rows, read `tv/home-rows?editing=true`. Keep its own strong ETag for the TV
  PUT. Its slots use an anchor to a regular row. TV groups and collections have their own selectors. A layout
  file contains profile section overrides and the Hide watched items preference, outside the TV API.
- Home preferences use the effective settings and profile value routes (6.6). Layout files use Silo's version 1
  format, server identity and optional `profile/sections/baseline` tokens. An import re-reads the overrides for each
  affected page and reports failures by page. It does not replay successful pages after a partial failure.

### 7.2 Cards: `CatalogItem`

Required: `content_id`, `type`, `title`, `status`, `genres[]`, `keywords[]`. `type` is documented as
`movie`, `series`, `season`, `episode`, `audiobook`, `ebook`, `podcast`, `podcast_episode` but is an
open string. Useful optional members: `series_id`, `series_title`, `season_number`,
`episode_number`, `year`, `release_date`, `runtime` (minutes), `content_rating`, `overview`,
`poster_url`, `backdrop_url`, `logo_url`, `poster_thumbhash`, `backdrop_thumbhash` (there is no
`logo_thumbhash`), `position_seconds`,
`duration_seconds`, `progress_updated_at`, `item_source`, `play_content_id` (episode to play for a
series/season card), `poster_is_episode_still`, `backdrop_is_episode_still` ([6.6.3](#663-episode-spoilers)),
`user_state { played, is_favorite, in_watchlist, not_interested, watched_count?, unplayed_count? }` (the two counts
only on a series or season the profile has not finished: episodes watched, and available episodes not watched; a poster's
top right corner counts the latter once the former is above 0, [6.6.1](#661-card-badges)), `availability { have, total }`
(what the library has of a series or season, only with its badge on),
`overlay_summary` (resolution, hdr, codecs, audio channels, …), `custom_overlays [{ id, value?, rank? }]` (the
administrators' badges on the title, [6.6.1](#661-card-badges)), `badges[]` (`new`; on a Continue Watching or Next Up
episode `season_premiere`: the first episode of a season after the first, aired in the last 14 days,
`internal/sections/fetcher.go` `recentSeasonPremiereBadges`), `rating_imdb`,
`rating_tmdb`, `added_at`. There is no subtitle field: compose "S1 · E5" or the year on the client
(`silo-server/internal/apiv2/catalog_types.go:19-90`).

### 7.3 Libraries

- `GET /api/v2/user/libraries` (`listUserLibraries`) → `{ "items": [{ "id", "name", "type", "sort_order", "poster_url"?,
  "box_sets_enabled" }] }` (box sets, 7.18).
  `type` is free text (`movies`, `series`, `mixed`, …); sort by `sort_order`. The libraries a profile browses are the
  web's `useUserLibraries`: read with the profile settings `ui.disabled_library_ids` (left out) and `ui.library_order`
  (those it names first, in its order, the rest after) in one `GET /api/v2/settings/values/effective?keys=…`. Both are
  id arrays, or the older JSON string of one; keep whole numbers above 0, each once. The server drops hidden libraries
  itself only for a profile with a library limit (`include_hidden=true` lists them, for the screen that unhides them).
  Preferences that cannot be read hide nothing for the moment and are asked for again. The sidebar (read again once
  five minutes old, the web's staleTime), the Calendar's libraries and a library's page use this list; a hidden
  library's page is "not available". The Collections page's server collections keep every library, as the web's
  (`useServerCollections`, `GET /api/v2/collections/server`); only the web's Home-row collection picker
  (`useAllUserCollections`) goes through the filtered list.
- Library landing rows: `GET /api/v2/library/{id}/sections` → `{ "sections": Section[] }` and
  `GET /api/v2/library/{id}/sections/{section_id}/items` → `Section`.
- All items of a library: `GET /api/v2/catalog?source=query&library_id=<id>[&type=movie|series]`.
  Android maps the library type to `type` (movies → `movie`, series/tv → `series`, mixed → none).
- Collections of a library: `GET /api/v2/library/{id}/collections` (groups plus ungrouped
  collections); a collection's titles are `GET /api/v2/catalog?source=library_collection&library_id=<id>&collection_id=<id>`,
  personal ones `source=user_collection` without a library id (as the web client does).
- The Collections page: `GET /api/v2/collections` → `{ "items": PersonalCollection[] }`, the profile's own in its
  order, then the ones other profiles on the login share, by creator (`creator_profile_id`; split own from shared
  against the acting profile; `collection_type` `manual`, `smart` or an import source, a synced list). Server
  collections: `GET /api/v2/collections/server` → `{ "libraries": [{ "library_id", "library_name", "total_count",
  "collections": LibraryCollectionCard[] }] }`, each library cut to its first few; the rest come from that library's
  `GET /api/v2/library/{id}/collections` (`collections`, same order). A collection in several libraries opens without
  a library id, across all of them.
- A collection's page reads its head besides the titles: a personal one's `name`, `description` and `creator_profile_id`
  from `GET /api/v2/collections/{id}`; a server one's `description`, `backdrop_url` (presigned) and `backdrop_thumbhash`
  from `collections` of `GET /api/v2/library/{id}/collections`, of the library it was opened in, else the first that
  `GET /api/v2/collections/server` shows it under, else each library that list cuts short.
- Shuffle uses the server's shuffle operations (10.8). The catalog rejects `sort=random` with `422`.

### 7.4 Browse: `GET /api/v2/catalog`

| Parameter | Values |
|---|---|
| `source` | `query` (default), `section`, `library_collection`, `user_collection`, `favorites`, `watchlist`, `history`, `person` |
| `scope` | `home` \| `library` (only with `source=section`) |
| `library_id`, `section_id`, `collection_id`, `person_id` | scope ids |
| `q` | text search (see 7.5) |
| `name_prefix` | a literal prefix of the sort title (`LIKE 'x%'`) that narrows the listing; the web's A–Z bar does not use it (see the letter index below) |
| `type` | `movie`, `series`, `episode`, `video` (movies + series), `audiobook`, `ebook`, `manga`; unknown values are silently ignored |
| `genre`, `status`, `year_min`, `year_max`, `content_rating` | simple filters |
| `sort` | one term: `title`, `added_at`, `release_date`, `last_air_date`, `latest_episode_added`, `year`, `content_rating`, `runtime`, `rating_imdb`, `rating_tmdb`, `rating_rt_critic`, `rating_rt_audience`, `resolution`, `bitrate`, `progress`, `date_viewed`, `plays`, … (`-` prefix = descending; no prefix = ascending). `relevance` only with `q`. |
| `limit`, `cursor` | 1..200 (default 50), opaque cursor |
| `seek` | 0..10,000,000: zero-based list position a page starts at, with the first page's `window_cursor` as `cursor` |
| `skip_total` | `true` → `total` is an estimate |

Response `CatalogBrowseCollection`: `items`, `page { has_more, next_cursor? }`, `total`,
`total_exact`, `window_cursor`, `effective_sort?`. Next page: same parameters plus
`cursor=<next_cursor>`. Default sort without `q` is `title` ascending. Cursors are bound to every
parameter but `skip_total` (`limit` and the image parameters included); a page may come back short with
more to follow.

**Windowed paging** (the web's `useCatalogWindow`, Granary's `LibraryGridViewModel`): the first page
(with its total) sizes the grid to every title; page `p` of size `n` is the same parameters with
`cursor=<window_cursor>&seek=p·n&skip_total=true`, so a scroll or jump far down loads only the pages
around the view (the web keeps one page either side), without the titles before them. Right after a
full page the next one can continue from that page's `next_cursor` instead, which is cheaper on title
order. A page whose `page.has_more` is false ends the listing there.

**Letter index**: `POST /api/v2/catalog/letters` with `{ library_id?, type?, match?, groups?, order? }`
(`asc` | `desc`, the title order counted) answers `{ total, letters: [{ letter, count, position }], runs:
[{ letter, position }] }` for a title-ordered query-source listing: letters are `A`–`Z` and `#` (digits,
symbols, other scripts; a sort title such as "Hobbit, The" files under H, accented Latin initials fold to
their base letter), `position` is the letter's first title, a `seek`. A collation can sort some of a
letter's titles apart (accented initials after Z under C), so the letter at a list position comes from
`runs`: the last run starting at or before it. The body takes rule groups only: the simple filters of
`GET /api/v2/catalog` become the groups the server makes of them (genre `contains`, status `is` and the
years `between` / `gte` / `lte` in one `"all"` group; one rating as an `"all"` group, several as an
`"any"` group), then any rule groups of the listing itself. `search/capabilities.letter_index` tells whether the
server has it. The web's bar jumps by scrolling the windowed grid to `position` and marks the letter of the top row
(`web/src/components/catalog/LetterBar.tsx`, `pages/LibraryBrowse.tsx`).

Rule-based filters use `POST /api/v2/catalog/query` with a JSON body of `source`, `scope`,
`section_id`, `library_id`, `collection_id`, `person_id`, `q`, `name_prefix`, `type`, `match`,
`group`, `skip_total`, `query_limit`, `seek`, `cursor`, `limit` (1..100), `sort` (field) plus
`order` (`asc` | `desc`), and `groups: [{ "match": "all" | "any", "rules": [{ "field", "op", "value" }] }]`.
Image params stay in the query string; the next page resends the same body with `cursor` in the
body (a changed body answers `invalid_cursor`). The body has **no** `genre`, `status`, `year_min`,
`year_max` or `content_rating`: express them as rules (`{ "field": "genre", "op": "contains", "value": "Crime" }`,
`{ "field": "year", "op": "between", "value": [1990, 1999] }`, one
`{ "field": "content_rating", "op": "is", "value": "R" }` per rating in a `"match": "any"` group).
Any unknown body member is `422` (`unknown_field`). Facet menus: `GET /api/v2/catalog/filters`; the file-derived facets
(`technical: { resolutions, audio_languages, subtitle_languages }`, lowercase BCP 47 tags) come only without
`skip_technical=true`.

Rule fields and conditions are an allowlist (`catalog_resolver.go`, `catalogQueryRuleFields` and
`catalogPersonalRuleFields`); an unknown field or condition is `422`. Among them, the fields Granary uses: `genre` `is` /
`is_not` / `contains`; `year` `gte` / `lte` / `between`; `resolution`, `original_language`, `audio_language`,
`subtitle_language` and `content_rating` `is` / `is_not` with a string; `hdr`, `dolby_vision`, `watched` and
`in_progress` `is` with a JSON `true` / `false`. `watched` and `in_progress` are the acting profile's.

**Granary's library grid and lists** (`LibraryFilterSet`, `LibraryFilterRules`) send `GET /api/v2/catalog` while only a
year range and content ratings are set (`year_min`, `year_max`, `content_rating`), and `POST /api/v2/catalog/query` as
soon as any other filter is on, with the same scope (`library_id` and `type`, or the list's `source` and
`collection_id`), sort and paging. The body's `groups`, combined with all: the years in an `"all"` group, the ratings
(one `"all"`, several `"any"`), then as Silo's Apple and Android apps build them (`CatalogQueryBuilder.swift`) one
`"any"` group per facet for genres (`contains`), decades (`year between [1990, 1999]`), original, audio and subtitle
languages (`is`); one `"all"` group of the picked video qualities (`resolution is "2160p"`, `hdr is true`,
`dolby_vision is true`); one `"all"` group for the watch status (Watched: `watched is true`; In Progress:
`in_progress is true`; Unwatched: `watched is false` and `in_progress is false`, as the web's guided filters). The
letter index in title order takes the same groups. The facet values come from `GET /api/v2/catalog/filters` with the
technical facets. The sort menu is the web's (`lib/querySortOptions.ts`) for the library's type: `last_air_date` and
`latest_episode_added` only for a series library, the Rotten Tomatoes sorts only while `GET /api/v2/capabilities/ratings`
lists their source (6.6.1).

Android uses GET without rule groups and POST otherwise; page size 42 (phone) / 100 (TV); default
sort `-added_at` (phone) / `title` (TV) (`silo-android/shared/.../apiv2/CatalogV2Api.kt:29-225`).

### 7.5 Search

- Titles: `GET /api/v2/catalog?q=<text>[&type=...][&limit=...]`; relevance order by default. Search sends no `sort`
  under Relevance (never the library's Date Added default), and `sort=<field>` / `-<field>` once another sort is
  picked; the library's filters (`year_min`, `year_max`, `content_rating`, `rules`, 7.4) go with the text as on a
  library page. The Filters' options come from `GET /api/v2/catalog/filters?type=...` and the rating sorts from
  `GET /api/v2/capabilities/ratings`, as for a library.
  `GET /api/v2/catalog/search/capabilities` reports the provider (`postgres` | `meilisearch`) and
  flags such as `people_media_scope` and `video_with_episodes_scope` (send
  `type=video_with_episodes` only when that flag is true). A search deadline (3 s) answers `503`
  with `Retry-After`; an expired Meilisearch ranking session answers `invalid_cursor`.
- People: `GET /api/v2/catalog/people?q=&limit=1..100&media_scope=video` → `{ "items": Person[] }`
  (only when `people_media_scope` is true). A person found opens their page (7.6a).
- Box sets: `GET /api/v2/catalog/box-sets?q=` (7.18), only when `box_sets` is true.
- `item_collections: true` says the server lists the collections a title is in (7.18a); absent on an older server, which
  is never asked.
- Android: 300 ms debounce, `limit=60` (phone) / 40 (TV), people search in parallel with
  `limit=20` (`silo-android/.../SearchViewModel.kt:142-333`).

### 7.6a A person: `GET /api/v2/catalog/people/{id}`

- → `Person`: `id`, `name`, `photo_url?` (presigned, signed anew on every read), `photo_thumbhash?`, `bio?`,
  `birth_date?` / `death_date?` (`YYYY-MM-DD`), `birthplace?`, `homepage?`, provider ids. `404` once the person is gone.
  A read counts as a view and may queue a provider refresh (`?prefetch=true` marks a warm-up that must not).
- Titles: `GET /api/v2/catalog?source=person&person_id=<id>&sort=-year&limit=60[&type=movie|series]`, cursor-paged.
- `POST /api/v2/catalog/people/{id}/refresh` → `202 { person_id, status: "queued" }`: a provider refresh, coalesced by
  the server. An administrator's `POST /api/v2/admin/people/{id}/refresh` waits for the provider and answers the
  `Person`. As the apps do, a person without a bio, photo or birth date is refreshed once per visit and read again every
  3 s, for at most 2 minutes, 40 reads, or 5 reads that change nothing (both apps' bound). Every read counts as a view,
  so the reads stop while the page is not shown or the profile changes; Back to it goes on without another refresh.
- Cast and crew carry `person_id` on a title (7.6); a TMDB title's cast (7.15) has none and opens no page.

### 7.6 Item detail: `GET /api/v2/catalog/items/{id}`

Query: `library_id`, `file_id`, image params; optional header `X-Silo-Device-Id` (resolves
device-specific audio/subtitle preferences). Accepts movie, series, season and episode ids.

`CatalogItemDetail` = `CatalogItem` plus: `original_title`, `tagline`, `overview`, `studios`,
`networks`, `countries`, `first_air_date`, `last_air_date`, `season_count`, `episode_count`,
`ratings[{ source, name, score, display }]` (every one with a `display` and a `name` or `source` rendered as given, in order: the server chose the sources; one without is left out), `cast[{ name, character, order, person_id?, photo_url? }]`,
`crew[{ name, job, person_id?, photo_url? }]`, `user_state`, `user_rating?` (the profile's own rating, 1 to 10, absent
when unrated; 7.11), `user_data` (`played`,
`watched_count`, `unplayed_count`, `in_progress_count`, `is_in_progress?`, `position_seconds?`,
`duration_seconds?`, `last_file_id?`), `play_content_id`, `play_season_number` (next episode for a
series/season), `versions[]` (`FileVersion`: `file_id`, `resolution`, `codec_video`, `codec_audio`,
`container`, `hdr`, `file_size`, `duration` (s), `bitrate` (kbps), `audio_tracks[]`,
`subtitle_tracks[]`, `video_tracks[]`, `chapters[]`, `edition_key?`, `edition_raw?`, `multi_episode_start?`,
`multi_episode_end?` (a multi-episode file's first and last episode, see 7.7)), `playback_variants[]`,
`subtitles[]`, `videos[]` (trailers), `extras[]`. `edition_raw` is an edition's label, not a file name: the scanner
sets it only when it recognises an edition (the text of a `{edition-…}` tag in a folder or file name, or edition words
it matches to an `edition_key`, `internal/naming/variants.go`), so the Info dialog may show it. `file_path` and
`file_name` come only for a viewer who may see paths; only Media Info shows them, as the web's does, and the Info dialog
never (the Version picker reads the source a release name tells, "Remux" or "BluRay", from `file_name`, as the web's
`extractSourceHint` does).

The detail page's Version, Audio and Subs pickers read the same members as watch detail (7.8), which the item carries
too: `versions[].audio_tracks`, `subtitle_tracks`, `video_tracks` (same shapes), `effective_audio_track_index`,
`effective_audio_language`, `presentation_part_index`, and the top-level `effective_subtitle_language`,
`effective_subtitle_mode`, `effective_show_forced_subtitles` and `effective_subtitle_track_signature` (each omitted at
its default, as in 8.8.1). Their defaults are what playback picks: the file as `PlaybackStarter.ChooseVersion`, the
audio `effective_audio_track_index` (else the file's default track, else the first), the subtitle 8.8.1's resolver for
that audio.

`themes?` is the theme music the page plays ([7.19](#719-theme-music)): `{ owner_id, items[{ id, title, duration_seconds,
container }] }`, resolved by the server (a season without its own takes its series', an episode its season's, then its
series'); an empty set keeps the item's id, and a failed lookup leaves the member out.

`advisory_age?` (an integer) is a suggested minimum viewer age from an advisory service, not the certification, and
`advisory_source?` who suggested it (`commonsense`, `mdblist`); absent means none was fetched, never "for everyone". The
page shows it only with `catalog.show_advisory_age` ([6.6.4](#664-title-pages)).

The Discord status (docs/architecture.md) reads `tmdb_id` here: a string of digits in the schema, absent for an item TMDB
does not know. It takes the movie's own item, or an episode's series (`series_id` of the watch detail), and only a
positive integer; anything else means no TMDB page and no poster.

`extras[]` are the title's local extras, a movie's or series' only (the server leaves them out for other types), in the
server's order, sorted by kind: `content_id`, `kind` (`trailer`, `teaser`, `featurette`, `clip`, `behind_the_scenes`,
`bloopers`, `deleted_scene`, `other`; the server folds a kind it does not know to `other`), `title?`, `duration_seconds?`
(an integer), `file_id?` (an integer, 7.9), `still_url?` (16:9, presigned and short-lived like all images, 7.10) and
`still_thumbhash?`. An extra's `content_id` is a watch target of its own: `GET /api/v2/watch/{id}` (7.8) answers
`type: "extra"` with the parent's year and art, and `series_id` and `series_title` only for a series' extra. Granary plays
it as Silo's apps do, from its start (`PlayRequest.FromStart`), and as it is no episode nothing plays next after it.

### 7.6b Books and comics

The ebook feature follows Silo's `docs/ebooks-api.md`. All paths start with `/api/v2/`. Each request
uses the server, account and profile that opened the book. Silo labels this interface beta.

- `GET capabilities/ebooks` must allow the reader and advertise `reader_files`. Ordered progress, guarded config,
  annotations and Kindle conversion have independent flags. `GET catalog/items/{id}` supplies the versions. A
  manga series has separate ebook ids in `manga.chapters`. Each chapter has its own position and annotations.
- `GET ebooks/{id}/files/{file_id}/read` returns private bytes. File ids stay strings. A conversion failure
  header means the reply contains the original Kindle file, which Granary cannot typeset. Empty, partial or
  larger than 512 MiB replies are refused, including when no length was advertised. A minute without a new byte ends
  a stalled file read. An unreadable or oversized comic page cannot silently change the numbering of later pages.
- `GET` and `PUT ebooks/{id}/progress` wrap the response in `progress`, absent for a first visit. A write
  sends `file_id`, `location`, the fraction in `progress` and the UTC millisecond time of the movement in
  `updated_at`. The server can return a newer event from another device. Its position never moves the open book.
- `GET ebooks/{id}/reader-config` returns a configuration object and ETag. Each PUT updates the local copy's
  `config.settings` and sends the complete object with `If-Match`. A conflict or uncertain reply stops writes
  to this configuration for the rest of the visit.
- `GET ebooks/{id}/annotations?limit=50` follows `page.next_cursor` while `has_more` is true. POST uses
  a client UUID, retained for a retry of the same note. PATCH and DELETE on `annotations/{annotation_id}`
  require the displayed annotation's ETag. A note edit sends only `note`. A highlight records the selected
  text, fraction, format, file, chapter and offset. It is redrawn only when the saved text matches.

### 7.7 Series → seasons → episodes

- `GET /api/v2/catalog/series/{id}/seasons` → `{ "items": Season[] }`; `Season`: `content_id`,
  `season_number` (0 = specials), `title`, `episode_count`, `is_specials?`, `air_date?`,
  `overview?`, `play_content_id?`, `poster_url?`, `user_data?`.
- `GET /api/v2/catalog/series/{id}/seasons/{num}/episodes` → `{ "items": Episode[] }`; `Episode`:
  `content_id`, `season_number`, `episode_number`, `title`, `runtime` (min), `overview?`,
  `air_date?`, `still_url?`, `still_is_episode_still?` ([6.6.3](#663-episode-spoilers)), `user_data?`,
  `files?[{ file_id, resolution?, hdr, file_size }]`, and on a row whose video holds several episodes
  `episode_number_end?` and `spanned_episodes?[{ content_id, episode_number, title, overview? }]` (below).
- `GET /api/v2/catalog/items/{season_id}/episodes` lists episodes of a season item (a series id is
  `404`).
- A season's listing holds only the episodes with a file in a library (`episode_libraries`): an episode whose file is
  gone loses its membership, and with it its place in the listing, in the same scan, and comes back as it was when the
  file returns within the scanner's removal grace (24 h by default; `silo-server/docs/architecture/missing-files.md`).
  Specials are season 0.
- The episodes without a file, for a season's row (`silo-server/docs/catalog-api.md`, "Upcoming and missing episodes"; the web's
  `useUnavailableEpisodeCards.tsx`):
  - `GET /api/v2/capabilities/unavailable-episodes` → `{ "state": "available|disabled" }`; an administrator can turn it off,
    and an older server answers `404`. Asked again after a minute, and forgotten with a change of server, profile or session
    (`UnavailableEpisodesSupport`). `404` goes by the calendar instead (7.13); `disabled` and any other failure show none.
  - `GET /api/v2/catalog/items/{season_id}/unavailable-episodes[?library_id=]` (image params) → `{ "items": Episode[] }`,
    those with an air date only, specials too. Granary splits them by the viewer's day (today or later is upcoming), leaves
    out one the listing has by now, and takes `still_url` only when `still_is_episode_still` is not `false`.
  - `GET /api/v2/catalog/items/{season_id}/request-state` → `{ "state": "requestable|requested|none", "season_number",
    "request"?, "requested_by_viewer"?, "following"?, "tmdb_id"? }`, from the server's own data. Read each time a season
    with a missing episode shows, also when it shows again; one about another `season_number` offers nothing. `request` is
    the body of `POST /api/v2/requests` (7.15) for this season and goes back unchanged, `catalog_season_id` and fields
    Granary does not know included. `requested` that is not the viewer's own, with a `tmdb_id`, offers to follow it; without
    `requested_by_viewer` it reads as plain "Requested".
  - After a request, whatever became of it, no season of the series offers anything until it was read again
    (`SeriesRequests`): the ones on screen at once, the others when they show. No answer from before the request counts.
    A request refused with a `4xx` other than 401, 403, 408, 409 or 429 is not offered again for the same season and body.
    A Notify me that fails keeps its pill as it was until a read answers.
- A double episode (S01E05-E06 in one file) is one file linked to its first episode, with the range in that file's
  `multi_episode_start` and `multi_episode_end` (item detail and versions, 7.6). The current server gives each later
  episode of the range a membership of its own (`internal/catalog/multi_episode_files.go`), so the listing has E05 and
  E06 as two rows with the same `file_id`. A server from before that, or one whose next scan has not yet restored the
  ranges a 2026-10-28 migration cleared, lists E05 only. Those servers' episode rows never carry the range.
- A newer server folds such a file into one row (`silo-server/docs/catalog-api.md`, "Multi-episode files";
  `catalog.FoldSpannedEpisodes`): both episode listings give the file's first episode `episode_number_end` (the last
  episode the file plays) and `spanned_episodes` (the later episodes, in order), and those later episodes are no rows of
  their own. Both members are absent on a single episode, so their presence is the feature check; Granary treats an end
  that is not past the row's own number as none. An episode folds only when it and the first always play the same video
  for this viewer, so two viewers can see different rows. Marking the first episode watched or unwatched marks the
  folded ones too, and finishing the file marks them all. A folded episode keeps its own detail page
  (`GET /api/v2/catalog/items/{id}`), which carries no range: the row that plays it is the one whose `spanned_episodes`
  has its `content_id`. Granary uses the row for an episode card's name and "2 episodes", for the gaps of a season's
  grid, for the step back in the player, and on the two episode pages (docs/ui-design.md, "A row of several episodes").
- Next episode: `play_content_id` on series/season detail and seasons; `/watch` has no
  next-episode field. Android picks the initial season (in progress → partly watched → first
  unplayed → first; specials last) and resolves the next episode from the season lists.

### 7.8 Watch detail: `GET /api/v2/watch/{id}`

The call right before playback (movie, episode or local extra, 7.6; a series is `422`). Query: `file_id` (preferred
version; fills its on-demand markers), `library_id`, image params; header `X-Silo-Device-Id`.
Returns `WatchDetail`: `content_id`, `type`, `title`, series context, `poster_url`/`backdrop_url`
(for the OS media controls), `user_data` (resume, see [10.5](#105-resume)), `versions[]`
(`WatchFileVersion`: `file_id`, `resolution`, `codec_video`, `codec_audio`, `container`, `hdr`,
`file_size`, `duration_seconds`, `bitrate`, `audio_tracks[]`, `subtitle_tracks[]`,
`video_tracks[]`, `chapters[]`, `marker_segments[]`, `trickplay_available`), `subtitles[]`, and
top-level `effective_*` preference fields (`effective_subtitle_language`,
`effective_subtitle_mode`, `effective_show_forced_subtitles`, `effective_subtitle_track_signature`,
`effective_version_resolution`/`_hdr`/`_codec_video`/`_edition_key`). The audio choice is per
version: `versions[].effective_audio_track_index` and `versions[].effective_audio_language`.

Android flow before playback: `GET /watch/{id}` → choose the file (preferred → `last_file_id` →
quality preference) → start position (see [10.5](#105-resume): resume minus
`player.resume_rewind_seconds`, default 7 s, for resume points ≥ 30 s) → audio and subtitle
tracks ([8.8.1](#881-initial-track-selection-before-start)) → `POST /api/v2/playback/start`
(`silo-android/androidTvApp/.../TvVideoPlaybackStarter.kt:85-246`).

### 7.9 Unit and shape quirks

- `bitrate` is **kbps** everywhere (the watch-detail description says bits/s, but the column is
  kbps: `silo-server/internal/scanner/probe.go:386-390`).
- Catalog detail and versions use `duration` (s), `runtime` (min) and markers as `{ start, end }`;
  `/watch` uses `duration_seconds` and `{ start_seconds, end_seconds }`. Model both.
- `CatalogItemDetail.extras[].file_id` is an integer, unlike other ids.

### 7.10 Images

- Image members (`poster_url`, `backdrop_url`, `logo_url`, `still_url`, `photo_url`,
  `thumbnail_url`, …) are presigned, short-lived URLs, either root-relative
  (`/api/v2/artwork/<key>?exp=<unix>&sig=<sig>`) or absolute (S3/CDN). Resolve root-relative values
  against the origin of the response that supplied them. Empty or absent → placeholder. Granary
  deviates on purpose: it appends root-relative values to the saved base URL. The server has no
  base-path setting and mints them from its own root (`internal/artworkurl/artworkurl.go`), so behind a
  path-prefix proxy the base URL is the right root; without a prefix both give the same URL.
- `GET|HEAD /api/v2/artwork/{key}` is **public**: the signature authorizes. Send **no**
  `Authorization` header to artwork URLs (absolute presigned URLs may reject a second auth
  mechanism). An expired or wrong signature answers `404` like a missing object: on a `404` for a
  URL past its `exp`, refetch the owning card or detail for a fresh URL instead of caching the
  placeholder.
- Caching: revisioned keys (`…/w500.<rev>.webp`) are `private, max-age=<until exp>, immutable`;
  mutable keys are `private, no-cache` with an `ETag`. Only a revisioned key names immutable bytes,
  so only it may be cached by path with its authorization items dropped (`exp`, `sig`, `verify`,
  `X-Amz-*`); at the default 4 h TTL its URL is re-signed once per UTC day. A mutable key (avatar,
  library poster, collection image) is replaced in place and gets a new URL every 15-minute bucket:
  keep its full URL as the cache identity and revalidate with its `ETag` (`If-None-Match` → `304`).
  Apple's model: `silo-apple/iosApp/iosApp/Components/Images/ArtworkCacheKey.swift:7-55`.
  Granary (`Granary.Core.Artwork`) goes by the response first: an `immutable` answer is cached under the URL without its
  authorization items, in memory and on disk, and so is a revisioned key (`…/<image type>/<variant>.<rev>.<ext>`) whose
  answer does not say `no-cache` or `no-store`: objects an S3 store took in before Silo Server 0.24 carry no `Cache-Control`;
  any other answer only in memory under its full URL, and is downloaded again (without `ETag`) once
  the URL changes.
- Sizes: `image_size=small|medium|large|original` or per-slot pixel widths (`poster_width`,
  `backdrop_width`, `logo_width`, `still_width`, `photo_width`, 1..7680), only when
  `GET /api/v2/images/capabilities` reports `state: available` and lists the slot in
  `slot_width_params`. Keep the same widths across a paged listing (cursors are bound to them).
  The server answers a width with the narrowest size it keeps that is at least that wide, else the
  original (backdrops: 300, 1280, 1920 and 2560 px; silo-server `internal/artworkkey/artworkkey.go`,
  `VariantWidths`). Granary's pages ask for `ImageSizes.Default` at the display's scale. A width past
  the widest size `widths` lists for its slot takes that size while it covers four fifths of it, as
  the web's `TOP_RUNG_COVERAGE` (`web/src/lib/artworkWidths.ts`). Home and For You ask for backdrops
  as wide as their hero draws them, less the web's 5 % `RUNG_SLACK` and at most 2560 px
  (`ImageSizes.WithDrawnBackdrop`; docs/ui-design.md, Home's hero).

### 7.11 Favorites, watchlist, watched, ratings

- `PUT` / `DELETE /api/v2/favorites/{item_id}` and `/api/v2/watchlist/{item_id}` → `204`
  (idempotent). Membership comes from `user_state` on cards and detail; point checks use
  `GET /api/v2/{favorites|watchlist}/{item_id}/membership` → `{ item_id, is_member, added_at? }`
  (gate on `GET /api/v2/capabilities/personal-lists` → `membership_supported`). Avoid the older
  entry-or-404 `GET /api/v2/favorites/{item_id}`: bursts of 404s can trip intrusion detection.
- `POST` / `DELETE /api/v2/watched/{id}` → `204` (movie, episode, season or series; non-retryable).
- Ratings, the profile's own, shown as five stars with half stars (7 is 3.5 stars): `PUT /api/v2/ratings/{item_id}` `{
  "rating": 1-10 }` → `204` replaces any earlier rating of an item the viewer may see (else `404`); `DELETE
  /api/v2/ratings/{item_id}` → `204` runs no access check and also answers `204` for a rating that never existed. Both
  are non-retryable (a repeat refreshes the profile's recommendations again), so a failed write is not sent again.
  Granary has one writer per title and profile for the whole app (`RatingWrites`), which sends one write at a time
  and, of the clicks made meanwhile, only the last, each bound to the profile the page was read for
  (`SiloRequestOptions.Profile`), so a click waiting when the profile changes is dropped unsent. It skips a click only
  when one of its own writes already stored it. The read is `user_rating` on the item detail (7.6), absent when
  unrated, as the web reads it; a page that reads while the title's writes are on their way shows their newest click
  instead, and one whose read began before they ended (within a minute) what they left. `GET /api/v2/ratings` (the
  profile's ratings, newest first, `{ items: [{ item_id, rating, rated_at }], page }` with a cursor) and `GET
  /api/v2/ratings/{item_id}` (`{ item_id, rating, rated_at }`, `404` when unrated or hidden) are not used. The server
  takes any catalog item; the web, and Granary, show the stars on movies and series only
  (`ItemDetail/components/MediaUserActionBar.tsx`). A profile that turned on "Send ratings" for a watch provider in
  the web's Watch Providers settings has each change passed on by the server (`internal/watchsync/ratings.go`, on the
  same scale of ten); Granary only writes the rating. Silo's scale was 1 to 5 whole stars until its #4398
  (2026-11-17), which doubled every rating it kept. No capability names the scale, so Granary, like Silo's apps,
  always speaks the new one: an older server shows its ratings as half as many stars and refuses more than 5 with
  `422`.
- `POST /api/v2/history/remove` `{ targets: [{ content_id, scope }] }` → `204`: clears the titles' watch history,
  watched state and resume progress for the profile. `scope` is `show` for a series or season, else `item`
  (the web's `lib/historyRemoval.ts`).

### 7.12 Recommendations (For You)

- `GET /api/v2/recommendations/discover` (image size parameters) → `{ "items": [{ "type", "title", "title_key"?,
  "title_args"?, "kind"?, "key"?, "items": CatalogItem[] }] }`. Rows of `type` `cluster` or `similar_users_liked` come
  from the profile's own history (the web then calls the page personal). `kind` names the section that lists the row in
  full. `title_key` and `title_args` follow the rule of a Home row's (7.1, "Title keys"): `home.section.forYou`,
  `pickedFromYourHistory`, `becauseYouEnjoy` with `genres`, `profilesLikeYouEnjoyed`, `popularOnServer`,
  `recentlyAdded`, `highlyRatedInLibrary` and `topGenre` with `genre` (`silo-server/internal/recommendations/titles.go`
  at `0e95e55b6`); the section's answer below carries them too.
- `GET /api/v2/recommendations/section/{kind}[?key=…]` → one such row, up to 60 cards (the default and maximum of `limit`). `kind` is one of
  `for-you-main`, `cluster`, `similar-users`, `popular`, `recently-added`, `top-rated`, `genre`; `key` is a cluster's
  index or a genre's name.
- `GET /api/v2/recommendations/taste-profile` → `{ "top_genres", "favorite_directors", "signal_counts", "updated_at"? }`.
- "More like this": `GET /api/v2/recommendations/similar/{item_id}?limit=` → `{ "items": CatalogItem[] }`.

### 7.13 Calendar

- `GET /api/v2/calendar?start=YYYY-MM-DD&end=YYYY-MM-DD[&filter=][&timezone=][&library_id=]` → `{ "events": [{ "date",
  "items": CalendarEvent[] }] }`, only days with airings. `end` is at most 30 days after `start`; `timezone` is an IANA
  zone the days are reckoned in (absent is UTC; Windows ids need converting); `filter` is `following`, `trending`,
  `everything` (also `popular`, and the legacy `all`, `favorites`, `watchlist`).
- `CalendarEvent`: `content_id`, `type` (`movie`, `episode`, `season_premiere`), `title` (the movie's or series'),
  `series_id`, `season_number`, `episode_number`, `episode_title`, `air_date` (the source's date), `local_air_date` (the
  day in `timezone` it is listed under), `air_at` (instant, when known) or `air_time` (HH:MM in the network's zone),
  `badges` (`series_premiere`, `season_premiere`, `finale`), `poster_url` (the server's small poster: the Calendar's
  cards show its middle as their 16:9 still), `poster_thumbhash`, `watched`. The episode may not be in a library
  yet: the web opens the series, not the episode.
- What it lists (`internal/catalog/calendar_repo.go`): every row of the server's episode metadata with an air date in the
  window whose series is in a library the profile may see, whether the episode has a file or not; no specials (season
  0); a `season_premiere` only for a season whose first episode has no air date. A double episode's later episode is a
  row of its own. `filter` absent is `all`, no restriction; `library_id` keeps one library's series.
- On a server that does not list a season's episodes without a file itself (7.7), its row on the series' page
  (`ItemDetailViewModel.Airings.cs`, `SeasonGaps`, Granary's own) places them by the calendar, asked with no `filter` and the viewer's zone, and matched by `series_id`,
  season and episode number. Its windows, at most 4 requests a page: today's next 62 days as two, always; then, the
  latest first, each gap's between listed episodes, from one neighbour's `air_date` to the other's when they are at most
  31 days apart (a day more at each end where that still fits, as the listing's source dates can be a day off the
  viewer's), and the 31 days after the last listed episode's air date, up to yesterday. Windows that fit in 31 days
  together are one request. Without an IANA name for the viewer's zone the server reckons in UTC, and the windows do too.
  A season with no listed episode asks today's two windows only. Specials ask nothing. An episode in the
  hero asks nothing more: the season is the page's.
- An episode is missing once aired and upcoming before (by `air_at`, else by the day it is listed under), and dated by
  the viewer's day. One aired more than 31 days after the last listed one is not found. A gap of at most 10 numbers shows
  every number, by number alone where the calendar names none; a wider one, more likely numbering or a stray number,
  only the episodes the calendar names. A season shows at most 50 places, the lowest numbers first.
- A missing place is checked against the listed episode before it (the gap's first neighbour, or the last episode): on a
  server whose listing has two episodes sharing a `file_id`, which lists double episodes' halves, nothing is read;
  otherwise that episode is read (`GET /api/v2/catalog/items/{id}`, three at a time) for its versions'
  `multi_episode_start`/`multi_episode_end`, so a double episode an older server lists by its first number only is never
  a gap. One that cannot be read keeps the places it checks out.
- The hero's next airing (`ItemDetailViewModel.NextAiring.cs`, `NextAiring`, Granary's own; the choice and the words are
  Apple's `AutoDownloadSchedule` and `AutoDownloadRules` for a monitored series): the hero of a series and of its
  episodes reads today's two windows, the season's own keys, for the series. It takes `episode` events and `season_premiere`
  ones, a premiere standing for the season's episode 1 (the row places nothing by those); not season 0. The next is the
  first with `air_at` after now, or with only a date (`local_air_date`, else `air_date`) from the day after that date
  on, ordered by moment (a date alone is its day's start in the zone the days are reckoned in), then season and episode.
  Nothing in the 62 days, or a failed request, shows nothing.
- The calendar's answer for a window lists every series, so it is asked once per server, profile, zone and window, kept
  by series for 5 minutes (`SeriesAirings`) and shared by every page waiting for it; an episode's files are kept as long
  (`EpisodeSpans`). A request goes out as whichever profile acts then, so an answer that came while another profile acts
  is not kept, and a change of server, profile or session forgets them all. A request that takes 30 s is given up. The
  page's load does not wait for any of it. A failed calendar request leaves the season as listed,
  with a warning in the log.
- The monitored series' schedule (`MonitorSchedule`, as Apple's `AutoDownloadSchedule`) asks the next 30 days with
  `filter=everything` and the viewer's zone, and each monitored series' item (7.6) for its title and poster, bound to the
  account and profile the read began for (`SiloRequestOptions.Account`, `.Profile`): once another acts, neither goes out
  (`ProfileChangedException`), and the next refresh for that profile asks again.

### 7.14 Notifications

- `GET /api/v2/notifications/capabilities` → `{ "in_app": { "enabled" }, "series": { "available", "mute" }, … }`; the
  web shows its inbox unless `in_app.enabled` is false or the call fails.
- `GET /api/v2/notifications?status=all|unread&limit=25[&cursor=]` → `{ "items": NotificationItem[], "page": { "has_more",
  "next_cursor" }, "read_cutoff" }`, newest first. `NotificationItem`: `id`, `type` (`episode.available`,
  `request.fulfilled`, `request.approved`, `request.declined`; open set), `created_at`, `read_at` (null while unread),
  `series_id`, `series_title`, `episode_id`, `season_number`, `episode_number`, `episode_title`, `poster_url`,
  `reason_flags` (per type: `favorite`, `watchlist`, `continue_watching`, `next_up`, `follower`; requests carry
  `media_type`, `title`, `reason`, `tmdb_id`; ignore other keys).
- `issue.reply`, `issue.resolved` and `issue.dismissed` carry the viewer's `report_id` in `reason_flags`, with `title`,
  `season_number`, `episode_number` and `note` when supplied. A notice opens that profile's report (7.20) or, without its
  id, the personal list. The administrator's `issue_id` never identifies the viewer's report.
- `GET /api/v2/notifications/unread-count` → `{ "count" }`. `POST /api/v2/notifications/{id}/read` → `204`;
  `POST /api/v2/notifications/read-all` with `{ "through": read_cutoff }` marks what that listing saw, nothing newer.
- `GET` and `PUT /api/v2/notifications/preferences`: `enabled` (the master switch), `notify_favorites`,
  `notify_watchlist`, `notify_continue_watching`, `notify_next_up`; `PUT` takes only the switches that change.
- `GET /api/v2/notifications/series?status=active|inactive&limit=50&image_size=small[&cursor=][&q=][&reason=][&sort=]`
  → `{ "items": NotificationSeries[], "page" }` while `series.available`: `active` keeps the series that notify,
  `inactive` the ones the preferences silence or the profile muted. `reason` is `favorite`, `watchlist`,
  `continue_watching` or `next_up` (whether or not it is on); `sort` is `title`, `year`, `added_at` or
  `latest_episode_added`, descending with a leading `-`. `NotificationSeries`: `item` (a `CatalogItem`), `reasons` and
  `active_reasons` (the four flags; active ones are those the preferences let notify), `muted`, `notifies`, and with an
  active Next Up `next_up_after` `{ season_number, episode_number }` (only a later episode notifies on that reason).
- `PUT` / `DELETE /api/v2/notifications/series/{series_id}/mute` → `204` while `series.mute`: mutes or unmutes one series.

### 7.15 Requests

- `GET /api/v2/requests/status` → `{ "requests_enabled", "allowed", "download_progress_supported", "follow_supported",
  "season_requests_supported", "missing_seasons_requestable", "watchlist_requests", … }`; the web shows Requests only while
  `requests_enabled`. `missing_seasons_requestable`: a series in the library can be requested for the seasons it is missing. It is
  false while a download server that takes series uses a request plugin that cannot fetch single seasons, and the page of a
  library series offers Request Seasons only while it, `allowed` and `requests_enabled` are all true and the series has a
  `tmdb_id` (the web's `useMissingSeasonsRequestable`).
- `GET /api/v2/requests/mine?limit=1..50[&cursor=]` → `{ "items": MediaRequest[], "page" }`, newest first; the web walks
  pages up to 100. `MediaRequest`: `id`, `media_type` (`movie`, `series`), `tmdb_id`, `title`, `year`, `poster_path` (a
  TMDB path: `https://image.tmdb.org/t/p/{w154|w342}{path}`), `status`, `outcome`, `state` (the derived one the pages
  show: `pending`, `approved`, `processing`, `partially_available`, `available`, `declined`, `cancelled`, `failed`),
  `outcome_reason`, `last_error`, `library_content_id`, `seasons`, `season_progress`, `download` (`phase`, `percent`,
  `estimated_completion_at`, `updated_at`), `targets`, `created_at`, `updated_at`.
- `POST /api/v2/requests/{id}/cancel` with `{ "reason"? }` → the request; the owner can withdraw it while `outcome` is
  `active` and `status` is `pending`, or `approved` with no `targets` yet.
- `GET /api/v2/requests/discover` → `{ "items": [{ "key", "title", "title_key"?, "page", "total_pages", "results": RequestMediaResult[] }] }`.
  `title_key` names a built-in row's default title while the row keeps it (`home.section.discoverTrendingMovies` and
  the other `discover…` keys, never with values; `internal/requests/discoverrows/defaults.go` at `0e95e55b6`), as a Home
  row's (7.1, "Title keys"); a row in full carries it too.
  `RequestMediaResult`: `tmdb_id`, `media_type`, `title`, `year`, `overview`, `poster_path`, `backdrop_path` (the
  Discover hero's picture, from TMDB at `w1280`), `availability` (`available` when the library has it),
  `library_content_id`, `in_watchlist`, `request` (`requestable`, `reason`, `status`, `state`, `following`,
  `requested_by_viewer`). It has no logo (the server's `logo_url` is a studio's or network's). A card's Request sends the
  result as it is, the web's `requestInputFromMediaResult` (`POST /api/v2/requests` below, without `seasons`).
- A title's page: `GET /api/v2/requests/detail/{media_type}/{tmdb_id}` → `RequestMediaDetail` (the result's members
  plus `tagline`, `overview`, `backdrop_path`, `content_rating`, `runtime`, `number_of_seasons`, `number_of_episodes`,
  `status`, `first_air_date`, `last_air_date`, `vote_average`, `vote_count`, `imdb_id`, `director`, `creators`, `genres`,
  `networks`, `production_companies`, `cast` (`name`, `character`, `order`, `profile_path`), `seasons`
  (`season_number`, `name`, `air_date`, `episode_count`, `availability` `missing|partial|available`, `requested`,
  `poster_path`), `recommendations`); 404 for a title TMDB does not know or the profile may not see.
  `request.request_id` names the request when it is the account's own (or the viewer is an admin).
  The Discord status also reads it for the playing title's poster (`series` for an episode's series, while TMDB's own
  pages say `tv`): `poster_path` at TMDB's `w500`, taken only when it is a TMDB image name (`TmdbImages.Poster`). With
  Requests off the server answers a problem instead (409 `capability_disabled` or `capability_not_configured`, 403, or 404
  for a title TMDB does not know, or one the profile may not see): the status then shows Granary's own picture. Such an
  answer holds for the run and the profile it was read as; a transport failure, 429 or 5xx is tried again for the next
  title.
- `POST /api/v2/requests` with `{ "media_type", "tmdb_id", "title", "year"?, "overview"?, "poster_path"?,
  "backdrop_path"?, "seasons"? }` → `201` with the request. Not idempotent: never retried. Without `seasons` the server
  picks a series' aired seasons still missing, or the whole series when none aired. `GET /api/v2/requests/{id}` → one
  request (`requested_by_user_id` says whose; only the owner may cancel).
  A season's page sends the body it was offered (7.7), whose `catalog_season_id` makes the server check that the season
  still belongs to the title (`409` when not).
- Follows: `PUT`/`DELETE /api/v2/requests/follows/{media_type}/{tmdb_id}[?catalog_season_id=]` (hear when someone else's
  request lands; with the season whose page asks, `409` when it no longer belongs to the title).
- Watchlist of TMDB titles (while `requests_enabled` and `watchlist_titles_supported`): `PUT
  /api/v2/watchlist/titles/{media_type}/{tmdb_id}` (no body) → `{ "item_id"?, "request": RequestMediaState }`, which says
  whether the add also requested the title (`watchlist_requests`); `DELETE` → `204`. `GET
  /api/v2/watchlist/titles?limit=1..200&cursor=` → `{ "items": [{ "tmdb_id", "media_type", "title", "year", "poster_path",
  "release_date" (`YYYY-MM-DD`), "content_rating", "vote_average", "status", "added_at", "request": RequestMediaState }],
  "page" }`, newest first: the entries the library does not have. `status` is `active`, `needs_review` (TMDB deleted the
  id and several titles could replace it) or `removed`; read an unknown value as active. The web reads every page (a
  repeated cursor fails the read) to sort and count the list; a read moves titles the library now has onto the library
  watchlist, server side.
- A Discover row in full: `GET /api/v2/requests/discover/{key}?page=1..500` (`key` one of the hub's, such as
  `trending_movies`; 400/404/422 for one the server does not know) → one section, plus `next_page` when a rating limit made
  the server read several TMDB pages to fill this one. The next page is `next_page` once the row named one (a page
  without it is then the last), else `page + 1` up to `min(total_pages, 500)`, TMDB's last page. Pages shift between
  reads: a title an earlier page listed shows once.
- Studios, networks, genres: `GET /api/v2/requests/discover/{studios|networks|genres}` → `{ "items": [{ "slug",
  "display_name", "logo_url", "gradient_from", "gradient_to", "series_supported", "tmdb_id" }] }`. `logo_url` is a full
  TMDB image URL, through a filter (`https://image.tmdb.org/t/p/w780_filter(duotone,ffffff,bababa)/x.png`); a client
  takes it only from `image.tmdb.org` over https. A genre's colours are `#RRGGBB`.
- Their titles: `GET /api/v2/requests/discover/browse/{studio|network|genre}/{slug}?sort=popularity|vote_average|release_date&page=`
  (a genre also `&media_type=movie|series`, required) → `{ "kind", "slug", "display_name", "logo_url", "media_type",
  "sort", "page", "total_pages", "results" }`; a studio lists movies, a network series. 404 for an unknown slug. The next
  page is `page + 1` up to `min(total_pages, 500)`.
- Search: `GET /api/v2/requests/search?q=&media_type=all|movie|series&page=1..500` (profile-scoped; a blank `q` is a
  validation problem) → `{ "page", "total_pages", "total_results", "results": RequestMediaResult[] }`, TMDB's page of 20.
  The web asks only for a text of two characters or more, and only while `requests_enabled`; it leaves out what the
  library has (`availability` `available`) and reads pages up to `min(total_pages, 500)`.

### 7.16 Administration

Every call needs an administrator account (`role` `admin`, `Account.IsAdmin`); anyone else gets 403, and so does an
administrator account on a profile that is not its primary one (the server's "acting administrator"). Granary reads the
web's Dashboard, Activity and Insights. It sends Activity's commands, reads what the activity indicator shows
(12.3) and manages accounts, invitations and invite codes in Users (7.16a to 7.16c), the request queue (7.16d) and reported issues.

- Client Diagnostics reads `GET /api/v2/diagnostics/capabilities` and `GET /api/v2/admin/settings/effective`.
  The latter supplies a strong ETag for `PUT /api/v2/admin/settings/diagnostics.uploads_enabled` with a string
  `value` and `If-Match`. A conflict reloads the setting. Reads of `GET /api/v2/admin/diagnostics/reports` take
  `limit=25` and optional `cursor`, `user_id`, `platform`, `report_type`, `from`, `to` and `short_id`. Under that
  path `GET {id}` includes the original client manifest, `GET {id}/download` returns the raw gzip bundle and
  `DELETE {id}` removes a confirmed report and its bundle. Uploads can be disabled while reports remain readable.
- Insights reads `GET /api/v2/admin/insights/capabilities`. The Problems tab needs `available`, `problems` and no
  refusal in `allowed`; the Downloads tab needs `downloads` in place of `problems`. Filter choices use the existing
  library and admin user lists. Live streams use Activity's API.
- Reports use GET under `/api/v2/admin/insights/`. All take `range` (7d, 30d, 90d, 1y, all or custom), `tz` (IANA),
  inclusive `from_date` and `to_date` for custom windows, and `refresh=true` for manual refresh. Send `library_id`
  and `user_id` where selected. The web's People tab omits `user_id`. Server-wide `bandwidth` and `ai` omit both.
  - `activity` gives playback totals, buckets, peaks and a heatmap starting on Monday. `titles` ranks up to ten
    entries per list by `sort` (plays, watch_time, viewers). `titles/{content_id}` gives the title, viewers and episodes.
    A person scopes activity, top titles (`limit=8`), clients (`min_sessions=1`) and title details to `user_id`
    and optionally `profile_id`. The household selector uses `GET /api/v2/admin/users/{id}/profiles`.
  - `library` gives coverage, genres, ratings, decades and first plays. `people` accepts `search`, `sort`, `dir`,
    `offset` and `limit=50`. `devices` takes `min_sessions` (5 or 1) for the codec matrix. `bandwidth` gives daily
    egress and peaks by source. `ai` gives UTC daily tokens, requests, audio and model and feature use.
  - With `problems_page` read `problems/page`, otherwise `problems`. Both take `group_by`, optional `client_name`,
    `device_platform`, `device_model`, `play_method` and `adaptation_reason`. Only server faults among refused starts
    count towards problems. The older endpoint flags truncated lists. The paged report takes `include_total=true`,
    optional `problem_kind` and `refusal_kind`, and separate `*_limit` (10/25/50/100) and `*_cursor` for groups,
    problems and refusals. An expired cursor or a page lost to retention restarts the report.
- The Downloads tab reads `GET /api/v2/admin/media-transfers` → `{ "items": AdminMediaTransfer[], "page" }`, the files
  sent outside a playback session, newest first: `limit=50`, `cursor`, the reports' `range`, `tz`, `from_date` and
  `to_date`, optional `user_id`, and one of `active=true` and `at_playback_speed=true`. No `library_id`, and no `refresh`:
  the server never caches it. Granary reads `kind` (`direct_download`, `managed_download`, `jellyfin_download`,
  `proxy_download`, `other`, or a later one), `active`, `at_playback_speed`, `bytes_sent`, `file_size` (null when unknown or
  for a converted copy), `playback_pace` (null when unknown), `request_count`, `started_at`, `last_byte_at`, the title
  (`media_title`, `series_title`, else `media_file_id`), `username`, `client_ip`, `client_name`, `client_version` and
  `user_agent`.
- Sessions, refusals, `devices`' `client_versions`, playback history and an issue's `playback_context` carry
  `client_build` beside `client_version`, both optional.
- `GET /api/v2/admin/playback-history` uses `limit=50` and the next `cursor`. A problem opens
  `GET /api/v2/admin/playback-history/{session_id}`. When `GET /api/v2/admin/subtitle-jobs/capabilities` reports
  available and allowed, read `GET /api/v2/admin/subtitle-jobs` with `limit=10` and optional `cursor`. Expanding
  the list reads `GET /api/v2/admin/subtitle-jobs/history` by `period` (day, week or month). Cancel uses a bodiless
  `POST /api/v2/admin/subtitle-jobs/{job_id}/cancel` on a pending or running job. The ID stays a string.
- Playback history drill-downs carry the report's `started_after` and exclusive `started_before`, library, user and
  profile. A movie sets `media_item_id` and a show sets `series_id`. Device links may add `client_name`,
  `device_platform`, `source_video_codec`, `adaptation_reason`, `play_method` and `subtitle_burn_in`. The history's Silo
  Direct button sends `media_transport=direct`.
- Logs streams `app` or `audit` via `/api/v2/admin/logs/ws`. A single POST to `/api/v2/admin/logs/ws-ticket`
  supplies a short-lived ticket for the second subprotocol, after `silo.admin-logs.v2`. The URL holds filters
  only. Reconnect requests a fresh ticket. History reads `GET /api/v2/admin/logs/{app|audit}` and its opaque
  `page.next_cursor`. The bridge can send numeric IDs while HTTP sends strings.
- Live Activity consumes the existing sessions channel and periodic reads. Opening the console requests
  `GET /api/v2/admin/logs/app` with `component=ffmpeg`, `playback_session_id` and `limit=12`.
- `GET /api/v2/admin/dashboard/layout` returns the layout and its ETag. Adding a report uses
  `PUT /api/v2/admin/dashboard/layout` with `If-Match`. Preserve the existing entries and unknown fields. Only a
  null layout expands to Silo's default layout. A fresh GET confirms the change.
- `GET /api/v2/admin/stats` → `{ "active_streams", "total_movies", "total_movie_files", "total_shows", "total_show_files",
  "total_files", "total_storage_bytes", "total_users", "advisory_titles", "watch_providers" }`.
- `GET /api/v2/admin/server/status` → `{ "started_at", "restart_required", "health": { "errors_24h", "warnings_24h",
  "postgres", "redis" } }`; a component is `{ "configured", "ok"?, "latency_ms"? }` (configured before up: no Redis is
  healthy). `GET /api/v2/admin/system/build` → `{ "available", "build_number", "display", "revision", "dirty" }`; the web
  shows `"{build_number} · {display}"` when the number is above 0. `GET /api/v2/admin/nodes` → `{ "items": [{ "id",
  "name", "type", "enabled", "healthy", "active_jobs", "egress_kbps" }] }`; a disabled node counts on neither side of
  "healthy".
- `GET /api/v2/admin/stats/timeseries?hours=` → `{ "egress_bytes", "resolution_seconds", "from", "to", "points": [{ "t",
  "streams", "direct", "remux", "transcode", "egress_kbps", "download_egress_kbps" }] }`. Minutes the sampler did not
  write are missing (a gap, not zero); a last point older than two minutes means "now" is unknown.
- `GET /api/v2/admin/stats/playback-activity?hours=` → `{ "hours", "bucket_seconds", "profiles_active_24h", "from", "to",
  "buckets": [{ "hour", "direct", "remux", "transcode" }] }`, only the buckets that saw a start; past two days the server
  groups by day. `GET /api/v2/admin/stats/top-activity?days=` → `{ "titles": [{ "media_item_id", "title", "plays",
  "total_seconds" }], "profiles": [{ "profile_id", "profile_name", "user_id", "username", "plays", "total_seconds" }] }`.
- Devices reads `/api/v2/admin/devices/accounts?limit=100&summary=true` on entry. Further cursors omit the
  summary. Open a group with `/api/v2/admin/users/{id}/devices`. Search, facets and other groupings read
  `/api/v2/admin/devices?limit=200` to completion. A detail is keyed by `/api/v2/admin/devices/{user_id}/{device_id}`.
  Only the detail has `connections`; both lists leave them out. DELETE its
  `connections/{connection_id}/learned-limit` to reset only the learned cap.
- Device overrides come from GET `/api/v2/admin/users/{id}/settings/values`. Compare the manifest revision from
  `/api/v2/settings/contract/capabilities` with the key’s first revision. PUT a typed JSON value or DELETE at
  `settings/values/{key}?scope=profile_device&profile_id=…&device_id=…`. Each write is a single attempt.
- `GET /api/v2/admin/users?limit=200` → `{ "items": [{ "id", "username", "email", "role", "enabled", "is_owner",
  "created_at", "last_active_at" }], "page" }`. `GET /api/v2/libraries` answers an administrator with each library's
  `enabled`, `paths` and scan state.
- `GET /api/v2/admin/sessions` → `{ "items": AdminPlaybackSession[] }`: who (`user_id`, `username`, `profile_id`,
  `profile_name`), what (`media_title`, `media_type`, `content_id`, `series_name`, `season_number`, `episode_number`,
  `episode_name`, `poster_url`, `media_file_id`), how (`play_method`; `effective_play_method` is `direct`, `remux`,
  `direct_stream` or `transcode` when the server knows, else read `video_decision`, `audio_decision` and
  `transcode_audio`), the source and target codecs, `output_container`, `output_protocol`, the bitrates
  (`stream_bitrate_kbps`, the rate the server plans to send: a transcode's target, else the audio's target, else the
  file's, and when it knows none of them `target_bitrate_kbps`, then `source_bitrate_kbps`; `target_bitrate_kbps`, the
  ceiling a transcode encodes to, null without one; `source_bitrate_kbps`, the file's; each null when unknown),
  `transcode_hw_accel`, where (`position_seconds`, `file_duration`, `is_paused`, `started_at`), the client
  (`client_label`, `client_label_full`, `client_name`, `client_version`, `client_build`, `client_ip`; one that sends a
  `client_name` is named by it, its version and its build, any other by `client_label`), the route (`routing_execution`,
  `routing_egress` and their node names and ids; older servers only `reporting_node` and `node_display_name`),
  `media_transport` (`direct` while the media travels over Silo Direct; absent on older servers),
  `stream_location`, and `has_playback_control` (the player takes pause, resume and messages).
- Commands: `POST /api/v2/admin/sessions/{id}/pause|resume|stop|message` with `{ "command_id" (a UUID), "sequence",
  "message"? }` → `202` (or `200` replaying a retry) `{ "command_id", "delivery" ("dispatched", or "fallback_scheduled":
  no lane, the server ends the session after a deadline), "outcome", "sequence" }`. The sequence must rise within a
  session: Granary takes the clock in milliseconds, above the last it sent. 409 refuses a stale or conflicting command,
  404 a session that ended, `dependency_unavailable` a server without playback control. `POST …/{id}/terminate` with
  `{}` → `{ "session_id", "authority_revoked", "already_revoked", "client_notified", "delivery", "durable_state" }`: the
  session's playback authority is revoked for good, the player told as best it can be.
- `GET /api/v2/admin/ips?ip=&days=30&limit=50[&cursor=]` → `{ "items": [{ "user_id", "username", "first_seen",
  "last_seen", "request_count" }], "page" }`: the accounts seen at an address.
- Scheduled Tasks uses `GET /api/v2/admin/tasks` without hidden workers and `GET /api/v2/admin/tasks/{key}`.
  Below that task, `GET history?limit=20&cursor=…` pages through executions. `GET metrics` supplies queue health for
  `refresh_metadata`. Bodyless `POST run` and `POST cancel` return the updated task. `GET triggers` returns the saved
  schedule and a strong ETag. `PUT triggers` sends `{ "triggers": [...] }` under that `If-Match` with at most 32
  triggers. The server owns the clock. An absent weekday means Sunday on weekly triggers. Never retry a command
  automatically, including a schedule rejected with HTTP 412.
- `GET /api/v2/admin/tasks?include_hidden=true` → `{ "items": [{ "key", "name", "description", "category", "state"
  (`idle`, `running`, `cancelling`), "progress" (0 to 100, 0 while unknown), "manual_only", "last_execution"?,
  "triggers", "next_run_at"?, "execution_scope" }] }`: the scheduled tasks as the answering server process runs them.
  Without `include_hidden` the hidden workers are missing, also while they run. Granary reads `key`, `name`, `state` and
  `progress` for the activity indicator; `name` is the server's English, which the web shows too for a task it has no
  translation for. Source: `silo-server/internal/apiv2/admin_tasks.go`.
- Admin → Downloads uses the same administrator and profile on every request. Relative to `/api/v2/admin/downloads/`, `GET storage` returns server and node measurements, the budget, retention and ceiling. `GET storage/files`, `devices`, `entries` and `storage/events` use 50-row cursors. Entries must match the requested user, profile and device. History uses `days=0` for all retained data. FFmpeg detail reads `GET /api/v2/admin/logs/app` with `component=ffmpeg`, a playback session ID and `limit=12`.
- Single-attempt commands under that prefix include `POST preparations/{pause|resume|cancel}`, `storage/files/delete` (with explicit `include_in_use`), `storage/locations/{location}/cleanup` and `storage/locations/{location}/untracked/delete`. `POST revoke` takes either nonempty IDs or the full user/profile/device tuple and a monitor flag. Batches have at most 500 distinct IDs. The server reports per-ID outcomes for file and preparation actions.
- Editing node storage reads `GET /api/v2/admin/nodes` and sends just the changed overrides to `PUT /api/v2/admin/nodes/{id}` with the strong configuration ETag. Null restores inheritance, a zero budget removes the cap, and custom GB values use decimal bytes. The reply must identify the same node and acknowledge its new version.
- `GET /api/v2/admin/downloads/preparations?limit=200` (1 to 500) → `{ "counts": { "running", "queued", "retrying",
  "paused", "failed_recent" }, "items": [...] }`: the jobs that turn library files into offline downloads, running
  first, then those waiting to retry, the queue, the paused ones and the failures of the last 24 hours; the counts
  cover every job whatever the limit. An item: `id`, `state` (`running`, `queued`, `retrying`, `paused`, `failed`),
  `format` (`remux`, `transcode`), `queue_position`?, `media_file_id`, `media_title`, `media_type`, `series_name`?,
  `episode_name`?, `season_number`?, `episode_number`?, `source`, `output` (`container`, `video_codec` and
  `audio_codec`, each a codec or `copy`, `resolution`?, `bitrate_kbps`?, `tone_map_mode`?), `worker`? (`kind`
  `server` or `node`, `node_id`?, `name`), `attempts`, `max_attempts`, `error`?, the instants `created_at`,
  `started_at`?, `failed_at`?, `next_retry_at`?, `paused_at`?, `progress`? (`encoded_seconds`, `duration_seconds`
  with 0 for unknown, `speed` with 0 for not reported, `updated_at`), `progress_unavailable` and `requesters`. A server
  without the queue answers `503 dependency_unavailable` with `Retry-After: 30`. Granary reads the counts and, of the
  items, the id, state, format, titles and numbers, `output.video_codec` and `output.resolution`, the worker and the
  progress; its pause, resume and cancel are not used. Source:
  `silo-server/internal/apiv2/admin_download_preparations.go`.

#### Library administration

Silo Web's `api/v2/libraries.ts`, `pages/AdminLibraries.tsx` and `components/admin/libraries/` use the following
routes under `/api/v2`. All are bound to the original server, administrator and profile. Writes use a single attempt.

- `GET libraries` and `libraries/capabilities` supply the editable rows and feature flags. `libraries/realtime-monitoring`
  and `admin/trickplay/libraries` supply badges. `POST libraries` excludes update-only flags. `PATCH libraries/{id}`
  includes the episode order only when the user changes it. `POST libraries/reorder` sends all IDs and zero-based
  positions. `DELETE libraries/{id}` schedules deletion. `PUT` and `DELETE libraries/{id}/poster` manage the poster.
- `GET admin/filesystem/browse` accepts a path, name prefix and cursor. `GET libraries/provider-defaults` and
  `GET/PUT libraries/{id}/providers` describe complete provider chains. `capabilities/metadata-ai`,
  `capabilities/watch-companion` and `admin/ai/providers` govern the optional controls. A translation starts only
  on an explicit action at `admin/libraries/{id}/metadata-translation`. Its jobs can be listed and cancelled.
- `POST scan` and `scan/cancel` take a library ID. Scan All invokes `admin/tasks/scan_libraries/run`.
  `POST libraries/{id}/refresh-metadata` uses quick or full mode. Read `admin/jobs?kind=library_refresh` for progress
  and `admin/jobs/{id}` for older ongoing jobs off the first page. Use `POST library-jobs/{job_id}/cancel` to stop a cancellable job. Mount checks and guarded cleanup have distinct
  `check-mount` and `confirm-empty-root-cleanup` actions on the library. Temporary job read failures are retried
  on the next poll. Only a 404, 405 or 501 for the list suspends polling until a manual refresh.
- Catalog Health reads `unmatched-items`, `unlinked-episode-files`, `metadata-match-queue`, `roots`, `skipped-roots`
  and `stale-ids` under `libraries/`. It uses first-page totals, opaque cursors and library-scoped queue details and
  retry. Ignore and restore use `PUT/DELETE libraries/unmatched-items/{id}/ignore`. Overrides use `libraries/roots/override`.
  `POST admin/items/{id}/match/search` returns candidates for the current item. Only provider IDs from the chosen
  result are sent to `match/apply`.

### 7.16a Accounts

Admin → Users, as the web's `api/v2/adminUsers.ts` and `accessGroups.ts`. An account's name and address are personal data:
shown, never logged. Source: `silo-server/internal/apiv2/admin_users.go`, `admin_accounts.go`, `admin_access_groups.go`.

- `GET /api/v2/admin/users?limit=200[&cursor=]` → `{ "items": AdminUser[], "page": { "has_more", "next_cursor" } }`, in
  account id order. Granary reads every page, as the web does, and fails the read on a page that does not continue or a
  cursor that repeats; it never uses the `identity` filter, which would put a name or address in the URL. An
  `AdminUser`: `id`, `username`, `email` (empty for none), `role` (`admin`, `user`), `permissions` (given to the account
  itself, such as `marker_edit`, `metadata_curation`), `enabled`, `library_ids` (null takes the group's, `[]` is none),
  `access_group_id` (null for none, always for an admin), the limit overrides (null inherits), `password_login`,
  `password_change_required`, `is_owner`, `break_glass`, `effective_policy`, `created_at`, `updated_at`,
  `last_active_at` (null when never). The viewer is the Owner when its own account in the list says `is_owner`.
- `GET /api/v2/admin/users/capabilities` → `{ "available", "default_profile", "access_groups", "password_reset_link",
  "password_reset_email", "ownership_transfer", "login_sessions", … }`. Not available: Users says so and offers nothing.
- `GET /api/v2/admin/access-groups?limit=200[&cursor=]` → `{ "items": [{ "id", "name", "is_default", "library_ids",
  "max_playback_quality", "max_streams", "max_transcodes", "max_remote_stream_bitrate_kbps",
  "max_local_stream_bitrate_kbps", "max_profiles", "transcode_allowed", "audio_transcode_allowed", "download_allowed",
  "download_transcode_allowed", "requests_allowed", … }], "page" }`, every page read: the group names, the filter, the
  group a new account starts in, and what a grouped account's unset fields resolve to (Create User's "Inherited: …").
- `GET /api/v2/admin/users/policy-defaults` → `{ "admin": PolicyDefaults, "ungrouped": PolicyDefaults }`, each with the
  fields above (`library_ids` null for every library; 0 unlimited; an empty quality none): what an admin's, or an account
  without a group's, unset fields resolve to. Create User names them ("Admin default: Unlimited"); a failed read shows
  "Admin default" without a value. Source: `admin_policy_defaults.go`.
- `GET /api/v2/admin/settings/effective` (7.16b): Users takes `signup.enabled` (the header's badge, Invite Codes' note),
  `download.enabled` and `download.transcode_enabled` (the note beside a new account's downloads), each on only as the
  text `"true"`, as the web's `useAdminServerSettings`. Nothing else of the answer is kept or logged; a failed read
  shows neither badge nor note.
- `POST /api/v2/admin/users` with `{ "username", "email", "password", "require_password_change"?, "role",
  "permissions", "create_default_profile", "access_group_id"?, and the policy overrides? }` → `201 { "id" }`. Left out,
  the group is the server's default one; an admin stays ungrouped. The overrides are those of the web's Create User
  (`policyCreateFields`): `library_ids`, `max_playback_quality` (`""` any, `"1080p"`, `"2160p"`), `max_streams`,
  `max_transcodes`, `max_remote_stream_bitrate_kbps`, `max_local_stream_bitrate_kbps` (0 unlimited), `max_profiles` (1
  or more), `transcode_allowed`, `audio_transcode_allowed`, `download_allowed`, `download_transcode_allowed`,
  `requests_allowed`; one left on its default is left out and inherits, and 0, `""` and `[]` are sent as overrides. 409
  `conflict`: the username or email is taken; 501 `capability_unsupported`: the server cannot make the profile with the
  account. Only the Owner may create an admin (403 otherwise).
- `GET /api/v2/admin/users/{id}` → `AdminUser` with its `ETag`. `PUT` and `DELETE` on it take that `If-Match` and answer
  204; 412 means another administrator changed it since, and Granary reads it again (never overwrites). The `PUT` body
  holds only what changes: a member left out stays, `null` on `access_group_id` or `library_ids` means no group and the
  group's libraries, and `null` on any other member is refused. Deleting, demoting or disabling the last usable
  break-glass admin while password sign-in is off is 409 `break_glass_required`.
- `POST /api/v2/admin/users/{id}/password-reset` with `{ "delivery": "email" | "link" }` → `201 { "delivery",
  "delivery_status" ("sent", "failed_or_unknown", "not_requested"), "reset_url"? (link only), "expires_at" }`. The
  `reset_url` is a bearer credential with its token in the fragment: shown once to the administrator, never logged or
  kept. 409 for a disabled account or one a sign-in provider manages; `capability_not_configured` without email or the
  public URL (the capabilities `password_reset_email` and `password_reset_link` say so first). A temporary password
  goes through the `PUT` above with `{ "password", "require_password_change"? }`.
- `POST /api/v2/admin/users/{id}/transfer-ownership` → 204: only the Owner, to another enabled admin; it stays an admin.
- `GET /api/v2/admin/users/{id}/login-sessions?limit=50[&cursor=]` → a page of the account's
  live sign-ins in the shape of `GET /api/v2/auth/sessions` (above); `DELETE …/login-sessions/{session_id}` → 204; `DELETE …/login-sessions` → `{ "revoked" }`. Offered where
  the capabilities say `login_sessions`. Source: `admin_login_sessions.go`.
- `GET /api/v2/libraries` gives an account's page the libraries to choose from.
- A failed action is worded by its status, as a load is (401/403 refused, 404 gone, 429/503 busy, no answer
  unreachable); anything else in the web's words for the action ("Could not save user.").

### 7.16b Invitations

Admin → Users → Invitations, as the web's `api/v2/invitations.ts`. An invitation's address, note and inviter are personal
data: shown, never logged. Source: `silo-server/internal/apiv2/invitations.go`. No invitation carries a version: none of
these writes takes `If-Match`, and none is retried.

- `GET /api/v2/admin/invitations/capabilities` → `{ "state" ("available" where invitations work), "default_profile",
  "profileless", "email_delivery" }`. Not available: the tab says so and reads nothing else.
- `GET /api/v2/admin/settings/effective` → the administrator settings as `{ key: value }`, secrets left out. Granary
  takes `server.public_url` only, as the web's tab does: empty, Invite someone and the new links wait. The rest of the
  answer is neither kept nor logged, and a failed read blocks nothing.
- `GET /api/v2/admin/invitations?limit=50[&cursor=]` → `{ "items": AdminInvitation[], "page": { "has_more",
  "next_cursor" } }`, newest first. A page that says there is more without a new cursor, or less with one, or a cursor
  named before, fails the read, as the web's. An `AdminInvitation`: `id`, `email` (empty for a pending link invitation),
  `delivery` (`link`, `email_sent`, `email_unconfirmed`, or `unknown` for one made before delivery was recorded), `role`,
  `access_group_id`, `library_ids`, `create_profile`, `show_tour`, `note`, `invited_by`, `invited_by_name`, `status`
  (`pending`, `accepted`, `revoked`, `expired`), `expires_at`, `created_at`.
- `POST /api/v2/admin/invitations` with `{ "delivery": "link" | "email", "email"? (an email's only), "role",
  "access_group_id"? (left out for the default group, and for an admin), "library_ids"? (left out to take the group's),
  "create_profile", "show_tour", "note"? }` → `201 InvitationDelivery`: `{ "invitation", "claim_url", "delivery_status"
  ("sent", "not_configured", "failed_or_unknown", "not_requested") }`. An answer without its invitation's id, its link or
  a known status fails, as the web's: it may still have made one. Only the Owner may invite an admin (403 otherwise);
  `capability_not_configured` without the public URL.
- `POST /api/v2/admin/invitations/{id}/resend` with `{ "delivery": "link" | "email" }` → `InvitationDelivery`: a new link
  for a pending or expired invitation; the old one stops working. `link` emails nothing and keeps an emailed
  invitation's address. Only the Owner resends an admin's invitation.
- `DELETE /api/v2/admin/invitations/{id}` → 204: the pending invitation's link stops working.
- `claim_url` is a bearer credential: shown once to the administrator who made it, copied only on request (off the
  clipboard's history), never logged or kept; the dialog forgets it when it closes. A create, resend or revoke that fails
  may still have happened, so the history is read again before another; failures are worded by their status, as 7.16a's.

### 7.16c Invite codes

Admin → Users → Invite Codes, as the web's `hooks/queries/admin/inviteCodes.ts`. A code is a secret anyone may sign up with
while public signups are on: shown and copied (off the clipboard's history), never logged. Source:
`silo-server/internal/apiv2/admin_invite_codes.go`. No code carries a version: none of these writes takes `If-Match`, and
none is retried.

- `GET /api/v2/admin/invite-codes?limit=50[&cursor=]` → `{ "items": AdminInviteCode[], "page": { "has_more", "next_cursor" }
  }`, newest first; Load more reads the next page. A page that says there is more without a new cursor fails the read. An
  `AdminInviteCode`: `id`, `code`, `label` (empty for none), `max_uses`, `use_count`, `created_by`, `enabled`,
  `created_at`, `updated_at`.
- `POST /api/v2/admin/invite-codes` with `{ "code", "label", "max_uses" }` → `201 AdminInviteCode`. The code is chosen by
  the client (16 characters, upper case, as the web's), the label sent even when empty (`null` is refused), `max_uses` 1 or
  more. 409 `conflict`: the code exists with other settings.
- `PUT /api/v2/admin/invite-codes/{id}` with `{ "enabled" }` → 204: a row's switch.
- `POST /api/v2/admin/invite-codes/{id}/top-up` with `{ "additional_uses" }` → `AdminInviteCode`. Not retryable: one that
  fails may still have counted, so the list is read again either way.
- `DELETE /api/v2/admin/invite-codes/{id}` → 204, asked first.
- After each write the first page is read again, as the web's list is; failures are worded by their status, as 7.16a's.

### 7.16d Media request queue

Admin → Requests follows Silo web's `api/v2/adminRequests.ts`. All routes below are relative to
`/api/v2/admin/requests` and use the account and profile that opened the page.

- `GET /capabilities` gates the queue on `available`, `allowed` and state `available`.
- `GET /counts` supplies the totals for `needs_approval`, `in_progress`, `failed` and `done`. The unfiltered totals
  determine the initial view. A server without totals starts on Needs approval.
- `GET` on the queue itself takes `view`, optional `q`, `media_type`, `requested_by_user_id`, `limit=25` and the
  opaque `cursor`. It returns the viewer request model, including source, download, seasons and delivery targets.
  A stale cursor restarts the same listing once. `GET /{id}/events` supplies the history shown in the detail dialog.
- `POST /{id}/approve` and `POST /{id}/retry` send `{}`. `POST /{id}/decline` and `POST /{id}/cancel` send the
  optional trimmed `reason`. The response is a media request. After a decision or a conflict, read the queue
  again. Only pending, active requests can be approved or declined. Failed requests can be retried or closed.
  Approved, active requests can be cancelled if there are no targets or every target failed.

### 7.17 A profile's own collections, made and changed

Only the profile that made a collection (`creator_profile_id`) changes it; the others it is shared with read it.
Writes to a collection and to its titles' order carry the version they were read at (`If-Match`, the `ETag` of the
read): a missing one answers 428, one changed since 412, after which the client reads again.

- `GET /api/v2/collections/capabilities` → `artwork` (absent counts as yes), `poster_collages`, `item_reorder`, ….
- `GET /api/v2/collections/{id}` → `PersonalCollection` with an `ETag`; it carries no poster (the list does).
  `PersonalCollection` adds `description`, `include_in_server_collections` (on the Collections tab) and
  `display_query_definition` ("Show only": `{ match: "all", groups: [{ match: "all", rules: [{ field: "watched", op: "is",
  value: true|false }, { field: "type", op: "is", value: "movie"|"series" }] }] }`, no group for everything).
- `POST /api/v2/collections` `{ name, description, is_shared, include_in_server_collections, display_query_definition?,
  collection_type: "manual" }` → `201` `PersonalCollection`; not repeatable. `PATCH /api/v2/collections/{id}` with every
  one of those fields (an empty fragment `{ match: "all", groups: [] }` clears Show only) → `200` with the new `ETag`.
  `DELETE /api/v2/collections/{id}` → `204`.
- Titles of a manual collection: `GET …/{id}/items?limit=200[&cursor=]` → `{ items: [{ media_item_id, position, title? }],
  page }`; `PUT …/{id}/items/{item_id}` `{ position }` → `204` (stored as given, others not moved; one already in it
  stays); `DELETE …/{id}/items/{item_id}` → `204`. Neither takes a version. Cards for them come from
  `GET /api/v2/catalog?source=user_collection&collection_id=`.
- Order: `GET …/{id}/items/order` → `{ ordered_ids, has_more }` with its own `ETag` (`has_more` above 200 titles: no
  reordering); `PUT …/{id}/items/order` `{ ordered_ids }` (every title) with `If-Match` → `200` and the new `ETag`.
- `GET /api/v2/collections?contains_item=<content_id>`: the profile's own manual collections carry `contains`.
- Poster (while `artwork`): only the list carries it (`poster_url`, `poster_is_collage` for the server's collage of the
  titles, which `poster_collages` offers). `PUT …/{id}/poster`, multipart with `poster` (a JPEG, PNG or WebP file of
  10 MB at most, its part's `Content-Type` naming it) or `source_url` (a public http(s) address the server fetches) →
  `200` `PersonalCollection`; `DELETE …/{id}/image?type=poster` → `204`. Neither takes a version. A new collection
  takes a link as `poster_source_url` in its `POST`; a file goes after it. After a save without a poster of its own
  the list is read every 3 s for up to 15 s until the collage shows.
- Smart collections: `collection_type: "smart"` with `query_definition` and `sort_config` on `POST` and `PATCH` (no
  `display_query_definition`). `query_definition` is `{ library_ids: number[] (none: every library the profile sees),
  media_scope? (movie, series, episode, video, audiobook, ebook, manga), match: "all"|"any" (how groups combine),
  groups: [{ match, rules: [{ field, op, value, … }] }], sort: { field, order }, limit? }`; a rule's `value` is text, a
  number, true/false, or a two-item range, and members a client does not know are sent back untouched. A stored
  `limit` of 10000000 (or none) means no limit. `sort_config` is sent back as stored; a `field` and `order` in it are a
  saved default sort that wins over the rules' order, and changing the order clears them (other members stay).
  `POST /api/v2/collections/preview` `{ query_definition, limit }` → `{ items: [{ content_id, title, type, poster_url? }],
  total }`: the first titles the rules match (the web asks for 24, 300 ms after the rules stop changing). Which newer
  rule fields the server takes comes from `GET /api/v2/catalog/search/capabilities` (`extended_query_rules`,
  `show_title_rules`); facet and language values from `GET /api/v2/catalog/filters?source=query`; people from
  `GET /api/v2/catalog/people?q=` (a person rule stores the name).

### 7.18 Movie box sets

A movie or mixed library with `box_sets_enabled` gathers the movies TMDB lists in one collection (a trilogy, a
franchise) into a box set of at least its `box_set_min_movies` (2 to 10) movies the viewer can see; library browse never
groups them (`silo-server/docs/catalog-api.md`, "Movie box sets"; `internal/apiv2/catalog_box_sets.go`). A box set
(`CatalogBoxSet`): `id` (the TMDB collection's, a string), `library_id` (a string), `title` (TMDB's name, a trailing
"Collection" written "Box Set"), `overview?`, `poster_url?`, `poster_thumbhash?`, `backdrop_url?`, `backdrop_thumbhash?`
(cached like item artwork, or TMDB's own URL until the server caches it), `movie_count`, `played_count`, `first_year?`,
`last_year?`. A server without box sets answers these reads 404.

- `GET /api/v2/catalog/items/{id}/box-set[?library_id=]` (`getCatalogItemBoxSet`, image params) → `{ "box_set"?:
  CatalogBoxSetDetail }`: the box set a movie's page shows, from `library_id` or the first of the movie's libraries with
  box sets on. `box_set` is absent (`{}`, a 200) when the movie is in none the viewer sees, and for a series; 404 for an
  id that is missing, hidden or not a catalog title. Granary asks only while one of the profile's libraries has
  `box_sets_enabled`, as the web's `useItemBoxSet` does, so a server with box sets off is not asked on every movie page.
  `BoxSetLibraries` reads `GET /api/v2/user/libraries` (the server's list, as the web's `useAvailableUserLibraries`: a
  library the profile hid from its sidebar still counts) once per server and profile for every page that asks meanwhile,
  and keeps the answer five minutes (the web's staleTime) unless the session changes or the answer came while another
  profile acted. A read gives up after 30 s; any failure asks nothing and is not kept. It asks without `library_id`, since its title route carries none: the server then takes the
  first of the movie's libraries with box sets on, while the web passes the library the movie is being viewed in. A 404
  or any failure only leaves the row out, unlogged for a 404.
- `GET /api/v2/catalog/box-sets/{id}?library_id=` (`getCatalogBoxSet`, `library_id` required, image params) →
  `CatalogBoxSetDetail`: the box set and `items`, its movies in that library the viewer can see as `CatalogItem` cards, in
  collection (release) order. 404 when the library has box sets off or the viewer sees too few of its movies: the
  page says so in the web's words.
- `GET /api/v2/catalog/box-sets?q=&limit=1..20[&library_id=]` (`searchCatalogBoxSets`, no image params) → `{ "items":
  CatalogBoxSet[] }`, never null: the box sets of libraries with `box_sets_in_search` whose name holds every word of `q`,
  or two or more of whose movies' titles do, best match first. Search asks with `limit=5`, as the web does, only while
  `GET /api/v2/catalog/search/capabilities` says `box_sets: true` (as the Apple app checks; the web checks the libraries'
  `box_sets_enabled` instead) and not for Series, beside the people and titles; a failure, or an answer slower than
  1.5 s (Android's grace), shows none rather than holding the titles.

### 7.18a Collections on a title's page

`GET /api/v2/catalog/items/{id}/collections[?library_id=]` (`listCatalogItemCollections`, image params) →
`{ "items": SectionCollectionCard[], "preview_items": CatalogItem[] }`, both never null (`silo-server/docs/catalog-api.md`,
"Collections on a title's page"; `internal/apiv2/catalog_item_collections.go`): the visible manual and synced collections,
server and personal, that store the title and that the viewer may see, server collections first, then personal ones,
each group by title. Smart collections are not listed, nor the synced copy of the box set the page shows (`library_id`
picks that box set as 7.18 does; Granary sends none, its title route carries no library). When `items` holds exactly
one collection, `preview_items` has up to six of its other titles in the collection's order; else it is empty. 404 for
an id that is missing, hidden or not a catalog title.

A `SectionCollectionCard`: `id`, `source` (`library` for a server collection, `user` for a personal one), `title`,
`poster_url` (presigned, empty when none), `poster_thumbhash?`, `poster_is_collage`, `item_count` (the titles the
acting profile sees), `library_id?` (a server collection's: a library the viewer can open that holds it), and
`creator_profile_id?` (a personal collection's maker). A card with an empty `id` is left out.

Granary asks, as Silo's apps do (silo-android cb2c32d8a, silo-apple fd83eb46), only on a movie's or series' page and
only when `GET /api/v2/catalog/search/capabilities` says `item_collections: true`, read on each load. A server
collection opens as `library_collection` in its `library_id`, a personal one as `user_collection`; another profile's
shared collection is named by its owner from `GET /api/v2/profiles`, read only when the row has one. A failure of the
capabilities or of the list leaves the row out on the first read; a reread (after Add to a collection) that fails keeps
it.

### 7.19 Theme music

A movie, series or season can own local theme audio (`theme.mp3` and the like, or a `theme-music/` folder;
`silo-server/docs/catalog-api.md`, "Local theme songs, V2"). The item detail names the set to play (`themes`, 7.6); Granary
plays its first theme, as the web's `useThemeMusic.ts` and the apps do (docs/architecture.md, Theme music).

- `GET /api/v2/catalog/themes/capabilities` (profile) → `{ state: available|disabled|not_configured|unsupported, allowed,
  delivery, transcode, cluster_routing, grant_lifetime_seconds, revision }`. Themes play only while `state` is `available`
  and `allowed` is not `false`; a `404` is a server that predates themes. `delivery: routed` lets a grant name a proxy
  node's origin; with `local_direct_play` (or none) the audio comes from the server's own origin only
  (`silo-server/internal/apiv2/theme_songs.go`). The answer stands 60 s, as the web's query keeps it; a failed read
  changes nothing and is asked again with the next page.
- `POST /api/v2/catalog/items/{owner_id}/themes/{theme_id}/playback` (profile) with `{ "accepted_formats": [{ container,
  audio_codec }] }` → `{ url, expires_at, delivery: original|converted, content_type }`. Granary lists what Windows' media
  player plays without extensions: `mp3/mp3`, `mp4/aac`, `m4a/aac`, `m4a/alac`, `aac/aac`, `flac/flac`, `wav/pcm`; the
  server sends the original when it matches and otherwise converts it to AAC in audio-only MP4 (`converted`), or answers
  `406` when it cannot. A grant answered after the profile changed is dropped.
- `url` is a short-lived credential: relative to the server, or, only while the capability says `routed`, absolute on a
  proxy node's origin (on the node, `/stream/theme/{token}`; `PlaybackUrl.ResolveTheme`, `ThemeOrigins`). A node is taken as
  a video stream's is (9.1, `authorized_media_origins_v1`):
  - Always: HTTPS, or HTTP beside an HTTP server (never HTTP beside an HTTPS one, as for a video node), no user info, no
    fragment, and never this machine, a link-local, multicast or
    unspecified address, however it is written: with the root's trailing dot (`127.0.0.1.`, `localhost.`), as `localhost`
    or a name under it, as a single number, or inside an IPv6 address (IPv4-mapped, IPv4-compatible, 6to4 `2002::/16`,
    NAT64 `64:ff9b::/96`), which counts as the IPv4 address it carries (`NetworkAddresses`).
  - While the server's playback capabilities (`GET /api/v2/playback/capabilities`, read with the themes capability when it
    says `routed`) offer `authorized_media_origins_v1`, the server vouches for the nodes it names, as for video: any
    other address is taken, a private one included. The server names no list of its origins; the offer is the check, as
    it is for a video attempt.
  - Otherwise, or when that read fails: a public address or a host name is taken (a name is not looked up), and a
    private (RFC 1918), shared (100.64/10) or unique-local node only while the server's own address is on a private
    network too (such an address, one label, `.local`, `.lan`, `.internal`, `.home.arpa`): a proxy at `192.168.1.20` beside
    a server at `192.168.1.10` plays, the same address named by a server on the internet does not.
  - At the socket: a node's name could resolve anywhere (a rebinding, a wildcard DNS name), so the same rule is applied
    again to the addresses it resolves to (`ThemeAudioDownloader.CreateHandler`, its `ConnectCallback`; the decision rides
    on the request, `ThemeNode`): those it does not take are dropped, IPv6 forms carrying an IPv4 address included, and the
    connection goes to one that is left, or the fetch fails. TLS still checks the node's name. A node is fetched on a
    client of its own (`theme-audio-node`) that never takes the system's proxy, which would look the name up out of
    sight: it goes direct, so its theme plays behind a proxy too. The server's own origin is fetched on the `theme-audio`
    client, which keeps the system's proxy as every other request to the server, and is not checked so: it connects as it
    resolves, wherever the server runs, on this PC (`http://localhost:8096`) or on the LAN. The rule
    runs as a connection opens, so the handler keeps none for a later request (`PooledConnectionLifetime` and
    `PooledConnectionIdleTimeout` zero; either alone stops the reuse in .NET 10): each download opens its own, and a
    node's connection checked under one server's rule never serves a request made under another's.

  Anything else is refused unsent. Granary fetches it whole (`ThemeAudioDownloader`: no
  credentials, cookies or redirects, the body as sent, 60 s, at most 32 MB, as the Apple app reads a converted theme), on a
  client that logs nothing, and hands only the bytes to the player. It never logs or keeps the URL; a failure is logged by
  its status or kind alone.
- A converted theme has no length and no byte ranges: to loop, it is played again from a new grant; an original loops in
  place. What a new grant might get past is tried once more with one: a grant or download lost to the network, a server
  error or busy answer (5xx, 408, 429) or a timeout, and audio that fails or cannot be played; a theme that plays earns
  that try back.
  What would come back the same is not: a refused grant (403, 404, 406 and the like), a download refused (4xx), an
  address Granary does not fetch, an answer that is no theme (empty, too large, unreadable), and a grant answered after
  the profile changed. The page keeps such a theme chosen, so showing it again does not ask once more.

### 7.20 Reporting issues with titles

`silo-server/docs/issues-api.md` and `internal/apiv2/issues.go`, `admin_issues.go` at 117e792b. A profile owns its
reports. An administrator sees the issue those reports concern, with its own id, permissions and timeline.

- `GET /api/v2/issues/status` (profile-scoped) → `{ "state": "available"|"disabled", "allowed", "categories": [...],
  "comments_supported", "shared_with_tracker" }`. "Report an issue" shows only while `state` is `available` and
  `allowed`. `categories` come in display order (`video`, `audio`, `subtitles`, `metadata`, `version`, `other`); one
  Granary does not know reads as `other`. `shared_with_tracker` says new issues also go to an outside tracker with the
  reporter's words and profile name, which the dialog then says. An older server answers 404 and one with reporting
  turned off `409 capability_disabled`. Both hide the feature. Granary keeps the answer five minutes per server,
  account and profile. Each opening of the dialog reads it again. The audience and the send button wait for that read.
- `POST /api/v2/issues` as the profile the dialog was opened for, with
  `{ "submission_id", "target": { "kind": "movie"|"series"|"season"|"episode", "content_id" }, "category",
  "description"?, "media_file_id"?, "position_ms"?, "playback_session_id"?, "client_observations"? }` → 201 with
  the report the server made. Granary reads its `id`, `issue_id`, `status` and `category`.
  `submission_id` is a new UUID per report and stays the same when the same
  report is sent again after a failure (the server then answers with the report the first try made); a changed report
  gets a new one. `description` is at most 2000 characters, required for `other`, left out when blank.
  A title page sends `media_file_id` for one version picked among two or more and leaves it out for all versions.
  The player sends the playing file's id even for a single version, the title's position in milliseconds (rounded,
  at least zero) and the playback session id (up to 128 characters). The server uses the session to attach the playback
  details for administrators. It rejects a session that belongs to another viewer with 422. The player alone also
  sends `client_observations` with `decode_engine` ("libmpv"), `subtitle_delay_ms` for a nonzero delay within ±600000 ms
  and `dropped_frames` when mpv gives a count (zero included). All come from the moment the viewer opened the form.

  Refusals, as the web words them: 404 the title is no longer the viewer's; `409 capability_disabled` reporting is off
  (the entry then goes); 429 with `Retry-After` the daily limit of 100 writes or throttling ("try again later"); 429
  without it the limit of 20 open reports. There is no problem code for the daily limit: `Retry-After` tells them
  apart. A create is never retried by itself.

**The viewer's reports** use the same `available` and `allowed` check. All reads and writes for an open page are
bound to its server, account and profile. Disabled reporting (including `409 capability_disabled`) hides the inbox.

- `GET /api/v2/issues?limit=25[&status=][&cursor=]` returns `items` and `page` (`has_more`, `next_cursor`). Omitting
  `status` means all. The other filters are `open`, `resolved` and `dismissed`.
- `GET /api/v2/issues/{id}` returns this profile's report with its target, category, version, position, description,
  playback attachment flag, dates, status, resolution note and visible `activity`. A `receipt` for a title no longer
  accessible shows only the category, dates and status. Withdrawal remains possible.
- `POST /api/v2/issues/{id}/comments` sends `{ "body", "tracker_disclosure_shown"? }` when `comments_supported`.
  The flag is true only after showing the disclosure for that report's `comments_shared_with_tracker`. Otherwise it is
  omitted. The server returns the comment. The page reads the report again.
- `POST /api/v2/issues/{id}/resolve` and `POST /api/v2/issues/{id}/reopen` return the updated report. A fix for one
  viewer can leave the issue open for others. A conflicting open issue answers 409 on reopen. A write limit answers
  429. `DELETE /api/v2/issues/{id}` withdraws this report after confirmation.

**The administrator's queue** requires an acting administrator. The profile's ability to file reports is separate.

- `GET /api/v2/admin/issues/counts` returns `open`, `resolved`, `dismissed` and `enabled`. With reporting switched off
  administrators can still handle existing issues, as in the web's `IssueQueue.tsx`. A missing or forbidden endpoint
  leaves the menu entry hidden.
- `GET /api/v2/admin/issues?status=open|resolved|dismissed[&category=][&q=]&limit=25[&cursor=]` returns a page of
  issues with their poster, `report_count`, `latest_description` and tracker state. `GET /api/v2/admin/issues/{id}`
  also returns the reports, playback context and client observations, file or folder paths, activity with its
  audience and relay state, and tracker details. Only HTTP(S) tracker links without user information can open.
- `POST /api/v2/admin/issues/{id}/replies` sends `{ "body", "report_id"? }`. Omitting `report_id` addresses every
  reporter. `POST /api/v2/admin/issues/{id}/forward` retries a failed or unsupported tracker submission on an open issue.
- `PATCH /api/v2/admin/issues/{id}` sends `{ "status", "note"? }`. The optional note accompanies a resolution or
  dismissal. Reopening sends `open`. Both this change and a confirmed `DELETE /api/v2/admin/issues/{id}` require
  `If-Match` with the detail response's `ETag`. A 412 triggers a fresh read and leaves the decision to the administrator.
  Replies, comments and notes are limited to 2000 characters.

### 7.21 Live TV

`silo-server/docs/tv-api.md`; the shapes and the examples Granary's tests use are the server's `contracts/api/v2/fixtures/
tv_*.json`. Every call carries the profile headers. While the server's TV is off, each of them but the capability answers
409 `capability_disabled`; Granary then reads the capability again and says that there is no Live TV. A server from before
Live TV answers 404.

- `GET /api/v2/tv/capabilities` → `{ "state": "available" | "disabled" | "not_configured" | "unsupported", "allowed",
  "supported_modes": ["scheduled", "live"], "timeshift_window_seconds", "home_rows", … }`. The profile has Live TV when the
  state is `available` and `allowed` is true. Read on sign-in and profile switch, and again when the events stream says that
  the programs changed (12).
- `GET /api/v2/tv/on-now[?collection_id=][&favorites_only=true][&group=][&program_kind=][&q=][&uncollected=true]
  [&offset= | &around= | &from_number=]&limit=1..100` with the image widths (7.10) → `{ "items": OnNow[], "page",
  "lineup_revision", "server_time", "timezone", "utc_offsets", "position": { "offset", "total" }, "search_revision"?,
  "search_partial"? }`, in the lineup's order.
  `OnNow` is `{ "channel", "now"?, "reason"?, "next"?, "upcoming"? }`; `now` and `next` are `{ "program", "summary"? }`, and
  `reason` says why there is no `now`. `channel_id=…&upcoming=0..5` reads one channel with the programs that follow, also
  a channel no list has.
  - `channel`: `id`, `number`, `name`, `mode` (`scheduled`: made of the library's titles; `live`: a stream), `color` (one
    of the server's names), `logo_url`, `logo_tone`, `group`, `favorite`, `listed`, `unplayable`, and in a search `matched
    { "by": "channel" | "program" | "upcoming", "program_title", "program_start_at", … }`.
  - `program`: `id`, `start_at`, `end_at`, `title`, `subtitle`, `season_number`, `episode_number`, `year`, `kind`,
    `categories`, `rating`, `star_rating`, `is_live`, `is_new`, `is_premiere`, `image_url`, `media_item_id`, and
    `listing: "none"` for time its guide has nothing for. `summary` is the library's title: `type`, `title`,
    `series_title`, `runtime`, `genres`, `content_rating`, an `overview` cut to about 280 characters, and its pictures.
  - `server_time` is the clock "on now" is told by: Granary keeps the difference to this PC's (`LiveTvClock`). Pages are
    asked for by `offset`, since cursors last five minutes only. Another `lineup_revision` than the one held means that the
    profile's channels changed.
  - `around=<channel id>` answers the page with that channel in its middle, and 404 when the list has not got it;
    `from_number=5.1` the page from the first channel with that number or a higher one, not together with `collection_id` or
    `q`. Only one of the three places can be named. `position.offset` says where the page starts, and the server may cut
    one short. Pages belong together only with the same `lineup_revision` and, in a search, the same `search_revision`: the
    player's channel list (`ChannelListWindow`) reads its rows again otherwise.
  - `q` takes 200 characters and finds a channel by its name and number, by what it shows and by what it shows in the next
    24 hours. `search_partial` says that the index is still being built. Words the server cannot search for are refused with
    `validation_failed`.
- `GET /api/v2/tv/guide?start=&end=&include=summary[&offset= | &cursor=]&limit=1..50` with the filters of `on-now` but
  `uncollected`, and the image widths → `{ "items": [{ "channel", "cells": [{ "start_at", "end_at", "status", "program"?,
  "block"? }] }], "summaries"?, "start", "end", "page", "position", "lineup_revision", "server_time", "search_revision"?,
  "search_partial"? }`: what a stretch of the lineup shows in that time. `program_kind` keeps the channels whose program on
  now is of that kind, whatever time is asked for.
  - `status` is `program`, `block` (a run of short programs as one entry, `{ "start_at", "end_at", "program_count" }`) or
    `unavailable`. A cell is cut to the time asked for; its program has its own times. `summaries` has the library's titles by
    `media_item_id`.
  - A large answer comes short: fewer channels, which its cursor goes on with, or an earlier `end`, from where the same channels
    are asked for again (`GuideBlocks`). All answers of a block must have one `lineup_revision` and `search_revision`.
  `GET /api/v2/tv/channels?around={id}&limit=1` with the same filters says in `position.offset` which row a channel is.
- `GET /api/v2/tv/channels` takes the same filters, without programs. Granary asks for `limit=1` and reads
  `position.total`: how many channels the profile has, and how many are favorites.
- `GET /api/v2/tv/collections[?include_hidden=true]` → `{ "items": [{ "id", "name", "channel_ids", "channel_count",
  "hidden" }], "lineup_revision", "uncollected_count" }`. `GET /api/v2/tv/groups?limit=1000[&cursor=]` → `{ "items":
  [{ "name", "channel_count" }], "page", … }`: a source's own names for sets of its channels, which can be thousands.
- `GET /api/v2/tv/programs/{id}` → the program with `description` and `credits [{ "role", "name" }]`, which no list carries.
- `GET /api/v2/tv/home-rows` → `{ "items": [{ "id", "title"?, "source", "collection_id"?, "group"?, "item_limit", "after"?,
  … }] }`: the profile's On Now rows on Home, asked for only where the capability has `home_rows`. `source` is `favorites`,
  `collection` or `group`; the row's cards are `on-now` with that filter and the row's limit. `after` is the `id` of the Home section (7.1) the
  row follows; without one, or with one that is no row on Home, the row stands at the top. Rows with the same place keep their
  order. Read with Home, and when the lineup changes. Editing them is 7.1.1.
- `PUT` / `DELETE /api/v2/tv/favorites/{channel_id}` and `/api/v2/tv/hidden-collections/{collection_id}` → `204`. Hiding is
  the profile's own mark on its lists; what it may watch stays the same.
- `logo_url` of a live channel (`/api/v2/tv/channel-logos/…`) and a program's `image_url` (`/api/v2/tv/program-images/…`)
  are fetched by the server itself: they take the drawn width as `w` (a program's 320, 640 or 1280) and may answer 503 while
  the server still fetches them. Granary tries again after 3, 6 and 12 seconds.
- The profile's setting `tv.timezone` (6) is the IANA zone the times are shown in. Its default, `UTC`, is nobody's choice:
  while `source` is `default`, Granary shows this PC's zone, as the web does the browser's.

**Watching a channel** (`LiveTv/Watch`, `ViewModels/LiveTv/ChannelWatchViewModel*.cs`):

- `POST /api/v2/tv/channels/{id}/tune` (no body) → what to play now, by `status`:
  - `on_air`: a scheduled channel. `file_id`, `media_item_id`, `start_position_seconds` at `server_time`, `slot_end_at`,
    `program`. It plays with an ordinary `POST /playback/start` (8.4) for that `file_id`, at `start_position_seconds` plus the
    time since, with `"origin": "tv"` and `"progress_persistence": "client"`: nothing of it reaches the profile's history.
    `origin` without the other is refused with `422`. Tuned again at `slot_end_at`. `allow_alternate_versions` is left out, so the
    server may play another version of the title when this PC cannot take the one asked for. Every version ends with the slot: in one
    of another length the channel is that much further on or back, by the two files' `duration_seconds` in the watch detail, and a shorter
    one that would have to begin later starts at 0 and stays that far ahead. A replan that changes the version moves the
    position the same way: the new stream starts at the plan's `player_start_seconds`, not where the last version was. A new
    attempt names `file_id` again, with the position it has in that file.
  - `session_required`: a live channel, with its `program` when the guide has one. It needs a session (below).
  - `unavailable`: nothing is on; `retry_after_seconds` says when to ask again.
  - `404`: the channel is not in the profile's lineup.
- `GET /api/v2/tv/channels?around={id}&limit=` → a stretch of the lineup around a channel, for channel up and down; `404` for a
  channel no list has. `?offset=&limit=1` reads its first and its last channel.
- `POST /api/v2/tv/channels/{id}/session` `{ "installation_id", "player_instance_id", "attempt_id", "client_capabilities",
  "replace_session_id"? }` → `201` a session. The body is strict. `player_instance_id` is one per player, `attempt_id` one per
  start: a start whose answer was lost is sent again unchanged. `replace_session_id` names the session with the picture, which
  ends once the new one is ready, so a source with one stream can change channel. `client_capabilities` says that the player
  takes the source's own HEVC, only while the capability has `live_hevc` and the GPU decodes 10-bit HEVC; otherwise it is empty.
  Granary asks for neither `direct` nor `quick_start`.
  - Refusals by problem type: `tv_stream_limit_reached` (its error's code says which limit), `tv_unsupported_source`,
    `tv_source_refused`, `tv_stream_stopped`, `permission_denied`, `capability_disabled`, and `dependency_unavailable`, which is
    tried again after 5, 15, 30 and 60 seconds, or later when `Retry-After` says so, for ten minutes.
- `GET /api/v2/tv/sessions/{id}` → `{ "id", "channel_id", "state": "starting" | "ready" | "reconnecting" | "ended",
  "master_url", "heartbeat_interval_seconds", "timeshift_window_seconds", "window_start"?, "live_offset_seconds"?, "playback"?,
  "refusal"?, "end_reason"? }`. Read every second while it starts, for 45 seconds at most.
- `POST /api/v2/tv/sessions/{id}/heartbeat` `{ "is_paused" }` every `heartbeat_interval_seconds`; `410 tv_session_ended` once
  it is over. With `live_stall_reports` it also carries `stall_count` and `stalled_ms`. `DELETE /api/v2/tv/sessions/{id}` stops
  it, which frees its stream.
- `master_url` is an HLS playlist whose path is itself the right to the stream: no header goes along, it is only taken from the
  signed-in server's own address, mpv gets a loopback address without it, and no log line has it.
- `tv.last_channel` (`profile_device`) is the channel watched last on this PC, saved after five seconds on it. The server keeps
  the id unchecked: when it is gone, the first channel takes its place.
- A scheduled channel can carry `on_screen_logo` with `on_screen_logo_url`: `{ "enabled", "corner": "top_left" | "top_right" |
  "bottom_left" | "bottom_right", "anchor": "picture" | "screen", "style": "color" | "white", "width_percent",
  "margin_x_percent", "margin_y_percent", "opacity_percent", "every_seconds", "show_seconds", "avoid_credits",
  "show_on_tune" }`. The player draws it (`ScreenLogos`); it is never in the stream. Each period of `every_seconds`, counted in
  the file, has one showing of `show_seconds`; 0 keeps the logo up. Granary draws none for a value it does not know, and none
  while `tv.on_screen_logos` (6) is off or could not be read.

### 7.22 Plugins' pages

`silo-server/docs/architecture/plugin-content.md` and the web's `components/AppSidebar.tsx`, `lib/pluginRouteHref.ts` and
`lib/buildPluginHref.ts` (Silo 878cd81). The sidebar's Apps; docs/architecture.md, "Plugin apps". The plugins' settings and
their pages for administrators are not used.

- `GET /api/v2/settings/plugins` (profile-scoped) → `{ "items": [{ "id", "plugin_id", "category"?, "routes": [{ "id", "path",
  "navigable", "navigation_label", "navigation_kind": "user"|"admin", … }], … }] }`, the enabled plugins. A route with
  `navigable` and the kind `user` is an app: its name is `navigation_label`, else the plugin's id. `category` is a path
  ("Tools/Utilities"), whose first part groups the apps once there are two or more; a plugin without one counts as
  "Other", last. Granary reads it again after 30 s, as the web does. A server without the call answers 404: no apps.
- `POST /api/v2/auth/plugin-launch` (no body, as the profile the page was opened for) → `{ "expires_in": 300 }` with
  `Set-Cookie: silo_plugin_access=…; Path=/api/v2/plugin-content; HttpOnly; SameSite=Lax`, and `Secure` over https. The
  cookie lets the profile into the plugins' pages for five minutes; the server renews it with a page's requests once half
  of that has passed. Granary sends the call before every page and gives the cookie to the page's browser, for the
  server's own path in front if it has one. 403 `profile_verification_required` as everywhere (6.3).
- `/api/v2/plugin-content/plugins/{id}{path}?theme=midnight-cinema`: the page, for the browser with that cookie. A trailing
  `/*` of the path is left out, and `theme` is the web's own theme, which it hands every plugin page. The server answers a
  page without its last slash with a 308 to the one with it.

## 8. Playback protocol v3

The server decides **how** a file is delivered; the client reports honestly what it can play and
executes the plan. Authority: `silo-server/docs/architecture/playback-protocol-v3.md` (written
against `/api/v1`; where it differs, the v2 code wins and the difference is listed in the
appendix). Code: `silo-server/internal/apiv2/playback.go`,
`silo-server/internal/playback/protocol_v3.go`, `capabilities_v3.go`, `plan_v3.go`,
`silo-server/internal/api/handlers/playback_v3.go`, `playback_service.go`.

### 8.1 Flow at a glance

```
GET  /api/v2/watch/{id}                      choose version (file_id), resume, tracks, markers
GET  /api/v2/playback/capabilities           installation_id, features, deliveries
POST /api/v2/playback/start                  → 201 PlaybackDecision (plan or terminal)
     load stream.url into the player at timeline.player_start_seconds
POST /api/v2/playback/route-events           plan_selected, first_frame, ...
POST /api/v2/playback/{sid}/progress         every 10 s (heartbeat), section 10
POST /api/v2/playback/{sid}/replan           on failure, seek outside window, track/quality change
DELETE /api/v2/playback/{sid}                stop with stop_id and final sample, section 10.3
```

Every playback operation needs the bearer token and `X-Profile-Id` (plus `X-Profile-Token` for a
PIN profile), **including** the capabilities read. Every request body is strict: unknown members
are `422` (`additionalProperties: false`), body cap 1 MiB. Every mutation carries the
`installation_id` from capabilities; a mismatch is `409 installation_changed` → refetch
capabilities and start a new attempt.

### 8.2 Identifiers

| ID | Minted by | Format | Used in |
|---|---|---|---|
| `playback_attempt_id` | client, one per user-initiated playback | `^[A-Za-z0-9][A-Za-z0-9._:-]{7,127}$` (use a UUID) | start, replan, events |
| `replan_request_id` | client, one per replan (reused when resending the same replan) | same | replan |
| `plan_attempt_id` | client, one per adopted plan (correlation only) | 8–128 chars (UUID) | replan, events |
| `event_id` | client | canonical UUID | route events |
| `stop_id` | client, once per stop, kept on retries | canonical UUID | stop |
| `sequence` | client, per progress sample | int64 ≥ 1, increasing | progress, stop |
| `session_id` | server | canonical UUID | paths |
| `plan_id`, `plan_attempt_key` | server | opaque (`plan:…`, `v3:…`); echo byte-for-byte | replan |

### 8.3 `GET /api/v2/playback/capabilities`

`200 PlaybackCapabilities`: `installation_id` (UUID), `revision`, `state`, `allowed`,
`protocol_versions` (`[3]`), `features[]`, `deliveries[]` (`original_http`,
`server_remux_progressive`, `server_remux_hls`, and `server_transcode_hls` only when transcoding is
enabled), plus bandwidth-probe fields when `connection_speed_v1` is advertised. Supports
`If-None-Match`.

Proceed only if `state == "available"`, `allowed`, `3 ∈ protocol_versions`, and `features`
contains `playback_plan_v3`, `neutral_playback_v3_contract_v1` and `sequenced_progress_v1`. Then
check every decision: `protocol_version == 3` and `server_features ⊇ {playback_plan_v3, neutral_playback_v3_contract_v1}`.
There is no negotiation and no fallback. Unknown features are ignored.

Features the server advertises today include `header_authenticated_media_v1`,
`embedded_subtitles_v1`, `software_video_decode_v1`, `seek_reanchor_v1`, `output_change_v1`,
`plan_invalidated_v1`, `plan_source_duration_v1`, `subrip_sidecar_v1`,
`hls_subtitle_renditions_v1`, `buffering_quality_v1`, `playback_plan_summary_v1`,
`plan_active_quality_v1`, `marker_thumbnails_v1`, `authorized_media_origins_v1`, `paused_timeout_v1`
(`silo-server/internal/playback/protocol_v3.go:195-227`). The capabilities document alone also lists
`sequenced_progress_v1`, `fixed_media_file_v1`, `marker_segments_v1`, `trickplay_v1`,
`bandwidth_probe_v1` and `connection_speed_v1`
(`silo-server/internal/api/handlers/playback_service.go:195`); never look for these in a decision's
`server_features`.

### 8.4 `POST /api/v2/playback/start`

Headers: bearer, `X-Profile-Id`, device headers ([6.4](#64-client-identification-headers)).
`X-Silo-Device-Id` feeds the per-device registry and learned bandwidth limits; the per-device
audio-language layer at start reads the legacy `X-Device-ID` header instead (see 8.8.1).

**Top-level body** (`PlaybackStartBody`, `silo-server/internal/apiv2/playback.go:53-77`):

| Field | Required | Rules |
|---|---|---|
| `installation_id` | yes | from capabilities |
| `protocol_version` | yes | `3` |
| `client_features` | yes | strings, ≤ 64 × 128 chars |
| `file_id` | yes | media-file (version) id as a **string** (from watch detail) |
| `profile_id` | yes | must equal `X-Profile-Id` |
| `playback_attempt_id` | yes | 8.2 |
| `quality_preference` | yes | `auto` (default) or a rung label / `1080p` etc.; unknown values become `auto` with a warning |
| `subtitle_fidelity_preference` | yes | `preserve` or `compatible` |
| `start_position` | no | 0–31,536,000 s; omitted = server resume point; `0` = start over |
| `audio_track_id` / `audio_track_index` | no | `file:{file_id}:audio:{n}`; send it explicitly ([8.8.1](#881-initial-track-selection-before-start)) |
| `subtitle_track_id` / `subtitle_track_index` | no | **omitted = subtitles off**; the server applies no saved subtitle preference, so the client resolves it ([8.8.1](#881-initial-track-selection-before-start)) |
| `allow_alternate_versions` | no | `false` pins the file through replans: a Watch Party's file, and a version the viewer picked on the detail page, with any file switched to later in that playback (the web, Android and Apple pin a chosen version so); omitted otherwise |
| `bandwidth_cap_kbps`, `bandwidth_estimate_kbps` | no | 100–1,000,000; the estimate only from a real measurement |
| `bandwidth_estimate_source` | no | `probe` or `observed_rebuffer`; requires `bandwidth_estimate_kbps` and `buffering_quality_v1` |
| `observed_throughput_kbps`, `learned_limit` | no | only with `buffering_quality_v1` (else `422`); `learned_limit` is `ignore` or `clear` |
| `metered` | no | deprecated and ignored |
| `origin` | no | `tv` for a scheduled channel's program (7.21); then `progress_persistence` has to be `client` |
| `progress_persistence` | no | `server` (default); `client` for a scheduled channel's program |
| `client_capabilities` | yes | below |
| `client_playback_context` | yes | below |

**`client_capabilities`** (`protocol_v3.go:517-531`): required `video_evidence` and
`audio_evidence` (`exact` | `platform_attested` | `declared`), `codecs_video`,
`codecs_video_hardware`, `codecs_audio`, `containers` (lists, lower-case), `hdr` (bool). Optional:
`max_resolution` (`"<N>p"` or `"4k"`; anything else means no limit), `hdr_details`
(`hdr10`, `hdr10_plus`, `hlg`, `dolby_vision_profiles`, optional bounds),
`audio_passthrough` (required `passthrough_codecs`, `spatializer_enabled` (bool), `max_channels`
(0–64); optional `entries[{ codec (required), channel_counts, layouts }]`; passthrough is granted
only at `exact` audio evidence with `layout_aware_passthrough` in `client_features` and an entry
whose `channel_counts` and `layouts` contain the source's; `output.audio_passthrough`, when sent,
replaces this one),
`video_decode[≤64]` (`{codec, hardware, decoder_name, profiles[], levels[], bit_depths[], max_width, max_height, max_frame_rate, max_bitrate_kbps}`).

**`client_playback_context`** (`protocol_v3.go:605-642`): `protocol_version: 3`, `form_factor`
(e.g. `desktop`), `app_version` (all required, as are `device`, `output` and `deliveries` below; `device` and
`output` have no required members of their own, so send `{}` rather than omitting them or sending
`null`, either of which is `422`), optional `app_build`, `app_channel`,
`device { platform, os_version, manufacturer, model }`, `output` (`hdr_details` = decoder ∩ display,
`audio_passthrough`, `current_sink`, `output_context_id`, `display { hdr_evidence: exact|unknown, hdr_types, display_id }`;
sending `display` requires `hdr_details`), and `deliveries`, a map keyed `original_http`,
`progressive`, `hls`. Each present class requires `enabled`, `supported_on_device`, `containers`,
`video_codecs`, `audio_decode_codecs`, `audio_passthrough_codecs`,
`subtitles { embedded_text, sidecar_text, ass_styling, embedded_bitmap, sidecar_bitmap, font_attachments, native_embedded? }`
(`native_embedded[≤16]`: `{ container, codecs[1–32], track_identity: ffmpeg_stream_index | container_track_id, ass_styling, font_attachments }`,
all required; used only on `original_http` and only with `embedded_subtitles_v1`),
`features`, `auth_header_refresh`, `validated_claims`, `transformations`. **An omitted class is
unavailable; an empty list inside a class means unconstrained.**

Minimal valid shape (illustrative). It declares only `original_http`, so the server can offer no
remux or transcode fallback; a real client also declares `hls`, and `progressive` if it can play
chunked fMP4:

```json
{
  "installation_id": "<uuid>", "protocol_version": 3,
  "client_features": ["playback_plan_v3", "header_authenticated_media_v1"],
  "file_id": "42", "profile_id": "<X-Profile-Id>", "playback_attempt_id": "<uuid>",
  "quality_preference": "auto", "subtitle_fidelity_preference": "preserve",
  "client_capabilities": {
    "video_evidence": "declared", "audio_evidence": "declared",
    "codecs_video": ["h264", "hevc"], "codecs_video_hardware": ["h264", "hevc"],
    "codecs_audio": ["aac", "ac3", "eac3"], "containers": ["mkv", "mp4"], "hdr": false
  },
  "client_playback_context": {
    "protocol_version": 3, "form_factor": "desktop", "app_version": "0.1.0",
    "device": { "platform": "windows" }, "output": {},
    "deliveries": {
      "original_http": {
        "enabled": true, "supported_on_device": true, "containers": [], "video_codecs": [],
        "audio_decode_codecs": [], "audio_passthrough_codecs": [],
        "subtitles": { "embedded_text": true, "sidecar_text": true, "ass_styling": true,
                       "embedded_bitmap": true, "sidecar_bitmap": false, "font_attachments": true },
        "features": [], "auth_header_refresh": false, "validated_claims": [], "transformations": []
      }
    }
  }
}
```

**Evidence tiers** (protocol §3, `capabilities_v3.go:123-168`):

| Tier | Video rule | Audio |
|---|---|---|
| `exact` | Walk `video_decode`: codec match with `hardware: true` (or `false` when `software_video_decode_v1` is sent); `profiles` match (ffprobe strings: `high`, `main 10`), `levels` at-least (H.264 `41`; HEVC general_level_idc, `153` = 5.1), `bit_depths` exact, `max_*` bounds. Empty list / 0 = unconstrained | Only tier that can earn passthrough |
| `platform_attested` | Same walk; profile and level skipped for hardware entries | Decode/copy only |
| `declared` | Flat membership in `codecs_video` / `codecs_video_hardware` | Decode/copy only |

At `exact`/`platform_attested`, a codec listed flat without a `video_decode` entry is refused
(warning `evidence_insufficient_for_direct`). An omitted bound (empty list, `0`) is unconstrained
(`videoDecodeTakesSourceV3`). Servers may trust only probed evidence with Matroska: a `declared`
claim then earns no direct play for an `mkv` source, which they remux or transcode instead.

**Claims and features that change server behaviour**: `validated_claims` on `original_http`:
`client_selected_audio_track_v1` (without it, a non-default audio track forces a remux) and
`client_managed_dynamic_range_v1` (HDR/DV originals are delivered to SDR outputs and the client
tone-maps). Client features: `header_authenticated_media_v1` ([9.1](#91-two-media-auth-modes-the-windows-client-uses-header-auth)),
`software_video_decode_v1`, `embedded_subtitles_v1`, `layout_aware_passthrough`,
`plan_invalidated_v1`, `subrip_sidecar_v1`, `hls_subtitle_renditions_v1`, `buffering_quality_v1`,
`client_video_transformations_v1`, `device_quirks_v1`. Header auth, authorized origins, software
decode, subrip, HLS renditions and marker thumbnails are **sticky** for the attempt.

**Route choice** (`plan_v3.go:322-593`): direct play (`original_http`) only when the class is
enabled, the container is in the top-level `containers`, video passes the tier, the dynamic range
fits the output (or a client range claim covers it), the audio codec is decodable, the audio track
is the default or `client_selected_audio_track_v1` is claimed, quality preserves the source, and the
selected subtitle needs no burn-in. Otherwise: progressive remux → HLS remux → transcode.

### 8.5 Decision response: `201 PlaybackDecision`

Every decision is `201`: `protocol_version`, `server_features[]`, `outcome`
(`playable` | `adaptation_unavailable`), `session_id` (playable only), and `playback_plan` or
`terminal { reason, message, retryable }`.

| Plan member | Content |
|---|---|
| `plan_id`, `plan_attempt_key`, `session_id`, `expires_at` | opaque; `expires_at` = now + 24 h |
| `delivery` | `original_http` (direct play), `server_remux_progressive` (fMP4, forward-only, no ranges), `server_remux_hls` (video copy), `server_transcode_hls` (transcode) |
| `stream` | `url`, `protocol`, `headers`, `header_refresh`, … ([9.2](#92-delivery-urls)) |
| `timeline` | [8.6](#86-timeline-model) |
| `selected_tracks` | `{ audio?: { id, index? }, subtitle?: { id, index? } }` |
| `subtitle` | mode + inventory ([8.8](#88-tracks-audio-and-subtitles)) |
| `effective_recipe` | delivered `video_codec`, `audio_codec`, `width`, `height`, `frame_rate`, `bitrate_kbps`, `dynamic_range`, `audio_channels` |
| `claims` | video/audio/subtitle fidelity facts (HDR kept, passthrough, ASS styling) |
| `transformations[]`, `applied_quirks[]`, `runtime_corrections[]` | a client that cannot honour a listed client-side item must reject the plan via replan |
| `available_qualities[]`, `active_quality?` | quality menu ([8.11](#811-quality-and-buffering)) |
| `decision_reason`, `degradation_warnings[{ code, message }]` | open registries. Playback Info explains known decision reasons from protocol §7.1. Unknown values never change playback. |
| `requested_media_file_id`, `effective_media_file_id` | strings; differ after an edition fallback (track ids refer to the effective file) |
| `source` | `media_file_id`, `duration_seconds` (omitted when unknown), container, codecs, profile, level, bit depth, size, fps, bitrate, `dynamic_range` (`sdr`, `hdr10`, `hdr10_plus`, `hlg`, `dolby_vision`, `hdr_unknown`), DV details, audio codec/channels |

Other statuses: `404 not_found` (file missing or hidden), `409 idempotency_conflict` (same
`playback_attempt_id` with a different body), `409 installation_changed`, `403`, `422` (invalid
body, a client bug), `503`. Replaying an identical start returns the stored decision; after the
session ended it returns a terminal `session_expired` with `retryable: true` → mint a new attempt.

Terminal reasons include planner, subtitle-policy and transport reasons (protocol §7.3) plus
`bitrate_policy_unavailable` and `route_preparation_failed` (retryable). Show `terminal.message`
and offer retry only when `retryable`.

### 8.6 Timeline model

`timeline`: `source_start_seconds`, `stream_origin_seconds`, `player_start_seconds`,
`timeline_offset_seconds`, `can_seek_anywhere`, `seek_restoration`
(`player_position` | `source_position`), optional `seek_window_start_seconds` /
`seek_window_end_seconds`.

- `source = player + timeline_offset_seconds`. Everything the client reports or receives
  (progress, stop, `start_position`, replan `position_seconds`, markers, chapters, trickplay,
  subtitle cues) is **source** time.
- Direct play: offset 0, `player_start` = requested position, `can_seek_anywhere: true`,
  `seek_restoration: player_position`; seek locally.
- Transcode with a known runtime of at most 100,000 s: same as direct play.
- Transcode with an unknown runtime (no `source.duration_seconds`) or a longer one is served from
  FFmpeg's growing playlist: origin and offset are the 2 s segment boundary at or before the
  requested position, `player_start = requested − origin`, open-ended window,
  `can_seek_anywhere: false`, `source_position`. Handle it like a copy remux. Always take the
  offset and seek rules from the plan's `timeline`, never from `delivery`.
- Copy remux: origin and offset are the keyframe before the requested position, `player_start =
  requested − origin`; seeks outside the produced window need a `seek_reanchor` replan.
- Source time is container-relative (first container timestamp = 0); if the player keeps the
  container's own start time, subtract it.
- Never replace `source.duration_seconds` with the player's duration.

### 8.7 Replan

`POST /api/v2/playback/{session_id}/replan` → `200 PlaybackDecision`.

Required: `installation_id`, `protocol_version`, `playback_attempt_id`, `replan_request_id`,
`failed_plan_id`, `plan_attempt_id`, `plan_attempt_key`, `attempted_plan_keys[≤16]`,
`attempt_count` (1–8), `quality_preference`, `position_seconds` (source), `selected_tracks` (`{}`
allowed), `client_capabilities`, `client_playback_context`. Optional: `operation` (default
`failure_recovery`), `failure { classification, message, decoder_name }`, `local_mutations`,
`client_features`. Send the full start-time `client_features` list on **every** replan: v2
validates the replan body against its own list before merging, so buffering fields
(`bandwidth_estimate_source`, `observed_throughput_kbps`, `learned_limit`) without
`buffering_quality_v1`, or a client transformation without `client_video_transformations_v1`, are
`422`. Sticky features stay pinned whatever is sent.

| `operation` | Trigger | Rule |
|---|---|---|
| `failure_recovery` | Route or decoder failure | needs `failure.classification` |
| `seek_failure_recovery` | A seek failed | needs `failure.classification`; quality, output and tracks must equal the current plan |
| `seek_reanchor` | Seek outside the window (or `can_seek_anywhere: false`) | same equality rule |
| `track_change` | Audio/subtitle change the player cannot do locally | no `failure`; omitted subtitle = off |
| `quality_change` | Quality menu or buffering step-down | non-blank `quality_preference`; no `failure` |
| `output_change` | Display or audio output changed | no `failure` |

Classifications with server meaning: `subtitle_embedded_failed`, `subtitle_hls_rendition_failed`
(disable that subtitle route for the attempt). `sourceRefused` (with an absolute proxy stream URL
the server retries the same plan through the API origin) and the legacy intent classifications
`quality_changed`, `audio_track_changed`, `subtitle_track_changed` and `output_route_changed` also
change server behaviour, so never use them as free text. Everything else is free-form diagnostics.

Client rules:

- Store plan keys verbatim. On a failure, append the failed key and send every key tried in this
  chain; on an intent operation, reset the history and the count. The server keeps no durable
  failed-key history and does not enforce `attempt_count`: stop at 8 yourself.
- A returned key that is already in the failure list is usually a loop. It is not one after a node
  recovery (multi-node setups), where the server re-runs the same recipe on another node: adopt the
  plan, count it against the 8-attempt budget, and stop with an error when the budget is spent.
- Resend an unanswered replan with the **identical** body and `replan_request_id`.
- `404 not_found` → session gone: start a new attempt at the current position.
  `410 playback_session_ended` or `410 playback_session_paused_timeout` → leave, do not restart. `409 conflict` → an identical replan is
  still in flight, `failed_plan_id` is no longer current, or the same `replan_request_id` was reused
  with a different body; v2 gives all three the same type, so branch on the status only.
  `503` / `500` → retry.

**A lost connection is not a failed route** (protocol §6.2): after the first frame, pause, keep the
position, and retry a no-op `track_change` with backoff (1 s doubling to 15 s, ~12 attempts). A
network error, a `5xx`, `408` or `429` waits for the next try. Any other answer means the session
did not survive: `404` (for example after a server restart), any `409` (on v2 a replan in flight,
a stale plan and `installation_changed` cannot be told apart reliably), `403`/`422`, or a decision
without a plan. Then start a new attempt at the saved position with the current tracks (if that
start answers `409 installation_changed`, drop the cached capabilities first). `410
playback_session_ended` and `410 playback_session_paused_timeout` still mean leave. Never report an outage as
`failure_recovery`. Android instead waits for reachability and reopens the same URL locally,
recording `local_mutations: ["transport_reopen"]`.

**`plan_invalidated_v1`**: the server may withdraw a copy plan (`video_copy_unsafe`) through the
control socket. A client that sends this feature must have the socket open, `ack` the command,
replan with `failure_recovery`, and send `result completed` within 8 s; otherwise the server stops
the session. Android and Apple do not send the feature; the MVP doesn't either. Without it (or without a live
socket), a copy-unsafe verdict stops the session mid-playback: the copy stream fails and
progress/replan answer `404`, so the client starts a new attempt at the current position, which
then plans a transcode.

### 8.8 Tracks: audio and subtitles

- Track ids are `file:{media_file_id}:{audio|subtitle}:{ordinal}`. The audio ordinal is the
  position in the version's `audio_tracks` array from watch detail.
- Subtitles use one dense combined space (external, then embedded in container order, then
  downloaded). `playback_plan.subtitle.inventory` is authoritative: select by echoing `track_id` or
  `combined_index`; never count tracks yourself.

| `subtitle.mode` | Client action |
|---|---|
| `off` | nothing |
| `render` + `artifact { url, mime_type, format, timing_origin_seconds: 0 }` | fetch the sidecar, add it as an external track; cues are source time (subtract `timeline_offset_seconds`) |
| `render` + `embedded { stream_index, container_track_id? }` | direct play only: select that stream (`stream_index` = FFmpeg stream index) |
| `render`/`convert` + `hls_rendition { group_id, name, format: "vtt" }` | transcode only: select the HLS subtitle rendition |
| `convert` | server WebVTT artifact |
| `burn_in` | subtitles are in the video |

Server decision order: native embedded (needs `embedded_subtitles_v1` and a matching
`native_embedded` entry) → sidecar text → PGS as `.sup` sidecar; DVD/DVB bitmaps are burned in
unless native.

Switching during playback:

- **Audio** switches locally when the delivered stream contains the track (direct play contains all
  tracks; claim `client_selected_audio_track_v1` and verify the switch), otherwise `track_change`.
- **Subtitles**: every `delivery: sidecar` inventory entry carries a fetchable `url` in every mode,
  including `off`, so the client can build its full menu without a new plan. Switch such an entry
  locally (mpv `sub-add` / `sid`) whenever `subtitle.mode` is not `burn_in`. Use `track_change`
  only for `burn_in_only` entries, for HLS renditions, and to leave a burn-in plan. This is Apple's
  behaviour (`silo-apple/iosApp/iosApp/Screens/Player/ProtocolV3/ProtocolV3SubtitleSelection.swift:56-74`).
- A failed native or rendition mount → `failure_recovery` with the matching classification.

Saving picks: neither start nor replan saves preferences. Save explicit user picks (never
automatic ones) with:

- `PUT /api/v2/audio-prefs/{key}` with `{ "audio_track_index": n (≥ -1), "audio_language"?, "track_signature"?: { language, title, embedded_title, codec, layout, channels, default } }` → `204`;
- `PUT /api/v2/subtitle-prefs/{key}` with `{ "subtitle_track_index": n (-1 = off), "subtitle_language"?, "subtitle_mode"?, "show_forced_subtitles"?, "external_subtitle_path"?, "track_signature"?: { codec, forced, hearing_impaired, label, language, source } }` → `204`;
- `DELETE` on the same path returns the series to Auto (`204`, also when nothing was saved). `{key}` is the series id
  for an episode and the `content_id` for a movie (`silo-server/internal/api/handlers/playback.go:941-946`). Both need
  `X-Profile-Id`.

The detail page's pickers save their picks too, as the web's detail page and Apple's `TrackSelectionPersistence` do:
an audio pick as above; a subtitle pick from the catalog's own track (its combined ordinal, `subtitle_mode: always`,
a signature with the track's raw codec and its title, embedded title or file name as `label`); Off as
`{ "subtitle_track_index": -1, "subtitle_mode": "off" }`; Auto as `DELETE`. The writes go out one at a time in pick
order, and a start reads the watch detail only once they are in (at most 10 s), as Apple's client settles them; a
Watch Party's start (known by its request, also before the room names a file), which takes none of the page's picks,
does not wait. A start cannot say "no saved choice" itself (without `audio_track_index` the server resolves the audio
from the saved preferences), so one that waited in vain may play the choice saved before, which is logged. Once a
page's own writes are done, a failed one too, it reads its item again, whatever other pages still have queued, so Auto
shows what the server now picks (the web invalidates the item likewise); only the newest read begun after the page's
last write counts, and a write's failure is reported only while its pick is the newest of its kind. An external
subtitle's `file_name` may be a server path: only its last part is shown or saved as a label, as the server's
inventory labels use `filepath.Base`. A write that fails puts its picker back on the last choice of its kind the
server kept (a successful write sets it, unless a newer one was kept first; the page's load and another file start it
at Auto), so Play never sends a choice the server did not keep, as the web's `usePrePlayAudioSelection` does. While the
item still names a subtitle the viewer set back to Auto (its forgetting on the way, or done but not read back), Play
sends the automatic choice without it as the start's subtitle, so what plays is what the picker shows; the start
cannot do the same for audio, whose choice without a saved track comes from the server's own preference cascade.

Each write belongs to the server and profile active when it was queued. It is sent only while they are still active,
and bound to that profile (`SiloRequestOptions.Profile`, through `SiloHttp.SendAsProfileAsync`): the authentication
handler refuses to send it under any other profile, or none (`ProfileChangedException`). When the server or profile
changes, the old owner's writes are dropped: queued ones are not sent, the one on its way is cancelled, and a start for
the new owner waits for none of them. The player's own saves are bound to the playback's profile the same way.

#### 8.8.1 Initial track selection (before start)

There is no inventory before start, so the start request is the one place where the client maps
watch-detail tracks to selection indexes itself.

- **Audio**: always send `audio_track_index` explicitly: the user's pick, else
  `versions[i].effective_audio_track_index` of the chosen version (an ordinal into that version's
  `audio_tracks`). Reason: when the field is omitted, the server's resolver reads the device layer
  from the legacy `X-Device-ID` header, not from `X-Silo-Device-Id`
  (`silo-server/internal/apiv2/playback.go:146-149,490`), while watch detail resolves it from
  `X-Silo-Device-Id`; the played track could then differ from the one the detail page showed. Apple
  sends the index explicitly.
- **Subtitles**: start never applies a saved subtitle preference; an omitted subtitle is off. The
  client resolves it from the top-level watch-detail fields `effective_subtitle_language`,
  `effective_subtitle_mode` (`auto` | `always` | `off`), `effective_show_forced_subtitles` and
  `effective_subtitle_track_signature`. Each is **omitted when it equals the contract default**
  (language: none, mode: `auto`, show forced: `true`), so a missing field is not "unknown".
  Algorithm (Android's shared resolver,
  `silo-android/shared/src/commonMain/kotlin/org/siloserver/silo/model/playback/AutoSubtitleResolver.kt:85-166`,
  mirrored by Apple's `PlaybackPrefsResolver.swift`): mode `off` → off; prefer a track matching the
  track signature; with no language set, only `always` picks a track; in `auto` mode, when the
  audio language equals the preferred subtitle language, pick the forced track in that language if
  show-forced is on, else off; otherwise pick the best track in the preferred language (full
  dialogue before forced, plain before SDH, embedded before external before downloaded, tracks that
  need burn-in last); if nothing matches and show-forced is on, any forced track.
- **Index space**: watch-detail `subtitle_tracks` are listed embedded-first and their `index` is the
  FFmpeg stream index, but the start request's `subtitle_track_index` uses the combined ordinal,
  which counts **external tracks first**: an external track's ordinal is its position among the
  externals; an embedded track's ordinal is the number of externals plus its position among the
  embedded tracks (`silo-server/internal/playback/subtitle_inventory_v3.go:116-150`; Android's
  `combinedSubtitleSelectionIndexes` in `PlaybackSubtitleChoices.kt:31-38`). Never send the
  watch-detail `index`. After start, use only inventory ids.
- **A pick from the detail page** (`PrePlayChoice`) names the file and, for that file only, an audio ordinal and a
  subtitle combined ordinal (-1 for off). The start sends them instead of the automatic choices when the fresh watch
  detail still lists the file and the tracks; otherwise the start chooses as without a pick (Apple's client falls back
  the same way).

### 8.9 Control socket (optional)

`GET /api/v2/playback/sessions/control/capabilities`; ticket via
`POST /api/v2/playback/sessions/{sid}/control/ws-ticket` with `{ installation_id }` →
`{ ticket, expires_in ≤ 30, max_connection_seconds: 14400, protocol: "silo.playback-control.v2" }`;
connect `GET /api/v2/playback/sessions/{sid}/control/ws` with
`Sec-WebSocket-Protocol: silo.playback-control.v2, silo.ticket.<ticket>` and send
`{ "type": "hello", "session_id", "client": { "name", "version" }, "capabilities": { "commands": [...] } }`.
The server sends `command` frames (`pause`, `unpause`, `stop`, `terminate`, `display_message`,
`server_restarting`, `plan_invalidated`) that need an `ack` and a `result` before `deadline_ms`
(a missed deadline stops the session), and `event` frames (`markers_updated`, `subtitle_ready`, …).
Without the socket, an admin stop surfaces as `410` on progress. The MVP can skip it; Android
connects for every session.

### 8.10 Route events

`POST /api/v2/playback/route-events` → `202 { event_id, outcome: "accepted" }`. Required:
`installation_id`, `event_id` (UUID), `protocol_version`, `playback_attempt_id`, `event`,
`diagnostics` (`{}` if empty; ≤ 32 allowlisted keys, values ≤ 256 chars). Optional: `session_id`,
`plan_id`, `plan_attempt_id`, `plan_attempt_key`, `failure_classification`, `fallback_reason`.

Events: `plan_selected`, `plan_invalidated`, `plan_failed`, `first_frame`, `terminal`, `stopped`,
`runtime_correction_applied|succeeded|failed`, `seek_reanchor_requested`, `seek_reanchored`,
`plan_summary`. Diagnostics only: `429` (120/attempt/min) and `403` mean drop, never retry. A
start terminal is reported with `event: "terminal"` and no session or plan fields. Useful keys:
`decoder_name`, `first_frame_ms`, `video_codecs`, `video_width`, `video_height`, `error_code`,
`audio_output_mode`, `network_transport` (full allowlist in protocol §7.5).

### 8.11 Quality and buffering

- `available_qualities[]` (`{ label, display_name, height, bitrate_kbps, preserves_source }`) is the
  menu; on v2 the source entry is removed and the list may be empty. Picking a rung sends
  `quality_change` with its `label`; "Auto" sends `auto`. Always send the current preference on
  replans.
- With `buffering_quality_v1` (opt-in): on Auto, after 2 stalls ≥ 1 s within 2 min or one stall
  ≥ 6 s (ignoring the first 10 s and outages), send `quality_change` with `auto`,
  `bandwidth_estimate_kbps` = 70 % of the delivered bitrate,
  `bandwidth_estimate_source: "observed_rebuffer"` and `observed_throughput_kbps`.
- Server transformations (`audio_to_aac`, `video_to_h264`, `video_to_hevc`, `hdr_to_sdr_tonemap`, …) describe bytes
  already transformed. A client that tone-maps itself (mpv with libplacebo) can claim
  `client_managed_dynamic_range_v1` to keep HDR originals as direct play.

### 8.12 Conformance checklist (protocol §12 and code)

1. Gate on capabilities (8.3).
2. Fill every required v2 field, send no unknown fields; lists lower-case; `file_id` a string;
   `protocol_version` 3 at the top level and in the context.
3. Report evidence honestly; at `exact`/`platform_attested`, an omitted or zero `max_*` bound and
   an empty `profiles`/`levels` list mean "unconstrained", which is a claim of full support: fill
   real bounds or stay at `declared`.
4. Fresh `playback_attempt_id` per playback; reuse only to retry an unanswered identical start.
5. Treat `adaptation_unavailable` as a decision: show `terminal.message`, honour `retryable`, send
   a `terminal` route event.
6. Echo `plan_id`/`plan_attempt_key` byte-for-byte; accumulate failed keys (≤ 16, count ≤ 8).
7. Honour the timeline (8.6).
8. After start, use only inventory ids for subtitles; before start, compute the combined ordinal as
   in 8.8.1.
9. Reject plans with unknown client-side runtime corrections or transformations via a
   `failure_recovery` replan (free-form `failure.classification`, plan key in
   `attempted_plan_keys`). These only appear when the client opts in with
   `client_video_transformations_v1` or `device_quirks_v1`, which the MVP does not send;
   server-executed transformations need no action.
10. Progress every 10 s; stop with a stable `stop_id`; `404` = session gone, `410` = leave.
11. Never report a lost connection as `failure_recovery`; resend unanswered replans unchanged.
12. If the control socket is open, answer every command before `deadline_ms`.
13. Route events are diagnostics: drop on `429`/`403`; allowlisted keys only.

Golden vectors: `silo-server/internal/playback/testdata/protocol_v3/conformance_matrix.json`,
`attempt_keys.json`, and the v2 fixtures `silo-server/contracts/api/v2/fixtures/playback_*.json`.

### 8.13 What the reference clients report

- **Android (Media3)** reports `exact` evidence from `MediaCodecList` hardware decoders only (one
  `video_decode` entry per decoder with profiles, levels, bit depths, max size/fps/bitrate),
  intersects HDR with the display, probes audio passthrough per channel layout, disables the
  `progressive` class, and does **not** send `software_video_decode_v1`
  (`silo-android/android-shared/src/androidMain/kotlin/org/siloserver/silo/common/player/PlaybackCapabilityDetector.kt`,
  `MediaCodecCapabilitiesProbe.kt`, `AudioCapabilityManager.kt`).
- **Apple's FFmpeg-based engine** is the closest analogue to mpv: `platform_attested` video
  (VideoToolbox entries plus bounded FFmpeg software entries, `AppleDecodeCapabilities.swift`; iPhone and
  iPad send `declared` online), `declared` audio, no passthrough, `client_managed_dynamic_range_v1`, `client_selected_audio_track_v1`,
  `software_video_decode_v1`, and `native_embedded` for mkv (`subrip, ass, ssa, webvtt,
  hdmv_pgs_subtitle, dvd_subtitle, dvb_subtitle`) and mp4 (`mov_text`) with `ffmpeg_stream_index`
  (`silo-apple/iosApp/iosApp/Screens/Player/ProtocolV3/ApplePlaybackV3Capabilities.swift:40-237`).

Granary's report is in [13.2](#132-capability-report-for-mpv-starting-point-to-validate-in-phase-14).

## 9. Media delivery and stream authentication

### 9.1 Two media-auth modes; the Windows client uses header auth

Each playback attempt picks one mode at `start`, and the choice is sticky for the attempt (a
replan cannot add or drop it; to change mode, stop and start a new attempt):

- **Header-authenticated mode**: the client sends `header_authenticated_media_v1` in top-level
  `client_features` (the server advertises it in its v2 capabilities). Plan URLs are root-relative
  paths on the API origin and carry **no credential**. Every request needs
  `Authorization: Bearer <access token>`.
- **Legacy mode** (no opt-in): URLs additionally carry a signed stream token: `?st=<JWT>` on the
  API origin, where it is only a restart-reconstruction reference and the bearer is still required,
  or a token path segment on a proxy node, which authenticates by itself.

Apple always uses header-auth mode (`silo-apple/iosApp/iosApp/Screens/Player/ProtocolV3/ApplePlaybackV3Capabilities.swift:39-74`);
Android still uses legacy mode
(`silo-android/shared/src/commonMain/kotlin/org/siloserver/silo/model/playback/PlaybackProtocolV3.kt:151-184`).
The protocol text treats header auth as the direction for native clients
(`silo-server/docs/architecture/playback-protocol-v3.md:748-905`), and it keeps tokens out of URLs
and logs. **The Windows client opts into `header_authenticated_media_v1`.**
`authorized_media_origins_v1` (absolute proxy-node URLs, still header-authenticated) is optional.
Without it the server rejects every proxy route (`route_client_unsupported`) and silently plays from
the API origin, even when the administrator set `prefer_proxy` (the default); under `proxy_only` the
start fails (`silo-server/internal/api/handlers/playback_v3.go:1356,3331-3354`,
`internal/noderouting/routes.go:100-102`). The node is the server's choice (round robin among healthy
proxies), never the client's. With the feature the plan's stream URL is absolute and carries no
credential: `{node}/stream/v3/{sid}[?seek=S]` or `{node}/stream/v3/{sid}/master.m3u8` with relative
`segment/{name}` (pv3:3163-3181, 4538-4553); subtitles, fonts and every control call stay on the API.
The node checks the bearer itself (`internal/proxy/mediagrant.go:62-146`). Apple sends the feature only
when the capabilities list it, takes it as agreed only when the start answer's `server_features`
names it too, and accepts only HTTPS (HTTP if the API is HTTP), the session's own `/stream/v3/{sid}`
paths and no query but `seek` (`ApplePlaybackV3Capabilities.swift:65-74`,
`PlaybackSessionBridge.swift:1270-1276`, `StreamRequest.swift:83-96,137-219`). A node the client
cannot reach or refuses is reported as `failure_recovery` with `sourceRefused`: the server replays the
same plan through the API origin and does not count its key (pv3:5418-5423,5655-5668). The Windows
client does all of this.

Mode selection: `silo-server/internal/playback/protocol_v3.go:51-55,195-227`,
`silo-server/internal/api/handlers/playback_v3.go:208-238`.

### 9.2 Delivery URLs

`playback_plan.stream`: `url`, `protocol` (`http_progressive` | `hls`), `headers`, `header_refresh`,
optional `container`, `mime_type`, `header_refresh_url`. In current code `headers` is always `{}`
and `header_refresh` is always `none` (`silo-server/internal/playback/plan_v3.go:497-1344`).

| Delivery | Protocol | URL in header-auth mode |
|---|---|---|
| `original_http` (direct play) | `http_progressive` | `/api/v2/stream/{session_id}` |
| `server_remux_progressive` | `http_progressive` | `/api/v2/stream/{session_id}[?seek=S]` |
| `server_remux_hls`, `server_transcode_hls` | `hls` | `/api/v2/playback/transcode/{session_id}/master.m3u8` |

URLs are root-relative: prefix the saved server base URL (both native clients concatenate strings
rather than doing RFC 3986 resolution, which matters for servers behind a path prefix). Replay URLs
byte-for-byte; never add, drop or move query parameters (§4.2). The single exception is
`timestamp_offset` on a `.vtt` subtitle sidecar URL ([9.6](#96-subtitle-delivery)). Transcode nodes are never visible
in this mode: the API relays manifests and segments on the same URLs.

| Route | Range | HEAD | Notes |
|---|---|---|---|
| `/stream/{sid}` direct play | yes (incl. multi-range), ETag/If-Range/304/412/416 | yes | `silo-server/internal/playback/directplay.go:89-129` |
| `/stream/{sid}` progressive remux | **ignored** (always `200`, chunked, starts at `seek`) | yes | Forward-only; seeking elsewhere needs a `seek_reanchor` replan. |
| `master.m3u8` | no | no | `Cache-Control: no-store` |
| `segment/{name}` | yes | no | Segment URIs in the manifest are relative (`segment/<name>`); default segment length 2 s. |

No v2 media, subtitle or font route redirects.

### 9.3 Request authentication

Every media, manifest, segment, subtitle and font request runs the full auth chain (JWT signature
and `exp` with **no leeway**, an uncached login-session lookup, the rate limiter, viewer access,
session ownership): `silo-server/internal/api/middleware/auth.go:99-202`,
`silo-server/internal/auth/jwt.go:271-297`,
`silo-server/internal/api/middleware/viewer_access.go:36-107`.

- `Authorization: Bearer <access token>`: required.
- `X-Profile-Id`: optional on media routes; if sent it must be the session's profile (else `403`;
  unknown id → `404`).
- `X-Profile-Token`: required only when `X-Profile-Id` names a PIN-locked profile.
- Recommendation: send the same `Authorization` + profile headers as for API calls, and only to the
  API origin.

There is no grace period and no session-bound acceptance of expired tokens. A response that has
already started keeps streaming after `exp`, but every **new** request (seek, FFmpeg reconnect,
every HLS segment and playlist reload) is re-validated. The server also closes responses that make
no write progress for 180 s by default (operator-configurable via `SILO_STREAM_WRITE_STALL_TIMEOUT`;
a paused player that stops reading), so a long pause forces a new request; do not depend on the
exact value.

Granary does not wait for word of that close, which may never arrive (a connection that died
silently): its media proxy cuts a wait in which the server sends nothing for 60 s, timing only its
waits for the server (the answer, a token refresh before it included, then each read of the body),
never the time a paused player does not read (§9.5).

A direct play body that breaks off (the server, or a reverse proxy or firewall in front of it, closing
a long download) or is cut that way is asked again from its next byte and spliced into the same
answer to mpv, as Silo's Apple app reconnects its reader at the byte it had reached. Granary relies
on the direct play route's range handling (§9.2): the request carries `Range: bytes=<next>-` and, as
`If-Range`, the first answer's `ETag` (strong: `"<version>-<sha256>"`,
`silo-server/internal/playback/directplay_etag.go`) or else its `Last-Modified`, as the server wrote
it. A changed file fails the `If-Range` and is answered with the whole file (`200`, Go's
`http.ServeContent`), which Granary never splices: only a `206` whose `Content-Range` starts at that
byte with the same total and the first answer's validators goes on, read only up to the last byte
it names. An answer with neither a strong `ETag` nor a `Last-Modified` is not resumed, as nothing
would tell a changed file of the same size. `429`, `500`, `502`, `503`, `504`, `509`, lost
connections and a token refresh the server cannot serve right now are asked again, at once after a break, then 1, 2, 4 and 8 s apart (a `Retry-After` up to 15 s). The proxy gives up
after 12 resumes in a row that brought no data, 90 s after the break without data, or past 30
resumes within 60 s; a `401` gets its one renewal (§9.4), and any other answer ends the request. A
progressive remux (no length, no ranges) is never resumed.

A request the proxy cannot resume is ended. mpv's HTTP reader (libcurl) then asks again from its
byte offset where the stream can seek, at once (Granary sets `curl-max-retries=20`: mpv counts every
retry since the last seek, ones that brought data too); a progressive remux ends, and the playback
reconnects with the no-op `track_change` replan ([8.7](#87-replan)). A stream that waits 90 s for data while the
viewer plays, with nothing new arriving, is given up and reconnected the same way. A reconnect plays
on unless the viewer (or a Watch Party's room) had paused; mpv's own pause at the end of the data it
had (keep-open) is not taken for theirs.

### 9.4 Token lifetime during long playback

- Access token default lifetime **8 h** (`auth.access_token_expiry`,
  `silo-server/internal/config/config.go:618-619`); administrators can shorten it.
- `POST /api/v2/auth/refresh` keeps the same login session and does **not** revoke older access
  tokens (`silo-server/internal/auth/service.go:1137-1243`). A token frozen into the player stays
  valid until its own `exp`; profile tokens survive refresh.
- Nothing refreshes media credentials server-side (`header_refresh: none`). The protocol's remedy is
  to refresh out of band and retry or reload the URL with the new header (§4.1:870-877).

How the reference clients solve it:

- Android injects a fresh `Authorization`/`X-Profile-*` snapshot on every Media3 `open()`, only for
  the saved server origin, strips them on cross-origin hops, and on a `401` runs a single-flight
  refresh (mutex + "token already changed?" double check) and retries once
  (`silo-android/android-shared/src/androidMain/kotlin/org/siloserver/silo/common/player/AuthenticatedDataSourceFactory.kt:62-278`,
  `.../player/MediaAuthSession.kt:34-230`).
- Apple runs its engine behind a **loopback HTTP server on 127.0.0.1**; each upstream request asks a
  resolver for the current headers, and the app refreshes proactively when within
  min(60 s, 10 % of lifetime) of `exp` (`silo-apple/iosApp/iosApp/.../PlaybackMediaAuthorization.swift:211-228`,
  `MediaAccessTokenExpiry.swift:6-17`).

Constraints for libmpv, where FFmpeg reuses the headers set at load time
(`http-header-fields`) for reconnects and HLS segments:

1. Refresh proactively **before** each `loadfile`, so the frozen token has its full lifetime.
2. If a token can expire during the session (elapsed time including pauses > remaining lifetime),
   either (a) set new `http-header-fields` and reload the same URL at the current position (fine for
   direct play and HLS; a progressive remux needs a `seek_reanchor` replan), or (b) run a small
   loopback proxy that injects the current headers per request (Apple's approach). The choice is a
   Phase 1 spike item.
3. `?token=` in the URL is **not** an option: it is the same short-lived JWT, it leaks into node
   relay URLs and logs, and for long HLS titles the server switches to `#EXT-X-DEFINE` query
   substitution, which FFmpeg's HLS demuxer does not support.

### 9.5 Errors on media URLs

v2 media routes collapse error codes to the HTTP status before the first byte (a 404 is always
`not_found`); an error after bytes were sent aborts the connection
(`silo-server/internal/apiv2/stream_response_writer.go:24-46`).

| Status / problem | Cause | Client action |
|---|---|---|
| `401 invalid_token` / `authentication_required` | Expired or missing token | Refresh, then reload with new headers. |
| `401 token_refresh_required` | Role changed | Refresh, retry once; do not sign out. |
| `401 session_expired` | Login session revoked | Terminal; sign in again. |
| `403 profile_verification_required` | PIN profile without valid profile token | PIN entry. |
| `403 permission_denied` | Session of another user/profile | Terminal for this attempt. |
| `404 not_found` | Session gone or not rebuildable, segment not yet available, file missing | Ambiguous: follow the reconnect rule (§6.2 of the protocol, see [8.7](#87-replan)); Android retries 404 for up to 90 s. |
| `410 playback_session_ended` | Session ended by an administrator or the paused timeout; since silo-server #5512 the API's own media routes answer any other end `404`, a proxy node and an `st`-only request still `410` for every end | If the viewer is still watching, ask a JSON route: send a progress sample (or replan). `404` there = expired → start a new attempt at the current position; `410` there = admin stop or paused timeout → leave. |
| `409 conflict` | Route unbound | Replan. |
| `429 rate_limited` + `Retry-After` | Limiter (defaults 120 req/s, 6000/min per IP) | Back off. |
| `503 dependency_unavailable` | Temporary (session check, viewer-access timeout, transcode not ready) | Retry with bounded backoff. Only the auth and viewer-access gates set `Retry-After` (5 s / 1 s); media-handler 503s ("manifest not ready", "transcode temporarily unavailable") carry none, so fall back to a client delay (Android: 1, 2, 4, 8 s within 90 s). If it persists, replan. |
| 5xx / network after first frame | e.g. node loss | Reconnect rule, not `failure_recovery`. |
| `422 validation_failed` on manifest/segment with `X-Silo-Tone-Map-Execution-Error` | Server tone-map recipe can no longer run (`source_revision_changed`, `source_preflight_rejected`) | Do not retry the URL; replan with `failure_recovery`. |

Client network timeouts must exceed ~45 s: the server may hold a manifest for up to 30 s and a
segment for ~12 s (plus up to 30 s after a seek restart). Granary's media proxy waits 60 s for the
server's next bytes (§9.3).

### 9.6 Subtitle delivery

`playback_plan.subtitle.inventory` is the authoritative list (external, then embedded, then
downloaded). Each entry: `track_id` (`file:{id}:subtitle:{n}`), `combined_index`, `source`,
`codec`, `language`, `label`, `forced`, `default`, `hearing_impaired`, `delivery`
(`sidecar` | `burn_in_only`), `url` (sidecar only), `font_bundle_url` (embedded ASS/SSA),
`sync_key`, optional `stored_subtitle_id` (number or decimal string). Select by `track_id` or `combined_index`.
Selection semantics are
in [8.8](#88-tracks-audio-and-subtitles).

Sidecar URL: `/api/v2/stream/{sid}/subtitles/{combined_index}{ext}?file_id=F&<identity pin>` (use it
verbatim):

| Ext | Content | MIME |
|---|---|---|
| `.vtt` | Text conversions (SRT, mov_text, …); `convert` mode is always VTT | `text/vtt` |
| `.ass` | ASS/SSA lossless | `text/x-ssa` |
| `.srt?original=1` | Original SRT, only if the client sent `subrip_sidecar_v1` | `application/x-subrip` |
| `.sup` | Embedded PGS, lossless | `application/octet-stream` |

- DVD/DVB bitmap tracks are `burn_in_only`.
- Cue times are absolute **source** time. For `.vtt` only, the client may append
  `timestamp_offset=<s>` (typically `-timeline_offset_seconds`); otherwise apply the offset as a
  subtitle delay in the player.
- Font bundle for embedded ASS: `GET /api/v2/stream/{sid}/subtitles/{n}/fonts?...` is a JSON
  operation returning `{ "items": [{ "name", "data" (base64) }] }`; send
  `Accept: application/json`.
- Sidecar requests need the same bearer and do not count as session activity.
- Stored subtitles (`GET /api/v2/subtitles/{media_file_id}`) are metadata only; they become playable
  as `source: downloaded` inventory entries.

For mpv: `sub-add <base URL + inventory url>` with the current headers; fetch and decode the font
bundle for sidecar ASS. Sources: `silo-server/internal/playback/subtitle_inventory_v3.go:157-323`,
`silo-server/internal/api/handlers/stream.go:345-779`, protocol §8.

### 9.7 LAN "local route"

A LAN route to the same server is HTTPS with a pinned self-signed key (SPKI SHA-256 from
`GET /api/v2/system/connections`; `silo-server/docs/architecture/server-identity.md:119-142`).
The server never tells a client it is on the LAN: the client finds out itself.

`GET /api/v2/system/connections` (account bearer, no profile) answers `server_id`, `current`,
`endpoints[]` and `local_route { spki_sha256, url? }`; `url` is the administrator's `server.local_url`,
and `local_route` is absent when the API port does not answer TLS
(`silo-server/internal/apiv2/system_identity.go:134-150,210-232`). The key is derived from
`SECRET_KEY`, so rotating that key changes the pin; the certificate is made per process for no name.
Client rules (`server-identity.md:126-147`): learn the pin only over a saved HTTPS address without
following redirects; reduce each candidate (`local_route.url`, `_silo._tcp` adverts with a matching
TXT `id`) to private IPv4 (RFC 1918) addresses and try `https://ip:same-port`; accept only the pinned
key; `GET /api/v2/system/identity` there must answer the saved server's id; keep the saved address
as the credential owner, move back as soon as the route fails to connect, check again when the network
changes. Apple implements all of it, Bonjour included, with a 3 s probe, never on cellular, and re-reads
the pin every 15 minutes; its API calls and media both move, media only when it is on the saved origin
(`LocalRouteController.swift:41-56,237-333,488-525`). Android does the same without Bonjour
(`LocalRouteController.kt:62-82`, `LocalRouteInterceptor.kt:21-117`).

The Windows client follows Apple, Bonjour included: `LocalRouteMonitor` checks `local_route.url` first, then the
`_silo._tcp` adverts whose TXT `id` is the server's (`LanAdvertWatch`, browsing while the server has a pin; it keeps
only that server's adverts, at most eight in the order they came, and puts the origin in use or last confirmed first,
so spoofed adverts with the id cannot crowd the genuine one out of the four tried), checks again when such an advert
comes or moves while there is no route (at most every 30 s), `LocalRouteHandler` moves the API calls but sign-in (`/api/v2/auth/`), writes included as Android moves
them, repeating one on the saved address only when the route did not connect and the operation permits a retry
(AI job creation in 9.9 never does). The media proxy (9.4) uses the route too. FFmpeg never sees the pinned
connection. The server keys connection state (`playback/connection`, learned limits, probe results) by the
path a request came over (`local` for a private client address, else a keyed hash of it), and it builds absolute
URLs such as `bandwidth_probe_url` from the address it was reached at.

### 9.8 Subtitle timing and sync

The server can align a subtitle to its file's audio and store a correction that every delivery path applies: original
time t plays at `t * scale + offset_ms`. It works on stored subtitles and on subtitle files next to the media (sidecars,
which it never modifies), named by the inventory's `sync_key` (`stored-{id}` | `external-{sha256}`); embedded tracks
have none. Sources: `silo-server/internal/apiv2/subtitle_sync.go`, `subtitle_sync_targets.go`; the web's
`player/hooks/useSubtitleSync.ts`, `useSubtitleSyncFeedback.ts`, `components/SubtitleMenu.tsx` (TimingControls),
`SubtitleSyncIndicator.tsx`; Apple's `Screens/Player/Subtitles/SubtitleSync.swift`.

- `GET /api/v2/subtitles/sync/status` → `{ "state": "available" | "disabled" | "not_configured" | "unsupported",
  "allowed", "auto_sync", "external", "revision" }`. Sync is offered when `allowed` and `available` (Apple); a sidecar
  only with `external`.
- `GET /api/v2/subtitles/{media_file_id}/sync` → `{ "subtitles": [SubtitleSyncState] }`: every SRT, WebVTT, ASS or SSA
  subtitle of the file that can be synced. `SubtitleSyncState`: `key`, `media_file_id`, `source` (`downloaded` |
  `external`), `stored_subtitle_id`?, `language`, `format`, `label`, `timing` (`{ offset_ms, scale }`), `sync`?
  (the latest job).
- `GET /api/v2/subtitles/{media_file_id}/sync/{key}` → `{ "subtitle" }` with an `ETag` that follows the timing only.
- `POST /api/v2/subtitles/{media_file_id}/sync/{key}` → `202 { "subtitle" }` with a new or the running job
  (coalescing).
- `PUT /api/v2/subtitles/{media_file_id}/sync/{key}/timing` with `If-Match` and `{ offset_ms, scale }` → `{ "subtitle" }`;
  `{ 0, 1 }` restores the original timing. 412 when the subtitle changed since the read.
- A job (`SubtitleSyncJobState`): `id`, `status` (`pending`, `running`, then `synced`, `already_synced`, `no_match`,
  `failed`), `trigger` (`auto` | `manual`), `phase`? (`queued`, `analyzing`, `matching`), `progress`? (0 to 1),
  `failure`? (`subtitle_changed`, `no_audio`, `unavailable`, `error`), `confidence`, `result`? (the timing found),
  `created_at`, `finished_at`. `no_match` leaves the timing alone: the subtitle is most likely for another release.
- Errors: 503 when sync is unavailable, 404 for a subtitle gone, 403 for a viewer the server refuses (demo), 422 for a
  format that cannot be synced, 412 as above.
- Stored subtitles answer `timing` and `sync` too (`StoredSubtitle`), so a new download's automatic sync can be followed.
- The control lane (12.1) sends every session of the file `subtitle_sync_updated` (`file_id`, `sync_key`, `timing`, `job`)
  as a job moves on, and `subtitle_timing_changed` (`file_id`, `sync_key`, or only `subtitle_id` from an older server)
  once a timing changed: the subtitle's URL then serves the new timing.

Granary (`SubtitleSyncApi`, `SubtitleSyncTracker`): follows the playing file, as Apple does, not the session; reads the
list when the inventory gains or loses a sync key and when the subtitle menu opens; polls a running job every 3 s while
no lane event came in the last 4 s, for at most 5 minutes; reset reads the ETag and writes `{ 0, 1 }` with `If-Match`.
A timing change reads the sidecar that shows again from a fresh route and drops the old stream (`sub-remove`); a
burned-in subtitle keeps its timing until the next plan.

### 9.9 AI subtitles

Silo's `docs/subtitles-api.md`, the web player's `SubtitleTranslateModal`, Android's `SubtitleAiCreateV2Api`
and `SubtitleAiReadsV2Api` and Apple's `SubtitleAIController`. All calls use the account and profile that started
playback. File, job and result IDs in these operations are positive decimal strings.

- `GET /api/v2/subtitles/ai/status` gives `enabled` (translation) and `transcribe_enabled` (audio). Each can be
  on without the other. When the read fails the player leaves AI out of the menu.
- `GET /api/v2/subtitles/ai/quota` gives the viewer's transcription allowance. When `limited`, show `remaining`
  of `limit` over `period` (`day`, `week`, `month`). Zero left holds audio requests only. Silo enforces the limit
  even when the read fails. A 429 can also be the separate hourly translation limit.
- `POST /api/v2/subtitles/ai/translate` sends `media_file_id` (the file that plays), `kind`, `source_index`,
  `source_language` (empty for detection), `target_language` and `start_position` (source seconds).
  For `translate`, send the subtitle's `combined_index`. For `transcribe` (empty target) or `transcribe_translate`,
  send the audio ordinal. Granary leaves out `session_id` and follows the saved job like Android.
  A 202 returns `job` and `live_delivery_attached`. It can return an active job or a completed translation
  with its stored track. Silo can normalize the target language.
- `GET /api/v2/subtitles/ai/jobs/{job_id}` returns `job` with `id`, `media_file_id`, `kind`, `source_index`,
  `status` (`pending`, `running`, `completed`, `failed`, `cancelled`), `progress` (0 to 1), `progress_message`,
  `error_message` and `result_subtitle_id` on completion. The player checks job, file, kind and source before
  taking a result. The stored ID identifies the new track in the playback inventory (9.6).
- `POST /api/v2/subtitles/ai/jobs/{job_id}/cancel` takes no body. A 204 acknowledges the request.
  Completion can win, so the player continues reading the job until its final status.

Creation can use the viewer's allowance even if its answer is lost. Granary sends it once, without
authentication replay, local-route fallback or a retry queue. If the result is uncertain, it holds the same
request for the rest of the app run until the viewer explicitly discards it. Moving the playhead does not
clear that hold. Retrying a job read only asks about the original job ID.

### 9.10 Watch Companion

The player's panel with what was just said, recaps of the story and questions about it. The web player
(`web/src/player/companion`) is the reference; Silo's apps have none. All calls use the account and profile that started
playback, and name the movie or episode (`{id}`) and the file that plays (`file_id`). A download, a local file and a channel
have no playback attempt, and no companion.

- `GET /api/v2/capabilities/watch-companion` gives `state` (`available`) and `allowed`, without which there is no button, and
  `recaps` and `ask`, without which those sections are gone.
- `GET /api/v2/watch/{id}/dialogue/lines?file_id&at&language` gives the last lines said before `at` (whole seconds), newest
  first, in the language of the subtitles on screen, else the profile's: `state` (`ready`, `preparing`, `failed`,
  `no_subtitles`), `lines` (`start_seconds`, `text`), `language`, and `fallback` when that is not the one asked for. No AI.
- `GET /api/v2/watch/{id}/companion?file_id&open&at&app_language&original` says where the recaps stand and starts no work:
  `previously`, `last_season` and, with `at`, `so_far`, each with a `state` (`not_started`, `preparing`, `ready`, `empty` with
  a `reason`, `failed`, `off`), its `language` and, where it is not the app's, a `translation`; and `earlier_available`. Last
  season's bullets come only with `open=last_season`, the text as written with `original=true`. An `empty` `previously` with
  the reason `not_an_episode` is a movie. Read again every 3 s while something is `preparing`.
- `GET /api/v2/watch/{id}/companion/earlier?file_id&cursor` pages the episodes before the recap's, newest first.
- `POST /api/v2/watch/{id}/companion/recaps` with `file_id`, `kind` (`previously`, `last_season`, `so_far`),
  `playback_attempt_id`, `app_language` and, for `so_far`, `at_seconds` has the server write a recap, or translate one it
  holds. A 200 is the recap, a 202 one on its way. It can use the server's AI provider, so Granary asks for each recap once per
  attempt and language, and for `so_far` once per 30 s of the title while its section is on screen. A server that is busy or out of reach is asked up to two
  more times; another refusal is final.
- `POST /api/v2/watch/{id}/companion/ask` with `file_id`, `playback_attempt_id`, `at_seconds` and `question` (3 to 300
  characters) answers from the subtitles up to that place: `answer` in plain text with its sources as `[1]`, or null when they
  do not say, `sources` (`n`, `file_id`, `season`, `episode`, `part`, `start_seconds`, `text`) and `coverage`. `preparing` with
  `retry_after_seconds` means the file's subtitles are still read: the same question goes out again then. Anything else is sent
  once and never by itself again. 429 is the hourly limit, 409 a library that is off, 422 a position the server does not know.

The server judges `so_far` and a question by the position it last took for the attempt, so Granary sends a progress report
first and asks for the position in it. Questions and answers are never logged. After `access_changed` (12) Granary drops every
text it read and the answer, and reads the texts again.

## 10. Progress, resume, and completion

All positions in this section are **source-timeline seconds** (see [8.6 Timeline](#86-timeline-model)).
Session progress and stop are playback mutations: bearer token plus the profile headers from
[section 6](#6-profiles-profile-headers-and-client-identification).

### 10.1 Progress samples

`POST /api/v2/playback/{session_id}/progress` (`updatePlaybackProgress`). `session_id` is a
canonical UUID.

| Field | Type | Notes |
|---|---|---|
| `installation_id` | string (UUID), required | From `GET /api/v2/playback/capabilities`. |
| `sequence` | int64 ≥ 1, required | Client-minted, one per sample, per session. |
| `position` | double ≥ 0, finite, required | Source-timeline seconds. |
| `is_paused` | bool, required | The only way the server learns about a pause. |

There is no duration field; the server uses the probed file duration.

`200` returns `PlaybackMutation`: `{ "outcome": "applied" | "replayed" | "stale_sample", "accepted"?: { "sequence", "position", "is_paused" } }`.
`accepted` is the latest committed sample.

Sequence rules (compare-and-set on the attempt row, `last_sequence < sequence`):

- Higher than the last committed sequence → `applied`, even if `position` went backwards (a rewind
  is a valid resume point).
- Lower → `stale_sample`: nothing is written and it does **not** count as a heartbeat; `accepted`
  carries the newer sample.
- Equal with the identical payload → `replayed` (side effects rerun idempotently; counts as
  activity). Equal with a different payload → `409 progress_conflict`.
- Gaps are allowed. A retry must resend the exact same `(sequence, position, is_paused)`.
- The sequence space belongs to the session and continues across replans of that session. A new
  `start` begins a new sequence space.

| Status / problem code | Meaning | Client action |
|---|---|---|
| `422 validation_failed` | Bad body, `installation_id` not a UUID, non-finite position | Bug; do not retry. |
| `409 installation_changed` | `installation_id` is not this server's | Refetch capabilities; start a new attempt. |
| `403 permission_denied` | Session belongs to another account/profile | Leave playback. |
| `404 not_found` | Session unknown, expired (24 h after start or last replan), stopped, or reaped as idle | Session is over. If the viewer is still watching, start a new attempt at the saved position. |
| `410 playback_session_ended` | An administrator ended the session (or the paused timeout did, for a start without `paused_timeout_v1`) | Leave playback; do **not** restart. |
| `410 playback_session_paused_timeout` | The server ended the session after it stayed paused longer than `playback.paused_session_timeout_minutes` (default 15, 0 off), and the start listed `paused_timeout_v1` | Leave playback with "Playback stopped because it was paused for too long." (the web's `web.player.session.endedPausedTimeout`); do **not** restart. |
| `409 progress_conflict` | Same sequence, different payload | Bug. |
| `503 dependency_unavailable` | Store unavailable | Retry the identical sample. |

Server-side effects of an applied or replayed sample: the live session is always updated. The
resume position is updated too (last write wins), but only when the session persists progress:
persistence is off for a session started with `progress_persistence: "client"` and for a session
whose file is one part of a multi-part item (`presentation_part_total` > 1). Such a session
persists nothing at progress or stop (no resume point, completion, history or scrobbles). A
position ≤ 0 is never persisted. Below `playback.min_resume_threshold`
(admin setting, default 5 % of duration) the resume write is skipped. Session progress does
**not** publish a realtime event.

Sources: `silo-server/internal/apiv2/playback.go:200-205`,
`silo-server/internal/api/handlers/playback_service.go:351-477`,
`silo-server/internal/playback/protocol_store_v3.go:44-64,474-509`,
`silo-server/internal/playback/planstore/postgres.go:427-448`.

### 10.2 Liveness: progress is the heartbeat

- The server sweeps every 15 s and ends sessions idle for **45 s** (at least 5 min when a proxy
  node serves the media); the window is **30 min** when the latest sample said `is_paused: true`
  (`silo-server/internal/playback/session.go:405-423`).
- Activity = start, a replan that returns a playable plan, progress (`applied`/`replayed`), HLS
  playlist/segment requests, open progressive streams, valid control-socket frames. Route events,
  `/sync/progress` and subtitle sidecar requests do **not** count.
- Client rule from the protocol: post progress **every 10 s while the session is open, playing or
  paused**. Reporting a pause promptly is worthwhile (it switches to the 30-min window and drives
  watch-provider pause scrobbles).
- An expired session is finalized by the server; later progress gets `404`.

Sources: `silo-server/docs/architecture/playback-protocol-v3.md:309-379`,
`silo-server/internal/playback/session.go:405-423,1003-1029`.

### 10.3 Stop

`DELETE /api/v2/playback/{session_id}` (`stopPlayback`) **with a JSON body** (in .NET, build an
`HttpRequestMessage` with `Content`):

`{ "installation_id", "stop_id", "sequence"?, "position"?, "is_paused"? }`

- `stop_id`: canonical UUID minted **once**, persisted, and reused on every retry.
- `sequence` and `position` appear together or not at all (else `422`). The final sample is applied
  only if its sequence is newer than the last progress, so send it as `last_sequence + 1`.
- The first stop wins. It writes resume and history (neither below `playback.min_resume_threshold`,
  default 5 %), tears down the session/transcode, and denies the stream URLs (`410` afterwards).
- `200 { "outcome": "stopped", "stop_id", "accepted"?, "history_id"? }`. Every later DELETE (any
  `stop_id`, also after expiry or an admin stop) returns `200 { "outcome": "replayed", ... }` with
  the stored receipt. `404` only when the row is unknown or expired.
- If no sample with a position > 0 was ever sent, nothing is recorded.

Sources: `silo-server/internal/apiv2/playback.go:206-212,413-426`,
`silo-server/internal/api/handlers/playback_service.go:523-656`.

### 10.4 What Android does

- Reports every 10 s (`PROGRESS_REPORT_INTERVAL_MS`) while the session is active, paused included;
  no extra reports on pause/seek; first report 10 s after the plan is adopted
  (`silo-android/android-shared/.../player/PlaybackSessionLifecycle.kt:683-749`).
- Keeps the sequence in a durable per-attempt journal starting at 1; saves the pending sample
  before sending; resends an unconfirmed sample verbatim before allocating a new one; validates the
  receipt and sets the local counter to `max(local, accepted.sequence)`
  (`silo-android/shared/.../repository/SequencedPlayback.kt:626-660`).
- After 3 consecutive failed ticks (~30 s) it shows "Playback progress is pending"; `410` leaves
  playback.
- Stop: flushes a final sample, journals a stop with a new `stop_id`, retries up to 3 times
  (250/500 ms backoff) on network errors and `503`; `404` counts as settled. An unsent stop is
  replayed once before the next start for the same server/profile
  (`SequencedPlayback.kt:665-738`, `silo-android/docs/playback/sequenced-api-v2.md:24-49`).
- Android does not use `/api/v2/sync/progress` or `/api/v2/progress`.

### 10.5 Resume

- Source of the position: `GET /api/v2/watch/{id}` → `user_data.position_seconds` (omitted when 0),
  `duration_seconds`, `is_in_progress`, `played`, `last_file_id`
  (`silo-server/internal/apiv2/watch.go:218-231`). `GET /api/v2/progress` lists all progress but has
  no Android caller.
- `start_position` in the start request: **omitted** → the server applies the stored resume point,
  or 0 when there is none or the stored progress carries the watched flag. That flag stays set
  through a rewatch, so watch detail can report `position_seconds`, `is_in_progress: true` and
  `played: true` while an omitted start begins at 0: **send the position explicitly to resume**.
  **Present** → exactly that position, `0` = start over. Range 0–31,536,000.
- Android sends an explicit override (`0.0` for Start Over); otherwise `position_seconds` minus
  the resume rewind (client-local `player.resume_rewind_seconds`, default 7 s, applied only when
  the position is ≥ 30 s); it omits `start_position` when there is no saved position. It picks the
  version from `user_data.last_file_id` (`silo-android/androidApp/.../MobileVideoPlaybackStarter.kt:236-318`).
  The rewind is never applied to Start Over, a Watch Party (the room's position), a retry or session renewal, a version
  switch or a move to the next episode, which starts at 0 (`suppressResumeRewind`; `PlaybackStartPosition.kt`,
  `applyResumeRewind`), and the result is clamped at 0. An On Deck pick in the player is an ordinary resume and is
  rewound (`PlayerViewModel.playOnDeckItemNow`).
- Granary keeps `player.resume_rewind_seconds` on the PC only (`resume_rewind_seconds` in `playback-device.json`, set
  under Settings → Playback → This PC, 0 to 30) and writes nothing to the server. Its default is **0**, not the
  contract's 7: the owner's choice, because viewers expect the exact point. A file without the key, or with a value
  that is not a whole number from 0 to 30, reads as 0, and a save keeps to 0 to 30. Granary rewinds as Android does: Up Next starts the next episode
  at 0, and the player's previous and next episode buttons (also in the taskbar preview and on the media keys), which
  resume as the web player does, resume exactly (`PlayRequest.ResumeWithoutRewind`). Every other resume, On Deck in
  the player included, is rewound.
- `DELETE /api/v2/progress/{media_item_id}/position` (`clearResumePosition`) resets a movie or
  episode resume point to 0 (gate on `GET /api/v2/progress/capabilities` → `clear_resume_position`).
- `POST /api/v2/sync/progress` (batch, **milliseconds**) carries the progress of a download played
  from this PC (14.7); streamed playback reports through its session. The progress bootstrap
  snapshots are not used.
- **Multi-part items** (a version with `presentation_part_total > 1`, grouped in watch detail's
  `playback_variants[{ variant_id, parts[{ part_index, versions[], default_file_id }], part_count, total_duration_seconds }]`):
  session progress persists nothing for them (10.1). Resume must then be reported item-absolute
  through `POST /api/v2/sync/progress` (`items[{ media_item_id, position_ms, duration_ms }]`); an
  omitted `start_position` maps the stored absolute resume onto the right part
  (`silo-server/internal/api/handlers/playback_v3.go:3680-3756`). No reference client does this for
  video; the MVP follows them (13.4).

### 10.6 Completion and "next up"

- The **server** decides completion: `position / file_duration > playback.watched_threshold`
  (admin setting, default 90 %), or a position at or past the played file's end credits, whichever comes
  first, checked on every applied sample and at stop, and before the min-resume floor. The end credits are
  the last `credits` marker that starts in the file's tail window (the last 450 s or 40 % of an episode,
  the last 900 s or 25 % of anything else) and before its end; they count only for the file the session
  streams (`markers.CreditsLimits.EndCreditsStart`, `userstore.ProgressThresholds.Watched`, silo-server
  47a85e4). On completion the resume position resets to 0
  (`silo-server/internal/userstore/threshold.go`,
  `silo-server/internal/userstore/pgstore/progress.go:63-94`). `/sync/progress` names no file, so there
  only the percentage applies: a download's position in its end credits is sent as its whole length
  (`Playback/EndCredits`, as silo-apple 82b9bfab and silo-android 137fca310 do).
- The client only has to send a final sample near the end; explicit marking is not required.
- `POST /api/v2/watched/{id}` / `DELETE /api/v2/watched/{id}` (`markWatched` / `unmarkWatched`,
  `204`) are for manual UI actions. Unmark also clears the resume position. `markWatched`,
  `unmarkWatched` and `clearResumePosition` are tagged `non_retryable`.
- Android opens "Up Next" at `duration − playback.next_up_prompt_seconds` (default 30); auto-advance follows `playback.auto_play_next` (default
  true). Advancing stops the current session and starts the next episode at 0; the next episode is
  resolved on the client from the current season's episodes plus those of the next regular season
  (`silo-android/androidApp/.../PlayerViewModel.kt:3003-3019,5510-5721`). Details in 10.7.

### 10.7 Next episode

No v2 operation returns a next episode, and `/watch` has none. Android and Apple resolve it the
same way:

1. **Resolve**: `GET /api/v2/catalog/series/{series_id}/seasons` and
   `.../seasons/{current}/episodes`; add the episodes of the lowest-numbered later season that is
   not specials (`is_specials`). The next episode is the smallest (season, episode) strictly after
   the current one (`silo-android/shared/src/commonMain/kotlin/org/siloserver/silo/playback/NextEpisodeResolver.kt:24-34`).
   A multi-part item plays its next part before moving on. Granary reads these episodes with `still_width` set to the
   widest the Playing Next screen draws the still (400 px high in 16:9, at the display's scale), as the web reads them for
   that screen (`web/src/lib/artworkWidths.ts`, `upNext`); without it the server sends a card's still (7.10).
2. **Prompt**: when playback crosses `duration − playback.next_up_prompt_seconds` (default 30; 0 = only at the end)
   going forward. A credits marker does not move it (silo-server `docs/settings-api.md`, "Next Up"; Android's
   `NextUpPrompt.kt`). Resuming or seeking past it does not trigger it. With `playback.next_up_enabled` false there is
   no prompt, countdown or advance, whatever `playback.auto_play_next` says: the player closes at the end. A shuffle
   keeps its queue. `playback.auto_play_next_preview` ("Show a preview of the next episode while credits play.") has no
   effect in Silo's own clients. In Granary it moves the prompt to the start of the end credits, the last credits marker in
   the file's tail ([10.6](#106-completion-and-next-up)); the seconds then count only after that start, for a
   viewer who sought past it. Without such a marker, or with `playback.auto_skip_credits` on, the seconds alone count.
3. **Countdown**: only if `playback.auto_play_next` (default true) and the unattended-advance streak
   is below `player.passout_threshold` (client_local, default 3, 0 = off; in Granary, `passout_threshold` in
   `playback-device.json`, set under Settings → Playback → This PC). It runs 10 s (Granary's own
   `next_up_countdown_seconds` in `playback-device.json` has 5, 15, 20 or 30 instead) from the end of the file, or, with
   Granary's own `counts_down_at_credits` in `playback-device.json` (off by default, no server key), from the start of the end
   credits where that start opened the prompt: a pause stops it and playing on starts it again, and after a seek, or back in the
   video, the credits play to the end. "Play now"
   resets the streak; going back to the video hides the prompt until the end, which then waits,
   unless the viewer skips the credits (or a preview) after that: they go on, so the end counts down, as in the Apple app.
4. **Advance**: stop the current session (DELETE with the final sample), then `GET /watch/{next}`
   and a new start with a fresh `playback_attempt_id`, explicit `start_position: 0` and no resume
   rewind. Carry the audio/subtitle choice over by language, forced flag and codec (never by index),
   or rely on the saved preferences that the next episode's watch detail returns in `effective_*`.

### 10.8 Shuffle

Every request uses the profile that started the shuffle. A server without the capability or a failed capability read
leaves Shuffle hidden. Calls that return picks ask for `?image_size=large`, as the web's `api/v2/shuffles.ts` does.

| Method and path | Request and result |
|---|---|
| `GET /api/v2/shuffles/capabilities` | Require `state: "available"`, `allowed: true` and the scope kind in `scope_kinds`. |
| `POST /api/v2/shuffles` | Send `{"scope":{"kind":"library","id":"1"}}` or another scope below. A `201` starts a shuffle. Never retry a create automatically. |
| `GET /api/v2/shuffles/{id}` | Recheck the next pick when the prompt opens. The server may replace a title the profile can no longer play. |
| `POST /api/v2/shuffles/{id}/skip` | Pick Another sends `{"next_content_id":"…"}` to replace the offered pick. |
| `POST /api/v2/shuffles/{id}/advance` | Send `{"from_content_id":"…"}` with the title that played. Play the returned `current` from zero. |
| `DELETE /api/v2/shuffles/{id}` | Stop shuffling, `204`. Back leaves the shuffle on the server. |

A `library` scope uses a movie, TV or mixed library's id. `series` and `season` use the catalog content id.
`library_collection` and `user_collection` use the collection id. Each shuffle response gives its `id`, a `scope`
with `kind`, `id`, `title` and optional `parent_title`, and the catalog cards `current` and `next` (7.2). The
picks' watch state controls spoiler protection. Every pick starts at zero even if it has `position_seconds`.

The server acts on a change only while the named item is still in the indicated position, so a retry after a lost
response cannot skip a title. A `409` means nothing can play. If the next pick is the title on screen there is
only one playable item and the player shows Finished. Other read failures keep the last pick for the server to
check again on advance. Access to another profile's shuffle or an inaccessible scope returns `404`.

## 11. Markers, intro skip, chapters, and trickplay

### 11.1 Where markers come from

The playback start decision contains **no** markers or chapters. The watch detail carries them:
`GET /api/v2/watch/{id}?file_id=<playing file>` returns per version:

- `marker_segments[]`: `{ "kind": "intro" | "credits" | "recap" | "preview", "start_seconds", "end_seconds", "thumbnail_url"?, "thumbnail_thumbhash"?, "thumbnail_capture_seconds"? }`,
  in source-time order. A kind may occur more than once; act on the range that contains the
  current position.
- Singular `intro`, `credits`, `recap`, `preview` objects
  `{ "start_seconds", "end_seconds", "source"?, "provider"?, "confidence"?, "algorithm"? }` as compatibility
  projections (one range each).
- Where a range came from, beside it on the singular object (`silo-server/internal/apiv2/watch.go:178-195`), item level
  and per version. The file keeps one origin per kind, so every occurrence of a kind in `marker_segments` shares it, as
  the web takes it (`web/src/player/utils/watchPageMarkers.ts`, `provenanceOf`). `source`: `scanner` (Silo's own
  detection), `plugin` or `online` (a provider), `s3`, `manual` (a person). `provider`: a capability id (`introdb`,
  `built_in`) or, from a plugin, `plugin:<installation id>:<capability id>`; absent for Silo's own detection.
  `confidence`: 0 to 1 on the source's own scale, so only comparable within one source; **absent** when nobody rated
  the range, and a rated 0 is sent as 0. `algorithm` (`chromaprint:v4`, `introdb:v4`) is not read. A server from before
  leaves all four out. Granary reads them into the skip pill's line ([6.6](#66-settings-the-client-reads); the web's
  `lib/markerProvenance.ts`).

Use the entry of the version that is actually playing (`source.media_file_id` in the plan). The
item-level singular fields mirror one selected file: the `file_id` version when it is one of the
item's versions, otherwise the first playback variant's default file; they fall back to the first
version with that kind only when nothing was selected
(`silo-server/internal/catalog/detail.go:4194-4206`). Read the per-version entry anyway, so a
version switch never depends on the server's pick. Passing `file_id` also makes the server fill
that file's on-demand markers. Ranges are `[start, end)` in
source seconds.

Dedicated reads, if needed: `GET /api/v2/markers/files/{file_id}` (preferred) and
`GET /api/v2/markers/items/{item_id}` (picks the first accessible file) return `FileMarkers`:
`file_id`, `marker_segments`, and `intro`/`credits`/`recap`/`preview` as
`{ "start_seconds"?, "end_seconds"?, "source"?, "provider"?, "confidence"?, "algorithm"?, "detected_at"? }`
(`{}` when absent). Sources: `silo-server/internal/apiv2/markers.go:21-48`,
`silo-server/docs/markers-api.md:202-248`. The answer to a save (`PUT /api/v2/markers/files/{file_id}`) is read the same
way, its `source`, `provider` and `confidence` included: a marker a person set is `manual` with confidence 1.

During playback, the per-session control socket can push `markers_updated` (see
[8.9](#89-control-socket-optional)); Android re-reads `getWatchState(file_id)` after a reconnect or a
replan to another file. `marker_thumbnail_ready` (`{ session_id, file_id, kind, start_seconds, end_seconds,
thumbnail_url, thumbnail_thumbhash?, thumbnail_capture_seconds }`) brings a segment's picture once the server took it, only
to an attempt whose start listed `marker_thumbnails_v1` in `client_features` (`chapter_thumbnail_notifier.go`), as
Granary's does.

### 11.2 Intro-skip mode

Setting `playback.intro_skip_mode`: `never` | `ask` | `always`, **default `ask`**; scopes `profile`
and `profile_device`, resolved `profile_device → profile → default`
(`silo-server/contracts/settings/v1/manifest.json:615`).

- Read: `GET /api/v2/settings/values/effective?keys=playback.intro_skip_mode` →
  `items[{ key, value, source, scope? }]`, `revision`.
- Write: `PUT /api/v2/settings/values/playback.intro_skip_mode?scope=profile_device` with
  `{ "value": "always" }` (Android writes at `profile_device` scope).
- Both the read and the write need `X-Profile-Id` **and** `X-Silo-Device-Id`: for a key that
  allows `profile_device`, a missing device header is `422 validation_failed` at
  `header.X-Silo-Device-Id` (the server does not fall back to the profile value). The `device_id`
  query parameter is no substitute; it names *another* registered device of the profile.
- Related keys: `playback.auto_skip_credits` (false), `playback.auto_skip_recap` (false),
  `playback.auto_play_next` (true), `playback.next_up_prompt_seconds` (30, range 0–120),
  `playback.auto_play_next_preview` (false).
- The deprecated `playback.auto_skip_intro` (bool) is mirrored for one release; use it only when the
  settings contract revision is below 7.

Behaviour (`silo-server/docs/design/2026-08-16-intro-skip-mode.md:106-197`), with a 10 s wall-clock
timer. The design on silo-server's main still says 5 s (`INTRO_PROMPT_SECONDS = 5`, as the web's
`useIntroSkipPrompt.ts`); its 2026-11-23 amendment (branch `feat/timed-segment-pills`, d0129e269) makes it 10 s for
every pill, and Silo's apps ship that (silo-apple `IntroSkipPrompt.promptSeconds`, silo-android
`DEFAULT_COUNTDOWN_SECONDS`, silo-roku `PROMPT_MS`). Granary follows the apps:

- `never`: nothing.
- `ask`: entering the intro shows "Skip Intro". Selecting it seeks to `end` and resolves the intro;
  Back hides and resolves it. A timeout hides the pill **without** resolving, so seeking back in
  offers it again. Seeking out hides it; seeking back in restarts the timer. After the timeout,
  while still inside, "Skip Intro" returns **without a timer** whenever the controls show and hides
  with them; it takes no focus, gives up the timed pill's, and claims Select/Back only while it
  has focus (web: `useIntroSkipPrompt.ts` `expiredKey`, silo-server #3511).
- `always`: entering the intro seeks to `end` immediately and shows "Intro skipped / Watch Intro".
  Selecting it seeks to `start` and resolves; the timeout resolves.
- Shared: a resolved intro never prompts again in that session. Pause freezes the timer;
  not-playing states shorter than 1500 ms count as rebuffering and are ignored. The timer starts
  only once playback is actually running.

- Recap and credits (the amendment's "Recap and credits pills"; silo-apple 69925d9f, silo-android
  bf1c795d7, silo-roku 9b1bccc): "Skip Recap" / "Skip Credits" follow the `ask` table whatever
  `intro_skip_mode` says, in one press: the timer runs out → hidden and **not** resolved, back without a
  timer with the controls; Select or Back on the timed pill resolves the range, as does an automatic skip.
  At most one pill: one that falls due under the intro's pill waits and starts its full timer when it
  shows; one that showed is covered by the intro's pill with its timer frozen. The Next Up screen hides it
  and freezes it too. Credits that run to the end keep the client's end-of-file path. The amendment
  applies the same table to the web's Skip Preview, which Granary has, so its preview pill is timed too.
  `auto_skip_recap` and `auto_skip_credits` stay booleans.

Android (`silo-android/shared/.../domain/player/IntroAutoSkipController.kt`) keys an intro by
`sessionId:fileId:start:end` and uses only the singular `intro` of the playing version (so a second
intro segment is never offered); a second controller drives the recap and credits pill on the same rules.

### 11.3 Chapters

Chapters exist only in version metadata: `WatchFileVersion.chapters[]` in `getWatchState` and
`FileVersion.chapters` in catalog detail/versions:
`{ "index", "title", "start_seconds", "end_seconds", "source": "embedded", "thumbnail_url"?, "thumbnail_thumbhash"? }`
(`silo-server/internal/apiv2/watch.go:168-176`). mpv reads container chapters itself on direct play,
but not through HLS remux or transcode routes, so the client should use the server list.

The server takes the pictures when a file plays (`playback_v3.go`, `QueuePriorityFileAtPosition`), so a file nobody
watched before starts without them. Each one then comes over the control socket as `chapter_thumbnail_ready`
(`{ session_id, file_id, chapter_index, thumbnail_url, thumbnail_thumbhash? }`, `file_id` a number, `chapter_index` the
chapter's `index`), as the web player takes it (`WatchPage.tsx`, `patchChapterThumbnail`). Such an address, and a marker
picture's (11.1), is signed for 15 minutes (30 at most). The server sends a picture only while the socket is open and never
again, so Granary reads the watch detail again when the socket opens while pictures are missing.

### 11.4 Trickplay (optional)

When a version has `trickplay_available: true`:
`GET /api/v2/watch/{id}/trickplay?file_id=` →
`{ file_id, interval_ms, thumbnail_width, thumbnail_height, tile_columns, tile_rows, thumbnail_count, sheets[{ index, url }], expires_at }`;
`404 not_found` when there are no previews. Sheet URLs carry their own authorization, so send no
bearer header: each is either a signed root-relative `/api/v2/artwork/<key>?exp=<unix>&sig=<sig>`
path (resolve it against the server as for other artwork, [7.10](#710-images)) or an absolute
presigned S3 URL. Refetch after `expires_at`. Thumbnail `i` is on sheet
`i / (cols·rows)`, column `i % cols`, row `(i % (cols·rows)) / cols`
(`silo-server/internal/apiv2/watch_trickplay.go:60-110`). Android does not implement trickplay.

The server makes previews in the background, newest files first; its task looks for new files every 15 minutes
(`queue_seek_previews.go`), and no event says when a file has them. Granary therefore asks again every 5 minutes while
the playing file has none, which the web player does not.

A download (14) reads the previews of its manifest's `media_file_id` with the same request while the server answers and
the watch detail lists that file with `trickplay_available`, bound to the download's account and profile as its watch
detail is (`WatchApi.GetTrickplayAsAccountProfileAsync`; refused unsent once another acts, `ProfileChangedException`). The
id names the catalog file the download was made from, also for a remuxed or transcoded copy, whose timeline is the same
(the server's `prepare_file.go` cuts nothing). The same read, with the download's assets, keeps the set in the download's
folder: every sheet is fetched once, without credentials, and the set is read from the disk from then on, also offline
(docs/architecture.md, "Assets"). A `404` there means the file has none.

## 12. Realtime events

`/api/v2/events/ws` keeps Home and detail views fresh; a minimal client can skip it and refetch on
navigation.

- Ticket: `POST /api/v2/events/ws-ticket` (bearer, optional profile headers) →
  `{ "ticket", "expires_in" (≤ 30 s), "max_connection_seconds": 300, "protocol": "silo.events.v2" }`.
  Single use; never reuse a ticket to reconnect.
- Connect: `GET /api/v2/events/ws` with
  `Sec-WebSocket-Protocol: silo.events.v2, silo.ticket.<ticket>`, then within 5 s send
  `{ "type": "subscribe", "channels": [...] }`, or declare the channels on the URL
  (`?channels=user_state,catalog`), which needs no subscribe frame. A connection with no accepted
  channel after 5 s gets an `error` frame and close code 1008.
- Frames: `hello`, `subscribed { channels, rejected }`, `snapshot`,
  `event { channel, event, event_id, timestamp, data }`, `error`. The connection lasts at most
  5 min or until the token expires; `{ "type": "access_changed" }` followed by close code 4001 means
  refetch and reconnect.
- Useful events: `user_state.changed { profile_id, content_id, series_id?, change }` (change ∈
  `progress`, `watched`, `favorite`, `watchlist`, `history`, `home_dismissal`, `not_interested`;
  only on a profile-bound ticket), `user_settings.changed { key, scope, profile_id? }` (no value;
  re-resolve), `catalog.item.changed`, `catalog.library.changed`. The `catalog` channel repeats
  each change under legacy names (`metadata.updated`, `library.changed`, `library.item_added`), so
  act only on the `catalog.*` names or debounce refetches.
- Session progress on another device publishes **nothing**; Continue Watching on another device only
  changes after a refetch.

Android uses it only to refresh Home: it subscribes to `user_state` and `catalog` and refetches Home
on `subscribed`, on any catalog event, and on a `user_state` event for the active profile, behind a 2 s
debounce, reconnecting after 1 s doubling to 30 s (`silo-android/shared/.../network/HomeRealtimeClient.kt`,
`repository/HomeRealtimeCoordinator.kt`). The web (`components/RealtimeEventsProvider.tsx`) subscribes
`catalog`, `user_state` and `notifications` (plus `user_settings` and the administrator channels) after
`hello`, refreshes Home at once on a membership change but once per 30 s window on `progress`, batches
catalog events over 2 s, keeps the unread badge from the `notifications` snapshot (≤ 25 unread rows, a
lower bound) and from `notification.created` / `notification.read`, and reconnects after 1 s (at once
after `access_changed`). Sources: `silo-server/docs/realtime-api.md:23-106`,
`silo-server/internal/api/handlers/events_ws.go:735-739`.

Granary (`Realtime/EventsLane`, `Realtime/RealtimeEvents`): one connection per signed-in profile, opened
with the window and replaced on a profile or server switch, none while signed out. A profile-bound
ticket (bearer and profile headers, no body), the protocol and `silo.ticket.<ticket>` offered, `subscribe`
to `catalog`, `user_state`, `notifications`, `tv` after `hello`, and for an administrator account also to `sessions`,
`tasks`, `scans` and `download_preparations` (12.3), unless the profile switched its activity indicator off. While off,
only the Libraries page requests the extra `scans` channel during its visit. The
server writes `hello` first, before it reads anything, with
`available_channels`: what this connection may subscribe to (`events_ws.go`, `allowedChannelsForClaims`). Granary asks
only for the wanted channels that list names; a `hello` without the list, or with none of the wanted channels in it,
is asked for all of them and the `subscribed` answer decides. The connection ends with
`max_connection_seconds`; a lost one comes back after 1 s, doubling to 30 s until one subscribes and holds
longer than 1 s, and at once after `access_changed` or close code 4001 on a connection that held that long
(one closed sooner waits like any loss, so a server that closes every connection is not asked in a loop).
A server answering the ticket with 404 or 501 gets no lane until the next sign-in, profile switch or start.

Frames are taken whole up to 1 MiB. A larger one does not end the connection: the socket keeps its first 4 KiB and
drops the rest, and the frame is handed on with its `type`, `channel` and `event`, which the server writes before
`data`, and without a payload (`EventsFrame.IsCut`). Only an administrator's `sessions` frames get that large: the
snapshot and every `sessions.replaced` carry up to 200 rows of the older row shape, about 2 KB each with ordinary
titles (0.4 MB), about 4 KB with long ones (0.8 MB), and titles have no upper bound. Granary reads those frames only
as a cue to re-read `GET /admin/sessions`, so nothing is lost with the payload.

For the same reason a frame that is only such a cue is never kept whole, whatever its size: every `event` and
`snapshot` of `sessions` and `tasks`, and of `download_preparations` all but `download_preparation.progress`
(`EventsFrames.IsCue`). Once such a frame is longer than its first 4 KiB, the socket asks what its head names and
drops the rest as it arrives (`EventsFrames.TakesWhole`), so a `sessions.replaced` costs a 4 KiB buffer instead of the
whole snapshot each time a stream changes; a shorter one is parsed without its `data`. Frames of every other channel
are taken as before.

What it does:
- `user_state.changed` for the profile (`progress` aside), any `catalog` event, `access_changed`, and a
  later connection back after more than 5 s without one (the lane's first has no gap): one
  `ViewerStateChanges.Report()` once the burst has been quiet for 2 s, at most 30 s after its first change. A
  burst of only `catalog` events and `access_changed` is reported as the catalog's alone (`ReportCatalog()`):
  Home reloads for it as for any, while a title's page that shows reads nothing for it (its Play pill and progress
  are the viewer's state). Home reloads in place while shown; other pages compare the version on their next visit.
- `user_state.changed` with `progress`: one report per 30 s window, none while this app plays.
- Echoes: the events name no device, so Granary's own changes come back. News of the profile's state within
  5 s of a change the app reported itself is dropped, and a reload waiting only for such news is dropped
  when the app reports (its own reload covers it); a waiting catalog or access change still reloads.
- Any `notifications` event or snapshot: the sidebar's unread count is read again after 1 s of quiet
  (`GET /notifications/unread-count`), rather than counted locally.
- `tv`: the snapshot (`{ "lineup_revision" }`), `tv.guide_changed` and `tv.collections_changed` go on to Live TV at once
  (`LiveTvChanges`). The first two read the capability again, for the sidebar entry and the page; the page on screen
  compares the revision with the one it holds and reads what is out of date. A server without Live TV rejects the channel.
  `tv.session_ended` (`{ "session_id", "channel_id", "reason" }`) tells the player that its live channel is over.
- Left out: `user_settings` (card badges and other profile settings are read on sign-in and profile
  switch), the web's toasts for new notifications, the open inbox's own list (only the count follows),
  the request lists, the channels `jobs`, `settings` and `history_import`, the playback sessions' lifecycle
  events (Admin → Activity still polls), and the web's reconnect with a growing wait when `notifications` is
  rejected with `profile_required` (logged; the other channels go on).

### 12.1 Playback control lane

Each playback session has a control socket of its own, which the web player and Android keep while a title plays; an
administrator's pause, stop, terminate and message (7.16) reach a player only through it, and without one the session
reports `has_playback_control: false`. Sources: `silo-server/docs/realtime-api.md` ("Owner-bound playback control
handshake (v2)"), the web's `player/hooks/usePlaybackRealtime.ts` and `player/realtime-protocol.ts`, Android's
`network/PlaybackRealtimeClient.kt` and `playback/PlaybackCommandDispatch.kt`.

- Ticket: `POST /api/v2/playback/sessions/{session_id}/control/ws-ticket` (bearer and profile headers) with
  `{ "installation_id"? }` → `{ "ticket", "expires_in" (≤ 30 s), "max_connection_seconds" (14400), "protocol":
  "silo.playback-control.v2" }`; single use, for the caller's own session only (403 otherwise, 409 for another
  installation, 404 for an unknown session, 410 `playback_session_ended` for any stopped attempt, an expiry included, and
  410 `playback_session_paused_timeout` when the paused timeout ended an attempt that listed `paused_timeout_v1`).
- Connect: `GET /api/v2/playback/sessions/{session_id}/control/ws`, offering `silo.playback-control.v2` then
  `silo.ticket.<ticket>`; the server selects only the protocol. No token in the URL, no bearer header. Frames over
  64 KiB close it (1009).
- Once open the player sends `{ "type": "hello", "session_id", "client": { "name", "version" }, "capabilities": {
  "commands": [...] } }`; the server issues only the commands named. A command is `{ "type": "command", "command_id",
  "session_id", "name", "payload", "issued_by": { "kind": "admin" | "server" } }`; the player answers `{ "type": "ack",
  "command_id", "session_id", "status": "accepted" }`, does it, then `{ "type": "result", …, "status": "completed" |
  "rejected", "error"? }`. A pause, resume or stop not confirmed before its deadline ends the session.
- Commands: `pause`, `unpause`, `play_pause`, `seek` (`position` | `position_seconds` | `seconds`), `set_volume`
  (`volume` | `level`, 0 to 1), `stop`, `terminate`, `display_message` (`title`?, `message`), `server_restarting`,
  `server_shutting_down`; also `play_media`, `set_audio_track`, `set_subtitle_track`, `plan_invalidated`, which
  Granary does not announce. Of the events (`type: "event"`: `markers_updated`, `subtitle_ready`, …) Granary follows
  `subtitle_sync_updated` and `subtitle_timing_changed` (9.8), `chapter_thumbnail_ready` (11.3) and
  `marker_thumbnail_ready` (11.1), and ignores the rest.
- Granary (`PlaybackControlLane`): a lane per session that plays, a fresh ticket per connection, back after 0.5, 1, 2,
  5, 10, then 30 s; none on a server that answers the ticket with 404, 501 or 503, and none after an administrator's
  terminate. A ticket refused with 410 `playback_session_paused_timeout` ends the lane and the playback with the
  paused-too-long notice, as Silo's apps and web player do; one refused with 410 `playback_session_ended` is asked for
  again, as the progress report decides whether that session expired or was ended. Stop and terminate answer first and then end playback with the administrator's words ("An administrator
  stopped / ended this playback session.", or their own message); a message shows as the web's notice for 8 s.

### 12.2 Watch Party rooms

A room plays one title for its members in sync; the server keeps the room's clock and position and sends each member
the commands its player runs. Sources: `silo-server/docs/realtime-api.md` ("Watch Together" sections),
`docs/architecture/watch-together-rooms.md` and `watch-party-synchronization.md`, the web's `api/v2/watchTogether*.ts`,
`player/hooks/useWatchTogetherRoomConnection.ts` and `useWatchTogetherPlaybackSync.ts`, Android's
`shared/.../watchtogether/RoomPlaybackBinding.kt` and `RoomCatchup.kt`.

- `GET /api/v2/watch-together/capabilities` → `{ state, allowed, socket_protocol ("silo.room.v2" or ""),
  staged_selection, stop_playback, lobby_ready, connection_replaced, picker, member_state, selection_mode_switch, … }`;
  rooms are offered only when `state` is `available`, `allowed`, and the protocol is `silo.room.v2`.
- `POST /api/v2/watch-together/rooms` `{ room_id (a client UUID: a retry answers the same room), selection_mode:
  "host_pick" | "vote" }` (both required, `WatchTogetherCreateInputBody`; Granary sends the hub's choice, `host_pick`
  unless Everyone votes is chosen) → `201 { room, room_access_token }`. `POST /api/v2/watch-together/join` `{ code }` or
  `{ join_token }` (the token of an invitation link, which wins) → `{ room, room_access_token }`. The host's
  snapshot carries `invite_path` `/rooms/join?token=…` (`silo-server/internal/watchtogether/service.go`
  personalizeSnapshot), the web's invite route, which forwards to `/rooms?token=…` (`WatchPartyInvite.tsx`); Granary
  takes a token only from a link to the active server's own scheme, host and port with the path `<base path>/rooms/join`
  or `<base path>/rooms`, or from either path alone.
  `GET /api/v2/watch-together/rooms/{id}` with `X-Room-Token` reads it and renews the proof. The proof (and the
  room's `invite_path`, which carries the join token) is a credential: never logged.
- The room: `room_id`, `code` (eight letters), `phase` (`lobby` | `playing` | `ended`), `playback_state` (`idle` |
  `waiting` | `paused` | `playing`), `selection_mode`, `guest_control_policy` (`host_only` | `guest_play_pause`),
  `self_role` (`host` | `guest`), `selection_revision` (the playback epoch), `generation` (every change; an older
  snapshot is stale), `anchor_position_seconds` at `anchor_updated_at`, `is_paused`, `selected_content_id`,
  `selected_file_id`, `attached_session_id` (this member's, as the server has it), `invite_path`, `self_ignore_wait`,
  `members[]` (`user_id`, `profile_id`, `display_name`, `is_host`, `is_self`, `connected`, `lobby_ready`, `is_ready`,
  `is_buffering`, `is_syncing`). Over HTTP `user_id` and `selected_file_id` are strings; the socket's snapshot sends
  them as numbers (the server's own snapshot struct), so both are read either way.
- Host only (profile authority, no proof): `PUT …/{id}/staged-selection { content_id }` (the lobby shows it),
  `POST …/{id}/playback/start` (plays what is staged: phase `playing`, a new revision, the barrier `waiting`),
  `POST …/{id}/playback/stop` (back to the lobby, still staged), `PATCH …/{id}/policy { guest_control_policy }`,
  `PATCH …/{id}/selection-mode { selection_mode: host_pick | vote }` (in the lobby only: drops the staged title and
  every lobby ready; suggestions and votes stay). Each answers the room and a renewed proof; none is retried.
  `DELETE …/{id}` ends it for everyone → `204`, not retried either. A room that had ended already answers `409
  conflict`, one that is not there `404 not_found` (`silo-server/internal/apiv2/watch_together_close.go`); Granary
  takes both as ended, as Android's `WatchTogetherRepository.closeRoom` takes the 409. Another 409
  (`capability_disabled`) is a failure.
- Suggestions (every member, with `X-Room-Token`): `GET …/{id}/suggestions?limit=100&cursor=` → `{ items[], page {
  has_more, next_cursor } }` in creation order, each `{ id, room_id, suggester_user_id, suggester_profile_id,
  content_id, content_type (movie | episode), title, subtitle, poster_url, note, vote_count, voted_by_me, created_at
  }`; clients rank them by votes, then the oldest. `POST …/suggestions { suggestion_id (a client UUID), content_id,
  content_type, title, subtitle?, poster_url?, note? }` → `201 { suggestion_id }` (a series goes in as one of its
  episodes: title the episode's, subtitle "Series · S1 E2"); `POST|DELETE …/suggestions/{sid}/vote` → 204 (an
  existing state is no error; votes are per suggestion, not one per member); `DELETE …/suggestions/{sid}` (the
  suggester's own, or any as the host) → 204. After each, the client reads the list again, also after a failure that
  was not a clear 4xx (the change may have gone through); a retried suggestion keeps its `suggestion_id`, so it is
  not made twice. A list read over HTTP while a newer `suggestions_update` arrived gives only this profile's votes. The host's `POST
  …/suggestions/promote { suggestion_id }` plays any suggestion for everyone (`vote_host_override`), answering the room.
  The socket's `suggestions_update { suggestions[] }` carries the list with every `voted_by_me` false (and numeric
  `suggester_user_id`): a client keeps its own votes from what it knew.
- From a title's page (the web's `StartPartySheet.tsx`), offered only while the capabilities say `staged_selection`
  (Android's `watchPartyHostingOffered`): the sheet first reads the host's saved choice with `GET
  /api/v2/settings/values/effective?keys=watch_party.guest_control_policy` (`guest_play_pause` or `host_only`, profile
  scope), which the server gives the next room it creates for that profile
  (`silo-server/internal/watchtogether/guest_control_preference.go`). Then `POST …/rooms` with the chosen mode; `PATCH
  …/{id}/policy` where the room's policy differs from the switch, or the host flipped the switch to a value not saved
  yet (the v2 route saves a policy it applied as the host's next choice, `UpdatePolicyAndRemember`); an unread saved
  choice sends nothing and says what the room has. A host-pick room then gets `PUT …/{id}/staged-selection {
  content_id }`, a vote room the title as its first suggestion (`POST …/suggestions`, which the web's room page sends on
  arrival). A refused policy, stage or suggestion keeps the room. Each step is for the server and profile of the click.
- Picker (with `X-Room-Token`): `GET …/{id}/picker` → `{ members, continue_together[], watchlist_union[] }`, each
  entry `{ item (a catalog card), members[] { user_id, profile_id, display_name, position_seconds?,
  duration_seconds? }, next_up? { content_id, season_number, episode_number, title?, member_count } }`, computed over
  the connected members. `POST …/{id}/member-state { content_ids (1–200) }` → `{ members, items[] { content_id,
  members[] { user_id, profile_id, state (unseen | in_progress | watched), position_seconds?, duration_seconds?,
  on_watchlist } } }`.
- Socket: `POST …/{id}/ws-ticket` with `X-Room-Token` → `{ ticket (43 URL-safe characters), expires_in,
  max_connection_seconds (300), protocol }`; connect `GET …/{id}/ws` offering `silo.room.v2` then
  `silo.ticket.<ticket>`, nothing in the URL. The server closes it after five minutes; a fresh ticket opens the
  next at once, the room staying connected meanwhile (a frame sent in that moment is not sent: a transport request
  says the room is reconnecting). A lost connection comes back after 0.5, 1, 2, then every 5 s
  (each ± 20 %), starting over only after one held 10 s. A refused ticket (401, 403, 404, 409, 422) ends the
  engagement. A `room_closed` reason is logged only as a short code.
- Server frames: `snapshot { room }`, `transport_command { command: { command_id, session_id?, selection_revision,
  action: play | pause | seek, position_seconds (the room's position at execute_at), execute_at, issued_at,
  playback_state } }`, `pong { client_sent_at, server_received_at, server_sent_at }`, `room_closed { reason }`,
  `connection_replaced { reason }` (this profile joined on another device: no reconnect until the viewer rejoins),
  `error { code }` (`not_found`, `gone` end it), `suggestions_update { suggestions }`.
- Client frames: `ping { client_sent_at }` (every 2 s for four samples, then every 15 s: an NTP-style clock offset,
  the median of the three shortest round trips of the last eight, known from three samples; a sample more than 12 h
  off or 5 s there and back is none, and one that cannot agree with the best starts the samples over),
  `attach_session { session_id }` (each connection and session; attached once the snapshot echoes it),
  `state_report { session_id, command_id?, position_seconds, is_paused, is_ready? }` every 1.5 s
  (not while stalled or seeking), `ready { session_id, command_id, position_seconds, is_paused }` (every 500 ms while
  the room waits on this member's command, until its member entry is `is_ready`; also to end a catch-up), `buffering`
  after a 2 s stall while the room plays, `transport_request { action, position_seconds, is_paused }` (the player
  changes only when the room's command comes; guests may seek never and play/pause only under `guest_play_pause`),
  `lobby_ready { ready }`.
- Playback: everyone plays `selected_file_id` from 0 with `allow_alternate_versions: false`. A command runs at its
  `execute_at` on the server's clock (never earlier, however far ahead), projected to the moment it runs; until the
  clock is known it waits and the player goes on as it was, and one of a newer `selection_revision` than the last
  snapshot waits for that snapshot (an older one is dropped; one that waited 30 s is dropped too). A snapshot of a new
  revision starts the member over before any command of it runs. A seek always seeks, a play within 0.4 s leaves the
  player alone, up to 5 s (2 s for the host) is closed by a playback rate of 1 ± 1–4 %, more seeks. While both play,
  a drift loop keeps the member on the room with the same rate. No marked part skips itself in a room: an intro the
  profile skips always is offered instead (Ask), one it never skips is not offered, credits and recaps are not
  skipped, and only a member who may seek sees the pill, whose skip is a room seek. Without the room the profile's own
  settings apply again.
- The room page (Granary, after the web's `WatchTogetherRoomPage.tsx`): the shelf reads the picker's rows, the first
  four Home rows that are not one member's own (continue watching, next up, watchlist, favorites, recommendations and
  Home's own "recently added" are left out), and the 24 newest movies and series (`GET /api/v2/catalog?type=…&sort=
  added_at&order=desc`); search is the catalog's `q`, movies and series only. The activity feed is the client's own:
  the server keeps no log, so it is the changes between two snapshots or suggestion lists seen while connected (the
  first of each connection is the baseline). Recent rooms (the web keeps eight of the last 24 hours in the browser's
  storage, with their proofs) go to Granary's DPAPI secret store, eight per server and profile; expired ones leave the
  store when it is read, an ended one keeps no proof, and signing out of a server or removing it clears its rooms. A
  room counts as ended when it said so (`ended`, `room_closed`, `host_left`, `not_found`); a refused proof or another
  device leaves the entry, and the hub asks each once with `GET …/{id}` whether it is still on (403 forgets it,
  404/409/410 mark it ended) and rejoins with the kept proof. The code and the invite link are copied with the
  clipboard's history and roaming off.

### 12.3 The administrator's channels

The server gives `jobs`, `sessions`, `tasks`, `scans`, `settings` and `download_preparations` to the acting
administrator only: an administrator account as its primary profile, or without a profile while the household needs
none. The `hello` frame's `available_channels` lists them for that connection only (the role the socket validated,
`events_socket_v2.go`). Anyone else who asks gets each back in `subscribed.rejected` with `forbidden` (an older
server: `unknown_channel`) and keeps the connection. When that changes, the server sends `access_changed` and closes
with 4001. Sources: `silo-server/internal/api/handlers/events_ws.go` (`allowedChannelsForRole`,
`resolveChannelSelection`), `silo-server/docs/realtime-api.md` ("Access changes").

Granary (`Realtime/RealtimeEvents`, `Realtime/ServerActivity`) wants `sessions`, `tasks`, `scans` and
`download_preparations` on every connection of an account whose role is `admin` (not for a profile that switched the
indicator off in Settings, `Realtime/ActivityIndicatorSetting`: its connection then asks only for `scans` during an
Admin → Libraries visit, and switching replaces the connection), asks for those of them the `hello`
offers (all of them when it offers nothing to go by, 12), and takes the `channels` of the `subscribed` answer as the
only say on who is an acting administrator: the activity indicator and its reads exist for the accepted channels, and
a profile the server does not take as one causes no request and, on a server that says so in its `hello`, no channel
turned down. `access_changed` closes the gate
until the next connection's answer. The state starts over with the lane, on a server or profile switch and on
sign-out, and frames or answers of the replaced one are dropped by a number handed out per following.

What the indicator reads, each source by itself (a source the server does not offer is left out):
- **Streams** (`sessions`): every page of `GET /api/v2/admin/sessions` (7.16) once the channel is accepted and again on
  `sessions.replaced`, as the web's `useAdminSessions`. The frame's own rows (an older shape, 200 at most, possibly
  cut for their size) and the channel's snapshot are never read; the lifecycle events
  (`session.started|paused|resumed|stopped`) are not followed, as on the web.
- **Tasks** (`tasks`): `GET /api/v2/admin/tasks?include_hidden=true` (7.16) once the channel is accepted and again on
  `task.updated`, as the web's `useTasksIncludingHidden`; the running ones (`state` `running`) show and count. The
  server sends `task.updated` at most every 250 ms per running task, and at once when one ends. The channel's snapshot
  and the frame's own task are not used: both lack the hidden workers or are one server's view.
- **Scans** (`scans`): the stream alone, as the web's `useActiveScans`; the server has no list of active scans to read.
  The channel's snapshot is an array of runs (the queued and running ones, 500 at most) and replaces what is known;
  each event (`scan.accepted`, `scan.started`, `scan.progress`, `scan.completed`, `scan.failed`, `scan.cancelled`)
  carries one run, which takes its place by `id`, joins the list while its `status` is `accepted` or `running`, or
  leaves it. A run is `{ "id", "library_id" (a number), "mode" (`library`, `subtree`, `file`), "path"?, "trigger",
  "status", "started_at"?, "completed_at"?, "error_message"?, "result"?: { "message"?, "total_files"?,
  "files_processed"?, … } }`. A snapshot of 500 runs may leave some out: the counts are then "at least", and stay so
  until a snapshot of fewer, however many of the known runs end meanwhile (the web judges by the number it knows at
  the moment, so a run that ends makes its count exact again). What was known stays while the stream is away and
  until the next connection's snapshot, which the server writes right after `subscribed`; when it has not come after
  10 s (the server could not build it and sent an `error` frame), or cannot be read, the scans count as not known
  rather than as they were, since an end that happened while the stream was away, or that the server dropped for a
  slow reader (its hub keeps 64 events per connection), is never sent again. A `scan.*` event that cannot be read (cut
  for its size, or no run; every one of them carries a run) leaves them not known as well. Not known means neither a
  list nor "none": the runs the stream tells of from then on are the least there is. A run is about 0.3 KB while it waits and
  0.6 to 0.9 KB with its `result` (thirteen counters, `phase`, `message`, `current_scope`), plus its `path`, so 500 of
  them are 0.15 to 0.5 MB; a snapshot passes the 1 MiB a frame may have (12) only with paths of about 1.5 KB on
  average, and is then such a snapshot that cannot be read. The libraries' names for the rows come from
  `GET /api/v2/libraries` (7.16), read with each connection that was given the channel and once more for a scan of a
  library the names do not hold. Sources: `silo-server/internal/events/scan_registry.go`,
  `internal/api/handlers/events_ws.go` (`maxRealtimeScanSnapshotRuns`).
- **Download preparations** (`download_preparations`): `GET /api/v2/admin/downloads/preparations?limit=200` (7.16)
  once the channel is accepted, as the web's `useAdminDownloadPreparations`. The channel's snapshot is `null` and only
  says "read"; Granary reads on `subscribed` instead. `download_preparation.progress` carries `{ "id", "progress":
  { "encoded_seconds", "duration_seconds", "speed", "updated_at" } }`, at most every 5 s per job, and is put into
  that job when it runs in the list as known; for any other job, and on `download_preparation.changed`, the list is
  read again. A reading that arrives while the list is being read is put into that read's answer as well: the answer
  was made before it and would step the job back for five seconds. `download_storage.changed` on the same channel is
  news of the storage views and is ignored. While jobs run, wait or retry the list is read again 60 s after its last
  read, as not every change announces itself (the web reads every 60 s then); a read that fails counts as one, so the
  list is tried again a minute later while jobs were on their way. The web also reads once when the oldest failure turns 24 hours old; Granary leaves that to
  the read every connection starts with, at most five minutes later. 503 (`dependency_unavailable`): the server has
  no such queue, and the indicator no such section.

Reads are paced as the web's `realtimeQueryRefresh.ts`: the first news reads at once, and more news while a read runs
or within 5 s of it makes one more read when that window closes. 403, 404, 501 or 503 on a read drops the source until
the next connection (at most five minutes away); any other failure (a network error, 401, 429, 500) keeps what was
shown and waits for the next news, and the window after it is twice as long with each failure in a row: 5 s, 10, 20,
40, then 60. A `Retry-After` longer than that is kept, up to five minutes.

## 13. Consequences for the Windows client

### 13.1 Decisions this contract implies

1. **v2 only.** Probe `GET /api/v2/system/info` when adding a server and on every switch; a `404`
   with Go's `http.NotFound` body (`404 page not found`, with or without the single trailing `\n`)
   means "server too old". No v1 code path anywhere.
2. **One HTTP pipeline for the API** (a `DelegatingHandler` chain over `HttpClient`) that adds the
   bearer token, the profile pair and the `X-Silo-*` device headers to same-origin requests only,
   performs proactive refresh (60 s margin) and single-flight refresh on `401` with the
   "token already changed?" check, and maps Problem Details to typed errors by code.
3. **Serializer settings:** `snake_case`, skip nulls on write, tolerate unknown members and unknown
   enum values on read (System.Text.Json source generation with
   `JsonIgnoreCondition.WhenWritingNull` and string enums with a fallback).
4. **Secrets per server** in a DPAPI-protected file (`CurrentUser` scope, local app data): access
   token, refresh token, expiry, profile id, profile token (5.3). Never in logs.
5. **Profiles:** picker after sign-in; `verify-pin` without profile headers; on
   `403 profile_verification_required`, back to the picker without signing out.
6. **Playback** in header-auth mode (`header_authenticated_media_v1`), with progress every 10 s,
   a persisted `stop_id`, and the replan rules from 8.7. Refresh the access token right before every
   `loadfile`, and pass `Authorization` (plus the profile pair) through mpv's
   `http-header-fields`. How to survive a token expiring mid-playback (reload with new headers vs a
   loopback proxy) is decided in the Phase 1 spike.
7. **Resume:** read `user_data` from watch detail and send `start_position` explicitly.
8. **Markers** from watch detail (`marker_segments` of the playing version), intro-skip mode from
   `playback.intro_skip_mode` (default `ask`), chapters from the version's `chapters[]`.

### 13.2 Capability report for mpv: starting point (to validate in Phase 1/4)

mpv decodes with FFmpeg, in software or through D3D11VA/DXVA2 hardware acceleration, and renders
HDR with libplacebo. An honest, conservative first report:

- `codecs_video` = codecs FFmpeg decodes and that the machine can play smoothly, and
  `codecs_video_hardware` = codecs with a D3D11VA decoder profile on this GPU. List only codecs this
  machine plays smoothly at whatever the library contains, and leave `hevc` out on a weak CPU.
- `video_evidence: "platform_attested"` where the server's capabilities list `software_video_decode_v1`,
  with that feature in `client_features` and one `video_decode` entry per decoder. Silo Server describes the
  tier as "platform-level decoder-stack attestation … (for example Apple's VideoToolbox plus a pinned software
  stack)"; Granary's stack is D3D11VA as probed plus the hash-pinned libmpv build with FFmpeg compiled in
  (`native.lock.json`). A GPU entry per hardware codec carries `bit_depths: [8]`, or `[8, 10]` where
  `CheckVideoDecoderFormat` confirms P010 for its 10-bit profile; the server skips its profiles and levels at this
  tier. An FFmpeg entry (`hardware: false`) per codec of the CPU's list, and for `hevc`, `vp9` and `av1` when the
  viewer chose software decoding, carries no bound: FFmpeg decodes every bit depth of its codecs (H.264 High 10
  among them). No entry has a size, frame-rate or bitrate bound, since none is measured, so the server bounds
  only bit depth: a 10-bit (or 12-bit) original in a codec the GPU decodes at 8 bits only and the CPU's list lacks
  goes to the server, as its HDR already did. Every listed codec has an entry, else the server would refuse it.
  Example: `{"codec": "hevc", "hardware": true, "bit_depths": [8, 10]}`, `{"codec": "h264", "hardware": false}`.
  The attested decoders and the feature are kept for the attempt, a file switched to included.
- Without `software_video_decode_v1` on the server, `video_evidence: "declared"` and no `video_decode`: the
  server only checks codec membership (both lists count the same) and bounds neither bit depth, frame rate
  nor (apart from `max_resolution`) size. Granary's downloads send `caps` with the flat lists only, which
  the server resolves as before (`silo-server/docs/downloads-api.md`, 4.1).
- `audio_evidence: "declared"`, `codecs_audio` = everything FFmpeg decodes; no passthrough, not even
  while Surround Passthrough is on: mpv decodes what the device refuses (docs/architecture.md, "Sound output").
- `containers`: `mkv` (covers WebM), `mp4` (covers mov/m4v), `avi`, `ts`, `m2ts`, `ogg`, `flv`,
  `wmv`, plus other ffprobe format names mpv plays (the scanner falls back to the first ffprobe
  format name, e.g. `mpeg` for .mpg/.vob).
- `validated_claims` on `original_http`: `client_selected_audio_track_v1` (mpv switches audio
  tracks itself) and `client_managed_dynamic_range_v1`: `gpu-next` (libplacebo) tone-maps HDR10
  (HDR10+ as HDR10), HLG and Dolby Vision Profile 5 and 8 to the SDR output, checked with d3d11va
  decoding in composition mode against the same clip in SDR. Profile 7 is covered by the claim too and
  plays its base layer with the RPU (the enhancement layer is dropped); not checked with a sample yet.
  HDR is 10-bit, and the server checks codec names, not bit depth, at `declared` evidence, so the claim
  covers every codec HDR may come in for that start. Granary decides it per start from the files the server
  may send: the file started and, unless the start keeps to it (`allow_alternate_versions: false`, a Watch
  Party's file or a version the viewer picked), all of the title's `versions`, which the server may fall back
  to or resume in. Of those, the files whose `hdr` is true count (the scanner sets it for PQ, HLG, Dolby
  Vision and HDR10+), and to be safe the files that leave `hdr` out; an SDR file needs no 10-bit decoder.
  The claim is sent when the GPU decodes some HDR codec at 10 bits (`HardwareTenBitVideoCodecs`: HEVC Main 10,
  VP9 Profile 2, AV1, whose Main profile includes 10-bit, each only where `CheckVideoDecoderFormat` confirms
  the P010 output format) and each of `hevc`, `vp9` and `av1` that is both in the report's `codecs_video` and
  the `codec_video` of a counted file is decoded at 10 bits by the GPU or is on the CPU's list. Codec names
  are trimmed and compared without case, with `h265`, `h.265` and `x265` read as `hevc`, as the server's
  planner reads them. When a counted file has no `codec_video`, the old rule applies: every HDR codec the
  report lists counts. With no counted file, the 10-bit decoder alone is enough. So a GPU with 10-bit HEVC
  and an 8-bit-only VP9 decoder plays an HEVC HDR film directly, also beside an SDR VP9 version, but leaves a
  VP9 HDR film, or a title with a VP9 HDR version the server may pick, to the server; else the CPU would
  decode a 4K original. A file switched to in the player, a switch the server turns down (back to the file
  that plays) and a start after `installation_changed` get the report for their files; replans repeat their
  attempt's. Two gaps stay: HDR in H.264 High 10, which D3D11VA does not decode,
  and 12-bit HEVC, which no common decoder takes; both are rare, and the second direct-plays as SDR only at
  `declared` evidence, as `platform_attested` bounds the GPU's `bit_depths`. Like the web's decode engine,
  which claims it only with a hardware WebGPU adapter and an SDR display. Without the claim the server
  tone-maps an HDR original itself, in a transcode to H.264 (in software unless the server has hardware
  tone mapping), which is heavy at 2160p. HLS stays without the claim, so a server-made stream still has
  to fit the output.
- `client_managed_dv_bl_compat_1_v1`, `_2_`, `_4_` and `_6_` go with `client_managed_dynamic_range_v1`, on `original_http` only. They
  name the Dolby Vision base layers the player shows: 1 and 6 HDR10, 2 SDR, 4 HLG. Silo Server takes the general claim for Dolby
  Vision and does not read these (an unknown claim is ignored); a server on the same protocol can want the base layer named. Profile
  8.1 and 8.4 samples are checked; ids 2 and 6 are not, as no sample has them yet.
- **Direct play without hardware decoding** (Settings → Playback → This PC, off by default; Granary's own, kept in
  `playback-device.json` in the data directory): `hevc`, `vp9` and `av1` join `codecs_video` (never
  `codecs_video_hardware`) and `client_managed_dynamic_range_v1` is claimed whatever the GPU decodes, so HEVC, VP9,
  AV1 and HDR originals become eligible for direct play (the server still applies its container, audio, quality and
  subtitle rules first), and FFmpeg decodes them on the CPU where D3D11VA cannot. For a PC whose GPU
  decodes these only in part (HEVC Main 10 on 6th-generation Intel graphics, for example), where the server would
  otherwise transcode and tone-map. `output.hdr` stays false, and `hls` keeps the list without them (what the GPU or the CPU decode smoothly): the server encodes HEVC
  only for an HLS delivery that lists it, so a transcode it still makes stays one the GPU decodes. Read when a title
  starts and kept through its file switches and new attempts, so a change counts from the next title.
- The log says why a title is transcoded: the probe's hardware and 10-bit codecs once, the report's video codecs and
  whether the title's HDR originals are claimed at each start and file switch (again when the server turns one down),
  and each plan's `decision_reason`, effective video codec, size and dynamic range, `claims.video.dolby_vision_reason`
  and `degradation_warnings` codes.
- Subtitles: `sidecar_text`, `ass_styling`, `font_attachments`, `embedded_text`, `embedded_bitmap`
  true; `embedded_subtitles_v1` with `native_embedded` entries for mkv and mp4 using
  `track_identity: "ffmpeg_stream_index"` (mpv's `track-list/N/ff-index`), as Apple does.
- `paused_timeout_v1` on every start, as Silo's apps send it on video starts (silo-apple 80ae9437, silo-android
  56e23561a): the server then ends a session paused past `playback.paused_session_timeout_minutes` with
  `410 playback_session_paused_timeout` on progress, replan and the control ticket (protocol v3 §6.3, silo-server
  dde5ed21c), and Granary leaves with that notice rather than the administrator's. Attempt-sticky; replans repeat it.
- `marker_thumbnails_v1` on every start, as the web sends it: the control socket then brings marker pictures (11.1).
- HDR facts come from the monitor the window is on (the DXGI output with the largest intersection
  with the window, read with `IDXGIOutput6::GetDesc1`; re-probe when `IDXGIFactory1::IsCurrent`
  turns false). `ColorSpace == DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020` means HDR10/PQ output is
  active; DXGI cannot report HDR kinds that are supported but not active. Send them as
  `output.display` with `hdr_evidence: "exact"` and `hdr_types`, or `hdr_evidence: "unknown"` when
  the probe fails, and always also `output.hdr_details` (decoder ∩ display).
- **Do not derive `max_resolution` from the monitor.** Under `quality_preference: auto` it is a
  delivery ceiling: a 4K source on a 1080p monitor would lose direct play and be transcoded, although
  mpv scales to the window itself. Send the decoder ceiling instead (Apple sends `2160p`) or omit it.
- Delivery classes: `original_http` and `hls` enabled; `progressive` (remux) only after the spike
  confirms that forward-only streams behave in mpv.

### 13.3 Not in the MVP

Control socket and `plan_invalidated_v1`, `buffering_quality_v1`, the realtime events socket,
the LAN local route, trickplay, progress bootstrap (`/sync/progress` came with downloads, 14.7), external (OIDC) sign-in
(came in 4.3), signup, invitations, setup wizard, audiobooks, ebooks, watch together, admin.

### 13.4 Open questions for the Phase 1 spike

1. mpv rebases the start time by default (`--rebase-start-time=yes`; set it explicitly). Confirm
   that `time-pos` is 0 at `stream_origin_seconds` for HLS and progressive copy remux and at the
   container start for direct play. (Affects `timeline_offset_seconds`.)
2. Does mpv's `sub-add` send `http-header-fields` when fetching a sidecar URL?
3. Can FFmpeg in the chosen libmpv build play an HLS WebVTT subtitle rendition with
   `X-TIMESTAMP-MAP`?
4. Does mpv's `ff-index` match the server's `stream_index` for embedded subtitle selection?
5. Token expiry mid-playback: does reloading with new headers at the current position work
   seamlessly enough, or is a loopback proxy needed?
6. Which FFmpeg version does the libmpv build bundle (redirect handling, HLS features)?
7. **Decided**: multi-part items (10.5) behave as in every reference client. None of them saves
   resume for multi-part video: Android never calls `/sync/progress`; Apple and the web player use it
   only for offline progress and audiobooks. The MVP plays the parts in sequence (start at the first
   part; then the lowest-numbered later part of the same presentation and edition, preferring the
   same resolution, as in
   `silo-android/shared/src/commonMain/kotlin/org/siloserver/silo/playback/PlaybackParts.kt`) and
   does not save resume for them.

### 13.5 System media controls and input

- **SMTC metadata**: title = `WatchDetail.title`; subtitle line = `<series_title> – S01E05` for
  episodes, otherwise the year. Artwork: `WatchDetail.poster_url` is documented for system media
  controls (a poster for movies, the episode still for episodes); `backdrop_url` is the series
  backdrop (`silo-server/internal/apiv2/watch.go:61`). The URLs are presigned and expire: download
  the bytes without `Authorization` and hand them to SMTC as a stream
  (`RandomAccessStreamReference.CreateFromStream`) rather than passing the URL.
- **Timeline** shown to SMTC: duration = `playback_plan.source.duration_seconds`, position in
  source time (8.6).
- **Skip intervals** for skip buttons, arrow keys and media keys: `player.video_skip_back_seconds`
  (default 10) and `player.video_skip_forward_seconds` (default 30), profile scope.
- **Keyboard map** of the server's web player, as a reference
  (`silo-server/web/src/player/hooks/useKeyboardShortcuts.ts`): Space/K play-pause, F fullscreen,
  M mute, C captions, Left/Right skip by the profile intervals, Up/Down volume ±5 %; keys are
  ignored while a text field or menu has focus.
- Enable the SMTC "Next" button only when a next episode has been resolved (10.7).

## 14. Downloads and offline sync

Granary keeps films and episodes on the PC as the server's **managed downloads**: every request carries
`X-Silo-Device-Id` and `X-Profile-Id` (6.4), so each entry belongs to one account, profile and PC. Every call goes through
`Api/Downloads/DownloadsApi`, bound to the profile its download belongs to (`SiloRequestOptions.Profile`): while the server
acts as another profile, the request is not sent (`ProfileChangedException`). Every call about an entry (create, registry
read, status event, prepare again, delete, manifest, artwork and subtitles, file) is bound to its account as well
(`SiloRequestOptions.Account`, the `*AsAccountProfileAsync` calls of `SiloHttp`), so none made for an account goes out under
another signed in on the same server, also with a profile of the same id: a registry read after an uncertain create could
otherwise take another account's entry as this one's. Only the capability (14.1), which names no entry, goes as the
profile alone. Problems follow 2.2; the downloads ones Granary
branches on are `prepared_file_expired` and `capability_unsupported` (`ProblemCodes`). Sources:
`silo-server/docs/downloads-api.md` (sections 3 to 6, 9 and 12), `silo-server/internal/apiv2/download_*.go`.

### 14.1 Capability

- `GET /api/v2/capabilities/downloads` (profile) → `enabled`, `allowed` (`download_allowed` and no demo-mode refusal),
  `quality_presets` (always an array, best first; empty without downloads), `quality_options` (`[{ preset, bitrate_kbps?,
  max_height? }]`, one per preset, both numbers absent for `original`), `proxy_delivery`, `preparation_progress`,
  `prepare_again`, `revoked_removes_local`, and for series monitors `series_monitoring`, `monitoring_modes` and
  `monitor_quality` (14.8). Granary reads it at sign-in and profile switch (the guide's 9.3) and offers
  downloads only when `enabled && allowed` (`DownloadCapability.IsUsable`). It does not send `If-None-Match`. The download
  queue reads it again whenever a profile's downloads become the active ones: `revoked_removes_local` lets a revoked
  download's files go (14.6); a read that fails leaves it off. `proxy_delivery` is not used: see `/file-proxy` in 14.4.
  A start of a profile that has downloads on this PC also asks it first, within 5 s, to find out whether the server is
  there at all (`OfflineStart`, docs/architecture.md "Offline start"): no connection, no answer in time, an answer that
  is not a Silo server's (a success that is no JSON, or an error status whose body is no problem with a `type` under
  `https://siloserver.org/docs/api/v2/problems/`, which every problem the server writes has:
  `SiloApiException.HasProblem`), and 502, 503, 504, 520 to 527 or 530 open the Downloads page instead of Home; any
  other problem, also a refusal, is a server that is there. The answer itself is not used.

### 14.2 Create

- `POST /api/v2/downloads` → `202 { items: [DownloadEntry], skipped: [{ episode_id, reason }], page }`. Granary sends one
  film or episode per request: `content_id` (the film, or the episode's series), `episode_id`, `media_file_id` (the version
  the viewer chose, as a decimal string), `quality` (one of `quality_presets`), `caps` and `expected_revision: 0` (a new
  entry; required on a single-item create with the device header).
- `caps` is Granary's playback report (13.2, `DownloadCaps.For`): `codecs_video`, `codecs_audio` and `containers` as the
  report lists them, `max_resolution: "2160p"` (mpv decodes 4K and scales it itself) and `hdr: false` (SDR output). With
  `original`, the server sends the file as it is when the PC plays it, or else a remux or a compatible copy.
- Not repeatable: after an uncertain answer, read the registry (14.3) instead. 403 `permission_denied`, 501
  `capability_unsupported` (a preset the server cannot prepare), 409 `conflict` (the revision guard lost), 429 `rate_limited`.
- What Granary does: one press creates at most one entry. No answer, a 409 or a 5xx reads the whole registry and takes the
  newest entry with the same `content_id` and `episode_id` that is not `revoked`, `failed` or `cancelled`, not kept on the
  PC and not waiting for its `DELETE` from the PC; none means the download failed (after a delete, it works once that
  `DELETE` went). After a 409, when the registry's newest entry for the title is `revoked`, `failed` or `cancelled` (and
  neither kept nor being deleted), Granary sends one explicit second create with `expected_revision` set to that entry's
  `revision` from the registry and `expected_download_id` to its `id`, which reuses, revives or replaces it; a second 409,
  or no clear answer, fails without a third. An answer whose item is another title is a failure. 403, 404, 501, or an
  episode in `skipped`, means the profile cannot download it.
  A 429 or another client error fails it (for a film or an episode alone; a season's 429 `rate_limited`, below). A season
  is one single-item request per episode, in order, for the episodes the PC does not have or keep waiting, and so is a whole series, season after season (the specials last), its episodes read through 7.7
  (`/series/{id}/seasons`, then each season's `/episodes`). Silo's apps send a series as the server's batch (`series:
  true` with a `batch_id`, followed by `page.next_cursor`); Granary does not send `series`, `season_number`, `batch_id` or
  `expected_entries`, so every episode asks for the file the dialog counted and gets the guards above. A 429 with the
  problem code `rate_limited` (the account's limit of downloads at once or in a period, `QuantityLimiter` in
  `silo-server/internal/downloads/limiter.go`), to a create or its revival, stops a season or a series there: the creates
  after it would be refused alike, so that episode and the ones after it wait on this PC and are created later, one at a
  time (docs/architecture.md, "Waiting episodes"). The problem says neither which limit nor when (its `detail` differs,
  but is not branched on), carries no `Retry-After` and no extension, and the capability lists no limits. Of a device's
  entries only a `preparing` one holds a place of the limit at once (`concurrentSlotPredicate` in `downloads/repo.go`): an
  original, or a preset whose file is ready, registers `ready` and counts toward the period alone, which only time frees
  (`CountByUserSince` leaves out `cancelled` and `failed` entries). A device's `DELETE` drops its entry
  (`deleteManagedSQL`), which then counts toward neither limit. A 429 with another code (a proxy's) fails the create. A
  waiting episode's create refused with a 4xx the server would give again (all but 401, 408, 409, 425 and 429; 403, 404 and
  501 as above) leaves the line; a `Retry-After` is kept to 30 minutes.
  A 403, 404 or 501 for one episode does not stop a season: the server's batch skips such an episode and goes on.

### 14.3 Registry and status events

- `GET /api/v2/downloads?limit=100[&cursor=]` → `{ items: [DownloadEntry], page: { has_more, next_cursor? } }`, newest
  first; the cursor goes back as `cursor` until `has_more` is false. An entry's members Granary reads: `id`, `content_id`,
  `episode_id`, `media_file_id`, `file_size` (int64; an estimate while preparing), `status` (`preparing`, `ready`,
  `downloading`, `completed`, `failed`, `revoked`, `cancelled`; `DownloadStatuses`), `quality`, `delivery_format`,
  `revision`, and on listed preparing entries `preparation { state, queue_position?, progress? (0 to 1),
  remaining_seconds? }`.
- Granary reads the whole registry (every page) when a profile's downloads become the active ones, every 10 s while one of
  them is preparing, and after the file route or a status report refused a download. It judges only the downloads it kept
  before it started reading, and an entry missing only after every page was read. What it does with each status:
  `preparing` → the download waits as Preparing, with `preparation.progress`; `ready`, `downloading`, `completed` → a
  preparing download is queued, with `file_size` as its exact length; a larger `revision` → the media, the part and the
  manifest are deleted and fetched again, unless that revision is `revoked`, `failed` or `cancelled`; `revoked` → 14.6;
  `cancelled` → kept if complete, else failed, both no longer available; `failed` → a download under way fails. Missing from
  the whole registry: a download still to fetch is no longer available, a completed one stays. A registry that cannot be
  read changes nothing (a read after a refusal is tried again after 1, 2, 4 ... 60 s); a cursor that comes back ends the
  read as not whole.
- `PATCH /api/v2/downloads/{id}` `{ status: "downloading"|"completed", updated_at, revision }` → `200` `DownloadEntry`. The
  time is taken when the PC's state changes and a retry sends the same event; an older or equal event leaves the entry as
  it is. A time more than 2 minutes ahead of the server's is 400, another revision 409, `downloading` for a preparing entry
  404. Granary sends `downloading` before a transfer asks for the file and `completed` once the file is whole and named. A
  401, 408, 429, 5xx or no answer keeps the event, sent again as it was after the retry delays; any other client error drops
  it, and a 409 also reads the registry again.

### 14.4 Media file

- `GET /api/v2/downloads/{id}/file` with `Accept: */*` and `Cache-Control: no-store`; a resume adds `Range: bytes=<offset>-`
  and `If-Range` with the validator the bytes on disk came with: one strong `ETag`, or `Last-Modified` as an HTTP date
  (`ByteRange.IsValidator`; a weak or wildcard tag is never sent, and a range with one is refused unsent). Answers: `206` with
  `Content-Range: bytes <from>-<to>/<total>`; `200` with the whole file (no range, or the file changed: the validator did not
  match); `416`; `409 prepared_file_expired` (call 14.6's `/prepare`); `409 conflict` (revoked or not servable); `404`
  (missing, or outside the profile's access). A failure after the body started ends the stream without JSON. Offsets and
  sizes are int64 end to end (`ByteRange`), for files over 4 GB.
- What the queue does with an answer: `200`/`206` write the part; `409 prepared_file_expired` → `/prepare` (14.6); another
  `409` or `404` → the download fails and the registry is read again (14.3); `429`/`503` → asked again after `Retry-After`
  (1 s to 5 minutes; without one, or below a second, after 1, 2, 4 ... 60 s, longer with each busy answer in a row); `401`
  or `403 profile_verification_required` → the profile's downloads wait for the sign-in; `5xx`, no answer or a body that
  broke off → asked again after 1, 2, 4 ... 60 s with `Range` from the bytes kept.
- Not used: `GET /api/v2/downloads/{id}/file-proxy`, which can answer `307` to a proxy node when the capability has
  `proxy_delivery`. Silo's apps take the file from `/file` only (Android `DownloadWorker.kt`, Apple
  `APIv2Client+Downloads.swift`), and so does Granary: on the local network that request takes the local route (9.7)
  straight to the server, where a proxy node's address would not.

### 14.5 Manifest and assets

- `GET /api/v2/downloads/{id}/manifest` → the `OfflineManifest`, at most 1 MiB (413 above; Granary refuses a longer answer
  the same way) and kept as sent. One that brings no byte for 60 s is given up (`DownloadsApi.ManifestStallTimeout`). Members
  Granary reads: `download_id`, `content_id`, `episode_id`, `type`, `revision`,
  `media_file_id` (a string), `file_size`, `title` (the episode's own for an episode), `year`, `overview`, `series_id`,
  `series_title`, `season_number`, `episode_number`, `poster_thumbhash`, `backdrop_thumbhash`, `series_poster_thumbhash`,
  `artwork_urls { poster, backdrop, logo, series_poster }`, `container`, `duration_seconds`, `selected_audio_track_index`,
  `audio_tracks [{ index, title, language, codec, layout, channels, default }]`, `chapters [{ index, title, start_seconds,
  end_seconds, thumbnail_thumbhash }]` (the hash only for the blur in the Chapters menu; the manifest has no chapter
  picture, so while the server answers the watch detail's `thumbnail_url` of the same chapter of the `media_file_id`
  file is shown over it, 7.8), `marker_segments [{ kind, start_seconds, end_seconds }]`, `subtitles [{ language, title, format, forced,
  hearing_impaired, external, fetch_url, file_size, revision }]`, `integrity { expected_bytes, media_file_hash }` and
  `manifest_version` (3).
- `GET /api/v2/downloads/{id}/artwork/{kind}` (`poster`, `backdrop`, `logo`, `series_poster`) and
  `GET /api/v2/downloads/{id}/subtitles/{ref}` (`external:N`, `embedded:N`, `downloaded:ID`): whole objects, no ranges. A
  subtitle has a strong `ETag`; sent back as `If-None-Match`, an unchanged one answers 304. Artwork answers
  `503 dependency_unavailable` with `Retry-After: 5` when its store fails.
- Granary asks for an asset only when its URL is this download's artwork or subtitle (`DownloadsApi.AssetPath`): the path
  from `api/v2/downloads/{id}/` on, rebuilt under the saved address, so a reverse proxy's prefix stays; absolute URLs, dot
  segments, encoded slashes and queries are refused, since these requests carry the profile's credentials.
- When: the manifest before a download's first transfer (its `integrity.expected_bytes` is the file's exact length, its
  `container` names the finished file), then the `poster`, `backdrop` and `series_poster` artwork and every subtitle. A
  manifest that does not come ends the attempt as the file route's answer would (14.4); artwork or a subtitle that does not
  come (404, 503, a stall of 60 s, over 512 MiB) is left out. A completed download's manifest is read again at the first
  activation a day after the last read, with the artwork the PC lacks and the subtitles whose `revision` changed. Granary
  does not send `If-None-Match` for subtitles: the manifest's `revision` tells it which changed.

### 14.6 Prepare again, revoked, delete

- `POST /api/v2/downloads/{id}/prepare` (no body; capability `prepare_again`) → `200` `DownloadEntry`: `preparing` again with
  the same revision when its prepared file had expired, else unchanged. 409 `conflict` for a revoked, failed or cancelled
  entry, 429 at the account's cap, 501 when transcoding is now off. Granary asks once for each `prepared_file_expired`
  answer and waits as Preparing until the registry says ready; 429 or 503 asks the file again after `Retry-After`, 409
  fails the download and reads the registry, another client error fails it.
- A `revoked` entry was revoked by an administrator: with `revoked_removes_local`, the PC deletes its copy, then the entry.
  Without that flag, or when the capability could not be read, the copy stays playable, is shown as no longer available
  and is never fetched again.
- `DELETE /api/v2/downloads/{id}` → `204`; `404` when the entry is missing or not this profile's and PC's, which
  `DownloadsApi.DeleteAsync` takes as done. The server deletes nothing on the PC: the client removes its own files. A delete
  that cannot be sent is kept (`pending_deletes`) and sent while its profile is the active one; a client error drops it.
  Signing out of a server or removing it sends the active profile's deletes there first, for at most 10 s, and keeps none
  after: the files go all the same, and other profiles' entries stay on the server.

### 14.7 Offline progress

A download played from this PC opens no playback session (docs/architecture.md, "Playing a download"), so its progress
goes through the two operations the server has for it (`silo-server/docs/downloads-api.md`, section 7;
`silo-server/internal/apiv2/progress.go`, `internal/api/handlers/progress.go`). `Api/Downloads/ProgressSyncApi`; both
are sent as the account and the profile the progress belongs to, and not at all once another account or profile is
signed in on that server (`SiloRequestOptions.Account`, `.Profile`). Silo's Apple app uses them the same way; the Android app sends no
progress of a download.

- `POST /api/v2/sync/progress` (profile) with `{ "items": [{ "media_item_id", "position_ms", "duration_ms", "updated_at" }] }`,
  1 to 100 items, no `media_item_id` twice → `200 { "items": [{ "index", "media_item_id", "status" }], "summary" }`, one
  result for each item by its `index`; `status` is `success` or `failure`, with a `failure` problem object
  (`{ "type", "title", "status", "detail" }`): status `404` for a title the profile cannot see or that is gone, `500` for
  a write the server's store failed on.
  - `media_item_id` is the film's or the episode's own id. Positions and lengths are whole milliseconds; `duration_ms` is
    0 when unknown. A position in the download's end credits goes as `duration_ms` itself, since the server cannot apply
    its end-credits rule to an item without its file (10.6); one where the file broke off goes as it is, so Retry goes on
    from there (docs/architecture.md, "Offline progress", Watched). `updated_at` is when the PC recorded the position (RFC 3339; Granary sends whole milliseconds with the
    offset, `2026-10-01T12:00:00+00:00`). The server replaces one more than 2 minutes ahead of its clock with its own
    time, and answers `422` for one it cannot read.
  - The server keeps the later of an item's `updated_at` and what it has (last write wins), so a position recorded
    offline never moves a newer one from another device. An older or equal one is a `success` that changes nothing
    (`SetProgressIfNewer`: the row is written only `WHERE EXCLUDED.event_at > user_watch_progress.event_at`, and no
    watch-history row is made on this path). So sending the same item twice is harmless, and Granary sends again
    whenever it is not sure the first send was taken. The server lists the operation as not retry-safe because an item
    without `updated_at` is merged by position; Granary never sends one.
  - A server on SQLite compares whole seconds: `userdb/progress.go` formats the time as RFC 3339 without a fraction and
    compares that text, so a position of the second the row already has is "equal" and changes nothing. A server on
    Postgres compares the full time. Granary therefore stamps a title's next position in a later whole second than the
    last time it knows for the title (architecture.md, "Offline progress").
  - The comparison is between clocks: this PC's for what it recorded, the other device's or the server's for theirs. A
    PC whose clock is ahead (by up to the 2 minutes the server allows) can beat a position another device made a little
    later, and one whose clock is behind can lose to an older one. Granary does not correct for it; Silo's Apple app and
    the server do not either.
  - The server decides completion with its own threshold (`playback.watched_threshold`, 90 by default): a position past
    it marks the title watched and stores its position as 0. Watched is a latch: a later, lower position does not unwatch.
    A position below `playback.min_resume_threshold` of the length is not stored (also a `success`).
  - Granary does not send `force_overwrite` or `client_ref`.
- `GET /api/v2/progress?limit=200[&cursor=]` (profile) → `{ "items": [{ "media_item_id", "position_seconds",
  "duration_seconds", "completed", "updated_at" }], "page": { "has_more", "next_cursor" } }`, newest change first; `limit`
  is at most 200. There is no "changed since": the whole listing is read, `cursor` only continues it, and a cursor is not
  kept for another read. The listing is live, so a row missing from one read is no proof that it was deleted; Granary
  takes nothing from a missing row. It does not use the `status` and `library_id` filters or the progress bootstrap
  snapshots.
- When a queued position leaves the queue during the watch detail read, a download resuming asks for the detail
  once more within its original time budget. The first answer may predate the write. Without a fresh answer the
  player uses the local point (Android's `tryLocalPlayback`).
- What Granary sends and when is in docs/architecture.md, "Offline progress". How each answer of the send is taken:

  | Answer | The entries |
  |---|---|
  | `200` with a result for each item: `success` | leave the queue |
  | `200`: `failure` with status `404` | leave the queue, with a line in the log: the profile cannot see the title any more |
  | `200`: any other `failure` (`500`) | wait, and go with the next send; the others of the batch leave |
  | `200` that cannot be read, names another number of items, or other items | wait, and go with the next send |
  | `400`, `422` for a request with one entry | is dropped, with a line in the log: the entry itself is wrong |
  | `400`, `422` for a request with several | are sent again in halves, and those in halves, until an entry is refused by itself; the others arrive |
  | every other status (`401`, `403`, `404`, `405`, `408`, `409`, `412`, `429`, every `5xx`) | wait, and go with the next send |
  | no answer: no connection, a connection that broke off, a timeout; a profile switched to meanwhile | wait, and go with the next send |

  The server validates a request as a whole (`validateBulkIdentity` and the body's schema): one item it cannot read
  fails all hundred. So a refused batch says nothing about each entry, and only halving tells which is wrong; a run
  spends at most 32 requests on it (`OfflineProgressSync.MaxSplitSends`) and leaves the rest for the next. Nothing is
  dropped because its fate is unknown: a position whose request may or may not have arrived is sent again,
  which changes nothing on a server that has it. A read of the server's progress also settles it: a waiting position
  whose title the server lists with an `updated_at` at or after the position's own is known to be there and leaves
  unsent. A `404` or `405` for the whole request is an older server without the route, a proxy or a maintenance page,
  not a verdict on the positions. The Apple app holds an entry whose send got no answer and lets it go after its next
  read of the server's progress, whether the server has it or not, and drops the entries on every status outside its
  wait list; Granary keeps them, since the server's write allows the second send.
## 15. Control from Silo's phone apps (SiloCast)

**This is not a server endpoint.** It is a protocol on the local network between Silo's own clients, which the Android
app calls SiloCast and the Apple app SiloControl: a phone finds a receiver (DNS-SD, or a scanned link) and connects to
it directly, and the server takes no part. Granary is a receiver of the Roku type (`_silocast-roku._tcp`) at level
`sealed`, the type Silo's Roku app is; it never speaks TLS or level `plain`. The reference is silo-roku's
`docs/silocontrol.md` with `source/control/`; the phones' side is silo-android's `cast/` and `common/lan/` and
silo-apple's `Control/`. Granary's code is in `src/Granary.Core/Remote`.

### 15.1 Framing and the sealed channel

- **A frame** is a 4-byte big-endian unsigned length, then that many bytes (`SiloCastFrame`). At `sealed` the length
  counts the sealed body. Granary reads at most **64 KiB** a frame, the Roku type's own limit (the phones accept 1 MiB),
  and at most **1 KiB** for a connection's first frame, the only one it reads from a peer that has not shown the key.
  A longer announced length ends the connection before its body is read; the length is read unsigned, so a high bit
  never makes it negative.
- **How much a phone may send.** Granary's own limit, before a frame is opened: 200 frames a second with bursts of
  400, and 256 KiB a second with bursts of 1 MiB, every frame counted, the heartbeat and types Granary skips included.
  A phone over either is dropped without an answer. A phone sends far less: a seek dragged along the timeline is a
  few dozen commands a second.
- **`sealed_hello`.** Each side opens with one plain frame, the phone first:

  ```json
  {"type": "sealed_hello", "v": 1, "keyId": "<first 8 hex digits of SHA-256(key)>", "nonce": "<16 bytes, base64url>"}
  ```

  The key id is compared in lower case. A receiver that holds no key with that id answers a plain `close` with reason
  `unauthorized` and drops the connection; a phone takes an answer with another key id as a refusal. Granary reads
  nothing else before the key is shown: a first frame that is not a well-formed `sealed_hello` (not JSON, deeper than
  one object, a member twice, a key id that is not 8 hex digits, a nonce that is not 16 bytes as the phones write
  them: 22 characters of the base64url alphabet, without padding, white space or bits after the last byte) is a
  refusal.
- **Session keys**, HKDF-SHA256 with one output block each:

  ```text
  prk    = HMAC-SHA256(salt = phoneNonce || receiverNonce, key)
  encKey = HMAC-SHA256(prk, "silo-cast-sealed-1 enc" || 0x01)[0..15]
  macKey = HMAC-SHA256(prk, "silo-cast-sealed-1 mac" || 0x01)
  ```

  Silo's Roku app derives a third key, `ivKey` (`"silo-cast-sealed-1 iv"`), and makes each frame's IV from it. Any
  IV that cannot be predicted will do for the reader; Granary draws a random one per frame and does not derive `ivKey`.
- **A frame body** after the opening frames, `direction` being `0x01` from the phone and `0x02` from the receiver:

  ```text
  seq (8 bytes, big-endian, from 0 in each direction) || iv (16) || ciphertext || tag (32)
  ciphertext = AES-128-CBC(encKey, iv, JSON, PKCS#7)
  tag        = HMAC-SHA256(macKey, "silo-cast-sealed-1" || direction || seq || iv || ciphertext)
  ```

- **What closes a connection.** The reader checks the length (at least one block of ciphertext, whole blocks only), then
  the tag in constant time, then that `seq` is exactly the next number from that side, and only then decrypts. A frame
  that fails any check (tampered, replayed, reordered, sealed by the other side or under another key, bad padding, or
  padding alone with no text, which silo-roku's `open` refuses too), a length over the cap, and a peer that closes
  inside a frame all end the connection without an answer.
- Granary meets Silo's vectors byte for byte (`tests/Granary.Tests/Remote/SealedVectorTests`): silo-roku's
  `tests/control/sealed.spec.bs`, which silo-android's `SiloCastSealedTest.kt` and silo-apple's
  `SiloControlSealedTests.swift` repeat.
- The channel has no forward secrecy: the session keys come from the pairing key and two nonces that cross in the clear.

### 15.2 Server ids

- **A server id is the server's address**, not an opaque value: base64url without padding of the address the client
  uses, trailing slashes trimmed. Android also lower-cases scheme and host (`AndroidServerRegistry.idFor`,
  `normalizeUrl`); Apple and Silo's Roku app change nothing else (`ServerRegistry.serverId(for:)`). Granary's is
  `SiloCastServerId.From(ServerEntry.BaseUri)`: `Uri.AbsoluteUri` (scheme and host already in lower case, no default
  port) without trailing slashes.
- **Two ids match** when they are equal, or when both decode to http or https addresses that are equal once scheme and
  host are in lower case and a default port (80, 443) is dropped. Credentials, path, query, fragment and any other port
  are compared as they are. An id is read as an address only when the address encodes back to exactly that id, so an
  id of another form never passes for one; a missing or empty id matches nothing (`serverIdsMatch`, `urlForServerId`).
- **Two servers match** when their ids match or both sides know the same deployment identity, the `server_id` of
  `GET /api/v2/system/identity` (`serversMatch`); a blank identity matches nothing.
- **Where the phones use which rule:**

  | Place | Compared with | Rule |
  |---|---|---|
  | TXT `server` of an advertised receiver | the phone's active server | id, or identity when TXT has `serverIdentity` |
  | `server` in the pairing link | the phone's active server | id only: the link carries no identity |
  | `serverId` in the phone's `hello` and `handoff_offer` | the receiver's server | id or identity; the receiver decides |
  | `serverId` in `handoff_ready` | the phone's own id | id only |
  | the last receiver the phone remembers | the phone's active server | id only |

- So **phone and PC have to use the same address for the server** (up to case and a default port) for a scanned code
  to lead anywhere; a phone at another address of the same server matches only by identity, through DNS-SD. Granary
  sends back an offer's own `serverId` in `handoff_ready`, never its own spelling. An address `Uri` spells otherwise
  than the phone (an internationalized host name, an escaped path) gives another id and matches only by identity.
- While the remote is on, the server's address is readable on the local network: TXT `server` carries it in base64,
  as every Silo TV's does.

### 15.3 Advertisement and pairing link

- **The advertisement** is one DNS-SD instance of service type `_silocast-roku._tcp`; the service type alone tells a
  phone how to dial (plain TCP, sealed when `sec` says so, never TLS). Granary names the instance
  `Granary-<first 8 letters and digits of the receiver id>` and gives it a host of its own,
  `granary-<the same>.local`, with the one LAN address it listens on (Silo's Roku app says `Silo-…`; the phones show
  TXT `name`, not the instance). TXT pairs, in the Roku app's order (`controlTxt` in `components/AppSceneControl.bs`):

  | Key | Value | Who needs it |
  |---|---|---|
  | `v` | `2` | both; without it a receiver counts as version 1 |
  | `name` | the PC's name (`ClientIdentity.DeviceName`) | both show it |
  | `id` | the receiver id | both; the pairing key is kept under it |
  | `server` | the server id (15.2) | Apple lists nothing without it |
  | `serverName` | the server's name | shown under the PC's name |
  | `playing` | `1` while a title is open, else `0` | "Playing now" and the silent reattach |
  | `serverIdentity` | the deployment identity, only when known | a phone at another address matches by it |
  | `sec` | `sealed` | Android drops a value it does not know |
  | `kid` | the key id (15.1) | Apple lists no sealed receiver without it; both compare it with their key |

  A pair has to fit one DNS character string of 255 bytes. When one does not (a very long server address), Granary
  advertises nothing and phones pair through the code alone (`ReceiverAdvertisement.For` gives null).

  **What the whole network can read.** DNS-SD answers anyone on the local network, without a key. While the switch is
  on, every device there can read the PC's name, the server's name, the deployment identity when known, whether a title
  plays, the key id, and the **server id, which is the server's address in base64url** (15.2) and decodes to it. Silo's
  Roku receiver advertises the same pairs, and Silo's Apple app lists no receiver without `server`. The key id is 32 bits
  of the key's hash and does not help a guess of the key. Nothing else is readable without the key.
- **The pairing link**, which the code in Connect a Phone holds:

  ```text
  silo://cast?v=2&host=<IPv4>&port=<port>&id=<receiver id>&name=<name>&server=<server id>&security=sealed&key=<base32>
  ```

  `host` and `port` are the address and port the listener is bound to; `key` is the 16-byte pairing key in RFC 4648
  base32 without padding (26 characters). Values are percent-escaped, `+` included, since Android's `URLDecoder` reads
  `+` as a space. Android wants exactly `v=2`, an IPv4 literal, a port, an `id` and the key
  (`SiloCastPairingLink.parse`); Apple a private or link-local IPv4 address, a port, an `id`, a `server` and the key
  (`SiloControlPairingLink`). Both ignore parameters they do not know and read no identity from the link. A phone keeps
  the link's address and port, and finds the receiver again by `id` over DNS-SD or dials them.

### 15.4 Messages

- **Envelope.** UTF-8 JSON, `{"type": "<kind>", "v": 2, "<kindKey>": {…}}`, the payload under the kind in camelCase
  (`handoffOffer` for `handoff_offer`); `ping` and `pong` have none, `close` an optional `{"reason": "…"}`. Members are
  camelCase, members without a value are left out, unknown members are ignored. The phones send the payload before
  `"v"`; order does not matter. Protocol version 2 only: Android lists `[2]`, Apple `[1, 2]`. Granary's code is
  `SiloCastMessages` with its own source-generated `SiloCastJsonContext`; Granary escapes only what JSON must, so
  "Elena's PC" goes out as it is.
- **Reading** follows silo-roku's `protocol.bs` `decode`: a frame that is not a JSON object with a text `type`, nests
  deeper than 16, names a member twice, or is a known type whose payload lacks a required member or has one of the
  wrong kind is malformed and ends the connection. An unknown `type`, a type only a receiver sends (`state`, `error`,
  `handoff_ready`, `handoff_challenge`) and a `control` with an unknown `name` (old phones still send
  `set_hdr_enabled`) are skipped and the connection stays. `close` is read leniently: a payload that is not
  `{"reason": "<text>"}` is no reason, never a broken frame.
- **What Granary handles**, required members in bold:

  | Type | Payload | What Granary keeps |
  |---|---|---|
  | `hello` | **`role`** (`phone` or `tv`), **`deviceName`**, **`deviceId`**, **`supportedVersions`** (integers), `serverId`, `serverName`, `serverIdentity`, `features` (text), `passive`, `clientKind` | all but `clientKind`; a `deviceId` or `serverIdentity` over 128 characters (both are UUIDs), a `deviceName` or `serverName` over 1024 (Silo Server's own limit for a server's name) or a `serverId` over 2731 (the id of a 2048-byte address, the longest Silo's Roku app keeps) makes the `hello` malformed, and only the first 32 `features` are kept |
  | `control` | **`name`**, and one of `seconds`, `trackId` (integer), `speed`, `volume`, `value`, `enabled`, `milliseconds` (integer) | all |
  | `launch` | **`serverId`**, **`playback`** {**`contentId`**, **`startFromBeginning`**, `fileId`, `audioTrackIndex`, `subtitleTrackIndex`, `libraryId` (integers), `resumePosition`, `pinsVersion`} | all but `libraryId`; `fileId` as text; a track index outside a 32-bit integer is dropped |
  | `handoff_offer` | **`requestId`**, **`serverId`**, **`serverURL`**, **`profileId`**, `serverName`, `profileName`, `title`, `serverIdentity`, `serverEndpoints`, `resumeToken`, `replaceConfirmed`, `replacingContentId` | `requestId`, `serverId`, `serverIdentity`, `profileId`, `replaceConfirmed`, `replacingContentId`: the phone's addresses and token are dropped as the frame is read, so nothing later can contact them |
  | `handoff_cancel` | **`requestId`**, **`reason`**, `message` | `requestId` |
  | `presence` | **`passive`** | all |
  | `ping`, `pong` | none | |
  | `close` | `reason` | `reason` |

- **Control names** (`SiloCastControls`): `play`, `pause`, `play_pause`, `seek` (`seconds`, absolute), `stop`,
  `select_audio_track` (`trackId`), `select_subtitle_track` (`trackId`, absent for off), `set_playback_speed`
  (`speed`), `set_quality` (`value`), `set_video_gravity` (`value`: `fit` or `fill`), `set_subtitle_sync_ms`
  (`milliseconds`), `set_subtitle_position` (`value`: `bottom`, `lower-third`, `top`), `set_volume` (`volume`, 0 to 1),
  `set_muted` (`enabled`), `play_next`.
- **What Granary sends:**

  | Type | Payload |
  |---|---|
  | `hello` | `role: "tv"` (every Silo receiver says `tv`), `deviceName` (the PC's name), `deviceId` (the receiver id), `serverId`, `serverName`, `serverIdentity` when known, `supportedVersions: [2]`, `features`: `multi_controller`, `close_reason`, `resume_token`, `replace_confirmation`, `presence`. Not the Roku app's `volume_mute_only` and `no_playback_speed`: Granary sets a level and a speed |
  | `state` | below |
  | `error` | `code`, `message`; the phone shows the message as it is |
  | `handoff_ready` | `requestId`, the offer's own `serverId`, `profileId`, `sessionExpiresAt` (a day on, UTC to the second, `2026-11-14T19:17:36Z`; required, nothing reads it), `reused: true`, `resumeToken` to a phone that lists `resume_token` (15.6) |
  | `handoff_cancel` | `requestId`, `reason`, `message` |
  | `ping`, `pong` | none |
  | `close` | `reason`, only to a phone that lists `close_reason`; otherwise bare |

- **`state`** (`SiloCastState`). The Android phone fails to decode a `state` without any of these, and drops the
  session: **`title`**, **`isPlaying`**, **`isLoading`**, **`isBuffering`**, **`currentTime`**, **`duration`** (seconds in
  the title's own time), **`audioTracks`**, **`subtitleTracks`** (`{kind, trackId, title, detail?}`, `trackId` an
  integer that is the receiver's own number), **`qualityOptions`** (`{id, label, detail?}`), **`activeQualityId`**,
  **`isQualitySwitching`**, **`playbackSpeed`**, **`videoGravity`**, **`hdrEnabled`**, **`supportsVideoGravity`**,
  **`supportsHDRToggle`** (always `false`), **`volume`** (0 to 1), **`isMuted`**, **`hasNextEpisode`**. Optional:
  `contentId`, `subtitle` (the episode line), `selectedAudioTrackId`, `selectedSubtitleTrackId`, `subtitleSyncMs`,
  `supportsSubtitleDelay`, `supportsSubtitlePosition` (always `false`), `nextEpisodeTitle`, `error`. Granary never
  sends `sessionId`, `posterUrl` or `overview`; Silo's Roku app does not send the last two either: image addresses can
  carry signed query strings, and the phones look artwork up by `contentId`. The idle state is `title: "Ready"`, no
  `contentId`, empty lists, `activeQualityId: "auto"`, `videoGravity: "fit"`, volume 1.
- **Error codes** (`SiloCastErrors`): `unauthorized`, `version_unsupported`, `server_mismatch`, `player_not_ready`,
  `command_failed`, `rate_limited`, `too_many_controllers`, `handoff_required`, `launch_pending`, `launch_failed`,
  `watch_party_active`. **Close reasons** (`SiloCastCloseReasons`): `replaced`, `tv_disconnected`,
  `too_many_controllers`, `timeout`, `unauthorized`. **Cancel reasons** (`SiloCastCancelReasons`): `superseded`,
  `replace_confirmation_required`, `watch_party_active`, `version_unsupported`, `launch_pending`, `handoff_failed`,
  `controller_cancelled`.

### 15.5 What Granary answers

The phone shows an `error`'s or a `handoff_cancel`'s `message` as it is. Granary's texts are Silo's Roku app's with
"Roku" as "PC" (`RemoteTexts`; silo-roku's `receiver.bs`, `AppSceneControl.bs`, `PlayerRemote.bs`). Texts marked
*new* have no Silo source.

| When | Granary sends | `message` |
|---|---|---|
| A `hello` that is not a phone's, lists no version 2 or names no server | `error version_unsupported`, then `close unauthorized` | "Update Silo on both devices to continue." |
| A command or launch from a phone on another server, or before its `hello` | `error unauthorized` | "Connect with a matching Silo account first." |
| A command with no player open (except `stop`, which is simply done), or while a file played directly is open | `error player_not_ready` | "The PC player is not ready yet." |
| A command other than `stop`, `set_volume` and `set_muted` while a title still loads or after it failed | `error player_not_ready` | "The PC player is not ready yet." |
| `play_next` without a next episode | `error command_failed` | "There is no next episode." |
| Play, pause or seek a Watch Party's rules refuse | `error command_failed` | "This Watch Party does not allow this playback action." |
| Any other command the player refuses (a speed in a Watch Party) | `error command_failed` | "Not available on this PC." |
| More than 40 commands, offers and launches at once, or 20 a second after that; or more than 10 of `hello`, `presence` and `handoff_cancel` at once, or 5 a second after that (the message is dropped) | `error rate_limited`, at most once a second for each of the two budgets | "Too many commands. Slow down and try again." |
| A fifth phone's `hello` while four phones control actively | `error too_many_controllers`, `close too_many_controllers` | "Too many devices are controlling this PC. Disconnect one and try again." |

Offers and launches have their answers in 15.6.

Closes: `replaced` for an older connection of a phone that said `hello` again, `too_many_controllers` for a connection
closed to make room, `timeout` without a `hello` within 5 seconds, `tv_disconnected` when the PC lets phones go
(Disconnect Remote, the switch, a stop). A reason goes only to a phone that lists `close_reason`, except with the
refusal of a fifth phone, as on silo-roku. A connection that has not said `hello` and is closed to make room for a
newcomer gets no answer. An unknown type and an unknown control
name get no answer; a known type with a malformed payload ends that connection with a bare `close`.

A command that changes nothing (play while playing, the quality that is chosen), a command without its argument, a
number that is not finite, a track number that names no track the player still lists, a speed at or below zero, a quality the
menu does not offer and `set_subtitle_position` get no answer either. Other numbers are brought into range first: a
seek into the title, a volume into 0 to 1, a speed to the nearest of 0.5× to 3×, a subtitle delay into ±10 seconds.

### 15.6 Starting a title

A phone starts a title on the PC in three steps, the same for every launch (`SiloCastController.launchOnConnectedTarget`,
silo-roku's `AppSceneControl.bs` `controlOffer`, `controlReady`, `controlLaunch`): it connects and says `hello`, offers its
server and profile (`handoff_offer`), and after `handoff_ready` sends `launch`. Granary builds only the case where the
phone's profile is the one signed in on the PC (silo-roku's `silocontrol.md` section 8.1): it is ready at once, on the
PC's own sign-in, makes no request to the server, never changes server, account or profile, and never sends
`handoff_challenge` (stage C, a sign-in the phone approves, is not built). Code: `RemoteReceiver.Launch.cs`,
`RemoteReceiverPolicy.RequestFor`.

**The offer.** Granary reads `requestId`, `serverId`, `serverIdentity`, `profileId`, `replaceConfirmed` and
`replacingContentId`; `serverURL`, `serverEndpoints`, `profileName`, `title` and `resumeToken` are dropped as the frame
is read, so no address a phone names is ever contacted and a token sent back never stands in for the checks. Each offer
is checked afresh, in this order:

| When | Granary sends | `message` |
|---|---|---|
| Before the phone's `hello` | `handoff_cancel version_unsupported` | "Update Silo on both devices to continue." |
| The receiver does not run, or still runs for the server before the PC's active one (just after a change of server) | `handoff_cancel handoff_failed` | "The PC player is not ready yet." |
| The phone's `hello` or the offer names another server | `handoff_cancel handoff_failed` | "This PC plays from {server name}." |
| This profile is in a Watch Party's room | `handoff_cancel watch_party_active` | "Leave the Watch Party on the PC first." (*new*) |
| Another profile than the one signed in on the PC, or none | `handoff_cancel handoff_failed` | "Granary is signed in with another profile. Switch profiles on the PC to play from this phone." (*new*) |
| The profile signed in on the PC | `handoff_ready`: the offer's `requestId` and its own `serverId` text, the `profileId`, `sessionExpiresAt` a day on, `reused: true`, and a `resumeToken` to a phone that lists `resume_token` | |

- **The resume token** is 32 random bytes in hex, made once per connection, kept in memory only and never compared:
  Granary takes no token back.
- **Readiness** is one connection's alone, as on silo-roku and Silo's TV apps: a newer ready offer, on any connection,
  voids the one before. It is void too once the PC's profile or server changes (also when the same one comes back),
  and it ends with its connection. A connection on its way out (a newer one of the same phone took its place while its
  offer waited) gets no answer and is never made ready, so it cannot take the newer one's readiness away. A phone's own
  `handoff_cancel` changes nothing, as nothing waits on an offer.
- **Replacing a title.** The phone asks its own user before it offers another title while the PC's status shows one
  playing, and sends `replaceConfirmed` with `replacingContentId`. Granary never answers `replace_confirmation_required`:
  Silo's receivers do only when a title plays under another profile than the offered one, and Granary readies only its
  own. So a launch replaces what plays at once, without a question on the PC (the owner's decision).

**The launch**, in this order (silo-roku's `controlLaunch`, with the PC's lock where the Roku app checks its shell):

| When | Granary sends | `message` |
|---|---|---|
| From a phone on another server, or before its `hello` | `error unauthorized` | "Connect with a matching Silo account first." |
| No ready offer on this connection, or one made before the profile or the server changed | `error handoff_required` | "Prepare the phone profile before playing." |
| The receiver still runs for the server before the PC's active one | `error player_not_ready` | "The PC player is not ready yet." |
| `serverId` names another server (by id, or by the identity the phone's `hello` named) | `error server_mismatch` | "This PC is connected to a different Silo server." |
| Windows is locked | `error player_not_ready` | "The PC player is not ready yet." |
| This profile is in a Watch Party's room | `error watch_party_active` | "Leave the Watch Party on the PC first." (*new*) |
| A launched title is still opening (below) | `error launch_pending` | "A title is already starting on this PC." |
| `contentId` is not an id Silo Server makes: 1 to 256 characters, each printable ASCII but the space, and not `.` or `..` (silo-server's `ValidContentID`) | `error launch_failed` | "This title is no longer available." (the player's words for a title the server does not have) |
| Otherwise | the player opens the title, as a detail page's Play does; then the status | |

- **What plays.** `contentId` is the title. `startFromBeginning: true` starts over; else a `resumePosition` above 0
  starts there, in the title's own seconds and without this PC's Rewind on resume (`PlayRequest.At`; one past the end
  of the file resumes instead). Otherwise the profile's saved point applies. Downloads follow the same order.
  A `fileId` is the version (`PrePlayChoice`, pinned with
  `pinsVersion: true`) with its picks: `audioTrackIndex` as the audio ordinal (a negative one picks none), and
  `subtitleTrackIndex` as the combined ordinal the start takes, any negative one off; both phones send this receiver
  type that ordinal. Picks without a `fileId` are dropped, and `libraryId` is not read. The server decides, under the
  PC's profile, whether the title may play.
- **Only for that sign-in.** The request is bound to the server entry and the profile the offer was ready for
  (`PlayRequest.OnlyFor`); the playback checks them again as it starts and once more after its reads, right before the
  start, and should the PC have switched profile or server in between, it starts nothing and the player says "This title was started for a profile that is no longer
  signed in." (*new*).
- **The status at once.** The phone gives up 30 seconds after the launch without its `contentId` in the status. From
  the launch on, the status shows the title loading (`title: "Loading"`, `isLoading: true`, its `contentId`), also while
  the title before still plays, until a player that opened after the launch shows it.
- **Opening** lasts until that player shows the title no longer loading, or shows it failed: the phone that launched
  it then gets `error launch_failed` with the player's message, here and as the status's `error`, only when it is one of
  Granary's own failure texts, which name nothing (`RemoteTexts.PlayerError`: a fixed set, and the server's error
  status, a wait or mpv's error text in Granary's own wording), and then in English whatever language the PC shows, as
  every text Granary sends a phone and as Silo's receivers send theirs. Any other text, such as a server's terminal
  message or an administrator's stop message as they wrote them, goes out as "This title could not be played on this
  PC." (*new*). A player that showed it and closed before it loaded,
  and 30 seconds without it, end it too (silo-roku's `CONTROL_LAUNCH_WAIT_MS`).

### 14.8 Series monitoring

A monitor keeps a series downloaded on this PC (`silo-server/docs/downloads-api.md`, 8, 9.2 and 11.8); it belongs to the
account, the profile and the PC (`X-Silo-Device-Id`). The server has no worker of its own: the client syncs each monitor,
which registers the episodes it takes, and then takes those new entries from the registry (14.3). Every call goes through
`Api/Downloads/DownloadSubscriptionsApi`, bound to its profile, as Silo's Apple app calls them
(`APIv2Client+DownloadSubscriptions.swift`), and to its account as well (`SiloRequestOptions.Account`: profile ids need not
differ between accounts): every list, sync, read, create, change and stop.
Only the Apple app monitors series; the Android app has unused plumbing, the web none.

- Capability (14.1): `series_monitoring` (monitors can be made), `monitoring_modes` (the modes a new monitor may take:
  `all`, `future`, `latest_season`, `specific_seasons`) and `monitor_quality` (a monitor keeps a `quality`; without it,
  monitors download originals and the member is absent). Granary offers Monitor only when downloads are usable and
  `series_monitoring` is set (`DownloadCapability.CanMonitorSeries`); a monitor that exists stays shown, so it can be stopped.
- `GET /api/v2/downloads/subscriptions?limit=100[&cursor=]` → `{ items: [DownloadSubscription], page }`, newest first, paused
  ones included. Every page is read before a monitor counts as gone; a cursor or a monitor that comes back, a page a cursor asked for
  that says nothing of its paging, a page over the
  limit, a monitor without `id`, `series_id` or `etag`, or more than 1000 pages makes the list not whole, and nothing is
  taken from it. `GET .../subscriptions/{id}` → one, with its current `etag`.
- `DownloadSubscription`: `id`, `series_id`, `mode`, `season_numbers` (int array), `target_season?` (`latest_season`'s
  first season), `delete_watched`, `max_storage_bytes` (int64, 0 for no limit), `quality?`, `active` (false while paused),
  `created_at`, `updated_at`, `etag` (the validator, quotes and all).
- `POST /api/v2/downloads/subscriptions` with `{ series_id, mode, season_numbers? (only for specific_seasons), delete_watched,
  max_storage_bytes, quality? (only with monitor_quality) }` → `200` monitor. When this PC already monitors the series, the
  server answers with that monitor unchanged, so Granary then sends what differs as a `PATCH`. Never sent twice: after no
  answer, a 409 or a 5xx, the list (above) tells whether it was made. A 422 (`validation_failed`) is a choice the server does
  not take.
- `PATCH /api/v2/downloads/subscriptions/{id}` with `If-Match: <etag>` and only what changes (a member left out stays; null
  is refused) → `200` monitor with its new `etag`. A quality is sent only when it changes (the server checks the account's
  transcode permission for any quality it gets), and so is the mode. `412` (the validator is stale) or `409` (the monitor
  changed while the server applied the write): Granary reads the monitor again and says it changed, in the Apple app's words,
  and sends nothing more; the viewer saves again over what they now see. The Apple app sends the same fields once more under
  the new validator; Granary does not, as for every other write with a version (`AGENTS.md`). `404`: the monitor is gone.
  `428` (no `If-Match`) cannot happen: every write sends one.
- `DELETE /api/v2/downloads/subscriptions/{id}` with `If-Match` → `204`; `404` is gone already. The downloads it registered
  stay, on the server and the PC. A `412` or `409` reads the validator again and deletes once more, as the Apple app does:
  stopping does not depend on what changed.
- `POST /api/v2/downloads/subscriptions/sync?limit=100[&cursor=]` with `{ subscription_id, etag }` (the `etag` read before the
  first page, on every page) → `{ subscription_id, registered, examined, page: { has_more, next_cursor? } }`. Pages follow
  `next_cursor` while `has_more`, also when `registered` is 0. A page that got no answer is sent again with the same body and
  cursor, twice at most, a second and two seconds later; a repeated page skips what it registered already. `409`: the monitor
  changed, so it is read again and the sync starts over under its new `etag`, twice at most. `404`: the monitor is gone, or
  its series is no longer the profile's; a read of the monitor tells which. An answer that names another monitor is no
  answer. Paused monitors register nothing and are not synced. A `delete_watched` monitor's sync passes over the episodes the
  profile finished, and no sync registers an episode this PC deleted while the monitor existed (14.6's `DELETE`).
- Monitor rows: the sync's entries are the registry's own (14.3): `content_id` the series, `episode_id` the episode, `status`
  `ready`, or `preparing` for a bitrate `quality`. Granary takes every entry of a monitored series (`content_id` is one of the
  profile's monitors' `series_id`) that it does not keep and has no `DELETE` waiting for, whose status is `preparing`, `ready`,
  `downloading` or `completed`, with its manifest (14.5) for its title and numbers; it downloads as any other. The Apple app
  takes every unknown entry; Granary only a monitored series', so an entry from elsewhere never starts downloading.
- `max_storage_bytes` is the client's to keep (the server only roughly holds registration back): Granary starts no
  episode of the series that would take its downloads past it, and deletes nothing for it.

## Appendix: where docs and code disagree

These were found while deriving this document. The code is authoritative; the entries explain why
this document deviates from a server doc, a fixture, or a reference client. Items marked "not
verified" need a live server or the Phase 1 spike.

### Discovery, sign-in, tokens, profiles

- Android's `HealthApi` calls a root `/health` (`silo-android/shared/.../network/api/HealthApi.kt:23`)
  and its migration doc calls that the unversioned liveness route; the server mounts health only at
  `/api/v1/health` (`silo-server/internal/api/router.go:3155-3157`). Apple uses `/api/v1/health`.
- Device poll interval is 3 s in code (`silo-server/internal/auth/device_login.go:65`); fixtures
  show 5. Access-token fixtures show `expires_in: 3600`, the default is 8 h. Use returned values.
- verify-pin fixture has an `expires_at` timestamp; production returns `null`.
- Refresh-token reuse (old tokens stay valid) is undocumented.
- OpenAPI lists no `429` for device start/poll/cancel, but they are rate-limited.
- Android comments say access-policy changes invalidate PIN tokens; the server ties them only to
  the PIN revision.
- Android's relative-URL rebasing drops a reverse-proxy path prefix
  (`AuthInterceptorImpl.kt:920-932`); `system/connections` endpoint URLs are origin-only, while the
  device-login base keeps the path.
- Android ignores `password_change_required` and `Retry-After` on login/PIN lockouts.
- A disabled account looks different per path: login `403 permission_denied`, refresh
  `401 session_expired`, API key `401 invalid_token`.
- `client_upgrade_required` is in the catalog but no v2 handler emits it.

### Catalog

- `bitrate`: `getWatchState` documents bits/s (`silo-server/internal/apiv2/watch.go:78`, fixture
  `8000000`), `FileVersion` documents kbps (`catalog_items.go:338`); the scanner stores kbps.
- The "unit in the field name" rule is not followed everywhere (`duration`, `runtime`,
  `{start, end}` markers in catalog detail vs `duration_seconds`, `{start_seconds, end_seconds}` in
  `/watch`).
- `CatalogItemDetail.extras[].file_id` is an integer despite "all IDs are strings".
- `listCatalogItems` documents sort keys `rating` and `random`, which the code rejects with
  `422 invalid_sort_field`.
- `queryCatalogItems` documents "default added date, newest first"; the code defaults to `title`
  ascending without `q`.
- `type` is not validated: an unknown value is ignored and the request becomes unscoped
  (`catalog_parser.go:472-478`). The contract's `422` rule covers unknown fields only, so a
  misspelled `type` silently widens the result. Send only the documented values.
- The configuration that distinguishes Continue Watching/Listening/Reading (`continue_type`) and
  Recently Added Movies/TV (`media_scope`) is absent from the `Section` objects of
  `listHomeSections`/`listLibrarySections`; it is readable only through `getProfileSectionSettings`
  (member `config`).
- Fixtures use fake ids (`movie:heat-1995`, section `continue_watching`); real default section ids
  are `default-continue-watching`, `system-next-up`, ….
- Android still uses the discouraged entry-or-404 favorites/watchlist read.

### Playback protocol

- The protocol document uses v1 paths and envelopes (`GET /playback/capability`,
  `{error, message}`, `400`/`426`); v2 uses `/playback/capabilities`, Problem Details and `422`.
- The v2 capability body has no `enabled` or `transformations` and requires `X-Profile-Id`; the
  protocol document says no profile is needed.
- v1 codes `stale_playback_plan`, `idempotency_key_reused` and `replan_in_progress` all map to v2
  `409 conflict` (only `detail` differs), although the protocol asks clients to wait specifically on
  `replan_in_progress`.
- Body caps 256 KiB / 32 KiB in the protocol document vs 1 MiB on v2.
- The v3 JSON Schemas are lax (`additionalProperties: true`, optional `quality_preference` and
  `client_features`); the v2 OpenAPI requires `quality_preference` on start and replan and
  `client_features` on start (optional on replan), and rejects unknown members.
- Media file ids are integers in the v3 schemas and golden files, strings on v2.
- `decision-response.schema.json` requires a non-empty `available_qualities` with a source entry;
  v2 strips the source entry and allows `[]`.
- `attempt_count` is described as bounding the chain; the code only validates its range.
- The playback capabilities handler sets `Cache-Control: no-store` itself
  (`silo-server/internal/apiv2/playback.go:367`), but the capability registration adapter overwrites
  it with `private, no-cache` plus an `ETag` (`silo-server/internal/apiv2/capability_response.go:100-125`),
  so `docs/playback-api.md:28` is right about the wire behaviour.
- Android does not implement the "404 → new attempt" rule for v2 sessions, the §6.2 reconnect
  algorithm, or `plan_invalidated_v1`; it sends `max_resolution: "sd"`, which parses as no limit.

### Media delivery and stream auth

- `header_refresh: session` and `header_refresh_url` (protocol §4:744-746) are never emitted; plans
  always carry `none` and empty `headers`. The `auth_header_refresh` capability is ignored.
- OpenAPI says header-authenticated media requires the `Authorization` header and the profile
  selector (`silo-server/internal/apiv2/playback_delivery.go:105`); the API origin also accepts
  `?token=` and admits requests without `X-Profile-Id`. Only the proxy enforces header-only.
- `docs/playback-api.md:361-367` says plan URLs carry `st`; stale for header-auth mode.
- `docs/playback-api.md:458-459` says Apple and Android use `/api/v1`; both call
  `/api/v2/playback/start`.
- OpenAPI for `getPlaybackSubtitle` omits `embedded_stream_index`, `external_subtitle_key` and
  `timestamp_offset` (all accepted) and lists `st`, which §4.2 says subtitle URLs never carry.
- v2 media errors lose their legacy codes (`playback_session_not_found` → `not_found`), while the
  protocol text still names the legacy codes.

Not verified (Phase 1 spike):

- FFmpeg/mpv handling of a WebVTT HLS subtitle rendition with `X-TIMESTAMP-MAP`.
- Whether mpv's `sub-add` uses `http-header-fields` for the subtitle fetch.
- Which FFmpeg version the chosen libmpv build bundles.

### Progress, markers, realtime

- `playback-protocol-v3.md:381-401` still describes the v1 progress and stop calls: both answer
  `204`, stop takes no body, a repeated DELETE answers `404`, an ended session is
  `404 playback_session_not_found`. On v2 both answer `200 PlaybackMutation`; progress for an
  unknown, client-stopped or expired session is `404 not_found`, and for an admin-ended session
  `410 playback_session_ended` (not declared in `openapi.json` for `updatePlaybackProgress`). v2 stop
  requires a JSON body `{ installation_id, stop_id }` (a DELETE without a body is `422`), and a
  repeated stop answers `200 replayed` until the attempt row expires.
- `silo-android/docs/api-v2/android-migration-status.md` lists `/api/v2/progress` as migrated (no
  production caller) and omits `/playback/{id}/progress` and `DELETE /playback/{id}`, which Android
  does use (`PlaybackV2Api.kt:352-379`).
- `progress-bulk.md:43-50` says Android feeds progress through sync; Android's `syncProgress` is a
  stub and only sequenced session progress is used.
- `PlaybackSessionLifecycle.kt:47-49` claims 404 renewal and outage recovery for progress; the
  reporter bypasses both for sequenced (all v2) sessions.
- Markers allow repeated kinds (`marker_segments`), but Android reads only the singular
  `intro`/`credits`/`recap`/`preview` fields (intro drives skip, credits drives auto-advance) and
  ignores `marker_segments`.
- `markWatched` is described as a no-op when repeated but tagged `non_retryable`.

Not verified (needs device testing in Phase 1/4):

- Whether mpv's `time-pos` is rebased for MPEG-TS sources or HLS segments carrying source PTS
  (relevant for `timeline_offset_seconds`).
- Whether chapter times are adjusted for a non-zero container start.
- Rate limits on progress beyond the generic `429`.
