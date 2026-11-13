# Roadmap — section workspace

Phases F1–F4 are described in [README.md](README.md). A finished item moves to [jurnal.md](jurnal.md).

| ID | Priority | Item |
|---|---|---|
| WS-08 | P1 | AI judge noise (same content 80 vs. 72; parts on one criterion move in steps of 20): the improve stop rule (< 3 points over two rounds) is below the noise. Average 2 judgings or use per-criterion deltas; show the score as a band, not a point. |
| WS-09 | P1 | Improve round asks no questions when the drafter already holds 5 open ones: let it replace lower-points questions. |
| WS-03 | P1 | Near-duplicate questions survive the merge (integration check: "Which region decision …" and "Which production and disaster-recovery region pair …" both open in the solution section); compare by item + meaning, not only word overlap. |
| WS-05 | P2 | Expectations: requirement rows with "Fully met" and a `[TBD]` in another column count as answered for the MUST gate but partial in the map; align the gate with the map. Item paragraphs rarely resolve because their sources are RFP quotes; resolve by the item's own keywords too. |
| WS-10 | P2 | Annotated text follow-ups (W6): paragraph popover "Ask AI to fix" goes through the assistant chat (one LLM call, may take 20–60 s); a targeted improve of one paragraph would be faster. Answer proposals (`AnswerProposalsCard`) still show the whole-text word diff. Placeholder → question linking is word overlap only (many `[TBD]` stay unlinked). A large Improve change turns most paragraphs violet and hides their amber state until it is decided. |
| F2 | — | Attachments as data (fact cards, tables from cell ranges, computed figures, ask the attachments). |
| F3 | — | Paragraph collaboration (locks, quick actions, comments, reject with reason). |
| F4 | — | Calibration and learning (AI vs. expert gaps, rejection reasons → playbook proposals). |
