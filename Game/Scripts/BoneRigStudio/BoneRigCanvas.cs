using Godot;

namespace Threadbound.BoneRigStudio;

/// <summary>
/// Stage of the bone rig studio: draws the rigid parts at the current frame (plus onion skins), the bone overlay,
/// and turns mouse drags into pose edits (rotate / Shift move / Ctrl scale) or, in skeleton mode, pivot edits.
/// </summary>
internal sealed partial class BoneRigCanvas : Control
{
    internal enum DragKind { None, Rotate, Move, Scale, Pivot, ShapeMove, ShapeEnd, Pan }

    public BoneRigDocument? Document;
    public RigAnimation? Animation;
    public float Frame;
    public string? Selected;
    public bool SkeletonMode;
    public bool ShowBones = true;
    public int OnionCount;
    public int OnionStep = 4;
    /// <summary>Part textures/images keyed by PNG file name (<see cref="RigBone.Image"/>).</summary>
    public readonly Dictionary<string, Texture2D> Textures = new();
    public readonly Dictionary<string, Image> Images = new();

    public bool HasSprite(RigBone bone) => bone.Image is not null && Textures.ContainsKey(bone.Image);
    private Image? ImageOf(RigBone bone) => bone.Image is not null && Images.TryGetValue(bone.Image, out var image) ? image : null;
    /// <summary>Capsule for a sprite-less bone (a small knob at the joint when it has none).</summary>
    private static RigShape ShapeOf(RigBone bone) => bone.Shape ?? new RigShape(bone.PivotX, bone.PivotY, bone.PivotX, bone.PivotY, 10f);

    /// <summary>Bone clicked (null = empty area).</summary>
    public event Action<string?>? BoneClicked;
    /// <summary>Drag started on the selected bone: the host snapshots for undo.</summary>
    public event Action<string, DragKind>? EditStarted;
    /// <summary>New pose for a bone during an animate-mode drag.</summary>
    public event Action<string, BonePose>? PoseEdited;
    /// <summary>New rest pivot during a skeleton-mode drag.</summary>
    public event Action<string, Vector2>? PivotEdited;
    /// <summary>New placeholder capsule during a skeleton-mode Shift/Ctrl drag.</summary>
    public event Action<string, RigShape>? ShapeEdited;
    public event Action? EditFinished;

    private float zoom = 1f;
    private Vector2 pan;
    private bool userMovedView;
    private DragKind drag;
    private Vector2 dragStartMouse;
    private Vector2 dragStartPan;
    private BonePose dragStartPose;
    private Vector2 dragStartPivot;
    private RigShape? dragStartShape;
    private Transform2D dragParentWorld = Transform2D.Identity;
    private Vector2 dragPivotWorld;

    public float Zoom => zoom;

    public override void _Ready()
    {
        ClipContents = true;
        FocusMode = FocusModeEnum.Click;
        MouseFilter = MouseFilterEnum.Stop;
        Resized += () => { if (!userMovedView) Fit(); };
    }

    public void Fit()
    {
        userMovedView = false;
        if (Document is null || Size.X < 10 || Size.Y < 10) return;
        var bounds = ContentBounds();
        zoom = Math.Clamp(Math.Min(Size.X / (bounds.Size.X + 80), Size.Y / (bounds.Size.Y + 80)), 0.1f, 8f);
        pan = Size / 2 - bounds.GetCenter() * zoom;
        QueueRedraw();
    }

    /// <summary>Re-frames unless the user zoomed or panned by hand.</summary>
    public void FitIfAuto()
    {
        if (!userMovedView) Fit();
    }

    private Rect2 ContentBounds()
    {
        Rect2? bounds = null;
        foreach (var image in Images.Values)
        {
            var used = image.GetUsedRect();
            if (used.Size == Vector2I.Zero) continue;
            var rect = new Rect2(used.Position, used.Size);
            bounds = bounds?.Merge(rect) ?? rect;
        }
        if (Document is not null)
            foreach (var bone in Document.Bones.Where(b => b.Visible && !HasSprite(b)))
            {
                var rect = ShapeOf(bone).Bounds;
                bounds = bounds?.Merge(rect) ?? rect;
            }
        return bounds ?? new Rect2(0, 0, Document?.CanvasWidth ?? 960, Document?.CanvasHeight ?? 544);
    }

