# MXM DIRECTOR — raport de execuție, 4 decembrie 2026

Etapă încheiată în repository-ul existent. HEAD main verificat: `500cd3eb9f495e3d8e947c09ad9705158ddda558`.
PR #785, #787, #788, #789, #790 și #791 sunt MERGED. PR #784/#786 erau deja integrate.
Protecția main și verificarea obligatorie verify sunt active. Ultima revizie PR #789 a trecut toate verificările; arborele testat `467f9ba26dbd50e9c96b6eb20a8643c215613278` coincide exact cu arborele main integrat. Execuția PR a folosit merge-ref `5b8025f618f4a6b4cdcef71d5535e6d55c5ae3ee`, distinct de head-ul sursă `3112414b958622f24b32cb5d3edac4b0466f397f`.

## Rezultate monetare noi, strict condiționate

102 proiecții comparative native C#: 96 alternative fixe și șase alternative de alocare cauzală. Un portofoliu inițial de 300 EUR per alternativă/fereastră diagnostică; ferestrele nu sunt concatenate pentru a pretinde continuitate. Sursa AIP1 și cele 646 de observații originale nu au fost recalibrate. Controalele primei evaluări sunt reutilizate byte-exact în a doua.

Rezultate pe fereastra ulterioară deja expusă, costuri proxy ×2:

| Alternativă | BRUT EUR | Costuri EUR | NET EUR | Episoade proiectate |
|---|---:|---:|---:|---:|
| Asia–SUA FOLLOW | 37,478832794678 | 14,357036226720 | 23,121796567958 | 55 |
| Regional comun FOLLOW | 47,121764471492 | 63,352263091476 | -16,230498619984 | 109 |
| Alocare regională cauzală | 3,987205039308 | 25,095414221586 | -21,108209182278 | 59 |

Asia–SUA FOLLOW avea NET -13,717017368705 EUR în fereastra anterioară la ×2. Rezultatul ulterior pozitiv nu demonstrează robustețe între ferestre. Combinația regională fixă are NET ulterior +15,445632925754 / -0,392432847142 / -16,230498619984 EUR la ×1/×1,5/×2. Alocarea adaptivă are toate cele șase NET negative și nu demonstrează superioritate față de control; rezultatul negativ rămâne conservat.

Acestea sunt proiecții ale etichetelor de preț observate, cu minimul contractual capturat și termeni curenți de notional/marjă/cost proiectați retrospectiv explicit. Nu sunt fill-uri autentice, un backtest nativ CLI sau registru finanțat complet. Contabilizarea proiecției este declarată la 12 zecimale EUR. Rezerva de 5% bazată pe amplitudinea anterioară este o ipoteză de cercetare, nu o limită OWNER sau o garanție de stop. Orizontul de două ore al etichetei nu este o regulă operațională de time-exit. Floating equity, DD continuu și HARD21 al sistemului nu sunt certificate.

## Cele 12 direcții de raportare

| # | Direcție | Progres efectiv și limită |
|---:|---|---|
| 1 | BRUT și NET noi | Cele 102 proiecții și rezultatele pozitive/negative de mai sus sunt executate și păstrate. Zero rezultate autentice de execuție nouă la broker. |
| 2 | Portofoliu comun | Capital de 300 EUR per alternativă, volume minime originale, rezervări concurente de marjă/cost/amplitudine și respingeri explicite. Registrul economic complet, fill-ul real și floating rămân separate. |
| 3 | Surse predictive/adaptare | Trei relații regionale; o alocare fixată prospectiv pe 30 de zile/cinci zile mature, numai pe etichete de preț strict anterioare; rezultate negative conservate. Un estimator separat cu 97 de bare închise este reconstructibil fără modelul anterior, dar nu restaurează vechiul model monetar. |
| 4 | Optimizări executate | Comparațiile C# sunt executate. Zero optimizări CLI Grid/Genetic noi și zero Monte Carlo complet al politicii. Nu sunt confundate cu fitness, resampling săptămânal sau calificare. |
| 5 | CLI | Validator V4 pentru numerice/discrete, metadate, configurații efective, treceri multiple, acoperire Grid, inclusiv treceri zero-trades, și bytes de rapoarte cu hash. Limitele/precizia numerică nativă sunt verificate. Schema brută Spotware/.optres și izolarea efectivă a procesului cBot față de credențiale rămân necertificate. Executorul AUTHENTICATE_ONLY v7 este nemodificat; autentificarea reală nu este repetată. |
| 6 | .NET 10+ | SDK 10.0.404 și cTrader.Automate 1.0.21 produc .algo pe net10, inclusiv profilul nou. Net6 funcțional este păstrat. CT0004 net8 din run47339786059 rămâne probă negativă limitată acelei configurații. Documentația Microsoft indică .NET11 stabil; compatibilitatea Spotware/Cloud pentru acesta nu este demonstrată. |
| 7 | LocalStorage/checkpoint | Profilul explicit MxmOperationalRecovery=true exclude structural partialele vechi și adaptoarele de cercetare; un singur Robot, zero parametri de restaurare. Fișierul vechi EurResearch și patrimoniul checkpoint sunt păstrate pentru cercetare. Migrarea întregului motor economic în profilul operațional nu este finalizată. |
| 8 | Reconstrucție oficială | Adaptor nativ pentru Account, Positions, PendingOrders, History, HistoricalOrders, Transactions și graful Deals prin Closing/ClosedBy; două citiri plus RefreshData, identități, volume, protecții și reconciliere. OnStart/Timer/Exception și evenimente native reiau achiziția. MarketData/LoadMoreHistoryAsync reconstruiesc contextul; cererile fără callback sunt reîncercate controlat. |
| 9 | Teste de recuperare | Achiziție prin interfață, duplicate/contradicții, indisponibilitate și reluare, identități monetare prezente, model de preț reconstructibil și identități legitime de creare ordin, inclusiv fill parțial/complet și absență înainte de confirmare. Sursa testelor este sintetică. Absența unui efect nu permite repetarea ordinului. Zero diferență pe faptele curente sintetice nu demonstrează paritatea monetară a întregii politici după restart. |
| 10 | Equity autentic | Zero valori equity autentice noi recuperate în această etapă. Cele 24 originale recuperate anterior nu au fost recolectate. Populațiile noi restante nu sunt declarate rezolvate; inventarul sau soldul nu sunt substituite equity. |
| 11 | Compatibilitate Cloud | API-urile folosite sunt documentate pentru Cloud și adaptorul compilează. Accesul efectiv în Cloud, întinderea reală a istoriei, vârful istoric de equity, intențiile interne pierdute și recuperarea integrală a politicii rămân nedemonstrate. Zero activări Cloud. |
| 12 | Eficiență și execuții | Proiecții fixe: 2,32 s, RSS 70.080 KiB; alocare: 0,48 s, RSS 64.216 KiB; ultima probă sintetică de achiziție: 2,07 s, RSS 52.684 KiB. Măsurători GitHub ale acestor workload-uri, nu consumul finalului cBot. La verificarea finală, toate cele patru execuții main 47349193168, 47349192519, 47349192642 și 47349192502 sunt SUCCESS. Nu există execuții active pentru acest HEAD la citirea finală. Nu este pretinsă activitate ChatGPT după încheierea sesiunii. |

