using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

var checks=new List<string>();
var gameRoot=Path.GetFullPath("Game");
void Need(bool ok,string message){if(!ok)throw new Exception(message);}
DuelCatalog Load()=>DuelCatalog.Load("Data/Duel/duel.json");
DuelCatalog Durable(){var c=Load();foreach(var f in new[]{c.Player,c.Enemy}){f.MaxHp=10000;f.StaggerThresholds.Clear();}return c;}
string Mathematical(DuelEvent e)=>JsonSerializer.Serialize(new{e.Kind,e.Actor,e.Target,e.Skill,e.Exchange,e.PlayerPower,e.EnemyPower,e.CoinId,e.Roll,e.Damage,player=new{e.State.Player.Hp,e.State.Player.Sp,e.State.Player.Shield,e.State.Player.Burn,e.State.Player.Stagger},enemy=new{e.State.Enemy.Hp,e.State.Enemy.Sp,e.State.Enemy.Shield,e.State.Enemy.Burn,e.State.Enemy.Stagger},e.PlayerCoins,e.EnemyCoins});
var definitions=AnimationDefinitions.Load("Data/Animation/duel-animations.json",Load());checks.Add("special_animation_definitions_valid");
var visualBindings=DuelVisualLibrary.Load(gameRoot);
Need(visualBindings["player_idle"]["frames"]!.AsArray().Count==2&&visualBindings["enemy_idle"]["frames"]!.AsArray().Count==24,"Idle editor differs from duel");
var isolated=Path.Combine("PrivateReview","EditorDuelLink-20261101","test-library-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffffff"));Directory.CreateDirectory(isolated);
foreach(var actor in new[]{"player","enemy"}){
 string id=actor=="player"?"paladino_duelo":"cavaleiro_negro_duelo";var doc=CharacterLibrary.Read(Path.Combine(gameRoot,"CharacterLibrary"),id);
 foreach(var skill in doc["skills"]!.AsArray()){
  var expected=Load().Skill(skill!["id"]!.GetValue<string>());
  Need(skill["base_power"]!.GetValue<int>()==expected.BasePower&&skill["coins"]!.AsArray().Count==expected.CoinCount,"Editor card differs from Core");
  Need(skill["coins"]!.AsArray().All(c=>c!["power"]!.GetValue<int>()==expected.CoinPower),"Editor coin power differs from Core");
 }
 CharacterLibrary.Save(isolated,gameRoot,doc);
}
var edited=CharacterLibrary.Read(isolated,"paladino_duelo");
var idle=edited["animations"]!.AsArray().Single(a=>a!["id"]!.GetValue<string>()=="player_idle")!;
string original=idle["frames"]![0]!["sprite"]!.GetValue<string>();
string replacement=visualBindings["player_dash"]["frames"]![0]!["sprite"]!.GetValue<string>();
idle["frames"]![0]!["sprite"]=replacement;CharacterLibrary.Save(isolated,gameRoot,edited);
Need(DuelVisualLibrary.Load(gameRoot,isolated)["player_idle"]["frames"]![0]!["sprite"]!.GetValue<string>()==replacement,"Saved editor edit not read by runtime adapter");
Need(DuelVisualLibrary.Load(gameRoot)["player_idle"]["frames"]![0]!["sprite"]!.GetValue<string>()==original,"Isolated test changed live library");
checks.Add("editor_cards_match_core_and_saved_sprite_edits_reach_runtime_adapter_without_touching_live_library");
if(args.Contains("--find-demo")){
 foreach(string target in new[]{"angel_special","dark_special"}){
  bool found=false;
  for(uint seed=1;seed<5000&&!found;seed++){
   var demo=new DuelSession(Load(),seed);var picks=new List<int>();
   for(int r=0;r<15&&demo.Phase=="Planning";r++){
    int pick=demo.Player.SpecialCharges>=7&&demo.Player.CanAct(demo.Round)?3:0;picks.Add(pick);
    var ev=demo.Resolve(pick==3?"angel_special":"quick_cut");
    if(ev.Any(e=>e.Kind=="Hit"&&e.Skill==target)){Console.WriteLine(JsonSerializer.Serialize(new{target,seed,picks}));found=true;break;}
   }
  }
  Need(found,"No demo found");
 }
 return;
}
for(uint seed=1;seed<=100;seed++){
 var c=Durable();var baseline=Durable();baseline.Player.SpecialSkill=null;baseline.Enemy.SpecialSkill=null;
 var a=new DuelSession(c,seed);var b=new DuelSession(baseline,seed);
 var ea=a.Resolve(c.Player.Skills[(int)(seed%3)]);var eb=b.Resolve(c.Player.Skills[(int)(seed%3)]);
 Need(ea.Select(Mathematical).SequenceEqual(eb.Select(Mathematical)),"Charge counter changed existing RNG, power, damage or status");
 foreach(var f in new[]{a.Player,a.Enemy})Need(f.SpecialCharges==ea.Count(e=>e.Kind=="CoinRolled"&&e.Actor==f.Id&&e.Roll!.Heads),"Incorrect charge accounting");
 new CoinAnimationDirector(definitions).Build(ea);
}
checks.Add("100_seeds_existing_rolls_damage_status_unchanged_and_heads_counted_once");
var spatialEvents=new DuelSession(Load(),1).Resolve("quick_cut");
var timelines=new CoinAnimationDirector(definitions).Build(spatialEvents).Where(s=>s.Clash is not null).Select(s=>s.Clash!).ToArray();
var choreography=new ClashChoreographyController();
choreography.BeginPreparation(MotionPose.Rest,MotionPose.Rest,365);choreography.Complete();
var planted=choreography.Frame;
choreography.BeginSimultaneous(timelines[0],MotionPose.Rest,MotionPose.Rest);
for(int i=0;i<=100;i++){
 var f=choreography.Sample(i/100d);Need(f.Shake==0,"Camera shake remains");
 Need(f.PlayerX==planted.PlayerX&&f.EnemyX==planted.EnemyX,"Tie moved already close fighters");
}
choreography.Complete();
var won=timelines.First(t=>t.Result.Actor.Length>0);choreography.BeginSimultaneous(won,MotionPose.Rest,MotionPose.Rest);
var beforeContact=choreography.Sample(won.Contact/won.Duration*.5);
Need(beforeContact.PlayerX==planted.PlayerX&&beforeContact.EnemyX==planted.EnemyX,"Close fighters advanced before impact");
var settled=choreography.Complete();var again=choreography.Frame;
Need(again.PlayerX==settled.PlayerX&&again.EnemyX==settled.EnemyX&&again.Shake==0,"Positions not persisted");checks.Add("no_camera_shake_close_tie_planted_no_extra_approach_positions_persist");
var session=new DuelSession(Durable(),2048,new ConstantRandom(0));
try{session.Resolve("angel_special");throw new Exception("Locked special accepted");}catch(ArgumentException){}
Need(session.Draws==0&&session.Phase=="Planning","Rejected special mutated session");checks.Add("locked_special_rejected_without_mutation");
while(session.Player.SpecialCharges<7)session.Resolve("quick_cut");
string before=JsonSerializer.Serialize(session.Snapshot());int draws=session.Draws;
session.Preview("angel_special");Need(before==JsonSerializer.Serialize(session.Snapshot())&&draws==session.Draws,"Preview spent charges or drew RNG");
checks.Add("preview_is_pure");
int charges=session.Player.SpecialCharges;
var events=session.Resolve("angel_special");
Need(session.Player.SpecialCharges==charges-7+events.Count(e=>e.Actor=="player"&&e.Roll?.Heads==true),"Special cost/excess wrong");
Need(events.First(e=>e.Kind=="SkillsPrepared").State.Player.SpecialCharges==charges-7,"Cost not visible in journal");
new CoinAnimationDirector(definitions).Build(events);checks.Add("seven_spent_excess_preserved_special_attacks_valid");
var ec=Durable();ec.Enemy.HeadsOverride=1;ec.Player.HeadsOverride=0;
var enemy=new DuelSession(ec,3,new ConstantRandom(.5));
for(int i=0;i<20&&enemy.Enemy.SpecialCharges<7;i++)enemy.Resolve("last_breath");
Need(enemy.Enemy.SpecialCharges>=7&&enemy.Intent.Id=="dark_special","Enemy did not select special");
charges=enemy.Enemy.SpecialCharges;events=enemy.Resolve("quick_cut");
Need(enemy.Enemy.SpecialCharges==charges-7+events.Count(e=>e.Actor=="enemy"&&e.Roll?.Heads==true),"Enemy spend wrong");
new CoinAnimationDirector(definitions).Build(events);checks.Add("enemy_automatically_selects_and_spends_special");
// Regression: spending below seven must not make Preview reject an already
// committed special when the enemy has Guard (no clash).
var gc=Durable();gc.Enemy.SpecialSkill=null;gc.Enemy.Skills=new(){"iron_guard","crusher","iron_rain"};gc.Player.HeadsOverride=1;
foreach(var id in gc.Enemy.Skills)gc.Skill(id).Kind="Guard";
gc.Skill("quick_cut").CoinCount=1;gc.Skill("quick_cut").Effects.Clear();
var guard=new DuelSession(gc,5,new ConstantRandom(0));
for(int i=0;i<6;i++)guard.Resolve("quick_cut");
Need(guard.Player.SpecialCharges==6,"Six-head fixture invalid");
try{guard.Preview("angel_special");throw new Exception("Special unlocked at six");}catch(ArgumentException){}
guard.Resolve("quick_cut");
Need(guard.Intent.Kind=="Guard"&&guard.Player.SpecialCharges==7,"Seven-head fixture invalid");
events=guard.Resolve("angel_special");Need(events.Any(e=>e.Kind=="Hit"&&e.Skill=="angel_special"),"Special against guard failed");checks.Add("special_works_against_guard_after_cost");
Need(events.First(e=>e.Kind=="SkillsPrepared").State.Player.SpecialCharges==0,"Exact seven cost wrong");checks.Add("locked_at_six_unlocked_at_seven_spends_exactly_seven");
Need(new DuelSession(Load(),2048).Player.SpecialCharges==0,"New duel retained charges");checks.Add("new_duel_resets_charge");
var custom=Load();var customDoc=EditorDuelCatalog.Register(custom,gameRoot,"teste_moedas_135942")!;
var customVisuals=DuelVisualLibrary.Load(gameRoot);EditorDuelCatalog.Bind(customDoc,custom,customVisuals);
var customDefinitions=AnimationDefinitions.Load("Data/Animation/duel-animations.json",Load());EditorDuelCatalog.AddPresentation(customDefinitions,custom,customDoc,customVisuals);
var customSession=new DuelSession(custom,2048,new FixedFaceFixture("HTH"));var customEvents=customSession.Resolve(custom.Player.Skills[0]);
var customRolls=customEvents.Where(e=>e.Actor=="player"&&e.Roll?.Phase=="Attack").ToArray();Need(customRolls.Length==3&&customRolls.Select(e=>e.Roll!.Heads).SequenceEqual(new[]{true,false,true}),"Editor Core fixture did not produce HTH");
var customSteps=new CoinAnimationDirector(customDefinitions).Build(customEvents).Where(e=>e.Actor=="player"&&e.Section=="Attack").ToArray();Need(customSteps.Length==3,"Editor actions duplicated");
for(int i=0;i<3;i++){var step=customSteps[i];Need(step.Coin!.Heads==(i!=1),"Editor variant wrong");var section=customDefinitions.Clip(step.Clip).Sections["Attack"];double expected=i==0?.45:i==1?.6:.65;Need(Math.Abs(section.End-section.Start-expected)<.000001,"Editor timing not applied");Need(step.BlendSeconds==0,"Editor action has extra blend preparation");}
foreach(string id in new[]{"paladino_duelo","cavaleiro_negro_duelo"}){var bound=Load();var originalSpecial=id=="paladino_duelo"?bound.Player.SpecialSkill:bound.Enemy.SpecialSkill;EditorDuelCatalog.Register(bound,gameRoot,id);Need(bound.Player.SpecialSkill==originalSpecial&&!bound.Player.Skills.Contains(originalSpecial!),"Bound character special cost bypass");}
checks.Add("editor_registered_core_resolves_HTH_three_actions_distinct_timings_existing_special_cost_preserved");
Console.WriteLine(JsonSerializer.Serialize(new{passed=true,utc=DateTime.UtcNow,checks},DuelCatalog.Json));
sealed class ConstantRandom(double value):IDuelRandom{public double Next()=>value;}

