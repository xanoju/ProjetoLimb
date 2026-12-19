using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Threadbound.Presentation;

public readonly record struct IntRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
    public int Area => Width * Height;
}

public readonly record struct NineSliceMargins(int Left, int Top, int Right, int Bottom);

public sealed class ArtFilterSettings
{
    public float InkOutline { get; set; } = 0f;
    public float InkThickness { get; set; } = 0.4f;
    public float Weathering { get; set; } = 0f;
    public float Saturation { get; set; } = 1.0f;
    public float Contrast { get; set; } = 1.0f;
    public float Warmth { get; set; } = 0f;
    public string TintHex { get; set; } = "#FFFFFF";
    public float TintStrength { get; set; } = 0f;
    public float Posterize { get; set; } = 0f;
    public float Halftone { get; set; } = 0f;
    public int Seed { get; set; } = 1337;

    public ArtFilterSettings Clone() => new()
    {
        InkOutline = InkOutline,
        InkThickness = InkThickness,
        Weathering = Weathering,
        Saturation = Saturation,
        Contrast = Contrast,
        Warmth = Warmth,
        TintHex = TintHex,
        TintStrength = TintStrength,
        Posterize = Posterize,
        Halftone = Halftone,
        Seed = Seed
    };

    public void Clamp()
    {
        InkOutline = Math.Clamp(InkOutline, 0f, 1f);
        InkThickness = Math.Clamp(InkThickness, 0f, 1f);
        Weathering = Math.Clamp(Weathering, 0f, 1f);
        Saturation = Math.Clamp(Saturation, 0f, 2f);
        Contrast = Math.Clamp(Contrast, 0.5f, 1.8f);
        Warmth = Math.Clamp(Warmth, -1f, 1f);
        TintStrength = Math.Clamp(TintStrength, 0f, 1f);
        Posterize = Math.Clamp(Posterize, 0f, 1f);
        Halftone = Math.Clamp(Halftone, 0f, 1f);
        Seed = Math.Clamp(Seed, 0, 9999);
        if (string.IsNullOrWhiteSpace(TintHex) || !TintHex.StartsWith('#') || (TintHex.Length != 7 && TintHex.Length != 9))
            TintHex = "#FFFFFF";
    }

    public bool IsNeutral() =>
        InkOutline <= 0.005f &&
        Weathering <= 0.005f &&
        MathF.Abs(Saturation - 1.0f) <= 0.005f &&
        MathF.Abs(Contrast - 1.0f) <= 0.005f &&
        MathF.Abs(Warmth) <= 0.005f &&
        TintStrength <= 0.005f &&
        Posterize <= 0.005f &&
        Halftone <= 0.005f;
}

public sealed class ArtGuardrail
{
    public string Label { get; set; } = "";
    public float[] InkOutline { get; set; } = [0f, 1f];
    public float[] InkThickness { get; set; } = [0f, 1f];
    public float[] Weathering { get; set; } = [0f, 1f];
    public float[] Saturation { get; set; } = [0f, 2f];
    public float[] Contrast { get; set; } = [0.5f, 1.8f];
    public float[] Warmth { get; set; } = [-1f, 1f];
    public float[] Posterize { get; set; } = [0f, 1f];
    public float[] Halftone { get; set; } = [0f, 1f];
    public float[] TintStrength { get; set; } = [0f, 1f];
}

public sealed class ArtStylePreset
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "hud_frame";
    public string Description { get; set; } = "";
    public ArtFilterSettings Filter { get; set; } = new();
}

public readonly record struct ArtComplianceReport(bool IsConsistent, string CategoryLabel, string[] Warnings);

