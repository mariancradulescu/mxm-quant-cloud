# R1 — Amendamentul A3 la preînregistrare: valuri formale, eliminarea H13.TOM/H13.DOW, H14 contaminat

**Data:** 2026-12-31 23:10 EET (UTC+2) · **Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR · **Decizia:** DIRECTOR, 2026-12-31 23:09 EET
**Lanț:** preînregistrarea `698d099c…221e2b` → A1 `f97e9f61…29a4` (config `9d0434dc…`) → A2 `66d9fcc8…a055` (config `8b74ee13…f67d`) → **A3**.
**Config A3 (delta):** `r1-signal/r1_signal_discovery_config.A3.json` sha256 `e3b026cc4e0ee643b792c7b892b2ace792ec73398e7cea8c342eb6853b820128` (repo: `research/prereg/r1_signal_discovery_config.A3.json`, schema `mxm.r1.signal-discovery-config.v1`). Câmpul `delta.waves.id_wave` dă valul fiecăruia dintre cele 104 id-uri.
**Lock OWNER:** ABSENT (verificat 23:09 EET).
**Expunere:** A3 e scris înainte de orice dispatch. Nu am văzut date autentice și nu am calculat nimic pe ținte. Singurul proces Python a făcut aritmetica puterii a priori (`scratch/a3_power.json`, sha256 `a1f1645c…b085`).

## 1. Modificările

**(1) Valurile devin parte formală din preînregistrare.** Fiecare id are exact un val:

| Val | Conținut | Id-uri | Dependențe |
|---|---|---|---|
| **W0** | baza H1–H7 (51) + A1 H9 (9) | **60** | niciuna; rulează acum |
| **A2-1** | H11 (3), H12 (3), H14 (10) | **16** | metrica IC pooled |
| **A2-2** | H10 (6), H13 fără TOM/DOW (7), H16 (9) | **22** | costuri autentice #1310 (H16) |
| **A2-3** | baza H8 (3) + H15 (3) | **6** | D13, swap-uri datate (PENDING_BROKER_COLLECTION) |
| **Total** | | **104** | |

- **BH-ul final** (q = 0,10, m = 104, z = 3,102 pentru o descoperire unilaterală, 3,302 bilaterală) se calculează **o singură dată**, după ce toate p-urile sunt disponibile. Dacă D13 nu sosește, H8 și H15 intră cu p = 1, declarat.
- **Rapoartele intermediare** sunt etichetate **INTERIM**. q-ul lor se calculează cu p = 1 pentru id-urile neevaluate. Nu se dă niciun verdict confirmator înainte de BH-ul final.
- **Între valuri** nu se adaugă, nu se modifică și nu se elimină niciun id fără un amendament nou.
- Valurile nu schimbă nicio definiție, țintă, fereastră sau parametru.

**(2) Elimin H13.TOM.D1 și H13.DOW.FRI.D1.** m scade de la 106 la **104**. Motivul declarat este **exclusiv puterea a priori ~0** (A2 §4: puterea la efect 0,08 e 0,01 pentru TOM și 0,00 pentru DOW). **NU e un rezultat.** Aceste ipoteze nu au fost calculate pe nicio dată, nici PROXY, nici autentică. Calendarul D15 nu mai e necesar pentru A2-2. Rămân orele fixe din timestamp-uri.

**(3) H14 devine CONTAMINAT.** Familia a fost adăugată după rezultatul exploratoriu H5 pe PROXY (cererea DIRECTOR a fost „mai larg decât H5”). Această decizie înlocuiește declarația de necontaminare din A2 §1. Consecințe:
- Verdictul confirmator se dă **doar pe fereastra disjunctă [2024-10-01, 2025-02-01)**. Suprapunerea se raportează doar descriptiv.
- Minimul de observații pe fereastra disjunctă e ca în A1: H4 400 și H8 190 de puncte pe grilă. Pe ~85 de zile lucrătoare cu 6 sau 3 puncte pe zi, minimul e atins (≈ 510 și 255).
- Metrica (IC pooled pe cluster), lag-ul, clusterele și semnele rămân neschimbate.

