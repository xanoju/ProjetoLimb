using Godot;
using System.Globalization;
using System.Text.Json.Nodes;
using Threadbound.Presentation;

namespace Threadbound.Lighting;

public static class LitNodeFactory
{
    private static GDScript? spriteScript;
    private static GDScript? pointScript;
    private static GDScript? lineScript;
    private static GDScript? spotScript;
    private static GDScript? directionalScript;
    private static GDScript? modulateScript;
    private static GDScript? postProcessScript;
    private static GDScript? postBloomScript;
    private static GDScript? postHalationScript;
    private static GDScript? postColorGradeScript;
    private static GDScript? postVignetteScript;

    private static GDScript LoadScript(ref GDScript? slot, string path) =>
        slot ??= GD.Load<GDScript>(path) ?? throw new InvalidOperationException("Lit script ausente: " + path);

    public static Sprite2D CreateSprite(int receiverMask = 1, bool selfShadow = false, float specularStrength = 0.40f, float specularK = 28f)
    {
        var script = LoadScript(ref spriteScript, "res://addons/lit/nodes/lit_sprite_2d.gd");
        var sprite = script.New().As<Sprite2D>() ?? throw new InvalidOperationException("Falha ao instanciar LitSprite2D.");
        sprite.Centered = false;
        sprite.Set("receiver_mask", receiverMask);
        sprite.Set("self_shadow", selfShadow);
        sprite.Set("specular_strength", specularStrength);
        sprite.Set("specular_k", specularK);
        return sprite;
    }

    public static void RefreshLightRanges(Sprite2D sprite)
    {
        if (GodotObject.IsInstanceValid(sprite) && sprite.IsInsideTree() && sprite.HasMethod("refresh_light_ranges"))
            sprite.Call("refresh_light_ranges");
    }

    public static Node2D CreateModulate(Color color, float energy = 1f)
    {
        var script = LoadScript(ref modulateScript, "res://addons/lit/nodes/lit_canvas_modulate.gd");
        var node = script.New().As<Node2D>() ?? throw new InvalidOperationException("Falha ao instanciar LitCanvasModulate.");
        node.Set("color", color);
        node.Set("ambient_energy", energy);
        return node;
    }

    public static void ConfigureModulate(Node2D modulate, Color color, float energy)
    {
        if (!GodotObject.IsInstanceValid(modulate)) return;
        modulate.Set("color", color);
        modulate.Set("ambient_energy", energy);
    }

    public static Node2D CreateDirectionalLight()
    {
        var script = LoadScript(ref directionalScript, "res://addons/lit/nodes/lit_directional_light_2d.gd");
        var node = script.New().As<Node2D>() ?? throw new InvalidOperationException("Falha ao instanciar LitDirectionalLight2D.");
        node.Set("blend_mode", 0);
        node.Set("shadow_algorithm", 1);
        node.Set("shadow_hardness", 0.5f);
        node.Set("source_angle", 6.0f);
        node.Set("shadow_reach", 4096.0f);
        node.Set("shadow_mask", 6);
        return node;
    }

    public static void ConfigureDirectionalLight(
        Node2D light,
        bool enabled,
        Color color,
        float energy,
        float angleDeg,
        float height,
        bool shadows,
        int lightMask = 7)
    {
        if (!GodotObject.IsInstanceValid(light)) return;
        light.Visible = enabled && energy > 0.001f;
        light.Set("enabled", light.Visible);
        light.LightMask = lightMask;
        light.Set("color", color);
        light.Set("energy", Math.Max(0f, energy));
        light.RotationDegrees = angleDeg;
        light.Set("height", Math.Clamp(height * 32f, 4f, 512f));
        light.Set("shadow_enabled", shadows);
    }

    public static Node2D CreateSkillLightNode(string type) => type switch
    {
        "line" => LoadScript(ref lineScript, "res://addons/lit/nodes/lit_line_light_2d.gd").New().As<Node2D>()!,
        "spot" => LoadScript(ref spotScript, "res://addons/lit/nodes/lit_spot_light_2d.gd").New().As<Node2D>()!,
        _ => LoadScript(ref pointScript, "res://addons/lit/nodes/lit_point_light_2d.gd").New().As<Node2D>()!
    };

    public static int MaskToBits(string mask, bool attackerIsPlayer) => mask switch
    {
        "fighters" => 6,
        "arena" => 1,
        "attacker" => attackerIsPlayer ? 2 : 4,
        "target" => attackerIsPlayer ? 4 : 2,
        _ => 7
    };

    public static Color ParseHex(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        try
        {
            string clean = hex.Trim();
            return Color.FromHtml(clean.StartsWith('#') ? clean : "#" + clean);
        }
        catch
        {
            return fallback;
        }
    }

