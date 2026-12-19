"""Validate documentation artifacts and preservation; not a native-fidelity test."""
from pathlib import Path
import hashlib,json,re
from datetime import datetime,timezone

root=Path(__file__).resolve().parents[1]
folder=root/'Reports/GameRules';evidence=folder/'evidence'
names=['00_INDICE_GERAL','01_ESTRUTURA_DO_COMBATE','02_VELOCIDADE_E_ALVOS','03_CLASHES','04_MOEDAS_E_SANIDADE','05_FORMULAS_DE_DANO','06_DEFESAS_E_STAGGER','07_STATUS_E_EFEITOS','08_HABILIDADES_PASSIVAS_RESSONANCIA','09_IA_E_INIMIGOS','10_IDENTIDADES_E_PROGRESSAO','11_EGO','12_MODOS_DE_JOGO','13_EXEMPLO_COMPLETO_DE_COMBATE','14_LOG_REAL_DO_GODOT','15_ORIGINAL_VS_GODOT','16_REGRAS_NAO_CONFIRMADAS','17_FONTES_E_EVIDENCIAS','18_PLANO_DE_CORRECOES','REGRAS_COMPLETAS_LIMBUS_COMPANY']
errors=[];files=[];links_checked=0
def load(p):return json.loads(p.read_text(encoding='utf-8-sig'))
for name in names:
 p=folder/(name+'.md')
 if not p.exists():errors.append('missing '+name);continue
 data=p.read_bytes();text=data.decode('utf-8-sig');files.append(dict(path=p.name,bytes=len(data),sha256=hashlib.sha256(data).hexdigest()))
 if len(text)<600:errors.append('unexpectedly short '+name)
 for target in re.findall(r'\]\(([^)]+)\)',text):
  if target.startswith(('http:','https:','mailto:','#')):continue
  target=target.strip('<>').split('#')[0];target=re.sub(r':\d+$','',target)
  if not target:continue
  links_checked+=1
  path=Path(target) if re.match(r'^[A-Za-z]:[/\\]',target) else p.parent/target
  if not path.exists() and target not in ('evidence/code-preservation.json','evidence/document-validation.json'):errors.append(f'broken local link {p.name}: {target}')
baseline=load(evidence/'code-before.json');preservation=[]
for item in baseline:
 p=root/item['path'];actual=hashlib.sha256(p.read_bytes()).hexdigest().upper() if p.exists() else None
 same=actual==item['sha256'].upper();preservation.append(dict(path=item['path'],before=item['sha256'],after=actual,unchanged=same))
 if not same:errors.append('protected source changed '+item['path'])
(evidence/'code-preservation.json').write_text(json.dumps(dict(utc=datetime.now(timezone.utc).isoformat(),files=preservation,all_unchanged=all(x['unchanged'] for x in preservation)),ensure_ascii=False,indent=2),encoding='utf-8')
real=load(evidence/'real-battle.json');manual=load(evidence/'manual-example.json');damage=load(evidence/'damage-ledger.json');events=load(evidence/'real-events.json')
assert real['summary']['phase']=='Won'
assert sum(len(r['events']) for r in real['rounds'])+len(real['initialEvents'])==len(events)
assert len(damage)==real['summary']['normalDamageEvents']
assert real['summary']['attackingSkills']==real['summary']['unopposedSkills']+real['summary']['postClashSkills']
assert manual['summary']['clashes']==2 and [manual['final'][k]['hp'] for k in 'ABCXYZ']==[80,70,31,0,0,0]
receipts=[]
for p in folder.glob('sources-*.json'):
 data=load(p)
 for record in data.get('sources',[]):receipts.append(dict(ledger=p.name,record=record))
(evidence/'source-ledger.json').write_text(json.dumps(dict(consulted='2026-10-25',timezone='America/Sao_Paulo',records=receipts,warning='aliases may refer to same page; index crawl is not revision date'),ensure_ascii=False,indent=2),encoding='utf-8')
result=dict(utc=datetime.now(timezone.utc).isoformat(),passed=not errors,required_documents=len(names),documents=files,local_links_checked=links_checked,protected_source_files=len(preservation),source_receipts=len(receipts),real_summary=real['summary'],manual_summary=manual['summary'],errors=errors,limitations='Checks artifact presence, links, arithmetic summaries and protected hashes only; not literal completeness or original-client equivalence')
(evidence/'document-validation.json').write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps({k:v for k,v in result.items() if k not in ('documents',)},ensure_ascii=True,indent=2))
raise SystemExit(0 if result['passed'] else 1)

