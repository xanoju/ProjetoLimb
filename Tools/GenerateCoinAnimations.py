"""Author original, provisional choreography as data. Never edits combat definitions."""
import json
from pathlib import Path

root = Path(__file__).resolve().parents[1]
data = {"version": 1, "effects": ["diagonal", "horizontal", "vertical", "thrust", "guard_arc", "crescent", "burst"],
        "audio": ["metal", "heavy", "hollow", "break"],
        "beats": {"default": .05, "SkillsPrepared": .32, "ClashStarted": .4, "ExchangeStarted": .18,
                  "ExchangeResolved": .48, "CoinDestroyed": .3, "ClashWon": .58, "AttackStarted": .24,
                  "SkillEnded": .04, "RoundPrepared": .3, "BattleEnded": .7, "ClashDraw": .58,
                  "ExchangeChoreography": .78, "Recovery": .58},
        "actors": {actor: {"height": 280, "pivotX": .5, "pivotY": 1, "clearance": 8} for actor in ["player", "enemy"]},
        "skills": [], "clips": []}
# Each row is [normalized time, x, y, angle radians, scaleY, pose, trail].
motions = {
 "head_1": ("Corte diagonal avançando", "diagonal", .78, [[0,0,0,-.16,1,2,0],[.2,-22,0,-.22,1,2,0],[.5,105,-8,.15,1,1,1],[.75,78,0,.08,1,1,.5],[1,42,0,.02,1,1,0]]),
 "head_2": ("Ascendente com salto", "vertical", .92, [[0,0,0,-.1,1,1,0],[.2,20,22,-.25,.78,2,0],[.5,110,-95,.1,1.08,1,1],[.75,82,-52,.18,1,1,.4],[1,48,-6,0,1,1,0]]),
 "head_3": ("Avanço baixo e corte horizontal", "horizontal", .82, [[0,0,0,.05,1,1,0],[.2,-18,22,-.1,.65,2,0],[.5,162,10,.25,.8,1,1],[.75,105,8,.1,.9,1,.5],[1,52,0,.04,1,1,0]]),
 "tail_a": ("Recuo e aparo em arco", "guard_arc", .68, [[0,0,0,0,1,1,0],[.2,-58,0,-.3,.94,2,0],[.5,-10,8,-.2,.9,2,1],[.75,16,3,.02,1,1,.3],[1,12,0,0,1,1,0]]),
 "tail_b": ("Finta agachada e estocada curta", "thrust", .74, [[0,0,0,0,1,1,0],[.2,18,27,-.12,.62,2,0],[.5,80,18,.28,.75,1,1],[.75,42,10,.1,.9,1,.35],[1,24,0,.03,1,1,0]]),
 "finisher": ("Salto final e corte em crescente", "crescent", 1.18, [[0,0,0,0,1,1,0],[.18,50,-90,-.5,1.05,1,.1],[.48,175,-42,.4,1.1,1,1],[.65,115,15,.25,.8,1,.6],[.82,65,0,.05,1,1,.2],[1,0,0,0,1,0,0]])
}
def clip(prefix, suffix, color):
    label, effect, duration, frames = motions[suffix]
    # FAST CLASH: move at roll onset, one committed stroke, brief follow-through.
    # Timing is the user's presentation target, not an official native measurement.
    if suffix != "finisher":
        opening, windup, strike, follow, settle = frames
        def at(row, t): return [t, *row[1:]]
        frames = [at(windup, 0), at(strike, .5), at(strike, .54), at(follow, .72), at(settle, 1)]
        duration = round(duration * .45, 6)
    else:
        # Each skill already owns its finisher clip. Give its final contact a readable hold.
        if prefix == "attack2":
            label, effect = "Martelo final vertical", "vertical"
            frames = [[0,0,0,0,1,1,0],[.18,-28,-25,-.32,1.05,2,.1],[.48,145,17,.32,.82,1,1],[.65,115,15,.22,.88,1,.6],[.82,65,0,.04,1,1,.2],[1,0,0,0,1,0,0]]
        elif prefix == "attack3":
            label, effect = "Estocada final azul", "burst"
            frames = [[0,0,0,0,1,1,0],[.18,-50,24,-.12,.80,2,.1],[.48,185,10,.24,.85,1,1],[.65,130,8,.14,.90,1,.6],[.82,65,0,.04,1,1,.2],[1,0,0,0,1,0,0]]
        elif prefix == "sentinel_pressure":
            label, effect = "Varredura final de ferro", "horizontal"
            frames = [[0,0,0,0,1,1,0],[.18,-40,0,-.24,1,2,.1],[.48,140,5,.29,.94,1,1],[.65,110,4,.18,.96,1,.6],[.82,55,0,.04,1,1,.2],[1,0,0,0,1,0,0]]
        elif prefix == "sentinel_crusher":
            label, effect = "Queda final do cutelo", "vertical"
            frames = [[0,0,0,0,1,1,0],[.18,15,-65,-.35,1.06,2,.1],[.48,150,22,.34,.78,1,1],[.65,120,17,.22,.85,1,.6],[.82,50,0,.03,1,1,.2],[1,0,0,0,1,0,0]]
        duration = .60
        frames = [frames[0], frames[1], frames[2], [.52, *frames[2][1:]], *frames[3:]]
    result = {"id": prefix + "_" + suffix, "label": label, "provisional": True, "effect": effect,
              "audio": "heavy" if suffix == "finisher" else "hollow" if color == "blue" else "metal", "color": color,
              "sections": {}, "keys": []}
    def section(name, start, dur, keys):
        markers = {"impact": round(start+dur*.48, 6), "transition": round(start+dur*.88, 6)} if name == "Finisher" else {
            "reveal": round(start+dur*.10, 6), "contact" if name == "Clash" else "impact": round(start+dur*.5, 6), "transition": round(start+dur*.88, 6)}
        result["sections"][name] = {"start": start, "end": round(start+dur, 6), "markers": markers}
        for t, x, y, angle, sy, pose, trail in keys:
            result["keys"].append({"time": round(start+t*dur, 6), "x": x, "y": y, "angle": angle,
                                   "scaleX": 1, "scaleY": sy, "pose": pose, "trail": trail,
                                   "camera": round(trail * (.26 if name == "Finisher" else .18 if name == "Attack" else .02), 3)})
    if suffix == "finisher": section("Finisher", 0, duration, frames)
    else:
        clash = [[t,round(x*.28,2),round(y*.3,2),round(a*.5,3),1+(sy-1)*.3,p,tr] for t,x,y,a,sy,p,tr in frames]
        section("Clash", 0, .28, clash)
        section("Attack", .4, duration, frames)
    return result
