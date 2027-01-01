"""Test tehnic de reluare A2, în directoare temporare, numai pe KEEP cu căi puține.
Nu scrie în run/ al ablației și nu execută brațe de ablație."""
import os, sys, json, time, tempfile, subprocess, signal, glob, hashlib
import numpy as np

HERE=os.path.dirname(os.path.abspath(__file__))

def worker(mode,run,runner):
    os.environ["R2_RUN_DIR"]=run
    sys.path.insert(0,runner)
    import ablate as A
    points=[A.P("PL0","KEEP","PROXY","D1",.1,.20,8,1),
            A.P("PL0","KEEP","PROXY","D1",.1,.25,8,1),
            A.P("PL0","KEEP","STRESS","D1",.1,.20,8,1)]
    A.PHASES=("PL0",)
    A.plan=lambda ph: points if ph=="PL0" else []
    A.busy=lambda:None
    original=A.run_point
    count=0
    def wrapped(p,done):
        nonlocal count
        with open(run+"/calls.jsonl","a") as f:
            f.write(json.dumps(A.key(p))+"\n")
        count+=1
        if mode=="interrupt" and count==1:
            # Procesul este ucis în a doua unitate, înainte de a o termina.
            open(run+"/second-started","w").write("1")
            while True: time.sleep(.1)
        return original(p,done)
    # Pentru reluare după întrerupere, numără unitățile deja terminate.
    if mode=="interrupt":
        def interrupt(p,done):
            with open(run+"/calls.jsonl","a") as f: f.write(json.dumps(A.key(p))+"\n")
            if len(done)>=1:
                open(run+"/second-started","w").write("1")
                while True: time.sleep(.1)
            return original(p,done)
        A.run_point=interrupt
    else:
        A.run_point=wrapped
    return A.main(["PL0"])

def snapshot(run):
    out={}
    for f in sorted(glob.glob(run+"/ckpt/PL0-unit-*.json")):
        c=json.load(open(f)); r=c["record"]
        r={k:v for k,v in r.items() if k!="secs"}
        k=hashlib.sha256(r["key"].encode()).hexdigest()[:20]
        arr={}
        p=run+"/paths/"+k+".npz"
        if os.path.exists(p):
            with np.load(p) as z: arr={n:z[n].tobytes().hex()+str(z[n].shape)+str(z[n].dtype) for n in z.files}
        out[r["key"]]=dict(record=r,arrays=arr)
    return out

def calls(run):
    p=run+"/calls.jsonl"
    return [json.loads(l) for l in open(p)] if os.path.exists(p) else []

def main():
    runner=sys.argv[1] if len(sys.argv)>1 else os.path.abspath(os.path.join(HERE,"..","run"))
    with tempfile.TemporaryDirectory(prefix="r2-resume-") as tmp:
        ref=tmp+"/reference"; cut=tmp+"/interrupted"
        os.makedirs(ref);os.makedirs(cut)
        def cmd(mode,run): return [sys.executable,"-B",os.path.abspath(__file__),"--worker",mode,run,runner]
        subprocess.run(cmd("normal",ref),check=True,capture_output=True,text=True)
        p=subprocess.Popen(cmd("interrupt",cut),stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True)
        try:
            deadline=time.time()+120
            while not os.path.exists(cut+"/second-started"):
                if p.poll() is not None:
                    raise RuntimeError("proces oprit prematur: "+"".join(p.communicate()))
                if time.time()>deadline: raise RuntimeError("timeout")
                time.sleep(.05)
            p.kill(); p.wait()
        finally:
            if p.poll() is None: p.kill();p.wait()
        assert p.returncode==-signal.SIGKILL
        before=snapshot(cut)
        assert len(before)==1
        first=next(iter(before))
        cp=glob.glob(cut+"/ckpt/PL0-unit-*.json")[0]
        cp_before=open(cp,"rb").read()
        # Simulează și o linie JSONL ruptă la cădere.
        with open(cut+"/PL0.jsonl","ab") as f: f.write(b'{"broken":')
        subprocess.run(cmd("normal",cut),check=True,capture_output=True,text=True)
        resumed_calls=calls(cut)
        assert cp_before==open(cp,"rb").read()
        after=snapshot(cut)
        assert len(after)==3
        assert after==snapshot(ref),"reluarea diferă de rularea neîntreruptă"
        assert resumed_calls.count(first)==1,"unitatea terminată a fost recalculată"
        subprocess.run(cmd("normal",cut),check=True,capture_output=True,text=True)
        assert calls(cut)==resumed_calls,"a doua reluare a recalculat unități"
        lines=[json.loads(l) for l in open(cut+"/PL0.jsonl") if l.strip()]
        assert len(lines)==3 and len({x["key"] for x in lines})==3
        result=dict(status="PASS",killed_with="SIGKILL",completed_before_kill=1,
                    completed_after_resume=3,identical_to_uninterrupted=True,
                    first_unit_unchanged=True,truncated_journal_recovered=True,
                    second_resume_new_calculations=0,
                    runner_sha256=hashlib.sha256(open(runner+"/ablate.py","rb").read()).hexdigest(),
                    scope="fixture temporar; numai KEEP; 3 puncte × 8 căi × 1 săptămână")
        print(json.dumps(result,ensure_ascii=False,indent=2))
        return 0

if __name__=="__main__":
    if len(sys.argv)>1 and sys.argv[1]=="--worker":
        sys.exit(worker(sys.argv[2],sys.argv[3],sys.argv[4]))
    sys.exit(main())