    public static void ConfigureSkillLight(
        Node2D node,
        string type,
        JsonObject light,
        Vector2 worldPos,
        Vector2 worldEnd,
        float pixelToWorldScale,
        float energyMultiplier,
        bool globalShadowsEnabled,
        bool attackerIsPlayer,
        bool facingLeft)
    {
        if (!GodotObject.IsInstanceValid(node)) return;
        float scale = Math.Max(0.05f, pixelToWorldScale);
        float energy = (float)AnimationUsagePlan.Number(light, "energy", 2.0) * energyMultiplier;
        bool active = energy > 0.001f;

        node.Visible = active;
        node.Set("enabled", active);
        if (!active) return;

        string blend = light["blend"]?.ToString() ?? "add";
        string mask = light["mask"]?.ToString() ?? "all";
        bool shadows = globalShadowsEnabled && (light["shadows"]?.ToString() != "false");
        float softness = (float)AnimationUsagePlan.Number(light, "shadow_softness", 28.0);
        float radius = (float)AnimationUsagePlan.Number(light, "radius", 240.0);
        float height = (float)AnimationUsagePlan.Number(light, "height", 70.0);

        node.LightMask = MaskToBits(mask, attackerIsPlayer);
        node.Set("color", ParseHex(light["color"]?.ToString(), Colors.White));
        node.Set("energy", energy);
        node.Set("blend_mode", blend == "subtract" ? 1 : 0);
        node.Set("range", Math.Max(4f, radius * scale));
        node.Set("falloff", 1.0f);
        node.Set("height", Math.Max(2f, height * scale));
        node.Set("shadow_enabled", shadows);
        node.Set("shadow_algorithm", 1); // CONE_TRACED
        node.Set("shadow_hardness", 0.15f);
        node.Set("source_radius", Math.Clamp(softness * scale * 1.35f, 10f, 256f));
        // Ignore the attacker's own occluder so self-anchored skill flashes don't shoot an upward shadow chimney.
        node.Set("shadow_mask", attackerIsPlayer ? 4 : 2);

        if (type == "line")
        {
            Vector2 mid = (worldPos + worldEnd) * 0.5f;
            Vector2 delta = worldEnd - worldPos;
            float len = Math.Max(2f, delta.Length());
            node.GlobalPosition = mid;
            node.Rotation = delta.Angle();
            node.Set("length", len);
            node.Set("width", Math.Clamp(6f * scale, 2f, 28f));
            node.Set("glow", 0.85f);
        }
        else if (type == "spot")
        {
            node.GlobalPosition = worldPos;
            float deg = (float)AnimationUsagePlan.Number(light, "angle_deg", 0.0);
            float rad = Mathf.DegToRad(deg);
            if (facingLeft) rad = Mathf.Pi - rad;
            node.Rotation = rad;
            node.Set("spot_angle", Math.Clamp((float)AnimationUsagePlan.Number(light, "cone_deg", 42.0), 1f, 89f));
            node.Set("spot_softness", 0.5f);
        }
        else
        {
            node.GlobalPosition = worldPos;
        }
    }

    public static Color TemperatureTint(float temperature)
    {
        float t = Math.Clamp(temperature, -1f, 1f);
        if (t > 0.001f)
            return new Color(1.0f, 1.0f - t * 0.08f, 1.0f - t * 0.24f, 1.0f);
        if (t < -0.001f)
            return new Color(1.0f + t * 0.20f, 1.0f + t * 0.04f, 1.0f, 1.0f);
        return Colors.White;
    }

    public sealed class LitPostStack
    {
        public CanvasLayer Host { get; }
        public Node2D Bloom { get; }
        public Node2D Halation { get; }
        public Node2D ColorGrade { get; }
        public Node2D Vignette { get; }

        public LitPostStack(int baseLayer = 10)
        {
            var hostScript = LoadScript(ref postProcessScript, "res://addons/lit/nodes/lit_post_process.gd");
            Host = hostScript.New().As<CanvasLayer>() ?? throw new InvalidOperationException("Falha ao instanciar LitPostProcess.");
            Host.Name = "DuelLitPostProcess";
            Host.Layer = baseLayer;

            Bloom = LoadScript(ref postBloomScript, "res://addons/lit/nodes/post/lit_post_bloom.gd").New().As<Node2D>()!;
            Halation = LoadScript(ref postHalationScript, "res://addons/lit/nodes/post/lit_post_halation.gd").New().As<Node2D>()!;
            ColorGrade = LoadScript(ref postColorGradeScript, "res://addons/lit/nodes/post/lit_post_color_grade.gd").New().As<Node2D>()!;
            Vignette = LoadScript(ref postVignetteScript, "res://addons/lit/nodes/post/lit_post_vignette.gd").New().As<Node2D>()!;

            Host.Call("add_effect", Bloom);
            Host.Call("add_effect", Halation);
            Host.Call("add_effect", ColorGrade);
            Host.Call("add_effect", Vignette);
        }

        public void Sync(DuelLitAtmosphere a, float extraBloom = 0f)
        {
            if (!GodotObject.IsInstanceValid(Host)) return;
            Host.Visible = a.Enabled && a.PostEnabled;
            if (!Host.Visible) return;

            Bloom.Visible = a.BloomEnabled;
            if (a.BloomEnabled)
            {
                Bloom.Set("threshold", a.BloomThreshold);
                Bloom.Set("intensity", Math.Clamp(a.BloomIntensity + extraBloom, 0f, 4f));
                Bloom.Set("radius", Math.Clamp(a.BloomRadius * 6f, 0f, 8f));
            }

            Halation.Visible = a.HalationEnabled;
            if (a.HalationEnabled)
            {
                Halation.Set("threshold", Math.Clamp(a.BloomThreshold - 0.1f, 0f, 1f));
                Halation.Set("intensity", a.HalationIntensity);
                Halation.Set("radius", 4.5f);
            }

            ColorGrade.Visible = a.ColorGradeEnabled;
            if (a.ColorGradeEnabled)
            {
                ColorGrade.Set("exposure", a.Exposure);
                ColorGrade.Set("contrast", a.Contrast);
                ColorGrade.Set("saturation", a.Saturation);
                ColorGrade.Set("tint", TemperatureTint(a.Temperature));
            }

            Vignette.Visible = a.VignetteEnabled;
            if (a.VignetteEnabled)
            {
                Vignette.Set("strength", a.VignetteIntensity);
                Vignette.Set("softness", a.VignetteSoftness);
            }
        }
    }
}
