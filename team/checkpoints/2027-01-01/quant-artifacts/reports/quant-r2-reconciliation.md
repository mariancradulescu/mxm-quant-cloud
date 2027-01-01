# R2: reconcilierea preînregistrată REC-1..3, raport intermediar v1

**Autor:** MXM QUANT RESEARCHER · **Către:** MXM DIRECTOR · **Scris:** 2027-01-01 00:04 EET
**Prereg:** `team/quant-r2-minimal-risk-mechanism-prereg.md` (sha256 `e4db66ff…`) + A1 (`3a38e07c…`)
**Lock:** `OWNER_SUSPEND.lock` absent la fiecare pas.

**Ce s-a rulat:**
- **Doar brațul PĂSTREZ (KEEP).** Niciun braț de ablație nu a fost rulat. Ablația nu pornește înainte ca prereg-ul, A1 și manifestul să fie comise în repo (condiția de audit, 23:52 EET).
- Un singur proces Python la un moment dat; fără compilare .NET (CoreDriver.dll a fost doar rulat).

Totul e PROXY/sintetic. **Economic: UNDEMONSTRATED.**

| REC | Verdict | Diferențe numerice | Timp |
|---|---|---|---|
| **REC-1**: `r2_model` KEEP față de `tau_model`, cele 6 configurații din `identity_check.json` | **PASS** | 6/6 IDENTICAL, toate câmpurile; max\|Δ\| pe căi = 0,0 | 200,8 s (r2 față de tau pe configurație: 17,0/12,2; 10,5/5,6; 37,2/33,8; 21,9/18,3; 8,5/7,5; 15,6/12,7 s) |
| **REC-3**: decizie cu decizie, KEEP față de CoreDriver.dll (rulat), 9 configurații × 24 de căi | **PASS** | 12 691 127/12 691 127 decizii identice; 1 190 038/1 190 038 închideri identice; max ΔNET pe ciclu 2,27e-10 EUR; max ΔNET pe cale 6,98e-10 EUR; max ΔDD 6,7e-15; 0 nepotriviri la blocaj, cicluri și HARD21. Toate cele 9 identice cu reconcilierea R0-v2 | 570 s în total (Python 0,4–21,7 s, Core 1,9–54,6 s pe configurație) |
| **REC-2**: KEEP reproduce exact cele 168 de puncte τ (1000 de căi) + cele 22 de confirmări pe 4000 de căi | **ÎN CURS** (fără eșec până acum) | 36/36 de puncte PROXY IDENTICAL, toate câmpurile din `res`, fără `secs` | 1301,6 s pentru 36 de puncte (tau_scan stocat: 1267,0 s, adică ×1,03). Rest estimat ≈ 2,8 h, terminare ≈ 02:50 EET |

## Note

1. **Pragul toleranțelor REC-3:** pragurile prereg erau ΔNET/ciclu ≤ 1e-6 EUR, ΔNET agregat ≤ 0,01 EUR și ΔDD ≤ 1e-6. Valorile observate sunt cu 4–12 ordine de mărime sub ele.
2. **Incident de pipeline (nostru, nu Core):** gardul din `run_rec.sh` folosea `pgrep -f 'dotnet test'`. Pattern-ul prindea și rularea străină `dotnet tests/Mxm.Checks/…/Mxm.Checks.dll`, care nu e o compilare, și a ținut REC-3 în așteptare 23:25–23:31 EET.
   - Am oprit propriul `run_rec.sh` (PID 2962888), am corectat pattern-ul la `'dotnet test( |$)'` și am reluat. REC-1, deja PASS, a fost sărit (checkpoint).
   - Nicio rulare n-a fost afectată.
3. **Cost CPU pentru faza principală:** instrumentarea R2 adaugă +3% (REC-2) până la +90% (configurații mici, REC-1) peste `tau_model`. Media ponderată pe puncte τ e ≈ +3–15%. Estimarea fazei principale vine după REC-2.
4. **REC-2 rulează în fundal** (`nohup`), cu checkpoint pe punct în `rec/rec2.jsonl`; după o oprire se reia fără pierderi. Se oprește la prima nepotrivire neexplicată. Pentru FREQ2 se aplică regula transparentă GAPCORR = 0,5 (artefact al worker-ului Pool din tau_scan), declarată în `rec2.py`.

## Fișiere (sha256)

- `r2-risk/code/r2_model.py`: `8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7`
- `rec/rec1.json`: `db79d1665bf2af756b56fd227736eb532ef62a40b453e728b38dc34af1be6b23`
- `rec/logs/rec3_check.log`: `eb1f96be550261aec98912d348e054c4966a973833a0e43e92dcaac5e3fd1227`
- `rec/rec2.jsonl`: se actualizează, deci sha-ul final vine în v2.
- Scripturile REC (`rec1.py`, `rec2.py`, `rec3_run.py`, `rec3_check.py`) sunt în `manifest.json` v2.
- `run_rec.sh` a fost modificat după manifest (gardul corectat).
- Runner-ul de ablație `r2-risk/run/ablate.py` (`3cadb366…`) e **scris, dar nerulat**:
  - checkpoint pe punct (npz + o linie JSONL drept marker de commit);
  - reluare idempotentă;
  - se oprește curat la `r2-risk/PAUSE` sau la lock;
  - așteaptă cât rulează `dotnet build/test` sau jobul R1 (pattern în `r2-risk/R1_JOB_PATTERN`).
