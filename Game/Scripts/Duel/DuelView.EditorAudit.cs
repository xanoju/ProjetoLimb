using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;
using System.Text.Json;

public partial class DuelView {
    private sealed class ContinuingFixture:IDuelRandom {
        private readonly FixedFaceFixture first=new("HTH");private readonly DuelRandom next=new(83);
        public double Next(){try{return first.Next();}catch(InvalidOperationException){return next.Next();}}
    }
    private async Task AuditEditorDuel(){
        string dir=ProjectSettings.GlobalizePath("res://../PrivateReview/EditorRuntime-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(dir);Directory.CreateDirectory(Path.Combine(dir,"frames"));
        try{
            if(editorCharacter is null)throw new Exception("No editor character registered");
            Session=new DuelSession(catalog,2048,new ContinuingFixture());var reference=new DuelSession(catalog,2048,new ContinuingFixture());displayed=Session.Snapshot();shownIntent=Session.Intent;UpdateControls();
            await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,"initial.png"));
            if(CinemaEnabled)File.WriteAllText(Path.Combine(dir,"cinematic-profile.json"),JsonSerializer.Serialize(cinema.Profile,CombatCinemaProfile.Json));
            if(OS.GetCmdlineUserArgs().Contains("--cinematic-movie"))await ToSignal(GetTree().CreateTimer(.65),SceneTreeTimer.SignalName.Timeout);
            reference.Resolve(catalog.Player.Skills[0]);Select(0);Confirm();var firstRound=Session.Journal.Where(e=>e.Kind=="CoinRolled"&&e.Actor=="player"&&e.Roll?.Phase=="Attack").ToArray();
            if(firstRound.Length!=3||!firstRound.Select(e=>e.Roll!.Heads).SequenceEqual(new[]{true,false,true}))throw new Exception("Core fixture did not produce HTH");
            int frame=0;double nextCapture=0;var started=Time.GetTicksMsec();var actions=new List<object>();var known=new HashSet<string>();
            while(Busy||Session.Phase=="Planning"||CinemaEnabled&&cinema.Phase!="Normal"){
                await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                if(activeStep?.Actor=="player"&&activeStep.Section=="Attack"&&activeStep.Coin is{} c&&known.Add(c.CoinId)){
                    string key=DuelVisualLibrary.CoinKey("player",activeStep.Skill,c.OriginalIndex,c.Heads);var clip=editorVisuals![key];
                    actions.Add(new{coin=c.OriginalIndex,c.Heads,key,sprite=clip["frames"]![0]!["sprite"]!.GetValue<string>(),timing=clip["usage_timing"]?.ToJsonString(),round=displayed.Round});
                }
                if(!OS.GetCmdlineUserArgs().Contains("--editor-audit-no-frames")&&Time.GetTicksMsec()>=nextCapture){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);using var im=GetViewport().GetTexture().GetImage();im.Resize(960,600);im.SavePng(Path.Combine(dir,"frames",$"{frame++:D6}.png"));nextCapture=Time.GetTicksMsec()+1000.0/24;}
                if(!Busy&&Session.Phase=="Planning"&&(!CinemaEnabled||cinema.Phase=="Normal")){reference.Resolve(catalog.Player.Skills[0]);Select(0);Confirm();}
                if(Time.GetTicksMsec()-started>180000)throw new Exception("Playback did not finish in three minutes");
            }
            var attacks=animationTrace.Where(x=>x.Kind=="ClipStarted"&&x.Actor=="player"&&x.Section=="Attack").Take(3).ToArray();
            if(attacks.Length!=3||!attacks.Select(x=>x.Heads).SequenceEqual(new bool?[]{true,false,true}))throw new Exception("Runtime did not execute HTH");
            foreach(var ev in firstRound){var rendered=editorRenderedVisuals.Where(v=>v.Coin==ev.CoinId).ToArray();string expected=DuelVisualLibrary.CoinKey("player",ev.Skill,Array.IndexOf(firstRound,ev)+1,ev.Roll!.Heads);if(rendered.Length==0||rendered.Any(v=>v.Key!=expected))throw new Exception("Rendered texture differs from selected coin variant");
                var marker=animationTrace.First(t=>t.CoinId==ev.CoinId&&t.Kind=="Marker"&&t.Marker=="impact");var at=rendered.OrderBy(v=>Math.Abs((long)v.Frame-(long)marker.Frame)).First();if(at.Frame!=marker.Frame||at.SpriteFrame!=editorVisuals![expected]["impact_frame"]!.GetValue<int>())throw new Exception("Drawn impact frame is not synchronized with damage marker");
            }
            if(JsonSerializer.Serialize(reference.Journal)!=JsonSerializer.Serialize(Session.Journal))throw new Exception("Presentation changed mathematical journal");
            await ToSignal(GetTree().CreateTimer(.65),SceneTreeTimer.SignalName.Timeout);await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(dir,"final.png"));
            var cinematic=VerifyCinematicAudit();
            File.WriteAllText(Path.Combine(dir,"results.json"),JsonSerializer.Serialize(new{passed=true,character=PlayerCharacterId,enemy=EnemyCharacterId,phase=Session.Phase,rounds=Session.Round,coreJournalIdentical=true,cinematic,actions,rendered=editorRenderedVisuals,trace=animationTrace,journal=Session.Journal,frame_count=frame,capture_fps=24},DuelCatalog.Json));
            GD.Print("EDITOR_RUNTIME_PASS "+dir);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(dir,"failure.txt"),ex.ToString());File.WriteAllText(Path.Combine(dir,"camera-on-failure.json"),JsonSerializer.Serialize(new{samples=cinemaSamples,trackingFrame,actors=cinematicActors},DuelCatalog.Json));GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
