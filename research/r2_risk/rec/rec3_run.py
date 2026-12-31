"""REC-3 copy of recon/recon_run.py (sha befaf184) with r2_model (arm KEEP) instead of recon/model.py; same CoreDriver.dll (not rebuilt)."""
"""Decision-by-decision reconciliation: vectorised Python (model.vec_sim) vs C# driver calling Mxm.Core (efcc1a0c).
Usage: python3 recon_run.py NAME HSET LOT IC ARM [n] [seed]"""
import sys, os, json, subprocess, numpy as np, time, hashlib
sys.path.insert(0,'/workspace/mxm-work/r2-risk/code')
from r2_model import Model, vec_sim, WEEKS, SPW
HERE='/workspace/mxm-work/r0-feasibility/v2/recon'; AGG=os.path.join(HERE,'..','aggregates_proxy_central2.json'); RUNS='/workspace/mxm-work/r2-risk/rec/runs'
HS={'D1':('D1',),'H8':('H8',),'H4':('H4',),'MIX':('D1','H8','H4')}
name,hs,lot,IC,arm=sys.argv[1],sys.argv[2],float(sys.argv[3]),float(sys.argv[4]),sys.argv[5]
n=int(sys.argv[6]) if len(sys.argv)>6 else 24; seed=int(sys.argv[7]) if len(sys.argv)>7 else 80000+abs(hash((name)))%1000
seed=int(hashlib.sha256(name.encode()).hexdigest()[:6],16) if len(sys.argv)<=7 else seed
M=Model(AGG); p={'BASE':None,'B1%':0.01,'B5%':0.05}[arm]
cfg=dict(hset=HS[hs],lot=lot,p=p,IC=IC,rule='core',arm='KEEP')
T=WEEKS*SPW; tape=[]; t0=time.time()
R=vec_sim(M,cfg,n,seed,log=True,tape_out=tape); tv=time.time()-t0
cs=M.select(cfg); J=len(cs); D=os.path.join(RUNS,name); os.makedirs(D,exist_ok=True)
arr=np.empty((T,2,J,n)); 
for t,(a,b) in enumerate(tape): arr[t,0]=a; arr[t,1]=b
arr.astype('<f8').tofile(os.path.join(D,'tape.bin')); del arr, tape
json.dump(dict(T=T,n=n,lot=repr(lot),cells=[dict(sym=c['sym'],factor=c['factor'],N=repr(float(c['N'])),M=repr(float(c['M'])),c=repr(float(c['c'])),stop=repr(float(c['stop'])),
    gmu=repr(float(c['gmu'])),sd=repr(float(c['sd'])),decl=repr(float(c['decl'])),score=repr(float(c['score'])),hs=c['hs']) for c in cs]),open(os.path.join(D,'cfg.json'),'w'))
