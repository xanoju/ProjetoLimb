using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using Godot;
using Threadbound.Cinematics;
using Threadbound.Presentation;

namespace Threadbound.Loading;

/// <summary>
/// "Player VS Enemy" screen shown before a battle. Reads each fighter's <see cref="CharacterLoadManifest"/>,
/// decodes every listed PNG on worker threads into <see cref="SpriteMemoryCache"/>, then raises
/// <see cref="Finished"/> so the caller can build the duel from memory.
/// </summary>
internal sealed partial class BattleLoadingScreen : Control
{
    private const ulong MinVisibleMs = 700;

    public required string PlayerId { get; init; }
    public required string EnemyId { get; init; }
    public event Action? Finished;

    private readonly ConcurrentQueue<string> problems = new();
    private string[] fighters = [];
    private int[] totals = [], doneBy = [];
    private int done, total, effectWeight;
    private bool effectsReady;
    private Task? work;
    private ulong startedAt;
    private bool finished;

    public override void _Ready()
    {
        ulong setupStarted = Time.GetTicksMsec();
        Theme = IAPunkTheme.Shared;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        string gameRoot = ProjectSettings.GlobalizePath("res://");
        string library = ProjectSettings.GlobalizePath("res://CharacterLibrary");
        fighters = [PlayerId, EnemyId];

        var owners = new List<(string Resource, int Fighter)>();
        var modes = new string[fighters.Length];
        for (int i = 0; i < fighters.Length; i++)
        {
            modes[i] = "—";
            try
            {
                var manifest = CharacterLoadManifests.Ensure(library, fighters[i]);
                modes[i] = manifest.Mode;
                int missing = 0;
                foreach (var resource in manifest.Resources(gameRoot))
                {
                    if (!File.Exists(CharacterLoadManifest.ToDisk(resource, gameRoot))) { missing++; continue; }
                    if (!owners.Any(o => string.Equals(o.Resource, resource, StringComparison.OrdinalIgnoreCase)))
                        owners.Add((resource, i));
                }
                if (missing > 0)
                    GD.PushWarning($"Loading: {missing} imagem(ns) citadas em {fighters[i]} não existem no disco e foram puladas.");
            }
            catch (Exception ex)
            {
                GD.PushWarning($"Loading: sem lista de imagens para {fighters[i]} ({ex.Message}); o duelo carrega do disco.");
            }
        }
        totals = new int[fighters.Length];
        doneBy = new int[fighters.Length];
        foreach (var (_, fighter) in owners) totals[fighter]++;
        total = owners.Count;

        startedAt = Time.GetTicksMsec();
        BuildUi(library, modes);
        SpriteMemoryCache.Retain(owners.Select(o => o.Resource));
        GD.Print($"BATTLE_LOADING_START images={total} setup_ms={startedAt - setupStarted}");
        int workers = Math.Clamp(System.Environment.ProcessorCount - 1, 1, 6);
        var sprites = Task.Run(() => Parallel.ForEach(owners, new ParallelOptions { MaxDegreeOfParallelism = workers }, item =>
        {
            try { SpriteMemoryCache.Load(item.Resource); }
            catch (Exception ex) { problems.Enqueue($"{item.Resource}: {ex.Message}"); }
            Interlocked.Increment(ref doneBy[item.Fighter]);
            Interlocked.Increment(ref done);
        }));
        // Shared battle effect baked once per session (the slash-wipe transition). It is much slower than one
        // sprite, so it weighs a third of the sprites on the bar.
        effectWeight = Math.Max(1, total / 3);
        var effects = Task.Run(() =>
        {
            try { DuelView.PrebakeSlashWipe(); }
            catch (Exception ex) { problems.Enqueue("efeito de corte: " + ex.Message); }
            Volatile.Write(ref effectsReady, true);
        });
        work = Task.WhenAll(sprites, effects);
    }

