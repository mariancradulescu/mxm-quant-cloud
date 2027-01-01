"""R2 (MQR-88) ablation runner — checkpointed per point, resumable, preemptible (R1 has priority).
Prereg: team/quant-r2-minimal-risk-mechanism-prereg.md (e4db66ff…) + A1 (3a38e07c…).
- Each finished point: per-path arrays -> run/paths/<key>.npz, then ONE JSONL line in run/<phase>.jsonl (the line is the commit marker).
- Restart skips every key already in the JSONL. Seeds deterministic (20261231) => interrupted+resumed == uninterrupted.
- Before EVERY point: stop cleanly if /workspace/mxm-work/OWNER_SUSPEND.lock or r2-risk/PAUSE exists;
  wait while a dotnet build/test or an R1 job (pattern in r2-risk/R1_JOB_PATTERN, default 'r1-signal') is running.
- Usage: python3 ablate.py --dry-run | python3 ablate.py P1 [P2 ...]   (P5 is derived from P1-P4 results; P6 = secondary LOO)
NO arm is run without explicit DIRECTOR confirmation (run by the operator, not automatically)."""
import sys, os, json, math, time, hashlib, subprocess
import numpy as np
sys.path.insert(0,'/workspace/mxm-work/r2-risk/code')
import r2_model as R
ROOT='/workspace/mxm-work/r2-risk'; RUN=ROOT+'/run'; PTH=RUN+'/paths'; os.makedirs(PTH,exist_ok=True)
LOCK='/workspace/mxm-work/OWNER_SUSPEND.lock'; PAUSE=ROOT+'/PAUSE'
AGG='/workspace/mxm-work/r0-feasibility/v2/aggregates_proxy_central2.json'; SEED=20261231
HS={'D1':('D1',),'MIX':('D1','H8','H4')}
SCN={'PROXY':dict(xi_add=0.0,freq_mult=1.0,corr=0.0),'TAIL':dict(xi_add=0.25,freq_mult=1.0,corr=0.0),'STRESS':dict(xi_add=0.25,freq_mult=2.0,corr=0.5)}
LOTS=(1,0.1,0.01); HN=('D1','MIX')
IC_FRONT=(0.02,0.03,0.04,0.05,0.06,0.08,0.10,0.12,0.15,0.20,0.25,0.30); IC_TAU=(0.04,0.06,0.08,0.10,0.15,0.20,0.25); IC_EVAL=(0.04,0.06,0.08)
PRIMARY=['KEEP','R1-ELIM','R1-REPL','R2-ELIM','R2-REPL','R3-ELIM','R3-REPL','R4-ELIM','R4-REPL','R5-ELIM','R5-REPL','MM','ALL-ELIM']
OAT=[a for a in PRIMARY if a not in ('KEEP','MM','ALL-ELIM')]; BASE3=['KEEP','MM','ALL-ELIM']
LOO={'LOO-R%d'%k:dict(r1='repl',r2='repl',r3='repl',r4='repl',r5='repl',**{'r%d'%k:'keep'}) for k in range(1,6)}
for k,v in LOO.items(): R.ARMS[k]=v
def P(ph,arm,scn,hn,lot,ic,n,weeks=47): return dict(phase=ph,arm=arm,scn=scn,hn=hn,lot=lot,ic=ic,n=n,weeks=weeks)
def plan(ph):
    o=[]
    if ph=='P1':
        for a in BASE3:
            for s in ('PROXY','STRESS'):
                for h in HN:
                    for l in LOTS:
                        for ic in IC_EVAL: o.append(P(ph,a,s,h,l,ic,1000)); o.append(P(ph,a,s,h,l,ic,4000))
    elif ph=='P2':
        for a in OAT:
            for s in ('PROXY','STRESS'):
                for h in HN:
                    for l in LOTS:
                        for ic in IC_EVAL: o.append(P(ph,a,s,h,l,ic,1000))
    elif ph=='P3':
        for a in PRIMARY:
            for h in HN:
                for l in LOTS:
                    for ic in IC_FRONT:
                        if ic not in IC_EVAL: o.append(P(ph,a,'PROXY',h,l,ic,1000))
                    for ic in sorted(set(IC_TAU)|set(IC_FRONT)):
                        if ic not in IC_EVAL: o.append(P(ph,a,'STRESS',h,l,ic,1000))
    elif ph=='P4':
        for a in BASE3:
            for h in HN:
                for l in LOTS:
                    for ic in IC_TAU: o.append(P(ph,a,'TAIL',h,l,ic,1000))
        for a in ('KEEP','MM'):
            for h in HN:
                for l in LOTS:
                    for ic in IC_TAU: o.append(P(ph,a,'STRESS',h,l,ic,1000,weeks=52))
    elif ph=='P5': o=plan_p5()
    elif ph=='P6':
        for a in LOO:
            for s in ('PROXY','STRESS'):
                for h in HN:
                    for l in LOTS:
                        for ic in IC_EVAL: o.append(P(ph,a,s,h,l,ic,1000))
    return o
def key(p): return '|'.join(str(p[k]) for k in ('arm','scn','hn','lot','ic','n','weeks'))
def wilson(k,n,z=1.959963984540054):
    if n==0: return (0.0,1.0)
    q=k/n; d=1+z*z/n; c=(q+z*z/(2*n))/d; h=z*math.sqrt(q*(1-q)/n+z*z/(4*n*n))/d
    return (max(0.0,c-h),min(1.0,c+h))
