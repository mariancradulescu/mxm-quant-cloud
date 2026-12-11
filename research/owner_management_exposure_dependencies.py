"""Read the actual twelve conserved common-book branches; never replay or relabel them.
Join exposure intervals with the already accepted original-day quote/path diagnostic.
Temporal overlap is reported as a recovery dependency, not a certified causal replay.
"""
import argparse,hashlib,json,os,subprocess,tempfile,shutil
from decimal import Decimal
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .bounded_exact_json import write
from .verified_research_cache import sha
from .owner_remaining_worker import journal_blob
from . import owner_remaining_incremental as host
from . import owner_terminal_ciphertext_custody as remote
from .owner_earlier_lifecycle_digest_recovery import verified_download
from .custody import unseal_new
from .owner_remaining_state_readback import document,book
REG=Path("ops/management-exposure-dependencies-20261211.json")
OUT=Path("evidence/management-exposure-dependencies")
STUDY="OWNER_MANAGEMENT_EXPOSURE_DEPENDENCIES_1"
def check():
    p=read(REG)
    need(p==dict(Study=STUDY,CompletedJournalBlob="e074feaf0fa780b5809eb8f13af0c940b397c0ac",
        NativeSourceRevision="67d2b4ceee2d0d8861c7964b42275a17bf5d2d92",
        SourceSha256="6850a4dc2f41db29430a9e404422a5277100f78b330e6161dab3c057bd6e0616",
        ConservedDomains=12,RestoredStates=14,GapArtifact=[16489984415,48722443638,
        "09bfaab62a1d989b7092506771243e3de6deae9443aa589512b86fee40eb705d"],
        NativeStatesRecomputed=0,SourceMarketFileRestored=False,HistoricalFundingChargesCertified=False,
        SourceBrokerRequests=0,Orders=0,CloudActivated=False,ManagementQualified=False),"MANAGEMENT_EXPOSURE_SCOPE")
    recovery=read(Path("ops/management-exposure-dependencies-recovery-20261211.json"))
    need(recovery==dict(Study="OWNER_MANAGEMENT_EXPOSURE_DEPENDENCIES_RECOVERY_1",RecoveryOf=48875782793,
        FailedJob=150304190597,Cause="GITHUB_DRAFT_RELEASE_READ_HTTP_403",SourceJournalBlob=p["CompletedJournalBlob"],
        CipherFetchAndKeyRestoreSeparated=True,NativeStatesRecomputed=0,SourceBrokerRequests=0,Orders=0,CloudActivated=False),
        "MANAGEMENT_EXPOSURE_RECOVERY_BINDING")
    return p
def fetch(work):
    p=check();host.authority()
    need(not os.environ.get("R3_CUSTODY_PRIVATE_KEY_PEM"),"MANAGEMENT_EXPOSURE_CIPHER_FETCH_NO_KEY")
    need(not work.exists(),"MANAGEMENT_EXPOSURE_FRESH_PRIVATE_ROOT");work.mkdir(mode=0o700)
    spec=read(Path("ops/common-book-remaining-conserved-readback-20261210.json"));journal=journal_blob(spec)
    need(journal["NativeCodeRevision"]==p["NativeSourceRevision"] and journal["InputSha256"]==p["SourceSha256"] and
        spec["ReadbackJournal"]["GitBlobSha"]==p["CompletedJournalBlob"],"MANAGEMENT_EXPOSURE_JOURNAL")
    by={x["Path"]:x for x in journal["Files"]};hashes={x["RawSha256"]:x for x in journal["Files"]}
    wanted=set(journal["BranchHeads"].values())
    for name in tuple(wanted):wanted.add(hashes[by[name]["SeedSha256"]]["Path"])
    need(len(wanted)==p["RestoredStates"] and len(journal["BranchHeads"])==p["ConservedDomains"],"MANAGEMENT_EXPOSURE_SUBSET")
    proof=[]
    for name in sorted(wanted):
        row=by[name];need(host.SAFE.fullmatch(name) is not None,"MANAGEMENT_EXPOSURE_STATE_PATH")
        where=row["Custody"];r=remote.api(f"releases/{where['ReleaseId']}")
        need(r["draft"] and r["published_at"] is None and r["tag_name"]==where["Tag"],"MANAGEMENT_EXPOSURE_DRAFT")
        a=remote.api(f"releases/assets/{where['AssetId']}")
        need(a["name"]==row["SealedName"] and a["size"]==row["Bytes"] and
            a["digest"]=="sha256:"+row["SealedSha256"],"MANAGEMENT_EXPOSURE_REMOTE_ID")
        cipher=work/(name+".sealed")
        with cipher.open("xb") as f:remote.gh(["api","-H","Accept: application/octet-stream",
            f"repos/{remote.REPO}/releases/assets/{a['id']}"],f)
        need(cipher.stat().st_size==row["Bytes"] and sha(cipher)==row["SealedSha256"],"MANAGEMENT_EXPOSURE_CIPHER")
        proof.append(dict(Path=name,RawSha256=row["RawSha256"],CipherSha256=row["SealedSha256"],CipherBytes=row["Bytes"],Custody=where))
    verified_download(*p["GapArtifact"],work/"gap-public")
    write(work/"journal.json",journal);write(work/"restoration.json",proof)
    write(work/"fetch-binding.json",dict(Study=STUDY,Run=os.environ["GITHUB_RUN_ID"],RegistrationSha256=sha(REG),
        JournalSha256=sha(work/"journal.json"),RestorationSha256=sha(work/"restoration.json"),SourceJournalBlob=p["CompletedJournalBlob"]))