public sealed class ArtDirectionCatalog
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public int Version { get; set; } = 1;
    public string StyleName { get; set; } = "IAPunk Industrial Ink-Comic";
    public Dictionary<string, string> Palette { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, ArtGuardrail> Guardrails { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ArtStylePreset> Presets { get; set; } = [];

    public static ArtDirectionCatalog Load(string path) =>
        Parse(File.ReadAllText(path));

    public static ArtDirectionCatalog Parse(string json)
    {
        var catalog = JsonSerializer.Deserialize<ArtDirectionCatalog>(json, JsonOptions)
            ?? throw new InvalidDataException("Catálogo de direção de arte inválido.");
        catalog.Validate();
        return catalog;
    }

    public void Validate()
    {
        if (Version < 1) throw new InvalidDataException("Versão do catálogo inválida.");
        if (Presets.Count == 0) throw new InvalidDataException("Catálogo sem presets de estilo.");
        foreach (var preset in Presets)
        {
            if (string.IsNullOrWhiteSpace(preset.Id)) throw new InvalidDataException("Preset sem ID.");
            if (!Guardrails.ContainsKey(preset.Category))
                throw new InvalidDataException($"Categoria '{preset.Category}' do preset '{preset.Id}' não possui guardrail.");
            preset.Filter.Clamp();
        }
        foreach (var (key, g) in Guardrails)
        {
            static void RangeOk(string name, string cat, float[] arr)
            {
                if (arr is null || arr.Length != 2 || arr[0] > arr[1])
                    throw new InvalidDataException($"Guardrail inválido '{name}' na categoria '{cat}'.");
            }
            RangeOk(nameof(g.InkOutline), key, g.InkOutline);
            RangeOk(nameof(g.InkThickness), key, g.InkThickness);
            RangeOk(nameof(g.Weathering), key, g.Weathering);
            RangeOk(nameof(g.Saturation), key, g.Saturation);
            RangeOk(nameof(g.Contrast), key, g.Contrast);
            RangeOk(nameof(g.Warmth), key, g.Warmth);
            RangeOk(nameof(g.Posterize), key, g.Posterize);
            RangeOk(nameof(g.Halftone), key, g.Halftone);
            RangeOk(nameof(g.TintStrength), key, g.TintStrength);
        }
    }

    public ArtStylePreset? FindPreset(string id) =>
        Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));

    public ArtComplianceReport EvaluateCompliance(ArtFilterSettings settings, string category)
    {
        if (!Guardrails.TryGetValue(category, out var rule))
            return new ArtComplianceReport(true, category, []);

        var warnings = new List<string>();
        void Check(string label, float value, float[] range, string unit = "%", float scale = 100f)
        {
            if (value < range[0] - 0.001f)
                warnings.Add($"{label} abaixo do recomendado ({MathF.Round(value * scale)}{unit} < mín {MathF.Round(range[0] * scale)}{unit})");
            else if (value > range[1] + 0.001f)
                warnings.Add($"{label} acima do recomendado ({MathF.Round(value * scale)}{unit} > máx {MathF.Round(range[1] * scale)}{unit})");
        }

        Check("Contorno Ink", settings.InkOutline, rule.InkOutline);
        Check("Espessura Linha", settings.InkThickness, rule.InkThickness);
        Check("Envelhecimento", settings.Weathering, rule.Weathering);
        Check("Saturação", settings.Saturation, rule.Saturation);
        Check("Contraste", settings.Contrast, rule.Contrast);
        Check("Temperatura", settings.Warmth, rule.Warmth);
        Check("Posterização", settings.Posterize, rule.Posterize);
        Check("Meio-tom", settings.Halftone, rule.Halftone);
        Check("Força Tint", settings.TintStrength, rule.TintStrength);

        return new ArtComplianceReport(warnings.Count == 0, string.IsNullOrWhiteSpace(rule.Label) ? category : rule.Label, warnings.ToArray());
    }
}

public sealed class KitPieceEntry
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Category { get; set; } = "hud_border";
    public string File { get; set; } = "";
    public string SourceImage { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    public string CutMethod { get; set; } = "rect";
    public string CreatedUtc { get; set; } = "";
}

public sealed class KitLibraryManifest
{
    public int Version { get; set; } = 1;
    public List<KitPieceEntry> Pieces { get; set; } = [];

