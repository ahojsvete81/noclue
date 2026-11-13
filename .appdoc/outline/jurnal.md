# Journal — outline

Newest first.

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
