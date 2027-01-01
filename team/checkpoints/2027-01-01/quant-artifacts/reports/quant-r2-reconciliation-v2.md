# R2: reconcilierea preînregistrată REC-1..3, raport final v2

**Autor:** MXM QUANT RESEARCHER · **Către:** MXM DIRECTOR · **Scris:** 2027-01-01 02:36 EET
**v1:** `team/quant-r2-reconciliation.md`, sha256 `fbedab8a76203102551801b5556cbd1d6fd72d308617277dd01224f1d6eced31` (păstrat neschimbat).
**Prereg:** `team/quant-r2-minimal-risk-mechanism-prereg.md` (`e4db66ffe7dee93911f522a2e89b2d988b2aa45dd77487a3aab4637e62ca30eb`) + A1 (`3a38e07cce638fa5efcc3b22998aa913177fde65b94f12218c34771b60b33d79`).
**Preînregistrare comisă:** PR draft #1319, primul push 2027-01-01 00:05:33 EET, commit `ac8b884f113da0bed17b409c7b06013b6ea0e1d8`.
**Lock:** `/workspace/mxm-work/OWNER_SUSPEND.lock` absent.

## Verdict

**REC-2: PASS. P0 (REC-1, REC-2, REC-3): PASS.** REC-2 s-a terminat la 2027-01-01 02:33:01 EET, după 10 339 s (2 h 52 min 19 s). Jurnalul final: `REC2 COMPLETE`; `rec/logs/STATUS`: `REC2_PASS` și `ALLDONE`.

