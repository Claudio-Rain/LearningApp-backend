---
name: collection-edit
description: Shortcuts for creating or changing a LearningApp collection's questions in the production DB (new question sets, translate, reorder, rewrite, fix). Use when the user names a collection and asks for questions or changes to them.
---

# Changing a collection's questions

This is a toolbox and a known-good path, not a procedure to follow to the letter. The user's
request always wins: if they want something the script doesn't cover (another language, a
different layout, only some items, new questions), adapt, edit the data by hand, or extend
the script.

The tool is `LearningApp-backend/tools/content/content.mjs` (run from `LearningApp-backend`).
It already knows the DB access, the schema and the content format, so there's usually no need
to rediscover those.

## Getting the data
`node tools/content/content.mjs pull "<part of the title>"` lists the items (position,
difficulty, title) and saves them in `../content-work/<slug>/`: `items.json` (raw rows) and
`all.txt` (all the text, in an easy-to-translate form). Several collections can share a title
(e.g. two "Concurrency", under MIDDLE and SENIOR): pull then lists each one's path and Id, and
`pull <Id>` takes that one. The path (L1, MIDDLE, SENIOR...) hints how deep the questions should go. Sometimes the printed titles are all
you need (e.g. for reordering).

## Common edits
- **Translation, translated part first and then the English original** (what the user asked
  for the first time, in Persian): write `<dir>/fa.txt` with the same structure as `all.txt`
  (usually in one go), then `build --lang fa`.
  The format: `=== <position>` starts an item, `§` lines separate segments, `⟦n⟧` are formulas
  and `«k|text»` marked text (bold, colour): keep them all, anywhere in the sentence.
  `#CALLOUT/#DIAGRAM/#PLOT...` are titles and labels. build checks it all and says exactly
  which segment is off.
- **Reordering**: `build --order <current positions in the new order>`. A sensible default is
  basic → advanced: each concept before its exercises, Basic → Medium → Exam.
- **Anything else** (rewording, fixing an answer, a different layout): edit `items.json`
  directly (with a small node snippet or by hand), then `build --raw`.
- Options can be combined (`--lang fa --order ...`).

## New questions
Finding the empty collections of a category: walk the tree with a recursive CTE on `ParentId`, because only top-level
collections carry `CategoryId` (children have it NULL). A collection with children is a folder: "empty" means
a leaf with 0 items (2026-12-02: English had 8 folders and 16 empty leaves under them).
Write them in markdown in one file, each item starting with `=== <title>`, then
`add ../content-work/<slug> <file.md>` (pull the collection first, even if it's empty; a title
that matches exactly wins over partial matches). It converts with the app's own converter
(`LearningApp-frontend/src/utils/markdown.ts`), so the result is exactly what the app makes from
Claude's answers. What renders:
- No `$$…$$` block math inside a callout: the app's editor drops the whole callout on its next save (2026-12-07,
  mass-number card). Put the formula right after the callout.
- `> [!tag] Title` callouts. Tags: definition, theorem/key/rule, tip/intuition, warning/pitfall/mistake,
  example, summary/tldr, note/info (Spanish tags work too). Code blocks inside a callout are fine.
