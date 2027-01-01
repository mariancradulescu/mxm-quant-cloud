"""R2 — analiza și verdictul preînregistrat (prereg e4db66ff, A1, A2).
Scris înainte de orice rezultat de ablație. Numai numpy și biblioteca standard.
"""
import argparse, glob, hashlib, json, math, os
import numpy as np

SEED=20261231
PRIMARY=['KEEP','R1-ELIM','R1-REPL','R2-ELIM','R2-REPL','R3-ELIM','R3-REPL','R4-ELIM','R4-REPL','R5-ELIM','R5-REPL','MM','ALL-ELIM']
OAT=[a for a in PRIMARY if a not in ('KEEP','MM','ALL-ELIM')]
LOO=[f'LOO-R{k}' for k in range(1,6)]
HN=('D1','MIX'); LOTS=(1,0.1,0.01); IC_EVAL=(0.04,0.06,0.08)
IC_TAU=(0.04,0.06,0.08,0.10,0.15,0.20,0.25)
IC_FRONT=(0.02,0.03,0.04,0.05,0.06,0.08,0.10,0.12,0.15,0.20,0.25,0.30)
CELLS=[(h,l,ic) for h in HN for l in LOTS for ic in IC_EVAL]
HARD21_MIN=0.50
LK_MAX=0.10

def norm(x):
    return f'{x:.2f}'

def key(arm,scn,h,lot,ic,n,weeks=47):
    return (arm,scn,h,float(lot),float(ic),int(n),int(weeks))

def path_name(p):
    # Identic cu ablate.key și cu numele npz.
    k=p.get('key') or '|'.join(str(p[c]) for c in ('arm','scn','hn','lot','ic','n','weeks'))
    return hashlib.sha256(k.encode()).hexdigest()[:20]+'.npz'

def wilson(k,n,z=1.959963984540054):
    if n<=0: return [0.0,1.0]
    p=k/n; d=1+z*z/n
    c=(p+z*z/(2*n))/d
    hw=z*math.sqrt(p*(1-p)/n+z*z/(4*n*n))/d
    return [max(0.0,c-hw),min(1.0,c+hw)]

def two_sided(z):
    return math.erfc(abs(float(z))/math.sqrt(2.0))

class Data:
    def __init__(self,run):
        self.run=run; self.x={}
        for ph in ('L0',1,2,3,4,5,6):
            f=os.path.join(run,'PL0.jsonl' if ph=='L0' else f'P{ph}.jsonl')
            if not os.path.exists(f): continue
            with open(f,encoding='utf-8') as fh:
                for line in fh:
                    if line.strip(): self.add(json.loads(line))

    def add(self,r,arrays=None):
        k=key(r['arm'],r['scn'],r['hn'],r['lot'],r['ic'],r['n'],r.get('weeks',47))
        if k in self.x:
            raise ValueError(f'punct duplicat: {k}')
        self.x[k]=dict(r)
        if arrays is not None: self.x[k]['_arrays']=arrays

    def get(self,arm,scn,cell,n,weeks=47):
        h,l,ic=cell
        return self.x.get(key(arm,scn,h,l,ic,n,weeks))

    def best(self,arm,scn,cell,weeks=47):
        a=self.get(arm,scn,cell,4000,weeks)
        return a if a is not None else self.get(arm,scn,cell,1000,weeks)

    def arrays(self,r):
        if r is None: raise KeyError('punct lipsă')
        if '_arrays' in r: return r['_arrays']
        n=int(r['n'])
        if r.get('trivial'):
            cell=(r['hn'],r['lot'],r['ic'])
            p=self.get(r['arm'],'PROXY',cell,n,47)
            if p is None:
                # PROXY corespunzător poate avea alt număr de căi.
                p=self.best(r['arm'],'PROXY',cell,47)
            if p is not None and not p.get('trivial'):
                pa=self.arrays(p)
                def tile(a): return np.resize(a,n)
                ev=tile(pa['ev']); rj=tile(pa['rj'])
            else:
                ev=np.zeros(n); rj=np.zeros(n)
            z=np.zeros(n)
            a=dict(dd=z.copy(),net=z.copy(),ev=ev,rj=rj,blk_t=np.zeros(n),h21=z.copy(),gross=z.copy(),cost=z.copy())
        else:
            f=os.path.join(self.run,'paths',path_name(r))
            with np.load(f,allow_pickle=False) as z:
                a={k:np.asarray(z[k]) for k in ('dd','net','ev','rj','blk_t','h21','gross','cost')}
        for k,v in a.items():
            if len(v)!=n: raise ValueError(f'{k}: {len(v)} căi, așteptat {n}')
        r['_arrays']=a
        return a

