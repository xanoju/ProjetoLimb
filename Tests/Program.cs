using Threadbound.Core;
using System.Text.Json;
using System.Diagnostics;

var root=Path.GetFullPath(args.FirstOrDefault()??Path.Combine(AppContext.BaseDirectory,"../../../../"));
var output=Path.Combine(root,args.Length>1?args[1]:"TestResults");Directory.CreateDirectory(output);
var results=new List<object>();int passed=0,failed=0;var clock=Stopwatch.StartNew();
void Check(bool condition,string message="Assertion failed"){if(!condition)throw new Exception(message);}
void Near(double actual,double expected){Check(Math.Abs(actual-expected)<1e-9,$"Expected {expected}, got {actual}");}
void Throws(Action action){bool threw=false;try{action();}catch{threw=true;}Check(threw,"Expected rejection");}
void Test(string id,Action body){try{body();passed++;results.Add(new{id,passed=true});}catch(Exception e){failed++;results.Add(new{id,passed=false,error=e.Message});Console.WriteLine("FAIL "+id+": "+e.Message);}}
Database Fresh()=>Database.Load(Path.Combine(root,"Data"));
var db=Fresh();DataSchema.WriteCatalog(Path.Combine(root,"Data","Schemas"));
Database Fixture(int ownPower=20,int foePower=1,int coins=1){var a=new SkillDef{Id="hit",Name="Hit",BasePower=ownPower,Coins=Enumerable.Range(0,coins).Select(_=>new CoinDef()).ToList()};var e=new SkillDef{Id="enemyhit",Name="Enemy",BasePower=foePower,Coins=[new()]};var d=Fresh();d.Skills.Add(a);d.Skills.Add(e);d.Characters=[new(){Id="test",Name="Tester",MaxHp=1000,MinSpeed=7,MaxSpeed=7,Skills=["hit","guard","evade","counter"],Level=5}];d.Enemies=[new(){Id="dummy",Name="Dummy",MaxHp=1000,MinSpeed=1,MaxSpeed=1,Skills=["enemyhit"],Pattern=["enemyhit"],Level=5}];d.Encounters=[new(){Id="test",Name="Test",Waves=[["dummy"]]}];return d;}
BattleSession Session(Database d)=>new(d,"test",["test"],7);
ActionPlan Plan(BattleSession s,string skill="hit",bool clash=true)=>new(){ActorId="a_test",SkillId=skill,TargetId=s.State.Units.First(x=>!x.Ally).Id,TargetActionId=clash?(s.State.EnemyPlans.FirstOrDefault()?.Id??""):"none"};
Test("DATA-valid-reference-integrity",()=>db.Validate());
Test("SCHEMA-required-and-enum-and-unknown",()=>{foreach(var json in new[]{"[{\"Id\":\"a\"}]","[{\"Id\":\"a\",\"Name\":\"A\",\"BasePower\":1,\"Coins\":[{\"Power\":1}],\"Kind\":\"BAD\"}]","[{\"Id\":\"a\",\"Name\":\"A\",\"BasePower\":1,\"Coins\":[{\"Power\":1}],\"Typo\":2}]"}){using var doc=JsonDocument.Parse(json);Throws(()=>DataSchema.Validate<List<SkillDef>>(doc.RootElement));}});
Test("UNLOCK-special-level-gate",()=>{var s=new BattleSession(db,"training",["mara"],7);Check(!s.Available(s.Unit("a_mara")).Any(x=>x.Kind==SkillKind.Limit));s.Unit("a_mara").Level=6;Check(s.Available(s.Unit("a_mara")).Any(x=>x.Kind==SkillKind.Limit));});
Test("LIMIT-resource-and-SP-cost-before-roll",()=>{var d=Fixture();d.Skills.Add(new(){Id="limit",Name="Limit",Kind=SkillKind.Limit,Affinity=Affinity.Ember,BasePower=30,ResourceCost=3,SanityCost=15,Coins=[new()]});d.Characters[0].Skills.Add("limit");var s=Session(d);s.State.Resources[Affinity.Ember]=3;var e=s.ResolveRound([Plan(s,"limit")]).ToList();Check(s.State.Resources[Affinity.Ember]==0);Check(s.Unit("a_test").Sanity==-5);Check(e.FindIndex(x=>x.Kind=="SanityChanged")<e.FindIndex(x=>x.Kind=="CoinRolled"));});
Test("LIMIT-shared-budget-rejected-atomically",()=>{var d=Fixture();d.Skills.Add(new(){Id="limit",Kind=SkillKind.Limit,ResourceCost=3,Coins=[new()]});d.Characters[0].Skills.Add("limit");d.Characters.Add(new(){Id="test2",Name="Second",MaxHp=100,Skills=["hit","limit"]});var s=new BattleSession(d,"test",["test","test2"],7);s.State.Resources[Affinity.Ember]=3;var first=Plan(s,"limit");var second=Plan(s,"limit");second.ActorId="a_test2";Throws(()=>s.ResolveRound([first,second]));Check(s.State.Phase==BattlePhase.Planning&&s.State.Resources[Affinity.Ember]==3);});
Test("EFFECT-hooks-and-passive-round-end",()=>{var d=Fixture(20,1,2);d.Skill("hit").Effects=[new(){Trigger="ClashStart",Target="Self",Status=StatusKind.Charge,Potency=2,Count=1},new(){Trigger="BeforeRoll",Target="Self",Operation="Sanity",Potency=1}];d.Characters[0].Passives=[new(){Trigger="RoundEnd",Target="Self",Operation="Sanity",Potency=2}];var s=Session(d);s.ResolveRound([Plan(s)]);Check(s.Unit("a_test").Potency(StatusKind.Charge)==2);Check(s.Unit("a_test").Sanity==15);});
Test("AI-status-priority",()=>{var s=new BattleSession(db,"training",["mara","iria","nox"],2);s.AddStatus(s.Unit("a_mara"),StatusKind.Rupture,3,3);s.Unit("a_nox").Hp=1;s.StartRound();Check(s.State.EnemyPlans.First(p=>s.Unit(p.ActorId).DefinitionId=="wisp").TargetId=="a_mara");});
Test("CAMPAIGN-seeded-random-encounter",()=>{var a=Campaign.New(db,42);var b=Campaign.New(db,42);a.CurrentNode=b.CurrentNode="ruins";var aa=Campaign.BeginBattle(db,a);var bb=Campaign.BeginBattle(db,b);Check(aa.State.EncounterId==bb.State.EncounterId);Check(db.Nodes.First(n=>n.Id=="ruins").EncounterPool.Contains(aa.State.EncounterId));});
Test("DATA-reject-empty-coins",()=>{var d=Fresh();d.Skills[0].Coins=[];Throws(d.Validate);});
Test("DATA-reject-duplicate-ID",()=>{var d=Fresh();d.Characters[1].Id=d.Characters[0].Id;Throws(d.Validate);});
Test("DATA-reject-bad-edge",()=>{var d=Fresh();d.Nodes[0].Next=["missing"];Throws(d.Validate);});
Test("DATA-reject-unknown-effect",()=>{var d=Fresh();d.Skills[0].Effects[0].Trigger="Typo";Throws(d.Validate);});
Test("WFORM-T006-SP-properties",()=>{for(int i=-45;i<=45;i++){Check(RulesMath.Heads(i)>=.05&&RulesMath.Heads(i)<=.95);if(i<45)Near(RulesMath.Heads(i+1)-RulesMath.Heads(i),.01);}Near(RulesMath.Heads(-99),.05);Near(RulesMath.Heads(99),.95);});
// Reuse bounded arithmetic oracles; do not turn unresolved probes into guessed tests.
var reference=Path.Combine(root,"..","limbus-analysis","MASTER_RECONSTRUCTION","18_WIKI_BEHAVIORAL_TESTS.json");
var selected=new HashSet<string>();
if(File.Exists(reference)){
    using var suite=JsonDocument.Parse(File.ReadAllText(reference));
    foreach(var item in suite.RootElement.GetProperty("tests").EnumerateArray()){
        var id=item.GetProperty("id").GetString()!;if(!id.StartsWith("WFORM-T"))continue;var expected=item.GetProperty("expected_from_documentation");if(expected.ValueKind==JsonValueKind.Null)continue;var input=item.GetProperty("inputs");Action? run=null;
        if(expected.TryGetProperty("heads_probability",out var heads)){int sp=input.GetProperty("SP").GetInt32();double want=heads.GetDouble();run=()=>Near(RulesMath.Heads(sp),want);}
        else if(expected.TryGetProperty("static_resistance_contribution",out var resist)){double raw=input.GetProperty("raw_resistance").GetDouble(),want=resist.GetDouble();run=()=>Near(RulesMath.Resistance(raw),want);}
        else if(expected.TryGetProperty("static_contribution_exact",out var level)){int delta=input.GetProperty("offense_minus_defense").GetInt32();var parts=level.GetString()!.Split('/');double want=double.Parse(parts[0],System.Globalization.CultureInfo.InvariantCulture)/(parts.Length>1?double.Parse(parts[1],System.Globalization.CultureInfo.InvariantCulture):1);run=()=>Near(RulesMath.LevelModifier(delta),want);}
        else if(expected.TryGetProperty("crit_probability",out var crit)){int potency=input.GetProperty("potency").GetInt32();double want=crit.GetDouble();run=()=>Near(RulesMath.Critical(potency),want);}
        if(run is not null){selected.Add(id);Test(id,run);}
    }
}
Test("WFORM-T021-full-precision-level",()=>Check(RulesMath.Damage(1000,1,1,3,0,false).Damage==1107));
Test("WFORM-T022-static-critical-dynamic",()=>Check(RulesMath.Damage(100,1,1,0,0,true,.2).Damage==144));
Test("WFORM-T023-critical-is-additive",()=>Check(RulesMath.Damage(100,2,1,0,0,true).Damage==220));
Test("WFORM-T024-stagger-replaces",()=>Check(RulesMath.Damage(100,2,1,0,0,false,0,1).Damage==200));
Test("WFORM-T025-seven-clashes",()=>Near(RulesMath.Damage(100,1,1,0,7,false).Static,.21));
Test("WFORM-T028-minimum-example",()=>Check(RulesMath.Damage(40,0,0,0,0,false).Damage==2));
Test("CLASH-offense-level-boundaries",()=>{foreach(var (d,want) in new[]{(-3,0),(2,0),(3,1),(5,1),(6,2)})Check(RulesMath.ClashBonus(d)==want);});
Test("RESONANCE-normal-and-absolute",()=>{Check(RulesMath.Resonance([Affinity.Ember,Affinity.Ember,Affinity.Ember]).SequenceEqual(new[]{3,3,3}));Check(RulesMath.Resonance([Affinity.Ember,null,Affinity.Ember]).SequenceEqual(new[]{0,0,1}));Check(RulesMath.Resonance([Affinity.Ember,Affinity.Tide,Affinity.Ember,Affinity.Ember]).SequenceEqual(new[]{0,0,1,3}));});
Test("RNG-seed-reproducibility-and-range",()=>{var a=new SeededRandom(123);var b=new SeededRandom(123);for(int i=0;i<10000;i++){double x=a.Next();Near(x,b.Next());Check(x>=0&&x<1);}});
Test("COINS-positive-negative-independent-forecast",()=>{var a=new SkillDef{BasePower=7,Coins=[new(){Power=3},new(){Power=3},new(){Power=3}]};var b=new SkillDef{BasePower=10,Coins=[new()]};Near(RulesMath.ExchangeOdds(a,0,b,0),.5);a.BasePower=16;foreach(var c in a.Coins)c.Power=-3;Near(RulesMath.ExchangeOdds(a,0,b,0),.5);});
Test("CLASH-removal-and-order",()=>{var s=Session(Fixture(20,1,3));var events=s.ResolveRound([Plan(s)]).ToList();Check(events.Count(e=>e.Kind=="ClashRoundResolved")==1);Check(events.Count(e=>e.Kind=="DamageApplied")==3);Check(events.FindIndex(e=>e.Kind=="ClashWon")<events.FindIndex(e=>e.Kind=="DamageApplied"));Check(events.FindIndex(e=>e.Kind=="RoundFinished")<events.FindIndex(e=>e.Kind=="RoundStarted"));});
Test("CLASH-ties-bounded",()=>{var s=Session(Fixture(10,10));var events=s.ResolveRound([Plan(s)]);Check(events.Count(e=>e.Kind=="ClashRoundResolved")==99);Check(events.Any(e=>e.Kind=="ClashDraw"));Check(!events.Any(e=>e.Kind=="DamageApplied"));});
Test("CLASH-unbreakable-retaliates",()=>{var d=Fixture(20,1);d.Skill("enemyhit").Coins[0].Unbreakable=true;var s=Session(d);Check(s.ResolveRound([Plan(s)]).Any(e=>e.Kind=="UnbreakableRetaliation"));});
Test("CLASH-excision-removes-unbreakable",()=>{var d=Fixture(20,1);d.Skill("enemyhit").Coins[0].Unbreakable=true;d.Skill("hit").Coins[0].Excision=true;var s=Session(d);Check(!s.ResolveRound([Plan(s)]).Any(e=>e.Kind=="UnbreakableRetaliation"));});
Test("DEFENSE-unused-has-no-resource",()=>{var s=Session(Fixture());s.State.EnemyPlans[0].SkillId="guard";s.ResolveRound([Plan(s,"guard")]);Check(s.State.Resources.Values.Sum()==0);});
Test("DEFENSE-evade-tie-repeats-OnUse-once",()=>{var d=Fixture(20,10);d.Skill("enemyhit").Coins=[new(),new(),new()];d.Skill("evade").BasePower=10;d.Skill("evade").Coins=[new()];var s=Session(d);var events=s.ResolveRound([Plan(s,"evade")]);Check(events.Count(e=>e.Kind=="Evaded")==3);Check(events.Count(e=>e.Kind=="SkillUsed"&&e.Actor=="a_test")==1);Check(s.State.Resources.Values.Sum()==1);});
Test("DEFENSE-failed-evade-resource-zero",()=>{var d=Fixture(20,10);d.Skill("evade").BasePower=9;d.Skill("evade").Coins=[new()];var s=Session(d);s.ResolveRound([Plan(s,"evade")]);Check(s.State.Resources.Values.Sum()==0);});
Test("DEFENSE-guard-absorbs-and-counter-order",()=>{var d=Fixture(20,10);d.Skill("guard").BasePower=50;d.Skill("guard").Coins=[new()];var s=Session(d);s.ResolveRound([Plan(s,"guard")]);Check(s.Unit("a_test").Hp==1000);s=Session(d);var e=s.ResolveRound([Plan(s,"counter")]).ToList();Check(e.FindIndex(x=>x.Kind=="SkillEnded"&&x.Actor!="a_test")<e.FindIndex(x=>x.Kind=="SkillUsed"&&x.Actor=="a_test"));});
Test("STATUS-burn-at-end-fixed",()=>{var s=Session(Fixture());var enemy=s.State.Units.First(x=>!x.Ally);s.AddStatus(enemy,StatusKind.Burn,7,2);var events=s.ResolveRound([Plan(s)]);Check(events.Any(e=>e.Kind=="StatusDamage"&&e.Text.StartsWith("Burn")&&e.Amount==7));Check(enemy.Count(StatusKind.Burn)==1);});
Test("STATUS-bleed-once-per-clash-exchange",()=>{var s=Session(Fixture(20,1,3));s.AddStatus(s.Unit("a_test"),StatusKind.Bleed,2,9);s.ResolveRound([Plan(s)]);Check(s.Unit("a_test").Count(StatusKind.Bleed)==5);});
Test("STATUS-rupture-per-hit",()=>{var s=Session(Fixture(20,1,3));var e=s.State.Units.First(x=>!x.Ally);s.AddStatus(e,StatusKind.Rupture,4,5);var events=s.ResolveRound([Plan(s)]);Check(events.Count(x=>x.Kind=="StatusDamage"&&x.Text.StartsWith("Rupture"))==3);Check(e.Count(StatusKind.Rupture)==2);});
Test("STATUS-sinking-SP-and-poise-consumption",()=>{var d=Fixture(20,1);d.Enemies[0].HasSanity=true;var s=Session(d);var e=s.State.Units.First(x=>!x.Ally);s.AddStatus(e,StatusKind.Sinking,8,2);s.AddStatus(s.Unit("a_test"),StatusKind.Poise,20,3);s.ResolveRound([Plan(s)]);Check(e.Sanity==-8);Check(s.Unit("a_test").Count(StatusKind.Poise)==1);});
Test("STATUS-charge-retains-high-potency",()=>{var s=Session(Fixture());s.AddStatus(s.Unit("a_test"),StatusKind.Charge,2,1);s.ResolveRound([Plan(s)]);Check(s.Unit("a_test").Statuses.ContainsKey(StatusKind.Charge));Check(s.Unit("a_test").Count(StatusKind.Charge)==0);});
Test("STATUS-paralyze-preserves-random-face",()=>{var d=Fixture();d.Skill("hit").Coins[0].Power=5;var s=Session(d);s.AddStatus(s.Unit("a_test"),StatusKind.Paralyze,1,3);var e=s.ResolveRound([Plan(s)]);Check(e.Where(x=>x.Kind=="CoinRolled"&&x.Actor=="a_test").All(x=>x.Amount==20));Check(s.Unit("a_test").Count(StatusKind.Paralyze)==0);});
Test("STAGGER-threshold-breaks-once",()=>{var s=Session(Fixture(360,1));var e=s.State.Units.First(x=>!x.Ally);s.ResolveRound([Plan(s)]);Check(e.BrokenThresholds.Contains(0));e.Hp=1000;e.StaggerLevel=0;e.StaggerThroughRound=0;s.ResolveRound([Plan(s)]);Check(e.BrokenThresholds.Count(x=>x==0)==1);Check(!s.Events.Any(x=>x.Kind=="UnitStaggered"));});
Test("STATUS-tremor-raises-persistent-threshold",()=>{var d=Fixture(2,1);d.Skill("hit").Effects=[new(){Operation="Burst",Trigger="OnHit"}];var s=Session(d);var e=s.State.Units.First(x=>!x.Ally);s.AddStatus(e,StatusKind.Tremor,99,2);s.ResolveRound([Plan(s)]);Check(e.ThresholdBonuses[0]==99);});
Test("EFFECT-self-OnHit-on-kill",()=>{var d=Fixture(2000,1);d.Skill("hit").Effects=[new(){Trigger="OnHit",Target="Self",Status=StatusKind.Poise,Potency=2,Count=3}];var s=Session(d);s.ResolveRound([Plan(s)]);Check(s.Unit("a_test").Potency(StatusKind.Poise)==2);Check(s.State.Phase==BattlePhase.Won);});
Test("VALIDATION-invalid-target-is-atomic",()=>{var s=Session(Fixture());var a=Plan(s);a.TargetId="bad";Throws(()=>s.ResolveRound([a]));Check(s.State.Phase==BattlePhase.Planning);});
Test("VALIDATION-missing-and-extra-actors",()=>{var s=Session(Fixture());Throws(()=>s.ResolveRound([]));var a=Plan(s);a.ActorId="enemy";Throws(()=>s.ResolveRound([a]));});
Test("STATE-resolution-phase-guard",()=>{var s=Session(Fixture(2000,1));s.ResolveRound([Plan(s)]);Throws(()=>s.ResolveRound([]));});
Test("TARGET-faster-redirect",()=>{var s=new BattleSession(db,"training",["mara","iria","nox"],2);var a=s.State.Units.First(x=>x.Ally);var intent=s.State.EnemyPlans[0];intent.TargetId="a_iria";a.Speed=20;s.Unit(intent.ActorId).Speed=1;var plans=s.AutoPlan().ToList();plans[0].TargetId=intent.ActorId;plans[0].TargetActionId=intent.Id;Check(s.ResolveRound(plans).Any(x=>x.Kind=="TargetRedirected"));});
Test("AI-hunter-lowest-HP-and-phase",()=>{var s=new BattleSession(db,"training",["mara","iria","nox"],2);s.Unit("a_nox").Hp=1;foreach(var e in s.State.Units.Where(x=>!x.Ally))e.Hp=e.MaxHp/2;s.StartRound();var hunter=s.State.EnemyPlans.First(p=>s.Unit(p.ActorId).DefinitionId=="wisp");Check(hunter.TargetId=="a_nox");Check(s.State.Units.Where(x=>!x.Ally).All(x=>x.PhaseTwo));});
Test("SAVE-active-battle-replay-exact",()=>{var c=Campaign.New(db);var s=Campaign.BeginBattle(db,c);c.ActiveBattle=s.CloneState();var repo=new SaveRepository(Path.Combine(output,"test-save.json"));repo.Save(c);var restored=Campaign.BeginBattle(db,repo.Load(db));s.ResolveRound(s.AutoPlan());restored.ResolveRound(restored.AutoPlan());Check(JsonSerializer.Serialize(s.CloneState(),Threadbound.Core.Json.Options)==JsonSerializer.Serialize(restored.CloneState(),Threadbound.Core.Json.Options));});
Test("SAVE-reject-corrupt-and-version",()=>{var repo=new SaveRepository(Path.Combine(output,"test-corrupt.json"));repo.Save(Campaign.New(db));File.WriteAllText(repo.Path,File.ReadAllText(repo.Path).Replace("2048","2049"));Throws(()=>repo.Load(db));repo.Save(Campaign.New(db));File.WriteAllText(repo.Path,File.ReadAllText(repo.Path).Replace("\"Version\": 1","\"Version\": 2"));Throws(()=>repo.Load(db));});
Test("CAMPAIGN-shop-inventory-rest-upgrade",()=>{var c=Campaign.New(db);Check(Campaign.BuyTonic(c));Check(c.Money==15&&c.Inventory["tonic"]==3);c.Agents["mara"].Hp=1;Check(Campaign.UseTonic(db,c,"mara"));Check(c.Agents["mara"].Hp==41);c.Money=100;Check(Campaign.Upgrade(db,c,"mara"));Check(c.SkillUpgrades["mara1"]==1);Campaign.Rest(db,c);Check(c.Agents["mara"].Hp==db.Unit("mara").MaxHp);Throws(()=>Campaign.CompleteNode(db,c,"exit"));});
Test("CAMPAIGN-complete-rest-route",()=>{var c=Campaign.New(db);for(int step=0;step<20&&!c.Completed;step++){var n=db.Nodes.First(x=>x.Id==c.CurrentNode);if(n.Kind=="Battle"){var s=Campaign.BeginBattle(db,c);for(int r=0;r<100&&s.State.Phase==BattlePhase.Planning;r++)s.ResolveRound(s.AutoPlan());Check(s.State.Phase==BattlePhase.Won,"Campaign lost "+n.Id);Campaign.CommitVictory(db,c,s);}else{if(n.Kind is "Rest" or "Relic")Campaign.Rest(db,c);if(n.Kind=="Relic")c.HasRelic=true;Campaign.CompleteNode(db,c,n.Kind=="Event"?"rest":null);}}Check(c.Completed&&c.ClearedEncounters==3);});
for(uint seed=1;seed<=100;seed++){uint captured=seed;Test("PROPERTY-battle-seed-"+seed,()=>{var a=new BattleSession(db,"training",["mara","iria","nox"],captured);var b=new BattleSession(db,"training",["mara","iria","nox"],captured);for(int r=0;r<80&&a.State.Phase==BattlePhase.Planning;r++){a.ResolveRound(a.AutoPlan());b.ResolveRound(b.AutoPlan());Check(JsonSerializer.Serialize(a.CloneState(),Threadbound.Core.Json.Options)==JsonSerializer.Serialize(b.CloneState(),Threadbound.Core.Json.Options));Check(a.State.Units.All(u=>u.Hp>=0&&u.Hp<=u.MaxHp&&u.Sanity is >=-45 and <=45&&u.Statuses.Values.All(s=>s.Potency>=0&&s.Count>=0)));}Check(a.State.Phase is BattlePhase.Won or BattlePhase.Lost,"Battle stalled");});}
Test("CLASH-TIMELINE-schema-roundtrip",()=>{
    var tl=new Threadbound.Core.Duel.ClashTimeline(
        "turn_01_clash_01",0f,"char_a","char_b",
        [new Threadbound.Core.Duel.ClashExchangeRecord(0,
            new Threadbound.Core.Duel.ClashCoinAnim(true,14,"punch_right",12f,4),
            new Threadbound.Core.Duel.ClashCoinAnim(false,9,"guard_high",12f,3),
            "char_a","char_b",95,1.28f,48,"clash_spark_heavy")],
        [new Threadbound.Core.Duel.UnopposedHitRecord(0,"char_a","uppercut",14f,5,24,true,130,1.42f,72,"impact_slash_crit")]
    );
    string json=tl.ToJson();
    Check(json.Contains("\"clash_id\"")&&json.Contains("\"exchanges\"")&&json.Contains("\"unopposed_hits\"")&&json.Contains("\"impact_frame\"")&&json.Contains("\"vfx_preset\""),"Schema keys match contract");
    var back=Threadbound.Core.Duel.ClashTimeline.FromJson(json);
    Check(back.ClashId=="turn_01_clash_01"&&back.Exchanges.Count==1&&back.UnopposedHits.Count==1);
    Check(Math.Abs(back.Exchanges[0].AttackerCoin!.LeadTimeSeconds-(4f/12f))<1e-5f);
    Check(back.UnopposedHits[0].Damage==24&&back.UnopposedHits[0].IsStagger&&back.UnopposedHits[0].FrameMarginPx==72);
});
Test("CLASH-TIMELINE-builder-from-duel-v2",()=>{
    var cat=Threadbound.Core.Duel.DuelCatalog.Load(Path.Combine(root,"Game","Resources","Data","Duel","duel.json"));
    cat.Policy="threadbound-v2";
    var duelA=new Threadbound.Core.Duel.DuelSession(cat,77);
    var duelB=new Threadbound.Core.Duel.DuelSession(cat,77);
    var cA=duelA.Snapshot().V2!.Player.Cards.First(c=>c.State==Threadbound.Core.Duel.CardZone.HAND).Id;
    var cB=duelB.Snapshot().V2!.Player.Cards.First(c=>c.State==Threadbound.Core.Duel.CardZone.HAND).Id;
    duelA.SelectCards("player",[cA]);duelB.SelectCards("player",[cB]);
    var evA=duelA.ResolveSelected();var evB=duelB.ResolveSelected();
    var tlA=Threadbound.Core.Duel.ClashTimelineBuilder.Build("turn_01_clash_01",720f,"player","enemy",evA);
    var tlB=Threadbound.Core.Duel.ClashTimelineBuilder.Build("turn_01_clash_01",720f,"player","enemy",evB);
    Check(tlA.ToJson()==tlB.ToJson(),"ClashTimelineBuilder must be bit-for-bit deterministic");
    Check(tlA.Exchanges.Count>0,"Expected clash exchanges");
    Check(tlA.UnopposedHits.Count>0,"Expected unopposed hits");
    Check(tlA.UnopposedHits[^1].FrameMarginPx==72&&tlA.UnopposedHits[^1].CameraZoom>=1.42f,"Final hit tightens frame and zoom");
});
Test("MULTIHIT-impact-frames-and-vfx-layer-schema",()=>{
    var anim=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_multi",
        ["impact_frame"]=-1,
        ["frames"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{["id"]="f0",["sprite"]="res://Art/a.png",["duration_ms"]=100},
            new System.Text.Json.Nodes.JsonObject{["id"]="f1",["sprite"]="res://Art/b.png",["duration_ms"]=100},
            new System.Text.Json.Nodes.JsonObject{["id"]="f2",["sprite"]="res://Art/c.png",["duration_ms"]=100},
            new System.Text.Json.Nodes.JsonObject{["id"]="f3",["sprite"]="res://Art/d.png",["duration_ms"]=100}
        )
    };
    Threadbound.Presentation.CharacterAnimationProfile.Configure(anim);
    Check(Threadbound.Presentation.CharacterAnimationProfile.ToggleImpactFrame(anim,1));
    Check(Threadbound.Presentation.CharacterAnimationProfile.ToggleImpactFrame(anim,3));
    Check(Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(anim).SequenceEqual([1,3]));
    Check((anim["impact_frame"]?.GetValue<int>()??-1)==1);
    Threadbound.Presentation.CharacterAnimationProfile.Move(anim,1,0);
    Check(Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(anim).SequenceEqual([0,3]),"Move preserves multi-hit IDs");
    Threadbound.Presentation.CharacterAnimationProfile.Remove(anim,1);
    Check(Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(anim).SequenceEqual([0,2]),"Remove shifts subsequent multi-hit IDs");
    var plan=new Threadbound.Presentation.AnimationUsagePlan(anim);
    Check(plan.ImpactFrames.SequenceEqual([0,2]));

    var vfx=Threadbound.Presentation.FrameVfxDefinition.Create("res://Resources/Vfx/Frames/explosions_compact-fiery-pop/000.png",120,240,1.5,0.8,0.9,1,"add",-15);
    Check(!Threadbound.Presentation.FrameVfxDefinition.Validate(vfx).Any());
    var resolved=Threadbound.Presentation.FrameVfxDefinition.Resolve(vfx,0,0);
    Near(resolved.X,120);Near(resolved.Y,240);Near(resolved.ScaleX,1.5);Near(resolved.ScaleY,0.8);Check(resolved.Blend=="add"&&resolved.Order==1);
    anim["frames"]![0]!["vfx"]=new System.Text.Json.Nodes.JsonArray(vfx);
    int dupIdx=Threadbound.Presentation.CharacterAnimationProfile.Duplicate(anim,0);
    Check(dupIdx==1&&anim["frames"]![1]!["vfx"]![0]!["id"]?.ToString()!=vfx["id"]?.ToString());

    var f0=anim["frames"]![0]!.AsObject();
    Threadbound.Presentation.CharacterAnimationProfile.SetFrameSound(f0,"both","res://clash_shared.wav");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(f0,"clash")=="res://clash_shared.wav");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(f0,"damage")=="res://clash_shared.wav");
    Threadbound.Presentation.CharacterAnimationProfile.SetFrameSound(f0,"damage","res://dmg_crit.wav");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(f0,"clash")=="res://clash_shared.wav");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(f0,"damage")=="res://dmg_crit.wav");
    Threadbound.Presentation.CharacterAnimationProfile.ClearFrameSound(f0,"clash");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(f0,"clash")=="");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(f0,"damage")=="res://dmg_crit.wav");

    var doc=new System.Text.Json.Nodes.JsonObject{["animations"]=new System.Text.Json.Nodes.JsonArray(anim),["skills"]=new System.Text.Json.Nodes.JsonArray()};
    Check(Threadbound.Presentation.CharacterAnimationProfile.Validate(doc).Count==0);
});
SkillLightTests.Run(Test,Check,Near,Throws,output);
CombatMosaicTests.Run(Test,Check,Near,Throws);
Test("NAMED-fight-sounds-and-lit-downward-defaults",()=>{
    foreach(var (pid,_) in Threadbound.Presentation.DuelLitAtmosphere.Presets){
        var atm=Threadbound.Presentation.DuelLitAtmosphere.Preset(pid);
        Check(atm.DirectionalAngleDeg>0f&&atm.DirectionalAngleDeg<=180f,$"Preset {pid} directional angle {atm.DirectionalAngleDeg} should cast light downward");
    }
    var robotDoc=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root,"Game","CharacterLibrary","brawler_robot.json")))!.AsObject();
    var repDoc=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(root,"Game","CharacterLibrary","paladino_duelo.json")))!.AsObject();
    Check(Threadbound.Presentation.CharacterAnimationProfile.Validate(repDoc).Count==0,"Brawler Replicant animations valid after sound cleanup");
    var repTails=Threadbound.Presentation.CharacterAnimationProfile.Animation(repDoc,"heavy_blow_c1_tails");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(repTails["frames"]![3],"clash").EndsWith("/soco.wav"));
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(repTails["frames"]![3],"damage").EndsWith("/soco.wav"));
    var repVic=Threadbound.Presentation.CharacterAnimationProfile.Animation(repDoc,"victory_451262154e2a");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(repVic["frames"]![2],"clash").EndsWith("/socoForte2.wav"));
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(repVic["frames"]![2],"damage").EndsWith("/socoForte2.wav"));
    var robotC1=Threadbound.Presentation.CharacterAnimationProfile.Animation(robotDoc,"anim_ce47a6348ea4");
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(robotC1["frames"]![0],"clash").EndsWith(".wav"));
    Check(Threadbound.Presentation.CharacterAnimationProfile.FrameSound(robotC1["frames"]![1],"clash").EndsWith(".wav"));
});
Test("COIN-tails-one-way-mirror-to-heads-and-victory",()=>{
    var tails=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_tails_1",
        ["name"]="Coroa ataque",
        ["impact_frame"]=1,
        ["frames"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{["id"]="f_t0",["sprite"]="res://tails_0.png",["duration_ms"]=90},
            new System.Text.Json.Nodes.JsonObject{["id"]="f_t1",["sprite"]="res://tails_1.png",["duration_ms"]=140,["contacts"]=new System.Text.Json.Nodes.JsonObject{["offense"]=new System.Text.Json.Nodes.JsonObject{["x"]=111,["y"]=222,["radius"]=10}}}
        )
    };
    var destroyed=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_def_1",
        ["name"]="Derrota defesa",
        ["frames"]=new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject{["id"]="f_d0",["sprite"]="res://def_0.png",["duration_ms"]=120})
    };
    var sharedOtherCoinAnim=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_shared",
        ["name"]="Compartilhada",
        ["frames"]=new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject{["id"]="f_s0",["sprite"]="res://other.png",["duration_ms"]=100})
    };
    var coin1=new System.Text.Json.Nodes.JsonObject{
        ["heads"]="anim_shared",
        ["tails"]="anim_tails_1",
        ["victory"]="anim_tails_1",
        ["destroyed"]="anim_def_1",
        ["tails_timing"]=new System.Text.Json.Nodes.JsonObject{["duration_seconds"]=0.31,["impact_frame"]=1}
    };
    var coin2=new System.Text.Json.Nodes.JsonObject{
        ["heads"]="anim_shared",
        ["tails"]="anim_shared"
    };
    var doc=new System.Text.Json.Nodes.JsonObject{
        ["idle_animation"]="anim_def_1",
        ["animations"]=new System.Text.Json.Nodes.JsonArray(tails,destroyed,sharedOtherCoinAnim),
        ["skills"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{
                ["id"]="sk1",
                ["coins"]=new System.Text.Json.Nodes.JsonArray(coin1,coin2)
            }
        )
    };
    Threadbound.Presentation.CharacterAnimationProfile.MirrorCoinTailsToHeadsAndVictory(doc,coin1);
    string headsId=coin1["heads"]!.GetValue<string>();
    string tailsId=coin1["tails"]!.GetValue<string>();
    string victoryId=coin1["victory"]!.GetValue<string>();
    Check(headsId!=tailsId&&victoryId!=tailsId&&headsId!=victoryId,"Three distinct IDs created for tails, heads and victory");
    Check(headsId!="anim_shared"&&coin2["heads"]!.GetValue<string>()=="anim_shared","Shared animation on other coin preserved");
    Check(sharedOtherCoinAnim["frames"]![0]!["sprite"]!.GetValue<string>()=="res://other.png","Other coin sprites untouched");
    Check(coin1["destroyed"]!.GetValue<string>()=="anim_def_1"&&destroyed["frames"]![0]!["sprite"]!.GetValue<string>()=="res://def_0.png","Destroyed untouched");
    var headsAnim=Threadbound.Presentation.CharacterAnimationProfile.Animation(doc,headsId);
    var victoryAnim=Threadbound.Presentation.CharacterAnimationProfile.Animation(doc,victoryId);
    Check(headsAnim["frames"]![0]!["sprite"]!.GetValue<string>()=="res://tails_0.png"&&headsAnim["frames"]![1]!["contacts"]!["offense"]!["x"]!.GetValue<int>()==111);
    Check(victoryAnim["frames"]![0]!["sprite"]!.GetValue<string>()=="res://tails_0.png"&&victoryAnim["frames"]![1]!["duration_ms"]!.GetValue<int>()==140);
    Check(coin1["heads_timing"]!["duration_seconds"]!.GetValue<double>()==0.31&&coin1["victory_timing"]!["duration_seconds"]!.GetValue<double>()==0.31);

    headsAnim["frames"]![0]!["sprite"]="res://only_heads.png";
    headsAnim["frames"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject{["id"]="f_h_extra",["sprite"]="res://extra_heads.png",["duration_ms"]=77});
    Check(tails["frames"]!.AsArray().Count==2&&tails["frames"]![0]!["sprite"]!.GetValue<string>()=="res://tails_0.png","Editing heads must not mutate tails");
    Check(victoryAnim["frames"]!.AsArray().Count==2&&victoryAnim["frames"]![0]!["sprite"]!.GetValue<string>()=="res://tails_0.png","Editing heads must not mutate victory");

    victoryAnim["frames"]![0]!["sprite"]="res://only_victory.png";
    victoryAnim["frames"]![1]!["duration_ms"]=555;
    Check(tails["frames"]![0]!["sprite"]!.GetValue<string>()=="res://tails_0.png"&&tails["frames"]![1]!["duration_ms"]!.GetValue<int>()==140,"Editing victory must not mutate tails");
    Check(headsAnim["frames"]![0]!["sprite"]!.GetValue<string>()=="res://only_heads.png","Editing victory must not mutate heads");
    Check(Threadbound.Presentation.CharacterAnimationProfile.Validate(doc).Count==0,"Document remains valid");
});
Test("COPY-COIN-ANIMATION-independent-deep-clone",()=>{
    var srcGhost=Threadbound.Presentation.AfterimageDefinition.Create("res://s0.png",0,128,128,.5,.85);
    var srcLight=Threadbound.Presentation.SkillLightDefinition.Create("impact_flash",64,64,85,128,128);
    var srcVfx=Threadbound.Presentation.FrameVfxDefinition.Create("res://v0.png",0,0);
    string origGhostId=srcGhost["id"]!.GetValue<string>();
    string origLightId=srcLight["id"]!.GetValue<string>();
    string origVfxId=srcVfx["id"]!.GetValue<string>();
    var src=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_src",
        ["name"]="Moeda Fonte",
        ["speed"]=1.5,
        ["impact_frame"]=1,
        ["impact_frames"]=new System.Text.Json.Nodes.JsonArray(1),
        ["start_frame"]=0,
        ["sound_frame"]=1,
        ["origin"]=new System.Text.Json.Nodes.JsonArray(0.45,0.82),
        ["director"]=new System.Text.Json.Nodes.JsonObject{
            ["version"]=1,
            ["exact_frames"]=true,
            ["events"]=new System.Text.Json.Nodes.JsonObject{
                ["impact"]=new System.Text.Json.Nodes.JsonObject{["frame"]="src_f1",["offset_ms"]=0}
            }
        },
        ["frames"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{
                ["id"]="src_f0",
                ["sprite"]="res://s0.png",
                ["duration_ms"]=85,
                ["ghosts"]=new System.Text.Json.Nodes.JsonArray(srcGhost),
                ["lights"]=new System.Text.Json.Nodes.JsonArray(srcLight),
                ["vfx"]=new System.Text.Json.Nodes.JsonArray(srcVfx)
            },
            new System.Text.Json.Nodes.JsonObject{
                ["id"]="src_f1",
                ["sprite"]="res://s1.png",
                ["duration_ms"]=130,
                ["sound"]="res://hit.wav",
                ["contacts"]=new System.Text.Json.Nodes.JsonObject{["offense"]=new System.Text.Json.Nodes.JsonObject{["x"]=200,["y"]=150,["radius"]=12}}
            }
        )
    };
    var dst=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_dst",
        ["name"]="Cara Destino",
        ["frames"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{["id"]="dst_f0",["sprite"]="",["duration_ms"]=120}
        )
    };
    var doc=new System.Text.Json.Nodes.JsonObject{
        ["id"]="char_test",
        ["animations"]=new System.Text.Json.Nodes.JsonArray(src,dst),
        ["skills"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{
                ["id"]="sk1",
                ["coins"]=new System.Text.Json.Nodes.JsonArray(
                    new System.Text.Json.Nodes.JsonObject{["heads"]="anim_dst",["tails"]="anim_src"}
                )
            }
        )
    };
    Threadbound.Presentation.CharacterAnimationProfile.CopyAnimationContent(src,dst);
    Check(dst["id"]!.GetValue<string>()=="anim_dst"&&dst["name"]!.GetValue<string>()=="Cara Destino","Target id and name preserved");
    var dstFrames=dst["frames"]!.AsArray();
    Check(dstFrames.Count==2&&dstFrames[0]!["sprite"]!.GetValue<string>()=="res://s0.png"&&dstFrames[1]!["sound"]!.GetValue<string>()=="res://hit.wav","Frames and audio copied");
    Check(dstFrames[1]!["contacts"]!["offense"]!["x"]!.GetValue<int>()==200,"Contacts copied");
    Check(dst["speed"]!.GetValue<double>()==1.5&&dst["impact_frame"]!.GetValue<int>()==1,"Timing and impact metadata copied");
    string dstF0Id=dstFrames[0]!["id"]!.GetValue<string>();
    string dstF1Id=dstFrames[1]!["id"]!.GetValue<string>();
    Check(dstF0Id.Length>0&&dstF0Id!="src_f0"&&dstF1Id!="src_f1"&&dstF0Id!=dstF1Id,"Fresh frame IDs generated");
    Check(dst["director"]!["events"]!["impact"]!["frame"]!.GetValue<string>()==dstF1Id,"Director event frame remapped to new ID");
    Check(dstFrames[0]!["ghosts"]![0]!["id"]!.GetValue<string>()!=origGhostId,"Ghost ID regenerated");
    Check(dstFrames[0]!["lights"]![0]!["id"]!.GetValue<string>()!=origLightId,"Light ID regenerated");
    Check(dstFrames[0]!["vfx"]![0]!["id"]!.GetValue<string>()!=origVfxId,"VFX ID regenerated");
    var validationErrors=Threadbound.Presentation.CharacterAnimationProfile.Validate(doc);
    Check(validationErrors.Count==0,"Document validates cleanly: "+string.Join(" | ",validationErrors));

    dstFrames[0]!["sprite"]="res://edited_dst.png";
    dst["speed"]=2.25;
    dstFrames.Add(new System.Text.Json.Nodes.JsonObject{["id"]="extra_dst",["sprite"]="res://extra.png",["duration_ms"]=90});
    Check(src["frames"]!.AsArray().Count==2&&src["frames"]![0]!["sprite"]!.GetValue<string>()=="res://s0.png"&&src["speed"]!.GetValue<double>()==1.5,"Mutating destination never affects source");
});
Test("IMPACT-unset-defaults-to-offense-frame-and-boundary-epsilon",()=>{
    var animContact=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_unset_contact",
        ["impact_frame"]=-1,
        ["frames"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{["id"]="f0",["sprite"]="res://p0.png",["duration_ms"]=400,["prep_point"]=true},
            new System.Text.Json.Nodes.JsonObject{["id"]="f1",["sprite"]="res://p1.png",["duration_ms"]=120,["contacts"]=new System.Text.Json.Nodes.JsonObject{["offense"]=new System.Text.Json.Nodes.JsonObject{["x"]=700,["y"]=180,["radius"]=8}}}
        )
    };
    Check(Threadbound.Presentation.CharacterAnimationProfile.DefaultImpactFrame(animContact)==1,"DefaultImpactFrame picks offense frame");
    Near(Threadbound.Presentation.CharacterAnimationProfile.EventTime(animContact,"impact"),400);
    var planContact=new Threadbound.Presentation.AnimationUsagePlan(animContact);
    Check(planContact.ImpactFrame==1,"AnimationUsagePlan uses offense frame when impact_frame=-1");
    Near(planContact.Contact,0.400);
    Check(planContact.FrameAtFraction((0.400-0.0002)/0.520)==1,"Float32 jitter at impact marker stays on impact frame 1");

    var animNoContacts=new System.Text.Json.Nodes.JsonObject{
        ["id"]="anim_unset_plain",
        ["impact_frame"]=-1,
        ["frames"]=new System.Text.Json.Nodes.JsonArray(
            new System.Text.Json.Nodes.JsonObject{["id"]="f0",["sprite"]="res://p0.png",["duration_ms"]=400},
            new System.Text.Json.Nodes.JsonObject{["id"]="f1",["sprite"]="res://p1.png",["duration_ms"]=120}
        )
    };
    Check(Threadbound.Presentation.CharacterAnimationProfile.DefaultImpactFrame(animNoContacts)==1,"2-frame animation without contacts defaults to frame 1 instead of prep frame 0");

    Threadbound.Presentation.CharacterAnimationProfile.Configure(animContact);
    Threadbound.Presentation.CharacterAnimationProfile.SetEvent(animContact,"impact",400);
    Threadbound.Presentation.CharacterAnimationProfile.ClearImpactFrames(animContact);
    Check(animContact["director"]?["events"]?["impact"] is null&&animContact["director"]?["events"]?["contact"] is null,"ClearImpactFrames removes stale director impact/contact events");

    var animData=JsonSerializer.Deserialize<Threadbound.Presentation.AnimationDefinitions>(
        File.ReadAllText(Path.Combine(root,"Game","Resources","Data","Animation","duel-animations.json")),
        Threadbound.Presentation.AnimationDefinitions.Json)!;
    var skillDef=animData.Skills.First();
    skillDef.Coins[0].Heads="clip_heads";
    skillDef.Coins[0].Tails="clip_tails";
    skillDef.Coins[0].Victory="clip_victory";
    var cat=Threadbound.Core.Duel.DuelCatalog.Load(Path.Combine(root,"Game","Resources","Data","Duel","duel.json"));
    cat.Policy="threadbound-v2";
    var session=new Threadbound.Core.Duel.DuelSession(cat,77);
    var firstCard=session.Snapshot().V2!.Player.Cards.First(c=>c.State==Threadbound.Core.Duel.CardZone.HAND).Id;
    session.SelectCards("player",[firstCard]);
    var events=session.ResolveSelected();
    var clashRoll=events.FirstOrDefault(e=>e.Kind=="CoinRolled"&&e.Actor=="player"&&e.Roll?.Phase=="Clash");
    if(clashRoll is not null){
        var coins=clashRoll.PlayerCoins.Select(c=>c with{Index=1}).ToArray();
        var tailsRoll=clashRoll with{
            Skill=skillDef.SkillId,
            Roll=clashRoll.Roll! with{Heads=false},
            PlayerCoins=coins,
            CoinId=coins[0].Id
        };
        var sel=new Threadbound.Presentation.ComboSequenceBuilder(animData).Select(tailsRoll,[]);
        Check(sel.Clip=="clip_tails","V2 Clash surviving COROA roll uses Tails clip timing instead of Victory clip");
    }
});
Test("V2-passive-activated-emits-visual-step-when-bound",()=>{
    var cat=Threadbound.Core.Duel.DuelCatalog.Load(Path.Combine(root,"Game","Resources","Data","Duel","duel.json"));
    cat.Policy="threadbound-v2";
    cat.Player.Sanity=45;
    cat.Player.Skills=["quick_cut"];
    cat.Player.Deck=[new(){Id="c1",SkillId="quick_cut"}];
    cat.Skills.First(s=>s.Id=="quick_cut").CoinCount=4;
    cat.Player.Passives=[new(){
        Id="card_passive_test_p1",
        Name="Nova passiva",
        Events=["COIN_HEADS"],
        Goal=4,
        Increment=1,
        Repeatable=true,
        Activation="Automatic",
        Consume=4,
        ConsumeOn="Activation",
        Actions=[new(){Operation="Shield",Target="Self",Amount=5,Duration="Turn"}]
    }];
    var session=new Threadbound.Core.Duel.DuelSession(cat,123,new AlwaysHeadsRandom());
    var firstCard=session.Snapshot().V2!.Player.Cards.First(c=>c.State==Threadbound.Core.Duel.CardZone.HAND).Id;
    session.SelectCards("player",[firstCard]);
    var events=session.ResolveSelected();
    var activated=events.FirstOrDefault(e=>e.Kind=="PassiveActivated"&&e.Actor=="player"&&e.Skill=="card_passive_test_p1");
    Check(activated is not null,"4 COIN_HEADS emits PassiveActivated with Skill == def.Id");
    Check(activated!.State.Player.Shield>=5,"Automatic passive grants Shield +5 at activation snapshot");

    var animData=JsonSerializer.Deserialize<Threadbound.Presentation.AnimationDefinitions>(
        File.ReadAllText(Path.Combine(root,"Game","Resources","Data","Animation","duel-animations.json")),
        Threadbound.Presentation.AnimationDefinitions.Json)!;
    var qAnim=animData.Skill("quick_cut");
    while(qAnim.Coins.Count<4){int idx=qAnim.Coins.Count+1;qAnim.Coins.Add(new(){OriginalIndex=idx,Heads=qAnim.Coins[0].Heads,Tails=qAnim.Coins[0].Tails,Victory=qAnim.Coins[0].Victory,Destroyed=qAnim.Coins[0].Destroyed});}
    var stepsNoClip=new Threadbound.Presentation.CoinAnimationDirector(animData).Build(events);
    Check(!stepsNoClip.Any(s=>s.Clip=="@passive"),"Without PassiveClips binding, PassiveActivated uses @instant");

    animData.PassiveClips["player:card_passive_test_p1"]=(1.2,0.48);
    var stepsWithClip=new Threadbound.Presentation.CoinAnimationDirector(animData).Build(events);
    var pStep=stepsWithClip.FirstOrDefault(s=>s.Clip=="@passive"&&s.Actor=="player"&&s.Skill=="card_passive_test_p1");
    Check(pStep is not null&&pStep.Section=="Passive","With PassiveClips binding, PassiveActivated builds @passive step");
    Near(pStep!.BeatDuration,1.2);
    Near(pStep.PassiveImpactSeconds,0.48);
    int pIdx=stepsWithClip.IndexOf(pStep);
    int lastClashIdx=stepsWithClip.FindLastIndex(s=>s.Section is "Clash" or "SimultaneousClash");
    int lastAttackIdx=stepsWithClip.FindLastIndex(s=>s.Section is "Attack" or "Finisher");
    Check(pIdx>lastClashIdx&&(lastAttackIdx<0||pIdx>lastAttackIdx),"@passive executes strictly after Clash and all surviving Damage-phase coins");
    Check(pStep.Markers.Count==0&&stepsWithClip.Any(s=>s.Clip=="@instant"&&s.Markers.TryGetValue("apply",out var evs)&&evs.Any(e=>e.Kind=="PassiveActivated")),"PassiveActivated state snapshot delivered monotonically via @instant");
});
Test("MOTION-TRAIL-deterministic-history-cap-and-decay", () => {
    var settings = new Threadbound.Presentation.MotionTrailSettings {
        Enabled = true,
        GhostCount = 4,
        SampleIntervalMs = 25f,
        MinSpeedPxPerSec = 200f,
        StartOpacity = 0.8f,
        EndOpacity = 0.2f,
        PixelSnap = true,
        PlayerColor = "#4fd1ff"
    };
    settings.Validate();

    static List<Threadbound.Presentation.MotionTrailGhost<string>> SimulateRun(Threadbound.Presentation.MotionTrailSettings cfg) {
        var trail = new Threadbound.Presentation.DeterministicMotionTrail<string>();
        double dt = 1.0 / 120.0;
        double clockSec = 0d;
        float x = 100.3f;
        for (int i = 0; i < 30; i++) {
            clockSec += dt;
            x += 5.4f; // ~648 px/s
            trail.Step(dt, clockSec, x, 500.7f, 0f, 1f, 1f, false, $"f{i % 3}", cfg);
        }
        var ghosts = new List<Threadbound.Presentation.MotionTrailGhost<string>>();
        trail.EvaluateGhosts(cfg, clockSec, ghosts);
        return ghosts;
    }

    var runA = SimulateRun(settings);
    var runB = SimulateRun(settings);
    Check(runA.Count == 4, $"Expected 4 capped ghosts, got {runA.Count}");
    Check(runA.Count == runB.Count, "Replay determinism ghost count");
    for (int i = 0; i < runA.Count; i++) {
        Near(MathF.Round(runA[i].Sample.X), runA[i].Sample.X);
        Near(MathF.Round(runA[i].Sample.Y), runA[i].Sample.Y);
        Near(runB[i].Sample.X, runA[i].Sample.X);
        Near(runB[i].Alpha, runA[i].Alpha);
    }
    Check(runA[0].Alpha < runA[^1].Alpha, "Oldest ghost is dimmer than newest ghost");

    settings.GhostCount = 6;
    var run6 = SimulateRun(settings);
    Check(run6.Count == 6, $"Expected 6 ghosts after cap update, got {run6.Count}");

    var decayTrail = new Threadbound.Presentation.DeterministicMotionTrail<string>();
    double t = 0d;
    for (int i = 0; i < 20; i++) {
        t += 0.01;
        decayTrail.Step(0.01, t, 100f + i * 8f, 400f, 0f, 1f, 1f, false, "dash", settings);
    }
    Check(decayTrail.Count > 0, "Trail active while dashing");
    for (int i = 0; i < 30; i++) {
        t += 0.01;
        decayTrail.Step(0.01, t, 260f, 400f, 0f, 1f, 1f, false, "idle", settings);
    }
    Check(decayTrail.Count == 0, $"Stationary trail decayed after lifetime, remaining={decayTrail.Count}");

    bool invalidHexRejected = false;
    try { new Threadbound.Presentation.MotionTrailSettings { PlayerColor = "not-hex" }.Validate(); } catch (InvalidDataException) { invalidHexRejected = true; }
    Check(invalidHexRejected, "Invalid hex color rejected");
});
Test("ART-DIRECTION-presets-and-compliance", () => {
    var path = Path.Combine(root, "Game", "Resources", "ArtDirection", "iapunk_style_presets.json");
    var catalog = Threadbound.Presentation.ArtDirectionCatalog.Load(path);
    Check(catalog.Presets.Count >= 6, $"Expected >=6 presets, got {catalog.Presets.Count}");
    foreach (var preset in catalog.Presets) {
        var rep = catalog.EvaluateCompliance(preset.Filter, preset.Category);
        Check(rep.IsConsistent, $"Preset '{preset.Id}' failed own compliance: {string.Join("; ", rep.Warnings)}");
    }
    var bad = new Threadbound.Presentation.ArtFilterSettings {
        InkOutline = 1.0f,
        Saturation = 1.95f,
        Contrast = 1.70f,
        TintStrength = 0.0f
    };
    var badReport = catalog.EvaluateCompliance(bad, "map_far_bg");
    Check(!badReport.IsConsistent, "Extreme values must violate map_far_bg guardrails");
    Check(badReport.Warnings.Length >= 3, $"Expected >=3 warnings, got {badReport.Warnings.Length}");
});
Test("ART-KIT-alpha-island-detector", () => {
    int w = 40, h = 40;
    var rgba = new byte[w * h * 4];
    void FillRect(int x0, int y0, int rw, int rh) {
        for (int y = y0; y < y0 + rh; y++)
            for (int x = x0; x < x0 + rw; x++) {
                int idx = (y * w + x) * 4;
                rgba[idx] = 220; rgba[idx + 1] = 180; rgba[idx + 2] = 120; rgba[idx + 3] = 255;
            }
    }
    FillRect(2, 3, 10, 8);   // area 80
    FillRect(22, 4, 12, 9);  // area 108
    FillRect(5, 22, 20, 12); // area 240
    FillRect(35, 35, 2, 2);  // area 4 noise -> ignored
    var islands = Threadbound.Presentation.AlphaIslandDetector.FindIslands(rgba, w, h, alphaThreshold: 16, minArea: 64, padding: 1);
    Check(islands.Count == 3, $"Expected 3 islands, got {islands.Count}");
    Check(islands[0].X == 1 && islands[0].Y == 2 && islands[0].Width == 12 && islands[0].Height == 10, $"Unexpected island[0]: {islands[0]}");
    Check(islands[1].X == 21 && islands[1].Y == 3, $"Unexpected island[1]: {islands[1]}");
    Check(islands[2].Y == 21 && islands[2].Width == 22, $"Unexpected island[2]: {islands[2]}");
});
Test("ART-MAP-parallax-manifest-export", () => {
    var mapDoc = new Threadbound.Presentation.MapCompositionDocument { ArenaId = "test_arena" };
    string json = mapDoc.ToParallaxManifestJson("res://Art/IAPunk/Environments/test_arena");
    using var parsed = JsonDocument.Parse(json);
    var docRoot = parsed.RootElement;
    Check(docRoot.GetProperty("version").GetInt32() == 1, "Manifest version == 1");
    Check(docRoot.GetProperty("arena_id").GetString() == "test_arena", "Arena ID preserved");
    Check(docRoot.GetProperty("canvas_width").GetInt32() == 2048, "Width 2048");
    Check(docRoot.GetProperty("canvas_height").GetInt32() == 1080, "Height 1080");
    var layers = docRoot.GetProperty("layers");
    Check(layers.GetArrayLength() == 5, $"Expected 5 layers, got {layers.GetArrayLength()}");
    Check(layers[0].GetProperty("file").GetString() == "res://Art/IAPunk/Environments/test_arena/layer_0_sky.png", "Layer 0 file");
    Check(layers[4].GetProperty("pass").GetString() == "foreground", "Layer 4 foreground pass");
    var roundtrip = Threadbound.Presentation.MapCompositionDocument.FromProjectJson(mapDoc.ToProjectJson());
    Check(roundtrip.Layers.Count == 5 && roundtrip.ArenaId == "test_arena", "Map project JSON roundtrip");
});
Test("ART-HUD-composition-roundtrip", () => {
    var hud = new Threadbound.Presentation.HudCompositionDocument {
        Name = "barra_teste",
        Width = 1200,
        Height = 240,
        NineSlice = new(32, 24, 32, 24),
        GlobalFilter = new() { InkOutline = 0.72f, Weathering = 0.45f, TintHex = "#EAE0C8" }
    };
    hud.Layers.Add(new() { Name = "Borda", Kind = "piece", KitPieceId = "p1" });
    hud.Layers.Add(new() { Name = "Retícula", Kind = "svg", SvgContent = Threadbound.Presentation.HudLayerItem.DefaultSvgReticle, SvgScale = 2.5f });
    hud.Layers.Add(new() { Name = "Chapa Base", Kind = "gradient_shape", ShapeKind = "chamfer_panel", ShapeWidth = 600, ShapeHeight = 140 });
    hud.Layers.Add(new() { Name = "Selo Pixel", Kind = "pixel_grid", PixelSize = 6 });
    var restored = Threadbound.Presentation.HudCompositionDocument.FromJson(hud.ToJson());
    Check(restored.Name == "barra_teste" && restored.Layers.Count == 4, "HUD layers roundtrip");
    Check(restored.NineSlice.Left == 32 && MathF.Abs(restored.GlobalFilter.Weathering - 0.45f) < 1e-4f, "HUD filter & 9-slice roundtrip");
    Check(restored.Layers[3].PixelRows.Length == 8, "Pixel grid rows preserved");
});
Test("CARD-VISUAL-style-roundtrip-and-clamp", () => {
    var style = new Threadbound.Presentation.CardVisualStyle {
        FramePreset = "coral_plate",
        BorderTexturePath = "res://Art/IAPunk/KitLibrary/pieces/borda_01.png",
        BorderThickness = 5.0f, // should clamp to 2.0
        SlotNumberX = -999f,    // should clamp to -40
        PowerY = -80f,
        PowerScale = 1.45f,
        UseSkillSpriteArt = true,
        PowerTextHex = "f2b63d"
    };
    style.Clamp();
    Check(MathF.Abs(style.BorderThickness - 2.0f) < 1e-4f, "BorderThickness clamped to 2.0");
    Check(MathF.Abs(style.SlotNumberX + 40f) < 1e-4f, "SlotNumberX clamped to -40");
    Check(style.PowerTextHex == "#F2B63D", "PowerTextHex normalized uppercase");
    var jsonObj = style.ToJsonObject();
    var restored = Threadbound.Presentation.CardVisualStyle.FromJson(jsonObj);
    Check(restored.FramePreset == "coral_plate" && restored.UseSkillSpriteArt, "CardVisualStyle JSON roundtrip");
    Check(MathF.Abs(restored.PowerY + 80f) < 0.05f && MathF.Abs(restored.PowerScale - 1.45f) < 0.05f, "Power transform preserved");

    var charDoc = new System.Text.Json.Nodes.JsonObject {
        ["card_visual_default"] = new Threadbound.Presentation.CardVisualStyle { FramePreset = "cyan_plate" }.ToJsonObject()
    };
    var plainSkill = new System.Text.Json.Nodes.JsonObject { ["id"] = "s1" };
    Check(Threadbound.Presentation.CardVisualStyle.ReadFromSkill(plainSkill, charDoc).FramePreset == "cyan_plate", "Fallback to character card_visual_default");
    var customSkill = new System.Text.Json.Nodes.JsonObject { ["id"] = "s2", ["card_visual"] = restored.ToJsonObject() };
    Check(Threadbound.Presentation.CardVisualStyle.ReadFromSkill(customSkill, charDoc).FramePreset == "coral_plate", "Skill override takes precedence");
});
Test("CARD-VISUAL-style-default-clean-removal", () => {
    var def = new Threadbound.Presentation.CardVisualStyle();
    Check(def.IsDefault(), "Fresh CardVisualStyle is default");
    var node = new System.Text.Json.Nodes.JsonObject { ["id"] = "s1", ["card_visual"] = new System.Text.Json.Nodes.JsonObject { ["frame_preset"] = "coral_plate" } };
    def.WriteTo(node);
    Check(node["card_visual"] is null, "Default CardVisualStyle removes card_visual key cleanly");
});
Test("BATTLE-WIND-library-presets-envelope-and-roundtrip", () => {
    var builtIns = Threadbound.Presentation.BattleWindLibrary.BuiltInPresets;
    Check(builtIns.Count == 17, $"Expected 17 BattleWind presets (Original + 6 base + 10 Clash Burst variants), got {builtIns.Count}");
    Check(builtIns.Select(p => p.StyleId).Distinct().Count() == 17, "All 17 presets have distinct StyleIds");
    string[] expectedVariants = [
        "clash_nova", "clash_thunder", "clash_x_slash", "clash_vortex", "clash_shatter",
        "clash_pillar", "clash_singularity", "clash_ink_impact", "clash_diamond", "clash_plasma_beam"
    ];
    foreach (string vid in expectedVariants)
    {
        var vp = Threadbound.Presentation.BattleWindLibrary.GetBuiltIn(vid);
        Check(vp.Id == vid && vp.Duration > 0f && vp.ImpactDelay is >= 0.05f and <= 0.80f, $"Clash Burst variant {vid} valid");
    }
    var burst = Threadbound.Presentation.BattleWindLibrary.GetBuiltIn("clash_burst");
    Check(burst.StyleId == Threadbound.Presentation.BattleWindStyleId.ClashBurst, "GetBuiltIn returns ClashBurst");
    Check(burst.EvaluateEnvelope(0f) < 0.05f, "FadeIn starts near zero at t=0");
    Check(burst.EvaluateEnvelope(0.5f) > 0.95f, "Sustain hits full alpha");
    Check(burst.EvaluateEnvelope(burst.Duration + 0.1f) == 0f, "Envelope decays cleanly to zero after Duration");

    var custom = Threadbound.Presentation.BattleWindLibrary.GetBuiltIn("clash_nova");
    custom.Id = "Minha Rajada! #1";
    custom.Speed = 99f;
    custom.ImpactDelay = 2.5f;
    custom.ColorHex = "7dd2e8";
    custom.Clamp();
    Check(custom.Id == "minha_rajada_1" && MathF.Abs(custom.Speed - 8.0f) < 1e-4f && MathF.Abs(custom.ImpactDelay - 0.80f) < 1e-4f && custom.ColorHex == "#7DD2E8", "Clamp normalizes id/bounds/hex/ImpactDelay");

    string dir = Path.Combine(output, "battle_wind_presets_test");
    if (Directory.Exists(dir)) Directory.Delete(dir, true);
    Threadbound.Presentation.BattleWindLibrary.SavePreset(dir, custom);
    var loaded = Threadbound.Presentation.BattleWindLibrary.LoadPresets(dir);
    Check(loaded.Count == 1 && loaded[0].Id == "minha_rajada_1" && loaded[0].StyleId == Threadbound.Presentation.BattleWindStyleId.ClashNova && MathF.Abs(loaded[0].ImpactDelay - 0.80f) < 1e-4f, "BattleWind JSON roundtrip");
    Check(Threadbound.Presentation.BattleWindLibrary.DeletePreset(dir, custom.Id), "DeletePreset removes file");
    Check(Threadbound.Presentation.BattleWindLibrary.LoadPresets(dir).Count == 0, "Deleted preset no longer loads");
});
Test("CHARACTER-THEME-COLOR-presets-read-write-and-roundtrip", () => {
    var presets = Threadbound.Presentation.CharacterThemeColor.Presets;
    Check(presets.Count >= 8, $"Expected >= 8 CharacterThemeColor presets, got {presets.Count}");
    Check(presets.All(p => Threadbound.Presentation.CharacterThemeColor.IsValidHex(p.Hex)), "All presets must have valid hex colors");

    var emptyDoc = new System.Text.Json.Nodes.JsonObject();
    string snapshot = emptyDoc.ToJsonString();
    var playerDef = Threadbound.Presentation.CharacterThemeColor.Read(emptyDoc, "player");
    var enemyDef = Threadbound.Presentation.CharacterThemeColor.Read(emptyDoc, "enemy");
    Check(!playerDef.IsExplicit && playerDef.Hex == "#22B8FF" && playerDef.AuraEnabled, "Player default theme color falls back cleanly");
    Check(!enemyDef.IsExplicit && enemyDef.Hex == "#FF2E43" && enemyDef.AuraEnabled, "Enemy default theme color falls back cleanly");
    Check(emptyDoc.ToJsonString() == snapshot, "Read must never mutate doc");

    Threadbound.Presentation.CharacterThemeColor.Write(emptyDoc, "ff2e43", auraEnabled: false, auraIntensity: 5.0f);
    var loaded = Threadbound.Presentation.CharacterThemeColor.Read(emptyDoc, "player");
    Check(loaded.IsExplicit && loaded.Hex == "#FF2E43" && !loaded.AuraEnabled && MathF.Abs(loaded.AuraIntensity - 2.0f) < 1e-4f, "Write/Read roundtrips normalized hex and clamped intensity");

    Threadbound.Presentation.CharacterThemeColor.Validate(emptyDoc);
    var badDoc = new System.Text.Json.Nodes.JsonObject { ["presentation"] = new System.Text.Json.Nodes.JsonObject { ["theme_color"] = "not_hex" } };
    bool threw = false;
    try { Threadbound.Presentation.CharacterThemeColor.Validate(badDoc); } catch (InvalidDataException) { threw = true; }
    Check(threw, "Invalid theme_color throws InvalidDataException");

    Threadbound.Presentation.CharacterThemeColor.Clear(emptyDoc);
    Check(!Threadbound.Presentation.CharacterThemeColor.Read(emptyDoc, "player").IsExplicit, "Clear removes explicit theme override");
});
Test("BATTLE-ATMOSPHERE-PARTICLES-presets-and-manifest-roundtrip", () => {
    var cold = Threadbound.Presentation.BattleAtmosphereParticles.Preset("luar_frio");
    var snow = Threadbound.Presentation.BattleAtmosphereParticles.Preset("neve_prateada");
    var elec = Threadbound.Presentation.BattleAtmosphereParticles.Preset("faiscas_eletricas");
    Check(cold.Enabled && cold.PrimaryColorHex == "#6BE0FF", "Cold moonlight particle preset configured cleanly");
    Check(snow.Enabled && snow.PrimaryColorHex == "#DDF2FF", "Snow particle preset configured cleanly");
    Check(elec.Enabled && elec.Speed > 1.2f, "Electric spark preset configured cleanly");
    var off = Threadbound.Presentation.BattleAtmosphereParticles.Preset("desligado");
    Check(!off.Enabled && off.Density == 0f, "Off preset disables particles cleanly");

    var map = new Threadbound.Presentation.MapCompositionDocument
    {
        ArenaId = "mapa_frio_teste",
        LightingPresetId = "luar_prateado",
        BattleParticles = cold.Clone()
    };
    string json = map.ToParallaxManifestJson("res://Art/IAPunk/Environments/mapa_frio_teste");
    var parsed = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
    Check(parsed["lighting_preset"]?.GetValue<string>() == "luar_prateado", "Manifest serializes lighting_preset");
    var round = Threadbound.Presentation.BattleAtmosphereParticles.FromJson(parsed["particles"]?.AsObject());
    Check(round.PresetId == "luar_frio" && round.PrimaryColorHex == "#6BE0FF", "Manifest roundtrips particles config");
});
Test("BATTLE-map-lighting-inheritance-and-isolation", () => {
    var saved = Threadbound.Presentation.DuelLitAtmosphere.Preset("luar_prateado");
    var sparks = Threadbound.Presentation.BattleAtmosphereParticles.Preset("faiscas_eletricas");
    var sun = saved.ForMap("sol_da_manha", sparks);
    Check(sun.SkyLight=="sun" && sun.Particles!.PresetId=="faiscas_eletricas");
    sun.Particles!.Speed=0.3f;
    Check(sparks.Speed>1f, "Temporary tweaks must not modify manifest data");
    var snow = saved.ForMap("", Threadbound.Presentation.BattleAtmosphereParticles.Preset("neve_prateada"));
    Check(snow.SkyLight=="moon" && snow.Particles!.PresetId=="neve_prateada", "Independent particle override");
    var off = saved.ForMap(null, Threadbound.Presentation.BattleAtmosphereParticles.Preset("desligado"));
    Check(!off.Particles!.Enabled && off.Particles.Density==0, "Explicit off beats saved particles");
    Check(saved.ForMap("sol_da_manha",null).Particles!.PresetId=="cinzas_urbanas");
    Check(saved.ForMap("missing",null).SkyLight=="moon", "Unknown lighting falls back to the saved atmosphere");
    Check(saved.ForMap(null,null).Particles!.PresetId=="luar_frio", "No leakage across maps");
    var map = new Threadbound.Presentation.MapCompositionDocument { LightingPresetId = "luar_prateado" };
    var parsed = System.Text.Json.Nodes.JsonNode.Parse(map.ToParallaxManifestJson("res://map"))!.AsObject();
    Check(!parsed.ContainsKey("particles"), "New maps inherit the climate until explicitly edited");
    Check(Threadbound.Presentation.MapCompositionDocument.FromProjectJson(map.ToProjectJson()).BattleParticles==null);
});

