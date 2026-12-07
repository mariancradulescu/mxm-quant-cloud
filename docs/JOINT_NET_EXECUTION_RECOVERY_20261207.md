# Joint NET execution recovery

Run 47779220914 validated the immutable input and finished the per-instrument forecast stage, then the native ledger correctly rejected MODEL_OPEN_INTENT_EXPIRED because the new adapter supplied the planned execution slippage. An untransmitted expired model intent has no execution price, fees, margin or slippage. The correction belongs to the research adapter; the native ledger guard and all OWNER protections remain unchanged.

The regression first proves the malformed event is rejected while the pending intent remains, then proves a correctly cost-free expiry removes only the model intent, preserves cash EUR300 and creates no round trip. Actual fill slippage remains the original planned modeled value. No broker cancellation acknowledgement is invented.

The recovery marker launches only the incomplete failed study. Source, economic objectives, training, geometry grid, parameters and alternatives are unchanged. The original completed joint-origin/relative/equity studies are not repeated. The first attempt produced no qualified portfolio result. Preserve a separately bound opportunity summary before book evaluation and upload/conserve it even if a later stage fails. No credentials in native evaluation; zero broker requests, orders or Cloud activation.
