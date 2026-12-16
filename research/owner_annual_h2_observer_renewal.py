"""One new full-year common-book arm, not an identical replay of #1226.
Restore the original H1, separate issued H2, and all 77 historical observer outcomes.
No broker requests, orders, capital reset or retrospective seed release.
"""
import argparse, os, subprocess, hashlib, json
from pathlib import Path
from collections import Counter
from . import owner_annual_causal_continuity as prior
from . import owner_annual_observer_common_capital as common
from . import owner_annual_observer_horizon_and_eq_witness as horizon
from . import owner_annual_complete_monetary_readback as accepted
from . import owner_native_executable_management as shared
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path("ops/annual-h2-observer-renewal-20261216.json")
OUT=Path("evidence/annual-h2-observer-renewal")
STUDY="OWNER_ANNUAL_H2_OBSERVER_RENEWAL_1"
ARM="ANNUAL_H2_OBSERVER_RENEWAL"
SOURCE="030ae7d002fbcce72d7acf1923bf9ec065624903"
ROOT="evidence/annual-donor-consolidation/"
ARMS=("ANNUAL_DONOR_CONSOLIDATED","ANNUAL_PATH_SEARCH","ANNUAL_PATH_CALIBRATED")
INDEXES=("e63861870ca4154be287a4f0c4e1bd433bfffdc7","cd2f505e1ba5f80c0b621729882ac6ccfe864d3c","a5955650676808c5f05bb16e7b3e6b88e42c5255")
COUNTS=((202,25842),(867,110940),(763,97638))
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["Arm"]==ARM and p["From"]==1727740800000 and p["Until"]==1759276800000 and
        p["CapitalEur"]==300 and p["OriginalH1Forecasts"]==63106 and p["OriginalTickRecords"]==524180558 and
        p["Horizons"]==[1,2] and p["ObserverSeeds"]==77 and p["ReferenceCycles"]==541 and
        p["OriginalAnnualEvidenceCommit"]==SOURCE and p["OriginalAnnualRun"]==49748176630 and
        p["OriginalAnnualSummaryBlob"]=="f9690fe4b3cf6dca5d0d6d643ebca1d006af207c" and
        p["H2ForecastArtifact"]==16244612498 and p["ObserverRegistration"]==str(common.REG) and
        p["CausalRelease"]=="STRICT_AVAILABLE_BEFORE_DECISION_AND_ORIGIN_BEFORE_QUERY_ORIGIN" and
        p["Orders"]==p["CapitalResets"]==p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==0 and
        not p["AnnualQualification"] and not p["CloudActivated"],"ANNUAL_H2_RENEWAL_REGISTRATION")
    common.check()
    return p
def restore_seed(work):
    p,hp,old=common.check()
    prior17=common.prior.check()
    key=common.observer.installed_key()
    def one(spec, commitkey, runkey, path, inputkey, protocolkey, receiptkey, plainkey, study, inputname, suffix):
        source=work/("seed-source-"+suffix)
        accepted.restore_git(spec[commitkey],path,source,"DURABLE_SHA256SUMS",
            required_prefixes=["protected-cipher/","registration.json",inputname])
        need(sha(source/inputname)==spec[inputkey] and sha(source/"registration.json")==spec[protocolkey] and
            sha(source/"protected-cipher/checkpoint-receipt.json")==spec[receiptkey],"ANNUAL_OBSERVER_SOURCE_BINDING")
        recovered=work/("seed-recovered-"+suffix)
        got=horizon.bounded.restore(source/"protected-cipher",recovered,key,spec[runkey],study,
            spec[inputkey],spec[protocolkey],required_paths=["observation-private.json"])
        need(got=={"observation-private.json":spec[plainkey]},"ANNUAL_OBSERVER_EXACT_BYTES")
        return read(recovered/"observation-private.json")
    first=one(prior17,"PriorObserverCommit","PriorObserverRun","evidence/annual-independent-observation/",
        "PriorInputSha256","PriorProtocolSha256","PriorReceiptSha256","PriorPlainSha256",
        common.observer.STUDY,"input-binding.json","2")
    next17=one(hp,"PriorCommit","PriorRun","evidence/annual-capital-and-observation-successor/",
        "PriorInputSha256","PriorProtocolSha256","PriorReceiptSha256","PriorPlainSha256",
        old["Study"],"input-binding.json","17")
    next58=one(p,"PriorCommit","PriorRun","evidence/annual-observer-horizon-and-eq-witness/",
        "PriorBindingSha256","PriorProtocolSha256","PriorReceiptSha256","PriorPlainSha256",
        hp["Study"],"extension-binding.json","58")
    rows=first+next17+next58
    need([len(first),len(next17),len(next58)]==[2,17,58] and len({x["Id"] for x in rows})==77 and
        all(x["MonetaryComplete"] and not x["CurrentPolicy"] and x["AvailableAt"]<p["From"] and
            x["OriginAt"]<=x["OpenedAt"]<x["ClosedAt"]<=x["AvailableAt"] for x in rows),"ANNUAL_OBSERVER_77_IDENTITY")
    return rows
