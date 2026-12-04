"""Acquire the existing authenticated estate source; no new broker requests."""
import argparse,json,os
from pathlib import Path
from . import owner_estate_staged_recovery as staged
from .verified_research_cache import sha
def shape(x,d=0):
    if d>4:return type(x).__name__
    if isinstance(x,dict):return {k:shape(v,d+1) for k,v in x.items()}
    if isinstance(x,list):return {"Count":len(x),"First":shape(x[0],d+1) if x else None}
    return x if isinstance(x,(int,float,bool,type(None))) else str(x)[:120]
def acquire(work):
    os.environ['MXM_ESTATE_MONETARY_RESUME']='1'
    root,receipt=staged.restore_source(work)
    out=Path("evidence/interruption-source");out.mkdir(parents=True,exist_ok=True)
    source=json.loads((root/"source.json").read_text())
    plan=json.loads((root/"plan.json").read_text())
    report={"Study":"AUTHENTIC_ESTATE_INTERRUPTION_SOURCE_1","SourceSha256":sha(root/"source.json"),
            "ProtocolSha256":sha(root/"plan.json"),"OriginalReceipt":receipt,
            "Shape":shape(source),"Plan":plan,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False}
    (out/"acquisition.json").write_text(json.dumps(report,indent=2))
    print(json.dumps({"Study":report["Study"],"SourceSha256":report["SourceSha256"],"MarketCount":len(source.get("Markets",[]))}))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--work",type=Path,required=True);a=p.parse_args();acquire(a.work)
