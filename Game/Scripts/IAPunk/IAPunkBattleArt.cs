using Godot;
using Threadbound.Presentation;

internal readonly record struct IAPunkHudSpace(Vector2 Origin, float Scale)
{
    internal static readonly Vector2 DesignSize = new(1672, 941);

    internal static IAPunkHudSpace Fit(Vector2 size)
    {
        float scale = Math.Min(size.X / DesignSize.X, size.Y / DesignSize.Y);
        return new((size - DesignSize * scale) / 2, scale);
    }

    internal Vector2 Point(Vector2 point) => Origin + point * Scale;
    internal Rect2 Rect(Rect2 rect) => new(Point(rect.Position), rect.Size * Scale);
    internal Rect2 Bounds => Rect(new Rect2(Vector2.Zero, DesignSize));
    internal Rect2 PlanningArena => Rect(new Rect2(0, 194, 1672, 496));
    internal Rect2 Arena => PlanningArena;

    // Planning (top-left round badge, mirrored passive racks, bottom-left [Portrait][Player Sprite][Cards][Controls], top-right [Cards][Rival Sprite][Portrait])
    internal static readonly Rect2 RoundBadgeRect = new(16, 14, 212, 54);
    internal static readonly Rect2 PlayerPortraitRect = new(6, 738, 198, 194);
    internal static readonly Rect2 PlayerVitalsRect = new(198, 746, 348, 179);
    internal static readonly Rect2 PlanningSlotsRect = new(554, 682, 880, 56);
    internal static readonly Rect2 PlanningSlotsInnerRect = new(588, 694, 812, 33);
    internal const float ActionSocketSize = 142f;
    internal const float ActionSocketGap = 28f;
    internal const float ActionSocketY = 562f;
    internal static readonly Rect2 PlayerControlsRect = new(1442, 746, 222, 180);

    internal static readonly Rect2 EnemyHandStripRect = new(390, 18, 750, 166);
    internal static readonly Rect2 EnemyVitalsRect = new(1146, 14, 350, 176);
    internal static readonly Rect2 EnemyPortraitRect = new(1486, 12, 180, 180);

    internal IAPunkHudSpace Offset(float x, float y) => new(Point(new Vector2(x, y)), Scale);
    internal const int MaxVisiblePassiveSlots = 6;
    internal static Rect2 PassiveSlot(int index, bool player) =>
        new(player ? 58f : 1530f, player ? 648f - index * 82f : 239f + index * 82f, 92f, 80f);

    // Combat-only connected Clash panel (top-center) + compact bottom-right playback dock
    internal static readonly Rect2 ClashPlayerCardRect = new(362, 15, 224, 216);
    internal static readonly Rect2 ClashConsoleRect = new(614, 0, 444, 246);
    internal static readonly Rect2 ClashEnemyCardRect = new(1086, 15, 224, 216);
    internal static readonly Rect2 CombatControlsRect = new(1404, 858, 252, 70);

    internal Rect2 Console => Rect(ClashConsoleRect);

    internal static IAPunkHudLayout ComputeLayout(Vector2 viewportSize, float combatBlend, CombatMosaicSettings mosaic,
        CinematicHudDirector director, CinematicHudSettings settings, bool reduced)
    {
        var baseSpace = Fit(viewportSize);
        float blend = Math.Clamp(combatBlend, 0f, 1f);
        bool hideBottom = !mosaic.Enabled || mosaic.HidePlanningInCombat;
        bool expandArena = mosaic.Enabled && mosaic.ExpandArenaInCombat;

        float t = director.HudProgress;
        bool ended = director.Mode == "Ended";
        float retract = ended ? 1 : hideBottom ? t : 0;
        float margin = baseSpace.Origin.Y / Math.Max(.001f, baseSpace.Scale);
        float barPixels = MathF.Round(viewportSize.Y * settings.LetterboxRatio * director.LetterboxProgress);
        // The 16:9 design can already have vertical padding. Count it once.
        float inset = Math.Max(0, barPixels / Math.Max(.001f, baseSpace.Scale) - margin);
        float anticipate = reduced ? 0 : MathF.Sin(MathF.PI * Math.Min(1, retract / .2f));
        float dock = Mathf.SmoothStep(.09f, .56f, retract);
        float sockets = Mathf.SmoothStep(.19f, .67f, retract);
        float rival = Mathf.SmoothStep(.04f, .48f, retract);
        var traySpace = baseSpace.Offset(0, (235 + margin) * dock - 9 * anticipate);
        var socketSpace = baseSpace.Offset(0, (416 + margin) * sockets - 14 * anticipate);
        var enemyTopSpace = baseSpace.Offset(0, -(220 + margin) * rival + 7 * anticipate);

        // First reveal the console from behind the matte, then seat each card on its own rail.
        float lockIn = Mathf.SmoothStep(.34f, .82f, t);
        float settle = reduced ? 0 : 7 * MathF.Sin(MathF.PI * Mathf.SmoothStep(.63f, .98f, t));
        float targetTopScale = mosaic.Enabled ? Math.Clamp(mosaic.CompactTopScale, .45f, 1f) : .78f;
        float topScale = Mathf.Lerp(1, targetTopScale, Mathf.SmoothStep(0, .5f, t));
        float topWidthPx = DesignSize.X * baseSpace.Scale * topScale;
        float topY = Mathf.Lerp(-ClashConsoleRect.End.Y * topScale - margin - 25, inset + 4, lockIn) + settle;
        var topSpace = new IAPunkHudSpace(new Vector2((viewportSize.X - topWidthPx) * .5f,
            baseSpace.Origin.Y + topY * baseSpace.Scale), baseSpace.Scale * topScale);

        // Keep camera projection uniform. Only the safe framing rectangle changes.
        // The expanded camera uses the same 8-unit overlap with the console trim as the original layout.
        float topEndDesignY = ClashConsoleRect.End.Y * targetTopScale + inset - (expandArena ? 8 : 0);
        float arenaTopY = Mathf.Lerp(194f, topEndDesignY, blend);
        float combatBottomY = expandArena ? 941f : (hideBottom ? 888f : 690f);
        float arenaBottomY = Mathf.Lerp(690f, Math.Min(combatBottomY, 941 - inset), blend);
        var dynamicArena = baseSpace.Rect(new Rect2(0, arenaTopY, DesignSize.X, Math.Max(140f, arenaBottomY - arenaTopY)));

        return new IAPunkHudLayout(baseSpace, topSpace, traySpace, dynamicArena, blend, topScale,
            1 - sockets, topEndDesignY, enemyTopSpace, lockIn, socketSpace, barPixels, retract);
    }

    internal static Rect2 ActionSocketRect(int index, int actionLimit)
    {
        int count = Math.Clamp(actionLimit, 1, 4);
        float totalW = count * ActionSocketSize + (count - 1) * ActionSocketGap;
        float startX = 994f - totalW * 0.5f;
        return new Rect2(startX + index * (ActionSocketSize + ActionSocketGap), ActionSocketY, ActionSocketSize, ActionSocketSize);
    }

    internal static Rect2 CardSlot(int index, int count)
    {
        int slots = Math.Clamp(count, 1, 6);
        float stride = Math.Min(206f, 880f / slots);
        float left = 994f - stride * slots * .5f + 6f;
        return new Rect2(left + index * stride, 744f, stride - 12f, 182f);
    }

    internal static Rect2 EnemyCardSlot(int index, int count)
    {
        int slots = Math.Max(1, count);
        const float rightEdge = 1140f;
        const float maxStripWidth = 750f;
        const float gap = 8f;
        float cardWidth = Math.Clamp((maxStripWidth - (slots - 1) * gap) / slots, 92f, 148f);
        float step = cardWidth + gap;
        float startX = rightEdge - (slots * cardWidth + (slots - 1) * gap);
        return new Rect2(startX + index * step, 18f, cardWidth, 166f);
    }
}

internal readonly record struct IAPunkHudLayout(
    IAPunkHudSpace BaseSpace,
    IAPunkHudSpace TopSpace,
    IAPunkHudSpace TraySpace,
    Rect2 Arena,
    float CombatBlend,
    float TopScale,
    float TrayAlpha,
    float TopEndDesignY,
    IAPunkHudSpace EnemyTopSpace,
    float ClashAlpha,
    IAPunkHudSpace SocketSpace,
    float BarPixels,
    float Retract
);

internal sealed record IAPunkHandCard(string Name, int Coins, bool Selected, bool Focused)
{
    public int Power { get; init; }
    public CinemaCoinData[]? Faces { get; init; }
    public string Description { get; init; } = "";
    public string Physical { get; init; } = "";
    public string Affinity { get; init; } = "";
    public int HeadsMod { get; init; }
    public int TailsMod { get; init; }
    public bool Retain { get; init; }
    public string Kind { get; init; } = "Attack";
    public string CardId { get; init; } = "";
    public int SlotOrder { get; init; }
    public CardVisualStyle? Visual { get; init; }
    public Texture2D? SkillArt { get; init; }
}

/// <summary>Independent parts sampled from the approved Oficina artwork in design coordinates.</summary>
internal static partial class IAPunkBattleArt
{
    internal const string AtlasPath = "res://Art/IAPunk/UI/oficina-referencia.png";
    private static Texture2D? Atlas => IAPunkArt.Texture(AtlasPath);
    internal static bool Available => Atlas is not null;

    internal static readonly Color Paper = new("e3d5ba");
    internal static readonly Color Ink = new("222324");
    internal static readonly Color Cream = new("f0e3c8");
    private static readonly Color Face = new("29292b");
    private static readonly Color Unfilled = new("444445");
    internal static readonly SystemFont Lettering = new() { FontNames = ["Impact", "Bahnschrift", "Segoe UI"], FontWeight = 700 };
    private static readonly StyleBoxFlat EmptyBar = Rounded(Unfilled);
    private static readonly StyleBoxFlat HpFill = Rounded(new Color("95d69a"));
    private static readonly StyleBoxFlat SpFill = Rounded(new Color("6e9bc9"));

    private sealed class Cutout
    {
        internal readonly Vector2[] Points;
        internal readonly Vector2[] Uvs;

        internal Cutout(Vector2 origin, params Vector2[] points)
        {
            Points = points.Select(point => point - origin).ToArray();
            Uvs = points.Select(point => point / IAPunkHudSpace.DesignSize).ToArray();
        }
    }

    // The outer contours keep the bolts, paint and thickness of each separate plate.
    private static readonly Cutout Player = new(Vector2.Zero,
        new(0, 56), new(34, 10), new(113, 8), new(133, 20), new(153, 9), new(337, 9),
        new(354, 20), new(392, 22), new(405, 30), new(423, 23), new(491, 22), new(506, 34),
        new(517, 58), new(538, 58), new(560, 72), new(568, 87), new(567, 195), new(550, 211),
        new(534, 221), new(467, 220), new(458, 232), new(392, 231), new(378, 253), new(144, 259),
        new(126, 247), new(43, 256), new(22, 246), new(7, 228), new(0, 211));

    private static readonly Cutout Clash = new(Vector2.Zero,
        new(602, 19), new(625, 13), new(1058, 13), new(1079, 27), new(1080, 105),
        new(1090, 113), new(1092, 150), new(1079, 164), new(1080, 212), new(1051, 248),
        new(941, 250), new(921, 231), new(767, 231), new(744, 249), new(628, 249), new(602, 224),
        new(600, 166), new(589, 156), new(589, 121), new(601, 105));

    private static readonly Cutout Rival = new(Vector2.Zero,
        new(1124, 125), new(1139, 111), new(1149, 90), new(1177, 66), new(1200, 56), new(1338, 57),
        new(1364, 25), new(1449, 24), new(1464, 12), new(1609, 9), new(1635, 21), new(1651, 42),
        new(1657, 76), new(1655, 193), new(1641, 219), new(1629, 240), new(1602, 254), new(1506, 255),
        new(1480, 226), new(1276, 226), new(1263, 218), new(1175, 217), new(1148, 198), new(1126, 185));

    private static readonly Cutout LeftTray = new(Vector2.Zero,
        new(0, 725), new(145, 725), new(160, 737), new(159, 916), new(168, 940), new(0, 940));

    private static readonly Cutout RightTray = new(Vector2.Zero,
        new(1440, 726), new(1477, 725), new(1504, 746), new(1632, 746), new(1654, 725), new(1672, 725),
        new(1672, 941), new(1439, 941));

    private static readonly Cutout CardPlate = new(new Vector2(432, 688),
        new(433, 704), new(448, 689), new(484, 688), new(493, 700), new(649, 698), new(668, 715),
        new(671, 899), new(653, 922), new(451, 922), new(433, 906));

    private static readonly Cutout SelectedPlate = new(new Vector2(163, 681),
        new(164, 704), new(179, 683), new(224, 681), new(237, 691), new(400, 692), new(422, 713),
        new(420, 906), new(400, 931), new(182, 932), new(164, 913));

    private static readonly Vector2[] Circle = Enumerable.Range(0, 48).Select(index =>
    {
        float angle = Mathf.Tau * index / 48;
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }).ToArray();
    private static readonly Cutout Heads = CoinFace(new Vector2(696, 138));
    private static readonly Cutout Tails = CoinFace(new Vector2(985, 138));
    // Slice the actual atlas face once. Both halves share the same jagged seam and UVs.
    private static readonly Vector2[] Seam =
        [Circle[42] * 51, new(6, -10), new(13, -4), new(-11, 5), new(-5, 11), Circle[18] * 51];
    private static readonly Cutout[] BrokenHeads = SplitFace(new(696, 138));
    private static readonly Cutout[] BrokenTails = SplitFace(new(985, 138));
    private static Cutout[] SplitFace(Vector2 origin)
    {
        Cutout Half(int start, IEnumerable<Vector2> seam) => new(origin,
            Enumerable.Range(1, 23).Select(i => Circle[(start + i) % 48] * 51)
                .Concat(seam).Select(p => origin + p).ToArray());
        return [Half(18, Seam), Half(42, Seam.Reverse())];
    }
    private static readonly Rect2[] Glyphs =
    [
        new(190, 758, 206, 89), new(452, 758, 199, 89), new(709, 758, 196, 89),
        new(966, 758, 196, 89), new(1224, 758, 197, 89)
    ];

    private static Cutout CoinFace(Vector2 center) =>
        new(center, Circle.Select(point => center + point * 51).ToArray());

    private static StyleBoxFlat Rounded(Color color) =>
        new() { BgColor = color, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4, CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4 };

    /// <summary>Textured cut-out with an arbitrary (HDR-capable) modulate: flash above 1, cold grey to drain colour.</summary>
    private static void PaintTinted(CanvasItem canvas, Cutout part, Color tint)
    {
        if (Atlas is { } atlas)
            canvas.DrawPolygon(part.Points, new[] { tint }, part.Uvs, atlas);
    }

    private static void Paint(CanvasItem canvas, Cutout part, float alpha = 1)
    {
        if (Atlas is { } atlas)
            canvas.DrawPolygon(part.Points, new[] { new Color(1, 1, 1, alpha) }, part.Uvs, atlas);
    }