def prepare(work):
    p=check()
    prior.OUT=OUT;prior.prepare(work)
    root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"successor-binding.json")
    need(m["From"]==p["From"] and m["Until"]==p["Until"] and len(m["Symbols"])==13 and
        m["Files"]==b["AssembledFiles"],"ANNUAL_H2_ORIGINAL_DOMAIN")
    # Keep immutable original input binding and contract authority; bind this distinct execution separately.
    (OUT/"registration.json").rename(OUT/"original-annual-registration.json")
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    rows=restore_seed(work);write(root/"observer-seed.json",rows)
    write(root/"observation-forecasts.json",[])
    hp,_=horizon.check()
    forecasts,maturities,h2sha,count=horizon.restore_h2(work,root,m,dict(hp,ObservationFrom=p["From"]))
    need(len(forecasts)==count and all(x["H"]==2 for x in forecasts),"ANNUAL_H2_EXACT_SEPARATE_ROSTER")
    write(root/"observation-h2-forecasts.json",forecasts)
    write(root/"observation-h2-maturities.json",maturities)
    extra={n:sha(root/n) for n in ("observer-seed.json","observation-h2-forecasts.json","observation-h2-maturities.json")}
    m["ExecutionStudy"]=STUDY
    write(root/"manifest.json",m)
    write(OUT/"renewal-binding.json",dict(RegistrationSha256=sha(REG),ManifestSha256=sha(root/"manifest.json"),
        OriginalInputSha256=b["OriginalInputSha256"],OriginalFiles=b["AssembledFiles"],ReusedForecastFiles=b["ReusedForecastFiles"],
        AdditionalFiles=extra,H2ForecastMemberSha256=h2sha,H2Forecasts=count,H2Maturities=len(maturities),
        ObserverSeedRows=77,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0))
