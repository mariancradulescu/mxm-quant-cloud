"""Build the original economic implementation with declared IO/recovery changes.
No vendor patching. The modified files are MXM source in this repository only.
"""
import hashlib,json,os,subprocess
from .native_framework_recovery import prepare_framework
from pathlib import Path
ORIGIN='792e74eeb043dccb2f5f33bf7ebb224fac86a7ac'
BASE='eb57c69fa76901f597b32dc294970b781875d257'
ROOT='src/Mxm.Core/'
ALLOWED={ROOT+'NativeHistoricalCheckpointJson.cs',ROOT+'NativeUnifiedPortfolioEngine.cs',
    ROOT+'NativeUnifiedPortfolioEngine.DecisionMemory.cs',
    'src/Mxm.Replay/IntegratedEconomicReplay.CompetitiveFamilies.cs',
    'src/Mxm.Replay/IntegratedEconomicReplay.OriginalStageFeedback.cs'}
def git(*args):return subprocess.check_output(['git',*args])
def main():
    actual_revision=os.environ['GITHUB_SHA']
    revision=os.environ.get('MXM_ORIGINAL_IO_PATCH_REVISION',actual_revision)
    work=Path(os.environ['RUNNER_TEMP'])/'mxm-original-native'
    changed=set(git('diff','--name-only',BASE,revision,'--','src/').decode().splitlines())
    if changed!=ALLOWED:raise ValueError('undeclared source changes in original economic recovery build')
    patch=git('diff','--binary',BASE,revision,'--','src/')
    subprocess.run(['git','worktree','add','--detach',str(work),ORIGIN],check=True)
    subprocess.run(['git','apply','--check','-'],cwd=work,input=patch,check=True)
    subprocess.run(['git','apply','-'],cwd=work,input=patch,check=True)
    expected={}
    for path in sorted(p for p in ALLOWED if p.startswith(ROOT)):
        old=git('show',ORIGIN+':'+path).decode();text=old
        if path.endswith('NativeHistoricalCheckpointJson.cs'):
            text=text.replace('    sealed class CheckpointStringConverter : JsonConverter<string>',
                '    public sealed class CheckpointStringConverter : JsonConverter<string>')
        elif path.endswith('NativeUnifiedPortfolioEngine.cs'):
            target='    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]\n    public string? OriginalDecisionArchive { get; init; }'
            text=text.replace(target,'    [System.Text.Json.Serialization.JsonConverter(typeof(NativeHistoricalCheckpointJson.CheckpointStringConverter))]\n'+target)
        else:
            target='    public object OriginalMemoryFootprint()=>originalDecisionMemory.Footprint();'
            text=text.replace(target,target+'\n    internal NativeEurDevelopmentProfile? OriginalResearchProfile=>eurDevelopmentProfile;')
        if text==old or (work/path).read_text()!=text:raise ValueError('unexpected economic Core change: '+path)
        expected[path]=hashlib.sha256(text.encode()).hexdigest()
    manifest=[]
    for path in sorted((work/'src/Mxm.Core').glob('*.cs')):
        rel=path.relative_to(work).as_posix();raw=path.read_bytes();old=git('show',ORIGIN+':'+rel)
        if raw!=old and rel not in expected:raise ValueError('economic source was modified: '+rel)
        manifest.append(dict(Path=rel,OriginalSha256=hashlib.sha256(old).hexdigest(),BuildSha256=hashlib.sha256(raw).hexdigest(),
            Identical=raw==old,DeclaredIoOrInspectionChange=rel in expected))
    out=Path('original-native-build-public');out.mkdir()
    (out/'source.patch').write_bytes(patch)
    (out/'framework-migration.json').write_text(json.dumps(prepare_framework(work),indent=2)+'\n')
    subprocess.run(['dotnet','build',str(work/'src/Mxm.Replay'),'--configuration','Release','--nologo'],check=True,cwd=work)
    dll=work/'src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll'
    (out/'source-manifest.json').write_text(json.dumps(dict(OriginalEconomicRevision=ORIGIN,AdapterPatchBase=BASE,
        AdapterPatchRevision=revision,ActualRecoveryRevision=actual_revision,PatchSha256=hashlib.sha256(patch).hexdigest(),Core=manifest,
        DeclaredAdapterFiles=sorted(ALLOWED-set(expected)),NativeDllSha256=hashlib.sha256(dll.read_bytes()).hexdigest(),
        ExcludesLaterManagementAndIndexChanges=True,Orders=0,CloudActivated=False),indent=2)+'\n')
    with open(os.environ['GITHUB_ENV'],'a') as output:output.write('MXM_ORIGINAL_REPLAY_DLL='+str(dll)+'\n')
if __name__=='__main__':main()
