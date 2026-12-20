using Godot;
using Threadbound.Core.Duel;
using Threadbound.Presentation;

public partial class DuelView
{
    private ClashDirector? clashDirector;
    private bool lastClashWinnerIsPlayer = true;
    private Vector2 contactWorld;
    private readonly List<DuelEvent> currentTurnChoreographyEvents = [];
    private float ContactPulse => ReferenceHudActive && !ReducedMotion && cinemaHud.Mode == "Cinematic"
        ? clashDirector?.ContactPulse ?? 0f : 0f;
    public ClashDirector? ClashChoreographyDirector => clashDirector;
    private bool IsClashHitstop => clashDirector is not null && clashDirector.IsHitstopActive;
    private bool IsClashChaseDash => clashDirector is not null && clashDirector.IsChaseDashActive;

    private bool TryStartChaseDashForNext(AnimationStep next)
    {
        if (clashDirector is null || ReducedMotion || RulerChoreographyEnabled) return false;
        if (next.Clash is not null)
            return clashDirector.TryBeginChaseDash(lastClashWinnerIsPlayer, 0.22f);
        if (next.Section == "Attack")
            return clashDirector.TryBeginChaseDash(next.Actor == "player", 0.20f);
        return false;
    }

    private void EnsureClashChoreography()
    {
        if (clashDirector is not null && IsInstanceValid(clashDirector)) return;
        clashDirector = new ClashDirector();
        AddChild(clashDirector);
        if (IsToolPreview) clashDirector.SetProcess(false);
        clashDirector.ConfigureMosaic(cinema.Profile.Mosaic);
        SyncActorThemeColorsToDirector();
    }

    private void BeginClashChoreography(IReadOnlyList<DuelEvent> events)
    {
        EnsureClashChoreography();
        if (clashDirector is null) return;

        string playerId = PlayerCharacterId ?? catalog.Player.Name;
        string enemyId = EnemyCharacterId ?? catalog.Enemy.Name;
        float anchorX = CinemaEnabled ? cinema.Profile.MeetingX : 720f;
        string clashId = $"turn_{Session.Round:00}_clash_{presentationEpoch + 1:00}";

        ClashAnimMeta ResolveAnim(string actor, string skillId, int coinIndex, bool isHeads, bool isDestroyed)
        {
            string key = isDestroyed
                ? DuelVisualLibrary.DestroyedKey(actor, skillId, coinIndex)
                : DuelVisualLibrary.CoinKey(actor, skillId, coinIndex, isHeads);
            if (editorVisuals is not null && editorVisuals.TryGetValue(key, out var anim) && anim["frames"] is System.Text.Json.Nodes.JsonArray fs && fs.Count > 0)
            {
                var plan = VideoPlan(key);
                double avgSec = Math.Max(0.02, plan.SourceSeconds / fs.Count);
                float fps = (float)Math.Clamp(1.0 / avgSec, 2.0, 60.0);
                return new ClashAnimMeta(key, MathF.Round(fps, 1), plan.ImpactFrame);
            }
            return new ClashAnimMeta(key, 12f, 2);
        }

        currentTurnChoreographyEvents.Clear();
        currentTurnChoreographyEvents.AddRange(events);
        var timeline = ClashTimelineBuilder.Build(clashId, anchorX, playerId, enemyId, currentTurnChoreographyEvents, ResolveAnim);
        clashDirector.RulerHandlesKnockback = RulerChoreographyEnabled;
        clashDirector.ConfigureMosaic(cinema.Profile.Mosaic);
        SyncActorThemeColorsToDirector();
        clashDirector.PrepareRound(timeline);
        bool firstIsEnemy = events.FirstOrDefault(e => e.Kind is "ExchangeStarted" or "AttackStarted")?.Actor == "enemy";
        clashDirector.NotifyAdvance(!firstIsEnemy, cinema.Profile.Mosaic.TransitionSeconds * 0.6f);
    }

