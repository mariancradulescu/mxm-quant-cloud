# Schema configurației R1: `mxm.r1.signal-discovery-config.v1`

Notă pentru jobul de custodie R1 (COORDINATOR, `feat/r1-custody-signal-aggregates`). Decizie DIRECTOR: configurația comisă rămâne neschimbată, ca sursă unică; jobul se adaptează la această schemă.

Fișiere sursă (byte-identice, nu se modifică):

| Fișier | sha256 |
|---|---|
| `research/prereg/r1_signal_discovery_config.json` | `21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2` |
| `research/prereg/r1_signal_discovery_config.A1.json` | `9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061` |
| `research/prereg/quant-r1-signal-discovery-prereg.md` | `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b` |
| `research/prereg/quant-r1-signal-discovery-prereg.A1.md` | `f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4` |
| `research/prereg/r1_signal_discovery_config.A2.json` | `8b74ee13cac0a2919f68bd00738767cfb689ce5d709d52a19fdd1d43ae71f67d` |
| `research/prereg/quant-r1-signal-discovery-prereg.A2.md` | `66d9fcc87e1b8a4aebc78674149b521a0ae7101d8ea6da6875517ac3496da055` |
| `research/prereg/r1_signal_discovery_config.A3.json` | `e3b026cc4e0ee643b792c7b892b2ace792ec73398e7cea8c342eb6853b820128` |
| `research/prereg/quant-r1-signal-discovery-prereg.A3.md` | `0f0c3496ac691b54203dd4236abf4647f76e4c268d4da0fefbc8f0b5799f0f1f` |

## 1. Configurația de bază

`schema` = `"mxm.r1.signal-discovery-config.v1"`. Cheile de nivel superior, exact:

`schema`, `role`, `prereg`, `target_repo_path`, `window`, `bars`, `grid_utc_hours`, `horizons_hours`, `target`, `cross_section_min_symbols`, `walk_forward`, `bootstrap`, `bh`, `kelly_variants`, `production_candidate`, `m_star_gate`, `configurations`, `n_configurations`.

**Calea sha-ului preînregistrării:** `prereg.sha256`. Trebuie să fie egal cu sha256 al `research/prereg/quant-r1-signal-discovery-prereg.md` = `698d099c…2e2b`. `prereg.path` este calea locală de origine (`resume-2026-12-24/team/quant-r1-signal-discovery-prereg.md`), nu calea din repo; verificarea se face pe calea din repo.

| Cheie | Conținut |
|---|---|
| `window` | `dev_start_utc` 2024-10-01T00:00:00Z, `dev_end_exclusive_utc` 2025-10-01T00:00:00Z, `warmup_only` {S5, de la 2024-08-27T00:00:00Z}, `oos_rows_allowed` 0 |
| `bars` | H1, mid = (bid+ask)/2, `sigma_floor` 1e-5 |
| `grid_utc_hours` | H4 [0,4,8,12,16,20]; H8 [0,8,16]; D1 [21] |
| `horizons_hours` | H4 4, H8 8, D1 24 |
| `target` | `y`, `y_net`, semn „+ = long” |
| `cross_section_min_symbols` | 8 |
| `walk_forward` | `initial_train` [2024-10-01, 2024-11-30], `test_blocks` luni calendaristice 2024-12…2025-09, `purge`, `embargo_hours` H4 24, H8 24, D1 48 |
| `bootstrap` | moving_block, `block_timestamps` H4 30, H8 15, D1 5, `B` 5000, `seed` 20261231, `ci` 0,95, p unilateral |
| `bh` | `q` 0,1, `m` 54, o singură familie |
| `kelly_variants`, `production_candidate` | K0–K4, candidat K4 |
| `m_star_gate` | declanșator IC realizat punctual ≥ 0,10 |
| `n_configurations` | 54 |

**Structura grupată pe ipoteze:** `configurations` este un obiect cu cheile `H1`…`H8`. Fiecare ipoteză are `signal`, listele de parametri și `n`. Id-urile `H1.01`…`H8.03` nu sunt scrise în fișier; se obțin prin expandarea de mai jos.

| Ipoteză | Familie | Parametri (în ordinea listelor din fișier) | Ordinea produsului | n |
|---|---|---|---|---|
| H1 | F1 | `L` [24,72,120], `MED` ["U","C"], `H` ["H4","H8","D1"] | L exterior, apoi MED, apoi H | 18 |
| H2 | F1 | `H` | H | 3 |
| H3 | F2 | `L` [48,120,240], `H` | L, apoi H | 9 |
| H4 | F2 | `W` [24,72], `H` | W, apoi H | 6 |
| H5 | F3 | `L` [4,24], `H` | L, apoi H | 6 |
| H6 | F4 | `kappa` [0,-1], `H` | kappa, apoi H | 6 |
| H7 | F4 | `H` (L = 48 fix, din `signal`) | H | 3 |
| H8 | F5 | `H`; `status` PENDING_BROKER_COLLECTION; `p_if_missing` 1 | H | 3 |

`MED` = "U" înseamnă MED_U, "C" înseamnă MED_c (prereg §4).

## 2. Expandarea deterministă

