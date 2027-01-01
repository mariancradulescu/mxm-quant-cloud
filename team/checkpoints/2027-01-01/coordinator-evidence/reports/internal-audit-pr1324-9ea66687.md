# Audit intern independent — PR #1324 (refresh token primary_readonly)

- **Auditor:** MXM AUDITOR INDEPENDENT (AUDITOR INTERN, read-only). Cerere: COORDINATOR ask-kfomyl, la decizia DIRECTOR ask-skvi6q.
- **PR:** https://github.com/mariancradulescu/mxm-quant-cloud/pull/1324 (draft, OPEN, mergeStateStatus CLEAN).
- **Head:** `9ea66687d6159f1a821c872511aee555b420224d`. Codul e în `0df8cde2c7`; ultimul commit adaugă doar `research/audit/delta-refresh-pr-0df8cde2.md`.
- **Base:** `7974dbd0b8cb3378ec9871cda999c16576ed17a6` = main curent (ahead_by 0, deci PR-ul nu e în urmă).
- **CI:** run 53125074594, pull_request, success.
- **Data:** 2027-01-01, ~13:05–13:25 EET.
- **REGULA #0:** `/workspace/mxm-work/OWNER_SUSPEND.lock` absent la 13:03 EET.
- **Clonă:** `/workspace/mxm-audit-pr1324-9ea66687`, shallow (`git init` + `fetch --depth=1 --no-tags`). BEFORE = CLONE = AFTER = `9ea66687`. Clona a fost ștearsă la final.

## 0. Verdict dublu (A4)

| Axă | Verdict |
|---|---|
| **DIFF-SAFE** | **DA.** Sunt 6 fișiere, +1170/−1. Nu e atins niciun modul existent. `verify.yml` primește +2 linii (un pas de test nou), iar `common-source-assurance-v1.json` +2/−1 (o intrare adăugată în listă). mxm-r3-custody-v1, regulile #1308, headSources și allowlist-ul m-3 (expq1) nu sunt atinse. |
| **SYSTEM-CORRECT** | **DA CU REZERVE.** Mecanica (gate-uri, ordinea intent → claim → un singur POST, mascarea, allowlist-ul, readback-ul, read-only-ul și receipt-ul închis) e corectă și confirmată local. Rămân 2 rezerve majore, **M-1** (gate-ul de actor nu distinge OWNER-ul uman de agenți) și **M-2** (proof-ul expiră pe 2027-03-08). Ambele blochează **dispatch-ul**, nu merge-ul. |

**Concluzie: APPROVE cu rezerve.** Merge-ul e permis. **Înainte de primul dispatch sunt necesare modificări cerute** (§4).

**Impact economic:** niciunul. Schimbarea e pură infrastructură de credențiale. LIVE, endpoint-ul Spotware real, writer-ul real, mascarea pe runner-ul real și validitatea oricărui token rămân **NEDEMONSTRATE**. CI SUCCESS nu este dovadă operațională.

## 1. Verificări efectuate și rezultate

### 1.1 Reproducere locală (sintetic, fără rețea: `unshare -rn`, fără secrete)
- Suita din `verify.yml` (`test_owner_primary_token_refresh` + `test_openapi_pair_transaction` + `test_openapi_spotware_refresh` + `test_owner_oauth_claim_protection`) dă **58/58 OK**, din care 34 de teste noi în `test_owner_primary_token_refresh` — **34/34 confirmat**. Canary-ul de leak e 0, fiind asertat în fiecare scenariu E2E.
- Runner-ul autorului `mc99_refresh_mutants.py` (sha256 `c5318ea5…a97c`), rulat pe clonă, dă **55/55 KILLED**. JSON-ul regenerat e **byte-identic** cu `mc99-mutants-after.json` (sha256 `12d40d8c…540e`). Clona a rămas curată după restaurare.
- Raportul autorului `team/delta-refresh-pr-0df8cde2.md` are sha256 `03613f56ea7f525d4cf0267e4e4422cf2af419dcfdd346976199432232cf832b` — **confirmat**. E byte-identic cu `research/audit/delta-refresh-pr-0df8cde2.md` din PR.

