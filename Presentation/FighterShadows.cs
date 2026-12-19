using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

public sealed class CombatShadowSettings {
    public bool Enabled {get;set;}=true;
    public float Opacity {get;set;}=.32f;
    public float Scale {get;set;}=1;
    public float OffsetY {get;set;}=0;
    public void Validate(){if(!(Opacity is >=0 and <=1&&Scale is >=.1f and <=4&&OffsetY is >=-200 and <=200))throw new InvalidDataException("Sombra padrão inválida.");}
}
public sealed record CharacterShadowSettings(bool Enabled=true,float BodyHeight=300,float Width=0,float Height=0,float? Opacity=null,float OffsetX=0,float OffsetY=0){
    public static CharacterShadowSettings Read(JsonNode? document){
        var p=document?["presentation"];var s=p?["shadow"];
        float Number(JsonNode? node,string key,float fallback){if(node?[key] is null)return fallback;if(!float.TryParse(node[key]!.ToString(),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out float value)||!float.IsFinite(value))throw new InvalidDataException("Valor inválido na sombra: "+key);return value;}
        return new(s?["enabled"]?.GetValue<bool>()??true,Number(p,"body_height",300),Number(s,"width",0),Number(s,"height",0),s?["opacity"] is null?null:Number(s,"opacity",.32f),Number(s,"offset_x",0),Number(s,"offset_y",0));
    }
    public void Validate(){if(!(BodyHeight is >=30 and <=1000&&Width is >=0 and <=1500&&Height is >=0 and <=500&&(Opacity is null||Opacity is >=0 and <=1)&&OffsetX is >=-500 and <=500&&OffsetY is >=-500 and <=500))throw new InvalidDataException("Dimensões/opacidade da sombra inválidas.");}
}
public sealed record FighterShadow(bool Visible,float X,float GroundY,float Width,float Height,float Opacity);
public static class FighterShadowLayout {
    public static FighterShadow Place(float rootX,float groundY,float bodyScale,CharacterShadowSettings character,CombatShadowSettings defaults){
        character.Validate();defaults.Validate();float scale=Math.Max(.01f,bodyScale)*defaults.Scale;
        return new(defaults.Enabled&&character.Enabled,rootX+character.OffsetX*bodyScale,groundY+character.OffsetY*bodyScale+defaults.OffsetY,(character.Width>0?character.Width:character.BodyHeight*.42f)*scale,(character.Height>0?character.Height:character.BodyHeight*.075f)*scale,character.Opacity??defaults.Opacity);
    }
}