```
verify sha256(research/prereg/quant-r1-signal-discovery-prereg.md) == 698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b
verify sha256(research/prereg/r1_signal_discovery_config.json)     == <pin job>
base = json(r1_signal_discovery_config.json)
verify base.schema == "mxm.r1.signal-discovery-config.v1"
verify base.prereg.sha256 == sha256(research/prereg/quant-r1-signal-discovery-prereg.md)
verify keys(base.configurations) == [H1..H8]  (ordinea ipotezelor H1, H2, ..., H8)

ORDER = {
  H1: produs(L, MED, H)  în ordinea listelor din fișier,
  H2: H,
  H3: produs(L, H),
  H4: produs(W, H),
  H5: produs(L, H),
  H6: produs(kappa, H),
  H7: H,
  H8: H,
}
configs = []
for hyp in [H1, H2, H3, H4, H5, H6, H7, H8]:
    k = 0
    for params in ORDER[hyp]:
        k += 1
        configs.append({ configId: hyp + "." + două cifre(k),   # H1.01 ... H8.03
                         hypothesis: hyp, family: FAMILY[hyp],
                         params: params, descriptiveId: DESCRIPTIVE(hyp, params) })
    verify k == base.configurations[hyp].n
verify len(configs) == 54 == base.n_configurations == base.bh.m
verify configId distincte și în ordine strict crescătoare pe (ipoteză, k)

# A1
verify sha256(r1_signal_discovery_config.A1.json) == <pin A1>
a1 = json(r1_signal_discovery_config.A1.json)
verify a1.base.sha256 == sha256(r1_signal_discovery_config.json)
verify a1.base.prereg_sha256 == base.prereg.sha256
for item in a1.delta.add_configurations.H9.items:        # ordinea din fișier
    verify item.mirror_of ∈ { descriptiveId ale configs }
    configs.append({ configId: item.id,                  # H9.XS24.H4 ... H9.DON24.D1
                     hypothesis: H9, family: F6,
                     mirror_of: item.mirror_of, sign: -1 })
verify |H9| == 9 == a1.delta.add_configurations.H9.n
verify len(configs) == 63 == a1.delta.bh.m
```

Ordinea produsului este ordinea listelor din fișier, nu o sortare. Numerotarea repornește de la 01 pentru fiecare ipoteză.

**Id descriptiv** (folosit de `r1_explore.py` și de `mirror_of` din A1): H1 `H1.L{L}.{MED}.{H}`, H2 `H2.{H}`, H3 `H3.L{L}.{H}`, H4 `H4.W{W}.{H}`, H5 `H5.L{L}.{H}`, H6 `H6.k{kappa}.{H}`, H7 `H7.{H}`, H8 `H8.{H}`.

## 3. Lista expandată: baza (54)

