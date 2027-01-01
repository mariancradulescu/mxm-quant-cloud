"""Teste R2 pentru invarianții I1–I9 și mutanții M1–M7.
Scrise după preînregistrarea e4db66ff și A1 3a38e07c. Nu modifică modelul sau ablate.py.
"""
import os, sys, json, math, hashlib, time, types, copy, traceback
import numpy as np

ROOT = "/workspace/mxm-work/r2-risk"
PRE = ROOT + "/pre"
MODEL = ROOT + "/code/r2_model.py"
AGG = "/workspace/mxm-work/r0-feasibility/v2/aggregates_proxy_central2.json"
SRC = open(MODEL, encoding="utf-8").read()
PAR = json.load(open(ROOT + "/r2_params_exante.json"))
PC = {(c["symbol"], c["horizon"]): c for c in PAR["cells"]}
SEED = 20261231
TOL = 1e-8

def sha(p):
    return hashlib.sha256(open(p, "rb").read()).hexdigest()

def replace(src, old, new, count=1):
    n = src.count(old)
    if n != count:
        raise RuntimeError(f"edit count {n}, expected {count}: {old!r}")
    return src.replace(old, new)


def instrument(src):
    def add(prefix, hook, mode="after", count=1):
        nonlocal src
        ls = src.splitlines(keepends=True)
        found = [i for i, l in enumerate(ls) if l.strip().startswith(prefix)]
        if len(found) != count:
            raise RuntimeError(f"hook {prefix!r}: {len(found)}")
        for i in reversed(found):
            ind = ls[i][:len(ls[i]) - len(ls[i].lstrip())]
            h = f"{ind}_H({hook!r},locals())" + "\n"
            ls.insert(i + (1 if mode == "after" else 0), h)
        src = "".join(ls)

    add("N=col('N'); Mg=col('M')", "setup")
    add("for t,(Xo,Xc) in enumerate(gen):", "unused", count=0) if False else None
    # prima linie din bucla temporală
    add("Ro=Xo/ent; Rc=Xc/ent", "step", "before")
    add("if A['r1']=='keep': floor=0.72*Pk", "unused", count=0) if False else None
    add("S=np.where(op&~mand,W,0.0).sum(0)", "guard_wcl")
    add("while nc.any():", "guard_start", "before")
    add("pu=WCLM*((c_['stop']+SLIPF)", "admit_pre")
    add("adm=(code==0)|(code==8)", "decision")
    add("nb=(op.sum(0)==0)&(~blk)", "end")
    add("np.maximum(Pk,E,out=Pk)", "observe_inner", "before")
    src=src.replace("_H('observe_inner',locals())","_H('observe',dict(__import__('sys')._getframe(1).f_locals,E=E))")
    add("g=np.where(mask,vol*(price-1.0)*N,0.0)", "close", "before")
    return src

def load(src, name="r2_test"):
    m = types.ModuleType(name)
    m.__file__ = MODEL
    m.__dict__["_H"] = lambda tag, loc: CURRENT(tag, loc)
    exec(compile(src, MODEL, "exec"), m.__dict__)
    return m

CURRENT = lambda tag, loc: None

class Recorder:
    def __init__(self, limit=None):
        self.ev = {}
        self.counts = {}
        self.limit = limit
    def __call__(self, tag, L):
        self.counts[tag] = self.counts.get(tag, 0) + 1
        if self.limit and tag in self.limit and self.counts[tag] > self.limit[tag]:
            return
        keys = {
          "setup": ["geff","N","cRT","cs","hs"],
          "step": ["t"],
          "guard_wcl": ["t","mand","op","slp","Rc","stp","W","geff","vol","dist","N","cRT"],
          "guard_start": ["t","nc","E","S","floor","Pk","live","vol","asd","a1","a2"],
          "admit_pre": ["t","j","pu","room","floor","E","Pk","S","c_","cand"],
          "decision": ["t","j","adm","code","v","E","Pk","S","floor","c_","cand","pu","uF","room","op","vol","badF","rest"],
          "end": ["t","op","blk","B","Pk","E","mn","Xc","ent","vol","N","cRT","BA1","BA2","Pk"],
          "observe": ["t","Pk","mn","E","B","op","vol","Rc","N","cRT"],
          "close": ["t","mask","reason"],
        }[tag]
        d = {}
        for k in keys:
            if k in L:
                v = L[k]
                if isinstance(v, np.ndarray):
                    d[k] = v.copy()
                elif isinstance(v, (int,float,np.number,str,bool)):
                    d[k] = v
                elif k in ("cs","c_"):
                    d[k] = v
        self.ev.setdefault(tag, []).append(d)

BASE = load(SRC, "r2_base")
BM = BASE.Model(AGG)

def clean(r):
    return {k:v for k,v in r.items() if k not in ("secs",)}

def same(a,b):
    if isinstance(a,np.ndarray) or isinstance(b,np.ndarray):
        a=np.asarray(a); b=np.asarray(b)
        return a.shape==b.shape and a.dtype==b.dtype and a.tobytes()==b.tobytes()
    if isinstance(a,dict) and isinstance(b,dict):
        return a.keys()==b.keys() and all(same(a[k],b[k]) for k in a)
    if isinstance(a,(list,tuple)) and isinstance(b,(list,tuple)):
        return len(a)==len(b) and all(same(x,y) for x,y in zip(a,b))
    if isinstance(a,float) and isinstance(b,float):
        return np.float64(a).tobytes()==np.float64(b).tobytes()
    return a==b

def cfg(arm="KEEP", **kw):
    d=dict(hset=("D1",),lot=0.1,p=None,IC=0.20,rule="core",arm=arm,weeks=1)
    d.update(kw)
    return d

def select_cells(k=3, H="D1"):
    cs=[c for c in BM.CELLS if c["H"]==H]
    # celule cu coadă de gap, în ordinea fixă a agregatului
    cs=[c for c in cs if c["gp"] is not None and c["gp"]["kind"]!="FLASH_15M_PROXY"]
    return [dict(c) for c in cs[:k]]

