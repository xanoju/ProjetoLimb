"""Measure the installed native loader in a separate process; never instruments the server."""
import os
os.environ["USE_TF"] = "0"
os.environ["USE_FLAX"] = "0"
os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["TRANSFORMERS_OFFLINE"] = "1"
import importlib.util
import json
import pathlib
import sys
import time
import urllib.request
import numpy as np
from PIL import Image
import torch

run = pathlib.Path(sys.argv[1])
active = pathlib.Path(r"D:\ComfyUI-Easy-Install-Windows\ComfyUI-Easy-Install\ComfyUI")
sys.path[:0] = [str(active), str(active / "custom_nodes/comfyui-rmbg/py")]
def check_queue():
    with urllib.request.urlopen("http://127.0.0.1:8188/queue", timeout=3) as response:
        queue = json.load(response)
    if queue.get("queue_running") or queue.get("queue_pending"):
        raise RuntimeError("ComfyUI queue busy; profiling not started.")
check_queue()
spec = importlib.util.spec_from_file_location("sprite_native_loader_profile", active / "custom_nodes/comfyui-rmbg/py/AILab_BiRefNet.py")
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
def no_download(*args, **kwargs):
    raise RuntimeError("Diagnostic process forbids model downloads.")
module.hf_hub_download = no_download
source = json.loads((run / "fixtures.json").read_text(encoding="utf-8"))["frames"][0]["file"]
pixels = np.array(Image.open(source).convert("RGB"), copy=True)
image = torch.from_numpy(pixels).float().div(255).unsqueeze(0)
torch.set_num_threads(8)
results = []
for name in ("Lucida", "BiRefNet-general"):
    check_queue()
    model = module.BiRefNetModel()
    ready, detail = model.check_model_cache(name)
    if not ready:
        raise RuntimeError("Incomplete model cache; refusing downloads: " + detail)
    torch.cuda.synchronize()
    torch.cuda.reset_peak_memory_stats()
    start = time.perf_counter()
    model.load_model(name)
    torch.cuda.synchronize()
    load_seconds = time.perf_counter()-start
    start = time.perf_counter()
    mask = model.process_image(image, {"process_res": 1024})
    torch.cuda.synchronize()
    infer_seconds = time.perf_counter()-start
    output = run / (name + "-isolated-profile-mask.png")
    mask.save(output)
    results.append({"model": name, "load_seconds": load_seconds,
                    "first_forward_preprocess_postprocess_seconds": infer_seconds,
                    "peak_allocated_mib_own_process": torch.cuda.max_memory_allocated()/2**20,
                    "peak_reserved_mib_own_process": torch.cuda.max_memory_reserved()/2**20,
                    "cpu_threads_own_process": torch.get_num_threads(), "gpu": torch.cuda.get_device_name(),
                    "source": source, "mask": str(output), "method": "Installed BiRefNetModel.load_model/process_image, separate diagnostic process; not server instrumentation."})
    model.clear_model()
with (run / "native-loader-profile.json").open("x", encoding="utf-8") as stream:
    json.dump(results, stream, ensure_ascii=False, indent=2)
print(json.dumps(results, ensure_ascii=False, indent=2))
