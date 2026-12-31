"""apply_capture: build-time, research-side insertion of the E513 READ-ONLY capture hook.

Input: a TEMPORARY copy of research/AnnualMonetaryBook at commit 970d6477 (the commit of run 49748176630, the source of the
conserved 41-cycle evidence). The repository copy of research/AnnualMonetaryBook and everything under src/ are never touched.
Each insertion is a single guarded call "if(E513Capture.On)E513Capture.X(...);" placed at a unique pinned anchor. The
global-protection insertion ("replace") wraps the existing unbraced if-body line in braces and puts the guarded call first, so
the original foreach remains the only statement executed under the book's own condition.
The three target files must hash to their pristine 970d6477 sha256 before patching and to the pinned patched sha256
after patching; E513Capture.cs.in is pinned too. Any drift => exit 3 (fail closed).
"""
from __future__ import annotations

import hashlib
import shutil
import sys
from pathlib import Path

HERE = Path(__file__).resolve().parent
TEMPLATE = HERE / "E513Capture.cs.in"
TEMPLATE_SHA256 = "6d5e0b0d0ce92cda5c974d32b68106defbc69bcef019d502bd044106e8749ca3"
SOURCE_COMMIT = "970d6477cee09a6c3076ec4e825cb99e7531f753"
SOURCE_TREE = "34e61bae7a1587283e0d846b23da2c77e72e7691"

# (file, anchor, inserted line, where) - anchors must occur exactly once in the pristine file.
INSERTIONS = (
    ("JointPathOpportunity.cs",
     "                current+position.FinancingRemaining-position.EntryFeeRemaining-position.EntryConversionRemaining)>0m;\n",
     "            if(E513Capture.On)E513Capture.TargetAllowed(PathMode,offer.Symbol,offer.At,at,units,position is null,targetAllowed);\n",
     "after"),
    ("Program.cs",
     '                    if(env.M.AnnualContinuitySelection)RecordContinuityConsumption(offer,"OPEN_FILL",intent.Id);\n',
     "                    if(E513Capture.On)E513Capture.OpenFill(name,env,intent.Id,at,offer.Symbol,offer.Side,intent.Units,entry,"
     "offer.At,offer.End,offer.Stop,offer.MonetaryRiskStop,offer.ReserveStop.HasValue,offer.Target,q);\n",
     "before"),
    ("Program.cs",
     "                    if(intent.Units==p.Units){RememberCompleteCycle(p,at);held.Remove(p.Id);currentlyUnknown.Remove(p.Symbol);}else partialFills++;\n",
     "                    if(E513Capture.On)E513Capture.Close(name,p.Id,at,intent.Units,intent.Units==p.Units,intent.Reason,q);\n",
     "before"),
    ("Program.cs",
     '                foreach(var p in ledger.PositionSnapshot())Close(at,p,p.Units,"PROJECTED_GLOBAL_HELD_PENDING_PROTECTION");\n',
     '                {if(E513Capture.On)E513Capture.Global(name,at,summary,guardedPeak,ReservedRisk(),ledger.PositionSnapshot().Length);'
     'foreach(var p in ledger.PositionSnapshot())Close(at,p,p.Units,"PROJECTED_GLOBAL_HELD_PENDING_PROTECTION");}\n',
     "replace"),
    ("NativeComplementaryEconomic.cs",
     "            foreach(var book in books)book.Clock(at);\n",
     "            if(E513Capture.On)E513Capture.OnClock(at);\n",
     "after"),
    ("NativeComplementaryEconomic.cs",
     "            complete=true;return 0;\n",
     "            if(E513Capture.On)E513Capture.Flush();\n",
     "before"),
)
PRISTINE = {
    "JointPathOpportunity.cs": "e1045af168c03534fad14187d3c3f53b8098d07951235c50dedb74e071b8fcf3",
    "Program.cs": "7291710d0770e98041c2e1f12b7161006b9c1c71f9f057785384ad62fd75a831",
    "NativeComplementaryEconomic.cs": "dc57be56b84380340da9b3e27be94c900709ec02ff5f64c2fd4bfdbf2ee9969c",
}
PATCHED = {
    "JointPathOpportunity.cs": "3fe7fbe9f818f4960afbea96a77e2c33303ed4cc25215bc8c5976f671f8ff55e",
    "Program.cs": "5cb553a14bc1f4bbfa5a1bc593af6e43785b78a66320b843a5c04dfe2bde6557",
    "NativeComplementaryEconomic.cs": "5a092edf1f88642764253607dbd818c8ca741d2e98dfb2832bb001e0a6667ed4",
}


class PatchError(SystemExit):
    pass


def _sha(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def patched_text(name: str, text: str) -> str:
    for f, anchor, line, where in INSERTIONS:
        if f != name:
            continue
        if text.count(anchor) != 1:
            raise PatchError("E513_CAPTURE_ANCHOR_NOT_UNIQUE:%s:%d" % (f, text.count(anchor)))
        if where == "replace":
            text = text.replace(anchor, line)
        else:
            text = text.replace(anchor, anchor + line if where == "after" else line + anchor)
    return text


def apply(amb_dir: Path, verify_pins: bool = True) -> dict:
    amb_dir = Path(amb_dir)
    t = TEMPLATE.read_bytes()
    if verify_pins and _sha(t) != TEMPLATE_SHA256:
        raise PatchError("E513_CAPTURE_TEMPLATE_SHA")
    if (amb_dir / "E513Capture.cs").exists():
        raise PatchError("E513_CAPTURE_ALREADY_PRESENT")
    out = {}
    for name in PRISTINE:
        p = amb_dir / name
        raw = p.read_bytes()
        if verify_pins and _sha(raw) != PRISTINE[name]:
            raise PatchError("E513_CAPTURE_PRISTINE_SHA:" + name)
        new = patched_text(name, raw.decode("utf-8")).encode("utf-8")
        if verify_pins and _sha(new) != PATCHED[name]:
            raise PatchError("E513_CAPTURE_PATCHED_SHA:" + name)
        p.write_bytes(new)
        out[name] = _sha(new)
    shutil.copyfile(TEMPLATE, amb_dir / "E513Capture.cs")
    out["E513Capture.cs"] = _sha(t)
    return out


if __name__ == "__main__":
    print(apply(Path(sys.argv[1])))
