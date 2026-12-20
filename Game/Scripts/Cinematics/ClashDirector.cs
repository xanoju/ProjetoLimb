using Godot;
using System.Threading.Tasks;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

/// <summary>
/// Stage contract for standalone async playback of a ClashTimeline (AnimatedSprite2D + Camera2D).
/// </summary>
public interface IClashStageBridge
{
    Node2D AttackerNode { get; }
    Node2D DefenderNode { get; }
    AnimatedSprite2D? AttackerSprite { get; }
    AnimatedSprite2D? DefenderSprite { get; }
    Camera2D? Camera { get; }
    Vector2 AttackerHome { get; }
    Vector2 DefenderHome { get; }
    void StartCoinFlip(float durationSeconds, ClashCoinAnim? attackerCoin, ClashCoinAnim? defenderCoin);
    void BreakCoinVisual(string ownerId);
    void ShowHitDamage(int damage, bool isStagger);
}

/// <summary>
/// Pure asynchronous / synchronized visual player for Core-computed ClashTimeline contracts.
/// Performs ZERO damage, RNG, or rule calculations.
/// Synchronizes Sprites, Coins, Procedural VFX, Hitstop (SpeedScale=0, never Engine.TimeScale=0),
/// Micro Zoom Punch, Screen Shake, Knockback, and Limbus-style CombatFrameOverlay.
/// </summary>
public partial class ClashDirector : Node
{
    public CombatFrameOverlay Overlay { get; private set; } = null!;
    public Node2D VfxLayer { get; private set; } = null!;

    public ClashTimeline? CurrentTimeline { get; private set; }
    public bool IsHitstopActive => hitstopRemaining > 0f;
    public bool IsChaseDashActive => chaseRemaining > 0f;
    public bool PlayerChasing { get; private set; }
    public bool EnemyChasing { get; private set; }
    public float ChaseProgress => chaseDuration > 0f ? Math.Clamp(1f - chaseRemaining / chaseDuration, 0f, 1f) : 1f;
    public float ZoomPunchScale { get; private set; } = 1f;
    public Vector2 ShakeOffset { get; private set; } = Vector2.Zero;
    public float PlayerKnockbackX { get; private set; }
    public float EnemyKnockbackX { get; private set; }

    // Audit / telemetry counters (visual evidence only)
    public int VfxSpawnCount { get; private set; }
    public int HitstopCount { get; private set; }
    public int ChaseDashCount { get; private set; }
    public int DefenseVisualFrames { get; private set; }
    public int HitVisualFrames { get; private set; }
    public float MaxCumulativePushPx { get; private set; }
    public float PeakZoomPunch { get; private set; } = 1f;
    public float PeakShakePx { get; private set; }
    public float PeakKnockbackPx { get; private set; }
    public float PeakOverlayMarginPx { get; private set; }
    public bool TimeScalePreservedDuringHitstop { get; private set; } = true;
    public string LastVfxPreset { get; private set; } = "";
    public string ActivePhase { get; private set; } = "Idle";
    public bool SuppressVfxSpawn { get; set; }
    public bool EnableProceduralCollisionVfx { get; set; } = false;
    public bool RulerHandlesKnockback { get; set; }

    public void RecordRulerPushback(float distancePx)
    {
        if (distancePx > PeakKnockbackPx) PeakKnockbackPx = distancePx;
        if (distancePx > MaxCumulativePushPx) MaxCumulativePushPx = distancePx;
    }

    public void RecordDefenseVisual() => DefenseVisualFrames++;

    public void RecordDefenseVisual(bool defenderIsPlayer)
    {
        DefenseVisualFrames++;
        if (Overlay is not null && lastImpactAge >= 0.16f &&
            (Overlay.CurrentAction != CombatMosaicActionKind.Defense || Overlay.CurrentActorIsPlayer != defenderIsPlayer))
        {
            Overlay.SetActionPose(CombatMosaicActionKind.Defense, defenderIsPlayer, heavy: false, transitionDuration: 0.11f);
        }
    }

