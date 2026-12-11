"""Publish monetary forecast operands from exact conserved authentic output.
No labels, predictions, actions or books are regenerated; prices/features remain private.
"""
import argparse,gzip,hashlib,json,os,re,subprocess
from collections import Counter,defaultdict
from datetime import datetime
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .realized_remaining_operand_audit import verify as verify_realized
from .custody import unseal_new
from .custody_new import derive_recipient
from .owner_held_fx_durable_ciphertext import envelope
REG=Path("ops/intrahour-monetary-forecast-readback-20261211.json")
STUDY="OWNER_INTRAHOUR_MONETARY_FORECAST_READBACK_1"
ROOT="evidence/intrahour-held-action-labels"
PRIVATE="evidence/intrahour-held-action-labels-protected"
OUT=Path("evidence/intrahour-monetary-forecast-readback")
REPO="mariancradulescu/mxm-quant-cloud"
TOL=Decimal("1e-12")
MOMENT=set("CloseNet AlternativeNet Advantage ProbabilityPositiveAdvantage AdvantageQ10 AdvantageQ50 AdvantageQ90 EffectiveOrigins EffectiveDays".split())
ROW=set("Policy Cost Symbol Horizon Info Identity Position Origin DecisionAt OriginalUnits ResidualUnits CloseLabelIdentity HoldLabelIdentity ActualAvailableAt ActualAdvantage CloseIncrementalNet HoldIncrementalNet Estimate".split())
ESTIMATE=set("Key Rows DistinctOrigins Days LatestAvailableAt Prior Geometry Context".split())
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["SourceStudy"]=="OWNER_INTRAHOUR_HELD_ACTION_LABELS_1" and
        p["SourceRun"]==48879941673 and p["SourceCommit"]=="a517f74ca3245e5df34bea30bb0ac4133a67afd2" and
        p["SourceSummaryBlob"]=="34a4ec8332e35a08541922c6fa420e281a93f032" and
        p["SourceCheckpointBlob"]=="0896303a20fa5ed0f4ef83bc13089f166f616667" and
        p["SourceSha256"]=="8fb9283fd2def6852373624011c45eb0c36c804116f1417c48ceacd6422399a4" and
        p["SourceProtectedFiles"]==8 and p["MinimumOrigins"]==24 and p["MinimumDays"]==5 and
        p["ResourceRuns"]==[48872843512,48875077986,48875782793,48877096269,48878826518,48879941673] and
        not any(p[k] for k in ("ModelsRefitted","LabelsRegenerated","OriginalBooksReplayed","SourceBrokerRequests","Orders",
            "CloudActivated","KeyDurabilityCertified","FullEconomicManagementEffectCertified")),"FORECAST_READBACK_REGISTERED_SCOPE")
    return p
def gitbytes(p,path,blob=None):
    if blob is not None:
        need(subprocess.check_output(["git","rev-parse",p["SourceCommit"]+":"+path],text=True).strip()==blob,"FORECAST_SOURCE_BLOB")
    return subprocess.check_output(["git","show",p["SourceCommit"]+":"+path])
