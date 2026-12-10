"""Exact residual XAUUSD valuation-only recovery on the existing VIEW lane.
No refresh, new credential path, annual campaign interruption, or unchanged replay.
"""
import argparse,collections,hashlib,json,os,shutil,subprocess
from pathlib import Path
from unittest.mock import patch
from . import owner_v3_remaining_trajectory_risk as diagnosed
from . import owner_v3_joint_alternatives as joint
from . import owner_v3_selective_held_source as selective
from . import owner_annual_view_tick_week as week
from . import owner_eer1_source as custody
from . import owner_eur_rollover_continuity as roll
from . import owner_hk50_usdhkd_covered_gap_settlement as tape
from . import source_history_universe as src
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import seal_new
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need
from .ctrader_proto import OpenApiMessages_pb2 as m,OpenApiModelMessages_pb2 as e
REG=Path('ops/v3-final-current-eq-source-20261210.json')
PINS=json.loads("{\"Study\":\"OWNER_V3_FINAL_CURRENT_EQ_SOURCE_1\",\"Prior\":[16413660261,48560763142,\"d4fcceabd32965bb360d4f9a61f5b32390dcb423a19a6657d0d1f16d5e8fe893\"],\"ExpectedClocks\":12,\"ExpectedAppearances\":24,\"Rows\":[{\"Day\":1794441600000,\"Symbol\":\"XAUUSD\",\"Side\":\"ASK\",\"Windows\":[[1794520800001,1794524399999]]},{\"Day\":1794441600000,\"Symbol\":\"XAUUSD\",\"Side\":\"BID\",\"Windows\":[[1794520800001,1794524399999]]}],\"PageBudgetPerSymbolSideDay\":16,\"MaximumRequestsPerDay\":64,\"DayDeadlineSeconds\":120,\"RegistrySha\":\"f592b3e0e884168abf7354e60c5bedbe5ae75b3030b9fecffd238baaca5e3245\",\"RefreshAuthorized\":false,\"Orders\":0,\"CloudActivated\":false}")
PLAN=Path('v3-final-current-eq-plan');CAP=Path('v3-final-current-eq-protected');PUBLIC=Path('v3-final-current-eq-public')
OUT=Path('evidence/v3-final-current-eq-source');SEALED=Path('v3-final-current-eq-sealed')
def check():
    p=read(REG);need(p==PINS,'V3_FINAL_EQ_REGISTRATION');diagnosed.check();return p
def plan():
    p=check();PLAN.mkdir(exist_ok=False);verified_download(*p['Prior'],PLAN/'prior')
    s=read(PLAN/'prior/summary.json');n=read(PLAN/'prior/native-readback.json')
    need(s['DistinctSymbolClocks']==p['ExpectedClocks'] and s['Appearances']==p['ExpectedAppearances'] and s['RecoveredAppearances']==0 and
        s['Run']==str(p['Prior'][1]) and s['AcquisitionPlan']['ExactRawTapeGapCandidates']==p['Rows'] and
        not s['AcquisitionPlan']['NoObservationOrConflict'] and n['RegistrySha256']==p['RegistrySha'] and
        len(n['Receipts'])==p['ExpectedAppearances'] and all(not x['ExecutionPermission'] for x in n['Receipts']),
        'V3_FINAL_EQ_AUTHENTIC_EXACT_GAPS')
    rows=[dict(Symbol=x['Symbol'],At=x['At'],Cost=x['Cost'],Position=x['Position']) for x in n['Receipts']]
    write(PLAN/'demands.json',rows)
    write(PLAN/'plan.json',dict(Study=p['Study'],RunId=os.environ['GITHUB_RUN_ID'],RegistrationSha256=sha(REG),
        PriorPublicSha256=p['Prior'][2],Rows=p['Rows'],DemandsSha256=sha(PLAN/'demands.json'),Orders=0,CloudActivated=False))
    shutil.rmtree(PLAN/'prior')
def load_plan():
    p=check();v=read(PLAN/'plan.json')
    need(v['Study']==p['Study'] and v['RunId']==os.environ['GITHUB_RUN_ID'] and v['Rows']==p['Rows'] and
        v['RegistrationSha256']==sha(REG) and v['PriorPublicSha256']==p['Prior'][2] and
        v['DemandsSha256']==sha(PLAN/'demands.json') and v['Orders']==0 and not v['CloudActivated'],'V3_FINAL_EQ_PLAN_BINDING')
    return dict(p,PriorPublicSha256=p['Prior'][2]),v
