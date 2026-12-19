using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

public readonly record struct ActiveSkillLight(
    JsonObject Frame,
    int FrameIndex,
    JsonObject Light,
    double StartMs,
    double DurationMs,
    float IntensityFactor
);

public static class SkillLightDefinition
{
    public static readonly string[] SkillLightTypes = ["point", "line", "spot"];
    public static readonly string[] SkillLightBlends = ["add", "subtract"];
    public static readonly string[] SkillLightScopes = ["frame", "range"];
    public static readonly string[] SkillLightCurves = ["constant", "impact_pulse", "fade_in", "fade_out", "flash"];
    public static readonly string[] SkillLightMasks = ["all", "fighters", "attacker", "target", "arena"];
    public static readonly (string Id, string Label)[] Presets =
    [
        ("impact_flash", "Flash de Impacto"),
        ("neon_slash", "Corte Neon"),
        ("fire_ember", "Fogo / Brasa"),
        ("shadow_aura", "Aura Sombria"),
        ("spotlight", "Holofote / Spot")
    ];

    private static double N(JsonNode? n, string k, double fallback) => AnimationUsagePlan.Number(n, k, fallback);
    private static string S(JsonNode? n, string k, string fallback = "") => n?[k]?.ToString() ?? fallback;

    public static JsonObject Create(string presetOrType, double x, double y, double durationMs, double texW, double texH)
    {
        double w = Math.Max(1.0, texW);
        double h = Math.Max(1.0, texH);
        double cx = Math.Round(Math.Clamp(x, 0.0, w), 1);
        double cy = Math.Round(Math.Clamp(y, 0.0, h), 1);
        double dur = Math.Clamp(durationMs > 0 ? Math.Round(durationMs) : 120.0, 1.0, 120000.0);
        double slashSpan = Math.Clamp(Math.Min(w, h) * 0.18, 24.0, 240.0);

        string name = "Luz Pontual";
        string type = "point";
        string blend = "add";
        string scope = "frame";
        string curve = "constant";
        string mask = "all";
        string color = "#fff0cc";
        double energy = 2.6;
        double radius = 240.0;
        double height = 70.0;
        double bloomBoost = 0.35;
        bool shadows = true;
        double shadowSoftness = 28.0;
        double angleDeg = 0.0;
        double coneDeg = 42.0;
        double startX = cx;
        double startY = cy;
        double endX = Math.Round(Math.Clamp(cx + slashSpan, 0.0, w), 1);
        double endY = Math.Round(Math.Clamp(cy - slashSpan * 0.35, 0.0, h), 1);

        switch (presetOrType)
        {
            case "impact_flash":
                name = "Flash de Impacto";
                type = "point";
                blend = "add";
                scope = "frame";
                curve = "impact_pulse";
                color = "#ffd98a";
                energy = 3.4;
                radius = 260.0;
                height = 75.0;
                bloomBoost = 0.65;
                mask = "all";
                shadows = true;
                shadowSoftness = 32.0;
                break;

            case "neon_slash":
                name = "Corte Neon";
                type = "line";
                blend = "add";
                scope = "frame";
                curve = "flash";
                color = "#6cf0ff";
                energy = 3.0;
                radius = 190.0;
                height = 55.0;
                bloomBoost = 0.55;
                mask = "all";
                shadows = true;
                shadowSoftness = 24.0;
                startX = Math.Round(Math.Clamp(cx - slashSpan * 0.65, 0.0, w), 1);
                startY = Math.Round(Math.Clamp(cy + slashSpan * 0.35, 0.0, h), 1);
                endX = Math.Round(Math.Clamp(cx + slashSpan * 0.65, 0.0, w), 1);
                endY = Math.Round(Math.Clamp(cy - slashSpan * 0.35, 0.0, h), 1);
                break;

            case "fire_ember":
                name = "Fogo / Brasa";
                type = "point";
                blend = "add";
                scope = "range";
                curve = "fade_out";
                color = "#ff7a33";
                energy = 2.8;
                radius = 240.0;
                height = 60.0;
                bloomBoost = 0.50;
                mask = "all";
                shadows = true;
                shadowSoftness = 28.0;
                break;

            case "shadow_aura":
                name = "Aura Sombria";
                type = "point";
                blend = "subtract";
                scope = "range";
                curve = "constant";
                color = "#7d4dff";
                energy = 2.2;
                radius = 230.0;
                height = 90.0;
                bloomBoost = 0.0;
                mask = "all";
                shadows = false;
                shadowSoftness = 24.0;
                break;

            case "spotlight":
                name = "Holofote / Spot";
                type = "spot";
                blend = "add";
                scope = "frame";
                curve = "constant";
                color = "#fff2d6";
                energy = 3.0;
                radius = 340.0;
                height = 80.0;
                angleDeg = 15.0;
                coneDeg = 42.0;
                bloomBoost = 0.35;
                mask = "fighters";
                shadows = true;
                shadowSoftness = 30.0;
                break;

            case "line":
                name = "Feixe / Corte";
                type = "line";
                startX = Math.Round(Math.Clamp(cx - slashSpan * 0.65, 0.0, w), 1);
                startY = Math.Round(Math.Clamp(cy, 0.0, h), 1);
                endX = Math.Round(Math.Clamp(cx + slashSpan * 0.65, 0.0, w), 1);
                endY = Math.Round(Math.Clamp(cy, 0.0, h), 1);
                break;

            case "spot":
                name = "Spot Direcional";
                type = "spot";
                break;

            case "point":
            default:
                name = "Luz Pontual";
                type = "point";
                break;
        }

        return new JsonObject
        {
            ["id"] = "light_" + Guid.NewGuid().ToString("N")[..16],
            ["name"] = name,
            ["type"] = type,
            ["blend"] = blend,
            ["scope"] = scope,
            ["start_offset_ms"] = 0.0,
            ["duration_ms"] = dur,
            ["curve"] = curve,
            ["x"] = startX,
            ["y"] = startY,
            ["end_x"] = endX,
            ["end_y"] = endY,
            ["angle_deg"] = angleDeg,
            ["cone_deg"] = coneDeg,
            ["color"] = color,
            ["energy"] = energy,
            ["radius"] = radius,
            ["height"] = height,
            ["shadows"] = shadows,
            ["shadow_softness"] = shadowSoftness,
            ["mask"] = mask,
            ["bloom_boost"] = bloomBoost
        };
    }

