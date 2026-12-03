# QA — platform

T6 of the Sprint 4 finish, in two passes.

**Pass 1** ran the two container images the way Render runs them (`$PORT` is the only port), against a
**fresh** `postgres:16` with an **empty** database, in the environment the image bakes in
(`ASPNETCORE_ENVIRONMENT=Production`).

**Pass 2** re-ran the same images in **`Staging`**, which is what `render.yaml` actually sets, with an empty
database, a Render-shaped `postgres://` connection URL, and the blueprint's environment — plus the checks that
only matter on a brand-new deployment: the health probe, the first account, and every page a signed-out visitor
can reach. It found two things pass 1 could not, because pass 1 never rendered a web page as a signed-out
visitor in a non-Development environment (findings 4 and 5 below).

Nothing here was run against staging or Render itself — see "Not verified".

## How it was run

```bash
docker build -f Dockerfile.api -t doggodex-api:s4 .
docker build -f Dockerfile.web -t doggodex-web:s4 .
docker run -d --name pg -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=doggodex -p 55501:5432 postgres:16
docker run -d --network host -e ConnectionStrings__DefaultConnection='Host=127.0.0.1;Port=55501;Database=doggodex;Username=postgres;Password=postgres' \
       -e Jwt__Key='…' -e PORT=18080 doggodex-api:s4
docker run -d --network host -e ApiBaseUrl=http://127.0.0.1:18080 -e PORT=18081 doggodex-web:s4
```

`--network host` stands in for Render's private network; nothing else about the two images was changed to make
them testable.

## Results

| # | Check | Expected | Actual | Outcome |
| --- | --- | --- | --- | --- |
| 1 | API starts with **no** `Jwt:Key` | Refuses to start, with a message that names the setting | `OptionsValidationException: Jwt:Key must be at least 32 characters.`, exit code non-zero | Pass (finding 1 below) |
| 2 | API starts with a 8-character `Jwt:Key` | Same refusal | Same message | Pass |
| 3 | API starts with a 41-character key | Starts | `Now listening on: http://0.0.0.0:18082` | Pass |
| 4 | Migrations on an **empty** database | Schema created without a manual step | `Applying migration '20261118045206_InitialCreate'`, `…AddProfileSlugs`, `…AddProfileSearchIndexes`, then `pg_trgm` indexes | Pass |
| 5 | Seeding outside Development, default | Off | `Seeding disabled in Production. Set Seed:Enabled=true to seed demo data.`, and `GET /api/dogs` → `[]` | Pass |
| 6 | Seeding outside Development with `Seed:Enabled=true` | Demo rows may appear, but **no Admin account and no published password** | `Seeding ran in Production (Seed:Enabled=True, demo accounts=False)`; 5 users, 3 dogs, **0** `admin@doggodex.com`; signing in as `jared@doggodex.com` with the published `Password1!` → `401` | Pass |
| 7 | `/health` | Says healthy, reveals nothing | `200 Healthy`; no detail, no connection string, no build id | Pass |
| 8 | Swagger in Production | Not served | `/swagger` and `/swagger/v1/swagger.json` → `404` | Pass |
| 9 | An unknown page on the web app | 404 page, no stack trace | `404`, and the word "exception" appears nowhere in the body | Pass |
| 10 | Both images run the app as a non-root user | uid ≠ 0 | `docker exec … id` → `uid=10001(doggodex) gid=10001(doggodex)` for both | Pass |
| 11 | `$PORT` | Honoured, and above 1024 | API on 18080 / 18082, web on 18081, bound by an unprivileged user | Pass |
| 12 | Rate limiting in the container | 5/minute on login from one address, then 429 | attempts 1–4 `401`, attempt 5 onwards `429` with `Retry-After: 60` | Pass |
| 13 | Forwarded headers, and the redirect they prevent | A request Render already terminated as TLS must not be redirected | Plain HTTP → `307` to `https://…:18443/health`; with `X-Forwarded-Proto: https` → `200`, no redirect | Pass |
| 14 | HSTS outside Development | Present on an HTTPS request | `Strict-Transport-Security: max-age=2592000` from both apps, for a non-localhost `Host` | Pass (finding 3) |
| 15 | CI on the pushed commit | Green | Green (Build & Test + both Docker builds) | Pass |

## Pass 2 — how it was run (Staging, as `render.yaml` deploys)

