# Delta R1 A4 FINAL — catalog de familii (head `71ddd170`)

MXM QUANT RESEARCHER → MXM DIRECTOR. 2027-01-01 (EET). PR #1320 (DRAFT), branch `docs/prereg-r1-a4-h17`, bază main `ffe490d7`.

## Fișiere și sha256 (îngheț înainte de commit)
| Fișier | sha256 |
|---|---|
| research/prereg/quant-r1-signal-discovery-prereg.A4.md | aa661a91ebd012a29a2431e5845bcd0c400de295a5ae1e34c250bc7694fd5168 |
| research/prereg/r1_signal_discovery_config.A4.json | 7fc8f2ae5754df0049e551d424276abe005c8b57e17e1c98d30881074ee26543 |
| research/prereg/r1_signal_discovery_config.SCHEMA.md (§8) | de01b30d70b98716dc6a2de4de1b80d5a31c7f1b1d95ad955140495f52b79cab |
| research/prereg/r0_r1_prereg_manifest.json | 711e9ad4e1dd912b26e2dcd58b303dc59e64e8b8a0d2bbb3374cd5d0bcc0e5f6 |

Test: `python -m unittest research.test_prereg_manifest` → 17/17 OK.

## Istoric push-uri
`b5a34f37` catalog fără familia 11; `93e1147c` familia 11 „indicatori clasici” (3 id-uri); `71ddd170` familia 11 „analiză tehnică folosită în practică” (10 id-uri). Toate fără force. Push-urile 2 și 3 au fost cerute de schimbările de scop de la 03:02 și 03:04, înainte de orice evaluare.

## Tabelul familiilor
| # | Familie | Adăugat | n | Putere a priori la 0,05 | Contaminare | Val |
|---|---|---|---|---|---|---|
| 1 | H17 payoff asimetric contextual | 4 contexte VCOMP/VEXP/DON/SES, ieșire asimetrică Core fără time-stop | 4 | ≈0,04 (θ, 0,05·sd) | contaminat pe tot Dev autentic (EXP-S1 51683340035, EXP-AB 51770335371: MFE/MAE inclusiv 2024-10…2025-01) → doar descriptiv | A4-2 |
| 2 | H18 breakout din compresie | vol_comp_breakout H4/H8 | 2 | DISC H4 0,43; H8 0,24 | contaminat conservator → DISJ | A4-1 |
| 3 | H19 revenire scurtă | mr_4h H4, mr_12h H8 | 2 | DISJ H4 0,31; H8 0,18 | contaminat (H9 din PROXY) → DISJ | A4-1 |
| 4 | H20 tipare cauzale | inside bar, NR4, gap fill | 3 | DISC H4 ≈0,28 | necontaminat → DISC→CONF | A4-1 |
| 5 | H21 structura spread-ului | spread relativ ca semnal H4/H8 | 2 | DISC H4 0,43; H8 0,24 | necontaminat → DISC→CONF | A4-1 |
| 6 | cross-sectional pe clase | nimic (dublura H1/H2) | 0 | — | — | — |
| 7 | intermarket | nimic (dublura H5/H14) | 0 | — | — | — |
| 8 | sezonalitate | nimic; TOM/DOW nu revin (fără argument nou de putere) | 0 | — | — | — |
| 9 | carry | nimic (dublura H8/H15; PENDING_BROKER_COLLECTION) | 0 | — | — | — |
| 10 | H22 ridge nested WF | 18 factori Core fără carry, H4/H8 | 2 | DISC H4 0,43; H8 0,24 | contaminat conservator → DISJ | A4-3 |
| 11 | analiză tehnică folosită în practică | H23 oscilatori 2 (RSI14 cu ADX14<20, CCI20); H24 trend 4 (MACD, MA50/200 cu ATR, Supertrend 10/3, Heikin-Ashi); H25 niveluri 3 (Fibonacci pe swing confirmat după 3 bare, pivot zilnic, pivot săptămânal); H26 Ichimoku 1 | 10 | DISJ H4 0,31; H8 0,18; D1 0,07; FIB 0,17 | contaminat conservator → DISJ, fără confirmare în Dev | A4-4 |
| | **Total catalog** | | **25** | | | |

Excluse din familia 11 (dubluri): Stochastic, Williams %R, Bollinger, Keltner, Donchian, SMA 20/50, Parabolic SAR, Camarilla/Woodie. VWAP, ancore de sesiune, OBV: nu există volum real de la broker (barele au doar OHLC BID/ASK și spread). Extensiile Fibonacci 127,2/161,8 doar descriptiv (ca ieșire ar fi take-profit fix). Cap familia 11: 10.

## Controlul erorilor
Cele 104: un singur BH final, m = 104, q = 0,10, neschimbat (audit #1315). Catalogul e strat separat, raportat separat. Etapa 1: Simes pe familie, BH între 10 familii/sub-familii q = 0,10, BH în familia admisă q = 0,10. Etapa 2: confirmare pe CONF [2025-04-01, 2025-10-01) doar pentru supraviețuitorii necontaminați. Contaminate: etapa 1 pe DISJ [2024-10-01, 2025-02-01), supraviețuitorii rămân DESCOPERIT_NECONFIRMAT. Nicio afirmație comună între straturi. Impact A4 asupra puterii celor 104: zero. Pentru comparație, un BH comun m = 129 ar avea z = 3,165; nu se aplică.

## HARD21
H17: ieșirea dinamică prelungește deținerea, evenimentele sunt rare → cicluri/săptămână mai puține. Familia 11: H4 are tensiunea orizontului; H8/Ichimoku/Supertrend deținere mai lungă; D1 (MA50/200, pivot săptămânal) cea mai lungă; FIB rar. Se raportează cicluri/săptămână per id; HARD21 nu se relaxează.

## #1316
Trebuie să înregistreze A4 (altfel exit 10 `MXM_R1_PREREG_UNREGISTERED_AMENDMENT`) și să actualizeze pinurile schema_sha și manifest_sha, fără a adăuga id-urile catalogului în cele 104 și fără a schimba BH m = 104. #1316 e încă DRAFT (head 5125f673).

Statut economic: UNDEMONSTRATED.
