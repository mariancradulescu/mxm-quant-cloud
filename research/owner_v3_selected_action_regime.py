"""One new causal selected-action regime alternative; frozen JOINT control."""
import argparse,hashlib,json,os,shutil,subprocess
from pathlib import Path
from . import owner_v3_joint_alternatives as joint
from . import owner_v3_current_residual as residual
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import seal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
REG=Path('ops/v3-selected-action-regime-veto-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_SELECTED_ACTION_REGIME_VETO_1\",\"OriginalRun\":48540662257,\"OriginalPublicArtifact\":16403913267,\"OriginalPublicSha\":\"ed21ef986af9bb4a03c44e1a798ef6bf6ebedcd96bd03f925de34e346d79db4b\",\"OriginalRegistrySha\":\"f592b3e0e884168abf7354e60c5bedbe5ae75b3030b9fecffd238baaca5e3245\",\"SearchWidth\":32,\"OriginalPoliciesReplayed\":0,\"OriginalPredictorsRefitted\":0,\"SourceBrokerRequests\":0,\"Orders\":0,\"CloudActivated\":false}")
OUT=Path('v3-regime-veto-public')
SEALED=Path('v3-regime-veto-sealed')
def check():
    p=read(REG);need(p==PINS,'V3_REGIME_VETO_REGISTRATION');joint.check();return p
def prepare(work):
    p=check();joint.prepare(work)
    verified_download(p['OriginalPublicArtifact'],p['OriginalRun'],p['OriginalPublicSha'],work/'joint-control')
    ref=read(work/'joint-control/summary.json')
    m=read(work/'joint-manifest.json')
    need(m['RecoveryRegistrySha256']==p['OriginalRegistrySha']==ref['Provenance']['RegistrySha256'] and
        m['JointSearchWidth']==p['SearchWidth'] and ref['Run']==str(p['OriginalRun']) and
        ref['Provenance']==read(work/'joint-provenance.json'),'V3_REGIME_IDENTICAL_SOURCE_AND_REGISTRY')
    m['Study']=p['Study'];write(work/'regime-manifest.json',m)
def evaluate(work):
    p=check();need(not any(os.environ.get(k) for k in (*residual.DENIED,'GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM')),'V3_REGIME_CREDENTIAL_FREE')
    out=work/'regime-result';dll=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve()
    subprocess.run(['dotnet',str(dll),'--v3-causal-expert',str(work/'regime-manifest.json'),str(out)],check=True)
    s=read(out/'summary.json');ref=read(work/'joint-control/summary.json')
    need(s['Study']==p['Study'] and s['ManifestSha256']==sha(work/'regime-manifest.json') and
        s['OriginalPoliciesReplayed']==s['OriginalPredictorsRefitted']==s['OriginalLabelsRegenerated']==s['Orders']==s['SourceBrokerRequests']==0 and not s['CloudActivated'],'V3_REGIME_RESULT')
    reports=[]
    for src in s['Sources']:
        name=src['Source'];old=next(x for x in ref['Reports'] if x['Source']==name)
        need(src['SourceSha256']==old['SourceSha256'],'V3_REGIME_SOURCE_IDENTITY')
        receipts=read(out/name/'regime-veto.json')
        need(len(receipts)==old['CandidateCounts']['V3_JOINT_CHAMPION'] and len(receipts)==src['ExpertSelected'],'V3_REGIME_CHAMPION_ROSTER')
        veto=[x for x in receipts if x['Verdict']['Veto']]
        need(all(x['Verdict']['LatestAvailableAt']<x['At'] and x['Verdict']['GrossAdjusted']>0 and x['Verdict']['NetAdjusted']>0 for x in veto),'V3_REGIME_VETO_AUTHORITY')
        policies=src['Books']['Policies']
        need({(x['Policy'],x['Cost']) for x in policies}=={('V3_JOINT_REGIME_VETO',0),('V3_JOINT_REGIME_VETO',2)},'V3_REGIME_POLICY_SCOPE')
        comps=[]
        for x in policies:
            b=read(out/name/x['DetailsFile']);control=next(y['Champion'] for y in old['Comparisons'] if y['Cost']==x['Cost'])
            comps.append(dict(Cost=x['Cost'],OriginalChampion=control,NET=x['ClosedNet'],BRUT=x['ClosedGross'],
                DeltaNET=x['ClosedNet']-control['NET'],DeltaBRUT=x['ClosedGross']-control['BRUT'],
                Closures=sum(y['CompletesRoundTrip'] for y in b['Closed']),UnknownEquity=x['UnknownEquityClocks'],UnknownFunding=x['UnknownFundingClocks'],
                SampledDD=x['Summary']['MaximumSampledDrawdown'],RiskOverruns=x['RiskOverrunCount'],MarginHours=x['MarginEurHours'],
                Weeks=x['ObservedIsoWeeks'],FinalHeld=x['Summary']['OpenPositions'],FinalPending=x['Summary']['PendingIntents'],
                BookSha256=sha(out/name/x['DetailsFile'])))
        reports.append(dict(Source=name,SourceSha256=src['SourceSha256'],ChampionOffers=len(receipts),Vetoes=len(veto),
            StatusCounts={k:sum(x['Verdict']['Status']==k for x in receipts) for k in sorted({x['Verdict']['Status'] for x in receipts})},
            Comparisons=comps))
    OUT.mkdir(exist_ok=False);SEALED.mkdir(exist_ok=False)
    packed=Path(shutil.make_archive(str(work/'regime-result'),'zip',out))
    cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    (SEALED/'regime-books.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],OriginalRun=p['OriginalRun'],Reports=reports,
        OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        RawBooksSha256=sha(packed),SealedBooksSha256=hashlib.sha256(cipher).hexdigest(),
        NoPeriodLabelUsedAsDecision=True,OriginalChampionNotReplayed=True,ContinuousDrawdownCertified=False,
        GeneralizableAdvantageCertified=False,IndependentConfirmation=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
