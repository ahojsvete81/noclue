# Eval cases — format and how to run

The evaluation loop (roadmap DR-06, see [drafting README](../README.md#evaluation-loop-dr-06)) reads its cases from
`<Eval:Dir>/cases/<id>/case.json` and writes reports to `<Eval:Dir>/runs/<run id>/`.

- `Eval:Dir` (env `Eval__Dir`), default `<content root>/../../data/eval` = the repo's gitignored `data/eval/`.
  A git worktree has its own (empty) `data/`, so point `Eval__Dir` at the main checkout's `data/eval` when running
  from a worktree.
- Case data stays under `data/` (gitignored). Only this README and the example below are in git. The example is the
  formal demo RFP case; its files are the public demo files in `demo/rfp/`, so it contains no customer material.
- Cases of real tenders (`seedProject`) and their truths are never committed, printed or quoted.

## case.json

JSON with comments allowed. Example: [`demo-rfp.case.json`](demo-rfp.case.json).

| Field | Meaning |
|---|---|
| `id`, `name`, `description` | `id` defaults to the folder name. |
| `project` | `{ name, customer, deadline, ownerName }` of the eval project (name gets the prefix `[eval <run id>]`). |
| `files` | Tender files, uploaded as RFP files like a person would (text extraction of pdf, docx, xlsx, md, txt, csv). Paths relative to the case folder, absolute, or with `{repo}` (repo root), `{seed}` (`Seed/projects`), `{case}`. |
| `seedProject` | Folder under `src/NoClue.Api/Seed/projects`: all its tender files are used; empty `project` fields come from its `project.json`. |
| `outlineInstructions` | Optional bid-manager instructions for the outline proposal. |
| `truth[]` | `{ id, fact, expected = true, section? }`: what the simulated expert knows. Expected facts should end up in the proposal (truth coverage). `expected: false` = background the expert may use. Write facts as the bid team's knowledge: decisions, figures, names, positions — consistent with the company KB. |
| `traps[]` | `{ id, trap, pass }`: built-in traps (a figure that contradicts between documents, a requirement the KB cannot meet, a certificate we do not have…). The judge decides pass / fail against `pass`. |
| `requestedParts[]` | `{ part, types[], titleAny[] }`: what the client asks to receive (OUT-08). A part is covered by an included section of one of `types` (library keys, e.g. `commercial`) or whose title contains one of `titleAny`. Empty list = the outline agent's own requested parts are used (reported as self-reported). |
| `optionalTypes[]` | Section types that may be included although nobody asked for them (e.g. `executive-summary`). |
| `criteria[]` | `{ criterion, weightPct }` for the judge; empty = the evaluation criteria of the RFP brief. |

## Running

```sh
curl -X POST localhost:5080/api/eval/runs -H "Content-Type: application/json" -d '{"cases":["demo-rfp"],"parallel":false}'
curl localhost:5080/api/eval/runs                      # list with the key scores per case
curl localhost:5080/api/eval/runs/<id>                 # full report (also runs/<id>/report.json)
curl localhost:5080/api/eval/runs/<id>/summary         # markdown summary (also runs/<id>/summary.md)
curl -X POST localhost:5080/api/eval/runs/<id>/rescore # re-score a finished run (judge calls only)
```

Per case the run folder also holds `<case>/proposal.md` (the final proposal) and `<case>/qa.md` (every question, the
simulated answer with the facts it used, and the reviewer's verdict). The eval projects stay in the database
(`[eval <run id>] …`) so they can be opened in the app.

Settings (`Eval:*`): `Rounds` (2), `Concurrency` (3 sections reviewed at a time), `OutlineTimeoutMinutes` (15),
`AnalysisTimeoutMinutes` (60). A run costs about as much as one full analysis per case plus one expert call and one
review per section and round plus one truth judge call and one criteria judge call per part.
