"""Local-only frame evidence. Decodes the user's file without uploading or altering it."""
from pathlib import Path
import argparse, json, hashlib, math
from datetime import datetime, timezone
import av
from PIL import Image, ImageDraw, ImageFont

root = Path(__file__).resolve().parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("--source", type=Path)
parser.add_argument("--intervals", default="9:19,39:45,64:79,160:174")
parser.add_argument("--step", type=float, default=.5)
parser.add_argument("--name", default="overview")
parser.add_argument("--output", type=Path, default=root/"PrivateReview/ReferenceChoreography/Reference")
args=parser.parse_args()
source=args.source or next((root/"PrivateReview/ReferenceVideos").glob("*.mp4"))
out=(args.output/args.name).resolve(); out.mkdir(parents=True, exist_ok=True)
font=ImageFont.truetype("C:/Windows/Fonts/consola.ttf",20)
with av.open(str(source)) as movie:
    stream=movie.streams.video[0]; rate=float(stream.average_rate)
    info={"source":str(source.resolve()),"sha256":hashlib.file_digest(source.open("rb"),"sha256").hexdigest(),"fps":rate,"width":stream.width,"height":stream.height,"duration":movie.duration/av.time_base,"utc":datetime.now(timezone.utc).isoformat(),"frames":[],"sheets":[]}
    for part, interval in enumerate(args.intervals.split(","),1):
        start,end=map(float,interval.split(":")); targets=[round(start+i*args.step,6) for i in range(math.floor((end-start)/args.step)+1)]
        movie.seek(int(start/float(stream.time_base)),stream=stream,backward=True)
        index=0; images=[]
        for frame in movie.decode(stream):
            time=float(frame.pts*stream.time_base)
            if index>=len(targets):break
            if time+1e-6<targets[index]:continue
            while index<len(targets) and targets[index]<=time+1e-6:index+=1
            original=round(time*rate); name=f"p{part:02}-f{original:06}-t{time:010.4f}.png"
            picture=frame.to_image(); picture.save(out/name)
            info["frames"].append({"part":part,"seconds":time,"cfrFrame":original,"pts":frame.pts,"timeBase":str(stream.time_base),"path":str((out/name).relative_to(root))})
            thumb=picture.copy(); thumb.thumbnail((480,270))
            tile=Image.new("RGB",(480,302),(10,14,20));tile.paste(thumb,(0,0));draw=ImageDraw.Draw(tile)
            draw.text((8,276),f"{int(time)//60:02}:{time%60:06.3f} | frame {original}",font=font,fill=(245,225,175));images.append(tile)
        for first in range(0,len(images),16):
            batch=images[first:first+16]; sheet=Image.new("RGB",(1920,302*math.ceil(len(batch)/4)),(10,14,20))
            for i,tile in enumerate(batch):sheet.paste(tile,((i%4)*480,(i//4)*302))
            path=out/f"sheet-p{part:02}-{first//16+1:02}.jpg";sheet.save(path,quality=92);info["sheets"].append(str(path.relative_to(root)))
(out/"manifest.json").write_text(json.dumps(info,indent=2)+"\n",encoding="utf-8")
print(json.dumps({"frames":len(info["frames"]),"sheets":info["sheets"],"sha256":info["sha256"]},indent=2))
