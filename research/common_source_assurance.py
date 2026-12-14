"""Run the preserved protocol checks once after a common C# source change."""
import argparse
import json
from pathlib import Path
import subprocess
import sys


def main():
    root = Path(__file__).resolve().parents[1]
    plan = json.loads((root / "research/common-source-assurance-v1.json").read_text())
    parser = argparse.ArgumentParser()
    parser.add_argument("--contract", choices=sorted(plan.get("ContractChecks", {})))
    args = parser.parse_args()
    checks = plan["ProtocolChecks"] if args.contract is None else plan["ContractChecks"][args.contract]
    if not checks:
        raise ValueError("COMMON_SOURCE_CONTRACT_CHECKS_EMPTY")
    count = 0
    for argv in checks:
        if (argv[:2] != ["python", "-m"] or
            not (argv[2] == "unittest" and all(x.startswith("research.test_") for x in argv[3:]) or
                 argv[2].startswith("research.owner_") and argv[3:] == ["check"])):
            raise ValueError("COMMON_SOURCE_PROTOCOL_COMMAND_NOT_REGISTERED")
        subprocess.run([sys.executable, *argv[1:]], cwd=root, stdin=subprocess.DEVNULL, check=True)
        count += 1
    print("COMMON_SOURCE_RETAINED_PROTOCOL_CHECKS=" + str(count))


if __name__ == "__main__":
    main()
