"""Video to Sprite Studio v1. Offline JSON API shared by Godot and automation.

Usage: python studio.py request.json
No shell commands, network calls, package installs, or model downloads.
"""
from __future__ import annotations
import hashlib
import json
import math
import os
from pathlib import Path
import re
import subprocess
import sys
import uuid
from datetime import datetime, timezone
# Embedded Python can omit the script directory through its ._pth isolation.
# Add only this trusted helper directory, without changing its installation.
if str(Path(__file__).resolve().parent) not in sys.path:
    sys.path.insert(0,str(Path(__file__).resolve().parent))
import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageOps, ImageSequence

IMAGE_EXTS=(".png",".jpg",".jpeg",".webp",".bmp")

ROOT = Path(__file__).resolve().parents[2]
GAME = ROOT / "Game"
SESSION_ROOT = ROOT / "PrivateReview" / "VideoSpriteSessions"
MODEL = Path(os.environ.get("VSS_U2NET_MODEL", str(Path.home() / ".u2net/u2net.onnx")))
_network = None

def model_available():
    try: return MODEL.is_file()
    except OSError: return False

def sha(path):
    h=hashlib.sha256()
    with open(path,"rb") as f:
        for b in iter(lambda:f.read(1024*1024),b""): h.update(b)
    return h.hexdigest()

def write_json(path, value):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    tmp=path.with_name(path.name+"."+uuid.uuid4().hex+".tmp")
    tmp.write_text(json.dumps(value,ensure_ascii=False,indent=2,allow_nan=False),encoding="utf-8")
    tmp.replace(path)

def read(path): return json.loads(Path(path).read_text(encoding="utf-8-sig"))
def uid(prefix): return prefix+"-"+datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")+"-"+uuid.uuid4().hex[:8]
def progress(stage,index,total): print(json.dumps({"stage":stage,"done":index,"total":total}),file=sys.stderr,flush=True)
def ffmpeg():
    import imageio_ffmpeg
    return imageio_ffmpeg.get_ffmpeg_exe()

def doctor():
    return {"version":1,"python":sys.executable,"ffmpeg":ffmpeg(),"opencv":cv2.__version__,
            "ai_segmentation":model_available(),"model":str(MODEL),"model_downloads":False,
            "ai_pose_skeleton":False,"selection":"appearance/motion reconstruction; optional neural silhouettes"}

def checkpoint(path,s):
    path=Path(path)
    if path.exists():
        history=path.parent/"history";history.mkdir(exist_ok=True)
        (history/(uid("session")+".json")).write_bytes(path.read_bytes())
    write_json(path,s)

def resolve_inside(root, relative):
    p=(Path(root)/relative).resolve();p.relative_to(Path(root).resolve());return p

def import_media(request):
    paths=[Path(p).expanduser().resolve() for p in request.get("sources",[request.get("source","")])]
    if not paths or any(not p.is_file() for p in paths): raise ValueError("Arquivo de origem não encontrado.")
    if len(paths)>1 and any(p.suffix.lower() not in IMAGE_EXTS for p in paths): raise ValueError("Selecione um vídeo/GIF ou uma sequência de imagens.")
    ext=paths[0].suffix.lower()
    if ext not in (*IMAGE_EXTS,".gif",".mp4",".avi",".webm"): raise ValueError("Formato não suportado.")
    session_dir=SESSION_ROOT/uid("session");session_dir.mkdir(parents=True,exist_ok=False)
    originals=session_dir/"originals";originals.mkdir();thumbs=session_dir/"thumbs";thumbs.mkdir()
    fps=float(request.get("fps",24));warnings=[];timestamps=[];durations=[];timing=""
    if not 0<fps<=1000:raise ValueError("FPS inválido.")
    if ext==".gif":
        with Image.open(paths[0]) as gif:
            for i,frame in enumerate(ImageSequence.Iterator(gif)):
                ms=max(10,int(frame.info.get("duration",100)))
                timestamps.append(sum(durations));durations.append(ms)
                frame.convert("RGBA").save(originals/f"{i:06d}.png")
        timing="gif_duration";fps=1000*len(durations)/sum(durations)
    elif ext in IMAGE_EXTS:
        for i,path in enumerate(paths):
            with Image.open(path) as im: ImageOps.exif_transpose(im).convert("RGBA").save(originals/f"{i:06d}.png")
            timestamps.append(i*1000/fps);durations.append(1000/fps)
        timing="single_image" if len(paths)==1 else "configured_png_fps"
    else:
        # showinfo exposes decoded presentation timestamps, including variable-frame-rate media.
        cmd=[ffmpeg(),"-nostdin","-hide_banner","-n","-i",str(paths[0]),"-map","0:v:0","-an","-vf","showinfo","-vsync","0","-start_number","0","-pix_fmt","rgba",str(originals/"%06d.png")]
        p=subprocess.run(cmd,capture_output=True,text=True,encoding="utf-8",errors="replace",creationflags=getattr(subprocess,"CREATE_NO_WINDOW",0))
        (session_dir/"decode.log").write_text(p.stderr,encoding="utf-8")
        if p.returncode: raise ValueError("FFmpeg não conseguiu decodificar: "+p.stderr[-1800:])
        pts=[float(t)*1000 for t in re.findall(r"\bn:\s*\d+.*?\bpts_time:([-+\d.eE]+)",p.stderr)]
        match=re.search(r",\s*([\d.]+) fps",p.stderr)
        if match:fps=float(match.group(1))
        count=len(list(originals.glob("*.png")))
        if len(pts)==count and all(b>a for a,b in zip(pts,pts[1:])):
            timestamps=[v-pts[0] for v in pts];durations=[b-a for a,b in zip(timestamps,timestamps[1:])]+[1000/fps];timing="decoded_pts"
        else:
            timestamps=[i*1000/fps for i in range(count)];durations=[1000/fps]*count;timing="estimated_fps"
            warnings.append("PTS indisponíveis ou repetidos: duração estimada pelo FPS. Revise a timeline.")
    frames=[];size=None
    for i,file in enumerate(sorted(originals.glob("*.png"))):
        with Image.open(file) as im:
            if size is None:size=im.size
            if im.size!=size:raise ValueError("A sequência PNG precisa de um canvas consistente. Nenhum original foi alterado.")
            small=im.copy();small.thumbnail((140,92));small.save(thumbs/file.name)
        frames.append({"index":i,"pts_ms":round(timestamps[i],4),"duration_ms":round(durations[i],4),"file":str(file),"thumbnail":str(thumbs/file.name)})
    if not frames:raise ValueError("Nenhum frame decodificado.")
    s={"version":1,"id":session_dir.name,"source":{"files":[{"path":str(p),"sha256":sha(p)} for p in paths],"width":size[0],"height":size[1],"fps":fps,"duration_ms":timestamps[-1]+durations[-1],"frame_count":len(frames),"timing":timing},"frames":frames,"selected":[],"warnings":warnings,
       "settings":{"range_start":0,"range_end":len(frames)-1,"segmentation":"u2net" if model_available() else "chroma","roi":None,"key_color":"#00ff00","tolerance":55,"feather":12,"mode":"in_place","lock_y":False,"output_size":[min(4096,max(8,size[0])),min(4096,max(8,size[1]))],"origin":[.5,.85],"padding":4,"scale":1.0,"impact_index":-1,"anchors":{},"mask_overrides":{},"pixel":{"enabled":False,"logical_width":64,"colors":24,"dither":False,"outline":False,"palette":[]}}}
    path=session_dir/"session.json";write_json(path,s)
    return {"session":str(path),"data":s}

