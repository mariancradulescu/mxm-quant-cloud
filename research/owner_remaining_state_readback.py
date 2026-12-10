"""Read conserved native causes and common-book states without any replay.

No counterfactual profit is added to another. Cause flags and counters have
their native limited meaning; they do not reconstruct missing quote receipts.
"""
import hashlib,json,os,subprocess
from collections import Counter
from decimal import Decimal,localcontext
from .decode import need
from .verified_research_cache import sha
from pathlib import Path

class NativeIdentityOracle:
    """The verified frozen Core owns Hash(object), including JSON-string bytes."""
    def __enter__(self):
        from .owner_remaining_incremental import worker_fingerprint,original,read_line
        worker_fingerprint()
        core=original.source.EVALUATOR.parent/'Mxm.Core.dll'
        oracle=Path('research/NativeRemainingIdentity/bin/Release/net10.0/NativeRemainingIdentity.dll')
        need(core.is_file() and oracle.is_file(),'REMAINING_NATIVE_IDENTITY_BINARY')
        self.core_sha256=sha(core);self.oracle_sha256=sha(oracle)
        env={k:os.environ[k] for k in ('PATH','HOME','DOTNET_ROOT','DOTNET_ROOT_X64') if k in os.environ}
        self.worker=subprocess.Popen(['dotnet',str(oracle.resolve()),str(core.resolve())],env=env,
            stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.PIPE,text=True,bufsize=1)
        self.read_line=read_line
        need(read_line(self.worker,30)=='NATIVE_REMAINING_IDENTITY_READY','REMAINING_NATIVE_IDENTITY_READY')
        return self
    def hash(self,text):
        self.worker.stdin.write(json.dumps(text)+'\n');self.worker.stdin.flush()
        value=self.read_line(self.worker,30)
        need(len(value)==64 and all(c in '0123456789abcdef' for c in value),'REMAINING_NATIVE_IDENTITY_REPLY')
        return value
    def __exit__(self,*_):
        self.worker.stdin.close()
        try:self.worker.wait(timeout=30)
        except subprocess.TimeoutExpired:self.worker.kill();self.worker.wait()
        self.worker.stdout.close();self.worker.stderr.close()
        need(self.worker.returncode==0,'REMAINING_NATIVE_IDENTITY_EXIT')

def document(text):return json.loads(text,parse_float=Decimal)

def envelope(text):
    value=document(text);payload=value['Payload']
    need(hashlib.sha256(payload.encode()).hexdigest()==value['Sha256'],'REMAINING_READBACK_ENVELOPE_HASH')
    return document(payload)

def book(text):
    engine=document(text);session=envelope(engine['Session']);ledger=envelope(session['Ledger'])
    need(ledger['InitialCashEur']==300 and ledger['MonetaryDomain']=='MODEL_REPLAY',
        'REMAINING_READBACK_COMMON_CAPITAL_DOMAIN')
    return engine,ledger

