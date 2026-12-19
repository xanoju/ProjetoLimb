"""Protect Core, research, saves and historical reports; disclose the auxiliary capture loss."""
from pathlib import Path
import json, hashlib
from datetime import datetime, timezone
root=Path(__file__).resolve().parents[1];out=root/"PrivateReview/ReferenceChoreography"
before=json.loads((out/"preservation-before.json").read_text())
checks=[]
def digest(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
def check(group,p,expected):
    checks.append(dict(group=group,path=str(p),expected=expected.lower(),actual=digest(p) if p.is_file() else None))
for row in json.loads((root/"Reports/ResearchBaseline.json").read_text(encoding="utf-8-sig")):
    check("research",root.parent/"limbus-analysis"/row["path"],row["sha256"])
old=json.loads((root/"Reports/COIN_DIRECTOR_PRESERVATION.json").read_text(encoding="utf-8-sig"))
for row in old["checks"]:
    p=row["path"].replace("\\","/")
    if p.startswith(("Core/","Data/","Tests/","DuelTests/","Game/Scenes/")) and not p.startswith("Data/Animation/"):
        check("protected_core_data_tests_scenes",root/p,row["before"])
for row in before["files"]:
    p=row["path"].replace("\\","/")
    check("before_backup",Path(before["backup"])/p,row["sha256"])
    if p.startswith(("Reports/","TestResults/")):check("previous_phase_reports_results",root/p,row["sha256"])
older_backup=Path(json.loads((root/"Reports/Duel20/PRESERVATION.json").read_text())["backup"])
for folder in ["Reports","TestResults/CoinDirector"]:
    for p in (older_backup/folder).rglob("*"):
        if p.is_file():check("earlier_reports_results",root/p.relative_to(older_backup),digest(p))
check("save",Path(before["normalSave"]),before["normalSaveSha256"])
check("reference_video",Path(before["referencePath"]),before["referenceSha256"])
check("prior_godot_mp4",root/"PrivateReview/SimultaneousClash/simultaneous-clash-godot.mp4",before["priorGodotVideoSha256"])
old_video=json.loads((root/"PrivateReview/SimultaneousClash/video-validation.json").read_text())
check("prior_godot_avi",root/old_video["source"]["path"],old_video["source"]["sha256"])
changed=[c for c in checks if c["actual"]!=c["expected"]]
result={"utc":datetime.now(timezone.utc).isoformat(),"protectedChecksPassed":not changed,
    "allHistoricalAuxiliariesPreserved":False,
    "knownException":{"folder":"PrivateReview/SimultaneousClash/Video","filesWrittenByFirstCapture":41,
      "reason":"PowerShell single-item string splatted into characters, so extra output selector was not recognized.",
      "repair":"Typed string[]; new auxiliary evidence relocated to ReferenceChoreography/Video.",
      "oldAuxiliariesRecovered":False,"note":"PrivateReview/SimultaneousClash/Video/RECOVERY_NOTE.md"},
    "counts":{g:sum(c["group"]==g for c in checks) for g in sorted({c["group"] for c in checks})},
    "changes":changed,"checks":checks}
(out/"preservation-verification.json").write_text(json.dumps(result,indent=2)+"\n",encoding="utf-8")
print(json.dumps({k:v for k,v in result.items() if k!="checks"},indent=2))
raise SystemExit(0 if not changed else 1)
