"""Metadata-only inventory. Absence of a declaration is NOT independence."""
import argparse
import datetime as dt
import hashlib
import json
import re
from pathlib import Path

DAY = 86400000
DATE = re.compile(r"\d{4}-\d{2}-\d{2}")
PAIRS = (("startMs", "endMs"), ("start", "end"), ("Start", "End"),
         ("StartMs", "EndMs"), ("fromMs", "toMs"), ("FromMs", "ToMs"),
         ("startUtcMs", "endUtcMs"), ("from", "to"), ("From", "To"))
DAYS = {"calibrationDays", "replayDays", "selectionDays", "evaluationDays"}
CALENDAR = {"calendar", "calendars", "selectionCalendar", "evaluationCalendar",
            "developmentCalendar", "exactCalendar", "ranges", "sourceRanges"}
def stamp(x):
    if isinstance(x, int) and not isinstance(x, bool) and 946684800000 <= x <= 4102444800000:
        return x
    if isinstance(x, str) and DATE.fullmatch(x):
        try:
            return int(dt.datetime.fromisoformat(x).replace(tzinfo=dt.timezone.utc).timestamp()*1000)
        except ValueError:
            return None
    return None
def collect(obj, location=""):
    rows = []
    def add(a,b,key,kind, inclusive=False):
        a,b = stamp(a),stamp(b)
        if a is not None and b is not None and a <= b:
            # Date endpoints have unknown inclusivity; conservatively cover that day.
            rows.append({"FromMs":a,"UntilMs":b+DAY if inclusive else b+1,
                         "Field":location+key,"Basis":kind})
    if not isinstance(obj,dict):
        return rows
    for a,b in PAIRS:
        if a in obj and b in obj:
            add(obj[a],obj[b],"/"+a+"+"+b,"DECLARED_RANGE_CONSERVATIVE",
                isinstance(obj[b],str))
    bounds=obj.get("TestBoundaries")
    if isinstance(bounds,list) and bounds:
        add(obj.get("InitialFitFrom"),bounds[-1],"/InitialFitFrom+TestBoundaries","FIT_AND_EVALUATION_RANGE")
    for k,v in obj.items():
        if k in DAYS and isinstance(v,list):
            for i,x in enumerate(v):
                if isinstance(x,str) and DATE.fullmatch(x):
                    add(x,x,f"/{k}/{i}","DECLARED_DAY",True)
        if k in CALENDAR:
            if isinstance(v,str):
                matches=DATE.findall(v)
                if len(matches)==2:
                    add(matches[0],matches[1],"/"+k,"DECLARED_CALENDAR",True)
            elif isinstance(v,list):
                for i,x in enumerate(v):
                    rows.extend(collect(x,f"{location}/{k}/{i}"))
            elif isinstance(v,dict):
                rows.extend(collect(v,location+"/"+k))
                for name,x in v.items():
                    if isinstance(x,dict):
                        rows.extend(collect(x,location+"/"+k+"/"+name))
    return rows
def union(rows):
    out=[]
    for a,b in sorted((x["FromMs"],x["UntilMs"]) for x in rows):
        if out and a<=out[-1][1]:
            out[-1][1]=max(out[-1][1],b)
        else:
            out.append([a,b])
    return out
def iso(ms):
    return dt.datetime.fromtimestamp(ms/1000,dt.timezone.utc).isoformat()
def main():
    p=argparse.ArgumentParser()
    p.add_argument("--output",type=Path,required=True)
    args=p.parse_args()
    registry=Path("research/evidence_registry.json")
    catalog=Path("docs/OWNER_ALL_STUDY_EVIDENCE_REVIEW_20261128.json")
    items=[]
    files={}
    def load(path):
        data=path.read_bytes()
        files[str(path)]=hashlib.sha256(data).hexdigest()
        return json.loads(data)
    def record(name,path,obj):
        rows=collect(obj)
        items.append({"Entry":name,"File":str(path),"Intervals":rows,
                      "Status":"DECLARED_EXPOSURE_OR_PROTECTED_SOURCE_SCOPE" if rows else "DATE_SCOPE_UNRESOLVED",
                      "IndependentEligibility":False})
    reg=load(registry)
    for i,x in enumerate(reg.get("sources",[])):
        record(f"registry.sources[{i}]",registry,x)
    for i,x in enumerate(reg.get("prospectiveStudies",[])):
        record(f"registry.prospectiveStudies[{i}]",registry,x)
    for i,x in enumerate(load(catalog)["Rows"]):
        record(f"catalog.{x['Study']}",catalog,x.get("OriginalRegistryEntry") or {})
    for path in sorted(Path("research").glob("*.json")):
        if path==registry or any(s in path.name for s in ("receipt","result","consolidation","recovery","resume","attribution","execution","summary","diagnosis","registry","catalog")):
            continue
        obj=load(path)
        if isinstance(obj,dict) and ("Study" in obj or "study" in obj or "id" in obj or "_protocol" in path.name):
            record("protocol."+path.stem,path,obj)
    merged=union([z for x in items for z in x["Intervals"]])
    report={"Schema":"OWNER_HISTORICAL_EXPOSURE_INVENTORY_V1",
            "Method":"Metadata declarations only; broad time union across instruments, including planned/source-only scope conservatively protected; no result inspection or independence inference.",
            "SourceFilesSha256":files,"Entries":items,"EntryCount":len(items),
            "EntriesWithDeclaredIntervals":sum(bool(x["Intervals"]) for x in items),
            "UnresolvedDateScopeEntries":sum(not x["Intervals"] for x in items),
            "ProtectedCalendarUnion":[{"FromMs":a,"UntilMs":b,"FromUtc":iso(a),"UntilUtc":iso(b)} for a,b in merged],
            "CertifiedIndependentIntervals":[],"IndependentConfirmationMonthsCertified":0,
            "UnknownExposurePolicy":"NOT_ELIGIBLE_UNTIL_GLOBAL_PROVENANCE_RECONCILED",
            "Limitations":["Inventory is not an exhaustive reconstruction of every archive, historical source or feature lookback.","Uncovered intervals are not certified independent; source availability, cross-study exposure, feature horizons and access provenance must be reconciled before any confirmation.","Do not read potential holdout outcomes to choose holdout dates."],
            "Orders":0,"CloudActivated":False}
    args.output.parent.mkdir(parents=True,exist_ok=True)
    args.output.write_text(json.dumps(report,indent=2,sort_keys=True)+"\n")
    print(json.dumps({k:v for k,v in report.items() if k in ("EntryCount","EntriesWithDeclaredIntervals","UnresolvedDateScopeEntries","ProtectedCalendarUnion","IndependentConfirmationMonthsCertified")}))
if __name__=="__main__":
    main()
