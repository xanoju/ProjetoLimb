using System.Buffers.Binary;
using System.Text.Json.Nodes;

/// <summary>The only manifest-to-character adapter, shared by the visual editor and CharacterTool.</summary>
public static class CharacterAnimationImport {
    public static JsonObject ReadValidated(string manifestPath,string gameRoot) {
        var m=JsonNode.Parse(File.ReadAllText(manifestPath))?.AsObject()??throw new InvalidDataException("Manifesto inválido.");
        if(m["version"]?.GetValue<int>()!=1||m["kind"]?.GetValue<string>()!="video-sprite-animation")throw new InvalidDataException("Formato de animação não suportado.");
        if(m["frames"] is not JsonArray frames||frames.Count==0)throw new InvalidDataException("Animação sem frames.");
        int w=m["sprite_size"]![0]!.GetValue<int>(),h=m["sprite_size"]![1]!.GetValue<int>();
        if(w<1||h<1||w>4096||h>4096)throw new InvalidDataException("Canvas inválido.");
        string prefix=Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot))+Path.DirectorySeparatorChar;
        foreach(var f in frames) {
            string sprite=f?["sprite"]?.GetValue<string>()??"";
            if(!sprite.StartsWith("res://",StringComparison.Ordinal))throw new InvalidDataException("Sprite precisa estar no projeto.");
            string full=Path.GetFullPath(Path.Combine(gameRoot,sprite[6..]));
            if(!full.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)||!File.Exists(full))throw new InvalidDataException("Sprite ausente ou fora do projeto.");
            using var stream=File.OpenRead(full);byte[] header=new byte[26];
            if(stream.Read(header)!=26||!header.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(16,4))!=w||BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(20,4))!=h||header[25]!=6)throw new InvalidDataException("Sprites devem ser PNG RGBA com canvas consistente.");
            if(f!["duration_ms"]!.GetValue<int>()<=0)throw new InvalidDataException("Duração inválida.");
            foreach(var v in f["root_motion"]?.AsArray()??new JsonArray())if(!double.IsFinite(v!.GetValue<double>()))throw new InvalidDataException("Trajetória inválida.");
        }
        int impact=m["impact_frame"]?.GetValue<int>()??-1;if(impact<-1||impact>=frames.Count)throw new InvalidDataException("Impacto fora dos frames.");
        if(m["origin"] is not JsonArray origin||origin.Count!=2||origin.Any(v=>!double.IsFinite(v!.GetValue<double>())||v.GetValue<double>()<0||v.GetValue<double>()>1))throw new InvalidDataException("Origem inválida.");
        return m;
    }
    public static void Apply(JsonObject character,string animationId,string manifestPath,string gameRoot) {
        var m=ReadValidated(manifestPath,gameRoot);
        var animation=character["animations"]!.AsArray().OfType<JsonObject>().SingleOrDefault(a=>a["id"]?.GetValue<string>()==animationId)??throw new InvalidDataException("Animação de destino não existe.");
        var frames=new JsonArray();
        foreach(var f in m["frames"]!.AsArray())frames.Add(new JsonObject{["sprite"]=f!["sprite"]!.DeepClone(),["duration_ms"]=f["duration_ms"]!.DeepClone(),["source_index"]=f["source_index"]!.DeepClone(),["root_motion"]=f["root_motion"]?.DeepClone()});
        animation["frames"]=frames;animation["speed"]=1.0;animation["impact_frame"]=m["impact_frame"]!.DeepClone();
        animation["origin"]=m["origin"]!.DeepClone();animation["sprite_size"]=m["sprite_size"]!.DeepClone();
        animation["motion_mode"]=m["mode"]!.DeepClone();animation["source"]=m["source"]!.DeepClone();
        string full=Path.GetFullPath(manifestPath),root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameRoot))+Path.DirectorySeparatorChar;
        animation["import_manifest"]=full.StartsWith(root,StringComparison.OrdinalIgnoreCase)?"res://"+Path.GetRelativePath(gameRoot,full).Replace('\\','/'):full;
        animation["recipe_sha256"]=m["recipe_sha256"]!.DeepClone();
        var warnings=new JsonArray();
        foreach(var skill in character["skills"]!.AsArray())foreach(var coin in skill!["coins"]!.AsArray())
            foreach(string variant in new[]{"heads","tails","victory","destroyed"}){
                if(coin?[variant]?.GetValue<string>()!=animationId||coin[variant+"_timing"] is not JsonObject timing)continue;
                int first=(int)Threadbound.Presentation.AnimationUsagePlan.Number(timing,"start_frame",0);
                int last=(int)Threadbound.Presentation.AnimationUsagePlan.Number(timing,"end_frame",frames.Count-1);
                int mark=(int)Threadbound.Presentation.AnimationUsagePlan.Number(timing,"impact_frame",-1);
                int nextFirst=Math.Clamp(first,0,frames.Count-1),nextLast=Math.Clamp(last,nextFirst,frames.Count-1);
                int nextMark=mark<0?-1:Math.Clamp(mark,nextFirst,nextLast);
                if(first==nextFirst&&last==nextLast&&mark==nextMark)continue;
                timing["start_frame"]=nextFirst;timing["end_frame"]=nextLast;timing["impact_frame"]=nextMark;
                warnings.Add($"{variant}: trecho/impacto ajustados ao novo pacote de {frames.Count} frames.");
            }
        animation["import_warnings"]=warnings;
        animation.Remove("duel_render_scale");animation["start_frame"]=0;
        // A prepared package replaces the frames of an existing Director-authored clip.
        // Its new frames need stable IDs too; keep all original playback/timing settings.
        if(Threadbound.Presentation.CharacterAnimationProfile.Authored(animation))
            Threadbound.Presentation.CharacterAnimationProfile.EnsureFrameIds(animation);
    }
    public static string CoinAnimation(JsonObject character,string skillId,int coin,string face) {
        if(face=="defeat")face="destroyed";
        if(face is not ("heads" or "tails" or "destroyed" or "victory"))throw new ArgumentException("Variante precisa ser heads, tails, victory ou defeat (destroyed).");
        var skill=character["skills"]!.AsArray().OfType<JsonObject>().Single(s=>s["id"]?.GetValue<string>()==skillId);
        var target=skill["coins"]!.AsArray()[coin]!;
        if(target[face] is null&&face is "victory" or "destroyed"){
            var animations=character["animations"]!.AsArray();var source=animations.Single(a=>a!["id"]!.GetValue<string>()==target["heads"]!.GetValue<string>())!.DeepClone().AsObject();string id="anim_"+face+"_"+Guid.NewGuid().ToString("N")[..12];source["id"]=id;animations.Add(source);target[face]=id;
        }
        return target[face]!.GetValue<string>();
    }
}
