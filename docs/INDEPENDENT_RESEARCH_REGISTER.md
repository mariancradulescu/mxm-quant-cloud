# MXM · Registrul independent de cercetare și verificare

**22 decembrie 2026 · Ediția 23 · Calificare economică UNDEMONSTRATED**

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

## Ediția 8 · Poate calibrarea să oprească propria învățare?

**E37 · P0 · Contraexemplu reprodus în Python.** În [evaluatorul C1](https://github.com/mariancradulescu/mxm-quant-cloud/blob/9ad867441be85f19b0d5c82d0a282faa5d4ae83e/research/wave2eval/Program.cs#L2663) și [main](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L3116), ponderea estimării calibrate este min(1,W/10). [Calibratorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalOnlineEdgeCalibrator.cs#L263) are același blob ea5ac9dd08629e7abaa20a23e7fec52028bf7513 în ambele revizii. Formula este analizată pe calea orară. Admiterea suborară C3 folosește direct predicția brută în Program.cs 2296.

Test fără zgomot, aceeași cheie, încredere adaptor 1, predicție și rezultat BRUT identice de 30 bps, cost total fix 4 bps, fără protecție suplimentară. Toate rezultatele potențiale sunt +26 bps NET. Pentru n rezultate deja observate, W = (1−0,96ⁿ)/0,04 și a = W/(20+W). Varianța predicției este zero, deci coeficientul regresiei devine zero. Media regularizată este 30a și se înmulțește încă o dată cu a. După penalizare, estimarea internă este max(0, 30a² − 0,25√500/(20+W)). Aceasta se combină cu predicția brută conform ponderii de mai sus.

| Închideri observate | W | BRUT folosit, bps | NET estimat, bps |
|---:|---:|---:|---:|
| 0 | 0 | 30,000 | 26,000 |
| 5 | 4,616 | 16,535 | 12,535 |
| 10 | 8,379 | 6,889 | 2,889 |
| 11 | 9,044 | 5,325 | 1,325 |
| 12 | 9,682 | 3,862 | −0,138 |
| 13 | 10,295 | 3,280 | −0,720 |
| 30 | 17,654 | 6,446 | 2,446 |

Test de reacție cu 100 de propuneri succesive. Se actualizează numai dacă pragurile normale BRUT ≥ 1,6 × cost și NET ≥ 2 bps sunt trecute, apoi rezultatul este disponibil înaintea propunerii următoare. Nu se simulează celelalte filtre. La 4 bps cost, pragul BRUT este 6,4 bps. Trec 11 din 100, apoi starea rămâne fixă. Cu alternanță 29/31 bps și rezultate identice fiecărei prognoze trec 12 din 100. La costuri de 5, 6 și 8 bps, cazurile constante trec de 10, 9 și respectiv 7 ori, cele variabile de 11, 10 și 8 ori. Rândurile ulterioare opririi din tabel presupun alimentare exogenă. Chiar cu recuperarea ipotetică la 30 de observații, sistemul izolat nu poate ajunge singur acolo în acest test.

**E38 · P0 · Volumul și căile de recuperare.** În exemplul de la 11 observații, cu 84 EUR spațiu până la pragul de protecție, noțional minim ilustrativ de 100 EUR și sigma monetară 0,80 EUR pe lot minim, plafonul continuu al [alocatorului](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L645) exprimat în loturi minime este 1,6 × 84 × 0,013247 / (ln(20) × 0,80²) = 0,929. Sub un lot, înaintea celorlalte limite. După 12 rezultate furnizate din exterior, avantajul net devine negativ. Exemplu dimensional, fără atribuire unui instrument real.

După 13 observații, W depășește 10. Dacă media realizată ponderată și covarianța cu predicția sunt ambele nepozitive, estimarea devine zero indiferent de noua predicție pozitivă. Verificat cu 13 perechi alternante (20,−10) și (40,−20) bps, prima repetată de șapte ori, apoi propuneri de 20, 100 și 500 bps. Nu există depreciere a acestui W doar prin trecerea timpului. Cele 56 de zile din E29 se aplică altei protecții. Alte închideri eligibile pe aceeași cheie pot schimba starea. În C1 Macro, 70 observații monetare și zero alimentări directe Shadow. Cele 11.513 refuzuri NO_NET_EDGE și 2.592 GRANULARITY_FRONTIER sunt compatibile cu mai multe explicații. Nu există numărătoare pe starea W și nu atribuim o proporție calibrării. În cele 12 brațe experimentale C1–C3, ddThrottleActiveSteps este zero, dar contorul din main se actualizează pe traseul orar și nu certifică toate restricțiile suborare.

**E39 · P1 · Regimul folosit la învățare.** C1 Program.cs 2654–2665 consultă regimul din momentul deciziei. Liniile 1539–1546 recalculează regimul la închidere pentru înregistrare. Exemplu cu raport de volatilitate 0,70 la intrare și 1,40 la închidere, predicție consultată în Low și rezultat creditat în High. Nu este necesară informație din viitor pentru această nealiniere. Cheia include clasa activului, familia, timeframe și regimul, fără identificatorul simbolului. C1 folosește H24/H48 distincte. În C3 M30, H4 și H8 pot avea aceeași cheie de calibrare deși modelele de predicție sunt separate. Schimbul de informații poate fi util sau dăunător. Este necesară măsurarea transferului.

**E40 · P0 · Test decisiv propus.** Se păstrează controlul, lotul minim, pragurile de risc și politica de execuție. Se instrumentează pe fiecare candidat cheia la intrare și la ieșire, regimurile, W, panta, media, penalizarea, predicția brută și calibrată, costul, sigma, plafonul în loturi minime și motivul primului refuz. Se compară în mod observator patru variante, control, credit pe cheia inițială, o singură regularizare a mediei în cazul fără pantă și o estimare separată pe rezultate contrafactuale cu aceeași politică de execuție. Nu se injectează direct rezultatele MID în calibratorul monetar. Se testează și semnale fără avantaj pentru a măsura admiterile eronate. Se respinge explicația dacă stările respective lipsesc în săptămânile deficitare sau dacă refuzurile persistă din alte limite. O recuperare a activității fără NET robust nu validează intervenția. Comparația economică finală cere portofoliu comun, risc neschimbat, HARD21, DD sub 30%, interval independent și minimum 12 luni efective.

## Ediția 9 · Revenirea după refuzuri și acoperirea ShadowReplay

**E41 · P0 · Populația observată în C3.** Am reconciliat multiFamilySignals.totalRawSignals, admittedNetPositiveSignals, shadowReplay.enqueuedEpisodes, maturedEpisodes și admittedEntries în cele șase rapoarte Trend din rulările 50721079468 și 50725210267. [Program.cs 2216–2244](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2216) numără și procesează semnalele suborare. EnqueueEpisode apare la 2774 pe lista orară rawCandidates. Pe acest traseu fiecare cheie instrument, orizont și sens poate produce cel mult o intrare la un moment dat. În fiecare braț, numărul candidaților orari deduplicați din admittedNetPositiveSignals coincide cu numărul de episoade înregistrate și maturizate. Zero omisiuni raportate prin preShadowMarginInfeasibleSkipped.

| Univers și braț | Semnale numărate | Shadow maturate | Intrări | Minimum intrări fără episod propriu la decizie |
|---|---:|---:|---:|---:|
| 17 M30 | 407 | 218 | 160 | 0 |
| 17 M15 | 226 | 56 | 142 | 86 |
| 17 M15 cu pauză | 190 | 54 | 122 | 68 |
| 25 M30 | 655 | 433 | 188 | 0 |
| 25 M15 | 418 | 201 | 186 | 0 |
| 25 M15 cu pauză | 357 | 184 | 154 | 0 |

În total 1.146/2.253, adică 50,87% acoperire numerică. Limita pe braț este max(0, intrări − episoade). Cele două brațe M15 cu 17 instrumente au împreună cel puțin 154 din 264 intrări fără episod propriu, chiar dacă fiecare episod s-ar potrivi unei intrări. Zero în tabel exprimă lipsa unei limite pozitive. Nu avem perechile individuale. Absența unui episod Shadow nu exclude învățarea internă RLS sau feedbackul închiderii. Nu se extinde media Shadow la întreaga populație C3. C1 Macro prezintă altă situație, cu 14.522 înregistrate și 14.412 maturizate.

**E42 · P1 · Memoria adaptorului și proveniența rezultatelor.** [CausalUnitEconomicsAdapter.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalUnitEconomicsAdapter.cs#L139) are același blob 0466ad09ff3c66a997c28239fe281770d0c9fca7 în C1 și main. IsShadowEpisode nu separă statisticile în ObserveEpisode. Se folosește aceeași cheie simbol, familie, timeframe și ponderea 1/H. Închiderile monetare sunt transmise cu H=1. În izolarea unei singure surse și a unei singure chei, W următor = (1−0,025/H)W + 1/H. Pragul W ≥ 10 pentru evaluarea retrogradării este atins după 12, 46, 92, 277 și 553 observații pentru H=1, 4, 8, 24 și 48. Atingerea pragului nu implică automat retrogradare.

Aceeași oportunitate executată și observată poate contribui prin două rezultate dependente. Încrederea în ponderi se verifică prin identificatori comuni, fără a însuma fictiv suportul statistic. După retrogradare, EvaluateTuple poate reseta statisticile adaptorului la prima evaluare după 48 ore UTC de la retrogradare, inclusiv închideri de piață. LastNegativeObsUtcMs nu prelungește această fereastră. Testul de ceas vineri 20 UTC → luni 08 UTC înseamnă 60 ore, chiar dacă nu au trecut 48 bare tranzacționabile. Această resetare nu resetează calibratorul E37. Traseul suborar nu apelează același EvaluateTuple.

**E43 · P1 · Experiment sintetic de recuperare.** NumPy default_rng(20261221), o matrice standard_normal de dimensiune 240 × 5.000 multiplicată cu 25 bps, reutilizată pe variante. Câte trei faze de 80 propuneri cu medie BRUT 30, 0 și 30 bps. Predicția brută constantă 30 bps, cost 4 bps, intrare dacă estimarea este cel puțin 6,4 bps. Înainte de decizia i se poate observa rezultatul i−4. O propunere refuzată valorează zero în scorul NET pe propunere. Nu există volum, stop, marjă sau portofoliu în această izolare a filtrului. Rezultatele complete sunt observabile prin construcție doar în experiment.

În A–D se actualizează W, suma și suma pătratelor cu factor 0,96 numai la etichete disponibile, tăiate la ±500 bps. Varianta A reproduce E37 la predicție constantă cu varianța ponderată a rezultatelor v și penalizarea 0,25 × √(500+Wv)/(20+W). B elimină numai al doilea factor W/(20+W) aplicat mediei. C și D repetă A și B folosind și rezultatele maturizate ale refuzurilor. E folosește media ultimelor 20 de rezultate disponibile minus două erori standard empirice, cu abatere standard de eșantion și abținere până la 20 rezultate. Este o euristică, fără certificare statistică la dependență.

| Variantă | Admise inițial | În faza fără avantaj | După revenire | NET mediu bps/propunere |
|---|---:|---:|---:|---:|
| A · actual, numai admise | 17,02% | 0% | 0% | 1,477 |
| B · o regularizare, numai admise | 96,65% | 29,14% | 0,02% | 7,986 |
| C · actual, toate etichetele | 64,32% | 11,32% | 46,89% | 9,480 |
| D · o regularizare, toate etichetele | 99,49% | 30,48% | 78,68% | 15,026 |
| E · fereastră 20, toate etichetele | 70,10% | 13,62% | 78,73% | 12,702 |

În faza mediană media NET reală a unei intrări este −4 bps. A evita toate intrările în acea fază nu dovedește adaptare dacă filtrul nu revine. La întârziere de 24 pași, D admite 55,46% în faza mediană și 53,70% la revenire. E admite 38,15% și 54,16%. Momentul maturizării este o variabilă experimentală esențială.

**E44 · P0 · Contraexemplu pentru învățarea din refuzuri.** Control cu BRUT mediu zero pe toate cele 240 propuneri. La D, în ultima fază se admit 0,02% cu etichete corecte și 15,95% dacă adăugăm artificial 12 bps doar rezultatului de învățare al refuzurilor. Scorul NET pe întreaga perioadă coboară de la −0,220 la −0,753 bps pe propunere. Acest șoc este ipotetic, fără estimare a diferenței reale MID–execuție.

Separat, cu E și fără eroare sistematică, repetarea fiecărui șoc de patru ori consecutiv (primele 60 rânduri din matrice) crește rata admiterilor în ultima fază neutră de la 0,163% la 7,716%. Păstrarea unei observații din patru în fereastra de 20 o reduce la 0,156%, dar întârzie învățarea. În scenariul 30/0/30 cu șocuri repetate, revenirea scade de la 73,59% la 34,08%. Nicio variantă nu este propusă pentru promovare pe aceste cifre.

**E45 · P0 · Experiment următor.** Primul control este telemetrie suborară în mod observator, fără a alimenta statisticile existente. Înregistrarea ocaziei înainte de filtre, a deciziei, cotației următoare, expirării și a rezultatului pe aceeași politică de ieșire. Un ID leagă estimarea MID, estimarea executabilă și execuția observată când există. Reconciliere pe intervale, familie și simbol. Refuzurile imposibil de finanțat se raportează separat de cele monetizabile. Controlul trebuie să rămână identic după instrumentare. Separat se compară A–E pe etichete maturizate, inclusiv întârziere, eroare de execuție și suprapuneri. Se respinge intervenția dacă produce recuperare numai cu etichete idealizate, degradare NET în perioade neutre sau încălcarea protecțiilor. Se cere test ulterior pe capital comun, HARD21, DD sub 30%, interval independent și minimum 12 luni efective.

## Ediția 10 · Descoperirea factorilor și limitele dovezii

**E46 · P0 · Ce se testează și ce ajunge în decizie.** Am comparat secțiunea causalFactorDiscovery din 28 de rapoarte native. 23 conțin perechi, cu șase conținuturi JSON distincte după ordonarea cheilor. Cele 16 brațe C1, C2 și C3 au trei rapoarte distincte. Toate brațele aceluiași univers reproduc același raport, inclusiv C2 și C3 la 17 instrumente. [Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2609) actualizează observatorul și exportă raportul la final. Nu am identificat consum direct al acestui clasament în selecție, dimensionare sau ieșire. Alte motoare pot utiliza caracteristici înrudite. Nu se atribuie pierderile portofoliului direct observatorului.

În fiecare univers sunt 20 de factori × 6 orizonturi (4, 8, 16, 24, 48, 72 ore). Sunt observații MID suprapuse, active la |z| ≥ 1, cu costuri estimate și numai swap advers. Nu sunt cicluri ale portofoliului. 7.881 momente de evaluare raportate pentru fiecare univers. Coloana cu 50% cost este o sensibilitate contabilă pe aceleași observații.

| Univers | BRUT mediu pozitiv | Pozitive la jumătate din cost | NET mediu pozitiv | NET pozitiv și ≥3 segmente pozitive | Criteriu complet al motorului |
|---|---:|---:|---:|---:|---:|
| 13 · C1 | 58 | 12 | 6 | 4 | 0 |
| 17 · C2/C3 | 59 | 4 | 0 | 0 | 0 |
| 25 · C3 | 52 | 3 | 0 | 0 | 0 |

În toate cele șase rapoarte distincte, zero perechi îndeplinesc criteriul complet. Acesta combină QBh sub 0,05, NET mediu pozitiv și minimum trei segmente pozitive. Rezultatul nu exclude alte mecanisme, combinații sau politici de ieșire. Nu se folosește perioada deja examinată ca test independent.

**E47 · P1 · Trei ipoteze condiționate.** Am intersectat perechile cu LowVolMeanNetBps pozitiv în cele trei universuri. Au rămas trei din 120. Mediile de mai jos sunt în bps pe observație activă.

| Factor și orizont | Low 13 | Low 17 | Low 25 | High 25 | Global 25 |
|---|---:|---:|---:|---:|---:|
| tsmom_5d H24 | 2,2956 | 4,1023 | 2,0062 | −20,7667 | −9,2791 |
| tsmom_5d H48 | 4,5252 | 5,5224 | 3,1113 | −30,0033 | −13,2938 |
| donchian_72h H48 | 3,1090 | 2,3294 | 0,1442 | −12,4311 | −6,2284 |

[Codul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs#L605) compară volatilitatea cu mediana transversală a instrumentelor cu bară curentă. Low nu înseamnă automat volatilitate scăzută față de istoricul propriu. În lipsa unei comparații finite, condiția High este falsă. Un instrument cu volatilitate 2 este High între 1, 2, 3 și Low între 1, 2, 3, 4, 5 chiar dacă propria serie nu se schimbă. tsmom_5d măsoară 120 de bare H1, nu cinci zile calendaristice fixe. Sesiunile schimbă durata și compoziția. Nu avem aici validarea temporală a subseturilor Low pe fiecare segment. Cele trei universuri se suprapun, iar selecția este retrospectivă.

**E48 · P0 · Semnificația statisticilor.** [Acumulatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs#L325) calculează Pearson pe observații, dar IcTstatNw pe mediile pe moment ale produsului z × randament normalizat. PValue și QBh provin din această din urmă statistică, nu din testarea directă a profitului NET. MeanNetBps ponderează observațiile individuale, iar NetTstatNw ponderează egal momentele cu activitate. În cele trei universuri, semnele Pearson și IcTstatNw diferă la 17, 23 și 20 perechi, iar semnele NET și NetTstatNw diferă la 5, 2 și 2. Exemplu la 25 instrumente, tsmom_2d H24 are −4,2508 bps și t NET +0,4923. Aceste măsuri pot da semne diferite fără eroare aritmetică. Este necesar ca testul de promovare să estimeze aceeași mărime ca obiectivul monetar.

Cele patru segmente QuarterlyMeanNetBps împart indicii de evaluare în patru, fără a garanta trimestre calendaristice. Seria folosită de Newey–West omite momentele fără observații, iar lagul este H−1 în indici rămași. EstimatedCyclesPerWeek folosește distanța nominală între intrări pe simbol, fără marjă sau concurență de portofoliu. La închiderea pieței maturizarea așteaptă prima bară disponibilă după termen, dar finanțarea folosește orizontul nominal. Se testează separat intervalele cu weekend și discontinuități.

**E49 · P1 · Efectul ordinii simbolurilor.** La carry_net_bps, barele simultane sunt ordonate lexical și [statistica comună se actualizează după fiecare simbol](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs#L572). Reproducere sintetică Python a formulei. După 24 valori brute zero, media este 0 și varianța v=(167/168)²³. Dacă valoarea 0,94 este prima, z=1,006805, activ. Dacă valoarea 2 este procesată prima, noua medie este 2/168 și varianța (167/168) × (v+4/168). Pentru 0,94 rezultă z=0,983682, inactiv. Permutarea listei inițiale este neutralizată de sortare. Redenumirea simbolurilor care schimbă ordinea lexicală poate schimba selecția în observator. Nu s-a demonstrat efect monetar. Control propus, toate scorurile la același moment folosesc starea anterioară comună, apoi actualizare agregată invariabilă la redenumire. Nu se aplică acest diagnostic automat celorlalți factori.

**E50 · P0 · Proba de separare.** În mod observator se fixează întâi simbolurile și momentele comune. Se compară mediana transversală actuală, mediana universului de referință fix și percentila istorică proprie calculată numai din trecut. Cazurile cu volatilitate lipsă se separă. Se raportează migrarea între grupe, efectul sesiunii, numărul pozițiilor finanțabile la lot minim și diferența NET după execuție BID/ASK, comision real, gap și finanțare până la ieșirea efectivă. Se aplică aceleași reguli de primă atingere E35–E36 și măsurarea din E45. Se compară cu predictorul de bază pe același portofoliu. Se respinge utilitatea dacă dispare pe simboluri comune, după costuri, în blocuri temporale independente sau dacă sacrifică restricțiile OWNER. Cele trei perechi sunt ipoteze pentru infirmare, fără activare. Rezultatele negative se păstrează.

**E51 · P0 · Cât depinde clasificarea de swap.** Recalculare din mediile acelorași observații active. NET cu swap semnat = BRUT − spread − comision − slippage + MeanSignedSwapBps. Se înlocuiește tratamentul advers, fără a dubla debitul. Numărul de perechi pozitive trece de la 6 la 12 din 120 pentru 13 simboluri, de la 0 la 5 pentru 17 și de la 0 la 4 pentru 25. Aceste patru sunt carry_net_bps la 16, 24, 48 și 72 ore. Rezultatele sunt sensibilități la tarifele modelate, fără retestarea criteriului statistic sau calificare.

| carry_net_bps H72 | Observații active | BRUT bps | NET cu debite bps | NET cu swap semnat bps | Fracția creditelor necesară la zero |
|---|---:|---:|---:|---:|---:|
| 13 | 6.422 | −5,7046 | −10,0792 | +45,5567 | 18,12% |
| 17 | 10.821 | −37,5500 | −47,3561 | +45,8894 | 50,79% |
| 25 | 12.148 | −33,3704 | −42,5304 | +41,4615 | 50,64% |

La 25, pragul este 42,5304 / (41,4615 + 42,5304). Păstrând debitele și jumătate din creditele estimate rezultă −0,5345 bps. Acest calcul menține fixe semnalele. O schimbare reală a tarifelor ar modifica și selecția, deoarece factorul însuși depinde de diferența ratelor LONG și SHORT. La tsmom_5d H48, 25 de simboluri, media globală cu swap semnat rămâne −8,9946 bps. Agregatele nu permit aceeași corecție separată pentru Low.

[Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2439) extrage ora prin împărțire întreagă la 60. O valoare ipotetică 21:30 devine 21:00. Nu am stabilit câte contracte sunt afectate. Verificarea cere tarife valabile la data respectivă, unități, direcție, moment exact și multiplicitate rollover, calendar, durată efectivă până la prima cotație executabilă, refacerea selecției după E49 și contribuția pe simbol. Se separă sesiunile continue de cele cu pauze. Fără aceste dovezi, activarea pe baza creditelor estimate rămâne nejustificată. Nu se atribuie aceste medii intrărilor C1.

## Ediția 11 · Cât capital și timp consumă avantajul estimat

**E52 · P0 · Frecvența și rezultatul pe aceeași pereche.** Am intersectat semnul mediei cu swap semnat din E51 și EstimatedCyclesPerWeek ≥ 21 pentru fiecare factor și orizont din cele trei rapoarte. Date din [C1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740), [C3 cu 17](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [C3 cu 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), native_summary.json, causalFactorDiscovery.Pairs.

| Simboluri | Frecvență medie ≥21 din 120 | Și NET semnat pozitiv | Cea mai mare medie NET semnată între cele frecvente |
|---|---:|---:|---|
| 13 | 111 | 8 | tsmom_2d H48 +4,6043 bps |
| 17 | 115 | 1 | tsmom_2d H48 +0,4813 bps |
| 25 | 116 | 0 | carry_net_bps H8 −0,0672 bps |

[Motorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs#L712) numără intrările distanțate pe simbol, dar media monetară în bps include toate observațiile active suprapuse. Cele două coloane descriu aceeași configurație pe populații diferite. Frecvența este împărțită la durata observată, fără numărare pe săptămâni eligibile. Nu se înmulțesc coloanele pentru a prezice profitul. Nu sunt excluse combinații de strategii. Efectul universului asupra observatorului nu explică de unul singur pierderea C3, conform E46.

**E53 · P0 · Echivalentul în bani.** Scenariu de diagnostic, 14% din 300 EUR = 42 EUR, exact 21 cicluri, variație nulă a rezultatului flotant între limitele săptămânii, fără fluxuri. Ar fi necesari 2 EUR NET în medie pe ciclu, inclusiv pierderile. Pentru b bps uniform realizabili, noționalul echivalent este 20.000 / b EUR. La 25 de simboluri doar carry_net_bps are medii pozitive cu swap semnat.

| Ore | Frecvență estimată/săptămână | bps | Noțional echivalent EUR | Poziții medii necesare la 21 |
|---|---:|---:|---:|---:|
| 16 | 20,6030 | 7,1884 | 2.782,26 | 2 |
| 24 | 13,9373 | 11,6605 | 1.715,19 | 3 |
| 48 | 8,7970 | 27,1736 | 736,01 | 6 |
| 72 | 6,2896 | 41,4615 | 482,38 | 9 |

Noționalul nu este marja. Aplicarea ipotetică a celor 41,4615 bps la loturile minime observate inițial ar echivala cu 0,10 EUR pe ETHUSD, 0,26 EUR pe SpotCrude și 0,98 EUR pe JPN225-F. Nu există aici o estimare a avantajului individual pe aceste instrumente. La H72 BRUT mediu este negativ. Nicio recomandare de mărire a volumului. Reperul de 14% a fost considerat insuficient de OWNER.

**E54 · P0 · Proba de capacitate.** [Alocatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L651) limitează marja la 50% din equity. La equity constantă de 300 EUR am sortat minLotMarginEur pozitiv pentru simbolurile eligible din dynamicUniverse.atTradeStart și atEndOfWindow în patru brațe C3 cu 25. Toate cele opt instantanee au nouă simboluri eligibile cu marjă pozitivă. Cele mai ieftine șase însumează 129,575 EUR, șapte cer 162,910 EUR, nouă cer 249,555 EUR. Nu se tratează zero drept marjă gratuită. Aceste instantanee repetate nu sunt opt eșantioane independente.

La o poziție per simbol și set constant, cele șase locuri oferă 1.008 ore-poziție în 168 ore. În regim staționar 21 × 72 = 1.512 ore-poziție. Cu aceleași șase locuri se pot susține în medie cel mult 14 cicluri H72 sau 21 H48 cu ocupare integrală. Cu șase locuri, durata medie maximă la 21 este 48h, respectiv 36h la ocupare 75%. Un flux mixt cu șase cicluri de 72h ar lăsa celorlalte 15 în medie cel mult 38,4h la ocupare integrală. Sunt balanțe de timp pe termen lung, cu ajustarea pozițiilor de graniță. Piețele închise pot bloca marja peste weekend. Sesiunile scurte pot completa alte ferestre. Nu rezultă imposibilitate universală sau limita exactă a portofoliului dinamic. WCL, corelațiile și loturile pot restrânge suplimentar capacitatea.

**E55 · P1 · Ora finanțării.** [Exemplul oficial Pepperstone CYSEC](https://files.pepperstone.com/legal/CYSEC/Costs_and_Charges_Information_Examples.pdf#page=5) indică 17:00 New York pentru rollover. Test calendaristic Python zoneinfo America/New_York pe 01.10.2024–30.09.2025, luni–vineri fără excluderea sărbătorilor. 171 zile corespund orei 21 UTC și 90 orei 22 UTC. [Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2444) utilizează ora din contract sau implicit 21 UTC și dezactivează prorata în lipsa rolloverului. [Estimatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFinancingCostEstimator.cs#L56) numără evenimentele în (intrare, ieșire]. Exemplu condiționat de regula New York, luni 13 ianuarie 2025 13:00–21:00 UTC. Cu ora implicită se numără un rollover, cu ora locală convertită zero. Intervalul 21:00–05:00 produce inversul. Nu rezultă 90 de erori istorice. Lipsesc confirmarea entității, orarul fiecărui contract la data respectivă și expunerile individuale.

**E56 · P0 · Experiment de falsificare.** Pentru fiecare moment se păstrează simbolurile deschise, următoarea suspendare, marja disponibilă și durata efectivă până la prima ieșire legală. Se recalculează pe aceleași ID-uri media tuturor semnalelor, media după eliminarea suprapunerilor și NET al ciclurilor finanțate la volume legale. Se compară intrări identice cu ieșirile E35–E36 și durata nominală de control, apoi se reface selecția cu capital comun. Se raportează separat profit din preț, swap, costuri, NET în R, ore cu capital blocat, marjă-ore, oportunități pierdute, DD continuu și distribuția săptămânală. Pentru compararea politicilor se testează contribuția marginală la equity după înlocuirea pozițiilor concurente. Nu se maximizează mecanic raportul NET/marjă-ore. Se infirmă explicația bazată pe durată dacă eliberarea mai rapidă a marjei nu conduce la alte tranzacții profitabile sau reduce rezultatul total. Nu se forțează închideri pentru HARD21. Nu s-au rulat noi simulări pe tick-uri.

## Ediția 12 · Înlocuirea pozițiilor și urmărirea remedierilor

**E57 · P0 · Ce măsoară rotațiile.** Recalcularea activePositionManagement din cele 16 brațe C1–C3 dă 12.703 evaluări = 12.431 HOLD + 19 CLOSE + 253 REDUCE. Au fost raportate 19 închideri active și 251 reduceri executate. Zero decizii de rotație. În cele 27 din 28 de rapoarte cu acest câmp, inclusiv controale repetate, apar 611 decizii și 585 execuții etichetate ca rotații. Sumele descriu rapoarte, fără independență statistică. Nu atribui versiunilor istorice implementarea actuală fără verificarea SHA.

Pe [main la baza analizei](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1896), contorul crește la executarea închiderii cu motivul rotației. La liniile 3218–3236 ordinul de închidere nu transportă identitatea țintei. Se păstrează blocarea capitalului până la execuție. Contorul singur nu demonstrează deschiderea țintei. Test negativ obligatoriu pentru acest diagnostic, vechea poziție se închide, ținta dispare. Rezultat așteptat, o ieșire, zero înlocuiri finalizate și nicio intrare forțată. Se urmăresc ID decizie, ID poziție, ID candidat, execuții, expirare și motivul abandonului. Două poziții care urmăresc aceeași țintă nu justifică automat două lichidări.

**E58 · P0 · Bugete diferite.** [Program.cs 2834](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2834) transmite equity minus marja folosită. [Managerul 219–228](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L219) sare peste alternativa care încape în ambele bugete. [Alocatorul 651–670](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L651) aplică 50% din equity și scade rezervările. Și limita de risc diferă, 70% din vârf în aproximația managerului față de 72% cu tampon la alocator, plus diferențe de expunere. Nu se elimină tamponul.

Reproducere Python Decimal pe marjele E54. Cu 300 EUR, șase poziții însumând 129,575 EUR și fără rezervări, managerul vede 170,425 EUR, alocatorul 20,425 EUR. Un candidat de 33,335 EUR poate fi ignorat la rotație dacă riscul încape, apoi respins la intrare. După o eliberare efectivă de 17,79 EUR și 0,10 EUR cost incremental, marja disponibilă devine 0,5 × 299,90 − (129,575 − 17,79) = 38,165 EUR, restul constant.

Enumerare reproductibilă. Fiecare submulțime de simboluri distincte cu o poziție minimă și marjă totală ≤150 EUR, apoi fiecare simbol rămas la minim. Vector EUR [7,675 | 7,765 | 17,790 | 30,380 | 32,630 | 33,335 | 33,335 | 39,855 | 46,790]. Din 1.837 combinații portofoliu–candidat, 488 depășesc plafonul alocatorului și încap în bugetul de marjă al managerului. Pentru 474 dintre acestea există cel puțin o poziție a cărei închidere ar permite încadrarea numai după criteriul marjei la costul ipotetic indicat. Nu sunt tranzacții istorice ratate. Sunt excluse din probă celelalte filtre și probabilitatea stărilor. Se propune simularea ambelor stări prin aceeași funcție de fezabilitate ca la admitere, inclusiv rezervări, WCL, expuneri, volum și preț actualizat. Se revalidează după execuție.

**E59 · P0 · Costuri și prag de prudență.** [Program.cs 2812–2823](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2812) scade sExpCost din BRUT și trimite aceeași sumă ca rotCostEur la volumul minim. [Managerul 231–248](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L231) scade costul candidatului din nou și aplică separat un prag multiplu. În bps se repetă componenta intrării. Este o penalizare în scor, nu dovada unei debitări duble în registrul monetar.

Exemplu sintetic compatibil cu testul W7. BRUT 1,80 EUR, cost candidat 0,30, NET 1,50, valoare reziduală 0,50, închidere 0,10. Scor actual 0,60 față de prag 0,80. Cu costul candidatului o singură dată scorul este 0,90. Numai comparația în EUR se inversează. Testul existent anticipează explicit HOLD. Înainte de schimbare se definește ce costuri viitoare sunt incluse în HOLD și CLOSE pe același orizont. Se separă avantajul contabil de marja de prudență, se păstrează controlul original și se măsoară rotațiile inutile, costurile și rezultatul total. Nu se reduce automat pragul.

### Evidența propusă pentru implementare după o reluare autorizată separat

Aceasta este o hartă de audit, fără activare sau mandat executiv. Gruparea include înregistrările G, R și E până la E59, cu responsabilități transversale în mai multe grupe. Nu înlocuiește registrul istoric și nu certifică reconcilierea integrală a celor 26 de responsabilități.

| Grupă și referințe | Prima dovadă cerută | Condiție pentru etapa următoare |
|---|---|---|
| Continuitate G01–G05, E11–E13 | SHA, inventar date, arhive și restaurare verificată, expunere OOS | Bază reproductibilă și separarea datelor explorate |
| Contabilitate R04–R08, E04–E05, E29, E33–E34, E51, E55 | Cicluri consolidate, costuri, NAV, ceas, equity și manifest | Reconciliere în EUR pe ID, lipsurile explicite |
| Capital R01–R03, E52–E54, E57–E59 | Cazul 300 EUR, rezervare unică, simularea eliberării și ținta dispărută | Aceleași limite pe decizie și execuție, fără finanțare prematură |
| Învățare E01–E03, E14–E17, E22–E28, E37–E50 | Legătura semnal–refuz–maturizare–actualizare–decizie | Influență observabilă, timp cauzal, control fără mecanism |
| Cercetare economică E06–E10, E18–E21, E30–E36, E56 | Compararea ieșirilor și a universurilor pe aceleași intrări, apoi capital comun | Beneficiu după costuri și în afara selecției retrospective |
| Calificare E11–E13 și toate grupele | Paritate Core–Replay–Cloud, reconstrucție și minimum 12 luni efective | HARD21 în fiecare săptămână eligibilă, DD global strict sub 30%, rezultate NET și limite documentate |

Pentru fiecare cauză propusă, directorul poate desemna un responsabil existent și un verificator distinct. Fișa păstrează ID, tip, prioritate, dependențe, SHA de bază, caz minim, rezultat așteptat, test eșuat înainte și trecut după, SHA candidat, artefact, control, efecte secundare și verdict independent. Echipa poate consemna dovezile în propriile rapoarte cu ID-urile de aici. Registrul independent rămâne separat. Stări distincte pentru corectitudine tehnică și valoare economică. Un defect de contabilitate se repară chiar dacă rezultatul corect este mai slab. O ipoteză infirmată se arhivează cu motivul. O regresie redeschide același ID. O cauză nouă primește ID legat de testul care a descoperit-o.

Ordine propusă pentru economie de resurse. Întâi conservarea și probele locale mici. În paralel se poate instrumenta măsurarea fără schimbarea politicii. Apoi compararea aceleiași baze cu o singură schimbare cauzală, urmată de verificarea cumulată. Se evită repetarea rulărilor mari pentru același SHA, date și parametri dacă există deja artefact verificabil. Un defect care invalidează rezultatul oprește promovarea concluziilor dependente. Problemele independente se înregistrează fără a întrerupe automat cercetarea activă.

## Ediția 13 · Ce pot explica fricțiunile și ce se pierde înainte de admitere

**E60 · P0 · Sensibilitate contabilă.** Am reconciliat 28 de native_summary.json cu egalitatea NET = grossMidEur + swapEur − spreadCostEur − commissionEur − slippageEur, toleranță 0,000001 EUR. Grupare după identificatorul raportat pentru equity_daily.csv din wave2_custody_evaluation.json. Cele patru repetări au valori concordante pentru NET, BRUT cu swap și fricțiunile însumate la 0,00000001 EUR. Cele 24 de serii distincte provin din perioade comune. Nu se interpretează drept încercări independente.

| Reducerea ipotetică a spreadului, comisionului și slippage-ului | Serii cu NET strict pozitiv din 24 |
|---|---:|
| 0% | 4 |
| 25% | 5 |
| 50% | 5 |
| 75% | 7 |
| 100% | 8 |

Pentru fiecare serie am adunat la NET fracția indicată din suma celor trei costuri, păstrând swapul, tranzacțiile, cantitățile și momentele fixe. Doar patru dintre cele 20 de serii negative traversează zero în acest calcul. Praguri aproximative de reducere pentru echilibru, C2 Regime Switch 17,4%, Val 6 53,6%, Val 7 73,0%, C3 Trend M30 cu 17 instrumente 81,4%. C1 Macro rămâne la −4,2053 EUR fără aceste fricțiuni. Eliminarea costurilor nu este propusă ca soluție și nu reprezintă un replay cu alte cotații. Corecțiile tehnice pot modifica populația tranzacțiilor și rezultatul în oricare sens.

**E61 · P0 · Descompunerea extinderii C3.** Diferențe în EUR între [25 de simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) și [17 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468), aceeași etichetă a configurației. ΔNET = ΔBRUT + Δswap − Δcosturi. Valorile afișate sunt rotunjite separat.

| Configurație | ΔBRUT | Δswap | Δcosturi fără swap | ΔNET |
|---|---:|---:|---:|---:|
| Control | −39,6418 | −0,2048 | −0,0388 | −39,8078 |
| Trend M30 | −19,9183 | −3,2786 | −2,8712 | −20,3256 |
| Trend M15 | −12,0903 | −0,0081 | +1,5592 | −13,6575 |
| M15 cu pauză | −7,2078 | −0,0078 | +1,0854 | −8,3009 |

În toate cele patru cazuri deteriorarea principală este pe BRUT. Chiar cu cele trei costuri eliminate contabil, rezultatele la 25 sunt −34,1347, −21,1151, −17,4033 și −7,2788 EUR. Agregatele nu separă tranzacțiile noi, cele înlocuite, volumele, FX și schimbările de învățare. La M30, pentru 188 intrări raportate, BRUT mediu −0,1155 EUR și NET mediu −0,1566 EUR. Aceste medii includ pierderile și nu sunt raportul câștig mediu/pierdere medie.

**E62 · P1 · Rezervarea direcției înainte de acceptare.** În [clasamentul orar](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/PortfolioCandidateRanker.cs#L225) primul candidat eligibil după raportul NET estimat/risc marginal fixează direcția simbolului. [Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L3013) elimină direcția opusă înaintea calibrării, a ajustării prin încredere, a costului suplimentar la stop și a dimensionării de la liniile 3096–3208. La 2660–2662 semnalele cu același simbol, orizont și sens sunt deja reduse la cel cu ScoreLowerBound mai mare, indiferent de familie. Pe traseul suborar, la 2240–2251 și 2338, actualizarea direcției intervine după admitere.

Test Python izolat al ordinii regulilor, fără poziții inițiale. LONG H8 cu 1,20 EUR estimate la risc marginal 4 EUR precedă SHORT H24 cu 0,80 EUR la risc 4 EUR. Dacă după recalculare LONG are −0,10 EUR și SHORT ar avea +0,50 EUR, cu toate celelalte filtre presupuse trecute, ordinea actuală nu mai examinează SHORT la admitere. Alternativa păstrează SHORT pentru verificare. Cu LONG recalculat la +0,10 EUR ambele căi păstrează LONG. Patru verificări trecute, două ordini de intrare și două semne. Rezultatul este despre eligibilitate, fără dovadă de profit. Direcția unei poziții existente sau a unei rezervări valide rămâne obligatorie.

În C3 Trend M30, M15 și M15 cu pauză, REJECT_OPPOSITE_SYMBOL_DIRECTION are valori 2, 0, 0 la 17 și 3, 0, 0 la 25. Motivul este comun mai multor ramuri. Nu atribuim aceste cazuri automat blocării premature. Pentru brațele M15 acest motiv nu susține explicația degradării. Prioritate inferioară măsurării BRUT.

**E63 · P0 · Test economic după remediere.** Pe aceeași bază temporală se compară mai întâi 17 simboluri, apoi 25 cu acces exclusiv informațional pentru extensie, apoi 25 cu acces monetar. Se păstrează control separat pentru rutele FX, inclusiv USDHKD, și se refac comparațiile cu universul informațional fix. Pe ID se separă intrările comune, cele eliminate și cele adăugate. La cele comune se măsoară întâi mișcarea semnată la orizonturi identice și noțional comun, apoi diferența datorată ieșirii, volumului, conversiei și costurilor. Atribuirea depinde de ordine, deci se inversează ordinea volum/ieșire ca probă de sensibilitate. Se reconciliază cu ΔNET inclusiv efectele flotante la limite. Se rulează separat E62 în mod observator cu buget, direcție și cotație executabilă revalidate. Numai după identificarea diferențelor se testează o modificare de politică, cu aceleași limite și evaluare temporală independentă. O corecție necesară pentru integritatea contabilă rămâne valabilă chiar când expune pierderi mai mari. Câștigul economic cere probă separată.

## Ediția 14 · Mărimea câștigului, ora de maturizare și ținta învățării

**E64 · P0 · Descompunerea NET la extinderea C3.** Plecând de la E20, am reconstruit câștigul mediu G și pierderea medie absolută L pe poziții consolidate. Pentru fiecare dintre opt brațe am verificat că numărul N al intrărilor este egal cu suma câștigătorilor și pierzătorilor și cu ciclurile HARD21, fără poziții terminale și cu NET eligibil egal cu totalul. Formula NET = N × [pG − (1−p)L] folosește p, proporția pozițiilor cu NET pozitiv. Am trecut de la [17 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) la [25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) în toate cele 24 de ordini posibile ale celor patru variabile. Fiecare coloană reprezintă media contribuției marginale în EUR. Sumele nerotunjite reproduc diferențele E61 cu eroare sub 0,00000001 EUR.

| Braț | N | p | G | L | ΔNET |
|---|---:|---:|---:|---:|---:|
| Control | −2,61 | −25,86 | +0,49 | −11,83 | −39,81 |
| M30 | −3,14 | −13,45 | −26,14 | +22,41 | −20,33 |
| M15 | −4,76 | −2,88 | −9,71 | +3,69 | −13,66 |
| M15 cu pauză | −2,37 | −1,95 | −7,15 | +3,17 | −8,30 |

Câștigurile mai mici explică aritmetic cea mai mare contribuție negativă în cele trei brațe Trend. Pierderile medii mai mici compensează parțial. La control predomină frecvența câștigurilor. O contribuție N negativă reflectă mărirea numărului de intrări la medie negativă. Nu rezultă că aceleași tranzacții ar fi fost închise prematur. Mixul de simboluri, volumul, selecția și cursul valutar se pot schimba. Proporția p nu măsoară direcția corect anticipată.

**E65 · P1 · Praguri de echilibru NET pentru 25 simboluri.** Variante separate de sensibilitate. Cu p și L fixe, G necesar este L(1−p)/p. Cu G și L fixe, p necesar este L/(G+L).

| Trend | G observat → echilibru EUR | p observat → echilibru |
|---|---:|---:|
| M30 | 0,4821 → 0,8501 | 42,55% → 56,64% |
| M15 | 0,4848 → 0,8705 | 34,95% → 49,10% |
| M15 cu pauză | 0,6234 → 0,8904 | 35,71% → 44,24% |

Aceste valori dau zero în medie. Nu sunt ținte Take Profit și nu implică menținerea ratei de câștig la schimbarea ieșirilor. La M15 cu pauză câștigul mediu ar trebui să crească cu aproximativ 42,9% dacă celelalte două mărimi rămân constante.

**E66 · P0 · Același simbol, alt rezultat prin schimbarea calendarului.** [Program.cs C1](https://github.com/mariancradulescu/mxm-quant-cloud/blob/9ad867441be85f19b0d5c82d0a282faa5d4ae83e/research/wave2eval/Program.cs#L1926) și [main](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2376) incrementează indicele comun la grupurile de închideri H1. [Shadow](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/ShadowCounterfactualReplay.cs#L295) maturizează la prima cotație a simbolului după atingerea indicelui. Reproducere Python a regulii. LONG H4, ore relative 0, 1, 2, 19, 20 și MID 100, 100, 100, 101, 99. Singur, simbolul maturizează la 20 cu −100 bps BRUT. Dacă alt instrument adaugă doar momentele 3 și 4, primul maturizează la 19 cu +100 bps BRUT. A patra bară proprie rămâne la 20. Un termen UTC de patru ore cu prima cotație ulterioară dă ora 19 în ambele variante. În datele reale alte simboluri pot acoperi deja toate orele. Nu am măsurat incidența acestui caz. Testul cere identificarea exactă a orelor adăugate, apoi compararea acelorași ID-uri. Finanțarea pe durata nominală se verifică separat.

**E67 · P0 · Spreadul la ieșire poate inversa semnul.** Blob Shadow identic între C1 și baza curentă. [Liniile 313–349](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/ShadowCounterfactualReplay.cs#L313) folosesc spreadul integral al cotației finale. Exemplu LONG MID 100 → 100,06, fără alte costuri, în bps din MID inițial. Cu spreaduri 12 → 2 bps, Shadow dă +4, iar ASK intrare → BID ieșire dă −1,0006. Cu 2 → 12 bps, Shadow dă −6 față de −1,0036. Eroarea poate avea ambele sensuri. [Program.cs 2403–2416](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2403) estimează comisionul prin dublarea unei cumpărări la un volum de referință de până la zece ori minimul și lasă valoarea zero inclusiv la Wave2Failure. Trebuie diferențiate comisionul contractual zero și evaluarea indisponibilă. Nu s-a stabilit frecvența acestor excepții.

**E68 · P1 · Aceeași medie raportată poate ascunde ținte diferite.** [Shadow 352–359](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/ShadowCounterfactualReplay.cs#L352) transmite către RLS intern și FTRL valori limitate la ±500 bps. Media exportată folosește NET nelimitat. [Adaptorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalUnitEconomicsAdapter.cs#L144) aplică din nou propria limitare pe datele primite nelimitate și ponderează pe grup și orizont. C1 și main folosesc aceleași bloburi pentru ambele module.

Exemplu de neidentificare pe trei statistici C1, fără pretenția de a reproduce distribuția, varianța sau ordinea istorică. Pentru 14.412 observații și 7.525 pozitive, suma cerută este 293.300,069483 bps. Seria A are 7.525 valori +40 și 6.887 valori aproximativ −1,118038. Seria B are 600 valori +1.000, 6.925 valori +40 și 6.887 valori aproximativ −84,753874. Ambele dau +20,3511 bps înainte de limitare. Ulterior media simplă devine +20,3511 și respectiv −0,4649 bps. Niciuna nu este predicția RLS. Cerem numărul și suma excedentelor pe ambele cozi, medii înainte și după limitare și apoi contribuția ponderată efectivă. Nu rezultă că limitarea trebuie eliminată.

**E69 · P0 · Proba care separă direcția de captură.** Pentru intrări comune și același sens se compară mai întâi semnul și amplitudinea MID pe o grilă de timp fixată anterior. Se repetă cu BID/ASK la volum legal și costurile datate. Se înregistrează prima atingere favorabilă și adversă în R inițial, inclusiv cazurile ambigue, apoi valoarea realizată plus lichidarea restului după fiecare reducere. Se separă efectul fluxului de semnale de schimbarea calendarului prin redarea acelorași predicții înghețate în ambele universuri. Dacă avantajul dispare la cotații executabile, schimbarea țintei de profit nu are încă suport. Dacă persistă, se testează politici cauzale de ieșire E35–E36 pe aceleași intrări și apoi cu realocare completă. Maximul ulterior observat rămâne diagnostic retrospectiv. Fără date individuale și ordinea execuțiilor, pierderea atribuită ieșirilor rămâne necunoscută.

## Ediția 15 · Câtă încredere merită amplitudinea prezisă

**E70 · P0 · Calibrarea sensibilă la supraestimarea sistematică.** [Calibratorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalOnlineEdgeCalibrator.cs#L267) estimează panta pe date centrate, dar o aplică nivelului absolut al predicției. Cu media inițială zero, ponderile observate W, a = W/(20+W), b = media ponderată BRUT realizată și α = panta înmulțită cu a și limitată între 0 și 1, scorul înainte de penalizare este A = a[αx+(1−α)ab]. La adăugarea aceleiași constante d tuturor predicțiilor, fără atingerea limitelor de tăiere, panta și dispersia realizată rămân identice. Scorul crește cu aαd. Este o proprietate a formulei. Importanța istorică depinde de eroarea reală și de intenția de a păstra încredere în nivelul brut.

Reproducere Python, o singură cheie, 200 de perechi alternante, prima mică. Rezultate BRUT −10 și +10 bps. Predicții 10/30, apoi în altă serie 110/130 bps. W = 24,99288, panta 1, penalizare 0,30425 bps, încredere externă 1. Pentru oportunitatea mică scorul calibrat trece de la 2,8094 la 33,6658 bps. Pentru cea mare trece de la 8,9807 la 39,8371 bps. Creșterea de 30,8564 bps apare fără vreo îmbunătățire a rezultatelor. Nu demonstrează că predicțiile MXM au fost supraestimate cu 100 bps în istoric.

**E71 · P1 · Comparație experimentală reproductibilă.** Am testat două variante centrate fără schimbări de cod. Cu m media ponderată a predicțiilor, B = a[α(x−m)+ab], C = ab+α(x−m). Pentru A, B și C se aplică max(0, scor − u), unde u = 0,25 × √(500+W × varianța ponderată a rezultatelor)/(20+W). Varianța este a rezultatului, nu a erorii regresiei. Controlul brut folosește x. Toate mediile, pătratele și produsele folosesc actualizarea sumă ← 0,96 × sumă + observație. W urmează aceeași recurență cu observația 1. Stare inițială zero. Date sintetice, x alternează 10 și 30 bps, cu excepția rândului indicat. 200 de perechi de inițializare, apoi 200 de propuneri. La fiecare pas estimarea precedă observarea rezultatului. Toate rezultatele devin disponibile înaintea pasului următor, inclusiv cele refuzate, pentru izolarea formulei. Acest control nu reproduce bucla de selecție E37. Cost fix 4 bps, prag simplificat 6,4 bps BRUT. Scor economic pe propunere = y−4 la trecerea pragului, altfel 0.

| BRUT realizat y | A actual | B centrat | C centrat | Brut fără calibrare |
|---|---:|---:|---:|---:|
| y = x | 13,00 | 13,00 | 13,00 | 16,00 |
| x = 110/130 și y = x−120 | −4,00 | 0,00 | 0,00 | −4,00 |
| y = 40−x | 0,00 | 0,00 | 16,00 | 16,00 |
| y = 20 | 0,00 | 0,00 | 16,00 | 16,00 |
| y = x apoi x+40 | 55,31 | 54,85 | 55,77 | 56,00 |
| y = x apoi x−40 | −2,80 | −0,21 | −0,49 | −24,00 |
| y = x/2 | 5,50 | 0,00 | 5,50 | 6,00 |
| y = 10 | 0,00 | 0,00 | 0,00 | 6,00 |
| y = x apoi −x | −0,68 | −0,34 | −0,85 | −24,00 |

Valorile sunt bps medii pe propunere, fără portofoliu, volum sau marjă. Schimbările se produc după inițializare. În rândul cu supraestimare, B și C refuză toate propunerile, inclusiv 100 profitabile. O regulă retrospectivă care ar păstra doar câștigătorii ar da +3 bps pe propunere, fără dovadă că selecția este realizabilă. La inversarea semnului A acceptă patru, B două, C cinci. Nicio variantă nu domină. Se păstrează controalele și se respinge promovarea pe baza acestor exemple.

**E72 · P0 · Două trasee de evaluare.** [Program.cs 2293–2297](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2293) folosește suborar predicția brută a motorului și estimarea costului suplimentar la stop. [La ora întreagă](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L3116) se combină predicția cu rezultatul calibrării și multiplicatorul de încredere. E70 nu se atribuie automat tuturor tranzacțiilor M15/M30. Închiderea eligibilă actualizează calibratorul cu rezultatul poziției, în timp ce modelul RLS intraday învață și din semnalele neexecutate care primesc etichetă. Se raportează pe același ID scor brut, scor A/B/C, multiplicator, cost, rezultat realizat și motivul final. Se păstrează control separat pe traseu.

**E73 · P1 · Orizonturi și costul relativ.** [Motorul intraday](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L552) actualizează media și varianța caracteristicii f6 din costul raportat la amplitudinea H4, apoi folosește aceleași statistici pentru H8. Pentru cost constant 4 bps și ATR orar 20 bps, f6 H4 = −0,1 și H8 ≈ −0,07071. După n actualizări constante, varianța H4 este max(10⁻⁸, (95/96)^(n−1)). La prima evaluare după 886 actualizări, H8 atinge limita +3, H4 rămâne 0. La cost 2 bps limita apare după 1.018 actualizări, la 1 bps după 1.150. Exemplu sintetic al unei singure caracteristici. Modelul poate absorbi o componentă aproape constantă în coeficienți. Nu rezultă automat o predicție LONG. H8 este deja blocat la emitere pe M15 conform E26. Pe M30 au existat cicluri H8. Se compară standardizarea actuală cu statistici separate pe orizont și cu eliminarea f6 doar din predicție, păstrând toate costurile și filtrele monetare.

**E74 · P1 · Unitatea amplitudinii.** [Eticheta RLS](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L823) pornește din logaritmul raportului prețurilor, îl normalizează și îl limitează. Valoarea estimată este readusă în bps și tratată liniar la calculul BRUT. Pentru o mișcare deterministă favorabilă de 300 bps logaritmici, LONG produce 304,5453 bps simpli, SHORT 295,5447 bps simpli. La 100 bps rezultă 100,5017 și 99,5017. Diferența este mică pentru mișcări mici. Exponențierea unei medii logaritmice nu dă automat media randamentelor simple. Se măsoară eroarea pe direcții și se testează o etichetă aritmetică directă. Nu se aplică o conversie mecanică predicției.

**E75 · P0 · Proba economică decisivă.** În evaluare observator se fixează prospectiv grupuri de amplitudine cu limite stabilite pe trecut. Pentru fiecare simbol, sens, orizont, sesiune și traseu se compară BRUT prezis cu cel realizat la termen, apoi cu rezultatul executabil și cu cel al politicii de ieșire. Se verifică dacă grupele superioare depășesc grupele mici în NET după costuri pe aceleași ferestre și după controlul volatilității. Se păstrează propunerile refuzate separat, se folosesc blocuri temporale care țin cont de suprapunere și se raportează și volumul de oportunități acoperit. Se verifică inclusiv costul refuzurilor și reacția la schimbarea regimului. Dacă ordinea valorică dispare în perioade independente, predicția nu justifică majorarea volumului. Orice politică rămasă se compară pe capital comun cu restricțiile integrale. Nu există încă dovada istorică a monetizării alternativei B sau C.

## Ediția 16 · Probabilitatea primei atingeri și valoarea continuării

**E76 · P0 · Limite istorice din numărătorile agregate.** Am reconciliat rezultatele [C3 cu 17 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [C3 cu 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), brațele 1–3. În fiecare braț N = admittedEntries = winningTrades + losingTrades = hard21EligibleClosedCycles = suma exitReasons fără PARTIAL_ACTIVE_REDUCE. Zero poziții END_OF_WINDOW. După consolidarea economică pe poziție, L reprezintă numărul pierzătorilor, H numărul ieșirilor finale HORIZON. Fără a asocia arbitrar evenimentele, numărul pozițiilor pierzătoare terminate prin HORIZON este între max(0,H+L−N) și min(H,L).

| Braț | N | H | L | Pierzătoare cu ieșire HORIZON |
|---|---:|---:|---:|---:|
| 17 M30 | 160 | 145 | 83 | 68–83 |
| 17 M15 | 142 | 132 | 90 | 80–90 |
| 17 M15 cu pauză | 122 | 114 | 77 | 69–77 |
| 25 M30 | 188 | 162 | 108 | 82–108 |
| 25 M15 | 186 | 165 | 121 | 100–121 |
| 25 M15 cu pauză | 154 | 140 | 99 | 85–99 |
| Total descriptiv | 952 | 858 | 578 | 484–578 |

Cel puțin 83,74% dintre pierzători au ieșit la orizont. Dintre cele 858 ieșiri HORIZON, între 56,41% și 67,37% sunt pierzătoare. În cinci brațe limita inferioară depășește jumătate. La 17 M30 limita inferioară este 68/145. Există și minimum 280 de câștigători la orizont. Rulările se suprapun. Nici pierderea în EUR a acestei subpopulații, nici câștigul din ieșire anticipată nu sunt identificate. Motivul este cel atribuit de evaluator, în care [ieșirea la termen precedă verificarea stopului pe prima bară eligibilă](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1881).

**E77 · P0 · Semnificația încrederii.** [Program.cs 2864–2881](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2864) folosește implicit avantajul inițial rămas după redimensionare înmulțit cu fracția de bare rămase. Dacă există semnal eligibil, îl alege după simbol și scor, fără egalarea duratei rămase. Pentru un semnal intraday cu s = EdgeLcbBps / max(TrueCostBps,1), [formula motorului](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L653), încrederea s/(1+s) ajunge la 0,55 când s = 11/9, respectiv la 0,80 când s = 4. La cost 4 bps, acestea cer EdgeLcbBps de circa 4,89 și 16 bps. [Managerul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L142) folosește pragurile pentru inversare după minimum două bare sau derogare puternică. Nu există aici o estimare empirică a probabilității de inversare. Se păstrează pragurile de control până la validare separată.

**E78 · P1 · Experiment exact de continuare.** Starea curentă permite lichidare la +0,5R, unde R este distanța inițială până la stop în unități de preț. Pentru HOLD folosim 16 pași de câte ±0,125R cu probabilitate constantă p de urcare și pași independenți. Prima atingere a +1R sau −1R închide poziția. Traseele fără atingere sunt evaluate la pasul 16. Cost incremental unic de 0,02R pentru HOLD față de CLOSE, fără dublarea costurilor deja suportate. Propagare exactă cu fracții raționale, fără eșantionare. Coloana condiționată exclude traseele fără atingere.

| p pe pas | Țintă prima | Stop primul | Niciuna | Țintă condiționată de atingere | HOLD minus CLOSE |
|---|---:|---:|---:|---:|---:|
| 45% | 21,27% | 0,73% | 78,01% | 96,70% | −0,2011R |
| 50% | 33,23% | 0,24% | 66,53% | 99,30% | −0,0200R |
| 55% | 47,45% | 0,07% | 52,48% | 99,86% | +0,1381R |

Verificare independentă a mediei înainte de cost prin (2p−1) × durata medie / 8. La 45%, valoarea medie finală înainte de cost este încă pozitivă, +0,3189R, dar inferioară celor +0,5R disponibili acum. La 55%, pentru 1, 4, 8 și 16 pași rămași, diferența după cost este −0,0075R, +0,0300R, +0,0732R și +0,1381R. Nici probabilitățile, nici costul sau barierele nu provin din piață. Nu sunt praguri recomandate. Testul infirmă suficiența ratei de câștig condiționate de atingere.

**E79 · P0 · Protocol probabilistic propus.** La fiecare moment valid se salvează în replay numai informația disponibilă atunci. Se compară lichidarea imediată executabilă cu valoarea viitoare a fiecărei politici, la volum legal și pe aceeași bază de capital. Pentru cazul simplu se estimează trei probabilități care însumează 1, asociate primei ținte, primului stop și lipsei atingerii până la termen. Valoarea estimată este suma probabilităților înmulțite cu rezultatul monetar condiționat al fiecărei ramuri, minus valoarea lichidării imediate. Se includ gap, finanțare, costuri o singură dată și valoarea capitalului eliberat la compararea portofoliilor. Reducerile legale modifică starea. O ieșire obligatorie este tratată separat. Traseele incomplete și barele în care ordinea este necunoscută se raportează distinct, cu intervale pesimiste și optimiste. Nu se etichetează automat drept lipsă de atingere.

Înainte de modele complexe se compară frecvențele istorice disponibile prospectiv cu o estimare condiționată de timpul rămas, distanțe, volatilitate și cost. Se evaluează separat pe ferestre ulterioare scorul Brier multiclasă, suma pătratelor diferențelor între probabilități și indicatorii evenimentelor, plus calibrarea pe grupe. Comparație pereche pe aceleași poziții, apoi portofoliu integral cu restricții. Un scor mai bun fără beneficiu NET nu justifică promovarea. În cBot s-ar testa contoare agregate limitate în memorie și reconstrucție deterministă din istoric, cu test separat de paritate. Nu există încă dovada că se pot recupera toate stările din Cloud.

Repere metodologice pentru evenimente concurente și evaluarea probabilităților, [Austin, Lee și Fine](https://pubmed.ncbi.nlm.nih.gov/26858290/) și [Gneiting și Raftery](https://www.eecs.harvard.edu/cs286r/courses/fall10/papers/Gneiting07.pdf). Aplicarea la MXM este o ipoteză proprie de cercetare.

## Ediția 17 · Evenimente rare și amplitudinea monetizabilă

**E80 · P0 · Informație pierdută la două niveluri.** În [motorul C3](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L830) randamentul logaritmic raportat la volatilitatea estimată la intrare este limitat la ±4. Apoi [actualizarea RLS](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L1146) limitează eroarea la trei deviații reziduale estimate. Suma pătratelor utilizată la actualizarea dispersiei folosește eroarea deja limitată. PredictStdError aproximează incertitudinea mediei în model, fără a da pierderea maximă sau distribuția mișcărilor extreme. Pentru aceleași caracteristici și aceeași istorie anterioară, două etichete de același sens peste 4 produc aceeași actualizare, chiar dacă rezultatele monetare diferă. Este o proprietate a estimării robuste. Seria ulterioară de prețuri, volatilitatea și alți senzori pot conține suplimentar informații despre șoc. Nu extindem concluzia la tot ecosistemul.

**E81 · P1 · Experiment sintetic pe componenta de predicție.** Reproducere Python a unui model M15, H4. 2.000 de observații cu aceeași intrare standardizată (1,0,0,0,0,0), volatilitate pe orizont 50 bps, cost 4 bps, pondere 1/16, ancoră 15, uitare exp(−1/400), penalizare 0,5 × eroarea standard. Secvență de 19 rezultate +0,5 urmate de un rezultat negativ, repetată de 100 ori. Unitățile sunt multipli ai volatilității folosite la normalizare. Recurența scalară a fost verificată cu sistemul de șase dimensiuni rezolvat prin Cholesky la toleranță absolută 10⁻¹⁰. Greutatea finală este 24,8626, peste 20. Scorul testat este EdgeLcbBps la final, fără restul filtrelor de admitere. Media economică a seriei este calculată pe toate observațiile, LONG la termen, 10.000 × [exp(0,005z)−1] − 4 bps. Nu este performanța unei strategii.

| Șoc la fiecare 20 de observații | Scor final LONG, bps | Media NET la termen, bps |
|---|---:|---:|
| −2 | 8,2558 | +14,8046 |
| −4 | 8,2558 | +9,8790 |
| −8 | 8,2558 | +0,1744 |
| −12 | 8,2558 | −9,3380 |

Cu semne inversate modelul favorizează SHORT. Pentru 19 scăderi mici și un salt +12, media LONG este +3,1979 bps, iar SHORT −11,1979 bps. Pentru salt +4, LONG produce −17,6197 și SHORT +9,6197. Un salt favorabil rar poate domina multe pierderi mici și invers. Procesele sunt artificiale și nu estimează frecvențe istorice. Caracteristicile sunt fixate pentru a izola actualizarea. Nu presupunem că ar rămâne identice pe două piețe reale.

**E82 · P1 · Sensibilitate la ordonare.** Am permutat fiecare serie cu Random(i) pentru i de la 0 la 99 și am numărat evaluările finale cu direcție LONG și scor strict pozitiv. Au fost 100 de ordini, fără independență a eșantioanelor. Coloanele sunt controale de laborator.

| Șoc | Ambele limitări | Doar Huber | Doar limita ±4 | Fără ambele |
|---|---:|---:|---:|---:|
| −4 | 100 | 100 | 83 | 83 |
| −12 | 100 | 100 | 83 | 0 |

În comparația −2 cu −12 stările testate coincid exact doar în 39 de permutări. Identitatea din E81 pentru acest cuplu depinde de ordine. În comparația −4 cu −12 identitatea scorurilor cu plafon ±4 s-a verificat în toate permutările. Fără limitări s-au pierdut și 17 semnale finale LONG în seria cu medie pozitivă. Nu propun eliminarea protecțiilor. Aceste numere nu sunt tranzacții executate.

**E83 · P0 · Stop și realizabilitate.** Pentru seria cu −12, câștigul favorabil BRUT este 25,0313 bps, pierderea rară la termen 582,3547 bps. Presupunem că traseele favorabile nu ating stopul și că pierderile rare se execută fie la 100 bps, fie la 582,3547 bps. Cu 4 bps cost total uniform și q fracția condiționată a evenimentelor rare cu execuția mai slabă, media NET este 14,7797 − 24,1177q bps. Ea traversează zero la q ≈ 61,28%. Acesta este un prag al exemplului, fără estimare a probabilității istorice. În [replay](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L156) se aplică și rezerva și extrema M5. Cele două STOP_GAP din 89 stopuri ale E33 nu estimează q. Se păstrează separat scenariul de stres, execuția reconstruită și variația MID până la termen.

**E84 · P0 · Ce se poate verifica în rapoarte.** În [C3 17](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) sunt 67.655, 133.379 și 133.379 actualizări maturizate pe M30, M15 și M15 cu pauză. În [C3 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) sunt 84.430, 168.489 și 168.489. Fiecare braț are 14 valori effectiveObsByClassHorizon. Câmpurile slopeBetaByClassHorizon și standardErrorByClassHorizon sunt goale în cele șase rapoarte. [Exportul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L739) le construiește explicit goale. Nu sunt coeficienți zero. Numărul etichetelor afectate de fiecare limitare și contribuția lor monetară rămân necunoscute. Numerele egale de actualizări nu demonstrează identitatea stărilor interne.

**E85 · P0 · Experiment de infirmare.** În observator se păstrează predictorul robust. Se măsoară separat, pe grupe prospective, numărul, sensul, suma și pătratele excedentelor peste limite, înainte și după actualizarea Huber. Se evită dubla numărare a cazurilor atinse de ambele limite. Pentru randamentul simplu semnat r la orizont și prag pozitiv k cunoscut la decizie, identitatea exactă este r = clamp(r,−k,k) + max(r−k,0) − max(−r−k,0). Se estimează frecvența și mărimea fiecărei depășiri pe trecut, apoi se validează separat pe ferestre ulterioare. Nu se adună mecanic excedentele la scorul RLS, deoarece acesta nu estimează direct media trunchiată a randamentului simplu. Se compară cu un control bazat exclusiv pe volatilitate. Se repetă pe execuții cu stop, gap, costuri, volum minim și ulterior capital comun. Dacă predicția nu separă semnul excedentelor în afara eșantionului sau depinde de un singur episod, nu justifică selecția ori majorarea volumului. Se păstrează explicit expunerea negativă în evaluarea riscului. Cost inițial mic pentru contoare agregate, mai mare pentru reconstrucția traseelor, paritatea Cloud rămâne de testat.

## Ediția 18 · Compresie, redeschidere și valoarea rămasă după semnal

**E86 · P0 · Ce poate învăța C3 Trend înainte de expansiune.** [Motorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L514) maturizează întâi etichetele anterioare, dar exclude din formarea de etichete noi stările cu eficiența Kaufman sub 0,25 în cele trei variante Trend. Abia apoi standardizează caracteristicile și pune în așteptare randamentele viitoare. Prin urmare, o consolidare oscilantă sub prag poate fi absentă la originea exemplelor de antrenare. O compresie cu deplasare ordonată poate trece pragul. Filtrul specific CompressionRejects este al altei configurații, Arm3. Zero respingeri de acest tip în Trend nu măsoară absența compresiei.

Vectorul liniar de la liniile 557–599 folosește poziția în canal, retragerea în trend, eficiența, localizarea în bară, raportul de amplitudini și costul relativ. Nu include explicit ora, durata întreruperii, randamentul unui lider sau interacțiunea compresie × direcție. Există influențe indirecte prin învățare comună pe clasă, regim și orizont și prin selecția portofoliului. La celelalte caracteristici fixe, o schimbare a compresiei standardizate adaugă aceeași contribuție la predicția normalizată semnată, indiferent de semnul poziției în canal. O interacțiune care amplifică ambele sensuri trebuie testată separat.

**E87 · P0 · Ferestrele și prețul de intrare.** [Instantaneul M5](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L321) verifică ordinea, dar nu impune distanță de cinci minute între cele 49 închideri. [Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2174) păstrează barele convertite în buffer. Reproducere Python pentru trei caracteristici. Primele 48 închideri la 100, ultima la 100,01 sau 101. Maximul și minimul fiecărei bare sunt închiderea ±0,01. O pauză suplimentară de 16 ore înaintea ultimei bare schimbă durata dintre prima și ultima închidere de la 4 la 20 ore, cu aceleași valori calculate.

| Ultima închidere | Eficiență | Poziție brută în canal | ATR M5 scalat la o oră, bps | ATR H4 / cost 4 bps |
|---|---:|---:|---:|---:|
| 100,01 | 1 | 0,0722 | 6,9275 | 3,4638 |
| 101 | 1 | 7,2169 | 35,1555 | 17,5777 |

Doar al doilea caz trece pragul 8 al filtrului ATR H4, dacă se ajunge la acest filtru. Saltul de 1% este deja în preț. Un preț constant după intrare produce zero BRUT și pierderea costurilor. Datele anterioare închiderii sunt disponibile cauzal, însă această măsură nu dovedește expansiunea viitoare. Testul nu reproduce întregul flux sau o admitere.

**E88 · P1 · Contoare reale.** Din [17 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [25 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), trackAPrA2ExecutiveAuthority.intradayStructureTelemetry. Conform E26–E27, H8 nu trece warmup pe M15. Numitorul de mai jos reunește exclusiv cele patru rezultate H4 indicate și nu include respingerile de regim sau încălzire. LcbRejects include și direcția zero.

| M15 | ATR refuzat | LCB refuzat | Emise + suprimate | Total analizat | Proporție înainte de pauză |
|---|---:|---:|---:|---:|---:|
| 17 | 10.031 | 50.607 | 1.509 | 62.147 | 2,428% |
| 25 | 20.267 | 57.497 | 1.931 | 79.695 | 2,423% |

Ponderea refuzurilor ATR urcă de la 16,14% la 25,43%. Cu pauză rămân 665 și 890 de emisii. RegimeRejects are 302.420 și 365.579 evenimente, numărate înaintea buclei pe orizonturi. Acestea nu sunt tranzacții ratate. Ratele apropiate nu stabilesc egalitatea calității.

**E89 · P0 · Un semnal numit compresie poate măsura ieșirea din compresie.** [Observatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs#L804) pune vol_comp_breakout brut la zero când raportul deviațiilor pe 12 și 120 bare este cel puțin 0,70. Apoi [standardizează și activează](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalFactorDiscoveryEngine.cs#L630) la modulul scorului ≥1. Un zero brut cu medie anterioară pozitivă suficient de mare poate apărea ca SHORT activ.

Test sintetic pe 2.040 randamente orare pozitive, +1 bp cu excepția fiecărui al 60-lea, +60 bps. După primele 120 randamente se aplică formula brută, media și varianța exponențiale cu α = 1/168, minimum 24 observații. La final randamentul ultimelor patru bare este +63,0183 bps, condiția de compresie falsă, valoarea brută zero, media anterioară 0,8276 și scorul −2,1907. Toate cele 325 de activări înainte de maturizare în această construcție apar în afara compresiei. Cu perioadele 30 și 120 rezultă 582 și 167 activări, tot în afara ei. Standardizarea poate fi utilă ca măsură a schimbării stării. Concluzia privește interpretarea testului. Nu s-a demonstrat câte cazuri reale au această proprietate. Observatorul nu emite ordine C3. Aceeași distincție brut/standardizat trebuie verificată pentru overlap_momentum, cu fereastra fixă 12–16 UTC inclusiv.

**E90 · P1 · Recalculare istorică.** Din causalFactorDiscovery.Pairs, [C1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740) și cele două rulări C3 de mai sus, câte șase orizonturi de 4, 8, 16, 24, 48, 72 ore. Perechi pozitive din 18, observații MID suprapuse, universuri și perioade comune.

| Factor | BRUT pozitiv | NET raportat pozitiv | NET cu swap semnat pozitiv |
|---|---:|---:|---:|
| vol_comp_breakout | 5 | 0 | 0 |
| overlap_momentum | 3 | 0 | 0 |
| xs_rel_strength_24h | 16 | 2 | 3 |
| xs_rel_strength_120h | 1 | 0 | 0 |

Pentru forța relativă 24h toate mediile NET pozitive apar în universul de 13. În celelalte două universuri maximul NET raportat este −3,9578 și −4,8338 bps. Aportul ca informație auxiliară rămâne deschis. Niciun rezultat nu justifică activare sau eliminarea unui simbol.

**E91 · P0 · Proba de separare.** Observator cu stările compresie activă, prima ieșire din compresie, restul, plus indicator separat pentru redeschidere și date lipsă. Se păstrează momentul inițial al compresiei inclusiv sub pragul de eficiență, fără schimbarea politicii de tranzacționare. Se măsoară separat variația deja parcursă, amplitudinea absolută viitoare, semnul și NET de la prima cotație executabilă. Comparator cu același instrument, oră locală de sesiune, volatilitate trecută și cost. Se compară ferestre în timp real și în bare tranzacționate. Se testează apoi forța relativă 24h pe univers fix și interacțiunea dintre direcție și compresie, fiecare separat. Se respinge utilitatea monetară dacă avantajul se limitează la saltul anterior intrării, dispare după costuri ori nu se reproduce în blocuri temporale ulterioare. Pentru sezonalitate intrazilnică, reper metodologic [Andersen și Bollerslev, 1997](https://www.sciencedirect.com/science/article/pii/S0927539897000042). Rezultatele MXM necesită validare proprie.

## Ediția 19 · Ce informație se transformă în mișcare favorabilă

**E92 · P0 · Recalculare pe observații comparabile.** [Rulare 49722602028](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/49722602028), information.json blob 0216791891e70c099c7822fe7c5977d166558583, șapte verificări SHA256 locale trecute. [Cod la revizia rulării](https://github.com/mariancradulescu/mxm-quant-cloud/blob/dd9f4d0189b590bbedf0058b363cb8b9e7b5452f/src/Mxm.PathResearch/EstateCrossContext.cs). Studiu istoric distinct de C1–C3. Din 709 serii inventariate se folosesc aici media H1 a celorlalte referințe, apoi media H1 a piețelor suplimentare disponibile, apoi pentru țintă mișcarea ultimei bare fine minus media celorlalte din oră, întâi M15, apoi M5. Rezultatul este semnul predicției înmulțit cu randamentul între închideri H1 consecutive, în puncte de bază după înmulțirea valorilor raportate cu 10. Pentru fiecare pereche se ponderază diferența cu Matched. Toate predicțiile comparate sunt active. Selection începe la 1 mai 2026, Exposed la 1 august UTC. Cele cinci ținte comune sunt EURUSD, GBPUSD, US500, USDJPY și XAUUSD.

| Informație adăugată | Selection, 5 ținte, n și Δ pb | Exposed, aceleași 5, n și Δ pb | Exposed, 13 ținte, n și Δ pb | Δ direcții corecte pe 13 |
|---|---:|---:|---:|---:|
| Media externă H1 | 7.585 / −0,124 | 11.125 / +0,141 | 19.647 / +0,111 | +10 |
| Detaliu M15 | 7.579 / +0,272 | 11.111 / −0,146 | 19.540 / −0,398 | +39 |
| Detaliu M5 | 7.537 / −0,135 | 9.404 / −0,028 | 15.253 / +0,199 | 0 |

**E93 · P0 · Concentrare și schimbare de semn.** Media externă trece de la contribuție negativă pe fiecare dintre cele cinci ținte la pozitivă pe fiecare. Pe 13 ținte în Exposed, 9 cresc, media ponderată trece de la +0,430 la +0,541 pb, dar diferența cu ponderi egale pe simbol este −0,115 pb (AAPL.US −3,289 pb). SpotBrent și SpotCrude ca ținte însumează 2.005 observații și 86,3% din suma algebrică a îmbunătățirii. Excluzându-le doar din agregare rămân +0,017 pb pe observație. Aceasta nu identifică sursa informației și nu justifică selecția retrospectivă a petrolului. M5 are 7.722 direcții corecte în ambele variante, cu +0,117 → +0,316 pb. Cele opt ținte suplimentare contribuie în medie +0,565 pb. M15 are 9.891 → 9.930 direcții corecte, dar +0,540 → +0,142 pb. Eroarea pătratică medie agregată crește în toate trei comparațiile Exposed, peste controlul de predicție zero. Nu se însumează efecte pe populații diferite. Lipsesc seriile pereche pentru incertitudine pe blocuri, rotație și cost. Nicio estimare de profit sau confirmare independentă OOS.

**E94 · P1 · Sesiuni și relații.** În main, src/Mxm.PathResearch/RelationalAdaptiveValue.cs tratează SPY.US și QQQ.US pentru US500, NAS100 și US2000 pe M15/H1 și patru orizonturi. Din [inventarul nominal](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/48727742359), toate cele șase intersecții în același fus acoperă 32 h 16 min din 114 h 51 min, adică 28,09%. Aceasta delimitează sesiunea comună nominală. Persistența informației după închidere se măsoară separat, inclusiv vârsta ultimei cotații. Ferestrele cu discontinuități viitoare eliminate din evaluarea prețului trebuie numărate și evaluate în portofoliu dacă existau poziții. Reper metodologic [Lo și MacKinlay](https://www.nber.org/papers/w2960).

**E95 · P1 · Risc și predicție.** În src/Mxm.Core/CleanSlate/CrossMarketIntelligenceEngine.cs, liniile 175–232 și 303–320, produsul normalizat necentrat folosește închideri comune, dar precedentele pot avea ore diferite. Sub 20 de observații comune se întoarce zero. Nu am identificat expirare pe pereche în această citire. PortfolioCandidateRanker.cs, liniile 285–312, folosește relația pentru risc marginal pe traseul orar. Exemplu analitic cu două poziții LONG și riscuri 10 și 2, fără alte poziții. La corelație zero creșterea este √104 − 10 ≈ 0,198 față de 2 la corelație +1. Echivalarea informației absente cu zero poate favoriza candidatul în clasament. Nu demonstrează depășirea limitelor. În research/wave2eval/Program.cs traseul intraday ordonează prin ScoreLowerBound. Factorii comuni din Shadow și corelația contemporană nu dovedesc utilizarea unei predicții direcționale decalate la intrare. Se cer contoare pe decizie, intervale comune, vârstă, sensibilitate la relație necunoscută și factori recalculați fără țintă.

**E96 · P0 · Test de infirmare economică.** Control sintetic, 500 repetări cu 110 surse fără informație, câte 200 de încercări independente echiprobabile. Cea mai bună sursă atinge în medie 58,882% în selecție și 49,899% pe următoarele 200 de încercări independente (Python random, sămânță 20261221). Ilustrează efectul căutării, fără a estima eroarea MXM. În testul real se fixează înainte de evaluare sursele, întârzierile și criteriul de selecție. Se compară local, medie externă, surse selectate, control decalat pe zile cu aceeași sesiune. Se păstrează timpii identici și se disting predicțiile neschimbate, inversate, intrările și ieșirile evitate sau adăugate. La expunere unitară constantă, câștigul incremental după cost în pb pe observație este diferența mișcării semnate de la prima cotație executabilă minus diferența costurilor, cu spread contabilizat o singură dată. În portofoliu se refac separat ambele traiectorii cu capital comun de 300 EUR, volum legal, costuri, risc, reduceri, concurență și timp ocupat. Raportare pe blocuri săptămânale comune, inclusiv NET/ciclu, NET/oră de marjă, distribuție în R, DD și HARD21. Se respinge promovarea dacă plusul dispare după intrare, costuri sau pe blocuri ulterioare. Cost redus pentru agregate, mai mare pentru cele două replay-uri. Mai întâi trebuie recuperată cronologia deciziilor.


## Ediția 20 · Rezultatul pe ciclu, riscul rezervat și durata

**E97 · P0 · Verificare individuală istorică.** [Rularea anuală 49748176630](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/49748176630), [dovezi](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903). Recalculare cu Decimal din bloburile ef74acd73165914d2d7f0e753d14c434a7a23940, b147ea7144a05ef8fd5fa791ed4dd6ffa3fe5ecd, 12d6725dead5caa9aee1235d9c1afd39e7be5eb3. Toate 978 de rânduri complete reconciliază BRUT, spread, comision, conversie, slippage, finanțare și NET la toleranță 1e−18 EUR. Finanțarea cumulată și slippage raportate zero pe fiecare variantă. Trei alternative distincte de 300 EUR, cu posibile observații comune. Rezumatul f9690fe4b3cf6dca5d0d6d643ebca1d006af207c indică 10/15/10 execuții parțiale, zero poziții finale și zero intenții restante. Se analizează ciclurile complete, fără atribuirea separată a efectului reducerilor. Nu sunt registrele sigilate C1–C3.

| Variantă | n | Câștig mediu / pierdere medie absolută EUR | Raport realizat | Frecvență câștig / echilibru condiționat | NET EUR |
|---|---:|---:|---:|---:|---:|
| Donor | 212 | 0,801 / 1,680 | 0,477 | 63,68% / 67,71% | −21,19 |
| Search | 374 | 1,271 / 1,428 | 0,890 | 46,52% / 52,91% | −64,40 |
| Calibrated | 392 | 0,974 / 1,143 | 0,852 | 46,17% / 54,00% | −64,90 |

Echilibrul condiționat este pierderea medie absolută împărțită la suma celor două magnitudini medii NET menținute fixe. În 16/34/38 de cicluri BRUT pozitiv devine NET nepozitiv. Costurile reduc și restul rezultatelor.

**E98 · P0 · Asimetria rezultatelor.** R este InitialRiskEur la intrare. [Program.cs 650–701](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L650) reține maximul dintre riscul per unitate anterior și recalcularea la prețul de rezervă, inclusiv finanțarea adversă estimată. R poate diferi de pierderea la declanșarea stopului. Nu este capitalul integral, marja sau excursia adversă maximă.

| Variantă | Mediana valorii absolute NET/R | n cu rezultat absolut sub 0,10R și NET EUR | Restul, n și BRUT / cost / NET EUR | Câștiguri ≥0,25R / pierderi ≥0,25R în modul |
|---|---:|---:|---:|---:|
| Donor | 0,0322 | 179 / +47,23 | 33 / −57,61 / 10,82 / −68,43 | 0 / 10 |
| Search | 0,0475 | 272 / +23,86 | 102 / −64,65 / 23,61 / −88,26 | 7 / 20 |
| Calibrated | 0,0432 | 303 / +6,99 | 89 / −53,02 / 18,87 / −71,89 | 3 / 9 |

Niciun câștig final ≥0,5R, nouă pierderi de cel puțin 0,5R în modul. Grupul cu rezultat absolut cel puțin egal cu pragul are suma NET negativă pentru toate cele trei variante la 0,05, 0,075, 0,10, 0,125, 0,15 și 0,20R. Grupul mic nu rămâne pozitiv la toate pragurile. Clasificarea folosește rezultatul final, deci nu poate fi filtru la intrare. Fără traiectorii nu se poate determina atingerea anterioară a unei ținte.

**E99 · P1 · Diagnostic al amplitudinii terminale.** Înlocuind pur aritmetic BRUT cu valoarea sa absolută și păstrând costul, volumul și momentele, media rezultată este 0,953 / 1,172 / 0,902 EUR pe ciclu. În 25/59/67 de cazuri nici acest calcul nu acoperă strict costul. Doar 26/71/50 ating 2 EUR în acest calcul față de 9/32/22 efectiv. 2 EUR este reperul aritmetic E53 pentru exact 21 de cicluri și 42 EUR. Inversarea reală schimbă prețuri, risc, finanțare, ieșiri și concurență. Calculul nu este replay, plafon general sau predicție. Nu justifică mărirea expunerii.

**E100 · P0 · Durata.** Toate etichetele Horizon sunt 1. Durata măsurată între OpenedAt și ClosedAt variază. Medianele câștig / pierdere în minute sunt Donor 20,52 / 60,00, Search 59,99 / 59,99 și Calibrated 57,24 / 50,75. La Donor mediana pierderilor este mai lungă pe toate cele șase simboluri cu ambele rezultate, inclusiv EURJPY 96,22 față de 21,50. Unele eșantioane sunt mici. Ciclurile de minimum 60 minute sunt 67/172/140 și însumează −80,61 / −84,35 / −64,17 EUR. Suma acestui grup rămâne negativă la 55, 59, 61 și 65 minute. [Codul anual](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L705) permite ieșiri la țintă și stop, iar liniile 507–532 includ reevaluarea continuării. Atingerea țintei poate elimina devreme câștigătorii din populația rămasă. Rezultatul final al pozițiilor lungi ca durată nu măsoară pierderea evitabilă după minutul 60.

**E101 · P0 · Experiment prioritar.** Pe aceleași intrări, la 15/30/45/60 minute se includ numai pozițiile încă deschise și se compară lichidarea la prima cotație legală cu păstrarea după politica existentă. Diferența per ciclu este NET final sub continuare minus NET total la lichidare, cu părțile deja realizate comune și costurile viitoare distincte. Se separă pierderea existentă de cea ulterioară, câștigul cedat și recuperarea. Se înregistrează prima atingere executabilă a +0,25R, +0,5R, +1R și +2R față de stop, cu timp, ordine reală a cotațiilor și cenzurare explicită. Pentru ieșiri anterioare se continuă numai în observator independent. Se compară închidere integrală, reducere legală și continuare. La volum indivizibil se exclud reducerile imposibile. Se respinge schimbarea dacă diferența dispare după costuri, în blocuri ulterioare sau în portofoliul comun cu realocare. Se păstrează DD, HARD21 și anul complet. Analiza agregată este ieftină, simularea necesită cronologia executabilă. Fără time-exit universal.


## Ediția 21 · Costul mișcărilor mici și valoarea continuării

**E102 · P0 · Corecție de interpretare pentru E98.** Cele 978 de cicluri din E97 au fost regrupate folosind |BRUT| < 0,10 × InitialRiskEur. Criteriul anterior |NET| < 0,10R răspunde la întrebarea despre rezultate finale mici, dar mută observațiile chiar prin efectul costului analizat. Ambele clasificări sunt retrospective. Niciuna nu descrie predicția disponibilă la intrare sau maximul din timpul poziției.

| Variantă | n după BRUT | BRUT EUR | Cost EUR | NET EUR | Cost / suma BRUT semnată | NET mediu EUR |
|---|---:|---:|---:|---:|---:|---:|
| Donor | 177 | 71,19 | 38,62 | +32,57 | 54,25% | +0,1840 |
| Search | 269 | 38,95 | 49,28 | −10,33 | 126,51% | −0,0384 |
| Calibrated | 300 | 24,37 | 45,63 | −21,26 | 187,24% | −0,0709 |

Raportul privește surplusul agregat după compensarea câștigurilor și pierderilor brute. Nu este proporția fiecărui profit plătită brokerului. Spread / comision în EUR, în aceeași ordine, 19,03 / 19,59, 17,94 / 31,34 și 17,33 / 28,30. Conversia este sub 0,003 EUR pe grup. Finanțarea și slippage raportate zero. În Calibrated, trecerea de la criteriul BRUT la NET introduce 11 cicluri cu +16,8016 EUR și elimină 8 cu −11,4480 EUR. Această schimbare de populație explică trecerea de la −21,2616 la +6,9880 EUR. Costul median în R pe toate ciclurile fiecărei variante a fost 0,00978 / 0,00960 / 0,00935. Un cost tipic de ordinul 0,01R poate consuma aproape întregul avantaj mediu de 0,01R BRUT chiar dacă amplitudinile individuale sunt mai mari.

**E103 · P1 · Productivitatea necesară.** 42 EUR este doar reperul de diagnostic E53, nu obiectiv acceptat. La capital inițial de 300 EUR, fără compunere în săptămână, numărul aritmetic este plafonul superior întreg al lui 42 împărțit la media NET pozitivă în EUR, incluzând pierderile. Cu mediile grupurilor |NET| sub 0,10R din E98 rezultă 160 / 479 / 1.822 de cicluri. Cu selecția după BRUT rezultă 229 pentru Donor și nicio soluție pozitivă prin simpla repetare pentru celelalte două. Aceste medii folosesc rezultate cunoscute ulterior. La R fix de 3 EUR și medie NET +0,05R rezultă 280 de cicluri. La R fix de 15 EUR și aceeași medie rezultă 56. Nu se recomandă majorarea riscului. În realitate media în EUR este media produselor dintre R individual și NET/R individual, inclusiv covarianța. Trebuie verificate separat frecvența legal finanțabilă, dispersia, riscul simultan și DD. O medie pozitivă nu garantează atingerea sumei.

**E104 · P0 · Traiectorii recuperate separat.** [Studiu istoric #1221](https://github.com/mariancradulescu/mxm-quant-cloud/pull/1221), manifest 0c0d393384232582e99440cd1cef34ec6995cd09, feedback b876eeeca58ec5d6cf5d39bd2afa5b090e317ac7. Recuperate 26 fragmente monetare din OBSERVER_ENRICHED_COMMON, 13 cicluri diferite de cohorta E97. În intervalul deschidere inclusiv până la închidere exclusiv, 441 observații, 10 necunoscute, 428 perechi poziție–timp cu valoare cunoscută distincte după deduplicare. Minimele și maximele tuturor pozițiilor reproduse cu abatere sub 1e−8 EUR. Valoare condiționată egală cu FloatingLiquidationEur minus comisionul de intrare. Dintre cinci pierderi, patru au trecut pe plus la momente observate înainte de cererea de închidere, numai două au depășit +0,02R. P7855 și P8107 au avut 8 și 4 momente peste acest nivel, maxime +0,43165 și +0,41174 EUR, rezultate −0,3552 și −0,0958 EUR. P8243 a ajuns la cel mult +0,03831 EUR în observații, a coborât la −4,18547 și a închis la −2,62828 EUR. Nicio poziție nu are marcaj cunoscut ≥+0,04R strict înaintea cererii. La cerere P3433 ajunge la +0,0541R. Lipsesc tickurile intermediare. Nu se poate deduce că ținte superioare nu au fost atinse sau că o lichidare ar fi fost posibilă la aceste valori.

**E105 · P1 · Sensibilitatea ieșirii.** Prima observație cunoscută din minutul care începe la 15 minute de la execuție, strict înaintea cererii de închidere, este disponibilă în opt cazuri. Diferența NET final minus marcaj este pozitivă în cinci, suma −0,568 EUR. Fără P8243 suma ar fi +1,044 EUR. Aceeași verificare la 30/45/60 minute are doar 4/2/1 perechi. Excluderea este diagnostic de influență, fără modificarea eșantionului de bază.

A doua verificare folosește semnul invers, marcaj de ieșire minus NET final. Prima depășire sau egalare înainte de cerere, apoi următorul moment observat în cel mult 60 secunde până la cerere inclusiv. Diferențele însumate pentru pozițiile atinse sunt următoarele.

| Prag | Cazuri | La atingere EUR | La observația următoare EUR |
|---|---:|---:|---:|
| +0,010R | 6 | +0,153 | +0,131 |
| +0,020R | 4 | +0,698 | +0,449 |
| +0,025R | 2 | −0,021 | −0,213 |
| +0,030R | 1 | −0,596 | −0,557 |

La +0,020R, marcajul următor ar sacrifica 0,904 EUR față de final pe P3433. Rezultatul agregat depinde puternic de P7855, cu +0,729 EUR. Praguri exploratorii, observații condiționate fără dovada execuției, eșantion mic și deja expus. Nicio regulă propusă spre activare.

**E106 · P0 · Decizia de cercetare.** Se separă trei estimări pe cotații executabile. La intrare se estimează avantajul BRUT față de cost și riscul rezervat. În timpul poziției se estimează valoarea incrementală NET a continuării față de lichidarea actuală, separat pentru poziții care au avut profit și pentru cele care nu au avut. La nivel de portofoliu se măsoară valoarea realocării după eliberarea marjei. Control cu aceeași intrare și volum, aceleași costuri deja plătite, costuri viitoare specifice, apoi replay comun. Reducere numai unde ambele volume sunt legale. Se resping pragurile care schimbă semnul la întârziere, la omiterea unei poziții dominante sau în perioade ulterioare. Rămân deschise traiectoriile complete E97, țintele până la 2R și C1–C3.


## Ediția 22 · Riscul inițial, prognoza la intrare și ieșirea efectivă

**E107 · P0 · Reconciliere de poziții.** [Aceeași rulare anuală ca E97](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/49748176630), directorul evidence/annual-donor-consolidation la 030ae7d002fbcce72d7acf1923bf9ec065624903. Din cele trei fișiere cu sufixul -closed.json (bloburi 82615127cca931a05c1a03b4ce96602d617c864d, e949633f16a17a9fe19aebacc10918888c444b12, ac4479dc20cbe76891afcdf9b7863d3f9555863a) am legat 1.013 fragmente de 978 de cicluri prin identificator, volum, NET și ora închiderii terminale. Fiecare poziție are exact un fragment terminal. Sumele includ toate reducerile poziției, grupate după motivul terminal.

| Motiv final | Donor n / NET EUR | Search n / NET EUR | Calibrated n / NET EUR |
|---|---:|---:|---:|
| Ținta monetară atinsă | 130 / +98,19 | 113 / +171,12 | 124 / +138,29 |
| Sursă monetară curentă necunoscută | 49 / −38,75 | 129 / −82,71 | 105 / −34,46 |
| Reevaluarea economică a continuării | 29 / −78,01 | 94 / −85,90 | 92 / −58,67 |
| Protecție globală proiectată | 4 / −2,62 | 38 / −66,91 | 71 / −110,06 |

Stopul nu apare ca motiv terminal. Aceasta nu demonstrează că nu a fost atins sau că protecțiile au provocat pierderile. Șase dintre cele 130 de cicluri Donor închise la țintă au NET nepozitiv. Cele 35 de reduceri aparțin la 34 de poziții. La opt poziții semnul ultimului fragment diferă de semnul întregului ciclu. NET al reducerilor singure este −4,56 / −4,89 / −1,87 EUR. Efectul incremental al reducerilor cere replay fără reducere, cu aceeași stare inițială.

**E108 · P0 · Ce măsoară R.** În [RobustDistribution.cs 136–151](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L136), ținta pornește din media ponderată a prețurilor BID proiectate, ajustată pentru SHORT. Componenta structurală a stopului este scala înmulțită cu suma a două medii zilnice de cuantile empirice de ordin 90%, pentru mișcare adversă și eroare absolută. [Program.cs 109–143](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L109) adaugă la distanța de rezervă de două ori maximul istoric al salturilor absolute observate între valori succesive valide pe aceeași parte a cotației, acumulat pe simbol. Nicio expirare în această actualizare. În ramura implicită stopul inițial și prețul de rezervă coincid. Ramura SeparateQuoteGapGeometry permite diferențiere. La execuție se păstrează riscul mai mare dintre rezervarea anterioară și reevaluare. Un salt vechi poate mări numitorul R și reduce volumul finanțabil. Nu am izolat contribuția sa în EUR pentru fiecare poziție. Acesta este un mecanism anual istoric, distinct de C3.

**E109 · P0 · Legătura dintre estimare și rezultat.** Index Donor e63861870ca4154be287a4f0c4e1bd433bfffdc7. Am citit și verificat cardinalitatea a 194 din 202 fragmente de admitere. Lipsesc 191, 193–196 și 199–201 din cauza erorilor de transfer. Nu am recalculat toate digesturile. Din 190 cereri cu revalidare și verificarea limitelor, 182 se leagă de cicluri complete. Am verificat ID, simbol, direcție, orizont, volum, timpii de cerere și execuție, maturitatea anterioară, media ponderată din scenarii și NewRiskEur față de InitialRiskEur. Lipsesc estimările pentru 16 USDJPY, 13 ETHUSD și 1 SpotBrent. Nu extrapolăm asupra celor 212 sau asupra C1–C3.

Pe cele 182, riscul a crescut la revalidare în 86 de cazuri cu 3,10 EUR însumat, fără a reprezenta risc simultan. Mediana raportului MeanEur/R este 0,04987. La 160 din 182, LowerMeanEur este sub 0,10R. Numele LowerMean nu certifică o limită statistică garantată.

| Estimare NET ponderată la execuție | n | Sumă estimată EUR | Sumă LowerMean EUR | BRUT realizat EUR | NET realizat EUR | Câștiguri |
|---|---:|---:|---:|---:|---:|---:|
| Sub 0,10R | 145 | +116,07 | +80,56 | +24,72 | −5,50 | 93 |
| Cel puțin 0,10R | 37 | +133,10 | +117,74 | −4,07 | −17,63 | 21 |

**E110 · P0 · De ce nu este o eroare simplă de prognoză.** [RobustDistribution.cs 163–182](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L163) distinge distribuția la termen și experiența ciclurilor complete. Cele 37 sunt integral din prima categorie. 14 s-au închis înainte de AuthorityEnd și 23 după. Proporția medie ponderată în interiorul scenariilor cu NET pozitiv este 86,18%, față de 21/37 cicluri pozitive, rezultate cu reguli de ieșire diferite. Suma previziunilor nu este profit promis sau simulare de portofoliu. La celelalte 145 există 121 estimări la termen (NET final +5,46 EUR) și 24 din cicluri maturizate (−10,96 EUR). Nu reprezintă comparație randomizată.

În grupul de 37, 18 cicluri la țintă aduc +29,96 EUR, 12 cu sursa monetară necunoscută −15,29 EUR și 7 prin reevaluare −32,30 EUR. GBPUSD contribuie −19,73 EUR în 12 cicluri. Fără acestea, suma descriptivă este +2,10 EUR. Nicio excludere retrospectivă recomandată. Concluzia stabilă este că pragul singur nu a asigurat randamentul în eșantionul disponibil. Nu se poate atribui deficitul doar costurilor, stopului sau predicției.

**E111 · P0 · Proba de separare.** În observator se fixează la execuție prețul țintă, stopul declanșator, prețul de rezervă, vârsta și originea saltului maxim, volumul minim și ales, riscul și marja, distribuția NET și termenul inițial. Se păstrează separat rezultatul ipotetic la termen la prima cotație executabilă validă, rezultatul la prima barieră și ciclul gestionat complet. Se raportează absența cotației sau conversiei și durata până la disponibilitate. Diferența între estimare și prima măsură verifică prognoza, iar celelalte diferențe localizează efectul barierei și managementului. Impactul asupra portofoliului cere apoi trasee distincte cu fonduri și protecții comune. Separat se compară stopul inițial și rezerva în aceleași unități fără relaxarea protecției. Se respinge orice aparent câștig produs doar prin micșorarea numitorului R, excluderea cazurilor cu date lipsă sau selecția unui singur simbol. Prioritate pentru sursele monetare necunoscute și cele șapte reevaluări.


## Ediția 23 · Sursa monetară, estimarea la termen și managementul

**E112 · P0 · Cauza observată la cerere.** [Evaluarea 49748176630](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Reconciliate E97 și E107 cu 2.464 rânduri din toate cele 21 de fragmente management, SHA-256 verificate față de indexuri. Cheie variantă, poziție și milisecunda cererii. Fiecare dintre cele 283 de închideri CURRENT_MONETARY_SOURCE_UNKNOWN are diagnostic simultan. Sunt 169 perechi simbol–moment, 170 dacă includem direcția. 87 apar într-o variantă, 53 în două, 30 în trei. Doar 26 de date UTC. Variantele reprezintă portofolii alternative. Nu se cumulează sumele în EUR.

| Diagnostic la cerere, n / NET final EUR | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Expiră doar partea opusă dintre BID și ASK | 18 / −15,60 | 42 / −41,36 | 30 / −12,87 |
| Expiră doar partea cerută dintre BID și ASK | 12 / −4,99 | 37 / −23,40 | 36 / −10,60 |
| Expiră ambele | 15 / −10,29 | 40 / −13,99 | 31 / −6,02 |
| Fără expirare directă, conversie a monedei cotate indisponibilă | 1 / +0,71 | 6 / +0,77 | 4 / −0,44 |
| Fără expirare directă, conversie pentru comision indisponibilă și refuz de cost | 3 / −8,57 | 4 / −4,74 | 4 / −4,53 |

Primele trei rânduri includ și 1 / 3 / 6 cazuri cu conversie indisponibilă, respectiv. Partea necesară lichidării era cunoscută în 112 cazuri, incluzând 90 cu partea opusă expirată. StopObserved fals în toate 283, fără garanție în intervalele neobservate. Din 287 de diagnostice, trei survin după cereri de protecție globală deja în așteptare și unul repetă indisponibilitatea după o cerere deja emisă. Originea expirării în sesiune, activitate redusă sau lacună tehnică rămâne neidentificată.

**E113 · P0 · Cererea și execuția.** [Program.cs, Tick](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L587). Motorul grupează actualizările cu aceeași milisecundă, apoi procesează ceasul coincident înainte de Tick. Direct cere ambele părți acoperite, necroșate și vechi de cel mult 30 s. La tranziția în necunoscut, sistemul poate cere închiderea chiar cu BID valid pentru LONG sau ASK valid pentru SHORT. Nu eliberează capital la cerere. Ramura direcțională cere actualizarea ulterioară a părții de lichidare și cotație monetară completă pentru decontare. Latența mediană până la execuție a fost 4,783 / 5,655 / 5,388 s. Peste 30 s au fost 3 / 7 / 4 cazuri. Maxim 85,703 s în fiecare variantă. Prima cotație eligibilă nu a fost verificată independent tick cu tick.

| Subgrup cu marcaj condiționat | n | NET la cerere EUR | NET final EUR | Diferență EUR |
|---|---:|---:|---:|---:|
| Donor | 17 | −15,43638 | −15,28280 | +0,15358 |
| Search | 42 | −41,21465 | −41,35782 | −0,14317 |
| Calibrated | 30 | −12,64722 | −12,86914 | −0,22193 |

Marcaj = ConditionalFloatingEur minus comisionul de intrare rămas plus NET al reducerilor anterioare. Finanțare contabilizată zero. Partea observată avea vechime mediană 9,007 s, maximă 29,865 s. Prețul nu este garantat executabil. În aceste 89 de cazuri pierderea agregată era aproape integral prezentă la cerere. Pentru restul de 194 diferența rămâne necunoscută. Rezultatul nu măsoară valoarea menținerii poziției după restabilirea datelor.

**E114 · P0 · Prognoza și selecția.** Aceleași 194/202 fragmente de admitere accesibile ca la E109. Reproduse cele 37 de intrări Donor cu MeanEur ≥ 0,10 × InitialRiskEur. Toate provin din 9 zile UTC între 14 și 23 octombrie 2024, cu 13 perechi de intervale de poziție suprapuse. Din 212 intrări Donor, 174 sunt în octombrie 2024 și 38 în septembrie 2025.

116 fragmente money Donor consecutive 00151–00266, digesturi verificate. Pentru 22 există marcaj la AuthorityEnd, calculat din FloatingLiquidationEur după costuri de ieșire minus comisionul de intrare. Nicio reducere până atunci. Toate 22 au marcaj sub media anticipată. Estimare +86,24940 EUR, marcaj −34,26034 EUR (8 pozitive), final −35,24700 EUR. Fără GBPUSD rămân 14, cu +61,48940 / −14,57830 / −15,48971 EUR. Control descriptiv. Alte 14 au închis înainte de termen. A cincisprezecea a cerut închiderea cu 39,419 s înainte de termen și a executat după acesta, fără marcaj valid la termen. Selecția pe supraviețuirea poziției poate elimina câștiguri rapide. Nu certifică eroarea necondiționată a prognozei.

**E115 · P0 · Cele șapte reevaluări.** Șase zile, fără suprapunere între cele șapte poziții. Toate valorile sunt EUR. La cerere sunt incluse reducerile deja realizate și costurile rămase conform E113. Ultima coloană măsoară ore între termen și cerere.

| Poziție | Simbol | Estimare | La termen | La cerere | Final | Ore |
|---|---|---:|---:|---:|---:|---:|
| P19539 | EURJPY | +4,86 | +1,23 | +1,94 | +1,96 | 2 |
| P21676 | EURJPY | +3,44 | +0,94 | +0,94 | +0,96 | 0 |
| P22265 | EURJPY | +13,83 | −6,94 | −7,90 | −7,87 | 5 |
| P22658 | GBPUSD | +8,90 | −6,80 | −6,80 | −6,88 | 0 |
| P24291 | XAUUSD | +3,11 | −1,79 | −1,00 | −0,99 | 1 |
| P25943 | GBPUSD | +2,72 | −7,89 | −7,89 | −7,86 | 0 |
| P33402 | XAUUSD | +2,41 | −6,95 | −11,64 | −11,62 | 2 |
| Total fără rotunjiri intermediare | | +39,26613 | −28,21168 | −32,36043 | −32,29884 | |

Diferențe succesive −67,47781 / −4,14875 / +0,06159 EUR. Fără P33402 variația dintre termen și cerere devine aproximativ +0,54 EUR. Fără cele două GBPUSD, estimare +27,65 și marcaj la termen −13,51 EUR. Șase din șapte au avut marcaj pozitiv până la termen inclusiv, niciuna ≥ +0,10R în punctele observate. Nu sunt extreme tick cu tick. La P19539 realocarea a fost refuzată la reducere și la închiderea finală. La P24291, GBPUSD P24429 a fost cerut la execuția închiderii, executat 2,462 s mai târziu și a încheiat cu +1,77 EUR. Contribuția incrementală necesită traseu pereche cu același capital.

**E116 · P0 · Risc și transfer.** La cele 37 de intrări, revalidarea crește riscul în 16 cazuri cu 0,75377 EUR cumulat, dintre care trei din cele șapte cu 0,23365 EUR. Nu sunt expuneri simultane sau măsuri ale componentei salturilor. StopAlreadyReached fals la toate cele 37 de execuții. [Geometria istorică](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L137) distinge opțional declanșatorul de rezervă. Revalidarea singură nu identifică distanța structurală.

În [wave2eval actual](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1848) lipsa barei M5 poate duce la folosirea ultimei închideri M5/H1 în evaluarea adversă. FloorGuard poate aștepta o bară nouă și folosi extrema adversă a barei de revenire. Această convenție de stres diferă de un prim tick executabil. Nu atribuim C1–C3 sau cBot regula istorică de 30 s.

**Proba următoare.** Prioritate pentru reconstrucția la termen inclusiv după ieșirea timpurie și pentru prima barieră, apoi comparația traseelor cu și fără realocare. Distinge ultimul preț, vârsta fiecărei părți, conversia, protecția și eligibilitatea execuției. Păstrează în memorie starea minimă pe simbol, reconstruită cauzal la restart, fără dependențe externe. În replay izolat se injectează expirarea unei singure părți, a ambelor, a conversiei și revenirea cu salt. Se verifică lipsa execuțiilor pe preț vechi, capitalul blocat și DD inclusiv flotant. Cost mic pentru teste sintetice, ridicat pentru replay integral. Se respinge avantajul care dispare la costuri complete, la eliminarea dependenței de un singur episod sau prin includerea cazurilor lipsă. Nicio modificare a protecțiilor.

## Jurnal de reconciliere

| Ediție | Obiect | Rezultat | Pas rămas |
|---|---|---|---|
| 1–5 | G01–G05, R01–R08, E01–E29 | Sinteză inițială a verificărilor și limitelor | Reproducere pe revizia de lucru, fără a confunda testul izolat cu integrarea |
| 6 | E30–E32 | Inspecție statică, recalculări agregate și exemple sintetice | Replay pereche, apoi portofoliu și validare separată |
| 7 | E33–E36 | Costul stopului și prima atingere verificate pe cod, agregate și exemple sintetice | Replay cauzal și efectul asupra admiterii rămân deschise |
| 8 | E37–E40 | Reproducere sintetică a opririi calibrării, controlul regimului | Atribuire istorică pe cheie și test prospectiv |
| 9 | E41–E45 | Acoperire Shadow, recuperare și falsificare sintetică | Verificare pe ID și execuții comparabile |
| 10 | E46–E51 | Observator, ponderare, ordine, regim și swap | Validare temporală și monetară pe portofoliu |
| 11 | E52–E56 | Capacitate, frecvență și rollover | Portofoliu și registre temporale |
| 12 | E57–E59 | Rotație, marjă și costuri | Admitere comună și țintă executată |
| 13 | E60–E63 | Costuri, rezultat BRUT și direcție | Identificare pe intrări și rute FX |
| 14 | E64–E69 | Amplitudine, ceas, spread, limitare | Predicții înghețate și execuții pe ID |
| 15 | E70–E75 | Calibrare și amplitudine | Valoare marginală pe grupe prospective |
| 16 | E76–E79 | Probabilități și decizia de continuare | Calibrare și valoare monetară pe poziție |
| 17 | E80–E85 | Mișcări rare și limitări RLS | Incidență și valoare după stop |
| 18 | E86–E91 | Compresie, sesiuni și forță relativă | Testul avantajului după intrare |
| 19 | E92–E96 | Informație între piețe și sesiuni | Valoare incrementală executabilă |
| 20 | E97–E101 | 978 de cicluri, rezultat în R și durată | Valoarea continuării după intrare |
| 21 | E102–E106 | Costuri sub 0,10R și marcaje pe 13 poziții | Verificare pe trasee executabile |
| 22 | E107–E111 | Riscul rezervat și estimarea la execuție | Prognoză la termen versus ciclu gestionat |
| 23 | E112–E116 | Diagnostice la cerere și marcaje la termen | Prima barieră și traseele pereche |

În ediția 23 am recalculat local date istorice. Fără recompilare .NET, retestare Track C sau desigilarea registrelor C1–C3.
