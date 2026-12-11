"""Consume accepted A–G; recover coverage and fit new direct mid/spread model.
No repeated original policy, no original packet replay, no new broker calls.
All Wednesdays retained to compare the original coverage and evaluate a new model.
"""
import argparse,collections,json,math,os,shutil,subprocess
from pathlib import Path
from . import owner_canonical_annual_quote_information as q
from . import owner_canonical_annual_increment as inc
from . import owner_canonical_earlier_union as g
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_partition_checkpoint as cp
from . import owner_canonical_source_store as core
from .decode import need
from .bounded_exact_json import write
from .verified_research_cache import sha
REG=Path("ops/annual-ag-quote-decomposition-20261211.json")
STUDY="OWNER_ANNUAL_AG_QUOTE_DECOMPOSITION_1"
DAY=q.DAY;STEP=q.STEP;AGE=q.AGE;K=7
def check():
    p=json.loads(REG.read_text())
    need(p=={"Study":"OWNER_ANNUAL_AG_QUOTE_DECOMPOSITION_1","G":[16490239909,48720700226,"006480b59431b5848298a68c85ea4207edb7b331775fe4f0ff66848e2b5f4cbd"],"GPublic":[16490614920,48720700226,"e7f7e1f3f5344d78457d18acee0cd967a97a20223b8b887b8940caefc428f32a"],"GRevision":"b04db539742cdf2bff43c22a239f916833ec6cbd","Manifest":"7964e11e3caca4a391901669ff2b8e429b2a3e09348a6eace4b971ec7e97d534","Records":524494151,"Partitions":14235,"Prior":[16488218293,48716639342,"10b36507b9128449e6ef0f7658768f458bce372d8e16e83572bd47a10a28bb81"],"PriorFeatureKnown":70842,"PriorEndpointKnown":67115,"Days":52,"Symbols":13,"Requested":123032,"MinRows":24,"MinDays":5,"RidgePenalty":1,"SourceBrokerRequests":0,"Orders":0,"CloudActivated":False,"PortfolioEvaluated":False},"AG_QUOTE_REGISTRATION")
    q.check();g.check()
    need(len(q.sample_days())==p["Days"],"AG_QUOTE_CALENDAR")
    return p
def load(work,key,p):
    parents=q.load_chain(q.check(),work,key)
    folder=work/"checkpoint-G";ingest.verified_download(*p["G"],folder)
    pub=work/"G-public";ingest.verified_download(*p["GPublic"],pub)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=pub,check=True)
    s=json.loads((pub/"summary.json").read_text())
    m=inc.read_manifest(folder,key,str(p["G"][1]),"G",g.source_ids())
    need(s["Study"]==g.STUDY and s["Run"]==str(p["G"][1]) and s["Revision"]==p["GRevision"] and
        (pub/"revision.txt").read_text().strip()==p["GRevision"] and s["AllAcceptedAnnualCampaignAccessionsPersisted"] and
        s["LogicalRecordsIncludingBars"]==p["Records"] and s["LogicalPartitionsIncludingBars"]==p["Partitions"] and
        s["LogicalManifestSHA256"]==p["Manifest"] and m["Parent"]==dict(PriorCheckpoints=parents.pins,
        LogicalManifestSHA256=parents.logical(),LogicalRecords=parents.records()) and
        m["AggregateManifestSHA256"]==s["ChangedPartitionSummary"]["ManifestSHA256"],"AG_QUOTE_G_HISTORICAL_BINDING")
    parents.add(folder,m,p["G"])
    need(parents.records()==p["Records"] and len(parents.rows)==p["Partitions"] and parents.logical()==p["Manifest"],"AG_QUOTE_FINAL_IDENTITY")
    return parents,{x["Partition"] for x in m["Partitions"]}
def quote(b,a,t):
    if t not in b or t not in a or b[t][1]>a[t][1]:return None
    return b[t][0],a[t][0],b[t][1],a[t][1]
def components(mid,entry,exit):
    long=10000*(exit[2]-entry[3])/mid;short=10000*(entry[2]-exit[3])/mid
    return [(long-short)/2,-(long+short)/2]
