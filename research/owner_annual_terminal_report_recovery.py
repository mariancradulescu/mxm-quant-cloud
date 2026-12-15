"""Restore terminal annual reporting only. No ticks, prices, refit or strategy replay."""
import argparse,os,subprocess
from pathlib import Path
from . import owner_annual_complete_monetary_readback as accepted
from . import bounded_result_restore as bounded
from .verified_research_cache import sha
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .decode import need
REG=Path("ops/annual-terminal-report-recovery-20261215.json")
OUT=Path("evidence/annual-terminal-report-recovery")
ROOT="evidence/annual-causal-complementary-continuity/"
def check():
    p=read(REG)
    need(p["Study"]=="OWNER_ANNUAL_CAUSAL_TERMINAL_REPORT_RECOVERY_1" and
        p["OriginalRun"]==49504657907 and p["SourceCommit"]=="3b53adab22372684bb753391f12f857bd0ec3996" and
        p["OriginalRevision"]=="e5ddb7a02ceaa4137f48c47115100ffce282f30c" and
        p["OriginalStudy"]=="OWNER_ANNUAL_CAUSAL_COMPLEMENTARY_CONTINUITY_1" and
        p["ReplayTicksConsumed"]==p["OriginalPoliciesReplayed"]==p["OriginalForecastsRefitted"]==
        p["SourceBrokerRequests"]==p["Orders"]==p["CapitalResets"]==0 and not p["AnnualQualification"] and
        set(p["PlainFiles"])=={"ADAPTIVE_NATIVE-checkpoint.json","ADAPTIVE_NATIVE-continuation.json",
            "ADAPTIVE_NATIVE-status.json","annual-causal-selected-forecasts.json"},"TERMINAL_REPORT_REGISTRATION")
    return p
def prepare(work):
    p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    public=work/"public"
    members=accepted.restore_git(p["SourceCommit"],ROOT,public,"DURABLE_SHA256SUMS",
        required_prefixes=["protected-cipher/","ADAPTIVE_NATIVE-admissions-","ADAPTIVE_NATIVE-closed.json",
            "ADAPTIVE_NATIVE-summary.json","ADAPTIVE_NATIVE-monthly-restores.json","annual-source-consumption.json",
            "annual-informational-peer-coverage.json","annual-selected-source-census.json",
            "annual-prospective-charge-support.json","input-binding.json","successor-binding.json","registration.json","revision.txt"])
    expected={"protected-cipher/checkpoint-receipt.json":p["OriginalReceiptSha256"],
        "ADAPTIVE_NATIVE-summary.json":p["OriginalSummarySha256"],"ADAPTIVE_NATIVE-closed.json":p["OriginalClosedSha256"],
        "ADAPTIVE_NATIVE-admissions-index.json":p["OriginalAdmissionIndexSha256"],
        "annual-source-consumption.json":p["OriginalConsumptionSha256"],"input-binding.json":p["OriginalInputSha256"],
        "registration.json":p["OriginalProtocolSha256"],"successor-binding.json":p["OriginalSuccessorBindingSha256"]}
    need(all(members.get(k)==v and sha(public/k)==v for k,v in expected.items()) and
        (public/"revision.txt").read_text().strip()==p["OriginalRevision"],"TERMINAL_REPORT_PINNED_PUBLIC_SOURCE")
    files=bounded.restore(public/"protected-cipher",work/"restored",os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),
        p["OriginalRun"],p["OriginalStudy"],p["OriginalInputSha256"],p["OriginalProtocolSha256"],
        required_paths=list(p["PlainFiles"]),expected_complete=False)
    need(files==p["PlainFiles"],"TERMINAL_REPORT_PINNED_PLAINTEXT")
    index=read(public/"ADAPTIVE_NATIVE-admissions-index.json")
    requests=[];shards=set()
    for entry in index:
        n=entry["File"];need(n not in shards and members.get(n)==entry["Sha256"] and sha(public/n)==entry["Sha256"],
            "TERMINAL_REPORT_ADMISSION_SHARD_BINDING");shards.add(n)
        count=0
        for row in accepted.array(public/n):
            count+=1
            if row.get("Decision")=="JOINT_REQUEST_OPEN":
                requests.append({k:row[k] for k in ("Id","Symbol","H","OriginalForecastAt","At")})
        need(count==entry["Rows"],"TERMINAL_REPORT_ADMISSION_SHARD_ROWS")
    need(shards=={k for k in members if k.startswith("ADAPTIVE_NATIVE-admissions-") and k!="ADAPTIVE_NATIVE-admissions-index.json"} and
        len(requests)==259 and len({r["Id"] for r in requests})==259,"TERMINAL_REPORT_ADMISSION_IDENTITY")
    write(work/"source-admission-identities.json",requests)
    for n in ("ADAPTIVE_NATIVE-monthly-restores.json","annual-source-consumption.json","annual-informational-peer-coverage.json",
              "annual-selected-source-census.json","annual-prospective-charge-support.json"):
        (OUT/n).write_bytes((public/n).read_bytes())
    write(OUT/"restoration-binding.json",dict(SourceCommit=p["SourceCommit"],OriginalRevision=p["OriginalRevision"],
        OriginalRun=p["OriginalRun"],PublicMembers=members,ProtectedPlainFiles=files,
        AdmissionIdentitySha256=sha(work/"source-admission-identities.json"),AdmissionShards=len(shards),
        AdmissionRequests=len(requests),NoTickDecode=True,NoNewSourceRequests=True,Orders=0))
