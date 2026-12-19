"""Bridge prepared Pose & Rig frames into the Video to Sprite export contract."""
import hashlib
import json
import math
from pathlib import Path
from uuid import uuid4

from PIL import Image

ROOT = Path(__file__).resolve().parents[2]
RIG = ROOT / "PrivateReview" / "PoseRigStudio"
READY = ROOT / "Game" / "Animations" / "Ready"


def contained(path):
    path = Path(path).resolve()
    if not path.is_relative_to(RIG.resolve()):
        raise ValueError("O arquivo derivado precisa estar na pasta do Pose & Rig Studio.")
    return path


def verified_png(path, digest):
    path = contained(path)
    if path.suffix.lower() != ".png" or len(digest) != 64:
        raise ValueError("Arquivo ou hash da pose inválido.")
    with path.open("rb") as file:
        if hashlib.file_digest(file, "sha256").hexdigest() != digest:
            raise ValueError("O PNG derivado da pose foi alterado. Exporte novamente a partir do rig.")
        file.seek(0)
        with Image.open(file) as image:
            if image.mode != "RGBA" or not all(1 <= x <= 4096 for x in image.size):
                raise ValueError("A pose precisa ser um PNG RGBA de até 4096 × 4096 px.")
            if image.getchannel("A").getbbox() is None:
                raise ValueError("A pose está inteiramente transparente.")
            return image.copy()


def derived_image(metadata, size, target_origin):
    image = verified_png(metadata["file"], metadata["sha256"])
    if image.size == size:
        return image, False
    w, h = size
    scale = min(w / image.width, h / image.height)
    inner = (max(1, round(image.width * scale)), max(1, round(image.height * scale)))
    origin = metadata.get("origin", [.5, .85])
    if not isinstance(origin, list) or len(origin) != 2 or not all(isinstance(x, (float, int)) and math.isfinite(x) and 0 <= x <= 1 for x in origin):
        raise ValueError("Âncora da pose inválida.")
    offset = tuple(max(0, min(extent - fitted, round(anchor * extent - old * fitted)))
                   for extent, fitted, anchor, old in zip(size, inner, target_origin, origin))
    fitted = Image.new("RGBA", size)
    fitted.paste(image.resize(inner, Image.Resampling.LANCZOS), offset)
    return fitted, True


def package(request, export_images, publish_ready):
    index = contained(request["frames"])
    if index.stat().st_size > 1024 * 1024:
        raise ValueError("Manifesto de frames inválido.")
    data = json.loads(index.read_text(encoding="utf-8-sig"))
    if data.get("version") != 1 or data.get("kind") != "threadbound-pose-frames":
        raise ValueError("Formato de pose desconhecido.")
    w, h = int(data["width"]), int(data["height"])
    frames = data["frames"]
    if not frames or not 1 <= w <= 4096 or not 1 <= h <= 4096:
        raise ValueError("Canvas ou quantidade de frames inválidos.")
    if w * h * len(frames) > 64_000_000:
        raise ValueError("A sequência PNG foi salva. Para criar sheet, GIF e APNG, reduza duração ou FPS, ou trabalhe em um canvas menor.")
    images, durations = [], []
    for frame in frames:
        name = frame["file"]
        if Path(name).name != name:
            raise ValueError("O frame precisa estar junto ao manifesto.")
        image = verified_png(index.parent / name, frame["sha256"])
        if image.size != (w, h) or not isinstance(frame["duration_ms"], int) or not 1 <= frame["duration_ms"] <= 60000:
            raise ValueError("Canvas ou duração do frame inválido.")
        images.append(image)
        durations.append(frame["duration_ms"])
    manifest = {
        "version": 1, "kind": "video-sprite-animation", "sprite_size": [w, h],
        "origin": data.get("origin", [.5, .85]), "fps": 1000 * len(frames) / sum(durations), "speed": 1,
        "impact_frame": -1, "loop": bool(data["loop"]), "source_sha256": data["source_sha256"],
        "mode": "preserve", "recipe_sha256": hashlib.sha256(index.read_bytes()).hexdigest(), "source": {"files": []},
        "frames": [{"duration_ms": duration, "source_index": i, "root_motion": [0.0, 0.0]} for i, duration in enumerate(durations)],
    }
    ident = "pose-rig-" + uuid4().hex
    ready = request.get("ready") is True
    destination = READY / ident if ready else index.parent / "export"
    exported = export_images(manifest, images, destination)
    apng = destination / "preview.apng"
    images[0].save(apng, format="PNG", save_all=True, append_images=images[1:], duration=durations,
                   loop=0 if manifest["loop"] else 1, disposal=0, blend=0)
    exported["apng"] = str(apng)
    if ready:
        exported.update(publish_ready(destination, request))
    return exported
