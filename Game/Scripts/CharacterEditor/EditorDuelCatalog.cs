using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

// Registration adapter only: Core owns RNG, clashes and all damage calculations.
public static class EditorDuelCatalog {
    public static JsonObject? Register(DuelCatalog catalog,string gameRoot,string? id, JsonObject? document=null){
        if(string.IsNullOrEmpty(id))return null;
        var doc=document?.DeepClone().AsObject()??CharacterLibrary.Read(Path.Combine(gameRoot,"CharacterLibrary"),id);
        if(catalog.Policy=="threadbound-v2"){CharacterCombatV2.PrepareFallbacks(doc,gameRoot);catalog.Player=CharacterCombatV2.Apply(catalog,doc,catalog.Player);catalog.Validate();return doc;}
        var errors=CharacterLibrary.Validate(doc,gameRoot);if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));
        if(doc["skills"]!.AsArray().Count==0)throw new InvalidDataException("Crie uma skill antes de usar o personagem no duelo.");
        if(doc["duel_actor"]?.GetValue<string>() is string boundActor&&doc["skills"]!.AsArray().All(s=>s?["core_skill_id"] is not null)){
            var original=boundActor=="enemy"?catalog.Enemy:catalog.Player;catalog.Player=JsonSerializer.Deserialize<DuelFighterDef>(JsonSerializer.Serialize(original,DuelCatalog.Json),DuelCatalog.Json)!;
            catalog.Player.Name=doc["name"]!.GetValue<string>();catalog.Validate();return doc;
        }
        var skills=new List<string>();
        foreach(var sk in doc["skills"]!.AsArray()){
            string kind=sk!["type"]!.GetValue<string>();if(kind=="passive")continue;if(kind is not ("attack" or "defense"))throw new InvalidDataException("O Core atual suporta ataque e guarda; esquiva/contra ainda não possuem regras executáveis.");
            var coins=sk["coins"]!.AsArray();var powers=coins.Select(c=>c!["power"]!.GetValue<int>()).Distinct().ToArray();if(powers.Length!=1)throw new InvalidDataException("O Core atual exige poder de moeda uniforme dentro da skill.");
            string key="editor_"+id+"_"+sk["id"]!.GetValue<string>();skills.Add(key);
            catalog.Skills.Add(new DuelSkill{Id=key,Name=sk["name"]!.GetValue<string>(),Description=sk["description"]?.GetValue<string>()??"",Kind=kind=="attack"?"Attack":"Guard",BasePower=sk["base_power"]!.GetValue<int>(),CoinPower=powers[0],CoinCount=coins.Count});
        }
        catalog.Player.Name=doc["name"]!.GetValue<string>();catalog.Player.MaxHp=doc["stats"]?["hp"]?.GetValue<int>()??120;catalog.Player.Sanity=doc["stats"]?["sanity"]?.GetValue<int>()??0;
        catalog.Player.Skills=skills;catalog.Player.SpecialSkill=null;catalog.Player.StaggerThresholds=catalog.Player.StaggerThresholds.Where(x=>x<catalog.Player.MaxHp).ToList();catalog.Validate();return doc;
    }
    public static JsonObject RegisterEnemy(DuelCatalog catalog,string gameRoot,string id,JsonObject? document=null){
        var source=DuelCatalog.Load(Path.Combine(gameRoot,"Resources/Data/Duel/duel.json"));source.Policy=catalog.Policy;var doc=Register(source,gameRoot,id,document)!;
        var originalIds=doc["skills"]!.AsArray().Where(s=>s?["type"]?.GetValue<string>()!="passive").Select(s=>s!["core_skill_id"]?.GetValue<string>()??("editor_"+id+"_"+s["id"]!.GetValue<string>())).ToArray();var mapping=originalIds.Distinct().ToDictionary(s=>s,s=>"opponent_"+s);
        foreach(var pair in mapping){var skill=JsonSerializer.Deserialize<DuelSkill>(JsonSerializer.Serialize(source.Skill(pair.Key),DuelCatalog.Json),DuelCatalog.Json)!;skill.Id=pair.Value;catalog.Skills.Add(skill);}
        catalog.Enemy=source.Player;foreach(var card in catalog.Enemy.Deck)card.SkillId=mapping[card.SkillId];foreach(var passive in catalog.Enemy.Passives)foreach(var action in passive.Actions)if(mapping.TryGetValue(action.CardId,out var target))action.CardId=target;catalog.Enemy.Skills=catalog.Enemy.Skills.Select(s=>mapping[s]).ToList();if(catalog.Enemy.SpecialSkill is{} special)catalog.Enemy.SpecialSkill=mapping[special];
        doc["runtime_ids"]=new JsonArray(doc["skills"]!.AsArray().Select(s=>s?["type"]?.GetValue<string>()=="passive"?(JsonNode?)null:JsonValue.Create(mapping[s!["core_skill_id"]?.GetValue<string>()??("editor_"+id+"_"+s["id"]!.GetValue<string>())])).ToArray());catalog.Validate();return doc;
    }
    public static void Bind(JsonObject doc,DuelCatalog catalog,Dictionary<string,JsonObject> visuals,string actor="player",Action<string>? warning=null){
        var animations=doc["animations"]!.AsArray().OfType<JsonObject>().ToDictionary(a=>a["id"]!.GetValue<string>());
        foreach(var passive in doc["passives"]?.AsArray()??new JsonArray())foreach(var action in passive?["rules"]?["Actions"]?.AsArray()??new JsonArray())if(action?["Operation"]?.GetValue<string>()=="Transform"&&animations.TryGetValue(action["Value"]!.GetValue<string>(),out var transform))visuals[actor+"/transform/"+action["Value"]!.GetValue<string>()]=transform;
        var idle=animations[doc["idle_animation"]!.GetValue<string>()];visuals[actor+"_idle"]=idle;
        var firstSkill=doc["skills"]!.AsArray().FirstOrDefault(s=>s?["type"]?.GetValue<string>()!="passive")??doc["skills"]![0];
        var first=animations[firstSkill!["coins"]![0]!["heads"]!.GetValue<string>()];
        foreach(string role in new[]{actor+"_dash",actor+"_attack1",actor+"_attack2",actor+"_defense",actor+"_cast",actor=="player"?"angel_appear":"enemy_special",actor=="player"?"angel_lance":"enemy_special"}.Distinct()){
            string authored=doc["duel_actor"]?.GetValue<string>() is{} sourceActor?role.Replace(actor+"_",sourceActor+"_"):role;
            string? reference=doc["duel_visuals"]?[authored]?.GetValue<string>();
            if(role==actor+"_dash" && reference is null && doc["animation_roles"]?["dash"] is null)
                warning?.Invoke($"{doc["name"]}: sem clip de dash. O deslocamento usa Idle.");
            visuals[role]=reference is not null&&animations.TryGetValue(reference,out var ready)?ready:role.Contains("attack",StringComparison.Ordinal)?first:idle;
        }
        if(doc["animation_roles"] is JsonObject assigned)
            foreach(var pair in assigned)
                if(animations.TryGetValue(pair.Value!.GetValue<string>(),out var clip))visuals[actor+"_"+pair.Key]=clip;
        for(int s=0;s<doc["skills"]!.AsArray().Count;s++){var sk=doc["skills"]![s]!;if(sk["type"]?.GetValue<string>()=="passive"){string passiveId="card_passive_"+sk["id"]!.GetValue<string>();if(sk["coins"] is JsonArray pCoins){foreach(var pCoin in pCoins){JsonObject? pAnim=null;JsonNode? pTiming=null;foreach(string face in new[]{"victory","heads","tails"}){string? aid=pCoin?[face]?.GetValue<string>();if(!string.IsNullOrWhiteSpace(aid)&&animations.TryGetValue(aid,out var foundAnim)&&foundAnim["frames"] is JsonArray pfs&&pfs.Count>0){pAnim=foundAnim.DeepClone().AsObject();pTiming=pCoin?[face+"_timing"]?.DeepClone();break;}}if(pAnim is not null){pAnim["usage_timing"]=pTiming;visuals[$"{actor}/passive/{passiveId}"]=pAnim;break;}}}continue;}int i=0;foreach(var coin in sk["coins"]!.AsArray()){i++;
            string runtime=doc["runtime_ids"]?[s]?.GetValue<string>()??sk["core_skill_id"]?.GetValue<string>()??("editor_"+doc["id"]!.GetValue<string>()+"_"+sk["id"]!.GetValue<string>());
            string? defenseId=coin?["mode_animations"]?["defense"]?["heads"]?.GetValue<string>()??coin?["mode_animations"]?["defense"]?["tails"]?.GetValue<string>();
            if(defenseId is not null&&animations.TryGetValue(defenseId,out var defenseAnim)){
                visuals[$"{actor}/defense/{runtime}/{i}"]=defenseAnim.DeepClone().AsObject();
                if(!visuals.ContainsKey(actor+"_defense")||visuals[actor+"_defense"]==idle)visuals[actor+"_defense"]=defenseAnim.DeepClone().AsObject();
            }
            foreach(string face in new[]{"heads","tails","victory","destroyed"}.Where(face=>coin?[face] is not null||face=="destroyed"&&defenseId is not null)){
                JsonObject a;
                if(face=="destroyed"&&defenseId is not null&&animations.TryGetValue(defenseId,out var defClip)){
                    a=defClip.DeepClone().AsObject();
                }else{
                    a=CharacterAnimationProfile.CoinVisual(doc,sk!.AsObject(),i-1,face).DeepClone().AsObject();
                }
                a["usage_timing"]=coin![face+"_timing"]?.DeepClone();
                visuals[face=="victory"?DuelVisualLibrary.VictoryKey(actor,runtime,i):face=="destroyed"?DuelVisualLibrary.DestroyedKey(actor,runtime,i):DuelVisualLibrary.CoinKey(actor,runtime,i,face=="heads")]=a;
            }}}
    }
    public static void AddPresentation(AnimationDefinitions definitions,DuelCatalog catalog,JsonObject doc,Dictionary<string,JsonObject> visuals,string actor="player",bool validate=true){
        var fighter=actor=="player"?catalog.Player:catalog.Enemy;
        foreach(string skillId in fighter.Skills.Concat(fighter.SpecialSkill is{} special?new[]{special}:Array.Empty<string>())){var skill=catalog.Skill(skillId);var previous=definitions.Skills.SingleOrDefault(d=>d.SkillId==skillId);if(previous is not null)definitions.Skills.Remove(previous);
            // Bound stock profiles keep their authored fast clips unless the user
            // explicitly overrides timing. A five-second source video is not a
            // five-second combat action. Remapped opponent skills reuse that clip too.
            var source=doc["skills"]!.AsArray().FirstOrDefault(s=>s!["core_skill_id"]?.GetValue<string>()==skillId);
            if(doc["runtime_ids"] is JsonArray ids)for(int index=0;index<ids.Count;index++)if(ids[index]?.GetValue<string>()==skillId){source=doc["skills"]![index];break;}
            string? sourceId=source?["core_skill_id"]?.GetValue<string>();var authored=previous??definitions.Skills.SingleOrDefault(s=>s.SkillId==sourceId);
            var def=new SkillAnimationDefinition{SkillId=skillId,Label=skill.Name,BlendSeconds=0,Clash=authored?.Clash??definitions.Skills.First().Clash??new ClashPresentationSettings(),Finisher=authored?.Finisher};
            for(int i=1;i<=skill.CoinCount;i++){var mapping=new CoinAnimationDefinition{OriginalIndex=i};foreach(string face in new[]{"heads","tails","victory","destroyed"}){bool heads=face=="heads";
                string key=face=="victory"?DuelVisualLibrary.VictoryKey(actor,skillId,i):face=="destroyed"?DuelVisualLibrary.DestroyedKey(actor,skillId,i):DuelVisualLibrary.CoinKey(actor,skillId,i,heads);if(!visuals.TryGetValue(key,out var a))continue;var fs=a["frames"]!.AsArray();var t=a["usage_timing"];
                var usage=new AnimationUsagePlan(a,t);int start=usage.First,end=usage.Last,impact=usage.ImpactFrame;
                if(catalog.Policy!="threadbound-v2"&&face!="destroyed"&&sourceId is not null&&t is null&&!CharacterAnimationProfile.Authored(a)&&authored?.Coins.SingleOrDefault(c=>c.OriginalIndex==i) is{} native){if(face=="victory")mapping.Victory=native.Heads;else if(heads)mapping.Heads=native.Heads;else mapping.Tails=native.Tails;continue;}
                double duration=usage.Duration,at=usage.Contact,pause=usage.Pause;
                string clip="ed_"+definitions.Clips.Count;double length=duration+pause,attackStart=length+.01;
                definitions.Clips.Add(new AnimationClipDefinition{Id=clip,Label=skill.Name+" · moeda "+i+(heads?" CARA":" COROA"),Sections=new(){["Clash"]=new(){Start=0,End=length,Markers=new(){{"reveal",.001},{"contact",at},{"transition",length-.001}}},["Attack"]=new(){Start=attackStart,End=attackStart+length,Markers=new(){{"reveal",attackStart+.001},{"impact",attackStart+at},{"transition",attackStart+length-.001}}}},Keys=[new(){Time=0},new(){Time=length},new(){Time=attackStart},new(){Time=attackStart+length}]});
                if(face=="victory")mapping.Victory=clip;else if(face=="destroyed")mapping.Destroyed=clip;else if(heads)mapping.Heads=clip;else mapping.Tails=clip;a["start_frame"]=start;a["end_frame"]=end;a["impact_frame"]=impact;
            }def.Coins.Add(mapping);}definitions.Skills.Add(def);
        }
        foreach(var sk in doc["skills"]?.AsArray()??new JsonArray()){
            if(sk?["type"]?.GetValue<string>()!="passive")continue;
            string passiveId="card_passive_"+sk["id"]!.GetValue<string>();
            string key=$"{actor}/passive/{passiveId}";
            if(!visuals.TryGetValue(key,out var a)||a["frames"] is not JsonArray fs||fs.Count==0)continue;
            var usage=new AnimationUsagePlan(a,a["usage_timing"]);
            a["start_frame"]=usage.First;a["end_frame"]=usage.Last;a["impact_frame"]=usage.ImpactFrame;
            definitions.PassiveClips[$"{actor}:{passiveId}"]=(Math.Max(0.35,usage.Duration+usage.Pause),usage.Contact);
        }
        if(validate)definitions.Validate(catalog);
    }
    public static double Number(JsonNode? n,string key,double fallback)=>double.TryParse(n?[key]?.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var d)&&double.IsFinite(d)?d:fallback;
    private static int Int(JsonNode? n,string key,int fallback)=>(int)Number(n,key,fallback);
}
