"""R2 (MQR-88) r2_model.py = tau/tau_model.py (sha 6e1f162f) + arm flags (defaults KEEP). Original docstring follows.
R0-v2 / Core reconciliation harness - shared model + vectorised reconciled simulator.
Mirrors (Core authority, efcc1a0c): NativeContinuousRiskAllocator.Evaluate (frontier/WCL/factor/margin/granularity/rounding),
ContinuousRiskConfig.AssetClassGapFloor + EffectiveGapFraction (max(declared, floor)), FloorGuard (mandatory reserve closes,
then largest WCL first), and the CleanSlateReplayRunner.StepTimestamp order: BarsHeld++ -> stops (Low<=SL, gap-through fill at
Open, minus adverse slippage) -> MTM equity (balance + gross - RT commission) -> ObserveEquity -> FloorGuard (close at Bid) ->
horizon exits (BarsHeld>=H) -> admissions (Evaluate on current equity, rebuilt Held book, used margin).
Declared harness choices (identical in Python and in the C# Core driver): direction +1 (P&L in signal direction), spread 0 in
quotes (all RT cost in Entry/Close cost per unit = costRtBps/2 each, which already includes spread+commission+slippage+adverse swap
proxy), swap 0 separately, min commission 0, positions priced relative to entry (min-lot notional constant = minLotNotionalEur),
AdverseSlippagePrice = 0.5 bp of price, intrabar MFE peak OFF (bars carry only Open/Close), breaker = Replay variant (NET/equity).
"""
import json, math, numpy as np
GAPF={'FxMajor':.02,'FxMinorOrCross':.02,'IndexCfd':.025,'MetalCfd':.03,'EnergyCfd':.03,'EquityCfd':.03,'CryptoCfd':.05}
FACTOR={'FxMajor':'FX','FxMinorOrCross':'FX','IndexCfd':'INDEX','MetalCfd':'METAL','EnergyCfd':'ENERGY','EquityCfd':'EQUITY','CryptoCfd':'CRYPTO'}
HSTEP={'H4':1,'H8':2,'D1':6}; HORD={'H4':0,'H8':1,'D1':2}
import os as _os
WEEKS=int(_os.environ.get('TAU_WEEKS','47')); SPW=30; P0=300.0; GAPCORR=float(_os.environ.get('TAU_GAPCORR','0')); SLIPF=float(_os.environ.get('MQR80_SLIPF','5e-5')); MAXVOL=100000.0
LN20=2.9957322735539909934352235761
FXC={"USD","EUR","JPY","GBP","CHF","AUD","CAD","NZD","SEK","NOK","DKK","SGD","HKD","MXN","ZAR","PLN","CNH","CZK","HUF","TRY"}
IDXT=["US500","US100","US30","US2000","UK100","GER40","GER30","DE40","FRA40","EU50","STOXX","JPN225","JP225","HK50","AUS200","SPA35","SWI20","NAS100","SPX500","NDX"]
ENET=["CRUDE","BRENT","WTI","NGAS","NATGAS","OIL","GASOLINE","HEATING"]
CRYT=["BTC","ETH","SOL","XRP","ADA","DOGE","LTC","BCH","DOT","LINK","BNB","AVAX","MATIC","POL","XLM","TRX","UNI","ATOM","ETC","SHIB","CRYPTO","ALT"]
def core_gap_floor(factor,sym):
    f=factor.upper(); s=sym.upper()
    if any(t in f for t in CRYT) or any(t in s for t in CRYT): fl=0.05
    elif 'METAL' in f or s.startswith(('XAU','XAG','XPT','XPD')): fl=0.03
    elif 'ENERGY' in f or any(t in s for t in ENET): fl=0.03
    elif 'INDEX' in f or any(t in s for t in IDXT): fl=0.025
    elif 'EQUITY' in f or 'STOCK' in f or '.' in sym: fl=0.03
    elif len(sym)==6 and s[:3] in FXC and s[3:] in FXC: fl=0.02
    else: fl=0.03
    return max(fl,0.001)
QK=['p01','p05','p10','p25','p50','p75','p90','p95','p99']; QP=[.01,.05,.10,.25,.50,.75,.90,.95,.99]
def pool_from(q,n=20000,seed=1):
    xs=[0.0]+[q[k] for k in QK]+[q['p99']+2*(q['p99']-q['p95'])]; ps=[0.0]+QP+[1.0]
    r=np.random.default_rng(seed); u=r.random(n); a=np.interp(u,ps,xs); s=np.where(r.random(n)<.5,-1,1)*a
    return s/np.sqrt((s**2).mean())
