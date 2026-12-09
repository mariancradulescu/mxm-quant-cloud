import copy,unittest
from pathlib import Path
from .owner_oauth_claim_protection import (require_claim_protection,prove_protection,RULESET_ID,
    RULESET_NAME,RULESET_PATH,CLAIM_PREFIX,REPO,APPROVED_UPDATED_AT)
from .owner_openapi_pair_preflight import SafeError
from .openapi_pair_transaction import PairFailure

def protected_ruleset():
    return dict(id=RULESET_ID,name=RULESET_NAME,target="tag",source_type="Repository",source=REPO,
        enforcement="active",conditions={"ref_name":{"include":[CLAIM_PREFIX+"*"],"exclude":[]}},
        updated_at=APPROVED_UPDATED_AT,
        rules=[{"type":kind} for kind in ("deletion","non_fast_forward","update")],
        bypass_actors=[],current_user_can_bypass="never")

class ClaimProtectionTests(unittest.TestCase):
    def test_exact_server_policy_accepted(self):
        row=protected_ruleset()
        self.assertEqual(require_claim_protection("dummy",lambda path,token:row),row)
    def test_disabled_wrong_identity_or_bypass_rejected(self):
        for field,value in (("enforcement","disabled"),("id",1),("target","branch"),
            ("source","another/repository"),("bypass_actors",[{"actor_id":1}]),
            ("current_user_can_bypass","always"),("current_user_can_bypass",None)):
            row=protected_ruleset();row[field]=value
            with self.subTest(field=field,value=value),self.assertRaises(PairFailure):
                require_claim_protection("dummy",lambda path,token:row)
    def test_broad_partial_or_excluded_targets_rejected(self):
        for includes,excludes in ((["~ALL"],[]),([CLAIM_PREFIX+"*"],[CLAIM_PREFIX+"g-1"]),
            ([CLAIM_PREFIX+"synthetic-*"],[])):
            row=protected_ruleset();row["conditions"]["ref_name"]={"include":includes,"exclude":excludes}
            with self.subTest(includes=includes),self.assertRaises(PairFailure):
                require_claim_protection("dummy",lambda path,token:row)
    def test_documented_hidden_bypass_is_bound_to_exact_admin_revision(self):
        row=protected_ruleset();row.pop("bypass_actors");row.pop("current_user_can_bypass")
        self.assertEqual(require_claim_protection("dummy",lambda path,token:row),row)
        row["updated_at"]="2026-12-09T03:54:41.354Z"
        with self.assertRaises(PairFailure):require_claim_protection("dummy",lambda path,token:row)
        row.pop("updated_at")
        with self.assertRaises(PairFailure):require_claim_protection("dummy",lambda path,token:row)
    def test_creation_restriction_or_missing_deletion_rejected(self):
        for rules in (("update","creation","non_fast_forward"),("update","non_fast_forward"),
            ("update","update","deletion"),("update","deletion","non_fast_forward","creation")):
            row=protected_ruleset();row["rules"]=[{"type":kind} for kind in rules]
            with self.subTest(rules=rules),self.assertRaises(PairFailure):
                require_claim_protection("dummy",lambda path,token:row)
    def test_app_id_has_no_remaining_secret_expression(self):
        files=list(Path(".github/workflows").glob("*.yml"))
        self.assertTrue(files)
        for path in files:
            self.assertNotIn("secrets.R3_GITHUB_OAUTH_WRITER_APP_ID",path.read_text(),str(path))

class LiveProofControlTests(unittest.TestCase):
    def setUp(self):
        self.row=protected_ruleset();self.ref=None;self.calls=[];self.allow=None;self.status=422
        self.sha="a"*40;self.before="b"*40
    def api(self,path,token,method="GET",body=None):
        self.calls.append((path,method,body))
        if path==RULESET_PATH:return copy.deepcopy(self.row)
        if method=="POST":
            self.ref=dict(ref=body["ref"],object=dict(type="commit",sha=body["sha"]))
            return copy.deepcopy(self.ref)
        if method=="GET":
            if self.ref is None:raise SafeError("GITHUB_API_HTTP_404")
            return copy.deepcopy(self.ref)
        if self.allow==method:
            if method=="PATCH":self.ref["object"]["sha"]=body["sha"]
            else:self.ref=None
            return {}
        raise SafeError("GITHUB_API_HTTP_"+str(self.status))
    def test_create_allowed_mutations_denied_and_ref_unchanged(self):
        result=prove_protection("123",self.sha,self.before,"dummy",self.api)
        self.assertTrue(result["InitialCreationAllowed"] and result["ReferenceUnchanged"])
        self.assertEqual(self.ref["object"]["sha"],self.sha)
        self.assertEqual([m for _,m,_ in self.calls if m!="GET"],["POST","PATCH","DELETE"])
    def test_broken_policy_blocks_before_creation(self):
        self.row["enforcement"]="disabled"
        with self.assertRaises(PairFailure):prove_protection("123",self.sha,self.before,"dummy",self.api)
        self.assertFalse(any(m!="GET" for _,m,_ in self.calls))
    def test_same_proof_with_nonadmin_policy_fields(self):
        self.row.pop("bypass_actors");self.row.pop("current_user_can_bypass")
        result=prove_protection("123",self.sha,self.before,"dummy",self.api)
        self.assertFalse(result["BypassActorsVisible"])
        self.assertEqual(result["CallerBypassStatus"],"NOT_RETURNED")
        self.assertTrue(result["NoBypassInApprovedAdministrativeReadback"])
    def test_existing_proof_never_repeated(self):
        prove_protection("123",self.sha,self.before,"dummy",self.api);self.calls=[]
        with self.assertRaises(PairFailure):prove_protection("123",self.sha,self.before,"dummy",self.api)
        self.assertFalse(any(m!="GET" for _,m,_ in self.calls))
    def test_allowed_update_or_delete_fails_proof(self):
        for method in ("PATCH","DELETE"):
            self.setUp();self.allow=method
            with self.subTest(method=method),self.assertRaises(PairFailure):
                prove_protection("123",self.sha,self.before,"dummy",self.api)
    def test_unrelated_permission_or_transport_error_is_not_policy_proof(self):
        for status in (401,404,429,500):
            self.setUp();self.status=status
            with self.subTest(status=status),self.assertRaises(PairFailure):
                prove_protection("123",self.sha,self.before,"dummy",self.api)

if __name__=="__main__":unittest.main()