    public static KitLibraryManifest Load(string libraryDir)
    {
        string path = Path.Combine(libraryDir, "library.json");
        if (!File.Exists(path)) return new KitLibraryManifest();
        return JsonSerializer.Deserialize<KitLibraryManifest>(File.ReadAllText(path), ArtDirectionCatalog.JsonOptions)
            ?? new KitLibraryManifest();
    }

    public void SaveAtomic(string libraryDir)
    {
        Directory.CreateDirectory(libraryDir);
        string path = Path.Combine(libraryDir, "library.json");
        string tmp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, ArtDirectionCatalog.JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    public void Upsert(KitPieceEntry entry)
    {
        int idx = Pieces.FindIndex(p => string.Equals(p.Id, entry.Id, StringComparison.OrdinalIgnoreCase));
        if (idx >= 0) Pieces[idx] = entry;
        else Pieces.Add(entry);
    }

    public bool Remove(string id) =>
        Pieces.RemoveAll(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) > 0;
}

/// <summary>
/// Deterministic connected-component splitter for transparent sprite sheets (placas.png, icons, cards).
/// </summary>
public static class AlphaIslandDetector
{
    public static List<IntRect> FindIslands(
        byte[] rgba,
        int width,
        int height,
        byte alphaThreshold = 16,
        int minArea = 64,
        int padding = 2)
    {
        if (width <= 0 || height <= 0 || rgba.Length < width * height * 4)
            return [];

        int count = width * height;
        var visited = new bool[count];
        var queue = new int[count];
        var rects = new List<IntRect>();

        for (int startY = 0; startY < height; startY++)
        {
            for (int startX = 0; startX < width; startX++)
            {
                int startIdx = startY * width + startX;
                if (visited[startIdx] || rgba[startIdx * 4 + 3] < alphaThreshold)
                    continue;

                visited[startIdx] = true;
                int head = 0, tail = 0;
                queue[tail++] = startIdx;

                int minX = startX, maxX = startX;
                int minY = startY, maxY = startY;
                int pixelCount = 0;

                while (head < tail)
                {
                    int idx = queue[head++];
                    int x = idx % width;
                    int y = idx / width;
                    pixelCount++;

                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;

                    // 4-connected flood fill keeps islands crisp and predictable.
                    if (x > 0)
                    {
                        int n = idx - 1;
                        if (!visited[n] && rgba[n * 4 + 3] >= alphaThreshold)
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                    if (x + 1 < width)
                    {
                        int n = idx + 1;
                        if (!visited[n] && rgba[n * 4 + 3] >= alphaThreshold)
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                    if (y > 0)
                    {
                        int n = idx - width;
                        if (!visited[n] && rgba[n * 4 + 3] >= alphaThreshold)
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                    if (y + 1 < height)
                    {
                        int n = idx + width;
                        if (!visited[n] && rgba[n * 4 + 3] >= alphaThreshold)
                        {
                            visited[n] = true;
                            queue[tail++] = n;
                        }
                    }
                }

                if (pixelCount < minArea) continue;

                int rx = Math.Max(0, minX - padding);
                int ry = Math.Max(0, minY - padding);
                int rr = Math.Min(width, maxX + 1 + padding);
                int rb = Math.Min(height, maxY + 1 + padding);
                rects.Add(new IntRect(rx, ry, rr - rx, rb - ry));
            }
        }

        rects.Sort((a, b) =>
        {
            int cy = a.Y.CompareTo(b.Y);
            return cy != 0 ? cy : a.X.CompareTo(b.X);
        });
        return rects;
    }
}

public sealed class HudLayerItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Camada";
    public string Kind { get; set; } = "piece"; // "piece" | "svg" | "gradient_shape" | "pixel_grid"
    public bool Visible { get; set; } = true;

    // Transform on HUD canvas (pixel top-left + scale)
    public float X { get; set; } = 40f;
    public float Y { get; set; } = 40f;
    public float ScaleX { get; set; } = 1f;
    public float ScaleY { get; set; } = 1f;
    public float RotationDeg { get; set; } = 0f;
    public bool FlipH { get; set; } = false;
    public bool FlipV { get; set; } = false;
    public float Opacity { get; set; } = 1f;

    // Kind == "piece"
    public string KitPieceId { get; set; } = "";

    // Kind == "svg"
    public string SvgContent { get; set; } = DefaultSvgReticle;
    public float SvgScale { get; set; } = 2f;

    // Kind == "gradient_shape"
    public string ShapeKind { get; set; } = "chamfer_panel"; // "chamfer_panel" | "rect" | "hazard_bar" | "radial_glow"
    public int ShapeWidth { get; set; } = 480;
    public int ShapeHeight { get; set; } = 120;
    public string ColorA { get; set; } = "#252B32";
    public string ColorB { get; set; } = "#16191F";
    public string BorderColor { get; set; } = "#111318";
    public int BorderWidth { get; set; } = 4;
    public int Chamfer { get; set; } = 16;

    // Kind == "pixel_grid"
    public int PixelSize { get; set; } = 6;
    public Dictionary<string, string> PixelPalette { get; set; } = new()
    {
        ["K"] = "#111318",
        ["B"] = "#EAE0C8",
        ["Y"] = "#F2B63D",
        ["C"] = "#D96144"
    };
    public string[] PixelRows { get; set; } =
    [
        "..KKKK..",
        ".KBBBBK.",
        "KBBYYBBK",
        "KBYCCYBK",
        "KBYCCYBK",
        "KBBYYBBK",
        ".KBBBBK.",
        "..KKKK.."
    ];

    public ArtFilterSettings Filter { get; set; } = new();

    [JsonIgnore]
    public static string DefaultSvgReticle =>
        """
        <svg xmlns="http://www.w3.org/2000/svg" width="128" height="128" viewBox="0 0 128 128">
          <polygon points="16,4 112,4 124,16 124,112 112,124 16,124 4,112 4,16" fill="#252B32" stroke="#111318" stroke-width="6"/>
          <polygon points="22,14 106,14 114,22 114,106 106,114 22,114 14,106 14,22" fill="none" stroke="#F2B63D" stroke-width="3"/>
          <circle cx="64" cy="64" r="22" fill="#EAE0C8" stroke="#111318" stroke-width="5"/>
          <path d="M64 30 L72 56 L98 64 L72 72 L64 98 L56 72 L30 64 L56 56 Z" fill="#D96144" stroke="#111318" stroke-width="3"/>
        </svg>
        """;

    [JsonIgnore]
    public static string DefaultSvgHazardPlate =>
        """
        <svg xmlns="http://www.w3.org/2000/svg" width="320" height="80" viewBox="0 0 320 80">
          <polygon points="16,4 304,4 316,16 316,64 304,76 16,76 4,64 4,16" fill="#252B32" stroke="#111318" stroke-width="5"/>
          <polygon points="22,12 68,12 52,68 16,68 12,64 12,20" fill="#F2B63D"/>
          <polygon points="262,12 298,12 308,22 308,64 304,68 246,68" fill="#D96144"/>
          <circle cx="24" cy="24" r="4" fill="#111318"/>
          <circle cx="296" cy="24" r="4" fill="#111318"/>
          <circle cx="24" cy="56" r="4" fill="#111318"/>
          <circle cx="296" cy="56" r="4" fill="#111318"/>
        </svg>
        """;
}

public sealed class HudCompositionDocument
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "hud_custom";
    public int Width { get; set; } = 1200;
    public int Height { get; set; } = 260;
    public string ArtCategory { get; set; } = "hud_frame";
    public NineSliceMargins NineSlice { get; set; } = new(36, 28, 36, 28);
    public ArtFilterSettings GlobalFilter { get; set; } = new();
    public List<HudLayerItem> Layers { get; set; } = [];

    public string ToJson() => JsonSerializer.Serialize(this, ArtDirectionCatalog.JsonOptions);

    public static HudCompositionDocument FromJson(string json) =>
        JsonSerializer.Deserialize<HudCompositionDocument>(json, ArtDirectionCatalog.JsonOptions)
        ?? throw new InvalidDataException("Projeto HUD inválido.");
}

public sealed class MapAtmosphereSettings
{
    public bool EnableSkyGradient { get; set; } = false;
    public string SkyTopHex { get; set; } = "#16191F";
    public string SkyBottomHex { get; set; } = "#39404A";
    public string HorizonGlowHex { get; set; } = "#D96144";
    public float HorizonGlowStrength { get; set; } = 0.25f;

