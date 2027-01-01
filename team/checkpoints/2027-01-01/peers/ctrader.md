# Checkpoint CTRADER — suspendare executivă OWNER 2027-01-01 15:03 EET

Ordin: OWNER t394u, transmis de DIRECTOR ask-snlp36. Lock: /workspace/mxm-work/OWNER_SUSPEND.lock (main_at_suspension 418797dcaced7b886e569dd92c0d809cb3ad689e).
Stare: toți subagenții CTRADER opriți; 0 rutine; procesele proprii de test oprite. ZERO merge, ZERO LIVE/DEMO/Cloud. Status economic: UNDEMONSTRATED.

## PR-uri deschise (head-uri)
| PR | Ramură | Head | CI |
|---|---|---|---|
| #1323 FloorGuard A | fix/floorguard-initial-stop-distance | 76bc92fb542d8abccd079de3c4fa03e579e5a3e8 | 53135329457 failure (pas 119 Wave 2A + pas 128 consecință) |
| #1325 Cloud marjă canonică | fix/cloud-free-margin-canonical | 779fb57ac2762be263eef9a7fffc05bd4eeb314b | 53142121629 in_progress la suspendare |

Merged azi: #1309 (318f5df32), #1322 (M-N1). WIP: wip/floorguard-off-exception-helper-2027-01-01 @ 9c0e20c2b3ece84132346f93ca94b00e80605dfd (patch față de 76bc92fb5: team/floorguard-pr-logs/wip-off-exception.patch, sha256 ec394e747f12139bc5e83a622199131468807dff46f6d631f6937cdf0f7ccf1a). Niciun alt WIP necomis.

## FloorGuard A (#1323, MCPA-39)
- Audit APPROVE W/ RES: team/internal-audit-pr1323-2c0731c3.md sha256 fbdae67d5dd05d63d089d39f5fb461f7f189b84daa544fd5e016ff51bd4bf52f; addendum de legare team/internal-audit-pr1323-a718b859-binding.md sha256 c3df66c71de2c530a7b9c7a00d571e25fffb2693920935f963d628fc00aa204a (citat în headSources + citedEntries; warmup-prefix verde).
- Pin: Program.cs ad3571a8098849303a9b3f0ff6e73be89a8df858a1a8f3276a5c28816dd14d9b, NCRA 77505ddba1d04eb4cea24baa4a259787b47da8ec1d90478c903d334779266829; EXACT_ADDED 0699f8b7…, EXACT_REMOVED e2cbe96b….
- Rezerve închise: F2 (FGA_BOOK_FLOOR_SIZE_IS_0_001_OF_INITIAL_STOP_DISTANCE), F3 SHORT Replay (FGA_REPLAY_SHORT_INITIAL_STOP_DISTANCE_ABS), HARD21 corectat 34→34 (eligibleWeeksMeetingHard21 1→1). PASS 18799, build 55/55 0W/0E.
- TRUTH: OFF 131→135 admiteri, NET eligible 27.7448→27.5037; CompactAlpha NET −1.922339466952214 → −2.9602693190404588, maxDD 15.47%→16.16%.
- Excepția Wave 1B (DIRECTOR 13:39, varianta A) comisă în 76bc92fb5: doar CompactAlpha, native_summary.json (90 frunze exacte) + cycles.csv/equity_daily.csv (sha256 exact baseline/head), citare c3df66c7, teste negative. Pasul 105 verde în CI.
- BLOCAJ deschis: aceeași gardă default-OFF byte-identical există în mai multe teste. Inventar local (team/floorguard-pr-logs/inv/, oprit la suspendare, incomplet): pică test_wave2a_passive_observer, test_exp_ab_2x2, test_exp_ab_c1_combined, test_exp_ab_c1_v1v2 (2), test_exp_ab_c1_v3 (2), test_exp_ab_c1_v4 (2), test_exp_ab_c1_v5 (CompactAlpha absent/false), test_exp_ed60_forensic (arms + default-off). Neinventariate: test_exp_s1_passive_attribution (log parțial), test_exp_ux_universe_supplement, test_exp_c1_constraint_cleanup, test_remediation_r1_cycle_feed, test_remediation_d2_rejected_feed.
- Necesită DECIZIE DIRECTOR: extinderea excepției (helper comun, WIP 9c0e20c2) la toate gărzile care pică; unele compară cu alte baseline-uri (1e67efaf, 40ab3c12, ee1c6cec, 8f0fba3c, 908b30c3, 34261d40, e1661f70) — de verificat dacă delta e identică.
- PR-ul e BEHIND față de main 418797dc.

