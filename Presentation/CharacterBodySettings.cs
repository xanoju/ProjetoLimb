using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

public sealed record CharacterBodySettings(float Scale=1,float VisualHeight=300,float ReferenceHeight=300,float OffsetX=0,float OffsetY=0,float FootX=0,float FootY=0,bool AutomaticFrame=true,float FrameLeft=-240,float FrameTop=-340,float FrameWidth=480,float FrameHeight=380){
    public float Factor=>Scale*VisualHeight/ReferenceHeight;
    public static CharacterBodySettings Read(JsonNode? doc){var body=doc?["presentation"]?["body"];var frame=body?["framing"];
        float N(JsonNode? n,string key,float fallback){if(n?[key] is null)return fallback;if(!float.TryParse(n[key]!.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float v)||!float.IsFinite(v))throw new InvalidDataException("Valor corporal inválido: "+key);return v;}
        return new(N(body,"scale",1),N(body,"visual_height",300),N(body,"reference_height",300),N(body,"offset_x",0),N(body,"offset_y",0),N(body,"foot_x",0),N(body,"foot_y",0),frame?["automatic"]?.GetValue<bool>()??true,N(frame,"left",-240),N(frame,"top",-340),N(frame,"width",480),N(frame,"height",380));
    }
    public void Validate(){if(!(Scale is >=.25f and <=3&&VisualHeight is >=60 and <=800&&ReferenceHeight is >=30 and <=1000&&Math.Abs(OffsetX)<=500&&Math.Abs(OffsetY)<=500&&Math.Abs(FootX)<=500&&Math.Abs(FootY)<=500&&Math.Abs(FrameLeft)<=4000&&Math.Abs(FrameTop)<=4000&&FrameWidth is >=50 and <=8000&&FrameHeight is >=50 and <=8000))throw new InvalidDataException("Escala, pés ou enquadramento corporal inválidos.");}
}
