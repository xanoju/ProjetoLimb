using Godot;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

public partial class CharacterFrameCanvas : VideoSpriteCanvas
{
    public JsonObject? FrameData;
    public JsonObject? AnimationData;
    public int FrameIndex;
    public double TimeMs;
    public bool ShowContacts = true, Mirror, MannequinDragMode, FrameTransformMode, VfxTransformMode;
    public bool ShowLightGizmos = true;
    public string ContactTool = "", SelectedLightId = "", LightPlacementPreset = "", SelectedVfxId = "";
    public Rect2 FitArea;
    public Vector2 ShakeOffset;

    private partial class VfxAdditiveOverlay : Control
    {
        public CharacterFrameCanvas OwnerCanvas = null!;
        public override void _Draw() => OwnerCanvas?.DrawAdditiveVfxPass(this);
    }

    private VfxAdditiveOverlay? vfxAdditiveOverlay;

    public override void _Ready()
    {
        base._Ready();
        vfxAdditiveOverlay = new VfxAdditiveOverlay
        {
            Name = "CEFrameVfxAdditiveOverlay",
            MouseFilter = MouseFilterEnum.Ignore,
            Material = new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add },
            OwnerCanvas = this
        };
        vfxAdditiveOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(vfxAdditiveOverlay);
    }

    public static Rect2 SingleFrameFitArea(string? spritePath)
    {
        if (string.IsNullOrWhiteSpace(spritePath) || !spritePath.StartsWith("res://", StringComparison.Ordinal))
            return new Rect2();
        string global = ProjectSettings.GlobalizePath(spritePath);
        if (!File.Exists(global)) return new Rect2();
        var used = SpriteSourceMetadata.Read(spritePath).Used;
        return used.HasArea() ? new Rect2(used.Position, used.Size) : new Rect2();
    }

    internal static float ComputeBaseFitForSize(Vector2 canvasSize, Rect2 bounds, float zoom = 1f)
    {
        float fitW = Math.Max(1f, canvasSize.X - 40f) / Math.Max(1f, bounds.Size.X);
        float fitH = Math.Max(1f, canvasSize.Y - 30f) / Math.Max(1f, bounds.Size.Y);
        // Preserve full-height preview clarity across clips: wide horizontal lunges or trails
        // should never crush both sprite and mannequin down into miniature height.
        return Math.Max(Math.Min(fitW, fitH), fitH * 0.92f) * zoom;
    }

    private float ComputeBaseFit(Rect2 bounds) => ComputeBaseFitForSize(Size, bounds, Zoom);

    protected override Rect2 ImageRect
    {
        get
        {
            if (Frame is null) return new();
            var bounds = FitArea.HasArea() ? FitArea : new Rect2(Vector2.Zero, Frame.GetSize());
            float baseFit = ComputeBaseFit(bounds);
            float baseH = Math.Max(24f, bounds.Size.Y * baseFit);
            float unitPx = baseH / 300f;
            var (scaleX, scaleY) = CharacterAnimationProfile.FrameScale(FrameData);
            float frameOffX = FrameData is null ? 0f : Math.Clamp((float)CharacterAnimationProfile.Number(FrameData, "offset_x", 0.0), -300f, 300f);
            float frameOffY = FrameData is null ? 0f : Math.Clamp((float)CharacterAnimationProfile.Number(FrameData, "offset_y", 0.0), -300f, 300f);
            float fitX = baseFit * scaleX;
            float fitY = baseFit * scaleY;
            var texSize = Frame.GetSize();
            return new(
                new Vector2(Size.X / 2f - bounds.GetCenter().X * fitX + frameOffX * unitPx, Size.Y - 15f - bounds.End.Y * fitY + frameOffY * unitPx),
                new Vector2(texSize.X * fitX, texSize.Y * fitY));
        }
    }

    public event Action<string, Vector2>? ContactPlaced;
    public event Action<float, float, float, bool>? FrameTransformChanged;
    public event Action<string>? LightSelected;
    public event Action<string, string, Vector2, bool>? LightDragged;
    public event Action<string, float, bool>? SpotAngleDragged;
    public event Action<string, Vector2>? LightPlaceRequested;
    public event Action<string>? VfxSelected;
    public event Action<string, bool>? VfxTransformed;

    private string contactDrag = "";
    private string lightDragId = "", lightDragHandle = "";
    private Vector2? temporary;
    private bool draggingMannequin, draggingFrame, draggingVfx;
    private string frameDragHandle = "", vfxDragHandle = "";
    private Vector2 mannequinDragOrigin, mannequinStartOffset, frameDragOrigin, frameStartOffset, frameStartScale = Vector2.One;
    private Vector2 vfxDragOrigin, vfxStartPos, vfxStartScale = Vector2.One;
    private Rect2? selectedVfxBoundsView;

    public Vector2 PixelToView(Vector2 pixel)
    {
        var point = FrameRect.Position + pixel * FrameRect.Size / Frame!.GetSize();
        return Mirror ? new(Size.X - point.X, point.Y) : point;
    }

    public Vector2 ViewToPixel(Vector2 point)
    {
        if (Mirror) point.X = Size.X - point.X;
        return ((point - FrameRect.Position) * Frame!.GetSize() / FrameRect.Size).Clamp(Vector2.Zero, Frame.GetSize());
    }

    public Vector2 ViewToPixelUnclamped(Vector2 point)
    {
        if (Mirror) point.X = Size.X - point.X;
        return (point - FrameRect.Position) * Frame!.GetSize() / FrameRect.Size;
    }

    private float CurrentMannequinBaseHeight()
    {
        if (Frame is not null)
        {
            var bounds = FitArea.HasArea() ? FitArea : new Rect2(Vector2.Zero, Frame.GetSize());
            float fit = ComputeBaseFit(bounds);
            return Math.Max(24f, bounds.Size.Y * fit);
        }
        return Math.Max(24f, (Size.Y - 40f) * Zoom);
    }

    protected override void DrawMannequinBackdrop()
    {
        float groundY = Size.Y - 15f;
        float matchHeight = CurrentMannequinBaseHeight();
        MannequinReferenceRenderer.DrawBehind(this, new Rect2(Vector2.Zero, Size), MannequinRole, MannequinOpacity, 15f, matchHeight, groundY, Size.X * 0.5f);
    }

    private List<ActiveSkillLight> CurrentGizmoLights() =>
        AnimationData is null ? [] : SkillLightDefinition.ActiveLights(AnimationData, FrameIndex, TimeMs);

    private Vector2 SpotAimViewPoint(JsonObject light, Vector2 centerView)
    {
        float deg = (float)CharacterAnimationProfile.Number(light, "angle_deg", 0.0);
        float rad = Mathf.DegToRad(deg);
        if (Mirror) rad = Mathf.Pi - rad;
        return centerView + Vector2.FromAngle(rad) * 56f;
    }

    private void RestoreCanvasBaseTransform()
    {
        if (Mirror) DrawSetTransform(new Vector2(Size.X, 0) + ShakeOffset, 0, new(-1, 1));
        else if (ShakeOffset != Vector2.Zero) DrawSetTransform(ShakeOffset, 0, Vector2.One);
        else DrawSetTransform(Vector2.Zero, 0f, Vector2.One);
    }

    private void DrawVfxLayerGroup(CanvasItem target, bool frontOnly, bool backOnly, bool additivePass)
    {
        if (Frame is null || FrameData is null) return;
        var rect = FrameRect;
        var texSize = Frame.GetSize();
        Vector2 charScale = new(rect.Size.X / Math.Max(1f, texSize.X), rect.Size.Y / Math.Max(1f, texSize.Y));
        foreach (var vfx in FrameVfxDrawing.OrderedLayers(FrameData, frontOnly, backOnly))
        {
            FrameVfxDrawing.DrawInCharacterView(
                target,
                vfx,
                texSize,
                PixelToView,
                charScale,
                Mirror,
                ShakeOffset,
                additivePass,
                drawSelectionBox: VfxTransformMode,
                selectedVfxId: SelectedVfxId,
                reportSelectedScreenBounds: (box, _, _) => selectedVfxBoundsView = box);
        }
    }

    protected override void DrawExtraBackLayers()
    {
        if (LitPreviewActive) return;
        DrawVfxLayerGroup(this, frontOnly: false, backOnly: true, additivePass: false);
        RestoreCanvasBaseTransform();
    }

    protected override void DrawExtraFrontLayers()
    {
        DrawVfxLayerGroup(this, frontOnly: true, backOnly: false, additivePass: false);
        RestoreCanvasBaseTransform();
    }

    private void DrawAdditiveVfxPass(CanvasItem target)
    {
        if (Frame is null || FrameData is null) return;
        if (!LitPreviewActive)
            DrawVfxLayerGroup(target, frontOnly: false, backOnly: true, additivePass: true);
        DrawVfxLayerGroup(target, frontOnly: true, backOnly: false, additivePass: true);
    }

    public override void _Draw()
    {
        selectedVfxBoundsView = null;
        vfxAdditiveOverlay?.QueueRedraw();
        RestoreCanvasBaseTransform();
        base._Draw();
        DrawSetTransform(Vector2.Zero);

        if (Frame is null || FrameData is null) return;

        if (VfxTransformMode && FrameData["vfx"] is JsonArray)
        {
            var texSize = Frame.GetSize();
            var rect = FrameRect;
            Vector2 charScale = new(rect.Size.X / Math.Max(1f, texSize.X), rect.Size.Y / Math.Max(1f, texSize.Y));
            foreach (var vfx in FrameVfxDrawing.OrderedLayers(FrameData, frontOnly: false, backOnly: false))
            {
                if (!string.Equals(vfx["id"]?.ToString(), SelectedVfxId, StringComparison.Ordinal)) continue;
                var tex = FrameVfxDrawing.LoadTexture(vfx["sprite"]?.ToString() ?? "");
                if (tex is null) break;
                var p = FrameVfxDefinition.Resolve(vfx, texSize.X * 0.5, texSize.Y * 0.5);
                Vector2 baseCharPx = FrameVfxDrawing.BaseSizeInCharPixels(tex.GetSize(), texSize);
                Vector2 viewSize = new(
                    Math.Max(4f, baseCharPx.X * (float)p.ScaleX * MathF.Abs(charScale.X)),
                    Math.Max(4f, baseCharPx.Y * (float)p.ScaleY * MathF.Abs(charScale.Y)));
                Vector2 centerView = PixelToView(new Vector2((float)p.X, (float)p.Y)) + ShakeOffset;
                selectedVfxBoundsView = new Rect2(centerView - viewSize * 0.5f, viewSize);
                FrameVfxDrawing.DrawSelectionGizmo(this, selectedVfxBoundsView.Value, "VFX");
                break;
            }
        }

        if (ShowContacts)
        {
            foreach (string kind in new[] { "offense", "receiver" })
            {
                var p = FrameData["contacts"]?[kind];
                if (p is null && contactDrag != kind) continue;
                var pixel = contactDrag == kind && temporary is { } at ? at : new Vector2((float)CharacterAnimationProfile.Number(p, "x", 0), (float)CharacterAnimationProfile.Number(p, "y", 0));
                var point = PixelToView(pixel);
                var color = new Color(kind == "offense" ? "ffdc39" : "ff455b");
                float avgPxScale = (FrameRect.Size.X / Math.Max(1f, Frame.GetWidth()) + FrameRect.Size.Y / Math.Max(1f, Frame.GetHeight())) * 0.5f;
                float radius = Math.Max(5, (float)CharacterAnimationProfile.Number(p, "radius", 8) * avgPxScale);
                DrawCircle(point, radius, new Color(color, .16f));
                DrawArc(point, radius, 0, MathF.Tau, 32, color, 2, true);
                DrawLine(point - new Vector2(9, 0), point + new Vector2(9, 0), color, 2);
                DrawLine(point - new Vector2(0, 9), point + new Vector2(0, 9), color, 2);
                DrawString(ThemeDB.FallbackFont, point + new Vector2(12, -8), kind == "offense" ? "CONTATO" : "RECEPTOR", HorizontalAlignment.Left, -1, 12, color);
            }
        }

        if (FrameTransformMode && FrameData is not null)
        {
            var (vx0, vx1, vy0, vy1) = FrameBoxInView();
            var gizmoRect = new Rect2(vx0, vy0, vx1 - vx0, vy1 - vy0);
            DrawRect(gizmoRect, new Color("f4d06f", 0.72f), false, 1.5f);
            var hRight = new Vector2(vx1, (vy0 + vy1) * 0.5f);
            var hLeft = new Vector2(vx0, (vy0 + vy1) * 0.5f);
            var hTop = new Vector2((vx0 + vx1) * 0.5f, vy0);
            foreach (var hx in new[] { hLeft, hRight })
            {
                DrawRect(new Rect2(hx - new Vector2(5, 8), new Vector2(10, 16)), new Color("66d9ef", 0.95f));
                DrawRect(new Rect2(hx - new Vector2(5, 8), new Vector2(10, 16)), new Color("101316"), false, 1.5f);
            }
            DrawRect(new Rect2(hTop - new Vector2(8, 5), new Vector2(16, 10)), new Color("f5b942", 0.95f));
            DrawRect(new Rect2(hTop - new Vector2(8, 5), new Vector2(16, 10)), new Color("101316"), false, 1.5f);
        }

        if (ShowLightGizmos && AnimationData is not null)
        {
            float pxScale = FrameRect.Size.Y / Math.Max(1f, Frame.GetHeight());
            foreach (var item in CurrentGizmoLights())
            {
                var l = item.Light;
                string id = l["id"]?.ToString() ?? "";
                string type = l["type"]?.ToString() ?? "point";
                string blend = l["blend"]?.ToString() ?? "add";
                bool sel = id == SelectedLightId;
                Color c = Color.FromHtml(l["color"]?.ToString() ?? "#fff0cc");
                if (blend == "subtract") c = new Color("b07cff");
                Color edge = sel ? new Color("fff6c2") : c;

                Vector2 startPx = new((float)CharacterAnimationProfile.Number(l, "x", Frame.GetWidth() * 0.5), (float)CharacterAnimationProfile.Number(l, "y", Frame.GetHeight() * 0.5));
                Vector2 startView = PixelToView(startPx) + ShakeOffset;
                float visualRange = Math.Clamp((float)CharacterAnimationProfile.Number(l, "radius", 240) * pxScale, 14f, 420f);

                if (type == "line")
                {
                    Vector2 endPx = new((float)CharacterAnimationProfile.Number(l, "end_x", startPx.X + 60), (float)CharacterAnimationProfile.Number(l, "end_y", startPx.Y));
                    Vector2 endView = PixelToView(endPx) + ShakeOffset;
                    DrawLine(startView, endView, new Color(c, sel ? 0.92f : 0.65f), sel ? 4f : 2.5f, true);
                    DrawCircle(startView, sel ? 8f : 6f, new Color(c, 0.35f));
                    DrawArc(startView, sel ? 8f : 6f, 0, MathF.Tau, 24, edge, sel ? 2.5f : 1.5f, true);
                    DrawCircle(endView, sel ? 8f : 6f, new Color(c, 0.35f));
                    DrawArc(endView, sel ? 8f : 6f, 0, MathF.Tau, 24, edge, sel ? 2.5f : 1.5f, true);
                    DrawString(ThemeDB.FallbackFont, (startView + endView) * 0.5f + new Vector2(10, -10), (blend == "subtract" ? "SUB · " : "") + (l["name"]?.ToString() ?? "LINHA"), HorizontalAlignment.Left, -1, 12, edge);
                }
                else if (type == "spot")
                {
                    float aimDeg = (float)CharacterAnimationProfile.Number(l, "angle_deg", 0);
                    float coneDeg = (float)CharacterAnimationProfile.Number(l, "cone_deg", 42);
                    float aimRad = Mathf.DegToRad(aimDeg);
                    if (Mirror) aimRad = Mathf.Pi - aimRad;
                    float halfCone = Mathf.DegToRad(coneDeg);
                    float coneLen = Math.Min(visualRange, 110f);
                    DrawLine(startView, startView + Vector2.FromAngle(aimRad - halfCone) * coneLen, new Color(edge, 0.65f), 1.5f, true);
                    DrawLine(startView, startView + Vector2.FromAngle(aimRad + halfCone) * coneLen, new Color(edge, 0.65f), 1.5f, true);
                    Vector2 aimHandle = SpotAimViewPoint(l, startView);
                    DrawLine(startView, aimHandle, new Color(edge, 0.85f), 2f, true);
                    DrawCircle(aimHandle, 6f, new Color(edge, 0.45f));
                    DrawArc(aimHandle, 6f, 0, MathF.Tau, 20, edge, 2f, true);
                    DrawCircle(startView, sel ? 9f : 7f, new Color(c, 0.4f));
                    DrawArc(startView, sel ? 9f : 7f, 0, MathF.Tau, 24, edge, sel ? 2.5f : 1.5f, true);
                    DrawString(ThemeDB.FallbackFont, startView + new Vector2(12, -10), (blend == "subtract" ? "SUB · " : "") + (l["name"]?.ToString() ?? "SPOT"), HorizontalAlignment.Left, -1, 12, edge);
                }
                else
                {
                    if (sel || blend == "subtract")
                        DrawDashedArc(startView, Math.Min(visualRange, 180f), edge);
                    float ring = sel ? 13f : 9f;
                    DrawCircle(startView, ring, new Color(c, 0.30f));
                    DrawArc(startView, ring, 0, MathF.Tau, 28, edge, sel ? 2.5f : 1.5f, true);
                    DrawLine(startView - new Vector2(6, 0), startView + new Vector2(6, 0), edge, 2f);
                    DrawLine(startView - new Vector2(0, 6), startView + new Vector2(0, 6), edge, 2f);
                    DrawString(ThemeDB.FallbackFont, startView + new Vector2(14, -8), (blend == "subtract" ? "SUB · " : "") + (l["name"]?.ToString() ?? "LUZ"), HorizontalAlignment.Left, -1, 12, edge);
                }
            }
        }
    }

    private void DrawDashedArc(Vector2 center, float radius, Color color)
    {
        const int segments = 24;
        for (int i = 0; i < segments; i += 2)
        {
            float a0 = i * MathF.Tau / segments;
            float a1 = (i + 1) * MathF.Tau / segments;
            DrawLine(center + Vector2.FromAngle(a0) * radius, center + Vector2.FromAngle(a1) * radius, new Color(color, 0.42f), 1.5f, true);
        }
    }

    public override void _GuiInput(InputEvent input)
    {
        if (MannequinDragMode && ShowMannequin)
        {
            if (input is InputEventMouseButton wheel && wheel.Pressed && wheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                float step = wheel.ButtonIndex == MouseButton.WheelUp ? 0.05f : -0.05f;
                MannequinReferenceRenderer.UpdateConfig(MannequinRole, scale: MannequinReferenceRenderer.GetConfig(MannequinRole).Scale + step, persist: true);
                AcceptEvent();
                return;
            }
            if (input is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    draggingMannequin = true;
                    mannequinDragOrigin = mb.Position;
                    var cur = MannequinReferenceRenderer.GetConfig(MannequinRole);
                    mannequinStartOffset = new Vector2(cur.OffsetX, cur.OffsetY);
                    AcceptEvent();
                    return;
                }
                if (draggingMannequin)
                {
                    draggingMannequin = false;
                    float unitPx = CurrentMannequinBaseHeight() / 300f;
                    var delta = mb.Position - mannequinDragOrigin;
                    float dx = (Mirror ? -delta.X : delta.X) / Math.Max(0.01f, unitPx);
                    float dy = delta.Y / Math.Max(0.01f, unitPx);
                    MannequinReferenceRenderer.UpdateConfig(MannequinRole, offsetX: mannequinStartOffset.X + dx, offsetY: mannequinStartOffset.Y + dy, persist: true);
                    AcceptEvent();
                    return;
                }
            }
            if (input is InputEventMouseMotion mm && draggingMannequin)
            {
                float unitPx = CurrentMannequinBaseHeight() / 300f;
                var delta = mm.Position - mannequinDragOrigin;
                float dx = (Mirror ? -delta.X : delta.X) / Math.Max(0.01f, unitPx);
                float dy = delta.Y / Math.Max(0.01f, unitPx);
                MannequinReferenceRenderer.UpdateConfig(MannequinRole, offsetX: mannequinStartOffset.X + dx, offsetY: mannequinStartOffset.Y + dy, persist: false);
                AcceptEvent();
                return;
            }
        }
        else draggingMannequin = false;

        if (Frame is null) return;

        JsonObject? SelectedVfxObj() => FrameData?["vfx"] is JsonArray arr
            ? arr.OfType<JsonObject>().FirstOrDefault(v => string.Equals(v["id"]?.ToString(), SelectedVfxId, StringComparison.Ordinal))
            : null;

        if (VfxTransformMode && FrameData is not null && FrameData["vfx"] is JsonArray vfxArr && vfxArr.Count > 0)
        {
            var texSize = Frame.GetSize();
            var activeVfx = SelectedVfxObj();
            if (input is InputEventMouseButton vWheel && vWheel.Pressed && vWheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown && activeVfx is not null)
            {
                float step = vWheel.ButtonIndex == MouseButton.WheelUp ? 0.08f : -0.08f;
                var p = FrameVfxDefinition.Resolve(activeVfx, texSize.X * 0.5, texSize.Y * 0.5);
                double nx = p.ScaleX, ny = p.ScaleY;
                if (vWheel.ShiftPressed) nx = Math.Clamp(nx + step, 0.1, 8.0);
                else if (vWheel.CtrlPressed || vWheel.AltPressed) ny = Math.Clamp(ny + step, 0.1, 8.0);
                else { nx = Math.Clamp(nx + step, 0.1, 8.0); ny = Math.Clamp(ny + step, 0.1, 8.0); }
                activeVfx["scale_x"] = Math.Round(nx, 3);
                activeVfx["scale_y"] = Math.Round(ny, 3);
                QueueRedraw();
                VfxTransformed?.Invoke(SelectedVfxId, true);
                AcceptEvent();
                return;
            }
            if (input is InputEventMouseButton vMb && vMb.ButtonIndex == MouseButton.Left)
            {
                if (vMb.Pressed)
                {
                    if (selectedVfxBoundsView is { } box && vMb.Position.DistanceTo(box.End) < 16f && activeVfx is not null)
                    {
                        draggingVfx = true;
                        vfxDragHandle = "scale";
                        vfxDragOrigin = vMb.Position;
                        var p = FrameVfxDefinition.Resolve(activeVfx, texSize.X * 0.5, texSize.Y * 0.5);
                        vfxStartScale = new Vector2((float)p.ScaleX, (float)p.ScaleY);
                        vfxStartPos = new Vector2((float)p.X, (float)p.Y);
                        AcceptEvent();
                        return;
                    }
                    // Pick any VFX under cursor (top-most first) or drag active VFX anywhere
                    foreach (var cand in FrameVfxDrawing.OrderedLayers(FrameData, false, false).Reverse())
                    {
                        var tex = FrameVfxDrawing.LoadTexture(cand["sprite"]?.ToString() ?? "");
                        if (tex is null) continue;
                        var p = FrameVfxDefinition.Resolve(cand, texSize.X * 0.5, texSize.Y * 0.5);
                        Vector2 baseCharPx = FrameVfxDrawing.BaseSizeInCharPixels(tex.GetSize(), texSize);
                        Vector2 charScale = new(FrameRect.Size.X / Math.Max(1f, texSize.X), FrameRect.Size.Y / Math.Max(1f, texSize.Y));
                        Vector2 vSize = new(baseCharPx.X * (float)p.ScaleX * MathF.Abs(charScale.X), baseCharPx.Y * (float)p.ScaleY * MathF.Abs(charScale.Y));
                        Vector2 vCenter = PixelToView(new Vector2((float)p.X, (float)p.Y)) + ShakeOffset;
                        if (new Rect2(vCenter - vSize * 0.5f, vSize).Grow(10f).HasPoint(vMb.Position))
                        {
                            string cid = cand["id"]?.ToString() ?? "";
                            if (cid != SelectedVfxId)
                            {
                                SelectedVfxId = cid;
                                activeVfx = cand;
                                VfxSelected?.Invoke(cid);
                            }
                            break;
                        }
                    }
                    if (activeVfx is not null)
                    {
                        draggingVfx = true;
                        vfxDragHandle = "move";
                        vfxDragOrigin = vMb.Position;
                        var p = FrameVfxDefinition.Resolve(activeVfx, texSize.X * 0.5, texSize.Y * 0.5);
                        vfxStartPos = new Vector2((float)p.X, (float)p.Y);
                        vfxStartScale = new Vector2((float)p.ScaleX, (float)p.ScaleY);
                        AcceptEvent();
                        return;
                    }
                }
                else if (draggingVfx && activeVfx is not null)
                {
                    draggingVfx = false;
                    ApplyVfxCanvasDrag(activeVfx, vMb.Position, texSize, commit: true);
                    vfxDragHandle = "";
                    AcceptEvent();
                    return;
                }
            }
            if (input is InputEventMouseMotion vMm && draggingVfx && activeVfx is not null)
            {
                ApplyVfxCanvasDrag(activeVfx, vMm.Position, texSize, commit: false);
                AcceptEvent();
                return;
            }
        }
        else
        {
            draggingVfx = false;
            vfxDragHandle = "";
        }

        if (FrameTransformMode && FrameData is not null)
        {
            var bounds = FitArea.HasArea() ? FitArea : new Rect2(Vector2.Zero, Frame.GetSize());
            float baseFit = ComputeBaseFit(bounds);

            if (input is InputEventMouseButton fWheel && fWheel.Pressed && fWheel.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                float step = fWheel.ButtonIndex == MouseButton.WheelUp ? 0.05f : -0.05f;
                var (curX, curY) = CharacterAnimationProfile.FrameScale(FrameData);
                float nextX = curX, nextY = curY;
                if (fWheel.ShiftPressed)
                {
                    nextX = Math.Clamp(curX + step, 0.25f, 3.0f);
                }
                else if (fWheel.CtrlPressed || fWheel.AltPressed)
                {
                    nextY = Math.Clamp(curY + step, 0.25f, 3.0f);
                }
                else
                {
                    float curU = (float)CharacterAnimationProfile.Number(FrameData, "scale", (curX + curY) * 0.5f);
                    float nextU = Math.Clamp(curU + step, 0.25f, 3.0f);
                    float ratio = nextU / Math.Max(0.01f, curU);
                    nextX = Math.Clamp(curX * ratio, 0.25f, 3.0f);
                    nextY = Math.Clamp(curY * ratio, 0.25f, 3.0f);
                }
                float ox = (float)CharacterAnimationProfile.Number(FrameData, "offset_x", 0.0);
                float oy = (float)CharacterAnimationProfile.Number(FrameData, "offset_y", 0.0);
                CharacterAnimationProfile.SetFrameScale(FrameData, nextX, nextY);
                float nextUniform = (float)CharacterAnimationProfile.Number(FrameData, "scale", 1.0);
                QueueRedraw();
                FrameTransformChanged?.Invoke(nextUniform, ox, oy, true);
                AcceptEvent();
                return;
            }
            if (input is InputEventMouseButton fMb && fMb.ButtonIndex == MouseButton.Left)
            {
                if (fMb.Pressed)
                {
                    var (vx0, vx1, vy0, vy1) = FrameBoxInView();
                    var hRight = new Vector2(vx1, (vy0 + vy1) * 0.5f);
                    var hLeft = new Vector2(vx0, (vy0 + vy1) * 0.5f);
                    var hTop = new Vector2((vx0 + vx1) * 0.5f, vy0);
                    frameDragHandle = fMb.Position.DistanceTo(hRight) < 16f ? "scale_x_pos"
                        : fMb.Position.DistanceTo(hLeft) < 16f ? "scale_x_neg"
                        : fMb.Position.DistanceTo(hTop) < 16f ? "scale_y"
                        : "move";
                    draggingFrame = true;
                    frameDragOrigin = fMb.Position;
                    var (sx0, sy0) = CharacterAnimationProfile.FrameScale(FrameData);
                    frameStartScale = new Vector2(sx0, sy0);
                    frameStartOffset = new Vector2(
                        (float)CharacterAnimationProfile.Number(FrameData, "offset_x", 0.0),
                        (float)CharacterAnimationProfile.Number(FrameData, "offset_y", 0.0));
                    AcceptEvent();
                    return;
                }
                if (draggingFrame)
                {
                    draggingFrame = false;
                    ApplyFrameCanvasDrag(fMb.Position, baseFit, bounds, commit: true);
                    frameDragHandle = "";
                    AcceptEvent();
                    return;
                }
            }
            if (input is InputEventMouseMotion fMm && draggingFrame)
            {
                ApplyFrameCanvasDrag(fMm.Position, baseFit, bounds, commit: false);
                AcceptEvent();
                return;
            }
        }
        else
        {
            draggingFrame = false;
            frameDragHandle = "";
        }

        if (LightPlacementPreset.Length > 0 && input is InputEventMouseButton placeBtn && placeBtn.ButtonIndex == MouseButton.Left && placeBtn.Pressed)
        {
            string preset = LightPlacementPreset;
            LightPlacementPreset = "";
            LightPlaceRequested?.Invoke(preset, ViewToPixel(placeBtn.Position));
            QueueRedraw();
            AcceptEvent();
            return;
        }

        if (ContactTool.Length == 0 && ShowLightGizmos && input is InputEventMouseButton lMouse && lMouse.ButtonIndex == MouseButton.Left)
        {
            if (lMouse.Pressed)
            {
                var lights = CurrentGizmoLights();
                // Prioritize selected light handles, then other active lights
                foreach (var item in lights.OrderByDescending(x => (x.Light["id"]?.ToString() ?? "") == SelectedLightId))
                {
                    var l = item.Light;
                    string id = l["id"]?.ToString() ?? "";
                    string type = l["type"]?.ToString() ?? "point";
                    Vector2 startPx = new((float)CharacterAnimationProfile.Number(l, "x", Frame.GetWidth() * 0.5), (float)CharacterAnimationProfile.Number(l, "y", Frame.GetHeight() * 0.5));
                    Vector2 startView = PixelToView(startPx) + ShakeOffset;

                    if (type == "spot")
                    {
                        Vector2 aimView = SpotAimViewPoint(l, startView);
                        if (aimView.DistanceTo(lMouse.Position) < 16f)
                        {
                            lightDragId = id;
                            lightDragHandle = "aim";
                            LightSelected?.Invoke(id);
                            AcceptEvent();
                            return;
                        }
                    }
                    else if (type == "line")
                    {
                        Vector2 endPx = new((float)CharacterAnimationProfile.Number(l, "end_x", startPx.X + 60), (float)CharacterAnimationProfile.Number(l, "end_y", startPx.Y));
                        Vector2 endView = PixelToView(endPx) + ShakeOffset;
                        if (endView.DistanceTo(lMouse.Position) < 16f)
                        {
                            lightDragId = id;
                            lightDragHandle = "end";
                            LightSelected?.Invoke(id);
                            AcceptEvent();
                            return;
                        }
                    }

                    if (startView.DistanceTo(lMouse.Position) < 18f)
                    {
                        lightDragId = id;
                        lightDragHandle = "start";
                        LightSelected?.Invoke(id);
                        AcceptEvent();
                        return;
                    }
                }
            }
            else if (lightDragId.Length > 0)
            {
                string id = lightDragId;
                string handle = lightDragHandle;
                lightDragId = "";
                lightDragHandle = "";
                DispatchLightDrag(id, handle, lMouse.Position, commit: true);
                AcceptEvent();
                return;
            }
        }

        if (lightDragId.Length > 0 && input is InputEventMouseMotion lMotion)
        {
            DispatchLightDrag(lightDragId, lightDragHandle, lMotion.Position, commit: false);
            AcceptEvent();
            return;
        }

        if (input is InputEventMouseButton mouse && mouse.ButtonIndex == MouseButton.Left)
        {
            if (mouse.Pressed)
            {
                contactDrag = ContactTool;
                if (contactDrag.Length == 0 && ShowContacts && FrameData?["contacts"] is JsonObject contacts)
                    foreach (var pair in contacts)
                    {
                        var point = new Vector2((float)CharacterAnimationProfile.Number(pair.Value, "x", 0), (float)CharacterAnimationProfile.Number(pair.Value, "y", 0));
                        if (PixelToView(point).DistanceTo(mouse.Position) < 16) contactDrag = pair.Key;
                    }
                if (contactDrag.Length > 0) { temporary = ViewToPixel(mouse.Position); QueueRedraw(); AcceptEvent(); return; }
            }
            else if (contactDrag.Length > 0) { var kind = contactDrag; var point = ViewToPixel(mouse.Position); contactDrag = ""; temporary = null; ContactPlaced?.Invoke(kind, point); QueueRedraw(); AcceptEvent(); return; }
        }
        if (input is InputEventMouseMotion motion && contactDrag.Length > 0) { temporary = ViewToPixel(motion.Position); QueueRedraw(); AcceptEvent(); return; }
        if (input is InputEventMouseButton viewZoom && viewZoom.Pressed)
        {
            if (viewZoom.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                Zoom = Math.Clamp(Zoom + (viewZoom.ButtonIndex == MouseButton.WheelUp ? 0.1f : -0.1f), 0.5f, 3.0f);
                QueueRedraw();
                AcceptEvent();
                return;
            }
            if (viewZoom.ButtonIndex == MouseButton.Middle)
            {
                Zoom = 1f;
                QueueRedraw();
                AcceptEvent();
                return;
            }
        }
        if (Mirror && input is InputEventMouse e) { var copy = (InputEventMouse)e.Duplicate(); copy.Position = new(Size.X - e.Position.X, e.Position.Y); base._GuiInput(copy); }
        else base._GuiInput(input);
    }

    private void DispatchLightDrag(string lightId, string handle, Vector2 viewPos, bool commit)
    {
        var active = CurrentGizmoLights().FirstOrDefault(x => (x.Light["id"]?.ToString() ?? "") == lightId);
        if (active.Light is null || Frame is null) return;
        if (handle == "aim")
        {
            Vector2 startPx = new((float)CharacterAnimationProfile.Number(active.Light, "x", Frame.GetWidth() * 0.5), (float)CharacterAnimationProfile.Number(active.Light, "y", Frame.GetHeight() * 0.5));
            Vector2 startView = PixelToView(startPx) + ShakeOffset;
            Vector2 d = viewPos - startView;
            float deg = Mirror ? Mathf.RadToDeg(Mathf.Atan2(d.Y, -d.X)) : Mathf.RadToDeg(d.Angle());
            SpotAngleDragged?.Invoke(lightId, MathF.Round(deg, 1), commit);
        }
        else
        {
            LightDragged?.Invoke(lightId, handle, ViewToPixel(viewPos), commit);
        }
        QueueRedraw();
    }

    private (float MinX, float MaxX, float MinY, float MaxY) FrameBoxInView()
    {
        var bounds = FitArea.HasArea() ? FitArea : new Rect2(Vector2.Zero, Frame!.GetSize());
        var p0 = PixelToView(bounds.Position);
        var p1 = PixelToView(bounds.End);
        float minX = Math.Clamp(Math.Min(p0.X, p1.X), 8f, Math.Max(8f, Size.X - 8f));
        float maxX = Math.Clamp(Math.Max(p0.X, p1.X), 8f, Math.Max(8f, Size.X - 8f));
        float minY = Math.Clamp(Math.Min(p0.Y, p1.Y), 8f, Math.Max(8f, Size.Y - 8f));
        float maxY = Math.Clamp(Math.Max(p0.Y, p1.Y), 8f, Math.Max(8f, Size.Y - 8f));
        return (minX, maxX, minY, maxY);
    }

    private void ApplyFrameCanvasDrag(Vector2 viewPos, float baseFit, Rect2 bounds, bool commit)
    {
        if (FrameData is null) return;
        var delta = viewPos - frameDragOrigin;
        if (frameDragHandle is "scale_x_pos" or "scale_x_neg")
        {
            float halfW = Math.Max(8f, bounds.Size.X * baseFit * 0.5f);
            float dir = frameDragHandle == "scale_x_pos" ? 1f : -1f;
            float nextX = Math.Clamp(frameStartScale.X + (delta.X * dir) / halfW, 0.25f, 3.0f);
            CharacterAnimationProfile.SetFrameScale(FrameData, nextX, frameStartScale.Y);
            float ox = (float)CharacterAnimationProfile.Number(FrameData, "offset_x", 0.0);
            float oy = (float)CharacterAnimationProfile.Number(FrameData, "offset_y", 0.0);
            float sc = (float)CharacterAnimationProfile.Number(FrameData, "scale", 1.0);
            QueueRedraw();
            FrameTransformChanged?.Invoke(sc, ox, oy, commit);
            return;
        }
        if (frameDragHandle == "scale_y")
        {
            float baseH = Math.Max(12f, bounds.Size.Y * baseFit);
            float nextY = Math.Clamp(frameStartScale.Y - delta.Y / baseH, 0.25f, 3.0f);
            CharacterAnimationProfile.SetFrameScale(FrameData, frameStartScale.X, nextY);
            float ox = (float)CharacterAnimationProfile.Number(FrameData, "offset_x", 0.0);
            float oy = (float)CharacterAnimationProfile.Number(FrameData, "offset_y", 0.0);
            float sc = (float)CharacterAnimationProfile.Number(FrameData, "scale", 1.0);
            QueueRedraw();
            FrameTransformChanged?.Invoke(sc, ox, oy, commit);
            return;
        }

        float unitPx = CurrentMannequinBaseHeight() / 300f;
        float dx = (Mirror ? -delta.X : delta.X) / Math.Max(0.01f, unitPx);
        float dy = delta.Y / Math.Max(0.01f, unitPx);
        float nextOx = Math.Clamp((float)Math.Round(frameStartOffset.X + dx, 1), -300f, 300f);
        float nextOy = Math.Clamp((float)Math.Round(frameStartOffset.Y + dy, 1), -300f, 300f);
        float curScale = Math.Clamp((float)CharacterAnimationProfile.Number(FrameData, "scale", 1.0), 0.25f, 3.0f);
        FrameData["offset_x"] = nextOx;
        FrameData["offset_y"] = nextOy;
        QueueRedraw();
        FrameTransformChanged?.Invoke(curScale, nextOx, nextOy, commit);
    }

    private void ApplyVfxCanvasDrag(JsonObject vfx, Vector2 viewPos, Vector2 charTexSize, bool commit)
    {
        var delta = viewPos - vfxDragOrigin;
        Vector2 charScale = new(
            Math.Max(0.01f, FrameRect.Size.X / Math.Max(1f, charTexSize.X)),
            Math.Max(0.01f, FrameRect.Size.Y / Math.Max(1f, charTexSize.Y)));
        if (vfxDragHandle == "scale")
        {
            float factorX = 1f + ((Mirror ? -delta.X : delta.X) / Math.Max(24f, (selectedVfxBoundsView?.Size.X ?? 80f) * 0.5f));
            float factorY = 1f + (delta.Y / Math.Max(24f, (selectedVfxBoundsView?.Size.Y ?? 80f) * 0.5f));
            float uniform = (factorX + factorY) * 0.5f;
            bool freeAxes = Input.IsKeyPressed(Key.Shift);
            double nextSx = Math.Clamp(Math.Round(vfxStartScale.X * (freeAxes ? factorX : uniform), 3), 0.1, 8.0);
            double nextSy = Math.Clamp(Math.Round(vfxStartScale.Y * (freeAxes ? factorY : uniform), 3), 0.1, 8.0);
            vfx["scale_x"] = nextSx;
            vfx["scale_y"] = nextSy;
        }
        else
        {
            float dxPx = (Mirror ? -delta.X : delta.X) / charScale.X;
            float dyPx = delta.Y / charScale.Y;
            vfx["x"] = Math.Round(vfxStartPos.X + dxPx, 1);
            vfx["y"] = Math.Round(vfxStartPos.Y + dyPx, 1);
        }
        QueueRedraw();
        VfxTransformed?.Invoke(vfx["id"]?.ToString() ?? "", commit);
    }
}
