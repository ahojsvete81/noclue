[page 1]

# Request for Proposal

## ERP modernisation, 24/7 support and production analytics on IBM i ("Project Keystone")

Contracting authority: Granitwerk Foods GmbH, Industriestrasse 44, 4600 Wels, Austria
RFP reference: GWF-IT-27-002
Issued: 16 November 2026
Contact: Markus Leitner, IT Procurement, it-tenders@granitwerk-foods.example

### 1. Introduction and background

Granitwerk Foods GmbH ("Granitwerk" or "the Client") produces chilled ready meals, soups and sauces for retail chains in Austria, Germany and the Czech Republic. We employ 1,100 people at three production plants (Wels, Passau and České Budějovice) and ship around 1,900 pallets per day.

Our business runs on an ERP system built in-house on IBM i (Power9, IBM i 7.4) over 25 years: about 4,800 RPG and CL programs, partly still in fixed-format RPG III, with 5250 green-screen user interfaces. The system covers order management, production planning, recipe management, batch traceability, warehouse and invoicing. It is reliable, but only two internal developers still know it in depth, and one of them retires in September 2027.

Production runs in three shifts, six days a week. A stopped ERP stops dispatch within two hours, and retail customers charge contractual penalties for late deliveries. Today we have no formal out-of-hours support.

Granitwerk invites qualified suppliers to submit a proposal for 24/7 application support, gradual modernisation of the IBM i ERP, and a production analytics solution, as described in this RFP.

### Key dates

| Milestone | Date |
|---|---|
| RFP issued | 16 November 2026 |
| Deadline for clarification questions | 11 December 2026 |
| Proposal submission deadline | 15 January 2027, 12:00 CET |
| Supplier workshops on site in Wels | 1–5 February 2027 |
| Contract start (target) | 1 April 2027 |

[page 2]

### 2. Objectives

1. Secure the operation of the ERP 24/7, with a defined response time for production-critical incidents.
2. Transfer the knowledge of the retiring developer before September 2027 and reduce dependency on individual people.
3. Modernise the user interface of the 25 most-used screens (warehouse, dispatch, production planning) to web or mobile without rewriting the business logic.
4. Convert the remaining RPG III code to modern free-format RPG step by step and introduce version control and automated deployment.
5. Give plant managers near-real-time production KPIs (OEE, scrap rate, batch yield) in Power BI.

### 3. Scope

#### 3.1 In scope

- **24/7 application support** for the IBM i ERP: incident management, problem management, small changes, monitoring of jobs and interfaces, on-call service.
- **Knowledge transfer** from internal developers, documentation of critical modules (production planning, batch traceability, EDI).
- **UI modernisation** of 25 green-screen programs to a browser-based interface usable on warehouse tablets.
- **Code modernisation** of approx. 1,300 RPG III programs to free-format RPG; introduction of Git-based version control and a CI/CD pipeline for IBM i.
- **Production analytics:** data extraction from IBM i (Db2 for i) and from the machine data system, data model, Power BI reports for 3 plants.
- **IBM i staffing:** option to provide 1–2 experienced RPG developers working in our team on a time-and-material basis.

#### 3.2 Out of scope

- Replacement of the ERP with a standard ERP package (evaluated and rejected in 2025).
- Hardware support of the Power servers (covered by the IBM hardware maintenance contract).
- Operation of the Windows and network infrastructure.

#### 3.3 Current IT landscape

- Two IBM Power9 servers (production and high-availability replica with MIMIX), IBM i 7.4, Db2 for i.
- EDI with 14 retail customers (EDIFACT ORDERS, DESADV, INVOIC) over a third-party EDI provider.
- Machine data collection system (MES-light) on SQL Server at each plant.
- Microsoft 365 and Power BI Pro; no data warehouse today.
- No source control for IBM i code; changes are moved manually between libraries.

[page 3]

### 4. Requirements

#### 4.1 Support service levels

