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
