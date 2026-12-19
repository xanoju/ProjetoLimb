"""Short-lived local SAM image worker. Uses an existing package and checkpoint offline."""
import contextlib
import hashlib
import importlib
import json
import math
import os
import platform
import shutil
import subprocess
import sys
import time
from pathlib import Path
from uuid import uuid4

ROOT = Path(__file__).resolve().parents[2]
RIG = ROOT / "PrivateReview" / "PoseRigStudio"
LOCAL_PACKAGE = Path("D:/ComfyUI-Easy-Install-Windows/ComfyUI-Easy-Install/ComfyUI/custom_nodes/comfyui-easy-sam3")
LOCAL_CHECKPOINT = Path("E:/Confyui/ComfyUI-Nunchaku/ComfyUI-Nunchaku/ComfyUI-Easy-Install/ComfyUI/models/sam3/sam3.pt")
MODEL_NAME = "SAM 3 Image"
CUDA_MARGIN_MIB = 512
MIN_BUDGET_MIB = 3700
# Keep the legacy cache namespace across reporting-only changes. Bump when inference changes.
CACHE_ALGORITHM = "182162f2f3b58a2a52fb73e3a9f8c2008f4b18ca53d1fae52333e5ba31373c91"


def progress(stage, done=None, total=None):
    event = {"stage": stage}
    if done is not None and total is not None:
        event.update(done=done, total=total)
    print(json.dumps(event, ensure_ascii=False), file=sys.stderr, flush=True)


def configure():
    progress("Verificando motor local")
    package = os.getenv("VSS_POSE_SAM_PACKAGE")
    if package or LOCAL_PACKAGE.is_dir():
        directory = Path(package) if package else LOCAL_PACKAGE
        if not (directory / "sam3" / "model_builder.py").is_file():
            raise ValueError("Informe a pasta que contém o pacote sam3 em VSS_POSE_SAM_PACKAGE.")
        sys.path.insert(0, str(directory.resolve()))
    weights = Path(os.getenv("VSS_POSE_SAM_CHECKPOINT", str(LOCAL_CHECKPOINT))).resolve()
    if not weights.is_file() or weights.suffix.lower() not in {".pt", ".safetensors"}:
        raise ValueError("Checkpoint SAM 3 local indisponível. Configure VSS_POSE_SAM_CHECKPOINT com um peso autorizado.")
    if "multiplex" in weights.name.lower() or "sam3.1" in weights.name.lower():
        raise ValueError("O checkpoint multiplex do SAM 3.1 usa a API de vídeo. Selecione um checkpoint compatível com o SAM 3 Image.")
    device = os.getenv("VSS_POSE_SAM_DEVICE", "cuda")
    if device not in {"cuda", "cpu"}:
        raise ValueError("VSS_POSE_SAM_DEVICE deve ser cuda ou cpu.")
    if device == "cpu":
        os.environ["CUDA_VISIBLE_DEVICES"] = "-1"
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["TRANSFORMERS_OFFLINE"] = "1"
    # Embedded Windows Python has bytecode-only stdlib modules. TorchScript
    # requests their source for the interactive predictor's Resize transform.
    os.environ["PYTORCH_JIT"] = "0"
    sys.dont_write_bytecode = True
    runtime = RIG / "sam-runtime"
    runtime.mkdir(parents=True, exist_ok=True)
    os.environ["TRITON_CACHE_DIR"] = str(runtime / "triton")
    os.environ["TORCHINDUCTOR_CACHE_DIR"] = str(runtime / "inductor")
    os.environ["TORCH_HOME"] = str(runtime / "torch")
    try:
        import torch
        builder = importlib.import_module("sam3.model_builder")
        processor = importlib.import_module("sam3.model.sam3_image_processor").Sam3Processor
    except (ImportError, OSError) as error:
        raise RuntimeError(f"Python SAM indisponível ({error}). Confira o ambiente local e VSS_POSE_SAM_PYTHON.") from error
    if device == "cuda" and not torch.cuda.is_available():
        raise RuntimeError("CUDA indisponível nesse Python. Use um ambiente SAM compatível.")
    free, total = torch.cuda.mem_get_info() if device == "cuda" else (0, 0)
    driver_free = driver_free_mib() if device == "cuda" and torch.cuda.device_count() == 1 else None
    available = min(int(free / 2**20), driver_free) if driver_free is not None else int(free / 2**20)
    budget = max(0, available - CUDA_MARGIN_MIB)
    status = {"model": MODEL_NAME, "device": device, "python": platform.python_version(), "torch": torch.__version__,
              "torch_cuda": torch.version.cuda, "checkpoint_bytes": weights.stat().st_size,
              "free_vram_mib": round(free / 2**20), "total_vram_mib": round(total / 2**20),
              "driver_free_vram_mib": driver_free, "allocator_budget_mib": budget,
              "can_start": device == "cpu" or budget >= MIN_BUDGET_MIB}
    return weights, torch, builder, processor, status


