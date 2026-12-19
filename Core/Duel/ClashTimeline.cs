using System.Text.Json;
using System.Text.Json.Serialization;

namespace Threadbound.Core.Duel;

public sealed record ClashCoinAnim(
    [property: JsonPropertyName("is_heads")] bool IsHeads,
    [property: JsonPropertyName("power")] int Power,
    [property: JsonPropertyName("anim_name")] string AnimName,
    [property: JsonPropertyName("fps")] float Fps,
    [property: JsonPropertyName("impact_frame")] int ImpactFrame
)
{
    [JsonIgnore]
    public float LeadTimeSeconds => Fps > 0f ? Math.Max(0f, ImpactFrame) / Fps : 0f;
}

public sealed record ClashExchangeRecord(
    [property: JsonPropertyName("exchange_index")] int ExchangeIndex,
    [property: JsonPropertyName("attacker_coin")] ClashCoinAnim? AttackerCoin,
    [property: JsonPropertyName("defender_coin")] ClashCoinAnim? DefenderCoin,
    [property: JsonPropertyName("winner_id")] string WinnerId,
    [property: JsonPropertyName("broken_coin_owner")] string BrokenCoinOwner,
    [property: JsonPropertyName("hitstop_ms")] int HitstopMs,
    [property: JsonPropertyName("camera_zoom")] float CameraZoom,
    [property: JsonPropertyName("frame_margin_px")] int FrameMarginPx,
    [property: JsonPropertyName("vfx_preset")] string VfxPreset
);

public sealed record UnopposedHitRecord(
    [property: JsonPropertyName("hit_index")] int HitIndex,
    [property: JsonPropertyName("attacker_id")] string AttackerId,
    [property: JsonPropertyName("anim_name")] string AnimName,
    [property: JsonPropertyName("fps")] float Fps,
    [property: JsonPropertyName("impact_frame")] int ImpactFrame,
    [property: JsonPropertyName("damage")] int Damage,
    [property: JsonPropertyName("is_stagger")] bool IsStagger,
    [property: JsonPropertyName("hitstop_ms")] int HitstopMs,
    [property: JsonPropertyName("camera_zoom")] float CameraZoom,
    [property: JsonPropertyName("frame_margin_px")] int FrameMarginPx,
    [property: JsonPropertyName("vfx_preset")] string VfxPreset
)
{
    [JsonIgnore]
    public float LeadTimeSeconds => Fps > 0f ? Math.Max(0f, ImpactFrame) / Fps : 0f;
}

public sealed record ClashTimeline(
    [property: JsonPropertyName("clash_id")] string ClashId,
    [property: JsonPropertyName("clash_anchor_x")] float ClashAnchorX,
    [property: JsonPropertyName("attacker_id")] string AttackerId,
    [property: JsonPropertyName("defender_id")] string DefenderId,
    [property: JsonPropertyName("exchanges")] IReadOnlyList<ClashExchangeRecord> Exchanges,
    [property: JsonPropertyName("unopposed_hits")] IReadOnlyList<UnopposedHitRecord> UnopposedHits
)
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static ClashTimeline FromJson(string json) =>
        JsonSerializer.Deserialize<ClashTimeline>(json, JsonOptions)
        ?? throw new InvalidDataException("ClashTimeline JSON inválido.");
}

public readonly record struct ClashAnimMeta(string AnimName, float Fps, int ImpactFrame);

/// <summary>
/// Deterministic Core -> Visual timeline builder. Consumes precomputed DuelEvent lists
/// without performing any RNG, probability, or damage calculations.
/// </summary>
public static class ClashTimelineBuilder
{
    public delegate ClashAnimMeta CoinAnimResolver(string actor, string skillId, int coinIndex, bool isHeads, bool isDestroyed);

