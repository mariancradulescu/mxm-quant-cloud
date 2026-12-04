# MXM DIRECTOR — raport de execuție, 4 decembrie 2026

Repository: mariancradulescu/mxm-quant-cloud. HEAD main: 6f754ac8baca17a7164e4f3ffb2ea7db896935cf.
PR #792–#798 integrate prin protecțiile existente. Verificarea obligatorie rămâne verify.
OWNER_SPEC: 03fee95eb7cf43ebd8232c27c54773b586ea9041, neschimbat.
AUTHENTICATE_ONLY v7: 6cf2b26992ffbea512a3120ae4cff3f89a194a99, neschimbat.
Fără ordine LIVE/DEMO, activări Cloud, promovări, autentificări repetate sau extinderea autorității contului.

1. Rezultate monetare noi și surse economice

Au fost executate 24 de evaluări active și șase controale cash: patru alternative,
fiecare pe UN registru de 300 EUR, pentru S0/S2 și întreruperi săptămânale de 0/15/180 minute.
Nu se adună capitalul sau profiturile alternativelor. Fereastra portofoliului este
26 octombrie–26 noiembrie 2026 UTC, deja expusă proiectului.

S2, rezultate ale închiderilor modelate reconciliate, EUR:

| Alternativă | BRUT continuu | Costuri continuu | NET continuu | NET întrerupere 15 min | NET întrerupere 180 min |
|---|---:|---:|---:|---:|---:|
| PAV1_RANGE | 57,8444 | 42,0973 | 15,7471 | 16,7765 | 11,4814 |
| PAV1_V33 | 46,4398 | 23,0179 | 23,4219 | 23,2279 | 18,3674 |
| PAV1_RANGE_V33 | 60,1324 | 42,8692 | 17,2631 | 18,2925 | 12,6654 |
| PAV1_RANGE_V33_PRIORITY | 60,9930 | 39,1142 | 21,8788 | 21,6848 | 16,9156 |

PAV1_V33, S0: BRUT 57,2621 / costuri 14,8447 / NET 42,4174 EUR continuu;
NET 41,7794 EUR la 15 minute și 35,0170 EUR la 180 minute.
În S2, 180 minute reduc NET-ul PAV1_V33 cu 5,0545 EUR; în S0 cu 7,4004 EUR.
Efectul celor 15 minute nu este uniform între alternative. Programul întreruperilor
a fost fixat înaintea rezultatelor și nu este recomandat drept politică de profit.

Cotațiile sunt autentice, dar fill-urile sunt modelate, iar termenii/costurile istorice
rămân scenarii retrospective. S0/S2 sunt scenariile existente ale motorului, nu o
declarație că fiecare categorie de cost S2 este pur și simplu dublată.
Costurile din tabel sunt BRUT minus NET reconciliat al închiderilor.
Nu am demonstrat o nouă sursă distinctă de avantaj recurent sau superioritatea combinației
cu trei familii. Cele 646 de observații regionale nu au fost recalibrate.

2. Portofoliul comun, management și risc

Toate cele 24 de alternative active au îndeplinit HARD21 pe săptămânile complete
înregistrate, fără forțare; condiția nu este impusă separat fiecărei familii.
În S2 rămâne o intenție pending modelată la capătul fiecărei alternative active,
iar 34–46 de observații equity sunt necunoscute. NET-ul TERMINAL este necunoscut.
În S0 există și o poziție rămasă deschisă. Valorile din tabel nu sunt randamente
terminale complete ale portofoliului și nu sunt profituri ale contului OWNER.

DD-ul raportat este eșantionat/condiționat; nu certifică întregul floating și nu este
o garanție a pragului global strict sub 30%. Registrele, revalidarea la fill, marja,
volumele contractuale, finanțarea și datele indisponibile păstrează regulile existente.
Activitatea HARD21 nu certifică pragul Cloud aplicabil contului Pepperstone.

3. Integrarea economică în profilul fără LocalStorage

Profilul MxmOperationalRecovery=true compilează acum GlobalUsings.cs,
MxmCloud.OperationalRecovery.cs și MxmCloud.OperationalEconomic.cs, plus Core.
Invocă generatorul existent al celor șapte familii și contabilitatea executabilă Core;
consideră cele 61 de simboluri din patrimoniul monetar, toate pozițiile/pending și simbolul
graficului. Contextul nativ folosește M1/M5/M15/M30/H1/H4/D1, cu bare închise.
Achiziția inițială este etapizată; expunerile nu sunt eliminate prin rotația cercetării.

O definiție nouă de statistici monetare reconstructibile folosește ordine, deal-uri
opening/closing și decontări native. Reconciliază volumele și BRUT + comisioane + swap = NET.
Atribuie numai episoade închise, legate și identificate neambiguu prin identificatori
legitimi MXM. Reface totaluri și medii pe unitate; informația lipsă rămâne necunoscută.
Nu inventează R inițial, decizii pierdute sau rezultate ale oportunităților neexecutate.

