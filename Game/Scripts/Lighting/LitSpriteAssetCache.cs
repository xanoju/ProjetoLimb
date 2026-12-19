using Godot;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Threadbound.Lighting;

public static class LitSpriteAssetCache
{
    // Verified tangent-space normal convention for Godot 4 CanvasTexture + Lit shaders.
    // OpenGL (+Y up): G > 128 on upper-facing slopes; Godot 2D CanvasTexture unpacks OpenGL normals to screen space.
    public static bool FlipNormalY = false;

    private sealed class CachedCanvas
    {
        public required Texture2D Diffuse;
        public required ImageTexture Normal;
        public required ImageTexture Specular;
        public required CanvasTexture Canvas;
    }

    private static readonly Dictionary<string, CachedCanvas> CanvasCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, OccluderPolygon2D?> OccluderCache = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, (long Stamp, long Length, long CheckedTick)> SigCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Queue<string> CanvasFifo = new();
    private static readonly Queue<string> OccluderFifo = new();
    private static readonly Queue<string> SigFifo = new();
    private static readonly long SigTtlTicks = Stopwatch.Frequency / 2;
    private const int MaxCanvasCacheEntries = 256;
    private const int MaxOccluderCacheEntries = 256;
    private const int MaxSigCacheEntries = 512;

    private static string DiskCacheDir => ProjectSettings.GlobalizePath("user://lit_normal_cache");

