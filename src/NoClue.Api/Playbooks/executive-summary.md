---
key: executive-summary
title: Executive summary
version: 1
learnedFrom: "Hackathon v1, hand-written by the bid team; modelled on the Hofmann Menü-Manufaktur data warehouse tender response and the Ardelin group presentation 2026"
owner:
  roles: [bid_manager]
  fallbackRoles: [solution_architect]
  skills: { bid.management: 2, analysis.requirements: 1 }
  prefer: [same_industry, rfp_language, free_capacity]
  maxSectionsPerExpert: 4
contributors:
  - items: [why-us]
    roles: [solution_architect]
    fallbackRoles: [project_manager]
    skills: { presales.references: 2 }
    prefer: [same_industry, free_capacity]
    why: "Only references approved for quoting may be used as proof, and the solution architect knows which past projects are citable"
decisionItems: [our-answer, win-themes, key-figures]
inputs:
  rfp: [background, introduction, objectives, evaluation criteria, weight, budget, go-live, deadline, MUST, executive summary, page limit]
  kb: [company_profile, reference]
  pastProjects: true
  sections: [understanding, solution, delivery, commercial]
---

## Purpose

Give a decision-maker who reads nothing else the whole case in one page: we understood your goal, this is our
answer, these three reasons make us the best choice, and these are the figures. Evaluators score it against the
weighted criteria, so every win theme must point at a criterion and every figure must be identical to the rest of
the proposal. The summary is written after *Understanding*, *Solution*, *Delivery* and *Commercial*, never before.

## Output structure

Translate all headings into the proposal language and use the RFP's currency (never hardcode EUR for a CZK tender).
In the "Why Ardelin" table, map themes to evaluation criteria ONLY when the RFP defines multiple/qualitative criteria;
when the RFP evaluates purely on price (100 % price), replace the last column with "Client objective / value" so you
never repeat "Total price" on every row.

```markdown
### <Headline: the client's outcome in one line, e.g. "Live before your peak season, with ...">

**Your goal.** Two or three sentences in the client's words, with one short quote from the RFP.

**Our answer.** Two sentences: what we deliver and by when.

### Why Ardelin
| Win theme | What it means for <client> | Proof | Evaluation criterion / Client objective |
|---|---|---|---|
| ... | ... | reference / figure / section | ... |

### Key figures
| Total price (<RFP currency>, excl. VAT) | Duration and go-live | Team size |
|---|---|---|
| <from Commercial> | <from Delivery> | <from Delivery resource plan> |

### Why us
Two or three approved references, one sentence each with a measurable result (or one concise **[TBD: ...]** line when
no approved comparable reference is in the KB yet).
```

Length: one page, at most 1.5. No new content that is not in another section.

## Where to look

- **RFP:** background and objectives (for the client goal and quotes), evaluation criteria and weights (win themes
  must map to them), the go-live and why it matters to the client, the indicative budget (internal check only),
  and MUST requirements that are deal-breakers.
- **Knowledge base:** the company profile (standard win themes, facts for proposals) and reference documents
  (results with figures).
- **Past projects:** only those with `referenceApproved: true`; prefer the same industry and technology.
- **Other sections:** *Understanding* for the goal, *Solution* overview for our answer, *Delivery* for duration
  and team size, *Commercial* for the total price.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| client-goal | The goal is quoted from the RFP background or objectives, with page | Paraphrased or inferred from the requirements | – (always at least drafted) |
| our-answer | It summarises sourced items of *Solution* overview and *Delivery* timeline and the bid manager confirmed it | Summarised from sections that are only drafted | *Solution* has no overview yet |
| win-themes | Three themes, each mapped to a weighted criterion, each with sourced proof, confirmed by the bid manager | Themes adapted from the company profile and sections, not confirmed | No evaluation criteria and no proof found |
| key-figures | Every figure is copied from a sourced item: total from *Commercial*, duration and team size from *Delivery* | Never draft numbers: put **[TBD]** | *Commercial* total or *Delivery* resource plan is not sourced |
| why-us | Each proof comes from an approved reference document or an approved past project, with its result figure | The past project is approved but the result figure or relevance is unclear | No approved comparable reference |

`our-answer`, `win-themes` and `key-figures` are decision items: an RFP quote shows what the client wants, not what
Ardelin offers or charges.

## Questions to ask

- our-answer: "Is this our answer in two sentences: <text>? Anything a sponsor would miss?"
- win-themes: "These three win themes map to <criterion A (40 %)>, <B (25 %)>, <C (15 %)>: <list>. Do you agree,
  or should one be replaced?"
- key-figures: "Please confirm the figures for the summary: total EUR <x> excl. VAT, go-live <date>, team of
  <n>. Are these the approved numbers?"
- why-us: "May we cite <client> with the result '<figure>' in the executive summary?"
- client-goal: "Is '<quote>' the goal the sponsor cares about most, or is it '<other quote>'?"

## Quality bar and pitfalls

- Key figures come only from *Commercial* and *Delivery*. If a number differs anywhere in the proposal, the
  evaluator assumes the whole offer is careless. Never round differently.
- The heaviest-weighted criterion deserves a win theme, even when it is price: say why our price is good value.
- Three themes, not five. Each must be specific to this client; "experienced team" is not a theme.
- Never cite a non-approved past project by name; anonymised citations only where the record allows it.
- Do not repeat the cover letter word for word, but the themes must be the same.
- Use the client's terms for their programme and milestones.

## Working with the expert

Draft the full summary as soon as the four input sections exist, and show next to each theme which criterion and
which proof it relies on. Ask the bid manager to choose or reorder themes rather than to write them. Never edit a
figure the bid manager approved; if a figure changes in *Commercial*, propose the matching update here
and in the cover letter.
