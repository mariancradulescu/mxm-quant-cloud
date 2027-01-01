"""Synthetic E2E for research.owner_primary_token_refresh on the SAME code path.

Fake provider (http.client-like connection), fake GitHub API (ruleset, refs,
environment secret metadata), real SecretWriter with a fake gh runner, fake
cTrader transport. No network, no real credentials, no workflow dispatch.
"""
import contextlib,copy,hashlib,io,json,os,re,tempfile,unittest
from pathlib import Path
from unittest import mock
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from . import owner_primary_token_refresh as R
from . import owner_readonly_auth
from .openapi_pair_transaction import Pair,READY,IN_FLIGHT
from .owner_oauth_claim_protection import RULESET_PATH
from .owner_openapi_pair_preflight import SafeError,REPO,ENV
from .test_owner_oauth_claim_protection import protected_ruleset
from .ctrader_proto import OpenApiMessages_pb2 as m, OpenApiModelMessages_pb2 as e

CANARY_OLD="CANARYOLD"
CANARY_NEW="CANARYNEW"
CANARY_CLIENT="CANARYCLIENT"
RUN="4242"
SHA="c"*40
ACCOUNT=987654321
_KEY=None

def app_key():
    global _KEY
    if _KEY is None:
        k=rsa.generate_private_key(public_exponent=65537,key_size=2048)
        _KEY=k.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption()).decode()
    return _KEY

def proof_receipt():
    return dict(Study="MXM_SYNTHETIC_PAIR_PREFLIGHT_V1",RunId=str(R.custody.PREFLIGHT_RUN),Revision=R.custody.PREFLIGHT_REV,
        Repository=REPO,Environment=ENV,SyntheticFirstWriteReadBack=True,SyntheticReplacementReadBack=True,
        FreshJobInjectionVerified=True,RepositoryExclusiveInstallationVerified=True,OfficialGitHubSecretWriteVerified=True,
        SyntheticCanaryRemoved=True,IndependentCleanupReadback=True,SameWriterRevalidated=True,
        RealPairWritten=False,RefreshConsumed=False,SourceRequests=0,Orders=0,CloudActivated=False)