    public void RecordHitVisual(bool defenderIsPlayer) => HitVisualFrames++;

    public void ConfigureMosaic(CombatMosaicSettings? settings) => Overlay?.SetMosaicSettings(settings);

    public void SetActorThemeColors(Color? playerColor, Color? enemyColor) => Overlay?.SetActorThemeColors(playerColor, enemyColor);

    public void NotifyAdvance(bool attackerIsPlayer, float duration = 0.14f)
    {
        if (Overlay is not null && lastImpactAge >= 0.12f)
            Overlay.SetActionPose(CombatMosaicActionKind.Advance, attackerIsPlayer, heavy: false, transitionDuration: Math.Clamp(duration, 0.06f, 0.35f));
    }

    private readonly List<CollisionVfxInstance> activeVfx = [];
    private float hitstopRemaining;
    private float lastImpactAge = 10f;
    private float impactStrength;
    private float shakeDirection = 1f;
    public float ContactPulse => impactStrength * MathF.Pow(Math.Max(0f, 1f - lastImpactAge / .235f), 2f);
    public float ImpactDirection => shakeDirection;
    private float chaseRemaining;
    private float chaseDuration = 0.22f;
    private float shakeRemaining;
    private float shakeDuration = 0.15f;
    private float shakeAmplitude;
    private int exchangeCursor;
    private int hitCursor;
    private float chaseFrom;
    private float chaseTo;
    private Tween? zoomTween;
    private Tween? knockbackTween;
    private Tween? chaseTween;

    public override void _Ready()
    {
        Name = "ClashDirector";

        Overlay = new CombatFrameOverlay();
        AddChild(Overlay);

        VfxLayer = new Node2D { Name = "ClashVfxLayer", ZIndex = 45 };
        var vfxCanvas = new CanvasLayer { Name = "ClashVfxCanvas", Layer = 9 };
        vfxCanvas.AddChild(VfxLayer);
        AddChild(vfxCanvas);
    }

    public override void _Process(double delta) => StepToolClock(delta);

    public void StepToolClock(double delta)
    {
        float dt = (float)delta;
        lastImpactAge += dt;

        if (hitstopRemaining > 0f)
        {
            if (Math.Abs(Engine.TimeScale - 1.0) > 0.001)
                TimeScalePreservedDuringHitstop = false;
            hitstopRemaining = MathF.Max(0f, hitstopRemaining - dt);
            if (hitstopRemaining <= 0f)
                SetActiveVfxPaused(false);
        }

        if (chaseRemaining > 0f)
        {
            chaseRemaining = MathF.Max(0f, chaseRemaining - dt);
            if (SuppressVfxSpawn)
            {
                if (PlayerChasing) PlayerKnockbackX = Mathf.Lerp(chaseFrom, chaseTo, ChaseProgress);
                else if (EnemyChasing) EnemyKnockbackX = Mathf.Lerp(chaseFrom, chaseTo, ChaseProgress);
            }
            if (chaseRemaining <= 0f)
            {
                PlayerChasing = false;
                EnemyChasing = false;
            }
        }

        if (shakeRemaining > 0f)
        {
            shakeRemaining = MathF.Max(0f, shakeRemaining - dt);
            float t = 1f - (shakeRemaining / MathF.Max(0.01f, shakeDuration));
            float decay = (1f - t) * (1f - t);
            float sx = shakeDirection * MathF.Cos(t * MathF.Tau * 1.48f) * shakeAmplitude * decay;
            float sy = -MathF.Sin(t * MathF.Tau * 1.72f + .5f) * shakeAmplitude * .42f * decay;
            ShakeOffset = new Vector2(sx, sy);
            float mag = ShakeOffset.Length();
            if (mag > PeakShakePx) PeakShakePx = mag;
        }
        else
        {
            ShakeOffset = Vector2.Zero;
        }

        if (Overlay is not null && Overlay.CurrentMarginPx > PeakOverlayMarginPx)
            PeakOverlayMarginPx = Overlay.CurrentMarginPx;

        activeVfx.RemoveAll(v => !IsInstanceValid(v));
    }

