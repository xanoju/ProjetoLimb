using System.Text.Json;
using System.Text.RegularExpressions;

namespace Threadbound.Presentation;

public sealed class DuelLitAtmosphere
{
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static readonly (string Id, string Label)[] Presets =
    [
        ("luar_prateado", "Luar prateado"),
        ("sol_da_manha", "Sol da manhã"),
        ("oficina_padrao", "Oficina Padrão"),
        ("noite_dramatica", "Noite Dramática"),
        ("forja_quente", "Forja Quente"),
        ("eclipse_sombrio", "Eclipse Sombrio"),
        ("arcade_neon", "Arcade Neon")
    ];

    public bool Enabled { get; set; } = true;
    // Empty preserves the original tuning of custom atmospheres saved before sky lighting.
    public string SkyLight { get; set; } = "";
    public string AmbientColor { get; set; } = "#cbd3e6";
    public float AmbientIntensity { get; set; } = 0.78f;
    public float SkillFlashDim { get; set; } = 0.12f;

    public bool DirectionalEnabled { get; set; } = true;
    public string DirectionalColor { get; set; } = "#ffd4a3";
    public float DirectionalEnergy { get; set; } = 0.54f;
    public float DirectionalAngleDeg { get; set; } = 42f;
    public float DirectionalHeight { get; set; } = 0.62f;

    public bool PostEnabled { get; set; } = true;
    public bool BloomEnabled { get; set; } = true;
    public float BloomIntensity { get; set; } = 0.28f;
    public float BloomThreshold { get; set; } = 0.85f;
    public float BloomRadius { get; set; } = 0.55f;
    public float ImpactBloomBoost { get; set; } = 0.45f;

    public bool HalationEnabled { get; set; } = false;
    public float HalationIntensity { get; set; } = 0.22f;

    public bool ColorGradeEnabled { get; set; } = true;
    public float Exposure { get; set; } = 1.03f;
    public float Contrast { get; set; } = 1.08f;
    public float Saturation { get; set; } = 1.04f;
    public float Temperature { get; set; } = 0.08f;

    public bool VignetteEnabled { get; set; } = true;
    public float VignetteIntensity { get; set; } = 0.16f;
    public float VignetteSoftness { get; set; } = 0.62f;

    public float NormalStrength { get; set; } = 1.25f;
    public bool ShadowsEnabled { get; set; } = true;
    public BattleAtmosphereParticles? Particles { get; set; }

    public DuelLitAtmosphere Clone() => new()
    {
        Enabled = Enabled,
        SkyLight = SkyLight,
        AmbientColor = AmbientColor,
        AmbientIntensity = AmbientIntensity,
        SkillFlashDim = SkillFlashDim,
        DirectionalEnabled = DirectionalEnabled,
        DirectionalColor = DirectionalColor,
        DirectionalEnergy = DirectionalEnergy,
        DirectionalAngleDeg = DirectionalAngleDeg,
        DirectionalHeight = DirectionalHeight,
        PostEnabled = PostEnabled,
        BloomEnabled = BloomEnabled,
        BloomIntensity = BloomIntensity,
        BloomThreshold = BloomThreshold,
        BloomRadius = BloomRadius,
        ImpactBloomBoost = ImpactBloomBoost,
        HalationEnabled = HalationEnabled,
        HalationIntensity = HalationIntensity,
        ColorGradeEnabled = ColorGradeEnabled,
        Exposure = Exposure,
        Contrast = Contrast,
        Saturation = Saturation,
        Temperature = Temperature,
        VignetteEnabled = VignetteEnabled,
        VignetteIntensity = VignetteIntensity,
        VignetteSoftness = VignetteSoftness,
        NormalStrength = NormalStrength,
        ShadowsEnabled = ShadowsEnabled,
        Particles = Particles?.Clone()
    };

