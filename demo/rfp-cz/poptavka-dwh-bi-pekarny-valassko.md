# Výzva k podání nabídky

**Poptávkové řízení: Datový sklad a reporting (BI) – pilotní projekt**

Zadavatel: **Pekárny Valašsko a.s.**, Zašovská 1450, 757 01 Valašské Meziříčí, IČO 00000001 (fiktivní)
Kontaktní osoba: Ing. Lenka Hrubá, vedoucí controllingu, lenka.hruba@pekarny-valassko.example
Datum vydání: 13. 11. 2026
Lhůta pro podání nabídky: **11. 12. 2026, 12:00**

> Tento dokument je fiktivní demonstrační zadání pro aplikaci Proposal Manager. Společnost, osoby a čísla jsou vymyšlené.

## 1. O nás

Pekárny Valašsko a.s. jsou regionální výrobce pečiva a cukrářských výrobků. Máme 4 výrobní provozy (Valašské
Meziříčí, Vsetín, Rožnov pod Radhoštěm, Zlín), 640 zaměstnanců a 85 vlastních prodejen. Obrat za rok 2025 činil
1,9 mld. Kč. Kromě vlastních prodejen dodáváme do obchodních řetězců (cca 35 % tržeb).

## 2. Výchozí stav a důvod poptávky

Reporting dnes vzniká ručně v Excelu z několika systémů. Měsíční uzávěrka controllingu trvá 8 pracovních dní,
čísla z různých oddělení se rozcházejí a vedení nemá denní přehled o prodejích a odpisech.

Současné problémy (pro pochopení situace, nejde o požadavky):

| ID | Problém |
|---|---|
| PROB-01 | Tržby prodejen se do centrály dostávají s jednodenním zpožděním a ručně se párují s výrobou. |
| PROB-02 | Odpisy neprodaného pečiva se evidují na papíře a přepisují do Excelu. |
| PROB-03 | Každé oddělení počítá marži jinak (různé náklady na suroviny a energie). |
| PROB-04 | Výrobní plán se tvoří z odhadů vedoucích směn, bez historie prodejů po dnech a počasí. |

Zdrojové systémy:

- ERP **Helios Green** (MS SQL Server, on-premise) – účetnictví, nákup, sklady, fakturace řetězcům;
- pokladní systém prodejen (cloud, export CSV každou noc, cca 45 000 účtenek denně);
- výrobní evidence (MES) – Excel a Access databáze na každém provozu;
- docházkový a mzdový systém (pouze agregovaná data, osobní údaje do DWH nepatří).

## 3. Předmět poptávky

Hledáme dodavatele, který v **pilotním projektu (6 měsíců)** postaví datový sklad a první reporty pro controlling,
prodej a výrobu, a ukáže, jak bude řešení dál rozvíjeno. Preferujeme cloud Microsoft (Azure) a Power BI, protože
používáme Microsoft 365. Data musí zůstat v EU.

Rozsah pilotu:

1. napojení ERP Helios Green a pokladního systému (MES až ve 2. fázi, v pilotu jen jeden provoz – Valašské Meziříčí);
2. jednotný datový model prodejů, výroby, odpisů a marže;
3. 5 reportů: denní prodeje prodejen, odpisy, marže po výrobcích, plnění výrobního plánu, měsíční přehled pro vedení;
4. zaškolení 6 klíčových uživatelů (controlling, obchod, výroba) a předání dokumentace;
5. návrh provozu a podpory po pilotu.

Detailní požadavky jsou v příloze **Požadavky (pozadavky-dwh-bi.csv)**.

## 4. Co požadujeme v nabídce

1. **Profil společnosti** – obrat za roky 2024 a 2025, počet zaměstnanců, vlastnická struktura, partnerství Microsoft
   (úroveň a specializace).
2. **Reference** – nejméně 2 projekty DWH/BI za posledních 5 let, ideálně z výroby nebo retailu, s kontaktem na
   referenční osobu.
3. **Projektový tým** – jmenovitě projektový manažer, datový architekt a BI konzultant, životopisy, znalost češtiny
   u všech členů týmu, kteří budou komunikovat s uživateli.
4. **Odpověď na požadavky** – ke každému požadavku z přílohy: splněno / částečně / nesplněno a způsob řešení.
5. **Indikativní nabídka ceny** – cena pilotu (pevná cena), odhad měsíčních nákladů na provoz Azure a Power BI,
   cena podpory po pilotu (měsíční paušál), denní sazby rolí.
6. **Harmonogram pilotu** a součinnost, kterou od nás očekáváte.

Rozsah písemné nabídky: **nejvýše 25 stran** (bez životopisů a příloh).

## 5. Workshop

Vybraní uchazeči (nejvýše 3) představí řešení na workshopu v sídle zadavatele dne **14. 1. 2027**, 3 hodiny,
v češtině:

| Čas | Bod programu |
|---|---|
| 9:00–9:15 | Úvod, představení účastníků (vede zadavatel) |
| 9:15–9:35 | Představení společnosti, týmu a referencí uchazeče |
| 9:35–10:05 | Návrh architektury a datového modelu |
| 10:05–10:35 | Ukázka (demo) reportu denních prodejů na vzorových datech |
| 10:35–10:50 | Přestávka |
| 10:50–11:15 | Postup pilotu, harmonogram a zaškolení |
| 11:15–11:35 | Provoz, podpora a náklady |
| 11:35–12:00 | Dotazy a diskuse (vede zadavatel) |

Vzorová data (anonymizovaný export prodejů za 1 měsíc) poskytneme vybraným uchazečům do 18. 12. 2026.

## 6. Hodnotící kritéria

| Kritérium | Váha |
|---|---|
| Kvalita navrženého řešení a datového modelu | 30 % |
| Reference a zkušenosti týmu | 20 % |
| Cena pilotu a provozu (celkové náklady na 3 roky) | 25 % |
| Postup, harmonogram a zaškolení | 15 % |
| Dojem z workshopu a demo | 10 % |

## 7. Termíny

| Událost | Termín |
|---|---|
| Dotazy uchazečů | do 27. 11. 2026 |
| Odpovědi na dotazy | do 2. 12. 2026 |
| Podání nabídky | 11. 12. 2026, 12:00 |
| Oznámení postupu na workshop | 18. 12. 2026 |
| Workshop | 14. 1. 2027 |
| Zahájení pilotu | 1. 3. 2027 |
| Konec pilotu | 31. 8. 2027 |

## 8. Podmínky

- Nabídku podejte elektronicky e-mailem kontaktní osobě, ve formátu PDF, cenovou část zvlášť v Excelu.
- Platnost nabídky nejméně 90 dní od lhůty pro podání.
- Splatnost faktur 30 dní, fakturace pilotu po milnících (návrh milníků je součástí nabídky).
- Zadavatel si vyhrazuje právo řízení zrušit nebo nevybrat žádnou nabídku.
- Dodavatel podepíše smlouvu o mlčenlivosti a smlouvu o zpracování osobních údajů (GDPR).
