using Godot;
using Threadbound.Presentation;

/// <summary>
/// Combat feel layer (presentation only — never touches Core results or RNG):
///  • foot-anchored squash &amp; stretch: loser squashes + white flash, winner lunges/stretches;
///  • procedural wind-up crouch during the dash Startup;
///  • directional hit VFX on the front additive pass (slash arc, streak sparks, coin-clash pulse + shards),
///    aligned to the attacker → defender vector, short-lived (≤ 0.34 s) so it never clutters;
///  • per-actor afterimage forcing for the winner's decisive strike.
/// All randomness is seeded from round/exchange so frame N is always identical.
/// </summary>
public partial class DuelView
{
    private sealed class FighterImpulse
    {
        public double Age = 9;
        public double Duration = .3;
        public float Amplitude;
        public bool Lunge;          // winner: horizontal stretch toward target; loser: vertical squash
        public double FlashAge = 9;
        public float FlashStrength;
    }

    private sealed class DirectionalHitFx
    {
        public Vector2 WorldPoint;
        public Vector2 Dir = Vector2.Right;   // unit, world space (attacker → defender)
        public double Age;
        public bool IsClash, IsTie, Heavy;
        public Color Accent = Colors.White;
        public float ArcTilt;                  // radians, alternates up/down slashes per exchange
        public Spark[] Sparks = [];
        public Shard[] Shards = [];
    }

    private struct Spark { public Vector2 Velocity; public float Life; public float Width; }
    private struct Shard { public Vector2 Velocity; public float Life; public float Spin; public float Size; }

    private readonly FighterImpulse playerImpulse = new(), enemyImpulse = new();
    private readonly List<DirectionalHitFx> activeDirectionalFx = [];
    private int combatFeelImpactCounter;
    private bool winnerStrikeIsPlayer;
    private double winnerStrikeAge = 9;

    public int DirectionalHitFxSpawnCount { get; private set; }
    public float PeakSquashAmount { get; private set; }

    private const double DirectionalFxLifetime = .34;

    private void TriggerCombatFeel(bool isClash, bool attackerIsPlayer, bool isTie, bool heavy, Vector2 worldPoint)
    {
        if (ReducedMotion || IsToolPreview && clashDirector?.SuppressVfxSpawn == true) return;
        combatFeelImpactCounter++;

        // 1. Bodies: squash the loser (anchored on the feet), stretch the winner toward the target.
        if (isTie)
        {
            Kick(playerImpulse, false, .055f, .26, .55f);
            Kick(enemyImpulse, false, .055f, .26, .55f);
        }
        else
        {
            var winner = attackerIsPlayer ? playerImpulse : enemyImpulse;
            var loser = attackerIsPlayer ? enemyImpulse : playerImpulse;
            Kick(winner, true, isClash ? .045f : heavy ? .085f : .065f, .24, 0f);
            Kick(loser, false, isClash ? .07f : heavy ? .13f : .10f, heavy ? .38 : .32, isClash ? .75f : 1f);
            winnerStrikeIsPlayer = attackerIsPlayer;
            winnerStrikeAge = 0;
        }

        // 2. Directional VFX.
        var place = arenaPlacement;
        Vector2 dir = Vector2.Right * (attackerIsPlayer ? 1f : -1f);
        if (place is not null && !isTie)
        {
            var a = attackerIsPlayer ? place.Player : place.Enemy;
            var d = attackerIsPlayer ? place.Enemy : place.Player;
            float dx = d.X - a.X;
            if (MathF.Abs(dx) > 1f) dir = new Vector2(MathF.Sign(dx), 0f);
        }

        var rng = new RandomNumberGenerator { Seed = (ulong)(Session.Round * 7919 + combatFeelImpactCounter * 104729 + (attackerIsPlayer ? 13 : 29)) };
        // Slight downward bias on strikes reads as weight; alternate slash tilt per exchange.
        float tilt = (combatFeelImpactCounter % 2 == 0 ? 1f : -1f) * rng.RandfRange(.22f, .48f);
        Vector2 hitDir = dir.Rotated(dir.X * (isClash ? 0f : .10f)).Normalized();

        int sparkCount = isTie ? 12 : isClash ? 9 : heavy ? 18 : 12;
        var sparks = new Spark[sparkCount];
        for (int i = 0; i < sparkCount; i++)
        {
            Vector2 baseDir = isTie && i % 2 == 1 ? -hitDir : hitDir;
            float spread = isClash ? .62f : .48f;
            Vector2 v = baseDir.Rotated(rng.RandfRange(-spread, spread)) * rng.RandfRange(isClash ? 420f : 560f, heavy ? 1250f : 1000f);
            sparks[i] = new Spark { Velocity = v, Life = rng.RandfRange(.14f, heavy ? .32f : .26f), Width = rng.RandfRange(2.2f, heavy ? 4.6f : 3.6f) };
        }

        var shards = Array.Empty<Shard>();
        if (isClash)
        {
            shards = new Shard[6];
            for (int i = 0; i < shards.Length; i++)
            {
                Vector2 baseDir = isTie && i % 2 == 1 ? -hitDir : hitDir;
                shards[i] = new Shard
                {
                    Velocity = baseDir.Rotated(rng.RandfRange(-.9f, .9f)) * rng.RandfRange(260f, 560f) + new Vector2(0, -rng.RandfRange(120f, 300f)),
                    Life = rng.RandfRange(.22f, .32f),
                    Spin = rng.RandfRange(-18f, 18f),
                    Size = rng.RandfRange(4f, 7.5f)
                };
            }
        }

        activeDirectionalFx.Add(new DirectionalHitFx
        {
            WorldPoint = worldPoint,
            Dir = hitDir,
            IsClash = isClash,
            IsTie = isTie,
            Heavy = heavy,
            Accent = isTie ? Gold : BattleAccent(attackerIsPlayer),
            ArcTilt = tilt,
            Sparks = sparks,
            Shards = shards
        });
        DirectionalHitFxSpawnCount++;
        if (activeDirectionalFx.Count > 6) activeDirectionalFx.RemoveAt(0);
    }