def restore(work):
    p=check();host.authority()
    need(not os.environ.get("GH_TOKEN"),"MANAGEMENT_EXPOSURE_KEY_RESTORE_NO_WRITER_TOKEN")
    work.chmod(0o700)
    binding=read(work/"fetch-binding.json")
    need(binding["RegistrationSha256"]==sha(REG) and binding["Run"]==os.environ["GITHUB_RUN_ID"] and
        binding["JournalSha256"]==sha(work/"journal.json") and binding["RestorationSha256"]==sha(work/"restoration.json") and
        binding["SourceJournalBlob"]==p["CompletedJournalBlob"],"MANAGEMENT_EXPOSURE_FETCH_BINDING")
    journal=read(work/"journal.json");proof=read(work/"restoration.json");by={x["Path"]:x for x in journal["Files"]}
    for r in proof:
        name=r["Path"];row=by[name];cipher=work/(name+".sealed")
        need(host.SAFE.fullmatch(name) is not None and cipher.stat().st_size==row["Bytes"] and
            sha(cipher)==row["SealedSha256"]==r["CipherSha256"],"MANAGEMENT_EXPOSURE_FETCHED_CIPHER")
        raw=host.unpacked(unseal_new(cipher.read_bytes(),os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode(),str(row["ContextRun"])),
            row["PlainZipSha256"],row["RawSha256"])
        value=json.loads(raw,parse_float=Decimal)
        need(value["Study"]==host.STUDY and value["InputSha256"]==p["SourceSha256"] and
            all(value[k]==v for k,v in journal["SourceBinding"].items()) and
            value["Stage"]==row["Stage"] and value["CostScenario"]==row["CostScenario"] and
            value["SeedSha256"]==row["SeedSha256"] and value["PreviousSha256"]==row["PreviousSha256"] and
            value["Result"]["Complete"]==row["Complete"] and value["Orders"]==value["BrokerRequests"]==0 and
            not value["CloudActivated"],"MANAGEMENT_EXPOSURE_NATIVE_HEADER")
        (work/name).write_bytes(raw);r["RawBytes"]=len(raw);cipher.unlink()
    write(work/"restoration.json",proof)
def active(interval,at):
    return interval["OpenAt"]<at<=interval["CloseAt"]
