"""Exact custody and distinct semantic restore of accepted recovered FX books.
No economic replay, broker request, authentication, key export or product runtime.
"""
import argparse,gzip,hashlib,json,os,re,subprocess,zipfile
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_held_fx_durable_ciphertext import envelope,owner,REPO
REG=Path("ops/recovered-books-durable-custody-20261211.json")
OUT=Path("evidence/recovered-books-durable-custody")
ROOT="evidence/native-context-recovered-fx-capital-recovery"
STUDY="OWNER_RECOVERED_BOOKS_DURABLE_CUSTODY_1"
PIN=dict(Id=16529781705,Run=48799235398,Bytes=13864818,
 Sha256="9a608642cc9d2612fce1c911d80754c74810b96d944e78d8bc51664f26d3a3be")
PUBLIC_COMMIT="d21a5765d92284b40ddb8150f5abebec6bb2358a"
PUBLIC_BLOB="09fd565a4dfef80af40f11f87a7b6d3dd4a47e67"
def check():
    p=read(REG)
    need(p==dict(Study=STUDY,Artifact=PIN,PublicCommit=PUBLIC_COMMIT,PublicSummaryBlob=PUBLIC_BLOB,
        OriginalEconomicEvaluationReplayed=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        PublicProjectionsAlreadyConserved=True,KeyExportAuthorized=False),"RECOVERED_BOOKS_CUSTODY_SCOPE")
    return p
def public(root):
    root=Path(root)
    need(subprocess.check_output(["git","hash-object",str(root/"summary.json")],text=True).strip()==PUBLIC_BLOB,
        "RECOVERED_BOOKS_PUBLIC_SUMMARY_ID")
    summary=read(root/"summary.json")
    need(summary["CompleteStudy"] and summary["MatchedScores"]==21456 and len(summary["Books"])==4,
        "RECOVERED_BOOKS_PUBLIC_COMPLETION")
    return summary,read(root/"binding.json")
def inspect(path,root):
    check();summary,binding=public(root)
    need(path.stat().st_size==PIN["Bytes"] and sha(path)==PIN["Sha256"],"RECOVERED_BOOKS_ORIGINAL_ZIP")
    books={"book-"+b["Policy"]+"-S"+str(b["Cost"])+".json.sealed":b for b in summary["Books"]}
    with zipfile.ZipFile(path) as z:
        names=z.namelist()
        need(len(names)==len(set(names)) and set(names)==set(books)|{"receipt.json"} and z.testzip() is None,
            "RECOVERED_BOOKS_ZIP_ROSTER")
        r=json.loads(z.read("receipt.json"),parse_float=Decimal)
        need(set(r)=={"Study","RunId","SealedBooks"} and r["Study"]=="OWNER_NATIVE_CONTEXT_RECOVERED_FX_CAPITAL_1" and
            r["RunId"]==str(PIN["Run"]) and len(r["SealedBooks"])==4,"RECOVERED_BOOKS_RECEIPT")
        seen=set();rows=[];recipients=set()
        for row in r["SealedBooks"]:
            need(set(row)=={"File","PlainSha256","CipherSha256","BookSha256","Completion"} and
                row["File"] in books and row["File"] not in seen,"RECOVERED_BOOKS_SEALED_ROSTER")
            seen.add(row["File"]);b=books[row["File"]];c=row["Completion"]
            need(all(re.fullmatch(r"[a-f0-9]{64}",row[k]) for k in ("PlainSha256","CipherSha256","BookSha256")) and
                row["BookSha256"]==b["CandidateBookSha256"] and hashlib.sha256(z.read(row["File"])).hexdigest()==row["CipherSha256"],
                "RECOVERED_BOOKS_CIPHER_AND_BOOK")
            need(set(c)=={"Policy","DetailsSha256","ProtocolDigest","CompletedWithoutError"} and
                c["Policy"]==b["PolicyReceipt"] and c["DetailsSha256"]==row["BookSha256"] and
                c["ProtocolDigest"]==binding["ManifestSha256"] and c["CompletedWithoutError"] is True,
                "RECOVERED_BOOKS_PUBLIC_COMPLETION_PARITY")
            recipients.add(envelope(z.read(row["File"]),PIN["Run"]))
            rows.append(dict(File=row["File"],Bytes=z.getinfo(row["File"]).file_size,
                CipherSha256=row["CipherSha256"],CompressedPlainSha256=row["PlainSha256"],BookSha256=row["BookSha256"]))
        need(len(recipients)==1 and seen==set(books),"RECOVERED_BOOKS_RECIPIENT_AND_COMPLETE_ROSTER")
        return dict(Artifact=PIN,Members=[dict(Name=n,Bytes=z.getinfo(n).file_size,
            Sha256=hashlib.sha256(z.read(n)).hexdigest()) for n in sorted(names)],Books=rows,
            RecipientFingerprint=next(iter(recipients)),CRCVerified=True,PublicReceiptComparedExactly=True)