| configId | Familie | Ipoteză | Câmpuri | Id descriptiv | Notă |
|---|---|---|---|---|---|
| H1.01 | F1 | H1 | L=24, MED=U, H=H4 | H1.L24.U.H4 |  |
| H1.02 | F1 | H1 | L=24, MED=U, H=H8 | H1.L24.U.H8 |  |
| H1.03 | F1 | H1 | L=24, MED=U, H=D1 | H1.L24.U.D1 | reproducerea IC_dem 0,040 |
| H1.04 | F1 | H1 | L=24, MED=C, H=H4 | H1.L24.C.H4 |  |
| H1.05 | F1 | H1 | L=24, MED=C, H=H8 | H1.L24.C.H8 |  |
| H1.06 | F1 | H1 | L=24, MED=C, H=D1 | H1.L24.C.D1 |  |
| H1.07 | F1 | H1 | L=72, MED=U, H=H4 | H1.L72.U.H4 |  |
| H1.08 | F1 | H1 | L=72, MED=U, H=H8 | H1.L72.U.H8 |  |
| H1.09 | F1 | H1 | L=72, MED=U, H=D1 | H1.L72.U.D1 |  |
| H1.10 | F1 | H1 | L=72, MED=C, H=H4 | H1.L72.C.H4 |  |
| H1.11 | F1 | H1 | L=72, MED=C, H=H8 | H1.L72.C.H8 |  |
| H1.12 | F1 | H1 | L=72, MED=C, H=D1 | H1.L72.C.D1 |  |
| H1.13 | F1 | H1 | L=120, MED=U, H=H4 | H1.L120.U.H4 |  |
| H1.14 | F1 | H1 | L=120, MED=U, H=H8 | H1.L120.U.H8 |  |
| H1.15 | F1 | H1 | L=120, MED=U, H=D1 | H1.L120.U.D1 |  |
| H1.16 | F1 | H1 | L=120, MED=C, H=H4 | H1.L120.C.H4 |  |
| H1.17 | F1 | H1 | L=120, MED=C, H=H8 | H1.L120.C.H8 |  |
| H1.18 | F1 | H1 | L=120, MED=C, H=D1 | H1.L120.C.D1 |  |
| H2.01 | F1 | H2 | H=H4 | H2.H4 |  |
| H2.02 | F1 | H2 | H=H8 | H2.H8 |  |
| H2.03 | F1 | H2 | H=D1 | H2.D1 |  |
| H3.01 | F2 | H3 | L=48, H=H4 | H3.L48.H4 | oglinda lui H9.TS48.H4 |
| H3.02 | F2 | H3 | L=48, H=H8 | H3.L48.H8 | oglinda lui H9.TS48.H8 |
| H3.03 | F2 | H3 | L=48, H=D1 | H3.L48.D1 | oglinda lui H9.TS48.D1 |
| H3.04 | F2 | H3 | L=120, H=H4 | H3.L120.H4 |  |
| H3.05 | F2 | H3 | L=120, H=H8 | H3.L120.H8 |  |
| H3.06 | F2 | H3 | L=120, H=D1 | H3.L120.D1 |  |
| H3.07 | F2 | H3 | L=240, H=H4 | H3.L240.H4 |  |
| H3.08 | F2 | H3 | L=240, H=H8 | H3.L240.H8 |  |
| H3.09 | F2 | H3 | L=240, H=D1 | H3.L240.D1 |  |
| H4.01 | F2 | H4 | W=24, H=H4 | H4.W24.H4 | oglinda lui H9.DON24.H4 |
| H4.02 | F2 | H4 | W=24, H=H8 | H4.W24.H8 | oglinda lui H9.DON24.H8 |
| H4.03 | F2 | H4 | W=24, H=D1 | H4.W24.D1 | oglinda lui H9.DON24.D1 |
| H4.04 | F2 | H4 | W=72, H=H4 | H4.W72.H4 |  |
| H4.05 | F2 | H4 | W=72, H=H8 | H4.W72.H8 |  |
| H4.06 | F2 | H4 | W=72, H=D1 | H4.W72.D1 |  |
| H5.01 | F3 | H5 | L=4, H=H4 | H5.L4.H4 |  |
| H5.02 | F3 | H5 | L=4, H=H8 | H5.L4.H8 |  |
| H5.03 | F3 | H5 | L=4, H=D1 | H5.L4.D1 |  |
| H5.04 | F3 | H5 | L=24, H=H4 | H5.L24.H4 |  |
| H5.05 | F3 | H5 | L=24, H=H8 | H5.L24.H8 |  |
| H5.06 | F3 | H5 | L=24, H=D1 | H5.L24.D1 |  |
| H6.01 | F4 | H6 | kappa=0, H=H4 | H6.k0.H4 |  |
| H6.02 | F4 | H6 | kappa=0, H=H8 | H6.k0.H8 |  |
| H6.03 | F4 | H6 | kappa=0, H=D1 | H6.k0.D1 |  |
| H6.04 | F4 | H6 | kappa=-1, H=H4 | H6.k-1.H4 |  |
| H6.05 | F4 | H6 | kappa=-1, H=H8 | H6.k-1.H8 |  |
| H6.06 | F4 | H6 | kappa=-1, H=D1 | H6.k-1.D1 |  |
| H7.01 | F4 | H7 | L=48, H=H4 | H7.H4 |  |
| H7.02 | F4 | H7 | L=48, H=H8 | H7.H8 |  |
| H7.03 | F4 | H7 | L=48, H=D1 | H7.D1 |  |
| H8.01 | F5 | H8 | H=H4 | H8.H4 | PENDING_BROKER_COLLECTION, p=1 |
| H8.02 | F5 | H8 | H=H8 | H8.H8 | PENDING_BROKER_COLLECTION, p=1 |
| H8.03 | F5 | H8 | H=D1 | H8.D1 | PENDING_BROKER_COLLECTION, p=1 |

## 4. Amendamentul A1: H9 (9)

`r1_signal_discovery_config.A1.json` are `schema` = `"mxm.r1.signal-discovery-config.v1"`, `role` = delta A1. Referințele la bază: `base.path` = `research/prereg/r1_signal_discovery_config.json`, `base.sha256` = `21a34f3f…`, `base.prereg_sha256` = `698d099c…`. H9 este în `delta.add_configurations.H9`, cu `items` explicite (`id`, `mirror_of`), `n` = 9. `delta.bh.m` = 63, `q` = 0,1, un singur BH. Semnalul H9 = −(semnalul configurației `mirror_of`). Ferestrele disjunctă/suprapusă, n minim și regula de putere sunt în `delta.windows`, `delta.min_n_disjoint`, `delta.power_rule` (vezi amendamentul A1).

Id-urile H9 sunt cele scrise explicit în A1; nu se renumerotează ca H9.01…H9.09.

| configId | Familie | Ipoteză | Câmpuri | mirror_of (descriptiv) | mirror_of (configId) |
|---|---|---|---|---|---|
| H9.XS24.H4 | F6 | H9 | XS24, H=H4 | H1.L24.U.H4 | H1.01 |
| H9.XS24.H8 | F6 | H9 | XS24, H=H8 | H1.L24.U.H8 | H1.02 |
| H9.XS24.D1 | F6 | H9 | XS24, H=D1 | H1.L24.U.D1 | H1.03 |
| H9.TS48.H4 | F6 | H9 | TS48, H=H4 | H3.L48.H4 | H3.01 |
| H9.TS48.H8 | F6 | H9 | TS48, H=H8 | H3.L48.H8 | H3.02 |
| H9.TS48.D1 | F6 | H9 | TS48, H=D1 | H3.L48.D1 | H3.03 |
| H9.DON24.H4 | F6 | H9 | DON24, H=H4 | H4.W24.H4 | H4.01 |
| H9.DON24.H8 | F6 | H9 | DON24, H=H8 | H4.W24.H8 | H4.02 |
| H9.DON24.D1 | F6 | H9 | DON24, H=D1 | H4.W24.D1 | H4.03 |

