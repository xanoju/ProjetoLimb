using Godot;

namespace Threadbound.PoseRig;

internal sealed record RigRaster(int Width, int Height, byte[] Rgba)
{
    internal Vector2I Size => new(Width, Height);
    internal bool HasTransparency()
    {
        for (int i = 3; i < Rgba.Length; i += 4)
            if (Rgba[i] < 255) return true;
        return false;
    }

    internal static RigRaster Load(string file)
    {
        using var image = Image.LoadFromFile(file);
        if (image is null || image.IsEmpty()) throw new InvalidDataException("Não foi possível abrir a imagem.");
        if (image.GetWidth() is < 1 or > 4096 || image.GetHeight() is < 1 or > 4096)
            throw new InvalidDataException("O canvas deve ter até 4096 × 4096 px.");
        image.Convert(Image.Format.Rgba8);
        return new(image.GetWidth(), image.GetHeight(), image.GetData());
    }

    internal Image ToImage() => Image.CreateFromData(Width, Height, false, Image.Format.Rgba8, Rgba);

    internal void Save(string file)
    {
        using var image = ToImage();
        var error = image.SavePng(file);
        if (error != Error.Ok) throw new IOException($"Falha ao salvar o PNG ({error}).");
    }
}

internal sealed record RigCutout(Rect2I Bounds, RigRaster Raster, Vector2I[] RowSpans)
{
    internal Rect2 TransformedBounds(Transform2D matrix)
    {
        var min = new Vector2(float.MaxValue, float.MaxValue);
        var max = new Vector2(float.MinValue, float.MinValue);
        for (int y = 0; y < RowSpans.Length; y++)
        {
            var span = RowSpans[y];
            if (span.Y <= span.X) continue;
            var a = (Vector2)Bounds.Position + new Vector2(span.X, y);
            var b = (Vector2)Bounds.Position + new Vector2(span.Y, y + 1);
            Include(matrix * a);
            Include(matrix * b);
            Include(matrix * new Vector2(b.X, a.Y));
            Include(matrix * new Vector2(a.X, b.Y));
        }
        return new Rect2(min, max - min);

        void Include(Vector2 point)
        {
            min = min.Min(point);
            max = max.Max(point);
        }
    }
}

internal sealed record RigLayers(RigCutout? Base, Dictionary<string, RigCutout> Parts, Dictionary<string, RigCutout>? OriginalParts = null);

internal static class RigPixels
{
    internal static int MaskBytes(int area) => (area + 7) / 8;
    internal static bool Bit(byte[] mask, int i) => (mask[i >> 3] & (1 << (i & 7))) != 0;
    internal static void Bit(byte[] mask, int i, bool value)
    {
        if (value) mask[i >> 3] |= (byte)(1 << (i & 7));
        else mask[i >> 3] &= unchecked((byte)~(1 << (i & 7)));
    }

    internal static byte[] Mask(RigRaster raster, bool luminance = false)
    {
        int area = raster.Width * raster.Height;
        var mask = new byte[MaskBytes(area)];
        for (int i = 0; i < area; i++)
        {
            int p = 4 * i;
            bool include = luminance
                ? raster.Rgba[p + 3] >= 128 && Math.Max(raster.Rgba[p], Math.Max(raster.Rgba[p + 1], raster.Rgba[p + 2])) >= 128
                : raster.Rgba[p + 3] > 0;
            if (include) Bit(mask, i, true);
        }
        return mask;
    }

