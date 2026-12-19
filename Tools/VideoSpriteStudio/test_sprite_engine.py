"""Unit/integration tests; network doubles are NOT evidence of real AI inference."""
import json
import io
from pathlib import Path
import tempfile
import subprocess
import sys
import unittest
from unittest.mock import patch
import numpy as np
from PIL import Image,ImageDraw
import studio
import sprite_engine as se

class SpriteEngineTests(unittest.TestCase):
    def test_progress_transport_escapes_unicode_without_losing_it(self):
        stream=io.StringIO()
        with patch('sys.stderr',stream):self.original_completed({'path':'ação.png'},1,1)
        raw=stream.getvalue();raw.encode('ascii')
        self.assertEqual(json.loads(raw)['stage'],'Frame concluído')
        self.assertEqual(json.loads(raw)['entry']['path'],'ação.png')

    def test_duplicate_instances_use_distinct_masks_without_inference(self):
        from copy import deepcopy
        created=studio.import_media({'sources':[str(self.source)]});path=Path(created['session']);s=created['data']
        originals=s['frames'][0]['file'];entries={}
        for ident,box in [('a',(20,15,60,72)),('b',(30,15,50,72))]:
            mask=Image.new('L',(80,80));ImageDraw.Draw(mask).rectangle(box,fill=255);mask_file=self.root/(ident+'-mask.png');mask.save(mask_file)
            rgba=Image.open(originals).convert('RGBA');rgba.putalpha(mask);rgba_file=self.root/(ident+'-rgba.png');rgba.save(rgba_file)
            entries[ident]={'source_index':0,'mask':str(mask_file),'rgba':str(rgba_file),'engine':'test-existing-alpha'}
        s['selected']=[{'source_index':0,'duration_ms':ms,'instance_id':ident} for ident,ms in [('a',90),('b',110),('c',170)]]
        s['settings']['sprite_engine']={'version':2,'mode':'sequence','instances':entries}
        studio.write_json(path,s)
        with patch.object(studio,'neural_mask',side_effect=AssertionError('Unselected instances must not run IA')), patch.object(studio,'MODEL',self.root/'not-installed.onnx'):
            _,ma,_=studio.frame_mask(path,s,0,instance_id='a');_,mb,_=studio.frame_mask(path,s,0,instance_id='b');_,mc,info=studio.frame_mask(path,s,0,instance_id='c')
            self.assertGreater(int((ma>128).sum()),int((mb>128).sum()));self.assertTrue(np.all(mc==255));self.assertEqual(info['method'],'sequence_unprocessed_alpha')
            result=studio.process({'session':str(path)})['result']
        self.assertEqual([f['instance_id'] for f in result['frames']],['a','b','c'])
        self.assertEqual([f['duration_ms'] for f in result['frames']],[90,110,170])
        self.assertEqual([f['source_index'] for f in result['frames']],[0,0,0])
        self.assertNotEqual(result['metrics'][0]['alpha_area'],result['metrics'][1]['alpha_area'])
        self.assertEqual(result['segmentation'],'sprite_engine_instances')
        with self.assertRaises(ValueError):studio.validate_recipe({**s,'selected':[deepcopy(s['selected'][0]),deepcopy(s['selected'][0])]})

    def test_legacy_render_hash_survives_instance_id_migration(self):
        s=studio.import_media({'sources':[str(self.source)]})['data'];s['selected']=[{'source_index':0,'duration_ms':120}]
        original=studio.recipe_hash(s);s['selected'][0]['instance_id']='stable-id'
        self.assertEqual(original,studio.recipe_hash(s))
        s['settings']['sprite_engine']={'version':2,'mode':'sequence','instances':{}}
        new=studio.recipe_hash(s);s['selected'][0]['instance_id']='other-id';self.assertNotEqual(new,studio.recipe_hash(s))
        unchanged=studio.recipe_hash(s);s['settings']['sprite_engine']['last_engine']='different-future-model';self.assertEqual(unchanged,studio.recipe_hash(s))

    def test_cli_imports_sibling_engine_under_isolated_python(self):
        request=self.root/'isolated.request.json'
        request.write_text(json.dumps({'op':'sprite-engine-invalid-operation'}),encoding='utf-8')
        result=subprocess.run([sys.executable,'-I','-B',str(Path(studio.__file__).resolve()),str(request)],capture_output=True,text=True,encoding='utf-8',timeout=30)
        self.assertEqual(result.returncode,1)
        response=json.loads(result.stdout)
        self.assertFalse(response['ok'])
        self.assertEqual(response['error'],'Operação Sprite Engine desconhecida.')

    def setUp(self):
        self.temp=tempfile.TemporaryDirectory(prefix='sprite-engine-tests-',dir=studio.ROOT/'PrivateReview');self.root=Path(self.temp.name)
        self.source=self.root/'white-armor.png'
        image=Image.new('RGBA',(80,80),'white');d=ImageDraw.Draw(image);d.rectangle((25,15,55,70),fill=(250,250,250,255),outline='black',width=2);d.line((40,15,40,2),fill='black',width=1);image.save(self.source)
        self.backend={'id':'uniform','identity':'edge-flood-v1','available':True,'ai':False}
        self.discovery={'engines':[self.backend],'connected':False,'url':'http://127.0.0.1:8188'}
        self.root_patch=patch.object(studio,'ROOT',self.root);self.root_patch.start()
        self.original_completed=se.completed;self.progress_patch=patch.object(se,'completed',lambda *a:None);self.progress_patch.start()
    def tearDown(self):self.progress_patch.stop();self.root_patch.stop();self.temp.cleanup()
    def request(self,**changes):
        r={'engine':'uniform','discovery':self.discovery,'frames':[{'source_index':15,'file':str(self.source)}],'parameters':{'tolerance':20}};r.update(changes);return r
    def test_loopback_only_and_no_unsupported_ports(self):
        for value in ['https://127.0.0.1:8188','http://example.com:8188','http://127.0.0.1:9000','http://user:pass@localhost:8188','http://localhost:8188/path','http://127.0.0.1:8188/?redirect=x']:
            with self.subTest(value=value),self.assertRaises(ValueError):se.endpoint(value)
        self.assertEqual(se.endpoint('http://localhost:8189'),'http://127.0.0.1:8189')
    def test_edge_connected_background_preserves_internal_white_and_sword(self):
        rgba=np.asarray(Image.open(self.source));mask,info=se.uniform_mask(rgba,20)
        self.assertEqual(mask[0,0],0);self.assertEqual(mask[40,40],255);self.assertEqual(mask[3,40],255);self.assertGreater(info['uniform_border_fraction'],.9)
    def test_complex_border_refused(self):
        rng=np.random.default_rng(4);image=rng.integers(0,256,(40,40,4),dtype=np.uint8);image[:,:,3]=255
        with self.assertRaises(se.EngineError):se.uniform_mask(image,3)
    def test_existing_transparency_needs_no_segmentation(self):
        image=np.zeros((40,40,4),np.uint8);image[10:30,10:30]=[255,255,255,128]
        actual,_=se.uniform_mask(image);np.testing.assert_array_equal(actual,image[:,:,3])
    def test_cache_identity_and_edge_parameters_are_separate(self):
        first=se.process(self.request());entry=first['entries'][0];self.assertFalse(entry['cached'])
        second=se.process(self.request());self.assertTrue(second['entries'][0]['cached'])
        self.assertEqual(entry['cache_key'],second['entries'][0]['cache_key'])
        self.assertEqual(Image.open(entry['rgba_original']).mode,'RGBA');self.assertEqual(Image.open(entry['rgba_original']).size,(80,80))
        changed=se.process(self.request(parameters={'tolerance':10}));self.assertNotEqual(entry['cache_key'],changed['entries'][0]['cache_key'])
        self.assertTrue(Path(entry['mask_original']).is_file())
    def test_same_pixels_new_session_keep_new_source_and_order(self):
        original=se.process(self.request())['entries'][0];copy=self.root/'copy.png';copy.write_bytes(self.source.read_bytes())
        result=se.process(self.request(frames=[{'source_index':38,'file':str(copy)},{'source_index':16,'file':str(self.source)}]))
        self.assertEqual([e['source_index'] for e in result['entries']],[38,16]);self.assertEqual(result['entries'][0]['source'],str(copy));self.assertEqual(original['cache_key'],result['entries'][0]['cache_key'])
    def test_existing_mask_hash_participates_in_cache(self):
        b={'id':'alpha','identity':'existing-alpha-v1','available':True,'ai':False};path=self.root/'mask.png';Image.new('L',(80,80),255).save(path)
        one=se.cache_key(self.source,b,{},path);Image.new('L',(80,80),0).save(path);two=se.cache_key(self.source,b,{},path);self.assertNotEqual(one,two)
    def test_corrupt_cache_recomputed_without_overwriting_original(self):
        entry=se.process(self.request())['entries'][0];mask=Path(entry['mask_original']);mask.write_bytes(b'broken')
        repaired=se.process(self.request())['entries'][0];self.assertFalse(repaired['cached']);self.assertNotEqual(entry['mask_original'],repaired['mask_original']);self.assertEqual(mask.read_bytes(),b'broken')
    def test_partial_failure_preserves_completed_and_retries_pending(self):
        missing=self.root/'missing.png';request=self.request(frames=[{'source_index':0,'file':str(self.source)},{'source_index':1,'file':str(missing)}])
        # An inaccessible source is reported per frame, rather than discarding the first result.
        partial=se.process(request);self.assertEqual(len(partial['entries']),1);self.assertEqual(len(partial['errors']),1)
        self.assertTrue(list((self.root/'PrivateReview/SpriteEngineCache').rglob('result.json')))
        missing.write_bytes(self.source.read_bytes());result=se.process(request);self.assertTrue(all(e['cached'] for e in result['entries']))
    def test_busy_queue_never_submits_or_interrupts(self):
        backend={**self.backend,'id':'u2net-local','ai':True,'identity':'u2net-onnx-studio-v1:'+se.digest(studio.MODEL)}
        request=self.request(engine=backend['id'],discovery={'engines':[backend],'connected':True,'url':'http://127.0.0.1:8188'})
        with patch.object(se.Client,'occupied',return_value=True),patch.object(se.Client,'json') as post:
            result=se.process(request);self.assertTrue(result['queue_busy']);post.assert_not_called()
    def test_unavailable_backend_never_runs(self):
        with self.assertRaises(se.EngineError):se.process(self.request(engine='comfy:BiRefNetRMBG:Lucida'))
    def test_comfy_workflow_error_not_confused_with_server_outage(self):
        class Fake:
            url='http://127.0.0.1:8188'
            def occupied(self):return False
            def upload(self,p):return 'fixture.png'
            def json(self,path,value=None,timeout=3):
                if path=='/prompt':return {'prompt_id':'owned-test-job'}
                return {'owned-test-job':{'status':{'status_str':'error','messages':['bad workflow']}}}
        folder=self.root/'job';folder.mkdir()
        adapter=se.ComfyAdapter(Fake(),{'node':'BiRefNetRMBG','model':'Lucida'})
        with self.assertRaises(se.WorkflowError):adapter.infer(self.source,folder,{},lambda *a:None)
        self.assertFalse(se.read(folder/'remote-job.json').get('prompt_id'));self.assertTrue(list(folder.glob('failed-job-*.json')))
    def test_resume_owned_prompt_queries_history_without_duplicate_submission(self):
        folder=self.root/'resume';folder.mkdir();se.atomic(folder/'remote-job.json',{'prompt_id':'owned','url':'http://127.0.0.1:8188'})
        encoded=io.BytesIO();Image.new('L',(80,80),128).save(encoded,format='PNG')
        class Fake:
            url='http://127.0.0.1:8188'
            def occupied(self):raise AssertionError('Must not request permission to read an owned job')
            def upload(self,p):raise AssertionError('Must not upload again')
            def json(self,path,value=None,timeout=3):
                if path.startswith('/history/'):return {'owned':{'outputs':{'4':{'images':[{'filename':'mask.png','type':'output'}]}}}}
                raise AssertionError('Must not submit duplicate prompt')
            def raw(self,path,timeout=3):return encoded.getvalue()
        mask,info=se.ComfyAdapter(Fake(),{}).infer(self.source,folder,{},lambda *a:None)
        self.assertEqual(info['prompt_id'],'owned');self.assertEqual(mask[0,0],128)
    def test_forged_backend_availability_cannot_enable_weight_download(self):
        forged={'id':'comfy:BiRefNetRMBG:Lucida','available':True,'ai':True,'identity':'forged','proof':[]}
        request=self.request(engine=forged['id'],discovery={'engines':[forged],'connected':True,'url':'http://127.0.0.1:8188','comfy_root':str(self.root)})
        with patch.object(se.Client,'json',return_value={}) as client:
            with self.assertRaises(se.EngineError):se.process(request)
            self.assertNotIn('/prompt',[call.args[0] for call in client.call_args_list])
    def test_wrong_installation_folder_cannot_enable_remote_loader(self):
        command=json.dumps({'exe':str(self.root/'portable/python_embeded/python.exe'),'cmd':'python.exe ComfyUI/main.py --port 8188'})
        with patch.object(se.subprocess,'run',return_value=type('Result',(),{'stdout':command})()):
            with self.assertRaises(se.EngineError):se.verify_running_root('http://127.0.0.1:8188',self.root/'different/ComfyUI')
            se.verify_running_root('http://127.0.0.1:8188',self.root/'portable/ComfyUI')
    def test_forged_native_backend_blocked_when_nodes_absent(self):
        forged={'id':'comfy:RemoveBackground:lucida.safetensors','available':True,'node':'RemoveBackground','loader':'LoadBackgroundRemovalModel','model':'lucida.safetensors','ai':True,'identity':'forged','proof':['lucida.safetensors']}
        request=self.request(engine=forged['id'],discovery={'engines':[forged],'connected':True,'url':'http://127.0.0.1:8188','comfy_root':str(self.root)})
        with patch.object(se.Client,'json',return_value={}) as client:
            with self.assertRaises(se.EngineError):se.process(request)
            self.assertNotIn('/prompt',[call.args[0] for call in client.call_args_list])
    def test_combo_options_supports_legacy_and_v3_formats(self):
        legacy={'input':{'required':{'model':[['Lucida','BiRefNet-general'],{}]}}}
        v3={'input':{'required':{'bg_removal_name':['COMBO',{'options':['lucida.safetensors','birefnet.safetensors']}]}}}
        self.assertEqual(se.combo_options(legacy,'model'),['Lucida','BiRefNet-general'])
        self.assertEqual(se.combo_options(v3,'bg_removal_name'),['lucida.safetensors','birefnet.safetensors'])
    def test_native_remove_background_discovery_and_dedup(self):
        objects={
            'LoadImage':{'input':{'required':{}}},
            'SaveImage':{'input':{'required':{}}},
            'MaskToImage':{'input':{'required':{}}},
            'LoadBackgroundRemovalModel':{'input':{'required':{'bg_removal_name':['COMBO',{'options':['birefnet.safetensors','lucida.safetensors']}]}}},
            'RemoveBackground':{'input':{'required':{'bg_removal_model':['BACKGROUND_REMOVAL'],'image':['IMAGE']}}},
        }
        items=se.backends(str(self.root),objects,'0.46.0')
        by_id={x['id']:x for x in items}
        self.assertTrue(by_id['comfy:RemoveBackground:lucida.safetensors']['available'])
        self.assertTrue(by_id['comfy:RemoveBackground:birefnet.safetensors']['available'])
        self.assertEqual(by_id['comfy:RemoveBackground:lucida.safetensors']['name'],'Lucida · ComfyUI')
        self.assertNotIn('comfy:BiRefNetRMBG:Lucida',by_id)
        self.assertIn('comfy:RMBG:RMBG-2.0',by_id)
        self.assertFalse(by_id['comfy:RMBG:RMBG-2.0']['available'])
    def test_native_remove_background_workflow_submission(self):
        submitted=[]
        encoded=io.BytesIO();Image.new('L',(80,80),200).save(encoded,format='PNG')
        class Fake:
            url='http://127.0.0.1:8188'
            def occupied(self):return False
            def upload(self,p):return 'uploaded.png'
            def json(self,path,value=None,timeout=3):
                if path=='/prompt':submitted.append(value['prompt']);return {'prompt_id':'native-job'}
                if path=='/history/native-job':return {'native-job':{'outputs':{'4':{'images':[{'filename':'mask.png','type':'output'}]}}}}
                raise AssertionError('Unexpected json path: '+path)
            def raw(self,path,timeout=3):return encoded.getvalue()
        folder=self.root/'native';folder.mkdir()
        mask,info=se.ComfyAdapter(Fake(),{'node':'RemoveBackground','loader':'LoadBackgroundRemovalModel','model':'lucida.safetensors'}).infer(self.source,folder,{},lambda *a:None)
        self.assertEqual(info['prompt_id'],'native-job')
        self.assertEqual(int(mask[0,0]),200)
        wf=submitted[0]
        self.assertEqual(wf['1b'],{'class_type':'LoadBackgroundRemovalModel','inputs':{'bg_removal_name':'lucida.safetensors'}})
        self.assertEqual(wf['2'],{'class_type':'RemoveBackground','inputs':{'bg_removal_model':['1b',0],'image':['1',0]}})
        self.assertEqual(wf['3'],{'class_type':'MaskToImage','inputs':{'mask':['2',0]}})
        self.assertEqual(wf['4']['class_type'],'SaveImage')

    def test_rmbg3_discovery_and_workflow_submission(self):
        objects={
            'LoadImage':{'input':{'required':{}}},
            'SaveImage':{'input':{'required':{}}},
            'MaskToImage':{'input':{'required':{}}},
            'UNETLoader':{'input':{'required':{'unet_name':[['RMBG-3.0-nvfp4.safetensors'],{}]}}},
            'CLIPLoader':{'input':{'required':{'clip_name':[['flux2 krea\\qwen3vl_4b_fp8_scaled.safetensors'],{}],'type':[['sd3','fibo2'],{}]}}},
            'VAELoader':{'input':{'required':{'vae_name':[['Flux.2\\flux2-vae.safetensors'],{}]}}},
            'AILab_RMBG3':{'input':{'required':{'model':['MODEL'],'clip':['CLIP'],'vae':['VAE'],'image':['IMAGE']}}},
        }
        items=se.backends(str(self.root),objects,'0.47.2')
        by_id={x['id']:x for x in items}
        rmbg3=by_id['comfy:AILab_RMBG3:RMBG-3.0-nvfp4.safetensors']
        self.assertTrue(rmbg3['available'])
        self.assertEqual(rmbg3['name'],'RMBG-3.0 · ComfyUI')
        submitted=[]
        encoded=io.BytesIO();Image.new('L',(80,80),210).save(encoded,format='PNG')
        class Fake:
            url='http://127.0.0.1:8188'
            def occupied(self):return False
            def upload(self,p):return 'uploaded.png'
            def json(self,path,value=None,timeout=3):
                if path=='/prompt':submitted.append(value['prompt']);return {'prompt_id':'rmbg3-job'}
                if path=='/history/rmbg3-job':return {'rmbg3-job':{'outputs':{'4':{'images':[{'filename':'mask.png','type':'output'}]}}}}
                raise AssertionError('Unexpected json path: '+path)
            def raw(self,path,timeout=3):return encoded.getvalue()
        folder=self.root/'rmbg3';folder.mkdir()
        mask,info=se.ComfyAdapter(Fake(),rmbg3).infer(self.source,folder,{},lambda *a:None)
        self.assertEqual(info['prompt_id'],'rmbg3-job')
        self.assertEqual(int(mask[0,0]),210)
        wf=submitted[0]
        self.assertEqual(wf['1u'],{'class_type':'UNETLoader','inputs':{'unet_name':'RMBG-3.0-nvfp4.safetensors','weight_dtype':'default'}})
        self.assertEqual(wf['1c'],{'class_type':'CLIPLoader','inputs':{'clip_name':'flux2 krea\\qwen3vl_4b_fp8_scaled.safetensors','type':'fibo2','device':'default'}})
        self.assertEqual(wf['1v'],{'class_type':'VAELoader','inputs':{'vae_name':'Flux.2\\flux2-vae.safetensors'}})
        self.assertEqual(wf['2']['class_type'],'AILab_RMBG3')
        self.assertEqual(wf['3'],{'class_type':'MaskToImage','inputs':{'mask':['2',1]}})
        objects_missing={**objects,'UNETLoader':{'input':{'required':{'unet_name':[['other-model.safetensors'],{}]}}}}
        disabled=next(x for x in se.backends(str(self.root),objects_missing,'0.47.2') if x.get('node')=='AILab_RMBG3')
        self.assertFalse(disabled['available'])

    def test_multimatte_discovery_only_enables_local_weights_and_submits_workflow(self):
        weight=self.root/'models/RMBG/MultiMatte/MultiMatte-bf16.safetensors'
        weight.parent.mkdir(parents=True,exist_ok=True);weight.write_bytes(b'bf16-test-weights')
        objects={
            'LoadImage':{'input':{'required':{}}},
            'SaveImage':{'input':{'required':{}}},
            'MaskToImage':{'input':{'required':{}}},
            'AILab_MultiMatte':{'input':{'required':{'image':['IMAGE']},'optional':{'model':[['MultiMatte-bf16 (1.57GB)','MultiMatte-fp8 (0.84GB)','MultiMatte-fp32 (3.13GB)'],{}]}}},
        }
        items=se.backends(str(self.root),objects,'0.47.2')
        mm=[x for x in items if x.get('node')=='AILab_MultiMatte']
        self.assertEqual([x['id'] for x in mm],['comfy:AILab_MultiMatte:MultiMatte-bf16 (1.57GB)'])
        self.assertTrue(mm[0]['available'])
        self.assertEqual(mm[0]['name'],'MultiMatte (bf16) · ComfyUI')
        submitted=[]
        encoded=io.BytesIO();Image.new('L',(80,80),220).save(encoded,format='PNG')
        class Fake:
            url='http://127.0.0.1:8188'
            def occupied(self):return False
            def upload(self,p):return 'uploaded.png'
            def json(self,path,value=None,timeout=3):
                if path=='/prompt':submitted.append(value['prompt']);return {'prompt_id':'mm-job'}
                if path=='/history/mm-job':return {'mm-job':{'outputs':{'4':{'images':[{'filename':'mask.png','type':'output'}]}}}}
                raise AssertionError('Unexpected json path: '+path)
            def raw(self,path,timeout=3):return encoded.getvalue()
        folder=self.root/'mm';folder.mkdir()
        mask,info=se.ComfyAdapter(Fake(),mm[0]).infer(self.source,folder,{},lambda *a:None)
        self.assertEqual(info['prompt_id'],'mm-job')
        self.assertEqual(int(mask[0,0]),220)
        wf=submitted[0]
        self.assertEqual(wf['2']['class_type'],'AILab_MultiMatte')
        self.assertEqual(wf['2']['inputs']['model'],'MultiMatte-bf16 (1.57GB)')
        self.assertEqual(wf['2']['inputs']['background'],'Alpha')
        self.assertEqual(wf['3'],{'class_type':'MaskToImage','inputs':{'mask':['2',1]}})
        forged={'id':'comfy:AILab_MultiMatte:MultiMatte-fp8 (0.84GB)','available':True,'node':'AILab_MultiMatte','model':'MultiMatte-fp8 (0.84GB)','ai':True,'identity':'forged','proof':[]}
        with patch.object(se,'fetch_objects',return_value=objects),patch.object(se.Client,'json',return_value={'system':{'comfyui_version':'0.47.2'}}) as client:
            with self.assertRaises(se.EngineError):se.process(self.request(engine=forged['id'],discovery={'engines':[forged],'connected':True,'url':'http://127.0.0.1:8188','comfy_root':str(self.root)}))
            self.assertNotIn('/prompt',[call.args[0] for call in client.call_args_list])

    def test_multimatte_blocks_mismatched_running_root(self):
        weight=self.root/'models/RMBG/MultiMatte/MultiMatte-bf16.safetensors'
        weight.parent.mkdir(parents=True,exist_ok=True);weight.write_bytes(b'bf16-test-weights')
        objects={
            'LoadImage':{'input':{'required':{}}},
            'SaveImage':{'input':{'required':{}}},
            'MaskToImage':{'input':{'required':{}}},
            'AILab_MultiMatte':{'input':{'required':{'image':['IMAGE']},'optional':{'model':[['MultiMatte-bf16 (1.57GB)'],{}]}}},
        }
        backend=next(x for x in se.backends(str(self.root),objects,'0.47.2') if x.get('node')=='AILab_MultiMatte')
        command=json.dumps({'exe':str(self.root/'other/python_embeded/python.exe'),'cmd':'python.exe ComfyUI/main.py --port 8188'})
        with patch.object(se,'fetch_objects',return_value=objects),patch.object(se.Client,'json',return_value={'system':{'comfyui_version':'0.47.2'}}) as client,patch.object(se.subprocess,'run',return_value=type('Result',(),{'stdout':command})()):
            with self.assertRaises(se.EngineError):
                se.process(self.request(engine=backend['id'],discovery={'engines':[backend],'connected':True,'url':'http://127.0.0.1:8188','comfy_root':str(self.root)}))
            self.assertNotIn('/prompt',[call.args[0] for call in client.call_args_list])

    def test_refined_rgba_and_independent_outline_enter_existing_pipeline(self):
        original=se.process(self.request())['entries'][0]
        mask=np.asarray(Image.open(original['mask_original']));rgba=np.asarray(Image.open(self.source)).copy();rgba[:,:,3]=mask;rgba[12,20]=[200,10,20,255]
        color=self.root/'refined.png';Image.fromarray(rgba).save(color)
        s={'frames':[{'file':str(self.source)}],'source':{'width':80,'height':80},'settings':{'roi':None,'segmentation':'chroma','mask_overrides':{'0':original['mask_original']},'sprite_engine':{'version':1,'frames':{'0':{'mask':original['mask_original'],'rgba':str(color)}}}}}
        pixels,cutout,info=studio.frame_mask(self.root/'session.json',s,0)
        self.assertEqual(cutout[12,20],0);self.assertEqual(info['presentation_alpha'][12,20],255);self.assertEqual(pixels[12,20,0],200)
        self.assertEqual(pixels.shape,(80,80,4))

if __name__=='__main__':unittest.main()
