"""New audit namespace; snapshot every existing research/report/capture before edits."""
from pathlib import Path
from datetime import datetime, timezone
import hashlib,json,shutil
root=Path(__file__).resolve().parents[1]
run="FastClash-"+datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
out=root/"PrivateReview"/run; backup=root/".preservation"/run
if out.exists() or backup.exists():raise RuntimeError("Audit namespace already exists")
protected=[]
def digest(p):
    with p.open("rb") as f:return hashlib.file_digest(f,"sha256").hexdigest()
for folder in [root/"PrivateReview",root/"Reports",root/"TestResults",root.parent/"limbus-analysis"]:
    for p in sorted(folder.rglob("*")):
        if p.is_file():protected.append({"path":str(p),"bytes":p.stat().st_size,"sha256":digest(p)})
out.mkdir();backup.mkdir()
modified=[]
for folder in ["Presentation","Game/Scripts","Data/Animation","SimultaneousClashTests","CoinDirectorTests"]:
    for p in (root/folder).rglob("*"):
        if p.is_file() and not any(x in {"bin","obj"} for x in p.relative_to(root).parts):modified.append(p)
modified.append(root/"Tools/GenerateCoinAnimations.py")
for p in modified:
    dest=backup/p.relative_to(root);dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(p,dest)
core=[{"path":str(p),"sha256":digest(p)} for p in (root/"Core").rglob("*.cs") if not any(x in {"obj","bin"} for x in p.relative_to(root).parts)]
core.append({"path":str(root/"Data/Duel/duel.json"),"sha256":digest(root/"Data/Duel/duel.json")})
save=root/".tools/appdata/Godot/app_userdata/Threadbound - Expedition Zero/expedition.json"
baseline={"run":run,"utc":datetime.now(timezone.utc).isoformat(),"backup":str(backup),"protected":protected,"core":core,
          "sources":[{"path":str(p.relative_to(root)),"sha256":digest(p)} for p in modified],
          "save":{"path":str(save),"sha256":digest(save) if save.exists() else None}}
(out/"preservation-before.json").write_text(json.dumps(baseline,indent=2)+"\n")
print(json.dumps({"run":run,"output":str(out),"protectedFiles":len(protected),"backupFiles":len(modified)}))
