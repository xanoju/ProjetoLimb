using System;
using System.Collections.Generic;
using Godot;
using Threadbound.Cinematics;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class DuelView {
    private readonly DeterministicMotionTrail<Texture2D> playerMotionTrail = new();
    private readonly DeterministicMotionTrail<Texture2D> enemyMotionTrail = new();
    private readonly List<MotionTrailGhost<Texture2D>> playerTrailBuffer = new(16);
    private readonly List<MotionTrailGhost<Texture2D>> enemyTrailBuffer = new(16);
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

        Texture2D? playerTex = phaseAllowed && displayed.Player.Hp > 0 && CharacterTransitionAlpha(true) > 0.05f
            ? playerRender.Texture
            : null;
        Texture2D? enemyTex = phaseAllowed && displayed.Enemy.Hp > 0 && CharacterTransitionAlpha(false) > 0.05f
            ? enemyRender.Texture
            : null;

        // Evaluated every tick (not short-circuited) so the teleport guard always sees the previous position.
        bool playerStrikeTrail = WinnerStrikeForcesTrail(true) && !IsClashHitstop;
        bool enemyStrikeTrail = WinnerStrikeForcesTrail(false) && !IsClashHitstop;

        playerMotionTrail.Step(
            scaledDt,
            clock,
            arenaPlacement.Player.X,
            arenaPlacement.Player.Y,
            playerRender.Angle,
            playerRender.Pose.ScaleX * CombatFeelScale(true).X,
            playerRender.Pose.ScaleY * CombatFeelScale(true).Y,
            false,
            playerTex,
            settings,
            forceDashEmit || playerStrikeTrail);

        enemyMotionTrail.Step(
            scaledDt,
            clock,
            arenaPlacement.Enemy.X,
            arenaPlacement.Enemy.Y,
            enemyRender.Angle,
            enemyRender.Pose.ScaleX * CombatFeelScale(false).X,
            enemyRender.Pose.ScaleY * CombatFeelScale(false).Y,
            false,
            enemyTex,
            settings,
            forceDashEmit || enemyStrikeTrail);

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
        DeterministicMotionTrail<Texture2D> trail,
        List<MotionTrailGhost<Texture2D>> buffer,
        ActorRender render,
        MotionTrailSettings settings,
        Color baseColor) {
        trail.EvaluateGhosts(settings, clock, buffer);
        if (buffer.Count == 0) {
            return;
        }

        float height = render.Definition.Height;
        float px = render.Definition.PivotX;
        float py = render.Definition.PivotY;

        foreach (MotionTrailGhost<Texture2D> ghost in buffer) {
            Texture2D tex = ghost.Sample.Visual;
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
