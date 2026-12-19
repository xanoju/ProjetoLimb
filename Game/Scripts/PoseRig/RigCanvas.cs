using Godot;

namespace Threadbound.PoseRig;

internal enum RigTool { Move, Rotate, Resize, Pivot, Rectangle, Paint, Erase, Restore, Split, Stamp, Positive, Negative, SamBox, Select }

internal sealed partial class RigCanvas : Control
{
    internal event Action<Vector2>? Started;
    internal event Action<Vector2>? Dragged;
    internal event Action<Vector2>? Ended;
    internal event Action? Canceled;
    internal RigDocument? Document;
    internal RigRaster? Source;
    internal RigLayers? Layers;
    internal IReadOnlyDictionary<string, PartTransform>? Sample;
    internal string? Selected;
    internal RigTool Tool;
    internal bool Compare;
    internal Vector2 SpriteScale = Vector2.One;
    internal float BrushRadius = 20;
    internal Vector2? StampSource;
    internal IReadOnlyList<(Vector2 Point, bool Positive)> Prompts = [];
    internal Rect2? PromptBox;
    internal string? Warning { get; private set; }
    private Texture2D? sourceTexture, baseTexture;
    private readonly Dictionary<string, Texture2D> textures = [];
    private readonly Dictionary<string, Texture2D> originalTextures = [];
    private RigLayers? loadedLayers;
    private RigRaster? loadedSource;
    private Dictionary<string, Transform2D> matrices = [];
    private Transform2D fit = Transform2D.Identity;
    private Rect2 view;
    private Vector2 pan;
    private Rect2I subject;
    private float zoom = 1;
    private bool framed = true;
    private bool dragging, panning;
    private Vector2 dragStart, pointer;
    private bool pointerInside;
    private readonly List<Vector2> stroke = [];
    private Window? inputWindow;

    public override void _Ready()
    {
        ClipContents = true;
        TextureFilter = TextureFilterEnum.Nearest;
        FocusMode = FocusModeEnum.Click;
        MouseFilter = MouseFilterEnum.Stop;
        MouseEntered += () => { pointerInside = true; QueueRedraw(); };
        MouseExited += () => { pointerInside = false; QueueRedraw(); };
        Resized += LayoutChanged;
        inputWindow = GetWindow();
        inputWindow.FocusExited += ResetInput;
        VisibilityChanged += () => { if (!IsVisibleInTree()) ResetInput(); };
    }

    public override void _ExitTree()
    {
        if (GodotObject.IsInstanceValid(inputWindow)) inputWindow!.FocusExited -= ResetInput;
        mannequinIdleTexture?.Dispose();
        mannequinDashTexture?.Dispose();
    }

    private void ResetInput()
    {
        panning = false;
        TryEndMannequinDrag();
        CancelDrag();
    }

    internal void CancelDrag()
    {
        if (!dragging) return;
        dragging = false;
        stroke.Clear();
        Canceled?.Invoke();
        QueueRedraw();
    }

    internal void UpdateRig(RigDocument? document, RigRaster? source, RigLayers? layers)
    {
        Document = document; Source = source; Layers = layers;
        if (!ReferenceEquals(source, loadedSource))
        {
            loadedSource = source;
            sourceTexture?.Dispose();
            sourceTexture = source is null ? null : Texture(source);
            subject = source is null ? default : RigPixels.SubjectBounds(source);
            framed = true;
            SetFraming();
        }
        if (!ReferenceEquals(layers, loadedLayers))
        {
            loadedLayers = layers;
            baseTexture?.Dispose();
            foreach (var texture in textures.Values) texture.Dispose();
            foreach (var texture in originalTextures.Values) texture.Dispose();
            textures.Clear();
            originalTextures.Clear();
            baseTexture = layers?.Base is { } rest ? Texture(rest.Raster) : null;
            if (layers is not null)
                foreach (var (id, cut) in layers.Parts) textures[id] = Texture(cut.Raster);
            if (layers?.OriginalParts is { } originals)
                foreach (var (id, cut) in originals) originalTextures[id] = Texture(cut.Raster);
        }
        Refit();
    }