    private static void Patch(CanvasItem canvas, Rect2 destination, Rect2 source, float alpha = 1)
    {
        if (Atlas is { } atlas)
            canvas.DrawTextureRectRegion(atlas, destination, source, new Color(1, 1, 1, alpha));
    }

    internal static void At(CanvasItem canvas, IAPunkHudSpace space) =>
        canvas.DrawSetTransform(space.Origin, 0, new Vector2(space.Scale, space.Scale));

    internal static void Text(CanvasItem canvas, string value, Rect2 box, int maxSize, Color color,
        HorizontalAlignment alignment = HorizontalAlignment.Center)
    {
        if (string.IsNullOrEmpty(value) || !box.HasArea()) return;
        float measured = Lettering.GetStringSize(value, HorizontalAlignment.Left, -1, maxSize).X;
        int size = Math.Max(8, Math.Min(maxSize, (int)(maxSize * box.Size.X / Math.Max(1, measured))));
        float baseline = box.GetCenter().Y + (Lettering.GetAscent(size) - Lettering.GetDescent(size)) / 2;
        canvas.DrawString(Lettering, new Vector2(box.Position.X, baseline), value, alignment, box.Size.X, size, color);
    }

    internal static void Vitals(CanvasItem canvas, bool player, int hp, int max, int? sp)
    {
        Paint(canvas, player ? Player : Rival);
        float labelX = player ? 159 : 1210;
        float hpX = player ? 321 : 1373;
        float spX = player ? 282 : 1335;
        float hpWidth = player ? 201 : 217;
        float spWidth = player ? 240 : 253;

        // The art supplies the enclosure. Only the numbers and meter interiors are live.
        Patch(canvas, new Rect2(labelX - 3, 87, hpX - labelX - 4, 40), new Rect2(313, 93, 4, 30));
        Patch(canvas, new Rect2(labelX - 3, 141, spX - labelX - 4, 39), new Rect2(274, 142, 4, 30));
        Text(canvas, $"HP {hp}/{max}", new Rect2(labelX, 88, hpX - labelX - 8, 38), 32, Cream, HorizontalAlignment.Left);
        Text(canvas, sp.HasValue ? $"SP  {sp.Value:+0;-0;0}" : "SP  —", new Rect2(labelX, 141, spX - labelX - 9, 37), 32, Cream, HorizontalAlignment.Left);

        var bar = new Rect2(hpX, 93, hpWidth, 27);
        canvas.DrawStyleBox(EmptyBar, bar);
        float filled = bar.Size.X * Math.Clamp(hp / (float)Math.Max(1, max), 0, 1);
        if (filled >= 2) canvas.DrawStyleBox(HpFill, new Rect2(bar.Position, new Vector2(filled, bar.Size.Y)));

        canvas.DrawRect(new Rect2(spX - 1, 147, spWidth + 2, 28), Ink);
        const int segments = 8;
        const float gap = 4;
        float width = (spWidth - (segments - 1) * gap) / segments;
        float levels = Math.Clamp(Math.Abs(sp ?? 0) / 45f, 0, 1) * segments;
        for (int i = 0; i < segments; i++)
        {
            var cell = new Rect2(spX + i * (width + gap), 149, width, 24);
            canvas.DrawStyleBox(EmptyBar, cell);
            float amount = width * Math.Clamp(levels - i, 0, 1);
            if (amount >= 2) canvas.DrawStyleBox(SpFill, new Rect2(cell.Position, new Vector2(amount, cell.Size.Y)));
        }
    }

    // Cut the two actual coin faces into matching sectors once, outside the draw loop.
    private static readonly Cutout[] HeadShards = CoinShards(new(696, 138));
    private static readonly Cutout[] TailShards = CoinShards(new(985, 138));
    private static Cutout[] CoinShards(Vector2 center)
    {
        var shards = new Cutout[10];
        for (int i = 0; i < shards.Length; i++)
        {
            float a = i * Mathf.Tau / shards.Length;
            var pivot = Vector2.Right.Rotated(a + .31f) * 30;
            shards[i] = new Cutout(center + pivot, center + new Vector2(5,-4),
                center + Vector2.Right.Rotated(a) * 50,
                center + Vector2.Right.Rotated(a + .31f) * 51,
                center + Vector2.Right.Rotated(a + Mathf.Tau / shards.Length) * 50);
        }
        return shards;
    }

    private static void BurstCoin(CanvasItem canvas, IAPunkHudSpace space, Vector2 center, bool heads, float t)
    {
        var pieces = heads ? HeadShards : TailShards;
        // Micro-shake: the icon jolts for ~50 ms before the pieces separate (deterministic, no RNG).
        float jolt = Math.Max(0f, 1f - t / .16f);
        center += new Vector2(MathF.Sin(t * 190f), MathF.Cos(t * 147f) * .6f) * 5.5f * jolt * jolt;
        float hold = Mathf.SmoothStep(0f, .14f, t);          // pieces hug the coin, then burst
        float fly = 1 - MathF.Pow(1 - t, 3);
        fly *= hold;
        float fade = 1 - Mathf.SmoothStep(.46f, 1, t);
        var fire = new Color("ff6227");
        var hot = new Color("ffec94");
        // White-hot at the break, back to the face colours, then drained to cold grey while fading out.
        float whiteHot = 1f - Mathf.SmoothStep(0f, .12f, t);
        float drain = Mathf.SmoothStep(.22f, .75f, t);
        var pieceTint = Colors.White.Lerp(new Color(.56f, .58f, .64f), drain) * (1f + .9f * whiteHot);
        pieceTint.A = fade;
        canvas.DrawCircle(center, 55 + fly * 34, new Color(fire, .4f * fade));
        canvas.DrawCircle(center, 12 + fly * 93, new Color(hot, fade), false, 2 + 7 * fade, true);
        for (int i = 0; i < pieces.Length; i++)
        {
            var dir = Vector2.Right.Rotated(i * Mathf.Tau / pieces.Length + .31f);
            var pos = center + dir * (30 + fly * (53 + i * 17 % 46)) + Vector2.Down * (32 * t * t);
            canvas.DrawSetTransform(space.Point(pos), (i % 2 == 0 ? 1 : -1) * t * (2 + i % 4),
                Vector2.One * space.Scale * (1 - .78f * t));
            PaintTinted(canvas, pieces[i], pieceTint);
            canvas.DrawPolyline(pieces[i].Points, new Color(hot.Lerp(new Color(.7f, .72f, .78f), drain), fade * (1f - .5f * drain)), 2, true);
        }
        At(canvas, space);
        for (int i = 0; i < 22; i++)
        {
            var dir = Vector2.Right.Rotated(i * 2.4f);
            var point = center + dir * ((i * 23 % 67 + 65) * fly) + Vector2.Down * (t * t * 18);
            float width = i % 4 == 0 ? 4 : 2;
            var ray = dir * ((8 + i % 5 * 6) * fade);
            canvas.DrawLine(point - ray, point, new Color(fire, .75f * fade), width * 2.4f, true);
            canvas.DrawLine(point - ray * .7f, point, new Color(hot, fade), width, true);
        }
        float flash = 1 - Mathf.SmoothStep(.02f, .36f, t);
        if (flash > 0)
        {
            canvas.DrawCircle(center, 56 * flash, new Color(hot, flash));
            canvas.DrawCircle(center, 43 * flash, new Color(Colors.White, flash));
        }
    }

    private static Rect2 ClashCoin(CanvasItem canvas, IAPunkHudSpace space, bool player, CinemaCoinData? coin,
        CinematicHudDirector director, float speed, bool won, float alpha, bool reduced, bool caption = true, float fracture = 1)
    {
        won &= !director.FinalScore.HasValue;
        var center = new Vector2(player ? 696 : 985, 138);
        var accent = player ? IAPunkTheme.Amber : IAPunkTheme.Rival;
        bool spinning = coin?.Spinning == true;
        bool known = coin?.Heads.HasValue == true && !spinning;
        bool broken = known && coin!.Destroyed;
        float kick = known && !reduced ? MathF.Exp(-director.RevealAge * 16) : 0;
        float phase = director.Time * speed * (player ? 1 : -1);
        float turn = spinning && !reduced ? MathF.Cos(phase) : 1;
        float width = Math.Max(.08f, MathF.Abs(turn));
        canvas.DrawCircle(center, 54, new Color("11151d", alpha), true, -1, true);
        if (broken && !caption && !reduced)
        {
            if (fracture < 1 && director.BrokenCoin == coin!.Id)
                BurstCoin(canvas, space, center, coin.Heads == true, fracture);
        }
        else if (broken)
        {
            var halves = coin!.Heads == true ? BrokenHeads : BrokenTails;
            float age = director.BrokenCoin == coin.Id && !reduced ? director.BreakAge : 1;
            float burst = 1 - Mathf.SmoothStep(0, .125f, age);
            float gap = 4 + 6 * MathF.Sin(MathF.PI * burst);
            for (int i = 0; i < 2; i++)
            {
                float sign = i == 0 ? -1 : 1;
                var offset = new Vector2(gap, gap * .78f) * sign;
                canvas.DrawSetTransform(space.Point(center + offset), sign * .09f * burst, Vector2.One * space.Scale * .91f);
                // Settled halves stay readable but drained (cold grey) so the loser reads at a glance.
                var drained = Colors.White.Lerp(new Color(.6f, .62f, .68f), 1f - burst);
                drained.A = (.54f + .4f * burst) * alpha;
                PaintTinted(canvas, halves[i], drained);
                canvas.DrawPolyline(Seam, new Color("ff7955", alpha), 3.4f, true);
            }
            At(canvas, space);
            if (burst > 0)
            {
                canvas.DrawSetTransform(space.Point(center), 0, Vector2.One * space.Scale);
                canvas.DrawPolyline(Seam, new Color(Cream, burst * alpha), 5 * burst, true);
                At(canvas, space);
                for (int i = 0; i < 6; i++)
                {
                    var ray = Vector2.Right.Rotated(i * Mathf.Tau / 6 + .3f);
                    var start = center + ray * (42 + (1 - burst) * 25);
                    canvas.DrawLine(start, start + ray * 12 * burst, new Color("ff9368", alpha * burst), 4, true);
                }
            }
        }
        else if (known || spinning && !reduced)
        {
            bool heads = spinning ? turn >= 0 : coin!.Heads == true;
            float scale = 1 + kick * (won ? .16f : .055f);
            float tilt = spinning ? .17f * MathF.Sin(phase) : 0;
            if (spinning)
            {
                // The sidewall stays visible when the face turns edge-on.
                var rim = Vector2.Right.Rotated(tilt) * (1 - width) * MathF.Sin(phase) * 9;
                canvas.DrawSetTransform(space.Point(center + rim), tilt, new Vector2(width + .035f, 1) * space.Scale);
                canvas.DrawCircle(Vector2.Zero, 50, new Color(accent, alpha));
            }
            canvas.DrawSetTransform(space.Point(center), tilt, new Vector2(width, 1) * space.Scale * scale);
            Paint(canvas, heads ? Heads : Tails, alpha);
            canvas.DrawCircle(Vector2.Zero, 48, new Color(accent, .92f * alpha), false, 4, true);
            At(canvas, space);
            if (spinning)
            {
                for (int i = 0; i < 2; i++)
                {
                    float a = phase * .52f + i * MathF.PI;
                    canvas.DrawArc(center, 56, a, a + 1.9f, 16, new Color(accent, alpha), 4, true);
                    canvas.DrawArc(center, 61, a + .7f, a + 1.9f, 14, new Color(Cream, .74f * alpha), 2, true);
                }
            }
            if (won)
            {
                canvas.DrawCircle(center, 56, new Color(accent, alpha), false, 5, true);
                if (kick > .02f)
                {
                    canvas.DrawCircle(center, 59 + 13 * (1 - kick), new Color(Cream, alpha * kick), false, 5, true);
                    for (int i = 0; i < 8; i++)
                    {
                        var dir = Vector2.Right.Rotated(i * MathF.PI / 4 + .35f);
                        canvas.DrawLine(center + dir * 60, center + dir * (60 + 15 * kick), new Color(accent, kick * alpha), 4, true);
                    }
                }
            }
        }
        else
            Text(canvas, spinning ? "?" : "—", new Rect2(center - new Vector2(35, 22), new Vector2(70, 44)), 38, new Color(Paper, alpha));

        if (!caption) return space.Rect(new Rect2(center - Vector2.One * 54, Vector2.One * 108));
        // Keep the face readable even after the corresponding CoinDestroyed event.
        var label = new Rect2(center.X - 55, 199 + 4 * kick, 110, 33);
        canvas.DrawRect(label.Grow(3), new Color(Ink, alpha));
        canvas.DrawRect(label, new Color(broken ? new Color("ff997b") : won ? accent : Paper, alpha));
        string face = spinning ? "GIRO" : !known ? "—" : coin!.Heads == true ? "CARA" : "COROA";
        Text(canvas, face, label, 29, new Color(Ink, alpha));
        return space.Rect(new Rect2(center - Vector2.One * 54, Vector2.One * 108));
    }

    internal static void Tray(CanvasItem canvas, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        Patch(canvas, new Rect2(0, 726, 1672, 215), new Rect2(420, 728, 10, 212), alpha);
        Paint(canvas, LeftTray, alpha);
        Paint(canvas, RightTray, alpha);
    }

    internal static Rect2 FloatingTotal(CanvasItem canvas, IAPunkHudSpace space, int total, bool targetIsPlayer, float pulse, float strike, float alpha)
    {
        At(canvas, space);
        var box = new Rect2(targetIsPlayer ? 36f : 1412f, 708f, 224f, 114f);
        float slant = targetIsPlayer ? -18f : 18f;
        box.Position += new Vector2(slant * strike, -10 * MathF.Sin(MathF.PI * strike));
        Vector2[] plate =
        [
            new(box.Position.X + 14f, box.Position.Y),
            new(box.End.X - 6f + slant * 0.4f, box.Position.Y + 8f),
            new(box.End.X - 14f, box.End.Y),
            new(box.Position.X + 6f + slant * 0.4f, box.End.Y - 8f)
        ];
        canvas.DrawColoredPolygon(plate, new Color("15171c", 0.90f * alpha));
        canvas.DrawPolyline([plate[0], plate[1], plate[2], plate[3], plate[0]], new Color(IAPunkTheme.Amber, 0.92f * alpha), 2.5f, true);
        var band = new Rect2(box.Position.X + 15, box.Position.Y + 8, box.Size.X - 30, 30);
        canvas.DrawRect(band, new Color(IAPunkTheme.Amber.Lerp(Cream, strike), alpha));
        Text(canvas, "DANO TOTAL", band, 25, new Color(Ink, alpha));
        if (strike > .01f)
        {
            float side = targetIsPlayer ? 1 : -1;
            float edge = targetIsPlayer ? box.End.X : box.Position.X;
            for (int i = 0; i < 3; i++)
            {
                float y = box.Position.Y + 54 + i * 17;
                canvas.DrawLine(new(edge, y), new(edge + side * (55 - i * 14) * strike, y - 4),
                    new Color(IAPunkTheme.Amber, strike * alpha), 5, true);
            }
        }
        int numSize = (int)MathF.Round(60f * pulse);
        Text(canvas, total.ToString(), new Rect2(box.Position.X + 10f, box.Position.Y + 34f, box.Size.X - 20f, 74f), Math.Clamp(numSize, 42, 86), new Color(IAPunkTheme.Amber, alpha));
        return space.Rect(box);
    }

