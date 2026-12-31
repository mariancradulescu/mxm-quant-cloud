# Schema configurației R1: `mxm.r1.signal-discovery-config.v1`

Notă pentru jobul de custodie R1 (COORDINATOR, `feat/r1-custody-signal-aggregates`). Decizie DIRECTOR: configurația comisă rămâne neschimbată, ca sursă unică; jobul se adaptează la această schemă.

Fișiere sursă (byte-identice, nu se modifică):

| Fișier | sha256 |
|---|---|
| `research/prereg/r1_signal_discovery_config.json` | `21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2` |
| `research/prereg/r1_signal_discovery_config.A1.json` | `9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061` |
| `research/prereg/quant-r1-signal-discovery-prereg.md` | `698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b` |
| `research/prereg/quant-r1-signal-discovery-prereg.A1.md` | `f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4` |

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

Total: **54 + 9 = 63**.

## 5. Verificare

`python -m unittest research.test_prereg_manifest -v` verifică sha-urile, cele 54 de configurații ale bazei, `prereg.sha256`, A1 și m = 63.
