using Godot;

namespace Threadbound.PoseRig;

internal sealed partial class RigInpaintCanvas : Control
{
    private static readonly Color CheckA = new("4b4c51"), CheckB = new("37383e");
    private Vector2I canvasSize;
    private ImageTexture? sprite, overlay;
    private byte[]? mask, previewPixels;
    private bool redrawMask;
    private MouseButton strokeButton;
    private Vector2? last, cursor;
    private Rect2? viewRegion;
    private bool panning;
    internal event Action<Rect2?>? ViewChanged;
    internal Rect2 SourceRegion => viewRegion??new Rect2(Vector2.Zero,canvasSize);
    internal void SetViewRegion(Rect2? region){viewRegion=region;QueueRedraw();}

    internal bool Editable;
    internal bool ShowMask = true;
    internal float BrushRadius = 12;
    internal event Action<Vector2, Vector2, bool>? Stroke;
    internal Rect2 ImageRect
    {
        get
        {
            if (canvasSize.X <= 0 || canvasSize.Y <= 0) return default;
            var space = (Size - new Vector2(10, 10)).Max(Vector2.Zero);
            var region=SourceRegion;
            float scale = Math.Min(space.X / region.Size.X, space.Y / region.Size.Y);
            var size = region.Size * scale;
            return new Rect2((Size - size) / 2, size);
        }
    }

    public override void _Ready()
    {
        TextureFilter = TextureFilterEnum.Nearest;
        ClipContents=true;
        MouseFilter=MouseFilterEnum.Stop;
        MouseExited += () => { last = cursor = null; QueueRedraw(); };
    }

    internal void SetCanvasSize(Vector2I size)
    {
        canvasSize = size;
        QueueRedraw();
    }

    internal void SetSprite(RigRaster? image)
    {
        var old = sprite;
        sprite = null;
        if (image is not null)
        {
            using var pixels = image.ToImage();
            sprite = ImageTexture.CreateFromImage(pixels);
            canvasSize = image.Size;
        }
        old?.Dispose();
        QueueRedraw();
    }

    internal void SetMask(byte[] data)
    {
        mask = data;
        MaskChanged();
    }

    internal void MaskChanged()
    {
        redrawMask = true;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("202124"));
        var rect = ImageRect;
        if (!rect.HasArea()) return;
        DrawRect(rect, CheckA);
        const int cell = 14;
        for (int y = 0, row = 0; y < rect.Size.Y; y += cell, row++)
        for (int x = row % 2 * cell; x < rect.Size.X; x += cell * 2)
            DrawRect(new Rect2(rect.Position + new Vector2(x, y), new Vector2(Math.Min(cell, rect.Size.X - x), Math.Min(cell, rect.Size.Y - y))), CheckB);
        if (sprite is not null) DrawTextureRectRegion(sprite, rect, SourceRegion);
        if (mask is not null && ShowMask)
        {
            if (redrawMask) UpdateOverlay(mask);
            var ratio=(Vector2)overlay!.GetSize()/canvasSize;
            DrawTextureRectRegion(overlay!,rect,new Rect2(SourceRegion.Position*ratio,SourceRegion.Size*ratio));
        }
        if (Editable && cursor is { } at)
            DrawArc(at, BrushRadius * rect.Size.X / SourceRegion.Size.X, 0, Mathf.Tau, 28, Colors.White, 1, true);
    }

    private void UpdateOverlay(byte[] data)
    {
        float ratio = Math.Min(1, 640f / Math.Max(canvasSize.X, canvasSize.Y));
        int w = Math.Max(1, Mathf.RoundToInt(canvasSize.X * ratio)), h = Math.Max(1, Mathf.RoundToInt(canvasSize.Y * ratio));
        if (previewPixels is null)
        {
            previewPixels = new byte[w * h * 4];
            for (int i = 0; i < previewPixels.Length; i += 4)
            {
                previewPixels[i] = 93;
                previewPixels[i + 1] = 225;
                previewPixels[i + 2] = 228;
            }
        }
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
            previewPixels[4 * (y * w + x) + 3] = (byte)(data[(y * canvasSize.Y / h) * canvasSize.X + x * canvasSize.X / w] * 146 / 255);
        using var pixels = Image.CreateFromData(w, h, false, Image.Format.Rgba8, previewPixels);
        if (overlay is null) overlay = ImageTexture.CreateFromImage(pixels);
        else overlay.Update(pixels);
        redrawMask = false;
    }

    public override void _GuiInput(InputEvent @event)
    {
        if(@event is InputEventMouseButton zoom&&zoom.Pressed&&zoom.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            if(!ImageRect.HasArea())return;
            var old=SourceRegion;float factor=zoom.ButtonIndex==MouseButton.WheelUp?.85f:1/.85f;
            var size=(old.Size*factor).Clamp(new Vector2(16,16).Min(canvasSize),canvasSize);
            var at=old.Position+(zoom.Position-ImageRect.Position)*old.Size/ImageRect.Size;
            var position=(at-(at-old.Position)*size/old.Size).Clamp(Vector2.Zero,(Vector2)canvasSize-size);
            viewRegion=new Rect2(position,size);ViewChanged?.Invoke(viewRegion);QueueRedraw();AcceptEvent();return;
        }
        if(@event is InputEventMouseButton middle&&middle.ButtonIndex==MouseButton.Middle){panning=middle.Pressed;AcceptEvent();return;}
        if(@event is InputEventMouseMotion pan&&panning)
        {
            if(!ImageRect.HasArea())return;
            var region=SourceRegion;
            var position=(region.Position-pan.Relative*region.Size/ImageRect.Size).Clamp(Vector2.Zero,(Vector2)canvasSize-region.Size);
            viewRegion=new Rect2(position,region.Size);ViewChanged?.Invoke(viewRegion);QueueRedraw();AcceptEvent();return;
        }
        if (!Editable || mask is null) return;
        var rect = ImageRect;
        if (@event is InputEventMouseButton { ButtonIndex: MouseButton.Left or MouseButton.Right } button)
        {
            if (!button.Pressed)
            {
                if (strokeButton == button.ButtonIndex) { strokeButton = MouseButton.None; last = null; }
                return;
            }
            if (!rect.HasPoint(button.Position)) return;
            strokeButton = button.ButtonIndex;
            Vector2 point = ToPixel(button.Position);
            Stroke?.Invoke(point, point, strokeButton == MouseButton.Right);
            last = point;
            AcceptEvent();
        }
        else if (@event is InputEventMouseMotion motion)
        {
            cursor = rect.HasPoint(motion.Position) ? motion.Position : null;
            var held = strokeButton == MouseButton.Right ? MouseButtonMask.Right : MouseButtonMask.Left;
            if ((motion.ButtonMask & held) == 0) { strokeButton = MouseButton.None; last = null; }
            if (strokeButton != MouseButton.None && cursor is not null)
            {
                Vector2 point = ToPixel(motion.Position);
                Stroke?.Invoke(last ?? point, point, strokeButton == MouseButton.Right);
                last = point;
                AcceptEvent();
            }
            else last = null;
            QueueRedraw();
        }

        Vector2 ToPixel(Vector2 local) => SourceRegion.Position+(local-rect.Position)*(SourceRegion.Size/rect.Size);
    }
}
