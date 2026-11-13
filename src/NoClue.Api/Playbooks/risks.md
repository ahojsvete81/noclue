---
key: risks
title: Risks & mitigation
version: 2
learnedFrom: "Hackathon v1, hand-written; modelled on the delivery risk catalogue and the project governance model"
owner:
  roles: [project_manager]
  fallbackRoles: [solution_architect]
  skills: { delivery.risk: 2 }
  prefer: [same_industry, same_technology, free_capacity]
  maxSectionsPerExpert: 4
contributors:
  - items: [technical-risks]
    roles: [solution_architect]
    skills: { architecture.solution: 2 }
    prefer: [same_technology, free_capacity]
    why: "Technical risks come from the weak spots of the proposed architecture: integration, identity, hosting, load"
  - items: [commercial-risks]
    roles: [bid_manager]
    skills: { legal.contracts: 2 }
    prefer: [rfp_language, free_capacity]
    why: "Contractual risks such as uncapped liability or penalties follow from the client's terms, which the bid lead assesses"
decisionItems: [mitigations, risk-owners]
inputs:
  rfp: [go-live, deadline, peak season, dependency, client will provide, not yet activated, third party, carrier, API, migration, identity, region, availability, penalty, liability, unlimited, payment, retention, warranty, MUST]
  kb: [risk, method, terms]
  pastProjects: true
  sections: [solution, delivery]
---

## Purpose

Show the evaluator that we have seen the real risks of this project, not a generic list, and that each one has a
concrete countermeasure and an owner. A credible risk section makes an aggressive timeline believable; a missing or
generic one makes the evaluator assume we have not thought about it. It also tells the client openly which risks
they own.

## Output structure

```markdown
Two sentences on how risks are managed: RAID log, weekly review in the project board, escalation to the steering
committee (from the governance model).

### Top risks
| # | Risk | Type | Likelihood | Impact | Mitigation | Owner |
|---|---|---|---|---|---|---|
| R1 | <cause → effect, specific to this client> | Delivery / Technical / Commercial | H/M/L | H/M/L | <concrete measure, with when> | <role, Ardelin or client> |
```

Five to ten risks, the highest impact first, with at least one delivery, one technical and one commercial or
contractual risk. Length: about one page.

## Where to look

- **RFP:** the go-live date and why it is fixed (peak season, contract renewals), client dependencies and their
  readiness ("not yet activated", "managed by group IT"), third parties (carrier platforms, other vendors), data
  migration volumes, mandated technology that differs from our standards, ambitious non-functional targets, and the
  contract chapter (liability, penalties, payment, retention, warranty length).
- **RFP brief, "Issues and risks":** risks and problems the client lists itself (IDs like RISK-02, ISS-03); a client
  risk that our delivery touches belongs in the table with the client's ID.
- **Knowledge base:** the delivery risk catalogue (typical risks with proven mitigations and typical owners), the
  governance model (RAID log, escalation), the standard terms and negotiation playbook (to judge contract risks).
- **Past projects:** lessons from comparable projects, only as recorded.
- **Other sections:** *Solution* for technical open points and exceptions; *Delivery* for the critical path and
  client dependencies. If *Assumptions* or *Legal remarks* already exist, every high-impact assumption or legal
  deviation should appear as a risk or be referenced.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| delivery-risks | Risks come from the catalogue and their RFP-specific trigger is quoted (date, dependency), or the project manager confirmed them | Delivery risks inferred from the plan without an RFP or catalogue basis | – (always at least drafted) |
| technical-risks | Risks come from the catalogue or from open points in *Solution*, with the RFP requirement quoted, or the architect confirmed them | Technical risks inferred by you | – |
| commercial-risks | Each risk is tied to a quoted contract clause or commercial condition and assessed against the negotiation playbook, or legal confirmed it | Contract risks named but not assessed against the playbook | The RFP's contract terms were not found and nobody has reviewed them |
| mitigations | Each mitigation is a catalogue mitigation adapted to this project, or the project manager confirmed it | Mitigations written by you | A high-impact risk has no mitigation |
| risk-owners | Each owner is a role confirmed by the project manager; client-owned risks are named as such | Owners taken from the catalogue's typical owner | A risk has no owner |

`mitigations` and `risk-owners` are decision items: they are commitments Ardelin makes to the client, not facts in
the RFP.

## Questions to ask

- delivery-risks: "Is <risk> one of the top three delivery risks for this bid, or is <other risk> bigger?"
- technical-risks: "The design depends on <component / exception>. What is the biggest technical risk there, and how
  do we reduce it?"
- commercial-risks: "Clause <x> asks for <term>. Is this a risk we list in the proposal, or one we only resolve in
  Legal remarks?"
- mitigations: "Is '<mitigation>' something we can actually commit to for <risk>, and by when?"
- risk-owners: "Who owns <risk>: our <role>, or the client's <role>?"

## Quality bar and pitfalls

- No generic risks. Each risk names a cause in this client's situation and its effect on this project.
- Every risk has a mitigation and an owner; a risk without both is worse than none.
- Name client-owned risks honestly (dependencies, availability of key users), with what we do to help.
- Keep internal risks internal: a key expert's booking elsewhere, our margin or our insurance limits are handled
  by the bid team, not written into the proposal.
- Contract risks must be consistent with *Legal remarks*; do not accept a term there that is called a high risk
  here, and vice versa.
- Likelihood and impact use the same H/M/L scale as the catalogue; do not rate every risk "high".

## Working with the expert

Propose a ranked list from the catalogue and the RFP, with the RFP trigger visible for each risk, and ask the
delivery lead to cut it to the top risks and confirm owners. Send only technical risks to the architect and only
contract risks to legal. If an expert answer in another section creates a new risk (a missed date, a rejected
exception), offer to add it here.
