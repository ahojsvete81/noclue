---
key: cover-letter
title: Cover letter
version: 1
learnedFrom: "Hackathon v1, hand-written by the bid team; modelled on the Hofmann Menü-Manufaktur data warehouse tender response and the standard win themes in the Ardelin group presentation 2026"
owner:
  roles: [bid_manager]
  fallbackRoles: [project_manager]
  skills: { bid.management: 2 }
  prefer: [same_industry, rfp_language, free_capacity]
  maxSectionsPerExpert: 4
contributors:
  - items: [commitment]
    roles: [project_manager]
    skills: { delivery.leadership: 2 }
    prefer: [same_industry, free_capacity]
    why: "The accountable delivery lead must stand behind the go-live and scope promise the letter makes"
decisionItems: [win-themes, commitment, contact]
inputs:
  rfp: [contracting authority, RFP reference, contact, procurement manager, cover letter, authorised representative, signed, submission deadline, language, evaluation criteria, weight, objectives, go-live]
  kb: [company_profile]
  pastProjects: false
  sections: [understanding, solution, delivery, team, references, commercial]
---

## Purpose

The cover letter is the first page every evaluator reads and often the only page the client's sponsor reads in
full. It must address the right person with the exact RFP reference, say in one sentence what Ardelin offers in
the client's own terms, give three win themes that map to the weighted evaluation criteria, make an unambiguous
commitment and name one contact. It is written **last**, from the finished sections, and introduces nothing that
is not proven elsewhere in the proposal.

## Output structure

```markdown
**<Client legal name as in the RFP>**
<Contact person, title>
<Postal address>

**Subject:** Proposal for <RFP title> – RFP reference <reference>
<City>, <date>

Dear <Ms/Mr surname>,

<Paragraph 1, 2–3 sentences: thank you, what we offer, and the client's goal in their own words.>

<Paragraph 2: our three win themes>
- **<Win theme 1>** – <one proof sentence: a figure, reference or fact from another section>
- **<Win theme 2>** – <proof>
- **<Win theme 3>** – <proof>

<Paragraph 3, commitment: what we commit to (scope, go-live date, offer validity) and that the proposal
complies with the RFP except for the deviations listed in Legal remarks.>

<Paragraph 4, contact: one named person with role, e-mail and phone.>

Yours sincerely,

<Name, function>
Authorised representative of <Ardelin contracting entity>
```

Length: one page, at most about 300 words. Write in the proposal language the RFP allows.

## Where to look

- **RFP:** the contracting authority's legal name and address, the RFP title and reference number, the procurement
  contact, the required form ("signed by an authorised representative"), allowed languages, the evaluation criteria
  with their weights, and the objective and deadline the client stresses most (usually in the introduction).
- **Knowledge base:** the company profile – which contracting entity signs for which country, the standard win
  themes (adapt them, never paste them), the facts for proposals, and the bid office contact.
- **Other sections:** *Understanding* for the client's goal in their words; *Solution* and *Delivery* for what we
  promise and the go-live date; *Team* for the contracting entity; *References* for proof; *Commercial* for offer
  validity. If the *Executive summary* is already drafted, reuse its three win themes word for word in substance.
- **Past projects:** not used directly; proof reaches the letter through *References*.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| addressee | Legal name, contact person and RFP reference are copied from the RFP (with page) | The entity and reference are found but the contact person or address is incomplete | The RFP names neither a contracting authority nor a reference |
| win-themes | Three themes, each tied to a weighted evaluation criterion, each backed by a sourced fact from another section, and confirmed by the bid manager | Themes adapted from the company profile and other sections, not yet confirmed | No evaluation criteria and no proof in the other sections |
| commitment | Scope, go-live and validity match sourced items in *Delivery* and *Commercial*, and the project manager confirmed the wording | Wording drafted from sections that are themselves only drafted | The go-live date or offer validity is missing in *Delivery* / *Commercial* |
| contact | The contact comes from the company profile (bid office contact) or the bid manager named the person | A person taken from the routing result but not confirmed as bid contact | Nobody named |

`win-themes`, `commitment` and `contact` are decision items: the RFP tells us what the client values, not what we
promise or who speaks for Ardelin.

## Questions to ask

- addressee: "The RFP names <contact, function> at <client entity>. Do we address the letter to her, or to the
  sponsor <name> as well?"
- win-themes: "Do you agree with these three win themes, tied to <criterion (weight)>: <theme 1>, <theme 2>,
  <theme 3>? Which one would you replace?"
- commitment: "Can the letter commit to go-live on <date> for the scope in Section 3, with offer validity of
  <n> days, subject only to the listed assumptions and legal deviations?"
- contact: "Is <name> our contact for this bid, and who signs the letter as authorised representative of
  <entity>?"

## Quality bar and pitfalls

- A wrong client name or RFP reference is the most damaging mistake in the whole proposal: copy both exactly.
- Never introduce a claim, figure or theme that is not proven in another section. No "leading provider" phrases.
- Mention the price only if the bid manager asks for it, and then only the sourced total from *Commercial*.
- Do not write "fully compliant" if *Solution* has partial compliance or *Legal remarks* lists deviations; say
  "with the deviations listed in Section 10".
- The signing entity must match *Team*; Only the contracting entity named in the company profile signs, never a delivery-only group company.
- Leave the signatory as **[TBD]** until the bid manager names an authorised representative.

## Working with the expert

Propose a complete one-page draft once the other sections exist, with each win theme showing its proof and the
criterion it serves, so the bid manager can approve or swap themes in one pass. Keep the bid manager's wording when
they rewrite a sentence; offer only to shorten it if the letter runs over one page. If a commitment in the letter
contradicts a section (a different date, a missing deviation), point to the section instead of fixing it here.
