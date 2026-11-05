# Delivery plan – Danubia Freight track & trace portal (actuals)

Project: Track & trace customer portal, Danubia Freight GmbH (KB project 1)
Contracting entity: Ardelin s.r.o. Delivery: February 2023 – March 2024 (in support since)
Prepared by: Jana Svobodová, project manager, 5 November 2026 – shared as a reusable plan for portal + SAP + carrier bids

## 1. Context

Customer portal for 2,300 business customers: shipment tracking, ETA, POD and invoice download, customer user management, public APIs. Integrations with SAP S/4HANA (OData) and a telematics feed. Delivered with the Ardelin Delivery Framework (fixed phases and gates for the client, two-week sprints inside Build). Fixed price, milestone invoicing.

## 2. Phases and milestones (planned vs actual)

| Phase | Planned | Actual | Gate / milestone |
|---|---|---|---|
| Mobilise | 6 Feb – 24 Feb 2023 (3 wks) | as planned | Kick-off, project charter, access to SAP test system |
| Discover & design | 27 Feb – 21 Apr 2023 (8 wks) | ended 28 Apr (+1 wk) | M1 Design acceptance – architecture, API contracts, backlog, release plan |
| Build – release 1 (tracking, documents, user mgmt) | 2 May – 6 Oct 2023 (11 sprints) | as planned | Sprint reviews every 2 weeks |
| Pilot | 16 Oct – 15 Dec 2023 | as planned | M2 Pilot go-live with 25 customers |
| Build – release 2 (notifications, APIs, dashboards) | 16 Oct 2023 – 26 Jan 2024 (7 sprints) | as planned | |
| Transition (SIT, UAT, pen test, migration, training) | 29 Jan – 1 Mar 2024 | as planned | M3 Go-live for all customers on 4 March 2024 |
| Hypercare | 4 – 29 Mar 2024 | as planned | M4 Hypercare exit, hand-over to support |

Total: 13 months from kick-off to go-live; go-live on the contractual date.

## 3. Team and effort per role (actual person-days)

| Role | Mobilise | Discover | Build | Transition + hypercare | Total MD |
|---|---|---|---|---|---|
| Delivery lead | 4 | 8 | 18 | 6 | 36 |
| Project manager | 15 | 35 | 105 | 35 | 190 |
| Solution architect | 10 | 40 | 55 | 15 | 120 |
| Security architect | 2 | 10 | 12 | 6 | 30 |
| Cloud architect | 5 | 12 | 28 | 10 | 55 |
| Business analyst | 5 | 40 | 50 | 15 | 110 |
| UX/UI designer | 0 | 35 | 35 | 0 | 70 |
| Senior developer | 0 | 10 | 200 | 30 | 240 |
| Developer | 0 | 0 | 290 | 40 | 330 |
| Integration engineer | 0 | 10 | 120 | 20 | 150 |
| Test engineer | 0 | 5 | 100 | 45 | 150 |
| DevOps engineer | 5 | 8 | 35 | 12 | 60 |
| Total | 46 | 213 | 1,048 | 234 | 1,541 |

Core team of 9 FTE during Build (PM, SA, BA, 2 senior developers, 2 developers, integration engineer, test engineer), with part-time delivery lead, security, cloud, UX and DevOps.

## 4. Client dependencies that mattered

1. SAP OData for billing documents was not activated at kick-off; the client's SAP team delivered it 5 weeks late. Mitigated by building against a mock service. → Make it a dated client dependency (needed by the start of Build).
2. Test data with realistic shipments and documents from the SAP acceptance system (needed in Discover).
3. Product owner available 50 % and key users for two 3-week UAT windows.
4. Client network team: VPN / ExpressRoute from Azure to the on-premises SAP system (lead time 6 weeks).
5. Client identity team for the SSO configuration (lead time 3 weeks per environment).

## 5. Governance used

Monthly steering committee, weekly project board, sprint reviews every two weeks with key users, bi-weekly design authority. Weekly RAG status report; RAID log in the shared project workspace.

## 6. Lessons learned for similar bids

- A pilot with 20–25 customers before the full go-live caught 40 % of the defects found in transition and was the single most valuable step.
- Plan the carrier/telematics integration spike in the first two sprints of Build; message quality issues surfaced late.
- Reusing the Azure reference architecture and the adapter framework from this project should save 15–20 % of Build effort on the next comparable project.
