"""Non-destructive afterimage layers. Independent from editor onion-skin overlays."""
import math
from pathlib import Path
import cv2
import numpy as np
from PIL import Image

def render_layer(layer, game, size, origin):
    source=layer.get('sprite','')
    if not source.startswith('res://'):raise ValueError('Fantasma precisa de um sprite res://.')
    root=Path(game).resolve();path=(root/source[6:]).resolve()
    if root not in path.parents or not path.is_file():raise ValueError('Sprite do fantasma ausente ou fora do projeto.')
    im=Image.open(path).convert('RGBA').resize(tuple(size),Image.Resampling.BILINEAR)
    base=layer.get('source_transform',{});sx=float(layer.get('sx',1));sy=float(layer.get('sy',1));x=float(layer.get('x',0));y=float(layer.get('y',0));opacity=float(layer.get('opacity',.35))
    if not all(math.isfinite(v) for v in (sx,sy,x,y,opacity)) or not .05<=sx<=5 or not .05<=sy<=5 or not 0<=opacity<=1 or abs(x)>8192 or abs(y)>8192:raise ValueError('Transformação/opacidade do fantasma inválida.')
    source_size=layer.get('source_size',size)
    x+=float(base.get('x',0))*sx*size[0]/max(1,source_size[0]);y+=float(base.get('y',0))*sy*size[1]/max(1,source_size[1]);sx*=float(base.get('sx',1));sy*=float(base.get('sy',1))
    if not all(math.isfinite(v) for v in (x,y,sx,sy)) or sx<=0 or sy<=0:raise ValueError('Transformação da pose de origem inválida.')
    tint=layer.get('tint','#ffffff').lstrip('#')
    if len(tint)!=6:raise ValueError('Tintura deve conter seis dígitos HEX.')
    color=np.array([int(tint[i:i+2],16)/255 for i in (0,2,4)])
    a=np.asarray(im).astype(np.float32)/255;a[:,:,:3]*=color;a[:,:,3]*=opacity;a[:,:,:3]*=a[:,:,3:4]
    source_origin=layer.get('source_origin',[origin[0]/size[0],origin[1]/size[1]])
    matrix=np.array([[sx,0,origin[0]-sx*source_origin[0]*size[0]+x],[0,sy,origin[1]-sy*source_origin[1]*size[1]+y]],np.float32)
    out=cv2.warpAffine(a,matrix,tuple(size),flags=cv2.INTER_LINEAR,borderMode=cv2.BORDER_CONSTANT)
    out[:,:,:3]=np.divide(out[:,:,:3],out[:,:,3:4],out=np.zeros_like(out[:,:,:3]),where=out[:,:,3:4]>.00001)
    return Image.fromarray(np.uint8(np.clip(out,0,1)*255))

def composite(main, layers, game, origin):
    result=Image.new('RGBA',main.size)
    ordered=sorted(layers,key=lambda l:int(l.get('order',-1)))
    for layer in ordered:
        if int(layer.get('order',-1))<=0:result.alpha_composite(render_layer(layer,game,main.size,origin))
    result.alpha_composite(main)
    for layer in ordered:
        if int(layer.get('order',-1))>0:result.alpha_composite(render_layer(layer,game,main.size,origin))
    return result
