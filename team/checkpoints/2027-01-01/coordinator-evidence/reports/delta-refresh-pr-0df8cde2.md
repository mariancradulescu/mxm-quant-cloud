# Delta report — PR refresh primary_readonly (cod @ 0df8cde2)

Data: 2027-01-01 (Europe/Bucharest). Branch: feat/ctrader-primary-token-refresh. Bază: origin/main 7974dbd0b8cb3378ec9871cda999c16576ed17a6. Commit cod: 0df8cde2c74bd334216e61bf4f1ce2c3e4d85cba.
Decizie: DIRECTOR ask-skvi6q (varianta (a), cu (b) ca fallback până la 2027-01-05).
Mod: DOAR COD. Zero dispatch, zero scrieri de secrete, zero apeluri cTrader reale, nicio valoare de token citită/afișată. OWNER_SUSPEND.lock absent la fiecare push.

Etichete: VERIFICAT = rulat local / observat; NEDEMONSTRAT = cere dispatch real (nepermis aici).

## 1. Fișiere
| Fișier | Schimbare |
|---|---|
| research/owner_primary_token_refresh.py | NOU — orchestrare pe etape (preflight, intent, claim, refresh, readback, readonly, receipt) |
| .github/workflows/owner-primary-token-refresh.yml | NOU — workflow_dispatch only |
| research/test_owner_primary_token_refresh.py | NOU — 34 teste E2E sintetice + contract static |
| .github/workflows/verify.yml | +1 pas (suita nouă + pair_transaction, spotware_refresh, claim_protection) |
| research/common-source-assurance-v1.json | +1 intrare în ContractChecks.github_read_transport (cerută de descoperirea statică a testelor, altfel COMMON_SOURCE_UNREGISTERED_STATIC_TEST) |

Neatinse: docs/OWNER_SPEC.md, checkpoint-*, external-audit/, /workspace/mxm-audit-reports/, modulele existente (reutilizate ca import, fără modificare), orice referință la lane-ul manual (numele secretului lui nu apare nici în workflow, nici în modul).

## 2. Reutilizare (fără reimplementare)
- openapi_pair_transaction: Pair, stage_intent (IN_FLIGHT înainte de orice acțiune la provider), readback_ready.
- openapi_spotware_refresh.execute_official_staged: singurul POST oficial /apps/token, fără retry; scrierea perechii prin execute_staged (max 3 scrieri same-value, niciodată alt POST).
- owner_openapi_operational_custody: claim_once/read_claim (tag create-only mxm-oauth-source-generation-*, ruleset 29076890 verificat), commitment HMAC între joburi, verify_proof_file/recover_proof (receipt 48085543135, artifact 16180050648, valabil până la 2027-03-08 16:47 EET).
- owner_openapi_pair_preflight.installation_token: token App cu scope exact environments:write + metadata:read, instalare exclusivă, revocat după folosire.
- owner_readonly_auth.authenticate + guard.require_read_only_request.
Nou doar: SecretWriter (același mecanism ca PairStore: gh secret set prin stdin), dar cu allowlist strict {R3_CTRADER_ACCESS_TOKEN, R3_CTRADER_REFRESH_TOKEN, R3_CTRADER_OAUTH_PAIR_V1}; ReadOnlyTransport (3 mesaje exacte + SCOPE_VIEW); coduri publice închise; receipt.

## 3. Design workflow
- Trigger: workflow_dispatch {} exclusiv (fără schedule/push/PR). permissions: {} global; contents: write DOAR în jobul claim (fără environment, fără secrete).
- concurrency: mxm-existing-oauth-read-only, cancel-in-progress false — același grup cu mxm-broker-readonly-collection și mxm-wave2-readonly-data-collection (toți consumatorii tokenului cTrader) → serializat.
- Gate în fiecare job (YAML) + context() în fiecare etapă (Python): ref main, event workflow_dispatch, GITHUB_WORKFLOW_REF exact, actor mariancradulescu + actor_id 322088485, triggering_actor, run_attempt == 1; plus refuz dacă în env apare orice secret R3_*MANUAL*.
- Lanț: preflight → intent → claim → refresh → verify(readback, readonly) → receipt(always). Fiecare job pornește doar pe codul de succes al precedentului.
- Generația sursă: derivată din metadata updated_at a R3_CTRADER_REFRESH_TOKEN (nu din valoare): primary-src-20261107T124546Z pentru secretul actual; re-derivată independent în jobul intent. Claim-ul pe această generație face imposibil un al doilea refresh pe același refresh token, chiar și în alt run.
- Refresh: verifică commitment-ul intentului, starea IN_FLIGHT, generațiile, egalitatea refresh-token intent = secret, existența claim-ului; apoi EXACT un POST (wrapper care refuză a doua conexiune + verificare calls==1). Valorile noi: ::add-mask:: pentru access, refresh și perechea codificată înainte de prima scriere; scriere perechea READY în R3_CTRADER_OAUTH_PAIR_V1 (atomic, un singur secret), apoi R3_CTRADER_REFRESH_TOKEN, apoi R3_CTRADER_ACCESS_TOKEN. Valori doar prin stdin/env, niciodată argv sau log.
- Verify (job separat, injecție proaspătă): commitment "ready", readback_ready(generation primary-<run>), secrete primare identice cu perechea; apoi verificare read-only: ProtoOAApplicationAuthReq, ProtoOAGetAccountListByAccessTokenReq (SCOPE_VIEW obligatoriu înainte de pasul următor), ProtoOAAccountAuthReq pe contul original (commitment istoric). Orice alt mesaj → READONLY_MESSAGE_FORBIDDEN.
- Receipt: refresh-receipt.json (doar coduri închise, Run, Revision, flaguri), revision.txt, SHA256SUMS; artifact mxm-primary-refresh-receipt, 90 zile.

