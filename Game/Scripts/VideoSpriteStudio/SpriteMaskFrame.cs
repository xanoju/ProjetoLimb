using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

/// <summary>Shared by the legacy panel and the integrated editor; no inference here.</summary>
public static class SpriteMaskFrame {
    private static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    public static SpriteMaskParameters Parameters(JsonObject entry)=>entry["refinement"]?.Deserialize<SpriteMaskParameters>(Json)??new();
    public static Dictionary<int,byte> Corrections(JsonObject entry)=>entry["local_corrections"] is JsonObject c?c.ToDictionary(k=>int.Parse(k.Key),k=>k.Value!.GetValue<byte>()):new();
    public static (byte[] Rgba,byte[] Mask,int W,int H) Pixels(JsonObject entry){
        string source=entry["source"]!.ToString(),maskPath=entry["mask_original"]!.ToString();
        if(!File.Exists(source)||!File.Exists(maskPath))throw new FileNotFoundException("Frame ou máscara original ausente. Processe novamente para recuperar o cache.");
        using var image=Image.LoadFromFile(source);image.Convert(Image.Format.Rgba8);
        using var mask=Image.LoadFromFile(maskPath);mask.Convert(Image.Format.L8);
        if(image.GetWidth()!=mask.GetWidth()||image.GetHeight()!=mask.GetHeight())throw new InvalidDataException("Dimensões da máscara original divergentes.");
        return(image.GetData(),mask.GetData(),image.GetWidth(),image.GetHeight());
    }
    public static Task<SpriteMaskPixels> RenderAsync(JsonObject entry,CancellationToken token){
        var data=Pixels(entry);var parameters=Parameters(entry);var corrections=Corrections(entry);
        return Task.Run(()=>SpriteMaskRefinement.Apply(data.W,data.H,data.Rgba,data.Mask,parameters,corrections,token),token);
    }
}
