"""Byte-bound original evidence -> common C# economic decomposition/surfaces.

No broker requests, OAuth, CLI credentials, new orders or policy refitting.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import subprocess
import time
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]


def sha(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def check():
    plan = json.loads((ROOT / "research/economic-decision-surface-v1.json").read_text())
    assert plan["Study"] == "ECONOMIC_DECISION_SURFACE_1"
    assert not any(plan[k] for k in ("RefitOrPolicyRerun", "IndependentConfirmation", "Promoted", "RealCliAuthentication", "Orders", "CloudActivated"))
    for scenario, digest in plan["OriginalStageComparisonSha256"].items():
        assert sha(ROOT / "docs/original-stage-recovery-20261203" / scenario / "comparison.json") == digest
    return plan


def evaluate(work, output):
    plan = check()
    work.mkdir(parents=True, exist_ok=True)
    output.mkdir(parents=True, exist_ok=True)
    archive = work / "artifact-15737811584-original.zip"
    if not archive.exists():
        url = ("https://raw.githubusercontent.com/mariancradulescu/mxm-quant-cloud/" + plan["OriginalEvidenceCommit"] +
               "/evidence/common-book-reward-original-zip/artifact-15737811584-original.zip")
        with urllib.request.urlopen(url, timeout=60) as source, archive.open("wb") as target:
            import shutil
            shutil.copyfileobj(source, target)
    assert archive.stat().st_size == plan["OriginalZipBytes"] and sha(archive) == plan["OriginalZipSha256"]
    timings = []
    runner = os.environ.get("MXM_DOTNET", "dotnet")
    dll = ROOT / "src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll"
    with zipfile.ZipFile(archive) as source:
        for scenario in range(3):
            directory = work / ("S" + str(scenario))
            directory.mkdir(exist_ok=True)
            for name in ("original-native-input.json", "reward-distribution.json.forecasts.json.gz"):
                (directory / name).write_bytes(source.read(f"indexed-parity/S{scenario}/{name}"))
            start = time.perf_counter()
            subprocess.run([runner, str(dll), "--owner-economic-decision-audit",
                str(directory / "reward-distribution.json.forecasts.json.gz"), str(directory / "original-native-input.json"),
                str(output / f"S{scenario}-decision-errors.json")], cwd=ROOT, stdin=subprocess.DEVNULL, check=True)
            timings.append({"Scenario": scenario, "Seconds": time.perf_counter() - start})
    subprocess.run([runner, str(dll), "--owner-original-stage-surface",
        str(ROOT / "docs/original-stage-recovery-20261203"), str(output / "original-stage-surface.json")],
        cwd=ROOT, stdin=subprocess.DEVNULL, check=True)
    receipt = {"Study": plan["Study"], "OriginalZipSha256": sha(archive), "OriginalZipBytes": archive.stat().st_size,
        "OriginalZipReverified": True, "OutputSha256": {p.name: sha(p) for p in sorted(output.glob("*.json"))},
        "ComponentTimings": timings, "WholeCloudCbotPerformanceMeasured": False,
        "OriginalStageSourceHashes": plan["OriginalStageComparisonSha256"], "RefitOrPolicyRerun": False,
        "DecimalParsedInCommonCSharp": True, "BrokerRequests": 0, "CliAuthentication": False,
        "IndependentConfirmation": False, "Promoted": False, "Orders": 0, "CloudActivated": False}
    (output / "receipt.json").write_text(json.dumps(receipt, indent=2) + "\n")
    return receipt


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("stage", choices=("check", "evaluate"))
    parser.add_argument("--work", type=Path)
    parser.add_argument("--output", type=Path)
    args = parser.parse_args()
    if args.stage == "check":
        check()
        print("ECONOMIC_DECISION_SURFACE_PROVENANCE_CHECKED")
    else:
        evaluate(args.work, args.output)
        print("ECONOMIC_DECISION_SURFACE_COMPLETE_EXPOSED_DEVELOPMENT_ONLY")


if __name__ == "__main__":
    main()