def configure():
    week.PLAN=PLAN;week.OUT=CAP;week.PUBLIC=PUBLIC
def capture():configure();week.capture(load_plan)
def verify():
    configure();week.verify(load_plan)
    s=read(PUBLIC/'summary.json');need(s['WindowsPlanned']==2 and s['Orders']==0 and not s['RefreshAttempted'],'V3_FINAL_EQ_VERIFIED_SCOPE')
    with open(os.environ['GITHUB_OUTPUT'],'a') as f:f.write('complete='+str(s['ScopeComplete']).lower()+'\n')
def preserve():
    # The qualified route retains its original environment/actor checks;
    # only the exact registered ciphertext destination and study differ.
    with patch.multiple(selective,check=check,OUT=OUT,TAG='research-custody-final-current-eq-20261210',
        TITLE='Encrypted final current EQ source; unpublished',
        BODY='MXM_FINAL_CURRENT_EQ_CIPHERTEXT_ONLY_1\nOriginal sealed VIEW packets; no keys, plaintext, product, orders or Cloud.'):
        selective.preserve()
def prepare(work):
    p,v=load_plan();s=read(PUBLIC/'summary.json')
    need(s['ScopeComplete'] and s['ProviderViewScopeVerified'] and s['UnverifiedPackets']==0 and
        s['PlanSha256']==sha(PLAN/'plan.json'),'V3_FINAL_EQ_COMPLETE_VERIFIED_PACKETS')
    joint.prepare(work)
    manifest=read(work/'joint-manifest.json')
    need(manifest['RecoveryRegistrySha256']==p['RegistrySha'],'V3_FINAL_EQ_BASE_REGISTRY')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode()
    receipt=read(CAP/'receipt.json');materialized=[]
    spec=next(x for x in manifest['Sources'] if x['Label']=='CURRENT_EXPOSED');directory=Path(spec['TickDirectory'])
    for d in receipt['Days']:
        q=custody.unpack(CAP,d['Sealed'],key,os.environ['GITHUB_RUN_ID']);packets=q['Packets']
        need(packets and q['Rows'],'V3_FINAL_EQ_PACKET_SOURCE')
        account=src.decode(packets[0]['reqType'],packets[0]['req']).ctidTraderAccountId
        need(src.original_account(account),'V3_FINAL_EQ_ORIGINAL_ACCOUNT')
        roster=src.decode(packets[0]['resType'],packets[0]['res'])
        need(src.matching(roster,m.ProtoOASymbolsListRes,account),'V3_FINAL_EQ_ROSTER')
        names={r.symbolId:r.symbolName for r in roster.symbol}
        records=collections.defaultdict(lambda:([],[]));original=roll.tick_window
        def observed(request,acct,symbol,side,lo,hi,budget):
            ticks,leaves=original(request,acct,symbol,side,lo,hi,budget)
            need(names[symbol]=='XAUUSD' and all(x[2] in week.GOOD for x in leaves),'V3_FINAL_EQ_PACKET_WINDOW')
            k=names[symbol],'BID' if side==e.BID else 'ASK'
            records[k][0].extend(ticks);records[k][1].extend((x[0],x[1]) for x in leaves)
            return ticks,leaves
        j=src.ReadbackJournal(packets)
        with patch.object(roll,'tick_window',observed):rows=week.collect(j,account,p,[r for r in v['Rows'] if r['Day']==d['Day']])
        need(rows==q['Rows'] and j.index==len(packets)==d['Requests'],'V3_FINAL_EQ_TAPE_PACKET_PARITY')
        for (symbol,side),(ticks,spans) in sorted(records.items()):
            prefix=hashlib.sha256(symbol.encode()).hexdigest()+'-'+side.lower()+'-eer1'
            tf=directory/(prefix+'.ticks');cf=directory/(prefix+'.coverage')
            tape.append(tf,ticks);tape.append(cf,spans)
            materialized.append(dict(Symbol=symbol,Side=side,NewTicks=len(ticks),NewCoverageSpans=len(spans),
                TickSha256=sha(tf) if tf.exists() else None,CoverageSha256=sha(cf)))
    need(len(materialized)==2 and sum(x['NewTicks'] for x in materialized)==s['NewAcceptedTickRecords'],'V3_FINAL_EQ_MATERIALIZED_ROSTER')
    write(work/'new-materialized.json',dict(Materialized=materialized,VerifiedPackets=s['VerifiedPackets'],
        NewAcceptedTickRecords=s['NewAcceptedTickRecords']))