    public override void _Process(double delta)
    {
        while (problems.TryDequeue(out var problem)) GD.PushWarning("Loading: " + problem);
        int current = Volatile.Read(ref done);
        bool fx = Volatile.Read(ref effectsReady);
        ring.Target = (current + (fx ? effectWeight : 0)) / (float)Math.Max(1, total + effectWeight);
        ulong elapsed = Time.GetTicksMsec() - startedAt;
        if (elapsed < 400) Layout();
        if (finished || work is not { IsCompleted: true } || elapsed < MinVisibleMs || !ring.Full) return;
        finished = true;
        if (work.IsFaulted) GD.PushWarning("Loading: " + work.Exception?.GetBaseException().Message);
        GD.Print($"BATTLE_LOADING_DONE images={total} cached={SpriteMemoryCache.Count} ms={elapsed}");
        Callable.From(() =>
        {
            ulong t = Time.GetTicksMsec();
            Finished?.Invoke();
            GD.Print($"BATTLE_LOADING_DUEL_BUILD_MS={Time.GetTicksMsec() - t} hits={SpriteMemoryCache.Hits} misses={SpriteMemoryCache.Misses}");
        }).CallDeferred();
    }

    private void BuildUi(string library, string[] modes)
    {
        // Same framing as the duel: the 1672x941 battle space fitted to the window, black bars outside it.
        var bars = new ColorRect { Color = Colors.Black, MouseFilter = MouseFilterEnum.Ignore };
        bars.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bars);
        frame = new Control { ClipContents = true, MouseFilter = MouseFilterEnum.Ignore };
        AddChild(frame);
        var bg = new ColorRect { Color = new Color("070917"), MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        frame.AddChild(bg);
        // Everything but the VS ring sits on a stage tilted like the reference sketch.
        stage = new Control { MouseFilter = MouseFilterEnum.Ignore, RotationDegrees = TiltDegrees };
        frame.AddChild(stage);
        // Same band as the Clash victory cut-in, with the fighter's name where the skill name goes.
        var enemyCue = Cue(library, fighters[1], player: false);
        var playerCue = Cue(library, fighters[0], player: true);
        // Battle wind (same shader as the fight's speed effects) rushes behind each fighter, toward the other one.
        enemyWind = new WindLayer(enemyCue?.Accent ?? IAPunkTheme.Cyan, direction: -1f) { MouseFilter = MouseFilterEnum.Ignore };
        playerWind = new WindLayer(playerCue?.Accent ?? IAPunkTheme.Cyan, direction: 1f) { MouseFilter = MouseFilterEnum.Ignore };
        enemyBand = new CutInBand { Cue = enemyCue, MouseFilter = MouseFilterEnum.Ignore };
        playerBand = new CutInBand { Cue = playerCue, MouseFilter = MouseFilterEnum.Ignore };
        stage.AddChild(enemyWind);
        stage.AddChild(playerWind);
        stage.AddChild(enemyBand);
        stage.AddChild(playerBand);
        ring = new ProgressRing { MouseFilter = MouseFilterEnum.Ignore };
        frame.AddChild(ring);
        Resized += Layout;
        Layout();
    }

    private const float TiltDegrees = 7f;
    private Control frame = null!, stage = null!;
    private WindLayer enemyWind = null!, playerWind = null!;
    private CutInBand enemyBand = null!, playerBand = null!;
    private ProgressRing ring = null!;

