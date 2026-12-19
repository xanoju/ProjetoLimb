"""Create a private, reproducible visual comparison from an existing editor audit.

No generated poses: every image comes from the source or the processed PNGs.
Usage: python Tools/VideoSpriteStudio/make_review.py PrivateReview/EditorVideoAudit-<id>
"""
from pathlib import Path
import json
import math
import subprocess
import sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
import studio as v


def main(audit):
    audit=Path(audit);report=v.read(audit/'video-studio-results.json')
    m=v.read(report['manifest']);session=v.read(report['session'])
    out=audit/v.uid('VisualComparison');out.mkdir(exist_ok=False)
    font=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',19)
    small=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',15)
    def checker(size):
        im=Image.new('RGB',size);d=ImageDraw.Draw(im)
        for y in range(0,size[1],16):
            for x in range(0,size[0],16):d.rectangle((x,y,x+15,y+15),fill=(61,65,72) if (x//16+y//16)%2 else (46,49,55))
        return im
    def transparent(im,size):
        back=checker(size);fg=im.copy();fg.thumbnail(size,Image.Resampling.NEAREST)
        back.paste(fg,((size[0]-fg.width)//2,(size[1]-fg.height)//2),fg)
        return back
    sprites=[Image.open(f['file']).convert('RGBA') for f in m['frames']]
    # Selected source vs final at a larger nearest-neighbor scale, all eight poses.
    sheet=Image.new('RGB',(1200,4*320),(15,17,20));d=ImageDraw.Draw(sheet)
    for i,(f,im) in enumerate(zip(m['frames'],sprites)):
        x=(i%2)*600;y=(i//2)*320
        d.text((x+12,y+9),f"Slot {i+1} / source {f['source_index']+1} / {f['duration_ms']} ms",font=font,fill='#dfc694')
        original=Image.open(session['frames'][f['source_index']]['file']).convert('RGB');original.thumbnail((315,250))
        sheet.paste(original,(x+12,y+62))
        enlarged=im.resize((256,256),Image.Resampling.NEAREST)
        sheet.paste(transparent(enlarged,(256,256)),(x+334,y+40))
        d.text((x+12,y+282),'SOURCE GIF',font=small,fill='#e5e5e5')
        d.text((x+334,y+300),'RGBA / nearest x2',font=small,fill='#e5e5e5')
    sheet.save(out/'source-vs-eight-sprites.png')
    # Encode actual decoded source and a duration-driven output preview side by side.
    duration=session['source']['duration_ms'];count=math.ceil(duration/1000*30)*3
    originals=[Image.open(f['file']).convert('RGB') for f in session['frames']]
    times=np.cumsum([f['duration_ms'] for f in m['frames']]);source_times=[f['pts_ms'] for f in session['frames']]
    path=out/'source-vs-sprites.mp4'
    args=[v.ffmpeg(),'-nostdin','-hide_banner','-loglevel','error','-n','-f','rawvideo','-pix_fmt','rgb24','-s','1280x560','-r','30','-i','pipe:0','-an','-c:v','libx264','-crf','18','-pix_fmt','yuv420p','-movflags','+faststart',str(path)]
    encoder=subprocess.Popen(args,stdin=subprocess.PIPE,stderr=subprocess.PIPE,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
    try:
        for i in range(count):
            ms=(i/30*1000)%duration;src=max(0,int(np.searchsorted(source_times,ms,side='right')-1));slot=min(len(sprites)-1,int(np.searchsorted(times,ms,side='right')))
            frame=Image.new('RGB',(1280,560),(13,15,18));draw=ImageDraw.Draw(frame)
            draw.text((20,18),'ORIGINAL GIF - decoded frames',font=font,fill='#e5d2b1')
            draw.text((700,18),'8 SPRITES - RGBA 128 x 128 / nearest x3',font=font,fill='#e5d2b1')
            frame.paste(originals[src],(20,95))
            frame.paste(transparent(sprites[slot].resize((384,384),Image.Resampling.NEAREST),(560,420)),(700,55))
            draw.text((20,480),f"t={ms/1000:.2f}s / source frame {src+1}",font=font,fill='#ddd8cf')
            draw.text((700,480),f"slot {slot+1} / {m['frames'][slot]['duration_ms']} ms",font=font,fill='#ddd8cf')
            draw.text((20,520),'Green-screen demo: explicit chroma key + optional color suppression. No synthetic poses.',font=small,fill='#aaa99f')
            encoder.stdin.write(frame.tobytes())
        encoder.stdin.close();error=encoder.stderr.read();code=encoder.wait()
        if code:raise RuntimeError(error.decode('utf-8','replace'))
    finally:
        if encoder.poll() is None:encoder.kill()
    # Compare neural and deterministic masks without claiming semantic correctness.
    ai=v.read(report['ai_before_correction']);idx=4
    triptych=Image.new('RGB',(980,350),(16,18,22));draw=ImageDraw.Draw(triptych)
    for i,(label,file) in enumerate([('SOURCE',session['frames'][m['frames'][idx]['source_index']]['file']),('U2-NET MASK',ai['frames'][idx]['file']),('CHROMA KEY (REVIEWED)',m['frames'][idx]['file'])]):
        im=Image.open(file).convert('RGBA')
        if i>0:im=im.resize((280,280),Image.Resampling.NEAREST)
        triptych.paste(transparent(im,(310,280)),(i*325+10,50));draw.text((i*325+10,13),label,font=small,fill='#e3ca9c')
    triptych.save(out/'ai-limit-and-correction.png')
    exported=v.export({'manifest':report['manifest'],'destination':str(out/'export')})
    result={'directory':str(out),'video':str(path),'contact_sheet':str(out/'source-vs-eight-sprites.png'),'ai_comparison':str(out/'ai-limit-and-correction.png'),'export':exported,'note':'Video is a data-driven preview, not a recording of the Godot window; editor screenshots come from real Godot audit.'}
    v.write_json(out/'review.json',result);print(json.dumps(result,indent=2))

if __name__=='__main__':main(sys.argv[1])
