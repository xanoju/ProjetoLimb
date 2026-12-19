"""Sprite Engine transports/cache. No installations, downloads or server interruption.

Inference is separate from Godot's mask refinement. Only loopback ComfyUI is allowed.
The local U2Net adapter reuses the Studio's already installed ONNX implementation.
"""
from __future__ import annotations
import ast
from concurrent.futures import ThreadPoolExecutor
import hashlib
import importlib.util
import io
import json
import os
import shlex
import subprocess
from pathlib import Path
import time
import urllib.request
import urllib.error
import urllib.parse
import uuid
from PIL import Image
import numpy as np

PORTS=(8188,8189,8190,8191,8192)
REQUIRED_COMFY_NODES=(
    'LoadImage',
    'SaveImage',
    'MaskToImage',
    'LoadBackgroundRemovalModel',
    'RemoveBackground',
    'UNETLoader',
    'CLIPLoader',
    'VAELoader',
    'AILab_RMBG3',
    'AILab_MultiMatte',
    'BiRefNetRMBG',
    'RMBG',
)
MULTIMATTE_FILES={
    'MultiMatte-bf16 (1.57GB)':('MultiMatte (bf16)','MultiMatte-bf16.safetensors'),
    'MultiMatte-fp8 (0.84GB)':('MultiMatte (fp8)','MultiMatte-fp8.safetensors'),
    'MultiMatte-fp32 (3.13GB)':('MultiMatte (fp32)','MultiMatte.safetensors'),
}
class EngineError(RuntimeError): pass
class ServerUnavailable(EngineError): pass
class QueueBusy(EngineError): pass
class WorkflowError(EngineError): pass
class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self,*args,**kwargs):raise ServerUnavailable('Redirecionamento HTTP recusado: somente conexão local direta.')

def endpoint(value):
    p=urllib.parse.urlsplit(value)
    if p.scheme!='http' or p.hostname not in ('localhost','127.0.0.1') or p.port not in PORTS or p.username or p.password or p.path not in ('','/') or p.query or p.fragment:
        raise ValueError('Use http://127.0.0.1 ou localhost nas portas 8188–8192.')
    return f'http://127.0.0.1:{p.port}'

def digest(path):
    with Path(path).open('rb') as f:return hashlib.file_digest(f,'sha256').hexdigest()
def atomic(path,value):
    path=Path(path);path.parent.mkdir(parents=True,exist_ok=True)
    tmp=path.with_name(path.name+'.'+uuid.uuid4().hex+'.tmp')
    try:tmp.write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8');tmp.replace(path)
    finally:
        if tmp.exists():tmp.unlink()
def read(path):return json.loads(Path(path).read_text(encoding='utf-8-sig'))
def completed(record,n,total):
    import sys
    print(json.dumps({'stage':'Frame concluído','done':n,'total':total,'entry':record},ensure_ascii=True),file=sys.stderr,flush=True)

class Client:
    def __init__(self,url):
        self.url=endpoint(url)
        self.opener=urllib.request.build_opener(urllib.request.ProxyHandler({}),NoRedirect())
    def raw(self,path,data=None,headers=None,timeout=3):
        try:
            request=urllib.request.Request(self.url+path,data=data,headers=headers or {})
            with self.opener.open(request,timeout=timeout) as r:return r.read()
        except urllib.error.HTTPError as e:
            detail=e.read().decode('utf-8','replace')[:1600]
            raise WorkflowError(f'ComfyUI HTTP {e.code}: {detail}') from e
        except (OSError,TimeoutError,urllib.error.URLError) as e:raise ServerUnavailable('ComfyUI indisponível: '+str(e)) from e
    def json(self,path,value=None,timeout=3):
        try:return json.loads(self.raw(path,None if value is None else json.dumps(value).encode(),{'Content-Type':'application/json'},timeout))
        except json.JSONDecodeError as e:raise ServerUnavailable('Resposta local não é JSON válido; reconecte ao ComfyUI correto.') from e
    def upload(self,path):
        boundary='spriteengine'+uuid.uuid4().hex
        name='sprite-'+digest(path)+'.png'
        data=(f'--{boundary}\r\nContent-Disposition: form-data; name="image"; filename="{name}"\r\nContent-Type: image/png\r\n\r\n').encode()+Path(path).read_bytes()+f'\r\n--{boundary}\r\nContent-Disposition: form-data; name="overwrite"\r\n\r\nfalse\r\n--{boundary}--\r\n'.encode()
        result=json.loads(self.raw('/upload/image',data,{'Content-Type':'multipart/form-data; boundary='+boundary},10))
        if not result.get('name'):raise WorkflowError('Upload sem nome de imagem.')
        return (result.get('subfolder','').strip('/')+'/' if result.get('subfolder') else '')+result['name']
    def occupied(self):
        q=self.json('/queue');return bool(q.get('queue_running') or q.get('queue_pending'))