class Fixture:
    """Model mic, cu un generator controlat sau cu generatorul original."""
    def __init__(self, mod, cells=None, tape=None):
        self.mod=mod
        self.base=mod.Model.__new__(mod.Model)
        self.base.__dict__.update(BM.__dict__)
        self.base.CELLS=copy.deepcopy(cells if cells is not None else BM.CELLS)
        self.custom=tape
        self.AG=self.base.AG
        self.RHO=self.base.RHO
    def select(self,c): return self.base.select(c)
    def tape(self,cs,IC,n,seed,T):
        if self.custom is None:
            yield from self.base.tape(cs,IC,n,seed,T=T)
        else:
            for t in range(T):
                a,b=self.custom(t)
                yield np.full((len(cs),n),a,float), np.full((len(cs),n),b,float)

def run(mod, c, n=3, cells=None, tape=None, record=True, log=False):
    global CURRENT
    rec=Recorder()
    CURRENT=rec
    try:
        r=mod.vec_sim(Fixture(mod,cells,tape),c,n,SEED,log=log)
    finally:
        CURRENT=lambda tag,loc:None
    return r,rec.ev

def flat(t): return 1.0,1.0

def survival(x,p,stress=True):
    u=p["u"]; b=p["beta"]; xi=p["xi_S"] if stress else p["xi_P"]
    if x<=u: return 1.0
    if x>=0.30: return 0.0
    z=1+xi*(x-u)/b
    if z<=0: return 0.0
    if abs(xi)<1e-9: return math.exp(-(x-u)/b)
    return z**(-1/xi)

def check(cond,msg):
    if not cond: raise AssertionError(msg)

def close(a,b,tol=1e-8):
    return bool(np.allclose(a,b,rtol=tol,atol=tol,equal_nan=False))


def I1(M=None):
    M=M or load(SRC)
    sys.path.insert(0,"/workspace/mxm-work/r0-feasibility/v2/tau")
    import tau_model as T
    cells=select_cells(3)
    a=M.vec_sim(Fixture(M,cells),dict(hset=("D1",),lot=.1,p=None,IC=.20,rule="core",weeks=1),8,SEED)
    b=M.vec_sim(Fixture(M,cells),cfg("KEEP",r1="keep",r2="keep",r3="keep",r4="keep",r5="keep"),8,SEED)
    tf=T.Model.__new__(T.Model); tf.__dict__.update(BM.__dict__); tf.CELLS=copy.deepcopy(cells)
    c=T.vec_sim(tf,dict(hset=("D1",),lot=.1,p=None,IC=.20,rule="core"),8,SEED) if T.WEEKS==1 else None
    old=T.WEEKS
    try:
        # tau_model folosește WEEKS global; comparația se face pe același orizont scurt.
        T.WEEKS=1
        tm_tape=tf.tape
        def short_tape(cs,IC,n,seed,T=None):
            return BM.__class__.tape(BM,cs,IC,n,seed,T=30)
        tf.tape=short_tape
        c=T.vec_sim(tf,dict(hset=("D1",),lot=.1,p=None,IC=.20,rule="core"),8,SEED)
    finally:
        T.WEEKS=old
    check(same(a,b),"KEEP implicit diferă de KEEP explicit")
    diffs=[k for k in c if k not in ("brk_path_frac",) and not same(c[k],a.get(k))]
    check(not diffs,f"KEEP diferă de tau_model: {diffs}")
    check(a["counts"]["ADMIT"]>0,"nici o admitere în test")
    return dict(paths=8,weeks=1,admits=a["counts"]["ADMIT"],compared_fields=len(c)-1)

def I2(M=None):
    src=SRC
    src=replace(src,"            else: floor=0.70*Pk\n","            else: floor=0.72*Pk\n")
    src=replace(src,"            elif A['r1']=='elim': floor=0.70*Pk","            elif A['r1']=='elim': floor=0.72*Pk")
    F=load(src)
    cells=select_cells(3)
    a,_=run(load(SRC),cfg("KEEP"),n=8,cells=cells,record=False)
    b,_=run(F,cfg("R1-ELIM"),n=8,cells=cells,record=False)
    d,_=run(load(SRC),cfg("R1-ELIM"),n=8,cells=cells,record=False)
    keys=[k for k in a if k not in ("arm","arm_flags","r2","r2_per_path")]
    diffs=[k for k in keys if not same(a[k],b[k])]
    check(not diffs,f"R1-ELIM cu 0,72 diferă de KEEP: {diffs}")
    return dict(paths=8,weeks=1,identical_fields=len(keys),
                unforced_r1_elim_differs=not same(a["per_path_net"],d["per_path_net"]))

def runI(M,c,n=2,cells=None,tape=None,log=False):
    return run(M,c,n=n,cells=cells,tape=tape,log=log)

def I3(M):
    cells=select_cells(3)
    for c in cells: c["factor"]="FX"
    # Frontieră dezactivată numai în fixture, pentru a face vizibil plafonul de factor.
    c0=cfg("KEEP",frontier=False,lot=.01,IC=.30)
    base,eb=run(M,c0,cells=cells,tape=flat)
    r,e=run(M,dict(c0,arm="R2-ELIM"),cells=cells,tape=flat)
    fk=base["r2"]["code_hist"].get("REJECT_FACTOR_CAP",0)
    fr=r["r2"]["code_hist"].get("REJECT_FACTOR_CAP",0)
    check(fk>0,"controlul KEEP nu a activat FACTOR_CAP")
    check(fr==0,f"R2-ELIM produce {fr} respingeri FACTOR_CAP")
    # Verificare dinamică: linia care calculează uFactor peste factor nu trebuie executată.
    return dict(keep_factor_cap=fk,r2_elim_factor_cap=fr,r2_elim_admits=r["counts"]["ADMIT"])

