# V7 official platform identity and safe classification — 4 December 2026

Real V6 run [47312643855](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47312643855) confirmed login, unique approved native number, EUR, LIVE and both cleanup checks, but brokerName did not match the brand/legal-entity catalogue. Its negative verdict is preserved. No particular private name is retrospectively claimed.

Pepperstone's EU cTrader page, https://pepperstone.com/en-eu/platforms/trading-platforms/ctrader/ , links its Android download to https://play.google.com/store/apps/details?hl=en&id=com.pepperstoneuk.ct . The publisher-owned listing identifies the platform as Pepperstone - Europe cTrader and its publisher as Pepperstone Europe; the developer is PEPPERSTONE LIMITED and support belongs to Spotware. This primary-source chain establishes official platform branding in addition to the legal names already sourced from https://pepperstonegroup.com/en/regulated-offices .

The closed catalogue adds only these exact public labels: Pepperstone - Europe; Pepperstone Europe; Pepperstone - Europe cTrader. Case and outer whitespace normalize; arbitrary prefixes, substrings, suffixes, abbreviations and other brokers still fail. No specific new label is assumed to be the actual private response.

Receipt V4 uses safe account evidence V2. A closed BrokerIdentityClass enum reports NOT_CHECKED, INVALID_TYPE, EMPTY, BRAND, LEGAL_ENTITY, PLATFORM_LABEL or UNKNOWN. This identifies a structural or unregistered-name boundary without publishing raw broker/account values, credentials, balances, principals or hashes of private identifiers. Publication enforces consistency between class and BrokerMatch.

All repeated payloads must now also refer to the same private canonical native-login/broker tuple; two different accepted broker names cannot be combined into one identity. This comparison stays private. Duplicate logins in one payload, Id/traderId substitution, wrong currency and demo remain refusals.

63 focused local tests passed: official legal/platform names, exact-match spoof refusal, empty/type/unknown classification and publication guards, cross-payload broker conflicts, documented schemas and complete authentication/cleanup controls. Actual offline Docker proof and a separately verified immutable V7 plus frozen dummy are required before a new real query.

The actual fixed accounts query, image digest and all existing credential values remain unchanged. V1–V6 roots/results are preserved. No cBot, order or Cloud execution is introduced.
