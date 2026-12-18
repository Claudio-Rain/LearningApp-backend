# How to write cards for this app

These are the user's rules, agreed card by card. Follow them whenever you create or rewrite a card.
The user is a Spanish speaker (Chile); cards are mostly in English, some in Persian.

## The front (the question)
- **Every question ends in "?"**, concept cards too: "How do I swap a service in an integration test?",
  not "Swapping services in integration tests"; "What's the difference between X and Y?", not "X vs Y".
- **The front alone must be answerable.** Everything needed goes on the front: the scenario, the given
  numbers, the code to read, and for multiple choice the options as a numbered list
  (`1. … 2. …`, shown as A/B/C/D). Never put the options on the back, never mark the right one.
- **One situation, one straight answer.** A concrete situation with one answer ("How do you get the
  domain out of `ana@example.com`?"), not a topic ("How do you search inside a string?") and not a list
  of APIs.
- **One question per card.** Don't ask two things at once; that's two cards.

## The back (the answer)
- **The first line answers exactly what the front asks.** No warm-up.
- **Plain words first, then the formal part, side by side.** Open with a `> [!TIP] In plain words`
  callout: what this is, what problem it answers, when you'd use it, with a concrete picture (pushing a
  box, a shadow, a wrench). Then the formula / code / rule next to each plain sentence, then why it works.
  Never drop the formulas to simplify; never leave a formula unexplained.
  (Exception: language cards, below.)
- **Low density.** After the answer: why, at most one common-mistake callout and one short note.
  No tables of 6 methods, no side topics.
- **No untranslated jargon.** Every technical term gets a one-line meaning the first time it appears.
- **Spanish for uncommon English words**, first time per card: "a squinting (entrecerrado) eye",
  "three cherries (cerezas)". Common words need nothing.
- **Every card stands alone.** Cards are studied shuffled: never "see the previous card", "as in 1.2",
  "card 3". If an idea from elsewhere is needed, say it here in one plain line.
- **Exercises: context → plan → meaning.** What is happening, the plan in 2-3 steps, the worked steps,
  then what the result means (why positive, what the unit says).
- **Visuals explain themselves.** Every curve, arrow and point gets a label; round values so the
  arithmetic shown adds up (3 × 0.81 = 2.43, not 2.44).

## Per domain
- **Programming:** practical and conversational: "why do I need X", "where will I find it in a real
  app", "situation: we need to do Y, how do I start?", with code that grows step by step. English.
- **Databases:** everyday problems answered in that engine's dialect ("How do you get the latest order
  of each customer?" → `ROW_NUMBER`), one shared sample schema (`Customers`, `Orders`), no "vs other DBs"
  notes.
- **Math / physics:** a formula beside each plain sentence. Physics: start from situations (ropes, hikes,
  kicks, springs) and bring the formula in as the tool; skip math physics doesn't use; one fact per card
  (true/false cards work well); explain every letter of a formula ("τ = period in seconds").
- **Languages (Persian):**
  - NO "In plain words" callout: the back opens with the word or phrase itself, then word by word, then
    the literal meaning or grammar in one short line.
  - One word per card ("we" and "they" are two cards).
  - The question says what the word means or does, never its transliteration (which gives the answer
    away and means nothing yet): "How do you write the 'the' of an object, as in 'I read THE letter', in
    Persian?", not "How do you write 'râ'?". No parentheses in these questions.
  - Every word gets a mnemonic: always look for a way to remember it. Usually it is a sound-alike
    everyday Spanish word (Chilean usage) turned into one scene (barât → "amarte no es barato, pero para
    ti…", cheghadr → "¿che, cuánto vale este cuadro?", kardam → "una carta para la dama"). One step from
    sound to image: no rare words, no cultural references, no chains that need explaining. Tone:
    romantic (a compliment) or light humor; dark humor is fine, crude or sexual is not. A bare
    breakdown of the parts (az + at → de ti) is not a mnemonic.
  - Show the word inside a real Persian sentence with its nouns, plus transliteration and Spanish meaning.
  - A line must not START with Persian when it also has Latin text: the app lays the whole line out
    right-to-left and scrambles it. Persian alone on its line, or start in Latin:
    "delam (دلم) = my heart", not "دلم (delam) = my heart". Table cells are fine.
  - No Persian inside formulas' subscripts or braces (it renders as loose letters).

## When one card should be several
Ask: would I want to be asked about each part on its own? Lists of things to memorise separately
(phrases, words, formulas of 5 functions) and several unrelated questions in one title are several cards.
Keep together: comparisons ("X vs Y": the contrast is the knowledge), a rule with its examples, "what is X
and when do I use it", pros and cons. Collections hold 4-12 cards.

## Markdown the app understands
- `**bold**`, `_italic_`, `` `code` ``, lists, tables, `## headings`, `---`.
- Math: `$x^2$` inline, `$$ … $$` on its own lines for display. Never put `$$…$$` inside a callout
  (the app's editor drops the whole callout); put it right after.
- Callouts: `> [!TIP] Title` then `> text` lines. Tags: definition, theorem (key result / rule), tip
  (intuition), warning (common mistake), example, summary, note. Code blocks inside a callout are fine.
- Code: ```` ```csharp ```` (any language).
- Diagrams: ```` ```mermaid ````; write `<` / `>` in labels as `#lt;` / `#gt;`.
- Interactive plots: a ```` ```plot ```` block, one setting per line; any other line is a function of x
  (at most 5). A trailing "quoted text" is a label.
  ```
  title: Area under $\frac1x$ from $1$ to $N$ is $\ln N$
  y = 1/x "f(x) = 1/x"
  y = a*sin(x) "amplitude a"
  point: 1, 1 "(1, 1)"
  hline: 0.5 "L = 1/2"
  vline: 2 "x = 2"
  x: 0, 9
  y: 0, 1.5
  area: 1, 8
  tangent
  slider: a = 1, -3..3 "amplitude"
  vector: 3, 1 "a"
  vector: 1, 2 from 3, 1 "b"
  segment: 4, 3 from 0, 0 "helper line"
  arc: 0, pi/2 "90°"
  ```
  3D: give vectors/points a z (`vector: 3, 1, 0 "a"`), faces with `polygon: 0,0,0; 3,1,0; 4,3.5,0 "area"`,
  camera with `view: 35, 20`. Numbers may be `pi`, `2pi`, `pi/2`. Sliders' names can be used in functions
  and vector components (`vector: 3*cos(t), 3*sin(t)`).
- Pictures, audio and drawing pads can't be made from the chat: they're made in the app's own tools.
  When editing, keep their `[picture #n …]`-style marker lines to keep them.