class World:
    """Fake GitHub + secret store + provider + cTrader, with an event log."""
    def __init__(self,provider="success",scope=e.SCOPE_VIEW):
        self.events=[]
        self.secrets={R.CLIENT_ID:"client-"+CANARY_CLIENT,R.CLIENT_SECRET:"secret-"+CANARY_CLIENT+"-x",
            R.ACCESS:"access-"+CANARY_OLD+"-aaaaaaaaaaaa",R.REFRESH:"refresh-"+CANARY_OLD+"-rrrrrrrrrrrr",
            R.APP_KEY:app_key()}
        self.updated={n:"2026-11-07T12:45:46Z" for n in self.secrets}
        self.tick=0;self.refs={};self.ruleset=protected_ruleset()
        self.fail_write=set();self.fail_write_count={}
        self.provider=provider;self.provider_calls=0;self.provider_targets=[]
        self.scope=scope;self.sent=[];self.argv=[]
        self.new_access="nacc-"+CANARY_NEW+"-"+"A"*20;self.new_refresh="nref-"+CANARY_NEW+"-"+"B"*20
        self.proof_ok=True;self.installation_ok=True
    # ---- GitHub API
    def api(self,path,token,method="GET",body=None):
        self.events.append(("api",method,path))
        if path==RULESET_PATH:return copy.deepcopy(self.ruleset)
        if path=="/installation/token" and method=="DELETE":return {}
        tagp="/repos/"+REPO+"/git/ref/tags/"
        if path.startswith(tagp) and method=="GET":
            ref="refs/tags/"+path[len(tagp):]
            if ref not in self.refs:raise SafeError("GITHUB_API_HTTP_404")
            return dict(ref=ref,object=dict(type="commit",sha=self.refs[ref]))
        if path=="/repos/"+REPO+"/git/refs" and method=="POST":
            if body["ref"] in self.refs:raise SafeError("GITHUB_API_HTTP_422")
            self.refs[body["ref"]]=body["sha"];return dict(ref=body["ref"],object=dict(type="commit",sha=body["sha"]))
        root="/repos/"+REPO+"/environments/"+ENV+"/secrets/"
        if path.startswith(root) and method=="GET":
            n=path[len(root):]
            if n not in self.secrets:raise SafeError("GITHUB_API_HTTP_404")
            return dict(name=n,created_at="2026-11-02T11:34:04Z",updated_at=self.updated[n])
        raise SafeError("GITHUB_API_HTTP_418")
    # ---- gh runner (real SecretWriter, fake subprocess)
    def runner(self,argv,input=None,env=None,stdout=None,stderr=None,timeout=None):
        self.argv.append(list(argv))
        name=argv[3]
        self.events.append(("write",name,input.decode()))
        class P:returncode=0
        if name in self.fail_write:
            self.fail_write_count[name]=self.fail_write_count.get(name,0)+1
            P.returncode=1;return P()
        self.secrets[name]=input.decode();self.tick+=1
        self.updated[name]="2027-01-01T10:00:%02dZ"%self.tick
        return P()
    def writer_factory(self,token,request):
        return R.SecretWriter(token,request,runner=self.runner)
    def installation_token(self):
        if not self.installation_ok:raise SafeError("GITHUB_APP_INSTALLATION_SCOPE")
        return "ghs_fake_installation"
    def recover_proof(self,path):
        if not self.proof_ok:raise SafeError("EARLIER_RECOVERY_ARTIFACT_EXPIRED")
        path.mkdir(mode=0o700);(path/R.PROOF_FILE).write_text(json.dumps(proof_receipt()))
    # ---- provider
    def connection_factory(self,host,port,timeout=None,context=None):
        world=self;world.provider_calls+=1
        class Resp:
            def __init__(s,status,body):s.status=status;s.body=body
            def read(s,n):return s.body[:n]
        class Conn:
            def set_debuglevel(s,l):pass
            def request(s,method,target,body=None,headers=None):
                world.provider_targets.append((host,method,target.split("?")[0]))
                world.events.append(("provider",method))
            def getresponse(s):
                if world.provider=="success":
                    return Resp(200,json.dumps(dict(accessToken=world.new_access,refreshToken=world.new_refresh,
                        tokenType="bearer",expiresIn=2628000,errorCode=None,description=None)).encode())
                if world.provider=="error_code":
                    return Resp(200,json.dumps(dict(accessToken=None,refreshToken=None,tokenType=None,expiresIn=None,
                        errorCode="ACCESS_DENIED",description="x")).encode())
                if world.provider=="timeout":raise TimeoutError()
                return Resp(400,b'{"errorCode":"INVALID_REQUEST"}')
            def close(s):pass
        return Conn()
    # ---- cTrader
    def transport(self):
        world=self
        class T:
            def request(s,q,**kw):
                world.sent.append(type(q).__name__)
                if isinstance(q,m.ProtoOAApplicationAuthReq):return m.ProtoOAApplicationAuthRes()
                if isinstance(q,m.ProtoOAGetAccountListByAccessTokenReq):
                    if q.accessToken!=world.secrets[R.ACCESS]:return m.ProtoOAErrorRes(errorCode="CH_ACCESS_TOKEN_INVALID")
                    r=m.ProtoOAGetAccountListByAccessTokenRes(accessToken="x",
                        ctidTraderAccount=[e.ProtoOACtidTraderAccount(ctidTraderAccountId=ACCOUNT,isLive=True)])
                    if world.scope is not None:r.permissionScope=world.scope
                    return r
                if isinstance(q,m.ProtoOAAccountAuthReq):return m.ProtoOAAccountAuthRes(ctidTraderAccountId=q.ctidTraderAccountId)
                raise AssertionError("unexpected")
            def close(s):pass
        return T()
    def deps(self,out):
        return R.Deps(api=self.api,installation_token=self.installation_token,writer_factory=self.writer_factory,
            recover_proof=self.recover_proof,connection_factory=self.connection_factory,transport_factory=self.transport,
            out=lambda s:(out.append(s),self.events.append(("out",s))))

def commitment_for_account(acc):
    fp=hashlib.sha256(f"ctrader-account:{acc}".encode()).hexdigest()
    return hashlib.sha256(fp.encode()).hexdigest()

JOB_SECRETS={
    "preflight":(R.APP_KEY,R.CLIENT_ID,R.CLIENT_SECRET,R.ACCESS,R.REFRESH,R.PAIR),
    "intent":(R.APP_KEY,R.ACCESS,R.REFRESH,R.PAIR),
    "claim":(),
    "refresh":(R.APP_KEY,R.CLIENT_ID,R.CLIENT_SECRET,R.REFRESH,R.PAIR),
    "readback":(R.APP_KEY,R.ACCESS,R.REFRESH,R.PAIR),
    "readonly":(R.CLIENT_ID,R.CLIENT_SECRET,R.ACCESS)}

