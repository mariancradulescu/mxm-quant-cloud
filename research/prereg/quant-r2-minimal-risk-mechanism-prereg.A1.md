# R2 — Amendamentul A1 la preînregistrare (înainte de orice braț de ablație)

**Autor:** MXM QUANT RESEARCHER · **Către:** MXM DIRECTOR · **Aprobat de:** DIRECTOR, 2026-12-31 23:18 EET (DA la mutarea R5 în familia primară)
**Se aplică peste:** `team/quant-r2-minimal-risk-mechanism-prereg.md` (sha256 `e4db66ffe7dee93911f522a2e89b2d988b2aa45dd77487a3aab4637e62ca30eb`, înghețat 2026-12-31 23:16:09 EET).
**Starea la scriere:** `OWNER_SUSPEND.lock` absent. **Niciun braț de ablație nu a fost rulat.** Rulează doar reconcilierea preînregistrată REC-1..3, numai pe brațul PĂSTREZ. Statut economic: **UNDEMONSTRATED**; totul e PROXY/sintetic.
Tot ce nu e modificat aici rămâne exact ca în preînregistrare.

---

## A1.1 R5 (frontiera Kelly) trece în familia primară

**Regula:** `FrontierShrink = 0,8` și `Ln20` (α = 5%), în `NativeContinuousRiskAllocator.cs:390, :392, :772–773, :782` (@032b95c0). E internă, nu OWNER.

**Brațe noi în familia primară:**
- **R5-ELIM:** fără frontieră Kelly (uF = ∞). Volumul = min(uW, uFactor, uMargin, Max), rotunjit în jos.
- **R5-REPL (prin bugetul τ):** `k = ln(1/τ_A)/(2·room)` și φ = 1, cu τ_A = 0,0024897928 din manifest, deci ln(1/τ_A) = 5,9955. Interpretare: probabilitatea ca o poziție să consume room-ul înainte de recuperare, exp(−2·μ·room/(u·σ²)), e limitată la τ_A, în loc de α^(1/0,8) = 2,37% în Core. Brațul e **mai strict** decât Core: uF scade cu ≈ 37,5% (1/5,9955 față de 0,8/2,9957).

**Brațele primare devin 13:**
- KEEP;
- R1..R5 × {ELIM, REPL} (10 brațe);
- **MM**, care include acum și R5-REPL: R1-REPL + R2-REPL + R3-REPL + R4-REPL + R5-REPL;
- **ALL-ELIM**, care include acum și R5-ELIM.

**Familia secundară se actualizează** ca să nu dubleze brațele primare. R5-ELIM, R5-REPL și MM+R5-REPL ies din ea, pentru că acum sunt primare sau sunt MM. Rămân **5 brațe LOO-k** (k = 1..5): MM cu regula k readusă la Core. LOO-R5 este MM-ul din preînregistrarea inițială. Familia F4 are 5 brațe, BH q = 0,10, și rămâne descriptivă.

**Familia F3 (efecte pe regulă):** 10 brațe × 5 metrici = **50 de teste**, Benjamini–Hochberg q = 0,05, **m = 50**. Metricile și testele sunt neschimbate (§9.3).

**Predicții ex-ante actualizate (aritmetică la t = 0):** cifrele sunt calculate cu ln 400 ≈ ln(1/τ_A); diferența e < 0,1%. Prima cifră e pentru D1, a doua pentru MIX.

| IC | ×1 | ×0,1 | ×0,01 |
|---|---|---|---|
| 0,04 | 0 / 0 | 2 / 2 | 9 / 14 |
| 0,06 | 3 / 3 | 12 / 17 | 23 / 39 |
| 0,08 | 8 / 11 | 25 / 37 | 38 / 64 |

Celulele care trec frontiera R5-REPL la t = 0 sunt mai puține decât în KEEP (§3.3 din preînregistrare). **P1 actualizat:** MM nu deblochează ×1 la IC 0,04. R5-ELIM e singurul braț care poate debloca t = 0 acolo, iar admisibilitatea lui τ e necunoscută: în atribuirea din reconciliere, fără frontieră, DD30 era 10–12% la IC mare.

## A1.2 Descompunerea explicită a blocajului, pe FIECARE braț (prespecificată)

Pentru fiecare braț, celulă și scenariu:

**(a) Pe oportunitate** (evaluarea unui candidat cu edge > 0, fără poziție pe (simbol, orizont), pe o cale neblocată):
- **G (granularitate):** `uF_braț < lot minim`, calculat cu frontiera brațului pe **camera OWNER** `E − 0,70·Peak`, adică „chiar fără nicio regulă de risc activă”. Pentru brațele cu R5-ELIM, G ≡ fals.
- **Rr (reguli):** cel puțin o regulă de risc a brațului leagă:
  - room ≤ 0 (podeaua brațului);
  - uW < lot (bugetul WCL);
  - uFactor < lot (dacă e activ);
  - uMargin < lot;
  - buget τ (dacă e activ).
  - Plafonul de marjă 0,50 e intern și se numără la reguli; e declarat aici.
