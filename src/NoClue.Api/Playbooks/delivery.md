---
key: delivery
title: Delivery approach & timeline
version: 1
learnedFrom: "Hackathon v1, hand-written by the bid team; modelled on the Danubia Freight and Alpenland Spedition proposals"
owner:
  roles: [project_manager]
  fallbackRoles: [delivery_lead]
  skills: { delivery.planning: 2, delivery.agile: 1 }
  prefer: [same_industry, same_technology, free_capacity, rfp_language]
  maxSectionsPerExpert: 2
contributors:
  - items: [resource-plan]
    roles: [delivery_lead]
    skills: { delivery.leadership: 2 }
    prefer: [free_capacity]
    why: "Staffing needs the delivery lead's view of who is actually free"
decisionItems: [timeline, resource-plan, phases-milestones]
inputs:
  rfp: [go-live, milestone, phase, timeline, schedule, start date, acceptance, client responsibilities, dependency, availability of client staff, hypercare]
  kb: [method]
  pastProjects: true
  sections: [solution]
---

## Purpose

Show the evaluator that Ardelin can deliver the proposed solution on the client's dates, with a plan that is
concrete enough to be believed: phases with exit criteria, a timeline that hits the client's go-live, the client's
own obligations, and the people and effort behind it. Evaluators compare this section directly against the RFP
timeline, so every date we commit to must be explicit and consistent with the Commercial offer.

## Output structure

```markdown
### Approach
Two or three sentences: method (from the Ardelin delivery framework) and why it fits this client.

### Phases and milestones
| Phase | Main outcomes | Exit criterion | Ends |
|---|---|---|---|
| Mobilisation | ... | ... | <date or week> |
| ... |

### Timeline
One paragraph that maps the plan onto the client's go-live, plus the critical path in one sentence.

### Client dependencies
- Bullet per dependency: what the client provides, by when, and what happens if it is late.

### Governance and reporting
Steering, weekly status, RAID log, change control (from the governance model).

### Resource plan
| Role | Phase(s) | Effort (person-days) |
|---|---|---|
```

Length: about one page. Use the client's own milestone names when the RFP gives them.

## Where to look

- **RFP:** go-live date and any milestone dates, acceptance procedure, hypercare or warranty period, client staff
  availability, environments the client provides, third parties (SAP team, carrier API provider). Note conflicting
  dates: the RFP may state go-live in two places.
- **Knowledge base:** the delivery framework (phases, gates) and the governance model. These give method, not dates.
- **Past projects:** a comparable delivery (same industry or same technology) is the best source for phase lengths
  and effort; use it only when it is a material or a past project record that actually contains the numbers.
- **Other sections:** read *Proposed solution* first so phases cover the components that are promised there.
- **Section materials:** an uploaded delivery plan or effort estimate overrides everything else.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| phases-milestones | Phases and their lengths come from an uploaded plan, a comparable past project with numbers, or the expert | Phases follow the framework but lengths are your assumption | No method and no comparable plan |
| timeline | Dates are confirmed by the expert or an uploaded plan, and they hit the client's go-live | You mapped phases onto the RFP dates yourself | The RFP dates conflict and nobody has decided which one we plan for |
| client-dependencies | Each dependency is quoted from the RFP or confirmed by the expert | Typical dependencies inferred from the solution | – (always at least drafted) |
| governance | Governance model in the KB covers it | You described governance without a KB source | – |
| resource-plan | Effort per role comes from an uploaded estimate or the expert | Never draft numbers | No estimate available |
| reusable-plan | A comparable past project or uploaded plan was found and referenced | – | Nothing comparable found |

`timeline`, `resource-plan` and `phases-milestones` are decision items: an RFP quote proves what the client wants,
not what we commit to.

## Questions to ask

- timeline: "The RFP gives go-live as <date A> on page <x> and <date B> on page <y>. Which date do we plan for, and
  can we commit to it with a start on <date>?"
- resource-plan: "Which roles do we need in each phase, and how many person-days? An existing estimate is fine."
- reusable-plan: "Do you have a delivery plan from a comparable project (logistics, SAP integration, Azure) we can
  reuse?"
- phases-milestones: "Are these phase lengths realistic for this scope: <list>?"
- client-dependencies: "Which client inputs are on our critical path, and by when do we need them?"
- governance: "Does the standard Ardelin governance model (steering, weekly status, RAID, change control) fit this
  client, or do they ask for something else?"

## Quality bar and pitfalls

- Never invent dates, durations, effort or people. Put **[TBD]** where a number is missing.
- The timeline must hit the client's go-live; if the RFP is contradictory, say so and ask, do not pick silently.
- Effort here must match the Commercial offer; if no estimate exists, leave both missing rather than guessing.
- Avoid generic methodology text: evaluators skip it. Tie every phase to the client's scope.

## Working with the expert

Offer to turn whatever the expert gives you (a pasted plan, an uploaded file, a sentence in chat) into the table
structure above, and propose it as a patch with the material or the expert's words as the source. Do not re-plan
dates the expert gave you. If the expert's numbers make the go-live impossible, point it out and ask whether to
raise it as a risk.
