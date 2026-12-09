"""Lossless source accessions, content-addressed sequence objects and quote projections.
No event identity is inferred from equal timestamps/prices. No raw public exports.
Partition transaction is atomic; the original encrypted source is never altered.
"""
import array,collections,hashlib,json,sqlite3,sys,zlib
from pathlib import Path
DAY=86400000
def need(ok,msg):
    if not ok:raise RuntimeError(msg)
def canon(x):return json.dumps(x,sort_keys=True,separators=(",",":"),ensure_ascii=True).encode()
def digest(x):return hashlib.sha256(x).hexdigest()
def encode(rows,width):
    a=array.array("q")
    for row in rows:
        need(len(row)==width and all(type(x) is int for x in row),"CANONICAL_WIRE_RECORD")
        a.extend(row)
    if sys.byteorder!="little":a.byteswap()
    return a.tobytes()
def decode(raw,width):
    need(len(raw)%(8*width)==0,"CANONICAL_RECORD_WIDTH")
    a=array.array("q");a.frombytes(raw)
    if sys.byteorder!="little":a.byteswap()
    return zip(*(a[i::width] for i in range(width)))
def union(ranges):
    out=[]
    for a,b in sorted(ranges):
        need(a<=b,"CANONICAL_COVERAGE")
        if out and a<=out[-1][1]+1:out[-1][1]=max(out[-1][1],b)
        else:out.append([a,b])
    return out
class Partition:
    def __init__(self,root,domain,day):
        self.domain=domain;self.day=day
        self.key=digest(canon([domain,day]))
        self.path=Path(root)/(self.key+".sqlite3")
        self.db=sqlite3.connect(self.path)
        self.db.execute("PRAGMA journal_mode=DELETE")
        self.db.execute("PRAGMA synchronous=FULL")
        self.db.executescript("""
        CREATE TABLE IF NOT EXISTS domain (identity BLOB NOT NULL);
        CREATE TABLE IF NOT EXISTS objects (sha TEXT PRIMARY KEY, width INTEGER NOT NULL,
            records INTEGER NOT NULL, payload BLOB NOT NULL);
        CREATE TABLE IF NOT EXISTS accessions (id TEXT PRIMARY KEY, source BLOB NOT NULL, lane TEXT NOT NULL,
            lo INTEGER NOT NULL, hi INTEGER NOT NULL, available INTEGER, complete INTEGER NOT NULL,
            object_sha TEXT NOT NULL REFERENCES objects(sha));
        """)
        self.db.execute("PRAGMA foreign_keys=ON")
        with self.db:
            old=self.db.execute("SELECT identity FROM domain").fetchall()
            identity=canon([domain,day])
            if not old:self.db.execute("INSERT INTO domain VALUES (?)",(identity,))
            else:need(old==[(identity,)],"CANONICAL_DOMAIN_IDENTITY")
    def add(self,source,lane,lo,hi,available,complete,rows,width):
        need(isinstance(source,dict) and bool(source) and bool(lane) and
             self.day<=lo<=hi<self.day+DAY and (available is None or available>=hi),"CANONICAL_ACCESSION_CLOCK")
        raw=encode(rows,width);count=len(raw)//(8*width)
        need(all(lo<=r[0]<=hi for r in decode(raw,width)),"CANONICAL_ROW_SCOPE")
        # Domain + width + actual ordered normalized sequence. Identical
        # objects share bytes; every original accession still has its own identity.
        sha=digest(canon([self.domain,width])+b"\0"+raw)
        source_bytes=canon(source);sid=digest(source_bytes)
        record=(source_bytes,lane,lo,hi,available,int(complete),sha)
        with self.db:
            old=self.db.execute("SELECT source,lane,lo,hi,available,complete,object_sha FROM accessions WHERE id=?",(sid,)).fetchone()
            if old is not None:
                need(old==record,"CANONICAL_ACCESSION_CONFLICT")
                return False
            obj=self.db.execute("SELECT width,records,payload FROM objects WHERE sha=?",(sha,)).fetchone()
            if obj is None:self.db.execute("INSERT INTO objects VALUES (?,?,?,?)",(sha,width,count,zlib.compress(raw,3)))
            else:need(obj[0]==width and obj[1]==count and zlib.decompress(obj[2])==raw,"CANONICAL_OBJECT_COLLISION")
            self.db.execute("INSERT INTO accessions VALUES (?,?,?,?,?,?,?,?)",(sid,*record))
        return True
    def read(self,sid):
        row=self.db.execute("SELECT a.object_sha,o.width,o.records,o.payload FROM accessions a JOIN objects o ON a.object_sha=o.sha WHERE a.id=?",(sid,)).fetchone()
        need(row is not None,"CANONICAL_ACCESSION_MISSING")
        sha,width,count,compressed=row;raw=zlib.decompress(compressed)
        need(len(raw)==count*width*8 and digest(canon([self.domain,width])+b"\0"+raw)==sha,"CANONICAL_OBJECT_RESTORE")
        return list(decode(raw,width))
    def summarize(self):
        lanes=collections.defaultdict(collections.Counter);cover=collections.defaultdict(list)
        accesses=0;observations=0;object_refs=collections.Counter();widths=set()
        source_index=[]
        rows=self.db.execute("SELECT a.id,a.source,a.lane,a.lo,a.hi,a.available,a.complete,a.object_sha,o.width,o.records FROM accessions a JOIN objects o ON a.object_sha=o.sha ORDER BY a.id").fetchall()
        for sid,source,lane,lo,hi,available,complete,sha,width,n in rows:
            values=self.read(sid);need(len(values)==n,"CANONICAL_COUNT")
            widths.add(width);lanes[lane].update(values);accesses+=1;observations+=n;object_refs[sha]+=1
            if complete:cover[lane].append([lo,hi])
            source_index.append([sid,sha,digest(source),lo,hi,available,complete,n])
        need(len(widths)<=1,"CANONICAL_MIXED_RECORD_SEMANTICS")
        common=collections.Counter();total=collections.Counter()
        for counts in lanes.values():common|=counts;total.update(counts)
        # Equality candidates are not a proof of event identity. The
        # multiset max is a mathematical lower bound on possible unique
        # observation multiplicity IF sources describe the same event stream.
        by_time=collections.Counter(r[0] for r in total)
        overlap=sum(sum(b-a+1 for a,b in union(v)) for v in cover.values())-sum(b-a+1 for a,b in union([x for v in cover.values() for x in v]))
        projected=len(total);width=next(iter(widths),0)
        objects,bytes_stored=self.db.execute("SELECT COUNT(*),COALESCE(SUM(length(payload)),0) FROM objects").fetchone()
        raw_object_bytes=self.db.execute("SELECT COALESCE(SUM(width*records*8),0) FROM objects").fetchone()[0]
        return dict(Partition=self.key,Accessions=accesses,ObservationRecords=observations,
            UniqueOrderedPayloadObjects=objects,RepeatedExactSequenceAccessions=accesses-objects,
            UncompressedInputBytes=observations*width*8,UniqueSequenceBytes=raw_object_bytes,
            CompressedObjectBytes=bytes_stored,ValueGroups=projected,
            WithinLaneRepeatedValueOccurrences=sum(sum(c.values())-len(c) for c in lanes.values()),
            CrossLaneEqualValueMultiplicityCandidates=observations-sum(common.values()),
            ConflictingValueTimestamps=sum(n>1 for n in by_time.values()),
            CoveredMillisUnion=sum(b-a+1 for a,b in union([x for v in cover.values() for x in v])),
            CrossLaneCoverageMultiplicityMillis=overlap,UnknownAvailabilityAccessions=sum(x[5] is None for x in rows),
            ValuationProjectionSHA256=digest(encode(sorted(total),width)) if width else None,
            AccessionsManifestSHA256=digest(canon(source_index)),AllAccessionsRestored=True,
            EventUniquenessCertified=False,SourceOrderPreserved=True)
    def close(self):self.db.close()
