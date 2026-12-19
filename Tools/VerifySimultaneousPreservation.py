"""Read-only integrity checks against the preserved evidence and pre-change save."""
from pathlib import Path
import hashlib
import json
from datetime import datetime, timezone

root = Path(__file__).resolve().parents[1]
def digest(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest().upper()
before = json.loads((root / "Reports/Duel20/PRESERVATION.json").read_text(encoding="utf-8-sig"))
research = root.parent / "limbus-analysis"
checks = []
for row in json.loads((root / "Reports/ResearchBaseline.json").read_text(encoding="utf-8-sig")):
    p = research / row["path"]
    checks.append({"group": "research", "path": str(p), "unchanged": p.is_file() and digest(p) == row["sha256"].upper()})
old = json.loads((root / "Reports/COIN_DIRECTOR_PRESERVATION.json").read_text(encoding="utf-8-sig"))
for row in old["checks"]:
    path = row["path"].replace("\\", "/")
    if path.startswith(("Core/", "Data/", "Tests/", "DuelTests/", "Game/Scenes/")) and not path.startswith("Data/Animation/"):
        p = root / path
        checks.append({"group": "protected_core_data_tests_scenes", "path": path, "unchanged": p.is_file() and digest(p) == row["before"].upper()})
backup = Path(before["backup"])
for folder in ["Reports", "TestResults/CoinDirector"]:
    for p in (backup / folder).rglob("*"):
        if p.is_file():
            original = root / p.relative_to(backup)
            checks.append({"group": "prior_evidence", "path": str(original.relative_to(root)), "unchanged": original.is_file() and digest(original) == digest(p)})
save = root / ".tools/appdata/Godot/app_userdata/Threadbound - Expedition Zero/expedition.json"
save_after = digest(save)
passed = all(c["unchanged"] for c in checks) and save_after == before["normalSaveHash"]
result = {"passed": passed, "utc": datetime.now(timezone.utc).isoformat(), "saveBefore": before["normalSaveHash"], "saveAfter": save_after,
          "counts": {g: sum(c["group"] == g for c in checks) for g in sorted({c["group"] for c in checks})}, "checks": checks}
out = root / "TestResults/SimultaneousClash/preservation-verification.json"
out.write_text(json.dumps(result, indent=2)+"\n", encoding="utf-8")
print(json.dumps({k:v for k,v in result.items() if k != "checks"}, indent=2))
for c in checks:
    if not c["unchanged"]:
        print("CHANGED", c["path"])
raise SystemExit(0 if passed else 1)
