"""Runner-local exact interval index for repeated authenticated prefix queries.
No authority extension: keep original row order, decimal prices and conflict semantics.
Never publish the index; it is derived from the verified private registry.
"""
import json,re,sqlite3,time
from bisect import bisect_left,bisect_right
from decimal import Decimal
from .decode import need
from .merge_eur_scenarios import exact_json
from .owner_eq_source_provenance import Bounded,MAXAGE,exact_price,scan_alternative

class PrefixIndex:
    def __init__(self,path,database,expected):
        need(not database.exists(),'EQ_INDEX_FRESH_PRIVATE_DATABASE')
        self.db=sqlite3.connect(database)
        self.count=0
        self.candidate_rows=0
        try:
            self.db.execute('CREATE TABLE prefixes(seq INTEGER PRIMARY KEY,symbol TEXT,side TEXT,lo INTEGER,hi INTEGER,payload TEXT)')
            self.db.execute('CREATE TEMP TABLE bounds(symbol TEXT,side TEXT,lo INTEGER,hi INTEGER,PRIMARY KEY(symbol,side))')
            batch=[]
            with path.open(encoding='utf-8') as f:
                j=Bounded(f);j.consume('{');fields=set()
                while True:
                    name=j.value();need(name not in fields,'EQ_INDEX_DUPLICATE_FIELD');fields.add(name);j.consume(':')
                    if name=='Rows':
                        for x in j.array():
                            self.count+=1
                            w=x['Witness'];at=w['At'];end=w['SearchThrough'];start=w['SearchFrom']
                            need(type(at) is int and type(end) is int and type(start) is int and
                                w['Status']=='AUTHENTIC_LATEST_PREFIX' and w['PrefixNewestFirst'] and w['LeadingTimestampComplete'] and
                                0<=start<=at<=end and end-at<=MAXAGE and exact_price(w['Price'])>0 and
                                re.fullmatch(r'[0-9a-fA-F]{64}',x['EvidenceSha256']),'EQ_INDEX_AUTHENTIC_PREFIX')
                            batch.append((self.count,x['Symbol'],x['Side'],at,end,exact_json(x)))
                            if len(batch)>=4096:
                                self.db.executemany('INSERT INTO prefixes VALUES(?,?,?,?,?,?)',batch);batch.clear()
                    else:j.value()
                    if j.peek()=='}':j.consume('}');break
                    j.consume(',')
                need(j.peek()=='' and 'Rows' in fields and self.count==expected,'EQ_INDEX_COMPLETE_SOURCE')
            self.db.executemany('INSERT INTO prefixes VALUES(?,?,?,?,?,?)',batch)
            self.db.execute('CREATE INDEX prefix_ranges ON prefixes(symbol,side,lo,hi)')
            self.db.commit()
        except BaseException:
            self.db.close()
            raise
    def __enter__(self):return self
    def __exit__(self,*args):self.db.close()
    def query(self,demands):
        clocks={k:sorted(v) for k,v in demands.items() if v}
        self.db.execute('DELETE FROM bounds')
        self.db.executemany('INSERT INTO bounds VALUES(?,?,?,?)',[(s,d,a[0],a[-1]) for (s,d),a in clocks.items()])
        matches={};conflicts=set();candidates=0
        for symbol,side,at,end,payload in self.db.execute(
            'SELECT p.symbol,p.side,p.lo,p.hi,p.payload FROM bounds b JOIN prefixes p INDEXED BY prefix_ranges '
            'ON p.symbol=b.symbol AND p.side=b.side AND p.lo<=b.hi AND p.hi>=b.lo ORDER BY p.seq'):
            candidates+=1
            a=clocks[symbol,side];lo=bisect_left(a,at);hi=bisect_right(a,end)
            if lo==hi:continue
            x=json.loads(payload,parse_float=Decimal);price=exact_price(x['Witness']['Price'])
            for t in a[lo:hi]:
                key=(symbol,side,t);old=matches.get(key)
                if old is not None and (old['Witness']['At'],exact_price(old['Witness']['Price']))!=(at,price):
                    conflicts.add(key)
                if old is None or end==t:matches[key]=x
        for k in conflicts:matches.pop(k,None)
        self.candidate_rows+=candidates
        return matches,conflicts,self.count

class AdaptivePrefixQuery:
    """Select exact scan or private index BEFORE outcomes, based on reuse cost.
    Benchmark is from authenticated 48537902357, not a universal speed claim.
    New source sizes/runner loads have no certified timing; retain actual telemetry.
    """
    def __init__(self,path,database,expected,planned_queries,build_seconds=103.785,
                 scan_seconds=11.231,index_query_seconds=None):
        need(type(planned_queries) is int and planned_queries>0 and build_seconds>=0 and scan_seconds>0,
            'EQ_ADAPTIVE_RESOURCE_DOMAIN')
        self.path=path;self.expected=expected;self.planned=planned_queries
        self.mode='STREAM_ORACLE'
        self.index=None;self.candidate_rows=None;self.count=0;self.queries=0;self.full_scan_rows=0
        self.build_seconds=0.;self.query_seconds=0.
        # Index needs measured per-query cost too; absent measurement, prefer
        # exact streaming. No optimistic zero query-time assumption.
        if index_query_seconds is not None:
            need(index_query_seconds>=0,'EQ_ADAPTIVE_INDEX_QUERY_COST')
            if build_seconds+planned_queries*index_query_seconds<planned_queries*scan_seconds:
                start=time.monotonic();self.index=PrefixIndex(path,database,expected)
                self.build_seconds=time.monotonic()-start;self.count=self.index.count
                self.mode='PRIVATE_INTERVAL_INDEX'
    def __enter__(self):return self
    def __exit__(self,*args):
        if self.index is not None:self.index.__exit__(*args)
    def query(self,demands):
        need(self.queries<self.planned,'EQ_ADAPTIVE_QUERY_BUDGET')
        start=time.monotonic()
        if self.index is None:
            result=scan_alternative(self.path,demands,self.expected)
            self.full_scan_rows+=result[2]
        else:
            result=self.index.query(demands);self.candidate_rows=self.index.candidate_rows
        self.queries+=1;self.query_seconds+=time.monotonic()-start
        return result
    def receipt(self):
        return dict(PrefixQueryMode=self.mode,RegistryRowsIndexed=self.count,
            RegistryRowsVerifiedPerQuery=self.expected,RegistryCandidateRowsCumulative=self.candidate_rows,
            FullScanRowsCumulative=self.full_scan_rows,PlannedQueries=self.planned,ActualQueries=self.queries,
            IndexBuildSeconds=round(self.build_seconds,6),QuerySecondsCumulative=round(self.query_seconds,6))