def features(at,prev,cur):
    mid=(cur[2]+cur[3])/2
    move=10000*(mid-(prev[2]+prev[3])/2)/mid
    spread=10000*(cur[3]-cur[2])/mid
    angle=2*math.pi*(at%DAY)/DAY
    return [1.,math.tanh(move/10),math.tanh(abs(move)/10),math.tanh(spread/10),
        (2*at-cur[0]-cur[1])/(2*AGE),math.sin(angle),math.cos(angle)]
def prepare(work):
    cp.owner_scope();p=check();key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    work.mkdir(mode=0o700,parents=True,exist_ok=False)
    parents,changed=load(work,key,p)
    symbols=q.roster(work,key)
    old=work/"prior";ingest.verified_download(*p["Prior"],old)
    subprocess.run(["sha256sum","-c","SHA256SUMS"],cwd=old,check=True)
    baseline=json.loads((old/"summary.json").read_text())["Source"]
    need(baseline["CanonicalManifest"]==q.check()["FinalManifest"],"AG_QUOTE_PRIOR_MANIFEST")
    prior={(x["Symbol"],x["Day"]):x for x in baseline["Coverage"]}
    need(len(prior)==p["Days"]*p["Symbols"],"AG_QUOTE_PRIOR_ROSTER")
    metrics=collections.Counter();coverage=[];rows=[]
    for day in q.sample_days():
        origins=list(range(day+STEP+15000,day+DAY-3600000-AGE,STEP))
        clocks=sorted({t+offset for t in origins for offset in (-STEP,0,AGE,STEP,STEP+AGE,3600000,3600000+AGE)})
        for symbol,identifier in symbols.items():
            b,bc=q.read_side(parents,key,work,identifier,"BID",day,clocks,metrics)
            a,ac=q.read_side(parents,key,work,identifier,"ASK",day,clocks,metrics)
            touched=any(core.digest(core.canon([q.domain(identifier,side),day])) in changed for side in ("BID","ASK"))
            count=collections.Counter()
            for at in origins:
                previous,current=quote(b,a,at-STEP),quote(b,a,at)
                for minutes in (15,60):
                    count["Requested"]+=1
                    if previous is None or current is None:count["FeatureUnknown"]+=1;continue
                    mid=(current[2]+current[3])/2
                    end=at+minutes*60000;entry=quote(b,a,at+AGE);exit=quote(b,a,end+AGE);y=None
                    if entry and exit and max(entry[:2])>at and max(exit[:2])>end and q.covered(bc,at,end+AGE) and q.covered(ac,at,end+AGE):
                        y=components(mid,entry,exit);count["EndpointKnown"]+=1
                        need(y[1]>=0,"AG_QUOTE_NONNEGATIVE_SPREAD_DRAG")
                    else:count["EndpointUnknown"]+=1
                    rows.append(dict(Symbol=symbol,At=at,AvailableAt=end+AGE,H=minutes,X=features(at,previous,current),Y=y))
            oldrow=prior[symbol,day]
            need(count["Requested"]==oldrow["Requested"],"AG_QUOTE_SAME_CLOCKS")
            delta={k:count[k]-oldrow.get(k,0) for k in ("FeatureUnknown","EndpointKnown","EndpointUnknown")}
            need(touched or not any(delta.values()),"AG_QUOTE_UNCHANGED_PARTITION_PARITY")
            coverage.append(dict(Symbol=symbol,Day=day,GChanged=touched,Prior=oldrow,Current=dict(count),Delta=delta))
        print("AG_QUOTE_DAY",day,flush=True)
    need(sum(x["Current"]["Requested"] for x in coverage)==p["Requested"] and
        sum(x["Prior"]["Requested"]-x["Prior"].get("FeatureUnknown",0) for x in coverage)==p["PriorFeatureKnown"] and
        sum(x["Prior"].get("EndpointKnown",0) for x in coverage)==p["PriorEndpointKnown"],"AG_QUOTE_COVERAGE_BASELINE")
    write(work/"features.json",rows)
    write(work/"coverage.json",dict(Metrics=dict(metrics),Coverage=coverage,Manifest=p["Manifest"],
        DerivedSha256=sha(work/"features.json"),OriginalPoliciesReplayed=0,SourceBrokerRequests=0))
    for stage in "ABCDEFG":shutil.rmtree(work/("checkpoint-"+stage))
