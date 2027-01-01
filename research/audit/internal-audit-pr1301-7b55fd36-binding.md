# Addendum de legare: audit intern PR #1301 @ 7b55fd36

- Auditor: MXM AUDITOR INDEPENDENT (AUDITOR INTERN, TRUTH MODE, READ-ONLY)
- Data: 2027-01-01, ~05:40 EET (Europe/Bucharest, UTC+2)
- Raport de bază (delta): `internal-audit-pr1301-7b55fd36.md`, sha256 `c59680d8763b367cd41788dee8e7eac6ff8e3394a0f804bbfe98b9db54a9917f`
- Raport anterior: `internal-audit-pr1301-46f1a99f.md`, sha256 `bdbdae748288209bb95b5a3b880eb9cd02a14d61f4da233eccc5afa4b19f139f`
- Head auditat: `7b55fd36ac39e3296add0a8822db239ed41ec0bb`. Arbore de merge verificat: main `e6d6a4a488e4188c182930fd7efa14fbda0cb191` + #1301.
- Scop: legarea mecanică a verdictului de sha-urile complete ale surselor declarate în headSources și de liniile EXACT_ADDED declarate în citedEntries, conform mecanismului m-3 (#1318). Addendumul nu aduce constatări noi față de raportul de bază.

VERDICT: APPROVE WITH RESERVATIONS (0 constatări majore deschise; rezervele minore din raportul de bază rămân în vigoare; merge numai cu flag-ul Wave 2A OFF implicit)

BIND: research/wave2eval/Program.cs sha256:bbe0e48294d08477714af5f86d1f8ba832404107593d7980fee2e73e041d8090
BIND: research/mxm_wave2_custody_eval.py sha256:245bb1ee9ce61c1df7c4eb3ded43caa42d6920cd61c5dfbdfa13167a0f47911a

## Linii EXACT_ADDED legate (research/expq1_diff_lint.py, citedEntries)
BIND-EXACT_ADDED: sha256:862f186de4884840191f0302333ba153b7110ab65fb4ab990b36e3912fa45a9f
Wave2APassiveObserverFlags.SelfTest(Check); // Wave 2A: decision-neutral observer witnesses (default-OFF identity, known-signal IC, no lookahead, n_eff overlap)
BIND-EXACT_ADDED: sha256:482648992b4e917d2673da3af853806a240f6c656b6ec4155c623f8612aceb45
var w2aObs = Wave2APassiveObserverFlags.Parse(cfg, tradeFromMs); // Wave 2A (RC-2 A): opt-in passive multi-engine / multi-horizon observer, exact identity when absent
BIND-EXACT_ADDED: sha256:5b1ad984604c87a44a8f9310e44925f32fc62ee389ad23bb02e09c001bf5aa5c
w2aObs.OnH1Closed(closeTime, rlsBatch, signals, m5CausalBufBySymbol, terms); // Wave 2A: passive private-engine IC observer; identity when off; never read by any decision
BIND-EXACT_ADDED: sha256:94ee9f638212dbb46c2ea48b884b5e4a818a45511acfb13b060713ce2bd910c4
if (w2aObs.Enabled) summary["expWave2aPassiveObserver"] = w2aObs.Telemetry(endMs); // Wave 2A: passive multi-engine IC ledger; fails closed after window end

## Verificare independentă (2027-01-01, ~04:40–05:40 EET)

- Toate sha256-urile de mai sus sunt calculate de auditor cu `git show 7b55fd36:<cale> | sha256sum`, iar sha-urile liniilor sunt calculate pe liniile extrase prin AST din `research/expq1_diff_lint.py`. Nu au fost copiate din declarația QUANT; coincid cu ea.
- La main `e6d6a4a4` Program.cs are sha `5e8e67dc…`, fișierul legat de addendum-ul #1299 (sha addendum `66691269…`). Program.cs de la head = acel fișier + exact cele 4 linii de mai sus (0 linii șterse).
- custody_eval de la head = fișierul auditat la 46f1a99f (`245bb1ee…`); față de main are +4 linii opt-in (flag plan și argument CLI, default False).
- Pe arborele de merge: build Wave2Eval fără avertismente, selftest 172/172, test_wave2a_passive_observer 50/50 OK (inclusiv identitatea byte default-OFF), teste OFF byte-identice cu main OK.
- `OWNER_SUSPEND.lock` lipsea la momentul verificării.

## Limite

- Legarea acoperă exclusiv cele 2 fișiere, cu sha-urile de mai sus, și cele 4 linii. Orice alt sha necesită un audit și un addendum nou.
- Înlocuirea citării provizorii (6 locuri) și re-înghețarea ALLOWLIST_AUDIT_SHA256 sunt responsabilitatea autorului. Ambele au fost simulate local de auditor.
- Un raport fabricat integral nu poate fi detectat mecanic; auditul uman al diff-ului rămâne obligatoriu.
