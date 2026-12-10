"""Use the existing funded common-book fork on exact authenticated history.
New continuous pilot/branch observation, not the old fitted economic comparison.
"""
import argparse,hashlib,json,os,shutil,subprocess
from decimal import Decimal
from pathlib import Path
from . import funded_history_economic_development as source
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody_new import derive_recipient
from .custody import seal_new
from .bounded_exact_json import write
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/common-book-remaining-population-20261210.json")
OUT=Path("evidence/common-book-remaining-population")
SEALED=Path("common-book-remaining-population-sealed")
PINS={"OriginalSource":[14681352119,44824462289,"5f6b232d2e8b892da3e9488399f65c72fe1bb2ff8c908dfff3e9f2661d81dec8"],
    "OriginalPublic":[14681397091,44824462289,"06c0181ba732c8fcf70ffe554d532522daa2e5af6e83336baad665028aeae5ed"],
    "OriginalRecovery":[14709905618,44910122403,"de2b998117180e9e364be5d9e7d81851449db4ab0a8dc8dee3e94244fa885f64"]}

def check():
    p=json.loads(REG.read_text())
    need(p["Study"]=="OWNER_COMMON_BOOK_REMAINING_POPULATION_1" and all(p[k]==v for k,v in PINS.items()) and
        p["InitialCommonCapitalEur"]==300 and p["CapitalResets"]==0 and p["MaximumAlternativeBranchesPerOffer"]==64 and
        p["ResourceRefusalExcludesWholeOffer"] and p["Scenarios"]==["CENTRAL","ADVERSE"] and
        p["Orders"]==p["BrokerRequests"]==0 and not p["CloudActivated"] and not p["CurrentDecisionAuthorityTransferQualified"],
        "COMMON_REMAINING_POPULATION_REGISTRATION")
    return p

def prepare(work):
    p=check()
    need(os.environ.get("GITHUB_EVENT_NAME")=="push" and os.environ.get("GITHUB_REF")=="refs/heads/main" and
        os.environ.get("GITHUB_ACTOR")=="mariancradulescu" and os.environ.get("GITHUB_ACTOR_ID")=="322088485" and
        os.environ.get("GITHUB_RUN_ATTEMPT")=="1","COMMON_REMAINING_OWNER_SCOPE")
    prepare_source(work,p)

def prepare_source(work,p):
    need(p==check(),"COMMON_REMAINING_SOURCE_REGISTRATION");work.mkdir(mode=0o700,parents=True,exist_ok=False)
    for k,dest in (("OriginalSource",source.CIPHER_DIR),("OriginalPublic",source.PUBLIC_DIR),("OriginalRecovery",source.RECOVERY_DIR)):
        verified_download(*PINS[k],dest)
    original,manifest,selected=source.verify_recovery_binding((source.PUBLIC_DIR/"source.json").read_bytes(),
        (source.RECOVERY_DIR/"recovery-receipt.json").read_bytes(),(source.RECOVERY_DIR/"coverage-manifest.json").read_bytes(),
        (source.RECOVERY_DIR/"gap-requests.json").read_bytes())
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    public,fingerprint=derive_recipient(key);(work/"recipient.pem").write_bytes(public)
    input_sha=source.materialize_replay(original,manifest,selected,key,work/"source.json")
    write(work/"provenance.json",dict(Study=p["Study"],Sources=PINS,InputSha256=input_sha,SelectedMarkets=selected,
        SourceStart=source.FUNDED_HISTORY.start,SourceEnd=source.FUNDED_HISTORY.end,RecipientFingerprint=fingerprint,
        SourceReceiptSha256=source.SOURCE_RECEIPT_SHA256,RecoveryManifestSha256=source.MANIFEST_SHA256,
        BrokerRequests=0,Orders=0,CloudActivated=False))
    for folder in (source.CIPHER_DIR,source.PUBLIC_DIR,source.RECOVERY_DIR):shutil.rmtree(folder)

