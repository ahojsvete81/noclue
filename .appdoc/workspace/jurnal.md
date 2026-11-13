# Journal — workspace

Newest first.

## 2026-11-13 — W5 AI scorecard and Improve with AI (branch `dev/w5`)
- **Why:** the expert needs the AI's advisory score next to their own, a visible score trend, and one button that
  improves what the AI can improve without inventing facts and asks only what only the expert knows.
- **What:** tables `SectionAiScores` / `SectionImproveRounds` ([`Data/AiScores.cs`](../../src/NoClue.Api/Data/AiScores.cs));
  [`SectionScorer`](../../src/NoClue.Api/Agents/SectionScorer.cs) (the eval loop's `SectionJudge`, stored per version,
  auto-score once per section at the end of an analysis, manual, after an accepted improve patch);
  [`SectionImprover`](../../src/NoClue.Api/Agents/SectionImprover.cs) (score reuse, one agent run that triages the
  findings into ONE checked patch with origin `improve`, ≤ 3 one-fact questions via W3's `QuestionForms`, decisions for
  the bid manager; stop rule < 3 points over two rounds); routes `GET`/`POST /sections/{id}/score`,
  `GET`/`POST /sections/{id}/improve` ([`ScoreEndpoints`](../../src/NoClue.Api/Endpoints/ScoreEndpoints.cs)). Wired into
  W2 (`aiScore` / `aiRationale` / `aiLosingPoints`, `ai-decision:N` expectations) and W1 (`score` timeline events,
  `scoreTrend`, revision origin `improve`). Client functions in `web/src/api/score.ts` (no UI: W4 owns the page).
- **Verified:** own instance (DB `NoClue_W5`, port 5125), formal demo RFP (Moravia Logistics + Annex A), outline
  proposed, analysis: 14 of 14 parts scored automatically, 14 LLM calls, average 34 / 100 (cover letter 40, executive
  summary 30, understanding 72, solution 60, requirements response 40, delivery 40, operations 26, team 20, references 0,
  commercial 0, assumptions 66, risks 60, legal 20, qualification 0). A second analysis started by mistake from the test
  script re-scored all parts (15 calls, average 34 again, but per part up to ±30: solution 60 → 40). Solution part:
  `/expectations` C2 aiScore 2 / 5 with rationale and 4 losing points; the owner answered 3 closed questions, two
  `answers` patches accepted (re-score at the improve start: 40). Improve rounds (owner Marek, bid manager Jana):

  | Round | Score before | Result | Score after accept | LLM calls (tokens in / out) |
  |---|---|---|---|---|
  | 1 | 40 (new) | patch dropped by the `[TBD]` check (it removed a duplicated placeholder), 1 question (cap: 4 open), 2 decisions, 2 findings skipped as already asked | – | 5 (70 k / 11 k) |
  | 2 | 40 (reused) | change #3, 2 compliance fixes from the RFP / KB, 2 decisions | 60 | 3 (41 k / 8.5 k) |
  | 3 | 60 (reused) | patch dropped again (same duplicate placeholder) → rule changed to distinct texts | – | 3 (47 k / 9 k) |
  | 4 | 60 (reused) | change #4, 3 fixes (incl. the style finding), 1 decision | 80 | 3 (49 k / 8.7 k) |
  | 5 | 80 (reused) | change #5, 3 fixes, 1 decision | 65 (C2 4 / 5, C3 newly applicable 2 / 5) | 3 (49 k / 9.6 k) |
  | 6 | 65 (reused) | change #6, 3 fixes; rejected by the owner | – | 3 (52 k / 10 k) |
  | 7 | 65 (fresh) | **stopped**, 200 at once: "AI cannot improve this much further (AI score 80 → 65 over the last two rounds) — open points for the expert: answer …; decide: …" | – | 0 |

  Accept re-score: 1 call each. `scoreTrend` of the solution: 60, 40, 40, 60, 80, 65; timeline `score` events "AI score
  40 → 60 (v8) · after accepting change #3", revision v8 origin `improve` "… · Improve with AI asked by Marek"; AI
  summary "3 changes from Improve with AI", "AI score 60 → 65". Also: 409 while scoring / improving, 409 while change
  #6 waited, 400 for an excluded section, 404s; manual `POST /score` (the same unchanged version: 80 → 72); tables
  dropped on the existing DB → re-created by `Seed` on startup.
