"""One source recovery session; safe stage and official response evidence.
Uses existing authenticated original-account guard, no token rotation.
No raw authentication requests or account identifiers in public receipts.
"""
import argparse,json,os,time
from pathlib import Path
from . import owner_annual_context_m15_tick_extension as original
from . import source_history_universe as src
from . import owner_eer1_source as custody
from . import owner_readonly_auth as auth
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from .ctrader_proto import OpenApiCommonMessages_pb2 as common
from .p05_safe_transport import P05ReadOnlyTransport
from .custody_new import checked_public
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need
from .guard import require_read_only_request
REG=Path("ops/annual-auth-cause-recovery-20261208.json")
OUT=Path("annual-recovery")
MANUAL_REQUEST=Path("ops/annual-manual-view-collection-request-20261209.json")
MANUAL_REGISTRATION={"Purpose":"OWNER_MANUAL_VIEW_GRANT_ANNUAL_M15_TICK_UNCOLLECTED_PARTITIONS",
    "PriorAuthDeniedRun":48053883124,"Scope":"accounts","OriginalPartitions":[0,1,2],
    "RefreshAuthorized":False,"PairMigrationCompleted":False,"Orders":0,"CloudActivated":False}
def manual_request():
    need(read(MANUAL_REQUEST)==MANUAL_REGISTRATION,"MANUAL_VIEW_REQUEST_BINDING")
def require_manual_view(response):
    need(type(response) is m.ProtoOAGetAccountListByAccessTokenRes and response.HasField("permissionScope") and
        response.permissionScope==e.SCOPE_VIEW,"MANUAL_VIEW_SCOPE_UNPROVEN")
STAGES={"ProtoOAApplicationAuthReq":"APPLICATION","ProtoOAGetAccountListByAccessTokenReq":"ACCESS_TOKEN_ACCOUNT_LIST","ProtoOAAccountAuthReq":"ORIGINAL_ACCOUNT_AUTH"}
OFFICIAL_CODES=frozenset(("OA_AUTH_TOKEN_EXPIRED","CH_ACCESS_TOKEN_INVALID","ACCOUNT_NOT_AUTHORIZED","RET_NO_SUCH_LOGIN","RET_ACCOUNT_DISABLED","CH_CLIENT_AUTH_FAILURE","CH_CLIENT_NOT_AUTHENTICATED","CH_CLIENT_ALREADY_AUTHENTICATED","CONNECTIONS_LIMIT_EXCEEDED","TIMEOUT_ERROR","CANT_ROUTE_REQUEST","BLOCKED_PAYLOAD_TYPE","FRAME_TOO_LONG","INVALID_REQUEST","ALREADY_LOGGED_IN"))
LOCAL_CODES=frozenset(("APPLICATION_AUTH_FAILED","TOKEN_INVALID_OR_EXPIRED","UNKNOWN_EXPLICIT_PERMISSION_SCOPE","ACCOUNT_BINDING_FAILED","ACCOUNT_AUTH_FAILED","ANNUAL_ORIGINAL_ACCOUNT"))
def response_receipt(response):
    kind=type(response).__name__
    allowed=(m.ProtoOAApplicationAuthRes,m.ProtoOAGetAccountListByAccessTokenRes,m.ProtoOAAccountAuthRes,m.ProtoOAErrorRes,common.ProtoErrorRes)
    row=dict(ResponseType=kind if type(response) in allowed else "UNEXPECTED_RESPONSE_TYPE",
        OfficialCode=None,Initialized=bool(response.IsInitialized()) if type(response) in allowed else False)
    if type(response) in (m.ProtoOAErrorRes,common.ProtoErrorRes):
        row["OfficialCode"]=response.errorCode if response.errorCode in OFFICIAL_CODES else "UNRECOGNIZED_OR_UNDISCLOSED"
    if type(response) is m.ProtoOAGetAccountListByAccessTokenRes:
        row["PermissionScope"]=("VIEW" if response.permissionScope==e.SCOPE_VIEW else "TRADE_CAPABLE" if response.permissionScope==e.SCOPE_TRADE else "UNRECOGNIZED") if response.HasField("permissionScope") else "NOT_ATTESTED"
    return row
