"""Original synthetic content. No files/assets are read from the researched games."""
from pathlib import Path
import json
root=Path(__file__).resolve().parent.parent/'Data'
skills=[]
def effect(status,p,c,trigger='OnHit',target='Enemy',operation='Status'):
 return dict(Status=status,Potency=p,Count=c,Trigger=trigger,Target=target,Operation=operation)
def skill(id,name,base,powers,affinity='Ember',type='Slash',kind='Attack',rank=1,effects=None,unbreakable=False,excision=False,description='',resource=0,sp=0):
 skills.append(dict(Id=id,Name=name,Description=description,Kind=kind,Affinity=affinity,AttackType=type,BasePower=base,LevelModifier=0,Rank=rank,
  Coins=[dict(Power=p,Unbreakable=unbreakable,Excision=excision) for p in powers],Effects=effects or [],ResourceCost=resource,SanityCost=sp))
skill('mara1','Fio incandescente',6,[3,3],effects=[effect('Burn',2,1)],description='2 moedas · Burn 2/1 em cada acerto')
skill('mara2','Talho profundo',5,[4,4,4],rank=2,effects=[effect('Bleed',2,2,'OnHeadsHit')],description='3 moedas · cara: Bleed 2/2')
skill('mara3','Cortar o horizonte',10,[7],rank=3,excision=True,effects=[effect('Rupture',5,2)],description='Excision · pode destruir moeda Unbreakable')
skill('iria1','Maré de vidro',7,[3,3],affinity='Tide',type='Pierce',effects=[effect('Sinking',3,1)],description='Sinking 3/1 por acerto')
skill('iria2','Flor de sal',6,[4,4],affinity='Thorn',type='Pierce',rank=2,effects=[effect('Rupture',3,2)],description='Rupture 3/2 por acerto')
skill('iria3','Espiral',15,[-3,-3,-3],affinity='Gloom',type='Pierce',rank=3,effects=[effect('Sinking',6,2)],description='3 moedas negativas · Sinking 6/2')
skill('nox1','Pulso firme',8,[3],affinity='Gold',type='Blunt',effects=[effect('Tremor',4,2)],description='Tremor 4/2')
skill('nox2','Eco sísmico',6,[4,4],affinity='Gold',type='Blunt',rank=2,effects=[effect('Tremor',0,0,operation='Burst')],description='Tremor Burst no acerto')
skill('nox3','Constelação',8,[5,5,5],affinity='Spark',type='Blunt',rank=3,effects=[effect('Poise',4,3,'OnUse','Self')],description='Poise 4/3 antes de atacar')
skill('lio1','Passo leve',7,[4],affinity='Gale',type='Pierce',effects=[effect('Poise',2,2,'OnUse','Self')],description='Poise 2/2')
skill('lio2','Dança de agulhas',5,[4,4,4],affinity='Gale',type='Pierce',rank=2,effects=[effect('Bind',1,1,'OnHeadsHit')])
skill('lio3','Linha de ruptura',9,[6,6],affinity='Thorn',rank=3,effects=[effect('Rupture',4,2)])
skill('guard','Formar barreira',10,[3],affinity='Gold',kind='Guard',description='Escudo quando receber um ataque')
skill('evade','Passo de névoa',8,[6],affinity='Tide',kind='Evade',description='Esquiva vence em igualdade; reutiliza por moeda')
skill('counter','Responder',7,[4,4],affinity='Spark',type='Blunt',kind='Counter',description='Contra-ataca após a skill recebida, se puder agir')
for who,aff,name in [('mara','Ember','Sol de bolso'),('iria','Tide','Onda silenciosa'),('nox','Gold','Coração estelar'),('lio','Gale','Último vento')]:
 skill(who+'_limit',name,14,[6,6],affinity=aff,kind='Limit',resource=3,sp=15,effects=[effect('Vulnerable',1,1)],description='LIMITE · 3 recursos da afinidade + 15 SP')
 skills[-1]['RequiredLevel']=6
