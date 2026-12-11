"""New authentic held-action labels from accepted books; never replay their policies.
Restore only the source and four protected books needed by this new consumer.
"""
import argparse,gzip,hashlib,os,shutil,subprocess,time,zipfile,resource
from pathlib import Path
from . import owner_native_context_recovered_fx_capital as base
from . import owner_recovered_books_durable_custody as durable
from . import owner_recovered_held_action_labels as original
from .durable_ciphertext_archive import restore_from_git
from .custody import unseal_new
from .custody_new import derive_recipient
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha,seal_files
from .decode import need
from .realized_remaining_operand_audit import verify,literal
REG=Path("ops/intrahour-held-action-labels-20261211.json")
OUT=Path("evidence/intrahour-held-action-labels")
SEALED=Path("intrahour-held-action-labels-protected")
STUDY="OWNER_INTRAHOUR_HELD_ACTION_LABELS_1"
NATIVE=Path("research/IntrahourManagementLabels/bin/Release/net10.0/Mxm.Replay.dll")
def check():
    p=read(REG);parent=original.check()
    need(p["Study"]==STUDY and p["ParentRegistration"]==str(original.REG) and
        p["ParentRegistrationSha256"]==sha(original.REG)=="ada4bc8326ae95470845778708da4c70b212ae36fc1e8a477f8a8d8a07b096a6" and
        p["SourceSha256"]==parent["SourceSha256"] and p["ReviewStepMs"]==300000 and
        p["ExcludePreviouslyEvaluatedWholeHourClocks"] and p["ContextOrigin"]=="LAST_CLOSED_H1" and
        p["OriginMass"]=="H1_CLOSED_ORIGIN_AND_DAY" and p["HistoricalRowFiles"]==16 and
        p["MinimumOrigins"]==24 and p["MinimumDays"]==5 and p["HistoricalLabelCommit"]=="34aee96a0ab1fd2b1e68c821092e9903a78d0d9b" and
        p["HistoricalManifestBlob"]=="e8b1e7942c8c06136ac8fe4f92aa49b511ab228d" and
        p["NewHourlyLabelsCommit"]=="1bafa4b5b47752ce30d17232e1fba44bf35a367c" and
        p["NewHourlyCheckpointBlob"]=="31b703045f70b7e1bd6c9aa48ccc070d1800bc31" and
        not any(p[k] for k in ("HistoricalLabelsRegenerated","SourceBrokerRequests","Orders","CloudActivated",
            "CapitalOpportunityPriceKnown","FullEconomicManagementEffectCertified")),"INTRAHOUR_REGISTERED_SCOPE")
    return dict(parent,Study=STUDY)
def gitbytes(commit,path,blob=None):
    if blob is not None:
        need(subprocess.check_output(["git","rev-parse",commit+":"+path],text=True).strip()==blob,"INTRAHOUR_GIT_BLOB")
    return subprocess.check_output(["git","show",commit+":"+path])
