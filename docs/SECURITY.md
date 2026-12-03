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
| `Cross-Origin-Resource-Policy` | `same-site` | — | The API serves no resource a third-party page should embed. |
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

**Accepted risk / open question:** in the real app a photo URL is whatever the user typed

## Users, roles and tokens

- `Policies.OwnerOnly`, `Policies.BusinessOnly` and `Policies.AnyUser` are unchanged, and every `/me` route
  keeps its policy. `RolePolicyTests` pins the refusals (403 for the wrong role, 401 without a token) and
  `OwnershipTests` pins the cross-account ones — a second owner cannot edit or delete someone else's dog, an
  owner only ever updates its own profile, a second business can only reach its own establishment, and only a
  review's author can change it.
- Tokens are HS256, 60 minutes, signed with `Jwt:Key` (at least 32 bytes, validated at startup by
  `ValidateOnStart`, so a short key stops the app before it serves a request). Only HS256 is accepted.
- The web app keeps the JWT inside an HttpOnly, `SameSite=Strict`, `Secure`-outside-Development cookie
  (`Auth/AuthCookie.cs`). Nothing writes the token to `localStorage`, a URL, or a page.
- `POST api/auth/login` returns one message and one status for "no such email" and "wrong password", so the
  endpoint cannot be used to enumerate accounts.

**Accepted risk:** there is no refresh token, no revocation list and no server-side logout. A stolen token is
valid until it expires. Closing it means a token store, or short tokens plus a refresh endpoint — a backend
feature, not a hardening tweak.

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

(`Dog.DogPhotoUrl`, `Establishment.ProfilePhotoUrl`), so an enforced `img-src` would have to allow *any* https
origin, or the API would have to store an allow-listed host. That is a product and backend decision, recorded
in `docs/OPEN-ISSUES.md`, not something this pass can decide.

must set `X-Forwarded-Proto`.
