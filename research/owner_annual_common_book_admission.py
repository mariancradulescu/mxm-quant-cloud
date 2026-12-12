"""Initial chronological annual common-book bridge using exact conserved inputs.
The one-day executable quote seed is not represented as the full annual tick estate.
Unknown historical monetary terms remain blocking and are never filled with zero.
"""
import argparse,os,subprocess
from pathlib import Path
from . import owner_annual_m15_incremental_prediction as original
from . import owner_annual_context_m15_tick_extension as collector
from . import source_history_universe as src
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/annual-common-book-admission-bridge-20261212.json")
OUT=Path("evidence/annual-common-book-admission-bridge")
NATIVE=Path("research/AnnualCommonBook/bin/Release/net10.0/Mxm.Replay.dll")
STUDY="OWNER_ANNUAL_COMMON_BOOK_ADMISSION_BRIDGE_1"
def check():
    p=read(REG);old,_=original.check()
    need(p["Study"]==STUDY and p["FromMs"]==old["FromMs"] and p["UntilMs"]==old["UntilMs"] and
        p["H1Bars"]==old["H1Bars"]==78605 and p["M15Bars"]==old["M15Bars"]==313593 and p["Symbols"]==13 and
        p["TickSeedSourceRun"]==old["SourceRun"] and p["TickSeedProtectedArtifact"]==old["ProtectedArtifact"] and
        p["TickSeedProtectedSha256"]==old["ProtectedSha256"] and p["H1ForecastArtifact"]==old["H1ForecastArtifact"] and
        p["H1ForecastRun"]==old["H1ForecastRun"] and p["H1ForecastSha256"]==old["H1ForecastSha256"] and
        p["TickSeedDay"]=="2024-10-07" and p["TickSeedRecords"]==1622421 and p["InitialCommonCapitalEur"]==300 and
        p["ClockStepMs"]==3600000 and p["ClockOffsetMs"]==15000 and not any(p[k] for k in (
            "SourceForecastsRefitted","OriginalPoliciesReplayed","SourceBrokerRequests","Orders","CloudActivated",
            "BroaderTickEstateFullyConsumed","HistoricalMonetaryTermsAvailable","UnknownMonetaryInputsImputed",
            "EconomicAnnualQualification","IndependentConfirmation")),"ANNUAL_BRIDGE_REGISTERED_SCOPE")
    return p
def prepare(work):
    p=check();mapping={};ticks={};current_collect=collector.collect;current_ticks=collector.roll.tick_window
    def collect(journal,account,registration,index):
        query=journal.query
        def observed(q):
            result=query(q)
            if type(q) is m.ProtoOASymbolsListReq:
                roster=result[0]
                need(src.matching(roster,m.ProtoOASymbolsListRes,account),"ANNUAL_BRIDGE_AUTHENTIC_ROSTER")
                for name in registration["Symbols"]:
                    exact=[s for s in roster.symbol if s.symbolName==name]
                    need(len(exact)==1,"ANNUAL_BRIDGE_SYMBOL_ID")
                    sid=int(exact[0].symbolId);need(sid not in mapping or mapping[sid]==name,"ANNUAL_BRIDGE_ROSTER_CONFLICT")
                    mapping[sid]=name
            return result
        journal.query=observed
        try:return current_collect(journal,account,registration,index)
        finally:journal.query=query
    def keep(request,account,sid,side,lo,hi,budget):
        rows,leaves=current_ticks(request,account,sid,side,lo,hi,budget)
        need(sid in mapping and side in (e.BID,e.ASK),"ANNUAL_BRIDGE_TICK_DOMAIN")
        key=(mapping[sid],"BID" if side==e.BID else "ASK")
        need(key not in ticks and all(type(t) is int and type(v) is int and v>0 and lo<=t<=hi for t,v in rows),
            "ANNUAL_BRIDGE_TICK_ROWS")
        ticks[key]=dict(Symbol=key[0],Side=key[1],From=lo,Until=hi+1,Values=rows,
            Coverage=[[a,b] for a,b,status,_,_ in leaves if status in ("VERIFIED_COMPLETE_PAGE","PROVIDER_NO_QUOTES")],
            AllResponsesComplete=all(row[2] in ("VERIFIED_COMPLETE_PAGE","PROVIDER_NO_QUOTES") for row in leaves))
        return rows,leaves
    collector.collect=collect;collector.roll.tick_window=keep
    try:original.prepare(work)
    finally:collector.collect=current_collect;collector.roll.tick_window=current_ticks
    need(len(ticks)==26 and sum(len(r["Values"]) for r in ticks.values())==p["TickSeedRecords"],"ANNUAL_BRIDGE_SEED_CENSUS")
    write(work/"tick-seed.json",list(ticks.values()))
    files=dict(H1=str((work/"h1/source.json").resolve()),M15=str((work/"m15.json").resolve()),
        Forecasts=str((work/"h1-forecasts/forecast-receipts.json.gz").resolve()),Ticks=str((work/"tick-seed.json").resolve()))
    manifest=dict(Study=STUDY,From=p["FromMs"],Until=p["UntilMs"],**files,Hashes={v:sha(Path(v)) for v in files.values()})
    write(work/"bridge-manifest.json",manifest)
    write(work/"bridge-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),ManifestSha256=sha(work/"bridge-manifest.json"),
        NativeBinarySha256=sha(NATIVE),InputProvenance=read(work/"provenance.json"),TickSeedRows=p["TickSeedRecords"],
        SourceForecastsRefitted=False,BroaderAnnualTicksFullyConsumed=False,SourceBrokerRequests=0))
def evaluate(work):
    check();need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN")),"ANNUAL_BRIDGE_CREDENTIAL_FREE")
    b=read(work/"bridge-binding.json")
    need(b["RegistrationSha256"]==sha(REG) and b["ManifestSha256"]==sha(work/"bridge-manifest.json") and
        b["NativeBinarySha256"]==sha(NATIVE),"ANNUAL_BRIDGE_BINARY_AND_INPUT_BINDING")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes());(OUT/"binding.json").write_bytes((work/"bridge-binding.json").read_bytes())
    result=subprocess.run(["dotnet",str(NATIVE.resolve()),str(work/"bridge-manifest.json"),str(OUT)])
    write(OUT/"study-status.json",dict(Study=STUDY,InitialIntegrationComplete=result.returncode==0,
        AnnualEconomicQualification=False,ProfitabilityEvaluated=False,ExitCode=result.returncode))
    if result.returncode:raise SystemExit(result.returncode)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work)
