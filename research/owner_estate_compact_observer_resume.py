"""Authenticate a selected complete phase inside a partially completed archive.
Migrate only storage format and runner revision after verifying every file.
Never treat partial terminal output as a valid phase or rerun completed S2.
"""
import argparse,gzip,hashlib,json,os,shutil
from pathlib import Path
from decimal import Decimal
from .decode import need
from .custody import unseal_new
from .merge_eur_scenarios import read,exact_json
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_earlier_lifecycle_digest_recovery import verified_download
from . import owner_estate_staged_recovery as staged
REG=Path('research/estate_compact_observer_resume_5.json')
def check():
    p=read(REG)
    need(p['Study']=='FULL_ESTATE_COMPACT_OBSERVER_RESUME_5' and p['PreviousRun']==46178741976 and
        [x['Cost'] for x in p['Failures']]==[0,1] and p['CompletedS2']['Id']==15277393184 and
        not p['RecomputeCompletedScenarios'] and not p['EconomicPolicyChanged'] and
        p['Orders']==p['SourceBrokerRequests']==0 and not p['CloudActivated'],'COMPACT_RESUME_REGISTRATION')
    return p
class StreamJson:
    """Read only one top-level array entry at a time. Exact JSON numbers."""
    def __init__(self,stream):
        self.stream=stream;self.buffer='';self.eof=False
        self.decoder=json.JSONDecoder(parse_float=Decimal)
    def fill(self):
        chunk=self.stream.read(1024*1024)
        if not chunk:self.eof=True
        else:self.buffer+=chunk
    def whitespace(self):
        while True:
            self.buffer=self.buffer.lstrip()
            if self.buffer or self.eof:return
            self.fill()
    def peek(self):
        self.whitespace();return self.buffer[:1]
    def consume(self,c):
        need(self.peek()==c,'COMPACT_LEGACY_JSON_DELIMITER')
        self.buffer=self.buffer[1:]
    def value(self):
        self.whitespace()
        while True:
            try:
                v,n=self.decoder.raw_decode(self.buffer)
                if n==len(self.buffer) and not self.eof:self.fill();continue
                if n<len(self.buffer) and self.buffer[n] not in ' \t\r\n,:]}':
                    if self.eof:raise ValueError('COMPACT_LEGACY_JSON_TOKEN')
                    self.fill();continue
                self.buffer=self.buffer[n:];return v
            except json.JSONDecodeError:
                if self.eof:raise
                self.fill()
    def array(self):
        self.consume('[')
        if self.peek()==']':self.consume(']');return
        while True:
            yield self.value()
            if self.peek()==']':self.consume(']');return
            self.consume(',')
def migrate_observer(source,destination):
    fields={};count=0;slots=[];episode_file=destination.with_suffix('.entries.gz')
    with source.open(encoding='utf-8') as f,gzip.open(episode_file,'wt',encoding='utf-8',compresslevel=1) as entries:
        j=StreamJson(f);j.consume('{')
        while True:
            key=j.value();need(isinstance(key,str) and key not in fields and key!='Format','COMPACT_LEGACY_JSON_FIELD');j.consume(':')
            if key=='Episodes':
                for item in j.array():
                    if item is None:slots.append(count)
                    else:need(set(item)=={'Key','Book'} and isinstance(item['Book'],(str,list)),'COMPACT_LEGACY_EPISODE')
                    entries.write(exact_json(item)+'\n');count+=1
                fields['Episodes']=count
            else:fields[key]=j.value()
            if j.peek()=='}':j.consume('}');break
            j.consume(',')
        need(j.peek()=='' and set(fields)=={'ObservedThrough','MaxConcurrent','MaxConcurrentEpisodes','Counts','Labels','Episodes','FreeSlots'} and
             sorted(fields['FreeSlots'])==slots,'COMPACT_LEGACY_SHAPE')
    fields.pop('Episodes');fields.update(Format='MXM_OBSERVER_CHUNKED_V1',EpisodeCount=count)
    with gzip.open(destination,'wb',compresslevel=1) as out,gzip.open(episode_file,'rb') as items:
        out.write((exact_json(fields)+'\n').encode());shutil.copyfileobj(items,out,1024*1024)
    episode_file.unlink()
    return dict(Episodes=count,Active=count-len(slots),Labels=len(fields['Labels']),OriginalBytes=source.stat().st_size,CompactBytes=destination.stat().st_size)
