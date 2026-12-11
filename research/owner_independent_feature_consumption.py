"""Consume V2 independent columns on exact previously exposed sources; no economic replay."""
import argparse, os, subprocess
from pathlib import Path
from . import owner_information_sufficiency as current
from . import owner_financing_preflight_calendar_2 as earlier
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_pav1_market_time import restore_checkpoint
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/independent-feature-consumption-20261211.json")
OUT=Path("evidence/independent-feature-consumption")
STUDY="OWNER_INDEPENDENT_FEATURE_CONSUMPTION_1"
EARLIER_SHA="a3bc3a335d35484a2ee77d0d11e703a181cf2576c5e3c30f46426a0aec9e3119"

def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["Sources"]==[
        dict(Label="CURRENT_EXPOSED",Sha256=current.check()["SourceSha256"],Bars=113818),
        dict(Label="EARLIER_13W_EXPOSED",Sha256=EARLIER_SHA,Bars=10964)] and
        p["Features"]==[1,3,5,6,7,8] and p["Horizons"]==[1,2] and p["Target"]=="Endpoint" and
        [p["ReferenceMatureWindow"],p["ReferenceMinimumRows"],p["ReferenceMinimumDays"]]==[72,16,3] and
        p["AllPeriodsPreviouslyExposed"] and p["MatchedSupport"] and
        p["SourceBrokerRequests"]==p["Orders"]==0 and not p["PortfolioEvaluated"] and
        not p["CloudActivated"] and not p["IndependentConfirmation"],"INDEPENDENT_FEATURE_SCOPE")
    return p

def prepare(work):
    p=check();current.prepare(work)
    now=Path(read(work/"binding.json")["Source"])
    cipher=work/"earlier-cipher";old=work/"earlier"
    verified_download(*earlier.CACHE,cipher)
    restore_checkpoint(cipher,old,os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(earlier.CACHE[1]),EARLIER_SHA,source_only=True)
    bindings=[]
    for spec,path in zip(p["Sources"],[now,old/"source.json"]):
        need(sha(path)==spec["Sha256"],"INDEPENDENT_FEATURE_AUTHENTIC_SOURCE")
        raw=read(path)
        series=[dict(Symbol=x["Market"]["Name"],AssetClass=x["Market"].get("OfficialAssetClass"),Bars=x["Market"]["H1"]) for x in raw["Markets"]]
        need(sum(len(x["Bars"]) for x in series)==spec["Bars"],"INDEPENDENT_FEATURE_BAR_COUNT")
        target=work/("input-"+spec["Label"]+".json")
        write(target,dict(Study=STUDY,Source=spec["Label"],SourceSha256=spec["Sha256"],Series=series))
        bindings.append(dict(**spec,ProjectionSha256=sha(target),Symbols=len(series)))
    write(work/"independent-feature-binding.json",dict(RegistrationSha256=sha(REG),Sources=bindings))

def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"INDEPENDENT_FEATURE_OFFLINE_CREDENTIAL_FREE")
    binding=read(work/"independent-feature-binding.json")
    need(binding["RegistrationSha256"]==sha(REG) and len(binding["Sources"])==len(p["Sources"]),"INDEPENDENT_FEATURE_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"binding.json").write_bytes((work/"independent-feature-binding.json").read_bytes())
    reports=[]
    for spec,b in zip(p["Sources"],binding["Sources"]):
        target=work/("input-"+spec["Label"]+".json")
        need(all(b[k]==v for k,v in spec.items()) and sha(target)==b["ProjectionSha256"],"INDEPENDENT_FEATURE_PROJECTION")
        dest=OUT/spec["Label"]
        subprocess.run(["dotnet",str(Path("research/NativeIndependentFeatureStudy/bin/Release/net10.0/Mxm.Replay.dll").resolve()),str(target),str(dest)],check=True)
        s=read(dest/"summary.json")
        need(s["Study"]==STUDY and s["Source"]==spec["Label"] and s["SourceSha256"]==spec["Sha256"] and s["Bars"]==spec["Bars"] and
            s["MatchedSupport"] and s["Features"]==p["Features"] and s["OriginalPoliciesReplayed"]==s["SourceBrokerRequests"]==s["Orders"]==0 and
            not s["PortfolioEvaluated"] and not s["EconomicAdvantageCertified"] and not s["IndependentConfirmation"] and not s["CloudActivated"],"INDEPENDENT_FEATURE_RESULT")
        reports.append(dict(Source=spec["Label"],SummarySha256=sha(dest/"summary.json"),DailySha256=sha(dest/"daily.json"),Bars=s["Bars"],States=s["States"],FullPrefixParityChecks=s["FullPrefixParityChecks"],Overall=s["Overall"]))
    write(OUT/"summary.json",dict(Study=STUDY,Reports=reports,MatchedSupport=True,AllPeriodsPreviouslyExposed=True,PortfolioEvaluated=False,EconomicAdvantageCertified=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
