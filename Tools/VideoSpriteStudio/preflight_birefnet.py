"""Check the installed Python/model architecture without GPU allocation or inference."""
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
import types
import torch
from safetensors import safe_open

source = pathlib.Path(sys.argv[1])
weights = pathlib.Path(sys.argv[2])
started = time.perf_counter()
spec = importlib.util.spec_from_file_location("BiRefNet_config", source / "BiRefNet_config.py")
config = importlib.util.module_from_spec(spec)
sys.modules[spec.name] = config
spec.loader.exec_module(config)
module = types.ModuleType("birefnet")
module.__file__ = str(source / "birefnet.py")
sys.modules[module.__name__] = module
code = (source / "birefnet.py").read_text(encoding="utf-8").replace("from .BiRefNet_config", "from BiRefNet_config")
exec(compile(code, module.__file__, "exec"), module.__dict__)
torch.set_num_threads(8)
with torch.device("cpu"):
    model = module.BiRefNet(config.BiRefNetConfig())
expected = {k: list(v.shape) for k, v in model.state_dict().items()}
with safe_open(weights, framework="pt", device="cpu") as stream:
    actual = {k: stream.get_slice(k).get_shape() for k in stream.keys()}
missing = sorted(expected.keys() - actual.keys())
extra = sorted(actual.keys() - expected.keys())
mismatched = [k for k in expected.keys() & actual.keys() if expected[k] != actual[k]]
passed = not (missing or extra or mismatched)
print(json.dumps({"passed": passed, "source": str(source), "weights": str(weights),
                  "tensor_count": len(actual), "missing": missing, "extra": extra,
                  "shape_mismatches": mismatched, "seconds": time.perf_counter()-started,
                  "inference": False, "gpu_allocated": False}, indent=2))
sys.exit(0 if passed else 1)
