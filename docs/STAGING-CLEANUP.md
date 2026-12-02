# Removing the seeded accounts from staging

Staging was seeded by `DbSeeder` on every startup before the `SeedPolicy` gate existed, so the staging
database holds the demo accounts — including `admin@doggodex.com` with the password `Password1!`, which is
printed in the repository. This document is how to find them and how to remove them. **Nothing here is run
automatically, and nothing here runs against staging by itself.**

After the merge of `zed/gate-seeding`, seeding is off outside Development, so once these rows are gone they
stay gone (a redeploy will not re-create them).

## 1. Connect to the staging database

Render dashboard → `doggodex-db` → **Connect** → copy the **External Connection String** (or the `psql`
command it shows), then:

```bash
psql "postgres://…render.com/doggodex"   # paste the External Connection String
```

Table names are quoted PascalCase (`"Users"`, `"Owners"`, `"Dogs"`, `"Establishments"`, `"Reviews"`); the
quotes are required.

## 2. Check which seeded accounts exist

These are the six emails `DbSeeder` writes. This lists them with their profiles and how much content hangs
off them:

```sql
SELECT u."Email",
       u."Role",
       u."CreatedAt",
       (o."Id" IS NOT NULL) AS has_owner_profile,
       (e."Id" IS NOT NULL) AS has_establishment_profile,
       (SELECT count(*) FROM "Dogs" d WHERE d."OwnerId" = o."Id") AS dogs,
       (SELECT count(*) FROM "Reviews" r WHERE r."ReviewerId" = u."Id") AS reviews_authored
FROM "Users" u
LEFT JOIN "Owners" o ON o."UserId" = u."Id"
LEFT JOIN "Establishments" e ON e."UserId" = u."Id"
WHERE u."Email" IN (
    'admin@doggodex.com',
    'jared@doggodex.com',
    'camila.r@doggodex.com',
    'hello@barkinglot.com',
    'concierge@pawsinn.com',
    'neighbor.alex@community.com'
)
ORDER BY u."Email";
```

Audit everything else in the database the same way — accounts created by teammates while testing are not
seeded and are **not** removed by the SQL below:

```sql
SELECT "Email", "Role", "CreatedAt" FROM "Users" ORDER BY "CreatedAt";

SELECT (SELECT count(*) FROM "Users")          AS users,
       (SELECT count(*) FROM "Owners")         AS owners,
       (SELECT count(*) FROM "Dogs")           AS dogs,
       (SELECT count(*) FROM "Establishments") AS establishments,
       (SELECT count(*) FROM "Reviews")        AS reviews;
```

## 3. Delete them

The plan, in order (foreign keys decide the order, not preference):

1. Reviews **written by** a seeded account, or **attached to** a seeded owner or dog. The second half is not
   optional: `Reviews.ReviewerId` is `ON DELETE RESTRICT`, and a review by a real tester that targets a seeded
   dog would block the delete. Those rows point at demo profiles that are going away, so they go too.
2. Dogs of the seeded owners.
3. Owner and Establishment profiles of the seeded accounts.
4. The accounts themselves.

`SeedPassword` hashes are not queryable, so the script matches on the six known emails. Run the whole block;
it is one transaction, and the `SELECT` at the end reports what is left.

```sql
BEGIN;

CREATE TEMP TABLE seed_users ON COMMIT DROP AS
SELECT "Id" FROM "Users"
WHERE "Email" IN (
    'admin@doggodex.com',
    'jared@doggodex.com',
    'camila.r@doggodex.com',
    'hello@barkinglot.com',
    'concierge@pawsinn.com',
    'neighbor.alex@community.com'
);

-- 1. reviews written by a seeded account, or attached to a seeded owner / dog
DELETE FROM "Reviews"
WHERE "ReviewerId" IN (SELECT "Id" FROM seed_users)
   OR "OwnerId" IN (SELECT "Id" FROM "Owners" WHERE "UserId" IN (SELECT "Id" FROM seed_users))
   OR "DogId" IN (
        SELECT d."Id" FROM "Dogs" d
        JOIN "Owners" o ON o."Id" = d."OwnerId"
        WHERE o."UserId" IN (SELECT "Id" FROM seed_users));

-- 2. dogs of the seeded owners
DELETE FROM "Dogs"
WHERE "OwnerId" IN (SELECT "Id" FROM "Owners" WHERE "UserId" IN (SELECT "Id" FROM seed_users));

-- 3. their profiles
DELETE FROM "Owners"         WHERE "UserId" IN (SELECT "Id" FROM seed_users);
DELETE FROM "Establishments" WHERE "UserId" IN (SELECT "Id" FROM seed_users);

-- 4. the accounts
DELETE FROM "Users" WHERE "Id" IN (SELECT "Id" FROM seed_users);

-- what is left
SELECT (SELECT count(*) FROM "Users")          AS users,
       (SELECT count(*) FROM "Owners")         AS owners,
       (SELECT count(*) FROM "Dogs")           AS dogs,
       (SELECT count(*) FROM "Establishments") AS establishments,
       (SELECT count(*) FROM "Reviews")        AS reviews,
       (SELECT count(*) FROM "Users" WHERE "Email" = 'admin@doggodex.com') AS admin_accounts;

COMMIT;
```

`admin_accounts` must be `0`, and section 2's first query must return no rows. If anything is unexpected,
`ROLLBACK;` instead of `COMMIT;` — nothing is locked in until the commit.

## 4. Afterwards

- Redeploy / restart `doggodex-api` and confirm the startup log says
  `Seeding disabled in Staging. Set Seed:Enabled=true to seed demo data.`
- Sign-in with any of the six addresses must now fail with the API's normal `401` ("invalid credentials"),
  not with a token.
- Do **not** set `Seed:Enabled=true` on Render to "get the demo data back". See
  [`DEPLOYMENT.md`](DEPLOYMENT.md#seeding).
