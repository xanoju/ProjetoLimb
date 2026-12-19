using Threadbound.Core.Duel;

namespace Threadbound.Presentation;

public sealed record CoinAnimationSelection(string Actor, string Target, string Skill, string CoinId, int OriginalIndex,
    int Exchange, bool Heads, string Clip, string Section, bool DestroyedAfterExchange, string Variant = "");
public sealed record AnimationStep(string Clip, string Section, string Actor, string Target, string Skill,
    CoinAnimationSelection? Coin, IReadOnlyDictionary<string, DuelEvent[]> Markers, double BeatDuration = 0,
    double BlendSeconds = .10, float OffsetX = 0, float OffsetY = 0, bool Finisher = false, string ActionKey = "", DuelEvent? Exchange = null, ClashExchangeTimeline? Clash = null, double PassiveImpactSeconds = 0, bool IsClashReaction = false);

public sealed class ComboSequenceBuilder(AnimationDefinitions definitions) {
    public CoinAnimationSelection Select(DuelEvent ev, IReadOnlyList<DuelEvent> round) {
        if (ev.Kind is not ("CoinRolled" or "CoinAction") || ev.Roll is null) throw new ArgumentException("Esperado CoinRolled com face do Core.");
        var coins = ev.Actor == "player" ? ev.PlayerCoins : ev.EnemyCoins;
        var coin = coins.SingleOrDefault(c => c.Id == ev.CoinId) ?? throw new InvalidDataException($"Skill '{ev.Skill}': identidade '{ev.CoinId}' ausente no snapshot.");
        if (coin.Destroyed) throw new InvalidDataException($"Moeda destruída foi lançada: {coin.Id}.");
        var definition = definitions.Skill(ev.Skill).Coins.SingleOrDefault(c => c.OriginalIndex == coin.Index)
            ?? throw new InvalidDataException($"Skill '{ev.Skill}', moeda original {coin.Index}: mapeamento ausente.");
        string clip = ev.Roll.Heads ? definition.Heads : definition.Tails;
        bool destroyed = ev.Roll.Phase == "Clash" && round.Any(e => e.Kind == "CoinDestroyed" && e.CoinId == coin.Id && e.Exchange == ev.Exchange && e.Sequence > ev.Sequence);
        if(ev.Roll.Phase=="Clash"&&ev.Ruleset=="threadbound-v2"){if(destroyed&&definition.Destroyed is{} broken)clip=broken;else if(!destroyed&&string.IsNullOrEmpty(clip)&&definition.Victory is{} attack)clip=attack;}
        return new(ev.Actor, ev.Target, ev.Skill, coin.Id, coin.Index, ev.Exchange, ev.Roll.Heads, clip, ev.Roll.Phase == "Clash" ? "Clash" : "Attack", destroyed, ev.Roll.Phase=="Clash"&&ev.Ruleset=="threadbound-v2"?(destroyed?"defeat":"victory"):ev.Roll.Heads?"heads":"tails");
    }
    public IReadOnlyList<CoinAnimationSelection> Build(IReadOnlyList<DuelEvent> events, string actor, string skill) => events
        .Where(e => (e.Kind is "CoinRolled" or "CoinAction") && e.Roll?.Phase == "Attack" && e.Actor == actor && e.Skill == skill).Select(e => Select(e, events)).ToArray();
}
public sealed class FinisherController {
    private readonly HashSet<string> completed = [];
    public bool Claim(string actionKey) => completed.Add(actionKey);
    public int Count => completed.Count;
    public void Reset() => completed.Clear();
}
public sealed class CoinAnimationDirector(AnimationDefinitions definitions) {
    public List<AnimationStep> Build(IReadOnlyList<DuelEvent> events) {
        var result = new List<AnimationStep>(); var builder = new ComboSequenceBuilder(definitions); var finishers = new FinisherController();
        var last = new Dictionary<(string, string), int>();
        var simultaneous = new SimultaneousClashPresenter(definitions);
        bool inCardPair = false;
        var pendingPassives = new List<(string Actor, string Target, string Skill, int Sequence, double Duration, double Contact)>();
        void FlushPendingPassives(DuelSnapshot? latestState) {
            foreach (var p in pendingPassives) {
                bool alive = latestState is null || (p.Actor == "player" ? latestState.Player.Hp : latestState.Enemy.Hp) > 0;
                if (alive)
                    result.Add(new("@passive", "Passive", p.Actor, p.Target, p.Skill, null, new Dictionary<string, DuelEvent[]>(), BeatDuration: p.Duration, ActionKey: $"passive:{p.Actor}:{p.Skill}:{p.Sequence}", PassiveImpactSeconds: p.Contact));
            }
            pendingPassives.Clear();
        }
        for (int i = 0; i < events.Count; i++) {
            var ev = events[i];
            string key = $"r{ev.State.Round}:{ev.Actor}:{ev.Skill}"+(ev.Ruleset=="threadbound-v2"?$":{ev.CardInstanceId}":"");
            if (ev.Kind == "ExchangeStarted") {
                var exchange = simultaneous.Group(events, ref i);
                var markers = new Dictionary<string, DuelEvent[]> { ["begin"] = [exchange.Begin], ["contact"] = exchange.Rolls.Append(exchange.Result).ToArray() };
                if (exchange.Destroyed is not null) markers["knockback"] = [exchange.Destroyed];
                result.Add(new("@simultaneous", "SimultaneousClash", exchange.Result.Actor, "", ev.Skill, null, markers, exchange.Duration, Exchange: exchange.Result, Clash: exchange));
            } else if (ev.Kind is "CoinRolled" or "CoinAction") {
                if (ev.Roll?.Phase == "Clash") throw new InvalidDataException("Rolagem de Clash fora do bloco simultâneo.");
                var selection = builder.Select(ev, events); var skill = definitions.Skill(ev.Skill);
                var markers = new Dictionary<string, DuelEvent[]> { ["reveal"] = [ev] };
                if (ev.Roll!.Phase != "Clash") {
                    string impact = ev.Roll.Phase == "Guard" ? "Guard" : "Hit";
                    if (i + 1 >= events.Count || events[i + 1].Kind != impact || (impact == "Hit" && events[i + 1].CoinId != ev.CoinId)) throw new InvalidDataException($"Moeda '{ev.CoinId}': evento de impacto '{impact}' ausente.");
                    var atImpact = new List<DuelEvent> { events[++i] };
                    while (i + 1 < events.Count && events[i + 1].Kind is "SanityChanged" or "Effect" or "Staggered" or "Defeated") atImpact.Add(events[++i]);
                    markers["impact"] = atImpact.ToArray();
                }
                var tuple = (ev.Actor, ev.Skill);
                var connection = selection.Section == "Attack" && last.TryGetValue(tuple, out int from) ? skill.Connections.SingleOrDefault(c => c.From == from && c.To == selection.OriginalIndex) : null;
                // Connections blend into the next attack; no decorative Clash clip in a combo.
                result.Add(new(selection.Clip, selection.Section, ev.Actor, ev.Target, ev.Skill, selection, markers,
                    BlendSeconds: connection?.BlendSeconds ?? skill.BlendSeconds, OffsetX: connection?.OffsetX ?? 0, OffsetY: connection?.OffsetY ?? 0, ActionKey: key));
                if (selection.Section == "Attack") last[tuple] = selection.OriginalIndex;
            } else if (ev.Kind == "ExchangeResolved") {
                throw new InvalidDataException("Resultado de Clash fora de uma timeline compartilhada.");
            } else if (ev.Kind is "RoundPrepared" or "BattleEnded") {
                inCardPair = false;
                FlushPendingPassives(ev.State);
                result.Add(new("@recovery", "Recovery", ev.Actor, ev.Target, ev.Skill, null,
                    new Dictionary<string, DuelEvent[]> { ["ready"] = [ev] }, definitions.Beats["Recovery"]));
            } else if (ev.Kind is "ClashReaction" or "PreDamageReaction") {
                inCardPair = true;
                var applyEvents = new List<DuelEvent> { ev };
                var impactEvents = new List<DuelEvent>();
                while (i + 1 < events.Count && events[i + 1].Kind is "PassiveActivated" or "PassiveProgress" or "CoinDestroyed" or "SanityChanged" or "Effect") {
                    var nextEv = events[++i];
                    if (nextEv.Kind is "PassiveActivated" or "PassiveProgress") applyEvents.Add(nextEv);
                    else impactEvents.Add(nextEv);
                }
                definitions.PassiveClips.TryGetValue($"{ev.Actor}:{ev.Skill}", out var pClip);
                double dur = pClip.Duration > 0 ? pClip.Duration : (ev.Kind == "ClashReaction" ? 0.44 : 0.36);
                double contact = pClip.Duration > 0 ? pClip.Contact : dur * 0.48;
                result.Add(new("@passive", "Passive", ev.Actor, ev.Target, ev.Skill, null,
                    new Dictionary<string, DuelEvent[]> { ["apply"] = applyEvents.ToArray(), ["impact"] = impactEvents.ToArray() },
                    BeatDuration: dur, ActionKey: $"reaction:{ev.Actor}:{ev.Skill}:{ev.Sequence}",
                    PassiveImpactSeconds: contact, IsClashReaction: ev.Kind == "ClashReaction"));
            } else if (ev.Kind == "PassiveActivated") {
                // Deliver PassiveActivated monotonically as @instant, and defer the visual clip until CardPairEnded (after Clash + full Damage phase).
                result.Add(new("@instant", "Instant", ev.Actor, ev.Target, ev.Skill, null, new Dictionary<string, DuelEvent[]> { ["apply"] = [ev] }));
                if (definitions.PassiveClips.TryGetValue($"{ev.Actor}:{ev.Skill}", out var pClip) && pClip.Duration > 0) {
                    if (inCardPair) pendingPassives.Add((ev.Actor, ev.Target, ev.Skill, ev.Sequence, pClip.Duration, pClip.Contact));
                    else result.Add(new("@passive", "Passive", ev.Actor, ev.Target, ev.Skill, null, new Dictionary<string, DuelEvent[]>(), BeatDuration: pClip.Duration, ActionKey: $"passive:{ev.Actor}:{ev.Skill}:{ev.Sequence}", PassiveImpactSeconds: pClip.Contact));
                }
            } else {
                if (ev.Kind is "SkillsPrepared" or "ExchangeStarted" or "AttackStarted") inCardPair = true;
                // State changes do not own a waiting animation. Runtime drains these
                // in original order before starting the next strike in the same frame.
                result.Add(new("@instant", "Instant", ev.Actor, ev.Target, ev.Skill, null, new Dictionary<string, DuelEvent[]> { ["apply"] = [ev] }));
                if (ev.Kind == "SkillEnded") {
                    bool won = events.Any(e => e.Kind == "ClashWon" && e.Actor == ev.Actor && e.Skill == ev.Skill && e.State.Round == ev.State.Round);
                    bool hit = events.Any(e => e.Kind == "Hit" && e.Actor == ev.Actor && e.Skill == ev.Skill && e.State.Round == ev.State.Round);
                    var fighter = ev.Actor == "player" ? ev.State.Player : ev.State.Enemy;
                    var definition = definitions.Skill(ev.Skill);
                    if (won && hit && fighter.Hp > 0 && (ev.Ruleset!="threadbound-v2"||(ev.Target=="enemy"?ev.State.Enemy.Hp:ev.State.Player.Hp)>0) && definition.Finisher is { } finisher && finishers.Claim(key))
                        result.Add(new(finisher, "Finisher", ev.Actor, ev.Target, ev.Skill, null, new Dictionary<string, DuelEvent[]>(), BlendSeconds: definition.BlendSeconds, Finisher: true, ActionKey: key));
                }
                if (ev.Kind == "CardPairEnded") {
                    inCardPair = false;
                    FlushPendingPassives(ev.State);
                }
            }
        }
        FlushPendingPassives(events.Count > 0 ? events[^1].State : null);
        return result;
    }
}