    public void Clamp()
    {
        static bool ValidHex(string s) => Regex.IsMatch(s ?? "", "^#[0-9a-fA-F]{6}([0-9a-fA-F]{2})?$");
        if (SkyLight is not ("moon" or "sun")) SkyLight = "";
        if (!ValidHex(AmbientColor)) AmbientColor = "#d8deec";
        if (!ValidHex(DirectionalColor)) DirectionalColor = "#ffe6c8";
        AmbientIntensity = Math.Clamp(AmbientIntensity, 0.05f, 1.5f);
        SkillFlashDim = Math.Clamp(SkillFlashDim, 0f, 0.85f);
        DirectionalEnergy = Math.Clamp(DirectionalEnergy, 0f, 4f);
        DirectionalAngleDeg = Math.Clamp(DirectionalAngleDeg, -360f, 360f);
        DirectionalHeight = Math.Clamp(DirectionalHeight, 0.05f, 4f);
        BloomIntensity = Math.Clamp(BloomIntensity, 0f, 4f);
        BloomThreshold = Math.Clamp(BloomThreshold, 0f, 1f);
        BloomRadius = Math.Clamp(BloomRadius, 0f, 8f);
        ImpactBloomBoost = Math.Clamp(ImpactBloomBoost, 0f, 3f);
        HalationIntensity = Math.Clamp(HalationIntensity, 0f, 4f);
        Exposure = Math.Clamp(Exposure, 0.2f, 3f);
        Contrast = Math.Clamp(Contrast, 0.2f, 3f);
        Saturation = Math.Clamp(Saturation, 0f, 2f);
        Temperature = Math.Clamp(Temperature, -1f, 1f);
        VignetteIntensity = Math.Clamp(VignetteIntensity, 0f, 1f);
        VignetteSoftness = Math.Clamp(VignetteSoftness, 0.01f, 1f);
        NormalStrength = Math.Clamp(NormalStrength, 0f, 3f);
        Particles?.Clamp();
    }

