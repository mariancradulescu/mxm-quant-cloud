"""Verify the compile-time mapping against the exact previously recovered receipt."""
import argparse,re,json
from pathlib import Path
from .decode import need
from .merge_eur_scenarios import read
from .owner_ordinal_readback_repair import classification_only,OUT
def main(work):
    classification_only(work)
    receipt=read(OUT/"official-classification-receipt.json")
    provenance=read(OUT/"classification-provenance.json")
    code=Path("src/Mxm.Core/NativeOfficialAssetClasses.cs").read_text()
    pairs=re.findall(r'^\s*\[("(?:[^"\\]|\\.)*")\]=("(?:[^"\\]|\\.)*"),$',code,re.M)
    actual=[dict(Symbol=json.loads(a),OfficialAssetClass=json.loads(b)) for a,b in pairs]
    need(actual==receipt["Rows"] and f'SourceSha256="{receipt["SourceSha256"]}"' in code and
        f'OriginalReceiptSha256="{provenance["ReceiptSha256"]}"' in code and
        f'SourceAcquiredAt={receipt["SourceAcquiredAt"]}L' in code,"COMPILED_CLASSIFICATION_EXACT_PARITY")
    print("COMPILED_CLASSIFICATION_EXACT_PARITY",len(actual),len({x["OfficialAssetClass"] for x in actual}))
if __name__=="__main__":
    p=argparse.ArgumentParser();p.add_argument("--work",type=Path,required=True);main(p.parse_args().work)
