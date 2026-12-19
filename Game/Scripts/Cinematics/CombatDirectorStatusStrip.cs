using Godot;

public partial class CombatDirectorStatusStrip : Control
{
    public DuelView.ToolLiveCombatSnapshot? Snapshot { get; private set; }
    public string SelectedActor { get; set; } = "player";
    public event Action<string>? ActorSelected;

    public CombatDirectorStatusStrip()
    {
        CustomMinimumSize = new Vector2(0, 68);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public void UpdateSnapshot(DuelView.ToolLiveCombatSnapshot snapshot)
    {
        Snapshot = snapshot;
        TooltipText = BuildTooltip(snapshot);
        QueueRedraw();
    }

    private static string BuildTooltip(DuelView.ToolLiveCombatSnapshot s)
    {
        static string FormatCoins(DuelView.ToolLiveCoinInfo[] coins) =>
            string.Join(", ", coins.Select(c =>
                $"M{c.Index}: {(c.Destroyed ? "DESTRUÍDA" : c.Heads == true ? "CARA" : c.Heads == false ? "COROA" : "?")}" +
                (c.Power is int p ? $" ({p})" : "")));

        return
            $"{s.PhaseLabel} · {s.OutcomeBadge}\n" +
            $"{s.ClashSummary}\n" +
            $"Aliado ({s.Player.Name}): {s.Player.ActionTag} · Marco {FormatSlot(s.Player.RulerSlot)} · {s.Player.ActionDetail}\n" +
            $"  Moedas: {FormatCoins(s.Player.Coins)}\n" +
            $"Inimigo ({s.Enemy.Name}): {s.Enemy.ActionTag} · Marco {FormatSlot(s.Enemy.RulerSlot)} · {s.Enemy.ActionDetail}\n" +
            $"  Moedas: {FormatCoins(s.Enemy.Coins)}\n" +
            "Clique no lado esquerdo ou direito para selecionar o personagem.";
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is not InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb) return;
        float w = Math.Max(1f, Size.X);
        if (mb.Position.X <= w * 0.35f)
        {
            ActorSelected?.Invoke("player");
            AcceptEvent();
        }
        else if (mb.Position.X >= w * 0.65f)
        {
            ActorSelected?.Invoke("enemy");
            AcceptEvent();
        }
    }

    private static string FormatSlot(float slot)
    {
        float rounded = MathF.Round(slot, 1);
        if (MathF.Abs(rounded) < 0.05f) return "+0";
        if (MathF.Abs(rounded - MathF.Round(rounded)) < 0.08f)
        {
            int iv = (int)MathF.Round(rounded);
            return iv > 0 ? $"+{iv}" : iv == 0 ? "+0" : $"{iv}";
        }
        return rounded > 0 ? $"+{rounded:0.0}" : $"{rounded:0.0}";
    }

    private static string FitText(Font font, string text, int fontSize, float maxWidth)
    {
        if (string.IsNullOrEmpty(text) || maxWidth <= 6f) return "";
        if (font.GetStringSize(text, HorizontalAlignment.Left, -1, fontSize).X <= maxWidth)
            return text;
        const string ellipsis = "…";
        int lo = 0, hi = text.Length;
        while (lo < hi)
        {
            int mid = (lo + hi + 1) / 2;
            string cand = text[..mid].TrimEnd() + ellipsis;
            if (font.GetStringSize(cand, HorizontalAlignment.Left, -1, fontSize).X <= maxWidth)
                lo = mid;
            else
                hi = mid - 1;
        }
        return lo > 0 ? text[..lo].TrimEnd() + ellipsis : ellipsis;
    }