class Harness:
    """Replays the workflow job graph: fresh env + fresh secret injection per job."""
    def __init__(self,world,tmp,ctx=None,extra_env=None,hooks=None):
        self.w=world;self.tmp=Path(tmp);self.ctx=ctx or {};self.extra=extra_env or {};self.hooks=hooks or {}
        self.codes={};self.outputs={};self.stdout=[];self.captured=io.StringIO()
    def base(self):
        b=dict(PATH=os.environ.get("PATH",""),HOME="/tmp",GITHUB_REPOSITORY=REPO,GITHUB_EVENT_NAME="workflow_dispatch",
            GITHUB_REF="refs/heads/main",GITHUB_WORKFLOW_REF=REPO+"/"+R.WORKFLOW+"@refs/heads/main",
            GITHUB_ACTOR="mariancradulescu",GITHUB_ACTOR_ID="322088485",GITHUB_TRIGGERING_ACTOR="mariancradulescu",
            GITHUB_RUN_ATTEMPT="1",GITHUB_RUN_ID=RUN,GITHUB_SHA=SHA)
        b.update(self.ctx);return b
    def job(self,stage,env_extra):
        env=self.base()
        for n in JOB_SECRETS[stage]:
            if n in self.w.secrets:env[n]=self.w.secrets[n]
        env[R.APP_ID]="6116440";env["GH_TOKEN"]="ghs_fake_job"
        env.update(env_extra);env.update(self.extra)
        out=self.tmp/("out-"+stage);out.write_text("");env["GITHUB_OUTPUT"]=str(out)
        proof=self.tmp/("proof-preflight" if stage=="preflight" else "proof")
        with mock.patch.dict(os.environ,env,clear=True),contextlib.redirect_stdout(self.captured),contextlib.redirect_stderr(self.captured):
            code=R.run_stage(stage,self.w.deps(self.stdout),str(proof))
        outs=dict(l.split("=",1) for l in out.read_text().splitlines() if l)
        self.outputs[stage]=outs;self.codes[stage]=code
        if stage=="preflight" and (self.tmp/"proof-preflight").exists() and not (self.tmp/"proof").exists():
            (self.tmp/"proof").mkdir();(self.tmp/"proof"/R.PROOF_FILE).write_bytes((self.tmp/"proof-preflight"/R.PROOF_FILE).read_bytes())
        if stage in self.hooks:self.hooks[stage](self)
        return code
    def run(self):
        with mock.patch.object(owner_readonly_auth,"HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT",commitment_for_account(ACCOUNT)):
            if self.job("preflight",{})!="PREFLIGHT_OK":return self.finish()
            src=self.outputs["preflight"].get("source_generation","")
            if self.job("intent",dict(MXM_SOURCE_GENERATION=src))!="INTENT_STAGED":return self.finish()
            if self.job("claim",dict(MXM_SOURCE_GENERATION=src))!="CLAIM_CREATED":return self.finish()
            if self.job("refresh",dict(MXM_SOURCE_GENERATION=src,MXM_INTENT_COMMITMENT=self.outputs["intent"].get("intent_commitment","")))!="REFRESH_OK_WRITTEN":return self.finish()
            if self.job("readback",dict(MXM_READY_COMMITMENT=self.outputs["refresh"].get("ready_commitment","")))!="READBACK_READY":return self.finish()
            self.job("readonly",{})
        return self.finish()
    def finish(self):
        self.receipt=R.write_receipt(self.tmp/"receipt",self.codes,SHA,RUN)
        return self
    def leak_count(self,values):
        """Occurrences of sensitive material outside ::add-mask:: workflow commands."""
        texts=[l for l in self.stdout if not l.startswith("::add-mask::")]
        texts+=[l for l in self.captured.getvalue().splitlines() if not l.startswith("::add-mask::")]
        for p in self.tmp.rglob("*"):
            if p.is_file() and "proof" not in p.parts[-2]:texts.append(p.read_text(errors="replace"))
        texts+=[" ".join(a) for a in self.w.argv]
        return sum(t.count(v) for t in texts for v in values)

def secrets_canaries():
    return (CANARY_OLD,CANARY_NEW,CANARY_CLIENT,"BEGIN PRIVATE KEY")

