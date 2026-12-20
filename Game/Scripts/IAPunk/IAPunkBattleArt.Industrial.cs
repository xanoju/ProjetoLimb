using Godot;
using Threadbound.Presentation;

internal static partial class IAPunkBattleArt
{
    // All coordinates below are in the supplied PNGs. Keep the originals intact, including
    // the inked corners. Clear only the example lettering in the cached drawing surfaces.
    private static readonly Lazy<Texture2D?> StatusFrame = new(() => LoadPanel("duel_status", false));
    private static readonly Lazy<Texture2D?> AttackPanel = new(() => LoadPanel("duel_clash", true));

    // Decode and downsample before the first deal, never at the moment of connection.
    internal static void PrepareDuelPanels()
    {
        _ = StatusFrame.Value;
        _ = AttackPanel.Value;
    }

    private static Texture2D? LoadPanel(string name, bool clash)
    {
        string path = $"res://Art/IAPunk/UI/{name}.png";
        string disk = ProjectSettings.GlobalizePath(path);
        using var image = File.Exists(disk) ? Image.LoadFromFile(disk) : LoadImageUncompressed(path);
        if (image == null || image.IsEmpty()) return null;
        if (image.GetSize() != (clash ? new Vector2I(1953, 805) : new Vector2I(2172, 724))) return null;
        void Clear(int x, int y, int w, int h, string tone) => image.FillRect(new Rect2I(x, y, w, h), new Color(tone));
        if (clash)
        {
            Clear(666, 38, 624, 119, "1f1f22");
            Clear(864, 196, 221, 63, "202023");
            Clear(832, 351, 287, 219, "f3e0c3");
            Clear(420, 579, 244, 78, "f4e1c5");
            Clear(1293, 579, 244, 78, "f4e1c5");
        }
        else
        {
            Clear(1148, 55, 608, 90, "28282a");
            Clear(918, 225, 337, 85, "28282a");
            Clear(305, 579, 257, 72, "272729");
            Clear(1169, 563, 196, 72, "19191c");
        }
        // Supersample the rivets and fine rails at the size of a high-DPI HUD.
        image.Resize(image.GetWidth() / 2, image.GetHeight() / 2, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(image);
    }

    internal static void FighterDock(CanvasItem canvas, IAPunkHudSpace space, bool player, CinemaHudData data)
    {
        var portrait = player ? data.PlayerPortrait : data.EnemyPortrait;
        string name = player ? data.PlayerName : data.EnemyName;
        int hp = player ? data.PlayerHp : data.EnemyHp;
        int max = Math.Max(1, player ? data.PlayerMax : data.EnemyMax);
        int? sp = player ? data.PlayerSp : data.EnemySp;
        var portraitBox = player ? IAPunkHudSpace.PlayerPortraitRect : IAPunkHudSpace.EnemyPortraitRect;
        var vitals = player ? IAPunkHudSpace.PlayerVitalsRect : IAPunkHudSpace.EnemyVitalsRect;
        if (StatusFrame.Value is not { } frame)
        {
            HandDrawnVitalsPlate(canvas, space, vitals, player, name, hp, max, sp);
            PortraitFrame(canvas, space, portraitBox, portrait, player, name);
            return;
        }

        var local = DockSpace(space, player);
        // Mirror the housing and its gauges. Labels and portrait keep their reading direction.
        canvas.DrawSetTransform(local.Point(new Vector2(player ? 0 : 2172, 0)), 0,
            new Vector2(player ? 1 : -1, 1) * local.Scale);
        canvas.DrawTextureRect(frame, new Rect2(0, 0, 2172, 724), false);

        float life = Math.Clamp((float)hp / max, 0, 1);
        var hpColor = LifeColor(life);
        // Repaint the frame's pulse icon in the life colour. The travelling dot lives in PulseDot.
        var icon = hpColor.Lerp(Colors.White, .18f);
        for (int i = 1; i < PulsePath.Length; i++) canvas.DrawLine(PulsePath[i - 1], PulsePath[i], icon, 5.2f, true);
        foreach (var joint in PulsePath) canvas.DrawCircle(joint, 2.8f, icon);
        canvas.DrawRect(new Rect2(1391, 235, 660, 69), new Color("101216"));
        for (int i = 0; i < 5; i++)
        {
            var cell = new Rect2(1396 + i * 131, 240, 125, 59);
            canvas.DrawRect(cell, new Color("414148"));
            float fill = Math.Clamp(life * 5 - i, 0, 1) * cell.Size.X;
            if (fill <= 0) continue;
            canvas.DrawRect(new Rect2(cell.Position, new Vector2(fill, 59)), hpColor);
            canvas.DrawRect(new Rect2(cell.Position, new Vector2(fill, 9)), new Color(Colors.White, .22f));
        }
        // The supplied sun/moon gauge is balanced at zero. Positive SP grows from the sun.
        float morale = Math.Clamp(.5f + (sp ?? 0) / 90f, 0, 1);
        canvas.DrawRect(new Rect2(1070, 386, 834, 68), new Color("0c0d11"));
        for (int i = 0; i < 6; i++)
        {
            var cell = new Rect2(1075 + i * 138, 391, 132, 58);
            canvas.DrawRect(cell, sp.HasValue ? new Color("ac629a") : Unfilled);
            float fill = Math.Clamp(morale * 6 - i, 0, 1) * cell.Size.X;
            if (sp.HasValue && fill > 0) canvas.DrawRect(new Rect2(cell.Position, new Vector2(fill, 58)), new Color("ffce54"));
        }

        At(canvas, local);
        Rect2 Box(float x, float y, float w, float h) => new(player ? x : 2172 - x - w, y, w, h);
        var well = Box(111, 142, 630, 399);
        float l = well.Position.X, t = well.Position.Y, r = well.End.X, b = well.End.Y;
        Vector2[] mask = [new(l+46,t),new(r-46,t),new(r,t+46),new(r,b-44),
            new(r-45,b),new(l+45,b),new(l,b-44),new(l,t+46)];
        canvas.DrawColoredPolygon(mask, new Color("20232f"));
        if (portrait != null)
        {
            var src = ComputeBustSourceRect(portrait, well, portrait.GetWidth() < portrait.GetHeight() ? .42f : .67f);
            var uv = new Vector2[mask.Length];
            for (int i = 0; i < uv.Length; i++)
                uv[i] = (src.Position + (mask[i] - well.Position) / well.Size * src.Size) / portrait.GetSize();
            canvas.DrawPolygon(mask, new[] { Colors.White }, uv, PreparePortraitTexture(portrait));
        }
        canvas.DrawPolyline([..mask,mask[0]], new Color("0b0e13"), 14, true);
        Text(canvas, name.ToUpperInvariant(), Box(1138, 47, 624, 103), 87, Cream);
        Text(canvas, player ? "ALIADO" : "RIVAL", Box(218, 569, 425, 93), 84, Cream);
        Text(canvas, $"HP {hp}/{max}", Box(910, 219, 349, 94), 80, Cream);
        Text(canvas, sp.HasValue ? $"SP {sp.Value:+0;-0;0}" : "SP —", Box(1165, 561, 203, 75), 66, Cream);
        At(canvas, space);
    }

    /// <summary>Centre line of the pulse icon next to "HP xx/xx" in duel_status.png (2172x724 frame space).</summary>
    private static readonly Vector2[] PulsePath =
    [
        new(1266, 272.5f), new(1288, 271.5f), new(1294, 264.5f), new(1304, 277.5f), new(1319.5f, 240.5f),
        new(1332, 284.5f), new(1342.5f, 265.5f), new(1350, 272.5f), new(1369, 272.5f)
    ];

    private static GradientTexture2D? pulseGlow;

    internal static Color LifeColor(float life) =>
        life > .5f ? new Color("9ed68b") : life > .25f ? IAPunkTheme.Amber : IAPunkTheme.CoralHover;

    private static IAPunkHudSpace DockSpace(IAPunkHudSpace space, bool player)
    {
        var box = (player ? IAPunkHudSpace.PlayerPortraitRect : IAPunkHudSpace.EnemyPortraitRect)
            .Merge(player ? IAPunkHudSpace.PlayerVitalsRect : IAPunkHudSpace.EnemyVitalsRect);
        float scale = box.Size.X / 2172f;
        var origin = box.GetCenter() - new Vector2(1086, 355) * scale;
        return new IAPunkHudSpace(space.Point(origin), space.Scale * scale);
    }

    /// <summary>
    /// A small glowing dot that runs along the pulse icon's lines, tinted with the life colour.
    /// Drawn on its own overlay every frame so the heavy HUD does not have to redraw.
    /// </summary>
    internal static void PulseDot(CanvasItem canvas, Transform2D toSurface, IAPunkHudSpace space, bool player, float life,
        double seconds, float alpha = 1f)
    {
        if (StatusFrame.Value is null || alpha <= .005f) return;
        var local = DockSpace(space, player);
        var frame = new Transform2D(0, new Vector2(player ? 1 : -1, 1) * local.Scale, 0, local.Point(new Vector2(player ? 0 : 2172, 0)));
        canvas.DrawSetTransformMatrix(toSurface * frame);

        // One run across the icon, then a rest that shortens as life drops (green 1 s, amber 0.7 s, red 0.4 s).
        const float Travel = 1f;
        float rest = life > .5f ? 1f : life > .25f ? .7f : .4f;
        float cycle = (float)(seconds % (Travel + rest));
        if (cycle >= Travel) return;
        float t = cycle / Travel;
        // X advances linearly; Y follows the line at that X, so the dot speeds up on the tall spikes.
        float x = Mathf.Lerp(PulsePath[0].X, PulsePath[^1].X, t);
        Vector2 at = PulsePath[^1];
        for (int i = 1; i < PulsePath.Length; i++)
        {
            if (x > PulsePath[i].X) continue;
            var (from, to) = (PulsePath[i - 1], PulsePath[i]);
            at = new Vector2(x, Mathf.Lerp(from.Y, to.Y, (x - from.X) / Math.Max(.001f, to.X - from.X)));
            break;
        }
        // Fade in and out at the flat ends so it appears and leaves softly.
        float fade = alpha * Mathf.SmoothStep(0f, .08f, t) * (1f - Mathf.SmoothStep(.92f, 1f, t));
        var color = LifeColor(life);
        pulseGlow ??= new GradientTexture2D
        {
            Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new(.5f, .5f), FillTo = new(1, .5f),
            Gradient = new Gradient
            {
                Offsets = [0, .25f, .6f, 1],
                Colors = [Colors.White, new(1, 1, 1, .55f), new(1, 1, 1, .15f), new(1, 1, 1, 0)]
            }
        };
        const float Glow = 20f;
        canvas.DrawTextureRect(pulseGlow, new Rect2(at - new Vector2(Glow, Glow), new Vector2(Glow, Glow) * 2), false,
            new Color(color, .8f * fade));
        canvas.DrawCircle(at, 5.5f, new Color(color.Lerp(Colors.White, .55f), fade));
        canvas.DrawSetTransform(Vector2.Zero);
    }

    internal static void IndustrialTray(CanvasItem canvas)
    {
        // Recesses for the chassis, the card carriage and the original clickable controls.
        var body = new Rect2(0, 729, 1672, 216);
        canvas.DrawRect(body, new Color("101116"));
        canvas.DrawRect(new Rect2(0, 732, 1672, 5), new Color("74675d"));
        canvas.DrawRect(new Rect2(0, 738, 1672, 3), new Color("252830"));
        foreach (var bay in new[] { new Rect2(3, 734, 542, 201), new Rect2(1440, 734, 229, 201) })
        {
            DrawChamferPlate(canvas, bay, 17, 16, 8, 9, new Color("494950"), Paper, new Color("07090f"), 5);
            DrawChamferPlate(canvas, bay.Grow(-6), 13, 12, 5, 5, new Color("20202a"), new Color("807367"), Ink, 2);
            canvas.DrawRect(new Rect2(bay.Position.X + 27, 733, bay.Size.X - 54, 4), new Color("e56842"));
        }
    }

    internal static void CardCarriage(CanvasItem canvas, int count, float age)
    {
        var rail = new Rect2(545, 731, 896, 207);
        DrawChamferPlate(canvas, rail, 14,14,12,12,new Color("41434c"), Paper, new Color("090a0f"), 4);
        DrawChamferPlate(canvas, rail.Grow(-6), 11,11,9,9, new Color("14151d"), new Color("777075"), new Color("0a0b0f"), 3);
        for (int j = 0; j < 3; j++)
        {
            float y = 767 + j * 62;
            canvas.DrawRect(new Rect2(552,y,880,16),new Color("0a0d12"));
            canvas.DrawRect(new Rect2(552,y+2,880,4),new Color("504d49"));
            canvas.DrawRect(new Rect2(552,y+10,880,3),new Color("272a32"));
        }
        if (count == 0)
        {
            Text(canvas, "SEM CARTAS NA MÃO", rail, 26, Paper);
            return;
        }
        for (int i = 0; i < count; i++)
        {
            var slot = IAPunkHudSpace.CardSlot(i,count);
            DrawChamferPlate(canvas, slot.Grow(3), 14,14,10,10, new Color("232731"), new Color("645d52"), new Color("090b10"), 3);
            float lit = Mathf.SmoothStep(.15f + i * .052f, .32f + i * .052f, age);
            var lamp = new Rect2(slot.GetCenter().X - 29, 930, 58, 4);
            canvas.DrawRect(lamp.Grow(2), new Color("07080c"));
            canvas.DrawRect(lamp, Ink.Lerp(IAPunkTheme.Hazard, lit));
        }
        float free = IAPunkHudSpace.CardSlot(0, count).Position.X - 558;
        if (free < 47) return;
        for (int k = 0; k < 2; k++)
        {
            bool left = k == 0;
            var bay = new Rect2(left ? 555 : 1433 - free, 746, free, 178);
            DrawChamferPlate(canvas, bay, 15,15,15,15, new Color("303039"), new Color("8c8379"), new Color("080a0f"), 3);
            var face = bay.Grow(-9);
            DrawChamferPlate(canvas, face, 10,10,10,10, new Color("1b1c23"), new Color("111217"), new Color("45444c"), 2);
            float edge = left ? bay.End.X - 5 : bay.Position.X + 1;
            canvas.DrawRect(new Rect2(edge, 765, 4, 140), IAPunkTheme.Amber);
            float cx = face.GetCenter().X;
            // Angled feed marks point toward the live hand.
            int dir = left ? 1 : -1;
            int teeth = Math.Clamp((int)(free / 38), 1, 5);
            for (int j = 0; j < teeth; j++)
            {
                float x = cx + dir * ((j - (teeth - 1) * .5f) * 29 - 7);
                float pulse = 1 - Mathf.SmoothStep(0, .13f, MathF.Abs(age - j * .048f - .03f));
                var color = new Color("947340").Lerp(new Color("ffd260"), pulse);
                Vector2[] path = [new(x, 816), new(x + 15 * dir, 835), new(x, 854)];
                canvas.DrawPolyline(path, new Color("090c11"), 16,true);
                canvas.DrawPolyline(path, color, 9,true);
            }
            for (int j = 0; j < 2; j++)
            {
                float y = j == 0 ? 783 : 886;
                int vents = Math.Min(14, (int)((free - 34) / 11));
                for (int v = 0; v < vents; v++)
                {
                    float x = cx + (v - (vents-1)*.5f)*11;
                    canvas.DrawLine(new(x-3,y+8), new(x+3,y-8), new Color("55525a"),6,true);
                    canvas.DrawLine(new(x-3,y+6), new(x+3,y-10), new Color("090a10"),6,true);
                }
            }
            DrawRivets(canvas, bay, new Color("a09481"), 13);
        }
    }

    private static void GoldCoinHalo(CanvasItem canvas, Vector2 center, float time, bool reduced)
    {
        float pulse = reduced ? 0 : MathF.Sin(MathF.PI * time);
        var gold = new Color("ffbf19");
        var hot = new Color("fff8ac");
        for (int i = 5; i >= 1; i--)
            canvas.DrawCircle(center, 147, new Color(gold, .12f + pulse * .04f), false, i * 25, true);
        canvas.DrawCircle(center, 146, gold, false, 24, true);
        canvas.DrawCircle(center, 142, hot, false, 9, true);
        canvas.DrawCircle(center, 118, new Color(gold, .23f + pulse * .17f));
        if (reduced) return;
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.Tau / 8 + time * .65f;
            var dir = Vector2.Right.Rotated(a);
            var p = center + dir * (157 + 26 * pulse);
            var ray = dir * (13 + pulse * (i % 2 == 0 ? 44 : 22));
            var n = dir.Orthogonal() * (5 + pulse * 6);
            canvas.DrawColoredPolygon([p - n, p + ray, p + n, p - ray * .45f], new Color(hot, .42f + .58f * pulse));
        }
        var glint = center + Vector2.Right.Rotated(-2.3f + 1.5f * time) * 134;
        for (int i = 0; i < 4; i++)
        {
            var dir = Vector2.Right.Rotated(i * Mathf.Pi / 2);
            var edge = dir.Orthogonal() * 12;
            canvas.DrawColoredPolygon([glint - edge, glint + dir * (26 + pulse * 60), glint + edge], Colors.White);
        }
    }

