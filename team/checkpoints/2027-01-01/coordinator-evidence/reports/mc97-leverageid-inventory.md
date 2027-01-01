# MC-97 / m-14 — Inventar READ-ONLY: leverageId brut în artefacte și fișiere publice

Data: 2027-01-01 ~11:40 (ora României). Mod: READ-ONLY. Nimic publicat nu a fost șters sau modificat. Nu s-a decriptat nimic: fișierele `*.sealed` au fost doar numărate, nu citite.
Sursa: `gh api` (lista artefactelor repo-ului, 28 772 artefacte la 11:35; 28 rulări ale `mxm-broker-readonly-collection.yml`), descărcare în `/tmp/mc97-inv/dl/`, scanare `leverageId` în fiecare fișier ne-sigilat. Scanarea completă: `/tmp/mc97-inv/scan3.txt`.

## 1. Artefacte de workflow (publice, ne-sigilate)

| Artifact id | Nume | Run | Fișiere ne-sigilate | leverageId brut? |
|---|---|---|---|---|
| 18128841508 | mxm-public-contract-terms | 52482629015 (D3b_decrypt_existing) | SHA256SUMS, revision.txt, `artifact-17854659082/chunk-000/public/public_contract_terms.json` | **DA** — `public_contract_terms.json` (sha256 50f254c9715acb08b7f5653784e7484dcf902598daada722e24f11c7d23558b1), schema mxm.broker.public-contract-terms.v1, sursa artifact 17854659082 / run 51803212634: `"leverageId": 53589` la SOLUSD (2083), XRPUSD (286), ADAUSD (325), DOGEUSD (324) — 4 apariții, o singură valoare distinctă |
| 14994706621 | owner-eur-conditional-source-verified | 45552716026 (OWNER conditional EUR source readback, push, main) | integrated-coverage-matrix.json, rollover-values.json, receipt.json | **DA** — `integrated-coverage-matrix.json` (sha256 6ffbe6d6bda9c57fde3ce92f3d851edc14e3930c79552bf31093ad27fd2b0d1c): 5343 valori `leverageId`, 27 distincte: 1001, 1005, 1007, 1020, 1022, 51453, 51757, 51758, 51760, 51761, 51762, 51763, 51967, 52275, 53260, 53261, 53588, 53589, 53590, 53591, 53592, 53593, 53597, 53601, 53607, 53609, 53614. Nu este lane D3b, dar este un artefact public anterior care conține ID-uri brute, inclusiv 53589 |
| 18129530981 | mxm-public-contract-terms | 52483433438 | SHA256SUMS, revision.txt, public/public_market_summary.json | NU (0 mențiuni) |
| 18342604459 | mxm-public-contract-terms | 52996892555 | SHA256SUMS, revision.txt, public/public_market_summary.json, sealed/dev_bars_manifest.json (+4 .sealed necitite) | NU (0 mențiuni) |
| 18353278704 | mxm-broker-readonly-collection-incomplete | 53024855816 | SHA256SUMS, manifest.json, public/public_symbol_universe_counts_incomplete.json, revision.txt (+1 .sealed) | NU |
| 18391747215 | mxm-broker-readonly-collection-incomplete | 53115682772 (2027-01-01 10:52 ora României, eșuat) | SHA256SUMS, revision.txt, collection-failed.json | NU |
| 18392600134 | mxm-universe-roster-compare | 53115449213 | SHA256SUMS, revision.txt, public/universe_roster_delta.json, public/universe_reference_roster.json | NU (0 mențiuni; conform A.7b) |
| 17322541372 | mxm-broker-readonly-collection | 50519161743 | manifests/SHA256SUMS/revision/collection-failed | NU |
| 17327401614 | mxm-broker-readonly-collection | 50521069681 | idem (90 .sealed necitite) | NU |
| 17337463272 | mxm-broker-readonly-collection | 50533638825 | idem | NU |
| 17350695785 | mxm-broker-readonly-collection | 50558540109 | idem | NU |
| 17352122161 | mxm-broker-readonly-collection | 50591911606 | revision.txt | NU |
| 17373813102 | mxm-broker-readonly-collection | 50645786836 | idem | NU |
| 17393701023 | mxm-broker-readonly-collection | 50680886349 | idem | NU |
| 17399929811 | mxm-broker-readonly-collection | 50712200021 | idem | NU |
| 17403697272 | mxm-broker-readonly-collection | 50712703160 | idem | NU |
| 17405589823 | mxm-broker-readonly-collection | 50712722422 | idem | NU |
| 17854659082 | mxm-broker-readonly-collection | 51803212634 (sursa D3b) | manifests/SHA256SUMS/revision (+2 .sealed: contract_specs, collection-status) | NU în clar (contract_specs sigilat, necitit) |
| 17855890750 | mxm-broker-readonly-collection | 51803052047 | idem | NU |
| 17871670225 | mxm-broker-readonly-collection | 51803373440 | idem | NU |
| 17885416674 | mxm-broker-readonly-collection | 51803493962 | idem | NU |
| 17885699031 | mxm-broker-readonly-collection | 51848628701 | idem | NU |
| 17922364931 | mxm-broker-readonly-collection | 51944482603 | idem | NU |
| 17933288218 | mxm-broker-readonly-collection | 51944484691 | idem | NU |
| 17940033755 | mxm-broker-readonly-collection | 51980672310 | idem | NU |
| 17943789246 | mxm-broker-readonly-collection | 52003401235 | idem | NU |
| 18090993460 | mxm-broker-readonly-collection | 52396519448 | idem | NU |
| 18092700937 | mxm-broker-readonly-collection | 52396494230 | idem | NU |
| 18348080033 | mxm-broker-readonly-collection | 52997211427 | idem | NU |

