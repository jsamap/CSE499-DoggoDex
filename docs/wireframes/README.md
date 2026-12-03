# Wireframes (as built)

As-built wireframes documented in December 2026 (Sprint 4) from the implemented screens. Sprint 1 wireframes were
not produced.

Each `.svg` in this folder is a low-fidelity drawing of **one screen**: grey boxes and labels, no colours that
carry meaning, no photographs, no external fonts or images. Every file shows the desktop layout (1024px and up) on
the left and the 375px layout on the right, in the same picture, so the responsive behaviour of that screen is
visible at a glance.

They describe what exists, not what was intended. Where a screen does something a wireframe cannot show — a
redirect, a status code, a validation message that only appears after a post — the note under the drawing says so.

## Screens

| File | Route | Who can reach it |
| --- | --- | --- |
| `landing.svg` | `/` | anyone |
| `register.svg` | `/register` | anyone |
| `login.svg` | `/login` | anyone (a signed-in visitor is sent on) |
| `my-profile.svg` | `/profile` | any signed-in account; the sections differ by role |
| `dog-editor.svg` | `/dogs/new`, `/dogs/{id}/edit` | Owner only |
| `search-results.svg` | `/search` | any signed-in account |
| `public-profile.svg` | `/p/{slug}`, `/profiles/{slug}` | any signed-in account |
| `review-form.svg` | `/p/{slug}#write-review` | any signed-in account except the profile's owner |
| `establishment-editor.svg` | `/profile#business-profile` | Establishment only |
| `establishment-public.svg` | `/establishments/{id}` | anyone |
| `not-found.svg` | any unknown route, `/not-found` | anyone |

## Navigation map

```
                     ┌──────────────┐
        anyone ─────▶│  /  landing  │◀───── any signed-in user
                     └──────┬───────┘
              ┌─────────────┴──────────────┐
              ▼                            ▼
        ┌───────────┐                ┌───────────┐
        │ /register │                │  /login   │
        └─────┬─────┘                └─────┬─────┘
              └──────────┬─────────────────┘
                         ▼  (cookie set server-side)
                 ┌───────────────┐
                 │   /profile    │  role decides the sections
                 └───┬───┬───┬───┘
       Owner ────────┘   │   └──────────── Establishment
                        │
                        ▼
              ┌──────────────────┐        ┌──────────────────┐
              │ /dogs/new        │        │ /profile#business│
              │ /dogs/{id}/edit  │        │ -profile (editor)│
              └──────────────────┘        └────────┬─────────┘
                                                   ▼
                                          ┌──────────────────────┐
                                          │ /establishments/{id} │  anyone
                                          └──────────────────────┘

  any signed-in user ──▶ /search ──▶ /p/{slug} ──▶ #write-review
                                        │
                                        ├─ ?page=N        (paging)
                                        └─ ?sort=newest|highest|lowest
```

Every arrow is a real link or a form target; the site renders statically, so there is no client-side routing to
draw. The three sign-in rules that shape the map:

- `/search`, `/p/{slug}`, `/profile` and the editors need a signed-in user. So does `/` when it offers links,
  though the page itself renders for anyone.
- `/login?returnUrl=…` is where an API `401` lands, and `returnUrl` is only ever a local path.
- `/establishments/{id}` is the one public profile page; a business puts that link on a menu or a poster.
