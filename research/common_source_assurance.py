"""Run the preserved protocol checks once after a common C# source change."""
import argparse
import ast
import json
import re
from pathlib import Path
import subprocess
import sys


def impacted_modules(root, changed):
    """Conservative transitive closure over resolvable local Python imports.
    Reports dynamic imports separately; never silently certifies full coverage."""
    directory=root/"research"
    modules={"research."+p.stem:p for p in directory.glob("*.py")}
    graph={};dynamic=set()
    for module,path in modules.items():
        edges=set()
        for node in ast.walk(ast.parse(path.read_text(encoding="utf-8"),filename=str(path))):
            if isinstance(node,ast.Import):
                edges.update(a.name for a in node.names if a.name in modules)
            elif isinstance(node,ast.ImportFrom):
                if node.level==1:
                    base="research"+("."+node.module if node.module else "")
                elif node.level==0:base=node.module or ""
                else:continue
                if base in modules:edges.add(base)
                edges.update(base+"."+a.name for a in node.names if base+"."+a.name in modules)
            elif isinstance(node,ast.Call):
                fn=node.func
                if isinstance(fn,ast.Name) and fn.id in ("__import__","exec","eval") or isinstance(fn,ast.Attribute) and fn.attr in ("import_module","spec_from_file_location"):
                    dynamic.add(module)
        graph[module]=edges
    affected=set(changed)
    if not affected<=set(modules):raise ValueError("COMMON_SOURCE_UNKNOWN_CONTRACT_MODULE")
    while True:
        extra={name for name,edges in graph.items() if edges&affected}-affected
        if not extra:break
        affected.update(extra)
    return dict(Modules=sorted(affected),Tests=sorted(m for m in affected if m.startswith("research.test_")),
        DirectTests=sorted(m for m,edges in graph.items() if m.startswith("research.test_") and edges&set(changed)),
        DynamicImportModules=sorted(dynamic),Exhaustive=False)

def registered_one_shot(workflow, registration):
    """Strict static contract for the existing single-file owner push pattern.
    Other workflow families require explicit adapters; no generic YAML claim."""
    push=workflow.split("\n  push:\n",1)
    if len(push)!=2: raise ValueError("ONE_SHOT_PUSH_MISSING")
    block=push[1].split("\npermissions:",1)[0]
    paths=re.findall(r"^    paths: \['(ops/[^']+)'\]$",block,re.M)
    scope=re.findall(r"""git diff --diff-filter=A --name-only "\$BEFORE" "\$GITHUB_SHA" \| grep -Fxq '(ops/[^']+)'""",workflow)
    condition="github.event_name == 'push' && github.ref == 'refs/heads/main' && github.actor == 'mariancradulescu' && github.actor_id == '322088485' && github.run_attempt == 1 && needs.technical.outputs.new_study == 'true'"
    technical=workflow.split("\n  technical:\n",1)
    evaluate=workflow.split("\n  evaluate:\n",1)
    technical_lines=technical[1].split("\n  evaluate:\n",1)[0].splitlines() if len(technical)==2 else []
    evaluate_lines=evaluate[1].split("\n  conserve:\n",1)[0].splitlines() if len(evaluate)==2 else []
    scope_line='          if [ "$GITHUB_EVENT_NAME" = push ] && [ "$GITHUB_REF" = refs/heads/main ] && git diff --diff-filter=A --name-only "$BEFORE" "$GITHUB_SHA" | grep -Fxq \''+registration+'\'; then'
    # Match the actual selected job's complete condition and scope command.
    # This is deliberately a strict adapter for this literal workflow family.
    if (paths!=[registration] or scope!=[registration] or
        "    branches: [main]" not in block.splitlines() or
        scope_line not in technical_lines or
        "    if: "+condition not in evaluate_lines or
        '          BEFORE: ' + '
        raise ValueError("ONE_SHOT_REGISTRATION_SCOPE")
    return registration


def one_shot_event(registration,event,ref,actor,actor_id,attempt,added):
    """Synthetic oracle for the registered scope; not a dispatch capability."""
    return (event=="push" and ref=="refs/heads/main" and actor=="mariancradulescu"
        and actor_id==322088485 and attempt==1 and registration in added)


def main():
    root = Path(__file__).resolve().parents[1]
    plan = json.loads((root / "research/common-source-assurance-v1.json").read_text())
    parser = argparse.ArgumentParser()
    parser.add_argument("--contract", choices=sorted(plan.get("ContractChecks", {})))
    args = parser.parse_args()
    checks = plan["ProtocolChecks"] if args.contract is None else plan["ContractChecks"][args.contract]
    if not checks:
        raise ValueError("COMMON_SOURCE_CONTRACT_CHECKS_EMPTY")
    if args.contract is not None:
        # Keep the verified suite; do not blindly execute undisposed tests
        # discovered through broad import chains or protected source scripts.
        impact=impacted_modules(root,plan.get("ContractRoots",{})[args.contract])
        registered={x for argv in checks if argv[2]=="unittest" for x in argv[3:]}
        impact["RegisteredTests"]=sorted(registered)
        impact["UnregisteredStaticTests"]=sorted(set(impact["Tests"])-registered)
        impact["UnregisteredDirectTests"]=sorted(set(impact["DirectTests"])-registered)
        print("COMMON_SOURCE_IMPACT "+json.dumps(impact,sort_keys=True),flush=True)
        if impact["UnregisteredStaticTests"]:raise ValueError("COMMON_SOURCE_UNREGISTERED_STATIC_TEST")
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
 + '{{ github.event.before }}' not in technical_lines or
        "    environment: mxm-r3-custody-v1" not in evaluate_lines or
        "            echo 'new_study=true' >> \"$GITHUB_OUTPUT\"" not in technical_lines or
        "            echo 'new_study=false' >> \"$GITHUB_OUTPUT\"" not in technical_lines):
        raise ValueError("ONE_SHOT_REGISTRATION_SCOPE")
    return registration


def one_shot_event(registration,event,ref,actor,actor_id,attempt,added):
    """Synthetic oracle for the registered scope; not a dispatch capability."""
    return (event=="push" and ref=="refs/heads/main" and actor=="mariancradulescu"
        and actor_id==322088485 and attempt==1 and registration in added)


def main():
    root = Path(__file__).resolve().parents[1]
    plan = json.loads((root / "research/common-source-assurance-v1.json").read_text())
    parser = argparse.ArgumentParser()
    parser.add_argument("--contract", choices=sorted(plan.get("ContractChecks", {})))
    args = parser.parse_args()
    checks = plan["ProtocolChecks"] if args.contract is None else plan["ContractChecks"][args.contract]
    if not checks:
        raise ValueError("COMMON_SOURCE_CONTRACT_CHECKS_EMPTY")
    if args.contract is not None:
        # Keep the verified suite; do not blindly execute undisposed tests
        # discovered through broad import chains or protected source scripts.
        impact=impacted_modules(root,plan.get("ContractRoots",{})[args.contract])
        registered={x for argv in checks if argv[2]=="unittest" for x in argv[3:]}
        impact["RegisteredTests"]=sorted(registered)
        impact["UnregisteredStaticTests"]=sorted(set(impact["Tests"])-registered)
        impact["UnregisteredDirectTests"]=sorted(set(impact["DirectTests"])-registered)
        print("COMMON_SOURCE_IMPACT "+json.dumps(impact,sort_keys=True),flush=True)
        if impact["UnregisteredStaticTests"]:raise ValueError("COMMON_SOURCE_UNREGISTERED_STATIC_TEST")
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
