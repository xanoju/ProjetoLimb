"""Small, real localhost-only Sprite Engine acceptance test. No model installs."""
import argparse
import hashlib
import json
import pathlib
import sys
import statistics
import threading
import time
import numpy as np
from PIL import Image
sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import sprite_engine as engine
import studio

def save(path, data):
    with path.open("x", encoding="utf-8") as stream:
        json.dump(data, stream, ensure_ascii=False, indent=2)

def fixtures(run):
    manifest = run / "fixtures.json"
    if manifest.exists():
        return engine.read(manifest)
    folder = run / "Fixtures"
    folder.mkdir()
    paladin = engine.read(studio.GAME / "CharacterLibrary/paladino_duelo.json")
    angel = next(a for a in paladin["animations"] if a["id"] == "angel_lance")["frames"][12]["sprite"]
    sources = [("paladin-white-armor", paladin["portrait"]),
               ("dark-knight-sword", "res://Art/Direction/knight-sheet/slash.png"),
               ("angel-wings-lance", angel)]
    entries = []
    for index, (name, resource) in enumerate(sources):
        source = studio.GAME / resource.removeprefix("res://")
        with Image.open(source) as image:
            image = image.convert("RGBA")
            bounds = image.getchannel("A").getbbox()
            if not bounds:
                raise RuntimeError("Empty fixture source.")
            image = image.crop(bounds)
            factor = min(448 / image.width, 448 / image.height)
            image = image.resize((max(1, round(image.width*factor)), max(1, round(image.height*factor))), Image.Resampling.LANCZOS)
            reference = Image.new("RGBA", (512, 512))
            reference.alpha_composite(image, ((512-image.width)//2, 480-image.height))
            reference_path = folder / (name + "-reference.png")
            reference.save(reference_path)
            background = Image.new("RGBA", reference.size, "white")
            background.alpha_composite(reference)
            path = folder / (name + ".png")
            background.save(path)
        entries.append({"source_index": index, "name": name, "file": str(path),
                        "reference": str(reference_path), "original_asset": str(source),
                        "original_sha256": engine.digest(source), "fixture_sha256": engine.digest(path)})
    data = {"frames": entries, "note": "New controlled white-background fixtures from existing project sprites; reference alpha is not manually labeled ground truth."}
    save(manifest, data)
    return data

def run_model(run, name):
    sources = fixtures(run)
    report = engine.discover({"url": "http://127.0.0.1:8188"})
    save(run / (name + "-discovery.json"), report)
    backend = next(b for b in report["engines"] if b["id"] == "comfy:BiRefNetRMBG:" + name)
    if not report["connected"] or report["busy"] or not backend["available"]:
        raise RuntimeError("Server busy/disconnected or backend unavailable; no inference submitted.")
    client = engine.Client(report["url"])
    samples, stop = [], threading.Event()
    def monitor():
        while not stop.is_set():
            try:
                stats = client.json("/system_stats", timeout=2)
                device = stats["devices"][0]
                samples.append({"time": time.time(), "used_vram_bytes": device["vram_total"]-device["vram_free"],
                                "torch_vram_total": device["torch_vram_total"], "torch_vram_free": device["torch_vram_free"]})
            except Exception as error:
                samples.append({"time": time.time(), "error_type": type(error).__name__})
            stop.wait(.3)
    thread = threading.Thread(target=monitor, daemon=True)
    thread.start()
    request = {"engine": backend["id"], "discovery": report, "frames": sources["frames"], "parameters": {}}
    started = time.perf_counter()
    try:
        result = engine.process(request)
    finally:
        stop.set()
        thread.join(timeout=3)
        save(run / (name + "-vram-samples.json"), samples)
    seconds = time.perf_counter()-started
    save(run / (name + "-result.json"), result)
    validation = []
    for entry in result["entries"]:
        reference = np.asarray(Image.open(sources["frames"][entry["source_index"]]["reference"]).convert("RGBA"))[:, :, 3]
        with Image.open(entry["mask_original"]) as mask_image, Image.open(entry["rgba_original"]) as rgba_image:
            mask = np.asarray(mask_image.convert("L"))
            rgba = np.asarray(rgba_image.convert("RGBA"))
            assert mask_image.size == rgba_image.size == (512, 512)
            assert rgba_image.mode == "RGBA" and mask.min() == 0 and mask.max() > 127
            assert np.array_equal(mask, rgba[:, :, 3])
            foreground, expected = mask > 127, reference > 127
            validation.append({"source_index": entry["source_index"], "mask_size": list(mask_image.size),
                               "rgba_mode": rgba_image.mode, "alpha_min": int(mask.min()), "alpha_max": int(mask.max()),
                               "partial_alpha_pixels": int(np.sum((mask > 0) & (mask < 255))),
                               "reference_alpha_iou": float(np.sum(foreground & expected)/max(1, np.sum(foreground | expected)))})
        prompt = entry.get("details", {}).get("prompt_id")
        if prompt:
            save(run / (name + "-history-" + str(entry["source_index"]) + ".json"), client.json("/history/" + prompt, timeout=10))
    assert all(engine.digest(pathlib.Path(f["file"])) == f["fixture_sha256"] for f in sources["frames"])
    assert all(engine.digest(pathlib.Path(f["original_asset"])) == f["original_sha256"] for f in sources["frames"])
    values = [s for s in samples if "used_vram_bytes" in s]
    summary = {"passed": len(result["entries"]) == 3 and not result["errors"], "model": name,
               "real_comfy_inference": any(not e["cached"] for e in result["entries"]), "cache_hits": sum(e["cached"] for e in result["entries"]),
               "total_seconds_including_validation": seconds, "images": validation,
               "infer_ms": [e["inference_ms"] for e in result["entries"]],
               "decode_ms": [e["decode_ms"] for e in result["entries"]],
               "baseline_used_vram_mib": values[0]["used_vram_bytes"]/2**20 if values else None,
               "observed_peak_used_vram_mib": max(v["used_vram_bytes"] for v in values)/2**20 if values else None,
               "observed_peak_torch_reserved_mib": max(v["torch_vram_total"] for v in values)/2**20 if values else None,
               "vram_note": "Sampled server/device totals, including other GPU clients; not an isolated allocator peak.",
               "load_time_note": "First uncached image includes model loading; no invasive instrumentation of the running server.",
               "errors": result["errors"], "proof": [{"loader_path": p, "resolved": str(pathlib.Path(p).resolve())} for p in backend["proof"]]}
    if summary["passed"]:
        repeat = engine.process(request)
        summary["cache_repeat_passed"] = len(repeat["entries"]) == 3 and all(e["cached"] for e in repeat["entries"]) and not repeat["errors"]
        save(run / (name + "-cache-repeat.json"), repeat)
        summary["passed"] = summary["passed"] and summary["cache_repeat_passed"]
    save(run / (name + "-summary.json"), summary)
    print(json.dumps(summary, ensure_ascii=False, indent=2), flush=True)
    return summary["passed"]

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("run", type=pathlib.Path)
    parser.add_argument("model", choices=("Lucida", "BiRefNet-general"))
    args = parser.parse_args()
    raise SystemExit(0 if run_model(args.run.resolve(), args.model) else 1)
