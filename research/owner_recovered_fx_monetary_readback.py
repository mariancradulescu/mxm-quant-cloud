"""Separate-runner arithmetic and causal fill attribution from public operands.
No protected candidate ledger, decryption, native replay, broker or authentication.
"""
import argparse, collections, hashlib, os, subprocess
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import monetary_audit_projection as money
REG=Path("ops/recovered-fx-monetary-readback-20261211.json")
STUDY="OWNER_RECOVERED_FX_MONETARY_READBACK_1"
OUT=Path("evidence/recovered-fx-monetary-readback")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["Candidate"]==dict(Id=16529688071,Run=48799235398,Sha256="26e15bb2a4591f1c14e7684ca0f3295e51fcb951ce64fd05a5398674fba1d8e5") and
        p["Baseline"]==dict(Id=16506328329,Run=48756227619,Sha256="bc2a9e832acf5e15918e35eaa9dde98731c2fe0ba40848bc4017582e5e1b5a96") and
        p["Policies"]==["CONTEXT_EXPANDING_FLAT_UTILITY_RISK","CONTEXT_EXPANDING_REGIME_UTILITY_RISK"] and p["Costs"]==[0,2] and
        p["Source"]=="CURRENT_EXPOSED" and p["ExpectedMatchedScores"]==21456 and p["FailedRun"]==48791594122 and
        p["CapitalPerAlternativeEur"]==300 and p["OriginalPoliciesReplayed"]==p["NativePortfoliosReevaluated"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["CloudActivated"] and not p["RawPricesPublished"] and not p["IndependentConfirmation"],"FX_MONEY_READBACK_SCOPE")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    for key in ("Candidate","Baseline"):
        pin=p[key];root=work/key.lower()
        verified_download(pin["Id"],pin["Run"],pin["Sha256"],root)
        subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=root,stdout=subprocess.DEVNULL,check=True)
    s=read(work/"candidate"/"summary.json")
    raw=(work/"candidate"/"summary.json").read_bytes()
    blob=hashlib.sha1(b"blob "+str(len(raw)).encode()+b"\0"+raw).hexdigest()
    need(blob==p["CandidateSummaryBlob"] and s["CompleteStudy"] and s["MatchedScores"]==p["ExpectedMatchedScores"] and
        len(s["Books"])==4 and all(b["MonetaryProjectionStatus"]=="VALIDATED" for b in s["Books"]),"FX_MONEY_READBACK_CANDIDATE")
    original_index=work/"baseline"/p["Source"]/"scores-index.json"
    need(read(original_index)==read(work/"candidate"/"frozen-scores-index.json") and
        sum(x["Rows"] for x in read(original_index))==p["ExpectedMatchedScores"],"FX_MONEY_READBACK_FROZEN_SCORES")
    write(work/"binding.json",dict(RegistrationSha256=sha(REG),CandidateSummarySha256=sha(work/"candidate"/"summary.json"),
        BaselineSummarySha256=sha(work/"baseline"/"summary.json"),FrozenScoresIndexSha256=sha(original_index),
        OriginalActionsArchivesVerified=True,NoCandidateProtectedLedgerAccess=True))
