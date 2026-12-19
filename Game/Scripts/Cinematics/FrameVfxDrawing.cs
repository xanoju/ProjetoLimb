using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using Godot;
using Threadbound.Presentation;

/// <summary>Shared per-frame VFX overlay texture cache and transform/draw math for Editor and DuelView.</summary>
public static class FrameVfxDrawing
{
    public const string DefaultYellowCollisionEffectId = "impacts/subtle-jab-pop";
    public const string DefaultYellowCollisionFramesDir = "res://Resources/Vfx/Frames/impacts_subtle-jab-pop";
    public const double DefaultYellowCollisionFrameSeconds = 0.05;

    private static readonly Dictionary<string, (long CheckedTick, long Modified, long Length, Texture2D Texture)> Cache = new(StringComparer.Ordinal);
    private static readonly long CacheTtlTicks = Stopwatch.Frequency / 2;
    private static readonly Font? FallbackFont = ThemeDB.FallbackFont;
    private static Texture2D[]? defaultYellowCollisionFrames;

    public static Texture2D[] LoadDefaultYellowCollisionFrames()
    {
        if (defaultYellowCollisionFrames is { Length: > 0 } cached && cached.All(t => GodotObject.IsInstanceValid(t)))
            return cached;

        string dir = ProjectSettings.GlobalizePath(DefaultYellowCollisionFramesDir);
        if (!Directory.Exists(dir)) return [];
        var list = new List<Texture2D>();
        foreach (string file in Directory.EnumerateFiles(dir, "*.png").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
        {
            var tex = LoadTexture(DefaultYellowCollisionFramesDir + "/" + Path.GetFileName(file));
            if (tex is not null) list.Add(tex);
        }
        defaultYellowCollisionFrames = list.ToArray();
        return defaultYellowCollisionFrames;
    }

    public static Texture2D? LoadTexture(string resource)
    {
        if (string.IsNullOrWhiteSpace(resource) || !resource.StartsWith("res://", StringComparison.Ordinal))
            return null;
        long now = Stopwatch.GetTimestamp();
        if (Cache.TryGetValue(resource, out var known) && now - known.CheckedTick < CacheTtlTicks && GodotObject.IsInstanceValid(known.Texture))
            return known.Texture;
        string full = ProjectSettings.GlobalizePath(resource);
        if (!File.Exists(full)) return null;
        var info = SpriteSourceMetadata.Read(resource);
        if (known.Texture is not null && known.Modified == info.Modified && known.Length == info.Length && GodotObject.IsInstanceValid(known.Texture))
        {
            Cache[resource] = (now, known.Modified, known.Length, known.Texture);
            return known.Texture;
        }
        using var img = Image.LoadFromFile(full);
        if (img is null || img.IsEmpty()) return null;
        var tex = ImageTexture.CreateFromImage(img);
        Cache[resource] = (now, info.Modified, info.Length, tex);
        return tex;
    }

    /// <summary>Natural base display size in character-source pixels for a VFX texture at 1.0x scale.</summary>
    public static Vector2 BaseSizeInCharPixels(Vector2 vfxTexSize, Vector2 charTexSize)
    {
        float baseCharH = Math.Max(64f, charTexSize.Y * 0.35f);
        float ratio = baseCharH / Math.Max(1f, vfxTexSize.Y);
        return new Vector2(vfxTexSize.X * ratio, vfxTexSize.Y * ratio);
    }

    public static IEnumerable<JsonObject> OrderedLayers(JsonNode? frame, bool frontOnly, bool backOnly)
    {
        if (frame?["vfx"] is not JsonArray arr || arr.Count == 0) yield break;
        if (arr.Count == 1)
        {
            if (arr[0] is JsonObject single)
            {
                bool isFront = FrameVfxDefinition.Resolve(single, 0, 0).Order >= 0;
                if ((!frontOnly || isFront) && (!backOnly || !isFront))
                    yield return single;
            }
            yield break;
        }
        var ordered = new List<(JsonObject Node, int Order)>(arr.Count);
        foreach (var item in arr)
        {
            if (item is not JsonObject node) continue;
            int order = FrameVfxDefinition.Resolve(node, 0, 0).Order;
            bool isFront = order >= 0;
            if ((frontOnly && !isFront) || (backOnly && isFront)) continue;
            ordered.Add((node, order));
        }
        if (ordered.Count > 1) ordered.Sort((a, b) => a.Order.CompareTo(b.Order));
        foreach (var entry in ordered) yield return entry.Node;
    }

    public static void DrawInCharacterView(
        CanvasItem target,
        JsonObject vfxNode,
        Vector2 charTexSize,
        Func<Vector2, Vector2> pixelToView,
        Vector2 charPixelToViewScale,
        bool mirror,
        Vector2 shakeOffset,
        bool additivePass,
        bool drawSelectionBox = false,
        string? selectedVfxId = null,
        Action<Rect2, Vector2, Vector2>? reportSelectedScreenBounds = null)
    {
        var p = FrameVfxDefinition.Resolve(vfxNode, charTexSize.X * 0.5, charTexSize.Y * 0.5);
        bool isAdd = p.Blend == "add";
        if (isAdd != additivePass) return;

        string sprite = vfxNode["sprite"]?.ToString() ?? "";
        var tex = LoadTexture(sprite);
        if (tex is null) return;

        Vector2 baseCharPx = BaseSizeInCharPixels(tex.GetSize(), charTexSize);
        Vector2 viewSize = new(
            Math.Max(4f, baseCharPx.X * (float)p.ScaleX * MathF.Abs(charPixelToViewScale.X)),
            Math.Max(4f, baseCharPx.Y * (float)p.ScaleY * MathF.Abs(charPixelToViewScale.Y)));
        Vector2 centerView = pixelToView(new Vector2((float)p.X, (float)p.Y)) + shakeOffset;
        float rotRad = Mathf.DegToRad((float)p.RotationDeg) * (mirror ? -1f : 1f);
        Vector2 flipScale = new(mirror ? -1f : 1f, 1f);

        target.DrawSetTransform(centerView, rotRad, flipScale);
        target.DrawTextureRect(tex, new Rect2(-viewSize * 0.5f, viewSize), false, new Color(1f, 1f, 1f, (float)p.Opacity));
        target.DrawSetTransform(Vector2.Zero, 0f, Vector2.One);

        if (drawSelectionBox && string.Equals(vfxNode["id"]?.ToString(), selectedVfxId, StringComparison.Ordinal))
        {
            var box = new Rect2(centerView - viewSize * 0.5f, viewSize);
            reportSelectedScreenBounds?.Invoke(box, centerView, viewSize);
        }
    }

    public static void DrawSelectionGizmo(CanvasItem target, Rect2 axisAlignedBounds, string label = "VFX")
    {
        Color rim = new("8cf4ff");
        Color handleFill = new("f5b942");
        target.DrawRect(axisAlignedBounds, new Color(rim, 0.85f), false, 1.75f);
        var center = axisAlignedBounds.GetCenter();
        target.DrawLine(center - new Vector2(8, 0), center + new Vector2(8, 0), rim, 2f);
        target.DrawLine(center - new Vector2(0, 8), center + new Vector2(0, 8), rim, 2f);
        var corner = axisAlignedBounds.End;
        target.DrawRect(new Rect2(corner - new Vector2(6, 6), new Vector2(12, 12)), handleFill);
        target.DrawRect(new Rect2(corner - new Vector2(6, 6), new Vector2(12, 12)), new Color("101316"), false, 1.5f);
        if (FallbackFont is not null)
            target.DrawString(FallbackFont, axisAlignedBounds.Position + new Vector2(4, -6), label, HorizontalAlignment.Left, -1, 12, rim);
    }
}
