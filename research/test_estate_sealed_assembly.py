"""Synthetic sealed-archive integration: no broker data, no production keys."""
import hashlib,json,os,struct,tempfile,unittest,zipfile
from pathlib import Path
from unittest.mock import patch
from cryptography.hazmat.primitives import serialization
from cryptography.hazmat.primitives.asymmetric import rsa
from . import owner_estate_staged_recovery as staged
from . import owner_earlier_lifecycle_digest_recovery as downloader
from . import owner_estate_monetary_competition as original
from . import owner_estate_recovery as estate
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha,seal_files

class SealedAssembly(unittest.TestCase):
 @classmethod
 def setUpClass(cls):
  key=rsa.generate_private_key(public_exponent=65537,key_size=2048)
  cls.private=key.private_bytes(serialization.Encoding.PEM,serialization.PrivateFormat.PKCS8,serialization.NoEncryption())
  cls.public=key.public_key().public_bytes(serialization.Encoding.PEM,serialization.PublicFormat.SubjectPublicKeyInfo)
  cls.origin_run=1234567
 def setUp(self):
  self.tmp=tempfile.TemporaryDirectory();self.addCleanup(self.tmp.cleanup);self.root=Path(self.tmp.name)
  self.archives={};self.pins={};self.registry=self.root/'registry';self.registry.write_text('synthetic')
  self.env=patch.dict(os.environ,{'GITHUB_REPOSITORY':'synthetic/repo','GITHUB_RUN_ID':'999999','GITHUB_SHA':'0'*40,
   'R3_CUSTODY_PRIVATE_KEY_PEM':self.private.decode()});self.env.start();self.addCleanup(self.env.stop)
 def archive(self,folder,aid,name,run=None):
  target=self.root/f'{aid}.zip'
  with zipfile.ZipFile(target,'w') as z:
   for f in sorted(folder.rglob('*')):
    if f.is_file():z.write(f,f.relative_to(folder).as_posix())
  self.archives[aid]=target
  return dict(Id=aid,Name=name,RunId=self.origin_run if run is None else run,Sha256=sha(target))
 def inventory(self,*args,**kwargs):
  rows=[dict(id=a['Id'],name=a['Name'],workflow_run=dict(id=a['RunId']),expired=False,digest='sha256:'+a['Sha256'])
   for items in self.pins.values() for a in items.values()]
  return json.dumps([dict(artifacts=rows)]).encode()
 def download(self,args,stdout,stderr,check,timeout):
  self.assertEqual(args[:6],['gh','api','--hostname','github.com','--method','GET'])
  self.assertEqual(stderr,downloader.subprocess.PIPE);self.assertFalse(check);self.assertGreater(timeout,0)
  if '/runs/' in args[-1]:
   self.assertEqual(stdout,downloader.subprocess.PIPE)
   return downloader.subprocess.CompletedProcess(args,0,self.inventory(),b'')
  aid=int(args[-1].split('/')[-2]);stdout.write(self.archives[aid].read_bytes())
  return downloader.subprocess.CompletedProcess(args,0,None,b'')
 def fixture(self,part,idx,with_protection=None,declared_role=None):
  folder=self.root/('input-'+part);folder.mkdir();root=folder/'estate';root.mkdir();tape=folder/'verified-protection';tape.mkdir()
  name='SYNTHETIC_'+part if part!='legacy' else 'SYNTHETIC_base'
  rows=[dict(OpenAt=0,CloseAt=300000,Open=1,High=2,Low=1,Close=2,TickVolume=1)]
  estate.save_series(root,name,'M5',rows,'synthetic-'+part)
  markets=[] if part=='legacy' else [dict(Market=dict(Name=name,AdditionalTimeframes=None))]
  tapes=[] if part=='legacy' else [dict(Name=name,Quotes=[],FundingQuotes=[])]
  header=dict(Routes={},SourceAcquiredAt=idx,Markets=[],Tapes=[])
  payload=dict(Role=declared_role or part,OriginalRegistrationSha256=sha(original.REGISTRATION),Header=header,
   Markets=markets,Tapes=tapes,Proof=dict(Archives=[]) if part=='legacy' else [])
  write(folder/'source.json',payload)
  if with_protection if with_protection is not None else part!='legacy':
   (tape/'synthetic-bid-eer1.ticks').write_bytes(struct.pack('<qq',idx,100000))
   (tape/'synthetic-bid-eer1.coverage').write_bytes(struct.pack('<qq',idx,idx+1))
  sealed=folder/'sealed';files=[(folder/'source.json','source.json')]+[(f,'estate/'+f.name) for f in root.iterdir()]+[(f,'verified-protection/'+f.name) for f in tape.iterdir()]
  manifest=seal_files(files,sealed,self.public,str(self.origin_run),staged.check()['Study'],sha(folder/'source.json'))
  pub=folder/'public';pub.mkdir();write(pub/'receipt.json',dict(Role=part,SourceSha256=sha(folder/'source.json'),Series=1,
   OriginalRegistrationSha256=sha(original.REGISTRATION),Orders=0,SourceBrokerRequests=0,CloudActivated=False))
  self.pins[part]={k:self.archive(d,100+idx*2+i,f'estate-fragment-{part}-{k}-attempt1') for i,(k,d) in enumerate((('sealed',sealed),('public',pub)))}
  return manifest
 def restore(self,part):
  with patch.object(downloader.subprocess,'run',side_effect=self.download):
   folder=self.root/('restored-'+part);manifest=staged.restore_artifact(self.pins[part]['sealed'],folder)
   return folder,manifest
 def test_legacy_empty_directory_not_in_archive(self):
  self.fixture('legacy',0);folder,manifest=self.restore('legacy')
  self.assertFalse((folder/'verified-protection').exists())
  self.assertEqual(len(staged.fragment_files('legacy',folder,manifest)[0]),1)
  self.assertEqual(staged.fragment_files('legacy',folder,manifest)[1],[])
 def test_protection_required_and_declared_file_cannot_disappear(self):
  self.fixture('T4',0,False);folder,manifest=self.restore('T4')
  with self.assertRaisesRegex(Exception,'STAGED_REQUIRED_PROTECTION'):staged.fragment_files('T4',folder,manifest)
  self.fixture('T5',1,True);folder,manifest=self.restore('T5')
  _,files=staged.fragment_files('T5',folder,manifest);self.assertEqual(len(files),2)
  files[0].unlink()
  with self.assertRaisesRegex(Exception,'STAGED_FRAGMENT_FILE_RESTORED'):staged.fragment_files('T5',folder,manifest)
 def test_legacy_cannot_claim_unexpected_protection(self):
  self.fixture('legacy',0,True);folder,manifest=self.restore('legacy')
  with self.assertRaisesRegex(Exception,'STAGED_LEGACY_PROTECTION_SCOPE'):staged.fragment_files('legacy',folder,manifest)
 def test_public_manifest_cannot_override_decrypted_inventory(self):
  self.fixture('legacy',0);sealed=self.root/'input-legacy/sealed'
  receipt=read(sealed/'checkpoint-receipt.json');receipt['Study']='OTHER';write(sealed/'checkpoint-receipt.json',receipt)
  self.pins['legacy']['sealed']=self.archive(sealed,100,self.pins['legacy']['sealed']['Name'])
  with self.assertRaisesRegex(Exception,'STAGED_AUTHENTIC_MANIFEST_PARITY'):self.restore('legacy')
 def test_wrong_run_and_archive_digest_rejected(self):
  self.fixture('base',0)
  self.pins['base']['sealed']['RunId']=self.origin_run+1
  with self.assertRaisesRegex(Exception,'STAGED_CHECKPOINT_ORIGIN'):self.restore('base')
  self.pins['base']['sealed']['RunId']=self.origin_run
  self.pins['base']['sealed']['Sha256']='0'*64
  with self.assertRaisesRegex(Exception,'EARLIER_RECOVERY_ARCHIVE_SHA'):self.restore('base')
 def test_complete_ten_role_assembly_and_reusable_source(self):
  for i,part in enumerate(staged.FRAGMENTS):self.fixture(part,i)
  names=sorted('SYNTHETIC_'+p for p in staged.FRAGMENTS if p!='legacy')
  report=self.root/'report';work=self.root/'assembled';output=self.root/'assembled-sealed'
  p=dict(Start=0,SelectionFrom=300000,EvaluationFrom=600000,End=900000,HistoricalUniverse106=names,Universe=names,
   RegistryBundle=str(self.registry),RegistryRows=0)
  def seal(files,destination,*args,**kwargs):return seal_files(files,output,*args,**kwargs)
  with patch.object(staged,'REPORT',report),patch.object(staged,'resume_fragments',return_value=dict(OriginRun=self.origin_run,Fragments=self.pins)),patch.object(original,'check',return_value=p),patch.object(staged,'seal_files',side_effect=seal),patch.object(downloader.subprocess,'run',side_effect=self.download):
   staged.assemble(work,True)
  receipt=read(report/'source-receipt.json');bindings=receipt['Evidence']['Fragments']
  self.assertEqual([b['Role'] for b in bindings],staged.FRAGMENTS)
  self.assertEqual([b['ProtectionFiles'] for b in bindings],[2]*9+[0])
  self.assertEqual([b['Artifact']['RunId'] for b in bindings],[self.origin_run]*10)
  self.assertEqual([b['Artifact'] for b in bindings],[self.pins[x]['sealed'] for x in staged.FRAGMENTS])
  self.assertEqual([b['PublicArtifact'] for b in bindings],[self.pins[x]['public'] for x in staged.FRAGMENTS])
  self.assertEqual(sha(work/'source.json'),receipt['SourceSha256'])
  self.assertEqual(sha(work/'plan.json'),receipt['ProtocolSha256'])
  self.assertEqual(len(read(report/'recovered-estate-manifest.json')),9)
  self.assertEqual(len(read(work/'source.json')['Markets']),9)
  self.assertEqual((work/'verified-protection/synthetic-bid-eer1.ticks').stat().st_size,9*16)
  self.assertTrue(all(not (work/p).exists() for p in staged.FRAGMENTS))
  # Downstream consumers restore the actual produced checkpoint, not mock output.
  sealed=self.archive(output,300,'full-estate-monetary-reusable-source-attempt1',999999)
  public=self.archive(report,301,'full-estate-prepared-public-attempt1',999999)
  self.pins={'prepared':{'sealed':sealed,'public':public}}
  with patch.object(downloader.subprocess,'run',side_effect=self.download):
   restored,binding=staged.restore_source(self.root/'dependent')
  self.assertEqual(binding,receipt);self.assertEqual(sha(restored/'source.json'),receipt['SourceSha256'])
 def test_wrong_role_rejected_after_authenticated_restore(self):
  self.fixture('base',0,declared_role='T4')
  work=self.root/'bad-assembly';work.mkdir()
  with patch.object(staged,'pinned_fragments',return_value=self.pins),patch.object(downloader.subprocess,'run',side_effect=self.download):
   with self.assertRaisesRegex(Exception,'STAGED_FRAGMENT_BINDING'):staged.collect_fragments(work,True)
if __name__=='__main__':unittest.main()
