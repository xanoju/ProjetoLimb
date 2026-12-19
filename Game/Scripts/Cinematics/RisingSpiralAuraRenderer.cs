using Godot;

namespace Threadbound.Cinematics;

/// <summary>
/// Manages Godot ShaderMaterials and live 2-pass preview Controls for RisingSpiralAura.gdshader.
/// Layer 0 draws strictly behind a character sprite; Layer 1 draws in front of it.
/// </summary>
public static class RisingSpiralAuraRenderer
{
    public const string ShaderPath = "res://Shaders/RisingSpiralAura.gdshader";
    private static Shader? cachedShader;

    public static Shader? GetShader()
    {
        if (cachedShader is not null && GodotObject.IsInstanceValid(cachedShader))
            return cachedShader;
        cachedShader = ResourceLoader.Load<Shader>(ShaderPath);
        return cachedShader;
    }

    public static Color ComputeCoreColor(Color auraColor) =>
        auraColor.Lerp(Colors.White, 0.78f);

    public static ShaderMaterial CreateMaterial(Color auraColor, int layerPass = 2)
    {
        var mat = new ShaderMaterial();
        var shader = GetShader();
        if (shader is not null) mat.Shader = shader;
        SyncMaterial(mat, auraColor, timeSec: 0f, intensity: 1f, speed: 1f, envelope: 1f, layerPass: layerPass);
        return mat;
    }

    public static void SyncMaterial(
        ShaderMaterial? mat,
        Color auraColor,
        float timeSec,
        float intensity,
        float speed,
        float envelope,
        int layerPass,
        float ringY = 0.86f)
    {
        if (mat is null) return;
        mat.SetShaderParameter("aura_color", auraColor);
        mat.SetShaderParameter("core_color", ComputeCoreColor(auraColor));
        mat.SetShaderParameter("time_sec", timeSec);
        mat.SetShaderParameter("intensity", intensity);
        mat.SetShaderParameter("speed", speed);
        mat.SetShaderParameter("envelope", envelope);
        mat.SetShaderParameter("layer_pass", layerPass);
        mat.SetShaderParameter("ring_y", ringY);
    }
}

/// <summary>
/// Reusable self-animating 2-pass Rising Spiral Aura stage Control for Character Editor and VFX Studio.
/// Sandwiches the sprite between back (layer_pass=0) and front (layer_pass=1) spiral shaders.
/// </summary>
public partial class RisingSpiralAuraPreviewControl : Control
{
    private ColorRect backRect = null!, frontRect = null!, groundShadow = null!;
    private TextureRect spriteRect = null!;
    private ShaderMaterial? backMat, frontMat;
    private float elapsed;

    public Color AuraColor { get; set; } = new("22b8ff");
    public float Intensity { get; set; } = 1.0f;
    public float Speed { get; set; } = 1.0f;
    public bool AuraEnabled { get; set; } = true;
    public bool LockTime { get; set; }
    public int LayerPassOverride { get; set; } = -1; // -1 = normal 2-pass wrap, 0 = back only, 1 = front only
    public Texture2D? Sprite
    {
        get => spriteRect?.Texture;
        set
        {
            if (spriteRect is not null)
            {
                spriteRect.Texture = value;
                spriteRect.Visible = value is not null;
            }
        }
    }

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ClipContents = true;

        var floor = new ColorRect
        {
            Name = "AuraStageFloor",
            Color = new Color("0b0f17"),
            MouseFilter = MouseFilterEnum.Ignore
        };
        floor.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(floor);

        groundShadow = new ColorRect
        {
            Name = "AuraGroundShadow",
            Color = new Color(0.02f, 0.03f, 0.05f, 0.72f),
            MouseFilter = MouseFilterEnum.Ignore
        };
        AddChild(groundShadow);

        backMat = RisingSpiralAuraRenderer.CreateMaterial(AuraColor, layerPass: 0);
        backRect = new ColorRect
        {
            Name = "AuraBackPass",
            Color = Colors.White,
            Material = backMat,
            MouseFilter = MouseFilterEnum.Ignore
        };
        backRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(backRect);

        spriteRect = new TextureRect
        {
            Name = "AuraSpritePreview",
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
            Visible = false
        };
        AddChild(spriteRect);

        frontMat = RisingSpiralAuraRenderer.CreateMaterial(AuraColor, layerPass: 1);
        frontRect = new ColorRect
        {
            Name = "AuraFrontPass",
            Color = Colors.White,
            Material = frontMat,
            MouseFilter = MouseFilterEnum.Ignore
        };
        frontRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(frontRect);

        SyncVisuals();
    }

    public void AdvanceTime(float seconds)
    {
        elapsed += seconds;
        SyncVisuals();
    }

    public void SetElapsedTime(float seconds)
    {
        elapsed = seconds;
        SyncVisuals();
    }

    public override void _Process(double delta)
    {
        if (!IsVisibleInTree() || LockTime) return;
        elapsed += (float)delta;
        SyncVisuals();
    }

    public void SyncVisuals()
    {
        if (backRect is null || frontRect is null) return;

        float w = Math.Max(40f, Size.X);
        float h = Math.Max(40f, Size.Y);
        float ringY = h * 0.86f;

        if (groundShadow is not null)
        {
            groundShadow.Position = new Vector2(w * 0.24f, ringY - 6f);
            groundShadow.Size = new Vector2(w * 0.52f, 16f);
        }

        if (spriteRect is not null)
        {
            float padX = w * 0.14f;
            float spriteTop = h * 0.12f;
            float spriteH = Math.Max(24f, ringY - spriteTop + 6f);
            spriteRect.Position = new Vector2(padX, spriteTop);
            spriteRect.Size = new Vector2(Math.Max(24f, w - padX * 2f), spriteH);
        }

        bool showBack = AuraEnabled && LayerPassOverride != 1;
        bool showFront = AuraEnabled && LayerPassOverride != 0;
        backRect.Visible = showBack;
        frontRect.Visible = showFront;

        float env = AuraEnabled ? 1f : 0f;
        RisingSpiralAuraRenderer.SyncMaterial(backMat, AuraColor, elapsed, Intensity, Speed, env, layerPass: 0);
        RisingSpiralAuraRenderer.SyncMaterial(frontMat, AuraColor, elapsed, Intensity, Speed, env, layerPass: 1);
    }
}