    internal Texture2D? Thumbnail(string id) => textures.GetValueOrDefault(id);
    private static Texture2D Texture(RigRaster raster)
    {
        using var image = raster.ToImage();
        return ImageTexture.CreateFromImage(image);
    }

    internal void Refresh()
    {
        MouseDefaultCursorShape = Compare ? CursorShape.Arrow : Tool switch
        {
            RigTool.Select => CursorShape.Arrow,
            RigTool.Move => CursorShape.Move,
            RigTool.Rotate => CursorShape.PointingHand,
            _ => CursorShape.Cross
        };
        Warning = null;
        try
        {
            matrices = Document?.Matrices(Sample) ?? [];
            if (Document is { } document && Layers is { } layers)
                Warning = RigPixels.Clipped(document, layers, Sample, matrices) is { } part ? $"Fora do canvas · {part}" : null;
        }
        catch (InvalidDataException exception)
        {
            matrices = [];
            Warning = exception.Message;
        }
        QueueRedraw();
    }

    private float BaseScale(RigRaster source) =>
        Math.Max(.001f, Math.Min((Size.X - 36) / source.Width, (Size.Y - 36) / source.Height));

    private void LayoutChanged()
    {
        if (framed) SetFraming();
        Refit();
    }

    private void Refit()
    {
        if (Source is { } source)
        {
            float scale = BaseScale(source) * zoom;
            var extent = (Vector2)source.Size * scale;
            view = new Rect2((Size - extent) / 2 + pan, extent);
            fit = new Transform2D(0, new Vector2(scale, scale), 0, view.Position);
        }
        Refresh();
    }

    internal void ResetView()
    {
        framed = true;
        SetFraming();
        Refit();
    }

    internal void FullCanvas()
    {
        framed = false;
        pan = Vector2.Zero;
        zoom = 1;
        Refit();
    }

    private void SetFraming()
    {
        pan = Vector2.Zero; zoom = 1;
        if (Source is not { } image || !subject.HasArea()) return;
        var padding = subject.Grow(Math.Max(24, Math.Max(subject.Size.X, subject.Size.Y) / 10));
        float scale = BaseScale(image);
        float fitSubject = Math.Min((Size.X - 36) / padding.Size.X, (Size.Y - 36) / padding.Size.Y);
        zoom = Math.Clamp(fitSubject / scale, 1, 6);
        pan = ((Vector2)image.Size / 2 - (Vector2)subject.GetCenter()) * (scale * zoom);
    }

    internal bool MaskView => Tool is RigTool.Rectangle or RigTool.Paint or RigTool.Erase or RigTool.Restore or RigTool.Split
        or RigTool.Stamp or RigTool.Positive or RigTool.Negative or RigTool.SamBox;

    internal Vector2 LocalPoint(string? id, Vector2 sourcePoint) =>
        id is not null && !MaskView && matrices.TryGetValue(id, out var matrix) ? matrix.AffineInverse() * sourcePoint : sourcePoint;

    internal Vector2 ParentPoint(RigPart part, Vector2 sourcePoint) =>
        part.ParentId is { } parent && matrices.TryGetValue(parent, out var matrix) ? matrix.AffineInverse() * sourcePoint : sourcePoint;

    internal string? Hit(Vector2 p)
    {
        if (Document is null || Layers is null) return null;
        foreach (var part in Document.Parts.Reverse())
        {
            if (!part.Visible || TransformOf(part).Opacity <= 0 || !Layers.Parts.TryGetValue(part.Id, out var cut)) continue;
            var local = LocalPoint(part.Id, p) - (Vector2)cut.Bounds.Position;
            int x = Mathf.FloorToInt(local.X), y = Mathf.FloorToInt(local.Y);
            if (x >= 0 && y >= 0 && x < cut.Raster.Width && y < cut.Raster.Height && cut.Raster.Rgba[(y * cut.Raster.Width + x) * 4 + 3] > 8)
                return part.Id;
        }
        return null;
    }

