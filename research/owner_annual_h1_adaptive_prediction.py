"""Use the already verified official annual H1 archive; no new source requests."""
import argparse,os,subprocess
from decimal import Decimal
from pathlib import Path
from . import owner_confirmation_context as original
from . import source_history_universe as src
from . import owner_eer1_source as custody
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .decode import need,decode_bars
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
REG=Path("ops/annual-h1-adaptive-prediction-20261208.json")
EXPECTED={"Study":"OWNER_ANNUAL_H1_ADAPTIVE_PREDICTION_1","OriginalRun":46529725758,"OriginalArtifact":15431236247,"OriginalZipSha256":"99c5d58a9d0f10571422adadcd5f5e4ebd6c8244adb0b5cb0b29d5308ff69be2","OriginalPlainSha256":"e88f0ea330db424c3d4d40ce1237f758eb622a5e1dbc43475ae92b922f2845d9","FromMs":1727740800000,"UntilMs":1759276800000,"ExpectedBars":78605,"ExpectedSymbols":13,"HorizonsHours":[1,2],"Exposure":"GLOBAL_EXPOSURE_UNRESOLVED_188_ENTRIES_OWNER_ELIGIBLE_FOR_DEVELOPMENT_NOT_INDEPENDENT","OriginalPoliciesReplayed":0,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False,"IndependentConfirmation":False}
OUT=Path("evidence/annual-h1-adaptive-prediction")
def check():
    p=read(REG); old=read(Path("research/confirmation_context_result_receipt_20261201.json"))
    need(p==EXPECTED and old["Run"]==p["OriginalRun"] and old["ProtectedArtifact"]==p["OriginalArtifact"] and
        old["ProtectedArchiveSha256"]==p["OriginalZipSha256"] and old["TotalClosedH1Bars"]==p["ExpectedBars"] and
        old["NativeSourceResult"]["SourcePlainSha256"]==p["OriginalPlainSha256"],"ANNUAL_PREDICTIVE_ARCHIVE_BINDING")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False)
    archive=work/"original";verified_download(p["OriginalArtifact"],p["OriginalRun"],p["OriginalZipSha256"],archive)
    receipt=read(archive/"receipt.json");old=original.check();run=str(p["OriginalRun"])
    need(receipt["RunId"]==run and receipt["Study"]==old["Study"] and receipt["CaptureComplete"] and
        receipt["Sealed"]["plainSha256"]==p["OriginalPlainSha256"],"ANNUAL_PREDICTIVE_RECEIPT")
    payload=custody.unpack(archive,receipt["Sealed"],os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),run)
    need(payload["RunId"]==run and payload["Study"]==old["Study"] and payload["CaptureComplete"] and
        payload["LocalFailureClass"] is None and payload["RegistrationSha256"]==receipt["RegistrationSha256"]==sha(original.REG) and
        payload["ExposureSnapshotSha256"]==receipt["ExposureSnapshotSha256"]==sha(original.SNAPSHOT) and
        payload["Orders"]==payload["OutcomesScored"]==receipt["Orders"]==0 and not payload["CloudActivated"],"ANNUAL_PREDICTIVE_CUSTODY")
    packets=payload["Packets"];need(len(packets)==receipt["Requests"]==469,"ANNUAL_PREDICTIVE_PACKET_COUNT")
    account=src.decode(packets[0]["reqType"],packets[0]["req"]).ctidTraderAccountId
    need(src.original_account(account),"ANNUAL_PREDICTIVE_ORIGINAL_ACCOUNT")
    j=src.ReadbackJournal(packets);rows=original.collect(j,account,old)
    need(rows==payload["Rows"] and j.index==len(packets),"ANNUAL_PREDICTIVE_PACKET_PARITY")
    roster=src.decode(packets[0]["resType"],packets[0]["res"])
    need(src.matching(roster,m.ProtoOASymbolsListRes,account),"ANNUAL_PREDICTIVE_ROSTER")
    byid={};bars={s:{} for s in old["Symbols"]}
    for name in bars:
        exact=[s for s in roster.symbol if s.symbolName==name]
        need(len(exact)==1 and exact[0].symbolId not in byid,"ANNUAL_PREDICTIVE_EXACT_SYMBOL")
        byid[exact[0].symbolId]=name
    seen=set()
    for rec in packets:
        if rec["reqType"]!="ProtoOAGetTrendbarsReq":continue
        q=src.decode(rec["reqType"],rec["req"]);a=src.decode(rec["resType"],rec["res"])
        name=byid[q.symbolId];lo=q.fromTimestamp;hi=q.toTimestamp+1
        need(q.period==e.H1 and src.matching(a,m.ProtoOAGetTrendbarsRes,account) and
            original.classify(a,m.ProtoOAGetTrendbarsRes,account,src.ATTEMPTED)=="COMPLETE_RESPONSE" and
            (name,lo,hi) not in seen,"ANNUAL_PREDICTIVE_WINDOW")
        seen.add((name,lo,hi))
        for b in decode_bars(a.trendbar,lo-3600000,hi,60):
            if b[0]<lo or b[1]>hi:continue
            need(b[1] not in bars[name],"ANNUAL_PREDICTIVE_DUPLICATE_BAR")
            bars[name][b[1]]=dict(OpenAt=b[0],CloseAt=b[1],Open=Decimal(b[2])/100000,High=Decimal(b[3])/100000,
                Low=Decimal(b[4])/100000,Close=Decimal(b[5])/100000,TickVolume=b[6])
    need(len(seen)==156 and sum(map(len,bars.values()))==p["ExpectedBars"],"ANNUAL_PREDICTIVE_BAR_COUNT")
    oldcounts={s["Symbol"]:s["ClosedH1Bars"] for s in read(Path("research/confirmation_context_result_receipt_20261201.json"))["NativeSourceResult"]["Symbols"]}
    need({k:len(v) for k,v in bars.items()}==oldcounts,"ANNUAL_PREDICTIVE_SYMBOL_COUNTS")
    write(work/"source.json",dict(Study=p["Study"],SourceSha256=p["OriginalPlainSha256"],From=p["FromMs"],Until=p["UntilMs"],
        Series=[dict(Symbol=s,AssetClass=None,Bars=[d[k] for k in sorted(d)]) for s,d in bars.items()]))
    write(work/"provenance.json",dict(OriginalRun=p["OriginalRun"],OriginalArtifact=p["OriginalArtifact"],OriginalZipSha256=p["OriginalZipSha256"],
        OriginalPlainSha256=p["OriginalPlainSha256"],DerivedSourceSha256=sha(work/"source.json"),VerifiedPackets=469,
        Bars=p["ExpectedBars"],Symbols=p["ExpectedSymbols"],Exposure=p["Exposure"],SourceBrokerRequests=0))