    private static readonly Dictionary<string, Texture2D?> PortraitCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<ulong, Texture2D> ProcessedPortraitCache = new();
    private static readonly Dictionary<ulong, (Rect2I UsedRect, float HeadCenterX, Vector2 Size)> UsedBoundsCache = new();

    internal static Texture2D? LoadPortrait(string? resourcePath)
    {
        if (string.IsNullOrWhiteSpace(resourcePath)) return null;
        if (PortraitCache.TryGetValue(resourcePath, out var cached)) return cached;

        Texture2D? tex = null;
        try
        {
            if (ResourceLoader.Exists(resourcePath))
                tex = ResourceLoader.Load<Texture2D>(resourcePath);
            if (tex is null)
            {
                var global = resourcePath.StartsWith("res://", StringComparison.OrdinalIgnoreCase)
                    ? ProjectSettings.GlobalizePath(resourcePath)
                    : resourcePath;
                if (Godot.FileAccess.FileExists(resourcePath) || System.IO.File.Exists(global))
                {
                    using var img = Image.LoadFromFile(global);
                    if (img is not null && !img.IsEmpty()) tex = ImageTexture.CreateFromImage(img);
                }
            }
        }
        catch { tex = null; }

        if (tex is not null) GetTextureMetrics(tex);
        PortraitCache[resourcePath] = tex;
        return tex;
    }

    private static (Rect2I UsedRect, float HeadCenterX, Vector2 Size) GetTextureMetrics(Texture2D tex)
    {
        ulong id = tex.GetInstanceId();
        if (UsedBoundsCache.TryGetValue(id, out var cached)) return cached;

        var size = tex.GetSize();
        int tw = Math.Max(1, (int)size.X);
        int th = Math.Max(1, (int)size.Y);
        Rect2I used = new(0, 0, tw, th);
        float headCenterX = size.X * 0.5f;

        try
        {
            using var img = tex.GetImage();
            if (img is not null && !img.IsEmpty())
            {
                var r = img.GetUsedRect();
                if (r.Size.X > 4 && r.Size.Y > 4)
                {
                    used = r;
                    headCenterX = used.Position.X + used.Size.X * 0.5f;

                    // Locate the horizontal centroid within the head/hair band (top 30% of UsedRect) so asymmetric scarves/capes don't pull the crop.
                    int yStart = Math.Clamp(used.Position.Y, 0, th - 1);
                    int yEnd = Math.Clamp(used.Position.Y + (int)MathF.Ceiling(used.Size.Y * 0.30f), yStart + 1, th);
                    int xStart = Math.Clamp(used.Position.X, 0, tw - 1);
                    int xEnd = Math.Clamp(used.End.X, xStart + 1, tw);
                    int stepY = Math.Max(1, (yEnd - yStart) / 48);
                    int stepX = Math.Max(1, (xEnd - xStart) / 48);

                    double sumX = 0;
                    int count = 0;
                    int minX = xEnd;
                    int maxX = xStart;
                    for (int y = yStart; y < yEnd; y += stepY)
                    {
                        for (int x = xStart; x < xEnd; x += stepX)
                        {
                            if (img.GetPixel(x, y).A > 0.25f)
                            {
                                sumX += x;
                                count++;
                                if (x < minX) minX = x;
                                if (x > maxX) maxX = x;
                            }
                        }
                    }

                    if (count > 0)
                    {
                        float avgX = (float)(sumX / count);
                        float midX = (minX + maxX) * 0.5f;
                        headCenterX = avgX * 0.75f + midX * 0.25f;
                    }
                }
            }
        }
        catch { }

        var entry = (used, headCenterX, size);
        UsedBoundsCache[id] = entry;
        return entry;
    }

    private static Texture2D? portraitBezelTexture;
    private static Texture2D? actionSlotsBarTexture;
    private static Texture2D? socketBayEmptyTexture;
    private static Texture2D? socketBayArmedTexture;
    private static readonly Texture2D?[] passiveSquareTextures = new Texture2D?[3];
    private static bool uiFramesAttempted;

    private static Image? LoadImageUncompressed(string resPath)
    {
        var tex = IAPunkArt.Texture(resPath);
        var img = tex?.GetImage();
        if (img is null || img.IsEmpty())
        {
            string global = resPath.StartsWith("res://", StringComparison.OrdinalIgnoreCase)
                ? ProjectSettings.GlobalizePath(resPath)
                : resPath;
            if (System.IO.File.Exists(global))
                img = Image.LoadFromFile(global);
        }
        if (img is null || img.IsEmpty()) return null;
        if (img.IsCompressed() && img.Decompress() != Error.Ok) { img.Dispose(); return null; }
        if (img.GetFormat() != Image.Format.Rgba8)
            img.Convert(Image.Format.Rgba8);
        return img;
    }

    private static void EnsureCustomUiFrames()
    {
        if (uiFramesAttempted) return;
        uiFramesAttempted = true;

        using var cardImg = LoadImageUncompressed("res://Art/IAPunk/UI/cartas_moedas.png");
        if (cardImg is not null && cardImg.GetWidth() >= 615 && cardImg.GetHeight() >= 558)
        {
            using var bezel = cardImg.GetRegion(new Rect2I(20, 116, 595, 442));
            // Punch out only the interior dark octagon cavity so any selection portrait sits behind the beveled metal frame.
            const float bgR = 36f / 255f, bgG = 36f / 255f, bgB = 42f / 255f;
            for (int y = 84; y <= 350; y++)
            {
                for (int x = 50; x <= 540; x++)
                {
                    var p = bezel.GetPixel(x, y);
                    if (p.A < 0.05f) continue;
                    float dist = Math.Max(Math.Abs(p.R - bgR), Math.Max(Math.Abs(p.G - bgG), Math.Abs(p.B - bgB)));
                    if (dist < 0.11f)
                        bezel.SetPixel(x, y, new Color(p.R, p.G, p.B, 0f));
                }
            }
            bezel.Resize(238, 177, Image.Interpolation.Lanczos);
            portraitBezelTexture = ImageTexture.CreateFromImage(bezel);
        }

        using var plateImg = LoadImageUncompressed("res://Art/IAPunk/UI/placas.png");
        if (plateImg is not null && plateImg.GetWidth() >= 1718 && plateImg.GetHeight() >= 879)
        {
            using var actionBar = plateImg.GetRegion(new Rect2I(60, 8, 1654, 212));
            actionSlotsBarTexture = ImageTexture.CreateFromImage(actionBar);

            // Bottom 3 bars in placas.png (magenta, charcoal+amber hazard, slate+cyan) compacted cleanly into square passive badges.
            var passiveSpecs = new (Rect2I Bar, Rect2I MidSlice)[]
            {
                (new Rect2I(60, 234, 1654, 207), new Rect2I(795, 0, 64, 207)),
                (new Rect2I(54, 450, 1664, 214), new Rect2I(250, 0, 64, 214)),
                (new Rect2I(58, 674, 1658, 205), new Rect2I(797, 0, 64, 205))
            };
            for (int i = 0; i < passiveSpecs.Length; i++)
            {
                var (barRect, midRect) = passiveSpecs[i];
                using var bar = plateImg.GetRegion(barRect);
                int h = bar.GetHeight();
                const int capW = 88;
                int squareW = capW * 2 + midRect.Size.X;
                using var sq = Image.CreateEmpty(squareW, h, false, Image.Format.Rgba8);
                sq.BlitRect(bar, new Rect2I(0, 0, capW, h), Vector2I.Zero);
                sq.BlitRect(bar, midRect, new Vector2I(capW, 0));
                sq.BlitRect(bar, new Rect2I(bar.GetWidth() - capW, 0, capW, h), new Vector2I(capW + midRect.Size.X, 0));
                sq.Resize(96, 96, Image.Interpolation.Lanczos);
                passiveSquareTextures[i] = ImageTexture.CreateFromImage(sq);
            }
        }

        using var emptyBayImg = LoadImageUncompressed("res://Art/IAPunk/UI/socket_bay_empty.png");
        if (emptyBayImg is not null)
            socketBayEmptyTexture = ImageTexture.CreateFromImage(emptyBayImg);

        using var armedBayImg = LoadImageUncompressed("res://Art/IAPunk/UI/socket_bay_armed.png");
        if (armedBayImg is not null)
            socketBayArmedTexture = ImageTexture.CreateFromImage(armedBayImg);
    }

    private static Rect2 ComputeBustSourceRect(Texture2D tex, Rect2 dstBox, float verticalFraction = 0.56f)
    {
        var (used, headCenterX, texSize) = GetTextureMetrics(tex);
        if (texSize.X <= 1f || texSize.Y <= 1f) return new Rect2(Vector2.Zero, texSize);

        bool fullOpaqueArt = used.Size.X >= texSize.X - 4f && used.Size.Y >= texSize.Y - 4f;
        float uh = Math.Max(1f, used.Size.Y);
        float dstRatio = Math.Clamp(dstBox.Size.X / Math.Max(1f, dstBox.Size.Y), 0.45f, 3.2f);

        float frac = fullOpaqueArt ? Math.Clamp(verticalFraction, .35f, .85f) : Math.Clamp(verticalFraction, 0.35f, 0.95f);
        float cropH = Math.Min(texSize.Y, uh * frac);
        float cropW = cropH * dstRatio;
        if (cropW > texSize.X)
        {
            cropW = texSize.X;
            cropH = Math.Min(texSize.Y, cropW / dstRatio);
        }
        cropW = Math.Clamp(cropW, 1f, texSize.X);
        cropH = Math.Clamp(cropH, 1f, texSize.Y);

        float cropX = Math.Clamp(headCenterX - cropW * 0.5f, 0f, Math.Max(0f, texSize.X - cropW));
        float cropY = fullOpaqueArt
            ? Math.Clamp(texSize.Y * (texSize.Y > texSize.X ? .32f : .45f) - cropH * .5f, 0f, Math.Max(0f, texSize.Y - cropH))
            : Math.Clamp(used.Position.Y - cropH * 0.06f, 0f, Math.Max(0f, texSize.Y - cropH));
        return new Rect2(cropX, cropY, cropW, cropH);
    }

    internal static void RivalDockRail(CanvasItem canvas, Rect2 span, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        var backing = new Rect2(span.Position.X, span.Position.Y, span.Size.X, span.Size.Y);
        canvas.DrawRect(backing, new Color("15181f", 0.90f * alpha));
        canvas.DrawRect(new Rect2(backing.Position.X, backing.Position.Y, backing.Size.X, 4f), new Color(IAPunkTheme.Rival, 0.85f * alpha));
        canvas.DrawRect(new Rect2(backing.Position.X, backing.End.Y - 4f, backing.Size.X, 4f), new Color(Ink, 0.95f * alpha));
        DrawBorder(canvas, backing, new Color(Ink, alpha), 2.5f);
    }

