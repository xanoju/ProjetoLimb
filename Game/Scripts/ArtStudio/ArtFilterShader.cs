using System.Globalization;
using Godot;
using Threadbound.Presentation;

namespace Threadbound.ArtStudio;

/// <summary>
/// Shared GPU shader helper, SubViewport image baker, and procedural SVG/gradient/pixel/atmosphere generators.
/// </summary>
internal static class ArtFilterShader
{
    private static Shader? cachedShader;

    internal static Shader StyleShader =>
        cachedShader ??= GD.Load<Shader>("res://Shaders/IAPunkStyleFilter.gdshader");

    internal static ShaderMaterial CreateMaterial(ArtFilterSettings settings)
    {
        var mat = new ShaderMaterial { Shader = StyleShader };
        Apply(mat, settings);
        return mat;
    }

    internal static void Apply(ShaderMaterial mat, ArtFilterSettings settings)
    {
        var s = settings.Clone();
        s.Clamp();
        mat.SetShaderParameter("ink_outline", s.InkOutline);
        mat.SetShaderParameter("ink_thickness", s.InkThickness);
        mat.SetShaderParameter("weathering", s.Weathering);
        mat.SetShaderParameter("saturation", s.Saturation);
        mat.SetShaderParameter("contrast", s.Contrast);
        mat.SetShaderParameter("warmth", s.Warmth);
        mat.SetShaderParameter("tint_color", ParseColor(s.TintHex, Colors.White));
        mat.SetShaderParameter("tint_strength", s.TintStrength);
        mat.SetShaderParameter("posterize", s.Posterize);
        mat.SetShaderParameter("halftone", s.Halftone);
        mat.SetShaderParameter("seed", (float)s.Seed);
    }

    internal static Color ParseColor(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try { return new Color(hex.Trim()); }
        catch { return fallback; }
    }

    internal static async Task<Image> BakeCanvasToImageAsync(
        Node host,
        int width,
        int height,
        Action<Control> populateRoot,
        ArtFilterSettings? globalFilter = null)
    {
        width = Math.Clamp(width, 8, 4096);
        height = Math.Clamp(height, 8, 4096);

        var pass1 = await RenderSubViewportAsync(host, width, height, populateRoot);
        if (globalFilter is null || globalFilter.IsNeutral())
            return pass1;

        using var firstImage = pass1;
        var tex = ImageTexture.CreateFromImage(firstImage);
        return await RenderSubViewportAsync(host, width, height, root =>
        {
            var rect = new TextureRect
            {
                Texture = tex,
                Position = Vector2.Zero,
                Size = new Vector2(width, height),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                Material = CreateMaterial(globalFilter)
            };
            root.AddChild(rect);
        });
    }

    private static async Task<Image> RenderSubViewportAsync(Node host, int width, int height, Action<Control> populateRoot)
    {
        var vp = new SubViewport
        {
            Size = new Vector2I(width, height),
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always
        };
        host.AddChild(vp);
        try
        {
            var root = new Control
            {
                Position = Vector2.Zero,
                Size = new Vector2(width, height),
                CustomMinimumSize = new Vector2(width, height)
            };
            vp.AddChild(root);
            populateRoot(root);

            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            await host.ToSignal(host.GetTree(), SceneTree.SignalName.ProcessFrame);
            await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

            using var raw = vp.GetTexture().GetImage();
            return (Image)raw.Duplicate();
        }
        finally
        {
            if (GodotObject.IsInstanceValid(vp))
                vp.QueueFree();
        }
    }

    internal static ImageTexture? TryRenderSvgTexture(string svgXml, float scale, out string error)
    {
        error = "";
        if (string.IsNullOrWhiteSpace(svgXml))
        {
            error = "SVG vazio.";
            return null;
        }
        using var img = new Image();
        var err = img.LoadSvgFromString(svgXml, Math.Clamp(scale, 0.25f, 8f));
        if (err != Error.Ok || img.IsEmpty())
        {
            error = $"SVG inválido ({err}).";
            return null;
        }
        if (img.GetFormat() != Image.Format.Rgba8)
            img.Convert(Image.Format.Rgba8);
        return ImageTexture.CreateFromImage(img);
    }

