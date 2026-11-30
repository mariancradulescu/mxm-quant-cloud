"""Resume immutable ledger restatement with exact verified registry and phase binding."""
import argparse,gc,gzip,json,os,shutil,hashlib,subprocess
from decimal import Decimal
from pathlib import Path
from .decode import need
from .custody import unseal_new
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_residual_recovery as prior
from .owner_pav1_market_time import REPLAY
RUN=46407528642
REPORT=[15376198150,46407528642,"631e89be7ae03cd5dd80ab4f0069ae9bc992209d9a9a2199a35a1102a6a4a910"]
PLAN=[15373988060,46407528642,"f9f81887231b95c33e7ca57c581268a4960e1e2ab3c4fa129c39a57986b78e46"]
PACKETS=[[15375662022,46407528642,"15a6f35fcc6ea02f92dbb5e94ec4d9df024addcad852e260816a029d3643d4f0"],[15376230552,46407528642,"59218156e74af0ee99f9a4d87fc6ede481919ab283ec0555f34775ec9026a452"],[15375271971,46407528642,"5f28c7e4950736fcf6823d43bffe4f385b296d7be9308b9bf58d7dda633ae4db"],[15374612986,46407528642,"9b2aa3dfa0ea8021206e80eb7089a3f3c1b4ab0a07449708934eec41e8cf8959"],[15374348101,46407528642,"5dfd091796b5f7ded1535e34a4d06b4d5e0d53af08aa617d99906cf26755f198"],[15375047571,46407528642,"8b3f36aa3412d89454e4fbb3b88f0677722ca0cd9033623ab4f8e3c7ac564347"],[15374583178,46407528642,"3fc1f9522af107dcfe383be74c95eeadd5b8576955803ea332d4cbb9d024529b"],[15375586724,46407528642,"5f911e108512f3088999f0bd93943d5c9ed5cc7b92061313e38d7dbce3daece2"],[15375057709,46407528642,"d9547bf5330897d00a7530406ed15154f6847eabeb55f33fe2bf7c26caf3f699"],[15375367376,46407528642,"258040f6ff878cef67ed440ae5a111f5d9e079b83c4881eecda7d506dab31c40"],[15375167033,46407528642,"afbc970f5644a1bcd0c965aaff9842d3c72e5695f893872fcdb8cb6376b58e0e"],[15374688047,46407528642,"0af4c521b7fa29ab1b47ef77d5ad015bb0c1005eaca89c18c59d612e6b44ae95"]]
OUT=Path('estate-frozen-recovery-public')
def select_final(manifest,stress,through,wanted):
    prefix=f'S{stress}/checkpoints/{through}/'
    rows={x['Path'][len(prefix):]:x for x in manifest['Files'] if x['Path'].startswith(prefix)}
    need(len(rows)==sum(x['Path'].startswith(prefix) for x in manifest['Files']) and all(Path(n).name==n for n in rows),'FROZEN_FINAL_SCOPE')
    need({n+'.json' for n in wanted}|{'resume.json'}<=set(rows),'FROZEN_FINAL_PHASE_INVENTORY')
    return rows
def decrypt_file(row,folder,dest,key,run):
    offset=0;h=hashlib.sha256()
    with dest.open('xb') as out:
        for part in row['Parts']:
            n=part['File'];need(Path(n).name==n,'FROZEN_SAFE_PART')
            raw=(folder/n).read_bytes();need(hashlib.sha256(raw).hexdigest()==part['CipherSha256'],'FROZEN_CIPHER_HASH')
            clear=gzip.decompress(unseal_new(raw,key,run))
            need(part['Offset']==offset and len(clear)==part['Bytes'] and hashlib.sha256(clear).hexdigest()==part['PlainSha256'],'FROZEN_PART_HASH')
            out.write(clear);h.update(clear);offset+=len(clear)
    need(offset==row['Bytes'] and h.hexdigest()==row['Sha256'],'FROZEN_FILE_HASH')
def restore_books(spec,folder,dest,key,source,protocol,stress,through,wanted):
    verified_download(*spec,folder);run=str(spec[1]);pub=read(folder/'checkpoint-receipt.json')
    need(sha(folder/'manifest.sealed')==pub['ManifestCipherSha256'],'FROZEN_MANIFEST_HASH')
    m=json.loads(gzip.decompress(unseal_new((folder/'manifest.sealed').read_bytes(),key,run)))
    checks=dict(PublicParity=m=={k:v for k,v in pub.items() if k!='ManifestCipherSha256'},Run=m['RunId']==run,
        Source=m['SourceSha256']==source,Protocol=m['ProtocolSha256']==protocol,
        Inventory=len(m['Files'])==m['ExpectedFiles']==len({x['Path'] for x in m['Files']}),Orders=m['Orders']==0 and not m['CloudActivated'])
    write(OUT/'binding-receipt.json',dict(Checks=checks,OriginalComplete=m['Complete'],ExpectedThrough=through,Artifact=spec[0]))
    need(all(checks.values()),'FROZEN_AUTHENTIC_MANIFEST')
    rows=select_final(m,stress,through,wanted);dest.mkdir()
    state_path=dest/'resume.json';decrypt_file(rows['resume.json'],folder,state_path,key,run)
    state=read(state_path);files=state['Files'];binding=state['Binding']
    need(state['Version']=='FACTORIAL_REPLAY_V1' and state['Through']==through and state['LastClock']<through and
        binding['Source']==source and binding['Protocol']==protocol and set(files)==set(rows)-{'resume.json'} and
        all(rows[n]['Sha256']==h for n,h in files.items()),'FROZEN_FINAL_PHASE_BINDING')
    write(OUT/'final-phase-receipt.json',dict(Artifact=spec[0],Through=through,LastClock=state['LastClock'],
        OriginalComplete=m['Complete'],Files=files,SourceSha256=source,ProtocolSha256=protocol))
    del state;state_path.unlink();gc.collect()
    for name in sorted(wanted):
        n=name+'.json';path=dest/n;decrypt_file(rows[n],folder,path,key,run);yield path
