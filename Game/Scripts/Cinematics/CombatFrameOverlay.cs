using Godot;
using Threadbound.Presentation;

/// <summary>
/// Dynamic Limbus-style Split-Screen / Mosaic combat overlay shader controller.
/// Shared by DuelView (CanvasLayer 10) and CombatManagerView previews (embedded 16:9 + fullscreen).
/// - Smooth top/bottom subtle gradient blur (no opaque black bars) keeping the combat center razor sharp
/// - Action-driven cut angles: horizontal on advance, diagonal toward defender on guard/block,
///   and fast diagonal sweep toward target on attack impact
/// - Configurable speed, transparency, density, presets, and transition blend
/// </summary>
public partial class CombatFrameOverlay : CanvasLayer
{
    private ColorRect rect = null!;
    private ShaderMaterial material = null!;
    private Tween? cropTween;
    private Tween? pulseTween;
    private Tween? angleTween;
    private Tween? sweepTween;

    public CombatMosaicSettings Settings { get; set; } = new();
    public CombatMosaicActionKind CurrentAction { get; private set; } = CombatMosaicActionKind.Idle;
    public bool CurrentActorIsPlayer { get; private set; } = true;

    public float CurrentMarginPx { get; private set; }
    public float CurrentGlow { get; private set; }
    public Vector2 CurrentOffset { get; private set; }
    public int ImpactPulseCount { get; private set; }
    public float ActiveBlend { get; private set; }
    public float CurrentTopSlope { get; private set; }
    public float CurrentBottomSlope { get; private set; }
    public float CurrentSweep { get; private set; }
    public float FlowPhase { get; private set; }

    private float flowDirection = 1f;
    private float actionSpeedMult = 1f;
    private float sweepDirection = 1f;
    private Color currentLineColor = new("e8d7ae");
    private Color? playerThemeColor, enemyThemeColor;
    private Rect2? stageClipBounds;
    private Vector2 lastViewportSize = new(-1f, -1f);
    private Rect2? lastStageBounds;
    private bool hasCachedViewportLayout;

    public bool IsTransitioning =>
        (cropTween?.IsValid() == true && cropTween.IsRunning()) ||
        (angleTween?.IsValid() == true && angleTween.IsRunning()) ||
        (sweepTween?.IsValid() == true && sweepTween.IsRunning()) ||
        (pulseTween?.IsValid() == true && pulseTween.IsRunning());

    private Vector4 previousFocus = new(.5f, .5f, 0f, 1f);
    private float previousFade = 1f;
    public void SetCombatFocus(Vector2 point, float energy, float direction, float fade)
    {
        if (material is null) return;
        if (previousFade != fade)
        {
            material.SetShaderParameter("stage_fade", fade);
            previousFade = fade;
        }
        Vector2 uv = new(.5f, .5f);
        if (energy > .001f && stageClipBounds is { Size.X: > 1, Size.Y: > 1 } bounds)
            uv = ((point - bounds.Position) / bounds.Size).Clamp(Vector2.Zero, Vector2.One);
        Vector4 focus = new(uv.X, uv.Y, energy, direction);
        if (focus == previousFocus) return;
        material.SetShaderParameter("contact_focus", focus);
        previousFocus = focus;
    }

    public void SetStageBounds(Rect2? bounds)
    {
        if (stageClipBounds == bounds) return;
        stageClipBounds = bounds;
        UpdateViewportUniform(force: true);
        PushMosaicUniforms();
    }

    private Vector4 ComputeOverlayRect(Vector2 vpSize)
    {
        if (stageClipBounds is { Size.X: > 1f, Size.Y: > 1f } b && vpSize.X > 1f && vpSize.Y > 1f)
            return new Vector4(b.Position.X / vpSize.X, b.Position.Y / vpSize.Y, b.End.X / vpSize.X, b.End.Y / vpSize.Y);
        return new Vector4(0f, 0f, 1f, 1f);
    }

