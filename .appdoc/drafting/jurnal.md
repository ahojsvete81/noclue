# Journal — drafting

Newest first.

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
