# Plan: replace the ExcludedItem table with an `Excluded` flag on CardProgress

Status: planned (2026-12-16), not started.

## Why

Excluding a card is a yes/no fact about *your study of* that card, like its
strength and attempts. Today it is a separate entity (`ExcludedItem`: card id +
two dates). That costs:

- a table, a controller (`ExcludedItemsController`), its own sync stage, a local
  IndexedDB store (`excluded_items`) and a remote module, all for one boolean;
- a join wherever cards are listed (Study, the extension's content and
  notification services, the MCP tools);
- an "item id → record id" map in `useExcludedItems` just to be able to delete;
- orphan rows when a card is deleted (cascaded by hand in three places) and
  nothing stopping two rows for the same card.

### Why CardProgress and not LearningItem

The app may grow to several users, and cards can already be shared. A card
(`LearningItem`) is content: a flag there would hide it for everyone who studies
it. `CardProgress` is the per-card study state, the row that becomes per user
once users exist (`UserId` + `LearningItemId`). Excluded belongs with it:

- one row per user × card, so a unique index makes duplicates impossible;
- excluding never touches the card's content or its `LastModified`, so it
  can't collide with someone editing the card;
- Study already loads every progress row, so the flag costs no extra read.

The only cost: excluding a card never studied creates a progress row with 0
attempts. That row must still count as "new" everywhere (`isNewProgress`
already checks `total_attempts === 0`).

## Steps

### 1. Backend: add the flag and copy the data
- `Domain/CardProgress.cs`: add `[JsonPropertyName("excluded")] public bool Excluded { get; set; }`.
- EF migration `ExcludedFlag`:
  - add the column, `NOT NULL DEFAULT false`;
  - for each `ExcludedItems` row: set `Excluded = true` on the card's progress
    row, or insert one (strength 0, 0 attempts, `LastReviewedAt` empty);
    bump `LastModified` so every device pulls it;
  - first check `CardProgress` for duplicate `LearningItemId`s, merge them,
    then add a unique index on `LearningItemId` (later `UserId, LearningItemId`);
  - keep the `ExcludedItems` table for now (dropped in step 5).

### 2. Backend: read and write the flag
- MCP `EditTools.SetCardExcluded`: upsert the progress row's `Excluded`.
- MCP `StudyTools.ExcludedIds` (and its three callers) and `EditTools` ~line 153:
  read from `CardProgress.Where(p => p.Excluded)`.
- `CollectionsController` delete: drop the `ExcludedItems` cascade.
- `SyncController`: stop pulling/pushing `ExcludedItems` (the flag travels with
  card progress). Keep accepting an `ExcludedItems` list in a push and ignore it,
  so an old client (extension not yet updated) doesn't fail.

### 3. Frontend: types, local DB, sync
- `database/types.ts`: `excluded?: boolean` on `CardProgress`; remove `ExcludedItem`.
- `database/local/db.ts`: new IndexedDB version that deletes the
  `excluded_items` store (the pull fills the flag).
- Remove `database/local/excludedItems.ts`, `database/remote/excludedItems.ts`,
  `database/operations/excludedItems.ts` and their exports; drop the cascade in
  `operations/learningItems.ts` and `operations/collections.ts`; drop
  `excludedItems` from `remote/sync.ts` and `local/syncChanges.ts`.

### 4. Frontend: callers
- `useExcludedItems`: keep its API (`excludedItemIds`, `toggleExclusion`,
  `excludeMany`, `includeMany`, `isExcluded`) but back it with the flag: build
  the set from progress rows with `excluded`, write by updating (or creating)
  the progress row. The record-id map goes away. This keeps Study, Study Options
  (`ExcludedItemsSection`, `useExclusionTable`, `useStudySet`,
  `StudySetAssistant`), `CollectionItemView` and `StudyView` unchanged or nearly.
- Study's `recordAttempt` and `updateCardProgress` must carry `excluded` along
  (spread the existing row) so a rating never clears it.
- Check that a 0-attempt progress row still reads as "new" on the progress page,
  the share picture and the extension.
- Extension background (`contentService.js`, `notificationService.js`,
  `messageHandler.js`): filter on progress `excluded`; exclude by upserting progress.
- Tests: update `tests/database/remote*.test.ts` and
  `tests/utils/studySetAssistant.test.ts`.

### 5. Clean up (after a few days, once every device has synced)
- Delete `Domain/ExcludedItem.cs`, `ExcludedItemsController`, the
  `ExcludedItems` DbSet and the ignored push field; migration `DropExcludedItems`.

## Deploy order
1. Backend steps 1–2 together, then restart the site (the migration runs on startup).
2. Frontend steps 3–4: web via `./deploy.sh`, then rebuild the Chrome extension.
3. Step 5 later.

Before step 1, take a database backup (`backups/`).

## Checks
- Exclude/include a card in Study, Study Options and via MCP `set_card_excluded`;
  it disappears/returns on another device after sync.
- Excluded count in Study Options matches the number of rows before migrating.
- Excluding a never-studied card keeps it "new" in the progress numbers.
- Rating an excluded card (if reached some other way) doesn't un-exclude it.
- Deleting a collection or card leaves nothing behind.
