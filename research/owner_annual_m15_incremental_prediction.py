"""Causally use the restored official M15 archive, without broker requests or H1 refits."""
import argparse,os,subprocess
from decimal import Decimal
from pathlib import Path
from . import owner_annual_context_m15_tick_extension as original
from . import owner_annual_h1_adaptive_prediction as h1
from . import source_history_universe as src
from . import owner_eer1_source as custody
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e

REG=Path("ops/annual-m15-incremental-prediction-20261209.json")
OUT=Path("evidence/annual-m15-incremental-prediction")
EXPECTED={"Study":"OWNER_ANNUAL_M15_INCREMENTAL_PREDICTION_1","SourceRun":48232076758,"PublicArtifact":16250624392,"PublicSha256":"c066bfdeefbf8fdf93e73b12f2606ca19adbbbd20ad72ca495f6d821ae3a855c","ProtectedArtifact":16249914975,"ProtectedSha256":"4b326edf6997ac70e91846d4db2fd643cad2e477a0fd2faf238da02129998659","H1ForecastRun":48219389549,"H1ForecastArtifact":16244612498,"H1ForecastSha256":"cfadcf43eff35a68c2204b75a37cb6fe88bc7b6e51cbc40e75deaca7f915060a","H1SourceRun":46529725758,"H1SourceSha256":"e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9","FromMs":1727740800000,"UntilMs":1759276800000,"M15Bars":313593,"H1Bars":78605,"Symbols":13,"Feature":"LAST_QUARTER_VS_FIRST_THREE_QUARTER_AVERAGE_H1_TRUE_RANGE","Fit":"EQUAL_MATURITY_DAY_RESIDUAL_RIDGE_INTERCEPT_CONTROL","Ridge":"1/MatureDays","MinimumDays":3,"MinimumRows":16,"Benchmarks":["FROZEN_ADAPTIVE_H1","BIAS_ONLY","M15_INCREMENTAL"],"Targets":["Endpoint","Favorable","Adverse"],"HorizonsHours":[1,2],"Exposure":"EXPOSED_OR_UNRESOLVED_DEVELOPMENT","OriginalPoliciesReplayed":0,"OriginalForecastsRefitted":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False,"IndependentConfirmation":False}
def check():
    p=read(REG);r=original.check();old=h1.check()
    need(p==EXPECTED and p["FromMs"]==r["FromMs"]==old["FromMs"] and
        p["UntilMs"]==r["UntilMs"]==old["UntilMs"] and p["H1Bars"]==old["ExpectedBars"] and
        p["H1SourceSha256"]==old["OriginalPlainSha256"] and p["H1SourceRun"]==old["OriginalRun"],"M15_REGISTERED_IDENTITY")
    return p,r