def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_OAUTH_PAIR_V1","R3_CTRADER_CLI_PASSWORD")),"COMMON_REMAINING_CREDENTIAL_FREE_EVALUATION")
    provenance=json.loads((work/"provenance.json").read_text())
    need(sha(work/"source.json")==provenance["InputSha256"],"COMMON_REMAINING_INPUT_HASH")
    output=work/"population.json"
    with (work/"private-evaluation.log").open("w") as logs:
        done=subprocess.run(["dotnet",str(source.EVALUATOR.resolve()),"--common-book-remaining-population",
            str(work/"source.json"),str(output)],stdout=logs,stderr=subprocess.STDOUT,check=False,timeout=19500)
    need(done.returncode==0 and output.exists(),"COMMON_REMAINING_NATIVE_EVALUATION_FAILED")
    with output.open() as f:raw=json.load(f,parse_float=Decimal)
    need(raw["SourceRun"]==source.ORIGINAL_RUN and raw["InputSha256"]==provenance["InputSha256"] and
        raw["ResearchMechanism"]=="COMMON_BOOK_REMAINING_BRANCH_POPULATION_NOT_ORIGINAL_REPLAY" and
        raw["CostEvidence"]=="CONDITIONAL_COST_MODEL_FIXED_ORIGINAL_BROKER_SNAPSHOT","COMMON_REMAINING_NATIVE_SOURCE_BINDING")
    result=raw["Result"]
    need(result is not None and result["Study"]==p["Study"] and result["NewContinuousObservationBooksExecuted"]==2 and
        result["Orders"]==result["BrokerRequests"]==0 and not result["CloudActivated"],"COMMON_REMAINING_NATIVE_RESULT_SCOPE")
    summaries=[]
    for key in ("Central","Adverse"):
        s=result[key]
        need(s["InitialCommonCapitalEur"]==300 and s["CapitalResets"]==0 and s["MaximumAlternativesOperationalLimit"]==64 and
            len(s["Observations"])==s["HeldOfferAppearances"] and sum(s["StatusCounts"].values())==s["HeldOfferAppearances"] and
            set(s["SeedCheckpointsByIdentity"])=={r["InitialBookIdentity"] for r in s["Observations"]} and
            s["ConservedSeedCheckpoints"]==len(s["SeedCheckpointsByIdentity"]) and s["ResearchSeedsSealedOnly"] and
            not s["CurrentDecisionAuthorityTransferQualified"],"COMMON_REMAINING_POPULATION_RECONCILIATION")
        summaries.append({k:s[k] for k in ("CostScenario","InitialCommonCapitalEur","CapitalResets","ObservationClocks",
            "HeldOfferAppearances","StatusCounts","SettledBatches","SettledAlternativeBranches","MaximumAlternativesOperationalLimit",
            "ConservedSeedCheckpoints","ResearchSeedsSealedOnly","RejectedAlternativesAreNotInferior",
            "BranchCashIsNotAdditivePortfolioProfit","CurrentDecisionAuthorityTransferQualified")})
    OUT.mkdir(parents=True,exist_ok=False);SEALED.mkdir(exist_ok=False)
    cipher=seal_new(output.read_bytes(),(work/"recipient.pem").read_bytes(),os.environ["GITHUB_RUN_ID"])
    (SEALED/"population.sealed").write_bytes(cipher)
    write(OUT/"summary.json",dict(Study=p["Study"],Run=os.environ["GITHUB_RUN_ID"],Revision=os.environ["GITHUB_SHA"],
        Provenance=provenance,Scenarios=summaries,RawPopulationSha256=sha(output),SealedPopulationSha256=hashlib.sha256(cipher).hexdigest(),
        ExactOriginalPolicyBooksReplayed=0,NewContinuousObservationBooksExecuted=2,ExistingControlFamilyReused=True,
        OriginalPredictorsRefitted=0,CurrentDecisionAuthorityTransferQualified=False,CommonPortfolioAdvantageCertified=False,
        ContinuousDrawdownCertified=False,IndependentConfirmation=False,Orders=0,BrokerRequests=0,CloudActivated=False))
    (OUT/"registration.json").write_bytes(REG.read_bytes())
    print("COMMON_BOOK_REMAINING_POPULATION_COMPLETE",json.dumps(summaries,default=str),flush=True)

def main():
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check()
    else:globals()[v.stage](v.work)
if __name__=="__main__":main()
