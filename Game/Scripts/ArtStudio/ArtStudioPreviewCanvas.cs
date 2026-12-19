using Godot;

namespace Threadbound.ArtStudio;

internal enum CutToolMode
{
    QuickRect,
    SamPositivePoint,
    SamNegativePoint,
    SamBox
}

/// <summary>
/// Interactive zoomable/pannable canvas supporting source-image cutting (SAM points/box &amp; quick rect crop)
/// as well as hosting live GPU-filtered composition layers.
/// </summary>
internal sealed partial class ArtStudioPreviewCanvas : Control
{
    private readonly Control contentRoot = new() { Name = "CanvasContentRoot", MouseFilter = MouseFilterEnum.Ignore };
    private readonly Control overlayDraw;

    private Texture2D? sourceTexture;
    private Vector2 sourceSize = new(1200, 720);
    private Vector2 panOffset = new(24, 24);
    private float zoom = 1f;
    private bool panning;
    private bool draggingBox;
    private Vector2 dragStartImg;
    private Vector2 dragCurrentImg;

    internal bool CuttingMode { get; set; } = true;
    internal CutToolMode CutTool { get; set; } = CutToolMode.QuickRect;
    internal Rect2I? ActiveBox { get; set; }
    internal List<(int X, int Y, bool Positive)> SamPoints { get; } = [];
    internal List<Rect2I> PreviewIslands { get; } = [];
    internal Vector2 StageLogicalSize { get; private set; } = new(1200, 320);

    internal Control ContentRoot => contentRoot;

    internal event Action<Rect2I>? BoxCompleted;
    internal event Action? PromptsChanged;
    internal event Action<Vector2>? ComposerPointerDown;
    internal event Action<Vector2>? ComposerPointerDrag;
    internal event Action? ComposerPointerUp;

    internal ArtStudioPreviewCanvas()
    {
        ClipContents = true;
        FocusMode = FocusModeEnum.All;
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;

        AddChild(contentRoot);
        overlayDraw = new CanvasOverlay(this)
        {
            Name = "CanvasOverlay",
            MouseFilter = MouseFilterEnum.Ignore
        };
        overlayDraw.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(overlayDraw);
        Resized += FitToView;
    }

    internal void SetSourceImage(Texture2D? texture, int width, int height)
    {
        sourceTexture = texture;
        StageLogicalSize = new Vector2(Math.Max(64, width), Math.Max(64, height));
        sourceSize = StageLogicalSize;
        ActiveBox = null;
        SamPoints.Clear();
        PreviewIslands.Clear();
        FitToView();
        QueueRedraw();
        overlayDraw.QueueRedraw();
    }

    internal void SetStageSize(int width, int height, bool refit = true)
    {
        StageLogicalSize = new Vector2(Math.Max(64, width), Math.Max(64, height));
        sourceSize = StageLogicalSize;
        contentRoot.Size = StageLogicalSize;
        if (refit) FitToView();
        else ApplyTransform();
        QueueRedraw();
        overlayDraw.QueueRedraw();
    }

    internal void FitToView()
    {
        if (Size.X < 32 || Size.Y < 32 || sourceSize.X < 1 || sourceSize.Y < 1) return;
        float sx = (Size.X - 48f) / sourceSize.X;
        float sy = (Size.Y - 48f) / sourceSize.Y;
        zoom = Math.Clamp(Math.Min(sx, sy), 0.12f, 4.0f);
        Vector2 scaled = sourceSize * zoom;
        panOffset = (Size - scaled) * 0.5f;
        ApplyTransform();
    }

    internal void RefreshOverlay()
    {
        QueueRedraw();
        overlayDraw.QueueRedraw();
    }

    private void ApplyTransform()
    {
        contentRoot.Position = panOffset;
        contentRoot.Scale = new Vector2(zoom, zoom);
        contentRoot.Size = StageLogicalSize;
        overlayDraw.QueueRedraw();
    }

