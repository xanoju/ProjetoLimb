using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Core;
using Threadbound.Core.Duel;

public sealed class DuelExpeditionBattle {
    public required DuelCheckpoint Core {get;set;}
    public required JsonObject Player {get;set;}
    public required JsonObject Enemy {get;set;}
    public required Threadbound.Presentation.CombatCinemaProfile Profile {get;set;}
}
public sealed class DuelExpeditionState {
    public int Version {get;set;}=1;
    public string Player {get;set;}="";
    public string CurrentNode {get;set;}="gate";
    public Dictionary<string,string> Opponents {get;set;}=[];
    public Dictionary<string,Threadbound.Presentation.CombatCinemaProfile> Profiles {get;set;}=[];
    public List<string> Visited {get;set;}=[];
    public int Hp {get;set;}
    public int Sanity {get;set;}
    public int BattlesWon {get;set;}
    public bool Completed {get;set;}
    public bool Defeated {get;set;}
    public uint Seed {get;set;}=2048;
    public Dictionary<string,PassiveSavedState> Passives {get;set;}=[];
    public DuelExpeditionBattle? Battle {get;set;}
}
public static class DuelExpeditionStore {
    private sealed record Envelope(int Version,string Payload,string Sha256);
    public static void Save(string path,DuelExpeditionState state){
        string payload=JsonSerializer.Serialize(state,DuelCatalog.Json);
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if(File.Exists(path))File.Copy(path,path+"."+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff")+".bak",false);
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            File.WriteAllText(temp,JsonSerializer.Serialize(new Envelope(1,payload,hash),DuelCatalog.Json));
            File.Move(temp,path,true);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static DuelExpeditionState Load(string path,Database db){
        var e=JsonSerializer.Deserialize<Envelope>(File.ReadAllText(path),DuelCatalog.Json)??throw new InvalidDataException("Save V2 vazio.");
        if(e.Version!=1||Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(e.Payload)))!=e.Sha256)
            throw new InvalidDataException("Save V2 corrompido.");
        var state=JsonSerializer.Deserialize<DuelExpeditionState>(e.Payload,DuelCatalog.Json)??throw new InvalidDataException("Payload V2 vazio.");
        if(state.Version!=1||string.IsNullOrWhiteSpace(state.Player)||state.Hp<0||state.Sanity is <-45 or >45||state.BattlesWon<0||state.Visited.Distinct().Count()!=state.Visited.Count||
            !db.Nodes.Any(n=>n.Id==state.CurrentNode)||state.Visited.Any(id=>!db.Nodes.Any(n=>n.Id==id))||
            state.Opponents.Any(p=>string.IsNullOrWhiteSpace(p.Value)||!db.Nodes.Any(n=>n.Id==p.Key&&n.Kind=="Battle")))
            throw new InvalidDataException("Estado de expedição V2 inválido.");
        if(db.Nodes.Where(n=>n.Kind=="Battle").Any(n=>!state.Opponents.ContainsKey(n.Id))||
            state.BattlesWon!=state.Visited.Count(id=>db.Nodes.Single(n=>n.Id==id).Kind=="Battle")||
            state.Profiles.Keys.Any(id=>!db.Nodes.Any(n=>n.Id==id&&n.Kind=="Battle"))||
            state.Completed&&(!state.Visited.Contains(state.CurrentNode)||db.Nodes.Single(n=>n.Id==state.CurrentNode).Kind!="End")||
            state.Defeated&&state.Hp!=0)
            throw new InvalidDataException("Progressão de expedição V2 inconsistente.");
        foreach(var profile in state.Profiles.Values)profile.Validate();
        if(state.Battle is{} battle){
            var session=DuelSession.Restore(battle.Core);
            if(state.Completed||state.Defeated||db.Nodes.Single(n=>n.Id==state.CurrentNode).Kind!="Battle"||session.Phase!="Planning"||
                state.Hp!=session.Player.Hp||state.Sanity!=session.Player.Sp||battle.Player["id"]?.GetValue<string>()!=state.Player||
                battle.Enemy["id"]?.GetValue<string>()!=state.Opponents[state.CurrentNode])
                throw new InvalidDataException("Checkpoint não pertence ao encontro salvo.");
            battle.Profile.Validate();
        }
        return state;
    }
}