    public override void _Ready()
    {
        Layer = 10;
        Name = "CombatFrameOverlay";

        rect = new ColorRect
        {
            Name = "FrameShaderRect",
            Color = Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        var shader = GD.Load<Shader>("res://Shaders/CombatFrameOverlay.gdshader");
        material = new ShaderMaterial { Shader = shader };
        rect.Material = material;
        AddChild(rect);

        UpdateViewportUniform();
        ApplyAllUniforms(0f, 0f, Vector2.Zero, 2.5f, 0f);
    }

    public override void _Process(double delta)
    {
        UpdateViewportUniform();
        if ((ActiveBlend > 0.001f || CurrentSweep > 0.001f) && MathF.Abs(Settings.LineSpeed * actionSpeedMult) > 0.0001f)
        {
            float dt = (float)Math.Max(0.0, delta);
            float dir = flowDirection == 0f ? 1f : flowDirection;
            FlowPhase += dir * Settings.LineSpeed * actionSpeedMult * dt;
            if (FlowPhase > 10000f || FlowPhase < -10000f) FlowPhase %= 100f;
            material?.SetShaderParameter("flow_phase", FlowPhase);
        }
    }

    /// <summary>
    /// Creates an isolated ShaderMaterial + ColorRect driven by the exact same Mosaic shader
    /// for embedded 16:9 previews inside CombatManagerView.
    /// </summary>
    public static (ColorRect Rect, ShaderMaterial Material) CreatePreviewLayer()
    {
        var shader = GD.Load<Shader>("res://Shaders/CombatFrameOverlay.gdshader");
        var mat = new ShaderMaterial { Shader = shader };
        var r = new ColorRect
        {
            Name = "CombatMosaicPreviewRect",
            Color = Colors.White,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            Material = mat
        };
        r.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        return (r, mat);
    }

    public static void PushMosaicStateToMaterial(
        ShaderMaterial? mat,
        CombatMosaicSettings settings,
        Vector2 viewportSize,
        Vector4 overlayRectNormalized,
        float activeBlend,
        float topSlope,
        float bottomSlope,
        float flowPhase,
        float sweep,
        float sweepDir,
        float glow,
        Vector2 offset,
        Color lineColor,
        Color? impactColorOverride = null)
    {
        if (mat is null) return;
        mat.SetShaderParameter("viewport_size", viewportSize);
        mat.SetShaderParameter("overlay_rect", overlayRectNormalized);
        mat.SetShaderParameter("mosaic_blend", settings.Enabled ? activeBlend : 0f);
        mat.SetShaderParameter("mosaic_style", CombatMosaicSettings.ResolveStyleIndex(settings.Preset));
        mat.SetShaderParameter("zone_ratio", settings.ZoneHeightRatio);
        mat.SetShaderParameter("edge_softness", settings.EdgeSoftness);
        mat.SetShaderParameter("blur_strength", settings.BlurStrength);
        mat.SetShaderParameter("dark_tint", settings.DarkTintOpacity);
        mat.SetShaderParameter("dark_base_opacity", settings.DarkBaseOpacity);
        mat.SetShaderParameter("dark_base_width", settings.DarkBaseWidth);
        mat.SetShaderParameter("top_slope", topSlope);
        mat.SetShaderParameter("bottom_slope", bottomSlope);
        mat.SetShaderParameter("flow_phase", flowPhase);
        mat.SetShaderParameter("line_opacity", settings.LineOpacity);
        mat.SetShaderParameter("mosaic_density", settings.MosaicDensity);
        mat.SetShaderParameter("action_sweep", sweep * settings.SweepStrength);
        mat.SetShaderParameter("sweep_dir", sweepDir);
        mat.SetShaderParameter("border_glow", glow);
        mat.SetShaderParameter("frame_offset", offset);
        mat.SetShaderParameter("border_color", lineColor);
        mat.SetShaderParameter("impact_glow_color", impactColorOverride ?? new Color(settings.ImpactColor));
    }

    private void UpdateViewportUniform(bool force = false)
    {
        if (material is null || GetViewport() is null) return;
        var size = GetViewport().GetVisibleRect().Size;
        if (size.X <= 1 || size.Y <= 1) return;
        if (!force && hasCachedViewportLayout && lastViewportSize == size && lastStageBounds == stageClipBounds)
            return;

        hasCachedViewportLayout = true;
        lastViewportSize = size;
        lastStageBounds = stageClipBounds;

        if (stageClipBounds is { Size.X: > 1f, Size.Y: > 1f } b)
        {
            rect.Position = b.Position;
            rect.Size = b.Size;
        }
        else
        {
            rect.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        }
        material.SetShaderParameter("viewport_size", size);
        material.SetShaderParameter("overlay_rect", ComputeOverlayRect(size));
    }

    private void PushMosaicUniforms()
    {
        if (material is null) return;
        var vpSize = GetViewport()?.GetVisibleRect().Size ?? new Vector2(1440f, 900f);
        if (stageClipBounds is { Size.X: > 1f, Size.Y: > 1f } b)
        {
            rect.Position = b.Position;
            rect.Size = b.Size;
        }
        Color? actorTheme = CurrentActorIsPlayer ? playerThemeColor : enemyThemeColor;
        Color? impactOverride = actorTheme is Color themed ? themed.Lerp(Colors.White, 0.30f) : null;
        PushMosaicStateToMaterial(
            material,
            Settings,
            vpSize,
            ComputeOverlayRect(vpSize),
            ActiveBlend,
            CurrentTopSlope,
            CurrentBottomSlope,
            FlowPhase,
            CurrentSweep,
            sweepDirection,
            CurrentGlow,
            CurrentOffset,
            currentLineColor,
            impactOverride);
    }

    private void ApplyAllUniforms(float cropPx, float sidePx, Vector2 offset, float thickness, float glow)
    {
        CurrentMarginPx = cropPx;
        CurrentOffset = offset;
        CurrentGlow = glow;
        if (material is null) return;
        material.SetShaderParameter("top_bottom_crop", cropPx);
        material.SetShaderParameter("side_crop", sidePx);
        material.SetShaderParameter("frame_offset", offset);
        material.SetShaderParameter("border_thickness", thickness);
        material.SetShaderParameter("border_glow", glow);
        PushMosaicUniforms();
    }

    public void SetActorThemeColors(Color? playerColor, Color? enemyColor)
    {
        playerThemeColor = playerColor;
        enemyThemeColor = enemyColor;
        PushMosaicUniforms();
    }

    public void SetMosaicSettings(CombatMosaicSettings? settings)
    {
        Settings = settings ?? new CombatMosaicSettings();
        PushMosaicUniforms();
    }

    public void SetActionPose(CombatMosaicActionKind action, bool actorIsPlayer, bool heavy = false, float transitionDuration = 0.14f)
    {
        CurrentAction = action;
        CurrentActorIsPlayer = actorIsPlayer;
        var target = Settings.ResolveTarget(action, actorIsPlayer, heavy);

        flowDirection = target.FlowDirection;
        actionSpeedMult = target.SpeedMultiplier;
        Color? actorTheme = actorIsPlayer ? playerThemeColor : enemyThemeColor;
        currentLineColor = actorTheme is Color themed
            ? (action == CombatMosaicActionKind.Defense ? themed.Lerp(Colors.White, 0.25f) : themed)
            : new Color(target.LineColorHex);
        sweepDirection = action == CombatMosaicActionKind.Defense
            ? (actorIsPlayer ? -1f : 1f)
            : (actorIsPlayer ? 1f : -1f);

        angleTween?.Kill();
        float startTop = CurrentTopSlope;
        float startBot = CurrentBottomSlope;
        float startBlend = ActiveBlend;
        float endBlend = action == CombatMosaicActionKind.Idle ? 0f : 1f;
        float dur = Math.Max(0.03f, transitionDuration);

        angleTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        angleTween.TweenMethod(Callable.From<float>(s => { CurrentTopSlope = s; PushMosaicUniforms(); }), startTop, target.TopSlope, dur);
        angleTween.TweenMethod(Callable.From<float>(s => { CurrentBottomSlope = s; PushMosaicUniforms(); }), startBot, target.BottomSlope, dur);
        angleTween.TweenMethod(Callable.From<float>(b => { ActiveBlend = b; PushMosaicUniforms(); }), startBlend, endBlend, dur);

        if (action == CombatMosaicActionKind.Impact || (action == CombatMosaicActionKind.Advance && heavy))
            TriggerSweep(heavy ? 0.26f : 0.20f);
        else if (action == CombatMosaicActionKind.Defense)
            TriggerSweep(0.18f, peak: 0.55f);
    }

    private void TriggerSweep(float duration, float peak = 1.0f)
    {
        sweepTween?.Kill();
        CurrentSweep = peak;
        PushMosaicUniforms();
        sweepTween = CreateTween().SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        sweepTween.TweenMethod(Callable.From<float>(v => { CurrentSweep = v; PushMosaicUniforms(); }), peak, 0f, Math.Max(0.05f, duration));
    }

    public void SetEngagement(float marginPx = 24f, float duration = 0.25f)
    {
        cropTween?.Kill();
        float startMargin = CurrentMarginPx;
        cropTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        cropTween.TweenMethod(Callable.From<float>(m =>
        {
            CurrentMarginPx = m;
            material.SetShaderParameter("top_bottom_crop", m);
            material.SetShaderParameter("side_crop", m * 0.35f);
        }), startMargin, marginPx, Math.Max(0.02f, duration));

        if (Settings.Enabled)
            SetActionPose(CombatMosaicActionKind.Advance, CurrentActorIsPlayer, heavy: false, transitionDuration: Math.Max(0.08f, duration));
    }

    public void PulseImpact(float marginPx, float directionSign, bool heavy = false)
    {
        ImpactPulseCount++;
        float dirSign = MathF.Sign(directionSign == 0 ? 1 : directionSign);
        float punchX = dirSign * (heavy ? 14f : 12f);
        var punchVec = new Vector2(punchX, heavy ? 4f : 2f);

        cropTween?.Kill();
        float startMargin = CurrentMarginPx;
        cropTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        cropTween.TweenMethod(Callable.From<float>(m =>
        {
            CurrentMarginPx = m;
            material.SetShaderParameter("top_bottom_crop", m);
            material.SetShaderParameter("side_crop", m * 0.35f);
        }), startMargin, marginPx, 0.12f);

        if (Settings.Enabled)
            SetActionPose(CombatMosaicActionKind.Impact, actorIsPlayer: dirSign >= 0f, heavy: heavy, transitionDuration: 0.09f);

        pulseTween?.Kill();
        CurrentOffset = punchVec;
        CurrentGlow = 1.0f;
        material.SetShaderParameter("frame_offset", punchVec);
        material.SetShaderParameter("border_thickness", heavy ? 5.5f : 4.2f);
        material.SetShaderParameter("border_glow", 1.0f);
        PushMosaicUniforms();

        pulseTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Expo).SetEase(Tween.EaseType.Out);
        pulseTween.TweenMethod(Callable.From<Vector2>(v =>
        {
            CurrentOffset = v;
            material.SetShaderParameter("frame_offset", v);
        }), punchVec, Vector2.Zero, 0.18f);
        pulseTween.TweenMethod(Callable.From<float>(g =>
        {
            CurrentGlow = g;
            material.SetShaderParameter("border_glow", g);
            PushMosaicUniforms();
        }), 1.0f, 0.0f, 0.22f);
        pulseTween.TweenMethod(Callable.From<float>(th =>
        {
            material.SetShaderParameter("border_thickness", th);
        }), heavy ? 5.5f : 4.2f, 2.5f, 0.22f);
    }