    private void AppendClashChoreography(IReadOnlyList<DuelEvent> more)
    {
        if (clashDirector is null || more.Count == 0) return;
        currentTurnChoreographyEvents.AddRange(more);
        string playerId = PlayerCharacterId ?? catalog.Player.Name;
        string enemyId = EnemyCharacterId ?? catalog.Enemy.Name;
        float anchorX = CinemaEnabled ? cinema.Profile.MeetingX : 720f;
        string clashId = $"turn_{Session.Round:00}_clash_{presentationEpoch + 1:00}";

        ClashAnimMeta ResolveAnim(string actor, string skillId, int coinIndex, bool isHeads, bool isDestroyed)
        {
            string key = isDestroyed
                ? DuelVisualLibrary.DestroyedKey(actor, skillId, coinIndex)
                : DuelVisualLibrary.CoinKey(actor, skillId, coinIndex, isHeads);
            if (editorVisuals is not null && editorVisuals.TryGetValue(key, out var anim) && anim["frames"] is System.Text.Json.Nodes.JsonArray fs && fs.Count > 0)
            {
                var plan = VideoPlan(key);
                double avgSec = Math.Max(0.02, plan.SourceSeconds / fs.Count);
                float fps = (float)Math.Clamp(1.0 / avgSec, 2.0, 60.0);
                return new ClashAnimMeta(key, MathF.Round(fps, 1), plan.ImpactFrame);
            }
            return new ClashAnimMeta(key, 12f, 2);
        }

        var timeline = ClashTimelineBuilder.Build(clashId, anchorX, playerId, enemyId, currentTurnChoreographyEvents, ResolveAnim);
        clashDirector.UpdateTimeline(timeline);
    }

    private sealed class YellowCollisionVfxBurst
    {
        public Vector2 WorldPoint;
        public float FacingSign;
        public float WorldSize;
        public double Age;
        public double FrameSeconds;
        public Texture2D[] Frames = [];
    }

    private readonly List<YellowCollisionVfxBurst> activeYellowCollisionVfx = [];
    public int YellowCollisionVfxCount { get; private set; }

    private Vector2? TryResolveYellowCollisionWorld(bool isClash, bool attackerIsPlayer, bool isTie)
    {
        if (arenaPlacement is null) return null;

        string attackerActor = attackerIsPlayer ? "player" : "enemy";
        Vector2? atkYellow = ResolveYellowContactWorld(attackerActor);
        if (isClash && isTie)
        {
            Vector2? otherYellow = ResolveYellowContactWorld(attackerIsPlayer ? "enemy" : "player");
            if (atkYellow is { } a && otherYellow is { } b)
                return (a + b) * 0.5f;
            return atkYellow ?? otherYellow;
        }
        return atkYellow;
    }

    private Vector2 ComputeClashWorldPoint(bool isClash, bool attackerIsPlayer, bool isTie)
    {
        if (TryResolveYellowCollisionWorld(isClash, attackerIsPlayer, isTie) is { } exactYellow)
            return exactYellow;
        if (arenaPlacement is null) return new Vector2(ActiveRulerCenterX, CinemaEnabled ? cinema.Profile.MeetingY - 96f : 371f);

        var p = arenaPlacement.Player;
        var e = arenaPlacement.Enemy;
        return new Vector2((p.X + e.X) * 0.5f, MathF.Min(p.Y, e.Y) - 96f);
    }

    private Vector2 ComputeClashScreenPoint(bool isClash, bool attackerIsPlayer, bool isTie)
    {
        if (arenaPlacement is null) return Size * 0.5f;
        contactWorld = ComputeClashWorldPoint(isClash, attackerIsPlayer, isTie);
        return GlobalPosition + ArenaPoint(contactWorld);
    }