def evaluate(work):
    p=check()
    need(not any(os.environ.get(k) for k in ("GH_TOKEN","R3_CUSTODY_PRIVATE_KEY_PEM","R3_CTRADER_ACCESS_TOKEN",
        "R3_CTRADER_REFRESH_TOKEN","R3_CTRADER_CLI_PASSWORD")),"MANAGEMENT_EXPOSURE_CREDENTIAL_FREE")
    journal=read(work/"journal.json");proof=read(work/"restoration.json");by={x["Path"]:x for x in journal["Files"]}
    hashes={x["RawSha256"]:x for x in journal["Files"]}
    expected=read(Path("evidence/remaining-incremental/48656552289/native-state-readback.json"))
    accepted={(x["Cost"],x["OfferIndex"]):x for x in expected["Domains"]}
    for r in proof:need(sha(work/r["Path"])==r["RawSha256"],"MANAGEMENT_EXPOSURE_RESTORED_SHA")
    gap=read(work/"gap-public"/"summary.json");gaps=read(work/"gap-public"/"gap-clocks.json")
    need(gap["Study"]=="OWNER_MANAGEMENT_ORIGINAL_DAY_GAP_ATTRIBUTION_1" and gap["GapClockRows"]==len(gaps)==66 and
        gap["OriginalHourMarkParity"] and gap["SourceBrokerRequests"]==0,"MANAGEMENT_EXPOSURE_ACCEPTED_GAPS")
    domains=[];needs=set();total_temporal=0
    for name in journal["BranchHeads"].values():
        meta=by[name];native=read(work/name)["Result"]
        seed=read(work/hashes[meta["SeedSha256"]]["Path"])["Result"]
        offer=seed["Offers"][meta["OfferIndex"]];engine,ledger=book(seed["Seeds"][offer["InitialBookIdentity"]])
        ref=accepted[meta["CostScenario"],meta["OfferIndex"]]
        need(meta["RawSha256"]==ref["NativeStateSha256"] and native["InitialBookIdentity"]==ref["InitialBookIdentity"] and
            native["Status"]==ref["NativeStatus"] and native["Offer"]["At"]==ref["DecisionAt"] and
            ledger["InitialCashEur"]==300 and len(ledger["Positions"])==ref["InitialHeld"],"MANAGEMENT_EXPOSURE_OLD_DOMAIN")
        alternatives=[]
        for chunk in native["Chunks"]:
            for residual,text in zip(chunk["Volumes"],chunk["Checkpoints"] or []):
                end,endledger=book(text);at=native["Offer"]["At"]
                intervals=[dict(PositionId=t["PositionId"],Symbol=t["Symbol"],OpenAt=t["OpenAt"],CloseAt=t["CloseAt"],
                    CrossedUnknownHistory=t["CrossedUnknownHistory"]) for t in end["Trips"] if t["CloseAt"]>at]
                intervals.extend(dict(PositionId=t["Id"],Symbol=t["Symbol"],OpenAt=t["EntryAt"],CloseAt=end["LastAt"],
                    CrossedUnknownHistory=None) for t in endledger["Positions"])
                witnesses=[]
                for g in gaps:
                    if not(at<g["At"]<=end["LastAt"]):continue
                    held=[i for i in intervals if active(i,g["At"])]
                    direct=[i for i in held if i["Symbol"]==g["Market"]]
                    globalfx=g["Market"]=="EURUSD" and g["Status"]=="CURRENT_QUOTE_UNAVAILABLE" and bool(held)
                    affected=held if globalfx else direct
                    if not affected:continue
                    total_temporal+=1
                    category="GLOBAL_EURUSD_FRAME_DEPENDENCY" if globalfx else "DIRECT_EXPOSED_MARKET_PATH"
                    for i in affected:
                        witnesses.append(dict(At=g["At"],Symbol=i["Symbol"],Position=hashlib.sha256(i["PositionId"].encode()).hexdigest(),
                            Dependency=category,SourceMarket=g["Market"],Reasons=g["Reasons"],
                            TripMarkedCrossedUnknown=i["CrossedUnknownHistory"]))
                        needs.add((category,g["Market"],g["At"]))
                alternatives.append(dict(ResidualUnits=residual,EndpointAt=end["LastAt"],InitialUnits=native["Units"],
                    GapWitnessSticky=chunk["Gap"],RiskWitnessSticky=chunk["Risk"],NativeFailure=chunk["Failure"],
                    NewGapExposureCounter=end["GapExposures"]-engine["GapExposures"],
                    NewSourceUnknownClocks=end["SourceUnknownClocks"]-engine["SourceUnknownClocks"],
                    HeldAtEndpoint=len(endledger["Positions"]),TripsAfterDecision=len(end["Trips"])-native["OldTrips"],
                    TemporalSourceDependencies=witnesses,
                    FinancingUnknownPlans=sum(x.get("FinancingUnknown",False) for x in end["Plans"].values())))
        domains.append(dict(Cost=meta["CostScenario"],OfferIndex=meta["OfferIndex"],DecisionAt=ref["DecisionAt"],
            ManagedSymbol=native["Offer"]["Symbol"],InitialCashEur=ledger["CashEur"],InitialHeld=len(ledger["Positions"]),
            InitialPending=len(ledger["Pending"]),InitialHistoryEvidenceIncomplete=ledger["HistoryEvidenceIncomplete"],
            NativeStateSha256=meta["RawSha256"],NativeStatus=native["Status"],Alternatives=alternatives))
    OUT.mkdir(parents=True,exist_ok=False)
    write(OUT/"source-needs.json",[dict(Dependency=c,Market=m,At=t,AlreadyOriginalQuoteResponseComplete=True,
        IdenticalOriginalRecollectionJustified=False,AlternativeOfficialAuthorityRequired=c=="GLOBAL_EURUSD_FRAME_DEPENDENCY")
        for c,m,t in sorted(needs)])
    write(OUT/"domains.json",domains);write(OUT/"restoration.json",proof)
    write(OUT/"summary.json",dict(Study=STUDY,CompletedJournalBlob=p["CompletedJournalBlob"],SourceSha256=p["SourceSha256"],
        NativeSourceRevision=p["NativeSourceRevision"],Domains=len(domains),RestoredStates=len(proof),
        UniqueSourceDependencies=len(needs),TemporalAlternativeClockOverlaps=total_temporal,
        ExposureAttributionScope="EXACT_CONSERVED_INTERVALS_JOIN_ACCEPTED_GAP_CLOCKS_NOT_FULL_NATIVE_CAUSAL_REPLAY",
        NativeStatesRecomputed=0,SourceMarketFileRestored=False,StickyUnknownWitnessesCleared=False,NewManagementLabels=0,
        HistoricalFundingChargesCertified=False,SourceBrokerRequests=0,Orders=0,CloudActivated=False,ManagementQualified=False,
        RecoveryOf=48875782793,CipherFetchAndKeyRestoreSeparated=True,IndependentConfirmation=False))
def literal():
    i=dict(OpenAt=100,CloseAt=200)
    need(not active(i,100) and active(i,101) and active(i,200) and not active(i,201),"MANAGEMENT_EXPOSURE_CLOCK_BOUNDARY")
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","fetch","restore","evaluate"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":check();literal()
    elif v.stage=="fetch":fetch(v.work)
    elif v.stage=="restore":restore(v.work)
    else:evaluate(v.work)