class ObservedAuth:
    def __init__(self,t,manual_view=False):
        self.t=t;self.rows=[];self.manual_view=manual_view
    def request(self,q):
        require_read_only_request(q)
        need(type(q).__name__ in STAGES and len(self.rows)<3,"AUTH_RECOVERY_REQUEST_LIMIT")
        row=dict(Stage=STAGES[type(q).__name__],ResponseType=None,OfficialCode=None)
        self.rows.append(row)
        try:
            r=self.t.request(q);row.update(response_receipt(r))
            if self.manual_view and type(q) is m.ProtoOAGetAccountListByAccessTokenReq and type(r) is m.ProtoOAGetAccountListByAccessTokenRes:
                require_manual_view(r)
            return r
        except Exception as exc:
            row["TransportExceptionType"]=type(exc).__name__
            raise
def check():
    p=read(REG);original.check()
    need(p["Study"]=="OWNER_ANNUAL_AUTH_CAUSE_RECOVERY_1" and p["FailedRun"]==48044502949 and p["FailedPartitions"]==[0,1,2] and p["MaxAuthenticationRequests"]==3 and p["Orders"]==0 and not p["RefreshAuthorizedInThisRun"] and not p["CloudActivated"],"AUTH_RECOVERY_SCOPE")
    # Verify categorical disclosure even when arbitrary descriptions are present.
    r=m.ProtoOAErrorRes(errorCode="OA_AUTH_TOKEN_EXPIRED",description="NEVER_PUBLISH")
    a=response_receipt(r)
    need(a["OfficialCode"]=="OA_AUTH_TOKEN_EXPIRED" and "NEVER_PUBLISH" not in json.dumps(a),"AUTH_SAFE_ERROR")
    r.errorCode="UNRECOGNIZED_SECRET_LIKE_CODE"
    need(response_receipt(r)["OfficialCode"]=="UNRECOGNIZED_OR_UNDISCLOSED","AUTH_SAFE_UNKNOWN")
    return p
def check_manual_view():
    check()
    for scope in (e.SCOPE_VIEW,e.SCOPE_TRADE,None):
        response=m.ProtoOAGetAccountListByAccessTokenRes()
        if scope is not None:response.permissionScope=scope
        accepted=False
        try:require_manual_view(response);accepted=True
        except Exception:pass
        need(accepted==(scope==e.SCOPE_VIEW),"MANUAL_VIEW_SCOPE_CONTROL")
    print("MANUAL_VIEW_SCOPE_CONTROL_PASS",flush=True)
def capture(manual_view=False,require_view=False):
    p=check();reg=original.check()
    if manual_view:
        manual_request()
        need(os.environ.get("GITHUB_ACTOR_ID")=="322088485","MANUAL_VIEW_OWNER_ID")
        need(not any(os.environ.get(k) for k in ("R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1",
            "R3_GITHUB_OAUTH_WRITER_APP_ID","R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY")),"MANUAL_VIEW_CREDENTIAL_SEPARATION")
    need(os.environ["GITHUB_EVENT_NAME"]=="push" and os.environ["GITHUB_REF"]=="refs/heads/main" and
        os.environ["GITHUB_RUN_ATTEMPT"]=="1" and os.environ["GITHUB_ACTOR"]=="mariancradulescu","AUTH_RECOVERY_OWNER_EVENT")
    run=os.environ["GITHUB_RUN_ID"];recipient=checked_public(Path("new-recipient-output"),run)
    OUT.mkdir(exist_ok=True)
    t=P05ReadOnlyTransport(response_timeout=20);observed=ObservedAuth(t,manual_view or require_view)
    receipt=dict(Study=p["Study"],RunId=run,FailedRun=p["FailedRun"],AuthRequests=observed.rows,
        AccountAuthenticated=False,CompletedPartitions=[],HistoricalRequests=0,RefreshAttempted=False,
        RawAuthPayloadPublished=False,Orders=0,CloudActivated=False)
    if manual_view:receipt.update(ManualOwnerViewGrant=True,ProviderViewScopeVerified=False,PairMigrationCompleted=False)
    if require_view:receipt.update(PairOnlyViewRequired=True,ProviderViewScopeVerified=False)
    dest=OUT/"auth-diagnostic.json"
    try:
        try:
            account=auth.authenticate(observed)
            need(src.original_account(account),"ANNUAL_ORIGINAL_ACCOUNT")
            receipt["AccountAuthenticated"]=True
            if manual_view or require_view:receipt["ProviderViewScopeVerified"]=True
        except Exception as exc:
            receipt["FailureType"]=type(exc).__name__
            receipt["LocalCode"]=str(exc) if str(exc) in LOCAL_CODES else "DETAIL_WITHHELD"
            # No additional partition attempts or history if authentication fails.
            print("ANNUAL_AUTH_DIAGNOSTIC",json.dumps(receipt,sort_keys=True),flush=True)
            return
        write(dest,receipt)
        for index in p["FailedPartitions"]:
            src.MAX_REQUESTS=1000;j=src.Journal(t,account);j.deadline=time.monotonic()+2400
            rows=[];failure=None
            try:rows=original.collect(j,account,reg,index)
            except Exception as exc:failure=type(exc).__name__
            folder=OUT/f"annual-extension-part-{index}";folder.mkdir()
            ref=custody.seal(folder/f"part-{index}.sealed",dict(Study=reg["Study"],RunId=run,Partition=index,
                RegistrationSha256=sha(original.REG),Rows=rows,Packets=j.packets,LocalFailureClass=failure,
                Orders=0,CloudActivated=False,OutcomesScored=0),recipient,run)
            write(folder/f"receipt-{index}.json",dict(Study=reg["Study"],RunId=run,Partition=index,
                RegistrationSha256=sha(original.REG),Sealed=ref,Requests=len(j.packets),CaptureCompleted=failure is None,
                Orders=0,CloudActivated=False))
            receipt["HistoricalRequests"]+=len(j.packets)
            if failure is not None or j.halted:
                receipt["CollectionInterruptedAtPartition"]=index;receipt["CollectionFailureType"]=failure
                break
            receipt["CompletedPartitions"].append(index);write(dest,receipt)
    finally:
        t.close();write(dest,receipt)
