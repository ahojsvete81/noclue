---
key: enablement
title: Enablement & handover
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on enablement requests in a DWH/BI pilot invitation (client builds further reports on their own) and exit requirements of a formal RFP"
owner:
  roles: [project_manager]
  fallbackRoles: [solution_architect]
  skills: { delivery.planning: 2 }
  prefer: [rfp_language, free_capacity]
  maxSectionsPerExpert: 5
contributors:
  - items: [self-service]
    roles: [solution_architect]
    skills: { architecture.solution: 2 }
    why: "What the client can build on their own depends on the platform and its tools"
decisionItems: [training-plan]
inputs:
  rfp: [training, Schulung, enablement, knowledge transfer, Wissenstransfer, documentation, Dokumentation, self-service, own reports, handover, exit, another supplier, operate independently, train the trainer]
  kb: [method]
  pastProjects: true
  sections: [delivery, solution]
---

## Purpose

Show how the client becomes able to work without us: who is trained in what, what documentation they get, how
knowledge moves to their people, and how a handover or exit works. Clients that want to build reports or run the
platform themselves score this explicitly.

## Output structure

```markdown
### Goal
One or two sentences: what the client can do on their own after the project.

### Training plan
| Audience | Content | Format | Effort / sessions | When |
|---|---|---|---|---|

### Documentation
List of documents delivered (architecture, operations runbook, data model, user guides).

### Knowledge transfer
How it works in the project (pairing, reviews, shadowing), with milestones.

### Handover and exit
How the client or another supplier takes over; what we hand over (code, IaC, documentation, access).
```

Length: one to two pages.

## Where to look

- **RFP:** what the client wants to do on their own, training or documentation requirements, exit or handover
  clauses, language of documentation.
- **Delivery section:** phases and milestones the training and knowledge transfer must fit into.
- **Solution section:** the tools the client will use.
- **Knowledge base:** the delivery framework (enablement and handover steps).

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| training-plan | Audiences and effort come from the RFP and the project manager confirmed the effort | Plan proposed by you | The RFP asks for training but the audience is unknown |
| documentation | Deliverables follow the delivery framework | Generic list | – |
| knowledge-transfer | Approach from the delivery framework, adapted to the client's roles | Generic approach | – |
| self-service | Capabilities follow from the solution's tools and the RFP's goal | Assumed | The RFP's self-service goal conflicts with the solution |
| exit-handover | Follows the RFP's exit requirement and the delivery framework | Generic | The RFP has exit requirements nobody addressed |

## Questions to ask

- training-plan: "How many people of the client do we train, in which roles, and how many days do we plan?"
- self-service: "The client wants to build further reports alone. Which tools and skills do we hand over?"
- exit-handover: "Do we commit to a handover to another supplier, and what is in scope?"

## Quality bar and pitfalls

- Training effort is effort: it must appear in the delivery plan and the commercial offer.
- Do not promise self-service the chosen tools cannot deliver.

## Working with the expert

Draft the plan from the RFP and the delivery framework, ask the project manager for the effort in one question,
and keep the plan consistent with the delivery section.