## 2. Puterea H14 pe fereastra disjunctă (metodologia A1, m = 104)

**Cum am calculat:**
- se_disjunct = se_A2 (walk-forward complet) × raportul A1 disjunct/complet: H4 1,563, H8 1,565. Raportul e √ al raportului de timestamp-uri, același folosit în A1.
- Prag = max(3,102·se; 0,03 + 1,96·se); putere = 1 − Φ((prag − δ)/se).

| Id | se disjunct | prag efectiv | 0,05 | 0,08 | 0,10 | 0,12 | (walk-forward complet, A2: 0,05 / 0,08) |
|---|---|---|---|---|---|---|---|
| H14.C1.H4 | 0,0344 | 0,107 | 0,05 | 0,22 | 0,42 | 0,65 | 0,15 / 0,62 |
| H14.C1.H8 | 0,0485 | 0,150 | 0,02 | 0,07 | 0,15 | 0,27 | 0,07 / 0,30 |
| H14.C2.H4 | 0,0438 | 0,136 | 0,03 | 0,10 | 0,21 | 0,36 | 0,09 / 0,40 |
| H14.C2.H8 | 0,0626 | 0,194 | 0,01 | 0,03 | 0,07 | 0,12 | 0,03 / 0,14 |
| H14.C3.H4 | 0,0438 | 0,136 | 0,03 | 0,10 | 0,21 | 0,36 | 0,09 / 0,40 |
| H14.C3.H8 | 0,0626 | 0,194 | 0,01 | 0,03 | 0,07 | 0,12 | 0,03 / 0,14 |
| H14.C4.H4 | 0,0338 | 0,105 | 0,05 | 0,23 | 0,44 | 0,67 | 0,15 / 0,64 |
| H14.C4.H8 | 0,0477 | 0,148 | 0,02 | 0,08 | 0,16 | 0,28 | 0,07 / 0,32 |
| H14.C5.H4 | 0,0375 | 0,116 | 0,04 | 0,17 | 0,33 | 0,54 | 0,13 / 0,55 |
| H14.C5.H8 | 0,0532 | 0,165 | 0,01 | 0,06 | 0,11 | 0,20 | 0,05 / 0,23 |

**Concluzie declarată de acum:**
- Pe fereastra disjunctă, H14 are **putere ≤ 0,05 la efect 0,05** și **≤ 0,23 la efect 0,08** în toate celulele.
- Chiar la 0,12 puterea e doar 0,36–0,67 pe H4 și 0,12–0,28 pe H8.
- **Rezultatul așteptat pentru toate cele 10 id-uri e NECONCLUDENT.** Verdictul NECONFIRMAT e exclus, pentru că puterea(0,05) e < 0,80 peste tot. KILL e exclus.
- H14 rămâne în BH (p disjunct) cu m = 104, cum a decis DIRECTOR.
- Observație, fără să schimb A3: un efect lead-lag de amploarea așteptată nu e detectabil pe 4 luni. Doar o confirmare pe o fereastră viitoare necontaminată (forward după 2025-10-01, cu regula OOS separată) ar avea putere.

**Alte familii la m = 104** (verificare punctuală; scăderea lui m schimbă practic nimic): H16 H4 0,63 / 1,00; H16 H8 0,36 / 0,98; H12 H4 0,31 / 0,96; H11 H4 0,18 / 0,74 (la efect 0,05 / 0,08).

**Familii contaminate după A3:** H9 (A1), H11, H12, **H14**. Toate au verdict doar pe fereastra disjunctă.

## 3. Ce nu se schimbă

Rămân valabile integral baza, A1 și A2: definiții, pseudo-cod, ținte, walk-forward, bootstrap, Kelly K1–K4, poarta m*, log-ul de expunere, zero OOS și reconcilierea cu Mxm.Core. Efortul jobului scade cu ~1–2 h, pentru că dispar TOM/DOW și dependența de calendarul D15.
