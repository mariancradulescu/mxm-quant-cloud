"""Read-only verification of original public native frozen financial receipts.

No broker, decryption, policy replay, framework execution or inferred fill.
Decimal financial values are compared exactly, not through binary floats.
"""
import argparse,hashlib,json,zipfile
from decimal import Decimal
from pathlib import Path

ORIGINAL_SHA='c541b6e3680a87052c1207698f1111217a5143df3ba45e7012f7f713d1c728cf'
CLOCKS={1793570715000,1793571015000}
FIELDS=['OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore','UnknownAfter',
        'RecoveredEquityPoints','Changes','SampledDrawdownWithRecoveredMarks','MaximumMeasuredHeldPendingMarginFraction']
IMMUTABLE=['OriginalReportSha256','CheckpointSha256','EventChainHash','CashEur','UnknownBefore']

def need(condition,reason):
    if not condition:raise RuntimeError(reason)
def load(raw):return json.loads(raw,parse_float=Decimal)
def digest(path):
    with path.open('rb') as stream:return hashlib.file_digest(stream,'sha256').hexdigest()

def verify(folder,metadata,out):
    spec=json.loads(metadata.read_text());zips={}
    for row in spec['Archives']:
        path=folder/row['File'];need(path.stat().st_size==row['Bytes'] and digest(path)==row['Sha256'],'PUBLIC_WHOLE_ZIP_SHA')
        z=zipfile.ZipFile(path);names=z.namelist()
        need(len(names)==len(set(names)) and all(not Path(n).is_absolute() and '..' not in Path(n).parts for n in names),'PUBLIC_SAFE_UNIQUE_ZIP_PATHS')
        zips[row['Case']]=z
    need(set(zips)=={'original','S0-0','S0-1','S1-0','S1-1','complete'},'PUBLIC_ALL_SIX_ARCHIVES')
    original=next(r for r in spec['Archives'] if r['Case']=='original')
    need(original['Sha256']==ORIGINAL_SHA and original['Artifact']==15618117975 and original['Run']==46904009831,'PUBLIC_FIXED_ORIGINAL_AUTHORITY')
    prior=load(zips['original'].read('summary.json'));need(prior['RemainingEquity']==24,'PUBLIC_ORIGINAL24')
    results=[];frameworks=[];baseline_recovered=0;worst_dd=Decimal(0)
    for part in ['S0-0','S0-1','S1-0','S1-1']:
        z=zips[part];root='net10-original-equity-supplement-public/'
        summary=load(z.read(root+'summary.json'))
        need(summary['Partition']==part and summary['ActualRun']==str(spec['ActualRun']) and summary['ActualRevision']==spec['ActualRevision'] and
            summary['NativeFramework']=='net10.0' and summary['BaselineNet10AuthenticFrozenValuesExact'] and
            summary['OriginalFinancialEventsAndCashExact'] and summary['OriginalPoliciesReplayed']==summary['SourceBrokerRequests']==summary['Orders']==0 and
            not summary['CloudActivated'] and not summary['ContinuousDrawdownCertified'] and
            not summary['PolicyReevaluationOrFullCloudReconstructionCertified'],'PUBLIC_PARTITION_NATIVE_SCOPE')
        assembly=load(z.read('net10-frozen-actual-assemblies.json'))['Assemblies']
        need({a['Name'] for a in assembly}=={'Mxm.Core','Mxm.Replay'} and
            all(a['TargetFramework']=='.NETCoreApp,Version=v10.0' for a in assembly),'PUBLIC_ACTUAL_NATIVE_NET10_ASSEMBLIES')
        frameworks.append({a['Name']:a['Sha256'] for a in assembly})
        names=[n for n in z.namelist() if n.startswith(root) and n.count('/')==1 and n.endswith('.net10-baseline.json')]
        need(len(names)==summary['Books'],'PUBLIC_EXACT_BOOK_FILES')
        for baseline_name in names:
            name=baseline_name[len(root):].removesuffix('.net10-baseline.json')
            before=load(zips['original'].read(name));baseline=load(z.read(baseline_name))
            updated=load(z.read(root+name+'.net10-supplement.json'))
            need(all(before[k]==baseline[k] for k in FIELDS),'PUBLIC_EXACT_OLD_MONETARY_VALUES')
            need(all(baseline[k]==updated[k] for k in IMMUTABLE),'PUBLIC_EVENT_CHAIN_CASH_CHECKPOINT_IDENTITY')
            old={r['At']:r for r in baseline['Changes']};new={r['At']:r for r in updated['Changes']}
            need(len(old)==len(baseline['Changes']) and len(new)==len(updated['Changes']) and
                all(new.get(at)==row for at,row in old.items()) and set(new)-set(old)<=CLOCKS and
                updated['RecoveredEquityPoints']+updated['UnknownAfter']==updated['UnknownBefore'],'PUBLIC_NO_LOST_OR_INVENTED_EQUITY')
            receipt=load(z.read(root+name+'.completed/book-receipt.json'))
            for file,expected in receipt['Files'].items():
                need(hashlib.sha256(z.read(root+name+'.completed/'+file)).hexdigest()==expected,'PUBLIC_EACH_COMPLETED_FILE_SHA')
            r=receipt['Result'];need(r in summary['Results'] and r['AdditionalRecovered']==len(new)-len(old) and
                r['Remaining']==updated['UnknownAfter'] and r['PreviousRemaining']==baseline['UnknownAfter'] and
                r['NewValues']==[new[t] for t in sorted(set(new)-set(old))],'PUBLIC_SUMMARY_MATCHES_NATIVE_VALUES')
            results.append(r);baseline_recovered+=baseline['RecoveredEquityPoints']
            worst_dd=max(worst_dd,updated['SampledDrawdownWithRecoveredMarks'])
    need(all(f==frameworks[0] for f in frameworks),'PUBLIC_IDENTICAL_NATIVE_DLLS_ACROSS_PARTITIONS')
    complete=load(zips['complete'].read('summary.json'))
    identity=lambda r:(r['Scenario'],r['SourceStudy'],r['Id'])
    need(len(results)==len({identity(r) for r in results})==12 and complete['Books']==12 and complete['PreviousRemaining']==24 and
        sorted(results,key=identity)==sorted(complete['Results'],key=identity) and
        complete['AdditionalRecovered']==sum(r['AdditionalRecovered'] for r in results) and
        complete['Remaining']==sum(r['Remaining'] for r in results),'PUBLIC_COMPLETE_TWELVE_BOOKS_AGGREGATE')
    proof=dict(Verifier='DIRECTOR_PUBLIC_DECIMAL_READBACK_1',ActualRun=spec['ActualRun'],ActualRevision=spec['ActualRevision'],
        WholeArchiveChecks=len(zips),Books=12,OriginalResidualValues=24,PreviouslyRecoveredValuesRecheckedExact=baseline_recovered,
        AdditionalRecovered=complete['AdditionalRecovered'],Remaining=complete['Remaining'],
        ActualCoreReplayNet10AssembliesIdentical=frameworks[0],OriginalEventsCashAndKnownValuationsExact=True,
        SourcePolicyOrFillReplay=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,
        CompletePolicyMigrationCertified=False,CloudRestartCertified=False,ContinuousDrawdownCertified=False,
        IndependentAuditorCertification=False,NewPredictiveOrFundedEdgeDemonstrated=False,
        WorstConditionalSampledDrawdown=str(worst_dd),Results=results)
    out.write_text(json.dumps(proof,indent=2,default=str)+'\n')
    for z in zips.values():z.close()
    print(json.dumps({k:proof[k] for k in ['Books','OriginalResidualValues','AdditionalRecovered','Remaining','PreviouslyRecoveredValuesRecheckedExact','WorstConditionalSampledDrawdown']}))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--archives',type=Path,required=True);p.add_argument('--metadata',type=Path,required=True);p.add_argument('--out',type=Path,required=True);a=p.parse_args()
    verify(a.archives,a.metadata,a.out)
