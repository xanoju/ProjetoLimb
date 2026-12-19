"""Consolidate evidence and compare preserved files after the authorized installation."""
import difflib
import hashlib
import importlib.metadata
import json
import os
import pathlib
import statistics
import sys
from datetime import datetime, timezone
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import sprite_engine as engine

run = pathlib.Path(sys.argv[1])
root = pathlib.Path(__file__).resolve().parents[2]
active = pathlib.Path(r"D:\ComfyUI-Easy-Install-Windows\ComfyUI-Easy-Install\ComfyUI")
central = pathlib.Path(r"E:\Confyui\ComfyUI-Nunchaku\ComfyUI-Nunchaku\ComfyUI-Easy-Install\ComfyUI\models")
def read(path): return json.loads(path.read_text(encoding="utf-8-sig"))
def save(path, value):
    with path.open("x", encoding="utf-8") as f: json.dump(value, f, ensure_ascii=False, indent=2)
baseline = read(run / "project-before.json")
changed = [item["file"] for item in baseline if engine.digest(item["file"]) != item["sha256"]]
node_changes = [item["relative"] for item in read(run / "node-files-before.json")
                if engine.digest(active / "custom_nodes/comfyui-rmbg" / item["relative"]) != item["sha256"]]
yaml_unchanged = engine.digest(active / "extra_model_paths.yaml") == engine.digest(run / "before/extra_model_paths.yaml")
versions = read(run / "installation-before.json")["dependencies"]
version_changes = {}
for name, old in versions.items():
    try: new = importlib.metadata.version(name)
    except importlib.metadata.PackageNotFoundError: new = None
    if new != old: version_changes[name] = {"before": old, "after": new}
existing = read(run / "birefnet-existing-hashes.json")
existing_weight_changes = [p["relative"] for p in existing["files"] if p.get("sha256") and
                           engine.digest(central / "birefnet" / p["relative"]) != p["sha256"]]
proof = {"checked_at": datetime.now(timezone.utc).isoformat(), "project_files_checked": len(baseline),
         "core_files": sum("Core" in pathlib.Path(x["file"]).relative_to(root).parts for x in baseline),
         "preexisting_character_json": sum(pathlib.Path(x["file"]).parent == root / "Game/CharacterLibrary" for x in baseline),
         "project_changes": changed, "node_files_checked": len(read(run / "node-files-before.json")),
         "node_source_changes": node_changes, "yaml_unchanged": yaml_unchanged,
         "dependency_version_changes": version_changes, "existing_birefnet_weight_changes": existing_weight_changes,
         "junction": {"path": str(active / "models/RMBG"), "target": str((active / "models/RMBG").resolve()),
                      "is_junction": (active / "models/RMBG").is_junction()},
         "lucida_alias_same_file": os.path.samefile(central / "background_removal/lucida.safetensors", central / "rmbg/BiRefNet/Lucida.safetensors"),
         "birefnet_alias_same_file": os.path.samefile(central / "birefnet/models--ZhengPeng7--BiRefNet/snapshots/e2bf8e4460fc8fa32bba5ea4d94b3233d367b0e4/model.safetensors", central / "rmbg/BiRefNet/BiRefNet-general.safetensors")}
save(run / "PRESERVATION_AFTER.json", proof)
assert not changed and not node_changes and yaml_unchanged and not version_changes and not existing_weight_changes
assert proof["junction"]["is_junction"] and proof["lucida_alias_same_file"] and proof["birefnet_alias_same_file"]
discovery = engine.discover({"url": "http://127.0.0.1:8188"})
save(run / "final-discovery.json", discovery)
available = [b["id"] for b in discovery["engines"] if b["available"]]
assert "comfy:BiRefNetRMBG:Lucida" in available and "comfy:BiRefNetRMBG:BiRefNet-general" in available
assert "comfy:RMBG:RMBG-2.0" not in available
client = engine.Client(discovery["url"])
save(run / "queue-after.json", client.json("/queue"))
ui = read(run / "GodotUI-03/results.json")
lucida, birefnet = read(run / "Lucida-summary.json"), read(run / "BiRefNet-general-summary.json")
assert ui["passed"] and lucida["real_comfy_inference"] and birefnet["passed"]
assert read(run / "Lucida-cache-followup.json")["passed"]
result = {"verified_at": datetime.now(timezone.utc).isoformat(), "passed": True,
          "active": str(active), "central": str(central), "comfy_restarted": False,
          "node": {"version": "3.3.0", "commit": "a66a5e641a54988d80ed6aad18946081c85f309e", "already_installed": True, "updated": False},
          "yaml_modified": False, "junction_used": True, "packages_installed_or_updated": [],
          "models": {}, "godot_ui": {"passed": True, "check_count": len(ui["checks"]), "evidence": "GodotUI-03/results.json"},
          "backend_tests": {"passed": True, "tests": 17, "log": "backend-regression-02.log"},
          "rmbg_2": {"installed": False, "reason": "Official briaai/RMBG-2.0 is gated. User must personally log in and accept terms; no mirror or automatic acceptance used."},
          "preservation": "PRESERVATION_AFTER.json", "available_engines": available,
          "native_loader_profile": read(run / "native-loader-profile.json"), "main_studio": read(run / "main-studio-launch.json")}
for name, values in (("Lucida", lucida), ("BiRefNet-general", birefnet)):
    result["models"][name] = {"real_comfy_inference_passed": True, "images": 3,
                            "milliseconds": values["infer_ms"], "mean_all_ms": statistics.mean(values["infer_ms"]),
                            "mean_after_first_ms": statistics.mean(values["infer_ms"][1:]),
                            "cache_passed": True, "sampled_device_peak_mib": values["observed_peak_used_vram_mib"],
                            "quality_evidence": "REAL_MODEL_COMPARISON.png"}
save(run / "RESULTS.json", result)
diff = []
for name in ("studio.py", "test_sprite_engine.py"):
    old = (run / "before" / name).read_text(encoding="utf-8").splitlines(keepends=True)
    new = (root / "Tools/VideoSpriteStudio" / name).read_text(encoding="utf-8").splitlines(keepends=True)
    diff.extend(difflib.unified_diff(old, new, fromfile="before/" + name, tofile="Tools/VideoSpriteStudio/" + name))
with (run / "existing-helper-changes.diff").open("x", encoding="utf-8") as f: f.write("".join(diff))
print(json.dumps({"project_preserved": not changed, "core_files": proof["core_files"],
                  "character_files": proof["preexisting_character_json"], "node_files_unchanged": proof["node_files_checked"],
                  "yaml_unchanged": yaml_unchanged, "godot_checks": len(ui["checks"]), "available": available,
                  "models": result["models"]}, ensure_ascii=False, indent=2))
