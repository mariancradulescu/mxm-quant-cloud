"""One reserve-only V3 joint intervention using original mature stop witnesses."""
import argparse,hashlib,json,os,shutil,subprocess,zipfile
from pathlib import Path,PurePosixPath
from . import owner_v3_joint_alternatives as joint
from . import owner_v3_current_residual as residual
from . import owner_native_combined_frozen_capital as combined
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .bounded_evidence_custody import validate_zip
from .custody import seal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path('ops/v3-causal-stop-reserve-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_CAUSAL_STOP_RESERVE_1\",\"OriginalRun\":48540662257,\"OriginalPublicArtifact\":16403913267,\"OriginalPublicSha\":\"ed21ef986af9bb4a03c44e1a798ef6bf6ebedcd96bd03f925de34e346d79db4b\",\"OriginalRegistrySha\":\"f592b3e0e884168abf7354e60c5bedbe5ae75b3030b9fecffd238baaca5e3245\",\"StopRun\":48015758747,\"StopArtifact\":16152325331,\"StopArchiveSha\":\"2e7d42a97f103adae94eb220c91f944a7579fb1474a4ec3ac92063d792038f8c\",\"SearchWidth\":32,\"OriginalPoliciesReplayed\":0,\"OriginalPredictorsRefitted\":0,\"SourceBrokerRequests\":0,\"Orders\":0,\"CloudActivated\":false}")
OUT=Path('v3-stop-reserve-public')
SEALED=Path('v3-stop-reserve-sealed')
def check():
    p=read(REG);need(p==PINS,'V3_STOP_RESERVE_REGISTRATION');joint.check()
    old=combined.check();need((old['OriginalRun'],old['OriginalArtifact'],old['OriginalZipSha256'])==(p['StopRun'],p['StopArtifact'],p['StopArchiveSha']),'V3_STOP_RESERVE_ORIGINAL_REGISTRATION')
    return p
def prepare(work):
    p=check();joint.prepare(work)
    verified_download(p['OriginalPublicArtifact'],p['OriginalRun'],p['OriginalPublicSha'],work/'joint-control')
    ref=read(work/'joint-control/summary.json');m=read(work/'joint-manifest.json')
    need(m['RecoveryRegistrySha256']==p['OriginalRegistrySha']==ref['Provenance']['RegistrySha256'] and
        m['JointSearchWidth']==p['SearchWidth'] and ref['Run']==str(p['OriginalRun']) and
        ref['Provenance']==read(work/'joint-provenance.json'),'V3_STOP_RESERVE_IDENTICAL_CONTROL')
    old=combined.check();repo=combined.REPO
    def api(path):return json.loads(subprocess.check_output(['gh','api','repos/'+repo+path]))
    run=api('/actions/runs/'+str(p['StopRun']));art=api('/actions/artifacts/'+str(p['StopArtifact']))
    need(run['head_sha']==old['OriginalRevision'] and run['conclusion']=='success' and
        art['workflow_run']['id']==p['StopRun'] and not art['expired'] and
        art['size_in_bytes']==old['OriginalZipBytes'] and art['digest']=='sha256:'+p['StopArchiveSha'],'V3_STOP_RESERVE_ARCHIVE_META')
    archive=work/'original-stop-witness.zip'
    with archive.open('wb') as f:subprocess.run(['gh','api','repos/'+repo+'/actions/artifacts/'+str(p['StopArtifact'])+'/zip'],stdout=f,check=True)
    need(archive.stat().st_size==old['OriginalZipBytes'] and sha(archive)==p['StopArchiveSha'],'V3_STOP_RESERVE_ARCHIVE_SHA')
    frozen=work/'stop-witnesses';frozen.mkdir()
    with zipfile.ZipFile(archive) as z:
        infos=validate_zip(z);need(len(infos)==old['OriginalMemberCount'] and z.read('revision.txt').decode().strip()==old['OriginalRevision'],'V3_STOP_RESERVE_ROSTER')
        listed={}
        for line in z.read('SHA256SUMS').decode().splitlines():
            h,n=line.split(None,1);n=n.lstrip('*').removeprefix('./')
            need(n not in listed and len(h)==64,'V3_STOP_RESERVE_HASH_ROSTER');listed[n]=h
        need(set(listed)==set(infos)-{'SHA256SUMS'},'V3_STOP_RESERVE_COMPLETE_HASH_ROSTER')
        selected=[n for n in infos if n=='summary.json' or (PurePosixPath(n).name.startswith('stop-witnesses-') and n.endswith('.json'))]
        for n in selected:
            out=frozen/n;out.parent.mkdir(parents=True,exist_ok=True);data=z.read(n)
            need(hashlib.sha256(data).hexdigest()==listed[n],'V3_STOP_RESERVE_MEMBER_SHA');out.write_bytes(data)
    archive.unlink()
    indices={}
    for spec in m['Sources']:
        label=spec['Label'];original=next(x for x in read(frozen/'summary.json')['Sources'] if x['Source']==label)
        need(original['SourceSha256']==spec['SourceSha256'],'V3_STOP_RESERVE_IDENTICAL_WITNESS_SOURCE')
        indices[label]=sha(frozen/label/'stop-witnesses-index.json')
    m.update(Study=p['Study'],StopWitnessDirectory=str(frozen.resolve()),StopWitnessIndexSha256=indices);write(work/'stop-reserve-manifest.json',m)
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in (*residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'V3_STOP_RESERVE_CREDENTIAL_FREE')
    out=work/'stop-reserve-result';dll=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve()
    mp=work/'stop-reserve-manifest.json'
    subprocess.run(['dotnet',str(dll),'--v3-causal-expert',str(mp),str(out)],check=True)
    s=read(out/'summary.json');ref=read(work/'joint-control/summary.json')
    need(s['Study']==p['Study'] and s['ManifestSha256']==sha(mp) and
        s['OriginalPoliciesReplayed']==s['OriginalPredictorsRefitted']==s['OriginalLabelsRegenerated']==s['Orders']==s['SourceBrokerRequests']==0 and not s['CloudActivated'],'V3_STOP_RESERVE_RESULT')
    reports=[]
    for src in s['Sources']:
        name=src['Source'];old=next(x for x in ref['Reports'] if x['Source']==name)
        need(src['SourceSha256']==old['SourceSha256'] and src['JointCandidateCounts']['V3_JOINT_STOP_RESERVE']==old['CandidateCounts']['V3_JOINT_ALTERNATIVES'],'V3_STOP_RESERVE_OFFER_ROSTER')
        risk=src['StopReserveEvidence'];need(risk['SourceSha256']==src['SourceSha256'] and not risk['GuaranteedStopBound'],'V3_STOP_RESERVE_EVIDENCE')
        policies=src['Books']['Policies'];need({(x['Policy'],x['Cost']) for x in policies}=={('V3_JOINT_STOP_RESERVE',0),('V3_JOINT_STOP_RESERVE',2)},'V3_STOP_RESERVE_POLICY_SCOPE')
        comps=[]
        for x in policies:
            b=read(out/name/x['DetailsFile']);control=next(y['Alternatives'] for y in old['Comparisons'] if y['Cost']==x['Cost'])
            comps.append(dict(Cost=x['Cost'],OriginalAlternatives=control,NET=x['ClosedNet'],BRUT=x['ClosedGross'],
                DeltaNET=x['ClosedNet']-control['NET'],DeltaBRUT=x['ClosedGross']-control['BRUT'],
                Closures=sum(y['CompletesRoundTrip'] for y in b['Closed']),UnknownEquity=x['UnknownEquityClocks'],UnknownFunding=x['UnknownFundingClocks'],
                SampledDD=x['Summary']['MaximumSampledDrawdown'],RiskOverruns=x['RiskOverrunCount'],MarginHours=x['MarginEurHours'],
                Weeks=x['ObservedIsoWeeks'],FinalHeld=x['Summary']['OpenPositions'],FinalPending=x['Summary']['PendingIntents'],
                BookSha256=sha(out/name/x['DetailsFile'])))
        reports.append(dict(Source=name,SourceSha256=src['SourceSha256'],StopReserveEvidence=risk,Comparisons=comps))
    OUT.mkdir(exist_ok=False);SEALED.mkdir(exist_ok=False)
    packed=Path(shutil.make_archive(str(out),'zip',out));cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    (SEALED/'stop-reserve-books.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],OriginalRun=p['OriginalRun'],StopRun=p['StopRun'],StopArtifact=p['StopArtifact'],StopArchiveSha=p['StopArchiveSha'],Reports=reports,
        OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,RawBooksSha256=sha(packed),SealedBooksSha256=hashlib.sha256(cipher).hexdigest(),ContinuousDrawdownCertified=False,
        GuaranteedStopBound=False,GeneralizableAdvantageCertified=False,IndependentConfirmation=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
