"""Native probability/amplitude development; authentic immutable source reuse.
No economic fitting in Python, broker access or credential environment.
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import time
import urllib.request
import zipfile
from .bounded_exact_json import write
from .owner_prequential_monetary_sources import evaluate as regression, PINS

SOURCE_COMMIT = "86d95b8a62921e58bc446e1d6d7be48e6c438d07"
SDK_ZIP_SHA = "bb0e58ee34d759d15080bbf2d73ec8d96117d29d1ffc156955a29860fc2321a7"
CI_BASELINE_SHA = "5d4e1e63641b8a1d1bbdb1ef66b04baf86e44e764d242221fdc9a6ac2cb00ea0"


def sha(path):
    with Path(path).open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def restore(archives):
    archives.mkdir(parents=True, exist_ok=True)
    for i, (aid, digest) in enumerate(PINS):
        path = archives / f"github-actions-artifact-{aid}.zip"
        if not path.exists():
            urllib.request.urlretrieve(f"https://raw.githubusercontent.com/mariancradulescu/mxm-quant-cloud/{SOURCE_COMMIT}/evidence/prequential-MAGNITUDE_REGRET/S{i}/{path.name}", path)
        if sha(path) != digest:
            raise ValueError("REWARD_DISTRIBUTION_ORIGINAL_ARCHIVE_SHA")


def evaluate(archives, out, dotnet):
    out.mkdir(parents=True, exist_ok=True)
    restore(archives)
    original_ci = Path("docs/opportunity-reward-distribution-20261203/original-ci-baseline-summary.json")
    if sha(original_ci) != CI_BASELINE_SHA:
        raise ValueError("ORIGINAL_COMPLETED_CI_SUMMARY_SHA")
    baseline = json.loads(original_ci.read_text())
    # One regression after the exact indexing change, not another objective fit.
    regression(archives, out / "indexed-parity", dotnet)
    native = Path("src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll")
    checks = []
    for i in range(3):
        folder = out / "indexed-parity" / f"S{i}"
        regenerated, indexed = folder / "native-input.json", folder / "native-result.json"
        prior = baseline["Scenarios"][i]
        source = folder / "original-native-input.json"
        # Exact completed-CI compact inputs include explicit default Options;
        # the older local summaries omitted that default. Keep both receipts,
        # but bind this reproduction to the completed CI bytes, not its local
        # serialization predecessor. Identical SHA permits reuse, no redownload.
        if sha(regenerated) != prior["InputSha256"]:
            raise ValueError("ORIGINAL_COMPACT_INPUT_SHA_OR_AUTHENTIC_LABEL_BINDING")
        shutil.copyfile(regenerated, source)
        if sha(Path(str(indexed) + ".choices.json.gz")) != prior["ForecastTraceSha256"]:
            raise ValueError("INDEXED_PREQUENTIAL_ORIGINAL_FORECAST_CHANGED")
        output = folder / "reward-distribution.json"
        begin = time.perf_counter()
        subprocess.run([dotnet, str(native), "--owner-opportunity-reward-distribution", str(source), str(output)], check=True)
        checks.append(dict(Scenario=i, InputSha256=sha(source), OriginalMonetaryLabelsDecimalExactEquality=True,
            OriginalCompletedCiInputBytesExact=True,
            OriginalForecastTraceExactlyConserved=True,
            DistributionResultSha256=sha(output), DistributionTraceSha256=sha(Path(str(output) + ".forecasts.json.gz")),
            DistributionProcessWallSeconds=time.perf_counter()-begin, Result=json.loads(output.read_text())))
    # Compare one full authentic input using the exact previously built Core DLL
    # and today's unchanged runner. No old source reconstruction or refitting.
    oldzip = Path("docs/authorized-cli-infrastructure-20261203/latest-product-net10-sdk-original.zip")
    if sha(oldzip) != SDK_ZIP_SHA:
        raise ValueError("PRIOR_OFFICIAL_CORE_BUILD_ARCHIVE_SHA")
    performance = []
    with tempfile.TemporaryDirectory(prefix="mxm-feedback-regression-") as temporary:
        old = Path(temporary) / "old-runner"
        shutil.copytree(native.parent, old)
        with zipfile.ZipFile(oldzip) as archive:
            (old / "Mxm.Core.dll").write_bytes(archive.read("product-net10-assemblies/Mxm.Core.dll"))
        for name, runner in (("ORIGINAL_ERROR_SCAN", old / native.name), ("INDEXED_EQUAL_DAY_SYMBOL", native)):
            output = out / (name.lower() + ".json")
            begin = time.perf_counter()
            subprocess.run([dotnet, str(runner), "--owner-prequential-monetary-sources",
                str(out / "indexed-parity/S0/original-native-input.json"), str(output)], check=True)
            performance.append(dict(Implementation=name, WallSeconds=time.perf_counter()-begin,
                CoreDllSha256=sha(runner.parent / "Mxm.Core.dll"),
                ForecastTraceSha256=sha(Path(str(output) + ".choices.json.gz"))))
    if len({x["ForecastTraceSha256"] for x in performance}) != 1:
        raise ValueError("ORIGINAL_CORE_VS_INDEXED_CORE_FORECAST_PARITY")
    write(out / "summary.json", dict(Study="OPPORTUNITY_REWARD_DISTRIBUTION_1", Scenarios=checks,
        FixedRulesBeforeEvaluation=True, PriorNegativeConfigurationsPromoted=False,
        OriginalSourceCommit=SOURCE_COMMIT, OriginalCompletedCiSummarySha256=CI_BASELINE_SHA,
        AuthenticLabels=30205, Performance=performance,
        PerformanceScope="ONE_COMPONENT_FULL_AUTHENTIC_S0_INPUT_FRESH_PROCESSES_NOT_LONG_RUNNING_CBOT",
        CoreDllSha256=sha(native.parent / "Mxm.Core.dll"), ReplayDllSha256=sha(native),
        OfficialOptimizationExecuted=False, FundedPortfolioEvaluated=False,
        CloudAutonomousFeedbackDemonstrated=False, IndependentConfirmation=False, Orders=0, CloudActivated=False))
    print("NATIVE_REWARD_DISTRIBUTION_AND_EXACT_INDEXED_PARITY_COMPLETE", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--archives", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--dotnet", default="dotnet")
    args = parser.parse_args()
    evaluate(args.archives, args.out, args.dotnet)
