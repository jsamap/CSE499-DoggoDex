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
