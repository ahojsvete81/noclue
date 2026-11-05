[page 1]

# Request for Proposal

## Customer portal and integration platform ("MoLo Connect")

Contracting authority: Moravia Logistics a.s., Hlubinská 1420/18, 702 00 Ostrava, Czech Republic
RFP reference: ML-IT-2026-014
Issued: 2 November 2026
Contact: Ing. Klára Pospíšilová, Procurement Manager, tenders@moravia-logistics.example

### 1. Introduction and background

Moravia Logistics a.s. ("Moravia Logistics" or "the Client") is a contract logistics and road freight company headquartered in Ostrava. With 1,450 employees, 9 cross-dock and warehouse sites in the Czech Republic, Slovakia and southern Poland and a fleet of 380 own and 600 subcontracted trucks, we move around 25,000 shipments per working day for about 1,800 business customers in the automotive, retail and industrial sectors.

Today our customers have no self-service channel. They track shipments by phone or e-mail with our customer service centre (62 agents), receive proof-of-delivery documents as scanned PDFs by e-mail, and get invoices on paper or as e-mail attachments. Shipment status is spread across our SAP S/4HANA system, the subcontracted carriers' systems and spreadsheets maintained by dispatchers. In 2025 the customer service centre handled 410,000 tracking enquiries, and customer satisfaction with "information about my shipment" dropped to 61 %.

Our largest customers now expect a digital portal and direct API access as standard, and two framework contracts up for renewal in 2027 explicitly require it. The Board has therefore approved the MoLo Connect programme. The new portal must be live no later than 30 June 2027, so that it is stable before the autumn peak season and before the renewal of our two largest framework contracts.

Moravia Logistics invites qualified suppliers to submit a proposal for the design, implementation, hosting set-up and 24 months of support of the MoLo Connect customer portal and integration platform, as described in this RFP.

### Key dates

| Milestone | Date |
|---|---|
| RFP issued | 2 November 2026 |
| Deadline for clarification questions | 20 November 2026, 12:00 CET |
| Answers to clarification questions published | 27 November 2026 |
| Proposal submission deadline | 4 December 2026, 12:00 CET |
| Supplier presentations (shortlist) | 14–16 December 2026 |
| Award decision | 22 December 2026 |
| Contract signature | by 8 January 2027 |
| Project start | 11 January 2027 |

[page 2]

### 2. Objectives

The MoLo Connect programme shall:

1. Reduce tracking enquiries to the customer service centre by at least 60 % within 12 months of go-live.
2. Give customers real-time visibility of their shipments, from order acceptance to proof of delivery, including shipments handled by subcontracted carriers.
3. Digitise documents: proof of delivery, delivery notes, invoices and credit notes available for download for at least 24 months.
4. Offer APIs so that large customers can integrate shipment status and documents into their own systems.
5. Create a reusable integration platform between SAP S/4HANA, the carrier platform and future digital channels (mobile driver app planned for 2028).
6. Meet our security, GDPR and group IT policies from day one.

### 3. Scope

#### 3.1 In scope
- Design and implementation of a responsive customer web portal in Czech, English, German and Polish.
- An integration platform connecting the portal with SAP S/4HANA and with the CargoLink carrier platform.
- Public REST APIs for customers, including developer documentation and a sandbox.
- Single sign-on for Moravia Logistics employees and identity management for external customer users.
- Set-up of the Azure environments (test, acceptance, production) in Moravia Logistics' Azure subscription, infrastructure as code and CI/CD pipelines.
- Migration of open shipments and of documents from the last 24 months.
- Testing, training of key users (train-the-trainer) and documentation.
- Hypercare after go-live and application support for 24 months from go-live.

#### 3.2 Out of scope
- Changes inside SAP S/4HANA other than activating standard OData services; any custom SAP development will be done by Moravia Logistics' SAP competence centre.
- The mobile driver app (separate programme, 2028).
- Hardware and network equipment at warehouse sites.
- Azure consumption costs (paid by Moravia Logistics directly).

#### 3.3 Current IT landscape
- ERP: SAP S/4HANA 2022, on-premises in our Ostrava data centre. Standard OData services for sales orders and deliveries are available; an OData service for billing documents is not yet activated.
- Carriers: subcontracted carriers report status through the CargoLink Europe carrier platform (REST/JSON API with webhooks, OAuth 2.0 client credentials). About 70 % of our subcontracted volume is on CargoLink today.
- Identity: all employees use Microsoft Entra ID (formerly Azure AD); Microsoft 365 is our standard workplace.
- Cloud: Moravia Logistics operates an Azure landing zone managed by group IT. Group IT policy requires all new production workloads to be deployed in the Azure region Germany West Central, which is where our landing zone, ExpressRoute connection and backup vault are located.
- Monitoring: Azure Monitor and a 24/7 security operations centre operated by our group IT.

[page 3]

### 4. Functional requirements

