namespace Threadbound.Presentation;

/// <summary>Find paired eye details in a small RGBA portrait. No dependency on Godot or combat state.</summary>
public readonly record struct CutInFocus(float X, float Y, float Width)
{
    public static CutInFocus? Estimate(byte[] rgba, int width, int height)
    {
        if (width < 32 || height < 32 || rgba.Length < width * height * 4) return null;

        // One summed-area table lets us test eyelids of different sizes without resampling.
        int stride = width + 1;
        int[] integral = new int[stride * (height + 1)];
        int left = width, right = 0, top = height, bottom = 0;
        for (int y = 0; y < height; y++)
        {
            int row = 0;
            for (int x = 0; x < width; x++)
            {
                int i = 4 * (y * width + x);
                if (rgba[i + 3] >= 96)
                {
                    left = Math.Min(left, x);
                    right = Math.Max(right, x);
                    top = Math.Min(top, y);
                    bottom = Math.Max(bottom, y);
                }
                int luma = (54 * rgba[i] + 183 * rgba[i + 1] + 19 * rgba[i + 2]) >> 8;
                row += (luma - 128) * rgba[i + 3] / 255 + 128;
                integral[(y + 1) * stride + x + 1] = integral[y * stride + x + 1] + row;
            }
        }
        if (right - left < 20 || bottom - top < 20) return null;

        float Mean(int x, int y, int halfWidth, int halfHeight)
        {
            int x0 = x - halfWidth, x1 = x + halfWidth + 1;
            int y0 = (y - halfHeight) * stride, y1 = (y + halfHeight + 1) * stride;
            return (integral[y1 + x1] + integral[y0 + x0] - integral[y0 + x1] - integral[y1 + x0])
                / (float)((2 * halfWidth + 1) * (2 * halfHeight + 1));
        }

        float best = 0;
        float centerX = 0, centerY = 0;
        int separation = 0;
        bool luminousPair = false;
        int maxY = top + (int)((bottom - top) * .64f);
        int span = Math.Min(right - left, bottom - top);
        var score = new float[width * height];
        for (int gap = Math.Max(10, span / 17); gap <= span * .34f; gap += Math.Max(2, gap / 6))
        {
            int r = Math.Max(2, gap / 8);
            int minY = top + 3 * r;
            int limit = Math.Min(maxY, bottom - 3 * r);
            for (int y = minY; y < limit; y++)
            for (int x = left + 3 * r; x <= right - 3 * r; x++)
            {
                if (rgba[(y * width + x) * 4 + 3] < 128) { score[y * width + x] = 0; continue; }
                float lid = Mean(x, y - r, r, r / 3);
                float upper = Mean(x, y - 2 * r, r, r / 2);
                float eye = Mean(x, y, r, r / 2);
                float cheek = Mean(x, y + 2 * r, r, r / 2);
                float iris = Mean(x, y, r / 2, r / 2);
                float sides = (Mean(x - r, y, r / 2, r / 2) + Mean(x + r, y, r / 2, r / 2)) * .5f;
                // Both a dark iris under a lash and a luminous eye in a dark mask are valid.
                float lash = MathF.Min(upper - lid, eye - lid) + .35f * (cheek - lid) + .6f * (sides - iris);
                float luminous = MathF.Min(iris - sides, iris - cheek) + .5f * (iris - lid);
                score[y * width + x] = lash >= luminous ? lash : -luminous;
            }
            for (int y = minY; y < limit; y++)
            for (int x = left + 3 * r; x + gap <= right - 3 * r; x++)
            {
                float a = score[y * width + x];
                if (MathF.Abs(a) < 44) continue;
                for (int dy = -2 * r; dy <= 2 * r; dy++)
                {
                    if (y + dy < minY || y + dy >= limit) continue;
                    float b = score[(y + dy) * width + x + gap];
                    if (MathF.Abs(b) < 44 || a * b < 0) continue;
                    float cx = x + gap * .5f, cy = y + dy * .5f;
                    float dx = (cx - (left + right) * .5f) / (right - left);
                    float depth = (cy - top) / (bottom - top);
                    float alignment = 1f - .65f * MathF.Abs(dy) / gap - 1.7f * dx * dx - MathF.Abs(depth - .38f) * .85f;
                    // Tiny repeating marks in hair and costume details often resemble a pair.
                    alignment *= MathF.Min(1f, 10f * gap / span);
                    float pair = (.75f * MathF.Min(MathF.Abs(a), MathF.Abs(b)) + .25f * MathF.Max(MathF.Abs(a), MathF.Abs(b))) * alignment;
                    if (pair <= MathF.Max(59, best)) continue;
                    best = pair;
                    centerX = cx;
                    centerY = cy;
                    separation = gap;
                    luminousPair = a < 0;
                }
            }
        }
        if (separation == 0) return null;

        // A bright mask can outscore the eyes. Prefer a nearby cluster of saturated highlights.
        if (luminousPair)
        {
            int n = 0, sx = 0, sy = 0;
            for (int y = Math.Max(top, (int)centerY - separation / 2); y <= Math.Min(bottom, centerY + separation / 2); y++)
            for (int x = Math.Max(left, (int)centerX - separation); x <= Math.Min(right, centerX + separation); x++)
            {
                int p = (y * width + x) * 4;
                int hi = Math.Max(rgba[p], Math.Max(rgba[p + 1], rgba[p + 2]));
                int lo = Math.Min(rgba[p], Math.Min(rgba[p + 1], rgba[p + 2]));
                if (rgba[p + 3] < 128 || hi < 190 || hi - lo < 160) continue;
                sx += x;
                sy += y;
                n++;
            }
            if (n >= 3 && n <= separation * separation / 4)
            {
                centerX = (centerX + (float)sx / n) * .5f;
                centerY = (float)sy / n;
            }
        }
        float crop = Math.Clamp(separation * 3.85f / width, .20f, .92f);
        float fx = (centerX + .5f) / width;
        // Leave room for the diagonal aperture and its slight zoom-out.
        crop = Math.Min(crop, 1.7f * Math.Min(fx, 1f - fx));
        return new(fx, (centerY + .5f) / height, Math.Max(.15f, crop));
    }
}
