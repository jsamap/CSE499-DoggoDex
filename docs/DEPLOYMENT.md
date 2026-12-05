# Deployment (Staging on Render)

## How it works
- Every PR runs CI (`.github/workflows/ci.yml`): build, test, and Docker image build.
- Merging to `main` auto-deploys to Render using `render.yaml`.

## One-time setup (Zed)
1. In GitHub: Settings > Branches > add a rule for `main`:
   - Require a pull request before merging (1 approval)
   - Require status checks: "Build & Test" and "Docker images build"
2. In Render: New > Blueprint > connect the repo > it reads `render.yaml`.
3. **Nothing to type.** Earlier versions of this file asked you to leave `ApiBaseUrl` and `Cors__AllowedOrigin`
   blank and fill them in after the first deploy. That order could not work: outside Development a missing
   `ApiBaseUrl` is a startup failure (`Api/ApiConfiguration.cs`), so the web service dies before it binds a
   port. The blueprint now carries `ApiBaseUrl = https://doggodex-api.onrender.com`, which is the address
   `render.yaml` asks for, and `Cors__AllowedOrigin` is gone — nothing reads it, because the web service calls
   the API server-side and no browser request is cross-origin.
4. If Render appended a suffix to a service name (it does when the name is already taken, e.g.
   `doggodex-api-4f2a`), the URLs above are wrong. Copy the API's real URL from its Render page and set
   `ApiBaseUrl` on `doggodex-web`; nothing else needs changing.
5. Check `<api-url>/health` returns `Healthy` and `<web-url>/` renders, then run the post-deploy checks below.

## Which branch deploys
`render.yaml` sets `branch: main` and `autoDeploy: true` for both services, so a merge to `main` deploys. To
deploy a branch that has not been merged, change **Settings > Build & Deploy > Branch** for both services in
the dashboard — they must point at the same branch, or the web service will talk to an older API.

## Environment variables

Everything the code actually reads. The blueprint sets all of them except the last two.

| Variable | Service | Required | What it decides |
| --- | --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | both | blueprint: `Staging` | Anything except `Development` gets HSTS, the https redirect, no Swagger, no mocks, `Secure` cookies, and no seeding. |
| `ConnectionStrings__DefaultConnection` | API | injected from `doggodex-db` | A `postgres://` URL is converted for Npgsql by `Infrastructure/DatabaseUrl.cs`; a normal key/value connection string is passed through unchanged. |
| `Jwt__Key` | API | generated | Signs every token. Must be ≥32 characters or the API refuses to start — before it touches the database. Regenerating it signs everyone out. |
| `Jwt__Issuer` / `Jwt__Audience` | API | blueprint (also in `appsettings.json`) | Must match between the API that issues and the API that validates; both services talk to one API, so leave them. |
| `Jwt__ExpiryMinutes` / `Jwt__RefreshDays` | API | optional (15 / 7) | How long an access token lives, and how long a refresh token — and therefore a session — lives. See `docs/SECURITY.md` (DOG-9). |
| `ApiBaseUrl` | web | **yes** | Where the web service sends every API call. Missing outside Development = startup failure. |
| `RateLimiting__Auth__PermitLimit` / `__WindowSeconds` | API | optional (5 / 60) | Login and register budget, per client IP. |
| `RateLimiting__Global__PermitLimit` / `__WindowSeconds` | API | optional (120 / 60) | Everything else, per client IP. |
| `Seed__Enabled` | API | **must stay unset** | The only way to seed outside Development. See below. |
| `Api__UseMocks` | web | never set | Development-only mock data source. |
| `Api__AccessToken` | web | never set | Development-only stand-in for sign-in. The app **refuses to start** outside Development if it is set. |
| `Photos__PublicBaseUrl` | API | optional | The origin photo URLs are built from. Leave it unset and the URL comes from the request's forwarded scheme and host, which is right on Render; set it only if the API is reached by a different public name than it sees. |
| `Auth__Lockout__MaxFailures` / `__Minutes` | API | optional (5 / 5) | Failed sign-ins before an e-mail address is locked, and for how long. |