def model_configs(root,file,var):
    source=next((Path(root)/'custom_nodes'/folder/'py'/file for folder in ('comfyui-rmbg','ComfyUI-RMBG') if (Path(root)/'custom_nodes'/folder/'py'/file).is_file()),None)
    if not source:return {},None
    try:
        tree=ast.parse(source.read_text(encoding='utf-8-sig'))
        data=next(ast.literal_eval(n.value) for n in tree.body if isinstance(n,ast.Assign) and any(isinstance(t,ast.Name) and t.id==var for t in n.targets))
        return data,source
    except (ValueError,SyntaxError,StopIteration):return {},None

def _resolve_running_root(url):
    port=urllib.parse.urlsplit(endpoint(url)).port
    if os.name!='nt':raise EngineError('Verificação da pasta ativa não disponível nesta plataforma; envio bloqueado sem download.')
    code=f'$owner=(Get-NetTCPConnection -LocalPort {port} -State Listen -ErrorAction Stop | Select-Object -First 1).OwningProcess; $p=Get-CimInstance Win32_Process -Filter ("ProcessId = "+$owner); [pscustomobject]@{{exe=$p.ExecutablePath;cmd=$p.CommandLine}} | ConvertTo-Json -Compress'
    try:
        result=subprocess.run(['powershell.exe','-NoProfile','-NonInteractive','-Command',code],capture_output=True,text=True,encoding='utf-8',errors='replace',timeout=8,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0),check=True)
        process=json.loads(result.stdout);args=[p.strip('"') for p in shlex.split(process['cmd'],posix=False)]
        if '--base-directory' in args:raise EngineError('ComfyUI usa --base-directory: confirme um adaptador de caminhos antes de enviar; download bloqueado.')
        main=next(Path(a) for a in args if a.replace('\\','/').endswith('/main.py') or a.lower()=='main.py')
        if main.is_absolute():return main.parent
        exe_path=Path(process['exe'])
        default=exe_path.parent.parent/'ComfyUI'
        candidates=[default]+[p for p in exe_path.parents if p.name.lower()=='comfyui']+[p/'ComfyUI' for p in exe_path.parents]
        return next((cand for cand in candidates if (cand/'main.py').is_file()),default)
    except EngineError:raise
    except Exception as e:raise EngineError('Não foi possível confirmar a pasta do servidor ativo; envio bloqueado sem download.') from e

def detect_running_root(url):
    try:actual=_resolve_running_root(url)
    except Exception:return ''
    return str(actual) if actual.is_dir() else ''

def verify_running_root(url,root):
    """Bind the model-file proof to the actual listening portable installation.

    A folder from a second ComfyUI installation must not enable a downloading
    node on the currently running server. Ambiguous layouts are refused.
    """
    actual=_resolve_running_root(url)
    if not root or actual.resolve()!=Path(root).resolve():raise EngineError('Pasta de pesos não corresponde ao ComfyUI que atende esta porta; nenhum prompt foi enviado.')