```bash
docker build -f Dockerfile.api -t doggodex-api:deploy .
docker build -f Dockerfile.web -t doggodex-web:deploy .
docker run -d --name deploy-pg -e POSTGRES_PASSWORD=postgres -e POSTGRES_DB=doggodex -p 55503:5432 postgres:16

# The connection string is the shape Render injects: a postgres:// URL, not key=value.
docker run -d --network host -e ASPNETCORE_ENVIRONMENT=Staging \
       -e ConnectionStrings__DefaultConnection='postgres://postgres:postgres@127.0.0.1:55503/doggodex' \
       -e Jwt__Key='deploy-verification-signing-key-0123456789abcdef' -e PORT=18090 doggodex-api:deploy

docker run -d --network host -e ASPNETCORE_ENVIRONMENT=Staging \
       -e ApiBaseUrl=http://127.0.0.1:18090 -e PORT=18091 doggodex-web:deploy
```

No `Cors__AllowedOrigin`: nothing reads it, and the blueprint no longer asks for it.

| # | Check | Expected | Actual | Outcome |
| --- | --- | --- | --- | --- |
| 16 | `postgres://` URL instead of key=value | Converted and used | Migrations applied on the empty database; `DatabaseUrl.ToNpgsql` handled it | Pass |
| 17 | Seeding with the blueprint's environment | Off, and the log says which environment | `Seeding disabled in Staging. Set Seed:Enabled=true to seed demo data.` | Pass |
| 18 | `/health` over plain HTTP, no `X-Forwarded-Proto` (what Render's checker sends) | `200 Healthy`, no redirect | `200 Healthy` | Pass (finding 4) |
| 19 | Every other path with `ASPNETCORE_HTTPS_PORT` set | `307` to https | `/api/dogs` → `307 https://127.0.0.1:18443/api/dogs` | Pass |
| 20 | The same path with **no** HTTPS port configured (the shipped container) | Passes through, because there is nothing to redirect to | `/api/dogs` → `200` | Pass, and it is why the probe is safe either way |
| 21 | Swagger in Staging | Not served | `/swagger/index.html` → `404` | Pass |
| 22 | A missing `Jwt:Key` on an **empty** database | Refuses to start **before** touching the schema | `OptionsValidationException`, and `\dt` still reports no relations | Pass (finding 1, fixed) |
| 23 | The web app with no `ApiBaseUrl` in Staging | Refuses to start, naming the setting | `Missing ApiBaseUrl configuration. Set ApiBaseUrl to the DoggoDex API's base URL.` | Pass |
| 24 | The web app with `Api:AccessToken` in Staging | Refuses to start | `Api:AccessToken is a development-only stand-in … must not be set when the environment is 'Staging'` | Pass |
| 25 | First account on an **empty** database, through the API | Whole flow works with zero seed rows | register owner → owner profile (`slug`, `shareableId`) → dog (`slug`) → `GET api/search?q=Zero` finds it → register business → establishment → a second account reviews the dog → `aggregateRating` 4.6, `reviewCount` 1 → `GET api/profiles/{slug}` | Pass |
| 26 | Sign-in on that deployment | `302`, `DoggoDex.Auth` cookie | `302 /`, `Set-Cookie: DoggoDex.Auth=…; secure; samesite=lax; httponly` | Pass |
| 27 | Signed-in pages render real data from an empty start | `/profile` shows the owner, `/search` the dog | both `200` and both contain the created names | Pass |
| 28 | A signed-out visitor on `/search`, `/p/{slug}`, `/profile` | Redirect to `/login?returnUrl=…` | `302` to `/login?returnUrl=%2Fsearch&reason=required` (and the slug/profile equivalents) | **Fail → fixed** (finding 4) |
| 29 | Security headers on the web app | HSTS with `X-Forwarded-Proto: https`, CSP report-only, `X-Frame-Options: DENY` | all present; `Content-Security-Policy` (enforced) absent | Pass |
| 30 | `HEAD /` on the web app | … | `405 Method Not Allowed`; `GET` is `200` | Recorded (finding 5, not fixed) |
| 31 | The Data Protection key ring | On the container's disk, owned by the app user | `/home/doggodex/.aspnet/DataProtection-Keys/key-….xml`, owned by `doggodex` | Pass |
| 32 | Rate limiting in Staging | Defaults still apply | 6th auth call in a minute → `429` with `Retry-After: 60` and `application/problem+json` | Pass |

## Findings

**1. A missing `Jwt:Key` used to fail the start only *after* the migrations had run — fixed in pass 2.**

`Program.cs` migrated and seeded inside a scope after `builder.Build()`, and the key was validated by
`ValidateOnStart`, which runs when the host starts — after that block. A deployment with a missing key applied
its migrations and *then* died. Harmless (the migrations are idempotent and the container is replaced), but the
database was touched by a boot that could never serve. Pass 2 resolves `IOptions<JwtOptions>.Value` before the
migration scope, so the same validation now runs first: the API exits with
`OptionsValidationException: Jwt:Key must be at least 32 characters.` and the empty database still reports
"Did not find any relations" afterwards. There is no test for the ordering itself — it is a startup sequence,
not a request path — so check 22 is the evidence.

**2. The API logs `Cannot load library libgssapi_krb5.so.2` in the container.**

Npgsql probes for GSSAPI when it negotiates with Postgres; the `aspnet` image does not ship
`libgssapi-krb5-2`, so the probe logs a line and password authentication proceeds normally. Everything works;
it is noise on every boot. Installing the library would add to the runtime image for a feature the app does not
use, so it is recorded in `docs/OPEN-ISSUES.md` rather than installed.

**3. HSTS does not appear for `localhost` or `127.0.0.1`, by design.**

`HstsOptions.ExcludedHosts` defaults to those three names, so a local check that asks for `127.0.0.1` never
sees the header even though the middleware is registered. The check above uses `Host: doggodex.example.test`
for that reason. Anyone verifying HSTS locally should do the same, rather than concluding it is missing.

HSTS is also only added to a request the app sees as **HTTPS** — so a plain-HTTP request to the container gets
no `Strict-Transport-Security` at all, even with a non-localhost `Host`. Behind Render the forwarded
`X-Forwarded-Proto: https` is what makes the header appear, which is why pass 2 checks it with that header
rather than over plain HTTP.

**4. Outside Development, a signed-out visitor got a `500` instead of the sign-in page — fixed in pass 2.**

The most important thing this pass found. `SignInRedirectMiddleware` turns an API `401` (raised deep inside a
page's rendering) into `/login?returnUrl=…`, but `Program.cs` registered it **before** `UseExceptionHandler`.
Middleware registered earlier is the *outer* one, so outside Development the exception handler saw the
`SignInRequiredException` first and answered `500`; the redirect middleware never ran. Development registers no
exception handler, which is why every local run and every existing test — the web test host forces
`Development` — reported the redirect working.

On a deployment that is every page behind sign-in: `/search`, `/p/{slug}`, `/profile` answered `500` to a
visitor without a cookie. Fixed by registering the middleware *after* the exception handler (i.e. inside it),
with `WebApp(environment: "Staging")` now available and
`SignInRedirectTests.OutsideDevelopment_AnApi401_IsStillARedirect_NotA500` asserting the redirect rather than a
`500`. Measured both ways: removing the fix fails that one test with `InternalServerError` while the three
Development tests keep passing.

**5. `HEAD` on a web page answers `405` (`HEAD /`) — recorded, not fixed.**

`GET /` is `200`; `HEAD /` is `405 Method Not Allowed`. Blazor's component endpoints are mapped for `GET` only,
so a probe that uses `HEAD` — some uptime monitors do — is told the app is not there. Render's health check uses
`GET`, and the web service has no `healthCheckPath` anyway, so nothing in this deployment depends on it. Fixing
it means rewriting `HEAD` to `GET` before routing and letting Kestrel drop the body, which is a pipeline change
that does not belong in the last commit before a deploy. Recorded in `docs/OPEN-ISSUES.md`, and the post-deploy
check in `docs/DEPLOYMENT.md` uses `GET` so it does not trip over it.

## Not verified

- **Render itself was not touched.** No deployment, no environment variables, no dashboard. Everything above is
  the same image running locally with the same environment (`Staging` in pass 2), including the `postgres://`
  URL shape and `$PORT`. Render's own proxy behaviour — the reason the forwarded-header arrangement exists — is
  the one thing a local run cannot prove.
- **A real TLS handshake was not tested.** `X-Forwarded-Proto: https` is what Render's edge sends; the TLS
  termination that produces it was simulated, not exercised. The same goes for Render's health probe: its request
  was reproduced (plain HTTP, no forwarded header) but not its timeout, retry policy or what it does with a
  non-`200`.
- **Free-tier behaviour (instance sleep, Data Protection key reset) was not reproduced.** It is documented in
  `docs/DEPLOYMENT.md` from the platform's documented behaviour, not from an observation — the key ring was
  observed on the container's disk, but not observed disappearing on a redeploy.
- **Memory and CPU limits were not tested**: no `--memory` / `--cpus` limits were applied, so a container
  behaving differently under Render's 512 MB ceiling is unmeasured.
- **A browser was not driven through the interactive (SignalR) parts of the UI in pass 2.** Sign-in, the
  signed-in pages and the create-a-dog form were exercised over HTTP (form post, antiforgery token, cookie), and
  the pages were read from the rendered HTML; clicking through `DogEditor` as an interactive circuit was not.