    private void Kick(FighterImpulse impulse, bool lunge, float amplitude, double duration, float flash)
    {
        impulse.Age = 0;
        impulse.Lunge = lunge;
        impulse.Amplitude = amplitude;
        impulse.Duration = duration;
        if (flash > 0f)
        {
            impulse.FlashAge = 0;
            impulse.FlashStrength = flash;
        }
        PeakSquashAmount = Math.Max(PeakSquashAmount, amplitude);
    }

    private void TickCombatFeel(double delta)
    {
        if (paused || delta <= 0) return;
        double scaled = delta * (Busy ? PlaybackSpeed : 1);
        // The white flash reads during the freeze frame; the body deformation holds its peak while hitstop is active.
        playerImpulse.FlashAge += scaled;
        enemyImpulse.FlashAge += scaled;
        if (!IsClashHitstop)
        {
            playerImpulse.Age += scaled;
            enemyImpulse.Age += scaled;
            winnerStrikeAge += scaled;
        }
        for (int i = activeDirectionalFx.Count - 1; i >= 0; i--)
        {
            // VFX also respect the hitstop: the slash is "drawn" on the freeze frame and then dissipates.
            if (!IsClashHitstop || activeDirectionalFx[i].Age < .045) activeDirectionalFx[i].Age += scaled;
            if (activeDirectionalFx[i].Age >= DirectionalFxLifetime) activeDirectionalFx.RemoveAt(i);
        }
    }

    private void ResetCombatFeel()
    {
        playerImpulse.Age = enemyImpulse.Age = 9;
        playerImpulse.FlashAge = enemyImpulse.FlashAge = 9;
        winnerStrikeAge = 9;
        activeDirectionalFx.Clear();
    }

