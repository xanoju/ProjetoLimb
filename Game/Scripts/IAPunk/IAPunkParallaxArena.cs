using System.Text.Json.Nodes;
using Godot;
using Threadbound.Presentation;

public enum ParallaxPass
{
    Background,
    Foreground
}

public enum ParallaxTileMode
{
    Mirror,
    Repeat,
    Clamp,
    None
}

public readonly record struct ParallaxLayerDraw(
    Texture2D Texture,
    string FilePath,
    Rect2 DestRect,
    Rect2 SourceRect,
    bool MirrorX,
    Color Tint,
    bool Opaque,
    bool IsWorldFloorLocked,
    string LayerId
);

public readonly record struct ParallaxCameraState(
    Rect2 StageRect,
    Rect2 ArenaRect,
    float ArenaCenterX,
    float ArenaCenterY,
    float ArenaZoom,
    float PixelsPerUnit,
    float AnchorX,
    float WorldGroundY,
    VisualBounds ArenaBounds,
    double ClockSeconds,
    bool ReducedMotion,
    bool ReferenceHudActive,
    bool DynamicCamera
);

public sealed class IAPunkParallaxLayer
{
    public string Id { get; init; } = "";
    public string FilePath { get; init; } = "";
    public Texture2D Texture { get; init; } = null!;
    public float DepthX { get; init; } = 1f;
    public float DepthY { get; init; } = 1f;
    public float ZoomWeight { get; init; } = 1f;
    public ParallaxPass Pass { get; init; } = ParallaxPass.Background;
    public Color Tint { get; init; } = Colors.White;
    public bool Opaque { get; init; }
    public float AmbientDriftX { get; init; }
    public ParallaxTileMode TileX { get; init; } = ParallaxTileMode.Mirror;
    public float Scale { get; init; } = 1f;
    public float VerticalOffset { get; init; }
    public bool BottomExtend { get; init; }
    public bool Visible { get; init; } = true;
    public float ContentTopNormalized { get; init; }
    public float ContentBottomNormalized { get; init; } = 1f;

    public bool IsWorldFloorLocked =>
        Pass == ParallaxPass.Background &&
        !Opaque &&
        MathF.Abs(DepthX - 1f) < 0.001f &&
        MathF.Abs(DepthY - 1f) < 0.001f &&
        MathF.Abs(ZoomWeight - 1f) < 0.001f;
}

/// <summary>
/// Data-driven multi-layer parallax arena renderer for Duelo 2.0.
/// Reads res://Art/IAPunk/Environments/ParallaxArena/parallax_manifest.json and draws
/// depth-scaled background layers (behind fighters, with 1:1 world-locked stage floor)
/// and foreground framing layers (in front of fighters, clipped strictly to arenaRect).
/// </summary>
public sealed class IAPunkParallaxArena
{
    private const float ReferenceStageWorldHeight = 810.4f; // 1440 * 941 / 1672 (16:9 design height)
    private const float ReferenceFighterMidHeight = 150f;
    private const float MaxHorizonLiftFraction = 0.025f;
    private const float DefaultForegroundScale = 1.00f;

    private static readonly Dictionary<string, (long Ticks, IAPunkParallaxArena? Arena)> ArenaCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (long Ticks, Texture2D Texture, float ContentTop, float ContentBottom)> TextureCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, (long Ticks, Texture2D Texture)> PreviewCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<Texture2D> PreviewTextures = [];

    public int Version { get; private init; } = 1;
    public string ArenaId { get; private init; } = "iapunk_parallax";
    public string ManifestPath { get; private init; } = "";
    public float CanvasWidth { get; private init; } = 2048f;
    public float CanvasHeight { get; private init; } = 1080f;
    public float HorizonY { get; private init; } = 0.52f;
    public float GroundY { get; private init; } = 0.72f;
    public string LightingPresetId { get; private init; } = "";
    public BattleAtmosphereParticles? BattleParticles { get; private init; }
    public IAPunkParallaxLayer[] Layers { get; private init; } = [];
    public IAPunkParallaxLayer[] BackgroundLayers { get; private init; } = [];
    public IAPunkParallaxLayer[] ForegroundLayers { get; private init; } = [];

    public static bool IsPreviewTexture(Texture2D? texture) =>
        texture is not null && PreviewTextures.Contains(texture);