def driver_free_mib():
    utility = shutil.which("nvidia-smi")
    if not utility:
        return None
    try:
        output = subprocess.check_output([utility, "--query-gpu=memory.free", "--format=csv,noheader,nounits"],
                                         timeout=4, text=True, stderr=subprocess.DEVNULL,
                                         creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
        rows = output.strip().splitlines()
        return int(rows[0]) if len(rows) == 1 else None
    except (OSError, ValueError, subprocess.SubprocessError):
        return None


def local_image(file):
    path = Path(file).resolve()
    if not path.is_relative_to(RIG.resolve()) or path.suffix.lower() != ".png" or not path.is_file():
        raise ValueError("Informe um PNG preparado no Pose & Rig Studio.")
    return path


def read_image(path):
    from PIL import Image
    with Image.open(path) as image:
        if not all(1 <= size <= 4096 for size in image.size):
            raise ValueError("Imagem fora do tamanho suportado.")
        return image.convert("RGBA")


def parsed_prompts(request, width, height):
    text = request.get("text", "").strip()
    names = request.get("prompts", [text])
    if not isinstance(names, list) or not 1 <= len(names) <= 16 or not all(isinstance(n, str) and len(n) <= 80 for n in names):
        raise ValueError("Prompts de texto inválidos.")
    points = request.get("points", [])
    if not isinstance(points, list) or len(points) > 24:
        raise ValueError("Pontos inválidos.")
    for x, y, positive in points:
        if not (0 <= x < width and 0 <= y < height and isinstance(positive, bool)):
            raise ValueError("Ponto fora do canvas.")
    box = request.get("box")
    if box is not None:
        x0, y0, x1, y1 = box
        if not (0 <= x0 < x1 <= width and 0 <= y0 < y1 <= height):
            raise ValueError("Caixa fora do canvas.")
    seed = local_image(request["seed"]) if request.get("seed") else None
    if not any(names) and not any(p[2] for p in points) and box is None and seed is None:
        raise ValueError("Use texto, ponto positivo, caixa ou máscara guia.")
    return names, points, box, seed


def digest(file):
    with file.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def atomic_json(file, data):
    temporary = file.with_name(file.name + "." + uuid4().hex + ".tmp")
    temporary.write_text(json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False), encoding="utf-8")
    temporary.replace(file)


def grounding(processor, state, prompt, points, box):
    import numpy as np
    processor.reset_all_prompts(state)
    results = processor.set_text_prompt(prompt, state)
    if box is not None:
        w, h = state["original_width"], state["original_height"]
        x0, y0, x1, y1 = box
        results = processor.add_geometric_prompt([(x0 + x1) / (2 * w), (y0 + y1) / (2 * h),
                                                  (x1 - x0) / w, (y1 - y0) / h], True, state)
    scores = results["scores"].detach().float().cpu().numpy()
    if not len(scores):
        return None, None
    masks = results["masks"].detach().bool().cpu().numpy()[:, 0]
    rank = [float(score) + sum(2.0 if bool(masks[i, int(y), int(x)]) == positive else -2.0
                                for x, y, positive in points) for i, score in enumerate(scores)]
    best = int(np.argmax(rank))
    return masks[best], float(scores[best])


def interactive(model, state, points, box, prior):
    import numpy as np
    from PIL import Image
    coords = np.array([[x, y] for x, y, _ in points], dtype=np.float32) if points else None
    labels = np.array([int(p) for _, _, p in points], dtype=np.int32) if points else None
    mask_input = None
    if prior is not None:
        # The tracker accepts low-resolution logits at the prompt encoder size.
        size = model.inst_interactive_predictor.model.sam_prompt_encoder.mask_input_size
        mask = Image.fromarray(prior.astype("uint8") * 255).resize((size[1], size[0]), Image.Resampling.BILINEAR)
        mask_input = ((np.asarray(mask, dtype=np.float32) / 255 - .5) * 20)[None]
    masks, scores, _ = model.predict_inst(state, point_coords=coords, point_labels=labels,
                                          box=np.array(box, dtype=np.float32) if box else None,
                                          mask_input=mask_input, multimask_output=prior is None)
    rank = [float(score) + sum(2.0 if bool(masks[i, int(y), int(x)] > 0) == positive else -2.0
                                for x, y, positive in points) for i, score in enumerate(scores)]
    best = int(np.argmax(rank))
    return masks[best] > 0, float(scores[best])


