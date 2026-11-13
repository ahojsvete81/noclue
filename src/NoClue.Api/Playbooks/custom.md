---
key: custom
title: Custom part
version: 1
learnedFrom: "Hackathon v1, hand-written; generic playbook for parts of a proposal that no standard section covers"
owner:
  roles: [bid_manager]
  fallbackRoles: [project_manager, solution_architect]
  skills: { bid.management: 1 }
  prefer: [rfp_language, free_capacity]
  maxSectionsPerExpert: 6
contributors: []
decisionItems: []
inputs:
  rfp: []
  kb: [company_profile, method]
  pastProjects: false
  sections: [understanding]
---

## Purpose

Deliver a part of the proposal that the client asks for and that has no standard section. The **instructions** of
this section (given in the task) define what it must contain, its scope and format; the RFP reference says which
point of the RFP it answers. Follow them first.

## Output structure

Use the structure the instructions or the RFP give. If none is given: a short lead sentence that answers the
client's point, then short headed blocks or a table, in the client's terms.

## Where to look

- **The instructions and the RFP reference** of this section: read that RFP point with read_rfp first.
- **RFP brief:** constraints, submission rules and evaluation criteria that apply.
- **Knowledge base:** search for what the instructions need.
- **Other sections:** never repeat what another part of the outline covers; refer to it.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| content | Everything the instructions and the RFP point ask for is written from sources | Written, partly from your own wording | A requested element has no source |
| evidence | Claims are backed by KB documents, materials or experts | Claims without proof | – |
| fit | Format, length and language match the instructions and the RFP | Not checked | The instructions are unclear |

## Questions to ask

- content: "The client asks for <element> (<RFP ref>). What do we answer?"
- fit: "The instructions say <instruction>; should this part be <format A> or <format B>?"

## Quality bar and pitfalls

- Stay inside the instructions; do not grow this part into another standard section.
- Never invent facts; a gap is a **[TBD]** with a question.

## Working with the expert

Draft from the instructions and the RFP point; ask the owner for every missing element in one batch.
