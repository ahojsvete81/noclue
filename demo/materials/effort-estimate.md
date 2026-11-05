# Effort estimate – MoLo Connect (Moravia Logistics a.s.)

Prepared by: Jana Svobodová (project manager), reviewed by Ondřej Král (commercial controller), 5 November 2026
Basis: Danubia Freight actuals (1,541 MD) adjusted for Moravia scope: reuse of the Azure reference architecture and the Alpenland carrier adapter pattern (−20 % Build), smaller migration, additional Polish language and Entra ID integration. Rates from the Ardelin rate card 2026/27.

## 1. Plan and milestones

| Phase | Period | Milestone |
|---|---|---|
| Mobilise | 11 Jan – 29 Jan 2027 (3 wks) | Kick-off 11 Jan 2027 |
| Discover & design | 1 Feb – 26 Mar 2027 (8 wks) | M1 Design acceptance – 26 Mar 2027 |
| Build release 1 – pilot scope (FR-01, 02, 04, 06, 09, 10, 11, 13, 14; Entra ID SSO) | 29 Mar – 4 Jun 2027 (5 sprints) | |
| Pilot UAT | 7 Jun – 25 Jun 2027 | M2 Pilot go-live with 20 customers – 30 Jun 2027 |
| Build release 2 (FR-03, 05, 07, 08, 12, 15; Entra External ID; load tests) | 7 Jun – 30 Jul 2027 (4 sprints) | |
| Transition (SIT, UAT, pen test, migration, training) | 2 Aug – 27 Aug 2027 | M3 Go-live for all customers – 1 Sep 2027 |
| Hypercare | 1 Sep – 30 Sep 2027 | M4 Hypercare exit – 30 Sep 2027 |
| Support | 1 Sep 2027 – 31 Aug 2029 (24 months) | Monthly service reports |

The plan meets both dates in the RFP: customers are live in the portal on 30 June 2027 (pilot, RFP p. 1), and the go-live for all customers is 1 September 2027 (RFP p. 4). To be confirmed with the client through a clarification question.

## 2. Effort per role and phase (person-days)

| Role | Rate (EUR) | Mobilise | Discover | Build | Transition + hypercare | Total MD | Cost (EUR) |
|---|---|---|---|---|---|---|---|
| Delivery lead | 1,150 | 3 | 6 | 16 | 5 | 30 | 34,500 |
| Project manager | 950 | 15 | 30 | 80 | 25 | 150 | 142,500 |
| Solution architect | 1,100 | 8 | 30 | 40 | 10 | 88 | 96,800 |
| Security architect | 1,100 | 2 | 8 | 10 | 4 | 24 | 26,400 |
| Cloud architect | 1,050 | 4 | 10 | 20 | 6 | 40 | 42,000 |
| Business analyst | 780 | 5 | 30 | 40 | 10 | 85 | 66,300 |
| UX/UI designer | 750 | 0 | 25 | 25 | 0 | 50 | 37,500 |
| Senior developer | 820 | 0 | 10 | 160 | 20 | 190 | 155,800 |
| Developer | 690 | 0 | 0 | 240 | 30 | 270 | 186,300 |
| Integration engineer | 860 | 0 | 10 | 110 | 15 | 135 | 116,100 |
| Test engineer | 620 | 0 | 5 | 90 | 35 | 130 | 80,600 |
| DevOps engineer | 800 | 6 | 8 | 40 | 12 | 66 | 52,800 |
| Total | | 43 | 172 | 871 | 172 | 1,258 | 1,037,600 |

Peak team during Build: 9.5 FTE.

## 3. Implementation price (fixed price)

| Item | EUR |
|---|---|
| Effort at list rates (1,258 MD) | 1,037,600 |
| Volume discount 7 % (≥ 1,000 MD) | −72,632 |
| Fixed-price risk premium 10 % | +96,497 |
| Fixed price implementation | 1,061,465 |

Milestone invoicing: M1 20 % (212,293) · M2 25 % (265,366) · M3 40 % (424,586) · M4 15 % (159,220).

## 4. Support (24 months from go-live)

| Monthly component | MD / month | EUR / month |
|---|---|---|
| Support engineer (L2/L3) | 10 | 6,500 |
| DevOps engineer | 3 | 2,400 |
| Solution architect | 1 | 1,100 |
| 24/7 on-call standby for severity 1 (NFR-13) | flat | 2,000 |
| Monthly support fee | | 12,000 |

24 months × EUR 12,000 = EUR 288,000.

## 5. Total

EUR 1,349,465 excluding VAT (implementation 1,061,465 + support 288,000) – inside the client's indicative budget of EUR 1.2–1.4 million. Change requests at rate-card day rates. Azure consumption excluded (paid by the client).