    private void Layout()
    {
        if (Size.X < 8 || Size.Y < 8) return;
        var bounds = IAPunkHudSpace.Fit(Size).Bounds;
        frame.Position = bounds.Position;
        frame.Size = bounds.Size;
        var area = bounds.Size;
        stage.Size = area;
        stage.PivotOffset = area / 2f;
        // Wider than the screen so the tilted ends never show; the cut-in keeps its 1672x260 proportions.
        float bandWidth = area.X * 1.14f;
        float bandHeight = bandWidth * 260f / 1672f;
        float ringSize = area.Y * 0.26f;
        float offset = bandHeight * 0.5f + ringSize * 0.42f;
        float left = (area.X - bandWidth) / 2f;
        float slide = Mathf.Ease(Math.Clamp((Time.GetTicksMsec() - startedAt) / 320f, 0f, 1f), 0.25f);
        float enemyY = area.Y / 2f - offset, playerY = area.Y / 2f + offset;
        enemyBand.Position = new Vector2(left + (1f - slide) * area.X * 0.45f, enemyY - bandHeight / 2f);
        playerBand.Position = new Vector2(left - (1f - slide) * area.X * 0.45f, playerY - bandHeight / 2f);
        enemyBand.Size = playerBand.Size = new Vector2(bandWidth, bandHeight);
        // The wind fills the outer 40% of its rect on each side, so a rect twice the band shows streaks above and below it.
        float windHeight = bandHeight * 2.1f;
        enemyWind.Size = playerWind.Size = new Vector2(bandWidth, windHeight);
        enemyWind.Position = new Vector2(left, enemyY - windHeight / 2f);
        playerWind.Position = new Vector2(left, playerY - windHeight / 2f);
        enemyWind.Modulate = playerWind.Modulate = new Color(1, 1, 1, slide);
        ring.Size = new Vector2(ringSize, ringSize);
        ring.Position = (area - ring.Size) / 2f;
        enemyBand.Age = playerBand.Age = 0.06f + 0.16f * slide;
        enemyBand.QueueRedraw();
        playerBand.QueueRedraw();
    }

    /// <summary>BattleDirectionalWind with the "Classic Wind" preset, tinted with the fighter's accent.</summary>
    private sealed partial class WindLayer : ColorRect
    {
        private readonly ShaderMaterial material;
        private float clock;

        public WindLayer(Color accent, float direction)
        {
            var preset = BattleWindLibrary.GetBuiltIn("classic_wind");
            material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Shaders/BattleDirectionalWind.gdshader") };
            material.SetShaderParameter("style_id", (int)preset.StyleId);
            material.SetShaderParameter("direction", direction);
            material.SetShaderParameter("speed", preset.Speed);
            material.SetShaderParameter("intensity", preset.Intensity);
            material.SetShaderParameter("density", preset.Density);
            material.SetShaderParameter("thickness", preset.Thickness);
            material.SetShaderParameter("length_scale", preset.Length);
            material.SetShaderParameter("curvature", 0f);
            material.SetShaderParameter("turbulence", preset.Turbulence);
            material.SetShaderParameter("primary_color", accent.Lerp(Colors.White, 0.55f));
            material.SetShaderParameter("secondary_color", accent);
            material.SetShaderParameter("opacity", 0.85f);
            material.SetShaderParameter("zone_ratio", 0.40f);
            material.SetShaderParameter("envelope_alpha", 1f);
            material.SetShaderParameter("seed_offset", (float)preset.Seed + (direction > 0 ? 0f : 5f));
            material.SetShaderParameter("duration_sec", 0f);
            material.SetShaderParameter("impact_delay", preset.ImpactDelay);
            Material = material;
            Color = Colors.White;
        }

        public override void _Process(double delta)
        {
            clock += (float)delta;
            material.SetShaderParameter("flow_time", clock);
        }
    }

    private static CutInBandCue? Cue(string library, string id, bool player)
    {
        string actor = player ? "player" : "enemy";
        JsonObject? sheet = null;
        try { sheet = CharacterLibrary.Read(library, id); } catch { /* name falls back to the id */ }
        var settings = CharacterCutInSettings.Read(sheet, actor);
        var portrait = LoadTexture(settings.ImagePath) ?? LoadTexture(PortraitPath(sheet));
        if (portrait is null) return null;
        settings = CutInBandRenderer.FramePortrait(settings, portrait);
        string name = (sheet?["name"]?.GetValue<string>() ?? id).ToUpperInvariant();
        return new CutInBandCue(player, "", name,
            CutInBandRenderer.AccentFor(id, CharacterThemeColor.Read(sheet, actor)), portrait,
            new Vector2(settings.FocusX, settings.FocusY), settings.CropWidth, settings.LooksLeft);
    }