Test("CUTIN-focus-follows-visible-eyes", () => {
    const int w = 176, h = 160;
    foreach (var (cx, cy) in new[] { (70, 51), (109, 78) })
    {
        var pixels = new byte[w*h*4];
        void Paint(int x, int y, byte value)
        {
            int i = (y*w+x)*4;
            pixels[i]=pixels[i+1]=pixels[i+2]=value;
            pixels[i+3]=255;
        }
        for(int y=10;y<150;y++) for(int x=12;x<164;x++) Paint(x,y,190);
        Check(Threadbound.Presentation.CutInFocus.Estimate(pixels,w,h) == null, "Flat portrait keeps fallback");
        foreach (var eye in new[] {cx-15,cx+15})
        {
            for(int x=eye-6;x<=eye+6;x++)
            {
                for(int y=cy-6;y<=cy-3;y++) Paint(x,y,15);
                for(int y=cy-2;y<=cy+3;y++) Paint(x,y,(byte)(Math.Abs(eye-x)<=2 ? 58 : 252));
            }
        }
        var focus=Threadbound.Presentation.CutInFocus.Estimate(pixels,w,h);
        Check(focus is {} f && Math.Abs(f.X*w-cx)<5 && Math.Abs(f.Y*h-cy)<5, $"Unexpected eye estimate {focus}");
    }
});

