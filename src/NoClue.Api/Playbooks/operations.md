---
key: operations
title: Operations, support & SLA
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the standard support service description (SLA) and the operations requests of a DWH/BI pilot invitation and a formal RFP"
owner:
  roles: [project_manager]
  fallbackRoles: [solution_architect]
  skills: { delivery.support: 2 }
  prefer: [free_capacity, rfp_language]
  maxSectionsPerExpert: 5
contributors:
  - items: [monitoring]
    roles: [solution_architect]
    skills: { architecture.solution: 2 }
    why: "Monitoring and incident handling depend on the platform design"
decisionItems: [support-levels, operating-model]
inputs:
  rfp: [operation, operations, Betrieb, support, Support, SLA, service level, response time, resolution time, availability, monitoring, incident, maintenance, release, further development, Weiterentwicklung, hypercare, on-call, 24/7]
  kb: [method, security]
  pastProjects: true
  sections: [solution]
---

## Purpose

Show how the solution is run after go-live and what service levels we commit to. Support is often a third of the
total price and a long-term relationship; evaluators compare SLA terms line by line.

## Output structure

```markdown
### Operating model
Who runs what after go-live (client, us, cloud provider); hypercare period.

### Support and service levels
| Priority | Definition | Support hours | Response time | Resolution target |
|---|---|---|---|---|

### Monitoring and incident handling
Tools, alerting, escalation path, reporting.

### Maintenance and further development
Releases, patching, change requests (how they are ordered and priced).
```

Length: one to two pages. Reference the commercial section for prices; do not repeat them.

## Where to look

- **RFP:** required support hours, response and resolution times, availability, support duration, operations tasks
  the client keeps, change-request rules.
- **Knowledge base:** the support service description (standard SLA), the security standard (operations controls).
- **Solution section:** platform and monitoring components.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| operating-model | Split of responsibilities confirmed by the project manager or given by the RFP | Proposed by you | – |
| support-levels | Our standard SLA meets the RFP's targets, or the project manager confirmed the deviation | SLA taken from the standard but the RFP asks for more | The RFP's targets exceed the standard and nobody decided |
| monitoring | From the solution design and the security standard | Generic | – |
| maintenance-evolution | From the support service description | Generic | – |
| support-cost-link | The commercial section prices exactly this service | Not yet checked against the commercial section | The commercial section has no support price |

`support-levels` and `operating-model` are decision items: service levels are commitments.

## Questions to ask

- support-levels: "The RFP asks for <targets>; our standard SLA is <standard>. Do we commit to the RFP's targets?"
- operating-model: "After go-live, who runs <component>: the client, us, or a third party?"
- support-cost-link: "Which support package do we price for <duration>?"

## Quality bar and pitfalls

- Never promise SLA terms beyond the standard without a decision; 24/7 is a price driver.
- Response and resolution times must match the legal remarks on penalties and SLA credits.

## Working with the expert

Draft from the standard SLA, mark every gap against the RFP, ask the project manager for one decision per gap.
