"""Retarget only archived owned project metadata; retain all economic C# bytes."""
import json,re
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
def prepare_framework(work):
    work=Path(work)
    projects=[]
    for path in sorted(work.rglob("*.csproj")):
        raw=path.read_text()
        new=re.sub(r"<TargetFramework>net(?:6|8)\.0</TargetFramework>",
                   "<TargetFramework>net10.0</TargetFramework>",raw)
        if new!=raw:path.write_text(new)
        projects.append(dict(Path=path.relative_to(work).as_posix(),FrameworkOnlyChanged=new!=raw))
    # Worktrees outside the active repository must not select a newer installed
    # SDK implicitly. No original economic .cs file or vendor file is changed.
    for name in ("global.json","Directory.Build.targets"):
        (work/name).write_bytes((ROOT/name).read_bytes())
    return dict(ActiveSdk=json.loads((work/"global.json").read_text())["sdk"],
                DefaultTargetFramework="net10.0",Projects=projects,
                EconomicSourceChanged=False)
