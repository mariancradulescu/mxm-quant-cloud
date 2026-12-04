# Actual native typed metadata, not native optimisation execution

Run 47364867017 built an inert six-parameter research cBot on SDK10.0.404 / net10.0
and executed the official CLI5.10.1 metadata command with networking disabled.
The exact image used was:
ghcr.io/spotware/ctrader-console@sha256:285484fad431e0ffa4ca96662e82ea66cead93c97cf0e3c46006e80cab4734ba

Probe algo SHA256: 925edf8b163bbf43d9fc28a32c3436d79fd8092bc86e0cf5d17d893c43eb4448.
It is a separate research probe and not the operational product.

The captured native types are Integer, Double, Boolean, Enum, String and TimeFrame.
The CLI calls its integer Integer, while the normalized V4 contract uses Int32.
The SDK emits Step, which this CLI metadata output omits. Enum names and their native
integer values are present in both formats. The timeframe default is m5 in SDK metadata
and {Type:0,Size:5} in this actual CLI output. The new adapter binds exact raw file hashes
and reconciles those observed facts; it does not invent a general timeframe enum mapping.

Six native-witness tests plus the eight optimizer-request tests are run. The emitted
request has 18 PLANNED Grid combinations over native numerical/discrete domains.
Actual Grid passes, Genetic passes, backtests, cBot lifecycle starts, credential use,
Cloud activation and live/demo orders remain zero. No raw optres schema is invented.
Neither metadata execution nor docker --network none proves credential isolation
of an actual official cBot worker process.

The frozen AUTHENTICATE_ONLY v7 and its credential authority are unchanged.
No identical net8 CT0004 build or repeated authentication was performed.
The local-user optimise edition's net8 prerequisite is kept separate from this
demonstrated Docker net10 metadata route and from final Cloud runtime qualification.