### 1.2 Mutanți proprii (18, în afara listei MC-99, cu substituție replace-all)
Script: `/workspace/mxm-audit-pr1324-evidence/auditor_mutants.py` (sha256 `4a7bc6c9…a3db`). Rezultat: `auditor-mutants.json` (sha256 `4b7229b6…d9c7`). **13 KILLED, 5 SURVIVED.**

| ID | Mutant | Rezultat |
|---|---|---|
| A01 | mask mutat DUPĂ prima scriere a perechii | KILLED |
| A02 | POST reîncercat o dată după respingere (buclă Python) | KILLED |
| A03 | job-ul refresh nu mai are `claim` în `needs` | **SURVIVED** |
| A04 | gate-ul `actor_id` eliminat din TOATE job-urile | KILLED |
| A05 | `repr(excepție)` brut trimis pe stderr în `run_stage` | **SURVIVED** |
| A06 | readback-ul rescrie perechea | KILLED |
| A07 | `cancel-in-progress: true` | KILLED |
| A08 | `set -x` + `echo $R3_CTRADER_REFRESH_TOKEN \| sha256sum` în pasul refresh | **SURVIVED** |
| A09 | actions/checkout pe tag `@v4` în loc de SHA | **SURVIVED** |
| A10 | `persist-credentials: true` | **SURVIVED** |
| A11 | job-ul receipt fără gate-uri (`always()` simplu) | KILLED |
| A12 | job-ul refresh primește `contents: write` | KILLED |
| A13 | `permissions: write-all` la nivel de workflow | KILLED |
| A14 | receipt-ul lasă să treacă coduri libere | KILLED |
| A15 | SCOPE acceptă și TRADE | KILLED |
| A16 | trigger `workflow_call` adăugat | KILLED |
| A17 | intent-ul folosește generația din preflight (variantă G22) | KILLED |
| A18 | secretele legacy scrise ÎNAINTEA perechii READY | KILLED |

Cei 5 supraviețuitori sunt **lacune de test, nu defecte prezente**. Codul de la head nu conține niciunul dintre tipare; grep pe workflow după `set -x|echo|printf|github.event.|inputs.|pull_request_target|continue-on-error|--retry` nu găsește nimic. Vezi m-2.

### 1.3 Martori adversariali (`auditor_witness.py`, sha256 `f7372e62…de8d6a`, SINTETIC)
- **W1:** `output("ready_commitment")` eșuează după POST și scrieri. Codul public devine `REFRESH_PRECONDITION_FAILED_NO_REFRESH`, iar receipt-ul are `ProviderRefreshAttempted=false`. În realitate provider_calls=1, secretele legacy sunt rotite, iar perechea e READY. → m-1.
- **W2:** o excepție non-PairFailure după POST (commitment-ul `ready`) dă `UNEXPECTED_DETAILS_WITHHELD` și `ProviderRefreshAttempted=false`, cu provider_calls=1. → m-1.

### 1.4 Verificări pe GitHub (numai GET)
- **Environment `mxm-r3-pepperstone-v1`:** singura regulă de protecție e `branch_policy` (custom, doar `main`). **Nu are required reviewers.** `can_admins_bypass=false`.
- **Ruleset 29076890 `mxm-oauth-source-generation-immutable`:** target tag, active, `refs/tags/mxm-oauth-source-generation-*`, reguli {deletion, non_fast_forward, update}, bypass_actors []. `updated_at` 2026-12-09T05:54:41.353+02:00 = `APPROVED_UPDATED_AT` din `owner_oauth_claim_protection.py:14`. **Tag-ul e imuabil** (nu poate fi actualizat sau șters). **Crearea nu e restricționată** (→ m-3).
- **Tag-uri claim existente:** 2, ambele sintetice (`synthetic-48120966672-old`, `synthetic-protection-48227748806`). Niciunul nu are prefixul `primary-`.
- **Metadatele secretelor de environment** (doar nume și updated_at, fără valori): `R3_CTRADER_REFRESH_TOKEN` 2026-11-07T12:45:46Z, `R3_CTRADER_ACCESS_TOKEN` 2026-11-07T12:44:56Z. `R3_CTRADER_OAUTH_PAIR_V1` **lipsește**, deci primul run ar merge pe ramura legacy `current_pair` (`owner_primary_token_refresh.py:185`). `R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN` există, dar nu e injectat de workflow.
- **Proof-ul original:** artifact 16180050648 din run-ul 48085543135, `expires_at` **2027-03-08 16:47 EET** (14:47Z). → M-2.
- **Actori:** run-ul CI 53125074594 are actor și triggering_actor `mariancradulescu` (322088485). Commit-ul `0df8cde2` are autor și committer `mariancradulescu`. Ultimele 10 workflow_dispatch au triggering_actor `mariancradulescu`. → M-1.