    private PartTransform TransformOf(RigPart part) => Sample is null ? part.Transform : Sample.GetValueOrDefault(part.Id) ?? part.Rest;
    internal Vector2 CanvasPoint(Vector2 sourcePoint) => SpriteFit * sourcePoint;

    private Transform2D SpriteTransformMatrix()
    {
        if (SpriteScale == Vector2.One || Source is null) return Transform2D.Identity;
        Vector2 groundAnchor = subject.HasArea()
            ? new Vector2(subject.GetCenter().X, subject.End.Y)
            : new Vector2(Source.Width * 0.5f, Source.Height * 0.90f);
        return new Transform2D(0f, SpriteScale, 0f, groundAnchor - groundAnchor * SpriteScale);
    }

    private Transform2D SpriteFit => fit * SpriteTransformMatrix();

    internal bool OnGestureTarget(Vector2 at, RigPart part)
    {
        if (!part.Visible || TransformOf(part).Opacity <= 0 || !matrices.TryGetValue(part.Id, out var transform)
            || Layers is null || !Layers.Parts.TryGetValue(part.Id, out var cut)) return false;
        if (Tool == RigTool.Pivot || ((Rect2)cut.Bounds).HasPoint(transform.AffineInverse() * at)) return true;
        var display = SpriteFit * transform;
        var pointerAt = SpriteFit * at;
        if (Tool == RigTool.Rotate) return RotationHandle(display, cut.Bounds).DistanceTo(pointerAt) <= 14;
        return Tool == RigTool.Resize && Corners(cut.Bounds).Any(p => (display * p).DistanceTo(pointerAt) <= 14);
    }

    private static Vector2[] Corners(Rect2 rect) =>
        [rect.Position, new Vector2(rect.End.X, rect.Position.Y), rect.End, new Vector2(rect.Position.X, rect.End.Y)];

    private static Vector2 RotationHandle(Transform2D display, Rect2 bounds)
    {
        var top = display * (bounds.Position + new Vector2(bounds.Size.X / 2, 0));
        return top + (top - display * bounds.GetCenter()).Normalized() * 24;
    }

    private static ImageTexture? checkerTexture;

    private static ImageTexture GetCheckerTexture()
    {
        if (checkerTexture is not null) return checkerTexture;
        var img = Image.CreateEmpty(40, 40, false, Image.Format.Rgb8);
        var a = new Color("414449");
        var b = new Color("313338");
        img.FillRect(new Rect2I(0, 0, 20, 20), a);
        img.FillRect(new Rect2I(20, 0, 20, 20), b);
        img.FillRect(new Rect2I(0, 20, 20, 20), b);
        img.FillRect(new Rect2I(20, 20, 20, 20), a);
        return checkerTexture = ImageTexture.CreateFromImage(img);
    }

    public override void _Draw()
    {
        var cream = new Color("ffca61");
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("202125"));
        if (Document is null || Source is null || Layers is null || sourceTexture is null) return;
        var clipped = view.Intersection(new Rect2(Vector2.Zero, Size));
        if (!clipped.HasArea()) return;
        DrawTextureRect(GetCheckerTexture(), clipped, true);
        DrawRect(view, new Color("837362"), false, 1);
        bool drawOverlayOnTop = MannequinPose == ReferenceMannequinPose.Custom && MannequinOnTop;
        if (!drawOverlayOnTop) DrawReferenceMannequin();
        var sFit = SpriteFit;
        if (Compare || MaskView)
        {
            DrawSetTransformMatrix(sFit);
            DrawTexture(sourceTexture, Vector2.Zero, Compare ? Colors.White : new Color(.66f, .66f, .68f));
            DrawSetTransformMatrix(Transform2D.Identity);
            if (Compare) return;
        }
        else if (Layers.Base is { } rest && baseTexture is not null)
        {
            DrawSetTransformMatrix(sFit);
            DrawTexture(baseTexture, rest.Bounds.Position);
        }

