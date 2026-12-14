"""Integrate the accepted twelve-symbol tranche in the existing common store.
No old A-G restore, duplicate provider collection, economics rerun, or runtime input.
"""
import argparse,json,os,tempfile
from pathlib import Path
from . import owner_universe_dated_quote_economics as original
from . import owner_canonical_source_ingest as ingest
from . import owner_canonical_source_store as core
from . import owner_canonical_partition_checkpoint as cp
from .canonical_tick_accessions import CanonicalTickAccessions
from .bounded_exact_json import write
from .merge_eur_scenarios import read
from .verified_research_cache import sha
from .decode import need

REG=Path("ops/common-universe-accessions-20261211.json")
CUSTODY_REG=Path("ops/common-universe-custody-20261211.json")
STUDY="OWNER_COMMON_UNIVERSE_ACCESSIONS_1"
STAGE="UNIVERSE_DATED_20261211"
OUT=Path("evidence/common-universe-accessions")
def check():
    p=read(REG);s=original.config()
    need(p["Study"]==STUDY and p["SourceRun"]==s["SourceRun"] and p["SourceArtifacts"]==s["Artifacts"] and
        p["SourceCounts"]==s["SourceCounts"] and p["CanonicalSchema"]==cp.SCHEMA and
        p["CommonQuoteSemantics"]=="STRICT_FULL_TIMESTAMP_CONFLICT_V2" and
        p["FrozenSourceReadbackSemantics"]=="HISTORICAL_SINGLE_PREDECESSOR_V1" and p["StrictConflictAttritionMeasured"] and
        p["NewBrokerRequests"]==p["PriorAGSourcesReprocessed"]==p["Orders"]==0 and
        not any(p[k] for k in ("CloudActivated","EconomicStudyRerun","NativeRuntimeInput","HistoricalTariffsCertified",
            "GlobalUnionCertified","FundedEvaluation","IndependentConfirmation")),"COMMON_UNIVERSE_REGISTRATION")
    return p
def window_identity(data):return core.digest(core.canon({s:sorted(data[s]) for s in ("BID","ASK")}))
def integrate(work,out):
    cp.owner_scope();p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);out.mkdir(parents=True,exist_ok=False)
    key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode();run=os.environ["GITHUB_RUN_ID"]
    store=ingest.Store(work/"partitions",compact=True);a=p["SourceArtifacts"]["Protected"]
    spec=[a["Id"],p["SourceRun"],a["Sha256"]];journals=[]
    def factory(packets):
        j=ingest.Journal(packets,store,spec,"source.sealed");journals.append(j);return j
    _,replayed,windows,identities=original.restore_observations(work/"original",factory)
    need(len(journals)==1 and journals[0].index==p["SourceCounts"]["VerifiedSourceRequests"] and
        journals[0].ticks==p["SourceCounts"]["TickRecords"],"COMMON_UNIVERSE_CAPTURE_PARITY")
    summary=store.finish()
    need(sum(x["ObservationRecords"] for x in summary["PartitionReceipts"])==113245 and
        set(summary["BySemantic"])=={"TICK_BID","TICK_ASK"},"COMMON_UNIVERSE_TICK_SEMANTICS")
    expected=[]
    for symbol in replayed["Symbols"]:
        identity=next(x for x in identities if x["Symbol"]==symbol["Symbol"])
        for (lo,hi,complete,data),observation in zip(windows[symbol["Symbol"]],symbol["Windows"]):
            expected.append(dict(**identity,From=lo,Through=hi,Complete=complete,
                SortedObservationMultisetSHA256=window_identity(data),Samples=observation["Samples"]))
    authority=dict(SourceRun=p["SourceRun"],SourceArtifacts=p["SourceArtifacts"],
        SymbolIdentities=identities,CurrentContractAndMarginSnapshots=replayed["Symbols"],WindowReadback=expected,
        PriceConvention="SEPARATE_BID_ASK_WIRE_SCALE_100000",VolumeSemantics="QUOTE_UPDATES_NOT_TRADED_VOLUME",
        HistoricalTariffsCertified=False,AvailabilityClock="ORIGINAL_PROVIDER_RESPONSE_RECEIPT",
        ResearchExposed=True,NativeRuntimeInput=False)
    receipt=cp.seal_store(store.root,summary,out/"sealed",key,run,STAGE,[a["Id"]],None,information_authority=authority)
    public=out/"public";public.mkdir()
    report=dict(Study=STUDY,Run=run,Revision=os.environ["GITHUB_SHA"],RegistrationSha256=sha(REG),
        SourceRun=p["SourceRun"],SourceArtifacts=p["SourceArtifacts"],SourceCounts=p["SourceCounts"],
        CanonicalSchema=cp.SCHEMA,Stage=STAGE,CheckpointReceipt=receipt,CanonicalSummary=summary,
        SeparateCurrentContractSnapshots=12,SeparateCurrentMarginSnapshots=12,
        OriginalSourceAccessionIdentityPreserved=True,CommonReader="research.canonical_tick_accessions.CanonicalTickAccessions",
        DistinctRunnerRestoreCertified=False,GlobalUnionCertified=False,GlobalDistinctTickEventsCertified=False,
        PriorAGSourcesReprocessed=0,NewBrokerRequests=0,Orders=0,CloudActivated=False,NativeRuntimeInput=False,
        FundedEvaluation=False,HistoricalTariffsCertified=False,IndependentConfirmation=False)
    write(public/"summary.json",report)
    print("COMMON_UNIVERSE_INTEGRATED",json.dumps(dict(Partitions=summary["Partitions"],
        TickRecords=113245,SourcePackets=journals[0].index)),flush=True)