def evaluate(work):
    p=check();root=work/"model-input";m=read(root/"manifest.json");b=read(OUT/"renewal-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")) and
        m["ExecutionStudy"]==STUDY and sha(REG)==b["RegistrationSha256"] and sha(root/"manifest.json")==b["ManifestSha256"] and
        sha(OUT/"input-binding.json")==b["OriginalInputSha256"]==prior.base.recovery_check()["FailedInputSha256"] and
        m["Files"]==b["OriginalFiles"] and all(sha(root/n)==h for n,h in {**b["OriginalFiles"],**b["AdditionalFiles"]}.items()) and
        all(sha(work/"restored-native"/n)==h for n,h in shared.FILES.items()) and
        all(sha(work/"failed-annual-forecasts"/n)==h for n,h in b["ReusedForecastFiles"].items()),"ANNUAL_H2_OFFLINE_BINDING")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--annual-h2-observer-renewal",str(work),str(OUT)],check=True)
    s=read(OUT/"summary.json");book=s["Books"][0];money=s["Money"][0]
    need(s["Study"]==STUDY and len(s["Books"])==1 and book["Name"]==ARM and s["RawTickRecords"]==p["OriginalTickRecords"] and
        s["CommonForecasts"]==p["OriginalH1Forecasts"]+b["H2Forecasts"] and s["InitialCapitalEurPerAlternative"]==300 and
        s["CapitalResets"]==s["Orders"]==s["OriginalPoliciesReplayed"]==0 and not s["AnnualQualification"],"ANNUAL_H2_RESULT_SCOPE")
    support=Counter();latest=None
    for ix in read(OUT/(ARM+"-complete-cycle-support-index.json")):
        f=OUT/ix["File"];need(sha(f)==ix["Sha256"],"ANNUAL_H2_SUPPORT_HASH")
        batch=read(f);need(len(batch)==ix["Rows"],"ANNUAL_H2_SUPPORT_COUNT")
        for x in batch:
            support["Rows"]+=1
            if x["IndependentObservationOrigins"]>0:
                need(x["LastAvailableAt"]<x["At"],"ANNUAL_H2_OBSERVER_RELEASE")
                support["ObserverSupportRows"]+=1
            if x["H"]==2:support["H2SupportRows"]+=1
    seed={x["Id"]:x for x in read(root/"observer-seed.json")}
    requests={};fills=set()
    for ix in read(OUT/(ARM+"-admissions-index.json")):
        f=OUT/ix["File"];need(sha(f)==ix["Sha256"],"ANNUAL_H2_ADMISSION_HASH")
        batch=read(f);need(len(batch)==ix["Rows"],"ANNUAL_H2_ADMISSION_COUNT")
        for x in batch:
            if x.get("Decision")=="OBSERVER_COMMON_REQUEST_SOURCES":
                need(x["Id"] not in requests and all(z in seed and seed[z]["AvailableAt"]<x["At"] and
                    seed[z]["OriginAt"]<x["OriginalForecastAt"] for z in x["ObserverSourceIds"]),"ANNUAL_H2_REQUEST_SOURCE_CAUSALITY")
                requests[x["Id"]]=x
            elif x.get("Decision")=="ROBUST_FILL_DISTRIBUTION_REVALIDATION" and x.get("Admitted"):fills.add(x["Id"])
    complete=read(OUT/(ARM+"-complete-cycle-feedback.json"))
    need(len(complete)==book["CompleteEpisodes"] and all(x["Id"] in requests for x in complete),"ANNUAL_H2_COMPLETE_REQUEST_LINEAGE")
    a=read(OUT/(ARM+"-annual-authority-summary.json"))
    need(a["ObservedDecisionClocks"]==8760 and a["ReconciledClosedNetEur"]==book["ModelClosedNetEur"],"ANNUAL_H2_AUTHORITY")
    write(OUT/"renewal-result.json",dict(Study=STUDY,NetEur=book["ModelClosedNetEur"],GrossEur=money["ModelClosedGrossEur"],
        CompleteEpisodes=book["CompleteEpisodes"],H2Complete=sum(x["Horizon"]==2 for x in complete),
        H2Requests=sum(x["H"]==2 for x in requests.values()),Requests=len(requests),
        RequestsUsingObserver=sum(bool(x["ObserverSourceIds"]) for x in requests.values()),
        CompleteUsingObserver=sum(bool(requests[x["Id"]]["ObserverSourceIds"]) for x in complete),
        DistinctObserverRequestSources=len({z for x in requests.values() for z in x["ObserverSourceIds"]}),
        Support=dict(support),AnnualQualification=False,ContinuousDrawdownCertified=False,
        PriorPolicyReplayed=False,NewObserverGenerationCertified=False,Orders=0,CapitalResets=0))
def seal(work):
    shared.REG=REG;shared.OUT=OUT;shared.STUDY=STUDY;shared.seal(work)
def gitbytes(name):
    return subprocess.check_output(["git","show",SOURCE+":"+ROOT+name])
