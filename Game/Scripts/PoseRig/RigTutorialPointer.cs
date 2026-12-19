using Godot;

namespace Threadbound.PoseRig;

/// <summary>Optional recording overlay driven by the actual Godot mouse events.</summary>
internal sealed partial class RigTutorialPointer : Control
{
    private static readonly Vector2[] Pointer = [new(0, 0), new(0, 20), new(5, 14), new(9, 22), new(13, 20), new(9, 12), new(16, 12)];
    private Vector2 position, click;
    private float pulse;
    private bool pointing, held;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ZIndex = 100;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is not InputEventMouse mouse || !IsVisibleInTree()) return;
        position = GetGlobalTransformWithCanvas().AffineInverse() * mouse.Position;
        pointing = new Rect2(Vector2.Zero, Size).HasPoint(position);
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
        {
            held = button.Pressed;
            if (held)
            {
                click = position;
                pulse = .85f;
                GD.Print($"POSE_TUTORIAL_CLICK {Time.GetUnixTimeFromSystem():0.000}");
            }
        }
        else if (@event is InputEventMouseMotion motion) held = motion.ButtonMask.HasFlag(MouseButtonMask.Left);
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (pulse <= 0) return;
        pulse = Math.Max(0, pulse - (float)delta);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (pulse > 0)
        {
            float opacity = pulse / .85f;
            DrawCircle(click, 11 + (1 - opacity) * 12, new Color("ffcf54", opacity), false, 3, true);
        }
        if (!pointing) return;
        if (held) DrawCircle(position, 9, new Color("6ee8d6", .9f), false, 2, true);
        var points = Pointer.Select(point => point + position).ToArray();
        DrawColoredPolygon(points, new Color("fff3d4"));
        DrawPolyline([..points, points[0]], new Color("161715"), 2, true);
    }
}