class E2ETests(unittest.TestCase):
    def run_world(self,world,**kw):
        self.tmpd=tempfile.TemporaryDirectory();self.addCleanup(self.tmpd.cleanup)
        return Harness(world,self.tmpd.name,**kw).run()

    def test_success_full_path(self):
        w=World();h=self.run_world(w)
        self.assertEqual(h.codes,{s:R.SUCCESS[s] for s in R.STAGES})
        self.assertEqual(w.provider_calls,1)
        self.assertEqual(w.provider_targets,[(R.spotware.HOST,"POST",R.spotware.PATH)])
        self.assertEqual(w.secrets[R.ACCESS],w.new_access);self.assertEqual(w.secrets[R.REFRESH],w.new_refresh)
        p=Pair.decode(w.secrets[R.PAIR]);self.assertEqual((p.state,p.generation),(READY,"primary-"+RUN))
        self.assertEqual(list(w.refs),["refs/tags/mxm-oauth-source-generation-primary-src-20261107T124546Z"])
        self.assertEqual(w.sent,["ProtoOAApplicationAuthReq","ProtoOAGetAccountListByAccessTokenReq","ProtoOAAccountAuthReq"])
        self.assertTrue(h.receipt["Complete"]);self.assertTrue(h.receipt["ProviderRefreshAttempted"])
        self.assertEqual(h.leak_count(secrets_canaries()),0)
        # Ordering: intent write < claim tag < provider < mask < new-value writes.
        ev=w.events
        i_intent=next(i for i,x in enumerate(ev) if x[0]=="write" and x[1]==R.PAIR and '"ROTATION_IN_FLIGHT"' in x[2])
        i_claim=next(i for i,x in enumerate(ev) if x[:2]==("api","POST") and x[2].endswith("/git/refs"))
        i_prov=next(i for i,x in enumerate(ev) if x[0]=="provider")
        i_mask=next(i for i,x in enumerate(ev) if x[0]=="out" and x[1]=="::add-mask::"+w.new_access)
        i_new=next(i for i,x in enumerate(ev) if x[0]=="write" and CANARY_NEW in x[2])
        self.assertLess(i_intent,i_claim);self.assertLess(i_claim,i_prov);self.assertLess(i_prov,i_mask);self.assertLess(i_mask,i_new)
        masks={x[1] for x in ev if x[0]=="out" and x[1].startswith("::add-mask::")}
        self.assertIn("::add-mask::"+w.new_refresh,masks)
        writes=[x[1] for x in ev if x[0]=="write"]
        self.assertEqual(writes,[R.PAIR,R.PAIR,R.REFRESH,R.ACCESS])
        self.assertTrue(all(set(a[3:4])<=R.WRITE_ALLOWLIST for a in w.argv))
        sums=(h.tmp/"receipt"/"SHA256SUMS").read_text().split()
        self.assertEqual(sums[0],hashlib.sha256((h.tmp/"receipt"/"refresh-receipt.json").read_bytes()).hexdigest())

    def test_provider_rejected_stops_no_retry_no_writes(self):
        for mode in ("rejected","error_code","timeout"):
            with self.subTest(mode=mode):
                w=World(provider=mode);h=self.run_world(w)
                self.assertEqual(h.codes["refresh"],"REFRESH_REJECTED_OR_UNRESOLVED_NO_RETRY")
                self.assertEqual(w.provider_calls,1)
                self.assertNotIn("readback",h.codes)
                self.assertIn(CANARY_OLD,w.secrets[R.ACCESS]);self.assertIn(CANARY_OLD,w.secrets[R.REFRESH])
                self.assertEqual(Pair.decode(w.secrets[R.PAIR]).state,IN_FLIGHT)
                self.assertEqual(h.receipt["Codes"]["readonly"],"NOT_RUN");self.assertFalse(h.receipt["Complete"])
                self.assertEqual(h.leak_count(secrets_canaries()),0)

    def test_pair_write_failure_after_refresh_is_owner_action(self):
        def arm(h):h.w.fail_write.add(R.PAIR)
        w=World();h=self.run_world(w,hooks={"claim":arm})
        self.assertEqual(h.codes["refresh"],"REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED")
        self.assertEqual(w.provider_calls,1);self.assertEqual(w.fail_write_count[R.PAIR],3)
        self.assertIn(CANARY_OLD,w.secrets[R.ACCESS]);self.assertTrue(h.receipt["ProviderRefreshAttempted"])
        self.assertEqual(h.leak_count(secrets_canaries()),0)

    def test_legacy_write_failure_keeps_pair(self):
        def arm(h):h.w.fail_write.add(R.ACCESS)
        w=World();h=self.run_world(w,hooks={"claim":arm})
        self.assertEqual(h.codes["refresh"],"REFRESH_OK_PAIR_SAVED_LEGACY_WRITE_FAILED")
        self.assertEqual(Pair.decode(w.secrets[R.PAIR]).state,READY);self.assertEqual(w.provider_calls,1)
        self.assertEqual(h.leak_count(secrets_canaries()),0)

    def test_readback_mismatch(self):
        def tamper(h):h.w.secrets[R.ACCESS]="tampered-access-value"
        w=World();h=self.run_world(w,hooks={"refresh":tamper})
        self.assertEqual(h.codes["readback"],"READBACK_MISMATCH");self.assertNotIn("readonly",h.codes)
        def bad_commit(h):h.outputs["refresh"]["ready_commitment"]="0"*64
        w=World();h=self.run_world(w,hooks={"refresh":bad_commit})
        self.assertEqual(h.codes["readback"],"READBACK_MISMATCH")

    def test_context_guards_block_before_any_call(self):
        cases=[{"GITHUB_RUN_ATTEMPT":"2"},{"GITHUB_ACTOR":"someone"},{"GITHUB_ACTOR_ID":"1"},
            {"GITHUB_TRIGGERING_ACTOR":"someone"},{"GITHUB_REF":"refs/heads/feature"},{"GITHUB_EVENT_NAME":"push"},
            {"GITHUB_WORKFLOW_REF":REPO+"/.github/workflows/other.yml@refs/heads/main"},{"GITHUB_REPOSITORY":"x/y"},
            {"GITHUB_RUN_ID":"abc"},{"GITHUB_SHA":"short"}]
        for ctx in cases:
            with self.subTest(ctx=ctx):
                w=World();h=self.run_world(w,ctx=ctx)
                self.assertEqual(h.codes,{"preflight":"CONTEXT_REJECTED"})
                self.assertEqual((w.provider_calls,w.argv,[x for x in w.events if x[0]=="api"]),(0,[],[]))

    def test_context_guard_in_every_stage(self):
        for stage in R.STAGES:
            with self.subTest(stage=stage),mock.patch.dict(os.environ,{"GITHUB_RUN_ATTEMPT":"2"},clear=True):
                w=World();out=[]
                self.assertEqual(R.run_stage(stage,w.deps(out),"/nonexistent"),"CONTEXT_REJECTED")
                self.assertEqual((w.provider_calls,w.argv,w.sent),(0,[],[]))

    def test_foreign_lane_secret_injected(self):
        w=World();h=self.run_world(w,extra_env={"R3_CTRADER_"+"MANUAL"+"_X":"v"})
        self.assertEqual(h.codes,{"preflight":"FOREIGN_LANE_SECRET_INJECTED"});self.assertEqual(w.provider_calls,0)

    def test_secret_name_outside_allowlist(self):
        w=World()
        sw=R.SecretWriter("t",w.api,runner=w.runner)
        for name in (R.CLIENT_ID,R.CLIENT_SECRET,R.APP_KEY,"R3_CTRADER_"+"MANUAL"+"_VIEW_ACCESS_TOKEN","X"):
            with self.subTest(name=name):
                with self.assertRaises(R.PublicStop) as c:sw.put(name,"v")
                self.assertEqual(c.exception.code,"PREFLIGHT_TARGET_NOT_ALLOWLISTED")
                with self.assertRaises(R.PublicStop):R.write_secret(sw,name,"v")
                with self.assertRaises(R.PublicStop):sw.metadata(name)
        self.assertEqual(w.argv,[])
        with mock.patch.object(R,"WRITE_ALLOWLIST",frozenset({R.ACCESS,R.REFRESH,R.PAIR,R.CLIENT_SECRET})):
            h=self.run_world(World())
        self.assertEqual(h.codes,{"preflight":"PREFLIGHT_OK","intent":"INTENT_STAGED","claim":"CLAIM_CREATED",
            "refresh":"REFRESH_OK_WRITTEN","readback":"READBACK_READY","readonly":"READONLY_VERIFIED_SCOPE_VIEW"})
        self.assertEqual(R.WRITE_ALLOWLIST,frozenset({R.ACCESS,R.REFRESH,R.PAIR}))

    def test_value_never_in_argv(self):
        w=World();self.run_world(w)
        for a in w.argv:
            self.assertEqual(a[:3],["gh","secret","set"]);self.assertEqual(a[4:],["--repo",REPO,"--env",ENV])

    def test_existing_claim_blocks_before_refresh(self):
        w=World();w.refs["refs/tags/mxm-oauth-source-generation-primary-src-20261107T124546Z"]=SHA
        h=self.run_world(w)
        self.assertEqual(h.codes,{"preflight":"CLAIM_ALREADY_EXISTS_NO_REFRESH"});self.assertEqual(w.provider_calls,0)
        def race(h):h.w.refs["refs/tags/mxm-oauth-source-generation-primary-src-20261107T124546Z"]=SHA
        w=World();h=self.run_world(w,hooks={"intent":race})
        self.assertEqual(h.codes["claim"],"CLAIM_ALREADY_EXISTS_NO_REFRESH");self.assertEqual(w.provider_calls,0)

    def test_refresh_without_claim_or_intent_never_calls_provider(self):
        w=World();tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup)
        h=Harness(w,tmp.name)
        with mock.patch.object(owner_readonly_auth,"HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT",commitment_for_account(ACCOUNT)):
            h.job("preflight",{});src=h.outputs["preflight"]["source_generation"]
            h.job("intent",dict(MXM_SOURCE_GENERATION=src))
            c=h.job("refresh",dict(MXM_SOURCE_GENERATION=src,MXM_INTENT_COMMITMENT=h.outputs["intent"]["intent_commitment"]))
        self.assertEqual(c,"REFRESH_PRECONDITION_FAILED_NO_REFRESH");self.assertEqual(w.provider_calls,0)
        for bad in ({"MXM_INTENT_COMMITMENT":"0"*64},{"MXM_SOURCE_GENERATION":"primary-src-other"}):
            with self.subTest(bad=bad):
                w=World();tmp2=tempfile.TemporaryDirectory();self.addCleanup(tmp2.cleanup);h=Harness(w,tmp2.name)
                h.job("preflight",{});src=h.outputs["preflight"]["source_generation"]
                h.job("intent",dict(MXM_SOURCE_GENERATION=src));h.job("claim",dict(MXM_SOURCE_GENERATION=src))
                env=dict(MXM_SOURCE_GENERATION=src,MXM_INTENT_COMMITMENT=h.outputs["intent"]["intent_commitment"]);env.update(bad)
                self.assertNotEqual(h.job("refresh",env),"REFRESH_OK_WRITTEN");self.assertEqual(w.provider_calls,0)

    def test_refresh_token_diverged_from_intent_blocks(self):
        def swap(h):h.w.secrets[R.REFRESH]="refresh-changed-elsewhere"
        w=World();h=self.run_world(w,hooks={"claim":swap})
        self.assertEqual(h.codes["refresh"],"REFRESH_PRECONDITION_FAILED_NO_REFRESH");self.assertEqual(w.provider_calls,0)

    def test_second_provider_connection_forbidden(self):
        def twice(p,g,proof,claim,write,cid,cs,*,connection_factory):
            connection_factory("h",443);connection_factory("h",443)
        with mock.patch.object(R,"execute_official_staged",twice):
            w=World();h=self.run_world(w)
        self.assertEqual(w.provider_calls,1);self.assertNotEqual(h.codes["refresh"],"REFRESH_OK_WRITTEN")

    def test_single_provider_call_enforced_by_count_check(self):
        def fake(p,g,proof,claim,write,cid,cs,*,connection_factory):
            write(Pair(g,READY,"a-new-value","r-new-value").encode());return dict(WriteAcknowledged=True)
        with mock.patch.object(R,"execute_official_staged",fake):
            w=World();h=self.run_world(w)
        self.assertEqual(h.codes["refresh"],"REFRESH_OK_WRITE_FAILED_OWNER_ACTION_REQUIRED")

    def test_readonly_scope_must_be_view(self):
        for scope in (e.SCOPE_TRADE,None):
            with self.subTest(scope=scope):
                w=World(scope=scope);h=self.run_world(w)
                self.assertEqual(h.codes["readonly"],"READONLY_SCOPE_NOT_VIEW")
                self.assertNotIn("ProtoOAAccountAuthReq",w.sent)

    def test_readonly_blocks_trading_messages(self):
        inner=[]
        class Inner:
            def request(s,q,**k):inner.append(q);return None
        t=R.ReadOnlyTransport(Inner())
        for q in (m.ProtoOANewOrderReq(ctidTraderAccountId=1,symbolId=1,orderType=1,tradeSide=1,volume=100),
                  m.ProtoOAClosePositionReq(ctidTraderAccountId=1,positionId=1,volume=100),
                  m.ProtoOASymbolsListReq(ctidTraderAccountId=1),m.ProtoOARefreshTokenReq(refreshToken="x")):
            with self.subTest(q=type(q).__name__):
                with self.assertRaises(R.PublicStop) as c:t.request(q)
                self.assertEqual(c.exception.code,"READONLY_MESSAGE_FORBIDDEN")
        self.assertEqual(inner,[])
        with mock.patch.object(R,"READONLY_MESSAGES",R.READONLY_MESSAGES|{"ProtoOANewOrderReq"}):
            with self.assertRaises(R.PublicStop):t.request(m.ProtoOANewOrderReq(ctidTraderAccountId=1,symbolId=1,orderType=1,tradeSide=1,volume=100))
        self.assertEqual(inner,[])

    def test_readonly_rejected_token(self):
        def tamper(h):h.w.secrets[R.ACCESS]=h.w.secrets[R.ACCESS]
        w=World();tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup);h=Harness(w,tmp.name)
        w.secrets[R.ACCESS]="expired";
        with mock.patch.object(owner_readonly_auth,"HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT",commitment_for_account(ACCOUNT)):
            orig=w.transport
            def bad():
                t=orig();r=t.request
                class X:
                    def request(s,q,**k):
                        if isinstance(q,m.ProtoOAGetAccountListByAccessTokenReq):return m.ProtoOAErrorRes(errorCode="CH_ACCESS_TOKEN_INVALID")
                        return r(q,**k)
                    def close(s):pass
                return X()
            w.transport=bad
            self.assertEqual(h.job("readonly",{}),"READONLY_AUTH_FAILED")

    def test_prior_in_flight_pair_requires_owner(self):
        w=World();w.secrets[R.PAIR]=Pair("primary-1",IN_FLIGHT,w.secrets[R.ACCESS],w.secrets[R.REFRESH],"primary-2").encode()
        w.updated[R.PAIR]="2027-01-01T00:00:00Z"
        h=self.run_world(w)
        self.assertEqual(h.codes,{"preflight":"PRIOR_ROTATION_UNRESOLVED_OWNER_ACTION_REQUIRED"});self.assertEqual(w.provider_calls,0)
        w=World();w.secrets[R.PAIR]=Pair("primary-1",READY,"other","other2").encode();w.updated[R.PAIR]="2027-01-01T00:00:00Z"
        h=self.run_world(w)
        self.assertEqual(h.codes,{"preflight":"PAIR_LEGACY_DIVERGENCE_OWNER_ACTION_REQUIRED"})

    def test_existing_ready_pair_is_next_source_generation(self):
        w=World();self.run_world(w)
        w.refs.clear();w.provider="success";w.new_access="nacc2-"+CANARY_NEW+"-"+"C"*20;w.new_refresh="nref2-"+CANARY_NEW+"-"+"D"*20
        h=self.run_world(w,ctx={"GITHUB_RUN_ID":"4243"})
        self.assertEqual(h.outputs["preflight"]["source_generation"],"primary-"+RUN)
        self.assertEqual(h.codes["readonly"],"READONLY_VERIFIED_SCOPE_VIEW");self.assertEqual(w.provider_calls,2)

    def test_preflight_failures(self):
        for name in (R.CLIENT_ID,R.CLIENT_SECRET,R.ACCESS,R.REFRESH,R.APP_KEY):
            with self.subTest(name=name):
                w=World();del w.secrets[name];h=self.run_world(w)
                self.assertEqual(h.codes,{"preflight":"PREFLIGHT_SECRET_MISSING"});self.assertEqual(w.provider_calls,0)
        w=World();w.proof_ok=False;self.assertEqual(self.run_world(w).codes,{"preflight":"PREFLIGHT_PROOF_UNAVAILABLE"})
        w=World();w.installation_ok=False;self.assertEqual(self.run_world(w).codes,{"preflight":"PREFLIGHT_WRITER_UNAVAILABLE"})
        w=World();w.ruleset["enforcement"]="disabled";self.assertEqual(self.run_world(w).codes,{"preflight":"PREFLIGHT_CLAIM_PROTECTION_FAILED"})
        w=World();h=Harness(w,tempfile.mkdtemp(),extra_env={R.APP_ID:""})
        self.assertEqual(h.run().codes,{"preflight":"PREFLIGHT_SECRET_MISSING"})

    def test_intent_write_failure_no_refresh(self):
        def arm(h):h.w.fail_write.add(R.PAIR)
        w=World();h=self.run_world(w,hooks={"preflight":arm})
        self.assertEqual(h.codes["intent"],"INTENT_WRITE_FAILED_NO_REFRESH");self.assertEqual(w.provider_calls,0)
        self.assertEqual(w.refs,{})

    def test_receipt_closed_codes_only(self):
        r=R.build_receipt({"preflight":"token=abc","intent":""},SHA,RUN)
        self.assertEqual(r["Codes"]["preflight"],"UNEXPECTED_DETAILS_WITHHELD");self.assertEqual(r["Codes"]["intent"],"NOT_RUN")
        self.assertFalse(r["Complete"])
        self.assertEqual(set(r),{"Study","Run","Revision","Environment","Codes","ProviderRefreshAttempted","ProviderRefreshCallsMax",
            "Complete","TradingMessages","TokenValuesPublished","AccountIdsPublished","OtherOAuthLaneTouched"})
        with self.assertRaises(Exception):R.build_receipt({},"bad",RUN)
        self.assertEqual(R.PublicStop("arbitrary secret text").code,"UNEXPECTED_DETAILS_WITHHELD")

    def test_write_secret_guard_independent_of_writer(self):
        calls=[]
        class Permissive:
            def put(s,n,v):calls.append(n)
        for name in (R.CLIENT_SECRET,"R3_OTHER"):
            with self.assertRaises(R.PublicStop):R.write_secret(Permissive(),name,"v")
        self.assertEqual(calls,[])

    def _single(self,w,stage,env):
        tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup);h=Harness(w,tmp.name)
        with mock.patch.object(owner_readonly_auth,"HISTORIC_ACCOUNT_FINGERPRINT_COMMITMENT",commitment_for_account(ACCOUNT)):
            return h.job(stage,env),h

    def test_readback_rejects_wrong_generation_or_state_even_with_valid_commitment(self):
        for pair in (Pair("primary-999",READY,"acc-x","ref-x"),Pair("primary-src-1",IN_FLIGHT,"acc-x","ref-x","primary-"+RUN)):
            with self.subTest(state=pair.state):
                w=World();w.secrets[R.ACCESS]="acc-x";w.secrets[R.REFRESH]="ref-x";w.secrets[R.PAIR]=pair.encode()
                with mock.patch.dict(os.environ,{R.APP_KEY:app_key()}):c=R.custody.commitment(pair.encode(),RUN,"ready")
                code,_=self._single(w,"readback",{"MXM_READY_COMMITMENT":c})
                self.assertEqual(code,"READBACK_MISMATCH")
        w=World();good=Pair("primary-"+RUN,READY,"acc-x","ref-x");w.secrets[R.ACCESS]="acc-x";w.secrets[R.REFRESH]="ref-x";w.secrets[R.PAIR]=good.encode()
        with mock.patch.dict(os.environ,{R.APP_KEY:app_key()}):c=R.custody.commitment(good.encode(),RUN,"ready")
        self.assertEqual(self._single(w,"readback",{"MXM_READY_COMMITMENT":c})[0],"READBACK_READY")

    def test_readonly_requires_exact_three_message_sequence(self):
        def partial(t):
            t.request(m.ProtoOAApplicationAuthReq(clientId="a",clientSecret="b"));return 1
        with mock.patch.object(owner_readonly_auth,"authenticate",partial):
            code,_=self._single(World(),"readonly",{})
        self.assertEqual(code,"READONLY_AUTH_FAILED")

    def test_intent_generation_mismatch_writes_nothing(self):
        w=World();tmp=tempfile.TemporaryDirectory();self.addCleanup(tmp.cleanup);h=Harness(w,tmp.name)
        h.job("preflight",{})
        self.assertEqual(h.job("intent",{"MXM_SOURCE_GENERATION":"primary-src-other"}),"INTENT_WRITE_FAILED_NO_REFRESH")
        self.assertEqual(w.argv,[])