    private static (Rect2 Player, Rect2 Enemy) IndustrialConsole(CanvasItem canvas, IAPunkHudSpace space,
        Texture2D panel, CinemaHudData data, string title, string result, string comparison, string phaseLabel,
        CinematicHudDirector director, float speed, float reveal, bool reduced)
    {
        var frame = IAPunkHudSpace.ClashConsoleRect;
        float s = frame.Size.X / 1452;
        var local = new IAPunkHudSpace(space.Point(frame.Position - new Vector2(250*s,0)), space.Scale * s);
        At(canvas, local);
        canvas.DrawTextureRect(panel, new Rect2(0,0,1953,805), false);
        Color win = result == "VENCEU" ? new Color("d26d24") :
            result == "RIVAL" ? new Color("ad3575") : new Color("111015");
        Text(canvas, title, new Rect2(665,32,623,127), 118, Cream);
        Text(canvas, phaseLabel, new Rect2(851,190,250,72), 68, Cream);
        Text(canvas, result, new Rect2(830, 357, 293, 90), 88, win);
        Text(canvas, comparison, new Rect2(804, 434 - reveal * 8, 344, 135), (int)(123 + 14 * reveal), new Color("111015"));

        Rect2 Drum(bool player, CinemaCoinData? coin)
        {
            At(canvas, local);
            var c = new Vector2(player ? 538 : 1414, 404);
            Color accent = player ? new Color("ffca22") : new Color("db5a9c");
            bool won = !director.FinalScore.HasValue && result == (player ? "VENCEU" : "RIVAL");
            bool broken = coin is { Spinning: false, Destroyed: true, Heads: not null };
            // These drums are live, including when a roll is missing or not yet visible.
            canvas.DrawCircle(c, 172, new Color("090a10"), true, -1, true);
            canvas.DrawCircle(c, 148, broken ? new Color("85838b") : accent, false, 20, true);
            // A new pair travels from the card latches. The original roll keeps
            // spinning in the drum when the fighters start their next motion.
            float feed = coin is { Spinning: true } ? data.CoinFeed : 1;
            float travel = reduced ? 0 : 1 - Mathf.SmoothStep(0, .9f, feed);
            float seat = reduced ? 0 : MathF.Sin(MathF.PI * Mathf.SmoothStep(.58f, 1, feed));
            int side = player ? -1 : 1;
            var center = c + new Vector2(side * (300 * travel - 12 * seat),
                -52 * MathF.Sin(MathF.PI * travel));
            float faceScale = 2.52f * (1 - .58f * travel + .12f * seat);
            if (travel > 0 && feed > 0)
            {
                for (int i = -1; i <= 1; i++)
                {
                    var tail = center + new Vector2(side * 40, i * 26);
                    canvas.DrawLine(tail, tail + new Vector2(side * (95 - 30 * Math.Abs(i)), 0),
                        new Color(accent, .88f * travel), 8, true);
                }
            }
            if (seat > 0)
                canvas.DrawCircle(c, 161 + seat * 17, new Color(Cream, seat), false, 9, true);
            var anchor = new Vector2(player ? 696 : 985, 138);
            var drumSpace = new IAPunkHudSpace(local.Point(center - anchor * faceScale), local.Scale * faceScale);
            At(canvas, drumSpace);
            var rect = ClashCoin(canvas, drumSpace, player, coin, director, speed, won,
                Mathf.SmoothStep(0, .2f, feed), reduced, false, data.CoinBreak);
            At(canvas, local);
            if (won) GoldCoinHalo(canvas, c, data.CoinGold, reduced);
            if (broken)
            {
                float t = reduced ? 1 : Mathf.SmoothStep(.48f, .92f, data.CoinBreak);
                var cut = new Vector2(108,-108) * t;
                canvas.DrawLine(c - cut, c + cut,new Color("100e12"),38,true);
                canvas.DrawLine(c - cut, c + cut,new Color("ee452d"),22,true);
                var cross = new Vector2(cut.X, -cut.Y) * .72f;
                canvas.DrawLine(c - cross, c + cross, new Color("ff7738"), 15, true);
            }
            string face = broken ? "QUEBROU" :
                coin is { Spinning: true } ? "GIRO" :
                coin?.Heads is bool heads ? heads ? "CARA" : "COROA" : "—";
            Text(canvas, face, new Rect2(c.X - 119, 571, 238, 91), 81, new Color("151314"));
            return rect;
        }
        var p = Drum(true, data.PlayerCoin);
        var e = Drum(false, data.EnemyCoin);
        At(canvas, space);
        return (p,e);
    }

