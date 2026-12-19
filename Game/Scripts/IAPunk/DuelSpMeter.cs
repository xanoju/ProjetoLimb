using Godot;

/// <summary>Presentation of the signed SP already reported by the combat snapshot.</summary>
public partial class DuelSpMeter : Control
{
    private int value;

    public void SetSpirit(int spirit)
    {
        if (value == spirit) return;
        value = spirit;
        QueueRedraw();
    }

    public override void _Draw() => DrawFor(this, new Rect2(Vector2.Zero, Size), value, 1);

    public static void DrawFor(CanvasItem canvas, Rect2 area, int spirit, float alpha)
    {
        const int segments = 7;
        float gap = Mathf.Min(3f, area.Size.X / (segments * 4f));
        float width = (area.Size.X - gap * (segments - 1)) / segments;
        if (width <= 0 || area.Size.Y <= 0) return;
        float filled = Mathf.Clamp(Math.Abs(spirit) / 45f, 0, 1) * segments;
        Color ink = new(spirit < 0 ? IAPunkTheme.Rival : IAPunkTheme.Cyan, alpha);
        for (int i = 0; i < segments; i++)
        {
            var segment = new Rect2(area.Position + new Vector2(i * (width + gap), 0), new Vector2(width, area.Size.Y));
            canvas.DrawRect(segment, new Color(IAPunkTheme.Coal, alpha));
            float amount = Mathf.Clamp(filled - (spirit < 0 ? segments - 1 - i : i), 0, 1);
            if (amount <= 0) continue;
            float fill = width * amount;
            float x = spirit < 0 ? segment.End.X - fill : segment.Position.X;
            canvas.DrawRect(new Rect2(x, segment.Position.Y, fill, segment.Size.Y), ink);
        }
    }
}

