using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;

public partial class GameApp {
    private async System.Threading.Tasks.Task VideoDuelAudit(){
        string output=ProjectSettings.GlobalizePath("res://../PrivateReview/CharacterVideos-20261101/audit-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));
        Directory.CreateDirectory(output);resultsPath=output;
        var checks=new List<object>();
        try{
            if(duelView is null)ShowDuel();await Frames(12);var duel=duelView!;
            foreach(var demo in new[]{(Seed:1u,Picks:new[]{0,3},Special:"angel_special"),(Seed:3u,Picks:new[]{0,0},Special:"dark_special")}){
                duel.StartNew(demo.Seed);
                var reference=new DuelSession(DuelCatalog.Load(ProjectSettings.GlobalizePath("res://Resources/Data/Duel/duel.json")),demo.Seed);
                await Frames(50);await Screenshot($"seed-{demo.Seed}-idle");
                foreach(int pick in demo.Picks){
                    duel.Select(pick);await Frames(45);int round=duel.Session.Round;
                    await Screenshot($"seed-{demo.Seed}-round-{round}-selected");
                    reference.Resolve(pick==3?"angel_special":"quick_cut");duel.Confirm();
                    var shots=new HashSet<string>();int f=0;
                    for(;duel.Busy&&f<3600;f++){
                        string phase=duel.SharedExchange is{} ex?$"exchange-{ex.Begin.Exchange}-"+(duel.SharedTime<ex.Contact?"roll":"reveal"):
                            duel.ActiveSection=="Attack"?$"attack-{duel.ActiveClip}-"+(duel.AnimationPosition%1<.5?"early":"late"):duel.ActiveSection=="Finisher"?"finisher":"";
                        if(phase.Length>0&&shots.Add(phase))await Screenshot($"seed-{demo.Seed}-round-{round}-{phase}");
                        await Frames(1);
                    }
                    if(duel.Busy)throw new Exception("Replay timeout");
                    if(JsonSerializer.Serialize(reference.Journal)!=JsonSerializer.Serialize(duel.Session.Journal))throw new Exception("UI changed Core results");
                    var rendered=duel.RenderedCombatFrames;
                    bool cinematic=duel.CinematicState.Profile.Enabled;
                    if(rendered.Count==0||rendered.Any(frame=>frame.Player.Pose.Angle!=0||frame.Enemy.Pose.Angle!=0||!cinematic&&(frame.CameraCenter!=720||frame.CameraZoom!=1||frame.Player.Y!=556||frame.Enemy.Y!=556)))throw new Exception("Camera or foot anchors moved unexpectedly/rotated");
                    foreach(var contact in duel.CoinSyncEvents.Where(e=>e.Kind=="WeaponContact"))
                        if(duel.CoinSyncEvents.Where(e=>e.Timeline==contact.Timeline&&e.Kind=="FaceRevealed").Any(e=>e.Frame!=contact.Frame))throw new Exception("Coin reveals not simultaneous with contact");
                    checks.Add(new{seed=demo.Seed,round,pick,renderedFrames=f,coreReplayIdentical=true,cameraFixed=!cinematic,feetFixedY=!cinematic,noActorRotation=true,simultaneousCoinReveal=true});await Frames(40);
                }
                if(!duel.Session.Journal.Any(e=>e.Kind=="Hit"&&e.Skill==demo.Special))throw new Exception("Special did not hit");
                File.WriteAllText(Path.Combine(output,$"seed-{demo.Seed}-journal.json"),JsonSerializer.Serialize(duel.Session.Journal,DuelCatalog.Json));
                File.WriteAllText(Path.Combine(output,$"seed-{demo.Seed}-sync.json"),JsonSerializer.Serialize(duel.CoinSyncEvents,DuelCatalog.Json));
                File.WriteAllText(Path.Combine(output,$"seed-{demo.Seed}-frames.json"),JsonSerializer.Serialize(duel.RenderedCombatFrames,DuelCatalog.Json));
                await Screenshot($"seed-{demo.Seed}-complete");await Frames(60);
            }
            File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,cinematic=duel.CinematicAuditEvidence()},DuelCatalog.Json));
            GD.Print("VIDEO_DUEL_AUDIT_PASS "+output);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new{passed=false,error=ex.ToString(),checks},DuelCatalog.Json));GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
