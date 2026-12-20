using Godot;

public partial class DuelView
{
    private const string SlashWipeEffectPath = "res://addons/pixelfx/fx/transitions/slash-wipe.gd";
    private const string PixelFxBakerPath = "res://addons/pixelfx/bake/baker.gd";

    private const int SlashWipePhase1Start = 1;
    private const int SlashWipePhase1End = 24;
    private const double SlashWipePhase1DurationSeconds = 0.50;

    private const int SlashWipePhase2Start = 25;
    private const int SlashWipePhase2End = 50;
    private const double SlashWipePhase2DurationSeconds = 0.62;

    private static (Texture2D Color, Texture2D? Light)[]? cachedSlashWipeFrames;

    public int SlashWipePhase1Count { get; private set; }
    public int SlashWipePhase2Count { get; private set; }
    public int SlashWipeActivePhase { get; private set; }
    public int SlashWipeCurrentFrame { get; private set; } = -1;

    private double slashWipeElapsed;
    private double slashWipeDuration;
    private int slashWipeStartFrame;
    private int slashWipeEndFrame;
    private bool dashCollisionSlashTriggered;

    private static (Image Color, Image? Light)[]? prebakedSlashWipe;
    private static readonly object slashWipeGate = new();

    /// <summary>
    /// CPU half of the slash-wipe bake (PixelFX GDScript bake + alpha clean-up). Touches no node or texture, so the
    /// battle loading screen runs it on a worker thread; the duel then only uploads the textures.
    /// </summary>
    internal static void PrebakeSlashWipe()
    {
        lock (slashWipeGate)
            if (prebakedSlashWipe is not null || cachedSlashWipeFrames is { Length: > 0 }) return;
        var images = BakeSlashWipeImages();
        lock (slashWipeGate) prebakedSlashWipe ??= images;
    }

    private static void EnsureSlashWipeFrames()
    {
        if (cachedSlashWipeFrames is { Length: > 0 } known && known.All(f => GodotObject.IsInstanceValid(f.Color)))
            return;

        (Image Color, Image? Light)[]? images;
        lock (slashWipeGate) { images = prebakedSlashWipe; prebakedSlashWipe = null; }
        images ??= BakeSlashWipeImages();
        if (images is null)
        {
            cachedSlashWipeFrames = [];
            return;
        }
        var result = new (Texture2D Color, Texture2D? Light)[images.Length];
        for (int i = 0; i < images.Length; i++)
        {
            result[i] = (ImageTexture.CreateFromImage(images[i].Color), images[i].Light is { } light ? ImageTexture.CreateFromImage(light) : null);
            images[i].Color.Dispose();
            images[i].Light?.Dispose();
        }
        cachedSlashWipeFrames = result;
    }

    private static (Image Color, Image? Light)[]? BakeSlashWipeImages()
    {
        var bakerScript = GD.Load<GDScript>(PixelFxBakerPath);
        var modScript = GD.Load<Script>(SlashWipeEffectPath);
        if (bakerScript is null || modScript is null)
        {
            GD.PushWarning("SlashWipe: script PixelFX não encontrado para bake.");
            return null;
        }

        // Preserve the cut at the edges, feather it out over the fighters.
        static void Feather(byte[] pixels, int width)
        {
            for (int x = 0; x < width; x++)
            {
                float edge = Mathf.SmoothStep(.12f, .80f, MathF.Abs((x + .5f) * 2f / width - 1f));
                float weight = .045f + .83f * edge;
                for (int p = 4 * x + 3; p < pixels.Length; p += width * 4)
                    pixels[p] = (byte)(pixels[p] * weight);
            }
        }

        var baked = bakerScript.Call("bake", modScript, new Godot.Collections.Dictionary(), "").AsGodotDictionary();
        var colors = baked["color"].AsGodotArray();
        var lights = baked["light"].AsGodotArray();
        int count = colors.Count;
        var result = new (Image Color, Image? Light)[count];

        for (int i = 0; i < count; i++)
        {
            var srcColor = colors[i].As<Image>();
            Image color;
            if (srcColor is not null && !srcColor.IsEmpty())
            {
                using var copy = (Image)srcColor.Duplicate();
                if (copy.GetFormat() != Image.Format.Rgba8)
                    copy.Convert(Image.Format.Rgba8);

                byte[] bytes = copy.GetData();
                // Strip the opaque #0b0a10 transition cover fill so only the white-hot slash smear, sparks, and rim edges remain transparent over the live duel.
                for (int p = 0; p + 3 < bytes.Length; p += 4)
                {
                    if (bytes[p + 3] == 0) continue;
                    int r = bytes[p], g = bytes[p + 1], b = bytes[p + 2];
                    if (Math.Abs(r - 11) <= 1 && Math.Abs(g - 10) <= 1 && Math.Abs(b - 16) <= 1)
                        bytes[p + 3] = 0;
                }
                Feather(bytes, copy.GetWidth());
                color = Image.CreateFromData(copy.GetWidth(), copy.GetHeight(), false, Image.Format.Rgba8, bytes);
            }
            else color = Image.CreateEmpty(320, 180, false, Image.Format.Rgba8);

            Image? lightImage = null;
            if (i < lights.Count && lights[i].VariantType == Variant.Type.Object && lights[i].As<Image>() is { } lightImg && !lightImg.IsEmpty())
            {
                lightImage = (Image)lightImg.Duplicate();
                if (lightImage.GetFormat() != Image.Format.Rgba8) lightImage.Convert(Image.Format.Rgba8);
                var bytes = lightImage.GetData();
                Feather(bytes, lightImage.GetWidth());
                lightImage.SetData(lightImage.GetWidth(), lightImage.GetHeight(), false, Image.Format.Rgba8, bytes);
            }

            result[i] = (color, lightImage);
        }
        return result;
    }

