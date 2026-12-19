"""Execute three native uninterrupted common books on the exact recent monetary overlap.
A: reference information / reference contracts. B: extended information / same contracts.
C: extended information / all conserved candidate contracts, native authority each clock.
No monetary source extension, forecast lookahead, retrospective filters, or source requests.
"""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .custody_new import derive_recipient
from . import owner_estate_cross_context as cross
from . import owner_estate_incremental_context as overlay
from . import owner_estate_monetary_competition as estate
from . import owner_common_family_components as components
from . import owner_official_eur_source as wire
from .owner_earlier_lifecycle_digest_recovery import verified_download
REG=Path("ops/recent-estate-abc-contract-recovery-20261216.json")
from . import owner_recent_estate_abc as original
OUT=Path("evidence/recent-estate-abc-contract-recovery")
STUDY="OWNER_RECENT_ESTATE_ABC_NATIVE_CONTRACT_RECOVERY_2"
def check():
    p=read(REG)
    expected=dict(original.check(),Study=STUDY,OriginalRun=49786186754,
        OriginalFailureCommit="2add0c554edb9fa13df737f9602fe14aa0f1640a",OriginalFailureArtifact=16994596048,
        Contract="OPAQUE_NUMERIC_OR_NULL_V2",SeparateSourceTapeAndStreams=True)
    need(p==expected,"RECENT_ABC_RECOVERY_REGISTRATION")
    q=cross.check();e=estate.check();components.check()
    need(q["CombinedManifestSHA256"]==p["CombinedManifestSHA256"] and q["Series"]==709 and q["Markets"]==111 and
        len(e["Universe"])==61 and set(p["ReferenceSymbols"])<=set(e["Universe"]) and
        (e["Start"],e["SelectionFrom"],e["EvaluationFrom"],e["End"])==(p["From"],p["SelectionFrom"],p["EvaluationFrom"],p["Until"]),
        "RECENT_ABC_CONSERVED_DOMAINS")
    return p
def profile():
    p=next(x["Profile"] for x in components.variants() if x["Id"]=="PAV1_RANGE_V33")
    return dict(p,UseRecentComplementaryTimeframes=True,
        ComponentProfiles=[dict(x,UseRecentComplementaryTimeframes=True) for x in p["ComponentProfiles"]])
def category_rows(symbols,by):
    need(len(symbols)==len(set(symbols)) and all(type(s) is str and s for s in symbols),"RECENT_ABC_CATEGORY_SYMBOLS")
    rows=[]
    for s in symbols:
        value=by.get(s,{}).get("category")
        need(value is None or type(value) is int and 0<=value<2**63,"RECENT_ABC_CATEGORY_TOKEN")
        rows.append(dict(Symbol=s,Category=value))
    return rows
def protection_files(tape):
    # Reject symbolic links before hashing or accepting any source entry.
    need(tape.is_dir() and not tape.is_symlink(),"RECENT_ABC_PROTECTION_ROOT")
    root=tape.resolve(strict=True)
    files={}
    for f in tape.rglob("*"):
        need(not f.is_symlink() and f.resolve(strict=True).is_relative_to(root),
            "RECENT_ABC_PROTECTION_PATH")
        if f.is_dir():continue
        need(f.is_file(),"RECENT_ABC_PROTECTION_NOT_REGULAR")
        name=f.relative_to(tape).as_posix()
        need(name not in files,"RECENT_ABC_DUPLICATE_PROTECTION_PATH")
        files[name]=f
    return files

def verify_protection_files(tape,expected):
    files=protection_files(tape)
    need(bool(expected) and set(files)==set(expected) and all(
        sha(f)==expected[n] for n,f in files.items()),"RECENT_ABC_EXACT_PROTECTION_ROSTER")

