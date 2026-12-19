using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Godot;

/// <summary>Draws the foot-aligned Idle/Dash reference mannequin and transparent horizontal guides with separate global profiles for Idle and Dash.</summary>
public static class MannequinReferenceRenderer
{
    public sealed record ProfileConfig(
        float Scale,
        float OffsetX,
        float OffsetY,
        float Opacity,
        bool ShowHorizontalGuides,
        float GuideOpacity);

    public sealed record FullSnapshot(ProfileConfig Idle, ProfileConfig Dash);

    private const float DefaultScale = 1.0f;
    private const float DefaultOffsetX = 0f;
    private const float DefaultOffsetY = 0f;
    private const float DefaultOpacity = 0.34f;
    private const bool DefaultShowGuides = true;
    private const float DefaultGuideOpacity = 0.26f;

    private static ProfileConfig DefaultProfile() =>
        new(DefaultScale, DefaultOffsetX, DefaultOffsetY, DefaultOpacity, DefaultShowGuides, DefaultGuideOpacity);

    private static (Texture2D Tex, Rect2I Used)? idleCache;
    private static (Texture2D Tex, Rect2I Used)? dashCache;
    private static bool configLoaded;
    private static string? configPathOverride;
    private static ProfileConfig idleConfig = DefaultProfile();
    private static ProfileConfig dashConfig = DefaultProfile();
    private static (long CheckedTick, float HorizonFracFromTop, float WorldGroundY) cachedArenaFloor;

    public static event Action? ConfigChanged;

    /// <summary>
    /// Computes the exact normalized position from TOP (0) to FEET (1) where the arena floor
    /// begins (horizon deck seam) in DuelView and CombatDirector/CombatManager.
    /// </summary>
    public static (float HorizonFracFromTop, float WorldGroundY) GetBattleArenaFloorMetrics()
    {
        long now = System.Diagnostics.Stopwatch.GetTimestamp();
        if (cachedArenaFloor.CheckedTick > 0 && now - cachedArenaFloor.CheckedTick < System.Diagnostics.Stopwatch.Frequency)
            return (cachedArenaFloor.HorizonFracFromTop, cachedArenaFloor.WorldGroundY);

        float worldGroundY = 556f;
        float actorScale = 0.78f;
        string bgPath = IAPunkArt.ParallaxArena;
        try
        {
            string gameRoot = ProjectSettings.GlobalizePath("res://");
            string encPath = CombatCinemaStore.EncounterPath(gameRoot);
            if (File.Exists(encPath))
            {
                var profile = CombatCinemaStore.Load(encPath);
                worldGroundY = profile.MeetingY;
                actorScale = profile.Actors?.FirstOrDefault(a => a.Team == "Ally")?.Scale ?? profile.Ally.Scale;
                bgPath = profile.Background;
            }
        }
        catch { }

        float horizonY = 0.52f;
        float groundY = 0.72f;
        try
        {
            if (IAPunkParallaxArena.TryResolve(bgPath) is { } arena)
            {
                horizonY = arena.HorizonY;
                groundY = arena.GroundY;
            }
        }
        catch { }

        const float referenceStageWorldHeight = 1440f * 941f / 1672f;
        float horizonAboveFeet = Math.Max(0f, (groundY - horizonY) * referenceStageWorldHeight);
        float actorWorldHeight = 300f * Math.Clamp(actorScale, 0.25f, 3f);
        float fracFromTop = Math.Clamp(1f - horizonAboveFeet / Math.Max(1f, actorWorldHeight), 0.05f, 0.95f);

        cachedArenaFloor = (now, fracFromTop, worldGroundY);
        return (fracFromTop, worldGroundY);
    }

    public static string NormalizeProfile(string? role) =>
        string.Equals(role, "dash", StringComparison.OrdinalIgnoreCase) ? "dash" : "idle";

    public static ProfileConfig GetConfig(string? role = "idle")
    {
        EnsureLoaded();
        return NormalizeProfile(role) == "dash" ? dashConfig : idleConfig;
    }

    public static FullSnapshot SnapshotAll()
    {
        EnsureLoaded();
        return new FullSnapshot(idleConfig, dashConfig);
    }

    public static void RestoreAll(FullSnapshot snapshot, bool persist = true)
    {
        EnsureLoaded();
        idleConfig = ClampProfile(snapshot.Idle);
        dashConfig = ClampProfile(snapshot.Dash);
        if (persist) SaveConfig();
        ConfigChanged?.Invoke();
    }

