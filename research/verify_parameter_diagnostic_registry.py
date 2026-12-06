import json
from pathlib import Path
p=json.loads(Path("research/parameter-diagnostic-registry.json").read_text())
assert len({r["Id"] for r in p["Parameters"]})==len(p["Parameters"])
for row in p["Parameters"]:
    file=Path(row["File"]);assert file.is_file(),row["Id"]
    if "Literal" in row:assert row["Literal"] in file.read_text(),row["Id"]
print("OWNER_PARAMETER_INVENTORY_SOURCE_BINDINGS",len(p["Parameters"]))
