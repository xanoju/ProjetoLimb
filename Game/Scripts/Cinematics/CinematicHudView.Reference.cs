using Godot;

internal sealed class ReferenceSocketSnapVfx
{
    internal int SlotIndex { get; init; }
    internal float Age { get; set; }
    internal float Duration { get; init; } = 0.56f;
    internal Vector2 FromDesignPos { get; init; }
    internal int Seed { get; init; }
    internal bool IsRemoval { get; init; }
    internal IAPunkHandCard? FlyingCard { get; init; }
}

internal sealed class ReferenceDragState
{
    internal bool Active { get; set; }
    internal string Payload { get; set; } = "";
    internal IAPunkHandCard? Card { get; set; }
    internal Vector2 OriginDesignPos { get; set; }
    internal Vector2 CursorDesignPos { get; set; }
    internal float TiltRad { get; set; }
    internal int HoveredSlotIndex { get; set; } = -1;
    /// <summary>Real-time seconds when the card was picked up (drives the smooth lift).</summary>
    internal double StartedAt { get; set; }
}

/// <summary>Card released outside a valid socket: flies back to its hand slot with an elastic ease-out.</summary>
internal sealed class ReferenceReturnFlight
{
    internal const double Seconds = .34;
    internal IAPunkHandCard Card { get; init; } = null!;
    internal Vector2 From { get; init; }
    internal Vector2 To { get; init; }
    internal float StartTilt { get; init; }
    internal double StartedAt { get; init; }
    internal float Progress(double now) => (float)Math.Clamp((now - StartedAt) / Seconds, 0, 1);
}

public partial class CinematicHudView
{
    internal bool ReferenceSkin { get; set; }
    internal IAPunkHandCard[] ReferenceHand { get; set; } = [];
    internal IAPunkHandCard[] ReferenceEnemyHand { get; set; } = [];
    internal IAPunkHandCard?[] ReferenceSlots { get; set; } = new IAPunkHandCard?[4];
    internal int ReferenceActionLimit { get; set; } = 1;
    internal readonly (bool Selected, float Press, float Pulse)[] ReferenceCardMotion = new (bool, float, float)[6];
    internal float[] ReferenceHoverAmounts { get; set; } = new float[6];
    internal int ReferenceHoveredSlotIndex { get; set; } = -1;
    internal float[] ReferenceSlotSnapProgress { get; set; } = new float[4];
    internal List<ReferenceSocketSnapVfx> ReferenceSnapEffects { get; } = [];
    internal ReferenceDragState ReferenceDrag { get; } = new();
    internal ReferenceReturnFlight? ReferenceReturn { get; set; }
    internal static double UiNow => Time.GetTicksUsec() / 1_000_000.0;
    internal bool ReferenceReturnActive => ReferenceReturn is { } rf && rf.Progress(UiNow) < 1f;
    internal CinemaPassiveData[] ReferencePassives { get; set; } = [];
    internal int ReferenceHoveredPassiveIndex { get; set; } = -1;
    internal bool ReferenceReducedMotion { get; set; }
    internal float DealAge { get; set; } = 1;
    internal Rect2 ReferencePassiveRect(int index)
    {
        var owner = ReferencePassives[index].Actor;
        int row = 0;
        for (int i = 0; i < index; i++)
            if (ReferencePassives[i].Actor == owner) row++;
        if (StrikePrompt.Length > 0)
        {
            // Keep even the last reactions above the pre-damage cut-in.
            float inset = 32 + (row / 4) * 98;
            return new Rect2(owner == "player" ? inset : 1580 - inset, 226 + 86 * (row % 4), 92, 80);
        }
        return IAPunkHudSpace.PassiveSlot(row, owner == "player");
    }
    internal int ReferenceExchange { get; set; }
    internal string ReferenceResult { get; set; } = "";
    internal bool CoinTie { get; set; }
    internal bool StrikePlayer { get; set; }
    internal string StrikePrompt { get; set; } = "";
    internal string StrikeSubPrompt { get; set; } = "ESPAÇO  ·  CONTINUAR";
    internal bool StrikeHighlightCoin { get; set; } = true;
    internal string ReferenceNotice { get; set; } = "";
    internal float ReferenceCombatBlend => ReferenceSkin
        ? (Director.Mode == "Planning" ? 0f : Director.Blend)
        : 0f;
    internal IAPunkHudLayout ReferenceLayout => ReferenceLayoutFor(Size);
    internal IAPunkHudLayout ReferenceLayoutFor(Vector2 size) =>
        IAPunkHudSpace.ComputeLayout(size, ReferenceCombatBlend, Mosaic, Director, Settings, ReferenceReducedMotion);
    internal Rect2 CoinArea => ReferenceSkin ? ReferenceLayout.TopSpace.Console : CombatRect;

