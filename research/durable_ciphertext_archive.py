"""Exact restore of a previously qualified small encrypted Git archive.
Research infrastructure only. No broker, authentication, key or publication.
"""
import hashlib, io, subprocess, zipfile
from pathlib import Path
from .decode import need
from .verified_research_cache import sha

def restore_from_git(pin,locator,destination):
    need(type(pin["Id"]) is int and type(pin["Run"]) is int and pin["Id"]>0 and pin["Run"]>0,
        "DURABLE_GIT_ARCHIVE_ID")
    commit=locator["Commit"];path=locator["ArchivePath"]
    need(len(commit)==40 and all(c in "0123456789abcdef" for c in commit) and
        not Path(path).is_absolute() and ".." not in Path(path).parts and
        path.startswith("evidence/held-fx-durable-ciphertext/") and path.endswith("/"+str(pin["Id"])+".zip") and
        locator["Sha256"]==pin["Sha256"],"DURABLE_GIT_ARCHIVE_LOCATOR")
    subprocess.run(["git","fetch","--filter=blob:none","--no-tags","--depth=1","origin",commit],check=True)
    obj=commit+":"+path
    need(subprocess.check_output(["git","rev-parse",obj],text=True).strip()==locator["Blob"],"DURABLE_GIT_ARCHIVE_BLOB")
    data=subprocess.check_output(["git","show",obj])
    need(len(data)==locator["Bytes"] and hashlib.sha256(data).hexdigest()==pin["Sha256"],"DURABLE_GIT_ARCHIVE_BYTES")
    destination=Path(destination);destination.mkdir(mode=0o700,parents=True,exist_ok=False)
    members=[]
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        names=archive.namelist()
        need(len(names)==len(set(names)) and all(not Path(n).is_absolute() and ".." not in Path(n).parts and
            not n.endswith("/") and (n.endswith(".sealed") or n=="receipt.json") for n in names) and
            archive.testzip() is None,"DURABLE_GIT_ARCHIVE_MEMBERS")
        for name in names:
            raw=archive.read(name);target=destination/name
            target.parent.mkdir(parents=True,exist_ok=True)
            target.write_bytes(raw)
            members.append(dict(File=name,Bytes=len(raw),Sha256=sha(target)))
    return dict(ArtifactId=pin["Id"],OriginalRun=pin["Run"],OriginalArchiveSha256=pin["Sha256"],
        DurableCommit=commit,DurableBlob=locator["Blob"],ArchiveBytes=len(data),Members=members,
        ExactOriginalArchiveVerified=True,ActionsArchiveUsed=False,ActionsOriginalRequired=False,
        SourceDecrypted=False,SourceBrokerRequests=0,AuthenticationRepeated=False,Orders=0)