def blocked(a): return (np.asarray(a['blk_t'])>=0).astype(float)

def feasible(r):
    return bool(r is not None and not r.get('trivial') and
                r['hard21']>=HARD21_MIN and r['block']<=LK_MAX and r['net_mean']>0)

def bh(ps,q,m=None):
    """Benjamini-Hochberg; valorile lipsă intră ca p=1, iar m rămâne fix."""
    m=len(ps) if m is None else int(m)
    if m<len(ps): raise ValueError('m mai mic decât numărul testelor')
    p=[1.0 if x is None else float(x) for x in ps]
    order=sorted(range(len(p)),key=lambda i:(p[i],i))
    adj=[1.0]*len(p); running=1.0
    for rank in range(len(order),0,-1):
        i=order[rank-1]
        running=min(running,p[i]*m/rank)
        adj[i]=min(1.0,running)
    return [dict(p=p[i],q=adj[i],reject=bool(ps[i] is not None and adj[i]<=q)) for i in range(len(p))]

def cmh(tables):
    """CMH stratificat. Fiecare tabel: (evenimente A, n A, evenimente B, n B)."""
    num=0.0; var=0.0; num_or=0.0; den_or=0.0
    for a,n1,b,n2 in tables:
        a=float(a); b=float(b); n1=float(n1); n2=float(n2); N=n1+n2
        if n1<=0 or n2<=0 or N<=1: continue
        m1=a+b
        num += a-n1*m1/N
        var += n1*n2*m1*(N-m1)/(N*N*(N-1))
        num_or += a*(n2-b)/N
        den_or += (n1-a)*b/N
    z=num/math.sqrt(var) if var>0 else 0.0
    return dict(test='CMH',z=z,statistic=z*z,p=two_sided(z) if var>0 else 1.0,
                odds_ratio=(num_or/den_or if den_or>0 else None))

def midrank(x):
    x=np.asarray(x,float)
    vals,inv,counts=np.unique(x,return_inverse=True,return_counts=True)
    ends=np.cumsum(counts)
    avg=ends-(counts-1)/2.0
    ranks=avg[inv]
    return ranks,counts

def van_elteren(strata):
    """Wilcoxon stratificat van Elteren, greutăți 1/(N+1), corecție pentru egalități."""
    num=0.0; var=0.0
    for x,y in strata:
        x=np.asarray(x,float); y=np.asarray(y,float)
        n1=len(x); n2=len(y); N=n1+n2
        if n1==0 or n2==0 or N<=1: continue
        ranks,counts=midrank(np.concatenate([x,y]))
        w=1.0/(N+1)
        v=n1*n2/12.0*((N+1)-float(np.sum(counts.astype(float)**3-counts))/(N*(N-1)))
        num += w*(float(ranks[:n1].sum())-n1*(N+1)/2.0)
        var += w*w*max(v,0.0)
    z=num/math.sqrt(var) if var>0 else 0.0
    return dict(test='van Elteren',z=z,p=two_sided(z) if var>0 else 1.0)

def cell_opp(rj,ev):
    rj=np.asarray(rj,float); ev=np.asarray(ev,float)
    return np.divide(rj,ev,out=np.zeros(np.broadcast_shapes(rj.shape,ev.shape)),where=ev>0)