    /// <summary>Foot-anchored scale multiplier (pivot stays on the floor).</summary>
    private Vector2 CombatFeelScale(bool player)
    {
        if (ReducedMotion) return Vector2.One;
        float sx = 1f, sy = 1f;
        var imp = player ? playerImpulse : enemyImpulse;
        if (imp.Age < imp.Duration)
        {
            float t = (float)(imp.Age / imp.Duration);
            // Damped spring: peak on contact, one soft rebound, settles exactly at 1.
            float s = imp.Amplitude * MathF.Exp(-4.4f * t) * MathF.Cos(t * MathF.PI * 2.2f) * (1f - t);
            if (imp.Lunge) { sx += s; sy -= s * .45f; }
            else { sy -= s; sx += s * .62f; }
        }

        // Startup crouch during the procedural wind-up, released as a forward stretch on the dash burst.
        if (cinema.Phase == "Dash" && ProceduralWindupEnabled && !HasAuthoredDashPrep(player ? "player" : "enemy"))
        {
            float p = Math.Clamp(cinema.DashProgress, 0f, 1f);
            float prepEnd = ComputeSharedDashPrepEnd();
            if (p < prepEnd)
            {
                float u = p / Math.Max(.01f, prepEnd);
                float crouch = .065f * MathF.Sin(u * MathF.PI * .5f);
                sy -= crouch; sx += crouch * .55f;
            }
            else
            {
                float v = Math.Clamp((p - prepEnd) / .22f, 0f, 1f);
                float burst = .05f * (1f - v) * (1f - v);
                sx += burst; sy -= burst * .4f;
            }
        }
        return new Vector2(sx, sy);
    }

    /// <summary>Tint multiplier for the loser's impact flash (Lit sprites accept HDR tints).</summary>
    private Color CombatFeelTint(bool player, Color tint)
    {
        if (ReducedMotion) return tint;
        var imp = player ? playerImpulse : enemyImpulse;
        const double flashSeconds = .11;
        if (imp.FlashAge >= flashSeconds) return tint;
        float k = (float)(1 - imp.FlashAge / flashSeconds);
        k = k * k * imp.FlashStrength;
        float boost = 1f + 1.25f * k;
        return new Color(tint.R * boost, tint.G * boost, tint.B * boost, tint.A);
    }

    private float lastTrailPlayerX = float.NaN, lastTrailEnemyX = float.NaN;

    /// <summary>
    /// True for the winner during its decisive strike, so the afterimage trail emits — but only while the body
    /// actually travels (0.6–34 world units per frame). Ruler teleports and standing still never leave ghosts.
    /// </summary>
    private bool WinnerStrikeForcesTrail(bool player)
    {
        float x = player ? arenaPlacement.Player.X : arenaPlacement.Enemy.X;
        float last = player ? lastTrailPlayerX : lastTrailEnemyX;
        if (player) lastTrailPlayerX = x; else lastTrailEnemyX = x;
        if (ReducedMotion || !Busy || float.IsNaN(last)) return false;
        float step = MathF.Abs(x - last);
        if (step < .6f || step > 34f) return false;
        if (activeStep is { Clash: null } s && s.Section is "Attack" or "Finisher" && (s.Actor == "player") == player && !IsGuardStep(s))
            return true;
        return winnerStrikeAge < .2 && winnerStrikeIsPlayer == player;
    }