def require_pair_view_receipt(receipt):
    need(receipt.get("PairOnlyViewRequired") is True,"PAIR_VIEW_REQUIREMENT_NOT_ATTESTED")
    if receipt.get("AccountAuthenticated"):
        need(receipt.get("ProviderViewScopeVerified") is True and
            any(x.get("Stage")=="ACCESS_TOKEN_ACCOUNT_LIST" and x.get("PermissionScope")=="VIEW"
                for x in receipt.get("AuthRequests",[])) and
            not any(x.get("PermissionScope") in ("TRADE_CAPABLE","NOT_ATTESTED","UNRECOGNIZED")
                for x in receipt.get("AuthRequests",[])),"PAIR_VIEW_READBACK_UNPROVEN")

def verify(manual_view=False,require_view=False):
    receipt=read(OUT/"auth-diagnostic.json")
    if require_view:require_pair_view_receipt(receipt)
    if manual_view:
        manual_request()
        need(receipt.get("ManualOwnerViewGrant") is True and receipt.get("PairMigrationCompleted") is False and
            (not receipt["AccountAuthenticated"] or receipt.get("ProviderViewScopeVerified") is True and
             any(x.get("Stage")=="ACCESS_TOKEN_ACCOUNT_LIST" and x.get("PermissionScope")=="VIEW" for x in receipt["AuthRequests"])),"MANUAL_VIEW_READBACK_BINDING")
    need(receipt["RunId"]==os.environ["GITHUB_RUN_ID"] and receipt["Study"]==check()["Study"] and
        len(receipt["AuthRequests"])<=3 and receipt["Orders"]==0 and not receipt["CloudActivated"] and
        not receipt["RefreshAttempted"],"AUTH_RECOVERY_RECEIPT")
    original.PUBLIC.mkdir(exist_ok=True)
    write(original.PUBLIC/"auth-diagnostic.json",receipt)
    if not receipt["AccountAuthenticated"]:
        print("ANNUAL_AUTH_REJECTED_NO_HISTORY",flush=True);return
    if receipt["CompletedPartitions"]!=[0,1,2]:
        print("ANNUAL_PARTIAL_PACKETS_RETAINED_NOT_CERTIFIED",flush=True);return
    original.PARTS=OUT
    original.verify()
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","capture","verify","check-manual-view","capture-manual-view","verify-manual-view","verify-pair-view"]);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="capture":capture()
    elif v.stage=="verify":verify()
    elif v.stage=="check-manual-view":check_manual_view()
    elif v.stage=="capture-manual-view":capture(manual_view=True)
    elif v.stage=="verify-pair-view":verify(require_view=True)
    else:verify(manual_view=True)
