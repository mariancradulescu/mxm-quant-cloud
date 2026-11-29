"""Consolidate completed native results after a post-result export failure; no replay."""
import argparse
from collections import Counter
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_pav1_risk_marginal as marginal
RUN=46251426868
ARTIFACTS=[dict(Id=15306860242,Sha256='fc87e8ab7a6db786e76c34b6c19f403efe92dd65d1e99faf4329d81665232160'),
    dict(Id=15306297164,Sha256='60c5a28a6b7b3cb04fa7539d289fae679a43026c124c79b36a69fe0247b8cc05'),
    dict(Id=15305894456,Sha256='352b9fa94e6fdc8ad8e5cb96496e9cb8c9241062ca33cad59506359664f9a0dc')]
OUT=Path('risk-marginal-archive-public')
def compare(a,b):
    x,y=a['Result'],b['Result']
    fields=('Closed','ClosedGrossEur','ClosedNetEur','AllTerminalNetEur','UnknownEquityClocks','SampledDrawdown','Hard21AllFullRegisteredWeeks',
        'CommissionEur','SpreadEur','SlippageEur','ConversionEur','FundingSettlementsEur','OpenPositions','PendingIntents')
    def diff(key,fields):
        def counts(book):return Counter(tuple(t.get(k) for k in fields) for t in book['Details'][key])
        first,second=counts(a),counts(b)
        return dict(Control=sum(first.values()),Alternative=sum(second.values()),Shared=sum((first&second).values()),
            ControlOnly=sum((first-second).values()),AlternativeOnly=sum((second-first).values()))
    reasons={k:y['NativeDecisions'].get(k,0)-x['NativeDecisions'].get(k,0) for k in sorted(set(x['NativeDecisions'])|set(y['NativeDecisions']))}
    gaps=[dict(Book=label,At=row['At'],Held=row.get('Held'),Pending=row.get('Pending'),FundingWindowsWithoutCeiling=row.get('FundingWindowsWithoutCeiling'))
          for label,book in [('CONTROL',a),('ALTERNATIVE',b)] for row in book['Details']['EquityPath'] if row.get('EquityEur') is None]
    return dict(Control=a['Id'],Alternative=b['Id'],ControlResult={k:x.get(k) for k in fields},AlternativeResult={k:y.get(k) for k in fields},
        Delta={k:y[k]-x[k] if type(x.get(k)) in (int,Decimal) and type(y.get(k)) in (int,Decimal) else None for k in fields},
        EventChainEqual=x['EventChainHash']==y['EventChainHash'],
        Admissions=diff('Admissions',('Symbol','Side','Units','DecisionAt','FillAt')),
        CompletedEconomicEpisodes=diff('Episodes',('Symbol','Family','Side','Units','OpenAt','CloseAt','GrossEur','NetEur','ExitReason')),
        DecisionCounterDelta={k:v for k,v in reasons.items() if v},UnknownEquityFromArchivedPaths=gaps,MissingOriginalGapDetailNotRecreated=True)
def run(work):
    parent=marginal.check();work.mkdir(parents=True);OUT.mkdir();reports=[]
    for cost,artifact in enumerate(ARTIFACTS):
        root=work/f'S{cost}';verified_download(artifact['Id'],RUN,artifact['Sha256'],root)
        original=parent['ParentArtifacts'][cost];controls=work/f'control-S{cost}'
        verified_download(original['Id'],parent['ParentRun'],original['Sha256'],controls)
        x=read(controls/'result.json');y=read(root/'result.json')
        need(y['Study']==parent['Study'] and y['Stress']==x['Stress']==parent['Stresses'][cost] and
            y['SourceSha256']==x['SourceSha256'] and y['ProtocolSha256']==sha(root/'registered-plan.json') and
            x['ProtocolSha256']==sha(controls/'registered-plan.json') and y['SharedPortfolioEvaluations']==3 and
            x['Orders']==y['Orders']==0 and not x['CloudActivated'] and not y['CloudActivated'],'RISK_ARCHIVE_RESULT_BINDING')
        prior={b['Id']:b for b in x['CommonBooks']};new={b['Id']:b for b in y['CommonBooks']}
        for n in (25,61):
            a=prior[f'PAV1_NORM_RISK_{n}'];b=new[f'PAV1_NORM_RISK_ALLOCATE_{n}']
            # Compare registered plan profiles rather than default-expanded serialized engine profiles.
            reports.append(dict(Stress=y['Stress'],Scope=n,SourceArtifact=artifact,ControlArtifact=original,**compare(a,b)))
    need(len(reports)==6,'RISK_ARCHIVE_SCOPE')
    write(OUT/'summary.json',dict(Study='OWNER_RISK_MARGINAL_ARCHIVE_1',Reports=reports,RecoveredActiveEvaluations=6,Replays=0,
        OriginalGapExportAvailable=False,IndependentConfirmation=False,Orders=0,CloudActivated=False))
    print('RISK_ARCHIVE_CONSOLIDATED '+exact_json(dict(Pairs=len(reports),ChangedCompletedEpisodes=sum(x['CompletedEconomicEpisodes']['AlternativeOnly'] for x in reports))),flush=True)
def selftest():
    a=dict(Id='A',Result=dict(EventChainHash='a',NativeDecisions={'WAIT':1},Closed=0),Details=dict(Admissions=[],Episodes=[],EquityPath=[]))
    b=dict(a,Id='B',Result=dict(a['Result'],EventChainHash='b',NativeDecisions={'WAIT':2}))
    r=compare(a,b);assert not r['EventChainEqual'] and r['DecisionCounterDelta']=={'WAIT':1}
    assert r['CompletedEconomicEpisodes']['AlternativeOnly']==0
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','recover']);a.add_argument('--work',type=Path);v=a.parse_args();marginal.check();selftest()
    if v.stage=='recover':run(v.work)
