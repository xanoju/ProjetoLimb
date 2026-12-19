using Godot;
using Threadbound.Presentation;

namespace Threadbound.Cinematics;

public sealed record CutInBandCue(
    bool Player,
    string Fighter,
    string Move,
    Color Accent,
    Texture2D Portrait,
    Vector2 Eyes,
    float CropWidth,
    bool LooksLeft);

/// <summary>
/// Shared Clash Victory Cut-in renderer used identically by DuelView and CharacterStudio live preview.
/// </summary>
public static class CutInBandRenderer
{
    public const float DurationSeconds = 0.46f;

    public static Color AccentFor(string? id, CharacterThemeColor theme)
    {
        if (theme.IsExplicit) return new Color(theme.Hex);
        return id switch
        {
            "brawler_robot" => new Color("ff6534"),
            "paladino_duelo" => new Color("32ceff"),
            _ => new Color(theme.Hex)
        };
    }

    // Called when preparing the fighter or opening the sheet, never during a Clash or a drag.
    public static CharacterCutInSettings FramePortrait(CharacterCutInSettings settings, Texture2D? portrait)
    {
        if (!settings.AutoFocus || settings.IsExplicit || !settings.Enabled || portrait is null) return settings;
        using var image = portrait.GetImage();
        if (image is null || image.IsEmpty() || (image.IsCompressed() && image.Decompress() != Error.Ok)) return settings;
        if (image.GetFormat() != Image.Format.Rgba8) image.Convert(Image.Format.Rgba8);
        float scale = Math.Min(256f / image.GetWidth(), 384f / image.GetHeight());
        if (scale < 1f)
            image.Resize(Math.Max(1, Mathf.RoundToInt(image.GetWidth() * scale)),
                Math.Max(1, Mathf.RoundToInt(image.GetHeight() * scale)), Image.Interpolation.Trilinear);
        if (CutInFocus.Estimate(image.GetData(), image.GetWidth(), image.GetHeight()) is not { } focus) return settings;
        return settings with { FocusX = focus.X, FocusY = focus.Y, CropWidth = focus.Width };
    }

    public static void Draw(
        CanvasItem surface,
        Vector2 viewportSize,
        CutInBandCue cue,
        float cutInAge,
        bool reducedMotion,
        bool dimBackdrop = true,
        float verticalCenter = 674f)
    {
        var space = IAPunkHudSpace.Fit(viewportSize);
        if (space.Scale <= 0f) return;

        float enter = Mathf.SmoothStep(0.033f, 0.108f, cutInAge);
        float exit = Mathf.SmoothStep(0.355f, DurationSeconds, cutInAge);
        float a = enter * (1f - exit);
        if (a < 0.002f) return;

        surface.DrawSetTransform(Vector2.Zero);
        if (dimBackdrop)
            surface.DrawRect(new Rect2(Vector2.Zero, viewportSize), new Color("070917", a * (reducedMotion ? 0.18f : 0.48f)));

        IAPunkBattleArt.At(surface, space);
        DrawBandAtVirtualSpace(surface, cue, cutInAge, reducedMotion, a, enter, exit, verticalCenter);
        surface.DrawSetTransform(Vector2.Zero);
    }

    public static void DrawInBox(
        CanvasItem surface,
        Vector2 boxSize,
        CutInBandCue cue,
        float cutInAge = 0.22f,
        bool reducedMotion = false)
    {
        if (boxSize.X <= 4f || boxSize.Y <= 4f) return;
        float scale = MathF.Min(boxSize.X / 1672f, boxSize.Y / 260f);
        Vector2 origin = new(
            (boxSize.X - 1672f * scale) * 0.5f,
            (boxSize.Y - 260f * scale) * 0.5f);
        surface.DrawSetTransform(origin, 0f, new Vector2(scale, scale));
        DrawBandAtVirtualSpace(surface, cue, cutInAge, reducedMotion, a: 1f, enter: 1f, exit: 0f, center: 130f);
        surface.DrawSetTransform(Vector2.Zero);
    }

