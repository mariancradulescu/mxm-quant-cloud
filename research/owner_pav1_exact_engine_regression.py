"""Controlled historical-engine comparison on byte-identical original PAV1 input.

The original 45 outcomes remain immutable. Reuse a verified exact source cache
from the already verified original source recovery. Never reconstruct it again.
Each scenario is independently checkpointed and compared with its own archived
same-profile result. This is exposed development, never a qualification study.
"""
import argparse,hashlib,json,os,shutil,subprocess
from pathlib import Path
from decimal import Decimal,localcontext
from . import owner_pav1_market_time as pav
from . import owner_earlier_lifecycle_digest_recovery as recovery
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path('research/pav1_exact_engine_regression_1.json')
PUBLIC=Path('engine-regression-public')
FIELDS=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','OpenPositions','PendingIntents',
        'UnknownFundingWindows','UnknownEquityClocks','SampledDrawdown','MaxSampledHeldPendingMarginFraction',
        'CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur','BeyondFillRisk',
        'Gaps','Reductions','Hard21AllFullRegisteredWeeks','EventChainHash')
def check():
    p=read(REG)
    need(p['Study']=='PAV1_EXACT_ENGINE_REGRESSION_1' and p['OriginalRun']==45835675932 and
        p['Stresses']==[0,Decimal('.5'),1] and p['OriginalBooks']==p['CurrentBooks']==45 and
        p['CapitalEur']==300 and p['SameProfileSourceAndCalendar'] and p['AllTrialsDisclosed'] and
        not p['IndependentConfirmation'] and p['SourceBrokerRequests']==p['Orders']==0 and not p['CloudActivated'],
        'PAV_ENGINE_REGISTRATION')
    need(p['Checkpoint']['Id']==15125624461 and p['Checkpoint']['Run']==45837796648 and len(p['Checkpoint']['Sha256'])==64,'PAV_ENGINE_CHECKPOINT_PIN')
    return p
def api(path):
    return json.loads(subprocess.check_output(['gh','api',path]))
def download_original(p,work):
    recovery.verified_download(p['OriginalArtifact'],p['OriginalRun'],p['OriginalArchiveSha256'],work)
    result=read(work/'economic-market-time.json')
    need(result['SharedPortfolioEvaluations']==45 and len(result['Results'])==3 and
        all(r['SourceSha256']==p['SourceSha256'] and r['ProtocolSha256']==p['ProtocolSha256'] and
            len(r['CommonBooks'])==15 for r in result['Results']) and result['Orders']==0 and not result['CloudActivated'],
        'PAV_ENGINE_ARCHIVED_IDENTITY')
    return result
def check_source(root,p):
    need(sha(root/'source.json')==p['SourceSha256'] and sha(root/'pav-market-protocol.json')==p['ProtocolSha256'] and
        (root/'verified-protection').is_dir() and any((root/'verified-protection').iterdir()),'PAV_ENGINE_EXACT_SOURCE')
def restore(p,spec,root):
    folder=root.with_name(root.name+'-cipher')
    recovery.verified_download(spec['Id'],spec['Run'],spec['Sha256'],folder)
    manifest=pav.restore_checkpoint(folder,root,os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode(),
        str(spec['Run']),p['SourceSha256'],source_only=True)
    need(manifest['Study']=='PAV1_MARKET_TIME_FX_1' and manifest['Orders']==0 and not manifest['CloudActivated'],
        'PAV_ENGINE_SOURCE_MANIFEST')
    check_source(root,p);shutil.rmtree(folder)
def numeric_delta(a,b):
    if type(a) is bool or type(b) is bool:return None
    return b-a if isinstance(a,(int,Decimal)) and isinstance(b,(int,Decimal)) else None
def compare(p,old,new):
    need(old['Stress']==new['Stress'] and old['SourceSha256']==new['SourceSha256']==p['SourceSha256'] and
        old['ProtocolSha256']==new['ProtocolSha256']==p['ProtocolSha256'] and len(old['CommonBooks'])==len(new['CommonBooks'])==15
        and new['Orders']==0 and not new['CloudActivated'],'PAV_ENGINE_COMPARE_IDENTITY')
    oldbooks={x['Id']:x for x in old['CommonBooks']};newbooks={x['Id']:x for x in new['CommonBooks']}
    need(set(oldbooks)==set(newbooks) and len(newbooks)==15,'PAV_ENGINE_BOOKS')
    comparisons=[]
    for name in sorted(oldbooks):
        a,b=oldbooks[name],newbooks[name]
        need(a['UniverseCount']==b['UniverseCount'],'PAV_ENGINE_UNIVERSE_CHANGED')
        # Registered plan bytes are identical. New engine defaults and newly
        # published fields are part of engine drift, not a reason to hide it.
        profile_diff={k:[a['Profile'].get(k),b['Profile'].get(k)] for k in sorted(set(a['Profile'])|set(b['Profile']))
            if a['Profile'].get(k)!=b['Profile'].get(k)}
        x,y=a['Result'],b['Result'];old_fields={k:x[k] for k in FIELDS};new_fields={k:y[k] for k in FIELDS}
        comparisons.append(dict(Id=name,OriginalProfile=a['Profile'],CurrentProfile=b['Profile'],
            EffectiveProfileChanges=profile_diff,UniverseCount=a['UniverseCount'],
            Original=old_fields,Current=new_fields,Delta={k:numeric_delta(x[k],y[k]) for k in FIELDS},
            ExactReportedFields=all(x[k]==y[k] for k in FIELDS),EventChainEqual=x['EventChainHash']==y['EventChainHash'],
            OriginalWeeks=x['Weeks'],CurrentWeeks=y['Weeks'],OriginalDecisions=x['NativeDecisions'],CurrentDecisions=y['NativeDecisions'],
            OriginalExitReasons=x['ExitReasons'],CurrentExitReasons=y['ExitReasons']))
    return comparisons
def execute(p,work,cost):
    work.mkdir(mode=0o700,parents=True)
    spec=p['Checkpoint']
    root=work/'exact';restore(p,spec,root)
    original=download_original(p,work/'original')
    out=work/'current';out.mkdir()
    PUBLIC.mkdir(exist_ok=True)
    stress=str(p['Stresses'][cost])
    log=PUBLIC/f'S{cost}-progress.log'
    with log.open('w') as f:
        process=subprocess.Popen(['dotnet',pav.REPLAY,'--owner-pav1-market-time',str(root/'pav-market-protocol.json'),
            str(root/'source.json'),str(out),str(root/'verified-protection'),stress],stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in process.stdout:f.write(line);f.flush();print(line.rstrip(),flush=True)
        need(process.wait()==0,'PAV_ENGINE_REPLAY_FAILED')
    current=read(out/'result.json');old=next(x for x in original['Results'] if x['Stress']==p['Stresses'][cost])
    with localcontext() as ctx:
        ctx.prec=60;rows=compare(p,old,current)
    write(PUBLIC/f'S{cost}-comparison.json',dict(Study=p['Study'],Stress=p['Stresses'][cost],
        OriginalRevision=p['OriginalRevision'],CurrentRevision=os.environ['GITHUB_SHA'],Source=spec,
        SourceSha256=p['SourceSha256'],ProtocolSha256=p['ProtocolSha256'],Books=rows,Count=len(rows),
        OriginalResultsModified=False,Orders=0,CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))
    shutil.copyfile(out/'result.json',PUBLIC/f'S{cost}-current-result.json')
def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--cost',type=int,choices=range(3));args=a.parse_args();p=check()
    if args.stage=='evaluate':execute(p,args.work,args.cost)
if __name__=='__main__':main()