class Model:
    def __init__(s,agg):
        s.AG=AG=json.load(open(agg)); assert AG.get('oos_rows_used',0)==0,'OOS'
        s.RHO=float(AG.get('rhoBarC6',0.297)); s.CELLS=[]
        for c in AG['cells']:
            if c['horizon'] not in HSTEP: continue
            sd=c['absRet']['sd']; gp=s.gap_params(c['symbol'],c['hours'])
            s.CELLS.append(dict(sym=c['symbol'],cls=c['assetClass'],H=c['horizon'],hs=HSTEP[c['horizon']],sd=sd,c=c['costRtBps'],
                N=c['minLotNotionalEur'],M=c['minLotMarginEur'],stop=min(max(1.35*sd*1e-4,0.0025),0.025),gp=gp,q=c['absRet'],
                factor=FACTOR[c['assetClass']]))
        for i,c in enumerate(s.CELLS):
            c['pool']=pool_from(c['q'],seed=100+i); c['idx']=i
            c['floor_core']=core_gap_floor(c['factor'],c['sym'])
    def gap_params(s,sym,H):
        g=s.AG['gaps'].get(sym)
        if not g or not g.get('gapTail'): return None
        t=g['gapTail']; delta=g['tradingHoursPerWeek']/max(g['eventsPerWeek'],1e-9); pi=min(1.0,H/delta)
        return dict(pi=pi,u=t['u'],z=t['zeta_u'],xi=t['xi'],b=t['beta'],kind=g['kind'])
    @staticmethod
    def gstar(gp,p):
        if gp is None: return None
        if gp['pi']*gp['z']<p: return 0.0
        x=gp['z']*gp['pi']/p
        return gp['u']+(gp['b']*math.log(x) if abs(gp['xi'])<1e-6 else gp['b']/gp['xi']*(x**gp['xi']-1))
    def select(s,cfg):
        """Candidate cells of a configuration, in the deterministic evaluation order (symbol ordinal, then H4<H8<D1)."""
        out=[]
        for c in s.CELLS:
            if c['H'] not in cfg['hset']: continue
            gmu=0.798*cfg['IC']*c['sd']
            if gmu-c['c']<=0: continue          # Core REJECT_SCORE_LOWER_BOUND / REJECT_NO_NET_EDGE: never admissible
            if cfg['p'] is None: decl=GAPF[c['cls']]
            else:
                g=s.gstar(c['gp'],cfg['p']); decl=GAPF[c['cls']] if g is None else g
            geff=max(decl,c['floor_core']) if cfg.get('gapfloor','core')=='core' else decl
            d=dict(c); d.update(gmu=gmu,decl=max(decl,1e-3),geff=geff,score=gmu/c['sd']-c['c']/c['sd'])
            out.append(d)
        out.sort(key=lambda d:(d['sym'],HORD[d['H']]))
        return out
    def tape(s,cs,IC,n,seed,T=WEEKS*SPW):
        """Generator of (Xo,Xc) per step, shape (J,n), prices rounded to 12 dp (exact in decimal)."""
        J=len(cs); rng=np.random.default_rng(seed)
        PJ=np.stack([c['pool'] for c in cs]); sd=np.array([c['sd']/math.sqrt(c['hs']) for c in cs])[:,None]
        mu=np.array([c['gmu']/c['hs'] for c in cs])[:,None]
        pg=np.array([0.0 if (c['gp'] is None or c['gp']['kind']=='FLASH_15M_PROXY') else min(1.0,c['gp']['pi']*c['gp']['z'])/c['hs'] for c in cs])[:,None]
        gu=np.array([c['gp']['u'] if c['gp'] else 0 for c in cs])[:,None]; gb=np.array([c['gp']['b'] if c['gp'] else 1 for c in cs])[:,None]
        gx=np.array([c['gp']['xi'] if c['gp'] else 0 for c in cs])[:,None]
        sr=math.sqrt(s.RHO); sr1=math.sqrt(1-s.RHO); X=np.ones((J,n))
        for t in range(T):
            dW=rng.standard_normal(n); idx=rng.integers(0,PJ.shape[1],(J,n)); e=np.take_along_axis(PJ,idx,axis=1)
            ug=rng.random((J,n)); us=1.0-rng.random((J,n)); usg=rng.random((J,n))
            if GAPCORR>0:   # stress: common market-wide gap shock; with prob GAPCORR a cell shares the step's common uniform and common sign
                mc=rng.random((J,n))<GAPCORR; ugc=rng.random(n)[None,:]; ug=np.where(mc,np.broadcast_to(ugc,(J,n)),ug)
                sgc=np.where(rng.random(n)<.5,0.25,0.75)[None,:]; usg=np.where(mc,np.broadcast_to(sgc,(J,n)),usg)
            with np.errstate(over='ignore',divide='ignore',invalid='ignore'):
                ex=np.where(np.abs(gx)<1e-6,gb*(-np.log(us)),gb/np.where(np.abs(gx)<1e-6,1,gx)*(us**(-gx)-1))
            g=np.where(ug<pg,np.minimum(gu+ex,0.30)*np.where(usg<.5,-1.0,1.0),0.0)
            Xo=np.maximum(np.round(X*(1+g),12),1e-6)
            r=mu+sd*(sr*dW+sr1*e)
            Xc=np.maximum(np.round(Xo*(1+r*1e-4),12),1e-6)
            yield Xo,Xc
            X=Xc