def segment(request, weights, torch, builder, factory, status):
    import numpy as np
    from PIL import Image
    start = time.perf_counter()
    progress("Preparando imagem e instruções")
    file = local_image(request["image"])
    image = read_image(file)
    names, points, box, seed = parsed_prompts(request, image.width, image.height)
    seed_image = read_image(seed) if seed else None
    if seed_image is not None and seed_image.size != image.size:
        raise ValueError("A máscara guia precisa usar o canvas do sprite.")
    stat = weights.stat()
    key = hashlib.sha256(json.dumps({
        "version": 1, "image": digest(file), "points": points, "box": box, "text": names,
        "seed": digest(seed) if seed else None, "weights": [str(weights), stat.st_size, stat.st_mtime_ns],
        "builder": digest(Path(builder.__file__)), "processor": digest(Path(sys.modules[factory.__module__].__file__)),
        "torch": status["torch"], "device": status["device"], "worker": CACHE_ALGORITHM,
    }, sort_keys=True).encode()).hexdigest()
    cache = RIG / "sam-cache" / (key + ".json")
    progress("Verificando cache de máscaras")
    if cache.is_file():
        try:
            entry = json.loads(cache.read_text(encoding="utf-8"))
            if all(digest(local_image(mask["file"])) == mask["sha256"] for mask in entry["masks"]):
                progress("RESULTADO RECUPERADO DO CACHE")
                return {**entry, "cached": True, "elapsed_s": round(time.perf_counter() - start, 3)}
        except (OSError, ValueError, KeyError, TypeError):
            pass
    if not status["can_start"]:
        raise RuntimeError(f"Orçamento disponível de VRAM: {status['allocator_budget_mib']} MiB. Aguarde a GPU ficar livre para iniciar o SAM.")
    device = status["device"]
    if device == "cuda":
        torch.cuda.set_per_process_memory_fraction(min(1, status["allocator_budget_mib"] / status["total_vram_mib"]))
        torch.cuda.reset_peak_memory_stats()
    else:
        torch.set_num_threads(min(8, os.cpu_count() or 1))

    has_interaction = bool(points) or (box is not None and not any(names)) or seed is not None
    progress("Carregando modelo SAM 3 Image")
    model = builder.build_sam3_image_model(device=device, checkpoint_path=str(weights), load_from_HF=False,
                                          enable_inst_interactivity=has_interaction, compile=False)
    processor = factory(model, device=device, confidence_threshold=.50)
    progress("Preparando imagem para o modelo")
    alpha = np.asarray(image.getchannel("A"))
    rgb = Image.new("RGB", image.size, (230, 230, 230))
    rgb.paste(image.convert("RGB"), mask=image.getchannel("A"))
    autocast = torch.autocast("cuda", dtype=torch.bfloat16, cache_enabled=False) if device == "cuda" else contextlib.nullcontext()
    result = []
    folder = RIG / "sam-results" / uuid4().hex
    folder.mkdir(parents=True, exist_ok=False)
    with torch.inference_mode(), autocast:
        progress("Analisando o personagem")
        state = processor.set_image(rgb)
        for i, name in enumerate(names):
            progress(f"Identificando {name or 'a região marcada'}")
            mask, score = grounding(processor, state, name, points, box) if name else (None, None)
            if has_interaction:
                guide = np.asarray(seed_image.getchannel("A")) > 127 if seed_image is not None else mask
                if guide is not None or box is not None or any(p[2] for p in points):
                    mask, score = interactive(model, state, points, box, guide)
            progress("Gerando máscara")
            if mask is not None:
                included = mask & (alpha > 0)
                if included.any() and math.isfinite(score):
                    rgba = np.full((image.height, image.width, 4), 255, dtype=np.uint8)
                    rgba[:, :, 3] = np.where(included, alpha, 0)
                    path = folder / f"mask-{i+1}.png"
                    output = Image.fromarray(rgba)
                    output.save(path)
                    result.append({"name": name or "Máscara SAM", "score": round(score, 4), "file": str(path),
                                   "bounds": output.getchannel("A").getbbox(), "sha256": digest(path)})
            progress("Partes analisadas", i + 1, len(names))
    progress("Finalizando máscaras e cache")
    elapsed = round(time.perf_counter() - start, 3)
    status.update({"masks": result, "cached": False, "elapsed_s": elapsed, "original_elapsed_s": elapsed,
                   "peak_allocated_mib": round(torch.cuda.max_memory_allocated() / 2**20) if device == "cuda" else None,
                   "peak_reserved_mib": round(torch.cuda.max_memory_reserved() / 2**20) if device == "cuda" else None})
    cache.parent.mkdir(parents=True, exist_ok=True)
    atomic_json(cache, status)
    return status


def run(request):
    weights, torch, builder, factory, status = configure()
    return status if request.get("probe") else segment(request, weights, torch, builder, factory, status)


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