def bootstrap(d,arm='MM',cells=None,B=2000,seed=SEED,n_paths=4000):
    cells=CELLS if cells is None else cells
    data=[]
    for c in cells:
        k=d.get('KEEP','PROXY',c,n_paths); a=d.get(arm,'PROXY',c,n_paths)
        if k is None or a is None: raise ValueError(f'lipsă {n_paths} căi pentru {arm}, {c}')
        x=d.arrays(k); y=d.arrays(a)
        if len(x['blk_t'])!=len(y['blk_t']): raise ValueError('căi neîmperecheate')
        data.append(np.vstack([blocked(x),blocked(y),
                               np.asarray(x['rj'],float),np.asarray(x['ev'],float),
                               np.asarray(y['rj'],float),np.asarray(y['ev'],float)]))
    selected=np.array([v[0].mean()>=0.05 for v in data],bool)

    def calc(sums,ns):
        # sums: listă per celulă, fiecare (..., 6)
        lk_k=np.sum([s[...,0]/n for s,n,sel in zip(sums,ns,selected) if sel],axis=0)
        lk_a=np.sum([s[...,1]/n for s,n,sel in zip(sums,ns,selected) if sel],axis=0)
        ok=np.sum([cell_opp(s[...,2],s[...,3]) for s in sums],axis=0)
        oa=np.sum([cell_opp(s[...,4],s[...,5]) for s in sums],axis=0)
        with np.errstate(divide='ignore',invalid='ignore'):
            e1=np.where(np.asarray(lk_k)>0,(np.asarray(lk_k)-np.asarray(lk_a))/np.asarray(lk_k),np.nan) if selected.any() else np.full(np.shape(ok),np.nan)
            e2=np.where(np.asarray(ok)>0,(np.asarray(ok)-np.asarray(oa))/np.asarray(ok),np.nan)
        return np.asarray(e1),np.asarray(e2)

    ns=[v.shape[1] for v in data]
    point=calc([v.sum(1) for v in data],ns)
    rng=np.random.default_rng(seed)
    boots=np.empty((B,2),float)
    batch=25
    for start in range(0,B,batch):
        size=min(batch,B-start)
        sums=[]
        for v in data:
            n=v.shape[1]
            acc=np.empty((size,6),float)
            for b in range(size):
                # Multiplicități multinomiale = reeșantionare uniformă cu înlocuire, aceeași pentru ambele brațe.
                idx=rng.integers(0,n,n)
                acc[b]=v[:,idx].sum(axis=1)
            sums.append(acc)
        e1,e2=calc(sums,ns)
        boots[start:start+size,0]=e1
        boots[start:start+size,1]=e2
    out=dict(arm=arm,B=B,seed=seed,n_paths=n_paths,cells=[list(c) for c in cells],
             e1_cells=[list(c) for c,s in zip(cells,selected) if s],
             e1_defined=bool(selected.any()))
    for j,name in enumerate(('E1','E2')):
        vals=boots[:,j]; vals=vals[np.isfinite(vals)]
        ci=[float(np.quantile(vals,.025)),float(np.quantile(vals,.975))] if len(vals) else None
        pv=float(point[j])
        out[name]=dict(value=pv if np.isfinite(pv) else None,ci95=ci,bootstrap_defined=int(len(vals)))
    return out

def tau_point(d,arm,cell,weeks=52,scn='STRESS'):
    scan=d.get(arm,scn,cell,1000,weeks)
    conf=d.get(arm,scn,cell,4000,weeks)
    if scan is None and conf is None:
        return dict(status='MISSING',admitted=False)
    def bounds(r):
        k=int(r['k30']); n=int(r['n'])
        return wilson(k,n)
    if conf is not None:
        lo,hi=bounds(conf)
        status='ADMIS' if hi<=.01 else ('NEDECIS' if lo<=.01<=hi else 'VIOLAT')
        return dict(status=status,admitted=status=='ADMIS',n=4000,p=conf['k30']/conf['n'],ci95=[lo,hi],
                    hard21=float(0.0 if conf.get('trivial') else conf['hard21']))
    lo,hi=bounds(scan)
    status='ADMIS' if hi<=.01 else ('NEDECIS' if lo<=.01<=hi else 'VIOLAT')
    return dict(status=status,admitted=status=='ADMIS',n=1000,p=scan['k30']/scan['n'],ci95=[lo,hi],
                hard21=float(0.0 if scan.get('trivial') else scan['hard21']))

def hard(r):
    if r is None: return None
    return 0.0 if r.get('trivial') else float(r['hard21'])