**No new variables are required for the Sprint 4 finish.** The two features it added keep their defaults:
photos are served from the database, and the lockout uses 5 failures / 5 minutes.

**No new variables are required for DOG-9 either.** `Jwt__ExpiryMinutes` (15) and `Jwt__RefreshDays` (7) are in
`appsettings.json` and only need setting to change them; `RateLimiting__Refresh__PermitLimit` (30/minute) likewise.
The `RefreshTokens` table is created by the migration below, so a deploy needs nothing added to the dashboard.

## Migrations and the new tables

Both apps apply migrations at startup (`db.Database.MigrateAsync()` in `Api/Program.cs`, inside the scope that also
runs the seeder), so a deploy creates its own schema — there is no manual step:

- `AddProfilePhotos` creates `Photos`: the uploaded bytes (`bytea`), the detected content type, the size, the
  uploader and a timestamp, plus an index on the uploader for the per-account cap.
- `AddLoginAttempts` creates `LoginAttempts`: normalised e-mail (primary key), consecutive failures, when the lock
  ends, and when the row was last touched.
- `AddRefreshTokens` (DOG-9) creates `RefreshTokens`: the owning user, a 32-byte SHA-256 hash of the token (never
  the token itself), when it was issued, when it expires, when it was revoked and which row replaced it. Foreign key
  to `Users` with a cascade, so deleting an account deletes its sessions; three indexes (unique on the hash, on
  `ExpiresAt` for the sweep, on `UserId`).

None of the three alter or drop an existing table. `dotnet ef migrations has-pending-model-changes` is clean on
this branch, so the snapshot and the model agree.

**Photo storage budget.** Photos live in PostgreSQL because the free web service has no persistent disk: 2 MB
maximum per photo, 10 photos per account, so at most 20 MB per account. The free database is 1 GB, which is
room for roughly 50 accounts at the cap — far more than a course demo needs, and the cap means one account cannot
consume it alone. If the app ever grows past that, move to object storage: only `IPhotoStorage` changes.

## Post-deploy checks

Run these against the deployed URLs; every `#` comment is the answer to expect.

```bash
API=https://doggodex-api.onrender.com
WEB=https://doggodex-web.onrender.com

curl -s -o /dev/null -w 'health %{http_code}\n' "$API/health"                 # 200
curl -s "$API/health"; echo                                                     # Healthy
curl -s -o /dev/null -w 'swagger %{http_code}\n' "$API/swagger/index.html"      # 404
curl -s -o /dev/null -w 'login %{http_code}\n' -X POST "$API/api/auth/login" \
     -H 'Content-Type: application/json' \
     -d '{"email":"nobody@example.com","password":"wrong-password"}'            # 401
# GET, not HEAD: the pages are not mapped for HEAD (docs/OPEN-ISSUES.md #13).
curl -s -D - -o /dev/null "$WEB/" | grep -i -e '^HTTP' -e strict-transport -e content-security-policy-  # 200 + HSTS + CSP report-only
curl -s -o /dev/null -w 'photo-404 %{http_code}\n' \
     "$API/api/photos/00000000-0000-0000-0000-000000000000"                       # 404, anonymous: the route exists
curl -s -o /dev/null -w 'photo-upload-anon %{http_code}\n' -X POST "$API/api/photos" # 401: uploads need a sign-in
curl -s -o /dev/null -w 'refresh-unknown %{http_code}\n' -X POST "$API/api/auth/refresh" \
     -H 'Content-Type: application/json' -d '{"refreshToken":"not-a-real-token"}'           # 401 (DOG-9)
```

The last line only shows `Strict-Transport-Security` over https, which is the point of running it against
Render rather than a local container: the header is added to a request the app sees as HTTPS.

Then, in a browser: sign up at `/signup`, sign in, create a dog from `/profile/dogs/new`, find it on
`/search`, open its public page, and review it from a second account. On a **fresh deployment there is no
demo data** — the first account you create is the first row in the database (see "Seeding").

Free-tier services sleep: the first request after a pause can take 30–60 seconds and looks like a hang.

