"""Transcode the genuine Godot Movie Maker output; no synthetic or interpolated frames."""
from pathlib import Path
import json
import subprocess
import hashlib
import math
import imageio_ffmpeg
import av
import sys

root = Path(__file__).resolve().parents[1]
folder = root / (sys.argv[1] if len(sys.argv) > 1 else "PrivateReview/CoinDirector")
basename = sys.argv[2] if len(sys.argv) > 2 else "coin-director-godot"
source = folder / (basename + ".avi")
target = folder / (basename + ".mp4")
validation = folder / (sys.argv[3] if len(sys.argv) > 3 else "video-validation.json")
if target.exists() or validation.exists():
    raise FileExistsError("Refusing to overwrite a previous movie or validation report")
subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(), "-hide_banner", "-loglevel", "error", "-y", "-i", str(source),
                "-c:v", "libx264", "-crf", "20", "-preset", "medium", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "160k", "-movflags", "+faststart", str(target)], check=True)
def inspect(path):
    with av.open(str(path)) as movie:
        stream = movie.streams.video[0]
        frames = sum(1 for _ in movie.decode(stream))
        result = {"path": str(path.relative_to(root)), "bytes": path.stat().st_size, "frames_decoded": frames,
                "fps": float(stream.average_rate), "width": stream.width, "height": stream.height,
                "seconds": frames/float(stream.average_rate), "audio_streams": len(movie.streams.audio),
                "sha256": hashlib.file_digest(path.open("rb"), "sha256").hexdigest()}
    with av.open(str(path)) as movie:
        if not movie.streams.audio:
            raise RuntimeError(f"Missing captured audio: {path}")
        resampler = av.AudioResampler(format="fltp", layout="stereo")
        samples, peak, square_sum = 0, 0.0, 0.0
        for audio_frame in movie.decode(audio=0):
            for normalized in resampler.resample(audio_frame):
                values = normalized.to_ndarray()
                samples += values.size
                peak = max(peak, float(abs(values).max()))
                square_sum += float((values.astype("float64") ** 2).sum())
        if samples == 0 or peak == 0:
            raise RuntimeError(f"Captured audio is empty or silent: {path}")
        result["audio_samples_decoded"] = samples
        result["audio_peak"] = peak
        result["audio_rms"] = math.sqrt(square_sum / samples)
    return result
report = {"capture": "Godot 4.6 Movie Maker, real rendered application, explicit laboratory fixtures", "source": inspect(source), "mp4": inspect(target)}
if report["source"]["frames_decoded"] != report["mp4"]["frames_decoded"]:
    raise RuntimeError("Transcode changed frame count")
validation.write_text(json.dumps(report, indent=2)+"\n", encoding="utf-8")
print(json.dumps(report, indent=2))
