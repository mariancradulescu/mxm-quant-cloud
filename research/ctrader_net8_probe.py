"""Official compiler discovery, not execution of an algo.

Preserve prior 5.10.6 and NuGet CT0004 evidence in git history. No authentication,
account commands, broker connection, run, backtest, optimization, or deployment.
Each runner is disposable. The diagnostic algo is not a release artifact.
"""
import hashlib
import json
import os
import pathlib
import platform
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import urllib.request
import zipfile

ROOT=pathlib.Path.cwd()
OUT=ROOT/'net8-probe-public'
OUT.mkdir(exist_ok=False)
WORK=pathlib.Path(tempfile.mkdtemp(prefix='mxm-compiler-',dir=os.environ.get('RUNNER_TEMP')))
USER_DIR=pathlib.Path.home()
MODE=sys.argv[1]
IMAGE='ghcr.io/spotware/ctrader-console:latest'
records=[]
def call(label,args,cwd=None,timeout=240,env=None):
    try:
        p=subprocess.run([str(x) for x in args],cwd=cwd,env=env,stdin=subprocess.DEVNULL,stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=timeout)
        data,err,rc=p.stdout,p.stderr,p.returncode
    except subprocess.TimeoutExpired as e:
        data,err,rc=(e.stdout or b'')+b'\nTIMEOUT\n',e.stderr or b'',124
    except OSError as e:
        data,err,rc=b'',str(e).encode(),127
    (OUT/(label+'.txt')).write_bytes(data)
    (OUT/(label+'.stderr.txt')).write_bytes(err)
    records.append(dict(Stage=label,ExitCode=rc))
    print(label,rc,flush=True)
    return rc
def digest(p):
    with p.open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def json_objects(text):
    decoder=json.JSONDecoder();results=[];at=0
    while at<len(text):
        if text[at] not in '{[':at+=1;continue
        try:
            value,end=decoder.raw_decode(text,at);results.append(value);at=end
        except ValueError:at+=1
    return results
def collect_windows_logs():
    # Disposable unauthenticated runner only. Preserve the installer diagnostic
    # whose path was printed, rather than interpreting WinGet's wrapper status.
    roots=[USER_DIR/'AppData/Local/Packages/Microsoft.DesktopAppInstaller_8wekyb3d8bbwe/LocalState/DiagOutputDir']
    for root in roots:
        if root.exists():
            for f in root.glob('*.log'):
                if f.is_file():shutil.copyfile(f,OUT/('winget-'+f.name))
def windows_archive_preflight():
    # Reproduce the failing *prerequisite* without modifying the installer or
    # executing anything from the downloaded official embedded Python archive.
    archive=WORK/'python-3.13.2-embed-amd64.zip'
    url='https://getctraderwin.spotware.com/python/python-3.13.2-embed-amd64.zip'
    with urllib.request.urlopen(url,timeout=60) as response,archive.open('wb') as dest:
        shutil.copyfileobj(response,dest)
    valid=zipfile.is_zipfile(archive)
    bad=None
    if valid:
        with zipfile.ZipFile(archive) as z:bad=z.testzip()
    (OUT/'python-archive.json').write_text(json.dumps(dict(Url=url,Bytes=archive.stat().st_size,
        Sha256=digest(archive),IsZip=valid,FirstCrcFailure=bad),indent=2))
    if not valid or bad is not None:return
    script=WORK/'archive-preflight.ps1'
    script.write_text('''param([string]$Archive,[string]$Destination)
$ErrorActionPreference = 'Stop'
$PSVersionTable | Out-String | Write-Output
Get-Command Expand-Archive | Format-List Name,Source,Version,ModuleName | Out-String | Write-Output
(Get-Command Expand-Archive).Module.ModuleBase | Write-Output
$env:PSModulePath | Write-Output
Expand-Archive -LiteralPath $Archive -DestinationPath $Destination -Force
(Get-ChildItem $Destination -File).Count | Write-Output
''')
    for executable in ('powershell.exe','pwsh'):
        call('archive-'+executable,['%s'%executable,'-NoProfile','-NonInteractive','-File',script,
            '-Archive',archive,'-Destination',WORK/('unpacked-'+executable)],timeout=120)
    # WinGet's installer launches Windows PowerShell 5.1. The runner's pwsh
    # parent supplies PS7 module paths and 5.1 can select an incompatible Archive
    # module. Microsoft documents removing the inherited variable for an
    # intermediate-process child, so Windows PowerShell builds its own defaults.
    # Test the exact same unmodified official ZIP first.
    child_env=os.environ.copy()
    # Windows normalizes os.environ keys to uppercase; a plain dict pop with
    # mixed case would leave the inherited variable intact.
    for key in list(child_env):
        if key.upper()=='PSMODULEPATH':del child_env[key]
    if any(key.upper()=='PSMODULEPATH' for key in child_env):raise ValueError('inherited module path remains')
    rc=call('archive-windows-native-module-path',['powershell.exe','-NoProfile','-NonInteractive','-File',script,
        '-Archive',archive,'-Destination',WORK/'unpacked-native-windows'],timeout=120,env=child_env)
    return child_env if rc==0 else None
