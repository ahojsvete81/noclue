# Roadmap — drafting quality

Open items of the quality plan (team document "NoClue – plán kvality výstupů", 2026-11-13). A finished item moves
to [jurnal.md](jurnal.md).

| ID | Priority | Item |
|---|---|---|
| DR-06 | P0 | **Evaluation loop.** Cases: the formal demo RFP, the DWH/BI pilot case (gitignored), 2–4 public DWH/BI tenders, 4–5 semi-synthetic variants of the pilot case (fictional companies, other source systems and stacks, built-in traps). Per case a hidden truth (facts for a simulated expert, built from the company KB). Loop: analyze → simulated expert answers open questions from the truth only → accept patches → score. Scores: truth coverage, invented figures, questions needed, judge score against the client's criteria, outline coverage (OUT-08). Case data under `data/` only. |
| DR-07 | P1 | **Over-cautious output** (run 2026-11-13 on the formal demo RFP): references left 55× `[TBD]` although approved KB references match "portal *or* integration platform"; solution marks nearly every requirement "Partially met". Tune the references and solution playbooks; verify with DR-06. |
| DR-01 | P1 | Critique and revise pass: an evaluator agent reviews the draft against the client's criteria and the playbook quality bar; the drafter revises once. |
| DR-02 | P1 | Requirement coverage check: engine compares brief requirement IDs with the compliance matrix rows; missing IDs are errors; "Full" on a MUST without a source or confirmation is downgraded. |
| DR-05 | P1 | Winning sections as examples: KB document type `winning-section`, 1–2 nearest given to the drafter as a pattern for structure and tone, never as a fact source. |
| DR-08 | P1 | Use the RFP brief and `FactCheck` also in the answer reviewer and the assistant (their patches can introduce figures). |
| DR-03 | P2 | Fact sheet (price, duration, go-live, team, win themes, entity) approved once, taken over by all sections and checked; consistency pass over the whole proposal before export. |
| DR-04 | P2 | Stale sections: when a source section or the fact sheet changes, dependants are marked outdated and offered a re-draft. |
| DR-09 | P2 | OCR for scanned PDFs (Q&A documents are often scans). |
| DR-10 | P2 | Brief: tell requirements from issue / risk lists in annexes (IDs like `ISS-01` are listed as requirements today). |
| DR-11 | P3 | Learning from expert edits (draft vs. approved diff → playbook proposals); style lint (filler phrases, client terminology, page limits). |
