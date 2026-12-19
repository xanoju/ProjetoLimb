"""Side-by-side comparison of OWN Godot footage only, without reference footage."""
from pathlib import Path
import subprocess,json,hashlib
import av,imageio_ffmpeg
from PIL import Image,ImageDraw,ImageFont
root=Path(__file__).resolve().parents[1]
out=root/"PrivateReview/ReferenceChoreography"
header=Image.new("RGB",(1280,44),(10,15,23))
d=ImageDraw.Draw(header);font=ImageFont.truetype("C:/Windows/Fonts/consola.ttf",22)
d.text((16,10),"ANTES | Godot preservado",font=font,fill="#d5d5d5")
d.text((656,10),"DEPOIS | recuo, preparo e camera",font=font,fill="#f1d49b")
header.save(out/"Comparison/godot-comparison-header.png")
old=root/"PrivateReview/SimultaneousClash/simultaneous-clash-godot.mp4"
new=out/"simultaneous-clash-godot.mp4"
sections=[(12,19.4),(32,39.3),(67.666667,70.7)]
filters=[]
for n in range(2):
    filters.append(f"[{n}:v]split=3[x{n}0][x{n}1][x{n}2]")
    for i,(start,end) in enumerate(sections):
        filters.append(f"[x{n}{i}]trim=start_frame={round(start*30)}:end_frame={round(end*30)},setpts=N/(30*TB),scale=640:400[y{n}{i}]")
    filters.append("".join(f"[y{n}{i}]" for i in range(3))+f"concat=n=3:v=1:a=0[v{n}]")
filters+=["[v0][v1]hstack=inputs=2,setpts=N/(30*TB)[pair]","[2:v][pair]vstack=inputs=2:shortest=1[v]","[1:a]asplit=3[a0][a1][a2]"]
for i,(start,end) in enumerate(sections):filters.append(f"[a{i}]atrim=start={start}:end={end},asetpts=PTS-STARTPTS[aud{i}]")
filters.append("[aud0][aud1][aud2]concat=n=3:v=0:a=1[a]")
target=out/"antes-depois-godot.mp4"
subprocess.run([imageio_ffmpeg.get_ffmpeg_exe(),"-hide_banner","-loglevel","error","-y","-i",str(old),"-i",str(new),
 "-loop","1","-framerate","30","-i",str(out/"Comparison/godot-comparison-header.png"),"-filter_complex",";".join(filters),
 "-map","[v]","-map","[a]","-frames:v",str(sum(round(b*30)-round(a*30) for a,b in sections)),"-r","30","-c:v","libx264","-crf","19","-preset","medium",
 "-pix_fmt","yuv420p","-c:a","aac","-b:a","160k","-movflags","+faststart",str(target)],check=True)
with av.open(str(target)) as m:
    s=m.streams.video[0];count=sum(1 for f in m.decode(s))
    assert count==532 and float(s.average_rate)==30,(count,s.average_rate)
    result={"file":str(target),"sourceIntervalsSeconds":sections,"referenceFootageIncluded":False,"playbackSpeedChanged":False,
      "framesDecoded":count,"fps":float(s.average_rate),"width":s.width,"height":s.height,"seconds":count/float(s.average_rate),
      "sha256":hashlib.file_digest(target.open("rb"),"sha256").hexdigest()}
(out/"Comparison/godot-before-after.json").write_text(json.dumps(result,indent=2)+"\n")
print(json.dumps(result,indent=2))