    /// <summary>Same fallback as the duel: sheet portrait, else the first idle frame.</summary>
    private static string PortraitPath(JsonObject? sheet)
    {
        if (sheet is null) return "";
        if (sheet["portrait"]?.GetValue<string>() is { Length: > 0 } portrait) return portrait;
        string idleId = sheet["idle_animation"]?.GetValue<string>() ?? "idle";
        var animations = sheet["animations"]?.AsArray();
        var idle = animations?.FirstOrDefault(a => a?["id"]?.GetValue<string>() == idleId) ?? animations?.FirstOrDefault();
        return idle?["frames"]?[0]?["sprite"]?.GetValue<string>() ?? "";
    }

    private static Texture2D? LoadTexture(string resource)
    {
        if (string.IsNullOrWhiteSpace(resource)) return null;
        string path = resource.StartsWith("res://", StringComparison.Ordinal) ? ProjectSettings.GlobalizePath(resource) : resource;
        if (!File.Exists(path)) return null;
        using var image = Image.LoadFromFile(path);
        return image is null || image.IsEmpty() ? null : ImageTexture.CreateFromImage(image);
    }

    private sealed partial class CutInBand : Control
    {
        public CutInBandCue? Cue;
        public float Age = 0.2f;

        public override void _Draw()
        {
            if (Cue is not null) CutInBandRenderer.DrawInBox(this, Size, Cue, Age);
        }
    }

    /// <summary>Circular progress: track ring, filled arc from 12 o'clock and the percentage in the middle.</summary>
    private sealed partial class ProgressRing : Control
    {
        public float Target;
        private float shown;
        /// <summary>The ring has visibly reached 100% (so the screen never leaves while still showing less).</summary>
        public bool Full => shown >= 0.999f;

        public override void _Process(double delta)
        {
            shown = Mathf.MoveToward(shown, Target, (float)delta * (Target >= 1f ? 4f : 1.6f));
            QueueRedraw();
        }

        public override void _Draw()
        {
            var center = Size / 2f;
            float radius = MathF.Min(Size.X, Size.Y) / 2f - 10f;
            float width = MathF.Max(6f, radius * 0.13f);
            DrawCircle(center, radius + width * 0.9f, new Color("0b0e18"));
            DrawArc(center, radius, 0f, Mathf.Tau, 96, new Color(IAPunkTheme.Steel, 0.55f), width, true);
            float start = -Mathf.Pi / 2f;
            if (shown > 0.001f)
                DrawArc(center, radius, start, start + Mathf.Tau * shown, Math.Max(8, (int)(96 * shown)), IAPunkTheme.Cyan, width, true);
            float tip = start + Mathf.Tau * shown;
            DrawCircle(center + new Vector2(MathF.Cos(tip), MathF.Sin(tip)) * radius, width * 0.62f, IAPunkTheme.Paper);
            var font = IAPunkTheme.Title;
            void Centered(string text, int size, float y, Color color)
            {
                var measured = font.GetStringSize(text, HorizontalAlignment.Left, -1, size);
                DrawString(font, center + new Vector2(-measured.X / 2f, y), text, HorizontalAlignment.Left, -1, size, color);
            }
            int vs = Mathf.RoundToInt(radius * 0.72f);
            Centered("VS", vs, vs * 0.22f, IAPunkTheme.Bone);
            Centered($"{Mathf.RoundToInt(shown * 100f)}%", Mathf.RoundToInt(radius * 0.2f), radius * 0.62f, new Color(IAPunkTheme.Bone, 0.75f));
        }
    }
}