    internal static Rect2I SubjectBounds(RigRaster raster, byte[]? mask = null)
    {
        int x0 = raster.Width, y0 = raster.Height, x1 = 0, y1 = 0;
        for (int y = 0; y < raster.Height; y++)
        for (int x = 0; x < raster.Width; x++)
        {
            int i = y * raster.Width + x;
            if (mask is null ? raster.Rgba[i * 4 + 3] < 128 : !Bit(mask, i)) continue;
            x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1);
            y0 = Math.Min(y0, y); y1 = Math.Max(y1, y + 1);
        }
        return x0 < x1 && y0 < y1 ? new Rect2I(x0, y0, x1 - x0, y1 - y0) : default;
    }

    internal static RigLayers Cut(RigDocument document, RigRaster source, IReadOnlyDictionary<string, RigRaster> assets, bool includeCompletions = true)
    {
        var unclaimed = Mask(source);
        var cuts = new Dictionary<string, RigCutout>();
        Dictionary<string, RigCutout>? originals = null;
        // Pixels from the original have a single owner, even when an imported mask overlaps.
        foreach (var part in document.Parts.Reverse())
        {
            var image = part.AssetId is { } asset ? assets[asset] : source;
            byte[] mask = part.Mask;
            if (part.AssetId is null)
            {
                mask = new byte[part.Mask.Length];
                for (int i = 0; i < mask.Length; i++)
                {
                    mask[i] = (byte)(part.Mask[i] & unclaimed[i]);
                    unclaimed[i] &= unchecked((byte)~mask[i]);
                }
            }
            else if (part.ClaimsOriginal)
                for (int i = 0; i < mask.Length; i++) unclaimed[i] &= unchecked((byte)~mask[i]);
            if (Crop(image, mask) is not { } cut) continue;
            if (includeCompletions && part.CompletionAssetId is { } completion)
            {
                // Only the original mask claims pixels from the source. Keep the visible
                // cut byte-for-byte and let the additional pixels follow its existing bone.
                var extra = assets[completion];
                (originals ??= []).Add(part.Id, cut);
                var aligned = Materialize(cut, document.Width, document.Height);
                for (int p = 0; p < aligned.Rgba.Length; p += 4)
                    if (aligned.Rgba[p + 3] == 0 && extra.Rgba[p + 3] != 0)
                        extra.Rgba.AsSpan(p, 4).CopyTo(aligned.Rgba.AsSpan(p, 4));
                cut = Crop(aligned, Mask(aligned))!;
            }
            cuts.Add(part.Id, cut);
        }
        if (document.BaseExclusions is { } excluded)
            for (int i = 0; i < unclaimed.Length; i++) unclaimed[i] &= unchecked((byte)~excluded[i]);
        return new(document.ShowBase ? Crop(source, unclaimed) : null, cuts, originals);
    }

    private static RigCutout? Crop(RigRaster source, byte[] mask)
    {
        int x0 = source.Width, y0 = source.Height, x1 = 0, y1 = 0;
        for (int i = 0; i < mask.Length; i++)
        {
            uint bits = mask[i];
            while (bits != 0)
            {
                int pixel = i * 8 + System.Numerics.BitOperations.TrailingZeroCount(bits);
                bits &= bits - 1;
                if (pixel >= source.Width * source.Height || source.Rgba[pixel * 4 + 3] == 0) continue;
                int x = pixel % source.Width, y = pixel / source.Width;
                x0 = Math.Min(x0, x); x1 = Math.Max(x1, x + 1);
                y0 = Math.Min(y0, y); y1 = Math.Max(y1, y + 1);
            }
        }
        if (x0 >= x1 || y0 >= y1) return null;
        int width = x1 - x0, height = y1 - y0;
        var rgba = new byte[width * height * 4];
        var spans = new Vector2I[height];
        for (int y = 0; y < height; y++)
        {
            int left = width, right = 0;
            for (int x = 0; x < width; x++)
            {
                int pixel = (y + y0) * source.Width + x + x0;
                if (!Bit(mask, pixel) || source.Rgba[pixel * 4 + 3] == 0) continue;
                source.Rgba.AsSpan(pixel * 4, 4).CopyTo(rgba.AsSpan((y * width + x) * 4, 4));
                left = Math.Min(left, x);
                right = Math.Max(right, x + 1);
            }
            spans[y] = new(left, right);
        }
        return new(new Rect2I(x0, y0, width, height), new(width, height, rgba), spans);
    }

    internal static void Brush(byte[] mask, Vector2 point, float radius, bool value, RigRaster image, byte[]? limit = null)
    {
        var center = new Vector2I(Mathf.FloorToInt(point.X), Mathf.FloorToInt(point.Y));
        int r = Mathf.CeilToInt(radius);
        int x0 = Math.Max(0, center.X - r), x1 = Math.Min(image.Width - 1, center.X + r);
        int y0 = Math.Max(0, center.Y - r), y1 = Math.Min(image.Height - 1, center.Y + r);
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
        {
            int index = y * image.Width + x;
            if ((!value || image.Rgba[index * 4 + 3] != 0) && (limit is null || Bit(limit, index))
                && point.DistanceSquaredTo(new Vector2(x + .5f, y + .5f)) <= radius * radius)
                Bit(mask, index, value);
        }
    }

    internal static byte[] AdjustEdge(byte[] mask, RigRaster image, bool expand)
    {
        var next = (byte[])mask.Clone();
        int w = image.Width, h = image.Height;
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = y * w + x;
            if (Bit(mask, i) == expand || image.Rgba[4 * i + 3] == 0) continue;
            bool Edge(int dx, int dy) => x + dx >= 0 && x + dx < w && y + dy >= 0 && y + dy < h
                ? Bit(mask, i + dx + dy * w) == expand : !expand;
            if (Edge(-1, 0) || Edge(1, 0) || Edge(0, -1) || Edge(0, 1)) Bit(next, i, expand);
        }
        return next;
    }

    internal static byte[] RemoveDust(byte[] mask, int width, int height, int threshold)
    {
        var remaining = (byte[])mask.Clone();
        var clean = (byte[])mask.Clone();
        var group = new List<int>();
        for (int i = 0; i < width * height; i++)
        {
            if (!Bit(remaining, i)) continue;
            group.Clear();
            Visit(i);
            for (int n = 0; n < group.Count; n++)
            {
                int p = group[n];
                if (p % width > 0) Visit(p - 1);
                if (p % width < width - 1) Visit(p + 1);
                if (p >= width) Visit(p - width);
                if (p < width * (height - 1)) Visit(p + width);
            }
            if (group.Count <= threshold)
                foreach (int index in group) Bit(clean, index, false);
        }
        return clean;
        void Visit(int pixel)
        {
            if (!Bit(remaining, pixel)) return;
            Bit(remaining, pixel, false);
            group.Add(pixel);
        }
    }

    internal static RigRaster Stamp(RigRaster source, Vector2 from, Vector2 to, int radius)
    {
        var rgba = new byte[source.Rgba.Length];
        var a = new Vector2I((int)from.X, (int)from.Y);
        var b = new Vector2I((int)to.X, (int)to.Y);
        for (int y = -radius; y <= radius; y++)
        for (int x = -radius; x <= radius; x++)
        {
            var d = new Vector2I(x, y);
            var s = a + d; var t = b + d;
            if (x * x + y * y > radius * radius || !Inside(s) || !Inside(t)) continue;
            source.Rgba.AsSpan((s.Y * source.Width + s.X) * 4, 4).CopyTo(rgba.AsSpan((t.Y * source.Width + t.X) * 4, 4));
        }
        return new(source.Width, source.Height, rgba);
        bool Inside(Vector2I p) => p.X >= 0 && p.X < source.Width && p.Y >= 0 && p.Y < source.Height;
    }

    internal static RigRaster Materialize(RigCutout cut, int width, int height)
    {
        var bytes = new byte[width * height * 4];
        for (int y = 0; y < cut.Raster.Height; y++)
            cut.Raster.Rgba.AsSpan(y * cut.Raster.Width * 4, cut.Raster.Width * 4).CopyTo(
                bytes.AsSpan(((y + cut.Bounds.Position.Y) * width + cut.Bounds.Position.X) * 4, cut.Raster.Width * 4));
        return new(width, height, bytes);
    }

    internal static string? Clipped(RigDocument document, RigLayers layers, IReadOnlyDictionary<string, PartTransform>? transforms,
        IReadOnlyDictionary<string, Transform2D> matrices)
    {
        foreach (var p in document.Parts)
        {
            var t = transforms is null ? p.Transform : transforms.GetValueOrDefault(p.Id) ?? p.Rest;
            if (!p.Visible || t.Opacity <= 0 || !layers.Parts.TryGetValue(p.Id, out var cut)) continue;
            var rect = cut.TransformedBounds(matrices[p.Id]);
            if (rect.Position.X < -.001f || rect.Position.Y < -.001f
                || rect.End.X > document.Width + .001f || rect.End.Y > document.Height + .001f) return p.Name;
        }
        return null;
    }

    internal static RigRaster Render(RigDocument document, RigLayers layers, IReadOnlyDictionary<string, PartTransform>? transforms = null)
    {
        var matrices = document.Matrices(transforms);
        if (Clipped(document, layers, transforms, matrices) is { } name)
            throw new InvalidDataException($"“{name}” passa do canvas. Ajuste posição ou escala antes de exportar.");
        int width = document.Width, height = document.Height;
        var rgba = layers.Base is { } rest ? Materialize(rest, width, height).Rgba : new byte[width * height * 4];
        bool restPose = layers.OriginalParts is not null && RigJointPlanner.CoveredInRestPose(document, transforms);
        foreach (var p in document.Parts)
        {
            var t = transforms is null ? p.Transform : transforms.GetValueOrDefault(p.Id) ?? p.Rest;
            if (!p.Visible || t.Opacity <= 0 || !layers.Parts.TryGetValue(p.Id, out var cut)) continue;
            if (restPose && layers.OriginalParts!.TryGetValue(p.Id, out var original)) cut = original;
            var matrix = matrices[p.Id];
            var inverse = matrix.AffineInverse();
            var rect = cut.TransformedBounds(matrix);
            for (int y = Math.Max(0, (int)MathF.Floor(rect.Position.Y)); y < Math.Min(height, (int)MathF.Ceiling(rect.End.Y)); y++)
            for (int x = Math.Max(0, (int)MathF.Floor(rect.Position.X)); x < Math.Min(width, (int)MathF.Ceiling(rect.End.X)); x++)
            {
                var at = inverse * new Vector2(x + .5f, y + .5f) - (Vector2)cut.Bounds.Position;
                int sx = (int)MathF.Floor(at.X), sy = (int)MathF.Floor(at.Y);
                if (sx < 0 || sy < 0 || sx >= cut.Raster.Width || sy >= cut.Raster.Height) continue;
                int from = (sy * cut.Raster.Width + sx) * 4;
                int to = (y * width + x) * 4;
                byte[] src = cut.Raster.Rgba;
                BlendPixel(rgba, to, src, from, (int)MathF.Round(src[from + 3] * t.Opacity));
            }
        }
        return new(width, height, rgba);
    }

    internal static RigRaster Overlay(RigRaster before, RigRaster layer)
    {
        if (before.Size != layer.Size) throw new InvalidDataException("A camada de reparo precisa usar o canvas do rig.");
        var rgba = (byte[])before.Rgba.Clone();
        for (int i = 0; i < rgba.Length; i += 4) BlendPixel(rgba, i, layer.Rgba, i, layer.Rgba[i + 3]);
        return before with { Rgba = rgba };
    }

    private static void BlendPixel(byte[] rgba, int to, byte[] src, int from, int a)
    {
        if (a == 0) return;
        int dest = (rgba[to + 3] * (255 - a) + 127) / 255;
        int alpha = a + dest;
        for (int c = 0; c < 3; c++) rgba[to + c] = (byte)((src[from + c] * a + rgba[to + c] * dest + alpha / 2) / alpha);
        rgba[to + 3] = (byte)alpha;
    }
}
