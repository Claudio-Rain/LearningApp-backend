# Moving LearningApp off Firebase: what's done, what's left

Status as of 2026-11-22. The goal: one ASP.NET + Postgres server on alwaysdata
(`https://learningapp.alwaysdata.net`) serving both the web app and its API,
with Firebase (Hosting and Firestore) retired. Each phase leaves the app
working; Firestore stays untouched as the fallback until Phase C.

## Done

- **Backend matches the frontend data model** (`ios-develop`): nested
  collections (`parentId`, `order`), item `position`, every call the
  frontend's `src/database/remote/` makes, including batch positions.
- **Saves behave like Firestore's `setDoc`**, including two requests creating
  the same new id at once (retried as an update instead of a 500).
- **Hardened for the internet**: `X-Api-Key` on every `/api` request (closed if
  no key is configured), per-IP rate limiting, 4 MB request cap, HTTPS forced,
  `/health` public.
- **Deployed** on the alwaysdata free plan (.NET 10, Postgres 18). Secrets live
  only on the server (`appsettings.Production.json`, `~/.pgpass`).
  `./deploy.sh` builds and uploads; `./configure-server.sh` writes the secrets.
- **Data copied**: all 8,714 Firestore documents imported with their ids and
  verified field by field (`tools/import-firestore.mjs`).
- **Backups**: daily at 13:00 via launchd into `~/Backups/LearningApp/server`
  (gzipped plain SQL, newest 30, restore tested). One-off Firestore JSON export
  in `Learning-App/backups/firestore-2026-11-22/`.
- **Monolith groundwork**: the API serves the web app from `wwwroot` (hashed
  files cached a year, `index.html` revalidated, no SPA fallback since the app
  uses hash routing). `deploy.sh` builds the frontend into the upload.

## Phase A: serve the web app from alwaysdata (data still in Firestore)

No frontend code changes; the app is only built and served from a new place.

1. Run `./deploy.sh`, then restart the site in Web > Sites. (A deploy was
   interrupted on 2026-11-22; the old version keeps running until the restart,
   and a full deploy makes the files consistent.)
2. Open `https://learningapp.alwaysdata.net` and check it loads and syncs.
3. Things to expect on the new address, since browsers keep data per site:
   - The local cache (IndexedDB) starts empty, so the first load pulls
     everything from Firestore (~8,700 reads, part of the free daily quota).
   - The Claude API key has to be entered again.
   - If the Firebase web API key is restricted by HTTP referrer in Google
     Cloud, add the new domain or Firestore calls will fail.
4. Keep Firebase Hosting running until the new address has been used for a
   while; then disable it.

## Phase B: the app uses the API instead of Firestore

No runtime switch: git is the rollback (`git revert` + `./deploy.sh`), and
Firestore keeps its data untouched as the fallback.

1. Replace `src/database/remote/` with HTTP calls to the API, keeping the same
   exports so `operations/` and `sync/` don't change. Same origin for the web
   app (no CORS); the Chrome extension uses the absolute URL (its origin is
   already allowed).
2. API key: entered once in the app's settings and stored locally, like the
   Claude key. Never put it in the built bundle; the bundle is public.
3. Test on this Mac against the local backend (Docker Postgres already holds a
   copy of the data).
4. Re-run `tools/import-firestore.mjs` right before deploying, to bring over
   everything written to Firestore since the first import.
5. Deploy. Watch it for a few days.

## Phase C: cleanup

- Remove the Firebase SDK and `remote/firebase.ts` from the frontend.
- Lock Firestore (deny-all rules) instead of deleting it; keep the JSON export.
- Turn off Firebase Hosting.
- Copy `~/Backups` somewhere off this Mac (cloud drive or external disk).

## Later, independent of the above

- **Work instance, local only**: the same backend run on this Mac via Docker,
  bound to localhost, for company data. It must have no path to any remote:
  separate deployment, no sync code, no AI assistant (the assistant and Claude
  Code both send content to Anthropic; check company policy first).
- **Manual or per-collection sync**: if ever wanted, needs tombstones
  (recorded deletions) so a delete made offline isn't undone by the next pull.
- **Fill the empty .NET collections** (~65 collections, ~1,000 cards, ~17 per
  collection like the filled ones): written through the API following the
  in-app assistant's card rules (`collectionAssistant/prompt.ts`), validated
  against the app's Tiptap schema before saving. Start with one pilot
  collection (e.g. "Custom Exceptions") for review.
- **Server-side statistics**: move the heavy Study Progress aggregates to SQL
  endpoints; keep the study loop itself local so it works offline.