def append_images(request):
    paths=[Path(p).expanduser().resolve() for p in request.get("sources",[])]
    if not paths or any(not p.is_file() for p in paths): raise ValueError("Arquivo de imagem não encontrado.")
    if any(p.suffix.lower() not in IMAGE_EXTS for p in paths): raise ValueError("Selecione apenas imagens (PNG, JPG, WEBP, BMP).")
    path,s=load_session(request)
    session_dir=path.parent;originals=session_dir/"originals";thumbs=session_dir/"thumbs"
    fps=max(1.0,float(s["source"].get("fps",24)))
    start_index=len(s["frames"]);end_ms=float(s["source"].get("duration_ms",0));step_ms=1000/fps
    added=[]
    for offset,img_path in enumerate(paths):
        idx=start_index+offset
        out_file=originals/f"{idx:06d}.png";thumb_file=thumbs/f"{idx:06d}.png"
        with Image.open(img_path) as im:
            rgba=ImageOps.exif_transpose(im).convert("RGBA")
            rgba.save(out_file)
            small=rgba.copy();small.thumbnail((140,92));small.save(thumb_file)
        pts=end_ms+offset*step_ms
        s["source"]["files"].append({"path":str(img_path),"sha256":sha(img_path)})
        s["frames"].append({"index":idx,"pts_ms":round(pts,4),"duration_ms":round(step_ms,4),"file":str(out_file),"thumbnail":str(thumb_file)})
        added.append(idx)
    s["source"]["frame_count"]=len(s["frames"])
    s["source"]["duration_ms"]=end_ms+len(paths)*step_ms
    s["source"]["timing"]="image_collection"
    if int(s["settings"].get("range_end",start_index-1))==start_index-1:
        s["settings"]["range_end"]=len(s["frames"])-1
    checkpoint(path,s)
    return {"session":str(path),"data":s,"added_indices":added}

def load_session(request):
    path=Path(request["session"]).resolve();s=read(path)
    if s.get("version")!=1:raise ValueError("Versão de sessão não suportada.")
    if "settings" in request:s["settings"].update(request["settings"])
    if "selected" in request:s["selected"]=request["selected"]
    if "editor" in request:s["editor"]=request["editor"]
    validate_recipe(s,need_selection=False)
    return path,s

def validate_recipe(s,need_selection=True):
    count=len(s["frames"]);st=s["settings"]
    instance_ids=[f["instance_id"] for f in s["selected"] if f.get("instance_id")]
    if len(instance_ids)!=len(set(instance_ids)):raise ValueError("IDs de instância duplicados na sequência.")
    if not 0<=int(st["range_start"])<=int(st["range_end"])<count:raise ValueError("Trecho inválido.")
    if need_selection and not s["selected"]:raise ValueError("Selecione pelo menos um frame.")
    for f in s["selected"]:
        if not 0<=int(f["source_index"])<count or not 0<float(f["duration_ms"])<=60000:raise ValueError("Frame ou duração inválidos.")
    w,h=map(int,st["output_size"])
    if w<8 or h<8 or w>4096 or h>4096:raise ValueError("Canvas deve ter entre 8 e 4096 pixels por dimensão.")
    if st["mode"] not in ("in_place","preserve"):raise ValueError("Modo de alinhamento inválido.")
    if not 0<float(st["scale"])<=1:raise ValueError("Escala deve ser maior que 0 e no máximo 1 (encaixe sem corte).")
    if not all(0<float(x)<1 for x in st["origin"]):raise ValueError("Origem deve ficar dentro do canvas.")
    if int(st["padding"])<0 or int(st["padding"])*2>=min(w,h):raise ValueError("Margem inválida.")
    if st["segmentation"] not in ("u2net","chroma","alpha","grabcut"):raise ValueError("Método de máscara inválido.")

def roi_rect(s,index,shape=None):
    if shape is not None:h,w=shape[:2]
    else:w,h=s["source"]["width"],s["source"]["height"]
    rect=s["settings"].get("roi") or [0,0,w,h]
    x,y,rw,rh=map(int,rect);x=max(0,min(w-1,x));y=max(0,min(h-1,y));rw=min(w-x,max(1,rw));rh=min(h-y,max(1,rh))
    return x,y,rw,rh