Requirements marked MUST are mandatory; a proposal that does not meet a MUST requirement may be excluded. Requirements marked SHOULD are evaluated as part of solution quality.

| ID | Requirement | Priority |
|---|---|---|
| FR-01 | Customers can search and track their shipments by shipment number, order number, customer reference or delivery address, and see the full status history with timestamps. | MUST |
| FR-02 | Shipment status is updated in near real time (at most 5 minutes after the event) from SAP S/4HANA and from the CargoLink carrier platform. | MUST |
| FR-03 | The portal shows an estimated time of arrival (ETA) for shipments in transit, based on carrier status and planned route. | SHOULD |
| FR-04 | Customers can download proof of delivery (POD) scans, delivery notes, invoices and credit notes for the last 24 months. | MUST |
| FR-05 | Customers can subscribe to e-mail and webhook notifications for selected status changes (e.g. delayed, delivered, exception). | MUST |
| FR-06 | Customer administrators can invite, manage and deactivate users of their own company and assign roles (viewer, shipper, finance). | MUST |
| FR-07 | Customers can report a claim (damage, loss, delay) for a shipment, attach photos and follow its status. | SHOULD |
| FR-08 | Customers can create transport orders for standard pallet shipments, which are passed to SAP S/4HANA as sales orders. | SHOULD |
| FR-09 | Public REST APIs for shipment status, documents and notifications, documented in OpenAPI 3, with a sandbox and API keys or OAuth 2.0 for customers. | MUST |
| FR-10 | Moravia Logistics employees (customer service, key account managers) can see the portal as a given customer ("act as") for support purposes, with every such access logged. | MUST |
| FR-11 | The portal is available in Czech, English, German and Polish; content and e-mail templates can be edited by Moravia Logistics staff without a release. | MUST |
| FR-12 | Dashboards for customers: on-time delivery rate, shipments per period, open claims, exportable to Excel. | SHOULD |
| FR-13 | Integration with SAP S/4HANA for customers, sales orders, deliveries, shipment status and billing documents. | MUST |
| FR-14 | Integration with the CargoLink carrier platform for status events and POD images, including handling of late, duplicate and out-of-order events. | MUST |
| FR-15 | Extensible integration design so that further carriers not on CargoLink (approx. 30 % of subcontracted volume) can be connected later without changes to the portal. | SHOULD |

[page 4]

### 5. Non-functional requirements

| ID | Requirement | Priority |
|---|---|---|
| NFR-01 | Availability of the portal and the public APIs of at least 99.9 % per calendar month, excluding agreed maintenance windows. | MUST |
| NFR-02 | Performance: 95 % of page loads under 2 seconds and 95 % of API calls under 500 ms at 1,000 concurrent users; the solution must handle 3× the normal load during the October–December peak. | MUST |
| NFR-03 | Scalability to 50,000 shipments per day without architectural changes. | SHOULD |
| NFR-04 | The solution MUST run on Microsoft Azure in the Client's Azure subscription and use platform services (PaaS) where possible. | MUST |
| NFR-05 | The production environment MUST be hosted in the Azure region West Europe, with disaster recovery in North Europe. RPO at most 15 minutes, RTO at most 4 hours. | MUST |
| NFR-06 | All personal and customer data MUST be stored and processed in the EU/EEA only. The supplier MUST comply with GDPR and sign a data processing agreement. | MUST |
| NFR-07 | Security: OWASP ASVS level 2, encryption in transit and at rest, secrets in Azure Key Vault, independent penetration test before go-live. The supplier MUST hold a valid ISO/IEC 27001 certification. | MUST |
| NFR-08 | Single sign-on for Moravia Logistics employees MUST use the Client's Microsoft Entra ID (Azure AD) tenant, including conditional access policies and multi-factor authentication. No separate identity provider for employees is accepted. | MUST |
| NFR-09 | External customer users SHOULD be managed in Microsoft Entra External ID (or Entra ID B2B), with self-service password reset and optional federation with the customer's own identity provider. | SHOULD |
| NFR-10 | Logging and monitoring integrated with the Client's Azure Monitor and 24/7 SOC; audit log of all user and administrator actions kept for 12 months. | MUST |
| NFR-11 | Accessibility according to WCAG 2.1 level AA. | SHOULD |
| NFR-12 | Infrastructure as code and CI/CD pipelines handed over to the Client; the Client must be able to operate the solution with another supplier after the support period. | MUST |
| NFR-13 | Support for 24 months from go-live: severity 1 incidents 24/7 with a response time of 30 minutes and resolution within 4 hours; other incidents during business hours (Mon–Fri 7:00–19:00 CET). | MUST |
| NFR-14 | Documentation (architecture, operations manual, API documentation, user guides) in English; user guides also in Czech. | MUST |

### 6. Project timeline

The Client expects the following high-level timeline. Suppliers shall propose a detailed plan with phases, milestones, effort per role and the dependencies on the Client.

