using Godot;
using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView {
    private async Task AuditCinematicDuel(){
        string directory=ProjectSettings.GlobalizePath("res://../PrivateReview/CinematicDuel-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(directory);
        try{
            StartNew(1);var reference=new DuelSession(catalog,1);await ToSignal(GetTree().CreateTimer(.65),SceneTreeTimer.SignalName.Timeout);
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"initial.png"));
            int rounds=0;
            while(Session.Phase=="Planning"){
                reference.Resolve(catalog.Player.Skills[0]);Select(0);Confirm();
                for(int frame=0;Busy||CinemaEnabled&&cinema.Phase!="Normal";frame++){if(frame>18000)throw new Exception("Cinematic duel playback stalled");await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}
                if(JsonSerializer.Serialize(reference.Journal)!=JsonSerializer.Serialize(Session.Journal))throw new Exception("Cinematic presentation changed Core journal");
                if(++rounds>100)throw new Exception("Deterministic duel did not finish");await ToSignal(GetTree().CreateTimer(.25),SceneTreeTimer.SignalName.Timeout);
            }
            await ToSignal(GetTree().CreateTimer(.65),SceneTreeTimer.SignalName.Timeout);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,"final.png"));
            var cinematic=VerifyCinematicAudit();File.WriteAllText(Path.Combine(directory,"results.json"),JsonSerializer.Serialize(new{passed=true,rounds,phase=Session.Phase,coreJournalIdentical=true,presentationActors=cinematicActors,playerRenderedHeight=playerRender.Definition.Height,playerPose=playerRender.Pose,playerShadow=ShadowFor(true),cinematic,journal=Session.Journal,trace=animationTrace,sync=coinSyncEvents,profile=cinema.Profile},DuelCatalog.Json));GD.Print("CINEMATIC_DUEL_PASS "+directory);GetTree().Quit();
        }catch(Exception exception){File.WriteAllText(Path.Combine(directory,"failure.txt"),exception.ToString());GD.PushError(exception.ToString());GetTree().Quit(9);}
    }
}
