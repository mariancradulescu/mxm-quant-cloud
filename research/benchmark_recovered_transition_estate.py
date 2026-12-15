"""Reproducible synthetic exact-byte parity and timing benchmark, no broker data."""
import argparse,datetime,hashlib,json,statistics,subprocess,tempfile,time
from pathlib import Path
def sha(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def fixture(root):
    root.mkdir();start=int(datetime.datetime(2025,11,1,tzinfo=datetime.timezone.utc).timestamp())*1000
    manifest=[]
    for sym in range(4):
        for tf,minutes in [('M1',1),('M5',5),('M15',15),('M30',30),('H1',60),('H4',240),('D1',1440)]:
            width=minutes*60000;symbol=f'SYNTHETIC_{sym}';bars=[]
            for day in range(360):
                # Non-contiguous intraday blocks exercise both eligible and
                # missing forward paths, including phase/day boundaries.
                for j in range(min(1440//minutes,80)):
                    i=day*80+j;at=start+day*86400000+j*width
                    o=1000000+sym*10000+(i%71)*13+day*17
                    c=o+((i*17+sym*7)%39)-19
                    bars.append(dict(OpenAt=at,CloseAt=at+width,Open=str(o),Close=str(c),High=str(max(o,c)+7),
                        Low=str(min(o,c)-8),TickVolume=50+i%11))
            file=f'{symbol}-{tf}.json';path=root/file
            path.write_text(json.dumps(dict(Symbol=symbol,Timeframe=tf,Bars=bars),separators=(',',':')))
            manifest.append(dict(Symbol=symbol,Timeframe=tf,File=file,Sha256=sha(path),Rows=len(bars)))
    (root/'manifest.json').write_text(json.dumps(manifest,separators=(',',':')))
    return sum(x['Rows'] for x in manifest)
def run(dll,root,output):
    metrics=output.with_suffix('.time')
    t=time.monotonic();subprocess.run(['/usr/bin/time','-f','%M','-o',str(metrics),'dotnet',str(dll),'--estate-recovery',str(root),str(output)],check=True)
    return dict(Seconds=time.monotonic()-t,PeakRssKiB=int(metrics.read_text().strip()),Sha256=sha(output))
def main():
    a=argparse.ArgumentParser();a.add_argument('baseline',type=Path);a.add_argument('candidate',type=Path);a.add_argument('output',type=Path);a.add_argument('--baseline-revision',required=True);a.add_argument('--candidate-revision',required=True);p=a.parse_args()
    for dll in (p.baseline,p.candidate):
        if not dll.is_file() or json.loads(dll.with_suffix('.runtimeconfig.json').read_text())['runtimeOptions']['tfm']!='net10.0':
            raise ValueError('ESTATE_NATIVE_BENCHMARK_NET10_BINARY')
    if any(len(x)!=40 or any(c not in '0123456789abcdef' for c in x) for x in (p.baseline_revision,p.candidate_revision)):
        raise ValueError('ESTATE_NATIVE_BENCHMARK_REVISION')
    with tempfile.TemporaryDirectory() as d:
        work=Path(d);root=work/'fixture';count=fixture(root);runs={'Baseline':[],'Candidate':[]}
        for i in range(3):
            order=[('Baseline',p.baseline),('Candidate',p.candidate)]
            if i%2:order.reverse()
            for name,dll in order:runs[name].append(run(dll,root,work/f'{name}-{i}.json'))
        allruns=runs['Baseline']+runs['Candidate'];hashes={x['Sha256'] for x in allruns}
        if len(hashes)!=1:raise ValueError('ESTATE_NATIVE_NUMERICAL_PARITY')
        result=json.loads((work/'Baseline-0.json').read_bytes())
        if result['Series']!=28 or result['Labels']<=0:raise ValueError('ESTATE_NATIVE_FIXTURE_SCOPE')
        summary={k:dict(MedianSeconds=statistics.median(x['Seconds'] for x in v),
            MedianPeakRssKiB=statistics.median(x['PeakRssKiB'] for x in v)) for k,v in runs.items()}
        p.output.write_text(json.dumps(dict(Study='ESTATE_NATIVE_EXACT_ALLOCATION_BENCHMARK_1',Synthetic=True,BaselineRevision=p.baseline_revision,CandidateRevision=p.candidate_revision,
            BaselineDllSha256=sha(p.baseline),CandidateDllSha256=sha(p.candidate),Framework='net10.0',BaselineBuildProjectRetargeted=['Mxm.Core:net6.0->net10.0','Mxm.PathResearch:net8.0->net10.0'],BaselineSourceCodeUnchanged=True,Bars=count,
            Labels=result['Labels'],Series=result['Series'],OutputSha256=hashes.pop(),ExactOutputParity=True,Runs=runs,
            Summary=summary,Orders=0,CloudActivated=False,EconomicQualification=False),indent=2)+'\n')
if __name__=='__main__':main()