    public void UpdateTimeline(ClashTimeline timeline) => CurrentTimeline = timeline;

    public void PrepareRound(ClashTimeline timeline)
    {
        impactStrength = 0f;
        CurrentTimeline = timeline;
        exchangeCursor = 0;
        hitCursor = 0;
        ActivePhase = "Engagement";
        Overlay.SetEngagement(24f, 0.25f);
    }

    public void TriggerIntegratedImpact(bool isClash, bool attackerIsPlayer, Vector2 clashScreenPoint, bool reducedMotion, bool isTie = false)
    {
        float dir = attackerIsPlayer ? 1f : -1f;
        int hitstopMs;
        float targetZoom;
        int marginPx;
        string preset;
        bool heavy;

        if (isClash)
        {
            ActivePhase = "ClashImpact";
            var ex = CurrentTimeline is not null && exchangeCursor < CurrentTimeline.Exchanges.Count
                ? CurrentTimeline.Exchanges[exchangeCursor++]
                : null;
            hitstopMs = ex?.HitstopMs ?? 95;
            targetZoom = ex?.CameraZoom ?? 1.28f;
            marginPx = ex?.FrameMarginPx ?? 48;
            preset = ex?.VfxPreset ?? "clash_spark_heavy";
            heavy = false;
            if (!isTie && ex is not null && !string.IsNullOrEmpty(ex.WinnerId))
                dir = ex.WinnerId == CurrentTimeline!.AttackerId ? 1f : -1f;
        }
        else
        {
            ActivePhase = "UnopposedHit";
            var hit = CurrentTimeline is not null && hitCursor < CurrentTimeline.UnopposedHits.Count
                ? CurrentTimeline.UnopposedHits[hitCursor++]
                : null;
            hitstopMs = hit?.HitstopMs ?? 115;
            targetZoom = hit?.CameraZoom ?? 1.42f;
            marginPx = hit?.FrameMarginPx ?? 72;
            preset = hit?.VfxPreset ?? "impact_slash_crit";
            heavy = hit is null || hit.IsStagger || (CurrentTimeline is not null && hitCursor >= CurrentTimeline.UnopposedHits.Count);
        }

        // 1. Procedural Collision VFX (disabled by default; manual per-frame VFX owns effects)
        LastVfxPreset = preset;
        if (EnableProceduralCollisionVfx && !SuppressVfxSpawn)
        {
            var vfx = CollisionVfxFactory.Spawn(VfxLayer, preset, clashScreenPoint, dir);
            activeVfx.Add(vfx);
            VfxSpawnCount++;
        }

        // 2. Dynamic Limbus Frame Overlay (crop + directional ±12px punch + white/orange glow)
        lastImpactAge = 0f;
        impactStrength = reducedMotion || SuppressVfxSpawn ? 0f : heavy ? 1f : isClash ? .66f : .84f;
        shakeDirection = dir;
        Overlay.PulseImpact(marginPx, dir, heavy);
        if (marginPx > PeakOverlayMarginPx) PeakOverlayMarginPx = marginPx;

        if (reducedMotion) return;

        // 3. Hitstop (SpeedScale=0 on rigs and VFX only; Engine.TimeScale stays 1.0).
        //    Presentation-only clamp to 4–6 frames @60fps: coin clashes are crisp (4f), the winner's
        //    decisive strike holds 5f and the final/heavy blow 6f. Core's suggested value is the upper hint.
        int frameMs = isClash ? 67 : heavy ? 100 : 84;
        StartHitstop(Math.Clamp(hitstopMs, 67, frameMs));

        // 4. Zoom punch: 5–12% effective framing push (reference HUD attenuates ×0.76),
        //    instant on contact and an elastic (back-out) settle back to the base framing.
        float punchMultiplier = isClash
            ? Math.Clamp(1f + (targetZoom - 1.12f) * 0.45f, 1.075f, 1.10f)
            : heavy ? 1.155f : 1.12f;
        if (!SuppressVfxSpawn)
        {
            StartZoomPunch(punchMultiplier, heavy ? 0.42f : 0.34f);

            // 5. Directional screen shake weighted by blow: coin clash 7px, strike 10px, heavy 14px.
            StartShake(isClash ? 7f : heavy ? 14f : 10f, heavy ? 0.22f : 0.16f);
        }

        // 6. Cumulative persistent pushback on defender (except on ties, or when the sliding ruler handles exact +1 -> +2 drag)
        if (!isTie && !RulerHandlesKnockback)
            StartCumulativePushback(targetIsEnemy: dir > 0, distancePx: isClash ? 110f : (heavy ? 115f : 95f));
    }

