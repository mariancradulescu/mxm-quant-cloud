"""Restore authenticated bounded result files independently of source.json conventions."""
import gzip,hashlib,io,json
from pathlib import Path,PurePosixPath
from decimal import Decimal
from .custody import unseal_new
from .decode import need
from .merge_eur_scenarios import read
from .verified_research_cache import sha

def safe_name(name):
    need(isinstance(name,str) and name and chr(92) not in name and
        not PurePosixPath(name).is_absolute() and ".." not in PurePosixPath(name).parts and
        PurePosixPath(name).as_posix()==name,"BOUNDED_RESTORE_SAFE_PATH")
    return name

def inventory(receipt):
    need(receipt["Schema"]=="MXM_BOUNDED_FILE_CHECKPOINT_V1" and receipt["MaximumPlainChunkBytes"]==33554432 and
        receipt["ExpectedFiles"]==len(receipt["Files"]) and receipt["Orders"]==0 and not receipt["CloudActivated"],
        "BOUNDED_RESTORE_SCHEMA")
    paths=set();parts=set()
    for f in receipt["Files"]:
        name=safe_name(f["Path"]);need(name not in paths,"BOUNDED_RESTORE_DUPLICATE_FILE");paths.add(name);offset=0
        for p in f["Parts"]:
            name=safe_name(p["File"]);need(Path(name).name==name and name not in parts and p["Offset"]==offset and
                0<p["Bytes"]<=33554432,"BOUNDED_RESTORE_PART_LAYOUT")
            parts.add(name);offset+=p["Bytes"]
        need(offset==f["Bytes"] and (f["Bytes"]==0 or bool(f["Parts"])),"BOUNDED_RESTORE_FILE_LAYOUT")
    return paths,parts

def restore(folder,target,key,run,study,source_sha,protocol_sha,*,required_paths=None,expected_complete=True):
    # Explicit incomplete-evidence readback is not a resumable state.
    # Require a pinned selection; all cipher/manifest/plain hashes remain checked.
    need(expected_complete is True or (expected_complete is False and required_paths is not None),"BOUNDED_PARTIAL_EXACT_SELECTION")
    folder=Path(folder);target=Path(target);need(not target.exists(),"BOUNDED_RESTORE_FRESH_TARGET")
    receipt=read(folder/"checkpoint-receipt.json")
    paths,parts=inventory(receipt)
    need(receipt["RunId"]==str(run) and receipt["Study"]==study and receipt["Complete"] is expected_complete and
        receipt["SourceSha256"]==source_sha and receipt["ProtocolSha256"]==protocol_sha,
        "BOUNDED_RESTORE_EXACT_AUTHORITY")
    cipher=folder/"manifest.sealed";need(sha(cipher)==receipt["ManifestCipherSha256"],"BOUNDED_RESTORE_MANIFEST_CIPHER")
    clear=gzip.decompress(unseal_new(cipher.read_bytes(),key,str(run)))
    manifest=json.loads(clear,parse_float=Decimal)
    need(manifest=={k:v for k,v in receipt.items() if k!="ManifestCipherSha256"},"BOUNDED_RESTORE_AUTHENTIC_MANIFEST")
    expected=parts|{"manifest.sealed","checkpoint-receipt.json"}
    need({p.name for p in folder.iterdir() if p.is_file()}==expected,"BOUNDED_RESTORE_CIPHER_INVENTORY")
    # The complete authenticated inventory remains mandatory. A consumer may
    # select explicit exact files, never an unchecked prefix or omitted metadata.
    requested=paths if required_paths is None else set(safe_name(n) for n in required_paths)
    need(bool(requested) and requested<=paths and
        (required_paths is None or len(requested)==len(required_paths)),"BOUNDED_RESTORE_REQUIRED_FILE_INVENTORY")
    part_specs={p["File"]:p for f in manifest["Files"] for p in f["Parts"]}
    for name,expected_part in part_specs.items():
        part=folder/name
        need(not part.is_symlink() and sha(part)==expected_part["CipherSha256"],"BOUNDED_RESTORE_PART_CIPHER")
    selected=[f for f in manifest["Files"] if f["Path"] in requested]
    # Complete manifest/path/authority validation precedes creation of any output.
    target.mkdir(mode=0o700,parents=True)
    for f in selected:
        path=target/f["Path"];path.parent.mkdir(parents=True,exist_ok=True)
        with path.open("xb") as writer:
            for p in f["Parts"]:
                cipher=folder/p["File"];need(not cipher.is_symlink() and sha(cipher)==p["CipherSha256"],"BOUNDED_RESTORE_PART_CIPHER")
                raw=unseal_new(cipher.read_bytes(),key,str(run))
                with gzip.GzipFile(fileobj=io.BytesIO(raw)) as stream:
                    plain=stream.read(33554433)
                    need(len(plain)==p["Bytes"] and not stream.read(1) and hashlib.sha256(plain).hexdigest()==p["PlainSha256"],
                        "BOUNDED_RESTORE_PART_PLAIN")
                need(writer.tell()==p["Offset"],"BOUNDED_RESTORE_PART_OFFSET");writer.write(plain)
        need(path.stat().st_size==f["Bytes"] and sha(path)==f["Sha256"],"BOUNDED_RESTORE_COMPLETE_FILE")
    return {f["Path"]:f["Sha256"] for f in selected}

