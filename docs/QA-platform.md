# QA — platform

T6 of the Sprint 4 finish. The two container images from this branch, run the way Render runs them
(`ASPNETCORE_ENVIRONMENT=Production` is baked into the image, `$PORT` is the only port), against a **fresh**
`postgres:16` with an **empty** database. Nothing here was run against staging or Render itself — see
"Not verified".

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

## Findings

**1. A missing `Jwt:Key` fails the start, but only after the migrations have run.**

`Program.cs` migrates and seeds inside a scope after `builder.Build()`; the key is validated by
`ValidateOnStart`, which runs when the host starts. So a deployment with a missing key applies its migrations
and *then* dies. That is harmless — the migrations are idempotent and a container that cannot start is a
container Render replaces — but it means the database is touched by a misconfigured boot. Reordering it means
validating the options before the context is used, which is a change to startup order for no user-visible gain;
it is written down here instead of being fixed quietly.

**2. The API logs `Cannot load library libgssapi_krb5.so.2` in the container.**

Npgsql probes for GSSAPI when it negotiates with Postgres; the `aspnet` image does not ship
`libgssapi-krb5-2`, so the probe logs a line and password authentication proceeds normally. Everything works;
it is noise on every boot. Installing the library would add to the runtime image for a feature the app does not
use, so it is recorded in `docs/OPEN-ISSUES.md` rather than installed.

**3. HSTS does not appear for `localhost` or `127.0.0.1`, by design.**

`HstsOptions.ExcludedHosts` defaults to those three names, so a local check that asks for `127.0.0.1` never
sees the header even though the middleware is registered. The check above uses `Host: doggodex.example.test`
for that reason. Anyone verifying HSTS locally should do the same, rather than concluding it is missing.

## Not verified

- **Render itself was not touched.** No deployment, no environment variables, no dashboard. Everything above is
  the same image running locally with the same environment the image bakes in. Render's own proxy behaviour —
  the reason the forwarded-header arrangement exists — is the one thing a local run cannot prove.
- **A real TLS handshake was not tested.** `X-Forwarded-Proto: https` is what Render's edge sends; the TLS
  termination that produces it was simulated, not exercised.
- **Free-tier behaviour (instance sleep, Data Protection key reset) was not reproduced.** It is documented in
  `docs/SECURITY.md` from the platform's documented behaviour, not from an observation.
- **Memory and CPU limits were not tested**: no `--memory` / `--cpus` limits were applied, so a container
  behaving differently under Render's 512 MB ceiling is unmeasured.