def hard21_report(d):
    out={}
    for arm in PRIMARY+LOO:
        points=[]
        for k,r in d.x.items():
            if r['arm']!=arm: continue
            points.append(dict(scn=r['scn'],hn=r['hn'],lot=r['lot'],ic=r['ic'],n=r['n'],weeks=r.get('weeks',47),
                hard21=hard(r),minwk_med=None if r.get('trivial') else r.get('minwk_med'),
                cyc_med=None if r.get('trivial') else r.get('cyc_med')))
        if not points: continue
        ev=[]
        for c in CELLS:
            r=d.best(arm,'PROXY',c,47)
            ev.append(dict(cell=list(c),n=None if r is None else r['n'],hard21=hard(r)))
        strata={}
        for name,pred in (('x1',lambda c:c[1]==1),('micro',lambda c:c[1]!=1)):
            vals=[e['hard21'] for e in ev if pred(e['cell']) and e['hard21'] is not None]
            strata[name]=dict(mean=float(np.mean(vals)) if vals else None,cells=len(vals),
                              status=None if name=='x1' else 'PENDING_BROKER_COLLECTION (D19/D21)')
        vals=[e['hard21'] for e in ev if e['hard21'] is not None]
        out[arm]=dict(evaluation=ev,evaluation_mean=float(np.mean(vals)) if vals else None,
                      evaluation_min=float(min(vals)) if vals else None,strata=strata,
                      points=points,points_passing=sum(p['hard21']>=HARD21_MIN for p in points))
    return out

def hard21_gate(d,arm,cells=None):
    cells=CELLS if cells is None else cells
    rows=[]
    for c in cells:
        r=d.best(arm,'PROXY',c,47); k=d.best('KEEP','PROXY',c,47)
        h=hard(r); kh=hard(k)
        rows.append(dict(cell=list(c),scn='PROXY',weeks=47,hard21=h,keep=kh,
                         noninferior=bool(h is not None and kh is not None and h+1e-15>=kh),
                         absolute_feasible=bool(h is not None and h>=HARD21_MIN)))
    complete=all(r['hard21'] is not None and r['keep'] is not None for r in rows)
    mean_own=float(np.mean([r['hard21'] for r in rows])) if complete else None
    mean_keep=float(np.mean([r['keep'] for r in rows])) if complete else None
    noninferior=bool(complete and all(r['noninferior'] for r in rows))
    absolute=bool(complete and mean_own>=HARD21_MIN)
    return dict(passed=bool(noninferior and absolute),threshold=HARD21_MIN,
                mean=mean_own,keep_mean=mean_keep,absolute_passed=absolute,
                noninferior_to_keep=noninferior,
                failed=[r for r in rows if not r['noninferior']],points=rows)

def admissibility(d,arm):
    grid=[(h,l,ic) for h in HN for l in LOTS for ic in IC_TAU]
    if arm in ('KEEP','MM'):
        pts=[dict(cell=list(c),**tau_point(d,arm,c,52)) for c in grid]
    else:
        pts=[dict(cell=list(c),**tau_point(d,arm,c,47)) for c in CELLS]
    tau=all(p['admitted'] for p in pts)
    ev18=[tau_point(d,arm,c,52 if arm in ('KEEP','MM') else 47) for c in CELLS]
    tau18=all(p['admitted'] for p in ev18)
    hg=hard21_gate(d,arm)
    return dict(tau_admitted=tau,tau_evaluation_admitted=tau18,
                hard21=hg,admitted_evaluation=bool(tau18 and hg['passed']),
                admitted=bool(tau and hg['passed']),points=pts)

def classify(e1,e2,admitted):
    if not admitted: return 'NETESTABIL'
    endpoints=[e2] if e1['value'] is None else [e1,e2]
    if any(e['ci95'] is None for e in endpoints): return 'MIXT'
    if all(e['ci95'][0]>0.50 for e in endpoints): return 'CONFIRMAT'
    if all(e['ci95'][1]<0.50 for e in endpoints): return 'RESPINS'
    return 'MIXT'

def paired(d,arm,ref,c,scn='PROXY'):
    for n in (4000,1000):
        a=d.get(arm,scn,c,n,47); b=d.get(ref,scn,c,n,47)
        if a is not None and b is not None:
            return d.arrays(a),d.arrays(b),n
    return None

