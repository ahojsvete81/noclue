# `.appdoc` — development documentation

How NoClue works, what changed and why, what is planned. Written alongside the code and kept in git so the team,
other agents and the next session can read it. API contract stays in [`docs/api.md`](../docs/api.md).

## Modules

| Module | What it covers | Code |
|---|---|---|
| [`outline/`](outline/README.md) | which sections a proposal has, in what order and form; section types (library) vs. the project's outline; templates per tender type | `Seed/sections.json`, `Seed/templates.json`, `SectionConfig`, `OutlineTemplate`, `Section`, project creation, export |
| [`drafting/`](drafting/README.md) | how sections get written and checked: RFP brief, drafter, grounding and figure checks, answer review, assistant, readiness | `src/NoClue.Api/Agents/**`, `Data/Readiness.cs`, `Playbooks/**` |
| [`workspace/`](workspace/README.md) | the section workspace: expert + AI collaboration, expectations and gates, expert review, history and "since my last visit" (F1–F4) | `Data/SectionHistory.cs`, `Data/Expectations.cs`, `Endpoints/WorkspaceEndpoints.cs`, `web/src/pages/SectionWorkspace.tsx` |

Every module has `README.md` (how it works today, verified against the code), `jurnal.md` (change log, newest
first) and, when needed, `roadmap.md` (open items and decisions) and `tickets/<id>/` (analyses, incidents).

## Rules

- Each task that changes behaviour adds a `jurnal.md` entry: **Why / What / Verified / Impact**, dated `YYYY-MM-DD`.
- `README.md` describes the current state only; history goes to the journal.
- A finished roadmap item is removed from `roadmap.md` and recorded in `jurnal.md` with the date.
- No customer data from `data/` or `Seed/projects/` (both gitignored, real company material): refer to such cases
  generically ("the DWH/BI pilot case"), never quote them.
