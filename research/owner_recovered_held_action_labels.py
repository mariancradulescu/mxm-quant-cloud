"""New authentic held-action labels from accepted books; never replay their policies.
Restore only the source and four protected books needed by this new consumer.
"""
import argparse,gzip,hashlib,os,shutil,subprocess,time,zipfile,resource
from pathlib import Path
from . import owner_native_context_recovered_fx_capital as base
from . import owner_recovered_books_durable_custody as durable
from .durable_ciphertext_archive import restore_from_git
from .custody import unseal_new
from .custody_new import derive_recipient
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .decode import need
from .realized_remaining_operand_audit import verify,literal
REG=Path("ops/recovered-held-action-labels-20261211.json")
OUT=Path("evidence/recovered-held-action-labels")
SEALED=Path("recovered-held-action-labels-protected")
STUDY="OWNER_RECOVERED_HELD_ACTION_LABELS_1"
NATIVE=Path("research/RecoveredManagementLabels/bin/Release/net10.0/Mxm.Replay.dll")
def check():
    p=read(REG)
    need(p["Study"]==STUDY and p["Source"]=="CURRENT_EXPOSED" and p["SourceSha256"]==base.check()["SourceSha256"] and
        p["AcceptedBooksRun"]==48799235398 and p["DurableBooksCommit"]=="3d596c0e75d8cd990fda6a20c4b3459619665def" and
        p["DurableArchivePath"]=="evidence/recovered-books-durable-custody/16529781705.zip" and
        p["ArchiveSha256"]==durable.PIN["Sha256"] and p["ArchiveBytes"]==durable.PIN["Bytes"] and
        len(p["BookHashes"])==4 and p["Policies"]==base.check()["Policies"] and p["Costs"]==[0,2] and
        p["DiagnosticHorizonsHours"]==[1,2] and p["ClosedBarFeatureAvailability"]=="INDEPENDENT_V2" and
        p["AllContractReductionsEnumerated"] and not any(p[k] for k in ("KnownFutureOutcomeBeforeDecisionAllowed",
        "DiagnosticHorizonsAreRuntimeRules","LegacyTwelveDomainsClosed","CapitalOpportunityPriceKnown",
        "SourceBrokerRequests","Orders","CloudActivated","OriginalAcceptedEconomicEvaluationReplayed")),
        "RECOVERED_MANAGEMENT_REGISTRATION")
    return p