def desktop_install():
    if os.name!='nt':raise ValueError('Windows desktop route requires Windows')
    # Public cross-broker installer linked by https://ctrader.com/download.
    # No account sign-in, application automation, security changes or bot run.
    script=WORK/'desktop.ps1'
    script.write_text('''$ErrorActionPreference = 'Stop'
$installer = Join-Path $env:RUNNER_TEMP 'ctrader-spotware-setup.exe'
Invoke-WebRequest -Uri 'https://getctraderwin.spotware.com/ctrader-spotware-setup.exe' -OutFile $installer
$signature = Get-AuthenticodeSignature $installer
[pscustomobject]@{Status=[string]$signature.Status;Signer=$signature.SignerCertificate.Subject;Sha256=(Get-FileHash $installer -Algorithm SHA256).Hash} | ConvertTo-Json
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Spotware|cTrader') { throw 'Official installer signature not confirmed' }
# Launch the normal signed installer in the disposable runner. Do not invent
# silent switches, disable protection, supply credentials or start a cBot.
$process = Start-Process $installer -PassThru
if (-not $process.WaitForExit(240000)) { Stop-Process -Id $process.Id -Force; exit 124 }
exit $process.ExitCode
''')
    rc=call('desktop-install',['pwsh','-NoProfile','-File',script],timeout=300)
    for root in (pathlib.Path(os.environ['TEMP']),USER_DIR/'AppData/Local/Spotware'):
        if root.exists():
            for f in root.rglob('*.log'):
                if f.is_file() and ('ctrader' in str(f).lower() or 'spotware' in str(f).lower()):
                    shutil.copyfile(f,OUT/('desktop-'+hashlib.sha256(str(f).encode()).hexdigest()[:12]+'.log'))
    return rc
def save(**extra):
    (OUT/'receipt.json').write_text(json.dumps(dict(Mode=MODE,OS=platform.platform(),Stages=records,
      RequestedFramework='net8.0',Authenticated=False,BacktestExecuted=False,OptimizationExecuted=False,
      Orders=0,CloudActivated=False,ReleaseQualified=False,**extra),indent=2))
def locate(desktop=False):
    p=None if desktop else shutil.which('ctrader-cli') or shutil.which('ctrader-cli.exe')
    if p:return p
    if os.name=='nt':
        for root in ([USER_DIR/'AppData/Local/Spotware/cTrader'] if desktop else
                     [USER_DIR/'AppData/Local/Programs/cTrader CLI',USER_DIR/'AppData/Local/Microsoft/WinGet/Links',
                      USER_DIR/'AppData/Local/Microsoft/WinGet/Packages',USER_DIR/'AppData/Local/Spotware/cTrader']):
            if root.exists():
                for x in root.rglob('ctrader-cli.exe'):
                    return str(x)
    return None

