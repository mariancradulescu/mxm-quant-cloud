"""Verify original public observer archives and invoke the shared native model.
No Python forecasting, portfolio simulation, broker call or secret access.
"""
import argparse
import hashlib
import json
import shutil
import subprocess
from decimal import Decimal
from pathlib import Path
from zipfile import ZipFile
from .bounded_exact_json import write
from .owner_genetic_monetary_context import PINS, SOURCE

STUDY = "OWNER_PREQUENTIAL_MONETARY_SOURCES_1"


def sha(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def evaluate(archives, out, dotnet, objective="MAGNITUDE_REGRET"):
    out.mkdir(parents=True, exist_ok=True)
    native = Path("src/Mxm.Replay/bin/Release/net10.0/Mxm.Replay.dll")
    records = []
    for scenario, (aid, digest) in enumerate(PINS):
        archive = archives / f"github-actions-artifact-{aid}.zip"
        if sha(archive) != digest:
            raise ValueError("PREQUENTIAL_ORIGINAL_ARCHIVE_SHA")
        with ZipFile(archive) as source:
            result = json.loads(source.read("result.json"), parse_float=Decimal)
            plan_bytes = source.read("registered-plan.json")
            plan = json.loads(plan_bytes, parse_float=Decimal)
        if not (result["Study"] == "MONETARY_RESOURCE_FRONTIER_1" and
                result["SourceSha256"] == SOURCE and result["Stress"] == Decimal(scenario) / 2 and
                result["ProtocolSha256"] == hashlib.sha256(plan_bytes).hexdigest() and
                result["Orders"] == 0 and not result["CloudActivated"] and
                not result["IndependentConfirmationCertified"] and not result["EconomicPromotionCertified"]):
            raise ValueError("PREQUENTIAL_ORIGINAL_PROVENANCE")
        labels = result["ObserverReceipts"][0]["Report"]["Labels"]
        if len(labels) != (10599, 10107, 9499)[scenario]:
            raise ValueError("PREQUENTIAL_ORIGINAL_POPULATION")
        target = out / f"S{scenario}"
        target.mkdir(exist_ok=True)
        shutil.copyfile(archive, target / archive.name)
        rows = [dict(Domain=f"AUTHENTIC_OBSERVER/S{scenario}", Id=x["PositionId"],
            **{k: x[k] for k in ("Symbol", "Family", "Side", "DecisionAt", "ClosedAt", "AvailableAt",
                                "GrossEur", "NetEur", "RiskEur")}) for x in labels]
        input_path = target / "native-input.json"
        write(input_path, dict(Study=STUDY, Scenario=scenario, SourceSha256=SOURCE, Options=dict(Objective=objective),
            OriginalArtifactSha256=digest, **{k: plan[k] for k in ("SelectionFrom", "EvaluationFrom", "End")}, Labels=rows))
        output = target / "native-result.json"
        subprocess.run([dotnet, str(native), "--owner-prequential-monetary-sources",
                        str(input_path), str(output)], check=True)
        records.append(dict(Scenario=scenario, Artifact=aid, OriginalArchiveSha256=digest,
            InputSha256=sha(input_path), ResultSha256=sha(output),
            ForecastTraceSha256=sha(Path(str(output) + ".choices.json.gz")),
            Result=json.loads(output.read_text(), parse_float=Decimal)))
        # The exact compact input is retained: original monetary decimals are
        # never converted through Python binary floats.
    sources = {str(p): sha(p) for root in (Path("src/Mxm.Core"), Path("src/Mxm.Replay"))
               for p in sorted(root.glob("*.cs"))}
    write(out / "source-manifest.json", sources)
    write(out / "summary.json", dict(Study=STUDY, Scenarios=records, OriginalLabels=30205,
        DotnetSdk=subprocess.check_output([dotnet, "--version"], text=True).strip(),
        CoreDllSha256=sha(native.parent / "Mxm.Core.dll"), ReplayDllSha256=sha(native),
        SourceManifestSha256=sha(out / "source-manifest.json"),
        Objective=objective,NewRegisteredAdaptiveRules=1, OfficialCtraderOptimizationExecuted=False,
        PortfolioEvaluated=False, OriginalPoliciesReplayed=0, BrokerRequests=0,
        Orders=0, CloudActivated=False, ExposedDevelopment=True, IndependentConfirmation=False))
    print("NATIVE_PREQUENTIAL_AUTHENTIC_SOURCE_EVALUATION_COMPLETE", 30205, flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--archives", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--dotnet", default="dotnet")
    parser.add_argument("--objective", choices=("MAGNITUDE_REGRET", "ECONOMIC_REGRET"), default="MAGNITUDE_REGRET")
    args = parser.parse_args()
    evaluate(args.archives, args.out, args.dotnet, args.objective)