        bool restPose = !MaskView && originalTextures.Count != 0 && RigJointPlanner.CoveredInRestPose(Document, Sample);
        foreach (var part in Document.Parts)
        {
            if (!part.Visible || !textures.TryGetValue(part.Id, out var texture) || !matrices.TryGetValue(part.Id, out var matrix)) continue;
            var transform = TransformOf(part);
            if (MaskView && part.Id != Selected) continue;
            DrawSetTransformMatrix(MaskView ? sFit : sFit * matrix);
            var tint = MaskView ? new Color(1, .80f, .48f, .85f) : new Color(1, 1, 1, transform.Opacity);
            if (restPose && originalTextures.TryGetValue(part.Id, out var original))
                DrawTexture(original, Layers.OriginalParts![part.Id].Bounds.Position, tint);
            else DrawTexture(texture, Layers.Parts[part.Id].Bounds.Position, tint);
        }
        DrawSetTransformMatrix(Transform2D.Identity);
        if (drawOverlayOnTop) DrawReferenceMannequin();
        DrawBones();
        if (Selected is { } id && Document.Parts.FirstOrDefault(p => p.Id == id) is { } selected && matrices.TryGetValue(id, out var selectedMatrix))
        {
            var display = MaskView ? sFit : sFit * selectedMatrix;
            var pivot = display * TransformOf(selected).Pivot.Vector;
            if (Layers.Parts.TryGetValue(id, out var cut))
            {
                var corners = Corners(cut.Bounds).Select(p => display * p).ToArray();
                DrawPolyline([..corners, corners[0]], cream, 1.5f, true);
                if (!MaskView && Tool == RigTool.Resize)
                    foreach (var corner in corners)
                    {
                        DrawRect(new Rect2(corner - Vector2.One * 6, Vector2.One * 12), new Color("202125"));
                        DrawRect(new Rect2(corner - Vector2.One * 4, Vector2.One * 8), cream);
                    }
                if (!MaskView && Tool == RigTool.Rotate)
                {
                    var handle = RotationHandle(display, cut.Bounds);
                    DrawLine((corners[0] + corners[1]) / 2, handle, cream, 2, true);
                    DrawCircle(handle, 8, new Color("202125"), true, -1, true);
                    DrawCircle(handle, 6, cream, false, 2, true);
                }
            }
            DrawCircle(pivot, 7, new Color("202125"), true, -1, true);
            DrawCircle(pivot, Tool == RigTool.Pivot ? 7 : 5, cream, false, 2, true);
            DrawLine(pivot - new Vector2(9, 0), pivot + new Vector2(9, 0), cream, 1.5f, true);
            DrawLine(pivot - new Vector2(0, 9), pivot + new Vector2(0, 9), cream, 1.5f, true);
        }

