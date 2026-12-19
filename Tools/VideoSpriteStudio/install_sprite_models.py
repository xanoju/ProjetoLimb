"""Explicit installation approved for the named E: model store; never installs packages."""
import argparse
import hashlib
import json
import os
import pathlib
import shutil
import time
import urllib.request

CENTRAL = pathlib.Path(r"E:\Confyui\ComfyUI-Nunchaku\ComfyUI-Nunchaku\ComfyUI-Easy-Install\ComfyUI\models")
REVISION = "6cbedc9722652dc9a3df91dd871f0c4f3334e922"
LUCIDA_SHA256 = "2f1aa6913426537d4b93dd5f7138ae5c6664e99abda98c95f3d5b9101283e7d5"
LUCIDA_SIZE = 884878856
BIREFNET_SHA256 = "9ab37426bf4de0567af6b5d21b16151357149139362e6e8992021b8ce356a154"

def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()

def new_json(path, value):
    with path.open("x", encoding="utf-8") as f:
        json.dump(value, f, ensure_ascii=False, indent=2)

def download(run):
    destination = CENTRAL / "background_removal/lucida.safetensors"
    destination.parent.mkdir(parents=True, exist_ok=True)
    if destination.exists():
        if sha(destination) != LUCIDA_SHA256:
            raise RuntimeError("An existing Lucida file has different content; refusing to replace it.")
        print("Official Lucida already present; no download.", flush=True)
        return
    partial = destination.with_name(".lucida-" + run.name + ".part")
    offset = partial.stat().st_size if partial.exists() else 0
    request = urllib.request.Request(f"https://huggingface.co/egeorcun/lucida/resolve/{REVISION}/model.safetensors",
                                     headers={"Range": f"bytes={offset}-"} if offset else {})
    start = time.monotonic()
    with urllib.request.urlopen(request, timeout=45) as response:
        if offset and response.status != 206:
            raise RuntimeError("Server did not honor resume range; existing partial file preserved.")
        mode = "ab" if offset else "xb"
        with partial.open(mode) as stream:
            count, last_report = offset, offset
            while block := response.read(8 * 1024 * 1024):
                stream.write(block)
                count += len(block)
                if count - last_report >= 128 * 1024 * 1024:
                    print(json.dumps({"downloaded_bytes": count, "expected_bytes": LUCIDA_SIZE}), flush=True)
                    last_report = count
    actual = sha(partial)
    if partial.stat().st_size != LUCIDA_SIZE or actual != LUCIDA_SHA256:
        raise RuntimeError("Official weight size/hash differs; partial preserved and not installed.")
    if destination.exists():
        raise RuntimeError("Destination appeared during download; refusing replacement.")
    partial.rename(destination)
    provenance = {"repository": "egeorcun/lucida", "revision": REVISION, "source_file": "model.safetensors",
                  "release": "v7 published general-purpose; not experimental m35", "license": "MIT",
                  "sha256": actual, "size": LUCIDA_SIZE, "seconds": time.monotonic()-start,
                  "local_file": str(destination)}
    new_json(run / "lucida-download.json", provenance)
    new_json(destination.with_suffix(".PROVENANCE.json"), provenance)
    license_path = run / "lucida-LICENSE"
    if license_path.is_file():
        license_destination = destination.with_suffix(".LICENSE.txt")
        with license_destination.open("xb") as stream:
            stream.write(license_path.read_bytes())
    print(json.dumps(provenance, indent=2), flush=True)

def links(run):
    lucida = CENTRAL / "background_removal/lucida.safetensors"
    existing = CENTRAL / "birefnet/models--ZhengPeng7--BiRefNet/snapshots/e2bf8e4460fc8fa32bba5ea4d94b3233d367b0e4/model.safetensors"
    if sha(lucida) != LUCIDA_SHA256 or sha(existing) != BIREFNET_SHA256:
        raise RuntimeError("Model identity changed; no aliases created.")
    target = CENTRAL / "rmbg/BiRefNet"
    if target.exists():
        raise RuntimeError("Loader destination already exists; inspect before modifying it.")
    target.mkdir(parents=True)
    files = []
    for name in ("birefnet.py", "BiRefNet_config.py", "config.json"):
        source = run / "sources/1038lab--BiRefNet" / name
        destination = target / name
        content = source.read_bytes()
        if name == "birefnet.py":
            # Match exactly the normalization performed by the existing node on first load.
            # Only this new private loader copy is affected; cached source files stay intact.
            content = content.decode("utf-8").replace("from .BiRefNet_config", "from BiRefNet_config").replace(
                "attn = attn.view(B_ // nW, nW, self.num_heads, N, N) + mask.unsqueeze(1).unsqueeze(0)",
                "attn = attn.view(B_ // nW, nW, self.num_heads, N, N) + mask.to(attn.dtype).unsqueeze(1).unsqueeze(0)"
            ).encode("utf-8")
            if os.linesep == "\r\n":
                content = content.replace(b"\r\n", b"\n").replace(b"\n", b"\r\n")
        with destination.open("xb") as stream:
            stream.write(content)
        files.append({"file": str(destination), "sha256": sha(destination), "source_sha256": sha(source), "source": str(source), "kind": "new small loader file; node's own first-load normalization"})
    for source, name in ((lucida, "Lucida.safetensors"), (existing, "BiRefNet-general.safetensors")):
        destination = target / name
        os.link(source, destination)
        if not os.path.samefile(source, destination):
            raise RuntimeError("Hard-link identity check failed.")
        files.append({"file": str(destination), "sha256": sha(destination), "source": str(source), "kind": "NTFS hard link; no duplicate weight data"})
    provenance = {"loader_repository": "1038lab/BiRefNet", "loader_revision": "4d000788a9698c7f8d67c8c6ce2b40c768f5b909",
                  "lucida_repository": "egeorcun/lucida", "lucida_revision": REVISION,
                  "birefnet_repository": "ZhengPeng7/BiRefNet", "birefnet_revision": "e2bf8e4460fc8fa32bba5ea4d94b3233d367b0e4",
                  "node_code_not_modified": True, "files": files}
    new_json(target / "SPRITE_ENGINE_PROVENANCE.json", provenance)
    new_json(run / "model-aliases.json", provenance)
    print(json.dumps(provenance, indent=2), flush=True)

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("operation", choices=("download-lucida", "prepare-loader"))
    parser.add_argument("run", type=pathlib.Path)
    args = parser.parse_args()
    (download if args.operation == "download-lucida" else links)(args.run.resolve())