    public bool LightHaloEnabled { get; set; } = false;
    public float LightXNormalized { get; set; } = 0.72f;
    public float LightYNormalized { get; set; } = 0.28f;
    public float LightRadiusPx { get; set; } = 260f;
    public string LightColorHex { get; set; } = "#F2B63D";
    public float LightIntensity { get; set; } = 0.55f;

    public float FogDensity { get; set; } = 0f;
    public float FogHeightNormalized { get; set; } = 0.35f;
    public string FogColorHex { get; set; } = "#535D68";

    public int ParticleCount { get; set; } = 0;
    public float ParticleSizePx { get; set; } = 4f;
    public string ParticleColorHex { get; set; } = "#F2B63D";
    public int ParticleSeed { get; set; } = 101;
}

public sealed class MapPlacedPiece
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Peça";
    public string KitPieceId { get; set; } = "";
    public float X { get; set; } = 640f;
    public float Y { get; set; } = 320f;
    public float ScaleX { get; set; } = 1f;
    public float ScaleY { get; set; } = 1f;
    public float RotationDeg { get; set; } = 0f;
    public bool FlipH { get; set; } = false;
    public float Opacity { get; set; } = 1f;
    public ArtFilterSettings Filter { get; set; } = new();
}

public sealed class MapParallaxLayerDoc
{
    public string Id { get; set; } = "mid_structures";
    public string Label { get; set; } = "Plano Médio";
    public string OutputFile { get; set; } = "layer_2_mid_structures.png";
    public float DepthX { get; set; } = 0.55f;
    public float DepthY { get; set; } = 0.30f;
    public float ZoomWeight { get; set; } = 0.68f;
    public string Pass { get; set; } = "background"; // "background" | "foreground"
    public string TintHex { get; set; } = "#FFFFFF";
    public bool Opaque { get; set; } = false;
    public float AmbientDriftX { get; set; } = 0f;
    public string TileX { get; set; } = "mirror"; // "mirror" | "repeat" | "clamp" | "none"
    public bool Visible { get; set; } = true;
    public string ArtCategory { get; set; } = "map_midground";
    public ArtFilterSettings LayerFilter { get; set; } = new();
    public MapAtmosphereSettings Atmosphere { get; set; } = new();
    public List<MapPlacedPiece> Items { get; set; } = [];
}

public sealed class MapCompositionDocument
{
    public int Version { get; set; } = 1;
    public string ArenaId { get; set; } = "arena_custom";
    public int CanvasWidth { get; set; } = 2048;
    public int CanvasHeight { get; set; } = 1080;
    public float HorizonY { get; set; } = 0.52f;
    public float GroundY { get; set; } = 0.72f;
    public string LightingPresetId { get; set; } = "";
    public BattleAtmosphereParticles? BattleParticles { get; set; }
    public List<MapParallaxLayerDoc> Layers { get; set; } = DefaultLayers();

