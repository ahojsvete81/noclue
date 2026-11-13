# Drafting — how sections are written and checked

Verified against the code on 2026-11-13 (DR-02 / DR-10, DR-05 / DR-08 merged on main; W3 closed-form questions on `dev/w3`).

## Flow of an analysis (`POST /projects/{id}/analyze`)

[`AnalysisRunner`](../../src/NoClue.Api/Agents/AnalysisRunner.cs), background, one DI scope per unit of work:

1. **Prepare:** project `analyzing`; every section reset (items from the checklist, content and questions cleared);
   owners assigned by the deterministic [`ExpertMatcher`](../../src/NoClue.Api/Agents/ExpertMatcher.cs) using the
   playbook's routing rules and per-project load; tasks deleted.
2. **RFP brief:** [`RfpBriefer`](../../src/NoClue.Api/Agents/RfpBriefer.cs) reads the RFP files (up to 60 000 chars
   in the prompt, `read_rfp` for the rest) and submits `submit_brief`: summary, client, objectives, scope,
   requirements (ID, priority, category, short text), **issues** (entries of the client's issue / risk / problem
   lists: ID, kind issue / risk / other, text), evaluation criteria with weights, qualification criteria, dates,
   submission rules, commercial format, legal terms, constraints, ambiguities. Engine checks: every requirement and
   issue ID appears in the RFP; every ID with a prefix used ≥ 3 times in the RFP (FR-, NFR-, ISS-, …) is listed in
   exactly one of the two lists (missing ones are added from the RFP line after the correction round); weights sum
   to ~100 %. Requirement vs. issue is decided per prefix by `RfpBriefer.ScanIds`: fixed prefixes (ISS, RISK, PRB,
   … are issues; FR, NFR, REQ, SR, … are requirements), otherwise where the IDs key their rows (a sheet, heading or
   ID column named "issues", "risks", "Probleme", "rizika", … vs. "requirements", "Anforderungen", …); an ID filed
   in the wrong list is an error and is moved after the correction round. Prefixes the engine cannot classify are
   left to the model. Issues go to every drafter as context ("not requirements, no compliance row"). Stored as JSON
   in `Projects.RfpBrief` (+ `RfpBriefAt`, `version` 2); reused when newer than the RFP files, built from the same
   number of files and of the current version (an older brief is rebuilt; read in the meantime with issue-prefixed
   IDs moved to issues). Failure is not fatal: sections are then drafted from the RFP text only.
3. **Drafting:** sections in dependency order (`dependsOn` + playbook `inputs.sections`), at most
   `Llm:MaxConcurrency` at a time, each by [`SectionDrafter`](../../src/NoClue.Api/Agents/SectionDrafter.cs)
   (reasoning effort `high`). Only sections included in the outline are drafted ([outline](../outline/README.md)).
   The task contains: the section's client-facing title, type, RFP reference and instructions (which override the
   playbook's structure), the other parts of the outline, inputs that are not part of this proposal, section config
   and checklist, owner and matched experts, the sections it builds on, uploaded materials, the playbook, RFP
   passages for the playbook's signals, comparable past projects, up to two **winning sections** of the same type (see
   below), the RFP brief, and the RFP text (40 000 chars). Tools: `search_knowledge`, `read_rfp`,
   `get_section`, `read_materials`. Terminal tool `submit_section`: items with states and sources, markdown
   content, questions (closed form, see *Questions* below), optional `derivedFigures`.
