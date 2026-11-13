# Journal — workspace

Newest first.

## 2026-11-13 — W3 closed-form questions (branch `dev/w3`)
- **Why:** experts were asked ~6 free-text questions per section (up to 10), often compound; they should answer only
  what only they know, with one click where possible, and see the most important first.
- **What:** `SectionQuestion` gets `kind` / `options` / `suggestion` / `suggestionSource` / `unit` / `points` exactly
  as in the contract (JSON column, no schema change). Drafter and reviewer follow-ups produce them; the engine
  validates the form, drops suggestions whose figure no source backs, computes points, merges duplicates and keeps at
  most 5 open questions per draft ([`QuestionForms`](../../src/NoClue.Api/Agents/QuestionForms.cs)). The reviewer
  reads confirm / choice / number / `uploaded: <file>` answers; a partial answer is used with a follow-up for the rest.
  Details: [drafting → Questions](../drafting/README.md#questions-closed-form-w3), [`docs/api.md`](../../docs/api.md).
- **Verified:** build; own instance (DB `NoClue_W3`). Demo RFP before (main) → after: 78 → 70 open questions,
  6.0 → 5.0 per section (max 10 → 5), all text → confirm 22, upload 15, choice 14, number 2, text 17; 2 suggestions
  dropped for lacking a source. DWH/BI pilot case: 78 → 69, 5.6 → 4.9 per section (max 10 → 5), text 28, upload 13,
  confirm 11, choice 9, number 8; 5 suggestions dropped, 1 question left for later. One confirm (suggestion text), one
  confirm ("yes"), one choice, one number and one upload answer on the demo: all `used`, each in a proposed patch with
  the item sourced from the answer (the upload from the file, cited as `material`), the upload answer with a closed-form
  follow-up for the part it did not cover.
- **Impact:** W4 can show the top 3 by `points` with closed inputs; old questions render as text with 0 points.