    private Transform2D View => new(0f, new Vector2(zoom, zoom), 0f, pan);
    private Vector2 ToCanvas(Vector2 control) => (control - pan) / zoom;
    private RigAnimation? ActiveAnimation => SkeletonMode ? null : Animation;

    public Dictionary<string, (Transform2D World, BonePose Pose)> EvaluateNow() =>
        Document!.Evaluate(ActiveAnimation, Frame);

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("1b1f26"));
        if (Document is null) return;
        DrawSetTransformMatrix(View);
        DrawRect(new Rect2(0, 0, Document.CanvasWidth, Document.CanvasHeight), new Color("232831"));
        DrawRect(new Rect2(0, 0, Document.CanvasWidth, Document.CanvasHeight), new Color("3a414c"), false, 1f / zoom);
        float ground = ContentBounds().End.Y;
        DrawLine(new Vector2(0, ground), new Vector2(Document.CanvasWidth, ground), new Color(1, 1, 1, 0.12f), 1f / zoom);

        if (!SkeletonMode && Animation is not null && OnionCount > 0)
            for (int i = OnionCount; i >= 1; i--)
            {
                float alpha = 0.28f / i;
                DrawPose(OnionFrame(-i * OnionStep), new Color(1f, 0.35f, 0.35f, alpha));
                DrawPose(OnionFrame(i * OnionStep), new Color(0.35f, 1f, 0.55f, alpha));
            }

        var evaluated = EvaluateNow();
        DrawPose(evaluated, Colors.White, true);
        if (ShowBones || SkeletonMode) DrawBones(evaluated);
        DrawSetTransformMatrix(Transform2D.Identity);
    }

    private Dictionary<string, (Transform2D World, BonePose Pose)> OnionFrame(int delta)
    {
        int frames = Animation!.Frames;
        float f = Frame + delta;
        f = Animation.Loop ? ((f % frames) + frames) % frames : Math.Clamp(f, 0, frames - 1);
        return Document!.Evaluate(Animation, f);
    }

    private void DrawPose(Dictionary<string, (Transform2D World, BonePose Pose)> evaluated, Color modulate, bool primary = false)
    {
        foreach (var bone in Document!.DrawOrder(evaluated))
        {
            var (world, pose) = evaluated[bone.Id];
            if (!pose.Visible) continue;
            DrawSetTransformMatrix(View * world);
            if (bone.Image is not null && Textures.TryGetValue(bone.Image, out var texture))
                DrawTexture(texture, Vector2.Zero, modulate);
            else
            {
                bool selected = primary && bone.Id == Selected;
                var fill = selected ? ShapeColor(bone).Lerp(IAPunkTheme.Hazard, 0.35f) : ShapeColor(bone);
                DrawCapsule(ShapeOf(bone), fill * modulate, selected);
            }
        }
        DrawSetTransformMatrix(View);
    }

    /// <summary>Mannequin colours: face features dark, hair darker grey, left limbs cool, right limbs warm, centre neutral.</summary>
    private static Color ShapeColor(RigBone bone) =>
        bone.Id.StartsWith("eye") || bone.Id is "brows" or "mouth" ? new Color("2b3038")
        : bone.Id.Contains("hair") ? new Color("767e88")
        : bone.Id.EndsWith("-left") || bone.Id.EndsWith("_esq") ? new Color("6f8fb3")
        : bone.Id.EndsWith("-right") || bone.Id.EndsWith("_dir") ? new Color("c08a5c")
        : new Color("9aa3ad");

    private void DrawCapsule(RigShape shape, Color fill, bool highlight)
    {
        var points = CapsulePoints(shape);
        DrawColoredPolygon(points, fill);
        var outline = new Vector2[points.Length + 1];
        points.CopyTo(outline, 0);
        outline[^1] = points[0];
        DrawPolyline(outline, highlight ? IAPunkTheme.Hazard : new Color(0, 0, 0, 0.55f * fill.A), (highlight ? 2.5f : 1.2f) / zoom);
    }

    private static Vector2[] CapsulePoints(RigShape shape)
    {
        const int segments = 12;
        var a = shape.A;
        var b = shape.B;
        float r = Math.Max(1f, shape.Radius);
        float angle = a.DistanceTo(b) < 0.01f ? 0f : (b - a).Angle();
        var points = new Vector2[(segments + 1) * 2];
        for (int i = 0; i <= segments; i++)
        {
            float t = angle + Mathf.Pi / 2 + Mathf.Pi * i / segments; // cap around A (facing away from B)
            points[i] = a + Vector2.FromAngle(t) * r;
            float u = angle - Mathf.Pi / 2 + Mathf.Pi * i / segments; // cap around B
            points[segments + 1 + i] = b + Vector2.FromAngle(u) * r;
        }
        return points;
    }

    private void DrawBones(Dictionary<string, (Transform2D World, BonePose Pose)> evaluated)
    {
        DrawSetTransformMatrix(Transform2D.Identity);
        var view = View;
        foreach (var bone in Document!.Bones)
        {
            var head = view * (evaluated[bone.Id].World * bone.Pivot);
            bool selected = bone.Id == Selected;
            if (bone.Parent is not null && Document.Bone(bone.Parent) is { } parent)
            {
                var tail = view * (evaluated[parent.Id].World * parent.Pivot);
                if (tail.DistanceTo(head) > 1f) DrawBoneShape(tail, head, selected || parent.Id == Selected);
            }
            var fill = selected ? IAPunkTheme.Hazard : evaluated[bone.Id].Pose.Visible ? IAPunkTheme.Cyan : IAPunkTheme.Steel;
            DrawCircle(head, selected ? 7f : 5f, new Color(0, 0, 0, 0.75f));
            DrawCircle(head, selected ? 5f : 3.5f, fill);
        }
        if (Selected is not null && Document.Bone(Selected) is { } sel)
        {
            var at = view * (evaluated[sel.Id].World * sel.Pivot);
            DrawString(ThemeDB.FallbackFont, at + new Vector2(10, -10), string.IsNullOrEmpty(sel.Label) ? sel.Id : sel.Label,
                HorizontalAlignment.Left, -1, 14, IAPunkTheme.Hazard);
        }
    }

    private void DrawBoneShape(Vector2 from, Vector2 to, bool highlight)
    {
        var dir = (to - from).Normalized();
        var normal = new Vector2(-dir.Y, dir.X);
        float width = Math.Clamp(from.DistanceTo(to) * 0.12f, 3f, 9f);
        var mid = from + (to - from) * 0.2f;
        var color = highlight ? new Color(IAPunkTheme.Hazard, 0.55f) : new Color(IAPunkTheme.Cyan, 0.35f);
        DrawColoredPolygon([from, mid + normal * width, to, mid - normal * width], color);
        DrawPolyline([from, mid + normal * width, to, mid - normal * width, from], new Color(0, 0, 0, 0.6f), 1f);
    }

    /// <summary>Topmost visible bone whose image is opaque under a canvas point.</summary>
    public string? HitTest(Vector2 canvasPoint)
    {
        if (Document is null) return null;
        var evaluated = EvaluateNow();
        var order = Document.DrawOrder(evaluated);
        for (int i = order.Count - 1; i >= 0; i--)
        {
            var bone = order[i];
            var (world, pose) = evaluated[bone.Id];
            if (!pose.Visible) continue;
            var local = world.AffineInverse() * canvasPoint;
            if (!HasSprite(bone))
            {
                if (ShapeOf(bone).Contains(local)) return bone.Id;
                continue;
            }
            if (ImageOf(bone) is not { } image) continue;
            int x = (int)local.X, y = (int)local.Y;
            if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight()) continue;
            if (image.GetPixel(x, y).A > 0.15f) return bone.Id;
        }
        return null;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (Document is null) return;
        switch (@event)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp or MouseButton.WheelDown, Pressed: true } wheel:
            {
                float factor = wheel.ButtonIndex == MouseButton.WheelUp ? 1.12f : 1f / 1.12f;
                var anchor = ToCanvas(wheel.Position);
                zoom = Math.Clamp(zoom * factor, 0.1f, 12f);
                userMovedView = true;
                pan = wheel.Position - anchor * zoom;
                QueueRedraw();
                AcceptEvent();
                break;
            }
            case InputEventMouseButton { ButtonIndex: MouseButton.Middle or MouseButton.Right } panButton:
                if (panButton.Pressed) { drag = DragKind.Pan; dragStartMouse = panButton.Position; dragStartPan = pan; }
                else if (drag == DragKind.Pan) drag = DragKind.None;
                AcceptEvent();
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } left:
                if (left.Pressed) BeginDrag(left);
                else if (drag != DragKind.None)
                {
                    bool edited = drag is not DragKind.Pan;
                    drag = DragKind.None;
                    if (edited) EditFinished?.Invoke();
                }
                AcceptEvent();
                break;
            case InputEventMouseMotion motion when drag != DragKind.None:
                ContinueDrag(motion.Position);
                AcceptEvent();
                break;
        }
    }

    private void BeginDrag(InputEventMouseButton press)
    {
        GrabFocus();
        var canvasPoint = ToCanvas(press.Position);
        string? hit = HitTest(canvasPoint);
        // Clicking near the selected bone's joint keeps it selected even if another part is on top.
        if (Selected is not null && Document!.Bone(Selected) is { } current)
        {
            var joint = EvaluateNow()[current.Id].World * current.Pivot;
            if (joint.DistanceTo(canvasPoint) * zoom < 10f) hit = current.Id;
        }
        if (hit != Selected) BoneClicked?.Invoke(hit);
        if (hit is null) return;

        var bone = Document!.Bone(hit)!;
        var evaluated = EvaluateNow();
        dragStartMouse = press.Position;
        dragStartPose = evaluated[hit].Pose;
        dragStartPivot = bone.Pivot;
        dragStartShape = ShapeOf(bone).Clone();
        dragParentWorld = bone.Parent is not null ? evaluated[bone.Parent].World : Transform2D.Identity;
        dragPivotWorld = evaluated[hit].World * bone.Pivot;
        bool sketch = SkeletonMode && !HasSprite(bone);
        drag = sketch && press.ShiftPressed ? DragKind.ShapeMove
            : sketch && press.CtrlPressed ? DragKind.ShapeEnd
            : SkeletonMode ? DragKind.Pivot
            : press.ShiftPressed ? DragKind.Move
            : press.CtrlPressed ? DragKind.Scale
            : DragKind.Rotate;
        if (!SkeletonMode && Animation is null) { drag = DragKind.None; return; }
        EditStarted?.Invoke(hit, drag);
    }

    private void ContinueDrag(Vector2 mouse)
    {
        if (drag == DragKind.Pan)
        {
            pan = dragStartPan + (mouse - dragStartMouse);
            userMovedView = true;
            QueueRedraw();
            return;
        }
        if (Selected is null) return;
        var start = ToCanvas(dragStartMouse);
        var now = ToCanvas(mouse);
        switch (drag)
        {
            case DragKind.Rotate:
            {
                float a0 = (start - dragPivotWorld).Angle(), a1 = (now - dragPivotWorld).Angle();
                float delta = Mathf.RadToDeg(Mathf.AngleDifference(a0, a1));
                PoseEdited?.Invoke(Selected, dragStartPose with { Rotation = Mathf.Snapped(dragStartPose.Rotation + delta, 0.1f) });
                break;
            }
            case DragKind.Move:
            {
                var local = dragParentWorld.AffineInverse().BasisXform(now - start);
                var offset = dragStartPose.Offset + local;
                PoseEdited?.Invoke(Selected, dragStartPose with { Offset = new Vector2(Mathf.Snapped(offset.X, 0.1f), Mathf.Snapped(offset.Y, 0.1f)) });
                break;
            }
            case DragKind.Scale:
            {
                float d0 = Math.Max(4f, start.DistanceTo(dragPivotWorld));
                float factor = Math.Clamp(now.DistanceTo(dragPivotWorld) / d0, 0.05f, 20f);
                PoseEdited?.Invoke(Selected, dragStartPose with { Scale = (dragStartPose.Scale * factor).Snapped(new Vector2(0.001f, 0.001f)) });
                break;
            }
            case DragKind.Pivot:
                PivotEdited?.Invoke(Selected, (dragStartPivot + (now - start)).Round());
                break;
            case DragKind.ShapeMove or DragKind.ShapeEnd when dragStartShape is not null:
            {
                var shape = dragStartShape.Clone();
                var delta = (now - start).Round();
                if (drag == DragKind.ShapeMove) shape.A += delta;
                shape.B += delta;
                ShapeEdited?.Invoke(Selected, shape);
                break;
            }
        }
    }
}
