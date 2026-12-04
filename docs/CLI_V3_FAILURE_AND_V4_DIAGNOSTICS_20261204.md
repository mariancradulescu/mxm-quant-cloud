# V3 negative result and verified diagnostic correction

Real v3 run [47297312876](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47297312876)
failed with `CLI_AUTHENTICATION_FAILED`. Actual native admission and the pinned
code closure succeeded; one fixed accounts command ran. Identity and CLI exit
success were false. Container absence and temporary-password removal were true.
No orders, cBots or Cloud activation occurred. The original closed result and
both hash-verified control files are conserved; this negative result is not
retrospectively relabelled as a confirmed credential or account-selection error.

The v3 wrapper discarded stderr and recognized only batch-style invalid-login
text/exit 81. A new [online synthetic probe 47298080584](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47298080584)
used one deliberately invalid fictitious principal, no CLI environment and no
real credential. It demonstrated that this shell build instead reports
`Login failed: Invalid credentials. Please try again or reset the password.`
with exit 1; stderr says the noninteractive login failed. Its cleanup succeeded.
This establishes a diagnostic implementation defect, not the unpreserved raw
message or exact cause of the earlier real v3 failure. OWNER separately confirms
that the existing password secret is the cTrader ID password. No secret value
has been inspected, requested in chat, changed or replaced.

The corrected candidate captures stdout and stderr separately in private
temporary files, classifies only fixed enumerated diagnostic signals and the
numeric process exit, then destroys both streams. No raw/redacted free text,
password/identifier hash or arbitrary diagnostic value can be published.
Receipt schema V2 explicitly adds this closed diagnostic object; prior V1
results and frozen executors remain unchanged. Signals identify observed text;
they do not independently certify account identity or successful authentication.

The documented shell route accepts explicit account selection. The new fixed
command selects only the approved host-side native login from the existing
account secret and the fixed Pepperstone broker before querying accounts.
It accepts no request-supplied account/command/arguments. Semantic validation
still requires the exact approved login, broker, EUR and live environment in
the actual response, plus successful exit and cleanup. No account is inferred
from an echo, alternate native/Open API ID or diagnostic signal.

Local verification passes 51 focused tests, including the actually demonstrated
shell rejection, stderr-only diagnostic cases, public-output injection refusal
and all existing identity/native-gate checks. The candidate's actual command
builder and dummy must also pass the pinned Docker proof without networking.
A new immutable executor is required because the existing snapshot remains
protected. Native rules, source-byte/digest verification, no-secret main denial
and frozen dummy are required before a new, incrementally informative real call.
No automatic repeated broker login is introduced; a confirmed credential
rejection must not be retried unchanged.
