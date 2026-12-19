using Threadbound.Core;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Globalization;

CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
string root=Path.GetFullPath(args[0]),output=Path.Combine(root,"Reports/GameRules/evidence");Directory.CreateDirectory(output);
var db=Database.Load(Path.Combine(root,"Data"));const uint seed=2048;
var battle=Campaign.BeginBattle(db,Campaign.New(db,seed),"training");
var initial=battle.CloneState();var initialEvents=battle.Events.ToArray();
var rounds=new List<object>();var allEvents=new List<BattleEvent>(initialEvents);var damageRows=new List<object>();
var damageByActor=new Dictionary<string,(int requested,int hp,int shield)>();
var md=new StringBuilder("# 14 — Log real do motor C# existente\n\nExecução independente de apresentação: RulesAuditRunner referencia o Core original, sem editar suas regras. Unidades e dados são os próprios do protótipo, não personagens oficiais. Seed **2048**, encontro `training`, equipe Mara/Íria/Nox. Fonte: arquivos Data e Core com hashes em evidence/code-before.json. Aleatoriedade xorshift32 própria, não o RNG original.\n\nRepetir: `Tools/RunRulesAudit.ps1`. Evidência completa: [real-battle.json](evidence/real-battle.json), [damage-ledger.json](evidence/damage-ledger.json).\n\n");
md.AppendLine("## Estado inicial e habilidades\n");
md.AppendLine("| ID / nome | HP/SP | Velocidade | Nível/Defense | Resistências físicas / afinidades | Habilidades na mão ou intenção | Status |\n|---|---|---:|---|---|---|---|");
foreach(var u in initial.Units){var d=db.Unit(u.DefinitionId);md.AppendLine($"| {u.Id} / {d.Name} | {u.Hp}/{u.MaxHp}; SP {u.Sanity} {(d.HasSanity?"":"(sem SP, cara50%)")} | {u.Speed} | {u.Level}/{u.Level+d.DefenseModifier} | {string.Join(",",d.Physical.Select(x=>$"{x.Key}:{x.Value}"))}; afinidade default1 | {string.Join(",",u.Ally?u.Hand:initial.EnemyPlans.Where(p=>p.ActorId==u.Id).Select(p=>p.SkillId))} | {Statuses(u.Statuses)} |");}
md.AppendLine("\n| Skill | Base | Moedas assinadas | Tipo/afinidade | Modificador de nível | Efeitos |\n|---|---:|---|---|---:|---|");
foreach(var s in db.Skills)md.AppendLine($"| {s.Id}: {s.Name} | {s.BasePower} | {string.Join(",",s.Coins.Select(c=>$"{c.Power:+0;-0;0}{(c.Unbreakable?" inquebrável":"")}{(c.Excision?" excision":"")}"))} | {s.Kind}/{s.AttackType}/{s.Affinity} | {s.LevelModifier} | {string.Join(";",s.Effects.Select(e=>$"{e.Trigger}:{e.Target}:{e.Operation}:{e.Status} {e.Potency}/{e.Count}"))} |");
int roundCount=0;while(battle.State.Phase==BattlePhase.Planning&&roundCount++<60){
    var before=battle.CloneState();var plans=battle.AutoPlan().ToArray();
    var planCopies=JsonSerializer.Deserialize<ActionPlan[]>(JsonSerializer.Serialize(plans,Json.Options),Json.Options)!;
    var slots=planCopies.Concat(before.EnemyPlans).ToArray();
    var bonus=RulesMath.Resonance(planCopies.OrderBy(p=>before.Units.Single(u=>u.Id==p.ActorId).Order).Select(p=>(Affinity?)db.Skill(p.SkillId).Affinity).ToArray());
    var resonance=planCopies.OrderBy(p=>before.Units.Single(u=>u.Id==p.ActorId).Order).Select((p,i)=>(p.ActorId,value:bonus[i])).ToDictionary(x=>x.ActorId,x=>x.value);
    md.AppendLine($"\n## Rodada {before.Round}\n\nRNG antes: `{before.RngState}`. O AutoPlan é heurística própria: maior score de poder e primeira intenção do inimigo com menor HP. Não é a IA do Limbus.\n");
    md.AppendLine("| Ator | Velocidade | Skill / Offense | Alvo | Slot escolhido | Origem |\n|---|---:|---|---|---|---|");
    foreach(var p in slots){var u=before.Units.Single(x=>x.Id==p.ActorId);var s=db.Skill(p.SkillId);md.AppendLine($"| {p.ActorId} | {u.Speed} | {p.SkillId} / {Math.Max(1,u.Level+s.LevelModifier+resonance.GetValueOrDefault(u.Id))} | {p.TargetId} | {p.TargetActionId} | {(u.Ally?"AutoPlan":"intenção gerada pelo Core")} |");}
    var events=battle.ResolveRound(plans).ToArray();allEvents.AddRange(events);var after=battle.CloneState();
    rounds.Add(new{round=before.Round,before,submitted=planCopies,events,after});
    md.AppendLine("\n### Pares realmente observados\n");
    foreach(var e in events.Where(e=>e.Kind is "TargetRedirected" or "ClashStarted" or "ClashWon" or "ActionCancelled"))md.AppendLine($"- E{e.Sequence}: `{e.Kind}` {e.Actor} → {e.Target}: {e.Text}");
    if(!events.Any(e=>e.Kind=="ClashStarted"))md.AppendLine("Nenhum ClashStarted nesta rodada.");
    md.AppendLine("\n### Todos os eventos, inclusive cada lançamento\n\n| Seq | Evento | Ator → alvo | Valor/texto | HP/SP e estados no snapshot |\n|---:|---|---|---|---|");
    foreach(var e in events)md.AppendLine($"| {e.Sequence} | {e.Kind} | {e.Actor} → {e.Target} | {e.Amount}; {e.Text.Replace("|","/")} | {string.Join("; ",e.Snapshot.Select(u=>$"{u.Id}:HP{u.Hp},SP{u.Sanity},Esc{u.Shield},Stg{u.StaggerLevel}{(u.Statuses.Length>0?", "+u.Statuses:"")}"))} |");
    md.AppendLine("\n### Cálculos de dano normais reconstituídos\n\nValores reconstruídos a partir do lançamento anterior ao impacto e das entradas declaradas, usando a fórmula do **nosso Core**. Isso audita seu log; não comprova a fórmula nativa.\n");
    var lastRoll=new Dictionary<(string,string),BattleEvent>();var clashCounts=new Dictionary<(string,string),int>();
    foreach(var e in events){
        if(e.Kind=="ClashWon")clashCounts[(e.Actor,e.Target)]=e.Amount;
        if(e.Kind=="UnbreakableRetaliation")clashCounts[(e.Actor,e.Target)]=0;
        if(e.Kind=="SkillEnded")clashCounts.Remove((e.Actor,e.Target));
        if(e.Kind=="CoinRolled"&&e.Target.Length>0)lastRoll[(e.Actor,e.Target)]=e;
        if(e.Kind!="DamageApplied")continue;
        if(!lastRoll.TryGetValue((e.Actor,e.Target),out var roll))throw new Exception("No preceding attack roll");
        var actor=before.Units.Single(u=>u.Id==e.Actor);var target=before.Units.Single(u=>u.Id==e.Target);var skill=db.Skill(slots.First(p=>p.ActorId==actor.Id).SkillId);var def=db.Unit(target.DefinitionId);
        var pre=roll.Snapshot.Single(u=>u.Id==e.Target);var post=e.Snapshot.Single(u=>u.Id==e.Target);
        int offense=Math.Max(1,actor.Level+skill.LevelModifier+resonance.GetValueOrDefault(actor.Id)),defense=target.Level+def.DefenseModifier,n=clashCounts.GetValueOrDefault((e.Actor,e.Target));
        double physical=def.Physical.GetValueOrDefault(skill.AttackType,1),sin=def.Resistances.GetValueOrDefault(skill.Affinity,1),dynamic=.1*(Potency(pre.Statuses,"Vulnerable")-Potency(pre.Statuses,"Protection"));
        bool critical=e.Text.Contains("CRÍTICO");var calc=RulesMath.Damage(roll.Amount,physical,sin,offense-defense,n,critical,dynamic,pre.StaggerLevel);
        if(calc.Damage!=e.Amount)throw new Exception($"Damage reconstruction mismatch E{e.Sequence}");
        int hpLoss=pre.Hp-post.Hp,shieldLoss=pre.Shield-post.Shield;var aggregate=damageByActor.GetValueOrDefault(e.Actor);damageByActor[e.Actor]=(aggregate.requested+e.Amount,aggregate.hp+hpLoss,aggregate.shield+shieldLoss);
        var row=new{sequence=e.Sequence,actor=e.Actor,target=e.Target,skill=skill.Id,coinRoll=roll.Amount,offense,defense,physical,sin,clashExchanges=n,critical,dynamic,preStagger=pre.StaggerLevel,postStagger=post.StaggerLevel,staticFraction=calc.Static,raw=calc.Raw,rounding="floor(max(raw,1,roll*.05)); minimum1",requestedDamage=e.Amount,hpBefore=pre.Hp,hpAfter=post.Hp,hpLoss,shieldLoss,overkill=Math.Max(0,e.Amount-hpLoss-shieldLoss),source="reconstructed from existing log and Core source; ordinary training profile without defensive substitutions"};damageRows.Add(row);
        md.AppendLine($"**E{e.Sequence}: {e.Actor} → {e.Target}**, {skill.Id}. Moeda `{roll.Text}`. P={roll.Amount}; Off={offense}, Def={defense}, Δ={offense-defense}; físico={physical}, afinidade={sin}; Stagger **antes**={pre.StaggerLevel}, após={post.StaggerLevel}; trocas={n}; crítico={critical}.\n\nS={calc.Static:R}; D={dynamic:R}; raw={roll.Amount}×(1+{calc.Static:R})×(1+{dynamic:R})={calc.Raw:R}; floor(max(raw,1,0.05P))={calc.Damage}. Escudo absorve {shieldLoss}; HP {pre.Hp}→{post.Hp} (perda efetiva {hpLoss}; overkill {Math.Max(0,e.Amount-hpLoss-shieldLoss)}).\n");
    }
    md.AppendLine("### Encerramento da rodada e preparação seguinte\n");
    var end=events.Last(e=>e.Kind=="RoundFinished");md.AppendLine($"Snapshot exato de RoundFinished = E{end.Sequence}. O estado after no JSON **pode já ser a rodada seguinte**, porque ResolveRound chama StartRound antes de retornar.\n");
    foreach(var u in end.Snapshot)md.AppendLine($"- {u.Id}: HP{u.Hp}/{u.MaxHp}, SP{u.Sanity}, Stagger{u.StaggerLevel}, status {u.Statuses}.");
    md.AppendLine($"\nRecursos depois de ResolveRound: {string.Join(", ",after.Resources.Select(p=>$"{p.Key}={p.Value}"))}. RNG `{after.RngState}`; fase `{after.Phase}`.\n");
}
if(battle.State.Phase!=BattlePhase.Won)throw new Exception("Expected victory");
var final=battle.CloneState();int clashes=allEvents.Count(e=>e.Kind=="ClashStarted"),coins=allEvents.Count(e=>e.Kind=="CoinStarted");
md.AppendLine($"\n## Resultado executado\n\nVitória dos aliados; **{roundCount} rodadas**, **{clashes} Clashes**, **{coins} etapas CoinStarted**. Uma etapa de moeda não é uma habilidade completa.\n\n| Ator | Dano normal pedido ao resolvedor | HP efetivamente retirado por esses golpes | Escudo absorvido |\n|---|---:|---:|---:|");foreach(var p in initial.Units.Select(u=>new KeyValuePair<string,(int requested,int hp,int shield)>(u.Id,damageByActor.GetValueOrDefault(u.Id))))md.AppendLine($"| {p.Key} | {p.Value.requested} | {p.Value.hp} | {p.Value.shield} |");
md.AppendLine("\n### Limites do log e instrumentação necessária\n\n- `CoinRolled` registra face, poder e chance textual; não registra a amostra uniforme do RNG nem seu estado por lançamento. O seed e estados de fronteira permitem repetir a execução inteira. Para auditar cada sorteio isolado seriam necessários sample/rng-before/rng-after e coin-index estruturados.\n- `DamageApplied.Amount` é dano solicitado antes de escudo e clamp de HP, não perda efetiva de vida. O ledger separa esses valores. Seu snapshot pode conter Stagger ativado pelo próprio hit: o cálculo acima usa o snapshot do roll anterior.\n- Recursos não aparecem em UnitView. Foram capturados os estados completos por rodada. Efeitos de consumo de Count não têm evento próprio em todos os pontos; inferência temporal exige ler Consume e snapshots seguintes.\n- Offense/Defense, grupos de dano, IDs de moedas destruídas e razão de elegibilidade de pares não são campos estruturados dos eventos. O ledger reconstitui apenas o perfil ordinário desta execução, sem guardas, substituições defensivas ou efeitos arbitrários. Não é instrumentação universal.\n- Dano de Burn/Bleed pode ter source vazio; não atribuir causalidade de todo dano de status a um personagem a partir desse log. Os totais da tabela são somente golpes normais; StatusDamage permanece integralmente no JSON.\n- RNG, IA/AutoPlan, ganhosSP, limiares, pânico, slots e arredondamento são próprios ou parciais. Ver [auditoria](15_ORIGINAL_VS_GODOT.md), [lacunas](16_REGRAS_NAO_CONFIRMADAS.md) e [plano](18_PLANO_DE_CORRECOES.md).\n");
int attackingSkills=0,unopposedSkills=0,postClashSkills=0;
var pendingClash=new HashSet<(string,string)>();var activeSkills=new HashSet<(string,string)>();
foreach(var e in allEvents){var key=(e.Actor,e.Target);if(e.Kind=="ClashWon")pendingClash.Add(key);if(e.Kind=="CoinStarted"&&activeSkills.Add(key)){attackingSkills++;if(pendingClash.Contains(key))postClashSkills++;else unopposedSkills++;}if(e.Kind=="SkillEnded"){activeSkills.Remove(key);pendingClash.Remove(key);}}
md.AppendLine($"\nHabilidades de ataque que chegaram a CoinStarted: **{attackingSkills}**, sendo **{postClashSkills} após vitória de Clash** e **{unopposedSkills} sem Clash anterior**. Contagem por início de sequência ator/alvo encerrada por SkillEnded; não confundir com as 27 moedas. Nesta execução não há Counter/retaliação especial. Os 311 eventos do JSON incluem **dois eventos iniciais**; a soma das seis resoluções de rodada continua 309.\n");
md.AppendLine("Na rodada1, todos os aliados escolhem e0_0_rust:s0. Íria(v5) reserva esse slot antes de Mara(v3) e Nox(v3), redirecionando Rust(v4). Somente Íria/Rust formam Clash. Os outros dois aliados não podem disputar novamente o slot já reservado. Essa escolha do AutoPlan ajuda a explicar por que nem todos os ataques observados eram Clashes.\n");
var result=new{utc=DateTime.UtcNow,seed,encounter="training",policy="existing AutoPlan unchanged",initial,initialEvents,definitions=db,rounds,final,summary=new{rounds=roundCount,clashes,attackCoinEvents=coins,attackingSkills,unopposedSkills,postClashSkills,normalDamageEvents=damageRows.Count,eventCount=allEvents.Count,phase=final.Phase.ToString()},limitations="not an execution of original Limbus Company; no raw RNG samples or native equivalence"};
File.WriteAllText(Path.Combine(output,"real-battle.json"),JsonSerializer.Serialize(result,Json.Options));
File.WriteAllText(Path.Combine(output,"damage-ledger.json"),JsonSerializer.Serialize(damageRows,Json.Options));
File.WriteAllText(Path.Combine(output,"real-events.json"),JsonSerializer.Serialize(allEvents,Json.Options));
File.WriteAllText(Path.Combine(root,"Reports/GameRules/14_LOG_REAL_DO_GODOT.md"),md.ToString());
Console.WriteLine(JsonSerializer.Serialize(result.summary,Json.Options));
static string Statuses(Dictionary<StatusKind,StatusState> statuses)=>string.Join(";",statuses.Select(s=>$"{s.Key} {s.Value.Potency}/{s.Value.Count}"));
static int Potency(string text,string name){var m=Regex.Match(text,@"\b"+name+@" (\d+)/(\d+)");return m.Success?int.Parse(m.Groups[1].Value):0;}

