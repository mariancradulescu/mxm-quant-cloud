# V6 closed official Pepperstone broker identities — 4 December 2026

Real V5 run [47308615928](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47308615928) established CLI exit 0, signed-in signal, UNIQUE approved native login, EUR and LIVE. Only BrokerMatch was false. Container absence and password removal both passed. The exact private brokerName was not published and was destroyed; no specific alias is retrospectively claimed.

Primary sources inspected on 4 December 2026:
- https://pepperstonegroup.com/en/regulated-offices lists the group's legal entities.
- https://pepperstone.com/en-ae/support/platforms-and-tools names Pepperstone Group Limited in its cTrader connection guidance.
- https://pepperstone.com/en-eu/platforms/trading-platforms/ctrader/ identifies Pepperstone EU Limited and cTrader ID access to linked Pepperstone accounts.

The V6 candidate recognizes exact brand or legal-entity names from that current official catalogue: Pepperstone; Pepperstone Group Limited; Pepperstone Markets Limited; Pepperstone EU Limited; Pepperstone Financial Services (DIFC) Limited; Pepperstone Financial Services LLC; Pepperstone GmbH; Pepperstone Markets Kenya Limited; Pepperstone Limited.

Only case and outer whitespace normalize. No substring, prefix, wildcard, guessed server abbreviation, arbitrary suffix, external broker or cTrader Id/traderId substitution qualifies. Duplicate native logins, including two Pepperstone entities, still fail. Currency and LIVE conditions remain strict. Receipt V3's closed evidence schema is unchanged; BrokerMatch now means membership in this source-pinned public catalogue. NormalizedFields reports BROKER for a verified legal name without exposing raw broker/account values.

61 focused local tests passed, including both documented result shapes, all catalogue names, spoofed/prefix/suffix/homoglyph/abbreviation refusals and wrong or ambiguous native-login/EUR/LIVE tuples. Reconstructed local test fixtures were restored from the existing repository's main revision 85fb8aaf6d612a84364b66e6fd2e57fee9790599; no earlier evidence or authority was changed.

The fixed command, approved native login filter, Pepperstone filter, image digest and credential values are unchanged. This candidate must pass actual offline Docker proof and be installed as a newly protected immutable executor; a frozen dummy must pass before any new real query. All V1–V5 roots and negative verdicts remain preserved. Zero orders, cBot loads and Cloud activations.
