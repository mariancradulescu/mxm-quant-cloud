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
REG=Path('ops/v3-frontier-regime-feedback-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_FRONTIER_REGIME_FEEDBACK_1\",\"OriginalRun\":48540662257,\"OriginalPublicArtifact\":16403913267,\"OriginalPublicSha\":\"ed21ef986af9bb4a03c44e1a798ef6bf6ebedcd96bd03f925de34e346d79db4b\",\"OriginalRegistrySha\":\"f592b3e0e884168abf7354e60c5bedbe5ae75b3030b9fecffd238baaca5e3245\",\"SearchWidth\":32,\"OriginalPoliciesReplayed\":0,\"OriginalPredictorsRefitted\":0,\"SourceBrokerRequests\":0,\"Orders\":0,\"CloudActivated\":false}")
OUT=Path('v3-frontier-regime-public')
SEALED=Path('v3-frontier-regime-sealed')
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
        directory=out/name
        index=read(directory/'frontier-regime-index.json');receipts=[]
        for part in index:
            path=directory/part['File'];need(sha(path)==part['Sha256'],'FRONTIER_RECEIPT_SHARD')
            rows=read(path);need(len(rows)==part['Rows'],'FRONTIER_RECEIPT_COUNT');receipts.extend(rows)
        need(len(receipts)==old['CandidateCounts']['V3_JOINT_ALTERNATIVES'] and
            len({(x['At'],x['Symbol'],x['H'],x['Side'],x['Risk'],x['Target']) for x in receipts})==len(receipts),'FRONTIER_EXACT_PHYSICAL_ROSTER')
        changed=[x for x in receipts if x['OriginalValue']!=x['AdjustedValue']]
        need(len(changed)==src['ChangedFrontierValues'] and all(x['Adjustment']['LatestAvailableAt']<x['At'] and
            x['AdjustedValue']==x['OriginalValue']+x['Adjustment']['Delta'] for x in changed),'FRONTIER_CAUSAL_ADJUSTMENT')
        comps=[]
        if not changed:
            need(src['Books'] is None,'FRONTIER_NO_REDUNDANT_REPLAY')
            for c in old['Comparisons']:
                control=c['Alternatives'];comps.append(dict(Cost=c['Cost'],OriginalAlternatives=control,NET=control['NET'],
                    BRUT=control['BRUT'],DeltaNET=0,DeltaBRUT=0,OriginalBookReused=True))
        else:
            policies=src['Books']['Policies']
            need({(x['Policy'],x['Cost']) for x in policies}=={('V3_JOINT_FRONTIER_REGIME',0),('V3_JOINT_FRONTIER_REGIME',2)},'FRONTIER_POLICY_SCOPE')
            for x in policies:
                b=read(directory/x['DetailsFile']);control=next(y['Alternatives'] for y in old['Comparisons'] if y['Cost']==x['Cost'])
                comps.append(dict(Cost=x['Cost'],OriginalAlternatives=control,NET=x['ClosedNet'],BRUT=x['ClosedGross'],
                    DeltaNET=x['ClosedNet']-control['NET'],DeltaBRUT=x['ClosedGross']-control['BRUT'],
                    Closures=sum(y['CompletesRoundTrip'] for y in b['Closed']),UnknownEquity=x['UnknownEquityClocks'],UnknownFunding=x['UnknownFundingClocks'],
                    SampledDD=x['Summary']['MaximumSampledDrawdown'],RiskOverruns=x['RiskOverrunCount'],MarginHours=x['MarginEurHours'],
                    Weeks=x['ObservedIsoWeeks'],FinalHeld=x['Summary']['OpenPositions'],FinalPending=x['Summary']['PendingIntents'],
                    BookSha256=sha(directory/x['DetailsFile']),OriginalBookReused=False))
        reports.append(dict(Source=name,SourceSha256=src['SourceSha256'],PhysicalOffers=len(receipts),ChangedValues=len(changed),
            PositiveAdjustments=sum(x['Adjustment']['Delta']>0 for x in changed),NegativeAdjustments=sum(x['Adjustment']['Delta']<0 for x in changed),
            TransferAdjustedOffers=sum(x['Adjustment']['TransferredRows']>0 for x in changed),
            StatusCounts={k:sum(x['Adjustment']['Status']==k for x in receipts) for k in sorted({x['Adjustment']['Status'] for x in receipts})},
            Comparisons=comps))
    OUT.mkdir(exist_ok=False);SEALED.mkdir(exist_ok=False)
    packed=Path(shutil.make_archive(str(work/'regime-result'),'zip',out))
    cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
    (SEALED/'frontier-regime-books.sealed').write_bytes(cipher)
    write(OUT/'summary.json',dict(Study=p['Study'],OriginalRun=p['OriginalRun'],Reports=reports,
        OriginalPoliciesReplayed=0,OriginalPredictorsRefitted=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        RawBooksSha256=sha(packed),SealedBooksSha256=hashlib.sha256(cipher).hexdigest(),
        NoPeriodLabelUsedAsDecision=True,OriginalChampionNotReplayed=True,CapitalContinuousAcrossSeparateSourceBooks=False,ContinuousDrawdownCertified=False,
        GeneralizableAdvantageCertified=False,IndependentConfirmation=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','prepare','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage=='check':check()
    else:globals()[v.stage](v.work)