| Priority | Definition | Response time | Workaround target |
|---|---|---|---|
| P1 | Production or dispatch stopped at any plant | 30 minutes, 24/7 | 4 hours |
| P2 | Important function impaired, workaround exists | 2 hours, Mon–Sat 06:00–22:00 | 1 working day |
| P3 | Minor issue or question | 1 working day | 5 working days |

- Support language: German for the service desk; English is acceptable for second and third level.
- Monthly service report with incidents, root causes and recurring problems.
- The supplier shall propose a monthly fixed fee including up to 40 hours of small changes.

#### 4.2 Modernisation requirements

| ID | Requirement | Priority |
|---|---|---|
| M-01 | Modernised screens keep the existing business logic and Db2 data unchanged | Must |
| M-02 | Screens usable on 10-inch rugged tablets with barcode scanners | Must |
| M-03 | Users can switch back to the 5250 screen during a transition period | Should |
| M-04 | Converted RPG code passes regression tests defined together with the Client | Must |
| M-05 | All IBM i source code under Git version control within 6 months of contract start | Must |
| M-06 | Automated build and deployment to test and production libraries | Should |

#### 4.3 Analytics requirements

| ID | Requirement | Priority |
|---|---|---|
| A-01 | OEE, scrap rate and batch yield per line and shift, refreshed at least every 15 minutes | Must |
| A-02 | Batch traceability report from raw material to customer delivery in under 10 seconds | Must |
| A-03 | Data platform on Microsoft Azure (Austria/Germany region) or on premises | Must |
| A-04 | Plant managers can build their own reports on a curated data model | Should |

[page 4]

### 5. Non-functional requirements

- **Food safety:** batch traceability must remain complete and auditable at all times (IFS Food version 8 and BRCGS audits). Any change to traceability programs requires a documented test and sign-off by our quality manager.
- **Security:** remote access only through our VPN with multi-factor authentication; named user accounts; no shared passwords; all access logged.
- **Change windows:** production changes only on Sundays 06:00–14:00, except emergency fixes.
- **Continuity:** the supplier must name at least three people who are able to support the critical modules after knowledge transfer.

### 6. Project timeline

| Phase | Content | Target |
|---|---|---|
| Transition | Knowledge transfer, monitoring set-up, support start | April–June 2027 |
| 24/7 support | Full service levels active | from 1 July 2027 |
| Modernisation wave 1 | Version control, CI/CD, 10 warehouse and dispatch screens | December 2027 |
| Production analytics | KPIs for all 3 plants | March 2028 |
| Modernisation wave 2 | Remaining 15 screens, RPG III conversion | December 2028 |

### 7. Contract terms

- Contract under Austrian law, place of jurisdiction Linz.
- Minimum contract term for support: 36 months, then yearly renewal; notice period 6 months.
- **Service credits:** 5 % of the monthly fee for every P1 incident where the response time is missed, capped at 25 % of the monthly fee.
- **Liability:** limited to the annual contract value, except for gross negligence and wilful misconduct.
- **Key personnel:** the named lead IBM i architect may only be replaced with the Client's approval.
- **Prices:** fixed for the first 24 months; afterwards adjustment by the Austrian consumer price index (VPI) at most once a year.
- **Payment terms:** 30 days from invoice.

### 8. Proposal content and evaluation

The proposal shall contain: cover letter, executive summary, understanding of the needs, proposed solution, delivery and transition approach, team with CVs, references (at least two IBM i support or modernisation projects, ideally in manufacturing or food), assumptions and risks, commercial offer, comments on contract terms.

| Criterion | Weight |
|---|---|
| Support model and continuity | 30 % |
| Modernisation approach | 20 % |
| Team and references | 20 % |
| Price (total cost over 3 years) | 25 % |
| Analytics approach | 5 % |

### 9. Submission instructions

- Proposals shall be submitted to it-tenders@granitwerk-foods.example by 15 January 2027, 12:00 CET.
- Format: one PDF (maximum 40 pages excluding CVs) plus price sheet as Excel. Language: German or English.
- Proposals must remain valid for 90 days.
