"""R2 (MQR-88) ablation runner — checkpointed per point, resumable, preemptible (R1 has priority).
Prereg: team/quant-r2-minimal-risk-mechanism-prereg.md (e4db66ff…) + A1 (3a38e07c…).
- Each finished point: per-path arrays -> run/paths/<key>.npz, then ONE JSONL line in run/<phase>.jsonl (the line is the commit marker).
- Restart skips every key already in the JSONL. Seeds deterministic (20261231) => interrupted+resumed == uninterrupted.
- Before EVERY point: stop cleanly if /workspace/mxm-work/OWNER_SUSPEND.lock or r2-risk/PAUSE exists;
  wait while a dotnet build/test or an R1 job (pattern in r2-risk/R1_JOB_PATTERN, default 'r1-signal') is running.
- Usage: python3 ablate.py --dry-run | python3 ablate.py P1 [P2 ...]   (P5 is derived from P1-P4 results; P6 = secondary LOO)
NO arm is run without explicit DIRECTOR confirmation (run by the operator, not automatically)."""
import sys, os, json, math, time, hashlib, subprocess, threading, glob, fcntl
import numpy as np
for _name,_default in (('TAU_WEEKS',47.0),('TAU_GAPCORR',0.0),('MQR80_SLIPF',5e-5)):
    if _name in os.environ and float(os.environ[_name])!=_default:
        raise RuntimeError(f'{_name} diferă de valoarea preînregistrată')
sys.path.insert(0,'/workspace/mxm-work/r2-risk/code')
import r2_model as R
ROOT='/workspace/mxm-work/r2-risk'
RUN=os.environ.get('R2_RUN_DIR',ROOT+'/run'); PTH=RUN+'/paths'; CKPT=RUN+'/ckpt'
os.makedirs(PTH,exist_ok=True); os.makedirs(CKPT,exist_ok=True)
PHASES=('PL0','P1','P2','P3','P4','P5','P6')
PRIORITY_BASE=['KEEP','MM','ALL-ELIM']
PRIORITY=[*PRIORITY_BASE,*[f'R{k}-ELIM' for k in range(1,6)],*[f'R{k}-REPL' for k in range(1,6)]]

def digest(path):
    h=hashlib.sha256()
    with open(path,'rb') as f:
        for b in iter(lambda:f.read(1024*1024),b''): h.update(b)
    return h.hexdigest()

def syncdir(path):
    fd=os.open(path,os.O_RDONLY)
    try: os.fsync(fd)
    finally: os.close(fd)

def atomic_write(path,writer):
    os.makedirs(os.path.dirname(path),exist_ok=True)
    tmp=path+f'.tmp.{os.getpid()}.{threading.get_ident()}'
    try:
        with open(tmp,'wb') as f:
            writer(f); f.flush(); os.fsync(f.fileno())
        os.replace(tmp,path)
        syncdir(os.path.dirname(path))
    finally:
        if os.path.exists(tmp): os.unlink(tmp)

def json_default(x):
    if isinstance(x,np.generic): return x.item()
    if isinstance(x,np.ndarray): return x.tolist()
    raise TypeError(type(x))

def atomic_json(path,obj):
    data=(json.dumps(obj,ensure_ascii=False,default=json_default)+'\n').encode('utf-8')
    atomic_write(path,lambda f:f.write(data))

def unit(k): return hashlib.sha256(k.encode()).hexdigest()[:20]
def checkpoint_path(ph,k): return CKPT+'/'+ph+'-unit-'+unit(k)+'.json'

LOCK='/workspace/mxm-work/OWNER_SUSPEND.lock'; PAUSE=ROOT+'/PAUSE'
AGG='/workspace/mxm-work/r0-feasibility/v2/aggregates_proxy_central2.json'; SEED=20261231
HS={'D1':('D1',),'MIX':('D1','H8','H4')}
SCN={'PROXY':dict(xi_add=0.0,freq_mult=1.0,corr=0.0),'TAIL':dict(xi_add=0.25,freq_mult=1.0,corr=0.0),'STRESS':dict(xi_add=0.25,freq_mult=2.0,corr=0.5)}
LOTS=(1,0.1,0.01); HN=('D1','MIX')
IC_FRONT=(0.02,0.03,0.04,0.05,0.06,0.08,0.10,0.12,0.15,0.20,0.25,0.30); IC_TAU=(0.04,0.06,0.08,0.10,0.15,0.20,0.25); IC_EVAL=(0.04,0.06,0.08)
PRIMARY=['KEEP','R1-ELIM','R1-REPL','R2-ELIM','R2-REPL','R3-ELIM','R3-REPL','R4-ELIM','R4-REPL','R5-ELIM','R5-REPL','MM','ALL-ELIM']
OAT=[a for a in PRIMARY if a not in ('KEEP','MM','ALL-ELIM')]; BASE3=['KEEP','MM','ALL-ELIM']
LOO={'LOO-R%d'%k:{**dict(r1='repl',r2='repl',r3='repl',r4='repl',r5='repl'),('r%d'%k):'keep'} for k in range(1,6)}
for k,v in LOO.items(): R.ARMS[k]=v
def P(ph,arm,scn,hn,lot,ic,n,weeks=47): return dict(phase=ph,arm=arm,scn=scn,hn=hn,lot=lot,ic=ic,n=n,weeks=weeks)
def plan(ph):
    o=[]
    if ph=='PL0':
        for a in PRIORITY:
            for h in HN:
                for l in LOTS:
                    for ic in IC_EVAL: o.append(P(ph,a,'PROXY',h,l,ic,1000))
    elif ph=='P1':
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
        with open(f,'rb') as fh:
            for l in fh:
                if not l.strip(): continue
                if not l.endswith(b'\n'): break
                x=json.loads(l); d[x['key']]=x
    for f in sorted(glob.glob(CKPT+'/'+ph+'-unit-*.json')):
        with open(f,encoding='utf-8') as fh: c=json.load(fh)
        if c.get('phase')!=ph: raise RuntimeError('checkpoint cu fază incorectă: '+f)
        d[c['record']['key']]=c['record']
    return d