// Only delivers precomputed snapshots. This bridge has no reference to DuelSession, RNG or damage routines.
public sealed class CombatAnimationEventBridge {
    private readonly HashSet<int> applied = [];
    public IReadOnlyList<DuelEvent> Deliver(AnimationStep step, string marker) => step.Markers.TryGetValue(marker, out var events)
        ? events.Where(e => applied.Add(e.Sequence)).ToArray() : [];
    public IReadOnlyList<DuelEvent> Flush(IEnumerable<AnimationStep> steps) => steps.SelectMany(s => s.Markers.Values).SelectMany(x => x)
        .OrderBy(e => e.Sequence).Where(e => applied.Add(e.Sequence)).ToArray();
    public void Reset() => applied.Clear();
}
public sealed record MotionPose(float X, float Y, float Angle, float ScaleX, float ScaleY, int Pose, float Trail, float Camera) {
    public static readonly MotionPose Rest = new(0, 0, 0, 1, 1, 0, 0, 0);
}
public sealed class ComboTransitionController {
    private MotionPose previous = MotionPose.Rest;
    public void Begin(MotionPose current) => previous = current;
    public MotionPose Evaluate(MotionPose authored, double animationElapsed, double blend, float extraX = 0, float extraY = 0) {
        float a = blend <= 0 ? 1 : (float)Math.Clamp(animationElapsed / blend, 0, 1); a = a * a * (3 - 2 * a);
        float Mix(float x, float y) => x + (y - x) * a;
        // Actor-local X is mirrored by the renderer, so clips face either opponent without changing coin mappings.
        return new(Mix(previous.X, authored.X + extraX), Mix(previous.Y, authored.Y + extraY), Mix(previous.Angle, authored.Angle),
            Mix(previous.ScaleX, authored.ScaleX), Mix(previous.ScaleY, authored.ScaleY), a < .5f ? previous.Pose : authored.Pose, authored.Trail, authored.Camera);
    }
}