def prepare(work):
    p=check()
    need(os.environ.get("GITHUB_REPOSITORY")==durable.REPO and os.environ.get("GITHUB_EVENT_NAME")=="push" and
        os.environ.get("GITHUB_REF")=="refs/heads/main" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1","RECOVERED_MANAGEMENT_OWNER_MAIN_SCOPE")
    start=time.monotonic()
    # Existing CURRENT source authority, without 204MB of irrelevant forecast/identity/comparator shards.
    base.gap.current.prepare(work)
    binding=read(work/"binding.json");source=Path(binding["Source"])
    need(sha(source)==p["SourceSha256"] and (source.parent/"verified-protection").is_dir(),"RECOVERED_MANAGEMENT_SOURCE")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();public,_=derive_recipient(key)
    (work/"recipient.pem").write_bytes(public)
    subprocess.run(["git","fetch","--no-tags","--depth=1","origin",p["DurableBooksCommit"]],check=True)
    data=subprocess.check_output(["git","show",p["DurableBooksCommit"]+":"+p["DurableArchivePath"]])
    need(len(data)==p["ArchiveBytes"] and hashlib.sha256(data).hexdigest()==p["ArchiveSha256"],"RECOVERED_MANAGEMENT_DURABLE_ZIP")
    archive=work/"books.zip";archive.write_bytes(data);books=work/"accepted-books";books.mkdir()
    with zipfile.ZipFile(archive) as z:
        names=z.namelist();need(len(names)==len(set(names)) and
            set(names)=={n+".sealed" for n in p["BookHashes"]}|{"receipt.json"} and z.testzip() is None,
            "RECOVERED_MANAGEMENT_BOOK_ROSTER")
        receipt=read_bytes(z.read("receipt.json"));need(receipt["RunId"]==str(p["AcceptedBooksRun"]),"RECOVERED_MANAGEMENT_BOOK_RUN")
        for r in receipt["SealedBooks"]:
            need(r["File"] in names and hashlib.sha256(z.read(r["File"])).hexdigest()==r["CipherSha256"],"RECOVERED_MANAGEMENT_CIPHER")
            compressed=unseal_new(z.read(r["File"]),key,str(p["AcceptedBooksRun"]))
            need(hashlib.sha256(compressed).hexdigest()==r["PlainSha256"],"RECOVERED_MANAGEMENT_GZIP")
            raw=gzip.decompress(compressed);name=r["File"].removesuffix(".sealed")
            need(name in p["BookHashes"] and hashlib.sha256(raw).hexdigest()==r["BookSha256"]==p["BookHashes"][name],
                "RECOVERED_MANAGEMENT_ORIGINAL_BOOK_BYTES")
            (books/name).write_bytes(raw)
    need({x.name for x in books.iterdir()}==set(p["BookHashes"]),"RECOVERED_MANAGEMENT_COMPLETE_BOOKS")
    vp=base.check()["Valuation"];folder=work/"valuation"
    restore_from_git(vp,dict(Commit="91603d0fa41633e4d09fe9e69348a7a0c4a20e57",
        ArchivePath="evidence/held-fx-durable-ciphertext/16520262463.zip",Blob="d2ef692c4baafb98b601f860fa543b7cb050c029",
        Bytes=1460,Sha256=vp["Sha256"]),folder)
    point=base.custody.unpack(folder,vp["Receipt"],key,str(vp["Run"]))
    need(point["SourceSha256"]==p["SourceSha256"] and [x["At"] for x in point["Clocks"]]==base.check()["Clocks"],
        "RECOVERED_MANAGEMENT_FX_SCOPE")
    write(work/"points.json",point)
    m=dict(Study=STUDY,Sources=[dict(Label=p["Source"],Source=str(source.resolve()),SourceSha256=p["SourceSha256"],
        Plan=str((work/"information-plan.json").resolve()),TickDirectory=str((source.parent/"verified-protection").resolve()))],
        BookDirectory=str(books.resolve()),BookHashes=p["BookHashes"],
        RecoveredFxWitness=str((work/"points.json").resolve()),RecoveredFxSha256=sha(work/"points.json"))
    write(work/"manifest.json",m)
    write(work/"management-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),ManifestSha256=sha(work/"manifest.json"),
        SourceSha256=p["SourceSha256"],NativeBinarySha256=sha(NATIVE),BookHashes=p["BookHashes"],
        DurableBooksCommit=p["DurableBooksCommit"],OriginalActionsBooksRequired=False,UnusedPooledArchivesRestored=False,
        EarlierSourceRestored=False,PreparationSeconds=str(time.monotonic()-start),OriginalAcceptedEconomicEvaluationReplayed=False))