Test("CHARACTER-CUTIN-auto-fallback-and-explicit-roundtrip", () => {
    var brandNew = new System.Text.Json.Nodes.JsonObject { ["id"] = "novo_lutador_01" };
    string before = brandNew.ToJsonString();
    var autoPlayer = Threadbound.Presentation.CharacterCutInSettings.Read(brandNew, "player");
    var autoEnemy = Threadbound.Presentation.CharacterCutInSettings.Read(brandNew, "enemy");
    Check(autoPlayer.Enabled && !autoPlayer.IsExplicit && !autoPlayer.LooksLeft && autoEnemy.LooksLeft, "New characters automatically get balanced Cut-in framing without mutation");
    Check(autoPlayer.AutoFocus && autoEnemy.AutoFocus, "New portraits use automatic focus");
    Check(brandNew.ToJsonString() == before, "CutIn.Read never mutates character document");

    var robot = new System.Text.Json.Nodes.JsonObject { ["id"] = "brawler_robot" };
    var robotDef = Threadbound.Presentation.CharacterCutInSettings.Read(robot, "enemy");
    Check(MathF.Abs(robotDef.FocusX - 0.451f) < 1e-3f && robotDef.LooksLeft, "Built-in brawler_robot eye defaults preserved");

    var custom = new Threadbound.Presentation.CharacterCutInSettings(true, true, "res://CharacterLibrary/assets/custom_cutin.png", 0.38f, 0.41f, 0.42f, true);
    Threadbound.Presentation.CharacterCutInSettings.Write(brandNew, custom);
    Threadbound.Presentation.CharacterCutInSettings.Validate(brandNew);
    var loaded = Threadbound.Presentation.CharacterCutInSettings.Read(brandNew, "player");
    Check(!loaded.AutoFocus && !robotDef.AutoFocus, "Saved settings and calibrated legacy profiles keep their framing");
    Check(loaded.IsExplicit && loaded.ImagePath == custom.ImagePath && MathF.Abs(loaded.CropWidth - 0.42f) < 1e-3f && loaded.LooksLeft, "Write/Read roundtrips custom Cut-in framing");

    Threadbound.Presentation.CharacterCutInSettings.Clear(brandNew);
    Check(!Threadbound.Presentation.CharacterCutInSettings.Read(brandNew, "player").IsExplicit, "Clear removes explicit cut_in override");

    var invalid = new System.Text.Json.Nodes.JsonObject { ["presentation"] = new System.Text.Json.Nodes.JsonObject { ["cut_in"] = new System.Text.Json.Nodes.JsonObject { ["focus_x"] = 5.0 } } };
    bool threw = false;
    try { Threadbound.Presentation.CharacterCutInSettings.Validate(invalid); } catch (InvalidDataException) { threw = true; }
    Check(threw, "Invalid focus_x fails validation cleanly");
});
var report=new{passed,failed,durationMs=clock.ElapsedMilliseconds,source="Bounded wiki arithmetic oracles plus independent synthetic integration/property tests",nativeGameExecuted=false,selectedWikiCaseIds=selected,results};File.WriteAllText(Path.Combine(output,"CoreTests.json"),JsonSerializer.Serialize(report,Threadbound.Core.Json.Options));Console.WriteLine($"Tests: {passed} passed, {failed} failed ({clock.ElapsedMilliseconds}ms)");return failed==0?0:1;

sealed class AlwaysHeadsRandom : Threadbound.Core.Duel.IDuelRandom { public double Next() => 0.0; }


