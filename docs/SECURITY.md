# Security

A pass over both apps for Sprint 4: what was checked, what was changed, and what is left as a deliberate risk.
It is written for the next person who has to decide whether something here is a bug or a decision — the
"accepted risk" entries are decisions, and each one says what closing it would cost.

Everything below was run on this branch. Where a check could only be done locally rather than on staging, it
says so.

## What changed

| Area | Before | Now | Where |
| --- | --- | --- | --- |
| Rate limiting | None. A script could try passwords as fast as the network allowed. | Fixed-window, per-IP limiter. 5 requests/minute on `POST api/auth/login` and `POST api/auth/register`; 120/minute everywhere else; `/health` exempt. Rejections are `429` with `Retry-After` and an RFC 7807 body. | `src/DoggoDex.Api/RateLimiting/RateLimitingExtensions.cs`, `AuthController`, `appsettings.json` (`RateLimiting`) |
| Client address | The API had no forwarded-header handling, so behind Render every request came from the proxy: logs, and now the limiter, would see one address. | `UseForwardedHeaders` first in the pipeline, `X-Forwarded-For` and `X-Forwarded-Proto`, known proxies/networks cleared. | `src/DoggoDex.Api/Program.cs` |
| HSTS / HTTPS redirect | Web redirected to https in every environment, including Development. | Both apps: HSTS + https redirect **only** outside Development, and placed **after** the forwarded headers. | `src/DoggoDex.Api/Program.cs`, `src/DoggoDex.Web/Program.cs` |
| Security headers | None. | `X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options`, `Permissions-Policy` on both apps; a **report-only** CSP on the web app. | `src/DoggoDex.Api/Security/SecurityHeaders.cs`, `src/DoggoDex.Web/Security/SecurityHeaders.cs` |
| JWT algorithm | The handler accepted any algorithm it had a key for. | `ValidAlgorithms = [SecurityAlgorithms.HmacSha256]`. The existing 32-byte key-length validation is unchanged and still runs at startup. | `src/DoggoDex.Api/Auth/AuthServiceCollectionExtensions.cs` |
| `AccessCheckController` | A development probe exposing `api/access-check/{owner,business,any}`. | Deleted; nothing referenced it. | — |
| Container users | Both images ran as root. | Both create `doggodex` (uid/gid 10001) with a writable home and `USER doggodex` before the entry point. `$PORT` handling and the 8080 default are unchanged. | `Dockerfile.api`, `Dockerfile.web` |
| CI triggers | `pull_request: branches: [main]` — a PR whose *base* was not main got no checks at all. | Any pull request; `workflow_dispatch` added; a warn-only dependency audit step. | `.github/workflows/ci.yml` |
| Account lockout | Nothing beyond the 5/minute limiter: an attacker could keep guessing slowly, forever. | Five consecutive failures lock the normalised e-mail for five minutes (`429` + `Retry-After`), identically for addresses with no account; a success clears the counter; idle rows are swept after a day. | `src/DoggoDex.Api/Auth/LoginAttemptTracker.cs`, `AuthController`, `appsettings.json` (`Auth:Lockout`) |
| Refresh tokens and revocation | Access tokens lived 60 minutes and nothing could revoke them: a stolen token was good for its full hour and a sign-out only dropped the cookie. | Access tokens live 15 minutes; `POST api/auth/refresh` rotates an opaque, single-use refresh token (7 days) and `POST api/auth/logout` revokes it. Only a SHA-256 hash is stored. The web app renews a session before its page renders, so a session lasts as long as it is used. | `src/DoggoDex.Api/Auth/RefreshToken.cs`, `Auth/RefreshTokenService.cs`, `AuthController`, `src/DoggoDex.Web/Auth/TokenRefreshMiddleware.cs`, `Auth/RefreshCoordinator.cs` |
| Photo uploads | No upload existed. | Type decided by magic bytes (JPEG/PNG only), 2 MB limit enforced twice, 10 photos per account, EXIF/XMP/text metadata stripped before storage, bytes in PostgreSQL, anonymous `GET` with `nosniff` + ETag, attach/remove ownership-checked. Business photo URLs limited to this API's own origin (an update may re-send the value already stored, so a profile written before the rule stays editable). | `src/DoggoDex.Api/Photos/*`, `Controllers/PhotosController.cs`, `EstablishmentsController` |
| Photo uploads from the web | The three editors took a free-text "Photo URL", so a page could point a profile at any origin. | Multipart file input on each save form; the browser posts the bytes to this web app, which uploads them through `IPhotoApi` (antiforgery-protected endpoint, no token in the page) and attaches the returned id. Nothing typed by a user reaches `ProfilePhotoUrl` any more; removal is a separate form. | `src/DoggoDex.Web/Photos/*`, `Api/{IPhotoApi,HttpPhotoApi,MockPhotoApi}.cs`, `Components/Shared/{PhotoField,PhotoRemoveForm}.razor` |

