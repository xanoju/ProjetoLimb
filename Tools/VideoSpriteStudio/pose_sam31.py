"""Local SAM 3.1 adapter over the installed ComfyUI runtime, without using its server."""
import contextlib
import hashlib
import json
import math
import os
import platform
import sys
import time
from importlib.metadata import version
from pathlib import Path
from uuid import uuid4

from pose_sam import RIG, atomic_json, digest, driver_free_mib, local_image, parsed_prompts, progress, read_image

DEFAULT_COMFY = Path("C:/Users/User/AppData/Local/Comfy-Desktop/ComfyUI-Installs/ComfyUI (1)/ComfyUI")
DEFAULT_WEIGHT = Path("E:/Confyui/ComfyUI-Nunchaku/ComfyUI-Nunchaku/ComfyUI-Easy-Install/ComfyUI/models/checkpoints/sam3.1_multiplex_fp16.safetensors")
MODEL = "SAM 3.1 · Multiplex"
# Keep the legacy cache namespace across reporting-only changes. Bump when inference changes.
CACHE_ALGORITHM = "8f977a678c789494d0514d147f3c725c199c267a50fd0a855872ed05b9d2ec06"


def environment():
    root = Path(os.getenv("VSS_POSE_SAM31_COMFY_ROOT", str(DEFAULT_COMFY))).resolve()
    weights = Path(os.getenv("VSS_POSE_SAM31_CHECKPOINT", str(DEFAULT_WEIGHT))).resolve()
    node_file = root / "comfy_extras" / "nodes_sam3.py"
    if not node_file.is_file():
        raise ValueError("Configure VSS_POSE_SAM31_COMFY_ROOT para uma instalação com SAM3 Detect.")
    if not weights.is_file() or weights.suffix.lower() != ".safetensors":
        raise ValueError("Configure VSS_POSE_SAM31_CHECKPOINT com o checkpoint SAM 3.1 local autorizado.")
    runtime = RIG / "sam31-runtime"
    runtime.mkdir(parents=True, exist_ok=True)
    os.environ.update({"HF_HUB_OFFLINE": "1", "TRANSFORMERS_OFFLINE": "1", "PYTORCH_JIT": "0",
                       "TRITON_CACHE_DIR": str(runtime / "triton"), "TORCHINDUCTOR_CACHE_DIR": str(runtime / "inductor"),
                       "TORCH_HOME": str(runtime / "torch"), "HF_HOME": str(runtime / "huggingface")})
    sys.dont_write_bytecode = True
    sys.path.insert(0, str(root))
    return weights, runtime, node_file


def decode_prompt(model, tensor, points, box, guide):
    import numpy as np
    import torch
    import torch.nn.functional as functional
    import comfy.model_management as management
    import comfy.utils

    management.load_model_gpu(model)
    device = management.get_torch_device()
    dtype = model.model.get_dtype()
    _, h, w, _ = tensor.shape
    inputs = comfy.utils.common_upscale(tensor.movedim(-1, 1), 1008, 1008, "bilinear", crop="disabled").to(device=device, dtype=dtype)
    kwargs = {}
    if points:
        kwargs["point_inputs"] = {
            "point_coords": torch.tensor([[[x * 1008 / w, y * 1008 / h] for x, y, _ in points]], dtype=dtype, device=device),
            "point_labels": torch.tensor([[int(positive) for _, _, positive in points]], dtype=torch.int32, device=device)
        }
    if box is not None:
        x0, y0, x1, y1 = box
        kwargs["box_inputs"] = torch.tensor([[[x0 * 1008 / w, y0 * 1008 / h], [x1 * 1008 / w, y1 * 1008 / h]]], dtype=dtype, device=device)
    if guide is not None:
        logits = torch.from_numpy(np.where(guide, 10, -10).astype(np.float32))[None, None]
        kwargs["mask_inputs"] = functional.interpolate(logits, size=(1008, 1008), mode="bilinear", align_corners=False).to(device=device, dtype=dtype)
    logits = model.model.diffusion_model.forward_segment(inputs, **kwargs)
    return functional.interpolate(logits.float(), size=(h, w), mode="bilinear", align_corners=False)[0, 0].cpu().numpy() > 0


