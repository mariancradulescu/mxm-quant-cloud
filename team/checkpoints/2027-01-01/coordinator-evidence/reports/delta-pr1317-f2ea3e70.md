# Delta PR #1317 — head f2ea3e70

Branch: `fix/universe-d3c-exclusion-bounds` (draft). Head `f2ea3e70040903bdac78d56a072155b25179ee7a`. Baza anterioară auditată: `5b3a66c90fc4ffd56656e38383c696bd5a947244` (AUDITOR: APPROVE W/ RES, raport `internal-audit-pr1317-5b3a66c9.md`, sha256 `143d63c3e8564b07ecc3b8ac5829bf3b55981b5c9396f878a7acd6412d1cbd15`).
Fără rebase, fără force-push, fără dispatch, fără merge în main. Rule #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la verificările dinaintea push-ului (09:00 EET, 01.01.2027).
Worktree: `/tmp/mc93-r1-merge` (branch local `mc93-1317-r1`).

## 1. R-1 — branch adus la zi cu main (merge, ambele părți păstrate)

| Commit | Merge | Părinți | Conflicte |
|---|---|---|---|
| `b69ecfbd0` | `origin/main` `cb3ee63e` (#1321, atinge `verify.yml`) | `5b3a66c90` + `cb3ee63e4` | niciunul (auto-merge `verify.yml`) |
| `238677f1d` | `origin/main` `9d600193` (#1301 Wave 2A, #1313; `verify.yml` +15 linii) | `3152c9d60` + `9d6001932` | niciunul (auto-merge `verify.yml`) |
| `f2ea3e700` | `origin/main` `44165397` (#1322, fill loop cBot) | `238677f1d` + `441653975` | niciunul |

- `verify.yml` după merge conține atât pașii PR-ului (roster-compare, E2E sintetic D3c), cât și pașii veniți din main (R0 E2E sintetic din #1321, Wave 2A din #1301). Verificat prin diff față de main.
- main a mai avansat ulterior la `318f5df3` (#1309). Conform instrucțiunii, nu a fost urmărit; `git merge-tree` HEAD × `origin/main` `318f5df3` = fără conflict (verificat 09:27 EET).

## 2. Fișiere schimbate față de 5b3a66c9

Delta proprie a PR-ului (commit `3152c9d60`), 2 fișiere, +174/−4:
- `research/mxm_universe_collect.py` — m-12.
- `research/test_mxm_universe_collect.py` — teste m-12 și m-13.

Restul diferenței `5b3a66c9..f2ea3e70` (36 fișiere în total) vine integral din main (#1321, #1301, #1313, #1322). `docs/OWNER_SPEC.md` și `src/Mxm.Core/NativeBrokerContractCosts.cs` nu sunt atinse de delta proprie.

## 3. m-12 — leverageId public = ordinal per rulare, ID brut SIGILAT

Decizie DIRECTOR: se aplică m-12 (pseudonimizare).

Design implementat:
- `leverage_ordinal_map(rows)` (`research/mxm_universe_collect.py`, înainte de `_public_row`): ID-urile brute distincte de tip int referite de rândurile capturate, sortate crescător, primesc ordinal 1..k.
- `_public_row(..., ordinals)`: după copierea câmpurilor wire, `out["leverageId"]` este înlocuit cu ordinalul; `None` rămâne `None`. ID-ul brut rămâne doar în payload-ul sigilat `full_universe_terms.json`.
- `build_public_terms` calculează harta o dată per document; modul complet și modul etichetat `INCOMPLETE_ROSTER_REFERENCE_ABSENT` trec ambele prin `build_public_terms`.
- Validator `_check_terms_consistency`: mulțimea valorilor publice distincte `leverageId` trebuie să fie exact {1..k}, altfel `LEVERAGE_ID_NOT_PER_RUN_ORDINAL` (fail-closed). Se aplică și la check-tree.
- Determinism: aceeași mulțime de ID-uri brute și aceeași grupare ⇒ aceeași atribuire, indiferent de ordinea simbolurilor. Ordinalul nu este comparabil între rulări.
- Gruparea simbolurilor pe profil de levier se păstrează (utilitate de cercetare neschimbată).
- ExpectedMargin rămâne OFF (implicit; nicio modificare de postură).

Teste noi (3):
- `test_m12_complete_mode_raw_leverage_id_sealed_ordinal_public`
- `test_m12_labelled_mode_raw_leverage_id_sealed_ordinal_public`

Ambele folosesc `RawLevBroker` cu ID-uri brute mari (730001..730003, respectiv 990101..990103), care nu pot coincide cu un ordinal 1..k. Verifică: ordinalii sunt exact 1..k; gruparea și ordinea crescătoare sunt păstrate; ID-ul brut nu apare în niciun fișier clar (public, manifest, SHA256SUMS, revision) și nici în log-urile stdout/stderr; extensia testului diferențial m-10: schimbarea ID-urilor brute (aceeași grupare) lasă documentul public byte-identic, manifestul identic cu excepția digesturilor payload-ului sigilat (`plainSha256`, `sealedSha256`, care se schimbă legitim pentru că payload-ul sigilat conține ID-ul brut) și log-urile identice; aceeași intrare rulată din nou dă aceeași atribuire; un document public falsificat cu ID-uri brute este respins cu `LEVERAGE_ID_NOT_PER_RUN_ORDINAL`.
- `test_m12_sealed_payload_keeps_raw_leverage_id_and_ordinal_map_is_sorted`: payload-ul sigilat păstrează ID-urile brute; harta este {730001:1, 730002:2, 730003:3}; caz {9, 4} → {4:1, 9:2}.

Limită declarată: validatorul poate respinge ID-uri brute doar dacă nu formează exact 1..k; dovada că ID-ul brut nu este publicat se bazează pe testele cu ID-uri brute mari și pe mutantul M12-1.

## 4. m-13 — S4

Test nou `test_m13_labelled_mode_sealed_tier_loss_after_build_fails_closed`: în modul etichetat, după ce `run_full_terms` a construit tabelul etichetat, payload-ul sigilat (complete=false) pierde lista de trepte a unui leverageId; `collect()` trebuie să eșueze închis cu `MXM_UNIVERSE_SEALED_GUARD:SEALED_LEVERAGE_TIERS_MISSING`, fără tabel etichetat publicat.

Mutant S4 (`force=rel == PUBLIC_ROSTER_INCOMPLETE_FILE)` → `force=False)`), suite `research.test_mxm_universe_collect` + `research.test_mxm_universe_e2e_synthetic`:
- înainte (b69ecfbd0, fără testul nou): **SURVIVED**
- după (cu testul nou, rulat pe 238677f1d; codul m-12/m-13 neschimbat până la f2ea3e700): **KILLED**

## 5. Mutanți m-12 (pe 238677f1d, aceleași suite)

| ID | Mutant | Rezultat |
|---|---|---|
| M12-1 | ID brut publicat în loc de ordinal | KILLED |
| M12-3 | ordinalul începe de la 0 | KILLED |
| M12-4 | verificarea de ordinal din validator eliminată | KILLED |
| M12-5 | ordinal după prima apariție (ordinea simbolurilor) în loc de ID brut sortat | KILLED |

Țintele au fost restaurate byte-cu-byte (`git status` curat după rulare). Mutanți roster ai autorului: 23/25 KILLED, aceeași cifră ca înainte (supraviețuitori R04, R13, acceptați de AUDITOR). Mutanții d3c/d3b ai autorului nu au fost rerulați integral; ancorele d3c sunt prezente (W06 are 2 apariții, la fel ca la 5b3a66c9, preexistent).

## 6. Teste locale pe f2ea3e700

| Suită | Rezultat |
|---|---|
| research.test_mxm_universe_collect | 124 OK (120 + 4 noi) |
| research.test_mxm_universe_e2e_synthetic | 3 OK — D3c complet, D3c INCOMPLETE_ROSTER_REFERENCE_ABSENT, roster-compare; fiecare test afirmă că toate verificările sale sunt true |
| research.test_mxm_universe_roster_compare | 22 OK |
| research.test_mxm_public_contract_terms | 66 OK |
| research.test_mxm_unified_workflows | 25 OK |
| research.test_r0_e2e_synthetic_acceptance (din #1321) | 4 OK (după build R0Aggregates) |

## 7. CI

Verify native foundation, run `53103940012`, pe `f2ea3e700`, event pull_request: conclusion **success** (attempt 1; job verify: 132 pași success, 3 skipped, 0 failure; pașii D3c collector, roster-compare și E2E sintetic D3c = success). CI SUCCESS nu este demonstrație economică.

## 8. Descrierea PR

Corpul PR #1317 folosea deja numele real din cod `PROVIDER_NO_DETAILS` (șirul `NOT_PROVIDED_BY_BROKER` nu apare în corp, nici în istoricul editărilor); s-a adăugat o precizare explicită și descrierea m-12, plus actualizarea head/CI.

Economie: NEDEMONSTRAT — PR-ul nu are obiect economic. Fără LIVE/DEMO, fără ordine.