def verify_protection_fixture():
    from tempfile import TemporaryDirectory
    from .guard import CaptureContractError
    with TemporaryDirectory() as d:
        root=Path(d);f=root/"x-bid-eer1.ticks";f.write_bytes(b"fixture")
        expected={f.name:sha(f)}
        verify_protection_files(root,expected)
        def rejects(tape=root):
            try:verify_protection_files(tape,expected)
            except CaptureContractError:return
            raise AssertionError("RECENT_ABC_UNBOUND_PROTECTION_ACCEPTED")
        extra=root/"x-bid-full-session.ticks";extra.write_bytes(b"extra")
        rejects();extra.unlink()
        f.write_bytes(b"changed");rejects()
        f.unlink();rejects()
        f.write_bytes(b"fixture")
        with TemporaryDirectory() as external:
            outside=Path(external)
            same=outside/f.name;same.write_bytes(b"fixture")
            f.unlink();f.symlink_to(same);rejects();f.unlink()
            f.write_bytes(b"fixture")
            alias=root/"directory-alias";alias.symlink_to(outside,target_is_directory=True)
            rejects();alias.unlink()
            alias=outside/"root-alias";alias.symlink_to(root,target_is_directory=True)
            rejects(alias)
        verify_protection_files(root,expected)

def fixture(path):
    check();verify_protection_fixture()
    symbols=["EURUSD","GBPUSD","AAPL.US","BTCUSD","UNKNOWN","UNMAPPED","NULL"]
    by={s:{"category":v} for s,v in zip(symbols,[17,17,18,18,17,999999,None])}
    for bad in (True,"17",17.5,{},-1,2**63):
        from .guard import CaptureContractError
        try: category_rows(["X"],{"X":{"category":bad}})
        except CaptureContractError: pass
        else: raise AssertionError("RECENT_ABC_INVALID_PYTHON_CATEGORY")
    series=[];manifest=[]
    for tf,width in (("H1",3600000),("M15",900000),("M5",300000)):
        bars=[dict(OpenAt=width*i,CloseAt=width*(i+1),Open=10,High=12,Low=9,Close=11,TickVolume=7) for i in range(2)]
        series.append(dict(Symbol="EURUSD",Timeframe=tf,Bars=bars))
        manifest.append(dict(Symbol="EURUSD",Timeframe=tf,File=tf+".json",Sha256="a"*64,Rows=len(bars)))
    write(path,dict(Categories=category_rows(symbols,by),Manifest=manifest,Series=series,Profile=profile()))
def prepare(work):
    p=check();cross.OUT=OUT/"restoration";cross.prepare(work)
    root=work/"prior/Base";source=root/"source.json";tape=root/"verified-protection"
    need(sha(source)==p["MonetarySourceSha256"] and tape.is_dir() and any(tape.iterdir()),"RECENT_ABC_ORIGINAL_MONETARY_BYTES")
    manifest=work/"cross-manifest.json";b=read(OUT/"restoration/source-binding.json")
    need(sha(manifest)==b["BoundManifestSHA256"] and b["PriorCombinedManifestSHA256"]==p["CombinedManifestSHA256"],"RECENT_ABC_INFORMATION_BINDING")
    roster=read(manifest);symbols=sorted({x["Symbol"] for x in roster})
    need(len(symbols)==111 and len(roster)==709 and set(estate.check()["Universe"])<=set(symbols),"RECENT_ABC_SOURCE_UNION")
    verified_download(*overlay.ROSTER,work/"abc-roster")
    raw=work/"abc-roster/receipt.json";need(sha(raw)==wire.history.RECEIPT_SHA,"RECENT_ABC_OFFICIAL_ROSTER")
    rr=read(raw)["contractRoster"];by={x["name"]:x for x in rr}
    need(len(by)==len(rr)==5343,"RECENT_ABC_OFFICIAL_IDENTITY")
    categories=category_rows(symbols,by)
    write(work/"abc-categories.json",categories)
    registry=estate.risk.restore_registry(work,estate.check())
    protection={name:sha(f) for name,f in sorted(protection_files(tape).items())}
    need(bool(protection),"RECENT_ABC_PROTECTION_ROSTER")
    plan=dict(Study=STUDY,SourceSha256=sha(source),ManifestSha256=sha(manifest),CategoriesSha256=sha(work/"abc-categories.json"),
        RegistrySha256=sha(registry),From=p["From"],SelectionFrom=p["SelectionFrom"],EvaluationFrom=p["EvaluationFrom"],Until=p["Until"],
        ReferenceSymbols=p["ReferenceSymbols"],InformationSymbols=symbols,MonetarySymbols=sorted(estate.check()["Universe"]),Profile=profile())
    write(work/"abc-plan.json",plan)
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    write(OUT/"input-binding.json",dict(PlanSha256=sha(work/"abc-plan.json"),RegistrationSha256=sha(REG),SourceSha256=sha(source),
        ManifestSha256=sha(manifest),CategoriesSha256=plan["CategoriesSha256"],OfficialRosterReceiptSha256=sha(raw),
        RegistrySha256=sha(registry),ProtectionFiles=protection,InformationSymbols=symbols,ReferenceSymbols=p["ReferenceSymbols"],
        PotentialMonetarySymbols=plan["MonetarySymbols"],MonetarySourceEnd=p["Until"],Orders=0,SourceBrokerRequests=0))
