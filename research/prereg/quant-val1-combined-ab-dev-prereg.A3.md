# AMENDAMENT A3 la preînregistrarea A/B Dev combinat Val 1 (1A + 1B): remedierea E528 în brațul ON

**Autor:** MXM QUANT RESEARCHER · **Destinatar:** MXM DIRECTOR · **Data:** 2026-12-31 17:22:43 EET (UTC+02:00)
**Statut:** A3 este scris **ÎNAINTE de orice rulare A/B** a acestui experiment Dev combinat Val 1. Nu a existat nicio rulare și niciun dispatch al acestui A/B.
**Formă:** fișier separat, nou. Preînregistrarea și amendamentele A1 și A2, integrate în același fișier `team/quant-val1-combined-ab-dev-prereg.md`, rămân nemodificate. A3 prevalează numai asupra definiției estimatorului din brațul B_on.

## A3.0 Verificarea absenței unei rulări A/B

Verificare efectuată la 2026-12-31, între 17:20 și 17:22 EET, numai în citire:

1. În `/workspace/mxm-work/resume-2026-12-24/`, ultimul director local `eval-*` este `eval-51993046785` (2026-12-26), adică rularea istorică a brațului de control A (`c2fdf9ff`), anterioară preînregistrării. Niciun director `eval-*` nou nu există după scrierea preînregistrării.
2. Căutarea după nume în `/workspace/mxm-work` și `/tmp` nu a găsit fișiere de rezultate pentru A/B-ul combinat Val 1; singurele fișiere ale acestui experiment sunt cele trei fișiere de preînregistrare.
3. În rapoartele `.md` de la nivelul superior al `team/`, modificate începând cu 2026-12-29, termenii `B_on`, `VAL1_KILL` și `VAL1_ECON_` apar numai în preînregistrare și în copiile ei. Documentele care citează preînregistrarea sau hash-ul A2 descriu doar PR-ul #1299 și blocajul F7.
4. Ieșirile locale recente `native_summary.json` din `/workspace` și `/tmp` au fost parcurse după nume și locație: sunt teste sintetice (de exemplu `/tmp/w1bx-*`, `/tmp/w2a-*`, `/tmp/mc18-*`) și experimentul separat de divergență a barelor (`team/bar-divergence-exp/`). Niciunul nu este un rezultat al A/B-ului Dev combinat Val 1.
5. GitHub (numai citire), `mariancradulescu/mxm-quant-cloud`: workflow-ul `mxm-custody-evaluation-and-research.yml` are **0 rulări** de la 2026-12-28; ultima sa rulare este 51993046785 din 2026-12-26. De la 2026-12-28 au existat doar 5 rulări `workflow_dispatch`, toate de colectare read-only a termenilor broker, ultima la 2026-12-29 10:38 EET. PR #1299 este încă deschis, fără merge.

## A3.1 Abatere declarată

PR #1299, head `174f34fdaf2348f95b3ac0de0ac074ea8ae5c878` (CI „Verify native foundation”, run 52987539677, **success**), adaugă remedierea E528. Aceasta schimbă brațul Val 1B **ON** față de brațul descris în preînregistrare (v1, ancorat pe #1299 `329feaae86a853ea6b219221aa6ff92d3286ea03`).

- **Estimator vechi:** `blended = c·(α·raw + (1−α)·m) + (1−c)·μ0`.
- **Estimator nou, afin:** `blended = c·(m + α·(raw − m_pred)) + (1−c)·μ0`, cu interceptul `m − α·m_pred` calculat din aceleași sume EWMA.
- **Parametri:** niciun parametru nou. λ = 0,96, z = 0,25, n0 = 20, σ0² = 25 rămân neschimbați.
- **Legacy/OFF:** rămâne bit-identic, golden `0xBAF7C3CEAEE6A8F1`. Calea legacy păstrează intenționat vechea formulă și, implicit, aceeași eroare de nivel. OFF este identic la nivel de octet cu main `efcc1a0c`; ieșirile OFF ale lui `efcc1a0c` diferă de bazele mai vechi prin schimbările aduse de #1300, nu prin E528.

## A3.2 Justificare: abaterea nu este calibrată pe rezultate