def neural_mask(rgb):
    global _network
    if not MODEL.is_file():raise ValueError("Modelo U²-Net não encontrado. Nenhum download automático será feito.")
    if _network is None:
        import onnxruntime as ort
        opts=ort.SessionOptions();opts.intra_op_num_threads=min(8,os.cpu_count() or 4)
        _network=ort.InferenceSession(str(MODEL),sess_options=opts,providers=["CPUExecutionProvider"])
    small=np.asarray(Image.fromarray(rgb).resize((320,320),Image.Resampling.LANCZOS),dtype=np.float32)
    small/=max(float(small.max()),1.)
    small=(small-np.array([.485,.456,.406],np.float32))/np.array([.229,.224,.225],np.float32)
    inp=small.transpose(2,0,1)[None]
    prediction=_network.run([_network.get_outputs()[0].name],{_network.get_inputs()[0].name:inp})[0][0,0]
    span=float(prediction.max()-prediction.min())
    prediction=(prediction-prediction.min())/max(span,1e-8)
    return np.asarray(Image.fromarray(np.uint8(np.clip(prediction,0,1)*255)).resize((rgb.shape[1],rgb.shape[0]),Image.Resampling.LANCZOS))

def frame_mask(path,s,index,method=None,instance_id=None):
    st=s["settings"];method=method or st["segmentation"]
    rgba=np.asarray(Image.open(s["frames"][index]["file"]).convert("RGBA"));h,w=rgba.shape[:2]
    engine_document=st.get("sprite_engine",{})
    if instance_id is not None and engine_document.get("mode")=="sequence":
        entry=engine_document.get("instances",{}).get(str(instance_id))
        if entry:
            if entry.get("source_index")!=index:raise ValueError("Máscara de instância aponta para outra origem.")
            mask_file=entry.get("mask") or entry.get("mask_original")
            rgba_file=entry.get("rgba") or entry.get("rgba_original")
            mask=np.asarray(Image.open(mask_file).convert("L"))
            presentation=np.asarray(Image.open(rgba_file).convert("RGBA"))
            if mask.shape!=(h,w) or presentation.shape!=rgba.shape:raise ValueError("Máscara/RGBA da instância deve preservar o canvas original.")
            return presentation.copy(),mask,{"method":"sprite_engine_instance","ambiguity":0.0,"cache":entry.get("cache_key"),"instance_id":instance_id,"presentation_alpha":presentation[:,:,3].copy()}
        # Keep pre-existing manual corrections without running any AI on the rest.
        legacy_override=st.get("mask_overrides",{}).get(str(index))
        if legacy_override:
            mask=np.asarray(Image.open(legacy_override).convert("L"))
            if mask.shape!=(h,w):raise ValueError("Máscara manual deve ter as dimensões do vídeo.")
            return rgba,np.minimum(mask,rgba[:,:,3]),{"method":"sequence_existing_manual","ambiguity":0.0,"instance_id":instance_id}
        # Processing a marked subset must not silently segment the rest on export.
        return rgba,rgba[:,:,3].copy(),{"method":"sequence_unprocessed_alpha","ambiguity":0.0,"instance_id":instance_id}
    x,y,rw,rh=roi_rect(s,index,rgba.shape);crop=rgba[y:y+rh,x:x+rw]
    override=st.get("mask_overrides",{}).get(str(index))
    if override:
        mask=np.asarray(Image.open(override).convert("L"))
        if mask.shape!=(h,w):raise ValueError("Máscara manual deve ter as dimensões do vídeo.")
        engine=st.get("sprite_engine",{}).get("frames",{}).get(str(index),{})
        if engine.get("mask")==override and engine.get("rgba"):
            presentation=np.asarray(Image.open(engine["rgba"]).convert("RGBA"))
            if presentation.shape!=rgba.shape:raise ValueError("Sprite Engine: RGBA deve preservar o canvas original.")
            return presentation.copy(),mask,{"method":"sprite_engine","ambiguity":0.0,"cache":engine.get("cache_key"),"presentation_alpha":presentation[:,:,3].copy()}
        return rgba,np.minimum(mask,rgba[:,:,3]),{"method":"manual","ambiguity":0.0}
    key=hashlib.sha256(json.dumps([index,method,[x,y,rw,rh],st.get("key_color"),st.get("tolerance"),st.get("feather"),str(MODEL),MODEL.stat().st_mtime_ns if model_available() else 0]).encode()).hexdigest()[:24]
    cache=Path(path).parent/"masks";cache.mkdir(exist_ok=True);dest=cache/(key+".png")
    if dest.exists():mask=np.asarray(Image.open(dest).convert("L"))
    else:
        if method=="u2net":part=neural_mask(crop[:,:,:3])
        elif method=="alpha":part=crop[:,:,3]
        elif method=="chroma":
            c=st.get("key_color","#00ff00").lstrip("#");color=np.array([int(c[i:i+2],16) for i in (0,2,4)])
            distance=np.linalg.norm(crop[:,:,:3].astype(float)-color,axis=2)
            part=np.uint8(np.clip((distance-float(st.get("tolerance",55)))/max(1,float(st.get("feather",12))),0,1)*255)
        else:
            if min(rw,rh)<5:raise ValueError("Região muito pequena para GrabCut.")
            labels=np.zeros((rh,rw),np.uint8);cv2.setRNGSeed(0)
            cv2.grabCut(crop[:,:,:3].copy(),labels,(1,1,rw-2,rh-2),np.zeros((1,65)),np.zeros((1,65)),5,cv2.GC_INIT_WITH_RECT)
            part=np.uint8((labels==cv2.GC_FGD)|(labels==cv2.GC_PR_FGD))*255
        mask=np.zeros((h,w),np.uint8);mask[y:y+rh,x:x+rw]=np.minimum(part,crop[:,:,3]);Image.fromarray(mask).save(dest)
    occupied=mask>20
    ambiguity=float(np.mean((mask>30)&(mask<225)))
    n,_,stats,_=cv2.connectedComponentsWithStats(np.uint8(occupied),8)
    components=sum(int(stats[i,cv2.CC_STAT_AREA])>max(20,int(occupied.sum())*.08) for i in range(1,n))
    return rgba,mask,{"method":method,"ambiguity":ambiguity,"components":int(components),"cache":str(dest)}

