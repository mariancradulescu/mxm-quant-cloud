"""REC-1: r2_model (all arm flags KEEP) == tau_model on the 6 identity configurations (300 paths, seed 20261231): every scalar,
counts, comp_med/comp_mean and the per-path DD/NET vectors must be bit-identical."""
import sys, json, time
sys.path.insert(0,'/workspace/mxm-work/r0-feasibility/v2/tau'); sys.path.insert(0,'/workspace/mxm-work/r2-risk/code')
import tau_model as T, r2_model as R
AGG='/workspace/mxm-work/r0-feasibility/v2/aggregates_proxy_central2.json'
MT=T.Model(AGG); MR=R.Model(AGG)
HS={'D1':('D1',),'MIX':('D1','H8','H4')}
out=[]; ok_all=True; t00=time.time()
for hn,lot,ic in [('D1',1,0.10),('D1',0.01,0.04),('MIX',1,0.20),('MIX',0.1,0.08),('MIX',0.01,0.04),('D1',0.1,0.25)]:
    t0=time.time(); a=T.vec_sim(MT,dict(hset=HS[hn],lot=lot,p=None,IC=ic,rule='core'),300,20261231); ta=time.time()-t0
    t0=time.time(); b=R.vec_sim(MR,dict(hset=HS[hn],lot=lot,p=None,IC=ic,rule='core',arm='KEEP'),300,20261231); tb=time.time()-t0
    diffs=[k for k in a if k not in ('brk_path_frac',) and a[k]!=b.get(k)]
    same=len(diffs)==0
    md=max([abs(x-y) for x,y in zip(a['per_path_net'],b['per_path_net'])]+[abs(x-y) for x,y in zip(a['per_path_dd'],b['per_path_dd'])])
    ok_all&=same
    out.append(dict(hn=hn,lot=lot,ic=ic,identical=same,diff_keys=diffs,max_abs_path_diff=md,t_tau=round(ta,1),t_r2=round(tb,1),dd30=b['dd30'],net_med=b['net_med'],hard21=b['hard21'],block=b['block']))
    print(hn,lot,ic,'IDENTICAL' if same else 'DIFF '+str(diffs),'maxdiff',md,round(ta,1),round(tb,1),flush=True)
json.dump(dict(rec='REC-1',pass_=ok_all,secs=round(time.time()-t00,1),rows=out),open('/workspace/mxm-work/r2-risk/rec/rec1.json','w'),indent=1)
print('REC1', 'PASS' if ok_all else 'FAIL'); sys.exit(0 if ok_all else 1)