    /// <summary>
    /// Resolves a parallax arena for a profile Background path.
    /// Activates for explicit parallax manifest paths AND for default legacy duel paths
    /// when the manifest and all required textures exist; returns null for explicit single-texture
    /// backdrops (Workshop, Cargo, or custom non-IAPunk textures) or when assets are missing.
    /// </summary>
    public static IAPunkParallaxArena? TryResolve(string? backgroundPath, bool isCampaignEncounter = false)
    {
        if (IAPunkArt.IsParallaxManifestPath(backgroundPath))
            return TryLoad(backgroundPath!);

        if (string.IsNullOrWhiteSpace(backgroundPath) ||
            backgroundPath.Equals(IAPunkArt.LegacyDuel, StringComparison.OrdinalIgnoreCase) ||
            backgroundPath.Equals(IAPunkArt.LegacyLab, StringComparison.OrdinalIgnoreCase))
        {
            return TryLoad(IAPunkArt.ParallaxArena);
        }

        // Explicit single-texture backdrop (oficina.png, patio.png, or custom user image):
        // stay on single-texture renderer.
        return null;
    }

    public static IAPunkParallaxArena? TryLoad(string manifestPath)
    {
        if (string.IsNullOrWhiteSpace(manifestPath)) return null;
        string diskPath = Globalize(manifestPath);
        if (!File.Exists(diskPath)) return null;

        long ticks = File.GetLastWriteTimeUtc(diskPath).Ticks;
        if (ArenaCache.TryGetValue(diskPath, out var cached) && cached.Ticks == ticks)
            return cached.Arena;

        IAPunkParallaxArena? loaded = ParseManifest(manifestPath, diskPath);
        ArenaCache[diskPath] = (ticks, loaded);
        return loaded;
    }

    public static Texture2D? PreviewTexture(string manifestPath)
    {
        var arena = TryLoad(manifestPath);
        if (arena is null || arena.BackgroundLayers.Length == 0) return null;

        string diskPath = Globalize(manifestPath);
        long ticks = File.Exists(diskPath) ? File.GetLastWriteTimeUtc(diskPath).Ticks : 0;
        if (PreviewCache.TryGetValue(diskPath, out var cached) && cached.Ticks == ticks)
            return cached.Texture;

        try
        {
            const int previewW = 1024;
            const int previewH = 540;
            using var composite = Image.CreateEmpty(previewW, previewH, false, Image.Format.Rgba8);
            composite.Fill(new Color("16191f"));

            for (int i = 0; i < arena.BackgroundLayers.Length; i++)
            {
                var layer = arena.BackgroundLayers[i];
                if (!layer.Visible) continue;
                using var img = layer.Texture.GetImage();
                if (img is null || img.IsEmpty()) continue;
                if (img.IsCompressed() && img.Decompress() != Error.Ok) continue;
                if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
                if (img.GetWidth() != previewW || img.GetHeight() != previewH)
                    img.Resize(previewW, previewH, Image.Interpolation.Bilinear);

                if (layer.Opaque && i == 0)
                    composite.BlitRect(img, new Rect2I(0, 0, previewW, previewH), Vector2I.Zero);
                else
                    composite.BlendRect(img, new Rect2I(0, 0, previewW, previewH), Vector2I.Zero);
            }

            var texture = ImageTexture.CreateFromImage(composite);
            PreviewTextures.Add(texture);
            PreviewCache[diskPath] = (ticks, texture);
            return texture;
        }
        catch (Exception ex)
        {
            GD.PushWarning("IAPunkParallaxArena preview fallback: " + ex.Message);
            return null;
        }
    }

    public void DrawBackground(CanvasItem canvas, ParallaxCameraState cam)
    {
        if (BackgroundLayers.Length == 0) return;
        Rect2 clipRect = cam.ReferenceHudActive ? cam.StageRect : cam.ArenaRect;
        if (clipRect.Size.X <= 1f || clipRect.Size.Y <= 1f) return;

        ComputeSharedMetrics(cam, clipRect, out float camZoom, out float ppu, out Vector2 camScreenCenter,
            out float baseWorldPerTexPx, out float worldHorizonY, out float refCamY,
            out float floorHorizonScreenY, out float floorGroundScreenY);

        for (int i = 0; i < BackgroundLayers.Length; i++)
        {
            var layer = BackgroundLayers[i];
            if (!layer.Visible) continue;

            DrawBackgroundLayer(
                canvas, layer, cam, clipRect, camZoom, ppu, camScreenCenter,
                baseWorldPerTexPx, worldHorizonY, refCamY, floorHorizonScreenY, floorGroundScreenY);
        }

        canvas.DrawSetTransform(Vector2.Zero);
    }

