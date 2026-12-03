"""Balanced local JIT control for the observed net10 cold-process regression.
Documented runtime setting, same existing native DLL and same synthetic checks.
No production defaults, vendor files, economics, orders or Cloud are changed.
"""
import argparse,json,os,re,statistics,sys
from pathlib import Path
from .ctrader_net10_validation import Evidence,sha,write

def evaluate(dll,out,dotnet):
    e=Evidence(out);receipt=dict(Study='NATIVE_NET10_TIERED_PGO_CONTROL_1',Synthetic=True,
        SettingAuthority='https://learn.microsoft.com/en-us/dotnet/core/runtime-config/compilation',
        CheckAssemblySha256=sha(dll),CoreAssemblySha256=sha(dll.parent/'Mxm.Core.dll'),
        ConfigurationChangedOnlyForTheseChildProcesses=True,ProductionDefaultsChanged=False,
        FinalCbotFootprintMeasured=False,OriginalEconomicPoliciesReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,IndependentConfirmation=False)
    try:
        runs=[]
        for index,variant in enumerate(['DEFAULT','PGO_OFF','PGO_OFF','DEFAULT','DEFAULT','PGO_OFF']):
            env=dict(os.environ,DOTNET_ROLL_FORWARD='LatestPatch');env.pop('DOTNET_TieredPGO',None)
            if variant=='PGO_OFF':env['DOTNET_TieredPGO']='0'
            label=str(index)+'-'+variant;usage=out/(label+'.resource.json')
            text,_=e.call(label,[sys.executable,'-m','research.native_framework_parity','--measure',usage,'--',dotnet,dll],env=env)
            runtime=next(json.loads(s.split(' ',1)[1]) for s in text.splitlines() if s.startswith('MXM_FRAMEWORK_RUNTIME '))
            count=re.search(r'PASS (\d+) recovery/',text)
            if not count or not runtime['Version'].startswith('10.'):raise ValueError('NET10_ACTUAL_RUNTIME_AND_CHECKS_REQUIRED')
            runs.append(dict(Index=index,Variant=variant,Runtime=runtime,ChecksPassed=int(count.group(1)),
                StdoutSha256=sha(out/(label+'.stdout.txt')),**json.loads(usage.read_text())))
        exact=len({r['StdoutSha256'] for r in runs})==1
        receipt.update(Runs=runs,AllSixCompleteStdoutBytesExact=exact,Resources={variant:dict(
            MedianWallSeconds=statistics.median(r['WallSeconds'] for r in runs if r['Variant']==variant),
            PeakResidentKiB=max(r['MaximumResidentKiB'] for r in runs if r['Variant']==variant)) for variant in ['DEFAULT','PGO_OFF']},
            Scope='SAME_COLD_SYNTHETIC_CHECK_PROCESS_ONE_HOST_EXPLORATORY_NOT_FINAL_CBOT_OR_LONG_PORTFOLIO',
            SettingIsExperimentalNotOwnerOrPlatformConstraint=True)
        if not exact:raise ValueError('JIT_CONTROL_COMPLETE_OUTPUT_DIFFERENCE_REQUIRES_REVIEW')
    finally:receipt['Stages']=e.rows;write(out/'receipt.json',receipt)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--checks-dll',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--dotnet',default='dotnet');a=p.parse_args()
    evaluate(a.checks_dll.resolve(),a.out.resolve(),a.dotnet)
