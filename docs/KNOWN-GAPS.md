# Known gaps

Things the app deliberately does **not** do yet, written down so nobody has to rediscover them by clicking
around, and so a reviewer can tell a missing feature from a bug. Each entry says what is missing, why it is
missing now, and what closing it would touch.

This list was started with E1c (the establishment profile editor and its public page). It is not a roadmap;
it is the edge of what has been built.

## Establishments

E1c gave a business account an editor on `/profile` (`POST api/establishments`, then
`PUT api/establishments/me`) and a public page at `/establishments/{id}`. Everything else about establishments
is still where the API left it.

| Gap | What it means today | Why it is not in E1c | Closing it would touch |
| --- | --- | --- | --- |
| **Not in search** | `SearchService` builds results from `Owners` and `Dogs` only, so a business profile is findable only by its own link. `/search` cannot return it. | E1c was scoped to the profile page and editor; search is its own endpoint with its own tests and ranking rules. | `SearchService`, `SearchController`/`SearchResponse`, `MockProfileApi` (so mock mode agrees), and the `/search` filter UI. |
| **No slug** | The public page is keyed by the row's GUID: `/establishments/1f0c…`. Owners and dogs have `/p/{slug}`, which is what makes those links readable and stable. | `Establishment` has no `Slug`/`ShareableId` column, and adding one is a schema change plus a migration — an API change, which E1c explicitly excluded. | `Establishment` entity + migration, `SlugGenerator`, `EstablishmentResponse`, the web route, and a `LegacyRoutes`-style redirect for old GUID links. |
| **Reviews cannot be about a business** | `Review` carries `OwnerId`/`DogId` only, so no review can target an establishment and none is shown on its page. A business reviews others; nobody reviews a business. | The review contract (`DoggoDex.Shared.Reviews`) and `ReviewsController` belong to DOG-21/22, and changing the target set changes the metrics a review is scored on. | `Review` entity + migration, review DTOs (a target type or an `EstablishmentId`), `ReviewsController`, `ReviewSection` on the new page. |
| **Nothing links to the page** | The only route to a business page is the address in the editor's "Share this page" field. A review written by a business does not link to it, and no profile page mentions it. | Linking implies a lookup the API does not offer (reviewer → establishment) — see the two rows above. | `ReviewCard`/`ReviewSummary` (would need the reviewer's establishment id on the review DTO), plus whatever surfaces the business. |
| **Two fields short of useful** | `Establishment` stores a name, a pet policy, a perks description and a photo URL. There is no address, no opening hours, no phone number, and no aggregate rating or review count. | Adding fields is an API and schema change; E1c could only render what `EstablishmentResponse` already carries. | `Establishment` entity + migration, `EstablishmentUpsertRequest`/`Response`, the editor, the public page. |
| **No way to remove one** | `EstablishmentsController` has create, read (mine and by id) and update. There is no delete, so a business profile cannot be taken down from the app. | E1b's dog page deletes because `DELETE api/dogs/{id}` exists; deleting an establishment has no endpoint to call. | `EstablishmentsController` (a `DELETE api/establishments/me`), then a remove section on `/profile` in the shape of `DogEditor`'s. |
| **The create/edit split is a page rule, not an API rule** | `POST api/establishments` answers `409` when the account already has one, and `PUT …/me` answers `404` when it does not. The page avoids both by reading `GET …/me` first. | That is the API's contract and it is the right one; it is listed here because a direct API caller has to know it. | Nothing — documented, not fixed. |

## Photos

DOG-15 added the storage side of profile photos: `POST api/photos` accepts a JPEG or a PNG, strips its metadata
and stores it in PostgreSQL; `GET api/photos/{id}` serves it; `PUT`/`DELETE api/photos/attach/{owner|dog/{id}|establishment}`
put one on a profile and take it off again. What is **not** built is the half a person uses.

| Gap | What it means today | Why it is not here | Closing it would touch |
| --- | --- | --- | --- |
| **No upload control on any page** | The owner editor, the dog editor and the business editor still show a free-text "Photo URL" field. A photo can be uploaded and attached with `curl`, never from the browser. | The web half (a `PhotoField`, a web endpoint for the multipart post, and the editors rebuilt around it) was not finished; see `docs/OPEN-ISSUES.md` #14. | `IPhotoApi` + `HttpPhotoApi` + `MockPhotoApi`, a `PhotoField` component, a `/photos` post endpoint with antiforgery, `MyProfile.razor`, `DogEditor.razor`. |
| **WebP is refused** | `POST api/photos` answers `415` for a WebP and says why. | WebP's EXIF/XMP live in RIFF chunks: removing them means rewriting the container length and the VP8X flags, and this project has no decoder to prove the rewritten file still renders. Storing it unstripped is the one thing the design forbids. | An image library (explicitly out of scope) or a carefully tested RIFF rewriter plus a fixture that a browser is known to render. |
| **Photos are never garbage-collected on their own** | An orphaned photo — uploaded, never attached — stays until the account attaches or deletes it; the ten-photo cap then applies to it. | Each account is capped at ten photos of 2 MB, so the worst case is bounded and small; a sweeper job for that is not worth the moving part. | A background sweep of unattached photos older than a day, if a bigger cap ever lands. |
| **The dog and owner endpoints still take any URL** | `PUT api/owners/me` and `PUT api/dogs/{id}` accept an arbitrary `ProfilePhotoUrl`; only the establishment endpoints validate it. | Those two controllers are Jared's, and the sprint's rules exclude editing them. | The `PhotoUrl.IsOurs` check, added to both. |
| **One photo per profile** | No gallery: the column holds one URL. | The schema and the DTOs carry a single `ProfilePhotoUrl`; a gallery is a schema change and a new UI. | A `Photo` → profile relationship (or an ordering column), a new endpoint set, and a gallery component. |

## Not gaps (decided, on purpose)


- **The business page needs no sign-in.** `GET api/establishments/{id}` is `[AllowAnonymous]`, like
  `GET api/dogs/{id}` and unlike `GET api/profiles/{slug}` (search and profiles need a token). That is
  deliberate: a business prints this link on a menu or a poster, and a visitor following it should not be sent
  to a sign-in page.
- **Only the owning business account sees "Edit".** The public page compares the profile's `userId` with the
  signed-in cookie's `sub` claim. Owners, Community accounts and other businesses get the read-only view, and
  the editor itself is unreachable for them anyway — `Policies.BusinessOnly` is `role == Establishment` on every
  `/me` route.
- **The share field is a read-only input, not a copy button.** The site renders statically, so there is no
  circuit to run a click handler and no clipboard call to make. The whole address is selectable in one tap.
