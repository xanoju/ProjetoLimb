using System.Text.Json;
using System.Text.Json.Serialization;

namespace Threadbound.Presentation;

// UI state only. This file never contains character definitions or combat state.
public sealed class CharacterWorkspacePreference {
    public double PreviewFraction {get;set;}=.5;
    public double TimelineZoom {get;set;}=1;
    public double PreviewZoom {get;set;}=1;
    public double PreviewRate {get;set;}=1;
    public bool Mirror {get;set;}
    public int TimelineX {get;set;}
    public int TimelineY {get;set;}
    public int DetailsY {get;set;}
    public int InspectorY {get;set;}
    public string SkillId {get;set;}="";
    public string Action {get;set;}="coin";
    public string Face {get;set;}="heads";
    public int Coin {get;set;}=1;
    public int Frame {get;set;}
    public string FrameId {get;set;}="";
    public int Sequence {get;set;}
    public double FrameOffsetMs {get;set;}
    [JsonExtensionData] public Dictionary<string,JsonElement>? Extra {get;set;}
    public CharacterWorkspacePreference Normalized(){
        var value=(CharacterWorkspacePreference)MemberwiseClone();
        static double Bound(double n,double min,double max,double fallback)=>double.IsFinite(n)?Math.Clamp(n,min,max):fallback;
        value.PreviewFraction=Bound(PreviewFraction,.3,.8,.5);value.TimelineZoom=Bound(TimelineZoom,.05,10,1);value.PreviewZoom=Bound(PreviewZoom,.25,4,1);value.PreviewRate=Bound(PreviewRate,.25,2,1);
        value.TimelineX=Math.Max(0,TimelineX);value.TimelineY=Math.Max(0,TimelineY);value.DetailsY=Math.Max(0,DetailsY);value.InspectorY=Math.Max(0,InspectorY);
        value.SkillId=SkillId??"";value.FrameId=FrameId??"";value.Coin=Math.Max(1,Coin);value.Frame=Math.Max(0,Frame);value.Sequence=Math.Max(0,Sequence);value.FrameOffsetMs=Bound(FrameOffsetMs,0,120000,0);
        value.Action=Action is "idle" or "dash" or "coin" or "combo" or "hit" or "recovery"?Action:"coin";
        value.Face=Face is "heads" or "tails" or "victory" or "destroyed"?Face:"heads";
        if(value.Action=="combo"&&value.Face is not("heads" or "tails"))value.Face="heads";
        return value;
    }
}

public static class CharacterWorkspacePreferences {
    private static readonly object Gate=new();
    private static readonly JsonSerializerOptions Json=new(){WriteIndented=true,PropertyNameCaseInsensitive=true};
    private sealed class Document {
        public int Version {get;set;}=2;
        public double PreviewFraction {get;set;}=.5;
        public Dictionary<string,CharacterWorkspacePreference> Characters {get;set;}=[];
        [JsonExtensionData] public Dictionary<string,JsonElement>? Extra {get;set;}
    }
    private static Document Read(string path){
        if(!File.Exists(path))return new();
        var document=JsonSerializer.Deserialize<Document>(File.ReadAllText(path),Json)??throw new InvalidDataException("Preferências de layout vazias.");
        if(document.Version is not(1 or 2))throw new InvalidDataException("Versão de preferências não suportada; arquivo preservado.");
        document.Characters??=[];return document;
    }
    public static CharacterWorkspacePreference Load(string path,string character){
        lock(Gate){var document=Read(path);return (document.Characters.GetValueOrDefault(character)??new(){PreviewFraction=document.PreviewFraction}).Normalized();}
    }
    public static void Save(string path,string character,CharacterWorkspacePreference preference){
        if(string.IsNullOrWhiteSpace(character))throw new ArgumentException("Ficha ausente.");
        lock(Gate){
            var document=Read(path);bool migrate=document.Version==1;document.Version=2;document.Characters[character]=preference.Normalized();
            string contents=JsonSerializer.Serialize(document,Json);if(File.Exists(path)&&File.ReadAllText(path)==contents)return;
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            if(migrate)File.Copy(path,path+".before-v2-"+Guid.NewGuid().ToString("N")+".json",false);
            string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{File.WriteAllText(temporary,contents);File.Move(temporary,path,true);}
            finally{if(File.Exists(temporary))File.Delete(temporary);}
        }
    }
}
