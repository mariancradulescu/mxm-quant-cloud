"""Exact old rejected-episode witness readback, followed by new chronological H1/H2 observations.
No old portfolio evaluation, forecast refit, broker request, or qualification.
"""
import argparse,gzip,json,os,shutil,subprocess
from decimal import Decimal
from pathlib import Path
from . import owner_annual_independent_observation as observer
from . import owner_annual_capital_and_observation_successor as prior
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-observer-horizon-and-eq-witness-20261215.json")
OUT=Path("evidence/annual-observer-horizon-and-eq-witness")
STUDY="OWNER_ANNUAL_OBSERVER_HORIZON_AND_EQ_WITNESS_1"
EXPECTED={"Study":"OWNER_ANNUAL_OBSERVER_HORIZON_AND_EQ_WITNESS_1","PriorRun":49562629552,"PriorCommit":"c37de4dbfbeaf0d72e45a683b07eac2999995ece","PriorInputSha256":"3764633ff0b12fd6ca87e86d354b73fb4b9ca6eb4ac7ca8609918889a15cd3cb","PriorProtocolSha256":"6e94be3e68e0b38751491ea39dd7409e1411c6089f28ab2ecb27e905276e6225","PriorReceiptSha256":"d07dddc4bb0124c28fb83d35f5357467f043d514147dc88233231934d35103fa","PriorAvailabilitySha256":"3d3f3bbf7805c413718ab89be531979a27eaf90768dbaf398f9e23cb030c7504","PriorObservationSha256":"1e16dc9dc834a1ec46b8fdcbb54cbd8cb277d8aa617ef6c5fa47fd3d2a1a0785","PriorPlainSha256":"77e26eaa500cbc82b68a285d984d25b6c485fa16b393b05e389aad1bd526bdbe","H2ForecastRun":48219389549,"H2ForecastArtifact":16244612498,"H2ForecastSha256":"cfadcf43eff35a68c2204b75a37cb6fe88bc7b6e51cbc40e75deaca7f915060a","ReadbackFrom":1733616000000,"ReadbackUntil":1734220800000,"ReadbackTargets":14,"ReadbackUnknownClocks":16,"ObservationFrom":1734220800000,"ObservationUntil":1734825600000,"SeedMatured":19,"MinimumMatureOrigins":24,"MinimumMatureDays":5,"InitialIsolatedObserverCapitalEur":300,"OriginalPoliciesReplayed":0,"OriginalForecastsRefitted":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"AnnualQualification":False}
HOUR=3600000
def check():
    p=read(REG);old=prior.check()
    need(p==EXPECTED and p["ReadbackFrom"]==old["ObservationFrom"] and p["ReadbackUntil"]==old["ObservationUntil"]==p["ObservationFrom"] and p["ObservationUntil"]-p["ObservationFrom"]==7*86400000,"HORIZON_EQ_SCOPE")
    return p,old
def restore_h2(work,root,m,p):
    # H2 predictions are already issued causal estimates in the conserved H1-source study.
    # No future labels are used as decision inputs. Require a separate exact H2 maturity.
    fc=work/"original-h2"
    from .owner_annual_h2_renewal_readback import restore_h2_archive
    restore_h2_archive(work,fc,p)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=fc,check=True)
    hf=read(fc/"summary.json")
    need(hf["SourceSha256"]=="e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9" and hf["InputBars"]==78605 and hf["InputSymbols"]==13,"H2_CONSERVED_SOURCE")
    with gzip.open(fc/"forecast-receipts.json.gz","rt") as stream: original=json.load(stream,parse_float=Decimal)
    bars={x["Symbol"]:{b["OpenAt"]:b for b in x["Bars"]} for x in read(root/m["H1"])["Series"]}
    forecasts=read(root/"observation-forecasts.json");maturities=[];h2=[]
    for x in original:
        if x["H"]!=2 or x["Target"]!="Endpoint" or not m["From"]<=x["At"]<m["Until"]:continue
        at=x["At"];a=x["Adaptive"];sym=x["Symbol"]
        need(sym in m["Symbols"] and at%HOUR==15000 and a["At"]==at and a["LatestTrainingAt"]<at and x["LatestFeedbackAt"]<at,"H2_CAUSAL_ISSUE")
        h2.append(dict(Symbol=sym,H=2,Target="Endpoint",At=at,Adaptive=a,LatestFeedbackAt=x["LatestFeedbackAt"],SelectionSource="FROZEN_ANNUAL_H2"))
        origin=at-15000;lane=bars[sym];end=origin+2*HOUR
        if end<m["Until"] and all(z in lane and lane[z]["CloseAt"]==z+HOUR for z in [origin-HOUR,origin,origin+HOUR]) and end in lane:
            maturities.append(dict(Symbol=sym,H=2,At=at,AvailableAt=end))
    allkeys=[(x["Symbol"],x["H"],x["At"],x["Target"]) for x in forecasts+h2]
    need(len(allkeys)==len(set(allkeys)) and len(maturities)>0 and any(x["At"]>=p["ObservationFrom"] for x in h2),"H2_DISTINCT_HORIZON_ROSTER")
    return forecasts+h2,maturities,sha(fc/"forecast-receipts.json.gz"),len(h2)