    public void ResetFrame(float duration = 0.30f)
    {
        CurrentAction = CombatMosaicActionKind.Idle;
        cropTween?.Kill();
        pulseTween?.Kill();
        angleTween?.Kill();
        sweepTween?.Kill();

        float startMargin = CurrentMarginPx;
        var startOffset = CurrentOffset;
        float startGlow = CurrentGlow;
        float startBlend = ActiveBlend;
        float startTop = CurrentTopSlope;
        float startBot = CurrentBottomSlope;
        float startSweep = CurrentSweep;
        float dur = Math.Max(0.02f, duration);

        cropTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
        cropTween.TweenMethod(Callable.From<float>(m =>
        {
            CurrentMarginPx = m;
            material.SetShaderParameter("top_bottom_crop", m);
            material.SetShaderParameter("side_crop", m * 0.35f);
        }), startMargin, 0f, dur);
        cropTween.TweenMethod(Callable.From<Vector2>(v =>
        {
            CurrentOffset = v;
            material.SetShaderParameter("frame_offset", v);
        }), startOffset, Vector2.Zero, dur);
        cropTween.TweenMethod(Callable.From<float>(g =>
        {
            CurrentGlow = g;
            material.SetShaderParameter("border_glow", g);
            material.SetShaderParameter("border_thickness", 2.5f);
        }), startGlow, 0f, dur);
        cropTween.TweenMethod(Callable.From<float>(b => { ActiveBlend = b; PushMosaicUniforms(); }), startBlend, 0f, dur);
        cropTween.TweenMethod(Callable.From<float>(s => { CurrentTopSlope = s; }), startTop, 0f, dur);
        cropTween.TweenMethod(Callable.From<float>(s => { CurrentBottomSlope = s; }), startBot, 0f, dur);
        cropTween.TweenMethod(Callable.From<float>(s => { CurrentSweep = s; }), startSweep, 0f, dur);
    }

    public void ResetImmediate()
    {
        CurrentAction = CombatMosaicActionKind.Idle;
        cropTween?.Kill();
        pulseTween?.Kill();
        angleTween?.Kill();
        sweepTween?.Kill();
        ActiveBlend = 0f;
        CurrentTopSlope = 0f;
        CurrentBottomSlope = 0f;
        CurrentSweep = 0f;
        ApplyAllUniforms(0f, 0f, Vector2.Zero, 2.5f, 0f);
    }
}