    public static List<string> Validate(JsonNode light)
    {
        var errors = new List<string>();
        if (light is not JsonObject)
        {
            errors.Add("Luz de skill deve ser um objeto JSON.");
            return errors;
        }

        if (S(light, "id").Length == 0) errors.Add("Luz sem id.");
        if (!SkillLightTypes.Contains(S(light, "type", "point"))) errors.Add("Tipo de luz inválido: " + S(light, "type"));
        if (!SkillLightBlends.Contains(S(light, "blend", "add"))) errors.Add("Blend de luz inválido: " + S(light, "blend"));
        if (!SkillLightScopes.Contains(S(light, "scope", "frame"))) errors.Add("Escopo de luz inválido: " + S(light, "scope"));
        if (!SkillLightCurves.Contains(S(light, "curve", "constant"))) errors.Add("Curva de luz inválida: " + S(light, "curve"));
        if (!SkillLightMasks.Contains(S(light, "mask", "all"))) errors.Add("Máscara de luz inválida: " + S(light, "mask"));

        string hex = S(light, "color", "#ffffff").TrimStart('#');
        if ((hex.Length != 6 && hex.Length != 8) || !hex.All(Uri.IsHexDigit))
            errors.Add("Cor de luz inválida: " + S(light, "color"));

        bool InRange(string key, double min, double max, double fallback)
        {
            double v = N(light, key, fallback);
            return double.IsFinite(v) && v >= min && v <= max;
        }

        if (!InRange("x", -8192, 8192, 0) || !InRange("y", -8192, 8192, 0)
            || !InRange("end_x", -8192, 8192, 0) || !InRange("end_y", -8192, 8192, 0))
            errors.Add("Coordenadas de luz fora dos limites (-8192..8192).");

        if (!InRange("start_offset_ms", -120000, 120000, 0) || !InRange("duration_ms", 1, 120000, 120))
            errors.Add("Tempo/duração de luz inválido.");

        if (!InRange("energy", 0, 32, 1) || !InRange("radius", 1, 4096, 128) || !InRange("height", 0, 2048, 60))
            errors.Add("Energia, raio ou altura 3D da luz fora dos limites.");

        if (!InRange("angle_deg", -3600, 3600, 0) || !InRange("cone_deg", 1, 90, 42))
            errors.Add("Ângulo ou abertura do cone inválido.");

        if (!InRange("shadow_softness", 0, 256, 28) || !InRange("bloom_boost", 0, 4, 0))
            errors.Add("Suavidade de sombra ou bloom_boost inválido.");

        return errors;
    }

    public static float SampleEnergyFactor(JsonObject light, double elapsedMs, double durationMs)
    {
        double dur = Math.Max(1.0, durationMs);
        double t = Math.Clamp(elapsedMs / dur, 0.0, 1.0);
        string curve = S(light, "curve", "constant");
        return curve switch
        {
            "fade_in" => 0.12f + 0.88f * (float)(t * t * (3.0 - 2.0 * t)),
            "fade_out" => (float)Math.Max(0.05, 1.0 - t * t),
            "flash" => t < 0.15
                ? 0.45f + 0.90f * (float)(t / 0.15)
                : 1.35f * MathF.Pow((float)Math.Max(0.0, 1.0 - (t - 0.15) / 0.85), 1.6f),
            "impact_pulse" => 0.35f + 1.00f * MathF.Sin((float)t * MathF.PI),
            _ => 1.0f
        };
    }

    public static List<ActiveSkillLight> ActiveLights(JsonObject animation, int activeFrameIndex, double timeMs)
    {
        var active = new List<ActiveSkillLight>();
        if (animation["frames"] is not JsonArray frames || frames.Count == 0) return active;

        double frameStart = 0.0;
        for (int i = 0; i < frames.Count; i++)
        {
            if (frames[i] is not JsonObject frame) continue;
            double frameDur = Math.Max(1.0, N(frame, "duration_ms", 120.0));
            if (frame["lights"] is JsonArray lights)
            {
                foreach (var light in lights.OfType<JsonObject>())
                {
                    string scope = S(light, "scope", "frame");
                    if (scope == "range")
                    {
                        double startMs = Math.Max(0.0, frameStart + N(light, "start_offset_ms", 0.0));
                        double durMs = Math.Max(1.0, N(light, "duration_ms", frameDur));
                        if (timeMs >= startMs && timeMs < startMs + durMs)
                        {
                            float factor = SampleEnergyFactor(light, timeMs - startMs, durMs);
                            active.Add(new ActiveSkillLight(frame, i, light, startMs, durMs, factor));
                        }
                    }
                    else if (i == activeFrameIndex)
                    {
                        double elapsed = Math.Clamp(timeMs - frameStart, 0.0, frameDur);
                        float factor = SampleEnergyFactor(light, elapsed, frameDur);
                        active.Add(new ActiveSkillLight(frame, i, light, frameStart, frameDur, factor));
                    }
                }
            }
            frameStart += frameDur;
        }
        return active;
    }
}