        if (MaskView) DrawMaskTools();
    }

    private void DrawBones()
    {
        if (MaskView || Document is null) return;
        var sFit = SpriteFit;
        foreach (var part in Document.Parts)
        {
            if (part.ParentId is not { } parent || !matrices.TryGetValue(part.Id, out var childMatrix)
                || !matrices.TryGetValue(parent, out var parentMatrix)) continue;
            var owner = Document.Parts.First(p => p.Id == parent);
            if (!part.Visible || !owner.Visible) continue;
            var from = sFit * (parentMatrix * TransformOf(owner).Pivot.Vector);
            var to = sFit * (childMatrix * TransformOf(part).Pivot.Vector);
            var color = new Color("7fdfd7");
            DrawLine(from, to, color, 1, true);
            DrawCircle(to, 3, color, true, -1, true);
        }
    }

    private void DrawMaskTools()
    {
        var sFit = SpriteFit;
        if (StampSource is { } stamp && Tool == RigTool.Stamp)
            DrawCircle(sFit * stamp, BrushRadius * sFit.X.Length(), new Color("76e2d3"), false, 2, true);
        foreach (var (p, positive) in Prompts)
            DrawCircle(sFit * p, 5, new Color(positive ? "7affba" : "ff7381"), true, -1, true);
        if (PromptBox is { } box) DrawRect(new Rect2(sFit * box.Position, box.Size * sFit.X.Length()), new Color("78e1f8"), false, 2);
        if (dragging && Tool is RigTool.Rectangle or RigTool.SamBox)
        {
            var rect = new Rect2(dragStart, pointer - dragStart).Abs();
            DrawRect(rect, new Color(.2f, .9f, .8f, .15f));
            DrawRect(rect, new Color("78e1f8"), false, 2);
        }
        if (stroke.Count > 0)
        {
            float radius = BrushRadius * sFit.X.Length();
            var ink = new Color(Tool == RigTool.Erase ? "ff7381" : "70e9cd", .25f);
            DrawCircle(stroke[0], radius, ink, true, -1, true);
            if (stroke.Count > 1) DrawPolyline(stroke.ToArray(), ink, radius * 2, true);
        }
        if (pointerInside && Tool is RigTool.Paint or RigTool.Erase or RigTool.Restore or RigTool.Split or RigTool.Stamp)
            DrawCircle(pointer, BrushRadius * sFit.X.Length(), new Color("ffcf83"), false, 1.5f, true);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (Source is null) return;
        if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape } && dragging)
        {
            CancelDrag();
            AcceptEvent();
        }
        else if (@event is InputEventMouseButton button)
        {
            pointer = button.Position;
            if (button.ButtonIndex == MouseButton.Middle)
            {
                panning = button.Pressed;
                AcceptEvent();
                return;
            }
            if (button.Pressed && button.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                framed = false;
                var at = fit.AffineInverse() * pointer;
                zoom = Math.Clamp(zoom * (button.ButtonIndex == MouseButton.WheelUp ? 1.16f : 1 / 1.16f), .6f, 6);
                Refit();
                pan += pointer - fit * at;
                Refit();
                AcceptEvent();
                return;
            }
            if (button.ButtonIndex != MouseButton.Left || Compare) return;
            var sFit = SpriteFit;
            var local = sFit.AffineInverse() * pointer;
            var mannequinLocal = fit.AffineInverse() * pointer;
            if (button.Pressed)
            {
                var spriteView = new Rect2(sFit * Vector2.Zero, new Vector2(sFit.Scale.X * Source.Width, sFit.Scale.Y * Source.Height));
                if (!view.Merge(spriteView).HasPoint(pointer) && !(Tool is RigTool.Rotate or RigTool.Resize
                    && Document?.Parts.FirstOrDefault(p => p.Id == Selected) is { } part && OnGestureTarget(local, part))) return;
                GrabFocus();
                if (TryBeginMannequinDrag(mannequinLocal)) { QueueRedraw(); AcceptEvent(); return; }
                dragStart = pointer;
                dragging = true;
                if (Tool is RigTool.Paint or RigTool.Erase or RigTool.Restore or RigTool.Split) stroke.Add(pointer);
                Started?.Invoke(local);
            }
            else if (TryEndMannequinDrag())
            {
                QueueRedraw();
                AcceptEvent();
                return;
            }
            else if (dragging)
            {
                dragging = false;
                stroke.Clear();
                Ended?.Invoke(local);
            }
            QueueRedraw();
            AcceptEvent();
        }
        else if (@event is InputEventMouseMotion motion)
        {
            pointer = motion.Position;
            if (panning) { framed = false; pan += motion.Relative; Refit(); }
            else if (TryDragMannequin(fit.AffineInverse() * pointer)) { AcceptEvent(); return; }
            else if (dragging)
            {
                if (stroke.Count > 0) stroke.Add(pointer);
                Dragged?.Invoke(SpriteFit.AffineInverse() * pointer);
            }
            QueueRedraw();
            AcceptEvent();
        }
    }
}
