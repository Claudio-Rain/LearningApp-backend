> **📦 ARCHIVED 2026-12-03: out of date, kept for history only. Don't follow it.**
> The Firebase → alwaysdata migration finished on 2026-11-29.

# Moving LearningApp off Firebase: what's done, what's left

**2026-11-29: done.** The app and the extension run on the API and Postgres
on alwaysdata; Firestore is locked as an archive and Firebase Hosting is off.
What's left are a few housekeeping items at the end of Phase C.

Status as of 2026-11-29. The goal: one ASP.NET + Postgres server on alwaysdata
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
- **Phase A (2026-11-29)**: the web app is served from
  `https://learningapp.alwaysdata.net`, still reading and writing Firestore.
  Deployed from Windows (`ios-develop @ 3867237`), restarted, checked in the
  browser: it loads and syncs.
- **Deploys work from Windows and macOS**: `deploy.sh` uploads one tar stream
  over a single SSH connection (no rsync), unpacks it next to the live folder
  and swaps it in. The previous build stays in `~/learningapp-api.old` for a
  quick rollback (`mv` it back, then restart). `.gitattributes` keeps the
  `.sh` scripts LF so they run in Git Bash.

- **Compressed responses (2026-11-29)**: the host serves nothing compressed by
  itself, so the API compresses (Brotli, gzip fallback). First load on a
  simulated slow-4G phone (Lighthouse): 10.4 s to first paint before, 4.1 s
  after (Firebase Hosting: 4.5 s). The server is in Paris (~225 ms from
  Chile) and the free plan answers in ~490 ms; after the first visit the
  hashed files come from the browser cache, so that latency only hits
  `index.html`.

## Working from Windows

- Git Bash runs the `.sh` scripts. The SSH key in `~/.ssh/id_rsa` is
  authorized on alwaysdata (`ssh-copy-id`, done once per machine).
- Node 22 (pinned in the frontend's `.nvmrc`, engine-strict) comes from fnm.
  `deploy.sh` switches to it when fnm is on PATH. The global Node can stay at
  another version.
- .NET 10 SDK installed with winget.
- Daily backups run only on the Mac (launchd), so they happen only while the
  Mac is on. That's one more reason for the off-Mac copy in Phase C.
- Local copy of the data for testing: native PostgreSQL services hold ports
  5432-5434, so Docker Postgres runs on 5440:
  ```bash
  PG_PORT=5440 docker compose up -d
  ConnectionStrings__DefaultConnection="Host=localhost;Port=5440;Database=learningdatabase;Username=admin;Password=secret" \
    dotnet run --project API --launch-profile https      # http://localhost:5000
  API_KEY=local-dev node tools/import-firestore.mjs ../LearningApp-frontend http://localhost:5000
  ```
  Always pass the localhost URL to the import: without it, the import writes
  to production.
- Backups land in `learning-app/backups/` (outside both repos, never
  committed): `server/` from `./backup-server.sh`, `firestore/` as dumps of
  the local copy right after an import.

## Phase A: serve the web app from alwaysdata (data still in Firestore)

Done 2026-11-29 (see above). Left:

- Keep Firebase Hosting running until the new address has been used for a
  while; then disable it.

## Phase B: the app uses the API instead of Firestore ← live since 2026-11-29

The app reads and saves through the API (Postgres on alwaysdata) instead of
Firestore. The sync keeps working as it does today (a full pull); only where
the data comes from changes. "Pull only what changed" is a separate
optimisation for afterwards (`LearningApp-frontend/docs/after-migration-plan.md`).

No runtime switch: git is the rollback (`git revert` + `./deploy.sh`), and
Firestore keeps its data untouched as the fallback.

- [x] **0. Local copy of the data** (2026-11-29): Docker Postgres + local API
  with all 8,984 Firestore documents imported and verified field by field
  (see "Working from Windows").
- [x] **1. HTTP client** (2026-11-29, `src/database/remote/api.ts`): one module in the frontend that calls the API: base
  URL (same origin for the web app, so no CORS; the absolute
  `https://learningapp.alwaysdata.net` for the Chrome extension, whose origin
  is already allowed), the `X-Api-Key` header, JSON in and out, and clear
  errors (401 = wrong or missing key, offline, server errors).
- [x] **2. API key, automatic** (2026-11-29): this phase only mirrors what the
  app does today, so nobody types a key and the UI doesn't change.
  `deploy.sh` reads `Api.Key` from the server's `appsettings.Production.json`
  over SSH (never printed) and builds the app with it
  (`VITE_SERVER_API_KEY`); `api.ts` sends it. It is readable in the public
  bundle: it keeps out bots probing `/api`, which is about what Firestore's
  bundled config gives today, not a person who looks. Real sign-in is its
  own epic (see "Later"). `npm run dev` needs none (the local backend
  allows requests without a key). *Check in step 3, once the app calls the
  client: the built bundle contains the key (today the unused client is
  dropped from the build).* The Chrome extension's own build (`dist/`) needs
  the key too; handle it in step 6.
- [x] **3. Rewrite `src/database/remote/` file by file** (2026-11-29; verified against the local API with `LOCAL_API=http://localhost:5000 npx vitest run tests/database/remote.integration.test.ts`) on top of the client,
  keeping every export's name and behaviour so `operations/` and `sync/`
  don't change: categories, collections, learning items (including title,
  labels and batch positions), card progress, attempt logs (including delete
  by item), excluded items (including the batch save), content-widget
  settings.