## Dovezi pentru AUDITOR

- [Evaluare monetară fixă](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47344879933), artefact 15846417978, ZIP SHA-256 `276152063b758da8c129b2dea525a00802909307dacd3f35039aa54cb69b31cc`.
- [Rezultate monetare fixe originale](https://github.com/mariancradulescu/mxm-quant-cloud/blob/evidence/regional-monetary-47344879933/evidence/regional-monetary/monetary-result.json).
- [Alocare cauzală executată](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47345922583), artefact 15847836529, ZIP SHA-256 `ebe09169ab8e7a64f531270e69fef70d451827cdd0db3e3eb7dc6c5ea6b26308`.
- [Rezultatul alocării](https://github.com/mariancradulescu/mxm-quant-cloud/blob/evidence/causal-regional-allocation-47345922583/evidence/causal-regional-allocation/adaptive-monetary-result.json).
- [Ultima probă de achiziție și compilare](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47348524327), artefact 15848411650, ZIP SHA-256 `7cd49d50dcf116b2990476dbebbf66be87c90503fef4b07b8adef0f3503bb95c`.
- [Pachet și delimitarea compilată](https://github.com/mariancradulescu/mxm-quant-cloud/blob/evidence/native-acquisition-47348524327/evidence/native-acquisition/package-receipt.json). Fișierul tehnic necalificat .algo și metadatele sunt conservate în același commit de dovezi `3b3fb82d174051646aa60b5004ea7604c788a8e3`. .algo SHA-256: `4b1f76924310d21eb772a6626817891f44dc1d3a819cf8ca354b4c8810351b58`.
- [verify înaintea integrării](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47348524313): SUCCESS. Arborele main integrat coincide cu arborele testat.
- Sursa AIP1 SHA-256: `ed23b6d7ce289ce1eeede6626ef8d9bce09d2cfbdb59fd6fe4b4493a75a4bd3c`. Controalele păstrate SHA-256: `bb6e1ef5eaba1ad74bc5a40c71f926f304ed3697478c0624995f1b8394258f8c`.
- OWNER_SPEC blob `03fee95eb7cf43ebd8232c27c54773b586ea9041`; mandat net10 `1f7672cb57709707159c7b810e9fbfe719c4a8cc`; mandat autonomie `ba90d14229e924c683bcd9cb1aedbdb4f84f389b`; EurResearch conservat `455ea09e79c9da954957e678c54387ac061c1d13`.
- Ref-ul certificat `security/cli-authenticate-only-v7` a fost reconfirmat la `6cf2b26992ffbea512a3120ae4cff3f89a194a99`.

Surse oficiale verificate: [Spotware Docker releases](https://github.com/spotware/ctrader-console-docker/releases), [Cloud requirements](https://help.ctrader.com/ctrader-algo/documentation/cbots/cloud-requirements/), [Algo API](https://help.ctrader.com/ctrader-algo/references/), [RefreshData](https://help.ctrader.com/ctrader-algo/references/General/Algo/RefreshData/), [Bars](https://help.ctrader.com/ctrader-algo/references/MarketData/Bars/Bars/), [Deal](https://help.ctrader.com/ctrader-algo/references/Trading/Deals/Deal/), [Microsoft framework support](https://learn.microsoft.com/en-us/dotnet/core/releases-and-support), [Microsoft numeric types](https://learn.microsoft.com/en-us/dotnet/csharp/language-reference/builtin-types/floating-point-numeric-types).

Toate execuțiile și calculele economice au rulat în GitHub; fără checkout sau dezvoltare computațională locală ChatGPT și fără calculatorul OWNER. Zero ordine LIVE/DEMO, activări Cloud, promovări, contacte externe sau sarcini ChatGPT programate. Secretele și protecțiile nu au fost modificate. Capitalul comun de 300 EUR, Held+Pending, revalidarea la fill, DD global strict sub 30% inclusiv floating/costuri, HARD21 fără forțare și minimum 12 luni autentice independente rămân obligatorii. Obiectivul economic și calificarea integrală sunt neîndeplinite. Acest raport nu autorizează instalarea sau pornirea pachetului tehnic.