def check():
    import tempfile
    with tempfile.TemporaryDirectory() as tmp:
        domain=dict(provider="SYNTHETIC",instrument="X",semantic="BID",precision=100000)
        p=Partition(tmp,domain,0)
        a=[(1,10),(1,10),(1,12),(2,20)];b=[(1,10),(1,12),(2,21)]
        need(p.add({"a":1},"A",0,10,20,True,a,2),"CANONICAL_FIRST")
        need(not p.add({"a":1},"A",0,10,20,True,a,2),"CANONICAL_IDEMPOTENT")
        need(p.add({"a":2},"B",0,10,21,True,a,2),"CANONICAL_SECOND_SOURCE")
        need(p.add({"a":3},"C",0,10,22,True,b,2),"CANONICAL_CONFLICT_SOURCE")
        try:p.add({"a":1},"A",0,10,20,True,b,2)
        except RuntimeError as e:need(str(e)=="CANONICAL_ACCESSION_CONFLICT","CANONICAL_EXPECTED_CONFLICT")
        else:raise RuntimeError("CANONICAL_CONFLICT_ACCEPTED")
        p.close();p=Partition(tmp,domain,0)
        need(p.read(digest(canon({"a":1})))==a and p.read(digest(canon({"a":3})))==b,"CANONICAL_EXACT_RESTORE")
        s=p.summarize();need(s["ObservationRecords"]==11 and s["ValueGroups"]==4 and
            s["UniqueOrderedPayloadObjects"]==2 and s["ConflictingValueTimestamps"]==2 and
            s["CrossLaneEqualValueMultiplicityCandidates"]==6 and s["CrossLaneCoverageMultiplicityMillis"]==22,
            "CANONICAL_GROUP_ORACLE")
        p.close()
