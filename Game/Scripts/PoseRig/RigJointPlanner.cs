using Godot;

namespace Threadbound.PoseRig;

internal sealed record RigJointCandidate(RigPart Part, RigCutout? Visible, byte[]? Suggested, byte[]? Allowed, int Pixels, string Status)
{
    internal bool CanReview => Suggested is not null;
}

internal static class RigJointPlanner
{
    internal const byte OccluderAlpha = 248;

    internal static RigJointCandidate[] Analyze(RigDocument document, RigLayers visible, CancellationToken token)
    {
        var size = new Vector2I(document.Width, document.Height);
        var front = new byte[RigPixels.MaskBytes(size.X * size.Y)];
        var rest = document.Matrices(document.Parts.ToDictionary(p => p.Id, p => p.Rest));
        var output = new RigJointCandidate[document.Parts.Length];
        for (int i = document.Parts.Length - 1; i >= 0; i--)
        {
            token.ThrowIfCancellationRequested();
            var part = document.Parts[i];
            visible.Parts.TryGetValue(part.Id, out var cut);
            output[i] = (part, cut) switch
            {
                (_, null) => new(part, null, null, null, 0, "Sem pixels"),
                ({ CompletionAssetId: not null }, _) => new(part, cut, null, null, 0, "Completada"),
                ({ Locked: true }, _) => new(part, cut, null, null, 0, "Travada"),
                ({ Visible: false }, _) => new(part, cut, null, null, 0, "Oculta"),
                _ => Find(part, cut, rest[part.Id], size, front, token)
            };
            if (cut is not null && part.Visible && part.Rest.Opacity == 1 && (part.AssetId is null || part.ClaimsOriginal))
                AddOccluder(cut, rest[part.Id], size, front, token);
        }
        return output;
    }

    private static RigJointCandidate Find(RigPart part, RigCutout cut, Transform2D rest, Vector2I size, byte[] front, CancellationToken token)
    {
        int reach = Math.Max(2, (Math.Max(cut.Bounds.Size.X, cut.Bounds.Size.Y) + 3) / 4);
        var box = cut.Bounds.Grow(reach * 2).Intersection(new Rect2I(Vector2I.Zero, size));
        int width = box.Size.X, height = box.Size.Y;
        var distance = new ushort[width * height];
        Array.Fill(distance, ushort.MaxValue);
        var offset = cut.Bounds.Position - box.Position;
        for (int y = 0; y < cut.Raster.Height; y++)
        for (int x = 0; x < cut.Raster.Width; x++)
            if (cut.Raster.Rgba[(y * cut.Raster.Width + x) * 4 + 3] != 0)
                distance[(y + offset.Y) * width + x + offset.X] = 0;

        // City-block distance is computed on the isolated layer in its own coordinates.
        // The front stack is sampled in the shared rest pose, before any edits to the timeline.
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < width; x++)
            {
                int p = y * width + x;
                if (x > 0) distance[p] = (ushort)Math.Min(distance[p], distance[p - 1] + 1);
                if (y > 0) distance[p] = (ushort)Math.Min(distance[p], distance[p - width] + 1);
            }
        }
        byte[]? suggested = null, allowed = null;
        int count = 0;
        for (int y = height - 1; y >= 0; y--)
        {
            token.ThrowIfCancellationRequested();
            for (int x = width - 1; x >= 0; x--)
            {
                int p = y * width + x;
                if (x + 1 < width) distance[p] = (ushort)Math.Min(distance[p], distance[p + 1] + 1);
                if (y + 1 < height) distance[p] = (ushort)Math.Min(distance[p], distance[p + width] + 1);
                if (distance[p] == 0 || distance[p] > reach * 2) continue;
                int atX = x + box.Position.X, atY = y + box.Position.Y;
                Vector2 world = rest * new Vector2(atX + .5f, atY + .5f);
                int wx = Mathf.FloorToInt(world.X), wy = Mathf.FloorToInt(world.Y);
                if ((uint)wx >= (uint)size.X || (uint)wy >= (uint)size.Y || !RigPixels.Bit(front, wy * size.X + wx)) continue;
                allowed ??= new byte[front.Length];
                RigPixels.Bit(allowed, atY * size.X + atX, true);
                if (distance[p] > reach) continue;
                suggested ??= new byte[front.Length];
                RigPixels.Bit(suggested, atY * size.X + atX, true);
                count++;
            }
        }
        return suggested is null
            ? new(part, cut, null, null, 0, "Sem oclusão próxima")
            : new(part, cut, suggested, allowed, count, $"{count:N0} px sugeridos");
    }

    private static void AddOccluder(RigCutout cut, Transform2D matrix, Vector2I size, byte[] front, CancellationToken token)
    {
        var box = cut.TransformedBounds(matrix);
        var inverse = matrix.AffineInverse();
        int left = Math.Max(0, Mathf.FloorToInt(box.Position.X)), right = Math.Min(size.X, Mathf.CeilToInt(box.End.X));
        int top = Math.Max(0, Mathf.FloorToInt(box.Position.Y)), bottom = Math.Min(size.Y, Mathf.CeilToInt(box.End.Y));
        for (int y = top; y < bottom; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = left; x < right; x++)
            {
                Vector2 point = inverse * new Vector2(x + .5f, y + .5f) - (Vector2)cut.Bounds.Position;
                int sx = Mathf.FloorToInt(point.X), sy = Mathf.FloorToInt(point.Y);
                if ((uint)sx < (uint)cut.Raster.Width && (uint)sy < (uint)cut.Raster.Height
                    && cut.Raster.Rgba[(sy * cut.Raster.Width + sx) * 4 + 3] >= OccluderAlpha)
                    RigPixels.Bit(front, y * size.X + x, true);
            }
        }
    }

    internal static byte[] Weights(byte[] bits, int area)
    {
        var weights = new byte[area];
        for (int p = 0; p < area; p++)
            if (RigPixels.Bit(bits, p)) weights[p] = 255;
        return weights;
    }

    internal static bool CoveredInRestPose(RigDocument document, IReadOnlyDictionary<string, PartTransform>? pose) =>
        document.Parts.All(part =>
        {
            if (!part.Visible) return false;
            var active = pose is null ? part.Transform : pose.GetValueOrDefault(part.Id) ?? part.Rest;
            return active.Opacity == part.Rest.Opacity && active.Matrix.IsEqualApprox(part.Rest.Matrix);
        });
}