BRK_WIN=8*SPW; BRK_Z=1.645; BRK_TRIP=-0.02; BRK_REQ=0.02; BRK_MIN=8; BRK_LAG=4
class Breaker:
    """Vectorised exact CleanSlateFamilyCircuitBreaker.Evaluate (window of 8 synthetic weeks, HAC Bartlett lag 4), fed with the
    Replay definition NET/equityBefore. Running sums with add/remove; Gamma(l) from the expansion of sum (x_t-m)(x_{t-l}-m)."""
    def __init__(s,n,cap):
        s.n=n; s.cap=cap; s.X=np.zeros((n,cap)); s.T=np.zeros((n,cap),np.int32); s.h=np.zeros(n,np.int64); s.c=np.zeros(n,np.int64)
        s.S=np.zeros(n); s.Q=np.zeros((BRK_LAG+1,n)); s.ar=np.arange(n)
    def add(s,mask,x,t):
        p=np.nonzero(mask)[0]
        if len(p)==0: return
        if not (s.c[p]<s.cap).all(): s.grow()
        x=x[p]; c=s.c[p]; h=s.h[p]
        for l in range(BRK_LAG+1):
            ok=c-l>=0; i=(h+c-l)%s.cap
            prev=np.where(l==0,x,s.X[p,np.where(ok,i,0)]) if l>0 else x
            s.Q[l,p]+=np.where(ok,x*prev,0.0)
        s.X[p,(h+c)%s.cap]=x; s.T[p,(h+c)%s.cap]=t; s.S[p]+=x; s.c[p]+=1
    def grow(s):
        nc=s.cap*2; ar=(s.h[:,None]+np.arange(s.cap)[None,:])%s.cap
        X=np.zeros((s.n,nc)); T=np.zeros((s.n,nc),np.int32)
        X[:,:s.cap]=np.take_along_axis(s.X,ar,1); T[:,:s.cap]=np.take_along_axis(s.T,ar,1)
        s.X,s.T,s.h,s.cap=X,T,np.zeros(s.n,np.int64),nc
    def expire(s,t):
        while True:
            p=np.nonzero((s.c>0)&(s.T[s.ar,s.h%s.cap]<=t-BRK_WIN))[0]
            if len(p)==0: return
            h=s.h[p]; c=s.c[p]; x0=s.X[p,h%s.cap]
            for l in range(BRK_LAG+1):
                ok=l<c; s.Q[l,p]-=np.where(ok,x0*s.X[p,(h+np.where(ok,l,0))%s.cap],0.0)
            s.S[p]-=x0; s.h[p]+=1; s.c[p]-=1
    def tripped(s):
        n=s.c.astype(float); act=s.c>=BRK_MIN; out=np.zeros(s.n,bool)
        if not act.any(): return out
        p=np.nonzero(act)[0]; nn=n[p]; m=s.S[p]/nn; h=s.h[p]; c=s.c[p]
        first=np.zeros((BRK_LAG+1,len(p))); last=np.zeros((BRK_LAG+1,len(p)))
        for l in range(1,BRK_LAG+1):
            first[l]=first[l-1]+s.X[p,(h+l-1)%s.cap]; last[l]=last[l-1]+s.X[p,(h+c-l)%s.cap]
        lr=np.zeros(len(p))
        for l in range(BRK_LAG+1):
            g=(s.Q[l,p]-m*((s.S[p]-first[l])+(s.S[p]-last[l]))+(nn-l)*m*m)/nn
            lr+=g if l==0 else 2.0*(1.0-l/(BRK_LAG+1.0))*g
        lr=np.maximum(lr,0.0); lower=m-BRK_Z*np.sqrt(lr/nn); out[p]=lower<BRK_TRIP
        return out

COMP=json.load(open(_os.path.join(_os.path.dirname(_os.path.abspath(__file__)),'cost_components.json')))['cells']

