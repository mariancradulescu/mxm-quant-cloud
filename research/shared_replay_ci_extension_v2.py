"""Shared PR technical checks; main workflows and original commands remain unchanged."""
import json, os, re, subprocess, time
from pathlib import Path
BASE = "442774f33dfde7fbafb34eddc33e51ccce5b206e"
SPEC = json.loads("[{\"path\":\".github/workflows/owner-pav1-risk-marginal.yml\",\"sha\":\"299b73982f93ce360806263978318fa0bad699fd\",\"paths\":[\"research/monetary_pav1_risk_marginal_1.json\",\"research/owner_pav1_risk_marginal.py\",\"research/test_pav1_risk_marginal.py\",\"src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs\",\"src/Mxm.Replay/Program.cs\",\"src/Mxm.Core/NativeEconomicMechanisms.cs\",\"src/Mxm.Core/NativeEurDevelopmentProfile.cs\",\".github/workflows/owner-pav1-risk-marginal.yml\"],\"commands\":[\"python -m pip install -r research/requirements.txt\",\"python -m research.owner_pav1_risk_marginal check\",\"dotnet build src/Mxm.Replay -c Release\",\"python -m unittest research.test_pav1_risk_marginal research.test_pav1_market_time -v\"]},{\"path\":\".github/workflows/owner-pav1-normalized-transition.yml\",\"sha\":\"0ae4fd6c32b28783089a3308f42aee846765969c\",\"paths\":[\"research/monetary_pav1_normalized_transition_1.json\",\"research/owner_pav1_normalized_transition.py\",\"research/test_pav1_normalized_transition.py\",\"src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs\",\"src/Mxm.Replay/Program.cs\",\"src/Mxm.Core/NativeEconomicMechanisms.cs\",\"src/Mxm.Core/NativeEurDevelopmentProfile.cs\",\".github/workflows/owner-pav1-normalized-transition.yml\"],\"commands\":[\"python -m pip install -r research/requirements.txt\",\"python -m research.owner_pav1_normalized_transition check\",\"dotnet build src/Mxm.Replay -c Release\",\"python -m unittest research.test_pav1_normalized_transition research.test_pav1_market_time -v\"]},{\"path\":\".github/workflows/owner-pav1-funded-calibration.yml\",\"sha\":\"05f554558f5ea3f804506fc3bb422b29fb04e82e\",\"paths\":[\"research/monetary_pav1_funded_calibration_1.json\",\"research/owner_pav1_funded_calibration.py\",\"research/test_pav1_funded_calibration.py\",\"src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs\",\"src/Mxm.Replay/Program.cs\",\"src/Mxm.Core/NativeEconomicMechanisms.cs\",\"src/Mxm.Core/NativeEurDevelopmentProfile.cs\",\".github/workflows/owner-pav1-funded-calibration.yml\"],\"commands\":[\"python -m pip install -r research/requirements.txt\",\"python -m research.owner_pav1_funded_calibration check\",\"dotnet build src/Mxm.Replay -c Release\",\"python -m unittest research.test_pav1_funded_calibration research.test_pav1_market_time -v\"]},{\"path\":\".github/workflows/owner-pav1-archive-feedback.yml\",\"sha\":\"bfc9072b61d8b84fe9f2285063f73ec6f96d52f8\",\"paths\":[\"research/monetary_pav1_archive_feedback_1.json\",\"research/owner_pav1_archive_feedback.py\",\"research/test_pav1_archive_feedback.py\",\"src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs\",\"src/Mxm.Replay/Program.cs\",\"src/Mxm.Core/NativeEconomicMechanisms.cs\",\"src/Mxm.Core/NativeEurDevelopmentProfile.cs\",\".github/workflows/owner-pav1-archive-feedback.yml\"],\"commands\":[\"python -m pip install -r research/requirements.txt\",\"python -m research.owner_pav1_archive_feedback check\",\"dotnet build src/Mxm.Replay -c Release\",\"python -m unittest research.test_pav1_archive_feedback research.test_pav1_funded_calibration research.test_pav1_market_time -v\"]},{\"path\":\".github/workflows/owner-pav1-asymmetric-path.yml\",\"sha\":\"3ec8fda08ffe5142f897fe428b5f5cc11e401bee\",\"paths\":[\"research/monetary_pav1_asymmetric_path_1.json\",\"research/owner_pav1_asymmetric_path.py\",\"src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs\",\"src/Mxm.Replay/Program.cs\",\"src/Mxm.Core/NativeEconomicMechanisms.cs\",\"src/Mxm.Core/NativeEurDevelopmentProfile.cs\",\".github/workflows/owner-pav1-asymmetric-path.yml\"],\"commands\":[\"python -m pip install -r research/requirements.txt\",\"python -m research.owner_pav1_asymmetric_path check\",\"dotnet build src/Mxm.Replay -c Release\",\"python -m unittest research.test_pav1_market_time -v\"]},{\"path\":\".github/workflows/owner-family-marginal-hold-close.yml\",\"sha\":\"02b03b8c14abe923e8fd0c7c3cca1741a8eb4516\",\"paths\":[\"research/monetary_family_marginal_hold_close_1.json\",\"research/owner_family_marginal_hold_close.py\",\"src/Mxm.Replay/IntegratedEconomicReplay.Pav1MarketTime.cs\",\"src/Mxm.Replay/Program.cs\",\"src/Mxm.Core/NativeEconomicMechanisms.cs\",\"src/Mxm.Core/NativeEurDevelopmentProfile.cs\",\".github/workflows/owner-family-marginal-hold-close.yml\"],\"commands\":[\"python -m pip install -r research/requirements.txt\",\"python -m research.owner_family_marginal_hold_close check\",\"dotnet build src/Mxm.Replay -c Release\",\"python -m unittest research.test_pav1_market_time -v\"]}]")
SHARED = {".github/workflows/owner-shared-replay-pr-v2.yml", "research/shared_replay_ci_extension_v2.py"}
def git(*args):
    return subprocess.check_output(["git", *args])
