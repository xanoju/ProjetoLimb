"""Local masked FLUX.2 Klein inference using the installed ComfyUI loaders."""
import contextlib
import gc
import json
import os
from pathlib import Path
import sys
import threading
import time

from PIL import Image, ImageFilter

from pose_sam import RIG, atomic_json, driver_free_mib, local_image, progress, read_image
from pose_sam31 import DEFAULT_COMFY, DEFAULT_WEIGHT


MODEL = "FLUX.2 Klein 9B NVFP4"
MODELS = DEFAULT_WEIGHT.parents[1]
WEIGHTS = {
    "unet": ("VSS_POSE_FLUX_UNET", "diffusion_models/Flux.2/flux-2-klein-9b-nvfp4.safetensors"),
    "clip": ("VSS_POSE_FLUX_CLIP", "text_encoders/Flux.2/qwen_3_8b_fp8mixed.safetensors"),
    "vae": ("VSS_POSE_FLUX_VAE", "vae/Flux.2/flux2-vae.safetensors"),
}
MAX_SIDE = 768
MATTE = (163, 163, 163)
RESERVE_MIB = 900


def environment():
    root = Path(os.getenv("VSS_POSE_FLUX_COMFY_ROOT", str(DEFAULT_COMFY))).resolve()
    if not (root / "comfy" / "sd.py").is_file():
        raise ValueError("Runtime ComfyUI local indisponível. Confira VSS_POSE_FLUX_COMFY_ROOT.")
    paths = {}
    for name, (variable, relative) in WEIGHTS.items():
        file = Path(os.getenv(variable, str(MODELS / relative))).resolve()
        if not file.is_file() or file.suffix.lower() != ".safetensors":
            raise ValueError(f"Peso local {name} indisponível. Confira {variable}.")
        paths[name] = file
    runtime = RIG / "flux-runtime"
    runtime.mkdir(parents=True, exist_ok=True)
    os.environ.update({
        "HF_HUB_OFFLINE": "1", "TRANSFORMERS_OFFLINE": "1",
        "HF_HOME": str(runtime / "huggingface"), "TORCH_HOME": str(runtime / "torch"),
        "TRITON_CACHE_DIR": str(runtime / "triton"), "TORCHINDUCTOR_CACHE_DIR": str(runtime / "inductor"),
    })
    sys.path.insert(0, str(root))
    return paths


def mask_image(file, size):
    with Image.open(local_image(file)) as image:
        if image.size != size:
            raise ValueError("A máscara precisa ter as dimensões do sprite.")
        return image.convert("L")


def on_matte(image):
    backdrop = Image.new("RGB", image.size, MATTE)
    backdrop.paste(image, mask=image.getchannel("A"))
    return backdrop


def inference_box(size, mask_bounds):
    if max(size) <= MAX_SIDE:
        return 0, 0, *size
    x0, y0, x1, y1 = mask_bounds
    margin = max(72, round(.38 * max(x1 - x0, y1 - y0)))
    return max(0, x0 - margin), max(0, y0 - margin), min(size[0], x1 + margin), min(size[1], y1 + margin)


