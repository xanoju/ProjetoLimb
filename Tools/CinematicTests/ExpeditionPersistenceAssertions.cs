using System.Text.Json;
using System.Text.Json.Nodes;
using Threadbound.Core;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

internal static class ExpeditionPersistenceAssertions {
    internal static void Run(Action<bool,string> need,string root){
        var db=Database.Load("Data");
        var catalog=new DuelCatalog{Policy="threadbound-v2",Player=new(){Name="Hero",MaxHp=100,Skills=["a"]},Enemy=new(){Name="Enemy",MaxHp=100,Skills=["b"]},Skills=[new(){Id="a",Name="A",CoinCount=1},new(){Id="b",Name="B",CoinCount=1}]};
        var session=new DuelSession(catalog,8);
        var profile=CombatCinemaStore.Preset("Clash cinematográfico");profile.Ally.Character="saved_hero";profile.Enemy.Character="saved_enemy";
        var state=new DuelExpeditionState{Player="saved_hero",Hp=100,Opponents=db.Nodes.Where(n=>n.Kind=="Battle").ToDictionary(n=>n.Id,_=>"saved_enemy"),
            Battle=new(){Core=session.ExportCheckpoint(),Player=new JsonObject{["id"]="saved_hero"},Enemy=new JsonObject{["id"]="saved_enemy"},Profile=profile}};
        string dir=Path.Combine(root,"expedition-store");Directory.CreateDirectory(dir);string path=Path.Combine(dir,"state.json");
        DuelExpeditionStore.Save(path,state);string first=File.ReadAllText(path);DuelExpeditionStore.Save(path,state);
        var loaded=DuelExpeditionStore.Load(path,db);
        need(loaded.Player==state.Player&&loaded.Battle!.Core.JournalHash==state.Battle.Core.JournalHash,"Campaign store roundtrip includes independent character and checkpoint snapshots");
        need(Directory.EnumerateFiles(dir,"*.bak").Any(f=>File.ReadAllText(f)==first),"Campaign store preserves previous bytes in a unique backup");
        need(!Directory.EnumerateFiles(dir,"*.tmp").Any(),"Atomic campaign save leaves no temporary file");
        void Reject(Action<DuelExpeditionState> mutate,string reason){
            var copy=JsonSerializer.Deserialize<DuelExpeditionState>(JsonSerializer.Serialize(state,DuelCatalog.Json),DuelCatalog.Json)!;mutate(copy);
            string invalid=Path.Combine(dir,Guid.NewGuid()+".json");DuelExpeditionStore.Save(invalid,copy);
            try{DuelExpeditionStore.Load(invalid,db);need(false,"Accepted "+reason);}catch(InvalidDataException){need(true,"Reject "+reason);}
        }
        Reject(s=>s.Hp--,"campaign/checkpoint HP mismatch");
        Reject(s=>s.Battle!.Player["id"]="other","foreign character snapshot");
        Reject(s=>s.Opponents.Remove("gate"),"missing battle opponent");
        Reject(s=>s.Visited=["gate","gate"],"duplicate visited node");
        Reject(s=>s.BattlesWon=1,"duplicate victory counter");
        Reject(s=>s.Completed=true,"completion without reaching the end");
        Reject(s=>s.Defeated=true,"defeat with positive HP");
        Reject(s=>s.Battle!.Core.SnapshotHash="broken","invalid deterministic checkpoint hash");
        string broken=Path.Combine(dir,"broken-envelope.json");File.WriteAllText(broken,first.Replace("\"Sha256\": \"","\"Sha256\": \"broken"));
        try{DuelExpeditionStore.Load(broken,db);need(false,"Accepted broken checksum");}catch(InvalidDataException){need(true,"Reject corrupted envelope checksum");}

        string preferences=Path.Combine(dir,"playback.json");
        need(DuelPlaybackPreferences.Load(preferences).SpeedLevel==3,"Absent playback preference defaults to half-speed normal");
        for(int speed=1;speed<=5;speed++){
            new DuelPlaybackPreferences(SpeedLevel:speed).Save(preferences);
            need(DuelPlaybackPreferences.Load(preferences).SpeedLevel==speed,"Playback speed "+speed+" persists independently of mathematical state");
        }
        try{new DuelPlaybackPreferences(SpeedLevel:6).Save(preferences);need(false,"Accepted invalid speed");}catch(InvalidDataException){need(true,"Invalid playback level is rejected");}
    }
}
