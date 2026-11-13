# Drafting — how sections are written and checked

Verified against the code on 2026-11-13 (DR-05 / DR-08, branch `dev/dr08` on `3334a0e`).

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
   passages for the playbook's signals, comparable past projects, up to two **winning sections** of the same type (see
   below), the RFP brief, and the RFP text (40 000 chars). Tools: `search_knowledge`, `read_rfp`,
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
     expert answers, sections it builds on, the expert's current content on re-drafts; never winning sections) or be a declared
     calculation over corpus numbers. Integers below 10 and anything marked `[TBD …]` are skipped. After the
     correction round, unverified figures get `**[TBD: ověřit zdroj]**` / `**[TBD: verify source]**`.
5. **Apply:** items, content, questions saved; on a re-draft approved and expert-sourced items are kept;
   questions routed (playbook contributors per item, else owner); readiness by
   [`Readiness`](../../src/NoClue.Api/Data/Readiness.cs) (weighted share of sourced + approved items, never by the
   model); tasks per section and person.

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
  quotes must be verbatim; "don't know" never sources an item. Gets the RFP brief.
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

## LLM

[`LlmClient`](../../src/NoClue.Api/Agents/LlmClient.cs): OpenAI-compatible chat completions with tool calls;
`reasoning_effort` per agent profile (`AgentProfile.ReasoningEffort`) or `Llm:ReasoningEffort`, dropped
automatically if the endpoint rejects it; retries on 429 / 5xx.

## Known limits

- Output is safe but over-cautious (see roadmap DR-07).
- Scanned PDFs have no text (no OCR).
- Keyword search only (no embeddings).
- No automated quality measurement yet (roadmap DR-06).
