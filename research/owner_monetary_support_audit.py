"""Audit existing monetary support and raw tick provenance; no economic policy replay."""
import argparse,hashlib,json,os,subprocess,urllib.request
from pathlib import Path
from . import owner_information_sufficiency as current
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_pav1_market_time import restore_checkpoint
from . import owner_financing_preflight_calendar_2 as earlier
from .verified_research_cache import sha
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .decode import need
REG=Path("ops/monetary-support-audit-20261207.json")
OUT=Path("evidence/monetary-support-audit")
EARLIER_SHA="a3bc3a335d35484a2ee77d0d11e703a181cf2576c5e3c30f46426a0aec9e3119"
REPO="mariancradulescu/mxm-quant-cloud"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_MONETARY_SUPPORT_AUDIT_1" and p["CurrentSourceSha256"]==current.check()["SourceSha256"] and
        p["EarlierSourceSha256"]==EARLIER_SHA and p["MinimumRows"]==24 and p["MinimumDays"]==5 and
        p["ConstructionModes"]==["RAW168_THEN_COMMON","COMMON168","COMMON168_168H","COMMON168_336H"] and
        p["PolicyEvaluations"]==p["SourceBrokerRequests"]==p["Orders"]==0 and not p["CloudActivated"] and
        not p["IndependentConfirmation"] and p["AllEconomicPeriodsAlreadyExposed"],"SUPPORT_AUDIT_SCOPE")
    return p
def download(commit,path,target,expected=None):
    url="https://raw.githubusercontent.com/"+REPO+"/"+commit+"/"+path
    with urllib.request.urlopen(urllib.request.Request(url,headers={"User-Agent":"MXM-fixed-frozen-witness"}),timeout=180) as r:data=r.read()
    digest=hashlib.sha1(b"blob "+str(len(data)).encode()+b"\0"+data).hexdigest()
    if expected:need(digest==expected,"SUPPORT_FROZEN_BLOB")
    target.write_bytes(data);return dict(Commit=commit,Path=path,Blob=digest,Sha256=sha(target))
def prepare(work):
    p=check();current.prepare(work)
    binding=read(work/"binding.json");now=Path(binding["Source"])
    cipher=work/"earlier-cipher";old=work/"earlier"
    verified_download(*earlier.CACHE,cipher)
    restore_checkpoint(cipher,old,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(earlier.CACHE[1]),EARLIER_SHA,source_only=True)
    need(sha(old/"source.json")==EARLIER_SHA and (old/"verified-protection").is_dir(),"SUPPORT_EARLIER_CACHE")
    need((now.parent/"verified-protection").is_dir(),"SUPPORT_CURRENT_RAW_TAPE")
    frozen=work/"frozen";frozen.mkdir();receipts=[]
    receipts.append(download("01a6796fa6732a4d6edb00def2588e4368004761","evidence/joint-net-capital/book-NET_CONTEXT-S2.json",frozen/"book.json","e68e2836ab161282afaf0bc58d4b646705d9d123"))
    receipts.append(download("4a3b7617ce80d0e9dd03c125b6fcbf19fa68f340","evidence/joint-net-attribution/frozen-risk-overrun.json",frozen/"risk.json","c33b44ad4c1dc07ec475be9e4b8aa8664db3c7b3"))
    receipts.append(download("4a3b7617ce80d0e9dd03c125b6fcbf19fa68f340","evidence/joint-net-attribution/selected-opportunities.json",frozen/"selected.json"))
    sources=[dict(Label="CURRENT_EXPOSED",Source=str(now),Plan=str(work/"information-plan.json"),TickDirectory=str(now.parent/"verified-protection"),SourceSha256=p["CurrentSourceSha256"]),
        dict(Label="EARLIER_13W_EXPOSED",Source=str(old/"source.json"),Plan=str(old/"pav-market-protocol.json"),TickDirectory=str(old/"verified-protection"),SourceSha256=EARLIER_SHA)]
    manifests=[]
    for spec in sources:
        files=[dict(File=f.name,Bytes=f.stat().st_size,Sha256=sha(f)) for f in sorted(Path(spec["TickDirectory"]).iterdir()) if f.is_file()]
        need(files and all("/" not in f["File"] for f in files),"SUPPORT_TICK_MANIFEST")
        manifests.append(dict(Source=spec["Label"],Files=files,SourceSha256=spec["SourceSha256"],PlanSha256=sha(Path(spec["Plan"]))))
    write(work/"support-manifest.json",dict(Sources=sources,FrozenBook=str(frozen/"book.json"),FrozenRisk=str(frozen/"risk.json"),FrozenSelection=str(frozen/"selected.json")))
    write(work/"source-provenance.json",dict(Sources=manifests,FrozenWitnesses=receipts,OriginalArchivesUnchanged=True,NoBrokerRequests=True))
def evaluate(work):
    p=check();manifest=read(work/"support-manifest.json")
    for spec in manifest["Sources"]:need(sha(Path(spec["Source"]))==spec["SourceSha256"],"SUPPORT_INPUT_SOURCE")
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD")),"SUPPORT_EVAL_CREDENTIAL_FREE")
    OUT.mkdir(parents=True,exist_ok=True)
    (OUT/"registration.json").write_bytes(REG.read_bytes());(OUT/"source-provenance.json").write_bytes((work/"source-provenance.json").read_bytes())
    subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),"--monetary-support-audit",str(work/"support-manifest.json"),str(OUT/"summary.json")],check=True)
    d=read(OUT/"summary.json")
    need(d["Study"]==p["Study"] and d["ManifestSha256"]==sha(work/"support-manifest.json") and
        d["PolicyEvaluations"]==d["SourceBrokerRequests"]==d["Orders"]==0 and not d["IndependentConfirmation"] and not d["CloudActivated"],"SUPPORT_RESULT_BINDING")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