def main():
    if MODE in ('docker','docker-reference'):
        if call('pull',['docker','pull',IMAGE],timeout=600):return False
        if call('image',['docker','image','inspect','--format','{{json .RepoDigests}}',IMAGE]):return False
        refs=json.loads((OUT/'image.txt').read_text())
        pinned=[s for s in refs if s.startswith('ghcr.io/spotware/ctrader-console@sha256:')]
        if len(pinned)!=1:return False
        cli_image=pinned[0]
        (WORK/'cAlgo').mkdir();(WORK/'Documents').mkdir()
        def invoke(label,args,cwd=WORK):
            rel=pathlib.Path(cwd).relative_to(WORK).as_posix()
            return call(label,['docker','run','--rm','--mount',f'type=bind,source={WORK},target=/work',
              '--mount',f'type=bind,source={WORK/"cAlgo"},target=/root/cAlgo',
              '--mount',f'type=bind,source={WORK/"Documents"},target=/root/Documents',
              '--workdir','/work/'+rel,cli_image,*args],timeout=240)
        def mapped(p):return '/work/'+p.relative_to(WORK).as_posix()
        roots=[WORK]
    elif MODE in ('local','desktop'):
        call('dotnet-runtimes',['dotnet','--list-runtimes'])
        call('dotnet-sdks',['dotnet','--list-sdks'])
        if MODE=='desktop':
            rc=desktop_install()
            executable=locate(desktop=True)
        elif os.name=='nt':
            installer_env=windows_archive_preflight()
            if installer_env is None:return False
            rc=call('install-native-windows-module-path',['winget','install','--id','Spotware.cTrader.CLI','--exact','--source','winget',
               '--accept-package-agreements','--accept-source-agreements','--disable-interactivity','--silent',
               '--log',str(OUT/'installer.log')],timeout=600,env=installer_env)
            collect_windows_logs()
        else:
            if call('tap',['brew','tap','spotware/tap','https://github.com/spotware/homebrew-tap'],timeout=300):return False
            rc=call('install',['brew','install','spotware/tap/ctrader-cli'],timeout=600)
        if MODE!='desktop':executable=locate()
        if rc or not executable:return False
        (OUT/'executable-sha256.txt').write_text(digest(pathlib.Path(executable))+'\n')
        def invoke(label,args,cwd=WORK):return call(label,[executable,*args],cwd,timeout=240)
        def mapped(p):return str(p)
        roots=[WORK,USER_DIR/'cAlgo',USER_DIR/'Documents/cAlgo',USER_DIR/'Documents/Algo']
    else:raise ValueError(MODE)
    if invoke('version',['--version']):return False
    invoke('help',['--help']);invoke('commands',['--commands']);invoke('optimize-help',['optimize','--help'])
    if MODE in ('local','desktop'):
        folder=pathlib.Path(executable).resolve().parent
        for f in folder.glob('*.runtimeconfig.json'):
            shutil.copyfile(f,OUT/f.name)
    def project_files(name):
        return sorted(set(p for root in roots if root.exists() for p in root.rglob(name+'.csproj')))
    def algos():
        return {p:digest(p) for root in roots if root.exists() for p in root.rglob('*.algo')}
    def build(label,project):
        before=algos()
        build_args=['build','--project-path='+ (mapped(project) if project.is_relative_to(WORK) else str(project))]
        build_label=label+'-build'
        rc=invoke(build_label,[*build_args,'-q'])
        # Both routes are documented for these unauthenticated project commands.
        # Never supply credentials or skip an authentication check. A missing
        # CTID in both routes is preserved as an authentication dependency.
        messages='\n'.join((OUT/(build_label+suffix)).read_text(errors='replace') for suffix in ('.txt','.stderr.txt'))
        if 'Missing --ctid' in messages:
            build_label+='-documented-batch'
            rc=invoke(build_label,build_args)
        # The official reference also documents positional project paths.
        # Test that parser route without supplying or bypassing authentication.
        messages='\n'.join((OUT/(build_label+suffix)).read_text(errors='replace') for suffix in ('.txt','.stderr.txt'))
        if 'Missing --ctid' in messages:
            for suffix,quick in (('-positional',[]),('-positional-quick',['-q'])):
                build_label=label+'-build'+suffix
                rc=invoke(build_label,['build',mapped(project),*quick])
                messages='\n'.join((OUT/(build_label+ext)).read_text(errors='replace') for ext in ('.txt','.stderr.txt'))
                if 'Missing --ctid' not in messages:break
        found={p:h for p,h in algos().items() if before.get(p)!=h}
        (OUT/(label+'-generated.json')).write_text(json.dumps([dict(File=p.name,Sha256=h) for p,h in found.items()],indent=2))
        payloads=json_objects((OUT/(build_label+'.txt')).read_text(errors='replace'))
        status=[x for x in payloads if isinstance(x,dict) and 'success' in x]
        if rc or not found or not status or status[-1]['success'] is not True:return False
        by={h:p for p,h in found.items()}
        if len(by)!=1:return False
        h,p=next(iter(by.items()))
        target=WORK/(label+'.algo');shutil.copyfile(p,target)
        metadata=invoke(label+'-metadata',['metadata',mapped(target)])
        (OUT/(label+'-algo.sha256')).write_text(h+'\n')
        return metadata==0
    if MODE=='docker-reference':
        return reference_probe(invoke,mapped,build)
    # Ask the currently distributed official tool for its own template.
    scaffold=invoke('scaffold',['create','--kind=cbot','--name=MxmOfficialNet8Probe','--language=csharp','-q'])
    scaffold_messages='\n'.join((OUT/('scaffold'+suffix)).read_text(errors='replace') for suffix in ('.txt','.stderr.txt'))
    if 'Missing --ctid' in scaffold_messages:
        scaffold=invoke('scaffold-documented-batch',['create','--kind=cbot','--name=MxmOfficialNet8Probe','--language=csharp'])
    messages='\n'.join((OUT/(name+suffix)).read_text(errors='replace')
        for name in ('scaffold','scaffold-documented-batch') for suffix in ('.txt','.stderr.txt')
        if (OUT/(name+suffix)).exists())
    if 'Missing --ctid' in messages:
        scaffold=invoke('scaffold-documented-positional',['create','cbot','MxmOfficialNet8Probe','csharp'])
    projects=project_files('MxmOfficialNet8Probe')
    template_tfm=None;scaffold_ok=False
    if scaffold==0 and len(projects)==1:
        project=projects[0]
        tree=ET.parse(project)
        template_tfm=tree.findtext('.//TargetFramework')
        shutil.copyfile(project,OUT/'official-template.csproj')
        scaffold_ok=build('official-template',project)
    # Independent minimal reproduction with an explicitly requested net8 target.
    # This never edits the vendor SDK nor disables its packaging checks.
    minimal=WORK/'MxmNet8Minimal';minimal.mkdir()
    project=minimal/'MxmNet8Minimal.csproj'
    project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework><AlgoBuild>true</AlgoBuild><AlgoPublish>false</AlgoPublish></PropertyGroup><ItemGroup><PackageReference Include="cTrader.Automate" Version="1.0.21"/></ItemGroup></Project>')
    (minimal/'MxmNet8Minimal.cs').write_text('using cAlgo.API; namespace cAlgo.Robots { [Robot(AccessRights = AccessRights.None)] public class MxmNet8Minimal : Robot { protected override void OnStart() { Print(System.TimeProvider.System.GetUtcNow()); } } }')
    shutil.copyfile(project,OUT/'MxmNet8Minimal.csproj')
    shutil.copyfile(minimal/'MxmNet8Minimal.cs',OUT/'MxmNet8Minimal.cs')
    minimal_ok=build('minimal-net8',project)
    # Only attempt the full graph when minimal net8 packaging is supported.
    product_ok=False
    if minimal_ok or (scaffold_ok and template_tfm=='net8.0'):
        source=WORK/'product';source.mkdir()
        shutil.copytree(ROOT/'src/Mxm.Core',source/'src/Mxm.Core')
        shutil.copytree(ROOT/'src/Mxm.Cloud',source/'src/Mxm.Cloud')
        shutil.copyfile(ROOT/'Directory.Build.props',source/'Directory.Build.props')
        for p in (source/'src/Mxm.Core/Mxm.Core.csproj',source/'src/Mxm.Cloud/Mxm.Cloud.csproj'):
            original=p.read_text()
            if '<TargetFramework>net6.0</TargetFramework>' not in original:raise ValueError('unexpected production framework')
            p.write_text(original.replace('<TargetFramework>net6.0</TargetFramework>','<TargetFramework>net8.0</TargetFramework>'))
        product_ok=build('product-net8',source/'src/Mxm.Cloud/Mxm.Cloud.csproj')
    save(OfficialTemplateFramework=template_tfm,OfficialTemplateBuildAndMetadata=scaffold_ok,
         ExplicitNet8MinimalBuildAndMetadata=minimal_ok,ExplicitNet8ProductBuildAndMetadata=product_ok,
         ActualArtifactFrameworkCertified=False,DocumentedExampleVersion='5.9.0.38',
         RuntimeInstallationIsNotProductFrameworkEvidence=True,ProductAttempted=minimal_ok or (scaffold_ok and template_tfm=='net8.0'))
    return product_ok
