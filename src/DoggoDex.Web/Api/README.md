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
  stand-in** for signing in, so the real API can be exercised from a checkout without an account. It is now
  the *fallback*: once a visitor signs in, the token in their cookie is what every request presents
  (`HttpContextApiTokenStore` reads the cookie first). **It is Development-only, and enforced:**
  `ApiConfiguration.ResolveAccessToken` runs during `AddDoggoDexApi`, so a host whose environment is not
  `Development` and whose configuration contains the key **fails at startup** with a message naming
  `Api:AccessToken`. As a second line of defence, the store reads through `ApiConfiguration.AccessTokenOrNull`,
  which answers `null` outside Development — so no request can carry a configured token even if a host skipped
  the startup check. Never set it in `render.yaml`, in a Render environment group, or in a deployment's
  `.env`; a deployment gets its token from the sign-in flow.

## Signing in (E1)

The web app signs users in itself; the browser never holds the API's JWT:

1. `/login` posts to **this app**. The page calls `POST /api/auth/login` (`HttpAuthApi`) and, on a 200, writes
   an encrypted auth cookie (`Auth/AuthCookie.cs`) carrying the token and the user's `sub`/`email`/`role`.
2. Every later API call presents that token: `HttpContextApiTokenStore` reads the cookie's token, and
   `BearerTokenHandler` attaches it. The cookie is **HttpOnly** (no script can read the token), **SameSite=Lax**
   and **Secure outside Development**.
3. The cookie's `Expires` is the **JWT's own `exp`**, not a fixed session length — a cookie that outlived its
   token would keep someone "signed in" on pages that could only answer 401.
4. `POST /logout` (`AuthEndpoints.cs`, antiforgery-validated) deletes the cookie. Sign-out is a POST because a
   GET can be triggered by a prefetch, an image tag or a link in an e-mail.
5. `/register` creates the account and signs it in with the token `POST /api/auth/register` returns. The role
   is Owner, Establishment or Community — **Admin cannot be self-registered**, and the page refuses it before
   asking the API.
6. An API `401` is not a page-level warning: `SignInRedirectMiddleware` signs the visitor out (their token is
   evidently dead), and redirects to `/login?returnUrl=…&reason=expired`. A visitor who was never signed in gets
   the same redirect with `reason=required`. `returnUrl` is a local path or nothing — see `Auth/ReturnUrl.cs`.

`IAuthApi` has **no mock implementation** on purpose: a stand-in would create a signed-in session with no token
behind it, and every API call would still 401. With `Api:UseMocks=true` (the Development default) the pages work
from seeded data and `/login` says the sign-in service is unreachable. To use real accounts, run the API and
turn mocks off:

```bash
Api__UseMocks=false dotnet run --project src/DoggoDex.Web
```

Development seeds demo accounts with the shared password `Password1!` (`DbSeeder.SeedPassword`), e.g.
`jared@doggodex.com` (Owner) or `neighbor.alex@community.com` (Community).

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

# another: turn mocks off, then sign in at http://localhost:5xxx/login
# (demo accounts share the password Password1! in Development)
Api__UseMocks=false dotnet run --project src/DoggoDex.Web
```

`Api:AccessToken` still works as a shortcut — it saves you the sign-in round trip on a fresh checkout — but the
cookie always wins once somebody signs in, so you do not have to remove it when testing the real flow.

Without a token the API answers `401`, and that is no longer a page-level state: `SignInRedirectMiddleware`
sends the browser to `/login?returnUrl=…`, signing out a stale cookie on the way. A `403` is different — a token
was sent and the role is wrong, which signing in cannot fix — so it stays an ordinary failure.

## Files

- `ApiConfiguration.cs` — `ApiBaseUrl` / `Api:UseMocks` resolution, in one place.
- `BearerTokenHandler.cs` — `IApiTokenStore` and the handler that attaches the current user's token.
- `HttpContextApiTokenStore.cs` — the store: the signed-in cookie's token, else the Development stand-in. A
  singleton that reads `IHttpContextAccessor` per call, so concurrent requests never share an identity.
- `IAuthApi.cs` / `HttpAuthApi.cs` — `POST api/auth/login` and `POST api/auth/register`, and the outcome enum
  the sign-in and registration forms render.
- `ApiToken.cs` — reads `sub` and `exp` out of a JWT without validating it, so the UI can recognise its own rows
  and the cookie can expire with the token.
- `ApiServiceCollectionExtensions.cs` — registers `DoggoDexApiClient`, `IProfileApi`, `IReviewApi` and `IAuthApi`
  on one `HttpClient` setup, with mocks behind `Api:UseMocks`.
- `IProfileApi.cs` / `HttpProfileApi.cs` — `SearchAsync(q, type, page, pageSize)` and `GetProfileAsync(slug)`.
  `null` from `GetProfileAsync` is the API's 404; a 401 is `SignInRequiredException`.
- `SignInRequiredException.cs` — the API said 401. Nothing catches it per page any more: `Auth/SignInRedirectMiddleware`
  does, once, for every page.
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
- `MockCurrentUser.cs` — the fake signed-in user (id + role) the mock review path reports.

Two behaviours are easy to get wrong when writing pages against the mock:

1. `AverageRating` is `null` (not `0`) whenever `ReviewCount == 0`. Render `StarRating` with the nullable
   value and let it show "No reviews yet".
2. Digit-only input that is not a GUID is classified as `Text`, not `Id` — that is what the API does, so a
   bare `12345` is a text search with no results.

## Search and profile types come from the API contract

`IProfileApi` is typed against `DoggoDex.Shared`: `SearchDtos.cs`, `PagedResult.cs` and `ProfileLookupResponse.cs`
are all on `main` (the search endpoint landed in PR #22), so nothing here is a copy any more. **Do not edit
those files from this project:** a contract change belongs in the API and arrives through a normal PR.

What does stay local is the mock's own copy of the link classification: `MockProfileApi.Classify` mirrors
`DoggoDex.Api.Common.ProfileLinkParser`, which the web project cannot reference. It only has to be right for
mock mode; against the real API the server classifies.

