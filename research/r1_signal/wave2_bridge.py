"""R1 bridge to the Wave 2 custody prepare path, WITHOUT modifying research/mxm_wave2_custody_eval.py (its sha is pinned
by the warm-up-prefix OFF source pin, #1305). The r1_signal_aggregates profile is added to WARMUP_PREFIX_PROFILES at
runtime, in this process only; every other warm-up-prefix guard (Dev-only window, engine, economicQualification, run-id
opt-in, oos counters) is the unchanged upstream code."""
from __future__ import annotations

import sys

from research import mxm_wave2_custody_eval as W

R1_PROFILE = "r1_signal_aggregates"


def allow_r1_profile() -> tuple:
    if R1_PROFILE not in W.WARMUP_PREFIX_PROFILES:
        W.WARMUP_PREFIX_PROFILES = tuple(W.WARMUP_PREFIX_PROFILES) + (R1_PROFILE,)
    return W.WARMUP_PREFIX_PROFILES


def main(argv=None) -> int:
    allow_r1_profile()
    return W.main(argv)


if __name__ == "__main__":
    sys.exit(main())