    public static void UpdateConfig(
        string? role,
        float? scale = null,
        float? offsetX = null,
        float? offsetY = null,
        float? opacity = null,
        bool? showGuides = null,
        float? guideOpacityValue = null,
        bool persist = true)
    {
        EnsureLoaded();
        string profile = NormalizeProfile(role);
        ProfileConfig current = profile == "dash" ? dashConfig : idleConfig;
        ProfileConfig next = ClampProfile(new ProfileConfig(
            scale ?? current.Scale,
            offsetX ?? current.OffsetX,
            offsetY ?? current.OffsetY,
            opacity ?? current.Opacity,
            showGuides ?? current.ShowHorizontalGuides,
            guideOpacityValue ?? current.GuideOpacity));

        if (profile == "dash") dashConfig = next;
        else idleConfig = next;

        if (persist) SaveConfig();
        ConfigChanged?.Invoke();
    }

    public static void ResetConfig(string? role = null, bool persist = true)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(role))
        {
            idleConfig = DefaultProfile();
            dashConfig = DefaultProfile();
        }
        else if (NormalizeProfile(role) == "dash")
        {
            dashConfig = DefaultProfile();
        }
        else
        {
            idleConfig = DefaultProfile();
        }
        if (persist) SaveConfig();
        ConfigChanged?.Invoke();
    }

    private static ProfileConfig ClampProfile(ProfileConfig p) => new(
        Math.Clamp(p.Scale, 0.25f, 3.00f),
        Math.Clamp(p.OffsetX, -300f, 300f),
        Math.Clamp(p.OffsetY, -300f, 300f),
        Math.Clamp(p.Opacity, 0.05f, 0.90f),
        p.ShowHorizontalGuides,
        Math.Clamp(p.GuideOpacity, 0.05f, 0.80f));

    public static void SetConfigPathOverride(string? path)
    {
        configPathOverride = string.IsNullOrWhiteSpace(path) ? null : path;
        configLoaded = false;
        idleConfig = DefaultProfile();
        dashConfig = DefaultProfile();
        ConfigChanged?.Invoke();
    }

    public static string ActiveConfigPath() =>
        !string.IsNullOrWhiteSpace(configPathOverride)
            ? configPathOverride
            : ProjectSettings.GlobalizePath("res://Resources/Data/mannequin-config.json");

    private static string ConfigPath() => ActiveConfigPath();

    private static ProfileConfig ParseProfile(JsonObject? obj)
    {
        if (obj is null) return DefaultProfile();
        static float Num(JsonNode? n, float fallback) =>
            n is not null && float.TryParse(n.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) && float.IsFinite(v) ? v : fallback;
        return ClampProfile(new ProfileConfig(
            Num(obj["scale"], DefaultScale),
            Num(obj["offset_x"], DefaultOffsetX),
            Num(obj["offset_y"], DefaultOffsetY),
            Num(obj["opacity"], DefaultOpacity),
            obj["show_horizontal_guides"]?.GetValue<bool>() ?? DefaultShowGuides,
            Num(obj["guide_opacity"], DefaultGuideOpacity)));
    }

    private static JsonObject SerializeProfile(ProfileConfig p) => new()
    {
        ["scale"] = Math.Round(p.Scale, 3),
        ["offset_x"] = Math.Round(p.OffsetX, 1),
        ["offset_y"] = Math.Round(p.OffsetY, 1),
        ["opacity"] = Math.Round(p.Opacity, 2),
        ["show_horizontal_guides"] = p.ShowHorizontalGuides,
        ["guide_opacity"] = Math.Round(p.GuideOpacity, 2)
    };

    private static void EnsureLoaded()
    {
        if (configLoaded) return;
        configLoaded = true;
        try
        {
            string path = ConfigPath();
            if (!File.Exists(path)) return;
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject obj) return;
            if (obj["idle"] is JsonObject || obj["dash"] is JsonObject)
            {
                idleConfig = ParseProfile(obj["idle"] as JsonObject);
                dashConfig = ParseProfile(obj["dash"] as JsonObject);
            }
            else
            {
                idleConfig = ParseProfile(obj);
                dashConfig = DefaultProfile();
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning("Falha ao ler mannequin-config.json: " + ex.Message);
        }
    }

    private static void SaveConfig()
    {
        try
        {
            string path = ConfigPath();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var json = new JsonObject
            {
                ["idle"] = SerializeProfile(idleConfig),
                ["dash"] = SerializeProfile(dashConfig)
            };
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temp, path, true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
        catch (Exception ex)
        {
            GD.PushWarning("Falha ao salvar mannequin-config.json: " + ex.Message);
        }
    }

    private static (Texture2D Tex, Rect2I Used)? Load(string role)
    {
        bool isDash = NormalizeProfile(role) == "dash";
        if (isDash && dashCache is not null) return dashCache;
        if (!isDash && idleCache is not null) return idleCache;

        string resPath = isDash ? "res://Art/PoseRig/mannequin_dash.png" : "res://Art/PoseRig/mannequin_idle.png";
        string full = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(full)) return null;

        using var img = Image.LoadFromFile(full);
        if (img is null || img.IsEmpty()) return null;

        var used = img.GetUsedRect();
        if (!used.HasArea()) used = new Rect2I(Vector2I.Zero, img.GetSize());
        var tex = ImageTexture.CreateFromImage(img);
        var entry = (tex, used);
        if (isDash) dashCache = entry;
        else idleCache = entry;
        return entry;
    }

    public static void DrawBehind(
        CanvasItem canvas,
        Rect2 area,
        string role,
        float opacity = 0.34f,
        float bottomMargin = 12f,
        float? matchHeight = null,
        float? groundY = null,
        float? centerX = null,
        bool drawGroundLine = true)
    {
        var cfg = GetConfig(role);
        if (area.Size.X < 6f || area.Size.Y < 6f) return;
        float gy = groundY ?? (area.Position.Y + area.Size.Y - bottomMargin);
        float cx = centerX ?? (area.Position.X + area.Size.X * 0.5f);

        if (Load(role) is not { } mannequin)
        {
            if (drawGroundLine)
            {
                float pad = Math.Min(18f, area.Size.X * 0.12f);
                canvas.DrawLine(
                    new Vector2(area.Position.X + pad, gy),
                    new Vector2(area.End.X - pad, gy),
                    new Color(0.82f, 0.72f, 0.53f, Math.Clamp(opacity * 0.9f, 0.12f, 0.45f)),
                    Math.Max(1f, area.Size.Y > 140 ? 1.5f : 1f));
            }
            return;
        }

        float usedW = Math.Max(1f, mannequin.Used.Size.X);
        float usedH = Math.Max(1f, mannequin.Used.Size.Y);

        float baseScale;
        if (matchHeight is > 4f)
        {
            baseScale = matchHeight.Value / usedH;
            float maxW = Math.Max(12f, area.Size.X - 8f);
            if (usedW * baseScale > maxW && area.Size.X < 180f)
                baseScale = maxW / usedW;
        }
        else
        {
            float availW = Math.Max(8f, area.Size.X - 8f);
            float availH = Math.Max(8f, area.Size.Y - bottomMargin - 6f);
            baseScale = Math.Min(availW / usedW, availH / usedH);
        }

        float baseH = usedH * baseScale;
        float unitPx = baseH / 300f;
        float finalScale = baseScale * cfg.Scale;
        float w = usedW * finalScale;
        float h = usedH * finalScale;
        float gx = cx + cfg.OffsetX * unitPx;
        float gyFinal = gy + cfg.OffsetY * unitPx;

        var dest = new Rect2(gx - w * 0.5f, gyFinal - h, w, h);
        var src = new Rect2(mannequin.Used.Position, mannequin.Used.Size);
        float effectiveOpacity = Math.Clamp(opacity * (cfg.Opacity / DefaultOpacity), 0.04f, 0.92f);

        canvas.DrawTextureRectRegion(mannequin.Tex, dest, src, new Color(1f, 1f, 1f, effectiveOpacity));

        var (horizonFracFromTop, worldGroundY) = GetBattleArenaFloorMetrics();
        float groundLineY = dest.Position.Y + dest.Size.Y;
        float horizonLineY = dest.Position.Y + dest.Size.Y * horizonFracFromTop;
        bool large = area.Size.Y >= 140f;
        float x0 = area.Position.X + 4f;
        float x1 = area.End.X - 4f;
        float gAlpha = Math.Clamp(cfg.GuideOpacity * (large ? 1f : 0.65f), 0.08f, 0.85f);

        void DrawDashedHorizontal(float y, Color col, float width)
        {
            for (float x = x0; x < x1; x += 14f)
            {
                float xEnd = Math.Min(x1, x + 8f);
                canvas.DrawLine(new Vector2(x, y), new Vector2(xEnd, y), col, width);
            }
        }

        if (cfg.ShowHorizontalGuides)
        {
            var guideFractions = large
                ? new[] { (0.00f, "TOPO", false), (0.25f, "", false), (0.50f, "50%", false), (0.75f, "", false) }
                : new[] { (0.00f, "", false), (0.50f, "", false) };

            foreach (var (frac, tag, _) in guideFractions)
            {
                float y = dest.Position.Y + dest.Size.Y * frac;
                if (y < area.Position.Y + 2f || y > area.End.Y - 2f) continue;
                var lineColor = new Color(0.55f, 0.86f, 0.92f, gAlpha);
                canvas.DrawLine(new Vector2(x0, y), new Vector2(x1, y), lineColor, 1f);
                if (large && area.Size.X >= 220f && tag.Length > 0)
                {
                    float labelY = Math.Min(area.End.Y - 3f, y + 11f);
                    canvas.DrawString(
                        ThemeDB.FallbackFont,
                        new Vector2(x0 + 4f, labelY),
                        tag,
                        HorizontalAlignment.Left,
                        -1,
                        10,
                        new Color(lineColor.R, lineColor.G, lineColor.B, Math.Clamp(gAlpha * 1.7f, 0.22f, 0.85f)));
                }
            }
        }

        if (cfg.ShowHorizontalGuides || drawGroundLine)
        {
            // Arena floor start line (horizon where the combat deck begins behind the fighter)
            if (horizonLineY >= area.Position.Y + 2f && horizonLineY <= area.End.Y - 2f)
            {
                var horizonColor = new Color(0.45f, 0.90f, 0.76f, Math.Clamp(gAlpha * 1.35f, 0.18f, 0.78f));
                DrawDashedHorizontal(horizonLineY, horizonColor, large ? 1.5f : 1f);
                if (large && area.Size.X >= 220f)
                {
                    canvas.DrawString(
                        ThemeDB.FallbackFont,
                        new Vector2(x0 + 4f, Math.Max(area.Position.Y + 12f, horizonLineY - 3f)),
                        "INÍCIO DO CHÃO · BATALHA",
                        HorizontalAlignment.Left,
                        -1,
                        10,
                        new Color(horizonColor.R, horizonColor.G, horizonColor.B, Math.Clamp(gAlpha * 1.85f, 0.28f, 0.90f)));
                }
            }

            // Foot contact ground baseline matching battle/CombatManager WorldGroundY (556)
            if (groundLineY >= area.Position.Y - 6f && groundLineY <= area.End.Y + 14f)
            {
                float clampedGroundY = Math.Clamp(groundLineY, area.Position.Y + 2f, area.End.Y - 2f);
                var groundColor = new Color(0.92f, 0.78f, 0.46f, Math.Clamp(gAlpha * 1.65f, 0.25f, 0.88f));
                canvas.DrawLine(new Vector2(x0, clampedGroundY), new Vector2(x1, clampedGroundY), groundColor, large ? 2f : 1.5f);
                if (large && area.Size.X >= 220f)
                {
                    canvas.DrawString(
                        ThemeDB.FallbackFont,
                        new Vector2(x0 + 4f, clampedGroundY - 4f),
                        $"CHÃO · PÉS ({worldGroundY:0})",
                        HorizontalAlignment.Left,
                        -1,
                        10,
                        new Color(groundColor.R, groundColor.G, groundColor.B, Math.Clamp(gAlpha * 1.9f, 0.32f, 0.92f)));
                }
            }
        }
    }
}

/// <summary>Non-intrusive backdrop control that paints the reference mannequin behind any sprite area.</summary>
public partial class MannequinBackdropControl : Control
{
    public string Role { get; set; } = "idle";
    public float Opacity { get; set; } = 0.28f;
    public float BottomMargin { get; set; } = 8f;
    public bool DrawGroundLine { get; set; } = true;

    public override void _EnterTree()
    {
        MannequinReferenceRenderer.ConfigChanged += QueueRedraw;
    }

    public override void _ExitTree()
    {
        MannequinReferenceRenderer.ConfigChanged -= QueueRedraw;
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;
        TextureFilter = TextureFilterEnum.Nearest;
        Resized += QueueRedraw;
    }

    public override void _Draw()
    {
        MannequinReferenceRenderer.DrawBehind(
            this,
            new Rect2(Vector2.Zero, Size),
            Role,
            Opacity,
            BottomMargin,
            drawGroundLine: DrawGroundLine);
    }
}
