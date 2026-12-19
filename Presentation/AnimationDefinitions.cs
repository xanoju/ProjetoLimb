using System.Text.Json;
using System.Text.Json.Serialization;
using Threadbound.Core.Duel;

namespace Threadbound.Presentation;

public sealed class CoinAnimationDefinition {
    public string? Destroyed {get;set;}
    public string? Victory {get;set;}
    public int OriginalIndex { get; set; }
    public string Heads { get; set; } = "";
    public string Tails { get; set; } = "";
}
public sealed class ComboConnection {
    public int From { get; set; }
    public int To { get; set; }
    public double BlendSeconds { get; set; } = .10;
    public float OffsetX { get; set; }
    public float OffsetY { get; set; }
    public string? ConnectorClip { get; set; }
}
public sealed class SkillAnimationDefinition {
    public string SkillId { get; set; } = "";
    public string Label { get; set; } = "";
    public List<CoinAnimationDefinition> Coins { get; set; } = [];
    public string? Finisher { get; set; }
    public double BlendSeconds { get; set; } = .10;
    public List<ComboConnection> Connections { get; set; } = [];
    public ClashPresentationSettings? Clash { get; set; }
}
public sealed class ClashPresentationSettings {
    public string ClashSection { get; set; } = "Clash";
    public string AttackSection { get; set; } = "Attack";
    public string ContactMarker { get; set; } = "contact";
    public string RevealMarker { get; set; } = "contact";
    public double PreparationSeconds { get; set; } = .12;
    public double RollSeconds { get; set; } = 1.0;
    public double ReactionSeconds { get; set; } = .18;
    public double RecoverySeconds { get; set; } = .40;
    public float ContactDistance { get; set; } = 360;
    public float SeparationDistance { get; set; } = 410;
    public float AttackDistance { get; set; } = 340;
    public float KnockbackDistance { get; set; } = 70;
    public float StrongKnockbackMultiplier { get; set; } = 1.3f;
    public float ApproachSpeed { get; set; } = 420;
    public float ReactionIntensity { get; set; } = 1;
    public float MicroMotionScale { get; set; } = .7f;
}
public sealed class ActorVisualDefinition {
    public float Height { get; set; } = 280;
    public float PivotX { get; set; } = .5f;
    public float PivotY { get; set; } = 1;
    public float Clearance { get; set; } = 8;
    public float ScaleX { get; set; } = 1;
    public float ScaleY { get; set; } = 1;
}
public sealed class MotionKey {
    public double Time { get; set; }
    public float X { get; set; }
    public float Y { get; set; }
    public float Angle { get; set; }
    public float ScaleX { get; set; } = 1;
    public float ScaleY { get; set; } = 1;
    public int Pose { get; set; } = 1;
    public float Trail { get; set; }
    public float Camera { get; set; }
}
public sealed class ClipSection {
    public double Start { get; set; }
    public double End { get; set; }
    public Dictionary<string, double> Markers { get; set; } = [];
}
public sealed class AnimationClipDefinition {
    public ChoreographyRecipe? Choreography {get;set;}
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Provisional { get; set; } = true;
    public string Effect { get; set; } = "diagonal";
    public string Audio { get; set; } = "metal";
    public string Color { get; set; } = "gold";
    public Dictionary<string, ClipSection> Sections { get; set; } = [];
    public List<MotionKey> Keys { get; set; } = [];
}
public sealed class AnimationDefinitions {
    public int Version { get; set; } = 1;
    public List<SkillAnimationDefinition> Skills { get; set; } = [];
    public List<AnimationClipDefinition> Clips { get; set; } = [];
    public Dictionary<string, double> Beats { get; set; } = [];
    public List<string> Effects { get; set; } = [];
    public List<string> Audio { get; set; } = [];
    public Dictionary<string, ActorVisualDefinition> Actors { get; set; } = [];
    [JsonIgnore] public Dictionary<string, (double Duration, double Contact)> PassiveClips { get; set; } = [];
    public static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true, WriteIndented = true, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static AnimationDefinitions Load(string path, DuelCatalog combat) {
        var d = JsonSerializer.Deserialize<AnimationDefinitions>(File.ReadAllText(path), Json) ?? throw new InvalidDataException("Animation JSON vazio.");
        d.Validate(combat); return d;
    }
    public SkillAnimationDefinition Skill(string id) => Skills.SingleOrDefault(s => s.SkillId == id) ?? throw new InvalidDataException($"Skill '{id}': coreografia ausente.");
    public AnimationClipDefinition Clip(string id) => Clips.SingleOrDefault(c => c.Id == id) ?? throw new InvalidDataException($"Clip '{id}' ausente.");
    public void Validate(DuelCatalog combat) {
        static void Need(bool valid, string message) { if (!valid) throw new InvalidDataException(message); }
        Need(Version == 1, "Animation JSON: versão não suportada.");
        Need(Skills.Select(s => s.SkillId).Distinct().Count() == Skills.Count && Clips.Select(c => c.Id).Distinct().Count() == Clips.Count, "IDs de animação/skill duplicados.");
        Need(Effects.Distinct().Count() == Effects.Count && Effects.All(x => new[] { "diagonal", "horizontal", "vertical", "thrust", "guard_arc", "crescent", "burst" }.Contains(x)), "Referência a efeito não implementado.");
        Need(Audio.Distinct().Count() == Audio.Count && Audio.All(x => new[] { "metal", "heavy", "hollow", "break" }.Contains(x)), "Referência a áudio não implementado.");
        Need(Beats.ContainsKey("default") && Beats.Values.All(x => double.IsFinite(x) && x is >= .03 and <= 3), "Durações dos beats inválidas.");
        Need(Beats.ContainsKey("ExchangeChoreography") && Beats.ContainsKey("Recovery"), "Faltam durações de ExchangeChoreography/Recovery.");
        Need(Actors.Count == 2 && Actors.ContainsKey("player") && Actors.ContainsKey("enemy") && Actors.Values.All(a => a.Height is >= 220 and <= 320 && a.PivotX is >= .2f and <= .8f && a.PivotY is >= .8f and <= 1 && a.Clearance is >= 4 and <= 30), "Pivôs/dimensões dos atores inválidos.");
        foreach (var s in combat.Skills) Need(Skills.Any(a => a.SkillId == s.Id), $"Skill '{s.Id}': coreografia ausente.");
        foreach (var s in Skills) {
            var source = combat.Skills.SingleOrDefault(x => x.Id == s.SkillId);
            Need(source is not null, $"Skill '{s.SkillId}': não existe no combate.");
            Need(s.Coins.Count == source!.CoinCount && s.Coins.Select(c => c.OriginalIndex).Order().SequenceEqual(Enumerable.Range(1, source.CoinCount)), $"Skill '{s.SkillId}': quantidade/índices originais de moedas inválidos.");
            Need(double.IsFinite(s.BlendSeconds) && s.BlendSeconds is >= 0 and <= .5, $"Skill '{s.SkillId}': blend inválido.");
            Need(s.Clash is not null, $"Skill '{s.SkillId}': configuração de Clash simultâneo ausente.");
            var cfg = s.Clash!;
            Need(cfg.ClashSection == "Clash" && cfg.AttackSection == "Attack" && cfg.ContactMarker == "contact" && cfg.RevealMarker == cfg.ContactMarker,
                $"Skill '{s.SkillId}': contato e revelação devem usar o mesmo marcador de Clash.");
            Need(double.IsFinite(cfg.PreparationSeconds) && double.IsFinite(cfg.RollSeconds) && double.IsFinite(cfg.ReactionSeconds) && double.IsFinite(cfg.RecoverySeconds)
                && cfg.PreparationSeconds is >= 0 and <= .4 && cfg.RollSeconds > cfg.PreparationSeconds + .04 && cfg.RollSeconds <= 2.5
                && cfg.ReactionSeconds is >= .02 and <= .6 && cfg.RecoverySeconds is >= .03 and <= 1, $"Skill '{s.SkillId}': tempos de Clash inválidos.");
            Need(cfg.ContactDistance is >= 300 and <= 500 && cfg.SeparationDistance >= cfg.ContactDistance && cfg.SeparationDistance <= 550
                && cfg.AttackDistance is >= 300 and <= 500 && cfg.KnockbackDistance is >= 10 and <= 160 && cfg.StrongKnockbackMultiplier is >= 1 and <= 2
                && cfg.ApproachSpeed is >= 100 and <= 1000 && cfg.ReactionIntensity is >= .3f and <= 1.5f && cfg.MicroMotionScale is >= .2f and <= 1.2f,
                $"Skill '{s.SkillId}': alcance/recuo/intensidade inválidos.");
            foreach (var coin in s.Coins) foreach (string id in new[] { coin.Heads, coin.Tails }.Concat(coin.Destroyed is{} broken?new[]{broken}:Array.Empty<string>()).Concat(coin.Victory is{} win?new[]{win}:Array.Empty<string>())) {
                var clip = Clips.SingleOrDefault(c => c.Id == id);
                Need(clip is not null, $"Skill '{s.SkillId}', moeda {coin.OriginalIndex}: clip '{id}' ausente.");
                Need(clip!.Sections.ContainsKey("Clash") && clip.Sections.ContainsKey("Attack"), $"Skill '{s.SkillId}', moeda {coin.OriginalIndex}, clip '{id}': seção Clash/Attack ausente.");
            }
            if (s.Finisher is not null) Need(Clips.Any(c => c.Id == s.Finisher && c.Sections.ContainsKey("Finisher")), $"Skill '{s.SkillId}': finisher '{s.Finisher}' ausente.");
            Need(s.Connections.Select(c => (c.From, c.To)).Distinct().Count() == s.Connections.Count, $"Skill '{s.SkillId}': transições duplicadas.");
            foreach (var c in s.Connections) {
                Need(c.From >= 1 && c.To >= 1 && c.From <= source.CoinCount && c.To <= source.CoinCount && c.From != c.To && double.IsFinite(c.BlendSeconds) && c.BlendSeconds is >= 0 and <= .5 && float.IsFinite(c.OffsetX) && float.IsFinite(c.OffsetY) && Math.Abs(c.OffsetX) <= 100 && Math.Abs(c.OffsetY) <= 100, $"Skill '{s.SkillId}': transição {c.From}→{c.To} inválida.");
                if (c.ConnectorClip is not null) Need(Clips.Any(x => x.Id == c.ConnectorClip && x.Sections.ContainsKey("Clash")), $"Skill '{s.SkillId}': conector '{c.ConnectorClip}' ausente.");
            }
        }
        foreach (var c in Clips) {
            Need(!string.IsNullOrWhiteSpace(c.Id) && !c.Id.Contains('/') && !c.Id.Contains(':'), "ID de clip inválido.");
            Need(Effects.Contains(c.Effect) && Audio.Contains(c.Audio) && new[] { "gold", "blue", "red" }.Contains(c.Color), $"Clip '{c.Id}': efeito/áudio/cor ausente.");
            Need(c.Sections.Count > 0 && c.Keys.Count >= 2, $"Clip '{c.Id}': seções/keys ausentes.");
            Need(c.Keys.Select(k => k.Time).Distinct().Count() == c.Keys.Count && c.Keys.SequenceEqual(c.Keys.OrderBy(k => k.Time)), $"Clip '{c.Id}': keys fora de ordem ou duplicadas.");
            foreach (var k in c.Keys) Need(double.IsFinite(k.Time) && k.Time >= 0 && float.IsFinite(k.X) && float.IsFinite(k.Y) && float.IsFinite(k.Angle) && k.Pose is >= 0 and <= 2 && k.ScaleX is >= .3f and <= 2 && k.ScaleY is >= .3f and <= 2 && k.Trail is >= 0 and <= 1 && k.Camera is >= 0 and <= .3f && Math.Abs(k.X) <= 300 && Math.Abs(k.Y) <= 250 && Math.Abs(k.Angle) <= 6.4, $"Clip '{c.Id}': key fora do domínio.");
            var ordered = c.Sections.OrderBy(x => x.Value.Start).ToArray();
            for (int i = 0; i < ordered.Length; i++) {
                var (name, section) = ordered[i];
                Need(new[] { "Clash", "Attack", "Finisher" }.Contains(name) && double.IsFinite(section.Start) && double.IsFinite(section.End) && section.Start >= 0 && section.End > section.Start && section.End - section.Start <= 123, $"Clip '{c.Id}': seção '{name}' inválida.");
                Need(i == 0 || ordered[i - 1].Value.End <= section.Start, $"Clip '{c.Id}': seções sobrepostas.");
                Need(c.Keys.Any(k => k.Time == section.Start) && c.Keys.Any(k => k.Time == section.End), $"Clip '{c.Id}': faltam keys nas extremidades de '{name}'.");
                string[] required = name == "Clash" ? ["reveal", "contact", "transition"] : name == "Attack" ? ["reveal", "impact", "transition"] : ["impact", "transition"];
                Need(required.All(section.Markers.ContainsKey) && section.Markers.Keys.All(k=>required.Contains(k)||c.Choreography is not null&&(k.StartsWith("v6_")||k.StartsWith("visual_"))), $"Clip '{c.Id}', '{name}': marcadores incompletos/desconhecidos.");
                Need(section.Markers.Values.All(t => double.IsFinite(t) && t > section.Start && t < section.End) && required.Select(n => section.Markers[n]).SequenceEqual(required.Select(n => section.Markers[n]).Order()), $"Clip '{c.Id}', '{name}': ordem/tempo de marcadores inválidos.");
            }
        }
    }
}