    internal static ImageTexture RenderGradientShapeTexture(HudLayerItem item)
    {
        int w = Math.Clamp(item.ShapeWidth, 16, 2048);
        int h = Math.Clamp(item.ShapeHeight, 16, 2048);
        int chamfer = Math.Clamp(item.Chamfer, 0, Math.Min(w, h) / 2);
        int border = Math.Clamp(item.BorderWidth, 0, 24);
        Color cA = ParseColor(item.ColorA, IAPunkTheme.PlateDark);
        Color cB = ParseColor(item.ColorB, IAPunkTheme.Coal);
        Color bCol = ParseColor(item.BorderColor, IAPunkTheme.Ink);

        using var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        if (item.ShapeKind == "radial_glow")
        {
            Vector2 center = new(w * 0.5f, h * 0.5f);
            float maxR = Math.Max(1f, Math.Min(w, h) * 0.5f);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float d = Math.Clamp(new Vector2(x, y).DistanceTo(center) / maxR, 0f, 1f);
                    float falloff = MathF.Pow(1f - d, 1.8f);
                    Color px = cA.Lerp(cB, d);
                    px.A = falloff * cA.A;
                    img.SetPixel(x, y, px);
                }
            }
            return ImageTexture.CreateFromImage(img);
        }

        bool isHazard = item.ShapeKind == "hazard_bar";
        int effChamfer = item.ShapeKind == "rect" ? 0 : chamfer;

        for (int y = 0; y < h; y++)
        {
            float ty = y / (float)Math.Max(1, h - 1);
            int top = y, bottom = h - 1 - y;
            for (int x = 0; x < w; x++)
            {
                int left = x, right = w - 1 - x;
                float edge = Math.Min(Math.Min(left, right), Math.Min(top, bottom));
                float dist = edge;
                if (effChamfer > 0)
                {
                    float corner = Math.Min(Math.Min(left + top, right + top), Math.Min(left + bottom, right + bottom));
                    dist = Math.Min(edge, (corner - effChamfer) * 0.70710678f);
                }

                if (dist < 0f)
                {
                    img.SetPixel(x, y, Colors.Transparent);
                    continue;
                }
                if (border > 0 && dist < border)
                {
                    img.SetPixel(x, y, bCol);
                    continue;
                }

                Color fill = cA.Lerp(cB, ty);
                if (isHazard)
                {
                    int stripe = ((x + y) / 18) & 1;
                    fill = stripe == 0 ? cA : cB;
                }
                else if (dist < border + 2f)
                {
                    fill = fill.Lightened(0.14f);
                }
                img.SetPixel(x, y, fill);
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    internal static ImageTexture RenderPixelGridTexture(HudLayerItem item)
    {
        string[] rows = item.PixelRows.Length > 0 ? item.PixelRows : [".."];
        int rowsCount = rows.Length;
        int colsCount = Math.Max(1, rows.Max(r => r.Length));
        int cell = Math.Clamp(item.PixelSize, 1, 64);

        var palette = new Dictionary<char, Color>();
        foreach (var (key, hex) in item.PixelPalette)
        {
            if (string.IsNullOrEmpty(key)) continue;
            palette[key[0]] = ParseColor(hex, Colors.White);
        }

        using var img = Image.CreateEmpty(colsCount * cell, rowsCount * cell, false, Image.Format.Rgba8);
        for (int r = 0; r < rowsCount; r++)
        {
            string line = rows[r];
            for (int c = 0; c < colsCount; c++)
            {
                char ch = c < line.Length ? line[c] : '.';
                if (ch == '.' || ch == ' ' || !palette.TryGetValue(ch, out Color color))
                    continue;
                img.FillRect(new Rect2I(c * cell, r * cell, cell, cell), color);
            }
        }
        return ImageTexture.CreateFromImage(img);
    }

    internal static ImageTexture? RenderAtmosphereTexture(int width, int height, MapAtmosphereSettings atmo)
    {
        bool any = atmo.EnableSkyGradient || atmo.LightHaloEnabled || atmo.FogDensity > 0.005f || atmo.ParticleCount > 0;
        if (!any) return null;

        int w = Math.Clamp(width, 64, 2048);
        int h = Math.Clamp(height, 64, 1080);

        Color skyTop = ParseColor(atmo.SkyTopHex, IAPunkTheme.Coal);
        Color skyBottom = ParseColor(atmo.SkyBottomHex, IAPunkTheme.PlateSteel);
        Color horizonGlow = ParseColor(atmo.HorizonGlowHex, IAPunkTheme.Coral);
        Color lightColor = ParseColor(atmo.LightColorHex, IAPunkTheme.Hazard);
        Color fogColor = ParseColor(atmo.FogColorHex, IAPunkTheme.Steel);
        Color particleColor = ParseColor(atmo.ParticleColorHex, IAPunkTheme.Paper);

        using var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        Vector2 lightCenter = new(atmo.LightXNormalized * w, atmo.LightYNormalized * h);
        float lightRad = Math.Max(16f, atmo.LightRadiusPx);
        float fogStartY = Math.Clamp(1f - atmo.FogHeightNormalized, 0.1f, 0.98f);

        for (int y = 0; y < h; y++)
        {
            float ny = y / (float)Math.Max(1, h - 1);
            Color rowSky = Colors.Transparent;
            if (atmo.EnableSkyGradient)
            {
                rowSky = skyTop.Lerp(skyBottom, ny);
                float hDist = MathF.Abs(ny - 0.54f) / 0.22f;
                float hGlow = Math.Max(0f, 1f - hDist);
                rowSky = rowSky.Lerp(horizonGlow, hGlow * hGlow * Math.Clamp(atmo.HorizonGlowStrength, 0f, 1f));
                rowSky.A = 1f;
            }

            float fogA = 0f;
            if (atmo.FogDensity > 0.005f && ny >= fogStartY)
            {
                float tFog = (ny - fogStartY) / Math.Max(0.01f, 1f - fogStartY);
                fogA = Math.Clamp(tFog * tFog * atmo.FogDensity, 0f, 0.92f);
            }

            for (int x = 0; x < w; x++)
            {
                Color c = rowSky;

                if (atmo.LightHaloEnabled)
                {
                    float dx = x - lightCenter.X;
                    float dy = y - lightCenter.Y;
                    float d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d < lightRad)
                    {
                        float t = 1f - d / lightRad;
                        float halo = MathF.Pow(t, 2.2f) * Math.Clamp(atmo.LightIntensity, 0f, 1.5f);
                        float core = d < lightRad * 0.14f ? Math.Clamp(1f - d / (lightRad * 0.14f), 0f, 1f) : 0f;
                        Color addLight = new(lightColor.R, lightColor.G, lightColor.B, Math.Clamp(halo + core * 0.85f, 0f, 1f));
                        c = BlendOver(c, addLight);
                    }
                }

                if (fogA > 0.002f)
                {
                    Color fc = new(fogColor.R, fogColor.G, fogColor.B, fogA);
                    c = BlendOver(c, fc);
                }

                if (c.A > 0.001f)
                    img.SetPixel(x, y, c);
            }
        }

        // Deterministic dust/sparks seeded particles
        int pCount = Math.Clamp(atmo.ParticleCount, 0, 400);
        if (pCount > 0)
        {
            var rng = new Random(atmo.ParticleSeed);
            int pSize = Math.Clamp((int)MathF.Round(atmo.ParticleSizePx), 1, 16);
            for (int i = 0; i < pCount; i++)
            {
                int px = rng.Next(4, Math.Max(5, w - pSize - 4));
                int py = rng.Next(4, Math.Max(5, h - pSize - 4));
                float alpha = 0.25f + (float)rng.NextDouble() * 0.65f;
                int sz = rng.NextDouble() > 0.7 ? Math.Min(16, pSize + 2) : pSize;
                Color pc = new(particleColor.R, particleColor.G, particleColor.B, alpha);
                for (int oy = 0; oy < sz; oy++)
                {
                    for (int ox = 0; ox < sz; ox++)
                    {
                        Color existing = img.GetPixel(px + ox, py + oy);
                        img.SetPixel(px + ox, py + oy, BlendOver(existing, pc));
                    }
                }
            }
        }

        return ImageTexture.CreateFromImage(img);
    }

    private static Color BlendOver(Color dst, Color src)
    {
        float outA = src.A + dst.A * (1f - src.A);
        if (outA <= 0.0001f) return Colors.Transparent;
        float r = (src.R * src.A + dst.R * dst.A * (1f - src.A)) / outA;
        float g = (src.G * src.A + dst.G * dst.A * (1f - src.A)) / outA;
        float b = (src.B * src.A + dst.B * dst.A * (1f - src.A)) / outA;
        return new Color(Math.Clamp(r, 0f, 1f), Math.Clamp(g, 0f, 1f), Math.Clamp(b, 0f, 1f), Math.Clamp(outA, 0f, 1f));
    }

    internal static bool TryParsePixelGridText(string text, out Dictionary<string, string> palette, out string[] rows, out string error)
    {
        palette = new();
        rows = [];
        error = "";
        var lines = text.Replace("\r", "").Split('\n');
        var grid = new List<string>();
        bool inGrid = false;
        foreach (var rawLine in lines)
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line == "---") { inGrid = true; continue; }
            if (!inGrid && line.Contains('=') && !line.Contains(".."))
            {
                var parts = line.Split('=', 2);
                string key = parts[0].Trim();
                string hex = parts[1].Trim();
                if (key.Length == 1 && hex.StartsWith('#'))
                {
                    palette[key] = hex;
                    continue;
                }
            }
            inGrid = true;
            grid.Add(line);
        }
        if (grid.Count == 0)
        {
            error = "Grade sem linhas de pixels.";
            return false;
        }
        rows = grid.ToArray();
        return true;
    }

    internal static string FormatPixelGridText(HudLayerItem item)
    {
        var lines = new List<string>();
        foreach (var (k, v) in item.PixelPalette)
            lines.Add($"{k}={v}");
        lines.Add("---");
        lines.AddRange(item.PixelRows);
        return string.Join("\n", lines);
    }

    internal static string FormatHex(Color c) =>
        $"#{(byte)Math.Clamp(MathF.Round(c.R * 255f), 0, 255):X2}" +
        $"{(byte)Math.Clamp(MathF.Round(c.G * 255f), 0, 255):X2}" +
        $"{(byte)Math.Clamp(MathF.Round(c.B * 255f), 0, 255):X2}";

    internal static string ToSafeSlug(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "item";
        var chars = value.Trim().ToLowerInvariant()
            .Select(ch => (ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '_' or '-') ? ch : '_')
            .ToArray();
        string cleaned = new string(chars).Trim('_');
        return string.IsNullOrEmpty(cleaned) ? "item" : cleaned;
    }

    internal static string Invariant(float v) => v.ToString("0.##", CultureInfo.InvariantCulture);
}