    private void StartSlashWipePhase(int phase, int startFrame, int endFrame, double durationSeconds)
    {
        if (IsToolPreview || ReducedMotion) return;
        EnsureSlashWipeFrames();
        if (cachedSlashWipeFrames is not { Length: > 0 } frames) return;

        int maxIdx = frames.Length - 1;
        slashWipeStartFrame = Math.Clamp(startFrame, 0, maxIdx);
        slashWipeEndFrame = Math.Clamp(endFrame, slashWipeStartFrame, maxIdx);
        slashWipeElapsed = 0;
        slashWipeDuration = Math.Max(0.05, durationSeconds);
        SlashWipeActivePhase = phase;
        SlashWipeCurrentFrame = slashWipeStartFrame;
    }

    private void TriggerSlashWipePhase1()
    {
        if (IsToolPreview || ReducedMotion) return;
        StartSlashWipePhase(1, SlashWipePhase1Start, SlashWipePhase1End, SlashWipePhase1DurationSeconds);
        if (SlashWipeActivePhase == 1)
            SlashWipePhase1Count++;
    }

    private void TriggerSlashWipePhase2()
    {
        if (IsToolPreview || ReducedMotion) return;
        StartSlashWipePhase(2, SlashWipePhase2Start, SlashWipePhase2End, SlashWipePhase2DurationSeconds);
        if (SlashWipeActivePhase == 2)
            SlashWipePhase2Count++;
    }

    private void TickSlashWipe(double delta)
    {
        if (paused) return;

        if (Busy && CinemaEnabled && cinema.Phase == "Dash")
        {
            if (!dashCollisionSlashTriggered && cinema.DashProgress >= ComputeDashCollideProgress())
            {
                dashCollisionSlashTriggered = true;
                TriggerSlashWipePhase2();
            }
        }
        else if (cinema.Phase != "Dash")
        {
            dashCollisionSlashTriggered = false;
        }

        if (SlashWipeActivePhase == 0) return;
        slashWipeElapsed += Math.Max(0, delta) * PlaybackSpeed / .5;
        if (slashWipeElapsed >= slashWipeDuration || cachedSlashWipeFrames is not { Length: > 0 } frames)
        {
            SlashWipeActivePhase = 0;
            SlashWipeCurrentFrame = -1;
            return;
        }

        int span = Math.Max(1, slashWipeEndFrame - slashWipeStartFrame + 1);
        double u = Math.Clamp(slashWipeElapsed / slashWipeDuration, 0.0, 0.999999);
        SlashWipeCurrentFrame = Math.Clamp(slashWipeStartFrame + (int)(u * span), 0, frames.Length - 1);
    }

    private void ResetSlashWipe()
    {
        SlashWipeActivePhase = 0;
        SlashWipeCurrentFrame = -1;
        slashWipeElapsed = 0;
        dashCollisionSlashTriggered = false;
    }

    private void DrawSlashWipeColorOn(CanvasItem surface)
    {
        if (SlashWipeActivePhase == 0 || SlashWipeCurrentFrame < 0 || cachedSlashWipeFrames is null) return;
        if (SlashWipeCurrentFrame >= cachedSlashWipeFrames.Length) return;
        var tex = cachedSlashWipeFrames[SlashWipeCurrentFrame].Color;
        if (!GodotObject.IsInstanceValid(tex)) return;
        surface.DrawSetTransform(Vector2.Zero);
        surface.DrawTextureRect(tex, new Rect2(Vector2.Zero, Size), false, Colors.White);
    }

    private void DrawSlashWipeLightOn(CanvasItem surface)
    {
        if (SlashWipeActivePhase == 0 || SlashWipeCurrentFrame < 0 || cachedSlashWipeFrames is null) return;
        if (SlashWipeCurrentFrame >= cachedSlashWipeFrames.Length) return;
        var tex = cachedSlashWipeFrames[SlashWipeCurrentFrame].Light;
        if (tex is null || !GodotObject.IsInstanceValid(tex)) return;
        surface.DrawSetTransform(Vector2.Zero);
        surface.DrawTextureRect(tex, new Rect2(Vector2.Zero, Size), false, new Color(1f, 1f, 1f, .68f));
    }
}
