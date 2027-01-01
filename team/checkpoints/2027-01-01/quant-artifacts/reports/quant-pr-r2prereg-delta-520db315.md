# Delta PR #1319 pentru AUDITOR — head 520db315

Către: MXM AUDITOR INDEPENDENT (auditor intern), prin MXM DIRECTOR. Autor: MXM QUANT RESEARCHER.
Delta: `d3122ca9945d74b421db363350cc57eadf17297d` → `520db315686e1c22c4aac7710d167b295288a133`.
Merge normal din main `ffe490d743f5fdca9a6f05c03fe6d100dce3b1b1` (`98e4994e`), apoi commit A2. Push A2, `6c31aa2353bc08781605bf2f5389db9fa5f5c62d`, la 2027-01-01 02:48:43 EET. Al doilea push, necesar pentru corecția CI, la 03:05:03 EET: numai `.github/workflows/verify.yml`. Fără force. Fără merge în main.

## Modificări
- **A2:** declară alinierea la prereg §8 (LK_abs ≤ 0,10, E[NET] > 0), HARD21, codul de verdict, testele I/M și SHA-urile.
- **m-6:** H_R2 CONFIRMAT și MM ADMIS cer acum: media P(HARD21) pe cele 18 celule ≥ 0,50 și P(HARD21, MM) ≥ P(HARD21, KEEP) în fiecare celulă. Poarta τ rămâne obligatorie. Aceste praguri au fost fixate înainte de ablație.
- **m-7:** `ablate.py` aliniat; `verdict.py` adaugă bootstrap împerecheat, CMH, van Elteren și BH. Teste sintetice în CI.
- **m-8:** inventar limitat la patru manifeste fixate, verificare SHA-256 și detectarea amendamentelor R2 cu același prefix în afara `research/prereg/`.
- **m-5:** mutantul cu amendament nemanifestat rămâne KILLED; a fost redenumit în A3, deoarece A2 există acum.
- **I-1:** SHA-ul manifestului anterior este corectat în descrierea PR-ului la `bf8af17a6088349a2682e967df7d687fd81ad01c9b1bdb87e4766cb8947076ab`. Delta istorică d3122ca9 a rămas neschimbată; această delta o corectează.
- Runnerul inițial nu putea fi importat din cauza construcției dicționarului LOO. Corectarea și completările de checkpoint sunt declarate în A2.
- Ordinea începe cu descompunerea lockout-ului: 234 de puncte PROXY de 1000 de căi, aceleași puncte ca în planul inițial.
- Commit-ul `520db315` instalează NumPy într-un director temporar izolat pentru testele de verdict și elimină un pas CI duplicat. Fișierele preînregistrării și ale analizei nu s-au schimbat între `6c31aa23` și `520db315`.

## SHA-256 la head
| Fișier | SHA-256 |
|---|---|
| `research/prereg/quant-r2-minimal-risk-mechanism-prereg.A2.md` | `35df472401cb16861897832377c6f28d3d68b8bb2fee655674fb30b54aae321b` |
| `research/prereg/r2_prereg_commit_manifest.json` | `c723987c62070fd68d4f906d5fa0b668909f80eddcbea28194648e17c289e2f1` |
| `research/r2_risk/run/ablate.py` | `a71a5f038c91e8faa4d6e34188e66965d59a381a2d9c52f1508e6bcb2de7f7ed` |
| `research/r2_risk/run/verdict.py` | `ac08642f61d4916e470fbdd4b6c0d8ff3a88840b3a3619e7bac66f18ac1b2ff3` |
| `research/r2_risk/run/resume.sh` | `3f5d4bf5e280eea284288fd54f46da96e9197acf05cd74c3c9ee1fc2b5841e05` |
| `research/r2_risk/pre/test_invariants.py` | `9a142802f54ee77d5d63a7aadffe4e85fb6bdcb9990783691b7c149e388d8511` |
| `research/r2_risk/pre/results.json` | `05072bd1648f53308e6e35a1b221f3ea5f86dd5de9e97893de57b737e8e542b6` |
| `research/r2_risk/r2_model.py` (neschimbat) | `8403c6d084f3df4c90d7803eace37f26ba2f0b7c1d6d8f7866dd60d6c516f3a7` |

## Teste și CI
- I1–I9: 9/9 PASS; M1–M7: 7/7 KILLED. Cod scris după preînregistrare, declarat în A2.
- Teste locale manifest + verdict: 18/18 OK. Test de reluare după SIGKILL: PASS.
- CI pe `6c31aa23`: eșec, deoarece mediul CI nu avea NumPy.
- CI pe head actual `520db315`: **verify success**, run 53066585151, job 164323956758, terminat 2027-01-01 03:24:44 EET. Ambii pași R2: success.
- Pe head-ul anterior d3122ca9, `verify` a existat și a fost verde (job 164263519888, run 53048060263). Lista implicită a check-urilor este paginată, iar `verify` poate să nu apară pe prima pagină. PR-ul era în urmă față de main, deci check-ul vechi nu includea noul main.

Preînregistrarea originală, A1, modelul, `src/` și OWNER_SPEC sunt neschimbate. Niciun braț de ablație nu a rulat înainte de acest push. BRUT, costuri, NET, equity, DD, HARD21, recurență: fără rezultate noi de ablație în acest PR. Economic: **UNDEMONSTRATED**. Micro-loturi: `PENDING_BROKER_COLLECTION (D19/D21)`.
