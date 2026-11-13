# Journal — outline

Newest first.

## 2026-11-13 — client-specific checklist items, stable re-proposals (OUT-05)
- **Why:** readiness and questions should measure what *this* client asks for, not only generic items per type; a
  re-proposal must not throw away the bid manager's decisions or the experts' progress.
- **What:** `Section.ExtraChecklist` (column `Sections.ExtraChecklist`); outline agent proposes items per part;
  `Outline.MergeItems / SyncItems / EffectiveChecklist / WithChecklist`; analysis and drafter use the effective
  checklist; `PUT /projects/{id}/outline` rows accept `checklist`; outline UI edits items. Re-proposals get the current
  outline and keep it; person-excluded parts stay excluded, person-added parts stay; the `!` weight marker is stripped
  from item texts.
- **Verified** (DWH/BI pilot copy, local test instance): items specific and in German (e.g. revenue 2024/2025 and
  shareholder structure, partner status per technology, 99.5 % availability 8–18 h); a person's added item lowered the
  section's readiness 22 % → 9 %; re-proposal kept the excluded legal and cover letter parts out; re-draft of the
  company profile rated the client items (2 sourced, 5 missing) and asked for exactly those; two re-proposals in a row:
  12/12 parts, order and titles unchanged, 11/12 item lists unchanged, no item with unchanged text lost its state.
- **Impact:** new column `Sections.ExtraChecklist` (added on startup).

## 2026-11-13 — configurable outline: library, model, outline agent, outline step (OUT-01 to OUT-04)
- **Why:** agreed direction: each customer gets the structure they ask for; the default is a proposal, not a template.
- **What:**
  - Library: 6 new types with playbooks — `company-profile`, `requirements-response`, `enablement`, `operations`,
    `demo`, `custom`; all types got `summary` and `defaultIncluded` ([`sections.json`](../../src/NoClue.Api/Seed/sections.json));
    `Seed.SyncSectionTypesAsync` brings new types into existing databases.
  - Model: `Section.Included / Instructions / Origin / RfpRef / OutlineReason`; `Project.OutlineStatus /
    OutlineInstructions / OutlinePlan / RfpBriefAt`; [`Outline`](../../src/NoClue.Api/Data/Outline.cs) helpers.
    Project creation follows `defaultIncluded`; the analysis drafts only included sections (custom sections get their
    own unit key) and reuses a fresh RFP brief.
  - [`OutlinePlanner`](../../src/NoClue.Api/Agents/OutlinePlanner.cs) + [`OutlineService`](../../src/NoClue.Api/Agents/OutlineService.cs)
    + routes `GET/PUT /projects/{id}/outline`, `POST /projects/{id}/outline/propose`.
  - Drafter: client title, RFP reference, instructions, the rest of the outline and missing inputs in the task.
  - UI: [`OutlinePanel`](../../web/src/components/OutlinePanel.tsx) on the project board; the section table shows
    included sections only; export only included sections.
- **Verified:** API and web build (`tsc -b` clean). On a separate local instance:
  - formal demo RFP (English): outline follows the RFP's mandatory chapter order, adds qualification (ISO
    certificates, turnover) and the requirement matrix as own parts, leaves out enablement, operations and demo; all
    26 requested items mapped;
  - DWH/BI pilot case (German, workshop): outline in German along the workshop agenda with time slots, includes demo,
    enablement, operations / SLA and company data, leaves out cover letter, understanding and risks; 19 requested
    items mapped;
  - manual edit: custom part added, legal excluded, confirmed; invalid custom part without instructions → 400;
  - analysis of the confirmed 13-part outline: only those drafted (128 s, brief reused), excluded sections untouched,
    custom part and demo follow their instructions.
  - UI checked on a headless browser screenshot.
- **Impact:** new columns on `Projects`, `Sections`, `SectionConfigs` (added on startup); new section types inserted
  on startup. Existing projects keep their 11 sections; new types appear as "not in this proposal".

## 2026-11-13 — module founded, configurable outline agreed as direction
- **Why:** the team agreed that different customers need different proposals with different scope; the fixed
  11-section structure does not match how RFPs are scored (the formal demo RFP prescribes a PDF + commercial
  spreadsheet with weighted criteria; the DWH/BI pilot case asks for a company data package, a workshop along a
  fixed agenda and an indicative offer).
- **What:** [README.md](README.md) describes today's fixed structure; [roadmap.md](roadmap.md) holds the plan
  (library of section types → project outline → outline proposal from the RFP brief) and the open decisions.
- **Verified:** README checked against `ProjectEndpoints`, `AnalysisRunner.PrepareAsync`, `SectionConfig`, `Section`.
- **Impact:** none on behaviour.
