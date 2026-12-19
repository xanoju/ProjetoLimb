using Godot;

public partial class CollisionVfxInstance : Node2D
{
    private readonly List<GpuParticles2D> particles = [];
    private readonly List<Tween> tweens = [];
    private float lifetime = 0.48f;
    private float age;
    private bool paused;

    public string Preset { get; init; } = "";

    internal void Track(GpuParticles2D p) => particles.Add(p);
    internal void Track(Tween t) => tweens.Add(t);
    internal void SetLifetime(float seconds) => lifetime = Math.Max(0.15f, seconds);

    public void SetPaused(bool value)
    {
        paused = value;
        foreach (var p in particles)
            if (IsInstanceValid(p)) p.SpeedScale = paused ? 0f : 1f;
        foreach (var t in tweens)
        {
            if (!IsInstanceValid(t)) continue;
            if (paused) t.Pause();
            else t.Play();
        }
    }

    public override void _Process(double delta)
    {
        if (paused) return;
        age += (float)delta;
        if (age >= lifetime) QueueFree();
    }
}

/// <summary>
/// 100% procedural Godot 4 collision VFX factory (zero external sprite dependencies):
/// - clash_spark_heavy: GPUParticles2D (OneShot, Explosiveness=1.0, Amount=18, 300-600px/s, strong damping)
///                      + 4-point ImpactFlash Polygon2D (0.2,2.5)->(3.0,0.0) in 0.09s
///                      + ShockwaveRing ColorRect with ShockwaveRing.gdshader in 0.15s
/// - impact_slash_crit: 3-point Bezier Line2D arc with tapered transparent ends (18px->0px in 0.12s)
///                      + critical spark burst + shockwave ring
/// </summary>
public static class CollisionVfxFactory
{
    private static ImageTexture? sparkTexture;
    private static Shader? shockwaveShader;