def evaluate(work):
    p=check();root=work/"prior/Base";source=root/"source.json";tape=root/"verified-protection";registry=work/"factorial-registry.json"
    b=read(OUT/"input-binding.json");plan=read(work/"abc-plan.json")
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN")) and
        sha(REG)==b["RegistrationSha256"] and sha(work/"abc-plan.json")==b["PlanSha256"] and sha(source)==b["SourceSha256"] and
        sha(work/"cross-manifest.json")==b["ManifestSha256"] and sha(work/"abc-categories.json")==b["CategoriesSha256"] and
        sha(registry)==b["RegistrySha256"] and
        plan["Profile"]==profile(),"RECENT_ABC_OFFLINE_BINDING")
    verify_protection_files(tape,b["ProtectionFiles"])
    subprocess.run(["dotnet","src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll","--owner-recent-estate-abc",
        str(work/"abc-plan.json"),str(source),str(work),str(OUT),str(tape),str(registry)],check=True)
    s=read(OUT/"result.json")
    need(s["Study"]==STUDY and s["ProtocolSha256"]==b["PlanSha256"] and s["SourceSha256"]==b["SourceSha256"] and
        s["ManifestSha256"]==b["ManifestSha256"] and s["VerifiedSeries"]==709 and s["InformationMarkets"]==111 and
        s["SharedPortfolioEvaluations"]==3 and s["InitialCapitalEurPerAlternative"]==300 and s["CapitalResets"]==s["Orders"]==0 and
        not s["AlternativeProfitsSummed"] and not s["AnnualQualification"] and
        [x["Id"] for x in s["Books"]]==["A","B","C"],"RECENT_ABC_ACTUAL_RESULT")
    a,b,c=s["Books"]
    need(a["MonetaryCandidateSymbols"]==b["MonetaryCandidateSymbols"]==p["ReferenceSymbols"] and
        len(c["MonetaryCandidateSymbols"])==61 and len(a["InformationSymbols"])==13 and
        b["InformationSymbols"]==c["InformationSymbols"] and len(b["InformationSymbols"])==111,"RECENT_ABC_AXES")
def seal(work):
    path=work/"recent-abc-private"
    if not path.is_dir() or not (OUT/"input-binding.json").is_file():return
    files=sorted(path.glob("*.json"))
    if not files:return
    public,_=derive_recipient(os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode())
    seal_files([(f,f.name) for f in files],OUT/"protected-cipher",public,os.environ["GITHUB_RUN_ID"],STUDY,
        sha(OUT/"input-binding.json"),complete=(OUT/"result.json").is_file(),protocol_sha=sha(REG))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","fixture","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="fixture":fixture(v.work)
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="evaluate":evaluate(v.work)
    else:seal(v.work)
