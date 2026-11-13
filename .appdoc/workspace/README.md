# Section workspace — expert + AI collaboration (F1)

Status: **in development** (F1, 2026-11-13). This file is the agreed design and API contract for the parallel work
streams W1–W4; once they are merged it describes the current state. **W1 (history), W2 (expectations, gates,
review) and W3 (closed-form questions) are implemented** (see the "as built" parts below); W4 (UI) and W5 (AI score,
Improve with AI) are in progress.

Visual design: Design canvas "NoClue – Section workspace" (3 screens: expert works on a section · what changed since my
last visit · attachment → facts → table).

## Principles

- **The expert has the final verdict.** The AI score is advisory and shown next to the expert's own score.
- **Do not flood the expert.** Process and state are shown visually (stepper, colour tiles, bars, diffs); text only on
  demand. The expert is asked only what only they know, in closed form where possible, at most 3 things at a time.
- **Collaboration is visible.** Every change says who made it (AI or a person) and why (which answer, attachment,
  check or critique finding). "Since my last visit" is one glance: counts, score trend, changed paragraphs.
- Colours: violet = AI, teal = people, amber = attention, red = missing / blocking.

## Phases

| Phase | Scope |
|---|---|
| **F1** | expectation map + gates, expert review with final verdict, AI score next to it (judge from DR-06), history and "since my last visit", closed-form questions, new workspace layout |
| F2 | attachments as data: fact cards with confirmation, tables inserted from cell ranges, computed figures, asking the attachments |
| F3 | paragraph collaboration: lock approved paragraphs, select → quick actions, comments → targeted patches, reject with reason |
| F4 | calibration and learning: AI vs. expert score gaps, rejection reasons → playbook proposals (DR-11) |

## F1 work streams

| Stream | Owner files (new unless noted) | Shared files touched |
|---|---|---|
| W1 history | `Data/SectionHistory.cs`, `Endpoints/HistoryEndpoints.cs` | `Entities.cs`, `NoClueDb.cs`, `Seed.cs`, every place that changes `Section.Content` / `Version` (`SectionEndpoints.cs`, `AnalysisRunner.cs`, patch accept) |
| W2 expectations, gates, review | `Data/Expectations.cs`, `Endpoints/WorkspaceEndpoints.cs` | `Entities.cs`, `NoClueDb.cs`, `Seed.cs`, `SectionEndpoints.cs` (approve) |
| W3 closed-form questions | — | `Entities.cs` (`SectionQuestion`), `SectionDrafter.cs`, `AnswerReviewer.cs`, `SectionAssistant.cs`, playbooks if needed |
| W4 workspace UI | `web/src/api/workspace.ts`, `web/src/components/workspace/**` | `web/src/pages/SectionWorkspace.tsx`, `web/src/api/types.ts` |

All new routes live under `/api` like the rest (see `docs/api.md`); JSON camelCase.

## API contract

### W2 — expectations, gates, criteria

`GET /sections/{id}/expectations` → `ExpectationsView`

```ts
ExpectationsView = { sectionId, expectations: Expectation[], gates: Gate[], criteria: CriterionView[] }

Expectation = {
  key: string,                 // stable: item key, "req:FR-07", "crit:C1", "instr"
  text: string,                // short, concrete ("SLA 99.5 % 08–18 h", "FR-07 MUST")
  origin: 'playbook' | 'client' | 'requirement' | 'criterion' | 'instruction',
  ref: string | null,          // RFP point / requirement id / criterion id
  points: number,              // relative importance within the section, all expectations sum to 100
  state: 'done' | 'partial' | 'missing' | 'decision',
  evidence: SourceRef[],
  paragraph: number | null,    // index of the paragraph that answers it (see Paragraphs below), when known
  action: 'answer' | 'upload' | 'kb' | 'decide' | 'ai' | null,   // next step to close the gap; null when done
  questionId: string | null,   // open question that closes it, if any
  itemKey: string | null       // underlying checklist item, if any
}

Gate = { key: 'must' | 'figures' | 'tbd' | 'length' | 'decisions', label: string, ok: boolean,
         value: string,         // "38 / 41", "2", "4.1 / 5 p."
         blocking: boolean }    // a blocking gate that is not ok prevents approval without override

CriterionView = { id: string, text: string, weightPct: number | null,
                  aiScore: number | null, aiRationale: string | null, aiLosingPoints: string[],   // null/[] until the judge exists
                  expertScore: number | null, expertComment: string | null }
```

