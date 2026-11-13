# Journal — drafting

Newest first.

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