def read_bytes(raw):
    import json
    from decimal import Decimal
    return json.loads(raw,parse_float=Decimal)
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"RECOVERED_MANAGEMENT_CREDENTIAL_FREE")
    binding=read(work/"management-binding.json")
    need(binding["RegistrationSha256"]==sha(REG) and binding["ManifestSha256"]==sha(work/"manifest.json") and
        binding["NativeBinarySha256"]==sha(NATIVE),"RECOVERED_MANAGEMENT_NATIVE_BINDING")
    native=work/"native-output";start=time.monotonic();before=resource.getrusage(resource.RUSAGE_CHILDREN)
    done=subprocess.run(["dotnet",str(NATIVE.resolve()),str(work/"manifest.json"),str(native)])
    after=resource.getrusage(resource.RUSAGE_CHILDREN)
    OUT.mkdir(parents=True,exist_ok=False)
    for name in ("management-binding.json",):(OUT/name).write_bytes((work/name).read_bytes())
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    # Preserve genuine complete/partial raw output even if a later arithmetic gate fails.
    rawfiles=sorted((native/"raw").glob("*.json")) if (native/"raw").is_dir() else []
    if rawfiles:seal_files([(x,x.name) for x in rawfiles],SEALED,(work/"recipient.pem").read_bytes(),
        os.environ["GITHUB_RUN_ID"],STUDY,p["SourceSha256"],complete=done.returncode==0,protocol_sha=sha(work/"manifest.json"))
    write(OUT/"study-status.json",dict(Study=STUDY,NativeGenerationComplete=done.returncode==0,
        NativeExitCode=done.returncode,RawFilesConserved=len(rawfiles),ArithmeticValidated=False,
        FullEconomicManagementEffectCertified=False,Orders=0,CloudActivated=False))
    if done.returncode:
        if (native/"partial-books.json").is_file():shutil.copyfile(native/"partial-books.json",OUT/"partial-books.json")
        raise SystemExit(done.returncode)
    for x in native.iterdir():
        if x.is_file() and (x.name=="summary.json" or x.name.startswith("realized-operands-")):shutil.copyfile(x,OUT/x.name)
    try:
        report=verify(OUT);write(OUT/"arithmetic-readback.json",report)
    except Exception as error:
        status=read(OUT/"summary.json");status.update(NativeGenerationComplete=True,CompleteStudy=False,
            ProjectionStatus="FAILED",ProjectionErrorType=type(error).__name__)
        write(OUT/"summary.json",status)
        raise
    write(OUT/"study-status.json",dict(Study=STUDY,NativeGenerationComplete=True,NativeExitCode=0,
        RawFilesConserved=len(rawfiles),ArithmeticValidated=True,FullEconomicManagementEffectCertified=False,
        Orders=0,CloudActivated=False))
    write(OUT/"execution.json",dict(Study=STUDY,NativeSeconds=str(time.monotonic()-start),
        NativeUserCpuSeconds=str(after.ru_utime-before.ru_utime),NativeSystemCpuSeconds=str(after.ru_stime-before.ru_stime),
        NativeMaximumResidentKiB=after.ru_maxrss,OriginalAcceptedEconomicEvaluationReplayed=False,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
def conserve_check(root):
    import re
    from .owner_held_fx_durable_ciphertext import envelope
    p=check();r=read(root/"checkpoint-receipt.json")
    need(r["Study"]==STUDY and r["SourceSha256"]==p["SourceSha256"] and r["RunId"]==os.environ["GITHUB_RUN_ID"] and
        r["Schema"]=="MXM_BOUNDED_FILE_CHECKPOINT_V1" and r["Orders"]==0 and not r["CloudActivated"] and
        sha(root/"manifest.sealed")==r["ManifestCipherSha256"],"RECOVERED_MANAGEMENT_CUSTODY_MANIFEST")
    expected={"manifest.sealed","checkpoint-receipt.json"};names=set()
    for f in r["Files"]:
        need(set(f)=={"Path","Bytes","Sha256","Parts"} and
            re.fullmatch(r"CONTEXT_EXPANDING_(FLAT|REGIME)_UTILITY_RISK-S[02](-prequential)?\.json",f["Path"]) is not None and
            f["Path"] not in names,"RECOVERED_MANAGEMENT_CUSTODY_PRIVATE_PATH")
        names.add(f["Path"]);offset=0
        for part in f["Parts"]:
            need(set(part)=={"File","Offset","Bytes","PlainSha256","CipherSha256"} and
                re.fullmatch(r"part-[0-9]{6}\.sealed",part["File"]) is not None and part["File"] not in expected and
                part["Offset"]==offset and sha(root/part["File"])==part["CipherSha256"],
                "RECOVERED_MANAGEMENT_CUSTODY_PART")
            expected.add(part["File"]);offset+=part["Bytes"]
        need(offset==f["Bytes"],"RECOVERED_MANAGEMENT_CUSTODY_FILE_BYTES")
    need(r["ExpectedFiles"]==len(r["Files"]) and set(x.name for x in root.iterdir())==expected,
        "RECOVERED_MANAGEMENT_CUSTODY_COMPLETE_ROSTER")
    for name in expected-{"checkpoint-receipt.json"}:envelope((root/name).read_bytes(),int(r["RunId"]))

if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","conserve-check"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check();literal()
    elif v.stage=="prepare":prepare(v.work)
    elif v.stage=="conserve-check":conserve_check(v.work)
    else:evaluate(v.work)
