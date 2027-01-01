# QUANT — E513: cauza decalajului prognoză 60,99 EUR → NET realizat 7,27 EUR

- Autor: MXM QUANT RESEARCHER · 2026-12-29 ~09:10 EET (ora Europe/Bucharest) · cerere DIRECTOR ask-uzl6sv, cu completarea ask-6ydb45 / ask-n4tiq7 (addendum E515) · TRUTH MODE
- Mod: strict READ-ONLY pe git (doar `git show` / `git cat-file`). Zero commit/push/PR/merge/dispatch. #1299/#1300/#1301/#1303, OWNER_SPEC, src/Mxm.Replay, src/Mxm.Cloud: neatinse. Zero LIVE/DEMO/Cloud. Zero decriptări. Zero OOS (fereastra cohortei: 14–15 oct 2024; ultima închidere din brațul Calibrated: 2025-09-30 22:44 UTC).
- Regula #0: `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la început, la reluare și înainte de scriere.
- **Motor:** rezultatul istoric provine din **AnnualMonetaryBook** (research, `BookDomain = DECLARED_CURRENT_TERMS_MODEL_REPLAY`), **nu din Mxm.Core** ca motor de portofoliu. Vezi §8. **Niciun verdict KILL.** Starea economică rămâne UNDEMONSTRATED.

## 0. Surse
| Sursă | Identificator | Verificare |
|---|---|---|
| team/coordinator-e487-e516-verification.md | sha256 `5e29b1ac6de1c9ed8176362c2b7a1fa3b21a33aed144d104415d6d9b91bc262b` | coincide |
| team/coordinator-e515-111-origins.md | sha256 `dda2c9b496bb0d5fe3525017d73ddd8c401c4dfc18b0178e25c2071734f1184f` | prefix dda2c9b4 coincide |
| Registru extern | `312806359eae6674a9952bd858739032876d0b95:docs/INDEPENDENT_RESEARCH_REGISTER.md`, E513 la l.19–23, E514 l.25–29, E515 l.7, E516 l.11 | citit cu `git show` |
| Admiteri | `030ae7d0:evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00000…00063.json` (8192 rânduri) | încărcate |
| Feedback cicluri | blob `12d6725dead5caa9aee1235d9c1afd39e7be5eb3` (ANNUAL_PATH_CALIBRATED-complete-cycle-feedback.json) | |
| Închideri (fragmente) | blob `ac4479dc20cbe76891afcdf9b7863d3f9555863a` (ANNUAL_PATH_CALIBRATED-closed.json, 402 fragmente) | |
| Gestiune | `030ae7d0:…/ANNUAL_PATH_CALIBRATED-management-00000…00007.json` (976 rânduri) | |
| Cod înghețat | `970d6477`: JointPathOpportunity.cs blob `a6015082`, Program.cs blob `14ba6771`, JointCycleCapital.cs, src/Mxm.Core/NativeJointPathOpportunity.cs, NativeExecutableEconomics.cs, NativeFundedLedger.cs | |

Scripturi proprii (în `/workspace/mxm-work/mqr75-e513/`, în afara directorului de echipă): `req.py`, `req2.py`, `tab.py`, `grp.py`, `mgmt.py`, `origins.py`.

## 1. Reproducerea ambelor numere

**Partea de cerere (nereprodusă de COORDINATOR, verification.md l.14 și l.285): REPRODUSĂ integral.**
Regula din registru (l.21): JOINT_REQUEST_OPEN înainte de 2024-10-16T00:00Z (42 de cereri), apoi JOINT_ACTUAL_LEGAL_VOLUME potrivit pe `At, Symbol, H, Side, Units, LowerMeanEur, LowerLog = LowerExpectedLog`.
- Pentru fiecare dintre cele 42 de cereri, potrivirea pe scoruri lasă **o singură distribuție distinctă** (ScenarioNetEur, ScenarioWeights, MeanEur), deși există 1–3 evaluări potrivite. Potrivirea doar pe volum lasă 3–4 distribuții distincte, deci avertismentul registrului („nu folosiți prima evaluare la volum identic”) este justificat.
- Pe cele 41 executate: **Σ MeanEur la cerere = 60,943770**; **Σ LowerMeanEur 48,008506 → 48,127744**; **pondere pozitivă medie la cerere = 81,15%** (81,1505%; identică folosind PositiveProbability).
- A 42-a cerere, P20294 (OPEN_INTENT_TERMINAL_REFUSAL): MeanEur 2,940995 → 2,803407. Coincide cu registrul.
- Comandă: `python3 /workspace/mxm-work/mqr75-e513/req2.py`.

