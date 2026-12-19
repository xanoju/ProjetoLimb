using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

string root = Path.GetFullPath(args[0]);
DuelCatalog Combat() => DuelCatalog.Load(Path.Combine(root, "Data/Duel/duel.json"));
AnimationDefinitions Definitions() => AnimationDefinitions.Load(Path.Combine(root, "Data/Animation/duel-animations.json"), Combat());
var definitions = Definitions(); var director = new CoinAnimationDirector(definitions);
var results = new List<object>();
void Need(bool value, string error) { if (!value) throw new Exception(error); }
void Test(string id, string name, Action action) { try { action(); results.Add(new { id, name, passed = true }); Console.WriteLine("PASS " + id + " " + name); } catch (Exception e) { results.Add(new { id, name, passed = false, error = e.ToString() }); Console.WriteLine("FAIL " + id + " " + e.Message); } }
(DuelSession Core, DuelEvent[] Events, AnimationStep[] Plan, ClashExchangeTimeline[] Exchanges) Fixture(string name) {
    var core = new DuelSession(Combat(), 2048, new FixedFaceFixture(name)); var ev = core.Resolve("quick_cut").ToArray(); var plan = director.Build(ev).ToArray();
    return (core, ev, plan, plan.Where(p => p.Clash is not null).Select(p => p.Clash!).ToArray());
}
var sync = Fixture("SINCRONO"); var answer = Fixture("RESPOSTA"); var enemy = Fixture("SENTINELA"); var ordinary = Fixture("HTH");
Test("SCC-01", "one shared timeline, all coins, one contact marker", () => {
    foreach (var step in sync.Plan.Where(s => s.Clash is not null)) {
        var b = step.Clash!; Need(step.Clip == "@simultaneous" && b.Coins.Count() == b.Rolls.Length, "Sequential/missing coins");
        Need(step.Markers["contact"].SkipLast(1).SequenceEqual(b.Rolls) && step.Markers["contact"].Last() == b.Result, "Split reveal");
        var p = new SimultaneousClashPresenter(definitions); p.Begin(b, MotionPose.Rest, MotionPose.Rest);
        foreach (string actor in new[] { "player", "enemy" }) Need(p.PoseAt(actor, b.Preparation + .07, MotionPose.Rest) != p.PoseAt(actor, b.Contact - .02, MotionPose.Rest), "An actor waits for the other");
        Need(!p.Revealed, "Predetermined faces were revealed early"); p.Reveal(); Need(p.Revealed, "No shared reveal");
    }
});
foreach (var size in new[] { (3,3), (3,2), (3,1), (2,3) }) {
    int id = size switch { (3,3) => 2, (3,2) => 3, (3,1) => 4, _ => 5 };
    Test($"SCC-{id:00}", $"{size.Item1} vs {size.Item2}: all surviving IDs in original order", () => {
        var b = sync.Exchanges.Concat(answer.Exchanges).Concat(ordinary.Exchanges).First(e => e.PlayerSegments.Length == size.Item1 && e.EnemySegments.Length == size.Item2);
        foreach (string actor in new[] { "player", "enemy" }) Need(b.Segments(actor).Select(c => c.Coin.CoinId).SequenceEqual((actor == "player" ? b.Begin.PlayerCoins : b.Begin.EnemyCoins).Where(c => !c.Destroyed).Select(c => c.Id)), "Coin count/identity changed");
    });
}
foreach (var pair in new[] { (true,true), (true,false), (false,true), (false,false) }) {
    int id = pair switch { (true,true) => 6, (true,false) => 7, (false,true) => 8, _ => 9 };
    Test($"SCC-{id:00}", $"face pairing {pair}, body segments retain mapping", () => {
        var b = sync.Exchanges.Concat(answer.Exchanges).First(e => e.PlayerSegments[0].Coin.Heads == pair.Item1 && e.EnemySegments[0].Coin.Heads == pair.Item2);
        foreach (var segment in b.PlayerSegments.Concat(b.EnemySegments)) {
            var c = segment.Coin; var map = definitions.Skill(c.Skill).Coins.Single(m => m.OriginalIndex == c.OriginalIndex);
            Need(c.Clip == (c.Heads ? map.Heads : map.Tails), "Face→clip mapping lost");
            Need(segment.Begin < segment.End && segment.SourceEnd > segment.SourceBegin, "Empty microaction");
        }
    });
}
Test("SCC-10", "tie has no destroyed coin or main recoil", () => {
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest, 420); var before = c.Complete();
    var b = sync.Exchanges[0]; Need(b.Result.Actor == "" && b.Destroyed is null, "Not a mathematical tie");
    c.BeginSimultaneous(b, before.PlayerMotion, before.EnemyMotion); var after = c.Complete();
    Need(after.PlayerX + after.EnemyX == before.PlayerX + before.EnemyX, "Tie invented directional recoil");
    Need(Math.Abs(after.EnemyX-after.PlayerX-Math.Max(b.PlayerSettings.ContactDistance,b.EnemySettings.ContactDistance))<.01,"Tie reopened the approach distance");
});
foreach (var side in new[] { "player", "enemy" }) Test(side == "player" ? "SCC-11" : "SCC-12", side + " wins: movement follows Core result", () => {
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest, 420); var before = c.Complete();
    var b = sync.Exchanges.First(e => e.Result.Actor == side); c.BeginSimultaneous(b, before.PlayerMotion, before.EnemyMotion); var contact=c.Sample(b.Contact/b.Duration);var after = c.Complete();
    Need(side=="player"?after.EnemyX>contact.EnemyX&&after.PlayerX>=contact.PlayerX:after.PlayerX<contact.PlayerX&&after.EnemyX<=contact.EnemyX,"Recoil contradicts Core winner at contact");
});
Test("SCC-13", "two consecutive player wins advance the encounter", () => Need(sync.Exchanges.Skip(2).Take(2).All(e => e.Result.Actor == "player"), "Fixture lacks consecutive wins"));
Test("SCC-14", "winner alternates according to full power", () => Need(sync.Exchanges.Select(e => e.Result.Actor).SequenceEqual(new[] { "", "", "player", "player", "enemy", "player" }), "Unexpected winners"));
Test("SCC-15", "consecutive ties reroll every living coin", () => Need(sync.Exchanges.Take(2).All(e => e.Result.Actor == "" && e.Coins.Count() == 6 && e.Destroyed is null), "Tie removed or skipped a coin"));
Test("SCC-16", "root continuity between every shared exchange", () => {
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest, 420); c.Complete();
    foreach (var b in sync.Exchanges) { var before = c.Frame; c.BeginSimultaneous(b, before.PlayerMotion, before.EnemyMotion); Need(c.Sample(0).PlayerX == before.PlayerX && c.Frame.EnemyX == before.EnemyX, "Teleported between exchanges"); c.Complete(); }
});
Test("SCC-17", "approach reaches configured contact range after recoil", () => {
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest, 420); c.Complete();
    foreach (var b in sync.Exchanges) {
        var before = c.Frame; c.BeginSimultaneous(b, before.PlayerMotion, before.EnemyMotion); var contact = c.Sample(b.Contact / b.Duration);
        float range=Math.Max(b.PlayerSettings.ContactDistance,b.EnemySettings.ContactDistance);float initialGap=before.EnemyX-before.PlayerX;Need(initialGap<=range+32?Math.Abs(contact.EnemyX-contact.PlayerX-initialGap)<.01:Math.Abs(contact.EnemyX-contact.PlayerX-range)<.01,"Contact distance changed despite proximity, or required approach absent"); c.Complete();
    }
});
Test("SCC-18", "destruction at knockback only and identity never renumbered", () => {
    foreach (var s in sync.Plan.Where(p => p.Clash?.Destroyed is not null)) {
        var b = new CombatAnimationEventBridge(); Need(b.Deliver(s, "contact").All(e => e.Kind != "CoinDestroyed"), "Premature removal");
        Need(b.Deliver(s, "knockback").Single() == s.Clash!.Destroyed && b.Deliver(s, "knockback").Count == 0, "Wrong/doubled destroyed coin");
    }
    Need(sync.Plan.Where(p => p.Coin?.Section == "Attack").Select(p => p.Coin!.OriginalIndex).SequenceEqual(new[] { 1, 2 }), "Destroyed original 3 returned");
});
Test("SCC-19", "complete clash exceeds three presentations and preserves all Core events", () => {
    Need(sync.Exchanges.Length == 6, "Clash arbitrarily stopped at three");
    var delivered = sync.Plan.SelectMany(s => s.Markers.Values).SelectMany(x => x).ToArray(); Need(JsonSerializer.Serialize(delivered) == JsonSerializer.Serialize(sync.Events), "Buffered block reordered/lost an event");
    Need(sync.Exchanges.All(e => e.Rolls.Append(e.Result).All(v => v.Damage is null && v.State.Player.Hp == 120 && v.State.Enemy.Hp == 135)), "Clash invented normal damage");
});
Test("SCC-20", "winner uses newly rolled attack faces, correct surviving combo", () => {
    var attacks = sync.Plan.Where(s => s.Coin?.Section == "Attack").ToArray(); Need(attacks.Select(a => a.Clip).SequenceEqual(new[] { "attack1_head_1", "attack1_tail_b" }), "Combo does not follow new attack faces");
    Need(sync.Events.Where(e => e.Roll?.Phase == "Attack").All(e => e.Roll!.Draw > sync.Events.Where(x => x.Roll?.Phase == "Clash").Max(x => x.Roll!.Draw)), "Reused Clash RNG draw");
});
Test("SCC-21", "loser owns no attack or finisher, in either outcome", () => {
    foreach (var f in new[] { sync, enemy }) { string winner = f.Events.Single(e => e.Kind == "ClashWon").Actor; Need(f.Plan.Where(s => s.Coin?.Section == "Attack" || s.Finisher).All(s => s.Actor == winner), "Loser counterattacks"); }
});
Test("SCC-22", "one visual finisher, no attached damage", () => { foreach (var f in new[] { sync, enemy }) Need(f.Plan.Count(s => s.Finisher) == 1 && f.Plan.Single(s => s.Finisher).Markers.Count == 0, "Finisher duplicated/added damage"); });
Test("SCC-23", "skip during rolling delivers original journal once", () => {
    var b = new CombatAnimationEventBridge(); var delivered = new List<DuelEvent>();
    foreach (var s in sync.Plan.TakeWhile(s => s.Clash is null)) foreach (string marker in s.Markers.Keys) delivered.AddRange(b.Deliver(s, marker));
    delivered.AddRange(b.Deliver(sync.Plan.First(s => s.Clash is not null), "begin")); delivered.AddRange(b.Flush(sync.Plan));
    Need(JsonSerializer.Serialize(delivered) == JsonSerializer.Serialize(sync.Events) && b.Flush(sync.Plan).Count == 0, "Skip corrupted events");
});
Test("SCC-24", "shared clock resampling is pure; pause/speed GUI test adds runtime proof", () => {
    var b = sync.Exchanges[2]; var p = new SimultaneousClashPresenter(definitions); p.Begin(b, MotionPose.Rest, MotionPose.Rest);
    foreach (string actor in new[] { "player", "enemy" }) { var pose = p.PoseAt(actor, .47, MotionPose.Rest); Need(pose == p.PoseAt(actor, .47, MotionPose.Rest), "Same clock changed pose"); }
    Need(!p.Revealed, "Sampling changed reveal state");
});
Test("SCC-25", "restart discards old timeline and reveal state", () => {
    var p = new SimultaneousClashPresenter(definitions); p.Begin(sync.Exchanges[0], MotionPose.Rest, MotionPose.Rest); p.Reveal(); p.Reset(); Need(p.Active is null && !p.Revealed, "Reset retained old exchange");
    var b = new CombatAnimationEventBridge(); b.Flush(sync.Plan); b.Reset(); Need(b.Flush(sync.Plan).Count == sync.Events.Length, "Reset retained old markers");
});
Test("SCC-26", "fixed-input and seeded replay deterministic under different visual durations", () => {
    Need(JsonSerializer.Serialize(sync.Events) == JsonSerializer.Serialize(Fixture("SINCRONO").Events), "Fixture replay nondeterministic");
    foreach (uint seed in new uint[] { 0,1,73,2048,84621 }) {
        var a = new DuelSession(Combat(), seed); var b = new DuelSession(Combat(), seed); var ea = a.Resolve("quick_cut"); var eb = b.Resolve("quick_cut");
        var slow = Definitions(); slow.Skill("quick_cut").Clash!.RollSeconds = 2.4; _ = new CoinAnimationDirector(slow).Build(eb); _ = director.Build(ea);
        Need(JsonSerializer.Serialize(a.Journal) == JsonSerializer.Serialize(b.Journal) && a.Draws == b.Draws, "Presentation changed seeded journal");
    }
});
Test("SCC-27", "full power authority: HH need not tie, HT need not win", () => {
    var c = Combat(); c.MaxExchanges = 1; c.Skill("iron_rain").BasePower = 30;
    foreach (string faces in new[] { "HHHHHH", "HHHTTT" }) {
        var ev = new DuelSession(c, 2048, new Samples(faces)).Resolve("quick_cut"); var b = director.Build(ev).Single(s => s.Clash is not null).Clash!;
        Need(b.Result.Actor == "enemy", "Synthetic higher base was ignored");
        var move = new ClashChoreographyController(); move.BeginPreparation(MotionPose.Rest, MotionPose.Rest,420); var start = move.Complete(); move.BeginSimultaneous(b,start.PlayerMotion,start.EnemyMotion); var contact=move.Sample(b.Contact/b.Duration);Need(move.Complete().PlayerX < contact.PlayerX,"Faces overruled Core winner");
    }
});
Test("SCC-28", "sprite quadrilateral bounds, camera and continuous roots for every real clip", () => {
    int samples = 0;
    foreach (var clip in definitions.Clips) for (double t = 0; t <= clip.Keys[^1].Time; t += .01) {
        var pose = SimultaneousClashPresenter.SampleClip(clip, t);
        foreach (string actor in new[] { "player", "enemy" }) {
            var p = new ActorRenderInput(550,556,1136f/1385,definitions.Actors["player"],actor=="player"?pose:MotionPose.Rest,actor=="player"?pose.Angle:0,1);
            var e = new ActorRenderInput(890,556,1190f/1322,definitions.Actors["enemy"],actor=="enemy"?pose:MotionPose.Rest,actor=="enemy"?-pose.Angle:0,-1);
            var placed = DuelPositionController.Place(p,e,actor); var camera = DuelCameraDirector.Frame(placed,720,1.12f);
            Need(placed.Player.Bounds.Right + 7.99 <= placed.Enemy.Bounds.Left, "Sprites overlap");
            Need(placed.Player.Bounds.Left >= 139.99 && placed.Enemy.Bounds.Right <= 1300.01 && Math.Min(placed.Player.Bounds.Top,placed.Enemy.Bounds.Top) >= 144.99 && Math.Max(placed.Player.Bounds.Bottom,placed.Enemy.Bounds.Bottom) <= 565.01,"Sprite outside arena");
            Need(720+(placed.Player.Bounds.Left-camera.Center)*camera.Zoom>=59.9 && 720+(placed.Enemy.Bounds.Right-camera.Center)*camera.Zoom<=1380.1,"Camera clips sprites"); samples++;
        }
    }
    Need(samples > 3000,"Insufficient transformed geometry coverage");
});
Test("SCC-29", "invalid config or an interleaved effect fails explicitly", () => {
    foreach (string fault in new[] { "marker", "duration", "pivot", "profile", "speed" }) {
        var d = Definitions(); switch(fault) { case "marker":d.Skill("quick_cut").Clash!.RevealMarker="later";break;case "duration":d.Skill("quick_cut").Clash!.RollSeconds=0;break;case "pivot":d.Actors["enemy"].PivotX=2;break;case "profile":d.Skill("quick_cut").Clash=null;break;case "speed":d.Skill("quick_cut").Clash!.ApproachSpeed=float.NaN;break;}
        bool failed=false;try{d.Validate(Combat());}catch(InvalidDataException){failed=true;}Need(failed,"Accepted "+fault);
    }
    var broken=sync.Events.ToList(); int index=broken.FindIndex(e=>e.Kind=="CoinRolled"); broken.Insert(index+1,broken[index] with { Kind="Effect" });
    bool rejected=false;try{director.Build(broken);}catch(InvalidDataException){rejected=true;}Need(rejected,"Silently reordered an unknown interleaved effect");
});
Test("SCC-30", "all six Attack1 clips preserved; noncontiguous IDs remain original", () => {
    Need(definitions.Clips.Count(c=>c.Id.StartsWith("attack1_"))==6,"Principal clips changed");
    var ev=ordinary.Events.Where(e=>!(e.CoinId.EndsWith(":c2")&&(e.Roll?.Phase=="Attack"||e.Kind=="Hit"))).ToArray();
    Need(new ComboSequenceBuilder(definitions).Build(ev,"player","quick_cut").Select(c=>c.OriginalIndex).SequenceEqual(new[]{1,3}),"Synthetic survivor IDs renumbered");
});
Test("SCC-31", "recoil separates loser from planted victor after contact", () => {
    foreach (string side in new[] { "player", "enemy" }) {
        var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest, 420); c.Complete();
        var b = sync.Exchanges.First(x => x.Result.Actor == side); c.BeginSimultaneous(b, MotionPose.Rest, MotionPose.Rest);
        var at = c.Sample(b.Contact / b.Duration); var held = c.Sample((b.Contact + .01) / b.Duration);
        Need(at.PlayerX == held.PlayerX && at.EnemyX == held.EnemyX, "Contact not held before recoil");
        var end = c.Complete();
        float loser=side=="player"?end.EnemyX-at.EnemyX:at.PlayerX-end.PlayerX;float victor=side=="player"?end.PlayerX-at.PlayerX:at.EnemyX-end.EnemyX;Need(loser>=19.9f&&loser<=40.1f&&victor>=0&&victor<=18.1f&&loser>victor,"Light independent recoil/advance contract violated");
    }
});
Test("SCC-32", "previous victor pursues next exchange, roots preserved", () => {
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest,420); c.Complete();
    var b = sync.Exchanges[2]; c.BeginSimultaneous(b, MotionPose.Rest, MotionPose.Rest); var end = c.Complete();
    var next = sync.Exchanges[3]; c.BeginSimultaneous(next,MotionPose.Rest,MotionPose.Rest);
    Need(c.Sample(0).PlayerX == end.PlayerX && c.Frame.EnemyX == end.EnemyX,"Inter-exchange reset");
    var at = c.Sample(next.Contact/next.Duration);
    float threshold=Math.Max(next.PlayerSettings.ContactDistance,next.EnemySettings.ContactDistance)+32;
    if(end.EnemyX-end.PlayerX<=threshold)Need(at.PlayerX==end.PlayerX&&at.EnemyX==end.EnemyX,"Close opponents should remain planted");
    else Need(at.PlayerX-end.PlayerX > (end.EnemyX-at.EnemyX)*5,"Previous winner did not lead pursuit");
});
Test("SCC-33", "FAST CLASH uses one body action while every eligible coin rolls", () => {
    foreach(var b in sync.Exchanges.Concat(answer.Exchanges)) {
        Need(b.Preparation==0 && Math.Abs(b.Contact-.15)<1e-6 && Math.Abs(b.Duration-.30)<1e-6,"Fast timing profile missing");
        var p=new SimultaneousClashPresenter(definitions);p.Begin(b,MotionPose.Rest,MotionPose.Rest);
        foreach(string actor in new[]{"player","enemy"}) {
            Need(b.Segments(actor).All(s=>s.Begin==0&&s.End==b.Contact),"Sequential coin preparation windows");
            Need(new[]{0d,.025,.07,.14}.Select(t=>p.SegmentAt(actor,t)).Distinct().Count()==1,"Body clip switches before contact");
            Need(p.PoseAt(actor,.02,MotionPose.Rest)!=p.PoseAt(actor,.08,MotionPose.Rest),"Body waits for reveal");
        }
    }
});
Test("SCC-34", "no decorative waits or Clash connectors between post-Clash strikes", () => {
    foreach(var f in new[]{sync,answer,enemy}) {
        Need(!f.Plan.Any(p=>p.Clip=="@beat"||p.Section=="Clash"),"A waiting beat or decorative Clash remains");
        int end=Array.FindLastIndex(f.Plan,p=>p.Clash is not null);
        Need(f.Plan.Skip(end+1).Where(p=>!p.Clip.StartsWith('@')).All(p=>p.Section is "Attack" or "Finisher"),"Clash replay after resolution");
        Need(f.Plan.Where(p=>p.Coin?.Section=="Attack").All(p=>definitions.Clip(p.Clip).Sections["Attack"].End-definitions.Clip(p.Clip).Sections["Attack"].Start<.45),"Long attack preparation remains");
    }
});
var output=Path.Combine(root,args.Length>1?args[1]:"TestResults/SimultaneousClash");Directory.CreateDirectory(output);
bool passed=results.All(r=>(bool)r.GetType().GetProperty("passed")!.GetValue(r)!);
File.WriteAllText(Path.Combine(output,"simultaneous-tests.json"),JsonSerializer.Serialize(new{passed,utc=DateTime.UtcNow,tests=results},AnimationDefinitions.Json));
File.WriteAllText(Path.Combine(output,"fixture-plans.json"),JsonSerializer.Serialize(new{SINCRONO=sync.Plan,RESPOSTA=answer.Plan,SENTINELA=enemy.Plan},AnimationDefinitions.Json));
Console.WriteLine($"SIMULTANEOUS_TESTS {(passed?"PASS":"FAIL")} {results.Count}");return passed?0:1;
sealed class Samples(string faces):IDuelRandom{int i;public double Next()=>i<faces.Length&&faces[i++]=='H'?0:.99999;}
