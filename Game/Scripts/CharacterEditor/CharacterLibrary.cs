using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

public static class CharacterLibrary {
    public static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver() };
    public static string PathFor(string root, string id) {
        if (!Regex.IsMatch(id, "^[a-z][a-z0-9_-]{0,63}$")) throw new ArgumentException("ID deve usar letras minúsculas, números, _ ou - e começar por letra.");
        return System.IO.Path.Combine(root, id + ".json");
    }
    public static JsonObject Read(string root, string id) => JsonNode.Parse(File.ReadAllText(PathFor(root,id)))?.AsObject() ?? throw new InvalidDataException("JSON inválido");
    public static List<string> Validate(JsonObject data, string gameRoot) {
        var errors = new List<string>();
        string projectPrefix=System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(gameRoot))+System.IO.Path.DirectorySeparatorChar;
        string Text(JsonNode? node) { try { return node?.GetValue<string>() ?? ""; } catch { return ""; } }
        int Integer(JsonNode? node, int fallback=0) { try { return node?.GetValue<int>() ?? fallback; } catch { return fallback; } }
        if (Integer(data["version"]) != 1) errors.Add("Versão deve ser 1.");
        try { PathFor(gameRoot,Text(data["id"])); } catch { errors.Add("ID inválido."); }
        if (string.IsNullOrWhiteSpace(Text(data["name"]))) errors.Add("Nome obrigatório.");
        if(data["presentation"] is not null){try{Threadbound.Presentation.CharacterShadowSettings.Read(data).Validate();}catch(Exception){errors.Add("Configuração de sombra/apresentação inválida.");}}
        if(data["presentation"]?["body"] is not null){try{Threadbound.Presentation.CharacterBodySettings.Read(data).Validate();}catch(Exception){errors.Add("Configuração de corpo/pés/enquadramento inválida.");}}
        if(data["presentation"]?["theme_color"] is not null){try{Threadbound.Presentation.CharacterThemeColor.Validate(data);}catch(Exception){errors.Add("Cor base (tema FX) inválida.");}}
        if(data["presentation"]?["cut_in"] is not null){try{Threadbound.Presentation.CharacterCutInSettings.Validate(data);}catch(Exception){errors.Add("Configuração de Cut-in inválida.");}}
        if (data["portrait"] is not null && !string.IsNullOrWhiteSpace(Text(data["portrait"]))) {
            string portrait=Text(data["portrait"]);
            string relative=portrait.StartsWith("res://",StringComparison.Ordinal)?portrait[6..]:"";
            try {
                string full=System.IO.Path.GetFullPath(System.IO.Path.Combine(gameRoot,relative));
                if(relative.Length==0 || !full.StartsWith(projectPrefix,StringComparison.OrdinalIgnoreCase) || !File.Exists(full))errors.Add("Retrato ausente ou fora do projeto: "+portrait);
            } catch { errors.Add("Caminho de retrato inválido."); }
        }
        var ids = new HashSet<string>();
        if (data["animations"] is not JsonArray animations) { errors.Add("Lista animations obrigatória."); animations = new JsonArray(); }
        foreach (var node in animations) {
            if (node is not JsonObject a) { errors.Add("Animação inválida."); continue; }
            string id=Text(a["id"]); if (!Regex.IsMatch(id,"^[a-z][a-z0-9_-]{0,63}$") || !ids.Add(id)) errors.Add("ID de animação inválido ou duplicado: "+id);
            if (a["frames"] is not JsonArray frames || frames.Count==0) { errors.Add("Animação sem frames: "+id); continue; }
            foreach (var f in frames) {
                if (f is not JsonObject frame) { errors.Add("Frame inválido em "+id); continue; }
                string sprite=Text(frame["sprite"]); string relative=sprite.StartsWith("res://",StringComparison.Ordinal) ? sprite[6..] : "";
                string full=System.IO.Path.GetFullPath(System.IO.Path.Combine(gameRoot,relative));
                if (relative.Length==0 || !full.StartsWith(projectPrefix,StringComparison.OrdinalIgnoreCase) || !File.Exists(full)) errors.Add("Sprite ausente ou fora do projeto: "+sprite);
                if (Integer(frame["duration_ms"])<=0) errors.Add("Duração inválida em "+id);
                foreach(var ghost in frame["ghosts"]?.AsArray()??new JsonArray()){
                    string ghostSprite=Text(ghost?["sprite"]);string ghostRelative=ghostSprite.StartsWith("res://",StringComparison.Ordinal)?ghostSprite[6..]:"";
                    string ghostFull=System.IO.Path.GetFullPath(System.IO.Path.Combine(gameRoot,ghostRelative));
                    if(ghostRelative.Length==0||!ghostFull.StartsWith(projectPrefix,StringComparison.OrdinalIgnoreCase)||!File.Exists(ghostFull))errors.Add("Sprite de fantasma ausente ou fora do projeto: "+ghostSprite);
                }
            }
            if (Integer(a["impact_frame"],-1) >= frames.Count || Integer(a["impact_frame"],-1)<-1) errors.Add("Impacto fora da animação: "+id);
        }
        if (!ids.Contains(Text(data["idle_animation"]))) errors.Add("Animação idle ausente.");
        if(data["animation_roles"] is JsonObject assigned)
            foreach(var role in assigned)if(!ids.Contains(Text(role.Value)))errors.Add("Função sem animação: "+role.Key);
        if(data["duel_visuals"] is JsonObject roles){
            foreach(var role in roles)if(!ids.Contains(Text(role.Value)))errors.Add("Ação do duelo sem animação: "+role.Key);
            string actor=Text(data["duel_actor"]);
            if(actor is not ("player" or "enemy"))errors.Add("Ator do duelo inválido.");
            else if(Text(roles[actor+"_idle"])!=Text(data["idle_animation"]))errors.Add("O Idle do editor precisa ser o mesmo Idle usado pelo duelo.");
        }
        var skillIds=new HashSet<string>();
        if (data["skills"] is not JsonArray skills) { errors.Add("Lista skills obrigatória."); skills=new JsonArray(); }
        foreach (var node in skills) {
            if (node is not JsonObject s) { errors.Add("Skill inválida."); continue; }
            string id=Text(s["id"]); if (!Regex.IsMatch(id,"^[a-z][a-z0-9_-]{0,63}$") || !skillIds.Add(id)) errors.Add("ID de skill inválido ou duplicado: "+id);
            if (s["coins"] is not JsonArray coins || coins.Count==0) { errors.Add("Skill sem moedas: "+id); continue; }
            foreach(var coin in coins) foreach(var side in new[]{"heads","tails","victory","destroyed"}.Where(side=>side is "heads" or "tails"||coin?[side] is not null)) {
                if (!ids.Contains(Text(coin?[side]))) errors.Add($"{id}: animação {side} ausente.");
                if(coin?[side+"_timing"] is JsonObject timing){
                    double Number(string key,double fallback)=>double.TryParse(timing[key]?.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)?value:fallback;
                    bool Range(string key,double min,double max,double fallback){double v=Number(key,fallback);return double.IsFinite(v)&&v>=min&&v<=max;}
                    if(!Range("speed",.05,10,1)||!Range("duration_seconds",0,120,0)||!Range("pause_seconds",0,3,0)||!Range("offset_x",-500,500,0)||!Range("offset_y",-500,500,0)||!Range("scale",.05,5,1)||!Range("impact_seconds",0,120,0))errors.Add($"{id}: timing {side} fora do domínio.");
                    var anim=animations.OfType<JsonObject>().FirstOrDefault(a=>Text(a["id"])==Text(coin[side]));int count=anim?["frames"]?.AsArray().Count??0;int first=(int)Number("start_frame",0),last=(int)Number("end_frame",count-1),mark=(int)Number("impact_frame",-1);
                    if(first<0||last<first||last>=count||mark< -1||mark>=count||mark>=0&&(mark<first||mark>last))errors.Add($"{id}: intervalo/impacto {side} inválido.");
                }
            }
        }
        if(data["combat_v2"] is not null||skills.Any(s=>s?["heads_modifier"] is not null||s?["type"]?.GetValue<string>()=="passive")||data["passives"]?.AsArray().Any(p=>p?["rules"] is not null)==true)errors.AddRange(CharacterCombatV2.Validate(data));
        errors.AddRange(Threadbound.Presentation.CharacterAnimationProfile.Validate(data));
        return errors;
    }
    public static void Save(string root, string gameRoot, JsonObject data, bool overwrite=true) {
        var errors=Validate(data,gameRoot); if(errors.Count>0) throw new InvalidDataException(string.Join("\n",errors));
        SaveDraft(root,data,overwrite);
    }
    public static void SaveDraft(string root, JsonObject data, bool overwrite=true) {
        string path=PathFor(root,data["id"]!.GetValue<string>()); Directory.CreateDirectory(root);
        if (!overwrite && File.Exists(path)) throw new IOException("Personagem já existe.");
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try { File.WriteAllText(temp,data.ToJsonString(Pretty)); File.Move(temp,path,overwrite); } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    public static JsonObject Demo(string id="novo_personagem") {
        JsonObject Anim(string name,int impact=-1) => new() { ["id"]=name,["frames"]=new JsonArray(),["impact_frame"]=impact,["speed"]=1.0 };
        var animations=new JsonArray(Anim("idle")); var coins=new JsonArray();
        for(int i=1;i<=3;i++) { string h="coin"+i+"_heads", t="coin"+i+"_tails"; animations.Add(Anim(h,0)); animations.Add(Anim(t,0)); coins.Add(new JsonObject{["heads"]=h,["tails"]=t,["power"]=2}); }
        return new JsonObject { ["version"]=1,["id"]=id,["name"]="Novo personagem",["description"]="",["lore"]="",["stats"]=new JsonObject{["hp"]=120,["speed"]=4},["idle_animation"]="idle",["animations"]=animations,["passives"]=new JsonArray(),["skills"]=new JsonArray(new JsonObject{["id"]="nova_skill",["name"]="Nova skill",["description"]="",["type"]="attack",["base_power"]=4,["coins"]=coins}) };
    }
}
