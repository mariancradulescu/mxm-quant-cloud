# Harness replay E513 — ieșire de scenariu vs traiectorie gestionată vs PRODUCTION_LIKE

- Autor: MXM QUANT RESEARCHER · 2026-12-29 (ora Europe/Bucharest)
- Stare: **PREGĂTIT, NERULAT PE DATE REALE.** Testat numai pe date sintetice (--selftest) și pe verificarea de hash cu fișiere sintetice.
- Preregistrare: team/quant-e513-replay-prereg.md, versiunea v6 (v5 21e92af7 + amendamentul A5).
- Motor monetar: primitivele src/Mxm.Core (NativeExecutableEconomics.ClosedPriceMoney, EstimateNetOrUnknown, NativeFundedLedger.Fee, NativeJointPathOpportunity.Resolve). AssemblyName Mxm.Replay este necesar pentru accesul la membrii internal (InternalsVisibleTo("Mxm.Replay")). Nu se modifică src/Mxm.Replay, src/Mxm.Cloud sau src/Mxm.Core.
- Deciziile gestionate sunt cele ale AnnualMonetaryBook (research). Rezultatul nu califică produsul. **Niciun verdict KILL.**

## Fișiere
| Fișier | Rol |
|---|---|
| E513Replay.csproj | proiect; referă src/Mxm.Core prin proprietatea MXM_CORE_CSPROJ |
| build.sh | compilare |
| Program.cs | CLI, verificarea celor 8 hash-uri + binding, proveniență în output |
| Engine.cs | brațele MANAGED, SCENARIO, PRODUCTION_LIKE și valuarea Mxm.Core |
| Analysis.cs | grupuri, Δ, R, bootstrap (seed 513, 10 000), placebo, reconciliere, verdict §5 |
| SelfTest.cs | teste sintetice |
| MANIFEST.sha256 | sha256 ale fișierelor de mai sus |

## Compilare
```bash
bash build.sh <checkout_repo_mxm_quant_cloud> <dir_publish>
# exemplu în jobul de custodie:
bash build.sh "$GITHUB_WORKSPACE" "$RUNNER_TEMP/e513-publish"
```
<checkout_repo> trebuie să conțină src/Mxm.Core/Mxm.Core.csproj la commit-ul folosit de job (main c2fdf9ff sau cel fixat în PR). SDK: .NET 10 (/workspace/tools/dotnet pe box).

## Comenzi
1. Teste sintetice (nu ating intrări reale):
```bash
dotnet <dir_publish>/Mxm.Replay.dll --selftest
```
2. Verificarea intrărilor, înainte de orice rulare:
```bash
dotnet <dir_publish>/Mxm.Replay.dll --verify-inputs --inputs <DIR_INTRARI_JOB> --binding <input-binding.json>
```
3. Rularea (numai în jobul de custodie COORDINATOR, profil annual_e513_replay, după deblocarea DIRECTOR):
```bash
dotnet <dir_publish>/Mxm.Replay.dll --run \
  --inputs <DIR_INTRARI_JOB> \
  --binding <DIR_INTRARI_JOB>/input-binding.json \
  --replay-input <DIR_LUCRU_JOB>/e513-replay-input.json \
  --out <DIR_ARTEFACT_JOB> \
  --prereg <cale>/quant-e513-replay-prereg.md \
  --manifest <cale>/MANIFEST.sha256
```

Coduri de ieșire: 0 OK; 1 selftest eșuat; 3 STOP (hash intrare/binding nepotrivit sau fișier lipsă); 4 INVALID (rezultat neinterpretabil sau eroare); 64 argumente greșite.

## Intrări
- <DIR_INTRARI_JOB>: directorul în care jobul de custodie a restaurat cele 8 fișiere asamblate: terms.json, currency-graph.json, frozen.json, h1/source.json, m15.json, annual-ticks.bin.gz, coverage.json, cycle-bank.json.
- --binding: input-binding.json (blob 030ae7d0:evidence/annual-donor-consolidation/input-binding.json, sha256 4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89).
- Harness-ul verifică sha256 al binding-ului, conținutul AssembledFiles și sha256 al fiecăruia dintre cele 8 fișiere. 58be2840…d306 este hash-ul lui annual-ticks.bin.gz, nu al binding-ului. Orice nepotrivire ⇒ STOP, fără calcul.
- --replay-input: e513-replay-input.json, schema mxm.e513.replay-input.v1 (opțional, la nivel de rădăcină: SwapTimeUtcMinute, SwapTimeSource), **construit în interiorul jobului de custodie** de un extractor al COORDINATOR-ului din cele 8 intrări verificate și din evidența rulării 49748176630 (feedback, închideri, admissions, management). Extractorul nu face parte din acest harness; fidelitatea lui este în checklist.
- Nimic din <DIR_INTRARI_JOB> sau din --replay-input nu se copiază în output.