    private static (Color Bg, Color Border, Color Text) ColorsForAction(string actionTag)
    {
        if (actionTag.StartsWith("DEFESA", StringComparison.Ordinal))
            return (new Color("16364a"), new Color("4db8f0"), new Color("9ad9ff"));
        if (actionTag.StartsWith("EMPATE", StringComparison.Ordinal))
            return (new Color("3e3616"), new Color("f0cf59"), new Color("ffe996"));
        if (actionTag.StartsWith("ATAQUE", StringComparison.Ordinal))
            return (new Color("452715"), new Color("f09348"), new Color("ffd09e"));
        if (actionTag.StartsWith("PREPARAÇÃO", StringComparison.Ordinal))
            return (new Color("3a3014"), new Color("d6ad49"), new Color("f7dd8e"));
        if (actionTag.StartsWith("DASH", StringComparison.Ordinal))
            return (new Color("133840"), new Color("49cedc"), new Color("9ef1fa"));
        if (actionTag.StartsWith("EMPURRÃO", StringComparison.Ordinal))
            return (new Color("2c223b"), new Color("9d82cf"), new Color("d4c2f7"));
        if (actionTag.StartsWith("GUARDA", StringComparison.Ordinal))
            return (new Color("183834"), new Color("5ac7aa"), new Color("a3f0db"));
        return (new Color("1c2631"), new Color("4a5d70"), new Color("9fb4c7"));
    }

    private static (Color Bg, Color Border, Color Text) ColorsForOutcome(string outcomeCode) => outcomeCode switch
    {
        "PLAYER_WIN" or "UNPAIRED_PLAYER" or "DAMAGE_PLAYER" => (new Color("1b3d30"), new Color("5ad49a"), new Color("98f5c4")),
        "ENEMY_WIN" or "UNPAIRED_ENEMY" or "DAMAGE_ENEMY" => (new Color("471d24"), new Color("e86d78"), new Color("ffb0b7")),
        "TIE" => (new Color("3d3516"), new Color("f2ce57"), new Color("ffe999")),
        "DASH" => (new Color("15343c"), new Color("49cedc"), new Color("a3f2fa")),
        _ => (new Color("18232f"), new Color("3f576d"), new Color("9bc0d3"))
    };

    private static void DrawPill(CanvasItem target, Rect2 rect, Color bg, Color border, Font font, string text, int fontSize, Color textColor)
    {
        target.DrawRect(rect, bg, true);
        target.DrawRect(rect, border, false, 1f);
        string fitted = FitText(font, text, fontSize, Math.Max(4f, rect.Size.X - 8f));
        float textY = rect.Position.Y + (rect.Size.Y + fontSize * 0.72f) * 0.5f;
        target.DrawString(font, new Vector2(rect.Position.X + 4f, textY), fitted, HorizontalAlignment.Center, rect.Size.X - 8f, fontSize, textColor);
    }