def fetch_objects(client):
    objects={}
    def query(node):
        data=client.json('/object_info/'+urllib.parse.quote(node,safe=''),timeout=5)
        if isinstance(data,dict) and node in data:
            return node,data[node]
        return node,None
    with ThreadPoolExecutor(max_workers=len(REQUIRED_COMFY_NODES)) as pool:
        for node,schema in pool.map(query,REQUIRED_COMFY_NODES):
            if schema is not None:objects[node]=schema
    return objects

def combo_options(node_schema,field,section=None):
    if not isinstance(node_schema,dict):return []
    sections=(section,) if section else ('required','optional')
    entry=next((node_schema.get('input',{}).get(s,{}).get(field) for s in sections if node_schema.get('input',{}).get(s,{}).get(field) is not None),None)
    if not isinstance(entry,list) or not entry:return []
    first=entry[0]
    if isinstance(first,list):return [str(x) for x in first]
    if first=='COMBO' and len(entry)>1 and isinstance(entry[1],dict):
        return [str(x) for x in entry[1].get('options',[])]
    return []

def _pick_option(options,predicates):
    for predicate in predicates:
        for opt in options:
            if predicate(opt.lower()):return opt
    return ''

def native_model_label(filename):
    low=filename.lower()
    if 'lucida' in low:return 'Lucida'
    if 'matting' in low:return 'BiRefNet Matting'
    if '-hr' in low or '_hr' in low:return 'BiRefNet HR'
    if low.startswith('birefnet'):return 'BiRefNet'
    stem=filename
    for ext in ('.safetensors','.onnx','.pth','.ckpt','.pt'):
        while stem.lower().endswith(ext):stem=stem[:-len(ext)]
    return stem or filename

def native_model_rank(filename):
    low=filename.lower()
    if 'lucida' in low:return (0,low)
    if low=='birefnet.safetensors':return (1,low)
    if 'matting' in low:return (2,low)
    if '-hr' in low or '_hr' in low:return (3,low)
    return (4,low)