    public static List<MapParallaxLayerDoc> DefaultLayers() =>
    [
        new()
        {
            Id = "sky",
            Label = "0 · Céu / Atmosfera",
            OutputFile = "layer_0_sky.png",
            DepthX = 0.08f, DepthY = 0.04f, ZoomWeight = 0.15f,
            Pass = "background", Opaque = true, AmbientDriftX = 4f, TileX = "mirror",
            ArtCategory = "map_far_bg",
            Atmosphere = new MapAtmosphereSettings
            {
                EnableSkyGradient = true,
                SkyTopHex = "#2C394B",
                SkyBottomHex = "#7A6A68",
                HorizonGlowHex = "#E58C5A",
                HorizonGlowStrength = 0.42f,
                LightHaloEnabled = true,
                LightXNormalized = 0.76f,
                LightYNormalized = 0.26f,
                LightRadiusPx = 280f,
                LightColorHex = "#F6D279",
                LightIntensity = 0.65f,
                FogDensity = 0.30f,
                FogHeightNormalized = 0.35f,
                FogColorHex = "#68788A",
                ParticleCount = 24,
                ParticleSizePx = 4f,
                ParticleColorHex = "#F1E5CA",
                ParticleSeed = 404
            }
        },
        new()
        {
            Id = "far_skyline",
            Label = "1 · Horizonte Distante",
            OutputFile = "layer_1_far_skyline.png",
            DepthX = 0.25f, DepthY = 0.12f, ZoomWeight = 0.35f,
            Pass = "background", Opaque = false, TileX = "mirror",
            ArtCategory = "map_far_bg"
        },
        new()
        {
            Id = "mid_structures",
            Label = "2 · Prédios / Plano Médio",
            OutputFile = "layer_2_mid_structures.png",
            DepthX = 0.55f, DepthY = 0.30f, ZoomWeight = 0.68f,
            Pass = "background", Opaque = false, TileX = "mirror",
            ArtCategory = "map_midground"
        },
        new()
        {
            Id = "stage_floor",
            Label = "3 · Chão da Arena (1:1)",
            OutputFile = "layer_3_stage_floor.png",
            DepthX = 1.0f, DepthY = 1.0f, ZoomWeight = 1.0f,
            Pass = "background", Opaque = false, TileX = "mirror",
            ArtCategory = "map_midground"
        },
        new()
        {
            Id = "fg_framing",
            Label = "4 · Primeiro Plano (Moldura)",
            OutputFile = "layer_4_fg_framing.png",
            DepthX = 1.28f, DepthY = 1.12f, ZoomWeight = 1.20f,
            Pass = "foreground", Opaque = false, TileX = "none",
            ArtCategory = "map_foreground"
        }
    ];