# ===================== R2 (MQR-88) extension: arm flags; defaults = KEEP (Core) =====================
# Every KEEP code path is the literal tau_model.py expression (bit-identity checked by REC-1/REC-2/REC-3).
_PARF='/workspace/mxm-work/r2-risk/r2_params_exante.json'
PAR=json.load(open(_PARF)); PCELL={(c['symbol'],c['horizon']):c for c in PAR['cells']}
H_STAR=PAR['h_star_per_step']; Z_LAG=PAR['z_lag']; RHO_BAR=PAR['rho_bar']; M_STAR=PAR['m_star']; TAU_A=PAR['tau_A']; GCAP=PAR['gap_cap']
LN_TAUA=math.log(1.0/TAU_A)
ARMS={'KEEP':{},
 'R1-ELIM':dict(r1='elim'),'R1-REPL':dict(r1='repl'),'R2-ELIM':dict(r2='elim'),'R2-REPL':dict(r2='repl'),
 'R3-ELIM':dict(r3='elim'),'R3-REPL':dict(r3='repl'),'R4-ELIM':dict(r4='elim'),'R4-REPL':dict(r4='repl'),
 'R5-ELIM':dict(r5='elim'),'R5-REPL':dict(r5='repl'),
 'MM':dict(r1='repl',r2='repl',r3='repl',r4='repl',r5='repl'),
 'ALL-ELIM':dict(r1='elim',r2='elim',r3='elim',r4='elim',r5='elim')}
def _S(x,u,b,xi):
    """STRESS GPD survival of a generated gap (all generated gaps exceed u); 0 at/after the generator cap or the xi<0 endpoint."""
    with np.errstate(all='ignore'):
        z=np.where(np.abs(xi)<1e-9,np.exp(-(x-u)/b),np.power(np.maximum(1+xi*(x-u)/b,0.0),-1.0/np.where(np.abs(xi)<1e-9,1.0,xi)))
    z=np.where(x<=u,1.0,z); z=np.where(x>=GCAP,0.0,z)
    z=np.where((xi<0)&(x>=u+b/np.where(xi<0,-xi,1.0)),0.0,z)
    return np.nan_to_num(z,nan=0.0,posinf=1.0)
def _xmin(s,u,b,xi):
    """Smallest gap level x with S(x)<=s (s in (0,1))."""
    with np.errstate(all='ignore'):
        x=np.where(np.abs(xi)<1e-9,u+b*np.log(1.0/s),u+b/np.where(np.abs(xi)<1e-9,1.0,xi)*(np.power(s,-xi)-1.0))
        x=np.where(xi<0,np.minimum(x,u+b/np.where(xi<0,-xi,1.0)),x)
    return np.minimum(np.maximum(x,u),GCAP)

