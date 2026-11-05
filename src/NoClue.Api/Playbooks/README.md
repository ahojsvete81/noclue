# Section playbooks

Every proposal section has a playbook `<sectionKey>.md` (keys from `Seed/sections.json`). The playbook tells the AI
**how to approach the section**: what the output looks like, which inputs to look for, how to rate each checklist
item, which questions to ask, and **who** should help. In a real deployment playbooks are distilled from won
proposals; in the hackathon they are written by hand (`learnedFrom` says so).

A playbook has two parts:

1. **YAML front matter** – read by code (routing, inputs, decision items).
2. **Markdown body** – given verbatim to the drafter and to the workspace assistant as instructions.

Files are re-read when they change, and they can be edited in the app (`PUT /api/kb/playbooks/{key}`).

## Front matter

```yaml
---
key: delivery                     # = section key
title: Delivery approach & timeline
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the Hofmann Menü-Manufaktur data warehouse tender"
owner:                            # who owns the section
  roles: [project_manager]        # primary roles (Expert.role)
  fallbackRoles: [solution_architect]
  skills: { delivery.planning: 2, delivery.agile: 1 }   # skill -> minimum level (1-3)
  prefer: [same_industry, same_technology, free_capacity, rfp_language]
  maxSectionsPerExpert: 4         # load balancing within one project (3 experts own 11 sections)
contributors:                     # item-level help: questions on these items go to this person
  - items: [resource-plan]
    roles: [solution_architect]
    skills: { delivery.planning: 2 }
    why: "The resource plan needs the architect's view of which technical roles are required"
decisionItems: [timeline, resource-plan]   # Ardelin takes a position here: RFP quotes alone never make them sourced
inputs:
  rfp: [go-live, milestone, phase, timeline, client responsibilities, dependency]   # signals to search the RFP for
  kb: [method]                    # KB tags / document types to search
  pastProjects: true              # look for comparable past projects
  sections: [solution]            # read these sections first
---
```

## Body: required headings (in this order)

1. `## Purpose` – what the section must achieve for the evaluator (2–4 sentences).
2. `## Output structure` – the exact markdown skeleton of a good section (headings, tables, length).
3. `## Where to look` – concrete RFP signals, KB documents, past projects, other sections.
4. `## How to rate each item` – a table: item key | sourced when | drafted when | missing when.
5. `## Questions to ask` – question templates per item, phrased so the expert can answer in one or two sentences.
6. `## Quality bar and pitfalls` – what evaluators punish; what the AI must never do.
7. `## Working with the expert` – how the workspace assistant should help (what to propose, what to leave to the expert).

## Expert routing (deterministic, implemented in `Agents/ExpertMatcher.cs`)

For a routing rule (`owner` or one `contributors` entry):

| Factor | Score |
|---|---|
| Role is in `roles` | +10 |
| Role is in `fallbackRoles` | +5 |
| Each skill in `skills`: level ≥ minimum | +2 × level |
| Each skill below the minimum / not held | −3 / −5 |
| `same_industry`: past projects of the expert whose industry appears in the RFP | +3 each, max +6 |
| `same_technology`: technologies of the expert's past projects that appear in the RFP | +2 each, max +6 |
| `rfp_language`: RFP language not in the expert's languages | −8 |
| `free_capacity`: (100 − allocation) / 20 | 0 … +5 |
| Already owns sections in this project | −3 each; above `maxSectionsPerExpert` only if nobody else qualifies |

Candidates are experts with a matching role (the three roles in use are `bid_manager`, `solution_architect` and `project_manager`); if there are none, anyone holding one of the skills. An expert whose
`availableFrom` is after the task due date cannot be the owner (can be a backup). Owner = best eligible, backups =
next two. The reason shown in the UI lists the deciding factors, e.g.
"Project manager · delivery.planning L3 · delivered a comparable data platform (manufacturing) · 40 % free".

Questions on items listed under a contributor go to that contributor (`SectionQuestion.assigneeExpertId`); all
other questions go to the owner. Tasks are created per section and per person: the owner gets "Complete <section>",
each contributor gets "Answer N questions in <section>".