def load(ph):
    f=RUN+'/%s.jsonl'%ph; d={}
    if os.path.exists(f):
        for l in open(f):
            l=l.strip()
            if l: x=json.loads(l); d[x['key']]=x
    return d
def plan_p5():
    """4000-path confirmations, derived ONLY from finished P1-P4 points (prereg §7): tau points whose Wilson CI contains 0.01;
    IC_min (PROXY-feasible: hard21>=0.5 & net_med>0 & block<0.5 — prereg §10 definition applies at report time) and the grid point below it."""
    done={}
    for ph in ('P1','P2','P3','P4'): done.update(load(ph))
    o=[]; seen=set()
    for x in done.values():
        if x['n']!=1000 or x.get('trivial'): continue
        if x['scn'] in ('STRESS','TAIL') and x['ci30'][0]<=0.01<=x['ci30'][1]:
            p=P('P5',x['arm'],x['scn'],x['hn'],x['lot'],x['ic'],4000,x['weeks'])
            if key(p) not in seen: seen.add(key(p)); o.append(p)
    return o
def blocked():
    if os.path.exists(LOCK): return 'OWNER_SUSPEND.lock'
    if os.path.exists(PAUSE): return 'PAUSE'
    return None
def busy():
    pat=open(ROOT+'/R1_JOB_PATTERN').read().strip() if os.path.exists(ROOT+'/R1_JOB_PATTERN') else 'r1-signal'
    for pt in ('dotnet build','dotnet test( |$)',pat):
        if subprocess.run(['pgrep','-f',pt],capture_output=True).returncode==0: return pt
    return None
_M={}
def getM(s):
    if s not in _M:
        M=R.Model(AGG); sc=SCN[s]
        for c in M.CELLS:
            if c['gp'] is None: continue
            g=dict(c['gp']); g['xi']=g['xi']+sc['xi_add']; g['z']=min(1.0,g['z']*sc['freq_mult']); c['gp']=g
        _M[s]=M
    return _M[s]
def proxy_admits(p,done_all):
    q=dict(p,scn='PROXY',weeks=47); x=done_all.get(key(q))
    return None if x is None else x['admits']
def run_point(p,done_all):
    if p['scn']!='PROXY':
        a=proxy_admits(p,done_all)
        if a==0: return dict(trivial=True,reason='TRIVIAL_NO_TRADE (PROXY point 0 admits on all paths)',p30=0.0,ci30=list(wilson(0,p['n'])),k30=0,admits=0)
    R.GAPCORR=SCN[p['scn']]['corr']
    t0=time.time(); r=R.vec_sim(getM(p['scn']),dict(hset=HS[p['hn']],lot=p['lot'],p=None,IC=p['ic'],rule='core',arm=p['arm'],weeks=p['weeks']),p['n'],SEED)
    secs=time.time()-t0
    dd=np.array(r.pop('per_path_dd')); net=np.array(r.pop('per_path_net')); pp=r.pop('r2_per_path')
    np.savez_compressed(PTH+'/'+hashlib.sha256(key(p).encode()).hexdigest()[:20]+'.npz',dd=dd,net=net,**{k:np.array(v) for k,v in pp.items()})
    k30=int((dd>=0.30-1e-12).sum())
    r.update(k30=k30,p30=k30/p['n'],ci30=list(wilson(k30,p['n'])),admits=int(r['counts'].get('ADMIT',0)+r['counts'].get('ADMIT_BREAKER_MIN_VOLUME',0)),secs=round(secs,1))
    return r
def main(args):
    phases=[a for a in args if a.startswith('P')]
    if '--dry-run' in args:
        tot=0
        for ph in ('P1','P2','P3','P4','P5','P6'):
            pl=plan(ph); d=load(ph); left=sum(1 for p in pl if key(p) not in d); tot+=left
            print(ph,'points',len(pl),'done',len(pl)-left,'left',left,'paths_left',sum(p['n'] for p in pl if key(p) not in d))
        print('TOTAL left',tot); return 0
    done_all={}
    for ph in ('P1','P2','P3','P4','P5','P6'): done_all.update(load(ph))
    for ph in phases:
        out=RUN+'/%s.jsonl'%ph
        for p in plan(ph):
            k=key(p)
            if k in done_all: continue
            b=blocked()
            if b: print('STOP_CLEAN',b,time.strftime('%F %T %Z'),flush=True); return 3
            while True:
                bz=busy()
                if not bz: break
                print('WAIT',bz,time.strftime('%T'),flush=True); time.sleep(30)
                if blocked(): print('STOP_CLEAN',blocked(),flush=True); return 3
            r=run_point(p,done_all); rec=dict(p,key=k,**r)
            with open(out,'a') as f: f.write(json.dumps(rec)+'\n'); f.flush(); os.fsync(f.fileno())
            done_all[k]=rec
            print(ph,k,'trivial' if r.get('trivial') else 'p30=%.4f lk_opp=%.3f h21=%.3f'%(r['p30'],r['r2']['lk_opp_pooled'],r['hard21']),r.get('secs'),flush=True)
    print('PHASES_DONE',phases,flush=True); return 0
if __name__=='__main__': sys.exit(main(sys.argv[1:]))
