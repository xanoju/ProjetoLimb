"""Original mathematical example. Scripted faces, not original-client execution or engine replacement."""
from fractions import Fraction as F
from pathlib import Path
import json

ROOT=Path(__file__).resolve().parents[1]
OUT=ROOT/'Reports/GameRules'
text=[];ledger=[];stats={'clashes':0,'unopposed_skills':0,'attack_coins':0};resources={'Wrath':0,'Lust':0,'Gloom':0}
units={
 'A':dict(name='Aurora',hp=80,maxhp=80,sp=30,speed=7,base=4,coin=2,n=3,threshold=40,sin='Wrath',side='ally'),
 'B':dict(name='Boreal',hp=70,maxhp=70,sp=0,speed=3,base=5,coin=2,n=2,threshold=35,sin='Lust',side='ally'),
 'C':dict(name='Cedro',hp=65,maxhp=65,sp=-10,speed=5,base=12,coin=-3,n=3,threshold=25,sin='Gloom',side='ally'),
 'X':dict(name='Sentinela X',hp=31,maxhp=31,sp=None,speed=4,base=4,coin=2,n=2,threshold=15,sin='Pride',side='enemy'),
 'Y':dict(name='Sentinela Y',hp=28,maxhp=28,sp=None,speed=6,base=6,coin=2,n=2,threshold=10,sin='Envy',side='enemy'),
 'Z':dict(name='Sentinela Z',hp=32,maxhp=32,sp=None,speed=6,base=5,coin=1,n=2,threshold=16,sin='Sloth',side='enemy')}
for u in units.values():u.update(stagger=0,broken=False,burn_p=0,burn_c=0,normal_requested=0,normal_hp=0)
units['Y'].update(burn_p=2,burn_c=2)
initial=json.loads(json.dumps(units));round_no=0
def say(s=''):text.append(s)
def state():return {k:dict(v) for k,v in units.items()}
def chance(u):return F(1,2) if u['sp'] is None else F(50+u['sp'],100)
def sp(k,delta,reason):
 u=units[k]
 if u['sp'] is None:return
 old=u['sp'];u['sp']=max(-45,min(45,old+delta));say(f'- SP {k}: {old} → {u["sp"]} ({reason}; delta pedido {delta:+}).')
def use(k):
 if units[k]['side']=='ally':resources[units[k]['sin']]+=1;say(f'- Recurso: {units[k]["sin"]} +1 ao usar a habilidade; total {resources[units[k]["sin"]]}.')
def power(k,faces):
 u=units[k];return max(0,u['base']+faces.count('H')*u['coin'])
def clash(a,b,script):
 stats['clashes']+=1;use(a);use(b);ca=units[a]['n'];cb=units[b]['n'];say(f'\n### Clash {a} × {b}\n\nOs dois possuem Offense10, portanto bônus de nível no Clash=0. Moedas ordinárias; sem efeitos de Clash Power/Final Power.\n')
 for n,(fa,fb) in enumerate(script,1):
  assert len(fa)==ca and len(fb)==cb
  pa,pb=power(a,fa),power(b,fb);say(f'**Troca {n}.** {a}: SP{units[a]["sp"]}, p(cara)={float(chance(units[a])):.0%}, {ca} moedas, {fa}; P={units[a]["base"]}+{fa.count("H")}×({units[a]["coin"]:+})={pa}. {b}: sem SP, p=50%, {cb} moedas, {fb}; P={units[b]["base"]}+{fb.count("H")}×({units[b]["coin"]:+})={pb}.')
  if pa>pb:cb-=1;say(f'{a} vence a troca; última moeda ordinária de {b} destruída. Restam {ca} × {cb}.')
  elif pb>pa:ca-=1;say(f'{b} vence a troca; última moeda ordinária de {a} destruída. Restam {ca} × {cb}.')
  else:say('Empate: nenhuma moeda removida; repetir com relançamento.')
  ledger.append(dict(round=round_no,kind='clash_exchange',a=a,b=b,faces_a=fa,faces_b=fb,power_a=pa,power_b=pb,remaining_a=ca,remaining_b=cb))
 assert cb==0 and ca>0,'This fixed teaching script expects ally winner'
 sp(a,10+2*(len(script)-1),'perfil de exemplo: 10 + 2 por troca após a primeira')
 say(f'{a} vence o Clash. O poder das disputas não é transportado: o ataque começa novamente no Base Power e relança as moedas sobreviventes.\n')
 return len(script)
