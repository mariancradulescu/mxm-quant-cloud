# research/prereg — preînregistrări R0, R0-v2 și R1 (TRUTH MODE)

Acest README acoperă doar fișierele R0/R0-v2/R1. Preînregistrările Val 1 (\`quant-val1-*\`, \`val1_ab_prereg_manifest.json\`) au venit din #1299; fișierele sunt disjuncte.

## Fișiere

| Fișier | Rol | sha256 | Timestamp original (mtime, EET) |
|---|---|---|---|
| \`research/prereg/quant-r0-feasibility-prereg.md\` | R0 v1 — preînregistrare fezabilitate | \`d73f976fb7f69f956c8ebbc5edf5cd2c813f6874372bec9ec4cd0686b9bcd3a2\` | 2026-12-31 15:09:11 EET |
| \`research/prereg/quant-r0-feasibility-prereg-amendment-A1.md\` | R0 v1 — amendament A1 | \`3bd4aba1c6d914b5d4b6bb3403e4a9fdfc5155a070763cfac1771612a757e165\` | 2026-12-31 15:11:31 EET |
| \`research/prereg/quant-r0-feasibility-prereg-amendment-A2.md\` | R0 v1 — amendament A2 (scris după o primă trecere de calcul, declarat în fișier) | \`cc4e2fbb971930c07f308853867a062d3f35fb2d36859548a299d7bb9dfc4feb\` | 2026-12-31 15:20:17 EET |
| \`research/prereg/quant-r0v2-prereg.md\` | R0-v2 — preînregistrare | \`5dfe081d1b0b92a282d0c0d5c79566b13fa63687140d66ae8072484959b4cd58\` | 2026-12-31 15:31:43 EET |
| \`research/prereg/quant-r0v2-prereg-amendment-A1.md\` | R0-v2 — amendament A1 | \`673099fc214384ac846c80d649d8031e62a096f3d634a7893b797f2ecb6d9063\` | 2026-12-31 15:52:27 EET |
| \`research/prereg/quant-r0v2-prereg-amendment-A2.md\` | R0-v2 — amendament A2 | \`ca55d09e9cdb0f9cebaf53cf7a94f6a8c97cd8898e6b1c0a70ad93781aae1744\` | 2026-12-31 16:28:12 EET |
| \`research/prereg/quant-r1-signal-discovery-prereg.md\` | R1 — preînregistrare de bază, descoperire de semnal (calea verificată de jobul de custodie R1) | \`698d099ceffc68596e902fb8786c9f79ca16ebf91f6d28abb30ab55e33221e2b\` | 2026-12-31 21:43:07 EET |
| \`research/prereg/r1_signal_discovery_config.json\` | R1 — configurație de bază, derivată 1:1 din preînregistrarea R1 (698d099c…), 54 de configurații, m = 54 | \`21a34f3fbeefa2e3bba51ea41bbf427da4b8531099278bb15af6a33c0cbde3a2\` | 2026-12-31 22:22:10 EET |
| \`research/prereg/quant-r1-signal-discovery-prereg.A1.md\` | R1 — amendament A1: mean-reversion H9 (F6), 9 configurații, m = 63, fereastră disjunctă, Kelly K4; înghețat 22:23 EET | \`f97e9f61bdabcc7060306f18a7ab610509e2f91343eb5f7f411af85dcc6529a4\` | 2026-12-31 22:23:18 EET |
| \`research/prereg/r1_signal_discovery_config.A1.json\` | R1 — delta de configurație A1 (H9, 9 configurații, m = 63); referă config-ul de bază 21a34f3f… și prereg-ul de bază 698d099c… | \`9d0434dcdf07471e3b521db246d5abbd68cd9a6aa6fabfe077d8e4c8d85ae061\` | 2026-12-31 22:22:35 EET |
| \`research/prereg/quant-r1-signal-discovery-prereg.A2.md\` | R1 — amendament A2: extinderea spațiului de ipoteze H10–H16, 43 de configurații, m = 106; înghețat 23:08 EET | \`66d9fcc87e1b8a4aebc78674149b521a0ae7101d8ea6da6875517ac3496da055\` | 2026-12-31 23:08:14 EET |
| \`research/prereg/r1_signal_discovery_config.A2.json\` | R1 — delta de configurație A2 (H10–H16, 43 de configurații cu id-uri explicite, m = 106); referă config-ul de bază 21a34f3f…, prereg-ul de bază 698d099c… și A1 (config 9d0434dc…, doc f97e9f61…) | \`8b74ee13cac0a2919f68bd00738767cfb689ce5d709d52a19fdd1d43ae71f67d\` | 2026-12-31 23:07:05 EET |
| \`research/prereg/quant-r1-signal-discovery-prereg.A3.md\` | R1 — amendament A3: valuri formale, eliminarea H13.TOM.D1 și H13.DOW.FRI.D1, H14 contaminat; set final 104 id-uri; înghețat 23:10 EET | \`0f0c3496ac691b54203dd4236abf4647f76e4c268d4da0fefbc8f0b5799f0f1f\` | 2026-12-31 23:10:41 EET |
| \`research/prereg/r1_signal_discovery_config.A3.json\` | R1 — delta de configurație A3 (fără configurații noi; scoate 2 id-uri; val per id; m = 104); referă config-ul de bază 21a34f3f…, A1 (9d0434dc…) și A2 (8b74ee13…) | \`e3b026cc4e0ee643b792c7b892b2ace792ec73398e7cea8c342eb6853b820128\` | 2026-12-31 23:10:12 EET |
| \`research/prereg/r1_signal_discovery_config.SCHEMA.md\` | R1 — notă de schemă pentru job: mxm.r1.signal-discovery-config.v1, expandarea bază + A1 + A2 − A3 = 104 id-uri, valuri, regula BH final m = 104 (document derivat, nu preînregistrare) | \`2e88b5d9105ffa461cb3b996f807ecbdcfcd495b13ccd1bd99585aa7cb126352\` | 2026-12-31 23:52:58 EET |

Toate preînregistrările și configurațiile sunt copiate **byte-identic** de pe disc; sha256 verificat înainte și după copiere. Manifest: \`research/prereg/r0_r1_prereg_manifest.json\` (15 intrări, inclusiv SCHEMA.md).

## TRUTH MODE

commit date is later than creation; proof of anteriority is the sha256 reported to MXM DIRECTOR at creation time (agent messages), not the git date.

Data commit-ului este ulterioară scrierii fiecărui document. Manifestul numește drept dovadă de anterioritate sha256 raportat către MXM DIRECTOR la momentul creării (în mesajele agentului), nu data git. Această dovadă **nu este verificabilă independent din repo** (audit intern \`64ff2062\`, M-1). **R0 și R0-v2 nu se prezintă drept preînregistrări confirmate independent.** Limitele majore sunt în corpul PR #1315.

## Lanțul R1 și BH final

| Etapă | Configurații | m |
|---|---|---|
| Bază R1 (H1–H8) | 54 | 54 |
| + A1 (H9, mean-reversion) | +9 | 63 |
| + A2 (H10–H16) | +43 | 106 |
| A3 (scoate H13.TOM.D1 și H13.DOW.FRI.D1; valuri) | −2 | **104** |

Setul final: **104 id-uri**, pe valuri W0 60, A2-1 16, A2-2 22, A2-3 6. Orice consumator TREBUIE să folosească BH cu m = 104, într-un singur pas final (SCHEMA.md §6). Expandarea și schema \`mxm.r1.signal-discovery-config.v1\` sunt descrise în \`r1_signal_discovery_config.SCHEMA.md\`.

## Configurația R1 de bază

\`r1_signal_discovery_config.json\` (schema \`mxm.r1.signal-discovery-config.v1\`) este configurația de bază generată din preînregistrarea R1 și comisă byte-identic. Referă preînregistrarea prin \`prereg.sha256 = 698d099c…\`. Configurațiile sunt descrise pe ipoteze (H1…H8), cu numărul \`n\` al fiecăreia; suma este \`n_configurations = 54\`, iar \`bh.m = 54\`. H8 are \`status = PENDING_BROKER_COLLECTION\` și \`p_if_missing = 1\`.

## Test

\`python -m unittest research.test_prereg_manifest -v\` (rulat în CI de \`verify.yml\`) verifică: sha-urile fixate în test pentru toate cele 15 fișiere din manifest, inclusiv cele 6 R0/R0-v2 și SCHEMA.md; sha-ul manifestului însuși; lista exactă de căi; metadatele \`originalTimestampEET\`; \`r1Chain.bhM\` (final 104, calculat din expandare); baza (54), A1 (9), A2 (43), A3 (scoateri, valuri) și setul final de exact 104 id-uri.
