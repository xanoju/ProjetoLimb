using Threadbound.Core.Duel;

namespace Threadbound.Presentation;

public sealed record ClashMicroSegment(CoinAnimationSelection Coin, double Begin, double End, double SourceBegin, double SourceEnd);
public sealed class ClashExchangeTimeline {
    public required string Id { get; init; }
    public required DuelEvent Begin { get; init; }
    public required DuelEvent[] Rolls { get; init; }
    public required DuelEvent Result { get; init; }
    public DuelEvent? Destroyed { get; init; }
    public required ClashPresentationSettings PlayerSettings { get; init; }
    public required ClashPresentationSettings EnemySettings { get; init; }
    public required ClashMicroSegment[] PlayerSegments { get; init; }
    public required ClashMicroSegment[] EnemySegments { get; init; }
    public double Preparation { get; init; }
    public double Contact { get; init; }
    public double Knockback { get; init; }
    public double Reposition { get; init; }
    public double Duration { get; init; }
    public IEnumerable<CoinAnimationSelection> Coins => PlayerSegments.Concat(EnemySegments).Select(s => s.Coin).Where(c=>c.CoinId.Length>0);
    public ClashMicroSegment[] Segments(string actor) => actor == "player" ? PlayerSegments : EnemySegments;
    // Mathematical coin bindings overlap. Only one body action plays per actor/exchange.
    public ClashMicroSegment Action(string actor) {
        var list = Segments(actor); return list[(Begin.Exchange - 1) % list.Length];
    }
}