    public void DrawForeground(CanvasItem canvas, ParallaxCameraState cam)
    {
        if (ForegroundLayers.Length == 0) return;
        Rect2 clipRect = cam.ReferenceHudActive ? cam.StageRect : cam.ArenaRect;
        if (clipRect.Size.X <= 1f || clipRect.Size.Y <= 1f) return;

        ComputeSharedMetrics(cam, clipRect,
            out float camZoom, out float ppu, out Vector2 camScreenCenter,
            out float baseWorldPerTexPx, out float worldHorizonY, out float refCamY,
            out _, out _);

        for (int i = 0; i < ForegroundLayers.Length; i++)
        {
            var layer = ForegroundLayers[i];
            if (!layer.Visible) continue;

            DrawForegroundLayer(
                canvas, layer, cam, clipRect, camZoom, ppu, camScreenCenter,
                baseWorldPerTexPx, worldHorizonY, refCamY);
        }

        canvas.DrawSetTransform(Vector2.Zero);
    }

    public void CollectLayerDraws(ParallaxPass pass, ParallaxCameraState cam, List<ParallaxLayerDraw> output)
    {
        var layers = pass == ParallaxPass.Background ? BackgroundLayers : ForegroundLayers;
        if (layers.Length == 0) return;
        Rect2 clipRect = cam.ReferenceHudActive ? cam.StageRect : cam.ArenaRect;
        if (clipRect.Size.X <= 1f || clipRect.Size.Y <= 1f) return;

        ComputeSharedMetrics(cam, clipRect, out float camZoom, out float ppu, out Vector2 camScreenCenter,
            out float baseWorldPerTexPx, out float worldHorizonY, out float refCamY,
            out float floorHorizonScreenY, out float floorGroundScreenY);

        for (int i = 0; i < layers.Length; i++)
        {
            var layer = layers[i];
            if (!layer.Visible) continue;
            if (pass == ParallaxPass.Background)
            {
                DrawBackgroundLayer(null, layer, cam, clipRect, camZoom, ppu, camScreenCenter,
                    baseWorldPerTexPx, worldHorizonY, refCamY, floorHorizonScreenY, floorGroundScreenY, output);
            }
            else
            {
                DrawForegroundLayer(null, layer, cam, clipRect, camZoom, ppu, camScreenCenter,
                    baseWorldPerTexPx, worldHorizonY, refCamY, output);
            }
        }
    }

    public void ComputeFloorBandScreenY(ParallaxCameraState cam, out float floorHorizonScreenY, out float floorGroundScreenY)
    {
        ComputeSharedMetrics(cam, cam.StageRect, out _, out _, out _, out _, out _, out _, out floorHorizonScreenY, out floorGroundScreenY);
    }

    private void ComputeSharedMetrics(
        ParallaxCameraState cam,
        Rect2 stageRect,
        out float camZoom,
        out float ppu,
        out Vector2 camScreenCenter,
        out float baseWorldPerTexPx,
        out float worldHorizonY,
        out float refCamY,
        out float floorHorizonScreenY,
        out float floorGroundScreenY)
    {
        camZoom = Math.Max(0.1f, cam.ArenaZoom);
        ppu = Math.Max(0.01f, cam.PixelsPerUnit);
        camScreenCenter = cam.ArenaRect.GetCenter();

        float stageWorldHeight = stageRect.Size.Y / ppu;
        float baseArtWorldHeight = Math.Max(ReferenceStageWorldHeight, stageWorldHeight);
        baseWorldPerTexPx = baseArtWorldHeight / Math.Max(1f, CanvasHeight);

        worldHorizonY = cam.WorldGroundY - (GroundY - HorizonY) * baseArtWorldHeight;
        refCamY = cam.WorldGroundY - ReferenceFighterMidHeight;

        floorGroundScreenY = camScreenCenter.Y + (cam.WorldGroundY - cam.ArenaCenterY) * (camZoom * ppu);
        floorHorizonScreenY = camScreenCenter.Y + (worldHorizonY - cam.ArenaCenterY) * (camZoom * ppu);
    }

