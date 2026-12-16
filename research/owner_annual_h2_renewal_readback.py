"""Exact source custody and economic lineage of the already registered #1230 run.
Independent census preservation even if Evaluate fails. No original tick replay.
"""
import argparse, gzip, hashlib, json, os, subprocess, time, zipfile
from collections import Counter, defaultdict
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from .custody import unseal_new
from . import bounded_result_restore as bounded
from . import owner_annual_complete_monetary_readback as accepted
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("ops/annual-h2-renewal-readback-20261216.json")
STUDY="OWNER_ANNUAL_H2_RENEWAL_READBACK_1"
RUN=49775492110
REVISION="ae35dc593fa5e5577d1ae6e1f22034ea950dc0b7"
H2RUN=48219389549
H2ART=16244612498
H2SHA="cfadcf43eff35a68c2204b75a37cb6fe88bc7b6e51cbc40e75deaca7f915060a"
H2BRANCH="evidence/annual-h2-source-custody-16244612498"
CENSUSBRANCH="evidence/annual-h2-census-49775492110"
LINEAGEBRANCH="evidence/annual-h2-lineage-49775492110"
H2ROOT="evidence/annual-h2-source-custody/"
CENSUSROOT="evidence/annual-h2-census/"
LINEAGEROOT="evidence/annual-h2-lineage/"
ARM="ANNUAL_H2_OBSERVER_RENEWAL"
def check():
    p=read(REG)
    need(p=={"Study":"OWNER_ANNUAL_H2_RENEWAL_READBACK_1","Run":49775492110,"Revision":"ae35dc593fa5e5577d1ae6e1f22034ea950dc0b7","SourceStudy":"OWNER_ANNUAL_H2_OBSERVER_RENEWAL_1","H2Run":48219389549,"H2Artifact":16244612498,"H2Bytes":67336661,"H2Sha256":"cfadcf43eff35a68c2204b75a37cb6fe88bc7b6e51cbc40e75deaca7f915060a","OriginalDonorRun":49748176630,"OriginalDonorCommit":"030ae7d002fbcce72d7acf1923bf9ec065624903","OriginalDonorSource":"4f82585d554ee137f1cbd81853470e13fd367bf0da26442254e2c7af6d4a1d89","OriginalDonorProtocol":"2489e938b5d5cf2e392132d10589b6b60e5b7b13e7505d2c36b739481c72acfa","OriginalDonorForecastSha256":"d98f98e8c063864b169613f116eec3cdf6b2a8d2f8f6be3a0220d41d44f3052a","CensusRows":234420,"CensusShards":1832,"OriginalPoliciesReplayed":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"CapitalResets":0,"Qualification":False},"H2_READBACK_REGISTRATION")
    return p
def gh(endpoint):
    return json.loads(subprocess.check_output(["gh","api",endpoint]))
def run_state():
    repo=os.environ["GITHUB_REPOSITORY"]
    run=gh(f"repos/{repo}/actions/runs/{RUN}")
    need(run["id"]==RUN and run["head_sha"]==REVISION and run["event"]=="push" and run["head_branch"]=="main" and
        run["run_attempt"]==1 and run["actor"]["login"]=="mariancradulescu" and run["actor"]["id"]==322088485,
        "H2_READBACK_RUN_IDENTITY")
    return run
def source_job(name):
    repo=os.environ["GITHUB_REPOSITORY"]
    while True:
        run=run_state()
        jobs=gh(f"repos/{repo}/actions/runs/{RUN}/jobs?per_page=100")["jobs"]
        matches=[j for j in jobs if j["name"]==name]
        need(len(matches)<=1,"H2_READBACK_JOB_UNIQUE")
        if matches and matches[0]["status"]=="completed":return matches[0]
        need(run["status"]!="completed","H2_READBACK_JOB_MISSING")
        time.sleep(30)
