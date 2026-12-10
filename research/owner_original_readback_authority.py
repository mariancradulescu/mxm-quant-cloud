"""Owner-scoped original-money readback, including explicit main dispatch.
This does not extend any other study's push-only authority.
"""
import os
from .decode import need
from . import owner_v3_current_residual as residual

def authority():
    need(os.environ.get('GITHUB_REPOSITORY')=='mariancradulescu/mxm-quant-cloud' and
        os.environ.get('GITHUB_EVENT_NAME') in ('push','workflow_dispatch') and
        os.environ.get('GITHUB_REF')=='refs/heads/main' and os.environ.get('GITHUB_ACTOR_ID')=='322088485' and
        os.environ.get('GITHUB_RUN_ATTEMPT')=='1' and not any(os.environ.get(k) for k in residual.DENIED),
        'ORIGINAL_READBACK_OWNER_MAIN_EXPLICIT_AUTHORITY')