class StaticContractTests(unittest.TestCase):
    WF=Path(".github/workflows/owner-primary-token-refresh.yml")
    def text(self):return self.WF.read_text()
    def jobs(self):
        t=self.text();body=t.split("\njobs:\n",1)[1]
        parts=re.split(r"\n  (?=[a-z]+:\n)",("\n"+body))
        return {p.split(":",1)[0].strip():p for p in parts if p.strip()}
    def test_trigger_dispatch_only(self):
        t=self.text()
        self.assertIn("\non:\n  workflow_dispatch: {}\npermissions: {}\n",t)
        for bad in ("schedule","cron","push:","pull_request","workflow_run","repository_dispatch","workflow_call","continue-on-error"):
            self.assertNotIn(bad,t)
    def test_concurrency_shared_with_oauth_collectors(self):
        t=self.text()
        self.assertIn("concurrency:\n  group: mxm-existing-oauth-read-only\n  cancel-in-progress: false\n",t)
        coll=Path(".github/workflows/mxm-broker-readonly-collection.yml").read_text()
        self.assertIn("group: mxm-existing-oauth-read-only",coll)
    def test_every_job_gated(self):
        j=self.jobs();self.assertEqual(set(j),{"preflight","intent","claim","refresh","verify","receipt"})
        for name,body in j.items():
            with self.subTest(job=name):
                for g in ("github.ref == 'refs/heads/main'","github.event_name == 'workflow_dispatch'","github.actor == 'mariancradulescu'",
                          "github.actor_id == '322088485'","github.triggering_actor == 'mariancradulescu'","github.run_attempt == 1"):
                    self.assertIn(g,body.split("\n    if: ",1)[1].split("\n",1)[0])
    def test_only_claim_job_writes_contents_and_has_no_secrets(self):
        j=self.jobs()
        for name,body in j.items():
            with self.subTest(job=name):
                self.assertEqual("contents: write" in body,name=="claim")
        self.assertNotIn("secrets.",j["claim"]);self.assertNotIn("environment:",j["claim"]);self.assertNotIn("secrets.",j["receipt"])
    def test_secrets_only_via_env_and_no_foreign_lane(self):
        t=self.text()
        self.assertNotIn("MANUAL",t.upper())
        for line in t.splitlines():
            if "secrets." in line:
                self.assertRegex(line,r"^          (R3_[A-Z0-9_]+): \$\{\{ secrets\.\1 \}\}$")
                self.assertNotIn("run:",line)
        names=set(re.findall(r"secrets\.([A-Z0-9_]+)",t))
        self.assertEqual(names,{"R3_GITHUB_OAUTH_WRITER_PRIVATE_KEY","R3_CTRADER_CLIENT_ID","R3_CTRADER_CLIENT_SECRET",
            "R3_CTRADER_ACCESS_TOKEN","R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1"})
    def test_chain_requires_previous_success_codes(self):
        j=self.jobs()
        self.assertIn("needs.preflight.outputs.code == 'PREFLIGHT_OK'",j["intent"])
        self.assertIn("needs.intent.outputs.code == 'INTENT_STAGED'",j["claim"])
        self.assertIn("needs.claim.outputs.code == 'CLAIM_CREATED'",j["refresh"])
        self.assertIn("needs.refresh.outputs.code == 'REFRESH_OK_WRITTEN'",j["verify"])
        for name in ("preflight","intent","refresh","verify"):self.assertIn("environment: mxm-r3-pepperstone-v1",j[name])
    def test_module_has_no_trading_or_foreign_lane_reference(self):
        src=Path("research/owner_primary_token_refresh.py").read_text()
        for bad in ("MANUAL_VIEW","NewOrder","ClosePosition","AmendPosition","CancelOrder","print(os.environ","retry("):
            self.assertNotIn(bad,src)

if __name__=="__main__":unittest.main()