    private void DrawBackgroundLayer(
        CanvasItem? canvas,
        IAPunkParallaxLayer layer,
        ParallaxCameraState cam,
        Rect2 clipRect,
        float camZoom,
        float ppu,
        Vector2 camScreenCenter,
        float baseWorldPerTexPx,
        float worldHorizonY,
        float refCamY,
        float floorHorizonScreenY,
        float floorGroundScreenY,
        List<ParallaxLayerDraw>? collector = null)
    {
        float texW = layer.Texture.GetWidth();
        float texH = layer.Texture.GetHeight();
        if (texW <= 0 || texH <= 0) return;

        float driftWorld = cam.ReducedMotion ? 0f : layer.AmbientDriftX * (float)cam.ClockSeconds;
        float tileW, tileH, centerX, tileY;

        if (layer.IsWorldFloorLocked)
        {
            // Exact 1:1 projection matching DuelView.ArenaPoint(world) so fighters NEVER skate on the floor.
            float scale = baseWorldPerTexPx * camZoom * ppu * layer.Scale;
            tileW = texW * scale;
            tileH = texH * scale;
            centerX = camScreenCenter.X + (cam.AnchorX - cam.ArenaCenterX) * (camZoom * ppu);
            tileY = floorGroundScreenY - GroundY * tileH + layer.VerticalOffset * tileH;
        }
        else
        {
            float layerZoom = MathF.Pow(camZoom, layer.ZoomWeight);
            float scale = baseWorldPerTexPx * layerZoom * ppu * layer.Scale;

            if (layer.Opaque)
            {
                // Guarantee the opaque sky always covers 100% of clipRect height with subtle overscan.
                float minScaleY = clipRect.Size.Y / texH * 1.03f;
                if (scale < minScaleY) scale = minScaleY;
            }

            tileW = texW * scale;
            tileH = texH * scale;

            float parallaxX = (cam.AnchorX - cam.ArenaCenterX) * layer.DepthX + driftWorld;
            centerX = camScreenCenter.X + parallaxX * (layerZoom * ppu);

            float desiredHorizonY =
                camScreenCenter.Y
                + (worldHorizonY - refCamY) * (layerZoom * ppu)
                - (cam.ArenaCenterY - refCamY) * layer.DepthY * (layerZoom * ppu)
                + layer.VerticalOffset * tileH;

            if (layer.Opaque)
            {
                tileY = desiredHorizonY - HorizonY * tileH;
                float minY = clipRect.End.Y - tileH;
                float maxY = clipRect.Position.Y;
                tileY = minY <= maxY ? Math.Clamp(tileY, minY, maxY) : (minY + maxY) * 0.5f;
            }
            else
            {
                // Keep midground/skyline bases seated behind the floor horizon seam even during high jumps.
                float availableOverlap = Math.Clamp(layer.ContentBottomNormalized - HorizonY - 0.004f, 0f, MaxHorizonLiftFraction);
                float maxLiftPx = tileH * availableOverlap;
                float safeHorizonY = Math.Max(desiredHorizonY, floorHorizonScreenY - maxLiftPx);
                tileY = safeHorizonY - HorizonY * tileH;
            }
        }

        DrawHorizontalTiles(
            canvas, layer, centerX, tileY, tileW, tileH, clipRect,
            layer.Tint, layer.TileX, layer.BottomExtend, collector);
    }

    private void DrawForegroundLayer(
        CanvasItem? canvas,
        IAPunkParallaxLayer layer,
        ParallaxCameraState cam,
        Rect2 clipRect,
        float camZoom,
        float ppu,
        Vector2 camScreenCenter,
        float baseWorldPerTexPx,
        float worldHorizonY,
        float refCamY,
        List<ParallaxLayerDraw>? collector = null)
    {
        float texW = layer.Texture.GetWidth();
        float texH = layer.Texture.GetHeight();
        if (texW <= 0 || texH <= 0) return;

        // Never let foreground zoom drop below 1.06x so the outer vertical gantry pillars
        // ALWAYS frame the left/right viewport edges and never pull inward into the fighting stage.
        float zoomNormalized = Math.Clamp((camZoom - 0.55f) / 0.85f, 0f, 1.25f);
        float effectiveZoom = 1.06f + zoomNormalized * 0.10f * Math.Clamp(layer.ZoomWeight, 0.5f, 1.5f);
        float fgScaleFactor = layer.Scale > 0 ? layer.Scale : 1f;

        float coverScale = Math.Max(clipRect.Size.X / texW, clipRect.Size.Y / texH);
        float scale = coverScale * effectiveZoom * fgScaleFactor;
        float tileW = texW * scale;
        float tileH = texH * scale;

        float unitX = clipRect.Size.X / 1672f;
        float unitY = clipRect.Size.Y / 941f;
        float availMarginX = Math.Max(0f, (tileW - clipRect.Size.X) * 0.5f);
        float maxShiftX = Math.Min(availMarginX * 0.88f, 42f * unitX);

        float driftWorld = cam.ReducedMotion ? 0f : layer.AmbientDriftX * (float)cam.ClockSeconds;
        float rawDeltaX = ((cam.AnchorX - cam.ArenaCenterX) * layer.DepthX + driftWorld) * (camZoom * ppu) * 0.28f;
        float shiftX = maxShiftX > 0.5f ? maxShiftX * MathF.Tanh(rawDeltaX / Math.Max(1f, maxShiftX * 1.35f)) : 0f;
        float centerX = clipRect.GetCenter().X + shiftX;

        // Position top girder so its riveted lower truss & corner chains frame the upper edge of
        // the visible combat window (right below top HUD plates in ReferenceHudActive), while the
        // vertical gantry pillars run continuously from top to bottom of clipRect.
        float baseTopY = cam.ReferenceHudActive
            ? cam.ArenaRect.Position.Y - tileH * 0.092f
            : clipRect.Position.Y - tileH * 0.048f;

        float zoomPushY = -(effectiveZoom - 1.06f) * tileH * 0.22f;
        float maxShiftY = 18f * unitY;
        float rawDeltaY = -(cam.ArenaCenterY - refCamY) * layer.DepthY * (camZoom * ppu) * 0.18f;
        float shiftY = maxShiftY > 0.5f ? maxShiftY * MathF.Tanh(rawDeltaY / Math.Max(1f, maxShiftY * 1.35f)) : 0f;
        float tileY = baseTopY + zoomPushY + shiftY + layer.VerticalOffset * tileH;

        float x0 = centerX - tileW * 0.5f;
        Rect2 dest = new(x0, tileY, tileW, tileH);
        DrawClippedTile(canvas, layer, dest, clipRect, layer.Tint, mirrorX: false, collector);

        // If tileY starts below clipRect.Position.Y (in ReferenceHudActive so the horizontal girder
        // sits below the top HUD plates), seamlessly extend the vertical pillar columns upward to clipRect.Position.Y.
        if (tileY > clipRect.Position.Y + 0.5f)
        {
            Rect2 topCapDest = new(x0, clipRect.Position.Y, tileW, tileY - clipRect.Position.Y);
            DrawClippedVerticalBand(canvas, layer, topCapDest, clipRect, layer.Tint, 0.30f, 0.45f, collector);
        }

        // If dest.End.Y is above clipRect.End.Y, seamlessly extend the bottom pillar bases to clipRect.End.Y.
        if (dest.End.Y < clipRect.End.Y - 0.5f)
        {
            Rect2 bottomCapDest = new(x0, dest.End.Y, tileW, clipRect.End.Y - dest.End.Y);
            DrawClippedVerticalBand(canvas, layer, bottomCapDest, clipRect, layer.Tint, 0.90f, 0.99f, collector);
        }
    }

