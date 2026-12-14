"""Exact original artifact custody, never re-evaluate the strategy."""
import hashlib,sys,zipfile
from pathlib import Path
EXPECTED={
    "opportunity-allocation.json":"0204d48e65898ba730780408ee26b89201ab43b61bb2593b4cbd1181630b1257",
    "risk-decomposition.json":"4d64ae7fe829ff63dc5823d4f50dc4c33e8437ed68f3a39f202a3ff5d48536aa",
    "revision.txt":"416ab9f7ddfac7aa4250980fb7797eac642189037eb1d51fd9d31927c99e426c"}
def digest(b):return hashlib.sha256(b).hexdigest()
def need(x,msg):
    if not x:raise ValueError(msg)
def verify(src,out):
    need(digest(src.read_bytes())=="e4c6193261b0bd829638f39ebaef792396e051282dd55b0a340c10d2435a12c0","ORIGINAL_ZIP_SHA")
    with zipfile.ZipFile(src) as z:
        names=z.namelist()
        need(len(names)==4 and set(names)==set(EXPECTED)|{"SHA256SUMS"} and z.testzip() is None,"ORIGINAL_ROSTER_CRC")
        manifest=z.read("SHA256SUMS")
        items={n.removeprefix("./"):h for h,n in (s.split("  ",1) for s in manifest.decode().splitlines())}
        need(items==EXPECTED,"ORIGINAL_MANIFEST")
        files={n:z.read(n) for n in names}
        need(all(digest(files[n])==h for n,h in EXPECTED.items()),"ORIGINAL_MEMBER_SHA")
        need(files["revision.txt"].decode().strip()=="f8f61d1cd10dab787f025cb5c837fa33e86287f1","ORIGINAL_REVISION")
    out.mkdir(parents=True,exist_ok=False)
    for n,b in files.items():(out/n).write_bytes(b)
    print("ORIGINAL_ARTIFACT_16718967045_SHA_CRC_AND_3_MANIFEST_MEMBERS_PASS_NO_REEVALUATION")
if __name__=="__main__":verify(Path(sys.argv[1]),Path(sys.argv[2]))