- **Impact:** W4 can show the AI score, trend and the Improve button (`web/src/api/score.ts`). Eval runs pay one judge
  call per part extra after the analysis unless `Score__AfterAnalysis=false`. The judge noise (±8 on the same content,
  steps of 20 for single-criterion parts) is larger than the stop threshold.

## 2026-11-13 — W4 section workspace UI (branch dev/w4)

- New section page layout after the approved canvas (screens 1 and 2): header with stepper, AI / expert score badges,
  gate chips and Approve via `PUT /review` (409 → block panel with the failing blocking gates, override with a
  comment); "since your last visit" strip; content with per-paragraph change markers, reason chips, inline diffs and
  collapsed untouched paragraphs; right column "N things only you know" (closed forms by `kind`), expectation tiles,
  score by criterion; old cards moved to secondary tabs; changes view under `?view=changes`.
- `web/src/api/workspace.ts` tolerates missing routes (404 / 405 / 501 / non-JSON → null) so the branch merges before
  or after W1–W3; verified on a backend without them (panels hidden, readiness bar fallback).
- Aligned with the as-built W1/W2 details: paragraph rule ported 1:1 from `Data/Paragraphs.cs` (headings are not
  paragraphs), removed paragraphs listed apart (old index), visit kept per browser session, 409 gates filtered to
  failing blocking, `score: null` clears a score, AI score "soon" while the judge is missing.
- Dev fixture `?fixture=1` (dev only, fictional data) for screenshots of all panels.
- Open: "Improve with AI" waits for the judge round; reject-with-reason of applied changes and paragraph locks are F3;
  `GET /revisions` is not used yet.

## 2026-11-13 — W3 closed-form questions (branch `dev/w3`)
- **Why:** experts were asked ~6 free-text questions per section (up to 10), often compound; they should answer only
  what only they know, with one click where possible, and see the most important first.