## Health check

`render.yaml` points the API's health check at `/health`, which answers `Healthy` and nothing else (no
connection string, no build id, no version).

Render probes that path on the container's own port, so the request arrives as **plain HTTP with no
`X-Forwarded-Proto`**. Two things make that safe, and the second one is worth knowing when reading the logs:

- the shipped container configures **no HTTPS port**, so `UseHttpsRedirection` has nothing to redirect to and
  lets plain-HTTP requests through — measured, not assumed: `/api/dogs` over plain HTTP answers `200` in the
  image;
- `/health` is **exempt** from the redirect regardless (`Program.cs`), so if a deployment ever does configure
  `ASPNETCORE_HTTPS_PORT` or binds HTTPS, the probe still answers `200` instead of a `307` to a port nothing is
  listening on — which Render would read as unhealthy. With a port configured the same image answers `307`
  for every other path, which is the behaviour being protected.

The web service has no health check path: it either binds its port or it does not, and a missing `ApiBaseUrl`
stops it at startup rather than serving a broken page.

## Seeding

The API writes a demo dataset — 5 accounts, 2 owners with 3 dogs, 2 establishments, 7 reviews — from
`src/DoggoDex.Api/Infrastructure/DbSeeder.cs`. Whether it may is decided in one place,
`src/DoggoDex.Api/Infrastructure/SeedPolicy.cs`.

| Environment | Seeds? | Admin account (`admin@doggodex.com`)? | Accounts usable with `Password1!`? |
| --- | --- | --- | --- |
| Development | always | yes | yes |
| Staging / Production, `Seed:Enabled` unset or `false` | **no** | no | no |
| Staging / Production, `Seed:Enabled=true` | yes | **never** | **never** |

- **`Seed:Enabled`** is the only way to seed outside Development, and it is **not** in `render.yaml` or
  `appsettings.json` — leave it unset on Render. A deployment that needs demo rows has the wrong data
  strategy; seed a throwaway environment instead.
- **The published password never leaves Development.** Every seeded account shares `Password1!`, which is a
  constant in the repository, and one of them is an Admin. Outside Development, `Seed:Enabled=true` seeds the
  same rows with a **random password per account that is never logged or returned**, and skips the Admin
  account entirely, so nothing seeded there can be signed into.
- **Idempotent.** Seeding runs after migrations on every startup and returns immediately when `Users` already
  has a row, so restarts and redeploys add nothing.
- **Staging was seeded before this rule existed.** Remove those rows once with
  [`STAGING-CLEANUP.md`](STAGING-CLEANUP.md); nothing re-creates them afterwards.

## Proxy and cookies

Render terminates TLS at its edge and forwards the request with `X-Forwarded-Proto: https`. `Program.cs`
therefore calls `UseForwardedHeaders` **first**, before anything reads the scheme:

- without it the app believes the request arrived over plain HTTP, `UseHttpsRedirection` sends it to https
  again, and the browser loops;
- the sign-in cookie is `Secure` outside Development, and a browser drops a `Secure` cookie handed to it over a
  connection the server called insecure — so sign-in would silently never stick.

Render's proxy addresses are not fixed or published, so `KnownProxies`/`KnownIPNetworks` are cleared. That is
safe here because the service is only reachable through that proxy (no direct exposure), so the immediate peer is
the only hop there is to trust. A deployment that later puts the app on a public port should set the known
networks back.

**Free tier:** Render restarts free services, and the Data Protection keys that encrypt the sign-in cookie live
on the instance's disk. A restart can therefore reset them, which signs everyone out (they simply see
`/login` again — no error). That is acceptable for the course setup; a paid plan with a persistent disk, or an
explicit `DataProtection` key store, would keep sessions across deploys.

## Secrets
- Never commit secrets. They live only in Render environment variables.
- `Jwt__Key` is auto-generated by Render.
- The database connection string is injected by Render from `doggodex-db`.

## Free tier notes
- Free web services sleep when idle, so the first request after a pause is slow.
- Free Render databases expire after a limited time. Check the current limit
  and keep a calendar reminder before the course demo.
