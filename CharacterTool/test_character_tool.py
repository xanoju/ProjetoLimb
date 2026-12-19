import json, os, subprocess, tempfile, shutil
from pathlib import Path
root=Path(__file__).resolve().parents[1]
dotnet=root/'.tools/dotnet/dotnet.exe'; dll=root/'CharacterTool/bin/Debug/net8.0/CharacterTool.dll'
test_root=root/'TestResults'/'CharacterToolTemp'; test_root.mkdir(parents=True,exist_ok=True)
with tempfile.TemporaryDirectory(dir=test_root) as temp:
 game=Path(temp)/'Game'; art=game/'Art/Direction/knight-sheet'; art.mkdir(parents=True)
 for name in ['ready','slash','lunge']: shutil.copy2(root/'Game/Art/Direction/knight-sheet'/f'{name}.png',art/f'{name}.png')
 def call(*args,ok=True):
  p=subprocess.run([str(dotnet),str(dll),str(game),*args],capture_output=True,text=True,encoding='utf-8')
  assert (p.returncode==0)==ok,(args,p.stdout,p.stderr)
  return p.stdout.strip()
 call('demo','teste'); path=game/'CharacterLibrary/teste.json'; call('validate',str(path)); doc=json.loads(path.read_text(encoding='utf-8-sig')); assert len(doc['skills'][0]['coins'])==3
 # Godot's res:// root includes a trailing separator; the CLI and GUI must validate identically.
 trailing=subprocess.run([str(dotnet),str(dll),str(game)+os.sep,'validate',str(path)],capture_output=True,text=True)
 assert trailing.returncode==0,trailing.stderr
 doc['name']='Editado'; candidate=game/'candidate.json'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('put',str(candidate)); assert json.loads(path.read_text())['name']=='Editado'
 doc['id']='duplicado'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('put',str(candidate)); assert 'duplicado' in call('list','-')
 doc['skills'][0]['coins'][0]['heads']='ausente'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('validate',str(candidate),ok=False)
 doc['skills'][0]['coins'][0]['heads']='coin1_heads'; doc['animations'][0]['frames'][0]['sprite']='res://ausente.png'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('validate',str(candidate),ok=False)
 doc['animations'][0]['frames'][0]['sprite']='res://Art/Direction/knight-sheet/ready.png'
 doc['portrait']='res://ausente.png'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('validate',str(candidate),ok=False)
 doc['portrait']='res://Art/Direction/knight-sheet/ready.png'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('validate',str(candidate))
 doc['portrait']='res://../outside.png'; candidate.write_text(json.dumps(doc),encoding='utf8'); call('validate',str(candidate),ok=False)
 asset=call('import-png',str(art/'ready.png')); assert (game/asset[6:]).exists()
 call('delete','duplicado'); assert not (game/'CharacterLibrary/duplicado.json').exists()
 print('PASS: criar, ler, editar, duplicar, excluir, importar PNG, rejeitar sprite e animação ausentes; três moedas')
