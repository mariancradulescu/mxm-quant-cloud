"""Official SDK/container validation. No auth, algo run, broker call or order.

Existing default frameworks remain intact; the same native source graph is
built through MxmTargetFramework. Technical .algo probes are not final products.
"""
import argparse,hashlib,json,os,platform,shutil,subprocess,time,xml.etree.ElementTree as ET
from pathlib import Path

ROOT=Path(__file__).resolve().parents[1]
PACKAGE='1.0.21'
PACKAGE_SHA='571bb550d5b81e9efaf6ae8381bfddba2209ed308c209a4fff770ae88dd96b37'
IMAGE='ghcr.io/spotware/ctrader-console:5.10.1'

def sha(path):
    with Path(path).open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()
def write(path,value):Path(path).write_text(json.dumps(value,indent=2)+'\n')
def sources(root):
    return {p.relative_to(root).as_posix():sha(p) for name in ['Mxm.Core','Mxm.Cloud','Mxm.Replay']
        for p in sorted((root/'src'/name).rglob('*.cs')) if not {'bin','obj'}&set(p.relative_to(root/'src'/name).parts)}
def product_copy(work):
    product=work/'product'
    for name in ['Mxm.Core','Mxm.Cloud','Mxm.Replay']:
        shutil.copytree(ROOT/'src'/name,product/'src'/name,ignore=shutil.ignore_patterns('bin','obj'))
    props=(ROOT/'Directory.Build.props').read_text()
    # This is our own project configuration, not a provider file or check.
    props=props.replace('<PropertyGroup>','<PropertyGroup><MxmTargetFramework>net10.0</MxmTargetFramework>',1)
    (product/'Directory.Build.props').write_text(props)
    if sources(product)!=sources(ROOT):raise ValueError('NATIVE_SOURCE_COPY_NOT_EXACT')
    return product
def minimal(work,name,reference=False):
    directory=work/name;directory.mkdir()
    ref=''
    if reference:
        lib=directory/'Library';lib.mkdir()
        (lib/'Library.csproj').write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>')
        (lib/'Library.cs').write_text('namespace Mxm.FrameworkProbe; public static class NativeLibrary { public static long Value => System.TimeProvider.System.TimestampFrequency; }')
        ref='<ProjectReference Include="Library/Library.csproj"/>'
    (directory/(name+'.csproj')).write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><AlgoBuild>true</AlgoBuild><AlgoPublish>false</AlgoPublish></PropertyGroup><ItemGroup><PackageReference Include="cTrader.Automate" Version="'+PACKAGE+'"/>'+ref+'</ItemGroup><ItemGroup><Compile Remove="Library/**/*.cs"/></ItemGroup></Project>')
    value='Mxm.FrameworkProbe.NativeLibrary.Value' if reference else 'System.TimeProvider.System.TimestampFrequency'
    (directory/(name+'.cs')).write_text('using cAlgo.API; namespace cAlgo.Robots { [Robot(AccessRights = AccessRights.None)] public class '+name+' : Robot { [Parameter(DefaultValue=1,MinValue=1,MaxValue=2)] public int ProbeScale {get;set;} protected override void OnStart() { Print('+value+'); Stop(); } protected override double GetFitness(GetFitnessArgs args) { return ProbeScale; } } }')
    return directory/(name+'.csproj')

def materialize_cli_targets(product,out):
    # The observed embedded compiler does not evaluate our custom MSBuild
    # property/Directory.Build.props like the SDK. Materialize only OUR project
    # configuration; never change a provider file or any economic C# source.
    destination=out/'materialized-cli-projects';destination.mkdir()
    rows=[]
    for name in ['Mxm.Core','Mxm.Cloud','Mxm.Replay']:
        path=product/'src'/name/(name+'.csproj');before=sha(path);tree=ET.parse(path);root=tree.getroot()
        for group in root.findall('PropertyGroup'):
            for target in group.findall('TargetFramework'):group.remove(target)
        target=ET.Element('TargetFramework');target.text='net10.0';root.find('PropertyGroup').insert(0,target)
        ET.indent(tree,space='  ');tree.write(path,encoding='unicode')
        shutil.copyfile(path,destination/path.name)
        rows.append(dict(Project=str(path.relative_to(product)),BeforeSha256=before,AfterSha256=sha(path)))
    if sources(product)!=sources(ROOT):raise ValueError('CLI_FRAMEWORK_MATERIALIZATION_CHANGED_NATIVE_CODE')
    return rows