def verify(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"FX_MONEY_READBACK_NO_CREDENTIALS")
    b=read(work/"binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["CandidateSummarySha256"]==sha(work/"candidate"/"summary.json") and
        b["BaselineSummarySha256"]==sha(work/"baseline"/"summary.json"),"FX_MONEY_READBACK_BINDING")
    candidate=read(work/"candidate"/"summary.json");reports=[]
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    for policy in p["Policies"]:
        for cost in p["Costs"]:
            declared=next(x for x in candidate["Books"] if x["Policy"]==policy and x["Cost"]==cost)
            root=work/"candidate"/"audit"/(policy+"-S"+str(cost))
            recalculated=money.verify(root);receipt=read(root/"receipt.json")
            original_path=work/"baseline"/p["Source"]/("book-"+policy+"-S"+str(cost)+".json")
            old=read(original_path)
            need(sha(original_path)==declared["OriginalBookSha256"] and
                sha(root/"receipt.json")==declared["MonetaryAudit"]["ReceiptSha256"] and
                receipt["BookSha256"]==declared["CandidateBookSha256"],"FX_MONEY_READBACK_BOOK_HASH")
            need(old["Policy"]==policy and old["Cost"]==cost and
                recalculated==declared["MonetaryAudit"]["Report"],"FX_MONEY_READBACK_ARITHMETIC_EXACT")
            orig={x["PositionId"]:x for x in old["Closed"]};now={x["PositionId"]:x for x in receipt["Closed"]}
            need(len(orig)==len(old["Closed"]) and len(now)==len(receipt["Closed"]),"FX_MONEY_READBACK_EPISODE_ID")
            changed=[]
            fields="OpenedAt ClosedAt Units GrossEur SpreadEur SlippageEur ConversionEur CommissionsEur FinancingEur NetEur Reason"
            for ident in sorted(orig.keys()&now.keys()):
                a={k:orig[ident][k] for k in fields.split()};c={k:now[ident][k] for k in fields.split()}
                if a!=c:changed.append(dict(ModelId=ident,Before=a,After=c,DeltaNetEur=c["NetEur"]-a["NetEur"]))
            prior=sum(x["NetEur"] for x in orig.values());net=sum(x["NetEur"] for x in now.values())
            need(money.close(prior,declared["OriginalClosedNetEur"]) and money.close(net,recalculated["ClosedNetEur"]) and
                money.close(net-prior,declared["DeltaClosedNetEur"]),"FX_MONEY_READBACK_NET_DELTA")
            common=sum(x["DeltaNetEur"] for x in changed)
            added=sum(now[i]["NetEur"] for i in now.keys()-orig.keys());removed=sum(orig[i]["NetEur"] for i in orig.keys()-now.keys())
            need(money.close(common+added-removed,net-prior),"FX_MONEY_READBACK_ATTRIBUTION_BRIDGE")
            clocks=money.rows(root,"money-audit-clocks-"+policy+"-S"+str(cost),receipt["NativeBinding"]["ClocksIndexSha256"])
            newclocks={x["At"]:x for x in clocks};oldclocks={x["At"]:x for x in old["Curve"]}
            need(len(newclocks)==len(clocks) and len(oldclocks)==len(old["Curve"]),"FX_MONEY_READBACK_CLOCK_ID")
            points=[]
            for point in declared["PointComparison"]:
                at=point["At"];c=newclocks.get(at);a=oldclocks.get(at)
                need((point["Before"] is None)==(a is None) and (point["After"] is None)==(c is None) and
                    (a is None or point["Before"]["ConditionalEquityEur"]==a["ConditionalEquityEur"]) and
                    (c is None or point["After"]["ConditionalEquityEur"]==c["ConditionalEquityEur"]),"FX_MONEY_READBACK_POINT")
                points.append(dict(At=at,OriginalFinalizedAtPoint=a is not None,CandidateFinalizedAtPoint=c is not None,
                    BeforeEquityEur=None if a is None else a["ConditionalEquityEur"],AfterEquityEur=None if c is None else c["ConditionalEquityEur"],
                    BeforeCashEur=None if a is None else a["CashEur"],AfterCashEur=None if c is None else c["CashEur"],
                    AfterHeld=None if c is None else len(c["Held"]),AfterPending=None if c is None else len(c["Pending"]),
                    AfterPeakEur=None if c is None else c["ObservedPeakEur"],AfterRiskBudgetPeakEur=None if c is None else c["RiskBudgetPeakEur"],
                    AfterHistoryMissing=None if c is None else c["PeakEvidence"]["MissingSampledHistory"]))
            reports.append(dict(Policy=policy,Cost=cost,Arithmetic=recalculated,OriginalNetEur=prior,CandidateNetEur=net,DeltaNetEur=net-prior,
                ChangedCommonEpisodes=changed,AddedEpisodeIds=sorted(now.keys()-orig.keys()),RemovedEpisodeIds=sorted(orig.keys()-now.keys()),
                OriginalUnknownEquityClocks=sum(x["ConditionalEquityEur"] is None for x in old["Curve"]),
                CandidateUnknownEquityClocks=recalculated["UnknownFinalizedEquityClocks"],
                CandidateClockCount=len(newclocks),OriginalClockCount=len(oldclocks),
                ClockIdsAdded=len(newclocks.keys()-oldclocks.keys()),ClockIdsRemoved=len(oldclocks.keys()-newclocks.keys()),
                ExactPointReadback=points,
                OriginalManagement=[money.subset(x,money.MANAGEMENT) for x in old["NativeManagementReceipts"]],
                CandidateManagement=receipt["Management"],OpportunityChanges=declared["OpportunityChanges"],
                NoNativePortfolioReevaluation=True,NoCandidateProtectedLedgerAccess=True))
            write(OUT/"completed-books.json",dict(Study=STUDY,CompleteReadback=False,Reports=reports,IndependentConfirmation=False))
    write(OUT/"summary.json",dict(Study=STUDY,Registration=read(REG),Binding=b,Reports=reports,
        MatchedScores=p["ExpectedMatchedScores"],ArithmeticRecalculatedFromPublicOperands=True,NoCandidateProtectedLedgerAccess=True,
        Scope="Separate executive runner, not independent auditor acceptance, raw-source redecode or historical monetary certification.",
        NativePortfoliosReevaluated=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False,
        HistoricalBrokerConversionCertified=False,ContinuousDrawdownCertified=False))
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    print("RECOVERED_FX_MONETARY_READBACK_FOUR_BOOKS_VALIDATED",flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","verify"]);a.add_argument("--work",type=Path);v=a.parse_args();check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="verify":verify(v.work)
    else:print("RECOVERED_FX_MONETARY_READBACK_PINS_OK")
