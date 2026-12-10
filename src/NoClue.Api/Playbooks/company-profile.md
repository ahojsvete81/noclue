---
key: company-profile
title: Company profile & qualification
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the company data packages requested in a DWH/BI pilot invitation and the pass/fail qualification criteria of a formal RFP"
owner:
  roles: [bid_manager]
  fallbackRoles: [project_manager]
  skills: { bid.management: 2 }
  prefer: [rfp_language, free_capacity]
  maxSectionsPerExpert: 5
contributors:
  - items: [certifications, partner-status]
    roles: [solution_architect]
    skills: { security.compliance: 2 }
    why: "Certificates and technology partner levels must be confirmed by someone who knows their scope and validity"
decisionItems: [key-figures, ownership, qualification-evidence]
inputs:
  rfp: [company, founding, employees, revenue, turnover, shareholder, ownership, group, certificate, ISO, partner, partner status, qualification, pass/fail, eligibility, brochure, company data, references of similar size]
  kb: [company_profile, certificate, partnership]
  pastProjects: false
  sections: []
---

## Purpose

Give the evaluator exactly the company data they asked for and prove every pass/fail criterion. In formal tenders a
missing certificate or turnover figure excludes the bid before any quality scoring; in private invitations the
company package decides who is invited to the workshop. Precision beats marketing here.

## Output structure

Translate ALL headings into the proposal language (never leave English headings like "at a glance" in a Czech or
German proposal). Use confirmed company facts from the KB (such as founding year 1992, 250+ employees, locations,
400+ projects, Microsoft competencies) where relevant instead of marking them `[TBD]`. NEVER write internal self-audit
disclaimers (such as "our internal documents confirm we hold no ISO/SOC certificate") in client-facing prose — state
confirmed credentials positively and mark missing required attachments with a concise **[TBD: ...]** plus a question.

```markdown
### <Company> overview
Three to five sentences: who we are, group structure, what we do that matters for this client.

### Key figures
| Figure | Value | Source / as of |
|---|---|---|
One row per figure the client asks for (founding year, employees by area, revenue per requested year, locations).

### Legal entity and ownership
Contracting entity, registered office, group and ownership structure.

### Certificates and partner status
| Certificate / partner programme | Holder entity | Scope | Valid until |
|---|---|---|---|

### Qualification criteria
| Criterion (as in the RFP) | Our evidence | Attachment |
|---|---|---|
```

Length: one to two pages. Use the client's wording for each requested figure and criterion.

## Where to look

- **RFP:** every list of requested company data (often in the invitation letter or the participation conditions),
  qualification / eligibility criteria, required attachments and forms, requested partner statuses per technology.
- **Knowledge base:** company profiles (group, entities, locations, offering), the certificates and partnerships
  document, the delivery framework for the process / project model if the client asks for it.
- **RFP brief:** qualification criteria and submission rules.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| company-overview | Written from the company profile documents | Generic description | – |
| key-figures | Every figure the client asks for comes from a KB document or the bid manager | Some figures from the KB, others not confirmed | A requested figure (e.g. revenue of a requested year) is in no source |
| ownership | Entity and structure from the company profile, confirmed by the bid manager | From the profile, not confirmed | The contracting entity is unclear |
| certifications | Each certificate from the certificates document with holder entity and validity | Listed without validity or holder | The RFP requires a certificate we have no record of |
| partner-status | Each requested partner status from the partnerships document | Mentioned in marketing material only | A requested partner status has no record |
| qualification-evidence | Every pass/fail criterion has evidence from the KB or the bid manager | Evidence for some criteria | A criterion cannot be met or evidenced |

`key-figures`, `ownership` and `qualification-evidence` are decision items: what we declare as a company is signed off
by the bid manager.

## Questions to ask

- key-figures: "The client asks for <figure> for <years>. Which values do we state, and as of which date?"
- qualification-evidence: "The RFP requires <criterion> (<RFP ref>). Do we meet it, and which document is the proof?"
- certifications: "Which entity holds <certificate>, and until when is it valid? The client needs a copy."
- partner-status: "The client asks for partner status for <technology>. What is our current level?"
- ownership: "Do we bid as <entity>, and how do we describe the ownership structure?"

## Quality bar and pitfalls

- Never invent a figure, a certificate or a partner level. A missing figure is a **[TBD]** with a question.
- A certificate held by another group company does not qualify the contracting entity unless the RFP allows it;
  say which entity holds it.
- Expired certificates are not proof.
- Answer every requested item in the client's order and wording, even if the answer is "not applicable".

## Working with the expert

Draft the tables from the KB, mark every figure that needs sign-off, and ask the bid manager for all open figures in
one batch. When an answer gives a figure, propose it as a patch with the answer as source.
