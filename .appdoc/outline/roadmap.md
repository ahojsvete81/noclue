# Roadmap — configurable proposal outline

Goal: every customer gets the proposal structure *they* ask for. NoClue proposes an outline from the RFP, the bid
manager adjusts it (tick, reorder, rename, add custom parts, free-text instructions), and only then are sections
drafted. Typical parts and a default exist, but the default is a proposal, never a fixed template.

Three layers:

1. **Section library** (company KB): section *types* with playbook, base checklist, roles. How we write.
2. **Project outline**: the sections of *this* proposal, with the client's titles, order, scope, instructions,
   the RFP point they answer and the output form (document chapter, slide, spreadsheet, form). What we deliver.
3. **Outline proposal**: built from the RFP brief. Precedence: structure the RFP prescribes → bid manager's choice
   → template for the tender type → generic default.

OUT-01 to OUT-04 are done (2026-11-13, see [jurnal.md](jurnal.md) and [README.md](README.md)).

## Decisions

| ID | Question | Decision / proposal |
|---|---|---|
| OUT-D1 | Who confirms the outline? | Taken for now: anyone on the project board (no roles in the app); meant for the bid manager. |
| OUT-D2 | Propose automatically or on demand? | Taken: automatically on the first board visit after an RFP upload; "Propose again" any time. Drafting an unconfirmed outline asks first. |
| OUT-D3 | Several sections of the same type? | Taken: only `custom` repeats; a second solution part is a custom part. Open: is that enough? |
| OUT-D4 | Which output forms first? | Proposal: slides for workshop-style tenders next (OUT-06), spreadsheet forms after. |

## Phases

| ID | Phase | Scope | Done when |
|---|---|---|---|
| OUT-05 | RFP-specific checklist items | The planner adds checklist items per section from what the client explicitly asks for (e.g. "revenue of the last two years", "shareholder structure", "partner status per technology"), with weight and origin `rfp`. Readiness and questions to experts then follow the client's ask. | Readiness of a section drops when a client-requested item is missing; the question for it reaches the right expert. |
| OUT-06 | Output follows the outline | Export uses the outline's order, titles and forms: docx chapters; slides (pptx) when the tender is a workshop / presentation; spreadsheet when the RFP gives a commercial form. Page or time budgets from the RFP brief are checked. | Exports of both demo RFPs mirror the structure each client asked for. |
| OUT-07 | Templates per tender type | Saved outlines: formal public RFP, private invitation with workshop, prequalification / RFI, framework agreement. A template can be saved from a finished project. | A new project of a known type starts from its template instead of the generic default. |
| OUT-08 | Measured in the eval loop | Outline coverage (requested parts covered, nothing unrequested of size) becomes a metric of the evaluation loop ([drafting roadmap](../drafting/roadmap.md), DR-06). | The metric runs on every eval case. |

Order: OUT-05 → OUT-06 → OUT-07. OUT-08 as soon as the eval loop exists. Smaller follow-ups: OUT-09 drag and drop and
"what changed" when re-proposing; OUT-10 section owners can suggest outline changes.

## Risks

- **Dependencies between sections:** the executive summary reads commercial, the cover letter reads five sections.
  An excluded source section must be handled (other source, or an explicit gap), not silently ignored.
- **One fact, several places:** team, price and dates appear in several parts of different outlines. Facts should
  live once (fact sheet, drafting roadmap DR-03) and sections take them over.
- **One-per-type assumption** for standard types (see [README](README.md)); repeating a standard type would need
  ID-based links in dependencies, `get_section` and the answer reviewer.
- **Cost:** the planner adds one agent run per project; drafting fewer sections usually saves more.