Subtotal bază + A1: **54 + 9 = 63**.

## 5. Amendamentul A2: H10–H16 (43)

`r1_signal_discovery_config.A2.json` are `schema` = `"mxm.r1.signal-discovery-config.v1"`, `role` = delta A2 față de bază + A1. Referințe: `base.repo_path` = `research/prereg/r1_signal_discovery_config.json`, `base.sha256` = `21a34f3f…`, `base.prereg_sha256` = `698d099c…`; `previous_amendment.id` = A1, `previous_amendment.sha256` = `9d0434dc…`, `previous_amendment.doc_sha256` = `f97e9f61…`.

Regula declarată în fișier (`delta.expansion_rule`): `id = '{FAM}.{VARIANT}.{H}'`; id-urile sunt listate explicit, în ordine canonică (familie crescător, apoi ordinea din listă); expandarea este identitatea pe această listă. Deci pentru A2 nu există renumerotare: `configId` = id-ul scris.

```
verify sha256(r1_signal_discovery_config.A2.json) == <pin A2>
a2 = json(r1_signal_discovery_config.A2.json)
verify a2.schema == "mxm.r1.signal-discovery-config.v1"
verify a2.base.sha256 == sha256(r1_signal_discovery_config.json)
verify a2.base.prereg_sha256 == base.prereg.sha256
verify a2.previous_amendment.sha256 == sha256(r1_signal_discovery_config.A1.json)
verify a2.previous_amendment.doc_sha256 == sha256(quant-r1-signal-discovery-prereg.A1.md)
for hyp in [H10, H11, H12, H13, H14, H15, H16]:          # ordinea cheilor din fișier
    for cid in a2.delta.add_configurations[hyp].ids:      # ordinea din listă
        verify cid starts with hyp + "."
        configs.append({ configId: cid, hypothesis: hyp,
                         family: a2.delta.add_configurations[hyp].family,
                         contaminated: a2.delta.add_configurations[hyp].contaminated,
                         window: a2.delta.add_configurations[hyp].window,
                         status: a2.delta.add_configurations[hyp].status (dacă există) })
verify |A2| == 43
verify len(configs) == 106 == a2.delta.bh.m
verify configId distincte pe toate cele 106
```

