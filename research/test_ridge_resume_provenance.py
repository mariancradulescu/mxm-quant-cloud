import tempfile,unittest
from pathlib import Path
from .owner_ridge_checkpoint_resume import validate_state,check
from .merge_eur_scenarios import read
class RidgeResumeProvenance(unittest.TestCase):
 def test_each_binding_and_original_revision_rejected(self):
    p=check();receipt=dict(SourceSha256='a'*64,ProtocolSha256='b'*64)
    chosen={'resume.json':{'Sha256':'c'*64},'book.json':{'Sha256':'d'*64}}
    state=dict(Version='FACTORIAL_REPLAY_V1',Through=p['PhaseThrough'],LastClock=p['PhaseThrough']-1,
        Binding=dict(RunnerRevision=p['PreviousRevision'],Source=receipt['SourceSha256'],Protocol=receipt['ProtocolSha256']),
        Files={'book.json':'d'*64})
    with tempfile.TemporaryDirectory() as d:
        path=Path(d)/'audit.json';validate_state(p,state,receipt,chosen,path)
        self.assertTrue(all(read(path)['Checks'].values()))
        state['Binding']['RunnerRevision']=p['SupersededRevision']
        with self.assertRaisesRegex(Exception,'RIDGE_RESUME_STATE_BINDING_RUNNERREVISION'):validate_state(p,state,receipt,chosen,path)
        self.assertFalse(read(path)['Checks']['RunnerRevision'])
        state['Binding']['RunnerRevision']=p['PreviousRevision'];state['Files']['book.json']='e'*64
        with self.assertRaisesRegex(Exception,'RIDGE_RESUME_STATE_BINDING_FILEHASHES'):validate_state(p,state,receipt,chosen,path)
