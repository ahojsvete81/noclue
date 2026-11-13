# Outline — how the structure of a proposal is defined

Verified against the code on 2026-11-13. API: [docs/api.md](../../docs/api.md), section "Outline".

Every customer gets the proposal structure they ask for. NoClue proposes an outline from the RFP; the bid manager
ticks, reorders, renames, adds custom parts or gives instructions, and confirms. Only included sections are drafted
and exported.

## Section library (types)

- [`Seed/sections.json`](../../src/NoClue.Api/Seed/sections.json) → `SectionConfig` (key = primary key). 17 types:
  cover letter, executive summary, company profile & qualification, understanding, solution, requirements response,
  delivery, enablement & handover, operations / support / SLA, team, references, commercial, assumptions, risks,
  legal, demo scenario, custom part. Each has `summary` (one line for the outline UI), `defaultIncluded` (part of the
  generic default), a checklist, owner role, KB tags, `dependsOn`, and a playbook
  [`Playbooks/<key>.md`](../../src/NoClue.Api/Playbooks/README.md).
- On startup [`Seed.SyncSectionTypesAsync`](../../src/NoClue.Api/Data/Seed.cs) inserts types added to the seed
  later and updates `order`, `defaultIncluded` and an empty `summary` of existing types; content edited in the app
  stays.

## Project outline

- [`Section`](../../src/NoClue.Api/Data/Entities.cs) fields: `Included`, `Title` (client-facing), `Instructions`,
  `Origin` (`default` | `rfp` | `user`), `RfpRef`, `OutlineReason`. `Project.OutlineStatus`: `none` → `planning` →
  `proposed` → `confirmed`; `Project.OutlineInstructions`; `Project.OutlinePlan` (JSON: requested parts and notes).
- [`Outline`](../../src/NoClue.Api/Data/Outline.cs): `NewSection`, `Renumber` (included 1..n, cover letter "–",
  excluded none), `EnsureTypesAsync` (adds a not-included section for each library type a project lacks — so older
  projects get new types without changing their structure).
- Project creation ([`ProjectEndpoints`](../../src/NoClue.Api/Endpoints/ProjectEndpoints.cs)): one section per
  standard type, `Included = defaultIncluded`.
- **One section per standard type, several `custom`.** Lookups by `ConfigKey` stay valid for standard types; the
  analysis gives custom sections their own unit key (`custom#<id>`), and they are never a dependency.

## Proposing and editing

- [`OutlineService`](../../src/NoClue.Api/Agents/OutlineService.cs) (background, one run per project): RFP brief
  (`AnalysisRunner.BuildBriefAsync`, reused when newer than the RFP files and built from the same number of files) →
  [`OutlinePlanner`](../../src/NoClue.Api/Agents/OutlinePlanner.cs) → apply. On failure the previous status returns.
- `OutlinePlanner` (reasoning effort medium, tool `read_rfp`, terminal `submit_outline`): gets the library, the
  evaluation criteria as C1..Cn, parts already edited by a person, the bid manager's instructions, the brief and the
  RFP text (30 000 chars). Engine checks: types exist; a standard type at most once; custom parts have instructions;
  every part has a reason; every evaluation criterion is covered; every requested part maps to a part or has a note.
- Apply: planned parts included in plan order with title, reason, RFP ref and instructions (a person's title and
  instructions win); other sections excluded (empty custom ones deleted).
- Manual edit `PUT /projects/{id}/outline` (`OutlineService.ApplyEditAsync`): the list is the order; new rows create
  sections; changed rows get origin `user`; open tasks of excluded sections are closed; `confirm` sets `confirmed`.

## Client-specific checklist items (OUT-05)

- `Section.ExtraChecklist`: what this client explicitly asks to see in the part, on top of the type's checklist; keys
  `rfp-N` (from the outline agent) and `user-N` (added by a person); weight 2 = mandatory / pass-fail.
- The outline agent proposes up to 6 per part (it sees each type's standard checklist so it does not repeat it).
  [`Outline.MergeItems`](../../src/NoClue.Api/Data/Outline.cs): an unchanged text keeps its key; new texts get the next
  free key. [`Outline.SyncItems`](../../src/NoClue.Api/Data/Outline.cs) keeps an item's state only when key **and**
  text are unchanged, so a re-worded request starts as missing.
- Items join the section at once (apply of a plan, `PUT` with `checklist`), readiness is recomputed — a request the
  section does not answer yet lowers readiness immediately. `Outline.EffectiveChecklist` / `WithChecklist` give the
  analysis and the drafter the type's checklist plus these items; the drafter answers each visibly and asks the expert
  for missing ones.

## Stability of re-proposals

The agent gets the current outline (parts, titles, RFP references, items) and keeps it unless the bid manager's
instructions or RFP content it misses require a change; it says what it changed in `notes`. Parts a person excluded
stay excluded (requested parts they would cover are marked "excluded by the bid manager"); parts a person added stay.

## Effects on drafting and export

- [`AnalysisRunner`](../../src/NoClue.Api/Agents/AnalysisRunner.cs) resets, routes and drafts only included sections;
  readiness averages and owners count only those.
- The drafter's task contains the section's title, type, RFP reference, reason and **instructions** (they override the
  playbook's structure and length), the other parts of the outline (do not duplicate them) and the inputs that are
  not part of this proposal (never refer the reader to a missing part).
- Export (`/projects/{id}/export.docx`) contains included sections only, in outline order with the client's titles.

## UI

[`OutlinePanel`](../../web/src/components/OutlinePanel.tsx) on the project board
([`ProjectBoard`](../../web/src/pages/ProjectBoard.tsx)): proposes automatically on the first visit when an RFP is
uploaded and nothing is decided yet; parts with checkbox, editable title, type, origin, RFP reference, reason,
instructions and the client checklist (pencil; one item per line, `!` = mandatory; "+N client items" in the
row), move up / down, delete for empty custom parts; "Add part" from the library or custom;
"Not in this proposal" list; right column "What the RFP asks for" with the covering part; outline instructions and
"Propose again"; Save / Confirm. The section table shows included sections only. API client:
[`api/outline.ts`](../../web/src/api/outline.ts).

## Limits

- Output form is docx only (no slides or spreadsheets yet, OUT-06).
- Reordering is by buttons, not drag and drop.

Roadmap: [roadmap.md](roadmap.md).
