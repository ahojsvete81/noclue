# Confirmation: Microsoft Entra ID (Azure AD) SSO experience and security standard exception

From: Petr Horák, security architect, Ardelin s.r.o.
To: MoLo Connect bid team (Moravia Logistics, RFP ML-IT-2026-014)
Date: 5 November 2026

## 1. Delivered Entra ID SSO

Ardelin has delivered single sign-on with Microsoft Entra ID (formerly Azure AD) in production:

- Vltava Energie employee self-service portal (KB project 5, live since February 2025, 6,500 users). OpenID Connect sign-in against the client's Entra ID tenant, app roles mapped from Entra ID security groups, conditional access (compliant device or MFA outside the corporate network), MFA for all users, Entra ID B2B guest access for 40 external HR partners. Designed by me; implemented by the Ardelin team in Brno. The client allows the project to be cited anonymised as "a Czech energy utility" (not as a named reference).
- Alpenland Spedition carrier integration hub (KB project 2, named reference): internal APIs protected with OAuth 2.0 tokens issued by the client's Entra ID; Azure API Management validates the tokens; administrators sign in to the operations console via Entra ID SSO.

Three Ardelin engineers hold the Microsoft SC-300 (Identity and Access Administrator) certification.

## 2. Security standard exception

The Ardelin Information Security Standard v3.1 names Okta as the default identity provider. For MoLo Connect I have approved exception SEC-EX-2026-07: Microsoft Entra ID is approved as the identity provider for Moravia Logistics employees, and Microsoft Entra External ID for external customer users, using the same hardening baseline (MFA, conditional access, quarterly access reviews, sign-in logs forwarded to the client's SOC).

## 3. What we can commit to in the proposal

- NFR-08 (MUST): fully compliant. Employee SSO through the client's Entra ID tenant with conditional access and MFA, as delivered for Vltava Energie. "Act as customer" access (FR-10) restricted to an Entra ID group and logged.
- NFR-09 (SHOULD): compliant with a proof of concept. Entra External ID for customer users with self-service password reset and optional federation with customers' own IdPs. Ardelin has delivered Entra ID B2B in production but not yet Entra External ID; we propose a two-week proof of concept in Discover & design (before M1) and keep Entra ID B2B as the fallback.
- Client dependency: group IT creates the app registrations and conditional access policies in the client tenant (lead time about 3 weeks per environment, based on Danubia Freight and Vltava Energie).
- Risk: R6 of the delivery risk catalogue (identity integration more complex than expected), owner: security architect; mitigated by the proof of concept.