    private Vector2 ScreenToImage(Vector2 localPos) => (localPos - panOffset) / Math.Max(0.01f, zoom);

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("111318"));
        Rect2 stageRect = new(panOffset, sourceSize * zoom);
        // Subtle checkerboard behind transparent artwork
        int cell = 18;
        Vector2 start = stageRect.Position;
        Vector2 end = stageRect.End;
        DrawRect(stageRect, new Color("1D2128"));
        for (float y = start.Y; y < end.Y; y += cell)
        {
            for (float x = start.X; x < end.X; x += cell)
            {
                int ix = (int)((x - start.X) / cell);
                int iy = (int)((y - start.Y) / cell);
                if (((ix + iy) & 1) == 0)
                {
                    float w = Math.Min(cell, end.X - x);
                    float h = Math.Min(cell, end.Y - y);
                    DrawRect(new Rect2(x, y, w, h), new Color("262C35"));
                }
            }
        }

        if (CuttingMode && sourceTexture is not null)
            DrawTextureRect(sourceTexture, stageRect, false);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mb)
        {
            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                ZoomAround(mb.Position, 1.12f);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                ZoomAround(mb.Position, 1f / 1.12f);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex is MouseButton.Middle or MouseButton.Right)
            {
                panning = mb.Pressed;
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Left)
            {
                Vector2 imgPos = ScreenToImage(mb.Position);
                if (!CuttingMode)
                {
                    if (mb.Pressed) ComposerPointerDown?.Invoke(imgPos);
                    else ComposerPointerUp?.Invoke();
                    AcceptEvent();
                    return;
                }

                if (mb.Pressed)
                {
                    if (CutTool is CutToolMode.SamPositivePoint or CutToolMode.SamNegativePoint)
                    {
                        int px = Math.Clamp((int)MathF.Round(imgPos.X), 0, (int)sourceSize.X - 1);
                        int py = Math.Clamp((int)MathF.Round(imgPos.Y), 0, (int)sourceSize.Y - 1);
                        SamPoints.Add((px, py, CutTool == CutToolMode.SamPositivePoint));
                        PromptsChanged?.Invoke();
                        overlayDraw.QueueRedraw();
                    }
                    else
                    {
                        draggingBox = true;
                        dragStartImg = ClampToSource(imgPos);
                        dragCurrentImg = dragStartImg;
                        overlayDraw.QueueRedraw();
                    }
                }
                else if (draggingBox)
                {
                    draggingBox = false;
                    dragCurrentImg = ClampToSource(imgPos);
                    var r = MakeRect(dragStartImg, dragCurrentImg);
                    if (r.Size.X >= 4 && r.Size.Y >= 4)
                    {
                        ActiveBox = r;
                        BoxCompleted?.Invoke(r);
                        PromptsChanged?.Invoke();
                    }
                    overlayDraw.QueueRedraw();
                }
                AcceptEvent();
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            if (panning)
            {
                panOffset += mm.Relative;
                ApplyTransform();
                QueueRedraw();
                AcceptEvent();
            }
            else if (!CuttingMode && (mm.ButtonMask & MouseButtonMask.Left) != 0)
            {
                ComposerPointerDrag?.Invoke(ScreenToImage(mm.Position));
                AcceptEvent();
            }
            else if (CuttingMode && draggingBox)
            {
                dragCurrentImg = ClampToSource(ScreenToImage(mm.Position));
                ActiveBox = MakeRect(dragStartImg, dragCurrentImg);
                overlayDraw.QueueRedraw();
                AcceptEvent();
            }
        }
    }

    private void ZoomAround(Vector2 pivot, float factor)
    {
        float next = Math.Clamp(zoom * factor, 0.12f, 5.0f);
        Vector2 before = (pivot - panOffset) / zoom;
        zoom = next;
        panOffset = pivot - before * zoom;
        ApplyTransform();
        QueueRedraw();
    }

    private Vector2 ClampToSource(Vector2 p) =>
        new(Math.Clamp(p.X, 0f, sourceSize.X), Math.Clamp(p.Y, 0f, sourceSize.Y));

    private static Rect2I MakeRect(Vector2 a, Vector2 b)
    {
        int x0 = (int)MathF.Floor(Math.Min(a.X, b.X));
        int y0 = (int)MathF.Floor(Math.Min(a.Y, b.Y));
        int x1 = (int)MathF.Ceiling(Math.Max(a.X, b.X));
        int y1 = (int)MathF.Ceiling(Math.Max(a.Y, b.Y));
        return new Rect2I(x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0));
    }

    private sealed partial class CanvasOverlay(ArtStudioPreviewCanvas owner) : Control
    {
        public override void _Draw()
        {
            Rect2 stageRect = new(owner.panOffset, owner.sourceSize * owner.zoom);
            DrawRect(stageRect, IAPunkTheme.Steel, false, 1.5f);

            if (!owner.CuttingMode) return;

            foreach (var island in owner.PreviewIslands)
            {
                var r = new Rect2(
                    owner.panOffset + new Vector2(island.Position.X, island.Position.Y) * owner.zoom,
                    new Vector2(island.Size.X, island.Size.Y) * owner.zoom);
                DrawRect(r, new Color(IAPunkTheme.Cyan.R, IAPunkTheme.Cyan.G, IAPunkTheme.Cyan.B, 0.75f), false, 1.5f);
            }

            if (owner.ActiveBox is { } box)
            {
                var r = new Rect2(
                    owner.panOffset + new Vector2(box.Position.X, box.Position.Y) * owner.zoom,
                    new Vector2(box.Size.X, box.Size.Y) * owner.zoom);
                DrawRect(r, new Color(IAPunkTheme.Hazard.R, IAPunkTheme.Hazard.G, IAPunkTheme.Hazard.B, 0.16f), true);
                DrawRect(r, IAPunkTheme.Hazard, false, 2.5f);
            }

            foreach (var (x, y, pos) in owner.SamPoints)
            {
                Vector2 p = owner.panOffset + new Vector2(x, y) * owner.zoom;
                Color col = pos ? IAPunkTheme.Health : IAPunkTheme.Coral;
                DrawCircle(p, 7f, IAPunkTheme.Ink);
                DrawCircle(p, 5f, col);
            }
        }
    }
}