def I4(M):
    cells=select_cells(3)
    cells += [dict(c) for c in BM.CELLS if c["sym"] in ("UK100","BTCUSD") and c["H"]=="D1"]
    out={}
    for arm in ("R3-ELIM","R3-REPL"):
        r,e=run(M,cfg(arm,lot=.01),cells=cells,tape=flat)
        s=e["setup"][0]
        checked=0
        for j,c in enumerate(s["cs"]):
            p=PC[(c["sym"],c["H"])]
            if arm=="R3-ELIM":
                expected=0.0
            else:
                xi=p["xi_P"]; u=p["u"]; b=p["beta"]
                g=u+(b*math.log(100) if abs(xi)<1e-9 else b/xi*(100**xi-1))
                if abs(xi)<1e-9: g=u+b*math.log(100)
                g=min(.30,g)
                check(close(g,p["x99_P"]),f"q99 diferă de parametri pentru {c['sym']}")
                expected=PAR["m_star"]*p["x99_P"]
            actual=float(s["geff"][j,0])
            check(close(actual,expected),f"{arm} {c['sym']}: geff={actual}, așteptat={expected}")
        for d in e.get("admit_pre",[]):
            c=d["c_"]; p=PC[(c["sym"],c["H"])]
            g=0.0 if arm=="R3-ELIM" else PAR["m_star"]*p["x99_P"]
            base=(c["stop"]+M.SLIPF)*c["N"]
            check(close(d["pu"],base+c["N"]*g+c["c"]*1e-4*c["N"]),f"{arm}: WCL la admitere incorect")
            checked+=1
        gw=0
        for d in e.get("guard_wcl",[]):
            expected=np.zeros_like(d["W"])
            for j,c in enumerate(s["cs"]):
                p=PC[(c["sym"],c["H"])]
                g=0.0 if arm=="R3-ELIM" else PAR["m_star"]*p["x99_P"]
                expected[j]=d["vol"][j]*((d["dist"][j]+d["slp"][j])*c["N"]+d["Rc"][j]*c["N"]*g)+d["vol"][j]*d["cRT"][j,0]/2
            expected=np.where(d["op"],expected,0)
            check(close(d["W"],expected),f"{arm}: WCL la protecție incorect")
            gw+=1
        check(checked>0 and gw>0,"WCL neverificat")
        out[arm]=dict(admission_checks=checked,guard_checks=gw)
    return out

def I5(M):
    cells=select_cells(1)
    out={}
    for arm in ("R4-ELIM","R4-REPL"):
        r,e=run(M,cfg(arm,lot=.01),cells=cells,tape=lambda t:(1.0,1.0) if t==0 else (1.10,1.10))
        out[arm]=dict(default_reserve_closes=r["counts"]["FLOOR_GUARD_RESERVE"])
        if arm=="R4-ELIM":
            check(r["counts"]["FLOOR_GUARD_RESERVE"]==0,"R4-ELIM închide pentru rezervă")

    # Praguri de slippage controlate, de ambele părți ale formulei preînregistrate.
    old=M.SLIPF
    checks=0; mandatory=0; nonmandatory=0
    try:
        cell=cells[0]; stop=cell["stop"]
        for slip in (0.0,1e-5,2e-5,0.5*0.001*stop,1.1*0.001*stop,5e-5):
            M.SLIPF=slip
            for price in (1.0,1.10,1.01):
                tape=lambda t,price=price:(1.0,1.0) if t==0 else (price,price)
                r,e=run(M,cfg("R4-REPL",lot=.01,weeks=1),n=1,cells=cells,tape=tape)
                initial_expected=slip < max(2e-5*1.0,.001*stop)
                for d in e.get("guard_wcl",[]):
                    exp=d["op"] & (d["slp"] < np.maximum(2e-5*d["Rc"],.001*np.abs(1.0-d["stp"])))
                    check(np.array_equal(d["mand"],exp),f"R4-REPL rezervă incorectă: slip={slip}, price={price}, t={d['t']}")
                    checks+=int(d["op"].sum())
                    mandatory+=int(exp.sum()); nonmandatory+=int((d["op"]&~exp).sum())
        # R4-ELIM și cu slippage zero
        M.SLIPF=0.0
        r,e=run(M,cfg("R4-ELIM",lot=.01),n=1,cells=cells,tape=lambda t:(1.0,1.0) if t==0 else (1.1,1.1))
        check(r["counts"]["FLOOR_GUARD_RESERVE"]==0,"R4-ELIM închide rezerva cu slippage zero")
    finally:
        M.SLIPF=old
    keep,_=run(M,cfg("KEEP",lot=.01),n=1,cells=cells,tape=lambda t:(1.0,1.0) if t==0 else (1.10,1.10))
    check(keep["counts"]["FLOOR_GUARD_RESERVE"]>0,"controlul KEEP nu a închis poziția profitabilă")
    check(mandatory>0 and nonmandatory>0,"nu au fost acoperite ambele ramuri R4-REPL")
    out.update(repl_position_checks=checks,mandatory=mandatory,nonmandatory=nonmandatory,
               keep_control_reserve_closes=keep["counts"]["FLOOR_GUARD_RESERVE"])
    return out

def hazard(L, stress=True):
    # L conține pozițiile existente înainte de admitere.
    E=L["E"]; Pk=L["Pk"]
    return E-0.70*Pk

