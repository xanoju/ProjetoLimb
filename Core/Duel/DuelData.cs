using System.Text.Json;
using System.Text.Json.Serialization;

namespace Threadbound.Core.Duel;

// This mode has an explicit, limited ruleset. It does not change BattleSession.
public sealed class DuelEffect {
    public string Trigger { get; set; } = "OnHit";
    public int? Coin { get; set; }
    public string Target { get; set; } = "Self";
    public string Operation { get; set; } = "Sanity";
    public int Amount { get; set; }
}
public sealed class DuelSkill {
    public int? HeadsModifier { get; set; }
    public int TailsModifier { get; set; }
    public bool Retain { get; set; }
    public string? EvolutionId { get; set; }
    public Dictionary<string,string> Evolution { get; set; } = [];
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string Icon { get; set; } = "blade";
    public string Kind { get; set; } = "Attack";
    public int BasePower { get; set; }
    public int CoinPower { get; set; }
    public int CoinCount { get; set; }
    public string Physical { get; set; } = "Slash";
    public string Affinity { get; set; } = "Ember";
    public int OffenseLevel { get; set; } = 10;
    public int ClashModifier { get; set; }
    public int FinalPowerModifier { get; set; }
    public double StaticDamageModifier { get; set; }
    public double DynamicDamageModifier { get; set; }
    public List<DuelEffect> Effects { get; set; } = [];
    public string Animation { get; set; } = "slash";
    public string Vfx { get; set; } = "gold";
    public string Audio { get; set; } = "metal";
    public List<string> Conditions { get; set; } = [];
    public bool Offensive => Kind == "Attack";
    public bool Clashable => Offensive && !Conditions.Contains("Unclashable");
    public int Minimum => Math.Max(0, BasePower + FinalPowerModifier + Math.Min(0, CoinPower * CoinCount));
    public int Maximum => Math.Max(0, BasePower + FinalPowerModifier + Math.Max(0, CoinPower * CoinCount));
}
public sealed class DuelFighterDef {
    public List<DeckCardDefinition> Deck { get; set; } = [];
    public List<PassiveDefinition> Passives { get; set; } = [];
    public string Name { get; set; } = "";
    public string? SpecialSkill { get; set; }
    public int MaxHp { get; set; }
    public int Sanity { get; set; }
    public int DefenseLevel { get; set; } = 10;
    public double? HeadsOverride { get; set; }
    public List<int> StaggerThresholds { get; set; } = [];
    public Dictionary<string, double> Physical { get; set; } = [];
    public Dictionary<string, double> Affinities { get; set; } = [];
    public List<string> Skills { get; set; } = [];
}
public sealed class DuelCatalog {
    public string Policy { get; set; } = "duel-lab-v1";
    public int MaxExchanges { get; set; } = 64;
    public DuelFighterDef Player { get; set; } = new();
    public DuelFighterDef Enemy { get; set; } = new();
    public List<DuelSkill> Skills { get; set; } = [];
    public static readonly JsonSerializerOptions Json = new() {
        PropertyNameCaseInsensitive = true, WriteIndented = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    public static DuelCatalog Load(string path) {
        var data = JsonSerializer.Deserialize<DuelCatalog>(File.ReadAllText(path), Json)
            ?? throw new InvalidDataException("Dados do duelo vazios.");
        data.Validate(); return data;
    }
    public DuelSkill Skill(string id) => Skills.Single(s => s.Id == id);
    public void Validate() {
        void Need(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }
        Need(Policy is "duel-lab-v1" or "threadbound-v2" && MaxExchanges is >= 1 and <= 128, "Política ou limite de trocas inválido.");
        Need(Skills.Count > 0 && Skills.All(s => !string.IsNullOrWhiteSpace(s.Id)) && Skills.Select(s => s.Id).Distinct().Count() == Skills.Count, "IDs de skills inválidos.");
        foreach (var s in Skills) {
            Need(!string.IsNullOrWhiteSpace(s.Name) && s.Kind is "Attack" or "Guard", "Tipo de skill não suportado.");
            Need(s.CoinCount is >= 1 and <= 12 && s.BasePower is >= 0 and <= 100 && s.CoinPower is >= -30 and <= 30 && s.OffenseLevel is >= 1 and <= 1000, "Poder/moedas/nível fora do domínio.");
            Need(Math.Abs(s.ClashModifier) <= 30 && Math.Abs(s.FinalPowerModifier) <= 30, "Modificador de poder inválido.");
            Need(double.IsFinite(s.StaticDamageModifier) && Math.Abs(s.StaticDamageModifier) <= 5 && double.IsFinite(s.DynamicDamageModifier) && s.DynamicDamageModifier is >= -1 and <= 5, "Modificador de dano inválido.");
            Need(new[] { "Slash", "Pierce", "Blunt" }.Contains(s.Physical) && new[] { "Ember", "Tide", "Thorn", "Gale", "Gloom", "Gold", "Spark" }.Contains(s.Affinity), "Tipo/afinidade inválido.");
            Need(s.Conditions.All(x => x == "Unclashable"), "Condição não implementada.");
            Need(new[] { "slash", "heavy", "recoil", "guard" }.Contains(s.Animation) && new[] { "gold", "red", "blue" }.Contains(s.Vfx) && new[] { "metal", "heavy", "hollow" }.Contains(s.Audio) && new[] { "blade", "hammer", "thorn", "shield" }.Contains(s.Icon), "Apresentação não suportada.");
            foreach (var e in s.Effects) {
                Need(new[] { "OnClashWin", "OnClashLose", "OnHit", "OnHeadsHit", "OnTailsHit", "SkillEnd" }.Contains(e.Trigger), "Gatilho não implementado.");
                Need(e.Target is "Self" or "Enemy" && e.Operation is "Sanity" or "Shield" or "Burn", "Efeito não implementado.");
                Need(e.Coin is null || e.Coin >= 1 && e.Coin <= s.CoinCount, "Índice de moeda inválido.");
                Need(Math.Abs(e.Amount) <= 45 && (e.Operation == "Sanity" || e.Amount >= 0), "Magnitude inválida.");
                Need(e.Coin is null || e.Trigger is "OnHit" or "OnHeadsHit" or "OnTailsHit", "Gatilho sem moeda não aceita índice.");
            }
        }
        foreach (var f in new[] { Player, Enemy }) {
            Need(f.SpecialSkill is null || Skills.Any(s => s.Id == f.SpecialSkill && s.Offensive), "Especial inválido.");
            Need(f.SpecialSkill is null || !f.Skills.Contains(f.SpecialSkill), "O especial não pode ser uma carta comum: isso permitiria ignorar seu custo.");
            Need(f.MaxHp is >= 1 and <= 10000 && f.Sanity is >= -45 and <= 45 && f.DefenseLevel is >= 1 and <= 1000, "Estado inicial inválido.");
            Need(f.Skills.Count >= 1 && f.Skills.Distinct().Count() == f.Skills.Count && f.Skills.All(id => Skills.Any(s => s.Id == id)), "Cada lutador precisa de skills distintas registradas.");
            Need(f.HeadsOverride is null || double.IsFinite(f.HeadsOverride.Value) && f.HeadsOverride is >= 0 and <= 1, "Override de probabilidade inválido.");
            Need(f.StaggerThresholds.Count <= 3 && f.StaggerThresholds.Distinct().Count() == f.StaggerThresholds.Count && f.StaggerThresholds.All(v => v > 0 && v < f.MaxHp), "Limiares inválidos.");
            Need(f.Physical.Keys.All(k => new[] { "Slash", "Pierce", "Blunt" }.Contains(k)) && f.Affinities.Keys.All(k => new[] { "Ember", "Tide", "Thorn", "Gale", "Gloom", "Gold", "Spark" }.Contains(k)), "Resistência desconhecida.");
            Need(f.Physical.Values.Concat(f.Affinities.Values).All(v => double.IsFinite(v) && v is >= 0 and <= 3), "Resistência inválida.");
            CombatV2Validation.Validate(f,this);
        }
    }
}

public interface IDuelRandom { double Next(); }
// Deliberately our own RNG, never presented as the original game's generator.
public sealed class DuelRandom(uint seed) : IDuelRandom {
    public uint State { get; private set; } = seed == 0 ? 0x9e3779b9u : seed;
    public double Next() { uint x = State; x ^= x << 13; x ^= x >> 17; x ^= x << 5; State = x; return (x + .5) / 4294967296.0; }
}
public sealed record DuelRoll(int Draw, string Phase, int Exchange, double Sample, double Probability, bool Heads, int Contribution, int PowerBefore, int PowerAfter);
public sealed class DuelCoin {
    public string Id { get; init; } = "";
    public int Index { get; init; }
    public int Power { get; init; }
    public bool Destroyed { get; internal set; }
    public List<DuelRoll> History { get; } = [];
}
public sealed class DuelFighter {
    public string Id { get; init; } = "";
    public DuelFighterDef Def { get; init; } = new();
    public int Hp { get; internal set; }
    public int Sp { get; internal set; }
    public int SpecialCharges { get; internal set; }
    public int Shield { get; internal set; }
    public int Burn { get; internal set; }
    public int StaggerLevel { get; internal set; }
    public int StaggerThroughRound { get; internal set; }
    public HashSet<int> UsedThresholds { get; } = [];
    public bool CanAct(int round) => Hp > 0 && StaggerThroughRound < round;
    public double Heads => Def.HeadsOverride ?? RulesMath.Heads(Sp);
}
public sealed record DuelFighterView(string Id, string Name, int Hp, int MaxHp, int Sp, int Shield, int Burn, int Stagger, bool CanAct, double Heads, int SpecialCharges = 0);
public sealed record DuelCoinView(string Id, int Index, int Power, bool Destroyed, bool? Heads, int? Value = null);
public sealed record DuelSnapshot(int Round, string Phase, DuelFighterView Player, DuelFighterView Enemy, CombatV2View? V2 = null);
public sealed record DuelDamage(int AttackPower, int Offense, int Defense, double Physical, double Affinity, double LevelTerm,
    int ClashExchanges, double StaticGroup, double DynamicGroup, double Raw, int Calculated, int Absorbed, int HpLost, int Overkill, string Policy);
public sealed record DuelEvent(int Sequence, string Kind, string Actor, string Target, string Skill, int Exchange, int PlayerPower, int EnemyPower,
    string CoinId, DuelRoll? Roll, DuelDamage? Damage, string Text, DuelSnapshot State, DuelCoinView[] PlayerCoins, DuelCoinView[] EnemyCoins,
    int CardIndex = 0, string CardInstanceId = "", string OpponentCardId = "", string Ruleset = "duel-lab-v1");
public sealed record DuelForecast(bool IsClash, double Win, double Tie, double Loss, double ClashWin, double ClashDraw, double ClashLoss, string Reason);