METRICS=('LK_abs','LK_opp','HARD21','NET','DD30_STRESS')

def compare(d,arm,ref='KEEP'):
    tests=[]
    for metric in METRICS:
        scn='STRESS' if metric=='DD30_STRESS' else 'PROXY'
        pairs=[]
        for c in CELLS:
            p=paired(d,arm,ref,c,scn)
            if p is None:
                pairs=None; break
            pairs.append(p)
        if pairs is None:
            tests.append(dict(arm=arm,reference=ref,metric=metric,p=None,status='MISSING'))
            continue
        def metric_array(a):
            if metric=='LK_abs': return blocked(a)
            if metric=='LK_opp':
                ev=np.asarray(a['ev'],float)
                return np.divide(np.asarray(a['rj'],float),ev,out=np.zeros(len(ev)),where=ev>0)
            if metric=='HARD21': return np.asarray(a['h21'],float)
            if metric=='NET': return np.asarray(a['net'],float)
            return (np.asarray(a['dd'])>=.30-1e-12).astype(float)
        arr=[(metric_array(a),metric_array(b)) for a,b,_ in pairs]
        if metric in ('LK_abs','HARD21','DD30_STRESS'):
            res=cmh([(x.sum(),len(x),y.sum(),len(y)) for x,y in arr])
        else:
            res=van_elteren(arr)
        delta=float(np.mean([x.mean()-y.mean() for x,y in arr]))
        tests.append(dict(arm=arm,reference=ref,metric=metric,delta=delta,status='OK',**res))
    return tests

def family(d,arms,ref,q,m):
    tests=[]
    for a in arms: tests.extend(compare(d,a,ref))
    adj=bh([t['p'] for t in tests],q,m=m)
    for t,b in zip(tests,adj):
        t.update(q_value=b['q'],significant=b['reject'])
    return dict(m=m,q=q,tests=tests)

def frontier(d,arm):
    out=[]
    for h in HN:
      for l in LOTS:
       for tau in (False,True):
        feas=[]; confirmed=[]
        rows=[]
        for ic in IC_FRONT:
            c=(h,l,ic)
            r=d.best(arm,'PROXY',c,47)
            ok=feasible(r)
            st=None
            if tau:
                st=tau_point(d,arm,c,47,'STRESS')
                ok=ok and st['admitted']
            if ok: feas.append(ic)
            rows.append(dict(ic=ic,feasible=bool(ok),n=None if r is None else r['n']))
        lo=min(feas) if feas else None; hi=max(feas) if feas else None
        for ic in sorted(set(x for x in (lo,hi) if x is not None)):
            c=(h,l,ic)
            r=d.get(arm,'PROXY',c,4000,47)
            ok=feasible(r)
            if tau:
                s=d.get(arm,'STRESS',c,4000,47)
                ok=ok and s is not None and wilson(int(s['k30']),int(s['n']))[1]<=.01
            confirmed.append(dict(ic=ic,confirmed_4000=bool(ok),available=r is not None))
        out.append(dict(hn=h,lot=l,kind='tau' if tau else 'proxy',ic_min=lo,ic_max=hi,
                        confirmations=confirmed,grid=rows,
                        microlot_status='PENDING_BROKER_COLLECTION (D19/D21)' if l!=1 else None))
    return out

