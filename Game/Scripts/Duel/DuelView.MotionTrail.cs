using System;
using System.Collections.Generic;
using Godot;
using Threadbound.Cinematics;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class DuelView {
    /// <summary>
    /// What a ghost must remember from the frame it was sampled on. Authored frames carry their own pivot
    /// and height (a hit-reaction frame can move the pivot by a quarter of the canvas), so drawing an old
    /// texture with the current frame's pivot displaced the ghost — e.g. behind a fighter being knocked back.
    /// </summary>
    private sealed record TrailVisual(Texture2D Texture, float PivotX, float PivotY, float Height);

    private readonly DeterministicMotionTrail<TrailVisual> playerMotionTrail = new();
    private readonly DeterministicMotionTrail<TrailVisual> enemyMotionTrail = new();
    private readonly List<MotionTrailGhost<TrailVisual>> playerTrailBuffer = new(16);
    private readonly List<MotionTrailGhost<TrailVisual>> enemyTrailBuffer = new(16);
    private TrailVisual? lastPlayerTrailVisual, lastEnemyTrailVisual;

    /// <summary>Reuses the last snapshot while nothing changed, so the trail allocates only on frame changes.</summary>
    private TrailVisual TrailVisualFor(bool player, ActorRender render)
    {
        ref TrailVisual? cached = ref player ? ref lastPlayerTrailVisual : ref lastEnemyTrailVisual;
        var d = render.Definition;
        if (cached is { } c && ReferenceEquals(c.Texture, render.Texture) && c.PivotX == d.PivotX && c.PivotY == d.PivotY && c.Height == d.Height)
            return c;
        cached = new TrailVisual(render.Texture, d.PivotX, d.PivotY, d.Height);
        return cached;
    }
    private bool wasInDash;

    public int ActiveMotionTrailGhosts => playerMotionTrail.Count + enemyMotionTrail.Count;
    public int PeakMotionTrailGhosts { get; private set; }

    private void ResetMotionTrails() {
        playerMotionTrail.Clear();
        enemyMotionTrail.Clear();
        playerTrailBuffer.Clear();
        enemyTrailBuffer.Clear();
        wasInDash = false;
        PeakMotionTrailGhosts = 0;
    }

    private void TickMotionTrails(double delta) {
        MotionTrailSettings settings = cinema.Profile.MotionTrail;
        if (!settings.Enabled || ReducedMotion || cinemaHud.Mode == "Exiting") {
            if (playerMotionTrail.Count > 0 || enemyMotionTrail.Count > 0) {
                playerMotionTrail.Clear();
                enemyMotionTrail.Clear();
            }
            wasInDash = false;
            return;
        }

        if (paused || CinematicHolding) {
            return;
        }

        double scaledDt = delta * (Busy ? PlaybackSpeed : 1);
        if (scaledDt <= 0d) {
            return;
        }

        bool inDash = cinema.Phase == "Dash";
        bool justTeleportedOutOfDash = wasInDash && !inDash;
        bool phaseAllowed = Busy && !justTeleportedOutOfDash && (inDash ? settings.ActiveOnDash : settings.ActiveOnFastAttacks);
        bool forceDashEmit = Busy && settings.ActiveOnDash && inDash && !IsClashHitstop
            && cinema.DashProgress >= ComputeSharedDashPrepEnd()
            && cinema.DashProgress <= ComputeDashCollideProgress();

        TrailVisual? playerTex = phaseAllowed && displayed.Player.Hp > 0 && CharacterTransitionAlpha(true) > 0.05f
            ? TrailVisualFor(true, playerRender)
            : null;
        TrailVisual? enemyTex = phaseAllowed && displayed.Enemy.Hp > 0 && CharacterTransitionAlpha(false) > 0.05f
            ? TrailVisualFor(false, enemyRender)
            : null;

        playerMotionTrail.Step(
            scaledDt,
            clock,
            arenaPlacement.Player.X,
            arenaPlacement.Player.Y,
            playerRender.Angle,
            playerRender.Pose.ScaleX,
            playerRender.Pose.ScaleY,
            false,
            playerTex,
            settings,
            forceDashEmit);

        enemyMotionTrail.Step(
            scaledDt,
            clock,
            arenaPlacement.Enemy.X,
            arenaPlacement.Enemy.Y,
            enemyRender.Angle,
            enemyRender.Pose.ScaleX,
            enemyRender.Pose.ScaleY,
            false,
            enemyTex,
            settings,
            forceDashEmit);

        wasInDash = inDash;
        PeakMotionTrailGhosts = Math.Max(PeakMotionTrailGhosts, ActiveMotionTrailGhosts);
    }

    private void DrawMotionTrailsOn(CanvasItem target) {
        MotionTrailSettings settings = cinema.Profile.MotionTrail;
        if (!settings.Enabled || ReducedMotion || cinemaHud.Mode == "Exiting") {
            return;
        }

        if (target.Material is ShaderMaterial sm) {
            PixelMotionTrail2D.SyncGhostMaterial(sm, settings.SilhouetteTint);
        }

        Color playerColor = ActorThemeProfile(true).IsExplicit
            ? ActorThemeColor(true)
            : LitNodeFactory.ParseHex(settings.PlayerColor, new Color("4fd1ff"));
        Color enemyColor = ActorThemeProfile(false).IsExplicit
            ? ActorThemeColor(false)
            : LitNodeFactory.ParseHex(settings.EnemyColor, new Color("ff5a7a"));

        DrawActorMotionTrailOn(target, playerMotionTrail, playerTrailBuffer, playerRender, settings, playerColor);
        DrawActorMotionTrailOn(target, enemyMotionTrail, enemyTrailBuffer, enemyRender, settings, enemyColor);
        LocalTransformOn(target, Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawActorMotionTrailOn(
        CanvasItem target,
        DeterministicMotionTrail<TrailVisual> trail,
        List<MotionTrailGhost<TrailVisual>> buffer,
        ActorRender render,
        MotionTrailSettings settings,
        Color baseColor) {
        trail.EvaluateGhosts(settings, clock, buffer);
        if (buffer.Count == 0) {
            return;
        }

        foreach (MotionTrailGhost<TrailVisual> ghost in buffer) {
            // Pivot and height come from the sampled frame, never from the current one.
            Texture2D tex = ghost.Sample.Visual.Texture;
            if (!GodotObject.IsInstanceValid(tex)) {
                continue;
            }
            float height = ghost.Sample.Visual.Height;
            float px = ghost.Sample.Visual.PivotX;
            float py = ghost.Sample.Visual.PivotY;
            int texW = tex.GetWidth();
            int texH = tex.GetHeight();
            if (texW <= 0 || texH <= 0) {
                continue;
            }

            float ratio = height / texH;
            ArenaTransformOn(
                target,
                new Vector2(ghost.Sample.X, ghost.Sample.Y),
                ghost.Sample.Rotation,
                new Vector2(ghost.Sample.ScaleX, ghost.Sample.ScaleY));

            Color tint = new Color(baseColor.R, baseColor.G, baseColor.B, baseColor.A * ghost.Alpha);
            target.DrawTextureRect(tex, new Rect2(-texW * px * ratio, -height * py, texW * ratio, height), false, tint);
        }
    }
}
