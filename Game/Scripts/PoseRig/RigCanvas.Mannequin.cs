using Godot;

namespace Threadbound.PoseRig;

internal enum ReferenceMannequinPose { Idle, Dash, Custom }

internal sealed partial class RigCanvas
{
    internal bool MannequinVisible = true;
    internal ReferenceMannequinPose MannequinPose = ReferenceMannequinPose.Idle;
    internal float MannequinOpacity = 0.35f;
    internal float MannequinScaleX = 1.0f;
    internal float MannequinScaleY = 1.0f;
    internal float MannequinScale
    {
        get => (MannequinScaleX + MannequinScaleY) * 0.5f;
        set { MannequinScaleX = value; MannequinScaleY = value; }
    }
    internal bool MannequinLocked = true;
    internal bool MannequinFlipX;
    internal bool MannequinOnTop = true;
    internal bool MannequinRealScale = true;
    internal string? CustomMannequinFile { get; private set; }
    internal string CustomMannequinLabel { get; private set; } = "";
    internal Vector2 MannequinOffset = Vector2.Zero;
    internal event Action? MannequinMoved;

    private Texture2D? mannequinIdleTexture, mannequinDashTexture, customMannequinTexture;
    private float customFeetFromBottom;
    private bool draggingMannequin;
    private Vector2 mannequinDragOrigin, mannequinDragStartOffset;

    internal void SetCustomMannequinFile(string file)
    {
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
            throw new FileNotFoundException("Imagem de comparação não encontrada.", file);
        using var image = Image.LoadFromFile(file);
        if (image is null || image.IsEmpty())
            throw new InvalidDataException("Não foi possível carregar a imagem de comparação.");
        int w = image.GetWidth(), h = image.GetHeight(), maxOpaqueY = -1;
        for (int y = h - 1; y >= 0 && maxOpaqueY < 0; y--)
        for (int x = 0; x < w; x++)
            if (image.GetPixel(x, y).A > 0.06f) { maxOpaqueY = y; break; }
        customFeetFromBottom = maxOpaqueY >= 0 ? Math.Max(0, h - 1 - maxOpaqueY) : 0f;
        customMannequinTexture = ImageTexture.CreateFromImage(image);
        CustomMannequinFile = file;
        CustomMannequinLabel = Path.GetFileName(file);
        MannequinPose = ReferenceMannequinPose.Custom;
        MannequinVisible = true;
        MannequinLocked = false;
        MannequinOnTop = true;
        MannequinRealScale = true;
        MannequinOpacity = 0.55f;
        MannequinScaleX = 1.0f;
        MannequinScaleY = 1.0f;
        MannequinOffset = Vector2.Zero;
        QueueRedraw();
    }

    internal void ClearCustomMannequin()
    {
        customMannequinTexture = null;
        CustomMannequinFile = null;
        CustomMannequinLabel = "";
        customFeetFromBottom = 0f;
        if (MannequinPose == ReferenceMannequinPose.Custom)
            MannequinPose = ReferenceMannequinPose.Idle;
        QueueRedraw();
    }

    private Texture2D? EnsureMannequinTexture(ReferenceMannequinPose pose)
    {
        if (pose == ReferenceMannequinPose.Custom) return customMannequinTexture;
        if (pose == ReferenceMannequinPose.Idle)
        {
            mannequinIdleTexture ??= LoadMannequinTexture("res://Art/PoseRig/mannequin_idle.png");
            return mannequinIdleTexture;
        }
        mannequinDashTexture ??= LoadMannequinTexture("res://Art/PoseRig/mannequin_dash.png");
        return mannequinDashTexture;
    }

    private static Texture2D? LoadMannequinTexture(string resourcePath)
    {
        string path = ProjectSettings.GlobalizePath(resourcePath);
        if (!File.Exists(path)) return null;
        using var image = Image.LoadFromFile(path);
        return image is null || image.IsEmpty() ? null : ImageTexture.CreateFromImage(image);
    }

