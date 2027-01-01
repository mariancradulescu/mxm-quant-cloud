# MC-99 — Investigație read-only: mecanismul de refresh pentru tokenurile cTrader

Data: 2027-01-01, ~12:05 EET (Europe/Bucharest). Repo: mariancradulescu/mxm-quant-cloud, origin/main = 7974dbd0b8cb3378ec9871cda999c16576ed17a6.
OWNER_SUSPEND.lock: absent la început și la final.
Mod: strict READ-ONLY. Zero dispatch, zero scrieri de secrete/environment, zero apeluri cTrader (inclusiv refresh), zero valori de token citite sau afișate. Au fost citite doar numele secretelor și metadatele created_at/updated_at prin gh api. Rulările custody (W0, D3c) nu au fost atinse.

Etichete: VERIFICAT = observat direct (API, log, cod pe main). CERCETAT = dedus din documente/cod sau din documentația oficială. NEDEMONSTRAT = nu poate fi stabilit fără o acțiune care nu e permisă aici.

## 1. primary_readonly

### Secrete (environment mxm-r3-pepperstone-v1) — VERIFICAT
| Secret | created_at (UTC) | updated_at (UTC) | updated_at (EET) |
|---|---|---|---|
| R3_CTRADER_CLIENT_ID | 2026-11-02T11:34:04Z | 2026-11-07T12:42:23Z | 2026-11-07 14:42 |
| R3_CTRADER_CLIENT_SECRET | 2026-11-02T11:34:32Z | 2026-11-07T12:42:36Z | 2026-11-07 14:42 |
| R3_CTRADER_ACCESS_TOKEN | 2026-11-02T11:34:58Z | 2026-11-07T12:44:56Z | 2026-11-07 14:44 |
| R3_CTRADER_REFRESH_TOKEN | 2026-11-07T12:45:46Z | 2026-11-07T12:45:46Z | 2026-11-07 14:45 |
| R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN | 2026-12-09T04:46:25Z | 2026-12-09T04:46:25Z | 2026-12-09 06:46 |
| R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY | 2026-12-08T13:32:03Z | 2026-12-08T13:32:03Z | 2026-12-08 15:32 |
Variabilă environment: R3_GITHUB_OAUTH_WRITER_APP_ID (updated 2026-12-09T03:56:58Z).
Absente: R3_CTRADER_OAUTH_PAIR_V1 (perechea reală), orice canary. Secrete la nivel de repo: niciunul. Alte environment-uri: mxm-r3-ctrader-cli-v1 (CLI_ACCOUNT/CTID/PASSWORD, 2026-12-04), mxm-r3-custody-v1 (R3_CUSTODY_PRIVATE_KEY_PEM), mxm-ghcr-synthetic-bootstrap-v1 (gol).
Repo istoric greenfield (read-only), env mxm-r3-pepperstone-v1: ACCESS/REFRESH/CLIENT_ID/CLIENT_SECRET din 2026-10-20T10:16Z, deci o generație mai veche; nu ajută. Director: fără secrete/environment-uri listate.

### Există refresh token? Da — VERIFICAT
R3_CTRADER_REFRESH_TOKEN există și nu a mai fost modificat din 2026-11-07. Valabilitatea lui actuală: NEDEMONSTRAT (nu a fost testat niciodată; docs/OWNER_RECONFIGURED_OAUTH_AUTHENTIC_RESULT_20261107.json: refreshTokenValidityTested=false, refreshTokenConsumed=false).

