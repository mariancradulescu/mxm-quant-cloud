"""Compare unchanged native C# under actual net6 and net10 runtimes.
Synthetic/component migration evidence only; not a replay of original policies.
"""
import argparse,hashlib,json,os,re,shutil,statistics,subprocess,sys,time
from decimal import Decimal
from pathlib import Path
from .ctrader_net10_validation import ROOT,Evidence,sources,sha,write

def parsed_lines(path):
    result=[]
    for line in path.read_text().splitlines():
        if line.startswith(('MXM_FRAMEWORK_RUNTIME ','PASS ')):continue
        positions=[i for i in [line.find('{'),line.find('[')] if i>=0]
        if not positions:continue
        at=min(positions)
        try:value=json.loads(line[at:],parse_float=Decimal)
        except ValueError:continue
        result.append((line[:at].strip(),value))
    return result
def differences(a,b,path='$',limit=30):
    if a==b:return []
    if isinstance(a,dict) and isinstance(b,dict):
        rows=[]
        for key in sorted(a.keys()|b.keys()):
            rows+=differences(a.get(key),b.get(key),path+'.'+str(key),limit-len(rows))
            if len(rows)>=limit:break
        return rows
    if isinstance(a,(list,tuple)) and isinstance(b,(list,tuple)):
        if len(a)!=len(b):return [dict(Path=path,BeforeCount=len(a),AfterCount=len(b))]
        rows=[]
        for i,(x,y) in enumerate(zip(a,b)):
            rows+=differences(x,y,path+'['+str(i)+']',limit-len(rows))
            if len(rows)>=limit:break
        return rows
    return [dict(Path=path,Before=str(a)[:350],After=str(b)[:350])]
def resource(path):
    return json.loads(path.read_text())
def measure(path,args):
    # A fresh Python supervisor for each repetition gives process-specific
    # child usage without depending on an optional /usr/bin/time installation.
    import resource as usage
    if not sys.platform.startswith('linux'):raise ValueError('LINUX_RUSAGE_KIB_REQUIRED')
    start=time.monotonic();result=subprocess.run(args,stdin=subprocess.DEVNULL)
    write(path,dict(MaximumResidentKiB=usage.getrusage(usage.RUSAGE_CHILDREN).ru_maxrss,
        WallSeconds=time.monotonic()-start,Measurement='LINUX_RUSAGE_CHILDREN_FRESH_SUPERVISOR'))
    return result.returncode