    public static DuelLitAtmosphere Preset(string presetId)
    {
        var a = new DuelLitAtmosphere();
        switch (presetId)
        {
            case "luar_prateado":
                a.SkyLight = "moon";
                a.AmbientColor = "#a1bee7";
                a.AmbientIntensity = 0.78f;
                a.DirectionalColor = "#b9e7ff";
                a.DirectionalEnergy = 0.59f;
                a.DirectionalAngleDeg = 54f;
                a.DirectionalHeight = 0.55f;
                a.BloomIntensity = 0.23f;
                a.BloomThreshold = 0.89f;
                a.Temperature = -0.05f;
                a.Exposure = 1.04f;
                a.Contrast = 1.035f;
                a.Saturation = 0.99f;
                a.VignetteIntensity = 0.17f;
                a.Particles = BattleAtmosphereParticles.Preset("luar_frio");
                break;

            case "sol_da_manha":
                a.SkyLight = "sun";
                a.AmbientColor = "#d6e7ff";
                a.AmbientIntensity = 0.95f;
                a.DirectionalColor = "#ffe2a5";
                a.DirectionalEnergy = 0.48f;
                a.DirectionalAngleDeg = 48f;
                a.DirectionalHeight = 0.82f;
                a.BloomIntensity = 0.16f;
                a.BloomThreshold = 0.94f;
                a.Temperature = 0.035f;
                a.Exposure = 1.01f;
                a.Contrast = 1.025f;
                a.Saturation = 1.02f;
                a.VignetteIntensity = 0.07f;
                a.Particles = BattleAtmosphereParticles.Preset("cinzas_urbanas");
                break;

            case "noite_dramatica":
                a.AmbientColor = "#6f82a8";
                a.AmbientIntensity = 0.48f;
                a.SkillFlashDim = 0.22f;
                a.DirectionalColor = "#9dbfff";
                a.DirectionalEnergy = 0.55f;
                a.DirectionalAngleDeg = 62f;
                a.BloomIntensity = 0.58f;
                a.BloomThreshold = 0.72f;
                a.ImpactBloomBoost = 0.65f;
                a.Contrast = 1.12f;
                a.Saturation = 1.02f;
                a.Temperature = -0.22f;
                a.VignetteIntensity = 0.42f;
                a.Particles = BattleAtmosphereParticles.Preset("luar_frio");
                break;

            case "forja_quente":
                a.AmbientColor = "#c48c6a";
                a.AmbientIntensity = 0.62f;
                a.SkillFlashDim = 0.18f;
                a.DirectionalColor = "#ffb870";
                a.DirectionalEnergy = 0.65f;
                a.DirectionalAngleDeg = 32f;
                a.BloomIntensity = 0.48f;
                a.BloomThreshold = 0.75f;
                a.HalationEnabled = true;
                a.HalationIntensity = 0.32f;
                a.Exposure = 1.06f;
                a.Contrast = 1.10f;
                a.Saturation = 1.12f;
                a.Temperature = 0.35f;
                a.VignetteIntensity = 0.34f;
                a.Particles = BattleAtmosphereParticles.Preset("brasas_quentes");
                break;

            case "eclipse_sombrio":
                a.AmbientColor = "#5a4d78";
                a.AmbientIntensity = 0.32f;
                a.SkillFlashDim = 0.25f;
                a.DirectionalColor = "#d9c2ff";
                a.DirectionalEnergy = 0.42f;
                a.DirectionalAngleDeg = 90f;
                a.BloomIntensity = 0.68f;
                a.BloomThreshold = 0.68f;
                a.ImpactBloomBoost = 0.75f;
                a.Contrast = 1.18f;
                a.Saturation = 0.94f;
                a.Temperature = -0.15f;
                a.VignetteIntensity = 0.54f;
                a.Particles = BattleAtmosphereParticles.Preset("neve_prateada");
                break;

            case "arcade_neon":
                a.AmbientColor = "#88a4d6";
                a.AmbientIntensity = 0.58f;
                a.SkillFlashDim = 0.24f;
                a.DirectionalColor = "#75f0ff";
                a.DirectionalEnergy = 0.52f;
                a.DirectionalAngleDeg = 35f;
                a.BloomIntensity = 0.72f;
                a.BloomThreshold = 0.66f;
                a.BloomRadius = 0.75f;
                a.ImpactBloomBoost = 0.80f;
                a.HalationEnabled = true;
                a.HalationIntensity = 0.24f;
                a.Exposure = 1.08f;
                a.Contrast = 1.14f;
                a.Saturation = 1.24f;
                a.VignetteIntensity = 0.28f;
                a.Particles = BattleAtmosphereParticles.Preset("faiscas_eletricas");
                break;

            case "oficina_padrao":
            default:
                break;
        }
        a.Clamp();
        return a;
    }

    // Always resolve from the saved defaults, never from the previous arena or live F6 edits.
    public DuelLitAtmosphere ForMap(string? lightingId, BattleAtmosphereParticles? particles)
    {
        var id = lightingId?.Trim();
        var preset = Presets.FirstOrDefault(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
        var result = preset.Id is null ? Clone() : Preset(preset.Id);
        if (particles != null) result.Particles = particles.Clone();
        result.EnsureParticles();
        return result;
    }

    public BattleAtmosphereParticles EnsureParticles() =>
        Particles ??= BattleAtmosphereParticles.Preset(SkyLight == "moon" ? "luar_frio" : "brasas_quentes");

    public static DuelLitAtmosphere Load(string path)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new DuelLitAtmosphere();
            var loaded = JsonSerializer.Deserialize<DuelLitAtmosphere>(File.ReadAllText(path), Json);
            if (loaded is null) return new DuelLitAtmosphere();
            loaded.Clamp();
            return loaded;
        }
        catch
        {
            return new DuelLitAtmosphere();
        }
    }

    public static void Save(string path, DuelLitAtmosphere atmosphere)
    {
        atmosphere.Clamp();
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(atmosphere, Json));
        File.Move(temp, path, true);
    }
}