- **What:** `SectionQuestion` gets `kind` / `options` / `suggestion` / `suggestionSource` / `unit` / `points` exactly
  as in the contract (JSON column, no schema change). Drafter and reviewer follow-ups produce them; the engine
  validates the form, drops suggestions whose figure no source backs, computes points, merges duplicates and keeps at
  most 5 open questions per draft ([`QuestionForms`](../../src/NoClue.Api/Agents/QuestionForms.cs)). The reviewer
  reads confirm / choice / number / `uploaded: <file>` answers; a partial answer is used with a follow-up for the rest.
  Details: [drafting → Questions](../drafting/README.md#questions-closed-form-w3), [`docs/api.md`](../../docs/api.md).
- **Verified:** build; own instance (DB `NoClue_W3`). Demo RFP before (main) → after: 78 → 70 open questions,
  6.0 → 5.0 per section (max 10 → 5), all text → confirm 22, upload 15, choice 14, number 2, text 17; 2 suggestions
  dropped for lacking a source. DWH/BI pilot case: 78 → 69, 5.6 → 4.9 per section (max 10 → 5), text 28, upload 13,
  confirm 11, choice 9, number 8; 5 suggestions dropped, 1 question left for later. One confirm (suggestion text), one
  confirm ("yes"), one choice, one number and one upload answer on the demo: all `used`, each in a proposed patch with
  the item sourced from the answer (the upload from the file, cited as `material`), the upload answer with a closed-form
  follow-up for the part it did not cover.
- **Impact:** W4 can show the top 3 by `points` with closed inputs; old questions render as text with 0 points.

## 2026-11-13 — W1: section history, last visit, "what changed since"

**Why.** The section workspace (F1) must show who changed what and why, and "since my last visit" at one glance.
Until now a change of a section left only a free-text event; the content before it was lost.

**What.**
- `SectionRevision` (table `SectionRevisions`) and `SectionVisit` (table `SectionVisits`), created on startup for
  existing databases (`Seed.cs`, `IF OBJECT_ID`).
- `Data/SectionHistory.cs`: `Record` / `RecordPatchAsync`, called by the drafter (first draft, re-draft, reset for a new
  analysis), patch accept (actor AI, reason = summary + whose answers / chat) and the manual edit (the person);
  startup backfill (`before history was recorded`) and an on-read guard for content changed outside the history;
  visits; `BuildChangesAsync` (counts, summaries, timeline, paragraph diff with attribution, current attribution).
- `Data/Paragraphs.cs`: the shared paragraph splitter and the deterministic paragraph matcher.
- `Endpoints/HistoryEndpoints.cs`: `POST /sections/{id}/visit`, `GET /sections/{id}/changes`, `GET /sections/{id}/revisions`.
- Project delete also removes revisions and visits. `docs/api.md` rows.

**Verified.** Own instance (DB `NoClue_W1`, port 5121) on the formal demo RFP: project created, RFP + annex uploaded,
outline proposed, analysis (13 sections, each with a `first draft` revision). On "Understanding": visit as the project
manager, an answer by the solution architect, the reviewer's patch accepted, a manual edit; `GET /changes?viewer=`
returned AI 1 / people 3 events, the timeline with reasons ("edited by hand", "<patch summary> · from Marek's
answer" on the patch revision, the summary on the acceptance), two table paragraphs `changed` by the patch revision (actor AI) and one paragraph `added` by
the person. A following single re-draft was attributed to `re-draft with the new materials and answers` with changed /
added / removed paragraphs; an untouched paragraph kept the first-draft revision. Also checked: startup backfill
(revisions deleted → one `system` revision), the out-of-history guard (content changed in SQL → `changed outside the
history`), table creation on an existing database (table dropped → re-created on startup), 400 / 404 cases.

**Impact.** W2 can use `Paragraphs.Split` for `Expectation.paragraph`; W4 gets the change strip and change markers
from `/changes` (`current[]` by paragraph index, same split rule). `scoreTrend` stays empty until the judge exists.
A new code path that changes `Section.Content` should call `SectionHistory.Record`; otherwise the read guard records
it as `system`.

## 2026-11-13 — W2: expectations, gates, expert review (F1; branch `dev/w2`)
- **Why:** the expert needs one glance at what the evaluator expects of a section, what is still open and what blocks
  approval, and the final verdict must be theirs (AI score only advisory, from the judge of another branch).
- **What:**
  - New [`Data/Expectations.cs`](../../src/NoClue.Api/Data/Expectations.cs) (deterministic): `ExpectationsView` from the
    bid manager's instructions, the evaluation criteria the outline plan maps to the section, the checklist items
    (playbook / client) and, for the compliance-matrix holder, one expectation per brief requirement. Points normalised
    to 100 per section (item weight; criterion weight % / 10; MUST 1 / SHOULD 0.5 / COULD 0.25 per requirement row;
    instructions 2; largest-remainder rounding). State, action and paragraph rules in the README ("W2 — how it works").
  - Gates `must` (MUST answered / total from `ComplianceCheck.Summarize`, blocking for the matrix holder), `figures`
    (`[TBD: verify source]`, blocking), `tbd` (other placeholders), `length` (`Budget.Check`, blocking when over),
    `decisions` (open playbook decision items).
  - `SectionReview` (table `SectionReviews`, created on existing databases by `Seed`, deleted with the project) and
    [`Endpoints/WorkspaceEndpoints.cs`](../../src/NoClue.Api/Endpoints/WorkspaceEndpoints.cs):
    `GET /sections/{id}/expectations`, `GET` / `PUT /sections/{id}/review` (scores 1–5 merged by criterion, `approve`
    with gate check → 409 `{ message, gates }` unless `override` + `comment`, `return` → `needs_expert`, events).
  - `ComplianceCheck.Rows` (public, additive): per requirement the level, a `[TBD]` in the status cell, a `[TBD]`
    anywhere in the row. A requirement whose row says "Fully met" but has `[TBD: provide …]` in the how-we-meet-it
    column is `partial`, not `done` (seen in the demo: 14 of 35 rows).
  - `Data/Paragraphs.cs`: W2's copy of the paragraph rule until W1's `Data/Paragraphs.cs` is merged.
- **Verified:** build; own instance (DB `NoClue_W2`, port 5122), formal demo RFP (Moravia Logistics + Annex A),
  outline proposed, full analysis. Requirements response: 44 expectations (1 instruction, 1 criterion C2 25 %, 4
  playbook, 3 client items, 35 requirements), 24 done · 18 partial · 2 decision; gates must 24 / 24, figures 0, tbd 14,
  length ~3.9 p., decisions 2. Solution: 12 expectations, 2 done · 5 partial · 4 decision · 1 missing; must "in
  Requirements response…" (not blocking), tbd 8, decisions 4. Review flow on the requirements response: score C2 4/5
  (criterion → done), an expert edit dropping the FR-01 row and adding an unsourced figure → must 23 / 24 and figures
  1 → approve 409 (nothing saved), override without comment 409, override with comment → approved,
  `overriddenGates [must, figures]`; `return` → `needs_expert`; 400 for score 7, unknown criterion, unknown verdict;
  events logged. Solution approved without override (no blocking gate failing). Pilot case (DWH/BI), solution part
  re-drafted alone (no brief, no plan): 6 playbook expectations, 2 done · 4 decision; tbd 27, decisions 4, no blocking gate failing.
- **Impact:** new routes only; `POST /sections/{id}/approve` unchanged. W4 can show tiles, gate chips and the score by
  criterion; the judge (DR-06) fills `aiScore` / `aiRationale` / `aiLosingPoints` later.

## 2026-11-13 — W6: the annotated section editor (branch `dev/w6`; WS-02, WS-04, WS-06, WS-07)
- **Why:** product owner: "It must be clearly visible which section is being edited, what is in it and what is
  missing; parts of the section colour-highlighted where they have a problem or are missing; an intuitive GUI where the
  expert tunes the section." After F1 the state was spread over the header (stepper, gate chips), a tile grid and the
  text; the AI score showed "soon" although W5 had it; problems were not shown where they are in the text.
- **What:**
  - Backend [`Data/Annotations.cs`](../../src/NoClue.Api/Data/Annotations.cs) + `GET /sections/{id}/annotations`
    (deterministic): per paragraph a state (ok · partial · problem · changed), reasons and exact spans (`[TBD]`,
    unsourced figure + marker, requirement IDs with their row state, the AI judge's finding quotes), ghost blocks for
    open expectations without a paragraph and for paragraphs a proposal would add, a summary for the status panel
    (points by origin, gates, counts, last change, what the AI does now). Placeholders / figures are linked to the open
    question that most likely fills them. Rules in the README ("W6").
  - UI: status panel (content points by origin, AI score next to the expert's with stale / re-score, what blocks
    approval, the ONE next step for the acting persona, AI activity, last change, small stepper); the annotated text
    with state edges, highlights, ghost blocks and a mini-map; ONE action popover (answer the linked question in place,
    accept / reject a waiting proposal, ask the assistant to fix exactly this, upload, write a decision in); Improve
    with AI wired (live card, outcomes, the change as paragraph diffs, accept / reject, stop rule as a calm card);
    tables stay tables in every diff (WS-02); secondary tabs start collapsed (WS-04). The W4 expectation tiles, header
    score badges, big stepper and gate chips are gone (now in the panel / the text).
- **Verified:** `dotnet build`, `tsc -b`, `npm run build`. Own instance (DB `NoClue_W6`, API :5126, vite :5136), formal
  demo RFP (Moravia Logistics + Annex A): project created, RFP + annex uploaded, outline proposed, analysis (14 parts,
  AI scores stored). Solution part: 14 paragraphs (4 ok, 10 partial), 3 placeholders, 7 of 8 judge findings anchored,
  1 ghost (missing client item, 9 points, with its question). Requirements response: 35 requirement pills (31 / 59
  requirement points done), 14 `[TBD: confirm]` chips, 8 / 8 findings anchored, 2 ghosts (decision, to confirm).
  Headless Chrome as the section owner (Marek Jersák): the page, a popover on a `[TBD]` with the linked question's form,
  a popover on a requirement pill (SR-01, confirm form), Improve with AI (round 1: 3 fixed, 5 skipped, change #1 shown
  as paragraph diffs, 14 paragraphs violet; accepted; round 2: 1 fixed; accepted; third request → the stop rule "AI
  score 60 → 60 over the last two rounds" with 6 open points, shown as the calm card), an unsourced figure added by hand
  → the paragraph red, the Approval tile "1 block approval", its chip opens the "no source" popover; "Ask AI to fix
  this" answered in the popover (no patch: the assistant asked for the source); phone width 390.
- **Changed after looking at the screenshots:** no "new · first draft" chip on every paragraph on a first visit; the
  agent strip only while an agent works on answers (it repeated the panel's AI line; during an improve round it showed
  a wrong timer); "AI is improving…" instead of "scoring" during a round; the next step first on phones; long "last
  change" reasons truncated; the AI-suggestion source line in question forms no longer wraps into a narrow column; the
  assistant's reply in the popover rendered as markdown.
- **Impact:** new route only; `PatchCard` has an optional `diff`; the dev fixture has no annotations (plain text).
  Follow-ups in the roadmap (WS-10).