**Partea de revalidare și realizată: REPRODUSĂ.**
- Σ MeanEur la revalidare = **60,991239**; 21 creșteri / 20 scăderi; Σ|Δ| = 1,648155; pondere pozitivă medie 81,81%.
- Realizat pe cele 41: **BRUT 17,025785**, **costuri 9,758737** (spread 3,320921 + comision 6,437178 + conversie 0,000638 + slippage 0), **swap semnat 0,000000**, **NET 7,267048**; 22/41 pozitive. Identitatea NET = BRUT − spread − slippage − conversie − comision + swap se verifică la 3e−15.
- Raport 60,991239 / 7,267048 = **8,39** („×8,4”).
- Units cerere = Units legal = Units revalidare = Units feedback = Σ Units fragmente închise, pentru toate cele 41 (nicio nepotrivire).

## 2. Ce este prognoza (din cod)
- `PathDistribution` (JointPathOpportunity.cs@970d6477 L88–186) evaluează fiecare scenariu istoric M15 analog prin `NativeJointPathOpportunity.Resolve` (NativeJointPathOpportunity.cs L35–64): ieșire la **STOP**, la **TARGET** sau **TERMINAL** la sfârșitul orizontului (H=1 → 1 oră; AuthorityEnd − RequestedAt = 3 600 000 ms pe cohortă).
- Valoarea scenariului este **NET**: `EstimateNetOrUnknown` (NativeExecutableEconomics.cs L54–66) = mișcarea pe prețuri executabile (spread inclus în preț) − comisioane intrare/ieșire, plus finanțare (doar debit, cu excepția ieșirii TERMINAL; L91–95, L116). Registrul (l.23) avertizează corect: nu se scad costurile încă o dată din scenariile NET.
- **Prognoza presupune deci politica de ieșire a scenariului (stop / țintă / sfârșit de orizont de 1 h).** Realizat, ciclurile sunt gestionate de altă politică (§3).
- Pe cohortă, scenariile la revalidare: 1483 TARGET, 2705 TERMINAL, **3 STOP** din 4191 (E515, reprodus).

## 3. Ce s-a întâmplat realizat (motiv terminal + jurnal de gestiune)
Motivul terminal vine din fragmentul care încheie ciclul (join Id = PositionId). Trei cicluri au și un fragment parțial anterior (REDUCE pentru ALTERNATIVE_CAPITAL_PRODUCTIVITY: P19474, P19542, P19681); feedback-ul însumează toate fragmentele (verificat: suma fragmentelor = NET feedback).

| Motiv terminal | n | Prognoză cerere | Prognoză revalidare | din care calibrare | BRUT | Costuri | Swap | NET | Decalaj (prog. rev. − NET) | Pondere din decalaj |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| FORECAST_MONETARY_TARGET_REACHED | 16 | 25,110781 | 25,238912 | 1,473605 | 35,186111 | 3,722164 | 0 | 31,463947 | **−6,225035** | −11,6% |
| CURRENT_MONETARY_SOURCE_UNKNOWN | 18 | 30,186150 | 30,052694 | 0,581636 | −3,056898 | 4,264826 | 0 | −7,321724 | **+37,374418** | **69,6%** |
| MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE | 6 | 5,216282 | 5,287410 | 2,744993 | −15,112596 | 1,597543 | 0 | −16,710140 | **+21,997549** | **40,9%** |
| PROJECTED_GLOBAL_HELD_PENDING_PROTECTION | 1 | 0,430557 | 0,412224 | 0 | 0,009169 | 0,174204 | 0 | −0,165035 | +0,577259 | 1,1% |
| **Total** | 41 | 60,943770 | 60,991239 | 4,800233 | 17,025785 | 9,758737 | 0 | 7,267048 | **53,724192** | 100% |