def skill(id, prefix, label, count, color, finisher=True):
    suffixes = [f"head_{i}" for i in range(1, min(count, 3)+1)] + ["tail_a"] + (["tail_b"] if count > 1 else [])
    if finisher: suffixes.append("finisher")
    data["clips"].extend(clip(prefix, suffix, color) for suffix in suffixes)
    profiles = {
        "quick_cut": (.12,1.05,.20,.40,350,420,335,72,420,1,.70),
        "heavy_blow": (.20,1.15,.24,.48,365,430,345,95,340,1.25,.85),
        "last_breath": (.16,1.08,.18,.40,345,410,330,62,460,.85,.85),
        "iron_rain": (.14,1.05,.20,.42,355,420,335,74,410,1,.72),
        "crusher": (.22,1.20,.26,.48,370,435,350,100,330,1.3,.85),
        "iron_guard": (.18,.95,.20,.45,360,420,340,45,310,.7,.45)
    }
    keys = ["preparationSeconds","rollSeconds","reactionSeconds","recoverySeconds","contactDistance","separationDistance","attackDistance","knockbackDistance","approachSpeed","reactionIntensity","microMotionScale"]
    choreography = dict(zip(keys, profiles[id]))
    choreography.update({"preparationSeconds":0, "rollSeconds":.15, "reactionSeconds":.05, "recoverySeconds":.10,
                         "clashSection":"Clash", "attackSection":"Attack", "contactMarker":"contact", "revealMarker":"contact", "strongKnockbackMultiplier":1.3})
    data["skills"].append({"skillId": id, "label": label, "blendSeconds": .025, "clash": choreography,
        "coins": [{"originalIndex": i, "heads": f"{prefix}_head_{(i-1)%3+1}", "tails": f"{prefix}_tail_{'a' if i%2 else 'b'}"} for i in range(1,count+1)],
        "finisher": prefix+"_finisher" if finisher else None,
        "connections": [{"from": 1, "to": 3, "blendSeconds": .025, "offsetX": 8, "offsetY": 0}] if count >= 3 else []})
skill("quick_cut", "attack1", "ATTACK 1 · CORTE RÁPIDO", 3, "gold")
skill("heavy_blow", "attack2", "ATTACK 2 · GOLPE PESADO", 2, "gold")
skill("last_breath", "attack3", "ATTACK 3 · ÚLTIMO SUSPIRO", 3, "blue")
skill("iron_rain", "sentinel_pressure", "CHUVA DE FERRO", 3, "red")
skill("crusher", "sentinel_crusher", "RUPTURA DE AÇO", 2, "red")
skill("iron_guard", "sentinel_guard", "GUARDA DE FERRO", 1, "blue", False)
data["beats"]["Recovery"] = .18
out = root / "Data/Animation/duel-animations.json"
out.parent.mkdir(parents=True, exist_ok=True)
out.write_text(json.dumps(data, ensure_ascii=False, indent=2)+"\n", encoding="utf-8")
print(f"Wrote {len(data['clips'])} clips, {len(data['skills'])} mappings. Attack 1: exactly six principal clips.")
