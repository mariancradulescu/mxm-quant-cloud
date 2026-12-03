# Measured runtime phases and remaining research custody

This continues the direct net10 implementation, without changing production C# or replaying the original economic policies.

## Runtime investigation

`research/native_framework_phase_profile.py` instruments only temporary copies of the native tests. It records per-group time, managed allocations and collection counts under actual net6/net10 runtimes, and verifies unchanged native economic JSON outputs. The [local original receipt](framework-evolution-20261203/phase-profile/local-receipt.json) covers all 62 instrumented groups and 3991 checks under each runtime; all 258 production C# files remain byte-identical.

Managed allocation totals within these phases were 1854935136 bytes on net6 and1720025560 on net10, a7.273% reduction. This is allocated managed memory, not RSS, native allocation or final cBot residency. The precision API itself has overhead; see [Microsoft GC.GetTotalAllocatedBytes](https://learn.microsoft.com/en-us/dotnet/api/system.gc.gettotalallocatedbytes?view=net-10.0). Per-phase stopwatch intervals exclude the precise counter calls but cannot remove instrumentation's effect on the process. One noninterleaved cold profile is exploratory, not a statistically established performance claim.

NativeEurPortfolioChecks accounted for the largest observed added time, 2293.07ms versus3217.17ms, while its managed allocations fell from683718808 to599735664 bytes. NativeImpulseExhaustionChecks and DiscoveryAdmissionChecks also took longer while allocating less. This rejects the simplistic inference that less managed allocation guarantees lower RSS or shorter duration. It localizes the next investigation to representative native portfolio work, JIT/PGO/startup, GC behavior and native/runtime residency rather than deleting predictive memory or assuming a new framework is inherently faster. [Official JIT configuration](https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation) and [.NET10 runtime changes](https://learn.microsoft.com/en-us/dotnet/core/whats-new/dotnet-10/runtime) identify legitimate experimental controls; none is silently applied to production or imposed as an OWNER limit.

## Exact retention exposure

[Current terminal-frontier metadata](framework-evolution-20261203/terminal-frontier-retention-metadata.json) was read from the official GitHub API. The three terminal cipher ZIPs remain unexpired, total12177254184 bytes, and all currently expire at `2027-03-03T07:49:34Z` (3 March2027,09:49:34 Bucharest). Their complete native restoration and economic continuation were demonstrated in the earlier original study; this metadata inspection does not repeat that restoration or re-certify it. No full multi-GB archive is downloaded by this particular review.

| Cost | Terminal artifact | Exact original ZIP SHA-256 |
| --- | --- | --- |
| S0 |15700557161|24a61af8cffb1d3eda72fe365b5835c7501a666dc7f08d08a1c6e145585948bd|
| S1 |15698552641|936d63e7374b126d75ca13c9c23b9c7490c4b090c293e7af45e7452113738d38|
| S2 |15697959455|54bc143dcaff30c3f2d01bc67a1c20a3e3021aa240eec3f687b0751d8e11541d|

Actions retention is not durable research custody. Exact small monetary results, source/protocol identities, recovery boundaries and this intervention's build/parity logs are committed to Git. The terminal checkpoint ZIPs are still only in expiring artifact storage; no durable copy is claimed here. The old optional S3 workflow would require a separately configured private destination and is not activated or treated as a general platform prerequisite.

An official GitHub-native alternative is lossless splitting of already encrypted original ZIP bytes into release assets, each below the platform's2GiB per-file limit, with an ordered manifest, whole-ZIP/part SHA-256, source/run/frontier identity and complete remote readback. [Official release storage rules](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases) and [asset API/download/digest](https://docs.github.com/en/rest/releases/assets) were checked. A research draft release would be custody only, not a software promotion. No private key, broker credentials, plaintext proprietary records or production dependency is needed for ciphertext custody. This route remains unexecuted; preservation and an authentic semantic restore must remain separate status fields.

No numerical value is invented for the original24 equity gaps or the newer S0/S1/S2 gaps. Authenticated original EURUSD conversion evidence at the two registered clocks remains necessary. The current toolchain work neither recollects source data nor certifies continuous DD, HARD21, final Cloud reconstruction or independent NET. No new funded large-scale experiment, external contact, orders or activation is performed.

## Concrete custody implementation

The new official-GitHub-only[terminal ciphertext workflow](../.github/workflows/owner-terminal-ciphertext-custody.yml) copies the exact three already encrypted terminal ZIPs into one explicitly unpublished research draft. It needs no broker credential or custody/decryption key. Each part is below GitHub's official2GiB asset limit; originals are neither repacked nor decrypted. Every remote part is fully downloaded back in manifest order, independently hashed and simultaneously included in a concatenated whole-ZIP SHA. A scenario manifest is uploaded only after the original whole archive and full remote concatenation match the pinned original bytes, then that manifest is downloaded and hashed too. The final aggregate requires all three scenarios/12177254184 original bytes. Existing matching parts can be reused; no clobber, deletion, publication or product promotion is permitted by this implementation.

This completes an executable preservation path; successful durable custody is claimed only after its actual run/readback completes. The earlier metadata-only observation remains historical. This is research custody in the same repository, not a production dependency or a fresh semantic restoration of checkpoint state.

## Initial large-part readback and different official continuation

The initial S0 source ZIP rehashed exactly and its three parts uploaded. The first remote1.9GB part rehashed exactly; the next remote-part readback failed its compound exit/count/SHA condition. That original diagnostic did not distinguish which term failed, so a particular network or platform cause is not certified. Uploaded parts remain intact; the draft remains unpublished. [Actual failure evidence](framework-evolution-20261203/custody-initial-readback-47102190313/failure.json).

The continuation reuses already uploaded parts, without downloading the original ZIPs or uploading them again. It uses official `gh release download`, logs each part's observed exit/byte/SHA outcome, retries incomplete transport with separate files and commits a part to the whole-archive digest only after verification. A complete-sized wrong SHA fails immediately. Partial progress is preserved publicly. Exact concatenation against the pinned original ZIP remains mandatory; no metadata-only or incomplete transfer is declared durable custody. The small final manifest is also uploaded and downloaded back. This changes our transport/diagnostics and preservation order, not source bytes, access authority or provider mechanisms.

## Durable copy demonstrated

Run[47105034136](https://github.com/mariancradulescu/mxm-quant-cloud/actions/runs/47105034136) completed all six jobs. Every remote part passed the explicit file exit/size/SHA check on its first attempt in this different official download route. All nine complete files were concatenated logically in manifest order and reproduced the three original ZIP hashes exactly:12177254184 bytes. Each completed scenario manifest was uploaded and downloaded back too. Draft467685775 remains unpublished. The continuation neither downloaded the original source ZIPs again nor reuploaded existing parts.

All five original small proof ZIPs were downloaded and rehashed by the Director. Their[original receipts, manifests, download diagnostics and official release snapshot](framework-evolution-20261203/custody-complete-47105034136/verified-artifacts.json) are committed to Git. The[Director reconciliation](framework-evolution-20261203/custody-complete-47105034136/director-readback.json) checks every scenario manifest and part ID/name/size/digest against the current official release metadata. The12GB remote readback took place on GitHub runners; the executive workspace did not duplicate that entire transfer. No external independent AUDITOR certification is asserted.

These three ciphertext copies no longer depend on their original Actions retention deadlines. They remain research custody in this existing repository, not a published software release, production dependency, decryption or repetition of already accepted economic recovery. This scope does not claim that every earlier source/checkpoint archive has now been preserved indefinitely; the inventory and extension of custody to the remaining estate continue under the permanent mandate.