Semnificația motivelor, din cod și din jurnalul de gestiune:
- **CURRENT_MONETARY_SOURCE_UNKNOWN** = închidere de protecție când cotația/sursa monetară a poziției devine necunoscută (Program.cs L599–611). În management-*.json, fiecare dintre cele 18 are un rând `HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY` cu cauze `DIRECT_BID_STALE` / `DIRECT_ASK_STALE` (sau listă goală), `StopObserved=false`. 13/18 s-au închis **înainte** de AuthorityEnd (7 în sub 10 minute: P19403 5,3 min, P20148 2,3, P20221 1,2, P20363 1,9, P20365 7,1, P20505 2,4, P20584 1,5). Deci scenariul de 1 h nu a avut timp să ajungă la țintă.
- **MODEL_UNTRANSMITTED_…REMAINING_ECONOMIC_CLOSE** = cererea de gestiune `ECONOMIC_CONTINUATION` (Program.cs L418), emisă de `ManageJointCapital` (JointCycleCapital.cs L471–522) la ceasurile orare :00:15. Durate exact 60/120/180 min. Include P21144 −8,494456 și P21479 −3,739756 (E516). Realizatul lor nu coboară sub minimul scenariului (−8,49 vs −16,70; −3,74 vs −15,39), deci nu e o pierdere în afara suportului scenariilor, ci o coadă stângă pe care media scenariilor o compensează cu masa de țintă.
- **PROJECTED_GLOBAL_HELD_PENDING_PROTECTION** = închidere globală de protecție (Program.cs L478–481), P20507, 3,3 min.
- Nicio închidere pe stop observat în cohortă.

## 4. Cascada aditivă 60,99 → 7,27 (reconciliată la 1e−6 EUR)

Cascadă principală, pe motiv terminal (localizare contabilă):

| Pas | Componentă | EUR | Nivel după pas | Statut |
|---|---|---:|---:|---|
| 0 | Prognoză NET la cerere (Σ MeanEur, JOINT_ACTUAL_LEGAL_VOLUME potrivit pe scoruri) | | 60,943770 | DEMONSTRAT |
| 1 | Cerere → revalidare (preț/timp fill + recalibrare; latență cerere→deschidere 24–9711 ms, mediană 607 ms) | +0,047469 | 60,991239 | DEMONSTRAT (mărime); neglijabil |
| 2 | Volum cerut vs legal/executat | 0,000000 | 60,991239 | DEMONSTRAT (Units identice pe 41) |
| 3 | Cicluri închise pe țintă (16): realizat peste prognoză | +6,225035 | 67,216274 | DEMONSTRAT (localizare) |
| 4 | Închideri pe sursă monetară necunoscută / cotație stale (18) | −37,374418 | 29,841856 | DEMONSTRAT (localizare); atribuirea cauzală = IPOTEZĂ tare |
| 5 | Închideri economice de gestiune la ceas orar (6) | −21,997549 | 7,844307 | DEMONSTRAT (localizare); atribuirea cauzală = IPOTEZĂ tare |
| 6 | Închidere globală de protecție (1) | −0,577259 | 7,267048 | DEMONSTRAT (localizare) |
| 7 | **NET realizat** | | **7,267048** | DEMONSTRAT |

Verificare: 60,991239 + 6,225035 − 37,374418 − 21,997549 − 0,577259 = 7,267048.

Cascadă alternativă, pe componente economice (BRUT / costuri / swap):

| Pas | Componentă | EUR | Nivel după pas | Statut |
|---|---|---:|---:|---|
| 0 | Prognoză NET la revalidare | | 60,991239 | DEMONSTRAT |
| 1 | Prognoză NET → BRUT realizat (edge prognozat NET vs BRUT realizat; include costurile deja scăzute în prognoză) | −43,965454 | 17,025785 | DEMONSTRAT (diferență); descompunerea ei = vezi mai jos |
| 2 | − spread realizat | −3,320921 | 13,704864 | DEMONSTRAT |
| 3 | − comision realizat | −6,437178 | 7,267686 | DEMONSTRAT |
| 4 | − conversie realizată | −0,000638 | 7,267048 | DEMONSTRAT |
| 5 | − slippage realizat | 0,000000 | 7,267048 | DEMONSTRAT |
| 6 | + swap semnat | 0,000000 | **7,267048** | DEMONSTRAT |

Pe grupuri, decalajul = (prognoză NET − BRUT realizat) + costuri realizate:
- Țintă: −9,947199 + 3,722164 = −6,225035
- Sursă necunoscută: +33,109592 + 4,264826 = +37,374418
- Economic: +20,400006 + 1,597543 = +21,997549
- Protecție: +0,403056 + 0,174204 = +0,577259
- Total: +43,965455 + 9,758737 = 53,724192

