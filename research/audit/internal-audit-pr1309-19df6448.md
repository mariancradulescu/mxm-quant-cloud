# Audit delta independent PR #1309 — head 19df6448 (de la 6d8b34d0)

Auditor: MXM AUDITOR INDEPENDENT. READ-ONLY. Data: 01.01.2027, ~06:45 EET (Europe/Bucharest).

## Identificare
- PR #1309 OPEN, MERGEABLE, head `19df644891e0807f3b869f60ae231bc6e11cedd4`, tree `10244b8cf8528eef76ae36830eb8d56f6bcc5d17`.
- Bază de comparație main: `c58707a3e37c8fa3df2ce523ef71a92cee9acb57`.
- Punct de plecare al deltei: `6d8b34d02b991a9a05be30a242179539ad01c5f7`. Raport anterior: sha256 `6ba9564ba71df37fd4bcac4ca6675e086a08aaf05845a3eb16c52c96be5f18ed`.
- Commit-uri noi: `26a199b4` (merge main `e614095af`, 05:03:58 EET), `885f5de8` (merge main `c58707a3`, 05:34:12 EET), `19df6448` (05:49:12 EET, fix Cloud held-entry skip).
- Declarația CTRADER `team/ctrader-wave1a2-breaker-parity-prep.md`: sha256 `9780366c82dd5bda03ecace0e4ea3d4187fcc48a8631738d08d64db6754c2afa` (coincide).
- Clonă shallow nouă, depth=1, fără --deepen. Lock OWNER absent. dotnet 10.0.405, `-m:1`.

## Verdict
- Tehnic: **APPROVE WITH RESERVATIONS**. M deschise: 0. B: 0.
- Economic: **UNDEMONSTRATED**. Tot ce s-a rulat este sintetic (fixture IA-CP-I2 / cross-authority). CI verde sau checks PASS nu demonstrează rezultat economic.

## 1. M-1 — pin
Diff `main_cur..pr` pe `research/exp_warmup_prefix_off_source_pin.json`: o singură adăugare, intrarea headSources `src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs`, sha256 declarat `bad99455536c140020a5cbf56d2218be17021484026d271e9195def83a6eef59`, motiv terminat în `AUDIT_PENDING`.
Sha256 calculat de auditor pe blob-ul din head: `bad99455536c140020a5cbf56d2218be17021484026d271e9195def83a6eef59` — identic cu pinul. Pe main, același fișier are sha256 `a00659899226bf1d6cc38f3550304ac3aeac0f85daaf693ea3986c19452aa26f`.
Intrarea #1299 din main rămâne: citarea `audit: team/internal-audit-pr1299-8545e29a-binding.md sha256:666912699793d0622bd68d1ea5389f0bcea9ee2bc40aa5366db35434969855bd` este prezentă pe head și nu apare ca linie ștearsă în diff.
M-1 din raportul `6ba9564b…` este închis ca structură de pin. Citarea m-3 lipsește încă din pin, de aceea CI este roșu doar pe această cauză (vezi §6).

Legare explicită: acest raport acoperă sursa allocator `src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs` la sha256 `bad99455536c140020a5cbf56d2218be17021484026d271e9195def83a6eef59`.

