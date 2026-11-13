# Journal — workspace

## 2026-11-13 — W4 section workspace UI (branch dev/w4)

- New section page layout after the approved canvas (screens 1 and 2): header with stepper, AI / expert score badges,
  gate chips and Approve via `PUT /review` (409 → block panel with the failing blocking gates, override with a
  comment); "since your last visit" strip; content with per-paragraph change markers, reason chips, inline diffs and
  collapsed untouched paragraphs; right column "N things only you know" (closed forms by `kind`), expectation tiles,
  score by criterion; old cards moved to secondary tabs; changes view under `?view=changes`.
- `web/src/api/workspace.ts` tolerates missing routes (404 / 405 / 501 / non-JSON → null) so the branch merges before
  or after W1–W3; verified on a backend without them (panels hidden, readiness bar fallback).
- Aligned with the as-built W1/W2 details: paragraph rule ported 1:1 from `Data/Paragraphs.cs` (headings are not
  paragraphs), removed paragraphs listed apart (old index), visit kept per browser session, 409 gates filtered to
  failing blocking, `score: null` clears a score, AI score "soon" while the judge is missing.
- Dev fixture `?fixture=1` (dev only, fictional data) for screenshots of all panels.
- Open: "Improve with AI" waits for the judge round; reject-with-reason of applied changes and paragraph locks are F3;
  `GET /revisions` is not used yet.