**Costuri prognozate vs realizate:** costurile incluse în scenariile NET nu sunt stocate separat, deci diferența exactă nu se poate calcula din blob-uri. **Margine demonstrată:** chiar dacă prognoza ar fi presupus cost zero, costurile realizate (9,758737) explică cel mult **18,2%** din decalaj. Swap = 0 pe toate cele 41. Costurile nu sunt cauza principală.

**Calibrare (extrasă separat, nu aditivă cu motivele):**
- Corecția de calibrare inclusă în prognoza de revalidare = **+4,800233** (8/41 cicluri); la cerere +4,799153. Prognoza fără calibrare (Legacy) = 56,191007.
- Fără calibrare, decalajul ar fi 48,923959 în loc de 53,724192. Calibrarea adaugă deci **+4,800233 = 8,9%** din decalaj. DEMONSTRAT ca mărime.
- Pe cele 8 cicluri calibrate: prognoză înainte −0,692925, după +4,107308, realizat −9,307330 (E516, reprodus de COORDINATOR).

## 5. E515 „111 origini”: verificare independentă și legătura cu E513

Reprodus independent (`origins.py`), pe ROBUST_FILL_DISTRIBUTION_REVALIDATION.ScenarioOrigins, cohorta 41:
- apariții **4191**, origini distincte **111**, interval **2024-10-08 00:00 … 2024-10-14 22:00 UTC**;
- reutilizare: minim **21** cicluri, maxim 41; nicio origine folosită într-un singur ciclu (afirmația „≥2” e confirmată și e mai tare);
- origini ≥ cererea proprie: **0** (toate anterioare cererii);
- **Jaccard mediu între mulțimile de origini a două cicluri = 0,917**; 20 de cicluri au 93 de scenarii, 21 au 111.

**Diferența 111 vs 31:** sunt unități diferite.
- **111** = ore de start ale traseelor istorice analoge refolosite ca scenarii (`ScenarioOrigins`). Este suportul distribuției prognozate.
- **31** = momente distincte de cerere (`RequestedAt`) ale celor 41 de execuții. Mai multe execuții pornesc la aceeași oră (de ex. P19401 și P19403 la 14 oct 06:00:15).
- Separat, **banca de calibrare** (JOINT_PATH_FILL_REVALIDATION.Calibration.Origins) are 64 de apariții și **18 origini distincte**, doar pe 8 cicluri. Nici ea nu este 111.

**Corecție TRUTH MODE la formularea „zero eșantion out-of-sample”:** originile scenariilor sunt toate anterioare cererii, deci prognoza este cauzală (in-sample temporal față de cerere, cum trebuie). Rezultatul realizat al celor 41 vine după cerere, deci comparația prognoză–realizat este o evaluare în afara suportului de estimare. Ce este real: suportul este **scurt** (6 zile de scenariu, 2024-10-08..14) și **puternic suprapus** între cicluri. Suprapunerea face ca cele 41 de prognoze să nu fie independente: o eroare comună a ferestrei analoge se repetă în aproape toate ciclurile. Asta afectează incertitudinea agregatului, nu demonstrează singură bias.

