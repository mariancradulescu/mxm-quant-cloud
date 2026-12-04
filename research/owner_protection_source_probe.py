"""Read the preserved, already audited financial exports for a new management study.
No downloads, broker credentials, prices invented, or financial conclusions.
"""
import json,zipfile,hashlib
from pathlib import Path
ROOT=Path("docs/framework-evolution-20261203/frozen-financial-run-47100788741")
OUT=Path("evidence/protection-source")
def shape(x,depth=0):
    if depth>4:return type(x).__name__
    if isinstance(x,dict):return {k:shape(v,depth+1) for k,v in x.items()}
    if isinstance(x,list):return {"Count":len(x),"First":shape(x[0],depth+1) if x else None,
                                 "Sample":x[:2] if x and all(isinstance(t,(int,float,str,type(None))) for t in x[:2]) else None}
    return x if isinstance(x,(int,float,bool,type(None))) else str(x)[:160]
def main():
    OUT.mkdir(parents=True,exist_ok=True)
    results=[]
    for p in sorted(ROOT.glob("*.zip")):
        if p.name=="complete.zip":continue
        row={"Path":str(p),"Sha256":hashlib.sha256(p.read_bytes()).hexdigest(),"Entries":[]}
        with zipfile.ZipFile(p) as z:
            for n in z.namelist():
                if n.endswith("/"):continue
                b=z.read(n);entry={"Name":n,"Bytes":len(b)}
                if n.endswith(".json"):
                    obj=json.loads(b);entry["Shape"]=shape(obj)
                elif n.endswith((".jsonl",".ndjson",".csv")):
                    entry["SampleLines"]=b.decode().splitlines()[:2]
                row["Entries"].append(entry)
        results.append(row)
    report={"Study":"PROTECTION_MANAGEMENT_SOURCE_ACQUISITION_1","Archives":results,
            "Orders":0,"CloudActivated":False,"MonetaryResultsComputed":False}
    (OUT/"source-shapes.json").write_text(json.dumps(report,indent=2))
    print(json.dumps(report))
if __name__=="__main__":main()
