using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

var checks=new List<string>();int assertions=0;
void Need(bool ok,string message){assertions++;if(!ok)throw new Exception(message);}
var p=CombatCinemaStore.Preset("Clash cinematográfico");var d=new CombatCinematicDirector();
d.Configure(p);d.Tick(.03f,true,true,.2f);Need(d.PlayerX>p.Ally.X&&d.EnemyX<p.Enemy.X&&d.Blend>0,"Dash and zoom must start together");
for(int i=0;i<200;i++){d.Tick(.01f,true,true);Need(d.PlayerX<d.EnemyX,"Crossing");}
Need(Math.Abs(d.EnemyX-d.PlayerX-p.Separation)<.01,"Meeting separation");
float x=d.PlayerX;d.TrackRoots(x-20,p.MeetingY,d.EnemyX,p.MeetingY);d.Tick(.01f,true,true);Need(d.PlayerX==x-20,"No second dash during same round");
d.Tick(.01f,false,false);for(int i=0;i<100;i++)d.Tick(.01f,false,false);Need(d.Phase=="Normal"&&d.PlayerX==p.Ally.X&&d.EnemyX==p.Enemy.X,"Return restores homes");
checks.Add("simultaneous_dash_zoom_no_crossing_one_opening_persistent_roots_return");
var slowProfile=CombatCinemaStore.Preset("Clash cinematográfico");slowProfile.MinimumDashSeconds=0;slowProfile.DashSpeed=400;var slowDash=new CombatCinematicDirector();slowDash.Configure(slowProfile);slowDash.Tick(.15f,true,true,.15f);Need(slowDash.Phase=="Dash","Configured slow dash must not be compressed to coin contact");float slowDuration=slowDash.DashDuration;slowDash.Tick(slowDuration,true,true);Need(slowDash.Phase=="Combat"&&Math.Abs(slowDash.PlayerX-(slowProfile.MeetingX-slowProfile.Separation/2))<.01,"Slow dash reaches configured target");slowProfile.DashSpeed=1600;var fastDash=new CombatCinematicDirector();fastDash.Configure(slowProfile);fastDash.Tick(.001f,true,true);Need(Math.Abs(slowDuration/fastDash.DashDuration-4)<.001,"Speed changes duration proportionally");checks.Add("dash_speed_not_clamped_to_coin_contact");
slowProfile.MinimumDashSeconds=.35f;fastDash.Configure(slowProfile);fastDash.Tick(.001f,true,true);Need(Math.Abs(fastDash.DashDuration-.35f)<.001,"Configured cinematic floor keeps short dashes visible");