def prepare(work):
    p,r=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    h1.prepare(work/"h1")
    source=work/"m15-protected";public=work/"m15-public";forecasts=work/"h1-forecasts"
    verified_download(p["ProtectedArtifact"],p["SourceRun"],p["ProtectedSha256"],source)
    verified_download(p["PublicArtifact"],p["SourceRun"],p["PublicSha256"],public)
    verified_download(p["H1ForecastArtifact"],p["H1ForecastRun"],p["H1ForecastSha256"],forecasts)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=forecasts,check=True)
    hf=read(forecasts/"summary.json")
    need(hf["Study"]==h1.EXPECTED["Study"] and hf["SourceSha256"]==p["H1SourceSha256"] and
        hf["InputBars"]==p["H1Bars"] and hf["InputSymbols"]==p["Symbols"],"M15_ORIGINAL_H1_FORECAST_SCOPE")
    receipt=read(source/"auth-diagnostic.json");pub=read(public/"summary.json")
    run=str(p["SourceRun"])
    need(receipt==read(public/"auth-diagnostic.json") and receipt["RunId"]==pub["RunId"]==run and
        receipt["AccountAuthenticated"] and receipt["ProviderViewScopeVerified"] and receipt["ManualOwnerViewGrant"] and
        receipt["CompletedPartitions"]==[0,1,2] and not receipt["RefreshAttempted"] and
        receipt["Orders"]==pub["Orders"]==0 and not receipt["CloudActivated"] and not pub["CloudActivated"] and
        pub["NewClosedM15Bars"]==p["M15Bars"] and pub["RegistrationSha256"]==sha(original.REG),"M15_ORIGINAL_VIEW_RECEIPT")
    bars={s:{} for s in r["Symbols"]};all_reports=[];all_receipts=[];packet_count=0
    for index in range(r["PartitionCount"]):
        folder=source/f"annual-extension-part-{index}"
        rec=read(folder/f"receipt-{index}.json")
        payload=custody.unpack(folder,rec["Sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),run)
        need(rec["RunId"]==payload["RunId"]==run and rec["Partition"]==payload["Partition"]==index and
            rec["RegistrationSha256"]==payload["RegistrationSha256"]==sha(original.REG) and
            payload["Study"]==r["Study"] and rec["CaptureCompleted"] and payload["LocalFailureClass"] is None and
            payload["Orders"]==rec["Orders"]==payload["OutcomesScored"]==0 and not payload["CloudActivated"] and
            not rec["CloudActivated"],"M15_PARTITION_CUSTODY")
        packets=payload["Packets"];need(bool(packets),"M15_PARTITION_PACKETS")
        account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
        roster=src.decode(packets[0]["resType"],packets[0]["res"])
        need(src.original_account(account) and src.matching(roster,m.ProtoOASymbolsListRes,account),"M15_ORIGINAL_ACCOUNT_ROSTER")
        byid={}
        for name in original.names(r,index):
            matches=[s for s in roster.symbol if s.symbolName==name]
            need(len(matches)==1 and matches[0].symbolId not in byid,"M15_EXACT_SYMBOL")
            byid[matches[0].symbolId]=name
        # Capture accepted rows at the original terminal-page inspection point,
        # not from truncated parent requests. Exact original collector readback
        # and public receipt parity remain mandatory.
        inspect=original.history.inspect_bars
        def keep(q,a,available_at,closed_through=None):
            desc,rows=inspect(q,a,available_at,closed_through)
            need(q.period==e.M15 and q.symbolId in byid,"M15_ACCEPTED_PAGE_IDENTITY")
            name=byid[q.symbolId]
            for b in rows:
                need(r["FromMs"]<=b[0]<b[1]<=r["UntilMs"] and b[1]-b[0]==900000 and b[1] not in bars[name],"M15_UNIQUE_CLOSED_ROW")
                bars[name][b[1]]=dict(OpenAt=b[0],CloseAt=b[1],Open=Decimal(b[2])/100000,High=Decimal(b[3])/100000,
                    Low=Decimal(b[4])/100000,Close=Decimal(b[5])/100000,TickVolume=b[6])
            return desc,rows
        original.history.inspect_bars=keep
        try:
            j=src.ReadbackJournal(packets);rows=original.collect(j,account,r,index)
        finally:original.history.inspect_bars=inspect
        need(rows==payload["Rows"] and j.index==len(packets)==rec["Requests"],"M15_PACKET_PARITY")
        all_reports.extend(rows);all_receipts.append(rec);packet_count+=len(packets)
    need(all_reports==pub["Symbols"] and all_receipts==pub["Receipts"] and packet_count==pub["VerifiedPackets"] and
        packet_count==receipt["HistoricalRequests"] and sum(map(len,bars.values()))==p["M15Bars"] and
        {s["Symbol"]:sum(m["ClosedRows"] for m in s["Months"]) for s in all_reports}=={k:len(v) for k,v in bars.items()},
        "M15_PUBLIC_READBACK_PARITY")
    write(work/"m15.json",dict(Study=p["Study"],SourceSha256=p["ProtectedSha256"],From=p["FromMs"],Until=p["UntilMs"],
        Series=[dict(Symbol=s,AssetClass=None,Bars=[d[k] for k in sorted(d)]) for s,d in bars.items()]))
    write(work/"provenance.json",dict(SourceRun=p["SourceRun"],ProtectedArtifact=p["ProtectedArtifact"],ProtectedSha256=p["ProtectedSha256"],
        PublicArtifact=p["PublicArtifact"],PublicSha256=p["PublicSha256"],VerifiedPackets=packet_count,M15Bars=p["M15Bars"],
        DerivedM15Sha256=sha(work/"m15.json"),DerivedH1Sha256=sha(work/"h1"/"source.json"),
        H1ForecastRun=p["H1ForecastRun"],H1ForecastArtifact=p["H1ForecastArtifact"],H1ForecastSha256=p["H1ForecastSha256"],
        H1ForecastMemberSha256=sha(forecasts/"forecast-receipts.json.gz"),SourceBrokerRequests=0,OriginalForecastsRefitted=0))

def evaluate(work):
    p,_=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN")),"M15_CREDENTIAL_FREE_EVALUATION")
    provenance=read(work/"provenance.json")
    need(provenance["DerivedM15Sha256"]==sha(work/"m15.json") and provenance["DerivedH1Sha256"]==sha(work/"h1"/"source.json") and
        provenance["H1ForecastMemberSha256"]==sha(work/"h1-forecasts"/"forecast-receipts.json.gz"),"M15_DERIVED_SOURCE_HASH")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"provenance.json").write_bytes((work/"provenance.json").read_bytes())
    subprocess.run(["dotnet","research/AnnualM15Incremental/bin/Release/net10.0/Mxm.Replay.dll",
        str(work/"h1"/"source.json"),str(work/"m15.json"),str(work/"h1-forecasts"/"forecast-receipts.json.gz"),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["M15Bars"]==p["M15Bars"] and s["H1Bars"]==p["H1Bars"] and
        s["OriginalForecastsRefitted"]==s["OriginalPoliciesReplayed"]==s["SourceBrokerRequests"]==s["Orders"]==0 and
        not s["PortfolioEvaluated"] and not s["IndependentConfirmation"] and not s["CloudActivated"],"M15_RESULT_SCOPE")

NATIVE_REG=Path("ops/annual-native-complementary-consumption-20261214.json")
NATIVE_OUT=Path("evidence/annual-native-complementary-consumption")
def native_check():
    p=read(NATIVE_REG)
    expected={"Study":"OWNER_ANNUAL_NATIVE_COMPLEMENTARY_CONSUMPTION_1","ParentRegistration":"ops/annual-m15-incremental-prediction-20261209.json","H1Bars":78605,"M15Bars":313593,"Symbols":13,"FromMs":1727740800000,"UntilMs":1759276800000,"SplitMs":1743465600000,"ClockOffsetMs":15000,"Models":["ZERO","COMMON_H1","FIXED_M15","ADAPTIVE_NATIVE"],"Label":"NEXT_ADJACENT_H1_ENDPOINT_NORMALIZED_BY_CURRENT_H1_RANGE","Evidence":"EXPOSED_OFFICIAL_BAR_SUCCESSOR_CLOCK_PROXY_NOT_AUTHENTIC_ONLINE_AVAILABILITY","SourceBrokerRequests":0,"OriginalPoliciesReplayed":0,"OriginalForecastsRefitted":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False,"IndependentConfirmation":False}
    need(p==expected,"NATIVE_COMPLEMENTARY_REGISTRATION")
    check();return p
def native_evaluate(work):
    p=native_check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN")),"NATIVE_COMPLEMENTARY_CREDENTIAL_FREE")
    provenance=read(work/"provenance.json")
    need(provenance["DerivedH1Sha256"]==sha(work/"h1/source.json") and provenance["DerivedM15Sha256"]==sha(work/"m15.json"),"NATIVE_COMPLEMENTARY_SOURCE_HASH")
    NATIVE_OUT.mkdir(parents=True,exist_ok=False)
    (NATIVE_OUT/"registration.json").write_bytes(NATIVE_REG.read_bytes())
    (NATIVE_OUT/"provenance.json").write_bytes((work/"provenance.json").read_bytes())
    subprocess.run(["dotnet","research/AnnualM15Incremental/bin/Release/net10.0/Mxm.Replay.dll","--native-multiframe",
        str(work/"h1/source.json"),str(work/"m15.json"),str(NATIVE_OUT)],check=True)
    s=read(NATIVE_OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["H1Bars"]==p["H1Bars"] and s["M15Bars"]==p["M15Bars"] and s["Symbols"]==p["Symbols"] and s["SameSupport"] and
        s["OriginalPoliciesReplayed"]==s["OriginalForecastsRefitted"]==s["SourceBrokerRequests"]==s["Orders"]==0 and
        not s["PortfolioEvaluated"] and not s["IndependentConfirmation"] and not s["CloudActivated"],"NATIVE_COMPLEMENTARY_RESULT_SCOPE")

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","native-check","native-evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)

    elif v.stage=="native-check":native_check()
    elif v.stage=="native-evaluate":native_evaluate(v.work)