## Verification actually run

| Check | Result |
| --- | --- |
| `dotnet build DoggoDex.slnx -c Release` | 0 warnings, 0 errors |
| Full suite against a fresh `postgres:16` with `ConnectionStrings__DefaultConnection` set | All pass, including the new rate-limit, header and token-algorithm tests |
| `dotnet list DoggoDex.slnx package --vulnerable --include-transitive` | No vulnerable packages in any of the five projects |
| `docker build` for both Dockerfiles | Both succeed |
| `docker run --entrypoint id` on both images | `doggodex`, uid/gid 10001 — not 0 |
| Report-only CSP, per page, in headless Chrome | 15 violations, all `img-src`; no `script-src`, `style-src`, `font-src`, `connect-src` or `form-action` violations. Details below. |
| Token algorithm | HS256 accepted; HS512 with the same key, `alg: none`, and a token signed with a different key all answer `401` |
| Account lockout, live | Five wrong passwords → `401` ×5, then `429` with `Retry-After: 300` for the right password, and the same from an address with no account |
| Photo metadata stripping, live | A real 771-byte JPEG with a GPS EXIF block uploaded; the stored copy is 633 bytes, byte-identical to the same picture without EXIF, and ImageMagick reads it as a valid 4x4 JPEG. `If-None-Match` answers `304`. |
| Photo upload from the web UI, live | Real stack (API on :5020, web on :5080, `postgres:16`): the owner, dog and business forms render `enctype="multipart/form-data"` with a single `Photo` file input and no `Photo URL` textbox; posting the owner form stored the details, uploaded the file and attached it (`alt="Photo of …"` rendered, `IMG` served `200 image/jpeg` with `nosniff` and an `ETag`); a text file sent in the same field answered `200` with "Your details were saved, but the photo was not" and uploaded nothing; the separate remove form deleted the photo and the URL then answered `404`. |
| Refresh and revocation, live (`Jwt:ExpiryMinutes=1`) | A 60-second access token answered `200`, then `401` after 130 seconds; `POST api/auth/refresh` returned a new pair; the spent token answered `401` with the generic message while its successor still worked; `POST api/auth/logout` answered `204` twice and the token was then refused. The table held six rows, all revoked, each hash 32 bytes. |
| Session renewal in the browser, live | Signed in through the web form, left the tab alone past the access token's life, then loaded `/search` again: `200`, still signed in, and the response carried a re-issued cookie — the session outlived the token. After `POST /logout`, `/profile` answered `302` to `/login?returnUrl=…`, and the account's live refresh-token rows went from 1 to **0**. |
| Layout after renewal, live | Headless Chrome at 375 px and 1024 px on the renewed session: 5 profiles rendered, no "session expired" text, `scrollWidth == clientWidth` at both widths (no horizontal overflow). |

Not verified: Render's own proxy behaviour. The forwarded-header and https-redirect ordering is the documented
arrangement for a TLS-terminating proxy, but this branch was never deployed, so it is reasoning plus a local
container test rather than an observation on staging.


## Rate limiting

`RateLimiting:Auth` (5 per 60 s per address) covers exactly the two endpoints worth guessing at.
`RateLimiting:Global` (120 per 60 s per address) is the backstop for everything else, including the endpoints
that are anonymous on purpose. Both are configuration, so an operator can raise them without a code change;
the values in `appsettings.json` are what ships.

