"""REC-2: KEEP arm reproduces EXACTLY the 168 stored tau points (out_base_proxy 42 + out_stress 126, 1000 paths) and the
22 stored 4000-path confirmations (out_confirm), same seed 20261231, same scenario mutation as tau_scan.py (GAPCORR set PER JOB).
Compared: every field of the stored 'res' except 'secs'. Stops at the first unexplained mismatch."""
import sys, os, json, math, time
sys.path.insert(0,'/workspace/mxm-work/r2-risk/code')
import r2_model as R
TAU='/workspace/mxm-work/r0-feasibility/v2/tau'; AGG='/workspace/mxm-work/r0-feasibility/v2/aggregates_proxy_central2.json'
HS={'D1':('D1',),'MIX':('D1','H8','H4')}
SCN={'PROXY':dict(xi_add=0.0,freq_mult=1.0,corr=0.0),'TAIL':dict(xi_add=0.25,freq_mult=1.0,corr=0.0),'FREQ2':dict(xi_add=0.0,freq_mult=2.0,corr=0.0),'STRESS':dict(xi_add=0.25,freq_mult=2.0,corr=0.5)}
def wilson(k,n,z=1.959963984540054):
    if n==0: return (0.0,1.0)
    p=k/n; d=1+z*z/n; c=(p+z*z/(2*n))/d; h=z*math.sqrt(p*(1-p)/n+z*z/(4*n*n))/d
    return (max(0.0,c-h),min(1.0,c+h))
_M={}
def getM(s):
    if s not in _M:
        M=R.Model(AGG); sc=SCN[s]
        for c in M.CELLS:
            if c['gp'] is None: continue
            g=dict(c['gp']); g['xi']=g['xi']+sc['xi_add']; g['z']=min(1.0,g['z']*sc['freq_mult']); c['gp']=g
        _M[s]=M
    return _M[s]
def run(scn,hn,lot,ic,n,corr_override=None):
    R.GAPCORR=SCN[scn]['corr'] if corr_override is None else corr_override
    M=getM(scn); r=R.vec_sim(M,dict(hset=HS[hn],lot=lot,p=None,IC=ic,rule='core',arm='KEEP'),n,20261231)
    dd=r.pop('per_path_dd'); r.pop('per_path_net'); r.pop('r2_per_path',None)
    k30=sum(1 for x in dd if x>=0.30-1e-12); k25=sum(1 for x in dd if x>=0.25-1e-12)
    r.update(k30=k30,n=n,p30=k30/n,ci30=list(wilson(k30,n)),p25=k25/n,ci25=list(wilson(k25,n)))
    return r
def cmp(st,r):
    bad=[]
    for k,v in st.items():
        if k=='secs': continue
        w=r.get(k)
        if isinstance(v,list): w=list(w) if w is not None else None
        if v!=w: bad.append(k)
    return bad
OUT='/workspace/mxm-work/r2-risk/rec/rec2.jsonl'
done=set()
if os.path.exists(OUT):
    for l in open(OUT): x=json.loads(l); done.add((x['src'],x['scn'],x['hn'],x['lot'],x['ic'],x['n']))
pts=[('base',x) for x in json.load(open(TAU+'/out_base_proxy.json'))]+[('stress',x) for x in json.load(open(TAU+'/out_stress.json'))]+[('confirm',x) for x in json.load(open(TAU+'/out_confirm.json'))]
t00=time.time(); fail=False
for src,x in pts:
    key=(src,x['scn'],x['hn'],x['lot'],x['ic'],x['n'])
    if key in done: continue
    t0=time.time(); r=run(x['scn'],x['hn'],x['lot'],x['ic'],x['n']); secs=time.time()-t0
    bad=cmp(x['res'],r); note=None
    if bad and x['scn']=='FREQ2':
        r2_=run(x['scn'],x['hn'],x['lot'],x['ic'],x['n'],corr_override=0.5); bad2=cmp(x['res'],r2_)
        note='stored point reproduced only with GAPCORR=0.5 (tau_scan Pool worker artifact)' if not bad2 else 'also differs with GAPCORR=0.5: '+str(bad2)
    numd={k:(x['res'][k],r.get(k)) for k in bad if isinstance(x['res'][k],(int,float))}
    rec=dict(src=src,scn=x['scn'],hn=x['hn'],lot=x['lot'],ic=x['ic'],n=x['n'],identical=not bad,diff_keys=bad,num_diffs=numd,note=note,secs=round(secs,1),stored_secs=x['res'].get('secs'),
             p30=r['p30'],ci30=r['ci30'],hard21=r['hard21'],block=r['block'],net_med=r['net_med'],lk_opp=r['r2']['lk_opp_pooled'],lk_time=r['r2']['lk_time_mean'],blk_class=r['r2']['blk_class'],rej_decomp=r['r2']['rej_decomp'])
    open(OUT,'a').write(json.dumps(rec)+'\n')
    print(src,x['scn'],x['hn'],x['lot'],x['ic'],x['n'],'IDENTICAL' if not bad else 'DIFF '+str(bad)+' '+str(note),round(secs,1),'s',flush=True)
    if bad and not (note and note.startswith('stored point reproduced')): fail=True; break
print('REC2','FAIL' if fail else 'COMPLETE', round(time.time()-t00,1),'s'); sys.exit(1 if fail else 0)