    private void DrawReference(CinemaHudData data)
    {
        var layout = ReferenceLayout;
        var space = layout.BaseSpace;
        var topSpace = layout.TopSpace;
        var traySpace = layout.TraySpace;
        var enemySpace = layout.EnemyTopSpace;
        if (space.Scale <= 0) return;

        bool planning = Director.Mode == "Planning";
        // Move the plate, both latches and the cards as one assembly. Keep the
        // damage counter, letterbox and camera on their independent tracks.
        float retreatTop = data.PanelRetreat;
        if (retreatTop == 0 && Director.Clash > 1 && !ReferenceReducedMotion)
            retreatTop = 1 - Mathf.SmoothStep(0, .14f, Director.CardAge);
        if (retreatTop > 0 && !ReferenceReducedMotion)
        {
            float travel = topSpace.Origin.Y / topSpace.Scale + IAPunkHudSpace.ClashConsoleRect.End.Y + 35;
            topSpace = topSpace.Offset(0, -travel * retreatTop);
        }
        var socketSpace = layout.SocketSpace;
        float retract = layout.Retract;

        PlayerVitalsRect = traySpace.Rect(IAPunkHudSpace.PlayerVitalsRect);
        PlayerPortraitRect = traySpace.Rect(IAPunkHudSpace.PlayerPortraitRect);
        EnemyVitalsRect = enemySpace.Rect(IAPunkHudSpace.EnemyVitalsRect);
        EnemyPortraitRect = enemySpace.Rect(IAPunkHudSpace.EnemyPortraitRect);
        ClashPanelRect = topSpace.Rect(IAPunkHudSpace.ClashConsoleRect);
        PlayerClashCardRect = topSpace.Rect(IAPunkHudSpace.ClashPlayerCardRect);
        EnemyClashCardRect = topSpace.Rect(IAPunkHudSpace.ClashEnemyCardRect);

        // Planning layout: bottom-left Player dock ([Portrait][Hand-drawn Player Sprite][Cartas][Controls]) + top-right Rival dock ([Cartas][Hand-drawn Rival Sprite][Portrait]).
        if (layout.TrayAlpha > 0.01f)
        {
            // Top-left round indicator badge
            IAPunkBattleArt.At(this, enemySpace);
            IAPunkBattleArt.RoundBadge(this, IAPunkHudSpace.RoundBadgeRect, data.Round,
                planning || Director.Mode == "Exiting" ? "PLANEJAMENTO" : "EM COMBATE", 1f);

            if (Settings.ShowPassivesPlanning && StrikePrompt.Length == 0)
            {
                float sideExit = Mathf.SmoothStep(.03f, .39f, retract);
                float sideTravel = ReferenceReducedMotion ? 0 : sideExit * 185;
                var allyRack = space.Offset(-sideTravel, 0);
                var rivalRack = space.Offset(sideTravel, 0);
                IAPunkBattleArt.At(this, allyRack);
                int allyCount = ReferencePassives.Count(p => p.Actor == "player");
                IAPunkBattleArt.PassiveRack(this, true, data.PlayerName, allyCount, 1 - sideExit);
                IAPunkBattleArt.At(this, rivalRack);
                IAPunkBattleArt.PassiveRack(this, false, data.EnemyName, ReferencePassives.Length - allyCount, 1 - sideExit);
                for (int i = 0; i < ReferencePassives.Length; i++)
                {
                    var p = ReferencePassives[i];
                    IAPunkBattleArt.At(this, p.Actor == "player" ? allyRack : rivalRack);
                    IAPunkBattleArt.PassiveSquareSlot(this, ReferencePassiveRect(i), p.Actor == "player" ? 1 : 0,
                        p, ReferenceHoveredPassiveIndex == i, 1 - sideExit);
                }
            }

            // Bottom-left Player dock: [Portrait FAR LEFT] [Hand-drawn Player Sprite] [Square Action Sockets] [Cards] [RightTray Controls]
            IAPunkBattleArt.At(this, traySpace);
            IAPunkBattleArt.IndustrialTray(this);
            IAPunkBattleArt.FighterDock(this, traySpace, true, data);

            int actionLimit = Math.Clamp(ReferenceActionLimit, 1, 4);
            bool dragActive = ReferenceDrag.Active;
            int filledCount = 0;
            for (int s = 0; s < actionLimit && s < ReferenceSlots.Length; s++)
                if (ReferenceSlots[s] is not null) filledCount++;
            IAPunkBattleArt.DrawSocketChamberChassis(this, socketSpace, actionLimit, filledCount, dragActive, Director.Time, 1f);

            for (int s = 0; s < actionLimit; s++)
            {
                var sockRect = IAPunkHudSpace.ActionSocketRect(s, actionLimit);
                var slotted = s < ReferenceSlots.Length ? ReferenceSlots[s] : null;
                bool isHovered = ReferenceHoveredSlotIndex == s;
                bool isDropTarget = dragActive && ReferenceDrag.HoveredSlotIndex == s;
                float snapT = s < ReferenceSlotSnapProgress.Length ? ReferenceSlotSnapProgress[s] : 0f;
                IAPunkBattleArt.ActionSocketSquare(
                    this, socketSpace, sockRect, s, slotted,
                    isHovered, dragActive, isDropTarget, snapT, Director.Time, 1f);
            }

            int pCount = ReferenceHand.Length;
            IAPunkBattleArt.At(this, traySpace);
            IAPunkBattleArt.CardCarriage(this, pCount, DealAge);
            int hoveredHandIndex = -1;
            float maxHover = 0.02f;
            for (int i = 0; i < ReferenceHand.Length && i < ReferenceHoverAmounts.Length; i++)
            {
                if (ReferenceHoverAmounts[i] > maxHover)
                {
                    maxHover = ReferenceHoverAmounts[i];
                    hoveredHandIndex = i;
                }
            }

            void DrawPlayerHandCard(int i)
            {
                var card = ReferenceHand[i];
                Rect2 slotRect = IAPunkHudSpace.CardSlot(i, pCount);
                float h = i < ReferenceHoverAmounts.Length ? ReferenceHoverAmounts[i] : 0f;
                float spread = 0f;
                if (!ReferenceReducedMotion && hoveredHandIndex >= 0 && i != hoveredHandIndex)
                    spread = (i < hoveredHandIndex ? -1f : 1f) * 8f * maxHover;
                var response = ReferenceCardMotion[i];
                float catchPulse = MathF.Sin(MathF.PI * response.Pulse) * response.Pulse;
                float lift = ReferenceReducedMotion ? 0 : 13 * h + (card.Selected ? 9 : 0) + 13 * catchPulse - 8 * response.Press;
                // The rail leaves as one piece, the hand folds away in a short stagger.
                float delay = .085f * i / Math.Max(1, pCount - 1);
                float retreat = ReferenceReducedMotion ? 0 : Mathf.SmoothStep(.045f + delay, .43f + delay, retract);
                float fan = i - (pCount - 1) * .5f;
                float lead = ReferenceReducedMotion ? 0 : MathF.Sin(MathF.PI * Mathf.SmoothStep(delay, .23f + delay, retract));
                var offset = new Vector2(spread - fan * 24 * retreat, 112 * retreat - lift - 15 * lead);
                // From the slot below the deck, rise, pass the stop and softly seat.
                float deal = ReferenceReducedMotion ? 1 : Math.Clamp((DealAge - i * .052f) / .34f, 0, 1);
                float climb = 1 - Mathf.SmoothStep(0, .67f, deal);
                float seat = MathF.Sin(MathF.PI * Mathf.SmoothStep(.46f, 1, deal));
                offset += new Vector2(-climb * (52 + fan * 32), climb * 204 - 16 * seat);
                Rect2 shiftedRect = new(slotRect.Position + offset, slotRect.Size);
                bool beingDragged = dragActive && ReferenceDrag.Payload == "card:" + card.CardId;
                if (!dragActive && ReferenceReturn is { } back && back.Card.CardId == card.CardId && back.Progress(UiNow) < 1f)
                    return; // the returning card is drawn in flight and seats itself on landing
                if (beingDragged)
                {
                    IAPunkBattleArt.At(this, traySpace);
                    var rec = slotRect.Grow(-4f);
                    DrawRect(rec, new Color("12151c", 0.85f));
                    DrawRect(rec, new Color(IAPunkTheme.Amber, 0.55f), false, 2f);
                    IAPunkBattleArt.Text(this, "ARRASTANDO", new Rect2(rec.Position.X + 8f, rec.GetCenter().Y - 14f, rec.Size.X - 16f, 28f),
                        16, new Color(IAPunkTheme.Amber, 0.85f));
                    return;
                }
                IAPunkBattleArt.Card(
                    this, traySpace, shiftedRect, i + 1,
                    card.Name, card.Coins, card.Selected, card.Focused,
                    card.Power > 0 ? card.Power : null, card.Faces,
                    alpha: Mathf.SmoothStep(.01f, .36f, deal),
                    style: card.Visual,
                    skillArt: card.SkillArt,
                    rotation: fan * .065f * retreat + (.075f * fan - .115f) * climb + .013f * seat,
                    scaleBoost: 1f - .16f * climb + .035f * seat + (ReferenceReducedMotion ? 0 : .06f * h + .08f * catchPulse - .055f * response.Press),
                    shadowAlpha: .42f * Math.Max(seat, Math.Max(h, catchPulse)));
            }

            for (int i = 0; i < pCount; i++)
            {
                if (i != hoveredHandIndex) DrawPlayerHandCard(i);
            }
            if (hoveredHandIndex >= 0 && hoveredHandIndex < pCount)
            {
                DrawPlayerHandCard(hoveredHandIndex);
            }

            // Top-right Rival dock: [Cartas] [Hand-drawn Rival Sprite] [Portrait FAR RIGHT]
            int eCount = ReferenceEnemyHand.Length;
            var firstEnemySlot = eCount > 0 ? IAPunkHudSpace.EnemyCardSlot(0, eCount) : IAPunkHudSpace.EnemyVitalsRect;
            float railLeft = eCount > 0 ? firstEnemySlot.Position.X - 8f : IAPunkHudSpace.EnemyVitalsRect.Position.X - 8f;
            IAPunkBattleArt.At(this, enemySpace);
            IAPunkBattleArt.RivalDockRail(this, new Rect2(railLeft, 10f, 1668f - railLeft, 184f), 1f);

            int rivalCount = ReferenceEnemyHand.Count(c => c.Selected);
            int unmatched = Math.Max(0, rivalCount - filledCount);
            IAPunkBattleArt.RivalIntentBadge(this, new Rect2(railLeft - 154f, 62f, 152f, 68f), rivalCount, unmatched, 1f);

            for (int i = 0; i < eCount; i++)
            {
                var ec = ReferenceEnemyHand[i];
                float lead = ReferenceReducedMotion ? 0 : 52 * Mathf.SmoothStep(.025f * i, .37f + .025f * i, retract);
                float deal = ReferenceReducedMotion ? 1 : Math.Clamp((DealAge - i * .037f) / .29f, 0, 1);
                float fall = 1 - Mathf.SmoothStep(0, .73f, deal);
                float settle = MathF.Sin(MathF.PI * Mathf.SmoothStep(.48f, 1, deal));
                IAPunkBattleArt.Card(this, enemySpace.Offset(46 * fall, -lead - 180 * fall + 9 * settle),
                    IAPunkHudSpace.EnemyCardSlot(i, eCount), i + 1,
                    ec.Name, ec.Coins, ec.Selected, ec.Focused,
                    ec.Power > 0 ? ec.Power : null, ec.Faces, alpha: Mathf.SmoothStep(0, .4f, deal), rivalAccent: true,
                    style: ec.Visual, skillArt: ec.SkillArt, rotation: .09f * fall, scaleBoost: 1 - .1f * fall);
            }
            IAPunkBattleArt.FighterDock(this, enemySpace, false, data);
        }

        // Combat-only top-center Connected Clash Panel: [Carta Jogador] == [CLASH] == [Carta Inimigo].
        string clashTitle = $"CLASH {Math.Max(1, Director.Clash):00}/{Math.Max(1, Director.ClashCount):00}";
        string clashValues = data.PlayerCard is { } pc && data.EnemyCard is { } ec2
            ? $"{pc.CurrentPower} × {ec2.CurrentPower}"
            : data.PlayerCoin is { Spinning: false, Value: int lv } && data.EnemyCoin is { Spinning: false, Value: int rv }
                ? $"{lv} × {rv}"
                : "—";

        string result = ReferenceResult;
        if (Director.FinalScore is { } final)
        {
            result = final.Winner switch { "player" => "VENCEU", "enemy" => "RIVAL", _ => "EMPATE" };
            clashValues = $"{final.Player} × {final.Enemy}";
        }
        else if (ReferenceExchange > 0)
        {
            if (result == "ROLANDO") clashValues = "? × ?";
            else clashValues = $"{data.PlayerCoin?.Value?.ToString() ?? "—"} × {data.EnemyCoin?.Value?.ToString() ?? "—"}";
        }

        string phaseLabel = Director.FinalScore.HasValue ? "SOMA" :
            ReferenceExchange > 0 ? $"TROCA {ReferenceExchange:00}" : "PODER";
        // Keep the panel arrival independent of coin reveals and of the camera gate.
        float enterSeconds = Mosaic.Enabled ? Mosaic.TransitionSeconds : Settings.EnterSeconds;
        float arrival = Director.Mode is "Exiting" or "Ended"
            ? Mathf.SmoothStep(.42f,.96f,Director.HudProgress)
            : Math.Clamp((Director.Time - .47f * enterSeconds) / .26f, 0, 1);
        float lockIn = Director.Clash <= 1 ? 1 : Math.Clamp(Director.CardAge / Math.Max(.23f, Settings.CardSwapSeconds),0,1);
        var clashRects = IAPunkBattleArt.ConnectedClashHeader(
            this, topSpace, data, clashTitle, result, clashValues, phaseLabel,
            Director, Settings.CoinSpinSpeed, lockIn, arrival, ReferenceReducedMotion,
            planning || data.PanelRetreat >= 1 || layout.ClashAlpha <= .005f ? 0f : 1f);
        PlayerClashCardRect = PlayerCardRect = clashRects.PlayerCardRect;
        EnemyClashCardRect = EnemyCardRect = clashRects.EnemyCardRect;
        PlayerCoinRect = clashRects.PlayerCoinRect;
        EnemyCoinRect = clashRects.EnemyCoinRect;

        if (!planning && Director.ShowTotal(Settings) && layout.ClashAlpha > .01f)
        {
            float strike = ReferenceReducedMotion ? 0 : 1 - Mathf.SmoothStep(0, Settings.DamageEnter, Director.DamageAge);
            float fade = 1 - Mathf.SmoothStep(Settings.DamageHold, Settings.DamageHold + Settings.DamageExit, Director.DamageAge);
            float pulse = 1 + Settings.DamagePulse * strike;
            TotalRect = IAPunkBattleArt.FloatingTotal(this, space, Director.Total, Director.DamageTarget == "player", pulse, strike,
                layout.ClashAlpha * fade);
        }
        else
        {
            TotalRect = space.Rect(new Rect2(Director.DamageTarget == "player" ? 36f : 1412f, 708f, 224f, 114f));
        }

        IAPunkBattleArt.At(this, space);
        if (layout.TrayAlpha > 0.01f && planning)
        {
            int actionLimit = Math.Clamp(ReferenceActionLimit, 1, 4);
            // Active socket snap VFX + brief flying card into square
            foreach (var fx in ReferenceSnapEffects)
            {
                var targetSocket = IAPunkHudSpace.ActionSocketRect(fx.SlotIndex, actionLimit);
                if (!fx.IsRemoval && fx.FlyingCard is { } flying && !ReferenceReducedMotion && fx.Age < 0.18f)
                {
                    float flyT = Math.Clamp(fx.Age / 0.18f, 0f, 1f);
                    float ease = 1f - MathF.Pow(1f - flyT, 2.5f);
                    float arc = MathF.Sin(MathF.PI * ease) * Math.Min(52f, fx.FromDesignPos.DistanceTo(targetSocket.GetCenter()) * .2f);
                    Vector2 pos = fx.FromDesignPos.Lerp(targetSocket.GetCenter(), ease) - new Vector2(0, arc);
                    Vector2 flySize = new Vector2(148f, 144f).Lerp(targetSocket.Size, ease);
                    IAPunkBattleArt.Card(
                        this, traySpace, new Rect2(pos - flySize * 0.5f, flySize),
                        ReferenceSlots[fx.SlotIndex]?.SlotOrder ?? 1, flying.Name, flying.Coins,
                        true, false, flying.Power > 0 ? flying.Power : null, flying.Faces,
                        alpha: layout.TrayAlpha * (1f - flyT * 0.25f),
                        style: flying.Visual, skillArt: flying.SkillArt, rotation: arc * -.003f, shadowAlpha: 0.35f);
                }
                float burstAge = fx.Age - (fx.IsRemoval ? 0f : .11f);
                if (burstAge >= 0 && !ReferenceReducedMotion)
                    IAPunkBattleArt.DrawSocketSnapVfx(this, traySpace, targetSocket, burstAge, fx.Seed, fx.IsRemoval, layout.TrayAlpha);
            }

            // Hover info tooltip (when hovering a card without active drag or active snap burst)
            bool snapBurstPlaying = ReferenceSnapEffects.Any(fx => !fx.IsRemoval && fx.Age < 0.36f);
            if (!ReferenceDrag.Active && !snapBurstPlaying)
            {
                int hoverIdx = -1;
                float hoverT = 0.08f;
                for (int i = 0; i < ReferenceHand.Length && i < ReferenceHoverAmounts.Length; i++)
                {
                    if (ReferenceHoverAmounts[i] > hoverT)
                    {
                        hoverT = ReferenceHoverAmounts[i];
                        hoverIdx = i;
                    }
                }
                if (hoverIdx >= 0 && hoverIdx < ReferenceHand.Length)
                {
                    Rect2 cardRect = IAPunkHudSpace.CardSlot(hoverIdx, ReferenceHand.Length);
                    IAPunkBattleArt.DrawCardHoverTooltip(this, traySpace, cardRect, ReferenceHand[hoverIdx], hoverT, layout.TrayAlpha);
                }
            }
            else if (ReferenceDrag.Card is { } dragCard)
            {
                // Draw guide line to highlighted/nearest square socket + floating card tracking cursor
                Vector2 cursor = ReferenceDrag.CursorDesignPos;
                int guideSlot = ReferenceDrag.HoveredSlotIndex >= 0
                    ? ReferenceDrag.HoveredSlotIndex
                    : Enumerable.Range(0, actionLimit).FirstOrDefault(i => i >= ReferenceSlots.Length || ReferenceSlots[i] is null);
                var guideRect = IAPunkHudSpace.ActionSocketRect(Math.Clamp(guideSlot, 0, actionLimit - 1), actionLimit);
                Vector2 endPt = guideRect.GetCenter();
                Vector2 midCtrl = (cursor + endPt) * 0.5f + new Vector2(0f, -68f);
                Color curveCol = new(ReferenceDrag.HoveredSlotIndex >= 0 ? IAPunkTheme.Cyan : IAPunkTheme.Amber, 0.85f * layout.TrayAlpha);
                IAPunkBattleArt.At(this, traySpace);
                const int segs = 14;
                var pts = new Vector2[segs + 1];
                for (int k = 0; k <= segs; k++)
                {
                    float u = k / (float)segs;
                    float omt = 1f - u;
                    pts[k] = omt * omt * cursor + 2f * omt * u * midCtrl + u * u * endPt;
                }
                DrawPolyline(pts, new Color(IAPunkBattleArt.Ink, 0.72f * layout.TrayAlpha), 6f, true);
                DrawPolyline(pts, curveCol, 2.8f, true);
                for (int b = 0; b < 3; b++)
                {
                    float bu = (Director.Time * 1.8f + b / 3f) % 1f;
                    float bomt = 1f - bu;
                    Vector2 bead = bomt * bomt * cursor + 2f * bomt * bu * midCtrl + bu * bu * endPt;
                    DrawCircle(bead, 4.5f, new Color(IAPunkBattleArt.Cream, 0.92f * layout.TrayAlpha), true, -1, true);
                }

                bool overSlot = ReferenceDrag.HoveredSlotIndex >= 0;
                Vector2 cardSz = new(166f, 174f);
                // Lift: ease-out over 0.14 s — the card rises toward the player, its shadow drops and spreads.
                float liftT = ReferenceReducedMotion ? 1f : (float)Math.Clamp((UiNow - ReferenceDrag.StartedAt) / .14, 0, 1);
                float lift = 1f - (1f - liftT) * (1f - liftT);
                Rect2 dragRect = new(cursor - cardSz * 0.5f + new Vector2(0f, -7f * lift), cardSz);
                IAPunkBattleArt.Card(
                    this, traySpace, dragRect,
                    Math.Max(1, ReferenceDrag.HoveredSlotIndex + 1),
                    dragCard.Name, dragCard.Coins,
                    true, true,
                    dragCard.Power > 0 ? dragCard.Power : null,
                    dragCard.Faces,
                    alpha: (overSlot ? 0.88f : 0.96f) * layout.TrayAlpha,
                    style: dragCard.Visual,
                    skillArt: dragCard.SkillArt,
                    rotation: ReferenceDrag.TiltRad,
                    scaleBoost: overSlot ? 0.78f : 1f + .07f * lift,
                    shadowAlpha: overSlot ? 0.4f : 0.25f + 0.35f * lift);

                if (overSlot)
                {
                    var targetBox = IAPunkHudSpace.ActionSocketRect(ReferenceDrag.HoveredSlotIndex, actionLimit).Grow(6f);
                    IAPunkBattleArt.At(this, traySpace);
                    float bLen = 18f;
                    Color bCol = new(IAPunkTheme.Cyan, (0.82f + 0.18f * MathF.Sin(Director.Time * 10f)) * layout.TrayAlpha);
                    DrawPolyline([targetBox.Position + new Vector2(0, bLen), targetBox.Position, targetBox.Position + new Vector2(bLen, 0)], bCol, 3.5f, true);
                    DrawPolyline([new(targetBox.End.X - bLen, targetBox.Position.Y), new(targetBox.End.X, targetBox.Position.Y), new(targetBox.End.X, targetBox.Position.Y + bLen)], bCol, 3.5f, true);
                    DrawPolyline([new(targetBox.Position.X, targetBox.End.Y - bLen), new(targetBox.Position.X, targetBox.End.Y), new(targetBox.Position.X + bLen, targetBox.End.Y)], bCol, 3.5f, true);
                    DrawPolyline([new(targetBox.End.X - bLen, targetBox.End.Y), targetBox.End, new(targetBox.End.X, targetBox.End.Y - bLen)], bCol, 3.5f, true);
                }
            }
        }

        if (ReferenceReturn is { } flight && !ReferenceDrag.Active)
        {
            float t = flight.Progress(UiNow);
            if (t >= 1f) ReferenceReturn = null;
            else
            {
                // Back-out: crosses the slot a hair, then settles — reads as an elastic tug home.
                const float c1 = 1.35f, c3 = c1 + 1f;
                float u = t - 1f;
                float ease = 1f + c3 * u * u * u + c1 * u * u;
                Vector2 pos = flight.From.Lerp(flight.To, ease);
                Vector2 cardSz = new(166f, 174f);
                IAPunkBattleArt.Card(
                    this, traySpace, new Rect2(pos - cardSz * .5f, cardSz), 1,
                    flight.Card.Name, flight.Card.Coins, false, false,
                    flight.Card.Power > 0 ? flight.Card.Power : null, flight.Card.Faces,
                    alpha: layout.TrayAlpha,
                    style: flight.Card.Visual, skillArt: flight.Card.SkillArt,
                    rotation: flight.StartTilt * (1f - t) * (1f - t),
                    scaleBoost: 1.07f - .07f * t,
                    shadowAlpha: .55f * (1f - t));
            }
        }

        IAPunkBattleArt.At(this, space);
        if (planning && ReferenceNotice.Length > 0)
        {
            var notice = new Rect2(431, 214, 810, 38);
            DrawRect(notice, new Color(IAPunkBattleArt.Ink, .90f));
            IAPunkBattleArt.Text(this, ReferenceNotice, notice.Grow(-3), 21, IAPunkBattleArt.Cream);
        }
        if (StrikePrompt.Length > 0)
        {
            IAPunkBattleArt.At(this, space);
            for (int i = 0; i < ReferencePassives.Length; i++)
            {
                var passive = ReferencePassives[i];
                var box = ReferencePassiveRect(i);
                bool ally = passive.Actor == "player";
                bool ready = ally && passive.Manual && passive.State == "AVAILABLE";
                if (ready) DrawRect(box.Grow(3), IAPunkTheme.Amber, false, 3);
                IAPunkBattleArt.PassiveSquareSlot(this, box, ally ? 1 : 0, passive,
                    ReferenceHoveredPassiveIndex == i, ready ? 1 : .86f);
                if (box.Position.Y == 226 && box.Position.X is 32 or 1548)
                    IAPunkBattleArt.Text(this, ally ? "ALIADO" : "RIVAL",
                        new Rect2(box.Position.X, 195, 92, 27), 20, ally ? IAPunkTheme.Amber : IAPunkTheme.Rival);
            }
            var coin = StrikePlayer ? PlayerCoinRect : EnemyCoinRect;
            var accent = CoinTie ? IAPunkBattleArt.Cream : StrikePlayer ? IAPunkTheme.Amber : IAPunkTheme.Rival;
            if (StrikeHighlightCoin)
            {
                DrawSetTransform(Vector2.Zero);
                float radius = coin.Size.X * .53f;
                DrawCircle(coin.GetCenter(), radius, new Color(accent, .42f), false, 8 * space.Scale, true);
                DrawCircle(coin.GetCenter(), radius, IAPunkBattleArt.Cream, false, 3 * space.Scale, true);
                if (CoinTie)
                {
                    var other = EnemyCoinRect;
                    DrawCircle(other.GetCenter(), other.Size.X * .53f, IAPunkBattleArt.Cream, false, 3 * space.Scale, true);
                }
            }
            float inset = Math.Max(0, (layout.BarPixels - space.Origin.Y) / space.Scale);
            IAPunkBattleArt.At(this, space.Offset(0, Math.Min(0, 94 - inset)));
            var prompt = new Rect2(544, 778, 584, 65);
            DrawRect(prompt, new Color(IAPunkBattleArt.Ink, .96f));
            DrawRect(prompt, accent, false, 2);
            IAPunkBattleArt.Text(this, StrikePrompt, new Rect2(549, 780, 574, 32), 25, IAPunkBattleArt.Cream);
            IAPunkBattleArt.Text(this, StrikeSubPrompt, new Rect2(549, 811, 574, 28), 21, accent);
        }
        if (Director.Mode == "Ended")
        {
            float reveal = Mathf.SmoothStep(.10f, .88f, 1 - Director.HudProgress);
            float rise = ReferenceReducedMotion ? 0 : (1 - reveal) * 68 - 6 * MathF.Sin(MathF.PI * reveal);
            IAPunkBattleArt.ResultBanner(this, new Rect2(586f, 386f + rise, 500f, 102f), data.Phase, data.Round, reveal);
        }

        // Mask moving plates at the viewport edge. Interactive controls stay above this draw pass.
        DrawSetTransform(Vector2.Zero);
        if (layout.BarPixels > 0)
        {
            DrawRect(new Rect2(0, 0, Size.X, layout.BarPixels), Colors.Black);
            DrawRect(new Rect2(0, Size.Y - layout.BarPixels, Size.X, layout.BarPixels), Colors.Black);
        }
    }
}