    private static void DrawCoinMedallion(CanvasItem target, Vector2 center, float radius, DuelView.ToolLiveCoinInfo coin, Font font)
    {
        Color fill;
        Color ring;
        Color fg;
        if (coin.Destroyed)
        {
            fill = new Color("2a1418");
            ring = new Color("7d3b45");
            fg = new Color("8c5d63");
        }
        else if (coin.Heads == true)
        {
            fill = new Color("eab844");
            ring = new Color("fff0a8");
            fg = new Color("1b1408");
        }
        else if (coin.Heads == false)
        {
            fill = new Color("4d7da6");
            ring = new Color("9cccf2");
            fg = new Color("eef7ff");
        }
        else
        {
            fill = new Color("161e28");
            ring = new Color("4c6175");
            fg = new Color("7f97ad");
        }

        if (coin.ActiveInStep)
        {
            Color halo = coin.Spinning ? new Color("f5be49") : new Color("ffffff", 0.9f);
            target.DrawCircle(center, radius + 3.2f, new Color(halo, 0.28f));
            target.DrawArc(center, radius + 2.6f, 0f, Mathf.Tau, 28, halo, 1.6f);
        }

        target.DrawCircle(center, radius, fill);
        target.DrawArc(center, radius, 0f, Mathf.Tau, 28, ring, coin.ActiveInStep ? 1.8f : 1.2f);

        string label = coin.Power is int p ? p.ToString() : coin.Index.ToString();
        int fontSize = label.Length >= 2 ? 10 : 11;
        target.DrawString(font, new Vector2(center.X - radius, center.Y + 4f), label, HorizontalAlignment.Center, radius * 2f, fontSize, fg);

        if (coin.Destroyed)
        {
            float d = radius * 0.68f;
            target.DrawLine(center - new Vector2(d, d), center + new Vector2(d, d), new Color("ef7882"), 1.8f);
            target.DrawLine(center + new Vector2(-d, d), center + new Vector2(d, -d), new Color("ef7882"), 1.8f);
        }
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        if (w < 20f || h < 20f) return;

        DrawRect(new Rect2(0, 0, w, h), new Color("0f1721"), true);
        DrawRect(new Rect2(0.5f, 0.5f, w - 1f, h - 1f), new Color("2d4256"), false, 1f);
        DrawLine(new Vector2(1, 1), new Vector2(w - 1, 1), new Color("49cedc", 0.30f), 1.5f);

        float leftW = MathF.Round(w * 0.35f);
        float centerW = MathF.Round(w * 0.30f);
        float rightX = leftW + centerW;
        float rightW = MathF.Max(1f, w - rightX);

        DrawLine(new Vector2(leftW, 6f), new Vector2(leftW, h - 6f), new Color("293c4d"), 1f);
        DrawLine(new Vector2(rightX, 6f), new Vector2(rightX, h - 6f), new Color("293c4d"), 1f);

        var s = Snapshot;
        if (s is null) return;

        Font titleFont = IAPunkTheme.Title;
        Font bodyFont = IAPunkTheme.Body;

        DrawActorColumn(true, new Rect2(0, 0, leftW, h), s.Player, titleFont, bodyFont);
        DrawCenterColumn(new Rect2(leftW, 0, centerW, h), s, titleFont, bodyFont);
        DrawActorColumn(false, new Rect2(rightX, 0, rightW, h), s.Enemy, titleFont, bodyFont);
    }

