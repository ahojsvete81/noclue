# Journal — workspace

## 2026-11-13 — W1: section history, last visit, "what changed since"

**Why.** The section workspace (F1) must show who changed what and why, and "since my last visit" at one glance.
Until now a change of a section left only a free-text event; the content before it was lost.

**What.**
- `SectionRevision` (table `SectionRevisions`) and `SectionVisit` (table `SectionVisits`), created on startup for
  existing databases (`Seed.cs`, `IF OBJECT_ID`).
- `Data/SectionHistory.cs`: `Record` / `RecordPatchAsync`, called by the drafter (first draft, re-draft, reset for a new
  analysis), patch accept (actor AI, reason = summary + whose answers / chat) and the manual edit (the person);
  startup backfill (`before history was recorded`) and an on-read guard for content changed outside the history;
  visits; `BuildChangesAsync` (counts, summaries, timeline, paragraph diff with attribution, current attribution).
- `Data/Paragraphs.cs`: the shared paragraph splitter and the deterministic paragraph matcher.
- `Endpoints/HistoryEndpoints.cs`: `POST /sections/{id}/visit`, `GET /sections/{id}/changes`, `GET /sections/{id}/revisions`.
- Project delete also removes revisions and visits. `docs/api.md` rows.

**Verified.** Own instance (DB `NoClue_W1`, port 5121) on the formal demo RFP: project created, RFP + annex uploaded,
outline proposed, analysis (13 sections, each with a `first draft` revision). On "Understanding": visit as the project
manager, an answer by the solution architect, the reviewer's patch accepted, a manual edit; `GET /changes?viewer=`
returned AI 1 / people 3 events, the timeline with reasons ("edited by hand", "<patch summary> · from Marek's
answer" on the patch revision, the summary on the acceptance), two table paragraphs `changed` by the patch revision (actor AI) and one paragraph `added` by
the person. A following single re-draft was attributed to `re-draft with the new materials and answers` with changed /
added / removed paragraphs; an untouched paragraph kept the first-draft revision. Also checked: startup backfill
(revisions deleted → one `system` revision), the out-of-history guard (content changed in SQL → `changed outside the
history`), table creation on an existing database (table dropped → re-created on startup), 400 / 404 cases.

**Impact.** W2 can use `Paragraphs.Split` for `Expectation.paragraph`; W4 gets the change strip and change markers
from `/changes` (`current[]` by paragraph index, same split rule). `scoreTrend` stays empty until the judge exists.
A new code path that changes `Section.Content` should call `SectionHistory.Record`; otherwise the read guard records
it as `system`.
