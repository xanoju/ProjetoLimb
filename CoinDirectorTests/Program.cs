using System.Text.Json;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

string root = Path.GetFullPath(args[0]);
DuelCatalog Combat() => DuelCatalog.Load(Path.Combine(root, "Data/Duel/duel.json"));
AnimationDefinitions Definitions() => AnimationDefinitions.Load(Path.Combine(root, "Data/Animation/duel-animations.json"), Combat());
var defs = Definitions(); var director = new CoinAnimationDirector(defs);
var results = new List<object>();
void Need(bool condition, string error) { if (!condition) throw new Exception(error); }
void Test(string id, string name, Action action) { try { action(); results.Add(new { id, name, passed = true }); Console.WriteLine("PASS " + id + " " + name); } catch (Exception ex) { results.Add(new { id, name, passed = false, error = ex.ToString() }); Console.WriteLine("FAIL " + id + " " + ex.Message); } }
(DuelSession Session, IReadOnlyList<DuelEvent> Events, List<AnimationStep> Plan) Play(string faces) { var s = new DuelSession(Combat(), 2048, new FixedFaceFixture(faces)); var ev = s.Resolve("quick_cut"); return (s, ev, director.Build(ev)); }
string[] AttackClips(List<AnimationStep> plan, string actor = "player") => plan.Where(s => s.Coin is not null && s.Section == "Attack" && s.Actor == actor).Select(s => s.Clip).ToArray();
IEnumerable<CoinAnimationSelection> AllCoins(List<AnimationStep> plan) => plan.SelectMany(p => p.Clash?.Coins ?? (p.Coin is null ? [] : new[] { p.Coin }));
string[] Expected(string faces) => faces.Select((face, i) => face == 'H' ? "attack1_head_" + (i + 1) : "attack1_tail_" + (i == 1 ? "b" : "a")).ToArray();
for (int i = 0; i < 4; i++) { string faces = new[] { "HHH", "TTT", "HTH", "THT" }[i]; Test("CAD-" + (i + 1).ToString("00"), "Attack 1 " + faces, () => {
    var x = Play(faces); Need(AttackClips(x.Plan).SequenceEqual(Expected(faces)), "Wrong face→clip sequence");
    Need(x.Plan.Count(s => s.Finisher && s.Actor == "player") == 1, "Missing once-only finisher");
    var flat = x.Plan.SelectMany(s => s.Markers.Values).SelectMany(e => e).ToArray();
    Need(flat.Select(e => e.Sequence).SequenceEqual(x.Events.Select(e => e.Sequence)), "Event order changed or event lost");
}); }
Test("CAD-05", "one original coin destroyed", () => {
    var s = new DuelSession(Combat(), 1, new Scripted("TTTHHH" + "HHTTT" + "HHTT" + "HHT" + "HT")); var plan = director.Build(s.Resolve("quick_cut"));
    Need(AttackClips(plan).SequenceEqual(new[] { "attack1_head_1", "attack1_tail_b" }), "Destroyed c3 must not attack");
    Need(AllCoins(plan).Any(p => p.Actor == "player" && p.Section == "Clash" && p.OriginalIndex == 3 && p.DestroyedAfterExchange), "Loss metadata missing");
});
Test("CAD-06", "two coins destroyed", () => {
    var s = new DuelSession(Combat(), 1, new Scripted("TTTHHH" + "TTHHH" + "HTTT" + "HTT" + "HT" + "H"));
    Need(AttackClips(director.Build(s.Resolve("quick_cut"))).SequenceEqual(new[] { "attack1_head_1" }), "Original c1 should be the only strike");
});
Test("CAD-07", "all player coins destroyed", () => {
    var s = new DuelSession(Combat(), 1, new Scripted("TTTHHH" + "TTHHH" + "THHH" + "HHH")); var plan = director.Build(s.Resolve("quick_cut"));
    Need(AttackClips(plan).Length == 0 && !plan.Any(p => p.Finisher && p.Actor == "player"), "Loser executed combo/finisher");
});
Test("CAD-08", "clash won in first exchange", () => {
    var c = Combat(); c.Skill("iron_rain").CoinCount = 1;
    var s = new DuelSession(c, 1, new Scripted("HHHTHTH")); var ev = s.Resolve("quick_cut"); var plan = director.Build(ev);
    Need(ev.Single(e => e.Kind == "ClashWon").Exchange == 1 && plan.Any(p => p.Finisher), "First exchange completion missing");
});
Test("CAD-09", "multiple exchanges preserve every toss", () => {
    var c = Combat(); var e = c.Skill("iron_rain"); e.BasePower = 5; e.CoinPower = 1; e.CoinCount = 2; e.Effects.Clear(); c.Skill("quick_cut").Effects.Clear();
    var s = new DuelSession(c, 1, new Scripted("HTTHH" + "HTHT" + "HHHH" + "HTT" + "TH")); var ev = s.Resolve("quick_cut"); var plan = director.Build(ev);
    Need(ev.Count(x => x.Kind == "ExchangeResolved") == 4, "Expected four exchanges");
    Need(AllCoins(plan).Count(x => x.Section == "Clash") == 16, "An exchange was incorrectly collapsed to one coin");
});
Test("CAD-10", "tie never destroys a coin or awards a finisher", () => {
    var c = Combat(); c.MaxExchanges = 2; foreach (string id in new[] { "quick_cut", "iron_rain" }) { c.Skill(id).BasePower = 5; c.Skill(id).CoinPower = 0; }
    var s = new DuelSession(c, 1); var ev = s.Resolve("quick_cut"); var plan = director.Build(ev);
    Need(!ev.Any(e => e.Kind == "CoinDestroyed") && !plan.Any(p => p.Finisher) && AllCoins(plan).Count() == 12, "Tie mapping failed");
});
Test("CAD-11", "positive coins use their Core faces", () => { var x = Play("HTH"); Need(AllCoins(x.Plan).All(c => c.Heads == x.Events.Single(e => e.Kind == "CoinRolled" && e.CoinId == c.CoinId && e.Exchange == c.Exchange && e.Roll!.Phase == c.Section).Roll!.Heads), "Presentation invented a face"); });
Test("CAD-12", "negative coins do not invert heads/tails mapping", () => {
    var c = Combat(); c.Skill("iron_rain").Conditions.Add("Unclashable"); var s = new DuelSession(c, 1, new Scripted("HTH"));
    var plan = director.Build(s.Resolve("last_breath")); Need(AttackClips(plan).SequenceEqual(new[] { "attack3_head_1", "attack3_tail_b", "attack3_head_3" }), "Negative coin face inverted");
});
Test("CAD-13", "shared tail A and exactly six Attack 1 clips", () => {
    Need(defs.Clips.Count(c => c.Id.StartsWith("attack1_")) == 6 && !defs.Clips.Any(c => c.Id == "attack1_tail_c"), "Unexpected tail clip");
    Need(AttackClips(Play("TTT").Plan).SequenceEqual(new[] { "attack1_tail_a", "attack1_tail_b", "attack1_tail_a" }), "Shared tail A mapping wrong");
});
Test("CAD-14", "duplicate completion cannot duplicate finisher", () => {
    var x = Play("HTH"); var ev = x.Events.ToList(); int at = ev.FindIndex(e => e.Kind == "SkillEnded"); ev.Insert(at + 1, ev[at]);
    Need(director.Build(ev).Count(p => p.Finisher) == 1, "Duplicate finisher");
    var f = new FinisherController(); Need(f.Claim("action") && !f.Claim("action"), "Once gate failed");
});
Test("CAD-15", "only winning skill owns finisher; no finisher adds a Core event", () => {
    var x = Play("HHH"); var finisher = x.Plan.Single(p => p.Finisher);
    Need(finisher.Actor == "player" && finisher.Skill == "quick_cut" && finisher.Clip == "attack1_finisher" && finisher.Markers.Count == 0, "Finisher attributed damage or wrong owner");
});
Test("CAD-16", "bridge interruption/resume and duplicate marker are idempotent", () => {
    var x = Play("HTH"); var bridge = new CombatAnimationEventBridge(); var first = x.Plan.First(p => p.Section == "Attack" && p.Coin is not null);
    Need(bridge.Deliver(first, "reveal").Count == 1 && bridge.Deliver(first, "reveal").Count == 0, "Resume duplicated a reveal");
    Need(bridge.Deliver(first, "impact").Any(e => e.Kind == "Hit"), "Impact missing on resume");
});
Test("CAD-17", "skip flushes the same snapshots exactly once", () => {
    var x = Play("HTH"); var bridge = new CombatAnimationEventBridge(); var delivered = new List<DuelEvent>();
    foreach (var p in x.Plan.Take(7)) foreach (string marker in p.Markers.Keys) delivered.AddRange(bridge.Deliver(p, marker));
    delivered.AddRange(bridge.Flush(x.Plan)); Need(delivered.Select(e => e.Sequence).SequenceEqual(x.Events.Select(e => e.Sequence)), "Skip reordered/lost/duplicated events");
    Need(bridge.Flush(x.Plan).Count == 0 && delivered.Last().State == x.Session.Snapshot(), "Skip not final");
});
Test("CAD-18", "early target defeat cancels unused strikes but keeps visual victory finisher", () => {
    var c = Combat(); c.Enemy.MaxHp = 1; c.Enemy.StaggerThresholds.Clear(); var s = new DuelSession(c, 1, new FixedFaceFixture("HHH"));
    var plan = director.Build(s.Resolve("quick_cut")); Need(AttackClips(plan).Length == 1 && plan.Count(p => p.Finisher) == 1, "Attacked defeated target or lost finisher");
});
Test("CAD-19", "battle reset clears once-only marker state", () => {
    var x = Play("HTH"); var bridge = new CombatAnimationEventBridge(); Need(bridge.Flush(x.Plan).Count > 0, "Empty plan"); bridge.Reset();
    Need(bridge.Flush(x.Plan).Count == x.Events.Count, "Reset retained old event IDs"); var f = new FinisherController(); f.Claim("x"); f.Reset(); Need(f.Claim("x"), "Reset finisher gate failed");
});
Test("CAD-20", "seed replay and durations do not change mathematics", () => {
    var a = new DuelSession(Combat(), 73); var b = new DuelSession(Combat(), 73);
    var ea = a.Resolve("quick_cut"); var eb = b.Resolve("quick_cut");
    Need(JsonSerializer.Serialize(ea) == JsonSerializer.Serialize(eb), "Seed nondeterministic");
    _ = director.Build(ea); var slower = Definitions(); slower.Beats["default"] = .9; _ = new CoinAnimationDirector(slower).Build(eb);
    Need(JsonSerializer.Serialize(a.Journal) == JsonSerializer.Serialize(b.Journal) && a.Draws == b.Draws, "Director changed combat");
});
Test("CAD-21", "synthetic noncontiguous original IDs 1 and 3", () => {
    var x = Play("HTH"); var ev = x.Events.Where(e => !(e.CoinId.EndsWith(":c2") && (e.Roll?.Phase == "Attack" || e.Kind == "Hit"))).ToArray();
    var combo = new ComboSequenceBuilder(defs).Build(ev, "player", "quick_cut");
    Need(combo.Select(c => c.OriginalIndex).SequenceEqual(new[] { 1, 3 }) && combo.Last().Clip == "attack1_head_3", "Survivors renumbered");
    var connected = director.Build(ev).Single(p => p.Section == "Attack" && p.Coin?.OriginalIndex == 3);
    var configured = defs.Skill("quick_cut").Connections.Single(c => c.From == 1 && c.To == 3);
    Need(connected.BlendSeconds == configured.BlendSeconds && connected.OffsetX == configured.OffsetX, "Configured 1→3 connection was not selected");
    var transition = new ComboTransitionController(); var prev = new MotionPose(70, -20, .1f, 1, 1, 1, 0, 0); transition.Begin(prev);
    Need(transition.Evaluate(MotionPose.Rest, 0, .16).X == prev.X && transition.Evaluate(MotionPose.Rest, .16, .16, 8).X == 8, "Discontinuous start/end alignment");
});
Test("CAD-22", "variable four-coin mapping", () => {
    var c = Combat(); c.Skill("quick_cut").CoinCount = 4; var d = Definitions(); d.Skill("quick_cut").Coins.Add(new() { OriginalIndex = 4, Heads = "attack1_head_1", Tails = "attack1_tail_b" }); d.Validate(c);
    c.Skill("iron_rain").Conditions.Add("Unclashable"); var s = new DuelSession(c, 1, new Scripted("HTHT"));
    var plan = new CoinAnimationDirector(d).Build(s.Resolve("quick_cut")); Need(AttackClips(plan).Length == 4 && AttackClips(plan)[3] == "attack1_tail_b", "Hardcoded three-coin limit");
});
Test("CAD-23", "strict clip/marker/reference validation with skill/coin errors", () => {
    foreach (string fault in new[] { "clip", "face", "finisher", "count", "marker", "transition", "audio", "effect", "duplicate" }) {
        var d = Definitions(); switch (fault) {
            case "clip": d.Clips.RemoveAll(x => x.Id == "attack1_head_1"); break;
            case "face": d.Skill("quick_cut").Coins[0].Tails = "missing_tail"; break;
            case "finisher": d.Skill("quick_cut").Finisher = "missing_finish"; break;
            case "count": d.Skill("quick_cut").Coins.RemoveAt(2); break;
            case "marker": d.Clip("attack1_head_1").Sections["Attack"].Markers.Remove("impact"); break;
            case "transition": d.Skill("quick_cut").Connections[0].To = 99; break;
            case "audio": d.Clip("attack1_head_1").Audio = "not_found"; break;
            case "effect": d.Clip("attack1_head_1").Effect = "not_found"; break;
            case "duplicate": d.Clips.Add(d.Clips[0]); break;
        }
        bool failed = false; try { d.Validate(Combat()); } catch (InvalidDataException ex) { failed = true; if (fault is "clip" or "face") Need(ex.Message.Contains("quick_cut") && ex.Message.Contains("moeda 1"), "Error lacks skill and coin"); }
        Need(failed, "Accepted " + fault);
    }
});
Test("CAD-24", "real reversal fixture advances twice then changes direction", () => {
    var s = new DuelSession(Combat(), 2048, new FixedFaceFixture("VIRADA")); var events = s.Resolve("quick_cut");
    var results = events.Where(e => e.Kind == "ExchangeResolved").ToArray();
    Need(results.Select(e => e.Actor).SequenceEqual(new[] { "player", "player", "enemy", "player" }), "Fixture did not reverse advantage");
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest); c.Complete();
    foreach (var result in results) {
        var before = c.Frame; c.BeginExchange(result, events.Single(e => e.Kind == "CoinDestroyed" && e.Exchange == result.Exchange), before.PlayerMotion, before.EnemyMotion);
        Need(c.Sample(0).PlayerX == before.PlayerX && c.Frame.EnemyX == before.EnemyX, "Exchange reset position");
        var contact = c.Sample(.36); Need(Math.Abs(contact.EnemyX - contact.PlayerX - ClashChoreographyController.ContactDistance) < .001, "Weapons never approach contact distance");
        var after = c.Complete(); float direction = result.Actor == "player" ? 1 : -1;
        Need((after.PlayerX - before.PlayerX) * direction > 0 && (after.EnemyX - before.EnemyX) * direction > 0, "Dominance did not move the pair");
    }
    Need(AttackClips(director.Build(events)).SequenceEqual(new[] { "attack1_head_1", "attack1_tail_b" }), "Destroyed original c3 returned in combo");
});
Test("CAD-25", "exchange markers keep contact result destruction order without damage", () => {
    var x = Play("HTH"); var exchangeSteps = x.Plan.Where(p => p.Clash is not null).ToArray();
    Need(exchangeSteps.Length == 3 && exchangeSteps.All(p => p.Section == "SimultaneousClash" && p.Exchange is not null), "Missing structured choreography steps");
    var bridge = new CombatAnimationEventBridge();
    foreach (var step in exchangeSteps) {
        var contact = bridge.Deliver(step, "contact");
        Need(contact.Last().Kind == "ExchangeResolved" && contact.SkipLast(1).All(e => e.Roll?.Phase == "Clash"), "Contact must reveal all original rolls followed by result");
        Need(bridge.Deliver(step, "knockback").Single().Kind == "CoinDestroyed", "Coin destroyed before knockback");
        Need(step.Markers.Values.SelectMany(e => e).All(e => e.Damage is null && e.State.Player.Hp == 120 && e.State.Enemy.Hp == 135), "Exchange caused HP loss");
    }
});
Test("CAD-26", "long synthetic push sequences respect arena and remain continuous", () => {
    var example = Play("HHH").Events.First(e => e.Kind == "ExchangeResolved");
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest); c.Complete();
    foreach (string side in new[] { "player", "enemy" }) for (int exchange = 0; exchange < 50; exchange++) {
        var before = c.Frame; c.BeginExchange(example with { Actor = side }, null, before.PlayerMotion, before.EnemyMotion);
        var prior = c.Sample(0);
        for (int frame = 1; frame <= 120; frame++) {
            var next = c.Sample(frame / 120.0);
            Need(next.PlayerX >= ClashChoreographyController.ArenaLeft && next.EnemyX <= ClashChoreographyController.ArenaRight && next.EnemyX - next.PlayerX >= ClashChoreographyController.ContactDistance - .001, "Bounds/crossing failed");
            Need(Math.Abs(next.PlayerX - prior.PlayerX) < 6 && Math.Abs(next.EnemyX - prior.EnemyX) < 6, "Position discontinuity");
            Need(next.CameraZoom <= 1.1 && Math.Abs(next.Shake) <= 2.21, "Excessive camera movement"); prior = next;
        }
        c.Complete();
    }
});
Test("CAD-27", "tied exchange blocks without awarding movement dominance", () => {
    var combat = Combat(); combat.MaxExchanges = 1;
    foreach (string id in new[] { "quick_cut", "iron_rain" }) { combat.Skill(id).BasePower = 5; combat.Skill(id).CoinPower = 0; }
    var events = new DuelSession(combat, 1).Resolve("quick_cut"); var result = events.Single(e => e.Kind == "ExchangeResolved");
    var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest); c.Complete(); var before = c.Frame;
    c.BeginExchange(result, null, before.PlayerMotion, before.EnemyMotion); var contact = c.Sample(.34);
    Need(contact.PlayerReaction == ClashReaction.SuccessfulBlock && contact.EnemyReaction == ClashReaction.SuccessfulBlock, "Tie missing mutual block");
    var after = c.Complete(); Need(after.PlayerX == before.PlayerX && after.EnemyX == before.EnemyX && !events.Any(e => e.Kind == "CoinDestroyed"), "Tie invented a loser");
});
Test("CAD-28", "light recoil and final broken guard use distinct reactions", () => {
    var events = Play("HHH").Events; var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest); c.Complete();
    foreach (var result in events.Where(e => e.Kind == "ExchangeResolved")) {
        c.BeginExchange(result, events.Single(e => e.Kind == "CoinDestroyed" && e.Exchange == result.Exchange), c.Frame.PlayerMotion, c.Frame.EnemyMotion);
        Need(c.Sample(.2).EnemyReaction == ClashReaction.SuccessfulBlock && c.Sample(.43).EnemyReaction == ClashReaction.BrokenBlock, "Missing guard phases");
        Need(c.Sample(.58).EnemyReaction == (result.Exchange == 3 ? ClashReaction.StrongRecoil : ClashReaction.LightRecoil), "Recoil not distinguished");
        if (result.Exchange == 3) Need(c.Sample(.75).EnemyReaction == ClashReaction.OffBalance, "Final guard not destabilized");
        Need(c.Sample(.95).EnemyReaction == ClashReaction.Recovery, "Missing recovery"); c.Complete();
    }
});
Test("CAD-29", "animation progress pause recovery and reset preserve positions", () => {
    var x = Play("HHH"); var c = new ClashChoreographyController(); c.BeginPreparation(MotionPose.Rest, MotionPose.Rest); c.Complete();
    c.BeginExchange(x.Events.First(e => e.Kind == "ExchangeResolved"), null, c.Frame.PlayerMotion, c.Frame.EnemyMotion);
    Need(c.Sample(.57) == c.Sample(.57), "Same animation time changed pose"); var end = c.Complete();
    c.BeginRecovery(end.PlayerMotion, end.EnemyMotion); Need(c.Sample(0).PlayerX == end.PlayerX, "Recovery teleported at start");
    var home = c.Complete(); Need(home.PlayerX == 365 && home.EnemyX == 1075 && home.CameraCenter == 720 && home.CameraZoom == 1, "Recovery missed home");
    c.Reset(); Need(!c.IsAnimating && c.Frame.Phase == "Planning", "Reset retained action");
});
Test("CAD-30", "new spatial steps preserve every original event and final recovery", () => {
    var s = new DuelSession(Combat(), 2048, new FixedFaceFixture("VIRADA")); var events = s.Resolve("quick_cut"); string original = JsonSerializer.Serialize(events);
    var plan = director.Build(events); var bridge = new CombatAnimationEventBridge(); var delivered = bridge.Flush(plan);
    Need(JsonSerializer.Serialize(delivered) == original && JsonSerializer.Serialize(events) == original, "Spatial choreography altered journal");
    Need(plan.Last().Clip == "@recovery" && plan.Last().Markers["ready"].Single().Kind == "RoundPrepared", "Next turn precedes recovery");
    Need(plan.Single(p => p.Finisher).Markers.Count == 0, "Choreography finisher gained damage");
});
var output = Path.Combine(root, args.Length > 1 ? args[1] : "TestResults/SimultaneousClash/LegacyDirector"); Directory.CreateDirectory(output);
bool passed = results.All(x => (bool)x.GetType().GetProperty("passed")!.GetValue(x)!);
File.WriteAllText(Path.Combine(output, "director-tests.json"), JsonSerializer.Serialize(new { passed, tests = results, utc = DateTime.UtcNow }, AnimationDefinitions.Json));
var fixture = Play("HTH"); File.WriteAllText(Path.Combine(output, "HTH-plan.json"), JsonSerializer.Serialize(fixture.Plan, AnimationDefinitions.Json));
Console.WriteLine($"COIN_DIRECTOR_TESTS {(passed ? "PASS" : "FAIL")} {results.Count}"); return passed ? 0 : 1;

sealed class Scripted(string faces) : IDuelRandom { private int i; public double Next() => i < faces.Length ? faces[i++] == 'H' ? 0 : .99999 : .99999; }