def parse(raw):return json.loads(raw,parse_float=Decimal)
def fetch(work):
    p=check();work.mkdir(parents=True,exist_ok=False)
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["SourceCommit"]],check=True)
    public=work/"public";private=work/"cipher";public.mkdir();private.mkdir()
    manifest=gitbytes(p,ROOT+"/SHA256SUMS").decode().splitlines();names=set()
    for line in manifest:
        digest,name=line.split(maxsplit=1);name=name.removeprefix("*").removeprefix("./")
        need(Path(name).name==name and name not in names and re.fullmatch("[a-f0-9]{64}",digest),"FORECAST_PUBLIC_MANIFEST")
        names.add(name);raw=gitbytes(p,ROOT+"/"+name)
        need(hashlib.sha256(raw).hexdigest()==digest,"FORECAST_PUBLIC_FILE_HASH")
        (public/name).write_bytes(raw)
    need("summary.json" in names and "realized-operands-index.json" in names,"FORECAST_PUBLIC_REQUIRED")
    gitbytes(p,ROOT+"/summary.json",p["SourceSummaryBlob"])
    r=parse(gitbytes(p,PRIVATE+"/checkpoint-receipt.json",p["SourceCheckpointBlob"]))
    need(r["Study"]==p["SourceStudy"] and r["RunId"]==str(p["SourceRun"]) and r["SourceSha256"]==p["SourceSha256"] and
        r["Complete"] and r["ExpectedFiles"]==p["SourceProtectedFiles"]==len(r["Files"]) and r["Orders"]==0 and
        not r["CloudActivated"],"FORECAST_ORIGINAL_CHECKPOINT")
    write(private/"checkpoint-receipt.json",r)
    expected={"checkpoint-receipt.json"};logical=set();recipient=set()
    for f in r["Files"]:
        need(re.fullmatch(r"CONTEXT_EXPANDING_(FLAT|REGIME)_UTILITY_RISK-S[02](-prequential)?\.json",f["Path"]) is not None and
            f["Path"] not in logical and f["Parts"],"FORECAST_PRIVATE_LOGICAL_ROSTER")
        logical.add(f["Path"]);offset=0
        for part in f["Parts"]:
            name=part["File"]
            need(re.fullmatch(r"part-[0-9]{6}\.sealed",name) is not None and name not in expected and part["Offset"]==offset,
                "FORECAST_PRIVATE_PART_ROSTER")
            expected.add(name);raw=gitbytes(p,PRIVATE+"/"+name)
            need(hashlib.sha256(raw).hexdigest()==part["CipherSha256"],"FORECAST_PRIVATE_CIPHER_HASH")
            recipient.add(envelope(raw,p["SourceRun"]));(private/name).write_bytes(raw);offset+=part["Bytes"]
        need(offset==f["Bytes"],"FORECAST_PRIVATE_FILE_BYTES")
    sealed=gitbytes(p,PRIVATE+"/manifest.sealed")
    need(hashlib.sha256(sealed).hexdigest()==r["ManifestCipherSha256"] and len(recipient)==1,"FORECAST_MANIFEST_CIPHER")
    recipient.add(envelope(sealed,p["SourceRun"]))
    need(len(recipient)==1,"FORECAST_RECIPIENT")
    (private/"manifest.sealed").write_bytes(sealed)
    # Official elapsed timestamps, not billed minutes or a controlled optimization benchmark.
    jobs=[]
    for run in p["ResourceRuns"]:
        x=json.loads(subprocess.check_output(["gh","api",f"repos/{REPO}/actions/runs/{run}/jobs?per_page=100"]))
        need(x["total_count"]==len(x["jobs"]) and len(x["jobs"])>0,"FORECAST_RESOURCE_JOB_COMPLETENESS")
        for j in x["jobs"]:
            need(j["run_id"]==run and j["status"]=="completed" and j["completed_at"] and j["started_at"],"FORECAST_RESOURCE_JOB_COMPLETE")
            jobs.append(dict(Run=run,Job=j["id"],Name=j["name"],Conclusion=j["conclusion"],
                StartedAt=j["started_at"],CompletedAt=j["completed_at"]))
    write(work/"resource-jobs.json",jobs)
    write(work/"fetch-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),SourceCommit=p["SourceCommit"],
        SourceSummaryBlob=p["SourceSummaryBlob"],SourceCheckpointBlob=p["SourceCheckpointBlob"],
        ProtectedFiles=8,CiphertextOnly=True,RecipientFingerprint=next(iter(recipient))))