class Evidence:
    def __init__(self,out):self.out=out;out.mkdir(parents=True);self.rows=[]
    def call(self,label,args,cwd=None,env=None,timeout=600,required=True):
        start=time.monotonic()
        try:
            p=subprocess.run([str(x) for x in args],cwd=cwd,env=env,stdin=subprocess.DEVNULL,
                stdout=subprocess.PIPE,stderr=subprocess.PIPE,timeout=timeout)
            stdout,stderr,code=p.stdout,p.stderr,p.returncode
        except subprocess.TimeoutExpired as e:stdout,stderr,code=e.stdout or b'',e.stderr or b'',124
        (self.out/(label+'.stdout.txt')).write_bytes(stdout);(self.out/(label+'.stderr.txt')).write_bytes(stderr)
        self.rows.append(dict(Stage=label,ExitCode=code,ElapsedSeconds=time.monotonic()-start))
        print(label,code,flush=True)
        if required and code:raise RuntimeError('OFFICIAL_FRAMEWORK_STAGE_FAILED '+label)
        return stdout.decode(errors='replace'),code

def sdk(work,out,dotnet):
    e=Evidence(out);work.mkdir(parents=True)
    receipt=dict(Study='OFFICIAL_NET10_SDK_PRODUCT_1',RequestedFramework='net10.0',
        OS=platform.platform(),ActualRevision=os.environ.get('GITHUB_SHA'),ActualRun=os.environ.get('GITHUB_RUN_ID'),
        VendorFilesPatched=False,Authenticated=False,AlgoInstanceStarted=False,Orders=0,CloudActivated=False,
        EconomicQualification=False,CloudRuntimeCompatibilityCertified=False,BacktestExecuted=False,OptimizationExecuted=False)
    try:
        e.call('dotnet-info',[dotnet,'--info']);e.call('dotnet-sdks',[dotnet,'--list-sdks']);e.call('dotnet-runtimes',[dotnet,'--list-runtimes'])
        version,_=e.call('dotnet-version',[dotnet,'--version'])
        if int(version.strip().split('.')[0])<10:raise ValueError('OFFICIAL_NET10_BUILD_HOST_REQUIRED')
        cases=[('minimal-net10',minimal(work,'MxmNet10Minimal')),('library-net10',minimal(work,'MxmNet10Library',True))]
        product=product_copy(work);cases.append(('product-net10',product/'src/Mxm.Cloud/Mxm.Cloud.csproj'))
        artifacts=[]
        for label,project in cases:
            e.call(label+'-build',[dotnet,'build',project,'-c','Release','-p:MxmTargetFramework=net10.0','-p:AlgoPublish=false','-v:minimal'])
            files=list((project.parent/'bin/Release/net10.0').glob('*.algo'))
            if len(files)!=1 or not files[0].stat().st_size:raise ValueError('ACTUAL_ALGO_REQUIRED '+label)
            target=out/(label+'-TECHNICAL-UNQUALIFIED.algo');shutil.copyfile(files[0],target)
            metadata=Path(str(files[0])+'.metadata')
            types=json.loads(metadata.read_text());shutil.copyfile(metadata,out/(label+'-sdk-metadata.json'))
            if len(types)!=1 or types[0]['Flags']!='Robot':raise ValueError('SDK_ROBOT_METADATA_REQUIRED')
            dll=project.parent/'bin/Release/net10.0'/(project.stem+'.dll')
            targets=[dll]
            if label=='library-net10':targets.append(project.parent/'Library/bin/Release/net10.0/Library.dll')
            if label=='product-net10':targets.append(product/'src/Mxm.Core/bin/Release/net10.0/Mxm.Core.dll')
            assembly_dir=out/(label+'-assemblies');assembly_dir.mkdir()
            for f in targets:shutil.copyfile(f,assembly_dir/f.name)
            artifacts.append(dict(Case=label,File=target.name,Bytes=target.stat().st_size,Sha256=sha(target),
                MetadataSha256=sha(metadata),RobotType=types[0]['TypeName'],Assemblies=[str(p.relative_to(out)) for p in assembly_dir.glob('*.dll')]))
        e.call('replay-net10-build',[dotnet,'build',product/'src/Mxm.Replay/Mxm.Replay.csproj','-c','Release','-p:MxmTargetFramework=net10.0','-v:minimal'])
        inspector=ROOT/'research/NativeFrameworkInspector'
        e.call('inspector-build',[dotnet,'build',inspector,'-c','Release','-v:minimal'])
        inspector_out=out/'native-framework-inspector';inspector_out.mkdir()
        for file in (inspector/'bin/Release/net10.0').glob('NativeFrameworkInspector.*'):
            if file.suffix in {'.dll','.json'}:shutil.copyfile(file,inspector_out/file.name)
        package_root=Path(os.environ.get('NUGET_PACKAGES',str(Path.home()/'.nuget/packages')))/'ctrader.automate'/PACKAGE
        package=package_root/('ctrader.automate.'+PACKAGE+'.nupkg')
        if sha(package)!=PACKAGE_SHA:raise ValueError('OFFICIAL_PACKAGE_BYTES_CHANGED')
        tools=package_root/'tools/net10.0'
        assembly_paths=[out/p for row in artifacts for p in row['Assemblies']]
        e.call('actual-framework-inspection',[dotnet,inspector/'bin/Release/net10.0/NativeFrameworkInspector.dll',out/'actual-frameworks.json',tools,*assembly_paths])
        inspection=json.loads((out/'actual-frameworks.json').read_text())
        if any(a['TargetFramework']!='.NETCoreApp,Version=v10.0' for a in inspection['Assemblies']):raise ValueError('ACTUAL_PRODUCT_TFM_NOT_NET10')
        e.call('evaluated-sdk-properties',[dotnet,'msbuild',cases[-1][1],'-p:MxmTargetFramework=net10.0','-getProperty:_TaskAssemblyTFM,_TaskAssembly,MSBuildVersion,TargetFramework'])
        manifest=sources(product)
        if manifest!=sources(ROOT):raise ValueError('PRODUCTION_SOURCE_MUTATED')
        write(out/'native-source-manifest.json',manifest)
        receipt.update(Artifacts=artifacts,OriginalNativeSourceFiles=len(manifest),NativeSourceExact=True,
            SourceManifestSha256=sha(out/'native-source-manifest.json'),OfficialPackageVersion=PACKAGE,OfficialPackageSha256=PACKAGE_SHA,
            SdkMinimalAndLibraryAndProductAlgoBuilt=True,ActualAssemblyFrameworksVerified=True,ReplayNet10Built=True,
            GetFitnessOverrideCompiled=True,GetFitnessOverrideScope='MINIMAL_TECHNICAL_PROBE_ONLY_NOT_INTEGRATED_PORTFOLIO',
            GetFitnessInvokedByOfficialOptimizer=False)
    finally:receipt['Stages']=e.rows;write(out/'receipt.json',receipt)

