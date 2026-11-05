---
key: team
title: Team & organisation
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the company profile and the project governance model"
owner:
  roles: [project_manager]
  fallbackRoles: [bid_manager]
  skills: { delivery.leadership: 2 }
  prefer: [same_industry, free_capacity, rfp_language]
  maxSectionsPerExpert: 4
contributors:
  - items: [contracting-entity]
    roles: [bid_manager]
    skills: { legal.contracts: 2 }
    prefer: [rfp_language]
    why: "The signing entity determines governing law and must match the Legal remarks"
decisionItems: [contracting-entity, named-experts, availability]
inputs:
  rfp: [team, organisation, CV, key personnel, named experts, project manager, solution architect, security lead, must speak, language, on-site, availability, replacement, subcontractor, steering committee, governance]
  kb: [company_profile, method]
  pastProjects: true
  sections: [delivery]
---

## Purpose

Show the evaluator who exactly will do the work, that these people have done it before, that they are available
from the project start, and which Ardelin entity is legally responsible. Evaluators score named experts against the
RFP's role and language requirements and check CVs; a famous name who is not available is a risk, not a strength.

## Output structure

```markdown
### Contracting entity
One paragraph: entity name, registered office, registration number; delivery centres involved; any internal
subcontractor (a group delivery company) named as such.

### Key people
| Project role | Name | Ardelin function | Location | Languages | Relevant experience | Allocation |
|---|---|---|---|---|---|---|

### Roles and responsibilities
| Responsibility | Ardelin role | Client role |
|---|---|---|

### Governance
| Body | Ardelin members (named) | Client members | Frequency |
|---|---|---|---|
Escalation path in one or two lines.

### Availability and continuity
Availability from <start date>, named backup for each key role, rule for replacing key people.
CVs: list of attached CVs (Annex).
```

Length: one to two pages plus CVs.

## Where to look

- **RFP:** required roles and CVs, language requirements per role ("the project manager must speak …"), on-site
  expectations, rules on key personnel and their replacement, subcontractor rules, the client's own team and
  governance expectations, project start date.
- **Routing result:** the experts assigned to this project's sections (owners and backups) – the only source of
  names. Use their role, skills, languages, allocation and `availableFrom` as recorded.
- **Knowledge base:** the company profile (contracting entities and their use per country, delivery centres; never
  contract through a delivery-only group company), the delivery framework (standard roles) and the governance model
  (bodies, frequencies, escalation).
- **Past projects:** experience lines for each person come from the past projects they worked on (`expertIds`),
  only approved references by name.
- **Other sections:** *Delivery* for the resource plan (roles, phases, effort) – the team must match it.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| contracting-entity | The entity follows from the company profile's rule for the client's country, or the bid manager confirmed it | Chosen by country rule but the client operates in several countries or the RFP is unclear | The client's country or legal seat is unknown |
| named-experts | Each person comes from the routing result and the project manager confirmed them for the role | Names taken from the routing result, not yet confirmed | A role the RFP requires (e.g. with CV) has no routed person |
| responsibilities | Derived from the delivery framework roles and the client responsibilities quoted in the RFP | Generic split of responsibilities | – (always at least drafted) |
| governance-structure | The governance model is adapted to the RFP and Ardelin members are named | Bodies listed but members or frequency not yet confirmed | – |
| availability | The delivery lead confirmed each named expert's allocation from the project start | Availability read only from allocation and `availableFrom` data | A named expert is available only after the project start, or their free capacity is below what the plan needs |

`contracting-entity`, `named-experts` and `availability` are decision items: who signs and who we commit to the
client are Ardelin decisions, whatever the RFP asks for.

## Questions to ask

- named-experts: "Routing proposes <name> as <project role> (<reason>). Do you confirm <name> for this project?"
- availability: "<name> is <x> % allocated and available from <date>; the project starts on <start date>. Can we
  commit <n> days per week from the start, and who is the backup?"
- contracting-entity: "The client is in <country>, so the company profile points to <entity>. Do we contract
  through <entity>, with <group delivery company> as internal subcontractor?"
- governance-structure: "Can you confirm the Ardelin members of the steering committee and project board:
  <names>?"
- responsibilities: "Is anything in this split of responsibilities wrong for this client: <list>?"

## Quality bar and pitfalls

- Never invent a person, a certification or an experience line. Names only from the routing result; experience only
  from bios and past-project records.
- Check every RFP requirement per role: language, certification, years of experience. If the routed person does not
  meet it, say so and ask; do not drop the requirement.
- An expert whose `availableFrom` is after the project start can be a reviewer, not a key person.
- Team size and roles must match the *Delivery* resource plan and the *Commercial* effort.
- A delivery-only group company never contracts with clients; mention it only as an internal delivery centre.
- Do not put internal allocation percentages for other clients into the proposal; state availability for this
  project.

## Working with the expert

Propose the key-people table from the routing result, with the deciding factors (role, skills, experience,
languages, free capacity) visible, so the project manager can confirm or swap a person in one answer. If the delivery
lead names someone not in the routing result, ask for the person's role and availability and add them with the
delivery lead as source. Keep CVs as attachments; offer to write a three-line profile per person from the bio.
