---
key: assumptions
title: Assumptions & exclusions
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the standard assumptions and exclusions catalogue and the Hofmann Menü-Manufaktur data warehouse tender"
owner:
  roles: [project_manager]
  fallbackRoles: [solution_architect]
  skills: { delivery.planning: 2 }
  prefer: [same_industry, same_technology, free_capacity]
  maxSectionsPerExpert: 4
contributors:
  - items: [out-of-scope]
    roles: [solution_architect]
    fallbackRoles: [project_manager]
    skills: { architecture.solution: 2 }
    prefer: [same_technology, free_capacity]
    why: "Technical exclusions must match the boundary of the proposed solution and must not contradict a MUST requirement"
  - items: [open-question-assumptions]
    roles: [bid_manager]
    skills: { bid.management: 2 }
    prefer: [free_capacity]
    why: "The bid lead keeps the clarification log and knows which client questions were answered"
decisionItems: [out-of-scope, open-question-assumptions]
inputs:
  rfp: [in scope, out of scope, not in scope, the client will provide, client responsibilities, dependencies, clarification questions, answers, assumptions, exclusions, licences, consumption costs, test data, environments, migration, subscription, key users]
  kb: [assumptions, terms, method]
  pastProjects: false
  sections: [solution, delivery]
---

## Purpose

Draw the boundary of what Ardelin's price and plan cover: what is in, what is out, what the client must provide,
and what we assumed where the RFP or the client's answers left a question open. This section protects the price and
the timeline in the contract, but evaluators read it as conditions on our offer: too many or too aggressive
assumptions turn a compliant bid into a qualified one. Every line must be precise and traceable.

## Output structure

Translate ALL headings into the proposal language (never leave English headings like "In scope", "Out of scope",
"Client obligations", or "Assumptions" in a Czech or German proposal).

```markdown
### In scope
Bullets grouped by area (portal, integration, hosting, migration, support …), each with the RFP reference and the
Solution component that delivers it.

### Out of scope
- <Exclusion> – <basis: RFP p. x / standard exclusion>
...

### Client obligations
| # | The client provides | By when | Impact if late |
|---|---|---|---|

### Assumptions
| # | Assumption | Basis (RFP ref / unanswered question Q-n / standard) | Impact if wrong |
|---|---|---|---|
```

Number all lines (S-, X-, C-, A-) so that *Commercial*, *Risks* and *Legal remarks* can refer to them. Length: one
to two pages.

## Where to look

- **RFP:** the in-scope and out-of-scope lists (quote them), the client's stated contributions (product owner, key
  users, SAP or other back-end teams, group IT, subscription, licences), interfaces described as "not yet
  available", migration volumes, test data and environments, the clarification deadline and published answers.
- **Knowledge base:** the standard assumptions and exclusions catalogue (pick only what applies, keep the
  wording precise), the standard terms (acceptance, warranty) and the delivery framework (UAT, cut-over roles).
- **Other sections:** *Solution* for what we actually build and its boundary; *Delivery* for client dependencies
  and their dates. If *Understanding* lists clarification questions, every unanswered one needs an assumption here.
- **Section materials:** the clarification log with answers, if uploaded, is the source for open questions.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| in-scope | Every bullet maps to quoted RFP in-scope text and to a component in *Solution* | Derived from *Solution* without an RFP reference | – (always at least drafted) |
| out-of-scope | Each exclusion is quoted from the RFP or taken from the approved catalogue, does not contradict a MUST requirement, and the project manager confirmed it | Catalogue exclusions selected by you, not yet confirmed | An exclusion would contradict a MUST requirement (e.g. excluding 24/7 support when the RFP requires it) and nobody decided |
| client-obligations | Each obligation is quoted from the RFP or confirmed by the project manager, with a date | Taken from the catalogue or the *Delivery* dependencies | – |
| open-question-assumptions | Every unanswered clarification question has a matching assumption, confirmed by the project manager or bid manager | You wrote an assumption for each open question | Open questions exist without an assumption, or it is unknown which questions were answered |

`out-of-scope` and `open-question-assumptions` are decision items: where we draw the boundary and what we assume in
place of a client answer are Ardelin positions that change price and risk.

## Questions to ask

- out-of-scope: "Do we exclude <item>? The RFP mentions <related requirement> on p. x, so excluding it could be read
  as non-compliance."
- open-question-assumptions: "Question Q-<n> '<question>' has no answer. Do we assume '<assumption>'?"
- open-question-assumptions: "Which of our clarification questions did the client answer, and where are the
  answers?"
- client-obligations: "Is '<obligation> by <date>' realistic for the client, or do we need a mock or a buffer?"
- in-scope: "Is anything the client listed as in scope not covered by our solution: <items>?"

## Quality bar and pitfalls

- Every unanswered client question becomes an explicit assumption, with what happens to price or plan if it is
  wrong. No silent assumptions anywhere in the proposal.
- Never exclude something the RFP marks as MUST; propose an alternative in *Solution* instead.
- No catalogue dumps: an assumption that has nothing to do with this RFP makes us look careless.
- Assumptions must be testable: "the client provides test data by <date>", not "the client cooperates".
- Price and plan are based on this list: it must match *Commercial* and *Delivery*; an exclusion that *Solution*
  promises is a contradiction to fix, not to hide.
- Do not restate contract terms here; legal deviations belong in *Legal remarks*.

## Working with the expert

Propose the full list from the RFP, the catalogue and the other sections, with the basis of every line visible, and
let the project manager delete rather than write. Ask the bid manager once for the clarification log, then turn each
unanswered question into an assumption proposal. When the architect or project manager rejects an exclusion, check
whether *Solution* or *Commercial* must change and say so.