    public static ClashTimeline Build(
        string clashId,
        float clashAnchorX,
        string attackerId,
        string defenderId,
        IReadOnlyList<DuelEvent> roundEvents,
        CoinAnimResolver? resolver = null)
    {
        resolver ??= DefaultResolver;
        var exchanges = new List<ClashExchangeRecord>();
        var hits = new List<UnopposedHitRecord>();

        int exchangeIndex = 0;
        for (int i = 0; i < roundEvents.Count; i++)
        {
            var ev = roundEvents[i];
            if (ev.Kind == "ExchangeStarted")
            {
                DuelEvent? pRoll = null, eRoll = null, resolved = null, destroyed = null;
                int j = i + 1;
                while (j < roundEvents.Count && roundEvents[j].Kind is not ("ExchangeStarted" or "ClashWon" or "ClashDraw" or "AttackStarted" or "RoundEnded"))
                {
                    var cur = roundEvents[j];
                    if (cur.Kind == "CoinRolled" && cur.Roll?.Phase == "Clash")
                    {
                        if (cur.Actor == "player") pRoll = cur;
                        else if (cur.Actor == "enemy") eRoll = cur;
                    }
                    else if (cur.Kind == "ExchangeResolved") resolved = cur;
                    else if (cur.Kind == "CoinDestroyed") destroyed = cur;
                    j++;
                }

                string winnerActor = resolved?.Actor ?? "";
                string winnerId = winnerActor == "player" ? attackerId : winnerActor == "enemy" ? defenderId : "";
                string brokenOwner = destroyed is null ? "" : destroyed.Actor == "player" ? attackerId : defenderId;

                ClashCoinAnim? BuildCoin(DuelEvent? rollEv, string actor)
                {
                    if (rollEv?.Roll is not { } r) return null;
                    var coinList = actor == "player" ? rollEv.PlayerCoins : rollEv.EnemyCoins;
                    int coinIdx = coinList.FirstOrDefault(c => c.Id == rollEv.CoinId)?.Index ?? (exchangeIndex + 1);
                    bool isBroken = destroyed is not null && destroyed.Actor == actor && destroyed.CoinId == rollEv.CoinId;
                    var meta = resolver(actor, rollEv.Skill, coinIdx, r.Heads, isBroken);
                    return new ClashCoinAnim(r.Heads, r.PowerAfter, meta.AnimName, Math.Max(1f, meta.Fps), Math.Max(0, meta.ImpactFrame));
                }

                var attCoin = BuildCoin(pRoll, "player");
                var defCoin = BuildCoin(eRoll, "enemy");

                if (attCoin is not null || defCoin is not null)
                {
                    int hitstop = Math.Min(130, 95 + exchangeIndex * 12);
                    float zoom = MathF.Round(Math.Min(1.36f, 1.24f + exchangeIndex * 0.04f), 2);
                    int margin = Math.Min(56, 40 + exchangeIndex * 8);
                    exchanges.Add(new ClashExchangeRecord(
                        exchangeIndex,
                        attCoin,
                        defCoin,
                        winnerId,
                        brokenOwner,
                        hitstop,
                        zoom,
                        margin,
                        "clash_spark_heavy"));
                    exchangeIndex++;
                }
                i = j - 1;
            }
            else if (ev.Kind is "CoinAction" or "CoinRolled" && ev.Roll?.Phase == "Attack")
            {
                DuelEvent? hitEv = null;
                bool staggered = false;
                int j = i + 1;
                while (j < roundEvents.Count && roundEvents[j].Kind is not ("CoinAction" or "CoinRolled" or "SkillEnded" or "RoundEnded" or "ExchangeStarted"))
                {
                    var cur = roundEvents[j];
                    if (cur.Kind == "Hit" && cur.CoinId == ev.CoinId) hitEv = cur;
                    else if (cur.Kind == "Staggered") staggered = true;
                    j++;
                }

                if (hitEv?.Damage is { } dmg)
                {
                    string hitActorId = ev.Actor == "player" ? attackerId : defenderId;
                    var coinList = ev.Actor == "player" ? ev.PlayerCoins : ev.EnemyCoins;
                    int coinIdx = coinList.FirstOrDefault(c => c.Id == ev.CoinId)?.Index ?? (hits.Count + 1);
                    var meta = resolver(ev.Actor, ev.Skill, coinIdx, ev.Roll.Heads, false);
                    int idx = hits.Count;
                    hits.Add(new UnopposedHitRecord(
                        idx,
                        hitActorId,
                        meta.AnimName,
                        Math.Max(1f, meta.Fps),
                        Math.Max(0, meta.ImpactFrame),
                        dmg.HpLost,
                        staggered,
                        staggered ? 130 : 105,
                        MathF.Round(Math.Min(1.44f, 1.32f + idx * 0.05f), 2),
                        Math.Min(72, 52 + idx * 10),
                        "impact_slash_crit"));
                }
                i = j - 1;
            }
        }

        // Boost the final unopposed hit so the closing finisher always frames tightly.
        if (hits.Count > 0)
        {
            int last = hits.Count - 1;
            var finalHit = hits[last];
            hits[last] = finalHit with
            {
                HitstopMs = Math.Max(finalHit.HitstopMs, 130),
                CameraZoom = Math.Max(finalHit.CameraZoom, 1.42f),
                FrameMarginPx = 72
            };
        }

        return new ClashTimeline(clashId, clashAnchorX, attackerId, defenderId, exchanges, hits);
    }

    private static ClashAnimMeta DefaultResolver(string actor, string skillId, int coinIndex, bool isHeads, bool isDestroyed) =>
        isDestroyed
            ? new ClashAnimMeta($"{skillId}_c{coinIndex}_guard", 12f, 2)
            : new ClashAnimMeta($"{skillId}_c{coinIndex}_{(isHeads ? "heads" : "tails")}", 12f, 3);
}
