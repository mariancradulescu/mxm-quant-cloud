"""Independent population result custody; never promote an incomplete study."""
import hashlib
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha

def manifest(root):
    root=Path(root)
    files=sorted(p for p in root.rglob("*") if p.is_file() and p.name!="SHA256SUMS")
    need(bool(files) and all(not p.is_symlink() for p in files),"POPULATION_MANIFEST_FILES")
    content="".join(sha(p)+"  "+p.relative_to(root).as_posix()+"\n" for p in files)
    (root/"SHA256SUMS").write_text(content,encoding="utf-8")

def verify(root):
    root=Path(root);lines=(root/"SHA256SUMS").read_text().splitlines();seen=set()
    for line in lines:
        digest,sep,name=line.partition("  ");p=root/name
        need(sep=="  " and len(digest)==64 and name not in seen and not Path(name).is_absolute() and
            ".." not in Path(name).parts and p.is_file() and not p.is_symlink() and sha(p)==digest,"POPULATION_MANIFEST_DIGEST")
        seen.add(name)
    need(seen=={p.relative_to(root).as_posix() for p in root.rglob("*") if p.is_file() and p.name!="SHA256SUMS"},
        "POPULATION_MANIFEST_ROSTER")
    return sha(root/"SHA256SUMS")

def completed(root,receipt):
    root=Path(root)
    need(receipt["Status"]=="VALIDATED" and receipt["SummarySha256"]==sha(root/"summary.json") and
        receipt["DailySha256"]==sha(root/"daily.json"),"POPULATION_VALIDATED_RESULT")
    write(root/"population-receipt.json",receipt);manifest(root);verify(root)
