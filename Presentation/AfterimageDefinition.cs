using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

// The Video to Sprite Studio layer schema, also consumed by character clips.
public readonly record struct AfterimagePlacement(double X,double Y,double ScaleX,double ScaleY);
public static class AfterimageDefinition {
    private static double N(JsonNode? n,string k,double fallback)=>AnimationUsagePlan.Number(n,k,fallback);
    public static JsonObject Create(string sprite,int sourceSlot,int width,int height,double originX,double originY,JsonNode? transform=null)=>new(){
        ["id"]=Guid.NewGuid().ToString("N"),["source_slot"]=sourceSlot,["sprite"]=sprite,["source_transform"]=transform?.DeepClone()??new JsonObject(),["source_size"]=new JsonArray(width,height),["source_origin"]=new JsonArray(originX,originY),["opacity"]=.35,["x"]=0,["y"]=0,["sx"]=1,["sy"]=1,["tint"]="#ffffff",["order"]=-1};
    public static AfterimagePlacement Resolve(JsonNode g,double width,double height,double anchorX,double anchorY){
        double ReadArray(JsonNode? n,int index,double fallback)=>n is JsonArray a&&a.Count>index&&double.TryParse(a[index]?.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var value)?value:fallback;
        double sx=N(g,"sx",1),sy=N(g,"sy",1),cx=sx*N(g["source_transform"],"sx",1),cy=sy*N(g["source_transform"],"sy",1);
        double x=N(g,"x",0)+N(g["source_transform"],"x",0)*sx*width/Math.Max(1,ReadArray(g["source_size"],0,width));
        double y=N(g,"y",0)+N(g["source_transform"],"y",0)*sy*height/Math.Max(1,ReadArray(g["source_size"],1,height));
        return new(x+cx*(anchorX-ReadArray(g["source_origin"],0,anchorX/width)*width),y+cy*(anchorY-ReadArray(g["source_origin"],1,anchorY/height)*height),cx,cy);
    }
    public static IEnumerable<string> Validate(JsonNode g){
        bool Range(string k,double min,double max,double fallback){double x=N(g,k,fallback);return double.IsFinite(x)&&x>=min&&x<=max;}
        if(!g["sprite"]?.ToString().StartsWith("res://",StringComparison.Ordinal)??true)yield return "Sprite de fantasma deve referenciar res://.";
        if(!Range("sx",.05,5,1)||!Range("sy",.05,5,1)||!Range("opacity",0,1,.35)||!Range("x",-8192,8192,0)||!Range("y",-8192,8192,0)||!Range("start_ms",0,120000,0)||!Range("duration_ms",1,120000,1))yield return "Transformação/tempo do fantasma inválido.";
        string tint=g["tint"]?.ToString().TrimStart('#')??"ffffff";if(tint.Length!=6||!tint.All(Uri.IsHexDigit))yield return "Cor de fantasma inválida.";
    }
}