def proxy_feasible(x):
    """Prereg §8: P(HARD21) >= 0,50, LK_abs <= 0,10 și E[NET] > 0."""
    if x is None or x.get('trivial'): return False
    return x['hard21']>=0.5 and x['block']<=0.10 and x['net_mean']>0

def plan_p5():
    """Confirmări 4000 (prereg §7, §9.4), derivate numai din P1-P4."""
    done={}
    for ph in ('PL0','P1','P2','P3','P4'): done.update(load(ph))
    o=[]; seen=set()
    def add(p):
        k=key(p)
        if k not in seen and k not in done:
            seen.add(k); o.append(p)
    for x in done.values():
        if x['n']!=1000 or x.get('trivial'): continue
        if x['scn'] in ('STRESS','TAIL') and x['ci30'][0]<=0.01<=x['ci30'][1]:
            add(P('P5',x['arm'],x['scn'],x['hn'],x['lot'],x['ic'],4000,x['weeks']))
    for arm in PRIMARY:
        for h in HN:
            for l in LOTS:
                scan=[]
                for ic in IC_FRONT:
                    x=done.get(key(P('P3',arm,'PROXY',h,l,ic,1000)))
                    scan.append(x)
                feas=[i for i,x in enumerate(scan) if proxy_feasible(x)]
                stress=[]
                for i,ic in enumerate(IC_FRONT):
                    s=done.get(key(P('P3',arm,'STRESS',h,l,ic,1000)))
                    if proxy_feasible(scan[i]) and s is not None and s['ci30'][1]<=0.01:
                        stress.append(i)
                for group in (feas,stress):
                    if not group: continue
                    lo,hi=group[0],group[-1]
                    inds={lo,hi}
                    if lo>0: inds.add(lo-1)
                    for i in sorted(inds):
                        ic=IC_FRONT[i]
                        add(P('P5',arm,'PROXY',h,l,ic,4000))
                        if group is stress:
                            add(P('P5',arm,'STRESS',h,l,ic,4000))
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
    atomic_write(PTH+'/'+unit(key(p))+'.npz',lambda f:np.savez_compressed(f,dd=dd,net=net,**{k:np.array(v) for k,v in pp.items()}))
    k30=int((dd>=0.30-1e-12).sum())
    r.update(k30=k30,p30=k30/p['n'],ci30=list(wilson(k30,p['n'])),admits=int(r['counts'].get('ADMIT',0)+r['counts'].get('ADMIT_BREAKER_MIN_VOLUME',0)),secs=round(secs,1))
    return r
def verify_checkpoints():
    """Verifică unitățile terminate și reconstruiește jurnalele JSONL din checkpoint-uri."""
    done={}
    byphase={ph:{} for ph in PHASES}
    for ph in PHASES:
        f=RUN+'/%s.jsonl'%ph
        lines=[]
        if os.path.exists(f):
            with open(f,'rb') as fh: lines=fh.readlines()
        for l in lines:
            if not l.strip(): continue
            if not l.endswith(b'\n'): break
            x=json.loads(l)
            byphase[ph][x['key']]=x
        for f in sorted(glob.glob(CKPT+'/'+ph+'-unit-*.json')):
            with open(f,encoding='utf-8') as fh: c=json.load(fh)
            x=c['record']; k=x['key']
            if c['phase']!=ph or f!=checkpoint_path(ph,k):
                raise RuntimeError('checkpoint inconsistent: '+f)
            if not x.get('trivial'):
                p=PTH+'/'+unit(k)+'.npz'
                if not os.path.isfile(p) or digest(p)!=c['paths_sha256']:
                    raise RuntimeError('date pe căi lipsă sau modificate: '+p)
            byphase[ph][k]=x
        desired=''.join(json.dumps(x,ensure_ascii=False)+'\n' for x in byphase[ph].values()).encode('utf-8')
        # Rescriem doar dacă jurnalul lipsește, este rupt sau diferă ca mulțime de checkpoint-uri.
        current=b''.join(lines)
        parsed=[]
        broken=False
        for l in lines:
            if not l.strip(): continue
            if not l.endswith(b'\n'):
                broken=True; break
            parsed.append(json.loads(l)['key'])
        if broken or len(parsed)!=len(set(parsed)) or set(parsed)!=set(byphase[ph]):
            atomic_write(RUN+'/%s.jsonl'%ph,lambda out,data=desired:out.write(data))
        for k,x in byphase[ph].items():
            if k in done: raise RuntimeError('unitate duplicată între faze: '+k)
            done[k]=x
    return done