## 2. Conflicte de teste
- `Wave1aFollowupFillOracleChecks.cs`: față de `6d8b34d0` apar aserțiunile #1314. Față de main, liniile `C(` diferă doar la F-08/F-09, unde pragul slab `disc > 0` / `discMatched > 0` este înlocuit cu `disc >= minDiscriminating` și `discMatched >= minDiscriminating`, `minDiscriminating = 19` (linia 182). F-09 păstrează `rejectReasonDiffs == 0` (linia 216) și adaugă garda de breaker neutru.
- Prezență pe head, identică cu main: F-11, F-11b, F-11c, F-11d, F-12, F-13, F-13b, F-16, F-16b.
- `CtraderParityUnexecutedActiveCloseChecks.cs`: liniile de aserțiune sunt identice cu `6d8b34d0`; față de main nu s-a șters nicio linie de aserțiune. Liniile schimbate sunt semnături de harness (#1314: broker history, pending).
- Checks locale pe head: build Release 0 warning, `Mxm.Checks` rc=0, **PASS 18761**. Main local: PASS 18748.

## 3. MU1
T2-33 (`Wave1aCrossAuthorityChecks.cs`, adăugat în deltă): 8 cicluri identice, `HacLowerBound == TripLevel` și netripped; `Math.BitDecrement(TripLevel)` tripped. Comparația este strictă.
Mutant MU1 refăcut: `lower < TripLevel` → `lower <= TripLevel` în `NativeContinuousRiskAllocator.cs`. Build rc=0, checks rc=134, excepție: `WAVE1A2-T2-33`. **MU1 KILLED.**

## 4. (a) Cloud held-entry skip
Față de main, `CleanSlateCloudStatelessAdapter.cs` înlocuiește `HasHeldEntryIntentForSymbol` (orice held pe simbol) cu `HasHeldEntryIntentForSymbolFromEarlierDecision` (liniile ~444–453): `dOpen != decisionTimeUtcMs`. Apel la linia 2010.
Replay, neschimbat de la `6d8b34d0`: `CleanSlateReplayRunner.cs:860` apelează `HasHeldEntryForSymbolFromEarlierDecision`, definit la `:1001-1003` cu `h.DecisionOpenMs != decisionTimeUtcMs`. Aceeași regulă. Paritate de regulă: DA.
Invariant #1314 M-2: liniile `gateMargins` din Cloud nu sunt modificate față de main. Committed rămâne open (`:1917`) + pending (`:1925`) + marja admisă pe close, inclusiv held (`:2310`). Delta de skip nu scoate held sau pending din committed.
- Mutant „skip pe toate held”: condiția înlocuită cu `dOpen != long.MinValue`. checks rc=134, prima excepție `CPR9-6` (aborted=1, abortedEmitted=1). **KILLED.**
- Mutant „fără skip”: `if (false)` nu compilează (CS0162). Varianta echivalentă `timestampUtcMs == long.MinValue && …` compilează, checks rc=0, PASS 18761, parity mismatches=0. **SUPRAVIEȚUIEȘTE.** Rezervă minoră de acoperire: suita nu omoară absența skip-ului pe held din decizii anterioare. Codul head aplică totuși aceeași regulă ca Replay. Nu redeschid M.

## 5. (b) Relaxarea T2-31
T2-31: `cb.Tripped` a devenit `(cb.Tripped || minVolR > 0)`, păstrând `SameBreaker`, decisionMismatchTs=0, looser=0, halts=0.
T2-32 rămâne strict: `minVolR > 0 && DecisionMismatches == 0 && CloudLooserCount == 0`. Pe head: `replayAdmitBreakerMinVolume=3 decisionMismatchTs=0 cloudLooser=0`. Trip-ul efectiv pe calea de producție este încă cerut de T2-32.
`NativeContinuousRiskAllocator.cs` este identic între `6d8b34d0` și `19df6448` (diff 0). `TripLevel = -0.02`, condiția `lower < TripLevel`, `MinimumCycles = 8` neschimbate. Pragul de trip nu s-a relaxat.

Martor SINTETIC, aceeași fixture IA-CP-I2, Replay, pas cu pas:
- `6d8b34d0`: 34 cicluri, 15 intrări distincte, maxDD 0.101267, equity final 998.75, tripped 113, două episoade (4 pași, apoi de la 2203200000 până la final, 109 pași), lower final -0.2076.
- `19df6448`: 74 cicluri, 21 intrări distincte, maxDD 0.108532, equity final 1010.64, tripped 29, două episoade (4 pași, apoi 25 pași de la 2426400000, recuperare înainte de 2516400000), lower final +0.0931.
- Equity-ul celor două rulări diverge de la ts 2059200000. Nu este aceeași cale.
- Ipoteza „mai puține poziții admise → DD mai mic → mai puține trip-uri” **nu se confirmă**: pe head sunt mai multe cicluri, mai multe intrări și un maxDD ușor mai mare. Scăderea 113 → 29 vine din altă serie NET/σ: al doilea episod este scurt și breaker-ul revine, în timp ce pe `6d8b34d0` rămânea tripped. Onset-urile rămân 2/2, Replay = Cloud, mismatches=0.
- Nu am observat o reacție mai slabă a aceleiași funcții la același input: funcția este byte-identică. Relaxarea T2-31 este o relaxare a aserțiunii pe starea finală, compensată de T2-32, nu o slăbire a breaker-ului.

Rezervă: recalculul offline al lower-bound din seria finală de cicluri reproduce exact cele 113 stări de pe `6d8b34d0`, dar pe head reproduce doar 4 pași tripped și diferă ușor de lower-ul logat (ex. la 2426400000 logat -0.02124 tripped, recalculat -0.01940). Seria finală `FamilyBreakerCycles` coincide cu `ClosedCycles`. Cauza diferenței nu a fost izolată. Concluzia de prag se sprijină pe identitatea sursei allocator, nu pe acest recalcul.

## 6. CI 53084483983
Run pe head `19df6448`, conclusion failure, 05:49:20–06:01:50 EET. Job `verify` failure.
Pașii de build, Mxm.Checks, lint D1, expq1 diff lint: success.
Singurul pas eșuat de teste: `research.test_exp_warmup_prefix`, **Ran 92, FAILED (failures=21)**. 20 sunt `HEAD_SOURCES_AUDIT_CITATION_MISSING` pe `NativeContinuousRiskAllocator.cs`; al 21-lea, `test_disk_only_baseline_rewrite_killed`, eșuează pentru că excepția primită este tot `HEAD_SOURCES_AUDIT_CITATION_MISSING` pe același fișier, nu `DISK_ONLY_BASELINE_REWRITTEN`. Toate cele 21 sunt citarea m-3 lipsă pe allocator.
Pasul „Preserve actual native framework identity” este failure doar pentru că upload-ul de artefact este sărit după eșecul anterior; nu este un eșec independent de conținut.
Zone interzise: `docs/OWNER_SPEC.md` blob `2306b83383c559279b079d126e54dcf8478a2020` identic main/PR. Diff 0 pe `.github`, `docs`, `research/guard.py`.

## Rezerve neblocante
- m-a: mutantul Cloud fără skip pe held supraviețuiește (PASS 18761). Acoperire, nu divergență demonstrată.
- m-b: recalculul offline al seriei finale nu reproduce lower-ul logat pe head. Neizolat.
- m-c: explicația „mai puține admiteri” pentru 113 → 29 este infirmată pe fixture; mecanismul observat este altă serie de cicluri, cu prag neschimbat.

## Ce NU am verificat
- Nu am rulat date economice reale. Status economic UNDEMONSTRATED.
- Nu am izolat de ce recalculul offline diferă de lower-ul logat pe head.
- Nu am construit un martor Cloud care să aibă held dintr-o decizie anterioară și să arate că mutantul fără skip schimbă deciziile.
- Nu am re-rulat martorii F1, MU2, MU5, MU6 din auditul anterior; delta nu modifică allocator-ul și nu am reluat ce era confirmat.
- Nu am verificat cTrader Cloud, LIVE sau DEMO.

## Citare m-3
Linia exactă de citare se calculează pe fișierul livrat și este comunicată împreună cu sha256-ul lui; nu este inclusă aici, ca să nu depindă de propriul hash.

Allocator legat: `src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs` sha256 `bad99455536c140020a5cbf56d2218be17021484026d271e9195def83a6eef59`.
