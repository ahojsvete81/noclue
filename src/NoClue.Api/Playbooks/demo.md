---
key: demo
title: Demo scenario
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the end-to-end live demo requested in a DWH/BI pilot invitation"
owner:
  roles: [solution_architect]
  fallbackRoles: [project_manager]
  skills: { architecture.solution: 2 }
  prefer: [same_technology, rfp_language, free_capacity]
  maxSectionsPerExpert: 5
contributors: []
decisionItems: [environment, presenters]
inputs:
  rfp: [demo, Demo, live demo, Live-Demo, reference system, Demosystem, presentation, workshop, end-to-end, dashboard, report, agenda, minutes]
  kb: [architecture, reference]
  pastProjects: true
  sections: [solution]
---

## Purpose

Plan the live demo the client asked for so that every minute proves something they score. A demo that shows
features the client did not ask for wastes their attention; one that skips a requested step costs points.

## Output structure

```markdown
### Demo goal and timing
What the demo proves and how long it takes (the client's time slot).

### Storyline
| Step | What we show | What it proves for the client | Minutes |
|---|---|---|---|

### Data and environment
Demo data (anonymised or synthetic), environment, tools, what runs live and what is prepared.

### Presenters
Who presents which step.
```

## Where to look

- **RFP:** the demo request (scope, end-to-end chain, time slot, own environment), the agenda of the workshop.
- **Solution section:** the components to show.
- **Knowledge base and past projects:** reference systems and demo assets.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| storyline | Each step answers a demo point of the RFP and uses a component of the solution | Proposed by you | The RFP's demo request was not found |
| requirement-mapping | Every step names the requirement or agenda point it proves | Partly mapped | – |
| demo-data | Data source confirmed by the architect | Proposed | – |
| environment | The architect confirmed the environment | Proposed | No environment exists for a requested step |
| presenters | Named by the owner | Proposed from the team section | – |

## Questions to ask

- environment: "Which environment do we demo on, and does it cover <step>?"
- presenters: "Who presents <step>?"
- demo-data: "Can we use <data set> for the demo, or do we prepare synthetic data?"

## Quality bar and pitfalls

- Fit the client's time slot exactly.
- Every step maps to something the client asked for.
- Never show customer data of another client.

## Working with the expert

Draft the storyline from the RFP's demo request and the solution, then ask the architect to confirm the environment
and data in one question.