    private static string ShortHash(string key) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))[..20].ToLowerInvariant();

    public static (long Stamp, long Length) FileSignature(string resPath)
    {
        if (string.IsNullOrWhiteSpace(resPath) || !resPath.StartsWith("res://", StringComparison.Ordinal))
            return (0, 0);
        long now = Stopwatch.GetTimestamp();
        if (SigCache.TryGetValue(resPath, out var cached) && now - cached.CheckedTick < SigTtlTicks)
            return (cached.Stamp, cached.Length);
        string full = ProjectSettings.GlobalizePath(resPath);
        static void StoreSig(string pathKey, (long Stamp, long Length, long CheckedTick) entry)
        {
            if (!SigCache.ContainsKey(pathKey))
            {
                while (SigCache.Count >= MaxSigCacheEntries && SigFifo.TryDequeue(out var oldest))
                    SigCache.Remove(oldest);
                SigFifo.Enqueue(pathKey);
            }
            SigCache[pathKey] = entry;
        }
        if (!File.Exists(full))
        {
            StoreSig(resPath, (0, 0, now));
            return (0, 0);
        }
        var info = new FileInfo(full);
        var result = (info.LastWriteTimeUtc.Ticks, info.Length);
        StoreSig(resPath, (result.Item1, result.Item2, now));
        return result;
    }

    public static void InvalidateAll()
    {
        CanvasCache.Clear();
        CanvasFifo.Clear();
        OccluderCache.Clear();
        OccluderFifo.Clear();
        SigCache.Clear();
        SigFifo.Clear();
    }

    public static CanvasTexture GetCanvasTexture(
        Texture2D diffuse,
        string sourceKey,
        float normalStrength = 1.25f,
        bool isArena = false,
        float specularIntensity = 0.42f,
        bool enableNormalMap = true,
        string? signatureResPath = null)
    {
        float clampedStrength = Math.Clamp(normalStrength, 0f, 3f);
        if (!enableNormalMap || clampedStrength <= 0.01f)
            clampedStrength = 0f;

        string sigPath = signatureResPath ?? sourceKey;
        var sig = FileSignature(sigPath);
        int strengthBucket = (int)MathF.Round(clampedStrength * 20f); // 0.05 precision buckets
        int specBucket = (int)MathF.Round(Math.Clamp(specularIntensity, 0f, 1f) * 20f);
        string cacheKey = $"{sourceKey}|{sig.Stamp}|{sig.Length}|{diffuse.GetWidth()}x{diffuse.GetHeight()}|{strengthBucket}|{specBucket}|{isArena}|{FlipNormalY}";

        if (CanvasCache.TryGetValue(cacheKey, out var cached) && GodotObject.IsInstanceValid(cached.Canvas))
        {
            if (!ReferenceEquals(cached.Diffuse, diffuse))
            {
                cached.Canvas.DiffuseTexture = diffuse;
                cached.Diffuse = diffuse;
            }
            return cached.Canvas;
        }

        ImageTexture normalTex;
        ImageTexture specTex;

        bool canDiskCache = sigPath.StartsWith("res://", StringComparison.Ordinal) && sig.Length > 0;
        string hash = ShortHash(cacheKey);
        string normalFile = System.IO.Path.Combine(DiskCacheDir, hash + "_n.png");
        string specFile = System.IO.Path.Combine(DiskCacheDir, hash + "_s.png");

        if (canDiskCache && File.Exists(normalFile) && File.Exists(specFile))
        {
            using var nImg = Image.LoadFromFile(normalFile);
            using var sImg = Image.LoadFromFile(specFile);
            normalTex = ImageTexture.CreateFromImage(nImg);
            specTex = ImageTexture.CreateFromImage(sImg);
        }
        else
        {
            using var srcImg = ReadImage(diffuse, sourceKey);
            var (nImg, sImg) = GenerateNormalAndSpecular(srcImg, clampedStrength, isArena, specularIntensity);
            using (nImg)
            using (sImg)
            {
                if (canDiskCache)
                {
                    try
                    {
                        Directory.CreateDirectory(DiskCacheDir);
                        nImg.SavePng(normalFile);
                        sImg.SavePng(specFile);
                    }
                    catch
                    {
                        // Cache write failure is non-fatal.
                    }
                }
                normalTex = ImageTexture.CreateFromImage(nImg);
                specTex = ImageTexture.CreateFromImage(sImg);
            }
        }

        var canvas = new CanvasTexture
        {
            DiffuseTexture = diffuse,
            NormalTexture = clampedStrength > 0f ? normalTex : null,
            SpecularTexture = specTex,
            SpecularColor = Colors.White,
            SpecularShininess = 0.5f,
            TextureFilter = CanvasItem.TextureFilterEnum.Linear
        };

        if (!CanvasCache.ContainsKey(cacheKey))
        {
            while (CanvasCache.Count >= MaxCanvasCacheEntries && CanvasFifo.TryDequeue(out var oldest))
                CanvasCache.Remove(oldest);
            CanvasFifo.Enqueue(cacheKey);
        }

        CanvasCache[cacheKey] = new CachedCanvas
        {
            Diffuse = diffuse,
            Normal = normalTex,
            Specular = specTex,
            Canvas = canvas
        };
        return canvas;
    }

    public static OccluderPolygon2D? GetOccluder(Texture2D diffuse, string sourceKey, string? signatureResPath = null)
    {
        var sig = FileSignature(signatureResPath ?? sourceKey);
        string key = $"{sourceKey}|{sig.Stamp}|{sig.Length}|{diffuse.GetWidth()}x{diffuse.GetHeight()}";
        if (OccluderCache.TryGetValue(key, out var existing))
            return existing;

        OccluderPolygon2D? poly = BuildOccluderPolygon(diffuse, sourceKey);
        if (!OccluderCache.ContainsKey(key))
        {
            while (OccluderCache.Count >= MaxOccluderCacheEntries && OccluderFifo.TryDequeue(out var oldest))
                OccluderCache.Remove(oldest);
            OccluderFifo.Enqueue(key);
        }
        OccluderCache[key] = poly;
        return poly;
    }

    private static Image? ReadImage(Texture2D diffuse, string sourceKey)
    {
        if (sourceKey.StartsWith("res://", StringComparison.Ordinal))
        {
            string full = ProjectSettings.GlobalizePath(sourceKey);
            if (File.Exists(full))
            {
                var loaded = Image.LoadFromFile(full);
                if (loaded is not null && !loaded.IsEmpty())
                    return loaded;
            }
        }
        return diffuse.GetImage();
    }

    private static OccluderPolygon2D? BuildOccluderPolygon(Texture2D diffuse, string sourceKey)
    {
        using var raw = ReadImage(diffuse, sourceKey);
        if (raw is null || raw.IsEmpty()) return null;

        int origW = diffuse.GetWidth();
        int origH = diffuse.GetHeight();
        if (origW <= 2 || origH <= 2) return null;

        using var work = (Image)raw.Duplicate();
        int maxDim = 256;
        if (work.GetWidth() > maxDim || work.GetHeight() > maxDim)
        {
            float s = (float)maxDim / Math.Max(work.GetWidth(), work.GetHeight());
            work.Resize(Math.Max(8, (int)MathF.Round(work.GetWidth() * s)), Math.Max(8, (int)MathF.Round(work.GetHeight() * s)), Image.Interpolation.Bilinear);
        }

        var bm = new Bitmap();
        bm.CreateFromImageAlpha(work, 0.35f);
        var polys = bm.OpaqueToPolygons(new Rect2I(0, 0, work.GetWidth(), work.GetHeight()), 3.5f);
        if (polys.Count == 0) return null;

        Vector2[]? best = null;
        float bestArea = 0f;
        foreach (var candidate in polys)
        {
            if (candidate.Length < 3) continue;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (var p in candidate)
            {
                if (p.X < minX) minX = p.X;
                if (p.Y < minY) minY = p.Y;
                if (p.X > maxX) maxX = p.X;
                if (p.Y > maxY) maxY = p.Y;
            }
            float area = (maxX - minX) * (maxY - minY);
            if (area > bestArea)
            {
                bestArea = area;
                best = candidate;
            }
        }

        if (best is null || bestArea < 4f) return null;

        float sx = (float)origW / work.GetWidth();
        float sy = (float)origH / work.GetHeight();
        Vector2 centroid = Vector2.Zero;
        var scaled = new Vector2[best.Length];
        for (int i = 0; i < best.Length; i++)
        {
            scaled[i] = new Vector2(best[i].X * sx, best[i].Y * sy);
            centroid += scaled[i];
        }
        centroid /= scaled.Length;

        // Inset slightly so sprite outline alpha fringe doesn't clip into adjacent background pixels cleanly.
        for (int i = 0; i < scaled.Length; i++)
            scaled[i] = centroid + (scaled[i] - centroid) * 0.96f;

        return new OccluderPolygon2D
        {
            Polygon = scaled,
            Closed = true
        };
    }

    private static (Image Normal, Image Specular) GenerateNormalAndSpecular(
        Image? src,
        float strength,
        bool isArena,
        float specularIntensity)
    {
        if (src is null || src.IsEmpty())
        {
            var flatN = Image.CreateEmpty(4, 4, false, Image.Format.Rgb8);
            flatN.Fill(new Color(0.5f, 0.5f, 1.0f));
            var flatS = Image.CreateEmpty(4, 4, false, Image.Format.L8);
            flatS.Fill(new Color(0.15f, 0.15f, 0.15f));
            return (flatN, flatS);
        }

        using var work = (Image)src.Duplicate();
        int maxWork = 512;
        if (work.GetWidth() > maxWork || work.GetHeight() > maxWork)
        {
            float ratio = (float)maxWork / Math.Max(work.GetWidth(), work.GetHeight());
            work.Resize(Math.Max(4, (int)MathF.Round(work.GetWidth() * ratio)), Math.Max(4, (int)MathF.Round(work.GetHeight() * ratio)), Image.Interpolation.Bilinear);
        }
        if (work.GetFormat() != Image.Format.Rgba8)
            work.Convert(Image.Format.Rgba8);

        int w = work.GetWidth();
        int h = work.GetHeight();
        byte[] rgba = work.GetData();

        if (strength <= 0.001f)
        {
            var flatN = Image.CreateEmpty(w, h, false, Image.Format.Rgb8);
            flatN.Fill(new Color(0.5f, 0.5f, 1.0f));
            byte[] specFlat = new byte[w * h];
            byte sVal = (byte)Math.Clamp((int)MathF.Round(specularIntensity * 45f), 0, 255);
            Array.Fill(specFlat, sVal);
            var specImg = Image.CreateFromData(w, h, false, Image.Format.L8, specFlat);
            return (flatN, specImg);
        }

        int total = w * h;
        float[] lum = new float[total];
        float[] alpha = new float[total];
        float[] dist = new float[total];

        const float LargeDist = 1e6f;
        for (int i = 0; i < total; i++)
        {
            int o = i * 4;
            float r = rgba[o] / 255f;
            float g = rgba[o + 1] / 255f;
            float b = rgba[o + 2] / 255f;
            float a = rgba[o + 3] / 255f;
            lum[i] = 0.299f * r + 0.587f * g + 0.114f * b;
            alpha[i] = a;
            dist[i] = (!isArena && a > 0.22f) ? LargeDist : 0f;
        }

        float maxDist = 1f;
        if (!isArena)
        {
            const float diag = 1.41421356f;
            for (int y = 1; y < h; y++)
            {
                int row = y * w;
                int prev = (y - 1) * w;
                for (int x = 1; x < w; x++)
                {
                    int idx = row + x;
                    if (dist[idx] <= 0f) continue;
                    float best = dist[idx];
                    best = Math.Min(best, dist[idx - 1] + 1f);
                    best = Math.Min(best, dist[prev + x] + 1f);
                    best = Math.Min(best, dist[prev + x - 1] + diag);
                    if (x + 1 < w) best = Math.Min(best, dist[prev + x + 1] + diag);
                    dist[idx] = best;
                }
            }
            for (int y = h - 2; y >= 0; y--)
            {
                int row = y * w;
                int next = (y + 1) * w;
                for (int x = w - 2; x >= 0; x--)
                {
                    int idx = row + x;
                    if (dist[idx] <= 0f) continue;
                    float best = dist[idx];
                    best = Math.Min(best, dist[idx + 1] + 1f);
                    best = Math.Min(best, dist[next + x] + 1f);
                    best = Math.Min(best, dist[next + x + 1] + diag);
                    if (x > 0) best = Math.Min(best, dist[next + x - 1] + diag);
                    dist[idx] = best;
                    if (best < LargeDist && best > maxDist) maxDist = best;
                }
            }
        }

        float domeRadius = Math.Clamp(maxDist * 0.42f, 6f, 44f);
        float[] heightField = new float[total];
        float shapeWeight = isArena ? 0f : 1.05f * strength;
        float detailWeight = (isArena ? 2.4f : 1.55f) * strength;

        for (int i = 0; i < total; i++)
        {
            if (isArena)
            {
                heightField[i] = lum[i] * detailWeight;
            }
            else
            {
                float d = Math.Clamp(dist[i] / domeRadius, 0f, 1f);
                float dome = MathF.Sqrt(d);
                float detailMask = Math.Clamp(dist[i] / 2.5f, 0f, 1f);
                heightField[i] = dome * shapeWeight + lum[i] * detailWeight * detailMask;
            }
        }

        byte[] nBytes = new byte[total * 3];
        byte[] sBytes = new byte[total];
        float specBase = Math.Clamp(specularIntensity, 0f, 1f);
        float ySign = FlipNormalY ? -1f : 1f;

        for (int y = 0; y < h; y++)
        {
            int ym1 = Math.Max(0, y - 1) * w;
            int y0 = y * w;
            int yp1 = Math.Min(h - 1, y + 1) * w;

            for (int x = 0; x < w; x++)
            {
                int xm1 = Math.Max(0, x - 1);
                int xp1 = Math.Min(w - 1, x + 1);

                float tl = heightField[ym1 + xm1];
                float t = heightField[ym1 + x];
                float tr = heightField[ym1 + xp1];
                float l = heightField[y0 + xm1];
                float r = heightField[y0 + xp1];
                float bl = heightField[yp1 + xm1];
                float b = heightField[yp1 + x];
                float br = heightField[yp1 + xp1];

                float gx = (tr + 2f * r + br) - (tl + 2f * l + bl);
                float gy = (bl + 2f * b + br) - (tl + 2f * t + tr);

                float nx = -gx * 0.5f;
                float ny = ySign * gy * 0.5f;
                float nz = 1.0f;
                float invLen = 1f / MathF.Sqrt(nx * nx + ny * ny + nz * nz);
                nx *= invLen;
                ny *= invLen;
                nz *= invLen;

                int ni = (y0 + x) * 3;
                nBytes[ni] = (byte)Math.Clamp((int)MathF.Round((nx * 0.5f + 0.5f) * 255f), 0, 255);
                nBytes[ni + 1] = (byte)Math.Clamp((int)MathF.Round((ny * 0.5f + 0.5f) * 255f), 0, 255);
                nBytes[ni + 2] = (byte)Math.Clamp((int)MathF.Round((nz * 0.5f + 0.5f) * 255f), 128, 255);

                float lumVal = lum[y0 + x];
                float edgePop = Math.Clamp(MathF.Abs(gx) + MathF.Abs(gy), 0f, 1.5f) * 0.35f;
                float spec = isArena
                    ? (0.14f + lumVal * 0.36f + edgePop * 0.25f) * specBase
                    : alpha[y0 + x] * (0.18f + lumVal * 0.55f + edgePop * 0.45f) * specBase;
                sBytes[y0 + x] = (byte)Math.Clamp((int)MathF.Round(spec * 255f), 0, 255);
            }
        }

        return (
            Image.CreateFromData(w, h, false, Image.Format.Rgb8, nBytes),
            Image.CreateFromData(w, h, false, Image.Format.L8, sBytes)
        );
    }
}