def reference_probe(invoke,mapped,build):
    # Compile a .NET 8-specific API, not merely a csproj spelling. This proves
    # reference surface only if it builds; runtime is still not exercised.
    m=WORK/'MxmNet8ApiProbe';m.mkdir()
    project=m/'MxmNet8ApiProbe.csproj'
    project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net8.0</TargetFramework></PropertyGroup><ItemGroup><PackageReference Include="cTrader.Automate" Version="1.0.21"/></ItemGroup></Project>')
    (m/'MxmNet8ApiProbe.cs').write_text('using cAlgo.API; namespace cAlgo.Robots { [Robot(AccessRights = AccessRights.None)] public class MxmNet8ApiProbe : Robot { protected override void OnStart() { Print(System.TimeProvider.System.GetUtcNow()); } } }')
    api_ok=build('net8-specific-api',project)

    def product_copy(name):
        p=WORK/name;p.mkdir()
        shutil.copytree(ROOT/'src/Mxm.Core',p/'src/Mxm.Core',ignore=shutil.ignore_patterns('obj','bin'))
        shutil.copytree(ROOT/'src/Mxm.Cloud',p/'src/Mxm.Cloud',ignore=shutil.ignore_patterns('obj','bin'))
        shutil.copyfile(ROOT/'Directory.Build.props',p/'Directory.Build.props')
        for q in (p/'src/Mxm.Core/Mxm.Core.csproj',p/'src/Mxm.Cloud/Mxm.Cloud.csproj'):
            original=q.read_text()
            if '<TargetFramework>net6.0</TargetFramework>' not in original:raise ValueError('unexpected production framework')
            q.write_text(original.replace('<TargetFramework>net6.0</TargetFramework>','<TargetFramework>net8.0</TargetFramework>'))
        return p

    # Normal compile-time assembly reference, as documented for Cloud.
    p=product_copy('reference-product')
    core=p/'src/Mxm.Core/Mxm.Core.csproj';cloud=p/'src/Mxm.Cloud/Mxm.Cloud.csproj'
    rc=call('core-sdk-net8-build',['dotnet','build',core,'-c','Release'],timeout=300)
    reference_ok=False
    if rc==0:
        dll=core.parent/'bin/Release/net8.0/Mxm.Core.dll'
        if dll.is_file():
            lib=cloud.parent/'lib';lib.mkdir();shutil.copyfile(dll,lib/dll.name)
            (OUT/'core-net8-dll.sha256').write_text(digest(dll)+'\n')
            xml=cloud.read_text()
            old='<ProjectReference Include="../Mxm.Core/Mxm.Core.csproj"/>'
            if old not in xml:raise ValueError('missing Core reference')
            cloud.write_text(xml.replace(old,'<Reference Include="Mxm.Core"><HintPath>lib/Mxm.Core.dll</HintPath></Reference>'))
            reference_ok=build('compile-time-reference-product',cloud)
    # Separate official compiler input with the exact same authoritative Core
    # source compiled into one assembly. No modifications to vendor tooling,
    # no alternative economic engine, no production project migration.
    q=product_copy('source-linked-product')
    core=q/'src/Mxm.Core';cloud=q/'src/Mxm.Cloud'
    shared=cloud/'SharedCore';shared.mkdir()
    manifest=[]
    for src in sorted(core.rglob('*.cs')):
        rel=src.relative_to(core)
        if rel.parts[0] in ('bin','obj'):continue
        if rel.as_posix()=='GlobalUsings.cs':
            if digest(src)!=digest(cloud/'GlobalUsings.cs'):raise ValueError('global imports differ')
            manifest.append(dict(Path=rel.as_posix(),Sha256=digest(src),IdenticalCloudCopy=True));continue
        dst=shared/rel;dst.parent.mkdir(parents=True,exist_ok=True);shutil.copyfile(src,dst)
        if digest(dst)!=digest(src):raise ValueError('source parity')
        manifest.append(dict(Path=rel.as_posix(),Sha256=digest(src),IdenticalCloudCopy=False))
    (OUT/'source-link-manifest.json').write_text(json.dumps(manifest,indent=2))
    project=cloud/'Mxm.Cloud.csproj';xml=project.read_text()
    old='<ProjectReference Include="../Mxm.Core/Mxm.Core.csproj"/>'
    if old not in xml:raise ValueError('missing Core reference')
    project.write_text(xml.replace(old,''))
    linked_ok=build('source-linked-product',project)
    save(Net8SpecificApiBuildAndMetadata=api_ok,CoreSdkNet8Build=rc==0,
        CompileTimeReferenceProductBuildAndMetadata=reference_ok,SourceLinkedProductBuildAndMetadata=linked_ok,
        SourceLinkedCoreFiles=len(manifest),ActualArtifactFrameworkCertified=False,
        ProductRuntimeParityCertified=False,SourceLinkIsTemporaryCompilerInput=True)
    return api_ok and (reference_ok or linked_ok)

try:
    success=main()
finally:
    if not (OUT/'receipt.json').exists():save(ProbeCompleted=False)
sys.exit(0 if success else 1)