def lockout_point(d,r):
    if r.get('trivial'):
        p=d.best(r['arm'],'PROXY',(r['hn'],r['lot'],r['ic']),47)
        if p is None or p.get('trivial'): return None
        z=lockout_point(d,p)
        if z is not None:
            z=dict(z); z['derived_from_proxy']=True
        return z
    rr=r['r2']; dec=rr['rej_decomp']; b=rr['blk_class']
    rej=float(dec['rejects']); nb=float(sum(b.values()))
    div=lambda x,y: float(x)/y if y else None
    return dict(arm=r['arm'],scn=r['scn'],hn=r['hn'],lot=r['lot'],ic=r['ic'],n=r['n'],weeks=r.get('weeks',47),
        lk_abs=r['block'],lk_opp=rr['lk_opp_pooled'],lk_time=rr['lk_time_mean'],hard21=r['hard21'],
        reject_gran=div(dec['gran_only'],rej),reject_rules=div(dec['rules_only'],rej),
        reject_interaction=div(dec['gran_and_rules'],rej),reject_other=div(dec['other'],rej),
        reject_counts=dec,block_counts=b,
        block_gran=div(b['gran'],nb),block_rules=div(b['rules'],nb),block_mixed=div(b['mixed'],nb),
        gross_med=r.get('gross_med'),cost_med=r.get('cost_med'),cost_components_mean=r.get('comp_mean'),
        net_med=r.get('net_med'),net_mean=r.get('net_mean'),
        equity_final_med=None if r.get('net_med') is None else 300.0+r['net_med'],
        dd_med=r.get('maxdd_med'),dd_p99=r.get('maxdd_p99'),p_dd30=r.get('p30'),
        cycles_per_week_med=r.get('cyc_med'),minwk_med=r.get('minwk_med'))

def lockout(d):
    # Un singur punct per configurație: 4000 de căi dacă există.
    chosen={}
    for r in d.x.values():
        k=(r['arm'],r['scn'],r['hn'],float(r['lot']),float(r['ic']),int(r.get('weeks',47)))
        if k not in chosen or r['n']>chosen[k]['n']: chosen[k]=r
    points=[z for r in chosen.values() if (z:=lockout_point(d,r)) is not None]
    summary={}
    for arm in PRIMARY+LOO:
        ps=[p for p in points if p['arm']==arm and p['scn']=='PROXY' and p['weeks']==47
            and float(p['ic']) in IC_EVAL]
        if not ps: continue
        rc={k:sum(float(p['reject_counts'][k]) for p in ps) for k in ('gran_only','rules_only','gran_and_rules','other','rejects')}
        bc={k:sum(float(p['block_counts'][k]) for p in ps) for k in ('gran','rules','mixed')}
        nr=rc['rejects']; nb=sum(bc.values())
        summary[arm]=dict(cells=len(ps),rejection_counts=rc,block_counts=bc,
            rejection_shares={k:(rc[k]/nr if nr else None) for k in ('gran_only','rules_only','gran_and_rules','other')},
            block_shares={k:(bc[k]/nb if nb else None) for k in bc},
            hard21_mean=float(np.mean([p['hard21'] for p in ps])),
            lk_abs_mean=float(np.mean([p['lk_abs'] for p in ps])))
    return dict(summary=summary,points=points)

def require_complete(d, include_p6=False):
    missing=[]
    for arm in BASE_FOR_CHECK:
        for scn in ('PROXY','STRESS'):
            for c in CELLS:
                if d.get(arm,scn,c,4000,47) is None: missing.append(str(key(arm,scn,*c,4000,47)))
    for arm in ('KEEP','MM'):
        for h in HN:
          for l in LOTS:
            for ic in IC_TAU:
                c=(h,l,ic)
                if d.best(arm,'STRESS',c,52) is None: missing.append(str(key(arm,'STRESS',*c,1000,52)))
    for arm in OAT:
        for scn in ('PROXY','STRESS'):
          for c in CELLS:
            if d.best(arm,scn,c,47) is None: missing.append(str(key(arm,scn,*c,1000,47)))
    if missing:
        raise ValueError(f'verdict interzis: {len(missing)} puncte lipsă; primul: {missing[0]}')

BASE_FOR_CHECK=['KEEP','MM','ALL-ELIM']