def attack(a,b,faces,exchanges=0,unopposed=False):
 if unopposed:stats['unopposed_skills']+=1;use(a)
 ua,ub=units[a],units[b];p=ua['base'];say(f'\n### Ataque {a} → {b} '+('(sem oposição)' if unopposed else '(após Clash)')+'\n')
 say(f'Base {p}; Coin Power {ua["coin"]:+}; p(cara) atual {float(chance(ua)):.0%}; Offense10, Defense10, Δ=0, L=0. Afinidade neutra1→contribuição0; dinâmico D=0, crítico0. Bônus das trocas=0,03×{exchanges}={float(F(3,100)*exchanges):g}.')
 for i,face in enumerate(faces,1):
  if ub['hp']<=0:say(f'Moedas {i} em diante não executadas: alvo derrotado.');break
  stats['attack_coins']+=1;oldp=p;p=max(0,p+(ua['coin'] if face=='H' else 0));physical=2 if ub['stagger'] else 1;r=physical-1;static=F(r)+F(3,100)*exchanges;raw=p*(1+static);dmg=max(1,int(max(raw,F(p,20),1)));before=ub['hp'];loss=min(before,dmg);ub['hp']-=loss;ua['normal_requested']+=dmg;ua['normal_hp']+=loss
  say(f'**Golpe {i}: {face}**. P={oldp}'+(f'+({ua["coin"]:+})' if face=='H' else '+0')+f'={p}. Resistência física antes do golpe={physical}→R={r}; S={float(static):g}. Dano intermediário={p}×(1+{float(static):g})×1={float(raw):g}; piso escolhido=floor(max({float(raw):g},1,{float(F(p,20)):g}))={dmg}. Escudo0; HP {before}−{loss}={ub["hp"]}; excesso descartado={dmg-loss}.')
  ledger.append(dict(round=round_no,kind='hit',actor=a,target=b,coin=i,face=face,power=p,offense=10,defense=10,physical_before=physical,sin_resistance=1,clash_count=exchanges,static=str(static),dynamic=0,raw=str(raw),damage_requested=dmg,hp_loss=loss,hp_before=before,hp_after=ub['hp']))
  if ub['hp']>0 and not ub['broken'] and before>=ub['threshold']>ub['hp']:
   ub.update(stagger=1,broken=True);say(f'**Stagger de {b} após este golpe:** cruzou limiar configurado {ub["threshold"]}. A resistência alterada vale para os próximos golpes, não retroativamente. Neste cenário, permanece inativo até o fim da rodada seguinte.')
  if ub['hp']==0:
   say(f'**{b} derrotado.** A sequência para; os demais aliados elegíveis recebem a regra de SP escolhida para este exemplo.')
   if ua['side']=='ally':
    sp(a,10,'abate de inimigo do mesmo nível');
    for k,v in units.items():
     if k!=a and v['side']=='ally' and v['hp']>0:sp(k,5,'abate por aliado de inimigo do mesmo nível')
def endround():
 say('\n### Final da rodada\n')
 for k,u in units.items():
  if u['hp']>0 and u['burn_c']>0:
   before=u['hp'];u['hp']-=u['burn_p'];u['burn_c']-=1;say(f'Burn em {k}: HP{before}−Potency{u["burn_p"]}={u["hp"]}; Count reduz 1, agora {u["burn_p"]}/{u["burn_c"]}. Não se consome Count a cada golpe.')
   ledger.append(dict(round=round_no,kind='burn_end',target=k,potency=u['burn_p'],count_after=u['burn_c'],hp_before=before,hp_after=u['hp']))
 say('| Unidade | HP | SP | Stagger | Status ativo |\n|---|---:|---:|---|---|')
 for k,u in units.items():say(f'| {k} | {u["hp"]}/{u["maxhp"]} | {u["sp"] if u["sp"] is not None else "sem SP"} | {u["stagger"] if u["hp"]>0 else "derrotado"} | '+(f'Burn{u["burn_p"]}/{u["burn_c"]}' if u['hp']>0 and u['burn_c'] else '—')+' |')
 say('\nRecursos aliados: '+', '.join(f'{k}={v}' for k,v in resources.items())+'. Não há passiva ou ressonância elegível neste cenário, pois as três afinidades são diferentes.')