    /// <summary>Fires an extra multi-hit screen impact on subsequent impact_frames without advancing timeline cursors.</summary>
    public void TriggerSecondaryImpact(bool isClash, bool attackerIsPlayer, Vector2 clashScreenPoint, bool reducedMotion)
    {
        float dir = attackerIsPlayer ? 1f : -1f;
        string preset = string.IsNullOrWhiteSpace(LastVfxPreset) ? "impact_slash_crit" : LastVfxPreset;
        if (EnableProceduralCollisionVfx && !SuppressVfxSpawn)
        {
            var vfx = CollisionVfxFactory.Spawn(VfxLayer, preset, clashScreenPoint, dir);
            activeVfx.Add(vfx);
            VfxSpawnCount++;
        }
        lastImpactAge = 0f;
        impactStrength = reducedMotion || SuppressVfxSpawn ? 0f : .57f;
        shakeDirection = dir;
        Overlay.PulseImpact(isClash ? 48 : 64, dir, heavy: false);
        if (reducedMotion) return;
        StartHitstop(67);
        if (!SuppressVfxSpawn)
        {
            StartZoomPunch(1.075f, 0.24f);
            StartShake(8f, 0.12f);
        }
    }

    public bool TryBeginChaseDash(bool attackerIsPlayer, float duration = 0.22f)
    {
        float gap = EnemyKnockbackX - PlayerKnockbackX;
        if (gap <= 20f) return false;

        chaseTween?.Kill();
        ChaseDashCount++;
        ActivePhase = "ChaseDash";
        chaseDuration = Math.Max(0.08f, duration);
        chaseRemaining = chaseDuration;
        if (lastImpactAge >= 0.08f)
            Overlay?.SetActionPose(CombatMosaicActionKind.Advance, attackerIsPlayer, heavy: false, transitionDuration: Math.Clamp(duration * 0.6f, 0.06f, 0.16f));

        if (attackerIsPlayer)
        {
            PlayerChasing = true;
            EnemyChasing = false;
            float from = PlayerKnockbackX;
            float to = EnemyKnockbackX;
            chaseFrom = from;
            chaseTo = to;
            if (!SuppressVfxSpawn)
            {
                chaseTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                chaseTween.TweenMethod(Callable.From<float>(v => PlayerKnockbackX = v), from, to, chaseDuration);
            }
        }
        else
        {
            EnemyChasing = true;
            PlayerChasing = false;
            float from = EnemyKnockbackX;
            float to = PlayerKnockbackX;
            chaseFrom = from;
            chaseTo = to;
            if (!SuppressVfxSpawn)
            {
                chaseTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                chaseTween.TweenMethod(Callable.From<float>(v => EnemyKnockbackX = v), from, to, chaseDuration);
            }
        }
        return true;
    }

    public void BeginReset(float duration = 0.30f)
    {
        ActivePhase = "Reset";
        Overlay.ResetFrame(duration);
        hitstopRemaining = 0f;
        chaseRemaining = 0f;
        PlayerChasing = false;
        EnemyChasing = false;
        chaseTween?.Kill();
        SetActiveVfxPaused(false);
        ResetOffsetsSmooth(duration);
    }