def readback(work,artifact,digest,public_artifact,public_digest):
    cp.owner_scope();p=check();work.mkdir(mode=0o700,parents=True,exist_ok=False);OUT.mkdir(parents=True,exist_ok=False)
    run=os.environ["GITHUB_RUN_ID"];key=os.environ["R3_CUSTODY_PRIVATE_KEY_PEM"].encode()
    ingest.verified_download(artifact,int(run),digest,work/"sealed")
    ingest.verified_download(public_artifact,int(run),public_digest,work/"public")
    report=read(work/"public"/"summary.json")
    need(report["Study"]==STUDY and report["Run"]==run and report["Revision"]==os.environ["GITHUB_SHA"] and
        report["RegistrationSha256"]==sha(REG) and report["SourceCounts"]==p["SourceCounts"],"COMMON_UNIVERSE_PUBLIC_BINDING")
    m=cp.restore_store(work/"sealed",work/"partitions",key,run,STAGE,[p["SourceArtifacts"]["Protected"]["Id"]])
    need(m["AggregateManifestSHA256"]==report["CanonicalSummary"]["ManifestSHA256"],"COMMON_UNIVERSE_MANIFEST")
    authority=m["InformationAuthority"]
    need(authority["SourceRun"]==p["SourceRun"] and authority["SourceArtifacts"]==p["SourceArtifacts"] and
        len(authority["SymbolIdentities"])==len(authority["CurrentContractAndMarginSnapshots"])==12 and
        len(authority["WindowReadback"])==72 and not authority["HistoricalTariffsCertified"] and
        not authority["NativeRuntimeInput"],"COMMON_UNIVERSE_SEMANTIC_ROSTER")
    reader=CanonicalTickAccessions(work/"partitions");records=known=unknown=original_known=original_unknown=corrected=component_clocks=0
    for row in authority["WindowReadback"]:
        data={};complete=True
        for side in ("BID","ASK"):
            v=reader.window(row["InstrumentId"],side,row["From"],row["Through"],p["SourceArtifacts"]["Protected"]["Id"])
            data[side]=v["Rows"];complete &= v["Complete"];records+=len(v["Rows"])
            need(v["SourceCaptureAt"] is not None and v["SourceCaptureAt"]>=row["Through"],"COMMON_UNIVERSE_AVAILABILITY")
        need(complete==row["Complete"] and window_identity(data)==row["SortedObservationMultisetSHA256"],"COMMON_UNIVERSE_EXACT_WINDOW")
        samples=original.source.quote_samples(data["BID"],data["ASK"],row["From"],row["Through"],original.source.check())
        frozen=original.source.quote_samples(data["BID"],data["ASK"],row["From"],row["Through"],original.source.check(),
            historical_single_predecessor=True)
        need(frozen==row["Samples"] and len(samples)==len(frozen),"COMMON_UNIVERSE_ORIGINAL_SAMPLE_READBACK_PARITY")
        for before,after in zip(frozen,samples):
            need(before["At"]==after["At"] and all(before[k]==after[k] or before[k] is not None and after[k] is None
                for k in ("BidRaw","AskRaw")) and (before["SpreadBps"]==after["SpreadBps"] or
                before["SpreadBps"] is not None and after["SpreadBps"] is None),
                "COMMON_UNIVERSE_STRICT_CONFLICT_ONLY_SUPPORT_REDUCTION")
            corrected+=int(before["SpreadBps"] is not None and after["SpreadBps"] is None)
            component_clocks+=int(before!=after)
        original_known+=sum(x["SpreadBps"] is not None for x in frozen)
        original_unknown+=sum(x["SpreadBps"] is None for x in frozen)
        known+=sum(x["SpreadBps"] is not None for x in samples);unknown+=sum(x["SpreadBps"] is None for x in samples)
    need((records,original_known,original_unknown)==(113245,226,134) and known<=original_known and
        unknown>=original_unknown and known+unknown==360 and corrected==original_known-known,
        "COMMON_UNIVERSE_EXACT_COUNTS_AND_STRICT_CONFLICT_ATTRITION")
    (OUT/"summary.json").write_bytes((work/"public"/"summary.json").read_bytes())
    write(OUT/"readback.json",dict(Study=STUDY,Run=run,Revision=os.environ["GITHUB_SHA"],
        CanonicalCheckpoint=dict(Artifact=artifact,Sha256=digest),PublicCheckpoint=dict(Artifact=public_artifact,Sha256=public_digest),
        CanonicalManifestSHA256=m["AggregateManifestSHA256"],Partitions=len(m["Partitions"]),
        TickRecords=records,ExactWindows=72,SpreadSamplesKnown=known,SpreadSamplesUnknown=unknown,
        OriginalSpreadSamplesKnown=original_known,OriginalSpreadSamplesUnknown=original_unknown,
        ConflictingClocksCorrected=component_clocks,AdditionalUnknownSpreadSamples=corrected,
        CommonQuoteSemantics="STRICT_FULL_TIMESTAMP_CONFLICT_V2",
        OriginalSampleReadbackExact=True,DistinctRunnerRestoreCertified=True,CommonConsumerExact=True,ProtectedSourcePacketsReprocessed=0,
        HistoricalTariffsCertified=False,GlobalUnionCertified=False,GlobalDistinctTickEventsCertified=False,
        NativeRuntimeInput=False,EconomicStudyRerun=False,NewBrokerRequests=0,Orders=0,CloudActivated=False))
    print("COMMON_UNIVERSE_DISTINCT_RUNNER_READBACK",records,known,unknown,flush=True)
