# Journal — drafting

Newest first.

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