t0=time.time()
r=subprocess.run(['/workspace/tools/dotnet/dotnet',os.path.join(HERE,'driver-bin','CoreDriver.dll'),os.path.join(D,'cfg.json'),os.path.join(D,'tape.bin'),os.path.join(D,'core')],capture_output=True,text=True)
tc=time.time()-t0
if r.returncode: print(r.stderr[-3000:]); sys.exit(1)
os.remove(os.path.join(D,'tape.bin'))
pp=R['per_path']; blk_t=pp['blk_t']
# ---- decisions (numpy, memory-light)
import pandas as pd
df=pd.read_csv(os.path.join(D,'core.dec.tsv'),sep='\t',header=None,names=['k','rc','v'],dtype={'k':np.int64,'rc':np.int16,'v':np.float64})
k=df.k.values; tt=(k//n)//J; pth=k%n; bt=np.array(blk_t)[pth]
post=(bt>=0)&(tt>bt); post_admits=int(((df.rc.values==0)&post).sum())
ck=k[~post]; crc=df.rc.values[~post]; cv=df.v.values[~post]; del df
pk,prc,pv=R['L_dec']
oc=np.argsort(ck,kind='stable'); op_=np.argsort(pk,kind='stable'); ck,crc,cv=ck[oc],crc[oc],cv[oc]; pk,prc,pv=pk[op_],prc[op_],pv[op_]
if len(ck)==len(pk) and (ck==pk).all():
    bad=(crc!=prc)|(np.abs(cv-pv)>1e-9); same=int((~bad).sum()); vmax=float(np.abs(cv-pv).max()) if len(cv) else 0.0
    mism=[(int(ck[i]),int(crc[i]),int(prc[i]),float(cv[i]),float(pv[i])) for i in np.nonzero(bad)[0][:5]]; nm=int(bad.sum())
else:
    same=0; vmax=float('nan'); nm=abs(len(ck)-len(pk)) or -1; mism=[('keyset differs',len(ck),len(pk))]
keys=range(len(pk)); cd={'_post_block_admit':post_admits}
# ---- closes
cc={}
for line in open(os.path.join(D,'core.close.tsv')):
    t,j,p_,rs,net=line.rstrip('\n').split('\t'); cc[(int(t),int(j),int(p_))]=(rs,float(net))
pc={(t,j,p_):(rs,net) for t,j,p_,rs,net in R['L_cl']}
csame=0; cmis=[]; nmax=0.0
for k in set(cc)|set(pc):
    a=cc.get(k); b=pc.get(k)
    if a is None or b is None or a[0]!=b[0]: cmis.append((k,a,b)); continue
    nmax=max(nmax,abs(a[1]-b[1])); csame+=1
# ---- paths
cp=[l.rstrip('\n').split('\t') for l in open(os.path.join(D,'core.paths.tsv'))]
dnet=max(abs(float(x[1])-pp['net'][int(x[0])]) for x in cp); ddd=max(abs((1-float(x[2]))-(1-pp['mn'][int(x[0])])) for x in cp)
dblk=sum(int(x[3])!=blk_t[int(x[0])] for x in cp); pab=sum(x[4]=='True' for x in cp)
dcyc=sum(int(x[5])!=pp['wk'][int(x[0])] for x in cp); dh21=sum((x[6]=='True')!=pp['h21'][int(x[0])] for x in cp)
dg=max(abs(float(x[7])-pp['gross'][int(x[0])]) for x in cp); dcost=max(abs(float(x[8])-pp['cost'][int(x[0])]) for x in cp)
gf=[l.rstrip('\n').split('\t') for l in open(os.path.join(D,'core.gapfloor.tsv'))]
gmis=[(cs[i]['sym'],cs[i]['floor_core'],float(x[2])) for i,x in enumerate(gf) if abs(cs[i]['floor_core']-float(x[2]))>1e-12]
meta=json.load(open(os.path.join(D,'core.meta.json')))
out=dict(name=name,hset=hs,lot=lot,IC=IC,arm=arm,n=n,seed=seed,J=J,decisions=len(pk),core_decisions=len(ck),dec_identical=same,dec_mismatch=nm,unknown_reasons=json.load(open(os.path.join(D,'core.meta.json'))).get('unknownReasons'),vol_maxdiff=vmax,
  closes=len(set(cc)|set(pc)),close_identical=csame,close_mismatch=len(cmis),close_net_maxdiff=nmax,path_net_maxdiff=dnet,path_dd_maxdiff=ddd,
  path_gross_maxdiff=dg,path_cost_maxdiff=dcost,blk_mismatch=dblk,core_admit_after_block_paths=pab,post_block_admits=cd.get('_post_block_admit',0),cycles_mismatch=dcyc,h21_mismatch=dh21,
  gapfloor_mismatch=gmis,breaker_tripped_steps=meta['breakerTrippedSteps'],t_py=round(tv,1),t_core=round(tc,1),
  py_summary={k:R[k] for k in ('hard21','block','net_med','dd30','cyc_med','maxdd_med','counts')},first_mismatches=[str(x) for x in mism[:5]]+[str(x) for x in sorted(cmis,key=lambda z:z[0])[:3]])
json.dump(out,open(os.path.join(D,'recon.json'),'w'),indent=1)
print(json.dumps(out))
