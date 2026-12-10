---
key: references
title: References & credentials
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the Ardelin reference documents, the certificate register and the case studies in the group presentation 2026"
owner:
  roles: [solution_architect]
  fallbackRoles: [bid_manager]
  skills: { presales.references: 2 }
  prefer: [same_industry, rfp_language, free_capacity]
  maxSectionsPerExpert: 4
contributors:
  - items: [certifications]
    roles: [bid_manager]
    skills: { security.compliance: 2 }
    prefer: [free_capacity]
    why: "The bid lead confirms certificate scope, entity coverage and validity with the ISMS owner; certificates are often pass/fail"
decisionItems: [reference-1, reference-2, reference-3, certifications]
inputs:
  rfp: [references, reference projects, last five years, comparable, logistics, SAP, customer portal, integration platform, reference contact, qualification criteria, pass/fail, certificate, ISO/IEC 27001, ISO 9001, copies attached, turnover]
  kb: [reference, certificate, company_profile]
  pastProjects: true
  sections: []
---

## Purpose

Prove with verifiable facts that Ardelin has delivered comparable work, and that it holds the certificates the RFP
demands. References and certificates are frequently pass/fail qualification criteria: one expired certificate or
one reference outside the time window can exclude the bid before the solution is read. Every reference therefore
needs an explicit relevance statement that maps it to the RFP's requirements.

## Output structure

Translate all headings into the proposal language. Only render the full reference template below for references that
actually exist and are approved for quoting in the KB or uploaded materials. For missing required reference slots
(when no approved comparable reference exists in the KB), do NOT generate empty 15-cell tables full of `**[TBD]**`:
write ONE concise placeholder bullet or paragraph per missing slot stating exactly what the RFP requires (scope,
minimum value, time window, contact details) and ask the expert to upload or select it.

```markdown
### Reference 1 – <Client>: <project> (<years>)
| Client | Industry | Period | Ardelin entity | Contract value | Reference contact |
|---|---|---|---|---|---|
**Challenge.** One or two sentences.
**Solution.** Two or three sentences.
**Results.** Two or three bullets with figures.
**Relevance for <client>.** Bullets, each naming the RFP requirement or criterion it proves.

### Reference 2 – ...
### Reference 3 – ...

### Relevance overview
(Include only when at least one approved reference is present.)
| RFP requirement / criterion | Ref 1 | Ref 2 | Ref 3 |
|---|---|---|---|

### Certifications
| Certificate | Number | Entities covered | Scope | Valid until | Copy attached |
|---|---|---|---|---|---|
(If no certificate is on record yet, write one concise **[TBD: ...]** line naming the required certificates / partner
letters instead of a multi-row empty table.)
```

Length: about half a page per approved reference plus the summary tables. Order references by relevance, not by date.

## Where to look

- **RFP:** the reference requirements (number, time window, comparability: industry, solution type, technology),
  whether references must be from the contracting entity, required reference contacts, qualification criteria
  (certificates, turnover) and the evaluation weight of references.
- **Knowledge base:** approved reference documents (challenge, solution, results, contact rules), certificate
  documents with `validUntil` and the register notes, the company profile (turnover, entities).
- **Past projects:** only records with `referenceApproved: true` may be named. A non-approved project may be cited
  anonymised only if its record explicitly allows it (e.g. "a Czech energy utility"), and never counts towards a
  minimum number of named references.
- **Other sections:** none required; if *Solution* is available, use its components to sharpen relevance.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| reference-1 | An approved reference document or approved past project, within the RFP's time window and comparability rule, with facts copied from that record | The project is approved but has no reference document, or it is borderline on the time window or comparability | No approved comparable reference is left for this slot |
| reference-2 | Same as reference-1, for a different project | Same as reference-1 | Same as reference-1 |
| reference-3 | Same as reference-1, for a different project | Same as reference-1 | Same as reference-1 |
| relevance | Every statement links a fact from the reference to a quoted RFP requirement or criterion | Relevance asserted in general terms | No reference selected |
| certifications | Each certificate the RFP demands is in the register, covers the contracting entity, and is valid beyond the submission deadline | The certificate exists but validity during the contract, entity coverage or surveillance status needs confirmation | A demanded certificate is expired, not in the register, or does not cover the contracting entity |

`reference-1`, `reference-2`, `reference-3` and `certifications` are decision items: the RFP says what proof it
wants, it is never itself proof that we have it.

## Questions to ask

- reference-1/2/3: "Is <client> still willing to act as a reference and take a call between <dates>? May we quote
  the contract value of <amount>?"
- reference-1/2/3: "The RFP asks for references from the last <n> years; <project> ended in <year>. Does it still
  qualify, or do we use <alternative>?"
- relevance: "Is this the strongest relevance point of <project> for this client: <statement>?"
- certifications: "The register shows <certificate> valid until <date>, before the submission deadline. Has the
  renewed certificate been issued, and can we attach a copy by <date>?"
- certifications: "The RFP asks for <certificate> of the contracting entity <entity>. Does our certificate scope
  cover <entity>?"

## Quality bar and pitfalls

- Never name a client whose project is not approved as a reference; never use a stopped pilot as a reference.
- Copy figures exactly from the reference record. No rounding up, no combining results from two projects.
- Count the time window back from the submission deadline, and check whether the RFP means start or end date.
- Check every `validUntil` against the submission deadline and the contract period. An expired certificate is a
  pass/fail problem: escalate it to the bid manager immediately, do not just mark it missing.
- If references must come from the contracting entity, check each reference's Ardelin entity.
- A relevance statement that does not name an RFP requirement is filler; evaluators skip it.

## Working with the expert

Propose the three best approved references with a relevance score and the RFP requirements each one covers, and let
the solution architect swap or reorder them. Draft relevance statements from the reference records and the RFP; ask the solution architect to
confirm reference contacts and whether a contract value may be quoted. For certificates, show the register data
(number, entities, valid until) and ask only about the ones that are expired, close to expiry or unclear in scope.