**Cât din decalaj vine din calibrarea „in-sample” și din suprapunere:**
- Calibrare: **+4,800233 EUR (8,9%)**, demonstrat ca mărime (§4). Direcția: corecția a fost pozitivă și a urcat prognoza.
- Banca de calibrare este dominată de o singură observație din alt braț, `ROBUST_GRAPH-P15073` (pondere 0,30–0,60 în 7 din cele 8 bănci), cu diferențe +4,16…+11,78 EUR; EffectiveDays ≈ 1,83–2,00. Formula (NativeJointPathOpportunity.cs L165–177) **aplică shrink**: corecție = lower × eff/(eff+5) ≈ 0,27 × lower pentru corecții pozitive. Deci „shrink lipsă” este infirmat pentru calibrare; shrink-ul există, dar pornește de la o bancă mică și concentrată. Contribuția exactă a lui P15073 nu a fost izolată (IPOTEZĂ).
- n efectiv supraestimat → SE subestimată → shrink insuficient pe **media scenariilor**: IPOTEZĂ, necuantificabilă direct. Test de robustețe: chiar limita inferioară robustă pe zile (Σ LowerMeanEur la revalidare = **48,127744**) rămâne de **6,6×** peste NET 7,267048 (decalaj 40,860696). Pe grupuri, LowerMean la revalidare: țintă 17,9727 vs NET 31,4639; sursă necunoscută 26,4798 vs −7,3217; economic 3,3223 vs −16,7101; protecție 0,3529 vs −0,1650. Prin urmare, o subestimare a SE nu poate explica partea principală a decalajului: și prognoza conservatoare ratează în aceleași grupuri de ieșire.
- Selecție pe scor estimat pe aceleași date (winner's curse): la fiecare oră de cerere, candidații aleși au LowerMeanEur pozitiv, iar sensurile opuse au de regulă valori negative; uneori se deschid doi candidați la aceeași oră, nu doar maximul. Selecția pe estimare poate umfla prognoza, dar mărimea nu e identificabilă din aceste blob-uri. IPOTEZĂ, necuantificată.
- Drift de regim între fereastra analogă (8–14 oct) și 14–15 oct: IPOTEZĂ, necuantificată. Contra-indicație parțială: ciclurile închise pe țintă au realizat **peste** prognoză (−6,23 decalaj), deci piața nu a fost uniform mai slabă decât scenariile.

## 6. Cauza principală
**Cauza principală este nepotrivirea dintre politica de ieșire presupusă de prognoză (scenarii M15 închise la stop/țintă/sfârșitul orizontului de 1 h, cu aproape zero scenarii de stop) și ieșirile realizate de gestiune: 18/41 închise pe sursă monetară necunoscută (cotație stale), multe înainte de sfârșitul orizontului, și 6/41 închise economic la ceas orar; împreună, aceste 24 de cicluri dau +59,37 EUR din decalajul de 53,72 EUR, în timp ce cele 16 închise pe țintă au realizat cu 6,23 EUR peste prognoză.**

Formulare prudentă: localizarea pe motiv terminal este DEMONSTRATĂ contabil. Faptul că diferența de politică de ieșire este mecanismul cauzal (și nu, de exemplu, o piață adversă care a coincis cu cotațiile stale) este o IPOTEZĂ tare, pentru că motivul terminal e cunoscut ulterior (registru E514 l.29) și nu există contrafactualul „același ciclu sub regula de ieșire a scenariului”.

## 7. Demonstrat vs ipoteză
| Afirmație | Statut |
|---|---|
| Cifrele E513, inclusiv partea de cerere (60,943770; 48,008506→48,127744; 81,15%) | DEMONSTRAT (reprodus) |
| Volumul nu contribuie (cerut = legal = executat) | DEMONSTRAT |
| Cerere → revalidare: +0,047469 | DEMONSTRAT |
| Swap 0; slippage 0; costuri realizate 9,758737 ≤ 18,2% din decalaj | DEMONSTRAT |
| Decalajul se localizează: sursă necunoscută +37,374418, economic +21,997549, protecție +0,577259, țintă −6,225035 | DEMONSTRAT (contabil, post-hoc) |
| 18 închideri pe cotație stale (DIRECT_BID/ASK_STALE), 13/18 înainte de AuthorityEnd | DEMONSTRAT (management log + cod) |
| Prognoza folosește ieșiri stop/țintă/terminal de 1 h; 3 STOP din 4191 scenarii | DEMONSTRAT (cod + E515) |
| Politica de ieșire diferită este mecanismul cauzal | IPOTEZĂ tare |
| Calibrarea adaugă +4,800233 (8,9%) | DEMONSTRAT (mărime) |
| 111 origini de scenariu, suprapunere (Jaccard 0,917), 31 momente de cerere, 18 origini de calibrare | DEMONSTRAT |
| n efectiv supraestimat / shrink insuficient explică partea principală | NECONFIRMAT; slăbit de testul LowerMean (48,13 vs 7,27) |
| Winner's curse la selecție; drift de regim | IPOTEZĂ, necuantificată |
| Diferența exactă cost prognozat vs realizat | NEREPRODUSĂ (costul scenariului nu e stocat separat) |

## 8. Autoritate economică și diferențe față de Mxm.Core
- Motorul rulării 49748176630 este **AnnualMonetaryBook** (research), domeniu **DECLARED_CURRENT_TERMS_MODEL_REPLAY**, termeni proiectați, fără execuții broker. Nu este motorul de portofoliu Mxm.Core.
- AnnualMonetaryBook referă Mxm.Core și folosește primitivele lui monetare: decontarea (`NativeFundedLedger.cs` L449–455, `NativeExecutableEconomics.ClosedPriceMoney` L104–122) și evaluarea scenariilor (`EstimateNetOrUnknown`). Pe cohortă, identitatea **NET = BRUT − spread − comision − slippage + swap** (conversia tratată ca și cost) se verifică la 3e−15.
- Diferențe relevante: politica de prognoză (JointPath), calibrarea JointPath, gestiunea (`ManageJointCapital`) și închiderile pe sursă necunoscută sunt logica de research AnnualMonetaryBook; rezultatul nu califică și nu descalifică produsul Mxm.Core. Registrul însuși spune că scenariile de preț și ciclurile gestionate pot avea politici de ieșire diferite (E514 l.29).
- **Niciun verdict KILL.**

## 9. Testul care ar confirma cauza
1. **Test nativ de contrafactual pe aceleași 41 ID-uri** (propunerea E514): reconstruirea, în AnnualMonetaryBook/Mxm.Core, a rezultatului fiecărui ciclu sub regula exactă de ieșire a scenariilor la fill (stop / țintă / sfârșit de orizont de 1 h), cu aceleași cotații, termeni și ordine a atingerilor, inclusiv după ieșirea efectivă. Se compară cu traiectoria gestionată, separat pe cele 18 cicluri cu sursă necunoscută și pe cele 6 economice. Dacă rezultatul contrafactual se apropie de 60,99, cauza „politică de ieșire” e confirmată; dacă rămâne aproape de 7,27, cauza e în scenariile înseși (optimism al suportului analog). Necesită secvența executabilă; nu am rulat-o.
2. Reconciliere cu Mxm.Core pe aceleași ID-uri (BRUT, costuri, swap, NET) înainte de orice concluzie economică.
3. **Observatorul Val 2A (#1301)**: la `5b5e0d11`, `research/wave2eval/Wave2APassiveObserver.cs` (L7–15) este un ledger pasiv de magnitudine/IC pe motoare de semnal Mxm.Core (CompactAlpha, MacroMicro, Intraday, RLS, MhTsr, PistaB, MultiFamily), pe randamente mid forward la orizont fix H1/H4/H8/H24, doar agregate pe clasă, fără rânduri per tranzacție. Nu urmărește AnnualMonetaryBook, nu înregistrează prognoza NET JointPath, motivul terminal, costurile realizate sau gestiunea. **Nu poate măsura pasiv această cauză în forma actuală.** Ar putea măsura doar, indirect, optimismul semnalului față de randamentul mid la orizont fix. Pentru E513 ar fi nevoie de un observator per ciclu: prognoză la cerere/revalidare, motiv terminal, durată vs AuthorityEnd, BRUT/costuri/swap/NET, plus contrafactualul de la punctul 1.

## 10. Ce nu am putut reproduce / limita
- Costurile incluse în scenariile prognozate nu sunt stocate separat → diferența cost prognozat vs realizat nu e calculabilă; am dat doar marginea de 18,2%.
- Contrafactualul sub regula de ieșire a scenariului nu a fost rulat (cere replay nativ, neatribuit aici).
- Contribuția winner's curse și a driftului de regim nu e identificabilă din blob-urile disponibile.
- Cauza `DIRECT_*_STALE` pentru 4 închideri cu listă de cauze goală (P19951, P20296, P20365, P22188) nu e detaliată în jurnal.

## 11. Context portofoliu (informativ)
- Doar cohorta, equity închisă de la 300: 307,267048; DD pe tranzacții închise 4,40% (nu DD_A/DD_B marcat la piață). HARD21 nu se aplică unei ferestre de 2 zile.
- Brațul Calibrated integral: n=392, BRUT −2,799063, NET −64,899795 (context, nu verdict).

## 12. Reproducere
```bash
test -e /workspace/mxm-work/OWNER_SUSPEND.lock && echo LOCK || echo OK
mkdir -p /tmp/mc84 && cd /workspace/mxm-work/resume-2026-12-24/team && python3 mc84-repro/hist5.py   # adm.pkl
cd /workspace/mxm-work/mqr75-e513
python3 req2.py     # partea de cerere E513
python3 tab.py      # tabel per ciclu
python3 grp.py      # grupuri pe motiv terminal
python3 mgmt.py     # jurnal de gestiune per ciclu
python3 origins.py  # 111 origini, 31 cereri, banca de calibrare
```