    private void DrawActorColumn(bool isPlayer, Rect2 rect, DuelView.ToolLiveActorStatus st, Font titleFont, Font bodyFont)
    {
        bool isSelected = SelectedActor == st.Actor;
        if (isSelected)
        {
            Color selColor = isPlayer ? new Color("e6bd72") : new Color("e07880");
            float barX = isPlayer ? rect.Position.X + 2f : rect.End.X - 4f;
            DrawRect(new Rect2(barX, rect.Position.Y + 4f, 2.5f, rect.Size.Y - 8f), selColor, true);
        }

        float pad = 8f;
        float innerX = rect.Position.X + pad;
        float innerW = Math.Max(40f, rect.Size.X - pad * 2f);
        float topY = rect.Position.Y + 6f;
        float pillH = 20f;

        var actionColors = ColorsForAction(st.ActionTag);
        string slotText = FormatSlot(st.RulerSlot);
        float slotW = MathF.Min(42f, MathF.Max(30f, bodyFont.GetStringSize(slotText, HorizontalAlignment.Left, -1, 11).X + 12f));
        float actionTextW = titleFont.GetStringSize(st.ActionTag, HorizontalAlignment.Left, -1, 11).X + 14f;
        float maxBadgeBudget = innerW * 0.62f;
        float actionW = Math.Clamp(actionTextW, 56f, MathF.Max(56f, maxBadgeBudget - slotW - 4f));

        if (isPlayer)
        {
            float slotX = rect.End.X - pad - slotW;
            float actionX = slotX - 4f - actionW;
            float nameMaxW = Math.Max(20f, actionX - innerX - 6f);
            string name = FitText(titleFont, st.Name, 12, nameMaxW);
            DrawString(titleFont, new Vector2(innerX, topY + 14f), name, HorizontalAlignment.Left, nameMaxW, 12, new Color("f0deb8"));
            DrawPill(this, new Rect2(actionX, topY, actionW, pillH), actionColors.Bg, actionColors.Border, titleFont, st.ActionTag, 10, actionColors.Text);
            DrawPill(this, new Rect2(slotX, topY, slotW, pillH), new Color("11232d"), new Color("3d8e9c"), bodyFont, slotText, 11, new Color("66dfed"));
        }
        else
        {
            float slotX = innerX;
            float actionX = slotX + slotW + 4f;
            float nameX = actionX + actionW + 6f;
            float nameMaxW = Math.Max(20f, rect.End.X - pad - nameX);
            string name = FitText(titleFont, st.Name, 12, nameMaxW);
            DrawPill(this, new Rect2(slotX, topY, slotW, pillH), new Color("11232d"), new Color("3d8e9c"), bodyFont, slotText, 11, new Color("66dfed"));
            DrawPill(this, new Rect2(actionX, topY, actionW, pillH), actionColors.Bg, actionColors.Border, titleFont, st.ActionTag, 10, actionColors.Text);
            DrawString(titleFont, new Vector2(nameX, topY + 14f), name, HorizontalAlignment.Right, nameMaxW, 12, new Color("f0bac2"));
        }

        // Bottom row: coins + frame detail
        float rowCenterY = rect.Position.Y + 46f;
        float r = 10.5f;
        float spacing = 24f;
        int coinCount = st.Coins.Length;
        float coinsSpan = coinCount > 0 ? coinCount * spacing : 0f;
        float detailWidth = Math.Max(0f, innerW - coinsSpan - 8f);

        if (isPlayer)
        {
            float cx = innerX + r + 2f;
            for (int i = 0; i < coinCount; i++)
            {
                if (cx + r > rect.End.X - pad) break;
                DrawCoinMedallion(this, new Vector2(cx, rowCenterY), r, st.Coins[i], titleFont);
                cx += spacing;
            }
            if (detailWidth >= 32f)
            {
                float detailX = innerX + coinsSpan + 6f;
                string detail = FitText(bodyFont, st.ActionDetail, 11, detailWidth);
                DrawString(bodyFont, new Vector2(detailX, rowCenterY + 4f), detail, HorizontalAlignment.Right, detailWidth, 11, new Color("9ab7ca"));
            }
        }
        else
        {
            float cx = rect.End.X - pad - r - 2f;
            for (int i = 0; i < coinCount; i++)
            {
                if (cx - r < innerX) break;
                DrawCoinMedallion(this, new Vector2(cx, rowCenterY), r, st.Coins[i], titleFont);
                cx -= spacing;
            }
            if (detailWidth >= 32f)
            {
                string detail = FitText(bodyFont, st.ActionDetail, 11, detailWidth);
                DrawString(bodyFont, new Vector2(innerX, rowCenterY + 4f), detail, HorizontalAlignment.Left, detailWidth, 11, new Color("9ab7ca"));
            }
        }
    }

    private void DrawCenterColumn(Rect2 rect, DuelView.ToolLiveCombatSnapshot s, Font titleFont, Font bodyFont)
    {
        float pad = 8f;
        float innerX = rect.Position.X + pad;
        float innerW = Math.Max(30f, rect.Size.X - pad * 2f);

        string phase = FitText(titleFont, s.PhaseLabel, 11, innerW);
        DrawString(titleFont, new Vector2(innerX, rect.Position.Y + 15f), phase, HorizontalAlignment.Center, innerW, 11, new Color("74d5e3"));

        var oc = ColorsForOutcome(s.OutcomeCode);
        DrawPill(this, new Rect2(innerX, rect.Position.Y + 21f, innerW, 23f), oc.Bg, oc.Border, titleFont, s.OutcomeBadge, 11, oc.Text);

        string sub = FitText(bodyFont, s.ClashSummary, 10, innerW);
        DrawString(bodyFont, new Vector2(innerX, rect.Position.Y + 59f), sub, HorizontalAlignment.Center, innerW, 10, new Color("b0c4d4"));
    }
}
