using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Godot;

/// <summary>Expandable 5-lane per-frame event bar (Screen Impact, Motion Sound, Yellow Contact, Red Contact, Preparation Point).</summary>
public partial class FrameEventTrackBar : Control
{
    public JsonObject? Animation;
    public int SelectedFrame;
    public event Action<int>? FrameSelected;

    private readonly List<Rect2> columns = [];
    private const float LabelWidth = 136f;
    private const float HeaderHeight = 24f;

    public override void _Ready()
    {
        FocusMode = FocusModeEnum.All;
        MouseFilter = MouseFilterEnum.Stop;
        MouseDefaultCursorShape = CursorShape.PointingHand;
        ClipContents = true;
        Resized += QueueRedraw;
        TooltipText = "Clique em qualquer coluna para ir ao frame e marcar Impacto, Som, Colisão Amarela, Colisão Vermelha ou Preparação.";
    }

    public override void _Draw()
    {
        columns.Clear();
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("15181f"));
        DrawRect(new Rect2(Vector2.Zero, Size), IAPunkTheme.Ink, false, 2);

        if (Animation?["frames"] is not JsonArray fs || fs.Count == 0)
        {
            DrawString(ThemeDB.FallbackFont, new Vector2(16, Size.Y * 0.5f + 5), "Sem frames carregados na animação.", HorizontalAlignment.Left, -1, 14, IAPunkTheme.Muted);
            return;
        }

        int count = fs.Count;
        float trackWidth = Math.Max(60f, Size.X - LabelWidth - 10f);
        float colWidth = trackWidth / count;
        float rowHeight = (Size.Y - HeaderHeight - 6f) / 5f;

        var rows = new (string Label, Color Color)[]
        {
            ("Impacto Tela", new Color("ff9e3d")),
            ("Som Mov.", new Color("5ad2f4")),
            ("Colisão Amarela", new Color("ffdc39")),
            ("Colisão Verm.", new Color("ff455b")),
            ("Preparação", new Color("52e0a8"))
        };

        DrawRect(new Rect2(0, 0, Size.X, HeaderHeight), new Color("1e232c"));
        DrawLine(new Vector2(LabelWidth, 0), new Vector2(LabelWidth, Size.Y), IAPunkTheme.Ink, 2);
        DrawLine(new Vector2(0, HeaderHeight), new Vector2(Size.X, HeaderHeight), IAPunkTheme.Ink, 2);
        DrawString(ThemeDB.FallbackFont, new Vector2(10, 17), "EVENTO / FRAME", HorizontalAlignment.Left, LabelWidth - 14, 12, IAPunkTheme.Bone);

        for (int r = 0; r < rows.Length; r++)
        {
            float ry = HeaderHeight + r * rowHeight;
            DrawLine(new Vector2(0, ry), new Vector2(Size.X, ry), new Color(1, 1, 1, 0.08f), 1);
            DrawCircle(new Vector2(14, ry + rowHeight * 0.5f), 4.5f, rows[r].Color);
            DrawString(ThemeDB.FallbackFont, new Vector2(24, ry + rowHeight * 0.5f + 4), rows[r].Label, HorizontalAlignment.Left, LabelWidth - 28, 12, rows[r].Color);
        }

        var impactSet = Threadbound.Presentation.CharacterAnimationProfile.ImpactFrames(Animation);
        for (int i = 0; i < count; i++)
        {
            float x = LabelWidth + i * colWidth;
            var colRect = new Rect2(x, 0, Math.Max(4f, colWidth - 1f), Size.Y);
            columns.Add(colRect);

            bool sel = i == SelectedFrame;
            if (sel)
            {
                DrawRect(new Rect2(x, 0, colWidth, Size.Y), new Color(0.88f, 0.72f, 0.35f, 0.16f));
                DrawRect(new Rect2(x, 1, colWidth, Size.Y - 2), IAPunkTheme.Hazard, false, 2);
            }
            else if (i % 2 == 1)
            {
                DrawRect(new Rect2(x, HeaderHeight, colWidth, Size.Y - HeaderHeight), new Color(1, 1, 1, 0.025f));
            }

            DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), new Color(0, 0, 0, 0.45f), 1);
            DrawString(ThemeDB.FallbackFont, new Vector2(x + 2, 17), (i + 1).ToString(), HorizontalAlignment.Center, Math.Max(10, colWidth - 4), 12, sel ? IAPunkTheme.BoneHover : IAPunkTheme.Paper);

            var frame = fs[i]?.AsObject();
            bool hasImpact = impactSet.Contains(i);
            var (sndClash, sndDmg, _) = Threadbound.Presentation.CharacterAnimationProfile.FrameSounds(frame);
            bool hasSound = sndClash.Length > 0 || sndDmg.Length > 0;
            string soundGlyph = sndClash.Length > 0 && sndDmg.Length > 0 ? "♪" : sndClash.Length > 0 ? "C" : "D";
            bool hasYellow = frame?["contacts"]?["offense"] is not null;
            bool hasRed = frame?["contacts"]?["receiver"] is not null;
            bool hasPrep = Threadbound.Presentation.CharacterAnimationProfile.IsPrepFrame(frame);
            int prepSlot = Threadbound.Presentation.CharacterAnimationProfile.PrepSlot(frame);
            string prepGlyph = prepSlot == 0 ? "0" : prepSlot.ToString();

            float cx = x + colWidth * 0.5f;
            void Marker(int rowIdx, bool active, Color color, string glyph)
            {
                if (!active) return;
                float cy = HeaderHeight + rowIdx * rowHeight + rowHeight * 0.5f;
                DrawCircle(new Vector2(cx, cy), Math.Min(7.5f, rowHeight * 0.38f), color);
                DrawCircle(new Vector2(cx, cy), Math.Min(7.5f, rowHeight * 0.38f), IAPunkTheme.Ink, false, 1.5f);
                if (colWidth >= 26)
                    DrawString(ThemeDB.FallbackFont, new Vector2(x, cy + 4), glyph, HorizontalAlignment.Center, colWidth, 10, new Color("101316"));
            }

            Marker(0, hasImpact, rows[0].Color, "★");
            Marker(1, hasSound, rows[1].Color, soundGlyph);
            Marker(2, hasYellow, rows[2].Color, "A");
            Marker(3, hasRed, rows[3].Color, "V");
            Marker(4, hasPrep, rows[4].Color, prepGlyph);
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            for (int i = 0; i < columns.Count; i++)
            {
                if (columns[i].HasPoint(mb.Position))
                {
                    SelectedFrame = i;
                    QueueRedraw();
                    FrameSelected?.Invoke(i);
                    AcceptEvent();
                    return;
                }
            }
        }
    }
}
