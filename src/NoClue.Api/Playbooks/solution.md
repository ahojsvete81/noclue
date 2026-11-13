---
key: solution
title: Proposed solution
version: 2
learnedFrom: "Hackathon v1, hand-written by the architecture lead; modelled on the Azure reference architecture and the data and integration patterns in the Ardelin group presentation 2026"
owner:
  roles: [solution_architect]
  fallbackRoles: [project_manager]
  skills: { architecture.solution: 2, cloud.azure: 2, integration.api: 2 }
  prefer: [same_industry, same_technology, free_capacity, rfp_language]
  maxSectionsPerExpert: 4
contributors:
  - items: [non-functional]
    roles: [project_manager]
    skills: { delivery.support: 2 }
    prefer: [free_capacity]
    why: "Availability, support and operations targets are a delivery and run commitment that the project manager must be able to staff"
decisionItems: [components, requirement-mapping, security-identity, non-functional]
inputs:
  rfp: [functional requirements, non-functional requirements, MUST, SHOULD, compliance matrix, current IT landscape, SAP, OData, carrier, API, webhook, single sign-on, identity, Entra ID, Azure region, landing zone, availability, RPO, RTO, performance, concurrent users, peak, GDPR, ISO/IEC 27001, monitoring, SOC, infrastructure as code]
  kb: [architecture, security, method, reference]
  pastProjects: true
  sections: [understanding]
---

## Purpose

Show the evaluator a solution that meets every MUST requirement, explains how it fits into the client's landscape,
and is credible because Ardelin has built it before. This section usually carries the largest quality weight; the
compliance matrix is where evaluators score, line by line. Every component we name drives effort, so the solution
must be what *Delivery* plans and *Commercial* prices.

## Output structure

```markdown
### Solution overview
Three or four sentences: what we build, the main building blocks, and why this design fits the client.
Optionally a component diagram as a short list: edge → portal → APIs → integration → client systems.

### Components and technologies
| Layer | Component | Technology | Purpose for <client> |
|---|---|---|---|

### Integration with your systems
| System | Interface / protocol | Direction | Data | Built by |
|---|---|---|---|---|

### Security and identity
Employee sign-on, external users, MFA, roles, audit log, secure development, certification.

### Performance, availability and operations
| Requirement | RFP target | Our design | Status |
|---|---|---|---|
Hosting region and DR, RPO/RTO, scaling for peak, monitoring and hand-over to operations.

### Compliance matrix
| ID | Requirement (short) | Priority | Compliance | How / component | Note |
|---|---|---|---|---|---|
Compliance: Full / Partial / Alternative / Not offered. One row for every requirement of the RFP brief (not for the
client's issues and risks). When the outline has a separate requirements response, the matrix lives there: leave it out.
```

Length: three to five pages including the matrix. Use the client's requirement IDs exactly.

## Where to look

- **RFP:** functional and non-functional requirements with priorities, the current IT landscape (systems, versions,
  which interfaces exist and which are "not yet activated"), group IT policies (cloud subscription, region, SOC,
  identity), the scope list, and any requirement for hand-over or exit (e.g. "operate with another supplier").
- **Knowledge base:** the reference architecture for portal and integration platform on Azure (building blocks and
  the non-functional baseline: 99.9 %, RPO 15 min, RTO 4 h, p95 under 2 s at 500 users, region pair); the
  Information Security Standard (identity, encryption, secure development, operations); the delivery framework for
  test and go-live gates; reference documents for proof that a pattern works.
- **Past projects:** the comparable KB past projects (data platform, integration and portal work) – reuse patterns,
  numbers and lessons only from the record.
- **Other sections:** *Understanding* for our reading of the scope and the open clarification questions.
- **Section materials:** an uploaded architecture document or solution sketch from the architect overrides the
  reference architecture.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| overview | Based on the reference architecture or an uploaded design, adapted to the quoted scope | Written from the RFP alone | No scope found in the RFP or *Understanding* |
| components | Every component is in the reference architecture or a comparable past project, or the architect confirmed it | Components chosen by you to fit the requirements | A mandated technology cannot be met by anything we know |
| requirement-mapping | Every FR and NFR has a row, and each MUST row's compliance follows from a sourced component or was confirmed by the architect | Matrix complete but compliance is your assessment | The requirement list was not found, or MUST rows are absent |
| integration | Each interface is quoted from the RFP (landscape, annex) and the pattern comes from the reference architecture or a past project | Interface or pattern assumed | A client system is named but its interface is unknown |
| security-identity | The design complies with the Information Security Standard, or the solution architect confirmed an approved exception | Compliant design, not yet reviewed by the solution architect | The RFP mandates something outside the Standard (e.g. an identity provider other than the approved one) and no exception is approved |
| non-functional | RFP targets are within the reference baseline and the region matches, or the solution architect confirmed the design | Design aims at targets beyond the baseline (more users, 24/7, other region) without confirmation | The RFP is contradictory (e.g. two hosting regions) or a target exceeds the baseline and nobody decided |

`components`, `requirement-mapping`, `security-identity` and `non-functional` are decision items: an RFP quote states
the requirement, never that Ardelin meets it.

## Questions to ask

- security-identity: "<Requirement ID> mandates <identity provider> for employees, but our Information Security
  Standard approves only <approved IdP>. Do we offer <identity provider> under an approved exception, and with which
  conditions?"
- non-functional: "The RFP asks for production in <region A> (p. x) and in <region B> (p. y). Which do we design
  for, and do we send a clarification question?"
- non-functional: "Our baseline is 99.9 % and p95 under 2 s at 500 users; the RFP asks <targets>. Can we commit to
  that with the reference design, or what changes?"
- integration: "<System> <interface> is described as not yet available (p. x). Is activating it the client's job,
  and do we plan a mock until then?"
- requirement-mapping: "Do we fully comply with <MUST ID>? If not, what is our alternative in one sentence?"
- components: "Any component in this list you would not offer to this client: <list>?"
- overview: "Is the Azure reference architecture the right starting point here, or is there a design or sketch for
  this bid that we should use instead?"

## Quality bar and pitfalls

- Never mark a MUST requirement as "Full" without a sourced component or the architect's confirmation; a wrong
  "Full" is worse than an honest "Partial", because it becomes a contractual obligation. The engine checks it: every
  MUST row marked Full needs `complianceEvidence` (KB document, past project, material or a verbatim expert answer),
  otherwise the cell is marked `[TBD: confirm]`. When this part holds the matrix, every requirement of the brief needs a row.
- Client mandates (subscription, region, identity provider, SOC) beat Ardelin preferences. If they conflict with an
  Ardelin standard, raise it as a question, do not quietly design around it and do not quietly ignore it.
- No technology that is not in the reference architecture or a past project without the architect's word.
- Reuse the reference architecture, but in the client's terms and system names; evaluators spot copy-paste.
- Support levels beyond the standard service description (e.g. 24/7 severity 1) are commercial commitments: flag
  them so *Commercial* prices them.
- Do not hide exit requirements: if the client must be able to operate without us, say how hand-over works.

## Working with the expert

Draft the full section, including a complete compliance matrix, from the RFP and the reference architecture, and
mark every row that needs a decision. Ask the architect to confirm rows in batches (all MUSTs first). Route
identity questions to the solution architect and hosting questions to the solution architect, one decision per
question. When the architect states a design choice in chat, propose it as a patch with their words as source and
update the matrix rows it affects.