def backends(root,objects,version):
    result=[{'id':'uniform','name':'Rápido · fundo uniforme conectado às bordas','available':True,'ai':False,'identity':'edge-flood-v1'},
            {'id':'alpha','name':'Máscara / PNG transparente existente','available':True,'ai':False,'identity':'existing-alpha-v1'}]
    import studio
    model=studio.MODEL
    installed=model.is_file() and importlib.util.find_spec('onnxruntime') is not None
    result.append({'id':'u2net-local','name':'U²-Net existente · CPU local (sem ComfyUI)','available':installed,'ai':True,'identity':'u2net-onnx-studio-v1:'+digest(model) if installed else '', 'reason':'' if installed else 'U²-Net ou ONNX Runtime local ausente.'})
    if 'AILab_RMBG3' in objects:
        unets=combo_options(objects.get('UNETLoader',{}),'unet_name')
        clips=combo_options(objects.get('CLIPLoader',{}),'clip_name')
        clip_types=combo_options(objects.get('CLIPLoader',{}),'type')
        vaes=combo_options(objects.get('VAELoader',{}),'vae_name')
        unet=_pick_option(unets,[lambda s:('rmbg-3' in s or 'rmbg3' in s) and 'nvfp4' in s,lambda s:('rmbg-3' in s or 'rmbg3' in s) and 'fp8' in s,lambda s:'rmbg-3' in s or 'rmbg3' in s])
        clip=_pick_option(clips,[lambda s:('qwen3vl_4b' in s or 'qwen3_vl_4b' in s) and 'fp8_scaled' in s,lambda s:'qwen3vl_4b' in s or 'qwen3_vl_4b' in s,lambda s:'qwen3vl' in s])
        vae=_pick_option(vaes,[lambda s:'flux2' in s and 'vae' in s])
        req_nodes={'LoadImage','SaveImage','MaskToImage','UNETLoader','CLIPLoader','VAELoader','AILab_RMBG3'}
        if req_nodes.issubset(objects) and unet and clip and 'fibo2' in clip_types and vae:
            identity=hashlib.sha256(json.dumps([version,'AILab_RMBG3',unet,clip,'fibo2',vae,objects['AILab_RMBG3']],sort_keys=True).encode()).hexdigest()
            result.append({'id':'comfy:AILab_RMBG3:'+unet,'name':'RMBG-3.0 · ComfyUI','node':'AILab_RMBG3','model':unet,'unet':unet,'clip':clip,'clip_type':'fibo2','vae':vae,'ai':True,'available':True,'identity':identity,'reason':'','missing':[],'proof':[unet,clip,vae]})
        else:
            missing_parts=[]
            if not unet:missing_parts.append('unet(RMBG-3.0)')
            if not clip:missing_parts.append('clip(qwen3vl_4b)')
            if 'fibo2' not in clip_types:missing_parts.append('clip_type(fibo2)')
            if not vae:missing_parts.append('vae(flux2-vae)')
            if not req_nodes.issubset(objects):missing_parts.append('nodes('+', '.join(sorted(req_nodes-set(objects)))+')')
            result.append({'id':'comfy:AILab_RMBG3:RMBG-3.0','name':'RMBG-3.0 · ComfyUI','node':'AILab_RMBG3','model':'RMBG-3.0','ai':True,'available':False,'identity':'','reason':'Modelos locais do RMBG-3.0 ausentes nos loaders do ComfyUI: '+', '.join(missing_parts),'missing':missing_parts,'proof':[]})
    if 'AILab_MultiMatte' in objects:
        choices=combo_options(objects.get('AILab_MultiMatte',{}),'model')
        base_ready={'LoadImage','SaveImage','MaskToImage','AILab_MultiMatte'}.issubset(objects)
        added_mm=0
        for choice in choices:
            if choice not in MULTIMATTE_FILES:continue
            label,filename=MULTIMATTE_FILES[choice]
            weight_path=(Path(root)/'models/RMBG/MultiMatte'/filename) if root else None
            if base_ready and weight_path and weight_path.is_file():
                identity=hashlib.sha256(json.dumps([version,'AILab_MultiMatte',choice,digest(weight_path),objects['AILab_MultiMatte']],sort_keys=True).encode()).hexdigest()
                result.append({'id':'comfy:AILab_MultiMatte:'+choice,'name':label+' · ComfyUI','node':'AILab_MultiMatte','model':choice,'ai':True,'available':True,'identity':identity,'reason':'','missing':[],'proof':[str(weight_path)]})
                added_mm+=1
        if added_mm==0:
            default_missing=[str(Path(root)/'models/RMBG/MultiMatte/MultiMatte-bf16.safetensors')] if root else []
            result.append({'id':'comfy:AILab_MultiMatte:MultiMatte-bf16 (1.57GB)','name':'MultiMatte · ComfyUI','node':'AILab_MultiMatte','model':'MultiMatte-bf16 (1.57GB)','ai':True,'available':False,'identity':'','reason':'Pesos locais MultiMatte ausentes em models/RMBG/MultiMatte; execução bloqueada para impedir download.','missing':default_missing,'proof':[]})
    native_ready={'LoadImage','SaveImage','MaskToImage','LoadBackgroundRemovalModel','RemoveBackground'}.issubset(objects)
    native_files=sorted(combo_options(objects.get('LoadBackgroundRemovalModel',{}),'bg_removal_name'),key=native_model_rank) if native_ready else []
    for filename in native_files:
        label=native_model_label(filename)
        identity=hashlib.sha256(json.dumps([version,'RemoveBackground',filename,objects['LoadBackgroundRemovalModel'],objects['RemoveBackground']],sort_keys=True).encode()).hexdigest()
        result.append({'id':'comfy:RemoveBackground:'+filename,'name':label+' · ComfyUI','node':'RemoveBackground','loader':'LoadBackgroundRemovalModel','model':filename,'ai':True,'available':True,'identity':identity,'reason':'','missing':[],'proof':[filename]})
    has_native_biref=any(x['available'] and x['id'].startswith('comfy:RemoveBackground:') for x in result)
    has_native_rmbg2=any('rmbg-2' in x['id'].lower() for x in result if x['id'].startswith('comfy:RemoveBackground:'))
    for node,file,var in [('BiRefNetRMBG','AILab_BiRefNet.py','MODEL_CONFIG'),('RMBG','AILab_RMBG.py','AVAILABLE_MODELS')]:
        if node=='BiRefNetRMBG' and has_native_biref and node not in objects:continue
        configs,source=model_configs(root,file,var) if root else ({},None)
        wanted=['Lucida','BiRefNet-general','BiRefNet_512x512'] if node=='BiRefNetRMBG' else ['RMBG-2.0']
        choices=combo_options(objects.get(node,{}),'model')
        for name in wanted:
            if name=='RMBG-2.0' and has_native_rmbg2 and node not in objects:continue
            config=configs.get(name);files=[];missing=[]
            if config:
                files=[Path(root)/'models/RMBG'/config['cache_dir']/f for f in config['files']]
                missing=[str(p) for p in files if not p.is_file()]
            required={'LoadImage','SaveImage','MaskToImage',node}
            ready=bool(config and source and name in choices and not missing and required.issubset(objects))
            identity=''
            if ready:
                identity=hashlib.sha256(json.dumps([version,digest(source),[(p.name,digest(p)) for p in files],objects[node]],sort_keys=True).encode()).hexdigest()
            if ready:reason=''
            elif missing:reason='Pesos/arquivos locais ausentes; execução bloqueada para impedir download.'
            elif node=='RMBG' and node not in objects:reason='Nó comfyui-rmbg / pesos locais de RMBG-2.0 não encontrados nesta instância do ComfyUI.'
            else:reason='Nó, arquivos locais ou esquema compatível não disponíveis.'
            result.append({'id':'comfy:'+node+':'+name,'name':name+' · ComfyUI','node':node,'model':name,'ai':True,'available':ready,'identity':identity,'reason':reason,'missing':missing,'proof':[str(p) for p in files]})
    return result