    // The piston extends out of the panel. The card closes the gap and the two jaws
    // snap over its edge. This clock belongs to the card pair, not the coin exchange.
    private static void CardLatch(CanvasItem canvas, Rect2 card, bool player, float progress, bool reduced, bool front)
    {
        int sign = player ? -1 : 1;
        var core = IAPunkHudSpace.ClashConsoleRect;
        float x = player ? core.Position.X + 6 : core.End.X - 6;
        float y = core.GetCenter().Y;
        float edge = player ? card.End.X : card.Position.X;
        float extension = reduced ? 1 : Mathf.SmoothStep(.06f, .56f, progress);
        float contact = reduced ? 1 : Mathf.SmoothStep(.61f,.83f,progress);
        float lockPulse = reduced ? 0 : MathF.Sin(MathF.PI * Mathf.SmoothStep(.62f,1f,progress));
        var accent = player ? new Color("ffcc26") : new Color("dc60a4");
        if (!front)
        {
            float piston = x + sign * Math.Min(MathF.Abs(edge - x)+9, 12 + extension * 69);
            canvas.DrawLine(new(x,y),new(piston,y),new Color("0d0d12"),48);
            canvas.DrawLine(new(x,y),new(piston,y),new Color("5d5961"),36);
            canvas.DrawLine(new(x,y-10),new(piston,y-10),new Color("d8c5a6"),5);
            canvas.DrawLine(new(x,y+5),new(piston,y+5),new Color("13141a"),14);
            canvas.DrawLine(new(x,y+5),new(piston,y+5),accent,6);
            if (!reduced && progress < .7f)
            {
                float intensity = .8f * MathF.Sin(MathF.PI * (progress / .7f));
                for(int i=-1;i<=1;i++)
                    canvas.DrawLine(new(piston,y+i*28),new(piston+sign*(70-25*Math.Abs(i)),y+i*28),
                        new Color(accent,intensity),i==0 ? 5:2,true);
            }
            return;
        }

        float jawX = Mathf.Lerp(x + sign * extension * 52, edge + sign * 3, contact);
        for (int i = -1; i <= 1; i += 2)
        {
            float jawY = y + i * (33 + 18 * (1-contact));
            var grip = new Rect2(jawX - 14, jawY - 10, 28, 20);
            DrawChamferPlate(canvas, grip,4,4,4,4, accent.Lerp(Cream,lockPulse), Cream, new Color("100f14"),3);
            canvas.DrawCircle(new(jawX,jawY),5,Ink);
            canvas.DrawCircle(new(jawX,jawY),2.4f,Paper);
            if (lockPulse <= 0) continue;
            for (int k=0;k<3;k++)
            {
                var dir = new Vector2(sign * MathF.Sin(k*.66f), i * MathF.Cos(k*.66f));
                var a = new Vector2(jawX,jawY) + dir * (12 + 26 * (1-lockPulse));
                canvas.DrawLine(a, a+dir*23*lockPulse, new Color(accent,lockPulse), 4,true);
            }
        }
        if (lockPulse > 0)
            canvas.DrawLine(new(edge,y-29),new(edge,y+29),new Color(Cream,lockPulse),7,true);
    }
}
