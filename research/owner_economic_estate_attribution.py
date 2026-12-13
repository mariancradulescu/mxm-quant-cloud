"""Read immutable results, never replay a strategy or consume broker credentials."""
import argparse,collections,hashlib,io,json,os,subprocess,zipfile
from decimal import Decimal as D, localcontext
from pathlib import Path
from .decode import need
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_original_readback_authority import authority
from . import owner_terminal_ciphertext_custody as remote
from .custody import unseal_new
from .bounded_evidence_custody import validate_zip

RISK=Path("evidence/v3-mature-stop-policy/48643156655/summary.json")
MECHANISMS=Path("research/economic_mechanisms_1_result_summary.json")
def blob(p,h):
    need(subprocess.check_output(["git","hash-object",str(p)]).decode().strip()==h,"ESTATE_SOURCE_BLOB")
def scope():
    blob(RISK,"0989bd8798a8612f12a40294a260991740eaa9d3")
    blob(MECHANISMS,"ddfd537d9d72aaf8e3f4a94bb071cebbf7e02347")
    s=read(RISK)
    need(s["Study"]=="OWNER_V3_MATURE_STOP_SUPPORT_COMMON_BOOK_1" and len(s["Reports"])==4 and
        s["OriginalPoliciesReplayed"]==s["Orders"]==0 and not s["CloudActivated"],"ESTATE_RISK_SOURCE")
    return s
def mechanisms(out):
    scope();s=read(MECHANISMS);rows=s["Results"]
    need(len(rows)==57 and s["Orders"]==0 and not s["EconomicPromotionCertified"],"ESTATE_MECHANISM_ORIGINAL")
    result=[]
    for x in rows:
        net=x["NetEur"];gross=x["GrossEur"];n=x["Closed"]
        result.append(dict(Id=x["Id"],Stress=x["Stress"],Closed=n,Gross=gross,Net=net,
            GrossMinusNet=None if net is None else gross-net,
            GrossPerClosed=None if not n else gross/n,
            NetPerClosed=None if not n or net is None else net/n,
            Hard21=x["Hard21"],UnknownEquityClocks=x["UnknownEquityClocks"],
            UnknownFundingWindows=x["UnknownFundingWindows"]))
    grouped=[]
    for stress in sorted({x["Stress"] for x in result}):
        rows=[x for x in result if x["Stress"]==stress and x["Id"]!="CASH_CONTROL"]
        grouped.append(dict(Stress=stress,Variants=len(rows),PositiveGross=sum(x["Gross"]>0 for x in rows),
            PositiveGrossNegativeNet=sum(x["Gross"]>0 and x["Net"] is not None and x["Net"]<0 for x in rows),
            PositiveNet=sum(x["Net"] is not None and x["Net"]>0 for x in rows),
            UnknownNet=sum(x["Net"] is None for x in rows)))
    write(out/"mechanism-comparison.json",dict(Study="OWNER_CONSERVED_MECHANISM_BRUT_NET_ATTRIBUTION_1",Rows=result,
        ByStress=grouped,OriginalManagementComparisons=s["ManagementComparisons"],OriginalPoliciesReplayed=0,
        CrossStudyComparabilityCertified=False,Orders=0,CloudActivated=False,Promoted=False))
    print("MECHANISM_ESTATES",json.dumps(grouped,default=str),flush=True)
def prepare(work):
    s=scope();authority();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    # Use the separately retained original Actions artifact with read-only
    # authority, not the draft release endpoint which refused HTTP 403.
    # The four ciphertexts must match the previously verified draft receipts.
    sealed=work/"original-sealed-artifact"
    verified_download(16457450730,48643156655,
        "51b49731e792bc40ddfd3f95e02907765ec7868b2ae6bd332ad3fcfe82c2e39f",sealed)
    for row in s["Reports"]:
        c=row["Custody"]
        need(c["ReleaseId"]==477313185 and c["CompleteRemoteReadbackVerified"] and
            Path(row["SealedName"]).name==row["SealedName"],"ESTATE_SEALED_IDENTITY")
        matches=list(sealed.rglob(row["SealedName"]))
        need(len(matches)==1 and matches[0].is_file(),"ESTATE_ORIGINAL_SEALED_MEMBER")
        cipher=matches[0].read_bytes()
        need(len(cipher)==row["Bytes"] and hashlib.sha256(cipher).hexdigest()==row["SealedSha256"],"ESTATE_CIPHER_HASH")
        raw=unseal_new(cipher,key,"48643156655")
        need(hashlib.sha256(raw).hexdigest()==row["RawArchiveSha256"],"ESTATE_RAW_HASH")
        target=work/(row["Source"]+"-S"+str(row["Cost"])+".zip")
        target.write_bytes(raw);target.chmod(0o600)
        del cipher,raw
    print("ESTATE_FOUR_SEALED_BOOKS_RESTORED_FROM_ORIGINAL_ACTIONS_ARTIFACT",flush=True)