## m-1/m-2 din auditul #1322 (închise în #1323)
- m-1 lint D1 MCCS (token unic, fără SubmitEntry, fără reatribuire, apel negardat; B1–B5, B1b, B5b uciși) și m-2 CBOT-F-20 (P1) / CBOT-F-21 (V1) — comise în 6a01d0157; AUDITOR le-a declarat ÎNCHISE.
- Rezervă minoră deschisă: ocolirile lint D1 N1 (`(ledger.OpenPositions as List<…>)?.Clear()`), N2 (`Interlocked.Exchange(ref ledger, …)`), N5 (`AdvisoryOrderIntents is List<…> li → li.Reverse()`).

## WCL current vs initial (MCPA-42, comun cu QUANT)
- Neînceput. FloorGuard A acoperă doar podeaua la distanța INIȚIALĂ; lichidarea de portofoliu prin WCL la distanța CURENTĂ (17/24 IntradayC3) NU e acoperită. Semantica de investigat: NativeContinuousRiskAllocator.cs:503 și utilizările ei; criteriu P(DD≥30%) ≤ 1% (τ = 1% fix). Fără fix până la decizie.

## Blocant Dev/DEMO CSCSA (MCPA-43, #1325)
- Audit APPROVE W/ RES: team/internal-audit-pr1325-d64e7c25.md sha256 63ed7140ff218ade775127fc875062e8076561f23c65bd19a909756072fdf233. Merge GO condiționat (merge main cb3532b72 = 7296e989b + citare pe pinii relaxați = 779fb57ac, ambele făcute; CI 53142121629 nefinalizat la suspendare).
- Dev/DEMO rămâne BLOCAT:
  - M-1: fill-ul cBot (MxmCloud.CleanSlate.cs:1011 → CleanSlateCbotFillLoop.cs:62-63) folosește Used=ledger.MarginEur / Free=ledger.FreeMarginEur brute, fără Compute și pending; lint D1-FILL-BOOK :84-85 impune forma; martor E=1000,M=300,F=700,pending 400 → +400 EUR; O6 supraviețuiește checks.
  - M-2: L4–L6 (reintroducere după trace CSCSA :2141/:2198) trec de lint și checks.
  - m-1: max(committed,M) subestimează pending-ul când M>Σopen (WP1). m-2: allocator fără pending (:2116-2118), eligibilitate cBot pe FreeMargin brut (:872). I-1: CPR9 nu exercită.
- Deblocare: D1 fill cBot prin Compute cu pending + martor O6; D2 lint/martor L4–L6; D3 decizie OWNER/DIRECTOR pe m-1; D4 fixture M≠Σp cu pending.

## Paritate
- Core–Replay–Cloud: #1314 free margin (poartă) merged; #1309 breaker NET/σ Replay=Cloud merged (paritate 720/0); #1322 fill cBot pur merged; #1325 aliniază sizing/fill Cloud (deschis). Rupturi rămase: fill cBot (M-1 #1325), rezerva de slippage unificată, cost bps unic (M1, MCPA-38, pe #1307), FromQuote Wave2, test de paritate pe bară.

## Punct exact de reluare (doar după autorizarea OWNER prin DIRECTOR)
1. Verifică lock-ul; main curent; rebase logic NU — merge normal din main în ambele ramuri.
2. #1325: reia CI pe 779fb57ac (sau după merge main); dacă verde → raport DIRECTOR pentru merge; apoi PR separat D1–D4 (D3 cere decizie).
3. #1323: cere decizia DIRECTOR pentru helper-ul comun (WIP 9c0e20c2); termină inventarul celor 5 gărzi neinventariate; aplică, CI complet verde, AUDITOR verifică doar delta testelor; raport DIRECTOR.
4. Apoi MCPA-42 (WCL cu QUANT), MCPA-38 (M1), MCPA-35 (D31, așteaptă COORDINATOR).
Worktree-uri: team/wt-floorguard-investigation, team/wt-cloud-margin-canonical, team/wt-cbot-fill-pure (istoric). Rapoarte: team/ctrader-floorguard-initial-stop-pr.md, team/ctrader-cloud-free-margin-canonical.md, team/ctrader-checkpoint-live.md.
