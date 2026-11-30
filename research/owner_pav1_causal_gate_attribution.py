"""Join same-state native paired gate evidence to original actual portfolio admissions.
A forecast at one book's state is never represented as the other book's decision.
"""
import argparse
from collections import Counter,defaultdict
from decimal import Decimal,localcontext
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .owner_pav1_common_opportunity import index,sums
from . import owner_pav1_source_factorial as factorial
from . import owner_pav1_normalized_transition as norm
D=Decimal;RUN=46519282561
PINS=[(15428105338,'701edf36ef598e0f751aa35a3708823049be4e1d7c1a09d1caed93a6707f8e19'),
(15425194099,'296050360c1e599b10aba81da3344603c1aa6b6f52abbd1b65b378729a9a04b0'),
(15425259137,'9db83d17612eba6fe21a876a978e54954ba3a94769ce8f8856fb2f00e8f96da0')]
OUT=Path('pav1-causal-gate-attribution-public')
def gate(row):
    x=row['PairedTransition']
    def positive(a,b):return a is not None and b is not None and a>0 and b>0
    a=positive(x['ControlGrossLowerEur'],x['ControlNetLowerEur'])
    b=positive(x['AlternativeGrossLowerEur'],x['AlternativeNetLowerEur'])
    need(a==x['ControlPass'] and b==x['AlternativePass'],'CAUSAL_GATE_FLAG_PARITY')
    return 'BOTH_PASS' if a and b else 'CONTROL_ONLY' if a else 'ALTERNATIVE_ONLY' if b else 'NEITHER_PASS'
def key(r):return r['Symbol'],r['Family'],r['Side'],r['At']
def receipt_rows(receipts,book_id,books):
    # CASH inherits the capture profile and is exported alongside active books.
    # Bind every export to its declared profile before selecting the active ID.
    expected={b['Id'] for b in books if b['Profile'].get('CapturePairedTransitionEvidence',False)}
    need(len(receipts)==len(expected) and {r['Id'] for r in receipts}==expected and
        book_id in expected and all(isinstance(r['Rows'],list) for r in receipts),'CAUSAL_GATE_RECEIPT_BOOK')
    return next(r['Rows'] for r in receipts if r['Id']==book_id)
def phase(at,selection,evaluation):return 'BEFORE_SELECTION' if at<selection else 'SELECTION' if at<evaluation else 'LATER'
def witness_index(rows,counts,start,end):
    by={};retained=Counter()
    for r in rows:
        k=key(r);need(k not in by and start<=r['At']<end and r['Units']>0 and r['ReservedRiskEur']>0 and
            r['KnownRoundTripCostEur']>=0 and r['NextManagementFundingCeilingEur'] is not None and
            r['ProtectiveStop']>0 and r['PriceTarget']>0,'CAUSAL_GATE_WITNESS_IDENTITY')
        g=gate(r);retained[g]+=1;by[k]=r
    actual={x:counts.get('PAV1_PAIRED_'+x,0) for x in ('BOTH_PASS','CONTROL_ONLY','ALTERNATIVE_ONLY','NEITHER_PASS')}
    need(all(retained[k]<=v for k,v in actual.items()),'CAUSAL_GATE_NATIVE_COUNT_BOUND')
    return by,dict(Native=actual,Retained=dict(retained),WithoutRetainedReceipt={k:v-retained[k] for k,v in actual.items()})
def same_inputs(row,observed):
    if observed is None or observed['Forecast'] is None:return None
    f=observed['Forecast'];keys=('Units','ReservedRiskEur','KnownRoundTripCostEur','NextManagementFundingCeilingEur')
    return all(f[k]==row[k] for k in keys)
def contrast(rows,book,control,alternative,selection,evaluation,start,end):
    actual=index(book);c=index(control);a=index(alternative)
    by,receipt=witness_index(rows,book['Result']['NativeDecisions'],start,end)
    need({k for k,r in by.items() if r['Decision'] in ('LONG_PENDING','SHORT_PENDING')}==set(actual),'CAUSAL_GATE_ACTUAL_ADMISSION_PARITY')
    groups=defaultdict(list);missing=Counter();witnesses=[]
    for k in sorted(by.keys()|c.keys()|a.keys()):
        row=by.get(k);co=c.get(k);al=a.get(k);observed=actual.get(k)
        label=gate(row) if row is not None else 'NO_RETAINED_SAME_STATE_WITNESS'
        stage=phase(k[3],selection,evaluation)
        status=row['Decision'] if row is not None else 'OTHER_BOOK_DECISION_UNKNOWN'
        overlap='BOTH_ORIGINAL_ADMISSIONS' if co and al else 'CONTROL_ONLY_ADMISSION' if co else 'ALTERNATIVE_ONLY_ADMISSION' if al else 'NEITHER_ORIGINAL_ADMISSION'
        if row is None:missing[overlap]+=1
        cr=same_inputs(row,co) if row else None;ar=same_inputs(row,al) if row else None
        check_control=None;check_alternative=None
        if cr:check_control=co['Forecast']['Payoff']['NetLowerEur']==row['PairedTransition']['ControlNetLowerEur']
        if ar:check_alternative=al['Forecast']['Payoff']['NetLowerEur']==row['PairedTransition']['AlternativeNetLowerEur']
        entry=dict(Phase=stage,Key=list(k),GateAtFactorialBookState=label,ActualFactorialDecision=status,OriginalAdmissionOverlap=overlap,
            SameMonetaryInputsControl=cr,SameMonetaryInputsAlternative=ar,ControlLowerMatchesAtSameInputs=check_control,
            AlternativeLowerMatchesAtSameInputs=check_alternative,FactorialActual=observed,ControlActual=co,AlternativeActual=al,GateReceipt=row)
        witnesses.append(entry);groups[stage,label,status,overlap].append(entry)
    summaries=[]
    with localcontext() as ctx:
        ctx.prec=100
        for k,rs in sorted(groups.items()):
            summaries.append(dict(Phase=k[0],GateAtFactorialBookState=k[1],ActualFactorialDecision=k[2],OriginalAdmissionOverlap=k[3],Count=len(rs),
                Control=sums([x['ControlActual'] for x in rs if x['ControlActual'] is not None]),
                Alternative=sums([x['AlternativeActual'] for x in rs if x['AlternativeActual'] is not None]),
                Factorial=sums([x['FactorialActual'] for x in rs if x['FactorialActual'] is not None]),
                ControlComparableInputs=sum(x['SameMonetaryInputsControl'] is True for x in rs),
                AlternativeComparableInputs=sum(x['SameMonetaryInputsAlternative'] is True for x in rs),
                ControlEqualLower=sum(x['ControlLowerMatchesAtSameInputs'] is True for x in rs),
                AlternativeEqualLower=sum(x['AlternativeLowerMatchesAtSameInputs'] is True for x in rs)))
    return dict(GateReceipt=receipt,NoRetainedWitness=dict(missing),Groups=summaries,Witnesses=witnesses,
        ActualOtherBookRejectionInferred=False,CounterfactualFillInferred=False)
