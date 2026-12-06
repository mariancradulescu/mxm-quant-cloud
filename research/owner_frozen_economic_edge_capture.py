"""Original terminal readback, not policy replay. Reuse existing custody restoration."""
import argparse,gzip,json,os,subprocess
from decimal import Decimal as D,localcontext
from pathlib import Path
from .decode import need
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha,seal_files
from .custody import unseal_new
from .owner_frozen_risk_decimal_oracle import blob
from . import owner_frozen_risk_equity_stage_readback as original
from . import owner_frozen_lifecycle_cause_readback as lifecycle

STUDY="OWNER_FROZEN_ECONOMIC_EDGE_CAPTURE_1"
REG=Path("ops/frozen-economic-edge-capture-20261206.json")
OUT=Path("evidence/frozen-economic-edge-capture")
SOURCE_COMMIT="88089720c186bc0af868568e04d4bd9c7dbd01c7"
SOURCE_RUN="47703042482"
RISK_SHA="cdd5a26560cb54f88d6a8cb61cb154c8f2d256e1a3707cdd20ebc3121478377b"
BASELINES={(0,0):("7e30b0c392e37e452c10df8caeb2b4946726f75b","f0625cfd10b74549abe2a0c18cd56bb8ec90552a"),
 (0,1):("63c4721d2633c86f941f5a0b119d876acae15aa4","7f648c314299c1150b5c40fc5b42d1bbd4a6c114"),
 (2,0):("a85e15ddc6c647c8f353f725f1173329193c21f0","97d8534576d0c3a10c37ec2b980f95eb2d7c533b"),
 (2,1):("7a454d4ee3c0104a429c21865718205262631d55","db4273da2e933b9ceda3f97fac609aa7dd247531")}

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceSha256"]==original.SOURCE and p["ProtocolSha256"]==original.PROTOCOL and
        p["SourceRiskCommit"]==SOURCE_COMMIT and p["RiskWitnessSha256"]==RISK_SHA and
        p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"],
        "EDGE_REGISTRATION")

def restore(work,cost,book):
    lifecycle.restore(work,cost,book)
    ref,b=BASELINES[cost,book]
    raw=original.get("evidence/frozen-lifecycle-cause-readback/summary.json",ref)
    need(blob(raw)==b,"EDGE_BASELINE_BLOB")
    (work/"management-baseline.json").write_bytes(raw)
    root="evidence/authentic-funding-equity-source/protected"
    raw=original.get(root+"/checkpoint-receipt.json",SOURCE_COMMIT)
    need(blob(raw)=="9b1e90cad95c6d4e57473ccb0945262431731488","EDGE_RISK_RECEIPT_BLOB")
    p=json.loads(raw);cipher=original.get(root+"/manifest.sealed",SOURCE_COMMIT)
    need(original.digest(cipher)==p["ManifestCipherSha256"]=="64f5855e48e509145431a14210d3fbee11db26faa39f83198070bbadb3e93a1a","EDGE_RISK_MANIFEST_SHA")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    m=json.loads(gzip.decompress(unseal_new(cipher,key,SOURCE_RUN)))
    need(m=={k:v for k,v in p.items() if k!="ManifestCipherSha256"} and m["Complete"] and m["RunId"]==SOURCE_RUN and
        m["Study"]=="OWNER_AUTHENTIC_FUNDING_EQUITY_SOURCE_1" and m["SourceSha256"]==original.SOURCE and m["ProtocolSha256"]==original.PROTOCOL and
        m["Orders"]==0 and not m["CloudActivated"],"EDGE_RISK_MANIFEST")
    row=next(x for x in m["Files"] if x["Path"]=="reconstructed-risk-witnesses.json")
    need(row["Sha256"]==RISK_SHA,"EDGE_RISK_WITNESS_SHA")
    lifecycle.restore_file(lambda name:original.get(root+"/"+name,SOURCE_COMMIT),row,work/"expected-risk.json",key,SOURCE_RUN)