def prepare(work):
    p,old=check();key=observer.installed_key();observer.OUT=OUT
    observer.prepare(work,dict(old,ObservationUntil=p["ObservationUntil"]),REG)
    root=work/"model-input";m=read(root/"manifest.json");initial=read(OUT/"input-binding.json")
    source=work/"prior-successor"
    accepted.restore_git(p["PriorCommit"],"evidence/annual-capital-and-observation-successor/",source,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","registration.json","input-binding.json","observation/availability-receipt.json","observation/observation-result.json"])
    for n,k in [("input-binding.json","PriorInputSha256"),("registration.json","PriorProtocolSha256"),("protected-cipher/checkpoint-receipt.json","PriorReceiptSha256"),("observation/availability-receipt.json","PriorAvailabilitySha256"),("observation/observation-result.json","PriorObservationSha256")]:
        need(sha(source/n)==p[k],"HORIZON_EQ_PRIOR_IDENTITY")
    oldbind=read(source/"input-binding.json");oldreport=read(source/"observation/observation-result.json")
    issued=sorted([x for x in read(source/"observation/availability-receipt.json")["Decisions"] if x.get("Issued")],key=lambda x:x["At"])
    terminal=sorted(oldreport["Terminal"],key=lambda x:x["At"])
    need(len(issued)==len(terminal)==31 and oldreport["Matured"]==17 and not oldreport["Censored"],"HORIZON_EQ_PRIOR_TERMINALS")
    targets=[]
    for i,(x,y) in enumerate(zip(issued,terminal)):
        need(x["At"]<y["At"] and (i+1==len(issued) or y["At"]<issued[i+1]["At"]) and y["Lifecycle"]["Requests"]==y["Lifecycle"]["Fills"]==y["Lifecycle"]["CompleteEpisodes"]==1,"HORIZON_EQ_PRIOR_EPISODE_LINK")
        if not y["Matured"]:
            targets.append(dict(At=x["At"],Symbol=x["Symbol"],H=x["H"],Side=x["Side"],Rank=x["Rank"],TerminalAt=y["At"],UnknownEquityClocks=y["Lifecycle"]["UnknownEquityClocks"],
                MatureOrigins=x["MatureOrigins"],MatureDays=x["MatureDays"],ExpectedLifecycle=y["Lifecycle"]))
    need(len(targets)==14 and sum(x["UnknownEquityClocks"] for x in targets)==16 and all(x["UnknownEquityClocks"]>0 for x in targets),"HORIZON_EQ_FIXED_14")
    recovered=work/"successor-seed"
    got=bounded.restore(source/"protected-cipher",recovered,key,p["PriorRun"],old["Study"],p["PriorInputSha256"],p["PriorProtocolSha256"],required_paths=["observation-private.json"])
    need(got=={"observation-private.json":p["PriorPlainSha256"]},"HORIZON_EQ_EXACT_17")
    seed=read(root/"observer-seed.json")+read(recovered/"observation-private.json")
    need(len(seed)==19 and len({x["Id"] for x in seed})==19 and all(x["MonetaryComplete"] and not x["CurrentPolicy"] and x["AvailableAt"]<p["ObservationFrom"] for x in seed),"HORIZON_EQ_SEED")
    # Isolate the exact rejected episode scope. All immutable market inputs are hardlinked.
    eq=work/"eq-readback"/"model-input";eq.mkdir(parents=True)
    modified={"coverage.json","observation-forecasts.json","observation-origins.json","observer-seed.json"}
    for n in m["Files"]:
        if n not in modified:
            (eq/n).parent.mkdir(parents=True,exist_ok=True);os.link(root/n,eq/n)
    for n in modified-{"observer-seed.json"}:
        k="Day" if n=="coverage.json" else "At"
        write(eq/n,[x for x in read(root/n) if x[k]<p["ReadbackUntil"]])
    for n,d in oldbind["Files"].items():
        if n!="observer-seed.json":need(sha(eq/n)==d,"HORIZON_EQ_EXACT_OLD_MARKET_INPUT")
    write(eq/"observer-seed.json",seed);write(eq/"observer-eq-targets.json",targets)
    em=dict(m,Until=p["ReadbackUntil"],ObservationStart=p["ReadbackFrom"],ObservationEqWitnessReadback=True)
    em["Files"]={n:sha(eq/n) for n in [*m["Files"],"observer-eq-targets.json"]}
    write(eq/"manifest.json",em)
    forecasts,maturities,h2sha,h2count=restore_h2(work,root,m,p)
    write(root/"observation-forecasts.json",forecasts)
    write(root/"observation-h2-maturities.json",maturities);write(root/"observer-seed.json",seed)
    m.update(ObservationStart=p["ObservationFrom"],HorizonAwareObservation=True)
    m["Files"]={n:sha(root/n) for n in [*m["Files"],"observation-h2-maturities.json"]}
    write(root/"manifest.json",m)
    write(OUT/"extension-binding.json",dict(PriorInput=initial,PriorEvidenceCommit=p["PriorCommit"],ReadbackManifest=sha(eq/"manifest.json"),ReadbackFiles=em["Files"],
        NewManifest=sha(root/"manifest.json"),NewFiles=m["Files"],H2ForecastMemberSha256=h2sha,H2Forecasts=h2count,H2Maturities=len(maturities),ExactOldRejectedTargets=targets,SeedMatured=19,OriginalForecastsRefitted=0,SourceBrokerRequests=0,Orders=0))
def require_eq_parity(eq,targets):
    key=lambda x:(x["At"],x["Symbol"],x["H"],x["Side"],x["Rank"])
    expected={key(x):x for x in targets}
    rows=eq["Rows"]
    need(len(expected)==len(rows)==eq["Completed"]==eq["Issued"]==eq["TerminalParityCount"]==14 and
        eq["AllRecoverableTerminalParity"] is True and not eq["Censored"] and eq["NewlyQualified"]==0 and
        eq["OriginalPathFullyComparable"] is False and eq["EqAuthorityRestored"] is False and
        len({key(x) for x in rows})==14 and {key(x) for x in rows}==set(expected) and
        all(x["TerminalParity"] is True and x["ActualTerminal"]==expected[key(x)]["TerminalAt"] and
            x["Lifecycle"]==expected[key(x)]["ExpectedLifecycle"] and
            len(x["Witnesses"])==expected[key(x)]["UnknownEquityClocks"] and not x["NewlyQualified"] for x in rows),
        "HORIZON_EQ_ALL_14_RECOVERABLE_PARITY_REQUIRED")
def evaluate(work):
    p,_=check();b=read(OUT/"extension-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")),"HORIZON_EQ_OFFLINE")
    dll="research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll"
    for base,key,scope in [(work/"eq-readback","Readback","eq"),(work,"New","observation")]:
        root=base/"model-input";m=read(root/"manifest.json")
        need(sha(root/"manifest.json")==b[key+"Manifest"] and m["RegistrationSha256"]==sha(REG) and m["Files"]==b[key+"Files"] and all(sha(root/n)==v for n,v in m["Files"].items()),"HORIZON_EQ_INPUT_BINDING")
        output=OUT/scope;output.mkdir()
        subprocess.run(["dotnet",dll,"--annual-independent-observation",str(base),str(output)],check=True)
        if scope=="eq":require_eq_parity(read(output/"eq-readback.json"),b["ExactOldRejectedTargets"])
    eq=read(OUT/"eq/eq-readback.json");o=read(OUT/"observation/observation-result.json");a=read(OUT/"observation/availability-receipt.json")
    need(eq["Completed"]==14 and eq["NewlyQualified"]==0 and o["From"]==p["ObservationFrom"] and o["Until"]==p["ObservationUntil"] and o["Scheduled"]==168 and a["SeedMatured"]==19 and not o["PortfolioEvaluated"] and o["Orders"]==0,"HORIZON_EQ_RESULT")
    write(OUT/"summary.json",dict(EqTerminalParity=sum(x["TerminalParity"] for x in eq["Rows"]),EqTargetCount=14,EqNewlyQualified=0,H2Probes=sum(x["H"]==2 for x in o["Probes"]),H1Probes=sum(x["H"]==1 for x in o["Probes"]),NewMatured=o["Matured"],ObservedRepriced=sum(x["ObservedRepriced"] for x in o["Probes"]),AnnualQualification=False,SourceBrokerRequests=0,Orders=0))
def seal(work):
    root=work/"model-input";paths=[]
    for n in ("observation-private.json","gap-authority-private.json"):
        if (root/n).is_file():paths.append((root/n,n))
    for base,prefix,pattern in [(work/"eq-readback","eq","INDEPENDENT_NEXT_*.jsonl"),(work,"observation","INDEPENDENT_HORIZON_*.jsonl")]:
        paths.extend((f,prefix+"/"+f.name) for f in sorted((base/"model-input/spool").glob(pattern)))
    paths.extend((f,"eq/"+f.name) for f in sorted((work/"eq-readback/model-input").glob("eq-path-*.json")))
    if not paths or not (OUT/"extension-binding.json").is_file():return
    public,_=derive_recipient(observer.installed_key())
    seal_files(paths,OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"extension-binding.json"),complete=(OUT/"summary.json").is_file(),protocol_sha=sha(REG))
    write(OUT/"private-preservation.json",dict(Protected=True,ReceiptSha256=sha(OUT/"protected-cipher/checkpoint-receipt.json"),Orders=0))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
