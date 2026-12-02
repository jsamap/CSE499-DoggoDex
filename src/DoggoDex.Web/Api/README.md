# `DoggoDex.Web.Api`

The web app talks to the API through two interfaces — `IProfileApi` (search, one profile) and `IReviewApi`
(the review list and posting) — and picks an implementation from configuration. Both implementations return
the real `DoggoDex.Shared` DTOs, so switching between them never touches component code:

| | mocks | HTTP |
| --- | --- | --- |
| Types | `MockProfileApi`, `MockReviewApi` | `HttpProfileApi`, `HttpReviewApi` |
| Data | seeded in memory (`MockProfileData`, `MockReviewData`) | `/api/search`, `/api/profiles/{slug}`, `/api/reviews` |
| Needs the API running | no | yes |
| Needs a JWT | no | yes — profile and review reads are `[Authorize]` on main |

Main's own `DoggoDexApiClient` (`Services/DoggoDexApiClient.cs`) stays as it is and is registered in the same
place, so every client shares one base address and one token.

## One switch, one base address, one token

`ApiServiceCollectionExtensions.AddDoggoDexApi` is the only registration point:

- **`Api:UseMocks`** — default **false**. `appsettings.json` leaves it false, so staging and production talk to
the real API even if the key is missing; `appsettings.Development.json` sets it true so `dotnet run` gives a
working UI with no API, no database and no login.
- **`ApiBaseUrl`** — the single base address, read by `ApiConfiguration.ResolveBaseAddress`. The old
  `Api:BaseUrl` key still works as an alias (`ApiBaseUrl` wins when both are set). In Development a missing
  value falls back to the API's dev port (`http://localhost:5020/`); anywhere else it throws at startup
  instead of quietly sending traffic to localhost.
- **`Api:AccessToken`** — an optional JWT, attached as `Authorization: Bearer <token>` by
  `BearerTokenHandler` to every outgoing request that does not already carry one. This is a **development
  stand-in** for the sign-in flow (DOG-11) so the real API can be exercised before a login page exists.
  **It is Development-only, and enforced:** `ApiConfiguration.ResolveAccessToken` runs during
  `AddDoggoDexApi`, so a host whose environment is not `Development` and whose configuration contains the
  key **fails at startup** with a message naming `Api:AccessToken`. As a second line of defence,
  `ConfiguredApiTokenStore` reads through `ApiConfiguration.AccessTokenOrNull`, which answers `null` outside
  Development — so no request can carry a configured token even if a host skipped the startup check. Never
  set it in `render.yaml`, in a Render environment group, or in a deployment's `.env`; a deployment gets its
  token from the sign-in flow, which replaces `ConfiguredApiTokenStore` alone.

## The review contract is main's (DOG-18..20)

`ReviewsController` is the source of truth, and it is id-based, not slug-based:

- `GET api/reviews?ownerId=` or `?dogId=` — approved reviews for one target, newest first, **unpaged**: the
  endpoint answers a bare array, so `HttpReviewApi` slices the requested page locally and reports the true
  `TotalCount`. If the API grows `page`/`pageSize`, that slicing becomes a pass-through.
- `POST api/reviews` — body `CreateReviewRequest` with `OwnerId` *or* `DogId`; the reviewer id and reviewer
  type come from the token. `401` anonymous, `400` self-review or an out-of-range score, `409` duplicate.
- A new review is stored `Approved` and the list only returns approved rows, so the mock does the same; the
  "only the author sees a pending review" rule is still honoured for the seeded pending row.

That is why the UI passes a `ReviewTarget` (id + `IsDog`) built from `ProfileLookupResponse`, and why the
review card shows a reviewer **type** badge instead of a name: `ReviewResponse` carries no reviewer display
name. Adding one is a follow-up request on DOG-18..20, not something the web app can invent.

## Developing against the real API

```bash
# one terminal
dotnet run --project src/DoggoDex.Api          # http://localhost:5020

# another: turn mocks off and hand the web app a token
Api__UseMocks=false \
Api__AccessToken="$(curl -s -X POST http://localhost:5020/api/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"email":"...","password":"..."}' | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')" \
dotnet run --project src/DoggoDex.Web
```

Without a token the API answers `401`. That is not treated as a failure: a `401` raises
`SignInRequiredException` (a `403` does not — a token was sent but the role is wrong, which signing in cannot
fix), and `/search` and `/p/{slug}` render "Sign in to continue" instead of the retry card.

## Files

- `ApiConfiguration.cs` — `ApiBaseUrl` / `Api:UseMocks` resolution, in one place.
- `BearerTokenHandler.cs` — `IApiTokenStore`, the config-backed store, and the handler that attaches the token.
- `ApiToken.cs` — reads `sub` out of a JWT without validating it, so the UI can recognise its own rows.
- `ApiServiceCollectionExtensions.cs` — registers `DoggoDexApiClient`, `IProfileApi` and `IReviewApi` on one
  `HttpClient` setup, with mocks behind `Api:UseMocks`.
- `IProfileApi.cs` / `HttpProfileApi.cs` — `SearchAsync(q, type, page, pageSize)` and `GetProfileAsync(slug)`.
  `null` from `GetProfileAsync` is the API's 404; a 401 is `SignInRequiredException`.
- `SignInRequiredException.cs` — the API said 401 and no token is available (DOG-11).
- `IReviewApi.cs` / `HttpReviewApi.cs` — `ReviewTarget`, `ListAsync`, `CreateAsync`, and the outcome enum the
  form renders.
- `ReviewJson.cs` — tolerant enum reading, so the client works whether the API writes enum names or ordinals.
- `MockProfileApi.cs` / `MockProfileData.cs` — the seeded profile set. Browse mixes owners and dogs ordered by
  name then id; free text is an AND over name tokens (breed is *not* searched); a pasted link, slug, GUID or
  legacy shareable id is classified into `matchType` `Slug` / `Id` (a slug match outranks a shareable-id
  match); `page < 1` becomes 1, `pageSize` 0 becomes 20 and anything over 50 is clamped to 50 — the clamped
  value is what comes back in `PageSize`, so read it from the response.
- `MockReviewApi.cs` / `MockReviewData.cs` — the seeded reviews, keyed by the same owner/dog ids as the
  profile set, with the same duplicate rule and the same immediate `Approved` status as the API.
- `MockCurrentUser.cs` — the fake signed-in user (id + role) standing in for the token's claims.

Two behaviours are easy to get wrong when writing pages against the mock:

1. `AverageRating` is `null` (not `0`) whenever `ReviewCount == 0`. Render `StarRating` with the nullable
   value and let it show "No reviews yet".
2. Digit-only input that is not a GUID is classified as `Text`, not `Id` — that is what the API does, so a
   bare `12345` is a text search with no results.

## What is still borrowed from unmerged PRs

`IProfileApi` is typed against `DoggoDex.Shared`, and the search types it needs are still on the open search
PR (DOG-23) rather than on `main`:

| File | Comes from |
| --- | --- |
| `src/DoggoDex.Shared/Search/SearchDtos.cs` | PR **#12** (DOG-23, paged search) |
| `src/DoggoDex.Shared/Common/PagedResult.cs` | PR **#12** (DOG-23, paged search) |

Both are byte-identical to the versions on `DOG-23-search-api`. **Do not edit them here:** a contract change
belongs in that PR and arrives through a normal merge. `ProfileLookupResponse` used to be copied here too; it
is on `main` now, so the copy is gone. The seeded mock set and `MockProfileApi.Classify` (a copy of
`DoggoDex.Api.Common.ProfileLinkParser`, which the web project cannot reference) stay until the search
endpoint lands.
