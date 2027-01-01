# Delta R1 – job de custodie pentru agregate (PR #1316) @ 6daaa654

Stare: DRAFT. Nu s-a făcut niciun dispatch și nu există date reale. **Valoarea economică este NEDEMONSTRATĂ.** BRUT, costurile și NET nu există încă; când vor exista, se raportează separat.

## 1. Regula E2E sintetică (DIRECTOR, obligatorie)
- Fișiere noi: research/test_r1_signal_e2e.py (clasa EndToEndSyntheticTests) și jobul CI `r1_e2e_synthetic` din verify.yml. Jobul are o matrice cu test_e2e_w0, test_e2e_final și test_e2e_rejects_broken_acceptance, timeout de 75 min.
- Traseul este identic cu cel real:
  - `CLI.main([... "evaluate" ...])`, adică același entrypoint ca `python -m research.r1_signal_aggregates evaluate`;
  - pinurile prereg/config se verifică pe fișierele QUANT REALE comise;
  - Loader rulează peste linii CSV în format de custodie, pentru toate cele **38 de simboluri**, cu rânduri OOS santinelă care sunt eliminate la încărcare;
  - pipeline complet: engine, S5, determinism, validare, leak guard, acceptanță;
  - se scriu public/r1_signal_aggregates.json și r1_receipt.json;
  - apoi rulează **blocul shell R1 al workflow-ului, extras textual din YAML la momentul testului**: revision.txt, SHA256SUMS, `check-tree` și ștergerea arborelui la eșec.
- Se substituie doar I/O-ul de custodie (declarat):
  - descărcarea/decriptarea și digest-urile inputurilor;
  - cele două manifeste;
  - agregarea S1 tick→H1 și paritatea .NET;
  - aserțiunea fără rețea;
  - B = 40 și 300 de permutări în loc de valorile de producție. Este doar o reducere de timp de rulare; codul este același.
- Control negativ pe același traseu: valul A4-2 dă exit 20, workflow status ≠ 0 și **niciun** arbore VALID.

### Rezultate pe fiecare verificare de acceptanță (local, 38 de simboluri sintetice)
| verificare | W0 | FINAL |
|---|---|---|
| a1H9MirrorNegation | true | true |
| a1SePowerPublished | true | true |
| a1VerdictInputsDisjoint | true | true |
| bhInterimNoVerdict | true | true |
| catalogSeparate | true | true |
| configShaMatch | true | true |
| configsAll | true | true |
| contaminatedDisjointOnly | true | true |
| controlsPass | true | true |
| determinismPass | true | true |
| folds10 | true | true |
| gitHeadRecorded | true | true |
| inputPinsVerified | true | true |
| leakGuardPass | true | true |
| oosRunAbsent | true | true |
| oosZero | true | true |
| pendingNeverUnknown | true | true |
| preregShaMatch | true | true |
| runtimeWithinLimit | true | true |
| s5LookbackOnly | true | true |
| sizeWithinLimit | true | true |
| wavesFixed | true | true |

W0: evaluate exit 0, status workflow 0, arbore = LG.TREE_FILES, 104 configRecords, runKind INTERIM (591 s).
FINAL: evaluate exit 0, status workflow 0, runKind FINAL, m = 104, toate cele 4 valuri (800 s).

**Bug real găsit de regula E2E:** prima rulare FINAL a ieșit cu **exit 16 MXM_R1_LEAK_ARRAY_TOO_LONG**. Plafonul generic MAX_LIST = 2052 se aplica și pe cellRecords, care la 38 de simboluri × id-urile de nivel fold din FINAL depășește 2052. Testele anterioare pe 12 simboluri nu îl prindeau. Corecția (fbd8fc46): listele top-level foldRecords/cellRecords sunt limitate de regula exactă RECORD_COUNT (folds_max / cells_max); toate celelalte liste păstrează MAX_LIST. Testul ListBoundTests și mutanții ML1/ML2 acoperă corecția.

## 2. Mutanți
- Pe codul de la dad69f81 (identic pentru fișierele R1 cu 6daaa654): **105/105 KILLED prin assertion**. Nu există supraviețuitori.
- Harness-ul a rulat cu --jsonl, în felii de cel mult 10, cu push după fiecare felie. Fișierul este research/audit/r1_signal/mutation-dad69f81.jsonl.
- Rularea intermediară la b3746de8 a dat 98/103 KILLED:
  - MD7, MK1, MK4 și MK16 au supraviețuit;
  - MK13 a dat doar ERROR_ONLY.
- Cauza: testele nu conțineau cazul-limită (ferestre/praguri dependente de panelul sintetic) sau regula era mascată de o regulă mai generală (MK16 în INTERIM).
- Am adăugat research/test_r1_signal_hardening.py, cu intrări controlate:
  - pragul H18 0,70;
  - orientarea inside-bar H20;
  - ținta H14 care trebuie să se închidă în fereastră;
  - CONF niciodată pentru o familie contaminată într-un final de catalog;
  - poarta de val înaintea oricărui calcul.
- Rezultat: cei 5 sunt acum KILLED.
- Cele 26 de rezultate înregistrate la c5e32a42 și fișierul parțial de la b3746de8 sunt înlocuite de această rulare.

## 3. Pinuri față de main
Toate cele 12 fișiere pinuite (prereg bază/A1/A2/A3/A4, config bază/A1/A2/A3/A4, SCHEMA.md, manifestul R1) sunt **identice** la 71ddd170, origin/main c58707a3 și head. Main a fost adus prin merge normal: #1320 94c166df, #1310 71de63f6, #1314, #1319, #1312. Nu s-a făcut rebase și nici force-push.

## 4. Scop livrat
- W0, A2-1 (H11/H12/H14 pe fereastra disjunctă), A2-2 (H10 EWMA/HAR walk-forward, H13), A2-3, FINAL (un singur BH, m = 104, q = 0,10).
- Catalogul A4 este un strat separat cu 25 de id-uri, BH-ul lor nu intră în m = 104:
  - A4-1 (H18–H21) și A4-4 (H23–H26) sunt implementate;
  - DISJ pentru familiile contaminate, DISC pentru H20/H21;
  - CONF se calculează doar pentru supraviețuitorii necontaminați și doar în finalul de catalog;
  - OOS nu este folosit niciodată.

## 5. Deviații și rezerve deschise
1. H16 are statusul PENDING_AUTHENTIC_COST_INPUT, cu p = 1. Agregatele R0 de la #1310 (acum în main) nu sunt încă un input al jobului R1.
2. Semnalul constant dă NOT_TESTABLE_CONSTANT_SIGNAL, cu p = 1: H13.RAN.EU, iar H20.GAPFILL pe datele sintetice.
3. **A4-2 (H17) și A4-3 (H22) dau exit 20, adică limită de capabilitate a jobului, nu verdict despre date.** H17 ar cere un port Python al politicii de ieșire din Mxm.Core, ceea ce ar încălca regula autorității economice unice fără reconciliere. De aceea **finalul de catalog (CONF/outcome) nu este încă atins.**
4. lb95NetMonetizable rămâne None (comisionul este PENDING). Stage 2 nu poate da PASS.
5. R4: netBps nu este un NET complet.
6. H15 are statusul PENDING_BROKER_COLLECTION, cu p = 1.
7. Parametrii E2E (B = 40, 300 de permutări) sunt doar pentru durata rulării.