Sources: section items (states, sources, weights; client items `rfp-N` / `user-N`), the requirement coverage of the
matrix holder (DR-02, `ComplianceCheck`), evaluation criteria the outline maps to this section
(`OutlinePlan.Sections[].CoversCriteria` + `RfpBrief.EvaluationCriteria` weights; without a plan: none), bid manager
instructions, `[TBD …]` markers, `Budget.Check`.

`GET /sections/{id}/review` → `SectionReviewView | null`
`PUT /sections/{id}/review` `{ author, scores?: { criterionId, score (1–5), comment? }[], verdict?: 'approve' | 'return', comment?, override?: boolean }` → `SectionReviewView`

```ts
SectionReviewView = { sectionId, author, scores: { criterionId, score, comment }[], verdict: 'approve' | 'return' | null,
                      comment: string | null, overriddenGates: string[], updatedAt }
```

- `verdict: 'approve'` sets the section `approved` when no blocking gate fails; otherwise 409
  `{ message, gates: Gate[] }` unless `override: true` with a `comment` (recorded in `overriddenGates`).
- `verdict: 'return'` sets the section back to `needs_expert` (or keeps it) and logs the comment.
- The existing `POST /sections/{id}/approve` keeps working unchanged.

#### W2 — how it works (implemented)

Code: [`Data/Expectations.cs`](../../src/NoClue.Api/Data/Expectations.cs) (deterministic, no LLM),
[`Endpoints/WorkspaceEndpoints.cs`](../../src/NoClue.Api/Endpoints/WorkspaceEndpoints.cs), `SectionReview` in
`Entities.cs` (table `SectionReviews`, one row per section, created by `Seed` on existing databases),
paragraph rule in `Data/Paragraphs.cs` (copy until W1's `Data/Paragraphs.cs` is merged), per-requirement rows from
`ComplianceCheck.Rows`.

- **Expectations**, in this order: `instr` (bid manager instructions, when present) → `crit:Cn` (criteria of the plan
  entry with `sectionId` = this section, else the entry of the same standard type) → checklist items (`rfp-N` /
  `user-N` = `client`, all others incl. `tpl-N` = `playbook`) → `req:<ID>` per brief requirement, only for the matrix
  holder (`AnalysisRunner.OwnsComplianceMatrix`).
- **Points**: raw weight per expectation, then `points = 100 · raw / Σ raw`, rounded to integers by largest remainder
  (sum exactly 100). Raw weights: item = its weight (1, mandatory client item 2, `coverage` 3); criterion =
  weight % / 10 (25 % → 2.5; min 0.5; 1 without a weight; not divided by the number of parts covering it);
  requirement row = MUST 1 · SHOULD 0.5 · COULD / other 0.25; instructions = 2.
- **State**: item `approved` / `sourced` → `done`; otherwise a playbook decision item (`decisionItems`) → `decision`;
  `drafted` → `partial`; `missing` → `missing`. Requirement: no row or `[TBD: answer]` / empty level → `missing`; a
  stated level with a `[TBD …]` marker in the status cell (`Full [TBD: confirm]`) or anywhere else in the row
  ("Fully met" + `[TBD: provide the certificate]` in the how-we-meet-it column) → `partial`; a stated level without
  markers → `done` (after the drafter's check an unmarked Full on a MUST row had evidence or an approved status item). Criterion: expert score
  ≥ 4 → `done`, 3 → `partial`, 1–2 → `missing`; unscored → `done` when the section is approved, `missing` without
  content, else `partial`. Instructions: `done` when approved, `missing` without content, else `partial`.
- **Action** (null when done): decision → `decide`; an open question on the item → `answer` + `questionId`; text /
  note naming a document of the bid (certificate, CV, form, declaration, signed letter, price sheet, DE / CZ
  equivalents) → `upload`; naming something the KB holds (reference, case study, past project, experience, method)
  → `kb`; otherwise `ai` (structure / style, or a re-draft asks what it lacks). Requirement: open question = one
  naming the ID, else one on the coverage item (missing) / status item (partial); `partial` with a marked status cell
  → `decide`; otherwise `answer` with that question, else `ai` (missing) / `decide` (partial). Criterion and
  instructions → `ai`.
- **Evidence / paragraph**: items carry their sources; the paragraph is the first one containing a source quote
  (≥ 12 chars, first 80 compared, whitespace and emphasis ignored). Requirements: sources of any item whose ref or
  quote names the ID; paragraph = the first one containing the ID (the matrix table).
- **Gates**: `must` = `MustAnswered / MustTotal` from `ComplianceCheck.Summarize` (answered = row with a stated level,
  a `[TBD]` note next to it still counts), blocking only for the matrix holder (other parts: ok, value
  `in <holder title>`; without brief requirements `–`); `figures` = count of `[TBD: verify source]` /
  `[TBD: ověřit zdroj]`, blocking; `tbd` = all other `[TBD …]` markers, not blocking; `length` = `Budget.Check`
  (`4.1 / 5 p.`, `~3.2 p.` without budget, `9 / 15 slides`), blocking only when over; `decisions` = expectations in
  state `decision`, not blocking.
- **Review**: `PUT` merges scores by criterion (only criteria of the section; `score: null` clears one). `approve`
  with failing blocking gates and no `override` + `comment` → 409 `{ message, gates }` with **all** gates and nothing
  saved; with override the failing keys go to `overriddenGates`. `return` clears `overriddenGates`, sets
  `needs_expert` (kept while drafting / pending). Events: scores, approval (naming overridden gates and the comment),
  return, comment. The expert's approval also marks the instructions and unscored criteria `done`.

### W1 — history, last visit, changes

Every change of `Section.Content` writes a `SectionRevision`:

```ts
SectionRevision = { id, sectionId, version, content, createdAt,
                    actorKind: 'ai' | 'person', actor: string,       // "AI" or the person's name
                    origin: 'draft' | 'answers' | 'assistant' | 'manual' | 'improve' | 'system',
                    reason: string | null,                           // one line: why (critique finding, "Petra's answer", …)
                    patchId: number | null, questionIds: string[] }
```

`POST /sections/{id}/visit` `{ viewer }` → `{ previousVisitAt: string | null }` (records now for this viewer; the viewer
is the persona name, no accounts).

`GET /sections/{id}/changes?since=<ISO>` (default: the viewer's previous visit via `&viewer=`) → `ChangesView`

```ts
ChangesView = {
  since: string | null, until: string,
  ai:     { changes: number, summary: string[] },     // e.g. "1 new paragraph", "2 style fixes"
  people: { changes: number, summary: string[] },     // e.g. "Petra answered 2 questions", "You approved 4.1"
  timeline: ChangeEvent[],                            // newest first
  paragraphs: ParagraphChange[],                      // diff between the content at `since` and now
  current: ParagraphAttribution[],                    // who last changed each paragraph of the current content
  scoreTrend: { at: string, score: number }[]         // AI section score history (empty until the judge exists)
}
ChangeEvent = { at, actorKind: 'ai' | 'person', actor, kind: 'revision' | 'answer' | 'approval' | 'review' | 'patch-rejected' | 'check',
                what: string, why: string | null, revisionId: number | null }
ParagraphChange = { index, heading: string | null, kind: 'added' | 'changed' | 'removed',
                    before: string | null, after: string | null, actorKind, actor, why: string | null, revisionId }
ParagraphAttribution = { index, heading: string | null, actorKind, actor, at, why: string | null, revisionId }
```

**Paragraphs**: the content split on blank lines; a markdown table or list is one paragraph; `heading` is the nearest
preceding `#…` heading text. Both W1 and W2 use one shared splitter (`Data/Paragraphs.cs`, owned by W1; W2 may copy
the same rule until merged).

#### W1 as built

- **Revisions** (`SectionRevisions` table, `Data/SectionHistory.cs`). `SectionHistory.Record(db, section, actorKind,
  actor, origin, reason, patchId?, questionIds?)` is called wherever `Content` / `Version` changes:
  - drafter (`AnalysisRunner`): actor `AI`, origin `draft`, reason `first draft` · `re-draft (new analysis)` ·
    `re-draft with the new materials and answers` (single re-draft); the reset at the start of a new analysis writes
    an empty `draft` revision `cleared for a new analysis` (only when the section had content);
  - accepted patch (`POST /patches/{id}/accept`, `SectionHistory.RecordPatchAsync`): actor `AI`, origin `answers` /
    `assistant`, reason = patch summary + `from Petra's answer` (names from the answered questions) or
    `asked by Jiří in chat`; `patchId`, `questionIds`. Who accepted it is `patch.decidedBy`, shown as a separate
    `approval` change event. An item-only patch still writes a revision (same content, new version);
  - manual edit (`PUT /sections/{id}/content`): actor = the author, origin `manual`, reason `edited by hand`.
- **Backfill**: on startup every section with content and no revision gets one (`origin = system`, reason
  `before history was recorded`, `createdAt` = the section's `updatedAt`). On every history read, content that differs
  from the last revision (a code path that does not record) gets a `system` revision `changed outside the history`,
  so the history always ends at the current content.
- **Visits** (`SectionVisits`, unique per section + viewer). `POST /visit` sets `lastSeenAt = now` and returns the
  previous value. `GET /changes?viewer=` without `since` uses the stored `lastSeenAt`, so the UI either reads the
  changes first and then posts the visit, or posts the visit first and passes `since = previousVisitAt`.
- **Changes**: timeline = revisions, answers (`answeredAt`; `why` = the reviewer's note), accepted (`approval`) and
  rejected (`patch-rejected`) patches by `decidedAt`, section / item approvals and `check` events (figure check,
  requirement coverage, grounding audit) from the section's `AgentEvents`; newest first; window `since < at ≤ until`.
  `ai.changes` / `people.changes` = number of timeline events of that side; summaries are grouped one-liners ("First
  draft", "1 change from answers", "2 changed paragraphs", "Marek answered 1 question", "You accepted 1 AI change";
  "You" when the actor is the `viewer`). `review` events come with W2. `scoreTrend` is always `[]` for now (no score
  table yet; the judge adds it).
- **Paragraph rule** (`Paragraphs.Split`, record `ContentParagraph { index, heading, text, kind }`, kind text · list ·
  table · code): heading lines are not paragraphs, they end the paragraph above and set `heading`; list items or table
  rows separated by blank lines stay one paragraph (same heading); a fenced code block is one paragraph; `---` acts
  as a blank line; a table row directly under text starts a new paragraph. `index` counts paragraphs only (0-based).
- **Attribution**: paragraphs of consecutive revisions are matched (`Paragraphs.Match`): equal text (whitespace
  normalised) first, then word-set similarity (Dice) ≥ 0.35 under the same heading or ≥ 0.6 across headings, best
  first, ties by position. A matched paragraph keeps its identity and is attributed to the last revision that changed
  its text. An empty revision in the middle (analysis reset) is skipped, so paragraphs that survive a re-draft keep
  their identity. The diff compares the revision at `since` (last one at or before it; none = empty content) with
  now: `added` / `changed` carry the index in the current content, `removed` the index in the content at `since` and
  the revision that removed it.
- Extra route (additive, not in the contract above): `GET /sections/{id}/revisions` → `SectionRevision[]` newest first.

### W3 — closed-form questions

`SectionQuestion` gains:

```ts
kind: 'text' | 'confirm' | 'choice' | 'number' | 'upload',   // default 'text'
options: string[],               // for 'choice'
suggestion: string | null,       // AI's proposed answer (confirm / number / choice), null when it has none
suggestionSource: SourceRef | null,   // where the suggestion comes from; a figure without a source is not suggested
unit: string | null,             // for 'number' ("%", "EUR / month", "MD")
points: number                   // impact on the section's score / readiness, used to show the top 3 first
```

Answering stays `POST /sections/{id}/questions/{qid}/answer { answer, author }`: confirm = the suggestion text,
choice = the chosen option (or free text for "other"), number = the value with unit, upload = the UI first uploads the
file to `/sections/{id}/files` and answers `"uploaded: <file name>"`. The answer reviewer handles all of them.

**State: implemented (W3, 2026-11-13).** Fields as above on `SectionQuestion` (JSON column `Sections.Questions`, so no
schema change; old rows read as `text` / 0 points). Produced by the drafter and by the answer reviewer's follow-ups
(`followUpForm`); the assistant creates no questions and only sees the forms. Validation, points, duplicate merge and
the cap of 5 open questions per draft are deterministic in
[`QuestionForms`](../../src/NoClue.Api/Agents/QuestionForms.cs); details in
[drafting → Questions](../drafting/README.md#questions-closed-form-w3). Extras beyond the contract: a bare "yes" also
confirms a `confirm` suggestion; `points` is 0–100.

### W4 — UI

Follows the canvas: header (title, owner, stepper Brief → Draft → Fill gaps → Score → Approve, AI score, expert
score, Improve with AI (disabled until F1 has the judge round), Approve with gates), gate chips, "since your last
visit" strip → changes view, content with change markers (violet AI / teal people, reason chip, diff toggle),
right column: "N things only you know" (top 3 open questions for the acting persona, closed forms),
expectation tiles (size = points, colour = state), score by criterion (AI dot, expert clicks 1–5). Existing cards
(chat, materials, checklist, owner, playbook, answer proposals) stay reachable but secondary. Every new panel hides
itself when its endpoint answers 404, so the UI can merge before the backends.