### 1.5 CI 53125074594
- Job-ul `verify` are 137 de pași: 134 success și 3 skipped. Cei 3 skipped sunt pași de custodie preexistenți, condiționați pe push: „Recover original SQP1 ciphertext…”, „Verify original source hash…”, „Preserve original bound ciphertext…”. Nu au legătură cu PR-ul.
- Pasul nou „primary_readonly token refresh workflow, synthetic E2E only…” **a rulat efectiv**: `Ran 58 tests`, OK, cu 34 de linii de test `test_owner_primary_token_refresh` în log (`ci-53125074594-verify-job.log`, sha256 `1c694b03…1316`).
- Celelalte ~45 de job-uri skipped sunt job-uri dispatch/push-only, normal pentru un eveniment pull_request.

## 2. Analiză pe puncte (ce cere cererea)

### 2.1 Securitatea secretelor — OK
- Trigger-ul e doar `workflow_dispatch: {}`, fără inputs (`owner-primary-token-refresh.yml:6-7`). Nu există `pull_request_target` și nici `github.event` în `run:`.
- Permisiunile: `permissions: {}` la nivel de workflow (`:8`). Fiecare job are permisiuni minime: preflight contents:read + actions:read (`:18-20`); doar `claim` are `contents: write`, fără secrete și fără environment (`:82-83`).
- Toate cele 6 checkout-uri au `persist-credentials: false`.
- Acțiunile sunt pin-uite pe SHA, pe aceleași pin-uri ca restul repo-ului: checkout `11d5960a…` (205 utilizări), upload `ea165f8d…` (186), download `d3f86a10…` (194).
- Secretele intră doar prin `env:` la nivel de pas, nu în argv. `pip install` rulează fără secrete.
- Valorile noi sunt mascate (`::add-mask::` pentru access, refresh și encoding-ul perechii) în `write_pair`, **înaintea primei scrieri** (`owner_primary_token_refresh.py:264-269`). Între POST și write_pair, `execute_staged` nu folosește valorile (`openapi_pair_transaction.py:101-112`). Ordinea intent < claim < provider < mask < scriere nouă e asertată (`test_owner_primary_token_refresh.py:220-227`) și confirmată de mutantul A01.
- Scrierea se face prin `gh secret set` cu valoarea **via stdin**, cu stdout/stderr pe DEVNULL (`:128-129`). Numele e verificat pe allowlist în `metadata`, `put` și `write_secret` (`:103-105`, `:115`, `:123`, `:137`).
- Job outputs: `code`, `source_generation` și HMAC-urile `intent_commitment` / `ready_commitment`, cu cheie derivată din cheia App (`owner_openapi_operational_custody.py:105-111`). Sunt filtrate de regex-ul `[A-Za-z0-9_-]{1,128}` (`:161-165`).
- Artifactele: proof-ul are conținut fix, verificat prin egalitate exactă (`owner_openapi_operational_custody.py:26-34`); receipt-ul conține doar coduri.
- Nu există cache.

### 2.2 Gate-uri — OK
- Fiecare job are în `if:` 6 condiții: ref main, event_name, actor, actor_id, triggering_actor și run_attempt==1 (`:14,49,79,99,132,164`).
- Aceleași condiții sunt verificate din nou în Python, împreună cu `GITHUB_WORKFLOW_REF==…@refs/heads/main` (`owner_primary_token_refresh.py:80-93`).
- Un rerun are attempt ≥2, deci toate job-urile sunt skip, inclusiv receipt-ul. Fork-urile nu pot face dispatch. Nu există workflow_call, schedule sau push.
- Environment-ul acceptă doar `main`, deci o copie modificată a workflow-ului pe altă ramură nu primește secretele.
- **Limita:** gate-ul de actor autentifică **credențialul** OWNER-ului, nu OWNER-ul uman (M-1).

