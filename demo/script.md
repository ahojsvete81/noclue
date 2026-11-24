# Proposal Manager demo script (6–7 minutes)

**Story in one line:** Moravia Logistics sends a 6-page RFP with a deadline in four weeks. Proposal Manager drafts all 11 sections in a minute from the RFP and the Ardelin knowledge base, shows exactly what is still missing, routes each gap to the right expert, and the readiness bars go up as experts contribute.

## Before the demo

- Reset the database (`POST /api/admin/reset`) so the knowledge base is freshly seeded and no projects exist.
- Check the model connection: `GET /api/llm/ping`.
- Have these files ready in one folder:
  - `demo/rfp/rfp-moravia-logistics.md` (or the `.docx` if available)
  - `demo/materials/delivery-plan-similar-project.md`
  - `demo/materials/effort-estimate.md`
  - `demo/materials/azure-ad-sso-confirmation.md` (optional step)
- Persona switcher starts on **Tereza Nováková (bid manager)**.

## Cast (from the knowledge base)

| Persona | Role | Why they matter |
|---|---|---|
| Tereza Nováková | Bid manager | Creates the bid, owns cover letter, executive summary, understanding |
| Lukas Brenner | Solution architect | Owner of *Proposed solution*: Martin Dvořák is the better match but 100 % booked until 1 Dec 2026, so he becomes backup |
| Jana Svobodová | Senior project manager | Owner of *Delivery approach* and *Assumptions*; ran the comparable Danubia Freight project |
| Eva Marková | Legal counsel | Owner of *Legal remarks* |
| Petr Horák | Security architect | Confirms Entra ID SSO (optional step) |
| Lucie Benešová | Presales consultant | Owner of *References*; gets the ISO 9001 question |

---

## 0:00 – 0:30 · The problem

> "A bid like this takes us three weeks of chasing people. Half the time goes into finding out *what we don't know yet* and *who knows it*. Proposal Manager does that part in a minute."

## 0:30 – 1:15 · Create the project and upload the RFP

1. **New project**: name `MoLo Connect – customer portal`, customer `Moravia Logistics a.s.`, deadline `2026-12-04`, owner `Tereza Nováková`.
2. Upload `rfp-moravia-logistics.md`. Point at the file card: 6 pages detected.
3. Upload the Excel annex `annex-a-requirements-and-issues.xlsx`. Point at the file card: 5 sheets detected (requirements, current issues in long free text, monthly volumes, carriers).

> "The RFP: a customer portal for shipment tracking, SAP and carrier integration, Azure, Entra ID single sign-on, GDPR, and 24 months of support. Plus some contract terms our lawyers will love. And like every real tender, half of the substance sits in an Excel annex: five extra requirements that are not in the document, the customer's problems in their own words, and the volumes we must size for."

Later, in *Understanding of requirements* or *Proposed solution*, point at a source like `annex-a-requirements-and-issues.xlsx p.3` quoting ISS-03 (carriers outside CargoLink) or FR-16 (customs documents): the agent read the Excel rows, not just the PDF.

## 1:15 – 2:30 · Analyze and watch the live trace

3. Click **Analyze**. Keep the live trace visible.
4. Narrate what scrolls by:
   - section owners assigned by role, skill level and free capacity: *"Proposed solution → Lukas Brenner; Martin Dvořák is the better fit but fully booked until December, so he is the backup"*
   - knowledge base lookups per section (references, rate card, standard terms, security standard, …)
   - items rated `sourced` / `drafted` / `missing`, questions and tasks created

> "Every 'sourced' item carries a citation: an RFP page with a literal quote, or a knowledge-base document. If the model can't cite it, it is not allowed to call it sourced."

## 2:30 – 3:30 · The board

5. Open the board with the readiness bars. Expected picture:

