# Preventive product compatibility — 2026-12-04
Observation-only product unchanged. This inventory is not runtime certification.

| Component | Official boundary | Evidence or open requirement |
|---|---|---|
| Framework and .algo | https://help.ctrader.com/ctrader-cli/setup/ | net10 SDK product build on this revision; working net6 preserved. Prior net8 cTrader.Automate 1.0.21 CT0004 retained at run 47339786059, never a general platform verdict. Existing net10 SDK/OCI .algo routes remain valid component evidence; actual Cloud runtime is unverified |
| Cloud runtime | https://help.ctrader.com/ctrader-algo/documentation/cbots/cloud-requirements/ | Linux; all required dependencies compiled into package; no Windows-only APIs or external operational service |
| Market history | https://help.ctrader.com/ctrader-algo/references/MarketData/MarketData/ | availability, complete causal prefix and calendar coverage required; never infer broker equity from incomplete marks |
| Positions and pending | https://help.ctrader.com/ctrader-algo/references/Trading/ | observation-only; full broker chronology, order/deal identity, remaining volumes and account ownership still require exact native evidence |
| Cold ledger | NativeColdLedgerProof | synthetic native modeled ledger prefix reconstruction without Restore; not evidence that an actual broker returns all required events or original historical signals |
| Adaptive estimator | tests/Mxm.Checks/NativeCompleteStateLossChecks.cs | existing component proof only; model reconstruction does not certify full portfolio recovery |
| Equity peak | NativeFundedLedger | sampled witnessed peak only; missing marks stay unknown; no lifetime drawdown certification from synthetic test |
| Persistent storage | Cloud requirements above | no checkpoint as final dependency; research archives only |
| Android | Cloud requirements above | final single .algo manual start only after qualification; no activation in this workflow |

## Continuity
PR 784 merged 36a2a3f7bc7228ac82a60330d456980172801168; PR 786 merged 662b3b3f7e717ff13dd43b84154620e0919f1790 (9 successful PR workflows).
Regional adaptive and block results: run 47338414914, evidence 0c171852c0be694f61a684b46ba4173aa62227cb.
CLI normalized receipt V3 checks passed, synthetic Windows V2 failed overall because WinGet unavailable; evidence ddb7022c1be6eb121bccda493fd06217c5e3d355. PR785 remains separate. No LIVE credentials exposed to any algorithm.
Equity inventory reads original comparison files only, counts per book, no new recovered values. Do not recollect the original recovered 24 points. Actual source recovery requires clock/position/quote/FX provenance, not aggregate counts.
