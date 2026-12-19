using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Core.Duel;

// Public, shared adapter used by the visual editor, CLI validation and the real duel.
public static class CharacterCombatV2 {
    public static List<string> Warnings(JsonObject doc){var warnings=new List<string>();foreach(var skill in doc["skills"]?.AsArray()??new JsonArray()){if(skill?["type"]?.GetValue<string>()=="passive")continue;foreach(var item in (skill?["coins"]?.AsArray()??new JsonArray()).Select((c,i)=>(c,i))){if(item.c?["victory"] is null)warnings.Add($"{skill!["name"]} / moeda {item.i+1}: VITÓRIA ausente; ataque CARA usado como fallback.");}}return warnings;}
    public static string RuntimeId(JsonObject doc,JsonNode skill)=>skill["core_skill_id"]?.GetValue<string>()??("editor_"+doc["id"]!.GetValue<string>()+"_"+skill["id"]!.GetValue<string>());
    public static PassiveDefinition DefaultPassiveCardRules(string id="",string name="Nova passiva",string description=""){
        return new PassiveDefinition{
            Id=id,Name=name,Description=description,Enabled=true,
            Events=["COIN_HEADS"],Goal=4,Increment=1,
            Activation="Automatic",Repeatable=true,Consume=4,ConsumeOn="Activation",Reset="Never",Persistence="Battle",
            Actions=[new(){Operation="Shield",Target="Self",Amount=5,Duration="Turn"}]
        };
    }
    public static JsonObject EnsurePassiveRules(JsonObject skill){
        if(skill["passive_rules"] is JsonObject existing)return existing;
        var def=DefaultPassiveCardRules(skill["id"]?.GetValue<string>()??"",skill["name"]?.GetValue<string>()??"Nova passiva",skill["description"]?.GetValue<string>()??"");
        var node=JsonSerializer.SerializeToNode(def,DuelCatalog.Json)!.AsObject();
        skill["passive_rules"]=node;
        return node;
    }
    public static string ResolvePassiveCardIcon(JsonObject doc,JsonObject skill){
        if(doc["animations"] is not JsonArray anims)return "";
        var animMap=anims.OfType<JsonObject>().Where(a=>a["id"] is not null).ToDictionary(a=>a["id"]!.GetValue<string>());
        foreach(var coin in skill["coins"] as JsonArray??new JsonArray()){
            foreach(string face in new[]{"heads","tails","victory","destroyed"}){
                string? aid=coin?[face]?.GetValue<string>();
                if(string.IsNullOrWhiteSpace(aid)||!animMap.TryGetValue(aid,out var anim))continue;
                foreach(var frame in anim["frames"] as JsonArray??new JsonArray()){
                    string? sp=frame?["sprite"]?.GetValue<string>();
                    if(!string.IsNullOrWhiteSpace(sp))return sp;
                }
            }
        }
        return "";
    }
    private static void MapPassiveReferences(PassiveDefinition p,Dictionary<string,string> map){
        void MapCondition(PassiveCondition condition){if(condition.Field=="CardId"&&map.TryGetValue(condition.Value,out var mapped))condition.Value=mapped;foreach(var child in condition.All.Concat(condition.Any))MapCondition(child);}
        MapCondition(p.Condition);
        foreach(var a in p.Actions)if(map.TryGetValue(a.CardId,out var runtime))a.CardId=runtime;
    }
    public static PassiveDefinition CompilePassiveCard(JsonObject doc,JsonObject skill,Dictionary<string,string>? map=null){
        var rulesNode=skill["passive_rules"] as JsonObject;
        var p=rulesNode is not null
            ? JsonSerializer.Deserialize<PassiveDefinition>(rulesNode.ToJsonString(),DuelCatalog.Json)!
            : DefaultPassiveCardRules();
        string sid=skill["id"]!.GetValue<string>();
        p.Id="card_passive_"+sid;
        p.Name=skill["name"]?.GetValue<string>()??p.Name;
        string desc=skill["description"]?.GetValue<string>()??"";
        p.Description=desc.Length>0?desc:(p.Description.Length>0?p.Description:$"Carta passiva lateral · meta {p.Goal}");
        if(string.IsNullOrWhiteSpace(p.Icon))p.Icon=ResolvePassiveCardIcon(doc,skill);
        if(p.Actions.Count==0)p.Actions.Add(new(){Operation="Shield",Target="Self",Amount=5,Duration="Turn"});
        if(map is not null)MapPassiveReferences(p,map);
        return p;
    }
    public static DuelFighterDef Apply(DuelCatalog catalog,JsonObject doc,DuelFighterDef existing){
        var f=JsonSerializer.Deserialize<DuelFighterDef>(JsonSerializer.Serialize(existing,DuelCatalog.Json),DuelCatalog.Json)!;var skills=doc["skills"]!.AsArray();var map=skills.ToDictionary(s=>s!["id"]!.GetValue<string>(),s=>RuntimeId(doc,s!));string? legacySpecial=f.SpecialSkill;
        var passiveCardIds=skills.Where(s=>s?["type"]?.GetValue<string>()=="passive").Select(s=>s!["id"]!.GetValue<string>()).ToHashSet();
        f.Skills=[];f.Deck=[];f.Passives=[];f.SpecialSkill=null;f.Name=doc["name"]!.GetValue<string>();f.MaxHp=(int)Number(doc["stats"],"hp",f.MaxHp);f.Sanity=(int)Number(doc["stats"],"sanity",f.Sanity);f.DefenseLevel=(int)Number(doc["stats"],"defense_level",f.DefenseLevel);if(doc["stats"]?["stagger_thresholds"] is JsonArray limits)f.StaggerThresholds=limits.Select(x=>x!.GetValue<int>()).ToList();else f.StaggerThresholds=f.StaggerThresholds.Where(x=>x<f.MaxHp).ToList();
        foreach(var s in skills){
            if(s?["type"]?.GetValue<string>()=="passive")continue;
            string id=RuntimeId(doc,s!);var old=catalog.Skills.SingleOrDefault(x=>x.Id==id);var sk=old is null?new DuelSkill():JsonSerializer.Deserialize<DuelSkill>(JsonSerializer.Serialize(old,DuelCatalog.Json),DuelCatalog.Json)!;sk.Id=id;sk.Name=s!["name"]!.GetValue<string>();sk.Description=s["description"]?.GetValue<string>()??"";sk.Kind=s["type"]?.GetValue<string>() switch{"defense"=>"Guard","attack"=>"Attack",_=>throw new InvalidDataException("V2 suporta ataque, guarda e passiva lateral; esquiva/contra não definidos.")};sk.BasePower=(int)Number(s,"base_power",4);sk.CoinCount=s["coins"]!.AsArray().Count;sk.CoinPower=(int)Number(s["coins"]![0],"power",2);sk.HeadsModifier=(int)Number(s,"heads_modifier",sk.CoinPower);sk.TailsModifier=(int)Number(s,"tails_modifier",0);sk.Affinity=s["element"]?.GetValue<string>()??sk.Affinity;sk.Physical=s["physical"]?.GetValue<string>()??sk.Physical;sk.Retain=s["retain"]?.GetValue<bool>()??false;if(s["conditions"] is JsonArray conditions)sk.Conditions=conditions.Select(x=>x!.GetValue<string>()).ToList();
            if(s["effects"] is JsonArray effects)sk.Effects=JsonSerializer.Deserialize<List<DuelEffect>>(effects.ToJsonString(),DuelCatalog.Json)!;
            if(s["evolution"] is JsonObject evolution)sk.Evolution=evolution.ToDictionary(x=>x.Key,x=>x.Value?.ToString()??"");
            if(old is not null)catalog.Skills.Remove(old);catalog.Skills.Add(sk);f.Skills.Add(id);
        }
        foreach(var s in skills)if(s is JsonObject skObj&&skObj["type"]?.GetValue<string>()=="passive")f.Passives.Add(CompilePassiveCard(doc,skObj,map));
        foreach(var node in doc["passives"]?.AsArray()??new JsonArray())if(node?["rules"] is JsonObject rules){string? ruleId=rules["Id"]?.GetValue<string>();if(!string.IsNullOrEmpty(ruleId)&&f.Passives.Any(existingP=>existingP.Id==ruleId))continue;var p=JsonSerializer.Deserialize<PassiveDefinition>(rules.ToJsonString(),DuelCatalog.Json)!;p.Id=node["id"]!.GetValue<string>();p.Name=node["name"]!.GetValue<string>();p.Description=node["description"]?.GetValue<string>()??"";p.Enabled=node["enabled"]?.GetValue<bool>()??true;MapPassiveReferences(p,map);f.Passives.Add(p);}
        if(f.Passives.Count==0&&doc["combat_v2"]?["passives_configured"]?.GetValue<bool>()!=true&&legacySpecial is not null&&f.Skills.Contains(legacySpecial))f.Passives.Add(new(){Id="migrated-special",Name=catalog.Skill(legacySpecial).Name,Description="7 CARAS: carta guardada até você trazê-la para a mão. Migração editável no construtor de passivas.",Events=["COIN_HEADS"],Goal=7,Consume=7,ConsumeOn="CardPlayed",Repeatable=true,Actions=[new(){Operation="UnlockCard",CardId=legacySpecial,ExhaustAfterPlay=true}]});
        var rewardSkillIds=f.Passives.SelectMany(p=>p.Actions).Where(a=>a.Operation is "UnlockCard" or "StoreCard" or "AddCardToHand"&&!string.IsNullOrEmpty(a.CardId)).Select(a=>a.CardId).ToHashSet();
        if(doc["combat_v2"]?["deck"] is JsonArray deck){foreach(var c in deck){string id=c!["skill_id"]!.GetValue<string>();if(passiveCardIds.Contains(id))continue;if(!map.TryGetValue(id,out var runtime))throw new InvalidDataException("Carta do deck não existe: "+id);f.Deck.Add(new(){Id=c["id"]!.GetValue<string>(),SkillId=runtime});}
            foreach(var s in skills){if(s?["type"]?.GetValue<string>()=="passive"||s?["special"]?.GetValue<bool>()==true)continue;string runtime=RuntimeId(doc,s!);if(runtime==legacySpecial||rewardSkillIds.Contains(runtime)||f.Deck.Any(d=>d.SkillId==runtime))continue;f.Deck.Add(new(){Id="auto-"+s!["id"]!.GetValue<string>(),SkillId=runtime});}}
        else f.Deck=skills.Where(s=>s!["type"]?.GetValue<string>()!="passive"&&s!["special"]?.GetValue<bool>()!=true&&RuntimeId(doc,s!)!=legacySpecial&&!rewardSkillIds.Contains(RuntimeId(doc,s!))).Select((s,i)=>new DeckCardDefinition{Id="card-"+(i+1),SkillId=RuntimeId(doc,s!)}).ToList();
        if(f.Deck.Count==0)throw new InvalidDataException("Adicione pelo menos uma carta ao deck normal.");
        return f;
    }
    public static List<string> Validate(JsonObject doc){try{var c=new DuelCatalog{Policy="threadbound-v2",Player=new(){MaxHp=120,Skills=["x"]},Enemy=new(){MaxHp=120,Skills=["x"]}};c.Player=Apply(c,doc,c.Player);c.Enemy=c.Player;c.Validate();return [];}catch(Exception ex){return ["Combate V2: "+ex.Message];}}
    public static double Number(JsonNode? n,string key,double fallback)=>double.TryParse(n?[key]?.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var v)&&double.IsFinite(v)?v:fallback;
    public static void PrepareFallbacks(JsonObject doc,string gameRoot){
        var animations=doc["animations"]!.AsArray();var idle=animations.FirstOrDefault(a=>a?["id"]?.GetValue<string>()==doc["idle_animation"]?.GetValue<string>())?.AsObject();bool Exists(JsonNode? f){string? path=f?["sprite"]?.GetValue<string>();return path?.StartsWith("res://")==true&&File.Exists(Path.Combine(gameRoot,path[6..]));}
        var frame=idle?["frames"]?.AsArray().FirstOrDefault(Exists)?.DeepClone()??new JsonObject{["sprite"]="res://Art/Direction/knight-sheet/ready.png",["duration_ms"]=120};
        var warnings=new JsonArray();foreach(var a in animations){var fs=a?["frames"] as JsonArray;if(fs is null)continue;for(int i=0;i<fs.Count;i++)if(!Exists(fs[i])){warnings.Add("Sprite ausente substituído em memória: "+a!["id"]);fs[i]=frame.DeepClone();}if(fs.Count==0){fs.Add(frame.DeepClone());a!["impact_frame"]=0;}}
        string fallback="v2_safe_fallback";if(!animations.Any(a=>a?["id"]?.GetValue<string>()==fallback))animations.Add(new JsonObject{["id"]=fallback,["frames"]=new JsonArray(frame.DeepClone()),["impact_frame"]=0,["speed"]=1});
        foreach(var s in doc["skills"]!.AsArray())foreach(var coin in s!["coins"]!.AsArray())foreach(string side in new[]{"heads","tails","destroyed"})if(!animations.Any(a=>a?["id"]?.GetValue<string>()==coin?[side]?.GetValue<string>())){warnings.Add(side+": fallback seguro usado em memória.");string role=side=="destroyed"?"defense":side=="tails"?"attack2":"attack1";
                string? configured=doc["animation_roles"]?[role]?.GetValue<string>()??doc["duel_visuals"]?[(doc["duel_actor"]?.GetValue<string>()??"player")+"_"+role]?.GetValue<string>();
                coin![side]=animations.Any(a=>a?["id"]?.GetValue<string>()==configured)?configured:fallback;coin.AsObject().Remove(side+"_timing");}
        foreach(var s in doc["skills"]!.AsArray())foreach(var coin in s!["coins"]!.AsArray())if(!animations.Any(a=>a?["id"]?.GetValue<string>()==coin?["victory"]?.GetValue<string>())){coin!["victory"]=coin["heads"]!.DeepClone();coin["victory_timing"]=coin["heads_timing"]?.DeepClone();warnings.Add("VITÓRIA ausente: ataque CARA como fallback em memória.");}
        doc["runtime_warnings"]=warnings;
    }
}