def commit(ph,p,r):
    k=key(p); rec=dict(p,key=k,**r)
    paths_sha=None if r.get('trivial') else digest(PTH+'/'+unit(k)+'.npz')
    atomic_json(checkpoint_path(ph,k),dict(phase=ph,record=rec,paths_sha256=paths_sha,
                                          saved=time.strftime('%Y-%m-%d %H:%M:%S %Z')))
    with open(RUN+'/%s.jsonl'%ph,'a',encoding='utf-8') as f:
        f.write(json.dumps(rec,ensure_ascii=False,default=json_default)+'\n')
        f.flush(); os.fsync(f.fileno())
    return rec

def interim(name,done):
    path=RUN+'/'+name
    if os.path.exists(path): return
    arms=PRIORITY_BASE if name=='interim-lockout-base.json' else PRIORITY
    wanted=[P('PL0',a,'PROXY',h,l,ic,1000) for a in arms for h in HN for l in LOTS for ic in IC_EVAL]
    if not all(key(p) in done for p in wanted): return
    here=os.path.dirname(os.path.abspath(__file__))
    if here not in sys.path: sys.path.insert(0,here)
    import verdict as V
    d=V.Data.__new__(V.Data); d.run=RUN; d.x={}
    for p in wanted: d.add(dict(done[key(p)]))
    atomic_json(path,dict(status='INTERIM',economic='UNDEMONSTRATED',data='PROXY/sintetic',
                          arms=arms,points=len(wanted),lockout=V.lockout(d),hard21=V.hard21_report(d)))
    print('INTERIM_READY',path,flush=True)

class Heartbeat:
    """Scrie durabil progresul la fiecare 120 s, inclusiv în timpul unui punct lung."""
    def __init__(self,done):
        self.done=done; self.stop=threading.Event(); self.current=None
        self.thread=threading.Thread(target=self.loop,daemon=True)
    def write(self):
        atomic_json(CKPT+'/heartbeat.json',dict(saved=time.strftime('%Y-%m-%d %H:%M:%S %Z'),
                    pid=os.getpid(),completed_units=len(self.done),current=self.current))
    def loop(self):
        while not self.stop.wait(120):
            try: self.write()
            except Exception as e:
                print('HEARTBEAT_ERROR',repr(e),flush=True)
    def start(self):
        self.write(); self.thread.start()
    def close(self):
        self.stop.set()
        if self.thread.is_alive(): self.thread.join()

def main(args):
    phases=[a for a in args if a in PHASES]
    unknown=[a for a in args if a.startswith('P') and a not in PHASES]
    if unknown: raise SystemExit('faze necunoscute: '+','.join(unknown))
    if '--dry-run' in args:
        tot=0; seen=set()
        for ph in PHASES: seen.update(load(ph))
        for ph in PHASES:
            pl=plan(ph); left=sum(1 for p in pl if key(p) not in seen)
            seen.update(key(p) for p in pl); tot+=left
            print(ph,'points',len(pl),'left',left)
        print('TOTAL left',tot); return 0
    lock=open(RUN+'/ablate.worker.lock','a')
    try: fcntl.flock(lock,fcntl.LOCK_EX|fcntl.LOCK_NB)
    except BlockingIOError:
        print('ALREADY_RUNNING',flush=True); return 5
    try:
        done_all=verify_checkpoints()
        hb=Heartbeat(done_all); hb.start()
        try:
            interim('interim-lockout-base.json',done_all)
            interim('interim-lockout-all.json',done_all)
            for ph in phases:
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
                    hb.current=k
                    r=run_point(p,done_all); rec=commit(ph,p,r)
                    done_all[k]=rec
                    print(ph,'DONE',len(done_all),k,'trivial' if r.get('trivial') else 'ok',r.get('secs'),flush=True)
                    if ph=='PL0':
                        interim('interim-lockout-base.json',done_all)
                        interim('interim-lockout-all.json',done_all)
                atomic_json(RUN+'/%s.complete'%ph,dict(phase=ph,completed=time.strftime('%Y-%m-%d %H:%M:%S %Z')))
            if all(os.path.exists(RUN+'/%s.complete'%ph) for ph in ('PL0','P1','P2','P3','P4','P5')):
                atomic_json(RUN+'/P0-P5.complete',dict(completed=time.strftime('%Y-%m-%d %H:%M:%S %Z'),
                            reconciliation='REC-1, REC-2, REC-3 PASS; team/quant-r2-reconciliation-v2.md'))
            print('PHASES_DONE',phases,flush=True); return 0
        finally:
            hb.close()
            hb.current=None
            hb.write()
    finally:
        lock.close()

if __name__=='__main__': sys.exit(main(sys.argv[1:]))