def choose_frames(features,times,n):
    """Greedy temporal reconstruction error; retains endpoints and non-redundant extremes."""
    if n<1 or n>len(features):raise ValueError("Quantidade deve caber no trecho selecionado.")
    if n==1:return [int(np.argmax(np.linalg.norm(features-features.mean(axis=0),axis=1)))]
    chosen={0,len(features)-1};features=np.asarray(features,np.float32)
    while len(chosen)<n:
        score=np.full(len(features),-1.,float)
        ordered=sorted(chosen)
        for a,b in zip(ordered,ordered[1:]):
            for j in range(a+1,b):
                t=(times[j]-times[a])/max(1e-9,times[b]-times[a])
                expected=features[a]*(1-t)+features[b]*t
                error=float(np.mean((features[j]-expected)**2))
                diversity=min(float(np.mean((features[j]-features[k])**2)) for k in chosen)
                score[j]=error+.25*diversity+1e-9*min(j-a,b-j)
        chosen.add(int(np.argmax(score)))
    return sorted(chosen)

def analyze(request):
    path,s=load_session(request);st=s["settings"];start,end=int(st["range_start"]),int(st["range_end"])
    mode=request.get("method","motion");features=[];times=[];stats=[]
    for index in range(start,end+1):
        rgba=np.asarray(Image.open(s["frames"][index]["file"]).convert("RGBA"));x,y,w,h=roi_rect(s,index,rgba.shape)
        gray=cv2.cvtColor(rgba[y:y+h,x:x+w,:3],cv2.COLOR_RGB2GRAY)
        small=cv2.resize(gray,(24,24),interpolation=cv2.INTER_AREA).astype(np.float32)/255
        if mode=="ai":
            _,mask,info=frame_mask(path,s,index,"u2net")
            silhouette=cv2.resize(mask[y:y+h,x:x+w],(24,24),interpolation=cv2.INTER_AREA).astype(np.float32)/255
            features.append(np.r_[small.ravel()*.35,silhouette.ravel()]);stats.append(info)
        else:features.append(small.ravel())
        times.append(s["frames"][index]["pts_ms"]);progress("Analisando movimento",index-start+1,end-start+1)
    chosen=choose_frames(features,times,int(request.get("count",8)));indices=[start+i for i in chosen]
    selected=[]
    for p,i in enumerate(indices):
        duration=s["frames"][indices[p+1]]["pts_ms"]-s["frames"][i]["pts_ms"] if p+1<len(indices) else s["frames"][end]["pts_ms"]+s["frames"][end]["duration_ms"]-s["frames"][i]["pts_ms"]
        selected.append({"source_index":i,"duration_ms":max(1,round(duration))})
    change=float(np.mean(np.std(np.array(features),axis=0)))
    notes=["Seleção baseada em variação visual/temporal. Não identifica ossos, anatomia, impacto ou intenção do golpe."]
    if change<.015:notes.append("Pouca variação detectada; frames podem ser redundantes. Revise manualmente.")
    if mode=="ai":notes.append("IA efetiva: silhuetas U²-Net; seleção das poses por erro de reconstrução temporal, sem classificação semântica.")
    if not st.get("roi"):notes.append("Sem região de personagem: cenário e outros sujeitos podem influenciar a seleção.")
    s["selected"]=selected;s["settings"]["impact_index"]=-1;s["analysis"]={"method":mode,"variation":change,"notes":notes,"frames":indices,"mask_quality":stats};checkpoint(path,s)
    return {"session":str(path),"data":s,"analysis":s["analysis"]}

def select(request):
    path,s=load_session(request);validate_recipe(s);checkpoint(path,s);return {"session":str(path),"data":s}

def recipe_hash(s):
    selected=s["selected"]
    if s["settings"].get("sprite_engine",{}).get("mode")!="sequence":
        # Adding stable IDs to an old recipe must not invalidate its existing render.
        selected=[{k:v for k,v in frame.items() if k!="instance_id"} for frame in selected]
    settings=s["settings"]
    if "last_engine" in settings.get("sprite_engine",{}):
        settings={**settings,"sprite_engine":{k:v for k,v in settings["sprite_engine"].items() if k!="last_engine"}}
    relevant={"selected":selected,"settings":settings}
    return hashlib.sha256(json.dumps(relevant,sort_keys=True,allow_nan=False).encode()).hexdigest()

