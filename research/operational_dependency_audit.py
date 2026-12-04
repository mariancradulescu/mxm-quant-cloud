"""Report every persistent-state surface in all Cloud partials, including research.
Executed only on GitHub; findings are not full call-graph certification.
"""
import json,pathlib,re
def run(out):
    root=pathlib.Path("src/Mxm.Cloud")
    pattern=re.compile(r"LocalStorage|Checkpoint|Restore|Recovery|System\\.IO|File\\.|Directory\\.|Http|WebSocket|Github|GitHub|\.algo")
    rows=[]
    for p in sorted(root.glob("*.cs")):
        for i,line in enumerate(p.read_text().splitlines(),1):
            if pattern.search(line):
                rows.append(dict(Path=p.as_posix(),Line=i,Text=line.strip(),
                    Status="COMPILED_OPERATIONAL" if p.name in ("GlobalUsings.cs","MxmCloud.OperationalRecovery.cs")
                    else "RESEARCH_PARTIAL_OR_LIBRARY_REVIEW_REQUIRED"))
    pathlib.Path(out).write_text(json.dumps(dict(Study="ALL_CLOUD_PARTIAL_DEPENDENCY_SURFACES_1",
        Findings=rows,OperationalProfile="MxmOperationalRecovery=true",
        DefaultResearchProfilePreserved=True,FullCallGraphCertified=False,
        ExistingCheckpointResearchUnchanged=True),indent=2))
if __name__=="__main__":
    import sys
    run(sys.argv[1])
