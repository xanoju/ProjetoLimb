using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class DuelView
{
    public float ActiveRulerCenterX { get; private set; } = 720f;
    public int RulerShiftCount { get; private set; }
    public (float PlayerX, float EnemyX, float CenterX, float PlayerCombatStartX, float EnemyCombatStartX) CurrentRulerDashSnapshot =>
        (rulerPlayerX, rulerEnemyX, ActiveRulerCenterX, RulerSlotX(ActiveRulerCenterX, -1f), RulerSlotX(ActiveRulerCenterX, 1f));

    private float rulerStepW = 180f;
    private float rulerPlayerX = 0f, rulerEnemyX = 1440f;
    private float coinStartPlayerX, coinStartEnemyX;
    private float returnFromPlayerX, returnFromEnemyX, returnFromRulerX;
    private string rulerCoinKey = "";
    private bool rulerEnteredCombat, rulerReturnCaptured, rulerPushRecordedForCoin;

    private bool RulerChoreographyEnabled => CinemaEnabled && catalog?.Policy == "threadbound-v2" && videoClips.Count > 0;

    internal readonly record struct CoinRulerState(
        bool Valid,
        string Attacker,
        bool IsTie,
        int CurrentFrame,
        int FirstCollision,
        int LastCollision,
        int FrameCount,
        double LocalProgress,
        double PushProgress,
        bool InPrep,
        bool InCollisionWindow,
        bool DefenderShouldDefend,
        int PrepSlot,
        int EnemyTiePrepSlot,
        double HitStartFrac = 0.0);

    private float RulerSlotX(float centerX, float slot)
    {
        float minX = cinema.Profile.ArenaLeft + 80f;
        float maxX = cinema.Profile.ArenaRight - 80f;
        return Math.Clamp(centerX + slot * rulerStepW, minX, maxX);
    }

    private float RulerHomeX(bool player)
    {
        if (IsToolPreview && !Busy && cinema.Phase == "Normal")
            return player ? cinema.Profile.Ally.X : cinema.Profile.Enemy.X;
        return RulerSlotX(cinema.Profile.MeetingX, player ? -4f : 4f);
    }

    private void ResetRulerChoreography()
    {
        rulerStepW = ToolAverageSpriteWidth();
        ActiveRulerCenterX = CinemaEnabled ? cinema.Profile.MeetingX : 720f;
        rulerPlayerX = RulerHomeX(true);
        rulerEnemyX = RulerHomeX(false);
        coinStartPlayerX = rulerPlayerX;
        coinStartEnemyX = rulerEnemyX;
        rulerCoinKey = "";
        rulerEnteredCombat = false;
        rulerReturnCaptured = false;
        rulerPushRecordedForCoin = false;
        RulerShiftCount = 0;
    }

    private CoinRulerState AnalyzeClipWindow(string clipKey, double progress, string attacker, bool isTie)
    {
        if (editorVisuals?.TryGetValue(clipKey, out var anim) != true || anim is null || anim["frames"] is not JsonArray fs || fs.Count == 0 || !videoClips.ContainsKey(clipKey))
            return default;

        var plan = VideoPlan(clipKey);
        int frameCount = fs.Count;
        double clampedT = Math.Clamp(progress, 0.0, 1.0);
        int curFrame = plan.FrameAtFraction(clampedT);

        int firstYellow = CharacterAnimationProfile.FirstOffenseContactFrame(anim);
        int firstCol = firstYellow >= 0 ? Math.Clamp(firstYellow, 0, frameCount - 1) : Math.Clamp(plan.ImpactFrame, 0, frameCount - 1);

        var impacts = CharacterAnimationProfile.ImpactFrames(anim);
        int lastYellow = CharacterAnimationProfile.LastOffenseContactFrame(anim);
        int lastImp = impacts.Count > 0 ? impacts[^1] : firstCol;
        int lastCol = Math.Clamp(Math.Max(firstCol, Math.Max(lastYellow, lastImp)), 0, frameCount - 1);

        int prepSlot = CharacterAnimationProfile.IsPrepFrame(fs[curFrame]) ? CharacterAnimationProfile.PrepSlot(fs[curFrame]) : 0;

        bool inPrep;
        double pushProgress;
        double hitStartFrac;
        if (frameCount == 1)
        {
            inPrep = clampedT < 0.25;
            hitStartFrac = 0.25;
            const double pushStart = 0.72;
            pushProgress = clampedT <= pushStart ? 0.0 : Math.Clamp((clampedT - pushStart) / (1.0 - pushStart), 0.0, 1.0);
        }
        else
        {
            inPrep = curFrame < firstCol;
            double totalMs = Math.Max(1.0, fs.Sum(f => Math.Max(1.0, CharacterAnimationProfile.Number(f, "duration_ms", 120.0))));
            double acc = 0.0;
            double firstColStartFrac = 0.0;
            double lastStartFrac = 0.0, lastEndFrac = 1.0;
            for (int i = 0; i < frameCount; i++)
            {
                double d = Math.Max(1.0, CharacterAnimationProfile.Number(fs[i], "duration_ms", 120.0)) / totalMs;
                if (i == firstCol)
                    firstColStartFrac = acc;
                if (i == lastCol)
                {
                    lastStartFrac = acc;
                    lastEndFrac = acc + d;
                    break;
                }
                acc += d;
            }

            hitStartFrac = firstColStartFrac;
            double pushStart = lastCol < frameCount - 1
                ? lastEndFrac
                : lastStartFrac + (lastEndFrac - lastStartFrac) * 0.45;
            double pushEnd = Math.Min(1.0, Math.Max(pushStart + 0.12, lastEndFrac + (1.0 - lastEndFrac) * 0.65));
            pushProgress = curFrame < lastCol || clampedT <= pushStart
                ? 0.0
                : Math.Clamp((clampedT - pushStart) / Math.Max(0.01, pushEnd - pushStart), 0.0, 1.0);
        }

        bool inCollisionWindow = !inPrep && pushProgress < 0.65;
        bool defenderShouldDefend = !isTie && inCollisionWindow;
        return new CoinRulerState(true, attacker, isTie, curFrame, firstCol, lastCol, frameCount, clampedT, pushProgress, inPrep, inCollisionWindow, defenderShouldDefend, prepSlot, 0, hitStartFrac);
    }

    internal CoinRulerState CurrentCoinRulerState => EvaluateActiveCoinRulerState();

    internal float RulerSlotForActor(bool player)
    {
        float stepW = Math.Max(1f, RulerChoreographyEnabled ? rulerStepW : ToolAverageSpriteWidth());
        if (RulerChoreographyEnabled)
        {
            float x = player ? rulerPlayerX : rulerEnemyX;
            return (x - ActiveRulerCenterX) / stepW;
        }
        float center = CinemaEnabled ? cinema.Profile.MeetingX : 720f;
        float fallbackX = arenaPlacement is not null
            ? (player ? arenaPlacement.Player.X : arenaPlacement.Enemy.X)
            : (player ? cinema.Profile.Ally.X : cinema.Profile.Enemy.X);
        return (fallbackX - center) / stepW;
    }

    private CoinRulerState EvaluateActiveCoinRulerState()
    {
        if (!Busy || cinema.Phase == "Dash") return default;

        if (SharedExchange is { } ex && ex.Begin.Ruleset == "threadbound-v2")
        {
            bool playerRolled = ex.Rolls.Any(r => r.Actor == "player");
            bool enemyRolled = ex.Rolls.Any(r => r.Actor == "enemy");
            if (!playerRolled && !enemyRolled) return default;
            bool isTie = playerRolled && enemyRolled && string.IsNullOrEmpty(ex.Result.Actor);
            if (!isTie)
            {
                string atk = !string.IsNullOrEmpty(ex.Result.Actor) ? ex.Result.Actor : (playerRolled ? "player" : "enemy");
                var coin = ex.Action(atk).Coin;
                string atkKey = ResolveAttackClipKey(atk, coin.Skill, coin.OriginalIndex, coin.Heads, coin);
                double t = SampleClashClipProgress(coin, atkKey, ex.Contact);
                if (t < 0)
                    return new CoinRulerState(true, atk, false, 0, 0, 0, 1, 0, 0, true, false, false, 0, 0);
                return AnalyzeClipWindow(atkKey, t, atk, false);
            }

            var cP = ex.Action("player").Coin;
            var cE = ex.Action("enemy").Coin;
            string kP = ResolveAttackClipKey("player", cP.Skill, cP.OriginalIndex, cP.Heads, cP);
            string kE = ResolveAttackClipKey("enemy", cE.Skill, cE.OriginalIndex, cE.Heads, cE);
            double tP = SampleClashClipProgress(cP, kP, ex.Contact);
            double tE = SampleClashClipProgress(cE, kE, ex.Contact);
            var sP = tP >= 0 ? AnalyzeClipWindow(kP, tP, "player", true) : new CoinRulerState(true, "player", true, 0, 0, 0, 1, 0, 0, true, false, false, 0, 0);
            var sE = tE >= 0 ? AnalyzeClipWindow(kE, tE, "enemy", true) : new CoinRulerState(true, "enemy", true, 0, 0, 0, 1, 0, 0, true, false, false, 0, 0);
            if (!sP.Valid && !sE.Valid) return default;
            bool inPrep = (!sP.Valid || sP.InPrep) && (!sE.Valid || sE.InPrep);
            double push = Math.Max(sP.PushProgress, sE.PushProgress);
            bool inCol = !inPrep && push < 0.65;
            return new CoinRulerState(true, "player", true, sP.CurrentFrame, sP.FirstCollision, sP.LastCollision, Math.Max(1, sP.FrameCount), Math.Max(0, tP), push, inPrep, inCol, false, sP.PrepSlot, sE.PrepSlot);
        }

        if (activeStep is { Section: "Attack" or "Finisher" } step && !IsGuardStep(step) && step.Coin is { } atkCoin)
        {
            string atk = step.Actor;
            string atkKey = ResolveAttackClipKey(atk, step.Skill, atkCoin.OriginalIndex, atkCoin.Heads, atkCoin);
            double t = activeRig?.NormalizedPosition ?? 0.0;
            if (activeRig?.Definition is { } def && def.Sections.TryGetValue(step.Section, out var section))
            {
                double impactTime = section.Markers.GetValueOrDefault("impact", section.Markers.GetValueOrDefault("contact", section.End));
                double denom = Math.Max(0.001, section.End - section.Start);
                t = VideoContactProgress(atkKey, t, (impactTime - section.Start) / denom);
            }
            return AnalyzeClipWindow(atkKey, t, atk, false);
        }

        if (activeStep is { Clip: "@passive" } pStep)
        {
            string pKey = $"{pStep.Actor}/passive/{pStep.Skill}";
            if (!videoClips.ContainsKey(pKey) && pStep.IsClashReaction && videoClips.ContainsKey(pStep.Actor + "_attack1"))
                pKey = pStep.Actor + "_attack1";
            double pLen = videoClips.ContainsKey(pKey) ? Math.Max(0.05, VideoPlan(pKey).Length) : Math.Max(0.05, pStep.BeatDuration);
            double t = Math.Clamp((activeRig?.PlaybackPosition ?? 0.0) / pLen, 0.0, 1.0);
            return AnalyzeClipWindow(pKey, t, pStep.Actor, false);
        }

        return default;
    }

    private string ResolveAttackClipKey(string actor, string skill, int coinIndex, bool heads, CoinAnimationSelection coin)
    {
        string bound = DuelVisualLibrary.CoinKey(actor, skill, coinIndex, heads);
        if (videoClips.ContainsKey(bound)) return bound;
        string fallback = VisualCoinKey(coin);
        return videoClips.ContainsKey(fallback) ? fallback : actor + "_attack1";
    }

    private double SampleClashClipProgress(CoinAnimationSelection coin, string clipKey, double exchangeContact)
    {
        if (SharedExchange is not { } ex) return 0.0;
        var section = animationData.Clip(coin.Clip).Sections["Clash"];
        double length = Math.Max(0.01, section.End - section.Start);
        double contact = section.Markers["contact"] - section.Start;
        double entry = Math.Max(0.0, exchangeContact - contact);
        if (SharedTime < entry) return -1.0;
        return VideoContactProgress(clipKey, Math.Clamp((SharedTime - entry) / length, 0.0, 1.0), contact / length);
    }

    private float DashFrontExtent(bool player)
    {
        string actor = player ? "player" : "enemy";
        string key = videoClips.ContainsKey(actor + "_dash") ? actor + "_dash" : actor + "_idle";
        float fallback = Math.Max(24f, rulerStepW * 0.5f);
        if (!videoClips.TryGetValue(key, out var frames) || frames.Length == 0)
            return fallback;

        int frameIndex = frames.Length - 1;
        var tex = frames[frameIndex];
        if (!videoGeometry.TryGetValue(tex, out var g))
            return fallback;

        float spawnScale = CinemaEnabled ? (player ? cinema.Profile.Ally.Scale : cinema.Profile.Enemy.Scale) : 1f;
        float texW = g.Height * MathF.Abs(g.ScaleX) * spawnScale * tex.GetWidth() / Math.Max(1f, tex.GetHeight());
        float extent = fallback;
        if (editorVisuals?.TryGetValue(key, out var anim) == true
            && anim["frames"] is JsonArray fs
            && fs.Count > 0
            && fs[Math.Clamp(frameIndex, 0, fs.Count - 1)]?["sprite"]?.ToString() is { Length: > 0 } sp)
        {
            try
            {
                var meta = SpriteSourceMetadata.Read(sp);
                var used = meta.Used.HasArea() ? meta.Used : new Rect2I(0, 0, Math.Max(1, meta.Width), Math.Max(1, meta.Height));
                var solid = meta.SolidUsed.HasArea() ? meta.SolidUsed : used;
                if (player)
                {
                    float solidRightNorm = Math.Clamp((solid.End.X - used.Position.X) / Math.Max(1f, (float)used.Size.X), 0f, 1f);
                    extent = (solidRightNorm - g.PivotX) * texW;
                }
                else
                {
                    float solidLeftNorm = Math.Clamp((used.End.X - solid.End.X) / Math.Max(1f, (float)used.Size.X), 0f, 1f);
                    extent = (g.PivotX - solidLeftNorm) * texW;
                }
            }
            catch (Exception ex) { GD.PushWarning($"DashFrontExtent fallback ({key}): {ex.Message}"); }
        }
        else
        {
            extent = (player ? (1f - g.PivotX) : g.PivotX) * texW;
        }
        return Math.Clamp(extent, 24f, Math.Max(64f, rulerStepW * 2.2f));
    }

    private float ComputeSharedDashPrepEnd()
    {
        double maxExplicitPrep = 0.0;
        bool hasExplicitPrep = false;
        foreach (string key in new[] { "player_dash", "enemy_dash" })
        {
            if (editorVisuals?.TryGetValue(key, out var dashAnim) == true
                && dashAnim["frames"] is JsonArray fs
                && fs.Count > 0
                && CharacterAnimationProfile.IsPrepFrame(fs[0]))
            {
                hasExplicitPrep = true;
                maxExplicitPrep = Math.Max(maxExplicitPrep, CharacterAnimationProfile.DashPrepEndFraction(dashAnim));
            }
        }
        // Without authored prep frames a short procedural wind-up (pull-back + crouch) owns the first 14%.
        return hasExplicitPrep ? Math.Clamp((float)maxExplicitPrep, 0.08f, 0.16f) : ProceduralWindupEnabled ? 0.14f : 0.08f;
    }

    private bool ProceduralWindupEnabled => !ReducedMotion;

    /// <summary>World-unit pull-back used as Startup when the dash clip has no authored prep frame.</summary>
    private float ProceduralWindupDistance => Math.Clamp(rulerStepW * 0.22f, 14f, 36f);

    private bool HasAuthoredDashPrep(string actor) =>
        editorVisuals?.TryGetValue(actor + "_dash", out var a) == true
        && a["frames"] is JsonArray fs && fs.Count > 0 && CharacterAnimationProfile.IsPrepFrame(fs[0]);

    private float ComputeDashCollideProgress() => 0.95f;

    private float ComputeDashActorX(bool player, float progress)
    {
        string actor = player ? "player" : "enemy";
        float homeSlot = player ? -4f : 4f;
        float startX = IsToolPreview
            ? (player ? cinema.Profile.Ally.X : cinema.Profile.Enemy.X)
            : RulerSlotX(ActiveRulerCenterX, homeSlot);

        float prepEnd = ComputeSharedDashPrepEnd();
        int dashFrame = 0;
        int prepSlot = 0;
        if (editorVisuals?.TryGetValue(actor + "_dash", out var dashAnim) == true)
        {
            if (videoClips.ContainsKey(actor + "_dash"))
                dashFrame = VideoPlan(actor + "_dash").FrameAtFraction(progress);
            if (dashAnim["frames"] is JsonArray dfs && dfs.Count > 0)
            {
                var fr = dfs[Math.Clamp(dashFrame, 0, dfs.Count - 1)];
                if (CharacterAnimationProfile.IsPrepFrame(fr))
                    prepSlot = CharacterAnimationProfile.PrepSlot(fr);
            }
        }

        bool proceduralWindup = ProceduralWindupEnabled && !HasAuthoredDashPrep(actor);
        float windupX = startX + (player ? -1f : 1f) * ProceduralWindupDistance;
        float prepX = prepSlot != 0 ? RulerSlotX(ActiveRulerCenterX, player ? homeSlot + prepSlot : homeSlot - prepSlot)
            : proceduralWindup ? windupX : startX;
        const float DashContactGapPx = 12f; // ~6 px each side of +0 (a few millimeters before sprites touch)
        float frontExtent = DashFrontExtent(player);
        float rawCollideX = player
            ? ActiveRulerCenterX - (frontExtent + DashContactGapPx * 0.5f)
            : ActiveRulerCenterX + (frontExtent + DashContactGapPx * 0.5f);
        float minArenaX = cinema.Profile.ArenaLeft + 80f;
        float maxArenaX = cinema.Profile.ArenaRight - 80f;
        float collideX = player
            ? Math.Clamp(rawCollideX, Math.Min(startX, ActiveRulerCenterX - 24f), ActiveRulerCenterX - 24f)
            : Math.Clamp(rawCollideX, ActiveRulerCenterX + 24f, Math.Max(startX, ActiveRulerCenterX + 24f));
        collideX = Math.Clamp(collideX, minArenaX, maxArenaX);
        float collideAt = ComputeDashCollideProgress();

        if (progress < prepEnd)
        {
            float uPrep = Math.Clamp(progress / Math.Max(0.01f, prepEnd), 0f, 1f);
            if (prepSlot == 0 && proceduralWindup)
                return Mathf.Lerp(startX, windupX, 1f - (1f - uPrep) * (1f - uPrep)); // ease-out pull-back
            if (prepSlot == 0) return startX;
            return Mathf.Lerp(startX, prepX, uPrep * uPrep * (3f - 2f * uPrep));
        }
        if (progress < collideAt)
        {
            float u = Math.Clamp((progress - prepEnd) / Math.Max(0.01f, collideAt - prepEnd), 0f, 1f);
            float dry = u * u;
            return Mathf.Lerp(prepX, collideX, dry);
        }
        return collideX;
    }

    private void UpdateRulerPositions()
    {
        if (!RulerChoreographyEnabled) return;
        rulerStepW = ToolAverageSpriteWidth();

        // Busy also spans the HUD transition. Stay at home until the dash actually starts.
        if (cinema.Phase == "Normal" && (!Busy || CinemaHudEnabled && cinemaHud.Mode is "Entering" or "Exiting"))
        {
            ActiveRulerCenterX = cinema.Profile.MeetingX;
            rulerPlayerX = RulerHomeX(true);
            rulerEnemyX = RulerHomeX(false);
            rulerEnteredCombat = false;
            rulerReturnCaptured = false;
            rulerCoinKey = "";
            return;
        }

        if (cinema.Phase == "Dash")
        {
            ActiveRulerCenterX = cinema.Profile.MeetingX;
            rulerEnteredCombat = false;
            rulerReturnCaptured = false;
            rulerCoinKey = "";
            float p = Math.Clamp(cinema.DashProgress, 0f, 1f);
            rulerPlayerX = ComputeDashActorX(true, p);
            rulerEnemyX = ComputeDashActorX(false, p);
            return;
        }

        if (cinema.Phase == "Return")
        {
            if (!rulerReturnCaptured)
            {
                rulerReturnCaptured = true;
                returnFromPlayerX = rulerPlayerX;
                returnFromEnemyX = rulerEnemyX;
                returnFromRulerX = ActiveRulerCenterX;
            }
            float u = cinema.ReturnProgress;
            float ease = u * u * (3f - 2f * u);
            ActiveRulerCenterX = Mathf.Lerp(returnFromRulerX, cinema.Profile.MeetingX, ease);
            rulerPlayerX = Mathf.Lerp(returnFromPlayerX, RulerSlotX(cinema.Profile.MeetingX, -4f), ease);
            rulerEnemyX = Mathf.Lerp(returnFromEnemyX, RulerSlotX(cinema.Profile.MeetingX, 4f), ease);
            return;
        }

        rulerReturnCaptured = false;
        if (!rulerEnteredCombat)
        {
            rulerEnteredCombat = true;
            ActiveRulerCenterX = cinema.Profile.MeetingX;
            rulerPlayerX = RulerSlotX(ActiveRulerCenterX, -1f);
            rulerEnemyX = RulerSlotX(ActiveRulerCenterX, 1f);
            coinStartPlayerX = rulerPlayerX;
            coinStartEnemyX = rulerEnemyX;
        }

        string key = SharedExchange is { } ex ? "clash/" + ex.Id
            : activeStep is { Section: "Attack" or "Finisher", Coin: { } c } ? "atk/" + c.CoinId
            : activeStep is { Clip: "@passive" } ps ? (!string.IsNullOrEmpty(ps.ActionKey) ? ps.ActionKey : $"passive/{ps.Actor}/{ps.Skill}")
            : "";

        if (key.Length > 0 && key != rulerCoinKey)
        {
            if (rulerCoinKey.Length > 0)
            {
                float newCenter = Math.Clamp((rulerPlayerX + rulerEnemyX) * 0.5f, cinema.Profile.ArenaLeft + 150f, cinema.Profile.ArenaRight - 150f);
                if (MathF.Abs(newCenter - ActiveRulerCenterX) > 1f) RulerShiftCount++;
                ActiveRulerCenterX = newCenter;
            }
            rulerCoinKey = key;
            rulerPushRecordedForCoin = false;
            coinStartPlayerX = rulerPlayerX;
            coinStartEnemyX = rulerEnemyX;
        }

        var st = EvaluateActiveCoinRulerState();
        if (!st.Valid) return;

        float center = ActiveRulerCenterX;
        static float SmoothDouble(double u) { float x = Math.Clamp((float)u, 0f, 1f); return x * x * (3f - 2f * x); }

        if (st.IsTie)
        {
            float pPrep = RulerSlotX(center, -1f + st.PrepSlot);
            float ePrep = RulerSlotX(center, 1f - st.EnemyTiePrepSlot);
            float pHit = RulerSlotX(center, -0.45f);
            float eHit = RulerSlotX(center, 0.45f);
            float pEnd = RulerSlotX(center, -1f);
            float eEnd = RulerSlotX(center, 1f);
            rulerPlayerX = st.InPrep ? pPrep : st.PushProgress <= 0 ? pHit : Mathf.Lerp(pHit, pEnd, SmoothDouble(st.PushProgress));
            rulerEnemyX = st.InPrep ? ePrep : st.PushProgress <= 0 ? eHit : Mathf.Lerp(eHit, eEnd, SmoothDouble(st.PushProgress));
            return;
        }

        if (st.Attacker == "player")
        {
            if (st.InPrep)
            {
                rulerPlayerX = st.PrepSlot == 0 ? coinStartPlayerX : RulerSlotX(center, -1f + st.PrepSlot);
                rulerEnemyX = coinStartEnemyX;
            }
            else
            {
                rulerPlayerX = RulerSlotX(center, 0f);
                float enemyRest = MathF.Max(coinStartEnemyX, RulerSlotX(center, 1f));
                float enemyPushed = RulerSlotX(center, 2f);
                rulerEnemyX = Mathf.Lerp(enemyRest, enemyPushed, SmoothDouble(st.PushProgress));
                if (st.PushProgress > 0.05 && !rulerPushRecordedForCoin)
                {
                    rulerPushRecordedForCoin = true;
                    clashDirector?.RecordRulerPushback(MathF.Abs(enemyPushed - enemyRest));
                }
            }
            return;
        }

        // Enemy attacker (100% mirrored)
        if (st.InPrep)
        {
            rulerEnemyX = st.PrepSlot == 0 ? coinStartEnemyX : RulerSlotX(center, 1f - st.PrepSlot);
            rulerPlayerX = coinStartPlayerX;
        }
        else
        {
            rulerEnemyX = RulerSlotX(center, 0f);
            float playerRest = MathF.Min(coinStartPlayerX, RulerSlotX(center, -1f));
            float playerPushed = RulerSlotX(center, -2f);
            rulerPlayerX = Mathf.Lerp(playerRest, playerPushed, SmoothDouble(st.PushProgress));
            if (st.PushProgress > 0.05 && !rulerPushRecordedForCoin)
            {
                rulerPushRecordedForCoin = true;
                clashDirector?.RecordRulerPushback(MathF.Abs(playerPushed - playerRest));
            }
        }
    }

    private bool RulerDefenderShouldDefend(string actor)
    {
        if (!RulerChoreographyEnabled) return true;
        var st = EvaluateActiveCoinRulerState();
        if (!st.Valid) return false;
        return st.DefenderShouldDefend && st.Attacker != actor;
    }

    private (string Clip, double Fraction) ResolveDefenseSample(string actor, string skill, int coinIndex)
    {
        string defClip = ResolveDefenseClip(actor, skill, coinIndex);
        if (editorVisuals?.TryGetValue(defClip, out var defAnim) == true && videoClips.ContainsKey(defClip))
        {
            int redIdx = CharacterAnimationProfile.FirstReceiverContactFrame(defAnim);
            if (redIdx >= 0 && defAnim["frames"] is JsonArray dfs && dfs.Count > 0)
            {
                int clamped = Math.Clamp(redIdx, 0, dfs.Count - 1);
                return (defClip, VideoPlan(defClip).FrameFraction(clamped));
            }
        }
        return (defClip, 0.0);
    }

    private (string Clip, double Fraction) ResolveHitSample(string actor, CoinRulerState st)
    {
        string hitClip = actor + "_hit";
        double hitProgress = Math.Clamp((st.LocalProgress - st.HitStartFrac) / Math.Max(0.01, 1.0 - st.HitStartFrac), 0.0, 1.0);
        return (hitClip, hitProgress);
    }
}