def prepare(work):
    p=check();cfg=read(REG)
    # Reuse the qualified source/book restore, never the accepted economic evaluation.
    # Its binary binding points to this explicitly registered new native consumer.
    original.NATIVE=NATIVE
    original.prepare(work)
    producer=read(work/"management-binding.json")
    write(work/"parent-source-binding.json",producer)
    m=read(work/"manifest.json");bank=work/"historical-bank";bank.mkdir()
    for commit in (cfg["HistoricalLabelCommit"],cfg["NewHourlyLabelsCommit"]):
        subprocess.run(["git","fetch","--no-tags","--depth=1","origin",commit],check=True)
    root="evidence/native-remaining-action-labels";commit=cfg["HistoricalLabelCommit"]
    lines=gitbytes(commit,root+"/SHA256SUMS",cfg["HistoricalManifestBlob"]).decode().splitlines()
    hashes={}
    for line in lines:
        bits=line.split(maxsplit=1);name=bits[1].removeprefix("*").removeprefix("./")
        need(name not in hashes and not Path(name).is_absolute() and ".." not in Path(name).parts,"INTRAHOUR_HISTORICAL_MANIFEST")
        hashes[name]=bits[0]
    def old(name):
        raw=gitbytes(commit,root+"/"+name)
        need(name in hashes and hashlib.sha256(raw).hexdigest()==hashes[name],"INTRAHOUR_HISTORICAL_FILE")
        return raw
    provenance=read_bytes(old("provenance.json"))
    need({x["Label"]:x["SourceSha256"] for x in provenance["Sources"]}["CURRENT_EXPOSED"]==p["SourceSha256"],
        "INTRAHOUR_HISTORICAL_SOURCE_ID")
    summary=read_bytes(old("summary.json"))
    need(summary["Study"]=="OWNER_NATIVE_REMAINING_ACTION_SOURCE_LABELS_1" and summary["OriginalPoliciesReplayed"]==0 and
        summary["OriginalPredictorsRefitted"]==0 and summary["Orders"]==0 and not summary["CloudActivated"],
        "INTRAHOUR_HISTORICAL_STUDY")
    files=[]
    for b in summary["Books"]:
        if b["Source"]!="CURRENT_EXPOSED":continue
        name=b["RowFile"];need(Path(name).name==name and b["Cost"] in (0,2),"INTRAHOUR_HISTORICAL_ROW_NAME")
        target=bank/("historical-"+name);target.write_bytes(old(name));files.append(target)
    need(len(files)==12,"INTRAHOUR_ALL_MATCHING_HISTORICAL_BOOKS")
    newer=cfg["NewHourlyLabelsCommit"];root2="evidence/recovered-held-action-labels-protected"
    r=read_bytes(gitbytes(newer,root2+"/checkpoint-receipt.json",cfg["NewHourlyCheckpointBlob"]))
    need(r["Study"]=="OWNER_RECOVERED_HELD_ACTION_LABELS_1" and r["RunId"]=="48875077986" and
        r["SourceSha256"]==p["SourceSha256"] and r["Complete"] and r["ExpectedFiles"]==8,
        "INTRAHOUR_NEW_HOURLY_AUTHENTIC_LABELS")
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    for record in r["Files"]:
        name=record["Path"]
        if name.endswith("-prequential.json"):continue
        need(Path(name).name==name and name.endswith(".json"),"INTRAHOUR_NEW_HOURLY_ROW_NAME")
        raw=bytearray()
        for part in record["Parts"]:
            cipher=gitbytes(newer,root2+"/"+part["File"])
            need(part["Offset"]==len(raw) and hashlib.sha256(cipher).hexdigest()==part["CipherSha256"],"INTRAHOUR_HOURLY_CIPHER")
            plain=gzip.decompress(unseal_new(cipher,key,r["RunId"]))
            need(len(plain)==part["Bytes"] and hashlib.sha256(plain).hexdigest()==part["PlainSha256"],"INTRAHOUR_HOURLY_PART")
            raw.extend(plain)
        need(len(raw)==record["Bytes"] and hashlib.sha256(raw).hexdigest()==record["Sha256"],"INTRAHOUR_HOURLY_RAW")
        target=bank/("accepted-hourly-"+name);target.write_bytes(raw);files.append(target)
    need(len(files)==cfg["HistoricalRowFiles"]==16,"INTRAHOUR_INPUT_BANK_COMPLETENESS")
    m.update(Study=STUDY,ReviewStepMs=cfg["ReviewStepMs"],ExcludeWholeHour=True,
        HistoricalRowFiles=[str(f.resolve()) for f in files],HistoricalHashes={str(f.resolve()):sha(f) for f in files})
    write(work/"manifest.json",m)
    write(work/"management-binding.json",dict(Study=STUDY,RegistrationSha256=sha(REG),ManifestSha256=sha(work/"manifest.json"),
        SourceSha256=p["SourceSha256"],NativeBinarySha256=sha(NATIVE),BookHashes=p["BookHashes"],
        ParentSourceBindingSha256=sha(work/"parent-source-binding.json"),HistoricalLabelCommit=cfg["HistoricalLabelCommit"],
        NewHourlyLabelsCommit=cfg["NewHourlyLabelsCommit"],HistoricalRows=[dict(File=f.name,Sha256=sha(f)) for f in files],
        OriginalAcceptedEconomicEvaluationReplayed=False,HistoricalLabelsRegenerated=False,ReviewStepMs=300000,
        PreviouslyEvaluatedWholeHourClocksExcluded=True,CompetingCapitalPriceKnown=False))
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