    private static void DrawClippedVerticalBand(
        CanvasItem? canvas,
        IAPunkParallaxLayer layer,
        Rect2 destRect,
        Rect2 clipRect,
        Color modulate,
        float vStart,
        float vEnd,
        List<ParallaxLayerDraw>? collector = null)
    {
        var texture = layer.Texture;
        Rect2 visible = destRect.Intersection(clipRect);
        if (visible.Size.X <= 0.01f || visible.Size.Y <= 0.01f) return;

        float texW = texture.GetWidth();
        float texH = texture.GetHeight();
        if (texW <= 0 || texH <= 0 || destRect.Size.X <= 0.01f || destRect.Size.Y <= 0.01f) return;

        float u0 = Math.Clamp((visible.Position.X - destRect.Position.X) / destRect.Size.X, 0f, 1f);
        float u1 = Math.Clamp((visible.End.X - destRect.Position.X) / destRect.Size.X, 0f, 1f);
        float t0 = Math.Clamp((visible.Position.Y - destRect.Position.Y) / destRect.Size.Y, 0f, 1f);
        float t1 = Math.Clamp((visible.End.Y - destRect.Position.Y) / destRect.Size.Y, 0f, 1f);
        if (u1 - u0 <= 0.00001f || t1 - t0 <= 0.00001f) return;

        float bandV0 = Mathf.Lerp(vStart, vEnd, t0);
        float bandV1 = Mathf.Lerp(vStart, vEnd, t1);
        Rect2 src = new(u0 * texW, bandV0 * texH, (u1 - u0) * texW, Math.Max(1f, (bandV1 - bandV0) * texH));
        collector?.Add(new ParallaxLayerDraw(texture, layer.FilePath, visible, src, false, modulate, layer.Opaque, layer.IsWorldFloorLocked, layer.Id));
        canvas?.DrawTextureRectRegion(texture, visible, src, modulate);
    }