Acesta rămâne un profil observation-only de integrare progresivă. Motorul adaptiv complet,
valoarea monetară așteptată rămasă și vechea stare predictivă nu sunt declarate migrate.
Estimatorul anterior și mecanismele de cercetare/checkpoint rămân conservate în patrimoniu.
Nu există un nou registru fictiv de 300 EUR substituit contului broker după restart.

4. Protecții native implementate și testate

Adaptorul citește SL, TP absolut/relativ cu reduceri parțiale și nivel final, trailing,
StopLossBreakEven, expirare, tipul ordinului, intervalul stop-limit și metodele de declanșare.
Core separă plan calculat, cerere, acceptare și recitire nativă confirmată.
IsSuccessful/acceptarea nu validează întregul plan. Sunt testate 14 cazuri principale
plus cazuri pentru expirare, stop-limit, relativ vs absolut, volum rămas și întreruperi.
Respingerea, răspunsul absent și confirmarea incompletă nu acordă drept de repetare.

Nu s-au transmis/modificat protecții la broker. Noile evaluări monetare folosesc modelul
existent de native Trade stop; nu declară execuție avansată TP/trailing/break-even.
Nicio protecție nu este prezentată ca garanție a prețului sau a DD-ului global.

5. Pending și fill în absența motorului

Compatibilitatea este explicită: un pending nativ poate fi executat fără motor,
iar Filled nu este un veto adaptiv anterior execuției. Nu există o interdicție generală
a categoriilor native, dar nici autorizare de transmitere în acest pachet.
Inventarul observă Held + Pending și marja estimată comună, fără credit fictiv
de diversificare și fără a echivala estimarea cu marja viitoare simultană.

În experiment, stopurile native deja modelate și finanțarea continuă în întrerupere;
intențiile interne netransmise, revalidarea, noile cereri de închidere/guard și managementul
adaptiv nu pot executa atunci. La revenire se aplică regulile existente.
Nu există închidere universală la oprire, dependență de OnStop sau repornire externă.

6. Reconstrucție și efect monetar

Testul de componentă reface contexte pe 61 de piețe / 427 de ferestre, în 20 de obiecte
noi și ordine diferită a sursei, plus statistici monetare pe execuții SINTETICE.
Preia faptele prin interfața de achiziție; codul API nativ compilează, dar accesul
efectiv Cloud nu a fost executat. Registrul nativ curent, istoricul complet și vârful
equity sunt întrebări distincte. Vârful și informația pierdută nu sunt resetate/inventate.

Studiul monetar al întreruperilor REȚINE memoria procesului. El izolează costul absenței
și nu dovedește recuperarea întregii inteligențe după pierderea RAM. Cercetarea cu
checkpointuri rămâne separată de cBot-ul operațional. Produsul complet nu este calificat.

7. Capabilități oficiale, .NET și artifact operațional

SDK selectat: 10.0.404; target: net10.0; runtime aplicație măsurat: .NET10.0.15.
global.json temporar pe runner are rollForward=disable și allowPrerelease=false;
nu schimbă selecția SDK a CI-ului legacy. SDK11 instalat pe runner nu este confundat cu net11.
Net6 rămâne funcțional. CT0004 net8/cTrader.Automate1.0.21 este conservat, fără repetare.

Artifactul tehnic observation-only: 1.429.528 bytes, un Robot, zero parametri de restaurare.
SHA256: 7dbfd6898e593055655564aa6d3c8db9796d289370720c04281c083c4c693d9c.
Source test merge: 6c21302c2568b99471ab8d08693145ddd984c81e.
Tree testat = tree integrat economic: da96af6fa9c8907d07230e8469e59c91245b1167.
Evidence commit: 4e2a7681ad2c388d5a1a5f785f0a864cfc629e51.
Fișierul este TECHNICAL_RECOVERY_COMPONENT_UNQUALIFIED.algo, nu produs de instalat.

Clasificarea A/B/C este păstrată în docs/NATIVE_CAPABILITY_APPLICABILITY_20261204.md.
Documentarea API, compilarea, generarea algo, citirea CLI și runtime-ul Cloud rămân distincte.
Nu am modificat mecanismele Spotware și nu declar compatibilitate generală net11 sau Cloud.

8. CLI și optimizare efectivă

Run 47364867017 execută metadata oficial pe un cBot inert separat de cercetare, net10,
fără rețea și fără credențiale. Tipuri native observate: Integer, Double, Boolean,
Enum, String, TimeFrame. Image exact:
ghcr.io/spotware/ctrader-console@sha256:285484fad431e0ffa4ca96662e82ea66cead93c97cf0e3c46006e80cab4734ba.

Adaptorul tratează Integer/Int32, Step prezent în SDK și absent în CLI, enum-urile native
și perechea observată m5 / {Type:0,Size:5}. Șase teste pe metadate native și opt teste
ale cererilor optimize sunt reușite. Configurația generată are 18 combinații PLANIFICATE;
treceri native Grid/Genetic, backtesting cBot, GetFitness și Monte Carlo executate acum: ZERO.
Nu este inventată schema raw optres/cbotset sau izolarea unui worker cBot real.

