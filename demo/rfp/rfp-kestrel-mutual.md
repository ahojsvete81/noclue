[page 1]

# Request for Proposal

## Claims intelligence platform and AI claims assistant ("ClaimSight")

Contracting authority: Kestrel Mutual Insurance AG, Seefeldstrasse 211, 8008 Zürich, Switzerland
RFP reference: KMI-PROC-2026-031
Issued: 9 November 2026
Contact: Dr. Annika Vogt, Head of Strategic Sourcing, sourcing@kestrel-mutual.example

### 1. Introduction and background

Kestrel Mutual Insurance AG ("Kestrel" or "the Client") is a mutual property and casualty insurer serving private households and small businesses in Switzerland and Austria. With 920 employees and 640,000 policies, we settle about 145,000 claims per year, mainly household contents, motor, building and travel.

Our claims data sits in three places: the core claims system (Guidewire ClaimCenter, on premises), a 15-year-old SQL Server data warehouse that is reloaded every night in 9 to 11 hours, and many Excel files kept by the claims teams. Management reports arrive with a delay of up to five working days, fraud indicators are checked manually on a sample of claims only, and handlers spend on average 22 minutes per claim searching policy wordings, earlier correspondence and internal guidelines.

The Executive Board has approved the ClaimSight programme with two goals: a modern, governed claims data platform on Microsoft Azure, and an AI assistant that helps claims handlers find information and draft correspondence faster, always with a human making the decision.

Kestrel invites qualified suppliers to submit a proposal for the design, implementation and 18 months of support of the ClaimSight platform, as described in this RFP.

### Key dates

| Milestone | Date |
|---|---|
| RFP issued | 9 November 2026 |
| Deadline for clarification questions | 30 November 2026, 17:00 CET |
| Answers to clarification questions published | 4 December 2026 |
| Proposal submission deadline | 18 December 2026, 12:00 CET |
| Supplier presentations (shortlist) | 13–15 January 2027 |
| Contract signature (target) | 12 February 2027 |
| Go-live of data platform (Release 1) | 30 June 2027 |
| Go-live of AI claims assistant (Release 2) | 30 September 2027 |

[page 2]

### 2. Objectives

1. Reduce the delay of claims management reporting from five working days to the next morning (data no older than 24 hours).
2. Replace the nightly 9–11 hour warehouse reload with incremental loads finishing in under 2 hours.
3. Give actuaries and the fraud team self-service access to curated claims data in Power BI.
4. Cut the time a handler spends searching for information by at least 40 %, measured on a pilot group of 30 handlers.
5. Score every new claim with fraud indicators instead of a 5 % manual sample.

### 3. Scope

#### 3.1 In scope

- Architecture, design and implementation of a lakehouse-based claims data platform on Microsoft Azure (Microsoft Fabric or Azure Databricks; the supplier shall recommend and justify one).
- Migration of the existing SQL Server data warehouse content (approx. 4 TB, 12 years of history) and of 38 existing Power BI reports.
- Integration of Guidewire ClaimCenter, the policy administration system (in-house, Oracle database), the payment system and an external weather data feed.
- An AI claims assistant for handlers (Release 2): question answering over policy wordings, claims guidelines and the claim file, with source references; drafting of customer letters for handler review; summarising long claim histories.
- Fraud indicator scoring based on business rules and a machine learning model, with explanations visible to the fraud team.
- Data governance: data catalogue, lineage, role-based access, data quality monitoring.
- Training of 12 key users and 3 internal data engineers; documentation in English.
- 18 months of application support and platform operation after Release 2.

#### 3.2 Out of scope

- Replacement or upgrade of Guidewire ClaimCenter.
- Automated claim decisions without human approval. The AI assistant must never approve, reject or pay a claim.
- Customer-facing chatbots (planned as a separate project in 2028).

#### 3.3 Current IT landscape

- Microsoft 365 and Entra ID for all employees; an Azure landing zone exists (Switzerland North region), managed by our internal cloud team.
- Guidewire ClaimCenter 10 on premises, reachable through a site-to-site VPN.
- SQL Server 2016 data warehouse with SSIS packages (approx. 340 packages) and SSAS tabular models.
- Power BI Pro for 260 users; no Premium or Fabric capacity yet.

[page 3]

### 4. Functional requirements

