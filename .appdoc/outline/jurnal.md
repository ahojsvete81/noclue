# Journal — outline

Newest first.

## 2026-11-13 — templates per tender type (OUT-07)
- **Why:** proposals of the same kind of tender share a shape (formal RFP: qualification, requirement matrix, price
  form; workshop invitation: slides along the agenda). A new project should start from that shape instead of the
  generic default, without overriding what the RFP prescribes or what the bid manager decides.
- **What:**
  - `OutlineTemplate` (table `OutlineTemplates`, parts as JSON), `TenderType` constants, `Project.TenderType` /
    `TemplateKey`, section origin `template`; table and columns added on startup.
  - 4 built-in templates in [`Seed/templates.json`](../../src/NoClue.Api/Seed/templates.json) (formal public RFP,
    private invitation with workshop, prequalification / RFI, framework agreement), synced on startup.
  - [`Templates`](../../src/NoClue.Api/Data/Templates.cs): project sections from a template, template from a project.
  - `POST /projects { templateKey }`; `OutlinePlanner` classifies the tender type and starts from the chosen or the
    matching template (precedence RFP → bid manager → template → generic default), records it in the plan;
    `propose { templateKey }` switches it; `GET /outline-templates`, `POST /projects/{id}/outline/template`,
    `DELETE /outline-templates/{key}`.
  - UI: template choice at project creation; "Template" block in the outline panel (used template, tender type,
    template for the next proposal, "Save as template").
- **Verified** (separate local instance and database, `NoClue_Out07`):
  - startup on an empty database and on a database without the new table / columns (dropped, re-created on start).
  - project created with the workshop template: 11 parts in template order (8 slides), origin `template`, 5 types
    excluded, status `none`, view shows the template; unknown template → 400.
  - formal demo RFP, automatic: classified `formal-rfp`, template "Formal public RFP" picked by the agent, 14 document
    parts in the RFP's §8.1 order, template titles where the RFP has none ("Qualification and eligibility"), page limit
    60, 24 requested items, 55 s.
  - formal demo RFP with the workshop template forced by the bid manager: still 15 document parts in the RFP's order,
    0 slides; notes say the RFP's prescribed written structure overrides the template. Re-proposed with "automatic":
    switched to "Formal public RFP", same 15 parts and titles kept, tender type stays `formal-rfp`.
  - DWH/BI pilot case, automatic: classified `invitation-workshop`, built-in workshop template, 13 parts (8 slides).
    Saved as template (13 parts, 8 slides, 28 client items, 8 time slots); a new project from it got 13 of 13 identical
    parts; a fresh copy of the pilot case with its files (automatic) picked the saved template over the built-in one.
  - delete: built-in → 400, saved → 204, again → 404.
  - API and web build (`tsc -b` clean); project creation and outline panel checked on headless Chrome screenshots.
- **Impact:** new table `OutlineTemplates`, new columns `Projects.TenderType`, `Projects.TemplateKey`; new seed file
  `Seed/templates.json`. Existing projects keep their outline; their next proposal gets the template layer.

## 2026-11-13 — outline coverage measured in the eval loop (OUT-08)
- **Why:** "every customer gets the structure they ask for" needs a number, per case and per change.
- **What:** [`EvalScorer.Outline`](../../src/NoClue.Api/Eval/EvalScorer.cs): requested parts of the case (types or
  title words) covered by included sections; included parts nobody asked for with size (≥ 150 words or ≥ 3 slides;
  `optionalTypes` allowed); over-budget parts. Without requested parts in the case the planner's own list is used
  (self-reported). Runs on every eval case ([drafting README](../drafting/README.md#evaluation-loop-dr-06)).
- **Verified:** formal demo RFP 11/11 requested parts, 1 unrequested part (annex register, ~0.4 p.); DWH/BI pilot case
  10/10, none unrequested; semi-synthetic variant 12/12, 1 unrequested of size (a 17-slide deck for the later shortlist
  presentation that the written offer did not ask for). Coverage is fine; the open problem is extra parts.
- **Impact:** none on behaviour; metric only.

## 2026-11-13 — output follows the outline: slides, pptx export, length budgets (OUT-06)
- **Why:** workshop-style tenders are presented, not read; formal RFPs set page limits. The export has to mirror the
  form each client asked for, and the size has to fit the client's limits.
- **What:**
  - `Section.OutputForm` (`document` | `slides`), `Section.BudgetPages / BudgetMinutes`, `Project.PageLimit` (columns
    added on startup). The outline agent sets form and budgets per part and the page limit of the written proposal;
    parts sharing one agenda slot split its minutes; no parts for breaks or client-led agenda items.
  - Drafter: slides parts are written as a markdown deck (`### slide`, ≤ 5 bullets or one small table, `> Notes:`),
    budget line in the task (`LENGTH BUDGET` / `TIME SLOT`).
  - [`Budget`](../../src/NoClue.Api/Data/Budget.cs): pages ≈ words / 400, max slides = minutes / 2, over-budget flag.
  - [`PptxExport`](../../src/NoClue.Api/Documents/PptxExport.cs) + `GET /projects/{id}/export.pptx` (slides parts);
    `export.docx` now holds the document parts (all parts when the project has none of that form).
  - Outline API/UI: form toggle and budget per part, size against budget, "Length" block with page limit and
    estimated written pages, "Download PPTX" on the board when a part is slides.
- **Verified** (separate local instance and database):
  - DWH/BI pilot case (workshop): 8 of 11 parts proposed as slides with agenda time slots, offer, company data and
    requirement answers as documents; drafted decks all within their slot (5/7 … 14/15 slides); PPTX of 78 slides
    opens in PowerPoint without repair, dividers, bullet slides, tables with "(cont.)" and notes footer checked on
    rendered slides; DOCX holds only the 3 document parts.
  - formal demo RFP: all 13 parts documents, page limit 60 taken from the RFP; draft ~23 pages; DOCX unchanged.
  - first proposal on the pilot copy made a "Pause" part and gave two parts the same 20-minute slot and one part the
    whole 180 minutes; after the prompt rules a fresh copy split the slots (20 → 10+5+5, 25 → 15+10, 20 → 12+8;
    125 vendor minutes + welcome, break and questions = 180) and left the break out.
  - PUT round trip: form switch, budgets, page limit, over-budget flag ("~3.1 pages, budget 2"), reset with 0.
  - API and web build (`tsc -b` clean); outline UI checked on headless Chrome screenshots.
- **Impact:** new columns `Sections.OutputForm`, `Sections.BudgetPages`, `Sections.BudgetMinutes`,
  `Projects.PageLimit`. Existing sections are `document` without budgets until the outline is re-proposed.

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