    private static void DrawHorizontalTiles(
        CanvasItem? canvas,
        IAPunkParallaxLayer layer,
        float centerX,
        float tileY,
        float tileW,
        float tileH,
        Rect2 clipRect,
        Color tint,
        ParallaxTileMode tileMode,
        bool bottomExtend,
        List<ParallaxLayerDraw>? collector = null)
    {
        var texture = layer.Texture;
        if (tileW <= 1f || tileH <= 1f) return;

        float tile0Left = centerX - tileW * 0.5f;
        int minTile, maxTile;

        if (tileMode == ParallaxTileMode.None)
        {
            minTile = 0;
            maxTile = 0;
        }
        else if (tileMode == ParallaxTileMode.Clamp)
        {
            // Clamp single tile horizontally so it covers clipRect if wide enough.
            if (tileW >= clipRect.Size.X)
                tile0Left = Math.Clamp(tile0Left, clipRect.End.X - tileW, clipRect.Position.X);
            minTile = 0;
            maxTile = 0;
        }
        else
        {
            minTile = (int)MathF.Floor((clipRect.Position.X - tile0Left) / tileW);
            maxTile = (int)MathF.Floor((clipRect.End.X - tile0Left) / tileW);
            // Safety cap against degenerate zoom values.
            if (maxTile - minTile > 16)
            {
                int mid = (minTile + maxTile) / 2;
                minTile = mid - 8;
                maxTile = mid + 8;
            }
        }

        for (int t = minTile; t <= maxTile; t++)
        {
            float x0 = tile0Left + t * tileW;
            float x1 = tile0Left + (t + 1) * tileW;
            Rect2 dest = new(x0, tileY, x1 - x0, tileH);
            bool mirror = tileMode == ParallaxTileMode.Mirror && (t & 1) != 0;
            DrawClippedTile(canvas, layer, dest, clipRect, tint, mirror, collector);

            if (bottomExtend && dest.End.Y < clipRect.End.Y - 0.5f)
            {
                Rect2 extDest = new(x0, dest.End.Y, x1 - x0, clipRect.End.Y - dest.End.Y);
                DrawClippedBottomStrip(canvas, layer, extDest, clipRect, tint, mirror, 0.93f, collector);
            }
        }
    }

    private static void DrawClippedTile(
        CanvasItem? canvas,
        IAPunkParallaxLayer layer,
        Rect2 destRect,
        Rect2 clipRect,
        Color modulate,
        bool mirrorX,
        List<ParallaxLayerDraw>? collector = null)
    {
        var texture = layer.Texture;
        Rect2 visible = destRect.Intersection(clipRect);
        if (visible.Size.X <= 0.01f || visible.Size.Y <= 0.01f) return;

        float texW = texture.GetWidth();
        float texH = texture.GetHeight();
        if (texW <= 0 || texH <= 0 || destRect.Size.X <= 0.01f || destRect.Size.Y <= 0.01f) return;

        float u0 = Math.Clamp((visible.Position.X - destRect.Position.X) / destRect.Size.X, 0f, 1f);
        float u1 = Math.Clamp((visible.End.X - destRect.Position.X) / destRect.Size.X, 0f, 1f);
        float v0 = Math.Clamp((visible.Position.Y - destRect.Position.Y) / destRect.Size.Y, 0f, 1f);
        float v1 = Math.Clamp((visible.End.Y - destRect.Position.Y) / destRect.Size.Y, 0f, 1f);
        if (u1 - u0 <= 0.00001f || v1 - v0 <= 0.00001f) return;

        float srcY = v0 * texH;
        float srcH = (v1 - v0) * texH;

        if (!mirrorX)
        {
            Rect2 src = new(u0 * texW, srcY, (u1 - u0) * texW, srcH);
            collector?.Add(new ParallaxLayerDraw(texture, layer.FilePath, visible, src, false, modulate, layer.Opaque, layer.IsWorldFloorLocked, layer.Id));
            canvas?.DrawTextureRectRegion(texture, visible, src, modulate);
        }
        else
        {
            Rect2 src = new((1f - u1) * texW, srcY, (u1 - u0) * texW, srcH);
            collector?.Add(new ParallaxLayerDraw(texture, layer.FilePath, visible, src, true, modulate, layer.Opaque, layer.IsWorldFloorLocked, layer.Id));
            if (canvas is not null)
            {
                canvas.DrawSetTransform(new Vector2(visible.Position.X + visible.Size.X, visible.Position.Y), 0f, new Vector2(-1f, 1f));
                canvas.DrawTextureRectRegion(texture, new Rect2(Vector2.Zero, visible.Size), src, modulate);
                canvas.DrawSetTransform(Vector2.Zero);
            }
        }
    }