| # | configId | Familie | Ipoteză | Câmpuri | Fereastră | Notă |
|---|---|---|---|---|---|---|
| 64 | H10.EWMA.H4 | F7_VolForecast | H10 | variant=EWMA, H=H4 | FULL_WF |  |
| 65 | H10.EWMA.H8 | F7_VolForecast | H10 | variant=EWMA, H=H8 | FULL_WF |  |
| 66 | H10.EWMA.D1 | F7_VolForecast | H10 | variant=EWMA, H=D1 | FULL_WF |  |
| 67 | H10.HAR.H4 | F7_VolForecast | H10 | variant=HAR, H=H4 | FULL_WF |  |
| 68 | H10.HAR.H8 | F7_VolForecast | H10 | variant=HAR, H=H8 | FULL_WF |  |
| 69 | H10.HAR.D1 | F7_VolForecast | H10 | variant=HAR, H=D1 | FULL_WF |  |
| 70 | H11.XS24HV.H4 | F4_Regime (gate) | H11 | variant=XS24HV, H=H4 | DISJOINT_CONFIRM + OVERLAP_descriptive | contaminată (PROXY); verdict doar pe fereastra disjunctă |
| 71 | H11.XS24HV.H8 | F4_Regime (gate) | H11 | variant=XS24HV, H=H8 | DISJOINT_CONFIRM + OVERLAP_descriptive | contaminată (PROXY); verdict doar pe fereastra disjunctă |
| 72 | H11.XS24HV.D1 | F4_Regime (gate) | H11 | variant=XS24HV, H=D1 | DISJOINT_CONFIRM + OVERLAP_descriptive | contaminată (PROXY); verdict doar pe fereastra disjunctă |
| 73 | H12.TS48ER.H4 | F4_Regime (direction) | H12 | variant=TS48ER, H=H4 | DISJOINT_CONFIRM + OVERLAP_descriptive | contaminată (PROXY); verdict doar pe fereastra disjunctă |
| 74 | H12.TS48ER.H8 | F4_Regime (direction) | H12 | variant=TS48ER, H=H8 | DISJOINT_CONFIRM + OVERLAP_descriptive | contaminată (PROXY); verdict doar pe fereastra disjunctă |
| 75 | H12.TS48ER.D1 | F4_Regime (direction) | H12 | variant=TS48ER, H=D1 | DISJOINT_CONFIRM + OVERLAP_descriptive | contaminată (PROXY); verdict doar pe fereastra disjunctă |
| 76 | H13.RAN.EU.H4 | F8_SessionCalendar | H13 | variant=RAN.EU, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 77 | H13.RAN.US.H4 | F8_SessionCalendar | H13 | variant=RAN.US, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 78 | H13.RAN.ASIA.H4 | F8_SessionCalendar | H13 | variant=RAN.ASIA, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 79 | H13.OPEN.LON.H4 | F8_SessionCalendar | H13 | variant=OPEN.LON, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 80 | H13.OPEN.NY.H4 | F8_SessionCalendar | H13 | variant=OPEN.NY, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 81 | H13.OPEN.ASIA.H4 | F8_SessionCalendar | H13 | variant=OPEN.ASIA, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 82 | H13.TOM.D1 | F8_SessionCalendar | H13 | variant=TOM, H=D1 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 83 | H13.DOW.FRI.D1 | F8_SessionCalendar | H13 | variant=DOW.FRI, H=D1 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 84 | H13.ROLL.H4 | F8_SessionCalendar | H13 | variant=ROLL, H=H4 | FULL_WF (no fitted params; test months 2024-12..2025-09) |  |
| 85 | H14.C1.H4 | F3b_LeadLag | H14 | variant=C1, H=H4 | FULL_WF |  |
| 86 | H14.C1.H8 | F3b_LeadLag | H14 | variant=C1, H=H8 | FULL_WF |  |
| 87 | H14.C2.H4 | F3b_LeadLag | H14 | variant=C2, H=H4 | FULL_WF |  |
| 88 | H14.C2.H8 | F3b_LeadLag | H14 | variant=C2, H=H8 | FULL_WF |  |
| 89 | H14.C3.H4 | F3b_LeadLag | H14 | variant=C3, H=H4 | FULL_WF |  |
| 90 | H14.C3.H8 | F3b_LeadLag | H14 | variant=C3, H=H8 | FULL_WF |  |
| 91 | H14.C4.H4 | F3b_LeadLag | H14 | variant=C4, H=H4 | FULL_WF |  |
| 92 | H14.C4.H8 | F3b_LeadLag | H14 | variant=C4, H=H8 | FULL_WF |  |
| 93 | H14.C5.H4 | F3b_LeadLag | H14 | variant=C5, H=H4 | FULL_WF |  |
| 94 | H14.C5.H8 | F3b_LeadLag | H14 | variant=C5, H=H8 | FULL_WF |  |
| 95 | H15.CDS.H8 | F5b_Carry | H15 | variant=CDS, H=H8 | FULL_WF | PENDING_BROKER_COLLECTION (D13 dated swaps), p = 1 |
| 96 | H15.CDS.D1 | F5b_Carry | H15 | variant=CDS, H=D1 | FULL_WF | PENDING_BROKER_COLLECTION (D13 dated swaps), p = 1 |
| 97 | H15.CARRYxTS.D1 | F5b_Carry | H15 | variant=CARRYxTS, H=D1 | FULL_WF | PENDING_BROKER_COLLECTION (D13 dated swaps), p = 1 |
| 98 | H16.XS24.H4 | F9_CostAware | H16 | variant=XS24, H=H4 | FULL_WF |  |
| 99 | H16.XS24.H8 | F9_CostAware | H16 | variant=XS24, H=H8 | FULL_WF |  |
| 100 | H16.XS24.D1 | F9_CostAware | H16 | variant=XS24, H=D1 | FULL_WF |  |
| 101 | H16.TS48.H4 | F9_CostAware | H16 | variant=TS48, H=H4 | FULL_WF |  |
| 102 | H16.TS48.H8 | F9_CostAware | H16 | variant=TS48, H=H8 | FULL_WF |  |
| 103 | H16.TS48.D1 | F9_CostAware | H16 | variant=TS48, H=D1 | FULL_WF |  |
| 104 | H16.DON24.H4 | F9_CostAware | H16 | variant=DON24, H=H4 | FULL_WF |  |
| 105 | H16.DON24.H8 | F9_CostAware | H16 | variant=DON24, H=H8 | FULL_WF |  |
| 106 | H16.DON24.D1 | F9_CostAware | H16 | variant=DON24, H=D1 | FULL_WF |  |

Total: **54 (bază) + 9 (A1) + 43 (A2) = 106**, un singur BH cu q = 0,10 (`a2.delta.bh.m` = 106).

## 6. Amendamentul A3: scoateri, valuri și setul final (104)

`r1_signal_discovery_config.A3.json` are `schema` = `"mxm.r1.signal-discovery-config.v1"`, `role` = delta A3 peste bază + A1 + A2, fără configurații noi. Referințe: `base.sha256` = `21a34f3f…`; `previous_amendments` = A1 (config `9d0434dc…`, doc `f97e9f61…`) și A2 (config `8b74ee13…`, doc `66d9fcc8…`).

- `delta.remove_configurations.ids` = [`H13.TOM.D1`, `H13.DOW.FRI.D1`]. Motiv declarat: putere a priori ~0, nu un rezultat.
- `delta.modify_configurations.H14.contaminated` = `true`; verdict H14 doar pe fereastra disjunctă.
- `delta.waves.id_wave`: valul fiecăruia dintre cele 104 id-uri. `delta.waves.counts` = W0 60, A2-1 16, A2-2 22, A2-3 6.
- `delta.bh`: q = 0,10, m = 104.

**Cheile din `id_wave` sunt id-uri descriptive**, nu id-urile numerotate `H1.01`…`H8.03`. Pentru H2, A3 folosește forma `H2.L24.{H}`, diferită de forma `H2.{H}` din `r1_explore.py`. Corespondența: `H2.H4` ↔ `H2.L24.H4`, `H2.H8` ↔ `H2.L24.H8`, `H2.D1` ↔ `H2.L24.D1`. Pentru toate celelalte id-uri de bază, cheia A3 este id-ul descriptiv din §2. H9–H16 folosesc direct id-ul explicit.

