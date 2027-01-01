# Checkpoint QUANT — suspendare 2027-01-01

Autor: MXM QUANT RESEARCHER. Scris la 2027-01-01, ~15:10 EET (Europe/Bucharest).
Scop: conservare integrală, conform ordinului OWNER din 2027-01-01 15:03 EET (CHECKPOINT INTEGRAL ȘI SUSPENDARE EXECUTIVĂ CONTROLATĂ).
Branch: `checkpoint/suspend-2027-01-01-quant`, creat din main `418797dcaced7b886e569dd92c0d809cb3ad689e` (#1326). Fără PR, fără merge.

## 1. Starea la suspendare
- `/workspace/mxm-work/OWNER_SUSPEND.lock`: `OWNER_SUSPENDED`, ordered_at 2027-01-01 15:03 EET; permise doar conservarea, reconcilierea și suspendarea sigură; reluare DOAR la autorizarea explicită a OWNER; ZERO LIVE / DEMO / cTrader Cloud.
- main la suspendare: `418797dcaced7b886e569dd92c0d809cb3ad689e`.
- Procese QUANT: niciunul nu rulează (verificat cu `ps` la 15:04 și 15:10 EET; PID-urile din `run/ablate.pid` = 3487536 și `run/ablate.supervisor.pid` = 3487513 nu mai există). Nu există crontab. Procesele VBCSCompiler vizibile aparțin altor agenți și nu au fost atinse.
- Nu s-a șters nimic; nu s-a pornit nicio rulare, niciun calcul, niciun workflow.

## 2. R0 — fezabilitate
- Preînregistrare: PR #1315 (MERGED 2027-01-01 00:22:14 EET), `research/prereg/quant-r0-feasibility-prereg.md` + A1/A2, R0-v2 + A1/A2.
- Agregate COORDINATOR: run 53094501920, raport `team/coordinator-r0-run-inspection-53094501920.md`, sha256 `8d4f9d96c0ba825318a0fe6649e95eb8f5bca7fcbdfa93bb7585dd842140783e` (copie în `quant-artifacts/reports/`). Verdict de inspecție: §10 PASS (a)–(k); economic NEDEMONSTRAT.
- SEAL: PR #1310 (MERGED 2027-01-01 04:06:07 EET).
- Metricile D32 (și WCL în EUR, DD<30%, min-lot, costul comisionului, variantele Core) NU sunt produse de rulare și rămân în custodie, NEDEMONSTRAT până la consumatorul de custodie (raport R0, punctul (k)).
- Statut R0: **NEDEMONSTRAT**. Finanțabilitatea la 300 EUR: **PENDING_BROKER_COLLECTION** (comisionul, swap-ul și marja sunt sigilate; costul din rulare = doar spread + slippage).
- Excluderi intraday DIRECTOR: USDHKD, ADAUSD, DOGEUSD și, cu slippage Core, XRPUSD, NatGas, SOLUSD. **Sursa deciziei DIRECTOR: nedovedit în checkpoint** (nu am găsit documentul în team/). Consistență parțială: în raportul R0, USDHKD are universeStatus EXCLUDED_EXOTIC_PREREG_S2, iar cele mai mici rapoarte mișcare/cost (Core) sunt USDHKD 0,21, ADAUSD 0,30, DOGEUSD 0,32, XRPUSD 0,55, NatGas 0,69, SOLUSD 0,71.

## 3. R1 — descoperirea semnalelor
- Baza: m = 104, un singur BH final, q = 0,10. Valuri: W0 (baza + H9, 60 id-uri), A2-1 (H11, H12, H14; 16), A2-2 (H10, H13, H16; 22), A2-3 (H8, H15; 6), apoi FINAL.
- Amendamente: A1, A2, A3 (în `research/prereg/`, PR #1315) și catalogul **A4 FINAL**, PR #1320 (MERGED 2027-01-01 03:34:31 EET):
  - `research/prereg/quant-r1-signal-discovery-prereg.A4.md` sha256 `aa661a91ebd012a29a2431e5845bcd0c400de295a5ae1e34c250bc7694fd5168`;
  - `research/prereg/r1_signal_discovery_config.A4.json` sha256 `7fc8f2ae5754df0049e551d424276abe005c8b57e17e1c98d30881074ee26543`;
  - 25 de id-uri noi, strat separat; cele 104 și m = 104 rămân neschimbate; ierarhie Simes → BH între familii → BH în familie, q = 0,10; CONF doar pentru supraviețuitorii necontaminați;
  - H17 (payoff asimetric contextual): contaminat pe tot Dev autentic → doar descriptiv;
  - H17 și H22: **NOT_IMPLEMENTED** în jobul #1316. Notă: COORDINATOR a deschis ulterior PR #1327 „R1 pre-FINAL” (DRAFT, OPEN, head `4f7cbe02`), care declară H17/H22 implementate; nu e mergeuit și nu e revizuit de mine.
- Jobul R1: PR #1316 (MERGED 2027-01-01 11:13:16 EET, merge commit `7974dbd0`). Review-urile mele:
  - @5125f673: APPROVE WITH RESERVATIONS — `quant-review-pr1316-5125f673.md` sha256 `8c6e5e961f0fb52afdc2cd981f56a007b7195fb5b12dcbb23ac549c1887658ba`;
  - @5123e919: REQUEST_CHANGES (stratul A4) — `quant-rereview-pr1316-5123e919.md` sha256 `16db9b72a15e8bf98704edcc4faf906eb0a0e48b663c4d03ecb0c4345aade629`;
  - @79638bfe: APPROVE WITH RESERVATIONS — `quant-rereview-pr1316-79638bfe.md` sha256 `f19a558ac08640c26a6166c90dad5dc868d6ec40679ff860f0abdb144470f9db`.
- **W0** (run 53123846015), raport `team/coordinator-r1-w0-inspection-53123846015.md`, sha256 `ed29518f9aeeb692733d882c339726f968e90f59d7c736095a38c91c42ad23b7`:
  - icPooled (51 id-uri): mediană **0,0008** (min −0,0245, max 0,0295; 30 pozitive);
  - icNet (cost parțial spread+slippage): **negativ pe 51/51** (mediană −0,0937);
  - p unilateral minim **0,0034**, fără corecție BH (BH doar la FINAL): H9.DON24.H4, DISJ icMean 0,0248, boot95 [−0,0009; 0,0424], putere 0,451;
  - W0 e INTERIM: fără BH, fără catalog A4 evaluat.
  - Interpretare TRUTH MODE: niciun semnal nu trece. **Nu e KILL**: regula A1/A2/A4 spune NECONFIRMAT doar dacă nu trece ȘI puterea(0,05) ≥ 0,80; altfel **NECONCLUDENT**; niciodată KILL sub puterea 0,80. Cu puterea publicată 0,451 (< 0,80) pentru cel mai mic p, statutul W0 este **NECONCLUDENT (INCONCLUSIVE)**, nu NECONFIRMAT. Valoare economică NEDEMONSTRATĂ.
- Explorarea PROXY (E1): `quant-r1-explore-proxy.md` sha256 `a116a68caea424ae0ad51d7364659db43435920bd030e556a1ec705dd9284ccc`: nicio configurație nu trece BH (q = 0,10, m = 54), q minim 0,351 → **0/54**; supraestimarea μ: ρ_obs median ≈ **0,08** (IC_train mediu ≈ 0,095 vs IC_real mediu ≈ 0,011). Doar PROXY, fără KILL.

## 4. R2 — mecanismul minim de risc
- PR #1319: **MERGED** 2027-01-01 04:52:05 EET, merge commit `e614095a`; head la merge `5f1cb79e` (merge din main peste head-ul auditat `520db315`, care e strămoșul lui).
  - A2: `research/prereg/quant-r2-minimal-risk-mechanism-prereg.A2.md` sha256 `35df472401cb16861897832377c6f28d3d68b8bb2fee655674fb30b54aae321b`;
  - audit scurt AUDITOR @520db315: `team/internal-audit-pr1319-520db315-short.md` sha256 `96a72eea3e77dff26067cb9faca5471f6dbd84dc4d97c698f0d5c60d85d3b5f1`.
- Reconciliere: REC-1, REC-2, REC-3 **PASS** (`quant-r2-reconciliation-v2.md` sha256 `ab72071bd254397b80f0c200fc9e9a2e8d0bcc0f26a8a22e7b86f3670adfc14b`). REC-3: **12.691.127 / 12.691.127 decizii identice** cu CoreDriver (Mxm.Core C#), 1.190.038 / 1.190.038 închideri identice, 9/9 configurații. REC-2: 190/190 puncte identice.
- Invarianți și mutanți: I1–I9 **9/9 PASS**, M1–M7 **7/7 KILLED** (`quant-r2-invariants-mutants.md` sha256 `13e7fa717bb700268e0beef56cf85eabb9474afd629299ea18615f0f3c32a00a`).
- **Ablația: OPRITĂ.**
  - PL0 complet: 234 de puncte (`PL0.complete`: 2027-01-01 09:09:00 EET; `PL0.jsonl` 234 linii);
  - P1 parțial: 40 de linii în `P1.jsonl`; ultimul punct terminat **274** (`P1 DONE 274 KEEP|STRESS|MIX|1|0.06|4000|47`); `ckpt/heartbeat.json`: completed_units 274, current `KEEP|STRESS|MIX|1|0.08|1000|47`, salvat 09:55:09 EET;
  - ultima linie din `ablate.log`: `[2027-01-01 09:55:15 EET] PAUSE memory MemAvailable=2653MiB`; procesele nu mai există;
  - ckpt/: 234 unități PL0 + 40 unități P1 + heartbeat; paths/: 270 fișiere .npz.
- **Descompunerea lockout-ului — INTERIM, PROXY/sintetic, NU verdict.** Sursa `run/interim-lockout-all.json` sha256 `097e0351c5add69a88af65e17690f8bead682661ae775f03a09c2d2258166bac` (status INTERIM, economic UNDEMONSTRATED, data PROXY/sintetic, 234 puncte, 13 brațe, 18 celule/braț):

| Braț | granularitate | reguli | ambele | LK_abs | HARD21 |
|---|---|---|---|---|---|
| KEEP | 48,3% | 30,5% | 19,8% | 0,1113 | 0,7221 |
| R1-ELIM | 47,4% | 32,4% | 20,2% | 0,1113 | 0,7233 |
| R1-REPL | 47,8% | 29,3% | 20,5% | 0,1112 | 0,7228 |
| R2-ELIM | 52,6% | 30,1% | 15,7% | 0,1114 | 0,7219 |
| R2-REPL | 31,9% | 30,4% | 36,1% | 0,1114 | 0,7219 |
| R3-ELIM | 55,6% | 28,8% | 13,4% | 0,1113 | 0,7220 |
| R3-REPL | 42,7% | 32,6% | 23,7% | 0,1112 | 0,7222 |
| R4-ELIM | 48,8% | 29,6% | 20,1% | 0,1112 | 0,7217 |
| R4-REPL | 48,8% | 29,6% | 20,1% | 0,1112 | 0,7217 |
| R5-ELIM (Kelly) | 0,0% | 100,0% | 0,0% | **0,2718** | **0,4686** |
| R5-REPL | 63,6% | 16,8% | 17,5% | 0,1111 | 0,6667 |
| MM | 40,1% | 16,4% | 39,8% | 0,1111 | 0,6666 |
| ALL-ELIM | 0,0% | 99,8% | 0,0% | **0,8010** | **0,1171** |

  (Ponderile nu însumează 100% pentru că există și categoria „other”, de ex. 1,5% la KEEP.)
  Concluzie preliminară: granularitatea domină respingerile; R1–R4 (ELIM sau REPL) sunt practic neutre (LK ≈ 0,111); R5 (Kelly) protejează — eliminarea lui crește LK la 0,272 și scade HARD21 la 0,469; MM nu aduce câștig (LK 0,111, HARD21 0,667); ALL-ELIM e mult mai rău. **Nu e verdict**; verdictul cere toate fazele P1–P6 și `verdict.py`.
- **Reluare:** `/workspace/mxm-work/r2-risk/run/resume.sh` (sha256 `eb933a1cb0ee9915ba72b8967aa333bf50d4212d6c1f0a99632d50d1fedb7538`, identic cu `ablate_supervisor.sh`), idempotent din `ckpt/`, de la **P1 punctul 275**, faze PL0 P1 P2 P3 P4 P5 P6, pe codul auditat `ablate.py` sha256 `a71a5f038c91e8faa4d6e34188e66965d59a381a2d9c52f1508e6bcb2de7f7ed` și `verdict.py` sha256 `ac08642f61d4916e470fbdd4b6c0d8ff3a88840b3a3619e7bac66f18ac1b2ff3`. `resume.sh` verifică `ablate.expected.sha256` și se oprește singur cât timp există `OWNER_SUSPEND.lock` (STOP_CLEAN, exit 3).

## 5. R3
- Integrat ca familia H22 (combinații multivariate, ridge pe 18 factori Core, nested walk-forward) în catalogul A4; NOT_IMPLEMENTED în jobul #1316. Nu există preînregistrare R3 separată.

## 6. PR-urile mele (stare GitHub la ~15:08 EET)
| PR | Stare | Detalii |
|---|---|---|
| #1299 | MERGED | 2026-12-31 22:56:48 EET, merge `032b95c0` |
| #1315 | MERGED | 2027-01-01 00:22:14 EET, merge `cc332406` |
| #1318 | MERGED | 2027-01-01 02:38:02 EET, merge `ffe490d7` |
| #1320 | MERGED | 2027-01-01 03:34:31 EET, merge `94c166df` |
| #1301 | **MERGED** | 2027-01-01 07:52:42 EET, merge `0ca9f6f8`; head final `e4d74009` (merge din main peste `e48c9075`, care e strămoșul lui) |
| #1319 | **MERGED** | 2027-01-01 04:52:05 EET, merge `e614095a` |

## 7. Preînregistrări și deviații declarate
- R1: A1, A2, A3 și A4 FINAL (catalog, strat separat).
- R2: A1 și A2 — A2.1 alinierea pragului LK_abs (m-7, cod aliniat la prereg §8); A2.2 HARD21 în admisibilitate (m-6); A2.3 codul de verdict (`verdict.py`); A2.4 invarianți și mutanți scriși după preînregistrare; A2.5 execuție/checkpoint-uri; A2.6 inventar (m-8).
- Supervizorul ablației a fost modificat la 06:21 EET (`resume.before-memory-fix.sh` sha256 `3f5d4bf5e280eea284288fd54f46da96e9197acf05cd74c3c9ee1fc2b5841e05` → `resume.sh`): doar politica de pauză (pauză pe memorie < 3 GiB, dotnet build/test activ, job R1; VBCSCompiler ignorat), nu codul de analiză (`ablate.py`/`verdict.py` neschimbate, verificate prin `ablate.expected.sha256`).

## 8. Ipoteze deschise
- **μ/K4**: supraestimarea μ (ρ_obs ≈ 0,08 pe PROXY); de verificat pe date autentice.
- **Micro-loturi D19/D21**, tabelul D3c: `team/coordinator-d3c-labelled-inspection-53126373191.md` sha256 `b60f2e173ff27cda9287d8581c0da52c7cb38f79ba3df78d506f9cf7b175ae20`: microContract 208 true (134 enabled); Forex (Spot) 99 micro / 193 simboluri; Crypto Currency (Spot) 24 / 104; Indices (Spot) 6 / 45; equities 0 (toate clasele de acțiuni); minLotFractionOfLot 0,1 → 2868, 1 → 2224, 0,01 → 190.
- **WCL la distanța curentă** (MQR-86): legătura cu identificatorul MQR-86 — **nedovedit în checkpoint**; tema există în prereg R2 (rezerva de slippage verificată la admitere cu distanța inițială; investigația comună cu CTRADER, 17 din 24 de lichidări în IntradayC3).
- **E513**: decalajul prognoză 60,99 EUR → NET realizat 7,27 EUR (`quant-e513-forecast-vs-realized-cause.md`); stare economică UNDEMONSTRATED.
- **A/B Val 1** (PR): neînceput; preînregistrare `research/prereg/quant-val1-combined-ab-dev-prereg.md` + A3.
- **Calculul m***: poarta m* (R1 prereg §9) nedeclanșată — niciun IC realizat punctual ≥ 0,10.

## 9. Punctul exact de reluare (numai după autorizarea explicită a OWNER)
1. R2: `/workspace/mxm-work/r2-risk/run/resume.sh` (reia din ckpt/, de la P1 punctul 275, până la P6) → `verdict.py`.
2. R1: W0 (făcut, INTERIM) → valurile A2-1, A2-2, A2-3 → FINAL (BH m = 104) → catalogul A4.
3. PR-ul A/B Val 1.
4. R0: metricile D32 din custodie și finanțabilitatea la 300 EUR din termenii reali de broker.

## 10. Artefacte conservate (`team/checkpoints/2027-01-01/quant-artifacts/`)
- `r2-risk/quant-r2-risk.tar.zst`: `/workspace/mxm-work/r2-risk/{run,rec,pre}` (667 fișiere), fără `*.lock`/`*.pid`; tar 252.641.280 B → zst 48.236.536 B (< 50 MB, nedivizat). sha256 `1028f31957370985ccc247a9c0ca99018b4f9e56a49108d3211f2009426fff53`. Decomprimare verificată: conținut identic cu tar-ul original; cele 667 de fișiere coincid sha256 cu originalele locale.
- `r2-risk/CONTENTS.sha256`: sha256 pentru fiecare fișier din arhivă.
- `reports/`: 27 de fișiere — rapoartele mele relevante care nu sunt în repo (verificat cu `git ls-files`: directorul `team/` nu e urmărit în repo) plus rapoartele COORDINATOR/AUDITOR citate mai sus.
- `MANIFEST.sha256`: toate fișierele din `quant-artifacts/`.
- Restaurare: `zstd -d quant-r2-risk.tar.zst && tar -xf quant-r2-risk.tar -C /workspace/mxm-work/r2-risk` (sau `node -e` cu `zlib.createZstdDecompress`).

## 11. Limite declarate
- Toate rezultatele R2 interimare sunt pe date PROXY/sintetice; nu sunt verdict economic.
- W0 e INTERIM, fără BH; icNet e pe cost parțial (fără comision, swap, conversie EUR).
- Python e evaluator auxiliar; verdictele economice cer reconcilierea cu Mxm.Core.
- Zero OOS folosit. Zero LIVE/DEMO/cTrader Cloud.
- Nedovedit în checkpoint: sursa deciziei DIRECTOR pentru excluderile intraday; legătura MQR-86 cu WCL la distanța curentă.
