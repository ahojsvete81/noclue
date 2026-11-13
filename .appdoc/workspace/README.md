# Section workspace — expert + AI collaboration (F1)

Status: **in development** (F1, 2026-11-13). This file is the agreed design and API contract for the parallel work
streams W1–W4; once they are merged it describes the current state.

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

### W4 — UI (as built)

Page `web/src/pages/SectionWorkspace.tsx`, parts in `web/src/components/workspace/`, client in `web/src/api/workspace.ts`.

**Tolerant client.** Every W1/W2 read answers `null` when the route is missing (404 / 405 / 501, or a non-JSON body
from the SPA fallback) and every field is defaulted, so each panel hides itself and the page works on a backend
without W1/W2/W3 (then the old readiness bar is shown in the header instead of the expectation tiles). W3 fields are
optional on `SectionQuestion` (`web/src/api/types.ts`); a question without `kind` is a text question.

**Main view** (`/sections/:id`)

- Header (`Header.tsx`): breadcrumb, title, status, owner, deadline, version; **AI score** badge (latest
  `scoreTrend` score, else the weighted criterion `aiScore` × 20; delta since the last visit; "soon" when W2 is there but
  no AI score yet), **Your score** badge (weighted expert scores × 20, or "n / m" while incomplete); Re-analyze;
  Improve with AI (disabled until the judge round); **Approve**. Stepper Brief → Draft → Fill gaps → Score → Approve
  derived in `common.tsx/deriveStep`: pending without text = Brief, drafting / no text = Draft, open questions or a
  failing blocking gate (without W2: missing items) = Fill gaps, unscored criteria = Score, else Approve; approved = all
  done; `failed` marks the current step red. Gate chips: ✓ teal ok, ✕ red blocking, ● amber attention.
- Approve: with W2 it is `PUT /review { verdict: 'approve' }`. Known failing blocking gates open the block panel at once;
  a 409 opens the same panel with the failing blocking gates from the answer (the server sends all gates, the client
  keeps `!ok && blocking`). "Approve with override" needs a comment and sends `override: true, comment`. Without W2 the
  old `POST /approve` with the readiness confirm is used.
- "Since your last visit" strip (`SinceStrip.tsx`, only with W1): AI / people counts with summaries on hover, score
  trend bars, "See what changed" → `?view=changes`. `POST /visit` runs once per page open per viewer (persona name);
  the first `previousVisitAt` of the browser session is kept in `sessionStorage` (`noclue.visit.<id>.<viewer>`) so a
  reload does not empty the strip; `GET /changes?since=<previousVisitAt>&viewer=`; a first visit (null) uses the
  epoch and is labelled "Your first visit".
- Content (`ContentView.tsx`): the text is split with the shared paragraph rule, ported 1:1 from `Data/Paragraphs.cs`
  (`paragraphs.ts`: headings are not paragraphs and only set `heading`, index counts paragraphs only, list / table one
  paragraph, fenced code one paragraph, `---` separates). Each paragraph renders on its own: thin violet / teal bar =
  who last changed it (`changes.current`), reason chip on hover or click (who, when, why, revision, word diff). Toggle
  "Show changes since last visit" (default on): paragraphs in `changes.paragraphs` get a strong violet (AI) / teal
  (people) border, reason chip, inline word diff for `changed`, "new" for `added`; runs of ≥ 2 untouched paragraphs
  without open points collapse to "N paragraphs unchanged, no open points · expand" (headings just above a shown
  paragraph stay visible). Removed paragraphs carry their OLD index, so they are listed apart in a "N removed" strip.
  Paragraphs with `[TBD …]` or with a non-done expectation get an amber border and chips ("waits for ②" when the
  expectation's question is among the persona's questions). Edit (markdown) and the Agent playbook tab are unchanged.
- Right column (first on phones): **"N things only you know"** (`OnlyYouKnow.tsx`): open questions of the acting
  persona (assignee = persona expert id, unassigned → section owner; the bid owner sees all), sorted by `points`, top 3
  shown, the rest under "N more questions". Forms by `kind`: `confirm` (suggestion in an editable field, Confirm /
  Answer), `choice` (option chips, "AI pick" mark, Other… free text, Send), `number` (value + unit → answer
  "`<value> <unit>`"), `upload` (drop zone → `POST /sections/{id}/files`, then answer "`uploaded: <file>`"), `text`
  fallback (also for confirm without suggestion / choice without options). AI suggestion source shown under the form.
  Footer "The rest AI handles itself: N proposals ready to review" opens the Proposals tab.
  **What the client expects** (`ExpectationTiles.tsx`): grid tiles, size by points (≥ 20 big, ≥ 12 wide), colour by
  state (teal done, amber partial, red missing, dashed amber decision); click → scroll to the paragraph, else the
  question, else by `action` (answer → All questions tab, upload → Materials, decide → Checklist, kb → Knowledge, ai →
  Assistant with a prefilled prompt). **Score by criterion** (`CriteriaScore.tsx`): 1–5 per criterion, ● AI marker,
  ◆ expert; click scores (`PUT /review` with all current scores), clicking the own score again clears it
  (`score: null`); "AI and you disagree" when they differ by ≥ 1; the criterion name expands the AI rationale and
  losing points. Only editable when the review route exists.
- Secondary tabs below the text (`Secondary.tsx`): Proposals (assistant and answer proposals), All questions (the
  existing question cards with history), Assistant (chat), Checklist, Materials, Owner — the previous cards, moved.
  Default tab: Proposals when something is proposed, else All questions when open, else Assistant.

**Changes view** (`?view=changes`, `ChangesView.tsx`): back link, period switch (last visit / 24 h / everything),
cards "AI did" / "People did" / "Score by round", timeline (newest first; dot = AI or initials; "because:" chip in
actor colour, amber for `check`, red for `patch-rejected`), "Waiting for your decision" with the proposed patches
(accept / reject as before), changed paragraphs with heading, reason chip, kind and revision, inline word diff.
Rejecting an applied change with a reason is F3. Without W1 the view says the history is not available.

**Dev fixture**: `?fixture=1` under `vite dev` only (`import.meta.env.DEV`) renders every panel from fictional,
contract-shaped data (`components/workspace/fixture.ts`, demo "City library services portal"); answering, scoring,
approving (incl. the 409 gate block and override) work in memory. Calls of the old cards (chat, patches) still go to
the real API and fail there.
