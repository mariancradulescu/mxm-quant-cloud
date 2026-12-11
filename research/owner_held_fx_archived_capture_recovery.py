"""Recover exact already captured official packets after summary contract error.
No broker credentials, authentication, new source requests or original result changes.
"""
import argparse, os
from pathlib import Path
from decimal import Decimal
from . import owner_held_fx_bridge_recovery as bridge
from . import owner_eer1_source as custody
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/held-fx-archived-capture-recovery-20261211.json")
STUDY="OWNER_HELD_FX_ARCHIVED_CAPTURE_RECOVERY_1"
OLD=48777995800
PLAN=[16518279182,OLD,"9d8217e5749438427dde636e3209d995e1fce80fafb4f803ecbc1d1bae94381f"]
CAPTURE=[16519649731,OLD,"55ea39142c1cce4de4795d25190077f394468fb099dd6ac1b678ce38095e29a4"]
FAILURE=[16519173743,OLD,"b05457962e950aa664fb1f359df8208c90b1bf0e3f738370a8d4842ec41ed8b0"]
def check():
    bridge.selftest()
    p=read(REG)
    need(p==dict(Study=STUDY,OriginalRun=OLD,OriginalRevision="f976d71dd01c826ef98f68c86a94be9e5e12c2db",
        FailedJob=149960391723,Failure="KEYERROR_REGISTRYROWS_SUMMARY_FIELD",Plan=PLAN,Capture=CAPTURE,FailureReceipt=FAILURE,
        NewBrokerRequests=0,AuthenticationRepeated=False,RefreshAuthorized=False,Orders=0,CloudActivated=False,
        HistoricalBrokerConversionCertified=False),"HELD_FX_ARCHIVED_REGISTRATION")
    return p

