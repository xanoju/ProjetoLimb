"""Non-destructive end-to-end checks with a user-supplied knight and generated test footage."""
import json
import math
from pathlib import Path
import shutil
import subprocess
import sys
import numpy as np
from PIL import Image, ImageDraw
import studio as v

def main():
    run=v.ROOT/"PrivateReview"/v.uid("VideoSpriteAudit");run.mkdir(parents=True,exist_ok=False)
    checks=[]
    def check(condition,label):
        assert condition,label
        checks.append(label);print("PASS",label,flush=True)
    source_dir=run/"sources";source_dir.mkdir();seq=source_dir/"sequence";seq.mkdir()
    names=["ready"]*12+["overhead"]*9+["lunge"]*8+["slash"]*5+["lunge"]*11+["guard"]*10+["ready"]*17
    originals=[];alpha_truth=[]
    for i,name in enumerate(names):
        path=v.GAME/"Art/Direction/knight-sheet"/(name+".png")
        im=Image.open(path).convert("RGBA");im=im.crop(im.getbbox());im.thumbnail((310,260))
        # Deliberately non-uniform action timing and horizontal root motion.
        x=135+round(110*math.sin(math.pi*i/(len(names)-1))**2);y=315-im.height
        rgba=Image.new("RGBA",(640,360));rgba.alpha_composite(im,(x,y));alpha_truth.append(np.array(rgba.getchannel("A")))
        video=Image.new("RGBA",(640,360),(0,255,0,255));video.alpha_composite(rgba);originals.append(video)
        video.save(seq/f"frame-{i:03d}.png")
    durations=[40,40,50]*24
    originals[0].save(source_dir/"knight-demo.gif",save_all=True,append_images=originals[1:],duration=durations,loop=0,disposal=2,optimize=False)
    cmd=[v.ffmpeg(),"-nostdin","-hide_banner","-loglevel","error","-n","-framerate","24","-i",str(seq/"frame-%03d.png"),"-c:v","libx264","-crf","14","-pix_fmt","yuv420p",str(source_dir/"knight-demo.mp4")]
    subprocess.run(cmd,check=True,capture_output=True)
    for ext,codec in [("avi","mpeg4"),("webm","libvpx-vp9")]:
        subprocess.run([v.ffmpeg(),"-nostdin","-hide_banner","-loglevel","error","-n","-i",str(source_dir/"knight-demo.mp4"),"-c:v",codec,"-an",str(source_dir/("knight-demo."+ext))],check=True,capture_output=True)
    hashes={str(p):v.sha(p) for p in source_dir.glob("*.*")}
    gif=v.import_media({"source":str(source_dir/"knight-demo.gif")});mp4=v.import_media({"source":str(source_dir/"knight-demo.mp4")})
    check(gif["data"]["source"]["frame_count"]>40 and mp4["data"]["source"]["frame_count"]==72,"GIF and MP4 decode into real frames")
    check(mp4["data"]["source"]["timing"]=="decoded_pts" and abs(mp4["data"]["source"]["duration_ms"]-3000)<5,"MP4 presentation timestamps preserved")
    check(len(set(f["duration_ms"] for f in gif["data"]["frames"]))>1,"GIF variable frame durations preserved")
    for ext in ("avi","webm"):
        imported=v.import_media({"source":str(source_dir/("knight-demo."+ext))});check(imported["data"]["source"]["frame_count"]==72,ext+" import")
    png=v.import_media({"sources":[str(p) for p in sorted(seq.glob("*.png"))[:8]],"fps":20});check(png["data"]["source"]["frame_count"]==8,"PNG sequence import")
    import hashlib as _hashlib, tempfile as _tempfile
    from PIL import Image as _PilImage
    with _tempfile.TemporaryDirectory() as _img_tmp:
        _first_png=sorted(seq.glob("*.png"))[0]
        with _PilImage.open(_first_png) as _im:
            _rgb=_im.convert("RGB")
            for _ext in ("jpg","webp"):
                _img_path=Path(_img_tmp)/f"single.{_ext}"
                _rgb.save(_img_path)
                _before=_hashlib.sha256(_img_path.read_bytes()).hexdigest()
                _single=v.import_media({"source":str(_img_path)})
                check(_single["data"]["source"]["frame_count"]==1,f"single {_ext} frame_count")
                check(_single["data"]["source"]["timing"]=="single_image",f"single {_ext} timing")
                _out_png=Path(_single["session"]).parent/"originals"/"000000.png"
                with _PilImage.open(_out_png) as _rgba: check(_rgba.mode=="RGBA",f"single {_ext} RGBA conversion")
                check(_hashlib.sha256(_img_path.read_bytes()).hexdigest()==_before,f"single {_ext} non-destructive")
        _img2_path=Path(_img_tmp)/"compare_other.png"
        _PilImage.new("RGBA",(76,98),(20,40,80,255)).save(_img2_path)
        _appended=v.append_images({"session":_single["session"],"sources":[str(_img2_path)]})
        check(_appended["data"]["source"]["frame_count"]==2,"append-images frame_count")
        check(_appended["added_indices"]==[1],"append-images index")
        check(_appended["data"]["source"]["timing"]=="image_collection","append-images timing")
        _mixed=v.process({"session":_single["session"],"selected":[{"source_index":0,"duration_ms":100},{"source_index":1,"duration_ms":100}],"settings":{"segmentation":"chroma"}})
        check(len(_mixed["result"]["frames"])==2,"append-images process mixed dimensions")
    selected=v.analyze({"session":mp4["session"],"count":8,"method":"motion","settings":{"segmentation":"chroma"}})
    indices=[f["source_index"] for f in selected["data"]["selected"]]
    check(len(indices)==8 and indices==sorted(indices) and indices[0]==0 and indices[-1]==71,"automatic selection count and chronological endpoints")
    check(indices!=np.linspace(0,71,8,dtype=int).tolist(),"selection is not uniform temporal sampling")
    result=v.process({"session":mp4["session"],"settings":{"segmentation":"chroma","output_size":[128,128],"impact_index":3}})
    check(not v.validate_manifest(result["result"]),"RGBA result manifest validates")
    ims=[Image.open(f["file"]) for f in result["result"]["frames"]]
    check(all(im.mode=="RGBA" and im.size==(128,128) and im.getchannel("A").getextrema()==(0,255) for im in ims),"transparent RGBA with uniform canvas")
    check(all(im.getbbox()[0]>0 and im.getbbox()[1]>0 and im.getbbox()[2]<128 and im.getbbox()[3]<128 for im in ims),"weapons and silhouette fit without output edge clipping")
    check(result["result"]["uniform_scale"]>0 and len(set(im.size for im in ims))==1,"one scale and no axis deformation")
    preserved=v.process({"session":mp4["session"],"settings":{"mode":"preserve"}})
    check(any(abs(f["root_motion"][0])>1 for f in preserved["result"]["frames"]),"preserved trajectory metadata contains horizontal motion")
    px=v.process({"session":mp4["session"],"settings":{"mode":"in_place","pixel":{"enabled":True,"logical_width":64,"colors":16,"dither":False,"outline":False,"palette":[]}}})
    color_set=set()
    for f in px["result"]["frames"]:
        a=np.asarray(Image.open(f["file"]));color_set.update(map(tuple,a[:,:,:3][a[:,:,3]>0]))
    check(len(color_set)<=16,"pixel art uses a sequence-wide palette")
    exported=v.export({"manifest":result["manifest"],"destination":str(run/"export")})
    with Image.open(exported["sheet"]) as sheet:check(sheet.mode=="RGBA" and sheet.size==(384,384),"sprite sheet RGBA export")
    with Image.open(exported["gif"]) as preview:check(preview.n_frames==8,"animated GIF preview export")
    check(Path(exported["godot"]).is_file(),"Godot SpriteFrames resource exported")
    try:
        v.export({"manifest":result["manifest"],"destination":str(run/"export")})
        check(False,"export refuses existing folder unless allow_existing is set")
    except FileExistsError:
        check(True,"export refuses existing folder unless allow_existing is set")
    reexported=v.export({"manifest":result["manifest"],"destination":str(run/"export"),"allow_existing":True})
    check((Path(reexported["directory"])/"frame-000.png").is_file(),"export writes into chosen existing folder when allow_existing is set")
    # A single real neural segmentation is assessed against the alpha of its known source.
    ai=v.process({"session":png["session"],"selected":[{"source_index":0,"duration_ms":120}],"settings":{"segmentation":"u2net","roi":[100,35,400,300]}})
    ai_mask=np.asarray(Image.open(ai["result"]["masks"][0]))>128;truth=alpha_truth[0]>128
    iou=float((ai_mask&truth).sum()/max(1,(ai_mask|truth).sum()))
    check(ai["result"]["model_sha256"]==v.sha(v.MODEL) and ai_mask.any(),"local U2-Net inference runs without downloads")
    # Record, do not claim a generic accuracy from one image.
    (run/"ai-quality.json").write_text(json.dumps({"fixture":"knight on solid green","iou":iou,"semantic_pose_detection":False,"thin_weapon_quality":"requires visual review","manifest":ai["manifest"]},indent=2))
    ai_select=v.analyze({"session":png["session"],"count":4,"method":"ai","settings":{"roi":[100,35,400,300]}})
    check(len(ai_select["data"]["selected"])==4 and ai_select["analysis"]["method"]=="ai","neural silhouette assisted selection")
    # Manual masks are immutable files, independent from neural caches and source files.
    mask=Image.fromarray(alpha_truth[0]);mask_file=run/"manual-mask.png";mask.save(mask_file)
    manual=v.process({"session":png["session"],"selected":[{"source_index":0,"duration_ms":120}],"settings":{"segmentation":"chroma","mask_overrides":{"0":str(mask_file)},"anchors":{"0":[290,315]}}})
    check(manual["result"]["metrics"][0]["source_anchor"]==[290.,315.] and manual["result"]["metrics"][0]["mask"]["method"]=="manual","manual alpha masks and per-frame foot anchors")
    # Reordering and explicit frame durations are retained; impact is an explicit marker.
    custom=v.select({"session":gif["session"],"selected":[{"source_index":12,"duration_ms":95},{"source_index":1,"duration_ms":140}],"settings":{"segmentation":"chroma","impact_index":1}})
    custom_result=v.process({"session":gif["session"]})
    check([f["source_index"] for f in custom_result["result"]["frames"]]==[12,1] and custom_result["result"]["impact_frame"]==1,"manual order duration and impact survive processing")
    check(v.dispatch({"op":"load","session":gif["session"]})["result"] is not None,"save/reload retains a valid prepared result")
    check(v.dispatch({"op":"load","session":gif["session"],"settings":{"scale":.8}})["result"] is None,"stale outputs are not treated as current")
    # CharacterTool uses the same adapter in a completely isolated game/library.
    game=run/"IsolatedGame";art=game/"Art/Direction/knight-sheet";art.mkdir(parents=True)
    for name in ("ready","slash","lunge"):shutil.copy2(v.GAME/"Art/Direction/knight-sheet"/(name+".png"),art)
    for f in result["result"]["frames"]:
        dest=game/f["sprite"][6:];dest.parent.mkdir(parents=True,exist_ok=True);shutil.copy2(f["file"],dest)
    dotnet=v.ROOT/".tools/dotnet/dotnet.exe";tool=v.ROOT/"CharacterTool/bin/Debug/net8.0/CharacterTool.dll"
    def cli(*args):return subprocess.run([str(dotnet),str(tool),str(game),*args],capture_output=True,text=True,encoding="utf-8",check=True).stdout
    cli("demo","vss_test");before=json.loads(cli("get","vss_test"));cli("attach-coin","vss_test","golpe_runico","1","heads",result["manifest"]);after=json.loads(cli("get","vss_test"))
    b={a["id"]:a for a in before["animations"]};a={a["id"]:a for a in after["animations"]}
    check(len(a["coin2_heads"]["frames"])==8 and a["coin2_tails"]==b["coin2_tails"] and after["skills"]==before["skills"],"CharacterTool binds only the requested coin face, retaining stable IDs and skill math")
    cli("validate",str(game/"CharacterLibrary/vss_test.json"));check(True,"CharacterTool save/reload compatibility")
    check(all(v.sha(p)==h for p,h in hashes.items()),"input videos and GIF are unchanged")
    report={"passed":True,"checks":checks,"source":str(source_dir/"knight-demo.gif"),"mp4":str(source_dir/"knight-demo.mp4"),"session":mp4["session"],"manifest":result["manifest"],"ai_iou_on_fixture":iou,"export":exported,"run":str(run)}
    v.write_json(run/"results.json",report);print(json.dumps(report,ensure_ascii=False,indent=2));return report

if __name__=="__main__":main()
