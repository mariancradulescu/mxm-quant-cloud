"""Calibrate original out-of-sample price residuals from a verified public receipt.
No original evaluator, original policy, raw broker feed or account is executed.
"""
import argparse,os,subprocess
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
STUDY='OWNER_INFORMATION_RESIDUAL_CALIBRATION_1'
PROTOCOL=Path('research/information_residual_calibration_1.json')
OUT=Path('information-residual-public')
def check():
    p=read(PROTOCOL)
    need(p['Study']==STUDY and p['PriceInformationOnly'] and not p['PortfolioEvaluated'] and
        p['Orders']==0 and not p['CloudActivated'],'INFORMATION_RESIDUAL_PROTOCOL')
    # Bind this original experiment's actual native defaults. These are not
    # universal restrictions on future registered optimization or research.
    need(p['MinimumDays']==3 and p['MinimumLabels']==12 and p['PriorDays']==3 and str(p['Ridge'])=='0.01' and
        p['LookbackDays']==[0,14] and p['RegisteredComparisons']==336 and p['MatchedIncrementalInformationPairs']==168 and
        not p['OriginalForecastsRefitted'] and p['SourceBrokerRequests']==0,'INFORMATION_RESIDUAL_REGISTERED_NATIVE_SETTINGS')
    return p
def evaluate(work):
    p=check();OUT.mkdir();work.mkdir(parents=True,mode=0o700)
    source=work/'parent';verified_download(p['ParentArtifact'],p['ParentRun'],p['ParentArchiveSha256'],source)
    receipt=read(source/'receipt.json');origins=source/'information-origin-observations.jsonl.gz'
    need(receipt['Study']=='OWNER_CAUSAL_INFORMATION_VALUE_1' and receipt['PriceInformationOnly'] and
        not receipt['FundedNetCertified'] and receipt['OriginObservationsSha256']==p['OriginObservationsSha256']==sha(origins) and
        receipt['ResultSha256']==sha(source/'information.json'),'INFORMATION_RESIDUAL_ORIGINAL_RECEIPT')
    write(OUT/'registration.json',dict(Study=STUDY,ProtocolSha256=sha(PROTOCOL),OriginObservationsSha256=sha(origins),
        ActualRunId=os.environ['GITHUB_RUN_ID'],ActualRevision=os.environ['GITHUB_SHA'],Parent=receipt,
        ExposedDevelopmentOnly=True,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
    subprocess.run(['dotnet','src/Mxm.PathResearch/bin/Release/net10.0/Mxm.PathResearch.dll',
        '--information-residual-calibration',str(origins),str(OUT/'information.json')],check=True)
    d=read(OUT/'information.json');rows=d['Results'];need(d['Study']==STUDY and len(rows)==336 and
        d['OriginObservationsSha256']==p['OriginObservationsSha256'] and d['PriceInformationOnly'] and
        not d['PortfolioEvaluated'] and d['Orders']==0 and not d['CloudActivated'],'INFORMATION_RESIDUAL_ACTUAL_RESULT')
    supported=[r for r in rows if r['Supported']>0]
    pairs={}
    for row in rows:pairs.setdefault((row['Domain'],row['RegimeConditioned'],row['LookbackDays']),{})[row['Model']]=row
    need(len(pairs)==168 and all(len(v)==2 for v in pairs.values()),'INFORMATION_RESIDUAL_MATCHED_CONTROLS')
    effects=[(v['LOCAL_RESIDUAL_CALIBRATION'],v['LOCAL_AND_RELATIONAL_INNOVATION_CALIBRATION']) for v in pairs.values()]
    write(OUT/'receipt.json',dict(Study=STUDY,Rows=len(rows),Supported=len(supported),
        PriceRewardImprovedVsRaw=sum(r['MeanSignedPriceReward']>r['MatchedRawLocalPriceReward'] for r in supported),
        PriceRewardWorseVsRaw=sum(r['MeanSignedPriceReward']<r['MatchedRawLocalPriceReward'] for r in supported),
        IncrementalInformationPairs=len(effects),
        IncrementalPriceRewardImproved=sum(b['MeanSignedPriceReward']>a['MeanSignedPriceReward'] for a,b in effects),
        IncrementalPriceRewardWorse=sum(b['MeanSignedPriceReward']<a['MeanSignedPriceReward'] for a,b in effects),
        IncrementalMaeImproved=sum(b['MeanAbsoluteError']<a['MeanAbsoluteError'] for a,b in effects),
        BothIncrementalImproved=sum(b['MeanSignedPriceReward']>a['MeanSignedPriceReward'] and b['MeanAbsoluteError']<a['MeanAbsoluteError'] for a,b in effects),
        ResultSha256=sha(OUT/'information.json'),ProtocolSha256=sha(PROTOCOL),OriginObservationsSha256=sha(origins),
        PriceInformationOnly=True,FundedNetCertified=False,SourceBrokerRequests=0,IndependentConfirmation=False,Orders=0,CloudActivated=False))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['check','evaluate']);p.add_argument('--work',type=Path);a=p.parse_args()
    if a.stage=='check':check()
    if a.stage=='evaluate':evaluate(a.work)