def no_broker_credentials():
    need(not any(os.environ.get(k) for k in ("R3_CTRADER_CLIENT_ID","R3_CTRADER_CLIENT_SECRET","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),
        "HELD_FX_ARCHIVED_CREDENTIAL_SEPARATION")

def restore():
    bridge.owner();p=check();no_broker_credentials()
    verified_download(*PLAN,bridge.PLAN)
    verified_download(*CAPTURE,bridge.OUT)
    work=Path(os.environ["RUNNER_TEMP"])/"held-fx-failure-receipt"
    verified_download(*FAILURE,work)
    need(sha(work/"capture-receipt.json")==sha(bridge.OUT/"receipt.json"),"HELD_FX_FAILURE_CAPTURE_RECEIPT_PARITY")
    bridge.verify(str(CAPTURE[0]),CAPTURE[2],str(OLD),retain_valuation=True)
    s=read(bridge.PUBLIC/"summary.json")
    need(s["CaptureRun"]==str(OLD) and s["RegistryRowsScanned"]==3068616 and s["ValuationReceipt"] is not None and
        s["Orders"]==0 and not s["CloudActivated"],"HELD_FX_ARCHIVED_SUMMARY")
    write(bridge.PUBLIC/"archive-recovery.json",dict(Study=STUDY,OriginalRun=OLD,OriginalRevision=p["OriginalRevision"],
        FailedJob=p["FailedJob"],OriginalCapture=CAPTURE,OriginalPlan=PLAN,FailureReceipt=FAILURE,
        OriginalCaptureReceiptSha256=sha(bridge.OUT/"receipt.json"),RegistrationSha256=sha(REG),NewBrokerRequests=0,
        AuthenticationRepeated=False,RefreshAttempted=False,Orders=0,CloudActivated=False))

def readback(artifact,digest,public_artifact,public_digest,valuation_artifact,valuation_digest):
    bridge.owner();p=check();no_broker_credentials()
    run=os.environ["GITHUB_RUN_ID"]
    bridge.readback(artifact,digest,public_artifact,public_digest)
    dest=Path("evidence/held-fx-bridge-recovery")
    work=Path(os.environ["RUNNER_TEMP"])/"held-fx-distinct-readback";report=read(dest/"summary.json")
    need(report["CaptureRun"]==str(OLD) and report["ValuationReceipt"] is not None,"HELD_FX_ARCHIVED_REPORT")
    archive=read(work/"public"/"archive-recovery.json")
    need(archive["RegistrationSha256"]==sha(REG) and archive["OriginalCapture"]==CAPTURE and
        archive["NewBrokerRequests"]==0 and not archive["AuthenticationRepeated"],"HELD_FX_ARCHIVED_RECEIPT")
    verified_download(int(valuation_artifact),int(run),valuation_digest,work/"valuation")
    ref=read(work/"valuation"/"receipt.json")
    need(ref==report["ValuationReceipt"],"HELD_FX_VALUATION_RECEIPT")
    v=custody.unpack(work/"valuation",ref,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),run)
    need(v["RunId"]==run and v["CaptureRun"]==str(OLD) and v["CaptureArtifact"]==CAPTURE[0] and
        v["CaptureArchiveSHA256"]==CAPTURE[2] and v["PlanSha256"]==report["PlanSha256"] and
        v["SourceSha256"]==bridge.check()["SourceSha256"] and v["Orders"]==0 and
        not v["HistoricalBrokerConversionCertified"] and not v["CloudActivated"],"HELD_FX_VALUATION_PROVENANCE")
    complete=[r for r in report["Reports"] if r["CompleteConditionalRoute"]]
    need([x["At"] for x in v["Clocks"]]==[x["At"] for x in complete],"HELD_FX_VALUATION_CLOCKS")
    for row,expected in zip(v["Clocks"],complete):
        prices={}
        for c in row["Components"]:
            q=next(x for x in expected["Components"] if x["Symbol"]==c["Symbol"] and x["Side"]==c["Side"])
            need(c["ObservedAt"]==q["ObservedAt"] and 0<=row["At"]-c["ObservedAt"]<=30000 and
                type(c["Raw"]) is int and c["Raw"]>0 and q["Status"]=="SUPPORTED","HELD_FX_VALUATION_COMPONENT")
            prices[c["Symbol"],c["Side"]]=c["Raw"]
        need(len(prices)==4 and all(prices[n,"ASK"]>=prices[n,"BID"] for n in bridge.NAMES),"HELD_FX_VALUATION_PAIR")
        credit=Decimal(prices["USDJPY","BID"])/prices["EURJPY","ASK"]
        debit=Decimal(prices["USDJPY","ASK"])/prices["EURJPY","BID"]
        need(0<credit<=debit,"HELD_FX_VALUATION_DIRECTION")
    (dest/"archive-recovery.json").write_bytes((work/"public"/"archive-recovery.json").read_bytes())
    (dest/"capture-receipt.json").write_bytes((work/"public"/"capture-receipt.json").read_bytes())
    write(dest/"valuation-readback.json",dict(Study=STUDY,Run=run,OriginalCaptureRun=OLD,
        ValuationArtifact=int(valuation_artifact),ValuationArchiveSHA256=valuation_digest,
        ValuationReceipt=ref,ConditionalClocks=len(complete),ProtectedWitnessDistinctRunnerVerified=True,
        NewBrokerRequests=0,AuthenticationRepeated=False,OriginalBooksChanged=False,RecoveredMarksApplied=False,
        HistoricalBrokerConversionCertified=False,PortfolioEvaluated=False,Orders=0,CloudActivated=False))
    print("HELD_FX_ARCHIVE_RECOVERED_CONDITIONAL_CLOCKS",len(complete),flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","restore","readback"])
    for k in ("artifact","digest","public-artifact","public-digest","valuation-artifact","valuation-digest"):a.add_argument("--"+k)
    v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="restore":restore()
    else:readback(v.artifact,v.digest,v.public_artifact,v.public_digest,v.valuation_artifact,v.valuation_digest)