- [x] **4. Test locally** (2026-11-29): the app against the local API with
  the real data. Checked by hand: open and pull, study and rate cards (the
  attempts reached Postgres), edit, create with the Claude assistant, delete,
  reorder, labels, Study Progress; exclusions are covered by the integration
  test. The Chrome extension always calls production, so it's checked in
  step 6.
  - Test with the **built** app, not `npm run dev`: the dev server reloads
    the whole page the first time a screen needs new components ("optimized
    dependencies changed. reloading"), which swallows clicks and looks like
    a slow app. Build into a scratch folder (not `dist/`, which the extension
    loads) and serve it; `vite preview` proxies `/api` like the dev server:
    ```bash
    npx vite build --outDir /tmp/preview-build --emptyOutDir
    npx vite preview --port 4173 --outDir /tmp/preview-build   # http://localhost:4173
    ```
    That build answered fast and needed no extra clicks.
- [x] **5. Final import to production, starting from empty tables**
  (2026-11-29 17:20–17:27). The import never deletes, so documents removed
  from Firestore since 2026-11-22 were still on the server (524 excluded
  items vs 502). Backup (`backups/server/learningapp-2026-11-29-1720`),
  `TRUNCATE` of the seven data tables in one transaction (schema and
  migration history untouched), import, verified: missing 0, different 0,
  extra 0 in every table (11 / 259 / 1,724 / 1,044 / 5,444 / 502 + the
  content-widget settings). Backup of the clean state:
  `learningapp-2026-11-29-1727`. **Nothing may be written to Firestore from
  here until step 6 is live**, or it isn't in the copy (re-import if so).
- [x] **6. Deploy** (2026-11-29 17:30, `ios-develop @ 91f538b`): deployed,
  restarted, and checked in production Postgres. A card edit (17:32),
  study from the web app (7 attempts with their progress, 17:33) and study
  from the Chrome extension (17:37) all landed. The built app has the key
  and no Firestore code. The previous build is in `~/learningapp-api.old`.
  - The extension: `./build-extension.sh` builds `dist/` with the key, then
    reload it in chrome://extensions. Done on Windows; **still to do on the
    Mac** (`git pull` both repos, `npm ci` in the frontend, then the script).
  - [ ] Watch it for a few days.
  - From here on, don't use the old Firebase Hosting site or an extension
    that hasn't been rebuilt: Firestore is locked now (Phase C), so it would
    fail to sync. Rebuild it.

## Phase C: cleanup ← Firebase retired 2026-11-29

- [x] **Checked that nothing reached Firestore after the final import**
  (17:20): every collection still had exactly the imported documents.
- [x] **Final JSON export** of Firestore, in its own format:
  `learning-app/backups/firestore/firestore-export-2026-11-29-1759.json.gz`
  (8,985 documents, re-read and verified). The Mac also has the 2026-11-22
  export.
- [x] **Firestore locked** with deny-all rules (`allow read, write: if
  false`): the data stays visible in the Firebase console as an archive,
  and no client can read or write it. Reversible by publishing other rules.
- [x] **Firebase Hosting disabled**: `learningapp-f7d22.web.app` and
  `.firebaseapp.com` answer "Site Not Found". Reversible by a deploy.
- [x] **Firebase removed from the frontend**: the `firebase` and
  `firebase-tools` packages, `remote/firebase.ts`, `firebase.json`,
  `.firebaserc`, `deploy.cmd` and the `firebase:*` scripts.
  `tools/import-firestore.mjs` is kept as a historical record; it no longer
  runs.
- [ ] Delete the `VITE_FIREBASE_*` lines from the frontend's local env file
  on each computer (by hand: the tools here don't touch that file).
- [ ] Mac: `git pull` both repos, `npm ci` in the frontend (drops the
  Firebase packages), `./build-extension.sh`, reload the extension.
- [ ] Copy the backups somewhere off both computers (cloud drive or external
  disk): `~/Backups` on the Mac, `learning-app/backups/` on Windows.
- [ ] Schedule the daily server backup on Windows too (Task Scheduler), so it
  doesn't depend on the Mac being on.

## Later, independent of the above

- **User sign-in**: today anyone who reads the bundle has the API key, and
  before Phase B anyone could already write to Firestore. Proper accounts
  (email/password or Google) with a long-lived cookie: the app is served
  from the API's own origin, so the browser sends it on every call; the
  extension can send it too. ASP.NET Identity tables and an
  `AccountController` already exist, and
  `LearningApp-frontend/docs/multiuser-global-plan.md` covers the wider
  multi-user plan. Needed before sharing collections with other people.

- **Work instance, local only**: the same backend run on the Mac via Docker,
  bound to localhost, for company data. It must have no path to any remote:
  separate deployment, no sync code, no AI assistant (the assistant and Claude
  Code both send content to Anthropic; check company policy first).
- **Speed**: pull only what changed, usable while a first download is still
  arriving, lighter first load. Measurements and plan in
  `LearningApp-frontend/docs/after-migration-plan.md`.
- **Manual or per-collection sync**: if ever wanted, needs tombstones
  (recorded deletions) so a delete made offline isn't undone by the next pull.
- **Fill the empty .NET collections** (~65 collections, ~1,000 cards, ~17 per
  collection like the filled ones): written through the API following the
  in-app assistant's card rules (`collectionAssistant/prompt.ts`), validated
  against the app's Tiptap schema before saving. Start with one pilot
  collection (e.g. "Custom Exceptions") for review.
- **Server-side statistics**: move the heavy Study Progress aggregates to SQL
  endpoints; keep the study loop itself local so it works offline.
