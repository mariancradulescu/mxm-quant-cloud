"""MXM D0/D3c - read-only request guard for the expanded-universe collector (superset of research.guard).

research/guard.py is a FROZEN evidence file: its sha256 is pinned in research/evidence_registry.json
(frozenFileSha256) and checked by research.verify_owner_policy and test_verified_artifact_read_retry. Editing it
would invalidate the custody chain of every earlier capture made under it. This module therefore keeps guard.py
byte-identical and builds the expanded allowlist ON TOP of it:

    UNIVERSE_ALLOWED = research.guard.ALLOWED | {ProtoOASymbolCategoryListReq, ProtoOAAssetClassListReq}

Both additions are read-only classification requests whose only fields are payloadType + ctidTraderAccountId
(no symbol, volume, price, order, position or account mutation field). The validation semantics are exactly
those of research.guard.require_read_only_request (exact class identity, payloadType, IsInitialized); only the
two names are added. Used ONLY by research.mxm_universe_collect (lanes D0_symbol_universe and
D3c_full_universe_terms). Every trading/write request stays blocked (research/test_mxm_universe_collect.py).
"""
from __future__ import annotations

from .ctrader_proto import OpenApiMessages_pb2 as m
from .guard import ALLOWED as BASE_ALLOWED, CaptureContractError

UNIVERSE_EXTRA_ALLOWED = frozenset({"ProtoOASymbolCategoryListReq", "ProtoOAAssetClassListReq"})
UNIVERSE_ALLOWED = frozenset(BASE_ALLOWED | UNIVERSE_EXTRA_ALLOWED)
# Fields a classification request may carry: nothing that can select, size, price or mutate anything.
_EXTRA_FIELDS = frozenset({"payloadType", "ctidTraderAccountId"})


def require_universe_read_only_request(request):
    """research.guard.require_read_only_request semantics over UNIVERSE_ALLOWED (fail closed)."""
    name = type(request).__name__
    cls = getattr(m, name, None)
    if name not in UNIVERSE_ALLOWED or cls is None or type(request) is not cls \
            or request.payloadType != cls().payloadType:
        raise CaptureContractError("REQUEST_NOT_ALLOWLISTED")
    if name in UNIVERSE_EXTRA_ALLOWED and {f.name for f in cls.DESCRIPTOR.fields} != _EXTRA_FIELDS:
        raise CaptureContractError("REQUEST_NOT_ALLOWLISTED")
    if not request.IsInitialized():
        raise CaptureContractError("REQUEST_INCOMPLETE")