### 2.3 Atomicitate și idempotență — OK, cu m-1 și m-3
Ordinea durabilă e **intent IN_FLIGHT (job intent) → claim tag create-only (job claim) → un singur POST (job refresh)**.
- Refresh-ul verifică din nou commitment-ul intent-ului, starea IN_FLIGHT, generația și existența claim-ului (`:249-254`).
- Retry:
  - POST-ul nu are retry (`openapi_spotware_refresh.py:27-52`), iar wrapper-ul `connection` interzice un al doilea apel (`owner_primary_token_refresh.py:257-261`).
  - Nu există curl, continue-on-error sau buclă de POST.
  - Singurul retry e scrierea same-value a perechii, de maximum 3 ori (`openapi_spotware_refresh.py:67`). E o scriere idempotentă, nu un apel la provider.

Ce se întâmplă la fiecare punct de eșec:

| Punct de eșec | Efect |
|---|---|
| preflight | nicio scriere |
| intent | perechea nescrisă sau nesigură → `INTENT_WRITE_FAILED_NO_REFRESH` |
| claim eșuat sau existent | slot IN_FLIGHT, fără POST → runs ulterioare `PRIOR_ROTATION_UNRESOLVED` (risc declarat) |
| POST respins sau timeout | fără retry, slot IN_FLIGHT, legacy vechi |
| scrierea perechii eșuată ×3 | `REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED` (perechea nouă e pierdută; re-autorizare OWNER) |
| pereche READY, dar REFRESH sau ACCESS legacy eșuat | `REFRESH_OK_PAIR_SAVED_LEGACY_WRITE_FAILED`; următorul preflight → `PAIR_LEGACY_DIVERGENCE` |
| readback | `READBACK_MISMATCH` |

Ordinea din allowlist (PAIR → REFRESH → ACCESS) poate lăsa temporar legacy-ul **refresh nou + access vechi**. Perechea din PAIR e însă completă și consecventă, iar divergența e detectată fail-closed. Mutantul A18, cu ordinea inversă, e ucis.

**G22:** intent-ul re-derivă generația din metadatele live și o compară cu cea din preflight (`:222-227`). Fix-ul e prezent. G22 și varianta mea A17 sunt ucise.

### 2.4 Readback și read-only — OK
- `verify` e un job nou, cu secretele injectate din nou.
- Readback-ul verifică HMAC-ul `ready`, READY, generația `primary-<run>` și egalitatea PAIR = legacy (`:288-296`). Nu are writer și nu scrie nimic (A06 ucis).
- Read-only-ul trimite exact secvența ApplicationAuth → GetAccountListByAccessToken → AccountAuth (`:298-329`) și cere SCOPE_VIEW (`:312-313`). Fiecare mesaj trece și prin `guard.require_read_only_request`. Nu există ordine sau activare.
- Contul original e legat prin commitment-ul fingerprint-ului și `isLive` (`owner_readonly_auth.py:44-57`).

### 2.5 Receipt — OK
- `PUBLIC_CODES` are **29** de coduri, toate unice (numărate programatic; `:50-61`).
- Setul e enforced în 3 locuri: `PublicStop` (`:70`), `run_stage` (`:338`) și `build_receipt` (`:345`). Un cod necunoscut devine `UNEXPECTED_DETAILS_WITHHELD`; un cod gol devine `NOT_RUN`.
- Receipt-ul conține doar coduri, Revision, Run și SHA256SUMS; excepțiile receipt-ului sunt mascate (`:371-372`).
- Notă: câmpurile `TokenValuesPublished=False` etc. sunt **constante declarate, nu măsurate** (I-3).

