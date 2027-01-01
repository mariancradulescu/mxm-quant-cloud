# COORDINATOR — R1 pre-FINAL delta report @4f7cbe02

Data: 2027-01-01, ora 15:05 EET. Repo PUBLIC mariancradulescu/mxm-quant-cloud.

## Identificare (VERIFICAT)
- PR: #1327 „R1 pre-FINAL”, DRAFT, nu este mergeuit. Branch feat/r1-prefinal-h17-h22.
- Bază: origin/main 7974dbd0 (main a avansat între timp la cb3532b7 prin #1324; NU am făcut merge cu main, CI nu l-a cerut).
- Head: 4f7cbe02932877721977f2b7a7b8edbb0b7c6968. Commit anterior: 6cda8912 (rularea CI 53133875358 a fost anulată de grupul de concurență la push-ul următor).
- CI: run 53136977417 „Verify native foundation”, **completed / success** la 15:01 EET. Joburi: verify = success; r1_e2e_synthetic (test_e2e_w0, test_e2e_final, test_e2e_rejects_broken_acceptance) = success.
- Fișiere modificate (12 fișiere: +1610 / −99):
  - noi: research/r1_signal/h17.py și research/r1_signal/h22.py;
  - modificate: acceptance.py, catalog.py, catalog_signals.py, constants.py, leak_guard.py, r1_signal_aggregates.py;
  - teste: test_r1_signal_aggregates.py, test_r1_signal_e2e.py, test_r1_signal_hardening.py;
  - research/mutation/r1_signal/mutants.py.
- NU au fost atinse: docs/OWNER_SPEC.md, NativeBrokerContractCosts.cs, fișierele checkpoint, mxm-audit-reports, external-audit și workflow-urile. Fără dispatch, fără date reale, fără OOS.
- codeFilesDigest (21 fișiere de cod):
  - @4f7cbe02: **4245030a841f892c01ce21b0ad1e606f8f73d5d125c4a0349dd1b217213318b6**
  - @6cda8912: 6f5eae6d…38c1
  - Se schimbă față de #1316 pentru că CODE_FILES include acum h17/h22. Mecanismul celor 12 pinuri a rămas neschimbat.

## Închiderea fiecărui punct (VERIFICAT pe fixture-uri sintetice)
- **M-1:** toate cele 6 id-uri sunt implementate. Niciun id nu rămâne la p=1 (CATALOG_NOT_IMPLEMENTED = (); mecanismul a fost păstrat și e testat de test_a_declared_not_implemented_family_keeps_p1).
  - **H17 (A4-2), doar descriptiv:**
    - contextele VCOMP/VEXP/DON/SES;
    - ieșiri prin portul CausalAsymmetricExitPolicy, regulile 1–3;
    - θ NET cu bootstrap pe blocuri de 2 săptămâni calendaristice;
    - bloc DISJ în orice rulare; DISC/CONF doar în FINAL;
    - p_F = 1 în poarta familiilor.
  - **H22 (A4-3):**
    - ridge pooled pe cei 18 factori raw Core (portul ComputeRawFactors raw[2..19]);
    - walk-forward nested pe DISJ (teste 2024-11 / 2024-12 / 2025-01, 3 blocuri interne, λ = {0.01, 0.1, 1, 10}·n, purge/embargo 24 h);
    - raport nested: lambdaMultByFold, icTrainMean, icRealMean, rhoObs, overfitRisk.
  - A4 nu a fost rescris.
- **m-1 = QUANT res (1):** acceptance recalculează independent p-ul de stage 1, Simes și BH pentru catalog, fără importuri din producer. Punct unic p_F = 1 pentru H17 (mutantul O5 este KILLED).
- **m-2:** BH pe cele 104 id-uri este recalculat în acceptance (qBh cu toleranță 1e-6, plus bhPass).
- **m-3:** ținta trebuie să se închidă în interiorul ferestrei (test + mutanții O3 și MK11).
- **m-4:** tick-urile S1 sunt filtrate după timestamp înainte de agregare. Tick-urile OOS se adună în oos_rows_dropped_at_load; limita >= este testată.
- **m-5:**
  - (a) orice valoare cere count-ul ei;
  - (b) „controls” nu mai e scutit de regula count;
  - (c) numerele de tip epoch din [1e9, 1e12] sunt respinse (excepție unică: artifactIds fixate sub $.inputs);
  - (d) commission/swap sunt PENDING în costCells;
  - (e) whitelist recursiv pentru receipt.
- **m-6:** q interim documentat (nu se publică niciun q interim).
- **m-7:** revision.txt este legat de provenance.gitHeadCommit și de receipt codeVersion.gitHeadCommit. Partea cu valorile interzise la check-tree rămâne doar documentată.
- **m-8:** unicitatea W0 este documentată ca operațională.
- **m-9:** numărul de criterii rămâne 23; regula de independență este documentată.
- **QUANT res (2):** acoperirea .US < 50 % este marcată (sessionLimitedH, cu targetsOk < 0,5·gridTimes) și verificată în E2E W0 și FINAL.

## E2E sintetic, aceeași cale de cod (VERIFICAT local la 6cda8912 și în CI la 4f7cbe02)
- W0: OK în 482 s, 23/23 criterii true.
- FINAL: OK în 916 s, 23/23 true. wavesEvaluated = A4-1..A4-4, zero NOT_IMPLEMENTED.
  - Id-uri: H17.VCOMP, VEXP, SES = OK; H17.DON.DX = SUPPRESSED_LOW_N (pe date sintetice, |donchian| = 1 exact este rar); H22.H4 și H22.H8 = OK.
  - familyP(H17) = 1.0; zero familii admise.
- Control negativ (acceptance stricat → exit 5, niciun arbore VALID): OK.
- Suitele unitare: hardening 41/41 OK. test_r1_signal_aggregates a avut 2 eșecuri de așteptare, ambele cauzate intenționat de această schimbare și corectate:
  - q(H21): 0.125 → 0.166667, din cauza p_F(H17) = 1;
  - check_tree: m-7 prinde acum primul cazul „commit gol”; cazul acceptance = false a fost păstrat separat.
- Suita completă: verde în CI (job verify).

## Eșec de cod #1 și corecția lui
- La prima rulare E2E, W0 și FINAL au ieșit cu exit 16 și codul MXM_R1_LEAK_EPOCH_INT.
- Cauza: noua regulă m-5c a lovit artifactIds fixate din receipt (de exemplu 17940033755).
- Corecția: _pinned_artifact_id scutește doar cheia artifactIds de sub $.inputs.*, plus un test pozitiv și unul negativ.
- La a doua rulare E2E: W0 și FINAL OK. Nu a mai fost necesară o a treia încercare.

## Mutation testing, harness v2 (PYTHONDONTWRITEBYTECODE=1, fără cache de bytecode, 4 workeri în worktree-uri separate)
- **Înainte, @6cda8912: 146/150 KILLED.**
  - N6 SURVIVED: intrarea la mid nu era detectabilă, pentru că testul folosea o ieșire pe stop relativ la intrare.
  - N16 SURVIVED: gardă redundantă, deci mutant echivalent.
  - NM5d SURVIVED: testul era respins de un ENUM de simbol, nu de regula commission.
  - NM5c NOT_APPLIED: textul s-a schimbat după corecția pentru artifactIds.
- **Corecții:**
  - N6: test nou cu ieșire cenzurată (ASK la intrare, BID la ieșire).
  - N16: garda redundantă din _stage1_p a fost eliminată; mutantul este reorientat pe punctul unic p_F = 1 din _catalog_recompute.
  - NM5d: simbol valid, control pozitiv și verificarea căii costCells[0].commission_swap_pending.
  - NM5c: reorientat pe linia nouă.
- **După, @4f7cbe02: 150/150 KILLED.** 38 de mutanți noi sau reorientați; restul reutilizați din jsonl doar acolo unde sha256-ul țintei și al fișierului de test coincid. **Zero supraviețuitori.**
- Limită declarată: mutanții acoperă regulile de decizie implementate; c2 look-ahead pentru H22 (pe panel perturbat) nu are mutant dedicat.

| id | mutant | target | killing test | result |
|---|---|---|---|---|
| M1 | prereg sha mismatch not detected | prereg.py | test_prereg_sha_mismatch_exits_10 | KILLED |
| M10 | OOS run id not scanned in the plan | pins.py | test_oos_run_forbidden_exits_12 | KILLED |
| M11 | branch pin not compared | pins.py | test_pin_mismatch_before_decrypt | KILLED |
| M12 | unauthorised key icSeries in the artefact | engine.py | test_leak_unknown_key | KILLED |
| M13 | IC_t list published per fold | engine.py | test_leak_array_too_long | KILLED |
| M14 | cell below n threshold not suppressed | engine.py | test_cell_low_n_suppressed | KILLED |
| M15 | cost quantile p01 published | engine.py | test_cost_quantiles_only_p10_p50_p90 | KILLED |
| M16 | daily label in fold | engine.py | test_fold_enum_monthly_only | KILLED |
| M17 | configuration missing (H7.03 skipped) | engine.py | test_missing_config_exits_17 | KILLED |
| M18 | H8 computed with current terms | engine.py | test_h8_pending_not_computed | KILLED |
| M19 | H8 excluded from BH | engine.py | test_bh_family_54 | KILLED |
| M2 | config seed not checked for coherence | prereg.py | test_config_seed_change_detected | KILLED |
| M20 | VALID upload with if: always() | mxm-custody-evaluation-and-research.yml | test_workflow_valid_upload_success_only | KILLED |
| M21 | check-tree does not require acceptance.pass | r1_signal_aggregates.py | test_check_tree_rejects_acceptance_false | KILLED |
| M22 | FAILED-DIAGNOSTIC carries data lines | r1_signal_aggregates.py | test_failed_diagnostic_codes_only | KILLED |
| M23 | purge / embargo omitted | engine.py | test_purge_embargo_boundaries | KILLED |
| M24 | test month included in training | engine.py | test_train_excludes_test_month | KILLED |
| M25 | Spearman without average ranks for ties | core_formulas.py | test_spearman_ties_average_ranks | KILLED |
| M26 | sigma1h with n instead of n-1 | core_formulas.py | test_sigma_matches_core_reference | KILLED |
| M27 | Donchian without clamp | core_formulas.py | test_donchian_matches_core_reference | KILLED |
| M28 | cross-sectional median over symbols without a fresh bar | engine.py | test_xs_median_fresh_only | KILLED |
| M29 | C2 look-ahead: signal reads bar t+1 | engine.py | test_c2_lookahead_perturbation_future | KILLED |
| M3 | config B / q not checked for coherence | prereg.py | test_config_params_coherence | KILLED |
| M30 | bootstrap seed differs per run | engine.py | test_determinism_rerun_identical | KILLED |
| M31 | swap from current S6 terms | engine.py | test_swap_pending_without_d13 | KILLED |
| M32 | missing term marked unknown | engine.py | test_pending_never_unknown | KILLED |
| M4 | OOS row counted but not removed | loader.py | test_oos_row_after_filter_exits_13 | KILLED |
| M5 | OOS filter after value parsing | loader.py | test_oos_values_never_parsed | KILLED |
| M6 | > instead of >= at 2025-10-01T00:00Z | loader.py | test_oos_boundary_exact | KILLED |
| M7 | target crossing the OOS boundary filled from the next bar | engine.py | test_target_crossing_oos_is_missing | KILLED |
| M8 | S5 used as target (evaluation from 2024-08-27) | engine.py | test_s5_target_exits_14 | KILLED |
| M9 | S5 excluded entirely (no lookback) | loader.py | test_s5_lookback_used_for_first_dev_day | KILLED |
| MA1 | wrong m: BH family over the 63 base+A1 ids instead of all 104 | engine.py | test_bh_family_104 | KILLED |
| MA10 | loader decode error relabelled as an input verdict | loader.py | test_loader_exception_is_internal_error_not_missing | KILLED |
| MA11 | wave2 download/decrypt failure relabelled as an input verdict | r1_signal_aggregates.py | test_loader_exception_is_internal_error_not_missing | KILLED |
| MA2 | A1 H9 not negated | h9.py | test_h9_is_negation_of_mirror | KILLED |
| MA3 | A1 target spills outside the disjoint window | h9.py | test_h9_target_inside_window | KILLED |
| MA4 | A1 verdict (BH p) taken from the descriptive window | h9.py | test_h9_verdict_only_disjoint | KILLED |
| MA5 | A1 power not published | h9.py | test_h9_se_and_power_published | KILLED |
| MA6 | A1 config with m != 63 accepted | prereg.py | test_config_a1_coherence | KILLED |
| MA7 | A1/SCHEMA expansion: product order not the file list order | prereg.py | test_expansion_104_ids | KILLED |
| MA8 | SCHEMA: unknown top-level config key accepted | prereg.py | test_config_unknown_key_exits_10 | KILLED |
| MA9 | internal failure (upstream SystemExit) relabelled as a data verdict | r1_signal_aggregates.py | test_loader_exception_is_internal_error_not_missing | KILLED |
| MC1 | unregistered amendment accepted | prereg.py | test_unregistered_amendment_rejected | KILLED |
| MC10 | catalog outcome published by an interim run | catalog.py | test_catalog_hierarchy | KILLED |
| MC11 | contaminated survivor sent to CONF stage 2 | catalog.py | test_catalog_hierarchy | KILLED |
| MC12 | 48 h embargo at internal boundaries dropped | catalog.py | test_catalog_windows | KILLED |
| MC13 | contaminated catalog family on DISC instead of DISJ | catalog.py | test_catalog_windows | KILLED |
| MC2 | catalog ids leak into the 104 BH family | engine.py | test_catalog_never_in_104 | KILLED |
| MC3 | Simes/BH order broken: between-family BH skipped (within-family BH first) | catalog.py | test_catalog_hierarchy | KILLED |
| MC4 | family p without Simes (min p) | catalog.py | test_catalog_hierarchy | KILLED |
| MC5 | catalog q != 0.10 | constants.py | test_catalog_hierarchy | KILLED |
| MC6 | CONF window shifted by 1 h | constants.py | test_catalog_windows | KILLED |
| MC7 | DISJ window end shifted by 1 day | constants.py | test_catalog_windows | KILLED |
| MC8 | H17 gets a stage outcome (verdict) | catalog.py | test_catalog_hierarchy | KILLED |
| MC9 | wave order broken (A4 waves before the fixed waves) | constants.py | test_a4_registered_catalog_separate | KILLED |
| MD1 | A2-1 verdict p taken from the overlap (descriptive) window | a2_disjoint.py | test_a2_1_disjoint_computed | KILLED |
| MD2 | H11/H12 disjoint window extended to 2025-10-01 | a2_disjoint.py | test_a2_1_verdict_input_ignores_data_after_disjoint | KILLED |
| MD3 | H14 disjoint pairs extended to 2025-10-01 | a2_disjoint.py | test_a2_1_verdict_input_ignores_data_after_disjoint | KILLED |
| MD4 | H11 volatility gate dropped | a2_disjoint.py | test_a2_1_signal_definitions | KILLED |
| MD5 | H12 reversal leg dropped (H7 gate instead of sign flip) | a2_disjoint.py | test_a2_1_signal_definitions | KILLED |
| MD6 | H14 follower sign ignored | a2_disjoint.py | test_a2_1_signal_definitions | KILLED |
| MD7 | H14 target not required inside the window | a2_disjoint.py | test_h14_target_must_close_inside_window | KILLED |
| MD8 | A2-1 disjoint block not confirmatory (no power published) | a2_disjoint.py | test_a2_1_disjoint_computed | KILLED |
| MD9 | validation accepts a contaminated p that is not the disjoint p | leak_guard.py | test_a2_1_pipeline_accepts | KILLED |
| ME1 | H10 EWMA lambda 0.94 -> 0.97 | a2_walkforward.py | test_h10_definitions | KILLED |
| ME10 | A2-2 non-OK id keeps a p < 1 | a2_walkforward.py | test_a2_2_pipeline_accepts | KILLED |
| ME11 | validation accepts a walk-forward p that is not the block p | leak_guard.py | test_a2_2_pipeline_accepts | KILLED |
| ME12 | H16 pending p = 1 not enforced by acceptance | acceptance.py | test_a2_2_pipeline_accepts | KILLED |
| ME13 | H10 power on the tier threshold instead of z_BH * se | a2_walkforward.py | test_h10_definitions | KILLED |
| ME14 | constant-d set published as Pearson 0 instead of NOT_TESTABLE | a2_walkforward.py | test_a2_2_pipeline_accepts | KILLED |
| ME15 | FINAL run treated as a single wave (no final BH) | engine.py | test_final_run_one_bh_m104 | KILLED |
| ME2 | H10 metric without the naive benchmark (IC instead of dIC) | a2_walkforward.py | test_h10_definitions | KILLED |
| ME3 | H10 target normalised by sigma1h(24) instead of sigma1h(480) | a2_walkforward.py | test_h10_definitions | KILLED |
| ME4 | HAR fitted on the fold's TEST window (leak) | a2_walkforward.py | test_har_trained_on_train_only | KILLED |
| ME5 | H13 Ranaldo sign flipped (base currency +1) | a2_walkforward.py | test_h13_sets_and_signals | KILLED |
| ME6 | H13.ROLL momentum instead of reversal | a2_walkforward.py | test_h13_sets_and_signals | KILLED |
| ME7 | H13.RAN.US keeps the USDHKD peg | a2_walkforward.py | test_h13_sets_and_signals | KILLED |
| ME8 | H13 evaluation hour shifted by 1 h | a2_walkforward.py | test_h13_sets_and_signals | KILLED |
| ME9 | H13.OPEN.NY window 14->15 instead of 13->15 | a2_walkforward.py | test_h13_sets_and_signals | KILLED |
| MK1 | H18 compression threshold 0.70 -> 0.80 | catalog_signals.py | test_h18_compression_threshold_is_0_70 | KILLED |
| MK10 | catalogSeparate ignores catalog ids inside the 104 | acceptance.py | test_a4_1_pipeline | KILLED |
| MK11 | catalog rows not required inside the window | catalog_signals.py | test_catalog_signals_causal_and_windows | KILLED |
| MK12 | CONF stage 2 also for contaminated families | catalog_signals.py | test_catalog_signals_causal_and_windows | KILLED |
| MK13 | unknown wave accepted by the run gate (fail-closed removed) | engine.py | test_a4_2_a4_3_fail_closed_before_any_computation | KILLED |
| MK14 | contaminated catalog id on DISC in the job | catalog_signals.py | test_a4_1_pipeline | KILLED |
| MK15 | catalog signal reads the bar after t (look-ahead) | catalog_signals.py | test_catalog_signals_causal_and_windows | KILLED |
| MK16 | catalogSeparate accepts a CONF block for a contaminated family (CONF set not recomputed) | acceptance.py | test_conf_never_for_contaminated_family_in_final | KILLED |
| MK2 | H19.MR4 momentum instead of reversal | catalog_signals.py | test_catalog_signal_definitions | KILLED |
| MK3 | H21 spread median includes bar t | catalog_signals.py | test_catalog_signal_definitions | KILLED |
| MK4 | H20 inside-bar condition reversed | catalog_signals.py | test_h20_inside_bar_orientation | KILLED |
| MK5 | Ichimoku cloud not displaced 26 bars | catalog_signals.py | test_catalog_signal_definitions | KILLED |
| MK6 | daily pivot from the current (incomplete) UTC day | catalog_signals.py | test_catalog_signal_definitions | KILLED |
| MK7 | Heikin-Ashi open uses the current HA close | catalog_signals.py | test_catalog_signal_definitions | KILLED |
| MK8 | RSI ratio inverted | catalog_signals.py | test_catalog_signal_definitions | KILLED |
| MK9 | interim catalog run may publish CONF / outcome | acceptance.py | test_a4_1_pipeline | KILLED |
| ML1 | generic MAX_LIST exemption widened to a non-record list | leak_guard.py | test_count_governed_lists_exempt_only | KILLED |
| ML2 | count-governed record lists capped by MAX_LIST again (FINAL over 38 symbols -> exit 16) | leak_guard.py | test_count_governed_lists_exempt_only | KILLED |
| MQ1 | (a) catalog final reached without the H17 / H22 waves | constants.py | test_a_final_with_h17_descriptive_and_h22_evaluated | KILLED |
| MQ2 | (a) declared-not-implemented family without the explicit stage-1 p = 1 | catalog_signals.py | test_a_declared_not_implemented_family_keeps_p1 | KILLED |
| MQ3 | (b) catalog final ignores the computed stage-1 p-values (all 1.0) | catalog_signals.py | test_b_final_uses_published_stage1_p | KILLED |
| MQ4 | (b) acceptance does not recompute the outcomes from the published p-values | acceptance.py | test_b_final_uses_published_stage1_p | KILLED |
| MQ5 | (c) stage 2 on CONF not wired into the job | catalog_signals.py | test_c_stage2_wired_for_uncontaminated_survivors | KILLED |
| MQ6 | minor: H15 p = 1 not enforced by the validator | acceptance.py | test_h15_requires_explicit_p1 | KILLED |
| MQ7 | QUANT: stage-2 IC pass with monetization pending reported as FAIL | catalog.py | test_monetization_pending_never_pass_fail | KILLED |
| MQ8 | QUANT: partial netBps missing-components list incomplete | constants.py | test_net_partial_label | KILLED |
| MR1 | R3: power bar on the A1 m = 63 instead of the final m = 104 | constants.py | test_h9_power_uses_final_bar_m104 | KILLED |
| MR2 | R2: H15 not PENDING in A2-3 (left as placeholder) | engine.py | test_a2_3_wave_h8_h15_pending_p1 | KILLED |
| MR3 | BH family size changed from 104 | constants.py | test_bh_family_104 | KILLED |
| MS1 | session-limited horizons never declared (threshold 0) | engine.py | test_equity_session_limited_crypto_not | KILLED |
| MS2 | missing targets counted as OK in the coverage table | engine.py | test_equity_session_limited_crypto_not | KILLED |
| MS3 | acceptance does not recompute the declared session rule | acceptance.py | test_acceptance_requires_declared_rule | KILLED |
| MW1 | A3 wave table wrong (H14 moved to A2-2) | constants.py | test_expansion_104_ids | KILLED |
| MW2 | W0 run: ids outside the wave not given p = 1 | engine.py | test_w0_run_interim_only_its_60_ids | KILLED |
| MW3 | final BH published without all waves | engine.py | test_final_bh_requires_all_waves | KILLED |
| MW4 | H14 contamination (A3) dropped: verdict on the full window | constants.py | test_contaminated_verdict_window | KILLED |
| N1 | H17 break-even armed at 0.5 D0 | h17.py | test_step_rules_long_and_short | KILLED |
| N10 | H17 SES window extended to 17 UTC | h17.py | test_context_boundaries | KILLED |
| N11 | H17 DON channel touch relaxed | h17.py | test_context_boundaries | KILLED |
| N12 | H17 NET without slippage | h17.py | test_gap_and_stop_fills_mfe_mae_convention | KILLED |
| N13 | H17 theta bootstrap with 1-week blocks | h17.py | test_theta_bootstrap_week_blocks | KILLED |
| N14 | H17 DISC / CONF blocks published in an interim run | h17.py | test_a4_2_pipeline | KILLED |
| N15 | H17 family p enters the gate (producer) | catalog.py | test_family_gate_p1_for_descriptive_h17 | KILLED |
| N16 | H17 family p enters the gate (acceptance extraction) | acceptance.py | test_a_final_with_h17_descriptive_and_h22_evaluated | KILLED |
| N17 | H22 outer test month leaks into training | h22.py | test_walk_forward_training_purged_before_each_test_month | KILLED |
| N18 | H22 inner purge / embargo removed | h22.py | test_purge_embargo_inner | KILLED |
| N19 | H22 lambda not scaled by n | h22.py | test_ridge_standardised_on_training_block | KILLED |
| N2 | H17 stop may be relaxed | h17.py | test_step_rules_long_and_short | KILLED |
| N20 | H22 lambda grid changed | h22.py | test_ridge_standardised_on_training_block | KILLED |
| N21 | H22 Core EMA24 alpha 2/24 | h22.py | test_raw_factors_core_formulas | KILLED |
| N22 | H22 cross-sectional median not removed | h22.py | test_raw_factors_core_formulas | KILLED |
| N23 | H22 commission silently non-zero | h22.py | test_ridge_standardised_on_training_block | KILLED |
| N3 | H17 crossed target applied instantly (no deferral) | h17.py | test_step_rules_long_and_short | KILLED |
| N4 | H17 gap through the stop filled at the stop | h17.py | test_gap_and_stop_fills_mfe_mae_convention | KILLED |
| N5 | H17 MFE includes the favourable extreme of the stop bar | h17.py | test_gap_and_stop_fills_mfe_mae_convention | KILLED |
| N6 | H17 entry at mid (spread side ignored) | h17.py | test_executable_sides_and_cost_cover | KILLED |
| N7 | H17 censoring edge ignored | h17.py | test_censoring_edge_marks_last_close | KILLED |
| N8 | H17 D0 volatility multiple 2.0 | h17.py | test_stop_fraction_matches_core_formula | KILLED |
| N9 | H17 VCOMP threshold inclusive | h17.py | test_context_boundaries | KILLED |
| NM2 | m-2: published qBh / bhPass not recomputed | acceptance.py | test_m2_bh_recomputed | KILLED |
| NM4a | m-4: S1 tick at exactly 2025-10-01 kept | r1_signal_aggregates.py | test_m4_filter_before_aggregation_counts_ticks | KILLED |
| NM4b | m-4: S1 aggregation reads the unfiltered file | r1_signal_aggregates.py | test_m4_parity_path_uses_filtered_file | KILLED |
| NM5a | m-5a: value published without its count | leak_guard.py | test_m5_a_value_without_count | KILLED |
| NM5b | m-5b: controls exempt as a count key again | leak_guard.py | test_m5_b_controls_not_exempt | KILLED |
| NM5c | m-5c: epoch-like integers accepted | leak_guard.py | test_m5_c_epoch_numbers | KILLED |
| NM5d | m-5d: commission value accepted in costCells | leak_guard.py | test_m5_d_commission_in_cost_cells | KILLED |
| NM5e | m-5e: receipt nested keys not whitelisted | leak_guard.py | test_m5_e_receipt_nested_keys | KILLED |
| NM7 | m-7: revision.txt not bound to the provenance commit | r1_signal_aggregates.py | test_m7_revision_bound | KILLED |
| O3 | m-3: catalog targets not required inside the window | catalog_signals.py | test_m3_target_outside_window_excluded | KILLED |
| O5 | m-1: producer halves the stage-1 p (acceptance must recompute independently) | catalog_signals.py | test_a_final_with_h17_descriptive_and_h22_evaluated | KILLED |


## Deviații datate (textul exact; înregistrarea în registru se face în PR separat)
1. **D-H22-1 (2027-01-01):** H22 factor `micro_efficiency_dir` uses commission = 0 bps (Core uses spread + commission + slippage); commission is PENDING (D13 not collected). The factor is otherwise Core-identical.
2. **D-H17-1 (2027-01-01):** H17 initial stop D0 = Core MultiFamilyCausalSignalEngine breakout stop (lookback 24, sigma 2.5·ATR24/close·sqrt(4/2), clamp [0.0015, 0.15]) because R1 has no Core candidate stream from which "the Core candidate initial stop" (A4) could be read.
3. **D-H17-2 (2027-01-01):** exit policy rule 4 (time stop) OFF (TimeStopMode.Disabled, as Core preregistered); rule 5 (partial close) not applicable at minimum lot.
4. **D-H17-3 (2027-01-01):** cost cover C = spread + slippage (commission PENDING); executable extremes = mid ± half of the close spread; NET scope PARTIAL; EUR at min lot not published.
5. **D-H17-4 (2027-01-01):** H17 family p_F = 1 in the 10-family gate (descriptive-only never influences another family's admission); no c1 placebo (theta is not an IC), c2 look-ahead control only.
6. **D-H22-2 (2027-01-01):** H22 contaminated -> evaluated on DISJ only (no stage 2); outer walk-forward tests only Nov, Dec, Jan.
7. Catalog ids still at p = 1 / NOT_IMPLEMENTED: **none**.

## Elemente nefavorabile și riscuri deschise
- **Valoarea economică este NEDEMONSTRATĂ.** Totul a rulat doar pe date sintetice; nu există nicio rulare pe date reale (dispatch interzis în această sarcină).
- H17.DON.DX poate avea N mic și pe date reale (condiția |d24| == 1 exact). Pe date sintetice a ieșit SUPPRESSED_LOW_N.
- H22: fereastra DISJ are doar 3 luni de test, deci putere redusă. Pe datele sintetice overfitRisk = true.
- Deviațiile D-H17-1 și D-H22-1 schimbă ipoteza față de textul A4 și cer ratificare QUANT/AUDITOR. Registrul este încă neactualizat (urmează PR separat).
- Main a avansat (cb3532b7, #1324). Branch-ul nu e rebazat; înainte de merge trebuie verificat dacă există conflicte.
- Partea a doua din m-7 (check-tree nu primește valorile interzise) a rămas doar documentată.
- Timp E2E FINAL de aproximativ 15 min local; în CI, verify a durat aproximativ 46 min.