class Bank:
    def __init__(self):
        self.xx=[[0.]*K for _ in range(K)];self.xy=[[0.,0.] for _ in range(K)]
        self.rows=0;self.days=0;self.latest=0
    def add(self,rows,cut):
        need(rows and all(z["Y"] is not None and z["AvailableAt"]<cut for z in rows) and
            len({z["AvailableAt"]//DAY for z in rows})==1,"AG_QUOTE_MATURE_DAY")
        w=1/len(rows)
        for z in rows:
            x=z["X"];y=z["Y"]
            for i in range(K):
                for j in range(K):self.xx[i][j]+=w*x[i]*x[j]
                for j in range(2):self.xy[i][j]+=w*x[i]*y[j]
            self.latest=max(self.latest,z["AvailableAt"])
        self.rows+=len(rows);self.days+=1
    def fit(self):
        if self.rows<24 or self.days<5:return None
        a=[[(v+(1. if i==j and i>0 else 0.)) for j,v in enumerate(row)]+self.xy[i][:] for i,row in enumerate(self.xx)]
        for i in range(K):
            pivot=max(range(i,K),key=lambda j:abs(a[j][i]));a[i],a[pivot]=a[pivot],a[i]
            d=a[i][i];need(abs(d)>1e-12,"AG_QUOTE_SOLVER");a[i]=[v/d for v in a[i]]
            for j in range(K):
                if i==j:continue
                f=a[j][i];a[j]=[v-f*u for v,u in zip(a[j],a[i])]
        return [v/self.xx[0][0] for v in self.xy[0]], [row[-2:] for row in a]
def forecast(fit,x):
    prior,coef=fit;r=[sum(x[i]*coef[i][j] for i in range(K)) for j in range(2)]
    return dict(PRIOR=prior,RIDGE=[r[0],max(0.,r[1])],ZERO_DIRECTION=[0.,prior[1]])
def evaluate(work,out):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN",
        "R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN","R3_CTRADER_CLI_PASSWORD","R3_CTRADER_OAUTH_PAIR_V1")),"AG_QUOTE_CREDENTIAL_FREE")
    c=json.loads((work/"coverage.json").read_text());need(c["Manifest"]==p["Manifest"] and c["DerivedSha256"]==sha(work/"features.json"),"AG_QUOTE_FEATURE_IDENTITY")
    rows=json.loads((work/"features.json").read_text());groups=collections.defaultdict(list)
    need(len({(z["Symbol"],z["At"],z["H"]) for z in rows})==len(rows),"AG_QUOTE_UNIQUE_ORIGIN")
    for z in rows:groups[z["Symbol"],z["H"]].append(z)
    scores=collections.defaultdict(collections.Counter);choices=collections.defaultdict(collections.Counter);population=collections.Counter()
    for (symbol,h),group in sorted(groups.items()):
        bank=Bank();known=collections.defaultdict(list)
        for z in group:
            if z["Y"] is not None:known[z["AvailableAt"]//DAY].append(z)
        days=sorted(known);k=0;byday=collections.defaultdict(list)
        for z in group:byday[z["At"]//DAY].append(z)
        for day,items in sorted(byday.items()):
            cut=day*DAY
            while k<len(days) and days[k]<day:bank.add(known[days[k]],cut);k+=1
            fit=bank.fit()
            phase="FIRST_HALF_EXPOSED" if cut<1743465600000 else "SECOND_HALF_EXPOSED"
            for z in items:
                population[h,phase,"FeatureKnown"]+=1
                if fit is None:population[h,phase,"InsufficientSupport"]+=1;continue
                need(bank.latest<cut,"AG_QUOTE_FUTURE_FIT")
                population[h,phase,"Supported"]+=1
                predictions=forecast(fit,z["X"])
                # Freeze actions before consulting the realized target.
                selection={name:(1 if v[0]>v[1] else -1 if -v[0]>v[1] else 0) for name,v in predictions.items()}
                for name,side in selection.items():
                    s=choices[h,phase,name];s["Clocks"]+=1
                    if side==0:s["Wait"]+=1
                    elif z["Y"] is None:s["UnknownSelected"]+=1
                    else:
                        net=side*z["Y"][0]-z["Y"][1];s["KnownSelected"]+=1;s["SelectedBps"]+=net;s["PositiveSelected"]+=int(net>0)
                if z["Y"] is None:population[h,phase,"UnknownSupported"]+=1;continue
                population[h,phase,"KnownSupported"]+=1
                y=z["Y"]
                for name,v in predictions.items():
                    s=scores[symbol,h,phase,day,name];s["N"]+=1
                    s["MidMseSum"]+=(v[0]-y[0])**2;s["SpreadMseSum"]+=(v[1]-y[1])**2
                    for direction in (1,-1):
                        net=direction*y[0]-y[1];estimate=direction*v[0]-v[1]
                        s["NetMseSum"]+=(estimate-net)**2;s["ZeroNetMseSum"]+=net**2
    for symbol,h,phase,day,_ in scores:
        need(len({scores[symbol,h,phase,day,name]["N"] for name in ("PRIOR","RIDGE","ZERO_DIRECTION")})==1,"AG_QUOTE_MATCHED_SUPPORT")
    daily=[dict(Symbol=k[0],H=k[1],Phase=k[2],Day=k[3],Method=k[4],**dict(v)) for k,v in sorted(scores.items())]
    totals=collections.defaultdict(collections.Counter)
    for (symbol,h,phase,day,name),v in scores.items():totals[h,phase,name].update(v)
    out.mkdir(parents=True,exist_ok=False)
    write(out/"summary.json",dict(Study=STUDY,Source=c,Population=[dict(H=k[0],Phase=k[1],Status=k[2],Count=v) for k,v in sorted(population.items())],
        Scores=[dict(H=k[0],Phase=k[1],Method=k[2],N=v["N"],MidMse=v["MidMseSum"]/v["N"],SpreadMse=v["SpreadMseSum"]/v["N"],
            NetMse=v["NetMseSum"]/(2*v["N"]),ZeroNetMse=v["ZeroNetMseSum"]/(2*v["N"])) for k,v in sorted(totals.items())],
        Choices=[dict(H=k[0],Phase=k[1],Method=k[2],**dict(v)) for k,v in sorted(choices.items())],
        NewModel="DIRECT_MID_AND_SPREAD_DRAG_RIDGE",SameSupport=True,WholeMatureDayPrefix=True,PriorPoliciesReplayed=0,
        QuoteEndpointOnly=True,FullEurNetCertified=False,PortfolioEvaluated=False,PathRiskCertified=False,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,IndependentConfirmation=False))
    write(out/"daily.json",daily)
    print("AG_QUOTE_POPULATION",dict((str(k),v) for k,v in population.items()),flush=True)
def literal():
    check()
    need(components(100,(0,0,99,101),(0,0,101,103))==[200.,200.],"AG_QUOTE_MONEY_DECOMPOSITION")
    bank=Bank()
    for day in range(1,7):
        bank.add([dict(X=[1.,i%2,0.,0.,0.,0.,0.],Y=[float(i%2)*2,1.],AvailableAt=day*DAY+100+i) for i in range(6)],(day+1)*DAY)
        if day<5:need(bank.fit() is None,"AG_QUOTE_INSUFFICIENT")
    f=bank.fit();need(f is not None and forecast(f,[1.,1.,0.,0.,0.,0.,0.])["RIDGE"][0]>forecast(f,[1.,0.,0.,0.,0.,0.,0.])["RIDGE"][0],"AG_QUOTE_RIDGE_ORACLE")
    print("AG_QUOTE_LITERAL_SUCCESS")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);a.add_argument("--out",type=Path);v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="prepare":prepare(v.work)
    else:evaluate(v.work,v.out)
