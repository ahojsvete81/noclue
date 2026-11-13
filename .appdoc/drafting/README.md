# Drafting — how sections are written and checked

Verified against the code on 2026-11-13 (commit `3052969`).

## Flow of an analysis (`POST /projects/{id}/analyze`)

[`AnalysisRunner`](../../src/NoClue.Api/Agents/AnalysisRunner.cs), background, one DI scope per unit of work:

1. **Prepare:** project `analyzing`; every section reset (items from the checklist, content and questions cleared);
   owners assigned by the deterministic [`ExpertMatcher`](../../src/NoClue.Api/Agents/ExpertMatcher.cs) using the
   playbook's routing rules and per-project load; tasks deleted.
2. **RFP brief:** [`RfpBriefer`](../../src/NoClue.Api/Agents/RfpBriefer.cs) reads the RFP files (up to 60 000 chars
   in the prompt, `read_rfp` for the rest) and submits `submit_brief`: summary, client, objectives, scope,
   requirements (ID, priority, category, short text), evaluation criteria with weights, qualification criteria,
   dates, submission rules, commercial format, legal terms, constraints, ambiguities. Engine checks: every
   requirement ID appears in the RFP; every ID with a prefix used ≥ 3 times in the RFP (FR-, NFR-, …) is listed
   (missing ones are added from the RFP line after the correction round); weights sum to ~100 %. Stored as JSON in
   `Projects.RfpBrief` (+ `RfpBriefAt`); reused when newer than the RFP files and built from the same number of
   files. Failure is not fatal: sections are then drafted from the RFP text only.
3. **Drafting:** sections in dependency order (`dependsOn` + playbook `inputs.sections`), at most
   `Llm:MaxConcurrency` at a time, each by [`SectionDrafter`](../../src/NoClue.Api/Agents/SectionDrafter.cs)
   (reasoning effort `high`). Only sections included in the outline are drafted ([outline](../outline/README.md)).
   The task contains: the section's client-facing title, type, RFP reference and instructions (which override the
   playbook's structure), the other parts of the outline, inputs that are not part of this proposal, section config
   and checklist, owner and matched experts, the sections it builds on, uploaded materials, the playbook, RFP
   passages for the playbook's signals, comparable past projects, the RFP brief, and the RFP text (40 000 chars). Tools: `search_knowledge`, `read_rfp`,
   `get_section`, `read_materials`. Terminal tool `submit_section`: items with states and sources, markdown
   content, questions, optional `derivedFigures`.
4. **Checks on submit** (one correction round, then the result is applied with downgrades):
   - [`GroundingCheck`](../../src/NoClue.Api/Agents/GroundingCheck.cs): RFP / material quotes must be verbatim
     (an RFP annex quoted as material and vice versa is accepted under the right kind); KB refs must exist;
     `sourced` without a valid source → `drafted`; decision items sourced only by RFP quotes → `drafted`;
     every `missing` item needs a question.
   - [`FactCheck`](../../src/NoClue.Api/Agents/FactCheck.cs) (deterministic): numbers (incl. grouped thousands,
     decimal comma, "1,2 mil."), dates (ISO, `4. 12. 2026`, `4 December 2026`, month names CZ/EN/DE/PL) and
     requirement IDs in the content must occur in the corpus (RFP, materials, KB documents and projects, experts,
     expert answers, sections it builds on, the expert's current content on re-drafts) or be a declared
     calculation over corpus numbers. Integers below 10 and anything marked `[TBD …]` are skipped. After the
     correction round, unverified figures get `**[TBD: ověřit zdroj]**` / `**[TBD: verify source]**`.
5. **Apply:** items, content, questions saved; on a re-draft approved and expert-sourced items are kept;
   questions routed (playbook contributors per item, else owner); readiness by
   [`Readiness`](../../src/NoClue.Api/Data/Readiness.cs) (weighted share of sourced + approved items, never by the
   model); tasks per section and person.

## After the analysis

- **Answer review:** [`AnswerReviewer`](../../src/NoClue.Api/Agents/AnswerReviewer.cs) — debounced per section,
  verdict per answer (used / insufficient / conflict), follow-ups, one proposed patch (origin `answers`); expert
  quotes must be verbatim; "don't know" never sources an item. Does not yet use the RFP brief or `FactCheck`.
- **Workspace assistant:** [`SectionAssistant`](../../src/NoClue.Api/Agents/SectionAssistant.cs) — chat, proposes
  patches; nothing is applied without `POST /patches/{id}/accept`. Does not yet use the RFP brief or `FactCheck`.
- **Re-draft of one section:** `POST /sections/{id}/analyze` uses the stored brief (not rebuilt).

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