    private static void DrawBandAtVirtualSpace(
        CanvasItem surface,
        CutInBandCue cue,
        float cutInAge,
        bool reducedMotion,
        float a,
        float enter,
        float exit,
        float center)
    {
        float travel = reducedMotion ? 0f : -290f * (1f - enter) + 380f * exit;
        float half = reducedMotion ? 95f : 95f * a;
        float top = center - half;
        float bottom = center + half;
        float X(float x) => cue.Player ? x : 1672f - x;
        Vector2 P(float x, float y) => new(X(x), y);

        Color tint = new(cue.Accent, a);
        Color ink = new("0b0e18", a);
        Color ivory = new("fff3d6", a);

        void Stroke(float x1, float y1, float x2, float y2, Color c, float w) =>
            surface.DrawLine(P(x1, y1), P(x2, y2), c, w, true);

        surface.DrawRect(new Rect2(0, top - 9f, 1672f, 2f * half + 18f), ink);
        float split = 1000f + travel;
        ReadOnlySpan<Vector2> band = [P(0, top), P(split + 63f, top), P(split - 63f, bottom), P(0, bottom)];

        // Map diagonal aperture into portrait space at uniform scale, honoring left/right facing.
        float zoom = reducedMotion ? 1f : 1.045f - 0.18f * cutInAge;
        float u = cue.CropWidth * zoom / 1000f;
        float v = u * cue.Portrait.GetWidth() / Math.Max(1f, cue.Portrait.GetHeight());
        if (cue.LooksLeft) u = -u;

        Vector2 Uv(float x, float y) => cue.Eyes + new Vector2((x - 520f - travel * 0.54f) * u, (y - center) * v);
        ReadOnlySpan<Vector2> uv = [Uv(0, top), Uv(split + 63f, top), Uv(split - 63f, bottom), Uv(0, bottom)];
        surface.DrawPolygon(band, [new Color(Colors.White, a)], uv, cue.Portrait);
        surface.DrawPolygon(band,
            [new Color(ink, 0.46f * a), new Color(ink, 0.18f * a), new Color(ink, 0.08f * a), new Color(ink, 0.22f * a)],
            ReadOnlySpan<Vector2>.Empty, null);

        ReadOnlySpan<Vector2> edge = [P(split - 188f, top), band[1], band[2], P(split - 314f, bottom)];
        surface.DrawPolygon(edge,
            [Colors.Transparent, new Color(ink, 0.95f * a), new Color(ink, 0.84f * a), Colors.Transparent],
            ReadOnlySpan<Vector2>.Empty, null);

        ReadOnlySpan<Vector2> plate = [P(split + 63f, top), P(1672f, top), P(1672f, bottom), P(split - 63f, bottom)];
        surface.DrawPolygon(plate,
            [new Color(tint, 0.32f * a), ink, ink, new Color(tint, 0.11f * a)],
            ReadOnlySpan<Vector2>.Empty, null);

        for (int i = 0; i < 16; i++)
        {
            float y = top + (i * 0.38197f % 1f) * 2f * half;
            float x = (i * 74f + (reducedMotion ? 0f : 1040f * cutInAge)) % 390f - 192f;
            Stroke(x, y, x + 88f + 26f * (i % 6), y, new Color(i % 3 == 0 ? ivory : tint, a * 0.54f), 1f + i % 3);
        }

        Stroke(0, top - 3f, 1672f, top - 3f, tint, 6f);
        Stroke(0, bottom + 3f, 1672f, bottom + 3f, tint, 6f);
        Stroke(0, top, split + 63f, top, ivory, 2f);
        Stroke(split - 63f, bottom, 1672f, bottom, ivory, 2f);
        Stroke(split + 63f, top, split - 63f, bottom, ink, 20f);
        Stroke(split + 63f, top, split - 63f, bottom, tint, 10f);
        Stroke(split + 81f, top, split - 45f, bottom, tint, 3f);

        float label = 1080f + travel * 0.4f;
        var align = cue.Player ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        float left = cue.Player ? label : 1672f - label - 516f;
        if (a > 0.78f)
        {
            float textFade = Mathf.SmoothStep(0.78f, 1f, a);
            IAPunkBattleArt.Text(surface, cue.Fighter, new(left, center - 71f, 516f, 43f), 35,
                new Color(cue.Accent.Lerp(Colors.White, 0.4f), textFade), align);

            string moveText = string.IsNullOrWhiteSpace(cue.Move) ? "CLASH!" : cue.Move;
            int moveSize = Math.Clamp((int)MathF.Round(91f * 7.5f / MathF.Max(7.5f, moveText.Length)), 42, 91);
            IAPunkBattleArt.Text(surface, moveText, new(left, center - 38f + (91f - moveSize) * 0.42f, 516f, 102f), moveSize,
                new Color(ivory, textFade), align);

            for (int i = 0; i < 6; i++)
                Stroke(label + i * 17f, center + 58f, label + i * 17f - 8f, center + 70f, tint, 9f);
        }
    }
}