def I6(M):
    checked=0; max_ratio=0.0; tau_rejects=0
    cells=select_cells(3)
    for arm in ("R2-REPL","MM"):
      for lot in (.01,.1):
        r,e=run(M,cfg(arm,lot=lot,IC=.30),n=2,cells=cells)
        cs=e["setup"][0]["cs"]
        tau_rejects += r["r2"]["code_hist"].get("REJECT_TAU_BUDGET",0)
        for d in e.get("decision",[]):
            for pth in np.nonzero(d["adm"])[0]:
                R=float(d["E"][pth]-.70*d["Pk"][pth])
                total=0.0
                positions=[(j,float(d["vol"][j,pth])) for j in range(len(cs)) if d["op"][j,pth]]
                positions.append((int(d["j"]),float(d["v"][pth])))
                for j,v in positions:
                    c=cs[j]; p=PC[(c["sym"],c["H"])]
                    lam=min(1.0,p["pi"]*min(1.0,2*p["zeta_u"]))/{ "H4":1,"H8":2,"D1":6 }[c["H"]]
                    check(close(lam,p["lambda_step_S"]),"lambda STRESS diferă")
                    x=R/(v*c["N"]) if v>0 else math.inf
                    total += .5*lam*survival(x,p,True)
                ratio=total/PAR["h_star_per_step"]
                max_ratio=max(max_ratio,ratio); checked+=1
                check(total <= PAR["h_star_per_step"]*(1+1e-9)+1e-15,
                      f"{arm}: Σh={total:.6g} > h*={PAR['h_star_per_step']:.6g}")
    check(checked>0,"nicio admitere verificată")

    # Scenariu sintetic: un singur instrument, frontieră și marje relaxate în fixture,
    # pentru ca bugetul τ să fie constrângerea activă.
    c=select_cells(1)[0]
    c["M"]=1e-6
    p=PC[(c["sym"],c["H"])]
    # mărește frecvența astfel încât ambele distribuții să conteze
    fixture, oldpc = None, M.PCELL
    altered=dict(oldpc)
    q=dict(p); q["lambda_step_S"]=p["lambda_step_S"]*20
    altered[(c["sym"],c["H"])]=q
    M.PCELL=altered
    try:
      r,e=run(M,cfg("R2-REPL",lot=.0001,IC=.30,frontier=False),n=1,cells=[c],tape=flat)
      d=e["decision"][0]
      if d["adm"][0]:
        v=float(d["v"][0]); R=float(d["E"][0]-.7*d["Pk"][0])
        h=.5*q["lambda_step_S"]*survival(R/(v*c["N"]),q,True)
        check(h<=PAR["h_star_per_step"]*(1+1e-9)+1e-15,f"fixture τ: h={h:.6g} > h*")
        checked+=1; max_ratio=max(max_ratio,h/PAR["h_star_per_step"])
    finally:
        M.PCELL=oldpc
    # Fixture controlat cu pericol pozitiv: poziții pentru care pragul τ este activ.
    positive=0
    c=dict(select_cells(1)[0]); c["M"]=1e-6; c["N"]=1000.0
    p=PC[(c["sym"],c["H"])]; oldpc=M.PCELL
    try:
      for lam in (0.001,0.01,0.1,1.0):
        q=dict(p); q["lambda_step_S"]=lam
        altered=dict(oldpc); altered[(c["sym"],c["H"])]=q; M.PCELL=altered
        for arm in ("R2-REPL","MM"):
          rr,ee=run(M,cfg(arm,lot=.1,IC=.30,frontier=False,r2="repl",r3="elim"),n=1,cells=[c],tape=flat)
          d=ee["decision"][0]
          if d["adm"][0]:
            v=float(d["v"][0]); R=float(d["E"][0]-.7*d["Pk"][0])
            h=.5*lam*survival(R/(v*c["N"]),q,True)
            check(h<=PAR["h_star_per_step"]*(1+1e-9)+1e-15,f"fixture τ pozitiv: h={h:.6g} > h*")
            checked+=1; max_ratio=max(max_ratio,h/PAR["h_star_per_step"])
            if h>0: positive+=1
    finally:
        M.PCELL=oldpc
    check(positive>0,"fixture fără pericol τ pozitiv")
    return dict(admissions_checked=checked,positive_hazard_checks=positive,max_sum_h_over_hstar=max_ratio,tau_rejections=tau_rejects,
                scope="R2-REPL și MM; celelalte brațe nu folosesc bugetul τ")

def I7(M):
    checks=0; empty_end=0; guard=0
    cells=select_cells(3)
    for arm in ("R1-REPL","MM"):
      r,e=run(M,cfg(arm,lot=.1,IC=.30),n=3,cells=cells)
      for d in e.get("admit_pre",[]):
          check(bool(np.all(d["floor"] >= .70*d["Pk"]-1e-9)),f"{arm}: L_t < 0,70·Peak la admitere")
          checks += len(d["floor"])
      for d in e.get("guard_start",[]):
          live=d["live"]
          aa=np.where(live,d["vol"]*d["asd"],0.)
          a1=aa.sum(0); a2=(aa*aa).sum(0)
          B=PAR["z_lag"]*np.sqrt((1-PAR["rho_bar"])*a2+PAR["rho_bar"]*a1*a1)
          Lt=.70*d["Pk"]+B
          expected=(d["E"]-d["S"]<=Lt)&live.any(0)
          check(bool(np.all(d["floor"]>=.70*d["Pk"]-1e-9)),"floor global sub 0,70·Peak")
          check(np.array_equal(d["nc"],expected),f"{arm}: oprirea globală nu folosește L_t = 0,70·Peak + B_t la t={d['t']}")
          guard+=1
      for d in e.get("end",[]):
          empty=d["op"].sum(0)==0
          if empty.any():
              b=M.__dict__  # funcția bbook este locală; valorile acumulate sunt citite mai jos
              check(bool(np.all(d["BA1"][empty]==0) and np.all(d["BA2"][empty]==0)),"carte goală cu risc nenul")
              empty_end+=int(empty.sum())
    # Cartea goală, printr-un pas controlat: la primul pas nu există poziții.
    c=select_cells(1)
    r,e=run(M,cfg("MM",lot=.01),n=1,cells=c,tape=flat)
    d=e["decision"][0]
    th=float(d["floor"][0]-.70*d["Pk"][0])
    cc=d["c_"]; v=float(d["v"][0])
    sd=cc["sd"]/math.sqrt(cc["hs"])*1e-4*cc["N"]
    expected=PAR["z_lag"]*abs(.01*sd)
    check(close(th,expected),f"B_t la prima admitere {th} != {expected}")
    # Cartea goală, starea inițială efectivă: tampon calculat prin funcția internă a modelului.
    initial=[]
    def capture(frame,event,arg):
        if event=="call" and frame.f_code.co_name=="observe" and not initial:
            f=frame.f_locals
            loc=frame.f_back.f_locals
            bb=loc["bbook"]
            initial.append(dict(open=int(loc["op"].sum()),buffer=float(bb(np.zeros(1),np.zeros(1))[0])))
        return None
    sys.setprofile(capture)
    try:
        M.vec_sim(Fixture(M,c,flat),cfg("MM",lot=.01),1,SEED)
    finally:
        sys.setprofile(None)
    check(bool(initial) and initial[0]["open"]==0 and initial[0]["buffer"]==0.0,"B_t inițial nu este 0 pentru cartea goală")
    empty_end+=1
    return dict(admission_state_checks=checks,global_stop_checks=guard,empty_book_checks=empty_end,initial_empty_book=initial[0])

