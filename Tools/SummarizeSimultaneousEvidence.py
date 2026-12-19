from pathlib import Path
from datetime import datetime, timezone
import json

root=Path(__file__).resolve().parents[1]
folder=root/"PrivateReview/SimultaneousClash"
scenarios=[]
for mode in ("GUI","Video"):
    results=folder/mode/"results.json"
    if not results.exists():
        continue
    status=json.loads(results.read_text(encoding="utf-8-sig"))
    if not status["passed"]:
        raise RuntimeError(f"{mode} has not passed")
    for result in status["evidence"]:
        name=result["fixture"]
        d=json.loads((folder/mode/(name+"-evidence.json")).read_text(encoding="utf-8-sig"))
        frames=d["frames"]
        groups={}
        for e in d["syncEvents"]:
            groups.setdefault(e["Timeline"],[]).append(e)
        spread=[]
        latency=[]
        for events in groups.values():
            for kind in ("SpinStarted","FaceRevealed"):
                times=[e["ObservedTime"] for e in events if e["Kind"]==kind]
                spread.append(max(times)-min(times))
            latency.extend(abs(e["ObservedTime"]-e["LogicalTime"]) for e in events if e["Kind"]=="FaceRevealed")
        starts=[t for t in d["trace"] if t["Kind"]=="ExchangeMotionStarted"]
        ends=[t for t in d["trace"] if t["Kind"]=="ExchangeMotionCompleted"]
        roots=[{"exchange":s["Exchange"],"winner":next(e["Actor"] for e in d["events"] if e["Kind"]=="ExchangeResolved" and e["Exchange"]==s["Exchange"]),
                "playerBefore":s["PlayerX"],"enemyBefore":s["EnemyX"],"playerAfter":e["PlayerX"],"enemyAfter":e["EnemyX"]} for s,e in zip(starts,ends)]
        scenarios.append({"mode":mode,"fixture":name,"exchanges":len(groups),"renderedFrames":len(frames),
            "sharedClockMaxSpreadSeconds":max(spread),"maxMarkerSamplingOffsetSeconds":max(latency),
            "minSpriteGap":min(f["Enemy"]["Bounds"]["Left"]-f["Player"]["Bounds"]["Right"] for f in frames),
            "minWorldLeft":min(f["Player"]["Bounds"]["Left"] for f in frames),
            "maxWorldRight":max(f["Enemy"]["Bounds"]["Right"] for f in frames),
            "minScreenLeft":min(720+(f["Player"]["Bounds"]["Left"]-f["CameraCenter"])*f["CameraZoom"] for f in frames),
            "maxScreenRight":max(720+(f["Enemy"]["Bounds"]["Right"]-f["CameraCenter"])*f["CameraZoom"] for f in frames),
            "spinTransformsIdentical":all(len({c["HorizontalScale"] for c in f["Coins"] if c["Spinning"]})<=1 for f in frames if f["Timeline"]),
            "roots":roots})
report={"utc":datetime.now(timezone.utc).isoformat(),"scenarios":scenarios}
(folder/"render-validation-summary.json").write_text(json.dumps(report,indent=2)+"\n",encoding="utf-8")
print(json.dumps(report,indent=2))
