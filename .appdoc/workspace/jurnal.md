# Journal — workspace

Newest first.

## 2026-11-13 — W2: expectations, gates, expert review (F1; branch `dev/w2`)
- **Why:** the expert needs one glance at what the evaluator expects of a section, what is still open and what blocks
  approval, and the final verdict must be theirs (AI score only advisory, from the judge of another branch).
- **What:**
  - New [`Data/Expectations.cs`](../../src/NoClue.Api/Data/Expectations.cs) (deterministic): `ExpectationsView` from the
    bid manager's instructions, the evaluation criteria the outline plan maps to the section, the checklist items
    (playbook / client) and, for the compliance-matrix holder, one expectation per brief requirement. Points normalised
    to 100 per section (item weight; criterion weight % / 10; MUST 1 / SHOULD 0.5 / COULD 0.25 per requirement row;
    instructions 2; largest-remainder rounding). State, action and paragraph rules in the README ("W2 — how it works").
  - Gates `must` (MUST answered / total from `ComplianceCheck.Summarize`, blocking for the matrix holder), `figures`
    (`[TBD: verify source]`, blocking), `tbd` (other placeholders), `length` (`Budget.Check`, blocking when over),
    `decisions` (open playbook decision items).
  - `SectionReview` (table `SectionReviews`, created on existing databases by `Seed`, deleted with the project) and
    [`Endpoints/WorkspaceEndpoints.cs`](../../src/NoClue.Api/Endpoints/WorkspaceEndpoints.cs):
    `GET /sections/{id}/expectations`, `GET` / `PUT /sections/{id}/review` (scores 1–5 merged by criterion, `approve`
    with gate check → 409 `{ message, gates }` unless `override` + `comment`, `return` → `needs_expert`, events).
  - `ComplianceCheck.Rows` (public, additive): per requirement the level, a `[TBD]` in the status cell, a `[TBD]`
    anywhere in the row. A requirement whose row says "Fully met" but has `[TBD: provide …]` in the how-we-meet-it
    column is `partial`, not `done` (seen in the demo: 14 of 35 rows).
  - `Data/ParagraphsW2.cs`: W2's copy of the paragraph rule until W1's `Data/Paragraphs.cs` is merged.
- **Verified:** build; own instance (DB `NoClue_W2`, port 5122), formal demo RFP (Moravia Logistics + Annex A),
  outline proposed, full analysis. Requirements response: 44 expectations (1 instruction, 1 criterion C2 25 %, 4
  playbook, 3 client items, 35 requirements), 24 done · 18 partial · 2 decision; gates must 24 / 24, figures 0, tbd 14,
  length ~3.9 p., decisions 2. Solution: 12 expectations, 2 done · 5 partial · 4 decision · 1 missing; must "in
  Requirements response…" (not blocking), tbd 8, decisions 4. Review flow on the requirements response: score C2 4/5
  (criterion → done), an expert edit dropping the FR-01 row and adding an unsourced figure → must 23 / 24 and figures
  1 → approve 409 (nothing saved), override without comment 409, override with comment → approved,
  `overriddenGates [must, figures]`; `return` → `needs_expert`; 400 for score 7, unknown criterion, unknown verdict;
  events logged. Solution approved without override (no blocking gate failing). Pilot case (DWH/BI), solution part
  re-drafted alone (no brief, no plan): 6 playbook expectations, 2 done · 4 decision; tbd 27, decisions 4, no blocking gate failing.
- **Impact:** new routes only; `POST /sections/{id}/approve` unchanged. W4 can show tiles, gate chips and the score by
  criterion; the judge (DR-06) fills `aiScore` / `aiRationale` / `aiLosingPoints` later.
