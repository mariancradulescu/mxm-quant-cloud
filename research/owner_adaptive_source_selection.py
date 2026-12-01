"""Information-only prospective source selection; no economic replay or collection."""
import argparse
from pathlib import Path
import subprocess
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from . import owner_complementary_sources as parent
from . import owner_estate_staged_recovery as staged

REG=Path('research/adaptive_source_selection_1.json')
OUT=Path('adaptive-source-selection-public')
STUDY='OWNER_ADAPTIVE_SOURCE_SELECTION_1'

def check():
    p=read(REG);base=parent.check()
    need(p['Study']==STUDY and p['ParentStudy']==base['Study'] and
        p['SourceSha256']==base['SourceSha256'] and p['ParentProtocolSha256']==base['ParentProtocolSha256'] and
        p['Exposure']=='PROJECT_EXPOSED_CONDITIONAL_DEVELOPMENT' and
        p['Masks']==base['Masks'] and p['HorizonBars']==base['HorizonBars'] and p['FixedControls']==[0,4] and
        p['Selection']=='PAIRED_DAY_LOCAL_CONTROL_ONE_SE' and
        p['Regime']=='PREDECISION_ACTIVITY_AND_RANGE_RELATIVE_TO_PREVIOUS_SIX_BARS' and
        p['SourceBrokerRequests']==p['PortfolioEvaluations']==p['Orders']==0 and
        not p['IndependentConfirmation'] and not p['CloudActivated'] and not p['EconomicPromotion'],
        'ADAPTIVE_SOURCE_REGISTRATION')
    return p

def evaluate(work):
    p=check();root,receipt=staged.restore_source(work)
    need(receipt['SourceSha256']==p['SourceSha256'] and receipt['ProtocolSha256']==p['ParentProtocolSha256'],
        'ADAPTIVE_SOURCE_IDENTITY')
    oldplan=read(root/'plan.json');names=read(Path('research/pav1_market_time_fx_1.json'))['Instruments']
    need(len(names)==25 and len(oldplan['OriginalInstruments'])==61 and set(names)<=set(oldplan['OriginalInstruments']),
        'ADAPTIVE_SOURCE_UNIVERSE')
    plan=dict(oldplan,Study=parent.STUDY,OriginalInstruments=names,Variants=parent.variants())
    path=work/'adaptive-information-plan.json';write(path,plan)
    OUT.mkdir()
    with (OUT/'progress.log').open('w') as log:
        proc=subprocess.Popen(['dotnet',parent.REPLAY,'--owner-complementary-information',
            str(path),str(root/'source.json'),str(OUT/'information.json')],
            stdout=subprocess.PIPE,stderr=subprocess.STDOUT,text=True)
        for line in proc.stdout:
            log.write(line);log.flush();print(line.rstrip(),flush=True)
        need(proc.wait()==0,'ADAPTIVE_SOURCE_NATIVE')
    result=read(OUT/'information.json');adaptive=result['AdaptiveSourceSelection']
    need(result['Study']==parent.STUDY and result['SourceSha256']==p['SourceSha256'] and
        result['ProtocolSha256']==sha(path) and result['Masks']==p['Masks'] and
        result['SameSupportAcrossAblations'] and result['Orders']==0 and not result['CloudActivated'] and
        not result['PortfolioEvaluated'] and not result['IndependentConfirmation'] and
        adaptive['Method']==p['Selection'] and adaptive['Regime']==p['Regime'] and
        not adaptive['EconomicPolicyChanged'] and adaptive['CommonSupport']==result['CommonSymbolHorizonClocks'] and
        adaptive['CommonSupport']>0 and
        sum(row['Count'] for row in adaptive['Daily'])==adaptive['CommonSupport'] and
        all(sum(m['Count'] for m in row['SelectedMasks'])==row['Count'] for row in adaptive['Daily']) and
        sum(row['Observations'] for row in adaptive['Summaries'])==adaptive['CommonSupport'],
        'ADAPTIVE_SOURCE_RESULT_BINDING')
    write(OUT/'summary.json',dict(Study=STUDY,RegistrationSha256=sha(REG),SourceSha256=p['SourceSha256'],
        ParentProtocolSha256=p['ParentProtocolSha256'],NativeProtocolSha256=sha(path),
        InformationSha256=sha(OUT/'information.json'),CommonSupport=adaptive['CommonSupport'],
        Summaries=adaptive['Summaries'],SourceBrokerRequests=0,PortfolioEvaluations=0,Orders=0,
        CloudActivated=False,IndependentConfirmation=False,EconomicPromotion=False))

if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path)
    v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
