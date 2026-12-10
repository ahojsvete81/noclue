---
key: commercial
title: Commercial offer
version: 1
learnedFrom: "Hackathon v1, hand-written; modelled on the Ardelin rate card 2026/27, the standard terms v4.2 and the Hofmann Menü-Manufaktur data warehouse tender"
owner:
  roles: [bid_manager]
  fallbackRoles: [project_manager]
  skills: { commercial.pricing: 2 }
  prefer: [free_capacity]
  maxSectionsPerExpert: 4
contributors:
  - items: [effort]
    roles: [project_manager]
    fallbackRoles: [solution_architect]
    skills: { delivery.planning: 2 }
    prefer: [same_industry, same_technology, free_capacity]
    why: "Effort must be the project manager's approved estimate, identical to the Delivery resource plan"
decisionItems: [pricing-model, effort, total, payment-terms, validity]
inputs:
  rfp: [price, pricing, budget, fixed price, milestone, monthly fee, support, day rates, change requests, price sheet, annex, EUR, VAT, payment, invoice, retention, in arrears, validity, valid for, indexation, travel, consumption costs, total price]
  kb: [rate_card, terms]
  pastProjects: true
  sections: [delivery]
---

## Purpose

Give the evaluator a price that is complete, in the format the RFP prescribes, arithmetically correct and
consistent with the plan, and give Ardelin a price that is approved, profitable and defensible. Price is usually the
heaviest evaluation criterion, and the commercial offer becomes part of the contract, so nothing here may be a
guess: rates come from the rate card, effort from an approved estimate, and the total is the sum of its lines.

## Output structure

Translate all headings into the proposal language and ALWAYS use the currency of the RFP (e.g. CZK / Kč for Czech
tenders, EUR for Eurozone tenders, CHF for Swiss tenders — never hardcode EUR when the RFP uses another currency).

```markdown
### Pricing model
Two or three sentences: e.g. fixed price for implementation invoiced per milestone, fixed monthly fee for support,
day rates for change requests – in the structure of the RFP's price sheet.

### Implementation effort by role
| Role | Person-days |
|---|---|
(identical to the Delivery resource plan)

### Implementation price by milestone
| Milestone | Share | Price (<RFP currency>, excl. VAT) | Invoice trigger |
|---|---|---|---|
| **Implementation total** | 100 % | | |

### Support fee
| Service | Monthly fee (<RFP currency>) | Months | Total (<RFP currency>) |
|---|---|---|---|

### Total price
| Component | <RFP currency> excl. VAT |
|---|---|
| Implementation | |
| Support (<n> months) | |
| **Total** | |

### Day rates for change requests
| Role | Day rate (<RFP currency>) |

### Payment terms
### Offer validity
### Commercial assumptions
Cloud consumption, travel, VAT.
```

NEVER include an "Internal – not for submission" block, HTML comments (`<!-- ... -->`), margin, risk premium, CFO
sign-off thresholds, or internal rate-card expiry dates inside the section content — put all internal pricing and
approval checks into `questions`. When effort or rates are missing, keep placeholder blocks compact instead of filling
every table cell with repeated `**[TBD]**` markers.

## Where to look

- **RFP:** the required price format (price sheet annex, milestone breakdown, support fee, day rates), currency and
  VAT, the support duration, payment and retention clauses, offer validity, indexation, travel rules, what the
  client pays directly (cloud consumption), the indicative budget (internal comparison only) and the price weight.
- **Knowledge base:** the rate card (day rates per role, volume discount, fixed-price risk premium, support fee rule,
  minimum margin, approval threshold, rate validity) and the standard terms (30 days payment, milestone invoicing,
  90 days validity, service credits).
- **Past projects:** effort and team size of comparable projects as a plausibility check, never as the estimate.
- **Other sections:** *Delivery* for phases, milestones and the resource plan; effort here must be identical.
- **Section materials:** an uploaded estimate or price sheet from the project manager or controller overrides all.

## How to rate each item

| Item | Sourced when | Drafted when | Missing when |
|---|---|---|---|
| pricing-model | It follows the RFP's mandated format and the rate card pricing rules, and the bid manager confirmed it | Model chosen by you from the RFP format | The RFP requires a model the rate card rules do not cover (e.g. outcome-based) and nobody decided |
| effort | Effort per role comes from the project manager's approved estimate or an uploaded estimate, identical to *Delivery* | Never draft effort | No estimate available |
| total | Every line is effort × rate-card rate with discount and premium per the pricing rules, the total equals the sum, all inputs are sourced, and the bid manager approved it | The calculation is complete from sourced effort and rates but not yet approved (note CFO sign-off above the threshold) | Effort or a rate is missing: show the formula with **[TBD]**, never a number |
| payment-terms | Standard terms apply and the RFP does not deviate, or the bid manager confirmed our response to the client's terms | The RFP deviates and our response is taken from the negotiation playbook but not approved | The client's terms fall into the playbook's "never accept" column and nobody decided |
| validity | The RFP's required validity is within our standard, or the bid manager confirmed a longer one | The RFP requires longer validity than our standard and we propose to accept it, unconfirmed | Validity would run beyond the rate card's validity and nobody decided on indexation |

All five items are decision items: the RFP tells us the format and the client's wishes; every price, effort and
term in this section is an Ardelin commitment.

## Questions to ask

- effort: "Please confirm implementation effort per role: <table>. Is this the same estimate as the Delivery
  resource plan?"
- total: "Implementation EUR <a> + support EUR <b> = EUR <total> excl. VAT, against an indicative budget of <range>.
  Do you approve this total and a risk premium of <x> %? It needs CFO sign-off above EUR 250,000."
- pricing-model: "The RFP asks for <format>. Which milestones carry payments, and with what share each?"
- payment-terms: "The client asks for <n> days and <retention>. Do we accept with the playbook uplift, propose
  <fallback>, or keep our standard 30 days?"
- validity: "The RFP requires validity of <n> days; our standard is 90 days. Do we accept <n> days?"

## Quality bar and pitfalls

- Never invent a rate, a discount, an effort figure or a total. Rates only from the rate card in force; effort only
  from an approved estimate.
- Total = sum of the lines; show the arithmetic in the internal block and check it twice. Monthly fee × months must
  equal the support total.
- Respect the RFP's format exactly (price sheet, milestone breakdown, currency, excl. VAT); a price in the wrong
  format may be excluded.
- Check the rate card's validity against offer validity and delivery period; add an indexation clause if work runs
  beyond it.
- Exclude what the client pays directly (e.g. cloud consumption) and say so.
- Payment terms here must match *Legal remarks*; a deviation stated in one and not the other is a contract risk.
- Never disclose margin, risk premium or the comparison with the client's budget in client-facing text.

## Working with the expert

Build the price from the rate card and the project manager's estimate, and present the internal build-up and the
client-facing tables side by side so the bid manager can approve in one step. Ask the project manager only for
effort, and the bid manager only for decisions (model, premium, payment and validity positions). If the total is far
above or below the client's indicative budget, say so internally and ask whether to revisit scope or premium; do not
change numbers yourself.