def check():
    factorial.check()
    r=dict(PairedTransition=dict(ControlGrossLowerEur=D(2),ControlNetLowerEur=D(1),AlternativeGrossLowerEur=None,AlternativeNetLowerEur=None,ControlPass=True,AlternativePass=False))
    assert gate(r)=='CONTROL_ONLY'
    assert same_inputs({},None) is None
    b=[dict(Id=x,Profile=dict(CapturePairedTransitionEvidence=True)) for x in ('ACTIVE','CASH_MARKET_TIME')]
    assert receipt_rows([dict(Id='CASH_MARKET_TIME',Rows=[]),dict(Id='ACTIVE',Rows=[r])],'ACTIVE',b)==[r]
    from .guard import CaptureContractError
    for bad in ([dict(Id='ACTIVE',Rows=[])], [dict(Id='ACTIVE',Rows=[])]*2,
                [dict(Id='ACTIVE',Rows=[]),dict(Id='UNREGISTERED',Rows=[])]):
        try:receipt_rows(bad,'ACTIVE',b)
        except CaptureContractError:pass
        else:raise AssertionError('CAUSAL_GATE_INVALID_EXPORT_ACCEPTED')
def evaluate(work):
    check();work.mkdir();OUT.mkdir();p=factorial.check();reports=[]
    for i,(aid,digest) in enumerate(PINS):
        c=p['ParentArtifacts'][i];a=p['AsymmetricArtifacts'][i]
        folders=[work/f'{tag}-{i}' for tag in ('factorial','control','asymmetric')]
        for spec,folder in zip(((aid,RUN,digest),(c['Id'],p['ParentRun'],c['Sha256']),(a['Id'],p['AsymmetricRun'],a['Sha256'])),folders):
            verified_download(*spec,folder)
        data=[read(f/'result.json') for f in folders]
        for d,f,study in zip(data,folders,('MONETARY_PAV1_SOURCE_FACTORIAL_1',norm.check()['Study'],'MONETARY_PAV1_ASYMMETRIC_PATH_1')):
            need(d['Study']==study and d['ProtocolSha256']==sha(f/'registered-plan.json') and
                d['SourceSha256']==norm.check()['SourceSha256'] and d['Stress']==D(i)/2 and d['Orders']==0 and not d['CloudActivated'],'CAUSAL_GATE_ARCHIVE_BINDING')
        need(all(tuple(d[k] for k in ('Start','SelectionFrom','EvaluationFrom','End'))==tuple(data[0][k] for k in ('Start','SelectionFrom','EvaluationFrom','End')) for d in data),'CAUSAL_GATE_CALENDAR_BINDING')
        ids=('PAV1_NORM_RISK_ASYM_HOLD_25','PAV1_NORM_RISK_25','PAV1_ASYMMETRIC_ENTRY_25')
        books=[next(b for b in d['CommonBooks'] if b['Id']==bid) for d,bid in zip(data,ids)]
        receipts=read(folders[0]/'paired-transition-evidence.json')
        rows=receipt_rows(receipts,ids[0],data[0]['CommonBooks'])
        d=data[0];z=contrast(rows,*books,d['SelectionFrom'],d['EvaluationFrom'],d['Start'],d['End'])
        file=f'S{i}-causal-gate-attribution.json';write(OUT/file,z)
        report=dict(Stress=i,FactorialArtifact=aid,ControlArtifact=c['Id'],AlternativeArtifact=a['Id'],WitnessFile=file,
            **{k:v for k,v in z.items() if k!='Witnesses'})
        reports.append(report)
        print('PAV1_CAUSAL_GATE_COUNTS '+exact_json(dict(Stress=i,GateReceipt=z['GateReceipt'],NoRetainedWitness=z['NoRetainedWitness'])),flush=True)
    write(OUT/'summary.json',dict(Study='PAV1_CAUSAL_GATE_ATTRIBUTION_1',Reports=reports,
        SameStateForecastNotOtherBookState=True,MissingReceiptNotRejection=True,ExactGeometryAcrossBooksNotCertified=True,
        ActualOtherBookRejectionInferred=False,CounterfactualFillInferred=False,OriginalPoliciesReplayed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work)