    private static void DrawClippedBottomStrip(
        CanvasItem? canvas,
        IAPunkParallaxLayer layer,
        Rect2 destRect,
        Rect2 clipRect,
        Color modulate,
        bool mirrorX,
        float stripStartV,
        List<ParallaxLayerDraw>? collector = null)
    {
        var texture = layer.Texture;
        Rect2 visible = destRect.Intersection(clipRect);
        if (visible.Size.X <= 0.01f || visible.Size.Y <= 0.01f) return;

        float texW = texture.GetWidth();
        float texH = texture.GetHeight();
        if (texW <= 0 || texH <= 0 || destRect.Size.X <= 0.01f) return;

        float u0 = Math.Clamp((visible.Position.X - destRect.Position.X) / destRect.Size.X, 0f, 1f);
        float u1 = Math.Clamp((visible.End.X - destRect.Position.X) / destRect.Size.X, 0f, 1f);
        if (u1 - u0 <= 0.00001f) return;

        float srcY = Math.Clamp(stripStartV, 0.5f, 0.99f) * texH;
        float srcH = Math.Max(1f, texH - srcY);

        if (!mirrorX)
        {
            Rect2 src = new(u0 * texW, srcY, (u1 - u0) * texW, srcH);
            collector?.Add(new ParallaxLayerDraw(texture, layer.FilePath, visible, src, false, modulate, layer.Opaque, layer.IsWorldFloorLocked, layer.Id));
            canvas?.DrawTextureRectRegion(texture, visible, src, modulate);
        }
        else
        {
            Rect2 src = new((1f - u1) * texW, srcY, (u1 - u0) * texW, srcH);
            collector?.Add(new ParallaxLayerDraw(texture, layer.FilePath, visible, src, true, modulate, layer.Opaque, layer.IsWorldFloorLocked, layer.Id));
            if (canvas is not null)
            {
                canvas.DrawSetTransform(new Vector2(visible.Position.X + visible.Size.X, visible.Position.Y), 0f, new Vector2(-1f, 1f));
                canvas.DrawTextureRectRegion(texture, new Rect2(Vector2.Zero, visible.Size), src, modulate);
                canvas.DrawSetTransform(Vector2.Zero);
            }
        }
    }

    private static IAPunkParallaxArena? ParseManifest(string manifestPath, string diskPath)
    {
        try
        {
            var root = JsonNode.Parse(File.ReadAllText(diskPath)) as JsonObject;
            if (root is null) return null;

            var layersNode = root["layers"] as JsonArray;
            if (layersNode is null || layersNode.Count == 0) return null;

            string manifestDir = Path.GetDirectoryName(diskPath) ?? "";
            float canvasW = ReadFloat(root, "canvas_width", 2048f);
            float canvasH = ReadFloat(root, "canvas_height", 1080f);
            float horizonY = Math.Clamp(ReadFloat(root, "horizon_y", 0.52f), 0.1f, 0.9f);
            float groundY = Math.Clamp(ReadFloat(root, "ground_y", 0.72f), horizonY + 0.02f, 0.98f);

            var all = new List<IAPunkParallaxLayer>(layersNode.Count);
            var bg = new List<IAPunkParallaxLayer>();
            var fg = new List<IAPunkParallaxLayer>();

            foreach (var entry in layersNode)
            {
                if (entry is not JsonObject obj) continue;
                bool visible = obj["visible"]?.GetValue<bool>() ?? true;
                string id = obj["id"]?.GetValue<string>() ?? $"layer_{all.Count}";
                string file = obj["file"]?.GetValue<string>() ?? "";
                if (string.IsNullOrWhiteSpace(file)) return null;

                var loadedTex = LoadLayerTexture(file, manifestDir);
                if (loadedTex is null)
                {
                    GD.PushWarning($"IAPunkParallaxArena: missing texture '{file}' for layer '{id}'; falling back to single backdrop.");
                    return null;
                }
                var (texture, contentTop, contentBottom) = loadedTex.Value;

                string passText = obj["pass"]?.GetValue<string>() ?? "background";
                var pass = passText.Equals("foreground", StringComparison.OrdinalIgnoreCase)
                    ? ParallaxPass.Foreground
                    : ParallaxPass.Background;

                float depthX = ReadFloat(obj, "depth_x", 1f);
                float depthY = ReadFloat(obj, "depth_y", depthX);
                float zoomWeight = ReadFloat(obj, "zoom_weight", Math.Clamp(depthX, 0f, 1.5f));
                bool opaque = obj["opaque"]?.GetValue<bool>() ?? false;
                float driftX = ReadFloat(obj, "ambient_drift_x", 0f);
                float verticalOffset = ReadFloat(obj, "vertical_offset", 0f);

                bool hasExplicitScale = obj["scale"] is not null;
                float scale = hasExplicitScale
                    ? Math.Clamp(ReadFloat(obj, "scale", 1f), 0.25f, 4f)
                    : (pass == ParallaxPass.Foreground ? DefaultForegroundScale : 1f);

                ParallaxTileMode tileX = ParseTileMode(obj["tile_x"]?.GetValue<string>(), ParallaxTileMode.Mirror);

                bool isFloor = pass == ParallaxPass.Background && !opaque &&
                    MathF.Abs(depthX - 1f) < 0.001f && MathF.Abs(depthY - 1f) < 0.001f;
                bool bottomExtend = obj["bottom_extend"]?.GetValue<bool>() ?? isFloor;

                Color tint = ParseTint(obj["tint"]?.GetValue<string>(), ReadFloat(obj, "opacity", ReadFloat(obj, "alpha", 1f)));

                var layer = new IAPunkParallaxLayer
                {
                    Id = id,
                    FilePath = file,
                    Texture = texture,
                    DepthX = depthX,
                    DepthY = depthY,
                    ZoomWeight = zoomWeight,
                    Pass = pass,
                    Tint = tint,
                    Opaque = opaque,
                    AmbientDriftX = driftX,
                    TileX = tileX,
                    Scale = scale,
                    VerticalOffset = verticalOffset,
                    BottomExtend = bottomExtend,
                    Visible = visible,
                    ContentTopNormalized = contentTop,
                    ContentBottomNormalized = contentBottom
                };

                all.Add(layer);
                if (pass == ParallaxPass.Foreground) fg.Add(layer);
                else bg.Add(layer);
            }

            if (bg.Count == 0) return null;

            string lightingPreset = root["lighting_preset"]?.GetValue<string>()?.Trim() ?? "";
            BattleAtmosphereParticles? battleParticles = root["particles"] is JsonObject partObj
                ? BattleAtmosphereParticles.FromJson(partObj)
                : null;

            return new IAPunkParallaxArena
            {
                Version = (int)ReadFloat(root, "version", 1f),
                ArenaId = root["arena_id"]?.GetValue<string>() ?? "iapunk_parallax",
                ManifestPath = manifestPath,
                CanvasWidth = canvasW > 0 ? canvasW : bg[0].Texture.GetWidth(),
                CanvasHeight = canvasH > 0 ? canvasH : bg[0].Texture.GetHeight(),
                HorizonY = horizonY,
                GroundY = groundY,
                LightingPresetId = lightingPreset,
                BattleParticles = battleParticles,
                Layers = all.ToArray(),
                BackgroundLayers = bg.ToArray(),
                ForegroundLayers = fg.ToArray()
            };
        }
        catch (Exception ex)
        {
            GD.PushWarning($"IAPunkParallaxArena: failed to load '{manifestPath}': {ex.Message}");
            return null;
        }
    }

