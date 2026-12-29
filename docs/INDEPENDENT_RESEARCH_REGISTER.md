## Ediția 137 — E521–E522 | 29 decembrie 2026

Continuare E519–520, aceeași cohortă Calibrated 49748176630 de 41 cicluri, 14–15 oct 2024. [Sursa imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Reutilizare probă E136, E519_E520_evidence.json SHA256 57d1360e726db9ef1a41b06eebcc7f896c5457ea61d577e5cc5b97cdd15a04c2 verificată identică cu conținutul arhivei locale E136. Nu sunt date independente sau noi execuții. Z este valoarea gestionată până la primul termen (NET deja închise, MARK+cash pe rest); R reprezintă riscul rezervat integral. Corecție de prezentare E520: clasele T_raw/R sub 0,10, [0,10;0,20), [0,20;0,30), >=0,30 sunt 9/16/9/7; totalurile 9 sub 0,10 și 25 sub 0,20 din registru rămân corecte.

### E521 · Separarea discrepanței frecvenței pozitive de cea a magnitudinilor

Fiecare ciclu are aceeași pondere în amestecul distribuțiilor de fill (ponderi scenariu în interiorul ciclului). p=P(NET>0), G=medie condiționată pe pozitive, L=media magnitudinii pe nepozitive (zero inclus), m=pG−(1−p)L. Pe realizat Z sau NET terminal, înlocuim cu q,H,K. Identitatea exactă simetrică (medierea celor două ordini de schimbare a frecvenței și payoff-ului): m_real−m_pred = (q−p)(G+H+L+K)/2 + (H−G)(p+q)/2 − (K−L)(2−p−q)/2. Aceasta este descompunere contabilă, nu efect cauzal sau test al calibrării: payoff-ul politicii gestionate nu e obligatoriu payoff-ul barierei inițiale.

Grup | p model | G/L model EUR | win Z | G/L Z EUR | win final | G/L final EUR
---|---:|---:|---:|---:|---:|---:
41 | 81,81% | 2,271100/2,036774 | 46,34% | 1,317812/1,348781 | 53,66% | 1,644307/1,521458
33 C=0 | 83,17% | 2,501783/2,121449 | 39,39% | 1,699477/0,945730 | 48,48% | 2,077992/0,980794
8 C!=0 | 76,21% | 1,232551/1,789742 | 75,00% | 0,490871/5,379290 | 75,00% | 0,487814/6,117106

Contribuții simetrice per ciclu în EUR, ordine frecvență / câștig condiționat / pierdere condiționată: toate 41 la Z −1,236946/−0,610837/+0,247149, la final −1,052051/−0,424560/+0,166265; C=0 final −1,332312/−0,278974/+0,389784; C!=0 final −0,058032/−0,563042/−1,055756. În grupul cu C nenul, frecvența pozitivă realizată (75%) este descriptiv apropiată de cea modelată (76,21%), dar câștigul mediu final e doar 39,6% din cel modelat, iar pierderea medie 3,42× cea modelată. În grupul fără C, discrepanța negativă dominantă este frecvența rezultatelor pozitive, nu exagerarea medie a pierderii. Agregarea ascunde mecanisme opuse; descompunerea pe grupuri nu se adună automat la cea pe cohortă (ponderi condiționate diferite). Normalizarea per R conservă contrastul: C=0 final componente −0,070965/−0,009474/+0,016484 R; C!=0 −0,002857/−0,023459/−0,034766 R. Nu se transformă p NET în probabilitatea pur direcțională a prețului. Test: reconciliați p/G/L pe exact aceeași politică și execuție, apoi pe perioade disjuncte cu același univers și risc.

Control descriptiv înaintea costurilor: 25/41 BRUT pozitiv, 22/41 NET pozitiv, trei treceri BRUT pozitiv→NET nepozitiv, toate în grupul C=0. În C!=0 BRUT −7,747966, NET −9,307330; șase pozitive atât BRUT cât și NET, G/L BRUT 0,665178/5,869518, raport 0,113328. Acest grup nu este salvat de eliminarea costurilor în contabilitatea pe traseu fix. Nu înseamnă că costurile nu influențează semnalul, selecția sau managementul.

### E522 · Riscul monetar și randamentul normalizat pot conduce la concluzii diferite

Pe cicluri, y_i = NET_i sau Z_i sau MeanEur_i; z_i=y_i/R_i. Identitate aritmetică: sumă y_i = n * medie(R) * medie(z) + n * Cov_pop(R,z). Nu este replay cu risc egal, volumul nu se poate scala liber; R include rezervă de risc, nu doar SL. Toate 41: R mediu 18,473660 EUR. În prognoza fill medie z=0,079240R, termen produs medii +60,018043, contribuție cov +0,973197, total +60,991239. La Z medie z=+0,001769R, produs medii +1,339786, contribuție cov −5,974541, total −4,634755. La final medie z=+0,015846R, produs medii +12,002009, cov −4,734961, total +7,267048. Semnul mediei rezultatelor normalizate poate diferi de semnul sumei monetare. În C!=0, R mediu 16,521162; risc mediu la șase câștiguri 13,958061 vs la două pierderi 24,210467. La final produs medii −4,058680, cov −5,248650, total −9,307330. În C=0 final produs medii +16,964148, cov −0,389770, total +16,574378. Diferențele nu reprezintă profit recuperabil sau recomandare de risc fix; apariția depinde de contract, ofertă, stop și capital disponibil. Test: reconstrucție pe fiecare lot legal la același ceas, comparare monedă/risc/marjă-ore, apoi optimizare marginală cauzală în portofoliu unic cu aceleași protecții; ipoteza de dimensionare economică invalidă cade dacă nu persistă avantajul alternativ pe date independente.

Diagnostic secundar de ordonare (fără inferență statistică): pe 418 perechi câștigător/pierzător NET final, concordanța p calibrat este 0,377990 (egalități la jumătate); în 134 perechi din același simbol 0,402985. MeanEur/R 0,555024, respectiv 0,447761. Acestea măsoară ordonarea payoff-ului gestionat pe două zile, nu AUC validat al predicției barierei, nici capacitatea pur direcțională; perechile refolosesc poziții. Nu utilizați inversarea scorului sau un filtru pe aceste cifre. Codul și calculele brute în probă E137.

---

## Ediția 136 — E519–E520 | 29 decembrie 2026

Extindere E513–518 la toate cele 41 de cicluri executate modelat în 14–15 octombrie 2024, Calibrated 49748176630, termeni proiectați. Nu CompactAlpha sau produs curent. [Arhiva imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Recitire 64 admissions 00000–00063 (8192 rânduri) și 24 money 00151–00174 (3072), cardinalități conform indexurilor a5955650676808c5f05bb16e7b3e6b88e42c5255 / 10625295ad580ce7bf3e0eb92517fec08774e950; bloburi sursă din GitHub în manifest. Feedback 12d6725dead5caa9aee1235d9c1afd39e7be5eb3, closed ac4479dc20cbe76891afcdf9b7863d3f9555863a. Diagnostic pe aceeași cohortă retrospectivă, neindependentă; nu OOS. Extrase binary64, SHA256 index păstrate ca metadate, nu recalculate aici.

### E519 · Contribuția descriptivă după primul termen are semn opus în cohorta extinsă

Join Id cu ROBUST_FILL_DISTRIBUTION_REVALIDATION, JOINT_PATH_FILL_REVALIDATION, ROBUST_FILL_OVERLAPPING_GATES: câte unul pentru fiecare ciclu; AuthorityEnd=OriginAt+3600000, At revalidare=OpenedAt și NewRiskEur=InitialRiskEur în toate 41. Money pe ID: 41 REQUEST_OPEN/41 OPEN_FILL/44 REQUEST_CLOSE/44 CLOSE_FILL, 3 reduceri parțiale (P19474/P19542/P19681), zero finanțare. Total CashDelta din fill-uri pe ID reproduce NET complet (eroare max 8,9e−16 EUR). Marca individuală la un MARK = cumulat CashDelta al fill-urilor anterioare ordinalului (inclusiv comision intrare și eventuale reduceri) + FloatingLiquidationEur pe volum rămas. Nu deduceți iar costul ieșirii. 3270 apariții MARK, 3240 cunoscute/30 necunoscute în viața pozițiilor. Pentru 21 ClosedAt>AuthorityEnd: câte un MARK exact la AuthorityEnd cu volum cunoscut și valoare cunoscută; cele 20 deja închise folosesc NET final. Notați Z acest rezultat gestionat până la primul termen; diferența D=NET final−Z. MARK nu este fill retroactiv, sumele pe ID la momente diferite nu sunt equity sau scenariu portofoliu alternativ.

Grup | n | suma Mean fill | suma Z | NET final | D
---|---:|---:|---:|---:|---:
Toate | 41 | 60,991239 | −4,634755 | +7,267048 | +11,901803
Închise până la termen | 20 | 24,889719 | +6,510650 | +6,510650 | 0
Menținute peste termen | 21 | 36,101520 | −11,145405 | +0,756397 | +11,901803
GBPUSD | 18 | 14,742394 | −14,564331 | −15,792133 | −1,227802
EURUSD | 10 | 21,789373 | −0,447429 | +2,876146 | +3,323574
EURJPY | 13 | 24,459472 | +10,377004 | +20,183035 | +9,806031
C nenul | 8 | 4,107308 | −7,813352 | −9,307330 | −1,493978
C zero | 33 | 56,883932 | +3,178597 | +16,574378 | +13,395781

În 21 menținute, 11 Δ pozitive însumează +18,965171, 10 negative −7,063369. Z pozitiv 10/21→NET pozitiv 13/21, trei pierderi devin câștiguri (P19401/P21211/P21347), niciun câștig nu devine pierdere. Pe toate 41 Z pozitiv 19/41, final 22/41. E517 rămâne valid pentru cei doi martori, dar nu se generalizează la politica de continuare: segmentul ulterior contribuie pozitiv descriptiv pe cohorta completă. Diferența față de prognoza fill la Z este −65,625994, la final −53,724192; nu este eroare de calibrare pură, deoarece payoff-ul politicii gestionate până la termen poate diferi de payoff-ul primei bariere, inclusiv închideri pentru sursă necunoscută. Nu atribuiți D exclusiv algoritmului, efectului de reînnoire sau timpului; nu resimulați prin adunare nici disponibilitatea capitalului, nici intrările ulterioare. Test: reconstruiți regula inițială exactă cu traseu de cotații, apoi un comparativ cauzal cu succesorul pe portofoliu unic, costuri/riscuri și HARD21 neschimbate.

### E520 · Ponderea pozitivă și ținta monetară nu sunt echivalente; geometria pe cohorta întreagă

Recuperare T_raw=max(ScenarioNetEur)−C, unde C=CalibrationCorrectionEur, R=InitialRiskEur. În toate 41 T_raw>0 și multiplicitatea exactă a lui max în reprezentarea binary64 egală cu TargetScenarios>0, conform mecanismului E201/E240 și JointPathOpportunity.cs înghețat blob a601508224ae637a53a8337bbd7008d80cc3f49c L88–118,149–185. Nu este preț TP, nici raport R:R fizic pur după SL; R este risc monetar rezervat integral. T_raw/R median 0,162892, interval 0,018402–0,416486, 9/41 sub 0,10 și 25/41 sub 0,20 (praguri descriptive, nu recomandări); mediana MeanEur/R=0,067052. La C nenul median T_raw/R 0,068776, toate 8 sub 0,10; la C zero median 0,195146. Pe simbol GBPUSD 0,126619, EURUSD 0,150751, EURJPY 0,273784. Eșantion selecționat, categorii dependente de ofertă, fără atribuire cauzală a raportului.

Distribuție ponderată la fill: P(NET>0) medie 81,8122%, P(NET−C>0) 79,1720%, masă la payoff-ul TARGET (suma ponderilor la max) 31,3525%; masa pozitivă non-TARGET 50,4596 pp. La C nenul: 76,2056%, 62,6747%, 55,6542%, respectiv 20,5514 pp. Scenariile nu sunt frecvențe independente. Ponderea pozitivă nu înseamnă probabilitatea de încasare a întregii ținte. La toate 41 maximul MARK cunoscut al ciclului înainte/la AuthorityEnd este sub T_raw; dacă includem și NET terminal pentru cele 20 închise până la termen, 5/41 au observație monetară >=T_raw. Șase au motiv terminal TARGET înainte/la termen (5 NET>=T_raw, P21998 NET 0,716337 vs T_raw 0,749437), zece TARGET ulterior (doar P21078 NET>=T_raw); motivul TARGET poate proveni din succesor și alte condiții executabile. MARK omite traseul intraminut, FX/costul/volumul pot varia, ieșirile pentru sursă necunoscută cenzurează traseul efectiv. Nu pretindeți că ținta inițială nu a fost atinsă în piață sau că modelul supraestimează probabilitatea doar din această comparație. Test: estimați separat p(TARGET), p(STOP), payoff TERMINAL, probabilitatea de execuție înainte de cenzurare și câștig/pierdere condiționat, pe politică exactă, folosind date cauzale și eșantion separat; apoi verificați contribuția per risc, marjă-ore și frecvența comună. Nicio propunere de schimbare a pragurilor sau eliminare a simbolurilor.

---

## Ediția 135 — E517–E518 | 29 decembrie 2026

Continuare fără restart E515–516; diagnostic retrospectiv AnnualMonetaryBook Calibrated 49748176630, nu CompactAlpha/produsul actual. Sursa imutabilă [030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Feedback 12d6725dead5caa9aee1235d9c1afd39e7be5eb3, închideri ac4479dc20cbe76891afcdf9b7863d3f9555863a, management-00000 3ccf124f6db440e8b547abb587513a26bf2a2a7b; admissions 00030/31/33/40/48/51, money 00162–165/167–169. Join pe Id, PositionId, volum, clock, revalidarea distribuției și operanzii Path. Calcule binary64, EUR. Martorii pozitivi P20807/P20876/P21672 aleși retrospectiv pentru aceleași simbol, sens, orizont și suport de calibrare. Nu e eșantion independent.

### E517 · Separarea adversității în orizontul inițial de continuarea gestionată

P21144 și P21479 GBPUSD SHORT H1, 3000 unități, risc inițial 24,853529 și 23,567405. Ambele au un singur fragment terminal, motiv MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE, cerere ECONOMIC_CONTINUATION. La termenul AuthorityEnd (15 oct 08:00:15/13:00:15 UTC), MARK autentificat money-00165 blob 717ef9377ad69b8b9407e0cddc904dcb6083fbe0 și 00168 blob 8ecc00cf8f60b79db87b018ee8f139dfdd903d0c, volum integral și finanțare zero. Marca NET a ciclului = FloatingLiquidationEur minus comisionul de intrare deja contabilizat (0,082625/0,082561). Rezultă −7,156344 și −3,602236; NET terminal −8,494456/−3,739756, diferență ulterioară −1,338113/−0,137521. Suma −10,758580 era deja la primul termen (87,94% din pierderea finală absolută −12,234213). BRUT final −11,739035, costuri 0,495178; costurile nu sunt cauza exclusivă. Marca este observație modelată, nu fill disponibil retroactiv, nici profit recuperabil. La P21144 HoldLowerEur la 08:00:15 +0,486369, comparația cu alternativa EURJPY deja finanțabilă +1,483408; HOLD + alternativa 1,969777, reducere 1000 cu aceeași alternativă 1,807654. Nu deduceți că reducerea a fost obligatorie. P21479 nu are un asemenea rând comparativ recuperat la primul termen. Program.cs înghețat 970d6477cee09a6c3076ec4e825cb99e7531f753 blob 14ba6771590b4eb8f9561a1bf56ec5e480dd02d3 L489–532 permite successor la același H și reînnoire Source cu stop nerelaxat; L706–714 testează bariere pe partea executabilă. Expirarea nu obligă CLOSE dacă există succesor și nu e pending.

Pe MARK observate înainte sau la AuthorityEnd (incluzând eventual marcajul fill), 61/61 cunoscute per pierzător: maxim/minim NET P21144 +0,247969/−7,239507, P21479 −0,082561/−3,602236. După termen, 62/61 cunoscute, maxime −5,808131/−3,024978 și minime −10,858665/−6,954469. Nu sunt extreme tick-complete. Nu dovedește imposibilitatea atingerii unei ținte între marcaje. Martorii P20807/P20876/P21672: realizat +0,082551/+0,605494/+0,733833, închidere după 13,67/18,02/40,48 min; primul source-unknown, ceilalți țintă monetară. Aceeași direcție nu implică același traseu. Concluzie: ipoteza exclusivă că pierderea a fost produsă după primul termen este infirmată pentru cele două cazuri; nu se atribuie exclusiv semnalului sau gestiunii. Test: reconstruiți separat traseul exact al barierei inițiale, inclusiv cotă executabilă și ordine de atingeri, față de traseul reînnoit, pe toate cazurile, înainte de orice modificare. Fără time-exit universal.

### E518 · Suport comun concentrat și schimbarea distribuției NET

Distribuțiile la fill ale celor 5 martori (admissions 00030/31/33/40/48/51): corecția C este adăugată identic tuturor scenariilor (JointPathOpportunity.cs blob a601508224ae637a53a8337bbd7008d80cc3f49c L150–185). Pondere pozitivă = sumă ponderi pentru NET>0; fără C = NET−C>0. R = risc inițial rezervat, nu pierdere garantată sau distanță pură SL.

Id | Mean fără C | C | Mean cu C | p fără→cu C | NET final/R
---|---:|---:|---:|---:|---:
P20807 | −0,411127 | 0,581636 | 0,170509 | 54,78→73,73% | +0,004709
P20876 | −0,338518 | 0,654811 | 0,316293 | 51,77→72,34% | +0,033382
P21144 | +0,178557 | 1,085444 | 1,264002 | 70,06→79,94% | −0,341781
P21479 | −0,451093 | 1,258689 | 0,807596 | 52,57→73,14% | −0,158683
P21672 | −0,119741 | 0,410617 | 0,290876 | 50,15→71,51% | +0,087781

Toate folosesc exact aceleași 7 ID-uri calibratoare, ROBUST_GRAPH-P15073 (11 oct) și șase ANNUAL_PATH_CALIBRATED (14 oct). Pondere normalizată P15073 63,32/65,17/59,95/61,49/60,24%; EffectiveDays 1,8675/1,8314/1,9238/1,8998/1,9195. Pe cei doi pierzători, media ponderată a diferențelor pereche 8,215933/8,360243; aportul unic la media ponderată 7,064339/7,020903 EUR; media renormalizată a celorlalte șase 2,875296/3,477493. Eliminarea sursei unice din 11 oct pe set fix ar lăsa o singură zi de origine, iar guardul L158 cere minimum două zile: corecția pe această ramură nu s-ar activa. Nu este resimulare a selecției sau argument pentru ștergerea sursei. HistoricalManagedPolicyTransferCertified=false. Este problemă de suport/concentrare și comparabilitate, nu dovadă de look-ahead; LatestAvailableAt precedă fill. Cei trei martori pozitivi au același suport concentrat, deci nu separă rezultatele prin concentrarea singură.

Pentru pierzători, raport între câștigul mediu condiționat și pierderea medie condiționată din scenarii NET calibrate 0,6542/0,7359; prag p break-even 60,45/57,61%, ambele sub p modelat. La marca H1, masa scenariilor calibrate ≤ marcă 3,83/8,10%, fără corecție 4,53/10,68%. Nu este p-value, deoarece marca și payoff-ul barierei nu coincid obligatoriu, cohorta este selectată retrospectiv și scenariile sunt dependente. În fiecare caz distribuția include rezultate mai negative decât marca. Nu confundați probabilitatea de scenariu cu win rate realizat și nu deduceți că pierderile erau imposibile. Dev: verificare walk-forward pe perioade disjuncte a calibrării condiționate de politică, geometrie și suport; leave-one-origin/day/source-policy-out ca diagnostic, nu filtru obligatoriu. Comparatoare pe aceleași decizii și apoi replay portofoliu comun cu costuri, DD și HARD21; testați eroarea predicției barierei inițiale separat de efectul succesorului. Dacă performanța predictivă și economică persistă cu suport divers și pe date independente, ipoteza de fragilitate economică a calibrării este infirmabilă. Nu se propun parametri, excluderi sau modificări în produs.

---

## Ediția 134 — E515–E516 | 29 decembrie 2026

Continuarea cohortei E513–514, 41 execuții modelate în Calibrated, 14–15 octombrie 2024. Aceleași surse și limitări. Join pe Id cu JOINT_PATH_FILL_REVALIDATION.Operands și ROBUST_FILL_DISTRIBUTION_REVALIDATION, feedback pe Id și Reason terminal prin PositionId. Cod înghețat 970d6477cee09a6c3076ec4e825cb99e7531f753, research/AnnualMonetaryBook/JointPathOpportunity.cs blob a601508224ae637a53a8337bbd7008d80cc3f49c L107–185 și Program.cs 14ba6771590b4eb8f9561a1bf56ec5e480dd02d3 L489–530,706–714. Fără intervenții în produs.

### E515 · Separarea estimării inițiale, a timpului rămas și a calibrării

4191 apariții de scenarii, 111 origini temporale distincte reutilizate. Numărări brute, nu probabilități: 1483 TARGET, 2705 TERMINAL, 3 STOP, zero Ambiguous. Nu deduceți de aici rata stopurilor pe piață. OrderedRemainingShadow.RemainingMatchedMass=1 pe fiecare ciclu. Sume EUR pe cicluri, LegacyMeanEur 56,191007, OrderedLowerMeanEur 56,191007, RemainingLowerMeanEur 55,703788. Efectul agregat al proiecției pe timpul rămas față de Legacy este −0,487219, estimare mai mică pe 27/41. Modelul conservă anvelopa primei bare parțiale. Nu este traseul ulterior efectiv. Pentru fiecare poziție MeanEur la revalidare = LegacyMeanEur + CalibrationCorrectionEur cu eroare binary64 sub 2e−15. Suma corecțiilor +4,800233, rezultat prognozat 60,991239. Durata reală modelată diferă: 21 ClosedAt > AuthorityEnd de la revalidare, inclusiv 2 depășiri sub o secundă, 12 depășiri peste o oră. Nu atribuiți automat depășirile unui defect, pot exista reînnoiri, tranșe sau latență. Reproducerea ieșirii ipotetice pe ținta și stopul inițial cere secvența executabilă, termenii și ordinea atingerilor, inclusiv după ieșirea efectivă. Nicio sumă de mai sus nu reprezintă profit recuperabil.

### E516 · Raport câștig/pierdere pe cohorta cu ajustare nenulă

8 din 41 cu CalibrationCorrectionEur nenul. În grup, suma estimată înainte −0,692925, după +4,107308 EUR. Pondere medie scenarii NET pozitive 62,67%→76,21% calculată prin suma ponderilor unde ScenarioNetEur−correction>0 respectiv ScenarioNetEur>0. Rezultat gestionat 6/8 pozitive (+2,926883), 2 pierderi P21144 −8,494456 și P21479 −3,739756, total −9,307330. Patru schimbări de semn ale mediei din negativ în pozitiv P20807/P20876/P21479/P21672, 3/4 pozitive realizate dar NET −2,317877. P21144 avea deja medie pozitivă. Celelalte 33 fără ajustare: prognozat +56,883932, realizat +16,574378, 16/33 pozitive. Discrepanța persistă în lipsa corecției. Grupări post-selecție, două zile dependente, fără inferență cauzală despre dezactivarea calibrării sau îmbunătățirea anticipată a rezultatelor. Test Dev: reconciliați prima divergență pe P21144/P21479 și perechile pozitive, tot universul disponibil, cu separarea predicției terminale de efectul gestiunii.

---

## Ediția 133 — E513–E514 | 29 decembrie 2026

Diagnostic istoric exploratoriu, AnnualMonetaryBook Calibrated 49748176630, separat de CompactAlpha. GitHub 030ae7d002fbcce72d7acf1923bf9ec065624903, evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00000.json până la 00063 inclusiv (8192 rânduri), index a5955650676808c5f05bb16e7b3e6b88e42c5255, feedback 12d6725dead5caa9aee1235d9c1afd39e7be5eb3, închideri ac4479dc20cbe76891afcdf9b7863d3f9555863a. Primele două date UTC cu cereri (14–15 octombrie 2024), fereastră extinsă după inspecția primelor 32 fragmente. Nu e OOS. Termeni proiectați, fără execuții broker sau modificări în produs.

### E513 · Cât se schimbă distribuția între cerere și revalidare?

Selectați JOINT_REQUEST_OPEN înainte de 16 oct 00 UTC. JOINT_ACTUAL_LEGAL_VOLUME potrivit pe At, Symbol,H,Side,Units,LowerMeanEur,LowerLog=LowerExpectedLog. Apar evaluări multiple, dar o singură distribuție distinctă (ScenarioNetEur,ScenarioWeights,MeanEur) per cerere după această potrivire. Nu folosiți prima evaluare la volum identic fără potrivirea scorurilor. ROBUST_FILL_DISTRIBUTION_REVALIDATION unic pe Id, RequestedAt=At cerere, Units identic. Ponderi nenegative, sumă 1 și medie ponderată reconciliată cu MeanEur la 1e−8. Pondere pozitivă = suma ponderilor cu ScenarioNetEur>0, verificată și față de PositiveProbability la cerere. Toate 41 ciclurile din feedback în interval reconciliate, OpenedAt=At revalidare. O a 42-a cerere P20294 cu OPEN_INTENT_TERMINAL_REFUSAL, MeanEur 2,940995→2,803407, fără atribuire de PnL. E247–248 deja tratează riscul individual. Nu confundăm revalidarea distribuției cu decizia finală.

Pe 41 execuții, suma MeanEur 60,943770→60,991239, 21 creșteri și 20 scăderi, suma diferențelor absolute 1,648155 EUR. Suma LowerMeanEur 48,008506→48,127744. Pondere pozitivă medie neponderată între cicluri 81,15%→81,81%. BRUT realizat 17,025785, cost contabilizat 9,758737, NET 7,267048 EUR, 22/41 pozitive (53,66%). Nu deduceți costuri încă o dată din estimările de scenariu NET. Sumele prognozelor nu sunt equity sau promisiuni de profit. Arhiva nu identifică aici prima apariție a informației înaintea cererii, iar intervalul nu acoperă propunerile eliminate înainte de JOINT_REQUEST_OPEN.

### E514 · Eterogenitate pe zile, simboluri și motiv terminal

14 oct: 20 cicluri, pondere pozitivă la revalidare 89,19%, realizat 8/20, NET +3,166974 EUR. 15 oct: 21, 74,79%, 14/21, +4,100074 EUR. Pe simbol (n, suma MeanEur la revalidare, NET gestionat): GBPUSD (18, +14,742394, −15,792133), EURUSD (10, +21,789373, +2,876146), EURJPY (13, +24,459472, +20,183035). Suma fără EURJPY −12,915988 este sensibilitate contabilă, nu resimulare ori criteriu de eliminare.

Join Id=PositionId pe unică tranșă CompletesRoundTrip, atribuire descriptivă a NET întreg pe Reason terminal. FORECAST_MONETARY_TARGET_REACHED 16/16 pozitive +31,463947 EUR, CURRENT_MONETARY_SOURCE_UNKNOWN 4/18 −7,321724, PROJECTED_GLOBAL_HELD_PENDING_PROTECTION 0/1 −0,165035, MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE 2/6 −16,710140. Motivul este cunoscut ulterior, nu constituie predictor sau efect cauzal. Scenariile de preț și ciclurile gestionate pot avea politici de ieșire diferite. Diferența 81,81% vs 53,66% nu dovedește singură eroare de calibrare. Test următor: reconstruiți pe aceleași ID-uri rezultatul sub regula exactă a scenariilor la fill, separat de traiectoria gestionată și de situațiile cu sursă necunoscută. Fără înlocuirea cotațiilor lipsă cu rezultate favorabile, fără relaxarea protecțiilor. Extindeți pe date separate înainte de generalizare.

---

## Ediția 132 — E511–E512 | 29 decembrie 2026

Revenire la datele istorice, fără modificare produs. Rulare 49748176630, bloburi complete-cycle-feedback Donor/Search/Calibrated ef74acd73165914d2d7f0e753d14c434a7a23940, b147ea7144a05ef8fd5fa791ed4dd6ffa3fe5ecd, 12d6725dead5caa9aee1235d9c1afd39e7be5eb3 recitite din GitHub. Alternative distincte, date suprapuse, DECLARED_CURRENT_TERMS_MODEL_REPLAY. Program.cs AnnualMonetaryBook la 970d6477cee09a6c3076ec4e825cb99e7531f753, blob 14ba6771590b4eb8f9561a1bf56ec5e480dd02d3. Acest motor istoric nu este experimentul CompactAlpha E509–510.

### E511 · Localizarea intervalului observabil

L482–485: construcția listei la at%Hour=15000. L621–623 cere cotație ulterioară cererii, L693–701 înregistrează fill modelat și reține ForecastOrigin dacă pozitiv, altfel offer.At, separat de ora deschiderii. Nu echivalați OriginAt cu RequestedAt fără join. Toate 978 înregistrările au Horizon=1, OriginAt%3600000=15000, OpenedAt>OriginAt, ClosedAt>OpenedAt. Intervalul Δ=OpenedAt−OriginAt, în ms, mediană media celor două valori centrale, P95 rang ceil(0,95n).

Braț | n | origini temporale distincte | min | mediană | P95 | max
---|---:|---:|---:|---:|---:|---:
Donor | 212 | 171 | 1 | 551,5 | 4947 | 23316
Search | 374 | 299 | 1 | 636,5 | 7136 | 51125
Calibrated | 392 | 338 | 2 | 803,5 | 6293 | 23316

Nicio întârziere de ordinul orelor între aceste două câmpuri pentru executate. Nu se măsoară vechimea informației, timpul până la originea orară, intențiile neexecutate, prețul pierdut sau latența brokerului. L211 Panel.State(at−15000,at) în Build nu justifică deducerea unei întârzieri economice fixe de 15s la toate ramurile.

### E512 · Control al explicației prin latență

Prag descriptiv Δ≤1000 vs >1000 ms, fără recomandare operațională. Donor 136/76 NET −15,6342/−5,5591. Search 228/146 NET −30,5118/−33,8909. Calibrated 227/165 NET −79,4058/+14,5060. În ultima variantă la prag 500 ms populația peste prag are NET −1,04. Pe grupuri comune (simbol,sens,zi UTC de origine) cu ambele categorii la 1000 ms, numărați grupuri în care media NET peste prag depășește media NET sub sau la prag: 12/25,22/48,26/52. Cu NET/InitialRiskEur: 11/25,25/48,28/52. Date dependente și selecție pe execuții. Fără concluzie de avantaj cauzal al întârzierii.

Extindere E497: cheie unică (Symbol,Side,Horizon,OriginAt) Search vs Calibrated, 220 perechi, 215 la exact aceeași milisecundă de deschidere (133 volum identic, 82 diferit). Din cele 18 schimbări de semn NET, 17 au același OpenedAt. Suma |ΔNET| 112,657093 din 119,181879 EUR pe aceste 215. Nu este profit recuperabil. Ora de deschidere diferită nu este necesară pentru aceste divergențe. Prețurile, volumele, tranșele, stările de cont și ieșirile trebuie reconciliate înaintea atribuirii. Următorul test Dev: măsurați variația prețului executabil și a avantajului estimat între origine, cerere și fill pe aceleași ID-uri, păstrând separat cererile refuzate. Estimarea mișcării consumate anterior originii necesită observații cauzale anterioare, nu extrema aleasă retrospectiv. Fără extrapolare la produsul curent.

---

## Ediția 131 — E509–E510 | 29 decembrie 2026

Diagnostic sintetic, fără intervenții în produs. CausalCompactAlphaSignalEngine.cs main 02f7cfed5fb2512555ae00e9f9b154dafc2b4bb0. Extindere E508. Regula de confirmare este experimentală, nu o cerință descoperită în cBot. Reproducere NumPy: pentru fiecare secvență de mai jos porniți independent de la prefixul E503–504 până la return res inclusiv. Nu este rulare C#, nici test al portofoliului. Rezultate la mid cu 5 bps debitați per tranzacție, fără stop, rezervare, cost variabil, execuție sau reinvestire.

### E509 · Termen comun și separarea efectelor

Pentru primul semnal opus eligibil t până la ora 240 după schimbarea impusă, comparați intrare acum cu intrare la t+d numai dacă aceeași direcție e eligibilă atunci. Nu se cere continuitate între momente. Ieșire în ambele brațe la t+24. Deci 24−d ore de expunere în brațul întârziat. Nicio tranzacție la semnal dispărut, zero NET pentru acea origine. Diferență medie pe toate originile = suma NET imediat cu semn schimbat pentru omise / N + suma diferențelor pe păstrate / N. E508 seed 508, drift descendent 72h: pentru d=1,3,6,12 h diferențe −10,79 / −16,54 / −19,00 / −31,68 bps. Pentru 24h: +24,10 / +34,41 / +41,32 / +48,79, dar toate mediile finale rămân negative. Durata viitoare a regimului nu e cunoscută la decizie.
```python
rng=np.random.default_rng(508)
r=rng.normal(0,.001,(T,N))
r[-120:]+=.0003
p0=100*np.cumprod(1+r,axis=0)
eps=rng.normal(0,.001,(264,N))
for pulse in [0,24,48,72,264]:
 drift=np.full((264,1),.0003)
 drift[:pulse]=-.0003
 noise=np.vstack([np.ones(N),np.cumprod(1+eps+drift,axis=0)])
 b=calc(0,0)
 def side(k):
  x,g,e,s=b[k]
  return np.sign(g*x)*((abs(x)>=.45)&(5/s<=.2)&((abs(g*x)-.25*e)*s>5))
 m=side(0)==1
 ss=np.stack([side(k) for k in range(253)])
 first=ss[:241]==-1
 i=np.flatnonzero(m&first.any(0))
 t=first[:,i].argmax(0)
 q=10000*(1-noise[t+24,i]/noise[t,i])-5
 print(pulse,len(i),round(q.mean(),2))
 for d in (1,3,6,12):
  keep=ss[t+d,i]==-1
  v=10000*(1-noise[t+24,i]/noise[t+d,i])-5
  skip=-q[~keep].sum()/len(i)
  lag=(v[keep]-q[keep]).sum()/len(i)
  assert np.isclose(skip+lag,(v*keep).mean()-q.mean())
  z=v[keep]
  print(d,len(z),sum(z>0),*(round(x,2) for x in [z.mean(),(v*keep).mean(),skip,lag,skip+lag,v.mean()]))

```

### E510 · Selecția poate aduce informație și totuși să coste mai mult decât recuperează

Exploratoriu, d=6 după E509, 3 seeds × 2 sensuri inițiale, 512 istorii per grup, aceleași inovații între brațe. Controlul aleator este așteptarea exactă a selecției uniforme după aceeași întârziere cu același număr păstrat în fiecare grup. Nu este strategie executabilă anticipat. Toate mediile în bps per oportunitate inițială, inclusiv 0 la omise. Win rate doar pe tranzacțiile ipotetice luate.

Durată drift opus | păstrate/N | imediat | confirmare | aleator întârziat | win imediat → confirmat
---|---:|---:|---:|---:|---:
24h | 144/326 | −69,67 | −25,46 | −25,79 | 7,98% → 9,03%
48h | 703/1003 | −10,08 | −8,89 | −15,25 | 44,57% → 39,83%
72h | 899/1217 | +51,11 | +30,09 | +24,96 | 79,13% → 80,42%
264h | 1276/1695 | +68,14 | +37,53 | +37,22 | 90,03% → 87,15%

72h: selecția bate aleatorul întârziat cu 5,13 bps dar pierde 21,02 vs intrare imediată (−1,33 omiteri, −19,69 întârziere pe păstrate, raportate la N). Ambele sensuri ale comparației în toate 6 grupurile. 24h: +44,22 vs imediat, numai +0,33 vs aleator întârziat, semn mixt pe grupuri. Numitorii diferă între lumi, orizontul viitor e impus artificial, grupele nu sunt independente. Nu se estimează probabilitatea regimurilor reale sau HARD21. Nu modificați timpii din produs pe aceste rezultate. Dev: măsurați întâi cronologia reală a fiecărei confirmări, motivul refuzului, semnalele pierdute și efectul asupra capitalului, cu d stabilit înainte de validare, termene fixe și separat orizonturi realiniate, fără selecție pe viitor.

```python
out={k:[] for k in (24,48,72,264)}
for seed in (508,509,510):
 for sign in (1,-1):
  rng=np.random.default_rng(seed)
  r=rng.normal(0,.001,(T,N))
  r[-120:]+=sign*.0003
  p0=100*np.cumprod(1+r,axis=0)
  eps=rng.normal(0,.001,(264,N))
  for pulse in [24,48,72,264]:
   drift=np.full((264,1),.0003)
   drift[:pulse]=-.0003
   noise=np.vstack([np.ones(N),np.cumprod(1+eps+sign*drift,axis=0)])
   b=calc(0,0)
   def side(k):
    x,g,e,s=b[k]
    return np.sign(g*x)*((abs(x)>=.45)&(5/s<=.2)&((abs(g*x)-.25*e)*s>5))
   m=side(0)==sign
   ss=np.stack([side(k) for k in range(253)])
   first=ss[:241]==-sign
   i=np.flatnonzero(m&first.any(0))
   t=first[:,i].argmax(0)
   q=sign*10000*(1-noise[t+24,i]/noise[t,i])-5
  
   for d in (6,):
    keep=ss[t+d,i]==-sign
    v=sign*10000*(1-noise[t+24,i]/noise[t+d,i])-5
    out[pulse].append([len(i),keep.sum(),q.sum(),v[keep].sum(),keep.mean()*v.sum(),sum(q>0),sum(v[keep]>0),-q[~keep].sum(),(v[keep]-q[keep]).sum()])
for pulse,L in out.items():
 n,k,q,z,a,w,b,skip,lag=np.sum(L,axis=0)
 print(pulse,n,k,q/n,z/n,a/n,(z-a)/n,w/n,b/k,skip/n,lag/n,[(round((r[3]-r[4])/r[0],2),round((r[3]-r[2])/r[0],2)) for r in L])
```

---

## Ediția 130 — E507–E508 | 29 decembrie 2026

Diagnostic sintetic, fără intervenții în produs. Main CausalCompactAlphaSignalEngine.cs 02f7cfed5fb2512555ae00e9f9b154dafc2b4bb0 L334–364,544–605,710–843,899–916. Distingeți memoria statistică, semnul beta, scorul pieței și eligibilitatea finală. Nicio propunere de schimbare a parametrilor.

### E507 · Memoria coeficientului nu măsoară latența semnalului

Pentru o contribuție existentă la SumWSY/SumWSS/SumW, factor la fiecare nou ceas acceptat cu clasa activă = 1−1/(1500H). Timpul teoretic de înjumătățire log(0,5)/log(factor) este 12476,3 / 24953,0 / 49906,3 pași pentru H12/24/48. Nu ore calendaristice garantate. Contribuțiile noi pot schimba mult mai rapid panta. Varianța reziduală se actualizează per etichetă, nu prin același ceas.

Test de izolare: scor +1 și volatilitate 0,001 impuse constant, un simbol, 2000 pași de istoric urmat de schimbarea derivei +0,5 la −0,5 bps/oră, cu oscilație alternantă ±10 bps. La cost 5 bps, t=523 prima neeligibilitate LONG, 1832 prima pantă negativă, 5231 primul SHORT H24. La cost 2 / 8 bps același beta trece negativ la 1832, primul SHORT la 2892 / 11266. Scor blocat artificial pentru a izola panta. Nu extrapolați aceste intervale la reacția completă. Reproducere, inclusiv sensibilități sintetice fără recomandare:
```python
from math import sqrt,log
H=[12,24,48]
for h in H: print(h,log(.5)/log(1-1/(1500*h)))
def test(n,tau=1500,pulse=100000,cost=5):
 w=[0.]*3;u=[0.]*3;v=[1.]*3
 p={-n:100.}
 d=[]
 for t in range(1-n,20001):
  p[t]=p[t-1]*(1+(-1 if 1<=t<=pulse else 1)*.00005+(-1)**t*.001)
  for i,h in enumerate(H):
   if t-h < -n:continue
   a=1/(tau*h)
   w[i]*=1-a;u[i]*=1-a
   y=max(-4,min(4,(p[t]/p[t-h]-1)/(.001*sqrt(h))))
   e=y-u[i]/(w[i]+30)
   u[i]+=y/h;w[i]+=1/h
   v[i]=max(.0001,min(16,(1-a)*v[i]+a*e*e))
  if t<0:continue
  b=sum(u)/(sum(w)+30)
  se=sqrt(sum(k*j for k,j in zip(w,v))/sum(w)/(sum(w)+30))
  s=.001*sqrt(24)*10000
  ok=sum(w)>=30 and cost/s<=.2 and (abs(b)-.25*se)*s>cost
  d.append((b, (1 if b>0 else -1) if ok else 0))
 first=lambda f:next((t for t,(b,z) in enumerate(d) if f(t,b,z)),None)
 print(n,tau,pulse,cost,round(d[0][0],5),d[0][1],first(lambda t,b,z:z!=1),first(lambda t,b,z:b<0),first(lambda t,b,z:z==-1),first(lambda t,b,z:t>pulse and z==1),sum(z==-1 for b,z in d[pulse+1:]))
for n in [500,1000,2000,4000]:test(n)
for c in [2,8,10]:test(2000,cost=c)
for tau in [1500,100,50]:
 test(2000,tau)
 test(2000,tau,1500)
```

### E508 · Scor adaptiv, aceeași scădere inițială, două continuări

Reutilizare prefix E503–504 până la return res inclusiv, NumPy 2.3.5. Prețuri orare sintetice, 512 istorii cu drift +3 bps/oră în ultimele 120 randamente, zgomot sigma 10 bps. La t=0 încă un preț egal, 289 LONG H24 eligibile selectate fără informație viitoare. Aceleași inovații în trei brațe: continuare pozitivă, scădere −3 bps/oră doar 24 h apoi revenire la drift pozitiv, sau scădere persistentă 264 h. Primele 24 h în cele două brațe descendente sunt identice. Primul SHORT eligibil până la t=240 se evaluează separat la +24 h la mid minus 5 bps. Fără stop, fill, poziție anterioară efectivă sau rezervări. Nicio inferență de profitabilitate reală.

Braț | primul SHORT până la 240 / 289 | mediană ore condiționată | pozitive | medie bps
---|---:|---:|---:|---:
Continuare | 21 | 181 | 1 | −74,20
Scădere temporară | 48 | 29 | 6 | −59,92
Scădere persistentă | 289 | 46 | 257 | +67,78

În toate cele 289 prime SHORT din scăderea persistentă, scor negativ și beta pozitiv. Până la t=48 apăruse primul SHORT pe 156 istorii, dar exact la t=48 rămâneau 131 SHORT, 153 fără semnal, 5 LONG. Nu confundați o inversare cu dispariția LONG. La t≤24, exact aceleași 20 istorii cu aceleași momente de prim SHORT în ambele brațe descendente. Pozitive 4/20 temporar, 18/20 persistent, medii −44,56 vs +75,55 bps. 14 trec de la minus la plus. Aceste rezultate depind prin construcție de persistența impusă după bifurcație. Nu există informație în prefixul identic care să distingă viitorul ales extern. Nicio concluzie de accelerare universală, inversare sau temporizare fixă. Verificare Dev sugerată: măsurați ceasul pierderii eligibilității, al schimbării scorului și pantei, al primei emiteri opuse și al execuției, inclusiv lipsa execuției. Clasificați persistența viitoare doar pentru evaluare, fără a o furniza modelului. Comparați la același buget costurile, extrema adversă, NET gestionat, DD și HARD21. Nu atribuiți latența integrală lui beta.

```python
rng=np.random.default_rng(508)
r=rng.normal(0,.001,(T,N))
r[-120:]+=.0003
p0=100*np.cumprod(1+r,axis=0)
eps=rng.normal(0,.001,(264,N))
for pulse in [0,24,264]:
 drift=np.full((264,1),.0003)
 drift[:pulse]=-.0003
 noise=np.vstack([np.ones(N),np.cumprod(1+eps+drift,axis=0)])
 b=calc(0,0)
 def side(k):
  x,g,e,s=b[k]
  return np.sign(g*x)*((abs(x)>=.45)&(5/s<=.2)&((abs(g*x)-.25*e)*s>5))
 m=side(0)==1
 ss=np.stack([side(k) for k in range(241)])[:,m]
 assert (b[0][0][m]>0).all()
 print('pulse',pulse,m.sum())
 for k in [0,12,24,48,72,120,240]:
  x,g,e,s=b[k]; z=ss[k]
  print(k,sum(x[m]<0),sum(g[m]<0),sum(z==1),sum(z==0),sum(z==-1))
 t=np.where((ss==-1).any(0),(ss==-1).argmax(0),241)
 print('first short by 240',sum(t<241),'median conditional',np.median(t[t<241]) if (t<241).any() else 'NA')
 print('first short x neg',sum(b[int(k)][0][i]<0 for i,k in zip(np.flatnonzero(m),t) if k<241))
 q=np.array([10000*(1-noise[k+24,i]/noise[k,i])-5 for i,k in zip(np.flatnonzero(m),t) if k<241])
 print('net',len(q),sum(q>0),q.mean(),q[q>0].mean()/-q[q<0].mean(),sum(t<=24),sum(t<=48),sum(t<=72))
 if pulse:
  early=t[t<241]<=24
  print(q[early].mean(),sum(q[early]>0))
  if pulse==24: ids=t<=24;first=t[ids];before=q[early]
  else:
   assert np.array_equal(ids,t<=24) and np.array_equal(first,t[ids])
   print(sum((before<0)&(q[early]>0)))

```

---

## Ediția 129 — E505–E506 | 29 decembrie 2026

Diagnostic sintetic, fără intervenții în produs. CausalCompactAlphaSignalEngine.cs main 02f7cfed5fb2512555ae00e9f9b154dafc2b4bb0, L710–713,760–795,821–860. Continuarea E503–504 cu aceeași funcție calc. La AllowBidirectionalSign direcția depinde de semnul produsului beta × scor, deci o pantă negativă poate inversa un semnal de tendință. O astfel de inversare poate fi legitimă în regim de revenire la medie.

### E505 · Direcția tendinței observate vs direcția tranzacției

512 istorii sintetice comune, impuls +1%, apoi aceleași inovații orare cu drift adăugat +2, 0 sau −2 bps/oră timp de 72 ore. H24, cost fix 5 bps. La impuls aceleași 190 semnale (75 LONG, 115 SHORT) în toate brațele, verificare de cauzalitate. La +48h, scor pozitiv pe 211/213 semnale de continuare, dar numai 112 LONG. La inversare scor negativ pe 179/196, dar numai 81 SHORT. La drift nul 115 semnale, 56 LONG. Evaluare la termen fix pe 24 h, direcție × randament simplu în bps minus 5, fără management sau execuții. În ordinea continuare / nul / inversare: 102/213, 60/115, 86/196 rezultate pozitive, raport mediu câștig/pierdere absolută 0,98 / 1,06 / 0,93, medie −2,79 / +2,93 / −9,63 bps. Valoarea pozitivă singulară la drift nul nu demonstrează avantaj. Ieșirile de la ceasuri diferite se suprapun. Scenariile nu măsoară win rate nativ sau frecvență săptămânală.

### E506 · Perechi de control cu impulsuri în ambele sensuri

Patru istorii de lot × 512 trasee, două semne ale impulsului pe aceleași istorii. La +48h, 804 din 4096 perechi istorie–semn trec la ambele ramuri. În 702/804 perechi scorul distinge ambele sensuri ale derivei impuse. După înmulțirea cu beta, 265/804 perechi au ambele direcții aliniate, 437 ambele opuse și 102 aceeași direcție finală în ambele ramuri. Numărul ambelor opuse îl depășește pe cel al ambelor aliniate în toate cele opt grupuri. Nu confundați alinierea cu deriva cu semnul randamentului efectiv, iar grupurile nu sunt independente. Preistoria este zgomot fără avantaj, urmat de o schimbare artificială spre tendință persistentă. Concluzia privește această schimbare de regim și selecția condiționată. Fără concluzie de inversare a strategiei sau eliminare a revenirii la medie.

Control istoric separat: în evidența V2 ED60 deja consemnată, 44/47 săptămâni cu ≥21 candidați bruți, 0/47 cu ≥21 închideri eligibile, 137/987 necesare. Nu identificați V2 cu simularea CompactAlpha. Test Dev următor: comparați pe aceleași origini separate după semnul pantei, inclusiv refuzuri, utilitatea inversării prin rezultatul ambelor direcții cu costurile specifice, apoi capacitatea economică simultană pe portofoliu și ieșirile pe săptămâni. Fără selecție retrospectivă a direcției sau slăbirea protecțiilor.

Reproducere NumPy: executați prefixul E503–504 de la import până la return res inclusiv, apoi următoarele două secvențe în ordine. Coloane prima: drift, ceas, total, scor pozitiv, LONG, NET pozitiv, medie, raport. A doua: seed, sens, ambele eligibile, scoruri aliniate, direcții aliniate, direcții opuse, direcții egale, ambele pante negative.
```python
eps=np.random.default_rng(505).normal(0,.001,(72,N))
for drift in [.0002,0,-.0002]:
 noise=np.vstack([np.ones(N),np.cumprod(1+eps+drift,axis=0)])
 b=calc(.01,drift)
 for k in (0,6,12,24,48):
  x,beta,se,s=b[k]
  ok=(abs(x)>=.45)&(5/s<=.2)&((abs(beta*x)-.25*se*abs(x))*s>5)
  side=np.sign(x*beta)
  fwd=10000*(noise[k+24]/noise[k]-1)
  net=(side*fwd-5)[ok]
  print(drift,k,ok.sum(),sum(x[ok]>0),sum(side[ok]>0),sum(net>0),round(net.mean(),2),round(net[net>0].mean()/-net[net<0].mean(),2))
  if k==0 and drift==.0002:ref=side*ok
  if k==0:assert np.array_equal(ref,side*ok)

for seed in range(503,507):
 p0=100*np.cumprod(1+np.random.default_rng(seed).normal(0,.001,(T,N)),axis=0)
 eps=np.random.default_rng(9000+seed).normal(0,.001,(72,N))
 for sign in [1,-1]:
  both=[]
  for trend in [1,-1]:
   noise=np.vstack([np.ones(N),np.cumprod(1+eps+sign*trend*.0002,axis=0)])
   x,beta,se,s=calc(.01*sign,0)[48]
   ok=(abs(x)>=.45)&(5/s<=.2)&((abs(beta*x)-.25*se*abs(x))*s>5)
   side=np.sign(x*beta)
   both.append((x,side,ok,beta))
  x,u,a,g=both[0];y,v,b,h=both[1]
  m=a&b
  print(seed,sign,m.sum(),sum(m&(x*sign>0)&(y*sign<0)),sum(m&(u==sign)&(v==-sign)),sum(m&(u==-sign)&(v==sign)),sum(m&(u==v)),sum(m&(g<0)&(h<0)),flush=True)
```

---

## Ediția 128 — E503–E504 | 29 decembrie 2026

Diagnostic sintetic, fără intervenții în produs. CausalCompactAlphaSignalEngine.cs main 02f7cfed5fb2512555ae00e9f9b154dafc2b4bb0 L560–605,606–740,760–863,899–974. Transcriere Python/NumPy a caracteristicilor, maturizării, regresiei și predicatelor H24, câte un simbol per istorie, orizonturi comune 12/24/48. Bare orare continue, high/low între deschiderea și închiderea barei, 1600 prețuri de istoric, 512 istorii independente în fiecare braț, aceleași istorii între brațe. Cost total sintetic în bps, swap zero. Numărări la un ceas fix, nu ordine, tranzacții, win rate, HARD21 sau estimare de profit. În ferestrele testate pragul de greutate 30 este satisfăcut după încălzire. Nu s-au rulat C# sau date broker.

### E503 · Persistența după o mișcare consumată

La 24 h după salt +1% și platou exact, dintre 512 istorii trec predicatele H24 cu cost 5 bps 78 LONG, 106 SHORT. Fără salt, același platou 18/30. La +47 h, cu salt 64/97, la +48 h 28/34. Saltul părăsește randamentul pe 48 bare, dar rămâne în volatilitatea calculată pe 72 randamente. La +24 h pe platou, continuarea ulterioară fixată încă 24 h plată nu oferă mișcare terminală în niciun sens. Controale cu derivă după salt +2 bps/oră respectiv −2 bps/oră, la +24 h 105/134 și 27/37. Sensul depinde de semnul pantei estimate și de scor. Scor pozitiv nu înseamnă automat LONG. Absența unui randament ulterior în platoul impus este prin construcție, nu dovadă de epuizare previzibilă pe piețe.

### E504 · Separarea volatilității de restul prognozei

Randamente ulterioare identice între brațe, normale independente cu medie zero și sigma 10 bps. Spre deosebire de platou, piața continuă să fluctueze. La +24 h, cost 5 bps: control 70, salt 141, din care 105 noi, 34 pierdute față de control. Înlocuind doar sigma folosită la evaluare cu cea din brațul cu salt, păstrând scorul, beta și se din control, trec 129. Invers, scor/beta/se din brațul cu salt și sigma control dau 90. Efectele nu sunt aditive. La cost 2 bps cele patru valori în ordinea control, numai sigma schimbată, numai restul schimbat, salt integral sunt 173/214/211/244, iar la 10 bps 11/51/13/57. Din formulă, la coeficient pozitiv fix, sigma mai mare crește avantajul în bps și reduce raportul cost/sigma. Efectul persistă la +47 h (81/129/83/141 la 5 bps). Nu atribuim această diferență profitului sau erorilor istorice. Fără recomandare de cooldown ori penalizare universală.

Test Dev: clasificați cauzal contribuția mișcării trecute la varianța pe 72 bare și vechimea ei. Pentru aceeași clasă, H, direcție, scor și cost comparabile, măsurați separat evoluția executabilă ulterioară, excursia adversă, NET gestionat, raport câștig/pierdere și frecvența săptămânală. Includeți continuări și inversări și controlați dependența ferestrelor. Dacă avantajul viitor justifică emisiile suplimentare, păstrați mecanismul. Reproducere numerică, calcule vectorizate, fără pretenție de identitate bit cu bit:

```python
import numpy as np
N=512; T=1600
r=np.random.default_rng(503).normal(0,.001,(T,N))
p0=100*np.cumprod(1+r,axis=0)
H=[12,24,48]
def calc(jump,drift):
 p=np.vstack([p0,p0[-1]*(1+jump)*noise])
 R=np.diff(p,axis=0)/p[:-1]
 mu=None;W=np.zeros(3);U,V,E=np.zeros((3,3,N));E[:]=1
 hist={};res={}
 for t in range(240,len(p)):
  for i,h in enumerate(H):
   eta=1/(1500*h)
   U[i]*=1-eta; V[i]*=1-eta; W[i]*=1-eta
   if t-h in hist:
    x,vol=hist[t-h]
    y=np.clip((p[t]/p[t-h]-1)/np.maximum(vol*np.sqrt(h),1e-4),-4,4)
    e=y-U[i]*x/(V[i]+30)
    E[i]=np.clip((1-eta)*E[i]+eta*e*e,1e-4,16)
    U[i]+=x*y/h;V[i]+=x*x/h;W[i]+=1/h
  sd=lambda h:R[t-h:t].std(axis=0,ddof=1)
  vol=sd(72)
  if not np.any(vol>0):continue
  assert np.all(vol>0)
  momentum=lambda h:(p[t]/p[t-h]-1)/np.maximum(sd(h)*np.sqrt(h),1e-5)
  a=p[t-72:t+1];hi=a.max(0);lo=a.min(0)
  raw=np.array([momentum(48),momentum(240),(2*p[t]-hi-lo)/(hi-lo)])
  if mu is None:mu=raw.copy();var=np.ones_like(mu);continue
  d=raw-mu
  z=np.clip(d/np.sqrt(var),-3,3)
  mu+=d/336;var=np.maximum(335/336*var+d*(raw-mu)/336,1e-12)
  if t<312:continue
  x=(z*np.array([.4,.35,.25])[:,None]).sum(0)
  hist[t]=(x,vol)
  if t<T:continue
  beta=U.sum(0)/(V.sum(0)+30)
  se=np.sqrt((E*W[:,None]).sum(0)/W.sum()/(V.sum(0)+30))
  sig=vol*np.sqrt(24)*10000
  edge=(abs(beta*x)-.25*se*abs(x))*sig-5
  ok=(abs(x)>=.45)&(5/sig<=.2)&(edge>0)&(W.sum()>=30)
  res[t-T]=(x,beta,se,sig)
 return res
for j,d in [(0,0),(.01,0),(.01,.0002),(.01,-.0002)]:
 noise=(1+d)**np.arange(73)[:,None]
 b=calc(j,d)
 for k in (24,47,48):
  x,beta,se,s=b[k]
  ok=(abs(x)>=.45)&(5/s<=.2)&((abs(beta*x)-.25*se*abs(x))*s>5)
  print(j,d,k,int(sum(ok&(beta*x>0))),int(sum(ok&(beta*x<0))))
noise=np.vstack([np.ones(N),np.cumprod(1+np.random.default_rng(504).normal(0,.001,(72,N)),axis=0)])
a=calc(0,0);b=calc(.01,0)
def check(z,s,c):
 x,beta,se,_=z
 return (abs(x)>=.45)&(c/s<=.2)&((abs(beta*x)-.25*se*abs(x))*s>c)
for k in (0,24,47,48):
 for c in (2,5,10):
  print(k,c,[int(check(z,w[3],c).sum()) for z,w in [(a[k],a[k]),(a[k],b[k]),(b[k],a[k]),(b[k],b[k])]])
u=check(a[24],a[24][3],5);v=check(b[24],b[24][3],5)
print('new lost',sum(v&~u),sum(u&~v))
```

---

## Ediția 127 — E501–E502 | 29 decembrie 2026

**Diagnostic sintetic, fără intervenții în produs.** Main CausalCompactAlphaSignalEngine.cs 02f7cfed5fb2512555ae00e9f9b154dafc2b4bb0, L22–25, 334–364, 560–605, 760–843, 899–924. Extindere E499. Ponderea 1/H reduce contribuția fiecărei etichete suprapuse. Formula seBeta folosește varianțe reziduale pe orizont și un numitor comun, fără termeni expliciți de covarianță între simboluri, orizonturi sau erori la momente diferite. Testăm comportamentul aproximării fără a presupune o probabilitate nominală de acoperire pentru LcbZ=0,25.

### E501 · Aceeași greutate cumulată poate ascunde dispersii foarte diferite

4096 traiectorii per configurație, 1200 pași orari fiecare, o clasă, randamente simple normale fără predictibilitate, volatilitate cunoscută 10 bps/oră, corelație contemporană rho, origine inițială t=0. Scor impus +1 independent de randamente. Transcriere a actualizării și pooling-ului cu scor de modul 1, nu întregul generator. O singură evaluare la capătul fiecărei traiectorii. Testul T este |beta| > 0,25 seBeta + 0,05, adică predicatul de avantaj pozitiv cu sens bidirecțional și cost egal cu 5% din sigma orizontului. Nu este win rate, frecvență de ordine sau eroare nominală de test. Raportul D este deviația standard empirică a pantei împărțită la media seBeta, nu o măsură completă de calibrare condițională.

H | simboluri | rho | SD(beta) | medie seBeta | D | T
---|---:|---:|---:|---:|---:|---:
12 | 1 | — | 0,076897 | 0,089101 | 0,86 | 34,81%
12/24/48 | 1 | — | 0,108257 | 0,071054 | 1,52 | 53,27%
12/24/48 | 4 | 0 | 0,060514 | 0,037734 | 1,60 | 32,18%
12/24/48 | 4 | 0,5 | 0,096626 | 0,037723 | 2,56 | 53,27%
12/24/48 | 4 | 1 | 0,122265 | 0,037716 | 3,24 | 61,79%

În ultimele trei rânduri suma ponderilor este aceeași 671,853089. Patru copii identice constituie un control extrem. Multiplicarea observațiilor schimbă și influența priorului, deci diferența față de un singur simbol nu este atribuită exclusiv erorii standard. Comparația la n=4 izolează mai bine dependența transversală. Schimbarea orizonturilor modifică și ponderile, regularizarea și maturizarea.

### E502 · Contraprobă: efectul depinde de persistența scorului

Patru copii identice, toate orizonturile, aceleași piețe sintetice. Scor comun ±1 independent de piață, semn aleator nou la începutul fiecărui bloc de k ore (poate coincide cu precedentul). k=1,12,48: D=0,652 / 2,010 / 2,790, T=1,66% / 43,58% / 56,47%. Alternanța deterministă la 6 ore, control special cu anulare pe ferestre multiplu de 12, D=0,082 și T=0. Un multiplicator universal de penalizare nu e justificat. Aceleași costuri relative și aceleași ponderi nu echivalează cu aceeași precizie. Nu deducem că semnalele reale sunt lipsite de avantaj sau că acestea sunt ratele native. Verificarea utilă este pe scorurile cauzale observate și motorul C# complet, cu controale de duplicare, resampling pe blocuri temporale comune între simboluri, evaluări ulterioare separate pe H și clasă, NET, raport câștig/pierdere, DD și HARD21. Fără praguri noi din aceste rezultate.

Reproducere NumPy 2.3.5, preț relativ prin raport minus unu, algebric echivalent, nu identitate bit cu bit. Coloane după parametri: greutate, media beta, SD beta, media seBeta, D, T.
```python
import numpy as np
def run(H,n,rho,flip=False):
    rng=np.random.default_rng(501)
    out=[]
    for block in range(16):
        N=256
        p=np.ones((49,n,N))
        W=np.zeros(len(H))
        U=np.zeros((len(H),N))
        V=np.ones_like(U)
        for t in range(1,1201):
            z=rng.standard_normal((1,N))*np.sqrt(rho)+rng.standard_normal((n,N))*np.sqrt(1-rho)
            p[t%49]=p[(t-1)%49]*(1+.001*z)
            for i,h in enumerate(H):
                if t<h: continue
                x=(-1)**((t-h)//6) if flip else 1
                eta=1/(1500*h)
                W[i]*=1-eta
                U[i]*=1-eta
                Y=np.clip((p[t%49]/p[(t-h)%49]-1)/(.001*np.sqrt(h)),-4,4)
                for y in Y:
                    e=y-U[i]*x/(W[i]+30)
                    V[i]=np.clip((1-eta)*V[i]+eta*e*e,.0001,16)
                    W[i]+=1/h
                    U[i]+=x*y/h
        b=U.sum(0)/(W.sum()+30)
        se=np.sqrt((V*W[:,None]).sum(0)/W.sum()/(W.sum()+30))
        out.append(np.array([b,se]))
    b,se=np.hstack(out)
    print(H,n,rho,flip,*[round(float(z),6) for z in [W.sum(),b.mean(),b.std(ddof=1),se.mean(),b.std(ddof=1)/se.mean(),np.mean(abs(b)>.25*se+.05)]],flush=True)
run([12],1,0)
for n,r in [(1,0),(4,0),(4,.5),(4,1)]:run([12,24,48],n,r)
run([12,24,48],4,1,True)
```
Pentru cele trei controale aleatoare reluați definiția funcției, inserați înainte de p=np.ones în bucla block linia `sg=np.random.default_rng(8000+block).choice([-1.,1.],size=(1201,N))`, înlocuiți expresia pentru x cu `x=sg[(t-h)//flip]` și rulați exclusiv `for k in (1,12,48):run([12,24,48],4,1,k)`.

---

## Ediția 126 — E499–E500 | 29 decembrie 2026

Audit de model, fără intervenții în produs. Main verificat prin API: NativeExecutiveAuthority e1d5e0cfb2a684190ba1da4e68f0cbecb2ff26f5 L186–227,285–305 și CausalCompactAlphaSignalEngine 02f7cfed5fb2512555ae00e9f9b154dafc2b4bb0. CompactAlpha cu valorile implicite, nu toate motoarele sau campaniile istorice. Teste de formulă, fără rulare nativă, fără date de piață și fără atribuire de pierdere.

### E499 · Transferul între orizonturi poate lăsa eligibil exclusiv orizontul fără observații proprii

Pooling intenționat, nu defect demonstrat. CompactAlpha L300–364,560–605,718–769,778–843,899–916. Aceeași clasă și același scor curent folosesc aceeași pantă, eroare standard și greutate cumulată pentru H12/24/48. Predicția brută în bps crește cu sqrt(H) la volatilitate orară fixă. Cu cost constant pozitiv, ponderea costului în volatilitate scade. Telemetria L366–445 calculează EffectiveObsByHorizon numai pentru H, agregat între clase, dar EffectiveObsByClassHorizon via TryGetClassHorizonSlope poate repeta pentru fiecare H totalul comun al clasei. Nu adunați câmpurile și nu interpretați greutatea drept număr independent de exemple H48.

Martor după încălzirea caracteristicilor, primele 12 valuri orare de maturizare H12, înainte de prima maturizare H24. 32 actualizări din aceeași clasă pe val, scor istoric 1, țintă normalizată 0,36. Scor nou 1, volatilitate orară 10 bps, cost 8 bps, swap zero. Greutate comună 31,990224 față de minim 30, local H24 și H48 zero. Predicții brute 6,436 / 9,101 / 12,871 bps. Marje după penalizarea incertitudinii și cost −2,653 / −0,439 / +2,693 bps (H12 respins deja la fricțiune). Doar H48 trece aceste predicate. Control cu 30 actualizări pe val, greutate 29,990835, niciuna nu trece. Nu certificăm generarea acestor trăsături din prețuri, universul disponibil sau o admitere efectivă. Sensibilitatea la numărul de simboluri nu demonstrează independența informației.

```python
from math import sqrt
for count in [30,32]:
 w=v=xy=0.; var=1.
 for t in range(12):
  decay=1-1/18000
  w*=decay;v*=decay;xy*=decay
  for i in range(count):
   residual=.36-xy/(v+30)
   xy+=.36/12;v+=1/12;w+=1/12
   var=(1-1/18000)*var+residual**2/18000
 beta=xy/(v+30);se=sqrt(var/(v+30))
 print(count,w,beta,se)
 for h in (12,24,48):
  sig=10*sqrt(h);g=beta*sig;l=g-.25*se*sig-8
  print(h,g,l,8/sig,w>=30 and 8/sig<=.2 and l>0)
```

### E500 · Eticheta de antrenare nu identifică atingerea stopului sau probabilitatea de câștig NET

CompactAlpha L580–600,718–736,835–860: ținta este randament relativ la prima închidere disponibilă după sau la scadență, normalizat și limitat. Exemplu LONG, referință 100, sigma orară 0,001, H48. Stop teoretic 1,35×0,001×sqrt(36)=0,0081, nivel 99,19. Două trasee sintetice 100→100,1→100,2 și 100→99→100,2 dau aceeași țintă pentru originea inițială (0,002/(0,001×sqrt(48)) ≈0,288675). Doar al doilea traversează stopul presupus activ, ignorând spread și alte intervenții. Nu rezultă același istoric al tuturor actualizărilor. Scorul conservator nu este probabilitate de câștig, iar predicția medie nu este take-profit. Nu deduceți reward/risk din raportul dintre medie și distanța stopului.

Test recomandat Dev fără filtru nou: separați observațiile maturizate local pe clasă și H de greutatea împrumutată. La fiecare origine și orizont comparați semn, randament terminal executabil după cost, trecere prin stop înainte de scadență, rezultat gestionat și frecvență săptămânală pe aceleași cohorte, inclusiv refuzuri cu date suficiente. Tratați ambiguitățile intrabar și lipsa datelor explicit. Comparați pooling cu martor separat pe H pe aceleași ferestre înainte de vreo schimbare. Dacă transferul aduce valoare robustă, păstrați-l. Nu explicați E495–498 prin acest martor fără legarea versiunilor și a semnalelor.

---

## Ediția 125 — E497–E498 | 29 decembrie 2026

Diagnostic istoric, fără intervenții în produs. Rularea anuală 49748176630, DECLARED_CURRENT_TERMS_MODEL_REPLAY. Relectură GitHub Search b147ea7144a05ef8fd5fa791ed4dd6ffa3fe5ecd, Calibrated 12d6725dead5caa9aee1235d9c1afd39e7be5eb3, închideri Calibrated ac4479dc20cbe76891afcdf9b7863d3f9555863a. Comparație descriptivă, sume binary64 rotunjite. Nu măsoară calitatea semnalelor brute respinse sau efectul cauzal al unui parametru.

### E497 · Semnul economic diferă chiar la caracteristici de intrare comune

Cheie unică în fiecare braț (Symbol,Side,Horizon,OriginAt) → 220 perechi din 374 și 392 cicluri. Adăugând OpenedAt, Units, InitialRiskEur → 133 perechi, risc verificat și prin egalitatea textuală a zecimalelor originale. Fără potrivire aproximativă. Nu garantează același preț de intrare, scor, istoric de cont, expuneri concurente sau tranșe. Pe 133 perechi Search BRUT 12,431002 NET −17,220445, 65 pozitive. Calibrated BRUT 12,121303 NET −17,524959, 60 pozitive. NET identic numeric la 99, mai mare la 17 și mai mic la 17 în Calibrated. Δ=C−S total −0,304514 EUR, suma |Δ|=51,327685 EUR (dispersie a diferențelor, nu profit recuperabil). 33/34 diferențe cu ClosedAt diferit, excepție S-P31680/C-P31748. Toate 7 inversări de semn NET sunt și inversări BRUT și au ClosedAt mai devreme în Calibrated. Șase + spre −, una − spre +. Δ pe cele 7 −15,275003 EUR, restul +14,970489. Semnul rezultatului final nu este etichetă pură pentru direcția semnalului. Pe întregul grup de 22 închideri mai devreme, 12 îmbunătățiri și 10 deteriorări, Δ −2,600426. Nu generalizați din inversări.

### E498 · Sensibilitate la un singur episod în comparația protecției

Join pe PositionId=Id Calibrated, exact un rând CompletesRoundTrip per pereche. Grupați după Reason terminal Calibrated, nu presupuneți că acesta este primul motiv al intervenției. PROJECTED_GLOBAL_HELD_PENDING_PROTECTION: 19 perechi, 8 mai bune, 10 mai slabe, 1 egală, Δ −5,635420. EURJPY LONG S-P33338 și C-P33350, OriginAt 1729645215000, OpenedAt 1729645215171, 3000 unități, R 23,309808 EUR. NET +8,759217 vs −0,662165, diferență −9,421381. Fără această singură pereche suma grupului devine +3,785962. Cel mai favorabil Δ în grup +4,366572. Eliminarea este test de sensibilitate, nu regulă de selecție. Celelalte grupe terminale: CURRENT_MONETARY_SOURCE_UNKNOWN 45 Δ +1,053248, FORECAST_MONETARY_TARGET_REACHED 38 Δ +6,239440, MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE 31 Δ −1,961782. Selecția pe motiv ulterior și stările de portofoliu diferite împiedică atribuirea cauzală. Nicio recomandare de relaxare a protecțiilor.

Test de separare: urmăriți toate originile cu scor disponibil înainte de decizie, inclusiv refuzuri, și estimați separat evoluția direcțională la orizontul inițial cu prețuri executabile și costuri, rezultatul gestionat și contribuția la portofoliu. Pentru perechile divergente comparați prima diferență de stare și tranșele, menținând limitele. Fără a atribui unui ordin ipotetic un fill garantat. Acoperirea celor 133 nu reprezintă universul generatorului.

---

## Ediția 124 — E495–E496 | 28 decembrie 2026

Diagnostic istoric, fără intervenții în produs, fără praguri propuse. Rularea anuală 49748176630 (E97, E222), trei alternative distincte cu observații suprapuse, DECLARED_CURRENT_TERMS_MODEL_REPLAY. Recitire directă GitHub a bloburilor complete-cycle-feedback Donor/Search/Calibrated în ordine: ef74acd73165914d2d7f0e753d14c434a7a23940, b147ea7144a05ef8fd5fa791ed4dd6ffa3fe5ecd, 12d6725dead5caa9aee1235d9c1afd39e7be5eb3. 212/374/392 ID distincte în fiecare braț, fără NET zero. Recalculare binary64, eroare maximă de reconciliere pe ciclu sub 2e−15 EUR. Nu sunt rezultate ale codului actual sau ale intervenției Grok.

### E495 · Separarea costului total de schimbarea semnului

Pe întreaga fereastră, pereche fixă G=GrossEur, N=NetEur, C=G−N. C include numai diferența contabilizată, fără certificarea tarifelor sau a absenței fricțiunilor în G. Pentru F={G>0,N≤0}, însumați N pe F și separat N pe complement. Sensibilitate contabilă N(0,5)=G−0,5C fără resimularea pozițiilor, capitalului sau filtrării.

Variantă | G | C | N | nr F | N pe F | N fără F | N(0,5)
---|---:|---:|---:|---:|---:|---:|---:
Donor | 25,861530 | 47,054836 | −21,193306 | 16 | −4,901529 | −16,291777 | 2,334112
Search | 5,632578 | 70,035314 | −64,402736 | 34 | −5,658384 | −58,744352 | −29,385079
Calibrated | −2,799063 | 62,100731 | −64,899795 | 38 | −5,128187 | −59,771607 | −33,849429

Chiar eliminarea retrospectivă perfectă doar a ciclurilor F lasă toate sumele negative. Costurile reduc și câștigurile păstrate, respectiv amplifică pierderile deja brute. Raport câștig mediu / pierdere medie absolută pe clase reclasificate G→N: 0,489→0,477 / 0,806→0,890 / 0,775→0,852. Creșterea acestui raport în ultimele două brațe coexistă cu degradarea NET fiindcă apartenența la clase se schimbă. Nici raportul realizat, nici win rate nu identifică separat calitatea semnalului sau raportul țintă/stop la intrare.

### E496 · Frecvență și rezultat economic în aceleași săptămâni

Reproducere: j=floor((ClosedAt−Date.UTC(2024,9,7))/604800000), j=0..50. Săptămâni complete luni–luni UTC până la 29 septembrie 2025 exclusiv. Pentru fiecare j grupați ciclurile, numărați și însumați G,N. Repetați cu OriginAt și OpenedAt: aceleași numere de săptămâni active și aceleași rezultate la 0,001 EUR pentru grupurile ≥21. Nu reprezintă equity marcată săptămânal.

Variantă | săptămâni active | ≥21 | ≥21 și G>0 | ≥21 și N>0 | N pe toate cele 51 săptămâni
---|---:|---:|---:|---:|---:
Donor | 3 | 2 | 2 | 0 | −24,045181
Search | 6 | 4 | 2 | 0 | −65,396571
Calibrated | 6 | 5 | 2 | 0 | −65,107044

Control important: singurul grup săptămânal cu N pozitiv în fiecare braț pe întreaga arhivă începe 29 septembrie 2025 (38/23/24 cicluri, +2,852/+0,994/+0,207 EUR) și se termină în date la 30 septembrie, săptămână incompletă. Nu combinați brațele. Concentrarea temporală a ciclurilor nu localizează cauza în generator. Verificarea utilă următoare: pe aceleași săptămâni distingeți date/warmup, semnale brute, scor și costuri estimate la momentul deciziei, admiteri, blocaje de portofoliu, execuții și ieșiri. Păstrați săptămânile fără activitate. Nicio concluzie de modificare SL/TP, volum, frecvență sau filtre pe baza acestui diagnostic.

---

## Ediția 123 — E493–E494 | 28 decembrie 2026

### E493 · Diagnostic intertemporal al admiterii și limitele rotației

Continuare E491–492, distinct de competiția simultană. Main verificat prin API. NativeContinuousRiskAllocator 21e2b2229f494887fc72063a81befd31bfac2426 L52–72,575–678: după filtre, breaker inactiv, alege maximul legal sub frontierele curente. Formula nu evaluează explicit valoarea continuării la fiecare volum posibil. Aceasta nu exclude efecte indirecte în predicții sau limite. CleanSlateReplayRunner 3a05766caf7d5d28bc29a98c29dd6aa6c237f350 L594–617,791–797,825–834,1182–1228,1615–1619,1811: BarsHeld pornește la 0, crește pe bara simbolului, managementul precede admiterea și închiderile planificate nu eliberează imediat marja. Replay apelează EvaluatePosition fără override. CleanSlateCausalActiveManagement 894b07ffd834cee732167583ebb261a245045172 L65–77 și fallback config ?? Wave2AntiChurnConfig. CleanSlateActivePositionManager 3890745d3d6f8e7b128f2eaab3b0203aa5a264a4 L204–223 cere minimum 3 bare pentru rotația pe oportunitate. O ofertă valabilă doar la prima bară ulterioară poate expira înaintea rotației. Nu excludem alte ieșiri, nici nu recomandăm eliminarea protecției anti-churn.

### E494 · Costul marginal al ocupării marjei depinde de volumul viitoarelor alternative

Martor sintetic cu două momente, fără date viitoare la decizie. Equity și peak 300, cap marjă 150, deja folosit 124, constant până la a doua admitere. A are min=pas=1, max=2, marjă 10/unitate, NET estimat liniar 0,20 EUR/unitate, sigma 1 (frontieră >2). B apare la prima bară următoare cu probabilitate ipotetică 1/2, exclusiv atunci, volum fix 1 și NET condiționat 1,20. Instrumente distincte, WCL, scor, risc pe factor și alte filtre presupuse permisive, fără alte intrări/ieșiri, efecte de preț sau costuri intermediare. Se compară NET așteptat incremental la același termen final față de cartea comună. Cifrele diferă între lumi ipotetice cunoscute ex ante, nu pe baza realizării ulterioare.

Marjă B | WAIT | A×1 | A×2 (control)
---|---:|---:|---:
5 | 0,60 | 0,80 | 1,00
15 | 0,60 | 0,80 | 0,40
25 | 0,60 | 0,20 | 0,40

În lumea de mijloc a doua unitate aduce 0,20 dar blochează 0,60 în așteptare. În prima lume reducerea inutilă pierde 0,20. În ultima, doar WAIT conservă capacitatea suficientă. Nu rezultă un tampon universal sau profit istoric. Dacă s,t sunt probabilitățile necondiționate, mutual exclusive, ale unei oferte B de 15 respectiv 25, restul fie fără ofertă, fie cu marjă 5 (contribuție comună), A×1 învinge strict ambele alternative exact când 1,20s > 0,20 și 1,20t < 0,20. Verificare rațională exactă în 5151 puncte. Pragurile aparțin exclusiv martorului.

Test recomandat Dev: din aceeași stare anterioară deciziei comparați WAIT, volume legale mai mici și control. Antrenați orice estimare numai pe ferestre anterioare cu rezultate maturizate. Includeți ferestre fără oferte și oferte pierzătoare, chiar respinse anterior pentru marjă. Izolați primul refuz cauzat exclusiv de resursa ocupată, apoi refaceți traiectoriile integrale cu costuri, ordine, management, equity, DD și HARD21. Nu alegeți retrospectiv ramura câștigătoare. Dacă logurile conțin doar admiteri, frecvența oportunităților blocate nu e identificabilă direct. Fără promovarea unei reguli înaintea validării. Probe Python pe model redus, fără execuție C# ori backtest.

```python
from fractions import Fraction as F
def values(m):
    return [F(q,5)+F(1,2)*F(6,5)*int(124+10*q+m<=150) for q in range(3)]
for m in (5,15,25):
    v=values(m)
    print(m,[float(x) for x in v],v.index(max(v)))
assert [values(m).index(max(values(m))) for m in (5,15,25)]==[2,1,0]
for i in range(101):
    for j in range(101-i):
        s,t=F(i,100),F(j,100)
        v=[F(q,5)+F(6,5)*(s*int(124+10*q+15<=150)+t*int(124+10*q+25<=150)) for q in range(3)]
        assert (v[1]>max(v[0],v[2]))==(s>F(1,6) and t<F(1,6))
```

---

## Ediția 122 — E491–E492 | 28 decembrie 2026

### E491 · P1 · Chiar cea mai bună ordine secvențială poate rata combinația fezabilă cu NET estimat maxim

Extindere distinctă de E423–424. Main verificat prin API. NativeExecutiveAuthority e1d5e0cfb2a684190ba1da4e68f0cbecb2ff26f5 L285–355 ordonează simbol, orizont, direcție. CleanSlateReplayRunner 3a05766caf7d5d28bc29a98c29dd6aa6c237f350 L791–797 decide managementul înaintea admiterilor. Reducerile/închiderile planificate nu eliberează imediat buget. L817–834,1498–1515,1615–1619,1787–1826 evaluează succesiv și păstrează volumul admis sau rezervat. CleanSlateCloudStatelessAdapter 09383fd28ac39e0fb5e4bf75e01b9a03f790deee L1792–1812,1844,1948,2134–2155 formează lista și acumulează marja și expunerile intențiilor. NativeContinuousRiskAllocator 21e2b2229f494887fc72063a81befd31bfac2426 L640–675, breaker inactiv, alege pentru fiecare cel mai mare volum legal sub limitele curente. Pe aceste bucle nu se reproiectează volumul primei admiteri după refuzul celei următoare. O decizie viitoare e alt moment economic.

Martor de predicate, două simboluri distincte, același factor, orizont comun, candidaturi presupuse emise și eligibile. E=P=300, floor=216, WCL existent 30 pe alți factori, marjă utilizată 116,40. Disponibil global WCL 54, disponibil factor 33,60, disponibil marjă 33,60. Min=pas=1, max=4, sigma monetară 2, NET liniar estimat 1 EUR/unitate fiecare, frontieră >4, fără costuri suplimentare, tiers constante, fără alte blocaje, fluxuri sau modificări imediate de equity. Marjă/WCL unitare A=10/6, B=6/10. A primul ia 3, rămâne marjă 3,60 <6. B primul ia 3, rămâne factor 3,60 <6. Ambele ordine dau NET estimat 3 EUR. Enumerarea celor 25 perechi inclusiv zero identifică (2,2), marjă nouă 32, WCL nou 32, marjă totală 148,40 și WCL total 62, NET estimat 4 EUR. Maxim demonstrabil deoarece 16(a+b)≤67,20. Simpla sortare după un scor mai bun nu poate obține (2,2) în martor. Este un contraexemplu la optimalitatea pentru NET liniar, fără dovadă că portofoliul alternativ domină și la risc, profit realizat sau utilitate. Nicio încălcare demonstrată a protecțiilor.

### E492 · Sensibilitate și criteriu de infirmare

Pe grila sintetică 16 bugete marjă întregi 25–40 × 9 bugete factor 25–33, diferență strictă față de cea mai bună ordine în 8/144 puncte (marjă 32–35, factor 32–33), egalitate în 136. Nu este o rată istorică. La bugetul de bază pentru estimări unitare pozitive x,y și frontiere încă suficiente, 2(x+y)>3 max(x,y) exact când max(x,y)<2 min(x,y). De pildă x=1,y=0,5 dă egalitate. Pentru intervale independente simetrice în jurul lui 1, avantajul strict rezistă uniform la eroare absolută <1/3, cu aceleași ipoteze. Test Dev recomandat: selectați cauzal ceasuri cu concurență efectivă, comparați control, cea mai bună ordine și enumerarea volumelor legale pe perechi, cu aceleași filtre, costuri integrale, protecții și rezervări. Separați diferența ex ante de NET realizat ulterior, DD și HARD21. Dacă oportunitățile lipsesc, prognozele nu rezistă sau alternativa degradează profilul economic, nu promovați complexitatea. Fără execuție C#, observații broker ori backtest în această ediție. Cod reproductibil al subproblemei cu limite liniare, maximul lexicografic reproduce alegerea secvențială deoarece zero este admis pentru al doilea candidat.

```python
from itertools import product
from decimal import Decimal as D
from collections import Counter
def solve(m,r):
    ok=lambda a,b: 10*a+6*b<=m and 6*a+10*b<=r
    feasible=[p for p in product(range(5),repeat=2) if ok(*p)]
    ab=max(feasible)
    ba=max(feasible,key=lambda p:p[::-1])
    opt=max(feasible,key=sum)
    return ab,ba,opt
cases=[]
for m,r in product(range(25,41),range(25,34)):
    ab,ba,opt=solve(m,r)
    if sum(opt)>max(sum(ab),sum(ba)): cases.append((m,r))
print(cases)
assert len(cases)==8
assert D('.8')/(D(20).ln()/168*4)>4
assert solve(D('33.6'),D('33.6'))==((3,0),(0,3),(2,2))
for x,y in product(range(1,21),repeat=2):
    assert (2*(x+y)>3*max(x,y))==(max(x,y)<2*min(x,y))
```

---

## Ediția 121 — E489–E490 | 28 decembrie 2026

Continuare E487. Surse main verificate prin API. CrossMarketIntelligenceEngine af1f7eabd15c78e5e082243e2f1f1261ac707439, PortfolioCandidateRanker 05099f48d6ab9ff0ccf6c7b22d5353fb0ef837b3, CleanSlateReplayRunner 3a05766caf7d5d28bc29a98c29dd6aa6c237f350, NativeContinuousRiskAllocator 21e2b2229f494887fc72063a81befd31bfac2426. Martori Python, fără execuție C# ori măsurarea incidenței istorice.

**Delimitare.** Replay L96,339–341,817–834 permite clasamentul numai în LegacyMhTsr, opțional. PortfolioCandidateRanker L139–166 refuză direcția opusă aceluiași simbol deschis. Între simboluri diferite L285–310 înmulțește corelația cu semnele direcțiilor, apoi limitează inferior la zero. În schimb NativeContinuousRiskAllocator L603–675 însumează WCL fără credit de diversificare și aplică separat plafonul de factor. Nu deducem absența oricărei alte protecții native sau o încălcare DD. Aceste teste evaluează fiabilitatea clasamentului înaintea oricărei eventuale reutilizări.

### E489 · P1 · Corelațiile pereche pot produce un risc marginal mai mare decât riscul individual în propria formulă

Extindere E95. CrossMarket L175–232,303–321 actualizează perechi simultane și întoarce zero în lipsa observațiilor suficiente. Inițial A,B,C la 100. Urmează 20 randamente alternante ±1% doar AC, apoi 20 doar BC. AB necunoscut devine 0, AC și BC ≈1. Matricea cu diagonala 1 are determinant −0,99999996, deci nu poate fi o matrice comună de corelație. PortfolioCandidateRanker L60–107 pe A și B LONG cu risc 10 fiecare, C LONG cu risc 2 dă creștere 2,710164. Pentru o matrice pozitiv semidefinită și aceeași formulă de normă, inegalitatea triunghiului impune creștere ≤2. C SHORT dă 0,140721 prin trunchierea corelațiilor semnate negative. Diferența nu demonstrează o acoperire reală. Nu apare un radical negativ în acest martor. Problema este incoerența riscului folosit la ordonare. Test nativ recomandat cu observații comune vs disjuncte, separarea necunoscutului de zero măsurat și controlul coerenței matricei efectiv folosite după transformări. Simpla plafonare a rezultatului la 2 nu repară matricea.

### E490 · P1 · Clasamentul poate favoriza lotul minim mic deși randamentul per risc individual este inferior

Replay L1386–1407 evaluează NET estimat și risc la minim, Ranker L180–225 împarte la creșterea riscului. Control independent de E489, matrice identitate validă, carte cu risc agregat R=√200. Pentru risc individual w și NET liniar k·w, scorul este k·(√(R²+w²)+R)/w. Strict descrescător în w când R,k>0. A (k=0,05, minim risc 1) obține 1,416. B (k=0,06, minim risc 2) obține 0,853. A câștigă deși B oferă mai mult NET per risc individual. La risc 10 disponibil ambilor, A obține 0,1573 și B 0,1888. Dacă doar minimul A trece la 10, B devine primul la minime. Volumul minim schimbă setul fezabil, spre deosebire de simpla conversie a unităților E487. Avantajul unui ordin mic poate fi legitim dacă este chiar cel executat. Verificați inversările la volumele efectiv admisibile și valoarea alternativelor în același buget înainte de a concluziona că ordinea afectează NET. Nu este dovada unei pierderi. Control carte goală R=0: scor=k.

Reproducere a predicatelor, cu medii aritmetice echivalente matematic fazei inițiale de 20 observații, nu reproducere bit cu bit:
```python
from math import sqrt
from itertools import combinations
last=dict.fromkeys("ABC",100.)
pairs={}
for t in range(40):
    ret={}
    for s in ("AC" if t<20 else "BC"):
        p=last[s]*(1.01 if t%2==0 else .99)
        ret[s]=p/last[s]-1
        last[s]=p
    for a,b in combinations(ret,2):
        pairs.setdefault(a+b,[]).append((ret[a],ret[b]))
def rho(k):
    z=pairs.get(k,[])
    if len(z)<20:return 0.
    n=len(z)
    return sum(x*y for x,y in z)/n/(sqrt(sum(x*x for x,y in z)*sum(y*y for x,y in z))/n+1e-12)
a,b,c=map(rho,["AB","AC","BC"])
det=1+2*a*b*c-a*a-b*b-c*c
def delta(w,cross):return sqrt(200+w*w+2*w*cross)-sqrt(200)
d=delta(2,10*(b+c))
assert det<0 and d>2
print(a,b,c,det,d,delta(2,0))
for w in [1,10]:print(w,.05*w/delta(w,0))
assert .05/delta(1,0)>.12/delta(2,0)>.5/delta(10,0)
```

---

## Ediția 120 — E487–E488 | 28 decembrie 2026

Audit independent, după E486. Analiză statică pe main și teste Decimal Python de predicate izolate. Fără execuție C#, ordine sau estimare de profit. Surse verificate (blob GitHub):
NativeContinuousRiskAllocator.cs 21e2b2229f494887fc72063a81befd31bfac2426
CleanSlateSignalCandidateBuilder.cs c456f3a444a35e02f85e975245750db70fd34428
CleanSlateReplayRunner.cs 3a05766caf7d5d28bc29a98c29dd6aa6c237f350
DynamicUniverseEligibilityEngine.cs e7cf036a209de4f982092a3b0014dc2b217a63ec
NativeExecutiveAuthority.cs e1d5e0cfb2a684190ba1da4e68f0cbecb2ff26f5

### E487 · Control de unități și limită a interpretării frontierei pe portofoliu

Builder L195–224, allocator L603–675. Dacă o unitate nouă reprezintă u unități vechi, edge, sigma monetară, WCL și marja liniare per unitate se multiplică cu u, iar volumele min/max/pas se împart la u. Frontiera și celelalte plafoane de volum se împart la u. La pas reprezentabil, grila economică rămâne identică. Control pozitiv în 216 combinații × 5 exprimări (1080 evaluări). Fără concluzie despre precizia extremă decimal C#, rotunjirea brokerului sau conversia efectivă din fiecare adaptor.

Întrebare diferită: ce se întâmplă dacă două semnale reprezintă aceeași expunere economică? NativeExecutiveAuthority L306–350 verifică perechea simbol–orizont. Replay L821–834 permite evaluarea pe orizonturi distincte, condiționat de emitere și restul filtrelor. În allocator held, factorUsed și marja reduc capacitatea disponibilă, dar uFrontier se recalculează per candidat fără sigma comună cu pozițiile deținute. La E=P=300, room=84, edge=0,10 EUR/unitate, sigma=1, WCL=4,10, marjă=5, min=pas=1, max=100, breaker inactiv, fără cost imediat, frontiera este 4,48638. Prima alocare 4, a doua încă 4 cu 16,40 WCL deja angajat și marjă folosită 20. Total 32,80 sub cap factor 33,60. Pentru două rezultate identice, perfect corelate, expunerea cumulată de 8 are deviație standard 8 EUR față de 4 EUR pentru ordinul unic. Nicio încălcare demonstrată a capului de factor. Formula este pe ciclu. Interpretarea acesteia ca limită globală a expunerii la aceeași sursă de risc nu este justificată. Orizonturi diferite NU implică rezultate identice. Ipoteză de investigat, fără recomandare de blocare a diversificării. Test nativ propus: clonă economică perfectă, apoi orizonturi cu ieșiri diferite, cuantificând suprapunerea temporală, PnL comun și efectul marginal pe portofoliu.

Reproducere Decimal a controlului, fără breaker, fără pending, cu marja utilizată zero în grila sintetică independentă:
```python
from decimal import Decimal as D
from itertools import product
def q(u,e,s,w,m,h,used=0):
    f=D('.8')*e*u/((D(20).ln()/168)*(s*u)**2)
    raw=min(f,(84-h)/(w*u),(D('33.6')-h)/(w*u),(150-used)/(m*u),100/u)
    return max(0,int(raw*u))
for row in product(['.01','.1','.2','1'],['.5','1','2'],['2','4.1','8'],[1,10],[0,16,30]):
    assert len({q(D(u),*map(D,row)) for u in ['.01','.1','1','10','100']})==1
assert [q(D(1),D('.1'),D(1),D('4.1'),D(5),D(h),m) for h,m in [(0,0),('16.4',20)]]==[4,4]
```

### E488 · P1 · Marja marginală pre/post sizing folosește baze diferite chiar la volum identic

Replay L1519–1537,1574 transmite noționalul poziției existente la preț și FX de intrare. DynamicUniverseEligibilityEngine L614–665 calculează marja incrementală a minimului la mid și respinge la depășirea plafonului. Replay L1587–1606 oprește candidatul. În schimb L1634–1658 folosește pentru aceeași poziție prețul de referință al candidatului și conversia curentă. Builder L285–337,347–375. Distinct de E484, fără reducere, fără schimbare FX. Condiții: gate activ, tiers active, același simbol, alt orizont, expunere existentă, fără pending, preț bid=ask pentru a izola baza.

Martor: o unitate existentă la 101, acum 99, FX=1, candidat minim=volum final=1. M(x)=min(x,100)/10+max(x−100,0)/5, plafon cont leverage ≥10. Gate M(200)−M(101)=19,80. Verificarea ulterioară teoretică M(198)−M(99)=19,70. Cu E=300, plafon 50%, marjă utilizată fixată 130,25, totalurile sunt 150,05 și 149,95. Primul refuz închide traseul înainte de a doua verificare. Sens invers, intrare 99 acum 101, rezultă 20,10 vs 20,20. La used=129,85 primul predicat trece iar cel ulterior refuză dacă este atins. Schimbarea deciziei privește exclusiv predicatele de marjă, sub ipoteza celorlalte filtre favorabile. Nu dovedește incidența istorică sau alegerea corectă pentru orice broker. Test nativ: reconciliați baza contractuală folosită în ambele faze, cu martori de control la preț constant și leverage unic, apoi variați separat FX, spread și pragul între tranșe. Nu relaxați limitele.

---

## Ediția 119 — E481–E486 | 28 decembrie 2026

Continuitate Ed118/E480; registru anterior blob 070539db3184dfd693624701f9df49f7dac2e1aa. Prioritate: identitatea economică unică a portofoliului după fiecare eveniment. Sursele din main reconfirmate prin API; 6 martori Decimal cu assert-uri legate de extrasele codului, nu execuție C#, run nativ sau statistică istorică. Condițiile martorilor izolează predicatul în discuție; nu pretindem că toate semnalele/filtrele native au fost reproduse sau că pierderea respectivă a existat în evaluare. În particular, factorii și marjele sunt ipotetice, nu specificații broker. Verificarea obligatorie ulterioară: teste native, paritate și rerulări economice autentice numai după remediere.

### E481 · P0 · Carte nouă + equity vechi la admiterea succesivă

CleanSlateReplayRunner.cs L725–727 calculează equity și o observă; L825–834 (NativeExecutiveAuthority, fără portfolio ranking), L838–870 (legacy) transmit repetat ACELAȘI currentEquity; L1498–1515 reconstruiește cartea și marja, L1576–1619 evaluează eligibilitatea/alocarea cu equity anterior, L1651–1671 revalidează marja tot cu acesta. L1787–1815 adaugă imediat poziția în _openPositions pentru intrările neamânate; L872–873 termină step fără observare post-admitere. L1995–2015 equity modelată include PnL bid/ask, comision dus-întors și swap. NativeContinuousRiskAllocator L651–653: plafon marjă 50% equity. În cazul execuției sintetice imediate cu referințe valide, costul produce salt în jos de equity, dar următoarea admitere vede doar schimbarea cărții și marjei.

Martor: E=P=300 EUR; două simboluri, fiecare cu volum legal fix și marjă 75 EUR, presupunând că toate celelalte filtre permit; spread 0,02 și comision total 0,08 EUR per fill de q=1, FX=1. După primul fill E=299,90; marja totală propusă la al doilea =150. Vechea limită 150 admite predicatul de marjă, noua limită 149,95 îl refuză; după ambele fill-uri cap=149,90. Nu este dovada unui ordin broker sau a unei încălcări DD reale. Dacă decizia rămâne neexecutată, nu se deduce fictiv costul din equity, ci se rezervă separat (E485). Test de acceptare: batch de două fill-uri, equity/book simultane și invarianta marjei după fiecare tranziție; pentru intent-only, rezervare conservatoare și revalidare la fill.

### E482 · P0 · Citirea raportului schimbă starea observată / drawdown

ReplayRunner L1275–1282 BuildResult() calculează equity și apelează _peakEngine.ObserveEquity(finalEquity) și RecordMaxDrawdown; L2115–2119 persistă maximul DD. CashFlowAdjustedPeakEngine L869–894 modifică CurrentEquityEur, NavPerUnit, peak și stale flag; Replay normal nu observă equity imediat după ultima admitere (E481). Un raport intermediar nu este read-only: poate include un moment de equity care nu intră în rezultatul unei rulări fără apel intermediar. Raportul final nu recuperează automat un minim intermediar. Martor izolat: equity 300 înainte de intrare, 299,90 imediat după fill și 300 la următorul mark, fără alte observații între ele. Citire intermediară: maxDD=0,0333333%; fără citire: maxDD=0%. Consecință de determinism al raportului; dependența altor decizii/breaker de această stare rămâne de testat. Test de acceptare: aceleași evenimente, zero/una/multiple citiri între evenimente => digest, maxDD și starea economică identice. Observația trebuie parte a tranziției evenimentului, nu efect al raportării. Nu certificăm acoperire intrabar prin această remediere singură.

### E483 · P0 · Conversia în EUR a riscului poziției rămâne cea de la fill

Replay L1787–1815 salvează FX, gap/slippage, cost și marjă de la intrare. L1995–2009 equity folosește conversia curentă (fallback la pos), în timp ce L2038–2056 BuildOpenExposures actualizează prețul de referință, dar livrează pos.EurPerUnitPerPrice capturat la intrare; nu există reasignare a acestei proprietăți în fișier. Cloud cBot MxmCloud.CleanSlate.cs L539–575 recapturează terms.EurPerUnitPerPrice și margin p.Margin, iar CleanSlateBrokerLedgerBridge.cs L893–911 folosește FX din snapshot-ul poziției. NativeContinuousRiskAllocator L428–437,543–552 evaluează WCL în EUR pe această conversie. Riscul în EUR și equity în EUR pot fi evaluate la cursuri diferite în aceeași fotografie de portofoliu.

Martor cu gap declarat 3% (factor/simbol cu floor aplicabil ≤3%), preț ref 100, stop 98, slip 0,1, q=8, close cost 0,50, cross close=true. FX intrare=1, FX curent=1,1. WCL=41,30 respectiv 45,38 EUR. Dacă E=260 și peak=300, floor=216, rezervă 44, starea veche trece predicatul global (218,70), starea revalorificată cade (214,62). Nu certifică efectul unui simbol real; un test nativ trebuie verifica și efectul gap floor, alte protecții și curs stale/necunoscut. Test de acceptare: aceeași cotație executabilă, FX modificat, echivalență equity/WCL/decizie pe Core–Replay–Cloud, fără amestec de epoci.

### E484 · P1 · Marja validată neliniar la intrare este redusă liniar după reducere parțială

Replay L1651–1671 VerifyPostSizingMargin folosește funcția de tiers la volumul legal; L1807 stochează marja verificată, L1119–1126 reduce proporțional pos.MarginEur, L1512 însumează marjele memorate. În acest fișier celelalte update-uri de pos.MarginEur nu revalidează la schimbarea prețului/conversiei/tier-ului. CleanSlateSignalCandidateBuilder.cs L285–295,303–337 calculează diferență de marjă cumulativă progresivă. Exemplu izolând o poziție fără altă expunere pe același simbol, notional initial 400 EUR, primul interval până la 100 la leverage 50, restul 20, leverage cont ≥50; 17 EUR inițial. După reducere la 200 EUR: Replay 8,50, exact aceeași formulă de tiers 7 EUR. Cu rest portofoliu marjă 141,50 și E=300 (fixate pentru predicat) + noua propunere marjă 1 => 151 (refuz) versus 149,50 (încape). Aceasta poate bloca oportunități fără justificare; nu implică garantarea unei anumite marje broker sau că diferența e mereu într-un sens după modificarea termenilor. Cloud recitește p.Margin; paritatea cu brokerul rămâne de demonstrat. Recalculare la fiecare schimbare de volum/preț/FX/tiers conform contractului de marjă, inclusiv grupările de simbol și agregat.

### E485 · P0 · Intenții neexecutate rezervate ca Held, dar fără entry cost

Replay L1816–1825 mută intrarea amânată din _openPositions în _heldEntryFills; L2058–2078 o consideră Held și EntryCostEur=0; L1995–2009 PnL nu include această colecție. Cloud L2120–2155 adaugă expunere Held cu entry cost zero atât după emiterea intenției cât și când așteaptă CLOSE. NativeContinuousRiskAllocator L428–437 adaugă costul entry doar pentru Pending. În acest traseu intenția neconfirmată nu a suportat costul în equity, dar nici nu-l rezervă în WCL. Exemplu izolând numai comisionul, referință/țintă egală la 100, q=4, SL=98, slip=0,1, gap=3%, FX=1, close=0,50, entry=1 EUR, floor de gap aplicabil ≤3%. WCL Held 20,90, Pending 21,90. E=P=300, room84, cap factor33,60, candidat același factor WCL12: 32,90 trece, 33,90 cade. Restul filtrelor presupus favorabil. Nu sugerăm că intenția este ordin broker; tocmai separarea stării economice este necesară. Remediere de evaluat: intenție ≠ fill; contabilitate rezervare entry/spread/marjă/stress o singură dată înainte de confirmare; transfer atomic la Held și revalidare la execuție, fără dublare de marjă (allocator L624 adaugă PendingMargin separat). Relevă o problemă distinctă de anulare/preț stale (E442–443) și cost după sizing (E474–475).

### E486 · P0 · NAV de flux anterior tick/bar evaluat cu observație viitoare în LiveOperational replay

Replay L548–557 inserează cotațiile momentului t în cache. L569–587, pentru cf.Timestamp<t, spune că fluxul se aplică anterior exiturilor, dar calculează floatingAtCf cu barBySymbol și timestampUtcMs=t, nu cu informația disponibilă la cf.Timestamp. CashFlowAdjustedPeakEngine L505–526 interzice fluxurile în HistoricalQualification; L546–582, când lipsește PreCashFlowEquityEur, folosește RealizedBalanceEur+floatingPnl transmis, emite/răscumpără units la acel NAV și actualizează peak. Cu valoare pre-flow exactă furnizată de broker nu se manifestă acest defect specific. Martor: 300 EUR realizat, floating 0 la depunerea ipotetică +150, mark ulterior +30 EUR; E ulterior 480. Corect 450 units, NAV 1,06666667; mark ulterior folosit prematur: NAV la flux 1,10, units 436,36363636 și NAV ulterior 1,10, deși aceeași equity finală. Astfel rata de performanță și peak/headroom pot fi contaminate temporal; nu se atribuie efect unei rulări istorice fără flux. Test nativ: intercalează flux între mark-uri cu/fără dovadă broker, include swap și stop; nu fabrica precizia din last-known mark dacă valoarea exactă este necunoscută; aplică politica fail-closed/interval demonstrat existentă.

**Decizie de audit:** centralizarea logică a autorității nu înseamnă adăugarea unui nou modul arbitrar. Invarianta transversală: la fiecare eveniment economic, aceeași versiune a stării (moment, poziție confirmată vs intenție, equity, conversie, cost, rezervă, marjă, peak) alimentează toate verificările. Niciun raport nu mută starea. Prioritizează teste de tranziție și paritate pe traseul existent înainte de noi familii/surse de semnale sau observatoare. Nu relaxăm 300 EUR istorici, 12 luni, HARD21, DD<30%, stateless, zero LIVE/DEMO/ordine. Nu afirmăm că aceste șase constatări explică integral deficitul economic sau că repararea lor garantează profitul.

---

## Ediția 118 — E474–E480 | 28 decembrie 2026

Continuitate Ed117/E473, blob registru anterior c8b57e44bb25df0080e652bf27445574c283a86d. Prioritate: corectitudinea ecosistemului și contradicțiile sistemice înainte de optimizare. Investigația urmărește aceeași oportunitate prin build, eligibilitate, dimensionare, costuri, revalidare, management și portofoliu. Surse main recuperate/reconfirmate prin API; martori Decimal transcriși pe formulele din cod, nu execuție C#, calificare economică sau date broker. E448–450 privind contabilizarea, E455–460 privind autoritatea de risc și rotație și E461–473 privind Shadow rămân valabile în limitele lor. Nu sunt introduse noi module.

### E474 · P1 · Același contract, trei definiții de comision minim

CleanSlateSignalCandidateBuilder.cs L195–219 construiește ExpectedCostPerUnitEur numai din entry+close liniare. ReplayRunner L1608–1619 și CloudAdapter L1940–1955 transmit minimul și swap-ul către DualModeContinuousRiskAllocator. CashFlowAdjustedPeakEngine.cs L1297–1310 aplică max(q*(entry+close), minimumCommissionEur), adică un singur minim pentru dus-întors. DynamicUniverseGate (CleanSlateObservabilityTelemetry.cs L195–210) comprimă comisioanele entry/close într-o medie; DynamicUniverseEligibilityEngine L548–563 aplică de două ori max(q*medie,minim). CleanSlateFillRevalidator L155–170 aplică independent max(q*entry,minim)+max(q*close,minim). CleanSlateCausalActiveManagement.cs L267–281 aplică tot independent cele două minime. Replay implicit strict per-side (E448). Nu certificăm schema contractuală broker; demonstrăm nealinierea formulelor în traseele cu aceeași valoare transportată.

Matematic, max(a+b,m) ≤ 2max((a+b)/2,m) ≤ max(a,m)+max(b,m) pentru a,b,m≥0; a doua inegalitate strictă când un sens este sub minimum și celălalt peste. Martor q=1, comision proporțional entry=0,18, close=0,02, minim=0,10 EUR, gross 0,25 EUR, slippage suplimentar 0,01 EUR, spread/swap/conversie 0. Wrapper și gate folosesc comision 0,20; gate NET +0,04; fill comision 0,28 => NET −0,04, rotatorul îl consideră neavantajos (două rezerve slippage dacă același input). Cu comisioane simetrice sub minim, wrapper poate folosi un minim 0,10 versus 0,20 în gate/fill. Martorul presupune celelalte filtre favorabile și o cotație validă; nu atribuim o intrare reală sau pierdere. Fill-ul poate refuza corect (dacă revalidarea este activă). Mai mult, fără fill-time quote provider, aceste două verificări nu sunt obligatoriu executate pe traseul Replay analizat (L1682). Test nativ: termen per-side/per-ticket explicit, contract asimetric și simetric, volum legal, minimum roundtrip versus per fill, toate etapele trebuie să folosească aceeași funcție de cost sau să explice deliberat diferența.

### E475 · P0 · Costurile adăugate după sizing nu revalidează plafonul factorului

NativeContinuousRiskAllocator L640–675 dimensionează folosind WCL aditiv, limita globală și FactorCapFraction=0,40 din room. DualMode wrapper L1297–1335 adaugă extraFixedCost (diferența minimului + swap), apoi verifică numai equity − held − adjustedWcl ≥ floor; nu reaplică factor cap asupra adjustedWclNew. Returnează Admitted=true și WCL mai mare. Atât Replay cât și Cloud apelează wrapper-ul. Defect de coerență al contractului chiar folosind semantica proprie de cost a wrapper-ului, independent de corectitudinea tarifelor broker.

Martor E=peak=300 EUR, floor=216, room 84, plafon factor=33,60, carte liberă, q min=1, pas=1, max=4, price=100, FX=1, stop-distance=5,38, slippage=0,006 (peste ambele limite minime), gap 3% (factor/simbol cu floor 3%), entry=close=0,002 EUR/unitate, gross=0,30, sigma=0,10, minim comision 0,08 EUR, swap 0, marjă presupusă 5/unit. WCL nativ per unitate=8,39; q=4 WCL 33,56, respectă plafonul 33,60. Cost liniar 0,016, minim wrapper 0,08, extra 0,064; WCL ajustată 33,624 depășește plafonul factorului, dar rămâne sub room 84; wrapper nu o respinge. În semantica separată pe sensuri ar fi 33,704. Minlot WCL și costul pot încapea în gate (nu pretindem că am produs semnalul nativ). Exemplul este o evaluare matematică izolată, nu certificarea unui cap broker sau a unei încălcări DD reale la nivel de portofoliu. Revalidatorul din E260+ (verifică factor față de room la 0,70 și max(stop,gap)) nu este dovada remedierii acestei discrepanțe. Soluție de verificat: evaluate la volumul legal cu costurile integrale înaintea admiterii, apoi revalidare a TOATE limitele, nu doar global floor. Nicio relaxare.

### E476 · P1 · Frontiera de dimensionare rămâne calculată din edge anterior swap-ului

NativeContinuousRiskAllocator L644–656: uFrontier=0,8*(gross−ExpectedCostPerUnit)/(ln20/(2room)*sigma²). Builder L195–219 asignează numai costurile liniare. Wrapper L1304–1317 verifică profitabilitatea după comision și swap, dar nu recalculează FrontierVolume; L1320–1335 verifică doar floor după cost suplimentar. CleanSlateFillRevalidator L168–179 testează NET>0; L194–243 verifică WCL și factor, nu frontiera de volatilitate.

Martor E=P=300, room=84, gross=0,11 EUR/unitate, comisioane liniare 0,01, swap=0,06 EUR/unitate în orizontul cauzal, sigma=2 EUR/unitate, minim=1, fără minim fix, spread/slippage ignorate doar pentru ilustrarea diferenței frontierei (orice cost suplimentar nenegativ scade și mai mult edge-ul). uFrontier inițial 1,12159555, după swap net încă pozitiv 0,04, dar uFrontier=0,44863822. În contractul matematic inițial, minimul nu ar mai trece frontiera dacă estimatorul ar utiliza acest NET. Wrapper poate păstra volumul admis sub celelalte filtre presupuse satisfăcute. Nu rezultă automat o pierdere, încălcare a DD sau că formula de frontieră este statistic optimă. Este o inconsistență verificabilă de intrări/criterii: același net trebuie să fie folosit atât pentru validarea edge-ului, cât și pentru calculul dimensionării, cu costuri dependente de q și o funcție-obiectiv explicită. Test nativ minlot, swap înainte/după rollover, cost invariabil versus schimbat și frontieră la limita pasului.

### E477 · P1 · Filtrarea economică la lotul minim poate elimina toate volumele înainte să fie testate

Gate DynamicUniverse L548–563,595–601,738–771 decide cost și NET la minLotNotional; Replay L1576–1605/Cloud L1896–1934 termină candidatul înainte de allocator dacă gate nu este eligibil. Aşa cum E262 a găsit alte estimări divergente în experimentul orar, aici verificăm explicit traseul nativ. Costul fix pe tranzacție nu este proporțional cu q, astfel NET/minlot negativ nu implică inexistența oricărui volum legal pozitiv.

Martor cu q în {1,2,3,4}, preț 100, FX=1, gross=0,13 EUR/unitate, minim separat 0,10/sens, entry/close proporțional 0,005/unitate fiecare, slippage 0,01/unitate, spread/swap/conversie zero. NET anticipat complet sub aceste ipoteze: −0,08; +0,04; +0,16; +0,28 EUR. La q=1 gate refuză nonpositive NET, cost 21 bps sub plafonul implicit 35. La q=4, stop-distance=1, gap 3%, WCL ilustrativ complet 16,24 EUR < 18 EUR (6% equity) și < factor cap 33,60; cu sigma 0,4 EUR/unitate frontiera aplicată edge-ului complet per unitate depășește 4; marjă exemplu 5/unitate ≤150. Posibilitate matematică, nu prognoză validată sau dovadă că toate alte porți/condițiile native s-ar satisface în piața reală. Nu propunem mărirea expunerii pentru ca un semnal slab să pară profitabil. Verificarea de fezabilitate economică trebuie să distingă (a) minimul imposibil din risc/marjă (nu se forțează volume mai mari), (b) minimul costisitor, dar volum legal superior eventual posibil. Căutare limitată pe grila contractuală, sub aceleași protecții; comparare cu WAIT și alternativele de portofoliu, nu admitere obligatorie.

### E478 · P1 · Post-sizing marjă exactă refuză candidatul integral când volumul ales nu încape

Builder L247–337 calculează marja marginală progresivă reală pe tier; L344–371 verifică doar decision.VolumeUnits. Replay L1651–1671 și Cloud L1962–1981 setează VolumeUnits=0 la refuz; nu recalculează un volum inferior în respectivele ramuri. Este o protecție legitimă (nu se relaxează), dar lipsa unei căutări legale poate crea falsă imposibilitate la nivel de oportunitate.

Martor E=300, marjă deja angajată 140 EUR, plafon total 150 EUR, buget 10 EUR. q min=pas=1, max=4, notional=100 EUR/unitate, marjă liniară 2 EUR/unitate. Tiers 50x pe primii 100 EUR, 20x ulterior (ilustrativ, nu tarife broker). Cu restul limitelor favorabile, allocator poate alege q4 estimând 8 EUR; marja exactă q1=2, q2=7, q3=12, q4=17. Post-sizing respinge q4, deși q2 încape ca marjă. Nu pretindem că q2 are avantaj/risc suficient sau că această situație a apărut în rularea istorică. Criteriul corect: fiecare volum alternativ trebuie recalculat complet (cost/edge/riscuri/marjă/factor/portofoliu) în starea curentă și refuzat dacă nu există volum integral eligibil. Estimator indisponibil sau quote invalid rămân fail-closed, fără căutare permisivă.

### E479 · P1 · Managementul păstrează edge-ul de dinaintea revalidării

Replay L1739–1748 primește UpdatedExpectedNetEur (FillRevalidationResult L245–253) calculat per volume după costuri. L1758–1761, la acceptare, păstrează numai ExecutableFillPrice; L1813 stochează InitialExpectedEdgeEur=max(0,(candidate.ExpectedGrossPerUnitEur−candidate.ExpectedCostPerUnitEur)*q), din estimarea structurală pre-revalidare. Cloud L2062–2066 păstrează preț/marja/bară, nu UpdatedExpectedNetEur. În E458 am identificat separat riscul de rejudecare retrospectivă a edge-ului Cloud cu equity curentă. Management L141–155 folosește valoarea inițială în baza rezidualului, înmulțită cu fracția rămasă, apoi eventual aplică semnalul curent.

Martor q=1, gross=0,50 EUR; costuri liniare entry 0,18 și close 0,02, minim 0,10/sens și slippage 0,01; spread/swap/taxe/drift zero. InitialExpectedEdgeEur stocat=0,30 EUR, UpdatedExpectedNetEur=0,21 EUR. La H/2, baza reziduală este 0,15, față de 0,105 într-un control pur de consistență care ar folosi aceeași fracție pe NET actualizat. Nu afirmăm că 0,105 este valoarea economică corectă de continuare (costurile deja realizate și payoff-ul condițional sunt diferite) și nici că managerul neapărat schimbă acțiunea. Dovada: pierderea informației actualizate între autorități, încă o convenție economică. Soluție de verificat: lineage imuabil al edge-ului la decizie, la fill și costurile realizate, apoi evaluarea marginală continuare vs ieșire în același snapshot de portofoliu. Nu folosiți pur și simplu profitul inițial linear ca profit viitor și nu impuneți time-exit universal.

### E480 · Test integrat, neimplementat

Criterii de falsificare, surse și martori verificați în arhiva Library, ID libfile_df60a427be0081918f3209271d2c5483. Nu am efectuat calificare monetară și nu am schimbat cod/main, constrângerile sau activitatea Grok.

---

## Ediția 117 — E467–E473 | 28 decembrie 2026

Continuitate Ed116/E466. Registru anterior e54846d04741dcf5e85790a4c4596702e9acd9b9. Prioritatea permanentă: contradicții sistemice, autoritate economică unică, nu dezvoltare mecanică. Întrebarea OWNER: ce este Shadow, dacă este necesar și dacă un contrafactual care nu reproduce tranzacția ar putea face mai mult rău decât bine. Nu echivalăm toate contrafactualele cu tranzacții și nu presupunem că Shadow trebuie activat monetar. Verificarea este pe cod main și martori matematici izolați, nu backtest autentic / execuție C# / broker. Cele două surse Shadow/observability au fost descărcate base64 și Git SHA-1 recalculat exact; blob Replay reconfirmat. Nicio modificare cod/main, risc, LIVE/DEMO/Cloud/ordine reale, nici acțiuni asupra Grok.

### E467 · P1 · Capacitatea experienței virtuale introduce cenzurare structurală a orizonturilor

ShadowCounterfactualReplay.cs L19–20,227–269: MaxPendingEpisodes implicit 512; când coada este plină, se elimină cel mai vechi episod înaintea maturizării. L277–315: maturizarea cere indexul scadent și cotație disponibilă. Integratoarele din E464 maturizează înainte de enqueue la pasul comun. Așadar, creșterea universului informațional sau a numărului de familii/orizonturi poate reduce numărul de experiențe utilizabile, selectând orizonturi/piețe după ritm și ordinea de sosire, fără legătură directă cu valoarea economică.

Probă exactă a regulii FIFO Python, 12 pași de intrări, apoi flush maturizări, quote-uri valide la fiecare pas; H4 = patru pași, nu validare economică a H4:
* 100 de episoade H4/pas: 1.200 înscrise, toate 1.200 maturizează.
* 200 H4/pas: 2.400 înscrise, numai 512 maturizează (21,33%), 1.888 evacuate. Mai multe oportunități înscrise, mai puține rezultate.
* 100 H1 + 200 H4/pas: toate cele 1.200 H1 maturizează, doar 412/2.400 H4 maturizează (17,17%), 1.988 evacuate. Nu se pretinde că această încărcare a existat în rulările native. Nici că fiecare ordin de enqueue produce exact aceleași valori; sunt martori valizi ai mecanismului.
Criteriu: raport pe orizont/familie/asset/reason, reconciliere enqueued = matured + pending + evicted + invalid/censored, fără a interpreta datele lipsă ca zero. Evitarea dominării de fluxul cel mai dens fără a investi orbește în memorie și fără storage local. Selecție limitată și ponderată numai dacă validată; verificare capacitate, restart și cost CPU.

### E468 · P1 · Identitatea experienței și cohorta accepted/rejected nu au integritate completă

CleanSlateObservabilityTelemetry.cs L390,493–541: EpisodeKey=(Symbol,Direction,HorizonBars,CreatedBarIndex), fără ID unic, familie sau timeframe. EnqueueEpisode L232–269 nu deduplică o asemenea cheie. RecordShadowEnqueued suprascrie tag-ul, RecordShadowMatured îl elimină la prima maturizare. Probă a contractului public: două episoade distincte cu aceeași cheie, prima admitted +20 bps și a doua rejected −10 bps -> tag rejected atribuit primei maturizări (+20 bps), a doua nu are tag. Media totală +5 bps corectă, dar cohorta rejected are semn greșit față de populația intenționată. Nu afirmăm că acest colaps s-a produs în vreun run sau este accesibil tuturor configurațiilor native. Test nativ de unicitate și corespondență înainte de exploatarea unui canal multi-family/multi-timeframe.

Separat, Shadow L295–310,339–361: nod scos înainte de validarea quote/cost, unele căi invalid nu măresc nici matured, nici evicted. L572 din telemetrie raportează evicted FIFO, nu invalid removal. BuildShadowSummary L562–578 și contract L27–39 publică mediile accepted/rejected, dar nu numitorii cohortelor maturizate, zero pentru lipsa observațiilor. Nu este dovadă că BuildShadowClosedQuote generează astfel de quote-uri invalide în fluxul normal; demonstrăm lipsa contractului public al terminalelor și ambiguitatea sumarului. Închidere: identificator imuabil, o terminalizare per episod, motive explicite (invalid/no quote/evicted/matured), raportarea potrivirilor și a numitorilor, inclusiv diferența admitted vs fill din E465. Nu extrapolați din media virtuală fără mărimea și compoziția cohortei.

### E469 · P1 · Ordinea arbitrară a experiențelor simultane poate inversa verdictul statistic Shadow

Shadow L289–360 iterează lista FIFO și actualizează RLS separat pentru fiecare episod maturizat. L25–30,440–485: rho=0,998, H update=rho H+(1−rho)lambda0 I+xxᵀ, g=rho g+xy; o depreciere la fiecare episod, nu la fiecare moment economic. Aceasta face ca ultimele episoade dintr-un lot simultan să cântărească mai mult doar prin ordinea de procesare. Nu este același lucru cu adaptabilitatea temporală legitimă.

Martor: 512 rezultate maturizabile la același pas și cu aceeași intrare x=(1,0,…,0); 256 de +100 bps și 256 de −100 bps. Nicio altă informație, media aritmetică 0. Parametrii impliciți, restricția scalară exactă a sistemului diagonal (cele șapte coordonate zero). Dacă întâi se procesează −100 și apoi +100: predicție +24,796609, incertitudine 5,231004, LowerBoundNetBps +16,191608. Dacă invers: predicție −24,796609, incertitudine identică, lower bound −33,401609. Toate 512 actualizările intră la timp, nEff≈320,6063. Nu sunt rezultate native, dar formulele sunt exacte pentru martor. Aprobarea monetară nu se deduce din lower bound. E461 constată că acest context nu este consumat direct pe traseul nativ inspectat: nu atribuim pierderi actuale acestei discrepanțe.

Convergență: permutarea simbolurilor evaluate la același timp nu ar trebui să schimbe estimarea în absența unei justificări economice predefinite pentru ponderi. Testează batch cauzal, cu depreciere pe timp/lot, nu mecanic pe număr de episoade, și ponderi dependență; validează același contract în Core–Replay–Cloud dry-run. Nu impune un estimand nou fără evaluare.

### E470 · P1 · Volumul de experiență nu echivalează cu informația independentă (extinde E03)

Shadow L33–41,406–422,484–485: IsReady pe MaturedCount≥20, nEff=rho*nEff+1. Nu există corecție pentru redundanța realizării, suprapunerea orizonturilor sau dependența seriilor în aceste formule. EffectiveObservations este masă exponențială a numărătorii, nu dimensiune efectivă statistică certificată. L402–413 calculează uncertainty din xᵀP x × var reziduală; este incertitudine a predicției medii modelate, nu limita pierderii de poziție, interval predictiv al unei tranzacții sau WCL.

Martor scalar x=(1,0,…), o singură realizare +30 bps copiată de 1,20,512 ori. Predicțiile 2,7322 / 20,1374 / 29,6621; incertitudini 3,5464 / 2,6621 / 0,22045; lower bounds −3,1016 / +15,7583 / +29,2995; la 20 mature IsReady devine true. nEff 1 / 19,6245 / 320,6063. Nicio informație independentă suplimentară în contraexemplu; modelul se comportă însă ca învățare suplimentară. Nu afirmăm că seriile reale sunt copii exacte sau că semnul istoric rezultă din acest efect. Test de redundanță și overlap, separarea incertitudinii de inferență de cea a payoff-ului, evaluare pe blocuri independente. Nu confunda scorul statistico-matematic cu garda monetară de risc.

### E471 · Observație matematică, nu defect economic demonstrat

RLS cu uitare pe episod și FTRL cu pierderi cumulative au obiective temporale distincte; martorul de schimbare de regim și limitele sunt păstrate în arhiva de probe. Nu atribuim stagnarea acestui fapt fără demonstrarea contribuției în fluxul monetar.

### E472 · P1 · Contrafactualul de preț nu identifică rezultatul monetar al poziției, chiar CU același orizont și costuri comparabile

Răspuns direct la ipoteza OWNER, distinct de diferența de clock E464. ShadowClosedQuote (Shadow L62–70) conține MidClose/costuri, nu low/high, stop, management, mărimea poziției, buget și evenimente de portofoliu. L277–360 etichetează gross = direction*(midFinal−entryMid)/entryMid și NET după costuri; nu aplică stop-loss sau politica economică a poziției. ReplayRunner L618–658 aplică stop LONG pe bidLow≤StopPrice și fill gap-aware; L701–710 închide la bid/ask la orizont în absența unei ieșiri anterioare. L759–783 transmite separat numai cotația de close Shadow. Aceeași traiectorie de închideri nu garantează aceeași traiectorie de execuție.

Martor cu H=2, LONG condiționat de admitere, EntryMid=100, EntryAsk=100,01, stop=98,01, 1 unitate, FX=1 EUR/price/unit, fără comision, swap sau slippage, fără acțiune suplimentară de guard/management, close-uri mid 100 → 100 → 102 cu același spread 0,02. În prima bară după intrare, bid open=99,99 și high=100,49; A bidLow=97,99, B bidLow=99,49. Shadow primește aceleași close-uri și costuri și raportează pentru AMBELE +198,0392157 bps NET (gross +200, spread ≈1,9607843 bps). Regula Replay pe A închide la 98,01, rezultat −2 EUR; B fără atingere stop supraviețuiește și închide la bid=101,99, rezultat +1,98 EUR, în scenariul izolat. Nu presupunem validarea tuturor celorlalte filtre cu exact aceste date. Martorul nu sugerează eliminarea stopului sau H universal, ci dovedește imposibilitatea echivalenței generale a țintei terminale cu payoff-ul politicii.

Un observator de randament la orizont poate fi util ca predictor de context, dacă semnalul este validat separat pentru deciziile ulterioare. Devine potențial nociv atunci când este confundat cu profitul realizabil, valorificat în sizing/admitere sau recalibrare fără demonstrarea relației cu aceeași politică de execuție. Din E461 nu rezultă că este sursa monetară directă a pierderilor actuale. Un contrafactual politic complet ar trebui să respecte aceleași reguli, intrări cauzale, competiție pentru capital, ordine pending, cost/swap/FX, stop/management și evenimente de portofoliu. Nu permitem finanțarea simultană fictivă a tuturor alternativelor cu același capital; comparăm portofolii alternative FEZABILE, fiecare cu capitalul unic și constrângerile OWNER. Un rezultat virtual rămâne ipotetic și nu se contabilizează ca tranzacție reală, profit sau HARD21.

### E473 · Ipoteză metodologică, păstrată separat

Criteriile experimentale de păstrare a Shadow, probele E467–E472, sursele și scriptul sunt în arhiva Library, ID libfile_1f14f45aa8008191898c191b65d214b1. Nu am efectuat calificare monetară și nu am modificat cod/main sau mandatul Grok.

---

## Ediția 116 — E461–E466 | 28 decembrie 2026

Continuitate Ed115/E460, registru anterior blob 29a682701658248b00200f4305ac56373331e2bc. Investigația urmărește bucla informație → predicție → decizie comună → experiență → decizie următoare, nu inventarea unor noi algoritmi. Surse main verificate prin blob; martori aritmetici și aserțiuni pe contractele sursă, nu execuție C# ori backtest autentic. Separăm neconectarea demonstrată de ipotezele privind cauza economică.

### E461 — Shadow învață matematic, dar nu furnizează feedback autorității native pe traseul inspectat (P1, integrare fundamentală)

* ShadowCounterfactualReplay.cs L349–360 actualizează Bayesian-RLS și FTRL la maturizări; L374+ oferă EvaluateContext. ReplayRunner L760–793 și CloudStatelessAdapter L1667–1704 apelează OnBarClosed și transmit maturizările în RecordShadowMatured (telemetrie). Construiesc apoi ExecutiveSnapshot exclusiv din bare/economie/equity/perechi deschise și, opțional, parametrii EXP-C1. NativeExecutiveAuthority.cs L123–134,294–303 confirmă contractul snapshot-ului și sursele interne ale semnalelor. Căutarea tuturor referințelor _shadowReplay din cele două fișiere integratoare indică inițializare, enqueue, maturizare, sumar și acces public; nicio utilizare EvaluateContext în fluxul lor. Această concluzie privește traseul NativeExecutiveAuthority inspectat, nu toate programele Wave2Eval, alte aplicații sau mecanismele interne de învățare ale executivului.
* Un estimator poate avea mii de actualizări și totuși să nu aibă efect incremental asupra acțiunilor native în aceste apeluri. Nu s-a demonstrat că acest estimator ar aduce profit dacă ar fi cuplat; tocmai de aceea nu se recomandă conectarea automată sau scăderea porților de risc. Eticheta corectă deocamdată: observator/experiment, nu contribuție monetară demonstrată. Test nativ de izolare: aceleași bare, capital și configurație executivă, schimbă legal numai starea Shadow; măsoară digest decizii, alocări, fill-uri simulate; dacă se dorește feedback, apoi ablație preînregistrată cu and/or fără feedback, inclusiv control negativ și OOS. Necesită remedierea E462–465 înainte ca modelul să devină autoritar.

### E462 — Pierderea identității economice pe canalul de experiență și populație selectată (P1)

* Replay L825–833, Cloud L1799–1811 trec explicit null la MhTsrSignal pentru candidații nativi, deși execSet are semnalele native. BuildShadowEpisode (CleanSlateObservabilityTelemetry.cs L328–380) setează muBps=sig?.MuHatBps ?? 0; expertul întâi pornește din |mu|−cost; costul pentru sig null este barCostBps, nu predicția economică completă a candidatului. Candidate.ScoreLowerBound se păstrează; datele cross-market se păstrează ca features. Nu se transmit FamilyId, Timeframe, PredictedGrossEdgeBps, VolatilityRatio (implicit LEGACY, H1, 0, 1 conform ShadowCounterfactualReplay L45–60,72–84). Câmpul direcție și orizontul se păstrează. CleanSlateCandidate are Family și ExpectedGrossPerUnitEur/ExpectedCostPerUnitEur (L52–73).
* Martor de proiecție, nu fixture integrat: două semnale native cu gross 4 și 40 bps, cost bară 3, familii diferite, produc același expert direcțional −3 bps și aceeași metadată LEGACY/H1/gross 0/volratio 1 pe acest canal. Nu afirmăm că toate features sau acțiuni sunt identice: scorul LCB și contextul pot fi diferite, iar prețul și direcția rămân. Pierderea predicției și metadatelor este însă deterministă.
* Și universul de experiență este selectat: NativeExecutiveAuthority L149–164,298–303,332–355 păstrează semnale informative înaintea partition/open filters, dar integratoarele parcurg ExecutableSignals și aplică alte skip-uri (pending, bară absentă, builder null); doar candidații care ajung la gate/reject/allocator pot fi enqueue. Nu este inventarul complet al tuturor oportunităților informaționale. Nu confundăm absența din Shadow cu absența din învățarea internă a executivului. Nu impunem simularea tuturor combinațiilor: testăm eșantionare causală, limitată, stratificată și explicită; fiecare oportunitate observată are ID, proveniență și motiv de cenzurare. Fără a deveni executabilă prin simpla observare.

### E463 — Diversificarea calculată de DynamicUniverse este neutralizată structural la poarta produsului (P1)

* Configuri Replay L96,104,107,339–340 și Cloud L30,33: NativeExecutiveAuthority implicit, gate dinamic implicit activ în constructorii generali; PortfolioCandidateRanking este opțional și explicit LegacyMhTsr-only în Replay. Gate apelat Replay L1576–1585, Cloud L1896–1905. CleanSlateObservabilityTelemetry.cs L230–279 transmite new[] {spec} către DynamicUniverseEligibilityEngine.Evaluate și consumă Eligible. DynamicUniverseEligibilityEngine.cs L267–314 și L798–825 construiește peerSymbols numai din candidații eligibili ai acelei invocări: dacă număr ≤1, avgAbsCorr=0, divMult=1. Rankerul multisimbol intern al gate-ului nu realizează competiție între candidați prin această invocare.
* Martor exact al formulei, pondere ilustrativă 0,5 (nu valoare certificată a configului): rawScore 0,2, corelație absolută cu al doilea candidat 0,9. Gate singleton păstrează 0,2; evaluatorul cu ambii eligibili ar obține 0,11. Indiferent de corelația calculată în CrossMarket, acel mecanism nu poate aplica penalizarea ei dacă are un singur candidat. Scorul evaluatorului nici nu este în sine autoritate monetară. Nu concluzionăm că toate protecțiile de factor, corelație sau portofoliu MXM lipsesc: alocatorul are protecții proprii, iar exec engine are alte informații. Nu înseamnă nici că penalizarea absolută ar fi economic optimă; semnul, direcția și expunerea marginală contează.
* Închidere: măsoară contribuția marginală la portofoliul Held+Pending, la același timp/capital/stres. Testează expuneri puternic corelate/anticorelate, candidați simultani și cele mai bune alternative; insuficiența informației de corelație nu echivalează cu independență. Nu conecta pur și simplu rankerul legacy la autoritatea nativă, nici nu permite depășirea constrângerilor.

### E464 — Confirmarea în produs a orizontului Shadow global diferit de orizontul pe simbol (E02/E301, extindere, nu descoperire istorică nouă)

* Replay L760–782 și Cloud L1667–1687 avansează _stepBarIndex o dată la fiecare pas global. BuildShadowEpisode L367–380 stabilește MaturityBarIndex=stepBarIndex+effHorizon. ShadowCounterfactualReplay L277–315 rezolvă la prima cotație validă distinctă disponibilă la/sau după acel index, păstrând episodul dacă simbolul nu are quote. Replay L592–598,701–710 numără însă BarsHeld numai cu bare ale simbolului; nu asimilăm eticheta HorizonHours cu barele executate fără certificarea semnificației. Shadow L323–337 folosește H nominal pentru finanțare, nu elapsed până la quote efectiv.
* Exemplu artificial: H=4; A intră la 100 în pasul 0; în pașii 1–3 există doar B; la pasul 4 A=102 (prima bară A), la 5 A=101, 6 A=100, 7 A=99 (a patra bară A). Shadow +200 bps BRUT la pasul 4, ținta patru bare A −100 bps BRUT la pasul 7, fără costuri. Nu este încălcare demonstrată a cauzalității (nu consultă viitorul); sunt ținte diferite, chiar cu semn opus în martor. Orizontul economic poate fi în timp calendaristic, bare proprii sau politică de ieșire; trebuie definit și conservat, nu impus close universal la H. Cost de finanțare compatibil cu intervalul efectiv; probe sesiuni asincrone, gap, weekend, timeframe; separat estimări contra execuții.

### E465 — Continuitate a experienței și cohorta accepted/refuzată: semantici diferite de execuție (P1/observabilitate)

* CloudStatelessAdapter L695–737 reconstruiește adaptorul, inclusiv _shadowReplay nou și _stepBarIndex=0. L872–910 și L1205–1249 warmup feed CrossMarket, executive și opțional MhTsr, fără enqueue/maturizare Shadow. MxmCloud.CleanSlate.cs L714–756 confirmă warmup-ul real al cBot-ului prin WarmupClosedBars (fereastră limitată). Prin urmare starea experienței nu este reconstruită prin această încălzire; restart resetează număr, estimator și pending Shadow, spre deosebire de sesiune continuă care a avut valid maturizări. Stateless nu înseamnă pierderea obligatorie a informației, dar reconstituirea nu e demonstrată aici. E461 arată că lipsa acestui feedback nu se traduce încă într-o diferență demonstrată a acțiunilor. Nu pretindem că reconstruirea integrală a tuturor episodic decisions este posibilă doar cu bare; ar necesita definirea ferestrei/inputs determinist reconstruibile și datele efectiv disponibile, fără LocalStorage.
* Replay L1780–1783 înregistrează decision.Admitted înainte de deschiderea/hold-ul L1787–1824; Cloud L2098–2128 înregistrează înainte de emitere sau hold, fără confirmare broker. Observability L493–541 agregă accepted/rejected după flag-ul de admitere, nu după fill. Accepted este deci semantică de allocator, perfect legitimă dacă se etichetează exact; nu trebuie reinterpretat drept executat. Chiar și un episod admitted care este reținut condiționat și ulterior abandonat poate rămâne în cohorta accepted. Nu pretindem că acest lucru s-a produs pe un anumit ciclu istoric. Se cer etichete și reconcilieri distincte: observat, eligibil, admis, rezervat, intenție, revalidat, confirmat/respins/anulat; în dry-run fără confirmare broker reală. Test restart cu pending multiple/accepted-held, lipsă quote, invaliditate și eveniment terminal.

### E466 — Propunere de teste, păstrată separat de constatările demonstrate

Planul experimental complet (nu o soluție validată) și martorii verificabili sunt în arhiva Library MXM_Ed116_probe.zip, ID libfile_bf18e9ad97f88191a8fabd8279272dca. Nu s-au schimbat codul/main, parametrii de risc, capitalul sau starea Grok; nicio execuție LIVE/DEMO/Cloud/ordine reală. Nu a existat calificare economică.

---

## Ediția 115 — E455–E460 | 28 decembrie 2026

Continuitate Ed114/E454, registru anterior c5ed77d1f9f4a7570eb1e6eab11eb6da3ec01a48. OWNER formulează ipoteza că MXM funcționează ca sisteme distincte care se contrazic. Auditul o testează independent, fără a concluziona a priori că totul este separat. Există clase comune Core (allocator, executive, APM) și acțiuni parțial comune, dar intrările, stările, bugetele și criteriile lor efective nu sunt uniforme. Opt blob-uri reconfirmate/recuperate direct din main. Probe Python izolează predicate și aritmetică, nu reprezintă execuții C# native, tranzacții istorice sau ordine broker. Fără modificări de cod/main, LIVE/DEMO/Cloud, intervenție asupra Grok.

### E455 — Autoritatea de marjă a managerului de poziții nu este aceeași cu a alocatorului: rezultat general, nu numai exemplul istoric E58

* NativeExecutiveAuthority.cs L18–21,91–119,285–296 folosește implicit, EXP-C1 OFF, limite fracționale ale min-lot (marjă 35% equity; WCL 4,5% equity). CleanSlateCausalActiveManagement.cs L255–267,286–289 preia exact minVolume*marginPerUnit pentru candidatul de rotație. ReplayRunner L1165–1180 transmite freeMargin=max(0,E−usedMargin), include pending margin la L1175–1176. Cloud adapter L1371–1386 transmite direct max(0,ledger.FreeMarginEur). Manager L218–222 decide dacă trebuie rotație pe baza acestor bugete. Core allocator L375–378,651–659 limitează marja angajată la 50% equity.
* Pentru Replay, în configurația implicită EXP-C1 off, într-un portofoliu conform plafonului de marjă (used Held+Pending ≤0,50E, marjă per unitate identică la partition și pricing), freeMargin APM ≥0,50E. Orice candidat de rotație de min-lot care a trecut partition cere ≤0,35E. Prin urmare needsMargin nu poate fi declanșat în această subclasă de stări, chiar dacă alocatorul are efectiv zero marjă liberă sub plafon! Rotația poate încă reacționa la needsRisk, dar nu la lipsa specifică a marjei operaționale. Pentru Cloud inferența depinde de semantica reală FreeMargin în snapshot; nu certificăm brokerul.
* Martor numeric E=300 EUR, marjă angajată 130 EUR, candidat min-lot 30 EUR: APM vede 170 EUR; alocatorul vede 20. Contradicție de fezabilitate sub condiții explicite (restul porților presupuse favorabile). Dacă WCL candidat încape în freeRisk APM, rotația nu este investigată din cauza marjei, însă admiterea refuză la REJECT_MARGIN_CAP. E58 a stabilit problema în Wave2Eval istoric, aici sunt reconfirmate sursele produsului și demonstrată implicația generală a celor două fracții, nu o nouă atribuire istorică.
* Soluție de verificat: folosește exact același evaluator de fezabilitate pentru starea actuală și post-acțiune, cu rezerva pending, plafon, factor, volum legal, cost și equity după close; nu relaxa 50% sau HARD DD.

### E456 — Autoritatea de risc: patru diferențe simultane între manager și alocator

* APM Replay L1165–1180 și L1198–1199; Cloud L1371–1386,1438–1439: headroom E−0,70peak; risk Held aproximat max(stop distance la EntryPrice, EntryPrice*gap brut) + slippage; pending numai marja, nu riscul; nu se adună close cost și nu se aplică floor-ul de gap asset-class. În Cloud lipsește din usedRisk poziția pentru care nu se obține TryManagementBar. Replay poate folosi cotă anterioară pentru estimarea generală usedRisk.
* Autoritatea monetară CashFlowAdjustedPeakEngine.cs L276–319 definește safety floor E−0,72peak. NativeContinuousRiskAllocator.cs L249–268,335–367,428–437,543–559,607–625 aplică gap efectiv (FX 2% default), distanța stop la reference price, rezervă gap ADITIVĂ, close și pending entry cost, Held+Pending, factor. Aceste formule pot diverge în ambele sensuri din cauza diferenței de EntryPrice vs current reference; nu susținem că APM întotdeauna subestimează riscul.
* Martor izolat, E=peak=300, FX, Held 5 unități, FX=1, Entry=Reference=100, SL=98, slippage=0,1, gap input 0,5%, cost close 0,5 EUR, pending WCL valid presupus 15 EUR. APM Held risk=5*(max(2,0,5)+0,1)=10,5. Canonical Held WCL=5*(2+0,1)+5*100*2%+0,5=21. Buget APM=90−10,5=79,5; canonical=84−21−15=48. Diferență exact 31,5 EUR. Se separă numeric 6 din tampon, 10,5 din estimarea Held, 15 din pending. Nu sunt euro pierduți, sunt capacități de risc modelate incompatibile. Factor cap și alte porți pot reduce suplimentar capacitatea.
* Consecință: managerul poate declara o oportunitate finanțabilă sau o resursă eliberabilă, fără ca allocatorul să accepte aceeași estimare. Remediere de proiectat: buget public unificat sau API de fezabilitate derivat din același book și model WCL, nu neapărat aceeași funcție pentru scoring vs protecție, dar etichete și semantici explicite, fără duplicarea autorității monetare.

### E457 — Rotație fără coordonare globală: țintă duplicată și alternativă deja interzisă

* NativeExecutiveAuthority.cs L305–350 exclude perechi deschise, dar Replay L416–425,788–791 formează open pairs numai Held + reserved internal, Cloud L1693–1698 numai open broker positions, nu broker PendingOrders. APM BuildCompetingSnapshots Replay L1256–1272 și Cloud L1388–1400 folosesc execSet.ExecutableSignals plus builder, nu verifică pending/held entry restriction, dynamic eligibility, alocatorul post-close și nici nu exclud o țintă deja aleasă de altă poziție. Core APM L204–278 evaluează un singur pos independent; poate produce CLOSE_OPPORTUNITY_ROTATION cu RotatedToSymbol/family/timeframe.
* Replay L1184–1229 și Cloud L1402–1469 apelează fiecare poziție cu ACEEAȘI listă competing și freeMargin/freeRisk neschimbate; înscriu toate close-urile. Replay L1230–1241 păstrează doar PositionId, motiv, volum și due, nu ținta; Cloud L170–181,1467–1469,2164–2177 transformă intenția fără destinație în pending full close. Calea de admitere ulterioară filtrează explicit simbolurile cu pending: Replay L825–833, Cloud L1799–1811. Aceasta confirmă în produs riscul notat în E57 pe Wave2Eval; nu este doar o ipoteză arhitecturală generică.
* Contraprobă a regulii comune (restul validării, 3 bare, fără prioritate 1, presupuse satisfăcute): free margin=100, free risk=10; P1 și P2 au fiecare margin 5, risk 5, close cost 0,1. B are margin nevoie 30, risk nevoie 12, net anticipat 3, cost rotație 0,2; reziduu poziție 0,2, avantaj bps 25. Fiecare manager vede deficit risc și risk eliberabil după close=14,9≥12; avantaj EUR 2,5≥2*(0,3) și >0,15, bps>8. În model ambele aleg B, deși în semantica locală o singură închidere era suficientă. Dacă B este simbol cu pending preexistent și semnal în execSet, lista de activitate poate include B, dar lista de intrări îl elimină determinist în același pas. Nu demonstrăm că toate predicatele executivului/allocatorului pot fi satisfăcute simultan cu exact acest set artificial, nici o lichidare sau un target fill efective.
* Distincție critică: faptul că o oportunitate necesită eliberarea resurselor implică adesea că admiterea curentă corectă o va refuza cât timp close-ul nu s-a executat. Soluția nu este eliberarea prematură a rezervelor. Este o intenție condiționată de rotație (ID unic țintă + surse + validitate + cost incremental + rezervare logică exclusivă), selecție de portofoliu, confirmare close, apoi revalidare și, dacă ținta nu mai are edge, abandon transparent. Nu forța intrarea și nu păstra artificial oportunitatea. Test două poziții vs aceeași țintă, țintă cu pending, expirare, competiție și refuz de close; raportare separat exit-only vs rotație finalizată.

### E458 — Reconstrucția istorică a edge-ului din Cloud poate rejudeca o intrare veche cu capitalul de astăzi

* Replay L1787–1815 conservă InitialExpectedEdgeEur calculat la admitere și L1124 îl scalează la reduce. Cloud L1314–1355 reconstruiește cu un executive shadow, citește istoricul doar până la label.SignalTimestampUtcMs, DAR la L1336 folosește equityEur primit la evaluarea curentă, iar EXP-C1 opt-in L1339 folosește și peak/marjă curente. L1341–1351 caută numai set.ExecutableSignals, nu semnale informative. L1371,1422–1429 transmite equity curentă și, dacă reconstrucția întoarce null, emite HOLD/MANAGEMENT_STATE_UNRECONSTRUCTED_FAIL_CLOSED cu InputValid=false înainte de evaluarea efectivă a managementului. NativeExecutiveAuthority L18–21,91–119,291–296,332–355 aplică min-lot WCL ≤4,5% equity și margin≤35% implicit; semnalele informative pot continua chiar dacă nu trec exec gate.
* Martor EXP-C1 off: la intrare equity 300, min-lot margin 30 și WCL 12, candidat trece partition (WCL ceiling 13,5). Mai târziu equity 250, același istoric și același semnal presupus, shadow impune WCL ceiling 11,25, respinge candidatul istoric din ExecutableSignals, initial edge nu se reconstruiește, managementul se oprește. FloorGuard nu este obligatoriu declanșat doar de aceste valori: peak 300 -> floor 216, room 34, book WCL presupus 12 încape. Condiționat de existența istoricului/semnalului și de restul gate-urilor, este posibil HOLD din rejudecare retrospectivă, nu din lipsă de date istorice; nu pretindem că orice scădere de equity produce HOLD. Nu prescriem ignorarea noilor riscuri: fezabilitatea curentă a noilor intrări trebuie evaluată separat de identitatea/edge-ul inițial.
* Soluție: reconstructibilitate stateless pe evenimente/contracte cauzale și capitalul datat la decizie, explicit necunoscut unde nu e recuperabil. Separă reconstrucția dovezii intrării de autorizarea unei intrări noi și de gestionarea unei poziții existente. Validare: aceleași date istorice, variem numai capitalul curent; edge-ul de origine nu trebuie să dispară doar pentru că poarta monetară de azi s-a schimbat. Verifică și restart fără storage local. Stabilește separat reacția legitimă a managementului la capitalul redus.

### E459 — Ceasuri diferite ale managementului: lipsa barei unui simbol produce SKIP Replay, evaluare pe cache Cloud

* Replay L1186–1191 pentru APM cere bară actuală în barBySymbol. Cloud L1404–1407 apelează TryManagementBar L1475–1484, care acceptă _lastBarBySymbol dacă nu există bară actuală și verifică doar FX pozitiv; la L1432–1463 folosește cotația pentru gross/exit cost/risk și decizia de management a timestamp-ului actual. L1585–1602 actualizează cache numai pentru simbolurile prezente; implicit nu există verificare a vârstei în TryManagementBar. APM poate folosi candidați B actuali și A cu marcaj istoric pentru oportunitate/rotație. Nu confundăm folosirea unei mărci conservatoare pentru monitorizare cu autoritatea de decidere/execuție pe preț actual.
* Martor predicate: timestamp cu bară B, fără A, dar A are quote cache valid și poziție etichetată/edge reconstructibil. Replay nu intră în management A; Cloud poate intra, condiționat de celelalte filtre. Nu pretindem că managerul neapărat va CLOSE, REDUCE sau că market este închis. Dacă acțiunea este justificată de protecție, va trebui validată cu cotație executabilă; nu ordonăm blocarea universală a acțiunilor protectoare.
* Test multi-symbol cu sesiuni și latențe nealiniate: semnal acordat doar informațional, vârsta bid/ask/FX explicită, aceeași politică de management și execuție fără inventarea unui quote. Verificare inclusiv restart.

### E460 — Sinteză sistemică și criteriu de convergență (propunere, nu defect nou sau implementare)

Ipoteza OWNER este susținută în sens precis: componentele comune există, dar contractele interfețelor permit bugete, politici de oportunitate și stări temporale incompatibile. Acest lucru nu înseamnă că toate componentele sunt separate/greșite ori că o rescriere monolitică garantează performanță. Legături cu E437/442 (anulare pending pierdută), E438 (acțiune dublată), E440/444/445 (rezultatul close confundat cu release), E446 (equity mixtă), E448–450 (cost/ciclu), E451–452 (breaker), E454 (funcția obiectiv). E455–459 completează mecanismul înainte de acțiune.

Propunere de convergență independent verificabilă:
1. O autoritate economică de portofoliu la fiecare sub-fază: snapshot identificat prin timp/epoch, equity/NAV/peak/floor, Held+Pending+rezervări, marjă/factor/WCL, costuri contractuale cu proveniență și quote-uri valide. Distinge metrici analitice/proxy de autoritate executabilă.
2. Fezabilitate comună evaluată în starea curentă și stări contrafactuale (HOLD vs REDUCE/CLOSE + alternativă), înainte de alegerea unei acțiuni. Nicio folosire a resurselor până la dovada eliberării. Identitate și rezervare logică la nivel de portofoliu; nu suma tuturor deciziilor locale. O acțiune de protecție are întotdeauna prioritate; rotațiile economice nu relaxează protecția.
3. Revalidare după fiecare acțiune și outcome explicit (proposed/rejected/eligible/dry-run/confirmed la nivelul permis); în dry-run confirmarea executării reale rămâne imposibilă. Nu transforma CLOSE observat în fill și nu forța target.
4. Martor integrat minim: A și C concurează pentru B, book Held+Pending, marjă 130 EUR, E 300, peak 300; test separately buget (30 EUR candidate), WCL (79,5 vs 48 în fixture E456), target pending, close rejected, target dispărut, B quote stale, reducere și STOP în aceeași bară, retry/restart. Fixează aceeași proveniență și semantica subfazelor pe Core–Replay–Cloud dry-run. Rezultat: diferențele legitime sunt explicit motivate; nicio țintă duplicată, acțiune pierdută, rezervă lipsă sau fill fictiv; același book/capital/cost și același rezultat economic pentru aceeași stare simulată. Nu pretindem că o singură compoziție artificială satisfice toate traiectoriile native simultan: fixture minimale per invariant, apoi scenariu integrat valid.
5. După închiderea probelor native, repricing și comparație autentică pe aceleași date, fără recalibrare oportunistă; NET/BRUT pe întreg portofoliul, HARD21, DD continuu, recurență NAV/robustețe, oportunități câștigate/pierdute. Nu confundăm lipsa parității cu demonstrarea cauzei majoritare a stagnării. Grok verifică independent și poate respinge alternativele argumentat; criteriile permanente nu se schimbă.

Nu am implementat propunerea; auditul a modificat doar documentația independentă și a conservat probe.

Probe conservate în Library: MXM_Ed115_probe.zip (libfile_cf698c7cf1e881918de83f7d75b2b0e0); verificare SHA256SUMS locale și integritate ZIP reușite.

---

## Ediția 114 — E448–E454 | 28 decembrie 2026

Continuitate Ed113/E447; registru anterior 84b0c96335297788223bda65d8ad6d46a91f4b68. Audit independent al contabilizării și autorității economice Replay–Core–Cloud. Opt blob-uri reconfirmate/recuperate direct din main. Probe Python cu aritmetică Decimal și transcrierea formulei HAC; nu execuție C# nativă, backtest istoric sau broker. Nu modific cod/main, nu transmit ordine, nu activez Grok. E448–E452 sunt discrepanțe/defecte de contract al codului; E453 separă modelul conservator de contabilitatea semnată, E454 identifică limitarea funcției obiectiv, nu dovedește o eroare în gruparea intenționată pe cicluri.

### E448 — Comisionul minim nu se conservă la reducere și lichidarea rezidualului în Replay

* CleanSlateReplayRunner.cs L99–100,119–145 config implicit strict per side; L1803–1805 stochează comisioanele liniare și minimul; L1913–1923 aplică max(entryCost,minimum)+max(closeCost,minimum). L1097–1126 reduce cu fracția r, realizează fullCommission*r, scalează costurile liniare rămase dar nu minimul invariant. La terminal L1874–1880 recalculează ambele minime pe rezidual.
* Martor numeric cu costuri liniare zero, minim pe sens 1 EUR, o intrare și două ieșiri, prețuri și toate celelalte costuri identice. Reducere 25% -> comision total 2,50; reducere 50% -> 3; reducere 75% -> 3,50. Exemplu condițional cu tarif minim per execuție: o intrare + două ieșiri = 3 EUR în toate trei. Dacă minimul se aplică agregat pe întregul sens al poziției, reperul ar fi 2, nu 3; în ambele interpretări rezultatul Replay depinde artificial de fracția reducerii, deși toate sumele liniare sunt sub minim. 75% este test direct al formulei, nu afirmație despre managerul implicit care vizează 50%; exemplul cu 3 unități, pas/minim 1, reduce 1 (floor) și terminal 2 produce 2,666666667 EUR.
* Nu certificăm schema comisioanelor Pepperstone la reduceri, valoarea reală sau frecvența. Defectul constă în amestecarea repartizării comisionului de intrare și recalcularea minimului pe rezidual, fără un registru al taxei efectiv plătite. Remediere de proiectat: contabilitate cost entry o dată, alocare intrare strict conservativă la fragmente, comision de ieșire separat conform contractului, test 25/50/75% și pași neregulați, multiple reduce, verificare sumă costurilor și NET.

### E449 — Taxa de conversie P&L este aplicabilă la evaluare, dar nu ajunge în realizarea NET Replay

* ReplayRunner L57–58,1555,1737–1738 transportă PnlConversionFeeRate și QuoteAsset/IsEurQuoted către filtre, CleanSlateFillRevalidator.cs L163–170 adaugă expectedGrossEur*rate când non-EUR și gross pozitiv. Starea poziției L256–282/1787–1815 nu păstrează rata sau indicatorul, L1108–1115 și L1874–1880 calculează net numai din gross minus commission, swap și slippage, L1973–1976,2006–2009 mark-urile omit taxa distinctă. Conversia valutară prin liveFx nu este aceeași noțiune ca taxa proporțională suplimentară.
* Martor condițional: P&L gross efectiv pozitiv 10 EUR, alte costuri 9,98 EUR, rate 0,5% presupusă, aceeași bază de gross pozitiv ca în revalidator. NET fără taxă +0,02 EUR; cu taxa 0,05 EUR devine −0,03. Nu certificăm tariful, baza legală/broker, aplicarea la pierderi sau dacă un feed particular include taxa în alt cost; dacă e deja inclusă, deducerea din nou ar fi eronată.
* Diferența structurală e demonstrată când fee rate separată nenulă și celelalte inputuri nu conțin debitul. Testează cu termeni sintetic separați și rate zero/nenule, câștig/pierdere, EUR/non-EUR, partial/terminal, reconciliere cu debitul sursă, fără dublă deducere. Separă screeningul conservator de decontarea autentică.

### E450 — HARD21: reducere parțială și terminal la același timestamp pot fi considerate 0 cicluri de fitness, deși Replay numără 1

* ReplayRunner L612–622,637–659,1071–1074 procesează reduce la OPEN, apoi STOP în aceeași bară; transmite același timestampUtcMs ambelor. L1133–1147 emite fragmentul cu PositionId, motiv; L1896–1910 terminalul cu același PositionId și timestamp; L1285–1302 numără flag-urile IsHard21Eligible. CleanSlateActivePositionManager.cs L118,312–323 produce PARTIAL_ACTIVE_REDUCE. CleanSlateFitnessEvaluator.cs L134–143 exclude partial; L507–513 determină isCompletingLeg; L544–552 AND între toate leg-urile la MaxCloseTs; L574–586 cere terminalAllCompleting.
* Martor: B este același ID finanțat, reducere parțială la OPEN și închidere terminală STOP la aceeași etichetă temporală a barei, nu mai este deschis. Replay flag sum = 1 (0+1); fitness consolidat = 0 (false AND true). Dacă etichetele de timp diferă și terminalul este ulterior, fitness = 1. Invariant la permutarea celor două leg-uri simultane. Cu alte 20 de cicluri complete în săptămână, diferența poate fi între 21 și 20, dacă ambele metrici operează pe acest book. Nu demonstrăm că Replay output este transmis în toate rularile către fitness cu aceleași timestamp/flags și nici afectarea istorică.
* Contradicția privește contractele; nici adăugarea arbitrară de 1 ms, nici numărarea tuturor fragmentelor nu sunt remedieri valide. Reconciliere cu ordinea cauzală a subfazelor (release/reduce, stop, terminal), identitate, volum inițial/închis/rezidual, dovada terminalului; două leg-uri cu aceeași etichetă trebuie să rămână un singur ciclu complet când dovada există, zero cât timp rezidualul rămâne deschis.

### E451 — Circuit breaker-ul statistic consumă fragmente ca și cum ar fi cicluri

* NativeContinuousRiskAllocator.cs L92–131 definește fereastră 8 săptămâni, minimum 8 observații, Bartlett-HAC cu lag max 4, limită mean−1,645*sqrt(LRV/n); trip la <−0,02. ReplayRunner L317,816,1131–1132,1893–1894 adaugă atât leg-uri parțiale cât și terminale în aceeași listă fără PositionId/family sau consolidare; numitor equityBefore. HARD21 exclude partial în alt loc. Nu pretindem că statistică pe deal-uri nu ar putea fi proiectată legitim, dar contractul declarat este pe cicluri și nu există corecție explicită pentru fragmentare.
* Contraprobă HAC: șapte cicluri distincte cu return normalizate −0,03 fiecare (input sintetic, toate în fereastră) -> n=7, no trip; adaugă o reducere parțială −0,03 pentru o a opta poziție încă deschisă -> n=8, mean=−0,03, HAC=0, limită −0,03, trip. Cele șapte cicluri rămân singurele completate. Model statistic, nu simulare de admitere sau garanție de accesibilitate a tuturor return-urilor în istoric. Mai mult, colecția globală nu conține familie, deși numele breaker-ului este Family; nu postulăm automat că scopul corect este per familie.
* Teste nativ cu același traseu economic fragmentat și nefragmentat, audit al definiției unității statistice și numitorului, separă rezultate realizate pentru equity de observații pentru experiență/breaker. Nu elimina garda, clarifică și recalibrează doar în protocol independent aprobat.

### E452 — Diferență explicită de autoritate: cBot nu furnizează breaker-ul pe care Replay îl calculează

* ReplayRunner L816,833,869,1616–1619 calculează stare HAC din _cycleReturns și o transmite alocatorului. Cloud adapter L1574–1583 primește CleanSlateBreakerState? breaker=null și L1948–1955 transmite parametrul. MxmCloud.CleanSlate.cs L904–929 apelează EvaluateClosedBarTimestamp fără breaker; nu îl calculează în aceste surse inspectate. NativeContinuousRiskAllocator.cs L603,637–639,661–665 tratează null ca neactiv și, când tripped, respinge score<0,02 sau fixează volumul la minim. Nu confundăm absența acestui mecanism cu absența celorlalte filtre de protecție.
* Contraprobe ale aceleiași porți, condiționate de restul criteriilor valide: breaker Replay tripped, score 0,015 => REJECT_BREAKER_SCORE, Cloud fără stare trece acest predicat. La score 0,03 și frontieră/risc/marjă/grilă permit 3 unități, minim 1, Replay folosește 1, Cloud fără breaker poate folosi 3. Nu afirmăm intent sau fill end-to-end deoarece alte gates pot opri candidatul. Traseul cBot e integral dry-run; niciun ordin.
* Corecție de proiectat: o singură definiție a istoricului cauzal pentru breaker, reconstruibilă din custodia broker/istoric în Cloud stateless, exact aceleași predicate/dimensiuni în suprafețe. Nu impune copierea mecanică a statisticii defectuoase E451. Verifică E451 și E452 împreună; prioritate mare pentru paritatea economică și calificare.

### E453 — Cost conservator direcțional al finanțării nu este NET-ul decontat semnat

* ReplayRunner L63–67 include rate semnate LONG/SHORT dacă furnizate; L1264–1269 le transmite doar pricing-ului rotației; CleanSlateCausalActiveManagement.cs L230–245,273–280 selectează direcția dacă ambele există, dar taxează doar partea adversă pentru decizie. ReplayRunner L1806,1925–1935 stochează și realizează costul pozitiv worst-case inclusiv în NET la exit/mark. În contractul Replay rata SwapPerDayPerUnitEur nu poate fi negativă (L2135–2136). Chiar când sunt furnizate rate direcționale semnate, acestea nu se folosesc la decontarea din Replay.
* Control cu rate ipotetice furnizate: LONG +0,01 EUR/unitate/rollover, SHORT −0,03, worst-case +0,03 debit, 100 unități, un rollover. NET de finanțare modelat −3 EUR indiferent de sens, valori semnate conform intrării +1 LONG, −3 SHORT. Diferență +4 EUR LONG. Nu certifică rate istorice, vreo creditare reală sau oportunitate profitabilă; E51 era sensibilitatea istorică, aici mecanism specific Replay.
* Separă în mod verificabil debitul prudent folosit la admitere/risc de decontarea istorică semnată efectiv disponibilă pe direcție, dată și volum; dacă rate autentice indisponibile, etichetează scenariul conservator ca atare, fără inventarea creditelor. Nu relaxa WCL.

### E454 — Limitare economică a funcției obiectiv: recurența pe săptămână este recurența cohortei închise, nu a equity săptămânale

* CleanSlateFitnessEvaluator.cs L524–559,574–580 adună netul fiecărui ID și atribuie întregul la timestamp terminal; L699–728 numără săptămâni cu weekPnl>0 numai din completedTrips; L837–847 recurrenceFactor=0,30+0,70*positiveWeekRecurrence intră în score. Input L62–76 nu are seria boundary equity/NAV. E450 este distinct de acest mecanism. Alocarea rezultatelor pe cohorte terminale este o statistică validă pentru cicluri; nu echivalează cu performanța portofoliului pe săptămâni.
* Martor: W1 21 alte cicluri complete +1 EUR total, reducere −10 EUR dintr-o poziție păstrată peste weekend; W2 21 complete inclusiv terminalul acelei poziții +10 EUR și +1 EUR din celelalte. NET total 2 EUR. Cohorte: +1, +1 -> recurență 100% și factor 1,00. Realizare contabilă după timpul fiecărui fragment: −9, +11 -> recurență 50% și factor 0,65. Nu deducem equity săptămânală fără mark-urile complete; exemplul ar coincide cu ea doar dacă floating la frontiere este zero. Factorii nu sunt scoruri complete și nu certificăm trecerea celorlalte filtre.
* Păstrează HARD21 în statistică per ciclu, dar nu optimiza recurența portofoliului dereglând atribuirea temporală. Adaugă/validează separat recurență NAV/mark-to-market săptămânală, lunară și anuală pe aceleași limite prospective și capital unic; economic PnL include toate decontările legitime și variația floating, fără reset/multiplicare/fluxuri în HistoricalQualification. Nu schimbăm OWNER_SPEC sau ponderile fitness; cerem adjudecare independentă.

Concluzie/criteriu executiv: nu noi parametri de strategie pentru a compensa un net contabil inconsistent; E450–E452 pot schimba indicatorul HARD21 și/or protecția înainte de optimizare. E448–449 și E453 schimbă baza economică, E454 separă măsurarea obiectivului de proxy. Testele native minimizate trebuie să arate conservarea comisionului, taxei de conversie și realizării swap; egalitate a numărului de cicluri la sub-faze simultane și a deciziilor/volumului breaker în Core–Replay–Cloud dry-run; audit al recurenței NAV. După aceea comparația controlată înainte/după pe datele reale, fără a reoptimiza, pentru impactul economic real. Nu susținem că aceste defecte explică toate rezultatele negative sau că soluțiile garantează performanță. Grok verifică independent.

Probe conservate în Library: MXM_Ed114_probe.zip (libfile_d0ada9aec0948191ba9bf28bb724570d); verificare SHA256SUMS locale și integritate ZIP reușite.

---

## Ediția 113 — E442–E447 | 28 decembrie 2026

Continuitate Ed112/E441, registru anterior ffd24f60e2d05e1c728d91a1323d9fa32f536797. Auditor independent. Șase blob-uri reconfirmate pe main, surse locale comparate cu conținutul textual recuperat. Verificare a modelului Replay și diferențelor față de Cloud. Contraprobe Python Decimal izolează predicate/exactitate aritmetică; nu sunt execuții C# native, rezultate de backtest sau ordine broker. Fără modificări de cod, main, LIVE/DEMO/Cloud, fără intervenții directe asupra Grok.

### E442 — Extindere materială E437: în Replay se pierde aceeași acțiune pending; a doua gardă după cash-flow exclude pending-only

* ReplayRunner L381 folosește DualModeContinuousRiskAllocator; CashFlowAdjustedPeakEngine.cs L1352–1379,1384–1424 delegă la NativeContinuousRiskAllocator.FloorGuard păstrând ID-uri și tipuri; NativeContinuousRiskAllocator.cs L678–689,715,738–764 selectează Pending înainte de Held. ReplayRunner L2028–2104 include _openPositions, _heldEntryFills și pendingOrders în BuildOpenExposures, cu tipul Pending pentru acesta din urmă.
* L678–698 și L733–753 parcurg numai _openPositions la lichidare, prin closeSet; nu anulează pendingOrders primite ca IReadOnlyList la L534–538 și nici held-entry reservations dacă ID-ul lor este selectat în registrul mixt. Un FloorGuardTriggeredCount mai mare nu dovedește acțiune realizată. Nu afirmăm că book-ul cu held-only este accesibil în orice fază; condiția primei gărzi L678 oricum exclude held-only.
* E437 se reproduce și în Replay pe aceeași stare validă presupusă (equity/peak 300, WCL Held=70, Pending=20, floor 216, selectează PEND-7 fără acțiune). Defectul nu este deci doar ruta finală cBot. A doua guardă L733 cere _openPositions.Count>0 și sare complet peste un portofoliu pending-only după cash-flow.
* Contraprobă suplimentară LiveOperational, nu HistoricalQualification: situație plată în poziții, equity=peak=300, pending WCL=80, room inițial 84. Retragere 100 la timestamp-ul barei fără modificare economică NAV/unit: equity=peak efectiv=200, room=56; pending=80 ar trebui adresat. Prima gardă e conformă înainte, a doua nu este apelată pentru că nu sunt poziții Held. Nu există ordin transmis sau retragere reală.
* Pentru proiectare: rezultat tipat și reconciliat pentru fiecare ID, inclusiv anulări simulate, tratament explicit al rezervelor interne, reeval după flux inclusiv pending-only. Păstrează toate constrângerile, nu cere simpla relaxare a DD.

### E443 — Execuție fictivă pe cotație veche la FloorGuard, în Replay

* ReplayRunner L678–698,733–753: dacă simbolul nu are bară curentă, folosește _lastBarBySymbol[pos.Symbol] și închide la bid/ask anterior la timestamp-ul nou, fără verificare MarketIsOpened sau existența unei cotații executabile. L1857–1889 elimină poziția și contabilizează deal; L694–697 actualizează riscul după eliminare. În contrast horizon normal L701–710 cere bară curentă. Cloud preflight citește MarketHours.IsOpened la MxmCloud.CleanSlate.cs L1140 și respinge la CloudExecutionGateway.cs L195–199 dacă market closed.
* Contraprobă: poziția A selectată de FloorGuard, doar B are o bară curentă, ultima cotă Bid A=100, piața A închisă în scenariul presupus. Replay închide A la 100, Cloud respinge efectuarea close când market closed. Lipsa barei nu înseamnă în general piața închisă; defectul este folosirea necondiționată a cotației istorice pentru fill, nu marca prudentă contabilă a unei poziții rămase. Nu certificăm ocurența, slippage-ul sau prețul real ulterior.
* Remediere de proiectat: păstrează poziția/riscul până la disponibilitate demonstrată, înregistrează acțiune nereușită/pending, blochează risc nou dacă protecția rămâne neîndeplinită; nicio lichidare fictivă pe last-known mark. Test multi-simbol cu sesiuni nealiniate și lipsă de quote.

### E444 — Divergență deterministă în decizia simultană: HorizonExit înlocuiește CLOSE -> Replay RELEASE, Cloud ABORT

* ReplayRunner L600–617 execută înaintea stopurilor horizon exits pentru pending active, active fills, apoi eliberarea intrărilor. L1008–1026 închide la open dacă orizontul este datorat, apoi CancelPendingActive(id) L1089–1094 șterge și decizia și _pendingFullCloseIds fără înregistrare _unexecutedFullCloseDecisions. L975–1002, dacă nu există alt close nerezolvat/eșuat pentru D, eliberează held entry; L1816–1825 creează intrarea ținută prin această logică în calea native implicită (fără ranking/override).
* Cloud adapter L537–560: pentru horizonDue adevărat marchează explicit _cloudUnexecutedFullCloseDecisions și abandonează intrarea dependentă. Același scenariu cu poziție, Open valid, fereastră validă, orizont datorat în ambele și o intrare reținută => Replay RELEASE, Cloud ABORT. Nu presupunem aliniere automată a numărătorii BarsHeld, ci fixăm același adevăr al predicatului. Nu este dovadă că oricare dintre politici e corectă economic. Este contradicție a politicilor pentru aceeași stare.
* Test de falsificare nativ: poziție A cu CLOSE înregistrat la D, B admis și ținut, A ajunge la horizon în F, niciun alt close pending; se verifică outcome și digest în ambele. Decide o singură semantică justificată: dependența de lichidarea poziției sau de motivul concret al lichidării; nu confunda un motiv analitic cu o confirmare broker.

### E445 — Held entry eliberat în Replay fără cotație proprie/reevaluare la momentul eliberării

* ReplayRunner L1674–1763 preț/stop/fill-reval la creare; L1787–1815 stochează EntryPrice, EntryTime, marjă/FX/costuri; L1816–1825 mută obiectul din _openPositions în _heldEntryFills; calea nativă implicită. L975–1002 eliberează chiar dacă simbolul intrării nu are bară curentă: setează BarsHeld la 0, apoi Add(released) necondiționat dacă close-ul dependent nu a eșuat. Nu recalculează prețul, volum, stop, swap, cost, marjă sau valoarea economică în acest punct. În mod particular, nu cere un Open valid al simbolului B. Nu susținem că provider-ul inițial nu poate anticipa/simula corect prețul următor în anumite rulări; problema este lipsa controlului în momentul RELEASE.
* Contraprobă modelată: A închis la F, B admission anterior 100, fără bară B la F: Replay creează totuși poziția cu prețul 100, BarsHeld=0. Pentru caz separat cu bară B și gap 100->110, provider absent/stale, long unitate și FX=1: dacă mark/exit e 110, diferența gross calculată exclusiv din prețul de intrare este +10 în model vs fill la 110 (costurile și celelalte criterii menținute). Gaps pot favoriza sau dezavantaja; nu afirmăm supraestimare sistematică sau tranzacție reală.
* Remediere de proiectat: intrare condițională rămâne intenție și rezervă, nu poziție evaluată ca executată înainte de fill valid; la eliberare cere preț executabil, timestamps, recalculează edge și WCL, marjă și cost, expiră în afara ferestrei. Validează distinct gap și simbol fără bară.

### E446 — Contaminare temporală demonstrată: peak/DD Replay poate folosi profitul post-ieșire al unei poziții

* ReplayRunner L604–617,1030–1075 închide/ reduce la OPEN în buclă secvențială, cu barBySymbol conținând barele complete (L548–557). ClosePosition L1857–1889 elimină poziția închisă, realizează PnL-ul la open, dar ComputeTotalFloatingPnlEur L1995–2014 evaluează toate pozițiile rămase la bar.Bid/Ask (mark de close al barei, nu Open). ReducePositionPartial L1097–1129 folosește aceeași funcție. CashFlowAdjustedPeakEngine.cs L612–615,674–701 actualizează CurrentEquity, NAV, HWM din această combinație, apoi ReplayRunner L2115–2119 persistă max DD și L1294–1304 îl exportă.
* Contraprobă abstractă cu două poziții, ambele CLOSE integral la același OPEN, net realizat zero în fiecare (comisioanele/slippage incluse în net), capital și peak anterioare 300. După A, B încă în lista buclei are mark ipotetic ulterior la close-ul barei +150 EUR net flotant. Modelul înregistrează 450 ca equity/peak. Apoi B se închide la același OPEN la net zero -> equity 300, DD=(450−300)/450=33,333333%. Parcursul sincron al scenariului are ambele poziții închise la OPEN, deci nu există expunere la câștigul ulterior al lui B și peak rămâne 300, DD 0%, sub ipoteza explicită că nu exista anterior alt DD. Acest exemplu e un martor de predicate, nu un scenariu provenit dintr-o tranzacție istorică și nu o măsurare a frecvenței. Poate produce DD fals sau HWM fals, cu efect indirect asupra marjei de risc și clasificării economice. Diferență față de E435/istoricul batch: cauza aici este amestec de cotații OPEN și CLOSE în timpul aceleiași bucle, chiar când toate datele există.
* Soluție de verificat: sub-faze temporale explicite (OPEN fills, intrabar, CLOSE marks), snapshot simultan la sub-fază pentru toate pozițiile, batch pentru fill-uri simultane, lipsă de quote -> interval/autoritate necunoscută unde necesar fără a introduce certitudine falsă. Test pe două simboluri cu mark-uri adverse/favorabile și permutări ale ordinii în listă. Verifică și equityBefore folosit pentru _cycleReturns (L1885,1893–1894); amploarea efectului asupra breaker-ului nu a fost validată. Nu relaxa garanția DD.

### E447 — Costul de slippage depinde de traseul de ieșire în Replay

* ReplayRunner L691–710,746–748 apelează ClosePosition la bid/ask fără applyExitSlippageCost (implicit false L1864); HorizonExit cu pending active L1021–1026 și active management L1066–1074 setează true. Stopurile L637–658 deplasează deja prețul cu adverse slippage. L1874–1880 deduce explicit slippage numai dacă flag=true.
* Contraprobă cu prețuri nominale OPEN/CLOSE egale, aceleași poziție/FX/gross/fees, volum 100, slippage 0,02 în unități de preț, FX=1, gross=5 EUR, comision=1, swap=0: HorizonExit normal / FloorGuard net=4; HorizonExit cu active pending net=2. Diferență exact 2 EUR datorată flag-ului, nu unui preț diferit. Nu certificăm valoarea reală a slippage-ului sau că toate tipurile de ordin trebuie să aibă distribuție identică; defectul este contabilizarea asimetrică neexplicată de costul presupus când celelalte date sunt aceleași.
* Remediere de proiectat: o singură semantică explicită per tip de fill cu cost incorporat în preț sau separat, niciodată nici zero implicit nejustificat, nici dublă deducere. Replay/Cloud preflight/qualificare trebuie să expună diferențele legitime și distribuțiile calibrate. Verifică identic la open=close și la slippage pozitiv, apoi diferențele în funcție de tipul real de execuție.

Concluzie: E442 extinde E437, E443–E447 arată că lipsa de paritate nu este doar o problemă de telemetrie, ci de acțiuni, timp și contabilizare. E446 este prioritar pentru validitatea calificării economice; E443/E445 compromit estimarea fill-urilor. E444 trebuie adjudecat pe semantică și paritate, E447 pe contabilizare. Efectul asupra NET, DD și HARD21 din evaluările istorice și Wave2Eval rămâne necuantificat: nu sunt aceleași trasee prin definiție. Nu inferăm că repararea lor garantează profitabilitatea. Criteriul următor: contraprobele native minimizate pe Replay/Cloud dry-run, apoi comparație controlată înainte/după pe aceleași date, fără recalibrare oportunistă și fără execuții broker. Grok verifică independent.

Probe conservate în Library: MXM_Ed113_probe.zip (libfile_0ae238ce54a48191a3f7425e10b8b871); verificare SHA256SUMS locale și integritate ZIP reușite.

---

## Ediția 112 — E437–E441 | 28 decembrie 2026

Continuitate Ed111/E436, registru anterior d23c05439034110d965cf0f9ea17f1f23b30c08d. Cercetare independentă, fără restart, fără modificare a codului, fără activare Grok, fără execuții LIVE/DEMO/Cloud/ordine reale. Cele șase blob-uri relevante au fost reconfirmate direct pe main; conținutul textual local corespunde conținutului recuperat (normalizare final de linie; amprentă textuală auxiliară). Dovezi: surse, fragmente numerotate, model Python Decimal reproductibil. Nu este test C# nativ, nici backtest, nici dovadă de impact economic realizat.

### E437 — Defect demonstrat structural: FloorGuard planifică anulare pending, traseul cBot o pierde

* NativeContinuousRiskAllocator.cs:375–378,418,678–689,715,738–764: prag 72% peak, gardul selectează Pending înainte de Held pentru restabilirea invariantei E−WCL≥floor; peak necunoscut -> întregul portofoliu.
* MxmCloud.CleanSlate.cs:580–617: ordinul pending este capturat cu ID PEND-{id}; CleanSlateBrokerLedgerBridge.cs:1024–1040 păstrează ID-ul și Kind=Pending. CleanSlateCloudStatelessAdapter.cs:1180–1193,1712–1723 transmite ID-urile și blochează intrări noi.
* MxmCloud.CleanSlate.cs:969–978 caută fiecare ID exclusiv în ledger.OpenPositions; dacă nu găsește poziție, continue. CloudExecutionGateway.cs:61–66 definește doar SubmitEntry/SubmitClose, nicidecum SubmitCancel. Prin urmare o anulare pending prescrisă de gard nu produce nici măcar un rezultat dry-run pe acest traseu. Nu este suficientă blocarea intrărilor noi: ordinul preexistent rămâne neadresat.
* Contraprobă modelată: E=peak=300 EUR, floor=216 EUR, WCL Held=70 EUR, Pending=20 EUR (expuneri valide presupuse). E−WCL=210; gardul prescrie doar PEND-7, care dacă ar fi eliminat ar restaura 230. Traseul aplică zero intenții și rămân 210 ca marjă de siguranță modelată, nu equity realizată. Cu peak necunoscut prescrie ambele, cBot transmite numai intenția Held dacă aceasta există.
* Severitate: fundamentală pentru contractul protecției la custodia ordinelor preexistente. Nu afirmăm ordine pending efectiv observate sau DD realizat. Remediere de proiectat: acțiune tipată CANCEL_PENDING/CLOSE_POSITION, identitate canonică, rezultat explicit și reconciliere; test cu pending-only, mixed, peak necunoscut, eșec de anulare/spread/market closure, zero risc nou până la confirmare. Nu integra activare reală.

### E438 — Defect demonstrat structural: două intenții terminale pentru aceeași poziție; preflight close incomplet

* MxmCloud.CleanSlate.cs:951–986 calculează horizon exits independent de FloorGuard, apoi parcurge ambele colecții fără deduplicare; contextul se cachează per simbol la 957–966. La 997–998 există o protecție pentru active management față de cele două colecții, nu între ele.
* CleanSlateCloudStatelessAdapter.cs:1491–1537 produce HorizonExit cu volumul integral când poziția recunoscută a atins orizontul. CloudExecutionGateway.cs:174–212 SubmitClose validează doar ID cunoscut și market open, nu unicitatea/acumularea volumului; 1143–1149 în cBot furnizează toate ID-urile deschise, nu legături ID-simbol-volum.
* Contraprobă modelată: poziție 42, volum 100, selectată simultan de FloorGuard și HorizonExit, piață deschisă. Două rezultate preflight passed à 100, total solicitat 200 pentru volum 100. Ambele OrderTransmitted=false. Nu sunt două execuții broker, două tranzacții sau pierderi reale. Cazul direct izolat al gateway-ului: ID valid cu volum 0, −1, 101 pentru volum disponibil 100, ori simbol diferit, nu este respins de cele două predicate; intrările invalide nu sunt demonstrate ca generate de traseul normal.
* Remediere de proiectat: domeniu de acțiuni agregat o singură dată pe ID; prioritate deterministă protecție > ieșire contextuală > reducere, conservarea motivelor, volum cumulativ ≤ volum reconciliat, test idempotent on retry, validare ID-simbol-volum chiar la gateway, rezultate explicite. Nu propunem eliminarea protecției sau un time-exit universal.

### E439 — Discrepanță structurală, efect condițional: marja pending poate dispărea din revalidarea finală

* CleanSlateCloudStatelessAdapter.cs:1755–1769 contabilizează separat Held/Pending; 1957–1978 și 2006–2008 construiesc totalCommittedMargin și ajustează free margin față de ledger.MarginEur. MxmCloud.CleanSlate.cs:620–631 preia Margin și FreeMargin din obiectul Account. 1007–1022 reconstructează WCL Held+Pending, dar 1012–1013 inițializează revalidarea finală numai cu ledger.MarginEur și FreeMarginEur; 1046–1047 reestimează marja; 1072–1074 și 1096–1097 transmit și incrementează fără rezervă pending separată.
* CleanSlateFillRevalidator.cs:182–191 respinge dacă required>free sau used+required>50% equity. Contraprobă modelată dacă ledger.MarginEur=120 (doar Held), Pending=20, free=180, E=300. Admisibil inițial cu marjă nouă 10: 120+20+10=150. La ultima estimare 20: poarta finală vede 120+20=140, dar angajamentul complet ar fi 120+20+20=160>150. Dacă snapshot-ul broker INCLUDE pending în Margin=140, ultima poartă respinge corect acest caz.
* Nu certificăm semantica Pepperstone/cTrader Account.Margin/FreeMargin, nu afirmăm că schimbarea estimării a avut loc, că preflight complet a trecut (toate celelalte predicate presupuse valide), sau că ordinul a fost transmis. Testul identifică o posibilitate strict condițională; intrarea inițială obișnuită la 20 ar fi respinsă de adapter.
* Remediere de proiectat: aceeași reprezentare explicită a marjei angajate la toate porțile, fără dublă contabilizare pending sau pierdere rezervă; reconciliază semantica brokerului prin documentație și fixture de contract, reestimează final cu aceleași reguli. Validează caz cu marjă broker inclusă/exclusă și modificare estimare între porți, fără execuție reală.

### E440 — Defect semantic demonstrat: observarea Open a barei nu este confirmarea CLOSE

* CleanSlateCloudStatelessAdapter.cs:428–430,2120–2125 promite reținere până când rezultatul închiderii integrale e cunoscut; 479–560,2162–2189 rezolvă la decision open dacă poziția există, fereastra este validă, există Open pozitiv și nu e datorată ieșirea horizon. Elimină pending full close și emite held entries fără rezultat de închidere. MxmCloud.CleanSlate.cs:884–895 obține Open din bara în formare; 904–929 realizează eval înainte de dispatch, 988–1002 trimite abia ulterior management closes, fără propagarea rezultatului către eval; 1005+ trimite intrările. CloudExecutionGateway.cs:195–212 poate respinge close pentru market closed sau ID indisponibil; orice rezultat dry-run rămâne netransmis.
* Contraprobă a predicatelor: poziție A încă prezentă, Open pozitiv la bara următoare, horizon nedatorat => RELEASE; la dispatch preflight A vede market closed => reject. Deschiderea pozitivă nu dovedește executabilitatea actuală, cu atât mai puțin execuția. O intenție B eliberată poate fi evaluată mai departe independent dacă propriile condiții trec. Nu demonstrăm frecvența sau realizabilitatea istorică a combinației, fill B sau reducerea fictivă a rezervelor: adapterul păstrează Held margin înainte de admitere (1789–1790) și acumulează expunerile admise (2134–2155).
* Remediere de proiectat: distincție explicită INTENT/ELIGIBLE/PREFLIGHT_PASSED/REJECTED/CONFIRMED; dry-run nu echivalează cu fill confirmat. Starea/clasificarea de eliberare trebuie să derive din rezultatul acțiunii și reconcilierea registrului, nu doar din prețul de deschidere. În Replay se autorizează numai dovezi simulate etichetate; teste independent de orizont și de intrările simultane.

### E441 — Concluzie de integrare și criteriu falsificabil, nu o nouă strategie economică

E437–438 și E440 indică o discontinuitate între intenția sistemului și acțiunea verificată; E439 este o discrepanță structurală condițională în autoritatea marjei. Nu există dovadă că ele explică majoritatea NET negativ istoric, HARD21 sau plafonul de performanță. Nu se extinde universul sau optimizează parametri pentru a ascunde contradicțiile. Propunere pentru executant: verificare nativă de integrare pe traseul real dry-run, cu același snapshot, jurnal al acțiunilor tipate, volum/marjă/WCL conservate, rezultat unic per acțiune și reconciliere; caz adversarial multi-symbol, pending-only, overlap FloorGuard/Horizon, refuz CLOSE, estimare marjă schimbată. Acceptare: fiecare acțiune prescrisă primește un rezultat explicit; niciun volum dublat sau rezervă pierdută; nicio confirmare fictivă; OrderTransmitted=false pentru toate. Repetă calificarea economică autentică doar după remediere și verificare; păstrează obiectivele comune și nu adopta automat propunerile OWNER/auditorului. Grok verifică independent. Nu am implementat în produs aceste remedieri.

Probe conservate în Library: MXM_Ed112_probe.zip (libfile_3882f30ebeb081919130e887ebdfdc56); integritatea ZIP și verificarea SHA256SUMS locale reușite.

---

## Ediția 111 — E432–E436 | 28 decembrie 2026

Continuă ed.110 și clarificarea permanentă OWNER, blob 7155011e0f7ad10c195b7129b0ed3b40a1a48d41. OWNER reconfirmă explicit că TRUTH MODE, lipsa complezenței și independența intelectuală se aplică inclusiv Grok. Aceasta nu cere adoptarea opiniilor auditorului de către Grok și nu îl reactivează. Main inspectat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22; cele șase bloburi de mai jos reverificate identice pe main. Probe MXM_Ed111_probe.zip, port Decimal cu aserțiuni, extrase numerotate, rezultat out. UNDEMONSTRATED, fără intervenții executive.

### E432 — Retrodatarea de la E430 afectează efectiv formula NAV a reconstrucției

MxmCloud.CleanSlate.cs e57a28db382fd44fa1a912d0a0cfeb1c24c98b70 L794,433–459,620–631. CleanSlateCloudStatelessAdapter.cs 09383fd28ac39e0fb5e4bf75e01b9a03f790deee L345–358,1165–1166 păstrează o ancoră maximală per epoch, dar L1131 elimină epoch-ul din payloadul de rederivare. CashFlowAdjustedPeakEngine.cs 5c29bc5191e0452392dc4fd3bbe25b9f43920368 L1031–1045,1103–1137 sortează după timestamp și procesează ancora strict înaintea primului eveniment cu timp mai mare, împărțind equity observată la Units valabile atunci. Rezultă exact propagarea presupusă în E430 dacă o ancoră post-flux, care este maximul epoch-ului său și deci păstrată, este datată cu deschiderea barei anterioară fluxului.

Control izolat Decimal, LiveOperational, fără P&L, capital 300 EUR, depunere cunoscută +150 în interiorul barei, equity observată 450 după depunere. Cu timestampul capturării corect, U=450, Peak NAV/unit=1, DD=0%, peak EUR=450, floor 324. Cu timestamp retrodatat, ancora se aplică la U=300, Peak NAV/unit=1,5; după flux U=450, DD=33,3333%, peak EUR=675, floor 486. Nu există pierdere economică. Invers, retragere 100 la E=300, apoi maxim temporar 250 și revenire la 200 fără alt maxim: ancora corectă după retragere (U=200) reține NAV 1,25 și DD 20%; ancora retrodatată (U=300) nu majorează peak și rederivarea izolată raportează DD 0. Acest al doilea caz presupune că alte surse nu conservă maximul; nu demonstrează relaxarea deciziei Cloud efective. Aceste calcule privesc rederivarea cu ancore injectate, nu efectul automat al oricărei depuneri/retrageri în live.

### E433 — Un refuz R2 poate fi cauzat de un peak artificial

Aceeași probă de depunere, apoi un flux distinct +50 cu pre-equity necunoscută, expunere neexclusă; injectăm [L,H]=[449,451] EUR și fereastră demonstrată [499,501] EUR. Nu pretindem că builder-ul a derivat aceste intervale din date Pepperstone. Engine L445–462 folosește U*=450×499/449, P_win=max(peak,451/450,501/U*), DD_win=1−(499/U*)/P_win. Cu cronologia corectă DD_win=0,443459%, cu cea retrodatată 33,481481%. L415–430 respinge R2 la ≥30%; L365–380 marchează autoritatea necunoscută, DD raportat=1 și floor fail-closed. Adaptor L1125–1155 apelează rederivarea numai dacă există flux cu pre-equity necunoscută și expunere neexclusă; adoptă un rezultat cu autoritate necunoscută dacă este valid și reconciliat cu soldul. Prin urmare există o cale condițională până la suspendarea noilor riscuri. Nu presupunem că rederivarea este întotdeauna adoptată sau că restart shadow ulterior nu poate menține refuzul din alte motive. Frecvența reală și efectul istoric rămân necunoscute. Protecțiile nu trebuie relaxate.

### E434 — Fereastră istorică invalidă doar din amestecarea ceasurilor

MxmCloud.CleanSlate.cs L794 capturează registrul curent cu closedBarOpenMs, L563 citește adevăratul EntryTime; adaptor L65–70 (config cBot),1645 calculează peakAsOf=barOpen+period−1 ms, L2249–2252 transmite acel as-of shadow, L800 alege maximul dintre as-of și timestampul registrului deja retrodatat. Bridge eb443673394785f16d78c8c026967b2754c1523d L1253–1270 include pozițiile deschise, ClosingTime=null. HistoricalFloatingPeakReconstructor.cs 057f3143f8caa5095ed4ff0ea733db86218eabee L371–375 folosește AsOf drept sfârșit și refuză când acesta precedă intrarea; L543–556 produce HasCoverageGap=true, CanOpenNewRisk=false. Adaptor L813–825 și L2261–2288 propagă hold-ul. Control H1: barOpen=3.600.000, barClose=7.200.000, captură efectivă=7.205.000 ms. As-of shadow=7.199.999. Intrări la barClose +0/+1/+1000/+5000 ms sunt deja în registru la captură dar toate au endTs<entry; intrările −1000/−1 ms nu au această deficiență. Schimbarea EXCLUSIV a as-of la captura reală elimină acest motiv, nu dovedește acoperirea M1 sau admiterea. Situație condițională pe prezența unei poziții în acel interval, de exemplu fill pending la open, fără a presupune ordine ale MXM în modul dry-run. Test falsificabil pe calea publică cBot și pe restart cu exact aceleași date, nu doar pe adapter cu fixture sincronizat.

### E435 — Defect independent de timestampul capturării: decontarea simultană redevine secvențială

CashFlowAdjustedPeakEngine L1030–1081 grupează dealurile după timestamp și faza cash-flow; L709–724,819–860 actualizează equity/peak o singură dată la sfârșitul batch-ului. HistoricalFloatingPeakReconstructor L202–232,250–267 sortează după timp, fază, DealId dar apelează ApplyRealizedDeal individual; acest apel L669–703 ridică peak la fiecare sold intermediar fără floating dacă nu este peak-neutral. CashFlowExposureWitness.cs d83c1733b01977f2c358daede53d85da8a90a5be L49–61 exclude dealurile închise în aceeași fază din expunerea rămasă. Prin urmare două poziții ambele închise în aceeași fază pot genera un peak intermediar în reconstrucția istorică chiar atunci când motorul monetar comun îl evită. Reconstructor L274–276 pornește peakNav de la acel peak, adaptor L809–811 îl injectează monotonic în motor. Se presupun poziții fără altă expunere și solduri intermediare broker corecte conform ordinii ID, fără alt maxim superior. Contraexemplu: E=300, dealuri simultane +30 și −30, apoi distinct −75. Sold/equity final 225 în toate cazurile. Atomic: peak 300, DD 25%, floor 216. Secvențial profit primul: peak 330, DD 31,81818%, floor 237,6. Secvențial pierdere prima: peak 300, DD 25%, floor 216. Cele două ordine sunt două fixture cu solduri intermediare proprii; nu reordonăm datele brokerului fără reconciliere. Adevărul pieței la închidere nu se deduce din soldul intermediar; cazul advers presupune equity efectivă niciodată peste 300, fezabilă pentru expuneri compensate. Test pe formule, nu pe .NET complet, fără confirmarea acoperirii istorice a unui astfel de caz. Nicio propunere de eliminare a protecției sau ignorare a dealurilor.

### E436 — Condiție verificabilă de închidere, nu listă de optimizare

Cele trei mecanisme funcționale pornesc din aceeași familie a integrității temporale/monetare, dar nu se rezolvă toate prin simpla schimbare a timestampului. Un protocol posibil: separați explicit ceasurile signal/bar/observation și epoch-ul de unitizare; verificați conservarea NAV la flux cunoscut, peak la flux necunoscut cu interval demonstrat, comparativ timestamp corect vs vechi și absența fluxurilor; injectați poziții la limita bar-close, la callback întârziat și la restart; verificați batch-uri cu ambele semne în aceeași fază și ordini ID diferite, cu/ fără expunere rămasă. Comparați stările monetare, motivele de refuz, equity, floor, admiterile și managementul, mai întâi cu fixture identice, apoi pe replay autorizat. Nicio dovadă că toate pierderile istorice sunt explicate de aceste mecanisme; niciun prag nou. Grok decide independent metoda și poate infirma orice observație; criteriul este comportamentul integrat demonstrat. Auditul rămâne read-only față de produs, fără LIVE/DEMO/Cloud sau activare.

---

## Clarificare permanentă OWNER — 28 decembrie 2026 | continuitate după E431

OWNER precizează explicit: propriile sugestii, opinii și supoziții sunt ipoteze de investigat, nu directive tehnice obligatorii. Auditorul și echipa executivă nu trebuie să renunțe la concluzii demonstrate ori să urmeze o soluție doar pentru că OWNER o sugerează sau contrazice o concluzie. Constrângerile, obiectivele și autorizările explicit impuse rămân obligatorii. Se impun independența intelectuală, gândirea critică, verificarea permanentă a ipotezelor tuturor participanților (inclusiv propriile ipoteze), corectarea erorilor după dovezi, nu după autoritate, și inițiativa pentru convergența produsului. Nici inteligența artificială, nici OWNER nu sunt infailibili. TRUTH MODE continuu.

Obiectiv OWNER: ecosistem complet funcțional, robust și cu performanță economică foarte bună, urmat de dezvoltare continuă, nu abandon după obținerea performanței. Nu echivalează cu un prag numeric nou sau cu o promisiune de profit. Directivele E412 privind independența lui Grok rămân active. Nu reprezintă reactivare Grok, o schimbare a codului/main, autorizare operațională sau prescripție asupra soluției executive.

Checkpoint comun al auditorului: ediția 110, E427–E431, blob anterior 5efdb9ff67cad76277c98e8aa34d14e55d978b32; UNDEMONSTRATED. Ultimele probe disting defectele confirmate static de impactul monetar istoric nedemonstrat. Autoritatea de integrare și remediere executivă rămâne separată de auditor. În caz de conversații multiple, reconcilierea se face cu registrul și reviziile efective GitHub, fără restart sau substituirea probelor cu presupuneri.

---

## Ediția 110 — E427–E431 | 28 decembrie 2026

Continuă ed.109, blob 0b33060df04ccc2db5ced84ad8efee665df2e6a3. Revizie inspectată c2fdf9ff99a96d11a3547022d03de2dcfe82bc22; cele cinci bloburi de cod au fost reverificate identice pe main în această intervenție. Proba MXM_Ed110_probe.zip: extrase numerotate cu bloburi, port Python Decimal, rezultat out. UNDEMONSTRATED, numai audit independent. OWNER atrage atenția asupra stagnării și solicită investigarea transversală a defectelor, nu limitarea la optimizarea semnalelor. Independența echipei executive E412 rămâne activă.

### E427 — Contaminare inter-instrument la revalidarea Cloud

MxmCloud.CleanSlate.cs blob e57a28db382fd44fa1a912d0a0cfeb1c24c98b70 L484–510,539–545,580–587,620–633: currentBars este construit la capturarea registrului din simbolurile pozițiilor deschise și ordinelor pending; nu din întregul univers de propuneri. L850–869 construiește separat universeQuotes. L917–927, providerul pentru fill pe simbol s obține bid/ask de la s, DAR pentru un s absent din currentBars folosește symQuote (simbolul gazdă) și schimbă doar Bid, Ask, ObservedMarketPrice. Simbolul, factorul, familia, conversia în EUR, comisioanele, swap-ul, marja unitară, gap și slippage rămân cele ale gazdei. În carte goală, această ramură este cea utilizată pentru orice candidat non-gazdă care ajunge la provider.

CleanSlateCloudStatelessAdapter.cs blob 09383fd28ac39e0fb5e4bf75e01b9a03f790deee L1795–1811 construiește candidatul din bara proprie. L1994–2067 consumă conversia, gap, costurile etc. ale fillQuote fără identitate obligatorie fillQuote.Symbol == sym; marja post-sizing poate fi estimată corect separat. L2134–2155 folosește inclusiv effectiveBar.Factor la rezervarea următoare, deși Symbol este sym. L1031–1077 din cBot repetă fallback-ul gazdei la a doua revalidare dry-run, cu prețuri live ale țintei. Defect de proveniență contractuală demonstrat static, nu dovadă de ordine reale sau sumă pierdută istoric. Se poate produce atât estimare exagerată, cât și prea permisivă; verificările ulterioare pot bloca unele cazuri.

### E428 — Contraexemplu numeric fără schimbarea semnalului

CleanSlateFillRevalidator.cs blob 33ec94ba72741ab437dfa8c82c76228ba9425a83 L90–115,122–153,155–179,182–242; NativeContinuousRiskAllocator.cs 21e2b2229f494887fc72063a81befd31bfac2426 L259–270,339–378. Reproducere Decimal locală a predicatelor revalidatorului, nu execuție C# ori simulare broker completă. Țintă sintetică B, LONG, bid 100, ask 100,01, stop 98, 6 unități, gap efectiv 3%, min slip 0,00002 din preț, gross 0,30 EUR, E=peak=300, marjă 20, carte liberă, fără alte costuri, cotare spread decizie identică, fără drift. Plafon factor în revalidator 36 EUR, folosind exact FloorFraction=0,70 acolo (discrepanța cu bufferul este deja documentată în E258-A). Schimbăm exclusiv conversia EUR per unitate per preț:

| Termeni furnizați | Conversie | WCL EUR | NET estimat EUR | Revalidator |
|---|---:|---:|---:|---|
| B, proprii | 1 |18,0138012|0,240|PASS|
| Gazda A | 3 |54,0414036|0,120|REJECT_FACTOR_CAP|
| Gazda C | 0,1 |1,80138012|0,294|PASS|

Prin substituția singurului câmp, același ordin are risc raportat de 3 ori mai mare sau de 10 ori mai mic. Cazurile sintetice nu reprezintă cotații Pepperstone, nici dovada că întregul traseu nativ ar admite respectivul volum. Ele falsifică invarianta revalidatorului: termenii unui instrument neimplicat nu trebuie să determine verificarea monetară a țintei. Estimarea prea mică propagată în cartea succesivă este un risc distinct de refuzul fals.

### E429 — Eligibilitatea gazdei poate bloca TOATE intențiile

MxmCloud.CleanSlate.cs L872 evaluează eligibilitatea pentru symQuote; L1005 condiționează bucla tuturor intențiilor pe eligibility.IsEligible, inclusiv cele pentru alte simboluri deja admise de adaptor. CleanSlateCloudStatelessAdapter.cs L1547–1566 și DynamicRuntimeCapitalPolicy.cs blob ae56514eda65e302effc7a9582d31ca222d0c988 L74–119: testul folosește marja și costul volumului minim al simbolului primit. Control sintetic: E=300, marjă minimă gazda A 160, altă gazdă C 10, țintă B 20, restul condițiilor comune adevărate, aceeași intenție B furnizată. A depășește 150 EUR, bucla nu este parcursă; C trece și permite evaluarea B. Este o dependență de gazdă diferită de cea calendaristică documentată anterior. Nu rezultă automat că B ar obține receipt sau fill.

### E430 — Ceasul economic etichetat cu timpul barei

MxmCloud.CleanSlate.cs L109,166,321,366 capturează registrul cu Stamp(Server.TimeInUtc), dar OnBar L794 transmite closedBarOpenMs, în timp ce capturează valorile curente Account și toate History/Transactions L433–459,620–631. Pentru H1, chiar și callback fără decalaj, snapshotul de la închiderea barei poartă ora deschiderii ei. L500–509 aceeași etichetă apare pe currentBars. Adaptor L345–358 creează ObservedEquityAnchor folosind ledger.CapturedAtUtcMs, L1166 îl înregistrează la sync; deci nu e doar un nume cosmetic. Dacă un cash-flow apare în interiorul barei sau callbackul vine după un weekend, trebuie verificat că etichetarea nu retrodatează o ancoră post-eveniment în epoch anterior. Diferența de ceas demonstrată static; efectul asupra vârfului ajustat și frecvența NU sunt încă demonstrate. Nu confundați timestampul convențional al semnalului cu timpul capturării efective.

### E431 — Verificare sistemică propusă, fără prescripție executivă

Test metamorfic offline pe aceleași ceasuri, univers, stări și candidați: (1) gazdă A vs C, fără a schimba barele țintei B, contractele sau cartea; (2) B absent vs prezent în mapa de cotații injectate, fără schimbare economică a cărții; (3) două propuneri pe factori diferiți, verificați identitatea fiecărui termen la build/admit/revalidate/receipt și rezerve; (4) captură intrabar la flux extern + callback întârziat cu separarea ceasului observării de ceasul barei/semnalului; (5) reconciliați după restart. Invariante: nicio substituție de contract străin, blocajul unui instrument nu blochează global dacă autoritatea comună rămâne validă, sursa monetară și timestampul trebuie să corespundă evenimentului. Comparați Core–Replay–Cloud, nu numai apelul direct la adaptor cu fixture deja corect. Verificați că remedierea nu relaxează gărzi sau crește expunerea neintenționat. Grok decide independent designul și metoda, iar impactul NET/HARD21/DD trebuie măsurat separat după verificarea corectitudinii. Dry-run numai, fără LIVE/DEMO/Cloud, fără cod ori main modificate.

---

## Ediția 109 — E422–E426 | 28 decembrie 2026

Continuă ed. 108 blob b0c23f2708c3c5f0c22fdf07ba26389680d5c15c. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. MXM_Ed109_probe.zip include extrase numerotate cu bloburi, audit.py și out. UNDEMONSTRATED. Clarificare OWNER privind prioritatea corectitudinii întregului cBot și a validității măsurării înaintea concluziilor despre profit. Independența Grok din E412 rămâne integrală.

### E422 — Originea prognozei

Wave2 Program L2631–2644 și ExpAbFlags L185–211 pot înlocui semnalele executive cu Pista B pentru intrare și management. În NativeExecutiveAuthority L186–227 motoarele identificate sunt CompactAlpha, MacroMicro și IntradayStructure. Replay L791,821–834 și Cloud L1705,1795–1811 consumă semnalele autorității native în ramurile analizate. Nu am identificat în acestea substituția experimentală B1/B2. Este compatibil cu un experiment izolat deliberat. Rezultatele sale nu certifică performanța produsului. Analiza privește traseele menționate, fără generalizare la orice configurație.

### E423 — Ordinea ajunge să conteze la consumul resurselor

NativeExecutiveAuthority L316–355 sortează ordinal pe simbol, apoi orizont și direcție. Replay L96,107,339–340,817–834 permite UsePortfolioCandidateRanking doar în LegacyMhTsr, incompatibil explicit cu NativeExecutiveAuthority. În ramura nativă parcurge semnalele în ordinea livrată. Cloud L1795–1845 păstrează ordinea în work, L1948 evaluează față de cartea curentă și L2134–2155 adaugă imediat marja și expunerea intenției admise. Wave2 L3084–3101 ordonează după NET preliminar / risc marginal, cu corelații. Chiar cu aceleași semnale inițiale, consumul succesiv poate produce portofolii diferite. O ordine deterministă nu implică neutralitate față de numele instrumentului.

### E424 — Contraexemplu cu risc egal, distinct de E388

Control local Python Decimal pentru ordonare și limitele de volum L640–661 din NativeContinuousRiskAllocator. Propuneri simultane deja eligibile, fără alte blocaje, min=max=pas=1, sigma 2 EUR, WCL aditiv 5 EUR fiecare, același risc marginal pozitiv, factor fără consum anterior, marjă 20 EUR fiecare. Equity și peak 300, rezervă peste podea 84, WCL existent 30, marjă folosită 120 din 150. NET estimat AAA 0,50 EUR, ZZZ 1 EUR. Primul încape, al doilea nu. Ordinal selectează 0,50, clasamentul economic 1. Inversarea listei de intrare nu schimbă nimic. Inversarea exclusiv a etichetelor economice schimbă rezultatul ordinal. Cu marjă folosită 100 ambele ordini admit 1,50 EUR cumulat. Instrumente sintetice, metadate fixe, fără rulare C# sau broker. Nu este dovada unei pierderi istorice și nu validează prognozele ori optimalitatea clasamentului Wave2.

### E425 — Identitatea semnalului

Wave2 L2699,3245 păstrează familia semnalului. CleanSlateSignalCandidateBuilder L115–120,186–218 preia predicția din semnal dar familia din market.Family. Replay L1830–1841 și Cloud prin CleanSlateBrokerLedgerBridge L1300–1308 o furnizează din bară. MxmCloud.CleanSlate L684 folosește CLEAN_SLATE. Această etichetă poate avea alt rol decât familia predictivă. Nu este suficientă singură pentru a reconcilia motoarele și nu dovedește o eroare în P&L.

### E426 — Criteriu de infirmare propus de auditor

Două întrebări distincte. Generează strategiile intenționat identice aceleași semnale din aceleași bare? Cu aceiași candidați injectați înainte de ordonare, aceleași poziții, costuri, cursuri, equity și limite, coincid apoi rangul, volumul, rezervarea, motivul refuzului, intenția și contabilitatea? Pentru izolarea ordinii, comparație la marjă suficientă și insuficientă, cu permutarea listei și separat cu redenumire sintetică fără modificarea contractului. Dacă nu există competiție relevantă sau selecția rămâne identică, mecanismul nu explică diferența respectivă. Un experiment diferit prin proiectare trebuie identificat ca atare. Nicio cerință de promovare Pista B, schimbare a pragurilor sau activare operațională. Grok decide independent metoda și soluția.

---

## Ediția 108 — E417–E421 | 28 decembrie 2026

Continuă ed. 107 blob 80678309f3b9a679288bda043120f81fb971c2fd. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. V3 Dev 51841546755 rev 908b30c3d53fd85ed3a440a924971a13d028cf9c. Trei rezumate SHA256 verificate, extrase de cod și test în MXM_Ed108_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED. Observații independente, fără directive executive.

### E417 — Același H are semnificații temporale diferite

research/wave2eval/Program.cs V3 c5d0a144b856285a78d0296d2ddcda9488e4dadb L1637–1643,2391–2405,2580,2810–2813. byClose reunește orele de închidere ale tuturor instrumentelor. h1StepIndex avansează la fiecare oră distinctă prezentă. ShadowCounterfactualReplay.cs c2363f9a8d6668a52afba48bc94e091ff04966d6 L277–315 folosește prima cotație disponibilă a simbolului la sau după pasul global de maturizare, cu validările aferente. În schimb L2660–2665 incrementează BarsHeld doar pe barele proprii închise după intrare. La H bare marchează ExitDueMs, ordinul simulat depinde ulterior de M5 L1896 și de celelalte ieșiri. Aceeași distincție pe main Program 922c2c36dd39bf7bd9c6dd472144dac6974a66ac L2404,2672–2673,2821 și același blob Shadow. Nu se extinde automat la Cloud.

### E418 — Test de sensibilitate la univers

Un LONG fix la mid 100 în ora 0. Instrumentul are bare la orele 1, 2 și 17–50. Preț 99 la ora 17 și 101 la 26. Intrare ipotetică înainte de prima închidere, fără ieșiri anticipate. Adăugăm un simbol cu bare orare continue, fără a schimba propunerea sau prețurile instrumentului inițial. Test izolat Python al regulilor de timp, BRUT mid fără costuri.

| H | Ora Shadow inițială | Ora Shadow după extindere | Bare proprii la noua evaluare | Ora scadenței poziției |
|---|---:|---:|---:|---:|
|8|22|17|3|22|
|12|26|17|3|26|
|24|38|24|10|38|

H12 trece de la +100 la −100 bps. H8 și H12 primesc același preț final, cu posibile diferențe de cost. Controalele fără pauză păstrează scadențele. Efectul adăugării apare numai dacă se schimbă pașii relevanți din reuniunea calendarelor. Într-un univers deja continuu, diferența dintre timpul global și barele proprii poate exista și fără o nouă schimbare de univers. Nu atribuim acestui mecanism diferența V2–V3B, același set de 17 simboluri.

### E419 — Costul de finanțare și interpretarea învățării

Program V3 L2569–2576 transmite swap explicit zero și profilul disponibil. Shadow L316–340 poate estima finanțarea pe durata nominală H de la creare chiar dacă prețul de evaluare vine ulterior. Exemplul H12 distinge ora nominală 12, preț la 17 și scadență pe bare proprii la 26. Un rollover intermediar ar putea schimba costul. Nu avem valoarea istorică. Evaluarea la prima cotație după H ore poate fi legitimă ca obiectiv separat. Compararea ei directă cu H bare proprii poate confunda efectul calendarului cu predicția sau managementul.

### E420 — Ce confirmă datele și ce rămâne necunoscut

V3B și V3AB au fiecare 96.309 bare H1 și 8.583 seturi de decizii. b2ConfirmationAtEntry ETHUSD cu US500, număr de poziții, medie și maxim de vechime în ore. H8 5/3/15, H12 10/7,1/38, H24 10/12/49. Din sumă, maxim și vârste nenegative rezultă 1, 1–3 și 1–3 poziții respectiv cu vârstă strict peste H. Total între 3 și 7 din 25 pe braț, fără însumarea brațelor. Maximul este sub toleranța internă de 72 ore. Este o dovadă de asincronie la confirmare. Nu identifică observații de corelație nealiniate E415 sau scadențe Shadow afectate. Cele trei mecanisme sunt distincte. Datele agregate nu furnizează intervalele individuale necesare atribuirii.

### E421 — Alternative falsificabile pentru evaluare independentă

Pe semnale identice se pot compara ora nominală UTC, pasul global, numărul de bare proprii, prima cotație disponibilă, timpul efectiv până la fill și finanțarea la fiecare termen. Control cu univers fix, apoi schimbarea exclusiv a calendarului auxiliar. Dacă pe episoadele investigate momentele coincid, explicația temporală se respinge pentru acele episoade. Pentru corelații sunt necesare ambele capete ale fiecărui randament și efectul asupra rangului. Nicio cerință de restrângere a universului sau de modificare a regulilor. Grok decide independent interpretarea și verificările.

---

## Ediția 107 — E412–E416 | 28 decembrie 2026

Continuă ed. 106 blob 82bed76a504601a61c0cfee32f281853e547b718. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. V3 Dev 51841546755 rev 908b30c3d53fd85ed3a440a924971a13d028cf9c și V4 din E259 și următoarele. Probe MXM_Ed107_probe.zip, șase rezumate SHA256 verificate, extrase cu bloburi, python audit.py, rezultat out. UNDEMONSTRATED.

### E412 — Clarificare OWNER privind independența

Consemnările anterioare de tip „prioritate”, „test pentru Grok” sau „la reluare” reprezintă sugestii ale auditorului în măsura în care sunt propuneri proprii. Nu sunt directive ale OWNER. Grok decide independent ipotezele, ordinea, metoda și soluțiile, cu mandatul și protecțiile existente. Sunt legitime infirmarea observațiilor, rezultatele nule și alte explicații. Nicio reactivare prin acest registru.

### E413 — Ce măsoară Shadow

Wave2 Program.cs V3 L2597–2600,2810–2813,1793–1796. Pentru o propunere urmărită se înregistrează direcția, prețul mediu, costuri estimate și pasul viitor de evaluare. Nu rezervă capital. Include și oportunități care nu devin poziții. 6991 episoade înregistrate, 6978 maturizate în fiecare braț V3B și V3AB. Adaptorul combină rezultate shadow și închideri simulate pe aceeași cheie. La H12 observația shadow adaugă 1/12 la pondere, închiderea adaugă 1. Decăderea diferă și ea. Aceste cantități nu sunt numere de probe independente. Formula 1/H nu măsoară autocovarianțele realizate. Nu confundați media shadow brută de raportare a episoadelor NET cu memoria internă ponderată.

Corecție metodologică la ediția 106. Comparația între toate episoadele și ciclurile simulate nu demonstrează selecție adversă. Diferă populația, prețul, durata, ieșirea și ponderarea. Un diagnostic posibil ar compara pe ID comun întâi aceleași reguli de preț și termen pentru acceptate și respinse, apoi execuția și managementul efectiv pentru acceptate. Semnalele suprapuse pe același eveniment nu sunt replicări independente.

### E414 — Ce a schimbat efectiv învățarea pe clase

V3B → V3AB, inițial doar monitorizare la nivel de clasă, apoi filtru activ. H12 are 23 refuzuri ipotetice din 2007 evaluări de clasă versus 23 aplicate din 2006. În ambele brațe cinci demotări și cinci readmiteri prin expirarea pauzei. H12 NET −33,1029 → −33,3908 EUR, portofoliu −30,3049 → −29,5692. Un refuz la acest pas nu echivalează cu o tranzacție evitată. Nicio dovadă că filtrul a salvat H12.

Adaptor V3 L218–237 șterge memoria locală la readmiterea prin pauză. Main oferă și persistența opțională. În experimentul V4, NET control 43,7714 → V4P 41,3282 EUR și V4G 54,1454 → V4PG 45,2955. Efectul persistenței pe aceste două contraste este negativ. Alte configurații decât V3 multiorizont. Nu se poate atribui pierderea H12 resetării sau generaliza concluzia.

### E415 — Contraexemplu verificabil pentru corelații, extensie E95

CrossMarketIntelligenceEngine af1f7eabd15c78e5e082243e2f1f1261ac707439 identic V3 și main, L175–232,303–320. Două serii sintetice au același preț subiacent. A observat orar, B doar din două în două ore. În fiecare bloc, față de început, A ajunge la ±1% apoi ambele închid la ±0,6%, semnul alternând între blocuri. După 20 observații comune, formula necentrată pe ultima variație proprie compară ora a doua cu întregul bloc și dă −0,99995. Pe capete comune dă +0,99999997. Nu este necesară vreo diferență economică între active pentru această inversare.

Program V3 L3092 transmite corelația clasamentului. În formula PortfolioCandidateRanker main, poziție B LONG risc 10 EUR, propunere A LONG risc 2 EUR, NET estimat 0,10 EUR. Corelația negativă este limitată la zero. Riscul marginal trece de la 0,198 la 2 EUR după aliniere, scorul de la 0,505 la 0,050. Un concurent cu raport constant 0,20 inversează ordinea. Port Python de formule, fără rulare C# integrală. Nu demonstrează încălcarea limitelor finale sau pierdere istorică.

### E416 — Limite și explicații concurente

Nu avem frecvența intervalelor nealiniate pe perechi active, rangurile efectiv inversate sau execuțiile schimbate. Dacă intervalele tuturor perechilor relevante coincid, acest mecanism nu explică rezultatul respectiv. Comparația pe capete comune sau excluderea exclusiv a actualizărilor nealiniate sunt alternative de diagnostic, fiecare cu altă acoperire. Datele deja studiate rămân Dev. Nicio selecție de piețe, prag sau intervenție executivă dedusă din aceste exemple.

---

## Ediția 106 — E407–E411 | 28 decembrie 2026

Continuă ed. 105 blob 9c7363dccffa9a323a0351dc4b7abbc53883ddf8. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. V3 Dev 51841546755 rev 908b30c3d53fd85ed3a440a924971a13d028cf9c. Două rezumate SHA256 verificate față de manifest. Probe MXM_Ed106_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED.

### E407 — Selecția pe clase nu explică singură diferența H12

expAb.shadowByClass, observații acceptate de adaptor înainte de limitare. Medii NET în bps pe episod, fără ponderare după capital. Real în raport înseamnă cicluri închise în simulare. Reponderat = mediile shadow pe clase în proporțiile ciclurilor simulate. Diferența internă este media simulată minus această referință.

| B2 | Episoade shadow | Cicluri simulate | Shadow | Reponderat | Simulat | Diferență internă |
|---|---:|---:|---:|---:|---:|---:|
| V3B H8 |2150|36|−4,09|−7,52|−27,08|−19,57|
| V3B H12 |2150|53|−7,08|−14,38|−46,19|−31,80|
| V3B H24 |2146|71|−10,99|−19,52|−26,73|−7,21|
| V3AB H12 |2150|54|−7,08|−14,37|−45,29|−30,92|

V3B H12, diferență totală −39,10 bps. Structura pe clase contribuie aritmetic −7,30 și restul −31,80. Cu ordinea inversă −7,49 și −31,62. Diferențele minore provin din rotunjire. Nu transformați bps direct în EUR. H24 are media shadow cea mai slabă dintre cele trei, dar diferența internă cea mai mică.

### E408 — Verificare fără dependență de o singură clasă

În V3B H12, shadow → simulat pe clase în bps, crypto −31,00 → −61,01, energie −15,30 → −48,42, acțiuni −1,64 → −79,21, FX +1,52 → −35,50, indici Asia −13,46 → −22,93, indici EU/US −6,44 → −14,53. Cicluri pozitive 12/53, FX doar trei cicluri. Chiar și cea mai mică medie shadow este cu 15,19 bps peste media simulată. Nicio ponderare convexă a acestor șase medii fixe nu reproduce −46,19. Omițând succesiv fiecare clasă și renormalizând, diferența internă rămâne între −35,41 și −25,96 bps. V3AB între −34,64 și −25,11 bps, 13/54 pozitive. Verificare descriptivă pe date comune, fără independență statistică sau test OOS. Compoziția pe simboluri și regimuri în interiorul claselor poate diferi.

### E409 — Ce putea schimba prețul mediu în regula de ieșire

rule4MidCounterfactual și rule4TimeStopState. V3B H12, 30 evaluări APPLIED după 6,37 bare în medie, progres maxim favorabil mediu 10,88% din distanța inițială a stopului. 28 aveau și mid nefavorabil. Doar două aveau mid favorabil, câte una SpotBrent și SpotCrude. În V3AB 3/31, inclusiv JPN225-F. Nu rezultă că 28 ar fi pierdut la termen. Schimbarea semnului la decizie nu măsoară toate costurile spreadului.

### E410 — Reconciliere cu E405

V3B, 30 aplicări versus 28 poziții raportate la PISTAA_NO_PROGRESS_TIME_STOP. AAPL.US 3 versus 2 și JPN225-F 6 versus 5. V3AB 31 versus 29, diferențe pe aceleași simboluri. Nu presupuneți două ordine pierdute. În V3B, −9,8164 EUR din −12,9833 EUR pe acest motiv provin de pe simboluri fără nicio inversare de semn mid/executabil raportată la aplicare H12. Nu reprezintă o economie posibilă. Numărătorile pe motive includ reduceri parțiale, nu însumați ca poziții independente.

### E411 — Prioritate pentru Grok la reluarea autorizată

Identificați mai întâi diferențele AAPL și JPN225-F prin ID poziție, ora deciziei, pending, prima cotație executabilă, evenimente concurente, motiv final. Pentru întregul H12, reconciliați semnalele executate cu propriul shadow la același ceas, inclusiv acoperirea și lipsurile. Separați pe aceleași ID-uri media shadow selectată față de toate oportunitățile, efectul trecerii de la prețul de referință la execuție cu cost real la termen și diferența dintre ieșirea la termen și cea gestionată. Evaluați traiectoriile după stop exclusiv contrafactual, fără dezactivarea protecțiilor. Refaceți apoi rezultatul pe portofoliu unic cu capital rezervat, NET, DD și HARD21. Fără potrivire, cele −31,80 bps nu se atribuie exclusiv selecției, stopului sau managerului. Niciun prag nou, nicio eliminare de piață.

---

## Ediția 105 — E402–E406 | 28 decembrie 2026

Continuă ed. 104 blob 1849e4d58f737e53731440ff69824f9e1ccc9ab5. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. V3 Dev 51841546755 rev 908b30c3d53fd85ed3a440a924971a13d028cf9c. Patru native_summary verificate SHA256 față de manifest. Probe MXM_Ed105_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED.

### E402 — Unde se schimbă portofoliul

V2 control → V3B, expAb.b2ConfirmationAtEntry pentru număr și symbolMonthExitReasonFamilyHorizon pentru NET, toate tranșele incluse. NET reconciliază la 1e−6 EUR.

| Grup | H24 înainte → după | Poziții B2 H8/H12 atribuite | Δ NET H24 EUR | NET B2 H8/H12 EUR |
|---|---:|---:|---:|---:|
| EURJPY, EURUSD, GBPUSD, USDJPY |27 → 11|5|−42,1300|−10,3927|
| Restul |87 → 60|83|+7,7149|−27,7415|
| Total |114 → 71|88|−34,4151|−38,1341|

B1 și UNKNOWN împreună −1,5270 suplimentar, total +43,7714 → −30,3049. ETH H8 UNKNOWN −0,8092 rămâne neatribuit unei familii. Contrastul V3A → V3AB reproduce identic agregatele FX pe date comune. Nu se însumează brațele.

### E403 — Limita explicației prin substituție

La potrivire pe simbol, cel puțin 44 intrări H24 din control lipsesc și cel puțin una este nouă (SpotCrude 13 → 14). Diferența netă 43 nu identifică tranzacții. În FX, chiar dacă fiecare dintre cele cinci poziții scurte ca orizont ar înlocui câte o H24, rămân minimum 11 dispariții fără pereche locală unu-la-unu. GBPUSD și EURJPY pierd împreună 8,6783 EUR H24 fără intrări proprii B2 H8/H12. Efectele inter-simbol, semnalele respinse și consecințele ulterioare ale unei singure poziții rămân posibile. Fără cronologia rezervărilor nu estimăm costul cauzal al capitalului.

### E404 — Concentrare USDJPY

Δ H24 −26,1440 EUR. În control, două poziții raportate la HORIZON în decembrie 2024 au împreună +29,19449 EUR. În V3B toate ieșirile USDJPY H24 sunt în noiembrie 2024. Eliminarea contabilă doar a celor două rezultate din control ar schimba semnul diferenței USDJPY H24 la +3,05 EUR. Sensibilitate descriptivă post hoc, fără modificarea istoricului, recomputarea equity sau presupunerea că aceste câștiguri erau previzibile. Luna este a ieșirii UTC.

### E405 — H12 are o problemă distinctă de costul de oportunitate

B2 H12 în V3B are BRUT mid −30,1962, costuri ex-swap 3,5271, swap +0,6204, NET −33,1029 EUR. BRUT și NET negative agregat pe fiecare din cele nouă instrumente. NET negativ în toate cele nouă luni cu ieșiri, dintre care noiembrie 2024 −16,1915. V3AB −33,3908 NET, aceleași nouă simboluri negative, nouă din zece luni cu ieșiri negative. H8 B2 −5,0313 și −4,0077. Nu sunt observații independente. V3B H12 pe motive de ieșire în EUR NET, STOP −27,4336, STOP_GAP −0,5593, NO_PROGRESS −12,9833, HORIZON +7,1045, reducere parțială +0,7688. Nu adunați tranșele ca poziții. Selecția după motivul ieșirii nu dovedește că stopurile ar trebui eliminate.

### E406 — Test de separare la reluarea autorizată

Pe Dev, folosiți întâi arhivele protejate existente. Urmăriți prima divergență anterioară intrărilor USDJPY din control și toate celelalte evenimente, inclusiv pierzătoarele. Pentru fiecare eveniment comun calculați H12 vs H24 la același preț executabil, volum fezabil comun, costuri specifice și management comparabil. Separați prognoza la termen de rezultatul gestionat. Pentru capital, comparați pe portofoliu unic V2, semnale suplimentare doar observate, apoi suplimentare executabile. La prima divergență testați pe copie de diagnostic dacă scoaterea exclusiv a rezervării H8/H12 schimbă fezabilitatea H24, păstrând equity, prețuri și filtre fixe. Nicio tranzacție fără acoperire. Raportați separat traiectoria integrală, costurile, NET, DD și HARD21. Fără optimizare pe USDJPY, praguri noi, eliminare de piețe sau revendicare OOS.

---

## Ediția 104 — E397–E401 | 28 decembrie 2026

Continuă ed. 103 blob 18f472edea21c749863783f853bcd637bc16fbce. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. V3 Dev 51841546755 rev 908b30c3d53fd85ed3a440a924971a13d028cf9c. SHA256 arhivă integrală conform E259, patru rezumate verificate față de manifest. Probe MXM_Ed104_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED.

### E397 — Închiderea întrebării privind frecvența coliziunilor de la intrare din ed. 71

Program.cs istoric c5d0a144b856285a78d0296d2ddcda9488e4dadb L2637,2675–2701,3449–3450. Motor istoric 5716faae152910be3a4c1a9cbfcf5a079b747f45. În fiecare braț subHourCadenceSteps=0. TotalRawSignals numără propunerile active. Sumele pe familii și orizonturi după filtrul de validitate coincid cu totalul. AdmittedNetPositiveSignals numără aici cheile unice înainte de evaluarea costurilor. Denumirea câmpului poate induce în eroare.

| Braț | Propuneri | Chei păstrate | Diferență | H24 propuse | H24 executate |
|---|---:|---:|---:|---:|---:|
| V2 control |2808|2808|0|2278|114|
| V3A |2808|2808|0|2278|114|
| V3B |6992|6991|1|2153|71|
| V3AB |6992|6991|1|2153|71|

B1 emite doar ETHUSD H8. B2 emite cel mult o propunere pe simbol și orizont la un pas, H8/H12/H24 cu factorul B. Rezultă exact o coliziune ETHUSD H8 în aceeași direcție în fiecare braț cu B, posibil același eveniment. Nu știm ora, familia câștigătoare sau efectul. Conflictele de direcții opuse din management E393 au chei diferite, rămân necuantificate.

### E398 — Frontiera matematică a selecției

La acord H8, g = |zL| − d × zF. B1 câștigă strict după scor dacă g > 1/√2. Prognoza brută B1 depășește B2 dacă g > (σS/σF)/√2. σS măsoară 24 de randamente înainte de breakout, σF măsoară 120 înainte de deplasarea pe patru bare. Când g este strict între frontiere, familia reținută are prognoza brută mai mică. La același cost preliminar pe unitate, noțional și orizont, ordinea NET estimată este și ea inversată față de scor. Nu este dovada superiorității economice a prognozei mai mari. Volatilitatea și riscul pot justifica alegerea.

### E399 — Două probe sintetice

Port Python al formulelor, bare H1 continue cu deschidere la închiderea precedentă, fără fitile, US500 sintetic identic cu ETH, compresie și breakout verificate. zL=1,2. La zF=0,55 B2 câștigă cu 2,889 bps față de 23,739 B1. Un cost comun ipotetic de 10 bps ar lăsa numai alternativa eliminată cu NET preliminar pozitiv. La zF=0,30 B1 câștigă cu 7,038 față de 7,223 B2. Nicio simulare de broker sau execuție C#. Niciun cost presupus nu devine prag.

### E400 — Unde merită concentrată investigația

O coliziune H8 nu elimină direct chei H24. Efectele ulterioare prin starea portofoliului nu sunt excluse. Cu factorul B, H24 scade cu 125 propuneri și 43 intrări în ambele comparații factoriale. Conversia scade de la 5,0044% la 3,2977%. La rata inițială, reducerea volumului explică aritmetic 6,26 intrări, schimbarea ratei 36,74. În ordine inversă 4,12 și 38,88. Componenta ratei domină în ambele descompuneri. Populațiile diferă, ratele includ compoziția, deciziile și execuția. Nu sunt 37 de tranzacții recuperabile. Cele două contraste refolosesc datele.

### E401 — Predare pentru reluarea autorizată

Prioritate față de rescrierea scorului. Aliniați V2 cu V3B și V3A cu V3AB pe ora UTC, simbol, familie, orizont și direcție. Separați propunerile H24 comune, dispărute și noi. Reconciliați prima divergență pe rol monetar, scor, cost, rang, direcție, capital rezervat, filtre, decizie și fill. La intrările H24 deplasate măsurați și NET al înlocuitorului, capitalul ocupat și traiectoria ulterioară. Folosiți mai întâi fișierele protejate existente dacă au câmpurile necesare. Dev reutilizat pentru diagnostic, fără pretenție OOS, prag nou, reducerea universului sau schimbare executivă.

---

## Ediția 103 — E392–E396 | 28 decembrie 2026

Continuă ed. 102 blob 1850fbcb782484fe39e36e032bce972db5caad82. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Probe MXM_Ed103_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED. Fără intervenții executive.

### E392 — Diversitatea efectivă în ED60 V2 control

| Grup | Emis | Trece partiția de tranzacționare | Ieșiri finale |
|---|---:|---:|---:|
| ETH B1 H8 |577|571|27|
| ETH B2 H24 |148|148|12|
| BTC B2 |186|0|0|
| FX4 B2 |952|944|27|
| XAU B2 |207|137|0|

B1 se aplică numai ETH. B2 ETH admise la pasul de partiție = CROSS_US500 437 minus 56 AAPL, 51 AMD, 182 JPN225 și zero GER40/HK50. Verificare alternativă prin total admis minus toate sursele B2 pentru a reconstrui B1. Cele șase pierderi ETH la acest pas sunt integral B1. În toate cinci brațele, toate cele 148 B2 ETH trec partiția, cu 8–15 ieșiri finale. Scenariile refolosesc datele. BTC rămâne lider informațional pentru B1. Rezultatele nu reprezintă întreaga piață crypto. FX și aur au aici doar B2. Pentru aur, 137 trec prima selecție fără o singură ieșire finală. Numărătorile nu identifică singure motivul.

### E393 — Prioritate implicită la conflict, extensie E327–328

CausalPistaBSignalEngine L251–288 și 336–365, Program Wave2 ED60 L2642–2643 și 2917–2929, PistaBSignals întoarce (tradable, set.Signals). Managementul alege pe simbol scorul maxim pozitiv eligibil fără a cere familia poziției. La conflict ETH pe același ceas H1, breakout-ul B2 trece de toate maximele sau minimele celor 24 de bare anterioare, inclusiv închiderea de acum patru bare. Pentru OHLC valide și prețuri distincte numeric, zF are deci semnul B2, opus direcției d a B1. Atunci gap = |zL| − d × zF ≥ 1 și scor B1 ≥ 1/(4√2) ≈ 0,17678 > 0,125 scor B2. Între aceste două semnale B1 câștigă întotdeauna conflictul, inclusiv când poziția inițială este B2. La acord, B2 câștigă strict dacă gap < 1/√2. Frontiera e o consecință a formulelor interne, fără atribuire OWNER. Această demonstrație privește selecția managementului, fără extrapolare la intrare sau paritate Cloud.

### E394 — Contraexemple reproductibile și limită empirică

Opt cazuri sintetice în Python, cu H1 consecutive, prețuri generate, compresie verificată și US500 sintetic în acord cu ETH. La zL=1,2 și zF=−0,4 B1 câștigă cu încredere 22,05%, sub 55%. La 6,6 și −0,4 ajunge la 55,31%. La acord cu zL=1,2 și zF=0,55 câștigă B2, cu zF=0,4 câștigă B1. Reprodus și simetric. Selecția direcției nu dovedește o inversare executată. Test de formule, fără rulare C# sau P&L. În controlul cu un singur orizont per motor există între 577 și 725 ceasuri ETH cu emisie, cel mult 148 suprapuneri și posibil zero conflicte. Nici cele 39 de poziții, nici respingerile la intrare nu măsoară expunerea la conflict.

### E395 — Verificare transversală a independenței confirmărilor

Pentru SpotBrent și SpotCrude, fiecare breakout B2 include propria închidere t−24 în canal. Cu date valide, flux propriu proaspăt și variație reprezentabilă, semnul randamentului propriu la 24 bare este deja impus de breakout. Dintre cele două verificări de semn doar cea a celuilalt instrument poate aduce informație direcțională nouă. 205 + 213 = 418 emisii per braț. NatGas are două surse externe. Nu rezultă independența statistică a surselor sau necesitatea eliminării verificărilor de integritate.

### E396 — Test pentru Grok la reluarea autorizată

Pe aceleași ceasuri Dev, păstrați toate semnalele înainte de selecție, familia poziției, orizontul rezidual, direcțiile, scorurile, eligibilitatea, pozițiile deschise și acțiunea înainte și după alegerea semnalului. Raportați separat acord, opoziție, semnal unic și absență. Dacă nu există conflicte cu poziții active sau acțiuni schimbate, deprioritizați explicația. Altfel comparați pereche regula curentă cu păstrarea semnalului familiei poziției doar la conflict, protecții intacte, mai întâi pe stări identice, apoi pe portofoliu complet cu costuri, NET, DD și HARD21. Fără calibrare retrospectivă, prag nou sau reducerea universului. Pentru diversificare măsurați ceasurile suplimentare cu oportunitate executabilă pe universul larg crypto, FX neexotic și aur, separat de multiplicarea orizonturilor. Reutilizarea Dev pentru diagnostic nu acordă independență OOS.

---

## Ediția 102 — E387–E391 | 28 decembrie 2026

Continuă ed. 101 blob 0ebae428426adf30e920d95015665cc4f7ef75b9. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Probe MXM_Ed102_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED. Fără intervenții executive.

### E387 — Ordinea alocării

Wave2 H1 Program istoric dc2200739bb7a03e6d24787a5d519f277cfaedbf L3048–3117,3256,3322. Carte comună înghețată la clasament, urmată de alocări succesive cu rezervări pending. Liniile 3096–3098,3100,3256,3322 corespund pe main blob 922c2c36dd39bf7bd9c6dd472144dac6974a66ac la +1. PortfolioCandidateRanker 05099f48d6ab9ff0ccf6c7b22d5353fb0ef837b3 și NativeContinuousRiskAllocator 21e2b2229f494887fc72063a81befd31bfac2426 identice pe reviziile verificate. Alocatorul scade riscul și marja deja rezervate. Nu reexaminează aici volumul primului candidat pentru a face loc următorului.

### E388 — Contraexemplu distinct de E121

Două propuneri LONG simultane pe simboluri diferite, același factor. Control sintetic Decimal pentru ordonare și dimensionare, fără pretenția unui traseu complet de broker. Peak și equity 300, carte liberă, marjă 4% din noțional, minim=pas, fără breaker, restul filtrelor presupuse trecute. Noțional minim mid 500/800 EUR, ask cu 0,5 bp peste mid, stop 54 bps, rezervă 1 bp, gap efectiv 2%, sigma 40 bps, fără comisioane. NET anticipat pe minim 10/9 bps, identic între etape. WCL clasament 10,05/16,08 EUR, aditiv 12,7505/20,4008 EUR. A este primul chiar dacă folosim WCL aditiv la sortare. Buget pe factor 33,60 EUR.

| Volume în multipli minimi A,B | WCL EUR | Marjă EUR | NET estimat EUR |
|---|---:|---:|---:|
|0,0|0|0|0|
|1,0|12,7505|20|0,50|
|2,0|25,5010|40|1,00|
|0,1|20,4008|32|0,72|
|1,1|33,1513|52|1,22|

A primul consumă două minime și lasă 8,099 EUR insuficienți pentru B. Un minim din fiecare produce +0,22 EUR anticipat, dar angajează suplimentar 7,6503 EUR WCL și 12 EUR marjă. Nu este dominanță ajustată la risc, profit realizat sau randament pe capital de 22%. Ordinea actuală poate fi rațională dacă rezerva neutilizată are valoare economică.

### E389 — De ce inversarea fixă nu rezolvă problema

Cu peak 300, combinația devine posibilă în model când 0,40(E−216)≥33,1513, adică E≥298,87825. La 298 EUR două minime A dau 1,00 EUR estimat, B primul lasă doar 0,72 EUR. La 299 EUR combinația devine fezabilă. Este o frontieră derivată pentru aceste date, nu o cerință OWNER. Chiar cu acord asupra riscului și profitului, grila și capacitatea disponibilă pot face ca alegerea optimă pentru suma NET estimată să se schimbe fără modificarea rangurilor.

### E390 — Limita explicației prin refuzurile directe

Test retrospectiv optimist pe numărul de cicluri, separat de rentabilitate. Mențin toate ieșirile eligibile în săptămânile existente. Fiecărui REJECT_FACTOR_CAP, REJECT_GRANULARITY_WCL, REJECT_MARGIN_CAP și REJECT_OPPOSITE_SYMBOL_DIRECTION îi permit fictiv un ciclu eligibil suplimentar indiferent de restul filtrelor, fără deplasări. Acesta poate fi creditat în săptămâna refuzului sau oricare ulterioară, niciodată anterior. Motivele includ și situații independente de prioritate. Nu există identificare de simultaneitate la H1 pe baza acestor agregate. Pentru fiecare săptămână cu deficit d păstrez costul minim în cicluri pentru a completa k săptămâni, acceptând o tranziție numai în limita refuzurilor acumulate. Verificat și prin enumerarea combinațiilor de săptămâni. Toate brațele au inițial 0/47 săptămâni HARD21.

| Braț | Cicluri în cele 47 săptămâni | Refuzuri incluse | Maxim săptămâni completate în test | Deficit numeric rămas cel puțin |
|---|---:|---:|---:|---:|
| B C1off |91|15|1|881|
| B C1on |140|29|3|818|
| V2 C1off |86|15|1|886|
| V2 control |137|29|3|821|
| V4G |115|25|1|847|

V2 control include 11 factor, 8 WCL, 2 marjă și 8 direcție. Fără cronologie s-ar putea completa patru săptămâni, cu cronologie cel mult trei. Calculul folosește HARD21 ca reper istoric al proiectului. Nu este o limită generală pentru replay dinamic, semnale noi, închideri mutate, schimbarea dimensiunii, a memoriei sau a universului. Nu presupune că OWNER a impus numeric aceste reguli.

### E391 — Experiment propus

În Dev marcați exact momentele cu cel puțin doi candidați și o rezervare care schimbă fezabilitatea sau volumul altuia. Porniți din aceeași stare și comparați controlul, ordinea inversă ca diagnostic, reducerea cu un pas a primului și combinațiile legale inclusiv WAIT. Recotați costurile la volumul fiecărei alternative, păstrați limitele comune și raportați frontiera NET anticipat, WCL, marjă și timp de ocupare. Faceți ulterior replay cu istorii separate și măsurați NET realizat, DD, cicluri și valoarea oportunităților deplasate. Nu sacrificați protecțiile și nu forțați activitatea. Cercetați în paralel sursa avantajului și frecvența oportunităților. Refuzurile directe studiate nu explică singure deficitul. Fără atingere OOS.

---

## Ediția 101 — E382–E386 | 28 decembrie 2026

Continuă ed. 100 blob 162d743c464c27d4871878448e3b209fb63386c0. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. MXM_Ed101_probe.zip, python audit.py, rezultat out. UNDEMONSTRATED.

### E382 — Ordinea filtrelor în Wave2 H1

Program.cs istoric dc2200739bb7a03e6d24787a5d519f277cfaedbf L2835–2870,3083–3111. Concurenții pentru rotație și clasamentul folosesc prognoza brută minus costuri preliminare. PortfolioCandidateRanker L186–240 cere NET preliminar pozitiv și ordonează după raportul la riscul marginal. Ulterior, Program L3184–3266 folosește încrederea T, calibrarea și costul inclusiv rezerva pentru stop. Pozitiv la clasament nu implică pozitiv la alocator. Clasamentul nu consumă direct T și prognoza calibrată ale pasului curent. Istoricul poate influența indirect cartea de poziții, prețurile de referință, costurile și riscul disponibil. Refuzul prin semn precede dimensionarea. Nu deduceți că fiecare candidat respins a deplasat altul. Numai 8 refuzuri directe de direcție opusă în V2, inclusiv conflictele cu poziții deschise, fără atribuire individuală la blocarea din clasament.

### E383 — Separarea refuzurilor la costul observat

În cele 2314 evaluări V2 ajunse la alocator, 1510 refuzuri REJECT_NO_NET_EDGE (65,25%). ExpEd60Forensic L109–139,299–309. R brut, M amestec după calibrare înainte de T, K cost estimat la cotația evaluată. Partiție după etichetă și contorul trustBelowOne.

| Configurație | Total refuzuri de semn | M≤K<R, T=1 | M≤K<R, T<1 | MT≤K<M | Memorie cost stop |
|---|---:|---:|---:|---:|---:|
| B C1off |794|295|381|102|16|
| B C1on |1458|885|408|143|22|
| V2 C1off |877|211|415|238|13|
| V2 control |1510|892|410|194|14|
| V4G |891|579|144|155|13|

În V2, la cotație și stare fixe, 892 de comparații devin pozitive prin înlocuirea exclusivă a lui M cu R și 194 prin neutralizarea exclusivă a lui T. Pentru cele 410 cazuri cu ambele ajustări, RT nu este cunoscut individual. Cele 14 rămase urmează definiția secvențială ED60. Nu rezultă admitere după dimensionare, marjă, recotarea comisioanelor sau selecția finală și nici profit. Cele cinci brațe împart istoricul.

### E384 — FX și crypto diferă

În V2 control toate cele 505 refuzuri de semn FX au T=1 și M≤K<R. În crypto doar 95 din 509 aparțin acestui grup și 325 din 509 au M≤K<R cu T<1. Totalul de 892 include și energie 182, indici Asia 84, acțiuni 24 și alți indici 2. Pentru datele FX nu are suport ipoteza că refuzurile specifice de semn ar fi fost rezolvate schimbând doar încrederea. Nu confundați cele 892 cu întregul grup de 1302 din ED60 p2. Rezultatele shadow negative ale grupului larg rămân relevante, dar nu identifică media subgrupului separat aici. Păstrați referința.

### E385 — Traseul către management și un contraexemplu

Program L3324–3326,3395 memorează separat avantajul NET estimat la volumul decis și prognoza brută. La gestionare, L2911–2929 pornește de la NET inițial scalat cu orizontul rămas. Semnalul aliniat poate înlocui reziduul cu EdgeLcbBps (Pista B L251–257, jumătate din prognoza brută), înainte de eventuala ajustare de orizont. Ramura de captură folosește NET inițial scalat după reduceri, chiar când reziduul a fost înlocuit. Manager L282–325,486–502. Pista A poate prelua decizia anterior. Zero rotații decise sau executate în cele cinci brațe.

Calcul sintetic Decimal limitat la dimensionare și captură. N minim 250 EUR, ask 250,0125, sigma 50 bps, stop 67,5 bps, rezervă 1 bp, gap 2%, WCL 6,71275 EUR, equity și peak 300, carte liberă, marjă suficientă, grilă de un minim, breaker inactiv, M=10 bps, K=2 bps. Mișcare NET nerealizată +4 bps, fără declanșator de volatilitate sau prioritate superioară. Nu este un replay al unui instrument real.

| T | NET anticipat bps | Multipli minimi | NET inițial EUR | Profit curent EUR | Prag captură EUR | Reducere în multipli |
|---|---:|---:|---:|---:|---:|---:|
|1|8|5|1,00|0,50|0,65|0|
|0,70|5|3|0,375|0,30|0,25|1|
|0,61|4,10|2|0,205|0,20|0,25|0|

Efectul este nemonoton. La volum mic domină minimul de 0,25 EUR, la volum mare domină 65% din avantajul inițial. Testul nu demonstrează frecvența sau impactul monetar al fenomenului în ED60.

### E386 — Test de propagare propus

La reluare păstrați controlul, atașați același ID de oportunitate și ID-ul poziției de la clasament la ieșire. Pentru fiecare verigă raportați primul punct de divergență și efectul la aceeași stare, apoi separat evoluția portofoliului cu stări independente. În FX verificați prioritar ținta calibratorului și regimul de învățare. În crypto calculați și RT−K pe ID. Urmăriți prețul de recotare, volumul, pragul de captură, semnalul care a înlocuit reziduul și sursa deciziei de reducere. Verificați pe date Dev rezultatele realizate ale subgrupurilor, fără relaxări automate, restrângeri de univers, OOS sau operațiuni reale.

---

## Ediția 100 — E377–E381 | 28 decembrie 2026

Continuă ed. 99 blob b8c2fb381e940a3db141e76194e4658e6f6d6cd4. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Probe MXM_Ed100_probe.zip, python audit.py din directorul extras, rezultat out. UNDEMONSTRATED. Reconstrucție pe agregate, fără ordine, OOS sau rulare nouă.

### E377 — Legătura FX dintre intrare și actualizare

Extind E373 și reconstrucția anterioară a ponderilor FX B2 H24. În B C1on, V2 control și V4G, la început de 28 aprilie și 30 iunie 2025, soldul cumulat al deschiderilor minus închiderile integrale și soldul admiterilor finale minus neexecutări și deschideri sunt zero. Lanț ID complet. Din aprilie până în septembrie inclusiv există numai două ieșiri FX în fiecare braț, EURUSD în iunie și august. Zero tranșe parțiale FX pe întregul ED60 în aceste brațe. Calibratorul are câte o observație pe ieșire integrală la nivel de rulare, fără canal shadow direct sau D2.

Inversia p(n)=min(1,(1−0,96^n)/0,4) la toleranțe pe sumă de 1e−8 și 1e−6 reproduce stările (5,6,N) în aprilie și mai, (5,6,N+1) în iulie, (5,6,N+2) în septembrie. N=14 V2, 15 B C1on și 16 V4G. Numai ultima cheie a primit cele două actualizări. În toate lunile aprilie–septembrie, inclusiv cele cu actualizări, ponderile celor trei chei sunt constante, ultima fiind saturată. Enumerarea compoziției fiecărui grup de admiteri la alocator exclude complet ultima cheie. Acest superset al intrărilor și soldurile zero elimină alternativa unei intrări mai vechi în aceeași cheie.

### E378 — Ambele semne ajung în alt regim

În iunie unica admitere FX la alocator este cu n=5 în fiecare braț. În august B C1on admite inițial 3 la n=5, V2 admite 3 la n=5 și 2 la n=6, V4G admite 3 la n=5 și 13 la n=6. În V4G sunt și două admiteri inițiale în iulie, tot din cele două chei. Nu atribuim arbitrar un n precis execuției din august. NET la închidere în iunie −3,482013 EUR în toate brațele, august +3,374443 EUR în V2 și V4G, +0,815765 EUR în B C1on. Calibratorul primește BRUT normalizat. Două luni cu transfer în fiecare configurație, pe istoric comun. Nu sunt șase probe independente și nu rezultă că transferul este cauza pierderilor.

### E379 — Inversare individuală demonstrabilă la AMD.US

V2 control B2 H24. După reperul de 30 iunie până la final, trei reduceri în iulie pentru o singură poziție AMD și un singur terminal STOP. Nicio poziție neînchisă la final. Așadar cele patru tranșe aparțin aceluiași ciclu chiar fără ID în rezumat.

| AMD.US EUR | BRUT | NET |
|---|---:|---:|
| Reduceri | +0,687755 | +0,595131 |
| Terminal | −0,023970 | −0,060617 |
| Ciclul întreg | +0,663785 | +0,534515 |

### E380 — AAPL.US și semnificația observațiilor

V2 control, aceeași fereastră. Șapte reduceri în august, două ID-uri conform numărului de poziții, singurele două ieșiri terminale în august și septembrie. BRUT terminal cumulat −0,199165 EUR și NET −0,286611 EUR. Fiecare terminal negativ în ambele măsuri. Cu reducerile, BRUT +3,716282 EUR și NET +3,254717 EUR. Cel puțin o poziție are semnul inversat pentru NET și cel puțin una pentru BRUT. Distribuția exactă între cele două ID-uri nu rezultă din agregate.

Program istoric dc2200739bb7a03e6d24787a5d519f277cfaedbf L1751–1802,1810–1851,3776 și RemediationR1Flags.cs 6a9ffbbed2848b9882fd398cacb561f9df250505 L42–50. Cu R1 oprit, cantitatea rămasă și ultima tranșă determină BRUT și NET normalizate pentru învățare. Reducerile sunt contabilizate, inclusiv în RealizedSoFarEur. În exemplele de mai sus calibratorul primește BRUT negativ și adaptorul NET negativ la fiecare terminal. Nu echivalați un semnal de învățare negativ cu lipsa profitului din cont. Pe main blob 922c2c36dd39bf7bd9c6dd472144dac6974a66ac am verificat corespondentele L1759,1770,1783,1789,1793,1797–1799,1845–1846,1851,3224. Configurația ED60 nu dovedește activarea altor experimente astăzi.

### E381 — Verificarea recomandată la reluare

Folosiți ca teste de regresie EURUSD iunie/august, AMD iulie și perechea AAPL august/septembrie. Extrageți ID, oră decizie și actualizare, chei de regim, noțional inițial și rezidual, toate tranșele cu costuri și swap. Pentru prognoza brută la intrare evaluați aceeași țintă la orizontul declarat. Pentru politica de gestionare măsurați întregul ciclu pe capitalul inițial angajat. Pentru decizia de păstrare evaluați separat rezultatul marginal al restului. Păstrați controlul, nu repetați identic R1. Verificați pasiv cheia deciziei versus cheia actualizării înainte de replay pereche. Nu modificați universul, pragurile sau protecțiile pe baza acestor cazuri.

---

## Ediția 99 — E372–E376 | 28 decembrie 2026

Continuă ed. 98 blob d5bcff85166e149dae7341242da54f7bf35aac22. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 V2 control rev 34261d40b3d9117d8685253b24943560949aef00. MXM_Ed99_probe.zip, python audit99.py din directorul extras, rezultat în result. UNDEMONSTRATED. Reconstrucție din agregate, fără identificarea ID-urilor sau o nouă rulare.

### E372 — Cheia citită și cheia actualizată

Program.cs istoric dc2200739bb7a03e6d24787a5d519f277cfaedbf L3214–3225 citește clasa, familia, timeframe și regimul de volatilitate la decizie. L3325–3326,3386–3398 păstrează prognoza brută inițială și EntryVolatilityBps. L1780–1796 calculează din nou regimul la actualizare din starea disponibilă atunci și îl asociază cu predicția inițială. EntryVolatilityBps singur nu codifică raportul scurt/lung. Pe main blob 922c2c36dd39bf7bd9c6dd472144dac6974a66ac am verificat corespondența textuală a liniilor cheie, inclusiv L1793,1796–1797 și L3215,3224–3226. Persistența traseului nu dovedește frecvența lui într-o configurație nouă.

### E373 — Eliminarea pozițiilor mai vechi

ED60 weeklyFunnel, săptămâni UTC de luni. La început de 20 ianuarie și 30 iunie 2025, deschideri cumulate minus ieșiri integrale = 0. Admiteri finale cumulate minus cele trei categorii de neexecutare și minus deschideri = 0. Program L2032–2038 limitează următoarea bară executabilă la mai puțin de o oră. Lanț complet, 141 ID-uri închise, 141 observații calibrator, zero alimentări shadow directe, D2 inactiv. Nu există admiteri inițiale B1 în ianuarie. În iunie toate cinci admiteri inițiale B1 au n=1. Astfel nicio poziție veche din cheia dominantă nu poate explica transferurile următoare. Admiterile inițiale sunt doar un superset al deschiderilor.

### E374 — Februarie, un transfer cu rezultat identificabil

ETHUSD B1 H8. Notăm A, B, C cheile ordonate după numărul actualizărilor din ianuarie. Literele nu indică Low/Mid/High. Enumerarea la toleranțe pe sumă 1e−8 și 1e−6 dă numai (1,9,11) în ianuarie și (1,9,12) în martie, fără actualizări în aceste două luni. În februarie exact o închidere integrală, deci C primește actualizarea 12. Cele două admiteri inițiale B1 din februarie au ambele n=1, p=0,1. Prin E373, singura poziție închisă provine obligatoriu din A. Rezultă A→C. Raportul indică STOP, BRUT −1,510396 EUR, costuri 0,063229 EUR, NET −1,573625 EUR. Calibratorul învață din BRUT normalizat în bps, nu din suma NET. Nu atribuim acestei observații pierderi sau profituri ulterioare.

A păstrează 90% pondere directă a prognozei brute până la final de iunie. C trece de la 9,5598% la 3,1774%. Acestea sunt ponderi ale căii directe, nu sensibilitatea totală. Observația din februarie reprezintă 10,3282% din masa observațiilor ponderate din C în martie–iunie și încă 8,4681–9,3249% la n=14 sau 13, fără pseudo-observațiile priorului. Ponderea nu măsoară contribuția la P&L.

### E375 — Iulie și bilanțul pe interval

În iulie, din (1,9,12) se ajunge la (2,9,14) sau (3,9,13) în august, lună fără actualizări B1. Cele trei închideri din iulie adaugă una sau două observații în C. Admiterile inițiale din iulie au indicii 1,2,9,9. Niciuna din C. Prin urmare cel puțin încă o actualizare din alt regim. În august și septembrie indicii admiterilor inițiale sunt 9,9 respectiv 3,4,4,4,4,9. Prin E365 starea finală C este 13 sau 14. Între februarie și septembrie inclusiv, toate cele două sau trei actualizări primite de C provin din alte regimuri, din șase închideri totale B1. Pot exista și transferuri A↔B. Cele 252 de refuzuri din E367 nu constituie măsura efectului acestor transferuri.

### E376 — Verificare executivă la reluare

Prioritate pentru reproducere Dev pe aceeași revizie. Logați în evaluator ID, orele de decizie, fill și actualizare, familia, orizontul, rapoartele de volatilitate și regimurile la toate cele trei momente, BRUT normalizat, observațiile acceptate și motivul terminal. Falsificator concret pentru februarie, poziția STOP trebuie să provină din cheia cu o actualizare și să alimenteze cheia cu 11. Orice contradicție impune reconcilierea populațiilor, ceasurilor și cheilor înainte de schimbări.

Testați întâi două copii pasive ale calibratorului pe aceleași închideri, una cu cheia actuală, alta cu cheia deciziei inițiale. Preziceți înainte de fiecare actualizare, separați BRUT comparabil la H8 de rezultatul politicii efective, includeți respingerile maturizate fără a le adăuga în antrenarea controlului. Raportați separat erorile pe regim, matricea tranzițiilor și schimbările de semn după costuri. Apoi replay pereche pe portofoliul complet pentru efectul economic, cu același flux de piață și istorii proprii. Cheia deciziei este candidatul natural pentru evaluarea prognozei inițiale. Regimul de ieșire poate fi util separat pentru management. Nu deduceți că o schimbare produce profit și nu modificați praguri, univers, OOS sau operațiuni reale pe baza acestei reconstrucții.

---

## Ediția 98 — E367–E371 | 28 decembrie 2026

Continuă ed. 97 blob 3f4afdd05975c67b329cb773383bc6845dcd79f6. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 V2 control rev 34261d40b3d9117d8685253b24943560949aef00. MXM_Ed98_probe.zip. UNDEMONSTRATED. Fără intervenție executivă.

### E367 — Reconstrucția celulei ETHUSD B1 H8 înainte de septembrie

Extind E365. Calibrator L131–166,241–286 și Program L519–525,1792–1800,3223–3226. La n actualizări w=25(1−0,96^n), p=min(1,w/10). În fiecare dintre lunile martie–iunie fără actualizări B1, cele 22 de închideri cumulate și toate mediile de pondere lunare permit un singur triplet neordonat (1,9,12). În iulie sunt trei actualizări, în august zero, în septembrie două. Condițiile E365 limitează tripletul din august la (2,9,14) sau (3,9,13). Monotonia fixează corespondența cheilor. Etichetele Low/Mid/High rămân necunoscute. În iulie setul posibil de indici pentru ponderi este 1,2,3,9,12,≥13. Am enumerat toate multiseturile pentru fiecare grup, la toleranțe pe suma ponderilor 1e−8 și 1e−6. În out indicele 13 al enumerării comprimă toate valorile ≥13.

| Luna 2025 | Refuzuri din aceeași celulă B1 | Actualizări deja în celulă la evaluare |
|---|---:|---|
| Martie | 29 | 12 |
| Aprilie | 23 | 12 |
| Mai | 31 | 12 |
| Iunie | 28 | 12 |
| Iulie | 47 | 40 la 12 și 7 la ≥13 |
| August | 48 | ≥13 |
| Septembrie | 46 | ≥13 |

În total 252 evaluări EDGE_CALIBRATOR_SHRINK, inclusiv cele 94 din E365. Nicio admitere inițială identificată în această celulă în cele șapte luni. 151 refuzuri înainte de saturația ponderii și 101 după. Nu sunt 252 tranzacții independente sau profituri pierdute. În iulie celula primește totuși cel puțin o actualizare. Regimul închiderii poate fi diferit de cel al intrării. Proveniența exactă cere legătura prin ID.

### E368 — Când poate ajuta o prognoză mai mare

R prognoză brută bps, μ și V media și varianța ponderate ale rezultatelor BRUT limitate la ±500, c=w/(20+w), α panta restrânsă de cod în [0,1], g=cα, U=0,25√(500+wV)/(20+w), d=c(c−g)μ−U. Calibratul C=max(0,gR+d). Scorul înainte de costuri este T[(1−p)R+pC], T încrederea. Codul folosește varianța rezultatelor, nu erorile individuale ale prognozei. La n=12, p=0,96822561, deci rămâne 3,1774% din R pe calea directă. La n≥13 dispare numai această cale. Pentru p=1, T>0, cost K≥0 și g>0, scorul depășește costul dacă R>(K/T−d)/g. Pentru g=0 și C=0 nicio creștere finită a lui R nu rezolvă blocajul la stare fixă. Alte chei au alte stări. Nu este dovada unui blocaj permanent.

### E369 — Limită numerică pe cele 46 evaluări din septembrie

La n≤14, g≤c(14)=0,35239803. Pentru fiecare C(R)=0, rezultă C(R+Δ)≤0,35239803Δ pentru Δ≥0. T=1. Înghețăm separat starea și costul fiecărei evaluări. Chiar cu R majorat cu 50% peste tot, media scorului minus cost este cel mult −5,9086 bps. Pentru medie strict pozitivă prin multiplicarea tuturor prognozelor ar fi necesară o majorare de peste 76,895% (medie brută peste aproximativ 110,28 bps față de 62,34). Condiție doar necesară pe media acestui grup selectat. Nu este țintă de optimizare, limită pe fiecare poziție sau rezultat de replay. Controale sintetice la n=14 în verify.py demonstrează două cazuri compatibile cu un zero la R=62,34, unul cu g=0 și unul cu g>0 care depășește costul de referință la R=250. Nu identifică panta istorică.

### E370 — Ce putem identifica despre pantă în august

În august starea rămâne fixă. Grupul de 50 refuzuri include 48 la p=1 și două la n=9. Folosind nenegativitatea și M=(1−p)R+pC, pentru cele 48 media R este cel puțin 115,7074 bps, iar media C este cel mult 0,5070 bps. Pentru μ²+V≤500², Cauchy–Schwarz dă U−c(c−g)μ ≤ hypot(c(c−g),0,25√w/(20+w))√(500²+500/w). Impunem g·media R ≤ media C plus această limită. Prin bisecție g≤0,21745 dacă n=13 sau ≤0,22723 dacă n=14. Sunt limite superioare pe panta înainte de tăierea la zero. Nu transferăm automat limitele din august după o actualizare.

### E371 — Test propus pentru reluare

Reconciliați cele 252 de evaluări pe ID, inclusiv regimul deciziei și cel al fiecărei închideri care actualizează cheia. Logați în Dev n,w,p,μ,V,varPred,covPredGross,α,g,d,U,R,C,T,K și scorul înainte de tăiere. Verificați dacă g=0 din varianța predicției ≤1e−6 sau covarianță nepozitivă, ori dacă g>0 și pragul implicit depășește semnalele disponibile. Măsurați separat eroarea predicției BRUT la H8 și rezultatul NET executabil al politicii de ieșire. Analizați intervalele suprapuse pe blocuri. Păstrați controlul, universul, protecțiile și separarea OOS. Nu umflați prognozele pentru a trece filtrul.

---

## Ediția 97 — E362–E366 | 28 decembrie 2026

Continuă ed. 96 blob c980ade404cbfe13a9f341dee17f78549764703f. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 V2 control rev 34261d40b3d9117d8685253b24943560949aef00. Program.cs dc2200739bb7a03e6d24787a5d519f277cfaedbf, ExpAbFlags.cs 94317c6e3b4e1851ff8a1708f97cb4267d46857b. MXM_Ed97_probe.zip. UNDEMONSTRATED.

### E362 — Atribuirea la instrument

ExpAbFlags L176–206, Program L2643,2687–2705,2772–2821. Singurele crypto din acest braț sunt BTCUSD și ETHUSD. BTCUSD are 186 emise, zero transmise pentru intrare, ETHUSD 725 emise și 719 transmise. B1 H8 folosește BTCUSD ca lider și ETHUSD ca instrument urmărit. BTC contribuie informațional. Ambele familii Crypto B1 H8 și B2 H24 ajunse la alocator aparțin ETHUSD în această probă. Fără concluzie de excludere a altor instrumente.

### E363 — Când se poate folosi martorul de clasă

Program L1744–1746,1795–1800,2602–2605,3184–3185. Aceleași observații în aceeași ordine și configurație, simbol unic după filtrare. Fără retrogradare la cele două chei de clasă, deci fără resetare diferențială prin expirare. Factor A oprit. În aceste condiții starea de clasă permite reconstrucția încrederii de simbol la sfârșit de lună. Încrederea din timpul evaluărilor se citește separat din ED60. Verificarea ponderilor și a ieșirilor terminale pe luni reconciliază B1 27 închideri/529 shadow și B2 12/135.

În iunie 2025, B1 are 45 maturizări shadow, zero închideri terminale, încrederea la final crește de la 0,4215 la 0,5488. B2 în septembrie are 12 shadow și zero închideri, 0,2500 → 0,2997. Încrederea se poate redresa fără execuții închise suplimentare. Nu deduceți că întreaga revenire din iulie B1 a fost doar shadow, există trei închideri.

### E364 — Separarea celor două mecanisme active

În septembrie B1 53/53 evaluări cu T=1. Dintre ele, 46 cu prognoză BRUT medie 62,3421 bps, cost mediu 16,8932, pondere de calibrare 1 și rezultat calibrat zero. Media zero a scorurilor nenegative implică zero pentru fiecare la precizia raportării. Restul sunt șase admiteri inițiale breaker la minim și un refuz de frontieră. În B2 toate 12 au T<1, media 0,2565. Cinci depășesc costul înainte de aplicarea încrederii și nu îl mai depășesc după. Celelalte șapte sunt deja sub sau la cost înaintea încrederii. Cauzalitate aritmetică locală la cotația observată, fără concluzie despre profit sau admitere finală.

### E365 — Concentrare într-o singură celulă B1

Canalul shadow direct al calibratorului închis, D2 inactiv, total 141 observații egal cu 141 ieșiri integrale. B1 are 25 actualizări până la sfârșit de iulie, zero în august și două în septembrie. Cele trei regimuri au p(n)=min(1,(1−0,96^n)/0,4). Pentru fiecare grup de N evaluări comparăm suma ponderilor cu N ori media raportată. Enumerare la toleranțe pe sumă 1e−8 și 1e−6. În septembrie cele șase admiteri au unica distribuție n=(3,4,4,4,4,9), refuzul de frontieră n=9, cele 46 refuzuri cu p=1 implică n≥13. Prin enumerarea stărilor din august și celor două actualizări ulterioare, condițiile necesare lasă la sfârșit de august doar (2,9,14) sau (3,9,13), până la permutare. În toate traseele rămâne o singură celulă cu n≥13. În august 48 din cele 50 refuzuri EDGE_CALIBRATOR_SHRINK provin din ea, două din n=9. Cele două admiteri inițiale din august provin din n=9.

Prin urmare 94 dintre cele 105 evaluări B1 din aceste două luni sunt refuzuri concentrate în aceeași celulă matură. Nu atribuim scor individual zero celor 48 din august. Nu cunoaștem eticheta Low/Mid/High. Reconstrucția depinde de cheile și fluxul de actualizare observate, fără identificarea cronologiei unice. Fișierul out listează întâi luna, ieșirile, maturizările, evaluările, numărul cu T<1, media T la evaluări și T la final, precedate de orizont.

### E366 — Test pentru reluare

În Dev legați cele 94 ID-uri de regimul la predicție și la actualizare, orizont, rezultat BRUT la H8, cost executabil, capacitate și politica reală de ieșire. Includeți celelalte 11 drept comparație descriptivă, fără a presupune comparabilitate. Verificați dacă cele două închideri din septembrie au alimentat celula matură. Comparați separat eroarea prognozei brute, a mediei calibrate și scorul prudent după penalizare. Folosiți blocuri temporale pentru episoadele suprapuse. Un scor zero poate proteja capitalul. Efectul asupra portofoliului cere replay pereche. Fără praguri noi, OOS, ordine sau intervenție executivă.

---

## Ediția 96 — E357–E361 | 28 decembrie 2026

Continuă ed. 95 blob 17774ba637920bca5212b7181ccfadd4739b9f83. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Probe MXM_Ed96_probe.zip. UNDEMONSTRATED.

### E357 — Două memorii diferite

Program istoric L1800,2605, ExpAbV3 L74–95,132–155, CausalClassPooledAdapterDemotion.Observe și CausalUnitEconomicsAdapter L162–240,241–331. Adaptorul pe clasă copiază observația cu simbolul înlocuit de cheie de clasă. În brațele analizate Factor A inactiv, acest adaptor este martor pasiv. Adaptorul pe simbol poate primi rezultate shadow fără execuții. Estimatorul calibrat are canalul shadow direct închis în ED60. Niciunul dintre rezultatele de clasă de mai jos nu este substitut pentru starea simbolului sau pentru predicția calibrată.

### E358 — Reconstrucție inversă pe luni

B2 H24, numai clase FX și crypto prezente, fără retrogradări de clasă în brațul analizat. Din ponderea W, fiecare observație de pondere u actualizează W'=(1−u/40)W+u. Astfel 40−W_final=(40−W_inițial)h, cu h=(39/40)^r (959/960)^s, r ieșiri simulate eligibile, s episoade shadow maturizate. Enumerare r și rezolvare logaritmică pentru s întreg, toleranță 1e−8 pe W. Soluții unice, reconciliate cu totalurile shadowByClass și lunar cu pozițiile terminale din symbolMonthExitReasonFamilyHorizon, excluzând reducerile parțiale. Cinci serii de 11 luni. V2 control FX 27/908, crypto 12/135, V2 C1off crypto 12/135, B C1on FX 28/913, V4G FX 29/909. Brațele împart date.

### E359 — Izolarea informației noi

În lunile r=0, s>0, folosim Y=W·media, Q=W·(media²+W·stderr²) din instantaneele de clasă. Pentru W,Y,Q scădem h ori valoarea anterioară din cea finală. Raportul ΔY/ΔW dă media ponderată m a noilor rezultate NET limitate individual la ±500 bps. V=ΔQ/ΔW−m². Cu a_i ponderile normalizate proporționale cu (959/960)^i, abaterea mediei simple față de m este cel mult sqrt(V Σ(1/s−a_i)²/a_i) prin Cauchy–Schwarz. Limite deterministe, nu intervale statistice. În V2 control rezultă următoarele valori în bps, rotunjite.

| B2 H24 2025 | s | m noi | interval medie simplă limitată | memorie finală |
|---|---:|---:|---:|---:|
| FX apr |76|7,99|6,62 … 9,37|13,17|
| FX mai |95|3,25|1,93 … 4,57|11,83|
| FX iul |70|2,16|1,20 … 3,13|8,21|
| FX sep |107|7,61|6,48 … 8,74|6,74|
| Crypto apr |14|−83,45|−84,71 … −82,19|−33,72|
| Crypto mai |18|−258,14|−259,21 … −257,07|−47,08|
| Crypto iun |12|−68,39|−69,21 … −67,57|−47,91|
| Crypto iul |9|43,16|42,51 … 43,82|−45,31|
| Crypto sep |12|74,67|73,94 … 75,40|−53,25|

### E360 — Inerție măsurabilă, verdict economic deschis

În septembrie Crypto, W final 14,35452. Cu observații viitoare identice de +74,66622 bps, exclusiv shadow H24, fără resetare, suma ponderată devine nenegativă după 219 episoade. Scenariu artificial pentru măsurarea inerției, fără prag propus. Clasa nu era retrogradată. Cele 348 de episoade FX pot fi suprapuse și neexecutabile. Semnul mediei nu garantează profitabilitate. Cele 21 de episoade crypto din iulie și septembrie nu sunt legate prin ID de cele 37 de refuzuri din ediția 95.

### E361 — Test discriminant la reluare

Reconstruiți pe fiecare simbol, familie, orizont și regim lanțul semnal → decizie → rezultat maturizat, inclusiv blocajele anterioare alocării. Comparați la același orizont brutul prognozat și realizat, costul prognozat și realizat, eligibilitatea lotului minim și efectul la nivel de portofoliu comun. În FX verificați dacă episoadele pozitive se concentrează exact în candidații refuzați, în crypto dacă schimbarea persistă pe aceleași simboluri. Păstrați ferestrele negative, observațiile suprapuse și identificatorii comuni. Nu transferați automat NET shadow în estimatorul BRUT. Fără restrângeri de univers, schimbarea pragurilor, OOS, ordine sau intervenție executivă.

---

## Ediția 95 — E352–E356 | 28 decembrie 2026

Continuă ed. 94 blob c0548b54d558dda2fb5094faf3b174a0cd9fae23. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Probe MXM_Ed95_probe.zip. UNDEMONSTRATED.

### E352 — Corecție de interpretare pentru E350

ExpEd60Forensic.cs blob 00bf8dbc246177b0f6c83d8f5c50e422d24615d6 L103–139. Pentru brut R, ieșirea calibratorului C≥0, pondere p, amestec M=pC+(1−p)R, încredere T și cost estimat K în bps, scorul este MT−K. După respingere, ED60 testează M>K, apoi R>K. Eticheta EDGE_CALIBRATOR_SHRINK înseamnă M≤K<R la precizia conversiei, fără a testa RT>K. Este o eliminare succesivă. Corectez interpretarea de eliminare izolată din ed. 94. Cele 329 etichete Crypto rămân numărate corect, fără dovada că toate s-ar inversa prin schimbarea exclusivă a calibrării. Pentru T=1 distincția dispare.

### E353 — Reconstrucție Crypto B2

Program.cs istoric dc2200739bb7a03e6d24787a5d519f277cfaedbf L519–525,1795,2597,3224–3225,3266. CausalOnlineEdgeCalibrator.cs ea5ac9dd08629e7abaa20a23e7fec52028bf7513 L145–161,241–286. În cele cinci brațe, zero episoade shadow acceptate pe canalul direct de calibrare. V2 control 2800 omise pe acel canal, 141 observații în calibrator. Adaptorul are alt circuit. Ponderea p(n)=min(1,(1−0,96^n)/0,4) evoluează la actualizări ale cheii, fără trecere automată prin timp. Enumăr toate multiseturile n=0…12 și 13 reprezentând ≥13 pentru fiecare rând lunar Crypto B2 etichetat astfel. Soluție unică pe sumă la 1e−8 și reziduu sub 1e−12 pentru toate rândurile. V2 control pe întreaga probă, 51 evaluări, 47 la n=8, trei la n=2 și una la n=6. Aceeași distribuție în V2 C1off. B C1on și B C1off ajung și la n=9 și 11. Nu identificăm regimul, simbolul sau identitatea celulei prin aceste medii.

### E354 — Contrafactual fără produsul mediilor

În februarie, aprilie, mai, iulie, august și septembrie 2025, toate cele 37 din rândurile V2 control selectate au n=8 și T<1. În fiecare lună media M coincide cu (1−p) media R la 1e−10 bps, p=0,696526052540416. Cum C≥0 și p constant pozitiv, contribuția calibrată este numeric nulă. Rezultă media RT ≈ media MT/(1−p), fără presupunerea independenței R și T. Exclud lunile mixte din această inferență. Costuri fixate la cotația observată, fără redimensionare.

| Evaluare pe aceleași 37 | Prognoză medie minus cost estimat, bps |
|---|---:|
| MT−K observat | −16,2891 |
| M−K fără ajustarea încrederii | −7,4163 |
| RT−K fără calibrare, încredere păstrată | +2,2264 |
| R−K fără ambele | +31,4638 |

### E355 — Limita explicației

RT−K lunar în aceeași ordine +9,91 (3), +8,43 (7), +4,14 (9), −2,24 (7), +6,24 (4), −7,55 (7). Cel puțin patru evaluări ar trece testul de semn și cel puțin două ar rămâne negative, deci între 4 și 35 treceri strict pozitive. Niciuna nu trece exclusiv prin eliminarea ajustării de încredere conform testului ED60. Aceste valori sunt predicții condiționate pe refuzuri, nu profit, medii ale întregii piețe ori ordine recuperabile. Nu generalizați la toate perechile crypto. Nu există aici rezultate realizate legate individual de aceste 37.

### E356 — Cerință de diagnostic propusă la reluare

În Dev, păstrați controlul și măsurați pasiv toate cele patru scoruri simultan pe fiecare ID, inclusiv RT−K lipsă, fără schimbarea politicii. Pentru fiecare cheie înregistrați ultima actualizare, regimul de la semnal și de la închidere, componentele C înainte de limitarea la zero, proveniența și vechimea observațiilor. Legați prognozele de rezultatul brut la orizont comun și separat de rezultatul executabil după costuri. Includeți admise și respinse, maturizare strict cauzală, raportați lipsurile. Verificați dacă T și C depind de aceleași observații. Nu deduceți dublă penalizare nejustificată doar din semn. Nicio recomandare de eliminare automată, prag nou sau restrângere de univers. Fără OOS, ordine sau intervenție executivă.

---

## Ediția 94 — E347–E351 | 28 decembrie 2026

Continuă ed. 93 blob eca409c57bf5fd9832e59fffdb2519652f07ba5f. Main verificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554, rev 34261d40b3d9117d8685253b24943560949aef00. Program.cs istoric blob dc2200739bb7a03e6d24787a5d519f277cfaedbf, alocator 21e2b2229f494887fc72063a81befd31bfac2426. Probe MXM_Ed94_probe.zip. UNDEMONSTRATED.

### E347 — Când se inversează ordinea plafoanelor

NativeContinuousRiskAllocator L604–671. Pentru aceeași carte validă, B=E−0,72P pozitiv, H risc WCL total deja angajat inclusiv pending, F partea aceluiași factor și W riscul candidatului, testele sunt W≤B−H și W≤0,40B−F. Diferența între capacități este 0,60B−(H−F). Plafonul pe factor este mai strict când celelalte expuneri însumează sub 60% din B, egal la limită, iar cel global domină peste. Procentul este o identitate derivată, fără statut de cerință OWNER. Exemplu B=84 F=0 W=25,501. Cu H=50 trece ambele, cu H=60 repartizat pe două alte grupe de 30 trece factorul dar eșuează global. Cu H=F=10 eșuează doar factorul. Deci nu eliminați globalul pe baza testelor cu carte liberă. Verificarea după rotunjire are rol separat.

### E348 — Contabilitatea refuzurilor

Program istoric L3192–3315. Am reconciliat șase motive între decizii, luni și săptămâni, ultimele patru și cu descompunerea alocatorului. Toate lunile din cele cinci brațe au admiteri brute ale alocatorului egale cu admiteri finale plus refuzurile XIXA și fricțiune/volatilitate. Zero rest pentru respingeri suplimentare de stop/stres după alocare. Rezultă că refuzurile respective sunt anterioare alocării în această probă. Nu rezultă că verificarea finală este inutilă. V2 control are 325 admiteri brute, 144 finale, 141 deschideri.

| Braț | Stop | Stres | Frontieră | WCL global | Factor | Marjă |
|---|---:|---:|---:|---:|---:|---:|
| B C1off |0|0|146|0|5|1|
| B C1on |29|171|509|8|11|1|
| V2 C1off |0|0|83|0|7|1|
| V2 control |28|169|458|8|11|2|
| V4G |34|115|524|5|17|1|

### E349 — Localizare în timp

În toate cele cinci brațe zero refuzuri directe WCL global, factor sau marjă în martie–septembrie 2025, interval retrospectiv ales după ultima lună cu asemenea motive. În V2 control rămân 28 stop, 82 stres, 303 frontieră și 1178 fără avantaj NET anticipat. Plafonul individual C1 poate intercepta deja limita de 40% înainte de alocator. Zero direct nu înseamnă zero efect. În V2 pe tot intervalul, cele 8 globale sunt 7 FX și 1 index_asia, cele 11 pe factor sunt 6 FX și 5 energie. Toate B2. Nu însumați brațele drept observații independente. Nu extrapolați la V5U.

### E350 — Predicție versus lot minim

Martie–septembrie V2 control, numai candidați ajunși la alocator. FX 582 = 405 fără NET pozitiv atribuite calibratorului + 164 frontieră + 13 admiteri brute. Crypto 414 = 329 calibrator + 45 încredere + 3 memorie cost stop + 7 frontieră + 30 admiteri brute. În V4G, FX 573 = 259 calibrator + 273 frontieră + 41 admiteri brute, din care 39 în regim breaker. Populații nepereche. Atribuirea ED60 indică prima componentă a cărei eliminare izolată schimbă semnul în ordinea testată. Nu demonstrează eroare predictivă, execuție posibilă sau profit. În V2 C1off zero FX la acest etaj în interval. Comparația brută ON/OFF nu izolează plafonul.

### E351 — Test recomandat la reluare

Păstrați universul și protecțiile. Pentru fiecare ID Dev păstrați într-o singură înregistrare peak-ul fiecărei etape, B,H,F, W minim și recotat, marja, costurile, prognozele înainte și după calibrare, sigma, volumul continuu, lotul minim și toate motivele simultane evaluabile. Marcați necalculabil când lipsesc intrări. Comparați semnalele comune și cele dispărute înainte de alocare. Separați eșecurile unice de cele multiple. Pe observații maturizate cauzal comparați eroarea prognozei brute și calibrate față de aceeași țintă realizată, la același orizont și cost, inclusiv respingerile. Dacă predicția ajustată reduce eroarea și exclude pierderi, păstrați-o. Măsurați apoi efectul de portofoliu prin replay Dev pereche. Fără recalibrare pe rezultatele aceluiași test, fără OOS sau ordine. Nicio modificare executivă.

---

## Ediția 93 — E342–E346 | 28 decembrie 2026

Continuare ed. 92 blob e78f9cdef7275a6127bd0338212a92f3052f00d6. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00, cinci rezumate SHA256. Probe MXM_Ed93_probe.zip, nouă fișiere GitHub cu bloburi verificate. UNDEMONSTRATED. Fără intervenții executive.

### E342 — Praguri care operează înainte de activarea frânei progresive

În cele cinci brațe ED60, val8Governance.ddThrottleActiveSteps = 0, maxime DD raportate 6,92–10,75%. Nu atribuiți refuzurile acestor brațe activării progresive de la 14%. Contorul este specific traseului observat. Chiar cu multiplicator 1, room B=E−0,72P scade permanent dacă equity E scade la peak P constant. Cu factorUsed=0, limita pe factor este 0,40B. Limita la P=300 scade de la 33,60 la 25,20 EUR când E ajunge la 279. O pierdere de 7% reduce cu 25% această capacitate. Nu echivalează cu scăderea întregii capacități de tranzacționare.

### E343 — Intersecția testelor economice la volumul minim

Program.cs L3150–3198,3224–3266,3285–3315, CausalUnitEconomicsGovernance.cs L288–294,388–434 și NativeContinuousRiskAllocator.cs L632–659. Cu N noțional mid în EUR la minim, S sigma monetară la minim, W WCL minim, c cost estimat bps al volumului executabil propus și cost unitar identic între etape în acest model, pragul NET necesar în bps pentru testele selectate este maximul dintre:

- pragul nominal 2 normal sau 3,5 breaker, plus ajustarea DD;
- (k−1)c, k=1,60 normal sau 2 breaker, plus ajustarea aplicată lui k;
- 10000 × 0,015 W/N;
- 10000 × ln(20) S²/(1,6 B N).

Pragurile nu se adună. Sunt condiții necesare, insuficiente fără grilă, marjă, factor, volatilitate, spread, risc, univers și celelalte filtre. La recotări pe alt volum testați separat costurile pe fiecare etapă. Nu transformați aceste valori interne în mandat OWNER.

### E344 — Control numeric B2 LONG

Scenariu sintetic, N=1000, noțional ask 1000,05, spread 1 bp, sigma 40 bps, stop 54 bps, rezervă 1 bp, gap 2%, comisioane zero, cost anticipat total 2 bps, carte liberă și peak 300. W=25,501 EUR. La E=300 rezultă 3,82515 bps NET necesar, impus de NET/WCL, peste nominalul ambelor regimuri. La 285 domină frontiera cu 4,34164 bps, iar la 280 cere 4,68083. La E sub 279,7525 plafonul factorului împiedică minimul indiferent de avantaj în această stare fixă. Pragul nu este universal. O predicție brută de 10 bps rămasă neschimbată ar acoperi costul și cele patru teste la 280 dar ar eșua pe factor la 279. Calcul Decimal izolat, nu replay sau identificare a unui refuz autentic.

### E345 — Sensibilitate la contract

Fotografie ED60 V2 la început, noționale minime fixe, aproximând mid și referința identice, stop B2 minim 0,25%, gap minim canonic, ignorând rezerve suplimentare, comisioane și alte poziții. La peak fix 300, egalitatea 0,40(E−216)=N(gap+0,0025) dă equity de frontieră USDJPY 267,80, EURUSD 272,25, EURJPY 272,25, GBPUSD 283,13, ETHUSD 219,21. Pentru XAUUSD 424,44 depășește peak-ul ipotetic, deci nu există soluție E≤300 în această fotografie. Nu este capital recomandat, peak-ul se modifică la creșterea equity. Nu extrapolați la alte contracte sau simboluri crypto. Calculele nu probează profit ratat și nu justifică relaxarea protecțiilor.

### E346 — Paritate de demonstrat

Wave2 Program L3309 verifică explicit PassesExecutionUnitEconomicsGate după dimensionare. În traseele inspectate, CleanSlateReplayRunner L1616 și CleanSlateCloudStatelessAdapter L1948 folosesc alocatorul comun și verificări ulterioare de marjă și cotație. Nu am identificat apelul nominal al aceluiași test economic în aceste fișiere, în builder, bridge, MxmCloud.CleanSlate sau alocatorul nativ. CleanSlateSignalCandidateBuilder L117,186–198 folosește prețul de intrare și predicția transmisă, în timp ce Wave2 dimensionează stopul, sigma și brutul calibrat pornind de la mid. Aceasta este diferență de traseu, fără verdict asupra echivalenței finale sau a tuturor ramurilor.

La reluare comparați aceleași intrări sintetice la aceeași stare în testele locale pentru Core, Wave2, Replay și adaptorul Cloud. Caz discriminatoriu N=1000, W=25,501, S=4, c=2, E=P=300 și NET 3,7 bps. Acoperă frontiera 3,56635 și minimele nominale, dar nu NET/WCL 3,82515. Verificați recotarea, motivul exact și toate filtrele simultan. Repetați separat la 280 și 279 cu NET 8 bps. Păstrați protecțiile și configurația de referință, fără lansare Cloud, ordine sau acces OOS.

---

## Ediția 92 — E337–E341 | 28 decembrie 2026

Continuare ed. 91 blob fbd1812fbc83f193824304cf4d8d24c3ce65cf51. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22, OWNER_SPEC 2306b83383c559279b079d126e54dcf8478a2020. ED60 Dev 51965779554. Probe MXM_Ed92_probe.zip, inclusiv inventar.csv cu surse, linii și setări, script și rezultate. UNDEMONSTRATED.

### E337 — Prima hartă a configurației moștenite

122 declarații extrase din șapte fișiere Core, plus trasee Wave2 Program, ExpAbFlags, ExpC1Flags și OWNER_SPEC. 35 alocator inclusiv breaker, 24 guvernanță economică, 23 motor B, 17 manager, 9 calibrator, 9 adaptor și 5 ieșire A. Sunt declarații, inclusiv aliasuri, valori de siguranță și identificatori de simbol, nu 122 restricții independente. Legăturile CSV sunt apariții textuale, inclusiv omonime. Câmp gol în coloana Wave2 înseamnă că nu s-a găsit setare în cele două inițializări inspectate, fără concluzie de activare. Inventarul nu acoperă încă întregul repo, workflow-urile, toate testele externe și paritatea Cloud–Replay.

### E338 — Valorile efective diferă de Core

Program.cs L519–537 stabilește explicit 12 câmpuri pentru manager și calibrator. 9 diferă de valorile Core. Inversare 45% → 55%, inversare puternică 75% → 80%, minim bare pentru închidere prin degradare 0 → 2, reziduu negativ obligatoriu false → true, multiplicator degradare 0 → 1,50, rotație 0,10 → 0,15 EUR și 5 → 8 bps. Calibrator lambda 59/60 → 0,96 și Z 0,50 → 0,25. Trei valori repetă Core (3 bare de rotație, 0 EUR degradare, multiplu rotație 2). Șapte câmpuri din manager rămân implicite, inclusiv captura 65%, 0,25 EUR profit nerealizat și fracțiile de reducere 50%. Modificarea exclusivă a valorii Core nu schimbă un câmp suprascris. Chiar și 45% depășește 1/9 B2. Nu reveniți mecanic la valorile anterioare.

### E339 — Controale care au roluri distincte

Program.cs L961–966 selftest W13 verifică explicit 14%, 24%, 0,70, lambda 0,96 și Z 0,25. ExpC1Flags L93–99 nu transmite multiplicatorul progresiv către plafoanele unificate când C1 este activ, fără a rezulta că toate efectele drawdown-ului sunt dezactivate. ExpAbFlags L103–114 fixează identitatea experimentului A/B. Tratați separat un test de reproducere, o configurație de cercetare și o invariantă. Nu atribuiți OWNER niciuna dintre aceste alegeri interne fără sursă. Nu dezactivați selftest-urile pentru a obține un rezultat favorabil.

### E340 — O interacțiune între prag și reducerile repetate

CleanSlateActivePositionManager L282–295,486–502 și Program L569–575. Cu avantaj inițial pozitiv E actualizat proporțional cu volumul rămas, ramura de captură cere profit nerealizat U ≥ max(0,25 EUR, 0,65E). Sub E=0,384615… EUR domină pragul fix. Pentru E sub 0,25 EUR se cere chiar mai mult decât prognoza rămasă la intrare, fără ca aceasta să fie o limită a mișcării realizabile. Exemplu izolat cu profit și avantaj proporționale, E=1 → 0,50 → 0,25 EUR și U=0,70 → 0,35 → 0,175. Același raport de 70% trece de două ori, apoi e oprit. La E=0 formula este diferită. Volatilitatea poate declanșa separat reducerea, iar grila limitează ambele ramuri.

ED60 V2 control 18 poziții reduse, 56 tranșe de reducere APM și 3 Pista A. Cel puțin 38 dintre cele 56 APM sunt repetări APM pe poziții deja reduse de APM. În V4G, AAPL.US iulie 2025 are 5 tranșe PARTIAL_ACTIVE_REDUCE pentru un singur ID în rândul respectiv. În cele cinci brațe, 250 reduceri pe 82 poziții cu reduceri, 168 peste prima pe poziție, dintre care minimum 149 repetări APM (231−82). Brațe suprapuse. Nu confundați tranșele cu cicluri HARD21. Nu este identificată din agregate cauza captură versus volatilitate sau valoarea unei reduceri omise.

### E341 — Prioritate pentru Grok

La reluare generați pentru fiecare experiment o fotografie a configurației efective după inițializare și după selecția ramurii, cu proveniență și consumator. Comparați Core, Wave2, Replay și Cloud. Pentru fiecare intenție de reducere separați motivele captură, volatilitate și ambele, U, E, costuri, volum legal, rest, ordini neexecutate și NET complet. Măsurați întâi câte decizii ar fi diferite dacă numai pragul monetar nu ar domina. Comparați apoi pe Dev alternativa justificată cu martorul înghețat, inclusiv costuri suplimentare, câștigători scurtați, capital eliberat și realocare. Nu promovați o modificare doar pentru că produce mai multe reduceri. Fără modificări executive, OOS, ordine sau reactivare Grok.

---

## Ediția 91 — E332–E336 | 28 decembrie 2026

Continuare ed. 90 blob 49addf5fb3341d4d9d9bb0aec76eff73b99b1a86. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. OWNER_SPEC 2306b83383c559279b079d126e54dcf8478a2020. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Probe MXM_Ed91_probe.zip. UNDEMONSTRATED. Fără intervenții executive.

### E332 — Clarificarea OWNER și sursa pragurilor

Marian precizează că nu a impus pragurile tehnice discutate. O valoare introdusă de un director, agent, audit sau experiment nu devine cerință OWNER prin moștenire. Nu atribuiți autorul fără istoric. docs/OWNER_SPEC.md L10–11,37,45–49,53–57,99,119 separă obiectivele de parametrii testabili, permite reutilizare documentată și recalibrare, interzice impunerea unui prag universal nejustificat. Păstrați mandatul, cerințele de calificare, limitele de risc și refuzul tranzacțiilor forțate. Auditul nu modifică specificația.

PR #1287 merge ae8ca17ba89cb515127c5d1dca2eb786c2d4f871 introduce verificarea parametrilor EXP-AB. În main research/wave2eval/ExpAbFlags.cs L55,94,103–114,313 fixează pentru protocol armare și trailing 1 D0, fracții de timp, progres și reducere 0,5 și verifică motorul B. Mesajul PARAMETERS_NOT_PREREGISTERED protejează reproducerea acelui experiment. O altă ipoteză primește identificator și configurație distincte. Program.cs L525–537 definește separat 55%, 80%, 2/3 bare, 0,15 EUR, 8 bps și multiplicatori. Originea individuală a tuturor acestor valori nu este stabilită. Nu sunt identificate ca ordine OWNER în specificația verificată.

### E333 — Armarea și profitul protejat sunt etape diferite

Pista A standard, la un nou maxim favorabil executabil H1 M, distanța inițială D și costul estimat în preț C inclusiv rezerva de stop. După armare, ținta față de intrare pe sensul poziției este max(C,M−D), doar dacă e mai strânsă și neîncrucișată, din bara următoare. Componenta mobilă depășește acoperirea costurilor numai la M>D+C. Cu cost stabil, volum constant, fără gap sau depășire peste rezervă și fără stop anterior mai strâns, surplusul teoretic este max(0,M−D−C). Pentru B2 fără limitarea distanței și pe aceeași scară de preț, D=5,4×prognoza brută P. Protejarea unui surplus de P prin această componentă cere M≥6,4P+C. Prognoza direcțională nu este maximul favorabil așteptat. Relația nu dovedește singură că distanța este nepotrivită.

24 controale aritmetice LONG/SHORT în Python, fără rulare nativă. D=100, C=10 inclusiv rezervă 3, preț inițial 10000. La M=120 rămân 10 unități de preț după costuri dacă se consumă doar rezerva, dar −7 dacă extrema adversă depășește stopul cu 20. Program.cs L158–166 aplică extremul M5 mai advers. Scenariu simplificat, nu frecvență empirică.

### E334 — Reconciliere în cele cinci brațe ED60

În V2 control 31 poziții cu armare +128,54460 EUR și celelalte 110 −84,77322 EUR, în total +43,77138. Din cele 31, 18 fără reducere închise HORIZON +96,76863. Alte cinci cu reducere și STOP +8,87633, din care +8,63626 pe tranșele reduse și +0,24008 pe rest. HAD_PARTIAL poate include și alte mecanisme de reducere. În V2 C1off și V4G există câte un caz armat cu reducere și STOP_GAP, rest −0,03301 și −0,10963 EUR, ciclu integral pozitiv. Datele disting armarea de execuție. Selecția pe câștigul deja atins este retrospectivă. Nu transformați diferența între grupuri în beneficiu al unei mutări anticipate a stopului.

### E335 — Registrul pragurilor pentru reluarea autorizată

Directorul să inventarieze configurația efectivă, inclusiv valori implicite, cod, workflow, controale de audit și diferențe Core–Replay–Cloud. Pentru fiecare regulă consemnați sursa exactă, unitatea, etapa, domeniul și rolul, dependențele, valoarea activă, dovada, frecvența aplicării, efectul marginal și condiția de invalidare. Separați cerințe OWNER, reguli broker/platformă, protecții tehnice și de risc, parametri ai ipotezelor și reguli istorice de reproducere. O protecție internă poate fi necesară fără ca formula ei exactă să fie cerută de OWNER. Proveniența lipsă cere investigare, fără eliminare automată. Mențineți siguranța și comparați formulele numai în Dev. Nu modificați retroactiv controalele sau rezultatele vechi.

### E336 — Ordinea propusă

Întâi confirmați paritatea și costurile de execuție și separați armarea de fill. Apoi măsurați pe aceleași ID-uri prognoza brută și calibrată, D cerut/aplicat, prima trecere de costuri, M5 vs H1, armarea, prima depășire a costurilor prin trailing, stopul în vigoare, revenirea și NET integral. Testați separat condiția de activare și distanța mobilă, apoi interacțiunea lor, inclusiv păstrarea câștigătorilor mari. Comparați martorul înghețat cu alternative motivate de costuri, excursii cauzale și orizont rezidual. Evitați să înlocuiți o constantă cu alta aleasă după rezultatul maxim. Păstrați toate încercările, validați cronologic pe portofoliu unic, costuri adverse, NET, DD, luni și HARD21. Fără modificări de producție, ordine sau reactivare Grok.

---

## Ediția 90 — E327–E331 | 28 decembrie 2026

Continuare ed. 89 blob ac8709ba7c191c50612ea91ebce57a1dfc3c7e99. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00, V5 51993046785, aceleași zece brațe Dev ca E322. Zece rezumate SHA256 verificate, probe MXM_Ed90_probe.zip. UNDEMONSTRATED. Fără intervenții executive.

### E327 — Populația expusă limitei de inversare

Extindere E15 și E259–261. În ED60, CleanSlateActivePositionManager și CausalPistaBSignalEngine au aceleași bloburi ca pe main. PistaBSignals întoarce pentru management setul de semnale, iar Program filtrează pe simbol. Parametrii raportați în cele zece brațe fixează B1 pe ETHUSD și B2 la 0,25 sigma. Numărăm numai rândurile de ieșiri finale, fără tranșe parțiale. Totalul se reconciliază cu admittedEntries în fiecare braț.

| Rapoarte | Poziții | B2 non-ETH | ETH B1 | ETH B2 |
|---|---:|---:|---:|---:|
| ED60 | 589 | 390 | 137 | 62 |
| V5 | 739 | 535 | 147 | 57 |

925/1328 = 69,65% sunt pe simboluri care nu au sursa alternativă B1. Pentru traseul Pista B verificat, dacă managerul primește semnal pe aceste simboluri, B2 produce scor 0,125 și încredere 1/9, sub 0,55 indiferent de amplitudine. Nu includem automat ETH B2 în acest grup deoarece B1 poate gestiona și acea poziție. Numărătoarea este de poziții în brațe suprapuse, nu din 15.751 evaluări sau simboluri unice. Nu toate pozițiile primesc evaluări. În cele cinci ED60, cinci închideri nu au nici măcar observație D0. Pentru V5 aplicarea concluziei depinde de traseul de management descris, fără verificarea separată a fiecărei revizii istorice.

### E328 — De ce două ramuri nu sunt două soluții independente

În configurația Wave2 analizată, concluzia E15 se menține pentru baza nenegativă și transformări care păstrează semnul. Un reziduu negativ necesită opoziție suficientă. Dacă sunt îndeplinite cele două bare cerute de degradare, inversarea are deja prioritate. Pe ETHUSD, B1 poate trece pragul. Pentru gap standardizat = |zL| − direcție × zF, scor = gap/(4√2). Gap 6 și 7 dau 51,47% și 55,31%, iar 22 și 23 dau 79,55% și 80,26%. Sunt controale algebrice, nu frecvențe. Nu avem simultan direcția, gap, vârsta poziției și selecția managementului pentru fiecare evaluare. Nu deduceți că pragul trebuie micșorat.

### E329 — Costul efectiv cerut de regula de rotație

Program.cs L525–537,2697–2701,2847–2870 și CleanSlateActivePositionManager L205–261. Pentru G prognoză brută la minim, C cost estimat complet al candidatului, F cost de închidere al poziției vechi, R avantaj rezidual, toate în EUR, avantajul calculat este G−2C−F−R. Trebuie simultan G > R+F+2C+0,15 și G ≥ R+3F+4C. În plus avantajul în bps trebuie să depășească 8 și poziția să aibă minimum 3 bare. Coeficientul 4 exprimă efectul cumulat al formulei și marjei de prudență, nu patru comisioane debitate. Dacă poziția a ajuns la rotație pe traseul de la E328, R este nenegativ.

Exemple sintetice Python cu aritmetică decimală, candidat de alt simbol, marjă suficientă, risc cerut 21, risc eliberabil 15, noționale 1000, cost intrare jumătate din C. G=2, C=0,2, F=0,1, R=0,2 și risc liber 18 trec testele de rotație izolate. La risc liber 22 nu e necesară eliberarea, la 5 nu ajunge. La C=0,4 eșuează numai pragul multiplu în această probă. G=1,05 și C=0,05 trec EUR dar dau 6,75 bps. Acoperirea logică a ramurii nu certifică admiterea ulterioară sau accesibilitatea empirică.

### E330 — Efectul noționalului minim

B2, numai când stopul solicitat înainte de plafonare este ≤2,5%, predicția brută fracțională ≤0,025 × 0,25 / 1,35 = 1/216. Pentru noționalul minim N, G ≤ N/216. Cu R,F,C nenegative, N ≤ 32,40 EUR face imposibilă trecerea pragului strict de 0,15 EUR chiar dacă toate trei sunt zero. Fotografia ED60 V2 la începutul tranzacționării pentru ETHUSD, N=24,481 EUR, dă plafon 0,11334 EUR și ar cere peste 61,27 bps doar pentru pragul fix, față de maximul condiționat de 46,30 bps. Exemplul privește ETH ca alternativă B2, nu ca poziție de închis. Nu extindeți la B1, alte noționale sau la semnalele cu stop solicitat peste plafon, unde predicția nu este automat tăiată. Nu este dovada unui refuz istoric. N se schimbă cu prețul și conversia.

### E331 — Verificarea pentru reluare

Înaintea oricărei calibrări suplimentare, înregistrați pentru fiecare poziție și ceas câte semnale contrare au fost emise, selectate, peste prag și eligibile după vârstă. Separați preempția Pista A, reziduul înainte și după actualizare și primul motiv de ieșire. Pentru fiecare pereche poziție–alternativă raportați N, stop solicitat și aplicat, G,C,F,R, diferențele față de fiecare prag, fezabilitatea cu și fără eliberare și execuția efectivă a țintei. Separați cazul în care prețul minimului împiedică rotația dar un volum mai mare ar fi legal, fără a mări volumul pentru a trece un prag. Verificați ulterior în observator pasiv dacă un semnal contrar are valoare predictivă pentru continuarea NET a poziției, condiționat de cost, orizont rezidual și volum. Semnal slab sau absent nu justifică automat CLOSE. Rămân intacte protecțiile, universul, OOS și suspendarea executivă.

---

## Ediția 89 — E322–E326 | 28 decembrie 2026

Continuare ed. 88 blob 6f6eafb24b55e5282e06a83cc2f70bab288cb3e3. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00 și V5 Dev 51993046785, cinci brațe selectate din fiecare, aceleași ca E276. Zece rezumate SHA256 verificate, probe MXM_Ed89_probe.zip. UNDEMONSTRATED. Fără intervenții executive.

### E322 — Realocare observată versus management curent

Extindere E57–59. În cele zece brațe, 15.751 evaluări ale CleanSlateActivePositionManager (APM), 0 decizii de rotație și 0 decizii CLOSE ale acestui manager. Există totuși 480 închideri active executate, toate identificate în evidența de ieșiri cu PISTAA_NO_PROGRESS_TIME_STOP. Program.cs ED60 și main, ApplyPistaA precede APM, o acțiune Pista A sare evaluarea APM. Contorul de execuții include acțiuni din ambele surse. Toate cele zece identități Pista A evaluări = APM evaluări + Pista A reduceri decise + Pista A închideri decise sunt verificate. Sumele descriu rapoarte cu perioade suprapuse, nu observații independente. Nu se poate deduce că au existat oportunități de rotație avantajoase.

### E323 — Unde se pierd acțiunile între decizie și execuție

| Grup | Închideri Pista A decise / executate | Reduceri Pista A | Reduceri APM | Total decise / executate |
|---|---:|---:|---:|---:|
| ED60 | 273 / 257 | 20 / 19 | 253 / 231 | 546 / 507 |
| V5 | 236 / 223 | 13 / 13 | 232 / 212 | 481 / 448 |

În fiecare raport pendingCloseRegistered = pendingCloseExecuted = execuții pe motive, zero superseded. Din 1027 decizii, 955 înregistrate și executate. Diferența de 72 se descompune în 29 închideri, 42 reduceri APM și o reducere Pista A. Evenimente, nu poziții distincte sau pierderi. Program.cs ED60 L2032–39,3330–52 și main L2033–40,3331–53 limitează căutarea la prima bară M5 cu deschidere în [decizie, decizie + 1h). Prima cotație invalidă nu determină căutarea următoarei în aceeași funcție. Absența poziției sau volum nevalid pot de asemenea împiedica înregistrarea. Agregatele nu certifică motivul individual.

### E324 — O reducere decisă poate consuma singura ocazie de executare

ED60_V2_C1off are 4 decizii Pista A de reducere și 3 execuții PISTAA_PARTIAL_AT_BREAKEVEN. CausalAsymmetricExitPolicy.cs L163–216, blob b45775a0c807062e3e5d3b6b2055b6f562ce9b80 identic ED60/main. La prima armare, dacă grila permite, decizia marchează PartialTaken și BreakEvenArmed. ExpAbFlags.cs ED60 L243 și main L249 scrie NextState înainte de verificarea cotației M5. Marcarea la decizie este documentată în politica de reconstrucție. Riscul operațional este că o reducere neînregistrată nu se mai declanșează prin aceeași regulă pe poziția rămasă, deoarece armedNow nu reapare. Resetarea exclusivă a PartialTaken nu rezolvă cazul. Alt manager poate reduce ulterior. Nu este demonstrată o debitare fictivă sau eliberare prematură de capital.

Opt controale Python izolate LONG/SHORT, două volume minime, pas un minim, prag 1 D0, reducere 50%. Prima cotație validă produce o reducere. La absență, prima bară exact la +60 minute sau cotație inversată urmată de una validă, rămân două volume și marcajul activ, fără repetare la următoarea decizie validă. Transcriere parțială, fără simularea altor ieșiri sau execuție C#. Frecvența reală și efectul economic nu se deduc din controale.

### E325 — Disponibilitatea capitalului

Program.cs L3016–3018,3257,3323,3349–3351,1909–1924. Poziția continuă să consume marjă și risc în cartea deciziei până la fill. Această protecție trebuie menținută. Dacă o alternativă depinde de eliberarea resurselor, nu este garantat că va fi admisă la același ceas sau că va mai exista ulterior. Închiderea și deschiderea țintei necesită dovezi distincte. Un raport de execuție perfect între ordinele înregistrate și executate nu acoperă pierderile înaintea înregistrării.

### E326 — Test de predare

La reluare începeți cu cele patru decizii ED60_V2_C1off. Reconciliați ID poziție, ora și motivul deciziei, prima bară M5 disponibilă, motivul neînregistrării, volumul real, starea după, următoarea acțiune și închiderea finală. Distingeți intenție, ordin în așteptare, execuție, expirare și invalidare. Separați armarea protecției de confirmarea reducerii. Testați o reevaluare condiționată la prima decizie legală ulterioară numai dacă poziția și avantajul persistă, cu deduplicare și fără a relaxa stopul. Nicio reîncercare oarbă. Verificați în Dev restart/reconstrucție, ordine întârziate, stop înaintea execuției, degradarea prețului și două poziții ce urmăresc aceeași țintă. Păstrați varianta actuală dacă reevaluarea nu aduce valoare marginală după costuri și risc. Nu acordați prioritate economică unui singur caz înainte de măsurarea tuturor diferențelor. Fără OOS sau ordine externe.

---

## Ediția 88 — E317–E321 | 28 decembrie 2026

Continuare ed. 87 blob 736cb6e5ed08a7272222a42a0a9cb70734e51044. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22 reverificat. Arhiva E249 / E246, Calibrated 030ae7d002fbcce72d7acf1923bf9ec065624903, altă arhitectură decât Wave2 actual. Patru intrări SHA256, 392 ID unice, volume și sume NET reconciliate cu închiderile. Probe MXM_Ed88_probe.zip. UNDEMONSTRATED.

### E317 — Ce oportunități pot fi comparate la aceeași origine?

338 momente OriginAt distincte, 287 cu un singur ciclu executat și 51 cu mai multe (48 perechi și 3 triplete). Simboluri distincte, ultima deschidere precede prima închidere în fiecare grup. Nu presupunem fill simultan sau că toate propunerile au fost executate. 105 cicluri cu origine comună +23,07919 EUR pe 12 zile UTC de origine, 287 cu origine unică −87,97898 pe 25 zile, total −64,89979. Cele 105 includ 101 FX și 4 XAUUSD. Un singur ciclu la origine nu înseamnă portofoliu gol. Selecția după execuție nu este filtru cauzal.

### E318 — Control pe simbol, sens și zi

EURUSD, GBPUSD și EURJPY, 32 combinații simbol × sens × zi cu ambele tipuri pe 11 zile. 94 cicluri la origine comună +20,60217 EUR și 114 la origine unică −59,84005 EUR. Diferența între mediile NET/R pe combinație, apoi mediana diferențelor, +0,00429 R, 18/32 pozitive. R=InitialRiskEur. După eliminarea retrospectivă a ciclurilor cu incident de sursă E249 și refacerea perechilor, mediana −0,01605 R, 12/28 pozitive. Grupurile mici, dependența temporală și schimbarea de semn împiedică o regulă bazată pe numărul de semnale. Eliminarea folosește informație ulterioară.

### E319 — Cât discriminează scorul între oportunități contemporane?

Doar 19 din cele 51 grupuri au model la fill complet pentru fiecare membru, toate FX, 40 cicluri, 8 zile. Pe 23 de perechi fără egalități, L/R cu L=LowerMeanEur concordă de 10 ori cu NET/R, 11 cu BRUT/R și 12 cu NET în EUR. L simplu concordă de 9 ori cu NET EUR. Fără incidente în întregul grup, 6/15 pentru L/R versus NET/R. Estimarea la fill nu era obligatoriu disponibilă la clasament. Cele 6 perechi cu L/R la cerere E246 provin din aceeași zi, ordinea se păstrează la fill și concordă 3/6 cu NET/R. Comparație descriptivă între executate. Acesta nu este scorul actual al PortfolioCandidateRanker.

### E320 — Resurse și diferență economică

Comparăm contabil maximul și minimul L/R din fiecare grup, fără a reface traiectoria. Maximul are R inițial mai mare în 16/19 grupuri. NET însumat +2,14182 vs +0,36063 EUR. Diferența +1,78119 EUR variază de la −0,70828 la +3,67371 la omiterea succesivă a câte unei zile. Expunere aproximată prin Σ R inițial × fracția de volum închisă × ore până la acea închidere, 392,83887 vs 141,23367 EUR·h. Aceasta ignoră schimbările stopului, WCL, marja și compensările. Nu reprezintă capital blocat efectiv. Cele două totaluri provin din același portofoliu, fără estimare a câștigului pierdut.

### E321 — Cum se măsoară deplasarea reală

În Wave2, PortfolioCandidateRanker L215–257 și Program L3101–3140,3224–3327, distingeți direcția deja deschisă de rezervarea de direcție în clasament, apoi de expunerea pending după admitere. Mecanism deja semnalat anterior. La reluare jurnalizați aceeași fotografie înainte și după fiecare rezervare, inclusiv direcția, ID, familia, volumul final, marja și toate limitele. Identificați separat un refuz care apare doar după rezervare, o direcție blocată de un candidat ulterior respins și o alternativă imposibilă chiar pe cartea inițială. Pentru primele două cazuri comparați în Dev alegerea originală, alternativa legală și WAIT din aceeași stare, la reper final comun, cu toate realocările. Raportați frecvența, NET marginal, DD, HARD21, luni, durata și integrala marjei și WCL efective. Nu împărțiți automat scorul la durata realizată, necunoscută la intrare. Nu cumulați experimente suprapuse. Nicio restrângere de univers, reactivare sau modificare executivă.

---

## Ediția 87 — E312–E316 | 28 decembrie 2026

Continuare ed. 86 blob e8a0b2f3d55e8d3cb63bc78894825a5357837813. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00, 31 octombrie 2024 inclusiv – 1 octombrie 2025 exclusiv. Cinci rezumate SHA256 verificate, fiecare total reconciliat cu BRUT, costuri, swap și NET. Probe MXM_Ed87_probe.zip. UNDEMONSTRATED.

### E312 — Ce poate măsura fiecare canal

Program.cs Wave2 main L1784–1801,2592–2606,2819–2824,3084–3101,3224–3227. Shadow urmărește semnalul de la mid la orizont cu costuri estimate. În traseul standard fără R1 calibratorul învață BRUT bps la ieșirea finală, adaptorul primește inclusiv NET bps și observații simulate. PortfolioCandidateRanker ordonează după NET anticipat pe WCL marginal, estimat înaintea calibrării finale. Riscul marginal este prezent. Câștigul marginal al portofoliului ar necesita diferența de rezultat între două traiectorii incluzând realocările. Nu este ținta observată în aceste actualizări. Predicția brută rămâne legitimă când costurile se deduc separat, o înlocuire directă cu NET ar risca deducere dublă.

### E313 — Același diagnostic Shadow, rezultat economic de semn opus

ED60 B C1off (Standard) și V2 C1off (AdverseOnly) au obiectele shadowReplay și expAb.shadowByClass.shadow identice câmp cu câmp. 1361 episoade maturizate, media −14,576644 bps, proporția pozitivă 45,5547%. Rezumatele egale nu dovedesc identitatea fiecărui episod. Poziții 95 → 90, NET +14,08639 → −1,78898 EUR. Diferența −15,87537 rezultă din BRUT −16,10943, economie de costuri +0,17079 și diferență swap +0,06328. DD maxim 7,276% → 9,461%. În C1 activ media Shadow se înrăutățește de la −6,60902 la −7,84695 bps, în timp ce NET crește +2,74732 EUR. Shadow singur nu poate selecta corect între aceste variante de management.

### E314 — Localizarea inversărilor de semn

31 grupuri braț × clasă × familie/timeframe cu poziții în cele cinci rezumate, număr episoade real reconciliat cu ieșirile integrale. 0/31 inversări între semnul mediei NET bps din shadowByClass.real și NET în EUR al tranșelor terminale. 12/31 între NET terminal și NET incluzând reducerile, toate din negativ în pozitiv, crypto B1 5, energie B2 4, acțiuni B2 3. Astfel 12 din cele 16 grupuri pozitive în EUR au media real bps terminală negativă. Separat, 3/31 inversări între BRUT și NET incluzând toate tranșele. Grupurile se suprapun între brațe. Este diagnostic agregat, fără inferență pe poziții individuale, fără dovadă de demotare efectivă sau de câștig dacă se schimbă învățarea. Extinde E276–278.

### E315 — Diferența dintre efectele observate ale schimbării Standard → AdverseOnly

| NET EUR | C1 oprit | C1 activ | Diferența variațiilor |
|---|---:|---:|---:|
| Portofoliu | −15,87537 | +2,74732 | +18,62269 |
| Tranșe parțiale | −6,23905 | +3,61383 | +9,85287 |
| Tranșe finale | −9,63632 | −0,86651 | +8,76981 |
| Acțiuni | −16,31587 | +3,09255 | +19,40841 |
| Crypto și FX împreună | +3,25771 | +0,13367 | −3,12405 |

Rândurile pe tranșe și pe clase sunt descompuneri diferite ale acelorași bani. Cu C1 activ, clasamentul după NET terminal este invers față de NET complet. Acțiunile AAPL.US și AMD.US explică aritmetic +8,65935 și +10,74906 EUR din interacțiune. Restul însumat −0,78573 EUR. Fără a recalcula portofoliul, datele nu susțin transferul automat al avantajului V2 spre universul prioritar. Crypto executat aici doar ETHUSD, FX absent cu C1 oprit, aur fără execuții. Atribuire contabilă, fără eliminare de instrumente și fără pretenție de efect cauzal izolat.

### E316 — Verificarea înaintea schimbării obiectivului de învățare

La reluare, păstrați traseul curent drept control. Reconciliați după ID și în aceeași monedă toate tranșele, costurile și conversiile. La închiderea integrală calculați separat BRUT și NET pe noționalul inițial și NET EUR pe riscul rezervat. Comparați în observatori pasivi, pe aceeași populație, ținta terminală și cea integrală, cu același regim de atribuire și aceeași maturizare. Urmăriți exact ce scoruri, admiteri și demotări s-ar inversa, apoi următoarele rezultate executabile. Verificați ce acoperă deja R1 înainte de orice experiment, fără repetarea sau activarea lui automată. Dacă semnul agregat diferă dar deciziile nu se schimbă, nu atribuiți stagnarea acestei diferențe.

Pentru câștig marginal comparați la același moment două continuări Dev din stare comună, alegerea curentă și următoarea alternativă legală sau WAIT. Păstrați aceeași informație disponibilă la decizie, portofoliu comun, capital inițial 300 EUR, protecții identice. Urmăriți valoarea până la un reper comun prestabilit, inclusiv pozițiile deschise, realocările, DD, HARD21, luni și costuri. Nu însumați diferențe suprapuse, nu folosiți viitorul pentru ordonarea inițială. Fără OOS, ordine, reactivare Grok sau modificări executive.

---

## Ediția 86 — E307–E311 | 28 decembrie 2026

Continuare ed. 85 blob 8d3bcce569232070adafa31a75fb571d7e4ff4f6. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00, cinci rezumate SHA256 verificate. Probe MXM_Ed86_probe.zip. UNDEMONSTRATED. Audit static și simulări independente, fără activare D2 sau alte intervenții executive.

### E307 — Ce ar putea observa D2 pe fluxul fix din E305

RealizableRejectedCandidateObserver.cs L62,100–113 acceptă numai REJECT_NO_NET_EDGE. RemediationD2Flags.cs L36–69 cere fezabilitate la minim, apoi elimină inclusiv suprapuneri după simbol, direcție și orizont prin observator. MinimumLotFeasibility.cs L50–72 testează WCL, factor și marjă. Program.cs L3309–3319 trece peste înregistrare la refuz XIXA. Aprilie–septembrie 2025 FX B2, număr maxim eligibil după motiv / evaluări, condiționat de reconstrucția ed. 85.

| Braț | 5 observații | 6 observații | ≥13 observații |
|---|---:|---:|---:|
| V2 | 0/12 | 10/141 | 369/369 |
| B C1on | 0/13 | 10/141 | 372/372 |
| V4G | 0/13 | 9/138 | 237/362 |

În V2, 369/379 = 97,36% din eligibilitatea inițială se concentrează în singurul grup care primea deja actualizări. Grupurile fără actualizări au împreună doar 10/153. Distribuția după fezabilitate, deduplicare și maturizare rămâne necunoscută. D2 activ schimbă deciziile viitoare, deci cifrele nu descriu rularea D2 și nu explică singure rezultatul ei.

### E308 — Acoperire diferită pe piețe

Pe același interval crypto B1 și B2 sunt eligibile după motiv respectiv 261/282 și 65/75 în V2, 266/286 și 54/71 în B C1on, 91/126 și 5/25 în V4G. Zero evaluări metal B2 la alocator în toate cinci rezumatele. D2 nu poate furniza experiență pentru ce se oprește anterior. Pentru aur începeți cu motivul din amonte. Pentru crypto extins raportați acoperirea individual, fără transferul acestor rate către alte instrumente.

### E309 — Prețul atribuit unei oportunități refuzate poate inversa rezultatul

RemediationD2Flags L55–56 fixează intrarea la bid/ask de închidere H1. EXP-S1 primește și el BidC/AskC la Stage L3045. Intrarea Wave2 admisă folosește următoarea deschidere M5 executabilă, poate fi anulată și ancorează stopul la fill, Program L3353–3396. D2 are stop/gap sau orizont pe H1. GrossMidBps merge la calibrator, ExecutableBps este separat și nu este NET complet. Aceste diferențe nu demonstrează acces la viitor.

10 controale sintetice LONG/SHORT în Python, cu același moment final ipotetic, fără gestiune activă, spread 2 tickuri, stop 20, rezervă 1. LONG mid inițial 10000, următorul mid 10006, mid final 10004. D2 brut +4 bps, raportat la intrarea următoare −1,999 bps. La următorul mid 9994 și final 9998 sensul erorii se inversează. Cu 10006, minim bid 9985 și final 10008, stopurile 9981 și 9987 dau supraviețuire, respectiv stop. Rezultate simetrice de semn în SHORT și egalitate la controalele fără salt. Izolare a mecanicii intrării, nu replay nativ, frecvență empirică sau estimare de profit.

### E310 — Cât de repede pot domina observațiile simulate

CausalOnlineEdgeCalibrator L152–161 actualizează aceleași sume cu lambda 0,96 în Wave2. D2 folosește regimul deciziei, închiderile pozițiilor folosesc regimul recalculat. După n=14 observații inițiale și k noi consecutive D2 în aceeași celulă, fără alte observații, fracția ponderii eșantionului atribuită D2 este (1−0,96^k)/(1−0,96^(14+k)). Pentru k=10,17,30 rezultă 53,66%, 69,71%, 84,66%. Este pondere în statisticile de eșantion, nu procent din predicția finală. Numerele sunt sensibilități, nu volume observate. Nu combinați fără validare semnale simulate și rezultate executate.

### E311 — Test minim înaintea oricărei activări

Păstrați D2 OFF. Folosiți infrastructura pasivă S1 și motivul final. Mai întâi reproduceți pe poziții admise, cu ID, următoarea cotație M5, anulări, volum, stop, reduceri, ieșiri, costuri, conversie și NET pe întreg ciclul. Reconciliați fiecare diferență cu ledgerul, inclusiv geometria stopului și timpul maturizării. Separați prețul de intrare de politica de ieșire prin comparații pereche, schimbând întâi numai intrarea, apoi și managementul. Pentru refuzați, distingeți imposibilitatea de finanțare, refuzul de predicție, dimensionarea și protecțiile finale. Păstrați motivele multiple și suprapunerile. Fără cotație validă marcați neevaluabil. Un rezultat virtual individual nu intră în capital sau în HARD21.

Țineți separat un calibrator observator, fără influență asupra deciziilor. Comparați pe date Dev ulterioare fiecărei maturizări, cu aceleași oportunități și erori grupate pe perioade, inclusiv pierderile evitate. Dacă observatorul nu reproduce rezultatele admise sau nu îmbunătățește predicția ulterioară, opriți promovarea. Doar replay pereche cu portofoliu unic poate măsura contribuția marginală după concurență, NET, DD, luni și HARD21. Fără OOS, ordine de explorare, relaxări sau restrângeri de univers.

---

## Ediția 85 — E302–E306 | 27 decembrie 2026

Continuare ed. 84 blob caeb45c2c58fb0cb380e441ae9d47e7acbfab81e. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. CausalOnlineEdgeCalibrator.cs identic în ambele revizii, blob ea5ac9dd08629e7abaa20a23e7fec52028bf7513. Program.cs Wave2 diferă, traseul citit separat. 5 rezumate verificate SHA256, 3 cu FX B2. Probe MXM_Ed85_probe.zip. UNDEMONSTRATED.

### E302 — Reconstrucția stării din ponderile raportate

E257 demonstrase blocajul sintetic. Aici testăm pe ED60. Unitatea este evaluarea FX B2 H24 ajunsă la alocator. Pentru n actualizări ale unei celule de volatilitate, p(n)=min(1,(1−0,96^n)/0,4). Pentru n=5,6,≥13 rezultă 0,461568256, 0,54310552576 și 1. În fiecare lună fără ieșiri integrale FX B2, enumerăm toate tripletele neordonate de numere de actualizări cu suma egală cu închiderile anterioare. Pentru fiecare rând de N evaluări căutăm toate soluțiile întregi nenegative la Σk=N, Σk·p(n)=N·meanWarmupWeight. Soluție unică până la permutare în toate cele 12 luni-braț fără închideri, identică la toleranțe absolute 1e−8 și 1e−5 pe sumă. Nu identificăm etichetele Low/Mid/High.

Premise necesare: inițializare goală, o actualizare pe poziție închisă integral, aceeași cheie clasă/familie/timeframe, trei regimuri, fără aport shadow direct. Verificări globale calibratorTotalObserved = intrări, zero observații viitoare ignorate, zero shadow acceptate direct, lanț ID închis. Nu avem jurnalul individual. Shadow alimentează alte mecanisme. Tripletele nu se deduc numai din p=1, ci și din numărul anterior de închideri.

### E303 — Două celule fără actualizare timp de șase luni

Aprilie, mai, iulie, septembrie 2025 în V2 au respectiv (5,6,14), (5,6,14), (5,6,15), (5,6,16). În B C1on ultima componentă este 15,15,16,17 și în V4G 16,16,17,18. Fiecare braț are o singură închidere FX B2 în iunie și una în august. Numerele nu pot scădea, deci ambele actualizări merg în celula cu cele mai multe observații. Ponderile rămân constante inclusiv în lunile cu actualizări datorită plafonării la 1. Aceasta permite inversia pe întreaga perioadă. Pondere constantă nu implică estimare constantă.

### E304 — Evaluări aprilie–septembrie 2025, înaintea testelor finale XIXA

| Braț / actualizări | Evaluări | NO_NET_EDGE | FRONTIER | Acceptări alocator |
|---|---:|---:|---:|---:|
| V2 / 5 | 12 | 0 | 6 | 6 |
| V2 / 6 | 141 | 10 | 128 | 3 |
| V2 / 14→16 | 369 | 369 | 0 | 0 |
| B C1on / 5 | 13 | 0 | 8 | 5 |
| B C1on / 6 | 141 | 10 | 131 | 0 |
| B C1on / 15→17 | 372 | 372 | 0 | 0 |
| V4G / 5 | 13 | 0 | 6 | 7 |
| V4G / 6 | 138 | 9 | 100 | 29 |
| V4G / 16→18 | 362 | 237 | 125 | 0 |

Cele trei brațe folosesc date comune. În V2, 369/522 evaluări provin dintr-o singură celulă care nu trece testul de avantaj net. Cauza mecanică raportată pentru toate rândurile V2 NO_NET_EDGE din interval este EDGE_CALIBRATOR_SHRINK. În iulie 53/53 din celula respectivă, predicție brută medie 8,043 bps, cost mediu 2,250 bps, brut final mediu zero cu trust 1. Cum estimările sunt nenegative, fiecare este zero la precizia raportată. Nu reprezintă profit ratat. V4G arată cum se poate muta blocajul la dimensionare.

### E305 — Ce parte a ipotezei rezistă

Lipsa actualizărilor în două celule active este compatibilă cu selecția endogenă. În a treia, ipoteza simplă zero acceptări implică zero actualizări este contrazisă de reconstrucție. În Wave2 se interoghează regimul deciziei și se creditează regimul recalculat la ieșire. Rezultatul sugerează transfer între regimuri. Nu putem atribui tranzacțiile fără ID și controlul pozițiilor preexistente. Nu este demonstrat că pierderile inițiale au cauzat blocarea, că refuzații erau profitabili sau că mai multe actualizări ar îmbunătăți NET. Peste trei sferturi din evaluările celulei cu 6 observații din V2 sunt blocate la frontieră, deci simpla schimbare a calibratorului poate fi insuficientă.

### E306 — Test decisiv la reluare

Reconstituiți matricea 3×3 regim decizie → regim actualizare după ID, separat pe braț. Verificați proveniența celor două actualizări din iunie și august, pozițiile anterioare lunii aprilie, numărul real al observațiilor, familia, timeframe, p, panta, media și penalizarea. Invalidați reconstrucția dacă jurnalul diferă. În paralel, un calibrator observator primește exact aceleași rezultate realizate la aceeași maturizare, cu cheia deciziei păstrată. Comparați pe aceiași candidați viitori eroarea față de brutul realizabil, trecerea costului, frontierei și XIXA. Includeți refuzații maturizați prin simulare executabilă separată, fără a-i folosi ca rezultate reale de antrenament. Dacă blocarea persistă sau refuzații rămân negativi, nu atribuiți stagnarea transferului. Numai apoi replay pereche Dev cu portofoliu unic, NET, DD, HARD21, luni, costuri și contribuție marginală. Nicio relaxare, reactivare D2/R1, restrângere de univers sau acces OOS. Fără intervenție executivă.

---

## Ediția 84 — E297–E301 | 27 decembrie 2026

Continuare ed. 83 blob 6dc06de22db3be3dce8726b35ae7b07c5563e8f2. Main reverificat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 Dev 51965779554, rev 34261d40b3d9117d8685253b24943560949aef00, până la 1 octombrie 2025 exclusiv. Cinci rezumate SHA256 verificate, comparație pe cele trei brațe cu evaluări FX. Rezultate istorice, UNDEMONSTRATED. Arhivă MXM_Ed84_probe.zip.

### E297 — Două admiteri diferite

În Program.cs L3266 admiterea alocatorului este consemnată înainte de reverificarea riscului și testul economic la volumul ales. ExpEd60Forensic.cs L85,219–223,293–295 separă luna deciziei UTC de luna ieșirii. Reconciliere pe 36 luni-braț, fără erori raportate de instrumentare. În fiecare lună acceptările alocatorului minus deciziile finale de admitere coincid numeric cu cele trei motive XIXA însumate. Rezultatul este specific acestor date.

| Braț | Acceptări alocator | Refuzuri XIXA | Admitere finală | Poziții deschise |
|---|---:|---:|---:|---:|
| V2 | 325 | 181 | 144 | 141 |
| V4G | 342 | 220 | 122 | 119 |
| B C1on | 370 | 222 | 148 | 144 |

Diferența finală provine din cotații lipsă sau încrucișate. Totalurile includ toate clasele. În V4G cele 17 acceptări suplimentare față de V2 coexistă cu 22 poziții mai puține.

### E298 — Unde se opresc evaluările FX B2

| Braț | Evaluate | NO_NET_EDGE | FRONTIER | Alte limite alocator | Acceptate intermediar | Închideri integrale |
|---|---:|---:|---:|---:|---:|---:|
| V2 | 852 | 505 | 259 | 14 | 74 | 27 |
| V4G | 842 | 360 | 349 | 16 | 117 | 29 |
| B C1on | 862 | 512 | 264 | 13 | 73 | 28 |

V2 259/347 și V4G 349/482 cu estimare netă pozitivă oprite la frontieră. În V2, medii ponderate pe evaluare, bps brut inițial / brut final estimat / cost estimat pentru frontieră 9,763 / 4,152 / 2,274 față de 8,148 / 5,568 / 2,001 pentru acceptări. Ordinea mediilor se inversează înainte de deducerea costului. Nu identifică individual efectul calibrării sau profitul refuzaților. Crypto B1 V2 430/493 fără avantaj net estimat și 9 la frontieră. Crypto B2 V2 79/121 și 9. Metal fără rând la acest nivel, vezi E266–270. Nu extrapolați la catalogul extins.

### E299 — Diferența economică se localizează în timp

Mai–septembrie 2025 FX B2, V2 → V4G, 447 → 438 evaluări, 349 → 236 fără avantaj, 89 → 166 la frontieră, 9 → 36 acceptări intermediare. În ambele brațe ieșirile în aceste luni sunt două EURUSD, iunie −3,482013 EUR și august +3,374443 EUR, total −0,107570 EUR. Identitatea pozițiilor nu se certifică din agregate. Pe fereastra completă NET FX B2 +50,65555 → +64,35876 EUR, incluzând reducerile. Întreaga diferență de +13,70321 EUR este în ieșiri anterioare lunii mai. Pe simbol EURJPY +11,14236, GBPUSD +6,91506, USDJPY −4,35420, EURUSD zero, cu rotunjiri. Brațe diferite inclusiv prin geometria stopului și traseul portofoliului. Nu atribuiți diferența unui singur mecanism.

### E300 — Limită inferioară pentru blocajul ulterior în V4G

August și septembrie 2025, FX B2, 16+17=33 acceptări la alocator. Toate 33 în regim breaker. Cel mult una putea produce o poziție deschisă, fiind o singură închidere integrală FX B2 în acest interval terminal și lanțul ID închis complet. Chiar atribuind aici toate cele trei execuții ratate din întregul braț și singurul alt refuz XIXA din cele două luni, cel puțin 33−1−3−1=28 din 33 au fost oprite la REJECT_BREAKER_MIN_VOLUME_XIXA_HURDLE. Control separat din volumele lunare ale tuturor claselor, 26 și 36 astfel de refuzuri din 32 și 44 acceptări, dă limita mai slabă 10+9. Inferență condiționată de clasificarea consecventă familie/clasă și contabilizarea deciziilor. Nu este număr exact sau dovadă de câștig ratat.

### E301 — Prioritate pentru echipa executivă la reluare

Verificați întâi cele 33 cazuri prin identificatori decizie → alocator → motiv final → fill → toate ieșirile, folosind legitim în mediul autorizat exp_ed60_allocator și exp_ed60_positions sigilate. Dacă lipsește legătura, raportați acoperirea și completați prin instrumentare pasivă Dev. Falsificator pentru E300 sub 28 refuzuri specifice după reconciliere completă. Comparați la minimul legal estimările brute, sigma, costul recotat, WCL, marja și deficitul față de fiecare protecție. Măsurați și refuzații pierzători, cu aceeași politică de ieșire și preț executabil. Valoarea marginală în EUR cere replay pereche cu capital comun, inclusiv oportunități dislocate. Fără modificarea protecțiilor, selecție retrospectivă de simboluri sau acces OOS. Fără intervenție executivă.

---

## Ediția 83 — E292–E296 | 27 decembrie 2026

Continuare ed. 82 blob 814bd9f99e781d447a9fa8de682c2b2037d6c85d. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Două investigații distincte. Arhiva E249 Calibrated 030ae7d002fbcce72d7acf1923bf9ec065624903 pentru ordonare istorică și cod Wave2 actual pentru fezabilitate. Fără echivalarea arhitecturilor. UNDEMONSTRATED.

### E292 — Cât distinge estimarea conservatoare între intrările istorice?

392 ID unice reconciliate între results.json și cy2.json pe NET și InitialRiskEur R pozitiv. R este riscul inițial rezervat, nu pierderea realizată. Disponibilitate model la fill pe 115, dintre care 113 FX pe 17 date UTC de origine, un XAUUSD și un ETHUSD. Pentru același simbol și sens între date distincte comparăm ordinea LowerMeanEur/R cu ordinea NET/R. Concordanță 470/939 (50,05%), EURUSD 183/369, GBPUSD 199/390, EURJPY 88/180. Cu BRUT/R 479/939. Omiterea succesivă a unei date dă 48,24–51,66% NET. Perechi dependente, selecție pe acoperire și intrări executate. Fără test de semnificație, comparații simultane sau validare independentă. Nu rezultă că L este probabilitate sau că toate modelele sunt fără valoare.

### E293 — Sensibilitate la sursa monetară și la estimarea folosită

113 FX, BRUT −6,52381 EUR, costuri 16,55738, NET −23,08119. Excluderea retrospectivă a 31 terminale CURRENT_MONETARY_SOURCE_UNKNOWN lasă 82, NET −13,60365 și 253/481 concordante (52,60%). Excluderea ar folosi viitorul și rămâne diagnostic. Pe cele 939 de perechi raw/R din E249 are 517 concordante, T/R 489 și p 479. Alegerea câștigătorului retrospectiv ar introduce selecție suplimentară.

### E294 — Frontiera lotului minim, independent de plafonul pe factor

NativeContinuousRiskAllocator.cs L632–668 și Wave2 Program.cs L3168–70,3224–46. Pentru minimul m, G,C,S sunt m ori brutul calibrat, costul cotat și sigma monetară pe unitate din candidat. Cu B=equity−0,72×peak pozitiv, S>0, frontiera cere G−C ≥ a S², a=ln(20)/(1,6 B). Echivalență algebrică în aritmetică reală pentru acest singur test. WCL global și pe factor, scor, marjă, pas și celelalte protecții rămân separate. Dacă cotația provine din alt volum, C poate diferi de costul efectiv la minim (E262).

Caz ilustrativ B2 conform CausalPistaBSignalEngine L237–258,351–361, numai dacă G=0,25 S după conversie, calibrare neutră și încredere unitară. C ≤ 0,25 S−a S². Maximul teoretic peste S>0 este 0,25²/(4a), la S=0,25/(2a). La peak 300 și equity 300/285/270 EUR rezultă respectiv 0,7010/0,5758/0,4506 EUR. La 300, peste S=11,216 EUR nici costul zero nu trece în acest scenariu. Nu sunt praguri universale sau măsurători ale respingerilor reale. Calibrarea și TrustMultiplier schimbă G. S nu este WCL. Nu optimiza orizontul după maximul parabolei.

### E295 — Referință cronologică fără prag căutat

Comparăm L/R la fill cu mediana aceluiași simbol și sens din date UTC de origine anterioare, închise strict înainte de originea curentă. 26 fără referință. Peste mediană 26, BRUT +1,38764 EUR, costuri 3,20536, NET −1,81773, media NET/R −0,003436. Restul 61, NET −21,38239, media −0,019149. Semnul comparației diferă pe subgrupe. EURUSD sens +1 peste mediană −3,37277 EUR față de +2,44859, GBPUSD sens +1 +0,93141 față de −13,73653. Compoziție inegală, unele referințe foarte scurte. Estimarea la fill trebuie verificată la momentul deciziei înaintea oricărei utilizări. Această separare descriptivă nu simulează capitalul eliberat sau tranzacțiile înlocuitoare. Nu introduce filtru pe mediană.

### E296 — Ce trebuie măsurat la reluare

Pentru fiecare candidat la același ceas, inclusiv refuzați, conservați identificatorul, prețul, conversia, termenii brokerului, G brut înainte și după calibrare, trust, S, C cotat și recotat la m, B, reziduul G−C−aS² și separat spațiul WCL global, pe factor și de marjă după minim. Marcați simultan toate limitele încălcate și primul refuz din cod. Reconciliere cu uFrontier/m și teste imediat sub, la și peste egalitate cu decimal. Dacă frontiera e negativă, rezervarea exclusivă de spațiu pe factor nu rezolvă acel candidat la stare fixă. Dacă trece, identificați restricția efectivă înainte de orice modificare. Evaluați ordonarea alternativelor simultan fezabile pe rezultate maturizate cu aceeași politică de ieșire, apoi efectul în portofoliul unic prin replay pereche Dev. Raportați separat lipsa datelor, inexistența semnalului și imposibilitatea lotului minim pentru întregul catalog crypto, aur și FX neexotic prioritar, păstrând sursele de confirmare. Fără eliminări după această probă, fără relaxări, fără acces OOS.

Probe Library MXM_Ed83_probe.zip. Nicio reactivare executivă.

---

## Ediția 82 — E287–E291 | 27 decembrie 2026

Continuare ed. 81 blob 9e97c0c4a71f85435684e795fadcff36d67a8fab. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Arhivă istorică E243, annual-donor-consolidation 030ae7d002fbcce72d7acf1923bf9ec065624903, cohortă Calibrated selectată prin acoperire. 59 fragmente money verificate SHA256 cu indexul, cohortă, rezultate și index reconciliate cu manifestul E243. Verificare cash terminal pe ID. Nu se transferă procente la ED60, strategie diferită. Fără intervenție executivă. UNDEMONSTRATED.

### E287 — Excursii monetare observate înaintea primei cereri

V = CashDelta la OPEN_FILL + FloatingLiquidationEur, fără deducere repetată, fără finanțare intermediară în ferestrele verificate. MARK la minut întreg UTC strict ulterior intrării și anterior primei cereri de închidere/reducere. 4221 marcaje, zero valori lipsă pe grila definită. 85 poziții (80 FX, 4 ETH, una aur), dintre care 5 fără minut interior. Din 80 observabile, 60 ating V>0, 74 V<0, 54 ambele. Nu sunt extreme tick și nu sunt execuții garantate. 28 dintre 47 cu NET terminal negativ din cele 80 au fost anterior pe plus. NET final cumulat al celor 28 −22,9375 EUR, nu cuantum recuperabil.

### E288 — Ordinea mișcărilor și riscul de a tăia câștigători

Dintre cele 54 cu ambele semne, 26 încheie pozitiv, 28 negativ. 20 din 26 câștigătoare au avut un marcaj negativ înaintea primului pozitiv, la fel 18 din 28 pierzătoare. Maximul observat precedă minimul în 8/26 câștigătoare și 22/28 pierzătoare (prima apariție). Ordinea extremelor este cunoscută retrospectiv. Nu constituie predictor. Nu există suport pentru stop la prima valoare negativă. Pentru candidat adaptiv, estimați excursia adversă până la progresul favorabil și riscul de inversare după progres, pe ferestre comparabile și numai cu informații maturizate. Controlul păstrează stopul inițial. Testați izolat modificarea protecției față de momentul activării, păstrând limitele de risc. Nicio distanță nouă validată aici.

### E289 — Frecvența și faza observației

| Grilă UTC | Poziții observabile | Cel puțin un V pozitiv | Pozitive în subgrupul comun de 42 |
|---|---:|---:|---:|
| M1 | 80 | 60 | 34 |
| M5 | 74 | 55 | 32 |
| M15 | 61 | 40 | 29 |
| M30 | 56 | 35 | 26 |
| H1 | 42 | 15 | 15 |

Dintre cele 60 cu marcaj pozitiv M1, H1 nu are observație în 26 și are observații exclusiv nepozitive în 19. M5 pierde 1 prin absență și 4 prin semn. Pe toate decalajele întregi ale grilei orare, 15–35 poziții cu pozitiv, mediană 25,5. Pentru M5 55–58, mediană 56. Sensibilitate descriptivă. Nu alegeți decalajul retrospectiv. În Cloud MxmCloud.cs blob 50906e3556b97a19cac1bdd388f65d295c9768c6 L183–192 OnTimer apelează ObserveNative iar OnBar apelează OnCleanSlateBar. Evenimentele depind de sosirea prețurilor (https://help.ctrader.com/ctrader-algo/documentation/cbots/cbot-bar-events/). Grilele ideale nu dovedesc paritatea Cloud.

### E290 — Persistență și continuare

După prima valoare strict pozitivă, 46 poziții au încă marcaj interior la +15 minute. În acest subgrup fix, 46/34/30/26 sunt pozitive la 0/1/5/15 minute. Semne instantanee, fără cerință de continuitate. Din cele 26 încă pozitive la +15, 17 încheie pozitiv. Din 20 nepozitive, 6 încheie pozitiv. Restul de 14 din 60 nu mai sunt observabile în fereastra definită. Prima cerere cenzurează analiza, iar procesul de ieșire influențează selecția. Fără concluzie de optimizare la 15 minute.

### E291 — Test recomandat după reluare

Reutilizați traseele ED60 autorizate. Prioritate instrumentării pasive M5 vs H1 pe aceleași ID-uri, păstrând decizia H1, aceleași intrări și fără ordine. Înregistrați separat timpul barei și al evenimentului disponibil, lichidarea pe bid/ask, costul ieșirii, minimul și maximul observat, durata și revenirea sub zero. Stare limitată pe poziție, nicio autoritate monetară paralelă. Validați paritatea Core–Replay–Cloud pe lipsă de tick, weekend, bare simultane, stop înainte de evaluare și poziții reduse. Numai după măsurarea persistenței pe execuții realiste comparați o politică distinctă cu controlul la același risc pe portofoliul comun. Monitorizați câștigătorii sacrificați, costul și HARD21. Nu restrângeți universul pe baza acestei cohorte. MXM_Ed82_probe.zip include script, rezultate, date și index. Rulare din folderul extras cu sha256sum -c INPUT_SHA256 și python verify.py. Fără backtest nou.

---

## Ediția 81 — E282–E286 | 27 decembrie 2026

Continuare ed. 80 a1d82f9521cdb111e3541fb0f760b8c5488791da. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Cod istoric ED60 rev 34261d40b3d9117d8685253b24943560949aef00, run 51965779554. Cinci rezumate verificate SHA256 cu manifestul, NET și număr de poziții reconciliate pe intervalele de intrare. Probe MXM_Ed81_probe.zip. UNDEMONSTRATED.

### E282 — Limita măsurării progresului

Program.cs L1938–1955,2400,2667–2673,2886–2899. Stopurile sunt verificate prin extreme M5 înainte de evaluarea H1. ExpAbFlags.cs L215–224 actualizează maximul favorabil la ApplyPistaA folosind BidC pentru LONG și AskC pentru SHORT. Când BarsHeld atinge orizontul, ExitDueMs este deja setat și managerul sare peste poziție înainte de actualizare. ExpEd60Forensic.cs L240–252,456–461 ia maximul între zero, observațiile managerului și mișcarea pozitivă realizată ponderată. În consecință MFE poate omite inclusiv ultima închidere H1. Eticheta globală MFE_INTRABAR_PEAK=true nu descrie această statistică.

Extindere E278–281. Contraexemplu Python de măsurare pe poziție supraviețuitoare, LONG și SHORT, H8 și H24. Intrare 100, progres zero la evaluările precedente, ultima închidere H1 +40 bps și ieșirea la următoarea deschidere −10 bps. Formula ED60 dă zero, includerea închiderii scadente dă 40 bps. Nu se presupune că poziția ar trebui menținută până acolo sau că ar putea captura maximul. În V2 niciuna dintre cele 57 de poziții sub 20 bps din E279 nu a terminat HORIZON. Omisiunea specifică scadenței nu explică pierderea lor de 97,28 EUR. Rămân de măsurat progresul intraorar și intervalele dinaintea stopului, cu ordine de evenimente verificată.

### E283 — Timpul de intrare și selecția instrumentelor

E128 reutilizat. L2032–2039,3371–3389 folosesc prima deschidere M5 la sau după decizie, strict sub o oră, apoi verifică validitatea cotației. Un fill la +55 minute ar putea acumula prima bară H1 după doar 5 minute. Nu există distribuția întârzierilor în aceste rezumate. Grupările de mai jos sunt după ora UTC a intrării efective, independent de momentul deciziei. Fereastra 12–20 aleasă exploratoriu după examinarea celor șase grupe, fără filtru operațional.

| Braț | Poziții în 12–20 | NET total interval | NET FX4 interval | NET alte simboluri interval | NET restul zilei |
|---|---:|---:|---:|---:|---:|
| V2 | 76 | 40,2570 | 40,3846 | −0,1276 | 3,5143 |
| V4G | 58 | 63,4047 | 58,4420 | 4,9626 | −9,2593 |
| B C1on | 86 | 44,0200 | 41,2278 | 2,7921 | −2,9959 |

În V2 numai 12 dintre cele 76 sunt FX4 (EURUSD, EURJPY, GBPUSD, USDJPY), USDJPY singur +27,90 EUR. Ferestre suprapuse, atribuție contabilă. Nu restrângeți orarul sau perechile.

### E284 — Raportul prognozei cu distanța de risc

CausalPistaBSignalEngine L237–258,351–361. În B2, D0 solicitat ca fracție de preț = 1,35 sigma sqrt(H), predicție brută în aceleași unități = 0,25 sigma sqrt(H). Raportul este 5,4 indiferent de H înainte de limitarea D0. Pentru sigma 0,001, H24 dă 12,25 bps prognoză și 66,14 bps distanță solicitată. Progresul 0,5 D0 și 1 D0 ar corespunde la 2,7 și 5,4 predicții în aceeași scară înaintea limitării și a diferențelor de execuție. Predicția de randament nu este maximul favorabil sau TP. Raportul nu este risc/recompensă realizat și nu justifică modificarea stopului. Estimați separat distribuțiile favorabilă și adversă la durată comparabilă.

### E285 — Decizii și ieșiri

V2 are 60 aplicări ale regulii temporale, cinci cu preț executabil advers și preț median favorabil sau plat. 58 ieșiri temporale executate. Nu se poate asocia fiecare decizie unui fill din agregate. Cele 43 tranșe temporale terminale B2 au −37,3376 EUR, cele 37 terminale B2 la orizont +109,1868 EUR. Condiționare retrospectivă puternică. Diferența nu estimează câștigul prin eliminarea regulii. StopFillBeyondStopEur V2 8,0880 EUR face parte din traseul prețului simulat, fără adăugare la NET.

### E286 — Pachet minim de verificare la reluare

Înaintea modificărilor de politică, instrumentați pasiv pe același ID timpul semnalului, fill-ului, primei evaluări, scadenței și ieșirii, maximul/minimul pe cotația executabilă la evaluările managerului, H1 complet până la ieșire și M5/tick. Nu includeți extrema după ieșire sau după stop. Dacă ordinea intrabar este necunoscută, prezentați limite, nu traiectorie inventată. Reconciliere pe cele 57 V2 și control pe câștigătorii E281. Separați efectele pe simbol și pe sesiune înaintea unui replay cu capital comun, costuri, DD și HARD21. Fără intervenție executivă sau activare Grok.

---

## Ediția 80 — E278–E281 | 27 decembrie 2026

Continuare ed. 79 blob acf47ab379a42d674718cff8d2d999df3a7cea24. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 run 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Extindere E253–254 și E276 prin descompunerea pe familie, motiv de ieșire și progres. Cele cinci native_summary verificate față de SHA256SUMS. Număr poziții, sume NET, reduceri între tabele și rest reconciliate. Dev suprapus, UNDEMONSTRATED.

### E278 — Reduceri parțiale pe familie

NET al tranșelor reduse, EUR, V2 → V4G. ETH B1 +9,4794 → +31,6043 (Δ +22,1249), B2 toate instrumentele +28,2355 → +12,1426 (Δ −16,0929). Total +37,7149 → +43,7469. Diferența agregată de +6,0320 ascunde deplasarea între familii. Restul pozițiilor care au avut reduceri, agregat pe toate familiile, rămâne pozitiv +2,1124 / +1,6542. Rezultatul terminal negativ al ansamblului B1 din E276 include și poziții fără reducere. Nu atribuiți automat pierderea B1 restului după reducere. Nu rezultă un beneficiu cauzal al închiderii parțiale sau integrale.

### E279 — Două populații diferite

MFE în ExpEd60Forensic.cs L239–276 ia maximul între zero, progresul la închideri executabile H1 și mișcarea pozitivă realizată ponderată pe volume. Nu este maxim intrabar. Rezultatul executabil ≤0 este pe preț, iar sumele de mai jos sunt NET în EUR pe cicluri întregi. Grupuri disjuncte.

| Braț | MFE sub 20 bps | Din acest grup cu ieșire STOP | MFE ≥20 bps și mișcare realizată ≤0 |
|---|---:|---:|---:|
| V2 | 57 / −97,2757 | 22 / −62,1314 | 31 / −19,0820 |
| V4G | 56 / −108,3983 | 21 / −66,9041 | 21 / −13,1767 |
| B C1on | 63 / −98,4229 | 26 / −70,0403 | 21 / −17,3279 |

În V2, alte 34 poziții sub prag închise temporal −36,6242, una FLOOR_GUARD +1,4799. Cele 31 din ultima coloană includ 20 time-stop −6,8186, 6 HORIZON −2,8213, 5 STOP sau STOP_GAP −9,4421. Sumele nu sunt profit recuperabil. Un stop timpuriu poate limita chiar MFE observat.

### E280 — Distanța inițială D0

În V2, MFE sub 0,25 D0 are 64 poziții −93,1705, între 0,25 și 0,5 are 23 la −12,2208, între 0,5 și 1 are 21 la +17,7412, cel puțin 1 are 33 la +131,4215. Clasificarea se suprapune cu E279. Nu însumați pierderile între tabele. Politica Track A (CausalAsymmetricExitPolicy.cs L31–36,160–205) folosește deja progresul raportat la D0 pentru protecție și ieșire temporală. Relația observată este parțial impusă de regula de ieșire și de includerea rezultatului în MFE. Nu dovedește stop excesiv și nu autorizează praguri retrospective. Costul separat pe aceste grupe necesită legătura ID cu datele detaliate.

### E281 — Protejarea contribuției mișcărilor mari

MFE ≥ D0 și motiv final HORIZON în V2 are 23 poziții +114,7595 din care +102,0616 din tranșele finale (inclusiv închideri fără reduceri). În V4G 19 poziții +124,9682, în B C1on 20 poziții +103,7536. În V2, celelalte 10 poziții ≥ D0 închise STOP au +16,6620 NET. STOP nu echivalează cu pierdere. Nu este cunoscut ce s-ar fi obținut după orizont sau cu ieșire anticipată.

La reluare, QUANT și auditorul intern să reconcilieze mai întâi cele 22 STOP cu progres observat mic, comparativ cu cele 23 HORIZON de mai sus. Pentru fiecare intrare verificați timpul până la prima observație H1, bid/ask M5 sau tick până la stop, distanțe, spread, comisioane, gap, slippage și swap. Separați mișcarea absentă de mișcarea omisă între eșantioane. Comparați la același timp de decizie toate pozițiile încă deschise, fără utilizarea MFE final ca predictor. Mai întâi diagnostic pe aceleași intrări, apoi portofoliu comun cu oportunități deplasate, DD și HARD21. Nu relansați identic V5R, nu modificați protecțiile. Arhivă MXM_Ed80_probe.zip. Fără rulare nouă sau reactivare.
 
---

## Ediția 79 — E274–E277 | 27 decembrie 2026

Continuitate ed. 78 blob 2d98edfa2ae6952c57868a2a8d462c42302cccfa. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00 și V5 51993046785. Zece brațe Dev suprapuse, nu zece eșantioane independente. Sumele NET reconciliază cu rezumatul fiecărui braț. Arhivă MXM_Ed79_probe.zip. UNDEMONSTRATED.

### E274 — Surse de intrare și contoare Wave2

Inventar al traseului de decizie Wave2, fără pretenția de a acoperi toate clasele din repository. Program.cs L1576–1588,2178,2641–2648,2685–2710,2738–2749,3462–3463,3560. Moduri CompactAlpha, MacroMicro (direcție macro, raport de volatilitate, combinat), intraday (breakout, schimbare de regim, cadență M5, trend M30/M15 cu variantă cooldown), RLS online și LegacyMultiFamily. ExpAbFlags.cs L180–211 înlocuiește intrările și semnalele de management când motorul B este activ. În toate zece brațele, countsByFamily are numai B1 și B2. Activitatea internă CompactAlpha nu dovedește aport de ordine proprii.

În ED60 V2 signalsEmitted=264441 însumează dimensiunea lotului de date × numărul de orizonturi în ramura executivă. 2808 semnale efective în multiFamilySignals.totalRawSignals. admittedNetPositiveSignals=2808 crește aici cu numărul de chei unificate înaintea clasificării monetare finale. Doar 141 intrări. Raportați separat evaluări, propuneri, chei unice, admiteri și fill-uri.

### E275 — Cadența și orizontul

În ED60 V2 pe ceasul H1, B1 H8 oferă 530 propuneri și 27 intrări, B2 H24 oferă 2278 și 114. H8/H24 sunt duratele prognozate, nu două ceasuri independente de generare. UX V2 → V5U, 3450 → 4791 propuneri dar 151 → 160 intrări. H8 rămâne la 30, H24 121 → 130. Nu se atribuie fiecărei intrări suplimentare un profit marginal din aceste agregate. Verificați complementaritatea prin evenimente distincte, sesiuni și săptămâni deficitare, fără repetarea V3 din E259.

### E276 — Ce învață sistemul când profitul se realizează parțial

Program.cs L1764–1801,1845–1852,2586–2606,2819–2823,3224. Din 2808 episoade V2, 2800 maturizate și 8 în așteptare. Canalul direct către calibrator pentru episoade simulate mid-to-mid este oprit intenționat (0 acceptate, 2800 omise). Adaptorul primește episoadele. Populația include propuneri ulterior executate. Calibratorul raportează 141 observații. La ieșire învață brutul în bps al volumului rămas, adaptorul primește și netul. RealizedSoFarEur este actualizat separat. R1 absent din cele 10 rezumate.

Descoperire nouă la ETHUSD B1 H8. În toate 10 brațele suma terminală EUR e negativă și suma incluzând parțialele e pozitivă, atât BRUT cât și NET. În ED60 separarea se verifică prin legType, în V5 prin motivele PARTIAL. În V2, BRUT parțiale +10,68495, terminal −4,17902, total +6,50593 EUR. NET +9,4794, −6,2053, total +3,2741 EUR. V4G NET +31,6043, −8,5236, total +23,0807 EUR. În V2, adaptorul raportează media netă reală B1 −21,698 bps la 27 observații, față de +3,222 bps pentru 529 simulate. Aceste medii au populații și ponderări diferite. Suma EUR nu stabilește semnul mediei brute în bps și nici al stării calibrate. Nu deducem că restul trebuia închis mai devreme sau că sistemul a pierdut bani din această diferență.

### E277 — Prioritatea de reluare propusă

R1 rămâne oprit conform rezultatului anterior comunicat de echipă. Nu relansați identic experimentul. QUANT și auditorul intern să reconcilieze pe ID de poziție, folosind datele existente în mediul autorizat, rezultatul în EUR, bps normalizați la noționalul inițial, rezultatul ultimei tranșe și valoarea prognozei la orizont fix. Distingeți calitatea semnalului de efectul ieșirilor și de decizia de păstrare a volumului rămas. Măsurați stările calibratorului și adaptorului înainte/după și numărul deciziilor ulterioare schimbate într-o simulare pasivă. Comparați cu poziții fără reduceri. Dacă selecția nu se schimbă sau rezultatul pe portofoliu nu se îmbunătățește robust, deprioritizați modificarea. CTRADER verifică paritatea contabilă și clasificările E269/E272. Coordonatorul conservă legăturile ID și raportează lipsurile. Directorul păstrează cercetarea largă și condițiile OWNER. Fără modificări de cod, activare sau execuții noi.

---

## Ediția 78 — E270–E273 | 27 decembrie 2026

Continuare ed. 77 blob 792f9afe69ec3c0e5ce61aad573c856570ac4db6. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 run 51965779554 rev 34261d40b3d9117d8685253b24943560949aef00. Inventar 48727742359. Probe MXM_Ed78_probe.zip. UNDEMONSTRATED. Fără intervenție executivă.

### E270 — Fezabilitatea aurului

Inventar istoric categoria 7, prefix XAU. Minimul și pasul în sutimi de unitate din protocol sunt 100/100 pentru AUD, CHF, EUR, GBP, JPY, SGD și USD, respectiv 1000/1000 pentru CNH și THB. Nicio grilă mai mică decât XAUUSD în acest grup. Marja observată în inventar numai la XAUUSD (166,20 / 166,18 EUR). ED60 folosește separat 161,34 EUR. Nu combinați tarifele. Nu deduceți marja alternativelor din moneda de cotare.

În ED60 C1 activ, la E=P=300 EUR și portofoliu liber, limita marjei este 150 EUR, plafonul de risc pe poziție 0,40 × (300 − 0,72 × 300) = 33,60 EUR. NativeContinuousRiskAllocator L339–378 aplică minimum 3% metal inclusiv când canCrossClose este fals. CausalUnitEconomicsGovernance L268–296 adună rezerva de gap la stop, slippage și comisioane. Prin urmare noționalul minim la prețul de referință trebuie să fie strict sub 1120 EUR înainte de celelalte constrângeri. La noționalul raportat la începutul V2 de 2565,36 EUR, rezerva singură ar fi 76,96 EUR, la cel final de 3291,87 EUR ar fi 98,76 EUR. Ilustrații de scară, nu reconstrucție pe fiecare semnal. minLotWclEur=0 la respingerea preliminară pentru marjă nu dovedește risc nul. Aceste calcule explică de ce simpla trecere de marjă nu rezolvă E266. Verificați unitatea, multiplicatorul, conversia și tarifele efective pe fiecare contract. Păstrați aurul în cercetare și reevaluarea dinamică fără relaxarea protecțiilor.

### E271 — Complementaritate realizată, în portofoliile mixte

Agregare temporalAttribution, luna UTC a ieșirii, NET inclusiv reduceri, numărare doar FULL_EXIT pentru închideri. Netul tuturor claselor și numărul total de închideri reconciliate pe fiecare braț. Perioade suprapuse, octombrie 2024–septembrie 2025, 335 zile active. Nu reprezintă un portofoliu FX+crypto rerulat separat.

| Braț | Închideri FX / crypto | Luni NET pozitive FX / crypto / împreună | HARD21 întreg portofoliu |
|---|---:|---:|---:|
| V2 control | 27 / 39 | 4 / 5 / 6 | 0/47 |
| V4G | 29 / 35 | 5 / 4 / 6 | 0/47 |
| B C1on | 28 / 42 | 4 / 4 / 5 | 0/47 |

În aceste brațe crypto a făcut pozitivă suma în iulie 2025 și suplimentar în septembrie pentru V2, când FX avea NET zero. Nicio lună cu FX strict negativ nu a devenit pozitivă prin contribuția crypto. În V2, 37 din 66 închideri FX+crypto au fost în noiembrie 2024. Chiar optimist, fiecare grup combinat are material pentru cel mult trei săptămâni de 21 la volumele de activitate observate. Nu se extrapolează la crypto extins. La reluare măsurați aportul pe săptămânile deficitare, cicluri eligibile, dependența de evenimente comune și deplasarea celorlalte oportunități.

### E272 — Extindere și clasificare

NativeContinuousRiskAllocator.cs blob 21e2b2229f494887fc72063a81befd31bfac2426 identic în ED60 și main. Test de recunoaștere lexicală L320–347 pentru cele 52 de contracte din categoria 12 cu factor ipotetic UNKNOWN_<simbol>. 29 nu ating ramura crypto prin lista de fragmente, inclusiv XAUTUSD care ajunge prin prefix la metal. BTC, ETH, SOL, XRP, ADA, DOGE în USD toate ating ramura crypto de risc. Acest rezultat coexistă cu E269, unde ultimele patru sunt necunoscute în clasificarea de semnal. Nu implică 29 execuții subprotejate. Un factor CRYPTO explicit sau o rezervă declarată mai mare pot schimba tratamentul, iar emisia poate fi deja blocată. Testați etichetele contractuale înaintea regulilor lexicale și păstrați controlul fail-closed.

### E273 — Ordine de lucru propusă la reluarea autorizată

Directorul reconciliază checkpointul și ramurile după ordinul OWNER. Coordonatorul verifică prezența și rezultatele tuturor rolurilor. CTRADER verifică grila, marja și riscul pe fiecare XAU și paritatea de clasificare de la contract până la Cloud. QUANT măsoară contribuția marginală săptămânală pe universul larg, inclusiv datele deja colectate, cu control comparabil, fără selecție retrospectivă de câștigători. Auditorul intern reproduce independent calculele și verifică ID-urile, costurile și riscul înaintea integrării. Prioritate testelor deterministe de clasificare și fezabilitate înainte de noi rulări ample. Cereți motive verificabile de neparticipare pe simbol. Niciun simbol exclus definitiv din aceste observații. Fără reactivare implicită, fără LIVE/DEMO/Cloud.

---

## Ediția 77 — E268 și E269 | 27 decembrie 2026

Continuare ed. 76 b1383e249ede7dfce2c272a3496abf2cae69c48f. Main și V5 c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. UNDEMONSTRATED. Fără intervenție executivă.

### E268 — Acoperire verificată pe simbol

Inventar istoric GitHub 48727742359, artefact 16493246126, SHA256 0e6fa954d969e5a533d1fab990f2bbbfaafb7fd200a79c6c2f0ebb62fd70f833 verificat. Inventarul E10 și native_summary V5U din 51993046785 verificate față de manifeste. 5343 simboluri distincte, toate cele 34 din tabelul de risc V5U prezente în inventar. coverage.csv păstrează fiecare simbol. Grupuri de diagnostic, fără excluderi.

| Grup | Inventar | Cu serii la inventariere | Marjă observată atunci | Clasă de bază specificată | În tabelul de risc V5U |
|---|---:|---:|---:|---:|---:|
| CategoryId 12 incluzând BTCUSD și ETHUSD | 52 | 5 | 1 | 2 | 2 |
| Perechi între EUR USD GBP JPY AUD NZD CAD CHF | 28 | 15 | 3 | 4 | 8 |
| Prefix XAU în categoria 7 | 9 | 1 | 1 | 1 | 1 |

Cele 52 sunt contracte, inclusiv cotații alternative. Nu echivalează cu 52 riscuri independente sau cu totalul crypto al brokerului. Cele 28 sunt o secțiune reproductibilă, fără a defini o listă exclusivă de Forex. Alte categorii, variante de contract și perechi rămân în inventar. Serii și marje sunt stări istorice. De exemplu SOLUSD, XRPUSD, ADAUSD și DOGEUSD au colectări ulterioare documentate în E266–267. Absența din V5U nu înseamnă neprofitabilitate. Nu avem aici o reconciliere a fiecărei colectări din toate campaniile sau inventarul live.

### E269 — Cauza diferenței de clasificare și risc de test nevalid

Precizare la E267. În ExpAbV5.cs L11–26,43–48,89–91, autorii au separat intenționat clasa folosită de semnal și factorul comun de clasa de risc conservată pentru control. Cele patru perechi FX noi au intrat în semnale prin V5U, dar au rămas unknown la calculul rezervei. Program.cs L144–149,1533–1541 aplică maximul dintre podea și cuantila observată. 3% final nu demonstrează singur pierdere, eroare de tarif sau necesitatea reducerii pragului. V5U testează mai multe schimbări împreună, inclusiv factorul.

research/mxm_wave2_custody_eval.py L156–198,2533 scrie unknown pentru cele patru crypto noi. Niciuna nu apare în harta de nouă simboluri V5U. CausalPistaBSignalEngine.cs L299–327,345–351 respinge confirmarea pentru o clasă necunoscută. Dacă acele contracte ajung neschimbate pe acest traseu, B2 nu poate emite pentru ele. Predicție structurală, fără rulare pe noile date. BTCUSD și ETHUSD au q99 final 5% în V5U. Copierea rezervei unknown 3% la crypto nou nu este justificată. Verificați separat clasa, factorul, conversia, calendarul și rezerva contractuală. Evitați deducerea clasei doar din sufixul USD.

### Instrucțiuni de diagnostic pentru reluarea autorizată

Înaintea unui replay extins, verificați determinist cap-coadă cele patru simboluri și fiecare nou contract. Păstrați un control unknown blocat, un caz cu clasă validată și confirmare US500 validă, apoi confirmare absentă și expirată. Înregistrați motivul fiecărei opriri de la ingestie la execuție. Separați lipsa datelor, lipsa mecanismului, lipsa semnalului și respingerea economică. Fără dezactivarea protecțiilor, fără restrângere arbitrară și fără promisiune de profit. MXM_Ed77_probe.zip conține inventarul, sursele extrase, tabelul, rezumate și verificarea Python. E270 rămâne deschis pentru fezabilitatea contractelor pe aur.

---

## Ediția 76 — E266–E267 | 27 decembrie 2026

Continuare ed. 75 blob 1753d33e047d481e4efbb73d5083314f8f4a5757. Clarificare OWNER pentru reluare. Păstrați aurul, cercetați crypto pe întregul univers disponibil la broker și Forex cu prioritate perechilor neexotice. FX4, BTC/ETH și lista colectată sunt repere istorice, fără rol de listă închisă. Preferința privind exoticele rămâne orientativă. Nu restrângeți arbitrar nici cercetarea, nici fluxurile informative sau conversiile. Recomandarea anterioară de concentrare nu constituie mandat de eliminare.

### E266 — Aur, localizare la plafonul de risc anterior alocării

ED60 51965779554, revision.txt 34261d40b3d9117d8685253b24943560949aef00. Program.cs L3180–3266, ExpAbV3.cs L100–125, ExpEd60Forensic.cs L109–138. SHA256 pentru rezumate verificat. În cele trei brațe C1 active singurele metale sunt XAG și XAU. XAG are zero treceri de rol. Factor A inactiv, zero hookFaults. Prin urmare contorul metal B2 H24 symbolAdmittedClassEvaluated poate fi atribuit aurului în aceste brațe. ED60 V2 control 137 treceri de rol, 135 ajung la evaluarea pe clasă, zero evaluări metal la alocator. B C1on 138 → 136 → 0. V4G 143 → 141 → 0.

Deducție prin eliminare, condiționată de exhaustivitatea contoarelor. V2 și B C1on au zero respingeri geometrie, predicție nefinita sau cost stop neprețuibil. Între acest contor și ObserveAllocator singura ieșire rămasă în codul inspectat este preCapUnits < minU. În V2, din cele 135, cel mult 28 pot fi STOP (total global 28), deci cel puțin 107 STRESS_WCL din total global 169, presupunând cele două motive raportate. B C1on cel puțin 136−29=107. V4G are și respingeri geometrie, nu transferați concluzia. Primele două diferențe pe braț rămân neatribuite. Nu există verificare individuală pe ID sau dovadă de profit ratat. Verificați unități, conversie, spread, gap, stop, comisioane, volum minim, ambele plafoane și capitalul la fiecare eveniment. Păstrați protecțiile. Dacă minimul autentic este prea mare, consemnați condiția de revenire și verificați existența altor contracte autentice pe aur.

### E267 — Extindere fără excluderi implicite

În V5U (51993046785) AUDUSD, NZDUSD, USDCAD sunt FxMajor, NZDJPY FxMinorOrCross, dar toate patru au gapLayerAssetClasses unknown și gapReserveFinal.q99 3%, față de EURUSD fx 2%. Emisii 213+246+210+226=895, fără a le echivala cu respingeri. Nu este demonstrat că toate diferențele de rezervă sunt erori sau că au costat bani. Verificați contractul, clasificarea fiecărui strat, istoricul și pragul aplicat înainte de comparații. Nu înlocuiți automat 3% cu 2%.

GitHub confirmă artefacte neexpirate pentru colectările anterioare SOLUSD/XRPUSD 51944482603, ADAUSD/DOGEUSD 51944484691 și prefixele 52003401235, 51980672310. Identități și digesturi în artifacts.json. Metadate, fără certificare nouă de decriptare sau performanță. Comparați inventarul integral al brokerului cu seriile colectate și cu instrumentele efectiv consumate. Pentru fiecare simbol documentați datele lipsă, costurile, programul, rolurile, volumul minim, motivul exact de respingere și condițiile de reevaluare. Păstrați simbolurile neevaluate distinct de cele testate negativ. Pentru Forex folosiți clasificarea contractuală și criterii verificabile de lichiditate și cost, fără a declara automat exotice perechile încrucișate. Pentru crypto grupați expuneri corelate și evaluați contribuția după costuri în portofoliul comun. Folosiți date Dev existente pentru diagnostic și separați rezultatele de confirmarea robusteții. Nicio modificare executivă. UNDEMONSTRATED. MXM_Ed76_probe.zip.

---

## Ediția 75 — E265 | Aur, crypto și Forex la 300 EUR

Continuare ed. 74, blob 66688d3b0473fccff635063493a55548be34e745. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Aceleași zece brațe Dev ED60 și V5 ca E264. Recalculare din native_summary.json cu verificare SHA256 față de manifest. Coloanele results.txt sunt simbol, marjă minimă inițială EUR, pași cu rol tranzacționabil, emisii Pista B, emisii trecute de filtrul de rol, segmente de ieșire. Ferestre suprapuse. Fără backtest nou.

ED60 V2 control. XAUUSD avea marja minimă 161,34 EUR (53,78% din capitalul inițial), respins la evaluarea inițială de marjă. Pe parcurs rolul dinamic a permis tranzacționare în 3930 pași. Din 207 emisii, 137 au trecut de rol. În expEd60Forensic.allocatorInputDecomposition, zero evaluări metal în toate cele cinci brațe ED60. Zero ieșiri XAUUSD în toate cele zece brațe. Diferența după filtrul de rol rămâne neatribuită. Marja inițială singură nu explică întregul rezultat. E223–224 consemnează anterior 7 cicluri Calibrated, +5,607104 EUR într-o implementare diferită. Nu se transferă la Wave2.

BTCUSD 269,42 EUR marjă minimă, toate cele 8583 decizii V2 doar informaționale din motivul plafonului de marjă, 186 emisii, zero trecute. ETHUSD 7,675 EUR, 719 din 725 trecute, 59 segmente de ieșire. În toate zece brațele, BTC are zero emisii trecute. În configurația observată V2 nici toate cele 725 de emisii ETH la câte un ciclu pe emisie nu acoperă 21 × 47 = 987 cicluri cerute. Limită optimistă pentru fluxul ETH observat, fără extrapolare la univers extins sau alte motoare. Marja este cea din simulare, distinctă de pierdere și de condițiile curente ale brokerului.

Propunere de cercetare fără schimbarea mandatului. Forex și crypto drept control restrâns, aur candidat. Păstrați BTCUSD și US500 informațional. Reconciliați cele 137 ID-uri până la primul motiv terminal, inclusiv filtrare înaintea clasării, rang, lichiditate, adaptor, plafon de risc și integritatea telemetriei (Wave2 Program.cs L2688–2777, 3074–3267). Nu presupuneți că sunt oportunități profitabile. Dacă traseul permite execuții, comparați controlul cu și fără permisiune monetară XAU, date informaționale identice. Urmăriți NET incremental după oportunități deplasate, DD, HARD21, luni pozitive și stabilitate temporală. Fără relaxări sau volum forțat. UNDEMONSTRATED. Probe MXM_Ed75_probe.zip.

---

## Ediția 74 — E263 și E264 | 27 decembrie 2026

Registru anterior c4ec88052610ae5c66a4ebba87154fc58a4cedd1. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. ED60 run 51965779554 și V5 run 51993046785, câte cinci brațe din probele ed. 72. SHA-256 al fiecărui rezumat verificat față de manifestul rulării. Suma NET pe motive de ieșire reconciliată la 1e-6 EUR în fiecare braț. Ferestre Dev suprapuse, fără calificare OOS. UNDEMONSTRATED.

### E263 — Clasamentul inițial și alocarea secvențială

Wave2 Program.cs L3084–3114 folosește valoarea brută MuHatBps, costurile de referință, WCL, scorul și portofoliul curent pentru a ordona candidații. În bucla L3128, calibrarea pe familie și regim și multiplicatorul de încredere intervin ulterior (L3224–3226), apoi dimensionarea și convergența (L3254–3266). Fiecare admitere validă înscrie expunerea în decisionBook înaintea următorului candidat (L3320–3327). Ordinea inițială se păstrează chiar dacă avantajele economice relative se inversează după calibrare. E262 este doar una dintre diferențele de estimare. Posibilitatea de a bloca o alternativă mai valoroasă este o ipoteză. Agregatele nu identifică oportunități simultane deplasate.

Recalculare ED60 V2 control, crypto B1+B2. Din 614 evaluări ale alocatorului, 509 respinse pentru avantaj net insuficient (420 atribuite de telemetrie calibrării, 86 încrederii XIX-A, 3 memoriei costului de stop), 18 respinse la frontiera de granularitate, 87 admise (68 la volum minim prin breaker). Aceste decizii preced ultimele verificări și execuția. Nu se transformă admiterile în cicluri. FX B2 are 852 evaluări, 505 respingeri fără avantaj net, 259 la frontiera de granularitate, 7 WCL, 6 plafon factorial, 1 marjă și 74 admiteri. Nu rezultă că 509 respingeri au fost eronate. Eliminarea concurenței FX nu rezolvă automat estimările crypto insuficiente.

Test propus la reluare. În aceeași fotografie de portofoliu, înainte de prima rezervare, calculați în paralel, fără efecte asupra stării, decizia pentru fiecare candidat singur, la volum fezabil cu toate costurile și riscurile. După fiecare rezervare urmăriți candidații care devin nefezabili, ID-ul blocant, schimbarea ordinii și fill-urile. Comparați prin replay pereche politica actuală și reordonarea după estimări actualizate, cu toți candidații revalidați după fiecare rezervare. Dacă nu se schimbă alocările sau NET robust nu crește, deprioritizați ipoteza. Fără slăbirea protecțiilor.

### E264 — Specializarea crypto

În cele zece brațe selectate numai ETHUSD apare la ieșiri crypto. FX4 desemnează GBPUSD, EURUSD, USDJPY și EURJPY. Contribuții contabile realizate în portofoliul mixt, EUR.

| Braț | Total | ETH B1 | ETH B2 | ETH combinat | FX4 |
|---|---:|---:|---:|---:|---:|
| ED60 V2 | 43,7714 | 3,2741 | −1,1168 | 2,1573 | 50,6556 |
| ED60 V4G | 54,1454 | 23,0807 | −14,6678 | 8,4129 | 64,3588 |
| UX V2 C1on | 54,0335 | 9,5824 | −0,7096 | 8,8729 | 62,7760 |
| V5U | 25,3399 | 7,9329 | −1,0125 | 6,9204 | 22,7797 |
| V1 noTimeStop | 12,1583 | 2,4453 | −5,3940 | −2,9487 | 35,2492 |

ETH B1 pozitiv în 10/10 brațe, B2 negativ în 9/10. În cinci din zece brațe, scăderea contabilă a celei mai bune luni ETH B1 lasă suma B1 negativă. V4G are 17,514 EUR din 23,0807 în cea mai bună lună. Acesta este un diagnostic de concentrare, fără simularea unei noi traiectorii. C1off nu reprezintă un portofoliu exclusiv crypto. Nicio extrapolare la universul extins sau Batch 3a. Suma ETH nu estimează rezultatul unei rulări independente. Din aceste date nu putem determina HARD21 sau DD crypto-only.

B1 utilizează BTCUSD pentru ETHUSD, iar B2 crypto cere US500 (CausalPistaBSignalEngine.cs L36–55, 262–286, 299–313). Absența fluxului de confirmare blochează emisia B2 pe traseul curent. Orarul fiecărui simbol se verifică prin https://help.ctrader.com/ctrader-algo/references/MarketData/Symbols/MarketHours/ și pe barele istorice efectiv disponibile, inclusiv prospețimea confirmărilor de weekend.

Recomandare de cercetare, fără schimbarea mandatului. Păstrați capacitatea multi-asset. Comparați factorial FX și crypto ca universuri monetare, fiecare singur și împreună, plus controlul mixt integral. Mențineți identice fluxurile informaționale, inclusiv conversii și confirmări, perioadele și protecțiile. Un singur portofoliu de 300 EUR în fiecare simulare separată. Înghețați universurile înainte de evaluare. Repetați controlul numai dacă nu există rezultat perfect comparabil. Măsurați NET, DD, distribuție lunară, HARD21 pe săptămâni eligibile, concentrarea pe instrument, costurile, expunerea comună și activitatea weekend. Extinderea crypto este factor separat. Decizia strategică cere validare temporală distinctă și acord OWNER. Fără rulări noi, ordine sau reactivare Grok. Probe MXM_Ed74_probe.zip, test Python pe agregate, fără execuție C#.

---

## Ediția 73 — E261 și E262 | 27 decembrie 2026

Continuare E260, blob anterior 62c6bd61b4c6d8ac6ff160c9fde103df6ec43e57. Main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22 și cod istoric V3 la 908b30c3d53fd85ed3a440a924971a13d028cf9c. Audit Wave2. UNDEMONSTRATED. Fără intervenție executivă.

### E261 — Ce orizont primește managerul când semnalele B2 au același scor?

E259 descria multiplicarea emisiilor și cheia de intrare. E260 analiza încrederea. Pe traseul de management, am verificat acum departajarea între orizonturi, inclusiv în sursa istorică V3. CausalPistaBSignalEngine.cs main L203–210, 251–257, 351–361 și V3 L184–190, 215–218, 315–321 sortează după simbol, orizont crescător, familie. ExpAbFlags.cs main L180–211 și V3 L198 livrează managerului set.Signals. Program.cs main L2916–2930 și V3 L2909–2921 selectează primul scor maxim pe simbol, fără potrivire obligatorie la orizontul poziției. OrderByDescending păstrează ordinea la egalitate conform https://learn.microsoft.com/en-us/dotnet/api/system.linq.enumerable.orderbydescending .

Când V3 Factor B emite H8/H12/H24 pentru același eveniment și B2 câștigă selecția în lipsa unui concurent prioritar, H8 este ales inclusiv pentru o poziție H24. În configurația B2 standard cu H24 unic acest efect nu apare. Verificare Python pe 10.000 valori sigma și șase permutări. Pentru sigma orară 0,001, scor 0,125 la toate trei, LCB 3,5355 / 4,3301 / 6,1237 bps. Pentru semnal aliniat, înainte de ApplyResidualHorizon (Program.cs L543–565, 2930), intrarea H8 e cu 42,265% sub valoarea H24. Acesta este un raport al estimărilor brute pe durate diferite. Nu cuantifică eroarea economică, frecvența sau pierderea. La inversarea slabă E260 se aplică atenuarea bazei. B1 pe ETHUSD poate depăși B2 când gap > sqrt(8)/4 ≈ 0,707107, înainte de a fi suficient pentru recunoașterea inversării la gap ≈ 6,914. A câștiga selecția și a provoca închiderea sunt condiții diferite.

Test nativ recomandat la reluare pentru poziții H8/H24 cu durate rămase diferite, LONG și SHORT. Permutați intrările managerului după sortarea motorului, urmăriți toate ID-urile, direcția, durata rămasă, LCB înainte/după ajustare, decizia și fill-ul. Comparați economic pe aceeași durată rămasă. Nicio preferință automată pentru H24. Nu extrapolați la alte motoare. Nu presupuneți că modificarea selecției ar fi recuperat pierderea V3.

### E262 — Comisionul minim poate schimba semnul estimării între clasament și rotație

Program.cs main L2835–2870 calculează comision la volumul minim pentru concurenții rotației și elimină NET ≤ 0. L3085–3101 pentru contractele cu PreciseMinimumWire pozitiv folosește uneori comisionul unitar la până la 10 volume minime (limitat la maximul contractual), aplicat apoi la volumul minim în estimarea clasamentului și în riscul de sine stătător. Aceeași distincție apare la V3 L2843–2844 și L3076–3080. Sonda poate identifica volume superioare viabile. La admitere există convergență și verificări ulterioare pe volumul ales (main L3250–3277). Nu declarăm eroare de debitare sau ocolirea plafonului de risc.

Contraexemplu sintetic în EUR. Dacă la un volum minim rămân 0,15 înainte de comisioane, iar fiecare sens are minim 0,10 încă activ la 10 volume, clasamentul estimează +0,13 pe minim, rotația −0,05 și elimină candidatul înainte de analiza eliberării capitalului. Diferența dispare la maxim egal cu minimul ori comision unitar identic. Nu s-au măsurat contractele efectiv afectate sau oportunități recuperabile. Condiție necesară pentru oportunitate ratată în acest exemplu — un volum superior fezabil și avantajos după toate costurile și riscurile, finanțabil prin eliberare. Separat de dubla fricțiune E57–59.

La reluare recomand telemetrie comună pe ID de oportunitate, cu estimări la minim, sondă și volum fezabil înainte și după eliberare. Verificați cazurile cu semn discordant și capacitatea comună la 300 EUR. Înainte de orice schimbare de politică măsurați dacă ordinea sau decizia finală se modifică. Nicio relaxare. Folosiți aceleași date Dev pentru diagnostic, fără reclasificare ca OOS. Probe MXM_Ed73_probe.zip cu extrase numerotate, script și rezultate. Testele sintetice nu execută C# și nu constituie backtest. Legătura empirică necesită jurnalul pe evenimente, absent din rezumatele analizate.

---

## Ediția 72 — E260 | 27 decembrie 2026 | Managementul pozițiilor: inversarea B2 și adevărul telemetric

**Continuitate:** E259 → E260. Referință cod main verificată: `c2fdf9ff99a96d11a3547022d03de2dcfe82bc22`. Nu se modifică main, strategia OWNER_SPEC, nici suspendarea Grok. Statut economic UNDEMONSTRATED.

### Fapte demonstrate în cod și algebră

- B2: `CausalPistaBSignalEngine.cs`, blob `fb2a8c1ef3e3f9003edf10b5f8b28a6607c8be38`, L251–257, L337–361. Predicția brută B2 = 0,25 × sigma × sqrt(H) × 10000; LCB = 0,5 × predicție; ScoreLowerBound = LCB / (sigma × sqrt(H) × 10000) = 0,125 pentru intrări finite valide. Rezultat E259 reutilizat, nu cercetare repetată.
- Wave2 Program.cs, blob `922c2c36dd39bf7bd9c6dd472144dac6974a66ac`, L2909–2930: selecția semnalului de management pe simbol prin maximul scorului; dacă este ales B2, conversia scor/(1+scor) produce exact 1/9 ≈ 11,11%, independent de amplitudine și H. Setările L525–537 și ComputeCausalResidualEdge L543–565 impun 55% pentru inversare și 80% pentru inversare puternică (scor minim respectiv 1,2222 și 4). Un semnal contrar B2 sub prag atenuează baza pozitivă reziduală prin factorul 8/9, nu schimbă semnul. Exemplu analitic: +0,50 EUR bază → +0,444444 EUR la inversare B2.
- CleanSlateActivePositionManager.cs, blob `3890745d3d6f8e7b128f2eaab3b0203aa5a264a4`, L135–175: în configurația cu RequireNegativeResidualForEdgeClose=true, o inversare B2 selectată nu poate genera singură închiderea prin inversare/degradare reziduală pe acest traseu direct, pornind de la baza nenegativă. Nu exclude stop, expirare, Track A, alte semnale sau alte mecanisme. Pentru B1 scorul depinde de gap; praguri algebrice aproximative 6,914 și 22,627 pentru gap, nu concluzie de imposibilitate sau frecvență empirică.
- E14/E180 a ameliorat vizibilitatea semnalelor neadmise la intrare; vizibilitatea nu garantează utilizarea economică adecvată. E15/E16 (orizont rezidual), E57–59 (rotație) rămân distincte, nu se declară remediate prin prezenta constatare.
- ExpAbFlags.cs blob `cf0521d01f17ab62bb5b4b23785dd22372e716dd`, L219–266: HOLD Track A nu scurtcircuitează managerul general; REDUCE/CLOSE da. Program.cs L2988–3006, L1916–17 și L3479–81: executedActiveCloses nu este echivalent cu deciziile CLOSE ale managerului general. Expirările programate sunt tratate separat (L2885–2887; ceasul H1 L2668–2674).

### Recalculare independentă a artefactelor existente

12 brațe din trei execuții autentice: ED60 `51965779554` (5), V5 `51993046785` (5), V3 `51841546755` (2). Fiecare native_summary.json verificat SHA256 față de manifestul originii; suma NET pe agregatele motivelor reconciliază NET raportat la 1e-6 EUR. Aceste brațe folosesc istorii suprapuse, nu reprezintă 12 eșantioane independente.

| Indicator agregat de telemetrie (nu tranzacții unice) | Total |
|---|---:|
| Evaluări manager general | 18.878 |
| HOLD | 18.351 |
| REDUCE | 527 |
| CLOSE | 0 |
| Rotații executate | 0 |
| executedActiveCloses | 654 |
| dintre acestea picioare PISTAA_NO_PROGRESS_TIME_STOP | 654 |
| Reduceri parțiale executate (manager + Track A) | 519 |

Identitățile sunt verificate pentru fiecare braț, inclusiv 0 picioare ACTIVE_SIGNAL_REVERSAL, ACTIVE_EDGE_DEGRADATION, ACTIVE_OPPORTUNITY_ROTATION. V1_noTimeStop: 1.914 evaluări, 1.883 HOLD, 31 REDUCE, 0 CLOSE, 74 picioare HORIZON, 57 STOP/STOP_GAP. Dezactivarea time-stop nu a produs prin ea însăși închidere adaptivă a managerului. Nu se atribuie causal P&L gate-ului B2 și nu se confundă legs, cicluri și decizii. Nu se pretinde că absența CLOSE înseamnă absența oricărei activități utile (reducerile există).

### Consecință strategică / ipoteză și falsificare

Ecosistemul poate avea un canal de informație activ dar incapabil structural să reprezinte deteriorarea avantajului economic pe un anumit traseu. Nu rezultă că inversarea trebuie tranzacționată automat, că 55% trebuie redus, că un scor este probabilitate sau că schimbarea produce profit. Se impune coerența semantică intrare–HOLD–REDUCE–CLOSE–rotație: măsurarea avantajului NET incremental dintre păstrare și lichidare, pe orizont rezidual comparabil și cu costuri executabile, luând în calcul capacitatea capitalului comun. Test nativ determinist LONG/SHORT: B2 opus selectat, amplitudini/H variate, bază pozitivă, alte declanșatoare izolate; reproduce traseul actual, apoi testează estimarea reziduală alternativă fără relaxarea protecțiilor. Contabilizați semnalele opuse primite/selectate/ignorate, rezidualul, fiecare blocaj, alternativă economică și legătura cu fill/cost/ieșire; comparație pereche pe aceleași date sigilate pentru diagnostic și verificare ulterioară pe expunere temporală distinctă conform mandatului. Nu se prescriu parametri noi optimizați pe aceste rapoarte. Nicio promisiune de profit.

### Custodie / limite

Arhivă `MXM_Ed72_probe.zip`: script reproductibil Python pentru verificarea rapoartelor și algebră, rezultate, extrase de cod numerotate și rapoarte sursă cu manifestul original. Library ID: libfile_d7b9029d21708191947c5c3d3187908b; SHA256 arhivă: 10ee7b8ff897afe68a3bd9cabc43bf50696c8e6dc2faa3c17fff39ab6326dbf8. Scriptul nu execută C# și nu constituie backtest nou. Efectul monetar al unui remediu rămâne nedemonstrat. Fără declanșare workflow economic, fără ordine, fără activare Grok, fără modificare de cod. Următoarea direcție E261: relevanța economică și comparabilitatea semnalelor în competiția pentru managementul poziției și pentru capitalul comun, fără reiterarea E259/E260.

---

# MXM · Ediția documentară 71 · 27 decembrie 2026

## E259 — Complementaritate reală vs multiplicarea aceleiași propuneri

Continuitate ed. 70 blob 42c8f7651a9f5e3fde7ef86ca1fe8960f8fbe977. Cod inspectat la main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Recuperat V3 din #1292 (integrat la 908b30c3d53fd85ed3a440a924971a13d028cf9c), run autentic Dev 51841546755 SUCCESS, artefact 17870729092, 217637788 bytes, SHA256 174ad454c795d8105c2e6022239f305c21034b986018bff9ef51931ebb930068 verificat integral, 110/110 intrări manifest verificate. Raport exp_q1_report.json, expAbC1V3 și native_summary.json. Date expuse, oos_rows_seen=0; 47 săptămâni eligibile; 335 zile active; fără calificare. Nu rerulați V3 ca o noutate. Artefactul complet rămâne în GitHub la sursă, expirare afișată 25 martie 2027; nu am certificat custodia permanentă a întregului ZIP. Proba redusă conservă rezumatele, manifestele și raportul.

### E259-A — Efectul efectiv al Factor B

| Braț | NET EUR | Poziții complete | Cicluri eligibile în cele 47 săpt. | DD anvelopă % | Luni pozitive raportate | HARD21 | Săpt. zero |
|---|---:|---:|---:|---:|---:|---:|---:|
| V2 control | 43,7714 | 141 | 137 | 6,9156 | 7/12 | 0/47 | 9 |
| V3A | 43,7714 | 141 | 137 | 6,9156 | 7/12 | 0/47 | 9 |
| V3B | −30,3049 | 186 | 182 | 19,2362 | 4/12 | 3/47 | 14 |
| V3AB | −29,5692 | 188 | 184 | 19,0243 | 4/12 | 3/47 | 14 |

V3A reproduce identic totalul V2, inclusiv numărul de cicluri și vectorul săptămânal. Factor B (H8, H12, H24 pentru același eveniment B2) crește emisiile B2 3066→9198, dar numărul evenimentelor inițiale rămâne 3066. În raport, poziții B2 executate 114→159→161 (control/B/AB), evenimente B2 distincte la execuție 114→114→115, fără unmatch în această telemetrie. Definiția din ExpAbV3.cs la commit de execuție 908b30c3, L304–334: join pe ultima emisie anterioară sau egală cu EntryMs după (symbol, horizon, direction), count distinct (symbol, signal time). Este o numărătoare pe chei, nu independență statistică; numere egale nu dovedesc identitate a mulțimilor. O legătură directă prin ID de oportunitate este mai puternică decât asociația retrospectivă. Familia UNKNOWN persistă în V3: câte un leg −0,8091687066 EUR în B și AB; ED60 a corectat autoritatea familiei ulterior, nu îi atribuim retrospectiv o familie fără probă.

| Familie/orizont | V2 NET EUR | V3B NET EUR | Diferență EUR |
|---|---:|---:|---:|
| B2 H24 | 40,4973 | 6,0821 | −34,4151 |
| B2 H12 | — | −33,1029 | −33,1029 |
| B2 H8 | — | −5,0313 | −5,0313 |
| B1 H8 | 3,2741 | 2,5563 | −0,7179 |
| UNKNOWN H8 | — | −0,8092 | −0,8092 |
| Total | 43,7714 | −30,3049 | −74,0763 |

H8/H12 B2: BRUT −32,4481, costuri ex-swap 6,0527, swap +0,3666, NET −38,1341 EUR. Diferența rămasă −35,9421 EUR pe populația inițială și UNKNOWN; fără atribuirea mecanică la crowding. Totale reconciliază cu native_summary. B2 H24 pierde ~85% din NET nominal de control. Pierderea majoră este brută, nu doar cost. V3B și V3AB au kill-switch activ. Nicio configurație nu trece toate gate-urile.

Creșterea HARD21 cade în 4, 11 și 18 noiembrie 2024 (21,30,30), identică B/AB. Primele 4 săptămâni: 56→95 cicluri eligibile; celelalte 43: 81→87 (B) sau 89 (AB). B și AB activează doar 4 săptămâni goale ale controlului, pierd alte 9. Extinderea de orizont a tranzacționat mai intens un nucleu temporal deja activ. Actualizare E255: extinzând maximul retrospectiv pe săptămână din ed.68 cu V3B/AB (V2/V3A identice în vector), 249 cicluri brute, 231 utile după plafonare la 21, țintă 987, deficit 756. 3 săptămâni conforme, o săptămână zero în toate. După primele 4, nicio săptămână nu depășește 13 chiar în acest maxim retrospectiv. Este o limită pentru selecția dintre rezultatele observate, nu limita unui nou portofoliu combinat.

### E259-B — Scorul B2 nu deosebește calitatea oportunităților

CausalPistaBSignalEngine.cs blob fb2a8c1ef3e3f9003edf10b5f8b28a6607c8be38, L251–257, L337–361: pentru orice B2 emis, predBps=0,25*sigmaS*sqrt(H)*10000, sigmaH=sigmaS*sqrt(H), lcb=0,5*predBps, ScoreLowerBound=lcb/(sigmaH*10000). Rezultă exact 0,125 (în real-double numeric până la rotunjire), indiferent de instrument, H, magnitudinea volatilității sau intensitatea breakoutului, pentru intrări valide. Confirmarea și condiția compresie/breakout sunt binare; nu reprezintă estimare de probabilitate sau de încredere statistică. Verificat în 20 combinații sigma/H în script. Aceasta nu înseamnă că toate candidatele au aceeași valoare în întregul flux (allocatorul folosește alte variabile). Scorul în sine nu furnizează discriminarea cerută când se arbitrează familii/orizonturi.

B1 un singur lead-lag BTCUSD→ETHUSD, H8 (L36–43, L262–286), B2 eveniment comun H24 și extensia V3 H8/H12. US500 confirmă equity/index/crypto, energie prin ambele Brent/Crude, FX/metal exceptate explicit (L299–326). 24 bare închise și last feed age ≤72h (L291–296), nu toate la aceeași oră pentru confirmare. Interdependența și valabilitatea temporală a confirmării se măsoară pasiv, nu eliminăm cerința fail-closed. Prioritizați mecanisme realmente distincte, nu multiplicarea nominală.

### E259-C — Punct structural de selecție și eliminare prematură

Wave2 Program.cs blob 922c2c36dd39bf7bd9c6dd472144dac6974a66ac L2683–2709/L2766–2777 comprimă propunerile la cheia (Symbol,Horizon,Direction), păstrează ScoreLowerBound maxim înainte de costuri/calibrator/marjă/WCL. La egalitate păstrează primul. B1 și B2 H8 pot concura pentru aceeași cheie în V3. Nu avem numărul coliziunilor din datele sigilate; nu atribuim pierderea V3 acestei ipoteze. Păstrați ID și eșecul fiecărei familii în telemetrie chiar dacă final există o singură direcție/poziție autorizată pe cheie.

PortfolioCandidateRanker.cs blob 05099f48d6ab9ff0ccf6c7b22d5353fb0ef837b3, RankCandidates: evaluare raport NET estimat/risc marginal față de cartea înghețată; sortare și blocare de direcție după primul candidat eligibil la ranking, înainte de alocarea efectivă. Wave2 L3059–3114 rank pe gross necalibrat, costuri la probe volume, WCL max(stop,gap), apoi refuzurile rank sunt eliminate. L3215–3227 și L3257+ aplică ulterior calibrare și allocator. Contraexemplu condiționat fără poziții/pending pe simbol: LONG raw NET 0,30 EUR, risk 20, ratio=0,015; SHORT raw NET 0,20, risk 20, ratio=0,010. Rank lock LONG; SHORT respins. Dacă după calibrator LONG NET −0,10 și SHORT +0,10, LONG e refuzat, SHORT nu mai este examinat. Presupunând toate celelalte protecții îndeplinite, aceasta este o oportunitate posibilă pierdută prin ordinea verificărilor. Exemplu sintetic de structură, nu o tranzacție reală și nici recomandare să admitem SHORT din retrospectivă. Păstrați regula un singur sens pe simbol: verificați eligibilitatea economică/funding în aceeași stare înainte de blocare, sau fallback determinist la următoarea propunere dacă prima e refuzată, cu revalidare și test nativ. Pentru aceeași cheie alegeți când datele complete sunt disponibile, fără a deschide duplicate. Ranking-ul trebuie să folosească autoritatea comună E258 și risc/opportunity cost actualizate după admiteri.

### Consecință strategică

QUANT: încercați complementaritate după familie, mecanism și ceas economic, nu repetarea aceleiași propuneri cu H diferit. H1/H4/H8 din surse cauzale distincte și univers extins rămân cercetabile, V3 Factor B exact rămâne falsificat. Înainte de o nouă rulare decizională evaluați pe fluxuri existente: rata de evenimente unice incrementale pe săptămâni, amplitudine netă după toate costurile și disponibilitate volum minim, corelație cu riscul deja deschis, valoare marginală diferențiată pe regim. Semnalul de la ora t poate împărți context cu altul fără a fi independent; marcați suprapunerea orizonturilor. Comparație cu control înghețat, aceleași date expuse permise OWNER_SPEC, capital comun continuu, fără relaxări, fără forced HARD21. Păstrați V2, V3, V4, V5 și ED60 ca patrimoniu. 

E259 contribuție empirică V3 și mecanisme structurale verificate. Impactul efectiv al fallback-ului și selecției între familii rămâne deschis. Niciun cod modificat, nicio repornire a agenților, nicio activare. Statut UNDEMONSTRATED. Probe MXM_Ed71_probe.zip.

---

# MXM · Ediția documentară 70 · 27 decembrie 2026

## E258 — Inconsistența autorității de risc la admitere, revalidare și execuție

Continuitate ed. 69, blob 16a044312da74480d7baefcdc21d32b1ca5a9ac3. Cod inspectat la main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. OWNER_SPEC blob 2306b83383c559279b079d126e54dcf8478a2020 reconfirmat. Obligații OWNER: capital comun continuu, DD strict sub 30% incl flotant și costuri, Held+Pending, revalidare la fill, paritate, fără relaxări neautorizate. Parametrii interni auditați nu sunt automat arbitrari sau eliminați.

### E258-A — Discrepanță de implementare confirmată

Core NativeContinuousRiskAllocator.cs (blob 21e2b2229f494887fc72063a81befd31bfac2426), L374–379, L418, L543–559, L648–670: floor = (0,70 + 0,02) × Peak; WCL candidat = stop + slippage + gap efectiv + costuri; factor cap = 0,40 × (E − floor). Gap efectiv aplicat indiferent de CanCrossClose (L358–366).

Core CleanSlateFillRevalidator.cs (blob 33ec94ba72741ab437dfa8c82c76228ba9425a83), L194–233: comentariul declară floor 0,72 × Peak, dar L196 multiplică numai FloorFraction = 0,70; L212 folosește max(stopDist, fillPrice × effGap) + slip, față de suma stop + gap a alocatorului. Costurile revalidatorului includ suplimentar conversie/finanțare atunci când aplicabile. Nu generalizăm că revalidatorul subestimează orice tranzacție reală; în cazul fără aceste componente diferența este exactă. Nu se modifică protecțiile. 

Contraexemplu sintetic determinist, transcriere Python cu Decimal a formulelor din cod, nu execuție nativă C#. E=Peak=300 EUR, carte goală, 1000 unități (minim=maxim), cv=1, intrare LONG 1,0000, SL 0,9880, rezervă slippage 0,0002/ unitate, comision 0,0005 EUR/unitate per sens, gap efectiv FX 2%, spread 0,0001, marjă 30 EUR, swap și conversie 0 în scenariul sintetic, predicție brută 0,01 EUR/unitate, cost la decizie 0,002 EUR/unitate, sigma 0,01, scor pozitiv. Frontier 3589 unități. Cotație la fill Bid 1,0009 / Ask 1,0010; drift 0,1%, sub plafonul implicit 0,5%; stop neîncrucișat; marjă și NET actualizat (+7,70 EUR în acest exemplu) valide.

| Etapă | Floor EUR | Cap factor EUR | WCL nou EUR | Verdict condiționat |
|---|---:|---:|---:|---|
| Admitere la prețul 1,0000 | 216 | 33,60 | 33,20 | trece |
| Revalidare conform codului actual | 210 | 36,00 | 21,22 | trece |
| Revalidare la 1,0010 cu aceeași formulă de risc ca la admitere | 216 | 33,60 | 34,22 | factor cap depășit |

Diferență WCL la fill 13 EUR. Buffer 6 EUR dispărut din formula floor-ului. Ambele discrepanțe pot individual permite acest exemplu (21,22 < 33,60; 34,22 < 36,00). Oportunitatea este inițial eligibilă la nivelul allocatorului și cap-ului unificat C1, dar nu mai este la noua cotație dacă invariantele acelei autorități se păstrează. Acesta este un contraexemplu pentru contractul revalidatorului, nu raport de ordin real, pierdere efectivă sau depășire DD istorică. 

### E258-B — Stocul Held+Pending folosește două rezerve diferite

NativeContinuousRiskAllocator.WorstCaseLoss(exposure), L427–437, este helper de bază: gap doar dacă CanCrossClose. EffectiveWorstCaseLoss L543–552 adaugă rezerva efectivă care include flash-gap. Evaluate utilizează EffectiveWorstCaseLoss, nu helperul de bază (L621–625). În schimb:
- MxmCloud.CleanSlate.cs blob e57a28db382fd44fa1a912d0a0cfeb1c24c98b70 L1005–1022, L1074–1077, L1091–1097 folosește WorstCaseLoss pentru runningHeldPendingWcl și runningFactorWcl înaintea verificării dry-run; după fiecare intent adaugă WCL din revalidator.
- CleanSlateReplayRunner.cs blob 3a05766caf7d5d28bc29a98c29dd6aa6c237f350 L1706–1711 și L1745–1747 folosește HeldPending din Evaluate dar existingFactorWcl din helperul de bază.
- CleanSlateCloudStatelessAdapter.cs blob 09383fd28ac39e0fb5e4bf75e01b9a03f790deee L2009–2014 și L2049–2051 aceeași diferență.
- Exemplu Held sintetic cu 1000 unități, ref 1, stop 0,988, slip 0,0002, cost close 0,50 EUR, canCross=false și gap declarat 0: helperul de bază 12,70 EUR; WCL efectiv FX 32,70 EUR; diferență 20 EUR; comision intrare deja plătit, exclus în Held. Validitatea situației în date reale depinde de valorile efectiv furnizate și ramura atinsă. Niciun ordin real.

### E258-C — Wave2 nu exercită același contract de fill

research/wave2eval/Program.cs blob 922c2c36dd39bf7bd9c6dd472144dac6974a66ac L3365–3401: H1 Phase B2 verifică existența și valabilitatea cotației M5, contabilizează comision/slippage și deschide poziția la fill. Stopul este reconstruit în jurul prețului efectiv (fill ± distanța inițială), în timp ce revalidatorul Core consultă StopPrice al cererii și verifică stop-side. Nu apare un apel CleanSlateFillRevalidator în acest bloc. Nu am reconstituit toate căile M30/M15 sau toate efectele ulterioare ale FloorGuard. Paritatea integrală a traseului decizie→fill→protecție nu poate fi dedusă din similitudinea alocatorului. Rezultatele Dev nu certifică fill-ul de producție.

### E258-D — Separarea limitelor și interpretarea corectă a respingerilor

C1 unified cap folosește 0,40 × room (ExpC1CausalConstraintCleanup.cs blob 57faec5a8611a99842b63dc283bbd0b905576ef8 L169–179 și L281–285); în Wave2 C1 ON nu aplică multiplicatorul DD (ExpC1Flags.cs blob 5fbf7305f2378a2e1fe31756d5223843bc68598e L93+), declarat pentru paritate. Mai vechiul cap stress min(0,55 × room, 0,15 × E) la m=1 este dominat de cap-ul factor 0,40 × room pentru E≤Peak deoarece room≤0,28×E, deci ≤0,112×E. Cu alte multiplicatoare concluzia se reverifică. C1 pre-cap WCL unificat este necesar cel mult ca test timpuriu al limitei individuale deja implicate de factor, iar un reject pre-cap nu demonstrează posibilitatea unei admiteri prin eliminarea sa. Tier stop include spread suplimentar, deci nu îl declarăm universal redundant.

Capital minim aritmetic pentru un WCL de lot minim fix X, fără expunere existentă, cu peak fix 300 până la recuperare: E ≥216+2,5X. Pentru X>33,60 EUR, capitalul și peak-ul trebuie să crească împreună; minim E=X/0,112. X=30 →291 EUR; 32→296; 33→298,50; 34→303,5714; 36→321,4286. Frontiere condiționate; modificarea prețului, contractului, WCL, marjei și factorilor schimbă valorile. Nu propunem capital suplimentar sau reset; ținta OWNER este capitalul unic inițial de 300. 

ED60 authentic run 51965779554, exp_q1_report.json SHA256 verificat. p7 rejectedQuality:
| Braț | Stress WCL n / mean shadow NET bps | Stop cap n / mean shadow NET bps |
|---|---:|---:|
| V2 C1 ON | 169 / +10,0474 | 28 / −22,5496 |
| B C1 ON | 171 / +20,8432 | 29 / −8,3099 |
| V4G | 115 / +12,8343 | 34 / −23,3283 |

Shadow nu este ciclul monetar comun, posibile suprapuneri, pre-cap reject nu certifică fezabilitate; pozitivitatea acestuia motivează screening de instrumente cu granularitate compatibilă, dimensionare corectă și îmbunătățirea identificării oportunităților, nu relaxarea riscului. Nu însumați brațele ca eșantioane independente.

### Recomandare la reluarea autorizată

CTRADER + COORDINATOR: fixați o singură autoritate matematică de WCL pentru Held/Pending/candidat/fill/floor guard în Core, cu aceeași compoziție justificată a costurilor și identitate de buffer, factor, gap, stop și marjă, conservând protecția cea mai strictă. Expuneți evaluatorul de risc efectiv comun către apelanți; nu reutilizați helperul de bază ca autoritate. Revalidați după schimbarea prețului, marjei, costului și stării cărții, inclusiv volume/intenții concurente. Nu schimbați strategia de stop la fill fără un contract explicit și dovezi.

Test nativ obligatoriu pentru contraexemplul matematic, ambele direcții, cu/ fără CanCrossClose, Held + Pending, factor comun și factori distincți, gap peste/sub floor, fill favorabil/advers, multiple fill-uri. Instrumentați delta de risc decizie→fill și motivele fiecărei diferențe. Reconciliere offline Core–Replay–Cloud–Wave2 pe aceleași cotații, fără LIVE/DEMO/Cloud, apoi efect economic autentic în Dev. Nu blocați cercetarea QUANT paralelă (E257/E259) de refactorizare; nu proclamați reparația economică doar pe baza testelor structurale.

E258: diferențele de cod și contraexemplele aritmetice confirmate, impactul monetar istoric și testele C# native rămân deschise; nicio modificare main/cod executabil, nicio reluare Grok. Statut UNDEMONSTRATED. Probe MXM_Ed70_probe.zip.

---

# MXM · Ediția documentară 69 · 27 decembrie 2026

## E257 — Calibratorul poate bloca învățarea inclusiv pentru un flux profitabil

Continuitate ed. 68, blob 7320528acc946b090ee3b2868ba4e8ce904a234f. Cod citit la main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. CausalOnlineEdgeCalibrator.cs blob ea5ac9dd08629e7abaa20a23e7fec52028bf7513; research/wave2eval/Program.cs blob 922c2c36dd39bf7bd9c6dd472144dac6974a66ac, L519–523, L1781–1801, L2594–2606, L3215–3227, L3319. ExpEd60Forensic.cs blob 00bf8dbc246177b0f6c83d8f5c50e422d24615d6. E257 aprofundează E252 și E255; nu este reluarea analizei de numărare a respingerilor.

### Mecanism matematic demonstrat din implementare

Wave2 folosește lambda=0,96, n0=20, mu0=0, z=0,25 și varianță prior 25. Greutatea bucketului se actualizează numai la observații: w_n=0,96*w_(n-1)+1; limita 25. c=w/(20+w). Media EB este c*media brută observată. În cazul unei predicții constante, varianța predicției este zero, deci alpha=0. Înaintea penalizării de incertitudine estimarea internă este c²*media brută observată, deoarece codul aplică încă o dată factorul c mediei EB. Multiplicatorul asimptotic pentru acest caz este (25/45)²=0,308642. În exterior există încă o tranziție între brutul necalibrat și estimare, p=min(10,w)/10. Trust-ul poate reduce suplimentar estimarea. Când nu există observații maturizate se folosește integral brutul necalibrat (p=0). Nu există trecere de timp în recurența w, numai observații.

Exemplu sintetic de falsificare, ales pentru simplitate și apropiere de ordinul de mărime FX, nu parametri noi pentru producție. Fiecare candidat dintr-un bucket izolat prezice +10 bps brut și, dacă este executat, realizează exact +10 bps brut; cost total fix 2,30 bps; trust=1; toate celelalte filtre presupuse favorabile; observația se maturizează înaintea următoarei decizii. Profitul realizabil ipotetic este +7,70 bps la fiecare oportunitate. Transcriere independentă Python a formulelor C#, nu test nativ executat.

| Observații maturizate | w | Estimare internă bps | Estimarea folosită bps |
|---:|---:|---:|---:|
| 0 | 0 | 0 | 10 |
| 5 | 4,615683 | 0,124501 | 5,441783 |
| 9 | 7,686650 | 0,568877 | 2,750626 |
| 10 | 8,379184 | 0,674792 | 2,186237 |
| 13 | 10,294966 | 0,970281 | 0,970281 |
| 30 | 17,653559 | 2,049662 | 2,049662 |
| 60 | 22,841192 | 2,712106 | 2,712106 |
| 1000 | 25 | 2,962194 | 2,962194 |

În bucla izolată cu învățare exclusiv din execuții, din 1000 propuneri identice se execută primele zece. A 11-a este respinsă; starea nu se schimbă și următoarele 989 au aceeași respingere. Valabil chiar cu toate observațiile executate pozitive și predicția perfectă. Dacă primim 60 observații dintr-o sursă independentă, estimarea ar trece iar peste cost, dar nu pot apărea din acel flux blocat. Aceasta demonstrează existența unei stări absorbante condiționate de sursa de informații, fără a demonstra că același bucket real a urmat exact această traiectorie. Alte instrumente/episoade din același bucket pot debloca. R1 și D2 au fost anterior testate fără calificare și rămân OFF. Nu se reactivează din acest argument.

### Legătura cu economia reală: FX B2 ED60

Recalcul din allocatorInputDecomposition, ED60 run 51965779554, cu verificare SHA256 pentru 5 rezumate native. Medii ponderate după numărul evaluărilor, nu după tranzacții/volum. Această populație este după filtrele anterioare allocatorului. Pentru V2 toate cazurile NO_NET_EDGE din FX B2 sunt atribuite mecanic EDGE_CALIBRATOR_SHRINK, trust mediu exact 1.

| Interval | Evaluări V2 FX B2 | Respingeri NO_NET_EDGE | Brut necalibrat bps | Brut final estimat bps | Cost estimat bps |
|---|---:|---:|---:|---:|---:|
| nov–dec 2024 | 110 | 17 (15,45%) | 9,00888 | 4,52366 | 2,19038 |
| ian–apr 2025 | 295 | 139 (47,12%) | 9,90603 | 3,00730 | 2,36580 |
| mai–sept 2025 | 447 | 349 (78,08%) | 8,23843 | 1,00927 | 2,24627 |

Ponderea medie a tranziției p crește 0,54372 → 0,78036 → 0,89187. V4G mai–sept: 438 evaluări, 236 respingeri, brut necalibrat 8,24178, brut final 2,28264, cost 2,25299. B C1 ON mai–sept: 451, 352, 8,25222, 0,99754, 2,24344. Diferențe de selecție și de traseu economic între brațe. Cele 141/119/90/144/95 observații calibrator (V2/V4G/V2 C1 OFF/B C1 ON/B C1 OFF) coincid cu numărul de poziții raportat pentru brațele respective; 0 ignorate ca viitoare. Nu echivalează cu validarea acurateței.

Deja cunoscut: regimul recalculat la ieșire în Program.cs L1790–1797 (recitit la main actual), în timp ce interogarea la intrare folosește regimul curent L3212–3224; D2 înregistrează regimul de la decizie L3319. Nu rebranduiți observația veche ca descoperire nouă. Cauzalitatea actuală nu exclude creditarea către un context diferit. Mid-to-mid shadow nu alimentează calibratorul, dar continuă să alimenteze unitEconAdapter. Nu confundați cele două canale.

### Remediere de investigat și criterii de falsificare

- Core/QUANT: adăugați test nativ determinist cu scenariul pozitiv omogen, apoi cu fluxuri mixte/negative și diverse costuri; verificați conservarea dovezii fără impunere de tranzacții. Reevaluați teoretic dacă dublarea contracției priorului are justificare, cum trecerea progresivă poate deveni non-monotonă chiar pe observații identic pozitive, și dacă regresia pe covarianță este bine identificată. Nu înlocuiți scorul cu brutul necalibrat, nu ridicați artificial avantajul estimat și nu ajustați pragurile în funcție de NET istoric.
- Mai întâi instrumentați pasiv pe același flux: cheie clasă/familie/TF/regim de intrare și ieșire, w, c, alpha, EB mean, penalizare, rezultat brut exact, cost, net, maturizare, ponderare, observator sursă și decizie finală. Distingeți un bucket cu experiență puțină de unul în care oportunitățile s-au deteriorat. Evaluați și perioadele inactive. Corelațiile și suprapunerile trebuie tratate.
- Candidat principial de comparație: o singură aplicare coerentă a contracției către prior, cu incertitudine și continuitate, comparată pasiv cu modelul actual. Separat, experiențe contrafactuale realizabile, condiționate de decizie și de politica completă de exit, cu cost și fezabilitate. Eșecurile R1/D2 anterior rămân în patrimoniu. Nu propunem resetare periodică a stării și nici schimbarea regulilor OWNER pentru reutilizarea datelor.
- Comparați precizia pe aceleași oportunități maturizate înainte de orice test decizional; apoi pe capital comun continuu 300 EUR, aceleași date Dev, NET, DD, cicluri distincte, recurență, oportunități deplasate, cost și paritate Core–Replay–Cloud. Nu presupuneți că reducerea respingerilor este profit. Actualizarea stării trebuie să rămână strict cauzală și reconstructibilă în cBot stateless.

Demonstrație structurală E257 finalizată în Python; validarea efectului financiar real și a unei remedieri rămâne deschisă. Nicio schimbare de cod executabil, nicio activare și nicio repornire a agenților. Statut economic UNDEMONSTRATED. Probe: MXM_Ed69_probe.zip (script, rezultate, rezumate verificate, surse relevante fixate la commit).

---

# MXM · Ediția documentară 68 · 27 decembrie 2026

## E255 — Unde se pierde recurența săptămânală

Referință main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Date Dev expuse din rulările 51965779554 (ED60), 51993046785 (V5), 51944007725 (V4). Verificat SHA-256 pentru 11 native_summary.json față de manifestele proprii. Ferestre eligibile identice, 47 chei UTC în cleanSlateFitness.eligibleWeekRoundTrips. La cele cinci brațe ED60 fiecare săptămână coincide cu expEd60Forensic.weeklyFunnel.hard21EligibleExitsByExitWeek. Nu extrapolați la 12 luni active.

Test retrospectiv. Alegând în fiecare săptămână maximul observat între cele 11 brațe independente obținem 203 cicluri, din care 202 contribuie la ținta de 987 după plafonare la 21/săptămână. Lipsesc 785. Numai săptămâna din 11 noiembrie 2024 atinge pragul. După primele patru săptămâni, maximul săptămânal între brațe are mediana 3 și nu depășește 9 în niciuna dintre cele 43. Chiar și numărând toate ieșirile din cele 11 istorii cu duplicate, 29 săptămâni rămân sub 21, deficit cumulat 351. Aceste teste delimitează ce poate recupera simpla selecție din închiderile înregistrate. Nu constituie portofolii executabile sau limite pentru o nouă simulare cu alte intrări și stare comună.

| V2 control | Candidați/săpt. | Deschideri/candidați | REJECT_NO_NET_EDGE/candidați | Respingeri stress WCL/candidați |
|---|---:|---:|---:|---:|
| Primele 4 | 61,50 | 56/246 (22,76%) | 16/246 (6,50%) | 14/246 (5,69%) |
| Următoarele 43 | 59,00 | 81/2537 (3,19%) | 1479/2537 (58,30%) | 155/2537 (6,11%) |

Schimbarea persistă la separarea 9/38 săptămâni (77/487 vs 60/2296 deschideri). Segmente descriptive, alese după observare. Motivele sunt contoare de decizie, nu partiții garantat exclusive. În cele 29 săptămâni identificate retrospectiv V2 are 1582 candidați, 28 deschideri, 1046 respingeri NO_NET_EDGE. V4G are 1593, 30, respectiv 638 și 341 STOP_GEOMETRY_CLAMPED. Scăderea unui tip de respingere poate coincide cu mutarea blocajului.

7 aprilie 2025 UTC, singura săptămână cu zero cicluri în toate brațele. V2 are 17 candidați, 9 respingeri NO_NET_EDGE, 5 granularitate, 3 prag minim XIXA. V4G are 17 candidați, 14 stop limitat și 3 granularitate. B C1 ON deschide o poziție în acea săptămână, închisă ulterior. Nu confundați fluxurile de intrare și ieșire. Pozițiile anterioare pot contribui la săptămâna curentă.

## E256 — Ce aduce extinderea de la 17 la 34

Sume semnate din expAb.symbolMonthExitReason.rows, confruntate cu netEur, aceleași 17 simboluri de referință ca ED60 V2. Diferențe între execuții, fără atribuire cauzală exclusivă universului.

| Braț | NET pe cele 17 inițiale EUR | NET pe celelalte EUR | Total EUR | Cicluri eligibile | Săptămâni zero |
|---|---:|---:|---:|---:|---:|
| V2 | 43,7714 | — | 43,7714 | 137 | 9 |
| UX V2 C1 ON | 53,9548 | 0,0787 | 54,0335 | 145 | 15 |
| V5U | 21,6853 | 3,6546 | 25,3399 | 154 | 13 |

UX față de V2 câștigă 10,2621 EUR, din care 10,1834 pe vechiul grup. EURJPY +11,142 și JPN225-F +10,464 coexistă cu HK50 −10,220 și USDJPY −5,937. UX ridică numărul de cicluri în 12 săptămâni, egalează 25 și scade în 10. Pierde șase săptămâni active și nu acoperă niciuna dintre cele nouă goale. V5U față de UX acoperă cinci și pierde trei. Separarea 17+17 diferă de analiza celor nouă instrumente activate în V5U. Contribuția directă modestă în UX nu exclude valoare informațională sau efecte de capital.

## Teste de discriminare la reluarea autorizată

1. E257. Pentru fiecare propunere înaintea filtrelor logați cheia stabilă, familia, orizontul, costul, avantajul brut și net estimat, numărul de observații maturizate, starea adaptivă, prima respingere și rezultatul contrafactual maturizat ulterior. Comparați pe aceleași propuneri politica curentă cu scorul anterior adaptării calculat pasiv. Verificați întâi ordinea temporală. Distingeți schimbarea mixului de semnale, deteriorarea randamentului realizabil și o eventuală penalizare excesivă. Dacă respinsele suplimentare rămân negative după costuri, nu cereți relaxarea filtrului.
2. E256. Aceeași versiune, date și ordine deterministă, comparați universul restrâns, extins numai informațional, apoi extins și monetar. Refolosiți controalele identice verificate. Localizați prima divergență, apoi separați efectul semnalului de efectele asupra ordinii, marjei, WCL, equity și pozițiilor deplasate. Fiecare braț are un singur portofoliu continuu de 300 EUR.
3. E259. Pentru H1/H4/H8 contabilizați incremental ciclurile distincte în săptămânile deficitare și regresiile în rest, NET marginal după costuri, luni pozitive și DD inclusiv flotant. Nu selectați săptămânile după rezultat pentru activare. Nu creați tranzacții forțate. Păstrați toate protecțiile și paritatea Core–Replay–Cloud.

E255 și E256 rămân deschise pentru explicația cauzală. Statut economic UNDEMONSTRATED. Fără reluare Grok sau activări. Probe Library MXM_Ed68_probe.zip, rezumate selectate cu manifestele originale și script reproductibil.

---

# MXM · Ediția documentară 67 · 27 decembrie 2026

## E253–E254, prima analiză pe cicluri consolidate și distanța inițială a stopului

ED60 51965779554, exp_q1_report.json, expEd60Forensic.phenomena[arm].p6_geometry.rows. Suma pozițiilor și NET reconciliate cu fiecare braț. Gruparea după existența unei reduceri este retrospectivă. Numărul de reduceri diferă de numărul pozițiilor.

| Braț | Poziții cu reduceri | NET ciclu întreg EUR | din care reduceri | din care rest | Poziții fără reduceri | NET fără reduceri pe acest grup |
|---|---:|---:|---:|---:|---:|---:|
| V2 | 18 | 39,827 | 37,715 | 2,112 | 123 | 3,944 |
| V4G | 13 | 45,401 | 43,747 | 1,654 | 106 | 8,744 |
| V2 C1 OFF | 20 | 38,326 | 35,424 | 2,902 | 70 | −40,115 |
| B C1 ON | 14 | 36,214 | 34,101 | 2,113 | 130 | 4,810 |
| B C1 OFF | 17 | 44,591 | 41,664 | 2,928 | 78 | −30,505 |

V2, 59 reduceri în 18 poziții. Doar 12,77% din poziții concentrează 90,99% din NET. În V4G 13/119 concentrează 83,85%. V2 C1 OFF→ON, grupul fără reduceri trece de la −40,115 la +3,944, variație +44,059 din +45,560 EUR. Componența și dimensiunea grupurilor se schimbă. Nu atribuiți diferența mecanic reducerii sau C1. O poziție trebuie să supraviețuiască și să atingă condițiile de reducere pentru a intra în grup. Revedeți orice calibrare pe rest folosind numărul de poziții afectate și greutatea lor economică. Nu numărați reducerile ca noi cicluri.

V2, subsetul celor 31 poziții cu MFE executabil H1 ≥20 bps și rezultat executabil ≤0 cumulează NET −19,082 EUR. Raport MFE/D0 sub 0,25: 9 poziții −7,164. Între 0,25 și 0,5: 15 poziții −5,793. Între 0,5 și 1: 7 poziții −6,125. Pragul 0,5 D0 poate atinge doar șapte din acest subset pe traiectoriile observate, nu 31. Nu rezultă un profit recuperabil de 19 EUR. V4G 21 poziții −13,177 EUR. Verificați întreaga populație inclusiv câștigătoarele tăiate prematur și execuția următoarei cotații. Pentru lot unic separați menținere vs ieșire integrală când avantajul rezidual după costuri devine insuficient, fără ordine fracționare imposibile. Mai întâi diagnostic pe aceleași intrări înaintea primei divergențe, apoi evaluare pe portofoliu comun cu riscul și oportunitățile deplasate. Nu repetați V5R care intervine după parțială. E253–E254 rămân deschise, fără recomandare de activare.

---

# MXM · Ediția documentară 66 · 27 decembrie 2026

## E252 continuare — separarea motoarelor și calitatea oportunităților respinse

Audit extern pe main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. Recalcul din exp_q1_report.json ED60 (51965779554) și V5 (51993046785), verificat SHA256SUMS, plus rezumatele native. Ledger-ele sigilate nu au fost decriptate. Rezultatele sunt expuse, diagnostice. E252 rămâne parțială pentru contrafactualul finanțat. Nicio activare.

### Rectificarea ediției 64 și a interpretării raportului QUANT

Am reconciliat exact +2753 în expAbC1V5.perSymbolDynamicMonetaryRoleNetWinRateCycles, rejectionsByFinalReason, motiv EXEC:REJECT:REJECT_NOT_IN_EXECUTABLE_UNIVERSE:REJECT_EXPC1_CANDIDATE_MIN_LOT_WCL_OVER_UNIFIED_POSITION_CAP. Este diferență de număr agregat, nu număr de oportunități unice pierdute identificat prin împerechere.

| FX4 | EXEC UX→V5U | REJECT_TWO_TIER_STRESS_WCL_CAP UX→V5U | NET UX→V5U EUR |
|---|---:|---:|---:|
| EURUSD | 55→810 | 0→3 | 17,42→14,80 |
| GBPUSD | 522→1784 | 2→84 | 17,18→−14,67 |
| EURJPY | 35→310 | 0→4 | 6,91→−5,82 |
| USDJPY | 69→530 | 0→0 | 21,26→28,47 |
| Total | 681→3434 | 2→91 | 62,7760→22,7797 |

Cele +542 din ediția 64 sunt încă valabile pentru contorul de stres pe întreg universul (148→690). În FX4 acest contor crește cu 89, dintre care 82 GBPUSD. În ambele brațe FX4 emite 952 semnale Track B. 947→945 trec partiția, 5→7 rămân informaționale. Cicluri FX4 30→21. Efectul WCL este plauzibil, mai ales pentru GBPUSD. +2753 nu poate fi volumul de semnale Track B FX4 pierdute.

Explicația în cod. research/wave2eval/Program.cs L2630–2645 înregistrează executiveSet (în aceste brațe trackAPrA2ExecutiveAuthority.signalEngineMode = CompactAlpha), inclusiv digest, înainte de PistaBSignals. NativeExecutiveAuthority.cs L294–303 și 340–341 separă partiția de evaluarea pe candidat. ExpAbFlags.cs L185–211 generează semnalele Track B și le filtrează prin partition.IsExecutable(symbol), apoi returnează listele noi. ExpQ1PassiveRecorder.cs L91–115,228 folosește o cheie comună path, timp, simbol, orizont, direcție, fără familie la GetOrAdd, și ultimul element din Trail pentru final_reason. Un rând EXEC nu dovedește respingerea unei intrări Track B. Digestul executiv anterior substituției nu certifică singur paritatea deciziilor finale. Risc de atribuire, fără dovadă de dublare a ordinelor.

Acțiune diagnostică recomandată la reluare: pentru fiecare dintre câștigătoarele raportate ratate GBPUSD și EURJPY, identificați aceeași oportunitate Track B prin motor, familie, simbol, decizie, orizont, direcție. Urmăriți prima divergență, valorile peak, equity, WCL, marjă, ocupare, prag și starea calibratorului. Dacă oportunitatea a dispărut mai devreme, păstrați acea cauză. Folosiți un identificator distinct pentru sursa semnalului și un identificator de comparație comun între configurații. Verificați separat prima divergență în întregul portofoliu. În V6, demonstrați efectul rezervei pe intrări eligibile finanțate și costul oportunităților deplasate, fără relaxări.

### Ce arată comparația shadow

V2 ED60 p2. Dintre cele 1302 respingeri atribuite aritmetic calibratorului, 1295 au rezultat shadow maturizat, medie −5,2352 bps, 47,72% pozitive. Mediile pe această cauză sunt negative în toate cele cinci brațe ED60, pe populații dependente. Cele 1503 observații maturizate din toate canalele de memorie V2 au −8,89294 bps, interval raportat ajustat Bonferroni [−24,3113, +5,8220]. Include zero. Ipoteza preregistrată de eliminare a canalului dominant nu trece. Nu s-a demonstrat nici protecția perfectă, nici valoare recuperabilă prin eliminare.

ED60 p7. V2 are 169 respingeri la plafonul de stres cu +10,0474 bps shadow, toate marcate nefinanțabile la acel moment. Alte 136 respingeri la REJECT_BREAKER_MIN_VOLUME_XIXA_HURDLE au +6,08388 bps shadow și au trecut cele două plafoane minime. Aceasta nu înseamnă profit net finanțabil cu fricțiunile, ieșirile și concurența portofoliului. Nu relaxați breakerul. Cele 141 FILLED V2 au −15,3180 bps shadow, dar NET executat simulat +43,77 EUR. Populația și agregarea diferă de media globală ShadowReplay −7,847 bps și de contabilitatea EUR. FX4 +44,02 / +18,76 EUR sunt ale UX pentru porțiuni de 2024/2025, nu ale celor 141 V2 (+40,64 / +10,02). Raportați brațul și baza fiecărei cifre.

### Atribuirea avantajului V4G

ED60 p5, comparație V2→V4G reconciliată. Suma diferențelor NET native pentru oportunitățile executate în comun este −6,77517 EUR, diferența dintre contribuțiile celor exclusive +17,14921 EUR. Total +10,37404 EUR. Îmbunătățirea vine contabil din schimbarea selecției și a traseului portofoliului. Fără concluzie de superioritate universală a geometriei. Pentru V6 și transferul către produs separați rolul informației, selecția, volumul, capitalul ocupat, execuția și ieșirile. Protecții și obiective neschimbate.

---

# MXM · Ediția documentară 65 · 27 decembrie 2026

## Situație pentru reluare, audit independent transversal

Referință main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22. OWNER_SPEC blob 2306b83383c559279b079d126e54dcf8478a2020. V6 PR #1298 OPEN head 386259659e8587e6bf0d3e7883c397d025a70c98. Analiză statică a codului și recalcul independent pe șase native_summary.json reverificate față de SHA256SUMS din ED60 51965779554 și V5 51993046785. Ledger-ele sigilate nu au fost deschise. Nu este rulare nouă sau calificare. E252 și E253–259 rămân deschise. OWNER controlează repornirea.

### 1. Calendarul comun al portofoliului

Wave2Eval Program.cs L1640–1646,2397 formează reuniunea închiderilor H1 din toate simbolurile. În src/Mxm.Cloud/MxmCloud.cs L183–192 OnTimer apelează ObserveNative, OnBar apelează OnCleanSlateBar. În MxmCloud.CleanSlate.cs L351–400 observarea sincronizează registrul brokerului. L764–794 selectează Bars.Count−2 al graficului, L855–869 caută barele celorlalte instrumente pentru acel moment, L904–905 apelează EvaluateClosedBarTimestamp cu closedBarOpenMs. L732–756 reconstruiește istoricul pe timpii graficului, cel mult 257 indici în bucla respectivă, fără a demonstra că acesta este tot istoricul produsului. Diferență structurală de calendar pe traseele inspectate, independentă de alegerea alpha. Nu echivalați observarea contului cu apelul decizional.

Contraexemplu de proiectare, fără execuție Cloud. Univers constant FX și crypto, interval cu trei ore în care numai crypto are bare. Reuniunea conține trei timestampuri. Grila unui grafic FX fără bare în interval conține zero. Sincronizarea pe un timestamp deja selectat nu recuperează singură timpii lipsă. Aceasta nu demonstrează ordine pierdute sau lipsa protecțiilor brokerului. Test prioritar offline cu aceleași date, același univers explicit, grafice gazdă diferite, weekend, bare întârziate, reconectare și restart cu poziție deschisă. Comparați fiecare pereche simbol–timp, recența, intrările în management, WCL, starea adaptivă, prima decizie divergentă și motivul. Fără evaluări duplicate, date viitoare sau completări fictive. Infirmați riscul arătând un mecanism compensator complet sau echivalența pe grile divergente. Dacă se confirmă, sincronizare nativă pe reuniunea momentelor relevante, cu trecere o singură dată pe fiecare moment și separarea gestionării riscului de admiterea intrărilor. Măsurați costul memoriei, latența și recuperarea fără storage. Fără activări.

### 2. Cât de recurent este câștigul

| Configurație | NET EUR | Săpt. pozitive /47 | Săpt. zero cicluri | Mediană cicluri | NET minus cel mai bun ciclu | NET minus două luni complete maxime |
|---|---:|---:|---:|---:|---:|---:|
| V2 | 43,77 | 18 | 9 | 1 | 21,33 | 6,78 |
| V4G | 54,15 | 13 | 11 | 1 | 31,70 | 1,82 |
| UX | 54,03 | 16 | 15 | 2 | 31,59 | 6,63 |
| V5U | 25,34 | 18 | 13 | 2 | 2,90 | −16,74 |
| V5R | 47,28 | 14 | 16 | 1 | 24,84 | 4,28 |
| V5UR | 19,78 | 15 | 15 | 1 | −2,66 | −17,16 |

Săptămâni pozitive după PnL cicluri consolidate la închidere, nu randament mark-to-market. Concentrarea pe luni folosește variații monthEndEquityEur noiembrie 2024–septembrie 2025, 11 luni întregi, octombrie 2024 parțial rămâne în NET. Pentru cele șase cazuri, fără terminale excluse și cu NET reconciliat, maximul dedus = maxSingleTradeProfitShare × NET × PF / (PF−1), conform CleanSlateFitnessEvaluator.cs L487–608 și Wave2Eval Program.cs L260–291. Rezultă 22,441651 EUR în toate cele șase. Nu afirmăm același ID. În fiecare există și agregatul USDJPY HORIZON decembrie 2024 două componente +29,1945 EUR. Scăderile sunt sensibilități contabile retrospective fără realocare. Rezultatele expuse nu sunt confirmări independente. UX are 6/11 luni complete pozitive, V4G 5/11. Nu promovați pe baza NET singur.

### 3. Unde dispare frecvența

V2, primele 9 săptămâni eligibile vs ultimele 38, ordonate după începutul săptămânii. 487→2296 candidați (54,1→60,4 pe săptămână), 77→60 deschideri (8,56→1,58 pe săptămână), 89→1406 NO_NET_EDGE (18,3%→61,2% din fluxul brut). Raport deschideri/candidați 15,8%→2,61%. Raport de flux, fără potrivire individuală. V4G 489→2312 candidați și 59→56 deschideri. UX 84→61 cicluri la închidere. Separați mecanismul de respingere de calitatea reală a oportunităților.

V2, pe segmente calendaristice diferite de ferestrele săptămânale de mai sus, FX ajunse la allocator: 17/110 în 2024 și 488/742 în 2025 atribuite EDGE_CALIBRATOR_SHRINK prin regula mecanică ED60. În V4G 20/115 și 340/727. ObserveAllocator L3267 precede verificări suplimentare. Nu deduceți profit pierdut sau eroare doar din respingeri. Testați predicția brută vs calibrată pe aceleași oportunități, clase, regimuri de intrare și orizonturi, cu rezultate maturizate și erori pe luni. Urmăriți separat valoarea incrementală finanțată pe un portofoliu, incluzând oportunitățile deplasate și costurile adverse.

### 4. Ordinea de verificare la reluarea autorizată

Păstrați checkpointul și controalele V6. Reconciliere în paralel a celor 2753 evenimente și eligibilității rezervelor din ediția 64, test offline pentru calendar, diagnostic pentru conversia semnalelor. Folosiți testul V6 pentru atribuirea modificărilor Q/P. Nu atribuiți produsului rezultatele motorului Dev. Candidatul ales trebuie ulterior validat integrat cu prefix autentic, 12 luni efective expuse permise, capital unic, fără resetare, paritate la restart, contabilitate a fluxurilor în scenariul operațional separat, costuri adverse, DD global inclusiv floating strict sub 30%, HARD21 fără forțare, audit independent. Păstrați interdicțiile LIVE/DEMO/Cloud. Acest document nu declanșează reluarea.

---

# MXM · Ediția documentară 64 · 27 decembrie 2026

Audit transversal extern înaintea reluării. OWNER nu a repornit echipa. Referințe main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22 și PR #1298 deschis 386259659e8587e6bf0d3e7883c397d025a70c98. Recitire cod și agregări noi din native_summary.json ED60 (51965779554) și V5 (51993046785), probe și SHA în ediția 62. Fără cod executiv, execuții noi sau decriptare. E252 și direcțiile E253–259 rămân deschise.

## Obiectiv comun și diagnostic

Produsul de calificat este un singur cBot nativ stateless pe un portofoliu, cu autoritate economică comună, paritate decizională, 300 EUR continui în calificare, capital dinamic și fluxuri în operare, minimum 12 luni active consecutive, NET recurent după costuri inclusiv adverse, HARD21 în fiecare săptămână eligibilă fără forțare, DD global strict sub 30% inclusiv floating. Istoricul expus rămâne eligibil, generalizarea se raportează separat. Niciuna dintre configurațiile auditate nu demonstrează ansamblul.

1. Fluxul săptămânal. Intersecția expEd60Forensic.weeklyFunnel.rows cu cheile cleanSlateFitness.eligibleWeekRoundTrips. În V2, 2783 candidați bruți în 47 săptămâni, 44 cu cel puțin 21 candidați, maximum 17 deschideri într-o săptămână. 137 deschideri și 137 închideri în săptămânile eligibile, 987 închideri necesare, deficit 850. Cele 9 săptămâni fără închideri au avut 432 candidați, 304 NO_NET_EDGE, 69 GRANULARITY_FRONTIER, 24 TWO_TIER_STRESS_WCL_CAP și o admitere. V4G 2801 candidați, tot 44/47 cu minimum 21, 115 închideri eligibile pe aceste săptămâni. Candidații nu sunt independenți, profitabili sau finanțabili implicit. Separați fluxurile pe timp de intrare și ieșire. Pentru fiecare săptămână estimați câte cicluri distincte sunt executabile în comun după lot minim, suprapuneri, marjă, risc și costuri. Un plafon retrospectiv optimist sub 21 infirmă suficiența acelei configurații. Un plafon peste 21 nu probează selecție cauzală. H24 singur nu are o imposibilitate matematică generală demonstrată aici.

2. Atribuire UX→V5U. Suma expAb.symbolMonthExitReason pe cele patru FX scade de la +62,7760 la +22,7797 EUR (−39,9963). Restul portofoliului trece de la −8,7425 la +2,5602 EUR. Scăderea este confirmată. Cauza exclusivă raportată de QUANT rămâne de reconciliat. decisions.REJECT_TWO_TIER_STRESS_WCL_CAP pe toate simbolurile 148→690 (+542), REJECT_TWO_TIER_STOP_RISK_CAP 27→65. Cele +2753 raportate nu pot reprezenta creșterea contorului final de stres. Pot fi alte evaluări sau scenarii. Cereți numitor, etapă, ID unice, timp și prag pe fiecare caz. Păstrați lotul, regimul, costul și oportunitatea aliniate. Nici agregatele, nici două câștigătoare ratate nu stabilesc singure cauza exclusivă.

3. V6 factor P. Formula C1 confirmată de ExpC1Flags.cs 93–98, ExpC1CausalConstraintCleanup.cs 172–180, NativeContinuousRiskAllocator.cs 375–377. În PR Program.cs 3199 observă WCL înainte de testul preCapUnits. ExpAbV6.cs 170–226 stochează ultima valoare validă per simbol/familie/TF, apoi minimizează în clasa prioritară cu Ms <= closeTime. Nu văd condiție locală de actualitate, piață deschisă, confirmare actuală sau volum minim admis la selecția rezervei. Test sintetic propus: membru vechi 12 EUR imposibil de executat, membru curent 34, rezidual 20. Rezerva 12 lasă să treacă ordinul concurent, fără a păstra 34. Invers, rezervarea pentru o clasă indisponibilă poate bloca inutil capital. Verificați pe date reale vârsta, executabilitatea, rezerva utilizată și costul oportunităților deplasate. Nu presupuneți că testul echivalează cu pierdere măsurată. Separat, o clasă scutită poate conține mai multe simboluri concurente.

4. Învățare și contabilitate. Wave2Eval Program.cs 1751–1802, 1845–1846, 2594–2604, 3213–3226. V2 are 141 observații calibrator, 59 reduceri, 0 feed shadow direct. La ieșire, regimul este recalculat din volatilitatea disponibilă la închidere, predicția aparține intrării. În traseul R1 dezactivat, învățarea folosește rezultatul pe unitățile rămase, în timp ce NET contabil include reducerile. Aceasta poate fi intenționat o altă țintă. Măsurați migrația regimurilor între decizie și rezultat și biasul pe cicluri cu reduceri. Folosiți întâi observație pasivă și predicții înregistrate înainte de rezultat, separat pe intrări și pe gestiunea restului. Recitiți experimentul R1 negativ înainte de orice nouă testare. Nu reactivați automat R1, nu alimentați direct cu shadow nealiniat și nu eliminați calibratorul.

5. Produs. MxmCloud.CleanSlate.cs 645–685, 850–869 sincronizează deja mai multe simboluri. Vechea observație single-symbol trebuie restrânsă. Când lista e goală există fallback la symQuote, ASK istoric este reconstruit cu spread curent. Testați restart la două spreaduri curente și istoric identic, distingând reconstrucția istorică de costul curent legitim. CleanSlateCloudStatelessAdapter.cs 1705 și CleanSlateReplayRunner.cs 791 folosesc NativeExecutiveAuthority.Decide. NativeExecutiveAuthority.cs 206–227 selectează CompactAlpha, MacroMicro sau Intraday. În evaluare, Program.cs 2630–2645 intervine suplimentar PistaBSignals. Prezența clasei în Core nu dovedește același flux. Comparați prima decizie divergentă pe aceleași evenimente, costuri, volum, Held+Pending, adaptare, reducere, flux extern și restart, fără activare. Măsurați paritatea înainte de a atribui cBotului NET din Dev.

Prioritate recomandată la reluare: auditul V6 să păstreze controlul istoric și să distingă oportunități detectate, finanțabile, admise, deschise și închise. Urmăriți simultan diferența față de produs și deficitul săptămânal. Experimentul comparativ de 335 zile nu închide calificarea anuală. Fără relaxări sau mandat nou.

---

# Addendum independent — 27 decembrie 2026 · Ediția documentară 63

OWNER a solicitat suspendarea executivă controlată în seara de 26 decembrie și declară că nu a repornit echipa. Verificarea strict documentară GitHub arată main c2fdf9ff99a96d11a3547022d03de2dcfe82bc22 neschimbat, PR #1298 OPEN head 386259659e8587e6bf0d3e7883c397d025a70c98 publicat la 20:11:19 UTC (22:11 EET), CI 52002208180 SUCCESS. V6 experimental, implicit OFF, fără merge și fără evaluare economică identificată pe head. Q demotare clasă/familie/orizont pe baza evidenței cauzale cu Core defaults; P rezervă WCL min-lot pe baza priorității LCB, după gate-uri. Fereastra comparativă V6 fără prefix warm-up, explicit în PR. Integrările și rulările economice precedente neschimbate.

Colectări read-only finalizate, conform logurilor GitHub, fără simboluri eșuate:
- 51944484691 ADAUSD,DOGEUSD, 13 segmente, 26 dec. 22:17 EET, artefact 17933288218.
- 51980672310 prefix warm-up 25 simboluri, 2024-08-27..2024-10-01, 2 segmente, 27 dec. 00:54 EET, artefact 17940033755.
- 52003401235 prefix warm-up 13 simboluri (9 suplimente plus SOLUSD/XRPUSD/ADAUSD/DOGEUSD), aceeași fereastră, 2 segmente, 27 dec. 02:26 EET, artefact 17943789246. Planificare începută 27 dec. 00:54 EET. Nu se poate stabili dacă dispatch-ul era deja în coadă la mesajul OWNER. 38 simboluri distincte în cele două prefixe; disponibilitatea datelor demonstrată în colectare, conținutul/decriptarea/continuitatea și custodia durabilă nu sunt verificate aici, calificarea de 365 zile încă nedemonstrată. Rulările inspectate sunt finalizate; GitHub nu certifică lock-ul, procesele, checkpointurile sau toate activitățile locale.

Observație pentru V6 (ipoteză de audit, nu defect confirmat): raportul QUANT trimis de OWNER atribuie canibalizarea V5U pragului dinamic individual 0,40×(E−0,72×Peak), iar P din PR verifică separat E−Floor−HeldPending−WCL_new < r*. Dacă Floor=0,72×Peak și cap-ul individual este exact formula raportată, exemplu sintetic E=330 EUR, Peak=350 EUR, HeldPending=0, WCL_new=10, r*=34: headroom rezidual 68≥34, deci P nu respinge, deși cap-ul individual este 31,2<34 și candidatul prioritar este momentan nefinanțabil. Rezervarea agregată nu garantează menținerea eligibilității individuale. Verifică sursa formulei, premisa, impactul asupra peak/equity și evoluția eligibilității priority tuple; izolează efectul indirect al evitării pierderilor de simpla rezervare. Nu propune relaxare. Q trebuie verificat pentru readmitere la regimuri noi și efect asupra HARD21, fără eliminare retrospectivă de clase. Rămâne UNDEMONSTRATED. E252–E259 rămân deschise; nicio intervenție executivă.

---

# Addendum independent — 26 decembrie 2026 · Ediția documentară 62

Audit extern documentar al ED60, UX și V5. Continuă E252; E253–E259 nu sunt declarate închise. Fără intervenție executivă. Main observat c2fdf9ff99a96d11a3547022d03de2dcfe82bc22, CI 51993034835 SUCCESS. PR #1295 (custodie reluată), #1294 (Ed60, familie UNKNOWN), #1296 (prefix warm-up), #1297 (V5) integrate. OWNER_SPEC nu cere istoric neexpus de 12 luni.

Probe autentice: 51965779554 (ED60), artefact 17920020794 SHA256 b43964cb3ec85d6a2925928375bc35dd114765323127e798d904a9268afe03f0, 131/131 intrări verificate; 51993046785 (V5), artefact 17930507356 SHA256 ff52110ec844a92d93ed5272c250657b94d37728bd3766a5ea3bf1b395a83139, 154/154 intrări verificate. Rezumate native, ledger-ele private rămân sigilate. 51947592825 și 51958373101 UX reușite, identitate NET +54.033490, 151 cicluri, control UX reprodus în V5. #1295 a tratat inconsistența runId între chunk-uri reluate și rularea curentă, cu verificări fail-closed; rezerva de proveniență a lanțului reluat descrisă în PR. #1296 permite prefixul 2024-08-27..2024-10-01, dar planurile celor patru evaluări citite nu îl activează; 365 zile active încă nedovedite. 

### ED60 — confirmarea și aprofundarea E252
Toate cele cinci brațe ED60 reproduc NET/cicluri de referință când comparabile, B/V2 C1off sunt distincte (14.086392/95 vs −1.788978/90). FamilyIntegrity zero UNKNOWN și idChainClosed true în toate 5. V2: 144 admiteri, 141 poziții efective închise, 2 crossed fill quote + 1 no next executable quote; reconcilierea telemetrică confirmată. Clasificarea mecanică NO_NET_EDGE din allocatorInputDecomposition (primul canal a cărui eliminare face comparația pozitivă în aceeași stare, nu contrafactual economic finanțat): V2 1510 = 1302 EDGE_CALIBRATOR_SHRINK (86.23%), 194 XIXA_TRUST_MULTIPLIER (12.85%), 14 STOP_TAIL_COST_MEMORY (0.93%); 2025 1233/183/14. V4G 891 = 723/155/13. V2: 31 poziții MFE>=20 bps ieșite <=0, toate BE nearmat și volum sub 2 loturi minime, 24/31 MFE sub 0,5D0. Acest lucru susține investigația cauzală a calibrației și geometriei, fără relaxarea filtrului din simpla numărare; testați precizia/recuperarea la regim, experiențe contrafactuale cu cost și capacitate, alocare în portofoliu, mecanismul de actualizare și ponderare. Verificați ce observații antrenează calibratorul și distribuția pe clase, orizonturi și decizii, nu considerați scorul brut profit realizabil.

### UX și V5 — contribuția portofoliului
| Braț | NET EUR | Cicluri | DD anvelopă % | HARD21 | Până la 31 dec. EUR | 2025 ian–sept EUR |
|---|---:|---:|---:|---:|---:|---:|
| UX_V2_C1on | 54.033490 | 151 | 6.5370 | 0/47 | 37.328974 | 16.704516 |
| V5U | 25.339900 | 160 | 8.9724 | 1/47 | 21.968609 | 3.371291 |
| V5R | 47.284533 | 142 | 6.1389 | 0/47 | 39.237164 | 8.047369 |
| V5UR | 19.780160 | 153 | 8.9256 | 1/47 | 23.713042 | −3.932883 |

UX vs V2 17: +10.262112 NET, +10 cicluri, DD 6.537% vs 6.916%, 2025 +16.704516 vs +1.569347; rezultat promițător pentru persistență, încă 0/47, 335 zile active. V4G +54.145421 rămâne maximul nominal recent, dar DD mai mare și 119 cicluri. Nicio configurație nu domină toate criteriile.
#1297: nouă simboluri unknown înainte de U (AUDUSD, AUS200, GER40, NAS100, NZDJPY, NZDUSD, UK100, US30, USDCAD); B2 Confirm() respingea unknown, conform diagnosticului PR. U schimbă clasă de semnal și factori comuni, sizingAssetClass rămâne unknown, deci nu este corecție completă a clasificării și nu poate izola rolul semnalului de efectul factorilor. V5U/UR ating 21/22 cicluri în aceeași săptămână 2024-11-11, 1/47, nu sistemic; 13/15 săptămâni zero. V5R 16 aplicări BE rest după reducere, −6.748958 EUR vs UX. 
Independent, sumarea expAb.symbolMonthExitReason pe cele nouă simboluri U: +6.214035 EUR (AUDUSD +5.813; AUS200 −2.815; NZDJPY +2.732; NZDUSD +0.485; rest zero contribuție în acest tabel). Dar restul universului scade de la +54.033490 la +19.125864 (−34.907626), total −28.693591. În UR aceleași +6.214035, rest +13.566124. Nu atribui deteriorarea exclusiv competiției pentru capital: factorii comuni modificați, schimbări de traiectorie și selecție sunt confundați. Cere perechi oportunități comune, trasee de alocare și cap-uri, separă completarea clasei de gruparea factorilor, testează rolul informațional vs monetar și urmărește o autoritate economică comună cu metadata contractuală coerentă. Nu exclude retrospectiv simbolurile noi și nu promova U/R pe baza HARD21 izolată.
Colectare 51944482603 SOLUSD/XRPUSD finalizată, 13 segmente, 0 failedSymbols, artefact 17922364931. 51944484691 ADAUSD/DOGEUSD în curs, 51980672310 în așteptare la observație. Nu certifica starea tuturor agenților din aceste rulări. Rezultatele rămân DEV_WAVE2EVAL_ONLY, UNDEMONSTRATED, zero OOS declarat; nu se introduce cerință OOS obligatorie.

---

# Addendum independent — 26 decembrie 2026 · Ediția documentară 61

Observații asupra V4, fără închiderea E252–E259 și fără modificări executive. OWNER a reluat activitatea Grok. Regulile OWNER_SPEC privind istoricul expus rămân intacte.

- PR #1293 integrat 11:54:20 UTC, main e1661f70a4d0428c2018897d50a4588d85df7b37; CI 51943979892 SUCCESS. Rulare Dev 51944007725 SUCCESS, artefact 17911481153, SHA256 ZIP 49159ae5c7d31cd3c206654353b26937847890d1f0071891cc10980d9adce12e; 110/110 intrări manifest verificate independent. Tabel extras din native_summary.json. Cifre rotunjite; DD al anvelopei raportate, nu certificare independentă a limitelor. Fereastra de evaluare 335 zile, OOS 0, UNDEMONSTRATED.

| Braț | NET EUR | Cicluri | DD anvelopă % | HARD21 | Săpt. elig. zero | Până la 31 dec. 2024 EUR | Ian.–sept. 2025 EUR |
|---|---:|---:|---:|---:|---:|---:|---:|
| V2 | 43.771379 | 141 | 6.9156 | 0/47 | 9 | 42.202032 | 1.569347 |
| V4P | 41.328211 | 129 | 9.7495 | 0/47 | 15 | 51.508644 | -10.180433 |
| V4G | 54.145421 | 119 | 10.7497 | 0/47 | 11 | 47.659860 | 6.485561 |
| V4PG | 45.295509 | 115 | 8.6690 | 0/47 | 12 | 49.625046 | -4.329537 |

V4G reproduce un avantaj marginal +10.374042 față de V2 (23.70% NET), −22 cicluri, +3.8341 puncte procentuale DD, max săptămânal 12 vs 17, PF 1.44517 vs 1.36875. BRUT 71.5612 vs 54.7035, swap +0.4442 vs +6.5949. V4G rămâne concentrat temporal (88.02% din NET până la final decembrie), 6.485561 EUR în următoarele 273 zile. V4P pierde 2.443167 EUR, PG vs G −8.849912 EUR, interacțiune pachet P × G −6.406744 EUR. P include și activarea V3A classFamilyHorizonPooling, pe lângă persistența statisticii după cooldown; configurația V3A fusese neutră în experimentul precedent, dar nu izolează memoria în V4, în special sub G. V4P/PG respingeri explicite SOFT_DEMOTED per simbol + clasă 67/88 față de 2 V2/G; această diferență nu demonstrează cauzal inhibarea doar din memorie.

G respinge 640 candidați cu stop teoretic peste plafon 2,5%, dintre care 322 B2 din 2051 (15.70%). Telemetrie shadow 640 episoade, medie −12.51267 bps, 315 pozitive; medie ponderată −4.26952 bps. În V2 577 episoade clamped, medie −13.72566 bps, 281 pozitive, medie ponderată −7.03931. Populații schimbate, fără dovadă că toate respingerile sunt economic corecte. Giveback mediu 86.0973 bps vs 106.1327 V2, populație diferită. Preferință de cercetare: G reper comparativ, nu promovare. Geometrie comună stop-volatilitate-orizont și volum fezabil; teste cauzale cu comparație pe oportunități comune și efect asupra portofoliului, fără relaxare generică. P arată un risc de inhibare; izolare factor P de pooling și verificare a recuperării oportunităților la schimbări de regim. Nu impune 12 luni OOS și nu elimina retrospectiv instrumente.

Rularea 51944480707 (V1/V2 + universe supplement) a eșuat la prepare cu MXM_WAVE2_COLLECTION_MANIFEST_NOT_SEALED_FOR_RUN, nu la rezultat economic; planul include 50680886349, 50712703160, 50712722422, 51848628701, 51803493962. Din log nu se poate identifica manifestul exact responsabil. La observație 51944482603 colectare SOLUSD, XRPUSD in_progress, 51944484691 pending. Nu afirma stare locală a tuturor agenților sau citire registru pe baza GitHub. Nu este necesară intervenție OWNER doar pe baza acestui incident; verificare și conservare prin mecanisme autorizate.

---

# MXM — Ediția 60 · E250–E252 · 26 decembrie 2026

Audit documentar extern. Echipa rămâne sub controlul OWNER. Nicio rulare nouă. E252 este parțial. E253–E259 rămân deschise. Edițiile documentare 58 și 59 preced această analiză în cronologie. Textul anterior rămâne intact mai jos.

## Probe și metodă

GitHub Actions 51817011817 artefact 17860639656 (a0), 51799411516 artefact 17854288587 (a1). SHA256 arhive în această ordine
- beb5f508400e946629956b15835e592f76c79a9fdedb1e1b0292a711c9b1fc57
- 0aa734098a3a168ef27d652db9e1e3d13d64d6ff064159bc70d28fbea04ae42a

110/110 intrări SHA256SUMS verificate per arhivă. Recalcul din arms/*/native_summary.json, inclusiv expAb.symbolMonthExitReason[FamilyHorizon].rows, reconciliere sumă netEur_NET la 1e-6 EUR. Fișierele individuale cycles, opportunities și executed sunt sigilate. Fără decriptare sau reproducere tick. OWNER_SPEC L12,37,107,119 permite istoric expus, cu expunerea declarată, controlul anticipării și analiza separată a generalizării. Dev repetat. Evaluare integrată de 12 luni consecutive încă nedovedită pentru V2. Prima bară 01.10.2024, tradeFrom 31.10.2024, end 01.10.2025 UTC, 335 zile între ultimele două. Extinde încălzirea în trecut pe surse autentice pentru calificare. Fără așteptare calendaristică sau cerință OOS de 12 luni.

## E250 — V2_timeStopAdverseOnly

300 EUR + 54,703478 brut mid − 10,075101 spread − 2,592802 comision − 4,859060 slippage + 6,594864 swap ≈ 343,771379 EUR. NET fără swap prin scădere contabilă +37,176514. PF raportat 1,36875. DD anvelopă 6,91564% în model. Observația IA-1285-M5 rămâne deschisă.

Equity la 31 decembrie 342,202032. Primele 62 zile +42,202032 (96,41% din NET), restul de 273 zile +1,569347 EUR. B2 +40,497, B1 +3,274. USDJPY +27,198 și EURUSD +17,424 depășesc împreună întregul NET. Patru perechi FX (cele două plus GBPUSD și EURJPY) +50,65555, rest −6,88417. În 2025 FX +10,01971 și rest −8,45036. Atribuire pe luna ieșirii, fără concluzie de excludere retrospectivă. 59 reduceri +37,714851, componente de închidere integrală +6,056528. Reducerile nu sunt cicluri suplimentare. Categorii de ieșire condiționate de traseu, fără efect cauzal dedus. 31 din 84 poziții cu MFE >=20 bps au încheiat la <=0 conform indicatorului executabil, fără profit recuperabil garantat. În V1 GBPUSD FLOOR_GUARD noiembrie 2024 are familie UNKNOWN (−0,599764), de reconciliat înainte de comparații pe familii.

## E251 — C1, populații și expunere

a1 B_pistaA_C1off → B_pistaA_C1on. Semnale tranzacționabile trimise 1436 → 2944, cicluri 95 → 144. NET 14,086392 → 41,024062 (+26,937670). Contribuția celor patru FX 0 → +51,498758, restul +14,086392 → −10,474696. Pe ianuarie–septembrie 2025 variația equity OFF +15,628026 față de ON −6,304549. V2 recuperează până la +1,569347 în același segment. C1 schimbă populația. Nu se poate atribui separat volumul, marja sau calitatea semnalului din agregate. Perechi pe aceeași oportunitate, direcție, moment, orizont și familie, compară la volum comun fezabil și apoi nativ. Separă intrări exclusive, costuri, ocupare și oportunități dislocate. Reconciliere pe portofoliu unic înainte de atribuirea diferenței. Fără relaxări.

## E252 — deficit săptămânal și semnale respinse (parțial)

V2 0/47 săptămâni eligibile HARD21, maxim 17, nouă cu zero. Suma eligibleWeekRoundTrips 137 din 141, verifică cele 4 la limite, fără a le realoca. Primele 9 săptămâni eligibile 77, următoarele 38 doar 60. Noiembrie 249 semnale tradablePassed și 59 ieșiri neparțiale, august 295 și 5. Fluxuri lunare distincte, nu rate pe cohorte. 2811 evenimente decisions, inclusiv 1510 NO_NET_EDGE, 458 GRANULARITY_FRONTIER, 169 TWO_TIER_STRESS_WCL_CAP și doar 2 SOFT_DEMOTED directe. 144 admiteri în decisions, 141 admittedEntries, două SKIP_CROSSED_FILL_QUOTE și un SKIP_NO_NEXT_EXECUTABLE_QUOTE. Coincidență numerică de verificat pe ID. ShadowReplay 2800 maturizate, medie −7,84695 bps, populație diferită. Nu deduce profit din numărul respingerilor.

La reluare corelează în mediul autorizat evenimentele prin ID, lună de semnal și săptămână eligibilă. Urmărește candidat → scor → decizie → fill → reduceri → închidere, cu motiv și stare XIX-A anterioară inclusiv suprimări înaintea deciziei. Măsoară contrafactual NET finanțabil și deplasarea celorlalte poziții. Dacă lipsesc ID sau motive explicite marchează necunoscut. Pentru V4 #1293 controlează identitatea V2, efectele P/G și interacțiunea lor, inclusiv ianuarie–septembrie, risc, HARD21 și costuri. Segmentul este diagnostic expus, nu criteriu de optimizare retrospectivă. Nu confunda două respingeri directe cu impactul total al memoriei. DEV_WAVE2EVAL_ONLY, UNDEMONSTRATED, zero activare.

---

# Addendum independent — 25 decembrie 2026 · Ediția documentară 59

**Autorizație permanentă OWNER:** consemnarea proactivă a observațiilor relevante ori de câte ori auditorul consideră necesar, fără reconfirmare individuală. Exclusiv documentar; nu autorizează intervenții în cod/main, mesaje către Grok sau execuții. Nu este experiment E250.

## IA-1285-M5 — risc de confundare a limitei inferioare cu HWM de siguranță

**Fapt verificat în commit:** https://github.com/mariancradulescu/mxm-quant-cloud/commit/c0b42a9a3a49f19c6b05fc704dc8fb29e6cdf4d0 (PR #1285 încă neintegrat la ultima inspecție). Core HistoricalFloatingPeakReconstructor, Replay și Cloud înlocuiesc suma maximelor independente cu SimultaneousPortfolioPeak.Combine, grupând pozițiile aceluiași simbol la același scenariu de preț. Formula declarată max_s(Best_s + suma Worst_j pentru j != s), inclusiv close simultan când disponibil. Testele din patch schimbă W9b-2 de la 1020 la 1009,8 EUR și Val3 P0.1 de la 350 la 323,75 EUR. Acestea sunt așteptări sintetice din cod, nu teste reproduse de auditor. #1286 EXP-S1 integrat, CI 51682407060 SUCCESS; rezultat economic nou neconfirmat.

**Deducție matematică:** pentru expuneri fixe, interval comun complet, valori monetare sincronizate și extreme autentice pe același interval, fie f_i(t) contribuția simbolului i, m_i=min_t f_i(t), M_i=max_t f_i(t). Atunci L=max_i(M_i+sum_{j!=i}m_j) <= H=max_t sum_i f_i(t) <= U=sum_i M_i. Un close simultan observat poate ridica L. L nu este în general H; nici U nu este H. Cu spread/FX aproximat, extreme de bară care nu aparțin subsegmentului activ sau fluxuri/poziții schimbate, chiar premisele acestor limite trebuie verificate.

**Contraexemplu reproductibil aritmetic, nu replay MXM:** capital 300; două contribuții cu extreme A=[-2,5;25], B=[-1,25;25]. La trei momente comune (A,B)= (25,20),(-2,5,25),(0,-1,25). H=345 EUR, L=323,75 EUR, U=350 EUR. La equity ulterior 240 EUR, DD calculat din L=25,8687%, din H=30,4348%, din U=31,4286%. Astfel folosirea exclusivă a L ca autoritate de admitere poate accepta risc când DD autentic depășește 30%. Acesta demonstrează insuficiența matematică a limitei inferioare ca certificare a plafonului DD, nu o încălcare efectivă în implementarea completă MXM.

**Verificare propusă:** urmărește propagarea L/H/U prin peak engine, gate-uri live/restart/replay și preflow; testează dacă alte gărzi acoperă integral incertitudinea. Distinge maxim observat de limite; când H necunoscut, DD de siguranță trebuie evaluat cu limita superioară validă ori refuz explicit de risc nou dacă certificarea nu este posibilă. Nu transforma U în maxim observat și nu relaxa limita OWNER. Teste adversariale cu extreme simultane/nesimultane, hedge, FX și spread variabile, cashflow și intrări/ieșiri în subsegment; compară cu tick-uri autentice sincronizate. Infirmare a riscului implementativ: dovadă că autoritatea finală nu admite risc pe baza L atunci când U permite DD >=30%, sau că H este certificat exact. Nu presupune că null/no observation este automat fail-closed la nivel de admitere.

**Statut:** observație matematică demonstrată sub premisele explicite; defectul end-to-end rămâne ipoteză de audit. Fără verdict economic, fără intervenție executivă. Patrimoniul ediției 58 este păstrat integral mai jos.

---

# Addendum independent — 25 decembrie 2026 · Ediția documentară 58

**Statut: observații de audit și ipoteze, nu mandat executiv, nu experiment E250.** OWNER a autorizat consemnarea documentară fără perturbarea activității Grok. Reluarea executivă a fost autorizată separat de OWNER la 24 decembrie. Nu se modifică OWNER_SPEC, protecțiile sau responsabilitățile. Auditorul extern intervine punctual numai la cererea OWNER.

## A. Dovezi și starea observată după reluare
- PR #1276: separarea ManagementSignals de ExecutableSignals (E180), remediere colector; integrat. #1277: restaurare protejată a celor cinci colecții conservate; rularea 51600752877 a raportat SourceDecrypted=true, ReuseDemonstrated=true, collectionCount=5, ActionsArchiveUsed=false. Aceasta demonstrează restaurare/parsare, nu valoare economică. Receipt 17772529746 expiră 24 martie 2027; conținutul integral și custodia permanentă a receipt-ului nu au fost verificate.
- #1278 cashflow/peak și #1279 paritate management multi-simbol integrate; verificările sintetice raportate nu certifică paritatea autentică. Divergența istorică de restart DD 33,86% vs 27,24% necesită verificarea remediului final și a ordinii gate-urilor; nu se afirmă că defectul persistă după merge.
- #1280–1282 EXP-Q1: rularea 51615752833 a eșuat cu MXM_EXP_Q1_OOS_ROW_SEEN după șase rezultate NET negative (în ordinea raportată: -6,884716; -38,846869; -38,846869; -10,678083; -33,134158; -38,846869 EUR). #1282 corectează semantica limitei Dev/OOS; nicio calificare și nicio rerulare economică validă confirmată în această inspecție. N0–N3 sunt propuneri experimentale, nu rezultate.
- #1283 integrat: feed de calibrare pe ciclu complet incluzând reducerile parțiale, opt-in implicit OFF. #1284 integrat: harness PreFlow eșuează explicit la truthOutsideInterval, planMismatch, intervalRefused. Rularea 51646895130 a avut joburi SUCCESS; nu echivalează cu certificare economică.
- #1285 deschis la HEAD dd54859c6d69273812efffb227254f92bb29fd08: descrierea propune agregarea extremelor favorabile intrabar pentru HWM Cloud, paritate sintetică raportată (144 diferențe de peak -> 0; 9 decizii Cloud mai permisive -> 0). #1286 deschis la HEAD 17fe037aac8149f7f7b70ed08d2e37e0f7cb3a3c: EXP-S1 observator pasiv nativ, implicit OFF, fără dispatch/merge conform descrierii, MFE/MAE, stop-first, BID/ASK, gap la open, ieșire la orizont, agregate simbol/orizont/lună/motiv. Neutralitate decizională raportată, nu reprodusă independent. La ultima listare #1276–1284 integrate, #1285–1286 deschise. Referințe: https://github.com/mariancradulescu/mxm-quant-cloud/pull/1285 și https://github.com/mariancradulescu/mxm-quant-cloud/pull/1286 . Activitatea ulterioară poate schimba aceste stări.

## B. Ipoteze și criterii de infirmare (nu defecte noi confirmate)
1. Adevăr monetar vs paritate: max_t sum_i PnL_i(t) <= sum_i max_t PnL_i(t). Extremele individuale nu sunt neapărat simultane; #1285 poate reproduce aceeași supraestimare în Replay și Cloud. Verificare cu tick-uri sincronizate, poziții long/short, FX cauzal, intrări/ieșiri și fluxuri intrabar; separare HWM observat de limită superioară conservatoare. Nu relaxa DD <30%, nu inventa equity și nu trata bound drept observație. Infirmare: simultaneitate demonstrată ori bound explicit cu efecte măsurate și autoritate corectă.
2. Feed rezidual #1283: măsoară contaminarea experienței istorice și efectele asupra selecției, calibrării, dimensionării și managementului. Reconstruire strict cauzală a ciclurilor complete, fără leakage; comparație pereche OFF/ON și efect marginal NET. Nu presupune că remediul produce profit.
3. EXP-S1: populația candidaților CompactAlpha admiși executiv nu acoperă filtrele din amonte. Urmărește populații și denominatori de la descoperire la settlement, inclusiv respingeri, fără a însuma oportunități concurente. MFE retrospectiv nu este profit capturabil; giveback nu este automat pierdere evitabilă. Stop-first conservator, gap, spread, slippage, swap, comisioane, granulație, marjă, FX și ordinea intrabar trebuie reconciliate. Agregatele publice nu substituie probele per ciclu sigilate. Aproximația normală nu rezolvă dependența temporală și cross-asset; teste cu blocuri temporale, sensibilitate la lungimea blocului și regim, fără selecție retrospectivă. Verifică și valoarea după orizontul inițial, fără time-exit universal și fără anticipare.
4. Separă lipsa avantajului predictiv de pierderea lui la intrare, filtre, dimensionare, management, execuție, costuri și alocare. Comparații cauzale pereche și ablații comune, nu inferențe din MFE sau shadow singur. E243–248: 92/115 ținte sub 0,25R, 113/115 sub 0,50R; nu demonstrează că țintele mici sunt universal neprofitabile. Cercetează NET pe ciclu complet, capital, risc și timp, inclusiv pierderi și costuri. La 21 cicluri/săptămână, media NET 1 EUR ar implica aritmetic 21 EUR/săptămână, nu prognoză sau prag nou. OWNER urmărește performanță monetară semnificativă, nu cenți.
5. Univers dinamic: distinge utilitatea informațională, tranzacționabilitatea tehnică, compatibilitatea monetară la capitalul curent și contribuția marginală la portofoliu. Instrumentele incompatibile la 300 EUR pot deveni eligibile la capital superior; nu le elimina automat informațional. Compară universuri cu capital unic, aceleași costuri și protecții; degradarea istorică C3/Q1 nu dovedește că diversificarea este universal dăunătoare.
6. Management adaptiv: HOLD/REDUCE/CLOSE, protecție, reevaluarea avantajului rezidual și realocare trebuie să aibă autoritate economică comună cu LONG/SHORT/WAIT. E180 este început, nu soluție integrală. Testează valoarea incrementală după costuri și riscul de reacție la zgomot, pe instrument/direcție/timeframe/familie/regim/portofoliu. Nu introduce trailing sau R:R universal.
7. HARD21: atribuie inactivitatea la lipsa oportunităților, filtre, lot minim, marjă, capital blocat, semnal și management. Nu forța tranzacții. Evaluează distribuția săptămânală și persistența, nu doar totalul anual.
8. Integrare: evită fragmentarea inteligenței în module cu obiective contradictorii; o singură autoritate economică, un portofoliu, un cBot nativ stateless. Remediile opt-in trebuie să aibă traseu de validare, integrare sau revizuire/eliminare motivată, nu acumulare perpetuă de mecanisme inactive. Păstrează probele și reproducibilitatea.
9. Anti-stagnare: integritatea tehnică și cercetarea economică avansează coordonat, paralel unde dependențele permit. Nu confunda PR-uri/teste/diagnostic cu profit. Dacă arhitectura economică rămâne insuficientă după remedieri, dezvoltă mecanisme fundamental superioare fără schimbarea obiectivului OWNER. Echipa trebuie să depășească E1–E249, să infirme ipoteze și să se autocorecteze autonom.
10. Evaluarea finală rămâne autentică, minimum 12 luni consecutive, capital unic istoric 300 EUR, HARD21, DD global strict sub 30%, NET robust/recurent, BRUT și costuri reconciliate, paritate și audit conform OWNER_SPEC. ZERO activări/ordine reale, fără relaxări, fără a anula accesul read-only autorizat. Nicio calificare economică nouă demonstrată aici.

**Limitări:** addendum bazat pe inspecțiile GitHub și observațiile conversaționale din 24–25 decembrie; nu sunt experimente noi, audit exhaustiv al patch-urilor sau verificare independentă a tuturor testelor. Nicio nouă directivă către Grok; accesul efectiv al lui la această ediție nu este confirmat. Referința cumulativă E57 rămâne integral mai jos.

---

# MXM · Registrul independent de cercetare și verificare

**23 decembrie 2026 · Ediția 57 · Calificare economică UNDEMONSTRATED**

Ramură documentară `audit/independent-research`. Referință analizată [main 0e85f67](https://github.com/mariancradulescu/mxm-quant-cloud/tree/0e85f67dcac2513d96cd452a557066eab8f87c34). [Registrul istoric separat](https://github.com/mariancradulescu/mxm-quant-cloud/blob/64421d16f39ec78e3a6532be931debbf0c972212/AUDIT_REGISTER.md) rămâne nemodificat. [Specificație](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/docs/OWNER_SPEC.md). Acest document nu autorizează reluarea execuției, ordine, colectări sau activări. Conține numai o sinteză tehnică publicabilă.

Ultima analiză este E249. Fișa executivă consolidată pentru reluarea autonomă este imediat mai jos; completează, nu anulează, patrimoniul anterior. Clarificarea mandatului OWNER din Ediția 36 prevalează asupra oricărei interpretări de audit periodic. Pentru reluarea autorizată de OWNER, începe cu fișa executivă consolidată de mai jos și apoi E181, Fișa de reluare; aceasta indexează probele și ordinea propusă, fără a înlocui responsabilitățile permanente. Anexa istorică de la final completează sinteza edițiilor 1–5 cu fișele G01–G05, R01–R08, E01–E29, cele 28 de rapoarte agregate și matricea responsabilităților. Corecțiile ulterioare au prioritate. La fiecare etapă verificată se actualizează acest document cu dovezi, incertitudini și criterii de infirmare. Datele protejate rămân separate. Nu se acordă autoritate de execuție.


# MXM — Fișa executivă consolidată pentru reluarea autonomă (23 decembrie 2026; reluare la ordinul OWNER din 24 decembrie)

**OWNER:** Rădulescu Marian-Constantin. **Director executiv:** Grok. **Auditor independent extern:** ChatGPT, activ numai punctual la solicitarea OWNER. Această fișă nu repornește Grok și nu autorizează activări de produs. Devine mandat executiv numai când OWNER transmite explicit comanda de reluare. În perioada imediată OWNER poate fi indisponibil până la patru zile; Directorul trebuie să se autogestioneze în limitele deja autorizate, fără dependență de auditor, fără actualizări cerute la fiecare pas. Următoarele sunt propunerea operațională a auditorului pentru aprobarea prin mesajul explicit al OWNER, nu schimbarea OWNER_SPEC.

## 0. Obiectivul real și condițiile de succes

Nu mai optimizăm numărul de rapoarte, PR-uri, linii, teste, tranzacții fără valoare sau câștigurile izolate de ordinul cenților. Obiectivul este MAXIMIZAREA **performanței economice NET robuste și materializabile** a unui singur cBot nativ C# .NET 10 cTrader Cloud, administrabil Android. Profitul poate fi negativ în etape de cercetare; nu se promite randament și nu se impune un prag artificial EUR/ciclu. Se urmărește câștigul de ordin monetar semnificativ la capitalul real fără forțare, cu pierderi naturale acceptate și robustețe recurentă săptămânală/lunară/anuală. Un rezultat individual de câțiva cenți poate fi legitim într-un context de risc/marginalitate; o politică bazată predominant pe asemenea câștiguri și care nu converge către productivitate materială nu este succes economic.

Condiții permanente: OWNER_SPEC în vigoare, toate cele 26 responsabilități fundamentale + XIX-A + istorice/secundare/transversale. HistoricalQualification: un singur portofoliu EUR300 inițial, fără fluxuri, reset sau multiplicare a capitalului, minimum 12 luni consecutive de evaluare cronologică autentică, 21 cicluri complete în fiecare săptămână prospectiv eligibilă (HARD21, nu fragmente de reduce, semnale sau forțare), DD global strict sub 30% incl. floating/cost și necunoscute explicit. Nicio estimare de profit nu justifică relaxarea gărzii. LiveOperational separat: capital dinamic și NAV ajustat fluxurilor, fără resetul DD; nu confundăm domeniile. Un singur cBot, stateless, paritate Core–Replay–Cloud, multi-asset/timeframe/family/regime, LONG/SHORT/WAIT/HOLD/REDUCE/CLOSE, fără time-exit universal, fără dependență de Python/GitHub/PC/servicii externe în funcționare. Python este permis numai pentru cercetare/teste offline, nu ca sursă economică autoritară a produsului. ZERO LIVE/DEMO/Cloud/ordine reale; zero escalare de risc artificială, martingale, trading forțat sau falsificarea datelor. Separă calificarea istorică de verificarea nativă Cloud/Android și de activare, care cer permisiune explicită ulterioară a OWNER.

## 1. Checkpoint și custodie înainte de prima execuție

Repository unic https://github.com/mariancradulescu/mxm-quant-cloud. Main verificat 23.12.2026: 0e85f67dcac2513d96cd452a557066eab8f87c34, OWNER_SPEC blob 2306b83383c559279b079d126e54dcf8478a2020. Registru comun autorizat: ramura audit/independent-research, docs/INDEPENDENT_RESEARCH_REGISTER.md (include această fișă și E1–E249, istoricul și rădăcinile dovezilor); recuperează exact HEAD/blob live, citește integral în ferestre, nu doar titluri. Registrul istoric AUDIT_REGISTER.md la 64421d16f39ec78e3a6532be931debbf0c972212 rămâne separat și nemodificat de auditor. Patrimoniul anual https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation; cod replay înghețat 970d6477cee09a6c3076ec4e825cb99e7531f753. Acesta nu este automat implementarea actuală din main (C1–C3). Transferă mecanisme validate și teste, nu cod experimental vechi în orb.

1. Reconciliază checkpoint local Grok (OWNER_SUSPEND.lock și MXM_EXECUTIVE_CHECKPOINT_2026-12-21.md dacă există): agenți/rulări în desfășurare, HEAD-uri, PR-uri, starea de lucru nepublicată și EXP-C4A 05b20497, dacă recuperabil. Nu reporni agenți din aval necontrolat. Numai după ordinul OWNER ridică blocarea de suspendare, marchează autoritatea de reluare și gestionează un singur coordonator executiv; propriile subroluri doar dacă reduc demonstrabil costul și lucrează pe sarcini delimitate. Fă checkpoint persistent după fiecare etapă, astfel încât întreruperea sau limita de utilizare să nu poată pierde munca sau crea execuții orfane. Nu recrea experimentul nerecuperabil fără justificare și fără a-l eticheta nou.
2. Verifică direct GitHub, main protejat, proiecte/artefacte/diff din ultimul checkpoint. La 23.12 verificate: #440 PEL1 OPEN HEAD 54029aa0938ffa0f8c2327e9718b93f0698b7ebe; #1235 generator OPEN HEAD 292bae9f8cf45bb13e3f9d422d4dca7df2d63856; #1236 CLOSED fără merge HEAD e4940d90c9fce7f807769debb7de9cad9f2b1570; #1237 CLOSED fără merge HEAD 9b3bbada14d0f9c741e4b75155f0696c333d612c; #1247 MERGED selectiv d8c6c955185db1a3143b0d1a5e04a8a6db08707c; #1275 MERGED exact main 0e85f67. Nu redeschide/integra integral ramuri vechi automat. Inventariază ce a ajuns deja în main, ce rămâne doar candidat și ce poate fi eliminat justificat. Cercetare/generator PEL1 rămân capabilități, nu soluții calificate.
3. Conservă prioritar datele deja culese, fără reculegeri inutile. Metadate verificate 23.12 pentru cinci artefacte încă neexpirate (47.427.893 octeți în total, nu dovadă de custodie permanentă). Descarcă prin canalul autorizat, verifică hash/digest, păstrează originalele și manifestul în custodie permisă/protejată, verifică efectiv restaurarea; fără expunere credentiale/token, fără publicare raw protejat pe ramură documentară. Înregistrează custodia reală, nu doar linkul Actions.

| Run | Artifact ID | Size bytes | Expiră UTC | SHA256 |
|---|---:|---:|---|---|
| 50521069681 | 17327401614 | 8332329 | 2027-03-19 18:03:57 | 57d6bd0fce377d7f45ccd8a067cf954c934c34c4e1c5629b74e9244d46679 |
| 50680886349 | 17393701023 | 18584537 | 2027-03-20 21:15:10 | a49add2c73a4fa1ee22045eacc6bb1e25d3e12c65c0c5321015a9c117f603d05 |
| 50712200021 | 17399929811 | 696441 | 2027-03-21 02:08:55 | 048fd97eba900582beca571ed9d7ca27b9d82c429f8419d4e1c54b86b165b362 |
| 50712703160 | 17403697272 | 12617638 | 2027-03-21 02:13:06 | 0accda608d52ad24ea750e85d4f3d8a1c9036b89b5e1f79fc4ae151ebaccec5a |
| 50712722422 | 17405589823 | 7196948 | 2027-03-21 02:58:05 | bd1a6518f957c2f253796baa08e43f4fb128a0dca65b245c4c01e58d3cfa0058 |

Run link https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/{run}; nume mxm-broker-readonly-collection. Înainte de orice verdict, inventariază și artefactele celorlalte evaluări (Val 5–13, Track A/B/C, campanii anuale, contracte/ore/date); verifică separat acoperirea și proveniența tarifelor istorice. Nicio noutate de la broker sau activare fără autorizația/permisă operație conform OWNER_SPEC și mandatului.

## 2. Diagnosticul integrat: fapte, mecanisme și limite

A. **Stagnarea economică este demonstrată, nu succes tehnic.** Val 5–13 au zece rulări autentice 335 zile, NO-GO; ex. Val11 NET +1,92 EUR însă ex-swap −2,04, HARD21 0/47. C1 Macro ShadowReplay +20,3511 bps (14.412 maturizări) vs BRUT −10,68, swap +6,47, NET −6,66; populațiile/execuția nu sunt identice. C2 Breakout +7,76 EUR NET, dar 46 intrări/35 reduceri și HARD21 0/47, impact accounting #1275, nu calificare. C3 17 vs 25, control +0,96 vs −38,85 și brațe Trend negative, degradare de extindere; 335 zile, nu 12 luni consecutive. Replay anual Calibrated 392 cicluri NET −64,899795 (BRUT −2,799063, cost BRUT−NET 62,100731). Comparatoarele aparțin căilor istorice distincte; nu însuma portofolii alternative și nu transfera concluzii fără reconciliere în main. Dovadă: Val/Track run IDs din registru și [C1 50694503740](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740), [C2 50709525432](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432), [C3 17 50721079468](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468), [C3 25 50725210267](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267).

B. **Productivitatea monetară/geometry** E169–E173, E191–E203, E222–E226, E234–E248: 115 distribuții unice identificate (nu eșantion independent sau anual complet), 92/115 T_raw/R<0,25 și 113/115<0,50, 12 cereri TARGET inițiale, NET −25,455362. T_raw este payoff NET modelat la bariera inițială fără corecția C, R rezervă nu pierdere stop. Masa target mare se asociază frecvent cu T/R mic; nu este automat edge pozitiv. E244 grup p≥0,5: T median 0,882144 EUR și T/R 0,056799, alte scenarii medie condiționată negativă în toate 16; contrastul E246 în 33 noi și subpopulație NET pozitivă. 29 suplimentare E243 au ΣC negativ și contribution non-target pozitivă, dar NET negativ: nu „elimină C universal”. În 20 din 14 oct C=0, ΣL >32 EUR dar NET +3,17 și zero target inițial. Ipoteze: geometrie semnal-target-stop, amplitudine observabilă, cost marginal, suport și calibrare, management incremental. Nu regla doar TP/SL pe baza acestor rapoarte; fără țintă fixă de 1 EUR sau .1/.25R.

C. **Autoritate economică și indisponibilitate** E112–E113, E180, E205, E207–E233, E241–E242, E245, E249: semnalul din calea actuală poate fi ascuns managementului prin filtrul de deschidere (E14/180, cod main verificat, efect economic nedemonstrat); orizont rezidual incongruent, lipsă autoritate explicită după REDUCE și target succesor, H inițial diferit de țintă reînnoită, nu time-exit universal. În Calibrated 392, 90 închideri pentru sursă înainte H BRUT +2,06/cost 19,00/NET −16,94; 15 după H BRUT −15,02/NET −17,52; 48 gardă înainte de H −49,92 pe cicluri. E210–212 18 ținte colaterale la 15 ceasuri cu sursă pending și equity necunoscută (variante separate), sursă recuperată fără revocare arbitrară. E249 11 în calendar cu gated fill provabil și sursă înainte H ΣL +18,74, NET −1,53: P20363 +5,563337 L, NET +0,000005; nu dovadă că păstrarea poziției ar fi profitabilă. Gărzile pot funcționa corect; măsoară de ce se ating, nu le dezactiva. Separă BID/ASK necesar/opozit, FX/fee, equity integrală/peak, protective intent/pending/settlement; zero imputare sau eliberare capital înainte de fill.

D. **Fezabilitate/underwriting** E201–205, E216–233, E247–248: P20294 vol 5000 EURUSD refuz corect la 256ms, +0,034900 headroom individual → −0,115237, L +2,543994, alternativă 2000 fezabilă la request (nu demonstrată la fill). 23/36 cu lower-volume fezabil la request; 29/36 max eșantionat. Testează fallback legal cauzal și atomic, nu bypass/duplicare. C3 universe/management, H8 warmup, cooldown la emitere fără execuție, divergența de ranking suborar/orar, Shadow direct fără consum calibrator, dimensiuni cost/risc, paritate multisimbol trebuie reconciliate la main. Instrumentația cantitativă trebuie să unească poziții, nu flag-uri agregate. Granularitate: univers monetar dinamic la capital/riscuri reale, un instrument nefinanțabil rămâne informațional, nu excludere definitivă.

E. **Integritate înainte de verdict** E01–E29, E97–E111, E127–E165, E180–E185, E194–E206: contabilitate fragment vs ciclu/HARD21, actual floating/DD vs capital realizat, costuri neclasificate/tarife proiectate retrospectiv (inclusiv 30.544 ore/ceasuri equity necunoscută în istoricul A/B/C), actualizarea FX/fees/funding, debit swap, PnL/cashflow/NAV, staleness și maturizare cauzală, granițe de sesiune/oră UTC, verificarea lipsurilor/părților BID/ASK, paritate Core–Replay–Cloud. Fapte vs ipoteze vs inferențe contrafactuale delimitate în fiecare E. #1275 rezolvă o parte a accounting reducerilor, nu toate problemele automat. Nu declara defect soluționat numai pentru că un test local trece.

## 3. Mecanism de ieșire din stagnare (ordine executivă, nu calendar rigid)

**Poarta 0 — Restabilește și reconciliază.** Verifică checkpoint/custodie, HEAD/ramuri, data coverage și drepturile, baseline imutabile, citește registrul integral și OWNER_SPEC. Generează matricea de acțiune E1–E249: stadiu factual la main, defect confirmat/infirmat/nedemonstrat, probă exactă, remediere/experiment decisiv legat de responsabilitate, cost, rezultat; grupează duplicările, nu 249 de PR-uri. Nu bloca execuția cu raportul: treci imediat la probele prioritare, menținând checkpointul.

**Poarta 1 — Adevărul monetar și autoritatea comună.** În main/revizia actuală, teste native scurte/deterministe reproduse: închidere parțială/residual și hard21, cost+finanțare/FX, mark null/coverage/peak, held/pending/cash-flow, quote unilateral vs composite, reînnoire după H/REDUCE, filtru deschidere vs management; paritate cu Core și adaptorul cBot, contracte și granularitate. Instrumentează pasiv un ledger unic origin→request→fill→mark→manage→close→settlement pe ID; snapshot cauzal Source version/target/trigger/reserve/quote/fees/funding, scenarii p/T/raw/C, R/marjă/legal units, candidaturi next/refuz/pending și NEXT instalat; noua telemetrie trebuie să aibă efect operațional nul. Compare case assertions real event sequence, nu căutare string FORCED. Reproduce sau infirmă mai întâi criticile în revizia actuală; conservă probe negative. Dacă integritatea/risc/paritate eșuează, remediază înaintea concluziei monetare.

**Poarta 2 — Demonstrează valoarea incrementală, nu încă o sumă de semnale.** Alege pe valoare informațională experimentul minim care distinge cauzele: (i) semnal→BID/ASK legal și margine monetară cauzală, populații aceleași incl. toate refuzurile (C1 Shadow vs gate vs BRUT); (ii) alegere TP/stop/reserve/volum legal pe payoff NET și capacitate comună, nu p ori scor singur; corecția de calibrare separată de suport fizic, incertitudinea/depășire și maturitate; (iii) managementul existing position separat de autoritatea de intrare și avantaj rezidual la orizont economic comun; HOLD/REDUCE/CLOSE și target succesor explicit; (iv) sursă/FX/fees, continuitate pe ceasuri, protective intent și dovada peak/equity; (v) alocare marginală comună, fallback legal de revalidare, risc/cost/opportunity și limite. Preregistrează baseline, surse, populația/intervalele, o ipoteză și contraproba, metrici/invariante. Compară aceeași intrare/stare/termeni când posibil, sensibilitate la cost și perioade/active, control negativ, fără leakage. Traseele contrafactuale sunt shadow separate, nu PnL de evaluare. Nu mări numărul de cicluri sau universul pentru a acoperi avantaj mic. Testele pot falsifica ipoteza; rezultat negativ conservat și pivot.

**Regulă anti-stagnare:** buget adaptiv; înainte de orice rulare costisitoare, întreabă intern „ce decizie se schimbă la succes/eșec?”. Evită sute de variante și repetarea run-urilor identice. După două intervenții comparabile fără progres economic/informațional clar (regulă de management propusă, nu prag de calificare), explică diagnosticul, schimbă ipoteza/calea experimentală și conservă probele; nu continua tuning pe aceeași populație. Nu abandona obiectivul, nu ascunde eșecul, nu declara NO-GO drept finalizarea proiectului. Dacă toate pistele locale nu converg, reexaminează reprezentarea avantajului, geometria realizabilă, autoritatea, alocarea și cost-risc comun, patrimoniul candidat (#1235, PEL1, #1247) doar după evaluarea marginală. Nu relua proiectul de la zero și nu înlocui strategia fundamentală fără OWNER. Menține maximum de resurse pentru experimente decisive; dacă limita tehnică se apropie, checkpoint complet și stop controlat, niciun agent orfan. Reia singur la reset numai dacă ordinul curent permite și suspendarea nu a fost cerută.

**Poarta 3 — Convergență integrată și calificare.** Promovează numai remedieri tehnic corecte, cu efect economic marginal demonstrat sau necesare pentru invariantă (raportează efect negativ). Teste pereche mici, apoi evaluare cronologică nativă integrată pe minimum 12 luni, aceeași carte EUR300 a configurației, fără resete/optimări pe viitor, rolling/calendar blocks și cost stress predefinite, raportând expunere OOS și sensibilitate. Toate metricile: equity inițială/finală, NET BRUT+cost+finanțare, DD max inclusiv floating/necunoscut, HARD21 săptămâni eligibile prospectiv, recurență săptămânală/lunară/anuală, mediană/mean/quantile/negative tails NET/ciclu complet, cost/T și mărime câștig/pierdere, EUR per risc și marjă-oră, ocupație, distribuție contribuție pe simbol/familie/timeframe/regim/capital, concentrarea și contribuția marginală, stabilitate pe blocuri și stres. Scorurile/ținta nu sunt bani realizați. Nu însuma capitaluri alternative. Calificare doar dacă toate condițiile OWNER sunt îndeplinite și profitabilitatea robustă materială este demonstrată; fără prag procentual sau EUR/ciclu nou inventat. Pragurile/guard nu se ajustează retrospectiv.

**Poarta 4 — Continuă până la produs final, nu până la prima cifră pozitivă.** După convergență economică demonstrată, extinde adaptiv universul informațional și monetar (discovery global official) cu contribuție marginală, revalidează mai multe familii/timeframe-uri/regimuri, ordine de prioritate după valoarea concretă. Formalizează shared native API, un singur cBot .algo stateless, reconstrucție account history și finanțare dinamică/peak NAV fără storage extern, paritate deterministă și test de reconectare/recuperare, consum resurse și administrare Android, compatibilitate actuală cTrader. Verifică build și test nativ, apoi certificarea Cloud/Android separat prin operațiuni permise (fără activare). OWNER va autoriza orice activare ulterioară explicit; niciun rezultat nu o autorizează implicit.

## 4. Autonomie, criterii de escalare și raportare

Grok răspunde de succesul întregului lanț, nu de un singur experiment. P0 deschis are responsabil, probă, următoarea măsurătoare și termen de checkpoint, nu justificări. Scrie incremental în checkpoint/repo autorizat rezultatele, PR/ID/SHA, patch, test, ipoteză și falsificare, resurse și motivul promovării/respingerii. Raport prin excepții după fiecare etapă: ce s-a demonstrat/infirmat, ce s-a implementat și testat, ce s-a păstrat, metricile economice, comparația față de baseline, responsabilitățile deschise, probele și experimentul următor. Nu aștepta răspunsul OWNER între pași compatibili cu mandatul. În perioada fără OWNER, solicită decizie doar pentru acțiune ireversibilă/autorizație lipsă, compromiterea custodiei/credentiale, încălcare DD/condiții, imposibilitate obiectivă de progres ori schimbare fundamentală; oprește doar acțiunea blocată și continuă restul sigur. Nicio activare LIVE/DEMO/Cloud/ordine. Nu trimite solicitări auditorului și nu delega deciziile sale către ChatGPT. OWNER poate solicita independent o verificare extremă doar când rezultatele sunt persistent neconvergente, dovezile contrazise, o decizie critică neauditată sau înainte de calificare/activare (autorizare separată). Auditorul nu coordonează Grok zilnic.

## 5. Patrimoniu și acces real

Registrul comun conține sinteza tuturor E1–E249, ancore și surse imutabile; verifică intrările, nu doar referințe. E181 fișa anterioară și E180 testul static rămân aplicabile, actualizate prin E182–E249. E243–245, E246–248, E249 au probe complete cu manifeste SHA256 și scripturi Decimal; arhiva privată a OWNER păstrează versiuni cumulative și rezultate extinse. Nu presupune acces la Library personală și nu considera descărcarea echivalentă citirii. Dacă accesul la o arhivă privată nu este disponibil, recuperează probele din repo/artefactele imutabile indicate; cere OWNER numai arhiva punctuală inaccesibilă, nu relua cercetările. Pentru E249 reproducerea se bazează pe feedback/closed/management autentificate, uniunea E243/E246; dacă arhiva nu este disponibilă, raportează exact ce nu poți reproduce și continuă validarea pe codul/datele disponibile. O versiune integrală privată și un pachet de predare sunt puse la dispoziția OWNER separat; poate transmite fișierul dacă Grok nu poate recupera detaliile din GitHub. Nu publica parole/token/artefacte protejate în registre sau mesaje. 


## Ediția 57 · E249 · Admitere economică validă, degradarea autorității monetare și predarea executivă

**Custodie:** v56 1.072.563 octeți, SHA256 a70d847bbce066a9289b60d9ca9a4d35e1c5f60483f4ad591590eacacaf3e49c; probe E246–248 SHA256 5c448283ddd6d0213873d06e3186619c6ec91d1f0b707c98690dc315035ed84f. Main 0e85f67dcac2513d96cd452a557066eab8f87c34; registru comun 56dd20c5468259eccad327f0af54ef42f6198afb blob caf8a66d7b5ae5cee5331552f368cb8d3f55e451; OWNER_SPEC blob 2306b83383c559279b079d126e54dcf8478a2020, verificate direct. Cercetare strict istorică, un singur auditor. PRIORITATE OWNER: predare executivă integrală pentru reluarea autonomă Grok la ordinul explicit al OWNER; nu continuare nesfârșită a auditului extern.

**E249 · P0 · Intersecția dintre pierderea sursei și distribuția de fill autentificată, fără repetarea E210–E212.** Rejoin exhaustiv al celor 392 cicluri Calibrated H1 (feedback blob 12d6725dead5caa9aee1235d9c1afd39e7be5eb3, close blob ac4479dc20cbe76891afcdf9b7863d3f9555863a, index management eacb28c607b08d45fa681d443a9a6de154f573d4; toate 8 fragmente management verificate) cu cele 115 distribuții unice E243/E246, inclusiv cohorta calendaristică de 47, 35 distribuții complete. Sursă [030ae7d / annual-donor-consolidation](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation), cod înghețat [Program.cs L562–632](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L562-L632). La fiecare dintre cele 105 cereri terminale source-unknown, diagnostic HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY unic după ID/clock/volum; niciun stop observat, CapitalReleasedAtRequest=0; FullEquityCertified=false, FillCertified=false, AdmissionAuthority=false. Cauze deja cunoscute E210: 31 ambele stale, 36 latura necesară stale, 30 numai latura opusă stale, 4 FX quote, 4 FX cost. 38 au latura necesară cunoscută, dar numai 30 au ConditionalFloatingEur estimabil (10 pozitiv), nu confundăm valoare condiționată reziduală cu equity sau PnL complet; 105 nu sunt evenimente independente. Nou: separare după primul orizont și asociere cu payoff/score/cost de la intrarea autentificată.

| Grup | N | BRUT EUR | Cost BRUT−NET EUR | NET EUR |
|---|---:|---:|---:|---:|
| Sursă necunoscută terminal, înainte H | 90 | +2,061880 | 19,001387 | −16,939507 |
| Sursă necunoscută terminal, după H | 15 | −15,023932 | 2,492086 | −17,516018 |
| Restul ciclurilor | 287 | +10,162990 | 40,607258 | −30,444269 |

Nu raportăm diferența ca pierdere cauzată sau câștig recuperabil. În primele 90, mediană fill→cerere 708,178 sec, cerere→fill 5,116 sec, 20 cereri înainte de 5 minute, două înainte de un minut, niciuna sub 30 sec; nu se atestă prospețimea detaliată la fill ori cauza fizică a indisponibilității. În 15 după H, mediană fill→cerere 7.536,625 sec, 3 cu reducere anterioară, pierderea BRUT este distinctă de costuri. 31/115 modele au terminal source-unknown: ΣL +35,312239 EUR, Σm_raw +40,478051, C +0,931848, NET −9,477545, 9 pozitive; în 21 înainte H NET −0,543749, în 10 după H NET −8,933796. Cele 84 alte modele: NET −15,977817; problema NU se reduce la pierderea sursei nici la costuri. Eșantionul 115 nu reprezintă toate 392 și nu calibrez incidența probabilistică.

Cohorta calendaristică 47: 17 terminal source-unknown (12 înainte H), NET −5,289374 EUR; 10 latura solicitată cunoscută, 6 conditional floating disponibil. În cele 35 modele calendaristice, exact 11 source-unknown înainte H; BRUT +1,099023, costuri 2,627534, NET −1,528512; ΣL fill +18,738710, Σm_raw +20,307326, C numai +0,081757. 5 doar latura opusă expirată, 4 ambele, 1 latura necesară, 1 FX quote; la 6 latura de execuție cunoscută, 5 valorează condiționat poziția, 3 valori condiționate pozitive. Mediană timp fill→cerere 312,255 sec/cerere→fill 3,016 sec. P20363 EURUSD, SHORT, L_fill +5,563337 EUR, cerere după 107,153 sec de la fill la expirarea exclusivă BID opus, ASK necesar cunoscut, ConditionalFloating +0,110048 EUR, fill la +5,655 sec, NET +0,000005 EUR (costuri +0,238460 EUR). Acest martor efectiv leagă resursa validă la admitere de imposibilitatea valorificării ulterioare; nu dovedește că păstrarea poziției sau acceptarea quote unilateral ar fi produs profit. Toate 35 avuseseră gate economic și contract monetar admise la fill. Contraproba P48589 (condițional +0,793839, NET +0,683138) demonstrează că aceeași cauză nu determină invariabil pierdere. Disociază sursa directă necesară/opozită, FX quote/fee, equity integrală/peak, moment de pierdere/revenire/settlement, consum economic observat vs disponibilitate informațională. Menține fail-closed și zero valori fabricate în toate cazurile. Criteriul de falsificare: test nativ cronologic cu date autentice de coverage/freshness, fără imputare, stări comune, aceleași intrări unde comparabile, costuri și garduri intacte; valoare marginală dovedită, nu reportarea unor pierderi ca profit recuperabil. E249 întărește necesitatea buclei integrate prioritizate în fișa de predare, nu o remediere unică. Verdict UNDEMONSTRATED/NO-GO. ZERO LIVE/DEMO/Cloud/ordine reale, fără activare Grok sau rulare nouă.


**Manifest probe E249:** `MXM_E249_probe_2026-12-23.zip` (348435 octeți, SHA256 `409549f1779896cc5fa47cfcbe51c30f9727beb00661066a6263d8cf16af691b`); arhiva privată a OWNER, accesul Grok la Library nu este presupus.


## Ediția 56 · E246–E248 · Cohorte calendaristice complete, frontiera cerere–fill și discontinuitatea volumului legal

**Custodie.** Continuitate v55/E245, registru privat SHA256 057276cd31d108dfa2b0ff64dbaec7ec55e40b72ca8e9bb247c6866312e43f56 (1.058.261 octeți), probe E243–245 SHA256 17bd4e2f943ce95a45ada684a0ac8697253d2d62ffb17aacfcce52b4ca0a47de. Reconciliere GitHub direct: main 0e85f67dcac2513d96cd452a557066eab8f87c34, registru documentar edadfc1eeb61d3c25f4ce9104ad70996d8539732, blob 83fdff8ca17e2d81c63df514fb085241ac0a6f59. Sursa anuală imutabilă [030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Recalcul Decimal precizie 60; nu efectuăm replay nou, nu modificăm cod, protecții ori politici și nu repornim Grok.

**E246 · P0 · Verificare calendaristică a geometriei monetare în afara eșantionului preferențial de garduri.** Criteriu fixat înainte de extragerea rezultatelor: prima zi UTC cu origin al unui ciclu complet Calibrated H1, luni–vineri, din fiecare lună distinctă cu activitate în feedbackul anual (nu selectăm NET, motivul închiderii, volum ori semnal). Rezultă exact 14 octombrie 2024 (20), 1 noiembrie 2024 (15), 29 septembrie 2025 (12), 47 total incl. 44 în afara celor 85 E243. Nu este pe toate semnalele, nu este OOS și nici statistic independent de cercetarea precedentă; începuturile perioadelor active pot avea suport învățat redus.

47 fragmente admissions originale recuperate și autentificate (6.016 rânduri, integral conservate cu SHA256/blob/limite de clock în manifest) conform indexului blob a5955650676808c5f05bb16e7b3e6b88e42c5255; pentru datele 2024, intervale contigue 00002–00025 și 00311–00322, marginile de timp strict anterior și ulterior zilei; toate 36 cereri efective identificate cu revalidare și gate, 35 cicluri și un refuz. Feedback/closed/management autentificate din E243 (bloburi 12d6725dead5caa9aee1235d9c1afd39e7be5eb3, ac4479dc20cbe76891afcdf9b7863d3f9555863a, index management eacb28c607b08d45fa681d443a9a6de154f573d4). Recitire și reconciliere după ID, volum, clock, sume NET, prima cerere; nu se atribuie maxim monetar pe traseu în lipsa fragmentelor money. 12 cicluri ETHUSD din 29 septembrie au feedback/management complet, însă lipsesc distribuțiile fill: fragmentele 00739–00747 au eșuat cu Transport closed; 00738 se termină 28 sep 22:00:15, 00748 începe 30 sep 01:00:15; ruta RAW 00739 și citirea tree mare au eșuat și ele. Nu imputăm valori, nu pretindem că fișierele nu există în sursa originală.

| Indicator | 14 oct 2024 | 1 nov 2024 | 29 sep 2025 | Total feedback |
|---|---:|---:|---:|---:|
| Cicluri complete | 20 | 15 | 12 | 47 |
| BRUT EUR | +7,253212 | −0,549952 | +0,439131 | +7,142392 |
| Cost BRUT−NET EUR | 4,086238 | 1,810777 | 0,409244 | 6,306259 |
| NET EUR | +3,166974 | −2,360729 | +0,029887 | +0,836133 |
| Distribuții la fill disponibile | 20 | 15 | 0 | 35 |
| Probabilitate TARGET modelată medie | 25,4904% | 38,0270% | — | 30,8633% (35) |
| Țintă payoff NET modelat T_raw median EUR | 3,205304 | 1,843637 | — | 2,095815 (35) |
| Mediană T_raw/R | 0,202616 | 0,124297 | — | 0,160151 (35) |
| T_raw/R sub 0,25 | 13/20 | 14/15 | — | 27/35 |
| T_raw/R sub 0,50 | 20/20 | 15/15 | — | 35/35 |
| Suport median M15 / zile distincte / ESS | 93 / 5 / 21,287 | 407 / 21 / 115,707 | — | 93 / 5 / 21,287 |
| Cereri TARGET inițiale (înainte H) | 0 | 3 | 6 | 9 |

În cele 35 distribuții, T_raw=max(ScenarioNet−C) este identificată unic prin cardinalitatea TARGET; suma Stop+Target+Terminal și media ponderată corectată se reconciliază; la două suprapuneri E243 T/p identice. 7.965 scenarii, 9 STOP, zero AmbiguousScenarios raportate. Pentru cele 33 complet noi față de 82 disponibile anterior: 25/33 sub 0,25R, 33/33 sub 0,50R, mediană T/R=0,158938R, NET +1,339669 EUR; 27 au T_raw ≥1 EUR, numai 7 au NET ≥1 EUR (nu pretindem maxime intermediare). Două cereri de protecție înainte de H în 35 (5,71%) față de 22/82 (26,83%) din cohorta cu model E243. Prin urmare asimetria geometrică persistă și în noua populație mai puțin influențată de garda timpurie, inclusiv în populația net pozitivă. Toate 3 cereri TARGET inițiale cunoscute au T/R sub 0,10 și NET fiecare sub 1 EUR: P47608 +0,216046, P47675 +0,496558, P47742 +0,901150. p≥0,5 (5): T med 0,864856, T/R med 0,060174, 4 pozitive, NET +1,421202, niciun NET≥1; p<0,5 (30): T med 2,176321, T/R med 0,168917, NET −0,614957. Contraproba: nu echivalăm ținta mică cu pierdere inevitabilă și nici p mare cu inutilitate universală.

**Uniune fără dublare pe ID:** E243 + E246 = 129 cicluri cu feedback, NET −25,957755 EUR; 115 modele (82+33 noi; 14 fără distribuții), NET −25,455362. 92/115 (80%) au T/R sub 0,25; 113/115 (98,26%) sub 0,50. Σp_TARGET=38,092308 vs 12 cereri TARGET inițiale în 115; aceasta NU este calibrare binomială sau diferență între câștiguri estimate și pierdute; ieșiri concurente și politica comună. Cele 115 nu sunt 115 probe independente. Contraproba semnal/calibrare: toate cele 20 din 14 oct au C=0, Σm_raw=+37,195797, ΣL=+32,757706, NET +3,166974 și zero cereri target inițiale. 8 continuări fără cerere la H, 9 închideri pentru sursă necunoscută, 2 REDUCE la H, 1 gard înainte H. Scorurile nu sunt PnL datorat. În noiembrie Σm_raw=+4,418971, C=+2,891590, NET −2,360729, 3 medii brute nepozitive devenite pozitive după C; suport diferit. În ambele date, durata, geometria, disponibilitatea sursei și execuția au roluri distincte.

**E247 · P0 · Recensământul complet al intențiilor din cele două zile recuperate, inclusiv refuzul.** 36 JOINT_REQUEST_OPEN, JOINT_PATH_REQUEST, ROBUST_FILL_DISTRIBUTION_REVALIDATION, JOINT_PATH_FILL_REVALIDATION, ROBUST_FILL_OVERLAPPING_GATES; exact o OPEN_INTENT_TERMINAL_REFUSAL, 35 fill realizate în feedback. 1.258 rânduri JOINT_ACTUAL_LEGAL_VOLUME, 1.886 geometry incl. hipotetice, 628 JOINT_HYPOTHETICAL_RELEASE_VOLUME, 292 JOINT_WAIT_NO_LEGAL_VOLUME (rândurile nu sunt număr de semnale ori oportunități independente). Pereche exactă cu candidat anterior cererii, același clock/simbol/sens/H/volum/risc/L/LowerLog și operanzi geometry egali cu PathRequest; la fill reconciliere cu feedback R și moment, diferențe minuscule decimal tratate cu toleranță 1e−22. Pentru toate 36, distribuția economică rămâne admisibilă pozitivă la fill inclusiv refuzul. Descompunere ΔL=ΔM_raw+ΔC−Δpenalty, identitatea din E235 aplicată unei date calendaristice complete (nu eșantioane de redeschidere după gard).

| Metrică | Toate 36 | Cele 35 executate | Refuzul |
|---|---:|---:|---:|
| ΣL cerere EUR | 40,684114 | 38,002525 | 2,681589 |
| ΣL fill/revalidare EUR | 40,588319 | 38,044325 | 2,543994 |
| ΔL EUR | −0,095795 | +0,041800 | −0,137595 |
| ΔM_raw EUR | −0,209687 | −0,072099 | −0,137588 |
| ΔC EUR | −0,015602 | −0,015602 | 0 |
| Δpenalty EUR | −0,129494 | −0,129501 | +0,000007 |
| ΔR EUR | +0,595383 | +0,456875 | +0,138508 |

18/36 L scade, 19/36 R crește, latență mediană 650ms/max 9.711ms. Pentru 35 executate, L agregată **crește** puțin în timp ce NET realizat rămâne +0,806245 EUR, nu +38,044325. Nu atribuim această diferență întârzierii fill, nici nu considerăm suma L profit pierdut. OrderedRemainingShadow la 36 indică zero UnknownIntraBar în această populație și Σ(RemainingLowerMeanEur−LegacyMeanEur) −0,860912 EUR, diagnostic de model neautoritar, nu cost real sau test al riscului cauzal.

**Martor nou P20294 EURUSD, 14 oct 2024 19:00:15 UTC:** exact [admissions-00021](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00021.json) (cerere și refuz, ordinale în intents.json; candidat autorizat la originea cererii). Intenție 5.000 unități SHORT, R0=30,471983, E_request=305,068827, plafon individual 30,506883, headroom 0,034900 EUR. La 256ms: R=30,610491, E_fill=304,952543, plafon 30,495254, headroom **−0,115237 EUR**. ΔR=+0,138508, reducerea plafonului 0,011628; reconciliere headroom exactă I_fill−R=(I_req−R0)+0,10(E_fill−E_req)−ΔR. L=+2,543994, LowerLog pozitiv, T=6,144079, p=25,4917%; headroom global +53,422903, marjă +23,457280, funding cunoscut, margin/stop false. Refuzul este efectiv FILL_REVALIDATION_REFUSED, ReservationReleasedOnly=true, RealBrokerCancellation=false; nu ciclu, nu pierdere/profit ratat cuantificabil. Garda individuală a funcționat **corect**, nu cauza ce trebuie eliminată. Dovadă de discontinuitate cerere→execuție pe o frontieră legală, nu argument pentru creșterea riscului.

**E248 · P0 · Alternativa legală discretă și interacțiunile de capital, fără execuție contrafactuală.** [JointCycleCapital.cs L145–202](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L145-L202) enumeră mărimi min/max și fracții geometrice ale max, rotunjite legal; extinderea grilei e condiționată de ExpandedVolumeStudy; exactUnits revalidează exclusiv volumul cerut și ținta ofertei. [Program.cs L650–699](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L650-L699) refuză la fill dacă volumul cerut depășește 0,10 equity sau alte condiții; nu încearcă automat o unitate mai mică pe acea instrucțiune. În P20294, volume evaluate anterior cererii în aceeași tuplă: 1.000, 2.000, 5.000; cel mai bun candidat lower-volume logat este 2.000 cu R=12,188793 și L=1,072636; cel ales 5.000 L=2,681589. Nu demonstrăm că 2.000 ar fi fost admis la fill, că 3.000/4.000 ar fi avut avantaj ori că reducerea volumului ar fi profitabilă; trebuie reevaluare legală nouă la quote/portofoliu curent, fără ordine duplicate. 29/36 selectează max volum eșantionat în tuplă înaintea cererii, 23/36 au candidat eșantionat mai mic fezabil la acel ceas; nici max eșantionat nu certifică optimul global. Pe cele 35 realizate, 28 max eșantionat și 22 cu lower-volume fezabil la request.

Reconstrucție limite [E202] I=.10E, G=.30P−(P−E)−(HeldAndPendingRisk−ownRisk), M_cap=.70F−OtherPendingMargin la fill; utilizare relativă R/I, R/G, M/M_cap. 35 fill: limită cea mai apropiată individuală 3, globală 15, marjă 17 (nu generalizăm predominanța globală E202 de la realocări). Medianele utilizării 55,156%, 34,392%, 51,738%; headroom global median 44,522347 EUR. 2 protecții timpurii în 35 au headroom minim la request 19,557897 EUR (P20507; NET −0,165035) și 3,228421 EUR (P48394; NET −3,633830), headroom global la fill 52,711445 și 3,553605 EUR. Niciuna nu ar fi eliminată de un filtru fix de headroom<2 EUR la request: acesta ar fi exclus 7 intenții (1 refuz, 6 fill NET −2,296076, între ele o cerere TARGET inițială), fără a identifica cele două protecții ulterioare. Contraprobă suplimentară la E232; nu le atribuim unei singure rezervări, portofoliul și equity evoluează. Eșantion foarte mic pentru garduri în noile zile.

**Soluții/criterii falsificabile — neimplementate, numai la mandat OWNER:** 1) instrumentare pasivă a frontierei discrete la origin, request și fill: limite I/G/M actuale, risc per unitate/volum legal/fee/minime, cost marginal, T/stop/rezervă, scoring și versiune Source, motiv refuz exact; separare risc individual, global și marjă. 2) La test ulterior autorizat, explorare a unui fallback cauzal legal per candidat după schimbarea quote, fără relaxarea gărzii, pe același portofoliu și o singură autoritate; dacă intenția veche a expirat, anulare clară și reevaluare fără suprapunere, fără promisiunea fill-ului. Nu impune buffer monetar fix ori lot minim universal; se respinge alternativa dacă nu îmbunătățește NET/robustețe/HARD21 fără degradarea DD strict sub 30%, costuri sau frecvență artificială. 3) Validare matched cohorts, timp și resurse controlate, apoi 12 luni consecutive nativ C#, 300 EUR unic și paritate Core–Replay–Cloud, nu simulare contrafactuală considerată rezultatul autentic. E249 următoare: investigație cauzală a disponibilității sursei după admiterea economică în date calendaristice complete, corelată cu requote/refusal, portofoliu și identitatea barierelor; selecție predefinită înaintea extragerii, păstrarea diferenței între traseu observat și contrafactual, nu repetarea E210–212. Verdict UNDEMONSTRATED/NO-GO. ZERO LIVE/DEMO/Cloud/ordine reale, fără rulare nativă, Grok rămâne suspendat.

**Probe conservate:** MXM_E246-248_probe_2026-12-23.zip, 7.139.175 octeți, SHA256 5c448283ddd6d0213873d06e3186619c6ec91d1f0b707c98690dc315035ed84f. Salvat persistent în Library OWNER, probe originale autentificate și manifest, ZIP verificat; recalcule identice într-un director nou. Nu presupunem acces automat al Grok la Library, OWNER poate furniza arhiva la reluare.

## Ediția 55 · E243–E245 · Extensia suportului de barieră, geometria monetară condiționată și recensământul ieșirilor concurente

**Custodie și continuitate.** Transfer E242→E243 recuperat din Library; anexa v54 1.043.837 octeți, SHA256 1786768b126e66bd8fe3c75e97b87e560b490e80890afe39226c6d9494bd21a9, verificată byte-identic; indexare integrală automată a celor 8.283 linii, consultare aprofundată a secțiunilor relevante (nu echivalează cu o nouă reverificare semantică a fiecărui experiment istoric). Main 0e85f67dcac2513d96cd452a557066eab8f87c34 și registrul comun 0afa5ca64775567422dcd456a9935387fd4f916d, blob 644a796d267ae2b78cc954bc427a74537fe4e564, confruntate direct înainte de lucru. Probe E237–239 și E240–242 verificate conform SHA256SUMS și SHA256 arhive din transfer. Sursă istorică imutabilă [030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Scripturi standard library Decimal 60; niciun replay nou, ordin, schimbare a codului, gărzii sau mandatului; Grok suspendat.

**E243 · P0 · Extindere după disponibilitatea probei, nu selecție pe NET sau motiv.** Înainte de extragerea noilor distribuții s-a fixat recensământul tuturor ciclurilor complete Calibrated H1 ale căror fill-uri și întreg intervalul de viață se află strict între marginile unui grup contiguu al celor 59 fragmente money E237 (7.552 rânduri autentificate). Rezultă exact 85/392: toate 55 anterioare și 30 noi. Criteriul implică acoperire retrospectivă, durată și eșantionare preferențială lângă garduri; NU este un eșantion aleator/OOS, nici independent de E201/E224. Feedback 392 (blob 12d6725dead5caa9aee1235d9c1afd39e7be5eb3), 402 fragmente close (blob ac4479dc20cbe76891afcdf9b7863d3f9555863a), 8 fragmente management autentificate index eacb28c607b08d45fa681d443a9a6de154f573d4; toate cererile REDUCE/CLOSE corelate după ID, volum, timp, 392 cicluri monetar complete. La cele 85, 87 cereri și fill-uri de ieșire, două reduceri, cash + valoarea de lichidare per ID, sumă cash per ciclu egală cu NET în toleranță 1e−22; 4.680 valori observate cunoscute/34 necunoscute. Recalculul celor 55 reproduce maximele și la cerere E237 și 53 valori T/p E240.

53 fragmente admissions autentificate (6.784 rânduri; index blob a5955650676808c5f05bb16e7b3e6b88e42c5255), 58 rânduri ROBUST_FILL_DISTRIBUTION_REVALIDATION + JOINT_PATH_FILL_REVALIDATION pentru 29/30 noi, 26 fragmente conțin extrageri. Lexeme numerice, ordinal zero-based, blob/SHA256 și surse păstrate. Fragmentul 00747 nu a putut fi recuperat prin connector; nu imputăm P535435 ETHUSD (NET −0,558519 EUR, traseu observat complet); P534399/P536719 lipsă conform E240. Total 82/85 distribuții cunoscute, 3 lipsă toate ETHUSD, NET lipsă −0,793786 EUR. În toate 82, DistributionAuthority=MATCHED_M15_PATH_CURRENT_TERMS, T=max(ScenarioNetEur−C)>0 are multiplicitate exactă egală TargetScenarios, unică între valori pozitive cu multiplicitate cel puțin K; suma Stop+Target+Terminal și media ponderată cu C se reconciliază. Suportul M15 efectiv ponderat diagnostic ESS=(Σw)^2/Σw² (nu număr de observații independente, nu interval de încredere). Nu estimăm masă STOP din simplele cardinalități sau minimul vectorului.

| Indicator | 55 anterior | 30 suplimentar | 85 total |
|---|---:|---:|---:|
| BRUT EUR | −4,236994 | −12,080478 | −16,317472 |
| Cost net raportat BRUT−NET EUR | 7,021651 | 4,249695 | 11,271346 |
| NET EUR | −11,258645 | −16,330173 | −27,588818 |
| Cicluri pozitive | 26 | 7 | 33 |
| Durată mediană (min, fill→terminal) | 60,000 | 37,605 | 59,669 |
| Distribuții la fill disponibile | 53 | 29 | 82 |
| Masă TARGET medie | 34,049% | 33,596% | 33,889% |
| Suport M15 median (scenarii) | 295 | 317 | 295 |
| Zile distincte mediană / ESS median | 15 / 79,597 | 17 / 79,597 | 15 / 79,597 |
| T_raw median EUR | 1,974317 | 2,238466 | 2,005242 |
| Mediană T_raw/R | 0,169384 | 0,181270 | 0,177014 |
| T_raw/R sub 0,25 | 44/53 | 23/29 | 67/82 |
| T_raw/R sub 0,50 | 52/53 | 28/29 | 80/82 |
| T_raw ≥1 EUR (model) | 41 | 22 | 63 |
| Max observat ≥1 EUR în H înainte primei cereri, între modele disponibile | 13 | 1 | 14 |
| Max observat ≥1 EUR înainte cererii terminale | 14 | 1 | 15 |
| NET final ≥1 EUR între modele disponibile | 5 | 3 | 8 |
| Cerere TARGET inițială înainte H (model disponibil) | 4 | 5 | 9 |

63/82 au T_raw≥1 EUR; în această subpopulație 14/63 ating ≥1 EUR în marcaje strict pre-prima cerere în H, 15/63 pre-terminal, 7/63 terminal, NET −26,178157 EUR. Dintre cele 9 cereri TARGET inițiale cu model, 9/9 V la cerere≥T_raw; 7/9 NET terminal≥T_raw. Aceasta falsifică ipoteza simplistă că T_raw identificat nu ar avea legătură cu payoff la cererea inițială, nu certifică preț exact sau target contrafactual. 31.837 scenarii, 36 STOP, 32/82 cu stop, 0 AmbiguousScenarios raportate; modelul M15, selecția și ordinea intrabar necertificată persistă. Nicio cerere terminală STOP în 392; nu deducem subestimarea stopului din acest fapt. H=OriginAt+3600000, nu fill+1h.

| Prima etapă de ieșire (model disponibil) | N | Σp_TARGET | Mediană T/R | NET EUR |
|---|---:|---:|---:|---:|
| TARGET înainte de H | 9 | 3,828092 | 0,089294 | +12,652462 |
| Sursă necunoscută înainte H | 10 | 3,856665 | 0,115657 | +0,984763 |
| Protecție globală înainte H | 22 | 6,931026 | 0,201456 | −27,421328 |
| Cerere economică la H | 17 | 4,891679 | 0,181466 | −4,868559 |
| REDUCE la H | 2 | 0,502132 | 0,242803 | +1,500976 |
| Continuare fără cerere la H | 22 | 7,779246 | 0,169636 | −9,643347 |

Σp_TARGET=27,788839, 9/82 incidente autentice ale cererii inițiale, nu 27,79 „câștiguri datorate”. Protecția/sursa și schimbarea autorității concurează cu atingerea barierei; evenimentele nu sunt independente. 16 cu p≥0,5: 4 target inițial, 3 protecție, 3 sursă, 1 economic la H, 5 continuare. Nicio extrapolare a traiectoriei după lichidare. Cele 22 cu prima cerere protecție au 19 ținte modelate ≥1 EUR, însă 0 maxime eșantionate ≥1 EUR până la cerere (23 cicluri incl. ETH cu NET −27,979847, toate nepozitive); rata de materializare este o observație de politică, nu eficiența contrafactuală a gărzii. Maximele pot rata extreme intraminut.

**E244 · P0 · Probabilitate mare de target ≠ productivitate monetară și nici avantaj NET brut de corecție.** Pentru fiecare dintre 82, p normalizat, T_raw>0, m_o=(rawmean−pT)/(1−p) și m=pT+(1−p)m_o; când m_o<0, p_BE=−m_o/(T−m_o). Este identitate a distribuției condiționate originale, NU prag universal, estimare de probabilitate nouă sau regulă de tranzacționare. Comparație fixă p<0,5 vs ≥0,5:

| Grup | N | Mediana T EUR | Mediana T/R | ΣpT EUR | Σ(1−p)m_o EUR | Σm EUR | NET final EUR |
|---|---:|---:|---:|---:|---:|---:|---:|
| p<0,5 | 66 | 2,268935 | 0,191118 | 53,734199 | +11,487461 | +65,221660 | −22,371276 |
| p≥0,5 | 16 | 0,882144 | 0,056799 | 12,994923 | −7,095548 | +5,899375 | −4,423756 |

În toate 16 de masă mare, m_o<0; 4/16 p<p_BE. Costul efectiv ex post / T modelat median 12,801% vs 5,194%; nu îl scădem din T încă o dată (T include costurile modelate). 21 cu T/R<0,1: mediană T 0,768021, mediană p 50,1179%, NET −2,933655. Cele 15 cu T/R≥0,25 au mediană T 5,671824, p 25,1561%, NET −1,496355; nu sunt strategii contrafactuale, nu constituie prag recomandat. IMPORTANT contraproba: pe 29 suplimentare, contribuția non-target este **pozitivă +8,597141** (vs −4,205228 în 53 inițiale), corecția agregată **negativă −5,196065 EUR** (vs +9,708259). Totuși NET al celor 29 −15,771653, media brută de corecție însumată +35,097712. Deci problema nu se explică exclusiv prin calibrarea pozitivă sau prin rezultate non-target negative agregate. 8/82 medii brute de corecție ≤0 devin pozitive după C, 2/82 C>T (cele două din vechea cohortă); 2/29 suplimentare depind de C pentru semnul mediei.

Două noi martori contrastanți: P44346 EURJPY p=65,024%, T=0,316180 EUR, R=15,729663 EUR, T/R=0,020101, m_o=−0,902866 EUR, p_BE=74,063%, m=−0,110194, C=+0,310554, L=+0,138304, NET −0,562148 (protecție globală, max pre-cerere 0,028923). P41931 EURJPY p=50,175%, T=0,768021, T/R=0,047090, m_o=−0,860032, p_BE=52,826%, m=−0,043164, C=+0,442359, L=+0,300397, NET +0,778660 (TARGET inițial; V cerere +0,772616). Același defect potențial de interpretare a corecției nu implică inevitabil un rezultat negativ individual; nici profitul unui ciclu nu certifică edge. Nu recomandăm eliminarea C globală, forțarea unui R:R sau apropierea universală a stopului.

**E245 · P0 · Recensământul cererilor concurente pentru toate cele 392 cicluri Calibrated, inclusiv 307 fără traseu complet recuperat.** Reclasificare după momentul primei cereri efective din management, nu doar reason terminal ori momentul fill. Toate 392: BRUT −2,799063, cost BRUT−NET 62,100731, NET −64,899795 EUR; 181 pozitive. 307 externe: BRUT +13,518409, cost 50,829385, NET −37,310977 EUR. Selecția de 85 supra-reprezintă protecțiile timpurii: 23/85 (27,06%) față de 25/307 (8,14%); 10/85 target inițial (11,76%) vs 59/307 (19,22%). Prin urmare nici observația de 9/82 vs Σp, nici geometria lotului nu se generalizează la 392 fără distribuții suplimentare. Nu tratăm cele 307 drept modele respinse sau absente în sursa originală.

| Prima cerere, raportat la origin | N total | NET cicluri EUR | Mediană R EUR |
|---|---:|---:|---:|
| TARGET înainte H | 69 | +77,447423 | 10,795414 |
| Sursă necunoscută înainte H | 90 | −16,939507 | 12,243453 |
| Protecție globală înainte H | 48 | −49,921204 | 14,519408 |
| Economic la H | 81 | −31,408744 | 12,943273 |
| REDUCE la H | 7 | +8,835866 | 20,452683 |
| Nicio cerere la/prior H, continuare | 97 | −52,913628 | 13,636122 |

| Strict înainte de minute de la OriginAt | TARGET | Sursă necunoscută | Protecție globală | Fără primă cerere încă |
|---|---:|---:|---:|---:|
| 5 | 11 | 20 | 14 | 347 |
| 15 | 30 | 55 | 30 | 277 |
| 30 | 43 | 70 | 35 | 244 |
| 60 (excl. H) | 69 | 90 | 48 | 185 |

138/392 au o cerere concurentă sursă/protecție înainte H (35,20%), 69/392 target (17,60%); după H se schimbă autoritatea, deci nu clasificăm toate 124 cereri terminale TARGET ca bariere inițiale (124 terminal vs 69 prima cerere, nu simplă diferență cauzală). 97 continuări fără cerere la H au NET terminal −52,913628 EUR; acest lucru singur nu demonstrează că lichidarea la H ar fi mai bună și nu autorizează time-exit universal. Concentrare temporală deja cunoscută E213: 282 cicluri oct 2024 (68 acoperite), 85 nov 2024 (13 acoperite), 25 sep 2025 (4 acoperite); ACOPERIRE neuniformă. Praguri de timp fixate descriptiv, fără teste binomiale/survival cauzal, fără imputare a endpointurilor; 392 reprezintă feedback complet al acestei politici istorice, nu univers de semnale, nici experiențe independente.

**Soluții/criterii pentru Grok (numai când OWNER decide; neimplementate):** (1) separă calibrarea masei barierei M15 și payoff-ului fizic raw de probabilitatea de ieșire efectivă sub politica comună (sursă/guard/management); loguri de risc concurent cu Source/target/stop/rezervă/origin/versiune, clock request vs fill; orice shadow de traiectorie ulterioară trebuie etichetat separat, disponibil numai la maturizare, fără respingerea gărzii. (2) Optimizează valoarea NET totală și incrementală condiționată de capital comun, granularitate, costuri, suport/uncertainty și oportunitate concurentă, nu p_TARGET izolat, nu un prag fix în EUR, și nu impune o anumită geometrie R:R ex post. M15 support ESS nu dovedește independență; evaluare temporală pe blocuri predefinite și separarea expunerilor. (3) Falsificare: comparație cronologică autorizată ulterioară pe aceleași intrări finite și surse, cu protecții intacte și apoi evaluare completă nativă 12 luni 300 EUR, DD sub 30%, HARD21, costuri, robustețe pe săptămâni și instrumente, paritate Core–Replay–Cloud. Respinge alternativa dacă plusul NET se pierde la costuri/indisponibilitate sau dacă degradează riscul/calitatea ori crește artificial ciclurile. Instrumentare pasivă propusă E205/E241 rămâne esențială. (4) E246 următoare: recuperează țintit distribuții de fill pentru o cohortă determinată de intervale calendaristice complete și critică acoperirea preferențială, în special cele 307 externe; investighează modelat vs executabil hazardul concurent, fără a repeta E243–245; dacă date târzii nu sunt recuperabile, delimitare explicită, nu completare inventată. Verdict economic UNDEMONSTRATED/NO-GO. ZERO LIVE/DEMO/Cloud/ordine reale, fără rulare nativă.

**Probe conservate:** MXM_E243-245_probe_2026-12-23.zip, 13.395.524 octeți, SHA256 17bd4e2f943ce95a45ada684a0ac8697253d2d62ffb17aacfcce52b4ca0a47de. Arhivă integrală local verificată și salvată în Library OWNER, incluzând toate cele 53 fragmente admissions originale autentificate, 59 money, 8 management, feedback, scripturi și manifest; nu presupunem acces automat al Grok la Library, probele pot fi furnizate de OWNER la reluare. Rezultate recalculate identic, manifest verificat.

## Ediția 54 · E240–E242 · Ținta monetară necorectată, autoritatea țintei după reînnoire și ieșirile concurente în H inițială

**Custodie:** continuare E237–E239/v53, SHA256 Library 1553608dc53af04a55033d30feff437e2603a449316a0d005796dbba95bebcfb, 1.028.216 octeți; probe E237–239 SHA256 bd0e4f46ec404d24b55469ca77e6082ca9fa7ae2caad66fe6f0c8ddb360eae00; registru comun 1aba1513de27820174cc9d2999da44eb185a19fd blob b36419e43a26a530d2bcaaae8fc807b5c34fd53f, main 0e85f67dcac2513d96cd452a557066eab8f87c34 recitite direct. Reutilizare probă autenticată și recalcul independent: cohorta fixă E229–E239, 55 cicluri complete Calibrated (NET −11,258645 EUR), fără selecție pe rezultat, 53 cu distribuție fill, două ETHUSD fără distribuții (P534399/P536719). Nu pretindem că este cohortă independentă statistic de toate cercetările anterioare; E201 a aplicat ideea T/R altei cohorte (realocări), E224–E226 au urmărit cohorta altor familii de selectie; E205 a stabilit deja deficitul de autoritate după REDUCE. Nou aici: separare monetară exactă la fill plus partiția cronologică a tuturor ieșirilor TARGET din redeschiderile după gard, inclusiv cazul de target cu NET final negativ și ieșirile concurente înaintea H. Calcul Decimal precizie 60, script study240.py; rezultatele E237 și 783 extrase admisii autentificate E234 păstrate identic, fragment 00748 integral verificat, 8 fragmente management întregi reautentificate față de index. Origine: [arhivă imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Nu efectuăm replay nou; nu modificăm cod, protecții, autoritate, mandate.

**E240 · P0 · Ținta monetară efectiv modelată la intrare vs maxima distribuției calibrate.** E238 a comparat explicit T_cal=max(ScenarioNetEur) (valoare maximă distribuție *calibrată*, nu valoare fizic executabilă a țintei). De rafinat pentru geometrie monetară: C=CalibrationCorrectionEur din JOINT_PATH_FILL_REVALIDATION, T_raw=max(ScenarioNetEur−C). [JointPathOpportunity.cs L88–118,149–185](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L88-L118) calculează net original la level-ul de țintă sub termenii/FX/spread curente modelate, adaugă corecția C comună tuturor scenariilor la L185 (nu o încasează brokerul). În 53/53 T_raw>0 și multiplicitatea exactă a lui coincide cu TargetScenarios K>0; este unica valoare pozitivă cu multiplicitate>=K. Stop+Target+Terminal=reconciliate, mediile ponderate după normalizarea masei plus C reproduc MeanEur la 1e−22; R=InitialRiskEur din feedback E237. C pozitivă 32, negativă 7, zero 14, sumă +9,708259 EUR (efect pe estimările de payoff, NU flux monetar). T_raw este payoff-ul NET modelat la ținta inițială sub condițiile fill și finanțarea folosită de model, nu prețul de TP sau promisiune de realizare la alt FX/spread/fill. Separarea nu infirmă cifrele E238, ci corectează interpretarea lor ca prag economic al țintei.

| Geometrie monetară n=53 | Valoare |
|---|---:|
| Sumă T_raw | 132,675815 EUR |
| Sumă T_cal | 142,384073 EUR |
| Mediană T_raw / T_cal | 1,974317 / 2,263111 EUR |
| Sumă R inițial (rezervat la momente diferite) | 728,660744 EUR |
| Sumă T_raw / sumă R | 0,182082R |
| Mediană T_raw/R | 0,169384R |
| Maxim T_raw/R | 0,546976R |
| T_raw/R sub 0,10 / 0,25 / 0,50 / 1 | 13 / 44 / 52 / 53 |

| Prag monetar | T_raw ≥ | T_cal ≥ |
|---|---:|---:|
| 0,50 EUR | 49 | 49 |
| 1 EUR | 41 | 42 |
| 2 EUR | 26 | 30 |
| 3 EUR | 18 | 21 |

41/53 au țintă inițială modelată >=1 EUR, însă dintre acești 41 numai 13 ating >=1 la maximul eșantionat din H inițial înainte de prima cerere, 14 pe traseu strict anterior cererii terminale și 5 terminal; NET grup −9,095985 EUR. Deci problema nu se reduce la faptul că ținta setată în bani ar fi mereu de ordinul cenților: există și un deficit de materializare a amplitudinii modelate, la volum și politică efective. Totodată 44/53 au țintă sub 0,25R, asimetrie semnificativă față de rezerva inițială (aceasta nu este pierderea stop realizată). Niciuna >=1R; nu rezultă automat că trebuie apropiat stopul ori crescut volumul. Sumele de ținte/riscuri sunt descriptive pe cicluri la ceasuri diferite, nu equity/riscuri simultane. Masa target mediană 0,251918, contribuție ponderată target +40,228550 EUR, non-target −4,205228 EUR (37/53 negative), media necorectată total +36,023322 EUR, media calibrată total +45,731581 EUR. Nu interpretăm suma estimărilor ca profit cert; non-target include terminal/stop. Pragurile T_raw vs T_cal sunt distincte: maxime strict pre-H/pre-cerere 0 pentru ambele; V la cerere terminală >=T_raw în 4 din 43 cu cerere cunoscută vs 1 >=T_cal; NET final >=T_raw 3/53 vs 1/53 >=T_cal; H cutoff >=T_raw 3 vs 1. Exact cele 4 sunt din grupul țintei inițiale (E241). E237 valorile eșantionate și metoda cash+liquidation rămân valabile.

**E241 · P0 · 17 ieșiri cu motiv FORECAST_MONETARY_TARGET_REACHED nu sunt 17 atingeri ale țintei inițiale.** Verificare identitate/ceas REQUEST_CLOSE în E237 și în toate management, reason identic, fără confundarea fill-ului terminal după H cu o reînnoire. [JointCycleCapital.cs L180–202](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L180-L202) caută combinațiile de volume legale și ținte; [JointPathOpportunity.cs L66–86](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L66-L86) folosește ținta inițială plus cuantile de amplitudine .35/.50/.75, distincte și favorabile. La reînnoire: [Program.cs L486–493,530–532](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L486-L493) apelează direct env.Build(symbol,H,at,side), evaluează ManageJointCapital și, dacă next!=null și fără pending, înlocuiește întreaga Source, ratchet stop și max risc per unitate; dacă autoritatea expiră și next lipsește, închide. [RobustDistribution.cs L136–157](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L136-L157) reconstruiește targetBid=media ponderată endpoint, target=bid pentru LONG, ask proiectat pentru SHORT, iar căutarea fallback PathTargetCandidates este exclusiv heldSide==null; la held nu reexecută căutarea țintelor per volum legal din JointChoice. [JointCycleCapital.cs L457–469,471–476](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L457-L469) evaluează distribuția de payoff incremental a succesorului pe unități rămase, ratchet stop, fără corecție a intrării C (PathDistribution L152: position is null). Diferență arhitecturală dovedită, NU afirmație că noua țintă este mereu mai mică sau că managementul trebuie să repete politica de deschidere. Incremental HOLD și payoff terminal total au obiective diferite.

| Clasificare după strict înainte de primul H și cererile efective | N | NET final EUR | Mediană NET EUR | V la cerere total EUR | T_raw total disponibil EUR |
|---|---:|---:|---:|---:|---:|
| Țintă inițială (cerere înainte de H, fără reducere) | 5 | +5,389636 | +0,480350 | +5,419739 | 5,338687 (4/5) |
| Integral, după reînnoirea autorității | 11 | +6,609714 | +0,138722 | +6,464720 | 32,895758 (11/11) |
| Traseu cu reducere P31133 | 1 | +1,648764 | +1,648764 | +1,667115 | 3,334661 |
| Total | 17 | +13,648115 | — | +13,551574 | 41,569106 (16/17) |

Pentru cele 11 fără reducere, prima și ultima cerere sunt aceeași și ulterior H, deci nu există pending close anterior; codul la expirare obligă next valabil sau cerere close. Șase au trecut un ceas succesoral, cinci două (16 instalări deduse determinist din ceasurile/cererile efective și politica descrisă; prețurile exacte ale surselor instalate nu sunt logate). Pentru P31133, cerere REDUCE la H și fill ulterior: nu tratăm drept instalare de succesor la acel H (deficiența E205). Pentru primele 4 cu T_raw disponibil, 4/4 V la cerere>=T_raw, diferență mică +0,000521…+0,034852 EUR, 3/4 NET>=T_raw: verificare coerentă a identificării țintei necorectate, nu certitudine TP la preț identic. P536719 este al cincilea, V la cerere +0,028113, final +0,026239, T_raw necunoscut.

În grupul celor 11 reînnoite, 0/11 V la cerere și NET terminal >=T_raw de intrare; 4 cereri sunt sub 0,10 EUR și 5 rezultate finale sub 0,10 EUR, unul singur >=1 EUR. Caz P32373: T_raw 4,375484, V la cerere target +0,000011 EUR, NET +0,018503. P53361: T_raw 1,244832, V la cerere target +0,005205 EUR, terminal −0,000831 EUR, diferență −0,006036 în 0,216 secunde. [Program.cs L704–714](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L704-L714) declanșează dacă prețul executabil atinge **ținta sursei curente** și rezultatul condițional după costurile incluse este strict pozitiv; nu impune avantaj economic minim în EUR/R ori buffer explicit între cerere și fill în acea condiție. NET terminal poate fi negativ, demonstrat. Nu interpretăm diferența cerere–fill drept slippage pur: valoare monetară variabilă, reevaluare, costuri, executabilitate. TARGET este motiv de cerere, nu certificare de profit final.

**Contraproba indispensabilă**: cele 11 selectate ex post pe închidere target după reînnoire aveau V sumă la H −3,293147 EUR, devenit +6,464720 la cerere și +6,609714 terminal (creștere +9,902861 față de H; 10/11 au NET final mai mare decât V la H, unul mai mic). Reînnoirea poate recupera pierderi; nu eliminăm managementul din cauza țintei mici și nu pretindem că diferența dintre T_raw inițial și terminal era recuperabilă. Cei 20 continuatori integral E239 includ și 9 alte motive; întreg grupul rămâne −6,159724 EUR, deci selecția celor 11 nu este evaluarea politicii HOLD. **Limită critică de observabilitate:** PublicOffer [Program.cs L403](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L403) nu conține Stop/Target/ReserveStop; Close L419–423 raportează doar PublicOffer(successor/competitor), iar logul comparațiilor L508–513 nu raportează nivelul sursei held instalate. Cele 8 fragmente prezente nu au eveniment explicit de commit TP succesor. Nu reconstruim sau inventăm prețul nou, payoff-ul exact la target succesor, reducerea geometrică ori atingerea sa intermediară. Pentru verificare directă trebuie loguri/artefacte operand sau instrumentare pasivă la replay; ipoteza schimbării defavorabile a țintei rămâne deschisă.

**E242 · P0 · Incidența țintelor inițiale și ieșirile concurente — nu confundăm masa TARGET cu rata de câștig autentică.** Dintre cele 53 cu distribuție, masa TARGET per ofertă, sumă ponderată pe scenarii normalizate cu greutățile autentice, total 18,045980 (medie 34,0490%, mediană 25,1918%). Au existat 4 cereri target inițiale strict înainte de H, în cohorta disponibilă, dar populațiile nu sunt comparabile direct ca binomial/rate calibrare: ieșiri concurente timpuriu global/sursă, traiectorii reale eșantionate, rezervări comune, model M15, selecție și nicio certificare de independență. Partiție exhaustivă a cererilor în H inițială:

| Prima etapă de ieșire | N | Sumă mase TARGET modelate | NET final EUR |
|---|---:|---:|---:|
| Țintă inițială înainte de H | 4 | 1,505358 | +5,363397 |
| Sursă necunoscută, cerere înainte de H | 7 | 2,856445 | +1,488002 |
| Protecție globală, înainte de H | 8 | 2,895153 | −9,071040 |
| Cerere economică la H | 13 | 3,262257 | −4,292779 |
| Continuare integrală la H | 20 | 7,275207 | −6,159724 |
| Reducere la H | 1 | 0,251561 | +1,648764 |

Total 53, NET −11,023379 EUR. Cele 53 **includ P535502** (fill parțial recuperat); nu confundăm populația de 52 perechi E234. Cele 2 lipsă dau restul până la −11,258645 EUR. În 23.493 scenarii (număr, nu masă), 28 STOP, 24/53 distribuții cu cel puțin un STOP; în traseele acestei cohorte niciun motiv terminal STOP. Nu folosim acest raport drept dovadă de subestimare a riscului: global guard și sursa necunoscută sunt cauze concurente care pot preceda barierele. Noua întrebare P0: separarea **hazardului de atingere target/stop** de hazardul de închidere la protecția globală sau indisponibilitatea sursei și de decizia la H. 9/53 au masă TARGET>=.50 fără cerere target inițială efectivă, dar nu avem traiectoria contrafactuală până la H după lichidare sau independența. Nu calcula p-value din aceste numere. Cifrele sunt descriptive, nu backtest alternativ.

**Soluție propusă și criteriu falsificabil, fără implementare până la mandatul OWNER:** 1) telemetrie unică pentru originea/versiunea Source, Target/Stop/ReserveStop, payoff brut și NET total/existing cash + residual, C, R și volumul legal; la fiecare H, comparație cauzală a țintei existente față de candidate succesoare, același clock/quote, costuri inclusiv incertitudine de execuție, valoare incrementală și alternativă deja finanțabilă, fără optimizare ex post; log explicit next evaluat/instalat/refuzat, la partial reziduu și autoritate. 2) Separă optimizarea inițială a țintei de politica de management (HOLD/REDUCE/CLOSE), măsoară target request pozitiv vs target fill NET real; nu forța 1 EUR, nu permite tranzacții incompatibile cu capitalul, nu mărește riscul pentru a atinge praguri. 3) În replay nativ cronologic păstrează portofoliul unic 300 EUR, gardurile neschimbate și DD global <30%, costuri legal executabile și target/stop atribuibile; evaluări separate de observator shadow al traiectoriei ulterioare care nu memorează viitorul și de politica implementată; teste distincte pe cohortă și intervale neexpuse. 4) Falsificare: dacă țintele succesoare nu măresc productivitatea NET, robustețea anuală/săptămânală și HARD21 fără degradare DD, sau dacă avantajul dispare după costuri și surse lipsă, respinge alternativa; nu compensa cu creșterea artificială a frecvenței. E243 prioritate: urmărirea distribuțiilor de probabilitate de barieră inițială vs ieșiri concurente pe populație lărgită disponibilă, comparând suportul M15, amplitudinea target și monetizarea (fără extrapolare nejustificată). Verdict UNDEMONSTRATED/NO-GO. ZERO LIVE/DEMO/Cloud/ordine, Grok rămâne suspendat, main și codul nemodificate.


## Ediția 53 · E237–E239 · Traseul monetar efectiv după fill, amplitudinea realizabilă observată și continuarea după autoritatea inițială H1

**Custodie:** continuitate E236/v52, SHA256 Library c870bcb5753d003fb9449f7f6a4f74ada44660cec82c5a7f83f5307c1991bd10, 1.016.146 octeți; registru comun d2d5652df57a2ab758cbb9f6e571a9ca8044a82c blob a1d5d97459f92a3c4408bb891a740b78702106af; main 0e85f67dcac2513d96cd452a557066eab8f87c34 recitit direct. E237–E239 continuă cohorta fixă E229–E236; nu selectăm în funcție de câștig ori rezultat final, nu executăm backtest nou, nu schimbăm protecțiile sau codul.

**E237 · P0 · Reconstrucția cash + valoarea de lichidare a fiecărei poziții între fill și cererea/execuția terminală.** Cohorta exactă: 42 ceasuri de readmitere la următorul HH:00:15 după lichidare globală completă, 55 cicluri realizate, 26 pozitive/29 nepozitive, NET total −11,258645 EUR. Recensământul celor 55 este complet, inclusiv 3 ETHUSD fără perechi cerere/fill complete E234. Din [arhiva imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation) (commit complet 030ae7d002fbcce72d7acf1923bf9ec065624903), 59 fragmente money complete (43 reutilizate, 16 nou recuperate), 7.552 rânduri, autentificate SHA256 contra index original blob 10625295ad580ce7bf3e0eb92517fec08774e950; hash Git și limite de fragment în sources.json/ranges.json; 8 management și feedback originale. Selecția rederivată integral; 55 OPEN_FILL, 56 cereri close/reduce și 56 rezoluții fill, o reducere parțială P31133 EURJPY, fără finanțare pentru această cohortă. Reconciliere Decimal pe poziție a CashDelta cumulat cu NET complet, toleranță 1e−22 EUR. Nu se însumează soldurile globale ca PnL de poziție.

Definiție: V(t)=suma CashDelta postată pentru identitatea de ciclu până la evenimentul t (include taxa de deschidere și eventualul cash din reducere) + FloatingLiquidationEur al unităților rămase, care include costul lichidării; nu scădem acest cost a doua oară. Terminal V=NET complet. Ordinea rândurilor păstrează evenimentele la același ceas; maximele din analiză exclud strict ceasul cererii terminale. Pentru fereastra inițială se limitează suplimentar la H=OriginAt+3.600.000 ms și strict înainte de prima cerere close/reduce. 3.463 valori observate cunoscute, 21 necunoscute în 10 poziții: necunoscut NU înseamnă zero. Marcaje observate (minute/evenimente), nu maxim tick-by-tick, nu ofertă garantat executabilă a unei alte politici. 45 cereri terminale cu valoare cunoscută: V la cerere total −10,605205, NET terminal acelorași 45 −10,427322, diferență +0,177883 EUR. Celelalte 10 cereri au sursă necunoscută; nu atribuim automat diferența slippage-ului. Mediana maximului observat înainte de cererea terminală = +0,367025 EUR (aceeași mediană înaintea H inițial); 38 cicluri au maxim pozitiv; 13 din 29 nepozitive terminal au avut valoare pozitivă observată anterior; în 45/55 maximul retrospectiv depășește NET final. Acest ultim număr nu este profit recuperabil și nu validează ieșirea după maxim.

| Motiv terminal | Cicluri | NET EUR | Mediană maxim observat pre-cerere EUR | Maxim pozitiv |
|---|---:|---:|---:|---:|
| Protecție globală | 14 | −19,521153 | −0,078494 | 5 |
| Target monetar | 17 | +13,648115 | +0,518403 | 15 |
| Închidere economică | 14 | −4,554285 | +0,425798 | 10 |
| Sursă monetară necunoscută | 10 | −0,831323 | +0,285760 | 8 |

**E238 · P0 · Frontiera productivității monetare observate (observația transversală OWNER), fără prag universal impus.**

| Prag diagnostic | În prima H înaintea primei cereri | Întreg traseul strict pre-cerere terminală | NET terminal ≥ prag | NET ≤0 deși maxim pre-cerere ≥ prag |
|---|---:|---:|---:|---:|
| 0,50 EUR | 24 | 24 | 11 | 8 |
| 1 EUR | 13 | 14 | 5 | 4 |
| 2 EUR | 4 | 4 | 2 | 0 |
| 3 EUR | 2 | 3 | 2 | 0 |
| 0,10 R inițial | 6 | 7 | 5 | — |

Toate numerele din 55. La 1 EUR 14 au avut amplitudine observată, 41 nu (nu excludem extreme între marcaje); doar 5 final. Dintre cele patru pierderi după ≥1 EUR: P34229 +1,432921 → −0,840286 (închidere economică), P35057 +1,084516 → −0,083470 (sursă necunoscută), P37374 +1,145062 → −0,018446 (închidere economică), P42071 +1,145419 → −1,091222 (sursă necunoscută); toate maximele deja în H inițial. Niciuna nu are motiv terminal protecția globală; totuși P34093 (protecție globală) a avut +1,090073 înaintea cererii și final +0,841736. Nu deducem că oricare dintre aceste poziții trebuia închisă la maxim. Pierderile grupului protecție globală rămân semnificative, dar 13/14 nu au atins un maxim eșantionat de 1 EUR înaintea cererii; pentru grupul nepozitiv mediana maximului eșantionat este −0,018510 EUR, față de +0,653636 pentru câștigători. Productivitatea redusă NU poate fi explicată exclusiv prin renunțarea la câștiguri mari deja existente. Este compatibilă cu semnale/amplitudine/dimensionare/costuri insuficiente și cu o problemă distinctă de retenție a valorii pe subpopulații; cauzalitatea și alternativa executabilă rămân deschise.

Pentru 53/55 (52 fill revalidate complet în E234 plus P535502 documentat separat), comparăm valorile L=LowerMeanEur, M=MeanEur și T=max(ScenarioNetEur) la fill; multiplicitatea maximului T coincide exact cu TargetScenarios>0 pentru fiecare. T este valoarea maximă a distribuției simulate inițiale, nu garantarea TP broker; L/M sunt statistici, nu obligații ale fiecărui ciclu. Lipsesc distribuțiile P534399/P536719; nu imputăm. L: 24 ≥L în H inițial strict înaintea primei cereri, 25 în traseul strict pre-terminal, 13 terminal, 12 ating pre-terminal dar final sub L. M: 18/21/11/10. T: 0/0/1/0; 43 cereri terminale cu V cunoscut și model disponibil, una ≥T la cerere (P41793 T +0,467270, V +0,489583, NET +0,480350); aceeași este singura ≥T terminal. La cutoff H sub politica efectivă: 9/53 ≥L, 7/53 ≥M, 1/53 ≥T. Lipsa atingerii T în marcaje strict anterioare nu implică lipsa atingerii intraminut sau nevalabilitatea tuturor țintelor: acestea se pot schimba la reînnoire, iar cele 17 motive target terminal nu sunt echivalente cu atingerea T inițial. Nu estimăm calibrare probabilistică dintr-o comparație de praguri pe cohortă mică selectată.

**E239 · P0 · Contraproba ieșirii universale H1 și verificarea locală a managementului cu estimări HOLD.** H este ceasul de autoritate inițială (nu o oră de la fill). Definim N_cut=NET terminal dacă ciclul s-a închis până la H, altfel V de la primul MARK la H înainte de deciziile acelui ceas. Toate 55 cunoscute. Partiție după cererea efectivă, nu după simplul fapt că fill terminal este ulterior:

| Stare reală la H | N | N_cut EUR | NET final EUR | Diferența EUR | Îmbunătățite/înrăutățite |
|---|---:|---:|---:|---:|---:|
| Terminal până la H | 20 | −2,193401 | −2,193401 | 0 | 0/0 |
| Cerere terminală la H, fill ulterior | 14 | −4,695802 | −4,554285 | +0,141518 | 6/8 |
| Continuare fără cerere close/reduce la H | 20 | −9,440039 | −6,159724 | +3,280315 | 12/8 |
| Reducere parțială P31133 | 1 | +0,011915 | +1,648764 | +1,636850 | 1/0 |
| Total diagnostic | 55 | −16,317328 | −11,258645 | +5,058683 | 19/16 |

N_cut este o secțiune individuală la momente diferite și condiționată pe traseul politicii realizate; nu este equity simultană sau backtest contrafactual cu lichidare universală. Cele 14 cereri terminale la H nu sunt HOLD. Cei 20 continuatori au recuperat agregat 3,28 EUR față de propria marcă, dar rămân cu NET negativ. P31133 are reducere, nu HOLD integral. Astfel, eliminarea universală a continuării este nejustificată; managementul trebuie diferențiat, cu protecții intacte și avantaj incremental validat.

În 8 fragmente management: 68 rânduri JOINT_HOLD_REDUCE_CLOSE_COMPARISON, 20 ceasuri poziție distincte, 13 ceasuri efectiv continuate (9 identități), 7 cereri/pending close/reduce (7 identități, nu le numim HOLD). Pentru cele 13 efectiv continuate, fără reducere între t și următorul H, valoare cunoscută la t și până la următorul H (NET terminal dacă anterior, altfel MARK). Suma HoldLowerEur pozitivă +11,295913 versus increment monetar observat +3,610645, 7 incrementări pozitive, 6 negative, numai 6/13 ating sau depășesc estimarea. Episoadele pot aparține aceluiași ciclu, nu reprezintă PnL portofoliu sau validare independentă. [Program.cs L475–532](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L475-L532) gard înaintea managementului, pending distinct, reînnoire sursă sau închidere la autoritate expirată fără succes de reînnoire; [JointCycleCapital.cs L457–523](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L457-L523) comparator incremental HOLD/REDUCE/CLOSE. Absența unei comparații logate nu înseamnă valoare HOLD zero. Rezultatul sugerează nevoia de validare condiționată a distribuției incrementale și de verificare a transmisiei sursei, dar nu stabilește cauzalitatea sau o regulă alternativă.

**Direcție executivă falsificabilă pentru Grok (numai când OWNER decide reluarea):** (1) separă eligibilitatea contract/volum/marjă/risc și mărimea câștigului net potențial de calitatea semnalului; univers informațional păstrat, univers monetar reevaluat dinamic la capitalul real fără forțare; (2) verifică distribuția inițială T, amplitudinea eșantionată, raportul risc/recompensă, costurile și disponibilitatea sursei comparativ pe același volum legal; descompune ținta originală față de ținta succesoare; (3) testează managementul pe replay pereche cronologic, candidat stabilit ex ante, costuri/quote legal, același portofoliu/capital 300 EUR, aceeași protecție globală, fără lookahead, nu maxim retrospectiv; distingerea incremental HOLD, REDUCE, CLOSE, deficit de semnal și oportunități respinse; (4) verifică transfer economic între schimbarea de țintă și închidere target, distribuția pe simbol/regim și frontieră monetară; prioritate E240 urmărirea țintelor inițiale și succesoare, reconciliere cu motivul terminal, fără a dubla E225 sau E236. De falsificat prin lipsa îmbunătățirii robuste NET/DD/HARD21 și a productivității monetare, nu prin creșterea artificială a numărului de tranzacții. Nici pragul 1 EUR, nici 0,1R nu sunt prescripții universale. Nu relaxăm protecții, nu majorăm riscul forțat, nu schimbăm main, nu lansăm workflow/backtest nou sau LIVE/DEMO/Cloud; verdict UNDEMONSTRATED/NO-GO neschimbat. Probe E237–239: script Decimal, originalele money/management/feedback, indici, extrase admisii autentificate anterior, manifest, rezultate pe identitate și pe marcă, source istoric înghețat; pachetul Library documentar. Limitare: o singură cohortă Calibrated selectată pe redeschidere efectivă; lipsa distribuției a două ETHUSD, 21 marcaje necunoscute, frecvență de observație neuniformă; nu inferăm câștig garantat, nici efect economic anual al alternativei. Investigația este completă pentru întrebările delimitate, nu pentru proiect.


## Ediția 52 · E234–E236 · Revalidarea semnalului la fill, descompunerea exactă a utilității și rezultatul economic ulterior

23 decembrie 2026. Continuare E231–E233, fără restart, fără modificare a strategiei sau a mandatului OWNER. Menținem cercetarea interacțiunii semnal, dimensionare, costuri, geometrie, management, protecții; observația privind productivitatea monetară rămâne criteriu transversal, nu prag universal de profit/trade. Capital istoric unic 300 EUR, DD global strict sub 30%, HARD21, ≥12 luni consecutive, univers monetar dinamic separat de informațional, un cBot nativ stateless, paritate Core–Replay–Cloud. Grok suspendat până la decizie explicită OWNER; fără modificare de cod/main, PR, workflow nou, LIVE/DEMO/Cloud sau ordine. Verdict UNDEMONSTRATED / NO-GO. Checkpoint v51 SHA256 d57c94b9a40ea807f1b24c37689e5c4ca4cfe5cc2b9f566f3a9f7d997c610b9c; registru comun 56af496d49d156b43fe6c4f63faae596ff316440 blob 42799e47c0e9f3354c2f00bd49c4e4dcc9e11e8d, main 0e85f67dcac2513d96cd452a557066eab8f87c34 recitite direct înainte de actualizare.

**E234 · P0 · Reconcilierea cerere→revalidare tuturor intențiilor din cohorta E231 pentru care datele sunt recuperabile, inclusiv refuzul.** Nu repetă E194 (42 de realocări pe Donor/Search/Calibrated), ci studiază populația distinctă E229/E231 a redeschiderilor realizate în Calibrated la următorul HH:00:15 după protecție globală. Recalculare a selecției din 8 fragmente management autentificate și corpusul de feedback; toate 42 ceasuri, 55 cicluri realizate ulterioare distincte. În cele 41 fragmente money autentificate E231, la fiecare origin până la prima marcă calendaristică: 56 cereri REQUEST_OPEN, 55 OPEN_FILL și exact o expirare MODEL_OPEN_INTENT_EXPIRED (P34653). Toate 56 legături cerere–rezoluție univoce, fără unmatched; acestea nu reprezintă toate ofertele evaluate înaintea cererii și nu sunt recensământ anual al refuzurilor. [Arhivă imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Recuperare selectivă: 140 fragmente admissions complete descărcate și autentificate (17.920 rânduri conform indexului admissions blob a5955650676808c5f05bb16e7b3e6b88e42c5255); dintre acestea 57 conțin 783 rânduri relevante, extrase cu lexemele numerice originale, ordinal zero-based, blob și SHA256 ale fragmentului întreg. Nu duplicăm toate fișierele mari în Library; scriptul reextract.py permite verificarea exactă a celor 783 rânduri folosind cele 57 fișiere originale din commitul imutabil. Indexul existent, cele 41 money, cele 8 management și feedback-ul sunt păstrate, iar calculele Decimal reproductibile în study234.py. Pentru 39/42 ceasuri, 53/56 intenții (52 fill-uri și un refuz) au pereche completă JOINT_REQUEST_OPEN, JOINT_PATH_REQUEST, ROBUST_FILL_DISTRIBUTION_REVALIDATION, JOINT_PATH_FILL_REVALIDATION, ROBUST_FILL_OVERLAPPING_GATES; aceeași identitate/forecast origin/H1/simbol/sens/volum legal/ceas de cerere și rezoluție, riscul fill coincide feedback unde există ciclu. Lipsesc perechile P534399/P535502/P536719 (ETHUSD final septembrie 2025) din cauza erorii de transport la fragmente mari; am încercat inclusiv fragmentele finale direct, cu 743/744/745/747/750/761/762 indisponibile. Recuperat separat [00748](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00748.json), SHA256 3b1e3b3c8239fe0caf2b205dab05c0a2b116d1525818a6c3567733b767da4f36, 128 rânduri; P535502 are numai fill revalidat (rândurile 16–18), LowerMean +0,271338 EUR, R=5,832044 EUR, NET +0,148603 EUR, cererea nesalvată aici. Nu îl includem în comparația pereche. Total 141 fragmente originale admissions autentificate (inclusiv 00748, conservat complet), 18.048 rânduri verificate; 53 perechi analitice și 1 fill parțial documentat; celelalte 2 fără pereche, toate trei cu feedback cunoscut. Subpopulația recuperabilă nu este eșantion aleator/OOS, cele trei excluderi sunt același simbol/regim tardiv.

[JointCycleCapital.cs L186–244](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L186-L244) consemnează utilitatea volumului legal ales; [Program.cs L640–701](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L640-L701) revalidează aceeași sursă și volum la quote ulterior, cu R_new=max(R_vechi, risc recalculat). Utilitatea conservatoare L=LowerMeanEur; nu o confundăm cu Mean, LowerExpectedLog, target monetar ori NET realizat. Pentru toate 53, L_request>0 și LowerLog>0; toate 52 fill valide și pozitive la revalidare, singurul refuz P34653 are L_fill<0, ambele gate-uri economice negative (E233), headroom numeric pozitiv +0,452948 EUR. Nu declarăm toate refuzurile anuale economice: cohorta este condiționată pe redeschidere realizată și nu include candidați fără cereri. L fill nu reprezintă o promisiune de payoff; intervalul request→rezoluție 2–16.099 ms, mediană 634 ms.

| Populație pereche | N | L cerere însumat EUR | L fill însumat EUR | Diferență EUR | Declin / creștere | NET realizat EUR |
|---|---:|---:|---:|---:|---|---:|
| Toate inclusiv refuz | 53 | 36,483080 | 35,318355 | −1,164725 | 31 / 22 | −11,171982 (52 fill) |
| Exclusiv fill-uri realizate | 52 | 36,446186 | 35,320562 | −1,125624 | 30 / 22 | −11,171982 |
| Refuz P34653 | 1 | 0,036895 | −0,002207 | −0,039102 | 1 / 0 | fără ciclu |
| EURJPY | 10 | 7,452202 | 7,452856 | +0,000654 | 5 / 5 | +5,150153 |
| EURUSD (inclusiv refuz) | 18 | 5,270399 | 5,139191 | −0,131208 | 12 / 6 | −1,650372 (17 fill) |
| GBPUSD | 25 | 23,760480 | 22,726308 | −1,034172 | 14 / 11 | −14,671763 |

Declin agregat L la 52 fill −3,08845% din L_request; scăderi individuale totale −1,459425 și creșteri +0,333801 EUR. Mediana diferenței −0,003094 EUR; extreme −0,555127 și +0,078754 EUR. Risc fill crescut efectiv (>1e−21 EUR) la 28/52, sumă creștere +1,027126 EUR; în 26 din 30 scăderi L și în numai 2 din 22 creșteri L (asociere empirică cu quote/riscul recalculat, nu cauzalitate; codul impune max, nu permite reducerea R la fill). Toate fill-uri același volum legal; nicio degradare atribuită schimbării volumului. R însumat 722,828701 EUR este sumă de rezerve inițiale pe cicluri alternative temporale, NU expunerea simultană / capital nou. Calificarea nu este schimbată.

**E235 · P0 · Descompunerea exactă a degradării utilității: payoff mediu, calibrare și penalizare.** Pentru toate 53 intenții recuperate, legătură exactă cu JOINT_ACTUAL_LEGAL_VOLUME al volumului/sensului/H/ceasului cerut, aceeași rezervă, LowerMean și LowerExpectedLog, JOINT_PATH_VOLUME_GEOMETRY cu Operands exact egale cu JOINT_PATH_REQUEST, candidat causal anterior cererii; dacă apar echivalente, verificăm identitatea distribuției economice. Zero ambiguități de distribuție. La revalidare, toate 53 au ScenarioOrigins, ScenarioWeights și ScenarioDays identice cu request; ponderile și suportul nu se schimbă la trecerea dintre momente. Media ponderată din ScenarioNetEur reproduce MeanEur la 1e−21 EUR la ambele momente. [JointPathOpportunity.cs L151–187](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L151-L187) adaugă corecția uniformă C=CalibrationCorrectionEur fiecărui scenariu; M_raw=M−C; U=M−L penalizare monetară conservatoare din utilitate (nu interval statistic formal certificat). Identitate exactă ΔL=ΔM_raw+ΔC−ΔU. Nu atribuim ΔM_raw exclusiv spread/slippage: include reproiecția traseelor, geometria/bariera, cotația/conversia și costurile condiționale, inclusiv schimbarea scenariilor care ating targetul.

| Populație | N | ΣΔM_raw EUR | ΣΔC EUR | ΣΔU EUR | ΣΔL EUR |
|---|---:|---:|---:|---:|---:|
| Toate perechile | 53 | −1,271609 | +0,039304 | −0,067580 | −1,164725 |
| L în scădere | 31 | −1,675590 | +0,123787 | −0,053277 | −1,498526 |
| L în creștere | 22 | +0,403981 | −0,084483 | −0,014303 | +0,333801 |
| Refuz P34653 | 1 | −0,034235 | −0,001773 | +0,003093 | −0,039102 |

Toate cele 31 scăderi ale L au scădere a mediei M, iar 7 au și creștere a penalizării U. În toate 53, M scade în 33; U crește în 12; corecția C se schimbă în 39; numărul de scenarii target se schimbă în 24; numărul de scenarii stop nu se schimbă în nicio pereche (nu dovedește identitate individuală a tuturor cauzelor). Trecere a cel puțin unui scenariu ponderat de la net pozitiv la nepozitiv în 19/53, invers în 20/53. Calibrarea și scăderea penalizării compensează parțial pierderea de payoff mediu NET modelat înainte de calibrare; în cohortă declinul agregat nu provine din înăsprirea penalizării statistice. Nu relaxăm penalizarea și nu presupunem validitate a scenariilor istorice pe tick-uri: CONDITIONAL_CURRENT_SPREAD_FX_AND_TERMS, HistoricalExecutablePathCertified=false, ExactStopFillCertified=false, corecția nu certifică transferul politicii gestionate.

P23112 GBPUSD: 4.161ms, L 1,683078→1,127950 (−0,555127), ΔM_raw −0,568366, ΔC=0, ΔU −0,013239, NET +0,027630 EUR. P24965 GBPUSD: 1.607ms, L 1,676567→1,365351 (−0,311216), ΔM_raw −0,358901, ΔC=0, ΔU −0,047685, NET +0,138722 EUR. P34653 (EURUSD refuzat) ΔM_raw −0,034235, ΔC −0,001773, ΔU +0,003093, L trece prin zero; revalidarea blochează, nu garda globală. Cazul P34990 lichidat foarte rapid E228: L **crește** +0,027807 la fill (2,373149→2,400955), dar NET −0,556168. Deci utilitate mai bună la intrare nu împiedică nici fragilitatea H, nici pierderea ulterioară.

**E236 · P0 · Separarea efectului temporal al revalidării de productivitatea monetară ulterioară.** Cele 52 fill au L_request mediană 0,410086 EUR, L_fill mediană 0,440321 EUR, R inițial median 13,490637 EUR. Total L_fill +35,320562 vs NET realizat −11,171982 EUR; diferență aritmetică −46,492544 EUR, NU profit pierdut, cost incremental al gărzii sau estimare de efect cauzal: L este scor de distribuție condițională inițială, închiderea efectivă poate fi anticipată, gestionată sau amânată. Nu este cuantificarea payoff-ului unei politici alternative. Din 52, 24 cicluri NET pozitive (sumă +19,112893 EUR, mediană 0,489232 EUR), 28 negative (sumă −30,284874 EUR); numai 5 cicluri NET ≥1 EUR; mediană NET integrală −0,013846, medie −0,214846 EUR. 3/52 au L≥.10R atât la cerere cât și la fill (același număr, nu garantează identități egale); rate agregate ponderate în R L_request/R_request=0,050493 și L_fill/R_fill=0,048864, NET/R_fill=−0,015456. Confirmă că productivitatea monetară insuficientă este relevantă; nu impunem minim de 1 EUR sau .1R universal, nu mărim arbitrar volumul și nu schimbăm DD/HARD21. 30 fill cu scădere L: NET −5,345433 EUR, 15 pozitive; 22 fill cu creștere L: NET −5,826549, 9 pozitive. Scăderea la fill nu separă rezultatele câștigătoare de cele pierzătoare în această cohortă.

| Motiv terminal realizat (clasificare retrospectivă) | N | ΣL cerere EUR | ΣL fill EUR | ΔL EUR | NET cicluri EUR |
|---|---:|---:|---:|---:|---:|
| CURRENT_MONETARY_SOURCE_UNKNOWN | 10 | 6,812345 | 6,788289 | −0,024056 | −0,831323 |
| FORECAST_MONETARY_TARGET_REACHED | 15 | 11,794476 | 10,900251 | −0,894225 | +13,473272 |
| MODEL_UNTRANSMITTED_INTEGRATED_REMAINING_ECONOMIC_CLOSE | 13 | 7,767326 | 7,566653 | −0,200673 | −4,292779 |
| PROJECTED_GLOBAL_HELD_PENDING_PROTECTION | 14 | 10,072038 | 10,065369 | −0,006669 | −19,521153 |

Cele 14 lichidări globale au avantaj conservator aproape identic la request și fill (ΔL însumat −0,006669 EUR), însă NET −19,521153; acestea sunt aceleași 14 recidive directe E229, nu un nou efect independent. Cele 15 închideri TARGET au cea mai mare deteriorare însumată L la fill, însă NET pozitiv +13,473272. Astfel, slippage/întârzierea între request și fill nu este explicație suficientă pentru pierderea cohortelor. Nu declarăm producerea pierderii de către gardă (E209 arată că mare parte era deja prezentă la cerere terminală), și nu certificăm predicția la termen fără traseu contrafactual. Praguri descriptive L_fill≥1 EUR: 12 fill, NET +1,890225 vs 40 sub 1 NET −13,062206; ≥2 EUR: 3 fill +4,706761 vs 49 sub 2 −15,878743. Alte praguri în results.txt. Aceste partiții sunt realizate retrospectiv (informația L_fill nu e disponibilă la request) și nu autorizează prag absolut: rezultate pe grupuri corelate, aceeași carte de capital, alegerea și managementul s-ar schimba într-un replay alternativ. E224 oferă contraexemplu XAUUSD pentru filtrul absolut.

**Prioritate E237+:** test cauzal separabil, perechi same-entry/same-volume/same-frozen-source; 1) la origin/request/fill păstrează payoff scenariu înainte/după corecție, identitate scenarii, barrier/quote/FX/costuri/fee, risk înainte/după și cauză independentă a oricărui refuz; evaluare inclusiv intenții refuzate și oportunități care nu devin request, pentru a elimina selecția pe fill; 2) la HELD compare traiectoria de valoare monetară observată înainte de țintă/stop/guard și la expirarea H inițial cu distribuția L și probabilitățile actorului, fără interpolare sau substituirea marcilor cu tick-uri neregistrate; test separat pentru reînnoire/REDUCE/early CLOSE și rezerva incrementală E204/E208/E231; 3) observator predicție net la orizont/primă barieră cu costs/volume/cash comune, folosit exclusiv diagnostic înaintea comparării unei politici. A/B control intact, sizing/WAIT/management numai după cauzalitate, fără buffer arbitrar, fără slăbirea DD global ori tranzacționare forțată. Falsificare: dacă distribuția inițială nu explică payoff-ul la orizont/primă barieră din traseul executabil, investigație semnal/geometrie; dacă predicția la termen este bună dar policy NET nu o valorifică, investigăm managementul/autoritatea/protecțiile; dacă ambele slabe, nu promova niciuna în izolare. Numai evaluare nativă autentică anuală, 300 EUR capital unic, DD<30%, HARD21, NET/equity/persistență/OOS poate confirma convergența; aceste probe nu sunt backtest nou și nu acordă autoritate LIVE/DEMO/Cloud.

**Custodie:** pachet E234–E236: manifest 140 fragmente autentificate cu SHA256/blob/număr rânduri, 783 extrase originale cu coordonate din 57 surse, fragment 00748 complet separat, probe E231 reutilizate (41 money, 8 management, feedback/corpus), cod sursă istoric, recalcule Decimal, rezultate, încercări nereușite; script reextract.py pentru verificare față de arhiva imutabilă. Sinteza GitHub este disponibilă Grok la reluarea autorizată OWNER; nu pretindem că Grok a citit-o sau că are acces la Library.

## Ediția 51 · E231–E233 · Frontiera post-fill a întregii cohorte de readmitere, costul filtrării fixe și revalidarea intențiilor simultane

23 decembrie 2026. Continuare E228–E230, fără restart, fără modificarea strategiei/mandatului OWNER. Nu schimbăm obiectivul în prag fix de profit/trade. Menținem cercetarea interacțiunii semnal, dimensionare, costuri, geometrie, management, protecții; capital istoric unic 300 EUR, DD global strict sub 30%, HARD21, ≥12 luni consecutive, univers monetar dinamic separat de informațional, un cBot nativ stateless, paritate Core–Replay–Cloud. Grok suspendat până la decizie explicită OWNER; fără modificare de cod/main, PR, workflow nou, LIVE/DEMO/Cloud sau ordine. Verdict UNDEMONSTRATED / NO-GO. Checkpoint v50 SHA256 99b35b5817a74434bfc9b262bde02644cb690f352a6038f255d7b9490ffc9519; registru comun c87d7d7e72431e2de27df50ec7b2ee4ca9b872d8 blob 35e04a102401898739937daa7ef80e2f8bdb91c3, main 0e85f67dcac2513d96cd452a557066eab8f87c34 recitite direct înainte de actualizare.

**E231 · P0 · Verificarea exhaustivă a frontierei de risc post-fill pentru cele 42 de grupuri E229.** [Arhivă imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Recalculare independentă a selecției din 8 fragmente management deja autentificate și corpusul complet de cicluri/închideri Calibrated; 55 ceasuri globale, 71 cereri terminale directe, 52 roster-uri direct complet lichidate, 42 cu prima redeschidere realizată având origin la următorul HH:00:15, 55 cicluri ulterioare distincte. Fără selecție după NET. Recuperate 41 fragmente money complete cu 5.248 rânduri (inclusiv fragmentul precedent 00264 al cărui ultim clock coincide cu primul clock din 00265 și conține MARK/primul request), 4 fragmente admissions complete 00077, 00081, 00229, 00230 cu 512 rânduri; total 45/5.760, inclusiv fragmentele reutilizate, SHA256 și rânduri exact conform indexurilor originale E228/E213 (money blob 10625295ad580ce7bf3e0eb92517fec08774e950; admissions blob a5955650676808c5f05bb16e7b3e6b88e42c5255). Manifestul conține bloburile, coordonatele și hashurile. În [00077](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00077.json) și [00081](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00081.json) patru fill-uri P22913/P22911/P23114/P23112 arată P underwriting = 325,18360471516481870532582607 încă din 16 octombrie 2024 10:00:15.029 UTC (cel mai timpuriu dintre aceste 4 fill-uri, nu pretindem momentul inițial exact al platoului). Risc de fill, ID și ceas egale cu feedback; P este identic cu upper maxim și P terminal din autoritatea anuală, zero gap/receipt/refuzuri interval, deci reconstrucție prin monotonicitate a upper și autorități în jurul ceasurilor (funding, equity, continuous upper cunoscute la origin și următorul H1 în toate 42; AdmissionAuthority la origin true; în două cazuri la H1 false, nu confundăm cu P necunoscut). Conform surselor E227/E228, nu folosim ObservedPeak în locul underwriting și nu avem log direct P la fiecare MARK.

La ultimul OPEN_FILL din grup, E lichidabilă și funding cunoscute, roster HELD exact egal cu ciclurile readmise, volum integral, H1 neexpirat, zero evenimente de închidere/reducere/finanțare între origin și ultimul fill. În 41/42 zero pending opening rămas; în al 42-lea, P34651, un pending P34653 are R exact recuperat din admissions E233. R_held=sum(InitialRiskEur) pentru toate HELD, R_pending reconstituit din rezerva reală doar pentru acest pending, H1_post = E_post−.70P−R_held−R_pending. Prima marcă la minutul calendaristic următor ultimului fill are E/funding cunoscute și același roster/volum; pentru 41 grupuri R constant, în cazul special pending expiră (E233). E=C+sum(F) verificat la ultimul fill și prima marcă, toleranță 1e−22 EUR. E0 din MARK la HH:00:15, fără HELD/pending; H0 folosește retrospectiv R de la ultimul fill și P platou, deci referință, nu reconstrucție autoritativă a rezervei efective la request. E0−E_post pozitiv în 42/42, interval 0,034074–0,569008 EUR, mediană 0,129049 EUR; pentru intrări multiple include mișcări între fill-uri, nu pur comision/spread. În toate 42 H1_post strict pozitiv (min 0,182083 EUR), deci **niciun caz din această cohortă nu trece în încălcare numerică proiectată imediat la ultimul fill**. Acest fapt restrânge ipoteza: nu pretindem defect universal pre-fill/post-fill; problema este fragilitatea la variații ulterioare/cost și stare de rezervă, nu certitudinea încălcării la admitere.

| Grupuri readmise | N | Cicluri | NET integral EUR | H1_post minim / mediană / maxim EUR |
|---|---:|---:|---:|---|
| Toate | 42 | 55 | −11,258645 | 0,182083 / 2,307425 / 15,223296 |
| Cu recidivă globală | 10 | 15 | −19,446794 | 0,182083 / 1,108647 / 15,223296 |
| Fără recidivă | 32 | 40 | +8,188149 | 0,480934 / 2,729734 / 13,754375 |
| NET grup pozitiv | 18 | 25 | +16,881744 | 0,480934 / 2,846267 / 13,754375 |
| NET grup negativ | 24 | 30 | −28,140389 | 0,182083 / 2,113430 / 15,223296 |
| Subset recidive sub 60s | 3 | 5 | −1,778086 | 0,182083 / 0,242413 / 0,259261 |

Rezerva fragilă corelează descriptiv cu recidiva, dar nu o determină: P22913/P22911 au H1_post 15,223296, H la prima marcă 15,052698 EUR și, ulterior, cel puțin o poziție terminală globală, NET grup −5,762353 EUR. Puternica suprapunere a domeniilor, cohorte corelate și motiv terminal cunoscut retrospectiv; nu derivăm relație cauzală, probabilitate calibrată de ruină sau performanță OOS. Comparația privește exact grupurile readmise imediat după protecție în Calibrated, nu totalitatea intrărilor și nu Donor/Search.

**E232 · P0 · Infirmarea unui prag absolut fix de headroom ca soluție suficientă.** Sensibilitate aritmetică descriptivă, praguri de 0,25/0,50/1/2/5 EUR pe H1_post observat; etichetele de rezultat sunt ulterioare. Nu tratăm H1_post efectiv ca informație disponibilă înaintea cererii și nu efectuăm replay cu excludere, re-dimensionare sau redistribuire. Numai contribuția contabilă a grupurilor aflate sub prag, inclusiv cazul cu pending:

| H1_post <= EUR | Grupuri selectate | Cu recidivă | Recidivă rapidă | Grupuri NET pozitiv | NET grupuri pozitive EUR | NET total selectat EUR |
|---:|---:|---:|---:|---:|---:|---:|
| 0,25 | 2 | 2 | 2 | 0 | 0 | −1,027719 |
| 0,50 | 6 | 4 | 3 | 2 | +1,376118 | −0,947472 |
| 1,00 | 11 | 5 | 3 | 6 | +8,643353 | +5,411246 |
| 2,00 | 18 | 6 | 3 | 8 | +9,094597 | +3,585027 |
| 5,00 | 32 | 9 | 3 | 10 | +9,556429 | −9,293486 |

La 1 EUR, cele cinci grupuri negative însumează −3,232107 EUR, cele șase pozitive +8,643353 EUR, contribuția NET a subsetului +5,411246 EUR. P55181 (06 nov) H1_post 0,766002 și NET +3,750176; P33419/P33417 (23 oct) H1_post 0,915478 și NET +2,442277; P45077 (30 oct) H1_post 0,494017 și NET +0,847612. P34651 are rezervă pending temporară, H1_post 0,480934 și NET +0,528506 (E233). Un prag mic nu elimină toate recidivele; un prag mai mare selectează și grupuri profitabile. Nu propunem .25/.50/1/2/5 ca nouă gardă; efectul asupra book-ului întreg și oportunităților alternative nu poate fi dedus prin scăderea acestor NET-uri, deoarece capitalul/peak/ranking/alegerea/managementul ulterior s-ar schimba. Nici nu confundăm headroom cu profit pe tranzacție. Constatările susțin un model cauzal al rezervelor suplimentare, nu o restricție uniformă în EUR.

**E233 · P0 · Separarea traiectoriei monetare, a rezervelor pending și a semnalului economic revalidat.** Primul MARK calendaristic după ultimul fill este la 28,901–44,998 secunde, nu un orizont uniform de 60 s și nu tick-uri continue. Pentru cele 41 grupuri cu R neschimbat, H_post>0 în 41/41, H următoarea marcă <=0 în exact 3/41, toate cu cerere directă globală la aceeași marcă reconciliată și identice cu cele trei episoade rapide E230. 17/41 equity crește, 23/41 equity scade, 1/41 neschimbat. Deteriorarea de E (E_post−E_mark) în cele trei rapide [0,250289; 0,295873 mediană; 0,467401] EUR; 7 recidive mai târzii [−0,561226; 0,166207; 0,305037], H la prima marcă min 0,288500 EUR; 31 fără recidivă [−0,670262; −0,000513; 0,308948], H la prima marcă min 0,484795 EUR. Subsetul NET pozitiv cu R constant (17) are mediană variație −0,055500 EUR, maxim deteriorare 0,138852 EUR în prima marcă; descriptiv, fără calibrare de buffer ori causalitate. Ulterior pierderile și H pot evolua prin management, alte admiteri și variații ale pieței; nicio reducere a protecției nu este justificată.

**Caz exact de pending simultan P34651/P34653**, [admissions 00229](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00229.json) ordinal 126 și [00230](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00230.json) ordinale 4/14/16/17/19/20, [money 00269](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-money-00269.json) ordinale 36–43. 23 octombrie 2024 UTC 20:00:15: GBPUSD SHORT 3000 și EURUSD SHORT 1000 unități cereri la același origin, E flat 255,4518767225 EUR. GBPUSD fill la 20:00:16.126, risc HELD 21,143776637553767530323182700 EUR; EURUSD rămâne pending, R_pending 5,9205041622751761646031460000 EUR, HeldAndPendingRisk exact 27,0642807998289436949263287000 EUR confirmat de ambele fișe la revalidare; E_post GBPUSD 255,1737383950 EUR. H după GBPUSD fill cu pending +0,480934 EUR. La 20:00:16.251, H înainte de expirare +0,480927 EUR. EURUSD are la cerere LowerMean +0,036894704 EUR, LowerLog +0,0001439375, iar după 1,251 s la revalidare LowerMean −0,002206859 EUR / LowerExpectedLog −0,00000915536, Admitted=false, DistributionAndCurrentContractAllowed=false. Riscul de fill EURUSD recalculat 5,9484837045582835070643333000 EUR; GlobalProjectedRisk 97,10213388287102327840429159 EUR < .30P (headroom +0,452948 EUR); IndividualRiskExceeded=false, MarginExceeded=false, StopAlreadyReached=false, funding cunoscut. Prin [Program.cs L651–701](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L651-L701), eșecul utilității distribuționale este suficient pentru refuz; garda globală numerică, marja și riscul individual nu sunt motivul numeric necesar aici. Nu certificăm toate celelalte predicate neexportate independent. [L433–444](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L433-L444) expiră intenția și eliberează rezerva (125 ms după fill GBPUSD), ReservationReleasedOnly=true, RealBrokerCancellation=false: model local, nu anulare broker. H crește la +6,401431 EUR fără schimbarea E datorată eliberării R_pending; la prima marcă +6,763031 EUR și ulterior NET GBPUSD +0,528506. Nu există ciclu EURUSD și nu atribuim un payoff contrafactual. Din cauza interacțiunii rezervă/intenție, categoria P34651 este inclusă în E231/E232 folosind R total la post-fill, dar exclusă din statistica E233 cu R constant. Concluzie: un singur H_post mic poate reprezenta fie risc persistent al poziției, fie rezervă tranzitorie a unei alte intenții; iar un candidat pozitiv la request poate pierde avantajul economic înainte de fill fără a fi respins de capital. **Nu toate refuzurile sau recidivele se explică prin gardă conservatoare.**

**Prioritate de falsificare pentru continuare:** separarea H_held, H_total (cu pending), ocuparea temporală a rezervelor și revalidarea reală a utilității la cotație/volum legal. H_held=E−.70P−R_held este diagnostic, nu înlocuitor al H_total și nu capital liber. Nu se eliberează pending înaintea unui eveniment terminal valid, nu se folosește H_held pentru a ocoli protecția. Test perechi de intenții simultane cu ordine/quote diferite și refuzuri, efecte asupra H înainte/după fill/expirare și valoare marginală comună, inclusiv distribuția Δlower între request și fill (toate semnalele, nu doar cazul P34653), costuri, amplitudine și legal sizing. Observator cauzal: coordonate monetare și temporale comune, fără reutilizare a datelor viitoare, H_post_lower prin scenarii adverse compatibile cu starea book-ului, fără dublarea riscului și costurilor. A/B compară control intact cu instrumentare și eventual volum legal/WAIT condițional, fără introducerea unui prag arbitrar; verificare anuală autentică, 300 EUR capital unic, HARD21, DD<30%, NET/equity/persistență, fără forțare, cu OOS. Falsificare: dacă refuzurile sunt cauzate preponderent de lipsa robustă de avantaj economic la fill sau filtrarea headroom degradează contribuția marginală, nu promova soluția bazată exclusiv pe protecții. Nu este implementare și nu este autorizație pentru execuție. Menținem observația OWNER privind productivitatea monetară, fără să o transformăm în prag universal.

**Custodie:** toate probele în pachetul E231–E233 (41 money, 4 admissions, 8 management autentificate anterior, indexuri, tabele exacte, script Decimal, surse istorice). Registrul GitHub conține sinteza pentru Grok la reluarea autorizată; nu afirm accesul Grok la Library sau că a citit-o. Nu există backtest nou sau declarație de calificare.

## Ediția 50 · E228–E230 · Recidiva protecției după readmitere și frontiera monetară post-fill

23 decembrie 2026. Mandat OWNER neschimbat. Continuare E225–E227, fără restart; investigăm simultan semnale/geometrie/dimensionare/management/protecții, nu deplasăm strategia către un prag arbitrar de profit pe tranzacție. Capital unic 300 EUR în calificarea istorică, DD global strict sub 30%, HARD21, ≥12 luni consecutive, univers monetar dinamic separat de universul informațional, un cBot nativ stateless, paritate Core–Replay–Cloud. Grok suspendat până la decizie explicită OWNER; fără modificare de cod/main, PR, workflow nou, LIVE/DEMO/Cloud sau ordine. Verdict UNDEMONSTRATED / NO-GO. Checkpoint v49 SHA256 b6f6131a4ef4a288a2dea9d12f55415993073e469f7d61f31d8810ffc3cea039; ramură documentară 30e823f498801bacab9971cc5a8213282991f4bc blob e5e0e5f299778900ea471ca424b531d2392ce5de, main 0e85f67dcac2513d96cd452a557066eab8f87c34 recitite direct înainte de actualizare.

**E228 · P0 · Readmitere cu headroom extrem de mic, urmată de protecție globală sub un minut.** După cerere globală XAUUSD Calibrated P34923 la 2024-10-24 00:12:00 UTC și fill terminal la 00:12:00.041 (E227), book fără HELD, equity 251,564758 EUR. Cererea GBPUSD LONG P34990 3000 unități este la 01:00:15, fill după 975 ms. [Admissions 00233](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00233.json), [00234](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-admissions-00234.json) complete cu SHA256 conform index; P34990 din 00234 potrivit ID/At/Decision (ordinal zero-based 29 cerere JOINT_REQUEST_OPEN, 41 validare utilitate, 43 ROBUST_FILL_OVERLAPPING_GATES). [Money 00271](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-money-00271.json) ordinal 115–120 zero-based. LowerMean la request +2,373149 EUR, la fill +2,400955 EUR; distribuția admisă, marjă 119,565 EUR, fee/spread lichidabil și cotație la fill. Pre-fill P=325,18360471516481870532582607, R=23,503889739586614762093803100, HeldAndPendingRisk=OwnRisk=R, zero alte pending margin, E=251,56475827396317580169140503, projected risk 97,12273618078825766572822414 EUR. Individual, margin, stop și distribuție validate. Program.cs [L651–701](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L651-L701) verifică la pre-fill P−E+R < .30P și apoi postează OPEN_FILL, intrarea și fee. [L475–481 (rezerva definită la L389–392)](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L475-L481) folosește la clock rezerva inițială (plus pending opening) și equity lichidabilă. H1 neexpirat; niciun management/REDUCE, nicio finanțare; un singur HELD, zero pending opening la MARK. P la guard reconstruit, nu citit direct, ca E227: peak underwriting la fill egal upper maxim și P terminal, monotonicitate a upper, autorități în ceasurile orare bracketing cunoscute, zero gap/receipt/refuzuri de interval, funding cunoscut și E cunoscut la toate evenimentele relevante. P observat 320,89241980837658915713979435 nu este P efectiv de underwriting.

Definim headroom H=.30P−(P−E+R)=E−.70P−R. H înainte de fill +0,432345 EUR; referință mai strictă .299P +0,107162 EUR cu aceiași operanzi. Deteriorarea de E prin OPEN_FILL 0,250262 EUR se reconciliază cu fee de intrare și floating lichidabil imediat (diferență <1e−23 EUR). H după fill +0,182083 EUR. La 01:01:00 MARK, E=251,0642075133, pierdere suplimentară de E 0,250289 EUR și H=−0,068206 EUR; garda cere închiderea. Fill terminal la 01:01:01.458, durată 45,483 secunde de la intrare (44,025 sec până la cerere), NET −0,556168 EUR. Cu peak doar observat, excesul numeric ar fi −2,935624 EUR; DD maxim eșantionat 22,9309%, nu 30%. Aceasta este o admitere care a trecut testele, nu o tranzacție artificială dovedită sau o încălcare efectivă a DD. Marja și semnalul pozitiv nu sunt suficiente pentru stabilitatea headroom-ului imediat după fill.

**E229 · P0 · Recidiva la următorul ceas: cohortă exhaustivă Calibrated, fără selecție după NET.** 8/8 fragmente management autentificate (SHA256 și număr de rânduri conform index), toate cele 392 cicluri complete și fragmentele terminale E222, 71 cereri directe de închidere globală grupate în exact 55 ceasuri, toate reconciliate ID–motiv. Pentru fiecare ceas reconstruim roster-ul ciclurilor cu OpenedAt<=At<ClosedAt; selectăm ceasurile în care toate pozițiile active au cereri directe globale, iar între ceas și ultimul fill terminal din roster nu există o nouă intrare realizată. Rezultat 52/55 cu book fără poziții realizate după finalizarea cohortelor; celelalte 3 au alte identități active la momentul gărzii, deci nu le tratăm drept cohortă directă completă. Nu pretindem că toate intențiile neexecutate sunt observate prin cicluri. Definim următorul ceas orar disponibil structural HH:00:15 după ceasul gărzii, nu oră de piață eligibilă demonstrată, și grupul primei redeschideri folosind OriginAt al primei intrări ulterioare ultimului close terminal. În 42/52, grupul de intrări realizate are origin exact la următorul ceas; 55 cicluri ulterioare distincte. Dintre aceste 42 grupuri:

| Grupuri cu origin la următorul ceas | Ceasuri | Cicluri distincte | NET realizat EUR | Grupuri NET pozitiv |
|---|---:|---:|---:|---:|
| Cel puțin o poziție reînchisă de garda globală | 10 | 15 | −19,446794 | 0 |
| Nicio poziție reînchisă de garda globală | 32 | 40 | +8,188149 | 18 |
| Total | 42 | 55 | −11,258645 | 18 |
| Subset din primele 10: redeschideri și protecție sub 60s | 3 | 5 | −1,778086 | 0 |

În cele 10 grupuri, 14/15 cicluri au motiv terminal direct global, NET −19,521153 EUR; un alt ciclu compensează parțial. Cele 3 grupuri rapide sunt cele exhaustive din cohorta de 42 (există cel puțin o poziție cu durata fill–fill <=60s și motiv terminal global; în cele 3, toate cinci au acest motiv și durată). Nu sunt 42 oportunități independente, regimurile de piață sunt corelate, iar împărțirea pe motiv terminal este retrospectivă. Suma NET este contabilă, nu efect marginal al unei politici alternative; nu dovedește că orice redeschidere după protecție este greșită. Cele 32 de grupuri fără recidivă au rezultat agregat pozitiv, așadar interdicția universală/cooldown universal nu este justificată. Nu am repetat cohorta completă pentru Donor/Search în această etapă.

**E230 · P0 · Reconstituirea numerică a tuturor celor trei grupuri rapide E229, nu doar un caz selectat.** Două grupuri suplimentare, șase fragmente money complete 00250–00252 și 00286–00288, cu SHA256 și rânduri exact din index; împreună cu 00271, 8 management și 2 admissions = 17 fragmente / 2.128 rânduri (ultimul management fragment parțial; numerele de rânduri verificate în script). Reconciliere la ceas/ID cu feedback complet, toate ciclurile H1 închise înainte de termenul inițial, volum rămas integral, zero finanțare și nicio reducere sau reînnoire. Pentru cele două grupuri cu câte două poziții, la MARK dinaintea cererilor în ambele cazuri Pending=0 și roster complet HELD, R exact=sum(InitialRiskEur); E=C+sum(F) verificat. P underwriting reconstruit prin fill anterior P23930 din 17 oct. (E223/E225, extras conservat cu coordonatele originale), egal P final 325,18360471516481870532582607, zero gap/receipt/refuz interval și autorități orare bracketing cunoscute, ca E228. Nu afirm rezervă exactă la cererea inițială pentru cele două grupuri de câte două; H înainte de cereri este referință retrospectivă folosind R final de la fill, nu autoritate de admitere efectiv observată. După ambele fill-uri și la MARK riscul este exact (nu expirare/renewal). [Money 00251](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-money-00251.json), [00287](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-money-00287.json).

| Grup (UTC) | R exact EUR | H înainte de intrări, referință EUR | H după ultimul fill EUR | H la MARK înaintea cererii globale EUR | NET cicluri EUR |
|---|---:|---:|---:|---:|---:|
| 22 oct 09:01 P32300/P32302 | 25,790229 | +0,499279 | +0,259261 | −0,208140 | −0,750366 |
| 24 oct 01:01 P34990 | 23,503890 | +0,432345 | +0,182083 | −0,068206 | −0,556168 |
| 25 oct 07:01 P36966/P36968 | 19,910420 | +0,427337 | +0,242413 | −0,053460 | −0,471551 |

E după ultimul fill 253,678014 / 251,314496 / 247,781356; E la MARK 253,210613 / 251,064208 / 247,485483. Deteriorare post-ultim-fill 0,467401 / 0,250289 / 0,295873 EUR. Deteriorare dintre referința flat pre-request și ultimul fill 0,240018 / 0,250262 / 0,184924 EUR; pentru perechi include evoluția între fill-uri, nu exclusiv costuri. Durate 40,852/45,428; 45,483; 45,008/45,697 secunde. DD maxim eșantionat 20,9461% / 22,9309% / 22,9309%. Cu P observat 320,8924198084, excesul H inversat ar fi negativ în toate trei (−2,795690 / −2,935624 / −2,950370 EUR), deci P underwriting contează material. Nu recomandăm utilizarea peak observat în locul underwriting; nici substituirea automată a R cu o valoare inferioară. Toate 3 episoade sunt declanșări numerice ale rezervei proiectate, nu efect al indisponibilității temporare monetare și nu DD consumat de 30%, pe baza invarianților documentați. Niciun rezultat nu certifică evitarea pierderilor prin păstrarea pozițiilor, profitul alternativ ori capacitatea Cloud.

**Convergență și test falsificabil propus pentru Grok (numai când OWNER autorizează).** 1) Separare admission la E pre-fill de verificare robustă a equity lichidabile post-fill. Loghează simultan P, E_before, fee, floating lichidabil proiectat la executabil, E_post estimat, R_after pentru toate held/pending, H_before/H_post şi ulterioare, legal volume lattice, cauza exactă; rezervă pentru tranzacții simultane calculată comun, nu capital separat pe simbol. Dacă R existent include costuri și pierderi deja monetizate, nu scădea mecanic aceleași costuri din ambele părți; construiește modelul rezidual advers pe aceeași bază de lichidare (E208/E204), conservator și cu autoritate monetară completă. 2) Control A neschimbat vs observator B al slack-ului post-fill și eventual C sizing/WAIT pe volum legal care păstrează slack robust, cu protecția globală strictă intactă. Matematic: pentru fiecare set de intrări legal fezabil, H_post_lower=E_post_lower−.70P_upper−R_after_upper, unde toate trei sunt monetar/temporal coerente și nu reprezintă un nou DD permis. Verificarea strictă H_post_lower>0 necesară, dar insuficientă pentru supraviețuirea până la următorul clock. Buffer suplimentar numai dacă din distribuția cauzală a variației adverse pe intervalul efectiv de observație/execuție și costuri, fără prag ales după cele trei episoade. Suplimentul nu echivalează cu stop mai larg ori mărirea riscului. 3) Test deterministic exact pe cele trei episoade (nu doar evitarea artificială a fill-ului), toate 55 guard clocks, toate admiterile inclusiv câștigătoare, volume minime și multiple, schimbare peak/funding, mai multe poziții/ordine simultane, netting/fee și gap quote. Infirmare: dacă modelul corect anticipa H_post robust suficient, recidiva persistă din alte mecanisme sau avantajul net se degradează OOS; dacă bufferul elimină și oportunitățile utile, nu promova. Separat, semnal/TP/SL și valoarea incrementală HOLD/REDUCE/CLOSE rămân de cercetat. 4) Evaluare autentică pe un singur book anual cu 300 EUR unic, DD<30%, HARD21 și NET/equity/persistență inclusiv productivitatea monetară pe trade, fără forțare, cu OOS și aceleași costuri/autoritate; fără concluzie de calificare din aceste probe. Nu este necesar un cooldown universal; E229 contrazice justificarea unei blocări universale pe baza acestor date. Compatibilitate conceptuală C# nativ stateless, nu implementare și nu validare paritate.

**Custodie:** [Arhivă imutabilă](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation); cod istoric înghețat Program.cs blob 14ba6771590b4eb8f9561a1bf56ec5e480dd02d3 la 970d6477cee09a6c3076ec4e825cb99e7531f753, plus sursele E227. Probe complete E228–E230 în pachetul Library, cu indexuri și recalcule Decimal; arhiva nu conține backtest nou. Grok poate citi sinteza actualizată din GitHub la reluarea autorizată de OWNER, nu afirm că a citit-o sau că are acces la Library.

## Ediția 49 · E225–E227 · Traseu monetar efectiv, valoarea incrementală a continuării și atribuirea numerică a protecției

23 decembrie 2026. OWNER precizează: continuarea cercetării propuse, fără deviere determinată de observația privind ordinul de mărime al profitului; aceasta rămâne criteriu transversal de productivitate, nu obiectiv exclusiv, prag nou sau schimbare de strategie. Se păstrează investigația simultană semnal/geometrie/dimensionare/management/protecții și interacțiunile lor, fără abandon al responsabilităților anterioare. Capital istoric unic 300 EUR, DD global strict sub 30%, HARD21, minimum 12 luni consecutive, univers dinamic informațional/monetar distinct, paritate Core–Replay–Cloud/stateless. Grok suspendat până la decizie explicită OWNER; auditor extern punctual, fără cod/main, PR, workflow nou, ordine LIVE/DEMO/Cloud. Verdict UNDEMONSTRATED / NO-GO. Checkpoint v48 SHA256 a34ecb9dfe4f8cb20ee357ccd5bffcec9cb99cc6057e5dc258dca14beea23dc3, registru comun 8c7fce341342a5c78698537aa411402594363ad7 blob 7a57c9faa9d5c9e3c0cdc1c7c658f19b0ffbb06c, main 0e85f67dcac2513d96cd452a557066eab8f87c34.

**E225 · P0 · Reconstituirea efectivă a traseului tuturor celor șapte XAUUSD Calibrated E223/E224.** [Arhivă imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Index money blob 10625295ad580ce7bf3e0eb92517fec08774e950; 22 fragmente COMPLETE recuperate (indicii 185–192,195–197,199–202,270–272,282–285), 2816 rânduri cu SHA256 egal cu indexul, blob verificat, ordinea temporală în fiecare interval contiguu și acoperirea dinaintea intrării până după fill terminal. Pentru toate 7, OPEN_FILL, REQUEST_CLOSE și CLOSE_FILL univoce, identitate/volum/ceas conforme feedback blob 12d6725dead5caa9aee1235d9c1afd39e7be5eb3; fiecare are 1 unitate, nicio reducere și zero finanțare. Open CashDelta + fee absolut <1e−23, CashDelta la close minus fee intrare reproduce NET integral la <1e−23. Conform [Program.cs L372–384](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L372-L384) și [NativeFundedLedger.Valuation.cs L188–210](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeFundedLedger.Valuation.cs#L188-L210), valoarea individuală condițională F este incrementală față de cash deja postat; N_at=FloatingLiquidationEur−entryFee (finanțare zero). Nu deducem costul de ieșire din nou. 660 apariții de poziție–eveniment cu marcaj cunoscut și 2 necunoscute în intervalul inclusiv OPEN_FILL până strict înainte de timpul CLOSE_FILL (exclude toate rândurile cu At=ClosedAt, inclusiv MARK anterior fill-ului la același clock; cazul P25253 verificat separat E227). Pot exista mai multe înregistrări la același ceas în funcție de evenimente; nu sunt 662 observații independente/cotații/tick-uri. Maximul/minimul de mai jos sunt strict înainte de REQUEST_CLOSE; valoarea la cerere și fill distincte. Fără interpolare sau contrafactual.

| ID (ANNUAL_PATH_CALIBRATED-) | T modelat inițial EUR | Max NET observat înainte de cerere | Min observat | NET la termen inițial dacă held | NET la cerere | NET la fill terminal |
|---|---:|---:|---:|---:|---:|---:|
| P23930 | 7,076323 | 5,605303 | −3,455741 | 3,875576 | 2,432559 | 2,386488 |
| P24342 | 3,275658 | 1,630956 | −4,331081 | 0,635683 | 0,027597 | 0,036805 |
| P25185 | 1,700603 | 1,597955 | −0,332579 | închis înainte | 1,708748 | 1,717984 |
| P25253 | 1,608948 | 0,055405 | −0,341705 | închis înainte | necunoscut | 0,184685 |
| P25823 | 4,496899 | 1,521994 | −1,236165 | 0,267500 | 1,835584 | 1,844808 |
| P34923 | 4,862610 | −0,241185 | −1,817966 | închis înainte | −2,504225 | −2,522775 |
| P36505 | 1,844205 | 1,404553 | −0,960810 | închis înainte | 1,894403 | 1,959108 |

Niciun maxim strict anterior cererii nu atinge T modelat la fill; două cazuri cu țintă inițială și fără reînnoire (P25185 și P36505) depășesc T în marca cererii, iar apoi în rezultatul fill. Pentru P23930/P24342/P25823 rămase până la termen (și reînnoite), maxim anterior/inclusiv AuthorityEnd 4,096625 / 1,511182 / 1,014854 EUR; toate sub T inițial. După primul termen, maximele înainte de cerere 5,605303 / 1,630956 / 1,521994. Niciuna nu arată atingerea T inițial nici în marca cererii. P24342: maxim 1,630956 la 08:35 UTC (17 octombrie 2024), minim −4,331081; închiderea la țintă după circa 188,68 minute nu dovedește câștig sacrificat de 3,238853 EUR. P23930: maxim 5,605303 la 02:05 UTC, net terminal micșorat față de acest marcaj cu 3,218815 EUR; nu dovedește că max era identificabil în avans sau lichidabil la acel preț. Pentru P24342 diferența de fill față de marcajul cererii e +0,009208 EUR, deci profitul redus exista deja la decizie. Cele 6 diferențe de monetizare cu cerere cunoscută: −0,046071 / +0,009208 / +0,009237 / +0,009224 / −0,018550 / +0,064705 EUR, nu slippage pură. Cazul sursei necunoscute nu imputat. Observații cu rezoluție minut + evenimente; lipsa atingerii T în acestea nu înseamnă că nu a existat la un tick nesalvat; T inițial este payoff modelat în termeni/cotație/FX la fill, nu aceeași barieră monetară garantată în viitor și nu ordin broker. Nu am recuperat direct prețurile exacte ale țintelor succesoare sau tick-urile continue; nu afirm un câștig contrafactual. E225 restrânge diagnosticul: nu există dovada de recuperare a TP inițial pe aceste trei trasee observate; prognoza amplitudinii, target renewal și deciziile HOLD sunt probleme distincte.

**E226 · P0 · Testul economic al continuării după primul orizont (valorificarea incrementală, nu doar NET final).** Din toate 3 cazuri reînnoite, 8 ceasuri unice (4/3/1) comparate pe ID cu management E224 și MARK exact la At, înainte de close. HoldLowerEur estimat este incrementul continuării față de lichidarea actuală, nu profitul integral al poziției. [JointCycleCapital.cs L457–475](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L457-L475) și [JointPathOpportunity.cs L97–105](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L97-L105) evaluează payoff incremental față de current. La următorul ceas exact dacă poziția încă deschisă, folosim N_{t+H}−N_t; dacă închide înainte, NET terminal−N_t (3 cazuri). Politica poate închide la tick înainte de termen; nu confundăm această etichetă cu o observație uniformă la H sau cu certitudinea de execuție a unei alternative. Fee de intrare și finanțare comune, fără dublare. Tabel UTC (17–18 octombrie 2024):

| ID / ceas | NET lichidabil la ceas | HoldLowerEur | Increment până la ceasul următor sau terminal mai devreme | Increment până la terminal |
|---|---:|---:|---:|---:|
| P23930 02:00:15 | +3,875576 | +7,316251 | −0,662418 | −1,489088 |
| P23930 03:00:15 | +3,213158 | +3,312764 | −4,788673 | −0,826670 |
| P23930 04:00:15 | −1,575515 | +1,897894 | +2,054675 | +3,962004 |
| P23930 05:00:15 | +0,479159 | +1,307400 | +1,907329 (terminal) | +1,907329 |
| P24342 08:00:15 | +0,635683 | +1,068684 | −0,727838 | −0,598877 |
| P24342 09:00:15 | −0,092155 | +1,098464 | −2,191523 | +0,128960 |
| P24342 10:00:15 | −2,283678 | +1,346427 | +2,320483 (terminal) | +2,320483 |
| P25823 05:00:15 | +0,267500 | +0,870622 | +1,577308 (terminal) | +1,577308 |

Toate scorurile pozitive, 4/8 incrementuri negative, 4/8 ating sau depășesc HoldLower; cele patru deteriorări includ ambele poziții cu surplus inițial P23930/P24342. Suma scorurilor consecutive +18,218506 EUR este numai sumă condițională a predicțiilor la ceasuri corelate, NU profit anticipat necondiționat și NU PnL promis; suma incrementurilor pe intervale disjuncte în interiorul fiecărui ciclu = −0,510657 EUR (telescopare); echivalent NET lichidabil total la primul termen +4,778759 → rezultat terminal total +4,268102. Două continuări după primul termen pierd −1,489088 și −0,598877 față de mark de atunci, una îmbunătățește +1,577308. Eșantionul condiționat de supraviețuirea până la H, aceeași alternativă istorică și numai 3 poziții; nu se deduce că time-exit universal produce +0,510657 EUR la portofoliu, că stopul sau ținta trebuie mereu înghețate ori că scorul este un interval de încredere certificat. Comparație de management ex post, fără realocare capital/marjei/experienței, fără noi fill-uri. Falsificare a ipotezei "continuarea e întotdeauna defectuoasă" prin recuperările pozitive, și a presupunerii "scor pozitiv asigură continuare profitabilă" prin cele 4 deteriorări. Deficitul de predicție la H și de monetizare a continuării sunt separate. Prioritate instrumentare identitate (forecast origin, H, TargetPrice/NET payoff, costuri, mark, stop executabil/rezervat, argumentele HOLD), comparații cauzale pereche și observator independent după închidere, nu reguli universale de timp. Calitate/risc/sizing/economie continuă să fie evaluate împreună.

**E227 · P0 · Interacțiunea numerică underwriting–rezervă–pierdere curentă și o probă distinctă de indisponibilitate.** P34923 este una dintre cele 68 declanșări cu exces inferior negativ din E208 (nu reface acel recensământ). La fill E223: P underwriting=325,18360471516481870532582607, ObservedPeak=320,89241980837658915713979435, R inițial=24,138047502672604796933891894. Toate 14 rânduri cu poziția deschisă înainte de b includ OPEN_FILL, 12 MARK, REQUEST_CLOSE; o singură poziție, nicio deschidere pending înainte de cererea de lichidare, fără reînnoire H1 (închidere la 11,75 minute înainte de AuthorityEnd), finanțare zero, nicio reducere. R=NewRiskEur exact prin [Program.cs L389–392, L699–714](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L389-L392): rezervă memorată constantă până la prima reînnoire sau fill de reducere; nu echivalez R cu pierderea la stop. P la fill este strict peste E/observed peak, deci provine din limita superioară cumulativă sau underwriting floor, nu equity instantanee. [NativeFundedLedger.cs L583–589, L627–668, L706–710](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeFundedLedger.cs#L583-L589) și [NativeModelPeakRecovery.cs L109–157](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeModelPeakRecovery.cs#L109-L157) confirmă retenția monotonă a limitei când TrackPeakRecovery este activ; recover nu scade limita. [Program.cs L273–275](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L273-L275), [CoherentSuccessor.cs L114–118](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/CoherentSuccessor.cs#L114-L118) folosesc această politică anuală. Rezumatul anual [blob 5977a01e8f4496707fb96e78782eec0a6834a250](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_PATH_CALIBRATED-annual-authority-summary.json) confirmă FundingReconciliationEnabled=true, MaximumConditionalObservedUpperEur=PeakAuthorityAtEnd=exact P fill, PeakIntervalRefusals={}, UnresolvedPeakRecoveryGaps=ReconstructedPeakReceipts=0. Authority rows blob e83a32ef048f46ea89c50253464207b843c996a0: ceasurile 00:00:15 și 01:00:15 UTC (24 octombrie) ContinuousRiskUpperKnown/FundingKnown/EquityKnown/AdmissionAuthority=true, flat. La declanșare E și FundingAuthorityKnown=true. Conform NativeModelPeakRecovery L36–40,L155–157,L172, pierderea continuous bound cu tracking adaugă gap, restabilirea produce receipt și nu micșorează P; zero gap-uri finale și zero receipt-uri, bracket și cash cunoscut susțin reconstrucția P=valoarea de la fill la ceasul gărzii, cu condiția fidelității sursei și raportării native. P la ceasul gărzii NU este câmp telemetric explicit; concluzia este inferență pe baza invarianților codului și evidenței de custodie, nu citire directă. Chiar fără inferența de disponibilitate, dacă P este cunoscut, limita sa minimă este P fill și numeric garda trebuie declanșată.

| Operand / condiție la 00:12:00 UTC | EUR |
|---|---:|
| Equity lichidabilă înainte de cerere | 251,583308 |
| Vârf observat | 320,892420 |
| P underwriting reconstruit | 325,183605 |
| Rezervă R (o poziție, zero pending opening) | 24,138048 |
| Limita echivalentă E_min pentru strict DD proiectat | 251,766571 |
| Exces .70P−E+R | +0,183263 |
| Exces folosind DOAR vârful observat (reper diagnostic neautorizat) | −2,820567 |
| P critic = (E−R)/.70 | 324,921801 |
| E−.70P, spațiu fără rezerva poziției | 23,954785 |

La precedentele 11 MARK minutare, excesul folosind P fill este negativ, inclusiv −0,502996 EUR la 00:11:00; după scăderea equity cu 0,686259 EUR, devine +0,183263 la 00:12:00. DD eșantionat maxim în money 22,930934% aproximativ, deficit curent relativ la vârf observat 21,598862%, deficit curent relativ la P underwriting 22,633459%; nu depășire deja consumată a limitei de 30%, ci protecție pentru risc proiectat. La cerere NET echivalent −2,504225, la fill după 41 ms −2,522775; pierderea era deja prezentă. Atribuire E208 rafinată pentru acest martor: deși observarea vârfului singură nu explica declanșarea, P underwriting reconstituit + rezervă + scăderea equity explică numeric garda atunci când P disponibil, susținut de invariantul gap/receipt. Nu rezultă că P este exagerat, că R este prea mare, că menținerea ar fi câștigat, nici permisiunea să înlocuim limita superioară cu peak sampled. Marja relativ mare și pierderea curentă au importanță dar nu sunt motive terminale independente. Verificarea cuantifică efectul interacțiunii, nu soluția. Cerem logarea P/R/operand/cauza exactă la fiecare gardă și testarea riscului incremental certificat (nu scăderea mecanică a floating din R), continuând E204/E208.

Control distinct P25253: la 20:07:57.050 UTC (17 octombrie 2024) MARK și REQUEST_CLOSE equity necunoscută (fișier money-00196, ordinal 86/87); BID XAUUSD necunoscut conform management E224, GBPUSD P25255 rămâne cu marcaj cunoscut −0,175456. La 20:07:57.817, 767 ms mai târziu, MARK înainte de fill XAUUSD cu equity 288,838314, NET lichidabil XAUUSD 0,184685, apoi CLOSE_FILL aur; GBPUSD rămâne HELD și equity identică la fill; nu a existat lichidare colaterală la acel eveniment. Funding cunoscut. Durata de la primul martor necunoscut la martor valid, nu durata reală a discontinuității feed-ului. Nu dovedește că sursa indisponibilă inițial era falsă și nu autorizează delay al protecției sau anulare reală. Completează E207: propagarea la portofoliu depinde și de cronologia sursei necunoscute/fill/ceas de gardă; această situație diferă de cazurile în care indisponibilitatea traversează ceasul gărzii.

**Convergență și ordine de cercetare:** 1) E225–226: separă eroarea inițială de amplitudine, valoarea managementului și diferența de execuție; recuperează țintele/stopurile reale la reînnoire când patrimoniul le permite, nu inventa TP-uri; test nativ pereche cu same-entry/same-volume și observator de traseu ulterior, instrumentare pasivă identitate și evaluare capital comun. 2) E227: extinde reconstrucția P/R folosind bound cunoscut la fill și la sfârșit, intervale fără reînnoire, volume și pending la cererea de protecție, fără atribuiri inventate în celelalte cazuri E208. 3) Corelează cu E216–221 pentru granularitate, termenii de risc/marjă, eligibilitatea simbolului dinamic și semnalul la volum legal; investighează mecanismele de prefiltrare nativă și compatibilitatea managementului cu simboluri devenite neeligibile, fără a limita cercetarea la XAUUSD. 4) Falsificare: dacă predictorul nu are amplitudine realizabilă, remedierea trebuie la semnal/orizont; dacă forecast bun dar target renewal/management pierde avantaj, compară aceleași intrări fără schimbare de risc; dacă gardurile sunt necesare pe anvelopă certificat, nu relaxa; dacă suprapunerea conservatoare se demonstrează cu aceleași operandoare complete și limite, remediere de formulă nu micșorare arbitrară. Toate ablațiile și efectele indirecte pe portofoliu unic/300 EUR, DD<30%, HARD21, ≥12 luni și holdout neexpus, costuri autentice, regimuri, continuitate fără reset, paritate Core–Replay–Cloud, fără rule-out retrospectiv. Numai cercetare offline în această ediție. Dovezile din E225/study225.py, risk227.py, trajectory.json, rezultate exacte, 22 fragmente money, index și sursele C# exacte sunt conservate. Următoarea E228: extinderea atribuirii gărzii globale cu dovezi despre underwriting la fill, poziții și rezervă nereînnoită, plus identificarea neconcordanțelor în gate-urile de eligibilitate per candidat în direcția E221. Nicio nouă rulare nativă.

## Ediția 48 · E222–E224 · Productivitate monetară reală, dimensionare fezabilă și conservarea avantajului pe durata ciclului

23 decembrie 2026. OWNER subliniază explicit: rezultatul NET al unui bot autonom trebuie să tindă spre ordinul unităților monetare, nu spre acumularea mecanică de cenți; profitabilitatea marginală insuficientă nu este performanță. Contabilitatea MXM rămâne EUR; „dolari” este ordin de mărime, nu modificare valutară. Interpretez aceasta drept obiectiv economic al distribuției și portofoliului, NU profit obligatoriu pe fiecare ciclu, TP fix 1/2 EUR, prag universal 0,10R, creștere autorizată a volumului/riscului/depunerilor sau un nou criteriu HARD21. Pierderi acceptabile, fără forțare; DD global strict <30%, capital istoric unic 300 EUR, minimum 12 luni consecutive, univers condiționat dinamic, paritate Core–Replay–Cloud, stateless și restul responsabilităților rămân. Grok suspendat până la decizia explicită OWNER; cercetare externă offline, fără cod/main, PR, workflow nou sau ordine LIVE/DEMO/Cloud. Verdict UNDEMONSTRATED / NO-GO. Recuperat V47 SHA256 2740790c45ee762580e84d7c7bd8c6ed0fac2f46090751ee190a9bd388351820; registru comun commit 167eb4b89ee2e8156a055d1ed10da5a4f97b57d9 blob 959df53e03d637f8cdbca6a0c2b12358d6749bbf, referință main 0e85f67dcac2513d96cd452a557066eab8f87c34.

**E222 · P0 · Reper monetar absolut, separat de R, și contribuția asimetrică a câștigurilor/pierderilor.** Recalculat exact cu Decimal toate cele 978 cicluri complete din [evidence/annual-donor-consolidation la 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation), bloburi verificate ef74acd73165914d2d7f0e753d14c434a7a23940 / b147ea7144a05ef8fd5fa791ed4dd6ffa3fe5ecd / 12d6725dead5caa9aee1235d9c1afd39e7be5eb3. Toate identitățile NET la toleranță 1e-18 EUR. E97/E98 au cuantificat asimetria relativă R și E25/E103 necesarul aritmetic; aici separăm explicit clasele absolute în EUR, pe aceleași portofolii alternative. Nu sunt 978 tranzacții dintr-un portofoliu, observații independente, calificare nouă sau date live.

| Rezultat NET individual | Donor n / EUR | Search n / EUR | Calibrated n / EUR |
|---|---:|---:|---:|
| Pierdere ≥2 EUR | 18 / −93,054164 | 48 / −201,974929 | 32 / −144,057188 |
| Pierdere 1–sub 2 EUR | 15 / −19,344890 | 26 / −35,822453 | 33 / −46,153079 |
| Pierdere sub 1 EUR | 44 / −16,926942 | 126 / −47,716834 | 146 / −50,898677 |
| Câștig sub 1 EUR | 94 / +31,928930 | 105 / +34,033474 | 122 / +44,256385 |
| Câștig 1–sub 2 EUR | 32 / +48,515020 | 37 / +57,578128 | 37 / +52,865554 |
| Câștig ≥2 EUR | 9 / +27,688740 | 32 / +129,499878 | 22 / +79,087211 |
| Cicluri complete | 212 | 374 | 392 |
| NET mediu/ciclu EUR | −0,099968 | −0,172200 | −0,165561 |

Zero rezultate la 0, toate clasele disjuncte. În Calibrated, 122/181 câștigători (67,40%) sunt sub 1 EUR, iar numai 32 pierderi de ≥2 EUR însumează −144,057188 EUR, față de +176,209150 EUR TOTAL câștigători, adică 81,75% din acea sumă. Nu rezultă că acele pierderi pot fi eliminate ex ante. R mediu intrare 19,330458 / 16,398305 / 14,065500 EUR; NET/R mediu −0,009104 / −0,014861 / −0,006109. Sum(Net)/Sum(R) −0,005172 / −0,010501 / −0,011771 (nu randament pe capital, nu risc simultan). Distincție necesară: câștigul mediu condiționat nu este speranța NET/ciclu. La aceleași n, câștigători k și sumă absolută a pierderilor L, pentru reperul diagnostic A EUR NET în medie pe TOATE ciclurile, câștigul mediu pe câștigători ar trebui să fie (n·A+L)/k. Pentru A=1 EUR, rezultă 2,528341 / 3,790312 / 3,497839 EUR; pentru A=2 EUR, 4,098711 / 5,939737 / 5,663585. Magnitudinile actuale ale câștigătorilor 0,800983 / 1,270756 / 0,973531. Reper matematic condițional, fără estimare a probabilității de realizare, nu plan de multiplicare a riscului. Politica schimbată modifică și frecvențele, pierderile și concurența pentru capital. Pentru XAUUSD Calibrated: 7 cicluri, 6 pozitive, 4 câștiguri ≥1 EUR (1 ≥2 EUR), 2 sub 1 EUR total +0,221490, 1 pierdere −2,522775, NET +5,607104, NET mediu +0,801015, câștig mediu +1,354980, R mediu 23,739543. Rezultat modest relativ la riscul rezervat, nu toate tranzacțiile de ordinul cenților.

**E223 · P0 · Citirea reală la intrare a tuturor celor șapte XAUUSD Calibrated (nu numai exemple convenabile) și falsificarea dimensionării prin dublare.** Recuperare 19 fragmente admissions (95–97,105–107,123–126,134–136,232–234,252–254) din aceeași referință istorică, SHA256 al fiecărui text original complet verificat cu indexul, cardinalitate 128 fiecare; 147 rânduri originale exacte din 13 fragmente cu date relevante conservate cu pozițiile 0-based și indexul de bloburi/digesturi. Legarea tuturor cererilor și fill-urilor pe ID/side/symbol/units/clock, NewRiskEur=InitialRiskEur la 1e-18, admise, suport matur anterior, ponderi pozitive, MeanEur reprodus la 1e-22 EUR. Toate fără corecție de calibrare la fill, deci deficitul de aici nu este cauzat de corecția calibratorului (nu generaliza la alte cicluri E196). Rămâne model declarat current terms, fără certificare de distribuție executabilă istorică sau încredere statistică formală.

| ID (ANNUAL_PATH_CALIBRATED-) | E la fill EUR | R EUR | LowerMean cerere EUR | Mean fill EUR | LowerMean fill EUR | NET final EUR |
|---|---:|---:|---:|---:|---:|---:|
| P23930 | 278,136190 | 24,239274 | 4,746261 | 4,862423 | 4,663409 | +2,386488 |
| P24342 | 280,561265 | 27,575762 | 1,428479 | 1,606278 | 1,423180 | +0,036805 |
| P25185 | 287,148043 | 22,334237 | 0,679522 | 0,800914 | 0,709639 | +1,717984 |
| P25253 | 288,792142 | 23,828222 | 0,259128 | 0,417627 | 0,287494 | +0,184685 |
| P25823 | 294,655368 | 23,996984 | 1,990829 | 2,149654 | 1,917026 | +1,844808 |
| P34923 | 254,087533 | 24,138048 | 2,199719 | 2,562966 | 2,227548 | −2,522775 |
| P36505 | 252,335561 | 20,064275 | 0,213856 | 0,403160 | 0,220113 | +1,959108 |
| Total (scoruri condiționate, NU PnL promis) | — | — | — | 12,803022 | 11,448408 | 5,607104 |

Toate cererile/volumele XAUUSD actual legale evaluate la aceste ceasuri și sensuri au avut 1 unitate; la fiecare, scorul LowerMean de cerere coincide cu maximul candidatului fezabil în geometria observată, nu garanție de optim global (criteriul log și toate celelalte simboluri contează). Marja 161,34 EUR la 1 unitate în toate fill-urile; marja liberă se folosește exact din gate.FreeMarginEur; marja altor pending 33,335 / 33,335 / 0 / 0 / 39,855 / 0 / 0. La același contract, 2 unități necesită 322,68 EUR, peste free chiar fără pending în toate șapte; depășirea strictului 0,70×free este 116,421242–148,424000 EUR fără alte pending. Nu depinde de ipoteza liniarității comisionului sau a stopului. Nu am recuperat direct pasul contractual XAUUSD din terms.json pentru această rulare, deci nu declarăm 1 unitate drept unicul volum matematic legal dacă ar exista fracțiuni între 1 și 2; 1 este singurul volum actual evaluat în rândurile respective, 2 imposibil în aceeași stare. Nu este justificată majorarea riscului pentru a atinge țintă monetară. [JointCycleCapital.cs 139–202](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L139-L202) și [Program.cs 673–689,803–804](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L673-L689) aplică grila de volum cu risc complet și marjă strictă. Nu confundăm termenii anuali cu CleanSlate sau portofoliul curent.

Falsificare a soluției simpliste prin filtru absolut: selecționând DESCRIPTIV cele patru cu LowerMean la cerere ≥1 EUR, NET final însumat +1,745327; cele trei sub 1 EUR +3,861777 (aceeași partiție după Mean sau LowerMean la fill). ≥2 EUR la cerere: două, NET −0,136287; cele cinci sub 2 +5,743391. La Mean fill ≥2: trei, +1,708521. Fiind subseturi de fill-uri istorice cunoscute ulterior, NU simulări de ocolire, fără realocare capital. Nu demonstrează că semnalele mici sunt bune în general; demonstrează că pragul monetar singur nu ordonează corect aceste realizări. Masa ponderată a scenariilor la fill ≥1 EUR variază 31,4087–91,9048%; ≥2 EUR 0–90,2778%, inclusiv trei cazuri cu masă 0 la ≥2. Aceasta este distribuția modelată, nu probabilitate validată OOS. Necesită prognoza comună a volumului legal, amplitudinii NET, pierderii, timpului și execuției, nu doar semnul scorului.

**E224 · P0 · Ținta modelată în unități monetare vs ținta reînnoită și rezultat.** Pentru cele șapte fill-uri E223, fiecare are TargetScenarios>0, StopScenarios=AmbiguousScenarios=0, finanțare estimată zero, corecție zero; cardinalitatea exactă a payoff-urilor maxime coincide cu numărul scenariilor TARGET. Conform [JointPathOpportunity.cs L66–86,99–118,149–180](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L99-L118), maxima este martorul payoff-ului NET la ținta inițială modelată, nu un ordin TP în broker, nu promisiune, nu extremă observată după fill. Recuperate exact management-index blob eacb28c607b08d45fa681d443a9a6de154f573d4 și fragmentele 00001,00002,00004 (digesturi index verificate; bloburi d8aea3fc34d72d53e15f9e9d473e88e618d8cb0e / ee938cbb30db10980ef3b3b1342def49a204437d / e5c76da24170d278250b4a80161e50c8d9d6444c). Cererile terminale și motivele legate de toate cele șapte cicluri; closed blob ac4479dc20cbe76891afcdf9b7863d3f9555863a. Nicio reducere parțială.

| ID | Max target model EUR | T/R | Masă țintă | Continuări orare observate | Durată min | NET EUR | Motiv terminal |
|---|---:|---:|---:|---:|---:|---:|---|
| P23930 | 7,076323 | 0,291936 | 25,44% | 4 | 252,62 | +2,386488 | țintă |
| P24342 | 3,275658 | 0,118788 | 49,52% | 3 | 188,68 | +0,036805 | țintă |
| P25185 | 1,700603 | 0,076143 | 49,52% | 0 | 15,15 | +1,717984 | țintă |
| P25253 | 1,608948 | 0,067523 | 48,73% | 0 | 7,70 | +0,184685 | sursă monetară necunoscută |
| P25823 | 4,496899 | 0,187394 | 25,20% | 1 | 69,14 | +1,844808 | țintă |
| P34923 | 4,862610 | 0,201450 | 33,87% | 0 | 11,75 | −2,522775 | protecție globală proiectată |
| P36505 | 1,844205 | 0,091915 | 23,81% | 0 | 48,62 | +1,959108 | țintă |

Suma target inițial modelat 24,865247 EUR nu este sumă de profit realizabil: țintele sunt condiționate de traseu, posibil neatinse, management ulterior și competiție. Caz prioritar P24342: inițial target model 3,275658 EUR, Mean 1,606278, LowerMean 1,423180, R 27,575762 și marjă 161,34; trei ceasuri după intrare (08,09,10 UTC), comparații JOINT_HOLD_REDUCE_CLOSE, HoldLower 1,068684 / 1,098464 / 1,346427 EUR, toate alternativele evaluate sub HoldWithAvailableCapitalLower; cerere închidere la ~188,67 min cu motiv țintă, NET final 0,036805 EUR. BRUT 0,220994, spread 0,119705, comisioane 0,064484 (cost însumat 0,184189). [Program.cs L486–532](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L486-L532): la fiecare ceas orar, dacă next valid și nicio cerere în așteptare, h.Source=next, păstrând numai monotonicitatea stopului și max riscul per unitate; Target poate fi înlocuit. [L709–714](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L709-L714) declanșează ținta curentă și cere profit lichidabil total >0, nu minimul țintei monetare inițiale. Cazul demonstrează diferența între ținta modelată inițial, deciziile succesive și rezultatul înscris la motivul țintă. Nu avem aici prețurile exacte ale tuturor țintelor reînnoite, marcajul la ceasurile de reînnoire, toate cotațiile tick sau alternativa înghețată; deci NU atribuim causal 3,238853 EUR drept profit sacrificat prin management și NU putem spune că TP inițial ar fi fost atins. Nicio recomandare fixare universală TP. P23930 are 4 ceasuri, scoruri HOLD 7,316251→3,312764→1,897894→1,307400, terminal +2,386488. P25253 a documentat BID necesar necunoscut și P34923 închidere pe protecție globală; a doua nu dovedește protecție excesivă. Trei mecanisme coexistă.

**Direcție strategică și falsificare pentru Grok (fără execuție până la OWNER):** Nu accepta criteriul „are edge pozitiv” drept suficient pentru bot. Raportează distribuția NET în EUR per ciclu integral (incl. pierderi), per R rezervat (nu R fals mic), cost, frecvență legal finanțabilă, timp/marjă ocupată, distribuția săptămânală, DD continuu, contribuție marginală la portofoliu și incertitudine. Separă CANDIDAT FINANȚABIL / SCOR ECONOMIC / PRODUCTIVITATE DEMONSTRATĂ. Nu bloca mecanic operațiunile de management protectiv sub un prag de profit. Înregistrează inițial și la fiecare reînnoire TargetPrice, payoff NET condițional (la cotație executabilă), stop executabil vs stop rezervă, costurile deja plătite și viitoare, R, volum/step legal, equity, peak, free margin, concurență și alternativa de lichidare. Reproduce automat P24342 și P23930 cu aceleași intrări, apoi comparații pereche: target inițial păstrat ca reper (nu regulă universală), reînnoire curentă vs reînnoire cu avantaj incremental NET și oportunitate de păstrare a câștigului, menținând sursele necunoscute și gardurile obligatorii. Falsifică explicația managementului dacă ținta inițială nu era executabilă, dacă alternativa scade NET după costuri, închide prematur câștigători sau degradează DD/HARD21. Falsifică explicația exclusiv sizing dacă la volume legale mai mari nu există valoare incrementală ori acestea sunt imposibile; nu reduce R sau capitalul necesar fictiv. Dacă predicția nu anticipează ordine de mărime adecvate la un volum finanțabil, îmbunătățește sursa/semnalul/familia/orizontul și geometria SL/TP pe date maturizate; evaluează probabilitățile, coada adversă și costurile împreună. Test întâi pe replay pereche fără schimbarea politicii, apoi ablații semnal/geometrie/sizing/management cu stare comună și test holdout neexpus. Nu optimizează retrospectiv 1–2 EUR pe aceste 7 exemple. Instrumentare posibilă C# stateless (date disponibile la ceas, fără storage local), teste Core–Replay–Cloud de paritate și contabilitate; efectul anual de demonstrat cu portofoliu unic/300 EUR, fără relaxări, minimum 12 luni, HARD21, DD<30%. Cost redus pentru instrumentare/probe offline, mediu pentru perechi, ridicat pentru replay anual; prioritate martor P24342 și confruntarea target/rezultat. Dovezi: E222/study222.py, management222.py, results.json/txt, management-results.txt, gold-extract.jsonl și gold-fragments.json cu extrase exacte/hash-uri, fragmente management + index, referințele surselor imuabile. Nicio rulare nativă nouă. Cercetare următoare E225: traseu monetar P24342 la AuthorityEnd și cereri succesive; recuperare preț țintă/stop, excursii și proba alternativelor pereche, inclusiv rolul surselor necunoscute și al reînnoirii țintei.

## Ediția 47 · E219–E221 · Universul monetar dinamic, reeligibilizarea și diferența dintre capacitate și avantaj NET

23 decembrie 2026. Continuare E218, clarificare OWNER: instrumentele incompatibile cu capitalul disponibil nu trebuie tranzacționate, iar posibilitatea monetară trebuie reevaluată când capitalul evoluează. Nu se transformă în blacklist permanent, recomandare de depunere, relaxare a gardurilor ori abandon al sursei informaționale. Grok rămâne suspendat, audit extern punctual. Zero cod/main, execuții native noi, LIVE/DEMO/Cloud/ordine. Capital unic 300 EUR în calificare istorică, fluxuri externe numai în regimul operațional declarat, NAV/peak ajustat fără ștergerea DD anterior; HARD21, DD global strict sub 30%, celelalte responsabilități neschimbate. Verdict UNDEMONSTRATED / NO-GO. Checkpoint recuperat: v46 sha256 7dc0aa90dd9575cbe54eec608ccf4002869a43cd067d88174967bf139aa4a38d; main 0e85f67dcac2513d96cd452a557066eab8f87c34; registru comun HEAD eb10bdcbebe35c0d40539b14ca042aafa7a64b8a, blob b1f62c30e14938a67bb2f573fc0e0fe8e11bef10; OWNER_SPEC blob 2306b83383c559279b079d126e54dcf8478a2020.

**E219 · P0 · Frontiera dinamică la capacități de referință — probă extinsă.** Reutilizarea integrală a celor 29 fragmente autentificate ale E214, nu reluarea celor 9 ceasuri selectate. Am parcurs toate rândurile celor 29 fișiere la [030ae7d / annual-donor-consolidation](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation), cu SHA256 și cardinalitate confirmate în indexuri, împărțit fișierele în blocuri cu indecși consecutivi, exclus primul și ultimul timestamp din fiecare bloc pentru a evita ceasuri trunchiate. Pentru fiecare ceas interior am cerut: ceas orar din seria de autoritate, Offers>0, equity/continuous risk upper/funding cunoscute, AdmissionAuthority=true, Held=Pending=0; exact aceeași cardinalitate a cheilor distincte (Symbol,H,Side) din JOINT_WAIT_NO_LEGAL_VOLUME / JOINT_ACTUAL_LEGAL_VOLUME cu Offers; exact un rând actual per cheie (exclud ceasurile cu evaluări multivolum pentru a nu amesteca oferte și probe de volum); refuzurile să nu fie ipotetice și riscul să nu fie necunoscut. 268/91/103 ceasuri pe variantă, 1083/841/889 apariții de oferte. În Donor 3 ceasuri multivolum eliminate; în Search/Calibrated 247/193 ceasuri nu îndeplinesc setul complet de condiții (inclusiv Offers=0 etc.; nu toate sunt cu poziții). 18 timestampuri marginale excluse în fiecare.

Intersecția Path la ceasuri complete = 46 ceasuri, 403 chei oferte pereche. Toate cheile se potrivesc, toate sunt refuzate de volum în ambele variante, cu EXACT aceleași MinimumUnits, MinimumRiskEur și MinimumMarginEur. Toate 403 din fiecare Path depășesc riscul disponibil global, 265/261 și riscul individual, 61 și marja; capacitatea disponibilă constantă 9,104692/9,140216 EUR. Aceasta extinde E214 de la 74 la 403 oferte pereche, nu 806 independente. Ceasurile provin din fragmente în vecinătatea eșantionului determinist lunar, NU un recensământ anual al tuturor ofertelor și NU eșantion statistic reprezentativ. Rezultatele sunt strict descriptive.

Reper matematic: aceleași oferte, același contract, același risc/minim/marjă, carte goală, E=P=C, fără pierderi sau rezervări în starea ipotetică. În contractul anual înghețat, r=min-lot trebuie să satisfacă 0<r≤0,10C (mai strict decât 0,299C) și m<0,70C. Pragul este C≥10r, simultan C>m/0,70; se păstrează strict inegalitatea marjei. Aceste calcule NU descriu un replay cu capital diferit, nu schimbă nominalul istoric 300, nu autorizează depuneri sau reset de peak și nu reevaluează avantajul NET. C=P este reper fără DD, niciun ordin. În operațional, eligibilitatea folosește peak ajustat la fluxuri, stare Held/Pending și termeni curenți; un cont cu E mai mare poate avea alt P, risc pe lot sau marjă disponibilă.

| Instrument Path | Apariții | Risc la minim EUR | Marjă la minim EUR | Prag algebric C, min–max EUR* | C=150 | C=200 | C=300 | C=400 | C=500 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| EURJPY | 92 | 15,956721–37,615355 | 33,335 | 159,567207–376,153553 | 0 | 20 | 20 | 92 | 92 |
| EURUSD | 92 | 13,574407–28,891192 | 33,335 | 135,744073–288,911924 | 10 | 20 | 92 | 92 | 92 |
| GBPUSD | 92 | 13,373015–26,155181 | 39,855 | 133,730150–261,551807 | 14 | 36 | 92 | 92 | 92 |
| GER40-F | 61 | 197,626060–2070,995650 | 1256,13 | 1976,260603–20709,956499 | 0 | 0 | 0 | 0 | 0 |
| XAUUSD | 66 | 36,540125–136,189444 | 161,34 | 365,401253–1361,894442 | 0 | 0 | 0 | 12 | 30 |
| Total | 403 | — | — | — | 24 | 76 | 204 | 288 | 306 |

*Max(10r,m/0,70) este limita inferioară, nu fonduri recomandate; dacă marja determină pragul, egalitatea nu trece. Menținem aceiași operanzi pentru a diagnostica capacitatea, nu pentru a prezice randament. Niciuna dintre 61 oferte GER40-F nu este finanțabilă nici la reperul 500. La 300 ar trece 204/403 (50,62%), dar 199 nu; la 500 doar 306/403 (75,93%). La 400 (500) 12/66 (30/66) XAUUSD ar trece. Niciuna dintre ele nu are un avantaj NET demonstrat la noile repere. Volumul minim este 1000 pentru FX, 1 pentru XAUUSD/GER40-F. La același C, eligibilitatea se schimbă în timp: la 300 ambele chei EURJPY H1 LONG/SHORT schimbă statutul între ceasuri; la 400/500 ambele chei XAUUSD H1 schimbă statutul; la 200 șase chei FX schimbă statutul. La niciun reper 150/200/300/400/500 nu am observat perechi LONG/SHORT cu același simbol, H, ceas, minim și marjă în care una trece și cealaltă nu. Direcția trebuie totuși tratată distinct în implementare, fără a declara un efect neobservat. Fapt nou: clasificarea pe simbol fix nu reprezintă chiar și acest eșantion restrâns, deoarece mișcarea riscului estimat modifică eligibilitatea la capital fix.

**E220 · P0 · Falsificarea excluderii permanente și a echivalenței „finanțabil = profitabil”.** Recalculat toate cele 978 complete cycles, bloburile locale confirmate direct în GitHub pe cele trei fișiere -complete-cycle-feedback.json: ef74acd73165914d2d7f0e753d14c434a7a23940 / b147ea7144a05ef8fd5fa791ed4dd6ffa3fe5ecd / 12d6725dead5caa9aee1235d9c1afd39e7be5eb3. Toate ciclurile XAUUSD (23/9/7) anterioare stagnării au volumul exact 1 unitate, riscul inițial sub 30 EUR și NET cumulat pozitiv în fiecare portofoliu alternativ. Intervalul deschiderilor: 17–25 octombrie 2024. Ulterior, toate cele 66 apariții XAUUSD pereche din eșantionul Path E219 au r>36,54 EUR la minimul 1 și marjă 161,34 EUR. Se compară stări și momente DIFERITE, nu perechi de predicții contrafactuale identice; cauza numerică a variației riscului (stop, gap, cost, FX, termeni) rămâne de reconstituit conform E216. Ciclurile au existat chiar cu portofoliile istorice inițial 300 EUR, fără a presupune equity exact 300 la fill. Nu înseamnă că XAUUSD trebuie tranzacționat astăzi sau că excluderea sa ar fi determinat un anumit rezultat alternativ.

| XAUUSD | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Cicluri complete la 1 unitate | 23 | 9 | 7 |
| Risc inițial min/max EUR | 20,054588–29,600967 | 20,064275–27,575762 | 20,064275–27,575762 |
| Cicluri pozitive NET | 19 | 8 | 6 |
| NET cumulat EUR | +4,412835 | +8,970466 | +5,607104 |

Martor specific: 25.10.2024 00:00:15.731 UTC, SHORT, 1 unitate, Donor P36187 r=20,054588, NET +0,526789; Search P36547 și Calibrated P36505 r=20,064275, NET +1,959108 fiecare. Nu sunt observații independente. Nu se agregă PnL ca portofoliu comun. În aceleași istorii EURJPY a contribuit NET +11,065149/+22,231736/+18,540666 EUR; GBPUSD −38,710150/−76,344569/−90,380319 EUR deși la reperul 300 toate 92 oferte GBPUSD din eșantionul ulterior ar trece frontiera pur monetară. Această comparație nu prescrie o listă de perechi și nu măsoară contribuția marginală la portofoliul alternativ (interacțiuni, resurse eliberate, selecție, capital și cursul ulterior).

Dovada distinctă a separării capacității și avantajului: în cele 268 ceasuri complete Donor, 1083 chei de oferte, 541 refuzate la volum minim, **542 volume legale evaluate**, 14 cu MeanEur>0 (toate EURJPY), zero LowerMeanEur>0, zero Feasible. Reamintire: LowerMean nu este limită statistică formal certificată; aceste refuzuri sunt după criteriul estimatorului, nu profitul contrafactual al oportunității.

| Simbol | Oferte cu volum legal evaluat | Fără volum legal | Mean>0 dintre oferte legale | LowerMean>0 / Feasible |
|---|---:|---:|---:|---:|
| EURJPY | 46 | 191 | 14 | 0 |
| EURUSD | 255 | 10 | 0 | 0 |
| GBPUSD | 241 | 2 | 0 | 0 |
| GER40-F | 0 | 129 | — | — |
| XAUUSD | 0 | 209 | — | — |

Concluzie: un univers de execuție finanțabil este necesar dar insuficient. Dinamica resurselor și calitatea selecției economice trebuie dezvoltate împreună; a mări capitalul pentru a permite un volum legal fără demonstrarea NET ar permite și oportunități slabe. Excluderea definitivă retrospectivă a unui simbol dintr-un interval nefavorabil poate elimina oportunități anterioare sau ulterioare; nici includerea permanentă pe baza unui interval pozitiv nu este justificată.

**E221 · P0 · Reconciliere de arhitectură și decizie strategică.** OWNER_SPEC [L88–92,101,111](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/docs/OWNER_SPEC.md#L88-L92) cere deja membership-uri distincte: inventar, univers informațional/contextual, acoperire istorică, acoperire monetară, eligibilitate condițională la capital și mecanisme calificate. Nu se rescrie mandatul sau dublează o capabilitate existentă. Verificarea codului la main 0e85f67:
- [NativeExecutiveAuthority.cs L18–64,91–118,263–328](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L91-L118) are deja InformationalUniverse / ExecutableUniverse per ceas, cu 35% equity marjă minimă, 4,5% WCL minim în default. Simbolurile fără economie validă rămân informaționale dacă barele sunt disponibile: întregul snapshot de bare intră în engine, execSet.ExecutableSignals este filtrat, nu lista completă a surselor disponibile în abstract. [Testele Track A U1–U6 L360–412](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/tests/Mxm.Checks/TrackAPrA2ExecutiveParityChecks.cs#L360-L412) există în sursă și acoperă extindere cu E fixând economia, lipsa leak-ului, date invalide și retenție informațională; NU le-am rulat în această intervenție. Monotonicitatea este condițională, nu o proprietate garantată a istoriei cu risc/peak/FX/marjă variabile.
- [DynamicUniverseEligibilityEngine.cs L40–58,609–727,731–758](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/DynamicUniverseEligibilityEngine.cs#L631-L727) verifică marja tiered, equity, free margin, used margin, floor, WCL, economic edge; [CleanSlateObservabilityTelemetry.cs L64–75](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateObservabilityTelemetry.cs#L64-L75) definește runtime 6% cap WCL per poziție (nu 3,5% default al clasei). [Cloud adapter L914–1030](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Cloud/CleanSlateCloudStatelessAdapter.cs#L914-L1030) folosește execSet.ExecutableSignals în calea implicită native și apoi aplică gate-ul dinamic pe candidat cu capital și peak efective. [Replay L689–706,999–1069](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Replay/CleanSlateReplayRunner.cs#L689-L706) folosește calea executive dacă nu este activă altă cale (ranking/override). [Allocator L640–675](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L640-L675) aplică frontiera economico-monetară, WCL, factori și marjă cu Held+Pending, fără rotunjire în sus la minim. Nu confund aceste filtre cu contractul anual istoric de 10%/70%, și nu certific paritate produs doar din existența surselor.
- [NativeResearchUniverse.cs L91–122,134–170](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/NativeResearchUniverse.cs#L91-L122) păstrează screen-ul static de observație la 300/210 cu eticheta explicită NOT_FINANCED_NET, nu autoritate operațională. NativeResearchSurvey.Plan menține forced, sesiuni cunoscute, deadline de acoperire și prioritizare după free margin anterior/payoff; instrumentele necunoscute sau nefinanțabile rămân cercetabile, fără conferire de permisiune de intrare. [MxmCloud.EurResearch.cs L273–351](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Cloud/MxmCloud.EurResearch.cs#L273-L283) consumă acest plan în calea research adaptivă, nu probă de consum complet în produsul final. [NativeResearchUniverseChecks.cs L43–83](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/tests/Mxm.Checks/NativeResearchUniverseChecks.cs#L43-L83) include acoperire rotativă, reactivare sesiune și prioritizare schimbată de marjă. Nu am rulat testele nativ acum.
- [RecentEstateAbc.cs L101–118,174–179,202–214](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Replay/IntegratedEconomicReplay.RecentEstateAbc.cs#L174-L179) avea deja univers 111 informațional, 61 surse monetare, A/B control 13, și autoritate adaptivă pe ceas. Rosterul surselor monetare observate nu înseamnă toate executabile.

**Proba de neechivalență a filtrelor, nu relaxare:** utilizând doar aceeași marjă autentică din E219 și reper E=400, m=161,34 pentru XAUUSD; 12 oferte ar trece verificarea anuală de 70% marjă și 10% risc, dar la 35% equity m>140, deci eșuează testul pur de marjă al partiției native dacă i s-ar furniza același operand. La reper 500, m<175 trece marja preliminară, însă doar 30/66 trec frontiera anuală de risc. Este diagnostic cross-rule cu operanzi de marjă fixați, nu rulare nativă, comparația WCL, remediere sau afirmația că aceste 12 sunt pierdute în C3. R02 și E180 documentaseră anterior alte consecințe ale prefiltrului worst-stop/WCL (inclusiv suprimarea semnalelor necesare managementului). Nu reetichetăm filtrele stricte drept defecte doar deoarece refuză. Dacă un screening este intenționat guard obligatoriu, păstrarea lui e condiție; dacă este declarat doar optimizare fără efect economic, pentru excludere fără false negative trebuie demonstrată o limită inferioară L asupra riscului obligatoriu al tuturor oportunităților analizate: L>capacitate implică imposibilitate, pe când o limită superioară U>capacitate NU demonstrează imposibilitate. Evaluarea exactă a candidatului și toate gardurile trebuie oricum păstrate înainte de cerere/fill. Separarea sursei de management a poziției existente rămâne obligatorie chiar dacă deschiderile noi sunt interzise.

**Soluție propusă la integrare (nu implementată):** un singur registru de stare cauzală pe instrument/side/horizon/familie/ceas, cu membership-uri distincte și motive multidimensionale (informatie validă; cotație/contract/FX necunoscut; structural margin at min; risc/stress, risc rezidual global, cost; edge nesusținut; resurse momentan ocupate; candidat eligibil dar neales; Held/Pending). Instrumentele neeligibile monetar nu emit cereri de deschidere; nu se pierde informația lor contextuală, analiza contrafactuală nonexecutabilă etichetată corect și managementul/lichidarea pozițiilor deja existente. Se păstrează inventarul și termeni/proveniență; profunzimea cercetării se bugetează după valoarea informațională marginală demonstrabilă și șansa condițională de finanțare, cu revizitare echitabilă a surselor încă incerte, nu 5343 la fiecare ceas. Pentru filtre ieftine, TTL/declanșatori cauzali: schimbare specificații, dimensiune minimă/step, marjă, equity/peak/fluxuri ajustate, free margin, Held/Pending, spread/FX, geometrie risc, schimbare sesiune/regim și maturitate; eligibilitatea costisitoare se revalidează la dominanță nouă sau expirare, la fiecare cerere și fill în mod obligatoriu. În Cloud stateless memoria temporară se reconstruiește din surse broker/istoric la restart; cache-ul vechi nu este autoritate, necunoscut ≠ zero. Același Core și traseu în Replay/Cloud; fără blacklist numeric, fără rotunjire la minim, fără ordine automate de test, fără promisiune de profit și fără creșterea artificială a capitalului.

**Falsificare E222+:** control nativ pereche cu aceeași stare și operanzi pentru a reconcilia screening informațional vs prefiltru pe worst stop vs gate candidat vs allocator vs fill; numărare etapizată a ofertelor/pierderilor, separare sursă indisponibilă și candidat nelegal. Mai întâi instrumentare pasivă identitate cu control și recuperarea componentelor E216, inclusiv cauzele variației XAUUSD la 1 unitate și starea exactă a GER40-F. Prioritate verificării false-negative a prefiltrului fără a-l relaxa: martor trebuie să conserve toate limitările și DD; alternative numai prin justificare fizică/monetară, rezultate marginale robuste, risc pe 300 EUR și portofoliu comun, nu prin excluderea retrospectivă a perdantului sau selectarea câștigătorului. Teste de contracție/reextindere capital, creștere peak fără creștere equity, marjă rezervată/eliberată, schimbare terms/FX/stop/gap, lipsă date, restart și management pentru instrument nou neeligibil. Ablation informațională controlată cu aceeași populație monetară, măsurarea utilității NET a contextului respectiv, nu prezumția că mai multe surse sunt automat mai bune. Confirmare pe minimum 12 luni consecutive, HARD21, DD strict sub 30%, profitabilitate NET robustă, independență/exposure declarate. Niciun nou ordin către Grok; când OWNER repornește, va primi și E219–E221, în continuarea tuturor cercetărilor și mandatului.


## Ediția 46 · E216–E218 · Descompunerea frontierei de risc, pierderea premergătoare blocajului și prima redeschidere

23 decembrie 2026. Continuare E215, mandat OWNER: cercetare istorică independentă, Grok suspendat, fără cod/main, LIVE, DEMO, Cloud, ordine, rulări noi, reset sau modificarea protecțiilor. Verdict UNDEMONSTRATED / NO-GO. Sursele anuale imutabile sunt [030ae7d / annual-donor-consolidation](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation) și codul părinte 970d6477cee09a6c3076ec4e825cb99e7531f753. Ediția privată 45 (901.478 bytes, SHA256 354affe8d51843570a3e36133c9a6ee7625c4db3afc4ba1d1f0e4b4d793be242) a fost restaurată integral ca bytes, procesată pe toate cele 7.787 linii și indexată: toate ID-urile E1–E215 prezente. Revizuire semantică țintită a E108/E111, E191–E197, E201–E215, nu recertificarea fiecărei deducții și fiecărui experiment din trecut. Pachetul anterior E213–215 a fost recuperat cu SHA256 fc01af0672a3cb6b4cfe4578d7d38db28ac3b7e836f0c80b11a3b05c79d38984 și toate digests din manifest verificate. Checkpoint GitHub inițial: main 0e85f67dcac2513d96cd452a557066eab8f87c34, OWNER_SPEC blob 2306b83383c559279b079d126e54dcf8478a2020, AUDIT_REGISTER.md istoric la 64421d16f39ec78e3a6532be931debbf0c972212 blob 26d48035ff88356bc54c3b021efbde3d9becf1d5, audit/independent-research HEAD 610099168ec30de031e2209a432ad368852e678e blob d3fb03a3346b4540cfe8b34b6e3b14ad031c9709.

**E216 · P0 · Frontiera riscului contractual minim: separarea limitării structurale și a degradării capitalului.**

[JointCycleCapital.cs L36–42,128–157](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L36-L42) calculează CompleteEntryRisk din riscul la prețul de rezervă și numai debitul finanțării proiectate. [NativeExecutableEconomics.cs L12–20,49–67](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeExecutableEconomics.cs#L49-L67), [NativeFundedLedger.cs L153–155](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeFundedLedger.cs#L153-L155), [RobustDistribution.cs L136–151](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L136-L151) și [Program.cs L109–143](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L109-L143) permit identitatea algebrică, pentru volum legal u, cotație cunoscută, rezervă adversă și același FX al cotației:
 
r(u) = u × EurDebit × [(Ask−Bid) + structural + 2g] + Fee(q,u,side) + Fee(q,u,−side) + max(0,−ProjectedFinance).

structural = Scale × (media pe zile a cuantilei empirice 90% de excursie adversă + media pe zile a cuantilei 90% de eroare absolută); g = maximul istoric cumulat al salturilor absolute dintre două valori valide consecutive pe aceeași parte a cotației, combinat pe simbol. Nu există expirare și actualizarea brută nu cere acoperire/freshness; sursa exactă a unui salt trebuie dovedită, nu presupusă. Prețul declanșator și prețul de rezervă sunt concepte distincte; în calea implicită coincid, iar SeparateQuoteGapGeometry păstrează rezerva originală. Fee este maximul dintre taxa unitară direcțională × u și floor-ul comisionului. EstimateNet primește zero slippage explicit în CompleteEntryRisk, ceea ce NU înseamnă că execuția reală nu are slippage/gap. Conversia pierderii folosește EurDebit. Formula nu e o garanție de limită absolută la toate fill-urile și nu certifică tarife istorice; nu se adună încă o dată spreadul ca taxă separată.

Reevaluare exactă a celor 164 rânduri JOINT_WAIT_NO_LEGAL_VOLUME de la ceasurile E214 (16 Donor și 74 în fiecare Path, SHA256 ale fragmentelor potrivite indexurilor). MinimumUnits și MinimumMarginEur rămân cele autentice. [NativeContractVolumeSearch.cs L7–27](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeContractVolumeSearch.cs#L7-L27) cere mai întâi ca minimul să treacă r>0, r≤min(0,10E,E−0,701P), marjă strict sub 0,70E în cartea goală. Nu poate transforma un volum minim nelegal într-unul legal prin simpla alegere a altui volum mai mare în contractul monotonic.

Test de separare algebrică, folosind EXACT aceleași oferte, același risc/minim/marjă, fără poziții, fără simularea altor operațiuni: modific numai operanzii E și P în formula de diagnostic, NU starea replay-ului; E=300 și/sau P=300 servesc exclusiv drept repere cantitative inițiale, nu autorizarea unui reset, depuneri sau relaxări. Nu reevaluez scorul NET la noua stare, nu presupun oportunitate executabilă în altă istorie.

| Ofertă refuzată în starea reală | n | Trec în starea reală | E=300, P actual | E actual, P=300 | E=P=300 | r>30 EUR | marjă≥210 EUR |
|---|---:|---:|---:|---:|---:|---:|---:|
| Donor | 16 | 0 | 0 | 0 | 0 | 16 | 4 |
| Search | 74 | 0 | 40 | 30 | 40 | 34 | 10 |
| Calibrated | 74 | 0 | 40 | 30 | 40 | 34 | 10 |

Fapt: 40/74 Path ar trece doar verificarea capitalului la reperul inițial, deci degradarea monetară este suficientă pentru a le transforma în refuzuri, cu operanzii ofertelor fixați. 34/74 eșuează chiar la reperul inițial; nu pot fi explicate exclusiv prin pierderile precedente. Nu sunt 80 oferte distincte independente: aceleași 74 chei (At,Symbol,H,Side) și aceleași riscuri și marje în ambele variante. În Donor toate 16 erau incompatibile la reperul inițial; cele 19 oferte legal evaluate din E214 sunt altă populație, toate nefezabile după estimator. Exact 30/74 Path se încadrează în plafonul individual actual, însă nu în cel global de underwriting actual (E214). Diagnosticul cu P=300 nu legitimează ignorarea peak-ului.

| Instrument Path | n | Min units | Risc minim–max. EUR | Marjă la minim EUR | Trec la E=P=300 | Reducere matematică necesară a riscului minim pentru plafonul actual Search (min–max %) |
|---|---:|---:|---:|---:|---:|---:|
| EURJPY | 18 | 1000 | 16,058296–37,372237 | 33,335 | 4 | 43,30–75,64 |
| EURUSD | 18 | 1000 | 14,526302–26,511255 | 33,335 | 18 | 37,32–65,66 |
| GBPUSD | 18 | 1000 | 14,448094–22,654231 | 39,855 | 18 | 36,98–59,81 |
| GER40-F | 10 | 1 | 533,253523–1946,488364 | 1256,13 | 0 | 98,29–99,53 |
| XAUUSD | 10 | 1 | 41,108001–121,489306 | 161,34 | 0 | 77,85–92,51 |

Pentru Calibrated intervalele reducerilor sunt 43,08–75,54 / 37,08–65,52 / 36,74–59,65 / 98,29–99,53 / 77,77–92,48%. Reducerea calculată este 1−R/r, NU justificare de redus rezerva, stopul sau protecția. Oricare din cele 10 GER40-F rămâne nelegal prin marjă chiar la risc zero ipotetic: 1256,13 > 210. Deci nu este rezolvabil cu un SL mai scurt, o predicție sau un TP mai bun pentru acea configurație contractuală. Trebuie diferențiate domeniul informațional și cel monetar legal în acel cont, nu exclus automat instrumentul informațional. XAUUSD are marjă sub 210, dar riscul minim depășește 30 la toate cele 10 ceasuri-oferte. EURJPY 14/18 depășesc 30; EURUSD/GBPUSD 36/36 nu. Minimul Path (GBPUSD 14,448094) depășește capacitatea Search/Calibrated cu 5,343402/5,307877 EUR, chiar cu marjă suficientă. Cu P fix și aceiași operanzi, pragul pur algebric al equity ar fi 240,088996/242,401800, adică +5,343402/+5,307877 față de starea eșantionului; nu recomandare de alimentare sau reset. În Donor cel mai mic risc la minim 30,609708 și marja sa 33,335; pragul pur matematic impus de 10% ar fi 306,097077, mai mult decât 300.

**Limită de identificare P0, nu un defect monetar demonstrat:** rândul JOINT_WAIT_NO_LEGAL_VOLUME păstrează MinimumUnits, MinimumRisk, MinimumMargin, praguri și motive, dar NU păstrează Bid/Ask, EurDebit, Scale, move, width, g, originea/vârsta/continuitatea g, Trigger/Reserve, taxele sau ProjectedFinance. Nu există o descompunere numerică identificabilă unică din aceste rânduri. Nu atribui extrema GER40-F sau XAUUSD saltului istoric ori unui contract greșit fără operanzi. Dacă B reprezintă componentele non-gap, r=B+2u×EurDebit×g; orice corecție ipotetică a g ar trebui să explice r−R în EUR și să păstreze un stres valid fizic. Separarea trigger/rezervă care păstrează integral rezerva nu repară această frontieră de admitere, deși poate schimba managementul. Pentru dovadă, se recuperează operandul original sau se instrumentează observatorul istoric fără tranzacții/ordine și fără schimbarea politicii: registre de oferte construite inclusiv refuzate, contract și conversie cauzale exacte, identitatea de mai sus, origine salt (timp, parte, acoperire, prospețime, duplicate, discontinuitate/rollover), valoarea înainte și după, costuri, maturitate, și legătura spre scorul NET. Necunoscut ≠ zero. Se testează separat dacă stress este excesiv ori necesar; nu se ajustează pe baza profitului ex-post.

**E217 · P0 · Pierderile precedente sunt observate, nu un efect ipotetic al blocajului.** Am recitit cele trei fișiere -closed.json la 030ae7d, recalculat bloburile 82615127cca931a05c1a03b4ce96602d617c864d / e949633f16a17a9fe19aebacc10918888c444b12 / ac4479dc20cbe76891afcdf9b7863d3f9555863a, asociat toate fragmentele cu 978 cicluri complete și unicul terminal, reconciliat exact NET până la 1e−22 EUR. Izolat subsetul anterior intervalului gol E213 (174/350/367). Grupare după motivul terminal al ciclului, incluzând toate reducerile. Nu confund motivul terminal cu un efect cauzal independent al acelei reguli.

| Pre-stagnare | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Cicluri complete | 174 | 350 | 367 |
| Cicluri NET pozitive | 107 | 163 | 165 |
| BRUT EUR | +19,097655 | +3,921084 | −1,691902 |
| BRUT−NET EUR (costuri nete inclusiv finanțare) | 43,142836 | 69,175490 | 61,214175 |
| NET EUR | −24,045181 | −65,254406 | −62,906077 |
| Țintă monetară atinsă (n / NET EUR) | 102 / +90,356152 | 102 / +168,206541 | 109 / +136,179747 |
| Sursă monetară necunoscută | 41 / −35,854926 | 121 / −82,733080 | 102 / −34,601445 |
| Reevaluare economică a continuării | 29 / −78,010852 | 90 / −84,174388 | 88 / −56,108210 |
| Protecție globală proiectată | 2 / −0,535555 | 37 / −66,553480 | 68 / −108,376169 |

BRUT redus (chiar negativ Calibrated) comparativ cu costul net exprimă productivitate monetară insuficientă înaintea blocajului. Fapt distinct: niciun terminal din aceste 891 cicluri nu are motiv STOP; nu dovedește că stopurile/prețurile de rezervă nu influențau deciziile sau că managementul le-a cauzat. Pierderile aferente motivului de protecție includ pierderea deja foarte posibil existentă înainte de lichidare, nu pierderi evitabile certificate. Eliminarea protecției dintr-o sumă ar fi o atribuire falsă, iar eliminarea costurilor din BRUT nu este replay. Se păstrează evaluarea efectului incremental HOLD/REDUCE/CLOSE față de lichidarea executabilă la același ceas, cu aceeași stare și toate protecțiile. Cu E216 dovada este bidirecțională: evoluția economică anterioară reduce capacitatea viitoare, în timp ce anumite minime și estimări ar fi deja incompatibile cu 300 EUR.

**E218 · P0 · Redeschiderea nu echivalează cu autorecuperarea economică.** Prima redeschidere Donor ETHUSD SHORT P532737 are legătura exactă cerere→fill→ciclu recitită din [admissions-00190.json](https://github.com/mariancradulescu/mxm-quant-cloud/blob/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation/ANNUAL_DONOR_CONSOLIDATED-admissions-00190.json), 128 rânduri, blob efef9be34c6a96aa9f705d3bf3bb6ea90d38f064, SHA256 recalculat asupra întregului fragment 72fd2304edce2a2e8577fbc9bd18b2340f0db0b2ab07eea47941c9621b923060 concordant cu indexul. La 29.09.2025 02:00:15 UTC (1759111215000), carte goală, 2 oferte: ETHUSD și GER40-F. GER40-F minim risc 1809,535875 EUR, marjă 1256,13 EUR. ETHUSD: cele patru volume evaluate 0,01/0,02/0,05/0,11 au toate Feasible=true, r=2,462985/4,925971/12,314927/27,092839 EUR, marjă 7,675/15,35/38,375/84,425. La volum 0,11 a fost cerută intrarea cu LowerMean=0,448961 EUR. La fill (+108 ms) Mean=0,489935, LowerMean=0,456468, risc neschimbat 27,092839, finanțare proiectată zero, toate gardurile revalidate. NET efectiv +0,564747 (0,020845R), durata 44,2275 minute, FORECAST_MONETARY_TARGET_REACHED. Scorul conservator la cerere și fill reprezintă circa 0,01657R și 0,01685R, adică volum legal și avantaj estimat mic raportat la rezervă. Nu se transformă LowerMean în TP sau profit garantat. Riscul de la 0,01 este sub headroom-ul Path eșantionat, dar nu implică același semnal, același ceas sau aceeași eligibilitate economică în Path.

| Primul ciclu după stagnare | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Unități | 0,11 SHORT | 0,02 LONG | 0,03 SHORT |
| Risc inițial EUR | 27,092839 | 7,461615 | 7,073369 |
| NET EUR | +0,564747 | −0,142165 | −2,200967 |
| NET/R | +0,020845 | −0,019053 | −0,311162 |
| Durată minute | 44,227500 | 6,810250 | 59,999083 |
| Motiv terminal | țintă monetară | sursă monetară necunoscută | reevaluare economică |

Datele terminale sunt autentificate pentru toate trei; pentru Search/Calibrated nu am reușit recuperarea integrală a fragmentelor de admitere de redeschidere din cauza erorilor de transport la fragmente mari; nu pretind verificarea scorului și geometriei lor la cerere/fill. Nu recomand ETHUSD sau alt simbol, nu extrapolez capacitatea de autorecuperare dintr-un ciclu. Probele E213–E218 rămân din același an cunoscut, nu OOS neatins.

**Prioritate E219+.** Pentru fiecare ofertă finală, inclusiv refuzată înaintea unui volum legal, restabilirea lanțului sursă→ofertă→volum legal→estimare economică→selecție→cerere→fill→ciclu complet. Separat, pe intrări și ceasuri comune: (1) forecast direcție/amplitudine semnată și rezultatul la termen executabil, (2) bariera structurală, stres gap și costul complet, (3) valoarea incrementală a managementului, (4) portofoliu cu capital comun 300 EUR și autoritatea globală neschimbată. Design factorial blocat cronologic cu control reproducibil: numai estimatorul de avantaj, numai geometria triggerului păstrând rezerva, numai managerul, apoi interacțiunile; dacă se cercetează estimator de rezervă alternativ, trebuie justificat fizic și validat independent la stress/tail/DD, niciodată relaxare la ordin. Se compară NET, BRUT, cost, profit/ciclu în EUR și R, drawdown integral, marjă-ore, liveness/frontieră la fiecare stare, HARD21, 12 luni consecutive și set neatins. Instrumentarea nu trebuie să schimbe rezultatul controlului. Integrare nativă C# cu operanzi cauzali, stare reconstruită din surse broker la restart conform stateless, paritate Core–Replay–Cloud, fără dependență externă; testarea designului nu este implementare sau autorizare LIVE. Falsificare: dacă riscul la minim reconstruit este justificat și se menține incompatibil, ipoteza estimatorului excesiv pentru acele oferte e slăbită; dacă modelul îmbunătățit nu produce avantaj NET la volume legale pe set independent, nu se califică. Toate responsabilitățile anterioare rămân active. Grok va primi registrul comun E1–E218 la decizia OWNER; detaliile private și probele trebuie transferate suplimentar, accesul său la Library nefiind demonstrat.


## Ediția 45 · E213–E215 · Stagnarea anuală fără poziții, frontiera monetară minimă și capacitatea de autorecuperare

23 decembrie 2026. Continuare E210–E212, E191 și cercetarea autonomiei economice. Audit istoric, nu execuție nouă; fără modificări cod/main, fără restart capital, fără ordine reale, demo ori Cloud. Verdict economic UNDEMONSTRATED.

**E213 · P0 · Recensământ anual al autorității și stagnării efective.** Sursa istorică imutabilă este [030ae7d / annual-donor-consolidation](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Contractul analizat este cel al replay-ului înghețat la 970d6477cee09a6c3076ec4e825cb99e7531f753. [AnnualFundedAuthority.cs L164–172](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/AnnualFundedAuthority.cs#L164-L172) înregistrează Offers după management; AdmissionAuthority înseamnă FundingAllowsOpen, equity și peak cunoscute, DD eșantionat sub 30%, pierdere plus risc rezervat sub 0,30P; nu certifică existența unui volum legal sau avantaj economic. [Program.cs L480–488 și L535–540](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L480-L540) construiește oferte și controlează trecerea către alocare. [AnnualCapitalFrontier.cs L25–38](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/AnnualCapitalFrontier.cs#L25-L38) și JointCycleCapital verifică suplimentar capacitatea monetară. [NativeComplementaryEconomic.cs L298–330](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/NativeComplementaryEconomic.cs#L298-L330) definește ceasul orar +15 s.

Reconciliere exhaustivă a celor 26.280 rânduri din cele trei serii orare 01.10.2024–30.09.2025 cu rezumatele săptămânale și cele 978 cicluri complete anuale (212/374/392, NET reconciliat cu precizie decimală, diferență de acumulare <2,4e−26 EUR). Variantele sunt portofolii alternative, NU trei capitaluri simultane, nici observații independente. Nu se însumează capitalul sau oportunitățile ca portofoliu real.

| Indicator anual | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Ceasuri orare | 8760 | 8760 | 8760 |
| Ceasuri cu Offers>0 | 5036 | 5060 | 5060 |
| Apariții oferte | 20477 | 46011 | 46011 |
| FundingKnown=false | 0 | 0 | 0 |
| Equity / continuous risk upper necunoscute | 1 | 1 | 1 |
| AdmissionAuthority=false | 1 | 3 | 6 |
| Offers>0 și AdmissionAuthority=false | 0 | 2 | 5 |
| AdmissionAuthority=true | 8759 | 8757 | 8754 |

Unicul ceas orar comun equity/upper necunoscut: 21 oct. 2024 21:00:15 UTC, Offers=0, Held=Pending=1 (legătură E211). Celelalte ceasuri de refuz general sunt cu equity/peak cunoscute și poziții existente. Acest recensământ orar nu neagă episoadele intraminut E210–E212. Search și Calibrated au exact același număr de oferte la fiecare ceas din an; nu implică identitatea tuturor ofertelor individuale.

| Interval fără poziții / indicator | Donor | Search | Calibrated |
|---|---|---|---|
| Ultimul close înainte de septembrie (UTC) | 31.10.2024 08:00:16.011 | 13.11.2024 01:16:00.326 | 14.11.2024 05:14:01.398 |
| Primul open ulterior (UTC) | 29.09.2025 02:00:15.108 | 28.09.2025 23:00:15.185 | 28.09.2025 22:00:15.240 |
| Durată fără poziții, zile | 332,749990 | 319,905728 | 318,698771 |
| Ceasuri în interval | 7986 | 7678 | 7649 |
| Ceasuri cu oferte | 4707 | 4576 | 4548 |
| Apariții oferte | 19065 | 41365 | 41091 |
| Cicluri anterioare intervalului | 174 | 350 | 367 |
| NET anterior intervalului EUR | −24,045181 | −65,254406 | −62,906077 |
| Cicluri ulterioare | 38 | 24 | 25 |
| NET ulterior EUR | +2,851875 | +0,851670 | −1,993718 |

Toate ceasurile din cele trei intervale au Held=Pending=0, FundingKnown=true, ContinuousRiskUpperKnown=true, AdmissionAuthority=true. Inventarul ciclurilor demonstrează lipsa pozițiilor, nu lipsa cererilor neexecutate. Ofertele sunt precandidați, nu oportunități profitabile demonstrate. Absența ofertelor la alte ceasuri nu dovedește universal absența / prezența cotației monetare. Fapt nou: stagnarea anuală persistentă nu poate fi explicată prin simpla dezactivare a autorității globale de admitere la ceasurile observației, nici prin lipsa totală a ofertelor.

**E214 · P0 · Diagnostic la frontiera volumului legal în cele nouă luni comune fără tranzacții.** Regula deterministă a eșantionului: prima oră comună cu Offers>0, AdmissionAuthority=true, Held=Pending=0 la/după ziua 15, ora 12 UTC, în fiecare lună dec. 2024–aug. 2025 inclusiv. Nu alegem ceasurile pe baza respingerilor. Ceasuri UTC: 17.12 00:00:15; 15.01 12:00:15; 18.02 00:00:15; 16.03 23:00:15; 15.04 12:00:15; 15.05 12:00:15; 15.06 23:00:15; 15.07 12:00:15; 15.08 12:00:15. Toate 27 combinațiile variantă–ceas sunt recitite din 29 fragmente (3712 rânduri), validate SHA256 și număr de rânduri din indexurile imutabile exhaustive. Pentru fiecare ceas, fiecare cheie (At,Symbol,H,Side) are exact un rând actual de tip JOINT_WAIT_NO_LEGAL_VOLUME sau JOINT_ACTUAL_LEGAL_VOLUME; suma reconciliază Offers. 18 rânduri shadow separate (9/9 Path). Fără extrapolare statistică: nu sunt toate respingerile anuale și nu este eșantion aleatoriu.

[JointCycleCapital.cs L128–157](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L128-L157) verifică sursa, stop și costul fezabil, volum minim, limitele individuale și globale, marja și riscul monetar; NativeContractVolumeSearch.Maximum stabilește domeniul volumului. La volumul legal evaluat, [L180–202](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L180-L202) cere LowerMean>0 și LowerExpectedLog>0. Este o estimare de decizie, nu profit realizat sau demonstrație a calibrării statistice. Nu se pretinde enumerarea tuturor volumelor teoretice.

| Diagnostic la cele 9 ceasuri per variantă | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Oferte | 35 | 74 | 74 |
| Fără volum legal | 16 | 74 | 74 |
| Volum legal evaluat | 19 | 0 | 0 |
| Volum legal și fezabil economic conform estimatorului | 0 | 0 | 0 |
| Mean>0 între cele evaluate legal | 1 | 0 | 0 |
| LowerMean>0 între cele evaluate legal | 0 | 0 | 0 |
| Refuz risc individual singur | 9 | 0 | 0 |
| Refuz risc global singur | 0 | 30 | 30 |
| Refuz individual + global | 3 | 34 | 34 |
| Refuz individual + global + marjă | 4 | 10 | 10 |
| Risc monetar necunoscut la refuz | 0 | 0 | 0 |

În Donor maximul MeanEUR este +0,027715, dar maximul LowerMeanEUR este −0,654720. În cele două variante Path toate cele 74 oferte pereche au exact aceleași MinimumRiskEur, MinimumMarginEur și MinimumUnits; 30 sunt refuzate numai de capacitatea globală, 44 și de riscul individual, dintre acestea 10 și de marjă. Aceasta separă problema legalității volumului de estimarea avantajului economic: nu știm care dintre cele 74 ar fi avut avantaj NET pozitiv dacă ar fi fost legal executabile.

| Instrument Path | Apariții în fiecare Path | Risc minim observat la volumul minim, EUR (min–max) |
|---|---:|---:|
| EURJPY | 18 | 16,058296–37,372237 |
| EURUSD | 18 | 14,526302–26,511255 |
| GBPUSD | 18 | 14,448094–22,654231 |
| GER40-F | 10 | 533,253523–1946,488364 |
| XAUUSD | 10 | 41,108001–121,489306 |

Nu apare ETHUSD în aceste 9 ceasuri selectate; nu deduc absența sa în celelalte ceasuri. Donor 16 refuzuri cu risc minim 30,609708–1947,555525 EUR; 7 chiar peste G30 nebufferizat. Valorile de risc sunt cele ale estimatorului istoric la volum minim, nu pierderi realizate și nu încă dovadă că estimatorul este eronat.

**E215 · P0 · Capacitate reziduală persistentă: efectul combinat al pierderii, peak-ului de underwriting și granularității.** Pentru toate cele nouă ceasuri din fiecare variantă, starea monetară este constantă, fără poziții, fără pending, FreeMargin=Equity și equity = 300 + NET anterior. Din [JointCycleCapital.cs L128–157](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L128-L157): I=0,10E; G=0,299P−(P−E)−ReservedRisk=E−0,701P−ReservedRisk; R=min(I,G); M=0,70F−PendingMargin. P este underwriting peak, nu neapărat peak-ul observat. În carte goală G=E−0,701P; comparăm strict analitic și G30=E−0,70P, fără propunerea relaxării vreunei protecții.

| Stare EUR | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Equity E | 275,954819 | 234,745594 | 237,093923 |
| Underwriting peak P | 318,308646 | 321,884311 | 325,183605 |
| I | 27,595482 | 23,474559 | 23,709392 |
| G | 52,820458 | 9,104692 | 9,140216 |
| G30 (teoretic, nu autorizație) | 53,138767 | 9,426576 | 9,465400 |
| R efectiv | 27,595482 | 9,104692 | 9,140216 |
| M | 193,168374 | 164,321916 | 165,965746 |

18 rânduri SHADOW_JOINT_RESIDUAL_STRESS confirmă Held=[], Pending=[], LegacyReservedRisk=0, HeldLoss=PendingLoss=0, StrictlyWithinLimit=true, CapitalReleased=0 și AdmissionAuthorityChanged=false. Headroom rezidual exact G30. Prin urmare aici nu este capital blocat de poziții, rezervă reziduală redundantă sau marjă ocupată. Nici tamponul de 0,001P nu explică refuzurile celor 74: toate depășesc chiar G30; cel mai mic risc depășește G cu 5,343402 EUR / 5,307877 EUR. Formula de descompunere în carte goală G=89,7+(E−300)−0,701(P−300) arată:

| Contribuție EUR | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Capacitate globală inițială teoretică la E=P=300 | 89,700000 | 89,700000 | 89,700000 |
| Pierdere NET precedentă | −24,045181 | −65,254406 | −62,906077 |
| Efect underwriting peak peste 300 | −12,834361 | −15,340902 | −17,653707 |
| Capacitate globală rezultată | 52,820458 | 9,104692 | 9,140216 |

Fapt matematic și economic în eșantion: după pierderi, portofoliile Path păstrează autoritate generală dar nu pot admite volumul minim al niciunei oferte recitite; selecția/optimizarea rangului între aceleași oferte nu rezolvă această infezabilitate. Este un lanț cauzal local demonstrat, nu o dovadă exhaustivă a cauzei tuturor celor 41 mii de apariții de oferte din perioada stagnantă. Nu este dovadă că protecția globală ar trebui slăbită sau că schimbarea peak ar fi legitimă. Rămâne de descompus riscul minim: distanța SL, gap stress, costuri, dimensiune contract/minim, conversie și proveniență a surselor.

Observație distinctă: toate variantele reiau deschiderea după interval doar prin ETHUSD la primul fill, fără dovadă de recuperare susținută:
| Primul ciclu | Donor P532737 | Search P533832 | Calibrated P533765 |
|---|---:|---:|---:|
| Sens / units | SHORT 0,11 | LONG 0,02 | SHORT 0,03 |
| Risc inițial EUR | 27,092839 | 7,461615 | 7,073369 |
| Raport risc / R din eșantionul plat anterior | 98,18% | 81,95% | 77,39% |
| NET EUR | +0,564747 | −0,142165 | −2,200967 |
| Offers la ceasul originar | 2 | 12 | 4 |
| Fill după ceas (ms) | 108 | 185 | 240 |

Ceasul originar are autoritate generală și Held=Pending=0. Raportul folosește R din eșantionul anterior, nu certifică operanzii contemporani la fill. Nu recomand ETHUSD, niciun instrument sau creșterea riscului; rezultatele târzii nu demonstrează recuperare sustenabilă.

**Consecință strategică / cercetare falsificabilă E216+:** (1) decompoziție autentică și reconciliare CompleteEntryRisk / MinimumUnits pentru eșantion, mai ales extreme GER40-F, XAUUSD, FX, comparativ cu renașterea ETHUSD; (2) separarea inexistenței sursei, ofertei, volumului legal, estimatorului NET pozitiv conservator, selecției, cererii, fill-ului și ciclului complet; (3) test de liveness economică după pierdere, în același portofoliu cu același capital natural și peak păstrat, fără tranzacții artificiale și cu DD<30%. Nu se promite că există soluție profitabilă la capitalul/contractele respective. Testul trebuie să falsifice atât explicația exclusiv granularitate, cât și explicația exclusiv scor, și să cuantifice valoarea incrementală după costuri fără OOS contaminat. Nu lansăm nicio execuție în această intervenție.

**Custodie și reproducere.** Bloburi brute authority rows Donor/Search/Calibrated: 0555a8b6566ed0d21c181532f0098ad9ea98447a / 23eba46597738cac060a7cf94056011f282ac291 / e83a32ef048f46ea89c50253464207b843c996a0; rezumate 85c9c86200bc9b1f9ed8c96095ec6dcd5de3c905 / 2e17abc91596c75459666984a6832b0b35973857 / 5977a01e8f4496707fb96e78782eec0a6834a250; indexuri admissions e63861870ca4154be287a4f0c4e1bd433bfffdc7 / cd2f505e1ba5f80c0b621729882ac6ccfe864d3c / a5955650676808c5f05bb16e7b3e6b88e42c5255, conțin 202/867/763 fragmente și 25842/110940/97638 rânduri (nu toate recitite). Scriptul verifică proveniența și calculează rezultatele, cu probele brute, ordinale și SHA-256 în pachetul MXM_E213-215_probe_2026-12-23.zip. 82 fragmente inspectate selectiv pentru localizare; 29 cu ceasuri țintă folosite în recalcul; nu este replay al tickurilor. Continuitatea cumulativă păstrează E1–E212.

## Ediția 44 · E210–E212 · Indisponibilitatea sursei monetare, ceasul de propagare și ciclul de viață al intenției de protecție

23 decembrie 2026. Continuare E207–E209 și E112–E113. Audit exclusiv al dovezilor istorice; fără backtest nou, execuție, modificare cod/main sau intervenție asupra echipei Grok.

**E210 · P0 · Atribuire exactă a cauzei consemnate pentru incidentele de propagare.** În [AuthorityDiagnosis.cs L18–34,36–68](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/AuthorityDiagnosis.cs#L18-L68), cotația directă cere prețuri BID și ASK prezente, nefuturiste, acoperite și necroșate, cu vârsta fiecărei părți ≤Age=30.000 ms ([Program.cs L9,152–169](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L152-L169)). Cotația monetară cere și conversie cotată→EUR, termeni contractuali/ marjă/ trading mode; costurile USD și minimul comisionului pot refuza autoritatea chiar când cotația directă și conversia quote asset sunt cunoscute. În [Program.cs L562–614](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L562-L614), diagnosticul HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY înregistrează latura necesară, cauza directă/compozită și valoare condiționată doar în condiții stricte; FullEquityCertified=false, FillCertified=false, AdmissionAuthority=false. Când Quote devine null, la prima tranziție sistemul cere închidere integrală, cu excepția motivului stop confirmat, chiar dacă trade-side este disponibil. Motivul nu implică faptul că ambele părți ale quote erau necunoscute. Aceste reguli sunt ale replay-ului anual înghețat, nu afirmații despre cBot actual sau latență broker.

**Custodie.** Arhivă imutabilă [030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Reautentificate toate 21 fragmente management (2.464 rânduri), indexurile management Donor 242635d02d3d2b7e9e5a6738460b376cad1fb65e, Search 0cd116d6b78956d4937a0dbeb2880548bb1f1b5a, Calibrated eacb28c607b08d45fa681d443a9a6de154f573d4. Sunt aceiași 283 cicluri E112 din patrimoniul complet 978 (49/129/105), cu fiecare cerere directă CURRENT_MONETARY_SOURCE_UNKNOWN și diagnostic simultan ID/At/volum univoc. Toate 283 StopObserved=false, fără certificare de stop în intervalele neobservate. Din aceste 283, determinăm exhaustiv subpopulația a cărei cerere→fill traversează cel puțin un ceas periodic minut sau oră+15s; fiecare astfel de ceas are MARK brut recitit. În [NativeComplementaryEconomic.cs L298–330](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/NativeComplementaryEconomic.cs#L298-L330) scheduler-ul include și ceasurile de forecast/funding; analiza exhaustivă de aici privește grila periodică explicită, nu pretinde inventarierea altor ceasuri speciale. Toate cele 84 declanșări globale E207 sunt pe minut (At mod 60.000=0); toate cele 15 cazuri equity necunoscută sunt incluse și revalidate independent. 25 fetch-uri selective noi (23 căutare, 2 verificare frontieră, inclusiv unele fără rând relevant), 55 fragmente money folosite / 7.040 rânduri, verificate SHA-256 și număr de rânduri prin indexurile E207. Toate 56 lanțuri cerere→fill care traversează grila au fragmente contigue, cererea și fill univoce. Conservate raw + script, cu referințe exacte fișier și ordinal.

| Cauza directă/compozită la cererea inițială | Toate 283 | Traversează grila (56) | Provoacă lichidări globale ale altor poziții (15) |
|---|---:|---:|---:|
| Numai latura opusă expirată | 90 | 10 | 1 |
| Numai latura necesară expirată | 85 | 21 | 8 |
| Ambele laturi expirate | 86 | 16 | 6 |
| Fără expirare directă, FX moneda cotată indisponibil | 11 | 4 | 0 |
| Fără expirare directă, refuz cost / FX comision | 11 | 5 | 0 |

Acesta este un join nou între diagnosticul E112, ceasul efectiv E207 și lanțul de evenimente monetare, nu o cercetare repetată a acelorași 283 cauze. În 15 cazuri propagare, 14 au latura necesară necunoscută chiar la cererea sursei (8 required-only, 6 both); unul Search P34174 SHORT GBPUSD are ASK necesar cunoscut, BID opus expirat, singura cauză DIRECT_BID_STALE, StopObserved=false. La cerere (epoch 1729690970152, 23 oct. 2024 UTC), ASK observat la 1729690963851 (6,301 s vechime), ConditionalFloatingEur=−0,463800380 EUR; ceasul protecției vine după încă 9,848 s, poziția sursă este tot HELD și floating complet null, a doua poziție P34107 are floating individual cunoscută, dar este închisă de garda globală (NET integral +0,992618 EUR). Sursa se recuperează/fill după 4,499 s de la ceas, cu același floating observat la MARK de recuperare −0,463800380 EUR înainte de fill. Nu presupun ASK certificat la ceasul gărzii doar din observația anterioară și nu certific equity din acel mark condiționat. Niciunul dintre 15 diagnostice inițiale nu are FX quote/fee drept cauză; sunt toate expirări directe. Cauzele fizice ale expirării (activitate natural redusă / lipsă captură / feed, sesiune sau altă cauză) nu pot fi identificate din aceste diagnostice fără intrări tick/coverage originale și proveniență. 15 apariții portofoliu–ceas reprezintă 12 evenimente distincte simbol–moment–sens în cele trei variante, nu 15 observații de piață independente.

**E211 · P0 · Conjuncția verificată între durata neautorității și expunerea comună.** Ceasurile minute/oră+15s sunt examinate strict după cererea sursei și până la fill (inclusiv; Clock precede Tick când coincid, [NativeComplementaryEconomic.cs L325–330](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/NativeComplementaryEconomic.cs#L325-L330)). În toate 58 combinații evaluare–ceas, exact ID-urile sursă sunt deja pending close în MARK (Pending=nr. surse), FundingAuthorityKnown=true. Nicio altă poziție nu are lichidare necunoscută la aceste MARK. Nu adun de mai multe ori un ceas cu două surse. Cele 56 de poziții traversează 62 apariții poziție–ceas; din 58 ceasuri unice per evaluare, 55 sunt minute, 3 oră+15s (un incident repetat în cele trei evaluări). În 227 cicluri fără traversare periodică nu deduc absența oricărui ceas special sau absența riscului între ceasuri.

| Indicator | Donor | Search | Calibrated | Total |
|---|---:|---:|---:|---:|
| Cicluri cu cerere CURRENT_MONETARY_SOURCE_UNKNOWN | 49 | 129 | 105 | 283 |
| Traversează ≥1 ceas al grilei | 8 | 27 | 21 | 56 |
| Cicluri–ceas | 10 | 29 | 23 | 62 |
| Ceasuri distincte per variantă | 9 | 28 | 21 | 58 |
| Equity încă necunoscută la MARK | 9 | 27 | 20 | 56 |
| Necunoscută și doar pozițiile sursă HELD | 7 | 17 | 17 | 41 |
| Necunoscută plus alte poziții HELD | 2 | 10 | 3 | 15 |
| Restabilită înaintea ceasului, sursa încă HELD/pending | 0 | 1 | 1 | 2 |
| Alte poziții HELD la aceste ceasuri | 4 | 11 | 3 | 18 |
| Alte poziții cu noi cereri globale de închidere | 4 | 11 | 3 | 18 |

Toate 18 alte poziții aveau floating lichidabil individual cunoscut în MARK și sunt exact ID-urile cererilor globale E207; nu există cereri globale suplimentare de închidere din partea celor 41 ceasuri cu numai sursele deja pending (garda poate fi apelată, Close revine din cauza pending). În cele 15 ceasuri cu alte poziții, toate 18 au cereri și fill terminal confirmate. Sursele inițiale au NET integral pe variantă −0,865840 / −5,859739 / −4,631163 EUR, iar cohorta colaterală E207 −2,621370 / −3,658231 / −1,319987 EUR. Acestea sunt rezultate ale ciclurilor, nu pierderi incrementale atribuibile mecanismului și nu un portofoliu monetar combinat. Dintre cele 56 lanțuri, toate au MARK de revenire cu floating cunoscut înaintea rândului CLOSE_FILL, 54/56 la aceeași milisecundă ca fill, 2/56 strict anterior. În 15 surse de propagare, recuperarea MARK și fill coincid temporal (ordine rânduri MARK→CLOSE_FILL); de la ceas la fill sursă 443–39.420 ms, mediană 4.499 ms. Aceasta explică de ce un interval scurt în termeni de piață poate afecta întregul portofoliu dacă traversează ceasul de gardă, fără a demonstra că întârzierea gărzii ar fi sigură.

**E212 · P0 · Persistența intenției după recuperare și al doilea incident în cursul lichidării.** [Program.cs L600–632](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L600-L632): recuperarea cotației elimină steagul currentlyUnknown și emite MARK, nu șterge intentul pending. Pentru close este cerută latura necesară actualizată după request și Quote complet; la fill pending este eliminat. [CoherentSuccessor.cs L130–149](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/CoherentSuccessor.cs#L130-L149) preempțiunea protectoare este distinctă, nu revocare economică pe baza reapariției unui preț.

Dovadă nouă de recuperare strict anterioară fill la P34862 Search și P34854 Calibrated, ambele LONG EURJPY, același incident de piață (23 oct. 2024 23:06:57.012 UTC). DirectCauses=[]; CompositeCauses=[COST_CONTRACT_ARGUMENT_REFUSED, COMMISSION_USD_FX_UNAVAILABLE, MINIMUM_COMMISSION_ASSET_FX_UNAVAILABLE, NATIVE_COST_USD_COMMISSION_ROUTE_UNKNOWN]. Cererea 1729724817012; ASK/BID direct cunoscute, latura de execuție BID observată la 1729724812392. MARK de revenire 1729724818732 (după 1.720 ms), floating complet cunoscut −1,080435418 / −0,864348335 EUR la volumele 5.000/4.000; equity este din nou cunoscută la ceasul 1729724820000 (pending=1). Totuși CLOSE_FILL la 1729724831366, adică după 12.634 ms de la prima observare a recuperării, motivul original neschimbat, NET −1,067699 / −0,854159 EUR. Nu avem tick-by-tick pentru a decide continuitatea recuperării în acest interval; nici condițiile complete P underwriting sau o reevaluare economică a menținerii. Cele două variante nu constituie două evenimente independente. Nu se propune anularea intentului.

**Analiza celor 18 ținte colaterale efective.** Am reconciliat fiecare REQUEST_CLOSE/CLOSE_FILL și fill-ul sursei cu rânduri exacte, nu doar cu durate. 13 s-au închis înaintea fill-ului sursei (17 ms–36,927 s înainte), 5 după (120 ms–55,187 s). Dintre cele 5:
- Search P31264: equity după fill sursă 293,254615 EUR, fill colateral 1,074 s ulterior la equity 293,263865 EUR.
- Search P34251: equity după fill sursă 276,177653 EUR, fill colateral 120 ms ulterior la equity 276,086640 EUR.
- EURUSD SHORT în Donor P20503, Search P20507, Calibrated P20507: același episod 14 octombrie 2024, cereri globale la 1728943320000; la 1728943349889 (29,889 s mai târziu) apar diagnostice noi HELD_OPERATION_SPECIFIC_SOURCE_AUTHORITY pentru ambele laturi expirate, latura necesară necunoscută; sursa inițială GBPUSD se lichidează 1728943359420, dar equity rămâne null din cauza noii poziții fără cotație. Cele trei fill-uri EURUSD vin la 1728943414607 (55,187 s după sursa GBPUSD, 94,607 s după cererea globală). Aici nu este corect să spunem că după fill sursă autoritatea comună s-a recuperat imediat. Rândurile explică tocmai cele trei diagnostice suplimentare din E112. Rămâne un singur episod de piață repetat în trei evaluări, nu dovadă de trei defecțiuni independente. 

Prin urmare 2 dintre cele 18 lichidări colaterale s-au executat după ce equity devenise din nou măsurabilă; în celelalte 3 post-fill nu era încă măsurabilă. Chiar în cele două cazuri equity cunoscută nu certifică RiskPeak/continuitatea limitei DD sau posibilitatea de revocare a unui ordin real. 13 pre-source fills au NET integral −5,953809 EUR, 5 post-source −1,645779 EUR; diferența de fill la cerere −0,060716 / −0,081766 EUR. Este atribuire de secvență, nu impact contrafactual.

**Remediere diagnostică prioritizată, numai la autorizarea OWNER.** Separă autoritatea pentru trade-side, conversie/cost, equity și peak global; notifică exact momentul primei necunoașteri, al recuperării și al decontării, dacă intenția este încă locală sau transmisă/modelată, și dovada stării de risc pentru întreg roster-ul. Conservă regula de fail-closed, stopul observat și secvența prioritară; eventualele politici de reevaluare sunt strict experimente offline cu dovadă completă de risc, nu anulări automate pe reînnoirea unui tick și nu operațiuni broker. Pentru stop/fill/riscul monetar, nu confunda un preț valid unilateral cu portofoliu sau execuție certificată. Prioritizează reconcilierea cu tick/coverage originale pentru a deosebi activitatea naturală de absența sursei, apoi separă întârzierile necesare validării execuției de indisponibilitatea artificială. Experimente preregistrate: expirare 1/2 laturi; întrerupere doar FX comision; revenire înainte/după minute; noi indisponibilități pe alte poziții; staleness asimetrică; reluare între ceas și fill. Teste de invariantă: zero quote viitor/stale acceptat ca actual, zero capital eliberat înainte de fill, zero P substituit cu observed peak, DD strict, revalidarea riscului și marjei, paritate Core–Replay–Cloud, zero bypass al protecției. Intervenția se infirmă dacă nu păstrează aceste proprietăți sau rezultatul net OOS nu se îmbunătățește. În lipsa datelor originale nu certificăm cauza fizică, evitabilitatea închiderilor ori câștigul economic al unei alte politici. Verdict economic UNDEMONSTRATED / NO-GO.

## Ediția 43 · E207–E209 · Lichidările globale: propagarea indisponibilității monetare, limitele atribuirii și reconcilierea fill-urilor

23 decembrie 2026. Continuare E204–E206, fără restart; audit al celor trei evaluări istorice anuale înghețate, nu nou backtest. Mandat OWNER neschimbat, fără modificare a codului/main, fără intervenții executive, fără ordine, LIVE/DEMO/Cloud sau workflow-uri native.

**E207 · P0 · Un singur motiv terminal maschează două mecanisme distincte.** [Program.cs L447–481](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L447-L481) calculează RiskPeak înaintea managementului orar și închide toate pozițiile dacă (E și P cunoscute și (DD eșantionat ≥30% sau P−E+ReservedRisk()≥.30P)) OR (NativeAnnualJointOpening și P necunoscut). Ambele ramuri produc PROJECTED_GLOBAL_HELD_PENDING_PROTECTION. [CoherentSuccessor.cs L114–118](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/CoherentSuccessor.cs#L114-L118) utilizează ModelRiskBudgetPeak cu continuitate superioară obligatorie în politica robustă cu reconciliere finanțare; [NativeFundedLedger.cs L649–668,706–710](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeFundedLedger.cs#L649-L710) întoarce null dacă equity finanțată sau dovada limitei superioare nu este disponibilă; dacă este cunoscută, baza este cel puțin max(ObservedPeak,E), plus floor-ul underwriting păstrat. Nu atribui ficțiuni de date lipsă. Telemetria [Program.cs L363–384](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L363-L384) scrie Peak=after.ObservedPeakEur, NU guardedPeak, și nu scrie ReservedRisk la ceasul respectiv. Raportarea existentă nu permite automat separarea motivelor economice de mecanismul fail-closed.

**Custodie.** [Arhivă imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Recuperate integral indexurile money (blob Donor 7c586e5189c097836264771d02568b6e7ee82ad3, Search 9013f0821037a78066b67be64228c015c36029f9, Calibrated 10625295ad580ce7bf3e0eb92517fec08774e950). Recitite 81 fragmente money relevante / 10.368 rânduri, fiecare cu SHA-256 și număr de rânduri conform indexului; pentru localizarea lor 65 fetch-uri selective noi (inclusiv fragmente de bisecție fără hit), reutilizare a fragmentelor istorice. Date de management: toate 21 fragmente verificate în ediții anterioare; patrimoniu complet 978 cicluri în trei evaluări (212/374/392), cu toate fragmentele terminale/partiale, conservat E191/E205. Selecție exhaustivă a motivului terminal, nu eșantion de conveniență: 113/113 cereri directe Action=CLOSE, nu preempțiuni cu OriginalProtectionReason, 113/113 REQUEST_CLOSE și CLOSE_FILL univoce, ID, volum, clock, terminal reason confirmate. 84 combinații portofoliu–ceas, fără dublarea snapshot-ului pentru cereri multiple. MARK anterior la același clock coincide în toate cazurile cu starea de equity/cash/peak/roster/funding/DD la cereri. Toate fill-urile sunt strict ulterioare cererilor. Datele native reproducibile, fără interpretare contrafactuală.

| Indicator | Donor | Search | Calibrated | Total |
|---|---:|---:|---:|---:|
| Cicluri terminale cu motivul global | 4 | 38 | 71 | 113 |
| Ceasuri distincte per evaluare | 2 | 27 | 55 | 84 |
| NET integral al cohortelor (€) | −2,621370 | −66,912882 | −110,061450 | −179,595702 |
| Cicluri cu NET pozitiv | 0 | 7 | 4 | 11 |
| Cicluri cu reducere parțială anterioară | 0 | 2 | 1 | 3 |
| Ceasuri cu equity necunoscută | 2 | 10 | 3 | 15 |
| Cereri directe globale la equity necunoscută | 4 | 11 | 3 | 18 |
| NET integral al acestor cicluri (€) | −2,621370 | −3,658231 | −1,319987 | −7,599588 |
| Cereri directe globale la equity cunoscută | 0 | 27 | 68 | 95 |
| Ceasuri la equity cunoscută | 0 | 17 | 52 | 69 |

**Propagarea verificată a indisponibilității unui operand.** În toate cele 15 ceasuri cu equity necunoscută, funding authority declarată cunoscută; exact o poziție HELD are FloatingLiquidationEur=null și este deja sub cerere de închidere CURRENT_MONETARY_SOURCE_UNKNOWN, cerută cu 1,507–26,058 secunde înainte de ceasul de gardă. Cele 15 identități (8 GBPUSD, 6 EURUSD, 1 SpotBrent, numărate per evaluare, nu fenomen de piață independent) au fill terminal confirmat după ceas sub motivul monetar inițial. Celelalte 18 poziții (4/11/3) au fiecare FloatingLiquidationEur cunoscută, dar garda globală cere lichidarea lor, nu doar a poziției fără operand. Trei dintre cele 18 au floating pozitiv la cerere. Toate 15 MARK au Pending=1; nu au cereri de protecție noi pentru ID deja pending. La 69 ceasuri equity cunoscută toate pozițiile HELD au evaluare cunoscută și sunt cuprinse în cererile globale; MARK Pending=0. Max DD eșantionat consemnat la aceste cereri a fost 13,4963% / 27,3417% / 27,0822%, sub 30%; aceasta nu este certificare a DD continuu al portofoliului. Niciunul dintre cele 84 ceasuri nu este At%Hour==15000; observatorul rezidual E204 nu descrie starea exactă a acestor declanșări.

**Concluzie de mecanism, nu propunere de anulare a protecției.** În cele 15 ceasuri, ramura numerică (E cunoscută) nu putea fi evaluată; existența cererii globale și operandul necunoscut confirmă ramura fail-closed. O singură poziție rămasă în book până la fill poate face indisponibilă autoritatea comună pentru toate. Nu este dovadă că piața era sigură, că lipsa sursei era artificială sau că păstrarea celorlalte poziții ar fi adus profit. Reproducerea nu justifică relaxarea gărzii DD ori recunoașterea unei equity din cotații vechi. Atribuirea sursei defectului (latență, lipsă reală de quote, staleness, calendar, conversie, captură/replay) rămâne distinctă de această propagare demonstrată.

**E208 · P0 · Atribuirea numerică conservatoare a presiunii de risc.** Notăm cu E equity lichidabilă, C cash, F suma floating după costul de ieșire; E=C+F (confirmat la toate 69 ceasuri cu E cunoscută). Riscul legacy R este suma volumului rămas × RiskPerUnit memorat plus pending opening ([Program.cs L389–392](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L389-L392)); la succesor RiskPerUnit=max(vechi,nou) ([L530–531](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L530-L531)). Pentru toate identitățile HELD verificate, definește R_floor=Σ(units_remaining/units_initial × InitialRiskEur) și P_floor=max(ObservedPeak,E). Dacă P efectiv este cunoscut, R ≥ R_floor, P ≥ P_floor; excesul gărzii este .70P−E+R, monoton în P și R. Un exces inferior nenegativ confirmă condiția numerică **dacă P este cunoscut**, nu confirmă disponibilitatea lui. Un exces inferior negativ nu infirmă condiția reală.

Dintre 69 ceasuri cu E cunoscută, exact 1 (Search ANNUAL_PATH_SEARCH-P55031, 2024-11-06 UTC, epoch 1730852520000, fișier ANNUAL_PATH_SEARCH-money-00427.json, MARK ordinal zero-based 47) are exces inferior +0,250416 EUR: E=240,414575, C=245,054414, F=−4,639838, ObservedPeak=321,185428, R_floor=15,835192 EUR. Slack condiție fără rezervă, E−.70P_floor=15,584776 EUR. DD eșantionat=24,8155%. NET al ciclului −4,676468 EUR. 68 ceasuri (16 Search/52 Calibrated, 94 cicluri, NET −167,319646 EUR) au exces inferior negativ; intervale Search [−12,958138; −0,008857], Calibrated [−10,398355; −2,161267] EUR. Min slack fără rezervă 9,654212 Search (subset unresolved) și 9,741408 Calibrated. Nu știm cât a fost P efectiv/upper și R efectiv (ori dacă P era null) la aceste ceasuri; prin urmare nu repartizăm cele 95 închideri equity-cunoscută între risc proiectat și autoritate lipsă. Nici măcar cazul cu limita inferioară suficientă nu deosebește ramura fail-closed de ramura numerică fără P real. 

**Riscul de suprapunere conceptuală, nu economie probată:** P−E=(P−C)−F include deja floating curent, iar R legacy poate conține risc raportat la intrare și costuri deja reflectate. Într-un model bazat pe aceeași lichidare, dacă F_i este componenta lichidabilă curentă și A_i componenta adversă evaluată în aceleași unități/costuri/monedă/clock, riscul suplimentar conservator se construiește din max(0,F_i−A_i) și pending compatibile; include costurile/riscurile incrementale neacoperite și dovada coerenței scenariilor. Nu se extrage mecanic |F| din R și nu se eliberează capital doar pentru că stopul s-a apropiat. E204 a demonstrat blocajul temporal al observatorului existent; niciunul dintre ceasurile de gardă nu are evaluare reziduală sincronă. Faptul că rezerva e conservatoare nu demonstrează că e excesivă sau că limitele alternative sunt certificate. Rămâne necesară reconstituirea P, R, termen/stop, risc incremental de gap, funding, pending și starea autorității.

**E209 · P1 · Pierderea era deja prezentă la cererea de lichidare; diferența de fill este mult mai mică.** Toate 113 poziții au FloatingLiquidationEur individual cunoscută în REQUEST_CLOSE, chiar și când equity comună era necunoscută. Terminal CashDelta și floating se referă la același volum rămas, cost de ieșire inclus, comision de intrare postat anterior; 113/113 lanțuri de rânduri între cerere și fill în fragmente contigue, fără eveniment de finanțare aferent ID între cerere și fill; finanțare semnată totală zero în fiecare ciclu. Definim Δ_exec=CashDelta CLOSE_FILL−FloatingLiquidationEur la REQUEST_CLOSE. Acesta măsoară diferența de monetizare la fill față de mark lichidabil, nu slippage pură, nu cost total al protecției, nu diferența față de HOLD și nu contrafactual.

| Indicator (€) | Donor | Search | Calibrated | Total |
|---|---:|---:|---:|---:|
| Floating lichidabil individual la cerere | −2,536470 | −64,916096 | −103,917471 | −171,370038 |
| CashDelta la fill terminal | −2,540800 | −65,000257 | −104,250256 | −171,791313 |
| Δ_exec | −0,004330 | −0,084161 | −0,332784 | −0,421275 |
| Cicluri cu Δ_exec pozitiv | 1 | 19 | 22 | 42 |
| Cicluri cu Δ_exec negativ | 3 | 19 | 49 | 71 |
| Latență mediană cerere–fill (ms) | 1373 | 307,5 | 375 | — |
| Latență maximă (ms) | 94607 | 94607 | 94607 | 94607 |

102 floating individual negative, 11 pozitive, zero nuluri. Restul componentelor ciclului, NET integral minus CashDelta terminal, însumează −7,804390 EUR (intrări/fragmente parțiale deja monetizate). NET integral echivalent la mark-ul cererii calculat aritmetic = −179,174428 EUR; diferența ulterioară până la NET istoric = −0,421275 EUR, aprox. 0,235% din magnitudinea NET a acestei cohorte. Nu înseamnă că pierderea s-ar fi menținut sau recuperat dacă strategia ar fi ținut pozițiile; nu adunăm cohortele ca un portofoliu monetar unic și nu considerăm −179,60 EUR un cost incremental de politică. Nu derivăm avantaj economic pentru o nouă politică din aceste rezultate.

**Ordine de remediere/falsificare, pentru decizia OWNER.** 1) Distinge în telemetrie (și teste) PEAK_AUTHORITY_UNAVAILABLE, DD_ALREADY_BREACHED, PROJECTED_ADDITIONAL_LOSS_LIMIT; păstrează garda strictă și aceeași prioritate execuțională. Loghează la fiecare declanșare P efectiv/null, cauza indisponibilității, E, C, R real pe held/pending, starea sursei, stop/autoritate temporală, costurile/rezervele și roster-ul ordonat, inclusiv intenții preexistente. 2) Reconciliază fiecare incident missing-source cu tick/quote, latență, de ce lipsa monetară apare înaintea fill-ului, distinge date istorice de mecanism nativ Cloud. Falsificare explicită: dacă o valoare monetară valabilă a fost disponibilă la același ceas și respinsă eronat, remediază cauza, nu protecția; dacă indisponibilitatea este reală, păstrează fail-closed. 3) Abia după repararea blocajului E204/E205, compară riscul legacy cu anvelopa incrementală pe același clock și roster, fără a înlocui P conservator cu observed peak, fără decrement arbitrar al rezervei; scenarii adverse multi-asset, marjă, funding, gap, execuție și semantica strictă DD sub 30%. 4) Numai la autorizare OWNER, evaluări native pereche cu aceeași identitate de date, costuri/contracte, capital unic, fără reset, fără ordine reale, fără schimbări de frecvență artificiale. Raportează toate respingerile, net, H21, continuu/necunoscut, riscuri colaterale și out-of-sample; infirmă ipoteza dacă nu se reproduce, dacă beneficiul dispare după costuri sau dacă protecția devine nedemonstrată. Valoare informațională ridicată pentru diagnostic, nu promisiune de profit. Calificare rămâne UNDEMONSTRATED / NO-GO.

## Ediția 42 · E204–E206 · Blocajul diagnosticului de risc rezidual și continuitatea geometrică după REDUCE

23 decembrie 2026. Continuare E201–E203; auditor independent, mandat OWNER neschimbat. Nicio nouă rulare nativă, nicio modificare de cod ori main, nicio activare LIVE/DEMO, nicio intervenție asupra echipei executive. Analiza privește exclusiv evaluarea istorică înghețată; nu este certificare de calificare.

**E204 · P0 · Condiția temporală care anulează diagnosticul riscului rezidual în ceasul economic relevant.** În [Program.cs L475–492](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L475-L492), RecordResidualStress este apelat înainte de garda de portofoliu și înainte de construirea prognozei succesoare/management la ceasul orar. [JointPathOpportunity.cs L193–224](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L193-L224) înregistrează numai la At%Hour==15000 și PathMode>0; pentru fiecare poziție, calculează CurrentLiquidationEur și StressLiquidationEur numai dacă h.Source.End>at (strict). În [NativeJointPathOpportunity.cs L199–219](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeJointPathOpportunity.cs#L199-L219), estimatorul returnează null dacă oricare operand necesar este necunoscut, sau equity/peak nevalid. Toate 766 ciclurile complete Search/Calibrated recuperate (374/392) au H=1. La primul ceas de reevaluare după intrare se împlinește exact End; h.Source.End>at este fals înaintea aplicării succesorului. La un ceas ulterior, dacă sursa anterioară a fost reînnoită pe un H=1, End este din nou exact acest ceas; dacă nu a fost reînnoită, este deja expirat. Acesta este un blocaj de ordonare/autoritate temporală, nu o eroare în formula max(0,current−adverse) a estimatorului și nu implică o relaxare a riscului real.

**Custodie și probă nouă.** [Arhiva imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Indexuri Search cd2f505e1ba5f80c0b621729882ac6ccfe864d3c, Calibrated a5955650676808c5f05bb16e7b3e6b88e42c5255, aceleași ca E194. Din 40 de ținte PathMode E201, 20 rămân deschise la primul termen; P41879 mai traversează un ceas orar. Folosesc intervalele de ceas deja autentificate E194 pentru căutare selectivă. Am recitit 23 fragmente admissions (9 Search, 14 Calibrated; 2.944 rânduri), fiecare cu SHA-256 și număr de rânduri conforme indexului. Am păstrat toate cele 75 înregistrări SHADOW_JOINT_RESIDUAL_STRESS din aceste fragmente, cu valoarea numerică exactă, fișier sursă, digest și ordinal zero-based. Nu este inventarul integral al observatorului anual. Pentru fiecare dintre cele 21 poziție–ceas ale cohortelor selectate există exact un snapshot recuperat în care ID este efectiv HELD.

| Probe native ale observatorului | Search | Calibrated | Total |
|---|---:|---:|---:|
| Snapshots selectate | 18 | 57 | 75 |
| Cu cel puțin o poziție HELD | 12 | 20 | 32 |
| Fără poziții și fără pending | 6 | 37 | 43 |
| Cu Equity și Peak cunoscute și HELD | 12 | 20 | 32 |
| Apariții HELD | 13 | 21 | 34 |
| Identități HELD distincte | 12 | 19 | 31 |
| CurrentLiquidationEur și StressLiquidationEur cunoscute cu HELD | 0 | 0 | 0 |
| Residual calculat cu HELD | 0 | 0 | 0 |
| Residual calculat fără HELD/pending | 6 | 37 | 43 |

Toate 34 apariții HELD se reconciliază cu simbol, volum rămas pozitiv, ciclul original H=1, OpenedAt<=At<ClosedAt, termenul inițial <=At. Toate cele 21 observații ale țintelor E201 au CurrentLiquidationEur=null, StressLiquidationEur=null, Residual=null. În toate 43 observații fără expunere, estimatorul are HeldLoss=0, PendingLoss=0 și headroom/strictness reproduce exact formula față de peak/equity la 1e−21. Nu există pending în niciuna dintre aceste 75 observații. Equity cunoscută nu certifică separat disponibilitatea fiecărei cotații/finanțării, însă expirarea la ceas este o condiție suficientă pentru a împiedica calculul, indiferent de acei operanzi. Nu atribui nulurile numai lipsei datelor. Nicio probă utilă de stress cu HELD în subset; prin urmare, nu consider 43 rezultate pe portofolii goale drept validare economică a riscului rezidual. Toate rândurile declară ModeledStressOnly=true, CapitalReleased=0, AdmissionAuthorityChanged=false. Fapt critic: observatorul nu a schimbat efectiv protecția istorică.

**Rezerva istorică persistentă.** [Program.cs L389–392](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L389-L392) însumează unitățile rămase × RiskPerUnit memorat plus pending opening. La reînnoire fără cerere pending, [L530–531](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L530-L531) ratchetează stopul (mai apropiat pe sensul protector), dar păstrează max(RiskPerUnit vechi, RiskPerUnit nou), deci riscul **pe unitate** nu scade pe ciclul gestionat. Rezerva totală poate scădea prin volum lichidat confirmat, nu prin apropierea stopului. Nu echivalez această regulă cu un defect demonstrat de siguranță; este conservatoare. În 34 apariții, rezerva curentă >= riscul inițial proporțional cu volumul rămas; în 3 apariții (2 poziții) strict mai mare: Calibrated P24412 la două ceasuri, 7,791584→8,511203 EUR (+9,235846%), respectiv P46558 8,965803→10,630198 EUR (+18,563818%). P41879 după reducerea 3.000→2.000: 25,520564→17,013709 EUR exact proporțional cu unitățile. Nu dispun de stopul fizic exact la fiecare ceas și de valoarea stresată, deci nu calculez/pretind capital recuperabil. Din slack-ul legacy .30P−(P−E)−LegacyReservedRisk, toate 32 snapshots HELD au slack pozitiv, minim 1,542825 EUR, utilizare maximă de 91,051891% a capacității rămase la ceas; observația se leagă de constrângerea demonstrată E202, dar nu stabilește ce economie ar rezulta dintr-o rezervă alternativă.

**E205 · P0 · Autoritatea geometrică a reziduului nu este reînnoită la fill-ul REDUCE.** Din [JointCycleCapital.cs L459–469](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L459-L469), RemainingForUnits evaluează un successor next cu stop ratchetat pentru PathMode, volum rezidual și costuri/finanțare recalculate. [L494–522](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L494-L522) folosește valoarea acestei surse succesoare ca RetainedLowerEur pentru comparația HOLD+alternativa deja finanțabilă vs REDUCE/CLOSE+alternativă. Dar [Program.cs L404–423](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L404-L423) în Close păstrează în intent Source existent, iar succesorul este consemnat ca PublicOffer în management, nu instalat în Source al reziduului. [L530–532](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L530-L532) blochează reînnoirea atunci când există pending; [L624–632](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L624-L632) aplică fill-ul, elimină pending și numără partialFills, dar nu actualizează Source la reziduu. La fiecare tick [L704–714](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L704-L714) verifică stop/target din h.Source, fără gate Source.End pentru ținta poziției deținute. Expirarea explicită [L425–433](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L425-L433) privește numai intentul de deschidere; nu este time-exit universal. Prin urmare, REDUCE poate fi ales pe economia succesorului, iar reziduul este gestionat efectiv cu geometria veche până la următorul ceas posibil de reînnoire, cu protecțiile în continuare active. Aceasta este discrepanță de autoritate/politică, nu inexistență a managementului sau a protecției.

**Confirmare exhaustivă pentru reducerile din cele trei evaluări istorice.** Din patrimoniul complet E107/E186: 978 cicluri (212/374/392), 35 fill-uri parțiale în 34 poziții (10/15/10), toate cererile REDUCE din 21 fragmente management deja verificate. Reconciliere exactă: fiecare cerere are ID, volum, succesor cu același H=1, simbol și sens, At al succesorului egal cu ceasul cererii și End=At+1h; cererea este la/după expirarea inițială; toate fill-urile sunt strict ulterioare cererii și anterioare închiderii terminale. Suma fragmentelor pe ciclu coincide cu volumul și NET al ciclului; toate 35 fill-urile parțiale au fost asociate univoc cu cele 35 cereri. Niciun fill parțial nu coincide exact cu minutul de reînnoire. Calculez intervalul minim de reziduu fără succesor aplicat de la fill parțial până la min(următorul ceas orar posibil, fill terminal); evenimente după acest ceas nu sunt clasificate automat drept neretelemetrate. Rezultatul este o măsură temporală a expunerii reziduale, nu o recomandare de închidere după H.

| Indicator | Donor | Search | Calibrated | Total |
|---|---:|---:|---:|---:|
| REDUCE request/fill | 10 | 15 | 10 | 35 |
| Închideri terminale înainte de orice nou ceas posibil | 3 | 4 | 6 | 13 |
| Dintre acestea motivate TARGET al sursei vechi | 3 | 4 | 5 | 12 |
| Sumă minute-poziție reziduale înainte de nou ceas | 443,592633 | 756,310150 | 426,642083 | 1626,544867 |
| Mediană minute/episod | 59,944400 | 59,984133 | 49,991400 | 59,967517 |

Toate 35 au interval strict pozitiv (min 0,506900; max 59,999433 minute). În 13 cazuri reziduul a fost lichidat complet fără a exista ocazia de reînnoire; 12 au motiv FORECAST_MONETARY_TARGET_REACHED (ținta veche), unul CURRENT_MONETARY_SOURCE_UNKNOWN (închidere protectoare). Suma 1.626,544867 reprezintă minute-poziție, nu timp calendaristic exclusiv al capitalului comun; cohortele alternative se suprapun. În 24/35 RiskPerUnit din succesorul public este mai mic decât riscul inițial pe unitate; în 11 este mai mare. Acest operand de ofertă este estimat la minim contractual, nu recalculat pentru unitățile rămase, deci nu-l substitui rezervei și nu pretind eliberare monetară. Constatarea este de continuitate a autorității, nu verdict că noua țintă ar fi fost mai profitabilă decât cea veche.

**E206 · P0 · Recuperarea economiei reziduului, nu doar a NET terminal al fragmentului.** Pentru toate 13 reziduuri închise înainte de următorul ceas, am găsit în fragmentele money autentificate E191 (intervalele sunt contigue la nivel de fișiere-index) REQUEST_CLOSE, CLOSE_FILL parțial și CLOSE_FILL terminal, aceleași ID, ceasuri și unități. Verificat FundingAuthorityKnown, lipsa oricărei finanțări în intervalul post-fill, SignedFinancingEur zero; marca reziduului după fill este exact aceeași cu E188, iar după terminal poziția dispare. Selectez strict câștigătorul management JOINT_HOLD_REDUCE_CLOSE_COMPARISON (valoarea combinată > HOLD+alternativă disponibilă, release/retained/CompetingSource identice cererii). RetainedLowerEur>0 pentru toate. Măsor I_res=CashDelta terminal+cash-delta finanțări post-fill−FloatingLiquidationEur rămas la fill-ul parțial. Măsor separat I_exec=CashDelta fill parțial+FloatingLiquidationEur rămas−FloatingLiquidationEur total la cerere și I_source=I_exec+I_res. Reconciliere exactă cu cash-delta și marca la cerere; nu confund NET al fragmentului care include partea de costuri de intrare și rezultate istorice cu valoarea incrementală la ceasul deciziei.

| Valori EUR în 13 cazuri | Donor 3 | Search 4 | Calibrated 6 | Total |
|---|---:|---:|---:|---:|
| Estimare RetainedLowerEur a succesorului la cerere | +2,290524 | +2,061920 | +2,880124 | +7,232569 |
| Increment rezidual efectiv după fill parțial | +2,943838 | +6,354727 | +7,634992 | +16,933556 |
| Schimbare monetară la execuție parțială | −0,125766 | −0,030272 | −0,030050 | −0,186088 |
| Increment sursă total de la cerere | +2,818072 | +6,324455 | +7,604942 | +16,747469 |
| Reziduu cu increment post-fill negativ | 0 | 0 | 1 | 1 |
| Reziduu cu increment sub RetainedLowerEur | 2 | 1 | 2 | 5 |

În cele 12 închise la ținta veche, I_res total +17,007448 EUR, toate pozitive; în 4/12 sub scorul estimat al succesorului, în celelalte peste sau egal. Singurul caz negativ: Calibrated P25039, protecție sursă monetară necunoscută, I_res −0,073891 EUR vs scor +0,035281 EUR. Cele 13 includ două cazuri Search/Calibrated cu aceleași trasee monetare și nu sunt observații independente. Compararea I_res la fill parțial cu RetainedLowerEur calculat la cerere este descriptivă (ceasuri, politici și etichetă diferite), NU măsură exactă a erorii succesorului și NU contrafactual pentru activarea sa. Selecția retrospectivă pe terminal înainte de ceas și închiderea la TP poate favoriza câștigurile; nu extrapolez la celelalte 22 sau la întregul portofoliu. Rezultatul contrazice o concluzie simplistă că geometria veche a produs exclusiv pierderi. Defectul structural rămâne: politica estimată și politica executată nu coincid, iar efectul causal al remedierii este nedemonstrat.

**Remediere prioritară propusă, neimplementată.** (1) Calculă stress de poziție pe aceeași bază de equity și cu autoritate validă: pre-decizie pe durata reziduală reală până la o stare următoare, chiar la expirare dacă observarea/funding sunt disponibile, și post-decizie separat pe succesorul candidat respectiv confirmat. Un snapshot cu sursă expirată și fără autoritate de finanțare rămâne explicit UNKNOWN, nu generează headroom. Persistă cauza nulă (AUTHORITY_EXPIRED vs quote/FX/funding/peak, nu doar null), stop/rezervă, gap, unități și marja; reconciliere pe același ceas și identitate. Verifică estimatorul cu portofoliu HELD și pending, cozi/gap simultane, necunoscute; observatorul rămâne fără autoritate de eliberare până la validare. (2) Intent REDUCE trebuie să păstreze un successor/propunere de management pentru reziduu, cu ID poziție, volum rămas, epoch, origine/maturitate, expirare și țintă/trigger/rezervă; fără actualizare anticipată a capitalului. După fill parțial confirmat, recalculează eligibilitatea managementului pentru volumul rămas la cotația autentică, reconciliază costuri/finanțare, păstrează stopul protector monotonic; dacă succesorul nu mai este valid, o decizie explicită de management conservator, fără a interpreta păstrarea țintei expirate drept validarea succesorului. Nu impune time-exit universal. (3) Adecvarea rezervei trebuie demonstrată separat de geometria targetului: comparați legacy (max per unit) cu stress rezidual cauzal calculat la aceeași stare + buffer de incertitudine/gap și risc pending, fără comprimarea protecțiilor, fără credit implicit la capacitate. (4) Test nativ preînregistrat pereche: baseline, observator rezidual cu ceasuri reparate (fără schimbare decizii), succesor instalat numai după revalidare fill și, ulterior, candidat stress bazat pe equity în shadow. Verifică paritatea exactă, evenimente REDUCE/terminal, target vechi/nou, execuție, capital blocat sau eliberat, DD <30%, HARD21, NET, 12 luni consecutive și validare independentă. Falsificare: remedierea temporală nu produce observabilitate cu HELD, sau revalidarea succesorului nu îmbunătățește predicția congruentă/rezultatul economic nativ; nu tratez +16,933556 EUR realizat pe politica veche ca argument pentru eliminarea acesteia fără control. Nicio nouă rulare autorizată sau efectuată aici. UNDEMONSTRATED / NO-GO.

Următoarea prioritate E207: efectul omisiunii revalidării succesive și al contorizării riscului în deciziile de protecție globală proiectată; separarea deficitului equity deja realizat/nerealizat de pierderea suplimentară la stres, inventar al motivelor protecției și al secvențelor reale. Nu se relaxează nicio protecție.

## Ediția 41 · E201–E203 · Identificarea payoff-ului fizic al țintei, utilizarea capacității și incompatibilitatea corecției cu suportul

23 decembrie 2026. Continuare E194–E200, mandat OWNER neschimbat, auditor independent. Nicio nouă rulare nativă, nicio modificare de cod ori main, nicio activare LIVE/DEMO, nicio intervenție asupra echipei executive. Analiza privește probele istorice înghețate, nu recomandă tranzacții reale.

**E201 · P0 · Recuperarea exactă a payoff-ului NET modelat la ținta inițială, nu a prețului acesteia.** În [NativeJointPathOpportunity.cs L36–65](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeJointPathOpportunity.cs#L36-L65), toate ieșirile marcate TARGET folosesc același preț de țintă corectat pe partea de cotație. În [JointPathOpportunity.cs L88–118](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L88-L118), pentru poziția nouă, prețul de intrare, costurile proiectate la acel preț de ieșire și finanțarea debit (min(0,funding)) sunt comune tuturor ieșirilor TARGET; ținta poate fi atinsă în model numai dacă acel NET este pozitiv. [L149–185](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L149-L185) adaugă aceeași C fiecărui scenariu.

Metodă de identificare, fără prețuri lipsă inventate: la fill folosesc vectorii ScenarioNetEur și ScenarioWeights din E194, scad C raportată, apoi grupez valoarea brută de corecție (dar NET de costuri) exact la precizia decimală a datelor. Dacă K este TargetScenarios, fiecare dintre cele K ieșiri TARGET are același NET pozitiv T. Pentru fiecare dintre cele 13 Search și 27 Calibrated există exact o valoare pozitivă cu multiplicitate >=K; în toate 40 multiplicitatea este chiar K. Aceste identități determină univoc T și subsetul de scenarii TARGET fără a avea nevoie de ordinul intrabar sau de o aproximare prin scor. Numerele de scenarii stop+target+terminal se reconciliază; suma mediilor reconstruite concordă cu mediile de fill la 1e−22; risk la fill concordă cu InitialRiskEur la 1e−22. În toate 40 T este maximul distribuției NET NECORECTATE. Nu există acest tip de telemetrie PathMode pentru cele două Donor și nu presupun rezultatul lor. Politici alternative pot conține observații suprapuse, nu sunt 40 unități independente. În urma reînnoirii, managementului sau diferențelor de execuție, NET realizat poate depăși T al intrării inițiale (3/40 o fac); T nu este limită universală a unui ciclu gestionat complet.

| Indicator la fill, toate 40 | Search (13) | Calibrated (27) | Total |
|---|---:|---:|---:|
| Suma riscurilor inițiale EUR | 226,729487 | 361,734401 | 588,463888 |
| Suma T EUR | 33,338573 | 50,330852 | 83,669425 |
| Suma T / suma R | 0,147041R | 0,139138R | 0,142183R |
| Mediană T/R | 0,143558 | 0,108099 | 0,121043 |
| Min–max T/R | 0,068491–0,226454 | 0,003264–0,330103 | 0,003264–0,330103 |
| T/R sub 0,10 | 4 | 13 | 17 |
| T/R sub 0,25 | 13 | 25 | 38 |
| T/R sub 0,50 | 13 | 27 | 40 |
| Masa TARGET medie per poziție | 27,058832% | 35,237416% | 32,579376% |
| Contribuție ponderată TARGET EUR | +8,776626 | +15,009603 | +23,786229 |
| Contribuție ponderată non-TARGET EUR | −1,122287 | −5,949695 | −7,071982 |
| Suma mediilor fără C EUR | +7,654339 | +9,059908 | +16,714247 |

La cele 12 Search cu volum identic de-a lungul realocării, T/R ponderat =0,139558, T total 28,510386 EUR și contribuție non-TARGET −1,412867 EUR; concluzia nu derivă din singura țintă redimensionată (care a avut NET final pozitiv). 36/40 au contribuția medie necondiționată a non-TARGET negativă; suma contribuțiilor non-TARGET negative −18,164766 EUR, pozitive +11,092784 EUR. Non-TARGET include atât terminal cât și stop; nu atribui aceste sume exclusiv stopurilor. Cu C, media totală devine +21,731699 EUR; NET autentic +2,869158 EUR și marca/NET la termen +1,393476 EUR. Nu compar suma mediilor cu un profit garantat.

Rezultat nou față de E193/E195: acest raport este chiar câștigul NET al barierei simulate / riscul monetar inițial rezervat, nu LowerMeanEur/R. Confirmă asimetria geometrică monetară pe acest eșantion: 40/40 au T<0,34R. Nu dovedește că stopul fizic trebuie apropiat sau că rezerva e excesivă. R include costuri și debit proiectat și poate fi maximul dintre rezervarea cererii și riscul la fill ([Program.cs L643–651](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L643-L651)). [RobustDistribution.cs L136–156](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L136-L156) compune distanța structurală din scala curentă și două medii zilnice de cuantile empirice de ordin 90%, apoi StopGeometry adaugă componenta de gap ([Program.cs L108–143](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L108-L143)); în E108 a fost deja identificată posibilitatea ca maximul istoric persistent să domine R. [JointChoice L140–202](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L140-L202) fixează aceeași geometrie stop/rezervă pentru toate alternativele de TP, caută volume și ținte observate, apoi [L224–227](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L224-L227) maximizează scorul log inferior local. Nu este demonstrație a optimului economic comun și nu avem contribuția structurală/gap în EUR per poziție. Diagnosticul T/R nu este raportul exact al distanțelor în pips sau probabilitatea de pierdere integrală a R.

**E202 · P0 · Capitalul ocupat și capacitatea limitantă la fill.** Reconciliere în toate 42, inclusiv Donor, cu gate-urile autentice și ciclurile complete. R0=OwnPreviouslyReservedRiskEur, R=NewRiskEur, O_R=HeldAndPendingRiskEur−R0, M=CurrentIntentMarginEur, O_M=OtherPendingMarginEur. Cu E=EquityEur, P=UnderwritingPeakEur și F=FreeMarginEur, plafoanele monetare individuale condiționate de starea reală la fill sunt I=.10E, G=.30P−(P−E)−O_R, M_cap=.70F−O_M. [Program.cs L650–692](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L650-L692) și [L803–804](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L803-L804). G și M_cap sunt limite stricte la fill; la alegerea volumului există buffer .299, nu confund cele două ceasuri. P−E+O_R+R reprodus față de GlobalProjectedRiskEur și O_M+M față de PendingRequiredMarginEur la 1e−21. În toate 42: R<=I, R<G, M<M_cap, gate trecut. R a crescut la 20/42 de la cerere la fill, diferență cumulată +0,605008 EUR, maxim relativ +0,585737%; prin urmare, asimetria T/R observată nu este rezultatul exclusiv al acestei creșteri mici ulterioare rezervării.

| Indicator descriptiv la fill | Donor 2 | Search 13 | Calibrated 27 | Total 42 |
|---|---:|---:|---:|---:|
| Limită cu utilizare relativă maximă: individuală | 1 | 3 | 3 | 7 |
| Limită cu utilizare relativă maximă: globală | 0 | 8 | 22 | 30 |
| Limită cu utilizare relativă maximă: marjă | 1 | 2 | 2 | 5 |
| Cel puțin o limită utilizată >=90% | 0 | 3 | 12 | 15 |
| Mediană R/G | 33,620547% | 69,031820% | 82,061641% | 78,448754% |
| Mediană M/M_cap | 79,679869% | 34,977341% | 39,104971% | 39,146630% |

Raportul maxim dintre R/I, R/G, M/M_cap indică limita monetară relativ mai apropiată la volumul efectiv, NU certifică volumul maxim optim sau următorul pas discret legal (risc/costuri pot fi neliniare). În 30/42 limita globală este cea mai apropiată; 15/42 au cel puțin o utilizare >=90%. În Calibrated 22/27 sunt mai aproape de limita globală decât de individuală sau marjă. Acest fapt conectează numitorul R de capacitatea de a valorifica oportunități concurente; nu dovedește că reducerea rezervei ar îmbunătăți NET sau că o altă oportunitate concretă ar fi fost profitabilă. Nu însumez riscurile succesive ca expunere simultană.

Timp: pentru fiecare țintă calculez h0=(AuthorityEnd−fill)/3600000 și hact=(ClosedAt−OpenedAt)/3600000. Suma M×h0 și R×h0 este proxy de ocupare pentru orizontul inițial; M×hact și R×hact folosesc **constant valorile inițiale** și NU sunt integrala efectivă a marjei/riscului (reduceri, reevaluări și poziții suprapuse). 21/42 depășesc termenul inițial, inclusiv depășiri minuscule. Suma M×h0 vs proxy M×hact: 280,787101→317,433008 Donor, 972,791952→927,847951 Search, 1558,442142→1043,626450 Calibrated EUR·h. Suma scorurilor/Σ(M×h0): 0,009458 / 0,005406 / 0,006434 EUR per EUR de marjă-oră; NET autentic/Σ(M×hact) proxy: 0,005750 / 0,000517 / 0,002289. Nu anualizez aceste valori, nu pretind randament pe capitalul total sau cost incremental al capitalului. Pentru economie autentică trebuie integrală exactă a rezervelor și marjelor pe timp și comparație pereche la disponibilitate comună.

**E203 · P0 · Caz-limită probatoriu: corecția depășește chiar suportul economic al intrării.** În două din cele șase admiteri dependente C>T. În una, P54472 EURJPY, chiar media corectată și scorul inferior sunt mai mari decât maximul tuturor celor 429 payoff-uri necorectate. Reconstituire la fill, 1.000 unități, orizont rămas 0,999779h, 391 TARGET, 38 TERMINAL, zero STOP:

| Operand | Valoare |
|---|---:|
| Riscul rezervat | 16,331721 EUR |
| Marja aferentă | 33,335000 EUR |
| Utilizare a capacității globale G | 92,719664% |
| T = maxim NET al distribuției fără C | +0,053312 EUR (0,003264R) |
| Masa ponderată TARGET | 92,494824% |
| Media condiționată a celorlalte scenarii | −1,466803 EUR |
| Contribuție TARGET la medie | +0,049311 EUR |
| Contribuție non-TARGET la medie | −0,110086 EUR |
| Media fără C | −0,060775 EUR |
| Minimul modelat fără C | −5,150351 EUR |
| C | +0,171890 EUR (3,224210×T) |
| Media corectată | +0,111116 EUR |
| Scor inferior corectat | +0,085740 EUR (1,608251×T) |
| NET autentic | +0,047708 EUR |
| Costuri efective | 0,088095 EUR |

Ponderea TARGET=92,495% nu este suficientă pentru media pozitivă, deoarece pierderea condiționată a celorlalte scenarii este mare. Identitate matematică (nu ghid de poziționare a TP): dacă p este masa TARGET, T câștigul NET la țintă și L>0 este minus media condiționată non-TARGET, atunci E[NET]=pT−(1−p)L; p_BE=L/(L+T), T_BE=(1−p)L/p. P54472 are p_BE=96,492871% și T_BE=0,119019 EUR pentru ceilalți operanzi fixați. Modificarea reală a țintei schimbă p și restul distribuției, deci T_BE nu este o nouă țintă recomandată. La 5/40, toate Calibrated dependente de C, masa TARGET nu trece break-even-ul algebric al distribuției necorectate. A șasea dependentă trece media, dar nu ambele limite inferioare. Cele șase: suma T 6,971697 EUR, suma R 86,636065 EUR, T/R ponderat 0,080471, NET terminal −1,447681 EUR. P54472 este totuși câștigător mic, confirmat la închiderea FORECAST_MONETARY_TARGET_REACHED după 7,292 minute; nu îl etichetez retrospectiv drept decizie pierzătoare sau replays. [E199] a arătat că excluderea duratelor efective >H face să eșueze ambele gate-uri în acest caz.

**Concluzie verificată:** scorul calibrat poate depăși anvelopa tuturor payoff-urilor de deschidere modelate înainte de corecție, deși ținta fizică, stopul și riscul nu sunt modificate. Aceasta este incompatibilitate de interpretare dacă scorul este tratat drept limită inferioară a payoff-ului aceleiași distribuții executabile. Codul este explicit ipoteză de transfer al politicii gestionate; nu afirm imposibilitatea unui profit mai mare într-un ciclu reînnoit, nici eroare aritmetică a estimatorului. Netransferabilitatea economică rămâne ipoteză testabilă, consolidată de E200. Nu micșora R pentru cosmetizarea raportului și nu impune 1R sau 0,10R ca raport/trade universal; datele arată de ce este insuficientă numai frecvența mare de atingere TP.

**Soluție propusă, neimplementată.** 1) Persistă în telemetrie exact în același snapshot: trigger structural, reserve price, origine/vârstă/tip gap, target, payoff NET la target, payoff la trigger/rezervă, costuri/finanțare pe durate, distribuție cauzală a primelor bariere și masă/medie non-target, risk/margin și costul marginal al ocupării. 2) Modelează împreună TP, trigger, rezervă și volum; trigger-ul structural și rezerva de protecție au roluri diferite și nu se relaxează garanția DD. Nu am demonstrația că rezerva de gap e prea mare: comparați frecvența, originea și durata gap-urilor și verificați stop/gap advers din suport executabil înainte de orice reproiectare. 3) Pentru corecția de intrare, separă payoff-ul fizic al primelor bariere la termeni comuni de payoff-ul gestionat condiționat pe stare; nu adăuga uniform un profit de la management la fiecare cale a targetului fizic. Testați o distribuție congruentă, eventual cu suport cenzurat corect/continuări ca stări distincte, nu simpla plafonare aritmetică la T. 4) Obiectiv comun: avantaj NET/log inferior marginal față de oportunități concurente sub buget comun și durata de ocupare (măsurată, nu estimată din viitor); includeți costuri, cozi, marjă, discretizare și efectul asupra capitalului viitor. Un set de teste preregistrate: baseline, ablație C, geometrie structurală fără reducerea rezervei, optimizare comună cu ținte/stopuri eligibile din distribuții cauzale; același capital 300 EUR, aceleași date și costuri, DD <30%, HARD21, Core–Replay–Cloud, cel puțin 12 luni consecutive și validare realmente independentă. Eșec: reducerea numitorului fără îmbunătățirea NET/DD/frecvență sau îmbunătățirea numai a scorului, fără realizare congruentă. Nu lansez aceste teste. UNDEMONSTRATED / NO-GO.

Următoarea prioritate E204: reconstruirea mecanismului causal de alocare a capitalului și de modificare a geometriei în timpul HOLD/REDUCE, includerea riscului rezidual și a costului marginal al ocupării; verificați dacă proiectarea score-ului și volatilitatea stopului sunt consistente cu distribuția de payoff și cu oportunitatea concurentă. Extinderea populației TP/R din telemetria anuală numai după verificarea costului/valorii informaționale.

## Ediția 40 · E198–E200 · Transferul corecției monetare între politici și orizonturi, stabilitate și precizie

23 decembrie 2026. Continuare E194–E197; mandat OWNER neschimbat, auditor independent, Grok suspendat până la comanda explicită OWNER. Nicio nouă rulare nativă, nicio modificare de cod ori main, nicio activare LIVE/DEMO.

**E198 · P0 · Proveniența și transferabilitatea suportului calibratorului.** Am recuperat [banca de referință imutabilă](https://github.com/mariancradulescu/mxm-quant-cloud/blob/db2cdaa123a913c2fe0c3eb892513fb44c245ab1/evidence/complete-cycle-joint-capital/reference-complete-cycles.json), blob 8c0b52fef48d1bd049e1f4babf655b292c60fe23; SHA-256 8e4e6efd10214f0f421de6bdd03dc3889e59e3e9a639dc3579b57459a693acef, exact hash-ul impus de [registrarea și restaurarea anuală](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/owner_annual_native_joint_allocation.py#L46-L49) și [L78–83](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/owner_annual_native_joint_allocation.py#L78-L83). 541 cicluri complete de referință (IMMUTABLE_ROBUST_GRAPH_V1, CurrentPolicy=false). În completare, ciclurile native Calibrated și cele 27 distribuții de fill deja reconciliate E194.

Mecanism verificat în [JointPathOpportunity.cs L149–185](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L149-L185): la PathMode==3, doar pentru deschidere, asociază originea istorică (−15 secunde) cu un scenariu proiectat curent; repricing-ul ciclului complet gestionat folosește BRUT normalizat la risc, cost curent și finanțare proiectată până la durata reală a ciclului-sursă ([RepriceCompleteCycleNet L142–154](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeCausalMonetaryCalibration.CompleteCycles.cs#L142-L154)). Diferența față de scenariul proiectat intră în media pereche. Corecția C=(min(0,media)+max(0,limita inferioară a mediei))×D_eff/(D_eff+5), D_eff=1/suma pătratelor maselor pe zi de origine, minim 2 zile distincte ([Calibrate L161–177](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeJointPathOpportunity.cs#L161-L177)); C se adaugă identic fiecărui scenariu, nu modifică ordinea, dispersia sau barierele fizice ale scenariilor. Codul precizează explicit HistoricalManagedPolicyTransferCertified=false. Este o ipoteză de transfer, nu o reconstrucție a fill-ului.

Reconciliere: 1.093 apariții de surse în 27 calibrări la fill, 345 identități unice (261 politica proprie, 84 referință). Identități monetare și ordinea temporală verificate în ambele bănci; fiecare sursă folosită are același instrument, sens, H, domeniu declarat; origine strict anterioară originii țintei, AvailableAt strict anterior fill-ului, LatestAvailableAt reprodus exact; origini unice per țintă, toate ponderile pozitive. Reproducerea D_eff și a mediei pereche a concordat la 1e−21/1e−22. Nu s-a identificat acces la viitor în aceste surse observate. 460 apariții se închid după OriginAt+H al sursei, 356 au durata efectivă OpenedAt→ClosedAt >H, 170 provin din referință. Aparițiile nu sunt observații independente.

| Suport, media ponderii pe țintă (nu frecvență brută) | Toate 27 | 15 C pozitivă | 6 dependente de C |
|---|---:|---:|---:|
| Închidere după termenul original | 41,010% | 44,608% | 45,111% |
| Durată efectivă >H | 32,362% | 35,597% | 38,012% |
| Politică de referință | 24,621% | 23,372% | 30,423% |

Toate 27 conțin cel puțin o sursă închisă după termen. D_eff între 1,960273 și 13,842373, mediană 8,519656; 3/27 sub 5 zile efective. Concentrația maximă pe o zi 57,118%. Descompunerea exactă a sumei mediilor diferențelor pereche, înainte de HAC/shrinkage:

| Proveniență și închidere | Apariții | Masă medie / țintă | Contribuție EUR |
|---|---:|---:|---:|
| Referință, până la termen | 143 | 20,760604% | +5,186281 |
| Referință, după termen | 27 | 3,859905% | +2,603038 |
| Proprie, până la termen | 490 | 38,229873% | +3,886537 |
| Proprie, după termen | 433 | 37,149618% | +10,402642 |
| Total | 1093 | 100% | +22,078498 |

Contribuțiile din închideri după termen însumează +13,005680 EUR (58,91% din suma mediilor pereche; NU din corecția după HAC/shrinkage). Majoritatea acestei contribuții provine din politica proprie, nu doar din banca externă. Eticheta H comună nu garantează aceeași variabilă economică de răspuns, dat fiind managementul/continuarea și durata de finanțare. Nu este demonstrat că toate aceste surse sunt nevalide; nu este demonstrat nici că efectul lor este transferabil la toate căile de intrare și mai ales la payoff-ul de stop. Nu reconstruiesc exact repricing-ul istoric din riscul rezervat la fill, deoarece acesta poate fi maximul dintre rezervarea anterioară și riscul recalculat, nu obligatoriu operanzii CompleteEntryRisk din calibrator.

**E199 · P0 · Sensibilitate la suport: ablație punctuală condiționată.** Am reprodus mediile, limitele inferioare și C în toate 27, apoi am reprodus ambele praguri la fill (LowerMeanEur>0 și LowerExpectedLog>0) la toleranță absolută 1e−11. Mențin starea reală, equity, riscul, unitățile, toate scenariile inițiale (fără C), ponderile și zilele distribuției de intrare. Recalculez exclusiv C după eliminarea selectivă a unor surse deja disponibile; ponderile păstrate sunt renormalizate prin estimator, nu refac selecția/contextualizarea. Fără două zile de origine, C=0 conform fallback local. Nu este replay de portofoliu.

| Ablație a suportului C | Trec ambele gate-uri, 27 | Trec, cele 6 dependente E196 | Suma C, 27 EUR |
|---|---:|---:|---:|
| Original | 27 | 6 | +5,017452 |
| Exclud sursele închise după termenul original | 26 | 5 | +2,096644 |
| Exclud durata efectivă >H | 24 | 3 | +2,811451 |
| Numai politica proprie | 26 | 5 | +3,541945 |
| Numai referința | 23 | 2 | +1,589480 |
| Numai proprie, închisă până la termen | 24 | 4 | +1,563254 |
| Elimin ziua cu masa maximă | 26 | 5 | +3,619416 |
| Elimin originea cu masa maximă | 26 | 5 | +2,433636 |

Toate eliminările individuale de zi: 240 probe, 4 eșecuri de gate, afectând 3/27 (toate în cele 6 dependente). Eliminările individuale de origine: 1.093 probe, 2 eșecuri, ambele la P24545 (1/27). Acest caz are 3 surse în 2 zile, D_eff=1,960273, masa maximă/zi 57,118%, referință 67,654%, după termen 57,118%, C=+0,240265 EUR. Eliminarea oricărei zile face C=0, pierzând eligibilitatea; rezultatul lui efectiv a fost totuși pozitiv +0,441760 EUR. Cele trei ținte care nu mai trec dacă exclud duratele >H au NET autentic agregat +1,268128 EUR. Prin urmare, fragilitatea statistică nu este echivalentă cu pierdere realizată și nu justifică o excludere mecanică. Sensibilitatea la tipul sursei este vizibilă, dar direcția impactului economic în replay rămâne necunoscută.

**E200 · P0 · Validitatea descriptivă a corecției față de marca monetară la termen.** Reconciliere exactă a identităților, NET terminal și riscului la fill pentru cele 27 ținte; folosesc eticheta E197 (NET dacă închis până la termen, altfel marca nativă a poziției rămase plus cash-delta anterioară). Compar media prognozată, nu limita inferioară (=scor), înainte/după C, cu aceleași etichete. Nu tratez marca ca fill contrafactual. Erorile sunt descriptive, nu test de semnificație independent, nici corectare de selecție.

| Indicator, toate 27 | Fără C (distribuție fixă) | Cu C (admiterea efectivă) |
|---|---:|---:|
| Suma mediilor prognozate EUR | +9,059908 | +14,077360 |
| Suma realizată/marcată la termen EUR | +2,302744 | +2,302744 |
| Bias agregat (prognoză−rezultat la termen) EUR | +6,757165 | +11,774616 |
| MAE la termen EUR | 0,849004 | 0,922781 |
| RMSE la termen EUR | 1,253857 | 1,301774 |
| MAE la termen în R | 0,064217 | 0,067841 |
| RMSE la termen în R | 0,091106 | 0,093203 |
| MAE față de NET terminal EUR | 0,849283 | 0,920299 |
| RMSE față de NET terminal EUR | 1,252725 | 1,301626 |

La 16 cazuri cu C nenulă, 8 reduc și 8 sporesc eroarea absolută la termen; MAE crește 0,646025→0,770525 EUR și RMSE 0,787409→0,909210 EUR. Cele 6 admiteri dependente: suma mediilor −0,643060→+2,597578 EUR, rezultat marcat la termen −1,447447 EUR, terminal −1,447681 EUR; MAE la termen 0,593500→0,869904 EUR și RMSE 0,725518→1,102188 EUR. La 3/6 eroarea individuală se reduce, la 3/6 crește. Constatare limitată, dar nouă: C nu îmbunătățește precizia agregată a mediei prognozate pe cohorta efectiv admisă. Discrepanța exista deja la orizont, nu poate fi atribuită exclusiv managementului ulterior. Selecția condiționată pe gate, cohorta mică, repetarea surselor și eticheta gestionată împiedică inferență OOS sau extrapolare la toate oportunitățile. Analiza nu estimează economia unui portofoliu fără C.

**Soluție propusă, nu autorizată/validată.** Prioritate P0: definiție comună a variabilei țintă înainte de estimare: (a) payoff executabil la H al aceleiași politici de intrare/SL/TP, (b) payoff al managementului condiționat pe stare și durata efectivă, evaluate separat; fără transfer automat al profitului după H către scenariile de intrare. Păstrarea managementului adaptiv, nu time-exit universal. Dacă se dorește o corecție pentru politica gestionată, construiți distribuția condiționată pe stări/path și bariere, reevaluați costurile și finanțarea pe durata congruentă, păstrați stop-ul și riscul fizic. Separarea surselor după politică, orizont și vechime și verificarea pozitivului cu leave-one-day/source-policy; raportare D_eff, masă pe zi, contribuție pe grup și origine. Nu impun prag arbitrar de D_eff, nu suprim selectiv surse pierzătoare, nu relaxez gate-uri. Un test local fără C și un test cu corecție aliniată H/politicii pot deveni brațe preînregistrate (baseline, ablație, estimare congruentă) într-un replay nativ cronologic unitar cu aceleași date, 300 EUR, marjă/contracte/costuri identice, DD <30%, HARD21, Core–Replay–Cloud, fără live. Validați predicția pe eligibile și respinse cu etichete shadow cauzale, separați observațiile după zi și suprapunere, apoi comparați NET, DD, frecvență, stabilitate calendaristică și supraviețuirea capacității. Infirmare: corecția originală îmbunătățește reproductibil precizia economică congruentă și rezultatul nativ net/risc față de controale, în date realmente independente; sau corecția aliniată nu îmbunătățește rezultatele. Cost scăzut pentru testul diagnostic, ridicat pentru replay complet; nu îl lansez. Nicio concluzie de calificare. UNDEMONSTRATED / NO-GO.

Următoarea prioritate: E201, separarea structurală a contribuției geometriei SL/TP de rezervarea capitalului și de transferul experienței; test matematic al utilității NET pe unitate de risc/timp/capital, fără constrângeri artificiale și fără transformarea 0,10R în prag universal.

## Ediția 39 · E194–E197 · Scorul efectiv la intrare, distribuția pe risc, calibrarea și orizontul

23 decembrie 2026. Continuare E191–E193, mandat OWNER neschimbat. Grok rămâne suspendat până la comanda explicită OWNER; auditorul independent intervine punctual. Nicio nouă rulare nativă, nicio modificare de cod ori main, nicio activare LIVE/DEMO.

**Custodie.** [Arhiva imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Cele trei indexuri admissions: e63861870ca4154be287a4f0c4e1bd433bfffdc7 / cd2f505e1ba5f80c0b621729882ac6ccfe864d3c / a5955650676808c5f05bb16e7b3e6b88e42c5255. Căutare selectivă după ceasurile confirmate E187, în fragmente cu At crescător; 126 fragmente autentificate prin SHA-256 și număr de rânduri din index (7/49/70, 16.128 rânduri). Au fost găsite 246 înregistrări ale celor 42 ținte, în 41 fragmente distincte (2/12/27). Pentru ultimul caz Calibrated au existat erori de transport pe fragmente vecine, dar toate cele șase înregistrări necesare s-au recuperat din fragmentul 00760 autentificat, cu ceasuri strict interioare intervalului acestuia. Datele extrase păstrează textul numeric exact, numele sursă, ordinalul zero-based și SHA-256. Nu pretind citirea întregii arhive admissions. Folosesc în continuare cele 408 fragmente money autentificate E191. Cele trei portofolii alternative sunt distincte, cu observații repetate între variante.

**E194 · P0 · Reconcilierea la trei momente distincte.** [JointCycleCapital.cs 227–244](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L227-L244) consemnează JOINT_REQUEST_OPEN după eliberarea sursei, iar [Program.cs 640–693](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L640-L693) confirmă recalcularea distribuției și riscului la fill. Am reconciliat exact pentru toate cele 42: identitate, motiv ALTERNATIVE_REVALIDATED_ONLY_AFTER_CONFIRMED_CLOSE_FILL, At, RequestedAt, origine, orizont, instrument, sens și unități. Riscul de la gate NewRiskEur coincide cu InitialRiskEur al ciclului la toleranță 1e−23 EUR; rezervarea cererii se reconciliază cu OwnPreviouslyReservedRiskEur la 1e−22 EUR. Toate fill-urile sunt admise. 41 sunt la același volum cu alternativa estimată înaintea eliberării.

| Indicator EUR, 41 la același volum | Donor | Search | Calibrated |
|---|---:|---:|---:|
| n | 2 | 12 | 27 |
| Scor inițial | 2,498490 | 4,024584 | 9,875914 |
| Scor cerere țintă | 2,443213 | 4,058890 | 9,893598 |
| Scor fill țintă | 2,655612 | 4,077809 | 10,027246 |
| Media monetară estimată la fill | 3,182492 | 6,155287 | 14,077360 |
| Variație scor fill − inițial | +0,157121 | +0,053225 | +0,151332 |
| NET terminal | +1,825181 | −4,269124 | +2,389354 |
| NET terminal minus scor fill | −0,830431 | −8,346933 | −7,637892 |
| Sumă riscuri la cerere | 46,903318 | 204,097025 | 361,377768 |
| Sumă riscuri la fill | 46,903533 | 204,290491 | 361,734401 |
| Scor cerere / risc cerere, ponderat | 0,052090R | 0,019887R | 0,027377R |
| Scor fill / risc fill, ponderat | 0,056619R | 0,019961R | 0,027720R |
| MeanEur fill / risc fill, ponderat | 0,067852R | 0,030130R | 0,038916R |

Pe toate cele 42 inclusiv redimensionarea Search: scorul Search este 4,775683 → 5,295253 → 5,258844 EUR; NET +0,479804 EUR. Niciuna dintre cele 42 nu are scorul conservator ≥ 0,10R nici la cerere, nici la fill (riscul corespunzător aceluiași moment); doar o țintă Calibrated are MeanEur (media nepenalizată) ≥ 0,10R la fill. Raportul maxim individual LowerMeanEur/NewRiskEur este 0,067212 / 0,052633 / 0,079439. Nu este prag de admisie OWNER nou; 0,10R este reper diagnostic. Diferența agregată între scorul inițial și scorul la fill este pozitivă în toate cele trei variante, inclusiv în controlul volumului identic. Riscul recalculat crește modest: +0,000216 / +0,193466 / +0,356633 EUR în controlul volum identic; există variații individuale. Așadar deficitul de productivitate observat NU provine dominant, în agregatul acestei cohorte, din prăbușirea valorii anticipate la revalidare/fill sau din creșterea riscului exact la fill. Este prezent și în decizia efectivă confirmată. Nu este o concluzie despre toate tranzacțiile sau baza Grok actuală. LowerMeanEur este o limită euristică a mediei, nu TP, probabilitate de succes sau garanție individuală.

**E195 · P0 · Distribuția anticipată confirmă asimetria productivității, dar limitează ipoteza stopurilor prea largi.** Am verificat lungimile listelor ScenarioNetEur, ScenarioWeights, ScenarioDays, ScenarioOrigins și ponderile pozitive; media ponderată reprodusă la toleranță 1e−22 EUR. Pentru fiecare poziție calculez masa ponderată a scenariilor la fill care ating ≥0,10R, precum și masa scenariilor ≤−0,10R/−0,50R. R este NewRiskEur efectiv. Mediile maselor sunt aritmetice per poziție; scenariile nu sunt observații independente, nu reprezintă probabilități OOS. În PathMode, [JointPathOpportunity.cs 90–188](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L90-L188) proiectează trasee condiționate de termeni curenți, nu certifică execuția istorică exactă.

| Indicator, toate 42 | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Număr de scenarii în distribuții | 264 | 4.709 | 12.131 |
| Masa medie NET pozitiv | 75,8324% | 67,7570% | 67,6220% |
| Masa medie NET ≥ 0,10R | 32,6866% | 22,6248% | 29,2705% |
| Masa medie NET ≤ −0,10R | 10,0960% | 7,8607% | 9,7114% |
| Cicluri având cel puțin un scenariu ≥0,10R | 2/2 | 9/13 | 19/27 |
| Cicluri având cel puțin un scenariu ≤−0,50R, cu corecție | 1/2 | 5/13 | 15/27 |
| Cel mai negativ payoff modelat/R, fără corecție | −0,550746 | −1,000000 | −1,000000 |

În Search sunt 4 StopScenarios, 1.228 TargetScenarios, 3.477 TerminalScenarios și zero ambigue raportate; Calibrated 9 / 3.882 / 8.240 / zero. Acestea sunt numere brute de scenarii, nu probabilități ponderate, și nu certifică ordinea intrabar. În 9/27 Calibrated și 4/13 Search există cel puțin un scenariu de stop. Distribuțiile includ cozi adverse până la aproximativ −1R, chiar dacă E193 nu a observat o excursie adversă efectivă ≥0,5R pe cohorta realizată. Acest fapt infirmă inferența simplistă „niciun stop observat, deci stopul este inutil”. Nu validează geometria exactă sau calibrarea cozii. Telemetria JOINT_PATH_REQUEST/FILL păstrează numerele de scenarii, corecția și diagnostic de traseu, nu prețurile exacte ale stopului/stopului de rezervă/TP în acești operanzi; nu inventez distanțe.

**E196 · P0 · Dependența directă de corecția calibratorului la fill.** Codul adaugă aceeași CalibrationCorrectionEur fiecărui scenariu NET al distribuției deschiderii (numai PathMode==3). În Calibrated corecția este nenulă în 16/27, pozitivă în 15, negativă în 1. Media agregată înainte de corecție este 9,059908 EUR, după corecție 14,077360 EUR (diferență +5,017452 EUR, circa 35,64% din media corectată). Masa medie ≥0,10R este 21,1346% înainte și 29,2705% după corecție. Reproduc [NativeRobustEconomicUtility.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeRobustEconomicUtility.cs) (mean, LowerMeanEur, log inferior calendar-HAC cu lag max 7); eroarea maximă absolută 7,22e−16 Search și 5,00e−16 Calibrated față de valorile publicate. Elimin doar deplasarea uniformă din fiecare scenariu, menținând aceeași stare, equity, volum, suport, ponderi și zile. Recalculez AMBELE praguri >0.

| Test local la fill, fără corecție | Search | Calibrated |
|---|---:|---:|
| Trec ambele praguri | 13/13 | 21/27 |
| Eșuează ambele praguri | 0 | 6 |
| NET final autentic al celor 6 devenite neeligibile | — | −1,447681 EUR |
| NET final autentic al celor 21 rămase eligibile | — | +3,837035 EUR |

Cinci din șase au chiar media necorectată ≤0, al șaselea are media pozitivă dar scor inferior negativ. Cele șase conțin 3 câștiguri și 3 pierderi. Fapt demonstrat: la aceste șase fill-uri corecția este necesară pentru trecerea celor două praguri economice ale distribuției fixe. Nu rezultă automat că eliminarea calibratorului ar aduce +1,447681 EUR în portofoliu, deoarece ar schimba cererile, volumele, suportul matur, traseul capitalului și oportunitățile concurente. Nu selectez ex post tranzacțiile pe rezultat. Aceasta este o ablație punctuală condiționată pe deciziile observate, nu un replay contrafactual sau o dovadă că întreg calibratorul distruge valoare. Prioritate E198: investigarea transferabilității corecției de la cicluri gestionate la payoff-ul de deschidere, suportul cauzal, diferențele de orizont, disponibilitate, cost și risc; test nativ pereche cu stare comună și ablație completă numai după mandat executiv.

**E197 · P0 · Comparație la termenul original al prognozei, independent de NET terminal după reînnoire.** Pentru toate 42, H=1. Dacă ciclul s-a închis până la OriginAt+H folosesc NET terminal; altfel folosesc primul MARK exact la AuthorityEnd, CashDelta cumulată a intrării și eventualelor lichidări anterioare plus marca monetară a reziduului. Toate cele 42 au valoare cunoscută la termen sau NET terminal anterior. Nu simulez închiderea la acel ceas, nu atribui mark-ului autoritate de fill; această etichetă reflectă politica deja efectuată, nu traseul contrafactual al poziției inițiale ignorând celelalte decizii.

| Indicator EUR, toate 42 | Donor | Search | Calibrated |
|---|---:|---:|---:|
| n | 2 | 13 | 27 |
| Încă deținute la termen | 1 | 8 | 12 |
| Scor fill | 2,655612 | 5,258844 | 10,027246 |
| NET terminal sau marcă la termen | −0,743045 | −0,909267 | +2,302744 |
| Rezultat la termen minus scor | −3,398657 | −6,168111 | −7,724502 |
| NET terminal efectiv | +1,825181 | +0,479804 | +2,389354 |
| NET terminal minus rezultat la termen | +2,568226 | +1,389071 | +0,086610 |

În subpopulația Search cu volum identic, rezultatul la termen este −5,658195 EUR vs scor fill +4,077809; NET terminal −4,269124. Diferența negativă dintre valoarea la termen și scor era prezentă deja la orizontul prognozei. Menținerea după termen a contribuit pozitiv în agregat în fiecare variantă, în politica efectivă observată, fără a însemna că fiecare HOLD a fost optim sau că o ieșire universală la orizont este soluția. Aceasta susține păstrarea managementului adaptiv și interdicția time-exit universal; nu demonstrează beneficiul cauzal al menținerii față de un replay cu alte intrări. Cohorta nu este eșantion independent OOS și nu califică profitabilitatea anuală.

**Convergență:** E194 arată că productivitatea conservatoare mică există în distribuția efectivă de admitere, E195 cuantifică structura payoff-urilor și necesitatea de a evalua coada adversă, E196 izolează condițional dependența de calibrare, E197 separă orizontul prognozat de ciclul gestionat. Din datele curente, o simplă modificare de SL/TP sau un prag 0,10R forțat nu este soluție demonstrată. Cercetare ulterioară: E198, corecția calibratorului și stabilitatea suportului; E199, geometrie structurală vs rezervă și reproiectare testabilă a utilității NET pe risc/timp/capital cu protecții intacte. Rămâne UNDEMONSTRATED / NO-GO.

## Ediția 38 · E191–E193 · Amplitudinea monetară, geometria riscului și momentul închiderii

22 decembrie 2026. Continuare E190, fără reluarea cercetării de la zero. Grok rămâne suspendat, audit extern punctual la cererea OWNER. Nicio nouă rulare economică, nicio schimbare de cod sau main, nicio operațiune LIVE/DEMO.

**Custodie.** [Arhiva imutabilă 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Reutilizate cele 42 lanțuri E187 și ciclurile E97/E190, recuperate încă 16 fragmente money, toate cele 408 fragmente (52.224 rânduri) au SHA-256 și număr de rânduri identice cu indexurile arhivei; cele trei fișiere closed au Git SHA-1 recalculate identice cu 82615127cca931a05c1a03b4ce96602d617c864d / e949633f16a17a9fe19aebacc10918888c444b12 / ac4479dc20cbe76891afcdf9b7863d3f9555863a. Intervalul fiecărei poziții țintă OPEN_FILL→CLOSE_FILL terminal este acoperit de fragmente consecutive ale fluxului. Nu este descărcată întreaga telemetrie anuală, ci populația integrală E187. Ciclurile distincte ale celor trei variante nu reprezintă observații independente.

**E191 · P0 · Traiectoria monetară observată după intrare.** Pentru fiecare dintre cele 42 ținte calculez seria valoare-NET-la-marcă = CashDelta cumulată a intrării și eventualelor ieșiri parțiale + FloatingLiquidationEur al unităților încă deținute. La terminal valoarea este NET-ul ciclului complet; reconcilierea cu suma fragmentelor închise și CashDelta terminală are toleranță 1e−18 EUR. Finanțarea raportată este zero în toate cele 42. În prezența unui marcaj necunoscut îl omit, nu îl înlocuiesc cu zero. Toate minutele UTC interioare au marcă disponibilă, cu o singură excepție Calibrated; 4/14 marcaje de eveniment necunoscute în Search/Calibrated. Max/min observat include marca de intrare și NET terminal, nu MFE/MAE tick-by-tick, nu o garanție de fill, nu un contrafactual închidere la maxim. Sumele maximelor/minimelor sunt statistici descriptive din momente diferite, nu equity simultană sau profit capturabil. Riscul folosit este riscul inițial al ciclului, nu riscul actualizat din fiecare minut.

| Indicator, toate țintele | Donor | Search | Calibrated |
|---|---:|---:|---:|
| n | 2 | 13 | 27 |
| BRUT EUR | 2,267991 | 2,239652 | 5,567834 |
| Cost total EUR | 0,442810 | 1,759848 | 3,178480 |
| NET EUR | 1,825181 | 0,479804 | 2,389354 |
| Sumă maxime observate EUR | 1,917398 | 13,659780 | 20,270249 |
| Sumă minime observate EUR | −5,737283 | −17,108711 | −18,452645 |
| Maxim observat ≥ 0,10R | 0 | 2 | 5 |
| NET terminal ≥ 0,10R | 0 | 2 | 4 |

| Aceeași dimensionare ipotetică/reală | Donor | Search | Calibrated |
|---|---:|---:|---:|
| n | 2 | 12 | 27 |
| BRUT EUR | 2,267991 | −2,675076 | 5,567834 |
| Spread EUR | 0,212261 | 0,422928 | 0,795921 |
| Comision EUR | 0,230531 | 1,171073 | 2,382415 |
| Conversie EUR | 0,000018 | 0,000046 | 0,000144 |
| Cost total EUR | 0,442810 | 1,594047 | 3,178480 |
| NET EUR | 1,825181 | −4,269124 | 2,389354 |
| Sumă maxime observate EUR | 1,917398 | 8,828156 | 20,270249 |
| Sumă minime observate EUR | −5,737283 | −15,503925 | −18,452645 |
| Sumă maxime / sumă risc inițial | 0,040880 | 0,043214 | 0,056036 |
| Maxim observat pozitiv | 2 | 11 | 25 |
| Maxim pozitiv, NET negativ | 0 | 5 | 10 |
| Maxim ≥ scorul AlternativeLowerEur inițial | 1 | 9 | 19 |
| Maxim ≥ scor, NET final sub scor | 0 | 4 | 7 |
| Maxim observat ≥ 0,10R | 0 | 1 | 5 |
| NET final ≥ 0,10R | 0 | 1 | 4 |

Din 41 lanțuri cu dimensionare identică, în 35 nu se observă niciun maxim de minimum 0,10R. 15 cicluri au maxim pozitiv și NET final negativ, iar 11 ating în eșantionul monetar scorul inițial, dar termină sub acesta. Aceste constatări coexistă: lipsa amplitudinii observate și degradarea captării în cursul ciclului. 0,10R este reper diagnostic (OWNER a semnalat productivitatea insuficientă), nu garda de admitere nouă. Nu reetichetăm un scor economic LowerMeanEur drept TP. Nu excludem din evaluarea reală Search cazul redimensionat profitabil; subpopulația identică este numai un control descriptiv.

**E192 · P0 · Separarea traseului anterior cererii de decontarea terminală.** Dintre cele 42 ținte, una are două fragmente de lichidare și este analizată separat în E193. Pentru celelalte 41 verific un OPEN_FILL, o cerere REQUEST_CLOSE integrală, un CLOSE_FILL terminal cu același volum. Marca la cererea de închidere = CashDelta la intrare + FloatingLiquidationEur la cerere. Diferența până la NET terminal include prețul de decontare și variația costurilor, fără a o numi slippage pur. Opt cereri (2 Search, 6 Calibrated) au marcă necunoscută; toate au eticheta CURRENT_MONETARY_SOURCE_UNKNOWN. Nu le imputez valori. Din populația cu volum identic am 32 de cereri integrale cu marcă cunoscută.

| EUR, cazuri cu volum identic, cerere terminală integrală și marcă cunoscută | Donor | Search | Calibrated |
|---|---:|---:|---:|
| n | 2 | 9 | 21 |
| NET la marca cererii | 1,843497 | −3,794643 | 3,511498 |
| NET terminal | 1,825181 | −3,706060 | 3,577151 |
| Variație observată cerere→fill | −0,018316 | +0,088583 | +0,065653 |
| Sumă (maxim observat până la ceasul cererii − marca cererii) | 0,073901 | 10,124628 | 15,396465 |
| Marcă pozitivă la cerere, NET terminal negativ | 0 | 0 | 0 |

În aceste cazuri, diferența dintre maximul observat anterior cererii și marca la cerere este mult mai mare decât variația NET agregată la decontare. Evidența nu susține decontarea terminală drept explicație dominantă în subpopulația cu marcă cunoscută. Suma decalajelor față de maxime nu este profit pierdut demonstrat sau propunere de ieșire retrospectivă. Nu recomand eliminarea niciunei protecții; ieșirile de protecție globală apar în 1 Search și 5 Calibrated, cu NET −1,908723 / −7,874947 EUR în respectivele portofolii. Legătura cauzală cu deciziile altor poziții trebuie studiată prin starea comună.

**E193 · P0 · Scor foarte mic raportat la riscul rezervat și interpretarea țintei.** Pe aceleași 41 ținte cu volum identic:

| Indicator | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Sumă scor inițial al alternativei / sumă risc inițial actual | 0,053269R | 0,019700R | 0,027302R |
| Maxim individual al acestui raport | 0,068393R | 0,042631R | 0,078762R |
| Scor inițial ≥ 0,10 × risc efectiv inițial | 0/2 | 0/12 | 0/27 |
| Magnitudine adversă observată maximă / R, maxim individual | 0,132278 | 0,350332 | 0,232643 |
| Magnitudine adversă observată ≥ 0,50R | 0 | 0 | 0 |

Comparația folosește un scor condițional anterior eliberării și riscul actual după fill; nu este raport ex ante reconstruit perfect, nici TP/SL. Acest dezechilibru descriptiv susține investigarea productivității economice pe unitate de risc: toate cele 41 scoruri originale sunt sub 0,10 din riscul inițial efectiv, iar excursia adversă eșantionată nu depășește 0,5R în niciunul. Aceasta nu demonstrează stop prea larg (extremele nevăzute, coada distribuției și stopul de rezervă pot fi economic justificate). Niciun motiv terminal nu este stop explicit în această populație; nu echivalez lipsa stopului atins cu inutilitatea stopului.

Caz Search cu reducere parțială: o țintă de 3.000 unități GBPUSD are maxim observat +1,524220 EUR, apoi 1.000 unități lichidate prin REDUCE economic cu NET −0,314346 EUR; celelalte 2.000 au închidere terminală FORECAST_MONETARY_TARGET_REACHED cu NET +0,036949 EUR. NET ciclu întreg −0,277397 EUR. Motivul de atingere țintă se aplică reziduului, nu certifică profitul total al ciclului. [Program.cs 703–715](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L703-L715) verifică atingerea prețului și, în politica robustă, pozitivitatea lichidării reziduale ajustate pentru finanțare și comision de intrare rămas. Nu este un defect demonstrat în trigger-ul de protecție; este o distincție critică pentru interpretarea telemetriei și calificarea strategiei. În Calibrated un singur caz exact cu maxim ≥0,10R termină sub prag (+0,133604R → +0,095430R). Nu se optimizează un prag pe aceste observații.

**E194, următoarea probă.** Recuperare selectivă a telemetriei JOINT_REQUEST_OPEN / JOINT_PATH_REQUEST / ROBUST_FILL_DISTRIBUTION_REVALIDATION / JOINT_PATH_FILL_REVALIDATION cu ID și ceas exacte. [JointCycleCapital.cs 227–244](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L227-L244) consemnează scor și risc recalculate la cererea țintei după fill-ul sursei; [Program.cs 640–693](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L640-L693) recalculează distribuția și riscul la fill-ul intrării. Trebuie comparate scorurile înainte de eliberare, la revalidare, la fill și pe orizontul inițial, separat de traiectoria terminală și dimensiunea TP/SL efectivă dacă operanzii o permit. Nu presupun că toți acești operanzi există pentru toate țintele; E191–E193 nu restabilesc prețurile exacte ale barierelor. Ulterior, test nativ pereche cu geometrie separată stop structural/rezervă, distribuție calibrată pe risc și pe traseu, păstrând toate protecțiile și comparând rezultat NET, DD, HARD21, 12 luni și set neatins. Verdictul rămâne UNDEMONSTRATED / NO-GO.

## Ediția 37 · E186–E190 · Continuitate recuperată și eficiența economică a realocării

22 decembrie 2026. Mandatul OWNER din Ediția 36 rămâne prioritar: Grok este executant autonom după autorizarea separată a reluării; auditorul intervine numai punctual la solicitarea OWNER. Suspendarea nu este anulată. Nicio modificare de cod, nicio execuție economică nouă, nicio operațiune LIVE/DEMO.

**Custodie.** Conversația anterioară s-a întrerupt înaintea raportării E186. Am recuperat scripturile E186–E189 și rezultatele lor din spațiul de lucru anterior, le-am reexecutat în directorul curent și am verificat egalitatea textuală a celor patru rezultate. Referință documentară precedentă: E36, blob 66e4746d08ff1fb2e4a9a4d68056a77a3bd62ccf. Sursa imutabilă: [030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Am recitit direct cele șase indexuri money/management și cele trei bloburi complete-cycle-feedback: toate cele 392 fragmente money și 21 fragmente management disponibile local au SHA-256 și număr de rânduri identice cu indexurile, total 52.640 rânduri, iar cele trei fișiere ale celor 978 cicluri complete au Git SHA-1 identic cu bloburile sursă. Nu pretind recuperarea tuturor fragmentelor money din an; selecția acoperă evenimentele necesare verificărilor de mai jos. E190 este un calcul nou, pe aceleași date autentificate.

**E186 · P0 · Reconciliere anuală a deciziilor și identității țintelor.** Din populația celor 102 comparații strict superioare HOLD, asociate cererilor efective de eliberare, 54 au refuz explicit, 6 eșec de revalidare, iar 42 nu au aceste etichete. Cererile/managementul și ciclurile complete sunt reconciliate prin ID poziție-sursă și ceas, țintă (simbol, origine, sens, orizont), apoi prin evenimente fizice în E187–E189. Nu echivalez lipsa etichetei de refuz cu succesul înaintea verificării evenimentelor.

| Indicator | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Cereri de eliberare | 17 | 40 | 45 |
| Refuz explicit | 14 | 25 | 15 |
| Revalidare eșuată | 1 | 2 | 3 |
| Rest (lanț confirmat în E187) | 2 | 13 | 27 |
| Ținte distincte ale refuzurilor | 13 | 23 | 14 |
| NET al țintelor distincte ale refuzurilor, EUR | +10,212288 | −5,793725 | +2,150619 |
| Ținte comune cohortelor refuz și revalidare reușită | 0 | 2 | 3 |

Aceste ținte ale refuzurilor există efectiv, dar nu ca realocarea ipotetică respectivă; nu reprezintă profit pierdut. O țintă poate justifica mai multe eliberări. Țintele din cohorte se pot intersecta, deci nu se adună NET fără deduplicare. Cele trei portofolii alternative nu se combină economic. ExtraSplitFeeEur total raportat zero în această populație nu înseamnă comisioane efective zero.

**E187 · P0 · Lanțurile complete ale realocărilor fără refuz raportat.** Pentru toate cele 42: REQUEST_CLOSE cu volumul evaluat, CLOSE_FILL cu același volum, REQUEST_OPEN imediat următor în flux și la același ceas cu fill-ul eliberării, apoi OPEN_FILL al țintei la volumul cerut și cu autoritate de finanțare cunoscută la eliberare. 41 au volumul ipotetic identic cu volumul realizat; o realocare Search este redimensionată de la 2.000 la 3.000 unități. Codul istoric [Program.cs 616–633](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L616-L633) și [JointCycleCapital.cs 525–532](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L525-L532) explică ordinea: decontarea eliberării, revalidarea pe registrul curent, abia apoi cererea țintei.

| Indicator EUR dacă nu se precizează altfel | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Lanțuri confirmate | 2 | 13 | 27 |
| AlternativeLowerEur la decizie, sumă | 2,498490 | 4,775683 | 9,875914 |
| NET final al țintelor | 1,825181 | 0,479804 | 2,389354 |
| NET minus scorul inițial al țintei | −0,673309 | −4,295879 | −7,486560 |
| NET individual ≥ scorul inițial | 1/2 | 6/13 | 12/27 |
| Aceeași dimensionare: n | 2 | 12 | 27 |
| Aceeași dimensionare: NET | 1,825181 | −4,269124 | 2,389354 |
| Aceeași dimensionare: scor inițial | 2,498490 | 4,024584 | 9,875914 |
| Aceeași dimensionare: NET minus scor | −0,673309 | −8,293708 | −7,486560 |
| Comision contabilizat la fill eliberare | 0,115381 | 0,553100 | 1,080439 |
| Comision contabilizat la fill intrare țintă | 0,115248 | 0,668547 | 1,191231 |

Timpul confirmare eliberare → confirmare intrare: 381–2.462 / 78–3.419 / 13–3.408 ms. Scorul este o limită inferioară a mediei estimate condițional, nu promisiune pe tranzacție, nu estimare a profitului incremental față de HOLD și nu predicție garantată pentru ciclul efectiv (politica de ieșire poate schimba orizontul). Acest deficit este o discrepanță descriptivă, nu dovadă statistică de necalibrare și nici pierdere contrafactuală. Ciclurile-sursă și țintă se suprapun în 0/3/4 cazuri; NET al reuniunii de cicluri distincte este −8,527009 / −13,655643 / −4,315144 EUR, dar include P&L de dinaintea deciziei și nu măsoară beneficiul realocării. Comisioanele observate nu sunt neapărat costuri incrementale față de alternativa HOLD.

**E188 · P0 · Separarea decontării de performanța ulterioară.** Pentru toate cele 102 eliberări am găsit cererea și confirmarea cu volumul exact și marca monetară cunoscută. Calculez variația specifică sursei între decizie și decontare: CashDelta la fill + marca de lichidare a sursei păstrate după fill − marca de lichidare la cerere. Este o variație observată care combină mișcarea pieței și decontarea, nu o măsură pură de slippage și nu diferența față de menținerea poziției pe un traseu alternativ.

| Variație EUR | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Sursă, refuz | +0,168733 | +0,018686 | +0,012415 |
| Sursă, eșec revalidare | −0,027653 | −0,052161 | −0,058382 |
| Sursă, lanț confirmat | +0,046138 | +0,042431 | +0,166335 |
| Țintă, marca NET la intrare (CashDelta + floating liquidation) | −0,405858 | −1,793658 | −3,263884 |

Toate cele 42 intrări ale țintelor au marcă NET inițială negativă. Pentru subpopulația terminală și volum identic (2/11/25 cazuri), variația sursei plus NET țintă este +1,871319 / −5,864187 / +1,960745 EUR; diferența descriptivă față de scorul țintei este −0,627172 / −9,209250 / −7,007694 EUR. Nu se extinde la REDUCE fără evoluția reziduului și nu este un contrafactual HOLD; nici nu înseamnă că diferența dintre scor și rezultat provine integral din execuție. Observație: variația imediată a sursei este mică în aceste variante, în raport cu discrepanța ulterioară a țintelor.

**E189 · P0 · Confirmare anuală a ocupării concurente.** Toate cele 54 refuzuri au ținta ocupată HELD sau PENDING la fill-ul eliberării (8/6; 13/12; 6/9). La 14/23/12, total 49, cererea țintei are exact ceasul deciziei-sursă și volum strict mai mic decât cel ipotetic; celelalte 5 cereri apar după decizie, dar înaintea confirmării sursei respective, și sunt ținte ale altor realocări confirmate. Rezultatul extinde E183 la toată populația anuală raportată; nu o rată estimată prin extrapolarea ferestrei. Refuzul de dublare trebuie păstrat; incoerența se află în planul comun anterior execuției, nu în protecția refuzului. Ocuparea este demonstrată la fill, nu se afirmă că aceasta este unicul test de refuz care ar fi putut eșua.

**E190 · P0 · Productivitatea NET pe unitate de risc inițial, nouă recalculare.** Folosesc riscul inițial raportat per ciclu țintă (strict pozitiv) și NET terminal autentic. Nu confund suma riscurilor inițiale (expuneri succesive) cu riscul simultan de portofoliu, drawdown sau capital suplimentar. Valorile ponderate sunt sumă NET / sumă risc; media este aritmetică a rapoartelor individuale.

| Lanțuri confirmate, toate | Donor | Search | Calibrated |
|---|---:|---:|---:|
| n | 2 | 13 | 27 |
| Sumă riscuri EUR | 46,903533 | 226,729487 | 361,734401 |
| NET/R ponderat | 0,038914 | 0,002116 | 0,006605 |
| Media NET/R individual | 0,038996 | −0,000285 | 0,010140 |
| NET/R ≥ 0,10 | 0 | 2 | 4 |
| NET/R ≤ −0,10 | 0 | 2 | 3 |
| Volum identic: NET/R ponderat | 0,038914 | −0,020897 | 0,006605 |

Doar 6/42 ținte ating 0,10R ex post, pe trei portofolii alternative (nu eșantion independent). Acesta este un indicator diagnostic, nu prag OWNER nou și nu criteriu suficient de calificare. Subpopulația Search la volum identic are NET negativ; nu se exclude ex post tranzacția redimensionată pentru a optimiza strategia. Descriptiv, un lanț funcțional de realocare nu garantează productivitate economică. Nu se poate atribui cauza exactă geometriei SL/TP fără test de traseu potrivit.

**Următorul pas E191.** Pentru țintele cu volum identic, separă costurile de intrare și ieșire, realizarea BRUT și pierderea/realizarea din traiectorie (MFE, MAE în EUR și R după intrare) cu marcaje adecvate și maturitate; verifică ținta prognozată, stopul și orizontul efectiv, fără a converti potențialul maxim retrospectiv în profit posibil garantat. Pentru demonstrarea beneficiului portofoliului sunt necesare rulări native pereche cu planificare comună versus baseline și control fără componenta de realocare (nu fără protecții), pe aceeași bază. Nicio astfel de rulare autorizată sau efectuată aici. Verdict UNDEMONSTRATED, NO-GO neschimbat.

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

## Ediția 24 · Intrare, volum, stop, rezervă și ieșire

**E117 · P0 · Extinderea verificării E114.** La [aceleași dovezi anuale](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation) am verificat 264 fragmente monetare Donor, 00151–00365 și 04136–04184, prin SHA-256 și număr de rânduri față de index. Evenimentele de deschidere și ultima închidere sunt disponibile pentru toate cele 212 poziții. Din cele 182 estimări recuperate la E109, 158 vizează termenul, iar 24 folosesc cicluri realizate. Cele 30 fără estimări rămân separate.

Din 158, există 57 de marcaje Donor valide la termen, 100 de închideri anterioare și cazul P31393 fără valoare validă la termen. Pentru cele 57, estimare +120,31030 EUR, marcaj −78,77700 EUR, final −72,77393 EUR. 14 marcaje pozitive, toate 57 sub media anticipată. Cele 101 fără marcaj Donor însumează +60,60654 EUR la închidere. Selecția după disponibilitate favorizează păstrarea în eșantion a pozițiilor care nu au încasat rapid ținta.

**E118 · P0 · Reconstrucție după închidere.** Am căutat în Search și Calibrated intrări identice cu Donor ca simbol, sens, orizont, origine, milisecundă de deschidere și volum, menținute fără reducere peste termenul Donor. Am verificat comisionul de intrare și valoarea inițială identice. 114 fragmente monetare alternative verificate prin SHA-256. Cele 15 potriviri reprezintă 10 poziții distincte, cu acord exact la termen când ambele variante sunt disponibile. Rezultatul condiționat deduce comisionul de intrare din FloatingLiquidationEur. Nu există o nouă simulare a portofoliului.

| Grup | n | Media anticipată însumată EUR | Marcaje la termen EUR | Final Donor EUR |
|---|---:|---:|---:|---:|
| Recuperate după ieșirea timpurie | 10 | +18,09346 | +3,29881 | +17,84762 |
| Total cu termen observat | 67 | +138,40376 | −75,47819 | −54,92631 |
| Dintre acestea, estimare ≥0,10R | 25 | +94,19652 | −31,16623 | −27,50243 |

În trei din zece, marcajul depășește estimarea. În total, închiderea Donor a păstrat cu 14,54881 EUR mai mult decât marcajul celor zece. Cele 91 lipsă rămân necunoscute. Pentru a egala estimarea agregată de +241,03699 EUR ar trebui ca marcajele lor să însumeze aproximativ +316,52 EUR. Acesta este un calcul de sensibilitate. Nu imputăm valori. Nici marcajele, nici diferența nu garantează prețuri executabile. Alternativele nu sunt observații independente.

**E119 · P0 · Prima depășire observată în NET.** Pentru fiecare intrare folosim marcajele valide până la termen sau ieșire, după comisionul de intrare, inclusiv NET final dacă ieșirea are loc până la termen. Nicio reducere până la termen în cele 158. Primul marcaj la cel puțin +0,10R sau cel mult −0,10R stabilește grupa. R este InitialRiskEur. Tabelul arată NET final al ciclurilor gestionate.

| Estimare la intrare | Mai întâi +0,10R | Mai întâi −0,10R | Niciuna observată |
|---|---:|---:|---:|
| ≥0,10R | 10 / +24,56 | 10 / −44,49 | 17 / +2,30 |
| sub 0,10R | 0 / 0 | 27 / −30,40 | 94 / +35,86 |

La ±0,05R, în primul grup apar 15 / 16 / 6 cazuri. La ±0,20R apar 0 / 4 / 33. Absența unei observații nu exclude trecerea între marcaje. Aceste praguri monetare servesc diagnosticului. Prima atingere tick cu tick a stopului sau țintei de preț rămâne deschisă.

**E120 · P0 · Dimensionarea și asimetria.** În grupul de 37, 21 câștiguri însumează +36,79148 EUR, 16 pierderi −54,41868 EUR. Media câștigului +1,7520 EUR, media pierderii −3,4012 EUR. La aceste medii înghețate ar trebui circa 66% câștiguri pentru echilibru, față de 56,76% observat. Acesta este raportul realizat, distinct de raportul geometric țintă/stop.

Diagnostic de volum pe fiecare simbol în interiorul fiecărui grup. Calculăm volumul mediu înmulțit cu suma NET/volum, apoi adunăm simbolurile. Diferența față de rezultatul efectiv măsoară asocierea dintre volum și NET pe unitate. Pentru cele 37, normalizat −11,57157 EUR față de −17,62720 EUR efectiv. Pentru celelalte 121, normalizat +0,73229 EUR față de +5,45981 EUR efectiv. Cu aceeași metodă aplicată riscului inițial în loc de volum, cele 37 dau −15,83666 EUR. Media poate fi neexecutabilă. Reponderarea păstrează traseul și nu recalculează comisioanele minime, marja sau concurența pentru capital. Asocierea nefavorabilă în primul grup nu explică singură pierderea. Nu rezultă o regulă universală de volum.

**E121 · P0 · Inversare de clasament în arhitectura actuală.** La [wave2eval 3010](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L3010) riscul individual folosit la clasamentul orar ia maximul dintre distanța stopului și rezerva de salt. Managerul folosește aceeași convenție la 2819 și 2832. [Alocatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L556) adună distanța și rezerva efectivă. La preț, curs, rezervă, volum și costuri identice diferența în EUR este minimul celor două componente. Cu portofoliu gol [riscul marginal](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/PortfolioCandidateRanker.cs#L64) coincide cu cel individual.

Reproducere aritmetică izolată. Rezervă 6 EUR, alte costuri de risc 0,09 EUR. A are stop 5,40 EUR și NET estimat 0,90 EUR. B are stop 0,60 EUR și NET estimat 0,80 EUR. Clasamentul vede 6,09 EUR la ambele și preferă A, 0,14778 față de 0,13136. Cu riscul aditiv 11,49 și 6,69 EUR, raporturile sunt 0,07833 și 0,11958, deci B trece înainte. În grila de 81 cazuri cu stop în EUR din {0,6 | 1,5 | 3 | 4,5 | 5,4 | 6 | 9 | 12 | 15} și NET 0,4–1,2 din 0,1 în 0,1, 303 din 3.240 perechi inversează strict ordinea, 135 au egalitate în cel puțin o formulă. Grila nu estimează frecvența reală. Nu s-a demonstrat încă o tranzacție modificată în C1–C3 sau o încălcare DD. Calea suborară are o selecție separată.

**E122 · P0 · Test de separare.** În [semnalul intraday](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L655) distanța relativă este volatilitatea pe orizont înmulțită cu un coeficient și limitată între două praguri. În wave2eval 2354 și 3267 stopul se ancorează la prețul de execuție. Rezerva contabilă nu deplasează automat acel stop. La țintă fixă, un stop mai îndepărtat reduce raportul distanțelor. Micșorarea stopului schimbă probabilitatea ieșirii premature. Media estimată NET nu este distanța până la TP.

Test propus în observator C# fără stocare persistentă. Pentru aceeași decizie și volum legal se compară rangul existent și rangul cu riscul alocatorului, păstrând tamponul, corelațiile, filtrele, costurile și limita DD. Se înregistrează prima divergență și dacă schimbă admiterea. Apoi, separat, aceleași intrări cu stop inițial fix, țintă, trailing cauzal, reevaluare și termen de diagnostic. Se urmăresc prima barieră executabilă, evoluția adversă și favorabilă, NET, costuri, durată, marjă și oportunități blocate. Ultima probă permite realocare într-un singur portofoliu. Cost mic pentru testele unitare, mediu pentru clasament și ridicat pentru replay integral. Se respinge explicația economică dacă ordinea nu schimbă admiterile sau avantajul dispare după costuri, pe perioade separate ori prin controlul concentrării. Nu se aleg retrospectiv pragurile câștigătoare.

## Ediția 25 · Când un stop mai apropiat elimină o recuperare

**E123 · P0 · Baza de comparație.** În [dovezile anuale Donor](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation) am reluat cele 264 de fragmente money din E117, cu verificare SHA-256 și cardinalitate. Folosim toate cele 212 cicluri, inclusiv 30 fără estimări recuperate. Între execuția intrării și prima cerere de închidere sau reducere, ambele excluse, există 11.644 minute UTC întregi așteptate și 11.644 valori distincte poziție–minut, numai evenimente MARK. 208 poziții au cel puțin o astfel de observație. Patru nu au o minută întreagă interioară. Marcajul NET condiționat este FloatingLiquidationEur minus comisionul de intrare, finanțarea raportată fiind zero. R = InitialRiskEur. Finalul include toate reducerile. Aceasta este acoperirea grilei alese, nu dovada că fiecare preț este proaspăt sau executabil.

Din 77 de cicluri pierzătoare, 42 au avut marcaj pozitiv, 16 peste +0,02R, patru peste +0,05R și zero peste +0,10R înainte de prima cerere. Din 135 câștigătoare, 76 au trecut sub −0,02R, 45 sub −0,05R, 16 sub −0,10R și două sub −0,20R. O pierdere intermediară și o deteriorare persistentă pot arăta identic la prima trecere.

**E124 · P0 · Ieșiri alternative pe aceleași intrări.** Declanșare la primul marcaj care atinge sau depășește pragul în sensul indicat. Comparație la minutul UTC următor, strict înainte de prima cerere originală. Δ = marcaj ulterior minus NET final al ciclului. Pozitiv favorizează ieșirea alternativă. Nu inventăm execuții când nu mai există marcaj. Pentru timp, prima minută UTC la sau după durata indicată. Pentru trailing, retragere din maximul observat după activare. Toate sunt probe separate.

| Regulă diagnostică | Declanșări | Perechi | Δ EUR |
|---|---:|---:|---:|
| Pierdere 0,02R | 141 | 139 | −25,05 |
| Pierdere 0,05R | 93 | 92 | −19,94 |
| Pierdere 0,10R | 52 | 52 | −11,45 |
| Pierdere 0,20R | 17 | 17 | +5,25 |
| Profit 0,02R | 86 | 78 | −5,92 |
| Profit 0,05R | 34 | 32 | −5,76 |
| Profit 0,10R | 11 | 9 | −2,22 |
| Revenire la zero după +0,02R | 43 | 42 | −4,40 |
| Trailing 0,02R după +0,02R | 56 | 56 | −7,95 |
| Trailing 0,02R după +0,05R | 22 | 22 | +0,69 |
| Trailing 0,02R după +0,10R | 7 | 7 | −4,74 |
| 15 minute | 133 | 130 | −10,14 |
| 30 minute | 109 | 106 | −9,97 |
| 45 minute | 88 | 88 | −4,32 |
| 60 minute | 51 | 51 | +2,88 |

La −0,10R, în cele 36 de cicluri care au terminat pe minus, diferența a fost +31,57 EUR. În cele 16 care au recuperat a fost −43,02 EUR. Împărțirea folosește semnul final cunoscut retrospectiv. Nu este filtru la decizie. Sumele Δ nu sunt profit de portofoliu și nu se adună între reguli. Nu s-au modelat prioritățile dintre ordine, traseul după ieșirea originală, capitalul eliberat, comisioane noi sau impactul asupra învățării.

**E125 · P0 · Infirmări și sensibilitate.** La −0,20R toate cele 17 cazuri sunt din octombrie 2024. Fără ziua de intrare 23 octombrie, +5,25 devine −0,53 EUR. Dacă observăm doar la multipli UTC de cinci minute și evaluăm tot după un minut, Δ devine −1,28 EUR. Trailing după +0,05R ajută în 7/22, mediana −0,48 EUR, fără GBPUSD −8,15 EUR. Evaluarea după două minute dă −0,70 EUR pe 21 perechi. La 60 minute, +5,26 EUR în octombrie 2024 și −2,37 EUR în septembrie 2025, iar fără cea mai favorabilă zi agregatul devine −3,53 EUR. Rezultatele favorabile sunt fragile.

**E126 · P1 · Viteza deteriorării.** Din cele 52, pierderea de cel puțin 0,10R în primele 15 minute apare la 11 poziții, toate din octombrie. Δ după o minută +8,64 EUR, 6/11 îmbunătățiri. Restul de 41 dau −20,09 EUR. La ferestre cumulative de 10 / 15 / 20 / 30 minute avem 8 / 11 / 18 / 19 perechi și Δ +13,82 / +8,64 / −0,43 / −2,57 EUR. Cu două minute întârziere +12,60 / +7,27 / −1,46 / −3,65 EUR. La pierdere de 0,05R în primele 15 minute Δ este negativ în ambele luni. Ipoteză exploratorie după comparații multiple. Pragurile nu sunt alese pentru producție. Test prospectiv cu timp până la atingere, amplitudine adversă raportată la volatilitatea disponibilă la intrare, spread și sesiune, apoi zile și simboluri separate. Respinge dacă avantajul nu rezistă schimbării cadenței, costurilor și perioadei. Nu există suport pentru time-exit universal.

**E127 · P0 · Rezerva poate deveni insuficientă după o mișcare favorabilă.** În [wave2eval](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1834) Exposure transmite prețul de referință actual, stopul ancorat la intrare și SlipReserve păstrată. La 1975–2001 FloorGuard primește pozițiile active. În [alocator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L470) minimul configurației canonice este max(0,00002 × referință, 0,001 × distanța actuală până la stop). Dacă rezerva fixă scade sub minimul cerut, TryWorstCaseLossForGuard refuză expunerea, iar FloorGuard o include la eliminări obligatorii chiar dacă există spațiu în buget. Evaluate poate refuza și alte admiteri.

Contraexemplu aritmetic LONG și SHORT cu celelalte condiții valide. MID 100, spread 0,002, slippage 0,5 bps pe sens, distanță 5. Rezervă inițială 0,005. La o mișcare favorabilă de 0,10 față de intrare distanța devine 5,10, minimul 0,00510. Testul eșuează. Cu distanța inițială 3, la avans 2 rezerva încă ajunge, la 2,01 devine insuficientă. Mecanism reproductibil prin formule, fără atribuire celor patru ieșiri FLOOR_GUARD din E06. Trebuie separat motivul datelor invalide de insuficiența economică. În test izolat se compară rezerva inițială cu maximul dintre aceasta și minimul recalculat, păstrând toate protecțiile și recalculând riscul agregat. Se respinge explicația dacă nu există evenimente reale relevante sau câștigul vine din diminuarea rezervelor.

**E128 · P0 · Temporalitatea intrărilor.** [NextExecutableBar](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2011) poate găsi o deschidere strict ulterioară deciziei, la mai puțin de o oră. Ramurile 2334–2356 și 3250–3269 construiesc poziția și stopul cu acel preț. Există protecții pentru equity și FloorGuard la c ≤ EntryMs. Totuși, la 2233–2241, dacă există un semnal executabil suborar, lista de poziții intră în subDecisionBook fără același filtru de timp. Expunerea se construiește ca Held. Rezervarea resurselor este justificată. Prețul unei execuții viitoare nu trebuie să determine riscul cunoscut anterior.

Test sintetic de cauzalitate, fără pretenția unei rulări native. Aceeași istorie până la 10:15, decizie la 10:00, prima deschidere a simbolului la 10:30. LONG la 100 sau 101, distanță 2, referință anterioară 100, rezervă slippage 0,01, gap efectiv 3%, volum și conversie unitare, cost de ieșire zero. Stopul viitor 98 sau 99 ar produce la 10:15 expuneri de 5,01 sau 4,01 EUR. Se cere test nativ cu un al doilea simbol activ la 10:15 și intrare decalată pe primul. Deciziile și riscul anterior trebuie să fie identice la orice schimbare exclusiv în viitor. Se verifică și anularea grupului de intrări la 3218–3243 când cotația de închidere viitoare lipsește sau este invalidă. Soluție de verificat cu ordine în așteptare, risc rezervat din informația deciziei și revalidare la evenimentul real. Cost redus pentru testul de prefix, mediu pentru integrare și ridicat pentru măsurarea efectului în portofoliu. Compatibilitatea Core–Replay–Cloud necesită aceeași ordine a evenimentelor și reconstrucție fără stocare persistentă.

Ediția 25 nu certifică performanța, nu modifică parametri și nu implică rulări .NET, Cloud, broker sau desigilarea registrelor C1–C3.

## Ediția 26 · Efectul asupra admiterii și limitele ieșirii rapide

**E129 · P0 · Din E128 până la decizie.** Am verificat pe main 0e85f67 fișierele [wave2eval](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2233) și [alocator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L646). În cazul unei execuții decalate, un stop construit din deschiderea viitoare poate ajunge în calculul riscului înainte de execuție. Test local Decimal al ecuațiilor de volum, cu celelalte filtre presupuse satisfăcute. Equity și vârf 300 EUR, prag cu tampon 216 EUR, spațiu 84 EUR, plafon pe factor 33,60 EUR. Expunere deja existentă pe factorul lui B de 21 EUR, în afara lui A. B cere 8 EUR risc pe unitate, minim și pas 1, maxim 1, avantaj 0,30 EUR, sigma 1, marjă 10 EUR, marjă utilizată 40 EUR, fără alte rezervări. Scor pozitiv, fără limitare statistică.

La 10:15, cu viitoarea intrare LONG A la 10:30, prin ipotezele E128 obținem următoarele valori.

| Preț viitor A | Risc A EUR | Volum maxim B după factor | Rezultat în calculul alocatorului |
|---:|---:|---:|---|
| 99 | 6,01 | 0,82375 | refuz |
| 100 | 5,01 | 0,94875 | refuz |
| 101 | 4,01 | 1,07375 | o unitate |

Același efect la SHORT cu prețurile inversate. Cu celelalte expuneri pe factor de la 18 la 23 EUR din cent în cent, la trecerea de la 100 la 101 pentru LONG sau la 99 pentru SHORT, se schimbă 100/501 decizii în fiecare sens. Intervalul este (20,59, 21,59] EUR. Control cu A pe alt factor, zero schimbări din 501 în fiecare sens. Distribuția grilei nu reprezintă frecvență de piață. Nu s-au rulat C# sau întregul lanț de filtre și nu s-a atribuit o execuție reală acestui efect.

Test de acceptare propus. Se modifică numai datele ulterioare momentului evaluat, inclusiv prețul, absența și validitatea primei deschideri. Se compară pe fiecare simbol intențiile, starea, marja, riscul, motivele de refuz și volumul înainte de momentul modificat. Rezervarea trebuie calculată din informațiile deciziei și păstrată până la execuție sau expirare. La execuție se reevaluează prețul, costul, conversia și protecțiile. Repetare după reconstrucția stării. Cost redus pentru test, mediu pentru integrare, ridicat pentru atribuirea economică prin replay pereche.

**E130 · P0 · Când poate apărea efectul E127.** MID inițial 100, slippage 0,5 bps, prețuri pozitive, rezerva fixă S și distanța inițială D. Pentru o mișcare favorabilă x față de intrare și stop fix, componenta distanței din minim depășește S când x > 1000 × S − D. La egalitate testul respectiv trece. Celelalte condiții se verifică separat. Testate ambele direcții, patru spreaduri și șase distanțe, exact la limită și cu încă 0,001 unități de preț.

| Spread | S | Avans la limită pentru D = 1 | D = 3 | D = 5 |
|---:|---:|---:|---:|---:|
| 0,002 sau 0,005 | 0,005 | 4 | 2 | 0 |
| 0,010 | 0,010 | 9 | 7 | 5 |
| 0,020 | 0,020 | 19 | 17 | 15 |

La D = 5 și spread mic, chiar un avans pozitiv foarte mic poate conta. Nu generalizăm la orice stop sau spread. Înainte de schimbări se separă contoarele FloorGuard pentru rezervă invalidă, date invalide și insuficiență de capital. În observator se compară cu actualizarea conservatoare a rezervei, fără diminuarea minimului.

**E131 · P1 · Comentariu neactualizat.** [CausalUnitEconomicsGovernance.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalUnitEconomicsGovernance.cs#L468) descrie la 468–469 cote de 15% din spațiu și 3,5% din equity pentru stop, 45% și 12,5% pentru stres. Configurația implicită din liniile 58–64 și 82–88 folosește 22% și 4,5%, respectiv 55% și 15%. La 300 EUR și multiplicator unu rezultă 13,50 și 45 EUR în cod, față de 10,50 și 37,50 EUR din comentariu. Limite individuale înaintea restricțiilor de factor, marjă și portofoliu. Divergență documentară. Nu demonstrează o relaxare față de mandat sau necesitatea modificării parametrilor. Test recomandat pe valorile efectiv transmise, inclusiv cu drawdown.

**E132 · P0 · Control de concentrare pentru E126.** Aceleași marcaje Donor, diferența dintre valoarea condiționată ulterioară și NET final. La pierdere de 0,10R în primele 15 minute, 11 perechi pe cinci zile de intrare. Δ +8,63792 EUR după o minută, din care GBPUSD +10,22819, EURJPY +0,99702, XAUUSD −2,58729. Fără GBPUSD rămân −1,59027 EUR. Cu observații la multipli UTC de cinci minute rămân șase perechi, +1,81665 EUR după un minut și +2,22885 după două. La pragul 0,05R și observații minutare, 58 de perechi dau −11,54707 EUR deși GBPUSD contribuie +24,10953. Rezultatul nu susține o regulă generală de închidere rapidă. Nicio selecție retrospectivă de simboluri. Pentru continuare se fixează înainte de evaluare aceleași praguri și ferestre pe alte intervale, cu costuri și cotații executabile. Se verifică separat efectul trecerii de la 11 la șase observații și cel al întârzierii pe perechi comune.

Ediția 26 păstrează verdictul UNDEMONSTRATED. Un singur registru independent activ în GitHub. Edițiile private cumulative documentează reproducerea.

## Ediția 27 · Ce explică diferențele observate între configurații

**E133 · P0 · Verificarea E127–E129 în rapoartele disponibile.** Recitire independentă a 16 perechi native_summary.json și wave2_custody_evaluation.json din [C1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740), [C2](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432), [C3 cu 17](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [C3 cu 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267). Toate patru arhivele corespund SHA-256 din metadatele GitHub. Am verificat sursele wave2eval la reviziile 9ad8674, ac240a1 și 0e85f67. Nu am deschis registrele sigilate.

Toate cele 16 rapoarte au failClosedRejections zero. Cele patru închideri FloorGuard provin exclusiv din C3 cu 25 de simboluri, 1 / 2 / 1 în M30 / M15 / M15 cu pauză. Nicio amânare FloorGuard raportată. Pentru E127, cel mult patru închideri directe prin acel mecanism pot fi investigate în aceste rapoarte, dintre care niciuna în C1 Macro. Cauza celor patru rămâne neidentificată. Nu este o limită asupra efectelor indirecte în EUR. În fiecare raport pendingCloseRegistered = pendingCloseExecuted, 270 în total incluzând controalele repetate. Niciun SKIP_UNEXECUTED_ACTIVE_CLOSE raportat. Acești indicatori privesc ieșirile. Nu acoperă momentul deciziei față de prima cotație pentru intrări. E129 demonstrează posibilitatea aritmetică, fără frecvență istorică măsurată. Cele 100/501 cazuri ale grilei nu reprezintă un procent de tranzacții afectate.

**E134 · P0 · Normalizare monetară C1.** În cele trei revizii, la 0,5 bps pe sens, baza echivalentă U este jumătatea sumei noționalelor intrărilor și ieșirilor convertite cu ratele folosite pentru slippage. U = 10.000 × slippage în EUR. La reducere se alocă proporțional slippage de intrare și se păstrează restul. Am reconciliat U din agregatele pe simbol cu totalul fiecărui raport la mai puțin de 0,001 EUR și NET la mai puțin de 0,00001 EUR. Raportul în bps = 10.000 × NET/U. Este ponderat cu expunerea executată în model. Nu reprezintă randamentul capitalului sau media simplă per semnal.

| C1 Macro | U EUR | BRUT EUR | Swap EUR | NET EUR | NET bps | NET fără swap bps |
|---|---:|---:|---:|---:|---:|---:|
| ETHUSD | 1.211,40 | −3,27 | −0,19 | −4,71 | −38,91 | −37,36 |
| SpotBrent | 1.581,85 | −1,26 | +5,86 | +3,87 | +24,48 | −12,58 |
| SpotCrude | 828,16 | −6,15 | +0,80 | −5,82 | −70,30 | −79,96 |
| Total | 3.621,40 | −10,68 | +6,47 | −6,66 | −18,40 | −36,28 |

BRUT total −29,49 bps înainte de costuri. Nicio reponderare strict pozitivă a celor trei rezultate BRUT pe simbol, păstrând traseele interne, nu poate inversa semnul. La SpotBrent rezultatul pozitiv depinde de swap în acest calcul. Shadow +20,3511 bps este media altei populații și altei metode de evaluare. Nu scădem direct mediile pentru a pretinde o eroare predictivă. Proba necesară urmărește aceleași semnale, ponderi, cotații, termene și costuri prin selecție, refuz și execuție.

**E135 · P0 · Ce schimbă pauza în C3.** În fiecare pereche M15, listele și digesturile provenance.inputs coincid între configurația fără pauză și cea cu 120 de minute. 15 intrări de proveniență la 17 instrumente, 41 la 25. În [configurații](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L167) orizonturile și pragurile afișate sunt comune, iar identitatea familiei și pauza diferă. Rapoartele nu stabilesc identitatea pozițiilor.

| Diferență cu pauză minus fără pauză | 17 simboluri | 25 simboluri |
|---|---:|---:|
| ΔNET portofoliu EUR | +5,02632 | +10,38293 |
| ΔNET ETHUSD EUR | +4,87536 | +8,08087 |
| Contribuția ETHUSD | 97,0% | 77,8% |
| ΔNET rest EUR | +0,15095 | +2,30206 |
| ΔNET SpotBrent și SpotCrude EUR | +0,15095 | +0,00340 |
| NET portofoliu cu pauză EUR | −6,3817 | −14,6826 |

În ambele universuri, ETHUSD trece de la 29 la 26 cicluri eligibile. U per ciclu urcă de la 74,11 la 101,72 EUR și respectiv de la 53,09 la 84,94 EUR. NET normalizat ETHUSD crește de la 37,50 la 48,91 bps și de la 10,44 la 43,87 bps. Pentru N = U × r, r = NET/U, descompunerea exactă ΔN = ΔU × media(r) + media(U) × Δr dă +2,14 și +2,74 EUR la 17, respectiv +1,82 și +6,26 EUR la 25 pe ETHUSD. Termenul U combină frecvență, volum, preț și conversie. Termenul r cuprinde și selecția momentelor. Este o identitate contabilă. Nu atribuie cauzal profitul pauzei. Cifrele ex-ETHUSD sunt diferențe contabile, fără realocare. Cele două campanii au aceeași fereastră, deci nu constituie confirmări independente.

**E136 · P0 · Extinderea afectează puternic și simbolurile comune.** În M30, schimbarea 17 → 25 aduce −20,32565 EUR. ETHUSD singur trece de la −4,64560 la −23,08242 EUR, adică −18,43682 EUR sau 90,7% din scăderea netă. Cele șase simboluri executate exclusiv în varianta extinsă contribuie −8,77682 EUR, iar celelalte simboluri comune în afara ETHUSD compensează circa +6,89 EUR. Pentru ETHUSD, U scade de la 4.594,53 la 2.235,80 EUR, BRUT de la +1,06 la −20,08 EUR, NET de la −10,11 la −103,24 bps. Rulajul mai mic a atenuat contabil pierderea. Volumul individual nu poate fi dedus din U. Diferența privește și selecția sau traseul pozițiilor. În provenance.inputs, 14 din cele 15 fișiere inițiale își păstrează digestul, inclusiv annual-ticks.bin.gz. Manifestul suplimentar diferă. Egalitatea integrală a tarifelor pe simbol rămâne neverificată.

Prioritate pentru prima divergență ETHUSD în M30 și primul semnal suprimat în M15. Pe intrări sincronizate se compară starea predictorului și suportul pe clasă, costurile, candidații, scorurile, filtrele, marja, volumul și ieșirea. Se separă extinderea informațională de cea monetară și pauza după emitere de pauza după execuție. Se respinge explicația prin volum dacă divergența apare înaintea dimensionării. Cost mic pentru compararea identificatorilor, mediu pentru observator în memorie, ridicat pentru replay pereche. Fără eliminarea retrospectivă a simbolurilor sau relaxarea protecțiilor.

**E137 · P1 · Metadate contradictorii despre vârful equity.** În toate cele 16, activeDecisionGates.observeIntrabarFloatingPeak și textul MFE_INTRABAR_PEAK indică true, iar intrabarMfePeakObserved indică false. În [MarkEquity](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1711) vârful folosește seria simultană la închidere M5. Favorabilul este urmărit separat și valoarea adversă intră în evaluarea conservatoare. Cele trei revizii apelează dualDd.Observe(close, adverse). În 16/16, ddPeakOnExactPathEur coincide cu maxCloseEquityEur la 0,000001 EUR, iar maxFavorableEquityEur diferă. Defect de raportare confirmat, fără dovadă că extrema favorabilă a fost folosită eronat la DD. Raportarea trebuie derivată din politica executată și verificată cu o bară având extremă favorabilă diferită de închidere.

**E138 · P1 · Control pe aceleași poziții pentru E132.** Donor, pierdere 0,10R în primele 15 minute. Din +8,63792 EUR la cadență minut și evaluare după un minut, +5,27682 aparțin celor cinci cazuri absente pe grila de cinci minute. Cele șase comune trec de la +3,36109 la +1,81665 EUR, din care fără GBPUSD rămân −5,11942 EUR pe grila rară. La întârziere de două minute, cele șase comune dau +2,26494 și +2,22885 EUR. Marcaje condiționate, fără execuții noi. Compoziția eșantionului contează. Nu se validează o regulă generală de închidere rapidă.

Verdict UNDEMONSTRATED. Fără compilare .NET, modificare de motor sau activare operațională.

## Ediția 28 · Unde se despart traseele C3

**E139 · P0 · Localizarea în timp.** Recalculate cu Decimal cele 49 de săptămâni din fiecare pereche [17 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [25 simboluri](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), revizia 0e85f67, arhive cu SHA-256 confirmate. [Agregarea](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/mxm_wave2_custody_eval.py#L2551) folosește săptămâna ISO UTC a ieșirii. Diferențe 25 minus 17, inclusiv săptămânile parțiale pentru reconcilierea NET. Nicio schimbare HARD21. Prima diferență observabilă în NET sau cicluri eligibile la această rezoluție poate fi ulterioară divergenței deciziilor.

| Configurație | Prima săptămână diferită | ΔNET atunci EUR | Săptămâni diferite | ΔNET pe interval EUR |
|---|---|---:|---:|---:|
| Control | 2024-W44 | −7,34688 | 13 | −39,80782 |
| M30 | 2024-W46 | −2,40561 | 21 | −20,32565 |
| M15 | 2024-W50 | +0,94428 | 15 | −13,65753 |
| M15 cu pauză | 2024-W50 | +0,94428 | 14 | −8,30092 |

M30 în W45 are în ambele variante șase cicluri eligibile, trei reduceri și −18,37265 EUR. În W46 apar două închideri eligibile numai la 25. În W47 numărul reducerilor trece de la șase la zero. În ambele perechi M15, până la W49 inclusiv există șapte închideri eligibile. În W50 la 25 apar trei închideri eligibile și trei reduceri, la 17 zero. În W51 fiecare configurație M15 are cinci închideri eligibile. Reducerile trec de la două la zero, iar NET de la +0,09149 la −2,08249 EUR. Controlul primei divergențe trebuie să includă pozițiile și starea anterioare săptămânii respective.

**E140 · P0 · Legătura ETHUSD–H8 fără acces la poziții individuale.** În cele șase brațe Trend, terminalEndOfWindowPositions este zero. Am reconciliat numărul de reduceri cu PARTIAL_ACTIVE_REDUCE, contorul managerului, sumele pe simbol și pe săptămână și diferența dintre fragmente și cicluri eligibile pe orizont. Câmpul terminalReconciledPositions desemnează aici reducerile. Un ciclu poate avea mai multe reduceri.

M30 la 17 are 35 reduceri, 31 pe ETHUSD și 20 pe H8. Prin incluziune–excluziune, între 16 și 20 sunt simultan ETHUSD și H8. La 25 rămân patru reduceri, trei pe ETHUSD și zero pe H8. Pe H8 ciclurile eligibile cresc de la 45 la 60, NET scade de la +11,91907 la −1,68450 EUR. În 2025-W19–W22, la 17 sunt 25 reduceri. Cel puțin 21 sunt pe ETHUSD și cel puțin șase sunt simultan ETHUSD și H8, deoarece 31 + 20 + 25 − 2 × 35 = 6. La 25 dispar toate reducerile în acele săptămâni. NET al întregului portofoliu în fereastră trece de la +9,32895 la +0,86641 EUR. Aceste limite stabilesc concentrarea evenimentelor. Nu identifică profitul incremental al unei reduceri.

**E141 · P0 · Cât de des putea managerul să reducă.** [Alocatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L95) cere minimum opt închideri în 56 zile pentru activarea protecției statistice. [Evaluatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1641) pornește cu closedIr gol. Numai închiderea integrală adaugă un rezultat. Înainte de a noua admitere nu pot exista opt închideri. În fiecare braț ADMIT plus ADMIT_BREAKER_MIN_VOLUME reconciliază intrările. Eliminând primele opt admiteri în ordine de decizie, rezultă următoarele frecvențe ale minimului impus.

| Configurație | 17 simboluri | 25 simboluri |
|---|---:|---:|
| M30 | 132/152 = 86,84% | 179/180 = 99,44% |
| M15 | 133/134 = 99,25% | 177/178 = 99,44% |
| M15 cu pauză | 110/114 = 96,49% | 141/146 = 96,58% |

La M30 extins rămâne cel mult o admitere după primele opt care ar fi putut avea volum suficient pentru o reducere. Minimul contractual nu permite simultan un fragment și un rest legale. O admitere obișnuită poate și ea ajunge la minim. Nu știm câte volume s-ar fi schimbat fără această constrângere. Acest calcul nu identifică pozițiile, nu demonstrează că impunerea minimului a cauzat pierderile și nu justifică relaxarea protecției.

**E142 · P0 · Filtrul statistic și calendarul.** Chiar la începutul W47 din 2024, M30 are șase închideri în universul restrâns și opt în cel extins. La începutul W51 M15 are șapte, respectiv zece. Numai universul extins poate avea protecția deja activă în acele momente. Pragul numeric este necesar, insuficient fără media și dispersia serială a IR. În 2025-W39, pentru o decizie din săptămână înainte de unica închidere eligibilă, ultimele 56 de zile includ cele șapte săptămâni complete W32–W38 și o parte din W31. M15 la 17, cu și fără pauză, are între 3 și 6 închideri, astfel că protecția statistică nu se poate activa atunci. La 25 intervalul este 6–11 fără pauză, 3–8 cu pauză. Numerele săptămânale nu localizează momentul intrării sau starea efectivă a filtrului.

**E143 · P0 · Verificarea explicației prin semnal.** Acoperirile raportate pentru cele 17 instrumente comune coincid, la fel agregatele de bare și tickuri pentru cele 13 de bază. Nu apare un instrument crypto nou. [Motorul intraday](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L590) folosește modele separate prin clasă, orizont și regim. [Autoritatea executivă](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L271) transmite toate barele informaționale motorului și aplică eligibilitatea monetară semnalelor rezultate. Pentru fiecare pereche 17/25 sunt identice atât EffectiveObsByHead H4/H8, cât și numerele de candidați emiși pentru CryptoCfd, EnergyCfd, MetalCfd și FxMajor. CryptoCfd are 380/380 în M30, 214/214 în M15, 109/109 cu pauză. Ipoteza reducerii numărului total de semnale crypto prin extindere este infirmată în aceste agregate. Egalitatea numerelor nu dovedește egalitatea semnalelor ETHUSD, a scorurilor, a prețurilor sau a momentelor.

**E144 · P0 · Pauza și concentrarea.** La M15 fără pauză, diferențele 25 minus 17 în 2024-W51 și 2025-W39 însumează exact la precizia raportată ΔBRUT −6,9579025580 EUR, ΔNET −6,4519891025 EUR, zero diferență de cicluri eligibile și cinci reduceri mai puțin. Toate patru coincid cu diferențele anuale ETHUSD. Cu pauză, diferența anuală ETHUSD se abate de la suma acelor săptămâni cu −0,5422986890 EUR NET. Coincidența nu permite identificarea tranzacțiilor.

În ambele universuri, prima diferență săptămânală între M15 cu pauză și M15 fără pauză apare în 2025-W01. La 17, în W29 și W30 apar cinci reduceri suplimentare și ΔNET +5,52104 EUR. În restul perioadei ΔNET este −0,49473 EUR. La 25, în W29, W30 și W39 apar opt reduceri suplimentare și ΔNET +8,57900 EUR. Restul perioadei +1,80393 EUR. Aceste ferestre sunt alese retrospectiv prin schimbarea numărului de reduceri. Diferența dintre efectele pauzei în cele două universuri este +5,35661 EUR. W15 și W39 contribuie împreună +6,05198 EUR, celelalte săptămâni −0,69537 EUR. Nicio dovadă de avantaj stabil prin pauză.

**E145 · P0 · Proba de separare.** În replay izolat, observator determinist pe decizie, verificarea primei nepotriviri se face în această ordine. Semnal ETHUSD înainte de filtrare, eligibilitate, oportunități concurente, istoric de închideri și prag statistic, volume permise de fiecare limită, volum ales, posibilitate legală de reducere, decizie și execuție. Se prioritizează M30 W45–W47 și M15 W49–W51 din 2024, apoi M30 W19–W22 și M15 W39 din 2025. Ferestrele necesită starea acumulată anterior. Nu se repornește capitalul. Se calculează în paralel numai pentru diagnostic volumul anterior impunerii minimului, fără plasare. Dacă este tot minim sau insuficient pentru reducere, acea explicație se elimină local. Dacă semnalul diferă deja, se urmăresc intrările, conversia și modelul înainte de alocare. Dacă volumele coincid, se compară oportunitatea și politica de ieșire. Cost mic pentru agregate, mediu pentru contoare și comparația în memorie, ridicat pentru replay pereche. Fără modificarea protecțiilor, fără stocare persistentă în produs și fără inferențe de calificare din aceste ferestre.

Ediția 28 reprezintă analiză de rapoarte, cod și recalculări locale. Fără desigilare, compilare .NET sau execuții operaționale. Verdict UNDEMONSTRATED.

## Ediția 29 · Ce învață sistemul după reducerea unei poziții

**E146 · P0 · Verificarea R04 după #1275.** În [evaluator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L1763), închiderea adaugă la closedIr numai NET terminal împărțit la sigma rămasă, cu zero dacă sigma nu este pozitivă. Reducerea contabilizează deja suma în numerar, mărește RealizedSoFarEur și [redimensionează sigma](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L572). Aceeași listă deservește deciziile suborare și orare. La ieșiri eligibile cu noțional pozitiv, calibratorul primește BRUT terminal, iar adaptorul NET și BRUT terminale în puncte de bază, raportate la unitățile rămase. Pentru fracția finală f și sigma inițială S pozitivă, IR ciclu = f × IR terminal + NET parțial cumulat / S. Adăugarea NET parțial peste sigma rămasă ar umfla modulul rezultatului complet cu factorul 1/f. Statisticile răspund unor întrebări diferite. Trebuie precizat dacă se estimează rezultatul unei poziții gestionate sau al unităților ținute până la final.

**E147 · P0 · Reconciliere în EUR.** Recalcul din native_summary.json, [C3 restrâns](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [extins](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), revizia 0e85f67. În toate cele opt cazuri fullExitOnlyNetEur + partialReductionNetEur reproduce netEur cu eroare sub 10⁻¹⁸ EUR înainte de rotunjire.

| Configurație | Terminal 17 → 25 | Reduceri 17 → 25 | NET total 17 → 25 |
|---|---:|---:|---:|
| Control | −9,577 → −42,638 | +10,537 → +3,791 | +0,961 → −38,847 |
| M30 | −29,918 → −30,475 | +20,802 → +1,033 | −9,116 → −29,442 |
| M15 | −21,681 → −31,516 | +10,273 → +6,451 | −11,408 → −25,066 |
| M15 cu pauză | −20,415 → −28,099 | +14,034 → +13,417 | −6,382 → −14,683 |

M30 pierde 19,76927 EUR în componenta parțială și 0,55638 EUR în cea terminală. Prima reprezintă 97,26% din deteriorare. Pentru M15 cu pauză contribuția parțială este doar 0,61690 EUR din 8,30092. Ipoteza unei cauze contabile dominante comune tuturor brațelor nu rezistă. La control 17 semnul agregat se inversează. Sumele EUR nu dau semnul statisticii normalizate. Eliminarea reducerilor ar schimba volumul la ieșire și traseul ulterior. Niciuna dintre diferențe nu este profit recuperabil demonstrat.

**E148 · P0 · Test istoric separat.** Am reconciliat din nou 978 de cicluri cu 1.013 fragmente E107. Pentru fiecare dintre cele trei istorii separat, transcriere Python a [formulei HAC](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L106), fereastră 56 zile, minimum opt, Bartlett cu patru decalaje, limita inferioară sub −0,02. La fiecare OriginAt distinct din intrările observate am inclus doar rezultate disponibile strict anterior, excluzând și limita inferioară a ferestrei. În lipsa sigma C3 am folosit InitialRiskEur drept substitut R. A = NET ciclu / R, B = NET final / R, C = NET final / (f × R). Este un test de sensibilitate cu traseul fix, fără recompunerea ordinelor. Nu reproduce stările reale C3.

| Istorie | Momente evaluabile | Activ doar în A față de C | Activ doar în C față de A |
|---|---:|---:|---:|
| Donor | 157 | 5 | 1 |
| Search | 283 | 0 | 1 |
| Calibrated | 322 | 0 | 4 |

La Donor P20505 limitele A, B, C sunt −0,0199564, −0,0176363 și −0,0213246. Aici trecerea pragului apare la redimensionarea numitorului. Pe toate rândurile eligibile, cu intrări simultane numărate separat, A și C diferă la 15/925 origini și 13/925 deschideri efective. Includerea rezultatelor disponibile exact la momentul evaluării păstrează aceste numărători.

**E149 · P0 · Încercare de infirmare.** Cele 11 diferențe din 762 de perechi istorie–moment se concentrează în octombrie 2024. Ferestrele se suprapun și istoriile reutilizează piața. Inversarea ordinii la egalitate de timp păstrează numărătorile. Înlocuind R cu 0,5R sau 2R în ambele formule la prag fix, rămân patru, respectiv o diferență. Aceste scări sunt teste de stres, fără calibrare. Efectul poate opera în ambele direcții. Frecvența și beneficiul economic în C3 rămân necunoscute.

**E150 · P0 · Corecție de interpretare pentru E145.** Un minim natural identic elimină doar diferența de volum. [Filtrul XIX-A](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalUnitEconomicsGovernance.cs#L391) primește starea protecției chiar dacă volumul coincide. Fără supliment DD, la cost c în puncte de bază, pragul BRUT este max(1,6c, c+2) normal și max(2c, c+3,5) protejat. Se verifică și valorile EUR și NET per lot minim / pierdere maximă estimată ≥ 0,015. Cu noțional minim 10.000 EUR, risc WCL 100 EUR, cost 3 și BRUT 6 puncte de bază, raportul este 0,03. Testul normal trece, cel protejat respinge pentru NET 3 sub 3,5. Cu BRUT 7 trec ambele. Test izolat al filtrului, fără ordin.

În M30 17 → 25 am numărat 132 → 179 admiteri protejate la minim, 6 → 13 respingeri de scor și 49 → 85 respingeri la pragul economic protejat. Zero pași ddThrottleActiveSteps raportați. Cele 85 includ și posibile eșecuri la pragul obișnuit. Rapoartele nu dau limitele brute per candidat necesare pentru identificarea minimului natural.

**E151 · P0 · Proba următoare.** Înainte de a modifica dimensionarea trebuie separate efectele asupra scorului, volumului și eligibilității economice. Pe aceeași stare se compară decizia reală cu pragul normal la același volum și cu volumul natural calculat din limitele E145, exclusiv ca diagnostic. Se păstrează distinct IR terminal și IR complet cu sigma inițială, BRUT și NET cumulate, conversiile și noționalul inițial. Un singur eveniment matur la închiderea integrală, fără a recredita numerarul sau HARD21. Cost constant de agregare pe poziție, cu reconstrucție după restart de demonstrat în Cloud. Teste obligatorii pentru zero, una și mai multe reduceri, reversări de semn, rest minim, costuri, închideri simultane și paritate. Dacă lipsesc diferențele de decizie înaintea primei divergențe, această explicație se elimină local. Se păstrează toate protecțiile și verdictul UNDEMONSTRATED.

## Ediția 30 · Volumul transmis managerului și măsurarea ciclului

**E152 · P0 · Un caz identificabil din agregate.** În [C3 cu 17 instrumente](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468), M15 cu și fără pauză, 2025-W39 are trei reduceri și o singură închidere integrală, W40 zero fragmente. În ambele brațe toate intrările se închid, iar toate ieșirile în afara ciclurilor eligibile sunt reduceri. Cum o reducere precedă obligatoriu închiderea integrală, cele trei din W39 aparțin aceleiași poziții în fiecare braț. Singurul simbol cu cel puțin trei reduceri pe tot intervalul este ETHUSD. Unicul orizont este H4. BRUT +4,9924348085 EUR, costuri 0,1842056314 și NET +4,8082291771 sunt valorile săptămânii. Ele nu separă rezultatul fiecărui fragment și nu exclud prin ele însele o reducere anterioară.

În [C3 cu 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), M15 fără pauză are o închidere fără reduceri în W39, NET +0,5302118185 EUR. Cu pauză are trei reduceri și o închidere, NET +4,2780173586 EUR. Suma acestor două rezultate alternative coincide cu NET restrâns la precizia raportată. Pentru BRUT și costuri abaterea este 10⁻¹⁰ EUR. Această coincidență este o pistă pentru compararea momentelor și volumelor. Nu se însumează capitalurile. Simbolul extins cu pauză poate fi ETHUSD sau AMD.US pe baza acestor numărători.

**E153 · P0 · Limită asupra volumului natural.** [Managerul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L280) încearcă 50% la ambele declanșatoare. Dacă minimul este un pas, din n pași rămân ceil(n/2). Pentru trei reduceri succesive sunt necesari cel puțin cinci pași, de exemplu 5 → 3 → 2 → 1. Opt pași ar produce fragmente 4, 2, 1, 1 și nouă ar produce 4, 2, 1, 2. Nu atribui aceste volume rulărilor. Independent de grilă, trei reduceri plus restul cer cel puțin patru minime inițiale. În traseul inspectat fără suplimentare, pozițiile E152 cu trei reduceri provin deci din admiteri obișnuite. Este infirmată local explicația prin volum minim impus pentru acele poziții. Absența unei reduceri în celălalt braț nu identifică motivul.

Pentru candidat fix și fără protecția activă, [alocatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L646) limitează volumul la minimul dintre 1,6 × spațiu de risc × NET unitar anticipat / (ln(20) × sigma unitară²), capacitatea totală, cea pe factor, marja și maximul deja plafonat. La capital și vârf de 300 EUR fără expuneri sau penalizare, spațiul este 84 EUR, plafonul de stop 13,50 EUR, cel de stres 45 EUR, cel pe factor 33,60 EUR, marja 150 EUR. Pentru minimum cinci pași identici cu minimul, riscul de stop per pas trebuie să fie cel mult 2,70 EUR, riscul pe factor cel mult 6,72 EUR și marja cel mult 30 EUR. Condiții necesare în acest exemplu. Dublarea sigma la același avantaj reduce volumul dat de prima formulă la un sfert. Lărgirea stopului poate limita separat volumul. Nicio propunere de rotunjire în sus.

**E154 · P0 · Extinderea R01 la admiteri.** [Bucla suborară](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2339) adaugă marja și ca pending, și la marja folosită. Pentru al doilea candidat, dacă înaintea seriei rămân 60 EUR, prima rezervare este 25 EUR și pasul următor costă 10 EUR marjă, cu celelalte limite permisive rezultă trei pași la contabilizare unică și unul la dublare. Ambele admiteri pot apărea ca ADMIT. Numai prima permite o reducere.

Test Python izolat al componentei de marjă, disponibil întreg 1–150 EUR, prima rezervare 1 până la disponibil, marjă pe pas 1, 2, 5, 10 sau 20 EUR, minim un pas, maxim zece. Din 56.625 combinații fără protecție, 19.353 rezultate identice, 25.764 respingeri suplimentare, 9.302 volume reduse cu divizare încă posibilă și 2.206 admiteri coborâte la un singur pas. Cu minim impus dispar schimbările dintre volume admise, rămân 25.764 respingeri suplimentare. Grila nu estimează frecvențe de piață. În cele șase brațe Trend am găsit numai două REJECT_MARGIN_CAP, ambele M30 restrâns. Nu se știe dacă provin din dublare. Testul cere urmărirea inclusiv a admiterilor simultane.

**E155 · P0 · Altă diferență între căile de alocare.** [Suborar](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2297), BuildSubCand este apelat la volumul minim. Costul unitar estimat este apoi multiplicat cu volumul ales. Comisionul la intrarea executată este calculat la volumul real. [Orar](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L3142), comisionul minim declanșează o căutare iterativă și verificarea volumului final. Exemplu sintetic cu comision pe sens max(0,20 EUR, 0,02 × volum), BRUT unitar 0,20 EUR și alte costuri zero. La cinci unități NET calculat cu tariful unitar de la minim este −1 EUR, față de +0,60 EUR la tariful aferent volumului. Demonstrează dependența de tarif, fără a garanta admisibilitatea. ETHUSD are comision agregat zero în brațele E152. Nu există suport pentru a atribui acestui mecanism diferența ETHUSD. Verificarea se prioritizează pe instrumentele cu tarife neliniare confirmate.

**E156 · P0 · Defect de raportare reprodus.** [Agregarea pe simbol](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/mxm_wave2_custody_eval.py#L2588) adaugă fiecare fragment în nets și wins. [Media, winRate și irPerCycle](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/mxm_wave2_custody_eval.py#L2632) folosesc fragmentele. În opt brațe C3, 1.108 cicluri și 128 reduceri, 21 dintre cele 61 de combinații active simbol–braț au fragmente suplimentare. Am verificat toate mediile raportate. Cum în aceste brațe toate intrările sunt închise și eligibile, media pe ciclu se recuperează din NET total / închideri eligibile. Această scurtătură nu este generală.

| ETHUSD | Medie raportată EUR | Medie pe ciclu EUR | Fragmente / cicluri |
|---|---:|---:|---:|
| M30 restrâns | −0,059559 | −0,098843 | 78 / 47 |
| M15 restrâns | +0,223857 | +0,277891 | 36 / 29 |
| M15 restrâns cu pauză | +0,340374 | +0,497469 | 38 / 26 |
| M15 extins cu pauză | +0,269103 | +0,372605 | 36 / 26 |

O singură inversare strictă a ordinii după media NET în comparațiile între simboluri din același braț. La M15 extins cu pauză SpotCrude trece de la −0,205315 la −0,213366 EUR, iar JPM.US rămâne −0,212531 EUR. Efect mic, demonstrat în raport. Nu dovedește folosirea acestor medii de către decizia de tranzacționare. Totalul NET și numărătoarea HARD21 rămân neschimbate.

**E157 · P0 · Limitele reconstrucției și proba de acceptare.** Cu W fragmente pozitive, P reduceri și N cicluri complete, numărul ciclurilor pozitive este între max(0,W−P) și min(W,N), deoarece fiecare reunire reduce numărul câștigurilor cu cel mult unu. Pentru ETHUSD M15 restrâns cu pauză, 24/38 fragmente pozitive permit între 12 și 24 câștiguri din 26. Nici rata exactă, nici dispersia pe ciclu nu se pot deduce doar din aceste agregate. Control separat pe E107, rata pe fragmente → cicluri este 63,96% → 63,68% Donor, 47,04% → 46,52% Search, 46,02% → 46,17% Calibrated. Sensul distorsiunii diferă.

Se recomandă două agregări explicit separate în evaluator, pe execuție și pe identificator de poziție, cu recunoașterea ciclului la închiderea integrală și păstrarea fluxurilor la datele lor. Test de invariabilitate la împărțirea aceleiași ieșiri cu totaluri economice neschimbate. Media, rata și IR pe ciclu trebuie să rămână identice. Cost liniar în fragmente, stare proporțională cu pozițiile deschise în flux ordonat. Pentru alocare, compararea în paralel a marjei unice și a tarifării la volumul ales, cu toate limitele de stop, stres, DD și marjă reverificate. Fără schimbări de cod sau activare. Efectul asupra profitabilității rămâne nedemonstrat.

## Ediția 31 · Reverificarea probelor și amplitudinea economică

**E158 · Controlul afirmațiilor E146–E157.** Pe main 0e85f67 am comparat din nou obiectele Git pentru [Program.cs](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2233), [alocator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L624), [motorul intraday](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L157) și [agregare](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/mxm_wave2_custody_eval.py#L2632). Reluările scripturilor edițiilor 29 și 30 reproduc ieșirile salvate. Repetarea aceluiași calcul verifică reproducibilitatea, dar poate păstra aceeași greșeală. Am adăugat două controale diferite.

1. E154. Pentru fiecare disponibil F, rezervare P și marjă pe pas m, am numărat direct câte valori j din 1…10 satisfac F ≥ kP + jm, cu k=1 sau 2. Aceeași distribuție în 56.625 cazuri, inclusiv 2.206 treceri de la cel puțin două unități la una singură. În cod, după prima admitere suborară, aceeași marjă apare în subUsedMargin și în expunerea Pending. Contractul Evaluate definește usedMarginEur pentru Held. Discrepanță de implementare verificată static și aritmetic. Nu am rulat binarul .NET. Pentru confirmarea efectului local se caută un al doilea candidat care ajunge la Evaluate în aceeași serie și pentru care limita de marjă schimbă efectiv rezultatul. Dacă o altă limită este deja mai restrictivă sau nu există al doilea candidat, diferența poate fi zero.
2. E156. În [50721079468](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [50725210267](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), pentru fiecare braț am pornit separat de la admittedEntries, executedPartialReductions, terminalEndOfWindowPositions și totalReconciledCycles native. Zero poziții lichidate la limita finală. Totalurile se reconciliază cu 1.108 admiteri, 128 reduceri, 1.236 fragmente. În 21/61 combinații active simbol–braț numitorii diferă. Media raportată × numărul fragmentelor reproduce NET la mai puțin de 10⁻⁸ EUR în toate cele 61. Precizare importantă pentru contestare. În Python, closed și hard21EligibleClosed sunt același contor hard21_total, deci egalitatea lor singură nu este probă independentă. Pentru reporting, defectul este interpretarea unor indicatori pe fragmente drept indicatori pe poziție. Nu am demonstrat folosirea lor la execuție.

**E159 · Limitele probelor și corecții de formulare.** În E31 cele 89 de ieșiri din familia STOP se descompun în 87 STOP și 2 STOP_GAP. În E147 inversarea semnului este agregată pe braț. Nu identifică individual o poziție C3 câștigătoare cu ultimul fragment negativ. În E152 identificarea ETHUSD este susținută în brațele restrânse. Comparația 17/25 nu identifică aceeași intrare. În E154 numărul 2.206 provine dintr-o grilă sintetică, fără estimare de prevalență. În E155 exemplul cu cinci unități compară tarife ipotetice, fără a demonstra că alocatorul ar fi ajuns la acel volum. E148–149 folosesc risc istoric în locul sigma și nu măsoară activări efective C3. Acest control este punctual, fără certificarea exhaustivă a edițiilor precedente.

**E160 · P0 · Ce limitează de fapt semnalul Trend.** Configurațiile M30, M15 și M15 cu pauză suprascriu la 8 raportul minim ATR/cost, față de valoarea implicită 6. [La emitere](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L635), ATR_H ≥ 8 × max(cost,1 bp), iar BRUT anticipat − 0,5 × eroare standard − cost trebuie să fie pozitiv. Scorul împarte această diferență la max(cost,1 bp). Distanța de stop în bps la MID de decizie este min(500,max(15,2 × sigma_H)). La execuție distanța absolută se aplică prețului de umplere. ATR nu estimează direcția, iar scorul nu împarte avantajul la distanța de stop. La intrare costul se recalculează. Filtrul NET/WCL din E30 rămâne separat.

Test de formule cu ATR_H 40, cost identic la cele două filtre 5, BRUT 15, eroare standard 4, WCL echivalent 600 bps, fără supliment DD. Avantajul NET este 10 bps, limita inferioară 8 bps, NET/WCL 1,667%. Aceste inegalități sunt satisfăcute inclusiv la pragurile protejate.

| Sigma H în bps | Stop în bps | NET estimat / distanță stop | Volum teoretic din termenul cu sigma față de primul caz |
|---:|---:|---:|---:|
| 25 | 50 | 20% | 100% |
| 50 | 100 | 10% | 25% |
| 100 | 200 | 5% | 6,25% |
| 250 | 500 | 2% | 1% |
| 350 | 500 | 2% | 0,51% |

La plafonul de stop, sigma poate continua să micșoreze volumul calculat. Exemplu condiționat cu ceilalți operanzi fixați. Nu presupune că modelul generează simultan aceste valori, că toate limitele permit volumul sau că raportul reprezintă un TP. În plus, testul nu justifică un prag universal de 0,10R. Pentru măsurarea frecvenței reale trebuie recuperate la fiecare decizie comună estimarea, eroarea, costurile, sigma, stopul, WCL, plafoanele și volumul executat.

**E161 · P0 · Test pe intrări istorice comparabile.** Pe [Donor](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation) am separat cele 158 de estimări FROZEN la termen E117. Cheia este perechea RequestedAt și AuthorityEnd. Pentru P24429 și P25095 cererea urmează originii semnalului cu 513 și 45 ms. Ambele rămân în afara perechilor. Rezultă 102 cazuri singulare, 25 de perechi și două grupuri de trei. În fiecare grup multiplu am luat doar extremele MeanEur / InitialRiskEur. În total 27 comparații în opt zile UTC. Estimările la revalidarea umplerii pot fi disponibile la milisecunde diferite. Aceasta este o verificare retrospectivă între intrări deja admise, fără posibilitatea demonstrată de a alege anticipat una dintre ele.

| Indicator | Raport estimat mai mare | Raport estimat mai mic |
|---|---:|---:|
| Suma MeanEur | +81,59324 EUR | +17,54108 EUR |
| NET final cumulat | −10,58504 EUR | +1,66929 EUR |
| Suma NET final / risc inițial individual | −0,81320 | −0,46987 |
| Comparații câștigate în EUR | 13 | 14 |
| Comparații câștigate după normalizarea la risc | 14 | 13 |

Pentru comparația intermediară folosim NET final dacă poziția era închisă, altfel FloatingLiquidationEur minus comisionul de intrare. Fără reduceri până la termen. Pentru 5, 15, 30 minute am folosit minutul întreg anterior reperului, cu 15 secunde înainte. Grupul superior câștigă 10/27 la fiecare reper. Pe minutul întreg următor, cu 45 secunde după reper, rezultă 10, 10 și 9. La termen exact de o oră, 13/27, sume −13,87499 și −0,70669 EUR. Numai șapte comparații au ambele poziții încă observabile prin marcaj la termen. Valorile mixte măsoară traseul gestionat, fără reconstrucția prețului după închidere.

**E162 · P0 · Infirmarea concluziei că ordinea trebuie inversată.** Diferența finală în EUR între extremele E161 este −12,25433. Dacă eliminăm pe rând fiecare zi, rămâne între −17,15240 și −0,32100. Dacă eliminăm perechile cu EURUSD, cele zece rămase dau +0,84169 EUR. La ordonare după MeanEur direct, suma NET este −5,06058 față de −5,72498 EUR. Chiar și semnul depinde de criteriu și instrumente. Nu se poate susține superioritatea generală a semnalelor cu scor mic. Pozițiile se suprapun, piețele sunt corelate, iar comparația nu controlează toate diferențele de cost, risc sau volum. Donor nu validează și nu infirmă direct motorul C3. Prioritate pentru verificarea pe candidați concurenți cu același timp de decizie, marcaje la orizont inclusiv după ieșire și evaluare pe perioade nefolosite la selecție. Nicio modificare a protecțiilor.

## Ediția 32 · Ordinea la cerere, riscul și momentul pierderii

**E163 · P0 · Control temporal pentru E161.** Pe [arhiva anuală Donor](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation), aceleași 27 grupuri multiple în opt zile UTC. Am repetat ordonarea folosind exclusiv câmpurile JOINT_REQUEST_OPEN disponibile la cerere. Am verificat timpul cererii, originea prognozei cel târziu la cerere, simbolul, sensul și volumul. Comparație retrospectivă a extremelor între poziții admise, fără a presupune că algoritmul alegea una singură. Diferențe superior minus inferior, în EUR. La termen folosesc rezultatul deja închis sau valoarea de lichidare după comisionul de intrare, ca în E161.

| Criteriu | Victorii finale în EUR | Diferență la o oră | Diferență finală |
|---|---:|---:|---:|
| MeanEur / InitialRiskEur la umplere, E161 | 13/27 | −13,16830 | −12,25433 |
| LowerMeanEur / RiskEur la cerere | 13/27 | −13,88666 | −13,94001 |
| LowerLog la cerere | 14/27 | −15,05591 | +0,66440 |
| LowerMeanEur în EUR la cerere | 14/27 | −15,05591 | +0,66440 |

În aceste grupuri ultimele două criterii dau exact aceleași extreme. La trecerea de la E161 la raportul disponibil la cerere se schimbă două comparații. Trecerea de la acest raport la LowerLog inversează trei perechi. Diferența dintre rezultatele celor două clasamente este +14,60441 EUR, dintre care +13,27533 provin din inversarea P30944/P30942. Schimbarea semnului unei comparații dublează diferența dintre cele două poziții. Nu este profit recuperabil. Niciuna dintre ordonări nu este validată pentru implementare.

**E164 · P0 · Separări contabile independente, fără a aduna efectele între ele.** Pentru LowerMeanEur / RiskEur la cerere, grupul superior are BRUT −3,67803, costuri 8,68475 și NET −12,36278 EUR. Grupul inferior are +4,54451, 2,96728 și +1,57723 EUR. Din diferența NET de −13,94001, contribuția BRUT este −8,22254 și costurile suplimentare −5,71747. Grupul superior depășește cel inferior de 15 ori la BRUT și de 13 ori la NET. Costurile schimbă câștigătorul în patru comparații, trei într-un sens și una invers. La termen diferența era deja −13,88666. Variația relativă ulterioară este −0,05335 EUR, deși contribuțiile individuale pot fi mari și opuse.

Pentru aceeași ordonare, mediana InitialRiskEur la umplere este 25,80501 față de 6,39489 EUR. Definim r = risc inițial și z = NET final / r. Pentru fiecare pereche A, B verificăm identitatea NET_A − NET_B = (r_A+r_B)(z_A−z_B)/2 + (r_A−r_B)(z_A+z_B)/2. Sumele sunt −8,84205 EUR pentru diferențele de rezultat pe unitate de risc ponderate cu riscul mediu și −5,09796 EUR pentru diferența de risc ponderată cu randamentul mediu în R. Reziduu pe pereche sub 10⁻¹⁸ EUR. Aceste componente nu sunt estimări cauzale. R diferă și în funcție de instrument și stop. Înlocuind ponderile comune cu minimul sau maximul riscurilor din fiecare pereche, diferența ponderată rămâne negativă, −3,98323 sau −13,70086 EUR. Nu s-au construit ordine la volume fracționare.

**E165 · P0 · Încercare de infirmare.** Pentru clasamentul la cerere după raport, eliminarea oricărei singure comparații lasă diferența NET între −18,73308 și −5,81510 EUR. Eliminarea simultană a celor mai negative două perechi, P25943/P25945 și P22265/P22267, o mută la +1,45344 EUR. Alegerea lor este retrospectivă și măsoară concentrarea. Eliminarea EURUSD lasă +0,84169 EUR. Pentru componenta de risc E164 eliminarea unei zile poate muta semnul până la +0,64983 EUR. Nici rezultatul pozitiv LowerLog nu rezistă tuturor excluderilor de simbol. Opt zile, poziții corelate, comparații selectate numai dintre admise. Datele nu susțin inversarea automată a clasamentului.

**E166 · P0 · Revenire la CURRENT_MONETARY_SOURCE_UNKNOWN.** 21 octombrie 2024, cerere comună 13:00:15 UTC. Fără reduceri în cele două cicluri. Valori în EUR.

| Poziție | La termen 14:00:15 | 15:00:15 | 16:00:15 | NET final |
|---|---:|---:|---:|---:|
| P30944 GBPUSD LONG 1.000 | −0,580761 | −2,611875 | −4,500748 | −3,863548 |
| P30942 EURJPY LONG 4.000 | +1,228057 | −0,245857 | +0,638400 | +2,774117 |

P30944 primește cererea de închidere la 16:59:44,792 UTC. BID necesar cunoscut, vechi de 4,067 s. ASK opus expirat, DIRECT_ASK_STALE, StopObserved fals. FullEquityCertified, FillCertified și AdmissionAuthority false. Marcaj condiționat −3,854376 după comisionul de intrare, închidere după 10,462 s, diferență −0,009172. Pierderea era aproape integral vizibilă la cerere. Din deteriorarea față de termen nu se poate deduce că lipsa ASK a cauzat pierderea sau că prelungirea ar fi ajutat. P30942 atinge ținta la ieșirea de la 17:05:04,582. Diferența perechii se adâncește de la −1,80882 la −6,63767 EUR. Compararea la termen nu garantează prețuri realizabile. Nicio recomandare de ieșire universală la o oră.

**E167 · P0 · Verificare în variante istorice distincte.** Search P30872 corespunde Donor P30944 la simbol, sens, orizont, origine, deschidere și închidere la milisecundă, motiv terminal și absența reducerilor. La 3.000 unități în loc de 1.000, NET −11,590645 față de −3,863548 EUR. Riscul inițial este 22,793709 EUR, cu 0,078429 sub triplul riscului Donor.

Am extins exact aceeași cheie la ciclurile cu un singur fragment, corespondență unică în fiecare variantă și volum diferit. Am găsit 19 comparații Donor–Search și 16 Donor–Calibrated, cu 21 poziții Donor distincte. Dintre comparații 13 și respectiv 12 au motiv CURRENT_MONETARY_SOURCE_UNKNOWN. Pentru q = volum alternativ / volum Donor, BRUT, comisioanele și NET alternative sunt egale cu q × valoarea Donor la toleranță absolută 10⁻¹² EUR în toate cele 35. Pentru InitialRiskEur egalitatea ține în 15/35, cu 15 abateri negative și cinci pozitive. Abaterea relativă maximă este 0,343%. Aceleași momente și același motiv nu garantează același stop sau aceeași rezervă. Se impune compararea separată a componentelor riscului la revalidare, înainte de atribuirea diferenței unui defect. Selectarea ieșirilor identice exclude tocmai cazurile în care schimbarea volumului a modificat traseul. Acestea trebuie analizate separat pe cheie comună de intrare.

**E168 · P0 · Eliminarea condiției de ieșire comună.** Am reconstruit independent potrivirile folosind numai simbol, sens, orizont, origine și deschidere la milisecundă, cerând unicitate, volum diferit și incluzând reducerile. Sunt 100 comparații pe 65 de poziții Donor distincte. Reziduul este NET alternativ minus q × NET Donor.

| Traseu | Search | Calibrated | Reziduuri cu modul peste 10⁻¹² EUR |
|---|---:|---:|---:|
| Un fragment fiecare, același moment și motiv terminal | 19 | 16 | 0/35 |
| Un fragment fiecare, alt moment sau motiv terminal | 24 | 25 | 49/49 |
| Cel puțin o poziție cu reduceri | 7 | 9 | 16/16 |

În cele 49 diferă motivul terminal în 21 de cazuri. EURJPY P25499 Donor, 1.000 unități, NET +0,313878 EUR. P25455 Search și P25529 Calibrated, 5.000 unități, fiecare +4,834746 EUR. Toate închid la ținta monetară, dar alternativele cu 4.265,166 secunde mai târziu. Reziduu +3,265354 EUR pentru fiecare alternativă, aceeași evoluție observată de două ori. Există și sensul opus, precum Donor P25874 față de Search P25812, reziduu −2,834648 EUR. Diferențele dintre politici, portofolii și volume sunt simultane. Pentru izolarea efectului volumului ar trebui menținută aceeași politică, inclusiv regulile de recalculare a țintei, iar apoi separate diferențele de cost, de admisibilitate și de moment al ieșirii.

**Transfer către C3.** [Bucla suborară](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2244) ordonează după ScoreLowerBound. Donor testează alte criterii. Pentru o comparație C3 se separă ordinea inițială, admisibilitatea fiecărui candidat pe aceeași stare înainte de rezervări, ordinea după costuri și volumul realizabil, apoi efectul rezervărilor precedente. Rezultatele istorice E163–E167 nu dovedesc o pierdere cauzată de ordonarea C3. Calificare UNDEMONSTRATED.

## Ediția 33 · Reconstrucția alegerii țintei EURJPY

**E169 · P0 · Corecție și delimitare pentru E168.** Același motiv FORECAST_MONETARY_TARGET_REACHED nu dovedește atingerea aceleiași ținte sau chiar a țintei inițiale. În [evaluarea istorică](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/NativeComplementaryEconomic.cs#L223) Donor primește prognozele transformate prin transfer, Search și Calibrated pe cele originale, cu modurile de traseu 2 și 3. [Construcția](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L78) poate schimba și suportul istoric. Volumul nu este singura diferență.

În 84 de comparații E168 cu volume diferite și câte un singur fragment pe poziție, am găsit 27 cu același motiv de țintă și momente de închidere diferite. Față de ora originii plus orizont, în 20 dintre ele o ieșire e înainte și cealaltă după termen, iar în șapte ambele sunt anterioare. Pentru 44/84 am avut valori de lichidare comune în fragmentele disponibile. În toate cele 1.914 comparații poziție–moment, valoarea după comisionul de intrare se scalează cu volumul la toleranță absolută 10⁻¹² EUR. Momentele includ deschideri. Nu este dovadă de echivalență între marcaje sau după ieșirea primei poziții.

**E170 · P0 · Identificarea țintei inițiale.** [Date 49748176630](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation), fragmente admissions 00140–00142 Search și 00127–00129 Calibrated, SHA-256 și număr de rânduri verificate față de indexuri. EURJPY SHORT, 18 octombrie 2024, ora 00:00:15 UTC. [Generatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L66) încearcă ținta ofertei, apoi cuantilele ponderate 35%, 50%, 75% ale extremelor favorabile M15 proiectate, ajustate cu spread la SHORT. Elimină valorile nefavorabile și duplicatele. În această secvență apar toate patru la 5.000 unități. Pentru fiecare, același risc 27,95456 EUR și aceleași 183 de origini, ponderi și zile. Zero scenarii de stop în aceste evaluări, fără garanții asupra riscului viitor.

| Opțiune | Scenarii de țintă | Medie NET Search EUR | Medie NET Calibrated EUR | LowerExpectedLog Search / Calibrated |
|---|---:|---:|---:|---:|
| 0 · oferta | 138 | 1,26527 | 0,96934 | 0,003355 / 0,002440 |
| 1 · Q35 | 110 | 1,84163 | 1,81634 | 0,005071 / 0,005148 |
| 2 · Q50 | 101 | 1,83539 | 1,83539 | 0,005036 / 0,005198 |
| 3 · Q75 | 49 | 2,03070 | 1,88192 | 0,005719 / 0,005390 |

Am legat opțiunea 3 de cererile P25455 și P25529 prin scor, LowerMeanEur și egalitatea structurii Operands. Cele 49 rezultate maxime din Search reprezintă 25,145% din masa ponderată. Nu este probabilitatea certificată de atingere. La Calibrated apare încă un TargetChoice=0 după cele patru. Are aceiași operanzi și scor ca opțiunea 3. [La reverificarea unui volum exact](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L182) lista poate conține numai ținta deja selectată. Indicele local zero nu dovedește revenirea la ținta de bază. Prețurile absolute ale țintelor și stopurilor nu au fost recuperate din aceste rânduri.

**E171 · P0 · Stabilitate și contraexperiment.** Am reprodus [scorul conservator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/src/Mxm.Core/NativeRobustEconomicUtility.cs#L12) prin log1p(NET/equity) și forma pătratică a covarianței Bartlett pe distanțe calendaristice, abatere absolută sub 10⁻¹² față de scorurile publicate. Am eliminat succesiv fiecare dintre cele nouă zile de scenarii, renormalizând ponderile și recalculând scorul la volum constant. Q75 rămâne prima în 8/9 Search și 5/9 Calibrated. La eliminarea zilei 14 octombrie 2024, ambele preferă Q35. Q75 are medie peste Q50 cu 0,195315 EUR în Search și 0,046534 EUR în Calibrated. În Calibrated Q75 este sub Q50 pe 64,566% din masa ponderată, deși media și scorul agregat sunt superioare.

Am verificat că diferențele între băncile de scenarii sunt deplasări constante în interiorul fiecărei opțiuni, diferite între opțiuni. Corecția Q75 la cerere este −0,148781 EUR, Q50 zero. Evaluarea ambelor bănci la fiecare dintre cele două equity, 297,86520 și 288,44135 EUR, păstrează frecvențele 8/9 și 5/9. Sensibilitatea suplimentară rezultă aici din corecțiile aplicate, fără a fi explicată de diferența de capital. Este un test local cu țintele, prognozele și corecțiile înghețate, fără reantrenare, fără recalcularea universului de volume și fără statut OOS. Nu demonstrează inferioritatea calibrării în general.

**E172 · P0 · Cum a ajuns poziția dincolo de orizont.** Execuții modelate la 00:00:15,065 UTC. Donor P25499, 1.000 unități, NET la solicitarea închiderii +0,332349 EUR, final +0,313878 la 00:04:24,328. Cinci marcaje comune cu fiecare alternativă, inclusiv deschiderea, proporționale până înainte de cererea Donor. Nu există un marcaj simultan alternativ la secunda exactă a solicitării Donor. La 5.000 unități, ambele alternative au +4,279907 EUR la 00:31, apoi +1,969614 la 01:00:15. Estimările medii la revalidarea inițială erau +2,122944 Search și +1,932071 Calibrated. O singură realizare nu validează calibrarea.

La 01:00:15 [managerul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L471) consemnează aceeași valoare conservatoare de continuare, +1,518703 EUR. HOLD împreună cu alternativa deja finanțabilă valorează 1,663319 față de maximum 1,359579 EUR în patru comparații de eliberare Search. În Calibrated valorile sunt 1,782550 față de 1,478809 în șapte comparații. Nicio propunere raportată nu depășește păstrarea. Aceste valori sunt estimări incrementale, nu numerar realizat.

[Program.cs 530](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L530) preia oferta succesoare dacă aceasta există și nu este o închidere în așteptare. La SHORT păstrează minimul celor două stopuri și maximul riscurilor pe unitate, iar ținta vine din oferta succesoare. [Declanșatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L711) consultă ținta sursei curente. Ambele alternative cer închiderea la 01:15:29,219 cu +4,896397 EUR condiționat și închid la 01:15:29,494 cu +4,834746. Față de marcajul de la termen, diferența este +2,865132 EUR fiecare. Aceeași traiectorie observată de două ori. Nu se dovedește că prețul Q75 inițial a fost atins și nici că lichidarea exact la termen ar fi obținut marcajul.

**E173 · Proba de transfer.** Înainte de atribuirea rezultatului unei ținte, păstrarea la fiecare reînnoire a valorilor inițiale și curente pentru țintă, stop declanșator, rezervă, costuri, termen, sursă și volum. Un identificator stabil al țintei trebuie să supraviețuiască reverificării listei cu un singur element. Pentru C3 se verifică separat scadența și managerul E31, fără a presupune că folosesc mecanismul de succesiune Donor. În replay izolat se compară cu aceleași intrări ținta înghețată, succesiunea reală și marcajul la termen, respectând toate protecțiile. Se evaluează NET, DD, oportunitățile pierdute prin capital indisponibil și HARD21. Nu se propune activarea unui TP sau a unei prelungiri universale.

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
| 24 | E117–E122 | Marcaje după ieșire, volum și inversări de rang | Bariera executabilă și efectul în portofoliu |
| 25 | E123–E128 | Ieșiri, rezerve și intrări decalate | Test nativ de cauzalitate și fluxuri de risc |
| 26 | E129–E132 | Admitere, rezerve și concentrare | Probe native pe prefix identic și validare separată |
| 27 | E133–E138 | C1–C3, expunere, concentrare, vârf equity | Prima divergență pe ETHUSD |
| 28 | E139–E145 | Divergențe C3 și limitele reducerilor | Compararea deciziilor ETHUSD înainte și după alocare |
| 29 | E146–E151 | Rezultatul terminal, ciclul complet și pragurile protejate | Separarea efectelor de scor, volum și eligibilitate |
| 30 | E152–E157 | Volum, marjă și statistici pe ciclu | Verificare pe poziție și convergența costurilor |
| 31 | E158–E162 | Reverificare, amplitudine și clasamentul Donor | Test comparativ pe candidați C3 |
| 32 | E163–E168 | Ordine la cerere și 100 de comparații de volum | Reconstrucția țintelor și a rezervelor la intrări comune |
| 33 | E169–E173 | Ținta EURJPY și reînnoirea prognozei | Separarea efectului țintei de cel al continuării |
| 34 | E174–E178 | HOLD, realizare incrementală și separare calibrare | Proba end-to-end și falsificare economică |
| 35 | E179–E181 | Discriminare HOLD și blocarea informației la pragul equity | Fișa de reluare și testele cu valoare informațională |
| 36 | E182–E185 | Coerența planului de eliberare / realocare; ținte ocupate și reutilizate | Test comun nativ, apoi valoare economică incrementală |

În ediția 23 am recalculat local date istorice. Fără recompilare .NET, retestare Track C sau desigilarea registrelor C1–C3.

## Ediția 34 · Valoarea continuării în cele trei istorii și cauza blocajului

**E174 · P0 · Continuitate și eșantion verificat.** Conversația precedentă s-a oprit după E169–E173. Head-ul documentar era e968fe726ddab0c5bb818c93db0d99233d98fc10, blob 455059277d75661b01bf2b07d68ef6671a944832. Main: 0e85f67dcac2513d96cd452a557066eab8f87c34. Am recuperat cele 978 cicluri E97, cu Git SHA-1 recalculat, toate cele 21 fragmente management (2.464 rânduri), și 348 fragmente money (151–266 inclusiv în fiecare variantă), cu SHA-256 și cardinalitate verificate față de indexurile [arhivei 030ae7d](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Interval comun acoperit: 14 octombrie 2024 04:51:00 – 23 octombrie 15:24:01,280 UTC. Grupăm comparațiile după poziție și ceas, folosind numai primul ceas cu comparații raportate în fiecare poziție, nu obligatoriu prima reînnoire. Din 45/122/109 poziții cu asemenea comparații pe întreaga istorie, 8/66/47 sunt în afara intervalului de observație ales (deschidere și închidere cerute în interval), iar 11/8/16 au o alternativă raportată mai valoroasă decât HOLD. Rămân 26/48/46 fără cerere anterioară ori simultană la ceas, cu marca monetară exactă, volumul integral și HoldWithAvailableCapitalLowerEur >= maximul CombinedConditionalValueEur raportat. Toate minutele UTC întregi dintre intrare și ceas sunt prezente cu marcaj valid. Finanțarea raportată este zero. Nu sunt toate pozițiile gestionate și nici un eșantion OOS. Comparația nu dovedește că HOLD depășește alternative neconsemnate.

**E175 · P0 · Avantajul incremental estimat vs evoluția efectivă a politicii.** [RemainingForUnits](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L457-L520) folosește LowerMeanEur incremental. [Distribuția Donor](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/RobustDistribution.cs#L163-L181) estimează diferența de lichidare la termen, iar [PathDistribution](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L88-L118) modelează și bariere. Marca la ceas este FloatingLiquidationEur minus comisionul de intrare. Pentru următoarea oră se folosește NET terminal dacă ciclul s-a închis până la ceas+H, altfel marca exactă la ceas+H cu volum integral. Toate H=1. În P31748 Calibrated, reducerea este cerută exact la termen, dar executată 256 ms mai târziu, deci marca MARK integrală rămâne validă; confirmat prin blob ac4479dc20cbe76891afcdf9b7863d3f9555863a. Sumele sunt EUR, fiecare variantă are portofoliu separat de 300 EUR.

| Variantă | n | HOLD LowerMeanEur | Δ până la +1h sau exit anterior | Δ final minus marcă la ceas | n cu Δ final pozitiv |
|---|---:|---:|---:|---:|---:|
| Donor | 26 | +42,744507 | −12,759397 | +1,150276 | 17 |
| Search | 48 | +71,311801 | +11,326120 | +24,996394 | 26 |
| Calibrated | 46 | +61,344155 | −0,021907 | +11,940560 | 26 |

Diferența dintre Δ la +1h (sau exit anterior) și estimare este −55,503904 / −59,985681 / −61,366062 EUR. Numai 9/17/18 cazuri ating sau depășesc estimarea. Eliminând câte o zi de decizie, diferența agregată rămâne negativă în toate cele trei variante (intervale aproximative −54,32…−38,73 / −58,26…−46,67 / −61,75…−48,79 EUR). Pe cicluri fără reduceri, Δ final rămâne −2,329766 / +26,720161 / +22,187646 EUR; Δ la +1h −9,991632 / +13,151301 / +1,983849. Eliminarea unei singure zile inversează semnul Δ final în unele cazuri Donor și Calibrated, nu în Search. Această diferență nu reprezintă profit evitabil certificat: marcajele nu garantează fill, prelungirile ulterioare, alternativele, sincronizarea și costul de oportunitate al capitalului nu sunt simulate contrafactual. Mai ales la Donor, închiderea timpurie poate produce alt payoff decât estimarea terminală; nu este test pur al calibrării distribuției. Sumele nu se adună între portofolii.

**E176 · P0 · Separarea traseului și cenzurării.** În cohorta E175, separăm retrospectiv ciclurile deja închise la ceas+1h de cele încă deschise.

| Variantă | Închise în următoarea oră n / estimare / Δ EUR | Încă deschise n / estimare / Δ EUR |
|---|---:|---:|
| Donor | 9 / +5,147076 / +7,681041 | 17 / +37,597430 / −20,440438 |
| Search | 23 / +28,837594 / +33,333004 | 25 / +42,474207 / −22,006884 |
| Calibrated | 22 / +22,388358 / +20,420269 | 24 / +38,955797 / −20,442177 |

În toate trei populații, câștigul incremental până la +1h apare mai ales în ciclurile închise devreme, în timp ce populația supraviețuitoare pierde suplimentar, în ciuda estimării pozitive. Clasificarea depinde de viitor și nu poate fi introdusă ca filtru cauzal. Selecția la supraviețuire poate fi determinată de bariere, management, calitatea datelor și alte protecții. Nu este dovadă că un time-exit universal ar fi rentabil.

Pentru vârful pozitiv observat strict înaintea ceasului, la retragerea de cel puțin 50% din vârf: 18/30/26 cazuri, Δ final +5,237854/+5,316582/+1,535411 EUR; 12/16/14 îmbunătățesc marcajul; numai 0/5/4 reating vârful în marcajele ulterioare înaintea primei cereri, respectiv 2/6/4 la NET final. Cu vârf de minimum 0,02R: 10/22/19 cazuri, Δ final +2,272634/+3,754468/+1,653590. Înregistrarea discretă nu certifică extreme tick cu tick. O recuperare parțială nu înseamnă revenire la vârf. Regula procentuală singură nu decide dacă HOLD îmbunătățește efectiv rezultatul economic.

**E177 · P0 · Ce calibrează de fapt Calibrated.** [JointPathOpportunity.cs 149–185](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointPathOpportunity.cs#L149-L185) aplică PathCalibration numai în PathMode==3 && position is null. Comentariul justifică separarea: ciclurile complete istorice nu stabilesc ținta monetară rămasă unei poziții deținute. Prin urmare calibratorul direct de intrare nu corectează direct prognoza HOLD; pot exista contribuții indirecte din ofertă, date, selecție și stare. În E175, identificăm pozițiile comune prin simbol, sens, origine, deschidere la milisecundă, ceasul comparației și volum. 7 Donor–Search, 6 Donor–Calibrated și 19 Search–Calibrated; toate marcajele coincid în fiecare pereche. În 19/19 Search–Calibrated, HoldLowerEur este exact identic. Uniunea are 93 de chei, nu 120 observații independente. Nu se concluzionează că algoritmul nu învață deloc managementul, nici că lipsa acestei calibrări explică singură pierderea anuală.

**E178 · P0 · Diagnosticul integrator și criteriul de ieșire din blocaj.** Ipoteză prioritară, nu unic verdict cauzal: avantajul estimat la semnal, intrare și continuare nu este demonstrat ca avantaj incremental NET executabil pe portofoliul comun. Defectele monetare, populațiile diferite și etichetele nepotrivite pot rupe conversia dintre informație și bani. Nu se rezolvă prin mai mulți agenți, mărirea expunerii, frecvenței sau eliminarea protecțiilor. Proba propusă: (1) identități și monedă comună la sursă, semnal, refuz, rang, volum, fill, management și ciclu consolidat; (2) la fiecare ceas înaintea deciziei, distribuție separată a ΔNET al HOLD/REDUCE/CLOSE față de lichidarea legală, la același orizont și cu aceeași stare, costuri, vârstă, distanțe, peak/traseu, finanțare, informație și date lipsă; (3) comparator cauzal simplu și control cu intrări fixe, înregistrând unitar toate etichetele mature inclusiv WAIT; (4) experiment în portofoliu unic care permite realocare și păstrează limita DD strict sub 30%, HARD21, 12 luni consecutive și capital unic 300 EUR; (5) separare dezvoltare/validare cu inventar de expunere, ablație și falsificare, rezultate negative păstrate; (6) verificare tehnică și economică separată pentru paritatea Core–Replay–Cloud. Nu se declară rezolvat un P0 după simpla integrare. Ordinea este propunere pentru reluarea autorizată. Directorul poate organiza rolurile deja existente: autorul produce comparatorul, auditorul reproduce independent și încearcă să-l infirme, directorul decide pe probe; auditul extern rămâne separat. Nu rezultă necesitatea unui agent permanent suplimentar. Grok rămâne suspendat, fără execuții, ordine, reactivări sau modificări main.

Limite E174–E178: recalcul local Python din dovezi istorice cu termeni proiectați, trei politici alternative cu observații comune, perioadă diagnostică scurtă și selecție a pozițiilor închise în interval. Fără nou backtest, compilare .NET, calificare economică sau date C1–C3 desigilate. Stabilitatea țintei pe mai multe distribuții de scenarii, identitatea țintei în reînnoiri, comparația cu cotația executabilă și transferul experimental la managerul C3 rămân de cercetat. **UNDEMONSTRATED / NO-GO.**

## Ediția 35 · Puterea decizională a unei prognoze și pregătirea reluării

**E179 · P0 · Puterea de discriminare a avantajului HOLD.** Reutilizare a cohortelor E174–E178 și a rezultatului scriptului e174.py, fără descărcări repetate sau nou replay. La primul ceas de comparație eligibil, s = HoldLowerEur / InitialRiskEur și y = (NET condiționat la ceas+1h sau închidere terminală anterioară − marca la ceas) / InitialRiskEur. Pentru fiecare pereche cu y pozitiv și y nepozitiv, numărăm 1 dacă s pozitivului depășește s nepozitivului, 0,5 la egalitate și 0 altfel. Acesta este un AUC descriptiv de discriminare a îmbunătățirii, nu calibrare probabilistică și nu test OOS. Perechile nu sunt observații independente.

| Variantă | n / y pozitiv | AUC HOLD EUR/R | AUC în același simbol | AUC în aceeași zi | AUC marca curentă/R | MAE în EUR, HOLD / reper zero |
|---|---:|---:|---:|---:|---:|---:|
| Donor | 26 / 12 | 0,339286 | 0,350000 | 0,250000 | 0,595238 | 2,433548 / 1,621508 |
| Search | 48 / 23 | 0,499130 | 0,453125 | 0,527027 | 0,612174 | 2,051237 / 1,885960 |
| Calibrated | 46 / 20 | 0,373077 | 0,385417 | 0,442623 | 0,553846 | 1,945773 / 1,459556 |

La eliminarea câte unei zile de decizie, AUC HOLD în R rămâne în 0,265734–0,434343 / 0,441103–0,573593 / 0,312500–0,416667. Concluzia este mai puternică pentru Donor și Calibrated decât pentru Search. În EUR ne-normalizat, AUC este 0,321429 / 0,591304 / 0,425000, deci normalizarea și volumele au efect asupra ordinii. În interiorul simbolului sunt 40/192/192 perechi pozitiv–nepozitiv; în interiorul datei 24/74/61. Concordanța rangurilor s cu y continuu: 0,446154 / 0,558511 / 0,485024. MAE este numai un diagnostic de distanță numerică față de rezultat: LowerMeanEur este o estimare conservatoare, nu o prognoză punctuală pentru care MAE ar fi un scor propriu. Reperul zero nu este propunere de politică CLOSE. Marca curentă/R este reper predecizional descriptiv, fără calibrare. Niciun rezultat nu justifică inversarea automată a rangului sau închiderea universală.

Pe jumătățile ordonate retrospectiv după s (nu praguri ex ante), Donor: estimare +9,758123 / +32,986383 EUR, Δ+1h +0,297815 / −13,057212 EUR; Search +13,896521 / +57,415280, Δ −5,698340 / +17,024460; Calibrated +12,709882 / +48,634273, Δ +0,683271 / −0,705179. Nu se dovedește robustețea puterii de ierarhizare după risc. Dependența temporală, selecția HOLD, efectul politicii și reutilizarea episoadelor între variante limitează interpretarea. Pentru falsificare, control pe noi episoade cu aceleași intrări și stare, predicțiile înghețate la ceas și evaluarea separată a semnului, magnitudinii, ordinii, disponibilității și contribuției monetare nete efective.

**E180 · P0 · Extindere E14/E15/E16, nu redescoperirea lor.** Reverificat [autoritatea actuală](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L91-L118) și [Decide](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L280-L328), [evaluatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2593-L2604), [manager input](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2862-L2883) și [funcția reziduală](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L541-L564). E14 stabilise deja că refuzul perechii deschise ascunde semnalul aceluiași orizont. Extinderea verificată: refuzul de univers monetar prin plafonul de marjă sau WCL al unui lot NOU este anterior aceluiași filtru și elimină inclusiv semnalele celorlalte orizonturi pentru management, deși starea poate permite lichidarea poziției EXISTENTE. Evaluatorul instanțiază configurația implicită la 2030, deci plafonul WCL pe lot minim este 4,5% din equity, marja 35%. Exemplu sintetic izolat: poziție H4, două bare deținute, numai un semnal contrar H8 cu scor 2 și EdgeLcbBps pozitiv, cotație validă, fără scadență, rotație, trigger volatilitate/captură sau altă protecție în exemplu; WCL minim nou = 13 EUR și marjă nouă 40 EUR. La equity 300 plafonul WCL este 13,50 EUR, semnalul H8 trece filtrul, confidența folosită de manager este 2/3 > 0,55, iar predicatul inversării cere CLOSE. La equity 280 (plafon 12,60 EUR), semnalul este respins din cauza WCL de intrare și dispare din lista managerului; acesta păstrează sensul poziției și confidența zero, deci predicatul de inversare nu declanșează CLOSE, iar în absența celorlalte declanșatoare din exemplu rezultă HOLD. Pragul este 13/0,045 = 288,888… EUR. Reproducerea logicii în Python a confirmat simetric LONG și SHORT. Exemplul nu demonstrează o asemenea poziție în rulările istorice și nu este test C# sau probă că închiderea ar fi câștigătoare.

În plus, orizontul semnalului ales nu este transmis ca orizont al avantajului rezidual: în aliniere, ComputeCausalResidualEdge înlocuiește complet baza diminuată liniar cu întregul EdgeLcbBps × noțional, chiar dacă poziția H4 mai are numai o bară H1 până la ExitDueMs, iar semnalul H8 vizează o altă perioadă. La noțional 1.000 EUR, avantaj inițial 1,20 EUR, trei din patru bare, baza este 0,30 EUR; un H8 aliniat de 20 bps produce 2 EUR fără ajustare la timpul rămas. Nu este dovadă că 0,30 EUR ar fi corect și nici că scalarea liniară a H8 este justificată. Separarea sursei informaționale de autorizația intrării, a deciziei de închidere și a estimării pe orizontul economic rămas trebuie făcută fără relaxarea filtrului de intrare sau a protecțiilor de execuție. Se instrumentează mai întâi traseul înainte/după filtre, C1–C3, la aceeași stare, apoi paritatea cu cBot; un test nativ trebuie să arate că refuzul unei noi deschideri nu suprimă informația validă necesară poziției existente. Impactul pe NET, DD, HARD21 rămâne neatribuit experimental. Prioritate ridicată datorită legăturii dintre E14 și E179, nu din cauza unei promisiuni de profit.

**E181 · P0 · Fișă executivă pentru reluarea autorizată.** OWNER preferă Grok ca unic executant principal, iar auditul independent extern numai selectiv, după necesitate. Aceasta este sinteza de transfer, nu un ordin de reluare; suspendarea rămâne activă până la o autorizare explicită separată.

### Fișă de reluare — ordinea de lucru propusă lui Grok

Nu se reia cercetarea de la zero. Se recuperează checkpointul de suspendare, main și toate responsabilitățile fundamentale, istorice, secundare și transversale, inclusiv XIX-A; registrul nu înlocuiește OWNER_SPEC. Se verifică imediat starea și accesibilitatea dovezilor, expirările, restaurarea, integritatea și custodia, fără colectări/execuții în timpul suspendării. Fiecare P0 relevant primește fapt/probă, revizie, reproducere sau infirmare, responsabil, cost, remediere și rezultat incremental; concluziile vechi se reconciliază cu codul la reluare. Se păstrează istoria și rezultatele negative; nu se tratează E179 ca dovadă de cauzalitate în C3.

| Grup de lucru (depinde de starea reală la reluare) | Referințe din acest registru | Primul rezultat verificabil |
|---|---|---|
| A · Custodie, continuitate, contabilitate și temporalitate | G01–G05, R04–R08, E04–E05, E11–E13, E29, E146–E149, E156–E157 | Reconciliere de ID, monedă, volum, fragmente, finanțare, costuri, NAV, mark/equity; restaurare verificată fără dublarea datelor |
| B · Semnal → decizie → oportunitate monetizabilă | E01–E03, E17, E41–E45, E46–E51, E70–E91, E109–E111, E161–E165 | Perechi identice inclusiv refuzuri, BID/ASK executabil, etichetă maturată și rezultat incremental; control negativ; separare efect predicție/filtru/volum/management |
| C · Management economic și autoritatea comună | E14–E16, E30–E36, E57–E59, E117–E126, E169–E180 | Test nativ de vizibilitate a semnalului pentru poziția existentă fără admiteri duplicate; distribuții HOLD/REDUCE/CLOSE la orizont economic comun; istoric cu intrări fixe, costuri legale, comparator și motive |
| D · Capital unic, alocare, expansiune și produs | R01–R03, E52–E56, E60–E69, E121–E122, E127–E131, E139–E145, E150–E157, E178 | Aceleași funcții de fezabilitate la rang/admitere/rotație, conservare capital și DD global, aport marginal pe portofoliu, paritate Core–Replay–Cloud, calificare anuală |

Ordinea nu anulează responsabilitățile din afara grupului curent. A se verifică înainte de verdictul monetar; B și C sunt prioritatea de cercetare economică (explicarea transformării semnalului în NET), D se verifică iterativ și integral. Se începe cu testele cu cost redus și mare valoare informațională; nu se consumă resurse prin multe evaluări anuale aproape identice înaintea unei ipoteze falsificabile și a verificărilor de integritate. După schimbări valide și experimente pereche limitate, evaluarea anuală a portofoliului unic trebuie executată autentic cu date și tarife reconciliate; nu se substituie prin probe scurte sau simulări sintetice. Se respectă minimum 12 luni consecutive, HARD21, DD global strict sub 30%, capital unic 300 EUR la calificare, stateless, paritate, fără LIVE/DEMO/ordine sau relaxări. Nu se impune un TP, time-exit, raport R sau listă de instrumente câștigătoare retrospectiv.

Criterii de închidere distincte: (a) constatarea confirmată sau infirmată cu probă; (b) remediere tehnică reproducibilă; (c) efect economic incremental măsurat chiar dacă negativ; (d) dacă este acceptată, integrarea și evaluarea impactului asupra tuturor responsabilităților; (e) calificare numai pe rezultat autentic complet. Raport scurt prin excepții: ce s-a demonstrat, ce s-a infirmat, ce s-a schimbat, cost/NET/DD/HARD21, ce a rămas nedemonstrat, mandatul următor. Directorul poate organiza resursele proprii; fără necesitatea unui agent AI extern permanent suplimentar. Auditorul independent verifică checkpointuri și probleme decisive la solicitarea OWNER, nu reproduce cu cost toate acțiunile Grok. Criteriul eficienței este valoarea informațională și progresul verificat, nu numărul PR-urilor sau volumul raportului.

Limite: E179–E180 sunt recalculare pe cohortă istorică scurtă și analiză statică/contraexemple logice ale codului actual inspectat. Nicio compilare C#, nouă evaluare anuală ori atribuire monetară integrată. Nicio activare Grok, modificare main sau lansare de workflow. **UNDEMONSTRATED / NO-GO.**

## Ediția 36 · E182–E185 · Coerența dintre eliberarea capitalului și realizarea alternativei

**Mandat OWNER, 22.12.2026.** Grok trebuie să devină executant autonom și eficient. După reluarea autorizată separat, intervenția auditorului extern se face exclusiv la cererea punctuală a OWNER, atunci când acesta consideră necesară o verificare (de exemplu stagnare sau lipsa rezultatelor). Nu există obligație de aprobare externă periodică, nici dependență de auditor pentru continuarea dezvoltării. E181 rămâne fișa de preluare, cu această clarificare prioritară. În prezent suspendarea persistă; prezenta cercetare nu reactivează agentul, nu modifică main și nu autorizează execuții.

**E182 · P0 · Reconcilierea integrală a deciziilor de eliberare.** Sursa înghețată: [evidence anual](https://github.com/mariancradulescu/mxm-quant-cloud/tree/030ae7d002fbcce72d7acf1923bf9ec065624903/evidence/annual-donor-consolidation). Aceleași 21 fișiere management (2.464 rânduri: 524/964/976), verificate anterior la SHA, și registrul celor 978 cicluri complete. Pentru fiecare pereche ID poziție, ceas cu JOINT_HOLD_REDUCE_CLOSE_COMPARISON aleg maximul CombinedConditionalValueEur; păstrez numai maximul strict superior lui HoldWithAvailableCapitalLowerEur. Mulțimea coincide exact cu cererile REDUCE/CLOSE cu CompetingSource nenul; RequestedUnits și structura completă a ofertei coincid. Cele trei portofolii alternative se evaluează separat.

| Indicator anual | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Comparații grupate poziție+ceas | 80 | 182 | 152 |
| Maxim strict superior HOLD | 17 | 40 | 45 |
| REDUCE | 10 | 15 | 10 |
| CLOSE | 7 | 25 | 35 |
| REALLOCATION_REFUSED_AFTER_CLOSE_FILL | 14 | 25 | 15 |
| ALTERNATIVE_REVALIDATION_FAILED_AFTER_CONFIRMED_FILL | 1 | 2 | 3 |
| Rest fără aceste două stări explicite | 2 | 13 | 27 |

Total descriptiv: 60/102 cereri urmate de una dintre cele două stări de neexecutare a alternativei (54 refuzuri, 6 eșecuri de revalidare). Nu presupun succesul celorlalte 42 fără legarea execuțiilor. Sumele primelor incrementale estimate sunt 6,112402 / 9,629047 / 11,905651 EUR pe variantă. Sunt scoruri condiționale, inclusiv posibile alternative reutilizate; NU profit pierdut, NU valoare realizată, NU sumă de oportunități independente. Comparația este locală, nu o optimizare certificată de portofoliu.

**E183 · P0 · Reconciliere exactă cerere → execuție → stare alternativă.** În cele 348 fișiere money deja verificate (116/variantă, index 151–266, 14–23 octombrie 2024, început 04:51 UTC cu Held=Pending=0, capete diferite în 23 octombrie), reconstruiesc dicționarul pending din REQUEST_OPEN, REQUEST_CLOSE, OPEN_FILL, CLOSE_FILL și MODEL_OPEN_INTENT_EXPIRED. La fiecare eveniment verific egalitatea numărului de intenții și a numărului de poziții cu telemetria și HeldOperands. Pentru fiecare eliberare asociată unei comparații strict superioare verific instrumentul disponibil la cerere și volumul efectiv al eliberării. Toate 51 cereri au fill în această fereastră. Stările sunt măsurate la fill-ul eliberării.

| Stare țintă la fill | Donor | Search | Calibrated |
|---|---:|---:|---:|
| Refuzată: HELD | 8 | 7 | 6 |
| Refuzată: PENDING | 6 | 3 | 6 |
| Liberă, revalidare eșuată | 1 | 2 | 3 |
| Cerere țintă imediat după fill | 2 | 2 | 5 |
| Total | 17 | 14 | 20 |

36/51 (70,59%) refuzuri din fereastra delimitată, toate cu simbol țintă ocupat sau pending, insuficientă disponibilitatea exclusivă chiar dacă autoritatea de finanțare este cunoscută la toate cele 51 fill-uri. Cunoscut nu înseamnă neapărat FundingAllowsOpen. La 33 dintre aceste 36 (14/9/10), cererea reală a țintei are exact ceasul deciziei de eliberare; sensul și originea prognozei coincid, confirmarea eliberării vine ulterior. Toate cele 33 cereri normale au volum strict inferior celui ipotetic care motivase eliberarea. Celelalte trei cereri de țintă urmează fill-ului altei eliberări. Toate țintele asociate refuzurilor au fill, iar cele nouă cereri imediat ulterioare fill-ului au de asemenea fill. Se numără decizii-sursă, nu ținte distincte. Fapt demonstrat: alternativa condiționată de eliberarea respectivă, în volumul evaluat, nu este executată ca atare în aceste 33 de cazuri. Nu rezultă automat că eliberarea a fost inutilă, că intrarea normală ar fi existat fără oricare alte acțiuni la acel ceas, nici cuantumul diferenței NET. Fereastra nu este eșantion aleatoriu; nu generalizez rata la anul întreg/current Grok.

**E184 · P0 · Reutilizarea aceleiași alternative în decizii simultane.** Grupând câștigătorii strict superiori HOLD pe ceas+simbol alternativ, obțin 16/36/41 grupuri pentru cele 17/40/45 decizii. Există 1/4/4 grupuri multiple (2/8/8 decizii-sursă implicate), toate cu același sens în interior. Astfel aceeași țintă poate justifica două eliberări distincte la același ceas în fiecare variantă. Caz reprodus Donor: două eliberări simultane valorate contra HOLD cu prime incrementale de 1,173518 și 0,504592 EUR, volume țintă de 3.000 și 2.000 GBPUSD. O singură cerere normală pentru 1.000 unități GBPUSD, același sens și origine, se execută la +301 ms, înaintea ambelor fill-uri ale eliberării (+2.376 și +4.131 ms). Ambele realocări sunt refuzate. Nu adun volumele ipotetice sau primele pentru a deduce pierderea. Identificatorii individuali și reproducerea completă sunt păstrate numai în copia privată.

Mecanismul cauzal este vizibil în baza istorică [JointCycleCapital.cs 485–532](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L485-L532). Managerul compară HOLD plus cea mai bună alternativă finanțabilă cu eliberarea parțială/totală plus o alternativă ipotetic redimensionată. La 517–522 înregistrează oferta sub cheia ID poziției-sursă, nu o alocare exclusivă pe țintă. [Program.cs 386–423](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L386-L423) exclude simbolul deja deținut/pending și nu eliberează capital la cerere. [Program.cs 491–540](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L491-L540) gestionează pozițiile, apoi cheamă AllocateJoint la același ceas; [AllocateJoint 253–267](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/JointCycleCapital.cs#L253-L267) recalculează după fiecare intrare normală, dar nu rezervă ținta pentru o realocare contingentă. [Program.cs 616–633](https://github.com/mariancradulescu/mxm-quant-cloud/blob/970d6477cee09a6c3076ec4e825cb99e7531f753/research/AnnualMonetaryBook/Program.cs#L616-L633) decontează fill-ul înaintea RevalidateReleasedOpportunity; aceasta refuză dacă ținta nu mai este liberă. Filtrul este corect ca protecție anti-duplicare. Defectul demonstrat este incoerența planificării comune între management și deschidere; nu este o justificare pentru eliminarea filtrului sau eliberarea prematură a capitalului. Chiar comparația istorică declară CommonCorrelationBoundCertified=false. 

**E185 · P0 · Transfer verificabil și falsificabil, nu transplant.** În baza Grok 0e85f67, E57–E59 au constatat zero rotații în C1–C3, lipsa identității țintei în ordinul de închidere al evaluatorului, bugete eterogene și diferențe de cost între manager și alocator. Nu afirm că aceeași incidență numerică sau exact același defect este demonstrat în Grok; baza istorică identifică un scenariu concret pe care arhitectura curentă trebuie să îl poată falsifica. Ipoteză: o autoritate economică unică trebuie să compare PLANURI comune fezabile, HOLD + intrarea normală vs REDUCE/CLOSE contingent + intrarea redimensionată, inclusiv costuri, incertitudinea fill-ului, soldul, marja, riscul, dependența între instrumente și oportunitatea deja alocată. Nu dubla aceeași alternativă. Rezervarea identității unei oportunități nu este rezervare fictivă a capitalului. Nicio intrare pe capital neconfirmat; la fill reevaluare pe portofoliul curent și la dispariție abandon motivat, fără ordine forțate. O eliberare poate rămâne justificată independent (de exemplu protecție); nu se anulează protecțiile.

Test nativ prioritar: două surse, o țintă, volum q0 deja finanțabil și q1/q2 condiționate de eliberare. Controlează ordinea cererilor/fill-urilor, dispariția țintei, fill parțial/întârziat, alternativa mai bună apărută între timp, bugetul și riscul comun. Compară baseline imutabil, planificare comună, și control fără componenta de realocare (nu fără protecții). Verifică determinismul, unicitatea identității/volumului și contabilitatea netă, cereri vs fill vs realocare completă, eșecuri și beneficiu incremental realizat la nivel de portofoliu. Abia apoi evaluare 12 luni consecutive și set neatins pe același capital unic, fără relaxări HARD21/DD, cu paritate Core–Replay–Cloud, fără LIVE/DEMO. Infirmare: absența beneficiului marginal robust după costuri ori apariția unei degradări a siguranței; testele funcționale singure nu califică profitabilitatea. Prioritatea exactă față de E181 se decide după reproducerea defectului în baza actuală, nu după mărimea frecvenței istorice.

Următorul pas E186: extinderea legării acțiunilor la economie realizată în restul anului dacă datele o permit și separarea efectelor dimensionării reale, pierderilor de oportunitate și costurilor suplimentare, fără a interpreta scorurile contrafactuale ca profit. Nicio rulare economică nouă, numai recalculări și inspecție. Verdict UNDEMONSTRATED neschimbat.


## Anexă istorică · Detaliile edițiilor 1–5

Constatările sunt datate prin reviziile lor inițiale. Se citesc împreună cu edițiile ulterioare. În ediția 24 s-au efectuat recalculări locale și inspecție statică, fără compilare .NET, reluarea testelor Track C sau desigilarea registrelor protejate.

## Fișe de audit

**P0** indică risc de pierdere a dovezilor, eroare monetară sau concluzie invalidă. **P1** indică întrebări de performanță și integrare. Prioritățile sunt propuneri de audit. Fiecare fișă rămâne deschisă în limitele indicate până la proba de închidere.

### Guvernanță și continuitate

**G01 · P0 · Verificat.** Registrele executive OWNER_PROBLEM_CLOSURE_REGISTER și evidence_registry au aceiași identificatori de conținut la ambele capete ale celor 38 de PR-uri integrate #1238–1275. Inventarul celor 723 de căi distincte arată numai două documente Markdown modificate, ambele de limitări și fără referințe explicite la EXP-C1–C3. Alte rapoarte pot exista în afara main. **Închidere** — legătură verificată între fiecare experiment, versiune, raport, verdict, responsabilitate și restanță.

**G02 · P1 · Verificat pe descrieri.** 37/38 descrieri conțin APPROVED_FOR_PR. [#1267](https://github.com/mariancradulescu/mxm-quant-cloud/pull/1267) delimitează explicit aprobarea inginerească. [#1271](https://github.com/mariancradulescu/mxm-quant-cloud/pull/1271) și [#1273](https://github.com/mariancradulescu/mxm-quant-cloud/pull/1273) au fost urmate de #1272 și #1274 privind granița ferestrei și calendarul HK50. Aceste constatări justifică probe de integrare cu date reprezentative. Nu stabilesc intenția agenților. **Închidere** — pentru fiecare acceptare se precizează ce a fost testat, ce rămâne incert și ce rezultat ar infirma concluzia.

**G03 · P0 · Continuitate.** Starea locală a echipei externe nu se poate certifica din GitHub. Este necesară reconcilierea activităților și a mecanismului comun de oprire la reluarea autorizată de OWNER.

**G04 · P0 · Custodie temporară verificată.** Cinci arhive, 47.427.893 bytes, digesturi verificate și 67/67 segmente declarate complete. Rulări 50521069681, 50680886349, 50712200021, 50712703160, 50712722422. Expirări 19–21 martie 2027. Artefactul auxiliar recipient al rulării 50712200021 expiră la 23 decembrie 2026. Nu este arhiva principală. **Închidere** — confirmarea dependențelor de restaurare, copie durabilă autorizată, verificarea integrității și restaurare independentă. Nu se publică secrete.

**G05 · P1 · Patrimoniu.** #440 și #1235 figurează deschise la verificarea anterioară. #1236 și #1237 au fost închise fără integrare directă, #1247 a preluat selectiv mecanisme. #1239 a vizat 596 de workflow-uri, #1246 a introdus trei fluxuri unificate. **Închidere** — comparație funcțională pe capabilități, artefacte recuperabile și cost CI. Un mecanism înlocuit își păstrează obligațiile economice relevante.

### Execuție, finanțare și risc

Surse C3 la revizia analizată — [Wave2Eval](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs), [alocator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs), [autoritate](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs).

**R01 · P0 · Cod și contraexemplu aritmetic.** Pe calea suborară, subDecisionBook.Add(ToPendingExposure) și creșterea subUsedMargin includ aceeași poziție. Evaluate scade și pendingMargin. Cu plafon 150, marjă existentă 120 și admitere 17,79 EUR rămân 12,21 EUR la rezervare unică și −5,58 EUR la rezervare dublă. **Închidere** — test nativ al celui de-al doilea candidat, inclusiv anulare și fill, apoi numărul de volume și decizii schimbate. Impactul istoric nu a fost cuantificat.

**R02 · P0 · Cod.** C3 decide eligibilitatea inițială cu stop maxim de 5%, rezervă de gap și costuri. Limita la 300 EUR este 13,50 EUR pentru riscul lotului minim, iar marja preliminară este plafonată la 105 EUR. Plafonul agregat de marjă este 150 EUR. La început, EURUSD are marjă 33,34 EUR și un risc preliminar de cel puțin 70 EUR în această formulă. **Închidere** — compararea selecției dinamice și executive la același ceas, cu stop concret și stres distinct. Nicio relaxare automată.

**R03 · P1 · Interpretare corectată.** În șase brațe trend C3, 872/952 admiteri au activat volumul minim. Numărul celor care puteau finanța un pas suplimentar este necunoscut. Se separă capitalul, pasul, riscul, factorul, marja, avantajul, comisionul minim și protecția statistică. **Închidere** — volum permis înainte și după fiecare limită, reevaluat contractual la volumul real. Se păstrează 300 EUR.

**R04 · P0 · Cod.** closedIr este comun și utilizează NET rezidual normalizat la sigma rămasă. Pragul statistic operează pe opt săptămâni, minimum opt cicluri. **Închidere** — separarea statisticilor globale și locale cu urmărirea riscului comun. Se compară contribuțiile prin același traseu și se păstrează protecția globală.

**R05 · P0 · Verificat.** Toate cele 28 de rezultate folosesc condiții contractuale curente proiectate retrospectiv. Marja per unitate rămâne constantă în replay chiar când nominalul se schimbă. **Închidere** — sursă datată pe instrument, direcție, volum și timp, verificare conversie, swap, comision, spread, goluri și paritate cu estimarea brokerului. Se păstrează explicit necunoscutul.

**R06 · P0 · Contraexemplu NAV.** În absența equity anterioare, adaptorul poate transmite floating zero. Sold 300, equity 210, depunere simulată 100. DD economic 30% poate deveni aparent 22,5% după marcarea equity 310 cu unități incorecte. **Închidere** — reconstrucție deterministă verificată înainte și după flux sau refuz sigur când datele lipsesc. Se testează și retragerea, simultaneitatea și restartul. Vezi CashFlowAdjustedPeakEngine.ApplyCashFlow și CleanSlateCloudStatelessAdapter.

**R07 · P0 · Reprodus local în Python.** În B3, pentru același stop 99,6 și NET −0,50, variația MID de final 98/100/102 produce BRUT −2/0/+2 și spread −1,50/+0,50/+2,50. Există și asocierea close M5 cu timpul open. **Închidere** — prețuri și timestampuri cauzale LONG/SHORT la stop, gap și ieșire normală. Nu se extrapolează la C# fără test.

**R08 · P0 · Reprodus local cu executant simulat.** mxm_unified_workflow_helpers.py poate omite specificații după segment incomplet și raporta două segmente complete când numai unul este complet. Indicatorul final a rămas fals în martorul testat. **Închidere** — reluare mixtă cu termsComplete verificat și numărătoare din starea fiecărui segment.

### Predicție, învățare și profitabilitate

**E01 · P0 · Recalculat.** [C1 Macro](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740) contabilizează 143.904 combinații simbol–orizont, 14.522 semnale deja filtrate, 14.412 maturizări, 110 în așteptare. Media Shadow +20,3511 bps este per experiență MID, cu costuri aproximative. 11.513 NO_NET_EDGE, 2.592 GRANULARITY_FRONTIER, 342 alte refuzuri, 75 admiteri, 3 fără cotație, 72 intrări, 70 cicluri, 6 reduceri și 2 ieșiri terminale. BRUT −10,6796 EUR, swap +6,4743 EUR, NET −6,6628 EUR. Toate trei instrumentele au BRUT negativ. **Închidere** — un ID de la oportunitate la maturizare, inclusiv refuzuri, cu etichete MID, BID/ASK, executabil, management, NET și contribuție de portofoliu la orizonturi comparabile.

**E02 · P0 · Cod.** Etichetele folosesc timp UTC, Shadow numără pași H1 globali, iar poziția numără bare H1 ale simbolului. De la 10:45 până la contorul H4 la 14:00 pot trece 3h15. **Închidere** — cazuri M15/H1, sesiune scurtă, weekend, oră de vară și gap. Se înregistrează maturitatea economică, scadența și fill-ul distinct.

**E03 · P1 · Cod și ipoteză.** În C1, 14.412 actualizări RLS, zero acceptări Shadow directe în calibrator, 70 observații monetare. Adaptorul primește indirect Shadow și tranzacții. Ponderea 1/H nu certifică independența. Estimatorul comun se poate activa mai repede prin adăugarea seriilor corelate. **Închidere** — rulări pereche pe canale, cu serii redundante, control negativ și intervale de incertitudine pe blocuri. Se atribuie schimbarea deciziei și NET, inclusiv când nu se consumă experiență.

**E04 · P0 · Cod și rezultat.** [#1275](https://github.com/mariancradulescu/mxm-quant-cloud/pull/1275) consolidează fragmentele în fitness. Controlul C2/C3·17 păstrează NET +0,961 EUR și aceeași amprentă zilnică, iar NET eligibil trece de la −9,577 la +0,961 EUR. La închiderea finală, calibratorul, adaptorul și closedIr pot folosi numai restul poziției. **Închidere** — se verifică separat rezultatul întregii decizii, al reducerii și al restului. Exemplu +20 și −12 trebuie să dea +8 pe poziție, un singur ciclu și nicio dublare de suport. Se testează și restul deschis la final.

**E05 · P1 · Recalculat.** C2 Breakout are 46 de cicluri, 35 de reduceri, NET total +7,7556 EUR și NET eligibil vechi −12,6367 EUR. Săptămâna 2025-W14 aduce +23,6162 EUR. Restul însumează −15,8607 EUR. Reeșantionarea exploratorie anterioară pe blocuri de 2/4/8 săptămâni a inclus zero în toate cele trei intervale de 95% față de control. **Închidere** — refacere cu contabilitatea corectă și test prospectiv de persistență. Nu se elimină retrospectiv săptămâna din rezultat.

**E06 · P1 · Verificat descriptiv.** În cele șase brațe trend C3 apar 858 ieșiri HORIZON, 89 STOP, 4 FLOOR_GUARD și 1 CLOSE managerial din 952. Alte 88 reduceri, zero rotații. **Închidere** — comparație pe aceleași intrări cu politica actuală și reevaluare cauzală a continuării. MFE și MAE descriu traseul ulterior și nu pot fi utilizate anticipat. Nu se instituie o ieșire temporală universală.

**E07 · P0 · Cod și telemetrie.** Calea suborară folosește ScoreLowerBound și avantajul brut al semnalului. Calea orară trece prin clasament cu corelații și EvaluateTuple. C3·25 cooldown are 357 semnale pozitive, 184 episoade Shadow și 1.041 suprimări după emitere. C2 denumit M5 folosește implicit pas de emitere M15 cu informație M5. **Închidere** — decizii identice pe același flux de control, numărători separat pe traseu și comparație cooldown după semnal, admitere sau fill. Registrul motivelor trebuie să dovedească lipsa tranzacțiilor forțate, căutarea FORCED în ieșiri este insuficientă.

**E08 · P1 · XIX-A.** BRUT și NET trebuie raportate pe poziție consolidată, per risc inițial, per equity la decizie, per marjă și oră ocupată. C3·17 cooldown are 45 câștiguri și 77 pierderi. Raport realizat 1,44 și rată 36,89%, sub echilibrul 40,92% la aceleași mărimi medii. Raportul realizat diferă de R planificat. **Închidere** — distribuții și comparații cu WAIT, pe semnale identice, fără creștere artificială a volumului. La controlul de 17 instrumente, +25% costuri directe la tranzacții fixe inversează NET de la +0,961 la −0,227 EUR.

**E09 · P1 · Atribuire descriptivă.** Degradarea C3 de la 17 la 25 instrumente în EUR este −39,81 / −20,33 / −13,66 / −8,30 pentru control, M30, M15 și cooldown. Din acestea, schimbările pe vechile instrumente sunt −30,77 / −11,55 / −7,79 / −3,64. HK50 pierde 23,14 EUR în control. ETHUSD cooldown produce +12,93 și +9,69 EUR în 26 de cicluri în fiecare univers. **Închidere** — se separă accesul FX, informația nouă și autoritatea monetară prin comparații pereche. Profitul ex post nu justifică o listă fixă de câștigători.

**E10 · P1 · Arhive verificate.** [Inventar contractual](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/48727742359) din 24 noiembrie 2026. Din 5.343, 999 au cel puțin 110 h/săptămână și 212 cel puțin 160 h. Dintre cele 212, 29 sunt TEST, nouă au istoric în inventar, opt marjă observată, șapte sursă monetară, șase ambele. Cele nouă cu istoric au același program nominal. BTC are marjă ridicată, iar probele scurte DOTUSD și LTCUSD sunt negative după spread. Acțiunile SUA au pierdut în toate patru variantele C3·25, însă au contribuit pozitiv în trei variante C2. **Închidere** — măsurarea orelor efectiv suplimentare, lichidității, oportunităților distincte și aportului marginal pe săptămânile deficitare. Programul extins este criteriu de explorare, fără veto automat asupra sesiunilor scurte.

**E11 · P0 · Metodă.** 335 zile după încălzire, termenii istorici necertificați și o perioadă OOS cu independență încă nedovedită. Cifrele NET pe săptămână provin din fragmente închise. Nu dau randamentul equity săptămânale cu floating. **Închidere** — reconcilierea zilnică integrală și la granițele săptămânilor, încălzire anterioară celor 12 luni, calendar prospectiv, inventar al tuturor încercărilor și accesărilor, estimarea riscului selecției multiple. Simulările anterioare de 14% și 20% au impus matematic probabilități favorabile. Nu demonstrează performanța MXM.

**E12 · P0 · Continuitate istorică.** Campania anuală raportată cu 524.180.558 tick-uri, H1/H2/77, 358 cicluri, BRUT +56,229879 EUR, cost implicit 78,238260 EUR, NET −22,008381 EUR, circa 33,616 EUR neclasificați. În A/B/C recent, B−A +2,3747 EUR, C are 30.544 momente de equity necunoscută, 30.541 asociate JPN225-F. HARD21 A/B 4/15 și C 0/15. Aceste repere anterioare nu au fost rerulate aici. **Închidere** — restaurarea readback-ului, costuri semnate, traseu BID/ASK, finanțare, mark și peak. Statutul experiențelor observator istorice se verifică separat de Shadow C1.

**E13 · P0 · Produs.** MxmCloud.CleanSlate.cs folosește new[] { symQuote } pe calea OnBar inspectată și spread curent pentru unele ASK istorice. În adaptor, listele executive se acumulează între resetări. **Închidere** — comparație deterministă a deciziilor, volumelor și stării după restart cu simbol principal închis, sesiuni asincrone și date absente. Test de memorie pe durată lungă, OnStart, GetFitness, Grid/Genetic și worker oficial în limitele autorizate. Paritatea integrală și livrarea autonomă rămân deschise.

## Ediția 5 · Ce poate învăța și folosi efectiv modelul intraday

**E26 · P0 · Incompatibilitate matematică demonstrată.** H8 nu poate trece pragul de învățare în C2 brațul 3 și C3 Trend M15 cu sau fără pauză. H8 înseamnă o prognoză la opt ore. M15 este cadența evaluărilor. Se creează etichete și se actualizează modelul H8, dar nicio prognoză H8 nu poate trece la emiterea semnalului pe acest traseu.

Am inspectat [C2 la ac240a1](https://github.com/mariancradulescu/mxm-quant-cloud/blob/ac240a108e8acae4f99b89571fe2bbbc31ceb8c5/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L541) și [C3 la 0e85f67](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CausalIntradayStructureSignalEngine.cs#L602), conform headCommit din rapoartele de custodie. Bloburi GitHub 38b5b2517cd859b6acfc9e1b18d43410d2073533 și 346a715d2477541f66b6e4e249ca934ded374ea5. Proveniența consultată nu include hash individual pentru acest fișier. Numele FullM5Cadence din C2 poate induce în eroare, parametrul efectiv fiind 15 minute.

Pentru H ore și q evaluări pe oră, fiecare actualizare reușită adaugă 1/(Hq) la masa ponderată. Coeficientul de păstrare este λ = exp(−1/400). Din valoarea inițială zero, N după n actualizări este (1−λⁿ)/(Hq(1−λ)). Pragul este 20. N este suma ponderilor istorice, fără garanția independenței statistice. Codul C3 relevant se află la liniile 85–90, 158–190, 281, 602, 831, 860, 1118 și 1184.

| Cadență | Orizont | Limita lui N | Prima actualizare cu N ≥ 20 |
|---|---|---:|---:|
| M30 | H4 | 50,0625 | 204 |
| M30 | H8 | 25,0313 | 642 |
| M15 | H4 | 25,0313 | 642 |
| M15 | H8 | 12,5156 | imposibil |

Am repetat recurența în Python pentru 100.000 de actualizări în fiecare caz. Eroarea absolută față de limită a fost sub 10⁻⁹. Proba imposibilității este formula geometrică. Mai mult istoric sau mai multe instrumente nu schimbă plafonul la acești parametri.

**E27 · P0 · Verificare în rezultate și efect asupra comparațiilor.** Am verificat în rapoartele native EffectiveObsByHead, apoi cycles.byHorizon în rapoartele de custodie. Au fost 14 modele H8 în C2 brațul 3 și șapte pentru fiecare dintre cele patru configurații M15 din C3. Toate cele 42 de valori finale sunt sub 20, maxim 12,515632 prin rotunjire. Nu există cicluri H8 în aceste brațe. Cele două variante M30 au efectiv H8.

| C3 M30 | Cicluri eligibile H4 | NET H4 € | Cicluri eligibile H8 | NET H8 € |
|---|---:|---:|---:|---:|
| 17 instrumente | 115 | −21,0355 | 45 | +11,9191 |
| 25 instrumente | 128 | −27,7575 | 60 | −1,6845 |

Sumele NET includ fragmentele atribuite fiecărui orizont. Câștigul H8 din primul univers nu persistă în al doilea. Activarea H8 la M15 nu are efect economic cunoscut. Pentru comparația cadențelor este necesar un control H4 comun rerulat cu portofoliu complet. Eliminarea contabilă a H8 nu restabilește marja și oportunitățile concurente.

**Cât explică H8 din WarmupRejects.** La M15 C3 fiecare evaluare H4 care ajunge la filtrul ATR, la filtrul LCB, la emitere sau la suprimare prin pauză are o evaluare H8 pereche, respinsă la pragul 20. În C2 pot supraviețui două orizonturi, H2 și H4, de aceea am împărțit suma contoarelor de mai jos la doi și am rotunjit în sus. Limitele sunt conservatoare.

| Braț | ATR + LCB + emise + suprimate | WarmupRejects | Minimum din H8 | Proporție minimă |
|---|---:|---:|---:|---:|
| C2 braț 3 | 544.087 | 293.103 | 272.044 | 92,81% |
| C3·17 M15, fiecare variantă | 62.147 | 72.541 | 62.147 | 85,67% |
| C3·25 M15, fiecare variantă | 79.695 | 90.743 | 79.695 | 87,82% |

Acestea sunt evaluări de model. Nu se pot transforma în tranzacții potențiale sau profit ratat. WarmupRejects include și lipsa istoricului ATR. În C3·25, cele 1.931 emiteri fără pauză corespund aritmetic la 890 emiteri și 1.041 suprimări cu pauză. În C3·17 sunt 1.509 față de 665 și 844. Perechile au aceleași valori finale ale maselor ponderate și același număr de actualizări RLS, inclusiv 168.489 la 25 instrumente. Nu se deduce identitatea fiecărui eveniment.

**E28 · P1 · Memoria depinde de numărul actualizărilor comune.** În C3 cheia este clasa de active, orizontul și regimul. Un instrument care nu este finanțabil poate contribui la model înaintea selecției monetare. Înjumătățirea ponderii istorice se produce după aproximativ 277 de actualizări reușite ale aceleiași chei. Dacă exact un simbol aduce o actualizare la fiecare M15, aceasta înseamnă circa 69,3 ore active. La nouă simboluri simultane cu aceeași cheie înseamnă 7,7 ore. Exemplu idealizat, fără date lipsă. Diversificarea poate schimba și memoria pe oră. În C1 Macro, EWLS aplică deprecierea o dată pe clasă activă și moment, cu parametru implicit 1.500. Rezultatul H8 nu se transferă automat la C1.

Această recurență N este crescătoare de la zero pentru fiecare cheie fixă. Odată depășit pragul, aceeași cheie nu poate reveni sub 20 numai prin această formulă. H8 este blocat de la început. Constatarea nu explică singură scăderea de la începutul la sfârșitul perioadei observată în E22. Rămân de verificat schimbările de regim, de compoziție, de prognoză și de cost.

**E29 · P1 · Protecția statistică poate înceta fără o tranzacție câștigătoare.** În [alocator](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L93) sunt luate în calcul ultimele 56 de zile, cu limita din stânga exclusă. Sub opt închideri, Tripped este fals. Prin urmare, o oprire permanentă cauzată exclusiv de această statistică după încetarea închiderilor este incompatibilă cu formula curentă. Bugetul rămas față de maximul equity se calculează separat. Lista closedIr din evaluator este comună. Ultimul fragment al poziției intră cu NET raportat la sigma rămasă, chiar dacă pentru raportarea finală au fost consolidate reducerile. R04 rămâne deschis.

Test sintetic al formulei cu lag 4 și multiplicator 1,645. Opt rezultate normalizate cu patru valori +0,10 și patru −0,05 dau media +0,025. Alternanța dă limita inferioară +0,00549, gruparea celor pozitive urmată de cele negative dă −0,03669. Doar a doua activează pragul −0,02. Sensibilitatea la dependență este intenționată. Pentru închideri simultane trebuie verificat dacă ordinea tehnică poate schimba decizia fără schimbare economică.

### Experimente prioritare

1. Cost redus. Test de configurare pentru fiecare combinație. Dacă plafonul este cel mult pragul, se marchează explicit inaccesibilă. Nu se reduce automat pragul. Se consemnează separat istoricul ATR insuficient, masa insuficientă și configurația imposibilă.
2. Cost redus. Control de identitate M15 actual față de H4 cu H8 exclus numai din emitere, păstrând toate actualizările. Se cer aceleași decizii și rezultate. O emisie H8 autentică pe configurația inspectată ar infirma diagnosticul și ar impune verificarea versiunii rulate.
3. Cost mediu. Compararea M15 și M30 pe H4 comun, apoi H8 numai ca observator cu uitare definită în timp activ. Pentru un lot simultan de actualizări se aplică o singură depreciere temporală, cu ponderi pentru dependența dintre simboluri. Se verifică inclusiv duplicarea unui flux și permutarea simbolurilor. Masa ponderilor nu certifică singură precizia. Costul este calcul local și stare limitată pe cheie. Trebuie demonstrată reconstrucția deterministă în cBot.
4. Cost mediu. Model adaptiv și copie înghețată prospectiv pe aceleași date, contabilitate pe săptămână înainte și după fiecare filtru. Pentru protecție se compară rezultatul consolidat pe poziție și riscul inițial cu formula veche în mod observator. Se păstrează protecția globală. Promovarea cere îmbunătățire NET independentă, recurență, HARD21, DD strict sub 30% și minimum 12 luni efective.

**Verificări.** Cele 38 de teste Python Track C au trecut prin unittest în structura research. Recurența și statistica protecției au fost verificate separat în Python. Fără recompilare .NET, fără registre individuale sigilate, fără execuții externe sau modificări în GitHub. Edițiile precedente sunt păstrate mai jos.

## Ediția 4 · Activitatea scade în toate seriile analizate

**E22 · P0 · Persistența ciclurilor.** Am recitit 28 de perechi de rapoarte native și de custodie. Fiecare raportează acoperire completă conform propriei reguli. Suma săptămânală a ciclurilor eligibile inclusiv săptămânile parțiale coincide cu totalul nativ. Au rămas 24 de amprente distincte equity_daily.csv. Am verificat că seriile cu aceeași amprentă au aceleași valori săptămânale de BRUT, NET și cicluri în cele 47 de săptămâni eligibile comune. Datele sunt din aceeași perioadă și împart componente de cod. Nu sunt 24 de replicări independente.

Compararea primelor cu ultimele 12 săptămâni eligibile, 2024-W45–2025-W04 și 2025-W28–W39, indică mai puține cicluri în fiecare serie. Am repetat comparația pentru mai multe lungimi. Sumele descriu activitatea simulărilor separate, fără a însuma capitaluri.

| Săptămâni la fiecare capăt | Primele | Ultimele | Serii în scădere |
|---|---:|---:|---:|
| 4 | 2.218 | 44 | 24/24 |
| 8 | 3.710 | 109 | 24/24 |
| 12 | 4.870 | 182 | 24/24 |
| 16 | 5.630 | 334 | 24/24 |
| 20 | 6.221 | 483 | 24/24 |
| 23 | 6.673 | 713 | 24/24 |

| Exemplu | Primele 12 | Ultimele 12 | DD maxim raportat |
|---|---:|---:|---:|
| Val 6 | 2.602 | 0 | 27,38% |
| Val 7 | 1.134 | 0 | 26,94% |
| C1 Macro | 35 | 10 | 5,85% |
| C2 braț 3 | 201 | 21 | 10,69% |
| C3·25 M15 | 37 | 17 | 9,21% |
| C3·25 M15 cu pauză | 35 | 12 | 8,25% |

Val 6 și 7 domină suma inițială. Eliminându-le, rămân 1.134 față de 182. Ultimele lor cicluri eligibile apar în 2025-W14 și W19. Ca sensibilitate, folosirea pragului curent de 72% din maximul raportat lasă doar 1,98 și 3,33 EUR între soldul final și acest prag. Este o aproximație, fără atribuirea regulii actuale fiecărei versiuni vechi. C1 Macro și C3·25 cu pauză păstrează în aceeași aproximație circa 69,50 și 67,89 EUR. Apropierea de prag nu explică singură fenomenul. Posibile cauze sunt schimbarea pieței, datele lipsă la momente decisive, degradarea predictorului, selecția, restricțiile monetare și acumularea de stare. Nu este demonstrată o scădere monotonă sau o cauză comună.

**E23 · P0 · Limita mecanică HARD21.** 47 × 21 = 987 cicluri este condiție necesară. Pentru fiecare săptămână am luat separat maximul numărului de cicluri din cele 24 de traiectorii deja calculate. În 26 de săptămâni există cel puțin o traiectorie cu 21 cicluri, în 19 există una cu 21 și BRUT pozitiv, în 14 una cu 21 și NET pozitiv. Suma deficitelor rămâne 299 chiar la alegerea maximului săptămânal. În 12 săptămâni nici suma tuturor ciclurilor, inclusiv suprapuneri, nu ajunge la 21. În 2025-W35 sunt două în total. Acesta este un diagnostic retrospectiv al rezultatelor închise. Nu limitează o politică nouă și nu măsoară oportunitățile neexecutate. NET pe fragmente închise nu este variația săptămânală de equity.

**E24 · P0 · Separarea ofertei de semnale de execuție.** În cele șase brațe Trend C3, numărul de semnale admise de autoritate în întregul interval este mai mic decât necesarul de 987. Sub ipoteza cel mult unui ciclu per semnal, fără poziții inițiale, chiar conversia integrală a listei fixe ar lăsa deficitul de mai jos. Un replay diferit poate genera o altă listă prin expuneri, equity sau filtrare. Semnalele nu sunt datate săptămânal în rezumatele analizate.

| Braț | Semnale admise | Deficit minim față de 987 | Cicluri în săptămâni eligibile | Săptămâni fără cicluri |
|---|---:|---:|---:|---:|
| 17 M30 | 408 | 579 | 160 | 11 |
| 17 M15 | 226 | 761 | 142 | 15 |
| 17 M15 cu pauză | 190 | 797 | 122 | 16 |
| 25 M30 | 656 | 331 | 188 | 9 |
| 25 M15 | 418 | 569 | 186 | 12 |
| 25 M15 cu pauză | 357 | 630 | 154 | 15 |

C1 Macro are în schimb 14.522 semnale admise, 70 cicluri eligibile și 32 săptămâni fără cicluri. Numărul brut de semnale nu stabilește singur remediul.

**E25 · P1 · Amplitudine la lotul minim.** La 300 EUR, reperul de 14% înseamnă 42 EUR. Pentru exact 21, 42 sau 84 cicluri, cu variație nulă a rezultatului flotant și fără alte rezultate, media NET cerută este 2, 1 sau 0,50 EUR. Pentru 21 cicluri la 20% și 30% ar fi 2,86 și 4,29 EUR. Scenariile nu sunt obiective aprobate sau proiecții. În C3·25 M15 cu pauză, la aceeași rată de câștig 55/154 și pierdere medie 0,4947 EUR, o medie de 2 EUR ar necesita câștig mediu de 6,49 EUR, față de 0,6234 EUR. Este o egalitate de medii, nu o predicție.

Instantaneu atTradeStart din C3·25 M15 cu pauză. Pentru noționalul minim N și costul indicat c în bps, amplitudinea brută orientativă necesară pentru NET x este 10.000 × x/N + c. Aproximația presupune instrument liniar, curs fix și costul instantaneului. Nu este un prag de tranzacționare.

| Simbol | N EUR | Mișcare pentru +2 EUR | Pentru +0,50 EUR | Numai 5% × N în EUR |
|---|---:|---:|---:|---:|
| ETHUSD | 24,48 | 8,309% | 2,182% | 1,22 |
| SpotCrude | 63,86 | 3,230% | 0,881% | 3,19 |
| JPN225-F | 235,61 | 0,895% | 0,258% | 11,78 |
| EURUSD | 1.000,00 | 0,211% | 0,061% | 50,00 |
| BTCUSD | 666,03 | 0,371% | 0,146% | 33,30 |

La 300 EUR plafonul de 4,5% este 13,50 EUR. În filtrul C3 de 5%, EURUSD și BTCUSD îl depășesc deja înainte de gap și costuri. BTCUSD depășește și limita de marjă de 105 EUR. Aceste calcule aproximează filtrul folosind valorile din instantaneu. Celelalte trei nu sunt automat admisibile. Clasificarea din dynamicUniverse și selecția autorității sunt etape diferite. Sursa tehnică este [NativeExecutiveAuthority](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L60).

### Experiment de separare a cauzelor

1. Cost redus. Contoare săptămânale pe instrument, familie și orizont pentru bare așteptate și valide, evaluări, predicții, semnale înainte de pauză, eligibilitate monetară, încadrare în risc, intrări, ieșiri, timp blocat și motiv. Se verifică identitatea controlului. Prima pierdere persistentă de volum localizează etapa. Fără resetarea capitalului.
2. Cost mediu. Recalculare exclusiv observator la fiecare moment, cu aceleași cotații și parametri. Se separă efectul equity și al expunerii de cel al prognozei prin reevaluarea restricțiilor cu buget de referință constant, fără a deschide poziții și fără a include acest diagnostic în calificare. Dacă scăderea apare înaintea testului de finanțare, ipoteza exclusiv monetară cade.
3. Cost mediu. Se compară la aceleași momente modelul adaptiv cu o copie înghețată prospectiv, pe aceleași date cauzale. Se măsoară rata predicțiilor și NET executabil la orizonturi predefinite, grupând semnalele suprapuse. Dacă și copia înghețată se rarefiază similar, se investighează prioritar distribuția intrărilor, sesiunile și calitatea datelor. Se păstrează testul final separat.
4. Pentru lot indivizibil se estimează valoarea incrementală HOLD față de CLOSE, inclusiv persistența prognozei și costul oportunității eliberate. Punct de plecare teoretic, [Gârleanu și Pedersen, Dynamic Trading with Predictable Returns and Transaction Costs](https://www.nber.org/papers/w15205). Portofoliul continuu din studiu nu validează loturi discrete MXM. Se respinge schimbarea dacă diferența NET nu persistă după costuri și risc. Calificarea rămâne comună, cu toate constrângerile OWNER.

Registrul păstrează edițiile precedente. Analiza folosește artefactele existente, fără rulări noi în GitHub, fără registre individuale sigilate și fără recompilare .NET.

## Ediția 3 · Ce se poate încasa dintr-o poziție

Continuarea XIX-A, R03 și E14–E17. Calcule din brațele 1–3 ale [C3 cu 17 instrumente](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) și [C3 cu 25](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267), pe aceleași perioade. Totalurile sunt verificări aritmetice între simulări alternative. Nu reprezintă un portofoliu cumulat sau probe independente. M15-P desemnează pauza după emiterea semnalului.

**E18 · P0 · Limita efectivă a reducerilor parțiale.** Am verificat pentru fiecare braț egalitatea ADMIT + ADMIT_BREAKER_MIN_VOLUME = intrări. [Alocatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeContinuousRiskAllocator.cs#L661) fixează volumul la minim când protecția este activă. [Managerul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L280) cere minimum contractual atât pentru partea închisă, cât și pentru rest. Pentru fiecare braț, pozițiile distincte reduse sunt cel mult minimul dintre admiterile obișnuite și evenimentele de reducere.

| Univers și braț | Intrări | Minim impus | Reduceri | Cel mult poziții reduse | NET reduceri € | NET total € |
|---|---:|---:|---:|---:|---:|---:|
| 17 M30 | 160 | 132 | 35 | 28 | 20,802 | −9,116 |
| 17 M15 | 142 | 133 | 10 | 9 | 10,273 | −11,408 |
| 17 M15-P | 122 | 110 | 15 | 12 | 14,034 | −6,382 |
| 25 M30 | 188 | 179 | 4 | 4 | 1,033 | −29,442 |
| 25 M15 | 186 | 177 | 8 | 8 | 6,451 | −25,066 |
| 25 M15-P | 154 | 141 | 16 | 13 | 13,417 | −14,683 |

Cel mult 74 din 952 au fost reduse. Cel puțin 878 (92,23%) nu au avut nicio reducere. Minimum 14 dintre cele 88 de evenimente sunt reduceri suplimentare ale unor poziții deja reduse. Dintre cele 88, 65 revin ETHUSD, 9 SpotBrent, 8 SpotCrude, 6 AMD.US, deduse prin cycles minus hard21EligibleCycles pe simbol, fără poziții terminale la sfârșitul perioadei. Suma a fost reconciliată pe fiecare braț. Cei +66,0083 EUR ai fragmentelor reduse și −162,1046 EUR ai celorlalte închideri nu permit atribuirea efectului reducerii. A doua categorie include și pozițiile niciodată reduse.

**E19 · P0 · Capturarea avantajului și restituirea profitului.** În Program.cs 2848–2849, maximul este actualizat la evaluările H1 valide și redimensionat după reducere. În apm.cs, BestUnrealizedNetEur și RealizedSoFarEur sunt câmpuri ale datelor primite, fără utilizare în formula de capturare sau în decizia managerului inspectat. Pentru avantaj inițial pozitiv, fracția este profitul lichidabil curent împărțit la avantajul inițial al volumului rămas, limitată la [0,1]. Pragurile sunt 65% și minimum 0,25 EUR. La 1 EUR avantaj inițial și +0,50 EUR curent, maximul anterior de +0,50 sau +3 EUR conduce la aceeași fracție de 50%. Acesta este un exemplu logic. Restituirea reală pe poziție nu poate fi măsurată din rezumate.

Când reducerea este cerută și imposibilă, managerul întoarce HOLD în configurația obișnuită, cu excepția volatilității de urgență de cel puțin 3×, după regulile prioritare. Nu cunoaștem numărul de activări blocate. Nu rezultă că orice blocare trebuia convertită în CLOSE.

**E20 · P0 · Câștig și pierdere efectivă după costuri.** În aceste șase brațe nu există poziții terminale de final și numărul câștigătorilor plus cel al pierzătorilor coincide cu intrările. [Evaluatorul](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L260) însumează fragmentele pe identificator. Pentru NET N și factor de profit F, pierderile absolute însumate sunt N/(F−1), iar câștigurile sunt F ori acea sumă. Raportul realizat nu măsoară riscul planificat la intrare.

| Braț | Câștiguri/pierderi | Câștig mediu € | Pierdere medie € în modul | Raport realizat | Raport la echilibru cu același număr de câștiguri | NET/poziție € |
|---|---:|---:|---:|---:|---:|---:|
| 17 M30 | 77/83 | 0,8140 | 0,8650 | 0,941 | 1,078 | −0,0570 |
| 17 M15 | 52/90 | 0,6505 | 0,5026 | 1,294 | 1,731 | −0,0803 |
| 17 M15-P | 45/77 | 0,7663 | 0,5307 | 1,444 | 1,711 | −0,0523 |
| 25 M30 | 80/108 | 0,4821 | 0,6297 | 0,766 | 1,350 | −0,1566 |
| 25 M15 | 65/121 | 0,4848 | 0,4676 | 1,037 | 1,862 | −0,1348 |
| 25 M15-P | 55/99 | 0,6234 | 0,4947 | 1,260 | 1,800 | −0,0953 |

BRUT −53,9695 EUR, spread 34,7075, comisioane 4,9773, slippage 7,3277, swap +4,8858, NET −96,0963. Toate șase sunt negative BRUT. La aceleași intrări și ieșiri, eliminarea contabilă a spreadului, comisioanelor și slippage-ului, cu păstrarea swapului, lasă cinci brațe negative. Singura excepție este 17 M30 la +2,0818 EUR. Această operație nu resimulează selecția.

**E21 · P1 · Contribuția petrolului.** SpotBrent plus SpotCrude dau NET +2,48 și +2,94 EUR pe M30, −19,47 și −19,47 pe M15, −19,32 și −19,47 pe M15-P, în ordinea 17/25. În M15-P la 25, celelalte simboluri însumează +4,79 EUR. ETHUSD aduce +9,69 EUR, deci restul fără cele trei este negativ. Diferența între M30 și M15 poate include orizonturi H8 față de H4, selecție și concurență pentru capital. Interdicția retrospectivă a petrolului nu este justificată.

### Experimente ordonate după informația obținută

1. Cost mic. Înregistrarea motivelor HOLD și a volumului posibil înainte de protecție, fără relaxarea limitelor. Reconcilierea pe ID a fiecărei reduceri. Separarea reducerilor pentru volatilitate de cele pentru profit. Control identic înainte și după instrumentare.
2. Cost mediu. La fiecare punct cauzal M5 valid se calculează valoarea totală a poziției ca NET deja realizat plus NET de lichidare al restului. Maximul anterior minus valoarea curentă măsoară restituirea la acele momente. Se păstrează separat maximul pe întreaga viață și cel al volumului rămas. Se raportează costurile o singură dată, timpul, riscul inițial, equity la intrare și marja integrată în ore. Datele lipsă rămân necunoscute. Un maxim ulterior nu poate servi drept semnal anticipat.
3. Cost mediu. Pentru volumul minim se compară HOLD și CLOSE pe prima cotație legal executabilă, inițial doar pentru blocări motivate de profit. Pentru pozițiile divizibile se compară și REDUCE. Protecțiile obligatorii rămân active. Se respinge schimbarea dacă diferența NET după costuri nu persistă pe perioade independente sau dacă rezultatul depinde de câteva episoade ETHUSD.
4. Cost mai mare. Test pereche M15/M30 cu H4 comun și aceeași politică de pauză, apoi H8 separat. Se măsoară contribuția incrementală a fiecărui instrument la capitalul comun, inclusiv ce oportunități a înlocuit. Se repetă în portofoliul unic de 300 EUR, cu verificarea HARD21, DD și a celor 12 luni efective. Niciuna dintre comparațiile descriptive actuale nu califică produsul.

Ediția 3 păstrează integral analiza anterioară. Nu a fost recompilat .NET, nu au fost deschise registrele sigilate și nu s-a modificat GitHub.

## Investigația din ediția 2 · Ce poate vedea managerul unei poziții



**E14 · P0 · Informație eliminată înainte de management.** La evaluarea executivă, lista de poziții deschise conține perechi instrument–orizont. Dacă perechea există, autoritatea respinge semnalul indiferent de sens. Managerul caută apoi semnalul cu scor maxim pentru instrument numai în lista admisă pentru intrare, fără egalitate de orizont. Când nu găsește nimic, păstrează direcția poziției, încredere zero și avantajul inițial redus proporțional cu timpul rămas. Acesta nu este un vot nou în favoarea poziției. Eligibilitatea de a deschide încă o poziție condiționează astfel informația folosită pentru a o închide pe prima.

Exemplu sintetic la a doua bară, cotație validă, fără scadență, simbol eligibil, un singur semnal opus cu scor 2, avantaj inferior pozitiv. Pentru LONG H4, SHORT H4 dispare. SHORT H8 poate ajunge la manager și genera CLOSE la 2/3. Dacă H4 și H8 sunt ambele ocupate, niciunul nu trece. Cele șase verificări simetrice LONG/SHORT au trecut în modelul logic. Alte cauze de închidere rămân posibile. Un H4 nou are alt moment final decât timpul rămas al poziției H4. Vizibilitatea lui nu justifică automat ieșirea.

| Rulare și braț | Emise | Rest după admise și neexecutabile | Evaluări manager | CLOSE executate | Reduceri |
|---|---:|---:|---:|---:|---:|
| 50694503740 Macro | 37.995 | 1.541 | 1.608 | 10 | 6 |
| 50709525432 Breakout | 1.173 | 15 | 153 | 0 | 35 |
| 50721079468 M30 | 1.560 | 157 | 637 | 0 | 35 |
| 50721079468 M15 | 1.509 | 238 | 419 | 0 | 10 |
| 50721079468 M15 cooldown | 665 | 21 | 360 | 0 | 15 |
| 50725210267 M30 | 1.987 | 208 | 752 | 1 | 4 |
| 50725210267 M15 | 1.931 | 320 | 541 | 0 | 8 |
| 50725210267 M15 cooldown | 890 | 26 | 452 | 0 | 16 |
| Total Trend C3 | 8.542 | 970 | 3.161 | 1 | 88 |

Restul se calculează prin EmittedCandidates − admittedSignals − notExecutableUniverseRejects. În C1 Macro, 37.995 − 14.522 − 21.932 = 1.541. În cele două versiuni de autoritate C1 și main inspectate, a treia ramură este SKIP_ALREADY_OPEN_SYMBOL_HORIZON. Pentru C2 păstrez restul ca diferență aritmetică. Aceste contoare includ ambele sensuri și, când există, momente suborare. Ele nu numără inversări pierdute. Brațele refolosesc piețe și intervale. Numărul de observații independente este necunoscut.

**E15 · P0 · Ramură inaccesibilă în configurația executivă analizată.** La intrare avantajul inițial în EUR este limitat inferior la zero. Reducerea proporțională păstrează semnul. Fără semnal, cu unul aliniat sau cu o opoziție slabă, avantajul rezidual rămâne nenegativ. Un reziduu negativ cere semnal opus cu încredere de minimum 0,55. ACTIVE_EDGE_DEGRADATION cere minimum două bare și reziduu sub −1,5 × costul nenegativ de închidere. Orice asemenea caz îndeplinește deja condițiile ACTIVE_SIGNAL_REVERSAL, care returnează prima. Concluzia privește date valide, traseul executiv și configurația Wave2AntiChurnApmConfig. Nu exclude stopurile, rotația sau alte cauze de CLOSE.

Testul W6_SEM_M1_CLOSE_ON_EDGE_DEGRADATION injectează direct +0,05 EUR cu cost 0,10 EUR și configurația implicită, unde RequireNegativeResidualForEdgeClose este fals. În execuția studiată este adevărat. Testul verifică o funcție izolată. Pentru acoperirea reală trebuie urmărit un caz de la semnal până la motivul final.

Reproducere Python a celor două predicate, fără compilare .NET. Produs cartezian cu poziție ±1, direcție −1/0/+1, încredere 0/0,30/0,549/0,55/0,79/0,80/0,99, bare 1–7, bază 0/0,01/1 EUR, magnitudine nouă 0,01/0,5/2 EUR, cost 0/0,01/0,5 EUR. Reziduu egal cu baza la absență, magnitudine pozitivă la aliniere, minus magnitudine la opoziție puternică, altfel bază × (1 − încredere). Din 7.938 combinații sintetice, 864 satisfac degradarea înainte de prioritate, zero după inversare. Sunt cazuri logice, inclusiv unele redundante, fără interpretare statistică. Un traseu nativ valid cu aceeași configurație care produce acest motiv ar infirma concluzia.

**E16 · P1 · Același prag are sens diferit.** Încrederea s/(1+s) cere s ≥ 11/9 după două bare sau s ≥ 4 pentru derogarea timpurie. C1 Macro folosește în numărător predicția brută minus cost, după filtrul de incertitudine. C3 scade și penalizarea de incertitudine în scor. Numitorul este maximul dintre costul în bps și 1 bps. La brut 6, cost 2 și penalizare 2 bps, C1 produce scor 2, C3 scor 1. Același caz opus trece pragul obișnuit numai în C1, dacă este vizibil. Valorile nu sunt probabilități calibrate.

În C3 se pot decide intrări M15/M30 fără apel echivalent al managerului la acel pas. Reevaluarea H1 cere bară validă și conversie. Scadența precedă managementul. Pentru H4 rămân cel mult trei asemenea ocazii înainte de scadență, dintre care prima cere derogarea pentru inversare. Protecțiile M5 rămân distincte. Selecția celui mai bun orizont și pauza după emitere pot elimina informația chiar înainte de autoritate.

**E17 · P0 · Limita inferenței Shadow.** Proporția pozitivă × 14.412 dă 7.525 pozitive și 6.887 nepozitive. Chiar presupunând că toate cele 72 de intrări au maturizat, media și proporția singure permit ca toate cele 72 să fie în oricare dintre grupuri. Exemplu artificial cu aceleași două statistici, 7.525 valori de +100 bps și 6.887 de −66,676337 bps. Alegerea celor 72 schimbă semnul fără să modifice media globală. Acest exemplu nu reconstruiește distribuția observată. Nu putem atribui pierderea managementului sau filtrării din medii.

### Proba decisivă propusă pentru E14–E17 și XIX-A

1. Cost mic. Într-un replay izolat, păstrarea observației înaintea filtrelor de intrare și a pauzei, cu marcaj UTC, sens, orizont, scor, motiv de refuz, poziție, timp rămas și acțiune ipotetică. Fără ordine suplimentare. Verificarea identității rezultatului controlului după instrumentare. Separat, asocierea tuturor celor 72 cu Shadow maturat, în așteptare sau lipsă și cu prețul executabil pentru același moment final.
2. Cost mediu. Pe aceleași intrări, compararea vizibilității curente cu observația de același orizont la H1, apoi separat cu reevaluarea la cadența nativă. Păstrarea acelorași protecții și costuri. Pentru fiecare poziție se consolidează toate reducerile. Se măsoară diferența NET în EUR, ca procent din equity la intrare și în multipli ai riscului inițial, plus câștig mediu, pierdere medie, cost și marjă-ore. La risc lipsă se marchează necunoscut. Se evită dubla taxare a spreadului.
3. Cost mai mare. Estimarea valorii continuării față de lichidarea imediată pe durata rămasă, inclusiv finanțare și costuri incrementale, fără condiția unei inversări. Predicția trebuie testată cronologic. Simplul schimb de prioritate între reguli ar putea schimba doar motivul raportat.
4. Respingere și validare. Dacă nu apar opoziții relevante sau nu se îmbunătățește NET după costuri, se respinge explicația economică pentru acel eșantion. Se repetă cu portofoliu comun de 300 EUR, marjă eliberată și intrări concurente, pe săptămâni pereche și blocuri temporale, cu perioadă independentă și tarife verificate. Se păstrează HARD21, DD strict sub 30% și minimum 12 luni efective. Un spor de profit în simularea cu intrări fixe nu califică produsul.

**Organizare propusă.** Autorul raportează traseul complet al regulii, auditorul încearcă să producă un contraexemplu, directorul decide pe baza diferenței economice față de control. Această probă poate fi cerută rolurilor existente. Nu există încă dovadă că numărul agenților explică blocajul.

**Surse de cod** · [Evaluator C1](https://github.com/mariancradulescu/mxm-quant-cloud/blob/9ad867441be85f19b0d5c82d0a282faa5d4ae83e/research/wave2eval/Program.cs#L2140) · [Autoritate](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/NativeExecutiveAuthority.cs#L303) · [Selecție H1](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L2861) · [Configurație](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/research/wave2eval/Program.cs#L523) · [Manager](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/src/Mxm.Core/CleanSlate/CleanSlateActivePositionManager.cs#L140).

## Anexa A · 28 de rapoarte native

Numerele 0–3 sunt brațele în ordinea experimentului. C1 folosește control, Macro, RV și combinat. C2 folosește control, Breakout, schimbare de regim și cadență suborară. C3 folosește control, M30, M15 și M15 cu pauză. Valorile sunt în EUR. Costul direct însumează spreadul, comisionul și slippage-ul. Swapul are semn. NET pe intrare include eventualele închideri terminale. H21 indică săptămânile conforme din 47. Amprenta zilnică este prefixul digestului raportat pentru equity_daily.csv.

| Rulare | Intrări | Cicluri | BRUT | Cost direct | Swap | NET | NET/intrare | H21 | Amprentă |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| [V5](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50519159040) | 44 | 44 | -41,99 | 4,35 | 2,49 | -43,85 | -0,9966 | 0 | 636ab7b0db |
| [V6](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50522894516) | 3057 | 3057 | 54,13 | 128,64 | 5,50 | -69,02 | -0,0226 | 15 | 5a5900ad6d |
| [V7](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50530670603) | 1908 | 1908 | 12,18 | 95,53 | 13,62 | -69,73 | -0,0365 | 24 | c61620bda5 |
| [V8](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50548972019) | 179 | 177 | -27,33 | 5,94 | 4,94 | -28,32 | -0,1582 | 0 | f74b343c59 |
| [V9](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50556317382) | 204 | 204 | -50,40 | 10,73 | 0,46 | -60,67 | -0,2974 | 2 | 95ef936c76 |
| [V10A](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50564973621) | 204 | 204 | -50,40 | 10,73 | 0,46 | -60,67 | -0,2974 | 2 | 95ef936c76 |
| [V10B](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50574431789) | 56 | 56 | -12,26 | 3,95 | 1,68 | -14,53 | -0,2594 | 0 | c756a18e8f |
| [V11](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50580988887) | 117 | 117 | 7,56 | 9,60 | 3,96 | 1,92 | 0,0164 | 0 | 55a4890ebf |
| [V12](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50590222127) | 115 | 115 | -13,92 | 9,52 | 0,83 | -22,60 | -0,1966 | 2 | 3a80d0ac62 |
| [V13](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50599878053) | 108 | 108 | -39,02 | 6,90 | 0,40 | -45,52 | -0,4215 | 1 | 1755cfddfc |
| [B ctrl](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50669438984) | 86 | 86 | 2,29 | 3,80 | 1,72 | 0,21 | 0,0024 | 0 | fbdc090b67 |
| [B3 ctrl](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50678831562) | 86 | 86 | 2,29 | 3,80 | 1,72 | 0,21 | 0,0024 | 0 | fbdc090b67 |
| [C1·0](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740) | 86 | 86 | 2,29 | 3,80 | 1,72 | 0,21 | 0,0024 | 0 | fbdc090b67 |
| [C1·1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740) | 72 | 70 | -10,68 | 2,46 | 6,47 | -6,66 | -0,0925 | 0 | 3540ca9a06 |
| [C1·2](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740) | 4 | 4 | -0,31 | 0,16 | -0,01 | -0,47 | -0,1185 | 0 | ab323f0e35 |
| [C1·3](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50694503740) | 35 | 34 | -5,58 | 1,24 | 2,02 | -4,80 | -0,1371 | 0 | 3e83af4c33 |
| [C2·0](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432) | 72 | 72 | 5,35 | 4,75 | 0,36 | 0,96 | 0,0133 | 1 | 7a2ae4260b |
| [C2·1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432) | 46 | 46 | 14,04 | 6,89 | 0,61 | 7,76 | 0,1686 | 0 | 23771a266e |
| [C2·2](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432) | 72 | 72 | 3,10 | 5,76 | 1,67 | -1,00 | -0,0139 | 0 | b23c80a2e7 |
| [C2·3](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50709525432) | 555 | 555 | -8,23 | 18,91 | 4,76 | -22,38 | -0,0403 | 9 | f17d8c4acd |
| [C3·17·0](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) | 72 | 72 | 5,35 | 4,75 | 0,36 | 0,96 | 0,0133 | 1 | 7a2ae4260b |
| [C3·17·1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) | 160 | 160 | -1,79 | 11,20 | 3,87 | -9,12 | -0,0570 | 0 | a643afb313 |
| [C3·17·2](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) | 142 | 142 | -5,41 | 6,10 | 0,11 | -11,41 | -0,0803 | 0 | b176f2bc79 |
| [C3·17·3](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50721079468) | 122 | 122 | -0,17 | 6,32 | 0,11 | -6,38 | -0,0523 | 0 | b26119b7ac |
| [C3·25·0](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) | 84 | 84 | -34,29 | 4,71 | 0,16 | -38,85 | -0,4625 | 1 | 6ac26a2007 |
| [C3·25·1](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) | 188 | 188 | -21,71 | 8,33 | 0,59 | -29,44 | -0,1566 | 0 | db9999b272 |
| [C3·25·2](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) | 186 | 186 | -17,50 | 7,66 | 0,10 | -25,07 | -0,1348 | 1 | 4015764fce |
| [C3·25·3](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/50725210267) | 154 | 154 | -7,38 | 7,40 | 0,10 | -14,68 | -0,0953 | 1 | 4a198a6af9 |

**Controlul repetărilor.** V9 și V10A coincid pe ambele amprente. B ctrl, B3 ctrl și C1·0 coincid între ele. C2·0 și C3·17·0 coincid la equity zilnică, dar au digest diferit pentru cycles.csv. În total sunt 25 de amprente de cicluri și 24 de amprente de equity zilnică. Aceleași 24 de grupuri se obțin după perechile săptămânale de NET și număr de cicluri. Amprentele provin din rapoartele privateLedgers, fără decriptarea registrelor. O traiectorie distinctă poate fi corelată cu celelalte.

**Cu toate controalele** sunt 60 combinații cu HARD21 din 1.316, dintre care 18 cu NET realizat pozitiv. **O singură dată pe amprentă zilnică** sunt 57 din 1.128, dintre care 17 pozitive. Numai 14 dintre cele 47 de săptămâni au măcar o variantă cu ambele rezultate. Cele patru traiectorii pozitive ating HARD21 în 0, 0, 1 și 0 săptămâni. V7 atinge 24/47, cu −69,73 EUR total. Nicio alegere retrospectivă nu este o politică executabilă.

## Anexa B · Responsabilități și probe

Descrierile scurte provin din registrul istoric. Trimiterile arată unde se află verificarea actuală sau condiția de închidere. Nu se extinde automat o închidere locală asupra produsului complet.

| ID | Obiectiv de verificat | Fișe |
|---|---|---|
| CUST-01 | custodie durabilă și restaurare exactă a patrimoniului relevant | G04 G05 |
| MATH-01 | contabilitate completă pe toate căile și impact autentic | R01 R07 E04 |
| MATH-02 | conserva formulele și regresiile, extinderi numai dacă justificat | R02 R03 |
| MATH-03 | atribuire istorică și costuri de conversie | R05 E12 |
| FUND-01 | finanțare pe întreg ciclul, REDUCE, ceasuri, tarif istoric | R05 E12 |
| FUND-02 | termeni contractuali cauzali, admitere/fill/held/close | R02 R05 |
| RISK-01 | risc și rezervă, atribuire pierderi și DD global | R01 R04 R06 |
| EQ-01 | mark lichidabil, FX, funding, peak, DD continuu | R06 E11 E12 |
| LEARN-01 | învățare economică end-to-end autentică | E01 E03 |
| LEARN-02 | transfer decizie/fill, volum, contribuție marginală | E03 E07 |
| LEARN-03 | etichete MANAGEMENT corecte și mature | E04 E06 |
| ID-01 | identități fizice, fără multiplicarea suportului | E01 E03 E04 |
| PRED-01 | avantaj informațional autentic față de comparatori | E01 E05 |
| PRED-02 | suport, componente și distribuții predictive | E02 E03 |
| PRED-03 | relații intermarket cu valoare economică | E09 E10 |
| PARAM-01 | parametri cauzali, suport și generalizare | E03 E11 |
| ECON-01 | BRUT/NET robust cu costuri și protecții | E08 E11 |
| ECON-02 | oportunități omise, selecție și captare | E01 E09 |
| ECON-03 | HOLD/REDUCE/CLOSE, SL/TP/durată adaptivă | E02 E06 |
| ECON-04 | capital comun, volum, complementaritate și alocare | R03 E09 |
| OPT-01 | optimizare nativă, validare anuală și generalizare | E11 E13 |
| AUTO-01 | stateless, OAuth securizat, paritate | R06 E13 |
| CLI-01 | worker oficial, OnStart, backtest, Grid/Genetic/GetFitness | E13 |
| ESTATE-01 | reuniune fizică, acoperire, utilizare completă | E10 E12 |
| CI-01 | eficiență măsurată, eliminare redundanțe fără reducere protecții | G01 G02 G05 R08 |
| PRODUCT-01 | un cBot/.algo, evaluare anuală integrată, paritate și audit | E11 E13 |
| XIX-A | Viabilitate și productivitate NET per poziție, capital, risc și timp | E08 R03 E04 |

**Obligații transversale.** Inițiativă și verificare a ipotezelor contrare, gestionarea tuturor problemelor deschise, conservarea datelor, contribuție marginală a informației, fără abandon prin schimbarea arhitecturii. LONG/SHORT/WAIT și HOLD/REDUCE/CLOSE trebuie legate de aceeași autoritate economică.
