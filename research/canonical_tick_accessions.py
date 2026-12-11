"""Read official tick accessions from the common canonical format, without mutation.
Original multiplicity and conflicts survive. Complete server coverage does not
assert a fresh quote at every clock. All returned prices remain protected data.
"""
import json,sqlite3
from pathlib import Path
from . import owner_canonical_source_store as core

class CanonicalTickAccessions:
    def __init__(self,root):
        self.index={}
        for path in sorted(Path(root).glob("*.sqlite3")):
            db=self.open(path)
            try:
                identities=db.execute("SELECT identity FROM domain").fetchall()
                core.need(len(identities)==1,"COMMON_TICK_DOMAIN")
                domain,day=json.loads(identities[0][0])
                core.need(path.stem==core.digest(core.canon([domain,day])),"COMMON_TICK_PARTITION")
                if domain.get("Semantic") not in ("TICK_BID","TICK_ASK"):continue
                core.need(domain.get("WirePriceScale")==100000 and domain.get("Decoder")=="MXM_SIGNED_DELTA_V1",
                    "COMMON_TICK_SEMANTICS")
                key=(domain["InstrumentId"],domain["Semantic"])
                for sid,source,lo,hi,available,complete in db.execute(
                        "SELECT id,source,lo,hi,available,complete FROM accessions ORDER BY lo,hi,id"):
                    self.index.setdefault(key,[]).append((path,domain,day,sid,json.loads(source),lo,hi,available,bool(complete)))
            finally:db.close()
    @staticmethod
    def open(path):return sqlite3.connect(Path(path).resolve().as_uri()+"?mode=ro",uri=True)
    def window(self,instrument,side,lo,hi,artifact):
        core.need(side in ("BID","ASK") and lo<=hi,"COMMON_TICK_WINDOW")
        rows=[];coverage=[];clocks=[];accessions=0
        for path,domain,day,sid,source,a,b,available,complete in self.index.get((instrument,"TICK_"+side),[]):
            if source.get("Archive")!=artifact or b<lo or a>hi:continue
            db=self.open(path)
            try:
                p=core.Partition.__new__(core.Partition);p.db=db;p.domain=domain;p.day=day
                values=p.read(sid)
            finally:db.close()
            rows.extend(x for x in values if lo<=x[0]<=hi)
            if complete:coverage.append([max(lo,a),min(hi,b)])
            clocks.append(available);accessions+=1
        # Sorting identifies conflicting values at equal clocks; it never
        # invents a source arrival order or collapses repeated observations.
        return dict(Rows=[list(x) for x in sorted(rows)],Complete=core.union(coverage)==[[lo,hi]],Accessions=accessions,
            SourceCaptureAt=max(clocks) if clocks and all(x is not None for x in clocks) else None,
            EventUniquenessCertified=False)