### Schema e513-replay-input.json
```json
{
  "Schema": "mxm.e513.replay-input.v1",
  "Cycles": [
    {
      "Id": "ANNUAL_PATH_CALIBRATED-P19401",
      "Symbol": "GBPUSD", "Side": -1, "Units": 1000.0,
      "RequestedAt": 0, "OpenedAt": 0, "ClosedAt": 0, "AuthorityEnd": 0,
      "Stop": 0.0, "MonetaryRiskStop": 0.0, "Target": 0.0, "TargetAllowed": true,
      "ForecastRevalEur": 0.0,
      "TerminalReason": "CURRENT_MONETARY_SOURCE_UNKNOWN",
      "ManagedFragments": [
        {"Units": 1000.0, "ClosedAt": 0, "GrossEur": 0.0, "SpreadEur": 0.0, "SlippageEur": 0.0,
         "ConversionEur": 0.0, "CommissionsEur": 0.0, "FinancingEur": 0.0, "NetEur": 0.0,
         "CompletesRoundTrip": true, "Reason": "..."}
      ],
      "EntryQuote": {"At": 0, "Bid": 0.0, "Ask": 0.0, "EurCredit": 0.0, "EurDebit": 0.0,
                     "FeePerUnit": 0.0, "FeeFloor": 0.0, "SlippagePerSide": 0.0, "FxValid": true},
      "EntryPrice": null,
      "Quotes": [ {"At": 0, "Bid": 0.0, "Ask": 0.0, "FxValid": true} ],
      "M15": [ {"OpenAt": 0, "CloseAt": 0, "BidOpen": 0.0, "BidHigh": 0.0, "BidLow": 0.0, "BidClose": 0.0,
                "AskOpen": 0.0, "AskHigh": 0.0, "AskLow": 0.0, "AskClose": 0.0} ],
      "H1": [ "aceeași structură ca M15" ],
      "UnknownSourceEvents": [], "EconomicCloseEvents": [],
      "GlobalProtectionAt": null,
      "MinVolumeUnits": 1000.0, "VolumeStepUnits": 1000.0
    }
  ]
}
```
Cerințe pentru extractor:
- exact 41 de cicluri, OpenedAt < 2024-10-16T00:00:00Z;
- TerminalReason = motivul fragmentului CompletesRoundTrip din evidență. Dacă evidența folosește MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE, extractorul îl mapează la ECONOMIC_CONTINUATION și declară maparea;
- Stop, MonetaryRiskStop, Target, TargetAllowed: operanzii ex-ante ai ofertei, aceiași folosiți de PathDistribution / Resolve. Acești operanzi nu apar în evidența publică admissions; se extrag în custodie;
- Quotes: cotațiile executabile ale simbolului de la OpenedAt până cel puțin la ieșirea contrafactuală cea mai târzie (inclusiv după ClosedAt gestionat), cu FX EUR (EurCredit/EurDebit), comision și slippage declarate; FxValid=false când ruta FX/comision lipsește;
- M15: bare bid construite din tick-urile reale (sau din m15.json), regula de construcție declarată;
- H1: bare H1 închise, pentru HORIZON_EXIT;
- EntryPrice: prețul real de fill dacă diferă de EntryPrice(EntryQuote); altfel null;
- ManagedFragments: toate fragmentele de închidere din evidență, cu componentele BRUT/costuri/swap;
- toate momentele < 2025-10-01T00:00:00Z.