def registry(work,old,proof):
    verified_download(*PLAN,work/'plan')
    planpath=work/'plan/plan.json';plan=read(planpath)
    need(plan['RunId']==str(RUN) and plan['PriorRegistrySha256']==sha(old) and len(plan['Partitions'])==len(PACKETS),'FROZEN_PRIOR_PLAN')
    merged=work/'extended-registry.json';requests=0;count=0
    with old.open('rb') as inp,merged.open('wb') as out:
        remaining=old.stat().st_size-3
        while remaining:
            b=inp.read(min(1024*1024,remaining));need(bool(b),'FROZEN_REGISTRY_STREAM');out.write(b);remaining-=len(b)
        need(inp.read()==b']}\n','FROZEN_REGISTRY_ENVELOPE')
        for i in sorted(range(len(PACKETS)),key=str):
            folder=work/f'packet-{i}';verified_download(*PACKETS[i],folder)
            rec=read(folder/'verified.json')
            need(rec['Index']==i and rec['RunId']==str(RUN) and rec['PlanSha256']==sha(planpath) and rec['Orders']==0 and not rec['CloudActivated'],'FROZEN_VERIFIED_PACKET_BINDING')
            requests+=rec['PacketsReconciled']
            for row in rec['Rows']:
                out.write(b',');out.write(exact_json(row).encode());count+=1
            del rec;shutil.rmtree(folder);gc.collect()
        out.write(b']}\n')
    need(count==proof['AdditionalPrefixRows']==566840 and requests==proof['SourceBrokerRequests']==2310 and sha(merged)==proof['ExtendedSha256'],'FROZEN_EXTENDED_REGISTRY_EXACT_PARITY')
    return merged
def check():
    need(len(PACKETS)==12 and all(len(x[2])==64 for x in PACKETS),'FROZEN_PACKET_REGISTRATION')
    fake=dict(Files=[dict(Path='S0/checkpoints/20/A.json'),dict(Path='S0/checkpoints/20/resume.json')])
    assert len(select_final(fake,0,20,{'A'}))==2
def evaluate(work,stress):
    check();work.mkdir(parents=True);OUT.mkdir()
    verified_download(*REPORT,work/'previous');prev=work/'previous';proof=read(prev/'registry-receipt.json')
    (work/'base').mkdir()
    d,p,a,root,receipt,old=prior.restore(work/'base')
    extended=registry(work,old,proof)
    verified_download(prior.ctx.ESTATE['Id'],prior.ctx.ESTATE['Run'],prior.ctx.ESTATE['Sha256'],work/'original')
    report=work/'original'/f'S{stress}-result.json';raw=read(report)
    protocol=receipt['ProtocolSha256'];source=receipt['SourceSha256'];through=read(root/'plan.json')['End']
    need(raw['SourceSha256']==source and raw['ProtocolSha256']==protocol and raw['Stress']==Decimal(stress)/2 and raw['Orders']==0 and not raw['CloudActivated'],'FROZEN_ORIGINAL_REPORT')
    wanted={b['Id'] for b in raw['CommonBooks'] if not b['Id'].startswith('CASH')}
    need(len(wanted)==4,'FROZEN_FOUR_BOOKS');del raw;gc.collect()
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();results=[]
    env=dict(os.environ,MXM_ECONOMIC_COMPACT_REGISTRY='1',MXM_ECONOMIC_STREAM_REGISTRY='1',MXM_ECONOMIC_MAPPED_PROTECTION='1',MXM_ECONOMIC_COMPACT_CLOCK_INDEX='1')
    for path in restore_books(prior.BOOKS[stress],work/'cipher',work/'books',key,source,protocol,stress,through,wanted):
        out=OUT/(path.stem+'-equity.json')
        subprocess.run(['dotnet',REPLAY,'--owner-frozen-held-equity',str(root/'source.json'),str(root/'verified-protection'),str(extended),str(path),str(report),path.stem,str(out)],env=env,check=True)
        v=read(out);need(v['Orders']==0 and v['OriginalPoliciesReplayed']==0 and v['RegistrySha256']==sha(extended),'FROZEN_RESULT_BINDING')
        results.append({k:x for k,x in v.items() if k!='Changes'});path.unlink();gc.collect()
    write(OUT/'summary.json',dict(Stress=stress,Books=len(results),Results=results,Recovered=sum(x['RecoveredEquityPoints'] for x in results),
        UnknownAfter=sum(x['UnknownAfter'] for x in results),ReusedOfficialRequests=2310,SourceBrokerRequests=0,
        OriginalPoliciesReplayed=0,RegistrySha256=sha(extended),Orders=0,CloudActivated=False))
if __name__=='__main__':
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--work',type=Path);a.add_argument('--stress',type=int,choices=range(3));v=a.parse_args();check()
    if v.stage=='evaluate':evaluate(v.work,v.stress)
