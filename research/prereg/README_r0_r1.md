# research/prereg — preînregistrări R0, R0-v2 și R1 (TRUTH MODE)

Acest README acoperă doar fișierele R0/R0-v2/R1. Preînregistrările Val 1 (`quant-val1-*`, `val1_ab_prereg_manifest.json`) sunt tratate separat în #1299; fișierele sunt disjuncte.

## Fișiere

| Fișier | Rol | sha256 | Timestamp original (mtime, EET) |
|---|---|---|---|
| `research/prereg/quant-r0-feasibility-prereg.md` | R0 v1 — preînregistrare fezabilitate | `d73f976fb7f69f956c8ebbc5edf5cd2c813f6874372bec9ec4cd0686b9bcd3a2` | 2026-12-31 15:09:11 EET |
| `research/prereg/quant-r0-feasibility-prereg-amendment-A1.md` | R0 v1 — amendament A1 | `3bd4aba1c6d914b5d4b6bb3403e4a9fdfc5155a070763cfac1771612a757e165` | 2026-12-31 15:11:31 EET |
| `research/prereg/quant-r0-feasibility-prereg-amendment-A2.md` | R0 v1 — amendament A2 (scris după o primă trecere de calcul, declarat în fișier) | `cc4e2fbb971930c07f308853867a062d3f35fb2d36859548a299d7bb9dfc4feb` | 2026-12-31 15:20:17 EET |
| `research/prereg/quant-r0v2-prereg.md` | R0-v2 — preînregistrare | `5dfe081d1b0b92a282d0c0d5c79566b13fa63687140d66ae8072484959b4cd58` | 2026-12-31 15:31:43 EET |
| `research/prereg/quant-r0v2-prereg-amendment-A1.md` | R0-v2 — amendament A1 | `673099fc214384ac846c80d649d8031e62a096f3d634a7893b797f2ecb6d9063` | 2026-12-31 15:52:27 EET |
| `research/prereg/quant-r0v2-prereg-amendment-A2.md` | R0-v2 — amendament A2 | `ca55d09e9cdb0f9cebaf53cf7a94f6a8c97cd8898e6b1c0a70ad93781aae1744` | 2026-12-31 16:28:12 EET |
| `research/prereg/quant-r1-signal-discovery-prereg.md` | R1 — preînregistrare de bază, descoperire de semnal (calea verificată de jobul de custodie R1) | `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b` | 2026-12-31 21:43:07 EET |
| `research/prereg/r1_signal_discovery_config.json` | R1 — configurație de bază, derivată 1:1 din preînregistrarea R1 (698d099c…), 54 de configurații, m = 54 | `21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2` | 2026-12-31 22:22:10 EET |
| `research/prereg/quant-r1-signal-discovery-prereg.A1.md` | R1 — amendament A1: mean-reversion H9 (F6), 9 configurații, m = 63, fereastră disjunctă, Kelly K4; înghețat 22:23 EET | `f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4` | 2026-12-31 22:23:18 EET |
| `research/prereg/r1_signal_discovery_config.A1.json` | R1 — delta de configurație A1 (H9, 9 configurații, m = 63); referă config-ul de bază 21a34f3f… și prereg-ul de bază 698d099c… | `9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061` | 2026-12-31 22:22:35 EET |

Toate sunt copiate **byte-identic** de pe disc; sha256 verificat înainte și după copiere. Manifest: `research/prereg/r0_r1_prereg_manifest.json`.

## TRUTH MODE

commit date is later than creation; proof of anteriority is the sha256 reported to MXM DIRECTOR at creation time (agent messages), not the git date.

Data commit-ului este ulterioară scrierii fiecărui document. Dovada că preînregistrarea a existat înainte de calcule este sha256 raportat către MXM DIRECTOR la momentul creării (în mesajele agentului), nu data git.

## Configurația R1 de bază

`r1_signal_discovery_config.json` (schema `mxm.r1.signal-discovery-config.v1`) este configurația de bază generată din preînregistrarea R1 și comisă byte-identic. Referă preînregistrarea prin `prereg.sha256 = 698d099c…`. Configurațiile sunt descrise pe ipoteze (H1…H8), cu numărul `n` al fiecăreia; suma este `n_configurations = 54`, iar `bh.m = 54`. Id-urile fixe `H1.01`…`H8.03` din §10 al preînregistrării nu sunt enumerate explicit în acest fișier. H8 are `status = PENDING_BROKER_COLLECTION` și `p_if_missing = 1`.

| Câmp | Valoare | Secțiune prereg R1 |
|---|---|---|
| `window` | Dev [2024-10-01, 2025-10-01), S5 doar warm-up de la 2024-08-27, 0 rânduri OOS | §2, §3 |
| `bars` | H1 mid, σ podea 1e-5 | §3 |
| `grid_utc_hours` | H4 {0,4,8,12,16,20}; H8 {0,8,16}; D1 {21} | §3 |
| `target` | y normalizat, y_net | §3 |
| `cross_section_min_symbols` | 8 | §3 |
| `walk_forward` | antrenare inițială 2024-10-01→2024-11-30; teste lunare 2024-12…2025-09; purge; embargo 24 h / 48 h la D1 | §5 |
| `bootstrap` | blocuri mobile H4: 30, H8: 15, D1: 5; B = 5000; seed 20261231; IC 95%; p unilateral | §6.1 |
| `bh` | q = 0,10, m = 54 | §4, §7 |
| `kelly_variants`, `production_candidate` | K0–K4, candidat K4 | §8 |
| `m_star_gate` | IC realizat punctual ≥ 0,10 | §9 |
| `configurations` | H1 18, H2 3, H3 9, H4 6, H5 6, H6 6, H7 3, H8 3 | §4 |

## Amendamentul A1

`quant-r1-signal-discovery-prereg.A1.md` adaugă familia H9 (F6, mean-reversion), 9 configurații cu semn fixat dinainte (`s_H9 = −s_oglindă`), în același BH, m = 63. Ipoteza provine din PROXY feb–sep 2025 (contaminare declarată); verdictul confirmator pentru H9 se dă doar pe fereastra disjunctă [2024-10-01, 2025-02-01). `r1_signal_discovery_config.A1.json` este delta față de config-ul de bază și îl referă prin `base.sha256 = 21a34f3f…` și `base.prereg_sha256 = 698d099c…`.

## Test

`python -m unittest research.test_prereg_manifest -v` verifică sha-urile din manifest față de fișiere, cele 54 de configurații ale bazei și sha-ul preînregistrării R1 din config, sha-urile A1, faptul că delta A1 referă config-ul și prereg-ul de bază, cele 9 configurații H9 și m = 63.
