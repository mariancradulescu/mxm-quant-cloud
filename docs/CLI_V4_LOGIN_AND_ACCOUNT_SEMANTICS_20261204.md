# V4 real login and incomplete semantic binding

Real [47301170295](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47301170295)
completed the fixed approved-account query with CLI exit 0. Its safe diagnostics
record both LOGIN_ATTEMPT_OBSERVED and SIGNED_IN_OBSERVED. The existing cTrader ID
credentials therefore reached a successful CLI connection; no credential change
is justified by this result. The account response did not pass the v4 strict
parser, so IdentityVerified remains false and the overall run is negative.
Container absence and password removal are verified. No cBot, order or Cloud
activation occurred. Preserve that exact verdict, rather than equating login
success with the requested semantic account verification.

Raw stdout was deliberately private and destroyed. This receipt does not reveal
whether the mismatch concerned extraction, schema, casing, native login, broker,
currency or environment. None is retrospectively certified as the exact cause.

The next candidate validates the two documented formats: batch PascalCase
arrays with boolean Live, and shell accounts wrappers with textual environment.
It accepts indentation, BOM, ANSI/log prefixes and irrelevant wrapper metadata,
and normalizes insignificant casing/outer whitespace in broker/currency/live
enum strings and numeric native-login formatting. It still requires a unique
approved native Number/traderLogin, exact normalized Pepperstone and EUR, and
the actual live environment. Id/traderId never substitutes for the native login;
demo, missing fields, wrong types, cross-broker clashes and conflicting repeated
identity observations never qualify. Different balances in repeated logs do not
change this authentication-only identity tuple and are never economic evidence.

Receipt V3 adds a strictly closed AccountCheck: documented shape, fixed status,
native-login match category, three semantic match booleans, normalized/missing
field categories, known property names and fixed type categories. It contains no
account number, name, balance, broker/currency/enum raw value, arbitrary key,
error text, password or protected identifier hash. Publication checks the schema
and refuses internally inconsistent positive evidence. Thus the next actual
response will either demonstrate the complete approved tuple or identify the
specific remaining structural/semantic boundary without exposing values.

Focused local verification passed 59 tests: documented schemas and normalization,
indented/logged/BOM/ANSI JSON, coherent mixed/repeated results, missing/wrong/demo
fields, bool-login and Id-substitution refusal, duplicate keys/logins, nested
wrapper refusal, fixed diagnostic typing and raw-value publication injection.
Original batch/shell validators and all previous frozen snapshots/results remain
preserved. The actual command, account selector, image and credential values are
unchanged from v4. This candidate requires an offline Docker proof and a newly
protected, pinned, verified immutable executor before another actual query.
