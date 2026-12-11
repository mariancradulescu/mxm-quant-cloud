"""Recover the failed #48775538500 predictive study on independently conserved sources.
The original study, estimator, source hashes and support geometry are unchanged.
"""
import argparse, os, subprocess, shutil, tempfile
from pathlib import Path
from . import owner_independent_feature_consumption as original
from . import closed_bar_numeric_contract as numeric
from . import population_result_custody as custody
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need, CaptureContractError

REG=Path("ops/independent-feature-numeric-recovery-20261211.json")
STUDY="OWNER_INDEPENDENT_FEATURE_NUMERIC_RECOVERY_1"
LABELS=["CURRENT_EXPOSED","EARLIER_13W_EXPOSED"]
BASE=Path("evidence/independent-feature-numeric-recovery")
DLL=Path("research/NativeIndependentFeatureStudy/bin/Release/net10.0/Mxm.Replay.dll").resolve()

def check():
    p=read(REG);o=original.check()
    need(p==dict(Study=STUDY,OriginalStudy=original.STUDY,FailedRun=48775538500,FailedJob=149950691190,
        FailedRevision="0060c7fd782a0aafeffb56d8dc985732fabcdc2e",OriginalProgramBlob="2a951afec423dda0651fc8b998364d1831041188",
        Failure="JSON_STRING_AS_DECIMAL_AT_SERIES_BAR_CLOSE",NumericContract=numeric.VERSION,Populations=LABELS,
        IndependentPopulationConservation=True,OriginalResultsRewritten=False,Orders=0,CloudActivated=False,PortfolioEvaluated=False,
        IndependentConfirmation=False),"INDEPENDENT_NUMERIC_RECOVERY_REGISTRATION")
    # Prove the predictor body after the added preflight is exactly original.
    root=Path("research/NativeIndependentFeatureStudy/Program.cs")
    source=root.read_text();start=source.index("        // Strict deserializer shared")
    end=source.index('        Need(args.Length==2,"INDEPENDENT_FEATURE_ARGS");')
    import hashlib
    prior=(source[:start]+source[end:]).encode()
    need(hashlib.sha1(b"blob "+str(len(prior)).encode()+b"\x00"+prior).hexdigest()==p["OriginalProgramBlob"],"INDEPENDENT_PREDICTOR_BODY_UNCHANGED")
    return p,o

def spec_for(label):
    p,o=check()
    need(label in LABELS,"INDEPENDENT_RECOVERY_LABEL")
    return p,next(x for x in o["Sources"] if x["Label"]==label)

def roundtrip(target,private):
    output=private/"typed-roundtrip.json"
    subprocess.run(["dotnet",str(DLL),"--contract-roundtrip",str(target),str(output)],check=True)
    need(read(target)==read(output),"INDEPENDENT_NATIVE_NUMERIC_ROUNDTRIP")
    digest=sha(output);output.unlink()
    return digest

