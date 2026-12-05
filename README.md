# CSE499-DoggoDex
Reputation system for dogs and owners based on ratings and reviews.

## What the app does

- **Accounts and roles** — register as an Owner, an Establishment or a Community account; sign in with a cookie
  that holds the API's JWT server-side (never in the page). Five failed sign-ins lock an e-mail address for five
  minutes (`429` + `Retry-After`), identically for addresses that have no account. Sessions renew themselves: the
  access token lives 15 minutes and the web app exchanges a single-use refresh token for a new pair before a page
  renders, so a session lasts while it is used (7 days idle ends it). Signing out revokes that refresh token at
  the API — a stolen token is worth minutes, and a signed-out one is worth nothing. See `docs/SECURITY.md`.
- **Owner profiles and dogs** — one profile per owner at `/p/{slug}`, any number of dogs, each with its own
  page, breed, age and photo.
- **Search** — profiles by name with filters, paged, with the aggregate rating shown on each result.
- **Reviews** — five 1–5 metrics per review, an overall score, written feedback, paging, and sorting by newest,
  highest or lowest rated on a plain GET form (works with scripting off).
- **Business profiles** — a business publishes its pet policy and perks, gets a public page at
  `/establishments/{id}`, and may use only photos this site stored.
- **Photos** — `POST api/photos` accepts a JPEG or PNG up to 2 MB, decides the type from the file's magic
  bytes, strips EXIF/GPS/XMP/text metadata before storing it in PostgreSQL, and serves it anonymously with
  `nosniff`, an `ETag` and a day of caching. Attach and remove are ownership-checked for owners, dogs and
  businesses. Every editor — owner, dog and business — uploads through a file input on its own save form
  (multipart, antiforgery, no scripting needed), shows the stored photo beside the field, and offers removal
  from a separate form so removing a photo never resubmits the details.
- **Operations** — `/health` for Render, rate limiting per IP on every endpoint (stricter on the credential
  ones), forwarded-header handling for the proxy, security headers with a report-only CSP, non-root containers,
  migrations applied at startup, and a full xUnit suite (452 tests) in CI.

## Documentation

| Document | What is in it |
| --- | --- |
| `docs/DEPLOYMENT.md` | Render setup, environment variables, the migrations each deploy applies, post-deploy checks |
| `docs/SECURITY.md` | What the security passes changed, and every risk accepted with its reason |
| `docs/OPEN-ISSUES.md` | What is known-broken or unfinished, with what closing it needs |
| `docs/KNOWN-GAPS.md` | Features that deliberately do not exist yet |
| `docs/QA-*.md` | The accessibility, frontend and platform QA passes |
| `docs/wireframes/` | As-built wireframes of every screen (desktop + 375px), and how the pages connect |

# Favorite Quotes
- “Fix the cause, not the symptom.” -Steve Maguire (Jared)
 my favourite German Quote, "hope for the best,expect the worst".(Ameiz)