Notă: în lane-ul D3b_public_contract_terms, fișierul clar este încărcat în `mxm-broker-readonly-collection`. Niciunul dintre artefactele `mxm-broker-readonly-collection` descărcate nu conține `public/public_contract_terms.json` în clar; singura publicare clară a termenelor D3b este 18128841508.

Loguri de rulare (suplimentar): 52482629015, 52997211427, 53115682772 — nicio valoare leverageId în loguri (în 53115682772 apar doar nume de teste m-12).

## 2. Fișiere comise în repo

- `origin/main` (7974dbd0): niciun fișier de date cu valori leverageId. `git grep '"leverageId": <cifre>'` găsește doar fixture-uri sintetice în `research/test_mxm_public_contract_terms.py` și `research/test_mxm_universe_collect.py` (ex. 7, 8, 53589 ca răspuns proto de test). Mențiuni fără valori: research/audit/pr1317/*, research/mutation/d3c/README.md.
- Branch `origin/evidence/custody-batch-E-small-021` (402d5f575e07, neinclus în main): `18128841508-run52482629015/files/artifact-17854659082/chunk-000/public/public_contract_terms.json` (blob 034af831) — copie byte a artefactului 18128841508, **DA**, `"leverageId": 53589` ×4.
- Branch `origin/evidence/custody-batch-E-small-001` (ac8faea68c55, neinclus în main): `14994706621-run45552716026/files/integrated-coverage-matrix.json` (blob 6f2d9163) — **DA**, aceleași 27 valori brute.
- `15189126012-run45977053433/files/source-receipt.json` și `15192146112-run45983234693/...` (evidence batch 014): doar numele câmpului `leverageId` într-o listă de coloane, fără valori.

## 3. Concluzie

VERIFICAT (scanare directă): leverageId brut este public în (a) artefactul 18128841508 (D3b decrypt_existing, 53589 pentru cele 4 cripto), (b) artefactul 14994706621 (matrice de acoperire EUR condiționată, 27 ID-uri brute), și în copiile lor comise pe branch-urile de evidență custody-batch-E-small-021 și -001. Toate celelalte artefacte publice ale rulărilor de colectare broker, market_summary, incomplete și roster-compare nu conțin leverageId. Nimic nu a fost modificat; remedierea privește doar publicările viitoare (PR separat).
