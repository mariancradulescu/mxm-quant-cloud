# Matrice mutanți R1 @ 5473c915

Harness v2: research/mutation/r1_signal/run_mutants.py --jsonl (KILLED numai prin assertion; byte-code cache dezactivat; reutilizare doar dacă harness=2 + sha256 țintă + sha256 fișier test coincid). Felii ≤10, 3 workeri, rulare completă (nicio reutilizare din v1).

**KILLED 116/116**; supraviețuitori: niciunul

| id | rezultat | țintă | test | mutant | sha256 țintă (8) |
|---|---|---|---|---|---|
| M1 | KILLED | r1_signal/prereg.py | test_prereg_sha_mismatch_exits_10 | prereg sha mismatch not detected | e920f828 |
| M2 | KILLED | r1_signal/prereg.py | test_config_seed_change_detected | config seed not checked for coherence | e920f828 |
| M3 | KILLED | r1_signal/prereg.py | test_config_params_coherence | config B / q not checked for coherence | e920f828 |
| M4 | KILLED | r1_signal/loader.py | test_oos_row_after_filter_exits_13 | OOS row counted but not removed | f574c1cf |
| M5 | KILLED | r1_signal/loader.py | test_oos_values_never_parsed | OOS filter after value parsing | f574c1cf |
| M6 | KILLED | r1_signal/loader.py | test_oos_boundary_exact | > instead of >= at 2025-10-01T00:00Z | f574c1cf |
| M7 | KILLED | r1_signal/engine.py | test_target_crossing_oos_is_missing | target crossing the OOS boundary filled from the next bar | 6868868c |
| M8 | KILLED | r1_signal/engine.py | test_s5_target_exits_14 | S5 used as target (evaluation from 2024-08-27) | 6868868c |
| M9 | KILLED | r1_signal/loader.py | test_s5_lookback_used_for_first_dev_day | S5 excluded entirely (no lookback) | f574c1cf |
| M10 | KILLED | r1_signal/pins.py | test_oos_run_forbidden_exits_12 | OOS run id not scanned in the plan | 3762ff2b |
| M11 | KILLED | r1_signal/pins.py | test_pin_mismatch_before_decrypt | branch pin not compared | 3762ff2b |
| M12 | KILLED | r1_signal/engine.py | test_leak_unknown_key | unauthorised key icSeries in the artefact | 6868868c |
| M13 | KILLED | r1_signal/engine.py | test_leak_array_too_long | IC_t list published per fold | 6868868c |
| M14 | KILLED | r1_signal/engine.py | test_cell_low_n_suppressed | cell below n threshold not suppressed | 6868868c |
| M15 | KILLED | r1_signal/engine.py | test_cost_quantiles_only_p10_p50_p90 | cost quantile p01 published | 6868868c |
| M16 | KILLED | r1_signal/engine.py | test_fold_enum_monthly_only | daily label in fold | 6868868c |
| M17 | KILLED | r1_signal/engine.py | test_missing_config_exits_17 | configuration missing (H7.03 skipped) | 6868868c |
| M18 | KILLED | r1_signal/engine.py | test_h8_pending_not_computed | H8 computed with current terms | 6868868c |
| M19 | KILLED | r1_signal/engine.py | test_bh_family_54 | H8 excluded from BH | 6868868c |
| M20 | KILLED | .github/workflows/mxm-custody-evaluation-and-research.yml | test_workflow_valid_upload_success_only | VALID upload with if: always() | 82041695 |
| M21 | KILLED | r1_signal_aggregates.py | test_check_tree_rejects_acceptance_false | check-tree does not require acceptance.pass | 3603b98f |
| M22 | KILLED | r1_signal_aggregates.py | test_failed_diagnostic_codes_only | FAILED-DIAGNOSTIC carries data lines | 3603b98f |
| M23 | KILLED | r1_signal/engine.py | test_purge_embargo_boundaries | purge / embargo omitted | 6868868c |
| M24 | KILLED | r1_signal/engine.py | test_train_excludes_test_month | test month included in training | 6868868c |
| M25 | KILLED | r1_signal/core_formulas.py | test_spearman_ties_average_ranks | Spearman without average ranks for ties | 3f071e14 |
| M26 | KILLED | r1_signal/core_formulas.py | test_sigma_matches_core_reference | sigma1h with n instead of n-1 | 3f071e14 |
| M27 | KILLED | r1_signal/core_formulas.py | test_donchian_matches_core_reference | Donchian without clamp | 3f071e14 |
| M28 | KILLED | r1_signal/engine.py | test_xs_median_fresh_only | cross-sectional median over symbols without a fresh bar | 6868868c |
| M29 | KILLED | r1_signal/engine.py | test_c2_lookahead_perturbation_future | C2 look-ahead: signal reads bar t+1 | 6868868c |
| M30 | KILLED | r1_signal/engine.py | test_determinism_rerun_identical | bootstrap seed differs per run | 6868868c |
| M31 | KILLED | r1_signal/engine.py | test_swap_pending_without_d13 | swap from current S6 terms | 6868868c |
| M32 | KILLED | r1_signal/engine.py | test_pending_never_unknown | missing term marked unknown | 6868868c |
| MA1 | KILLED | r1_signal/engine.py | test_bh_family_104 | wrong m: BH family over the 63 base+A1 ids instead of all 104 | 6868868c |
| MA2 | KILLED | r1_signal/h9.py | test_h9_is_negation_of_mirror | A1 H9 not negated | db98d628 |
| MA3 | KILLED | r1_signal/h9.py | test_h9_target_inside_window | A1 target spills outside the disjoint window | db98d628 |
| MA4 | KILLED | r1_signal/h9.py | test_h9_verdict_only_disjoint | A1 verdict (BH p) taken from the descriptive window | db98d628 |
| MA5 | KILLED | r1_signal/h9.py | test_h9_se_and_power_published | A1 power not published | db98d628 |
| MA6 | KILLED | r1_signal/prereg.py | test_config_a1_coherence | A1 config with m != 63 accepted | e920f828 |
| MA7 | KILLED | r1_signal/prereg.py | test_expansion_104_ids | A1/SCHEMA expansion: product order not the file list order | e920f828 |
| MA8 | KILLED | r1_signal/prereg.py | test_config_unknown_key_exits_10 | SCHEMA: unknown top-level config key accepted | e920f828 |
| MA9 | KILLED | r1_signal_aggregates.py | test_loader_exception_is_internal_error_not_missing | internal failure (upstream SystemExit) relabelled as a data verdict | 3603b98f |
| MA10 | KILLED | r1_signal/loader.py | test_loader_exception_is_internal_error_not_missing | loader decode error relabelled as an input verdict | f574c1cf |
| MA11 | KILLED | r1_signal_aggregates.py | test_loader_exception_is_internal_error_not_missing | wave2 download/decrypt failure relabelled as an input verdict | 3603b98f |
| MW1 | KILLED | r1_signal/constants.py | test_expansion_104_ids | A3 wave table wrong (H14 moved to A2-2) | ea5ae733 |
| MW2 | KILLED | r1_signal/engine.py | test_w0_run_interim_only_its_60_ids | W0 run: ids outside the wave not given p = 1 | 6868868c |
| MW3 | KILLED | r1_signal/engine.py | test_final_bh_requires_all_waves | final BH published without all waves | 6868868c |
| MW4 | KILLED | r1_signal/constants.py | test_contaminated_verdict_window | H14 contamination (A3) dropped: verdict on the full window | ea5ae733 |
| MR1 | KILLED | r1_signal/constants.py | test_h9_power_uses_final_bar_m104 | R3: power bar on the A1 m = 63 instead of the final m = 104 | ea5ae733 |
| MR2 | KILLED | r1_signal/engine.py | test_a2_3_wave_h8_h15_pending_p1 | R2: H15 not PENDING in A2-3 (left as placeholder) | 6868868c |
| MR3 | KILLED | r1_signal/constants.py | test_bh_family_104 | BH family size changed from 104 | ea5ae733 |
| MC1 | KILLED | r1_signal/prereg.py | test_unregistered_amendment_rejected | unregistered amendment accepted | e920f828 |
| MC2 | KILLED | r1_signal/engine.py | test_catalog_never_in_104 | catalog ids leak into the 104 BH family | 6868868c |
| MC3 | KILLED | r1_signal/catalog.py | test_catalog_hierarchy | Simes/BH order broken: between-family BH skipped (within-family BH first) | 79ef2be2 |
| MC4 | KILLED | r1_signal/catalog.py | test_catalog_hierarchy | family p without Simes (min p) | 79ef2be2 |
| MC5 | KILLED | r1_signal/constants.py | test_catalog_hierarchy | catalog q != 0.10 | ea5ae733 |
| MC6 | KILLED | r1_signal/constants.py | test_catalog_windows | CONF window shifted by 1 h | ea5ae733 |
| MC7 | KILLED | r1_signal/constants.py | test_catalog_windows | DISJ window end shifted by 1 day | ea5ae733 |
| MC8 | KILLED | r1_signal/catalog.py | test_catalog_hierarchy | H17 gets a stage outcome (verdict) | 79ef2be2 |
| MC9 | KILLED | r1_signal/constants.py | test_a4_registered_catalog_separate | wave order broken (A4 waves before the fixed waves) | ea5ae733 |
| MC10 | KILLED | r1_signal/catalog.py | test_catalog_hierarchy | catalog outcome published by an interim run | 79ef2be2 |
| MC11 | KILLED | r1_signal/catalog.py | test_catalog_hierarchy | contaminated survivor sent to CONF stage 2 | 79ef2be2 |
| MC12 | KILLED | r1_signal/catalog.py | test_catalog_windows | 48 h embargo at internal boundaries dropped | 79ef2be2 |
| MC13 | KILLED | r1_signal/catalog.py | test_catalog_windows | contaminated catalog family on DISC instead of DISJ | 79ef2be2 |
| MD1 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_disjoint_computed | A2-1 verdict p taken from the overlap (descriptive) window | b6fceeca |
| MD2 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_verdict_input_ignores_data_after_disjoint | H11/H12 disjoint window extended to 2025-10-01 | b6fceeca |
| MD3 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_verdict_input_ignores_data_after_disjoint | H14 disjoint pairs extended to 2025-10-01 | b6fceeca |
| MD4 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_signal_definitions | H11 volatility gate dropped | b6fceeca |
| MD5 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_signal_definitions | H12 reversal leg dropped (H7 gate instead of sign flip) | b6fceeca |
| MD6 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_signal_definitions | H14 follower sign ignored | b6fceeca |
| MD7 | KILLED | r1_signal/a2_disjoint.py | test_h14_target_must_close_inside_window | H14 target not required inside the window | b6fceeca |
| MD8 | KILLED | r1_signal/a2_disjoint.py | test_a2_1_disjoint_computed | A2-1 disjoint block not confirmatory (no power published) | b6fceeca |
| MD9 | KILLED | r1_signal/leak_guard.py | test_a2_1_pipeline_accepts | validation accepts a contaminated p that is not the disjoint p | f4709430 |
| ME1 | KILLED | r1_signal/a2_walkforward.py | test_h10_definitions | H10 EWMA lambda 0.94 -> 0.97 | 3da0b39b |
| ME2 | KILLED | r1_signal/a2_walkforward.py | test_h10_definitions | H10 metric without the naive benchmark (IC instead of dIC) | 3da0b39b |
| ME3 | KILLED | r1_signal/a2_walkforward.py | test_h10_definitions | H10 target normalised by sigma1h(24) instead of sigma1h(480) | 3da0b39b |
| ME4 | KILLED | r1_signal/a2_walkforward.py | test_har_trained_on_train_only | HAR fitted on the fold's TEST window (leak) | 3da0b39b |
| ME5 | KILLED | r1_signal/a2_walkforward.py | test_h13_sets_and_signals | H13 Ranaldo sign flipped (base currency +1) | 3da0b39b |
| ME6 | KILLED | r1_signal/a2_walkforward.py | test_h13_sets_and_signals | H13.ROLL momentum instead of reversal | 3da0b39b |
| ME7 | KILLED | r1_signal/a2_walkforward.py | test_h13_sets_and_signals | H13.RAN.US keeps the USDHKD peg | 3da0b39b |
| ME8 | KILLED | r1_signal/a2_walkforward.py | test_h13_sets_and_signals | H13 evaluation hour shifted by 1 h | 3da0b39b |
| ME9 | KILLED | r1_signal/a2_walkforward.py | test_h13_sets_and_signals | H13.OPEN.NY window 14->15 instead of 13->15 | 3da0b39b |
| ME10 | KILLED | r1_signal/a2_walkforward.py | test_a2_2_pipeline_accepts | A2-2 non-OK id keeps a p < 1 | 3da0b39b |
| ME11 | KILLED | r1_signal/leak_guard.py | test_a2_2_pipeline_accepts | validation accepts a walk-forward p that is not the block p | f4709430 |
| ME12 | KILLED | r1_signal/acceptance.py | test_a2_2_pipeline_accepts | H16 pending p = 1 not enforced by acceptance | ae1b52e9 |
| ME13 | KILLED | r1_signal/a2_walkforward.py | test_h10_definitions | H10 power on the tier threshold instead of z_BH * se | 3da0b39b |
| ME14 | KILLED | r1_signal/a2_walkforward.py | test_a2_2_pipeline_accepts | constant-d set published as Pearson 0 instead of NOT_TESTABLE | 3da0b39b |
| ME15 | KILLED | r1_signal/engine.py | test_final_run_one_bh_m104 | FINAL run treated as a single wave (no final BH) | 6868868c |
| MK1 | KILLED | r1_signal/catalog_signals.py | test_h18_compression_threshold_is_0_70 | H18 compression threshold 0.70 -> 0.80 | 7e13108f |
| MK2 | KILLED | r1_signal/catalog_signals.py | test_catalog_signal_definitions | H19.MR4 momentum instead of reversal | 7e13108f |
| MK3 | KILLED | r1_signal/catalog_signals.py | test_catalog_signal_definitions | H21 spread median includes bar t | 7e13108f |
| MK4 | KILLED | r1_signal/catalog_signals.py | test_h20_inside_bar_orientation | H20 inside-bar condition reversed | 7e13108f |
| MK5 | KILLED | r1_signal/catalog_signals.py | test_catalog_signal_definitions | Ichimoku cloud not displaced 26 bars | 7e13108f |
| MK6 | KILLED | r1_signal/catalog_signals.py | test_catalog_signal_definitions | daily pivot from the current (incomplete) UTC day | 7e13108f |
| MK7 | KILLED | r1_signal/catalog_signals.py | test_catalog_signal_definitions | Heikin-Ashi open uses the current HA close | 7e13108f |
| MK8 | KILLED | r1_signal/catalog_signals.py | test_catalog_signal_definitions | RSI ratio inverted | 7e13108f |
| MK9 | KILLED | r1_signal/acceptance.py | test_a4_1_pipeline | interim catalog run may publish CONF / outcome | ae1b52e9 |
| MK10 | KILLED | r1_signal/acceptance.py | test_a4_1_pipeline | catalogSeparate ignores catalog ids inside the 104 | ae1b52e9 |
| MK11 | KILLED | r1_signal/catalog_signals.py | test_catalog_signals_causal_and_windows | catalog rows not required inside the window | 7e13108f |
| MK12 | KILLED | r1_signal/catalog_signals.py | test_catalog_signals_causal_and_windows | CONF stage 2 also for contaminated families | 7e13108f |
| MK13 | KILLED | r1_signal/constants.py | test_a4_2_a4_3_fail_closed_before_any_computation | wave A4-2 (H17, not implemented) accepted | ea5ae733 |
| MK14 | KILLED | r1_signal/catalog_signals.py | test_a4_1_pipeline | contaminated catalog id on DISC in the job | 7e13108f |
| MK15 | KILLED | r1_signal/catalog_signals.py | test_catalog_signals_causal_and_windows | catalog signal reads the bar after t (look-ahead) | 7e13108f |
| MK16 | KILLED | r1_signal/acceptance.py | test_conf_never_for_contaminated_family_in_final | catalogSeparate accepts a CONF block for a contaminated family (CONF set not recomputed) | ae1b52e9 |
| ML1 | KILLED | r1_signal/leak_guard.py | test_count_governed_lists_exempt_only | generic MAX_LIST exemption widened to a non-record list | f4709430 |
| ML2 | KILLED | r1_signal/leak_guard.py | test_count_governed_lists_exempt_only | count-governed record lists capped by MAX_LIST again (FINAL over 38 symbols -> exit 16) | f4709430 |
| MQ1 | KILLED | r1_signal/catalog.py | test_a_final_without_a4_2_a4_3_and_not_implemented_p1 | (a) catalog final requires the non-implemented waves A4-2/A4-3 again | 79ef2be2 |
| MQ2 | KILLED | r1_signal/catalog_signals.py | test_a_final_without_a4_2_a4_3_and_not_implemented_p1 | (a) H17/H22 NOT_IMPLEMENTED without the explicit stage-1 p = 1 | 7e13108f |
| MQ3 | KILLED | r1_signal/catalog_signals.py | test_b_final_uses_published_stage1_p | (b) catalog final ignores the computed stage-1 p-values (all 1.0) | 7e13108f |
| MQ4 | KILLED | r1_signal/acceptance.py | test_b_final_uses_published_stage1_p | (b) acceptance does not recompute the outcomes from the published p-values | ae1b52e9 |
| MQ5 | KILLED | r1_signal/catalog_signals.py | test_c_stage2_wired_for_uncontaminated_survivors | (c) stage 2 on CONF not wired into the job | 7e13108f |
| MQ6 | KILLED | r1_signal/acceptance.py | test_h15_requires_explicit_p1 | minor: H15 p = 1 not enforced by the validator | ae1b52e9 |
| MQ7 | KILLED | r1_signal/catalog.py | test_monetization_pending_never_pass_fail | QUANT: stage-2 IC pass with monetization pending reported as FAIL | 79ef2be2 |
| MQ8 | KILLED | r1_signal/constants.py | test_net_partial_label | QUANT: partial netBps missing-components list incomplete | ea5ae733 |
| MS1 | KILLED | r1_signal/engine.py | test_equity_session_limited_crypto_not | session-limited horizons never declared (threshold 0) | 6868868c |
| MS2 | KILLED | r1_signal/engine.py | test_equity_session_limited_crypto_not | missing targets counted as OK in the coverage table | 6868868c |
| MS3 | KILLED | r1_signal/acceptance.py | test_acceptance_requires_declared_rule | acceptance does not recompute the declared session rule | ae1b52e9 |