## Brațe
- **MANAGED**: suma fragmentelor din evidență. Control de reproducere: BRUT 17,025785; costuri 9,758737; swap 0; NET 7,267048 (1e−6).
- **SCENARIO (primar)**: NativeJointPathOpportunity.Resolve pe barele M15 reale dintre fill și AuthorityEnd, cu spread-ul de intrare, stop, stop monetar, țintă și TargetAllowed. Regula primară este conservatoare, **stop-first**: dacă STOP și TARGET sunt atinse în aceeași bară M15, bara este ambiguă și se atribuie STOP (Resolve, Ambiguous=true). STOP/TARGET se valuează la **nivelul de ieșire** returnat de Resolve (spațiul bid), ca în JointPathOpportunity.PathDistribution; spread-ul, FX-ul, comisionul și slippage-ul vin din prima cotație validă ≥ începutul barei de ieșire. TERMINAL: valuare la prima cotație validă ≥ AuthorityEnd, altfel ultima validă ≤ AuthorityEnd. Gestiunea realizată este dezactivată.
- **Sensibilitate target-first (A3, în afara H0)**: pe barele ambigue se atribuie TARGET, la nivelul țintei. Se raportează separat.
- **PRODUCTION_LIKE (secundar, descriptiv)** — etichetă: **„limită inferioară de fidelitate, nu replică CleanSlate”**. Reguli: sursă necunoscută / FX invalid ⇒ HOLD; stop pe cotație (long bid, short ask); HORIZON_EXIT după prima bară H1 închisă de la intrare; fără ieșire pe țintă; FLOOR_GUARD doar la GlobalProtectionAt pentru G_PROT; decontare la prima cotație validă de la decizie. Fără gestiune activă aproximată.
- **Rollover (A3)**: pentru fiecare ID și fiecare braț contrafactual, se verifică dacă intervalul (min(închidere gestionată, ieșire contrafactuală), max(...)] conține un rollover. Ora implicită: **22:00 UTC** (SwapTimeUtcMinute=1320), sursa: docs/CMR1_AUTHENTIC_PUBLIC_RECEIPT_20261111.json L29 și docs/ESD1_AUTHENTIC_PUBLIC_RECEIPT_20261112.json L958 @c2fdf9ff. Dacă replay-input conține SwapTimeUtcMinute (din terms.json, în custodie), se folosește acea valoare și SwapTimeSource. Rollover-ul se consideră zilnic, inclusiv în weekend (conservator). ID-urile care trec de rollover sunt marcate SWAP_UNRESOLVED, iar Δ lor este raportat ca „fără swap, SWAP_UNRESOLVED”. Swap-ul contrafactual rămâne 0 în calcul, dar nu este presupus 0 în tăcere.

## Output: <DIR_ARTEFACT_JOB>/e513-replay-result.json
Conține numai agregate și rezultate per ID:
- status (OK / INVALID), invalidReasons, verdictPrimary;
- primary: n, ΣΔ, decalaj, R, prag 29,685984, IC bootstrap pe cicluri și pe clustere (ora cererii);
- placebo: cele 6 ID-uri, Δ per ID, ΣΔ, pass;
- reconciliation: BRUT/costuri/swap/NET gestionat vs referință, reziduuri de identitate per braț;
- groups: G_UNK, G_UNK_STALE, G_UNK_FX, G_ECO, G_TGT, G_PROT, ALL;
- productionLikeSecondaryDescriptive, cu label «limită inferioară de fidelitate, nu replică CleanSlate»;
- intrabarAmbiguity: numărul de cicluri ambigue, lista ID-urilor, ΣΔ și R pentru stop-first și target-first;
- rollover: ora UTC folosită, sursa, numărul și lista ID-urilor SWAP_UNRESOLVED, ΣΔ și R cu și fără ele;
- perId include și deltaSwapNote, swapUnresolved, intrabarAmbiguous, deltaTargetFirst;
- perId: id, grup, Δ, motive de ieșire, momente, BRUT/spread/comision/slippage/conversie/swap/NET pe fiecare braț, Δ_prod, decalaj_prod;
- provenance: sha256 preregistrare, sha256 MANIFEST.sha256, sha256 replay-input, hash-urile celor 8 intrări + binding, seed, toleranță, cutoff.

Fără tick-uri, fără cotații, fără plaintext de intrare. Evenimentele PRODUCTION_LIKE per ID sunt limitate la 200 și conțin doar motiv și moment.

## Fidelitate — limite declarate
1. Extractorul e513-replay-input.json nu este livrat aici; rezultatul depinde de el.
2. SCENARIO pe M15: ordinea stop/țintă în aceeași bară urmează regula conservatoare stop-first din Resolve. A3 cere raportarea numărului de cicluri ambigue, a ID-urilor și a sensibilității target-first.
3. STOP/TARGET se valuează la nivelul de ieșire Resolve (A3), nu la cotația barei. Gap-through la open-ul barei este inclus în nivelul returnat de Resolve pentru STOP.
4. Swap contrafactual = 0 în calcul; ID-urile al căror interval trece de rollover sunt marcate SWAP_UNRESOLVED și raportate separat (A3).
5. PRODUCTION_LIKE este „limită inferioară de fidelitate, nu replică CleanSlate”: nu reproduce SIGNAL_REVERSAL, EDGE_DEGRADATION, OPPORTUNITY_ROTATION, PARTIAL_ACTIVE_REDUCE, EMERGENCY_VOLATILITY_CLOSE și nu le aproximează.
6. Protecțiile globale de portofoliu nu sunt resimulate; se folosește doar evenimentul înregistrat pentru G_PROT.
7. Contrafactual per ciclu, nu resimulare de portofoliu.


