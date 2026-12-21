# MXM · Registrul independent de cercetare și verificare

**21 decembrie 2026 · Ediția 7 · Calificare economică UNDEMONSTRATED**

Ramură documentară `audit/independent-research`. Referință analizată [main 0e85f67](https://github.com/mariancradulescu/mxm-quant-cloud/tree/0e85f67dcac2513d96cd452a557066eab8f87c34). [Registrul istoric separat](https://github.com/mariancradulescu/mxm-quant-cloud/blob/64421d16f39ec78e3a6532be931debbf0c972212/AUDIT_REGISTER.md) rămâne nemodificat. [Specificație](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/docs/OWNER_SPEC.md). Acest document nu autorizează reluarea execuției, ordine, colectări sau activări. Conține numai o sinteză tehnică publicabilă.

## Cum se reconciliază o schimbare

La o reluare autorizată separat se compară SHA curent cu baza fiecărei probe. O constatare verificată poate avea remedierea încă deschisă. Fiecare schimbare se adaugă în jurnal cu ID stabil, autor al verificării, dată, SHA implementare, test înainte și după, rulare, rezultat, efecte secundare și următoarea probă. Rezultatele divergente se păstrează împreună. Închiderea tehnică și calificarea economică se consemnează separat. Nu se includ date de cont, cotații brute, registre individuale, chei sau conversații.

| ID | Stare la baza analizată | Ce rămâne de demonstrat |
|---|---|---|
| G01–G02 | Registrele și aprobările inginerești nu stabilesc rezultatul economic | Legarea fiecărei schimbări de comparator și rezultat |
| G03 | Continuitatea lucrului local nepublicat nu poate fi certificată din GitHub | Reconciliere cu artefactele disponibile la reluarea autorizată |
| G04–G05 | Conservare permanentă neconfirmată pentru cinci colectări, recuperare selectivă a patrimoniului | Prioritate înainte de expirările din martie 2027. Verificarea restaurării și inventarul funcțional #440, #1235–1237, #1239, #1246–1247 |
| R01–R03 | Posibilă rezervare dublă de marjă suborară, filtru preliminar cu stop maxim, volum minim impus de protecție | Două admiteri simultane, marjă unică, volume înainte și după fiecare limită |
| R04, E29 | Statistica comună folosește fragmentul final. Fereastra de 56 de zile se dezactivează sub opt închideri | Comparație pe poziția consolidată și riscul inițial, inclusiv închideri simultane |
| R05–R06 | Tarife istorice necertificate și risc de NAV eronat la fluxuri | Validitate temporală și teste cu floating anterior pozitiv, negativ și indisponibil |
| R07–R08 | Cazuri sintetice B3 și colector reproduse anterior | Reconciliere stop, spread, ora M5, contract_specs_captured și completedChunks |
| E01–E03 | C1 Shadow și execuția au populații, ponderi și ceasuri diferite | Legătură pe ID până la NET monetar, inclusiv respingeri, costuri și influență indirectă |
| E04–E05 | #1275 consolidează reducerile în fitness. Remediere parțială | Recalculare C2, concordanța între fitness, învățare, protecție și export |
| E06–E08, E18–E20 | Ieșiri dominate de orizont. Reducerea este imposibilă la lot minim. Capturarea nu folosește maximul anterior | Comparație HOLD/CLOSE pe poziții indivizibile și REDUCE unde este legal. Măsurare în EUR, risc și timp |
| E09–E10, E21 | Extinderea universului modifică simultan informația și competiția pentru capital | Separarea universului informativ de cel monetar, aport marginal pe sesiuni și instrumente |
| E11–E13 | Istoric efectiv insuficient, independență OOS și paritate Cloud nedemonstrate | Minimum 12 luni efective, expuneri istorice, reconstrucție stateless și comparație eveniment cu eveniment |
| E14–E17 | Semnale de management filtrate prin eligibilitatea intrării. Regula de degradare este precedată de inversare pe traseul studiat | Test integral semnal opus pe același orizont, scoruri comparabile, motiv final, populație Shadow selectată |
| E22–E25 | Toate cele 24 de serii distincte au mai puține cicluri în ultimele 12 săptămâni eligibile decât în primele 12 | Contoare săptămânale de la bare până la închidere. Se separă lipsa avantajului, capitalul și regimul |
| E26–E28 | Incompatibilitate matematică M15/H8 demonstrată, memoria depinde de fluxul de actualizări | Test de accesibilitate, control H4 comun și comparație prospectivă la aceeași durată a memoriei |
| E30–E32 | Verificare a ieșirilor și a raportului recompensă/risc, detalii mai jos | Probe pereche, costuri și execuție cauzală. Nicio remediere publicată aici |

## Probe de pornire

- [C1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740), [C2](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432), [C3 cu 17 instrumente](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468), [C3 cu 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267). Perioadele se suprapun. Nu sunt replicări independente.
- G04 · Rulările 50521069681, 50680886349, 50712200021, 50712703160 și 50712722422. Existența unei referințe nu dovedește restaurarea.
- R01 · În Program.cs, comparați subDecisionBook și subUsedMargin cu pendingMargin din alocator. Exemplu cu plafon 150, marjă 120 și rezervare 17,79. Sold unic 12,21 față de −5,58 la dublare.
- E14–E15 · [Autoritatea](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L303) exclude o pereche deja deschisă indiferent de sens. Managerul primește lista filtrată. În configurația executivă validă, reziduul negativ după minimum două bare implică inversarea care returnează prima. Testul izolat cu configurație implicită nu certifică traseul.
- E26 · [Motor intraday](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L1184). Din zero, N următor = exp(−1/400) × N + 1/(Hq), cu q evaluări/oră. La H=8, q=4 limita este 12,515632, sub pragul 20. Mai mult istoric nu o modifică. H8 pe M30 ajunge la 20 după 642 actualizări reușite. Efectul economic al unei modificări rămâne necunoscut.

## Ediția 6 · XIX-A și ECON-03 · Ce determină ieșirea

**E30 · P0 · Raport la intrare și țintă de profit.** OWNER_SPEC, liniile 47 și 111, cere comparația comună a stopului, țintei, volumului și managementului și exclude impunerea unui raport universal. [CausalUnitEconomicsGovernance](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalUnitEconomicsGovernance.cs#L428) cere ca avantajul NET estimat, normalizat la lot minim, împărțit la pierderea de stres WCL pentru acel lot, să fie cel puțin 0,015. Filtrele de bază suplimentare cer BRUT/cost de minimum 1,60 și NET de 2 bps, respectiv 2,00 și 3,5 bps sub protecție, cu ajustări posibile. În șase brațe C3 Trend, contoarele de refuz pentru NET/WCL sunt 44, 4, 4, 39, 4, 4, adică 99. Raportul filtrează intrări, fără a stabili distanța unui take-profit.

**E31 · P0 · Ieșiri efective.** [Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2632) fixează stopul la intrare, numără bare H1 și la scadență marchează ExitDueMs. La linia 2840 managerul sare peste poziția scadentă. La 1882 se execută ieșirea prin orizont înaintea procesării listei de închideri active. [Managerul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L140) include inversare, degradare, rotație, reducere și protecție de volatilitate. În traseul C3 studiat nu am identificat TP la multiplu R sau trailing stop bazat pe maximul profitului. Constatarea este limitată la acest evaluator. Din 952 poziții în simulări alternative, 858 HORIZON, 89 STOP, 4 FLOOR_GUARD și 1 închidere activă completă. Cele 88 reduceri sunt evenimente separate. Un model care estimează prețul la H nu estimează implicit probabilitatea atingerii țintei înaintea stopului.

**E32 · P1 · Teste de infirmare.** Notație recompensă/risc. Pentru +2R sau −1R brut, fără alte ieșiri, cu cost complet constant 0,1R și probabilitate p de câștig, media NET în R este 3p−1,1. Echilibrul cere 36,67%. La 55/154 folosit numai ca exemplu, media ar fi −0,02857R. Rata observată la altă politică nu prezice rata după schimbarea ieșirii. Nu se scad costuri de două ori.

Trei trasee artificiale în R înainte de costuri, cu stop −1R, atingere continuă și fără gap. Am calculat prima atingere pentru două ținte. Dacă nu se atinge o barieră, se ia valoarea finală.

| Traseu | La final | TP 1R | TP 2R |
|---|---:|---:|---:|
| 0 → 2,1 → 0,2 | 0,2 | 1 | 2 |
| 0 → 2,1 → 4 | 4 | 1 | 2 |
| 0 → 1,2 → −1 | −1 | 1 | −1 |

**Experiment propus, neexecutat pe datele individuale.** Se fixează înainte de evaluare aceleași intrări, volume, stopuri și protecții obligatorii. R inițial este pierderea planificată în EUR la stop cu execuție și costuri estimate, fixată la intrare. WCL de stres și pierderea realizată se raportează separat. Se compară controlul, TP NET 1R și 2R, un stop mobil care nu mărește riscul și HOLD/CLOSE pe valoarea continuării după costuri. Orizontul devine moment de reevaluare în ultimul braț. Dacă estimarea continuării nu este validă se aplică politica de siguranță predefinită. La volum minim nu se solicită REDUCE.

Se măsoară prima atingere pe BID pentru LONG și ASK pentru SHORT. Dacă stopul și ținta apar în aceeași bară, se folosește secvența tick autorizată disponibilă sau se raportează ambele limite, fără ordonare favorabilă presupusă. Se verifică separat goluri de preț, funding, cotații invalide, latență și coliziuni între motive. În Program.cs 1882 și 1887 verificările locale de validitate a cotației diferă. Este necesar un test de intrare invalidă înainte de atribuirea vreunui efect istoric.

Se raportează NET pe poziție consolidată, R, equity la intrare, profit restituit, marjă-ore, DD și HARD21. Apoi se repetă în portofoliul comun cu reinvestirea naturală și concurența pentru capital. Respingere dacă avantajul dispare după costuri, depinde de ordinea intrabar necunoscută sau nu se reproduce pe interval independent. Nicio optimizare a țintei pe perioada de calificare. Testele sintetice nu demonstrează randament istoric.

## Ediția 7 · Prima atingere, momentul avantajului și costul stopului

**E33 · P0 · Model de stres și preț executabil.** În [Program.cs, liniile 156–165](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L156), la LONG se ia minimul dintre stop minus rezervă și minimul BID M5, iar la SHORT maximul dintre stop plus rezervă și maximul ASK M5, pentru prețuri normale. Bara poate conține mișcări ulterioare declanșării. Aceasta este o ipoteză conservatoare, fără dovada unui fill real la extrem. [cTrader](https://help.ctrader.com/trading-with-ctrader/orders/) descrie închiderea prin stop loss la cel mai bun preț de piață disponibil. A se păstra scenariul de stres independent de reconstrucția execuției, fără slăbirea protecției DD.

Am însumat stopFillBeyondStopEur pentru cele șase brațe C3 Trend, alternative pe aceeași perioadă. La 89 de stopuri, dintre care două STOP_GAP, suma este 12,2043 EUR. Indicatorul reflectă distanța dintre stop și fill simulat, inclusă deja în preț. Nu se scade din NET încă o dată. Într-o sensibilitate pur contabilă NET + acest indicator, toate șase rămân negative, între −26,10 și −5,00 EUR. Această adunare nu reproduce cursul de conversie, comisioanele, capitalul și deciziile unui replay nou.

**E34 · P0 · Cost condiționat de stop aplicat candidatului.** [Program.cs 1922–1935](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1922) transmite depășirea pozitivă, pe simbol, către [CausalOnlineEdgeCalibrator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalOnlineEdgeCalibrator.cs#L188). Celelalte ieșiri din traseul inspectat nu adaugă zero în această statistică. La liniile 2293–2303 și 3113–3127, estimarea se adaugă integral costului candidatului. Nu am identificat în termen un factor explicit pentru probabilitatea de stop. O rezervă prudentă și o medie a costului tuturor tranzacțiilor au interpretări diferite.

Test sintetic cu spread constant 4 bps, prior 1 bp, greutate inițială 20, depreciere 0,96. Zece depășiri de 20 bps dau greutate W = (1−0,96¹⁰)/0,04 și estimare (20+20W)/(20+W) = 6,6099 bps. După încă 90 de închideri fără stop, aceeași estimare rămâne 6,6099 bps la spread neschimbat. Media empirică simplă pe cele 100 de cicluri este 2 bps. Diferența nu estimează eroarea istorică. În absența altor actualizări, efectul poate persista chiar dacă se schimbă regimul.

Prețul de stop influențează și BRUT folosit la calibrare, prin MID reconstruit din fill și spread. Se verifică dacă penalizarea BRUT și rezerva separată captează aceeași componentă în prognoză. Nu este demonstrată o dublă debitare în registrul monetar. Testul pereche păstrează constrângerile de stres și compară în mod observator costul actual, o medie cu zero la celelalte ieșiri și probabilitatea de stop înmulțită cu severitatea condiționată. Se condiționează pe instrument, sens, orizont, regim și politica de ieșire, cu reducere spre estimarea comună când suportul e mic. Se urmăresc eroarea costului estimat și modificările de admitere săptămânale.

**E35 · P1 · Experiment sintetic reproductibil.** În C3 distanța stopului este inițial 2 × sigma estimată pentru orizont, limitată la 0,15%–5% și aplicată la MID. În zona fără limitare, o țintă de două distanțe de stop reprezintă aproximativ patru sigma pe orizont înainte de costuri. Acest raport geometric nu oferă probabilitatea atingerii.

În test, R este exclusiv distanța inițială până la stop în unități de preț. 64 pași independenți de ±1/16 R, cost total fix 0,05R, stop −1R, fără gap. La probabilitate 0,5 deviația standard finală fără oprire este 0,5R. Pentru fiecare pas propagăm masa fiecărei stări (preț, maxim anterior) către cele două valori posibile, absorbim la prima barieră, iar restul la pasul 64. Stopul mobil se activează la +0,5R și urmărește maximul la 0,5R. În coloana de control se aplică numai stopul și finalul. Rezultate medii NET în R, fără eșantionare aleatoare.

| Probabilitate de urcare pe cele două jumătăți | Control | TP 0,5R | TP 1R | TP 2R | Mobil | TP 1R + mobil |
|---|---:|---:|---:|---:|---:|---:|
| 50% / 50% | −0,0500 | −0,0500 | −0,0500 | −0,0500 | −0,0500 | −0,0500 |
| 53% / 53% | 0,1891 | 0,1338 | 0,1827 | 0,1891 | 0,1844 | 0,1782 |
| 60% / 46% | 0,1905 | 0,2097 | 0,2064 | 0,1905 | 0,2085 | 0,2220 |
| 46% / 60% | 0,1797 | 0,0984 | 0,1692 | 0,1797 | 0,1752 | 0,1648 |

Ultimele două procese au aceeași distribuție finală înainte de oprire, verificată numeric la eroare maximă sub 3 × 10⁻¹⁷. Cu stop și lichidare la pasul 32, rezultatele sunt +0,3500R și −0,2097R. Acesta este un diagnostic al momentului avantajului, nu o propunere de ieșire universală. În cazul neutru TP 2R este atins în 0,00508% din masa traseelor. Proporția depinde de procesul ales și nu este o estimare pentru MXM.

**E36 · P1 · Criteriul experimental pentru ieșire.** La fiecare moment valid comparați valoarea lichidării imediate cu rezultatul incremental estimat al continuării, incluzând costurile viitoare, finanțarea, riscul și oportunitățile concurente. Nu taxați din nou costurile deja plătite. Învățarea trebuie să distingă probabilitățile primei atingeri a țintei, stopului și ale niciuneia până la H, plus valoarea reziduală pentru ultimul caz. În exemplul 60% / 46%, TP 0,5R ocupă în medie 38,06 pași față de 56,57 pentru TP 1R + mobil. Eficiența timpului poate inversa preferința numai dacă există alternative finanțabile după eliberarea capitalului. Se verifică în portofoliu, apoi independent pe date neutilizate la alegere.

Ipoteza de combinare a țintei cu stop mobil are și un reper teoretic în [Leung și Zhang, Optimal Trading with a Trailing Stop](https://arxiv.org/abs/1701.03960). Ipotezele de difuzie și optimizare din studiu nu validează rezultatele pe CFD, salturi de preț sau volume discrete. Fără serii individuale de execuție și cotații autorizate în clar, efectul istoric al schimbării ieșirilor rămâne necunoscut.

## Jurnal de reconciliere

| Ediție | Obiect | Rezultat | Pas rămas |
|---|---|---|---|
| 1–5 | G01–G05, R01–R08, E01–E29 | Sinteză inițială a verificărilor și limitelor | Reproducere pe revizia de lucru, fără a confunda testul izolat cu integrarea |
| 6 | E30–E32 | Inspecție statică, recalculări agregate și exemple sintetice | Replay pereche, apoi portofoliu și validare separată |
| 7 | E33–E36 | Costul stopului și prima atingere verificate pe cod, agregate și exemple sintetice | Replay cauzal și efectul asupra admiterii rămân deschise |

La această ediție nu s-a recompilat .NET și nu s-au deschis registrele individuale sigilate. Cele 38 de teste Python Track C au trecut la verificarea anterioară. Nicio schimbare de cod în această ediție.
