using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Threadbound.Presentation;

/// <summary>
/// Data-driven atmospheric particle configuration shared between MapParallaxStudio manifests,
/// DuelLitAtmosphere presets, and DuelView rendering (supporting cold, warm, and neutral palettes).
/// </summary>
public sealed class BattleAtmosphereParticles
{
    public static readonly (string Id, string Label)[] Presets =
    [
        ("luar_frio", "Luar Frio (Ciano & Gelo)"),
        ("neve_prateada", "Neve Prateada (Frio Suave)"),
        ("faiscas_eletricas", "Faíscas Elétricas (Azul Neon)"),
        ("brasas_quentes", "Brasas de Forja (Quente)"),
        ("cinzas_urbanas", "Cinzas Industriais (Neutro)"),
        ("desligado", "Desligado")
    ];

    public string PresetId { get; set; } = "brasas_quentes";
    public bool Enabled { get; set; } = true;
    public string PrimaryColorHex { get; set; } = "#FF5824";
    public string SecondaryColorHex { get; set; } = "#FFB14C";
    public string DustColorHex { get; set; } = "#F4E8D3";
    public float Density { get; set; } = 1.0f;
    public float Speed { get; set; } = 1.0f;

    public static bool IsValidHex(string? raw) =>
        !string.IsNullOrWhiteSpace(raw) && Regex.IsMatch(raw.Trim(), "^#?[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$");

    public static string NormalizeHex(string? raw, string fallback)
    {
        if (!IsValidHex(raw)) return fallback;
        string s = raw!.Trim();
        if (s.StartsWith('#')) s = s[1..];
        if (s.Length == 8) s = s[..6];
        return "#" + s.ToUpperInvariant();
    }

    public BattleAtmosphereParticles Clone() => new()
    {
        PresetId = PresetId,
        Enabled = Enabled,
        PrimaryColorHex = PrimaryColorHex,
        SecondaryColorHex = SecondaryColorHex,
        DustColorHex = DustColorHex,
        Density = Density,
        Speed = Speed
    };

    public void Clamp()
    {
        if (string.IsNullOrWhiteSpace(PresetId)) PresetId = "custom";
        PrimaryColorHex = NormalizeHex(PrimaryColorHex, "#FF5824");
        SecondaryColorHex = NormalizeHex(SecondaryColorHex, "#FFB14C");
        DustColorHex = NormalizeHex(DustColorHex, "#F4E8D3");
        Density = Math.Clamp(float.IsFinite(Density) ? Density : 1.0f, 0f, 2.0f);
        Speed = Math.Clamp(float.IsFinite(Speed) ? Speed : 1.0f, 0.2f, 2.5f);
    }

    public static BattleAtmosphereParticles Preset(string presetId)
    {
        var p = new BattleAtmosphereParticles();
        switch (presetId?.Trim().ToLowerInvariant())
        {
            case "luar_frio":
                p.PresetId = "luar_frio";
                p.Enabled = true;
                p.PrimaryColorHex = "#6BE0FF";
                p.SecondaryColorHex = "#D9F3FF";
                p.DustColorHex = "#C8E2FF";
                p.Density = 1.0f;
                p.Speed = 0.85f;
                break;

            case "neve_prateada":
                p.PresetId = "neve_prateada";
                p.Enabled = true;
                p.PrimaryColorHex = "#DDF2FF";
                p.SecondaryColorHex = "#9AC7F5";
                p.DustColorHex = "#E6F4FF";
                p.Density = 1.15f;
                p.Speed = 0.60f;
                break;

            case "faiscas_eletricas":
                p.PresetId = "faiscas_eletricas";
                p.Enabled = true;
                p.PrimaryColorHex = "#28B8FF";
                p.SecondaryColorHex = "#A8ECFF";
                p.DustColorHex = "#B5DCFF";
                p.Density = 1.10f;
                p.Speed = 1.35f;
                break;

            case "cinzas_urbanas":
                p.PresetId = "cinzas_urbanas";
                p.Enabled = true;
                p.PrimaryColorHex = "#B8C1D1";
                p.SecondaryColorHex = "#E4D7C5";
                p.DustColorHex = "#C4CBD8";
                p.Density = 0.90f;
                p.Speed = 0.75f;
                break;

            case "desligado":
                p.PresetId = "desligado";
                p.Enabled = false;
                p.PrimaryColorHex = "#6BE0FF";
                p.SecondaryColorHex = "#D9F3FF";
                p.DustColorHex = "#C8E2FF";
                p.Density = 0f;
                p.Speed = 1.0f;
                break;

            case "brasas_quentes":
            default:
                p.PresetId = "brasas_quentes";
                p.Enabled = true;
                p.PrimaryColorHex = "#FF5824";
                p.SecondaryColorHex = "#FFB14C";
                p.DustColorHex = "#F4E8D3";
                p.Density = 1.0f;
                p.Speed = 1.0f;
                break;
        }
        p.Clamp();
        return p;
    }

    public JsonObject ToJson()
    {
        Clamp();
        return new JsonObject
        {
            ["preset_id"] = PresetId,
            ["enabled"] = Enabled,
            ["primary_color"] = PrimaryColorHex,
            ["secondary_color"] = SecondaryColorHex,
            ["dust_color"] = DustColorHex,
            ["density"] = Math.Round(Density, 2),
            ["speed"] = Math.Round(Speed, 2)
        };
    }

    public static BattleAtmosphereParticles FromJson(JsonObject? obj)
    {
        if (obj is null) return new BattleAtmosphereParticles();
        string presetId = obj["preset_id"]?.GetValue<string>() ?? "custom";
        var p = Presets.Any(x => x.Id == presetId) ? Preset(presetId) : new BattleAtmosphereParticles { PresetId = presetId };
        if (obj["enabled"] is JsonValue ev && ev.TryGetValue<bool>(out bool en)) p.Enabled = en;
        if (obj["primary_color"] is JsonValue pv && pv.TryGetValue<string>(out var pc)) p.PrimaryColorHex = pc;
        if (obj["secondary_color"] is JsonValue sv && sv.TryGetValue<string>(out var sc)) p.SecondaryColorHex = sc;
        if (obj["dust_color"] is JsonValue dv && dv.TryGetValue<string>(out var dc)) p.DustColorHex = dc;
        if (obj["density"] is JsonValue denV && denV.TryGetValue<double>(out double den)) p.Density = (float)den;
        if (obj["speed"] is JsonValue spV && spV.TryGetValue<double>(out double spd)) p.Speed = (float)spd;
        p.Clamp();
        return p;
    }
}