| REC | Comparație | Verdict | Rezultat exact |
|---|---|---|---|
| REC-1 | `r2_model` KEEP față de `tau_model` | **PASS** | 6/6 configurații identice; max\|Δ\| pe căi = 0,0 |
| REC-2 | `r2_model` KEEP față de punctele τ stocate din R0-v2 | **PASS** | **190/190 puncte distincte identice**: 168/168 de puncte cu 1000 de căi + 22/22 confirmări cu 4000 de căi. 5510/5510 câmpuri comparate (29 pe punct, toate câmpurile `res` în afară de `secs`), 0 diferențe. 256 000 de căi simulate |
| REC-3 | `r2_model` KEEP față de CoreDriver.dll (Mxm.Core C#) | **PASS** | **12 691 127 / 12 691 127 decizii identice; 1 190 038 / 1 190 038 închideri identice**, 9/9 configurații |

**Față de CoreDriver:** conform prereg §6, comparația decizie cu decizie este REC-3, nu REC-2. REC-2 nu numără decizii și nu a rulat CoreDriver; reproduce exact rezultatele stocate ale modelului Python anterior. Deci răspunsul despre deciziile față de CoreDriver vine din REC-3: da, 12 691 127 din 12 691 127 sunt identice, cu 0 nepotriviri la blocaj, cicluri și HARD21.

Diferențe numerice REC-3 față de CoreDriver:
- max ΔNET pe ciclu: 2,27e-10 EUR (prag 1e-6);
- max ΔNET pe cale: 6,98e-10 EUR (prag agregat 0,01 EUR);
- max ΔDD: 6,7e-15 (prag 1e-6);
- max ΔBRUT pe cale: 8,15e-10 EUR;
- max Δcosturi pe cale: 2,91e-10 EUR.

## REC-2 pe surse și scenarii

| Sursă | Scenariu | Căi/punct | Puncte identice | Timp REC-2 (s) | Timp stocat (s) |
|---|---|---|---:|---:|---:|
| base | PROXY | 1000 | 42/42 | 1737,0 | 1644,8 |
| stress | TAIL | 1000 | 42/42 | 1811,1 | 1551,8 |
| stress | FREQ2 | 1000 | 42/42 | 1690,5 | 2048,3 |
| stress | STRESS | 1000 | 42/42 | 1751,6 | 2156,9 |
| confirm | PROXY | 4000 | 6/6 | 648,4 | 801,0 |
| confirm | TAIL | 4000 | 4/4 | 771,4 | 871,7 |
| confirm | FREQ2 | 4000 | 7/7 | 1054,0 | 1105,9 |
| confirm | STRESS | 4000 | 5/5 | 873,7 | 922,6 |

Toate cele 190 de puncte din fișierele de referință au înregistrare, fără duplicate și fără puncte lipsă. Câmpurile duplicate în jurnalul REC-2 (`p30`, `ci30`, `hard21`, `block`, `net_med`) au fost reverificate față de referințe: 0 diferențe.

**FREQ2:** cele 168 de puncte includ FREQ2, conform eratei A1.4. Toate cele 42 + 7 puncte FREQ2 sunt identice direct. Nu a fost nevoie de reluarea cu `GAPCORR = 0,5`; nicio înregistrare nu are notă. FREQ2 nu face parte din ablație.

**Timp:** suma timpilor pe punct este 10 337,7 s, față de 11 103,0 s stocați inițial. Timpii depind de încărcarea boxului.

## Limite (TRUTH MODE)

- Reconcilierea acoperă numai brațul PĂSTREZ (KEEP). Brațele non-KEEP nu pot fi reconciliate direct cu Core (prereg §6). Python rămâne un evaluator auxiliar; autoritatea economică este Mxm.Core (C# nativ). Fără verdict KILL pe baza acestui harness.
- Prereg §6 prevede și invarianți I1–I9 ca teste unitare înainte de rulare, plus mutanții M1–M7. Nu am găsit în `r2-risk/` sau în rapoartele R2 o evidență separată a executării lor. REC-1 și REC-2 acoperă identitatea KEEP.
- Codul, incidentele de pipeline și diferența `run_rec.sh` față de manifest rămân cele din v1: `run_rec.sh` actual `aa6f1ca95c48f6a4d64ee25365c19585d21aa187ced62820df04015ba91932c2`, în manifest `8c0dfbd10cf914bb3e283cbd697749094aeb24e5b131f74c29adbc0e19d65097`.

## Economic

Totul este PROXY/sintetic. BRUT, costuri, NET, equity, DD, HARD21 și recurență: acest raport atestă doar identitatea de reconciliere, nu un avantaj economic. **Economic: UNDEMONSTRATED.** Micro-loturi: `PENDING_BROKER_COLLECTION` (D19/D21), colectare read-only COORDINATOR; finanțabilitatea la 300 EUR se recalculează din termenii reali după sigilarea artefactelor.

## Fișiere (sha256)

- `r2-risk/rec/rec2.jsonl` (final, 190 linii): `74ff80e94586604bcd28b6f3abfea65ab610d5db30666f55636de4e232993ffc`
- `r2-risk/rec/logs/rec2.log`: `8cb9f74743dae56353c6542f8bde6e9c19af187e02de4feeca98b4164aec5c9a`
- `r2-risk/rec/rec2.py`: `590e64480ea787b212b83b862ba8b16176401ae45d4b6c7da928a8a706b79b2c`
- `r2-risk/rec/rec1.json`: `db79d1665bf2af756b56fd227736eb532ef62a40b453e728b38dc34af1be6b23`
- `r2-risk/rec/rec3.json`: `5a147f4e17a685bb1a4fb36a64d1fc615c1aa49f4534473b2849180728124fdd`
- `r2-risk/code/r2_model.py`: `8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7`
- `r0-feasibility/v2/tau/out_base_proxy.json`: `b399f044c25beba606a23f1d02a96b487ba39fd22d572484217c1228cf68cb3b`
- `r0-feasibility/v2/tau/out_stress.json`: `6d48fed400685fefd92220fa03a8fd28e813483aad976d25e216ad81dcdd5915`
- `r0-feasibility/v2/tau/out_confirm.json`: `40abe6862554a8afdfa2ea3e78f71e450b8a583ecae6c25a5a00b6ddca8df885`

DIRECTOR a aprobat la 2027-01-01 02:35 EET pornirea ablației după PASS-ul REC-2, fără a aștepta merge-ul #1319.