### Există flux de refresh? Doar bibliotecă + repetiție sintetică, fără apelant de producție — VERIFICAT
- research/openapi_spotware_refresh.py: adaptor HTTP oficial POST https://openapi.ctrader.com/apps/token?grant_type=refresh_token..., o singură încercare, fără retry. Docstring: „No command line, workflow dispatch, environment credential reader or collector wiring here. Only synthetic tests may execute…”. „No production caller is registered by this module.” Folosit doar de research/test_openapi_spotware_refresh.py.
- research/openapi_pair_transaction.py: tranzacție fail-closed (intent IN_FLIGHT înainte de refresh, claim unic, scriere READY, readback). Fără CLI/wiring live.
- research/owner_openapi_operational_custody.py: repetiție operațională cu provider SINTETIC și secret canary R3_CTRADER_OAUTH_PAIR_TRANSACTION_CANARY; „Real activation is deliberately absent.” Include deja un writer de secrete de environment prin GitHub App (installation_token + gh secret set --env), limitat la numele canary/REAL.
- research/owner_openapi_pair_access.py: colectorul pair-only cere workflow-ul .github/workflows/owner-openapi-real-rotation.yml, care nu a existat niciodată în istoric (git log --all: 0 rezultate) și cere R3_CTRADER_OAUTH_PAIR_V1, absent.
- Workflow-uri actuale: niciunul nu face refresh. mxm-custody-ops-and-governance.yml mode oauth_pair_and_cli_preflight este „strictly read-only… zero refresh mutation”. verify.yml doar injectează R3_CTRADER_REFRESH_TOKEN pentru verificarea prezenței (research.oauth_secret_presence). Niciun workflow nu are schedule/cron.
- Workflow-urile istorice OAuth (owner-openapi-pair-transaction, -pair-preflight, -secure-pair-preflight, -pair-annual-collection, owner-oauth-claim-protection) au fost scoase pe 2026-12-17 (CI-01, #1239). Rulările lor: toate sintetice/preflight; de ex. pair-transaction 7 rulări, toate success, doar unittest.
- docs/OAUTH_CLAIM_PROTECTION_AND_CREDENTIALS_20261209.md:41: orchestrarea reală de refresh a fost anterior refuzată explicit de un control de siguranță („previous explicit OpenAI safety refusal concerned introduction of that real-refresh orchestration”); motivul granular nu a fost furnizat. Orice plan nou trebuie să țină cont de acest refuz.
- Tag-uri claim: doar sintetice (mxm-oauth-source-generation-synthetic-*). Nicio generație reală.

### A rulat vreodată un refresh real? Nu există nicio dovadă — CERCETAT
Toate înregistrările găsite spun refreshTokenConsumed=false / RefreshRequests=0 / „refresh real neconsumat” (registrul OWNER_PROBLEM_CLOSURE_REGISTER.md, rezultatele 2026-11-07, rehearsal 48120966672 „NO_REAL_REFRESH”). Nu pot exclude un refresh făcut în afara repo-ului.

### De ce eșuează primary — VERIFICAT pentru 53115682772
- 53115682772 (D3c, 2027-01-01 10:52 EET, main 3b7d374b): tokenLane=primary_readonly; log: APPLICATION_AUTH_VERIFIED, apoi ACCESS_TOKEN_REJECTED_TOKEN_INVALID_OR_EXPIRED (owner_readonly_auth.py:16-17, răspunsul la ProtoOAGetAccountListByAccessTokenReq nu e lista de conturi). Șirul MXM_READONLY_TOKEN_MISSING apare în log doar ca text al scriptului (ecou), nu ca eroare emisă: tokenul a fost injectat, dar respins.
- 50519161743 și 50645786836 (primary_readonly): APPLICATION_AUTH_VERIFIED, apoi eșec cu DETAIL_WITHHELD; auditul /workspace/mxm-audit-reports/audit-collector-forensics-6states-2026-12-20.md le atribuie aceluiași token primar expirat (CERCETAT).
- Concluzie: respingere reală a tokenului de acces de către broker după autentificarea aplicației, nu bug de cod. Compatibil cu expirarea: ACCESS_TOKEN actualizat 2026-11-07 12:44:56Z + 2.628.000 s = 2026-12-07 22:44:56Z (2026-12-08 00:44 EET), dacă tokenul a fost emis la momentul instalării. Data emiterii efective: NEDEMONSTRAT.

### Fapte oficiale cTrader — CERCETAT (documentație oficială)
- Access token: expiră după 2.628.000 s (~30 zile). Refresh token: „does not have an expiration period”. https://help.ctrader.com/open-api/account-authentication/
- Refresh: POST https://openapi.ctrader.com/apps/token?grant_type=refresh_token&refresh_token=...&client_id=...&client_secret=... (sau ProtoOARefreshTokenReq). Răspunsul conține accessToken ȘI refreshToken noi; „the old values of the same keys are automatically invalidated”. Deci refresh-ul ROTEȘTE refresh tokenul (single-use). Aceeași pagină.
- FAQ: „The refresh token is valid forever until you use it to refresh an access token or if you re-authorise your cTrader ID and trading accounts.” Refresh permis înainte sau după expirarea access tokenului. https://help.ctrader.com/open-api/faq/
- Autorizare: https://id.ctrader.com/my/settings/openapi/grantingaccess/?client_id={clientId}&redirect_uri={uri}&scope=accounts&product=web ; scope=accounts = view only. Codul de autorizare expiră în 1 minut și se schimbă prin GET apps/token?grant_type=authorization_code. Playground-ul e pentru dezvoltare/test, nu producție. Aceeași pagină de autentificare.
- Risc: o re-autorizare a cTID/conturilor poate invalida refresh tokenurile anterioare (FAQ). Efectul asupra access tokenului manual încă valabil: NEDEMONSTRAT.

## 2. Recuperabil autonom?
Nu printr-un flux EXISTENT — VERIFICAT: nu există workflow, comandă sau job care să execute refresh-ul real și să salveze perechea nouă. Există doar adaptorul, tranzacția și writer-ul App, probate sintetic.
Recuperare autonomă posibilă doar după un PR nou (vezi §4), și numai dacă R3_CTRADER_REFRESH_TOKEN din 2026-11-07 mai e valid (NEDEMONSTRAT). Dacă între timp OWNER a re-autorizat cTID-ul (de ex. la obținerea tokenului manual pe 2026-12-09), refresh tokenul primar poate fi deja invalid (CERCETAT, conform FAQ).
Observație: tokenul gh CLI de pe box are scope repo și poate citi cheia publică a secretelor de environment (exit 0). Asta sugerează că ar putea scrie secrete, dar nu am testat scrierea și nu e un flux aprobat. Nu trebuie folosit pentru refresh în afara unui workflow auditat.

Dacă refresh tokenul e invalid, OWNER trebuie să furnizeze:
- Secret: R3_CTRADER_ACCESS_TOKEN (environment mxm-r3-pepperstone-v1), cu un token nou SCOPE_VIEW (scope=accounts) pentru contul LIVE Pepperstone original. Recomandat: salvează și noul refresh token în R3_CTRADER_REFRESH_TOKEN, în privat, ca refresh-ul viitor să fie posibil. Opțional, pentru migrare: R3_CTRADER_OAUTH_PAIR_V1.
- Cum se obține: autorizare OAuth pe aplicația Open API originală cu scope=accounts, redirect înregistrat în aplicație; codul din redirect se schimbă imediat (<1 min) la apps/token. Alternativ, Playground-ul aplicației afișează access + refresh (documentat pentru test).
- Fezabilitate Android: paginile GitHub de environment secrets și pagina de autorizare cTrader (product=web, optimizată mobil) se pot folosi din browserul telefonului. Partea grea e schimbul codului în token în sub un minut, fără calculator; Playground-ul e mai simplu dacă afișează tokenurile direct. Nu am verificat practic fluxul pe Android (NEDEMONSTRAT). Valorile nu se trimit niciodată în chat.
- ATENȚIE: dacă re-autorizarea invalidează grantul manual, lane-ul manual_view_readonly poate fi afectat. De făcut doar când nu rulează nimic pe custody și după decizia DIRECTOR.

## 3. manual_view_readonly
- Secret: R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN, env mxm-r3-pepperstone-v1, created=updated 2026-12-09T04:46:25Z (06:46 EET) — VERIFICAT.
- Ultima autentificare reușită observată: 53024855816 (D0, manual_view_readonly, 2026-12-31 21:24 EET): APPLICATION_AUTH_VERIFIED, ACCESS_TOKEN_SCOPE_VIEW_OWNER_READ_ONLY, BOUND_LIVE_ACCOUNT_AUTH_VERIFIED. Eșecul acelei rulări nu e de autentificare — VERIFICAT. Și 52997211427 (2026-12-31 18:12 EET) a autentificat cu succes.
- Expirare estimată: 2026-12-09T04:46:25Z + 2.628.000 s = 2027-01-08T14:46:25Z = 2027-01-08 16:46 EET, dacă tokenul a fost emis la instalare. Dacă a fost emis mai devreme, expiră mai devreme. Nu există metadate de expirare în GitHub — CERCETAT; data exactă NEDEMONSTRAT.
- Refresh: nu există secret de refresh pentru lane-ul manual și niciun flux de refresh — VERIFICAT. Reînnoirea cere un token nou de la OWNER (sau un flux nou de refresh, dacă refresh-ul manual a fost păstrat privat de OWNER; docs/OWNER_MANUAL_VIEW_SOURCE_COLLECTION_20261209.md cere păstrarea lui în managerul privat al OWNER — dacă există: NEDEMONSTRAT).
- Director a decis ca D3c să ruleze pe manual_view_readonly; fereastra utilă estimată e până la ~2027-01-08.

## 4. Plan sigur recomandat
1. Nu atinge nimic până se termină W0 și re-dispatch-ul D3c pe manual. Niciun refresh, nicio re-autorizare între timp.
2. Pe termen scurt, primary nu e necesar: lane-ul manual funcționează (estimat până la ~2027-01-08 16:46 EET). Înainte de acea dată, planifică reînnoirea lane-ului manual (token nou de la OWNER) sau refresh-ul autonom.
3. Refresh autonom (necesită PR + audit AUDITOR + merge DIRECTOR): workflow nou, dispatch manual, fail-closed, serializat (concurrency group custody, attempt 1, actor OWNER), care:
   a. verifică preflight: writer App poate scrie secretele de environment; secretele necesare prezente (doar boolean);
   b. scrie intent IN_FLIGHT și claim unic (tag protejat mxm-oauth-source-generation-*) ÎNAINTE de refresh;
   c. face exact un POST refresh; fără retry la rezultat incert;
   d. salvează atomic perechea nouă (access+refresh) într-un singur secret de environment (R3_CTRADER_OAUTH_PAIR_V1) prin writer-ul App existent; opțional actualizează și R3_CTRADER_ACCESS_TOKEN/R3_CTRADER_REFRESH_TOKEN, ca lane-ul primary să meargă fără migrarea colectoarelor;
   e. readback într-un job separat (generație READY) și verificare read-only: ProtoOAApplicationAuthReq + ProtoOAGetAccountListByAccessTokenReq cu SCOPE_VIEW și contul original; fără ordine;
   f. nu tipărește valori; doar coduri de stare.
   Riscuri: refresh-ul invalidează vechiul refresh token; dacă scrierea eșuează după refresh, perechea nouă se pierde (fereastră distribuită ireductibilă) și e nevoie de OWNER. Refuzul de siguranță anterior privind orchestrarea reală de refresh trebuie clarificat/respectat înainte de implementare.
4. Dacă refresh tokenul primar e invalid, singura cale e re-autorizarea de către OWNER (§2), cu grijă la lane-ul manual.

## Ce NU am verificat
Valabilitatea refresh tokenului primar; data reală de emitere a tokenurilor; dacă tokenul manual are un refresh păstrat privat; comportamentul real al re-autorizării asupra grantului manual; fezabilitatea practică pe Android.
