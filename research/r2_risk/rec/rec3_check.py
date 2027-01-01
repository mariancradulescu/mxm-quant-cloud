import json,glob,sys
ok=True; rows=[]
for f in sorted(glob.glob('/workspace/mxm-work/r2-risk/rec/runs/*/recon.json')):
    r=json.load(open(f)); o=json.load(open(f.replace('/r2-risk/rec/runs/','/r0-feasibility/v2/recon/runs/')))
    p=(r['dec_mismatch']==0 and r['dec_identical']==r['decisions']==r['core_decisions'] and r['close_mismatch']==0 and r['close_net_maxdiff']<=1e-6
       and r['path_net_maxdiff']<=0.01 and r['path_dd_maxdiff']<=1e-6 and r['blk_mismatch']==0 and r['cycles_mismatch']==0 and r['h21_mismatch']==0 and not r['gapfloor_mismatch'] and r['post_block_admits']==0)
    same_as_r0=(r['decisions'],r['closes'],r['py_summary'])==(o['decisions'],o['closes'],o['py_summary'])
    ok&=p; rows.append(dict(name=r['name'],pass_=p,decisions=r['decisions'],dec_identical=r['dec_identical'],closes=r['closes'],close_identical=r['close_identical'],close_net_maxdiff=r['close_net_maxdiff'],path_net_maxdiff=r['path_net_maxdiff'],path_dd_maxdiff=r['path_dd_maxdiff'],path_gross_maxdiff=r['path_gross_maxdiff'],path_cost_maxdiff=r['path_cost_maxdiff'],breaker_steps=r['breaker_tripped_steps'],t_py=r['t_py'],t_core=r['t_core'],same_as_R0v2_recon=same_as_r0))
    print(rows[-1])
json.dump(dict(rec='REC-3',pass_=ok and len(rows)==9,rows=rows),open('/workspace/mxm-work/r2-risk/rec/rec3.json','w'),indent=1)
print('REC3','PASS' if ok and len(rows)==9 else 'FAIL'); sys.exit(0 if ok and len(rows)==9 else 1)