def roundtrip(t):
    if t==0: return 1.0,1.0
    if t==1: return .997,.997
    return 1.0,1.0

def I8(M):
    c=select_cells(1)[0]
    c["stop"]=.025
    c["M"]=1e-6
    # poziție mare controlată prin sizing; folosim un volum standard și scalăm noționalul
    c["N"]=10000.0
    r,e=run(M,cfg("KEEP",lot=.1,IC=.30,frontier=False,r2="elim",r1="elim",r3="elim"),n=1,cells=[c],tape=roundtrip)
    # DD calculat independent din observațiile marcate la piață.
    peak=300.0; minimum=1.0; prev=300.0; floating_seen=False
    for d in e.get("observe",[]):
        E=float(d["E"][0])
        floating=float(np.where(d["op"],d["vol"]*(d["Rc"]-1)*d["N"]-d["vol"]*d["cRT"],0).sum()) if True else 0
        if d["op"].any() and abs(E-float(d["B"][0]))>1e-9:
            floating_seen=True
            check(close(E,float(d["B"][0])+floating),"equity nu include flotantul")
        peak=max(peak,E); minimum=min(minimum,E/peak)
    check(floating_seen,"fixture fără poziție flotantă")
    dd=float(r["per_path_dd"][0])
    check(close(dd,1-minimum),f"DD={dd}, DD independent={1-minimum}")
    check(dd>0,"DD nul deși există pierdere flotantă")

    observations=0
    r2,e2=run(M,cfg("MM",lot=.1,IC=.30),n=3,cells=select_cells(3))
    prev=np.full(3,300.0)
    independent=np.full(3,300.0)
    mn=np.ones(3)
    for d in e2.get("observe",[]):
        p=np.asarray(d["Pk"])
        check(bool(np.all(p>=prev-1e-10)),"Peak nu este monoton")
        independent=np.maximum(independent,d["E"]); mn=np.minimum(mn,d["E"]/independent)
        prev=np.maximum(p,d["E"]); observations+=1
    check(close(np.asarray(r2["per_path_dd"]),1-mn),"DD MM diferă de calculul independent")

    ag=json.load(open(AGG))
    check(ag.get("oos_rows_used")==0,"oos_rows_used diferit de 0")
    # Modelul respinge explicit datele OOS.
    import tempfile
    rejected=False
    ag["oos_rows_used"]=1
    with tempfile.NamedTemporaryFile("w",suffix=".json",delete=False,dir=PRE) as f:
        json.dump(ag,f); name=f.name
    try:
        try: M.Model(name)
        except AssertionError: rejected=True
    finally:
        os.unlink(name)
    check(rejected,"modelul nu respinge oos_rows_used != 0")
    return dict(floating_dd=dd,final_net=r["per_path_net"][0],observations=observations,
                oos_rows_seen=0,oos_input_rejected=rejected)