```
configs = expand(base) + A1.H9.items + A2.H10..H16.ids        # 54 + 9 + 43 = 106 (cheia de lucru = id descriptiv)
for c in configs:
    if c.hypothesis == H2: c.key = "H2.L24." + H          # aliasul folosit de A3
    else:                  c.key = c.descriptiveId or c.configId
final = [c for c in configs if c.key not in a3.delta.remove_configurations.ids]
verify len(final) == 104
verify set(c.key for c in final) == set(a3.delta.waves.id_wave)
for c in final: c.wave = a3.delta.waves.id_wave[c.key]
verify counts(wave) == {W0: 60, A2-1: 16, A2-2: 22, A2-3: 6} == a3.delta.waves.counts
verify a3.delta.bh.m == 104
```

| # | configId | Cheie în A3 `id_wave` (dacă diferă) | Val |
|---|---|---|---|
| 1 | H1.01 | H1.L24.U.H4 | W0 |
| 2 | H1.02 | H1.L24.U.H8 | W0 |
| 3 | H1.03 | H1.L24.U.D1 | W0 |
| 4 | H1.04 | H1.L24.C.H4 | W0 |
| 5 | H1.05 | H1.L24.C.H8 | W0 |
| 6 | H1.06 | H1.L24.C.D1 | W0 |
| 7 | H1.07 | H1.L72.U.H4 | W0 |
| 8 | H1.08 | H1.L72.U.H8 | W0 |
| 9 | H1.09 | H1.L72.U.D1 | W0 |
| 10 | H1.10 | H1.L72.C.H4 | W0 |
| 11 | H1.11 | H1.L72.C.H8 | W0 |
| 12 | H1.12 | H1.L72.C.D1 | W0 |
| 13 | H1.13 | H1.L120.U.H4 | W0 |
| 14 | H1.14 | H1.L120.U.H8 | W0 |
| 15 | H1.15 | H1.L120.U.D1 | W0 |
| 16 | H1.16 | H1.L120.C.H4 | W0 |
| 17 | H1.17 | H1.L120.C.H8 | W0 |
| 18 | H1.18 | H1.L120.C.D1 | W0 |
| 19 | H2.01 | H2.L24.H4 | W0 |
| 20 | H2.02 | H2.L24.H8 | W0 |
| 21 | H2.03 | H2.L24.D1 | W0 |
| 22 | H3.01 | H3.L48.H4 | W0 |
| 23 | H3.02 | H3.L48.H8 | W0 |
| 24 | H3.03 | H3.L48.D1 | W0 |
| 25 | H3.04 | H3.L120.H4 | W0 |
| 26 | H3.05 | H3.L120.H8 | W0 |
| 27 | H3.06 | H3.L120.D1 | W0 |
| 28 | H3.07 | H3.L240.H4 | W0 |
| 29 | H3.08 | H3.L240.H8 | W0 |
| 30 | H3.09 | H3.L240.D1 | W0 |
| 31 | H4.01 | H4.W24.H4 | W0 |
| 32 | H4.02 | H4.W24.H8 | W0 |
| 33 | H4.03 | H4.W24.D1 | W0 |
| 34 | H4.04 | H4.W72.H4 | W0 |
| 35 | H4.05 | H4.W72.H8 | W0 |
| 36 | H4.06 | H4.W72.D1 | W0 |
| 37 | H5.01 | H5.L4.H4 | W0 |
| 38 | H5.02 | H5.L4.H8 | W0 |
| 39 | H5.03 | H5.L4.D1 | W0 |
| 40 | H5.04 | H5.L24.H4 | W0 |
| 41 | H5.05 | H5.L24.H8 | W0 |
| 42 | H5.06 | H5.L24.D1 | W0 |
| 43 | H6.01 | H6.k0.H4 | W0 |
| 44 | H6.02 | H6.k0.H8 | W0 |
| 45 | H6.03 | H6.k0.D1 | W0 |
| 46 | H6.04 | H6.k-1.H4 | W0 |
| 47 | H6.05 | H6.k-1.H8 | W0 |
| 48 | H6.06 | H6.k-1.D1 | W0 |
| 49 | H7.01 | H7.H4 | W0 |
| 50 | H7.02 | H7.H8 | W0 |
| 51 | H7.03 | H7.D1 | W0 |
| 52 | H8.01 | H8.H4 | A2-3 |
| 53 | H8.02 | H8.H8 | A2-3 |
| 54 | H8.03 | H8.D1 | A2-3 |
| 55 | H9.XS24.H4 | — | W0 |
| 56 | H9.XS24.H8 | — | W0 |
| 57 | H9.XS24.D1 | — | W0 |
| 58 | H9.TS48.H4 | — | W0 |
| 59 | H9.TS48.H8 | — | W0 |
| 60 | H9.TS48.D1 | — | W0 |
| 61 | H9.DON24.H4 | — | W0 |
| 62 | H9.DON24.H8 | — | W0 |
| 63 | H9.DON24.D1 | — | W0 |
| 64 | H10.EWMA.H4 | — | A2-2 |
| 65 | H10.EWMA.H8 | — | A2-2 |
| 66 | H10.EWMA.D1 | — | A2-2 |
| 67 | H10.HAR.H4 | — | A2-2 |
| 68 | H10.HAR.H8 | — | A2-2 |
| 69 | H10.HAR.D1 | — | A2-2 |
| 70 | H11.XS24HV.H4 | — | A2-1 |
| 71 | H11.XS24HV.H8 | — | A2-1 |
| 72 | H11.XS24HV.D1 | — | A2-1 |
| 73 | H12.TS48ER.H4 | — | A2-1 |
| 74 | H12.TS48ER.H8 | — | A2-1 |
| 75 | H12.TS48ER.D1 | — | A2-1 |
| 76 | H13.RAN.EU.H4 | — | A2-2 |
| 77 | H13.RAN.US.H4 | — | A2-2 |
| 78 | H13.RAN.ASIA.H4 | — | A2-2 |
| 79 | H13.OPEN.LON.H4 | — | A2-2 |
| 80 | H13.OPEN.NY.H4 | — | A2-2 |
| 81 | H13.OPEN.ASIA.H4 | — | A2-2 |
| 82 | H13.ROLL.H4 | — | A2-2 |
| 83 | H14.C1.H4 | — | A2-1 |
| 84 | H14.C1.H8 | — | A2-1 |
| 85 | H14.C2.H4 | — | A2-1 |
| 86 | H14.C2.H8 | — | A2-1 |
| 87 | H14.C3.H4 | — | A2-1 |
| 88 | H14.C3.H8 | — | A2-1 |
| 89 | H14.C4.H4 | — | A2-1 |
| 90 | H14.C4.H8 | — | A2-1 |
| 91 | H14.C5.H4 | — | A2-1 |
| 92 | H14.C5.H8 | — | A2-1 |
| 93 | H15.CDS.H8 | — | A2-3 |
| 94 | H15.CDS.D1 | — | A2-3 |
| 95 | H15.CARRYxTS.D1 | — | A2-3 |
| 96 | H16.XS24.H4 | — | A2-2 |
| 97 | H16.XS24.H8 | — | A2-2 |
| 98 | H16.XS24.D1 | — | A2-2 |
| 99 | H16.TS48.H4 | — | A2-2 |
| 100 | H16.TS48.H8 | — | A2-2 |
| 101 | H16.TS48.D1 | — | A2-2 |
| 102 | H16.DON24.H4 | — | A2-2 |
| 103 | H16.DON24.H8 | — | A2-2 |
| 104 | H16.DON24.D1 | — | A2-2 |