def prepare(work,label):
    p,spec=spec_for(label)
    if label==LABELS[0]:
        original.current.prepare(work)
        path=Path(read(work/"binding.json")["Source"])
    else:
        work.mkdir(mode=0o700,parents=True,exist_ok=False)
        cipher=work/"earlier-cipher";old=work/"earlier"
        original.verified_download(*original.earlier.CACHE,cipher)
        original.restore_checkpoint(cipher,old,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
            str(original.earlier.CACHE[1]),original.EARLIER_SHA,source_only=True)
        path=old/"source.json"
    need(sha(path)==spec["Sha256"],"INDEPENDENT_RECOVERY_SOURCE_HASH")
    raw=read(path);markets=raw["Markets"]
    # Audit additional bar geometries in the same authenticated source. They
    # are not predictor inputs; any incompatible domain is explicitly counted.
    census=[]
    for frame,width in (("M5",300000),("M15",900000),("H1",3600000)):
        subset=[x for x in markets if isinstance(x["Market"].get(frame),list)]
        if not subset:
            census.append(dict(Timeframe=frame,Status="NOT_PRESENT",Bars=0));continue
        if frame=="H1":
            series,report=numeric.series(subset,frame,width)
            need(len(subset)==len(markets) and report["Bars"]==spec["Bars"],"INDEPENDENT_RECOVERY_BAR_COUNT")
            census.append(dict(report,Status="VALIDATED"))
        else:
            from collections import Counter
            fields={k:Counter() for k in numeric.FIELDS};invalid=Counter();total=0
            for entry in subset:
                clocks=set()
                for b in entry["Market"][frame]:
                    total+=1
                    for k in numeric.FIELDS:fields[k][numeric.representation(b.get(k))]+=1
                    try:
                        row=numeric.bar(b,width,{k:Counter() for k in numeric.FIELDS})
                        need(row["CloseAt"] not in clocks,"BAR_DUPLICATE_CLOSE_CLOCK");clocks.add(row["CloseAt"])
                    except (CaptureContractError,ValueError,ArithmeticError) as ex:
                        # Only categorical contract code; no values or raw records.
                        invalid[str(ex) if isinstance(ex,CaptureContractError) else type(ex).__name__]+=1
            census.append(dict(Timeframe=frame,Status="INCOMPATIBILITIES_PRESENT" if invalid else "VALIDATED",
                Bars=total,FieldTokenTypes={k:dict(v) for k,v in fields.items()},InvalidReasons=dict(invalid),Symbols=len(subset)))
    target=work/"normalized-input.json"
    doc=dict(Study=original.STUDY,Source=label,SourceSha256=spec["Sha256"],Series=series)
    write(target,doc)
    need(read(target)==doc,"INDEPENDENT_EXACT_PYTHON_ROUNDTRIP")
    write(work/"numeric-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),OriginalRegistrationSha256=sha(original.REG),
        Source=spec,ProjectionSha256=sha(target),NumericContract=numeric.VERSION,BarCensus=census,
        OriginalSourceUnchanged=True,NoImputation=True,OriginalFailedRun=p["FailedRun"]))
    need(sha(path)==spec["Sha256"],"INDEPENDENT_SOURCE_UNCHANGED")

def evaluate(work,label):
    p,spec=spec_for(label)
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN")),"INDEPENDENT_RECOVERY_NO_CREDENTIALS")
    need(os.environ.get("MXM_NETWORK_ERRNO","").isdigit() and int(os.environ["MXM_NETWORK_ERRNO"])>0,"INDEPENDENT_RECOVERY_NETWORK_PROOF")
    b=read(work/"numeric-binding.json");target=work/"normalized-input.json"
    need(b["RegistrationSha256"]==sha(REG) and b["OriginalRegistrationSha256"]==sha(original.REG) and
        b["Source"]==spec and b["ProjectionSha256"]==sha(target),"INDEPENDENT_RECOVERY_PROJECTION_BINDING")
    native=roundtrip(target,work)
    private=work/"native-output"
    subprocess.run(["dotnet",str(DLL),str(target),str(private)],check=True)
    s=read(private/"summary.json");daily=read(private/"daily.json")
    need(s["Study"]==original.STUDY and s["Source"]==label and s["SourceSha256"]==spec["Sha256"] and s["Bars"]==spec["Bars"] and
        s["MatchedSupport"] and s["Features"]==[1,3,5,6,7,8] and s["ReferenceMatureWindow"]==72 and s["ReferenceMinimumRows"]==16 and
        s["ReferenceMinimumDays"]==3 and s["FullPrefixParityChecks"]>0 and s["OriginalPoliciesReplayed"]==s["SourceBrokerRequests"]==s["Orders"]==0 and
        not any(s[k] for k in ("PortfolioEvaluated","EconomicAdvantageCertified","IndependentConfirmation","CloudActivated")),"INDEPENDENT_RECOVERY_RESULT")
    need(bool(daily) and all(x["Horizon"] in (1,2) and x["Feature"] in s["Features"] and x["Cohort"] in
        ("V2_NEW_COLUMN","PREVIOUSLY_KNOWN_COLUMN") and x["N"]>0 for x in daily) and
        sum(x["N"] for x in daily)==sum(x["Matched"] for x in s["Coverage"]),"INDEPENDENT_RECOVERY_DAILY")
    # A validated population is copied only after strict input/result parity.
    dest=BASE/label;dest.mkdir(parents=True,exist_ok=False)
    for name in ("summary.json","daily.json"):shutil.copyfile(private/name,dest/name)
    shutil.copyfile(work/"numeric-binding.json",dest/"numeric-binding.json")
    custody.completed(dest,dict(Study=STUDY,Status="VALIDATED",Source=label,Run=os.environ["MXM_RUN_ID"],
        Revision=os.environ["MXM_REVISION"],RegistrationSha256=sha(REG),FailedRun=p["FailedRun"],
        SourceSha256=spec["Sha256"],ProjectionSha256=b["ProjectionSha256"],NativeRoundtripSha256=native,
        NativeTypedExact=True,NetworkBoundary=dict(SeparateNetworkNamespace=True,ExternalConnectFailed=True,ConnectErrno=int(os.environ["MXM_NETWORK_ERRNO"])),SummarySha256=sha(dest/"summary.json"),DailySha256=sha(dest/"daily.json"),
        IndependentPopulationOnly=True,FullStudyCertified=False,PortfolioEvaluated=False,Orders=0,CloudActivated=False))
    print("INDEPENDENT_POPULATION_VALIDATED",label,s["Bars"],flush=True)

