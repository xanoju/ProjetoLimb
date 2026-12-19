using System.Text.Json.Nodes;

// Shared, read-only adapter. Visual editor and duel read the SAME animations.
// Combat values are deliberately not imported into the mathematical Core.
public static class DuelVisualLibrary {
    public static Dictionary<string,JsonObject> Load(string gameRoot,string? libraryRoot=null){
        libraryRoot??=Path.Combine(gameRoot,"CharacterLibrary");
        var config=JsonNode.Parse(File.ReadAllText(Path.Combine(gameRoot,"Art/VideoDuel/library.json")))!;
        if(config["version"]?.GetValue<int>()!=1)throw new InvalidDataException("Versão de vínculo visual não suportada.");
        var result=new Dictionary<string,JsonObject>();
        foreach(string actor in new[]{"player","enemy"}){
            var doc=CharacterLibrary.Read(libraryRoot,config[actor]!.GetValue<string>());
            if(doc["duel_actor"]?.GetValue<string>()!=actor)throw new InvalidDataException("Ficha vinculada ao ator errado: "+actor);
            var errors=CharacterLibrary.Validate(doc,gameRoot);
            if(errors.Count>0)throw new InvalidDataException(string.Join("\n",errors));
            var animations=doc["animations"]!.AsArray().OfType<JsonObject>().ToDictionary(a=>a["id"]!.GetValue<string>());
            foreach(var role in doc["duel_visuals"]!.AsObject())result[role.Key]=animations[role.Value!.GetValue<string>()];
            foreach(var skill in doc["skills"]!.AsArray()){
                string id=skill!["id"]!.GetValue<string>();int index=0;
                foreach(var coin in skill["coins"]!.AsArray()){
                    index++;foreach(string face in new[]{"heads","tails"})result[CoinKey(actor,id,index,face=="heads")]=animations[coin![face]!.GetValue<string>()];
                }
            }
        }
        foreach(string key in new[]{"player_idle","player_dash","player_attack1","player_attack2","player_cast","player_defense","enemy_idle","enemy_dash","enemy_attack1","enemy_attack2","enemy_special","enemy_defense","angel_appear","angel_lance"})
            if(!result.ContainsKey(key))throw new InvalidDataException("Ação do duelo sem animação: "+key);
        return result;
    }
    public static string VictoryKey(string actor,string skill,int index)=>$"{actor}/{skill}/{index}/victory";
    public static string DestroyedKey(string actor,string skill,int index)=>$"{actor}/{skill}/{index}/destroyed";
    public static string CoinKey(string actor,string skill,int index,bool heads)=>$"{actor}/{skill}/{index}/{(heads?"heads":"tails")}";
}