skill('rust1','Lâmina gasta',5,[3,3],type='Slash',effects=[effect('Bleed',1,1)])
skill('rust2','Investida',8,[4],affinity='Thorn',effects=[effect('Rupture',2,1)])
skill('wisp1','Chama fria',6,[3,3],affinity='Gloom',type='Pierce',effects=[effect('Burn',2,2)])
skill('wisp2','Sussurro',5,[4,4],affinity='Tide',type='Pierce',effects=[effect('Sinking',2,1)])
skill('anchor1','Impacto',7,[4],affinity='Gold',type='Blunt',effects=[effect('Tremor',3,2)])
skill('anchor2','Repique',5,[3,3,3],affinity='Spark',type='Blunt')
skill('boss1','Prisma fraturado',7,[3,3],affinity='Gloom',unbreakable=True,effects=[effect('Burn',2,1)])
skill('boss2','Refração',9,[4,4],affinity='Spark',type='Pierce',effects=[effect('Vulnerable',1,1)])
def unit(id,name,role,color,hp,skills,level=5,ai='pattern',pattern=None,slots=1,mental=True,physical=None,passives=None):
 return dict(Id=id,Name=name,Role=role,Color=color,Level=level,MaxHp=hp,DefenseModifier=0,MinSpeed=3,MaxSpeed=7,
  HasSanity=mental,Ai=ai,ActionSlots=slots,Skills=skills,Pattern=pattern or skills[:2],Physical=physical or {'Slash':1,'Pierce':1,'Blunt':1},Resistances={},Passives=passives or [])
characters=[
 unit('mara','Mara','Corte / combustão','#ff9776',112,['mara1','mara2','mara3','guard','mara_limit']),
 unit('iria','Íria','Perfuração / controle','#69d8dc',98,['iria1','iria2','iria3','evade','iria_limit']),
 unit('nox','Nox','Impacto / tremor','#d6bb82',138,['nox1','nox2','nox3','guard','counter','nox_limit'],physical={'Slash':.75,'Pierce':1.5,'Blunt':1}),
 unit('lio','Lio','Precisão / Poise','#b9a3ff',100,['lio1','lio2','lio3','evade','lio_limit'],passives=[effect('Poise',1,1,'RoundStart','Self')])]
enemies=[
 unit('rust','Errante de ferrugem','Ofensivo','#d47b69',54,['rust1','rust2'],level=4,mental=False),
 unit('wisp','Lume vazio','Status / caçador','#789dcc',58,['wisp1','wisp2'],level=4,ai='hunter',mental=False,physical={'Slash':1.5,'Pierce':1,'Blunt':.75}),
 unit('anchor','Âncora de pedra','Defensivo','#a3a6ac',85,['anchor1','anchor2','guard','counter'],level=5,ai='bulwark',pattern=['anchor1','guard','anchor2','counter'],mental=False,physical={'Slash':.75,'Pierce':1.5,'Blunt':1}),
 unit('prism','Prisma oco','Chefe / duas ações','#db91d1',185,['boss1','boss2'],level=7,slots=2,mental=False,physical={'Slash':1,'Pierce':.75,'Blunt':1.5})]
encounters=[dict(Id='training',Name='Portão de ferrugem',Description='Uma primeira leitura do confronto.',Waves=[['rust','rust','wisp']],Reward=30),
 dict(Id='ruins',Name='Arquivo soterrado',Description='Risco opcional. Escudos e status.',Waves=[['anchor','wisp']],Reward=35),
 dict(Id='bridge',Name='Ponte dos ecos',Description='Duas ondas; conserve a equipe.',Waves=[['rust','anchor'],['wisp','rust']],Reward=40),
 dict(Id='boss',Name='O farol partido',Description='Um prisma de duas ações e uma escolta.',Waves=[['prism','anchor']],Reward=70)]
nodes=[dict(Id='gate',Name='01 / Portão',Kind='Battle',Encounter='training',Next=['fork']),
 dict(Id='fork',Name='02 / Sinais na areia',Kind='Event',Next=['rest','ruins']),
 dict(Id='ruins',Name='03 / Arquivo soterrado',Kind='Battle',Encounter='ruins',EncounterPool=['ruins','training'],Next=['shop']),
 dict(Id='rest',Name='03 / Abrigo',Kind='Rest',Next=['shop']),
 dict(Id='shop',Name='04 / Oficina itinerante',Kind='Shop',Next=['bridge']),
 dict(Id='bridge',Name='05 / Ponte dos ecos',Kind='Battle',Encounter='bridge',Next=['relic']),
 dict(Id='relic',Name='06 / Fragmento celeste',Kind='Relic',Next=['beacon']),
 dict(Id='beacon',Name='07 / Farol partido',Kind='Battle',Encounter='boss',Next=['exit']),
 dict(Id='exit',Name='08 / Horizonte',Kind='End',Next=[])]
for path,value in [('Skills/skills.json',skills),('Characters/characters.json',characters),('Enemies/enemies.json',enemies),('Encounters/encounters.json',encounters),('Dungeons/expedition.json',nodes)]:
 (root/path).write_text(json.dumps(value,ensure_ascii=False,indent=2),encoding='utf-8')
print(f'Original data: {len(skills)} skills, {len(characters)} agents, {len(enemies)} enemies, {len(encounters)} encounters, {len(nodes)} nodes')
