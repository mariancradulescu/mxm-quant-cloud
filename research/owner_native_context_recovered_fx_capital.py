"""Re-evaluate CURRENT common book using only the verified four-clock conditional FX overlay.
No label refit, broker call, original result rewrite or historical broker conversion certification.
"""
import argparse, os, subprocess, gzip, hashlib
from pathlib import Path
from . import owner_native_context_peak_bound as parent
from . import owner_eer1_source as custody
from . import owner_held_gap_causal_readback as gap
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import derive_recipient
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/native-context-recovered-fx-capital-20261211.json")
OUT=Path("evidence/native-context-recovered-fx-capital")
PROTECTED=Path("native-context-recovered-fx-protected")
STUDY="OWNER_NATIVE_CONTEXT_RECOVERED_FX_CAPITAL_1"

def check():
    p=read(REG);g=gap.check()
    need(p["Study"]==STUDY and p["Source"]==g["Source"] and p["SourceSha256"]==g["SourceSha256"] and
        p["Baseline"]==g["Candidate"] and p["Clocks"]==gap.CLOCKS and p["Costs"]==[0,2] and
        p["Policies"]==parent.parent.POLICIES and p["ExpectedMatchedScores"]==21456 and p["CapitalPerAlternativeEur"]==300 and
        p["FreshnessMs"]==30000 and p["ExactPointOnly"] and p["OriginalConversionPreferred"] and
        p["Orders"]==p["SourceBrokerRequests"]==0 and not any(p[k] for k in ("FundingAuthorityChanged",
        "OriginalResultsRewritten","CloudActivated","HistoricalBrokerConversionCertified","ContinuousDrawdownCertified","IndependentConfirmation")),
        "RECOVERED_FX_REGISTRATION")
    v=p["Valuation"]
    need(v["Run"]==48780087498 and v["Id"]==16520262463 and
        v["Sha256"]=="06686d5661fafc74a126373e2f61d2b8f5b2795674be307e1ebf8bf360b6dc90" and
        v["Receipt"]==dict(file="valuation.sealed",plainSha256="7853a2ecd85a285163818482d1e43ec4774b14bf3fd47c92a55328d92a5b1acc",
            cipherSha256="642ef2002f5ea0017a3726c679a8cbfbe68f8cd17464485d3c5450d5cc69ab5d"),"RECOVERED_FX_ARCHIVE_PIN")
    return p