    private static ImageTexture SparkTexture()
    {
        if (sparkTexture is not null) return sparkTexture;
        const int w = 6, h = 28;
        var img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int y = 0; y < h; y++)
        {
            float ny = (y / (float)(h - 1)) * 2f - 1f;
            float along = MathF.Max(0f, 1f - ny * ny);
            for (int x = 0; x < w; x++)
            {
                float nx = (x / (float)(w - 1)) * 2f - 1f;
                float across = MathF.Max(0f, 1f - nx * nx);
                float alpha = MathF.Pow(along * across, 0.7f);
                img.SetPixel(x, y, new Color(1f, 0.96f, 0.85f, alpha));
            }
        }
        sparkTexture = ImageTexture.CreateFromImage(img);
        return sparkTexture;
    }

    private static Shader ShockwaveShader() =>
        shockwaveShader ??= GD.Load<Shader>("res://Shaders/ShockwaveRing.gdshader");

    public static CollisionVfxInstance Spawn(Node parent, string preset, Vector2 position, float directionSign = 1f)
    {
        var root = new CollisionVfxInstance
        {
            Name = $"Vfx_{preset}_{Time.GetTicksMsec()}",
            Position = position,
            Preset = preset,
            ZIndex = 40
        };
        parent.AddChild(root);

        if (preset == "impact_slash_crit")
        {
            AddImpactSlashArc(root, directionSign);
            AddImpactFlash(root, new Color(1f, 0.88f, 0.55f, 1f), 1.25f);
            AddSparkParticles(root, 22, new Color(1f, 0.72f, 0.28f, 1f));
            AddShockwaveRing(root, 260f, new Color(1f, 0.82f, 0.45f, 0.95f), 0.16f);
            root.SetLifetime(0.50f);
        }
        else
        {
            // Default: clash_spark_heavy
            AddSparkParticles(root, 18, new Color(1f, 0.85f, 0.42f, 1f));
            AddImpactFlash(root, new Color(1f, 0.96f, 0.82f, 1f), 1.0f);
            AddShockwaveRing(root, 210f, new Color(1f, 0.92f, 0.72f, 0.92f), 0.15f);
            root.SetLifetime(0.45f);
        }

        return root;
    }

    private static void AddSparkParticles(CollisionVfxInstance root, int amount, Color tint)
    {
        var mat = new ParticleProcessMaterial
        {
            ParticleFlagAlignY = true,
            Spread = 180f,
            Direction = new Vector3(1, 0, 0),
            InitialVelocityMin = 300f,
            InitialVelocityMax = 600f,
            Gravity = new Vector3(0, 120f, 0),
            DampingMin = 950f,
            DampingMax = 1450f,
            ScaleMin = 0.7f,
            ScaleMax = 1.35f,
            Color = tint
        };

        var grad = new Gradient();
        grad.SetColor(0, new Color(1f, 1f, 0.95f, 1f));
        grad.AddPoint(0.45f, tint);
        grad.SetColor(grad.GetPointCount() - 1, new Color(tint.R, tint.G * 0.45f, 0.1f, 0f));
        mat.ColorRamp = new GradientTexture1D { Gradient = grad };

        var gpu = new GpuParticles2D
        {
            Name = "ClashSparks",
            OneShot = true,
            Explosiveness = 1.0f,
            Amount = amount,
            Lifetime = 0.28,
            Texture = SparkTexture(),
            ProcessMaterial = mat,
            Emitting = true
        };
        root.AddChild(gpu);
        root.Track(gpu);
    }

    private static void AddImpactFlash(CollisionVfxInstance root, Color color, float sizeMul)
    {
        // 4-point star/diamond scaled (0.2, 2.5) -> (3.0, 0.0) in 0.09s
        float rOuter = 44f * sizeMul;
        float rInner = 9f * sizeMul;
        var poly = new Polygon2D
        {
            Name = "ImpactFlash",
            Color = color,
            Scale = new Vector2(0.2f, 2.5f),
            Polygon =
            [
                new Vector2(0, -rOuter),
                new Vector2(rInner, -rInner),
                new Vector2(rOuter, 0),
                new Vector2(rInner, rInner),
                new Vector2(0, rOuter),
                new Vector2(-rInner, rInner),
                new Vector2(-rOuter, 0),
                new Vector2(-rInner, -rInner)
            ]
        };
        root.AddChild(poly);

        var tw = root.CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(poly, "scale", new Vector2(3.0f, 0.0f), 0.09);
        tw.TweenProperty(poly, "modulate:a", 0.0f, 0.09);
        root.Track(tw);
    }

    private static void AddShockwaveRing(CollisionVfxInstance root, float diameter, Color color, float duration)
    {
        var mat = new ShaderMaterial { Shader = ShockwaveShader() };
        mat.SetShaderParameter("progress", 0.0f);
        mat.SetShaderParameter("ring_width", 0.09f);
        mat.SetShaderParameter("ring_color", color);

        var ring = new ColorRect
        {
            Name = "ShockwaveRing",
            Size = new Vector2(diameter, diameter),
            Position = new Vector2(-diameter * 0.5f, -diameter * 0.5f),
            Color = Colors.White,
            Material = mat,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        root.AddChild(ring);

        var tw = root.CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        tw.TweenMethod(Callable.From<float>(p => mat.SetShaderParameter("progress", p)), 0.0f, 1.0f, duration);
        root.Track(tw);
    }

    private static void AddImpactSlashArc(CollisionVfxInstance root, float directionSign)
    {
        float dir = directionSign >= 0 ? 1f : -1f;
        // 3-point quadratic Bezier arc
        var p0 = new Vector2(-95f * dir, -72f);
        var p1 = new Vector2(58f * dir, -12f);
        var p2 = new Vector2(-54f * dir, 82f);

        var line = new Line2D
        {
            Name = "ImpactSlashArc",
            Width = 18f,
            BeginCapMode = Line2D.LineCapMode.Round,
            EndCapMode = Line2D.LineCapMode.Round,
            JointMode = Line2D.LineJointMode.Round,
            Antialiased = true
        };

        var grad = new Gradient();
        grad.SetColor(0, new Color(1f, 0.65f, 0.20f, 0f));
        grad.AddPoint(0.5f, new Color(1f, 0.98f, 0.88f, 1f));
        grad.SetColor(grad.GetPointCount() - 1, new Color(1f, 0.45f, 0.15f, 0f));
        line.Gradient = grad;

        var widthCurve = new Curve();
        widthCurve.AddPoint(new Vector2(0f, 0.15f));
        widthCurve.AddPoint(new Vector2(0.5f, 1.0f));
        widthCurve.AddPoint(new Vector2(1f, 0.15f));
        line.WidthCurve = widthCurve;

        const int steps = 16;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float u = 1f - t;
            Vector2 pt = u * u * p0 + 2f * u * t * p1 + t * t * p2;
            line.AddPoint(pt);
        }
        root.AddChild(line);

        var tw = root.CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        tw.TweenProperty(line, "width", 0.0f, 0.12);
        tw.TweenProperty(line, "modulate:a", 0.0f, 0.12);
        root.Track(tw);
    }
}