def evaluate(work):
    p,v=load_plan();need(not any(os.environ.get(k) for k in ('GH_TOKEN','R3_CUSTODY_PRIVATE_KEY_PEM',
        'R3_CTRADER_ACCESS_TOKEN','R3_CTRADER_MANUAL_VIEW_ACCESS_TOKEN','R3_CTRADER_REFRESH_TOKEN','R3_CTRADER_CLI_PASSWORD')),'V3_FINAL_EQ_NO_CREDENTIALS')
    OUT.mkdir(parents=True,exist_ok=False);target=OUT/'native-readback.json'
    dll=Path('research/JointNetCapital/bin/Release/net10.0/Mxm.Replay.dll').resolve()
    subprocess.run(['dotnet',str(dll),'--v3-remaining-trajectory-readback',str(work/'joint-manifest.json'),str(PLAN/'demands.json'),str(target)],check=True)
    s=read(target);need(s['DemandsSha256']==sha(PLAN/'demands.json') and s['RegistrySha256']==p['RegistrySha'] and
        len(s['Receipts'])==p['ExpectedAppearances'] and s['PolicyEvaluations']==s['SourceBrokerRequests']==s['Orders']==0 and
        not s['CloudActivated'],'V3_FINAL_EQ_NATIVE_RESULT')
    recovered=[x for x in s['Receipts'] if x['RecoveredValuation'] or x['OriginalMarkSupported']]
    comparisons=[];raw_sha=None;sealed_sha=None
    if recovered:
        manifest=read(work/'joint-manifest.json')
        manifest.update(Study='OWNER_V3_COHERENT_RESIDUAL_EXPERT_1',JointSearchWidth=None,
            RecoveryAffectedBooks={'CURRENT_EXPOSED':sorted({x['Cost'] for x in recovered})})
        mp=work/'affected-manifest.json';write(mp,manifest)
        raw=work/'affected-result';subprocess.run(['dotnet',str(dll),'--v3-causal-expert',str(mp),str(raw)],check=True)
        a=read(raw/'summary.json')
        need(a['ManifestSha256']==sha(mp) and len(a['Sources'])==1 and a['Sources'][0]['Source']=='CURRENT_EXPOSED' and
            a['OriginalPredictorsRefitted']==a['OriginalLabelsRegenerated']==a['Orders']==a['SourceBrokerRequests']==0 and not a['CloudActivated'],'V3_FINAL_EQ_AFFECTED_RESULT')
        for x in a['Sources'][0]['Books']['Policies']:
            comparisons.append(dict(Cost=x['Cost'],Policy=x['Policy'],NET=x['ClosedNet'],BRUT=x['ClosedGross'],
                UnknownEquity=x['UnknownEquityClocks'],UnknownFunding=x['UnknownFundingClocks'],RiskOverruns=x['RiskOverrunCount'],
                SampledDD=x['Summary']['MaximumSampledDrawdown'],BookSha256=sha(raw/'CURRENT_EXPOSED'/x['DetailsFile'])))
        need({x['Cost'] for x in comparisons}=={x['Cost'] for x in recovered},'V3_FINAL_EQ_AFFECTED_COST_ROSTER')
        SEALED.mkdir();packed=Path(shutil.make_archive(str(work/'affected-result'),'zip',raw))
        cipher=seal_new(packed.read_bytes(),(work/'recipient.pem').read_bytes(),os.environ['GITHUB_RUN_ID'])
        (SEALED/'affected-books.sealed').write_bytes(cipher);raw_sha=sha(packed);sealed_sha=hashlib.sha256(cipher).hexdigest()
    write(OUT/'summary.json',dict(Study=p['Study'],RecoveredAppearances=len(recovered),RemainingAppearances=p['ExpectedAppearances']-len(recovered),
        SourceMaterialization=read(work/'new-materialized.json'),AffectedBookEvaluations=len(comparisons),Comparisons=comparisons,
        RawBooksSha256=raw_sha,SealedBooksSha256=sealed_sha,SameReadbackRegistry=True,
        ExactHistoricalPolicyComponentAttributionCertified=False,SourceBrokerRequestsDuringEvaluation=0,Orders=0,CloudActivated=False,
        ContinuousDrawdownCertified=False,Run=os.environ['GITHUB_RUN_ID'],Revision=os.environ['GITHUB_SHA']))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','plan','capture','verify','prepare','evaluate','preserve']);a.add_argument('--work',type=Path);v=a.parse_args()
    if v.stage in ('prepare','evaluate'):globals()[v.stage](v.work)
    else:globals()[v.stage]()
