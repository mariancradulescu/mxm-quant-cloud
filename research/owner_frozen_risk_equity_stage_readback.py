"""Selective immutable result readback: no policy, trading, or broker execution."""
import argparse,gzip,hashlib,json,os,subprocess
from collections import Counter
from decimal import Decimal as D
from pathlib import Path
from .decode import need
from .custody import unseal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write

REPO="mariancradulescu/mxm-quant-cloud"
RUN="47651152113"
STUDY="MONETARY_INDEPENDENT_NET_COMPONENT_1"
BOOKS=("COMPONENT_NET_COMPLETE_PATH","COMPONENT_NET_RECONCILED_PATH")
SOURCE="6aff5270b394a4599ef64bd8531f861c5d540438dd93289046155ebd5810245d"
PROTOCOL="3d62b52a5823702dfc074ec859f2cd1977ad5a2d2c2edbd2feb3f0f4a6b2a86c"
PINS={
 0:("f8542c3a7bc48e53ede0666c68ec316be3c1b0b7","20d30c165c341e206e0dac7fd5944dc509265825bb72146b36451b5c76428699",
    "4d15ef975e46c3906de5aa0729e5fa878915020681090c8019ba805a14afb2b1",(3,4),284),
 2:("54366cd86064706dcbab2d53ae4eb4be0a23c6f3","61d6db66f30df84aa3161ed045b6f386b37cea653a7b946059b1f31e0e957927",
    "acb85111dc8f04aa77e033e2e630c95552d50d0e8b0e37fea5b4382a12dfa77f",(5,5),276)}
OUT=Path("evidence/frozen-risk-equity-stage-readback")
def digest(raw):return hashlib.sha256(raw).hexdigest()
def get(path,ref):
    need(os.environ.get("GITHUB_REPOSITORY")==REPO,"RISK_REPO_SCOPE")
    return subprocess.check_output(["gh","api","-H","Accept: application/vnd.github.raw+json",f"repos/{REPO}/contents/{path}?ref={ref}"])
