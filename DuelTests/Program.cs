using System.Text.Json;
using Threadbound.Core;
using Threadbound.Core.Duel;

string root = Path.GetFullPath(args.Length > 0 ? args[0] : "..");
string source = Path.Combine(root, "Data/Duel/duel.json");
var results = new List<object>();
void Test(string name, Action test) { try { test(); results.Add(new { name, passed = true }); Console.WriteLine("PASS " + name); } catch (Exception ex) { results.Add(new { name, passed = false, error = ex.Message }); Console.WriteLine("FAIL " + name + ": " + ex); } }
void Need(bool condition, string message) { if (!condition) throw new Exception(message); }
void Near(double a, double b) => Need(Math.Abs(a - b) < 1e-9, $"{a} != {b}");
DuelCatalog Data() => DuelCatalog.Load(source);
DuelCatalog Fixture() {
    var c = Data(); foreach (var f in new[] { c.Player, c.Enemy }) { f.MaxHp = 1000; f.Sanity = 0; f.StaggerThresholds.Clear(); }
    foreach (var s in c.Skills) { s.Effects.Clear(); s.ClashModifier = 0; }
    return c;
}
Test("sanity limits / negative-coin expectations", () => {
    Near(RulesMath.Heads(-99), .05); Near(RulesMath.Heads(99), .95); Near(RulesMath.Heads(0), .5);
    var c = Data(); var neg = c.Skill("last_breath");
    Near(DuelMath.Distribution(neg, 3, .05).Sum(x => x.Key * x.Value), 11.55);
    Near(DuelMath.Distribution(neg, 3, .95).Sum(x => x.Key * x.Value), 3.45);
    Need(DuelMath.Distribution(neg, 2, .5).Keys.Min() == 6, "Lost negative coin must increase minimum");
});
Test("first exchange exact probabilities from independent enumeration", () => {
    var a = new DuelSkill { BasePower = 4, CoinPower = 2, CoinCount = 3, OffenseLevel = 10 };
    var b = new DuelSkill { BasePower = 5, CoinPower = 1, CoinCount = 2, OffenseLevel = 10 };
    var odds = DuelMath.Exchange(a, 3, .5, b, 2, .5); Near(odds.Win, 19.0 / 32); Near(odds.Tie, 6.0 / 32); Near(odds.Loss, 7.0 / 32);
    var forecast = DuelMath.Forecast(a, .5, b, .5, 64); Near(forecast.ClashWin + forecast.ClashLoss + forecast.ClashDraw, 1);
    Need(Math.Abs(forecast.ClashWin - odds.Win) > .01, "Full clash cannot equal first-exchange chance by assumption");
});
Test("documented four-exchange fixture / identity / destruction / attack reroll", () => {
    var c = Fixture(); c.Skill("iron_rain").BasePower = 5; c.Skill("iron_rain").CoinPower = 1; c.Skill("iron_rain").CoinCount = 2;
    var rng = new ScriptRandom("HTTHH" + "HTHT" + "HHHH" + "HTT" + "TH");
    var s = new DuelSession(c, 42, rng); var events = s.Resolve("quick_cut");
    Need(events.Count(e => e.Kind == "ExchangeResolved") == 4, "Expected four exchanges");
    Need(events.Count(e => e.Kind == "CoinDestroyed") == 3, "Tie must not destroy coin");
    Need(events.Single(e => e.Kind == "ClashWon").Actor == "player", "Player should win");
    var attacks = events.Where(e => e.Kind == "CoinRolled" && e.Roll!.Phase == "Attack").ToArray();
    Need(attacks.Length == 2 && attacks[0].Roll!.PowerAfter == 4 && attacks[1].Roll!.PowerAfter == 6, "Attack rolls T,H accumulate independently");
    Need(attacks.All(e => e.Roll!.Draw > 16), "Attack must consume fresh draws");
    Near(attacks[0].Roll!.Probability, .66); Need(s.Draws == 18 && rng.Consumed == 18, "All draws accounted");
    Need(s.CoinHistory.Single(c => c.Id.EndsWith("quick_cut:c3")).Destroyed, "Last player coin lost");
    Need(s.CoinHistory.Single(c => c.Id.EndsWith("quick_cut:c1")).History.Count == 5, "Stable identity spans exchanges and attack");
    Need(events.Where(e => e.Kind == "Hit").Select(e => e.Damage!.Calculated).SequenceEqual(new[] { 4, 6 }), "Independent expected damage 4,6");
});
Test("negative attack accumulation H,T,H and per-coin effects", () => {
    var c = Fixture(); c.Skill("iron_rain").Conditions = ["Unclashable"]; c.Enemy.MaxHp = 1000;
    c.Skill("last_breath").Effects = [new() { Trigger = "OnTailsHit", Coin = 2, Operation = "Sanity", Amount = -4 }];
    var s = new DuelSession(c, 1, new ScriptRandom("HTH", .99)); var ev = s.Resolve("last_breath");
    Need(ev.Where(e => e.Actor == "player" && e.Roll?.Phase == "Attack").Select(e => e.Roll!.PowerAfter).SequenceEqual(new[] { 9, 9, 6 }), "Negative accumulation");
    Need(ev.Count(e => e.Kind == "SanityChanged" && e.Actor == "player") == 1, "Per-coin tails hook exactly once");
    Need(!ev.Any(e => e.Kind == "ClashStarted"), "Unclashable must not be forced into clash");
});
Test("guaranteed ties / bounded draw without arbitrary destruction", () => {
    var c = Fixture(); c.MaxExchanges = 3;
    foreach (var id in new[] { "quick_cut", "iron_rain" }) { c.Skill(id).BasePower = 5; c.Skill(id).CoinPower = 0; }
    var s = new DuelSession(c, 1); var p = s.Preview("quick_cut"); Near(p.ClashDraw, 1);
    var ev = s.Resolve("quick_cut"); Need(ev.Count(e => e.Kind == "ExchangeResolved") == 3, "Bounded exchanges");
    Need(ev.Any(e => e.Kind == "ClashDraw") && !ev.Any(e => e.Kind is "Hit" or "CoinDestroyed"), "No damage/destruction on technical draw");
});
Test("clash-only modifier excluded from attack / offense bonus", () => {
    var c = Fixture(); c.Skill("quick_cut").ClashModifier = 30; c.Skill("quick_cut").OffenseLevel = 16;
    var s = new DuelSession(c, 1, new ScriptRandom("", .99)); var ev = s.Resolve("quick_cut");
    Need(ev.First(e => e.Kind == "ExchangeResolved").PlayerPower == 36, "4+30+floor(6/3)");
    Need(ev.First(e => e.Kind == "Hit").Damage!.AttackPower == 4, "Clash modifiers leaked into attack");
});
Test("damage groups / resistance / shield / HP clamp / overkill", () => {
    var skill = new DuelSkill { OffenseLevel = 10, Physical = "Slash", Affinity = "Ember" };
    // Fighter HP is session-owned, so use actual initialized state.
    var c = Fixture(); c.Enemy.MaxHp = 7; c.Enemy.Physical["Slash"] = 2; c.Enemy.Affinities["Ember"] = 2;
    var s = new DuelSession(c, 1); var d = DuelMath.Damage(10, skill, s.Enemy, 0);
    Need(d.Calculated == 30 && d.HpLost == 7 && d.Overkill == 23, "Additive resistance groups and overkill");
    c.Enemy.MaxHp = 100; c.Enemy.Affinities["Ember"] = .5;
    var rationalTarget = new DuelSession(c, 1).Enemy;
    skill.OffenseLevel = 15; skill.StaticDamageModifier = .2; skill.DynamicDamageModifier = .1;
    var rational = DuelMath.Damage(10, skill, rationalTarget, 2);
    Near(rational.Raw, 7183.0 / 300); Need(rational.Calculated == 23, "Rational level term must not be prematurely rounded");
    skill.DynamicDamageModifier = -1;
    Need(DuelMath.Damage(100, skill, rationalTarget, 0).Calculated == 5, "Explicit 5% minimum policy");
    c = Fixture(); c.Enemy.Skills = ["iron_guard", "crusher", "iron_rain"]; c.Skill("iron_guard").BasePower = 6; c.Skill("iron_guard").CoinPower = 0;
    c.Skill("quick_cut").BasePower = 10; c.Skill("quick_cut").CoinPower = 0; c.Skill("quick_cut").CoinCount = 1;
    var guarded = new DuelSession(c, 1, new ScriptRandom("", .99)); var hit = guarded.Resolve("quick_cut").Single(e => e.Kind == "Hit").Damage!;
    Need(hit.Calculated == 10 && hit.Absorbed == 6 && hit.HpLost == 4, "Guard must absorb before HP");
    Need(guarded.Enemy.Shield == 0, "Shield expires at next round");
});
Test("stagger applies after triggering hit; skips next round then recovers", () => {
    var c = Fixture(); c.Enemy.MaxHp = 100; c.Enemy.StaggerThresholds = [90];
    c.Enemy.Skills = ["iron_guard", "crusher", "iron_rain"]; c.Skill("iron_guard").BasePower = c.Skill("iron_guard").CoinPower = 0;
    c.Skill("quick_cut").BasePower = 10; c.Skill("quick_cut").CoinPower = 0; c.Skill("quick_cut").CoinCount = 1;
    var s = new DuelSession(c, 1); var first = s.Resolve("quick_cut");
    Need(first.Single(e => e.Kind == "Hit").Damage!.Calculated == 10, "Do not apply stagger retroactively");
    Need(s.Round == 2 && !s.Enemy.CanAct(2) && s.Enemy.Hp == 90, "Stagger must persist next round");
    var second = s.Resolve("quick_cut"); Need(second.Single(e => e.Kind == "Hit").Damage!.Calculated == 20, "Stagger physical resistance = 2");
    Need(!second.Any(e => e.Kind == "ClashStarted") && s.Enemy.CanAct(3) && s.Enemy.StaggerLevel == 0, "Recovery and justified unopposed action");
});
Test("no auto battle / preview and selection do not draw RNG", () => {
    var s = new DuelSession(Data(), 2048); var before = JsonSerializer.Serialize(s.Snapshot());
    for (int k = 0; k < 10; k++) foreach (var id in s.Catalog.Player.Skills) _ = s.Preview(id);
    Need(s.Draws == 0 && s.Journal.Count == 1 && JsonSerializer.Serialize(s.Snapshot()) == before, "Planning changed state");
    bool rejected = false; try { s.Resolve("crusher"); } catch (ArgumentException) { rejected = true; }
    Need(rejected && s.Draws == 0, "Invalid player skill must be rejected before mutation");
});
Test("enemy intent remains committed and both victory and defeat terminate", () => {
    bool won = false, lost = false;
    for (uint seed = 1; seed <= 40; seed++) {
        var s = new DuelSession(Data(), seed); int steps = 0;
        while (s.Phase == "Planning" && steps++ < 60) {
            string intent = s.Intent.Id; _ = s.Preview("quick_cut"); _ = s.Preview("heavy_blow"); Need(s.Intent.Id == intent, "Intent changed after player selection");
            s.Resolve(s.Catalog.Player.Skills[(int)seed % 3]);
        }
        Need(s.Phase != "Planning", "Duel did not terminate in 60 rounds");
        won |= s.Phase == "Won"; lost |= s.Phase == "Lost";
        int count = s.Journal.Count; bool rejected = false; try { s.Resolve("quick_cut"); } catch (InvalidOperationException) { rejected = true; }
        Need(rejected && count == s.Journal.Count, "Closed duel accepted another turn");
        Need(s.CoinHistory.Select(c => c.Id).Distinct().Count() == s.CoinHistory.Count, "Duplicate coin identity across turns");
    }
    Need(won && lost, "Need actual win and loss scenarios");
});
Test("seed replay reproduces entire event journal and coin histories", () => {
    string Play() { var s = new DuelSession(Data(), 2048); for (int i = 0; i < 30 && s.Phase == "Planning"; i++) s.Resolve(s.Catalog.Player.Skills[i % 3]); return JsonSerializer.Serialize(new { s.Journal, s.CoinHistory }); }
    Need(Play() == Play(), "Determinism mismatch");
});
Test("strict editable-data validation rejects unsupported or ambiguous rules", () => {
    foreach (string fault in new[] { "condition", "trigger", "probability", "coin", "duplicate", "vfx" }) {
        var c = Data(); switch (fault) {
            case "condition": c.Skills[0].Conditions = ["AutoWin"]; break;
            case "trigger": c.Skills[0].Effects[0].Trigger = "OnMagic"; break;
            case "probability": c.Player.HeadsOverride = double.NaN; break;
            case "coin": c.Skills[0].Effects[0].Coin = 4; break;
            case "duplicate": c.Player.Skills[1] = c.Player.Skills[0]; break;
            case "vfx": c.Skills[0].Vfx = "missing"; break;
        }
        bool threw = false; try { c.Validate(); } catch (InvalidDataException) { threw = true; } Need(threw, fault + " accepted");
    }
});
Test("extreme SP and unequal coins: normalized forecasts match independent Monte Carlo", () => {
    var c = Fixture(); var a = c.Skill("last_breath"); var b = c.Skill("crusher");
    double exact = DuelMath.Forecast(a, .05, b, .8, 64).ClashWin;
    var random = new Random(143); int wins = 0, runs = 12000;
    for (int run = 0; run < runs; run++) {
        int n = 3, m = 2;
        for (int ex = 0; n > 0 && m > 0 && ex < 64; ex++) {
            int x = 12, y = 6;
            for (int i = 0; i < n; i++) if (random.NextDouble() < .05) x -= 3;
            for (int i = 0; i < m; i++) if (random.NextDouble() < .8) y += 3;
            if (x > y) m--; else if (y > x) n--;
        }
        if (m == 0) wins++;
    }
    Need(Math.Abs((double)wins / runs - exact) < .018, "Forecast differs from independent sampler");
});
string outDir = Path.Combine(root, args.Length>1?args[1]:"TestResults/DuelMode2"); Directory.CreateDirectory(outDir);
bool passed = results.All(x => (bool)x.GetType().GetProperty("passed")!.GetValue(x)!);
File.WriteAllText(Path.Combine(outDir, "core-results.json"), JsonSerializer.Serialize(new { passed, utc = DateTime.UtcNow, tests = results }, DuelCatalog.Json));
var audit = new DuelSession(Data(), 2048);
for (int i = 0; audit.Phase == "Planning" && i < 40; i++) audit.Resolve(audit.Catalog.Player.Skills[i % 3]);
File.WriteAllText(Path.Combine(outDir, "sample-duel.json"), JsonSerializer.Serialize(new { seed = audit.Seed, policy = audit.Catalog.Policy, catalog = audit.Catalog, state = audit.Snapshot(), events = audit.Journal, coins = audit.CoinHistory }, DuelCatalog.Json));
Console.WriteLine($"DUEL_TESTS {(passed ? "PASS" : "FAIL")} {results.Count} scenarios");
return passed ? 0 : 1;

sealed class ScriptRandom(string faces, double fallback = .99) : IDuelRandom {
    public int Consumed { get; private set; }
    public double Next() { int i = Consumed++; return i < faces.Length ? faces[i] == 'H' ? .001 : .999 : fallback; }
}