def preserve():
    owner();check();OUT.mkdir(parents=True,exist_ok=False)
    m=json.loads(subprocess.check_output(["gh","api",f"repos/{REPO}/actions/artifacts/{PIN['Id']}"]))
    need(m["workflow_run"]["id"]==PIN["Run"] and m["size_in_bytes"]==PIN["Bytes"] and
        m["digest"]=="sha256:"+PIN["Sha256"] and not m["expired"],"RECOVERED_BOOKS_ACTIONS_METADATA")
    path=OUT/(str(PIN["Id"])+".zip")
    with path.open("xb") as f:subprocess.run(["gh","api",f"repos/{REPO}/actions/artifacts/{PIN['Id']}/zip"],stdout=f,check=True)
    r=inspect(path,Path(ROOT))
    write(OUT/"receipt.json",dict(Study=STUDY,RegistrationSha256=sha(REG),Archive=r,
        PublicCommit=PUBLIC_COMMIT,PublicSummaryBlob=PUBLIC_BLOB,PublicProjectionsDuplicated=False,
        SourceDecrypted=False,KeyExported=False,KeyDurabilityCertified=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
def verify(root):
    check();r=read(root/"receipt.json")
    need(r["Study"]==STUDY and r["RegistrationSha256"]==sha(REG) and
        r["Archive"]==inspect(root/(str(PIN["Id"])+".zip"),Path(ROOT)) and
        set(x.name for x in root.iterdir())=={"receipt.json","SHA256SUMS",str(PIN["Id"])+".zip"},
        "RECOVERED_BOOKS_DURABLE_READBACK")
    return r
def restore(root,out):
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"RECOVERED_BOOKS_RESTORE_NO_BROKER_OR_WRITER_CONTEXT")
    from .custody import unseal_new
    from .custody_new import derive_recipient
    r=verify(root);summary,_=public(Path(ROOT));by={"book-"+b["Policy"]+"-S"+str(b["Cost"])+".json.sealed":b for b in summary["Books"]}
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();_,fingerprint=derive_recipient(key)
    need(fingerprint==r["Archive"]["RecipientFingerprint"],"RECOVERED_BOOKS_CURRENT_ACCESS_AUTHORITY")
    reports=[]
    with zipfile.ZipFile(root/(str(PIN["Id"])+".zip")) as z:
        for record in r["Archive"]["Books"]:
            compressed=unseal_new(z.read(record["File"]),key,str(PIN["Run"]))
            need(hashlib.sha256(compressed).hexdigest()==record["CompressedPlainSha256"],"RECOVERED_BOOKS_COMPRESSED_PLAIN_ID")
            raw=gzip.decompress(compressed)
            need(hashlib.sha256(raw).hexdigest()==record["BookSha256"],"RECOVERED_BOOKS_EXACT_SEMANTIC_BYTES")
            b=json.loads(raw,parse_float=Decimal);ref=by[record["File"]]
            need(b["Policy"]==ref["Policy"] and b["Cost"]==ref["Cost"] and
                abs(sum(x["NetEur"] for x in b["Closed"])-ref["CandidateClosedNetEur"])<=Decimal("1e-12") and
                len(b["Closed"])==ref["CandidateClosedFragments"],"RECOVERED_BOOKS_RESTORED_MONEY")
            reports.append(dict(Policy=b["Policy"],Cost=b["Cost"],BookSha256=record["BookSha256"],
                OriginalBytesRestored=True,ClosedFragments=len(b["Closed"]),ClosedNetEur=ref["CandidateClosedNetEur"]))
    out.mkdir(parents=True,exist_ok=False)
    write(out/"semantic-readback.json",dict(Study=STUDY,ArchivedCommit=subprocess.check_output(["git","rev-parse","HEAD"],text=True).strip(),
        OriginalArtifact=PIN,PublicCommit=PUBLIC_COMMIT,Books=reports,DistinctRunnerGitRestore=True,
        ActionsOriginalRequired=False,ExactProtectedLedgerBytesRestored=True,CurrentAccessAuthorityVerified=True,
        KeyDurabilityCertified=False,KeyExported=False,HistoricalBrokerMoneyCertified=False,GlobalCustodyQualified=False,
        OriginalEconomicEvaluationReplayed=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","preserve","verify","restore"])
    a.add_argument("--root",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    elif v.stage=="preserve":preserve()
    elif v.stage=="verify":verify(v.root)
    else:restore(v.root,v.out)
