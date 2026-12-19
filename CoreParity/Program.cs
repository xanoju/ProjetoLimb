using System.Security.Cryptography;
using System.Text.Json;
using Threadbound.Core.Duel;

string root = Path.GetFullPath(args[0]), mode = args[1];
var scenarios = new List<object>();
foreach (uint seed in new uint[] { 0, 1, 7, 73, 2048, 84621 }) for (int pattern = 0; pattern < 3; pattern++) {
    var catalog = DuelCatalog.Load(Path.Combine(root, "Data/Duel/duel.json"));
    var session = new DuelSession(catalog, seed);
    var choices = new List<string>();
    while (session.Phase == "Planning" && choices.Count < 12) {
        string skill = catalog.Player.Skills[(choices.Count + pattern) % 3]; choices.Add(skill); session.Resolve(skill);
    }
    scenarios.Add(new { id = $"seed-{seed}-pattern-{pattern}", seed, pattern, choices, draws = session.Draws, events = session.Journal, coins = session.CoinHistory, final = session.Snapshot() });
}
string payload = JsonSerializer.Serialize(scenarios, new JsonSerializerOptions { WriteIndented = true });
string output = Path.GetFullPath(Path.Combine(root, args.Length > 2 ? args[2] : "TestResults/SimultaneousClash")); Directory.CreateDirectory(output);
string baseline = Path.Combine(output, "core-before.json");
var sourcePaths = Directory.GetFiles(Path.Combine(root, "Core"), "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !p.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar)).Append(Path.Combine(root, "Data/Duel/duel.json")).Order().ToArray();
var hashes = sourcePaths.ToDictionary(p => Path.GetRelativePath(root, p), p => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(p))));
if (mode == "--record") {
    if (File.Exists(baseline)) throw new IOException("Baseline already exists; refusing to overwrite it.");
    File.WriteAllText(baseline, payload); File.WriteAllText(Path.Combine(output, "core-before-hashes.json"), JsonSerializer.Serialize(hashes, new JsonSerializerOptions { WriteIndented = true }));
    File.WriteAllText(Path.Combine(output, "baseline-created.json"), JsonSerializer.Serialize(new { utc = DateTime.UtcNow, scenarios = scenarios.Count, sha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(baseline))) }));
    Console.WriteLine($"CORE_BASELINE_RECORDED {scenarios.Count} complete scenarios before visual changes"); return 0;
}
if (mode != "--verify") throw new ArgumentException("Use --record or --verify");
string actual = Path.Combine(output, "core-after.json"); File.WriteAllText(actual, payload);
var beforeHashes = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(output, "core-before-hashes.json")))!;
bool sourceEqual = beforeHashes.Count == hashes.Count && hashes.All(kv => beforeHashes.GetValueOrDefault(kv.Key) == kv.Value);
bool identical = File.ReadAllText(baseline) == payload;
var beforeDoc = JsonDocument.Parse(File.ReadAllText(baseline)); var afterDoc = JsonDocument.Parse(payload);
var perScenario = beforeDoc.RootElement.EnumerateArray().Zip(afterDoc.RootElement.EnumerateArray(), (a, b) => new { id = a.GetProperty("id").GetString(), identical = a.GetRawText() == b.GetRawText(), draws = b.GetProperty("draws").GetInt32(), eventCount = b.GetProperty("events").GetArrayLength() }).ToArray();
File.WriteAllText(Path.Combine(output, "core-parity.json"), JsonSerializer.Serialize(new { passed = identical && sourceEqual, utc = DateTime.UtcNow, scenarios = scenarios.Count, sourceEqual, byteIdenticalJournal = identical, beforeSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(baseline))), afterSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(actual))), perScenario }, new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"CORE_PARITY {(identical && sourceEqual ? "PASS" : "FAIL")} {scenarios.Count} scenarios; source unchanged={sourceEqual}");
return identical && sourceEqual ? 0 : 1;