def evaluate(work):
    p=check();b=read(OUT/"restoration-binding.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),
        "TERMINAL_REPORT_OFFLINE_NO_CREDENTIALS")
    need(b["SourceCommit"]==p["SourceCommit"] and b["ProtectedPlainFiles"]==p["PlainFiles"] and
        all(sha(work/"restored"/n)==h for n,h in p["PlainFiles"].items()) and
        sha(work/"source-admission-identities.json")==b["AdmissionIdentitySha256"],"TERMINAL_REPORT_OFFLINE_BINDING")
    subprocess.run(["dotnet","research/AnnualMonetaryBook/bin/Release/net10.0/Mxm.Replay.dll",
        "--annual-terminal-report-readback",str(work),str(OUT)],check=True)
    s=read(OUT/"terminal-result.json");r=read(OUT/"source-net-reconciliation.json")
    need(s["OriginalTerminalLedgerRestored"] and s["OriginalAssertionReproduced"] and s["OriginalSourceCountsMatched"] and
        s["ReportOnly"] and s["ReplayTicksConsumed"]==s["Orders"]==0 and not s["AnnualQualification"] and
        r["LedgerNetEur"]==r["CanonicalLedgerOrderNetEur"]==s["ClosedNetEur"] and
        r["LegacyGroupedNetEur"]!=r["LedgerNetEur"],"TERMINAL_REPORT_ORIGINAL_FAILURE_AND_CORRECTION")
    # Independent exact decimal arithmetic over all reporting residues.
    from decimal import Decimal,localcontext
    with localcontext() as ctx:
        ctx.prec=120
        d=Decimal
        need(sum(d(g["ExactFragmentNetEur"]) for g in r["Groups"])==d(r["ExactReconciledPropertyNetEur"]) and
            d(r["AllocationArithmeticDifferenceEur"])+d(r["FragmentPropertyRoundingEur"])+
            d(r["GroupAdditionRoundingEur"])-d(r["LedgerOrderRoundingEur"])==d(r["LegacyGroupedMinusLedgerEur"]),
            "TERMINAL_REPORT_EXACT_RESIDUE_IDENTITY")
    print("TERMINAL_REPORT_RECOVERY_WITHOUT_TICKS",s,flush=True)
if __name__=="__main__":
    parser=argparse.ArgumentParser();parser.add_argument("stage",choices=["check","prepare","evaluate"])
    parser.add_argument("--work",type=Path);args=parser.parse_args()
    if args.stage=="check":check()
    elif args.stage=="prepare":prepare(args.work)
    else:evaluate(args.work)
