# PR #1310: mutation matrix (branch head 39191969; rows carry the code head they ran on: a75116803 for 75 rows, 23ded7db7 for MV7 re-run after its witness test; git diff a75116803..39191969 over every mutated file and the R0 test/validator is only the one added W3 value ACCT_HEDGED plus main merge outside R0)

Serial runs, one at a time; the box was free of other dotnet/msbuild/testhost work before each run. Kill criterion: build fails (COMPILE, which does not count as a test kill), or the C# self-test fails, or 'python -m unittest research.test_r0_feasibility_aggregates' fails (failfast: the first killing test is recorded). Every row carries the code head it ran on (m-8). Raw rows are in the .jsonl next to this file.

**Result: 76/76 KILLED, 0 survivors, 0 compile kills.** M13 is N/A (no bisection to mutate; see Deviation 3).

| spec | mutant | file | outcome | killing test | head |
|---|---|---|---|---|---|
| M16 | M16a_validator_extra_top_key | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| M16 | M16b_validator_extra_record_key | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| M17 | M17_check_tree_extra_file | r0_feasibility_aggregates.py | KILLED (KILLED_BY_CODE_ASSERTION: semantic equivalent, exact code MXM_R0_TREE_NOT_ALLOWLISTED asserted) | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| M19 | M19_int_gt_1e12_removed | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| M20 | M20a_py_parity_always_identical | r0_feasibility_aggregates.py | KILLED | test_bar_parity_mismatch_is_reported | a75116803 |
| M20 | M20c_validator_usable_flag | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| R1 | R1a_check_tree_accepts_not_usable | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| R1 | R1b_check_tree_accepts_acceptance_fail | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| R1 | R1c_valid_upload_always | mxm-custody-evaluation-and-research.yml | KILLED | test_valid_upload_success_only_and_failed_diagnostic_named | a75116803 |
| MA | MA1_economics_public | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MA | MA2_passesMinLot_public | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MA | MA3_tierStatus_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA4_costThresholds_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA5_costRt_commission_crt_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA6_termsStatus_commission_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA7_swapPerNight_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA8_volumesAtMargin_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA9_costRtBps_commission_total_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA10_rules_margin_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA11_coreSources_commission_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA12_divergences_leverage_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA13_correlation_minlot_universe_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA14_correlation_cell_passesMinLot_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA15_gapsToFill_economics_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA16_barDivergence_cost_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA17_barDivergence_cost_errors_public | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MA | MA18_evaluate_skips_projection | r0_feasibility_aggregates.py | KILLED | test_evaluate_projects_before_finalize_and_write | a75116803 |
| MI | MI1_AccountSwapFree_key_reintroduced | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MI | MI2_SWAP_FREE_ACCT_value_reintroduced | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MI | MI3_marginPerUnitEur_reintroduced | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MI | MI4_leverage_reintroduced | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MI | MI5_commission_reintroduced | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MI | MI6_swap_reintroduced | r0_feasibility_aggregates.py | KILLED | test_projection_removes_every_sealed_item | a75116803 |
| MV | MV1_key_scan_no_swap | r0_feasibility_aggregates.py | KILLED | test_section7_all_pass_and_each_criterion_breaks | a75116803 |
| MV | MV11_acceptance_zeroSealed_constant | r0_feasibility_aggregates.py | KILLED | test_section7_all_pass_and_each_criterion_breaks | a75116803 |
| P | P3_valid_upload_or_not_cancelled | mxm-custody-evaluation-and-research.yml | KILLED | test_valid_upload_success_only_and_failed_diagnostic_named | a75116803 |
| P | P5a_first_affected_le_dev_until | r0_feasibility_aggregates.py | KILLED | test_first_affected_open_ms_half_open_dev_window | a75116803 |
| P | P7_evaluate_no_oos_manifest_check | r0_feasibility_aggregates.py | KILLED | test_evaluate_requires_zero_oos_supplemental_manifest | a75116803 |
| P | P8_check_plan_ignores_window | r0_feasibility_aggregates.py | KILLED | test_check_plan_fixed_including_window | a75116803 |
| P | P14_negative_control_declared | r0_feasibility_aggregates.py | KILLED | test_pin_negative_control_computed_not_declared | a75116803 |
| m-6 | m6_float_timestamp_accepted | r0_feasibility_aggregates.py | KILLED | test_float_timestamps_rejected | a75116803 |
| m-7 | m7a_evaluate_status_after_overwrite | mxm-custody-evaluation-and-research.yml | KILLED | test_failed_diagnostic_keeps_full_code_and_real_evaluate_status | a75116803 |
| m-7 | m7b_diagnostic_code_truncated | mxm-custody-evaluation-and-research.yml | KILLED | test_failed_diagnostic_keeps_full_code_and_real_evaluate_status | a75116803 |
| m-7 | m7c_evaluate_check_true | mxm-custody-evaluation-and-research.yml | KILLED | test_failed_diagnostic_keeps_full_code_and_real_evaluate_status | a75116803 |
| MV | MV2_key_scan_no_commission | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV3_key_scan_no_margin | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV4_key_scan_no_leverage | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV5_key_scan_no_acct | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV6_value_scan_no_swap | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV7_value_scan_no_acct | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | 23ded7db7 |
| MV | MV8_no_normalization | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV9_walker_no_sealed_key | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV10_walker_no_sealed_value | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| MV | MV12_check_tree_no_sealed_code | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| P | P10_validator_no_basis_ge_floor | r0_feasibility_aggregates.py | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | a75116803 |
| M1 | M1_bucket_ceil | NativeTickBarAggregator.cs | KILLED | selftest:h8_anchor, selftest:addbar_equals_ticks_3600000 | a75116803 |
| M2 | M2_keep_one_sided | NativeTickBarAggregator.cs | KILLED | selftest:one_sided_and_zero, test_selftest | a75116803 |
| M3 | M3a_oos_tick_gt | R0Engine.cs | KILLED | selftest:oos_tick_guard, test_selftest | a75116803 |
| M3 | M3b_oos_bar_gt | R0Engine.cs | KILLED | selftest:oos_bar_guard, test_selftest | a75116803 |
| M4 | M4a_oos_tick_counter_only | R0Engine.cs | KILLED | selftest:oos_tick_guard, test_selftest | a75116803 |
| M4 | M4b_oos_bar_counter_only | R0Engine.cs | KILLED | selftest:oos_bar_guard, test_selftest | a75116803 |
| M5 | M5_overlapping_returns | R0Engine.cs | KILLED | selftest:returns_non_overlapping_mid, selftest:exec_returns_bid_ask_sides | a75116803 |
| M6 | M6_mid_eq_bid_close | NativeTickBarAggregator.cs | KILLED | selftest:returns_non_overlapping_mid, selftest:mid_close_is_bid_ask_mean | a75116803 |
| M7 | M7_exec_short_ask_entry | R0Engine.cs | KILLED | selftest:exec_returns_bid_ask_sides, test_selftest | a75116803 |
| M8 | M8_quantile_type1 | R0Stats.cs | KILLED | selftest:hf7_quantile, test_selftest | a75116803 |
| M9 | M9_kurtosis_non_excess | R0Stats.cs | KILLED | selftest:moments_excess_kurtosis_g2, test_selftest | a75116803 |
| M10 | M10_rollover_21_23 | R0Engine.cs | KILLED | selftest:sessions_rollover_21_24, test_selftest | a75116803 |
| M11 | M11a_wcl_slip_no_2e5_mid | R0Economics.cs | KILLED | selftest:wcl_slippage_min_adverse_2e5_mid, test_selftest | a75116803 |
| M11 | M11b_cost_slip_core_no_2e5_mid | R0Analysis.cs | KILLED | selftest:cost_slip_core_min_adverse_2e5_mid, test_selftest | a75116803 |
| M12 | M12_commission_no_floor | NativeBrokerContractCosts.cs | KILLED | selftest:commission_per_side_floor, test_selftest | a75116803 |
| M14 | M14_wcl_kind_held_no_entry_cost | R0Economics.cs | KILLED | selftest:wcl_includes_entry_cost_pending, test_selftest | a75116803 |
| M15 | M15a_no_class_floor | R0Analysis.cs | KILLED | selftest:gap_class_floor_published_fx_2pct, test_selftest | a75116803 |
| M15 | M15b_wcl_gap_dropped | R0Economics.cs | KILLED | selftest:deviation2_raw_p99_diff_zero, test_selftest | a75116803 |
| M18 | M18a_rho_cell_n_lt_200_published | R0Runner.cs | KILLED | selftest:correlation_min_pair_200, selftest:rho_cell_suppressed_below_200 | a75116803 |
| M18 | M18b_pair_rho_n_lt_200 | R0Stats.cs | KILLED | selftest:correlation_min_pair_200, test_selftest | a75116803 |
| M20 | M20b_cs_parity_reason_removed | R0Runner.cs | KILLED | selftest:parity_gate_marks_unusable, test_selftest | a75116803 |

R1d (check-tree ddBlocaj coherence) is retired: under DIRECTOR M-10 the dd fields are sealed and check-tree refuses their presence (MV12, MI-series).

Method notes: for .py/.yml mutants the non-dotnet test classes (Acceptance, CloudTierSourcePin, WorkflowR1, Suppression, PublicProjection, PlanPinsAndManifest, ValidatorNegatives) ran first without a box lock; a kill there is final, otherwise the full suite ran under the serialized box lock. C# mutants: build, self-test, full Python suite, then a clean rebuild, all under the lock. MV7 (value scan without the acct token) SURVIVED at a75116803 (no value-only acct witness); the witness "ACCT_HEDGED" was added in 23ded7db7 and MV7 re-ran KILLED there (both rows are in the .jsonl history /tmp log; the matrix keeps the last result).