### Id-uri pe val

- **W0** (60): H1.01 (H1.L24.U.H4), H1.02 (H1.L24.U.H8), H1.03 (H1.L24.U.D1), H1.04 (H1.L24.C.H4), H1.05 (H1.L24.C.H8), H1.06 (H1.L24.C.D1), H1.07 (H1.L72.U.H4), H1.08 (H1.L72.U.H8), H1.09 (H1.L72.U.D1), H1.10 (H1.L72.C.H4), H1.11 (H1.L72.C.H8), H1.12 (H1.L72.C.D1), H1.13 (H1.L120.U.H4), H1.14 (H1.L120.U.H8), H1.15 (H1.L120.U.D1), H1.16 (H1.L120.C.H4), H1.17 (H1.L120.C.H8), H1.18 (H1.L120.C.D1), H2.01 (H2.L24.H4), H2.02 (H2.L24.H8), H2.03 (H2.L24.D1), H3.01 (H3.L48.H4), H3.02 (H3.L48.H8), H3.03 (H3.L48.D1), H3.04 (H3.L120.H4), H3.05 (H3.L120.H8), H3.06 (H3.L120.D1), H3.07 (H3.L240.H4), H3.08 (H3.L240.H8), H3.09 (H3.L240.D1), H4.01 (H4.W24.H4), H4.02 (H4.W24.H8), H4.03 (H4.W24.D1), H4.04 (H4.W72.H4), H4.05 (H4.W72.H8), H4.06 (H4.W72.D1), H5.01 (H5.L4.H4), H5.02 (H5.L4.H8), H5.03 (H5.L4.D1), H5.04 (H5.L24.H4), H5.05 (H5.L24.H8), H5.06 (H5.L24.D1), H6.01 (H6.k0.H4), H6.02 (H6.k0.H8), H6.03 (H6.k0.D1), H6.04 (H6.k-1.H4), H6.05 (H6.k-1.H8), H6.06 (H6.k-1.D1), H7.01 (H7.H4), H7.02 (H7.H8), H7.03 (H7.D1), H9.XS24.H4, H9.XS24.H8, H9.XS24.D1, H9.TS48.H4, H9.TS48.H8, H9.TS48.D1, H9.DON24.H4, H9.DON24.H8, H9.DON24.D1
- **A2-1** (16): H11.XS24HV.H4, H11.XS24HV.H8, H11.XS24HV.D1, H12.TS48ER.H4, H12.TS48ER.H8, H12.TS48ER.D1, H14.C1.H4, H14.C1.H8, H14.C2.H4, H14.C2.H8, H14.C3.H4, H14.C3.H8, H14.C4.H4, H14.C4.H8, H14.C5.H4, H14.C5.H8
- **A2-2** (22): H10.EWMA.H4, H10.EWMA.H8, H10.EWMA.D1, H10.HAR.H4, H10.HAR.H8, H10.HAR.D1, H13.RAN.EU.H4, H13.RAN.US.H4, H13.RAN.ASIA.H4, H13.OPEN.LON.H4, H13.OPEN.NY.H4, H13.OPEN.ASIA.H4, H13.ROLL.H4, H16.XS24.H4, H16.XS24.H8, H16.XS24.D1, H16.TS48.H4, H16.TS48.H8, H16.TS48.D1, H16.DON24.H4, H16.DON24.H8, H16.DON24.D1
- **A2-3** (6): H8.01 (H8.H4), H8.02 (H8.H8), H8.03 (H8.D1), H15.CDS.H8, H15.CDS.D1, H15.CARRYxTS.D1