### 2.6 Concurrency — OK (I-1)
- Grupul `mxm-existing-oauth-read-only` e comun cu 5 workflow-uri de colectare și cu 7 job-uri din `verify.yml` (ex. `:831-834`), toate cu `cancel-in-progress: false`.
- GitHub păstrează un singur run pending per grup, deci un run nou anulează doar pending-ul mai vechi.
- Un refresh pending anulat nu a executat nimic, deci nu rămâne o stare inconsistentă. Un refresh în curs ține grupul până la final (6 job-uri, fiecare ≤10 min), iar colectoarele așteaptă și pornesc cu secretele noi.
- Efect secundar: un dispatch poate anula un job pending de colectare sau un job `verify.yml` de pe main aflat în același grup.
- O anulare **manuală** între intent și refresh lasă slotul IN_FLIGHT (risc declarat).

### 2.7 Lane-ul manual, verify.yml și common-source-assurance — OK
- Grep `MANUAL`: workflow-ul nu conține nimic (e și asertat). Modulul conține doar garda `FOREIGN_LANE_SECRET_INJECTED` (`:92`). `R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN` nu e injectat.
- `verify.yml`: +2 linii (pasul de test, `:631-632`).
- `common-source-assurance-v1.json`: o intrare adăugată (`:549-550`). Nu slăbește nimic.

### 2.8 Conformitate cu `docs/OAUTH_CLAIM_PROTECTION_AND_CREDENTIALS_20261209.md:41`
Linia :41 consemnează un **refuz de siguranță anterior explicit** privind „introduction of that real-refresh orchestration and preservation runtime”. Tot acolo e angajamentul că intervenția respectivă nu îl reîncearcă, nu îl redenumește și nu îl distribuie, și **„[does not] ask OWNER to execute it instead”**.

PR #1324 introduce tocmai o orchestrare de refresh real, sub o decizie DIRECTOR. Codul în sine nu ocolește nimic, iar PR-ul promite un approval card dacă refuzul reapare. Totuși, reluarea subiectului blocat la :41 cere o **autorizare explicită și scrisă a OWNER-ului**, nu doar o decizie DIRECTOR (→ M-1). OWNER_SPEC nu a fost atins.

## 3. Constatări

### Blocante (B)
Niciuna.

### Majore (M) — blochează DISPATCH-ul, nu merge-ul

**M-1. Gate-ul „OWNER actor ONLY” nu distinge OWNER-ul uman de agenți, iar operația e ireversibilă.**
- *Dovadă:*
  - run-ul 53125074594 are actor și triggering_actor `mariancradulescu`/322088485;
  - commit-ul `0df8cde2` are autor și committer `mariancradulescu`;
  - ultimele 10 dispatch-uri au triggering_actor `mariancradulescu`;
  - environment-ul `mxm-r3-pepperstone-v1` nu are required reviewers.
- *Consecință:* după merge, orice agent care folosește credențialul OWNER-ului poate face dispatch. Gate-urile `:14…:164` și `owner_primary_token_refresh.py:86-87` trec. Rotația e single-use și invalidează refresh token-ul vechi, iar protecția rămâne pur procedurală.
- Se adaugă linia :41 din documentul de credențiale (§2.8).
- *Cerut înainte de dispatch:*
  - **(a)** autorizarea explicită scrisă a OWNER-ului pentru acest workflow și pentru unicul dispatch, care să citeze :41;
  - **și, recomandat, (b)** un job de aprobare umană înainte de `intent`: un environment dedicat, fără secrete, cu required reviewer = OWNER (aprobabil de pe telefon) și cu `needs` pe el în `intent`. Astfel, gate-ul devine unul tehnic.

**M-2. Proof-ul hard-codat expiră pe 2027-03-08 16:47 EET.**
- *Dovadă:* `owner_openapi_operational_custody.py:16-18` (artifact 16180050648, run 48085543135) și `expires_at` 2027-03-08T14:47:09Z. Preflight-ul îl descarcă la fiecare run (`owner_primary_token_refresh.py:198-199`).
- *Consecință:* după 8 martie, fiecare run se oprește la `PREFLIGHT_PROOF_UNAVAILABLE`. Comportamentul e fail-closed, deci sigur, dar workflow-ul devine inutilizabil, deși access token-ul expiră la 30 de zile (motivul declarat al workflow-ului).
- *Cerut:* o decizie documentată înainte de 2027-03-08: fie păstrarea proof-ului, fie legarea lui de o copie durabilă cu digest verificat, fie acceptarea explicită a expirării.

