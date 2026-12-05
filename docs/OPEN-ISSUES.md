# Open issues

Problems found while finishing Sprint 4 that are **not** fixed on this branch, written down so they are not
lost. Most need a decision that is not a frontend one: an API change, a schema change (a migration), a paid
plan, or a product call.

Small things that were cheap to fix are fixed, not listed. The QA and security documents say what was closed:

- `docs/SECURITY.md` — what the security pass changed, and what it accepted.
- `docs/QA-platform.md` — startup, seeding, images (T6).
- `docs/QA-accessibility.md` — the four widths, focus, contrast (T4).
- `docs/QA-frontend.md` — the journey-by-journey walkthrough (T5).

## Closed on this branch (the Sprint 4 finish)

| Done | What changed | Where |
| --- | --- | --- |
| **Review sorting (DOG-22)** | `?sort=newest\|highest\|lowest` on a profile's reviews, a labelled GET form, stable paging, total ordering with tie-breakers. | `src/DoggoDex.Web/Reviews/ReviewSorting.cs`, `Components/Reviews/ReviewSection.razor` |
| **Photo upload, API side (DOG-15)** | `POST api/photos` (JPEG/PNG by magic bytes, 2 MB, 10 per account), metadata stripping, anonymous `GET api/photos/{id}` with ETag, ownership-checked attach/remove for owner, dog and business. | `src/DoggoDex.Api/Photos/*`, `Controllers/PhotosController.cs` |
| **Photo upload, web side (T4)** | The free-text "Photo URL" field is gone from the owner, dog and business editors. Each save form is `multipart/form-data` and carries the file; the returned id is attached to the profile the form just saved. Removing a photo is its own small form, so it never resubmits the details. Refused or oversized photos keep the details saved, say why inline, and upload nothing. `img-src` in the report-only CSP already allowed the API origin plus `data:`. | `src/DoggoDex.Web/Api/{IPhotoApi,HttpPhotoApi,MockPhotoApi}.cs`, `src/DoggoDex.Web/Photos/*`, `Components/Shared/{PhotoField,PhotoRemoveForm}.razor`, the three editors, `Security/SecurityHeaders.cs` |
| **Business photo URLs limited to ours** | `POST/PUT api/establishments` accept only blank or this API's `/api/photos/{guid}`. An update may also re-send the value the row already holds, so a profile written before the rule stays editable (the editor posts back the profile it loaded, and it has no URL field to clear). | `Controllers/EstablishmentsController.cs` |
| **Account lockout (DOG-9)** | Five consecutive failures lock an address for five minutes with `429` + `Retry-After`, identically for addresses that have no account. | `src/DoggoDex.Api/Auth/LoginAttemptTracker.cs`, `Controllers/AuthController.cs` |
| **Refresh tokens and revocation (DOG-9, was #15)** | 15-minute access tokens, a 7-day single-use refresh token stored only as a SHA-256 hash, `POST api/auth/refresh` with rotation, `POST api/auth/logout` that revokes, and a web middleware that renews a session before the page renders — once per session, even under concurrent requests. | `src/DoggoDex.Api/Auth/RefreshToken*.cs`, `Controllers/AuthController.cs`, `src/DoggoDex.Web/Auth/TokenRefreshMiddleware.cs`, `Auth/RefreshCoordinator.cs` |
| **CI test artifact** | Both test projects now contribute their own `.trx`, so the artifact is the whole suite rather than the last project's results. | `.github/workflows/ci.yml` |

## Still open from the Sprint 4 finish

| # | Issue | Why it is not done | What closing it needs |
| --- | --- | --- | --- |
| 14 | ~~**No photo UI (T4).**~~ Closed on this branch — see "Closed on this branch" above. | — | — |
| 15 | ~~**No refresh tokens or revocation (T6).**~~ Closed on this branch — see "Closed on this branch" above. | — | — |
| 16 | **Wireframes are as-built, not Sprint 1.** `docs/wireframes/` shows the screens that exist; the Sprint 1 wireframes were never produced, and the README there says so. | They did not exist to publish. Backdating a design record would be worse than admitting the gap. | Nothing technical — a design-history decision for the team. |

## Needs Jared (API / schema / product)

| # | Issue | Why it is not fixed here | What closing it needs |
| --- | --- | --- | --- |
| 1 | **Owner and dog photo URLs are still arbitrary origins.** `Establishment.ProfilePhotoUrl` now accepts only blank or this API's `/api/photos/{guid}`, but `Owner.ProfilePhotoUrl` and `Dog.ProfilePhotoUrl` are still written by `OwnersController`/`DogsController` from whatever string arrives, so the web app cannot write an `img-src` that fits every profile — the report-only CSP still logs this on `/search` for seeded `images.unsplash.com` rows. | The rule belongs in Jared's controllers, and the sprint's rules exclude editing them. The web editors now upload instead of typing a URL (see "Closed on this branch"), so nothing *new* escapes — but a direct API call can still store any origin. | The same `PhotoUrl.IsOurs` check `EstablishmentsController` uses, added to the owner and dog create/update actions. |
| 2 | **`GET api/dogs` is anonymous and exposes `ShareableID`.** Anyone can enumerate dogs and their legacy ids without a token. | Deliberate: the same anonymity makes public profile and establishment links work without sign-in. Changing it is a contract change for the public pages. | A decision — drop `ShareableID` from `DogResponse`, or require a token on the list, or accept it. Recorded in `docs/SECURITY.md`. |
| 3 | **Data Protection keys do not survive a deploy on the free tier.** Every deploy signs everybody out and invalidates open antiforgery tokens. | The key ring needs a persistent disk (paid) or a new table plus an EF migration, which this sprint excludes. | `PersistKeysToDbContext` (new entity + migration) or a paid disk. |
| 4 | **~~No refresh tokens or revocation.~~ Closed by DOG-9.** A stolen JWT was valid for its full 60 minutes and a sign-out only dropped the cookie. Access tokens are now 15 minutes, a single-use refresh token renews them, and `POST api/auth/logout` revokes it. What remains is #15's accepted risk list in `docs/SECURITY.md`: a replay does not revoke the whole family, and a password change is not a revocation point (there is no password-change endpoint). | Done on this branch. | A password-change endpoint, if one is ever added, must revoke that user's refresh tokens. |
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