def artifact(name):
    repo=os.environ["GITHUB_REPOSITORY"]
    pages=json.loads(subprocess.check_output(["gh","api","--paginate","--slurp",f"repos/{repo}/actions/runs/{RUN}/artifacts?per_page=100"]))
    rows=[a for page in pages for a in page["artifacts"] if a["name"]==name]
    need(len(rows)==1 and rows[0]["workflow_run"]["id"]==RUN and not rows[0]["expired"] and
        rows[0]["digest"].startswith("sha256:") and len(rows[0]["digest"])==71,"H2_READBACK_ARTIFACT_IDENTITY")
    return rows[0]
def branch_commit(branch):
    raw=subprocess.check_output(["git","ls-remote","--heads","origin","refs/heads/"+branch],text=True).splitlines()
    need(len(raw)<=1,"H2_DURABLE_BRANCH_UNIQUE")
    return raw[0].split()[0] if raw else None
def durable_push(root,branch):
    root=Path(root)
    (root/"revision.txt").write_text(subprocess.check_output(["git","rev-parse","HEAD"],text=True))
    files=sorted(p for p in root.rglob("*") if p.is_file() and p.name!="DURABLE_SHA256SUMS")
    (root/"DURABLE_SHA256SUMS").write_text("".join(sha(f)+"  "+str(f.relative_to(root))+"\n" for f in files))
    subprocess.run(["sha256sum","-c","DURABLE_SHA256SUMS"],cwd=root,check=True)
    need(branch_commit(branch) is None,"H2_DURABLE_EXISTING_BRANCH_NO_OVERWRITE")
    subprocess.run(["git","config","user.name","github-actions[bot]"],check=True)
    subprocess.run(["git","config","user.email","41898282+github-actions[bot]@users.noreply.github.com"],check=True)
    subprocess.run(["git","switch","-c",branch],check=True)
    subprocess.run(["git","add","-f",str(root)],check=True)
    subprocess.run(["git","commit","-m","Conserve authenticated "+branch],check=True)
    subprocess.run(["git","push","origin","HEAD:refs/heads/"+branch],check=True)
    print("DURABLE_COMMIT",subprocess.check_output(["git","rev-parse","HEAD"],text=True).strip(),flush=True)
def exact_zip_extract(path,folder):
    need(sha(path)==H2SHA and path.stat().st_size==67336661,"H2_DURABLE_ARCHIVE_BYTES")
    folder.mkdir(mode=0o700)
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        need(len(names)==len(set(names)) and all(not Path(n).is_absolute() and ".." not in Path(n).parts for n in names),
            "H2_DURABLE_ZIP_PATHS")
        z.extractall(folder)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=folder,check=True)