The limiter partitions on `HttpContext.Connection.RemoteIpAddress`, which is only correct because
`UseForwardedHeaders` runs before it — otherwise every partition key would be Render's proxy and one visitor
could spend the budget for everybody. A partition's window is read from configuration when that address is
first seen, so a changed limit affects new addresses immediately and existing ones on restart.

`POST api/auth/login` answering `429` does not tell an attacker whether an email exists — a wrong password and
an unknown address both get the same `401` and the same message.

**Accepted risk:** per-IP limits are defeated by anyone with a pool of addresses, and they treat a shared
address (a campus NAT) as one client. A real defence in front of that is a WAF or a CAPTCHA, which is a
product decision and an external service; this pass buys the cheap 90%.

## Account lockout (DOG-9)

Rate limiting slows a script; it does not stop a patient one, because the window resets. Lockout counts
*failures* instead, so an attacker who guesses slowly still runs into a wall.

`LoginAttempts` holds one row per normalised e-mail (trimmed, lower-case) with a consecutive-failure count and,
once the count reaches `Auth:Lockout:MaxFailures` (5), a `LockedUntil` five minutes out. While an address is
locked, `POST api/auth/login` answers `429` with `Retry-After` **before** the account is looked up. A successful
sign-in deletes the row; rows untouched for 24 hours are deleted during the next failure rather than by a job.

Three properties matter more than the numbers:

- **No enumeration.** The table has no foreign key to `Users` and no `Users` read happens before the lock check,
  so an address with no account locks and answers exactly like a real one — same status, same body, same
  `Retry-After`. A test compares the two byte for byte.
- **The right password does not open a locked address.** Otherwise the lock would be a hint that a guess was
  correct.
- **The clock is injected** (`TimeProvider`), so the window is tested by moving a fake clock rather than sleeping,
  and the code under test is the code production runs.

**Accepted risk:** an attacker can lock any address they know by failing five times — a denial of service against
one account for five minutes at a time. That is the usual trade for lockout (the alternative, counting per
address *and* IP, weakens it against a distributed attacker), and five minutes is short enough that a real user
sees a wait rather than a lockout. The account is never modified, so no data is lost.

**The two defences interact.** The credential limiter ships at 5 requests per minute per IP, and it answers before
the lockout ever sees the request — so a single client, from one address, within one minute, cannot reach five
failures: it is throttled at the fifth request. The lockout is therefore reachable in exactly the cases that matter
(a slow attack spread across minutes, a rotating set of addresses, a botnet) and, in practice, five deliberately
wrong passwords from one place in quick succession show the *limiter's* `429` first. Both answers carry
`Retry-After`; only the lockout's survives a new address, because it is keyed by e-mail and not by client. Verified
live with the limiter raised: five `401`s, then `429` with `Retry-After: 300`. Tighten
`Auth:Lockout:MaxFailures`, loosen the limiter, or accept the ordering — but know which of the two a support
report is describing.

## Photos (DOG-15)

An upload is treated as hostile until proven otherwise.

- **What it is:** decided by magic bytes — `FF D8 FF` for JPEG, the 8-byte PNG signature, `RIFF….WEBP` only so
  the refusal can name WebP. The `Content-Type` and file name the browser sends are ignored; a test uploads PNG
  bytes named `holiday.jpg` with `Content-Type: image/jpeg` and asserts the stored type is `image/png`.
- **How big:** 2 MB, checked against the declared length *and* against what is actually read (the reader stops
  once it passes the limit, so an oversized upload cannot be used to fill memory). Ten photos per account, then
  `409`.
- **What is stripped:** EXIF and XMP (`APP1`) and IPTC (`APP13`) from JPEGs; `eXIf`, `tEXt`, `zTXt` and `iTXt`
  from PNGs. The parser is ours (`Photos/ImageSanitizer.cs`) — no image library — and it copies every other byte
  through untouched, so there is no re-encode and no quality loss. A file whose structure does not parse is
  refused rather than stored unstripped. The test uploads a real JPEG carrying a GPS EXIF block and asserts the
  stored bytes are identical to the same picture without it.