- Cotele respingerilor:
  - **doar granularitate** (G ∧ ¬Rr);
  - **doar reguli** (¬G ∧ Rr);
  - **interacțiune** (G ∧ Rr);
  - **altele** (¬G ∧ ¬Rr: breaker, invariant de rotunjire).

**(b) Pe blocaj absorbant (LK_abs):** la pasul în care calea se blochează, calea e clasificată:
- „granularitate” dacă toți candidații evaluați sunt G ∧ ¬Rr;
- „reguli” dacă toți sunt ¬G ∧ Rr;
- altfel „interacțiune/mixt”.

Se raportează fracțiile din căile blocate.

**(c) Atribuirea pentru H_R2** rămâne cea din §9.1 (A1/A2 față de KEEP). Descompunerea (a)–(b) e raportată pe fiecare braț și explică *de ce* rămâne blocajul. Contoarele sunt **doar de citire** (nu intră în nicio decizie). Sunt deja implementate în `r2-risk/code/r2_model.py` (sha256 `8403c6d0…`), iar REC-1..3 verifică faptul că nu schimbă nimic în brațul PĂSTREZ.

**(d) Sensibilitatea la micro-loturi:** toate metricile se raportează separat pe stratul ×1 (6 celule de evaluare) și pe stratul ×0,1/×0,01 (12 celule), marcat **PENDING_BROKER_COLLECTION D19/D21**. Verdictul primar H_R2 rămâne pe cele 18 celule. Dacă verdictul pe stratul ×1 diferă de cel pe micro-loturi, verdictul primar se declară **condiționat de micro-loturi** (D19/D21), fără să fie înlocuit.

## A1.3 Corecție: referința pentru blocaj

Cifra de **92% vine din R0-v1, care nu a fost reconciliat** cu Mxm.Core (pragul de blocaj era citit din cod, nu simulat; `quant-r0-feasibility-frontier.md` §1.3). Ea nu e nici țintă, nici referință în R2. **Referința reconciliată este blocajul brațului PĂSTREZ** (LK_abs, LK_opp, LK_time) pe simulatorul reconciliat, măsurat în aceeași rulare cu aceleași căi. Ipoteza H_R2 se citește: „blocajul brațului PĂSTREZ vine în mare parte din regulile interne, nu din limita OWNER”.

## A1.4 Erate și detalii de implementare (declarate înainte de ablație)

1. **REC-2:** preînregistrarea spunea „168 de puncte … (FREQ2 neinclus)”. Corect: cele 168 de puncte stocate includ FREQ2 (42 × 4 scenarii). REC-2 le reproduce pe toate, plus cele 22 de confirmări pe 4000 de căi. FREQ2 rămâne în afara rulărilor de ablație.
2. **B_t la admitere:** pentru dimensionare, tamponul se calculează cu candidatul la lotul minim. Verificarea finală (invariantul de rotunjire) folosește volumul efectiv. Dacă pică, rezultatul e o respingere fail-closed (cod ROUNDING), nu o reducere de volum.
3. **Bugetul τ:** volumul maxim se obține prin inversarea exactă a S_S: `v ≤ R_t/(N·x_min)`, cu `x_min = S_S⁻¹((h* − H_carte)/(½λ))`; nelimitat dacă ½λ ≤ h* − H_carte. Parametrii STRESS ai regulii sunt ficși din manifest, în toate scenariile de rulare.
4. **ALL-ELIM** include acum R5-ELIM.

## A1.5 Execuție întreruptibilă (prioritatea R1, OWNER)

R1 (semnalul) are prioritate față de R2. Runner-ul de ablație:
- scrie fiecare punct terminat (braț × celulă × scenariu × n) ca o linie JSONL **imediat** după calcul (checkpoint pe punct) și sare peste punctele deja făcute la repornire;
- verifică înaintea fiecărui punct fișierul `r2-risk/PAUSE` și lock-ul OWNER: dacă există oricare, termină punctul curent și iese curat;
- nu pornește un punct cât timp rulează jobul R1 sau un `dotnet build`/`dotnet test`;
- rulează un singur proces Python.

Seed-urile sunt deterministe, deci o rulare întreruptă și reluată dă rezultate identice cu una neîntreruptă. Ordinea P1..P6 și regula „niciun verdict înainte de terminarea P0–P5” rămân neschimbate.

**Date (regulă permanentă OWNER):** dacă lipsește o fereastră sau o dată în intrări, verific întâi pipeline-ul nostru (agregate, joburi, cod). O declar neservită de broker doar cu dovadă. R2 folosește doar agregatele PROXY central2 deja sigilate; nimic după 2025-10-01.

## A1.6 Buget de calcul actualizat

- Instrumentarea R2 crește timpul pe punct cu ≈ 40–90% față de `tau_model` (REC-1: 17,0 s față de 12,2 s și 10,5 s față de 5,6 s pe 300 de căi).
- Cu 13 brațe primare, estimarea pentru P1–P5 devine **≈ 25–40 h CPU**, plus ≈ 8 h pentru cele 5 brațe LOO. Estimarea finală se calibrează pe timpii REC-2 (190 de puncte KEEP cu instrumentare).
- Brațele de ablație pornesc **doar după confirmarea explicită a DIRECTOR**.
