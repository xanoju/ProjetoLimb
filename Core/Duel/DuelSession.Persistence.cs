using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace Threadbound.Core.Duel;

public sealed record DuelContinuation(int Hp,int Sanity);
public sealed record DuelReplayCommand(string Kind,string Actor="",string Id="",string[]? PlayerCards=null,string[]? EnemyCards=null,int Amount=0,Dictionary<string,PassiveSavedState>? Progress=null);
public sealed class DuelCheckpoint {
    public int Version {get;set;}=1;
    public DuelCatalog Catalog {get;set;}=new();
    public uint Seed {get;set;}
    public DuelContinuation? InitialPlayer {get;set;}
    public Dictionary<string,PassiveSavedState>? PlayerProgress {get;set;}
    public Dictionary<string,PassiveSavedState>? EnemyProgress {get;set;}
    public List<DuelReplayCommand> Commands {get;set;}=[];
    public string[] PlayerSelection {get;set;}=[];
    public string[] EnemySelection {get;set;}=[];
    public string JournalHash {get;set;}="";
    public string SnapshotHash {get;set;}="";
}

public sealed partial class DuelSession {
    private readonly List<DuelReplayCommand> replayCommands=[];
    private DuelContinuation? initialContinuation;
    private IReadOnlyDictionary<string,PassiveSavedState>? initialPlayerProgress,initialEnemyProgress;
    private bool checkpointReady;
    private DuelReplayCommand PlanningCommand(string kind,string actor,string id="",int amount=0,Dictionary<string,PassiveSavedState>? progress=null)=>
        new(kind,actor,id,PlayerV2.Selected.ToArray(),EnemyV2.Selected.ToArray(),amount,progress);
    private static T CopyState<T>(T value)=>JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value,DuelCatalog.Json),DuelCatalog.Json)!;
    private static string StateHash<T>(T value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value,DuelCatalog.Json))));
    public DuelCheckpoint ExportCheckpoint(){
        if(!IsV2||Phase is "Resolving" or "Reaction"||random is not DuelRandom)throw new InvalidOperationException("Checkpoint somente no limite de rodada.");
        return new(){
            Catalog=CopyState(Catalog),Seed=Seed,InitialPlayer=initialContinuation,
            PlayerProgress=initialPlayerProgress is null?null:CopyState(initialPlayerProgress.ToDictionary(x=>x.Key,x=>x.Value)),
            EnemyProgress=initialEnemyProgress is null?null:CopyState(initialEnemyProgress.ToDictionary(x=>x.Key,x=>x.Value)),
            Commands=CopyState(replayCommands),PlayerSelection=PlayerV2.Selected.ToArray(),EnemySelection=EnemyV2.Selected.ToArray(),
            JournalHash=StateHash(Journal),SnapshotHash=StateHash(Snapshot())
        };
    }
    public static DuelSession Restore(DuelCheckpoint checkpoint){
        if(checkpoint.Version!=1||checkpoint.Catalog.Policy!="threadbound-v2")throw new InvalidDataException("Checkpoint V2 incompatível.");
        var session=new DuelSession(CopyState(checkpoint.Catalog),checkpoint.Seed,null,checkpoint.PlayerProgress,checkpoint.EnemyProgress,checkpoint.InitialPlayer);
        for(int ci=0;ci<checkpoint.Commands.Count;ci++){
            var command=checkpoint.Commands[ci];
            if(session.Phase=="Planning"){
                session.SelectCards("player",command.PlayerCards??[]);session.SelectCards("enemy",command.EnemyCards??[]);
            }
            switch(command.Kind){
                case "Resolve":
                    bool hasReactions=ci+1<checkpoint.Commands.Count&&checkpoint.Commands[ci+1].Kind=="Reaction";
                    if(hasReactions)session.StartResolveSelected(interactiveReactions:true);
                    else session.ResolveSelected();
                    break;
                case "Reaction":session.ResolveReaction(string.IsNullOrEmpty(command.Id)?null:command.Id);break;
                case "Passive":session.ActivatePassive(command.Actor,command.Id);break;
                case "Reward":session.TakeAvailableCard(command.Actor,command.Id);break;
                case "Draw":session.DrawCards(command.Actor,command.Amount);break;
                case "Import":session.ImportPassiveProgress(command.Actor,command.Progress??[]);break;
                default:throw new InvalidDataException("Comando de replay desconhecido.");
            }
        }
        if(session.Phase=="Planning"){
            session.SelectCards("player",checkpoint.PlayerSelection);session.SelectCards("enemy",checkpoint.EnemySelection);
        }
        if(StateHash(session.Journal)!=checkpoint.JournalHash||StateHash(session.Snapshot())!=checkpoint.SnapshotHash)
            throw new InvalidDataException("Replay do checkpoint não reproduziu o estado salvo.");
        return session;
    }
}
