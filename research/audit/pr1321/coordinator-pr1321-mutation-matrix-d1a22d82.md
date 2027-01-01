# PR #1321 mutation matrix (head d1a22d82)

Killed: **16/16**, survivors 0. Each mutant applied alone to the worktree and reverted (git diff clean after each); quick stage = targeted test classes, then the full suite (research.test_r0_feasibility_aggregates + research.test_r0_e2e_synthetic_acceptance, .NET builds serialized). Code is identical at 3ddf36f1 and d1a22d82 (d1a22d82 adds only audit files).

| # | area | mutant | change | status | killing test(s) | head |
|---|---|---|---|---|---|---|
| 1 | FIX | F1_class_override_no_op | _r0_class returns the row unchanged | KILLED | test_only_unknown_labels_of_mapped_symbols_are_replaced | 3ddf36f1 |
| 2 | FIX | F3_override_non_unknown_labels | override also replaces non-unknown labels | KILLED | test_only_unknown_labels_of_mapped_symbols_are_replaced | 3ddf36f1 |
| 3 | FIX | F4_guard_loosened_unknown_allowed | termsPendingNeverUnknown ignores assetClass | KILLED | test_suffix_names_only_no_values | 3ddf36f1 |
| 4 | FIX | F6_map_missing_crypto | SOLUSD dropped from the R0 map | KILLED | test_only_unknown_labels_of_mapped_symbols_are_replaced | 3ddf36f1 |
| 5 | DIAG | D1_names_dropped | diagnostic suffix always empty | KILLED | test_suffix_names_only_no_values | 3ddf36f1 |
| 6 | DIAG | D2_value_leaked | a document value is appended to each name | KILLED | test_suffix_names_only_no_values | 3ddf36f1 |
| 7 | FIX | F2_build_terms_skips_r0_class | build_terms does not apply _r0_class | KILLED | test_all_14_acceptance_checks_true_and_check_tree_valid | 3ddf36f1 |
| 8 | FIX | F5_wrong_label_AUS200_fx | AUS200 labelled fx (Core-inconsistent) | KILLED | test_r0_universe_classes_match_core_gap_floor | 3ddf36f1 |
| 9 | DIAG | D5_true_checks_listed | true checks listed as false | KILLED | test_suffix_names_only_no_values | d1a22d82 |
| 10 | GATE | G1_e2e_not_in_ci | verify.yml no longer runs the E2E synthetic gate | KILLED | test_e2e_synthetic_acceptance_is_a_ci_gate | d1a22d82 |
| 11 | REG | MV11_acceptance_zeroSealed_constant | zeroSealedFields constant True | KILLED | test_section7_all_pass_and_each_criterion_breaks | d1a22d82 |
| 12 | REG | P14_negative_control_declared | negativeControl declared PASSED without running | KILLED | test_pin_negative_control_computed_not_declared | d1a22d82 |
| 13 | DIAG | D4_check_tree_no_suffix | check-tree emits the bare code | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | d1a22d82 |
| 14 | REG | R1a_check_tree_accepts_not_usable | check-tree accepts usableForR0 false | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | d1a22d82 |
| 15 | REG | R1b_check_tree_accepts_acceptance_fail | check-tree accepts acceptance.pass false | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | d1a22d82 |
| 16 | REG | MV12_check_tree_no_sealed_code | check-tree drops MXM_R0_TREE_SEALED_FIELD | KILLED | test_aggregate_plus_bar_divergence_validates_and_is_shuffle_free | d1a22d82 |