| ID | Requirement | Priority |
|---|---|---|
| F-01 | Incremental ingestion of claims, policy and payment data at least every 4 hours | Must |
| F-02 | Curated claims data model (claim, exposure, reserve, payment, party, policy) with 12 years of history | Must |
| F-03 | Migration of 38 Power BI reports with reconciled figures (difference < 0.1 % on paid and reserved amounts) | Must |
| F-04 | Data quality rules with alerts to data owners | Must |
| F-05 | AI assistant answers handler questions with references to the exact source paragraph | Must |
| F-06 | AI assistant drafts customer letters in German, French and English for handler review | Must |
| F-07 | Summary of a claim file of up to 300 documents in under 60 seconds | Should |
| F-08 | Fraud indicators for every new claim, with top-3 reasons shown in plain language | Must |
| F-09 | Feedback button for handlers on every AI answer, reported monthly | Should |
| F-10 | Weather data enrichment for storm and hail claims | Could |

### 5. Non-functional requirements

- **Data residency:** all data, including prompts and AI model processing, must remain in Switzerland or the EU. Use of Azure OpenAI in a Swiss or EU region is acceptable.
- **Regulation:** the solution must support compliance with the Swiss Federal Act on Data Protection (revFADP), GDPR for Austrian customers and FINMA Circular 2018/3 on outsourcing. The supplier shall describe how it supports Kestrel's FINMA outsourcing notification.
- **Security:** single sign-on with Entra ID, role-based access down to row level for claims of employees and VIP customers, encryption at rest and in transit, private endpoints, no public data endpoints.
- **AI safety:** the assistant must not answer from outside the approved sources; every answer shows sources; personal data must not be used to train any model; prompt and response logs are kept for 12 months.
- **Availability:** 99.5 % during business hours (Mon–Fri 07:00–19:00 CET) for the assistant; data refresh completed by 06:00 on working days.
- **Performance:** assistant answers within 8 seconds for 95 % of questions with 150 concurrent users.

### 6. Project timeline

The Client expects a phased delivery:

| Phase | Content | Target |
|---|---|---|
| Discovery | Architecture, data model, AI use case refinement | March 2027 |
| Release 1 | Data platform, migration, Power BI reports, data quality | 30 June 2027 |
| Release 2 | AI claims assistant pilot (30 handlers), fraud indicators | 30 September 2027 |
| Roll-out | Assistant for all 210 handlers | November 2027 |
| Support | 18 months after Release 2 | until March 2029 |

[page 4]

### 7. Contract terms

- The contract will be a framework agreement under Swiss law, place of jurisdiction Zürich.
- Releases 1 and 2 shall be offered at a **fixed price**; support at a monthly fixed fee; change requests on time and material based on the supplier's rate card.
- **Liability:** the supplier's liability shall be **unlimited** for breaches of data protection and confidentiality obligations; otherwise limited to 200 % of the total contract value.
- **Penalties:** 0.5 % of the release price per working day of delay of Release 1 or Release 2, capped at 15 %.
- **Intellectual property:** all deliverables, including prompts, AI configurations and trained models, become the property of Kestrel upon payment.
- **Payment terms:** 60 days from invoice receipt; 20 % of each release price is paid only after 60 days of stable operation.
- **Exit:** the supplier shall support a handover to Kestrel or a third party for up to 3 months at the agreed rates.
- **Subcontractors:** use of subcontractors or offshore resources requires prior written approval by Kestrel.

### 8. Proposal content and evaluation

#### 8.1 Required proposal structure

1. Cover letter
2. Executive summary (maximum 2 pages)
3. Understanding of the Client's needs
4. Proposed solution, including architecture and AI approach (Fabric vs. Databricks recommendation)
5. Delivery approach and project plan
6. Team, with CVs of key roles (lead architect, AI engineer, project manager)
7. References: at least two comparable data platform projects and one generative AI project in production, preferably in insurance or financial services
8. Assumptions and risks
9. Commercial offer (separate Excel file)
10. Comments on contract terms

#### 8.2 Qualification criteria (pass/fail)

- Microsoft Solutions Partner designation for Data & AI.
- At least one reference for a generative AI solution in production use.
- Annual revenue of at least CHF 10 million.

#### 8.3 Evaluation criteria

| Criterion | Weight |
|---|---|
| Solution quality and architecture | 30 % |
| AI approach, safety and explainability | 20 % |
| Delivery approach, team and references | 20 % |
| Price (total cost over 3 years) | 25 % |
| Contract terms accepted | 5 % |

### 9. Submission instructions

- Proposals shall be submitted electronically to sourcing@kestrel-mutual.example no later than 18 December 2026, 12:00 CET.
- Format: one PDF (maximum 50 pages excluding CVs and annexes) plus the commercial offer as Excel.
- Language: English or German.
- Proposals must remain valid for 90 days from the submission deadline.
- Clarification questions shall be sent in writing by 30 November 2026, 17:00 CET.

Annexes (provided on request after signing an NDA): Annex 1 – Data warehouse inventory; Annex 2 – Report catalogue; Annex 3 – Price sheet; Annex 4 – Outsourcing and data processing agreement template.