def restore(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"FORECAST_RESTORE_NO_BROKER_OR_WRITER")
    binding=read(work/"fetch-binding.json")
    need(binding["RegistrationSha256"]==sha(REG),"FORECAST_RESTORE_REGISTRATION")
    private=work/"cipher";r=read(private/"checkpoint-receipt.json");key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    _,fingerprint=derive_recipient(key)
    need(fingerprint==binding["RecipientFingerprint"],"FORECAST_RESTORE_CURRENT_KEY")
    rawdir=work/"raw";rawdir.mkdir()
    manifest_cipher=(private/"manifest.sealed").read_bytes()
    need(hashlib.sha256(manifest_cipher).hexdigest()==r["ManifestCipherSha256"],"FORECAST_RESTORE_MANIFEST_CIPHER")
    manifest_plain=parse(gzip.decompress(unseal_new(manifest_cipher,key,r["RunId"])))
    restored=[]
    for f in r["Files"]:
        raw=bytearray()
        for part in f["Parts"]:
            cipher=(private/part["File"]).read_bytes()
            need(part["Offset"]==len(raw) and hashlib.sha256(cipher).hexdigest()==part["CipherSha256"],"FORECAST_RESTORE_PART_CIPHER")
            plain=gzip.decompress(unseal_new(cipher,key,r["RunId"]))
            need(len(plain)==part["Bytes"] and hashlib.sha256(plain).hexdigest()==part["PlainSha256"],"FORECAST_RESTORE_PART_PLAIN")
            raw.extend(plain)
        need(len(raw)==f["Bytes"] and hashlib.sha256(raw).hexdigest()==f["Sha256"],"FORECAST_RESTORE_FILE_PLAIN")
        (rawdir/f["Path"]).write_bytes(raw)
        restored.append(dict(File=f["Path"],Bytes=len(raw),Sha256=f["Sha256"]))
    # The complete internal manifest must agree with the public checkpoint roster.
    need(manifest_plain["Files"]==r["Files"] and manifest_plain["Study"]==p["SourceStudy"] and
        manifest_plain["RunId"]==str(p["SourceRun"]),"FORECAST_INTERNAL_MANIFEST")
    write(work/"restore-readback.json",dict(Study=STUDY,SourceCommit=p["SourceCommit"],Files=restored,
        ProtectedFilesRestored=8,ExactBytesRestored=True,DistinctRunnerGitRestore=True,
        ActionsOriginalRequired=False,CurrentAccessAuthorityVerified=True,KeyDurabilityCertified=False,KeyExported=False))
def equal(a,b):
    if a is None or b is None:return a is None and b is None
    return abs(a-b)<=TOL
def moment(x):
    need(set(x)==MOMENT and all(type(v) in (int,Decimal) for v in x.values()),"FORECAST_MOMENT_SCHEMA")
    need(equal(x["AlternativeNet"]-x["CloseNet"],x["Advantage"]) and
        0<=x["ProbabilityPositiveAdvantage"]<=1 and x["AdvantageQ10"]<=x["AdvantageQ50"]<=x["AdvantageQ90"] and
        x["EffectiveOrigins"]>0 and x["EffectiveDays"]>0,"FORECAST_MOMENT_ARITHMETIC")
def row(x,operands):
    need(set(x)==ROW and all(k in ("Estimate",) or v is None or type(v) in (str,int,Decimal) for k,v in x.items()),
        "FORECAST_PUBLIC_ALLOWLIST")
    c=operands[x["CloseLabelIdentity"]];h=operands[x["HoldLabelIdentity"]]
    need(c["Action"]=="CLOSE" and h["Action"]=="HOLD" and x["ResidualUnits"]==x["OriginalUnits"]==h["ResidualUnits"] and
        all(c[k]==h[k] for k in ("Position","Origin","DecisionAt","Symbol","Cost","HorizonHours","OriginalUnits","ComparisonKey")) and
        x["Position"]==c["Position"] and x["Origin"]==c["Origin"] and x["DecisionAt"]==c["DecisionAt"] and
        x["Symbol"]==c["Symbol"] and x["Cost"]==c["Cost"] and x["Policy"]==c["policy"] and x["Horizon"]==c["HorizonHours"] and
        equal(x["CloseIncrementalNet"],c["IncrementalNet"]) and equal(x["HoldIncrementalNet"],h["IncrementalNet"]) and
        equal(x["ActualAdvantage"],h["IncrementalNet"]-c["IncrementalNet"]) and
        x["ActualAvailableAt"]==max(c["AvailableAt"],h["AvailableAt"]),"FORECAST_PUBLIC_ACTUAL_OPERANDS")
    if x["Estimate"] is None:return
    e=x["Estimate"]
    need(set(e)==ESTIMATE and e["Key"]==c["ComparisonKey"] and e["DistinctOrigins"]>=24 and e["Days"]>=5 and
        e["Rows"]>=e["DistinctOrigins"] and e["LatestAvailableAt"]<x["DecisionAt"] and x["Info"] in ("Local","Relational"),
        "FORECAST_MATURITY_SUPPORT")
    for mode in ("Prior","Geometry","Context"):moment(e[mode])
