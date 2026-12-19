using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;
using System.Text.Json;

public partial class DuelView {
    private sealed record DynamicVisualSample(ulong Frame,string Scenario,DynamicCameraFrame Camera,Vector2 PlayerRoot,Vector2 EnemyRoot,VisualBounds PlayerSprite,VisualBounds EnemySprite,FighterShadow PlayerShadow,FighterShadow EnemyShadow,float ViewHeight);
    private readonly List<DynamicVisualSample> dynamicSamples=[];private string probeScenario="A · Afastados";
    private bool cameraProbeActive;
    private void SampleDynamicAudit(){if(trackingFrame is not null&&OS.GetCmdlineUserArgs().Contains("--dynamic-camera-audit"))dynamicSamples.Add(new(Engine.GetProcessFrames(),probeScenario,trackingFrame,playerWorldRoot,enemyWorldRoot,arenaPlacement.Player.Bounds,arenaPlacement.Enemy.Bounds,ShadowFor(true),ShadowFor(false),ArenaLogicalHeight));}
    private async Task AuditDynamicCamera(){
        string directory=ProjectSettings.GlobalizePath("res://../PrivateReview/DynamicRuntime-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));Directory.CreateDirectory(directory);var checks=new List<string>();
        void Need(bool value,string text){if(!value)throw new Exception(text);checks.Add(text);}
        async Task Picture(string name){await ToSignal(RenderingServer.Singleton,RenderingServer.SignalName.FramePostDraw);GetViewport().GetTexture().GetImage().SavePng(Path.Combine(directory,name+".png"));}
        async Task Hold(float seconds){await ToSignal(GetTree().CreateTimer(seconds),SceneTreeTimer.SignalName.Timeout);}
        async Task Move(string name,float seconds,Vector2 fromP,Vector2 toP,Vector2 fromE,Vector2 toE){probeScenario=name;notice="FIXTURE DE APRESENTAÇÃO · "+name+" · sem dano/RNG";float elapsed=0;do{await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);elapsed+=(float)GetProcessDeltaTime();float u=Math.Clamp(elapsed/seconds,0,1);u=u*u*(3-2*u);probePlayer=fromP.Lerp(toP,u);probeEnemy=fromE.Lerp(toE,u);}while(elapsed<seconds);}
        async Task FinishPlayback(){for(int frame=0;Busy||cinema.Phase!="Normal";frame++){if(frame>18000)throw new Exception("Playback stalled");await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);}}
        try{
            StartNew(1);var reference=new DuelSession(catalog,1);await Hold(.8f);await Picture("A-wide");float wide=trackingFrame!.Zoom;
            probeScenario="B · Dash e Clash reais";reference.Resolve(catalog.Player.Skills[0]);Select(0);Confirm();await FinishPlayback();
            Need(JsonSerializer.Serialize(reference.Journal)==JsonSerializer.Serialize(Session.Journal),"First real Clash math matches reference");
            string journalBefore=JsonSerializer.Serialize(Session.Journal);int draws=Session.Draws;cameraProbeActive=true;cinema.Reset();
            Vector2 closeP=new(cinema.Profile.MeetingX-cinema.Profile.Separation/2-cinema.Profile.Ally.X,cinema.Profile.MeetingY-cinema.Profile.Ally.Y),closeE=new(cinema.Profile.MeetingX+cinema.Profile.Separation/2-cinema.Profile.Enemy.X,cinema.Profile.MeetingY-cinema.Profile.Enemy.Y);
            await Move("B · Aproximação contínua",.8f,Vector2.Zero,closeP,Vector2.Zero,closeE);await Hold(.6f);await Picture("B-close");float close=trackingFrame!.Zoom;
            await Move("C · Arremesso horizontal visual",.22f,closeP,closeP,closeE,closeE+new Vector2(950,0));await Hold(.65f);await Picture("C-horizontal-throw");float thrown=trackingFrame!.Zoom;
            await Move("D · Reaproximação",.65f,closeP,closeP,closeE+new Vector2(950,0),closeE);await Hold(.65f);await Picture("D-reapproach");float reapproach=trackingFrame!.Zoom;
            await Move("E/F · Salto visual e sombra no chão",.22f,closeP,closeP+new Vector2(0,-380),closeE,closeE);await Hold(.7f);await Picture("E-vertical-shadow");
            Need(ShadowFor(true).GroundY==cinema.Profile.MeetingY,"Shadow remains on ground during vertical displacement");Need(playerWorldRoot.Y<ShadowFor(true).GroundY-300,"Rendered actor actually above its shadow");
            await Move("F · Pouso",.4f,closeP+new Vector2(0,-380),closeP,closeE,closeE);
            await Move("Retorno às posições",.6f,closeP,Vector2.Zero,closeE,Vector2.Zero);await Hold(.4f);cameraProbeActive=false;probePlayer=probeEnemy=Vector2.Zero;
            Need(Session.Draws==draws&&JsonSerializer.Serialize(Session.Journal)==journalBefore,"Presentation throw/jump fixture changes no Core state/RNG");Need(close>wide+.1f&&thrown<close-.1f&&reapproach>thrown+.1f,"Distance drives zoom in, out and back in without Clash events");
            probeScenario="G · Duelo real completo";notice="";
            int rounds=1;while(Session.Phase=="Planning"){reference.Resolve(catalog.Player.Skills[0]);Select(0);Confirm();await FinishPlayback();if(++rounds>100)throw new Exception("Duel did not finish");await Hold(.25f);}
            await Hold(.7f);await Picture("G-complete");Need(JsonSerializer.Serialize(reference.Journal)==JsonSerializer.Serialize(Session.Journal),"Full duel journal identical: coins, damage, stagger, statuses and RNG");
            foreach(var sample in dynamicSamples){var camera=sample.Camera;if(!camera.Fits)throw new Exception("Unframeable target in "+sample.Scenario);float hw=720/camera.Zoom,hh=sample.ViewHeight/(2*camera.Zoom);var map=cinema.Profile.ArenaBounds;
                if(camera.X-hw<map.Left-.1||camera.X+hw>map.Right+.1||camera.Y-hh<map.Top-.1||camera.Y+hh>map.Bottom+.1)throw new Exception("Camera left map");
                foreach(var b in new[]{sample.PlayerSprite,sample.EnemySprite})if(b.Left<camera.X-hw-.1||b.Right>camera.X+hw+.1||b.Top<camera.Y-hh-.1||b.Bottom>camera.Y+hh+.1)throw new Exception("Rendered sprite cut in "+sample.Scenario);
            }
            Need(dynamicSamples.Count>200,"Actual rendered frames validated, including weapons and map boundaries");Need(dynamicSamples.Select(s=>s.PlayerShadow.Width).Distinct().Count()==1&&dynamicSamples.Select(s=>s.EnemyShadow.Width).Distinct().Count()==1,"Shadow widths independent of sword/animation frame");
            foreach(var contact in coinSyncEvents.Where(e=>e.Kind=="WeaponContact"))if(coinSyncEvents.Where(e=>e.Timeline==contact.Timeline&&e.Kind=="FaceRevealed").Any(e=>e.Frame!=contact.Frame))throw new Exception("Coin reveal/contact desynchronized");
            checks.Add("Coin reveal and contact remain on the same rendered frame");File.WriteAllText(Path.Combine(directory,"results.json"),JsonSerializer.Serialize(new{passed=true,checks,rounds,phase=Session.Phase,wideZoom=wide,closeZoom=close,thrownZoom=thrown,reapproachZoom=reapproach,samples=dynamicSamples,journal=Session.Journal,trace=animationTrace,profile=cinema.Profile},DuelCatalog.Json));GD.Print("DYNAMIC_CAMERA_PASS "+directory);GetTree().Quit();
        }catch(Exception ex){File.WriteAllText(Path.Combine(directory,"failure.txt"),ex.ToString());File.WriteAllText(Path.Combine(directory,"samples-on-failure.json"),JsonSerializer.Serialize(dynamicSamples,DuelCatalog.Json));GD.PushError(ex.ToString());GetTree().Quit(9);}
    }
}
