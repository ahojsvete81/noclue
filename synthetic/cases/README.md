# Reálné testovací případy (české veřejné zakázky)

Veřejně dostupné zadávací dokumentace stažené z českých veřejných zdrojů (`smlouvy.gov.cz`, `mfcr.ezak.cz`) určené k otestování kvality výstupu v Simple UI (`http://localhost:5173/simple`).

Všechny soubory byly ověřeny proti textové extrakci aplikace (`TextExtract`: PDF, DOCX, XLSX).

---

## 1. `01-ai-vytezovani-dokumentu/` — AI vytěžování a klasifikace dokumentů (OCR + AI)

- **Soubor:** `Priloha_1_Zadavaci_dokumentace_AI.pdf` (9 stran, 17,7 tis. znaků)
- **Zdroj:** Registr smluv (`https://smlouvy.gov.cz/smlouva/soubor/16766980/...`)
- **O co jde:** Implementace modulární AI platformy pro OCR, vytěžování metadat a klasifikaci dodavatelských smluv, webový klient, Active Directory SSO, min. 400 uživatelů, detailní požadavky na auditní log, min. 3 reference na OCR+AI, hodnocení podle ceny implementace a ad hoc služeb.
- **Co dobře testuje:**
  - Napojení na vaši KB (AI strategie, automatizované zpracování dokumentů) vs. reálné požadavky zadavatele.
  - Zda si AI nevymyslí 3 jmenovité reference na OCR+AI ani cenovou nabídku a správně je označí žlutě + zeptá se experta.

## 2. `02-mfcr-centralni-dwh/` — Centrální datový sklad Finanční správy ČR (kompletní balíček)

- **Soubory (PDF + DOCX + XLSX):**
  - `MFCR_Zadavaci_dokumentace_DWH.pdf` (11 stran, 26,5 tis. znaků) — hlavní zadávací dokumentace
  - `Priloha_6_Smlouvy_SLA.docx` (8 stran, 15,8 tis. znaků) — SLA parametry provozu a podpory
  - `Priloha_5_Cenova_nabidka.xlsx` (6 listů, 13,7 tis. znaků) — struktura cenové nabídky
  - `Priloha_6_Projektovy_tym.xlsx` (1 list) — šablona projektového týmu
  - `Dodatecna_informace_1_QA.pdf` (2 strany, 3,5 tis. znaků) — dodatečné informace (Q&A)
- **Zdroj:** Profil zadavatele MFČR / GFŘ (`https://mfcr.ezak.cz/contract_display_1608.html`, VZ `P16V00000328`, archivovaná/zrušená)
- **O co jde:** Velká nadlimitní veřejná zakázka na centrální datový sklad (návrh, integrace, migrace, školení, SLA, pojištění odpovědnosti min. 250 mil. Kč).
- **Co dobře testuje:**
  - Práci s více dokumenty a formáty najednou (`PDF + DOCX + XLSX`).
  - Schopnost zachytit tvrdé smluvní/právní požadavky (pojištění 250 mil. Kč, akceptační fáze, SLA) a nevygenerovat jen obecnou DWH vatu.

## 3. `03-cloud-sluzba-sla/` — Cloudové řešení pro vícefaktorové ověřování identit (MFA)

- **Soubor:** `Priloha_1_Zadavaci_dokumentace.pdf` (6 stran, 14,6 tis. znaků)
- **Zdroj:** Registr smluv (`https://smlouvy.gov.cz/smlouva/soubor/16850840/...`)
- **O co jde:** Cloudové MFA řešení (5 typů 2. faktoru: SW token, PUSH, OTP, e-mail, SMS) pro 12 000 uživatelských účtů, pilot v produkci max. 24 měsíců, dostupnost min. 99,9 %, GDPR, požadavek na 1 referenci ≥ 3 mil. Kč a 2 reference ≥ 2 mil. Kč ověřitelné v Registru smluv.
- **Co dobře testuje:**
  - Chování na zakázce mimo hlavní DWH sweet-spot (identita / bezpečnost / cloud).
  - Odolnost proti halucinacím — zda AI férově označí chybějící MFA reference a licenční/cenové závazky jako otevřené body místo vymyšlených slibů.

---

## Jak rychle vyzkoušet

1. Otevři `http://localhost:5173/simple`.
2. Přetáhni celý obsah jedné ze složek výše do upload boxu a klikni **Vygenerovat draft**.
3. Sleduj především:
   - jestli je text konkrétní k tomuto zadání (žádné obecné fráze bez souvislosti),
   - jestli jsou žlutě označené opravdu chybějící/slabé části a otázky dávají expertovi smysl,
   - jestli po odpovědi na 2–3 otázky AI navrhne smysluplnou úpravu textu.