def analyze(d,B=2000):
    marker=os.path.join(d.run,'P0-P5.complete')
    if not os.path.exists(marker):
        raise ValueError('niciun verdict înainte de terminarea P0–P5')
    require_complete(d)
    adm={a:admissibility(d,a) for a in PRIMARY}
    main=bootstrap(d,'MM',B=B)
    verdict=classify(main['E1'],main['E2'],adm['MM']['admitted_evaluation'])
    alternative=bootstrap(d,'ALL-ELIM',B=B)
    strata={}
    for name,cells in (('x1',[c for c in CELLS if c[1]==1]),('micro',[c for c in CELLS if c[1]!=1])):
        s=bootstrap(d,'MM',cells=cells,B=B)
        st=all(tau_point(d,'MM',c,52)['admitted'] for c in cells)
        sh=hard21_gate(d,'MM',cells)
        s['hard21']=sh
        s['verdict']=classify(s['E1'],s['E2'],bool(st and sh['passed']))
        strata[name]=s
    elim_descriptive={}
    for k in range(1,6):
        arm=f'R{k}-ELIM'
        n=4000 if all(d.get(arm,'PROXY',c,4000) is not None and d.get('KEEP','PROXY',c,4000) is not None for c in CELLS) else 1000
        elim_descriptive[arm]=bootstrap(d,arm,B=B,n_paths=n)
    f3=family(d,OAT,'KEEP',.05,50)
    classifications={}
    for k in range(1,6):
        arm=f'R{k}-ELIM'
        ts=[t for t in f3['tests'] if t['arm']==arm and t.get('significant')]
        benefit=any((t['metric'] in ('LK_abs','LK_opp') and t['delta']<0) or
                    (t['metric'] in ('HARD21','NET') and t['delta']>0) for t in ts)
        ok=adm[arm]['tau_evaluation_admitted']
        classifications[f'R{k}']=dict(classification='cost fără beneficiu OWNER' if benefit and ok else
                                      ('protecție necesară' if not ok else 'neutră'),
                                      benefit=benefit,admitted=ok)
    out=dict(status='FINAL_PRIMARY',economic='UNDEMONSTRATED',data='PROXY/sintetic',
             H_R2=dict(verdict=verdict,conditional_on_microlots=strata['x1']['verdict']!=strata['micro']['verdict'],
                       main=main,strata=strata,all_elim=alternative,elim_descriptive=elim_descriptive),
             admissibility=adm,hard21=hard21_report(d),F3=f3,rule_classification=classifications,
             lockout=lockout(d),frontier={a:frontier(d,a) for a in PRIMARY},
             configurations=[dict(key=r.get('key'),arm=r['arm'],scn=r['scn'],hn=r['hn'],lot=r['lot'],ic=r['ic'],
                                 n=r['n'],weeks=r.get('weeks',47),trivial=bool(r.get('trivial')),reason=r.get('reason'),
                                 hard21=hard(r),p30=r.get('p30'),ci30=r.get('ci30')) for r in d.x.values()],
            tail_inconsistencies=tail_inconsistencies(d),
            microlots='PENDING_BROKER_COLLECTION (D19/D21)',
             authority='Mxm.Core (C#); Python auxiliar; fără KILL')
    if os.path.exists(os.path.join(d.run,'P6.complete')):
        out['F4']=family(d,LOO,'MM',.10,25)
        out['status']='FINAL_WITH_SECONDARY'
    return out

def tail_inconsistencies(d):
    out=[]
    for k,r in d.x.items():
        if r['scn']!='TAIL': continue
        c=(r['hn'],r['lot'],r['ic'])
        tp=tau_point(d,r['arm'],c,r.get('weeks',47),'TAIL')
        if tp['status']=='VIOLAT':
            for weeks in (47,52):
                sp=tau_point(d,r['arm'],c,weeks,'STRESS')
                if sp['admitted']:
                    out.append(dict(arm=r['arm'],cell=list(c),tail=tp,stress=sp,stress_weeks=weeks))
                    break
    return out

def save(path,obj):
    os.makedirs(os.path.dirname(os.path.abspath(path)),exist_ok=True)
    tmp=path+f'.tmp.{os.getpid()}'
    with open(tmp,'w',encoding='utf-8') as f:
        json.dump(obj,f,ensure_ascii=False,indent=2,allow_nan=False)
        f.flush(); os.fsync(f.fileno())
    os.replace(tmp,path)

def main():
    ap=argparse.ArgumentParser()
    ap.add_argument('--run',default='/workspace/mxm-work/r2-risk/run')
    ap.add_argument('--out',required=True)
    ap.add_argument('--interim-lockout',action='store_true')
    args=ap.parse_args()
    d=Data(args.run)
    if args.interim_lockout:
        obj=dict(status='INTERIM',economic='UNDEMONSTRATED',lockout=lockout(d),hard21=hard21_report(d))
    else:
        obj=analyze(d)
    save(args.out,obj)

if __name__=='__main__':
    main()
