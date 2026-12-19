"""Read-only audit of the explicitly authorized portable ComfyUI instance."""
import datetime
import hashlib
import importlib.metadata
import json
import pathlib
import shutil
import subprocess
import sys
import urllib.request

ACTIVE = pathlib.Path(r"D:\ComfyUI-Easy-Install-Windows\ComfyUI-Easy-Install\ComfyUI")
CENTRAL = pathlib.Path(r"E:\Confyui\ComfyUI-Nunchaku\ComfyUI-Nunchaku\ComfyUI-Easy-Install\ComfyUI\models")
RUN = pathlib.Path(sys.argv[1])
NODE = ACTIVE / "custom_nodes/ComfyUI-RMBG"

def sha(path):
    h = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(4 * 1024 * 1024), b""):
            h.update(chunk)
    return h.hexdigest()

def save(name, value):
    with (RUN / name).open("x", encoding="utf-8") as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)

def listing(path, recursive=False):
    if not path.exists():
        return {"path": str(path), "exists": False}
    items = path.rglob("*") if recursive else path.iterdir()
    return {"path": str(path), "exists": True, "files": [
        {"relative": str(p.relative_to(path)), "size": p.stat().st_size,
         "directory": p.is_dir(), "symlink": p.is_symlink(),
         "resolved": str(p.resolve()) if p.is_symlink() else None}
        for p in sorted(items) if recursive and p.is_file() or not recursive
    ]}

metadata = {"verified_at": datetime.datetime.now(datetime.timezone.utc).isoformat(),
            "python": sys.executable, "python_version": sys.version,
            "active": str(ACTIVE), "central": str(CENTRAL)}
versions = {}
for package in ("torch", "torchvision", "transformers", "numpy", "onnxruntime", "onnxruntime-gpu",
                "timm", "safetensors", "huggingface-hub", "Pillow", "opencv-python", "einops",
                "scipy", "PyYAML", "kornia", "accelerate"):
    try:
        versions[package] = importlib.metadata.version(package)
    except importlib.metadata.PackageNotFoundError:
        versions[package] = None
metadata["dependencies"] = versions
git = {}
for label, args in (("commit", ["rev-parse", "HEAD"]), ("status", ["status", "--short"]),
                    ("tags", ["tag", "--points-at", "HEAD"]),
                    ("last_commit", ["log", "-1", "--format=%H%n%cs%n%s"])):
    r = subprocess.run(["git", "-C", str(NODE), *args], capture_output=True, text=True)
    git[label] = {"exit_code": r.returncode, "stdout": r.stdout.strip(), "stderr": r.stderr.strip()}
metadata["node_git"] = git
save("installation-before.json", metadata)
node_files = []
for p in NODE.rglob("*"):
    if p.is_file() and ".git" not in p.parts and "__pycache__" not in p.parts and p.suffix not in (".safetensors", ".bin", ".pth", ".pt"):
        node_files.append({"relative": str(p.relative_to(NODE)), "size": p.stat().st_size, "sha256": sha(p)})
save("node-files-before.json", node_files)
save("models-before.json", {"d_rmbg": listing(ACTIVE / "models/RMBG"),
      "birefnet": listing(CENTRAL / "birefnet", True),
      "background_removal": listing(CENTRAL / "background_removal", True),
      "rmbg": listing(CENTRAL / "rmbg", True), "RMBG": listing(CENTRAL / "RMBG", True)})
backups = RUN / "before"
backups.mkdir(exist_ok=True)
for name in ("extra_model_paths.yaml", "main.py", "folder_paths.py"):
    source = ACTIVE / name
    if source.exists():
        shutil.copy2(source, backups / name)
for name in ("py/AILab_BiRefNet.py", "py/AILab_RMBG.py", "requirements.txt", "pyproject.toml", "LICENSE"):
    source = NODE / name
    dest = backups / ("node-" + source.name)
    shutil.copy2(source, dest)
for name, url in (("system_stats", "http://127.0.0.1:8188/system_stats"),
                  ("object_info", "http://127.0.0.1:8188/object_info"),
                  ("queue", "http://127.0.0.1:8188/queue")):
    with urllib.request.urlopen(url, timeout=15) as response:
        data = json.load(response)
    save(name + "-before.json", data)
    if name == "system_stats":
        print(json.dumps({"system": data}, ensure_ascii=False))
    elif name == "queue":
        print(json.dumps({"queue": data}, ensure_ascii=False))
    else:
        wanted = {key: value for key, value in data.items() if key in ("BiRefNetRMBG", "RMBG", "LoadImage", "SaveImage", "MaskToImage")}
        save("target-schemas-before.json", wanted)
        print(json.dumps({"registered_targets": list(wanted), "total_nodes": len(data)}))
print(json.dumps(metadata, ensure_ascii=False, indent=2))
print(json.dumps({"node_files_hashed": len(node_files), "e_birefnet": listing(CENTRAL / "birefnet", True),
                  "d_rmbg": listing(ACTIVE / "models/RMBG")}, ensure_ascii=False, indent=2))