def consolidate(root,run,revision):
    p,o=check();root=Path(root);results=[]
    for label in LABELS:
        dest=root/label
        if not dest.is_dir():
            results.append(dict(Source=label,Status="NO_VALIDATED_ARTIFACT"));continue
        h=custody.verify(dest);r=read(dest/"population-receipt.json")
        need(r["Study"]==STUDY and r["Source"]==label and r["Run"]==run and r["Revision"]==revision and
            r["Status"]=="VALIDATED" and r["RegistrationSha256"]==sha(REG) and r["SummarySha256"]==sha(dest/"summary.json") and
            r["DailySha256"]==sha(dest/"daily.json") and r["NativeTypedExact"] and r["Orders"]==0 and not r["CloudActivated"],
            "INDEPENDENT_POPULATION_CONSERVATION_BINDING")
        results.append(dict(Source=label,Status="VALIDATED",ManifestSha256=h,SummarySha256=r["SummarySha256"],DailySha256=r["DailySha256"]))
    count=sum(x["Status"]=="VALIDATED" for x in results)
    write(root/"study-status.json",dict(Study=STUDY,FailedRun=p["FailedRun"],Run=run,Revision=revision,
        Status="COMPLETE" if count==2 else "PARTIAL" if count else "NO_VALIDATED_POPULATION",ValidatedPopulations=count,
        Populations=results,AllPeriodsPreviouslyExposed=True,PortfolioEvaluated=False,EconomicAdvantageCertified=False,
        IndependentConfirmation=False,Orders=0,CloudActivated=False))
    return count

def literal():
    check();numeric.literal()
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp);target=root/"input.json";out=root/"out.json"
        raw=dict(OpenAt=1,CloseAt=3600001,TickVolume=0,Open="1.2345678901234567890123456789",High=2,Low=1,Close="1.25")
        series,_=numeric.series([dict(Market=dict(Name="X",OfficialAssetClass=None,H1=[raw]))],"H1",3600000)
        doc=dict(Study=original.STUDY,Source="SYNTHETIC",SourceSha256="0"*64,Series=series)
        write(target,doc);roundtrip(target,root)
        doc["Series"][0]["Bars"][0]["Close"]="1.25";write(target,doc)
        r=subprocess.run(["dotnet",str(DLL),"--contract-roundtrip",str(target),str(out)])
        need(r.returncode==2 and not out.exists(),"INDEPENDENT_STRICT_CONSUMER_STRING_REJECTED")
        # A partial valid population is not confused with complete study.
        leaf=root/"population";leaf.mkdir();write(leaf/"summary.json",dict(Valid=True));write(leaf/"daily.json",[])
        custody.completed(leaf,dict(Status="VALIDATED",SummarySha256=sha(leaf/"summary.json"),DailySha256=sha(leaf/"daily.json")))
        custody.verify(leaf)
        (leaf/"daily.json").write_text("tampered")
        rejected=False
        try:custody.verify(leaf)
        except CaptureContractError:rejected=True
        need(rejected,"INDEPENDENT_PARTIAL_CUSTODY_TAMPER_CONTROL")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","consolidate"])
    a.add_argument("--work",type=Path);a.add_argument("--label",choices=LABELS);a.add_argument("--run");a.add_argument("--revision");v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="prepare":prepare(v.work,v.label)
    elif v.stage=="evaluate":evaluate(v.work,v.label)
    else:consolidate(v.work,v.run,v.revision)