    public string ToParallaxManifestJson(string resFolderPrefix)
    {
        string prefix = resFolderPrefix.TrimEnd('/');
        var layersArray = new JsonArray();
        foreach (var layer in Layers)
        {
            layersArray.Add(new JsonObject
            {
                ["id"] = layer.Id,
                ["file"] = $"{prefix}/{layer.OutputFile}",
                ["depth_x"] = layer.DepthX,
                ["depth_y"] = layer.DepthY,
                ["zoom_weight"] = layer.ZoomWeight,
                ["pass"] = layer.Pass,
                ["tint"] = layer.TintHex,
                ["opaque"] = layer.Opaque,
                ["ambient_drift_x"] = layer.AmbientDriftX,
                ["tile_x"] = layer.TileX
            });
        }
        var root = new JsonObject
        {
            ["version"] = 1,
            ["arena_id"] = ArenaId,
            ["canvas_width"] = CanvasWidth,
            ["canvas_height"] = CanvasHeight,
            ["horizon_y"] = HorizonY,
            ["ground_y"] = GroundY,
            ["layers"] = layersArray
        };
        if (BattleParticles != null) root["particles"] = BattleParticles.ToJson();
        if (!string.IsNullOrWhiteSpace(LightingPresetId))
            root["lighting_preset"] = LightingPresetId.Trim();
        return root.ToJsonString(ArtDirectionCatalog.JsonOptions);
    }

    public string ToProjectJson() => JsonSerializer.Serialize(this, ArtDirectionCatalog.JsonOptions);

    public static MapCompositionDocument FromProjectJson(string json) =>
        JsonSerializer.Deserialize<MapCompositionDocument>(json, ArtDirectionCatalog.JsonOptions)
        ?? throw new InvalidDataException("Projeto de mapa inválido.");
}