    internal static void HandDrawnVitalsPlate(CanvasItem canvas, IAPunkHudSpace space, Rect2 targetBox, bool player,
        string name, int hp, int max, int? sp, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        Vector2 srcOrigin = player ? new Vector2(0f, 8f) : new Vector2(1124f, 9f);
        Vector2 srcSize = player ? new Vector2(568f, 251f) : new Vector2(533f, 246f);
        Vector2 scale = targetBox.Size / srcSize;

        canvas.DrawSetTransform(space.Point(targetBox.Position) - srcOrigin * scale * space.Scale, 0f, scale * space.Scale);
        Paint(canvas, player ? Player : Rival, alpha);

        // Overwrite the static plate header name cleanly with the fighter's uppercase name while preserving hand-drawn bolts & trim.
        string title = string.IsNullOrWhiteSpace(name) ? (player ? "JOGADOR" : "RIVAL") : name.Trim().ToUpperInvariant();
        var namePlate = player ? new Rect2(150, 19, 192, 47) : new Rect2(1374, 22, 238, 43);
        canvas.DrawRect(namePlate, new Color("171b22", alpha));
        DrawBorder(canvas, namePlate, new Color(player ? IAPunkTheme.Amber : IAPunkTheme.Rival, alpha), 3f);
        Text(canvas, title, namePlate.Grow(-6), 31, new Color(Cream, alpha));

        float labelX = player ? 159f : 1210f;
        float hpX = player ? 321f : 1373f;
        float spX = player ? 282f : 1335f;
        float hpWidth = player ? 201f : 217f;
        float spWidth = player ? 240f : 253f;

        Patch(canvas, new Rect2(labelX - 3f, 87f, hpX - labelX - 4f, 40f), new Rect2(313f, 93f, 4f, 30f), alpha);
        Patch(canvas, new Rect2(labelX - 3f, 141f, spX - labelX - 4f, 39f), new Rect2(274f, 142f, 4f, 30f), alpha);
        Text(canvas, $"HP {hp}/{Math.Max(1, max)}", new Rect2(labelX, 88f, hpX - labelX - 8f, 38f), 32, new Color(Cream, alpha), HorizontalAlignment.Left);
        Text(canvas, sp.HasValue ? $"SP  {sp.Value:+0;-0;0}" : "SP  —", new Rect2(labelX, 141f, spX - labelX - 9f, 37f), 32, new Color(Cream, alpha), HorizontalAlignment.Left);

        var bar = new Rect2(hpX, 93f, hpWidth, 27f);
        canvas.DrawRect(bar, new Color(Unfilled, alpha));
        float ratio = Math.Clamp(hp / (float)Math.Max(1, max), 0f, 1f);
        Color hpColor = ratio > 0.5f ? new Color("95d69a", alpha) : (ratio > 0.25f ? new Color(IAPunkTheme.Amber, alpha) : new Color(IAPunkTheme.CoralHover, alpha));
        if (bar.Size.X * ratio >= 2f)
        {
            canvas.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * ratio, bar.Size.Y)), hpColor);
            canvas.DrawRect(new Rect2(bar.Position, new Vector2(bar.Size.X * ratio, 5f)), new Color(Colors.White, .33f * alpha));
        }
        for (int tick = 1; tick < 4; tick++)
            canvas.DrawRect(new Rect2(hpX + hpWidth * .25f * tick, 93, 3, 27), new Color(Ink, .55f * alpha));

        canvas.DrawRect(new Rect2(spX - 1f, 147f, spWidth + 2f, 28f), new Color(Ink, alpha));
        const int segments = 8;
        const float gap = 4f;
        float width = (spWidth - (segments - 1) * gap) / segments;
        float levels = Math.Clamp(Math.Abs(sp ?? 0) / 45f, 0f, 1f) * segments;
        Color spTone = (sp ?? 0) < 0 ? new Color(IAPunkTheme.Rival, alpha) : new Color("6e9bc9", alpha);
        for (int i = 0; i < segments; i++)
        {
            var cell = new Rect2(spX + i * (width + gap), 149f, width, 24f);
            canvas.DrawRect(cell, new Color(Unfilled, alpha));
            float amount = width * Math.Clamp(levels - i, 0f, 1f);
            if (amount >= 2f)
                canvas.DrawRect(new Rect2(cell.Position, new Vector2(amount, cell.Size.Y)), spTone);
        }

        At(canvas, space);
    }

    private static Texture2D PreparePortraitTexture(Texture2D portrait)
    {
        ulong id = portrait.GetInstanceId();
        if (ProcessedPortraitCache.TryGetValue(id, out var cached)) return cached;

        Texture2D result = portrait;
        try
        {
            using var raw = portrait.GetImage();
            if (raw is not null && !raw.IsEmpty())
            {
                int w = raw.GetWidth(), h = raw.GetHeight();
                int borderTotal = 0, whiteBorder = 0;
                static bool IsWhiteBg(Color c)
                {
                    if (c.A < 0.92f) return false;
                    float max = MathF.Max(c.R, MathF.Max(c.G, c.B));
                    float min = MathF.Min(c.R, MathF.Min(c.G, c.B));
                    return min > 0.87f && (max - min) < 0.14f;
                }
                for (int x = 0; x < w; x++)
                {
                    borderTotal += 2;
                    if (IsWhiteBg(raw.GetPixel(x, 0))) whiteBorder++;
                    if (IsWhiteBg(raw.GetPixel(x, h - 1))) whiteBorder++;
                }
                for (int y = 1; y < h - 1; y++)
                {
                    borderTotal += 2;
                    if (IsWhiteBg(raw.GetPixel(0, y))) whiteBorder++;
                    if (IsWhiteBg(raw.GetPixel(w - 1, y))) whiteBorder++;
                }

                if (borderTotal > 0 && whiteBorder / (float)borderTotal >= 0.35f)
                {
                    using var img = (Image)raw.Duplicate();
                    if (img.GetFormat() != Image.Format.Rgba8)
                        img.Convert(Image.Format.Rgba8);

                    var visited = new bool[w * h];
                    var queue = new int[w * h];
                    int head = 0, tail = 0;

                    void TryEnqueue(int px, int py)
                    {
                        if ((uint)px >= (uint)w || (uint)py >= (uint)h) return;
                        int idx = py * w + px;
                        if (visited[idx]) return;
                        if (IsWhiteBg(img.GetPixel(px, py)))
                        {
                            visited[idx] = true;
                            queue[tail++] = idx;
                        }
                    }

                    for (int x = 0; x < w; x++) { TryEnqueue(x, 0); TryEnqueue(x, h - 1); }
                    for (int y = 1; y < h - 1; y++) { TryEnqueue(0, y); TryEnqueue(w - 1, y); }

                    while (head < tail)
                    {
                        int idx = queue[head++];
                        int px = idx % w, py = idx / w;
                        Color c = img.GetPixel(px, py);
                        img.SetPixel(px, py, new Color(c.R, c.G, c.B, 0f));
                        TryEnqueue(px + 1, py);
                        TryEnqueue(px - 1, py);
                        TryEnqueue(px, py + 1);
                        TryEnqueue(px, py - 1);
                    }

                    // Soften 1px anti-aliased light fringe bordering cleared background pixels.
                    for (int y = 1; y < h - 1; y++)
                    {
                        for (int x = 1; x < w - 1; x++)
                        {
                            int idx = y * w + x;
                            if (visited[idx]) continue;
                            if (!visited[idx - 1] && !visited[idx + 1] && !visited[idx - w] && !visited[idx + w])
                                continue;
                            Color c = img.GetPixel(x, y);
                            float max = MathF.Max(c.R, MathF.Max(c.G, c.B));
                            float min = MathF.Min(c.R, MathF.Min(c.G, c.B));
                            if (min > 0.72f && (max - min) < 0.22f)
                                img.SetPixel(x, y, new Color(c.R, c.G, c.B, c.A * 0.35f));
                        }
                    }

                    result = ImageTexture.CreateFromImage(img);
                }
            }
        }
        catch { result = portrait; }

        ProcessedPortraitCache[id] = result;
        return result;
    }

    internal static void PortraitFrame(CanvasItem canvas, IAPunkHudSpace space, Rect2 box, Texture2D? portrait, bool player, string tag, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        EnsureCustomUiFrames();
        Color accent = player ? IAPunkTheme.Player : IAPunkTheme.Rival;

        var aperture = new Rect2(
            box.Position.X + box.Size.X * 0.087f,
            box.Position.Y + box.Size.Y * 0.194f,
            box.Size.X * 0.818f,
            box.Size.Y * 0.597f);
        var drawArea = aperture.Grow(4f);
        Vector2 p0 = drawArea.Position, p1 = new(drawArea.End.X, drawArea.Position.Y), p2 = drawArea.End, p3 = new(drawArea.Position.X, drawArea.End.Y);
        var cavityTop = new Color("18202c", alpha);
        var cavityBot = new Color("283446", alpha).Lerp(new Color(accent, alpha), 0.12f);
        canvas.DrawPolygon([p0, p1, p2, p3], [cavityTop, cavityTop, cavityBot, cavityBot]);
        canvas.DrawLine(p0 + new Vector2(8f, drawArea.Size.Y * 0.76f), p1 - new Vector2(8f, -drawArea.Size.Y * 0.12f),
            new Color(accent, 0.16f * alpha), 3f, true);

        if (portrait is not null)
        {
            var src = ComputeBustSourceRect(portrait, aperture, portrait.GetWidth() < portrait.GetHeight() ? .30f : .58f);
            var cleanPortrait = PreparePortraitTexture(portrait);
            canvas.DrawTextureRectRegion(cleanPortrait, drawArea, src, new Color(1, 1, 1, alpha));
            canvas.DrawRect(new Rect2(aperture.Position.X, aperture.Position.Y, aperture.Size.X, 11f), new Color("0c0f15", 0.34f * alpha));
            canvas.DrawRect(new Rect2(aperture.Position.X, aperture.End.Y - 14f, aperture.Size.X, 14f), new Color("0c0f15", 0.52f * alpha));
            canvas.DrawRect(new Rect2(aperture.Position.X, aperture.Position.Y, 5f, aperture.Size.Y), new Color("0c0f15", 0.24f * alpha));
            canvas.DrawRect(new Rect2(aperture.End.X - 5f, aperture.Position.Y, 5f, aperture.Size.Y), new Color("0c0f15", 0.24f * alpha));
        }
        else
        {
            Text(canvas, player ? "JOG" : "RIV", aperture, 28, new Color(accent, 0.85f * alpha));
        }

        if (portraitBezelTexture is not null)
        {
            if (!player)
            {
                canvas.DrawSetTransform(space.Point(new Vector2(box.End.X, box.Position.Y)), 0f, new Vector2(-space.Scale, space.Scale));
                canvas.DrawTextureRect(portraitBezelTexture, new Rect2(Vector2.Zero, box.Size), false, new Color(1, 1, 1, alpha));
                At(canvas, space);
            }
            else
            {
                canvas.DrawTextureRect(portraitBezelTexture, box, false, new Color(1, 1, 1, alpha));
            }
        }
        else
        {
            DrawBorder(canvas, box, new Color(Ink, alpha), 3f);
            DrawRivets(canvas, box, new Color(Paper, 0.78f * alpha), 4f);
        }

        var plate = new Rect2(box.Position.X + box.Size.X * .17f, box.End.Y - 29f, box.Size.X * .66f, 23f);
        DrawChamferPlate(canvas, plate, 4f, 4f, 4f, 4f,
            new Color(Ink, 0.94f * alpha), new Color(accent, 0.85f * alpha), new Color(Ink, alpha), 1.6f);
        string caption = player ? "ALIADO" : "RIVAL";
        Text(canvas, caption, plate, 18, new Color(Cream, alpha));
        At(canvas, space);
    }

    internal static void ActionSlotsPlate(CanvasItem canvas, Rect2 box, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        EnsureCustomUiFrames();
        var tint = new Color(1f, 1f, 1f, alpha);
        if (actionSlotsBarTexture is null)
        {
            canvas.DrawRect(box, new Color(IAPunkTheme.PlateDark, 0.94f * alpha));
            DrawBorder(canvas, box, new Color(IAPunkTheme.Player, alpha), 2.5f);
            return;
        }

        float srcW = actionSlotsBarTexture.GetWidth();
        float srcH = actionSlotsBarTexture.GetHeight();
        const float capSrcW = 128f;
        float capDstW = Math.Min(box.Size.X * 0.25f, box.Size.Y * (capSrcW / srcH));
        float midDstW = Math.Max(0f, box.Size.X - capDstW * 2f);

        canvas.DrawTextureRectRegion(actionSlotsBarTexture,
            new Rect2(box.Position.X, box.Position.Y, capDstW, box.Size.Y),
            new Rect2(0f, 0f, capSrcW, srcH), tint);

        if (midDstW > 1f)
        {
            canvas.DrawTextureRectRegion(actionSlotsBarTexture,
                new Rect2(box.Position.X + capDstW, box.Position.Y, midDstW, box.Size.Y),
                new Rect2(220f, 0f, 340f, srcH), tint);

            const float bracketSrcW = 166f;
            float bracketDstW = Math.Min(midDstW * 0.5f, box.Size.Y * (bracketSrcW / srcH));
            canvas.DrawTextureRectRegion(actionSlotsBarTexture,
                new Rect2(box.GetCenter().X - bracketDstW * 0.5f, box.Position.Y, bracketDstW, box.Size.Y),
                new Rect2(744f, 0f, bracketSrcW, srcH), tint);
        }

        canvas.DrawTextureRectRegion(actionSlotsBarTexture,
            new Rect2(box.End.X - capDstW, box.Position.Y, capDstW, box.Size.Y),
            new Rect2(srcW - capSrcW, 0f, capSrcW, srcH), tint);
    }

    private static string PassiveEmblem(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "P";
        var parts = name.Split([' ', '-', '—', '·'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2)
            return $"{char.ToUpperInvariant(parts[0][0])}{char.ToUpperInvariant(parts[1][0])}";
        return name.Length >= 2 ? name[..2].ToUpperInvariant() : name.ToUpperInvariant();
    }

    private static void DrawChamferPlate(CanvasItem canvas, Rect2 rect, float tl, float tr, float br, float bl,
        Color fill, Color innerBorder, Color outline, float outlineWidth = 2.2f)
    {
        float x0 = rect.Position.X, y0 = rect.Position.Y, x1 = rect.End.X, y1 = rect.End.Y;
        var pts = new List<Vector2>(8);
        if (tl > 0.5f) { pts.Add(new(x0, y0 + tl)); pts.Add(new(x0 + tl, y0)); } else pts.Add(new(x0, y0));
        if (tr > 0.5f) { pts.Add(new(x1 - tr, y0)); pts.Add(new(x1, y0 + tr)); } else pts.Add(new(x1, y0));
        if (br > 0.5f) { pts.Add(new(x1, y1 - br)); pts.Add(new(x1 - br, y1)); } else pts.Add(new(x1, y1));
        if (bl > 0.5f) { pts.Add(new(x0 + bl, y1)); pts.Add(new(x0, y1 - bl)); } else pts.Add(new(x0, y1));

        var poly = pts.ToArray();
        canvas.DrawColoredPolygon(poly, fill);
        var closed = new Vector2[poly.Length + 1];
        poly.CopyTo(closed, 0);
        closed[poly.Length] = poly[0];
        canvas.DrawPolyline(closed, outline, outlineWidth, true);
        if (innerBorder.A > 0.02f)
        {
            var topStart = tl > 0.5f ? new Vector2(x0 + tl + 1f, y0 + 2f) : new Vector2(x0 + 2f, y0 + 2f);
            var topEnd = tr > 0.5f ? new Vector2(x1 - tr - 1f, y0 + 2f) : new Vector2(x1 - 2f, y0 + 2f);
            canvas.DrawLine(topStart, topEnd, innerBorder, 1.4f, true);
        }
    }

    internal static void PassiveRack(CanvasItem canvas, bool player, string name, int count, float alpha)
    {
        if (alpha <= 0.005f) return;
        var slot = IAPunkHudSpace.PassiveSlot(0, player);
        var first = IAPunkHudSpace.PassiveSlot(player ? Math.Max(0, count - 1) : 0, player);
        var accent = player ? IAPunkTheme.Coral : IAPunkTheme.Rival;

        if (count == 0)
        {
            float tagW = 148f;
            float tagX = player ? first.Position.X - 6f : 1662f - tagW;
            float tagY = first.Position.Y - 34f;
            var tagRect = new Rect2(tagX, tagY, tagW, 34f);
            DrawChamferPlate(canvas, tagRect, 2f, 6f, 2f, 8f,
                new Color("161b23", 0.80f * alpha), new Color(IAPunkTheme.Steel, 0.60f * alpha), new Color(Ink, 0.90f * alpha), 1.8f);
            canvas.DrawRect(new Rect2(tagRect.Position.X + 2f, tagRect.Position.Y + 4f, 3.5f, tagRect.Size.Y - 8f), new Color(accent, 0.80f * alpha));
            Text(canvas, "SEM PASSIVAS", new Rect2(tagRect.Position.X + 10f, tagRect.Position.Y + 4f, tagW - 16f, 26f),
                14, new Color("a8b1be", 0.88f * alpha), HorizontalAlignment.Left);
            return;
        }

        var title = new Rect2(first.Position.X - 5, first.Position.Y - 38, first.Size.X + 10, 34);
        var rack = new Rect2(title.Position, new Vector2(title.Size.X, 38 + count * 82));
        DrawChamferPlate(canvas, rack, 6f, 6f, 8f, 6f,
            new Color("151a23", 0.92f * alpha), new Color(IAPunkTheme.Steel, 0.65f * alpha), new Color(Ink, alpha), 2.2f);
        DrawChamferPlate(canvas, title, 6f, 6f, 0f, 0f,
            new Color("202632", 0.98f * alpha), new Color(accent, 0.72f * alpha), new Color(Ink, alpha), 2f);
        canvas.DrawRect(new Rect2(title.Position.X + 5f, title.Position.Y + 2f, title.Size.X - 10f, 3.5f), new Color(accent, alpha));

        string shortName = name.Trim().Split(' ').LastOrDefault() ?? "";
        Text(canvas, player ? "ALIADO" : "RIVAL", new Rect2(title.Position.X + 4f, title.Position.Y + 5f, title.Size.X - 8f, 13f),
            12, new Color(accent, 0.95f * alpha));
        Text(canvas, shortName.ToUpperInvariant(), new Rect2(title.Position.X + 4f, title.Position.Y + 17f, title.Size.X - 8f, 16f),
            15, new Color(Cream, alpha));
    }

    internal static void PassiveSquareSlot(CanvasItem canvas, Rect2 box, int variant, CinemaPassiveData passive,
        bool hovered, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        EnsureCustomUiFrames();
        var frameTex = passiveSquareTextures[((variant % 3) + 3) % 3];
        if (frameTex is not null)
        {
            canvas.DrawTextureRect(frameTex, box, false, new Color(1f, 1f, 1f, alpha));
        }
        else
        {
            canvas.DrawRect(box, new Color(IAPunkTheme.PlateDark, 0.94f * alpha));
            DrawBorder(canvas, box, new Color(Ink, alpha), 2.5f);
        }

        var inner = box.Grow(-10f);
        canvas.DrawRect(inner, new Color("16181e", 0.88f * alpha));

        bool available = passive.State == "AVAILABLE";
        bool activated = passive.State == "ACTIVATED";
        bool rewardReady = !string.IsNullOrWhiteSpace(passive.RewardCardId);
        Color accent = passive.Actor == "enemy"
            ? IAPunkTheme.Rival
            : available || rewardReady
                ? IAPunkTheme.Amber
                : activated
                    ? new Color("8fe0a8")
                    : IAPunkTheme.Amber;

        if (hovered || available || rewardReady)
            DrawBorder(canvas, inner.Grow(-1f), new Color(accent, (hovered ? 1f : 0.85f) * alpha), hovered ? 2.5f : 1.8f);

        var iconRect = new Rect2(inner.Position.X + 3f, inner.Position.Y + 1f, inner.Size.X - 6f, inner.Size.Y - 24f);
        if (passive.Icon is not null)
        {
            var used = GetTextureMetrics(passive.Icon).UsedRect;
            var src = new Rect2(used.Position, used.Size);
            canvas.DrawRect(iconRect, new Color(Paper, alpha));
            canvas.DrawTextureRectRegion(passive.Icon, FitPreserveAspect(src.Size, iconRect), src, new Color(1f, 1f, 1f, alpha));
        }
        else
        {
            string label = available && passive.Manual ? passive.Name.ToUpperInvariant() : PassiveEmblem(passive.Name);
            Text(canvas, label, iconRect, 20, new Color(accent, alpha));
        }

        var badge = new Rect2(inner.Position.X + 2f, inner.End.Y - 23f, inner.Size.X - 4f, 19f);
        canvas.DrawRect(badge, new Color(Ink, 0.94f * alpha));
        string counter = rewardReady
            ? "+MÃO"
            : available && passive.Manual && passive.Actor == "player"
                ? "ATIVAR"
                : activated
                    ? "ATIVO"
                    : passive.Goal > 0
                        ? $"{passive.Progress}/{passive.Goal}"
                        : "PASSIVA";
        Text(canvas, counter, badge, 17, new Color(available || activated || rewardReady ? accent : Cream, alpha));

        float progress = Math.Clamp(passive.Progress / (float)Math.Max(1, passive.Goal), 0f, 1f);
        canvas.DrawRect(new Rect2(inner.Position.X, inner.End.Y, inner.Size.X, 5), new Color("404454", alpha));
        if (progress > 0f)
            canvas.DrawRect(new Rect2(inner.Position.X, inner.End.Y, inner.Size.X * progress, 5), new Color(accent, alpha));
    }

    internal static void RoundBadge(CanvasItem canvas, Rect2 box, int round, string phase, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        string sub = string.IsNullOrWhiteSpace(phase) ? "PLANEJAMENTO" : phase.Trim().ToUpperInvariant();
        Color accent = sub.Contains("COMBATE", StringComparison.Ordinal) ? IAPunkTheme.Coral
            : sub.Contains("FIM", StringComparison.Ordinal) ? IAPunkTheme.Steel
            : IAPunkTheme.Amber;

        DrawChamferPlate(canvas, box, 3f, 4f, 14f, 3f,
            new Color("191f28", 0.94f * alpha), new Color(IAPunkTheme.Steel, 0.78f * alpha), new Color(Ink, alpha), 2.4f);
        canvas.DrawRect(new Rect2(box.Position.X + 3f, box.Position.Y + 4f, 5f, box.Size.Y - 8f), new Color(accent, alpha));
        canvas.DrawCircle(new Vector2(box.End.X - 10f, box.Position.Y + 10f), 2.6f, new Color(IAPunkTheme.Steel, 0.85f * alpha), true, -1, true);

        Text(canvas, $"RODADA {Math.Max(1, round):00}",
            new Rect2(box.Position.X + 14f, box.Position.Y + 5f, box.Size.X - 30f, 24f),
            20, new Color(Cream, alpha), HorizontalAlignment.Left);
        Text(canvas, sub,
            new Rect2(box.Position.X + 14f, box.Position.Y + 30f, box.Size.X - 30f, 17f),
            13, new Color(accent, 0.94f * alpha), HorizontalAlignment.Left);
    }

    internal static void RivalIntentBadge(CanvasItem canvas, Rect2 box, int rivalCount, int unmatched, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        DrawChamferPlate(canvas, box, 3f, 2f, 2f, 12f,
            new Color("191d27", 0.94f * alpha), new Color(IAPunkTheme.Steel, 0.72f * alpha), new Color(Ink, alpha), 2.2f);
        canvas.DrawRect(new Rect2(box.End.X - 5f, box.Position.Y + 3f, 4f, box.Size.Y - 6f), new Color(IAPunkTheme.Rival, 0.9f * alpha));

        string title = rivalCount == 1 ? "RIVAL · 1 AÇÃO" : $"RIVAL · {rivalCount} AÇÕES";
        string status = rivalCount == 0 ? "SEM AÇÃO"
            : unmatched > 0 ? $"{unmatched} SEM PAR"
            : rivalCount == 1 ? "1 PAR" : $"{rivalCount} PARES";
        Color statusCol = rivalCount == 0 ? new Color("aab3c0", alpha)
            : unmatched > 0 ? new Color(IAPunkTheme.Amber, alpha)
            : new Color(IAPunkTheme.Cyan, alpha);

        Vector2 dotPos = new(box.Position.X + 13f, box.Position.Y + 46f);
        canvas.DrawCircle(dotPos, 3.6f, statusCol, true, -1, true);
        Text(canvas, title, new Rect2(box.Position.X + 10f, box.Position.Y + 7f, box.Size.X - 20f, 21f), 15, new Color(IAPunkTheme.Rival, alpha), HorizontalAlignment.Left);
        Text(canvas, status, new Rect2(box.Position.X + 22f, box.Position.Y + 32f, box.Size.X - 32f, 27f), 20, statusCol, HorizontalAlignment.Left);
    }

    internal static void ResultBanner(CanvasItem canvas, Rect2 box, string phase, int round, float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        bool won = phase == "Won";
        bool lost = phase == "Lost";
        Color accent = won ? IAPunkTheme.Amber : lost ? IAPunkTheme.Coral : IAPunkTheme.Steel;
        Color edgeCol = won ? new Color(IAPunkTheme.Amber, alpha) : lost ? new Color(IAPunkTheme.Rival, 0.85f * alpha) : new Color(IAPunkTheme.Steel, alpha);
        Color fillCol = won ? new Color("1b2029", 0.96f * alpha) : lost ? new Color("181921", 0.97f * alpha) : new Color("1a1e26", 0.96f * alpha);

        var shadow = new Rect2(box.Position + new Vector2(0f, 6f), box.Size);
        DrawChamferPlate(canvas, shadow, 12f, 12f, 12f, 12f, new Color("07090e", 0.52f * alpha), Colors.Transparent, Colors.Transparent, 0f);
        DrawChamferPlate(canvas, box, 12f, 12f, 12f, 12f, fillCol, edgeCol, new Color(Ink, alpha), 3.2f);
        DrawBorder(canvas, box.Grow(-4f), new Color(accent, 0.45f * alpha), 1.4f);

        // End trim accent bars inside the result banner
        canvas.DrawRect(new Rect2(box.Position.X + 12f, box.Position.Y + 14f, 6f, box.Size.Y - 28f), new Color(accent, 0.92f * alpha));
        canvas.DrawRect(new Rect2(box.End.X - 18f, box.Position.Y + 14f, 6f, box.Size.Y - 28f), new Color(accent, 0.92f * alpha));

        string headline = won ? "VITÓRIA" : lost ? "DERROTA" : "FIM DO DUELO";
        string sub = $"DUELO ENCERRADO  ·  RODADA {Math.Max(1, round):00}";
        var titleRect = new Rect2(box.Position.X + 24f, box.Position.Y + 8f, box.Size.X - 48f, 60f);
        Text(canvas, headline, new Rect2(titleRect.Position + new Vector2(0f, 2.5f), titleRect.Size), 50, new Color(Ink, 0.92f * alpha));
        Text(canvas, headline, titleRect, 50, new Color(Cream, alpha));
        Text(canvas, sub, new Rect2(box.Position.X + 24f, box.End.Y - 30f, box.Size.X - 48f, 20f), 14, new Color(accent, 0.92f * alpha));
    }

    internal static (Rect2 PlayerCardRect, Rect2 EnemyCardRect, Rect2 PlayerCoinRect, Rect2 EnemyCoinRect) ConnectedClashHeader(
        CanvasItem canvas,
        IAPunkHudSpace space,
        CinemaHudData data,
        string clashTitle,
        string clashResult,
        string clashValues,
        string phaseLabel,
        CinematicHudDirector director,
        float speed,
        float enter,
        float arrival,
        bool reduced,
        float alpha)
    {
        var pCardBox = IAPunkHudSpace.ClashPlayerCardRect;
        var coreBox = IAPunkHudSpace.ClashConsoleRect;
        var eCardBox = IAPunkHudSpace.ClashEnemyCardRect;

        if (alpha <= 0.005f)
            return (space.Rect(pCardBox), space.Rect(eCardBox), space.Rect(new Rect2(768, 184, 34, 34)), space.Rect(new Rect2(870, 184, 34, 34)));

        At(canvas, space);

        var pCard = data.PlayerCard;
        var eCard = data.EnemyCard;
        float progress = reduced ? 1 : Math.Min(enter, arrival);
        float travel = 1 - Mathf.SmoothStep(.02f, .71f, progress);
        float snap = reduced ? 0 : MathF.Sin(MathF.PI * Mathf.SmoothStep(.64f, .98f, progress));
        float reveal = reduced || director.FinalScore.HasValue ? 0 : 1 - Mathf.SmoothStep(0, .15f, director.RevealAge);
        bool playerWon = clashResult == "VENCEU", enemyWon = clashResult == "RIVAL";
        float shift = 224 * travel - 9 * snap;
        float pitch = 21 * travel - 11 * MathF.Sin(MathF.PI * travel);
        pCardBox.Position += new Vector2(-shift, pitch);
        eCardBox.Position += new Vector2(shift, pitch);
        var panel = AttackPanel.Value;
        if (pCard != null) CardLatch(canvas, pCardBox, true, progress, reduced, false);
        if (eCard != null) CardLatch(canvas, eCardBox, false, progress, reduced, false);

        void DrawActive(CinemaCardData? card, Rect2 box, bool player)
        {
            if (card == null) return;
            float dir = player ? -1 : 1;
            float fade = Mathf.SmoothStep(0, .23f, progress);
            bool win = player ? playerWon : enemyWon;
            Card(canvas, space, box, card.SlotIndex, card.Name, card.CoinCount, true, false,
                card.CurrentPower, card.Coins, alpha * fade, rivalAccent: !player, style: card.Visual, skillArt: card.Art,
                rotation: dir * (.135f * travel - .022f * snap),
                scaleBoost: 1 - .19f * travel + .042f * snap + (win ? .045f * reveal : 0),
                shadowAlpha: .45f * travel, powerPulse: reveal);
            At(canvas, space);
        }
        DrawActive(pCard,pCardBox,true);
        DrawActive(eCard,eCardBox,false);

        if (panel != null)
        {
            var coins = IndustrialConsole(canvas, space, panel, data, clashTitle, clashResult, clashValues,
                phaseLabel, director, speed, reveal, reduced);
            if (pCard != null) CardLatch(canvas, pCardBox, true, progress, reduced, true);
            if (eCard != null) CardLatch(canvas, eCardBox, false, progress, reduced, true);
            return (space.Rect(pCardBox), space.Rect(eCardBox), coins.Player, coins.Enemy);
        }

        // The intact Oficina plate contains a drum on each side of the comparison.
        var plate = new IAPunkHudSpace(space.Point(coreBox.Position - new Vector2(589, 13)), space.Scale);
        At(canvas, plate);
        Paint(canvas, Clash, alpha);
        canvas.DrawRect(new Rect2(725, 37, 232, 44), new Color("292c32", alpha));
        Text(canvas, clashTitle, new Rect2(729, 37, 224, 43), 37, new Color(Cream, alpha));
        Color accent = playerWon ? IAPunkTheme.Amber : enemyWon ? IAPunkTheme.Rival :
            clashResult == "EMPATE" ? IAPunkTheme.Cyan : Paper;
        var screen = new Rect2(772, 100, 136, 108);
        canvas.DrawRect(screen.Grow(4), new Color(Ink, alpha));
        canvas.DrawRect(screen, new Color("191c22", alpha));
        canvas.DrawRect(new Rect2(772, 100, 136, 41), new Color(accent, alpha));
        Text(canvas, clashResult, new Rect2(776, 100, 128, 41), 32, new Color(Ink, alpha));
        // Show the delivered value immediately, including the frame frozen by step mode.
        Text(canvas, clashValues, new Rect2(775, 141 - 4 * reveal, 130, 65),
            (int)(47 + 9 * reveal), new Color(Cream.Lerp(accent, reveal), alpha));
        DrawBorder(canvas, screen, new Color(accent, alpha), 3 + 3 * reveal);
        var pCoin = ClashCoin(canvas, plate, true, data.PlayerCoin, director, speed, playerWon, alpha, reduced);
        var eCoin = ClashCoin(canvas, plate, false, data.EnemyCoin, director, speed, enemyWon, alpha, reduced);
        At(canvas, space);
        return (space.Rect(pCardBox), space.Rect(eCardBox), pCoin, eCoin);
    }

    private static void DrawBorder(CanvasItem canvas, Rect2 rect, Color color, float thickness)
    {
        Vector2 tl = rect.Position;
        Vector2 tr = new(rect.End.X, rect.Position.Y);
        Vector2 br = rect.End;
        Vector2 bl = new(rect.Position.X, rect.End.Y);
        canvas.DrawPolyline([tl, tr, br, bl, tl], color, thickness, true);
    }

    private static void DrawRivets(CanvasItem canvas, Rect2 rect, Color color, float inset)
    {
        float r = 2.6f;
        canvas.DrawCircle(new Vector2(rect.Position.X + inset, rect.Position.Y + inset), r, color, true, -1, true);
        canvas.DrawCircle(new Vector2(rect.End.X - inset, rect.Position.Y + inset), r, color, true, -1, true);
        canvas.DrawCircle(new Vector2(rect.Position.X + inset, rect.End.Y - inset), r, color, true, -1, true);
        canvas.DrawCircle(new Vector2(rect.End.X - inset, rect.End.Y - inset), r, color, true, -1, true);
    }

    private static Color ParseHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try { return new Color(hex.Trim()); }
        catch { return fallback; }
    }

    private static Texture2D? LoadCardTexture(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        return LoadPortrait(path);
    }

    private static float Hash01(int seed, int idx)
    {
        uint x = (uint)(seed * 747796405 + idx * 2891336453 + 1013904223);
        x = ((x >> 16) ^ x) * 0x45d9f3bu;
        x = ((x >> 16) ^ x) * 0x45d9f3bu;
        x ^= x >> 16;
        return (x & 0x00FFFFFFu) / (float)0x01000000u;
    }

    private static Rect2 FitPreserveAspect(Vector2 srcSize, Rect2 dstBox)
    {
        float sx = dstBox.Size.X / Math.Max(1f, srcSize.X);
        float sy = dstBox.Size.Y / Math.Max(1f, srcSize.Y);
        float s = Math.Min(sx, sy);
        Vector2 fitted = srcSize * s;
        return new Rect2(dstBox.GetCenter() - fitted * 0.5f, fitted);
    }

    private static Color FramePresetTint(CardVisualStyle? style, bool rivalAccent, bool passiveAccent)
    {
        if (style is null) return Colors.White;
        return style.FramePreset switch
        {
            "coral_plate" => new Color("F08A72"),
            "hazard_steel" => new Color("C9CDD4"),
            "cyan_plate" => new Color("8BD8EC"),
            "aged_bone" => new Color("DCCBA8"),
            "custom_border" => ParseHex(style.BorderTintHex, Colors.White),
            _ => Colors.White
        };
    }

    // Use one authored attack pose throughout the hand, socket and clash.
    private static void DrawSkillPose(CanvasItem canvas, Texture2D texture, Rect2 well, Color accent, float alpha)
    {
        var (bounds, headCenterX, _) = GetTextureMetrics(texture);
        var rawBounds = new Rect2(bounds.Position, bounds.Size);
        if (!rawBounds.HasArea()) return;
        float wellRatio = well.Size.X / Math.Max(1f, well.Size.Y);
        float maxHeroHeight = rawBounds.Size.Y * 0.56f;
        float height = Math.Min(maxHeroHeight, rawBounds.Size.X / Math.Max(0.1f, wellRatio));
        float width = Math.Min(rawBounds.Size.X, height * wellRatio);
        float maxX = Math.Max(bounds.Position.X, bounds.End.X - width);
        float cropX = Math.Clamp(headCenterX - width * 0.5f, bounds.Position.X, maxX);
        float cropY = bounds.Position.Y + Math.Max(0f, (rawBounds.Size.Y - height) * 0.08f);
        var source = new Rect2(cropX, cropY, width, height);
        canvas.DrawRect(well, new Color("151923", alpha));
        for (int k = 0; k < 6; k++)
        {
            float x = well.Position.X + well.Size.X * (.04f + k * .15f);
            canvas.DrawLine(new Vector2(x, well.End.Y - 2), new Vector2(x + well.Size.X * .15f, well.Position.Y + 2),
                new Color(accent, alpha * (.09f + .035f * k)), k % 2 == 0 ? 3 : 6, true);
        }
        canvas.DrawTextureRectRegion(texture, well, source, new Color(1, 1, 1, alpha));
    }

    internal static void Card(CanvasItem canvas, IAPunkHudSpace space, Rect2 target, int number, string name,
        int coins, bool selected, bool focused, int? power = null, CinemaCoinData[]? faces = null,
        float alpha = 1f, bool rivalAccent = false, bool passiveAccent = false,
        CardVisualStyle? style = null, Texture2D? skillArt = null,
        float rotation = 0f, float scaleBoost = 1f, float shadowAlpha = 0f, float powerPulse = 0f)
    {
        if (alpha <= 0.005f) return;

        Vector2 targetCenter = target.GetCenter();
        Vector2 scale = target.Size / new Vector2(242f, 235f) * scaleBoost;

        void SetCardTransform(Vector2 cardPos, Vector2 cardScale)
        {
            if (MathF.Abs(rotation) < 0.0005f && MathF.Abs(scaleBoost - 1f) < 0.0005f)
            {
                canvas.DrawSetTransform(space.Point(cardPos), 0f, cardScale * space.Scale);
                return;
            }
            Vector2 offsetFromCenter = (cardPos - targetCenter) * scaleBoost;
            Vector2 rotatedOffset = offsetFromCenter.Rotated(rotation);
            canvas.DrawSetTransform(space.Point(targetCenter + rotatedOffset), rotation, cardScale * space.Scale);
        }

        if (shadowAlpha > 0.01f)
        {
            SetCardTransform(target.Position + new Vector2(6f, 10f), scale);
            canvas.DrawRect(new Rect2(0, 0, 242, 235), new Color("0b0d12", shadowAlpha * alpha));
        }

        SetCardTransform(target.Position, scale);
        if (selected || focused)
        {
            Vector2 selScale = (target.Size + new Vector2(10f, 8f)) / new Vector2(258f, 251f) * scaleBoost;
            SetCardTransform(target.Position - new Vector2(5f, 4f), selScale);
            Paint(canvas, SelectedPlate, (selected ? 1f : 0.82f) * alpha);
            SetCardTransform(target.Position, scale);
        }

        Color plateTint = FramePresetTint(style, rivalAccent, passiveAccent);
        if (Atlas is { } atlas)
        {
            canvas.DrawPolygon(CardPlate.Points, new[] { new Color(plateTint, alpha) }, CardPlate.Uvs, atlas);
        }

        bool defaultStyle = style?.IsDefault() == true;
        Color accentBar = style is not null && !defaultStyle
            ? ParseHex(style.AccentHex, IAPunkTheme.Amber)
            : rivalAccent
                ? IAPunkTheme.Rival
                : passiveAccent
                    ? new Color("58c4b8")
                    : IAPunkTheme.Amber;

        if (rivalAccent || passiveAccent || (style is not null && style.FramePreset != "default"))
            canvas.DrawRect(new Rect2(61, 14, 143, 5), new Color(accentBar, 0.92f * alpha));

        var customBorder = LoadCardTexture(style?.BorderTexturePath);
        if (customBorder is not null)
        {
            Color borderTint = ParseHex(style?.BorderTintHex, Colors.White);
            float thick = Math.Clamp(style?.BorderThickness ?? 1f, 0.5f, 2f);
            float pad = (thick - 1f) * 6f;
            var borderRect = new Rect2(4f - pad, 4f - pad, 234f + pad * 2f, 227f + pad * 2f);
            canvas.DrawTextureRect(customBorder, borderRect, false, new Color(borderTint, alpha));
        }

        // Central well (custom background color + optional custom art / skill sprite or glyph)
        var well = new Rect2(21, 70, 199, 89);
        Color wellBg = style is not null ? ParseHex(style.BackgroundHex, Face) : Face;
        canvas.DrawRect(well, new Color(wellBg, alpha));

        Texture2D? artTex = LoadCardTexture(style?.ArtTexturePath) ?? (style?.UseSkillSpriteArt == true ? skillArt : null);
        if (artTex is not null)
        {
            var fittedArt = FitPreserveAspect(artTex.GetSize(), well.Grow(-4f));
            canvas.DrawTextureRect(artTex, fittedArt, false, new Color(1f, 1f, 1f, alpha));
        }
        else if (skillArt is not null && defaultStyle)
        {
            DrawSkillPose(canvas, skillArt, well, accentBar, alpha);
        }
        else if (coins > 0)
        {
            Patch(canvas, well, Glyphs[Math.Max(0, number - 1) % Glyphs.Length], alpha);
        }

        // Title bar (with customizable offset/scale/color)
        float tScale = style?.TitleScale ?? 1.0f;
        Vector2 tShift = new(style?.TitleX ?? 0f, style?.TitleY ?? 0f);
        Color titleCol = style is not null ? ParseHex(style.TitleColorHex, Ink) : Ink;
        var label = new Rect2(68f + tShift.X, 24f + tShift.Y, 137f * tScale, 32f * tScale);
        canvas.DrawRect(label, new Color(Paper, alpha));
        Text(canvas, name.ToUpperInvariant(), label, Math.Clamp((int)MathF.Round(30 * tScale), 14, 44), new Color(titleCol, alpha));

        // Slot number badge (with visibility/offset/scale/color)
        bool showSlotNum = style?.SlotNumberVisible ?? true;
        if (showSlotNum)
        {
            float nScale = style?.SlotNumberScale ?? 1.0f;
            Vector2 nShift = new(style?.SlotNumberX ?? 0f, style?.SlotNumberY ?? 0f);
            Color numCol = style is not null ? ParseHex(style.SlotNumberColorHex, Ink) : Ink;
            var stamp = new Rect2(8f + nShift.X, 9f + nShift.Y, 46f * nScale, 32f * nScale);
            Color stampColor = selected
                ? (rivalAccent ? IAPunkTheme.Rival : passiveAccent ? new Color("58c4b8") : accentBar)
                : passiveAccent ? new Color("8fe0d4") : Paper;
            canvas.DrawRect(stamp, new Color(stampColor, alpha));
            DrawBorder(canvas, stamp, new Color(Ink, 0.9f * alpha), 1.5f);
            Text(canvas, number.ToString("00"), stamp, Math.Clamp((int)MathF.Round(27 * nScale), 14, 46), new Color(numCol, alpha));
        }

        // Power badge (with visibility/offset/scale/colors)
        bool showPower = style?.PowerVisible ?? true;
        bool splitFooter = !passiveAccent && power.HasValue && defaultStyle && coins <= 3;
        if (passiveAccent)
        {
            canvas.DrawRect(new Rect2(25, 125, 190, 28), new Color("16262a", 0.94f * alpha));
            Text(canvas, "PASSIVA · LATERAL", new Rect2(28, 124, 184, 28), 18, new Color("8fe0d4", alpha));
        }
        else if (power.HasValue && showPower)
        {
            float pScale = style?.PowerScale ?? 1.0f;
            Vector2 pShift = new(style?.PowerX ?? 0f, style?.PowerY ?? 0f);
            Color pBg = style is not null ? ParseHex(style.PowerBgHex, new Color("1d1e1f")) : new Color("1d1e1f");
            Color pTxt = style is not null ? ParseHex(style.PowerTextHex, Cream) : Cream;
            var pBox = splitFooter ? new Rect2(126, 175, 93, 36)
                : new Rect2(139f + pShift.X, 125f + pShift.Y, 78f * pScale, 28f * pScale);
            if (powerPulse > 0 && defaultStyle)
            {
                pBox.Position -= new Vector2(0, 6 * powerPulse);
                canvas.DrawRect(pBox.Grow(3), new Color(accentBar, powerPulse * alpha));
            }
            canvas.DrawRect(pBox, new Color(pBg, 0.96f * alpha));
            DrawBorder(canvas, pBox, new Color(accentBar, 0.85f * alpha), 1.5f);
            Text(canvas, $"PODER {power}", pBox.Grow(-2f), Math.Clamp((int)MathF.Round((splitFooter ? 23 : 19) * pScale), 12, 34), new Color(pTxt, alpha));
        }

        // Coin pip row (with offset/scale)
        float cScale = style?.CoinsScale ?? 1.0f;
        Vector2 cShift = new(style?.CoinsX ?? 0f, style?.CoinsY ?? 0f);
        var tokenRow = splitFooter ? new Rect2(20, 172, 104, 43)
            : new Rect2(25f + cShift.X, 172f + cShift.Y, 190f * cScale, 43f * cScale);
        canvas.DrawRect(tokenRow, new Color(passiveAccent ? new Color("1c2e33") : Paper, alpha));
        if (passiveAccent)
        {
            Text(canvas, coins > 0 ? $"SPRITES ({coins}M)" : "CRIAR NA LATERAL", tokenRow, 17, new Color("8fe0d4", alpha));
            At(canvas, space);
            return;
        }
        float step = Math.Min(44f * cScale, tokenRow.Size.X / Math.Max(1, coins));
        float size = Math.Min(36f * cScale, step - 4f);
        float centerX = tokenRow.GetCenter().X;
        float centerY = tokenRow.GetCenter().Y;
        Span<Vector2> tokenPoints = stackalloc Vector2[Circle.Length];
        Span<Color> tokenTint = stackalloc Color[1];
        for (int i = 0; i < coins && size > 1; i++)
        {
            var center = new Vector2(centerX + (i - (coins - 1) / 2f) * step, centerY);
            var pip = new Rect2(center - Vector2.One * size / 2f, Vector2.One * size);
            var face = faces?.FirstOrDefault(f => f.Index == i + 1);
            if (face?.Heads is bool heads && !face.Spinning)
            {
                var part = heads ? Heads : Tails;
                float r = size / 102f;
                for (int j = 0; j < tokenPoints.Length; j++)
                    tokenPoints[j] = center + part.Points[j] * r;
                tokenTint[0] = new Color(heads ? "ffda83" : "add3f3", alpha);
                canvas.DrawPolygon(tokenPoints, tokenTint, part.Uvs, Atlas);
            }
            else
            {
                Patch(canvas, pip, new Rect2(231, 863, 38, 38), alpha);
            }
            if (face?.Destroyed == true)
                canvas.DrawLine(center - new Vector2(size * .27f, -size * .27f), center + new Vector2(size * .27f, -size * .27f), new Color(IAPunkTheme.Player, alpha), 3, true);
        }
        At(canvas, space);
    }

    internal static void DrawSocketChamberChassis(
        CanvasItem canvas,
        IAPunkHudSpace space,
        int actionLimit,
        int filledCount,
        bool dragActive,
        float time,
        float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        int count = Math.Clamp(actionLimit, 1, 4);
        var first = IAPunkHudSpace.ActionSocketRect(0, count);
        var last = IAPunkHudSpace.ActionSocketRect(count - 1, count);
        float left = first.Position.X;
        float right = last.End.X;
        float spanW = right - left;
        float cx = (left + right) * 0.5f;

        At(canvas, space);

        // Ground shadow anchoring the tactical sockets on the arena floor
        var shadowPoly = new Vector2[]
        {
            new(left - 18f, first.End.Y - 12f),
            new(right + 18f, first.End.Y - 12f),
            new(right + 30f, first.End.Y + 14f),
            new(left - 30f, first.End.Y + 14f)
        };
        canvas.DrawColoredPolygon(shadowPoly, new Color("07090e", 0.58f * alpha));

        // Beveled tactical header bar above the sockets
        float headW = Math.Max(268f, spanW + 14f);
        var head = new Rect2(cx - headW * 0.5f, first.Position.Y - 38f, headW, 30f);
        var headPoly = new Vector2[]
        {
            new(head.Position.X + 8f, head.Position.Y),
            new(head.End.X - 8f, head.Position.Y),
            new(head.End.X, head.Position.Y + 8f),
            new(head.End.X, head.End.Y),
            new(head.Position.X, head.End.Y),
            new(head.Position.X, head.Position.Y + 8f)
        };
        canvas.DrawColoredPolygon(headPoly, new Color("141822", 0.94f * alpha));
        canvas.DrawPolyline([headPoly[0], headPoly[1], headPoly[2], headPoly[3], headPoly[4], headPoly[5], headPoly[0]],
            new Color(filledCount > 0 ? IAPunkTheme.Amber : Ink, alpha), 2.2f, true);
        canvas.DrawLine(new Vector2(headPoly[0].X + 4f, headPoly[0].Y + 2f), new Vector2(headPoly[1].X - 4f, headPoly[1].Y + 2f),
            new Color(IAPunkTheme.Steel, 0.55f * alpha), 1.3f, true);

        // Left & right hazard trim bars
        canvas.DrawRect(new Rect2(head.Position.X + 8f, head.Position.Y + 4f, 6f, head.Size.Y - 8f),
            new Color(dragActive ? IAPunkTheme.Cyan : IAPunkTheme.Amber, alpha));

        string headerTitle = dragActive
            ? "SOLTE PARA ENCAIXAR"
            : filledCount >= count
                ? $"SEQUÊNCIA ARMADA · {filledCount}/{count}"
                : $"SEQUÊNCIA DE AÇÃO · {filledCount}/{count}";
        Text(canvas, headerTitle, new Rect2(head.Position.X + 18f, head.Position.Y + 1f, headW - 86f, head.Size.Y - 2f),
            17, new Color(Cream, 0.95f * alpha), HorizontalAlignment.Left);

        // LED dots on right side of header bar showing armed slots
        for (int i = 0; i < count; i++)
        {
            bool lit = i < filledCount;
            Vector2 ledCenter = new(head.End.X - 16f - (count - 1 - i) * 14f, head.GetCenter().Y);
            canvas.DrawCircle(ledCenter, 5.2f, new Color(Ink, alpha), true, -1, true);
            canvas.DrawCircle(ledCenter, 3.8f,
                lit ? new Color(IAPunkTheme.Cyan, alpha) : new Color("353b47", alpha), true, -1, true);
        }

        // Mechanical link bridges between adjacent squares (Round 2+)
        for (int i = 0; i < count - 1; i++)
        {
            var a = IAPunkHudSpace.ActionSocketRect(i, count);
            var b = IAPunkHudSpace.ActionSocketRect(i + 1, count);
            bool linkLit = i < filledCount - 1;
            DrawSocketLinkBridge(canvas, a.End.X - 4f, b.Position.X + 4f, a.GetCenter().Y, linkLit, dragActive, time, alpha);
        }
    }

    private static void DrawSocketLinkBridge(
        CanvasItem canvas,
        float x1,
        float x2,
        float cy,
        bool lit,
        bool dragActive,
        float time,
        float alpha)
    {
        float left = Math.Min(x1, x2);
        float w = Math.Max(10f, Math.Abs(x2 - x1));
        var outer = new Rect2(left, cy - 16f, w, 32f);
        canvas.DrawRect(outer, new Color("161a23", 0.96f * alpha));
        DrawBorder(canvas, outer, new Color(Ink, alpha), 2.5f);

        var conduit = new Rect2(left + 2f, cy - 5f, w - 4f, 10f);
        float pulse = 0.65f + 0.35f * MathF.Sin(time * 6f);
        Color conduitCol = lit
            ? new Color(IAPunkTheme.Amber, alpha)
            : dragActive
                ? new Color(IAPunkTheme.Cyan, 0.55f * pulse * alpha)
                : new Color("323946", alpha);
        canvas.DrawRect(conduit, conduitCol);
        canvas.DrawCircle(new Vector2(left + 5f, cy - 10f), 2.3f, new Color(Paper, 0.7f * alpha), true, -1, true);
        canvas.DrawCircle(new Vector2(left + w - 5f, cy - 10f), 2.3f, new Color(Paper, 0.7f * alpha), true, -1, true);
        canvas.DrawCircle(new Vector2(left + 5f, cy + 10f), 2.3f, new Color(Paper, 0.7f * alpha), true, -1, true);
        canvas.DrawCircle(new Vector2(left + w - 5f, cy + 10f), 2.3f, new Color(Paper, 0.7f * alpha), true, -1, true);

        // Directional flow chevron pointing left -> right (order of attack)
        float mx = (left + w * 0.5f);
        Color chevCol = lit ? Ink : new Color(Paper, 0.7f * alpha);
        canvas.DrawPolyline([new(mx - 4f, cy - 5f), new(mx + 3f, cy), new(mx - 4f, cy + 5f)], chevCol, 2.2f, true);
    }

    internal static void ActionSocketSquare(
        CanvasItem canvas,
        IAPunkHudSpace space,
        Rect2 box,
        int slotIndex,
        IAPunkHandCard? slottedCard,
        bool hovered,
        bool dragActive,
        bool dropTarget,
        float snapAnimT,
        float time,
        float alpha = 1f)
    {
        if (alpha <= 0.005f) return;
        EnsureCustomUiFrames();

        float bounceScale = dropTarget
            ? 1.07f
            : 1f + MathF.Sin(snapAnimT * MathF.PI * 1.35f) * 0.16f * snapAnimT;
        float recoilY = snapAnimT * 6f;
        Vector2 center = box.GetCenter() + new Vector2(0f, recoilY);
        Vector2 scaledSize = box.Size * bounceScale;
        Rect2 drawBox = new(center - scaledSize * 0.5f, scaledSize);

        At(canvas, space);

        // Energy aura behind socket when dragging, targeting, or armed
        if (dropTarget || slottedCard is not null || dragActive)
        {
            float auraAlpha = dropTarget
                ? 0.44f
                : slottedCard is not null
                    ? 0.24f
                    : (0.14f + 0.12f * MathF.Sin(time * 6.5f));
            Color auraCol = dropTarget
                ? IAPunkTheme.Cyan
                : slottedCard is not null
                    ? IAPunkTheme.Amber
                    : IAPunkTheme.Amber;
            canvas.DrawRect(drawBox.Grow(dropTarget ? 9f : 5f), new Color(auraCol, auraAlpha * alpha));
        }

        // Heavy floor drop shadow
        canvas.DrawRect(new Rect2(drawBox.Position + new Vector2(5f, 8f), drawBox.Size), new Color("080a0f", 0.62f * alpha));

        var inner = drawBox.Grow(-17f);
        Color cavityBg = slottedCard?.Visual is { } vis
            ? ParseHex(vis.BackgroundHex, new Color("141822"))
            : new Color("12161f");
        canvas.DrawRect(inner, new Color(cavityBg, 0.97f * alpha));

        // Subtle tactical grid inside cavity
        Color gridCol = new Color("273041", 0.45f * alpha);
        for (int g = 1; g <= 3; g++)
        {
            float gx = inner.Position.X + inner.Size.X * (g / 4f);
            float gy = inner.Position.Y + inner.Size.Y * (g / 4f);
            canvas.DrawLine(new(gx, inner.Position.Y), new(gx, inner.End.Y), gridCol, 1f);
            canvas.DrawLine(new(inner.Position.X, gy), new(inner.End.X, gy), gridCol, 1f);
        }

        // Content inside cavity BEFORE armored bezel overlay so Nano Banana frame physically overlaps edges
        if (slottedCard is null)
        {
            // Pulsing corner brackets & central reticle
            float pulse = 0.50f + 0.45f * MathF.Sin(time * 7f);
            float bracket = dragActive ? 16f : 11f;
            float inset = dragActive ? -2f - 3f * MathF.Sin(time * 7f) : 4f;
            var rArea = inner.Grow(-inset);
            Color bCol = dropTarget
                ? new Color(IAPunkTheme.Cyan, alpha)
                : dragActive
                    ? new Color(IAPunkTheme.Amber, (0.55f + 0.40f * pulse) * alpha)
                    : new Color(Paper, 0.28f * alpha);
            canvas.DrawPolyline([rArea.Position + new Vector2(0, bracket), rArea.Position, rArea.Position + new Vector2(bracket, 0)], bCol, dropTarget ? 3f : 2f, true);
            canvas.DrawPolyline([new(rArea.End.X - bracket, rArea.Position.Y), new(rArea.End.X, rArea.Position.Y), new(rArea.End.X, rArea.Position.Y + bracket)], bCol, dropTarget ? 3f : 2f, true);
            canvas.DrawPolyline([new(rArea.Position.X, rArea.End.Y - bracket), new(rArea.Position.X, rArea.End.Y), new(rArea.Position.X + bracket, rArea.End.Y)], bCol, dropTarget ? 3f : 2f, true);
            canvas.DrawPolyline([new(rArea.End.X - bracket, rArea.End.Y), rArea.End, new(rArea.End.X, rArea.End.Y - bracket)], bCol, dropTarget ? 3f : 2f, true);

            Vector2 c = inner.GetCenter();
            float retR = dropTarget ? 22f : 17f;
            canvas.DrawCircle(c, retR, new Color(dropTarget ? IAPunkTheme.Cyan : IAPunkTheme.Amber, (dropTarget ? 0.55f : dragActive ? 0.35f : 0.14f) * alpha), false, 1.6f, true);
            canvas.DrawLine(new(c.X - retR - 5f, c.Y), new(c.X - retR + 4f, c.Y), bCol, 1.8f);
            canvas.DrawLine(new(c.X + retR - 4f, c.Y), new(c.X + retR + 5f, c.Y), bCol, 1.8f);

            Text(canvas, dropTarget ? "SOLTAR" : dragActive ? "ENCAIXAR" : "+",
                new Rect2(inner.Position.X + 4f, c.Y - 11f, inner.Size.X - 8f, 22f),
                dragActive ? 15 : 32, new Color(dropTarget ? IAPunkTheme.Cyan : Cream, (dropTarget ? 1f : dragActive ? 0.92f : 0.62f) * alpha));
        }
        else
        {
            // Slotted card art inside cavity
            var artBox = new Rect2(inner.Position.X + 6f, inner.Position.Y + 12f, inner.Size.X - 12f, inner.Size.Y - 40f);
            Texture2D? art = LoadCardTexture(slottedCard.Visual?.ArtTexturePath) ?? (slottedCard.Visual?.UseSkillSpriteArt == true ? slottedCard.SkillArt : null);
            if (art is not null)
                canvas.DrawTextureRect(art, FitPreserveAspect(art.GetSize(), artBox), false, new Color(1f, 1f, 1f, alpha));
            else if (slottedCard.SkillArt is { } sprite && slottedCard.Visual?.IsDefault() == true)
                DrawSkillPose(canvas, sprite, artBox, IAPunkTheme.Amber, alpha);
            else
                Patch(canvas, artBox, Glyphs[Math.Max(0, slottedCard.SlotOrder - 1) % Glyphs.Length], 0.96f * alpha);

            // Optional custom card border texture nested inside cavity
            var customBorder = LoadCardTexture(slottedCard.Visual?.BorderTexturePath);
            if (customBorder is not null)
            {
                Color bTint = ParseHex(slottedCard.Visual?.BorderTintHex, Colors.White);
                canvas.DrawTextureRect(customBorder, inner, false, new Color(bTint, 0.88f * alpha));
            }

            // Periodic sheen sweep over armed art
            float sweepPhase = (time * 0.65f + slotIndex * 0.25f) % 2.4f;
            if (sweepPhase < 0.7f)
            {
                float sx = inner.Position.X + (sweepPhase / 0.7f) * inner.Size.X;
                canvas.DrawLine(new(Math.Max(inner.Position.X, sx - 16f), inner.End.Y - 26f),
                    new(Math.Min(inner.End.X, sx + 10f), inner.Position.Y + 4f),
                    new Color(Cream, 0.16f * alpha), 7f, true);
            }

            // Coin pips row above nameplate
            int cCount = Math.Clamp(slottedCard.Coins, 1, 6);
            float cStep = Math.Min(13f, (inner.Size.X - 16f) / cCount);
            float cY = inner.End.Y - 31f;
            for (int i = 0; i < cCount; i++)
            {
                float cx = inner.GetCenter().X + (i - (cCount - 1) * 0.5f) * cStep;
                canvas.DrawCircle(new Vector2(cx, cY), 4.2f, new Color(Ink, alpha), true, -1, true);
                canvas.DrawCircle(new Vector2(cx, cY), 3.2f, new Color(IAPunkTheme.Amber, alpha), true, -1, true);
            }

            // Compact riveted title bar inside bottom of cavity
            var namePlate = new Rect2(inner.Position.X + 4f, inner.End.Y - 23f, inner.Size.X - 8f, 20f);
            canvas.DrawRect(namePlate, new Color(Paper, 0.97f * alpha));
            DrawBorder(canvas, namePlate, new Color(Ink, alpha), 1.4f);
            Color nCol = slottedCard.Visual is not null ? ParseHex(slottedCard.Visual.TitleColorHex, Ink) : Ink;
            Text(canvas, slottedCard.Name.ToUpperInvariant(), namePlate.Grow(-2f), 14, new Color(nCol, alpha));
        }

        // Draw Nano Banana armored square bezel frame OVER cavity edges
        var bayTex = slottedCard is not null || dropTarget ? socketBayArmedTexture : socketBayEmptyTexture;
        if (bayTex is not null)
        {
            Color frameTint = dropTarget ? new Color("D4FAFF", alpha) : new Color(1f, 1f, 1f, alpha);
            canvas.DrawTextureRect(bayTex, drawBox, false, frameTint);
        }
        else
        {
            var fallbackTex = passiveSquareTextures[((slotIndex % 3) + 3) % 3];
            if (fallbackTex is not null)
                canvas.DrawTextureRect(fallbackTex, drawBox, false, new Color(1f, 1f, 1f, alpha));
            DrawBorder(canvas, drawBox, new Color(slottedCard is not null ? IAPunkTheme.Amber : Ink, alpha), 3f);
            DrawRivets(canvas, drawBox, new Color(Paper, alpha), 6f);
        }

        // Outer corner index stamp (01..04) on top-left corner plate
        var idxBadge = new Rect2(drawBox.Position.X + 5f, drawBox.Position.Y + 5f, 32f, 22f);
        canvas.DrawRect(idxBadge, new Color(slottedCard is not null ? IAPunkTheme.Amber : dropTarget ? IAPunkTheme.Cyan : Paper, alpha));
        DrawBorder(canvas, idxBadge, new Color(Ink, alpha), 2f);
        Text(canvas, slottedCard?.SlotOrder.ToString("00") ?? "+", idxBadge, 16, new Color(Ink, alpha));

        // Top-right armored Power shield badge when slotted
        if (slottedCard is not null && slottedCard.Power > 0)
        {
            Color pBg = slottedCard.Visual is not null ? ParseHex(slottedCard.Visual.PowerBgHex, Ink) : Ink;
            Color pTxt = slottedCard.Visual is not null ? ParseHex(slottedCard.Visual.PowerTextHex, IAPunkTheme.Amber) : IAPunkTheme.Amber;
            var pBadge = new Rect2(drawBox.End.X - 39f, drawBox.Position.Y + 5f, 34f, 24f);
            canvas.DrawRect(pBadge, new Color(pBg, 0.98f * alpha));
            DrawBorder(canvas, pBadge, new Color(IAPunkTheme.Amber, alpha), 2f);
            Text(canvas, slottedCard.Power.ToString(), pBadge, 17, new Color(pTxt, alpha));
        }

        if (slottedCard is not null && hovered && !dragActive)
        {
            var closeBadge = new Rect2(drawBox.End.X - 24f, drawBox.End.Y - 24f, 20f, 20f);
            canvas.DrawRect(closeBadge, new Color(IAPunkTheme.CoralHover, 0.97f * alpha));
            DrawBorder(canvas, closeBadge, new Color(Ink, alpha), 1.5f);
            Text(canvas, "×", closeBadge, 15, new Color(Cream, alpha));
        }
    }

    internal static void DrawSocketSnapVfx(
        CanvasItem canvas,
        IAPunkHudSpace space,
        Rect2 box,
        float age,
        int seed,
        bool isRemoval = false,
        float alpha = 1f)
    {
        const float duration = 0.56f;
        if (age < 0f || age > duration || alpha <= 0.005f) return;

        float t = Math.Clamp(age / duration, 0f, 1f);
        Vector2 center = box.GetCenter();
        Color primary = isRemoval ? IAPunkTheme.Rival : IAPunkTheme.Amber;
        Color secondary = isRemoval ? Cream : IAPunkTheme.Cyan;
        Color hotCore = new("FFF3D1");

        At(canvas, space);

        // 1. Perimeter bezel rim flash + sleeker horizontal optical flare (0..0.22s), keeping slotted card crisp
        if (t < 0.38f)
        {
            float ft = t / 0.38f;
            float flashA = (1f - ft) * (1f - ft) * alpha;
            canvas.DrawRect(box.Grow(-12f), new Color(hotCore, 0.16f * flashA));
            DrawBorder(canvas, box.Grow(-5f), new Color(hotCore, 0.90f * flashA), Math.Max(2f, 6.5f * (1f - ft)));

            if (!isRemoval)
            {
                float flareW = box.Size.X * (1.15f + 1.35f * (1f - MathF.Pow(1f - ft, 2f)));
                float flareH = 9f * (1f - ft);
                Vector2[] flare =
                [
                    new(center.X - flareW * 0.5f, center.Y),
                    new(center.X, center.Y - flareH),
                    new(center.X + flareW * 0.5f, center.Y),
                    new(center.X, center.Y + flareH)
                ];
                canvas.DrawColoredPolygon(flare, new Color(primary, 0.58f * flashA));
                Vector2[] flareCore =
                [
                    new(center.X - flareW * 0.35f, center.Y),
                    new(center.X, center.Y - flareH * 0.45f),
                    new(center.X + flareW * 0.35f, center.Y),
                    new(center.X, center.Y + flareH * 0.45f)
                ];
                canvas.DrawColoredPolygon(flareCore, new Color(hotCore, 0.85f * flashA));
                canvas.DrawLine(new(center.X - flareW * 0.42f, center.Y), new(center.X + flareW * 0.42f, center.Y),
                    new Color(secondary, 0.78f * flashA), 1.8f, true);
            }
        }

        // 2. Double octagonal beveled shockwave + diagonal corner rays (0..0.46s)
        if (t < 0.85f)
        {
            float wt = t / 0.85f;
            float waveEase = 1f - MathF.Pow(1f - wt, 2.3f);
            float outerScale = isRemoval ? 1.0f + 0.13f * waveEase : 1.0f + 0.25f * waveEase;
            float waveA = (1f - wt) * (1f - wt) * alpha;
            Vector2 half = box.Size * outerScale * 0.5f;
            float ch = Math.Min(half.X, half.Y) * 0.24f;
            Vector2[] oct =
            [
                new(center.X - half.X + ch, center.Y - half.Y),
                new(center.X + half.X - ch, center.Y - half.Y),
                new(center.X + half.X, center.Y - half.Y + ch),
                new(center.X + half.X, center.Y + half.Y - ch),
                new(center.X + half.X - ch, center.Y + half.Y),
                new(center.X - half.X + ch, center.Y + half.Y),
                new(center.X - half.X, center.Y + half.Y - ch),
                new(center.X - half.X, center.Y - half.Y + ch),
                new(center.X - half.X + ch, center.Y - half.Y)
            ];
            canvas.DrawPolyline(oct, new Color(Ink, 0.9f * waveA), 6.5f * (1f - wt * 0.4f), true);
            canvas.DrawPolyline(oct, new Color(primary, waveA), 3.4f * (1f - wt * 0.4f), true);

            if (wt < 0.72f)
            {
                float it = wt / 0.72f;
                float iScale = 0.94f + 0.22f * (1f - MathF.Pow(1f - it, 2f));
                Rect2 innerWave = new(center - box.Size * iScale * 0.5f, box.Size * iScale);
                DrawBorder(canvas, innerWave, new Color(secondary, (1f - it) * 0.9f * alpha), 2.5f);
            }
        }

        // 3. 4 Heavy inked mechanical wedge clamps slamming into corners (0..0.52 of t)
        if (!isRemoval && t < 0.68f)
        {
            float lockT = Math.Clamp(t / 0.46f, 0f, 1f);
            float dist = (1f - lockT * lockT) * 12f;
            float clampA = (1f - Math.Clamp((t - 0.36f) / 0.32f, 0f, 1f)) * alpha;
            float arm = 22f;
            float thick = 6f;
            Vector2[] corners =
            [
                box.Position,
                new(box.End.X, box.Position.Y),
                box.End,
                new(box.Position.X, box.End.Y)
            ];
            Vector2[] dirs = [new(-1, -1), new(1, -1), new(1, 1), new(-1, 1)];
            for (int c = 0; c < 4; c++)
            {
                Vector2 p = corners[c] + dirs[c] * dist;
                Vector2 sx = new(-dirs[c].X, 0f);
                Vector2 sy = new(0f, -dirs[c].Y);
                Vector2[] wedge =
                [
                    p,
                    p + sx * arm,
                    p + sx * arm + sy * thick,
                    p + sx * thick + sy * thick,
                    p + sy * arm + sx * thick,
                    p + sy * arm
                ];
                canvas.DrawColoredPolygon(wedge, new Color(Paper, clampA));
                canvas.DrawPolyline([wedge[0], wedge[1], wedge[2], wedge[3], wedge[4], wedge[5], wedge[0]],
                    new Color(Ink, clampA), 2.4f, true);
                canvas.DrawCircle(p + sx * 4f + sy * 4f, 2.2f, new Color(primary, clampA), true, -1, true);
            }
        }

        // 4. 24 Ink-outlined industrial sparks & glowing embers radiating with slight gravity
        const int sparkCount = 24;
        float sparkEase = 1f - MathF.Pow(1f - t, 2.3f);
        float sparkA = (1f - t) * (1f - t) * alpha;
        float halfR = box.Size.X * 0.5f;
        for (int i = 0; i < sparkCount; i++)
        {
            float baseAngle = (MathF.Tau * i / sparkCount) + (Hash01(seed, i) - 0.5f) * 0.35f;
            float speed = 18f + Hash01(seed + 97, i) * 35f;
            float len = (8f + Hash01(seed + 193, i) * 13f) * (1f - t * 0.6f);
            Vector2 dir = new(MathF.Cos(baseAngle), MathF.Sin(baseAngle));
            Vector2 grav = new(0f, t * t * 22f);
            Vector2 tip = center + dir * (halfR * 0.84f + speed * sparkEase) + grav;
            Vector2 tail = tip - dir * len;
            Color sparkCol = i % 4 == 0 ? secondary : i % 2 == 0 ? hotCore : primary;
            canvas.DrawLine(tail, tip, new Color(Ink, 0.9f * sparkA), 5.2f, true);
            canvas.DrawLine(tail, tip, new Color(sparkCol, sparkA), 2.6f, true);
            if (i % 3 == 0)
            {
                float ds = 3.2f * (1f - t * 0.5f);
                canvas.DrawCircle(tip, ds + 1.4f, new Color(Ink, sparkA), true, -1, true);
                canvas.DrawCircle(tip, ds, new Color(sparkCol, sparkA), true, -1, true);
            }
        }
    }

    internal static void DrawCardHoverTooltip(
        CanvasItem canvas,
        IAPunkHudSpace space,
        Rect2 cardRect,
        IAPunkHandCard card,
        float appearT,
        float alpha = 1f)
    {
        if (alpha <= 0.005f || appearT <= 0.01f) return;
        At(canvas, space);

        const float panelW = 358f;
        int coinMinDelta = Math.Min(card.HeadsMod, card.TailsMod);
        int coinMaxDelta = Math.Max(card.HeadsMod, card.TailsMod);
        int minPower = Math.Max(0, card.Power + card.Coins * Math.Min(0, coinMinDelta));
        int maxPower = Math.Max(minPower, card.Power + card.Coins * Math.Max(0, coinMaxDelta));

        List<string> descLines = [];
        bool isGuard = card.Kind.Equals("Guard", StringComparison.OrdinalIgnoreCase);
        string powerLabel = isGuard ? "Guarda esperada" : "Poder esperado";
        string headsSign = $"{card.HeadsMod:+0;-0;0}";
        string descText = string.IsNullOrWhiteSpace(card.Description)
            ? $"{powerLabel}: {minPower} → {maxPower}  ·  {headsSign} por CARA."
            : card.Description.Trim();
        foreach (string para in descText.Split('\n'))
        {
            string line = "";
            foreach (string word in para.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (line.Length > 0 && line.Length + word.Length + 1 > 40)
                {
                    descLines.Add(line);
                    line = word;
                }
                else
                {
                    line = line.Length > 0 ? line + " " + word : word;
                }
            }
            if (line.Length > 0) descLines.Add(line);
        }
        if (descLines.Count > 4)
        {
            descLines = descLines.Take(4).ToList();
            descLines[^1] = descLines[^1].TrimEnd('.') + "…";
        }

        float panelH = 104f + Math.Max(1, descLines.Count) * 20f;
        float x = Math.Clamp(cardRect.GetCenter().X - panelW * 0.5f, 112f, 1672f - panelW - 236f);
        float topLimit = IAPunkHudSpace.ActionSocketY - 46f;
        float y = Math.Clamp(topLimit - panelH - 14f, 196f, topLimit - panelH - 12f) + (1f - appearT) * 10f;
        Rect2 box = new(x, y, panelW, panelH);

        float a = alpha * appearT;
        var shadow = new Rect2(box.Position + new Vector2(4f, 6f), box.Size);
        DrawChamferPlate(canvas, shadow, 4f, 10f, 4f, 10f, new Color("080a0f", 0.65f * a), Colors.Transparent, Colors.Transparent, 0f);
        DrawChamferPlate(canvas, box, 4f, 10f, 4f, 10f,
            new Color("151a24", 0.97f * a), new Color(IAPunkTheme.Steel, 0.78f * a), new Color(Ink, a), 2.5f);
        canvas.DrawRect(new Rect2(box.Position.X + 2f, box.Position.Y + 5f, 5f, box.Size.Y - 10f), new Color(IAPunkTheme.Amber, a));
        DrawRivets(canvas, box, new Color(Paper, 0.78f * a), 7f);

        // Header bar
        Rect2 head = new(box.Position.X + 10f, box.Position.Y + 8f, box.Size.X - 22f, 30f);
        DrawChamferPlate(canvas, head, 2f, 7f, 2f, 2f, new Color("212734", a), new Color(IAPunkTheme.Steel, 0.45f * a), new Color(Ink, 0.9f * a), 1.6f);
        Text(canvas, card.Name.ToUpperInvariant(), new Rect2(head.Position.X + 8f, head.Position.Y, head.Size.X - 96f, head.Size.Y),
            20, new Color(Cream, a), HorizontalAlignment.Left);
        string kindBadge = card.Retain ? "RETÉM" : (isGuard ? "GUARDA" : "ATAQUE");
        Rect2 tagRect = new(head.End.X - 84f, head.Position.Y + 3f, 78f, 24f);
        DrawChamferPlate(canvas, tagRect, 2f, 5f, 2f, 5f,
            new Color(card.Retain ? IAPunkTheme.Cyan : IAPunkTheme.Amber, a), Colors.Transparent, new Color(Ink, a), 1.4f);
        Text(canvas, kindBadge, tagRect, 14, new Color(Ink, a));

        // Stats strip + coin pips + range pill
        string modH = $"{card.HeadsMod:+0;-0;0}";
        string modT = $"{card.TailsMod:+0;-0;0}";
        string stats = $"BASE {card.Power}  ·  CARA {modH}  /  COROA {modT}";
        if (!string.IsNullOrWhiteSpace(card.Affinity))
            stats += $"  ·  {card.Affinity}".TrimEnd();
        Rect2 statRect = new(box.Position.X + 14f, box.Position.Y + 43f, box.Size.X - 102f, 22f);
        Text(canvas, stats.ToUpperInvariant(), statRect, 13, new Color(IAPunkTheme.Amber, a), HorizontalAlignment.Left);

        Rect2 rangePill = new(box.End.X - 84f, box.Position.Y + 43f, 72f, 21f);
        DrawChamferPlate(canvas, rangePill, 3f, 3f, 3f, 3f,
            new Color("1e2531", a), new Color(IAPunkTheme.Cyan, 0.65f * a), new Color(Ink, a), 1.4f);
        Text(canvas, $"{minPower}–{maxPower}", rangePill, 13, new Color(IAPunkTheme.Cyan, a));

        // Coin pips row
        int pipCount = Math.Clamp(card.Coins, 1, 6);
        float pipX0 = box.Position.X + 18f;
        float pipY = box.Position.Y + 70f;
        for (int c = 0; c < pipCount; c++)
        {
            float px = pipX0 + c * 14f;
            canvas.DrawCircle(new(px, pipY), 4.5f, new Color(Ink, a), true, -1, true);
            canvas.DrawCircle(new(px, pipY), 3.3f, new Color(IAPunkTheme.Amber, a), true, -1, true);
        }
        Text(canvas, $"{card.Coins} {(card.Coins == 1 ? "MOEDA" : "MOEDAS")}",
            new Rect2(pipX0 + pipCount * 14f + 4f, pipY - 8f, 110f, 16f), 12, new Color("b8c1ce", a), HorizontalAlignment.Left);

        // Description body
        float dy = box.Position.Y + 81f;
        foreach (string line in descLines)
        {
            Text(canvas, line, new Rect2(box.Position.X + 14f, dy, box.Size.X - 28f, 19f),
                15, new Color(Cream, 0.94f * a), HorizontalAlignment.Left);
            dy += 20f;
        }

        // Bottom hint bar
        Rect2 foot = new(box.Position.X + 10f, box.End.Y - 24f, box.Size.X - 22f, 18f);
        canvas.DrawRect(foot, new Color("101319", a));
        Text(canvas, card.SlotOrder > 0
                ? $"AÇÃO {card.SlotOrder:00} · CLIQUE PARA RETIRAR"
                : "CLIQUE OU ARRASTE PARA SELECIONAR",
            foot, 12, new Color(IAPunkTheme.Cyan, 0.92f * a));
    }
}