    private void DrawDirectionalHitFxOn(CanvasItem target)
    {
        if (activeDirectionalFx.Count == 0) return;
        foreach (var fx in activeDirectionalFx)
        {
            float age = (float)fx.Age;
            ArenaTransformOn(target, fx.WorldPoint, 0f, Vector2.One);
            Vector2 dir = fx.Dir;
            Color accent = fx.Accent;

            // a) Coin-clash pulse: concentrated white core + fast expanding ring at the exact meeting point.
            if (fx.IsClash)
            {
                float core = 1f - Math.Clamp(age / .075f, 0f, 1f);
                if (core > 0f)
                {
                    // small, hot and brief: marks the exact meeting point without hiding fists or faces
                    target.DrawCircle(Vector2.Zero, 7f + 7f * (1f - core), new Color(1f, 1f, 1f, .9f * core));
                    target.DrawCircle(Vector2.Zero, 16f + 8f * (1f - core), new Color(accent.R, accent.G, accent.B, .22f * core));
                }
                float ringT = Math.Clamp(age / .14f, 0f, 1f);
                if (ringT < 1f)
                {
                    float ease = 1f - (1f - ringT) * (1f - ringT) * (1f - ringT);
                    float radius = 10f + 44f * ease;   // stays inside the gap between the two heads
                    var ringColor = new Color(1f, .96f, .86f, .8f * (1f - ringT) * (1f - ringT));
                    target.DrawArc(Vector2.Zero, radius, 0f, MathF.Tau, 40, ringColor, 4f * (1f - ringT) + .8f, true);
                }
            }

            // b) Slash arc: a crescent that sweeps across the contact, bulging along the blow direction.
            if (!fx.IsTie)
            {
                float radius = fx.IsClash ? 58f : fx.Heavy ? 104f : 82f;
                float thickness = fx.IsClash ? 9f : fx.Heavy ? 18f : 13f;
                float sweepT = Math.Clamp(age / .085f, 0f, 1f);          // head reveal (fast, ease-in)
                float fadeT = Math.Clamp((age - .06f) / .2f, 0f, 1f);    // tail catches up and fades
                float head = sweepT * sweepT;
                float tail = fadeT * (2f - fadeT);
                if (head > tail + .02f)
                {
                    const int segments = 18;
                    float span = 2.15f;                                     // ~123° crescent
                    Vector2 center = -dir * radius * .62f;
                    float baseAngle = dir.Angle() + fx.ArcTilt;
                    var outer = new List<Vector2>(segments + 1);
                    var inner = new List<Vector2>(segments + 1);
                    for (int i = 0; i <= segments; i++)
                    {
                        float s = Mathf.Lerp(tail, head, i / (float)segments);
                        float ang = baseAngle - span * .5f + span * s;
                        float taper = MathF.Sin(MathF.PI * s);
                        Vector2 n = Vector2.FromAngle(ang);
                        outer.Add(center + n * (radius + thickness * .5f * taper));
                        inner.Add(center + n * (radius - thickness * .5f * taper));
                    }
                    float alpha = 1f - fadeT * .85f;
                    DrawCrescent(target, outer, inner, new Color(accent.R, accent.G, accent.B, .85f * alpha));
                    // white-hot core line on the leading edge
                    var coreLine = new Vector2[outer.Count];
                    for (int i = 0; i < outer.Count; i++) coreLine[i] = outer[i].Lerp(inner[i], .35f);
                    target.DrawPolyline(coreLine, new Color(1f, 1f, 1f, .95f * alpha), MathF.Max(1.5f, thickness * .22f), true);
                }
            }

            // c) Streak sparks along the blow vector (drag-decelerated, stretched by speed).
            foreach (var sp in fx.Sparks)
            {
                if (age >= sp.Life) continue;
                float lt = age / sp.Life;
                float travel = (1f - MathF.Exp(-6f * age)) / 6f;           // integral of v·e^(-6t)
                Vector2 pos = sp.Velocity * travel + dir * 6f;
                Vector2 vel = sp.Velocity * MathF.Exp(-6f * age);
                Vector2 tailPos = pos - vel * .026f;
                Color c = new Color(1f, 1f, 1f).Lerp(accent, Math.Clamp(lt * 1.6f, 0f, 1f));
                c.A = 1f - lt * lt;
                target.DrawLine(tailPos, pos, c, sp.Width * (1f - lt * .6f), true);
            }

            // d) Micro-shards of the clashing coins: spin, gravity, desaturate and fade.
            foreach (var sh in fx.Shards)
            {
                if (age >= sh.Life) continue;
                float lt = age / sh.Life;
                Vector2 pos = sh.Velocity * age + new Vector2(0, 900f * age * age);
                float rot = sh.Spin * age;
                Vector2 a1 = pos + Vector2.FromAngle(rot) * sh.Size;
                Vector2 a2 = pos + Vector2.FromAngle(rot + 2.3f) * sh.Size * .7f;
                Vector2 a3 = pos + Vector2.FromAngle(rot + 4.1f) * sh.Size * .85f;
                Color c = new Color(1f, .93f, .7f).Lerp(new Color(.6f, .6f, .62f), lt);
                c.A = 1f - lt;
                target.DrawPrimitive([a1, a2, a3], [c, c, c], []);
            }
        }
        LocalTransformOn(target, Vector2.Zero, 0, Vector2.One);
    }

    private static void DrawCrescent(CanvasItem target, List<Vector2> outer, List<Vector2> inner, Color color)
    {
        // DrawPrimitive draws the quad directly (no triangulation), so tapered zero-width ends are safe.
        var colors = new[] { color, color, color, color };
        for (int i = 0; i < outer.Count - 1; i++)
            target.DrawPrimitive([outer[i], outer[i + 1], inner[i + 1], inner[i]], colors, []);
    }
}