def metrics(rows):
    both=[x for x in rows if x["Estimate"] is not None and x["ActualAdvantage"] is not None]
    result=dict(Rows=len(rows),Forecasts=sum(x["Estimate"] is not None for x in rows),
        KnownActual=sum(x["ActualAdvantage"] is not None for x in rows),MatchedForecastAndActual=len(both))
    for mode in ("Prior","Geometry","Context"):
        result[mode+"Mse"]=None if not both else sum((x["Estimate"][mode]["Advantage"]-x["ActualAdvantage"])**2 for x in both)/len(both)
    result["ContextVsPriorSignChanges"]=sum((x["Estimate"]["Prior"]["Advantage"]>0)!=(x["Estimate"]["Context"]["Advantage"]>0) for x in both)
    for mode in ("Prior","Context"):
        result[mode+"IsolatedAdvantage"]=sum((x["ActualAdvantage"] for x in both if x["Estimate"][mode]["Advantage"]>0),Decimal(0))
    return result
def verify(root,source):
    with localcontext() as ctx:
        ctx.prec=80
        verify_realized(source);operands={}
        for shard in read(source/"realized-operands-index.json"):
            for x in read(source/shard["File"]):operands[x["Identity"]]=x
        projections=read(root/"forecast-operands.json");identities=set();by=defaultdict(list)
        for x in projections:
            identity=(x["Policy"],x["Cost"],x["Identity"],x["Info"])
            need(identity not in identities,"FORECAST_IDENTITY_DUPLICATE");identities.add(identity)
            row(x,operands);by[(x["Policy"],x["Cost"],x["Symbol"],x["Info"],x["Horizon"])].append(x)
        reference=read(source/"summary.json");comparisons=[]
        for book in reference["Books"]:
            for cohort in book["Prequential"]:
                k=(book["Policy"],book["Cost"],cohort["Symbol"],cohort["Info"],cohort["Horizon"])
                actual=metrics(by.pop(k,[]));expected=cohort["Results"]
                need(all(equal(v,expected[n]) for n,v in actual.items()),"FORECAST_METRICS_RECONCILIATION")
                comparisons.append(dict(Policy=k[0],Cost=k[1],Symbol=k[2],Info=k[3],Horizon=k[4],**actual))
        need(not by,"FORECAST_UNEXPECTED_COHORT")
        return dict(Study=STUDY,ForecastOperandRows=len(projections),Comparisons=comparisons,
            ArithmeticVerified=True,ActualLabelsJoinedToPublicOperands=True,ModelRefitted=False,
            StatisticalIndependenceCertified=False,CommonCompetingCapitalKnown=False,
            PortfolioProfitMeasured=False,HistoricalBrokerMoneyCertified=False,IndependentConfirmation=False)