def run(request):
    progress("Verificando motor local")
    weights, runtime, node_file = environment()
    start = time.perf_counter()
    all_instances = bool(request.get("all_instances", False))
    threshold = max(0.15, min(0.95, float(request.get("threshold", 0.5))))
    max_instances = max(1, min(32, int(request.get("max_instances", 24))))
    if not request.get("probe"):
        progress("Preparando imagem e instruções")
        file = local_image(request["image"])
        image = read_image(file)
        names, points, box, seed = parsed_prompts(request, image.width, image.height)
        seed_image = read_image(seed) if seed else None
        if seed_image is not None and seed_image.size != image.size:
            raise ValueError("A máscara guia precisa usar o canvas do sprite.")
        weight_stat = weights.stat()
        key_payload = {
            "image": digest(file), "names": names, "points": points, "box": box, "seed": digest(seed) if seed else None,
            "weights": [str(weights), weight_stat.st_size, weight_stat.st_mtime_ns], "node": digest(node_file),
            "torch": version("torch"), "worker": CACHE_ALGORITHM,
        }
        if all_instances or abs(threshold - 0.5) >= 1e-6:
            key_payload.update({"all_instances": all_instances, "threshold": round(threshold, 4), "max_instances": max_instances, "multi_cond_v2": True})
        key = hashlib.sha256(json.dumps(key_payload, sort_keys=True).encode()).hexdigest()
        cache = RIG / "sam31-cache" / (key + ".json")
        progress("Verificando cache de máscaras")
        if cache.is_file():
            try:
                entry = json.loads(cache.read_text(encoding="utf-8"))
                if all(digest(local_image(mask["file"])) == mask["sha256"] for mask in entry["masks"]):
                    progress("RESULTADO RECUPERADO DO CACHE")
                    return {**entry, "cached": True, "elapsed_s": round(time.perf_counter() - start, 3)}
            except (OSError, KeyError, TypeError, ValueError):
                pass
    progress("Verificando Python, dependências e GPU")
    try:
        import numpy as np
        import torch
        import comfy.sd
        import folder_paths
        from PIL import Image
        from comfy_extras.nodes_sam3 import SAM3_Detect
    except (ImportError, OSError) as error:
        raise RuntimeError(f"Runtime local do SAM 3.1 indisponível ({error}). Verifique o Python do ambiente ComfyUI.") from error

    folder_paths.set_temp_directory(str(runtime))
    folder_paths.set_user_directory(str(runtime))
    folder_paths.set_output_directory(str(runtime))
    folder_paths.set_input_directory(str(runtime))
    if not torch.cuda.is_available():
        raise RuntimeError("O runtime instalado do SAM 3.1 precisa de CUDA.")
    free, total = (value // 2**20 for value in torch.cuda.mem_get_info())
    driver_free = driver_free_mib() if torch.cuda.device_count() == 1 else None
    budget = max(0, min(free, driver_free if driver_free is not None else free) - 512)
    status = {"model": MODEL, "device": "cuda", "python": platform.python_version(), "torch": torch.__version__,
              "torch_cuda": torch.version.cuda, "checkpoint_bytes": weights.stat().st_size, "free_vram_mib": free,
              "total_vram_mib": total, "driver_free_vram_mib": driver_free, "allocator_budget_mib": budget, "can_start": budget >= 3000}
    if request.get("probe"):
        return status

    if not status["can_start"]:
        raise RuntimeError(f"Orçamento de VRAM no momento: {budget} MiB. Aguarde a GPU ficar livre para iniciar o SAM 3.1.")
    torch.cuda.set_per_process_memory_fraction(min(1, budget / total))
    torch.cuda.reset_peak_memory_stats()
    inference_start = time.perf_counter()
    result = []
    folder = RIG / "sam31-results" / uuid4().hex
    folder.mkdir(parents=True, exist_ok=False)
    with torch.inference_mode():
        progress("Carregando modelo SAM 3.1")
        model, clip, *_ = comfy.sd.load_checkpoint_guess_config(str(weights), output_vae=False, output_clip=any(names))
        if model is None or type(model.model.model_config).__name__ != "SAM31":
            raise ValueError("O runtime não reconheceu o checkpoint como SAM 3.1 Multiplex.")
        progress("Preparando imagem para o modelo")
        rgb = Image.new("RGB", image.size, (230, 230, 230))
        rgb.paste(image.convert("RGB"), mask=image.getchannel("A"))
        tensor = torch.from_numpy(np.asarray(rgb, dtype=np.float32) / 255)[None]
        alpha = np.asarray(image.getchannel("A"))
        for i, name in enumerate(names):
            candidate, score = None, None
            if name:
                progress(f"Preparando instrução: {name}")
                if clip is None:
                    raise RuntimeError("O checkpoint SAM 3.1 não forneceu seu encoder de texto.")
                cond = clip.encode_from_tokens_scheduled(clip.tokenize(name), show_pbar=False)
                if all_instances and cond and isinstance(cond[0][1], dict):
                    cond[0][1]["sam3_multi_cond"] = [{
                        "cond": cond[0][0],
                        "attention_mask": cond[0][1].get("attention_mask"),
                        "max_detections": max_instances,
                    }]
                bounds = None
                if box is not None:
                    x0, y0, x1, y1 = box
                    bounds = {"x": x0, "y": y0, "width": x1 - x0, "height": y1 - y0}
                progress(f"Analisando imagem e identificando {name}")
                masks, boxes = SAM3_Detect.execute(model, tensor, conditioning=cond, bboxes=bounds,
                                                   threshold=threshold, refine_iterations=1, individual_masks=True).result
                if all_instances and not points and seed is None and len(masks):
                    raw_candidates = []
                    score_list = boxes[0] if (boxes and boxes[0]) else []
                    for k in range(len(masks)):
                        m_bool = (masks[k].float().cpu().numpy() > .5) & (alpha > 0)
                        if int(m_bool.sum()) < 16:
                            continue
                        sc = float(score_list[k]["score"]) if k < len(score_list) and "score" in score_list[k] else 0.0
                        raw_candidates.append((sc, m_bool))
                    raw_candidates.sort(key=lambda item: item[0], reverse=True)
                    kept = []
                    for sc, m_bool in raw_candidates:
                        duplicate = False
                        for _, prev_bool in kept:
                            inter = int(np.logical_and(m_bool, prev_bool).sum())
                            union = int(np.logical_or(m_bool, prev_bool).sum())
                            if union > 0 and (inter / union) > 0.85:
                                duplicate = True
                                break
                        if not duplicate:
                            kept.append((sc, m_bool))
                            if len(kept) >= max_instances:
                                break
                    progress("Gerando máscaras")
                    for j, (sc, included) in enumerate(kept):
                        rgba = np.full((image.height, image.width, 4), 255, dtype=np.uint8)
                        rgba[:, :, 3] = np.where(included, alpha, 0)
                        output = Image.fromarray(rgba)
                        path = folder / f"mask-{i+1}-{j+1}.png"
                        output.save(path)
                        result.append({
                            "name": f"{name} #{j+1}" if len(kept) > 1 else name,
                            "score": round(sc, 4) if math.isfinite(sc) else None,
                            "file": str(path),
                            "bounds": output.getchannel("A").getbbox(),
                            "sha256": digest(path),
                        })
                    progress("Partes analisadas", i + 1, len(names))
                    continue
                if len(masks):
                    candidate = masks[0].float().cpu().numpy() > .5
                    if boxes and boxes[0]:
                        score = float(boxes[0][0]["score"])
            if points or seed is not None or (box is not None and candidate is None):
                guide = np.asarray(seed_image.getchannel("A")) > 127 if seed_image is not None else candidate
                if guide is not None or box is not None or any(p[2] for p in points):
                    progress("Refinando a região marcada")
                    candidate = decode_prompt(model, tensor, points, box, guide)
                    # The detector score belongs to the text candidate, before refinement.
                    score = None
            progress("Gerando máscara")
            if candidate is not None:
                included = candidate & (alpha > 0)
                if included.any():
                    rgba = np.full((image.height, image.width, 4), 255, dtype=np.uint8)
                    rgba[:, :, 3] = np.where(included, alpha, 0)
                    output = Image.fromarray(rgba)
                    path = folder / f"mask-{i+1}.png"
                    output.save(path)
                    result.append({"name": name or "Máscara SAM", "score": round(score, 4) if score is not None and math.isfinite(score) else None,
                                   "file": str(path), "bounds": output.getchannel("A").getbbox(), "sha256": digest(path)})
            progress("Partes analisadas", i + 1, len(names))
    progress("Finalizando máscaras e cache")
    elapsed = round(time.perf_counter() - start, 3)
    status.update({"masks": result, "cached": False, "elapsed_s": elapsed, "original_elapsed_s": elapsed,
                   "inference_s": round(time.perf_counter() - inference_start, 3),
                   "peak_allocated_mib": round(torch.cuda.max_memory_allocated() / 2**20),
                   "peak_reserved_mib": round(torch.cuda.max_memory_reserved() / 2**20)})
    cache.parent.mkdir(parents=True, exist_ok=True)
    atomic_json(cache, status)
    return status


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    try:
        with contextlib.redirect_stdout(sys.stderr):
            request = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
            result = run(request)
        print(json.dumps({"ok": True, **result}, ensure_ascii=False, allow_nan=False))
    except Exception as error:
        import traceback
        traceback.print_exc(file=sys.stderr)
        print(json.dumps({"ok": False, "error": str(error)}, ensure_ascii=False))
        sys.exit(1)