    private bool TryComputeMannequinTransform(out Texture2D texture, out Vector2 texSize, out float scaleX, out float finalScaleY, out Vector2 topLeft, out Rect2 canvasBounds)
    {
        texture = null!;
        texSize = Vector2.Zero;
        scaleX = finalScaleY = 1f;
        topLeft = Vector2.Zero;
        canvasBounds = new Rect2();
        if (!MannequinVisible || Compare || Source is null) return false;
        if (EnsureMannequinTexture(MannequinPose) is not { } loaded) return false;

        texSize = loaded.GetSize();
        if (texSize.X <= 0 || texSize.Y <= 0) return false;

        bool realScale = MannequinPose == ReferenceMannequinPose.Custom && MannequinRealScale;
        float targetHeight = subject.HasArea() ? Math.Max(64f, subject.Size.Y) : Source.Height * 0.80f;
        Vector2 groundAnchor = subject.HasArea()
            ? new Vector2(subject.GetCenter().X, subject.End.Y)
            : new Vector2(Source.Width * 0.5f, Source.Height * 0.90f);

        float baseScale = realScale ? 1.0f : targetHeight / texSize.Y;
        float finalScaleX = Math.Max(0.05f, baseScale * MannequinScaleX);
        finalScaleY = Math.Max(0.05f, baseScale * MannequinScaleY);
        scaleX = MannequinFlipX ? -finalScaleX : finalScaleX;
        float feetPad = MannequinPose == ReferenceMannequinPose.Custom ? customFeetFromBottom : 0f;

        topLeft = new Vector2(
            groundAnchor.X + MannequinOffset.X - (texSize.X * 0.5f * scaleX),
            groundAnchor.Y + MannequinOffset.Y - ((texSize.Y - feetPad) * finalScaleY)
        );
        float boxLeft = MannequinFlipX ? topLeft.X - texSize.X * finalScaleX : topLeft.X;
        canvasBounds = new Rect2(boxLeft, topLeft.Y, texSize.X * finalScaleX, texSize.Y * finalScaleY);
        texture = loaded;
        return true;
    }

    private void DrawReferenceMannequin()
    {
        if (!TryComputeMannequinTransform(out var texture, out _, out float scaleX, out float finalScaleY, out var topLeft, out var canvasBounds))
            return;

        var transform = new Transform2D(0f, new Vector2(scaleX, finalScaleY), 0f, topLeft);
        DrawSetTransformMatrix(fit * transform);
        DrawTexture(texture, Vector2.Zero, new Color(1f, 1f, 1f, Math.Clamp(MannequinOpacity, 0f, 1f)));
        DrawSetTransformMatrix(Transform2D.Identity);
        if (MannequinPose == ReferenceMannequinPose.Custom && !MannequinLocked)
        {
            var topRight = fit * new Vector2(canvasBounds.End.X, canvasBounds.Position.Y);
            var botLeft = fit * new Vector2(canvasBounds.Position.X, canvasBounds.End.Y);
            var tl = fit * canvasBounds.Position;
            var br = fit * canvasBounds.End;
            DrawPolyline([tl, topRight, br, botLeft, tl], new Color("79e8dd"), 1.5f, true);
        }
    }

    private bool TryBeginMannequinDrag(Vector2 local)
    {
        if (MannequinLocked || !MannequinVisible || MaskView || Compare) return false;
        if (Tool is not (RigTool.Select or RigTool.Move)) return false;
        bool onTopHit = MannequinPose == ReferenceMannequinPose.Custom && MannequinOnTop
            && TryComputeMannequinTransform(out _, out _, out _, out _, out _, out var bounds)
            && bounds.HasPoint(local);
        if (!onTopHit && Hit(SpriteTransformMatrix().AffineInverse() * local) is not null) return false;

        draggingMannequin = true;
        mannequinDragOrigin = local;
        mannequinDragStartOffset = MannequinOffset;
        return true;
    }

    private bool TryDragMannequin(Vector2 local)
    {
        if (!draggingMannequin) return false;
        MannequinOffset = mannequinDragStartOffset + (local - mannequinDragOrigin);
        MannequinMoved?.Invoke();
        QueueRedraw();
        return true;
    }

    private bool TryEndMannequinDrag()
    {
        if (!draggingMannequin) return false;
        draggingMannequin = false;
        return true;
    }
}