def discover(request):
    import studio
    config=studio.ROOT/'.tools/sprite-engine-local.json'
    settings=read(config) if config.exists() else {}
    root=request.get('comfy_root',settings.get('comfy_root',''))
    addresses=[endpoint(request['url'])] if request.get('url') else [f'http://127.0.0.1:{p}' for p in PORTS]
    def probe(url):
        try:
            c=Client(url);stats=c.json('/system_stats',timeout=1.5);q=c.json('/queue',timeout=2)
            return {'url':url,'connected':True,'version':stats.get('system',{}).get('comfyui_version','unknown'),'busy':bool(q.get('queue_running') or q.get('queue_pending'))}
        except EngineError as e:return {'url':url,'connected':False,'error':str(e)}
    with ThreadPoolExecutor(max_workers=len(addresses)) as pool:servers=list(pool.map(probe,addresses))
    connected=next((s for s in servers if s['connected']),None);objects={};error=''
    if connected:
        detected=detect_running_root(connected['url'])
        if detected:root=detected
        try:objects=fetch_objects(Client(connected['url']))
        except EngineError as e:error=str(e)
    engines=backends(root,objects,connected['version'] if connected else '')
    return {'connected':bool(connected),'busy':bool(connected and connected['busy']),'url':connected['url'] if connected else request.get('url',settings.get('url','http://127.0.0.1:8188')),'comfy_root':root,'servers':servers,'error':error,'engines':engines,'downloads':False,'node_count':len(objects)}

def cache_key(source,backend,parameters,mask=None):
    return hashlib.sha256(json.dumps({'frame':digest(source),'engine':backend['id'],'identity':backend['identity'],'inference':parameters,'existing_mask':digest(mask) if mask and backend['id']=='alpha' else None},sort_keys=True,allow_nan=False).encode()).hexdigest()

