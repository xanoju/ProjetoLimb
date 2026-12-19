using System.Text.Json;
using System.Text.RegularExpressions;
using Threadbound.Presentation;

public static class CombatCinemaStore {
    public static string Root(string game)=>Path.Combine(game,"CombatPresentation");
    private static string Id(string id){if(!Regex.IsMatch(id,"^[a-zA-Z0-9_-]{1,80}$"))throw new InvalidDataException("Use letras, números, _ ou - no ID do mapa/encontro.");return id;}
    public static string EncounterPath(string game,string map="demo-arena",string encounter="duel")=>Path.Combine(Root(game),"Encounters",Id(map)+"--"+Id(encounter)+".json");
    public static CombatCinemaProfile Load(string file){var p=JsonSerializer.Deserialize<CombatCinemaProfile>(File.ReadAllText(file),CombatCinemaProfile.Json)??throw new InvalidDataException("Configuração vazia.");p.Validate();return p;}
    public static void Save(string file,CombatCinemaProfile profile){profile.Validate();Directory.CreateDirectory(Path.GetDirectoryName(file)!);if(File.Exists(file)){string history=Path.Combine(Path.GetDirectoryName(file)!,".history");Directory.CreateDirectory(history);File.Copy(file,Path.Combine(history,Path.GetFileNameWithoutExtension(file)+"-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+".json"),false);}string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllText(temp,JsonSerializer.Serialize(profile,CombatCinemaProfile.Json));File.Move(temp,file,true);}
    public static CombatCinemaProfile Preset(string name){var p=new CombatCinemaProfile{Enabled=true};switch(name){case "Clash normal":p.ClashZoom=1;p.Frame=false;p.Vignette=0;break;case "Ataque rápido":p.DashSpeed=7000;p.ClashZoom=1.08f;p.ReturnSeconds=.2f;p.SpeedLines=.35f;break;case "Ataque pesado":p.ClashZoom=1.28f;p.Flash=.3f;break;case "Ataque especial":p.ClashZoom=1.4f;p.FrameOpacity=1;p.Vignette=.55f;p.SpeedLines=.4f;break;}return p;}
}