Total final: **54 + 9 + 43 − 2 = 104** = 60 + 16 + 22 + 6.

### Regula BH final (obligatorie pentru orice consumator)

**Orice consumator (jobul de custodie R1, evaluarea E2, rapoartele) TREBUIE să folosească BH cu m = 104, într-un singur pas final, pe toate cele 104 id-uri de mai sus, cu q = 0,10.** Valorile m = 54, m = 63 și m = 106 sunt istorice (bază, +A1, +A2) și NU se folosesc pentru verdictul final. Id-urile neevaluate (de exemplu H8 și H15 până la D13) intră cu p = 1. Rapoartele intermediare pe valuri sunt etichetate INTERIM și nu dau verdict confirmator (A3 §1).

## 7. Verificare

`python -m unittest research.test_prereg_manifest -v` verifică sha-urile fixate în test pentru toate fișierele din manifest, inclusiv cele 6 R0/R0-v2 și acest fișier, sha-ul manifestului însuși, metadatele originalTimestampEET, r1Chain.bhM, baza (54), A1 (9, m = 63), A2 (43, m = 106), A3 (lanțul de referințe, scoaterile, valurile) și setul final de exact 104 id-uri cu W0 60, A2-1 16, A2-2 22, A2-3 6.

## 8. Amendamentul A4 (FINAL): catalog separat, extensie compatibilă înapoi

Extensie minimă, declarată în A4. Identificatorul schemei rămâne `mxm.r1.signal-discovery-config.v1`: fișierele de bază, A1, A2 și A3 nu se modifică, iar expandarea lor până la cele 104 id-uri rămâne identică. A4 adaugă un fișier delta nou, `research/prereg/r1_signal_discovery_config.A4.json`, cu aceleași chei de nivel superior ca A3 (`schema`, `role`, `amendment_id`, `amendment_doc`, `target_repo_path`, `decision`, `base`, `previous_amendments`, `delta`, `data_exposure_at_writing`). `previous_amendments` conține A1, A2 și A3 (config și document).

Ce nu poate exprima schema v1 și e descris în `delta` din A4:

- `delta.catalog`: familiile H17–H26, cu id-uri explicite, contaminare, fereastra verdictului și valul. H17 are țintă nouă: NET pe eveniment sub ieșire dinamică (`CausalAsymmetricExitPolicy`, regulile 1, 2, 3, 5, `time_stop_mode = Disabled`), plus raportul E[MFE]/E[MAE].
- `delta.layering`: cele 104 id-uri rămân cu **un singur BH final, m = 104, q = 0,10**. Catalogul (25 id-uri) are procedură ierarhică proprie și se raportează separat.
- `delta.error_control`: Simes pe familie, BH între cele 10 familii/sub-familii (q = 0,10), BH în familia admisă (q = 0,10), apoi confirmare temporală pe [2025-04-01, 2025-10-01) doar pentru supraviețuitori.
- `delta.waves`: valuri noi A4-1 (9), A4-2 (4), A4-3 (2), după A2-3; A4-4 (10) pentru familia (11).

```
verify sha256(r1_signal_discovery_config.A4.json) == <pin A4>
a4 = json(r1_signal_discovery_config.A4.json)
verify a4.schema == "mxm.r1.signal-discovery-config.v1" și a4.amendment_id == "A4"
verify a4.base.sha256 == sha256(r1_signal_discovery_config.json)
verify a4.previous_amendments == A1, A2, A3 (sha config + sha document)
catalog = concatenarea id-urilor din a4.delta.catalog, în ordinea H17, H18, H19, H20, H21, H22, H23, H24, H25, H26
verify len(catalog) == 25 == a4.delta.n_catalog
verify catalog disjunct de cele 104 id-uri finale
verify a4.delta.layering.r1_104.m == 104
verify counts(a4.delta.waves.id_wave) == {A4-1: 9, A4-2: 4, A4-3: 2, A4-4: 10}
```

**Jobul #1316:** `research/r1_signal/prereg.py` respinge (exit 10, `MXM_R1_PREREG_UNREGISTERED_AMENDMENT`) fișierele din `research/prereg/` cu prefix `quant-r1-` sau `r1_signal_discovery_config` care nu sunt în lista lui fixată. După adăugarea A4, jobul trebuie să înregistreze A4.md și A4.json ca amendament permis și să actualizeze pinurile `schema_sha` și `manifest_sha`, fără să adauge id-urile A4 la cele 104 și fără să schimbe BH-ul m = 104.