Coduri publice (set închis, 29): NOT_RUN, CONTEXT_REJECTED, FOREIGN_LANE_SECRET_INJECTED, UNEXPECTED_DETAILS_WITHHELD, PREFLIGHT_OK/SECRET_MISSING/PROOF_UNAVAILABLE/WRITER_UNAVAILABLE/TARGET_NOT_ALLOWLISTED/CLAIM_PROTECTION_FAILED/FAILED, PRIOR_ROTATION_UNRESOLVED_OWNER_ACTION_REQUIRED, PAIR_LEGACY_DIVERGENCE_OWNER_ACTION_REQUIRED, CLAIM_ALREADY_EXISTS_NO_REFRESH, INTENT_STAGED, INTENT_WRITE_FAILED_NO_REFRESH, CLAIM_CREATED, CLAIM_FAILED_NO_REFRESH, REFRESH_OK_WRITTEN, REFRESH_PRECONDITION_FAILED_NO_REFRESH, REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY, REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED, REFRESH_OK_PAIR_SAVED_LEGACY_WRITE_FAILED, READBACK_READY, READBACK_MISMATCH, READONLY_VERIFIED_SCOPE_VIEW, READONLY_SCOPE_NOT_VIEW, READONLY_MESSAGE_FORBIDDEN, READONLY_AUTH_FAILED.
Notă: adaptorul existent nu distinge respingerea de rezultat incert (ambele → SPOTWARE_REFRESH_OUTCOME_UNRESOLVED_NO_RETRY), deci codul public onest e REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY (echivalentul REFRESH_REJECTED cerut).

## 4. E2E sintetic — VERIFICAT local (python 3.13, 34/34 OK, ~2,7 s)
Aceeași cale de cod (run_stage pe fiecare etapă), cu: provider fals http.client-like (adaptorul real _refresh_http_once rulează integral), API GitHub fals (ruleset, refs, metadata secrete), SecretWriter REAL cu runner gh fals, transport cTrader fals. Harness-ul reproduce graful de joburi cu env + secrete re-injectate proaspăt per job.
Scenarii: success complet (ordine intent < claim < POST < mask < scriere nouă; scrieri exact [PAIR, PAIR, REFRESH, ACCESS]); respins HTTP 400 / errorCode 200 / timeout (1 POST, zero scrieri noi, pair rămâne IN_FLIGHT, verify NOT_RUN); eșec scriere pair după refresh (3 încercări same-value, REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED); eșec scriere legacy (pair READY păstrat); readback mismatch (secret alterat, commitment greșit, generație/stare greșită cu commitment valid); attempt 2, actor/actor_id/triggering actor greșit, ref non-main, event push, workflow ref străin, repo străin, run/sha invalide (în toate: 0 apeluri API/provider/scrieri) + gate în fiecare etapă; secret R3_*MANUAL* injectat; nume de secret în afara allowlist (put/metadata/write_secret, inclusiv writer permisiv); valoare niciodată în argv; claim existent / cursă între preflight și claim; refresh fără claim, cu commitment fals, cu generație falsă, cu refresh token divergent (0 POST); a doua conexiune refuzată; contorul calls==1; scope TRADE / lipsă (AccountAuth nu se trimite); mesaje de tranzacționare blocate (NewOrder, ClosePosition, SymbolsList, RefreshTokenReq); token respins la readonly; pair existent IN_FLIGHT / divergent; pair READY existent ca generație sursă la al doilea run; lipsă secrete / proof / writer / ruleset; eșec scriere intent (0 claim, 0 POST); receipt cu coduri închise; contract static workflow (trigger, concurrency, gate per job, contents:write doar în claim, secrete doar în env, lanț de coduri, zero referință la lane-ul manual).
Canary de scurgere (valori vechi, noi, client, cheie privată) în stdout, stderr, GITHUB_OUTPUT, receipt și argv, în afara liniilor ::add-mask:: = 0 în toate scenariile.
Regresie: research.test_owner_oauth_claim_protection, test_openapi_pair_transaction, test_openapi_spotware_refresh, test_owner_openapi_operational_custody: 28/28 OK. common_source_assurance: testul nou nu mai e neînregistrat; restul erorilor locale din acea suită (42) sunt teste native .NET fără binare construite local (nu am rulat build-uri .NET, conform regulii), neschimbate de acest PR.