| Section | Expected | Why |
|---|---|---|
| Understanding of requirements | high | Everything is in the RFP; the agent also spots **two contradictions** (go-live 30 June on p. 1 vs 1 September on p. 4; Azure West Europe in NFR-05 vs Germany West Central policy on p. 2) and turns them into clarification questions |
| References & credentials | high, one gap | Three approved logistics references (Danubia Freight, Alpenland Spedition, Silesia Retail); ISO 27001 valid – but **ISO 9001 expired on 30 June 2026**, which the RFP requires as pass/fail → question to Lucie |
| Risks, Assumptions | medium–high | Risk catalogue and assumptions catalogue in the KB |
| Proposed solution | medium | Azure blueprint and references cover portal, SAP and carrier integration; **SSO is only partial**: the KB security standard approves Okta only, the RFP demands Entra ID |
| Commercial offer | low–medium | Rate card and terms are there, but no effort estimate → no total |
| Legal remarks | low–medium | Our standard terms are known, but the client's terms deviate on liability, payment, IP and penalties – needs Eva |
| **Delivery approach & timeline** | **lowest** | The KB has the method and governance, but **no plan, no timeline, no effort** for anything like this |

6. Click a `sourced` item to show its citation; click a `missing` item to show the generated question.

> "Red is not failure. Red is a precise to-do list, already assigned to the right person."

## 3:30 – 5:15 · The project manager fills the biggest gap

7. Switch persona to **Jana Svobodová**. Show her task list: *Delivery approach & timeline*.
8. Open **Delivery approach & timeline**. Show the open questions (timeline vs deadline, resource plan, reusable plan).
9. Upload `delivery-plan-similar-project.md` and `effort-estimate.md` as section materials.
10. Type in the chat:

```
I've uploaded the delivery plan from Danubia Freight and our effort estimate for Moravia. Use them to write phases and milestones against Moravia's dates, the client dependencies and the resource plan per role and phase. The RFP says go-live by 30 June 2027 on page 1 but 1 September 2027 on page 4: plan the pilot for 20 customers on 30 June and the go-live for all customers on 1 September, and add that as a clarification question.
```

11. The assistant answers and proposes a **patch**. Show the diff summary and the item updates (phases, timeline, resource plan, reusable plan → sourced with the uploaded material as source).
12. Optional follow-up if time allows:

```
Add the activation of the SAP OData service for billing documents as a client dependency with a due date of 29 March 2027. It was five weeks late on Danubia.
```

13. Click **Accept**. The readiness bar for Delivery jumps (from the lowest to one of the highest).

> "The agent proposes, the expert decides. Nothing changed until Jana accepted it."

## 5:15 – 6:15 · Legal remarks

14. Switch persona to **Eva Marková**. Open **Legal remarks**.
15. Type:

```
Compare the contract terms in chapter 7 of the RFP with our standard terms and the negotiation playbook. For liability, payment, IP and penalties, write our deviation and the position we offer. Governing law is Czech in both, only the venue differs: Ostrava instead of Prague.
```

16. Show the proposed table: unlimited liability → cap 100 % (fallback 150 %); 60 days + 10 % retention → 30 days (45 days fallback); IP incl. pre-existing components → pre-existing stays with Ardelin with a perpetual licence; uncapped delay and SLA penalties → capped per playbook. Accept the patch.

> "Eva didn't have to read six pages to find the four clauses that matter. She spent her time on the position, not the search."

## 6:15 – 6:45 · Export

17. Back on the board (any persona): show the overall readiness, then **Export DOCX**. Open the file: all 11 sections in order, ready for the bid team's final edit.

## 6:45 – 7:00 · Close

> "Four weeks of chasing became a board that tells everyone what to do next. The knowledge base gets better with every bid – the Danubia plan Jana uploaded today is the reusable plan for the next one."

---

## Optional step (if time, or for Q&A): Entra ID SSO

- Persona **Lukas Brenner** → **Proposed solution** → upload `azure-ad-sso-confirmation.md`, then type:

```
Petr confirmed that we delivered Entra ID SSO on the Vltava Energie portal and approved a security standard exception. Update security and identity: NFR-08 fully compliant, NFR-09 compliant with a proof of concept in Discover, and add the client's Entra ID configuration as a dependency.
```

- Accept the patch: *Security and identity (SSO)* goes from partial to sourced.

## Fallbacks

- **Analyze slow or failing:** re-run on the same project (it resets sections and tasks), or re-analyze one section.
- **Patch 409 (version conflict):** someone edited the section meanwhile; ask the assistant again and accept the new patch.
- **Chat produces no patch:** follow up with `Please propose this as a patch.`