foreach(float scale in new[]{.25f,1f,3f})foreach(float offset in new[]{-500f,0,500f}){
 p.OffsetX=offset;float left=200-500*scale,right=1200+600*scale,top=556-700*scale,bottom=590;
 var c=CombatCinemaCamera.Fit(left,top,right,bottom,p,1);
 Need(720+(left-c.X)*c.Zoom>=p.MarginX-.01&&720+(right-c.X)*c.Zoom<=1440-p.MarginX+.01,"Weapon horizontal fit");
 Need(371+(top-c.Y)*c.Zoom>=137+p.MarginY-.01&&371+(bottom-c.Y)*c.Zoom<=605-p.MarginY+.01,"Weapon vertical fit");
}checks.Add("large_weapons_different_scales_offsets_remain_in_safe_camera");p.OffsetX=0;
foreach(string activation in new[]{"Clash","Combat","Impact"}){
 p.Activation=activation;p.Delay=.05f;p.EffectSeconds=.1f;p.HitstopSeconds=.08f;d.Configure(p);d.Tick(.02f,true,true);Need(d.EffectAlpha==0,"Effect starts before delay");
 if(activation=="Impact"){for(int i=0;i<20;i++)d.Tick(.01f,true,true);Need(d.EffectAlpha==0,"Impact effect before impact");d.Impact();Need(d.HoldRemaining==p.HitstopSeconds,"Visual hold missing");}
 for(int i=0;i<10;i++)d.Tick(.01f,true,true);Need(d.EffectAlpha>0,"Activation missing");for(int i=0;i<200;i++)d.Tick(.01f,true,true);Need(d.EffectAlpha<.001f&&d.HoldRemaining==0,"Effect duration or hitstop not ending");
}checks.Add("three_activation_modes_delay_duration_fade_and_bounded_visual_hitstop");
Need(CombatMapGrid.Position(305,24,true,50,1390)==312&&CombatMapGrid.Position(305,24,false,50,1390)==305,"Grid/snap");
string root=Path.GetFullPath(args.Length>1?args[1]:args.Length==1&&args[0]!="."?args[0]:"PrivateReview/CinematicTests-"+DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));if(File.Exists(Path.Combine(root,"results.json")))throw new IOException("Test evidence already exists: "+root);Directory.CreateDirectory(root);
foreach(string name in new[]{"Clash normal","Clash cinematográfico","Ataque rápido","Ataque pesado","Ataque especial"}){
 var preset=CombatCinemaStore.Preset(name);string file=Path.Combine(root,name+".json");CombatCinemaStore.Save(file,preset);string initial=File.ReadAllText(file);preset.Ally.X+=24;CombatCinemaStore.Save(file,preset);Need(CombatCinemaStore.Load(file).Ally.X==preset.Ally.X,"Load/save");Need(Directory.EnumerateFiles(Path.Combine(root,".history"),"*.json").Any(f=>File.ReadAllText(f)==initial),"Previous evidence overwritten");
}checks.Add("five_presets_roundtrip_with_history_and_shared_grid_snap");
var game=Path.GetFullPath("Game");var catalog=DuelCatalog.Load("Data/Duel/duel.json");var player=EditorDuelCatalog.Register(catalog,game,"teste_moedas_135942")!;var enemy=EditorDuelCatalog.RegisterEnemy(catalog,game,"paladino_duelo");
var visuals=DuelVisualLibrary.Load(game);EditorDuelCatalog.Bind(player,catalog,visuals);EditorDuelCatalog.Bind(enemy,catalog,visuals,"enemy");
var definitions=JsonSerializer.Deserialize<AnimationDefinitions>(File.ReadAllText("Data/Animation/duel-animations.json"),AnimationDefinitions.Json)!;
EditorDuelCatalog.AddPresentation(definitions,catalog,player,visuals,"player",false);EditorDuelCatalog.AddPresentation(definitions,catalog,enemy,visuals,"enemy",false);definitions.Validate(catalog);
Need(catalog.Enemy.Name==enemy["name"]!.GetValue<string>()&&catalog.Enemy.SpecialSkill=="opponent_angel_special","Enemy catalog/special not remapped");
var stock=AnimationDefinitions.Load("Data/Animation/duel-animations.json",DuelCatalog.Load("Data/Duel/duel.json"));foreach(string id in catalog.Enemy.Skills){var mapped=definitions.Skill(id);var native=stock.Skill(id["opponent_".Length..]);Need(mapped.Coins.Select(c=>(c.Heads,c.Tails)).SequenceEqual(native.Coins.Select(c=>(c.Heads,c.Tails))),"Stock source-video duration replaced authored fast coin clips");}checks.Add("stock_coin_timings_preserved_when_no_explicit_editor_override");
for(uint seed=1;seed<=30;seed++){
 var session=new DuelSession(catalog,seed);for(int round=0;round<8&&session.Phase=="Planning";round++){var events=session.Resolve(catalog.Player.Skills[0]);new CoinAnimationDirector(definitions).Build(events);}
}checks.Add("editor_enemy_registration_roles_coin_faces_special_and_30_seed_presenter_regression");
AnimationUsageAssertions.Run(Need);
CharacterProfileAssertions.Run(Need,root);
WorkspacePreferenceAssertions.Run(Need,root);
ChoreographyAssertions.Run(Need,root);
ExpeditionPersistenceAssertions.Run(Need,root);
DynamicCameraAssertions.Run(checks,Need,root,game);
HudBodyAssertions.Run(checks,Need,root,game);
File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(new{passed=true,assertions,checks},CombatCinemaProfile.Json));Console.WriteLine($"CINEMATIC_TESTS_PASS {assertions} assertions · {root}");