def literal():
    check()
    with tempfile.TemporaryDirectory() as tmp:
        root=Path(tmp);store=ingest.Store(root,compact=True)
        domain=dict(InstrumentId=7,Semantic="TICK_BID",WirePriceScale=100000,Decoder="MXM_SIGNED_DELTA_V1")
        store.add(domain,dict(Archive=11,PacketOrdinal=1),"11",0,10,20,True,[(1,100),(1,100),(1,101)],2)
        store.add(domain,dict(Archive=11,PacketOrdinal=2),"11",11,20,21,True,[],2)
        store.finish();r=CanonicalTickAccessions(root)
        v=r.window(7,"BID",0,20,11)
        need(v["Rows"]==[[1,100],[1,100],[1,101]] and v["Complete"] and v["Accessions"]==2 and
            original.source.quote_clock(v["Rows"],1,30) is None and r.window(7,"BID",11,20,11)["Complete"] and
            not r.window(7,"BID",0,21,11)["Complete"] and not r.window(7,"BID",0,20,12)["Complete"],
            "COMMON_UNIVERSE_MULTIPLICITY_COVERAGE_CONFLICT")
        need(original.source.quote_clock([[1,100],[1,101],[1,101]],1,30) is None,
            "COMMON_UNIVERSE_REPEATED_MAX_DOES_NOT_HIDE_CONFLICT")
    print("COMMON_UNIVERSE_LITERAL_SUCCESS")