def evaluate(work):
    p=check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"ANNUAL_PREDICTIVE_CREDENTIAL_FREE")
    provenance=read(work/"provenance.json")
    need(provenance["DerivedSourceSha256"]==sha(work/"source.json"),"ANNUAL_PREDICTIVE_DERIVED_SOURCE_HASH")
    OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"provenance.json").write_bytes((work/"provenance.json").read_bytes())
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    subprocess.run(["dotnet","research/AnnualH1Predictive/bin/Release/net10.0/Mxm.Replay.dll",str(work/"source.json"),str(OUT)],check=True)
    s=read(OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["SourceSha256"]==p["OriginalPlainSha256"] and
        s["InputBars"]==p["ExpectedBars"] and s["InputSymbols"]==p["ExpectedSymbols"] and
        s["Orders"]==s["SourceBrokerRequests"]==s["OriginalPoliciesReplayed"]==0 and
        not s["PortfolioEvaluated"] and not s["IndependentConfirmation"] and not s["CloudActivated"],"ANNUAL_PREDICTIVE_RESULT_SCOPE")
    for row in s["Overall"]:print("ANNUAL_H1_PREDICTIVE",row,flush=True)

PEER_REG=Path("ops/annual-h1-peer-state-20261211.json")
PEER_OUT=Path("evidence/annual-h1-peer-state")
PEER_EXPECTED={"Study":"OWNER_ANNUAL_H1_PEER_STATE_1","ParentRegistration":"ops/annual-h1-adaptive-prediction-20261208.json","InputBars":78605,"InputSymbols":13,"HorizonsHours":[1,2],"MinimumRows":24,"MinimumDays":5,"MinimumPeers":2,"PeerShrinkageDays":5,"State":"SIGNED_CLOSED_H1_NORMALIZED_MOVE","Fit":"STRICTLY_PRIOR_COMPLETED_MATURITY_DAYS","Comparison":"MATCHED_PEER_PRESENCE_LOCAL_VS_SHRUNK_PAIR_CONDITIONAL","SourceBrokerRequests":0,"Orders":0,"PortfolioEvaluated":False,"CloudActivated":False,"IndependentConfirmation":False}
def peer_check():
    p=read(PEER_REG);need(p==PEER_EXPECTED,"PEER_REGISTRATION");check();return p
def peer_evaluate(work):
    p=peer_check()
    need(not any(k in os.environ for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"PEER_CREDENTIAL_FREE")
    provenance=read(work/"provenance.json");need(provenance["DerivedSourceSha256"]==sha(work/"source.json"),"PEER_SOURCE_HASH")
    PEER_OUT.mkdir(parents=True,exist_ok=False)
    (PEER_OUT/"provenance.json").write_bytes((work/"provenance.json").read_bytes())
    (PEER_OUT/"registration.json").write_bytes(PEER_REG.read_bytes())
    subprocess.run(["dotnet","research/AnnualH1Predictive/bin/Release/net10.0/Mxm.Replay.dll","--peer",str(work/"source.json"),str(PEER_OUT)],check=True)
    s=read(PEER_OUT/"summary.json")
    need(s["Study"]==p["Study"] and s["SourceSha256"]==EXPECTED["OriginalPlainSha256"] and s["InputBars"]==p["InputBars"] and s["InputSymbols"]==p["InputSymbols"] and s["Orders"]==s["SourceBrokerRequests"]==s["OriginalPoliciesReplayed"]==0 and s["SameSupport"] and not s["PortfolioEvaluated"] and not s["IndependentConfirmation"] and not s["CloudActivated"],"PEER_RESULT_SCOPE")
    for row in s["Overall"]:print("ANNUAL_H1_PEER_STATE",row,flush=True)

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","peer-check","peer-evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    elif v.stage=="peer-check":peer_check()
    elif v.stage=="peer-evaluate":peer_evaluate(v.work)
