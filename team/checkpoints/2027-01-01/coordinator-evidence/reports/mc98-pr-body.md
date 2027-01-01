**Repo PUBLIC — synthetic fixtures only, no real data, no workflow dispatch, no OOS (>= 2025-10-01).** Draft; not for merge until audit.

R1 custody aggregates job pre-FINAL (follows #1316, base origin/main 7974dbd0).

### M-1 — H17 / H22 implemented (all 6 catalog ids; none left at p = 1)
- `research/r1_signal/h17.py` (wave A4-2, descriptive-only): VCOMP/VEXP/DON/SES contexts; exits = port of CausalAsymmetricExitPolicy rules 1-3; theta NET bootstrap with 2-calendar-week blocks; DISJ block in every run, DISC/CONF descriptive blocks only in the FINAL run; family enters the catalog gate with p_F = 1.
- `research/r1_signal/h22.py` (wave A4-3): pooled ridge on the 18 Core raw factors (port of CausalFactorDiscoveryEngine raw[2..19]), nested walk-forward on DISJ (outer test months 2024-11/12, 2025-01; inner 3 chronological blocks; lambda = {0.01, 0.1, 1, 10}·n; 24 h purge/embargo), report lambdaMultByFold / icTrainMean / icRealMean / rhoObs / overfitRisk.
- A4 text itself is NOT rewritten.

### Dated deviations (2027-01-01) — register entry goes in a separate PR
1. **D-H22-1 (2027-01-01):** H22 factor `micro_efficiency_dir` uses commission = 0 bps (Core uses spread + commission + slippage); commission is PENDING (D13 not collected). The factor is otherwise Core-identical.
2. **D-H17-1 (2027-01-01):** H17 initial stop D0 = Core MultiFamilyCausalSignalEngine breakout stop (lookback 24, sigma 2.5·ATR24/close·sqrt(4/2), clamp [0.0015, 0.15]) because R1 has no Core candidate stream from which "the Core candidate initial stop" (A4) could be read.
3. **D-H17-2 (2027-01-01):** exit policy rule 4 (time stop) OFF (TimeStopMode.Disabled, as Core preregistered); rule 5 (partial close) not applicable at minimum lot.
4. **D-H17-3 (2027-01-01):** cost cover C = spread + slippage (commission PENDING); executable extremes = mid ± half of the close spread; NET scope PARTIAL; EUR at min lot not published.
5. **D-H17-4 (2027-01-01):** H17 family p_F = 1 in the 10-family gate (descriptive-only never influences another family's admission); no c1 placebo (theta is not an IC), c2 look-ahead control only.
6. **D-H22-2 (2027-01-01):** H22 contaminated -> evaluated on DISJ only (no stage 2); outer walk-forward tests only Nov, Dec, Jan.
7. Catalog ids still at p = 1 / NOT_IMPLEMENTED: **none** (mechanism kept, CATALOG_NOT_IMPLEMENTED = ()).

### AUDITOR minors m-1..m-9 / QUANT res
- m-1 = QUANT res(1): acceptance recomputes catalog stage-1 p / Simes / BH independently (no producer imports).
- m-2: acceptance recomputes the 104-id BH (qBh tol 1e-6 + bhPass).
- m-3: catalog targets must close inside the window (test).
- m-4: S1 ticks filtered by timestamp before aggregation; OOS ticks counted into oos_rows_dropped_at_load.
- m-5 a-e: value-needs-count, controls not count-exempt, epoch-like numbers rejected (pinned receipt artifactIds only exempt), commission/swap PENDING in costCells, recursive receipt whitelist.
- m-6 interim q documented; m-7 revision.txt bound to provenance + receipt gitHeadCommit (forbidden-value feed to check-tree: documented, unchanged); m-8 W0 uniqueness documented as operational; m-9 count stays 23, independence rule documented.
- QUANT res(2): .US coverage < 50 % flagged (sessionLimitedH) asserted in W0 and FINAL E2E.

### Verification (local)
- Synthetic E2E identical code path: W0 OK (482 s), FINAL OK (916 s, 23/23 criteria true), negative control (broken acceptance -> exit 5, no tree) OK.
- codeFilesDigest (21 code files): `6f5eae6d2b17a32f5c6de11a25c25aded0d720620fca515d2a4edef2ab9938c1`.
- Mutation harness v2: 150 mutants (35 new) — running; matrix in the delta report.
- Economic value: NEDEMONSTRAT (synthetic only).