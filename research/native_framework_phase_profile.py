"""Locate measured migration costs without changing native economic C#.
Only temporary test copies are instrumented. Synthetic checks, not a final
cBot or an authentic funded research policy, define this process workload.
"""
import argparse,json,os,re,shutil
from pathlib import Path
from .ctrader_net10_validation import ROOT,Evidence,sources,sha,write
from .native_framework_parity import parsed_lines

def profile(work,out,dotnet):
    e=Evidence(out);work.mkdir(parents=True)
    receipt=dict(Study='NATIVE_FRAMEWORK_PHASE_PROFILE_1',Synthetic=True,ProductionCSharpSourceModified=False,
        FinalSingleCbotFootprintMeasured=False,OriginalEconomicPoliciesReplayed=0,SourceBrokerRequests=0,
        Orders=0,CloudActivated=False,IndependentConfirmation=False,PhaseInstrumentationIsTestOnly=True)
    try:
        results={};economic={}
        for tfm,major in [('net6.0',6),('net10.0',10)]:
            variant=work/tfm
            for name in ['Mxm.Core','Mxm.Cloud','Mxm.Replay']:
                shutil.copytree(ROOT/'src'/name,variant/'src'/name,ignore=shutil.ignore_patterns('bin','obj'))
            shutil.copytree(ROOT/'tests/Mxm.Checks',variant/'tests/Mxm.Checks',ignore=shutil.ignore_patterns('bin','obj'))
            shutil.copyfile(ROOT/'Directory.Build.props',variant/'Directory.Build.props')
            if sources(variant)!=sources(ROOT):raise ValueError('PROFILE_PRODUCTION_SOURCE_IDENTITY')
            program=variant/'tests/Mxm.Checks/Program.cs';original=program.read_text()
            def wrap(match):
                phase=match.group(1)
                return ('{ long mxmBefore=System.GC.GetTotalAllocatedBytes(true); int[] mxmGc={System.GC.CollectionCount(0),System.GC.CollectionCount(1),System.GC.CollectionCount(2)}; '
                    'var mxmTimer=System.Diagnostics.Stopwatch.StartNew(); '+phase+'.Run(Check); mxmTimer.Stop(); '
                    'long mxmAllocated=System.GC.GetTotalAllocatedBytes(true)-mxmBefore; '
                    'System.Console.Error.WriteLine("MXM_FRAMEWORK_PHASE_USAGE "+System.Text.Json.JsonSerializer.Serialize(new{Phase="'+phase+'",Milliseconds=mxmTimer.Elapsed.TotalMilliseconds,AllocatedBytes=mxmAllocated,Collections=new[]{System.GC.CollectionCount(0)-mxmGc[0],System.GC.CollectionCount(1)-mxmGc[1],System.GC.CollectionCount(2)-mxmGc[2]}})); }')
            instrumented,count=re.subn(r'^([A-Za-z0-9_]+)\.Run\(Check\);$',wrap,original,flags=re.M)
            if count<1:raise ValueError('PROFILE_PHASES_NOT_FOUND')
            program.write_text(instrumented)
            (program.parent/'ProfileRuntime.cs').write_text('using System; using System.Runtime.CompilerServices; using System.Runtime.InteropServices; using System.Text.Json; internal static class ProfileRuntime { [ModuleInitializer] internal static void Emit(){Console.WriteLine("MXM_FRAMEWORK_RUNTIME "+JsonSerializer.Serialize(new{Version=Environment.Version.ToString(),Runtime=RuntimeInformation.FrameworkDescription}));}}')
            e.call(tfm+'-profile-build',[dotnet,'build',program.parent/'Mxm.Checks.csproj','-c','Release',
                '-p:MxmTargetFramework='+tfm,'-p:LangVersion=12.0','-p:CheckEolTargetFramework=false','-v:minimal'])
            text,_=e.call(tfm+'-profile',[dotnet,program.parent/'bin/Release'/tfm/'Mxm.Checks.dll'],env=dict(os.environ,DOTNET_ROLL_FORWARD='LatestPatch'))
            runtime=next(json.loads(s.split(' ',1)[1]) for s in text.splitlines() if s.startswith('MXM_FRAMEWORK_RUNTIME '))
            if int(runtime['Version'].split('.')[0])!=major or not re.search(r'PASS (\d+) recovery/',text):raise ValueError('PROFILE_ACTUAL_RUNTIME_OR_CHECKS')
            rows=[json.loads(line.split(' ',1)[1]) for line in (out/(tfm+'-profile.stderr.txt')).read_text().splitlines() if line.startswith('MXM_FRAMEWORK_PHASE_USAGE ')]
            if len(rows)!=count:raise ValueError('PROFILE_PHASE_INVENTORY')
            economic[tfm]=parsed_lines(out/(tfm+'-profile.stdout.txt'))
            results[tfm]=dict(Runtime=runtime,ChecksPassed=int(re.search(r'PASS (\d+) recovery/',text).group(1)),
                InstrumentedPhases=count,TotalPhaseMilliseconds=sum(r['Milliseconds'] for r in rows),
                TotalPhaseAllocatedBytes=sum(r['AllocatedBytes'] for r in rows),Phases=rows)
        baseline={r['Phase']:r for r in results['net6.0']['Phases']}
        compared=[dict(Phase=r['Phase'],Net6Milliseconds=baseline[r['Phase']]['Milliseconds'],Net10Milliseconds=r['Milliseconds'],
            DeltaMilliseconds=r['Milliseconds']-baseline[r['Phase']]['Milliseconds'],Net6AllocatedBytes=baseline[r['Phase']]['AllocatedBytes'],
            Net10AllocatedBytes=r['AllocatedBytes'],DeltaAllocatedBytes=r['AllocatedBytes']-baseline[r['Phase']]['AllocatedBytes']) for r in results['net10.0']['Phases']]
        if not economic['net6.0'] or economic['net6.0']!=economic['net10.0']:raise ValueError('PROFILE_ECONOMIC_OUTPUT_DIFFERENCE')
        write(out/'native-source-manifest.json',sources(ROOT))
        receipt.update(NativeSourceFiles=len(sources(ROOT)),NativeSourceManifestSha256=sha(out/'native-source-manifest.json'),
            Runs=results,EconomicJsonOutputsExactAcrossRuntimes=True,ComparedPhases=compared,
            Interpretation='ONE_COLD_PROFILE_PER_RUNTIME_NONINTERLEAVED_LOCAL_EXPLORATORY_NOT_A_PERFORMANCE_CERTIFICATE',
            Measurement='Stopwatch_and_GC.GetTotalAllocatedBytes_true_per_test_group_includes_small_fixed_instrumentation_overhead')
    finally:receipt['Stages']=e.rows;write(out/'receipt.json',receipt)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--work',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--dotnet',default='dotnet');a=p.parse_args()
    profile(a.work.resolve(),a.out.resolve(),a.dotnet)