def vec_sim(M,cfg,n,seed,log=False,tape_out=None):
    """Vectorised Core-reconciled simulator (tau_model.vec_sim) + R2 arm flags r1..r5 in {'keep','elim','repl'} (default keep)."""
    cs=M.select(cfg); J=len(cs)
    fr=cfg.get('frontier',True); sz=cfg.get('sizing','core'); fg=cfg.get('floorguard',True); mtm=cfg.get('mtm',True); st=cfg.get('stops','path')
    rule=cfg.get('rule','core'); lot=cfg['lot']; F=cfg.get('F',0.70); rho=M.RHO; brk_on=cfg.get('breaker',True) and rule=='core'
    KF=float(cfg.get('kelly_frac',0.8)); WCLM=float(cfg.get('wcl_mult',1.0)); FGMODE=cfg.get('fg_mode','core')
    A=dict(r1='keep',r2='keep',r3='keep',r4='keep',r5='keep'); A.update(ARMS[cfg.get('arm','KEEP')]); A.update({k:cfg[k] for k in ('r1','r2','r3','r4','r5') if k in cfg})
    LNA=LN20
    if A['r5']=='repl': KF=1.0; LNA=LN_TAUA
    if A['r5']=='elim': fr=False
    NW=int(cfg.get('weeks',WEEKS)); T=NW*SPW
    res=dict(n_cells=J,arm=cfg.get('arm','KEEP'),arm_flags=dict(A))
    if J==0: return dict(res,hard21=0.0,block=1.0,net_med=0.0,net_mean=0.0,dd30=0.0,pnet=0.0,cyc_med=0.0,gross_med=0.0,cost_med=0.0,maxdd_med=0.0,maxdd_p99=0.0,brk_steps=0,counts={})
    col=lambda k:np.array([c[k] for c in cs],float)[:,None]
    if A['r3']=='keep':
        for c in cs: c['geff_arm']=c['geff']
    elif A['r3']=='elim':
        for c in cs: c['geff_arm']=0.0
    else:
        for c in cs: c['geff_arm']=M_STAR*PCELL[(c['sym'],c['H'])]['x99_P']
    N=col('N'); Mg=col('M'); cRT=col('c')*1e-4*N; geff=col('geff_arm'); hs=np.array([c['hs'] for c in cs])[:,None]
    asd=np.array([c['sd']/math.sqrt(c['hs'])*1e-4*c['N'] for c in cs])[:,None]   # EUR per unit volume per step (sigma)
    pl=[PCELL[(c['sym'],c['H'])] for c in cs]
    gl=np.array([p['lambda_step_S'] for p in pl]); gu_=np.array([p['u'] for p in pl]); gb_=np.array([p['beta'] for p in pl]); gx_=np.array([p['xi_S'] for p in pl])
    CF={kk:np.array([COMP[f"{c['sym']}|{c['H']}"][kk]/c['c']*c['c']*1e-4*c['N'] for c in cs])[:,None] for kk in ('spread','commission','slippage','swap_adverse')}
    fac_names=sorted(set(c['factor'] for c in cs)); fidx=np.array([fac_names.index(c['factor']) for c in cs])
    op=np.zeros((J,n),bool); vol=np.zeros((J,n)); ent=np.ones((J,n)); stp=np.zeros((J,n)); slp=np.zeros((J,n)); t0=np.zeros((J,n),np.int64)
    seqm=np.zeros((J,n),np.int64); seqc=np.zeros(n,np.int64); wfix=np.zeros((J,n))
    B=np.full(n,P0); Pk=np.full(n,P0); mn=np.ones(n); blk=np.zeros(n,bool); blk_t=np.full(n,-1,np.int64); gross=np.zeros(n); cost=np.zeros(n); comp={k:np.zeros(n) for k in ('spread','commission','slippage','swap_adverse')}
    lastEq=np.full(n,P0); wk=np.zeros((NW,n),np.int32)
    cnt={'STOP_LOSS':0,'FLOOR_GUARD':0,'FLOOR_GUARD_RESERVE':0,'HORIZON_EXIT':0,'ADMIT':0,'ADMIT_BREAKER_MIN_VOLUME':0}; brk_steps=0
    BR=Breaker(n,int(cfg.get('brk_cap',1024))) if brk_on else None
    L_dec=[]; L_cl=[]
    REJ=['ADMIT','REJECT_EQUITY_AT_OR_BELOW_FLOOR','REJECT_GRANULARITY_FRONTIER','REJECT_GRANULARITY_WCL','REJECT_FACTOR_CAP','REJECT_MARGIN_CAP','REJECT_GRANULARITY_STEP','REJECT_ROUNDING_INVARIANT_FAIL_CLOSED','ADMIT_BREAKER_MIN_VOLUME','REJECT_BREAKER_SCORE','REJECT_CVAR','REJECT_TAU_BUDGET']
    score=np.array([c['score'] for c in cs])
    # R2 lockout instrumentation (read-only: never feeds decisions)
    ev=np.zeros(n); rj=np.zeros(n); rjG=np.zeros(n); rjR=np.zeros(n); rjGR=np.zeros(n); rjO=np.zeros(n); codeh=np.zeros(16,np.int64)
    blk_cls=np.full(n,-1,np.int8)
    def realize(mask,price,t,reason,eqb_const=None,ordered=False):
        nonlocal B
        if not mask.any(): return
        g=np.where(mask,vol*(price-1.0)*N,0.0); c=np.where(mask,vol*cRT,0.0); net=g-c
        if BR is not None:
            key=np.where(mask,seqm,-1); order=np.argsort(-key,axis=0,kind='stable'); K=int(mask.sum(0).max())
            ar=np.arange(n)
            if eqb_const is None:
                flo=np.where(mask,vol*(Rc-1.0)*N-vol*cRT,0.0); acc=np.zeros(n)
            for k in range(K):
                j=order[k]; m=mask[j,ar]
                if eqb_const is None: eqb=np.where(k==0,lastEq,Emark-acc); acc=acc+np.where(m,flo[j,ar]-net[j,ar],0.0)
                else: eqb=eqb_const
                with np.errstate(divide='ignore',invalid='ignore'): x=np.where(eqb>0,net[j,ar]/eqb,0.0)
                BR.add(m&(eqb>0),x,t)
        B=B+net.sum(0); gross[:]+=g.sum(0); cost[:]+=c.sum(0)
        for kk in comp: comp[kk]+=np.where(mask,vol*CF[kk],0.0).sum(0)
        wk[t//SPW]+=mask.sum(0).astype(np.int32); op[mask]=False; cnt[reason]+=int(mask.sum())
        if log:
            for j,p_ in zip(*np.nonzero(mask)): L_cl.append((t,int(j),int(p_),'FLOOR_GUARD' if reason=='FLOOR_GUARD_RESERVE' else reason,float(net[j,p_])))
    def observe(E):
        np.maximum(Pk,E,out=Pk); np.minimum(mn,E/Pk,out=mn)
    def bbook(a1,a2): return Z_LAG*np.sqrt(np.maximum((1-RHO_BAR)*a2+RHO_BAR*a1*a1,0.0))
    def hheld(E):
        R=E-0.70*Pk
        with np.errstate(divide='ignore',invalid='ignore'):
            x=np.where(op&(vol>0),R[None,:]/(vol*N),np.inf)
        return np.where(op,0.5*gl[:,None]*_S(x,gu_[:,None],gb_[:,None],gx_[:,None]),0.0).sum(0)
    gen=M.tape(cs,cfg['IC'],n,seed,T=T)
    for t,(Xo,Xc) in enumerate(gen):
        if tape_out is not None: tape_out.append((Xo.copy(),Xc.copy()))
        Ro=Xo/ent; Rc=Xc/ent
        flo_all=np.where(op,vol*(Rc-1.0)*N-vol*cRT,0.0); Emark=B+flo_all.sum(0)
        if st=='path':
            hit=op&(np.minimum(Ro,Rc)<=stp)
            fill=np.maximum(np.where(Ro<=stp,Ro,stp)-slp,1e-8)
            realize(hit,fill,t,'STOP_LOSS')
        E=B+np.where(op,vol*(Rc-1.0)*N-vol*cRT,0.0).sum(0)
        if mtm: observe(E)
        if fg and rule=='core' and op.any():
            dist=np.abs(Rc-stp)
            if FGMODE=='reserve_entry' or A['r4']=='repl': dist_r=np.abs(1.0-stp)
            else: dist_r=dist
            if A['r4']=='elim': mand=np.zeros_like(op)
            else: mand=op&(slp<np.maximum(2e-5*Rc,0.001*dist_r))
            W=np.where(op,vol*(WCLM*((dist+slp)*N+Rc*N*geff)+cRT/2),0.0)
            if A['r1']=='keep': floor=0.72*Pk
            else: floor=0.70*Pk
            S=np.where(op&~mand,W,0.0).sum(0); fgm=mand.copy(); live=op&~mand
            if A['r1']=='repl':
                aa=np.where(live,vol*asd,0.0); a1=aa.sum(0); a2=(aa*aa).sum(0)
                nc=(E-S-bbook(a1,a2)<=floor)&live.any(0)
            else: nc=(E-S<floor)&live.any(0)
            while nc.any():
                Wm=np.where(live,W,-np.inf); js=Wm.argmax(0); pp=np.nonzero(nc)[0]
                fgm[js[pp],pp]=True; live[js[pp],pp]=False; S[pp]-=W[js[pp],pp]
                if A['r1']=='repl':
                    ar_=vol[js[pp],pp]*asd[js[pp],0]; a1[pp]-=ar_; a2[pp]-=ar_*ar_
                    nc=(E-S-bbook(a1,a2)<=floor)&live.any(0)
                else: nc=(E-S<floor)&live.any(0)
            cnt['FLOOR_GUARD_RESERVE']+=int(mand.sum()); cnt['FLOOR_GUARD']-=int(mand.sum())
            realize(fgm,Rc,t,'FLOOR_GUARD',eqb_const=E)
        if st=='path': realize(op&((t-t0)>=hs),Rc,t,'HORIZON_EXIT',eqb_const=E)
        else:
            hz=op&((t-t0)>=hs); realize(hz,np.maximum(Rc,stp),t,'HORIZON_EXIT',eqb_const=E)
        E=B+np.where(op,vol*(Rc-1.0)*N-vol*cRT,0.0).sum(0)
        if mtm: observe(E)
        else: E=B.copy(); observe(E)
        lastEq=E.copy()
        trip=np.zeros(n,bool)
        if BR is not None:
            BR.expire(t); trip=BR.tripped(); brk_steps+=int(trip.sum())
        dist=np.abs(Rc-stp)
        W=np.where(op,vol*(WCLM*((dist+slp)*N+Rc*N*geff)+cRT/2),0.0); S=W.sum(0)
        FS=np.zeros((len(fac_names),n))
        for k in range(len(fac_names)): FS[k]=W[fidx==k].sum(0)
        UM=np.where(op,vol*Mg,0.0).sum(0)
        S1=np.where(op,wfix,0.0).sum(0); S2=np.where(op,wfix**2,0.0).sum(0); nop=op.sum(0)
        Rres=2*min(lot*(WCLM*((c_['stop']+SLIPF)*c_['N']+c_['N']*c_['geff_arm'])+c_['c']*1e-4*c_['N']) for c_ in cs)
        if A['r1']=='repl':
            aa=np.where(op,vol*asd,0.0); BA1=aa.sum(0); BA2=(aa*aa).sum(0)
        if A['r2']=='repl': HH=hheld(E)
        sev=np.zeros(n); sG=np.zeros(n); sR=np.zeros(n)
        for j in range(J):
            c_=cs[j]; cand=(~op[j])&(~blk)
            if not cand.any(): continue
            if A['r1']=='keep': floor=0.72*Pk
            elif A['r1']=='elim': floor=0.70*Pk
            else: floor=0.70*Pk+bbook(BA1+lot*asd[j,0],BA2+(lot*asd[j,0])**2)
            room=E-floor
            pu=WCLM*((c_['stop']+SLIPF)*c_['N']+c_['N']*c_['geff_arm'])+c_['c']*1e-4*c_['N']
            if rule=='core':
                edge=c_['N']*(c_['gmu']-c_['c'])*1e-4; sig=c_['N']*c_['sd']*1e-4
                with np.errstate(divide='ignore',invalid='ignore'):
                    uF=KF*edge/((LNA/(2*room))*sig*sig) if fr else np.full(n,np.inf)
                    uW=(E-S-floor)/pu
                    uFa=(0.40*room-FS[fidx[j]])/pu if A['r2']=='keep' else np.full(n,np.inf)
                    uM=(0.5*E-UM)/c_['M']
                    rown=E-0.70*Pk
                    uFo=(KF*edge/((LNA/(2*rown))*sig*sig) if fr else np.full(n,np.inf))
                if A['r2']=='repl':
                    Rt=E-0.70*Pk; lam=gl[j]
                    if lam<=0: uT=np.full(n,np.inf)
                    else:
                        with np.errstate(divide='ignore',invalid='ignore'):
                            smax=(H_STAR-HH)/(0.5*lam)
                            xm=_xmin(np.clip(smax,1e-300,1.0),gu_[j],gb_[j],gx_[j])
                            uT=np.where(smax>=1.0,np.inf,np.where((smax<=0)|(Rt<=0),0.0,Rt/(c_['N']*xm)))
                else: uT=np.full(n,np.inf)
                code=np.zeros(n,np.int8)
                code[room<=0]=1; rest=code==0
                code[rest&trip&(score[j]<BRK_REQ)]=9; rest=code==0
                code[rest&(uF<lot)]=2; rest=code==0
                code[rest&(uW<lot)]=3; rest=code==0
                code[rest&(uFa<lot)]=4; rest=code==0
                code[rest&(uM<lot)]=5; rest=code==0
                code[rest&(uT<lot)]=11; rest=code==0
                if sz=='core':
                    raw=np.minimum(np.minimum(np.minimum(uF,uW),np.minimum(uFa,uM)),MAXVOL)
                    if A['r2']=='repl': raw=np.minimum(raw,uT)
                    v=lot+np.floor(np.where(rest,(raw-lot)/lot,0))*lot
                    v=np.where(trip,lot,v)
                else: v=np.full(n,lot)
                wnew=pu*v
                if A['r1']=='repl':
                    fl2=0.70*Pk+bbook(BA1+v*asd[j,0],BA2+(v*asd[j,0])**2)
                    badF=E-S-wnew<=fl2
                elif A['r1']=='keep': badF=E-S-wnew<floor
                else: badF=E-S-wnew<=floor
                bad=rest&(badF|((FS[fidx[j]]+wnew>0.40*room) if A['r2']=='keep' else False)|(UM+c_['M']*v>0.5*E))
                if A['r2']=='repl' and gl[j]>0:
                    with np.errstate(divide='ignore',invalid='ignore'):
                        hn_=0.5*gl[j]*_S((E-0.70*Pk)/(v*c_['N']),gu_[j],gb_[j],gx_[j])
                    bad=bad|(rest&(HH+hn_>H_STAR))
                code[bad]=7; code[(code==0)&trip]=8
                # instrumentation: granularity (arm frontier on OWNER-only room) vs risk rules
                Gf=cand&(uFo<lot); Rr=cand&((room<=0)|(uW<lot)|(uFa<lot)|(uM<lot)|(uT<lot))
            else:
                v=np.full(n,lot); wnew=pu*v
                cv=np.sqrt((1-rho)*(S2+wnew**2)+rho*(S1+wnew)**2); Rr_=np.where(nop==0,0.0,Rres)
                code=np.where(E-Rr_-cv>=F*Pk,0,10).astype(np.int8); code[(code==0)&(UM+c_['M']*v>0.5*E)]=5
                Gf=np.zeros(n,bool); Rr=cand&(code!=0)
            code[~cand]=-1
            adm=(code==0)|(code==8)
            rej=cand&~adm
            ev+=cand; rj+=rej; rjG+=rej&Gf&~Rr; rjR+=rej&~Gf&Rr; rjGR+=rej&Gf&Rr; rjO+=rej&~Gf&~Rr
            codeh+=np.bincount(code[cand].astype(np.int64)+0,minlength=16)[:16]
            sev+=cand; sG+=cand&Gf&~Rr; sR+=cand&~Gf&Rr
            if log:
                pp_=np.nonzero(cand)[0]; L_dec.append((np.full(len(pp_),t*J+j,np.int64)*n+pp_, code[pp_].astype(np.int8), np.where(adm[pp_],v[pp_],0.0)))
            if not adm.any(): continue
            op[j,adm]=True; vol[j,adm]=v[adm]; ent[j,adm]=Xc[j,adm]; stp[j,adm]=1.0-c_['stop']; slp[j,adm]=SLIPF; t0[j,adm]=t; wfix[j,adm]=wnew[adm]
            seqm[j,adm]=seqc[adm]; seqc[adm]+=1
            wh=v*(WCLM*((c_['stop']+SLIPF)*c_['N']+c_['N']*c_['geff_arm'])+c_['c']*1e-4*c_['N']/2)
            S=S+np.where(adm,wh,0); FS[fidx[j]]+=np.where(adm,wh,0); UM=UM+np.where(adm,c_['M']*v,0)
            S1=S1+np.where(adm,wnew,0); S2=S2+np.where(adm,wnew**2,0); nop=nop+adm
            if A['r1']=='repl':
                av=np.where(adm,v*asd[j,0],0.0); BA1=BA1+av; BA2=BA2+av*av
            if A['r2']=='repl' and gl[j]>0:
                with np.errstate(divide='ignore',invalid='ignore'):
                    HH=HH+np.where(adm,0.5*gl[j]*_S((E-0.70*Pk)/(np.where(adm,v,1.0)*c_['N']),gu_[j],gb_[j],gx_[j]),0.0)
            cnt['ADMIT']+=int((code==0).sum()); cnt['ADMIT_BREAKER_MIN_VOLUME']+=int((code==8).sum())
        nb=(op.sum(0)==0)&(~blk)
        if nb.any():
            cl=np.where((sev>0)&(sG==sev),0,np.where((sev>0)&(sR==sev),1,2)).astype(np.int8); blk_cls[nb]=cl[nb]
        blk_t[nb]=t; blk|=nb
    Efin=B+np.where(op,vol*(Xc/ent-1.0)*N-vol*cRT,0.0).sum(0)
    net=Efin-P0; h21=(wk>=21).all(axis=0)
    lk_time=np.where(blk_t>=0,(T-blk_t)/T,0.0)
    out=dict(res,hard21=float(h21.mean()),block=float(blk.mean()),net_med=float(np.median(net)),net_mean=float(net.mean()),
        dd30=float((mn<=0.70).mean()),pnet=float((net>0).mean()),cyc_med=float(np.median(wk.sum(0))/NW),
        gross_med=float(np.median(gross)),cost_med=float(np.median(cost)),maxdd_med=float(np.median(1-mn)),maxdd_p99=float(np.quantile(1-mn,.99)),
        brk_steps=brk_steps,brk_path_frac=None,counts=cnt,weeks=NW,
        comp_med={k:float(np.median(v)) for k,v in comp.items()},comp_mean={k:float(v.mean()) for k,v in comp.items()},
        fg_reserve_share=float(cnt['FLOOR_GUARD_RESERVE']/max(1,sum(cnt[k] for k in ('STOP_LOSS','FLOOR_GUARD','FLOOR_GUARD_RESERVE','HORIZON_EXIT')))),
        h21_cyc=float((wk>=21).all(axis=0).mean()),minwk_med=float(np.median(wk.min(0))),
        per_path_dd=(1-mn).tolist(),per_path_net=net.tolist(),net_p05=float(np.quantile(net,.05)),net_p95=float(np.quantile(net,.95)))
    out['r2']=dict(lk_time_mean=float(lk_time.mean()),lk_opp_pooled=float(rj.sum()/max(1,ev.sum())),
        rej_decomp=dict(gran_only=float(rjG.sum()),rules_only=float(rjR.sum()),gran_and_rules=float(rjGR.sum()),other=float(rjO.sum()),evals=float(ev.sum()),rejects=float(rj.sum())),
        code_hist={REJ[i] if i<len(REJ) else str(i):int(codeh[i]) for i in range(16) if codeh[i]},
        blk_class=dict(gran=int((blk_cls==0).sum()),rules=int((blk_cls==1).sum()),mixed=int((blk_cls==2).sum())))
    out['r2_per_path']=dict(ev=ev.tolist(),rj=rj.tolist(),blk_t=blk_t.tolist(),h21=h21.astype(int).tolist(),gross=gross.tolist(),cost=cost.tolist())
    if log:
        if L_dec: L_dec=(np.concatenate([a for a,_,_ in L_dec]),np.concatenate([b for _,b,_ in L_dec]),np.concatenate([c for _,_,c in L_dec]))
        else: L_dec=(np.zeros(0,np.int64),np.zeros(0,np.int8),np.zeros(0))
        out.update(L_dec=L_dec,REJ=REJ,L_cl=L_cl,per_path=dict(net=net.tolist(),mn=mn.tolist(),blk=blk.tolist(),wk=wk.sum(0).tolist(),h21=h21.tolist(),blk_t=blk_t.tolist(),gross=gross.tolist(),cost=cost.tolist()))
    return out