| Phase | Indicative period |
|---|---|
| Project start, mobilisation | 11 January 2027 |
| Analysis and design completed | end of March 2027 |
| Pilot with 20 selected customers | July 2027 |
| Go-live for all customers | 1 September 2027 |
| Hypercare | September 2027 |
| Support period | 24 months from go-live |

The Client will provide a product owner (0.5 FTE), key users from customer service and finance, the SAP competence centre for activating OData services and for test data, and group IT for the Azure subscription, network connectivity and Entra ID configuration. Suppliers shall state any further dependencies.

[page 5]

### 7. Contract terms

The contract will be based on the Client's standard IT services agreement. The following terms are an integral part of the RFP. Suppliers shall state in their proposal any deviations they request; proposals with substantial deviations may receive a lower score or be excluded.

7.1 Liability. The supplier is liable for all damages caused to the Client, including indirect and consequential damages and lost profit, without any limitation of amount.

7.2 Payment terms. Invoices are payable within 60 days of receipt of a correct invoice. Implementation work is invoiced only after acceptance of the respective milestone; 10 % of each milestone payment is retained until the end of the warranty period. Support fees are invoiced quarterly in arrears.

7.3 Intellectual property. All intellectual property rights to all deliverables, including source code, documentation, designs and any pre-existing components or tools of the supplier incorporated into the deliverables, are transferred to the Client exclusively upon delivery. The supplier may not reuse the deliverables for other clients.

7.4 Delay penalties. For every day of delay in the go-live for all customers, the supplier shall pay a contractual penalty of 0.5 % of the total contract price. The penalty is not capped and does not affect the Client's right to claim damages.

7.5 Service-level penalties. For every started hour by which the resolution time of a severity 1 incident is exceeded, the supplier pays EUR 2,000. For every 0.1 percentage point by which the monthly availability falls below 99.9 %, the supplier pays 5 % of the monthly support fee. Service-level penalties are not capped.

7.6 Warranty. 24 months from acceptance of the go-live milestone.

7.7 Data protection. The supplier shall sign the Client's data processing agreement template (Annex 4). Sub-processors require the Client's prior written approval. The Client and its auditors may audit the supplier's compliance on 10 working days' notice.

7.8 Governing law and disputes. The contract is governed by Czech law. Disputes are decided by the competent courts in Ostrava.

7.9 Termination. The Client may terminate the contract for convenience with 30 days' notice. The supplier may terminate only for material breach.

7.10 Insurance. The supplier shall maintain professional liability insurance of at least EUR 5 million per claim throughout the contract.

[page 6]

### 8. Proposal content and evaluation

#### 8.1 Required proposal structure
1. Cover letter signed by an authorised representative
2. Executive summary
3. Understanding of requirements
4. Proposed solution, with a compliance matrix for all FR and NFR requirements
5. Delivery approach and timeline, including phases, milestones, effort per role and Client dependencies
6. Team and organisation, with CVs of the project manager, solution architect and security lead; the project manager must speak Czech
7. References: at least three references from the last five years for comparable projects (customer portal or integration platform, preferably in logistics, with SAP integration)
8. Commercial offer in the format of Annex 3
9. Assumptions and exclusions
10. Risks and mitigation
11. Deviations from the contract terms (Chapter 7)

#### 8.2 Qualification criteria (pass/fail)
- Valid ISO/IEC 27001 and ISO 9001 certificates of the contracting entity (copies to be attached)
- Annual turnover of at least EUR 10 million in each of the last three years
- At least three references as required in 8.1

#### 8.3 Evaluation criteria

| Criterion | Weight |
|---|---|
| Total price (implementation + 24 months of support) | 40 % |
| Quality of the proposed solution and compliance with requirements | 25 % |
| Delivery approach, timeline and realism of the plan | 15 % |
| References | 10 % |
| Team (qualification and experience of named experts) | 10 % |

#### 8.4 Commercial format
- Fixed price for implementation, broken down by milestone.
- Fixed monthly fee for support over 24 months.
- Day rates per role for change requests.
- All prices in EUR excluding VAT. The indicative budget for implementation and 24 months of support is EUR 1.2–1.4 million excluding VAT.

### 9. Submission instructions

- Proposals shall be submitted electronically to tenders@moravia-logistics.example no later than 4 December 2026, 12:00 CET. Late proposals will not be considered.
- Format: one PDF of the proposal (maximum 60 pages excluding annexes) plus the commercial offer as a separate Excel file (Annex 3).
- Language: Czech or English.
- Proposals must remain valid for 120 days from the submission deadline.
- Clarification questions shall be sent in writing to the same address by 20 November 2026, 12:00 CET. Answers will be shared anonymously with all suppliers.
- Moravia Logistics reserves the right to reject all proposals, to negotiate with one or more suppliers and to cancel the tender without compensation.

Annexes (provided separately): Annex 1 – Current process description; Annex 2 – SAP interface overview; Annex 3 – Price sheet; Annex 4 – Data processing agreement template.