def evaluate(work,out,dotnet,repetitions):
    e=Evidence(out);work.mkdir(parents=True)
    receipt=dict(Study='NATIVE_FRAMEWORK_6_10_PARITY_1',Synthetic=True,SourceBrokerRequests=0,
        OriginalEconomicPoliciesReplayed=0,SourceModification='PROJECT_TARGETS_AND_TEST_ONLY_RUNTIME_INSTRUMENTATION',
        ProductionCSharpSourceModified=False,LiveOrDemoOrders=0,CloudActivated=False,IndependentConfirmation=False,
        FinalSingleCbotFootprintMeasured=False,FullAuthenticPortfolioMigrationCertified=False,
        ActualRun=os.environ.get('GITHUB_RUN_ID'),ActualRevision=os.environ.get('GITHUB_SHA'))
    try:
        all_runs={};variants={}
        for tfm in ['net6.0','net10.0']:
            variant=work/tfm;variants[tfm]=variant
            for name in ['Mxm.Core','Mxm.Cloud','Mxm.Replay']:
                shutil.copytree(ROOT/'src'/name,variant/'src'/name,ignore=shutil.ignore_patterns('bin','obj'))
            shutil.copytree(ROOT/'tests/Mxm.Checks',variant/'tests/Mxm.Checks',ignore=shutil.ignore_patterns('bin','obj'))
            shutil.copyfile(ROOT/'Directory.Build.props',variant/'Directory.Build.props')
            if sources(variant)!=sources(ROOT):raise ValueError('NATIVE_FRAMEWORK_SOURCE_IDENTITY')
            instrumentation=variant/'tests/Mxm.Checks/MigrationRuntimeIdentity.cs'
            instrumentation.write_text('using System; using System.Reflection; using System.Runtime.CompilerServices; using System.Runtime.InteropServices; using System.Runtime.Versioning; using System.Text.Json; using Mxm.Core; internal static class MigrationRuntimeIdentity { [ModuleInitializer] internal static void Emit() { Console.WriteLine("MXM_FRAMEWORK_RUNTIME "+JsonSerializer.Serialize(new { Runtime=RuntimeInformation.FrameworkDescription,Version=Environment.Version.ToString(),CoreFramework=typeof(NativeFundedLedger).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName,TestFramework=typeof(MigrationRuntimeIdentity).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName})); } }')
            project=variant/'tests/Mxm.Checks/Mxm.Checks.csproj'
            e.call(tfm+'-build',[dotnet,'build',project,'-c','Release','-p:MxmTargetFramework='+tfm,
                '-p:LangVersion=12.0','-p:CheckEolTargetFramework=false','-v:minimal'])
            dll=project.parent/'bin/Release'/tfm/'Mxm.Checks.dll'
            env=dict(os.environ,DOTNET_ROLL_FORWARD='LatestPatch')
            runs=[]
            for repetition in range(repetitions):
                label=tfm+'-checks-'+str(repetition);usage=out/(label+'.resource.json')
                text,code=e.call(label,[sys.executable,'-m','research.native_framework_parity','--measure',usage,'--',dotnet,dll],env=env)
                count=re.search(r'PASS (\d+) recovery/',text)
                runtime=next(json.loads(s.split(' ',1)[1]) for s in text.splitlines() if s.startswith('MXM_FRAMEWORK_RUNTIME '))
                expected=6 if tfm=='net6.0' else 10
                if code or count is None or int(runtime['Version'].split('.')[0])!=expected or runtime['CoreFramework']!=f'.NETCoreApp,Version=v{expected}.0':raise ValueError('ACTUAL_NATIVE_RUNTIME_OR_CHECKS')
                runs.append(dict(Repetition=repetition,ChecksPassed=int(count.group(1)),Runtime=runtime,**resource(usage)))
            env['MXM_FRAMEWORK_PARITY_DETAIL']='1'
            e.call(tfm+'-lifecycle',[dotnet,dll,'--cpe1-technical-parity'],env=env)
            all_runs[tfm]=runs
        baselines={tfm:parsed_lines(out/(tfm+'-checks-0.stdout.txt')) for tfm in variants}
        traces={tfm:parsed_lines(out/(tfm+'-lifecycle.stdout.txt')) for tfm in variants}
        shape={tfm:dict(CheckJsonObjects=len(baselines[tfm]),LifecycleJsonObjects=len(traces[tfm]),
            DetailedScenarios=[v['Scenario'] for label,v in traces[tfm] if label=='MXM_FRAMEWORK_LIFECYCLE_DETAIL']) for tfm in variants}
        if any(not s['CheckJsonObjects'] or len(s['DetailedScenarios'])!=5 for s in shape.values()):raise ValueError('NONEMPTY_ECONOMIC_TRACE_REQUIRED')
        stable={tfm:all(parsed_lines(out/(tfm+'-checks-'+str(i)+'.stdout.txt'))==baselines[tfm] for i in range(repetitions)) for tfm in variants}
        exact=baselines['net6.0']==baselines['net10.0'];lifecycle=traces['net6.0']==traces['net10.0']
        write(out/'native-source-manifest.json',sources(ROOT))
        receipt.update(NativeSourceFiles=len(sources(ROOT)),NativeSourceManifestSha256=sha(out/'native-source-manifest.json'),
            Runs=all_runs,OutputShape=shape,RawEvidenceSha256={p.name:sha(p) for p in out.glob('*.stdout.txt')},
            WithinRuntimeRepeatedOutputsExact=stable,FullCheckJsonOutputsExactAcrossRuntimes=exact,
            LifecycleAndRestartTracesExactAcrossRuntimes=lifecycle,
            CheckOutputDifferences=differences(baselines['net6.0'],baselines['net10.0']),
            LifecycleDifferences=differences(traces['net6.0'],traces['net10.0']),
            Performance={tfm:dict(MedianWallSeconds=statistics.median(r['WallSeconds'] for r in runs),
                PeakResidentKiB=max(r['MaximumResidentKiB'] for r in runs)) for tfm,runs in all_runs.items()},
            PerformanceScope='FULL_SYNTHETIC_CHECK_PROCESS_NOT_SINGLE_FINAL_CBOT_OR_AUTHENTIC_RESEARCH_BOOK',
            FrameworkMigrationSyntheticParityDemonstrated=exact and lifecycle and all(stable.values()))
        if not exact or not lifecycle or not all(stable.values()):raise ValueError('FRAMEWORK_PARITY_DIFFERENCE_REQUIRES_REVIEW')
    finally:receipt['Stages']=e.rows;write(out/'receipt.json',receipt)

if __name__=='__main__':
    if len(sys.argv)>1 and sys.argv[1]=='--measure':
        if sys.argv[3]!='--':raise ValueError('MEASUREMENT_COMMAND_SEPARATOR_REQUIRED')
        sys.exit(measure(Path(sys.argv[2]),sys.argv[4:]))
    p=argparse.ArgumentParser();p.add_argument('--work',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--dotnet',default='dotnet');p.add_argument('--repetitions',type=int,default=3);a=p.parse_args()
    if a.repetitions<1:raise ValueError('REPETITIONS_REQUIRED')
    evaluate(a.work.resolve(),a.out.resolve(),a.dotnet,a.repetitions)
