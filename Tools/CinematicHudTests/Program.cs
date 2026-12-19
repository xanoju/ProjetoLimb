using System.Text.Json;
using Threadbound.Presentation;
var checks=new List<string>();void Need(bool b,string why){if(!b)throw new Exception(why);checks.Add(why);}
var settings=new CinematicHudSettings();settings.Validate();var d=new CinematicHudDirector();Need(d.Mode=="Planning"&&d.Blend==0,"Initial planning");d.Enter(4);Need(d.BlocksFirstAction,"Entry blocks first action");d.Tick(settings.EnterSeconds*.25f,settings);Need(d.Blend>0&&d.Blend<1&&!d.CameraAllowed(settings),"Camera waits configured fraction");d.Tick(settings.EnterSeconds,settings);Need(d.Mode=="Cinematic"&&d.Blend==1&&!d.BlocksFirstAction,"Entry ends before first action");
for(int i=1;i<=4;i++){d.BeginClash(i,settings);Need(d.TopDirection==1&&d.BottomDirection==-1&&d.Blend==1,"Pair "+i+" opposite directions without closing frame");float top=d.TopTravel,bottom=d.BottomTravel;d.Impact();d.Tick(.02f,settings);Need(d.TopTravel>top&&d.BottomTravel<bottom,"Impact advances in comparison direction "+i);Need(d.ImpactEnergy>0&&d.ImpactEnergy<1,"Pulse decays");d.Winner(i%2==0?"player":"enemy");Need(d.TopDirection==d.BottomDirection&&d.TopDirection==(i%2==0?1:-1),"Winner controls both directions "+i);d.Damage("player",14);d.Damage("player",10);Need(d.Total==24&&d.DamageTarget=="player"&&d.ShowTotal(settings),"Only actual HP loss accumulates 14+10");d.Damage("player",0);Need(d.Total==24,"Zero damage does not add");}
d.Exit(false);d.Tick(settings.ExitSeconds,settings,false);Need(d.Mode=="Exiting","Planning waits camera return");d.Tick(.01f,settings);Need(d.Mode=="Planning"&&d.Blend==0,"Round restores planning");d.Reset();d.Enter(1);d.Tick(1,settings);d.Exit(true);d.Tick(1,settings);Need(d.Mode=="Ended"&&d.Blend==1,"Battle end never restores hand");
settings.DamageScope="Round";d.Reset();d.Enter(2);d.Tick(1,settings);d.BeginClash(1,settings);d.Damage("enemy",10);d.BeginClash(2,settings);Need(d.Total==10,"Round accumulation survives next pair");d.Damage("enemy",14);Need(d.Total==24,"Round damage adds");d.Damage("player",8);Need(d.Total==8&&d.DamageTarget=="player","Changing damaged side starts own total");d.Damage("enemy",6);Need(d.Total==30,"Round maintains independent accumulated totals for each damaged side");d.Tick(20,settings);Need(!d.ShowTotal(settings),"Total expires by hold/exit");
settings.TopMedia.Frames=["res://Art/test.png"];settings.TopMedia.DurationsMs=[70];var profile=new CombatCinemaProfile{CinematicHud=settings};var clone=profile.Copy();Need(clone.CinematicHud.TopMedia.DurationsMs.Single()==70,"Profile round trip preserves media duration");clone.CinematicHud.Coins.X=.03f;Need(settings.Coins.X==0,"Deep copy isolates controls");var legacy=JsonSerializer.Deserialize<CombatCinemaProfile>("{\"Version\":1}",CombatCinemaProfile.Json)!;legacy.Validate();Need(legacy.CinematicHud.Enabled,"Legacy profile migrates with optional defaults");
foreach(string easing in new[]{"Linear","Smooth","Cubic"}){float previous=-1;for(int i=0;i<=100;i++){float v=CinematicHudDirector.Ease(i/100f,easing);Need(v>=previous&&v>=0&&v<=1,easing+" monotonic "+i);previous=v;}}
void Invalid(Action<CinematicHudSettings> change,string why){var s=new CinematicHudSettings();change(s);bool rejected=false;try{s.Validate();}catch(InvalidDataException){rejected=true;}Need(rejected,why);}
Invalid(s=>s.TopMedia.Frames=["res://../outside.png"],"Reject traversal");Invalid(s=>s.CoinDiameter=float.NaN,"Reject nonfinite coin size");Invalid(s=>s.DamageScope="Battle","Reject undefined damage scope");Invalid(s=>s.EnterSeconds=0,"Reject zero entry duration");Invalid(s=>s.StrokeColor="red","Reject invalid color");
Invalid(s=>s.LetterboxRatio=.25f,"Reject unsafe matte");Invalid(s=>s.LetterboxSeconds=0,"Reject instant matte");Invalid(s=>s.LetterboxCurve="Unknown","Reject unknown curve");
foreach (string curve in new[]{"Linear","Smooth","Cubic"}) {
    var cfg = new CinematicHudSettings { LetterboxSeconds=.2f, LetterboxCurve=curve };
    var hud = new CinematicHudDirector();
    hud.Enter(1);
    hud.Tick(.05f,cfg,true,.28f);
    Need(Math.Abs(hud.LetterboxProgress-CinematicHudDirector.Ease(.25f,curve))<.0001f,"Matte curve "+curve);
    hud.Tick(.16f,cfg,true,.28f);
    Need(hud.LetterboxProgress==1 && hud.BlocksFirstAction,"Letterbox cannot start combat");
    hud.Tick(.1f,cfg,true,.28f);
    Need(hud.Mode=="Cinematic" && hud.HudProgress==1,"Existing gate ends on schedule");
    hud.Tick(0,cfg);
    Need(hud.LetterboxProgress==1,"Hold while paused");
    hud.Exit(false);hud.Tick(.1f,cfg,false,.28f);
    Need(hud.LetterboxProgress is >0 and <1,"Animated release");
    hud.Tick(.2f,cfg,true,.28f);
    Need(hud.Mode=="Planning" && hud.HudProgress==0 && hud.LetterboxProgress==0,"Restore planning");
    hud.Enter(1);hud.Tick(.5f,cfg);hud.Exit(true);hud.Tick(.5f,cfg);
    Need(hud.Mode=="Ended" && hud.Blend==1 && hud.HudProgress==0 && hud.LetterboxProgress==0,"Release bars without restoring hand at defeat");
}
d.Reset();d.Enter(1);d.Tick(.04f,settings);
float partialBar=d.LetterboxProgress,partialHud=d.HudProgress;
d.Exit(false);d.Tick(.01f,settings);
Need(d.LetterboxProgress<partialBar && d.HudProgress<partialHud,"Skipping during entry reverses from current pose");
d.Reset();d.Enter(2);d.BeginClash(1,settings);
Need(d.RevealAge>1 && d.BrokenCoin=="","No face or fracture before delivery");
d.RevealExchange();
Need(d.RevealAge==0 && d.ImpactEnergy==1 && d.BrokenCoin=="","Reveal before fracture");
d.Tick(.06f,settings);d.BreakCoin("enemy:1");
Need(d.BrokenCoin=="enemy:1" && d.BreakAge==0 && d.RevealAge==.06f,"Only destroyed coin cracks");
d.Tick(0,settings);
Need(d.RevealAge==.06f && d.BreakAge==0,"Paused comparison holds both clocks");
d.Tick(.1f,settings);d.Damage("enemy",5);
Need(d.DamageAge==0 && d.BreakAge==.1f && d.RevealAge>.15f,"Damage cannot replay fracture or reveal");
d.Compare();
Need(d.RevealAge>1 && d.BreakAge>1 && d.BrokenCoin=="","Next exchange clears previous result");
d.RevealExchange();d.BreakCoin("player:2");d.FinishClash(18,24,"enemy");
d.Damage("player",14);
Need(d.FinalScore==(18,24,"enemy"),"Hold delivered sum through attack");
d.BeginClash(2,settings);
Need(d.FinalScore is null,"Next pair clears final sum");
d.FinishClash(7,7,"");
Need(d.FinalScore==(7,7,""),"Draw preserves both delivered totals");
Need(d.RevealAge>1 && d.BrokenCoin=="","Next card pair clears fracture");
d.BreakCoin("player:3");d.Reset();
Need(d.RevealAge>1 && d.BrokenCoin=="","Reset clears fracture");
string output=args.Single();Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"results.json"),JsonSerializer.Serialize(new{passed=true,assertions=checks.Count,checks},new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine($"Cinematic HUD: {checks.Count} checks passed");