def restore(work,cost):
    ref,resultsha,manifestsha,counts,n=PINS[cost]
    root=f"evidence/independent-net-component-S{cost}"
    cert=json.loads(get(root+"/bounded-custody-receipt.json",ref))
    need(cert["OriginalRun"]==int(RUN) and cert["Cost"]==cost and cert["OriginalPoliciesReplayed"]==0 and
         cert["AllMemberCrcVerified"] and cert["AllRemoteBlobSha256Verified"] and len(cert["Files"])==n and
         cert["Orders"]==0 and not cert["CloudActivated"],"RISK_CUSTODY_CERTIFICATE")
    by={x["Path"]:x for x in cert["Files"]}
    need(len(by)==n,"RISK_UNIQUE_MEMBER")
    def member(name):
        path=root+"/"+name
        row=by[path]
        raw=get(path,ref)
        need(len(raw)==row["Bytes"] and digest(raw)==row["Sha256"],"RISK_MEMBER_SHA")
        return raw
    public=json.loads(member("protected/checkpoint-receipt.json"))
    cipher=member("protected/manifest.sealed")
    need(public["ManifestCipherSha256"]==digest(cipher)==manifestsha,"RISK_MANIFEST_SHA")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    m=json.loads(gzip.decompress(unseal_new(cipher,key,RUN)))
    need(m=={k:v for k,v in public.items() if k!="ManifestCipherSha256"} and m["Complete"] and
         m["RunId"]==RUN and m["Study"]==STUDY and m["SourceSha256"]==SOURCE and m["ProtocolSha256"]==PROTOCOL and
         len(m["Files"])==m["ExpectedFiles"]==len({x["Path"] for x in m["Files"]}) and
         m["Orders"]==0 and not m["CloudActivated"],"RISK_MANIFEST_BINDING")
    row=next(x for x in m["Files"] if x["Path"]=="result.json")
    need(row["Sha256"]==resultsha and len(row["Parts"])==2,"RISK_MINIMAL_PART_ROSTER")
    work.mkdir(parents=True,exist_ok=False)
    h=hashlib.sha256();offset=0
    with (work/"result.json").open("xb") as target:
        for part in row["Parts"]:
            name=part["File"];need(Path(name).name==name,"RISK_SAFE_PART")
            raw=member("protected/"+name)
            need(digest(raw)==part["CipherSha256"],"RISK_CIPHER_SHA")
            clear=gzip.decompress(unseal_new(raw,key,RUN))
            need(part["Offset"]==offset and len(clear)==part["Bytes"] and digest(clear)==part["PlainSha256"],"RISK_PART_PLAIN")
            target.write(clear);h.update(clear);offset+=len(clear)
    need(h.hexdigest()==resultsha and offset==row["Bytes"],"RISK_ORIGINAL_RESULT_SHA")
    for name in ("summary.json","component-stage-evidence.json"):
        (work/name).write_bytes(member(name))
    write(work/"binding.json",dict(Commit=ref,ResultSha256=resultsha,ManifestSha256=manifestsha,SourceSha256=SOURCE,
         ProtocolSha256=PROTOCOL,OriginalRun=RUN,PartsRestored=2,OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
def overrun(e):
    net,risk=e["NetEur"],e["ReservedRiskAtFillEur"]
    if net is None or risk is None:return None
    return max(D(0),-net-risk)
def attribute(e):
    net,gross,costs,financing,risk=(e[k] for k in ("NetEur","GrossEur","ExplicitExecutionCostsEur","ReconciledFinancingEur","ReservedRiskAtFillEur"))
    extra=overrun(e)
    # Financing here is the original report's arithmetic residual, not an
    # independently reconstructed ledger. A price gap is not a EUR allocation.
    base=-gross-risk
    total=base+costs-financing if costs is not None and financing is not None else None
    return dict(GrossLossLessFillReserveEur=base,ExplicitExecutionCostsEur=costs,
        FinancingDebitResidualEur=-financing if financing is not None else None,
        NetLossBeyondFillReserveEur=extra,AttributionSumEur=total,
        ArithmeticResidualEur=extra-total if total is not None else None,
        StopEvidence=e.get("StopExecution"),PriceToEurAttribution=None,
        CausalAttributionCertified=False)
def stages(stage):
    out=[]
    for b in stage["Books"]:
        groups=[]
        for name in ("ADMISSION","FILL","MANAGEMENT"):
            g=[x for x in b["DecisionGroups"] if x["Stage"]==name]
            groups.append(dict(Stage=name,**{k:sum(x[k] for x in g) for k in ("Rows","Active","NetShifted","GrossShifted","ProbabilityShifted","AbsoluteNetShift")}))
        out.append(dict(Id=b["Id"],Groups=groups,FillScores=[x for x in b["Scores"] if x["Stage"]=="FILL"],
            Ingestion=b["Ingestion"],EligibleReconciledIncompleteEpisodes=b["EligibleReconciledIncompleteEpisodes"]))
    return dict(Books=out,PairedStageChanges=stage["PairedStageChanges"],CausalAttributionCertified=False)
def evaluate(work,cost):
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"RISK_NO_CREDENTIALS")
    ref,resultsha,manifestsha,counts,n=PINS[cost]
    need(digest((work/"result.json").read_bytes())==resultsha,"RISK_EVALUATION_RESULT_SHA")
    d=read(work/"result.json");summary=read(work/"summary.json");stage=read(work/"component-stage-evidence.json")
    need(d["Study"]==summary["Study"]==stage["Study"]==STUDY and summary["Cost"]==cost and
         d["SourceSha256"]==SOURCE and d["ProtocolSha256"]==PROTOCOL and d["SharedCapitalEur"]==300 and
         d["Stress"]==D(cost)/2 and d["Orders"]==stage["Orders"]==0 and not d["CloudActivated"] and
         not stage["CloudActivated"],"RISK_ORIGINAL_RESULT_BINDING")
    reports=[];matches={}
    for book in d["CommonBooks"]:
        name=book["Id"]
        if name not in BOOKS:continue
        details=book["Details"]
        admissions={a["PositionId"]:a for a in details["Admissions"]}
        need(len(admissions)==len(details["Admissions"]),"RISK_ADMISSION_UNIQUE")
        rows=details["Episodes"];need(len({e["PositionId"] for e in rows})==len(rows),"RISK_EPISODE_UNIQUE")
        losses=[]
        for e in rows:
            extra=overrun(e)
            need(extra==e["LossBeyondReserveEur"],"RISK_ORIGINAL_FORMULA_PARITY")
            if extra is None or extra==0:continue
            a=admissions[e["PositionId"]]
            need(a["Symbol"]==e["Symbol"] and a["Side"]==e["Side"] and a["FillAt"]==e["OpenAt"] and
                 a["DecisionAt"]<=e["OpenAt"]<=e["CloseAt"]<=e["ReconciledAt"],"RISK_EPISODE_BINDING")
            losses.append(dict(Episode=e,Admission=a,Attribution=attribute(e)))
            # Cross-policy matching is descriptive, not independent samples.
            identity=(e["Symbol"],e["Family"],e["Side"],a["DecisionAt"],e["OpenAt"],e["CloseAt"],e["Units"])
            matches.setdefault(identity,[]).append(name)
        need(len(losses)==counts[BOOKS.index(name)]==summary["Books"][name]["Result"]["BeyondFillRisk"],"RISK_COUNT_PARITY")
        eq=details["EquityPath"];unknown=[x for x in eq if x["EquityEur"] is None]
        reasons=Counter("FUNDING_UNBOUNDED_PRESENT" if (x.get("FundingWindowsWithoutCeiling") or 0)>0 else
            "OTHER_OR_UNSPECIFIED" for x in unknown)
        reports.append(dict(Id=name,Losses=losses,EpisodeCount=len(rows),UnknownRiskOrNet=sum(overrun(e) is None for e in rows),
            EquityRows=len(eq),UnknownEquityRows=len(unknown),UnknownEquityClocksOriginal=summary["Books"][name]["Result"]["UnknownEquityClocks"],
            UnknownEquityCooccurrence=dict(reasons),SampledDrawdownOriginal=summary["Books"][name]["Result"]["SampledDrawdown"],
            EquityRecovered=0,GlobalDrawdownCertified=False))
    need(len(reports)==2,"RISK_BOOK_ROSTER")
    OUT.mkdir(parents=True,exist_ok=True)
    write(OUT/f"S{cost}.json",dict(Study="OWNER_FROZEN_RISK_EQUITY_STAGE_READBACK_1",Binding=read(work/"binding.json"),
        Books=reports,Occurrences=sum(len(b["Losses"]) for b in reports),DistinctExactDescriptiveKeys=len(matches),
        MatchedAcrossBooks=sum(len(x)>1 for x in matches.values()),StageEvidence=stages(stage),
        OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
def check():
    e=dict(NetEur=D("-7"),GrossEur=D("-5"),ReservedRiskAtFillEur=D("4"),ExplicitExecutionCostsEur=D("1.5"),ReconciledFinancingEur=D("-.5"),LossBeyondReserveEur=D("3"))
    a=attribute(e);need(overrun(e)==3 and a["AttributionSumEur"]==3 and a["ArithmeticResidualEur"]==0,"RISK_LITERAL_ORACLE")
    need(overrun(dict(e,NetEur=None)) is None and overrun(dict(e,NetEur=D("-3")))==0,"RISK_UNKNOWN_AND_NO_OVERRUN")
    need(sum(sum(x[3]) for x in PINS.values())==17,"RISK_EXPECTED_OCCURRENCES")
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("stage",choices=["check","restore","evaluate"]);p.add_argument("--work",type=Path);p.add_argument("--cost",type=int,choices=[0,2]);a=p.parse_args()
    check()
    if a.stage=="restore":restore(a.work,a.cost)
    if a.stage=="evaluate":evaluate(a.work,a.cost)
