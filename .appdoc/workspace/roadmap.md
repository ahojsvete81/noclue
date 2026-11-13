# Roadmap — section workspace

Phases F1–F4 are described in [README.md](README.md). A finished item moves to [jurnal.md](jurnal.md).

| ID | Priority | Item |
|---|---|---|
| WS-06 | P0 | **Section status panel** at the top: points done / 100 with a bar, split by origin (client requirements, criteria, playbook), quality (AI score next to the expert's), blocking gates, the one next step for the acting person, what the AI is doing now, last change. Today the state is spread over header, gates and tiles (user feedback 2026-11-13). |
| WS-07 | P0 | Wire W5 into the UI: "Improve with AI" button (`POST /sections/{id}/improve`, round result, stop-rule message), AI score badge and criterion AI scores from `/score`, re-score action, stale flag. |
| WS-08 | P1 | AI judge noise (same content 80 vs. 72; parts on one criterion move in steps of 20): the improve stop rule (< 3 points over two rounds) is below the noise. Average 2 judgings or use per-criterion deltas; show the score as a band, not a point. |
| WS-09 | P1 | Improve round asks no questions when the drafter already holds 5 open ones: let it replace lower-points questions. |
| WS-02 | P1 | Markdown tables in the paragraph diff (content view with "show changes" and the changes view) render as raw `|` text; render the table and mark changed cells (found in the integration check 2026-11-13). |
| WS-03 | P1 | Near-duplicate questions survive the merge (integration check: "Which region decision …" and "Which production and disaster-recovery region pair …" both open in the solution section); compare by item + meaning, not only word overlap. |
| WS-04 | P2 | Secondary tabs below the text open on "All questions", a long text list; open collapsed (or on the tab with something to decide) so the page stays visual-first. |
| WS-05 | P2 | Expectations: requirement rows with "Fully met" and a `[TBD]` in another column count as answered for the MUST gate but partial in the map; align the gate with the map. Item paragraphs rarely resolve because their sources are RFP quotes; resolve by the item's own keywords too. |
| F2 | — | Attachments as data (fact cards, tables from cell ranges, computed figures, ask the attachments). |
| F3 | — | Paragraph collaboration (locks, quick actions, comments, reject with reason). |
| F4 | — | Calibration and learning (AI vs. expert gaps, rejection reasons → playbook proposals). |
