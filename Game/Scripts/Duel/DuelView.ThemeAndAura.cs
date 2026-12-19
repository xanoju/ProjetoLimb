using Godot;
using Threadbound.Cinematics;
using Threadbound.Lighting;
using Threadbound.Presentation;

public partial class DuelView
{
    private ColorRect? playerAuraBack, playerAuraFront, enemyAuraBack, enemyAuraFront;
    private ShaderMaterial? playerAuraBackMat, playerAuraFrontMat, enemyAuraBackMat, enemyAuraFrontMat;
    private bool spiralAurasSuspended;

    private CharacterThemeColor ActorThemeProfile(bool player)
    {
        string key = player ? "player" : "enemy";
        if (cinematicActors.TryGetValue(key, out var prof))
            return prof.ThemeColor;
        return CharacterThemeColor.Read(player ? editorCharacter : enemyCharacter, key);
    }

    private Color ActorThemeColor(bool player)
    {
        var profile = ActorThemeProfile(player);
        return LitNodeFactory.ParseHex(profile.Hex, player ? new Color("22b8ff") : new Color("ff2e43"));
    }

    private void SyncActorThemeColorsToDirector()
    {
        if (clashDirector is null) return;
        var pProf = ActorThemeProfile(true);
        var eProf = ActorThemeProfile(false);
        Color? pColor = pProf.IsExplicit ? ActorThemeColor(true) : null;
        Color? eColor = eProf.IsExplicit ? ActorThemeColor(false) : null;
        clashDirector.SetActorThemeColors(pColor, eColor);
    }

    private void EnsureSpiralAuraNodes()
    {
        if (IsToolPreview || playerAuraBack is not null) return;

        ColorRect MakePass(string name, int zIndex, int layerPass, out ShaderMaterial mat)
        {
            mat = RisingSpiralAuraRenderer.CreateMaterial(new Color("22b8ff"), layerPass);
            var rect = new ColorRect
            {
                Name = name,
                Color = Colors.White,
                Material = mat,
                ZIndex = zIndex,
                MouseFilter = MouseFilterEnum.Ignore,
                Visible = false
            };
            AddChild(rect);
            return rect;
        }

        playerAuraBack = MakePass("PlayerSpiralAuraBack", -4, 0, out playerAuraBackMat);
        playerAuraFront = MakePass("PlayerSpiralAuraFront", 1, 1, out playerAuraFrontMat);
        enemyAuraBack = MakePass("EnemySpiralAuraBack", -4, 0, out enemyAuraBackMat);
        enemyAuraFront = MakePass("EnemySpiralAuraFront", 1, 1, out enemyAuraFrontMat);
    }

    private void SetSpiralAurasSuspended(bool suspended)
    {
        spiralAurasSuspended = suspended;
        if (!suspended) return;
        if (playerAuraBack is not null) playerAuraBack.Visible = false;
        if (playerAuraFront is not null) playerAuraFront.Visible = false;
        if (enemyAuraBack is not null) enemyAuraBack.Visible = false;
        if (enemyAuraFront is not null) enemyAuraFront.Visible = false;
    }

    private void UpdateSpiralAuras()
    {
        if (IsToolPreview || spiralAurasSuspended || displayed is null || arenaPlacement is null)
        {
            SetSpiralAurasSuspended(spiralAurasSuspended);
            if (!spiralAurasSuspended)
            {
                if (playerAuraBack is not null) playerAuraBack.Visible = false;
                if (playerAuraFront is not null) playerAuraFront.Visible = false;
                if (enemyAuraBack is not null) enemyAuraBack.Visible = false;
                if (enemyAuraFront is not null) enemyAuraFront.Visible = false;
            }
            return;
        }

        EnsureSpiralAuraNodes();
        float worldToScreen = ArenaZoom * ArenaPixelsPerUnit;

        void UpdateActor(
            bool player,
            ColorRect? backNode,
            ColorRect? frontNode,
            ShaderMaterial? backMat,
            ShaderMaterial? frontMat)
        {
            if (backNode is null || frontNode is null || backMat is null || frontMat is null) return;

            var profile = ActorThemeProfile(player);
            var state = player ? displayed.Player : displayed.Enemy;
            bool ended = cinemaHud.Mode == "Ended";
            if (!VictoryVisible || (player ? "player" : "enemy") != auraOwner || !profile.AuraEnabled || state.Hp <= 0 || ended)
            {
                backNode.Visible = frontNode.Visible = false;
                return;
            }

            var place = player ? arenaPlacement.Player : arenaPlacement.Enemy;
            var foot = ResolveFighterFootAnchor(player);
            Vector2 footScreen = ArenaPoint(new Vector2(foot.CenterX, foot.SoleY));

            float boundsWorldW = Math.Max(140f, place.Bounds.Right - place.Bounds.Left);
            float boundsWorldH = Math.Max(220f, place.Bounds.Bottom - place.Bounds.Top);
            float quadW = Math.Clamp(Math.Max(foot.FootSpanW * 2.15f, boundsWorldW * 1.05f) * worldToScreen, 195f, 440f);
            float quadH = Math.Clamp(boundsWorldH * 1.18f * worldToScreen, 250f, 540f);

            const float ringY = 0.86f;
            var rectPos = new Vector2(footScreen.X - quadW * 0.5f, footScreen.Y - quadH * ringY);
            var rectSize = new Vector2(quadW, quadH);

            float rise = VictoryRise;
            float envelope = Mathf.SmoothStep(0, .055f, cutInAge) * VictoryOpacity;
            float intensity = 1.45f * profile.AuraIntensity * (ReducedMotion ? .4f : 1f);
            float speed = ReducedMotion ? .35f : 1.85f;
            float alphaMul = CharacterTransitionAlpha(player) * envelope;
            Color themeCol = ActorThemeColor(player).Lerp(Colors.White, .18f);
            float timeSec = victoryAuraTime;
            if (!ReducedMotion) rectPos.Y -= quadH * .48f * rise;

            backNode.Position = frontNode.Position = rectPos;
            backNode.Size = frontNode.Size = rectSize;
            backNode.Visible = frontNode.Visible = alphaMul > 0.02f;

            RisingSpiralAuraRenderer.SyncMaterial(backMat, themeCol, timeSec, intensity, speed, alphaMul, layerPass: 0, ringY: ringY);
            // Keep the fighter's face readable when the front ribbon crosses it.
            float frontOpacity = alphaMul * Mathf.Lerp(.62f, 1f, rise);
            RisingSpiralAuraRenderer.SyncMaterial(frontMat, themeCol, timeSec, intensity, speed, frontOpacity, layerPass: 1, ringY: ringY);
        }

        UpdateActor(true, playerAuraBack, playerAuraFront, playerAuraBackMat, playerAuraFrontMat);
        UpdateActor(false, enemyAuraBack, enemyAuraFront, enemyAuraBackMat, enemyAuraFrontMat);
    }
}