    public void ResetImmediate()
    {
        impactStrength = 0f;
        ActivePhase = "Idle";
        hitstopRemaining = 0f;
        chaseRemaining = 0f;
        PlayerChasing = false;
        EnemyChasing = false;
        shakeRemaining = 0f;
        ShakeOffset = Vector2.Zero;
        ZoomPunchScale = 1f;
        PlayerKnockbackX = 0f;
        EnemyKnockbackX = 0f;
        zoomTween?.Kill();
        knockbackTween?.Kill();
        chaseTween?.Kill();
        Overlay?.ResetImmediate();
        foreach (var v in activeVfx)
            if (IsInstanceValid(v)) v.QueueFree();
        activeVfx.Clear();
    }

    /// <summary>
    /// Standalone async ClashTimeline player strictly following SKILL_1V1_CLASH_CHOREOGRAPHY.md:
    /// ENGAGEMENT -> WIND-UP & COIN FLIP -> IMPACT MOMENT -> UNOPPOSED HITS -> RESET.
    /// </summary>
    public async Task PlayTimelineAsync(ClashTimeline timeline, IClashStageBridge stage)
    {
        impactStrength = 0f;
        CurrentTimeline = timeline;
        float anchorX = timeline.ClashAnchorX;

        // 1. ENGAGEMENT (0.00s -> 0.25s)
        ActivePhase = "Engagement";
        stage.AttackerSprite?.Play("dash");
        stage.DefenderSprite?.Play("dash");
        Overlay.SetEngagement(24f, 0.25f);

        var engageTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        engageTween.TweenProperty(stage.AttackerNode, "position:x", anchorX - 64f, 0.25);
        engageTween.TweenProperty(stage.DefenderNode, "position:x", anchorX + 64f, 0.25);
        if (stage.Camera is not null)
            engageTween.TweenProperty(stage.Camera, "zoom", new Vector2(1.12f, 1.12f), 0.25);
        await ToSignal(engageTween, Tween.SignalName.Finished);

        // 2 & 3. EXCHANGES (WIND-UP + COIN FLIP -> IMPACT MOMENT)
        foreach (var ex in timeline.Exchanges)
        {
            ActivePhase = "WindUp";
            float leadA = ex.AttackerCoin?.LeadTimeSeconds ?? 0.25f;
            float leadD = ex.DefenderCoin?.LeadTimeSeconds ?? 0.25f;
            float leadTime = MathF.Max(0.05f, MathF.Max(leadA, leadD));

            if (ex.AttackerCoin is not null) stage.AttackerSprite?.Play(ex.AttackerCoin.AnimName);
            if (ex.DefenderCoin is not null) stage.DefenderSprite?.Play(ex.DefenderCoin.AnimName);
            stage.StartCoinFlip(leadTime * 0.85f, ex.AttackerCoin, ex.DefenderCoin);

            await WaitSeconds(leadTime);

            // IMPACT MOMENT (exact impact_frame)
            ActivePhase = "ClashImpact";
            Vector2 clashPoint = (stage.AttackerNode.GlobalPosition + stage.DefenderNode.GlobalPosition) * 0.5f + Vector2.Up * 96f;
            float dir = ex.WinnerId == timeline.DefenderId ? -1f : 1f;

            CollisionVfxInstance? vfx = null;
            if (EnableProceduralCollisionVfx && !SuppressVfxSpawn)
            {
                vfx = CollisionVfxFactory.Spawn(VfxLayer, ex.VfxPreset, clashPoint, dir);
                activeVfx.Add(vfx);
                VfxSpawnCount++;
            }
            LastVfxPreset = ex.VfxPreset;

            if (!string.IsNullOrEmpty(ex.BrokenCoinOwner))
                stage.BreakCoinVisual(ex.BrokenCoinOwner);

            shakeDirection = dir;
            Overlay.PulseImpact(ex.FrameMarginPx, dir, heavy: false);
            StartShake(9f, 0.15f);

            // Camera micro-zoom punch
            if (stage.Camera is not null)
            {
                stage.Camera.Zoom = new Vector2(ex.CameraZoom, ex.CameraZoom);
                var zTw = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                zTw.TweenProperty(stage.Camera, "zoom", new Vector2(1.14f, 1.14f), 0.18);
            }

            // Knockback on loser
            if (!string.IsNullOrEmpty(ex.BrokenCoinOwner))
            {
                var loserNode = ex.BrokenCoinOwner == timeline.AttackerId ? stage.AttackerNode : stage.DefenderNode;
                float kbDir = ex.BrokenCoinOwner == timeline.AttackerId ? -18f : 18f;
                var kbTw = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                kbTw.TweenProperty(loserNode, "position:x", loserNode.Position.X + kbDir, 0.10);
            }

            // Hitstop via SpeedScale = 0 ONLY (never Engine.TimeScale = 0)
            await ExecuteStandaloneHitstop(ex.HitstopMs, stage.AttackerSprite, stage.DefenderSprite, vfx);
            await WaitSeconds(0.16f);
        }

        // 4. UNOPPOSED HITS
        for (int i = 0; i < timeline.UnopposedHits.Count; i++)
        {
            var hit = timeline.UnopposedHits[i];
            bool attackerIsA = hit.AttackerId == timeline.AttackerId;
            var atkSprite = attackerIsA ? stage.AttackerSprite : stage.DefenderSprite;
            var defNode = attackerIsA ? stage.DefenderNode : stage.AttackerNode;
            float dir = attackerIsA ? 1f : -1f;

            ActivePhase = "WindUp";
            atkSprite?.Play(hit.AnimName);
            await WaitSeconds(MathF.Max(0.05f, hit.LeadTimeSeconds));

            ActivePhase = "UnopposedHit";
            Vector2 clashPoint = (stage.AttackerNode.GlobalPosition + stage.DefenderNode.GlobalPosition) * 0.5f + Vector2.Up * 96f;
            CollisionVfxInstance? vfx = null;
            if (EnableProceduralCollisionVfx && !SuppressVfxSpawn)
            {
                vfx = CollisionVfxFactory.Spawn(VfxLayer, hit.VfxPreset, clashPoint, dir);
                activeVfx.Add(vfx);
                VfxSpawnCount++;
            }
            LastVfxPreset = hit.VfxPreset;

            stage.ShowHitDamage(hit.Damage, hit.IsStagger);
            shakeDirection = dir;
            Overlay.PulseImpact(hit.FrameMarginPx, dir, heavy: hit.IsStagger || i == timeline.UnopposedHits.Count - 1);
            StartShake(12f, 0.15f);

            if (stage.Camera is not null)
            {
                stage.Camera.Zoom = new Vector2(hit.CameraZoom, hit.CameraZoom);
                var zTw = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
                zTw.TweenProperty(stage.Camera, "zoom", new Vector2(1.16f, 1.16f), 0.18);
            }

            var kbTw = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            kbTw.TweenProperty(defNode, "position:x", defNode.Position.X + dir * 18f, 0.10);

            await ExecuteStandaloneHitstop(hit.HitstopMs, stage.AttackerSprite, stage.DefenderSprite, vfx);
            await WaitSeconds(0.18f);
        }

        // 5. RESET (0.30s)
        ActivePhase = "Reset";
        Overlay.ResetFrame(0.30f);
        var resetTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        resetTween.TweenProperty(stage.AttackerNode, "position", stage.AttackerHome, 0.30);
        resetTween.TweenProperty(stage.DefenderNode, "position", stage.DefenderHome, 0.30);
        if (stage.Camera is not null)
            resetTween.TweenProperty(stage.Camera, "zoom", Vector2.One, 0.30);
        await ToSignal(resetTween, Tween.SignalName.Finished);
        ActivePhase = "Idle";
    }

