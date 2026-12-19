"""Small independent RGBA compositing assertions; uses only generated fixtures."""
from pathlib import Path
import copy
import tempfile
import numpy as np
from PIL import Image
from ghosting import composite,render_layer

def run():
    with tempfile.TemporaryDirectory(prefix='ghosting-test-',dir=Path(__file__).resolve().parents[2]/'PrivateReview') as folder:
        game=Path(folder);pixels=np.zeros((16,16,4),np.uint8);pixels[4:8,4:8]=[255,255,255,255];Image.fromarray(pixels).save(game/'pose.png')
        main=np.zeros((16,16,4),np.uint8);main[4:8,4:8]=[255,0,0,255];original=main.copy();image=Image.fromarray(main)
        layer={'sprite':'res://pose.png','opacity':.35,'x':4,'y':0,'sx':1,'sy':1,'order':-1}
        out=np.array(composite(image,[layer],game,[8,8]));assert out[5,9,3] in (89,90);assert np.array_equal(out[5,5],main[5,5]);assert np.array_equal(np.array(image),original)
        layer['opacity']=0;assert np.array_equal(np.array(composite(image,[layer],game,[8,8])),main)
        layer.update(opacity=1,x=0,order=1,tint='#0000ff');front=np.array(composite(image,[layer],game,[8,8]));assert np.array_equal(front[5,5],[0,0,255,255])
        layer['order']=-1;behind=np.array(composite(image,[layer],game,[8,8]));assert np.array_equal(behind[5,5],main[5,5])
        scaled=copy.deepcopy(layer);scaled.update(sx=2,sy=2);a=np.array(render_layer(layer,game,[16,16],[8,8]));b=np.array(render_layer(scaled,game,[16,16],[8,8]));assert np.count_nonzero(b[:,:,3])>np.count_nonzero(a[:,:,3])
        try:render_layer({**layer,'sprite':'res://../outside.png'},game,[16,16],[8,8]);raise AssertionError('unsafe path accepted')
        except ValueError:pass
        assert image.size==(16,16)
    print('GHOSTING_UNIT_PASS: opacity 0/35/100, layer order, tint, scale, immutable main, fixed canvas, safe resource paths')

if __name__=='__main__':run()