def project(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"FORECAST_PROJECT_CREDENTIAL_FREE")
    with localcontext() as ctx:
        ctx.prec=80;source=work/"public";verify_realized(source)
        operands={}
        for shard in read(source/"realized-operands-index.json"):
            for x in read(source/shard["File"]):operands[x["Identity"]]=x
        published=[];summary=read(source/"summary.json")
        for b in summary["Books"]:
            stem=b["Policy"]+"-S"+str(b["Cost"]);decisions=read(work/"raw"/(stem+".json"))
            scores=read(work/"raw"/(stem+"-prequential.json"));lookup={}
            for d in decisions:
                k=(d["Symbol"],d["At"],d["HorizonHours"])
                need(k not in lookup,"FORECAST_MULTIPLE_POSITION_CLOCK_REQUIRES_EXPLICIT_BINDING")
                lookup[k]=d
            for s in scores:
                d=lookup[(s["Symbol"],s["At"],s["Horizon"])]
                c=[a["Label"] for a in d["Actions"] if a["ResidualUnits"]==0]
                h=[a["Label"] for a in d["Actions"] if a["ResidualUnits"]>0]
                need(len(c)==len(h)==1 and c[0] is not None and h[0] is not None and h[0]["Action"]=="HOLD",
                    "FORECAST_PARTIAL_ACTION_REQUIRES_EXPLICIT_RESIDUAL_BINDING")
                a,z=(operands[v[0]["Identity"]] for v in (c,h))
                need(s["Cost"]==d["Cost"]==b["Cost"] and d["Policy"]==b["Policy"] and
                    equal(s["ActualAdvantage"],z["IncrementalNet"]-a["IncrementalNet"]) and
                    s["ActualAvailableAt"]==max(a["AvailableAt"],z["AvailableAt"]),"FORECAST_PROTECTED_PUBLIC_JOIN")
                e=s["Estimate"];projected=None
                if e is not None:
                    need(e["SourceIdentity"]=="CURRENT_EXPOSED" and e["DecisionAt"]==s["At"] and e["Information"]==s["Info"],
                        "FORECAST_ESTIMATE_SOURCE_CLOCK")
                    projected={k:e[k] for k in ("Key","Rows","DistinctOrigins","Days","LatestAvailableAt")}
                    for mode in ("Prior","Geometry","Context"):projected[mode]={k:e[mode][k] for k in sorted(MOMENT)}
                published.append(dict(Policy=b["Policy"],Cost=b["Cost"],Symbol=s["Symbol"],Horizon=s["Horizon"],Info=s["Info"],
                    Identity=s["Identity"],Position=a["Position"],Origin=a["Origin"],DecisionAt=s["At"],
                    OriginalUnits=d["OriginalUnits"],ResidualUnits=h[0]["ResidualUnits"],
                    CloseLabelIdentity=a["Identity"],HoldLabelIdentity=z["Identity"],ActualAvailableAt=s["ActualAvailableAt"],
                    ActualAdvantage=s["ActualAdvantage"],CloseIncrementalNet=a["IncrementalNet"],HoldIncrementalNet=z["IncrementalNet"],
                    Estimate=projected))
        OUT.mkdir(parents=True,exist_ok=False);write(OUT/"forecast-operands.json",published)
        write(OUT/"arithmetic-readback.json",verify(OUT,source))
        jobs=read(work/"resource-jobs.json");total=Decimal(0)
        for j in jobs:
            seconds=Decimal(str((datetime.fromisoformat(j["CompletedAt"])-datetime.fromisoformat(j["StartedAt"])).total_seconds()))
            need(seconds>=0,"FORECAST_RESOURCE_DURATION");j["ElapsedSeconds"]=seconds;total+=seconds
        write(OUT/"resource-usage.json",dict(Jobs=jobs,ObservedJobSeconds=total,ObservedJobMinutes=total/60,
            IncludesTechnicalFailures=True,IncludesOnlyRegisteredRuns=True,BilledMinutes=False,ControlledSavingsBenchmark=False))
        for name in ("fetch-binding.json","restore-readback.json"):shutil_copy(work/name,OUT/name)
        (OUT/"registration.json").write_bytes(REG.read_bytes())
def shutil_copy(a,b):b.write_bytes(a.read_bytes())
def literal():
    check()
    m=dict(CloseNet=Decimal(1),AlternativeNet=Decimal(2),Advantage=Decimal(1),ProbabilityPositiveAdvantage=Decimal("0.5"),
        AdvantageQ10=Decimal(-1),AdvantageQ50=Decimal(1),AdvantageQ90=Decimal(2),EffectiveOrigins=Decimal(24),EffectiveDays=Decimal(5))
    moment(m)
    from .guard import CaptureContractError
    for k,v in (("Advantage",Decimal(2)),("ProbabilityPositiveAdvantage",Decimal(2)),("AdvantageQ90",Decimal(-2)),("RawBid",Decimal(100))):
        bad=dict(m);bad[k]=v
        try:moment(bad)
        except CaptureContractError:continue
        raise RuntimeError("FORECAST_NEGATIVE_CONTROL")
    print("FORECAST_MONETARY_ALLOWLIST_AND_NEGATIVE_CONTROLS_PASS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","fetch","restore","project"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="fetch":fetch(v.work)
    elif v.stage=="restore":restore(v.work)
    else:project(v.work)