    private static (Texture2D Texture, float ContentTop, float ContentBottom)? LoadLayerTexture(string path, string manifestDir)
    {
        string diskPath = path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) || Path.IsPathRooted(path)
            ? Globalize(path)
            : Path.Combine(manifestDir, path);

        if (File.Exists(diskPath))
        {
            long ticks = File.GetLastWriteTimeUtc(diskPath).Ticks;
            if (TextureCache.TryGetValue(diskPath, out var cached) && cached.Ticks == ticks)
                return (cached.Texture, cached.ContentTop, cached.ContentBottom);

            // Load via Image.LoadFromFile so newly generated PNGs without Godot .import sidecars work immediately.
            using var image = Image.LoadFromFile(diskPath);
            if (image is not null && !image.IsEmpty())
            {
                var used = image.GetUsedRect();
                float height = Math.Max(1, image.GetHeight());
                float contentTop = used.HasArea() ? used.Position.Y / height : 0f;
                float contentBottom = used.HasArea() ? used.End.Y / height : 1f;
                var texture = ImageTexture.CreateFromImage(image);
                TextureCache[diskPath] = (ticks, texture, contentTop, contentBottom);
                return (texture, contentTop, contentBottom);
            }
        }

        if (path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) && ResourceLoader.Exists(path, "Texture2D"))
        {
            var texture = ResourceLoader.Load<Texture2D>(path);
            if (texture is not null) return (texture, 0f, 1f);
        }

        return null;
    }

    private static string Globalize(string path) =>
        path.StartsWith("res://", StringComparison.OrdinalIgnoreCase) || path.StartsWith("user://", StringComparison.OrdinalIgnoreCase)
            ? ProjectSettings.GlobalizePath(path)
            : path;

    private static float ReadFloat(JsonObject obj, string key, float fallback)
    {
        if (obj[key] is not JsonValue val) return fallback;
        try { return val.GetValue<float>(); }
        catch
        {
            try { return (float)val.GetValue<double>(); }
            catch { return fallback; }
        }
    }

    private static ParallaxTileMode ParseTileMode(string? text, ParallaxTileMode fallback) =>
        text?.Trim().ToLowerInvariant() switch
        {
            "mirror" => ParallaxTileMode.Mirror,
            "repeat" or "wrap" => ParallaxTileMode.Repeat,
            "clamp" => ParallaxTileMode.Clamp,
            "none" => ParallaxTileMode.None,
            _ => fallback
        };

    private static Color ParseTint(string? html, float opacity)
    {
        Color color = Colors.White;
        if (!string.IsNullOrWhiteSpace(html))
        {
            try { color = Color.FromHtml(html); }
            catch { color = Colors.White; }
        }
        color.A *= Math.Clamp(opacity, 0f, 1f);
        return color;
    }
}
