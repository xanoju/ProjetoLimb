using Godot;

namespace Threadbound.BoneRigStudio;

/// <summary>
/// Dope-sheet timeline: a frame ruler with the playhead and one row per bone showing its keys.
/// Click/drag the ruler to scrub, click a row to select its bone, drag a key to retime it,
/// double-click a row to key that bone at the clicked frame.
/// </summary>
internal sealed partial class BoneRigTimeline : Control
{
    private const float Header = 176f, Ruler = 26f, RowHeight = 21f;

    public BoneRigDocument? Document;
    public RigAnimation? Animation;
    public float Frame;
    public string? Selected;

    public event Action<int>? FrameRequested;
    public event Action<string>? BoneSelected;
    public event Action<string, int, int>? KeyMoved;
    public event Action<string, int>? KeyInsertRequested;

    private float scrollY;
    private bool scrubbing;
    private (string Bone, int From)? draggingKey;
    private int dragTarget;

    public override void _Ready()
    {
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
        CustomMinimumSize = new Vector2(0, 180);
    }

    private List<(RigBone Bone, int Depth)> Rows => Document?.Hierarchy() ?? [];
    private int Frames => Math.Max(1, Animation?.Frames ?? 1);
    private float FrameWidth => Math.Max(3f, (Size.X - Header - 14f) / Frames);
    private float XOf(float frame) => Header + 6f + frame * FrameWidth + FrameWidth / 2f;
    private int FrameAt(float x) => Math.Clamp((int)MathF.Floor((x - Header - 6f) / FrameWidth), 0, Frames - 1);
    private float MaxScroll => Math.Max(0f, Rows.Count * RowHeight - (Size.Y - Ruler));

    public override void _Draw()
    {
        var font = ThemeDB.FallbackFont;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("15181d"));
        if (Document is null || Animation is null)
        {
            DrawString(font, new Vector2(16, 40), "Sem animação — crie uma em \"+ Nova\".", HorizontalAlignment.Left, -1, 14, IAPunkTheme.Muted);
            return;
        }

        var rows = Rows;
        float fw = FrameWidth;
        // Frame columns.
        for (int f = 0; f < Frames; f++)
        {
            float x = Header + 6f + f * fw;
            if (f % 2 == 1) DrawRect(new Rect2(x, Ruler, fw, Size.Y - Ruler), new Color(1, 1, 1, 0.018f));
            bool major = f % 5 == 0;
            DrawLine(new Vector2(x, Ruler - (major ? 10 : 5)), new Vector2(x, Size.Y), new Color(1, 1, 1, major ? 0.09f : 0.035f));
        }
        float end = Header + 6f + Frames * fw;
        DrawLine(new Vector2(end, 0), new Vector2(end, Size.Y), new Color(IAPunkTheme.Coral, 0.7f), 2f);

        // Rows.
        for (int i = 0; i < rows.Count; i++)
        {
            float y = Ruler + i * RowHeight - scrollY;
            if (y + RowHeight < Ruler || y > Size.Y) continue;
            var (bone, depth) = rows[i];
            bool selected = bone.Id == Selected;
            if (selected) DrawRect(new Rect2(0, y, Size.X, RowHeight), new Color(IAPunkTheme.Hazard, 0.13f));
            else if (i % 2 == 0) DrawRect(new Rect2(0, y, Size.X, RowHeight), new Color(1, 1, 1, 0.025f));
            string label = string.IsNullOrEmpty(bone.Label) ? bone.Id : bone.Label;
            DrawString(font, new Vector2(8 + depth * 11, y + 15), label, HorizontalAlignment.Left, Header - 12 - depth * 11, 13,
                selected ? IAPunkTheme.Hazard : bone.Visible ? IAPunkTheme.Paper : IAPunkTheme.Steel);

            var track = Animation.Track(bone.Id);
            if (track is null) continue;
            for (int k = 0; k < track.Keys.Count; k++)
            {
                var key = track.Keys[k];
                if (draggingKey is { } d && d.Bone == bone.Id && d.From == key.Frame) continue;
                if (k + 1 < track.Keys.Count)
                {
                    var next = track.Keys[k + 1];
                    bool hold = key.Ease == RigEase.Step || SameValues(key, next);
                    DrawLine(new Vector2(XOf(key.Frame), y + RowHeight / 2), new Vector2(XOf(next.Frame), y + RowHeight / 2),
                        new Color(IAPunkTheme.Cyan, hold ? 0.12f : 0.3f), hold ? 1f : 2f);
                }
                DrawKey(XOf(key.Frame), y + RowHeight / 2, key, (int)MathF.Round(Frame) == key.Frame, selected);
            }
            if (draggingKey is { } drag && drag.Bone == bone.Id && track.Keys.FirstOrDefault(k => k.Frame == drag.From) is { } moving)
                DrawKey(XOf(dragTarget), y + RowHeight / 2, moving, true, true);
        }