def uniform_mask(rgba,tolerance=30):
    import cv2
    rgb=rgba[:,:,:3];alpha=rgba[:,:,3];h,w=alpha.shape
    border=np.concatenate([rgb[0],rgb[-1],rgb[:,0],rgb[:,-1]])
    opaque=np.concatenate([alpha[0],alpha[-1],alpha[:,0],alpha[:,-1]])>0
    if not opaque.any():return alpha.copy(),{'transparent_input':True}
    samples=border[opaque];quantized=samples//16;colors,counts=np.unique(quantized,axis=0,return_counts=True);dominant=colors[np.argmax(counts)]
    near=(quantized==dominant).all(axis=1);color=np.median(samples[near],axis=0)
    distance=np.linalg.norm(rgb.astype(np.float32)-color,axis=2)
    allowed=(distance<=tolerance)|(alpha==0)
    uniform=float(np.mean(np.linalg.norm(samples.astype(float)-color,axis=1)<=tolerance))
    if uniform<.7:raise EngineError('Fundo das bordas não é uniforme. Use IA ou uma máscara existente; o modo rápido não adivinha o personagem.')
    labels_count,labels=cv2.connectedComponents(allowed.astype(np.uint8),connectivity=4)
    connected=np.unique(np.concatenate([labels[0],labels[-1],labels[:,0],labels[:,-1]]));connected=connected[connected!=0]
    background=np.isin(labels,connected);mask=alpha.copy();mask[background]=0
    return mask,{'background_rgb':color.tolist(),'uniform_border_fraction':uniform}

class ComfyAdapter:
    def __init__(self,client,backend,allow_busy=False):self.client=client;self.backend=backend;self.allow_busy=allow_busy
    def infer(self,source,directory,parameters,progress):
        jobfile=directory/'remote-job.json';job=read(jobfile) if jobfile.exists() else {}
        if not job.get('prompt_id'):
            if self.client.occupied() and not self.allow_busy:raise QueueBusy('Fila ocupada. Confirme no painel antes de adicionar trabalho; nada foi enviado.')
            image=self.client.upload(source);prefix='SpriteEngine/'+uuid.uuid4().hex+'/mask'
            node=self.backend.get('node')
            if node=='AILab_RMBG3':
                workflow={
                    '1':{'class_type':'LoadImage','inputs':{'image':image}},
                    '1u':{'class_type':'UNETLoader','inputs':{'unet_name':self.backend['unet'],'weight_dtype':'default'}},
                    '1c':{'class_type':'CLIPLoader','inputs':{'clip_name':self.backend['clip'],'type':self.backend.get('clip_type','fibo2'),'device':'default'}},
                    '1v':{'class_type':'VAELoader','inputs':{'vae_name':self.backend['vae']}},
                    '2':{'class_type':'AILab_RMBG3','inputs':{'model':['1u',0],'clip':['1c',0],'vae':['1v',0],'image':['1',0],'sensitivity':1.0,'mask_blur':0,'mask_offset':0,'invert_output':False,'refine_foreground':True,'unload_model':False,'steps':4,'seed':0,'background':'Alpha','background_color':'#222222'}},
                    '3':{'class_type':'MaskToImage','inputs':{'mask':['2',1]}},
                    '4':{'class_type':'SaveImage','inputs':{'images':['3',0],'filename_prefix':prefix}},
                }
            elif node=='AILab_MultiMatte':
                workflow={
                    '1':{'class_type':'LoadImage','inputs':{'image':image}},
                    '2':{'class_type':'AILab_MultiMatte','inputs':{'image':['1',0],'model':self.backend['model'],'prompt':'','mask_blur':0,'mask_offset':0,'invert_output':False,'refine_foreground':True,'unload_model':False,'background':'Alpha','background_color':'#222222'}},
                    '3':{'class_type':'MaskToImage','inputs':{'mask':['2',1]}},
                    '4':{'class_type':'SaveImage','inputs':{'images':['3',0],'filename_prefix':prefix}},
                }
            elif node=='RemoveBackground':
                workflow={'1':{'class_type':'LoadImage','inputs':{'image':image}},'1b':{'class_type':self.backend.get('loader','LoadBackgroundRemovalModel'),'inputs':{'bg_removal_name':self.backend['model']}},'2':{'class_type':'RemoveBackground','inputs':{'bg_removal_model':['1b',0],'image':['1',0]}},'3':{'class_type':'MaskToImage','inputs':{'mask':['2',0]}},'4':{'class_type':'SaveImage','inputs':{'images':['3',0],'filename_prefix':prefix}}}
            else:
                workflow={'1':{'class_type':'LoadImage','inputs':{'image':image}},'2':{'class_type':node,'inputs':{'image':['1',0],'model':self.backend['model'],'mask_blur':0,'mask_offset':0,'invert_output':False,'unload_model':False,'background':'Alpha'}},'3':{'class_type':'MaskToImage','inputs':{'mask':['2',1]}},'4':{'class_type':'SaveImage','inputs':{'images':['3',0],'filename_prefix':prefix}}}
            response=self.client.json('/prompt',{'prompt':workflow,'client_id':'sprite-engine-'+uuid.uuid4().hex},timeout=10)
            if response.get('node_errors') or not response.get('prompt_id'):raise WorkflowError('Workflow recusado: '+str(response)[:1600])
            job={'prompt_id':response['prompt_id'],'url':self.client.url,'created':time.time()};atomic(jobfile,job)
        if job.get('url')!=self.client.url:raise EngineError('Job pendente pertence a outra instância local; reconecte à porta original.')
        started=time.monotonic();deadline=started+float(parameters.get('timeout_seconds',180))
        while time.monotonic()<deadline:
            history=self.client.json('/history/'+urllib.parse.quote(job['prompt_id']),timeout=3)
            record=history.get(job['prompt_id'])
            if record:
                status=record.get('status',{})
                if status.get('status_str')=='error':
                    detail=str(status.get('messages',[]))[-1500:]
                    atomic(directory/('failed-job-'+uuid.uuid4().hex+'.json'),{**job,'error':detail})
                    atomic(jobfile,{'previous_prompt':job['prompt_id'],'failed':True})
                    raise WorkflowError('Falha do workflow: '+detail)
                output=record.get('outputs',{}).get('4',{}).get('images',[])
                if output:
                    raw=self.client.raw('/view?'+urllib.parse.urlencode({k:output[0].get(k,'') for k in ['filename','subfolder','type']}),timeout=10)
                    with Image.open(io.BytesIO(raw)) as image:return np.asarray(image.convert('L')).copy(),{'prompt_id':job['prompt_id']}
                if status.get('completed'):raise WorkflowError('Workflow terminou sem a máscara de saída.')
            progress('Aguardando ComfyUI',0,1);time.sleep(.35)
        raise ServerUnavailable('Tempo de espera excedido. O prompt foi preservado; Retomar consulta o mesmo job. O servidor não foi interrompido.')

