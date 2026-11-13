---
key: requirements-response
title: Requirements response
version: 2
learnedFrom: "Hackathon v1, hand-written; split out of the solution playbook's compliance matrix for RFPs that ask for an answer per requirement (compliance matrix, requirements catalogue, Lastenheft)"
owner:
  roles: [solution_architect]
  fallbackRoles: [project_manager]
  skills: { architecture.solution: 2, analysis.requirements: 2 }
  prefer: [same_technology, rfp_language, free_capacity]
  maxSectionsPerExpert: 5
contributors:
  - items: [deviations]
    roles: [bid_manager]
    skills: { bid.management: 2 }
    why: "Not offering a requirement is a commercial decision of the bid"
decisionItems: [compliance-status, deviations]
inputs:
  rfp: [requirement, requirements, MUST, SHOULD, COULD, compliance, compliance matrix, Lastenheft, Anforderung, catalogue, annex, ID, priority, fulfilment, fully met, partially met]
  kb: [architecture, method, security]
  pastProjects: true
  sections: [solution]
---

## Purpose

Answer every client requirement in the client's own structure, so the evaluator can score line by line. A wrong
"fully met" becomes a contractual obligation; a missing line is a lost point. This section is where most quality
points are scored in formal tenders.

## Output structure

```markdown
### How to read this response
One or two sentences: compliance levels used (Fully met / Partially met / Alternative / Not offered) and where the
solution design is described.

### Requirements
| ID | Requirement (short) | Priority | Compliance | How we meet it | Note |
|---|---|---|---|---|---|
One row for EVERY requirement of the RFP brief, in the client's order and with the client's IDs. The client's
issues and risks (the brief's "Issues and risks" list, e.g. ISS-01) get no row; refer to them in "How we meet it" where a
requirement solves one.

### Deviations
For every Partially met / Alternative / Not offered row: what we offer instead and why.
```

When the client gives a template (e.g. a spreadsheet catalogue), mirror its columns instead.

## Where to look

- **RFP brief:** the complete requirement list with IDs and priorities – the row list of this section.
- **RFP and annexes:** the exact wording of each requirement and the compliance levels the client wants.
- **Solution section:** the components and design decisions; each "How we meet it" points to them.
- **Knowledge base:** the reference architecture and the security standard (what we meet by default), references
  as proof that a pattern works.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| coverage | Every requirement ID of the brief has a row | Rows complete but some wording paraphrased loosely | Requirements of the brief have no row |
| compliance-status | Each MUST row marked Fully met has `complianceEvidence` (KB document, past project, material or a verbatim expert answer), or the architect confirmed it | Status is your assessment | The requirement list was not found |
| evidence | Every MUST row names a component, method or reference from the sources | Generic "how" text | MUST rows without any "how" |
| deviations | Each deviation has an alternative confirmed by the architect or bid manager | Alternative proposed by you | A requirement cannot be met and nobody decided |

## Questions to ask

- compliance-status: "Do we fully meet <ID> (<short text>)? If not, what is our alternative in one sentence?"
- deviations: "We cannot meet <ID> as written. Do we offer <alternative>, or mark it as not offered?"
- evidence: "Which component or past project proves <ID>?"

## Quality bar and pitfalls

- Use the client's IDs exactly; never merge or renumber requirements.
- The engine checks the matrix against the RFP brief: a requirement without a row is sent back, and after the
  correction round added as a `[TBD]` row; a MUST row marked Fully met without `complianceEvidence` is sent back, and
  then marked `[TBD: confirm]`. Give the evidence (the reference architecture, the security standard, a past project)
  instead of retreating to "Partially met".
- "Fully met" is the default where the reference architecture or the security standard covers a requirement, and
  it is not a reason to mark it partially met. Mark "Partially met" only where something is really missing.
- Keep each "How" short and concrete (component, standard, method), with no marketing.
- The response must agree with the solution, delivery and commercial sections.

## Working with the expert

Draft all rows, then ask the architect to confirm the MUST rows in batches. Turn each confirmation into a patch for
the affected rows only.