    private void StartHitstop(int ms)
    {
        if (ms <= 0) return;
        HitstopCount++;
        hitstopRemaining = MathF.Max(hitstopRemaining, ms / 1000f);
        SetActiveVfxPaused(true);
    }

    private void StartZoomPunch(float peakScale, float returnSeconds)
    {
        zoomTween?.Kill();
        ZoomPunchScale = peakScale;
        if (peakScale > PeakZoomPunch) PeakZoomPunch = peakScale;
        // Back-out: settles slightly past the base framing (≈ -1.5% of the punch) and springs back.
        zoomTween = CreateTween().SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        zoomTween.TweenMethod(Callable.From<float>(z => ZoomPunchScale = z), peakScale, 1f, returnSeconds);
    }

    private void StartShake(float amplitudePx, float durationSeconds)
    {
        shakeAmplitude = amplitudePx;
        shakeDuration = durationSeconds;
        shakeRemaining = durationSeconds;
        ShakeOffset = new Vector2(shakeDirection, -.2f) * amplitudePx;
    }

    private void StartCumulativePushback(bool targetIsEnemy, float distancePx)
    {
        knockbackTween?.Kill();
        if (distancePx > PeakKnockbackPx) PeakKnockbackPx = distancePx;
        if (targetIsEnemy)
        {
            float from = EnemyKnockbackX;
            float to = Math.Min(520f, from + distancePx);
            if (MathF.Abs(to) > MaxCumulativePushPx) MaxCumulativePushPx = MathF.Abs(to);
            if (SuppressVfxSpawn) { EnemyKnockbackX = to; return; }
            knockbackTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            knockbackTween.TweenMethod(Callable.From<float>(v => EnemyKnockbackX = v), from, to, 0.18f);
        }
        else
        {
            float from = PlayerKnockbackX;
            float to = Math.Max(-520f, from - distancePx);
            if (MathF.Abs(to) > MaxCumulativePushPx) MaxCumulativePushPx = MathF.Abs(to);
            if (SuppressVfxSpawn) { PlayerKnockbackX = to; return; }
            knockbackTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            knockbackTween.TweenMethod(Callable.From<float>(v => PlayerKnockbackX = v), from, to, 0.18f);
        }
    }