NET10 = "f7d2ef62da5f8ba7a0190b1b6d5df17656f38fe8"
MIGRATED_BLOBS = {"owner-pav1-risk-marginal.yml":"f5e49140606ede9ec04b97f90d7d5a4d9b50a544","owner-pav1-normalized-transition.yml":"d56dac99a4a796382c6c4a42839520d819986518","owner-pav1-funded-calibration.yml":"f3061fb62032dbe18c57f6edf553c3d5cd91db41","owner-pav1-archive-feedback.yml":"f18ce21394154e433264edb66c33fc204e31e477","owner-pav1-asymmetric-path.yml":"bf34c0f5cd4e9d6515e8ef36a879d9fc2c665da1","owner-family-marginal-hold-close.yml":"25d4fa347b28558399218b30180e13aea9c0102e"}
GATE = "github.head_ref != 'development/net10-native-foundation-20261207' && !(github.event_name == 'push' && contains(github.event.head_commit.message, 'Merge pull request #878 '))".encode()
ORIGINAL_PUSH = b"    if: github.event_name == 'push' && github.ref == 'refs/heads/main' && github.actor == 'mariancradulescu'"
def verify_migrated(item):
    path = item["path"]
    original = git("show", BASE + ":" + path)
    assert git("rev-parse", BASE + ":" + path).decode().strip() == item["sha"], path
    trigger = re.search(rb"^  pull_request:\n    paths: \[([^\n]+)\]\n", original, flags=re.M)
    assert trigger and re.findall(r"'([^']+)'", trigger.group(1).decode()) == item["paths"], path
    technical = original.split(b"\n  technical:\n", 1)[1]
    technical = re.split(rb"\n  [a-zA-Z_][\w-]*:\n", technical)[0]
    assert [line[13:].decode() for line in technical.splitlines() if line.startswith(b"      - run: ")] == item["commands"], path
    removed, count = re.subn(rb"^  pull_request:\n    paths: \[[^\n]+\]\n", b"", original, flags=re.M)
    assert count == 1, path
    assert removed.count(b"dotnet-version: '8.0.x'") == 2, path
    assert removed.count(b"\n  technical:\n") == 1 and removed.count(ORIGINAL_PUSH) == 1, path
    migrated = removed.replace(b"dotnet-version: '8.0.x'", b"dotnet-version: '10.0.404'")
    migrated = migrated.replace(b"\n  technical:\n", b"\n  technical:\n    if: >-\n      ${{ " + GATE + b" }}\n")
    migrated = migrated.replace(ORIGINAL_PUSH, b"    if: >-\n      ${{ (" + ORIGINAL_PUSH[len(b"    if: "):] + b") && (" + GATE + b") }}")
    assert git("rev-parse", NET10 + ":" + path).decode().strip() == MIGRATED_BLOBS[Path(path).name], path
    assert git("show", NET10 + ":" + path) == migrated, path
    assert Path(path).read_bytes() == migrated, path
    print("INTEGRITY_OK", path, item["sha"], MIGRATED_BLOBS[Path(path).name], flush=True)

def main():
    changed = set(git("diff", "--name-only", os.environ["PR_BASE_SHA"], "HEAD").decode().splitlines())
    selected = []
    for item in SPEC:
        verify_migrated(item)
        if changed & (set(item["paths"]) | SHARED):
            selected.append(item)
    assert selected, "shared workflow fired without matched source paths"
    commands = list(dict.fromkeys([selected[0]["commands"][0]] + [x["commands"][1] for x in selected] + [selected[0]["commands"][2]] + [x["commands"][3] for x in selected]))
    timings = []
    for cmd in commands:
        start = time.monotonic()
        result = subprocess.run(cmd.split(), check=False)
        timings.append({"command": cmd, "seconds": time.monotonic()-start, "returncode": result.returncode})
        Path("shared-replay-pr-v2-timing.json").write_text(json.dumps({"selected": [x["path"] for x in selected], "timings": timings}, indent=2))
        result.check_returncode()
if __name__ == "__main__":
    main()