def container(work,out,sdk_artifacts,requested_image=IMAGE,expected_digest=None,build_route='embedded'):
    # Version discovery may advance; restrict executable provenance to Spotware,
    # then resolve and optionally require its independently observed digest.
    if not requested_image.startswith('ghcr.io/spotware/ctrader-console:') or '/' in requested_image.split(':',1)[1]:
        raise ValueError('OFFICIAL_SPOTWARE_IMAGE_REQUIRED')
    e=Evidence(out);work.mkdir(parents=True)
    receipt=dict(Study='OFFICIAL_NET10_CONTAINER_PRODUCT_1',RequestedImage=requested_image,ExpectedImageDigest=expected_digest,
        RequiredBuildRoute=build_route,ActualRevision=os.environ.get('GITHUB_SHA'),
        ActualRun=os.environ.get('GITHUB_RUN_ID'),VendorFilesPatched=False,Authenticated=False,AlgoInstanceStarted=False,
        Orders=0,CloudActivated=False,EconomicQualification=False,CloudRuntimeCompatibilityCertified=False,
        BacktestExecuted=False,OptimizationExecuted=False,GetFitnessInvokedByOfficialOptimizer=False)
    try:
        e.call('official-image-pull',['docker','pull',requested_image],timeout=1200)
        raw,_=e.call('official-image-inspect',['docker','image','inspect',requested_image]);image=json.loads(raw)[0]
        refs=[r for r in image['RepoDigests'] if r.startswith('ghcr.io/spotware/ctrader-console@sha256:')]
        if len(refs)!=1 or image['Os']!='linux':raise ValueError('OFFICIAL_IMAGE_IDENTITY')
        pinned=refs[0];receipt.update(ResolvedImage=pinned,ImageId=image['Id'],Architecture=image['Architecture'])
        if expected_digest is not None and pinned.split('@',1)[1]!=expected_digest:
            raise ValueError('OFFICIAL_IMAGE_DIGEST_CHANGED')
        for name in ['vendor-calgo','vendor-documents']:(work/name).mkdir()
        shutil.copytree(sdk_artifacts,work/'sdk-input')
        base=['docker','run','--rm','--mount',f'type=bind,source={work.resolve()},target=/work',
            '--mount',f'type=bind,source={(work/"vendor-calgo").resolve()},target=/root/cAlgo',
            '--mount',f'type=bind,source={(work/"vendor-documents").resolve()},target=/root/Documents','--workdir','/work']
        def cli(label,args,required=True):return e.call(label,[*base,pinned,*args],required=required)
        for label,args in [('version',['--version']),('help',['--help']),('commands',['--commands'])]:cli('container-'+label,args)
        for option in ['--info','--list-sdks','--list-runtimes']:
            e.call('container-dotnet-'+option[2:],[*base,'--entrypoint','dotnet',pinned,option])
        e.call('container-reference-packs',[*base,'--entrypoint','/bin/sh',pinned,'-c',
            'find /usr/share/dotnet/packs -mindepth 2 -maxdepth 2 -type d'])
        _,create_rc=cli('container-create',['create','cbot','MxmOfficialNet10Scaffold','csharp'],False)
        minimal_project=minimal(work,'MxmContainerNet10')
        _,minimal_rc=cli('container-minimal-build',['build','/work/'+str(minimal_project.relative_to(work))],False)
        library_project=minimal(work,'MxmContainerLibraryNet10',True)
        _,library_rc=cli('container-library-build',['build','/work/'+str(library_project.relative_to(work))],False)
        product=product_copy(work)
        receipt['OwnProjectFrameworkMaterialization']=materialize_cli_targets(product,out)
        _,product_rc=cli('container-complete-product-build',['build','/work/'+str((product/'src/Mxm.Cloud/Mxm.Cloud.csproj').relative_to(work))],False)
        generated=list(work.rglob('*.algo'))
        new=[p for p in generated if 'sdk-input' not in p.parts]
        metadata=[]
        for artifact in sorted((work/'sdk-input').glob('*-TECHNICAL-UNQUALIFIED.algo')):
            text,code=cli('container-'+artifact.name.split('-TECHNICAL')[0]+'-metadata',['metadata','/work/'+str(artifact.relative_to(work))],False)
            metadata.append(dict(File=artifact.name,AlgoSha256=sha(artifact),MetadataExitCode=code,
                Net10Mentioned='net10.0' in text or 'v10.0' in text))
        receipt.update(CreateExitCode=create_rc,MinimalBuildExitCode=minimal_rc,LibraryBuildExitCode=library_rc,
            CompleteProductBuildExitCode=product_rc,GeneratedAlgos=[dict(Path=str(p.relative_to(work)),Sha256=sha(p)) for p in new],SdkAlgoMetadata=metadata)
        for path in new:shutil.copyfile(path,out/(path.stem+'-CLI-TECHNICAL-UNQUALIFIED.algo'))
        # Inspect the actual runtime payload through the unmodified public reader.
        algo_paths=['/work/'+str(p.relative_to(work)) for p in sorted((work/'sdk-input').glob('*-TECHNICAL-UNQUALIFIED.algo'))]
        e.call('container-embedded-runtime-inspection',[*base,'--entrypoint','dotnet',pinned,
            '/work/sdk-input/native-framework-inspector/NativeFrameworkInspector.dll','--bundle','/work/embedded-frameworks.json','/app',*algo_paths])
        shutil.copyfile(work/'embedded-frameworks.json',out/'embedded-frameworks.json')
        embedded=json.loads((out/'embedded-frameworks.json').read_text());actual=json.loads((work/'sdk-input/actual-frameworks.json').read_text())
        expected={a['File']:a for a in actual['Assemblies']};builds=json.loads((work/'sdk-input/receipt.json').read_text())
        verified=[]
        for bundle in embedded['Bundles']:
            source=next(r for r in builds['Artifacts'] if r['File']==bundle['File'])
            inventory={Path(a['File']).name:a for a in bundle['Assemblies']}
            required=[Path(p).name for p in source['Assemblies']]
            if any(name not in inventory or inventory[name]['Sha256']!=expected[name]['Sha256'] or
                inventory[name]['TargetFramework']!='.NETCoreApp,Version=v10.0' for name in required):raise ValueError('EMBEDDED_NATIVE_ASSEMBLY_IDENTITY')
            verified.append(dict(File=bundle['File'],ExactRuntimeAssemblies=required))
        receipt['EmbeddedNet10NativeAssembliesExact']=verified
        receipt['CliGeneratedBundleFrameworksVerified']=False
        if len(new)==3:
            cli_paths=['/work/'+str(p.relative_to(work)) for p in new]
            e.call('container-cli-runtime-inspection',[*base,'--entrypoint','dotnet',pinned,
                '/work/sdk-input/native-framework-inspector/NativeFrameworkInspector.dll','--bundle','/work/cli-embedded-frameworks.json','/app',*cli_paths])
            shutil.copyfile(work/'cli-embedded-frameworks.json',out/'cli-embedded-frameworks.json')
            cli_embedded=json.loads((out/'cli-embedded-frameworks.json').read_text())
            if len(cli_embedded['Bundles'])!=3 or any(b['Framework']!='net10.0' or any(a['TargetFramework']!='.NETCoreApp,Version=v10.0'
                for a in b['Assemblies']) for b in cli_embedded['Bundles']):raise ValueError('CLI_GENERATED_BUNDLE_FRAMEWORK_NOT_NET10')
            receipt['CliGeneratedBundleFrameworksVerified']=True
        # Officially recommended SDK compilation is a distinct valid route.
        # An embedded failure is retained, never relabelled as SDK success.
        if build_route=='sdk':
            sdkwork=work/'container-sdk-products';sdkwork.mkdir()
            projects=[minimal(sdkwork,'MxmContainerSdkNet10'),minimal(sdkwork,'MxmContainerSdkLibraryNet10',True),
                product_copy(sdkwork)/'src/Mxm.Cloud/Mxm.Cloud.csproj']
            container_algos=[];container_dlls=[]
            for index,project in enumerate(projects):
                e.call(f'container-sdk-{index}-build',[*base,'--entrypoint','dotnet',pinned,'build',
                    '/work/'+str(project.relative_to(work)),'-c','Release','-p:MxmTargetFramework=net10.0','-p:AlgoPublish=false','-v:minimal'])
                files=list((project.parent/'bin/Release/net10.0').glob('*.algo'))
                if len(files)!=1 or not files[0].stat().st_size:raise ValueError('CONTAINER_SDK_ACTUAL_ALGO_REQUIRED')
                algo=files[0];container_algos.append(algo)
                shutil.copyfile(algo,out/(f'container-sdk-{index}-TECHNICAL-UNQUALIFIED.algo'))
                container_dlls.append(project.parent/'bin/Release/net10.0'/(project.stem+'.dll'))
                if index==1:container_dlls.append(project.parent/'Library/bin/Release/net10.0/Library.dll')
                if index==2:container_dlls.append(sdkwork/'product/src/Mxm.Core/bin/Release/net10.0/Mxm.Core.dll')
            e.call('container-sdk-actual-assemblies',[*base,'--entrypoint','dotnet',pinned,
                '/work/sdk-input/native-framework-inspector/NativeFrameworkInspector.dll','--pe','/work/container-sdk-frameworks.json',
                *['/work/'+str(p.relative_to(work)) for p in container_dlls]])
            e.call('container-sdk-embedded-assemblies',[*base,'--entrypoint','dotnet',pinned,
                '/work/sdk-input/native-framework-inspector/NativeFrameworkInspector.dll','--bundle','/work/container-sdk-embedded.json','/app',
                *['/work/'+str(p.relative_to(work)) for p in container_algos]])
            for name in ['container-sdk-frameworks.json','container-sdk-embedded.json']:shutil.copyfile(work/name,out/name)
            dlls=json.loads((work/'container-sdk-frameworks.json').read_text())
            actual={Path(a['File']).name:a for a in dlls['Assemblies']}
            bundles=json.loads((work/'container-sdk-embedded.json').read_text())['Bundles']
            inventory={a['File']:a for b in bundles for a in b['Assemblies']}
            if len(bundles)!=3 or any(b['Framework']!='net10.0' for b in bundles) or any(
                a['TargetFramework']!='.NETCoreApp,Version=v10.0' or name not in inventory or inventory[name]['Sha256']!=a['Sha256']
                for name,a in actual.items()):raise ValueError('CONTAINER_SDK_EMBEDDED_NET10_IDENTITY')
            receipt.update(ContainerSdkMinimalLibraryProductBuilt=True,ContainerSdkNet10EmbeddedAssembliesExact=True,
                ContainerSdkArtifacts=[dict(File=p.name,Sha256=sha(p)) for p in container_algos])
        # No credentials are passed or invented. These invocations establish
        # the actual access prerequisite, never a successful optimization.
        write(work/'probe-params.json',dict(parameters=[dict(Name='ProbeScale',Optimize=True,Min='1',Max='2',Step='1')]))
        algorithm='/work/sdk-input/minimal-net10-TECHNICAL-UNQUALIFIED.algo'
        validation=[('backtest',['backtest',algorithm,'--symbol=EURUSD','--period=h1','--start=01/10/2026','--end=02/10/2026','--data-mode=m1','--balance=300']),
            ('grid',['optimize',algorithm,'--params=/work/probe-params.json','--symbol=EURUSD','--timeframe=h1','--start=01/10/2026','--end=02/10/2026','--data-mode=m1','--balance=300','--method=grid','--criteria=NetProfit:max,MaxEquityDrawdownPercentages:min']),
            ('genetic-fitness',['optimize',algorithm,'--params=/work/probe-params.json','--symbol=EURUSD','--timeframe=h1','--start=01/10/2026','--end=02/10/2026','--data-mode=m1','--balance=300','--method=genetic','--fitness'])]
        prerequisites=[]
        for label,args in validation:
            # Network-disabled diagnostic: cannot authenticate or touch an account.
            text,code=e.call('unauthenticated-'+label,[*base,'--network','none',pinned,*args],required=False,timeout=60)
            errors=[line for line in text.splitlines() if line.startswith('Error:')]
            prerequisites.append(dict(Operation=label,ExitCode=code,ObservedErrors=errors,
                AuthenticationPrerequisiteObserved=any(any(option in line for option in ['--ctid','--pwd-file','--account']) and
                    ('Missing ' in line or 'Should be specified parameter:' in line) for line in errors)))
        receipt['OperationPrerequisites']=prerequisites
        if not metadata or any(row['MetadataExitCode']!=0 for row in metadata):raise ValueError('CURRENT_OFFICIAL_CONTAINER_METADATA_FAILED')
        if create_rc:raise ValueError('OFFICIAL_CONTAINER_CREATE_NOT_DEMONSTRATED')
        if build_route=='embedded' and (minimal_rc or library_rc or product_rc or len(new)!=3):raise ValueError('OFFICIAL_CONTAINER_CREATE_LIBRARY_PRODUCT_BUILD_NOT_DEMONSTRATED')
    finally:receipt['Stages']=e.rows;write(out/'receipt.json',receipt)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('stage',choices=['sdk','container']);p.add_argument('--work',type=Path,required=True);p.add_argument('--out',type=Path,required=True);p.add_argument('--dotnet',default='dotnet');p.add_argument('--sdk-artifacts',type=Path);p.add_argument('--image',default=IMAGE);p.add_argument('--expected-image-digest');p.add_argument('--build-route',choices=['embedded','sdk'],default='embedded');a=p.parse_args()
    if a.stage=='sdk':sdk(a.work.resolve(),a.out.resolve(),a.dotnet)
    else:container(a.work.resolve(),a.out.resolve(),a.sdk_artifacts.resolve(),a.image,a.expected_image_digest,a.build_route)