## 5. Matrice mutanți — VERIFICAT local
Runner: /workspace/mxm-work/resume-2026-12-24/team/mc99_refresh_mutants.py (substituție unică exactă, rulare suită, restaurare; baseline și restaurare verzi).
- ÎNAINTE (teste v1, 30 teste): 51/55 KILLED; SURVIVED: G12 write_secret allowlist, G22 generație re-derivată în intent, G37 readback READY+generație, G42 secvența exactă readonly.
- G22 a expus un defect real: jobul intent accepta generația din output-ul preflight fără re-derivare. Corectat în cod (re-derivare din metadata în jobul intent).
- DUPĂ (34 teste): 55/55 KILLED (44 gărzi în modul G01–G44, 11 în workflow W01–W11).
Detaliu: G01 KILLED; G02 KILLED; G03 KILLED; G04 KILLED; G05 KILLED; G06 KILLED; G07 KILLED; G08 KILLED; G09 KILLED; G10 KILLED; G11 KILLED; G12 KILLED; G13 KILLED; G14 KILLED; G15 KILLED; G16 KILLED; G17 KILLED; G18 KILLED; G19 KILLED; G20 KILLED; G21 KILLED; G22 KILLED; G23 KILLED; G24 KILLED; G25 KILLED; G26 KILLED; G27 KILLED; G28 KILLED; G29 KILLED; G30 KILLED; G31 KILLED; G32 KILLED; G33 KILLED; G34 KILLED; G35 KILLED; G36 KILLED; G37 KILLED; G38 KILLED; G39 KILLED; G40 KILLED; G41 KILLED; G42 KILLED; G43 KILLED; G44 KILLED; W01 KILLED; W02 KILLED; W03 KILLED; W04 KILLED; W05 KILLED; W06 KILLED; W07 KILLED; W08 KILLED; W09 KILLED; W10 KILLED; W11 KILLED.

## 6. Plan de dispatch (unul singur, după D3c)
1. Doar după merge pe main (audit AUDITOR complet + merge DIRECTOR), după ce W0 și re-dispatch-ul D3c s-au terminat, fără nimic în rulare pe grupul mxm-existing-oauth-read-only.
2. Un singur gh workflow run owner-primary-token-refresh.yml --ref main ca mariancradulescu; dacă un control de siguranță cere approval card, se cere cardul, nu se ocolește.
3. Post-run: receipt Complete=true, toate codurile de succes, SHA256SUMS ok, zero valori; metadata updated_at pentru cele 3 secrete schimbată; tag-ul claim există.
4. Dacă refresh-ul e respins (REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY): STOP, raport imediat către DIRECTOR → fallback (b), OWNER furnizează token nou.

## 7. Riscuri deschise
- Refresh-ul ROTEȘTE ambele tokenuri; vechiul refresh token e invalidat. Dacă scrierea perechii eșuează după POST, perechea nouă e pierdută (REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED) → re-autorizare OWNER. Fereastră distribuită ireductibilă; atenuată prin preflight pe writer, 3 scrieri same-value, scriere atomică a perechii înaintea celor două secrete legacy.
- Valabilitatea refresh tokenului din 2026-11-07: NEDEMONSTRAT. O re-autorizare a cTID-ului (ex. la emiterea tokenului manual pe 2026-12-09) l-ar fi putut invalida.
- După un refresh respins, R3_CTRADER_OAUTH_PAIR_V1 rămâne IN_FLIGHT (conține perechea veche) și claim-ul blochează reîncercarea pe aceeași generație: intenționat; după ce OWNER furnizează un token nou (updated_at nou), un run ulterior ar cere rezolvarea slotului IN_FLIGHT (PRIOR_ROTATION_UNRESOLVED) — de decis atunci (ștergere slot de către OWNER sau PR de recovery).
- R3_CTRADER_OAUTH_PAIR_V1 va conține tokenurile în environment (secret protejat) — noul secret e necesar pentru intent/readback (design-ul existent).
- Refuzul de siguranță anterior (docs/OAUTH_CLAIM_PROTECTION_AND_CREDENTIALS_20261209.md:41) privea introducerea orchestrării reale de refresh; acest PR o introduce la decizia DIRECTOR, conservator, fără ocolire: dacă reapare la dispatch, se cere approval card.
- Grupul de concurență comun: un dispatch în așteptare poate înlocui altul în așteptare pe același grup (regula GitHub pentru pending); de aceea dispatch-ul se face doar când grupul e liber.
- Lane-ul manual: neatins; expiră estimat 2027-01-08 16:46 EET, fără refresh.

## 8. Ce NU am verificat
Rularea reală (provider, App writer, ruleset live, ProtoOA); CI pe GitHub la momentul scrierii (vezi PR); comportamentul runner-ului pentru ::add-mask:: (documentat oficial, nu testat live); build-uri .NET.