def restore_selected(p,spec,work):
    cipher=work/'prior-cipher';verified_download(spec['Id'],p['PreviousRun'],spec['Sha256'],cipher)
    public=read(cipher/'checkpoint-receipt.json');sealed=(cipher/'manifest.sealed').read_bytes()
    need(hashlib.sha256(sealed).hexdigest()==public['ManifestCipherSha256'],'COMPACT_MANIFEST_CIPHER_SHA')
    key=os.environ['R3_CUSTODY_PRIVATE_KEY_PEM'].encode();run=str(p['PreviousRun'])
    m=json.loads(gzip.decompress(unseal_new(sealed,key,run)))
    need(m=={k:v for k,v in public.items() if k!='ManifestCipherSha256'} and m['RunId']==run and
        m['Study']=='MONETARY_FULL_ESTATE_COMPETITION_1' and m['SourceSha256']==p['SourceSha256'] and
        m['ProtocolSha256']==p['ProtocolSha256'] and m['Orders']==0 and not m['CloudActivated'] and
        len(m['Files'])==m['ExpectedFiles'] and len({x['Path'] for x in m['Files']})==len(m['Files']),'COMPACT_AUTHENTIC_MANIFEST')
    prefix=f"S{spec['Cost']}/checkpoints/{spec['PhaseThrough']}/"
    chosen={x['Path'][len(prefix):]:x for x in m['Files'] if x['Path'].startswith(prefix)}
    need('resume.json' in chosen and len(chosen)==9 and all(Path(n).name==n for n in chosen),'COMPACT_PHASE_INVENTORY')
    root=work/'restored-phase';root.mkdir(mode=0o700)
    def restore(name,dest):
        r=chosen[name];h=hashlib.sha256();offset=0
        with dest.open('xb') as out:
            for part in r['Parts']:
                n=part['File'];need(Path(n).name==n,'COMPACT_SAFE_PART')
                raw=(cipher/n).read_bytes();need(hashlib.sha256(raw).hexdigest()==part['CipherSha256'],'COMPACT_CIPHER_SHA')
                clear=gzip.decompress(unseal_new(raw,key,run))
                need(offset==part['Offset'] and len(clear)==part['Bytes'] and hashlib.sha256(clear).hexdigest()==part['PlainSha256'],'COMPACT_PART_PARITY')
                out.write(clear);h.update(clear);offset+=len(clear)
        need(offset==r['Bytes'] and h.hexdigest()==r['Sha256'],'COMPACT_FILE_SHA')
    restore('resume.json',root/'original-resume.json');state=read(root/'original-resume.json')
    need(state['Version']=='FACTORIAL_REPLAY_V1' and state['Through']==spec['PhaseThrough'] and
        state['LastClock']<state['Through'] and state['Binding']['RunnerRevision']==p['PreviousRevision'] and
        state['Binding']['Protocol']==p['ProtocolSha256'] and state['Binding']['Source']==p['SourceSha256'] and
        set(state['Files'])==set(chosen)-{'resume.json'} and all(chosen[n]['Sha256']==h for n,h in state['Files'].items()),'COMPACT_RESUME_PHASE_BINDING')
    proof=[]
    for name,h in state['Files'].items():
        destination=root/name
        if name.endswith('-observer.json'):
            old=root/(name+'.legacy');restore(name,old)
            measures=migrate_observer(old,destination);old.unlink()
            proof.append(dict(File=name,OriginalSha256=h,NewSha256=sha(destination),**measures))
        else:
            restore(name,destination);need(sha(destination)==h,'COMPACT_UNCHANGED_BOOK')
    shutil.rmtree(cipher)
    # The native restore independently validates the unchanged registry,
    # protection, source, scenario, all clocks and state. Explicit migration
    # authorizes only the storage implementation revision and file digests.
    state['Binding']['RunnerRevision']=os.environ['GITHUB_SHA']
    state['Files']={n:sha(root/n) for n in state['Files']}
    write(root/'resume.json',state)
    report=dict(Study=p['Study'],Cost=spec['Cost'],PriorArtifact=spec['Id'],PriorArchiveSha256=spec['Sha256'],
        AuthenticatedManifestSha256=hashlib.sha256(sealed).hexdigest(),OriginalResumeSha256=chosen['resume.json']['Sha256'],
        MigratedResumeSha256=sha(root/'resume.json'),OriginalRevision=p['PreviousRevision'],NewRevision=os.environ['GITHUB_SHA'],
        Through=state['Through'],LastClock=state['LastClock'],Clocks=state['Clocks'],BookAdvances=state['BookAdvances'],
        CalibrationFits=state['CalibrationFits'],ObserverFiles=proof,Orders=0,CloudActivated=False)
    return root/'resume.json',report
def main():
    a=argparse.ArgumentParser();a.add_argument('stage',choices=['check','evaluate']);a.add_argument('--cost',type=int,choices=[0,1]);a.add_argument('--work',type=Path);args=a.parse_args();p=check()
    if args.stage=='evaluate':
        def continuation(work):
            path,proof=restore_selected(p,p['Failures'][args.cost],work)
            write(staged.REPORT/'compact-resume-receipt.json',proof);print('COMPACT_RESUME_VERIFIED '+exact_json(proof),flush=True)
            return path
        staged.evaluate(args.work,args.cost,continuation=continuation,compact_observer=True)
if __name__=='__main__':main()