- **How it is served:** `GET api/photos/{id}` is anonymous, because a browser loading `<img>` sends no bearer
  token and these are public profile photos. The response carries the stored content type,
  `X-Content-Type-Options: nosniff` (so a browser cannot reinterpret the bytes), `Cross-Origin-Resource-Policy: cross-origin`
  (because `doggodex-web.onrender.com` and `doggodex-api.onrender.com` are cross-site under the `onrender.com`
  public suffix), a strong `ETag` with `304` support, and `Cache-Control: public, max-age=86400`. Ids are random GUIDs; there is no listing endpoint, so a
  photo cannot be found without its URL, and the URL is printed on a public profile by design.
- **Who may change one:** only the account that uploaded it, only onto its own profile, its own dogs, or its own
  business page — role and ownership are both checked, and another account's photo is `403` however it is
  attached. Replacing or removing a photo deletes the old row, so a deleted photo is a `404`, not an orphan.
- **Where it lives:** PostgreSQL (`Photos` table, `bytea`), because Render's free web services have an ephemeral
  filesystem. See `docs/DEPLOYMENT.md` for the size budget.

**Accepted risk:** WebP is refused. Removing its EXIF/XMP chunks means rewriting the RIFF length and the VP8X
flags, and with no decoder in the project there is no way to prove the rewritten file still renders; refusing is
the only honest option, and the message says so. Also: `OwnersController` and `DogsController` still accept any
`ProfilePhotoUrl`, so the guarantee above holds for businesses only until those two are given the same check
(`docs/OPEN-ISSUES.md` #1).

## Forwarded headers and the proxy

Both apps clear `KnownNetworks` and `KnownProxies`. That is normally a hard "no": it means any peer may claim
an `X-Forwarded-For`, so a client can choose its own partition key and its own scheme.

It is acceptable here only because of the deployment shape: Render terminates TLS and proxies every request,
the container binds a single HTTP port and is not exposed except through the proxy, and Render's proxy
addresses are neither fixed nor published, so an allow-list cannot be written in advance. Clearing the lists
is what makes `X-Forwarded-Proto: https` believed — without it the https redirect loops and the auth cookie's
`Secure` flag makes the browser drop the cookie.

**Accepted risk:** if these containers are ever exposed directly (a `docker run -p 5080:8080` on a public
host, a different platform, a load balancer without its own forwarded-header handling), the trust assumption
is wrong. The fix at that point is to set `KnownProxies`/`KnownNetworks` to the real proxy addresses in that
environment and stop clearing them.

## HSTS and HTTPS redirection

Both are inside `if (!app.Environment.IsDevelopment())`, and both sit after `UseForwardedHeaders`, so a request
Render already terminated as TLS is not redirected again — that ordering is what prevents the loop, not the
environment check.

Development gets neither: a developer runs `http://localhost:5020`, has no https port listening, and HSTS
would pin the scheme in their browser for the whole host afterwards. A test asserts the absence in
Development (`Development_SendsNoHstsAndDoesNotRedirectToHttps`).

Because the containers bind only an HTTP port, `UseHttpsRedirection` finds no HTTPS port to redirect to and
logs a warning instead of redirecting — which is the correct behaviour behind a proxy, and is why the proxy

## Security headers

| Header | API | Web | Why |
| --- | --- | --- | --- |
| `X-Content-Type-Options` | `nosniff` | `nosniff` | Stops a browser second-guessing `application/json` or a text asset into something executable. |
| `Referrer-Policy` | `no-referrer` | `strict-origin-when-cross-origin` | The API has no outbound links; the web app shares profile links, so a cross-origin navigation may reveal the origin but never the path or query. |
| `X-Frame-Options` | `DENY` | `DENY` | Nothing here is designed to be embedded. |
| `Permissions-Policy` | camera, microphone, geolocation, payment, usb, sensors off | same | The app uses none of them; saying so is cheaper than noticing later. |
| `Cross-Origin-Resource-Policy` | `same-site` (`cross-origin` on `GET api/photos/{id}`) | — | Blocks third-party embedding of API endpoints while allowing public profile photos to render on `doggodex-web.onrender.com` across the `onrender.com` public suffix. |
| `Content-Security-Policy-Report-Only` | — | see below | Never enforced. |
| `Content-Security-Policy` | — | none of ours | .NET 10's Blazor adds its own narrow `frame-ancestors 'self'` for enhanced navigation. It carries none of our directives, and a test asserts the enforcing header never does. |

## The report-only CSP, and what it caught

```
default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'
https://fonts.googleapis.com; font-src 'self' https://fonts.gstatic.com data:;
img-src 'self' data: {api origin}; connect-src 'self' ws: wss: {api origin};
form-action 'self'; frame-ancestors 'none'; base-uri 'self'; object-src 'none'
```

`{api origin}` is resolved at startup from the same `ApiBaseUrl` the typed clients use
(`Api/ApiConfiguration.cs`), so a deployment cannot end up with a policy that allows the wrong API.
`connect-src` carries `ws:`/`wss:` because the Blazor circuit is a websocket; `style-src` allows inline
because the review metric bars set an inline width; `script-src` allows inline because the framework's import
map and bootstrapping do. `'unsafe-eval'` is *not* granted — the circuit does not need it, and granting it
would make the policy decorative.

**It must stay report-only.** A blocked framework script does not degrade the page, it removes the app, and
Blazor's requirements change between releases.

Violations observed in headless Chrome (Development, mock API, one visit per page):

| Page | Violations | Directive |
| --- | --- | --- |
| `/` | 0 | — |
| `/search` | 14 (7 distinct URLs, counted twice by the browser) | `img-src` |
| `/p/camila-reyes-vvk7c` | 1 | `img-src` |
| `/login`, `/register`, `/not-found`, `/establishments/{id}` | 0 | — |

Every violation is the same thing: mock profiles carry `https://images.unsplash.com/...` photo URLs. Nothing
in the app's own scripts, styles, fonts, websockets or forms violates the policy, which is the interesting
result — a policy of this shape is close to enforceable.

**Accepted risk / open question:** every web editor now uploads a photo (`POST api/photos`, then the attach
endpoint) instead of taking a typed URL, so a photo that arrives through this app is always this API's own
`/api/photos/{guid}` and renders under `img-src`. The API itself still accepts an arbitrary `ProfilePhotoUrl` on
`PUT api/owners/me` and `PUT api/dogs/{id}` (OPEN-ISSUES #1) and the seeder still ships `images.unsplash.com`
URLs, so the counts above are unchanged: all of them are seed data, none of them come from the new file input.
Visiting `/profile` and `/p/{slug}` with a photo uploaded through the UI logs **0** violations: the stored URL is
the API origin `img-src` already allows. The catch is that a stored photo URL is absolute, built by the API from
`Photos__PublicBaseUrl` or, when that is unset, from the request — a wrong base URL stores a URL that is both
broken and outside `img-src`; see `docs/DEPLOYMENT.md`.

## Users, roles and tokens

- `Policies.OwnerOnly`, `Policies.BusinessOnly` and `Policies.AnyUser` are unchanged, and every `/me` route
  keeps its policy. `RolePolicyTests` pins the refusals (403 for the wrong role, 401 without a token) and
  `OwnershipTests` pins the cross-account ones — a second owner cannot edit or delete someone else's dog, an
  owner only ever updates its own profile, a second business can only reach its own establishment, and only a
  review's author can change it.
- Tokens are HS256, 15 minutes, signed with `Jwt:Key` (at least 32 bytes, validated at startup by
  `ValidateOnStart`, so a short key stops the app before it serves a request). Only HS256 is accepted.
- The web app keeps the JWT inside an HttpOnly, `SameSite=Strict`, `Secure`-outside-Development cookie
  (`Auth/AuthCookie.cs`). Nothing writes the token to `localStorage`, a URL, or a page.
- `POST api/auth/login` returns one message and one status for "no such email" and "wrong password", so the
  endpoint cannot be used to enumerate accounts.

**Now revocable:** a session is an access token (15 minutes) plus a single-use refresh token (7 days), and
signing out revokes that refresh token at the API rather than only dropping the cookie. See "Refresh tokens and
revocation (DOG-9)" below for the design and for what is still accepted.

## Refresh tokens and revocation (DOG-9)

A JWT cannot be withdrawn, so the only way to shorten the damage a stolen token does is to make it short and give
the client a second, revocable credential to renew it with.

- **Access token:** 15 minutes (`Jwt:ExpiryMinutes`). Small enough that a leaked one is a nuisance rather than a
  session, long enough that the web app is not renewing on every click.
- **Refresh token:** an opaque **256-bit** value from `RandomNumberGenerator`, base64url, 7 days
  (`Jwt:RefreshDays`). It carries no claims, so there is nothing in it to read or to forge — the API only ever
  looks up its hash. **Only the SHA-256 digest is stored** (`RefreshTokens.TokenHash`, 32 bytes, unique index), so
  a database dump, a backup or a log that should not carry it cannot be replayed as a session. No salt or keyed
  hash is used: the input space is 2^256, so there is nothing to brute-force.
- **Rotation on every use:** `POST api/auth/refresh` revokes the presented row and issues a new one, linked
  through `ReplacedById`. A refreshed access token is the same kind of token as a signed-in one (same issuer,
  audience, algorithm and lifetime), so nothing downstream has to special-case it.
- **One winner under concurrency:** the revocation is a single conditional
  `UPDATE … SET RevokedAt = … WHERE Id = … AND RevokedAt IS NULL` inside a transaction. Two simultaneous refreshes
  of one token cannot both succeed — PostgreSQL locks the row, the second statement re-evaluates its predicate
  after the first commits, matches nothing, and that caller is refused. No duplicate token, no exception, no lost
  update. A test fires six at once and asserts exactly one `200` and one live successor.
- **Indistinguishable refusals:** unknown, expired, revoked and already-rotated tokens all answer `401` with the
  same `ProblemDetails` — byte for byte, which a test compares. A caller learns that the session is over, not why.
- **Sign-out:** `POST api/auth/logout` revokes the token and answers `204` even when the token was already revoked
  or never existed. It is not an oracle, and a retried sign-out is harmless. The web app calls it best effort and
  always clears the cookie locally, so a browser can sign out while the API is unreachable.
- **Cleanup:** expired rows are deleted during the next sign-in or rotation rather than by a job — the same trade
  as the lockout rows.
- **Rate limiting:** `RateLimiting:Refresh` (30/minute per address), deliberately looser than the credential
  endpoints. There is nothing to guess here, and one campus address with several browsers renewing a session is
  ordinary traffic; five would sign people out. The credential budget stays at 5.

**The web half.** `Auth/TokenRefreshMiddleware` runs after authentication and before anything renders. When the
ticket's access token is expired, or within 60 seconds of it, it exchanges the refresh token, re-issues the cookie
with the new claims, and lets the request continue with the new identity — so the page the visitor asked for is
served by a request that already holds a working token. It never runs for `/login`, `/register`, `/logout` or a
static asset, and it is entirely server-side: no JavaScript is involved, so the pages stay static and work with
scripting off. `Auth/RefreshCoordinator` makes sure one session renews **once**: concurrent requests share a
single call (and its result, for 30 seconds), because rotation would otherwise make every loser's token invalid
and sign a working session out mid-page. When renewal fails the cookie is cleared and the browser goes to
`/login?returnUrl=…&reason=expired` — the same place and the same words an API `401` produces. The cookie's
lifetime now follows the refresh token, not the access token: a session ends when it can no longer be renewed.

**Accepted risks, and why they were taken:**

- **A replayed refresh token does not kill the family.** Refusing the reuse is enough for the common case: whoever
  rotates second is refused, so a thief and the real user cannot both keep a session — one of the two ends up
  signed out. Revoking every descendant as well would let anyone holding a superseded copy end the real user's
  session at will, which is a denial of service that is easy to trigger and hard to recover from. Closing it
  properly needs reuse detection with a grace window and a "you were signed out because the session was reused"
  message — a feature, not a hardening tweak.
- **The 30-second reuse window is a window of trust.** A request that left the browser before the new cookie
  landed is still carrying the old token; it is answered with the *same* new pair rather than refused. Both
  responses belong to one browser, so the same cookie value arrives twice. Outside that window the old token is
  spent, and a stale cookie is signed out with the usual message.
- **Nothing is revoked on a password change**, because there is no password-change endpoint. If one is added it
  must revoke that user's refresh tokens.
- **A stolen refresh token is a session** for up to seven days, minus whatever the owner notices. There is no
  device list, no "sign out everywhere" and no notification; the mitigations are rotation (whoever uses a stolen
  token first consumes it) and the fact that only a hash is ever at rest.
- **Sessions still die on a deploy:** the Data Protection keys are per-instance on the free tier, so the cookie
  cannot be decrypted after a restart even though the refresh rows survive. See "Data Protection keys" below.

## Anonymous `GET api/dogs`, and `ShareableID`

`GET api/dogs`, `GET api/dogs/{id}`, `GET api/owners/{id}` and `GET api/establishments/{id}` are
`[AllowAnonymous]`, and the dog list includes each dog's `ShareableID` — the legacy identifier that
`GET api/profiles/{slug}` still resolves. So anyone can enumerate dogs and their legacy ids without signing in.

This is **not changed here**: it is an open decision for Jared, because the same anonymity is what lets a
public profile page and a printed establishment link work without a sign-in. Recorded in
`docs/OPEN-ISSUES.md` with the options (drop `ShareableID` from the list DTO, make the list require a token, or
accept it as it is).

## Data Protection keys on the free tier

Outside Development the app has no key ring of its own: the default is
`$HOME/.aspnet/DataProtection-Keys` inside the container, which is **not** on a persistent disk on Render's
free plan. Every deploy, and any restart that lands on a fresh instance, generates new keys.

Consequences, all benign but worth knowing:

- Every signed-in user is signed out by a deploy, because the cookie can no longer be decrypted.
- An antiforgery token issued before a deploy is rejected, so a form left open across a deploy fails with a
  400 instead of submitting.

Closing it means a persistent disk (paid) or a key ring in the database (a new table and a migration, which
this sprint's rules exclude). Recorded in `docs/OPEN-ISSUES.md`.

## Dependency audit

`dotnet list package --vulnerable --include-transitive` is a **warn-only** CI step (`continue-on-error: true`
— the only place in this repository where that is allowed). An advisory published overnight must not turn an
unrelated pull request red; the finding belongs in a review comment, not in a blocked merge.

Current result: no vulnerable packages in `DoggoDex.Api`, `DoggoDex.Shared`, `DoggoDex.Web`,
`DoggoDex.Tests` or `DoggoDex.Web.Tests`.

## Things deliberately left alone

- Swagger is Development-only, so it is not served in Production.
- `GET /health` is `MapHealthChecks` with no detail: it answers `Healthy`/`Unhealthy` and nothing about the
  connection string, the database name or the build.
- CORS is not configured, because no browser talks to the API directly — the web app calls it server-side.
  Adding a permissive policy "for later" would be the risk, not the missing one.
- The Development-only gates (`Api:AccessToken`, `Seed:Enabled`) are unchanged: `Api:AccessToken` still throws
  outside Development, and seeding still never creates an Admin account or a known password outside
  Development.

## Re-running the checks

```bash
dotnet build DoggoDex.slnx -c Release
dotnet list DoggoDex.slnx package --vulnerable --include-transitive

docker build -f Dockerfile.api -t doggodex-api:check .
docker build -f Dockerfile.web -t doggodex-web:check .
docker run --rm --entrypoint id doggodex-api:check     # uid=10001(doggodex) — not 0
docker run --rm --entrypoint id doggodex-web:check

# The integration tests need a database, exactly as in CI:
docker run -d --name pg -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=doggodex -p 55500:5432 postgres:16
ConnectionStrings__DefaultConnection='Host=localhost;Port=55500;Database=doggodex;Username=postgres;Password=postgres' \
  dotnet test -c Release
```

To watch the CSP the way this document did, run the web app (Development, mocks on), open the pages in Chrome
with DevTools open, and read the `Content Security Policy` warnings in the console.

An enforced `img-src` would still have to allow *any* https origin: `PUT api/owners/me` and `PUT api/dogs/{id}`
store whatever `ProfilePhotoUrl` they are given (`Owner.ProfilePhotoUrl`, `Dog.ProfilePhotoUrl`), and the seeder
writes third-party URLs into every table. Uploading from the web no longer produces such a URL but does not stop
one, so enforcing the policy is a backend decision recorded in `docs/OPEN-ISSUES.md` (#1). Nothing in the web
app's own scripts, styles, fonts, websockets or forms violates the policy; the only directive ever reported is
`img-src`, and only for seed data.
