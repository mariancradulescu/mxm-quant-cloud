"""Preserve original frozen bytes while admitting only active output-path migration."""
import subprocess,sys
from pathlib import Path
def migrated(raw):
    return raw.replace(b"bin/Release/net8.0",b"bin/Release/net10.0").replace(b"bin/Release/net6.0",b"bin/Release/net10.0")
def main():
    revision,*paths=sys.argv[1:]
    paths=[p for p in paths if p!="--"]
    if len(revision)!=40 or not paths:raise ValueError("FROZEN_REVISION_AND_PATHS_REQUIRED")
    for path in paths:
        old=subprocess.check_output(["git","show",revision+":"+path])
        current=Path(path).read_bytes()
        if current!=old and current!=migrated(old):raise ValueError("FROZEN_NON_FRAMEWORK_CHANGE "+path)
    print("FROZEN_ORIGINAL_IDENTITIES_AND_FRAMEWORK_PATH_ONLY",len(paths))
if __name__=="__main__":main()