## Protecția globală în brațul SCENARIO (m4, amendament A5, prereg §2)
- Câmp nou, opțional la nivel de rădăcină în e513-replay-input.json: GlobalProtectionEvents.
  - Tip: listă de obiecte {At: long (ms UTC), Reason: string, ThresholdPct: decimal sau null, DrawdownPct: decimal sau null}.
  - Semantică: toate evenimentele de protecție globală de portofoliu din rularea 49748176630 (FLOOR_GUARD sau protecția DD globală care a închis G_PROT, PROJECTED_GLOBAL_HELD_PENDING_PROTECTION), în fereastra cohortei, de la primul OpenedAt până la ultima ieșire contrafactuală.
  - Lista goală [] înseamnă că extractorul declară că nu a existat niciun eveniment. Câmpul absent (null) înseamnă că informația nu este disponibilă.
- Marcaj per ID, perId[].globalProtectionWouldClose: status, wouldClose, at, reason, thresholdPct, drawdownPct.
  - wouldClose = true dacă există un eveniment cu OpenedAt < At <= ieșirea SCENARIO stop-first.
- Bloc globalProtection: status, numărul de evenimente, numărul de cicluri marcate, ID-urile marcate cu momentul și pragul, ΣΔ și R pe G_UNK ∪ G_ECO cu și fără ciclurile marcate.
  - Sensibilitate în afara H0. NET-ul SCENARIO nu este modificat, iar criteriul H0 rămâne neschimbat.
- Fail-closed explicit: dacă GlobalProtectionEvents lipsește, status = GLOBAL_PROTECTION_MARK_UNAVAILABLE, iar wouldClose = null pentru fiecare ID. Nu se face marcaj tăcut și nu se deduce din GlobalProtectionAt per ciclu.
- GlobalProtectionAt (per ciclu) rămâne folosit doar de PRODUCTION_LIKE, pentru G_PROT.


## Comisionul pe latura sell (m5, amendament A6, review PR #1304 minor m5)
- Preregistrarea aplicabilă după acest amendament: v7 (v6 8686c355 + A6).
- Constatare m5: extractorul mapează FeePerUnit = ExitFeePerUnit, iar harness-ul m4 nu transmitea SellFeePerUnit. În Mxm.Core, NativeFundedLedger.Fee (NativeFundedLedger.cs L153–154) aplică pe latura sell (executionSide < 0) SellFeePerUnit ?? ExitFeePerUnit, iar pe latura buy ExitFeePerUnit. Floor-ul ExitFeeFloor se aplică pe ambele laturi.
- Câmp nou, opțional, pe fiecare cotație (EntryQuote și Quotes[]) din e513-replay-input.json: SellFeePerUnit (decimal sau null).
  - Absent sau null: fallback ExitFeePerUnit (= FeePerUnit), identic cu Core. Un input vechi, fără câmp, dă exact rezultatele harness-ului m4 (manifest 4e6d4193). Self-testul verifică acest lucru prin hash pe o cohortă sintetică de 24 de cicluri, cu și fără GlobalProtectionEvents, după eliminarea blocului nou sellFeeInput.
  - SellFeePerUnit < 0: cotația este invalidă, ca în LedgerQuote.HasExecutableMonetaryOperands (NativeFundedLedger.cs L20). Zero este valid.
- Transmitere: Engine.ToLedger copiază SellFeePerUnit în LedgerQuote, deci NativeFundedLedger.Fee îl folosește direct. Copia lq din SCENARIO (STOP/TARGET la nivelul de ieșire) păstrează SellFeePerUnit al cotației de referință.
- Execuții afectate: ieșirea unui long și intrarea unui short.
- Bloc nou în output, sellFeeInput (telemetrie de input, nu modifică NET-ul, verdictul primar sau H0):
  - sellFeeInput = PRESENT sau ABSENT; status; quotesTotal; quotesWithSellFeePresent; quotesWithNegativeSellFee;
  - affectedIds: pentru fiecare ciclu, sellLeg (LONG_EXIT sau SHORT_ENTRY), pentru short prezența și valoarea SellFeePerUnit la intrare, iar pentru long, pe fiecare braț contrafactual (SCENARIO stop-first, SCENARIO target-first, PRODUCTION_LIKE), cotatia de ieșire folosită și dacă aceasta poartă SellFeePerUnit.
- Dacă extractorul COORDINATOR nu emite SellFeePerUnit, rezultatul rămâne cel m4, iar blocul raportează ABSENT. Diferențele numărate de sellFeeDiffersFromExitFee în job rămân de verificat în custodie.
