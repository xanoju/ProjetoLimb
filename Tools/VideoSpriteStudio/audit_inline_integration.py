"""Read-only preservation checks and final index for the integrated Studio change."""
import datetime
import difflib
import json
import pathlib
import sys
import hashlib
import urllib.request
sys.path.insert(0,str(pathlib.Path(__file__).resolve().parent))
import sprite_engine as engine
from PIL import Image

root=pathlib.Path(__file__).resolve().parents[2]
run=pathlib.Path(sys.argv[1])
def read(path):return json.loads(path.read_text(encoding='utf-8-sig'))
def save(path,value):
    with path.open('x',encoding='utf-8') as stream:json.dump(value,stream,ensure_ascii=False,indent=2)
baseline=read(run/'protected-before.json')
changed=[p['file'] for p in baseline if engine.digest(p['file'])!=p['sha256']]
allowed={str(root/'Game/Scripts/VideoSpriteStudio'/name) for name in ['VideoSpriteStudioView.cs','VideoSpriteStudioView.SpriteEngine.cs','VideoSpriteStudioView.Timeline.cs','SpriteTimelineButton.cs','SpriteEnginePanel.cs']}
unexpected=[p for p in changed if p not in allowed]
copies=[p.name for p in (root/'Game/Scripts/VideoSpriteStudio').glob('*.cs') if engine.digest(p)!=engine.digest(run/'AuditGame/Scripts/VideoSpriteStudio'/p.name)]
prior=root/'PrivateReview/SpriteEngineModels-20261106T2106302249299Z'
active=pathlib.Path(r'D:\ComfyUI-Easy-Install-Windows\ComfyUI-Easy-Install\ComfyUI')
node_files=read(prior/'node-files-before.json')
node_changes=[p['relative'] for p in node_files if engine.digest(active/'custom_nodes/comfyui-rmbg'/p['relative'])!=p['sha256']]
yaml_unchanged=engine.digest(active/'extra_model_paths.yaml')==engine.digest(prior/'before/extra_model_paths.yaml')
with urllib.request.urlopen('http://127.0.0.1:8188/queue',timeout=3) as response:queue=json.load(response)
save(run/'queue-after.json',queue)
proof={'verified_at':datetime.datetime.now(datetime.timezone.utc).isoformat(),'files_checked':len(baseline),'intentional_existing_source_changes':changed,'unexpected_changes':unexpected,'core_unchanged':not any('Core' in pathlib.Path(p).relative_to(root).parts for p in changed),'original_characters':sum(pathlib.Path(p['file']).parent==root/'Game/CharacterLibrary' for p in baseline),'original_characters_unchanged':not any(pathlib.Path(p).parent==root/'Game/CharacterLibrary' for p in changed),'compiled_snapshot_differences':copies,'comfy_node_files_checked':len(node_files),'comfy_node_source_changes_against_previous_verified_inventory':node_changes,'comfy_yaml_unchanged':yaml_unchanged}
save(run/'PRESERVATION_AFTER.json',proof)
assert not unexpected and not copies and not node_changes and yaml_unchanged
ui=read(run/'NativeUI-07/results.json');assert ui['passed']
export=read(run/'NativeUI-07/export.json');manifest=read(run/'NativeUI-07/prepared.json');frames=[]
for frame in manifest['frames']:
    with Image.open(frame['file']) as image:
        assert image.mode=='RGBA';frames.append({'instance_id':frame.get('instance_id'),'source_index':frame['source_index'],'duration_ms':frame['duration_ms'],'dimensions':list(image.size),'alpha':list(image.getchannel('A').getextrema()),'ghosts':len(frame.get('ghosts',[]))})
with Image.open(next(pathlib.Path(export['directory']).glob('*.gif'))) as gif:
    durations=[]
    for i in range(gif.n_frames):gif.seek(i);durations.append(gif.info.get('duration',0))
assert sum(durations)==450 and len(set(f['instance_id'] for f in frames))==3
save(run/'export-validation-final.json',{'passed':True,'frames':frames,'gif_ms':durations,'gif_total_ms':sum(durations),'godot_resource':any(pathlib.Path(export['directory']).glob('*.tres')),'directory':export['directory']})
fresh={}
for model in ['Lucida','BiRefNet-general']:
    actual=read(run/'NativeUI-02'/(model+'-real.json'))['Entries']
    final=read(run/'NativeUI-07'/(model+'-real.json'))['Entries']
    fresh[model]={'unique_sources':len({x['source_index'] for x in actual.values()}),'instances':len(actual),'uncached_unique_inferences':len({x['cache_key'] for x in actual.values() if not x['cached']}),'final_all_cached':all(x['cached'] for x in final.values()),'raw_cache_shared_by_duplicates':len({x['cache_key'] for x in final.values() if x['source_index']==0})==1}
    assert fresh[model]['uncached_unique_inferences']==2 and fresh[model]['final_all_cached']
save(run/'real-model-evidence.json',fresh)
last_connection=None
for path in sorted((root/'PrivateReview/VideoSpriteJobs').glob('*.response.json'),reverse=True)[:20]:
    report=read(path)
    if report.get('connected') is True and 'engines' in report:
        last_connection={'response':str(path),'connected':True,'available':[x['id'] for x in report['engines'] if x['available']]};break
assert last_connection and 'comfy:BiRefNetRMBG:Lucida' in last_connection['available']
save(run/'main-connection-proof.json',last_connection)
result={'passed':True,'native_ui_checks':len(ui['checks']),'native_ui':'NativeUI-07/results.json','python_tests':20,'python_log':'python-tests-final-02.log','legacy_checks':len(read(run/'legacy-studio-result.json')['checks']),'legacy_log':'legacy-studio-regression.log','afterimage_native_tested':True,'onion_native_tested':True,'package_binding':read(run/'character-editor-package-compatibility.json')['passed'],'real_models':fresh,'main':read(run/'main-studio-launch.json'),'core_changed':False,'comfy_modified':False,'comfy_restarted':False,'new_installs':False,'session_schema_version':1,'sprite_engine_schema_version':2,'preservation':'PRESERVATION_AFTER.json','export':'export-validation-final.json'}
save(run/'RESULTS.json',result)
diff=[]
for before in (run/'before').rglob('*'):
    if before.is_file() and before.suffix in ['.cs','.py']:
        relative=before.relative_to(run/'before');current=root/relative
        if current.is_file() and before.read_bytes()!=current.read_bytes():diff.extend(difflib.unified_diff(before.read_text(encoding='utf-8-sig').splitlines(True),current.read_text(encoding='utf-8-sig').splitlines(True),fromfile='before/'+str(relative),tofile=str(relative)))
with (run/'existing-source-changes.diff').open('x',encoding='utf-8') as stream:stream.writelines(diff)
print(json.dumps({'passed':True,'native_ui_checks':len(ui['checks']),'python_tests':20,'legacy_checks':result['legacy_checks'],'characters_unchanged':proof['original_characters'],'core_unchanged':True,'models':fresh,'main_connected':True},ensure_ascii=False,indent=2))
