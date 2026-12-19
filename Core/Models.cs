using System.Text.Json;
using System.Text.Json.Serialization;

namespace Threadbound.Core;

public enum SkillKind { Attack, Guard, Evade, Counter, Limit }
public enum BattlePhase { Preparing, Planning, Resolving, Won, Lost }
public enum StatusKind { Burn, Bleed, Rupture, Tremor, Sinking, Poise, Charge, Haste, Bind, Protection, Vulnerable, Power, Paralyze }
public enum Affinity { Ember, Tide, Thorn, Gale, Gloom, Gold, Spark }
public enum AttackType { Slash, Pierce, Blunt }
public sealed class CoinDef { public int Power { get; set; } public bool Unbreakable { get; set; } public bool Excision { get; set; } }
public sealed class EffectDef {
    public string Trigger { get; set; } = "OnHit";
    public string Target { get; set; } = "Enemy";
    public string Operation { get; set; } = "Status";
    public StatusKind Status { get; set; }
    public int Potency { get; set; }
    public int Count { get; set; }
}
public sealed class SkillDef {
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public SkillKind Kind { get; set; }
    public Affinity Affinity { get; set; }
    public AttackType AttackType { get; set; }
    public int BasePower { get; set; }
    public int LevelModifier { get; set; }
    public List<CoinDef> Coins { get; set; } = [];
    public List<EffectDef> Effects { get; set; } = [];
    public int SanityCost { get; set; }
    public int ResourceCost { get; set; }
    public int Rank { get; set; } = 1;
    public int RequiredLevel { get; set; }
    public bool IsOffensive => Kind is SkillKind.Attack or SkillKind.Limit;
}
public sealed class UnitDef {
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Role { get; set; } = "";
    public string Color { get; set; } = "#50cfc4";
    public int Level { get; set; } = 5;
    public int MaxHp { get; set; } = 100;
    public int DefenseModifier { get; set; }
    public int MinSpeed { get; set; } = 3;
    public int MaxSpeed { get; set; } = 7;
    public bool HasSanity { get; set; } = true;
    public string Ai { get; set; } = "pattern";
    public int ActionSlots { get; set; } = 1;
    public Dictionary<AttackType,double> Physical { get; set; } = [];
    public Dictionary<Affinity,double> Resistances { get; set; } = [];
    public List<string> Skills { get; set; } = [];
    public List<string> Pattern { get; set; } = [];
    public List<EffectDef> Passives { get; set; } = [];
}
public sealed class EncounterDef {
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public List<List<string>> Waves { get; set; } = [];
    public int Reward { get; set; } = 25;
}
public sealed class DungeonNode {
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Kind { get; set; } = "Battle";
    public string Encounter { get; set; } = "";
    public List<string> EncounterPool { get; set; } = [];
    public List<string> Next { get; set; } = [];
}
public sealed class Database {
    public List<SkillDef> Skills { get; set; } = [];
    public List<UnitDef> Characters { get; set; } = [];
    public List<UnitDef> Enemies { get; set; } = [];
    public List<EncounterDef> Encounters { get; set; } = [];
    public List<DungeonNode> Nodes { get; set; } = [];
    public SkillDef Skill(string id) => Skills.First(x => x.Id == id);
    public UnitDef Unit(string id) => Characters.Concat(Enemies).First(x => x.Id == id);
    public EncounterDef Encounter(string id) => Encounters.First(x => x.Id == id);
    public static Database Load(string root) {
        T Read<T>(string path) {using var doc=JsonDocument.Parse(File.ReadAllText(Path.Combine(root,path)));DataSchema.Validate<T>(doc.RootElement);return doc.RootElement.Deserialize<T>(Json.Options) ?? throw new InvalidDataException(path);}
        var db = new Database { Skills=Read<List<SkillDef>>("Skills/skills.json"), Characters=Read<List<UnitDef>>("Characters/characters.json"), Enemies=Read<List<UnitDef>>("Enemies/enemies.json"), Encounters=Read<List<EncounterDef>>("Encounters/encounters.json"), Nodes=Read<List<DungeonNode>>("Dungeons/expedition.json") };
        db.Validate(); return db;
    }
    public void Validate() {
        void Unique(IEnumerable<string> ids) { var a=ids.ToArray(); if(a.Any(string.IsNullOrWhiteSpace)||a.Distinct().Count()!=a.Length) throw new InvalidDataException("IDs vazios ou duplicados"); }
        Unique(Skills.Select(x=>x.Id)); Unique(Characters.Concat(Enemies).Select(x=>x.Id)); Unique(Encounters.Select(x=>x.Id)); Unique(Nodes.Select(x=>x.Id));
        foreach(var s in Skills){if(s.Coins.Count is <1 or >8 || s.BasePower<0 || s.Coins.Any(c=>c.Power is <-30 or >30)||s.ResourceCost<0||s.SanityCost<0||s.Rank is <1 or >3) throw new InvalidDataException("Skill inválida: "+s.Id);foreach(var effect in s.Effects)ValidateEffect(effect);}
        foreach(var u in Characters.Concat(Enemies)) {
            if(u.MaxHp<1||u.Level<1||u.MinSpeed<1||u.MaxSpeed<u.MinSpeed||u.Skills.Count==0||u.ActionSlots<1||u.Physical.Values.Concat(u.Resistances.Values).Any(v=>!double.IsFinite(v)||v<0||v>3)) throw new InvalidDataException("Unidade inválida: "+u.Id);
            foreach(var effect in u.Passives)ValidateEffect(effect);
            foreach(var id in u.Skills.Concat(u.Pattern)) _=Skill(id);
        }
        foreach(var e in Encounters) if(e.Waves.Count==0||e.Waves.Any(w=>w.Count==0||w.Any(id=>!Enemies.Any(u=>u.Id==id)))) throw new InvalidDataException("Encontro inválido: "+e.Id);
        foreach(var n in Nodes) { if(n.Next.Any(id=>!Nodes.Any(x=>x.Id==id))) throw new InvalidDataException("Aresta inválida"); if(n.Kind=="Battle"){_=Encounter(n.Encounter);foreach(var id in n.EncounterPool)_=Encounter(id);} }
    }
    private static void ValidateEffect(EffectDef e){string[] triggers=["OnUse","BeforeUse","BeforeAttack","BeforeRoll","ClashStart","CoinStart","OnHit","OnHeadsHit","OnClashWin","OnKill","OnEvade","OnDamage","SkillEnd","RoundStart","RoundEnd"];if(!triggers.Contains(e.Trigger)||!new[]{"Self","Enemy"}.Contains(e.Target)||!new[]{"Status","Heal","Sanity","Burst"}.Contains(e.Operation)||e.Count<0||(e.Operation!="Sanity"&&e.Potency<0))throw new InvalidDataException("Efeito inválido: "+e.Trigger+"/"+e.Operation);}
}
public static class Json { public static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive=true, WriteIndented=true, Converters={new JsonStringEnumConverter()} }; }
public sealed class StatusState { public int Potency { get; set; } public int Count { get; set; } }
public sealed class UnitState {
    public string Id { get; set; } = ""; public string DefinitionId { get; set; } = "";
    public bool Ally { get; set; } public int Order { get; set; } public int Level { get; set; }
    public int Hp { get; set; } public int MaxHp { get; set; } public int Sanity { get; set; }
    public int Speed { get; set; } public int Shield { get; set; } public int StaggerLevel { get; set; }
    public int StaggerThroughRound { get; set; } public int PanicThroughRound { get; set; }
    public bool PhaseTwo { get; set; } public bool DefeatLogged { get; set; }
    public List<int> BrokenThresholds { get; set; } = [];
    public Dictionary<int,int> ThresholdBonuses { get; set; } = [];
    public List<string> Deck { get; set; } = []; public List<string> Hand { get; set; } = [];
    public Dictionary<StatusKind,StatusState> Statuses { get; set; } = [];
    public bool Alive => Hp>0;
    public int Potency(StatusKind kind) => Statuses.TryGetValue(kind,out var x)?x.Potency:0;
    public int Count(StatusKind kind) => Statuses.TryGetValue(kind,out var x)?x.Count:0;
}
public sealed class ActionPlan {
    public string Id { get; set; } = ""; public string ActorId { get; set; } = "";
    public string SkillId { get; set; } = ""; public string TargetId { get; set; } = "";
    public string TargetActionId { get; set; } = ""; public bool Used { get; set; } public bool ResourceGranted { get; set; }
}
public sealed class BattleState {
    public string EncounterId { get; set; } = ""; public uint RngState { get; set; }
    public BattlePhase Phase { get; set; } public int Round { get; set; } public int Wave { get; set; }
    public List<UnitState> Units { get; set; } = []; public List<ActionPlan> EnemyPlans { get; set; } = [];
    public Dictionary<Affinity,int> Resources { get; set; } = [];
}
public sealed record UnitView(string Id,string DefinitionId,bool Ally,int Hp,int MaxHp,int Sanity,int Speed,int Shield,int StaggerLevel,bool Inactive,string Statuses);
public sealed record BattleEvent(int Sequence,int Round,string Kind,string Actor,string Target,string Text,int Amount,UnitView[] Snapshot);
public sealed record DamageBreakdown(int Damage,double Static,double Dynamic,double Raw,bool Critical);
public sealed class RulesProfile {
    public string Id { get; set; } = "documented-prototype-v1";
    public int MaxClashExchanges { get; set; } = 99;
    public int ClashWinSanity { get; set; } = 10;
    public bool ThresholdEqualityStaggers { get; set; } = true;
    public string MinimumPolicy { get; set; } = "floor-after-max-one-and-five-percent";
}
public interface IRandomSource { double Next(); uint State { get; } }
public sealed class SeededRandom(uint seed) : IRandomSource {
    private uint state=seed==0?0x9E3779B9:seed;
    public uint State => state;
    public double Next() { state^=state<<13; state^=state>>17; state^=state<<5; return state/4294967296.0; }
    public int Between(int min,int max) => min+(int)(Next()*(max-min+1));
}