4. **Checks on submit** (one correction round, then the result is applied with downgrades):
   - [`GroundingCheck`](../../src/NoClue.Api/Agents/GroundingCheck.cs): RFP / material quotes must be verbatim
     (an RFP annex quoted as material and vice versa is accepted under the right kind); KB refs must exist;
     `sourced` without a valid source → `drafted`; decision items sourced only by RFP quotes → `drafted`;
     every `missing` item needs a question (before the cap of 5, see *Questions*).
   - [`FactCheck`](../../src/NoClue.Api/Agents/FactCheck.cs) (deterministic): numbers (incl. grouped thousands,
     decimal comma, "1,2 mil."), dates (ISO, `4. 12. 2026`, `4 December 2026`, month names CZ/EN/DE/PL) and
     requirement IDs in the content must occur in the corpus (RFP, materials, KB documents and projects, experts,
     expert answers, sections it builds on, the expert's current content on re-drafts; never winning sections) or be a declared
     calculation over corpus numbers. Integers below 10 and anything marked `[TBD …]` are skipped. After the
     correction round, unverified figures get `**[TBD: ověřit zdroj]**` / `**[TBD: verify source]**`.
   - [`ComplianceCheck`](../../src/NoClue.Api/Agents/ComplianceCheck.cs) (deterministic, DR-02), when the brief has
     requirements: a compliance matrix is a markdown table with an ID column holding brief requirement IDs and a
     compliance / status column (Full / Partial / Alternative / Not offered and DE / CZ / PL equivalents). The section
     that **holds the matrix** (`requirements-response`; `solution` when the outline has no requirements response;
     never a part presented as slides) needs a row for every brief requirement: missing rows are errors, and after the
     correction round they are appended as `**[TBD: answer]**` rows (no matrix at all → a new table). In any matrix a
     MUST row marked **Full** needs `complianceEvidence` in the submit (`{id, sources}`; kb_document, kb_project,
     material or an expert answer quoted verbatim; RFP quotes only restate the requirement) or an expert approval of
     the `compliance-status` / `requirement-mapping` item (re-draft); otherwise it is an error, and after the
     correction round the cell gets `**[TBD: confirm]**` (Full with a `[TBD]` marker from the drafter counts as open,
     not as a claim). Rows for brief issues are an error (no correction applied). We mark instead of downgrading to
     "Partial" because the claim may well be right (DR-07: the output is already over-cautious); the marker keeps it
     visible to the architect, like an unverified figure. Result: `requirement coverage 38/41 answered (23/25 MUST)`
     (answered = a row with a stated level; a `[TBD]` note next to the level still counts), rows added, Full claims
     to be confirmed. The `coverage` / `requirement-mapping` item gets the count in its note and drops from `sourced`
     to `drafted` when rows had to be added; the status item drops to `drafted` when Full claims were marked.
5. **Apply:** items, content, questions saved; on a re-draft approved and expert-sourced items are kept;
   questions routed (playbook contributors per item, else owner); readiness by
   [`Readiness`](../../src/NoClue.Api/Data/Readiness.cs) (weighted share of sourced + approved items, never by the
   model); tasks per section and person. With a compliance matrix: event `<title> · requirement coverage …` and, for
   the matrix holder, `· 38/41 requirements answered` in the section's agent note.

## Questions (closed form, W3)

The expert is asked only what only they know, one fact or decision per question, in a form answerable with one click
([`QuestionForms`](../../src/NoClue.Api/Agents/QuestionForms.cs), shared by the drafter and the answer reviewer):

- **Kinds:** `confirm` (the AI's `suggestion`, "yes" = the suggestion), `choice` (2–5 `options`, optional suggested
  option), `number` (value with `unit`, optional suggested value), `upload` (the answer is a document: price sheet,
  estimate, CV, certificate), `text` only when nothing else fits. The prompt prefers closed forms.
- **Validation** (deterministic, on every submit): unknown kind → text; choice with < 2 options → text, > 5 → first 5;
  a choice suggestion must be one of the options; a number suggestion must contain a digit; a suggestion that contains
  a figure, date or requirement ID (detected by `FactCheck`) needs a `suggestionSource` that passes
  `GroundingCheck.CheckSource` (verbatim quote, existing KB ref, never a winning section) **and** whose text contains
  that figure; otherwise the suggestion is dropped, never invented; `confirm` left without a suggestion → text.
  Changes and drops go to the trace (`… · question suggestion dropped, no source for its figure: …`, `… · question
  form: …`) and ride along in a correction round that other errors trigger; they never force a round by themselves.
- **Points** (engine, not the model): share of the checklist weight of the item the question closes (what readiness
  gains) × (1 + weight of the evaluation criteria the outline maps to this section / 100) + 10 per MUST requirement of
  the brief named in the question or suggestion (max 20), capped at 100; no item → only the MUST part.
- **Noise limit:** duplicates (same item or none, ≥ 60 % of the words the same) are merged, keeping the higher points /
  closed form; at most 5 open questions per section from one draft, ordered by points (missing items first on a tie).
  So a section with more missing items than 5 leaves some without a question: they stay `missing`, are listed under
  "Missing:" in the owner's task, and the trace event `… · questions: 5 (confirm 2, choice 1, …) · points … · 1 left
  for later: …` names them; the next re-draft asks again.
- **Answers:** the route is unchanged. A bare "yes" to a confirm question states the suggestion (`QuestionForms.Statement`;
  quotable as the expert's answer); `uploaded: <file>` makes the reviewer read that section material (in the task, plus
  `read_materials`) and cite it as `material`; a used upload answer whose file is not among the section's materials is
  turned into `insufficient`.

## Winning sections (examples)

KB documents of type `winning-section` (fields `sectionKey`, `language`, `whyWon`) are sections of proposals we won.
[`WinningSections.Nearest`](../../src/NoClue.Api/Agents/WinningSections.cs) picks for the drafter at most two approved
examples of the same section type, only those in the RFP language when there are any (another language as a
fallback), ranked by keyword overlap with the section title, instructions and brief summary. The prompt frames them as a
pattern for structure and tone (order of arguments, headings, proof per claim, closing elements) inside what the
instructions and the playbook require, never a source; the trace gets an `info` event "writing pattern from winning
sections: kb_document:N …". A re-draft of one section also starts from the section's current content, so an example
changes the structure mainly on a first draft. They are kept apart in `KnowledgeContext.WinningSections`: not in
`search_knowledge`, not in the figure corpus (a figure copied from an example is flagged), and a `kb_document` ref to
one is rejected by `GroundingCheck`. Seed: four fictional, generic examples (executive summary EN and DE, solution,
delivery approach), added on startup to a database that has no winning sections yet.

## After the analysis

- **Answer review:** [`AnswerReviewer`](../../src/NoClue.Api/Agents/AnswerReviewer.cs) — debounced per section,
  verdict per answer (used / insufficient / conflict), follow-ups, one proposed patch (origin `answers`); expert
  quotes must be verbatim; "don't know" never sources an item. Gets the RFP brief and each question's form (confirm /
  choice / number / upload, see *Questions*). A partial answer is `used` for what it gives, with a follow-up for the
  rest only. Follow-ups carry a closed form (`followUpForm`, same validation and points) and are not asked when an open
  question already asks the same.
- **Workspace assistant:** [`SectionAssistant`](../../src/NoClue.Api/Agents/SectionAssistant.cs) — chat, proposes
  patches; nothing is applied without `POST /patches/{id}/accept`. Gets the RFP brief.
- **Figure check of proposed changes** ([`PatchFigures`](../../src/NoClue.Api/Agents/FigureSources.cs)): the
  drafter's `FactCheck` on the patch's `newContent`, with `derivedFigures` in both schemas. Sources
  ([`FigureSources`](../../src/NoClue.Api/Agents/FigureSources.cs)): RFP, materials, KB documents and projects,
  experts, the sections this one builds on, the current content, plus for the reviewer the answers judged `used` (an
  insufficient / conflict answer is no source) and for the assistant the section's usable answers. Unsourced figures:
  one correction round, then `**[TBD: verify source]**` in the patch content and a note in the patch summary. In the
  assistant, a figure that only the expert's chat messages contain is accepted but the patch summary says so
  ("figures only from the chat (author), no document backs them: …"). Every catch writes an `info` event
  "figure check: …".
- **Re-draft of one section:** `POST /sections/{id}/analyze` uses the stored brief (not rebuilt).
- **AI score and Improve with AI** (workspace W5, closes DR-01): every part is scored once by `SectionJudge` at the end
  of an analysis (stored per version); "Improve with AI" triages the judge's findings into ONE checked patch (origin
  `improve`), ≤ 3 one-fact questions and decisions for the bid manager — see
  [workspace README](../workspace/README.md) ("W5 as built").

## LLM

[`LlmClient`](../../src/NoClue.Api/Agents/LlmClient.cs): OpenAI-compatible chat completions with tool calls;
`reasoning_effort` per agent profile (`AgentProfile.ReasoningEffort`) or `Llm:ReasoningEffort`, dropped
automatically if the endpoint rejects it; retries on 429 / 5xx.

## Evaluation loop (DR-06)

Measures the whole flow end to end on cases with a hidden truth. Code: [`src/NoClue.Api/Eval/`](../../src/NoClue.Api/Eval/),
routes `POST /api/eval/runs`, `GET /api/eval/runs[/{id}[/summary]]`, `POST /api/eval/runs/{id}/rescore`, `GET /api/eval/cases` ([api](../../docs/api.md#evaluation-loop)).
Case format and how to run: [`eval/README.md`](eval/README.md).

- **Cases** live in `<Eval:Dir>/cases/<id>/case.json` (default `data/eval/`, gitignored; env `Eval__Dir`): tender files
  (paths or a `Seed/projects` folder), the **hidden truth** (facts the simulated expert knows), **traps**, the parts the
  client asks for, optional evaluation criteria.
- **Loop** ([`EvalRunner`](../../src/NoClue.Api/Eval/EvalRunner.cs), background, one run at a time, cases one after
  another or `parallel`): new project `[eval <run>] …` with the files → `OutlineService` proposes, the outline is
  confirmed as proposed → full analysis (`AnalysisRunner`, brief reused) → `Eval:Rounds` (default 2) rounds: for every
  included section with open questions the [`SimulatedExpert`](../../src/NoClue.Api/Eval/SimulatedExpert.cs) answers
  all of them from the truth only ("unknown" otherwise; it must cite fact IDs, and figures outside the cited facts are
  rejected by `FactCheck`), the answers are recorded like `POST …/answer`, the normal `AnswerReviewer` reviews them
  (`ReviewNowAsync`), the proposed `answers` patch is accepted like `POST /patches/{id}/accept`. Follow-ups are answered
  in the next round.
- **Scores** per case:
  - *truth coverage*: expected facts the judge finds in the final proposal (covered / contradicted / missing; also
    whether the expert ever gave the fact away);
  - *figures*: `unsourcedFigures` = numbers, dates and requirement IDs in the final content that no source backs (RFP,
    KB, expert answers; declared calculations of the drafter also land here, so read the examples), `flaggedFigures` =
    `[TBD: verify source]` markers of the drafter, `tbdMarkers` = all `[TBD` gaps (after the analysis → final);
  - *questions needed*: all questions asked (incl. follow-ups), unknown answers, open at the end;
  - *judge*: [`SectionJudge`](../../src/NoClue.Api/Agents/SectionJudge.cs) scores every included part against the
    client's evaluation criteria (case criteria, else the RFP brief's, ids C1..Cn; the outline's `coversCriteria` is a
    hint): per criterion `applicable`, 0–5, rationale, where we lose points, plus findings (style / missing-fact /
    decision / compliance, verbatim quote or none). `ScoreProposalAsync` aggregates per criterion (mean over the parts
    that contribute; 0 when none) and weights to 0–100. The same service is meant for the live section scorecard, so the
    offline metric is what the expert sees. [`EvalJudge`](../../src/NoClue.Api/Eval/EvalJudge.cs) (eval only) decides
    truth coverage and every trap pass / fail on the whole proposal;
  - *outline coverage* (OUT-08, [`EvalScorer.Outline`](../../src/NoClue.Api/Eval/EvalScorer.cs)): requested parts covered
    by an included section (type or title word), included parts nobody asked for with size (≥ 150 words or ≥ 3
    slides), over-budget parts;
  - readiness and item states after the analysis and at the end; LLM calls and tokens per case
    ([`MeteredLlmClient`](../../src/NoClue.Api/Eval/MeteredLlmClient.cs), async-local per case).
- **Report**: `runs/<id>/report.json`, `summary.md` (one table row per case + details), per case `proposal.md` and
  `qa.md`. `POST /api/eval/runs/{id}/rescore` re-scores a finished run from its projects (judge or scorer changes
  without paying for the loop again). Read-only page: `/eval` in the web app.

## Known limits

- Output is safe but over-cautious (see roadmap DR-07).
- Scanned PDFs have no text (no OCR).
- Keyword search only (no embeddings).
- Eval: the judge is the same model family as the writer; truths are hand-written; one run per case is noisy.
