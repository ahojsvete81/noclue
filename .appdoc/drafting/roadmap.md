# Roadmap — drafting quality

Open items of the quality plan (team document "NoClue – plán kvality výstupů", 2026-11-13). A finished item moves
to [jurnal.md](jurnal.md).

| ID | Priority | Item |
|---|---|---|
| DR-07 | P1 | **Over-cautious output** (run 2026-11-13 on the formal demo RFP): references left 55× `[TBD]` although approved KB references match "portal *or* integration platform"; solution marks nearly every requirement "Partially met". DR-02 run (same day): the requirements response marked all 35 rows "Partially met (explain) [TBD]" with no Full claim to check. Eval loop (DR-06, same day): 104–230 `[TBD]` left after two expert rounds, readiness +3–5 points only; the judge's main complaint is open TBDs in team, price, effort and qualification parts. Tune the references and solution playbooks; verify with the eval loop. |
| DR-12 | P0 | **Expert answers do not reach the proposal** (eval loop 2026-11-13): the simulated expert gave 90 %+ of the facts, but only 1–2 answers in 10 were marked "used". Compound questions get partial answers, the reviewer marks them "insufficient", asks another follow-up (180–207 questions per proposal) and makes no patch. Use partial answers (patch what is known, ask only for the rest); one fact per question (workspace W3 closed-form questions help). Verify with the eval loop. |
| DR-13 | P2 | `LlmClient`: calls hitting the 180 s HttpClient timeout are not retried (eval loop). |
| DR-01 | P1 | Critique and revise pass: an evaluator agent reviews the draft against the client's criteria and the playbook quality bar; the drafter revises once. |
| DR-03 | P2 | Fact sheet (price, duration, go-live, team, win themes, entity) approved once, taken over by all sections and checked; consistency pass over the whole proposal before export. |
| DR-04 | P2 | Stale sections: when a source section or the fact sheet changes, dependants are marked outdated and offered a re-draft. |
| DR-09 | P2 | OCR for scanned PDFs (Q&A documents are often scans). |
| DR-11 | P3 | Learning from expert edits (draft vs. approved diff → playbook proposals); style lint (filler phrases, client terminology, page limits). |