def prepare(work):
    p=check();parent.prepare(work)
    b=p["Baseline"];original=work/"peak-baseline"
    verified_download(b["Id"],b["Run"],b["Sha256"],original)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=original,stdout=subprocess.DEVNULL,check=True)
    gap.roster(original,gap.check())
    m=read(work/"peak-manifest.json")
    m["Sources"]=[x for x in m["Sources"] if x["Label"]==p["Source"]]
    need(len(m["Sources"])==1 and m["Sources"][0]["SourceSha256"]==p["SourceSha256"],"RECOVERED_FX_SOURCE")
    v=p["Valuation"];folder=work/"valuation"
    verified_download(v["Id"],v["Run"],v["Sha256"],folder)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    witness=custody.unpack(folder,v["Receipt"],key,str(v["Run"]))
    need(witness["SourceSha256"]==p["SourceSha256"] and witness["InstrumentIdentity"]["USDJPY"]==4 and
        [c["At"] for c in witness["Clocks"]]==p["Clocks"] and not witness["HistoricalBrokerConversionCertified"] and
        witness["Orders"]==0 and not witness["CloudActivated"],"RECOVERED_FX_PROVENANCE")
    point=work/"recovered-fx-private.json";write(point,witness)
    m.update(Study=STUDY,RecoveredFxWitness=str(point.resolve()),RecoveredFxSha256=sha(point),
        FxComparisonDirectory=str(original.resolve()))
    write(work/"recovered-fx-manifest.json",m)
    public,_=derive_recipient(key);(work/"output-recipient.pem").write_bytes(public)
    write(work/"recovered-fx-binding.json",dict(RegistrationSha256=sha(REG),ManifestSha256=sha(work/"recovered-fx-manifest.json"),
        Baseline=b,Valuation=v,PrivateWitnessSha256=sha(point),SourceSha256=p["SourceSha256"],
        BaselineSummarySha256=sha(original/"summary.json"),OriginalResultsRewritten=False))

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"RECOVERED_FX_CREDENTIAL_FREE")
    binding=read(work/"recovered-fx-binding.json")
    need(binding["RegistrationSha256"]==sha(REG) and binding["ManifestSha256"]==sha(work/"recovered-fx-manifest.json") and
        binding["PrivateWitnessSha256"]==sha(work/"recovered-fx-private.json"),"RECOVERED_FX_MANIFEST_BINDING")
    native=work/"native-output";native.mkdir()
    OUT.mkdir(parents=True,exist_ok=False);PROTECTED.mkdir(mode=0o700,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    (OUT/"binding.json").write_bytes((work/"recovered-fx-binding.json").read_bytes())
    status=subprocess.run(["dotnet",str(Path("research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll").resolve()),
        "--pooled-action-capital",str(work/"recovered-fx-manifest.json"),str(native)]).returncode
    public=(work/"output-recipient.pem").read_bytes();rid=os.environ["GITHUB_RUN_ID"]
    local=native/p["Source"];base=work/"peak-baseline"/p["Source"]
    books=[];sealed=[]
    for policy in p["Policies"]:
        for cost in p["Costs"]:
            name="book-"+policy+"-S"+str(cost)+".json"
            complete=local/("policy-complete-"+policy+"-S"+str(cost)+".json")
            if not complete.is_file():continue
            rec=read(complete);candidate=local/name
            need(rec["CompletedWithoutError"] and rec["DetailsSha256"]==sha(candidate) and
                rec["ProtocolDigest"]==binding["ManifestSha256"],"RECOVERED_FX_BOOK_COMPLETION")
            old=read(base/name);new=read(candidate)
            need(new["Policy"]==old["Policy"]==policy and new["Cost"]==old["Cost"]==cost,"RECOVERED_FX_BOOK_ID")
            oldrows={r["At"]:r for r in old["Curve"]};newrows={r["At"]:r for r in new["Curve"]}
            def selected(rows,at):
                r=rows.get(at)
                if r is None:return None
                return {k:r.get(k) for k in ("At","CashEur","ConditionalEquityEur","UsedMarginEur","PendingMargin",
                    "RiskReserved","Held","Pending","FundingKnown","MaximumSampledDrawdown","RiskBudgetPeakEur")}
            clocks=[dict(At=t,Before=selected(oldrows,t),After=selected(newrows,t)) for t in p["Clocks"]]
            before=sum(x["NetEur"] for x in old["Closed"]);after=sum(x["NetEur"] for x in new["Closed"])
            books.append(dict(Policy=policy,Cost=cost,OriginalBookSha256=sha(base/name),CandidateBookSha256=sha(candidate),
                OriginalClosedNetEur=before,CandidateClosedNetEur=after,DeltaClosedNetEur=after-before,
                OriginalClosedFragments=len(old["Closed"]),CandidateClosedFragments=len(new["Closed"]),
                OriginalUnknownEquityClocks=sum(r["ConditionalEquityEur"] is None for r in old["Curve"]),
                CandidateUnknownEquityClocks=sum(r["ConditionalEquityEur"] is None for r in new["Curve"]),
                PointComparison=clocks,PolicyReceipt=rec["Policy"],CompletedWithoutError=True))
            target=PROTECTED/(name+".sealed")
            raw=gzip.compress(candidate.read_bytes(),mtime=0)
            target.write_bytes(custody.seal_new(raw,public,rid))
            sealed.append(dict(File=target.name,PlainSha256=hashlib.sha256(raw).hexdigest(),
                CipherSha256=sha(target),BookSha256=sha(candidate),Completion=rec))
            write(OUT/"completed-books.json",dict(Study=STUDY,Books=books,CompleteStudy=False,IndependentConfirmation=False,
                HistoricalBrokerConversionCertified=False,ContinuousDrawdownCertified=False,Orders=0,CloudActivated=False))
            write(PROTECTED/"receipt.json",dict(Study=STUDY,RunId=rid,SealedBooks=sealed))
    if status!=0:raise SystemExit(status)
    s=read(native/"summary.json")
    need(s["Study"]==STUDY and s["ManifestSha256"]==binding["ManifestSha256"] and s["RecoveredFxPointStudy"] and
        s["ConditionalObservedPeakBoundEnabled"] and len(s["Sources"])==1 and s["Sources"][0]["FrozenContextScoresMatched"]==p["ExpectedMatchedScores"] and
        s["Sources"][0]["FrozenContextForecastsExact"] and len(books)==4 and
        s["OriginalPoliciesReplayed"]==s["OriginalLabelsRegenerated"]==s["OriginalPredictorsRefitted"]==s["Orders"]==s["SourceBrokerRequests"]==0 and
        not s["CloudActivated"] and not s["IndependentConfirmation"] and not s["ContinuousDrawdownCertified"],"RECOVERED_FX_RESULT")
    write(OUT/"summary.json",dict(Study=STUDY,CompleteStudy=True,Books=books,MatchedScores=p["ExpectedMatchedScores"],
        RecoveredFxUses=s["Sources"][0]["RecoveredFxUses"],NativeSummarySha256=sha(native/"summary.json"),
        OriginalResultsRewritten=False,HistoricalBrokerConversionCertified=False,ContinuousDrawdownCertified=False,
        IndependentConfirmation=False,ManagementEconomicProposalsIntegrated=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    check()
    if v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