def process(request):
    import studio
    report=request['discovery'];backend=next((x for x in report['engines'] if x['id']==request['engine']),None)
    if not backend or not backend['available']:raise EngineError('Motor indisponível. Reconecte e confira os arquivos locais; nenhum download será feito.')
    if backend['id'].startswith('comfy:'):
        # Revalidate registered schemas and complete local files; the supplied
        # discovery JSON is not authority to enable arbitrary/downloadable nodes.
        client=Client(report['url']);objects=fetch_objects(client)
        actual=backends(report.get('comfy_root',''),objects,client.json('/system_stats').get('system',{}).get('comfyui_version','unknown'))
        backend=next((b for b in actual if b['id']==request['engine'] and b['available']),None)
        if not backend:raise EngineError('Arquivos ou nó compatível ausentes; inferência bloqueada antes do envio.')
        if backend.get('node') in ('AILab_MultiMatte','BiRefNetRMBG','RMBG'):
            verify_running_root(report['url'],report.get('comfy_root',''))
    elif backend['id']=='u2net-local':
        if not studio.MODEL.is_file() or 'u2net-onnx-studio-v1:'+digest(studio.MODEL)!=backend['identity']:raise EngineError('O modelo local mudou; reconecte antes de executar.')
    params=request.get('parameters',{});entries=[];errors=[]
    directory=studio.ROOT/'PrivateReview/SpriteEngineCache';directory.mkdir(parents=True,exist_ok=True)
    client=Client(report['url']) if report.get('connected') else None
    frames=request['frames']
    if backend['ai'] and client and client.occupied() and not request.get('allow_busy',False):
        # A resumed, already submitted Comfy job can still be queried without submitting a new one.
        pending=all((directory/(cache_key(f['file'],backend,params,f.get('mask'))[:12])/'remote-job.json').exists() for f in frames)
        if not pending:return {'entries':[],'errors':[],'queue_busy':True,'message':'Fila do ComfyUI ocupada. Confirme antes de executar IA; nada foi enviado.'}
    for n,frame in enumerate(frames):
        started=time.monotonic()
        try:
            key=cache_key(frame['file'],backend,params,frame.get('mask'));cache=directory/key[:12];cache.mkdir(exist_ok=True);metadata=cache/'result.json'
            if metadata.exists():
                try:record=read(metadata)
                except (ValueError,OSError):record={}
                if all(record.get(k) and Path(record[k]).is_file() and record.get(k+'_sha256')==digest(record[k]) for k in ['mask_original','rgba_original']):
                    entry={**record,'source':frame['file'],'source_index':frame['source_index'],'cached':True,'lookup_ms':(time.monotonic()-started)*1000};entries.append(entry);completed(entry,n+1,len(frames));continue
            decoding=time.monotonic()
            with Image.open(frame['file']) as im:rgba=np.asarray(im.convert('RGBA')).copy()
            decode_ms=(time.monotonic()-decoding)*1000;info={};inference=time.monotonic()
            if backend['id']=='uniform':mask,info=uniform_mask(rgba,float(params.get('tolerance',30)))
            elif backend['id']=='alpha':
                with Image.open(frame.get('mask') or frame['file']) as im:mask=np.asarray(im.convert('L') if frame.get('mask') else im.convert('RGBA').getchannel('A')).copy()
            elif backend['id']=='u2net-local':mask=studio.neural_mask(rgba[:,:,:3])
            else:mask,info=ComfyAdapter(client,backend,request.get('allow_busy',False)).infer(frame['file'],cache,params,studio.progress)
            infer_ms=(time.monotonic()-inference)*1000
            if mask.shape!=rgba.shape[:2]:raise EngineError('Dimensões da máscara divergentes; resultado recusado sem recortar ou redimensionar.')
            mask=np.minimum(mask,rgba[:,:,3]);rgba[:,:,3]=mask
            suffix='';n_try=1
            while (cache/f'mask-original{suffix}.png').exists() or (cache/f'rgba-original{suffix}.png').exists():
                n_try+=1;suffix=f'-{n_try}'
            mask_file=cache/f'mask-original{suffix}.png';rgba_file=cache/f'rgba-original{suffix}.png'
            Image.fromarray(mask).save(mask_file);Image.fromarray(rgba).save(rgba_file)
            record={'version':1,'source_index':frame['source_index'],'source':frame['file'],'source_sha256':digest(frame['file']),'engine':backend['id'],'model_identity':backend['identity'],'cache_key':key,'parameters':params,'mask_original':str(mask_file),'rgba_original':str(rgba_file),'mask_original_sha256':digest(mask_file),'rgba_original_sha256':digest(rgba_file),'width':rgba.shape[1],'height':rgba.shape[0],'decode_ms':decode_ms,'inference_ms':infer_ms,'details':info}
            atomic(metadata,record);entry={**record,'cached':False};entries.append(entry);completed(entry,n+1,len(frames))
        except QueueBusy as e:return {'entries':entries,'errors':errors,'queue_busy':True,'message':str(e)}
        except Exception as e:
            errors.append({'source_index':frame['source_index'],'type':type(e).__name__,'error':str(e)})
            if isinstance(e,ServerUnavailable):break
    return {'entries':entries,'errors':errors,'queue_busy':False,'pending':len(frames)-len(entries),'downloads':False}

def dispatch(request):
    if request['op']=='sprite-engine-discover':return discover(request)
    if request['op']=='sprite-engine-process':return process(request)
    raise ValueError('Operação Sprite Engine desconhecida.')