def risk_bridge(work,private,cost,book):
    with localcontext() as c:
        c.prec=100
        expected=[x for x in read(work/"expected-risk.json") if x["Cost"]==cost and x["Id"]==original.BOOKS[book]]
        trips={x["PositionId"]:x for x in private["RiskTrips"]}
        rows={x["PositionId"]:x for x in private["Episodes"]}
        need(len(trips)==len(expected)==original.PINS[cost][3][book] and set(trips)=={x["PositionId"] for x in expected},"EDGE_RISK_ROSTER")
        out=[]
        for x in expected:
            pid=x["PositionId"];t=trips[pid];r=rows[pid];v=t["Integrated"];e=t["EconomicEntry"]
            need(x["ReservedRiskEur"]==e["ReservedRiskEur"]==r["Risk"] and x["OriginalFill"]["At"]==t["OpenAt"] and
                x["OriginalFill"]["Units"]==t["Units"] and r["Net"] is not None,"EDGE_RISK_IDENTITY")
            # Mathematical accounting bridge of serialized decimal quantities.
            # No claim that Python prec=100 emulates arbitrary System.Decimal.
            actual={"GrossLoss":-t["GrossEur"],"Spread":v["SpreadEur"],"Slippage":v["SlippageEur"],"Conversion":v["ConversionEur"],"Fees":v["CommissionsEur"]}
            anticipated={"GrossLoss":x["ExpectedStopGrossLossEur"],"Spread":x["ExpectedSpreadEur"],"Slippage":x["ExpectedSlippageEur"],"Conversion":x["ExpectedConversionEur"],"Fees":x["ExpectedFeesEur"]}
            delta={k:D(actual[k])-D(anticipated[k]) for k in actual}
            actual_explicit=sum((D(actual[k]) for k in ("Spread","Slippage","Conversion","Fees")),D(0))
            actual_finance=D(r["Net"])-D(t["GrossEur"])+actual_explicit
            debit=D(x["ReservedFundingEur"]);bracket=D(x["ExpectedBracketRiskEur"]);reserve=D(r["Risk"])
            excess=-D(r["Net"])-reserve
            arithmetic=sum(delta.values(),D(0))-actual_finance-(reserve-bracket)
            out.append(dict(PositionId=pid,Actual=actual,Anticipated=anticipated,ActualMinusAnticipated=delta,
                RequestedUnits=r["RequestedUnits"],FilledUnits=r["Units"],PartialReduction=r["Partial"],StopExecution=t.get("StopExecution"),
                ReservedFunding=debit,RealizedFundingSignedResidual=actual_finance,Bracket=bracket,Reserve=reserve,
                Multiplier=x["Multiplier"],ImpliedGapReserve=x["ImpliedGapReserveEur"],ExpectedComponentIdentityResidual=bracket-sum(map(D,anticipated.values()),D(0)),
                ExactMathematicalOverrun=excess,OriginalNativeOverrun=x["OverrunEur"],OverrunNativeMinusExact=D(x["OverrunEur"])-excess,
                BridgeArithmetic=arithmetic,BridgeResidual=excess-arithmetic,ExplicitGapIndependentlyCertified=False,CausalAttributionCertified=False))
        totals={k:sum((x["ActualMinusAnticipated"][k] for x in out),D(0)) for k in ("GrossLoss","Spread","Slippage","Conversion","Fees")}
        return dict(Occurrences=len(out),ActualMinusAnticipated=totals,SumBridgeResidual=sum((x["BridgeResidual"] for x in out),D(0)),
            NonzeroBridgeResiduals=sum(x["BridgeResidual"]!=0 for x in out),NoArbitraryTolerance=True,ExplicitGapIndependentlyCertified=False,CausalAttributionCertified=False),out

def evaluate(work,cost,book,dll):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"EDGE_NO_CREDENTIALS")
    b=read(work/"binding.json");need(sha(work/"checkpoint.json")==b["CheckpointSha256"]==lifecycle.CHECKPOINTS[cost,book][0] and
        sha(work/"expected-risk.json")==RISK_SHA,"EDGE_INPUT_SHA")
    name=original.BOOKS[book];dest=work/"native.json"
    subprocess.run(["dotnet",str(dll),str(work/"checkpoint.json"),name,str(cost),str(dest)],check=True)
    d=read(dest);private=read(Path(str(dest)+".private"));s=read(work/"summary.json");old=s["Books"][name]["Result"]
    baseline=read(work/"management-baseline.json")
    need(baseline["TerminalLedgerEventHash"]==d["TerminalLedgerEventHash"] and baseline["Id"]==d["Id"]==name and baseline["Cost"]==cost and
        d["Economics"]["Closed"]==old["Closed"] and d["OriginalPoliciesReplayed"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["CloudActivated"],
        "EDGE_ORIGINAL_POPULATION_BINDING")
    prior=baseline["Learning"]["Management"]
    need(sum(x["Rows"] for x in prior)==d["Management"]["Rows"],"EDGE_MANAGEMENT_POPULATION")
    previous_known=sum(x["KnownRemaining"] for x in prior)
    d["Management"]["OriginalGroups"]=prior;d["Management"]["OriginalKnownRemaining"]=previous_known
    d["Management"]["RecoveredDelta"]=d["Management"]["KnownRemaining"]-previous_known
    with localcontext() as c:
        c.prec=100
        d["OriginalEconomicComparison"]=dict(OriginalGross=old["ClosedGrossEur"],OriginalNet=old["ClosedNetEur"],
            NativeGross=d["Economics"]["GrossAll"]["Sum"],NativeNet=d["Economics"]["NetCommon"]["Sum"],
            GrossResidual=d["Economics"]["GrossAll"]["Sum"]-old["ClosedGrossEur"],
            NetResidual=d["Economics"]["NetCommon"]["Sum"]-old["ClosedNetEur"])
    bridge,individual=risk_bridge(work,private,cost,book)
    risk_path=work/"risk-bridge.json";write(risk_path,individual)
    OUT.mkdir(parents=True,exist_ok=True)
    sealed=seal_files([(Path(str(dest)+".private"),Path("economic-individual.json")),(risk_path,Path("risk-bridge.json"))],
        OUT/"protected",(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"],STUDY,original.SOURCE,protocol_sha=original.PROTOCOL)
    d.update(Study=STUDY,Binding=b,ManagementBaselineCommit=BASELINES[cost,book][0],RiskSourceCommit=SOURCE_COMMIT,
        IndividualRiskBridge=bridge,ProtectedEconomicSha256=sealed["Files"][0]["Sha256"],ProtectedRiskBridgeSha256=sealed["Files"][1]["Sha256"])
    write(OUT/"summary.json",d)

if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","restore","evaluate"]);p.add_argument("--work",type=Path)
    p.add_argument("--cost",type=int,choices=[0,2]);p.add_argument("--book",type=int,choices=[0,1]);p.add_argument("--dll",type=Path);a=p.parse_args()
    check()
    if a.stage=="restore":restore(a.work,a.cost,a.book)
    elif a.stage=="evaluate":evaluate(a.work,a.cost,a.book,a.dll)