say('''# 13 — Exemplo completo de combate 3×3

**Exemplo matemático sintético**, calculado pelo script `Tools/build_rules_example.py`. Não executa o jogo original nem o Core Godot. Os nomes, habilidades, HP e limiares são próprios. Faces H/T são um roteiro explícito, não resultados atribuídos a uma seed ou ao RNG nativo. A segunda execução, de verdade no Core com seed2048, está no [capítulo14](14_LOG_REAL_DO_GODOT.md).

As regras-base são DOCUMENTADAS em [Skills](https://limbuscompany.wiki.gg/wiki/Skills), [Battles](https://limbuscompany.wiki.gg/wiki/Battles), [Damage](https://limbuscompany.wiki.gg/wiki/Damage), [Stagger](https://limbuscompany.wiki.gg/wiki/Stagger), [Burn](https://limbuscompany.wiki.gg/wiki/Burn) e no perfil de SP de [Thumb Sinclair](https://limbuscompany.wiki.gg/wiki/Thumb_Sinclair). Consulta pública indexada25/10/2026; revisões ao vivo não certificadas. Detalhamento de condições e limites nos capítulos01–08. Autoria comunitária: Limbus Company Wiki editors and contributors; síntese/contas próprias, atribuição CC BY-SA4.0 dos materiais adaptados.

**Contrato do exemplo:** encontro do tipo Focused; um slot por unidade; todas no nível10, Offense10/Defense10; todas as resistências neutras1 antes de Stagger; moedas ADD ordinárias, sem crítico, escudo, buffs, imunidade, Unbreakable, Excision ou AoE. Um limiar customizado por unidade. Usamos Stagger físico2 e bloqueio da rodada atingida/próxima. A política de piso final é uma escolha explícita do exemplo: floor(max(raw,1,0,05P)); sua ordem universal no cliente permanece desconhecida. Nenhum dano abaixo deve ser anunciado como medida do cliente.

O SP dos três aliados adota o perfil documental específico de +10+2(n−1) por vitória de Clash, +10 por abate e +5 por abate de aliado de inimigo de mesmo nível, com clamp45. Isso não é presumido universal para todas as Identities/inimigos. EnemiesX/Y/Z não têm SP e usam50% de cara. A potência de Burn foi colocada no setup, sem inventar timing de uma skill oficial.

## A — Preparação

| ID/nome | HP | SP/p(cara) | Velocidade | Off/Def | Skill: base, coin, quantidade | Resistências física/pecado | Limiar | Alvo |
|---|---:|---|---:|---|---|---|---:|---|''')
targets=dict(A='Z',B='Y',C='X',X='A',Y='C',Z='B')
for k,u in units.items():say(f'| {k}/{u["name"]} | {u["hp"]} | {u["sp"] if u["sp"] is not None else "sem SP"}/{float(chance(u)):.0%} | {u["speed"]} | 10/10 | {u["base"]}, {u["coin"]:+}, {u["n"]} moedas | 1/1 | {u["threshold"]} | {targets[k]} |')
say('''
Status no setup: somente Y recebe Burn Potency2/Count2 na preparação (rodada0). Não há outro status inicial. Habilidade de A tem Wrath; B Lust; C Gloom; portanto nenhum bônus de ressonância. Uma skill por unidade, sem mão aleatória neste exemplo.

## B — Planejamento, pares e iniciativa

1. **A(v7) → Z(v6), que mirava B:** redirecionamento válido,7>6; ambos ofensivos. A/Z formam Clash.
2. **B(v3) → Y(v6), que mira C:** redirecionamento inválido,3≤6; Y não passa a mirar B. Ação de B continua sem oposição.
3. **C(v5) → X(v4), que mirava A:** redirecionamento válido,5>4; C/X formam Clash.
4. Y continua mirando C. A ação de C já confronta X; Y não é automaticamente incluído num Clash de três. Seu ataque contra C é sem oposição.

Resolução adotada: A/Z em velocidade7; Y em6; C/X em5; B em3. Não é necessário resolver desempate de velocidades nesta sequência. Alvo direto que já mira o ator seria outro caminho para Clash, sem exigir velocidade maior; não confundir esse caso com redirecionamento.

## C/D — Rodada1: Clash e ataque vencedor
''')
round_no=1
n=clash('A','Z',[('HHT','HH'),('HTT','T')]);attack('A','Z','HHH',n)
say('\n## E — Ataque sem oposição antes do segundo Clash\n\nY(v6) mira C. C já se comprometeu contra X, e B(v3) não redirecionou Y(v6). Não há disputa de moedas Y/C.');attack('Y','C','HT',unopposed=True)
say('\n## Moedas negativas contra positivas\n\nC usa Base12/Coin−3/3moedas; X Base4/Coin+2/2moedas. Cara diminui o poder de C.');n=clash('C','X',[('TTT','HH'),('HTT','T')]);attack('C','X','HHH',n)
say('\n## Outro ataque sem oposição\n\nB não conseguiu redirecionar Y. Como o alvo ainda está vivo, a skill é executada sem Clash.');attack('B','Y','HT',unopposed=True);endround()
say('''
## F/G/H — Consequências para a rodada2

X e Z cruzaram seus limiares após o terceiro golpe e estão Staggered. Não podem oferecer ataques para Clash na rodada2. Y permanece ativo:HP12 ainda é maior que seu limiar10. Burn foi reduzido de2/2 para2/1 no final da rodada1.

Mantemos velocidades A7,Y6,Z6,C5,X4,B3 para isolar o exemplo; é uma entrada explícita da segunda rodada, não afirmação de que a velocidade real permanece fixa. Planos: A→Z, Y→C, C→X, B→Y. X/Z não têm ação elegível. A e C atacam alvos Staggered sem Clash. B continua lento demais para tomar Y de C. Assim há quatro sequências sem oposição.

## I — Rodada2 até vitória
''')
round_no=2
attack('A','Z','HHH',unopposed=True);attack('Y','C','HH',unopposed=True);attack('C','X','TTT',unopposed=True);attack('B','Y','HT',unopposed=True);endround()
assert [units[k]['hp'] for k in 'ABCXYZ']==[80,70,31,0,0,0]
assert [units[k]['sp'] for k in 'ABC']==[45,20,22]
assert stats=={'clashes':2,'unopposed_skills':6,'attack_coins':16}
say('''
## Resultado e leitura estratégica

**Vitória A/B/C em2rodadas**,2Clashes e6habilidades de ataque sem oposição,16golpes de moeda executados. A não precisou disputar novamente com Z na rodada2, pois Z estava Staggered. Os2Clashes produziram ataques vencedores adicionais; não somar moedas como se fossem novas skills. Os defensores perdedores X/Z não executaram suas skills ofensivas ordinárias.

| Ator | Dano normal calculado | HP normal retirado | Explicação |
|---|---:|---:|---|''')
for k in 'ABCXYZ':u=units[k];say(f'| {k} | {u["normal_requested"]} | {u["normal_hp"]} | '+('Sem dano normal executado' if not u['normal_requested'] else 'Diferença é excesso sobre o HP restante')+' |')
say('''
Burn retirou outros2HP deY no fim da rodada1. Os golpes aliados retiraram89HP; Burn2, total91, igual a31+28+32HP inimigos. Y retirou34HP deC. Ações relevantes: redirecionar duas ameaças, aceitar ataque sem oposição deY, explorar Stagger na rodada seguinte e reconhecer que cara é desfavorável nas moedas negativas.

## Contas complementares e limites

Base4/Coin+2/3 moedas: TTT→4; HTT→6; HHT→8; HHH→10 no Clash. No ataque, HHT produz poderes6,8,8 por golpe. Base12/Coin−3/3 moedas: TTT→12; HTT→9; HHT→6; HHH→3 no Clash; no ataque HHT produz9,6,6. Em cada nova troca, relançam-se as moedas sobreviventes a partir da base; no ataque, o poder acumula entre golpes.

SP−45/0/+30/+45 dão respectivamente5%/50%/80%/95% de cara na regra-base. Esses valores alteram probabilidades, não garantem as faces fixadas no roteiro. A modelagem estatística de moedas independentes é uma hipótese adicional para calcular probabilidades conjuntas; o RNG nativo não foi demonstrado.

Efeitos exclusivos, defesa, inquebráveis, multiplicadores não aditivos, speed real, tie-breaking, crescimento de slots, múltiplas partes, tags de alvo e ordem de efeitos podem alterar o resultado. O exemplo cobre deliberadamente um subconjunto, preserva a distinção entre regra documental e política escolhida e não substitui a auditoria do capítulo15.

Artefato de cálculo: [manual-example.json](evidence/manual-example.json). O script verifica HP/SP e contagens finais; valida a consistência aritmética deste exemplo, não comportamento do cliente oficial.
''')
(OUT/'13_EXEMPLO_COMPLETO_DE_COMBATE.md').write_text('\n\n'.join(text),encoding='utf-8')
(OUT/'evidence/manual-example.json').write_text(json.dumps(dict(scripted_faces=True,original_client_executed=False,engine_executed=False,initial=initial,ledger=ledger,final=state(),resources=resources,summary=stats),ensure_ascii=False,indent=2),encoding='utf-8')
print(json.dumps(dict(passed=True,summary=stats,hp=[units[k]['hp'] for k in 'ABCXYZ'],sp=[units[k]['sp'] for k in 'ABC']),ensure_ascii=False))
