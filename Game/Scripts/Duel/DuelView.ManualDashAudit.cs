using Godot;
using Threadbound.Core.Duel;
using System.Text.Json;
public partial class DuelView {
    private async Task AuditManualDashDuel(){
        string root=File.ReadAllText(ProjectSettings.GlobalizePath("res://../PrivateReview/current-manual-clash-run.txt")).Trim();string dir=Path.Combine(root,"slow-duel-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);var checks=new List<string>();
        void Need(bool b,string text){if(!b)throw new Exception(text);checks.Add(text);}async Task Frames(){await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}async Task Shot(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,name+".png"));}
        try{
            var settings=cinema.Profile.Copy();settings.Enabled=true;settings.DashSpeed=400;ApplyCinematic(settings);ResetDirector();int shuffle=catalog.Player.Deck.Count-1+catalog.Enemy.Deck.Count-1;Session=new DuelSession(catalog,771,new V2ProofRandom(shuffle));var reference=new DuelSession(catalog,771,new V2ProofRandom(shuffle));displayed=Session.Snapshot();shownIntent=Session.Intent;UpdateControls();Select(0);reference.SelectCards("player",Session.PlayerV2.Selected);reference.ResolveSelected();Confirm();bool dash=false,half=false,render=false;double? frozen=null;
            for(int frame=0;Busy||cinemaHud.Mode=="Exiting";frame++){
                if(frame>4000)throw new Exception("Slow dash test stalled");await Frames();
                if(cinema.Phase=="Dash"){
                    dash=true;Need(!presented.Any(e=>e.Kind is "ExchangeResolved" or "Hit"),"No contact/damage delivered before dash arrival");if(frozen is null)frozen=activeRig!.PlaybackPosition;else Need(Math.Abs(activeRig!.PlaybackPosition-frozen.Value)<.001,"Coin action clock waits for configured dash");
                    if(!half&&cinema.DashProgress>.25f){await Shot("slow-dash");half=true;Need(videoClips["player_dash"].Contains(playerRender.Texture),"Actual player dash sprite rendered during approach");Need(videoClips["enemy_dash"].Contains(enemyRender.Texture),"Actual enemy dash sprite rendered during approach");render=true;}
                }
            }
            Need(dash&&half&&render,"Configured slow dash and both sprites observed in real duel");Need(JsonSerializer.Serialize(Session.Journal,DuelCatalog.Json)==JsonSerializer.Serialize(reference.Journal,DuelCatalog.Json),"Entire real round math/RNG/event journal unchanged");Need(Session.Journal.Where(e=>e.Kind=="Hit").Select(e=>e.Damage!.HpLost).SequenceEqual(new[]{14,10}),"Slow dash preserves hits 14 and 10");foreach(var hit in presented.Where(e=>e.Kind=="Hit"))Need(animationTrace.Any(t=>t.EventSequence==hit.Sequence&&t.Marker=="impact"),"Damage still delivered at animation impact marker");await Shot("round-complete");File.WriteAllText(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,dashSpeed=400,trace=animationTrace,journal=Session.Journal},DuelCatalog.Json));GD.Print("MANUAL_DASH_DUEL_PASS "+dir);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"failure.txt"),ex.ToString());GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