        // Header separator, ruler and playhead.
        DrawRect(new Rect2(0, 0, Size.X, Ruler), new Color("1d2128"));
        for (int f = 0; f < Frames; f += fw >= 14 ? 5 : fw >= 6 ? 10 : 20)
            DrawString(font, new Vector2(Header + 6f + f * fw + 2, 17), f.ToString(), HorizontalAlignment.Left, -1, 11, IAPunkTheme.Muted);
        DrawString(font, new Vector2(8, 18), $"{Animation.Name} · {Frames} fr · {Animation.Fps} fps", HorizontalAlignment.Left, Header - 12, 12, IAPunkTheme.Cyan);
        DrawLine(new Vector2(Header, 0), new Vector2(Header, Size.Y), new Color(1, 1, 1, 0.15f));
        float px = XOf(Frame);
        DrawLine(new Vector2(px, 0), new Vector2(px, Size.Y), IAPunkTheme.Coral, 2f);
        DrawColoredPolygon([new Vector2(px - 7, 0), new Vector2(px + 7, 0), new Vector2(px, 10)], IAPunkTheme.Coral);
    }

    private static bool SameValues(RigKey a, RigKey b) =>
        a.Rotation == b.Rotation && a.X == b.X && a.Y == b.Y && a.ScaleX == b.ScaleX && a.ScaleY == b.ScaleY && a.Visible == b.Visible && a.Z == b.Z;

    private void DrawKey(float x, float y, RigKey key, bool current, bool rowSelected)
    {
        float r = rowSelected ? 6f : 5f;
        Vector2[] shape = key.Ease == RigEase.Step
            ? [new(x - r + 1, y - r + 1), new(x + r - 1, y - r + 1), new(x + r - 1, y + r - 1), new(x - r + 1, y + r - 1)]
            : [new(x, y - r), new(x + r, y), new(x, y + r), new(x - r, y)];
        var fill = current ? IAPunkTheme.Hazard : !key.Visible ? IAPunkTheme.Steel : IAPunkTheme.Cyan;
        DrawColoredPolygon(shape, fill);
        DrawPolyline([.. shape, shape[0]], new Color(0, 0, 0, 0.85f), 1f);
    }

    private (string Bone, int Frame)? KeyAt(Vector2 position)
    {
        if (Animation is null || position.Y < Ruler) return null;
        int row = (int)((position.Y - Ruler + scrollY) / RowHeight);
        var rows = Rows;
        if (row < 0 || row >= rows.Count) return null;
        var track = Animation.Track(rows[row].Bone.Id);
        var key = track?.Keys.OrderBy(k => MathF.Abs(XOf(k.Frame) - position.X)).FirstOrDefault();
        return key is not null && MathF.Abs(XOf(key.Frame) - position.X) <= Math.Max(6f, FrameWidth / 2f)
            ? (rows[row].Bone.Id, key.Frame) : null;
    }

    private string? RowBone(Vector2 position)
    {
        if (position.Y < Ruler) return null;
        int row = (int)((position.Y - Ruler + scrollY) / RowHeight);
        var rows = Rows;
        return row >= 0 && row < rows.Count ? rows[row].Bone.Id : null;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (Document is null || Animation is null) return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
                if (wheel.CtrlPressed || wheel.ShiftPressed)
                    FrameRequested?.Invoke(Math.Clamp((int)MathF.Round(Frame) + (wheel.ButtonIndex == MouseButton.WheelUp ? -1 : 1), 0, Frames - 1));
                else
                    scrollY = Math.Clamp(scrollY + (wheel.ButtonIndex == MouseButton.WheelUp ? -RowHeight * 2 : RowHeight * 2), 0, MaxScroll);
                QueueRedraw();
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                if (press.DoubleClick && press.Position.X > Header && RowBone(press.Position) is { } keyBone)
                {
                    draggingKey = null;
                    scrubbing = false;
                    KeyInsertRequested?.Invoke(keyBone, FrameAt(press.Position.X));
                }
                else if (press.Position.Y < Ruler) { scrubbing = true; FrameRequested?.Invoke(FrameAt(press.Position.X)); }
                else if (press.Position.X > Header && KeyAt(press.Position) is { } hit)
                {
                    BoneSelected?.Invoke(hit.Bone);
                    FrameRequested?.Invoke(hit.Frame);
                    draggingKey = hit;
                    dragTarget = hit.Frame;
                }
                else if (RowBone(press.Position) is { } bone)
                {
                    BoneSelected?.Invoke(bone);
                    if (press.Position.X > Header) { scrubbing = true; FrameRequested?.Invoke(FrameAt(press.Position.X)); }
                }
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false }:
                scrubbing = false;
                if (draggingKey is { } done)
                {
                    draggingKey = null;
                    if (done.From != dragTarget) KeyMoved?.Invoke(done.Bone, done.From, dragTarget);
                    QueueRedraw();
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion motion:
                if (scrubbing) FrameRequested?.Invoke(FrameAt(motion.Position.X));
                else if (draggingKey is not null)
                {
                    dragTarget = FrameAt(motion.Position.X);
                    FrameRequested?.Invoke(dragTarget);
                    QueueRedraw();
                }
                break;
        }
    }
}