def palette_frames(images,options):
    colors=int(options.get("colors",24))
    if not 2<=colors<=255:raise ValueError("Paleta deve ter entre 2 e 255 cores.")
    custom=options.get("palette",[])
    if custom:
        if not 1<=len(custom)<=255:raise ValueError("Paleta personalizada inválida.")
        palette=[]
        for c in custom:
            c=c.lstrip("#");palette.extend(int(c[i:i+2],16) for i in (0,2,4))
        palette+=(palette[:3]*256);palette=palette[:768]
    else:
        samples=np.concatenate([np.asarray(im)[:,:,:3][np.asarray(im)[:,:,3]>32] for im in images],axis=0)
        if len(samples)==0:raise ValueError("Nenhum pixel visível para quantizar.")
        samples=samples[::max(1,len(samples)//200000)]
        strip=Image.fromarray(samples.reshape(1,-1,3));pal=strip.quantize(colors=colors,method=Image.Quantize.MEDIANCUT);palette=pal.getpalette()
    ref=Image.new("P",(1,1));ref.putpalette(palette)
    output=[]
    for im in images:
        alpha=im.getchannel("A");rgb=im.convert("RGB").quantize(palette=ref,dither=Image.Dither.FLOYDSTEINBERG if options.get("dither") else Image.Dither.NONE).convert("RGBA");rgb.putalpha(alpha);output.append(rgb)
    return output,palette

def despill(rgba, key):
    """Optional key-color suppression. Never applied silently to neural/alpha imports."""
    c=np.array([int(key.lstrip('#')[i:i+2],16) for i in (0,2,4)],float)
    dominant=int(np.argmax(c));others=[i for i in range(3) if i!=dominant]
    if c[dominant]-max(c[others])<40:
        return rgba
    out=rgba.copy();rgb=out[:,:,:3].astype(float)
    rgb[:,:,dominant]=np.minimum(rgb[:,:,dominant],np.maximum(rgb[:,:,others[0]],rgb[:,:,others[1]]))
    out[:,:,:3]=np.uint8(rgb)
    return out

def support_estimate(mask, box):
    """Silhouette heuristic, not anatomical foot detection; returns diagnostics."""
    x0,y0,x1,y1=box;h=y1-y0;w=x1-x0
    yy,xx=np.where(mask>128)
    body=(yy>=y0+h*.50)&(yy<y0+h*.84)
    if np.count_nonzero(body)<20:return [float((x0+x1)/2),float(y1-1)],0.0
    center=float(np.median(xx[body]));spread=max(4.0,float(np.percentile(xx[body],85)-np.percentile(xx[body],15)))
    band=(yy>=y0+h*.68)&(np.abs(xx-center)<=spread*.55)
    if np.count_nonzero(band)<20:return [center,float(y1-1)],0.1
    # Reject sparse extremities near the very bottom, often weapon tips.
    rows=np.bincount(yy[band],minlength=mask.shape[0]);threshold=max(2,int(spread*.06))
    supported=np.flatnonzero(rows>=threshold)
    supported=supported[supported>=y0+h*.68]
    if len(supported)==0:return [center,float(y1-1)],0.1
    foot_y=int(supported[-1]);foot=(yy>=foot_y-max(2,h*.08))&(yy<=foot_y)&(np.abs(xx-center)<=spread*.55)
    # Horizontal support must not jump between separated feet or a sword tip.
    # The torso/lower-body band is more stable in the observed kneeling sequence.
    foot_x=center
    confidence=min(1.,np.count_nonzero(foot)/max(20.,spread*h*.025))
    return [foot_x,float(foot_y)],float(confidence)

def process(request):
    path,s=load_session(request);validate_recipe(s);st=s["settings"];warnings=list(s.get("warnings",[]));items=[];bounds=[];anchors=[];confidences=[];manual=[]
    from pose_rig import derived_image
    w,h=map(int,st["output_size"]);origin=np.array(st["origin"],float)*[w,h];pad=int(st["padding"])
    ordinary=[j for j,chosen in enumerate(s["selected"]) if "pose_rig" not in chosen]
    ordinary_set=set(ordinary)
    if ordinary:warnings.append("Apoio estimado pela silhueta, sem identificação anatômica: armas e poses incomuns podem alterar a referência. Revise ou marque a origem manual.")
    for j,chosen in enumerate(s["selected"]):
        if j not in ordinary_set:
            pose,fitted=derived_image(chosen["pose_rig"],(w,h),st["origin"])
            rgba=np.asarray(pose);alpha=rgba[:,:,3]
            bounds.append(list(pose.getchannel("A").getbbox()))
            anchors.append(origin.copy());confidences.append(1.0);manual.append(True)
            items.append((rgba,alpha,{"mode":"pose_rig","sha256":chosen["pose_rig"]["sha256"],"fitted":fitted}))
            if fitted:warnings.append("Articulação 2D: pose encaixada proporcionalmente no canvas da sequência.")
            progress("Carregando pose RGBA",j+1,len(s["selected"]))
            continue
        i=int(chosen["source_index"]);rgba,mask,info=frame_mask(path,s,i,instance_id=chosen.get("instance_id"))
        yy,xx=np.where(mask>8)
        if len(xx)==0:raise ValueError(f"Frame {i}: máscara vazia. Corrija a região, o método ou a máscara.")
        cutout_box=[int(xx.min()),int(yy.min()),int(xx.max()+1),int(yy.max()+1)]
        visible=info.pop("presentation_alpha",mask)
        vy,vx=np.where(visible>8);box=[int(vx.min()),int(vy.min()),int(vx.max()+1),int(vy.max()+1)];bounds.append(box)
        estimated,confidence=support_estimate(mask,cutout_box);override=st.get("anchors",{}).get(str(i));anchor=override or estimated
        confidences.append(confidence);manual.append(override is not None)
        if override is None and confidence<.5:warnings.append(f"Frame {i+1}: apoio corporal incerto; estimativa de silhueta, confira ou defina origem manual.")
        anchors.append(np.array(anchor,dtype=float));rgba=rgba.copy();rgba[:,:,3]=visible
        if st.get("despill",False):rgba=despill(rgba,st.get("key_color","#00ff00"))
        items.append((rgba,mask,info))
        if info.get("components",0)>1:warnings.append(f"Frame {i}: múltiplas partes relevantes; confirme que pertencem ao mesmo personagem.")
        if info["ambiguity"]>.12:warnings.append(f"Frame {i}: bordas incertas na máscara; revise armas finas e cabelo.")
        if box[0]==0 or box[1]==0 or box[2]==rgba.shape[1] or box[3]==rgba.shape[0]:warnings.append(f"Frame {i}: conteúdo toca a borda da origem; partes já cortadas no vídeo não podem ser recuperadas.")
        progress("Separando personagem",j+1,len(s["selected"]))
    anchors=np.array(anchors);raw_anchors=anchors.copy()
    for previous,j in zip(ordinary,ordinary[1:]):
        if manual[j]:continue
        threshold=max(20,(bounds[j][2]-bounds[j][0])*.10)
        if abs(raw_anchors[j][0]-raw_anchors[previous][0])>threshold:
            confidences[j]=min(confidences[j],.35)
            warnings.append(f"Frame {s['selected'][j]['source_index']+1}: mudança brusca da estimativa de apoio; pode ser movimento real ou erro, confira manualmente.")
    if st["mode"]=="in_place":
        for previous,j,next_index in zip(ordinary,ordinary[1:],ordinary[2:]):
            if manual[j]:continue
            neighbors=(raw_anchors[previous]+raw_anchors[next_index])/2
            threshold=max(8,(bounds[j][2]-bounds[j][0])*.18)
            if np.linalg.norm(raw_anchors[j]-neighbors)>threshold and np.linalg.norm(raw_anchors[previous]-raw_anchors[next_index])<threshold:
                anchors[j]=neighbors;warnings.append(f"Frame {s['selected'][j]['source_index']+1}: salto isolado de âncora reduzido por referência temporal; revise.")
    baseline=anchors[ordinary[0]].copy() if ordinary else origin.copy();adjusted=[]
    for anchor in anchors:
        a=baseline.copy()
        if st["mode"]=="in_place":a[0]=anchor[0]
        if st.get("lock_y"):a[1]=anchor[1]
        adjusted.append(a)
    if st.get("lock_y"):warnings.append("Alinhamento vertical ativado: pode remover saltos intencionais. Desative para preservar a altura original.")
    scale=1.0
    if ordinary:
        lo=np.min([np.array(bounds[j][:2])-adjusted[j] for j in ordinary],axis=0)
        hi=np.max([np.array(bounds[j][2:])-adjusted[j] for j in ordinary],axis=0)
        scale=min((origin[0]-pad)/max(.01,-lo[0]),(w-origin[0]-pad)/max(.01,hi[0]),(origin[1]-pad)/max(.01,-lo[1]),(h-origin[1]-pad)/max(.01,hi[1]))*float(st["scale"])
    if st.get("despill",False):warnings.append("Supressão da cor-chave ativada: pode alterar cores legítimas semelhantes ao fundo. Compare o original.")
    rendered=[];metrics=[]
    for j,((rgba,mask,info),a) in enumerate(zip(items,adjusted)):
        if j not in ordinary_set:
            rendered.append(Image.fromarray(rgba))
            metrics.append({"alpha_area":int((mask>128).sum()),"source_bounds":bounds[j],"mean_rgb":[0,0,0],
                            "source_anchor":origin.tolist(),"raw_anchor":origin.tolist(),"anchor_confidence":1.0,
                            "anchor_method":"pose_rig","root_motion":[0.0,0.0],"mask":info})
            continue
        shift=origin-a*scale;matrix=np.array([[scale,0,shift[0]],[0,scale,shift[1]]],np.float32)
        premul=rgba.astype(np.float32)/255;premul[:,:,:3]*=premul[:,:,3:4]
        out=cv2.warpAffine(premul,matrix,(w,h),flags=cv2.INTER_LINEAR,borderMode=cv2.BORDER_CONSTANT)
        out[:,:,:3]=np.divide(out[:,:,:3],out[:,:,3:4],out=np.zeros_like(out[:,:,:3]),where=out[:,:,3:4]>.00001)
        rendered.append(Image.fromarray(np.uint8(np.clip(out,0,1)*255)))
        metrics.append({"alpha_area":int((mask>128).sum()),"source_bounds":bounds[j],"mean_rgb":rgba[:,:,:3][mask>128].mean(axis=0).tolist() if (mask>128).any() else [0,0,0],"source_anchor":anchors[j].tolist(),"raw_anchor":raw_anchors[j].tolist(),"anchor_confidence":confidences[j],"anchor_method":"manual" if manual[j] else "silhouette_support_estimate","root_motion":((anchors[j]-baseline)*scale).tolist(),"mask":info})
    pixel=st.get("pixel",{});palette=None
    if pixel.get("enabled") and ordinary:
        logical=int(pixel.get("logical_width",64))
        if not 8<=logical<=w:raise ValueError("Resolução lógica deve estar entre 8 e a largura de saída.")
        small_h=max(1,round(h*logical/w));small=[rendered[j].resize((logical,small_h),Image.Resampling.BOX) for j in ordinary]
        small,palette=palette_frames(small,pixel)
        if pixel.get("outline"):
            for im in small:
                a=np.array(im.getchannel("A"));expanded=cv2.dilate(a,np.ones((3,3),np.uint8));bg=Image.new("RGBA",im.size,(18,14,19,0));bg.putalpha(Image.fromarray(expanded));bg.alpha_composite(im);im.paste(bg)
        for j,im in zip(ordinary,small):rendered[j]=im.resize((w,h),Image.Resampling.NEAREST)
    # Per-selected-frame output-space correction, around the fixed canvas origin.
    # Do not alter the source or the automatic anchor; edits survive reprocessing.
    untransformed=[im.copy() for im in rendered]
    for j,chosen in enumerate(s["selected"]):
        t=chosen.get("transform",{});x=float(t.get("x",0));y=float(t.get("y",0));sx=float(t.get("sx",1));sy=float(t.get("sy",1))
        if not all(math.isfinite(v) for v in (x,y,sx,sy)) or not .05<=sx<=5 or not .05<=sy<=5 or abs(x)>8192 or abs(y)>8192:raise ValueError("Transformação manual inválida.")
        if (x,y,sx,sy)!=(0,0,1,1):
            a=np.asarray(rendered[j]).astype(np.float32)/255;a[:,:,:3]*=a[:,:,3:4]
            matrix=np.array([[sx,0,origin[0]*(1-sx)+x],[0,sy,origin[1]*(1-sy)+y]],np.float32)
            out=cv2.warpAffine(a,matrix,(w,h),flags=cv2.INTER_LINEAR,borderMode=cv2.BORDER_CONSTANT)
            out[:,:,:3]=np.divide(out[:,:,:3],out[:,:,3:4],out=np.zeros_like(out[:,:,:3]),where=out[:,:,3:4]>.00001)
            rendered[j]=Image.fromarray(np.uint8(np.clip(out,0,1)*255))
    if min(w,h)<=96 or scale<.15:warnings.append("Resolução/escala pequena: detalhes finos podem desaparecer. Revise em zoom e considere canvas maior.")
    for i in range(1,len(metrics)):
        if i not in ordinary_set or i-1 not in ordinary_set:continue
        ratio=metrics[i]["alpha_area"]/max(1,metrics[i-1]["alpha_area"])
        if ratio<.55 or ratio>1.8:warnings.append(f"Transição {i-1} → {i}: área da silhueta varia muito; pode ser pose real ou falha da máscara.")
        movement=np.linalg.norm(anchors[i]-anchors[i-1])
        if movement>max(s["source"]["width"],s["source"]["height"])*.2:warnings.append(f"Transição {i-1} → {i}: deslocamento grande; revise a origem, sem apagar um dash intencional.")
        color_delta=np.linalg.norm(np.array(metrics[i]["mean_rgb"])-metrics[i-1]["mean_rgb"])
        if color_delta>45:warnings.append(f"Transição {i-1} → {i}: variação de cor forte; pode ser iluminação, efeito ou fundo residual.")
        prev=np.array(bounds[i-1][2:])-bounds[i-1][:2];cur=np.array(bounds[i][2:])-bounds[i][:2]
        if np.any(cur/np.maximum(prev,1)>1.65) or np.any(cur/np.maximum(prev,1)<.6):warnings.append(f"Transição {i-1} → {i}: extensão da silhueta mudou muito; confira arma/membros e mudanças de pose reais.")
    output=GAME/"CharacterLibrary/assets/video"/s["id"]/uid("render");output.mkdir(parents=True,exist_ok=False)
    result=[];mask_paths=[]
    for j,(im,chosen) in enumerate(zip(rendered,s["selected"])):
        from ghosting import composite
        im=composite(im,chosen.get("ghosts",[]),GAME,origin)
        filename=output/f"sprite-{j:03d}.png";im.save(filename)
        base_filename=output/f"base-{j:03d}.png";untransformed[j].save(base_filename)
        mask_path=output/f"mask-{j:03d}.png";Image.fromarray(items[j][1]).save(mask_path);mask_paths.append(str(mask_path))
        result.append({"sprite":"res://"+filename.relative_to(GAME).as_posix(),"file":str(filename),"base_file":str(base_filename),"duration_ms":round(chosen["duration_ms"]),"source_index":chosen["source_index"],"source_pts_ms":s["frames"][chosen["source_index"]]["pts_ms"],"root_motion":metrics[j]["root_motion"],"manual_transform":chosen.get("transform",{}),"ghosts":chosen.get("ghosts",[])})
        if chosen.get("instance_id"):result[-1]["instance_id"]=chosen["instance_id"]
        if "pose_rig" in chosen:result[-1]["pose_rig_sha256"]=chosen["pose_rig"]["sha256"]
    impact=int(st.get("impact_index",-1))
    if not -1<=impact<len(result):raise ValueError("Impacto fora da seleção.")
    manifest={"version":1,"kind":"video-sprite-animation","id":output.name,"session":str(path),"recipe_sha256":recipe_hash(s),"source":s["source"],"frames":result,"masks":mask_paths,"sprite_size":[w,h],"origin":st["origin"],"fps":1000*len(result)/sum(f["duration_ms"] for f in result),"speed":1.0,"impact_frame":impact,"mode":st["mode"],"uniform_scale":scale,"palette":palette,"metrics":metrics,"warnings":list(dict.fromkeys(warnings)),"segmentation":st["segmentation"] if ordinary else "pose_rig","model_sha256":sha(MODEL) if ordinary and st["segmentation"]=="u2net" and st.get("sprite_engine",{}).get("mode")!="sequence" else None}
    if ordinary and st.get("sprite_engine",{}).get("mode")=="sequence":
        manifest["segmentation"]="sprite_engine_instances";manifest["model_sha256"]=None
        manifest["sprite_engine"]={"version":2,"engines":sorted({st["sprite_engine"].get("instances",{}).get(s["selected"][j].get("instance_id"),{}).get("engine","original_alpha") for j in ordinary})}
    dest=output/"animation.json";write_json(dest,manifest);s["result"]=str(dest);checkpoint(path,s)
    return {"session":str(path),"data":s,"manifest":str(dest),"result":manifest}

def validate_manifest(manifest):
    errors=[]
    if manifest.get("version")!=1 or manifest.get("kind")!="video-sprite-animation":errors.append("Formato não suportado.")
    frames=manifest.get("frames",[])
    if not frames:errors.append("Sem frames.")
    for f in frames:
        try:
            sprite=f["sprite"]
            if not sprite.startswith("res://"):raise ValueError("Caminho precisa de res://")
            p=resolve_inside(GAME,sprite[6:])
            with Image.open(p) as im:
                if im.mode!="RGBA" or list(im.size)!=manifest["sprite_size"]:errors.append("PNG deve ser RGBA com canvas uniforme.")
            if f["duration_ms"]<=0:errors.append("Duração inválida.")
        except Exception as e:errors.append(str(e))
    if not -1<=manifest.get("impact_frame",-1)<len(frames):errors.append("Impacto inválido.")
    return errors

def export(request):
    manifest=read(request["manifest"]);errors=validate_manifest(manifest)
    if errors:raise ValueError(" | ".join(errors))
    destination=Path(request.get("destination",str(Path(request["manifest"]).parent/uid("export")))).resolve()
    ims=[Image.open(resolve_inside(GAME,f["sprite"][6:])).convert("RGBA") for f in manifest["frames"]]
    return export_images(manifest,ims,destination,request.get("columns"),exist_ok=bool(request.get("allow_existing",False)))

def export_images(manifest,ims,destination,columns=None,exist_ok=False):
    destination.mkdir(parents=True,exist_ok=exist_ok)
    w,h=manifest["sprite_size"]
    cols=max(1,int(columns if columns is not None else math.ceil(math.sqrt(len(ims)))));rows=math.ceil(len(ims)/cols)
    sheet=Image.new("RGBA",(w*cols,h*rows));rects=[]
    for i,im in enumerate(ims):
        im.save(destination/f"frame-{i:03d}.png");x=i%cols*w;y=i//cols*h;sheet.paste(im,(x,y));rects.append([x,y,w,h])
    sheet.save(destination/"spritesheet.png")
    # GIF uses one shared palette with index 255 reserved for binary transparency.
    quantized,palette=palette_frames(ims,{"colors":255});gif=[]
    pal=Image.new("P",(1,1));pal.putpalette(palette)
    has_ghosts=any(f.get("ghosts") for f in manifest["frames"])
    for im in quantized:
        q=im.convert("RGB").quantize(palette=pal,dither=Image.Dither.NONE);a=np.array(q);alpha=np.asarray(im)[:,:,3]
        if has_ghosts:
            # GIF has no fractional alpha. Stable ordered coverage keeps a 35%
            # ghost visible on transparent areas instead of deleting it at 50%.
            bayer=np.array([[0,8,2,10],[12,4,14,6],[3,11,1,9],[15,7,13,5]],dtype=float)
            threshold=np.tile((bayer+.5)*16,(math.ceil(h/4),math.ceil(w/4)))[:h,:w]
            a[alpha<=threshold]=255
        else:a[alpha<128]=255
        out=Image.fromarray(a,"P");out.putpalette(palette);out.info["transparency"]=255;gif.append(out)
    gif_loop={} if manifest.get("loop") is False else {"loop":0}
    gif[0].save(destination/"preview.gif",save_all=True,append_images=gif[1:],duration=[max(10,round(f["duration_ms"]/10)*10) for f in manifest["frames"]],disposal=2,transparency=255,optimize=False,**gif_loop)
    lines=[f'[gd_resource type="SpriteFrames" load_steps={len(ims)+1} format=3]']
    for i in range(len(ims)):lines.append(f'[ext_resource type="Texture2D" path="frame-{i:03d}.png" id="{i+1}"]')
    frames=",\n".join('{"duration": '+str(f["duration_ms"]*manifest["fps"]/1000)+', "texture": ExtResource("'+str(i+1)+'")}' for i,f in enumerate(manifest["frames"]))
    godot_loop="true" if manifest.get("loop",False) else "false"
    lines+=['[resource]','animations = [{"name": &"imported", "loop": '+godot_loop+', "speed": '+str(manifest["fps"])+', "frames": ['+frames+']}]']
    (destination/"animation.tres").write_text("\n".join(lines),encoding="utf-8")
    exported=dict(manifest);exported["sheet_rects"]=rects;exported["exported_pngs"]=[f"frame-{i:03d}.png" for i in range(len(ims))];write_json(destination/"manifest.json",exported)
    return {"directory":str(destination),"sheet":str(destination/"spritesheet.png"),"gif":str(destination/"preview.gif"),"godot":str(destination/"animation.tres"),"warnings":["GIF tem transparência binária e duração quantizada a 10 ms. Os PNGs preservam alpha completo."]+(["Afterimage em GIF usa dithering de transparência para manter fantasmas de baixa opacidade visíveis; use PNG RGBA no Godot para alpha contínuo."] if has_ghosts else [])}

def save_ready(request):
    ident=uid("animation")
    dest=GAME/"Animations"/"Ready"/ident
    export({"manifest":request["manifest"],"destination":str(dest)})
    return publish_ready(dest,request)

def publish_ready(dest,request):
    ident=dest.name
    m=read(dest/"manifest.json")
    m["id"]=ident
    m["name"]=str(request.get("name") or ident)[:120]
    m["category"]=str(request.get("category") or "Skills")[:60]
    m["preview"]="res://Animations/Ready/"+ident+"/preview.gif"
    for i,frame in enumerate(m["frames"]):
        frame["sprite"]=f"res://Animations/Ready/{ident}/frame-{i:03d}.png"
        frame.pop("file",None)
        frame.pop("base_file",None)
    # The ready package has no dependency on the original machine's paths.
    m.pop("session",None);m.pop("masks",None)
    m["source"]={"files":[]}
    write_json(dest/"animation.json",m)
    return {"id":ident,"manifest":str(dest/"animation.json"),"preview":m["preview"]}

def import_ready_gif(request):
    import shutil
    src=Path(request["source"]).expanduser().resolve()
    if src.suffix.lower()!=".gif" or not src.is_file():raise ValueError("Selecione um arquivo GIF existente.")
    ident=uid("animation");dest=GAME/"Animations"/"Ready"/ident
    with Image.open(src) as gif:
        count=getattr(gif,"n_frames",1)
        if count<1 or count>2000 or gif.width>4096 or gif.height>4096:raise ValueError("GIF excede os limites de frames ou canvas.")
        size=list(gif.size);frames=[];dest.mkdir(parents=True,exist_ok=False)
        for i,frame in enumerate(ImageSequence.Iterator(gif)):
            frame.convert("RGBA").save(dest/f"frame-{i:03d}.png")
            frames.append({"sprite":f"res://Animations/Ready/{ident}/frame-{i:03d}.png","duration_ms":max(10,int(frame.info.get("duration",100))),"source_index":i,"root_motion":[0.0,0.0]})
    shutil.copyfile(src,dest/"preview.gif")
    m={"version":1,"kind":"video-sprite-animation","id":ident,"name":src.stem,"category":"Importados","preview":f"res://Animations/Ready/{ident}/preview.gif","frames":frames,"sprite_size":size,"origin":[0.5,0.85],"fps":1000*len(frames)/sum(f["duration_ms"] for f in frames),"speed":1.0,"impact_frame":-1,"mode":"in_place","source":{"files":[]},"recipe_sha256":sha(src)}
    write_json(dest/"animation.json",m)
    return {"id":ident,"manifest":str(dest/"animation.json")}

def dispatch(r):
    op=r["op"]
    if op=="pose-rig-package":
        from pose_rig import package
        return package(r,export_images,publish_ready)
    if op.startswith("sprite-engine-"):
        import sprite_engine
        return sprite_engine.dispatch(r)
    if op=="doctor":return doctor()
    if op in ("save","load"):
        path,s=load_session(r)
        if op=="save":checkpoint(path,s)
        manifest=None;result=None
        if s.get("result") and Path(s["result"]).is_file():
            candidate=read(s["result"])
            if candidate.get("recipe_sha256")==recipe_hash(s):manifest=s["result"];result=candidate
        return {"session":str(path),"data":s,"manifest":manifest,"result":result}
    if op in ("import","extract"):return import_media(r)
    if op=="append-images":return append_images(r)
    if op in ("analyze","analyze-poses"):return analyze(r)
    if op=="select":return select(r)
    if op in ("process","remove-background","align","pixel-art"):return process(r)
    if op=="validate":
        errors=validate_manifest(read(r["manifest"]));return {"valid":not errors,"errors":errors}
    if op=="export":return export(r)
    if op=="save-ready":return save_ready(r)
    if op=="import-ready-gif":return import_ready_gif(r)
    raise ValueError("Operação desconhecida: "+op)

if __name__=="__main__":
    # ._pth-based portable Python ignores PYTHONUTF8; the JSON protocol is UTF-8.
    for stream in (sys.stdout,sys.stderr):
        if hasattr(stream,"reconfigure"):stream.reconfigure(encoding="utf-8")
    try:
        request=read(sys.argv[1]);result=dispatch(request);print(json.dumps({"ok":True,**result},ensure_ascii=False,allow_nan=False))
    except Exception as e:
        print(json.dumps({"ok":False,"error":str(e)},ensure_ascii=False));sys.exit(1)