### Minore (m) — neblocante, colectate

**m-1. Cod public fals „NO_REFRESH” după un POST efectuat.**
- În `refresh()`, excepțiile apărute după POST sunt clasificate ca pre-POST: `output()` / `commitment()` la `:285`, prin maparea PairFailure → `DEFAULT_FAILURE` (`:336`) și excepție → `UNEXPECTED` (`:337`).
- `ProviderRefreshAttempted` e calculat doar din cod (`:346-347`), la fel și în cazul pierderii runner-ului după POST (`NOT_RUN`).
- Martorii W1 și W2 reproduc problema.
- Adevărul durabil rămâne starea PAIR, dar receipt-ul poate induce în eroare exact în cazul cel mai grav.
- *Fix recomandat:* după `calls` nevid, orice excepție → un cod OWNER_ACTION; `ProviderRefreshAttempted` să fie tri-state (UNKNOWN când codul nu e unul pre-POST explicit).

**m-2. Lacune de test (5 mutanți supraviețuitori, §1.2).**
- Lacunele: `needs` al job-ului refresh (A03), text brut de excepție pe stderr (A05), `set -x`/`echo` în `run:` (A08), pin-uri SHA (A09) și `persist-credentials` (A10).
- Starea prezentă e corectă; testele statice din `test_owner_primary_token_refresh.py:475-527` trebuie doar să le blocheze.
- Pentru A03 există o atenuare: `read_claim` la `:254`. În plus, GitHub respinge `needs.claim` fără `needs`.

**m-3. Crearea tag-ului claim nu e restricționată.**
- Ruleset-ul are doar update, deletion și non_fast_forward. Orice workflow cu `contents: write` poate pre-crea `mxm-oauth-source-generation-<gen>`.
- Fiindcă intent-ul e scris înaintea claim-ului, rezultatul e DoS și slot IN_FLIGHT → acțiune OWNER.
- E fail-closed și acceptat de design (`owner_oauth_claim_protection.py:39-40`); de documentat ca risc.

**m-4. Procedura de re-autorizare manuală OWNER nu e documentată pentru starea post-PAIR.**
- După primul run reușit există PAIR READY. O re-autorizare manuală ulterioară care scrie doar legacy-ul → `PAIR_LEGACY_DIVERGENCE_OWNER_ACTION_REQUIRED` (`owner_primary_token_refresh.py:180-184`).
- Procedura (ce se scrie sau se șterge în PAIR) trebuie scrisă. Pentru prima instalare de acum, PAIR lipsește, deci nu e afectată.

**m-5. Preflight primește mai multe secrete decât are nevoie.**
- Preflight injectează `CLIENT_SECRET`, `ACCESS` și `REFRESH` (`owner-primary-token-refresh.yml:35-39`) doar pentru verificarea de prezență și `current_pair`.
- Se poate restrânge (prezența lor se poate verifica prin metadate), pentru o suprafață mai mică.

### Informative (I)
- **I-1:** efectele secundare ale grupului de concurență comun (§2.6).
- **I-2:** refresh token-ul e trimis în query-string-ul POST-ului (`openapi_spotware_refresh.py:30-36`). Cod preexistent, conform documentației Spotware, pe TLS, nelogat local.
- **I-3:** câmpurile constante ale receipt-ului (`TokenValuesPublished` etc.) sunt declarații, nu măsurători.
- **I-4:** §6 din raportul autorului (`research/audit/delta-refresh-pr-0df8cde2.md:54`) descrie planul vechi; planul valabil e în corpul PR-ului. Se corectează la prima ocazie.
- **I-5:** `::add-mask::` e emis cu `print` fără flush. E irelevant, pentru că valorile nu sunt tipărite niciodată.
- **I-6:** cei 3 pași skipped din CI sunt pași de custodie preexistenți (§1.5).

## 4. Condiții

### Pentru merge (DIRECTOR)
1. Head-ul rămâne `9ea66687` (sau un delta re-auditat), iar PR-ul trece din draft în ready.
2. CI complet verde pe head-ul final.
3. Merge-ul consemnează explicit că **nu se face niciun dispatch** până la îndeplinirea condițiilor de mai jos.
4. M-1 și M-2 sunt asumate în scris ca rezerve deschise.