    private void SpawnYellowCollisionVfx(bool isClash, bool attackerIsPlayer, bool isTie, bool heavy = false)
    {
        if (clashDirector?.SuppressVfxSpawn == true) return;
        if (TryResolveYellowCollisionWorld(isClash, attackerIsPlayer, isTie) is not { } worldPoint) return;
        var frames = FrameVfxDrawing.LoadDefaultYellowCollisionFrames();
        if (frames.Length == 0) return;

        float worldSize = heavy ? 148f : (isClash ? 128f : 138f);
        activeYellowCollisionVfx.Add(new YellowCollisionVfxBurst
        {
            WorldPoint = worldPoint,
            FacingSign = attackerIsPlayer ? 1f : -1f,
            WorldSize = worldSize,
            Age = 0,
            FrameSeconds = FrameVfxDrawing.DefaultYellowCollisionFrameSeconds,
            Frames = frames
        });
        YellowCollisionVfxCount++;
    }

    private void TickYellowCollisionVfx(double delta)
    {
        if (paused || activeYellowCollisionVfx.Count == 0) return;
        for (int i = activeYellowCollisionVfx.Count - 1; i >= 0; i--)
        {
            var burst = activeYellowCollisionVfx[i];
            burst.Age += delta;
            if (burst.Age >= burst.Frames.Length * Math.Max(0.005, burst.FrameSeconds))
                activeYellowCollisionVfx.RemoveAt(i);
        }
    }

    private void ClearYellowCollisionVfx() => activeYellowCollisionVfx.Clear();

    private void DrawYellowCollisionVfxOn(CanvasItem target)
    {
        if (activeYellowCollisionVfx.Count == 0) return;
        foreach (var burst in activeYellowCollisionVfx)
        {
            if (burst.Frames.Length == 0) continue;
            int frameIdx = Math.Clamp((int)(burst.Age / Math.Max(0.005, burst.FrameSeconds)), 0, burst.Frames.Length - 1);
            var tex = burst.Frames[frameIdx];
            if (!GodotObject.IsInstanceValid(tex)) continue;
            ArenaTransformOn(target, burst.WorldPoint, 0f, new Vector2(burst.FacingSign, 1f));
            float half = burst.WorldSize * 0.5f;
            target.DrawTextureRect(tex, new Rect2(-half, -half, burst.WorldSize, burst.WorldSize), false, Colors.White);
        }
        LocalTransformOn(target, Vector2.Zero, 0, Vector2.One);
    }

    private void OnClashChoreographyImpact(AnimationStep step, string marker)
    {
        if (clashDirector is null || marker is not ("contact" or "impact")) return;
        if (IsGuardStep(step)) return;
        bool isPassive = step.Clip == "@passive";
        bool isClash = !isPassive && (step.Clash is not null || step.Section == "Clash" || step.Section == "SimultaneousClash");
        bool pRolled = step.Clash?.Rolls.Any(r => r.Actor == "player") == true;
        bool eRolled = step.Clash?.Rolls.Any(r => r.Actor == "enemy") == true;
        bool isTie = isClash && pRolled && eRolled && string.IsNullOrEmpty(step.Clash?.Result.Actor);
        bool attackerIsPlayer = isClash
            ? (step.Clash?.Result.Actor == "player" || (string.IsNullOrEmpty(step.Clash?.Result.Actor) && pRolled && !eRolled))
            : step.Actor == "player";
        if (!isTie && !isPassive) lastClashWinnerIsPlayer = attackerIsPlayer;
        contactTint = isTie ? Gold : BattleAccent(attackerIsPlayer);
        PrepareArenaRender();
        clashDirector.TriggerIntegratedImpact(isClash, attackerIsPlayer, ComputeClashScreenPoint(isClash, attackerIsPlayer, isTie), ReducedMotion, isTie);
        SpawnYellowCollisionVfx(isClash, attackerIsPlayer, isTie, heavy: !isClash);
        if (!isPassive && clashDirector.SuppressVfxSpawn != true)
            TriggerCombatFeel(isClash, attackerIsPlayer, isTie, heavy: !isClash && step.Finisher, contactWorld);
    }

    private void EndClashChoreography() => clashDirector?.BeginReset(0.30f);

    private void ResetClashChoreography()
    {
        clashDirector?.ResetImmediate();
        ClearYellowCollisionVfx();
        ResetCombatFeel();
    }
}
