"""Original economic source plus explicitly bounded checkpoint IO changes only."""
import hashlib,json,os,subprocess
from pathlib import Path
from . import original_recovery_native_build as previous
BASE='010f7bb1a2f7f9fa2821e091fc4866d5b2bdf2b3'
# The historical original must not inherit subsequent economic research changes.
IO_PATCH_REVISION='500cd3eb9f495e3d8e947c09ad9705158ddda558'
FILES=[
 'src/Mxm.Core/NativeHistoricalCheckpointJson.cs',
 'src/Mxm.Core/NativeOriginalDecisionMemory.cs',
 'src/Mxm.Core/NativeUnifiedPortfolioEngine.cs',
 'src/Mxm.Core/NativeUnifiedPortfolioEngine.DecisionMemory.cs',
 'src/Mxm.Core/NativeUnifiedPortfolioEngine.EurCheckpoint.cs',
 'src/Mxm.Replay/IntegratedEconomicReplay.CompetitiveFamilies.cs',
 'src/Mxm.Replay/IntegratedEconomicReplay.OriginalStageFeedback.cs',
 'src/Mxm.Replay/IntegratedEconomicReplay.EurResume.cs']
def main():
    os.environ['MXM_ORIGINAL_IO_PATCH_REVISION']='0d5383bcdc7caefb83257fa7619dd538cb960d42'
    previous.main()
    work=Path(os.environ['RUNNER_TEMP'])/'mxm-original-native'
    patch=previous.git('diff','--binary',BASE,IO_PATCH_REVISION,'--',*FILES)
    if not patch:raise ValueError('streaming IO patch missing')
    subprocess.run(['git','apply','--check','-'],cwd=work,input=patch,check=True)
    subprocess.run(['git','apply','-'],cwd=work,input=patch,check=True)
    out=Path('original-native-build-public');(out/'streaming-io.patch').write_bytes(patch)
    subprocess.run(['dotnet','build',str(work/'src/Mxm.Replay'),'-c','Release','--nologo','-p:TargetFramework=net10.0'],cwd=work,check=True)
    manifest=[]
    for path in sorted((work/'src/Mxm.Core').glob('*.cs')):
        rel=path.relative_to(work).as_posix();raw=path.read_bytes();old=previous.git('show',previous.ORIGIN+':'+rel)
        if raw!=old and rel not in FILES:raise ValueError('undeclared original Core change: '+rel)
        manifest.append(dict(Path=rel,OriginalSha256=hashlib.sha256(old).hexdigest(),BuildSha256=hashlib.sha256(raw).hexdigest(),
            Identical=raw==old,DeclaredCheckpointIoChange=rel in FILES))
    dll=work/'src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll'
    (out/'streaming-source-manifest.json').write_text(json.dumps(dict(OriginalEconomicRevision=previous.ORIGIN,
        PreviousIoRevision=os.environ['MXM_ORIGINAL_IO_PATCH_REVISION'],StreamingPatchBase=BASE,
        ActualRevision=os.environ['GITHUB_SHA'],IoPatchRevision=IO_PATCH_REVISION,PatchSha256=hashlib.sha256(patch).hexdigest(),Core=manifest,
        NativeDllSha256=hashlib.sha256(dll.read_bytes()).hexdigest(),DeclaredSourceFiles=FILES,
        EconomicDecisionChanges=False,CloudAutonomousRecoveryCertified=False,Orders=0,CloudActivated=False),indent=2)+'\n')
if __name__=='__main__':main()