def I9(M=None):
    src=replace(SRC,"cand=(~op[j])&(~blk)","cand=(~op[j]).copy()")
    F=load(instrument(src),"r2_no_shortcut")
    O=load(instrument(SRC),"r2_original_i9")
    arms=dict(BASE.ARMS)
    for k in range(1,6):
        arms[f"LOO-R{k}"]=dict(r1="repl",r2="repl",r3="repl",r4="repl",r5="repl")
        arms[f"LOO-R{k}"][f"r{k}"]="keep"
    out={}
    for arm,flags in arms.items():
        F.ARMS[arm]=flags; O.ARMS[arm]=flags
        F.SPW=8; O.SPW=8
        c=select_cells(1)[0]
        c["stop"]=.025
        # Prima intrare este permisă; după o pierdere, marja blochează reintrarea.
        c["M"]=149.0
        c["N"]=1000.0
        def tape(t):
            if t==0: return 1.,1.
            if t==1: return .94,.94
            return 1.,1.
        cc=cfg(arm,lot=1,IC=.30,frontier=False,weeks=1)
        # frontier=False este suprascris doar... configurarea este citită inițial și păstrată
        # dacă R5 nu schimbă frontier; R5-ELIM o dezactivează oricum.
        r,e=run(F,cc,n=100,cells=[c],tape=tape,log=True)
        orig,_=run(O,cc,n=100,cells=[c],tape=tape,record=False,log=True)
        bt=np.asarray(r["per_path"]["blk_t"])
        blocked=int((bt>=0).sum())
        ids,codes,vs=r["L_dec"]
        J=len(e["setup"][0]["cs"])
        paths=ids%100
        ts=(ids//100)//J
        after=(bt[paths]>=0)&(ts>bt[paths])
        admins=int((((codes==0)|(codes==8))&after).sum())
        out[arm]=dict(blocked_paths=blocked,continued_evaluations=int(after.sum()),admissions_after_block=admins,
                      original_blocked_paths=int((np.asarray(orig["per_path"]["blk_t"])>=0).sum()))
        check(blocked==100,f"{arm}: doar {blocked}/100 căi blocate în fixture: {out[arm]}")
        check(admins==0,f"{arm}: {admins} admiteri după blocaj fără scurtătură")
        check(np.array_equal(bt,np.asarray(orig["per_path"]["blk_t"])),f"{arm}: momentele blocajului diferă")
    return out

# ---------------------------------------------------------------------------
# Teste specifice pentru limita strictă și pentru costuri (M3, M4).

def boundary(M):
    """Extrase din codul instrumentat, verificate pe egalitate exactă.
    Prereg 4.1: admitere dacă E − ΣWCL − WCL_nou > L_t (strict)."""
    ls=SRC
    # Executăm instrucțiunile reale din modulul testat.
    src=M._source
    lines=src.splitlines()

    def grab(pred):
        z=[l.strip() for l in lines if pred(l.strip())]
        if len(z)!=1: raise RuntimeError(f"boundary extraction: {len(z)} {z}")
        return z[0]

    # Blocul de admitere MM / R1-REPL.
    i=next(i for i,l in enumerate(lines) if l.strip()=="fl2=0.70*Pk+bbook(BA1+v*asd[j,0],BA2+(v*asd[j,0])**2)")
    block=[]
    for k in range(i,len(lines)):
        l=lines[k]
        if l.strip().startswith("elif A['r1']"): break
        block.append(l.strip())
    ev_results={}
    for delta in (-1.0,0.0,1.0):
        env=dict(M.__dict__)
        env.update(np=np,Pk=np.array([300.]),BA1=np.zeros(1),BA2=np.zeros(1),v=np.array([0.]),
                   asd=np.zeros((1,1)),j=0,S=np.zeros(1),wnew=np.zeros(1),
                   E=np.array([210.+delta]),bbook=lambda a,b: np.zeros(1))
        exec("\n".join(block),env)
        rejected=bool(np.asarray(env["badF"])[0])
        check(rejected==(delta<=0),f"limită strictă R1-REPL la delta={delta}: rejected={rejected}")
        ev_results[str(delta)]="reject" if rejected else "admit"

    # R1-ELIM: aceeași limită strictă la L_t.
    el=grab(lambda l:l.startswith("else: badF=E-S-wnew"))
    expr=el.split("else: ",1)[1]
    for delta in (-1.,0.,1.):
        env=dict(np=np,E=np.array([210.+delta]),S=np.zeros(1),wnew=np.zeros(1),floor=np.array([210.]))
        exec(expr,env)
        rejected=bool(env["badF"][0])
        check(rejected==(delta<=0),f"limită strictă R1-ELIM la delta={delta}")
    return ev_results

def kelly_mm(M):
    cells=select_cells(2)
    checked=0; changed=False
    # Pentru a verifica și m*, folosim o valoare distinctă de 1 numai în fixture.
    old=M.M_STAR
    try:
      for ms in (PAR["m_star"],1.5):
        M.M_STAR=ms
        r,e=run(M,cfg("R3-REPL",lot=.01,IC=.30),n=2,cells=cells,tape=flat)
        for d in e.get("admit_pre",[]):
            c=d["c_"]; p=PC[(c["sym"],c["H"])]
            exp=(c["stop"]+M.SLIPF)*c["N"]+c["N"]*ms*p["x99_P"]+c["c"]*1e-4*c["N"]
            check(close(d["pu"],exp),f"R3-REPL WCL incorect cu m*={ms}")
        s=e["setup"][0]
        for d in e.get("guard_wcl",[]):
            for j,c in enumerate(s["cs"]):
                p=PC[(c["sym"],c["H"])]
                exp=d["vol"][j]*((d["dist"][j]+d["slp"][j])*c["N"]+d["Rc"][j]*c["N"]*ms*p["x99_P"])+d["vol"][j]*d["cRT"][j,0]/2
                exp=np.where(d["op"][j],exp,0)
                check(close(d["W"][j],exp),f"R3-REPL protecție WCL incorectă cu m*={ms}")

        r,e=run(M,cfg("MM",lot=.1,IC=.30),n=2,cells=cells,tape=flat)
        before={(d["t"],d["j"]):d for d in e.get("admit_pre",[])}
        for d in e.get("decision",[]):
            c=d["c_"]; p=PC[(c["sym"],c["H"])]
            exp=(c["stop"]+M.SLIPF)*c["N"]+c["N"]*ms*p["x99_P"]+c["c"]*1e-4*c["N"]
            check(close(d["pu"],exp),f"MM WCL incorect cu m*={ms}: {d['pu']} != {exp}")
            pre=before[(d["t"],d["j"])]
            edge=c["N"]*(c["gmu"]-c["c"])*1e-4
            sig=c["N"]*c["sd"]*1e-4
            room=pre["E"]-pre["floor"]
            with np.errstate(all="ignore"):
                expected=edge/((math.log(1/PAR["tau_A"])/(2*room))*sig*sig)
            active=d["cand"]
            check(bool(np.allclose(d["uF"][active],expected[active],rtol=1e-8,atol=1e-8)),
                  "MM: frontiera Kelly nu folosește room = E − L_t")
            check(bool(np.allclose(d["room"][active],room[active])), "MM: room diferit")
            checked+=int(active.sum())
    finally:
        M.M_STAR=old

    # MM cu R5 readus la Core (LOO-R5), pentru formula din prereg 4.8.
    M.ARMS["TEST-LOO5"]=dict(r1="repl",r2="repl",r3="repl",r4="repl",r5="keep")
    try:
        r,e=run(M,cfg("TEST-LOO5",lot=.1,IC=.30),n=1,cells=cells,tape=flat)
        for d in e.get("decision",[]):
            c=d["c_"]
            edge=c["N"]*(c["gmu"]-c["c"])*1e-4; sig=c["N"]*c["sd"]*1e-4
            with np.errstate(all="ignore"):
                expected=.8*edge/((M.LN20/(2*(d["E"]-d["floor"])))*sig*sig)
            a=d["cand"]
            check(bool(np.allclose(d["uF"][a],expected[a],rtol=1e-8,atol=1e-8)),"LOO-R5: Kelly room incorect")
    finally:
        del M.ARMS["TEST-LOO5"]
    check(checked>0,"nicio verificare Kelly")
    return dict(kelly_and_wcl_checks=checked)

GLOBAL_STOP = None
def global_stop(M):
    """Fixture controlat în care tamponul B_t decide oprirea globală."""
    c=select_cells(1)[0]
    c["stop"]=.025
    c["N"]=1000.
    # Verificarea I7 pe un traseu real și pe un traseu controlat.
    r,e=run(M,cfg("MM",lot=1,IC=.30),n=8,cells=select_cells(3))
    seen=0
    # Se caută stări în care cele două condiții diferă.
    differences=0
    for tape in (None, lambda t:(1.,1.) if t==0 else (.985,.985), lambda t:(1.,1.) if t==0 else (.98,.98)):
        rr,ee=run(M,cfg("MM",lot=.1,IC=.30,frontier=False,r2="elim"),n=4,cells=select_cells(3),tape=tape)
        for d in ee.get("guard_start",[]):
            live=d["live"]
            aa=np.where(live,d["vol"]*d["asd"],0.)
            a1=aa.sum(0);a2=(aa*aa).sum(0)
            B=PAR["z_lag"]*np.sqrt((1-PAR["rho_bar"])*a2+PAR["rho_bar"]*a1*a1)
            expected=(d["E"]-d["S"]<=.70*d["Pk"]+B)&live.any(0)
            without=(d["E"]-d["S"]<=.70*d["Pk"])&live.any(0)
            differences += int((expected!=without).sum())
            check(np.array_equal(d["nc"],expected),f"oprire globală fără B_t corect la t={d['t']}")
            seen+=1
    return dict(checks=seen,states_distinguishing_buffer=differences)

def global_stop_exact(M):
    """Execută ambele expresii reale ale opririi globale pe o stare de frontieră."""
    lines=M._source.splitlines()
    targets=[l.strip() for l in lines if l.strip() in (
        "nc=(E-S-bbook(a1,a2)<=floor)&live.any(0)",
    ) or (l.strip().startswith("nc=") and l.strip().endswith("&live.any(0)") and "bbook" in l)]
    # Identificăm inclusiv mutantul prin pozițiile cunoscute ale celor două instrucțiuni.
    original=SRC.splitlines()
    positions=[i for i,l in enumerate(original) if l.strip()=="nc=(E-S-bbook(a1,a2)<=floor)&live.any(0)"]
    check(len(positions)==2,"nu găsesc cele două expresii ale opririi globale")
    # Mutantul păstrează numărul de linii.
    lines=M._source.splitlines()
    check(len(lines)==len(original),"număr de linii schimbat")
    checked=0
    for i in positions:
        line=lines[i].strip()
        for excess,expected in ((-2.,False),(0.,True),(2.,True)):
            # B=4, floor=210; E-S = 214 - excess
            env=dict(np=np,E=np.array([214.-excess]),S=np.zeros(1),floor=np.array([210.]),
                     a1=np.ones(1),a2=np.ones(1),live=np.ones((1,1),bool),
                     bbook=lambda a,b:np.full(1,4.))
            exec(line,env)
            check(bool(env["nc"][0])==expected,f"oprire globală incorectă, linia {i+1}, excess={excess}")
            checked+=1
    return dict(boundary_checks=checked)


def edit_line(src, prefix, transform, count=1):
    lines=src.splitlines(keepends=True)
    ids=[i for i,l in enumerate(lines) if l.strip().startswith(prefix)]
    if len(ids)!=count: raise RuntimeError(f"mutation target {prefix!r}: {len(ids)}")
    for i in ids:
        new=transform(lines[i])
        if new==lines[i]: raise RuntimeError(f"mutation unchanged: {prefix}")
        lines[i]=new
    return "".join(lines)

def m1(s):
    return replace(s,
      "gl=np.array([p['lambda_step_S'] for p in pl]); gu_=np.array([p['u'] for p in pl]); gb_=np.array([p['beta'] for p in pl]); gx_=np.array([p['xi_S'] for p in pl])",
      "gl=np.array([min(1.0,p['pi']*p['zeta_u'])/HSTEP[p['horizon']] for p in pl]); gu_=np.array([p['u'] for p in pl]); gb_=np.array([p['beta'] for p in pl]); gx_=np.array([p['xi_P'] for p in pl])")

def m2(s):
    return replace(s,"nc=(E-S-bbook(a1,a2)<=floor)&live.any(0)",
                   "nc=(E-S<=floor)&live.any(0)",count=2)

def m3(s):
    s=replace(s,"badF=E-S-wnew<=fl2","badF=E-S-wnew<fl2")
    return replace(s,"else: badF=E-S-wnew<=floor","else: badF=E-S-wnew<floor")

def m4(s):
    return edit_line(s,"pu=WCLM*((c_['stop']+SLIPF)",
      lambda l:l.replace("+c_['c']*1e-4*c_['N']","+(M_STAR if A['r3']=='repl' else 1.0)*c_['c']*1e-4*c_['N']"))

def m5(s):
    return replace(s,"if FGMODE=='reserve_entry' or A['r4']=='repl': dist_r=np.abs(1.0-stp)",
                     "if FGMODE=='reserve_entry': dist_r=np.abs(1.0-stp)")

def m6(s):
    return edit_line(s,"uF=KF*edge/",
      lambda l:l.rstrip("\n").replace("((LNA/(2*room))", "((LNA/(2*((E-0.72*Pk) if cfg.get('arm') in ('MM','TEST-LOO5') else room)))")+"\n")

def m7(s):
    return replace(s,"c['geff_arm']=M_STAR*PCELL[(c['sym'],c['H'])]['x99_P']",
                     "c['geff_arm']=max(M_STAR*PCELL[(c['sym'],c['H'])]['x99_P'],c['floor_core'])")

def load_test(src,name):
    m=load(instrument(src),name)
    m._source=src
    return m

def supplementary_global(M):
    a=global_stop_exact(M)
    b=global_stop(M)
    return dict(exact=a,**b)

INVARIANTS={f"I{i}":globals()[f"I{i}"] for i in range(1,10)}
SUPP={"GLOBAL_STOP":supplementary_global,"BOUNDARY":boundary,"KELLY_WCL":kelly_mm}
MUTANTS=[
 ("M1","buget τ cu parametri PROXY în loc de STRESS",m1,["I6"]),
 ("M2","B_t aplicat doar la admitere, nu și la oprirea globală",m2,["GLOBAL_STOP","I7"]),
 ("M3","> înlocuit cu ≥ la condiția strictă de admitere (prereg 4.1)",m3,["BOUNDARY"]),
 ("M4","m* aplicat și la costuri",m4,["KELLY_WCL","I4"]),
 ("M5","R4-REPL cu distanța curentă",m5,["I5"]),
 ("M6","podeaua 0,72 rămasă în room-ul Kelly din MM",m6,["KELLY_WCL"]),
 ("M7","ĝ cu floor de clasă în R3-REPL",m7,["I4"]),
]

def atomic_json(path,obj):
    def conv(x):
        if isinstance(x,np.generic): return x.item()
        if isinstance(x,np.ndarray): return x.tolist()
        raise TypeError(type(x))
    tmp=path+".tmp"
    with open(tmp,"w",encoding="utf-8") as f:
        json.dump(obj,f,ensure_ascii=False,indent=2,default=conv)
        f.flush(); os.fsync(f.fileno())
    os.replace(tmp,path)

def execute(fn,M):
    t=time.time()
    try:
        detail=fn(M)
        return dict(status="PASS",detail=detail,secs=round(time.time()-t,2))
    except AssertionError as e:
        return dict(status="FAIL",error=str(e),traceback=traceback.format_exc(),secs=round(time.time()-t,2))
    except Exception as e:
        return dict(status="ERROR",error=repr(e),traceback=traceback.format_exc(),secs=round(time.time()-t,2))

def main():
    import difflib
    start=time.time()
    result=dict(written_after_prereg=True,
        prereg_sha256=sha("/workspace/mxm-work/resume-2026-12-24/team/quant-r2-minimal-risk-mechanism-prereg.md"),
        a1_sha256=sha("/workspace/mxm-work/resume-2026-12-24/team/quant-r2-minimal-risk-mechanism-prereg.A1.md"),
        model_sha256=sha(MODEL),aggregate_sha256=sha(AGG),params_sha256=sha(ROOT+"/r2_params_exante.json"),
        test_sha256=sha(__file__),seed=SEED,
        started=time.strftime("%Y-%m-%d %H:%M:%S %Z"),invariants={},supplementary={},mutants={})
    out=PRE+"/results.json"
    M=load_test(SRC,"baseline")

    # Instrumentarea nu trebuie să schimbe rezultatul.
    cells=select_cells(2)
    a=BASE.vec_sim(Fixture(BASE,cells),cfg("MM",lot=.1),4,SEED)
    b,_=run(M,cfg("MM",lot=.1),n=4,cells=cells)
    result["instrumentation_identical"]=bool(same(a,b))
    print("instrumentation_identical",result["instrumentation_identical"],flush=True)

    selected=sys.argv[1:] 
    for group,fs in (("invariants",INVARIANTS),("supplementary",SUPP)):
        for name,fn in fs.items():
            if selected and name not in selected: continue
            result[group][name]=execute(fn,M)
            x=result[group][name]
            print(name,x["status"],x.get("error",x.get("detail")),x["secs"],flush=True)
            atomic_json(out,result)

    os.makedirs(PRE+"/mutants",exist_ok=True)
    alltests={**INVARIANTS,**SUPP}
    for name,desc,fn,killers in MUTANTS:
        if selected and name not in selected: continue
        try:
            ms=fn(SRC)
            open(PRE+f"/mutants/{name}.py","w",encoding="utf-8").write(ms)
            diff="".join(difflib.unified_diff(SRC.splitlines(True),ms.splitlines(True),fromfile="r2_model.py",tofile=name))
            open(PRE+f"/mutants/{name}.diff","w",encoding="utf-8").write(diff)
            MM=load_test(ms,name)
            checks={}
            for k in killers:
                checks[k]=execute(alltests[k],MM)
                if checks[k]["status"]=="FAIL": break
            killed=[k for k,v in checks.items() if v["status"]=="FAIL"]
            control_ok=all(result["invariants"].get(k,result["supplementary"].get(k,{})).get("status")=="PASS" for k in killed) if killed else False
            status="KILLED" if killed and control_ok else ("ERROR" if any(v["status"]=="ERROR" for v in checks.values()) else "SURVIVED")
            result["mutants"][name]=dict(description=desc,status=status,killed_by=killed,checks=checks,
                                         sha256=sha(PRE+f"/mutants/{name}.py"))
        except Exception as e:
            result["mutants"][name]=dict(description=desc,status="ERROR",error=repr(e),traceback=traceback.format_exc())
        x=result["mutants"][name]
        print(name,x["status"],x.get("killed_by"),
              {k:v.get("error") for k,v in x.get("checks",{}).items() if v["status"]!="PASS"},x.get("error",""),flush=True)
        atomic_json(out,result)

    result["model_sha256_after"]=sha(MODEL)
    result["all_pass"]=bool(result["instrumentation_identical"] and
        len(result["invariants"])==9 and len(result["mutants"])==7 and
        all(v["status"]=="PASS" for v in result["invariants"].values()) and
        all(v["status"]=="PASS" for v in result["supplementary"].values()) and
        all(v["status"]=="KILLED" for v in result["mutants"].values()) and
        result["model_sha256_after"]==result["model_sha256"])
    result["finished"]=time.strftime("%Y-%m-%d %H:%M:%S %Z")
    result["secs"]=round(time.time()-start,2)
    atomic_json(out,result)
    print("ALL_PASS",result["all_pass"],result["secs"],flush=True)
    return 0 if result["all_pass"] else 1

if __name__=="__main__":
    sys.exit(main())