def custody_check():
    p=read(CUSTODY_REG)
    need(p["Study"]=="OWNER_COMMON_UNIVERSE_CIPHERTEXT_CUSTODY_1" and
        p["Checkpoint"]==[STAGE,16509820270,48759002333,5389427,"c2efb8a29538a2e49c2e2c4906f7b1d142cf284ff9a80eb6be323a1d5f054070"] and
        p["SemanticReadback"]==[16510985229,48759002333,"84e893bf4c10a6febe93a45ce4a8e9e79b7c5c58776b1a883a5c9cc35e130009"] and
        p["DraftTag"]=="research-custody-common-universe-20261211" and
        p["PriorAGArchivesDownloaded"]==p["NewBrokerRequests"]==p["Orders"]==0 and
        not any(p[k] for k in ("CloudActivated","SourceDecrypted","SemanticRestoreRepeated","Published","NativeRuntimeInput")),
        "COMMON_UNIVERSE_CIPHERTEXT_SCOPE")
    return p
def custody_destination(release,p):
    need(release["tag_name"]==p["DraftTag"] and release["name"]==p["DraftTitle"] and
        release["body"]==p["DraftBody"] and release["draft"] is True and release["published_at"] is None,
        "COMMON_UNIVERSE_UNPUBLISHED_RESEARCH_ONLY_DESTINATION")
    return release
def preserve(work):
    from . import owner_canonical_durable_custody as durable
    c=durable.custody;p=custody_check();durable.owner_scope();work.mkdir(parents=True,exist_ok=False)
    pages=json.loads(c.gh(["api","--paginate","--slurp",f"repos/{c.REPO}/releases?per_page=100"]))
    found=[r for page in pages for r in page if r["tag_name"]==p["DraftTag"]]
    need(len(found)<=1,"COMMON_UNIVERSE_UNIQUE_DRAFT")
    if found:release=found[0]
    else:
        request=work/"draft-request.json"
        write(request,dict(tag_name=p["DraftTag"],target_commitish=os.environ["GITHUB_SHA"],name=p["DraftTitle"],
            body=p["DraftBody"],draft=True,prerelease=True,make_latest="false"))
        release=json.loads(c.gh(["api","--method","POST",f"repos/{c.REPO}/releases","--input",str(request)]))
    release=custody_destination(release,p);row=p["Checkpoint"]
    meta=c.api(f"actions/artifacts/{row[1]}")
    need(meta["workflow_run"]["id"]==row[2] and meta["size_in_bytes"]==row[3] and
        meta["digest"]=="sha256:"+row[4] and not meta["expired"],"COMMON_UNIVERSE_CIPHERTEXT_ORIGINAL")
    # Exact ZIP only. The existing original A-G archives are not downloaded.
    path=work/durable.archive_name(row)
    with path.open("wb") as stream:c.gh(["api",f"repos/{c.REPO}/actions/artifacts/{row[1]}/zip"],stream)
    durable.validate_archive(path,row)
    asset=c.upload(path,release["id"],tag=p["DraftTag"])
    manifest=work/"common-universe-ciphertext-custody-manifest.json"
    write(manifest,dict(Study=p["Study"],ReleaseId=release["id"],Tag=p["DraftTag"],OriginalCheckpoint=row,
        Asset=asset,SemanticReadback=p["SemanticReadback"],RegistrationSha256=sha(CUSTODY_REG),
        SourceDecrypted=False,Published=False,NativeRuntimeInput=False))
    published=c.upload(manifest,release["id"],tag=p["DraftTag"])
    custody_destination(c.api(f"releases/{release['id']}"),p)
    with open(os.environ["GITHUB_OUTPUT"],"a") as out:
        out.write(f"release_id={release['id']}\nmanifest_id={published['AssetId']}\nmanifest_sha={published['Sha256']}\n")
    print("COMMON_UNIVERSE_CIPHERTEXT_PRESERVED",row[1],row[3],flush=True)
