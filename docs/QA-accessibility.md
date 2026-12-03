# QA — accessibility and responsive layout

T4 of the Sprint 4 finish. What was measured, on what, what was fixed, and what is still open.

## How it was checked

Headless Chrome (the same `google-chrome` binary the frontend walkthrough uses) against the **real stack** —
`DoggoDex.Api` on :5020 with the demo seed, `DoggoDex.Web` on :5080 with `Api:UseMocks=false` — signed in as
`jared@doggodex.com` so the pages behind a sign-in could be audited too.

Every page was measured at **320, 375, 768 and 1024 px** wide:

| Check | How |
| --- | --- |
| Horizontal scrolling | `documentElement.scrollWidth - innerWidth`, plus a list of any element past the right edge |
| Tap targets | every visible `a`, `button`, `summary`, `input`, `select`, `textarea`; `<label>` measured in place of its radio, because that is what a finger hits |
| Headings | one `h1` per page, and no skipped levels in document order |
| Landmarks | `header`/`nav`/`main`/`footer` counts, and whether a skip link exists and where it points |
| Labelled inputs | every input has a `<label for>`, an enclosing label, `aria-label` or `title` |
| Errors | `aria-invalid` and `aria-describedby` present and pointing at a rendered message |
| Live regions | `[aria-live]`, `role="status"`, `role="alert"` |
| Focus | a real <kbd>Tab</kbd> sequence, reading the computed outline of `document.activeElement` |
| Contrast | foreground colour against the nearest opaque ancestor background, at 4.5:1 for normal text and 3:1 for large, computed rather than eyeballed |
| Reduced motion | a `@media (prefers-reduced-motion: reduce)` rule exists in the loaded stylesheet |

axe-core was **not** used: it needs a project or global dependency, which this sprint's rules exclude. The
measurements above are the checklist done by script instead. No screen reader was involved — see "Not verified".

## What was found, and what happened

