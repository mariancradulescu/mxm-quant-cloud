"""Read the exact existing native ledger exposure and funding fixing; no replay or tick scan."""
import argparse,os,shutil,subprocess
from pathlib import Path
from decimal import Decimal
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/native-funding-discontinuity-readback-20261215.json")
OUT=Path("evidence/native-funding-discontinuity-readback")
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_NATIVE_FUNDING_DISCONTINUITY_READBACK_1" and p["TermsCommit"]=="618cd28acab933218db1be0d71b5a2ce77911e9f" and
        p["TermsRun"]==48980810911 and p["TermsSha256"]=="737eaea2f5c4b2d4a8a3e0ca0368d9ae796001f1c1d0ef6c9b8684592d490661" and
        [(x["Protocol"],x["Commit"],x["Run"],x["PositionId"],x["Symbol"],Decimal(x["Units"]),x["ChargeAt"],x["Witnesses"]) for x in p["Cases"]]==[
            ("1184","2a2b949ccd6531394d9fdba9175d9072e027b7fb",49465422617,"ADAPTIVE_NATIVE-P49311","US500",Decimal(".2"),1730412000000,1),
            ("1186","33cf66d076ee40e5d6bdfbde543f0fed98f6a043",49468751587,"ADAPTIVE_NATIVE-P49047","US500",Decimal(".1"),1730412000000,1),
            ("1187","5af5a90075cbb3ab6973167357639398211fd20d",49470612662,"ADAPTIVE_NATIVE-P58051","ETHUSD",Decimal(".17"),1731016800000,3)] and
        p["PriorSourceCommit"]=="e3d5f9567979dec160cb973b6805aad57bb1a906" and
        p["RawTickScans"]==p["OriginalPoliciesReplayed"]==p["SourceBrokerRequests"]==p["Orders"]==0 and
        not p["HistoricalBrokerAuthorityCertified"],"NATIVE_GAP_REGISTRATION")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    origin=work/"original-terms"
    accepted.restore_git(p["TermsCommit"],"evidence/annual-monetary-causes/",origin,"DURABLE_SHA256SUMS",
        required_prefixes=["prepared-input-cache/","input-binding.json","registration.json"])
    root=work/"model-input"
    got=bounded.restore(origin/"prepared-input-cache",root,key,p["TermsRun"],"OWNER_ANNUAL_MONETARY_CAUSES_1",
        sha(origin/"input-binding.json"),sha(origin/"registration.json"),required_paths=["manifest.json","terms.json"])
    need(got["terms.json"]==p["TermsSha256"],"NATIVE_GAP_TERMS_EXACT")
    shutil.rmtree(origin)
    prior=work/"prior-source"
    accepted.restore_git(p["PriorSourceCommit"],"evidence/authentic-funding-source-recovery/",prior,"DURABLE_SHA256SUMS",
        required_prefixes=["source-operands-authority.json","summary.json"])
    old=read(prior/"source-operands-authority.json")
    eth=next(x for x in old if x["Symbol"]=="ETHUSD" and x["ChargeAt"]==1731016800000)
    need(not eth["FreshBidKnown"] and not eth["FreshFxKnown"] and eth["BidAgeMs"]==61414 and
        eth["FxBidAgeMs"]==eth["FxAskAgeMs"]==69332,"NATIVE_GAP_PRIOR_ETH_AUTHORITY")
    write(OUT/"prior-eth-source.json",eth)
    rows=[]
    for c in p["Cases"]:
        e=work/("evidence-"+c["Protocol"])
        accepted.restore_git(c["Commit"],"evidence/"+c["Folder"]+"/",e,"DURABLE_SHA256SUMS",
            required_prefixes=["protected-cipher/","input-binding.json","registration.json","summary.json","ADAPTIVE_NATIVE-funding-authority.json","ADAPTIVE_NATIVE-closed.json"])
        s=read(e/"summary.json");f=read(e/"ADAPTIVE_NATIVE-funding-authority.json");closed=read(e/"ADAPTIVE_NATIVE-closed.json")
        need(s["Study"]==c["Study"] and s["CommonForecasts"]==9649 and not f["CurrentChargeReconciliationEnabled"] and
            not f["FundingAuthorityKnown"] and len(f["Witnesses"])==c["Witnesses"],"NATIVE_GAP_ORIGINAL_AUTHORITY")
        witnesses=f["Witnesses"];units=Decimal(c["Units"])
        need(all(x["PositionId"]==c["PositionId"] and x["Symbol"]==c["Symbol"] and x["Units"]==units and
            x["FromExclusive"]<c["ChargeAt"]<=x["ThroughInclusive"] for x in witnesses),"NATIVE_GAP_OVERLAPPING_WITNESSES")
        target=work/("ledger-"+c["Protocol"]);events="ADAPTIVE_NATIVE-events.json";fixings="ADAPTIVE_NATIVE-funding-fixings.json"
        restored=bounded.restore(e/"protected-cipher",target,key,c["Run"],c["Study"],
            sha(e/"input-binding.json"),sha(e/"registration.json"),required_paths=[events,fixings])
        actual=[x for x in accepted.array(target/events) if x["PositionId"]==c["PositionId"] and x["Kind"] in ("OPEN_FILL","CLOSE_FILL")]
        op=[x for x in actual if x["Kind"]=="OPEN_FILL"];cl=[x for x in actual if x["Kind"]=="CLOSE_FILL"]
        need(len(op)==1 and cl and op[0]["Symbol"]==c["Symbol"] and op[0]["At"]<c["ChargeAt"] and
            op[0]["Side"] in (1,-1) and op[0]["Units"]-sum(x["Units"] for x in cl if x["At"]<=c["ChargeAt"])==units and
            sum(x["Units"] for x in cl)==op[0]["Units"],"NATIVE_GAP_ACTUAL_HELD_EXPOSURE")
        terminal=max(x["At"] for x in cl)
        need(terminal>c["ChargeAt"] and any(x["PositionId"]==c["PositionId"] and x["CompletesRoundTrip"] and
            x["ClosedAt"]==terminal for x in closed),"NATIVE_GAP_TERMINAL_IDENTITY")
        observation=read(target/fixings)[c["Symbol"]+":"+str(c["ChargeAt"])]
        need(observation["At"]==c["ChargeAt"],"NATIVE_GAP_ACTUAL_FIXING")
        rows.append(dict(Protocol=c["Protocol"],PositionId=c["PositionId"],Symbol=c["Symbol"],Side=op[0]["Side"],
            Units=units,OpenedAt=op[0]["At"],ChargeAt=c["ChargeAt"],ClosedAt=terminal,
            WitnessClocks=[x["ObservedAt"] for x in witnesses],Observation=observation,
            FixingSha256=restored[fixings],EventsSha256=restored[events]))
        shutil.rmtree(target);shutil.rmtree(e)
    write(root/"cases.json",rows)
    write(OUT/"input-binding.json",dict(RegistrationSha256=sha(REG),Files={n:sha(root/n) for n in ("manifest.json","terms.json","cases.json")},
        OriginalCases=3,OriginalWitnesses=5,NoTickScan=True,OriginalLedgersMutated=0,SourceBrokerRequests=0))
def evaluate(work):
    check();root=work/"model-input";b=read(OUT/"input-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")) and
        b["RegistrationSha256"]==sha(REG) and all(sha(root/n)==h for n,h in b["Files"].items()),"NATIVE_GAP_OFFLINE_BINDING")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll","--native-funding-discontinuity-readback",str(root),str(OUT)],check=True)
    s=read(OUT/"summary.json");rows=read(OUT/"charge-authority.json")
    need(s["Cases"]==len(rows)==3 and s["OriginalWitnesses"]==5 and s["RawTickScans"]==s["Orders"]==0 and
        not s["HistoricalBrokerAuthorityCertified"],"NATIVE_GAP_RESULT")
    s.update(StrictKnown=sum(x["ConditionalStrictSignedChargeEur"] is not None for x in rows),
        UniqueScheduledCharges=sum(x["UniqueContractCharge"] for x in rows),
        StrictRecoveryEvidenceNewlyAcquired=False,UnknownNotZero=True)
    write(OUT/"summary.json",s);print("NATIVE_FUNDING_DISCONTINUITY_READBACK",s,flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