def literal():
    import tempfile
    from cryptography.hazmat.primitives import serialization
    from cryptography.hazmat.primitives.asymmetric import rsa
    from .verified_research_cache import seal_files
    from .bounded_exact_json import write
    from .guard import CaptureContractError
    with tempfile.TemporaryDirectory() as d:
        root=Path(d);source=root/"source";source.mkdir()
        (source/"multi.json").write_bytes(b"a"*33554433);(source/"empty").touch()
        key=rsa.generate_private_key(public_exponent=65537,key_size=2048)
        private=key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
        public=key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)
        folder=root/"cipher"
        receipt=seal_files([(source/"multi.json","nested/multi.json"),(source/"empty","empty")],folder,public,"1","FIXTURE","a"*64,protocol_sha="b"*64)
        files=restore(folder,root/"restored",private,"1","FIXTURE","a"*64,"b"*64)
        need(files=={"nested/multi.json":sha(source/"multi.json"),"empty":sha(source/"empty")},"BOUNDED_AUTHENTIC_MULTI_PART_AND_EMPTY")
        one=restore(folder,root/"selected",private,"1","FIXTURE","a"*64,"b"*64,required_paths=["empty"])
        need(one=={"empty":sha(source/"empty")} and not (root/"selected/nested").exists(),"BOUNDED_EXACT_CONSUMER_SELECTION")
        for required in (["missing-summary.json"],["empty","empty"]):
            target=root/("missing" if len(required)==1 else "duplicate")
            try:restore(folder,target,private,"1","FIXTURE","a"*64,"b"*64,required_paths=required)
            except CaptureContractError as e:need(str(e)=="BOUNDED_RESTORE_REQUIRED_FILE_INVENTORY" and not target.exists(),
                "BOUNDED_MISSING_OR_DUPLICATED_CONSUMER_REQUIREMENT_FAILS_BEFORE_WRITE")
            else:raise AssertionError("BOUNDED_CONSUMER_INVENTORY_ACCEPTED")
        changed=read(folder/"checkpoint-receipt.json");changed["Files"][0]["Path"]="alias.json";write(folder/"checkpoint-receipt.json",changed)
        try:restore(folder,root/"untrusted-manifest",private,"1","FIXTURE","a"*64,"b"*64)
        except CaptureContractError as e:need(str(e)=="BOUNDED_RESTORE_AUTHENTIC_MANIFEST" and not (root/"untrusted-manifest").exists(),"BOUNDED_MANIFEST_FAILS_BEFORE_WRITE")
        else:raise AssertionError("BOUNDED_ACCEPTED_UNAUTHENTIC_RECEIPT")
        write(folder/"checkpoint-receipt.json",receipt)
        part=folder/receipt["Files"][0]["Parts"][0]["File"];data=part.read_bytes();part.write_bytes(data[:-1]+bytes([data[-1]^1]))
        try:restore(folder,root/"tampered",private,"1","FIXTURE","a"*64,"b"*64)
        except CaptureContractError as e:need(str(e)=="BOUNDED_RESTORE_PART_CIPHER","BOUNDED_CIPHER_TAMPER_REJECTED")
        else:raise AssertionError("BOUNDED_ACCEPTED_TAMPERED_CIPHER")
    print("BOUNDED_RESULT_AUTHENTIC_MULTI_PART_EMPTY_EXACT_CONSUMER_SELECTION_MANIFEST_AND_TAMPER_LITERAL_PASS")

if __name__=="__main__":literal()