def fitted(image, mask=False, max_side=MAX_SIDE):
    """Scale inference inputs only, then pad to the packed latent's 16 px stride."""
    ratio = min(1, max_side / max(image.size))
    scaled_size = tuple(max(1, round(value * ratio)) for value in image.size)
    if image.size != scaled_size:
        image = image.resize(scaled_size, Image.Resampling.NEAREST if mask else Image.Resampling.LANCZOS)
    padded = Image.new(image.mode, tuple((n + 15) // 16 * 16 for n in scaled_size), 0 if mask else MATTE)
    padded.paste(image, (0, 0))
    return padded, scaled_size


def part_foreground(original, prediction, weights):
    """Keep generated foreground connected to the visible part on the neutral matte."""
    import numpy as np
    from scipy import ndimage

    original_pixels = np.asarray(original)
    visible = original_pixels[..., 3] != 0
    allowed = (weights != 0) & ~visible
    outside = ~allowed & ~visible
    near_matte = np.abs(np.asarray(prediction, dtype=np.int16) - MATTE).max(axis=2) <= 20
    neighbours = np.ones((3, 3), dtype=bool)
    backdrop = ndimage.binary_propagation(outside, structure=neighbours, mask=outside | (allowed & near_matte))
    reachable = ndimage.binary_propagation(visible, structure=neighbours, mask=visible | (allowed & ~backdrop))
    kept = allowed & reachable & ~backdrop
    # Keep a one-pixel overlap where a generated edge meets a neighbouring part.
    # Short notches inside the mask take their color from the nearest foreground.
    overlap = ndimage.binary_dilation(kept)
    closed = ndimage.binary_closing(reachable, structure=neighbours, iterations=2)
    bridge = (overlap | closed) & allowed & ~kept
    if bridge.any():
        distance, closest = ndimage.distance_transform_edt(~reachable, return_indices=True)
        bridge &= distance <= 2
        if bridge.any():
            colors = np.where(visible[..., None], original_pixels[..., :3], np.asarray(prediction))
            revised = np.array(prediction)
            revised[bridge] = colors[closest[0][bridge], closest[1][bridge]]
            prediction = Image.fromarray(revised)
            kept |= bridge
    return prediction, Image.fromarray(np.where(kept, weights, 0).astype(np.uint8))


def compose(original, prediction, mask, bounds, scaled_size, complete_part=False):
    """Return an RGBA layer and copy the original bytes outside the explicit mask."""
    import numpy as np

    x0, y0, x1, y1 = bounds
    pixels = prediction.crop((0, 0, *scaled_size)).resize((x1 - x0, y1 - y0), Image.Resampling.LANCZOS)
    alpha = mask.crop(bounds)
    if complete_part:
        pixels, alpha = part_foreground(original.crop(bounds), pixels, np.asarray(alpha))
        if alpha.getbbox() is None:
            raise ValueError("O modelo não encontrou uma continuação conectada. Ajuste a máscara e a descrição da parte.")
    overlay = pixels.convert("RGBA")
    overlay.putalpha(alpha)
    layer = Image.new("RGBA", original.size)
    layer.paste(overlay, (x0, y0))
    before = np.asarray(original)
    painted = np.asarray(Image.alpha_composite(original, layer))
    inside = np.asarray(mask) > 0
    after = before.copy()
    after[inside] = painted[inside]
    if not np.array_equal(before[~inside], after[~inside]):
        raise RuntimeError("A composição mudou pixels fora da máscara.")
    return layer, Image.fromarray(after), {
        "masked_pixels": int(inside.sum()),
        "layer_pixels": int(np.count_nonzero(np.asarray(layer.getchannel("A")))),
        "changed_pixels": int(np.any(before != after, axis=2).sum()),
        "changed_outside_mask": 0,
    }


def run(request):
    start = time.perf_counter()
    progress("Verificando runtime e pesos locais do FLUX")
    paths = environment()
    source_path = local_image(request["image"])
    original = read_image(source_path)
    mask = mask_image(request["mask"], original.size)
    if (region := mask.getbbox()) is None:
        raise ValueError("Marque a área de reparo antes de executar.")
    prompt = request.get("text", "").strip()
    if not 1 <= len(prompt) <= 600:
        raise ValueError("Informe uma descrição com até 600 caracteres.")
    seed = request.get("seed", 27112026)
    if type(seed) is not int or not 0 <= seed < 2**63:
        raise ValueError("Seed fora do intervalo suportado.")

    progress("Preparando imagem, máscara e referência")
    box = inference_box(original.size, region)
    source, scaled = fitted(on_matte(original).crop(box))
    inference_mask, _ = fitted(mask.crop(box), mask=True)
    # A narrow pixel mask needs extra context at latent resolution. The final
    # composite always uses the undilated full-size mask.
    grown = inference_mask.filter(ImageFilter.MaxFilter(13))
    reference = None
    if request.get("reference"):
        reference, _ = fitted(on_matte(read_image(local_image(request["reference"]))), max_side=512)
    steps = 4

    progress("Verificando CUDA e memória disponível")
    import numpy as np
    import torch
    import comfy.options

    comfy.options.enable_args_parsing()
    sys.argv[:] = [sys.argv[0], "--reserve-vram", str(RESERVE_MIB / 1024), "--disable-dynamic-vram"]
    from comfy import model_management, sample, samplers, sd, utils
    from comfy_extras.nodes_flux import Flux2Scheduler
    from node_helpers import conditioning_set_values

    if not torch.cuda.is_available():
        raise RuntimeError("O runtime local do FLUX precisa de CUDA.")
    device = model_management.get_torch_device()
    baseline_free, total = (v // 2**20 for v in torch.cuda.mem_get_info(device))
    driver_free = driver_free_mib() if torch.cuda.device_count() == 1 else None
    budget = min(baseline_free, driver_free if driver_free is not None else baseline_free) - RESERVE_MIB
    if budget <= 0:
        raise RuntimeError("A GPU está ocupada. Aguarde memória livre para reconstruir a região.")
    torch.cuda.set_per_process_memory_fraction(min(1.0, budget / total), device)
    torch.cuda.reset_peak_memory_stats(device)
    observed_free = [baseline_free]
    stop = threading.Event()

    def measure():
        while not stop.wait(.25):
            observed_free.append(torch.cuda.mem_get_info(device)[0] // 2**20)

    def tensor(image):
        return torch.from_numpy(np.asarray(image, dtype=np.float32) / 255)[None]

    def sampled(step, _x0, _x, count):
        progress("Reconstruindo área mascarada", step + 1, count)

    measurements = threading.Thread(target=measure, daemon=True)
    measurements.start()
    try:
        with torch.inference_mode():
            progress("Carregando encoder Qwen e preparando instrução")
            clip = sd.load_clip([str(paths["clip"])], clip_type=sd.CLIPType.FLUX2)
            conditioning = clip.encode_from_tokens_scheduled(clip.tokenize(prompt))
            del clip
            model_management.unload_all_models()
            gc.collect()
            model_management.soft_empty_cache()

            progress("Codificando imagem e referência com o VAE")
            state, metadata = utils.load_torch_file(str(paths["vae"]), return_metadata=True)
            vae = sd.VAE(sd=state, metadata=metadata)
            vae.throw_exception_if_invalid()
            del state
            latent = vae.encode(tensor(source))
            references = [latent]
            if reference is not None:
                references.append(vae.encode(tensor(reference)))
            positive = conditioning_set_values(conditioning, {"reference_latents": references})
            model_management.unload_all_models()
            model_management.soft_empty_cache()

            progress("Carregando FLUX.2 Klein 9B NVFP4")
            model = sd.load_diffusion_model(str(paths["unet"]))
            if model is None:
                raise RuntimeError("O runtime não reconheceu o peso do FLUX.2 Klein NVFP4.")
            sigma = Flux2Scheduler.execute(steps, source.width, source.height).result[0]
            noise = sample.prepare_noise(latent, seed)
            noise_mask = tensor(grown).unsqueeze(1)
            torch.cuda.synchronize(device)
            inference_start = time.perf_counter()
            progress("Executando inpainting com máscara latente")
            output = sample.sample_custom(
                model, noise, 1.0, samplers.ksampler("euler"), sigma, positive, positive, latent,
                noise_mask=noise_mask, callback=sampled, disable_pbar=True, seed=seed,
            )
            torch.cuda.synchronize(device)
            inference_s = time.perf_counter() - inference_start
            del model
            model_management.unload_all_models()
            progress("Decodificando a reconstrução")
            decoded = vae.decode(output)[0].detach().float().cpu().numpy()
            prediction = Image.fromarray(np.clip(np.rint(decoded * 255), 0, 255).astype(np.uint8), "RGB")
            torch.cuda.synchronize(device)
    except torch.OutOfMemoryError as error:
        raise RuntimeError("VRAM insuficiente para o FLUX. Aguarde as outras tarefas da GPU e tente novamente.") from error
    finally:
        stop.set()
        measurements.join()

    complete_part = request.get("complete_part") is True
    progress("Isolando o alpha da parte completada" if complete_part else "Compondo os pixels dentro da máscara")
    layer, composite, coverage = compose(original, prediction, mask, box, scaled, complete_part)
    target = source_path.parent
    layer_path, result_path = target / "reparo-rgba.png", target / "reparado.png"
    raw_path = target / "inferido-rgb.png"
    for image, path in ((prediction, raw_path), (layer, layer_path), (composite, result_path)):
        with path.open("xb") as stream:
            image.save(stream, format="PNG")
    result = {
        "model": MODEL, "torch": torch.__version__, "device": torch.cuda.get_device_name(device),
        "steps": steps, "seed": seed, "text": prompt,
        "reference_used": reference is not None, "complete_part": complete_part, "inference_size": source.size, "inference_box": box,
        "elapsed_s": round(time.perf_counter() - start, 3), "inference_s": round(inference_s, 3),
        "peak_allocated_mib": round(torch.cuda.max_memory_allocated(device) / 2**20),
        "peak_reserved_mib": round(torch.cuda.max_memory_reserved(device) / 2**20),
        "gpu_free_start_mib": baseline_free, "gpu_free_min_sampled_mib": min(observed_free),
        "allocator_budget_mib": budget, "weights": {k: p.name for k, p in paths.items()},
        "image": str(result_path), "layer": str(layer_path), "raw": str(raw_path), **coverage,
    }
    atomic_json(target / "metricas.json", result)
    progress("Reparo local pronto para revisão")
    return result


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):
        stream.reconfigure(encoding="utf-8")
    try:
        with contextlib.redirect_stdout(sys.stderr):
            request = json.loads(Path(sys.argv[1]).read_text(encoding="utf-8-sig"))
            response = run(request)
        print(json.dumps({"ok": True, **response}, ensure_ascii=False, allow_nan=False))
    except Exception as error:
        import traceback

        traceback.print_exc(file=sys.stderr)
        print(json.dumps({"ok": False, "error": str(error)}, ensure_ascii=False))
        sys.exit(1)
