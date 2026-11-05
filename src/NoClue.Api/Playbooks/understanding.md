---
key: understanding
title: Understanding of requirements
version: 1
learnedFrom: "Hackathon v1, hand-written by the bid team; modelled on the requirement analyses of the Danubia Freight and Silesia Retail Group proposals"
owner:
  roles: [bid_manager]
  fallbackRoles: [presales_consultant]
  skills: { analysis.requirements: 2 }
  prefer: [same_industry, rfp_language, free_capacity]
  maxSectionsPerExpert: 3
contributors:
  - items: [scope]
    roles: [solution_architect]
    fallbackRoles: [cloud_architect]
    skills: { architecture.solution: 2 }
    prefer: [same_industry, same_technology, free_capacity]
    why: "Where the scope is ambiguous (integration boundaries, hosting, identity) only an architect can say how we read it"
decisionItems: [scope]
inputs:
  rfp: [introduction, background, today, objectives, scope, in scope, out of scope, current IT landscape, deadline, go-live, budget, regulation, GDPR, policy, MUST, clarification questions, peak season]
  kb: []
  pastProjects: false
  sections: []
---

## Purpose

Prove to the evaluator that we listened before we started selling: we restate the client's situation, objectives
and constraints in their own words, show how we read the scope, and turn every contradiction or gap in the RFP into
a precise clarification question. This section is the basis for all others, so it must be faithful to the RFP, not
to our solution. Evaluators reward a supplier that spots the real problems in their RFP.

## Output structure

```markdown
### Your situation today
One short paragraph plus 3–5 facts with figures, each quoted ("…" – RFP p. x).

### Your objectives
1. <Objective in the client's numbering and words, with its measurable target> (RFP p. x)
...
One sentence on what success looks like for the client.

### Scope as we understand it
| Area | Our reading of the scope | RFP reference |
|---|---|---|
Explicitly out of scope: bullet list quoted from the RFP.

### Constraints
| Constraint | Detail | RFP reference |
|---|---|---|
| Deadline | ... | ... |
| Budget | ... | ... |
| Regulation and policy | ... | ... |
| Mandated technology | ... | ... |

### Clarification questions
| # | Question | Why we ask (contradiction or gap) | RFP references | Our assumption if unanswered |
|---|---|---|---|---|
```

Length: about two pages. Quote, do not paraphrase, wherever a figure or a target is involved.

## Where to look

- **RFP:** introduction and background (situation, pain figures, why now), objectives (targets with numbers),
  scope in/out, current IT landscape (systems, versions, what exists and what does not yet exist), project
  timeline, key dates (including the clarification deadline), budget, regulation and group policies, MUST
  requirements, contract and evaluation chapters (they reveal constraints too).
- **Contradictions to hunt for:** the same date given differently in two places; a hosting region in the IT
  landscape that differs from the one in the non-functional requirements; a scope item that depends on something
  the RFP lists as not available yet (e.g. an interface "not yet activated"); a budget that cannot cover the
  requested support level; a requirement and an exclusion that overlap.
- **Knowledge base:** not needed; this section is about the client. Do not bring in Ardelin standards here.
- **Client Q&A:** published answers to clarification questions override the RFP text; cite them as the source.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| situation | Facts and figures are quoted from the RFP background, with page | Inferred from the scope or IT landscape because the RFP has no background | The RFP describes no current situation at all |
| objectives | Each objective is quoted from the RFP, with page and target | Derived from requirements because the RFP lists no objectives | – (always at least drafted) |
| scope | Every line maps to quoted in-scope/out-of-scope text, and the architect confirmed our reading of every ambiguous line | Mapped from the RFP, but ambiguities are not yet confirmed | The RFP has no scope description |
| constraints | Each constraint (deadline, budget, regulation, mandated technology) is quoted from the RFP or a Q&A answer | Inferred, e.g. GDPR because personal data is processed | – |
| open-questions | Every question cites the passages that conflict or leave a gap, and the bid manager approved the list for sending | Questions identified but not yet reviewed | Contradictions are visible in the RFP and no question was written for them |

`scope` is a decision item: our reading of an ambiguous scope is a position Ardelin takes, not an RFP fact.

## Questions to ask

- scope: "The RFP lists <item> as in scope (p. x) but <dependency> as not yet available (p. y). Do we read <item>
  as including <dependency>, or as the client's job?"
- open-questions: "Shall we send these <n> clarification questions before the deadline of <date>? Any to drop
  because asking would weaken our position?"
- constraints: "The RFP gives <date A> on p. x and <date B> on p. y. Do we treat <date A> as the hard deadline?"
- objectives: "Which objective does the sponsor care about most: <objective 1> or <objective 2>?"
- situation: "Do we know anything about the client's situation beyond the RFP (meetings, previous bids) that we may
  use?"

## Quality bar and pitfalls

- Use the client's words and numbers; evaluators recognise their own text and score it as understanding.
- Never resolve a contradiction silently. Name both passages and ask; record our working assumption.
- Do not sell here: no Ardelin products, no solution design. One sentence of insight per subsection is enough.
- Do not repeat the whole RFP: pick the facts that drive the solution and the risk.
- Every clarification question needs an "if unanswered" assumption, because answers often come late or never;
  those assumptions feed *Assumptions & exclusions*.
- Note the clarification deadline. After it, questions can no longer be sent and become assumptions.

## Working with the expert

Propose the full section from the RFP first, with every quote linked to its page. Then present the contradiction
list to the bid manager as numbered questions they can accept, rephrase or drop. Ask the architect only about
technical ambiguities, one question per issue. When a Q&A answer arrives, offer to update the affected rows and
mark the question as answered.
