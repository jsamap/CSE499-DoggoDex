# QA — frontend walkthrough

T5 of the Sprint 4 finish. Every journey, walked in a real browser against the real API, at 375 px (phone) and
1024 px (desktop). One row per check: what was done, what should happen, what did happen, and what was done
about it.

## How it was walked

Headless Chrome driving `DoggoDex.Web` on :5080 with `Api:UseMocks=false`, against `DoggoDex.Api` on :5020 with
the demo seed in a fresh `postgres:16`. Accounts: the seeded `jared@doggodex.com` (Owner, three dogs),
`hello@barkinglot.com` (Establishment), and a Community account registered during the walk. 36 checks, all
passing at the end; the ones that failed on the first run were defects in the walk itself rather than in the
app, and they are recorded below — a checklist that hides its own mistakes is not a checklist.

## Journey by journey

| # | Journey | Expected | Actual | Severity | Outcome |
| --- | --- | --- | --- | --- | --- |
| 1 | Visitor opens `/` | The product explains itself and offers a way in | "Hello, world! Welcome to your new app." — the Blazor template's landing page, still shipped | **High** (content) | **Fixed**: `/` is a real landing page now (hero, three audience cards, search plus sign-up/sign-in or My profile, and an honest note about what needs an account) |
| 2 | Visitor opens `/search` | Sent to sign-in, then returned to search | `302 → /login?returnUrl=%2Fsearch&reason=required`, with the reason explained on the page | — | Pass |
| 3 | Visitor opens a profile `/p/sky-r5jyg` | Sent to sign-in (profiles need an account) | `302 → /login?returnUrl=%2Fp%2Fsky-r5jyg&reason=required` | — | Pass |
| 4 | Visitor opens an unknown slug | Must not reveal whether a profile exists | Sign-in redirect first, so existence is not disclosed; signed in, it is a 404 page | — | Pass |
| 5 | Visitor opens a business page | Opens without an account, shows policy and perks, offers no edit control | `200`, policy and perks rendered, "Own this business?" prompt instead of an editor | — | Pass |
| 6 | Visitor presses Back after two pages | Returns to the previous page | Returned | — | Pass |
| 7 | Community sign-up | Account is created and the visitor is signed in | Signed in, home page, account shown in the nav | — | Pass |
| 8 | Community account opens `/profile` | Told what the account can do; no owner profile form | No owner fields, an explanation of what a Community account can do | — | Pass |
| 9 | Sign-in as Owner | Lands back on the site, nav shows the account | `302 → /`, nav shows the e-mail and Sign out | — | Pass |
| 10 | Owner opens `/profile` | Owner details form, dog list, public address | All three, with a "Dogs 1 / Reviews 2 / Average rating 4.90" summary | — | Pass |
| 11 | Owner adds a dog | Dog is created, appears in the list, gets a public slug | Accepted; `/p/probe-hound-63913-b2ttc` appeared in the list and opened | — | Pass |
| 12 | Owner opens the new dog's page | Profile renders and the review form is offered | `200`, the name, and "Write a review" | — | Pass |
| 13 | Search by name (`Sky`) | Matches on the name | One result | — | Pass |
| 14 | Search by slug (`sky-r5jyg`) | Treated as a slug, not text | "Matched a profile link" | — | Pass |
| 15 | Search by pasted link (`/p/sky-r5jyg`) | Same as the slug | "Matched a profile link" | — | Pass |
| 16 | Search by profile id (a GUID) | Treated as an id | "Matched a profile id" | — | Pass |
| 17 | Search with no matches | Says nothing matched, and what was searched for | "No profiles match “zzzz-no-such-dog”." | — | Pass |
| 18 | Post a review with no scores | Refused, with a message per missing dimension | Five messages: "The field Leash manners must be between 1 and 5." | Low (wording) | **Fixed**: the message used the JSON property name (`LeashManners`); it now uses the label the form showed |
| 19 | Post a valid review | Redirect back to the review list with the review in it | `302 → /p/luna-kt2qn#reviews`, review rendered | — | Pass |
| 20 | Post a second review for the same dog | Explained, not a stack trace and not a silent no-op | "You have already submitted a review for this dog." | — | Pass |
| 21 | Sign out | Signed out, nav offers sign-in again | Nav shows Log in / Sign up | — | Pass |
| 22 | Back after signing out | Does not show a signed-in page | The page reloads signed out | — | Pass |
| 23 | Business account opens `/profile` | Business form plus the shareable address | Form and `…/establishments/6df32eb2-…` in a read-only field | — | Pass |
| 24 | Business opens its own public page | Sees the editor entry point, and what a visitor sees | `200` with the editor link | — | Pass |
| 25 | Desktop pass over `/`, `/search`, `/profile`, `/p/{slug}` | Renders, no horizontal scroll | 200, `overflow=0` at 1024 px | — | Pass |

The remaining checks are the same pages re-measured at 375 px for overflow, tap targets and heading order; they
are recorded in `docs/QA-accessibility.md` rather than duplicated here.


## Defects in the walk itself (first run)

| What happened | Why | What changed |
| --- | --- | --- |
| "an unknown slug is a 404" failed with 200 | The check read the status of the *final* page, which was the sign-in redirect target | The check asserts the redirect for a stranger, and the 404 while signed in |
| "/profile lists the dogs" failed, and `#dog-name` did not exist | There is no dog form on `/profile` — adding one is its own page (`/profile/dogs/new`) reached by "Add a dog" | The walk follows the link the way a person does |
| "the nav offers sign in again" failed | At 375 px the nav is inside a closed `<details>`, so `innerText` does not contain it | The check reads the header's `textContent` |
| "shareable page address" failed | The address is an `<input readonly value=…>`, which `innerText` never contains | The check reads the input's value |
| Back after sign-out landed on `chrome-error://` | Back onto the POST that signed out is a form resubmission, which the browser refuses | The walk uses a GET page for the Back check |

## Fixed in this branch

- The landing page (row 1) — the only defect a visitor would see.
- The review validation wording (row 18).
- Everything in `docs/QA-accessibility.md`, which the same walk surfaced: skip link, focus ring, live regions,
  error wiring, reduced motion, and the deleted template leftovers.

## Not fixed, and why

| Issue | Why it stays open |
| --- | --- |
| **A review cannot be edited or deleted from the UI**, though the API supports `PUT`/`DELETE api/reviews/{id}`. An author is told "you have already submitted a review for this dog" and given no way to reach it. | A review editor is a feature, not a fix, and this sprint's list does not include it. In `docs/OPEN-ISSUES.md` |
| **An owner profile cannot be deleted from the UI**, though `DELETE api/owners/me` exists | Same: it needs a confirmation flow and a decision about what happens to the dogs |
| **A business cannot be deleted**, and is not in search | Already in `docs/KNOWN-GAPS.md` (needs an endpoint and ranking rules) |
| **`/p/{slug}` needs a sign-in**, so a profile link is not shareable with someone outside the app. `GET api/profiles/{slug}` is `[AnyUser]` | A product decision and an API change, not a frontend fix. In `docs/OPEN-ISSUES.md` |
| **Photos are slow** from `images.unsplash.com` in the seeded data; one screenshot caught a dog's photo mid-load as a broken image | The image does load (3276 px wide in the same browser) and the URLs belong to the seeder, which this branch does not touch. In `docs/OPEN-ISSUES.md` |
| **Nothing links to a business's own public page** except the share field on `/profile` | A new nav entry needs a placement decision, and a business has exactly one page to link to. In `docs/OPEN-ISSUES.md` |