// Groups sequential Core events without modifying their order, values or RNG.
public sealed class SimultaneousClashPresenter(AnimationDefinitions definitions) {
    public ClashExchangeTimeline? Active { get; private set; }
    public bool Revealed { get; private set; }
    private MotionPose initialPlayer = MotionPose.Rest, initialEnemy = MotionPose.Rest;
    public ClashExchangeTimeline Group(IReadOnlyList<DuelEvent> events, ref int index) {
        var begin = events[index];
        if (begin.Kind != "ExchangeStarted") throw new InvalidDataException("Troca simultânea sem ExchangeStarted.");
        var rolls = new List<DuelEvent>();
        while (index + 1 < events.Count && events[index + 1].Kind == "CoinRolled" && events[index + 1].Roll?.Phase == "Clash") rolls.Add(events[++index]);
        if (index + 1 >= events.Count || events[index + 1].Kind != "ExchangeResolved") throw new InvalidDataException("Troca incompleta; nenhum efeito intermediário será reordenado silenciosamente.");
        var result = events[++index];
        var destroyed = index + 1 < events.Count && events[index + 1].Kind == "CoinDestroyed" ? events[++index] : null;
        foreach (string actor in new[] { "player", "enemy" }) {
            var alive = (actor == "player" ? begin.PlayerCoins : begin.EnemyCoins).Where(c => !c.Destroyed).Select(c => c.Id).ToArray();
            var actual = rolls.Where(e => e.Actor == actor).Select(e => e.CoinId).ToArray();
            if (begin.Ruleset!="threadbound-v2"&&(alive.Length == 0 || !alive.SequenceEqual(actual) || rolls.Any(e => e.Exchange != begin.Exchange || e.State.Round != begin.State.Round)))
                throw new InvalidDataException($"Troca {begin.Exchange}: IDs/rolagens de {actor} não correspondem às moedas sobreviventes.");
        }
        if (result.Exchange != begin.Exchange || destroyed is not null && destroyed.Exchange != begin.Exchange) throw new InvalidDataException("Resultado de outra troca.");
        var player = definitions.Skill((rolls.FirstOrDefault(e => e.Actor == "player")??rolls[0]).Skill).Clash!;
        var enemy = definitions.Skill((rolls.FirstOrDefault(e => e.Actor == "enemy")??rolls[0]).Skill).Clash!;
        double prepare = Math.Max(player.PreparationSeconds, enemy.PreparationSeconds), contact = Math.Max(player.RollSeconds, enemy.RollSeconds);
        double knockback = contact + Math.Max(player.ReactionSeconds, enemy.ReactionSeconds), duration = knockback + Math.Max(player.RecoverySeconds, enemy.RecoverySeconds);
        var selector = new ComboSequenceBuilder(definitions);
        ClashMicroSegment[] Segments(string actor) {
            var selected = rolls.Where(e => e.Actor == actor).Select(e => selector.Select(e, events)).ToArray();
            if(selected.Length==0&&begin.Ruleset=="threadbound-v2"){var d=definitions.Skill(rolls[0].Skill);selected=[new(actor,"",d.SkillId,"",1,begin.Exchange,false,d.Coins[0].Heads,"Clash",false)];}
            return selected.Select(coin => {
                var source = definitions.Clip(coin.Clip).Sections[coin.Section];
                return new ClashMicroSegment(coin, 0, contact, source.Start, source.Markers["contact"]);
            }).ToArray();
        }
        var pSegments=Segments("player");var eSegments=Segments("enemy");
        if(begin.Ruleset=="threadbound-v2"){
            var real=pSegments.Concat(eSegments).Where(s=>s.Coin.CoinId.Length>0).ToArray();contact=Math.Max(.06,real.Max(s=>s.SourceEnd-s.SourceBegin));
            double tail=real.Max(s=>definitions.Clip(s.Coin.Clip).Sections["Clash"].End-s.SourceEnd);duration=contact+Math.Max(.06,tail);knockback=contact+Math.Min(.025,(duration-contact)*.3);prepare=Math.Min(.012,contact/4);
            ClashMicroSegment AlignContact(ClashMicroSegment segment) {
                double anticipation = segment.SourceEnd - segment.SourceBegin;
                return segment with { Begin = Math.Max(0, contact - anticipation), End = contact };
            }
            pSegments = pSegments.Select(AlignContact).ToArray();
            eSegments = eSegments.Select(AlignContact).ToArray();
            var broken=real.FirstOrDefault(s=>s.Coin.DestroyedAfterExchange&&definitions.Clip(s.Coin.Clip).Choreography is not null);
            if(broken is not null){var recipe=definitions.Clip(broken.Coin.Clip).Choreography!;knockback=Math.Clamp(contact-recipe.Contact+recipe.Marker("destruction").Time,contact,duration-.002);}
        }
        return new() { Id = begin.Ruleset=="threadbound-v2"?$"r{begin.State.Round}:card{begin.CardIndex}:clash:{begin.Exchange}":$"r{begin.State.Round}:clash:{begin.Exchange}", Begin = begin, Rolls = rolls.ToArray(), Result = result, Destroyed = destroyed,
            PlayerSettings = player, EnemySettings = enemy, Preparation = prepare, Contact = contact, Knockback = knockback,
            Reposition = knockback + (duration - knockback) * .72, Duration = duration, PlayerSegments = pSegments, EnemySegments = eSegments };
    }
    public void Begin(ClashExchangeTimeline timeline, MotionPose player, MotionPose enemy) { Active = timeline; Revealed = false; initialPlayer = player; initialEnemy = enemy; }
    public void Reveal() { if (Active is not null) Revealed = true; }
    public void Reset() { Active = null; Revealed = false; }
    public ClashMicroSegment? SegmentAt(string actor, double time) {
        return Active?.Action(actor);
    }
    public MotionPose PoseAt(string actor, double time, MotionPose reaction) {
        if (Active is null) return reaction;
        var segment = Active.Action(actor);
        var settings = actor == "player" ? Active.PlayerSettings : Active.EnemySettings;
        var initial = actor == "player" ? initialPlayer : initialEnemy;
        MotionPose Evaluate(ClashMicroSegment s, double at) {
            var p = SampleClip(definitions.Clip(s.Coin.Clip), at);
            return p with { X = p.X * settings.MicroMotionScale, Y = p.Y * settings.MicroMotionScale, Angle = p.Angle * settings.ReactionIntensity };
        }
        if (time >= Active.Contact) return Blend(Evaluate(segment, segment.SourceEnd), reaction, (time - Active.Contact - .012) / .045);
        double u = Math.Clamp((time - segment.Begin) / (segment.End - segment.Begin), 0, 1);
        var authored = Evaluate(segment, segment.SourceBegin + u * (segment.SourceEnd - segment.SourceBegin));
        return Blend(initial, authored, time / .025);
    }
    public static MotionPose SampleClip(AnimationClipDefinition clip, double time) {
        var a = clip.Keys.LastOrDefault(k => k.Time <= time) ?? clip.Keys[0];
        var b = clip.Keys.FirstOrDefault(k => k.Time > time) ?? a;
        float u = b.Time <= a.Time ? 0 : (float)Math.Clamp((time - a.Time) / (b.Time - a.Time), 0, 1);
        float Mix(float x, float y) => x + (y - x) * u;
        return new(Mix(a.X, b.X), Mix(a.Y, b.Y), Mix(a.Angle, b.Angle), Mix(a.ScaleX, b.ScaleX), Mix(a.ScaleY, b.ScaleY), a.Pose, Mix(a.Trail, b.Trail), Mix(a.Camera, b.Camera));
    }
    private static MotionPose Blend(MotionPose a, MotionPose b, double progress) {
        float u = (float)Math.Clamp(progress, 0, 1); u = u * u * (3 - 2 * u);
        float Mix(float x, float y) => x + (y - x) * u;
        return new(Mix(a.X, b.X), Mix(a.Y, b.Y), Mix(a.Angle, b.Angle), Mix(a.ScaleX, b.ScaleX), Mix(a.ScaleY, b.ScaleY), u < .5f ? a.Pose : b.Pose, Mix(a.Trail, b.Trail), Mix(a.Camera, b.Camera));
    }
}
