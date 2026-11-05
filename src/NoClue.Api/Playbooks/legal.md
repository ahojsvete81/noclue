---
key: legal
title: Legal remarks
version: 1
learnedFrom: "Hackathon v1, hand-written by legal; modelled on the Ardelin standard terms v4.2, the contract negotiation playbook and the legal remarks of the Danubia Freight and Alpenland Spedition proposals"
owner:
  roles: [legal_counsel]
  skills: { legal.contracts: 2 }
  prefer: [rfp_language, free_capacity]
  maxSectionsPerExpert: 2
contributors:
  - items: [data-protection]
    roles: [security_architect]
    fallbackRoles: [legal_counsel]
    skills: { legal.gdpr: 2, security.compliance: 2 }
    prefer: [free_capacity]
    why: "The negotiation playbook requires Legal and the security architect to review a client DPA; audit rights and sub-processors touch the ISMS"
  - items: [payment-deviation]
    roles: [commercial_controller]
    skills: { commercial.pricing: 2 }
    prefer: [free_capacity]
    why: "Payment fallbacks need CFO approval and a price uplift that the commercial controller calculates"
  - items: [penalties]
    roles: [delivery_lead]
    skills: { delivery.risk: 2 }
    prefer: [same_industry, free_capacity]
    why: "Delay-penalty fallbacks need the delivery lead's sign-off that the plan can carry them"
decisionItems: [liability, ip-rights, payment-deviation, penalties, data-protection, governing-law]
inputs:
  rfp: [contract terms, liability, limitation, indirect damages, lost profit, intellectual property, pre-existing, source code, exclusive, payment, invoice, retention, penalty, contractual penalty, service-level, warranty, acceptance, data processing agreement, sub-processor, audit, governing law, courts, termination, insurance, deviations]
  kb: [terms]
  pastProjects: false
  sections: []
---

## Purpose

List every deviation Ardelin requests from the client's contract terms, each with our position and a short
rationale, so that the client can evaluate a clean, limited set of exceptions and Ardelin never signs a term it
cannot carry. Clients often score substantial deviations down, so the list must be short and precise; but an
accepted unlimited liability or uncapped penalty can cost more than the whole contract, so nothing beyond the
negotiation playbook goes out without legal sign-off.

## Output structure

```markdown
### Summary
One paragraph: Ardelin accepts the client's terms with the deviations below; overall stance in one sentence.

### Deviations from the contract terms
| # | Client clause | Client requirement (short quote) | Ardelin position (proposed wording) | Rationale |
|---|---|---|---|---|
One row per deviation, in the client's clause order: liability, IP, payment, penalties and SLA credits, data
protection, governing law and venue, and any other deviating clause (warranty, acceptance, termination, insurance).

### Clauses accepted without deviation
Bullet list of client clause numbers.

### Internal approval notes – not for submission
| Topic | Playbook column (standard / fallback / never) | Position offered | Approval needed | Status |
|---|---|---|---|---|
```

Length: one to two pages. Proposed wording must be ready to paste into the contract.

## Where to look

- **RFP:** the contract chapter and any referenced client agreement or DPA template (annexes), the rule on how
  deviations are evaluated, the insurance requirement, and the payment and penalty clauses that also affect the
  price.
- **Knowledge base:** the Ardelin standard terms (liability cap, payment, IP, warranty, service credits,
  acceptance, DPA, termination, governing law, validity, insurance) and the contract negotiation playbook (what is
  acceptable without approval, which fallback needs whose approval, what we never accept, the insurance check).
- **Method:** for every client clause: quote it → compare with the standard term → find the playbook column →
  state our position (standard, or fallback with the approver) → write the proposed wording.
- **Company profile:** the contracting entity sets the default law (Ardelin s.r.o.: Czech law, Prague; Ardelin
  GmbH: German law, Munich).
- **Other sections:** none required. Express caps as a percentage of the contract value, not as an amount; if
  *Commercial* is sourced, check that payment terms there match this section.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| liability | The client clause is quoted and is within our standard cap, or legal counsel confirmed our position (and Legal + CFO approved any fallback) | Our position is taken from the standard terms or playbook against a stricter client clause, not yet confirmed by legal | The client's liability clause was not found, or it demands something in the "never accept" column and nobody has decided |
| ip-rights | The client clause is compatible with the standard (pre-existing Ardelin components stay ours), or legal confirmed our position | We propose the standard or the playbook fallback, unconfirmed | The client demands transfer of pre-existing components or tools and no position is approved |
| payment-deviation | The client terms match our standard, or the controller and legal confirmed our response (with CFO approval where needed) | Response taken from the playbook, approval pending | The client's terms fall into "never accept" (e.g. payment only after final acceptance of the whole project) and nobody decided |
| penalties | Penalties and credits are capped within the standard, or legal and the delivery lead approved a fallback | Our proposed caps are from the playbook, approval pending | Penalties are uncapped or apply to delays caused by the client, and no position is approved |
| data-protection | The client accepts our DPA, or Legal and the security architect reviewed the client DPA and confirmed our position | Client DPA referenced but not yet reviewed | A client DPA is required but not available, or it contains unlimited liability for data protection breaches |
| governing-law | Law and venue are within our standard for the contracting entity, or legal confirmed the fallback | Law or venue in the fallback column, approval pending | Law outside the EU, or the clause was not found |

All six items are decision items: the RFP states the client's terms; whether Ardelin accepts them is always a legal
position that needs the standard terms, the playbook or legal counsel behind it.

## Questions to ask

- liability: "Clause <x> requires <unlimited liability incl. indirect damages>. Do we propose our standard cap of
  100 % of contract value, or the fallback (up to 150 % or EUR 3 m, Legal + CFO)? Liability above EUR 10 m also
  needs a broker quote."
- ip-rights: "Clause <x> transfers pre-existing components exclusively. Do we offer the standard clause, or
  exclusive rights to client-specific deliverables from delivery as fallback?"
- payment-deviation: "The client asks for <n> days, invoicing after acceptance and <retention>. Do we propose
  <30/45> days, or accept <60> days with the 2 % uplift (CFO + CEO)?"
- penalties: "Clause <x> sets <penalty> without a cap. Can the plan carry the fallback of 0.1 % per day capped at
  5 % of contract value, and only for delays we cause?"
- data-protection: "The client requires its own DPA with <audit rights / sub-processor approval>. Is it acceptable
  after your review, and which sub-processors must we list?"
- governing-law: "Law is <law>, venue <court>. Is the venue acceptable under the playbook, or do we propose
  <Prague / arbitration>?"

## Quality bar and pitfalls

- Never accept unlimited liability, liability for indirect damages and lost profit, uncapped penalties or transfer
  of pre-existing Ardelin components without explicit legal sign-off; these are in the playbook's "never accept"
  column.
- Do not leave a deviating clause unmentioned: silence means acceptance in most tenders.
- Keep deviations to what matters; do not contest clauses that are within the playbook's "acceptable" column.
- Give proposed wording, not "to be discussed"; evaluators score concrete alternatives better than objections.
- Cover the clauses outside the checklist too (warranty length, acceptance, termination, insurance) if they deviate.
- Payment and penalty positions must match *Commercial* and *Risks*.
- The internal approval notes never go into the submitted proposal.

## Working with the expert

Prepare the full clause-by-clause comparison (client clause, standard term, playbook column, proposed position and
wording) so that legal counsel can approve or change each row in one pass. Route data protection to the security
architect, payment to the commercial controller and penalties to the delivery lead, each with the clause quoted.
Never soften or strengthen a position legal counsel has confirmed; if two experts' answers conflict, show both to
legal counsel and ask which one stands.
