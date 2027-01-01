# R0-v2 — Amendamentul A1 la preînregistrare: termeni datați după Dev (OOS_DATED_TERMS)

- Scris: 2026-12-31 15:52:27 EET (Europe/Bucharest). Lock: LOCK_ABSENT. Amendează `team/quant-r0v2-prereg.md` (sha256 5dfe081d1b0b92a282d0c0d5c79566b13fa63687140d66ae8072484959b4cd58).
- Declarat ÎNAINTE de rezultatele finale. Până la acest punct au rulat doar un test de funcționare (4 configurații, 1000 de ani, versiunea fără stop) și o rulare completă oprită înainte să scrie vreun rezultat (log gol). Niciun rezultat final nu a fost văzut.
- Sursa: intrarea COORDINATOR ask-q4uvob (relayed de DIRECTOR) și `team/coordinator-d14-pepperstone-fees-2024-2025.md` (sha256 b356c462…, CERCETAT, document public, NEVERIFICAT față de broker API).

## Fapte verificate local
- `native_summary.json` (S1, eval-51993046785/UX_V2_C1on): `tariffProjection = CURRENT_CAPTURE_PROJECTED_BACKWARD_CONDITIONAL_NOT_HISTORICAL`. Toți termenii S1 (spread, comision, swap) sunt capturi curente (dec. 2026) proiectate înapoi.
- Comisionul RT S1 nenul apare doar la FX (0,45–1,04 bps, compatibil cu USD 6 RT/lot din D14, neschimbat în 2024–2025) și la XAUUSD (0,2513 / 0,1812 bps = USD 7 RT/lot la ≈2785 / ≈3863). Metale (XAG), indici, energie și crypto au comision S1 = 0. Conform D14 (S1–S5, S10–S11), în 2024–2025 XAUUSD nu avea comision separat; comisionul a fost introdus după 2025-12-21 (S5/S6).

## Schimbări
1. **Scenariul CENTRAL:** termeni D14 2024–2025 unde există. Comisionul XAUUSD = 0. Comisionul FX rămâne cel S1 (identic cu D14 2024–25). Spread-urile și swap-urile rămân S1, pentru că D14 nu are rate istorice de swap pe instrument, iar spread-urile D14 sunt doar indicative (min/mediu lunar). Ele poartă eticheta de mai jos.
2. **Scenariul de STRES:** termenii curenți proiectați înapoi, așa cum sunt (comision XAU inclus, = rularea inițial preînregistrată). Se rulează pe subsetul {BASE, A, B1%, AB1%} × {D1, MIX} × lot 1.
3. **Etichetă `OOS_DATED_TERMS`** pe fiecare simbol cu termeni Core din capturi de după 2025-10-01: toate simbolurile S1_CORE. `OOS_DATED_TERMS_DERIVED` pentru medianele de clasă calculate din S1. Termenii RC-2 EST și cei crypto COORD-30D rămân cu sursa lor. Eticheta e câmp în agregate (`termsFlag`) și în raport.
4. **Impactul asupra R0-v1** se raportează ca diferență: IC* la celulele XAU, oferta de cadență (IC necesar pentru 36,4 cicluri/săpt.) și dacă se schimbă concluzia.
5. Producătorul primește `--terms central|stress`. Consumatorul (`r0v2_sim.py --aggregates`) rămâne neschimbat ca metodă; adaug doar `--subset stress`.

Restul preînregistrării rămâne neschimbat.