    private void ResetOffsetsSmooth(float duration)
    {
        zoomTween?.Kill();
        knockbackTween?.Kill();
        zoomTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        zoomTween.TweenMethod(Callable.From<float>(z => ZoomPunchScale = z), ZoomPunchScale, 1f, duration);
        zoomTween.TweenMethod(Callable.From<float>(v => PlayerKnockbackX = v), PlayerKnockbackX, 0f, duration);
        zoomTween.TweenMethod(Callable.From<float>(v => EnemyKnockbackX = v), EnemyKnockbackX, 0f, duration);
    }

    private void SetActiveVfxPaused(bool paused)
    {
        foreach (var v in activeVfx)
            if (IsInstanceValid(v)) v.SetPaused(paused);
    }

    private async Task ExecuteStandaloneHitstop(int ms, AnimatedSprite2D? a, AnimatedSprite2D? b, CollisionVfxInstance? vfx)
    {
        if (ms <= 0) return;
        HitstopCount++;
        if (Math.Abs(Engine.TimeScale - 1.0) > 0.001) TimeScalePreservedDuringHitstop = false;
        if (a is not null) a.SpeedScale = 0f;
        if (b is not null) b.SpeedScale = 0f;
        if (vfx is not null && IsInstanceValid(vfx)) vfx.SetPaused(true);
        await WaitSeconds(ms / 1000f);
        if (a is not null) a.SpeedScale = 1f;
        if (b is not null) b.SpeedScale = 1f;
        if (vfx is not null && IsInstanceValid(vfx)) vfx.SetPaused(false);
    }

    private async Task WaitSeconds(float seconds)
    {
        if (seconds <= 0f) return;
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }
}