| # | Finding | Severity | Status |
| --- | --- | --- | --- |
| 1 | **No skip link**, and `<main>` had no id to point at. A keyboard user tabbed through the brand and every nav link before reaching content. | Serious | Fixed: `MainLayout.razor` puts "Skip to main content" first, `sr-only` until focused, and `<main id="main-content" tabindex="-1">` as its target |
| 2 | **No visible focus ring** on nav links, buttons or the disclosure. `Styles/app.css` had `h1:focus { outline: none }` and nothing else. | Serious | Fixed: one `:focus-visible` rule for everything (3px brand outline, 2px offset), plus a white ring on the dark brand buttons where the brand outline would sit on a similar colour |
| 3 | **No `aria-live` anywhere.** "Searching…", "Loading reviews…", "Loading profile…" and "Loading…" appeared silently. | Moderate | Fixed: `role="status"` on all four loading messages |
| 4 | **Form errors were not linked to their inputs.** A screen reader read the field and never mentioned the message under it. | Serious | Fixed on every form (sign-in, register, dog editor, owner profile, business profile, review form): `aria-invalid="true"` and `aria-describedby` pointing at `id="…-error"`, and the messages carry `role="alert"`. RatingInput takes the API's message as `ErrorMessage` and puts both attributes on its fieldset, because a radio group has no single input |
| 5 | **`prefers-reduced-motion` was ignored.** | Moderate | Fixed: one media query in `Styles/app.css` neutralises transitions, animation and smooth scrolling |
| 6 | **Template leftovers**: `/counter`, `/weather`, an unused `wwwroot/app.css` (the Bootstrap template's stylesheet) and the whole `wwwroot/lib/bootstrap` tree — nothing referenced any of them. | Cosmetic / hygiene | Fixed: deleted. `tailwind.css` was regenerated afterwards, which is why it shrinks |
| 7 | Nav links measured 40×44 px at 320/375 | Not a defect | The mobile panel is a closed `<details>`, and Chrome's `content-visibility` made the closed panel report as 72 px wide. Opened, the panel is full width and every row is full-width. The audit now uses `checkVisibility()` and measures the panel open |
| 8 | A radio input measured 16×16 px | Not a defect | The target is its `<label>` (`min-h-11 min-w-11`); the audit measures the label |
| 9 | The skip link itself measures 32×24 px | Not a defect | It is `sr-only` (a 1px clip) until focused, at which point it is a normal 158×44 link |
| 10 | `noFocusRing` reported five elements per page in the first run | Not a defect | Programmatic `el.focus()` does not match `:focus-visible`; a real <kbd>Tab</kbd> press shows `solid 3px rgb(37, 75, 64)` on the skip link, the brand link and the menu summary. The check was changed to press Tab |
| 11 | The home page still said "Hello, world! Welcome to your new app." | Serious (content) | Fixed in the frontend bug bash (T5); the audit is what surfaced it |
| 12 | A profile photo rendered as a broken image in one screenshot | Not a defect | The seeded photos are `images.unsplash.com` URLs; the image does load (3276 px wide in the same browser), it just had not finished when the screenshot was taken |

## After the fixes

Every page, every width:

| Page | Overflow | h1 | Skip link | Small controls | Contrast failures | Reduced motion |
| --- | --- | --- | --- | --- | --- | --- |
| `/` | none | 1 | yes | none | 0 | honoured |
| `/search` | none | 1 | yes | none | 0 | honoured |
| `/p/{slug}` (owner and dog) | none | 1 | yes | none | 0 | honoured |
| `/profile` | none | 1 | yes | none | 0 | honoured |
| `/establishments/{id}` | none | 1 | yes | none | 0 | honoured |
| `/login`, `/register` | none | 1 | yes | none | 0 | honoured |
| `/not-found`, unknown `/p/{slug}` | none | 1 | yes | none | 0 | honoured |

No skipped heading levels anywhere, no unlabelled inputs anywhere, and `aria-describedby` present exactly where
a hint or an error exists.


## States each data view can be in

A data view is only usable if "nothing here yet", "nothing matched", "sign in first" and "the service is down"
read differently. Each page was driven into the state:

| View | Nothing yet | Nothing matched | Sign in to continue | Service unavailable |
| --- | --- | --- | --- | --- |
| `/search` | "No profiles to show yet." (browse) | "No profiles match “q”." | Redirected to `/login?returnUrl=%2Fsearch&reason=required` | "We couldn't run that search." + "The search service is unreachable right now." + Try again |
| `/p/{slug}` | "No reviews yet." in the review section | n/a | Redirected to sign-in | "We couldn't load this profile." + Try again |
| Reviews on a profile | "No reviews yet." + the form | "There are no reviews on this page." (a page past the end) | "Sign in to write a review" with a link, instead of a form that would 401 | "We couldn't load the reviews." + Try again; a timeout says "took too long to answer" |
| `/profile` | "create your profile" form, and "no dogs yet" | n/a | Redirected to sign-in | "We couldn't load your profile." + Try again |
| `/establishments/{id}` | as stored; a missing id is the 404 page | n/a | Not needed — the page is public | "We couldn't load this business." + Try again |
| `/not-found`, unknown `/p/{slug}` | the shared "nothing here" block, with a search link | n/a | n/a | n/a |

Each unavailable state offers a retry link that reloads the same URL, and none of them fabricate rows.

## Not verified

- **No screen reader was run** (VoiceOver/NVDA are not available here). The markup is correct by inspection and
  by the checks above, but "reads well with NVDA" is an assertion nobody has made.
- **Contrast is computed, not designed.** The script walks the DOM for text colours and their background; it
  cannot judge whether a colour pair is *pleasant*, only whether the ratio passes.
- **Touch was not tested on a device.** 44px targets are measured in CSS pixels in a desktop Chrome viewport.
- **320px is measured, not photographed on a phone.** The narrowest real device selling today is wider, so 320
  is the pessimistic case rather than a typical one.
- **Zoom and text spacing (WCAG 1.4.4 / 1.4.12) were not tested**: 200% zoom and the text-spacing bookmarklet
  are worth a manual pass before anyone claims conformance.
- Only Chrome. Safari and Firefox can differ on `:focus-visible` and `<details>`.

## Notes for whoever regenerates the stylesheet

`wwwroot/tailwind.css` is tracked and now generated without `--minify`
(`npx tailwindcss -i ./Styles/app.css -o ./wwwroot/tailwind.css`), so a stylesheet change is reviewable as a
diff. The Dockerfile still runs `npm run build:css`, which minifies, so the image ships the small file either
way — and can never ship a stale one.