- ```` ```csharp ```` code, ```` ```mermaid ```` diagrams, ```` ```plot ```` interactive plots
  (spec: `src/utils/plotSpec.ts`), tables, lists, headings, `---`.
- `$x$` / `$$x$$` math, `==highlight==`, `==text=={.green}`, `[text]{.blue}` coloured text.
Add `--at-start` to put the new items before the existing ones.
What the user liked best (concurrency, 2026-11-30): **practical, conversational** sets over
textbook definitions: "why do I need X", "where will I find it in a real app", "what does a
real app using it look like", "the 80% you use daily", "pros/cons", "let's implement it", and
"situation: we need to do Y, how do I start?" with code that grows step by step.
Conventions so far: titles start with `L1`/`L2`/`L3` (that sets Difficulty), English for
programming collections. **Every title is a question ending in `?`**, concept cards too: it's
the front of a flashcard ("How do I swap a service in an integration test?", not "Swapping
services in integration tests"; "What's the difference between X and Y?", not "X vs Y").
Check before building: `grep '^=== ' file.md | grep -v '?$'` must print nothing. Ordering basic → advanced and mixing theory with "Practice:" items
(predict the output, write the function, edge cases) worked well for `strings` (19 items).

## How a card should read (the standard, 2026-12-02)
Agreed with the user while rewriting `L1 Vector multiplication`. This is about the answer (the
back); the rules for the question (the title) stay as they are above. It applies to new cards
and to cards being rewritten, in every domain.

**General**
- **One situation, one straight answer, low density (2026-12-06, strings).** The question is a concrete
  situation with one answer ("How do you get the domain out of `ana@example.com`?", "Why doesn't `s.Trim();` change
  `s`?"), not a topic ("How do you search inside a string?") and not a list of APIs ("…: `Substring`, ranges and
  `Trim`?"). The back starts with that answer in a line of code, then why, then at most one common-mistake callout
  and one short note. No tables of 6 methods, no side topics: the user rejected those as too dense to answer.
  Keep sets lean: strings went 19 → 37 (rejected) → 16.
- **Plain words first.** Open with a `tip` callout "In plain words": what this is, what question
  or problem it answers, when you'd use it. A concrete picture helps (pushing a box, a shadow,
  a wrench). This is the "aah, so that's what it really means" moment; without it the card
  feels abstract even when it is correct.
- **Never drop the formal part, put it next to the plain one.** Plain sentence + its formula,
  code, rule or definition side by side. Then the formal definition, then *why* it works.
  Cutting formulas to simplify was rejected just as much as formulas with no explanation.
- **No untranslated jargon.** Every technical term (scalar, commutative, coplanar, determinant,
  normal, tesla…) gets a one-line meaning the first time it appears.
- **Exercises: context → plan → meaning.** What is happening, the plan in 2-3 steps, then the
  worked steps, then what the answer means (why positive, what the unit says).
- **No Persian under braces or in subscripts.** KaTeX draws it as loose, unjoined letters, even with
  `\displaystyle` (user screenshots 2026-12-02). Keep the formula Persian-free and label it in a normal paragraph
  below ("$2.5$ = عدد، $\text{m}$ = یکا"); write `V(\text{الماس})`, not `V_{\text{الماس}}`. A plain
  normal-size `\text{اندازه}` in a formula is fine.
- **Every card stands alone: no pointers to other cards.** No "(card 1)", "previous/next card", "see the
  X card/collection", "as in 1.2" (user, 2026-12-07: "desconcentra bastante"; all ~40 were removed). Cards
  are studied shuffled. If an idea from elsewhere is needed, say it here in one plain line ("the
  projection is a shadow: …") instead of pointing at it.
- **One question per card.** Don't pad an answer with a neighbouring concept (isotopes inside "what is the
  mass number?"): that's its own card. The first line answers exactly what the title asks.
- **Visuals explain themselves.** Nothing drawn without a label saying what it is (an unlabeled
  shaded rectangle was rejected: "alguien lo ve y dice qué onda"). Put values on the arrows and
  round them so the arithmetic shown adds up (3 × 0.81 = 2.43, not 2.44).

**Per domain**
- **Math / physics:** a formula beside each plain sentence; plots with labelled, rounded values.
  Models: cards 2 (dot product) and 5 (work) of Physics `3.3 The dot product` (was `L1 Vector multiplication`).
- **Structure (2026-12-02, user liked it):** a category is split into numbered chapters (`1 Trigonometry · مثلثات`,
  empty parent collections) with numbered subcollections of 4-12 cards (`1.1 …`, `ParentId` = chapter), in learning
  order, concept before its exercises. Numbering starts at 1, never 0 or x.0 (user rejected `0.1`/`2.0`):
  inserting before existing ones = renumber the rest. Moving cards = UPDATE `LearningItems.CollectionId/Position/LastModified`
  (study history is per item, nothing else references collections). Pattern: `content-work/physics-restructure.sql`.
- **Programming:** the practical, conversational style under "New questions"; the formal part is
  the code, growing step by step.
- **Databases (MSSQL, 2026-12-06):** general SQL problems from everyday work, answered in that engine's dialect
  ("How do you get the latest order of each customer?" → `ROW_NUMBER` in T-SQL), not dialect trivia, and no
  "vs other DBs" notes (the old set had them on 20 of 30 cards). One shared sample schema (`Customers`, `Orders`)
  so the cards connect. Mention another engine in one line only where people expect it (`TOP` vs `LIMIT`).
- **Languages / idioms:** NO "In plain words" callout (user, 2026-12-08, Persian `3.1 Pronouns`: "confunde,
  quieres saber la respuesta al principio"). The back opens with the word/phrase itself, then word by word,
  then the literal meaning or grammar in one short line. One word per card ("we" and "they" apart; user 2026-12-08). The existing rules still hold (options on the
  front and the answer only on the back, Spanish gloss for uncommon English, light-romantic
  Persian pictures).
- **Trading:** plain words = what it tells you about the market and what you'd do with it; then
  the indicator's formula or exact rules, a chart example, and when it fails.
  (Languages and trading are a first guess, not yet reviewed with the user: adjust on feedback.)

## Previewing in the local DB (only when the user asks)
Not part of the normal flow: by default, push straight to production as above. Use this only
when the user asks to see changes locally first. `push <dir> --local` applies `update.sql` to
the local Postgres (Docker container `learningapp-backend-postgres-1`) and keeps `update.sql`, so
the same changes can be pushed to production afterwards with a plain `push`.
- Start the DB: `PG_PORT=5440 docker compose up -d` in `LearningApp-backend` (the PC runs native
  PostgreSQL on 5432-5434).
- Refresh it from production when it's stale: dump the current local DB to `backups/local/`
  first, then `DROP SCHEMA public CASCADE; CREATE SCHEMA public;` and pipe the latest
  `backups/server/*.sql.gz` into `docker exec -i <container> psql -U admin -d learningdatabase`
  (use the container's psql 17: the dumps start with `\restrict`, which psql 15 doesn't know).
- Backend: in `LearningApp-backend/API`,
  `ConnectionStrings__DefaultConnection="Host=localhost;Port=5440;Database=learningdatabase;Username=admin;Password=secret" dotnet run`.
- Frontend: `npm run dev` in `LearningApp-frontend` → http://localhost:5173. The web app calls
  `/api` on the origin it was loaded from, which Vite proxies to the local backend, so nothing
  reaches production (only the Chrome extension talks to alwaysdata). That origin keeps its own
  IndexedDB cache: the user presses Pull to see fresh data. If they worry about production,
  this is the explanation they needed.

## Adding diagrams to existing questions
Insert `{type:'diagram', attrs:{source}}` nodes into `items.json` with a small node script (list
of `[position, before-block-index, mermaid]`; print an outline of headings first to pick the
spots), then `build --raw`. In mermaid labels write `<`/`>` as `#lt;`/`#gt;`. `add` and
`build --raw` parse every diagram with the app's mermaid (`check-diagrams.mjs`) and stop on
errors. Skip questions where a diagram would only add noise (pure syntax explanations).

## Pictures and animations
No GIFs and nothing to install (no ImageMagick, ffmpeg or Python needed). Pictures are SVG written
by hand as text and stored in the card as an `image` node whose `src` is
`data:image/svg+xml;base64,…` (insert it into `items.json` with a node script, then `build --raw`).
For motion, use SMIL tags (`<animate>`, `<animateTransform>`, `<animateMotion>`), not CSS keyframes:
the app spots `<animate` in the SVG (`src/utils/animatedSvg.ts`) and shows it inline with
play/pause, start over and a timeline (`AnimatedSvg.vue`); it plays twice, then rests on the last frame.
Steps in order (`begin="1.2s"`, `<set>`, `fill="freeze"`) make a "timeline" picture: the cycle runs until the
last step ends and the whole picture restarts (since 2026-12-18; before, the player cut at the longest `dur` and
the pictures jumped). Pictures without offsets loop each animation on its own, as before.
Bilingual (fa/en) cards get the picture twice, labelled in each half's language: model `content-work/chem3-img/gen2.mjs`.
Persian text in an SVG: an `<img>` can't use the page's fonts, so Windows drew it in Segoe UI (thin,
odd digits; user compared with Mac 2026-12-04). After pushing new pictures, run
`node embed-fa-font.mjs --write` in `content-work/fonttool` and push `../fix-fa-font`: it embeds a tiny
Vazirmatn subset in every SVG that lacks one (font-family must list `Vazirmatn`). On the Mac that folder doesn't
exist: `content-work/4-basics-4-1-pronouns-to-be-first-words/gen-img.mjs` does the same per picture with
`pyftsubset` (fonttools in a venv) and Vazirmatn-Regular.ttf from github.com/rastikerdar/vazirmatn.
To check how drawings look before pushing, open them in a browser (headless Edge/Chrome
`--screenshot` works) rather than guessing.

## Persian "Write it" cards (4.x, 2026-12-12)
Each card: front = plain keyboard; back = word, letter table, keyboard with numbered keys, Spanish
mnemonic picture, note, `drawPad`; plus a ≤10 s audio clip (`es: ¿"x" en persa?` →
`pause: 1.5` → `fa-slow` → `pause: 0.3` → `fa`; user rejected 30 s). Pipeline in `content-work/say-it-short`:
`new/mkmd.mjs` (word list → markdown, letter shapes computed) → `add` → push → pull →
`node kb2.mjs <words…>` (keyboard SVGs, handles spaces/half-spaces) → `node new/finish.mjs <dir>`
(run from content-work; mnemonic SVGs live in its `S` map) → audio.txt + `audio.mjs` → `build --raw` → push → font fix.

## Audio (spoken cards, to listen in the car or on a walk)
Pilot 2026-12-06: `3.4 Romantic phrases`. Write `<dir>/audio.txt` (format at the top of
`tools/content/audio.mjs`: `=== <pos>`, then `es:` / `fa:` / `fa-slow:` / `en:` lines and `pause: <s>`),
then `node tools/content/audio.mjs <dir>` (Edge neural voices, free, no key; `npm i` in `tools/content`
once), then `build --raw` and `push`. Each card gets an `audioClip` node (mp3 data URI, ~150 KB) at the top
of its answer; the app plays it inline, and the headphones button on a collection plays them all in a row
(lock screen controls) and downloads one mp3. `<dir>/audio/all.mp3` is the same file locally.
The script is not the card read aloud: question in Spanish → `pause: 3` (time to answer) → the answer
slow, then normal → a short word-by-word with each word in its own voice → the answer once more. 20-35 s.
No tables, no formulas read as symbols. Edge's endpoint rejects custom SSML: pauses are silent MP3 frames.
Concept sets (CCA-F D1, 2026-12-06, English as the user chose, `--en-voice en-US-AndrewNeural`): question →
`pause: 3` → the answer spoken in 4-7 sentences, code described in words, traps named. Practice cards:
the case + options A-D read out (they live in the rich title, `TitleContent`, not in `Title`) → `pause: 6` →
"The answer is C" + why the others fail. 40-60 s each.

## Share summaries (the "With answer" share picture)
Share → As image → With answer draws the question plus `ShareSummary`: 2-4 lines, ≤ 65 words, the card's
language, no markdown/LaTeX. A quick card: the reader leaves with the concept, not new questions. Every
term explained in plain words ("stdio: the server runs on your own computer…", never a bare "stdio: local");
each line a complete idea. Too much → fewer ideas, well explained.
"term: explanation" draws the term (≤ 5 words, no ";") in bold accent; one last line "→ takeaway" goes
in a tinted box. Start lines with Latin text (Persian after it) so they read left to right. Written here so the app spends no API
key; a card without one falls back to Haiku. Write `<dir>/summaries.txt` (`=== <pos>` then the lines),
`summaries <dir>`, `push`. Content rewrites (`build --lang`, `split`) empty it; `build --raw` writes
`ShareSummary` from items.json, so when you rewrite an answer, rewrite its summary there too.

## Splitting a card
`split ../content-work/<slug> <position> <cards.md>`: the first card in the file replaces the
original (same Id, so its study history stays), the rest go right after it, later cards move down.
Same markdown as `add`, plus `{{keep N}}` on its own line to reuse block N (1-based) of the original
as it is (its picture, plot, table): print the original's block types first to pick N.
It warns about titles without `?` and about a collection going over 12 cards.

### When to split (any domain)
The test: **would I want to be asked about each part on its own?** A flashcard tests one recall.
If the back holds several independent things, each of which you could forget while remembering
the others, it's several cards. First case: `3.4 Romantic phrases` card 6, a 5-row phrase table →
5 cards (2026-12-05).

Split:
- **Lists of things to memorise separately**: phrases, words, formulas (the Maclaurin series of 5
  functions), commands, HTTP methods when each is the point.
- **Several unrelated questions in one title**: "What is linting, why is it needed, what are the
  common tools and how do you use them?" → what/why is one card, the tools are another.
- **A long answer that is really a chapter**: 4+ headings, each a topic you'd study on its own.

Keep together (a scan of all 2087 cards on 2026-12-05 showed most "list-like" cards are these):
- **Comparisons** ("X vs Y", "differences between A, B and C"): the contrast *is* the knowledge.
- **Reviews and summary sheets** made on purpose (`5.3 Letter groups review`, "all the formulas on
  one sheet"): they come after the single cards and train seeing things together.
- **A rule with its examples** ("Pronounce these words: know, knee, knife…" trains the silent-k
  rule; the words are the practice, not separate facts).
- **"What is X and when do I use it"**: two halves of one idea. "Pros and cons", "cases where the
  pattern applies" too.
- Two short items that belong together ("Please / You're welcome", "Yes / No").

When unsure, look at the collection: if the single items already have their own cards, the
grouped card is a review: keep it.

### How to split well
- One part = one card, with a specific question as title ("How do you say 'I miss you' in
  Persian?", "What is the Maclaurin series of $e^x$?", not "Romantic phrases 1"). Keep the
  original order unless learning order says otherwise (basic → advanced).
- Each card stands alone: someone who never saw the original must understand it. Write it to the
  card standard above (plain words, then the formal part, domain rules included); a split is a
  rewrite, not a cut.
- What was shared (an intro, a tip, a definition, the setup of an exercise) goes to every card it
  applies to, repeated if needed (the "دل = heart" tip went to "I miss you", which contains دل).
- Pictures, plots and diagrams stay with the part they show (`{{keep N}}`); no new ones needed.
- Link back where it helps ("the plain version from the 'I love you' card").
- Over 12 cards: the tool warns. Move the new cards (or a coherent group) into a new numbered
  subcollection right after this one (structure rules above), instead of letting it grow.

### Checks the tool does for you
`add` and `split` warn about titles without `?`, a collection over 12 cards, and **mixed lines
that start with Persian/Arabic script**: the app lays the whole line out right-to-left and the
English comes out scrambled ("!means heart ... دل"). Fix them before pushing: Persian alone on its
line, or start the line in Latin ("delam (دلم) = my heart", not "دلم (delam) = my heart"). The same
holds for any right-to-left language. Table cells are fine.

## Removing questions
`remove ../content-work/<slug> 22,23,24` (positions from the last pull) deletes them with their
study history (AttemptLogs, CardProgress, ExcludedItems) and renumbers the rest. Suggest
candidates (duplicates, content covered elsewhere) but let the user pick: it's their study history.

The app keeps a local cache (IndexedDB) and syncs. Since 2026-11-30 a pull also drops synced
categories, collections and items that no longer exist on the server
(`src/database/sync/vanished.ts`), so deleting directly in the DB is safe: the user just
reloads. Records with pending local changes are kept.

## Applying
`node tools/content/content.mjs push ../content-work/<slug>` takes a backup and applies
everything in one transaction, then renames `update.sql` to `applied-<date>.sql` so it can't
be applied twice. Run `push` from the Bash tool (Git Bash), not PowerShell: there `bash` is WSL and
can't find `backup-server.sh` from a Windows path. The backup's `pg_dump` over ssh normally takes ~10 s; it
once stalled for 10+ minutes on macOS (2026-12-05: `.sql.gz.partial` stopped growing). Nothing is applied until the
backup finishes, so kill the push, delete the `.partial` and run it again. New collections: insert the `Collections` row by SQL
(CategoryId, Order, Title, Description, Starred, NumberOfItems 0), then `pull <Id>`. The user doesn't need to be asked first; tell them afterwards
what changed and where the backup is.

## Why this exists
The first time, this job took around 30 tool calls and a noticeable share of the user's usage,
mostly spent rediscovering things. Pull → edit → build → push usually takes about 5 calls.
Keep it light when you can, but not at the cost of what the user is asking for.