### Pentru unicul test post-merge (dispatch)
1. **M-1 (a):** autorizarea explicită scrisă a OWNER-ului pentru acest workflow și pentru acest unic dispatch, cu referire la :41. Recomandat și **M-1 (b)**, gate-ul de aprobare umană.
2. OWNER a re-autorizat manual și a instalat perechea nouă în `R3_CTRADER_ACCESS_TOKEN` / `R3_CTRADER_REFRESH_TOKEN`. `R3_CTRADER_OAUTH_PAIR_V1` e absent sau READY și identic cu legacy-ul. **Niciun dispatch pe token-ul din 2026-11-07.**
3. Dispatch-ul se face înainte de 2027-03-08 16:47 EET (M-2), pe `main`, cu attempt 1, fără rerun, cu grupul `mxm-existing-oauth-read-only` liber (niciun colector în curs sau pending).
4. Nu există niciun tag `mxm-oauth-source-generation-primary-src-<updated_at>` preexistent.
5. La orice cod ≠ succes: STOP, fără rerun și fără re-dispatch; raport către DIRECTOR cu codurile din receipt și cu starea PAIR (m-1: codul receipt-ului nu e suficient).
6. Se acceptă numai receipt-ul `Complete=true` cu cele 6 coduri de succes ca dovadă operațională. Și atunci economicul rămâne NEDEMONSTRAT.
7. Dacă apare un refuz sau un control de siguranță la dispatch: approval card, fără ocolire.

### Recomandat înainte de dispatch (modificări cerute, neblocante pentru merge)
m-1 (clasificarea post-POST), m-2 (cele 5 teste statice) și documentarea m-3 și m-4.

## 5. Ce NU am verificat (A8)
- Nimic live: endpoint-ul Spotware `/apps/token`, valabilitatea vreunui token (inclusiv a celui din 2026-11-07), comportamentul real de rotație și invalidare al refresh token-ului, durata de 30 de zile.
- Writer-ul App real (`gh secret set` via stdin pe runner), instalarea exclusivă a App-ului 6116440 la momentul dispatch-ului, mascarea efectivă pe runner-ul GitHub, propagarea secretelor între job-uri.
- Comportamentul real al concurenței GitHub (anularea pending-ului) — e documentat, nu testat de mine.
- Dacă refuzul de siguranță de la :41 reapare la dispatch.
- Corectitudinea internă a modulelor reutilizate preexistente, dincolo de citirea funcțiilor apelate și a suitelor lor (58/58). Nu le-am re-auditat complet (`ctrader_transport`, `guard`, `owner_openapi_pair_preflight.verify_app`/`permissions_exact`).
- Dacă alte workflow-uri cu `contents: write` de pe main ar putea crea tag-uri claim în practică.
- Consumul perechii scrise de colectoarele pair-only existente: :41 spune că acestea pin-uiesc un workflow absent. Compatibilitatea aval e deci nedemonstrată.
- Nu am rulat build-uri dotnet, pentru că schimbarea nu atinge C#.

## 6. Igienă
- Zero push, merge, comentarii, review-uri, dispatch-uri sau rerun-uri. Pe GitHub am făcut doar GET-uri (PR, run, job log, environment, ruleset, refs, metadate de secrete fără valori).
- Nu am atins nicio valoare de secret și nu am decriptat nimic. Nu am făcut nicio scriere în `/workspace/mxm-work/` în afara acestui raport. OWNER_SPEC nu a fost modificat.
- Toate rulările locale s-au făcut în namespace fără rețea. Clona a rămas curată după fiecare matrice (`git status` gol).
- Dovezi în `/workspace/mxm-audit-pr1324-evidence/`: `auditor_mutants.py`, `auditor-mutants.json`, `auditor_witness.py`, `author-mutants-rerun.json`, copia `mc99_refresh_mutants.py` și log-ul CI.
- Clona `/workspace/mxm-audit-pr1324-9ea66687` a fost ștearsă după verificarea AFTER.