def remote(work,release_id,manifest_id,manifest_sha):
    from . import owner_canonical_durable_custody as durable
    c=durable.custody;p=custody_check();durable.owner_scope();work.mkdir(parents=True,exist_ok=False)
    output=Path("evidence/common-universe-custody");output.mkdir(parents=True,exist_ok=False)
    custody_destination(c.api(f"releases/{release_id}"),p)
    data=c.gh(["api","-H","Accept: application/octet-stream",f"repos/{c.REPO}/releases/assets/{manifest_id}"])
    need(core.digest(data)==manifest_sha,"COMMON_UNIVERSE_REMOTE_MANIFEST_SHA")
    manifest=json.loads(data);row=p["Checkpoint"];asset=manifest["Asset"]
    need(manifest["Study"]==p["Study"] and manifest["ReleaseId"]==release_id and manifest["Tag"]==p["DraftTag"] and
        manifest["OriginalCheckpoint"]==row and manifest["SemanticReadback"]==p["SemanticReadback"] and
        manifest["RegistrationSha256"]==sha(CUSTODY_REG) and not manifest["SourceDecrypted"] and
        not manifest["Published"] and not manifest["NativeRuntimeInput"],"COMMON_UNIVERSE_REMOTE_MANIFEST_BINDING")
    inventory=c.assets(release_id)
    need(asset["Name"]==durable.archive_name(row) and asset["Bytes"]==row[3] and asset["Sha256"]==row[4] and
        sum(a["id"]==asset["AssetId"] and a["name"]==durable.archive_name(row) and a["size"]==row[3] and
        a["digest"]=="sha256:"+row[4] for a in inventory)==1,"COMMON_UNIVERSE_REMOTE_ASSET_IDENTITY")
    receipt=durable.verified_release_archive(p["DraftTag"],row,work/"archive")
    custody_destination(c.api(f"releases/{release_id}"),p)
    (output/"custody-manifest.json").write_bytes(data)
    write(output/"readback.json",dict(Study=p["Study"],Run=os.environ["GITHUB_RUN_ID"],Revision=os.environ["GITHUB_SHA"],
        ReleaseId=release_id,ManifestAssetId=manifest_id,ManifestSha256=manifest_sha,Asset=asset,
        SourceCheckpoint=row,Partitions=receipt["Partitions"],DistinctRunnerRemoteReadback=True,
        CompleteRemoteReadbackVerified=True,AllMemberCRCVerified=True,DurableCiphertextCopyQualified=True,
        NoActionsRetentionDependencyForThisCiphertextCopy=True,WholeEstateDurableCustodyQualified=False,
        PriorAGArchivesDownloaded=0,SourceDecrypted=False,SemanticRestoreRepeated=False,Published=False,
        NewBrokerRequests=0,Orders=0,CloudActivated=False,NativeRuntimeInput=False,IndependentConfirmation=False))
    print("COMMON_UNIVERSE_REMOTE_CIPHERTEXT_READBACK",row[1],row[3],flush=True)
if __name__=="__main__":
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","integrate","readback","custody-check","preserve","remote"])
    a.add_argument("--work",type=Path);a.add_argument("--out",type=Path)
    a.add_argument("--artifact",type=int);a.add_argument("--digest");a.add_argument("--public-artifact",type=int);a.add_argument("--public-digest")
    a.add_argument("--release-id",type=int);a.add_argument("--manifest-id",type=int);a.add_argument("--manifest-sha")
    v=a.parse_args()
    if v.stage=="check":literal()
    elif v.stage=="integrate":integrate(v.work,v.out)
    elif v.stage=="custody-check":custody_check()
    elif v.stage=="preserve":preserve(v.work)
    elif v.stage=="remote":
        from .github_read_transport import operation_budget
        # Existing job: 20 minutes. Preserve tail for CRC and conservation.
        with operation_budget(14*60,2*60):remote(v.work,v.release_id,v.manifest_id,v.manifest_sha)
    else:readback(v.work,v.artifact,v.digest,v.public_artifact,v.public_digest)