def norm(x):return x.split("/",1)[1] if "/" in x else x
def risk(work,out):
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"ESTATE_OFFLINE")
    from datetime import datetime,timezone
    reports=[]
    for row in scope()["Reports"]:
        path=work/(row["Source"]+"-S"+str(row["Cost"])+".zip")
        need(sha(path)==row["RawArchiveSha256"],"ESTATE_RAW_REBIND")
        with zipfile.ZipFile(path) as z:
            names=validate_zip(z);need("summary.json" in names,"ESTATE_SUMMARY_MEMBER")
            meta=json.loads(z.read("summary.json"),parse_float=D)
            need(meta["Study"]=="OWNER_V3_MATURE_STOP_SUPPORT_COMMON_BOOK_1" and meta["Source"]==row["Source"] and
                meta["Cost"]==row["Cost"] and meta["Orders"]==0 and not meta["CloudActivated"],"ESTATE_NATIVE_SOURCE")
            policies=meta["Books"]["Policies"];need(len(policies)==1,"ESTATE_SINGLE_BOOK")
            raw=z.read(policies[0]["DetailsFile"])
            expected=row["Comparison"]["New"]
            need(hashlib.sha256(raw).hexdigest()==expected["BookSha256"],"ESTATE_BOOK_HASH")
            book=json.loads(raw,parse_float=D)
        closed=book["Closed"]
        need(abs(sum(x["GrossEur"] for x in closed)-expected["BRUT"])<D("1e-22") and
             abs(sum(x["NetEur"] for x in closed)-expected["NET"])<D("1e-22") and
             sum(x["CompletesRoundTrip"] for x in closed)==expected["Closures"],"ESTATE_CLOSED_MONEY")
        opening={}
        for f in book["Fills"]:
            if f["Kind"]=="OPEN_FILL":
                k=norm(f["Id"]);need(k not in opening,"ESTATE_DUPLICATE_OPEN");opening[k]=f
        groups=collections.defaultdict(list)
        for x in closed:
            f=opening[norm(x["PositionId"])]
            need(f["At"]==x["OpenedAt"] and f["Quote"]["Symbol"]==x["Symbol"] and f["Side"] in (-1,1),"ESTATE_OPEN_BINDING")
            week=datetime.fromtimestamp(x["ClosedAt"]/1000,timezone.utc).isocalendar()
            groups[(x["Symbol"],f["Side"],f"{week.year}-W{week.week:02}")].append(x)
        def aggregate(rows):
            gross=sum((x["GrossEur"] for x in rows),D(0));net=sum((x["NetEur"] for x in rows),D(0))
            return dict(Fragments=len(rows),CompleteRoundTrips=sum(x["CompletesRoundTrip"] for x in rows),
                Gross=gross,Net=net,GrossMinusNet=gross-net,PositiveNetFragments=sum(x["NetEur"]>0 for x in rows),
                SumNetWins=sum((max(D(0),x["NetEur"]) for x in rows),D(0)),
                SumNetLosses=sum((min(D(0),x["NetEur"]) for x in rows),D(0)))
        by_symbol=collections.defaultdict(list);by_week=collections.defaultdict(list);by_reason=collections.defaultdict(list);by_duration=collections.defaultdict(list)
        for x in closed:
            hours=D(x["ClosedAt"]-x["OpenedAt"])/D(3600000)
            need(hours>=0,"ESTATE_NONNEGATIVE_DURATION")
            by_duration["LT_1H" if hours<1 else "1_TO_4H" if hours<4 else "4_TO_24H" if hours<24 else "GE_24H"].append(x)
            by_reason[str(x.get("Reason", "UNAVAILABLE"))].append(x)
        for (symbol,side,week),rows in groups.items():
            by_symbol[symbol].extend(rows);by_week[week].extend(rows)
        report=dict(Source=row["Source"],Cost=row["Cost"],OriginalBookSha256=expected["BookSha256"],
            Total=aggregate(closed),BySymbol=[dict(Symbol=k,**aggregate(v)) for k,v in sorted(by_symbol.items())],
            ByCloseWeek=[dict(Week=k,**aggregate(v)) for k,v in sorted(by_week.items())],
            ByCloseReason=[dict(Reason=k,**aggregate(v)) for k,v in sorted(by_reason.items())],
            ByHoldingDuration=[dict(Duration=k,**aggregate(v)) for k,v in sorted(by_duration.items())],
            BySymbolSideWeek=[dict(Symbol=k[0],Side=k[1],Week=k[2],**aggregate(v)) for k,v in sorted(groups.items())],
            SourceRiskOverruns=expected["RiskOverruns"],SourceSampledDD=expected["SampledDD"],
            GrossPerRoundTrip=expected["BRUT"]/expected["Closures"],NetPerRoundTrip=expected["NET"]/expected["Closures"])
        reports.append(report)
    need(len(reports)==4,"ESTATE_FOUR_DOMAIN_RESULTS")
    write(out/"summary.json",dict(Study="OWNER_RISK_ESTATES_EXACT_ATTRIBUTION_1",Reports=reports,
        PriorExposedConditionalBooks=True,OriginalSealedArtifact=16457450730,OriginalSealedArtifactSha256="51b49731e792bc40ddfd3f95e02907765ec7868b2ae6bd332ad3fcfe82c2e39f",OriginalPoliciesReplayed=0,NewPortfolioExecuted=False,
        CapitalSummedAcrossBooks=False,GeneralizationCertified=False,Orders=0,CloudActivated=False))
    print("RISK_ESTATES_EXACT_ATTRIBUTION",json.dumps([dict(Source=x["Source"],Cost=x["Cost"],Total=x["Total"],
        BySymbol=x["BySymbol"],GrossPerRoundTrip=x["GrossPerRoundTrip"]) for x in reports],default=str),flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","labels","mechanisms","prepare","risk"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    with localcontext() as c:
        c.prec=80
        if v.stage=="check":scope()
        elif v.stage=="labels":verified_download(16207785962,48141115399,"7833f999b051a8d4674c37242e4536462c64780ce7712297bcbfc96d4253e442",v.work)
        elif v.stage=="mechanisms":v.out.mkdir(parents=True,exist_ok=True);mechanisms(v.out)
        elif v.stage=="prepare":prepare(v.work)
        else:v.out.mkdir(parents=True,exist_ok=True);risk(v.work,v.out)
