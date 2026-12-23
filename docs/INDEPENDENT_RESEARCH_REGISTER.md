# MXM · Registrul independent de cercetare și verificare

**23 decembrie 2026 · Ediția 49 · Calificare economică UNDEMONSTRATED**

Ramură documentară `audit/independent-research`. Referință analizată [main 0e85f67](https://github.com/mariancradulescu/mxm-quant-cloud/tree/0e85f67dcac2513d96cd452a557066eab8f87c34). [Registrul istoric separat](https://github.com/mariancradulescu/mxm-quant-cloud/blob/64421d16f39ec78e3a6532be931debbf0c972212/AUDIT_REGISTER.md) rămâne nemodificat. [Specificație](https://github.com/mariancradulescu/mxm-quant-cloud/blob/0e85f67dcac2513d96cd452a557066eab8f87c34/docs/OWNER_SPEC.md). Acest document nu autorizează reluarea execuției, ordine, colectări sau activări. Conține numai o sinteză tehnică publicabilă.

Ultima analiză este E225–E227. Clarificarea mandatului OWNER din Ediția 36 prevalează asupra oricărei interpretări de audit periodic. Pentru reluarea autorizată de OWNER, începe cu E181, Fișa de reluare; aceasta indexează probele și ordinea propusă, fără a înlocui responsabilitățile permanente. Anexa istorică de la final completează sinteza edițiilor 1–5 cu fișele G01–G05, R01–R08, E01–E29, cele 28 de rapoarte agregate și matricea responsabilităților. Corecțiile ulterioare au prioritate. La fiecare etapă verificată se actualizează acest document cu dovezi, incertitudini și criterii de infirmare. Datele protejate rămân separate. Nu se acordă autoritate de execuție.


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
