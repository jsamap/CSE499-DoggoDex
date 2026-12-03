# Open issues

Problems found while finishing Sprint 4 that are **not** fixed on this branch, written down so they are not
lost. Most need a decision that is not a frontend one: an API change, a schema change (a migration), a paid
plan, or a product call.

Small things that were cheap to fix are fixed, not listed. The QA and security documents say what was closed:

- `docs/SECURITY.md` — what the security pass changed, and what it accepted.
- `docs/QA-platform.md` — startup, seeding, images (T6).
- `docs/QA-accessibility.md` — the four widths, focus, contrast (T4).
- `docs/QA-frontend.md` — the journey-by-journey walkthrough (T5).

## Needs Jared (API / schema / product)

| # | Issue | Why it is not fixed here | What closing it needs |
| --- | --- | --- | --- |
| 1 | **Profile photo URLs are arbitrary origins.** `Dog.DogPhotoUrl` and `Establishment.ProfilePhotoUrl` are free-text URLs, so the web app cannot write a `img-src` that fits every profile — the report-only CSP already logs this on `/search`. | Restricting the host is a validation rule the API should own; the web app has no way to know which hosts are allowed. | Either a host allow-list validated in `DogsController`/`EstablishmentsController`, or object storage with a single origin, then CSP enforcement becomes possible. |
| 2 | **`GET api/dogs` is anonymous and exposes `ShareableID`.** Anyone can enumerate dogs and their legacy ids without a token. | Deliberate: the same anonymity makes public profile and establishment links work without sign-in. Changing it is a contract change for the public pages. | A decision — drop `ShareableID` from `DogResponse`, or require a token on the list, or accept it. Recorded in `docs/SECURITY.md`. |
| 3 | **Data Protection keys do not survive a deploy on the free tier.** Every deploy signs everybody out and invalidates open antiforgery tokens. | The key ring needs a persistent disk (paid) or a new table plus an EF migration, which this sprint excludes. | `PersistKeysToDbContext` (new entity + migration) or a paid disk. |
| 4 | **No token revocation or refresh.** A stolen JWT is valid for its full 60 minutes and a sign-out only drops the cookie. | A token store or a refresh endpoint is a backend feature. | `ITokenService` plus a revocation list, and a refresh endpoint the web app's cookie can use. |
| 5 | **Rate limiting is per IP only.** A distributed attacker is not slowed, and one campus NAT shares a budget. | A WAF or CAPTCHA is an external service and a product decision. | Put the API behind a WAF, or add a CAPTCHA to the credential endpoints. |
| 6 | **An establishment cannot be deleted** and is not in search (see `docs/KNOWN-GAPS.md`). | Both need endpoints and (for search) ranking rules the API owns. | `DELETE api/establishments/me`, and `SearchService` covering establishments. |
| 7 | **A review cannot be edited or deleted from the UI**, though `PUT api/reviews/{id}` and `DELETE api/reviews/{id}` both exist. An author who tries to review twice is told "you have already submitted a review for this dog" and has no way to reach the first one. | A review editor is a feature, not a fix, and it was not on the Sprint 4 list. | A `ReviewEditor` in the shape of `ReviewForm`, using `IReviewApi` extended with update/delete, and a "your review" affordance on `ReviewCard`. |
| 8 | **An owner profile cannot be deleted from the UI**, though `DELETE api/owners/me` exists. | Needs a confirmation flow and a decision about the dogs that hang off it (the API's delete cascades or refuses — see `OwnersController`). | A remove section on `/profile` in the shape of `DogEditor`'s, once the backend decision is made. |
| 9 | **`/p/{slug}` needs a sign-in**, so a "share your dog's profile" link only works for people who already have an account. `GET api/profiles/{slug}` is `[AnyUser]`, so the restriction is the web app's, and deliberate for now. | Changing it exposes profiles to anonymous visitors, which is a product decision with privacy consequences (a dog's page names its owner). | Decide, then either relax `[AnyUser]` on the profiles endpoint or accept that profiles are members-only and say so wherever a link is offered. |
| 10 | **Seeded photos are remote `images.unsplash.com` URLs**, so a page waits on a third-party origin and a slow image shows as an empty box while it loads. | The URLs are the seeder's data, which this sprint's rules exclude. | Serve images from object storage (or downscale and cache them) once upload exists. |
| 11 | **Nothing in the UI links to a business's own public page** except the share field on `/profile`. | A new nav entry is a placement decision, and a business account has exactly one page to link to. | A "View public page" link next to the share field, or in the business section's heading. |
| 12 | **The API logs `Cannot load library libgssapi_krb5.so.2` on every boot** in the container. Npgsql probes for GSSAPI; the aspnet image has no Kerberos library. Password auth works regardless. | Installing `libgssapi-krb5-2` grows the runtime image for a feature nothing uses. | Either install the package or set `Npgsql`'s integrated-security off explicitly in the connection string, whichever the team prefers. |

## Recorded, deliberately not fixed before the deploy

| # | Issue | Why it is not fixed here | What closing it needs |
| --- | --- | --- | --- |
| 13 | **`HEAD` on a web page answers `405`.** `GET /` is `200`, `HEAD /` is `405 Method Not Allowed`: Blazor's component endpoints are mapped for `GET` only, so a monitor that probes with `HEAD` is told the app is not there. | Nothing in the current deployment depends on it — Render's health check uses `GET`, and the web service has no `healthCheckPath` — and the fix changes the request pipeline in the last commit before a deploy. Recorded in `docs/QA-platform.md`, finding 5. | A small middleware before routing that rewrites `HEAD` to `GET`; Kestrel then drops the body itself. |
