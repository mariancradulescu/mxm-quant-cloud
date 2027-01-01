# R0-v2 — Amendamentul A2: sursa termenilor scenariului central trece pe tabelul istoric COORDINATOR (deviație declarată)

- Scris: 2026-12-31 16:28:12 EET (Europe/Bucharest). Lock: LOCK_ABSENT. Amendează `team/quant-r0v2-prereg.md` (sha 5dfe081d…) și A1 (`team/quant-r0v2-prereg-amendment-A1.md`, sha 673099fc…).
- Declarat ÎNAINTE de orice rezultat final R0-v2. Rularea centrală A1 (pornită la ~15:53) nu a produs încă niciun rezultat și continuă neschimbată. Ea devine brațul „central A1”: costuri echivalente pentru celulele non-acțiuni, termeni RC-2 EST pentru acțiuni.
- **Deviație față de prereg 5dfe081d:** sursa termenilor se schimbă. Termenii S1 capturați proiectați înapoi, respectiv RC-2 EST pentru acțiuni, sunt înlocuiți de `research/terms/historical_tariffs.v1.json` (sha256 a6befc02…) cu loader-ul `historical_tariffs.py` (sha256 63a4cba8…), din PR **draft** #1307, head ff1633fd. Fișierele sunt extrase read-only cu `git archive` în `r0-feasibility/v2/terms_ff1633fd/`; PR-ul nu e modificat. **Datele #1307 sunt încă draft și cer review.** Inventar: `team/coordinator-oos-dated-terms-inventory.md` (cd252de6…) și `.csv` (8158d75d…).

## Reguli (scenariul central2 = central; stress = curent)
1. **COMMISSION**: `lookup(symbol, open_ms = 2025-04-01, "COMMISSION", scenario, "DEV_DECISION")`, fail-closed pe UNKNOWN. Simbolurile absente din tabel folosesc intrarea clasei (fx / index / metal / energy / crypto / equity_us).
   - Acțiuni US (*.US): central = 0,02 USD/acțiune/parte, FĂRĂ minim. Stress = minim 0,02 USD/parte/ordin. Lotul minim Core e 0,1 acțiuni (inventarul COORDINATOR §1), deci N = 0,1·preț_Dev/EURUSD_Dev. Comisionul RT în bps = 2·max(rata·v, min)/(v·preț)·10⁴, adică 400/P bps central și 4000/P bps stress (diferența −3600/P din inventar).
   - XAUUSD: central 0. Stress = valoarea S1 capturată (0,2513/0,1812 bps, −700/P).
   - FX: neschimbat (USD 3/lot/parte în toate snapshot-urile, impact 0).
   - Indici, crypto, XAG, energie: 0 în ambele scenarii.
2. **MARGIN**: central = ESMA retail (`retailMarginPercent` din tabel; pentru simbolurile absente: FX major 3,33 %, FX minor/cross 5 %, aur și indici majori 5 %, alte metale, energie și indici minori (HK50) 10 %, acțiuni 20 %, crypto 50 %). Treptele CySEC pentru profesioniști (valabile doar 2024-05-15 → 2025-07-16) NU se folosesc. Stress = marja S1 capturată (OOS_DATED).
3. **FINANCING (swap)**: tabelul nu are rate istorice. Ambele scenarii folosesc rata S1 capturată, cu eticheta **SWAP_PROXY + OOS_DATED_TERMS**.
4. **Spread**: nu e în tabel; rămâne S1 (OOS_DATED_TERMS). La acțiuni rămâne RC-2 EST (5 bps), PENDING_BROKER_COLLECTION.
5. Universul de acțiuni din proxy are 9 simboluri (AAPL, AMD, AMZN, GOOGL, INTC, JPM, NVDA, PLTR, XOM). META, MSFT și TSLA nu au serie proxy colectată: NECOLECTAT în proxy, intră doar prin jobul protejat.
6. **Rulări:** central2 pe toată grila prereg (rularea principală). Stress pe subsetul A1 {BASE, A, B1%, AB1%} × {D1, MIX} × lot 1. Central A1 se păstrează ca rulare intermediară. Raportul conține un tabel înainte/după pentru *.US și XAU (IC*, P(blocaj), WCL/P, fundabilitate la 300 EUR) și ponderea blocajului pe acțiuni explicată de artefactul termenilor OOS.
