"""One material successor: directional Held stop and close authority, not a repeat of #1184."""
from pathlib import Path
from . import owner_native_executable_management as base
import argparse
def main():
    base.REG=Path("ops/native-directional-held-authority-20261215.json")
    base.OUT=Path("evidence/native-directional-held-authority")
    base.STUDY=base.DIRECTIONAL_STUDY
    a=argparse.ArgumentParser();a.add_argument("stage",choices=["check","prepare","evaluate","seal"]);a.add_argument("--work",type=Path);v=a.parse_args()
    if v.stage=="check":base.check()
    elif v.stage=="prepare":base.prepare(v.work)
    elif v.stage=="evaluate":base.evaluate(v.work)
    else:base.seal(v.work)
if __name__=="__main__":main()