- E528 a fost descoperit printr-un audit algebric: forma veche presupune implicit `m_pred = m`, astfel încât la α = 1 un decalaj constant de nivel nu este învățat niciodată.
- Eroarea a fost confirmată pe un martor **SINTETIC** Mxm.Core, `team/e528-witness/` (implementare în `src/Mxm.Core/CleanSlate/CausalOnlineEdgeCalibrator.cs`): `outcome = x + b`, panta 1. Eroarea de nivel pentru decalajul constant a fost exact ±8 bps la fiecare n ∈ {50, 400, 4000} înainte de remediere și 0,0000 după remediere.
- Nu s-au folosit date Dev sau OOS; `oos_rows_seen == 0`. Nu s-a observat nicio metrică economică.
- Remedierea nu adaugă niciun parametru ajustabil.

## A3.3 Consecințe

1. **Brațul ON al A/B-ului (B_on)** este codul de la head-ul integrat al #1299 (sau din main după merge), cu `remediationWave1bCalibratorConvergence = true`. Se păstrează definiția din A2.2: Kish pe clustere activ (F7-2), înghețat prin sha-ul PR-ului de profil. Brațele A și B_off rămân definite ca în v1 §2.1.
2. **Rămân neschimbate:** ipotezele primare, metricile (ΔNET EUR = NET(B_on) − NET(A), NET = BRUT − spread − comision − slippage + swap), pragurile de decizie (δ = +30 EUR/an pe 300 EUR, gate-urile DD din A1.1, HARD21 47/47), controlul comparațiilor multiple (bootstrap săptămânal pereche, N = 10.000, seed 20261224, Holm m = 2, α = 0,05) și ferestrele de date (`annual_2024_2025`, 2024-10-01 → 2025-10-01; fereastra HARD21/RC-2 2024-10-31 → 2025-10-01; `oos_rows_seen == 0`).
3. **F7 / A2:** riscul F7 rămâne declarat, iar condiția blocantă din A2 rămâne neschimbată. Gate-ul G7 cere F7-1, F7-2 și F7-3 implementate, testate în CI și acceptate la auditul intern al PR-ului de profil. Lipsa oricăruia înseamnă fără dispatch.
4. **Audit intern:** A/B-ul necesită în continuare audit intern al PR-ului de profil **înainte de orice dispatch**. Dispatch-ul rămâne numai cu autorizarea MXM DIRECTOR.
5. **Statut economic: UNDEMONSTRATED.** BRUT, spread, comision, slippage, swap, NET, equity, DD, HARD21 și recurența brațului B_on rămân neevaluate pentru acest A/B. Niciun prag de risc nu este relaxat.

## A3.4 Referințe

| Referință | Identificator |
|---|---|
| Preînregistrare originală v1: `team/quant-val1-combined-ab-dev-prereg.v1-baddba10.md` (prefix al fișierului curent) | sha256 `baddba1066b05a0bec610c089166ddd2c30020c6fcfa6dfe4ea8a6d93733890a` |
| Preînregistrare v1 + A1: `team/quant-val1-combined-ab-dev-prereg.v2-2d85b1c4.md` | sha256 `2d85b1c470a2d43f7aac23114cdd0db2f69f41fa93c00cdde4799a6ffe4ccb08` |
| Preînregistrare curentă v1 + A1 + A2: `team/quant-val1-combined-ab-dev-prereg.md`; același fișier conține amendamentul **A2** | sha256 `055eced1eb9d8e9f23570f99749273d39ae058452cc63a17cc142b79be5a56c7` |
| PR #1299, head | `174f34fdaf2348f95b3ac0de0ac074ea8ae5c878` (CI 52987539677, success) |
| Mutant ME528 (revenire la forma veche), **OMORÂT**: `team/w1b-mutants-v2.part3-e528.json` | sha256 `b2d2b681bfe3739d73141b73ae1991e9d86ccae78bf2b587eaeb9a3f4aa0b31e` |
| Test | `WAVE1B_E528_CONSTANT_LEVEL_BIAS_IS_LEARNED_AT_UNIT_SLOPE` |
| Martor sintetic înainte de remediere: `team/e528-witness/before-fix-bbd3920d.txt` | sha256 `0d05e2e2328f75deae52117f23d2cd60ce457b1c2036033723dd9cb00bd6b4d9` |
| Martor sintetic după remediere: `team/e528-witness/after-fix.txt` | sha256 `a43ed961e81da45cafe4254e1eacfa67f0948b943c8703b344521379f6be50b2` |
