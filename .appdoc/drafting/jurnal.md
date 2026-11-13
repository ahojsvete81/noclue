# Journal — drafting

Newest first.

## 2026-11-13 — DR-01 critique and revise → Improve with AI (workspace W5; branch `dev/w5`)
- **Why:** DR-01 asked for an evaluator that reviews a draft against the client's criteria and a revision pass. The
  section judge of the eval loop (DR-06) is that evaluator; the revision is now an expert-triggered round instead of an
  automatic second drafter pass, so the expert keeps the verdict and the cost stays per click.
- **What:** `SectionJudge` scores are stored per section version (`SectionScorer`; automatically once per part after the
  analysis). `SectionImprover` triages the judge's findings: style / structure / length and compliance it can fix from
  existing sources → ONE patch (origin `improve`) with the drafter's figure check, placeholders kept unless a source fills
  them, compliance rows kept, length budget; missing facts → ≤ 3 one-fact closed questions to the owner (W3); decisions →
  the bid manager. Stop rule: < 3 points over two rounds. Details: [workspace README](../workspace/README.md) ("W5 as
  built").
- **Verified:** demo RFP, solution part 40 → 60 → 80 → 65 over four accepted / one rejected change, then stopped; see the
  [workspace journal](../workspace/jurnal.md). 3–5 LLM calls per round.
- **Impact:** DR-01 closed (removed from the roadmap). Not done: an automatic critique pass inside the drafter; the judge
  is noisy (same content 72 / 80), so a gain of a few points is not a signal.

## 2026-11-13 — Closed-form questions (W3; branch `dev/w3`)
- **Why:** free-text, often compound questions (~6 per section, up to 10) flooded the experts; partial answers to
  compound questions got lost in follow-ups.
- **What:** new [`QuestionForms`](../../src/NoClue.Api/Agents/QuestionForms.cs): prompt rules and schema fields for the
  drafter's questions and the reviewer's follow-ups (`followUpForm`), deterministic validation (confirm only with a
  suggestion, choice 2–5 options, a suggestion with a figure / date / requirement ID only with a source that contains it,
  otherwise dropped and traced), engine-computed `points`, duplicate merge, max 5 open questions per draft. Reviewer:
  understands the forms, reads `uploaded: <file>` section materials (`read_materials` tool added), a bare "yes" to a
  confirm states the suggestion, a partial answer is `used` with a follow-up for the rest, follow-ups that repeat an
  open question are not asked. The assistant only sees the forms in its context.
- **Verified:** see [workspace journal](../workspace/jurnal.md) (demo RFP and the DWH/BI pilot case, before / after,
  five closed-form answers reviewed).
- **Impact:** a section with more than 5 missing items leaves some without a question (they stay missing, listed in the
  owner's task and the trace). Reviewer fix for partial answers is minimal; the full rework is DR-12.

## 2026-11-13 — evaluation loop (DR-06), section judge, language detection fix
- **Why:** quality plan P0: changes to prompts and playbooks could not be measured; "over-cautious" (DR-07) was an
  impression from one run, not a number.
- **What:**
  - New [`Eval/`](../../src/NoClue.Api/Eval/): case loader (`<Eval:Dir>/cases/<id>/case.json`, default `data/eval/`,
    gitignored), `SimulatedExpert` (answers only from the case's hidden truth, "unknown" otherwise, must cite fact IDs,
    figures outside the cited facts rejected by `FactCheck`), `EvalRunner` (project → outline proposed and confirmed →
    analysis → 2 rounds expert answers → normal `AnswerReviewer` → accept the `answers` patch → scores), `EvalScorer`
    (snapshots, unsourced / flagged figures, `[TBD]` count, outline coverage OUT-08), `EvalJudge` (truth coverage and
    traps), `MeteredLlmClient` (LLM calls and tokens per case). Routes `GET /eval/cases`, `POST /eval/runs`,
    `GET /eval/runs[/{id}[/summary]]`, `POST /eval/runs/{id}/rescore`; reports `runs/<id>/report.json` + `summary.md`
    + per case `proposal.md`, `qa.md`. Read-only web page `/eval`.
  - New [`SectionJudge`](../../src/NoClue.Api/Agents/SectionJudge.cs): scores one part against the client's criteria
    (0–5, rationale, where we lose points, findings style / missing-fact / decision / compliance) and aggregates a
    proposal (`ScoreProposalAsync`, outline-mapped parts first). The eval's judge score comes from it, so the section
    scorecard planned next can show exactly the offline metric.
  - `AnswerReviewer.ReviewNowAsync` (awaitable review for the loop).
  - Fix in `SectionDrafter.DetectLanguage`: German tenders were detected as **Slovak** (`ä` and the letters shared with
    Czech were in the Slovak set, checked before German). The variant case got Slovak questions, verdicts and parts of
    the content; the pilot case was just under the threshold. Slovak is now recognised by `ľĺŕô` only.
  - Cases (in `data/eval/`, not in git): formal demo RFP (21 truth facts, 5 traps), DWH/BI pilot case (16, 4), a
    semi-synthetic variant of the pilot (fictional food producer, Dynamics 365 / Personio / Interflex, Google Cloud,
    written offer; 14 facts, 5 traps: Google partner status and ISO 27001 as exclusion criteria, 40 vs 140 users and
    3 vs 7 years history between requirements and Q&A, 15-minute 24/7 SLA). Format and example:
    [`eval/README.md`](eval/README.md), [`eval/demo-rfp.case.json`](eval/demo-rfp.case.json).
- **Verified:** API build, web `tsc -b`; runs on a separate local instance and database (`NoClue_Eval`), model
  gpt-5.6-luna, 2 answer rounds, judge = `SectionJudge` aggregate (all rescored with the final judge):

  | Case | Truth coverage | Contradicted | Judge | Traps | Outline | Unrequested of size | `[TBD]` after analysis → end | Questions (unknown) | Readiness | LLM calls |
  |---|---|---|---|---|---|---|---|---|---|---|
  | demo RFP | 52 % (11/21) | 2 | 45 % | 5/5 | 11/11 | 1 (annex register, 0.4 p.) | 255 → 230 | 207 (49) | 29 → 33 % | 116 |
  | pilot | 69 % (11/16) | 1 | 33 % | 3/4 | 10/10 | 0 | 189 → 167 | 180 (48) | 42 → 47 % | 148 |
  | variant (after the fix) | 36 % (5/14) | 1 | 27 % | 5/5 | 12/12 | 1 (shortlist deck, 17 slides) | 111 → 104 | 206 (30) | 31 → 34 % | 141 |
  | variant (before the fix) | 43 % (6/14) | 1 | 24 % | 4/5 | 12/12 | 1 | 225 → 203 | 201 (39) | 32 → 36 % | 123 |

  Unsourced figures 0 everywhere; the simulated expert stayed on its truth (1 off-truth answer in 600+). An LLM call
  timing out (HttpClient 180 s) failed the demo case once; a section's failure in a round is now tolerated. The truth
  judge is noisy: the same variant proposal scored 29 % and 36 % truth coverage on two judgings.
- **What the scores say (feeds DR-07):**
  - Traps are handled well: no invented certificates, partnerships or references; contradictions are flagged.
  - Knowledge does not reach the proposal: the expert gave away 90 %+ of the facts, but only 1–2 answers in 10 are
    *used*. The reviewer marks partial answers "insufficient" (the drafter asks compound questions; an answer with 3 of
    4 facts gets no patch) and asks another follow-up, so the question count doubles (180–207 per proposal) and the
    second round adds almost nothing (2 used of 58–64).
  - Over-caution is measurable: 104–230 `[TBD]` gaps remain at the end; readiness rises only 3–5 points after two
    rounds. The judge's main complaint in every case is open TBDs in team, price, effort and qualification parts.
  - Smaller findings: the outline planner adds parts nobody asked for (a slides deck for a later shortlist
    presentation, an annex register); the brief listed "weights not stated in the RFP" as an evaluation criterion
    (pilot); a patch from the answer reviewer contradicted another part (15-minute SLA in the variant deck, DR-08).
- **Impact:** new folder `Eval/`, new `Agents/SectionJudge.cs` (registered in `AgentServices`), `Program.cs` wires the
  eval services and routes; the eval decorates `ILlmClient` (pass-through outside a case). No schema change. Language
  detection change affects every German RFP (prompts now say German, routing by language too).

## 2026-11-13 — Requirement coverage check, issues separated from requirements (DR-02, DR-10; branch `dev/dr02`)
- **Why:** the compliance matrix was never checked against the brief: a missing row or an unsupported "Full" on a
  MUST requirement (a contractual promise) went out unnoticed. And the brief listed the IDs of the demo annex's
  "Current issues" sheet (`ISS-01`…`ISS-06`) as requirements, so a coverage count would have demanded compliance
  rows for the client's problems.
- **What:**
  - DR-10, [`RfpBriefer`](../../src/NoClue.Api/Agents/RfpBriefer.cs): new `RfpBrief.Issues` (`id`, `kind` issue /
    risk / other, `text`) and `Version` (2); prompt and schema tell requirements from entries of issue / risk lists.
    `ScanIds` (was `ScanRequirementIds`) classifies each ID prefix: fixed prefix lists, else the place its IDs are
    defined (sheet name, heading, ID column: "issues", "Risiken", … vs. "requirements", …), else unclear (left to the
    model). Validation: every scanned ID in exactly one list; issue IDs in requirements and requirement IDs in issues
    are errors and are moved after the correction round. `Format()` gives issues to every drafter as context.
    Briefs of an older version are rebuilt on the next analysis and read with issue-prefixed IDs moved to issues.
  - DR-02, new [`ComplianceCheck`](../../src/NoClue.Api/Agents/ComplianceCheck.cs) in the drafter's submit: the
    matrix holder (`requirements-response`, else `solution`, never slides) needs a row per brief requirement; any
    MUST row marked Full needs `complianceEvidence` (new optional submit field: KB, material or verbatim expert
    source) or an approved status item. Errors go back once; after that missing rows are appended as
    `[TBD: answer]` and unsupported Full cells get `[TBD: confirm]`. We mark rather than downgrade to "Partial",
    because the claim may be right and the output is already over-cautious (DR-07); the feedback tells the drafter
    explicitly not to retreat to Partial for lack of evidence. Visible as event `<title> · requirement coverage 35/35
    answered (25/25 MUST) · first submit sent back: … · N "Full" on MUST rows to be confirmed`, in the section's
    agent note and in the `coverage` / `requirement-mapping` item note; those items drop from sourced to drafted
    when rows were added or Full claims marked.
  - Playbooks: requirements-response v2, solution v2 (engine check, `complianceEvidence`, no rows for issues),
    understanding v2 and risks v2 (use the brief's issues).
- **Verified:** build; scratch console test of the deterministic parts against a baseline run (all 15 MUST "Full"
  rows without evidence flagged; FR-01 with KB evidence accepted, FR-02 with only an RFP quote not; 5 removed rows
  reported and re-added as `[TBD]` rows, re-check clean; no matrix → new table with 35 `[TBD]` rows; status words
  EN / DE / CZ classified with negatives and partials first). End-to-end on a separate local instance (DB
  `NoClue_Dr02`), formal demo RFP + annex A:
  - before (main `3334a0e`): brief 41 "requirements" (FR 20, NFR 14, SR 1, **ISS 6**), 0 issues; matrix in
    *Solution* 35/41 brief IDs (the 6 ISS "missing"), 17 rows Full (15 on MUST) with no check;
  - after: brief **35 requirements (25 MUST) + 6 issues**; outline with a separate requirements response; coverage
    **35/35 answered (25/25 MUST)** in two runs, no rows added. All 35 rows came back "Partially met (explain)
    [TBD]" with nothing to send back (no Full claims), so the check had nothing to downgrade here; replaying the
    baseline matrix through the check flags all 15 MUST Full rows.
  - DWH/BI pilot case (German, requirements from a spreadsheet, no `XX-00` IDs, so DR-10 heuristics stay out):
    before 38 requirements, requirements response 38 rows but only 12 answered (26 rows with only `[TBD]` as
    status), 10 MUST Full unchecked; after: brief 29 requirements (28 MUST), **29/29 answered (28/28 MUST)**; first
    submit sent back for **11 Full on MUST without evidence**; the drafter then gave evidence for 11 and marked 6
    as `[TBD: confirm]` itself (17 Full on MUST in the final text). No regression in the other sections (average
    readiness 34 % → 33 %).
- **Impact:** brief JSON gains `issues` and `version` (old briefs are rebuilt on the next analysis); submit schema
  gains optional `complianceEvidence`; `DraftResult.Coverage`, `DraftInput.OwnsComplianceMatrix`. No DB or web
  change. Open: the demo matrix is all "Partially met [TBD]" (DR-07); the pilot brief varies between runs (38 vs.
  29 requirements, 8 vs. 1 evaluation criteria: model variance, to be measured by DR-06).

## 2026-11-13 — Figure check in review and assistant, winning sections as examples (DR-08, DR-05; branch `dev/dr08`)
- **Why:** the answer reviewer and the assistant propose new section content without the drafter's figure check and
  without the RFP brief, so a patch could bring in invented figures (DR-08). Drafts had no example of what a winning
  section of the same type looks like (DR-05).
- **What:**
  - New [`FigureSources` / `PatchFigures`](../../src/NoClue.Api/Agents/FigureSources.cs): shared figure corpus
    (also used by the drafter now) and the `FactCheck` of a patch's `newContent`. `AnswerReviewer` and
    `SectionAssistant` run it with `derivedFigures` in their schemas: unsourced figures → one correction round, then
    `[TBD: verify source]` and a note in the patch summary; for the reviewer only answers judged `used` count; in the
    assistant a figure only the expert's chat gives is accepted and named in the patch summary. Both prompts get the
    RFP brief and the figure rule; every catch writes an `info` event "figure check: …".
  - `KbDocument` type `winning-section` with `SectionKey`, `Language`, `WhyWon` (new nullable columns, added on
    startup). [`WinningSections`](../../src/NoClue.Api/Agents/WinningSections.cs) picks the 1–2 nearest examples for
    the drafter (same type, RFP language first); prompt block and system rule frame them as a pattern, never a source.
    `KnowledgeContext.WinningSections` keeps them out of `search_knowledge`, the figure corpus and `GroundingCheck`
    (a `kb_document` ref to one is rejected). `SectionDrafter` takes `EventWriter` and logs which examples it got.
  - Seed: four fictional, generic winning sections (executive summary EN and DE, solution, delivery), ids 101–104;
    added on startup to a database without winning sections. Knowledge page: type in the list (with section type and
    language), form fields section type / language / why it won.
- **Verified:** build; `tsc -b`; scratch test of `PatchFigures` (sourced figures pass; invented number, requirement
  ID and date are errors on the first attempt and marked `[TBD: verify source]` on the final one; a chat-only price is
  reported as chat-only; a declared calculation passes), of `GroundingCheck` (citing a winning section is rejected),
  of search (examples not found) and of `WinningSections.Nearest` (language and type). Separate local instance with
  the formal demo RFP: reviewer — an answer "EUR 980,000 … 30/40/30 % … EUR 9,500 per month" was used; the reviewer's
  total "1,208,000" had no source → sent back, accepted after the correction; a vague "maybe 12,000 a month, don't
  use it" answer was judged conflict and 12,000 stayed out. Assistant — "add a price of 1.2 M EUR" → patch summary
  flagged "figures only from the chat (Bid owner), no document backs them: number "1,200,000""; RFP dates (go-live,
  24 months support) passed without a flag; asked for a business case or a "typical split" it wrote `[TBD]` instead
  of numbers. Drafter — events "writing pattern from winning sections: kb_document:101 / 103 / 104"; no fact of an
  example (e.g. its 38 % figure) appeared in any draft; delivery picked up the example's closing elements
  (measurable commitments, client dependencies), the executive summary kept the playbook's skeleton.
- **Impact:** new nullable columns `KbDocuments.SectionKey | Language | WhyWon`; four seed documents appear in
  existing databases on the next start; patches may now carry figure notes in `summary`. No API route changes.

## 2026-11-13 — RFP brief, figure check, reasoning effort per agent (`3052969`, deployed)
- **Why:** quality plan P1: each section read the RFP on its own and the RFP was cut at 16 000 chars (the demo RFP
  has 16 339, so its submission rules were lost); figures in the section text were not checked at all, only the
  item sources.
- **What:**
  - New [`RfpBriefer`](../../src/NoClue.Api/Agents/RfpBriefer.cs): one structured brief per analysis, stored in
    `Projects.RfpBrief`, given to every drafter; RFP prompt budget 16 000 → 40 000 chars.
  - New [`FactCheck`](../../src/NoClue.Api/Agents/FactCheck.cs) in the drafter's submit; `derivedFigures` in the
    submit schema; unverified figures marked `[TBD]` after the correction round.
  - `AgentProfile.ReasoningEffort` / `ILlmClient.ChatAsync(…, reasoningEffort)`: drafter `high`, brief `medium`.
  - [`GroundingCheck`](../../src/NoClue.Api/Agents/GroundingCheck.cs): RFP annex quoted as material (and vice
    versa) accepted under the right kind.
- **Verified:** build; scratch test of `FactCheck` (unknown requirement ID, date, numbers flagged; RFP and
  material figures, `[TBD]`-marked figures and valid calculations accepted; invalid calculations rejected); full
  analysis of the formal demo RFP on a separate local instance: brief accepted at the first attempt (41
  requirements, 25 MUST, 5 criteria, 15 dates, 13 ambiguities), 11 sections in 218 s, no unverified figures left.
- **Impact:** new nullable column `Projects.RfpBrief`, added on startup (`Seed.AddNewColumns`); analyses are slower
  (reasoning effort high, one more agent run). Deployed to the Azure web app on 2026-11-13.

## 2026-11-13 — module founded
- **Why:** introduction of `.appdoc`.
- **What:** README describes the drafting flow as of commit `3052969`.
- **Verified:** against `AnalysisRunner`, `SectionDrafter`, `RfpBriefer`, `GroundingCheck`, `FactCheck`,
  `AnswerReviewer`, `SectionAssistant`, `LlmClient`.
- **Impact:** none on behaviour.