def h2_preserve(work):
    check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    archive=work/"original.zip"
    verified_download(H2ART,H2RUN,H2SHA,work/"original",archive_copy=archive)
    need(archive.stat().st_size==67336661,"H2_ARCHIVE_SIZE")
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=work/"original",check=True)
    root=Path(H2ROOT);root.mkdir(parents=True,exist_ok=False)
    (root/"registration.json").write_bytes(REG.read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();public,_=derive_recipient(key)
    run=os.environ["GITHUB_RUN_ID"]
    seal_files([(archive,"original.zip")],root/"protected-cipher",public,run,STUDY,H2SHA,protocol_sha=sha(REG))
    write(root/"source-binding.json",dict(Study=STUDY,OriginalRun=H2RUN,Artifact=H2ART,OriginalArchiveSha256=H2SHA,
        Bytes=archive.stat().st_size,ForecastMemberSha256=sha(work/"original/forecast-receipts.json.gz"),
        CustodyRun=run,ProtocolSha256=sha(REG),EncryptedOnly=True,Orders=0,SourceBrokerRequests=0))
    durable_push(root,H2BRANCH)
def restore_h2_archive(work,folder,p):
    # Prefer retained authenticated bytes. Before custody exists, use the exact original artifact.
    need((p["H2ForecastRun"],p["H2ForecastArtifact"],p["H2ForecastSha256"])==(H2RUN,H2ART,H2SHA),"H2_DURABLE_REQUEST_PIN")
    commit=branch_commit(H2BRANCH)
    if commit is None:
        verified_download(H2ART,H2RUN,H2SHA,folder)
        return None
    target=work/"h2-durable-source"
    accepted.restore_git(commit,H2ROOT,target,"DURABLE_SHA256SUMS")
    b=read(target/"source-binding.json")
    need(b["Study"]==STUDY and b["OriginalRun"]==H2RUN and b["Artifact"]==H2ART and b["OriginalArchiveSha256"]==H2SHA and
        b["ProtocolSha256"]==sha(target/"registration.json")==sha(REG) and b["Bytes"]==67336661,"H2_DURABLE_BINDING")
    clear=work/"h2-durable-clear";key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    got=bounded.restore(target/"protected-cipher",clear,key,b["CustodyRun"],STUDY,H2SHA,b["ProtocolSha256"],required_paths=["original.zip"])
    need(got=={"original.zip":H2SHA},"H2_DURABLE_EXACT_ARCHIVE")
    exact_zip_extract(clear/"original.zip",folder)
    need(sha(folder/"forecast-receipts.json.gz")==b["ForecastMemberSha256"],"H2_DURABLE_MEMBER_PARITY")
    return commit
def h2_readback(work):
    check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    commit=restore_h2_archive(work,work/"restored",dict(H2ForecastRun=H2RUN,H2ForecastArtifact=H2ART,H2ForecastSha256=H2SHA))
    need(commit is not None,"H2_DURABLE_READBACK_REQUIRED")
    root=Path("evidence/annual-h2-source-custody-readback");root.mkdir(parents=True,exist_ok=False)
    write(root/"readback.json",dict(SourceCommit=commit,Artifact=H2ART,ArchiveSha256=H2SHA,Bytes=67336661,
        ExactArchiveRestored=True,ForecastMemberSha256=sha(work/"restored/forecast-receipts.json.gz"),
        DistinctRunner=True,Orders=0,SourceBrokerRequests=0))
    durable_push(root,"evidence/annual-h2-source-custody-readback-16244612498")
def census_validate(c):
    from . import owner_annual_h2_observer_renewal as original
    need(c["SourceCommit"]==original.SOURCE and c["Rows"]==234420 and c["Shards"]==1832 and
        c["AllIndexedShardsHashVerified"] and c["OriginalPoliciesReplayed"]==c["Orders"]==0 and
        len(c["Arms"])==3,"H2_CENSUS_RESULT_SCOPE")
    for x,name,blob,counts in zip(c["Arms"],original.ARMS,original.INDEXES,original.COUNTS):
        need(x["Arm"]==name and x["IndexBlob"]==blob and (x["Shards"],x["Rows"])==counts and
            sum(x["ExactDecisionCounts"].values())==x["Rows"],"H2_CENSUS_EXACT_ARM")
def census_preserve(work):
    check();job=source_job("census")
    need(job["conclusion"]=="success","H2_ORIGINAL_CENSUS_NOT_SUCCESS")
    a=artifact("original-annual-admission-full-census")
    work.mkdir(mode=0o700,parents=True,exist_ok=False)
    root=Path(CENSUSROOT);root.mkdir(parents=True,exist_ok=False)
    verified_download(a["id"],RUN,a["digest"][7:],work/"original",archive_copy=root/"original.zip")
    c=read(work/"original/admission-census.json");census_validate(c)
    (root/"admission-census.json").write_bytes((work/"original/admission-census.json").read_bytes())
    write(root/"binding.json",dict(SourceRun=RUN,SourceRevision=REVISION,SourceJob=job["id"],Artifact=a["id"],
        ArchiveSha256=a["digest"][7:],CensusSha256=sha(root/"admission-census.json"),Rows=c["Rows"],Shards=c["Shards"],
        IndexBlobs=[x["IndexBlob"] for x in c["Arms"]],EvaluateDependency=False,OriginalPoliciesReplayed=0,Orders=0))
    durable_push(root,CENSUSBRANCH)
def census_readback(work):
    check();commit=branch_commit(CENSUSBRANCH);need(commit is not None,"H2_CENSUS_DURABLE_BRANCH")
    accepted.restore_git(commit,CENSUSROOT,work,"DURABLE_SHA256SUMS")
    b=read(work/"binding.json");c=read(work/"admission-census.json");census_validate(c)
    need(b["SourceRun"]==RUN and b["SourceRevision"]==REVISION and b["ArchiveSha256"]==sha(work/"original.zip") and
        b["CensusSha256"]==sha(work/"admission-census.json") and not b["EvaluateDependency"],"H2_CENSUS_READBACK_BINDING")
    with zipfile.ZipFile(work/"original.zip") as z:
        need(z.namelist()==["admission-census.json"] and hashlib.sha256(z.read("admission-census.json")).hexdigest()==b["CensusSha256"],"H2_CENSUS_ARCHIVE_MEMBER")
    root=Path("evidence/annual-h2-census-readback");root.mkdir(parents=True,exist_ok=False)
    write(root/"readback.json",dict(SourceCommit=commit,**b,DistinctRunner=True,ExactArchiveAndCensusReadBack=True))
    durable_push(root,"evidence/annual-h2-census-readback-49775492110")
def rows_from_shards(root,prefix):
    seen=set()
    for ix in read(root/(prefix+"-index.json")):
        name=bounded.safe_name(ix["File"]);need(Path(name).name==name and name.startswith(prefix+"-") and name not in seen,"H2_LINEAGE_SHARD")
        seen.add(name);path=root/name
        need(sha(path)==ix["Sha256"],"H2_LINEAGE_SHARD_SHA")
        batch=read(path);need(len(batch)==ix["Rows"],"H2_LINEAGE_SHARD_ROWS")
        yield from batch
def original_h1(work,key,p):
    # Authenticate the original manifest and only its exact forecast parts.
    # No unrelated ledger decrypted, and no market-tape execution.
    commit=p["OriginalDonorCommit"];prefix="evidence/annual-donor-consolidation/protected-cipher/"
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
    def member(n):return subprocess.check_output(["git","show",commit+":"+prefix+n])
    receipt=json.loads(member("checkpoint-receipt.json"));bounded.inventory(receipt)
    need(receipt["RunId"]==str(p["OriginalDonorRun"]) and receipt["Study"]=="OWNER_ANNUAL_DONOR_CONSOLIDATION_1" and receipt["Complete"] and
        receipt["SourceSha256"]==p["OriginalDonorSource"] and receipt["ProtocolSha256"]==p["OriginalDonorProtocol"],"H2_ORIGINAL_DONOR_AUTHORITY")
    cipher=member("manifest.sealed");need(hashlib.sha256(cipher).hexdigest()==receipt["ManifestCipherSha256"],"H2_ORIGINAL_MANIFEST_HASH")
    authenticated=json.loads(gzip.decompress(unseal_new(cipher,key,str(p["OriginalDonorRun"]))))
    need(authenticated=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"},"H2_ORIGINAL_MANIFEST_AUTHENTIC")
    entries=[x for x in receipt["Files"] if x["Path"]=="annual-donor-issued-forecasts.json"]
    need(len(entries)==1 and entries[0]["Sha256"]==p["OriginalDonorForecastSha256"],"H2_ORIGINAL_FORECAST_ROSTER")
    spec=entries[0];target=work/"original-h1.json"
    with target.open("xb") as output:
        for part in spec["Parts"]:
            raw=member(part["File"]);need(hashlib.sha256(raw).hexdigest()==part["CipherSha256"],"H2_ORIGINAL_PART_CIPHER")
            plain=gzip.decompress(unseal_new(raw,key,str(p["OriginalDonorRun"])))
            need(len(plain)==part["Bytes"] and hashlib.sha256(plain).hexdigest()==part["PlainSha256"] and output.tell()==part["Offset"],"H2_ORIGINAL_PART_PLAIN")
            output.write(plain)
    need(target.stat().st_size==spec["Bytes"] and sha(target)==spec["Sha256"],"H2_ORIGINAL_FORECAST_BYTES")
    return read(target)
def lineage(work):
    p=check();job=source_job("evaluate")
    need(job["conclusion"]=="success","H2_ORIGINAL_EVALUATE_NOT_SUCCESS")
    a=artifact("annual-h2-observer-renewal")
    work.mkdir(mode=0o700,parents=True,exist_ok=False)
    root=work/"actual";verified_download(a["id"],RUN,a["digest"][7:],root)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=root,check=True)
    need((root/"revision.txt").read_text().strip()==REVISION and read(root/"registration.json")["Study"]==p["SourceStudy"],"H2_LINEAGE_REVISION")
    s=read(root/"summary.json");book=s["Books"][0]
    need(s["Study"]==p["SourceStudy"] and len(s["Books"])==1 and book["Name"]==ARM and s["RawTickRecords"]==524180558 and
        s["CapitalResets"]==s["Orders"]==0 and s["InitialCapitalEurPerAlternative"]==300,"H2_LINEAGE_SUMMARY")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();private=work/"actual-private"
    selected=[ARM+"-events.json",ARM+"-continuation.json","annual-h2-observer-issued-forecasts.json"]
    got=bounded.restore(root/"protected-cipher",private,key,RUN,p["SourceStudy"],sha(root/"input-binding.json"),sha(root/"registration.json"),required_paths=selected)
    old=original_h1(work,key,p);new=read(private/"annual-h2-observer-issued-forecasts.json")
    def forecast_key(x):return (x["Symbol"],x["H"],x["At"],x["Target"])
    left={forecast_key(x):x for x in old};right={forecast_key(x):x for x in new if x["H"]==1}
    need(len(left)==len(old)==63106 and len(right)==63106 and set(left)==set(right),"H2_EXACT_H1_ROSTER")
    mismatches=sum(left[k]!=right[k] for k in left)
    from . import owner_annual_h2_observer_renewal as renewal
    from . import owner_annual_observer_common_capital as common
    seed={x["Id"]:x for x in renewal.restore_seed(work)}
    ref=work/"reference"
    obs,_,_=common.observer.check()
    accepted.restore_git(obs["ReferenceCommit"],"evidence/complete-cycle-joint-capital/",ref,"DURABLE_SHA256SUMS",required_prefixes=["reference-complete-cycles.json"])
    need(sha(ref/"reference-complete-cycles.json")==obs["ReferenceSha256"],"H2_REFERENCE_BANK_HASH")
    reference=common.unique_by(read(ref/"reference-complete-cycles.json"),"Id","H2_REFERENCE_BANK_UNIQUE")
    own=common.unique_by(read(private/(ARM+"-continuation.json"))["OwnCycles"],"Id","H2_OWN_UNIQUE")
    feedback=read(root/(ARM+"-complete-cycle-feedback.json"))
    need(own==common.unique_by(feedback,"Id","H2_FEEDBACK_UNIQUE"),"H2_OWN_FEEDBACK_PARITY")
    events=[x for x in accepted.array(private/(ARM+"-events.json")) if x["Kind"] in ("REQUEST_OPEN","OPEN_FILL","MODEL_OPEN_INTENT_EXPIRED")]
    admissions=[x for x in rows_from_shards(root,ARM+"-admissions") if x.get("Decision") in
        ("JOINT_REQUEST_OPEN","OBSERVER_COMMON_REQUEST_SOURCES","ROBUST_FILL_DISTRIBUTION_REVALIDATION","ROBUST_FILL_OVERLAPPING_GATES")]
    closed=read(root/(ARM+"-closed.json"))
    report,requests=common.reconcile_arm(ARM,admissions,events,closed,reference,seed,own)
    need(report["CompleteEpisodes"]==book["CompleteEpisodes"],"H2_ACTUAL_COMPLETE_PARITY")
    all_sources={**reference,**seed,**own}
    final_fills={x["PositionId"]:x for x in events if x["Kind"]=="OPEN_FILL"}
    gates={(x["Id"],x["At"]):x for x in admissions if x.get("Decision")=="ROBUST_FILL_OVERLAPPING_GATES"}
    by_month=defaultdict(Counter);support=defaultdict(Counter)
    import datetime
    def month(at):return datetime.datetime.fromtimestamp(at/1000,datetime.timezone.utc).strftime("%Y-%m")
    for id,x in requests.items():
        ids=x["SourceIds"];rows=[all_sources[z] for z in ids]
        need(all((v["Symbol"],v["Side"],v["Horizon"])==(x["Symbol"],x["Side"],x["H"]) for v in rows) and
            len({v["OriginAt"] for v in rows})==len(rows),"H2_SOURCE_GROUP_AND_DEDUP")
        need(not ids or abs(sum(x["SourceWeights"])-Decimal(1))<=Decimal("0.00000000000000000001"),"H2_SOURCE_WEIGHT_MASS")
        m=by_month[month(x["At"])];m["Requests"]+=1
        m["ObserverSourceOccurrences"]+=sum(z in seed for z in ids);m["OwnSourceOccurrences"]+=sum(z in own for z in ids)
        if id in final_fills:
            f=final_fills[id];g=gates[(id,f["At"])]
            need(g["DistributionAndCurrentContractAllowed"] and g["FundingKnown"] and not g["MarginExceeded"] and not g["IndividualRiskExceeded"] and
                not g["StopAlreadyReached"],"H2_ACTUAL_FILL_OVERLAPPING_GATE")
            m["ActualFills"]+=1;m["ActualFillsUsingObserver"]+=bool(x["ObserverSourceIds"])
            m["ActualFillsUsingOwn"]+=any(z in own for z in ids)
        k=(x["Symbol"],x["Side"],x["H"]);support[k]["Requests"]+=1;support[k]["SelectedObserverOccurrences"]+=sum(z in seed for z in ids)
    for x in rows_from_shards(root,ARM+"-complete-cycle-support"):
        k=(x["Symbol"],x["Side"],x["H"]);c=support[k]
        c["Evaluations"]+=1;c["SelectedObserverOrigins"]+=x["IndependentObservationOrigins"]
        c["SelectedOwnOrigins"]+=x["OwnPolicyOrigins"];c["SelectedAllOrigins"]+=x["CompleteCycleOrigins"]
        if x["CompleteCycleOrigins"]:need(x["LastAvailableAt"]<x["At"] and x["LatestEconomicOriginAt"]<x["Origin"],"H2_SUPPORT_CAUSALITY")
    for x in own.values():
        m=by_month[month(x["AvailableAt"])];m["MatureOwnCycles"]+=1
    rootout=Path(LINEAGEROOT);rootout.mkdir(parents=True,exist_ok=False)
    write(rootout/"lineage.json",dict(Study=STUDY,SourceRun=RUN,SourceRevision=REVISION,SourceJob=job["id"],
        Artifact=a["id"],ArtifactSha256=a["digest"][7:],OriginalH1Forecasts=len(left),ComparedH1Forecasts=len(right),
        H1ForecastMismatches=mismatches,H1ExactParity=mismatches==0,H2AndObserverEffectsIsolated=False,
        AllRequestSourceTemporalViolations=0,AllActualFillSourceTemporalViolations=0,ActualFillRosterReconciled=True,
        ObserverLinkedAccountingIsCausalAttribution=False,Report=report,ByMonth=[dict(Month=k,**v) for k,v in sorted(by_month.items())],
        ByGroup=[dict(Symbol=k[0],Side=k[1],H=k[2],**v) for k,v in sorted(support.items())],
        NetEur=book["ModelClosedNetEur"],GrossEur=s["Money"][0]["ModelClosedGrossEur"],Orders=0,CapitalResets=0,
        OriginalPoliciesReplayed=0,NewObservationGenerationCertified=False,AnnualQualification=False))
    durable_push(rootout,LINEAGEBRANCH)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","h2","h2-readback","census","census-readback","lineage"])
    a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:{"h2":h2_preserve,"h2-readback":h2_readback,"census":census_preserve,"census-readback":census_readback,"lineage":lineage}[v.stage](v.work)