def census(output):
    # All indexed records, one shard at a time; original commit, index blob and byte SHA256 checked.
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",SOURCE],check=True)
    reports=[]
    for arm,indexBlob,expected in zip(ARMS,INDEXES,COUNTS):
        index=arm+"-admissions-index.json"
        need(subprocess.check_output(["git","rev-parse",SOURCE+":"+ROOT+index],text=True).strip()==indexBlob,"CENSUS_INDEX_BLOB")
        shards=json.loads(gitbytes(index));need(len(shards)==expected[0] and len({x["File"] for x in shards})==len(shards),"CENSUS_SHARD_ROSTER")
        decisions=Counter();reasons=Counter();combinations=Counter();fields=Counter();flags=Counter();keys=set();keyVolume=set();clocks=set();ids=set();rows=0
        for ix in shards:
            name=ix["File"]
            need(name.startswith(arm+"-admissions-") and name.endswith(".json") and "/" not in name,"CENSUS_SAFE_MEMBER")
            raw=gitbytes(name);need(hashlib.sha256(raw).hexdigest()==ix["Sha256"],"CENSUS_MEMBER_SHA256")
            batch=json.loads(raw);need(len(batch)==ix["Rows"],"CENSUS_MEMBER_ROWS")
            for x in batch:
                rows+=1
                stage=x.get("Decision") or "NO_DECISION_FIELD";decisions[stage]+=1
                if isinstance(x.get("At"),int):clocks.add(x["At"])
                if isinstance(x.get("Id"),str):ids.add(x["Id"])
                key=tuple(x.get(k) for k in ("At","Symbol","H","Side"))
                if all(v is not None for v in key):
                    keys.add(key)
                    if x.get("Units") is not None:keyVolume.add(key+(str(x["Units"]),))
                rr=set()
                for k,v in x.items():
                    fields[k]+=1
                    if k in ("Admitted","Feasible","Legal","CapitalAlreadyReleased","AdmissionAuthorityChanged") and isinstance(v,bool):
                        flags[(stage,k,str(v))]+=1
                    if k in ("Reason","Reasons","RejectionReason","RejectReason","DirectCauses","CompositeCauses","Causes","RefusalReason"):
                        if isinstance(v,str):rr.add(k+":"+v)
                        elif isinstance(v,list):rr.update(k+":"+z for z in v if isinstance(z,str))
                for reason in rr:reasons[(stage,reason)]+=1
                if rr:combinations[(stage,"|".join(sorted(rr)))]+=1
            del raw,batch
        need(rows==expected[1] and sum(decisions.values())==rows,"CENSUS_TOTAL_RECONCILIATION")
        reports.append(dict(Arm=arm,IndexBlob=indexBlob,Shards=len(shards),Rows=rows,DistinctClocks=len(clocks),
            DistinctObservedClockSymbolHSideKeys=len(keys),DistinctObservedKeyVolumeKeys=len(keyVolume),DistinctExplicitIds=len(ids),
            ExactDecisionCounts=dict(decisions),FieldPresence=dict(fields),
            ReasonCounts=[dict(Stage=k[0],Reason=k[1],Rows=v) for k,v in sorted(reasons.items())],
            OverlappingReasonSets=[dict(Stage=k[0],Reasons=k[1],Rows=v) for k,v in sorted(combinations.items())],
            Flags=[dict(Stage=k[0],Field=k[1],Value=k[2],Rows=v) for k,v in sorted(flags.items())]))
    write(output,dict(Study="ORIGINAL_ANNUAL_ADMISSION_FULL_SHARD_CENSUS",SourceCommit=SOURCE,
        Rows=sum(x["Rows"] for x in reports),Shards=sum(x["Shards"] for x in reports),Arms=reports,
        ExactStageNamesPreserved=True,ObservedKeysNotUniqueEconomicOpportunities=True,AllIndexedShardsHashVerified=True,
        FullLifecycleLinkageCertified=False,OriginalPoliciesReplayed=0,Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal","census"])
    a.add_argument("--work",type=Path);a.add_argument("--output",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    elif v.stage=="seal":seal(v.work)
    else:census(v.output)