Local-user optimize are condiții documentate diferite de ruta Docker5.10.1 metadata;
prerechizita net8 a acelei ediții nu invalidează produsul net10 și nu a generat o recompilare
net8 redundantă. AUTHENTICATE_ONLY v7 și secretele nu au fost atinse.
Izolarea verificabilă a procesului algoritmic oficial și auditul independent al configurației
rămân precondiții înainte de folosirea cBot-ului cu credențiale reale.

9. Equity și patrimoniu

Valori equity originale noi recuperate: ZERO. Cele 24 de valori originale recuperate
anterior nu au fost recolectate. Am materializat sursa autentică existentă cu 61 de piețe,
66 de fluxuri și registrul deja verificat; acest lucru nu este raportat ca recuperare equity.
Source SHA256: 8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4.
Protocol noilor evaluări: 1be58e172aef99a08f9848adfaf64c04efdf6bae36ab66af12fc7afffccb9b24.
Cereri noi broker pentru aceste evaluări: ZERO. Datele necunoscute rămân explicit necunoscute.

Șase arhive originale ale evaluărilor sunt verificate prin SHA256 la readback;
registrele de cercetare sunt conservate criptat în șase ramuri evidence și în artifacts.
Nu devin dependențe operaționale. PR-urile istorice #423/#425/#440/#493 rămân separate
de integrările acestui pachet; nu sunt declarate validate sau integrate.

10. Eficiență, CI și execuții

O singură compilare Replay net10 este reutilizată de cele șase joburi paralele.
Intrarea noului executabil de cercetare este separată de Program.cs legacy.
Indexarea deal/ordine/poziții evită scanări istorice imbricate; în cBot există cache
RAM numai al aceleiași instanțe, cu citire inițială, invalidare și reîmprospătare.
HistoricalSnapshotAt expune vârsta istoricului; egalitatea cache-ului nu certifică prefix complet.

Măsurători GitHub:
- Componentă Core, 20 reconstruiri pe 61 piețe: 139,664 ms în bucla măsurată;
  proces complet 0,39 s, RSS maxim 81.272 KiB.
- Cercetare S0 continuu: 1m34,31s; RSS 4.971.636 KiB.
- Cercetare S2 continuu: 1m30,69s; RSS 4.259.772 KiB.
- Cercetare S2 / 180 minute: 2m04,68s; RSS 4.217.384 KiB.
Timpul cercetării include evaluare, serializare și conservarea criptată; nu achiziția
arhivelor. Nicio măsurătoare nu este consumul real al unui cBot Cloud pe întregul univers.

PR #792: 10/10 workflow-uri reușite. PR #794: 42/42, după remedierea fixturei și a
identității assembly-ului separat. Compilarea istorică de streaming folosește explicit
revizia IO înghețată 500cd3e, fără a importa modificări economice noi în motorul vechi.
Eroarea contextului de restaurare a fost corectată folosind sursa deja înregistrată;
protecția environment-ului a fost respectată, nu ocolită.
Noul check metadata are nume distinct de verify, pentru a evita coliziunea cu gate-ul main.

Run economic: 47361318773, toate cele șase evaluări și conservările reușite.
Run readback: 47362307473, reușit; evidence commit d1db147ad476c92aad166b3d1373eeabbb7a72ad.
Nu au fost anulate execuții valide, schimbate bugete sau folosite resurse OWNER/checkout local.
Starea finală a verificărilor și a execuțiilor active: verify main SUCCESS, run 47367964573; 0 execuții în curs și 0 în așteptare la reconfirmare..

Verificare nativă de tipuri CLI: run 47364867017 SUCCESS. Adaptorul bazat pe metadate
autentice: PR #797, 14 teste reușite; cele 18 combinații rămân planificate, nu executate.
Check-ul final metadata este distinct de verify prin PR #798.

Dovezi:
- https://github.com/mariancradulescu/mxm-quant-cloud/tree/evidence/common-interruption-readback-47362307473/evidence/common-interruption-readback
- https://github.com/mariancradulescu/mxm-quant-cloud/tree/evidence/native-acquisition-47360254084/evidence/native-acquisition
- https://github.com/mariancradulescu/mxm-quant-cloud/tree/evidence/native-typed-metadata-47364867017/evidence/native-typed-metadata
- https://help.ctrader.com/ctrader-algo/references/
- https://help.ctrader.com/ctrader-cli/optimisation/
- https://learn.microsoft.com/en-us/dotnet/core/tools/global-json
- https://docs.github.com/en/actions/how-tos/write-workflows/choose-what-workflows-do/use-variables

Calificarea finală, cele 12 luni independente, paritatea monetară după pierderea integrală
a stării, vârful equity, managementul predictiv complet și runtime-ul Cloud rămân nedemonstrate.
Nicio concluzie de componentă nu este transformată în promovare a produsului.
