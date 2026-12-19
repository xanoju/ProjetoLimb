using System.Text.Json;
using System.Reflection;

namespace Threadbound.Core;

/// <summary>Validates the JSON Schema subset emitted by this catalog, without external dependencies.</summary>
public static class DataSchema {
    private static readonly Dictionary<Type,string[]> Required=new(){[typeof(SkillDef)]=["Id","Name","BasePower","Coins"],[typeof(CoinDef)]=["Power"],[typeof(UnitDef)]=["Id","Name","MaxHp","Skills"],[typeof(EncounterDef)]=["Id","Name","Waves"],[typeof(DungeonNode)]=["Id","Name","Kind","Next"]};
    public static object Contract(Type t){
        if(t.IsEnum)return new Dictionary<string,object>{{"type","string"},{"enum",Enum.GetNames(t)}};
        if(t==typeof(string))return new Dictionary<string,object>{{"type","string"}};
        if(t==typeof(bool))return new Dictionary<string,object>{{"type","boolean"}};
        if(t==typeof(int)||t==typeof(uint))return new Dictionary<string,object>{{"type","integer"}};
        if(t==typeof(double))return new Dictionary<string,object>{{"type","number"}};
        if(t.IsGenericType&&t.GetGenericTypeDefinition()==typeof(List<>))return new Dictionary<string,object>{{"type","array"},{"items",Contract(t.GetGenericArguments()[0])}};
        if(t.IsGenericType&&t.GetGenericTypeDefinition()==typeof(Dictionary<,>))return new Dictionary<string,object>{{"type","object"},{"additionalProperties",Contract(t.GetGenericArguments()[1])}};
        var properties=t.GetProperties().Where(p=>p.CanWrite).ToDictionary(p=>p.Name,p=>Contract(p.PropertyType));
        return new Dictionary<string,object>{{"type","object"},{"properties",properties},{"required",Required.GetValueOrDefault(t)??[]},{"additionalProperties",false}};
    }
    public static void Validate<T>(JsonElement value){using var schema=JsonDocument.Parse(JsonSerializer.Serialize(Contract(typeof(T))));ValidateNode(value,schema.RootElement,"$");}
    private static void ValidateNode(JsonElement value,JsonElement schema,string path){
        string type=schema.GetProperty("type").GetString()!;bool valid=type switch{"string"=>value.ValueKind==JsonValueKind.String,"integer"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out _),"number"=>value.ValueKind==JsonValueKind.Number&&double.IsFinite(value.GetDouble()),"boolean"=>value.ValueKind is JsonValueKind.True or JsonValueKind.False,"array"=>value.ValueKind==JsonValueKind.Array,"object"=>value.ValueKind==JsonValueKind.Object,_=>false};
        if(!valid)throw new InvalidDataException(path+": esperado "+type);
        if(schema.TryGetProperty("enum",out var choices)&&!choices.EnumerateArray().Any(x=>x.GetString()==value.GetString()))throw new InvalidDataException(path+": enum inválido");
        if(type=="array"){int i=0;foreach(var item in value.EnumerateArray())ValidateNode(item,schema.GetProperty("items"),path+"["+i+++"]");}
        if(type=="object"){
            if(schema.TryGetProperty("required",out var req))foreach(var key in req.EnumerateArray())if(!value.TryGetProperty(key.GetString()!,out _))throw new InvalidDataException(path+": campo obrigatório "+key.GetString());
            foreach(var property in value.EnumerateObject()){
                if(schema.TryGetProperty("properties",out var props)&&props.TryGetProperty(property.Name,out var ps))ValidateNode(property.Value,ps,path+"."+property.Name);
                else if(schema.TryGetProperty("additionalProperties",out var extra)){if(extra.ValueKind==JsonValueKind.False)throw new InvalidDataException(path+": campo desconhecido "+property.Name);if(extra.ValueKind==JsonValueKind.Object)ValidateNode(property.Value,extra,path+"."+property.Name);}
            }
        }
    }
    public static void WriteCatalog(string directory){Directory.CreateDirectory(directory);foreach(var t in new[]{typeof(SkillDef),typeof(UnitDef),typeof(EncounterDef),typeof(DungeonNode)}){var contract=(Dictionary<string,object>)Contract(typeof(List<>).MakeGenericType(t));contract["$schema"]="https://json-schema.org/draft/2020-12/schema";File.WriteAllText(Path.Combine(directory,t.Name+".schema.json"),JsonSerializer.Serialize(contract,Json.Options));}}
}