def readback(journal,work,identity):
    by={r['Path']:r for r in journal['Files']};raw_by={r['RawSha256']:r for r in journal['Files']}
    def state(row):
        path=work/row['Path'];need(sha(path)==row['RawSha256'],'REMAINING_READBACK_STATE_HASH')
        return document(path.read_text())['Result']
    pilots=[]
    for cost,path in journal['SeedHeads'].items():
        row=by[path];pilots.append(dict(Cost=cost,NativeStateSha256=row['RawSha256'],Complete=row['Complete'],
            PilotBook=row['PilotBook'],PolicyQualified=False))
    domains=[]
    for key,path in journal['BranchHeads'].items():
        row=by[path];native=state(row);seed=state(raw_by[row['SeedSha256']]);offer=seed['Offers'][row['OfferIndex']]
        initial=seed['Seeds'][offer['InitialBookIdentity']]
        need(identity(initial)==offer['InitialBookIdentity'] and
            native['InitialBookIdentity']==offer['InitialBookIdentity'] and native['Offer']==offer['Offer'],
            'REMAINING_READBACK_INITIAL_IDENTITY')
        engine,ledger=book(initial)
        need(ledger['CashEur']==offer['InitialCashEur'] and len(ledger['Positions'])==offer['HeldBefore'] and
            len(ledger['Pending'])==offer['PendingBefore'] and engine['LastAt']<native['Offer']['At'],
            'REMAINING_READBACK_INITIAL_MONEY_OR_CLOCK')
        endpoints=[];cause_counts=Counter();unknown_clocks=[]
        for chunk in native['Chunks']:
            cause_counts['GapChunks']+=int(chunk['Gap']);cause_counts['RiskChunks']+=int(chunk['Risk'])
            if chunk['Failure'] is not None:cause_counts[chunk['Failure']]+=1
            for checkpoint in chunk['Checkpoints'] or []:
                end,end_ledger=book(checkpoint)
                need(end['LastAt']>=native['Offer']['At'] and end_ledger['Clock']>=ledger['Clock'],
                    'REMAINING_READBACK_ENDPOINT_CLOCK')
                new_unknown=end['SourceUnknownClocks']-engine['SourceUnknownClocks']
                new_gaps=end['GapExposures']-engine['GapExposures']
                need(new_unknown>=0 and new_gaps>=0,'REMAINING_READBACK_MONOTONE_CAUSE_COUNTERS')
                new_trips=end['Trips'][native['OldTrips']:]
                unknown=[p['At'] for p in end['Curve'] if p['EquityEur'] is None and p['Held']>0]
                unknown_clocks+=unknown
                endpoints.append(dict(LastAt=end['LastAt'],CashEur=end_ledger['CashEur'],
                    MaximumSampledDrawdown=end_ledger['MaximumSampledDrawdown'],
                    HistoryEvidenceIncomplete=end_ledger['HistoryEvidenceIncomplete'],
                    NewSourceUnknownClocks=new_unknown,NewGapExposureCounter=new_gaps,
                    NewCompleteTrips=len(new_trips),NewTripsCrossedUnknown=sum(t['CrossedUnknownHistory'] for t in new_trips),
                    SampledUnknownHeldClocks=len(unknown)))
        # These conditional alternatives belong to one domain. Do not sum
        # either their cash or their deltas into portfolio performance.
        alternatives=native['Branches'];bridge=[]
        if native['Status']=='SETTLED_MATCHED_COMMON_BOOK':
            need(native['AvailableAt']>native['Offer']['At'] and len(alternatives)==native['ContractAlternatives'] and
                len({a['ResidualUnits'] for a in alternatives})==len(alternatives),
                'REMAINING_READBACK_COMMON_MATURITY')
            close=next(a for a in alternatives if a['ResidualUnits']==0)
            with localcontext() as ctx:
                ctx.prec=80
                for a in alternatives:
                    delta=a['FinalCashEur']-close['FinalCashEur']
                    managed=a['ManagedNetEur']-close['ManagedNetEur']
                    other=a['OtherPortfolioNetEur']-close['OtherPortfolioNetEur']
                    need(abs(delta-managed-other)<=Decimal('0.000000000001'),'REMAINING_READBACK_NATIVE_MONEY_BRIDGE')
                    bridge.append(dict(ResidualUnits=a['ResidualUnits'],DeltaCommonCashVersusClose=delta,
                        DeltaManaged=managed,DeltaOtherPortfolio=other,NativeMaximumSampledDrawdown=a['MaximumSampledDrawdown']))
        domains.append(dict(Cost=row['CostScenario'],SourceSeedSha256=row['SeedSha256'],
            NativeStateSha256=row['RawSha256'],OfferIndex=row['OfferIndex'],NativeStatus=native['Status'],
            Complete=row['Complete'],DecisionAt=native['Offer']['At'],AvailableAt=native['AvailableAt'],
            InitialBookIdentity=offer['InitialBookIdentity'],InitialCashEur=ledger['CashEur'],
            InitialHeld=len(ledger['Positions']),InitialPending=len(ledger['Pending']),
            InitialHistoryEvidenceIncomplete=ledger['HistoryEvidenceIncomplete'],
            InitialMaximumSampledDrawdown=ledger['MaximumSampledDrawdown'],
            ContractAlternatives=native['ContractAlternatives'],NativeCauseFlags=dict(cause_counts),
            EndpointWitnesses=endpoints,FirstSampledUnknownHeldAt=min(unknown_clocks,default=None),
            LastSampledUnknownHeldAt=max(unknown_clocks,default=None),CommonMoneyBridge=bridge))
    return dict(Study='OWNER_REMAINING_CONSERVED_STATE_READBACK_1',Run=journal['Run'],
        SourceSha256=journal['InputSha256'],NativeCodeSha256=journal['NativeCodeSha256'],
        Pilots=pilots,Domains=domains,StatusCounts=dict(Counter(d['NativeStatus'] for d in domains)),
        NativeStatesRecomputed=0,CounterfactualCashOrProfitSummed=False,LearningPromotionPerformed=False,
        PerClockQuoteFailureCausesRecovered=False,FundingContractReconciliationPerformed=False,
        ContinuousDrawdownCertified=False,PortfolioQualified=False,Orders=0,CloudActivated=False)
