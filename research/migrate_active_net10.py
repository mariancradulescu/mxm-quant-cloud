"""One GitHub-runner migration of active commands. Original Git revisions are retained."""
import hashlib,json,re,subprocess,shutil
from pathlib import Path
ROOT=Path(__file__).resolve().parents[1]
# These are explicit historical cross-runtime experiments, never the active product.
HISTORICAL={"research/native_framework_parity.py","research/native_framework_phase_profile.py","research/ctrader_net8_probe.py"}
def main():
    command=["rg","--files","--hidden","-g","*.py","-g","*.yml","-g","*.yaml","-g","*.sh","research",".github","ops"] if shutil.which("rg") else ["git","ls-files","research",".github","ops"]
    files=[x for x in subprocess.check_output(command,cwd=ROOT,text=True).splitlines() if Path(x).suffix in (".py",".yml",".yaml",".sh")]
    rows=[]
    for name in sorted(files):
        if name in HISTORICAL or name=="research/migrate_active_net10.py":continue
        p=ROOT/name;before=p.read_text();after=before
        if name.startswith(".github/workflows/"):
            lines=after.splitlines(keepends=True);result=[];i=0
            while i<len(lines):
                line=lines[i]
                if re.match(r"\s*dotnet-version:\s*\|",line):
                    indent=len(line)-len(line.lstrip());result.append(line);i+=1
                    while i<len(lines) and (not lines[i].strip() or len(lines[i])-len(lines[i].lstrip())>indent):i+=1
                    result.append(" "*(indent+2)+"10.0.404\n");continue
                if re.match(r"\s*dotnet-version:",line):
                    line=re.sub(r"(dotnet-version:)\s*['\"]?(?:6|8|10)\.0\.[x0-9]+['\"]?",r"\1 '10.0.404'",line)
                result.append(line);i+=1
            after="".join(result)
        # Executable output locations and generated projects only, not historical
        # descriptions, protocols, source tariffs, results or vendor files.
        after=re.sub(r"bin/Release/net(?:6|8)\.0", "bin/Release/net10.0",after)
        after=re.sub(r"bin\\\\Release\\\\net(?:6|8)\.0",r"bin\\\\Release\\\\net10.0",after)
        after=re.sub(r"<TargetFramework>net(?:6|8)\.0</TargetFramework>","<TargetFramework>net10.0</TargetFramework>",after)
        after=re.sub(r"MxmTargetFramework=net(?:6|8)\.0","MxmTargetFramework=net10.0",after)
        if after!=before:
            p.write_text(after)
            rows.append(dict(Path=name,BeforeSha256=hashlib.sha256(before.encode()).hexdigest(),AfterSha256=hashlib.sha256(after.encode()).hexdigest()))
    print(json.dumps(dict(Modified=len(rows),Files=rows),indent=2))
if __name__=="__main__":main()
