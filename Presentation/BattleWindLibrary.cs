using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Threadbound.Presentation;

public enum BattleWindStyleId
{
    Original = 0,
    ClassicWind = 1,
    CinematicWind = 2,
    InkWind = 3,
    PressureWind = 4,
    IndustrialWind = 5,
    ClashBurst = 6,
    ClashNova = 7,
    ClashThunder = 8,
    ClashXSlash = 9,
    ClashVortex = 10,
    ClashShatter = 11,
    ClashPillar = 12,
    ClashSingularity = 13,
    ClashInkImpact = 14,
    ClashDiamond = 15,
    ClashPlasmaBeam = 16
}

public sealed class BattleWindPreset
{
    public static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Id { get; set; } = "original";
    public string Name { get; set; } = "Original (Referência)";
    public string Description { get; set; } = "";
    public BattleWindStyleId StyleId { get; set; } = BattleWindStyleId.Original;

    // 12 configurable procedural parameters
    public float Direction { get; set; } = 1.0f;         // -1 (right->left) .. +1 (left->right)
    public float Speed { get; set; } = 2.9f;             // 0.1 .. 8.0
    public float Intensity { get; set; } = 0.95f;        // 0.0 .. 2.5
    public float Density { get; set; } = 0.72f;          // 0.1 .. 2.0
    public float Thickness { get; set; } = 1.0f;         // 0.2 .. 3.0
    public float Length { get; set; } = 1.0f;            // 0.2 .. 2.5
    public float Curvature { get; set; } = 0.0f;         // -1.0 .. 1.0
    public float Turbulence { get; set; } = 0.0f;        // 0.0 .. 2.0
    public string ColorHex { get; set; } = "#e8d7ae";
    public string SecondaryColorHex { get; set; } = "#78c8ee";
    public float Opacity { get; set; } = 0.82f;          // 0.0 .. 1.0
    public float Duration { get; set; } = 0.0f;          // 0 = continuous, >0 = envelope duration (s)
    public float FadeIn { get; set; } = 0.18f;           // 0.0 .. 2.0
    public float FadeOut { get; set; } = 0.30f;          // 0.0 .. 2.0
    public float ZoneRatio { get; set; } = 0.19f;        // 0.12 .. 0.38
    public float ImpactDelay { get; set; } = 0.34f;      // 0.05 .. 0.80 fraction before center collision
    public int Seed { get; set; } = 1;

    public BattleWindPreset Clone() => new()
    {
        Id = Id,
        Name = Name,
        Description = Description,
        StyleId = StyleId,
        Direction = Direction,
        Speed = Speed,
        Intensity = Intensity,
        Density = Density,
        Thickness = Thickness,
        Length = Length,
        Curvature = Curvature,
        Turbulence = Turbulence,
        ColorHex = ColorHex,
        SecondaryColorHex = SecondaryColorHex,
        Opacity = Opacity,
        Duration = Duration,
        FadeIn = FadeIn,
        FadeOut = FadeOut,
        ZoneRatio = ZoneRatio,
        ImpactDelay = ImpactDelay,
        Seed = Seed
    };

    public void Clamp()
    {
        Id = SanitizeId(Id);
        Name = string.IsNullOrWhiteSpace(Name) ? Id : Name.Trim();
        Description = (Description ?? "").Trim();
        if (!Enum.IsDefined(typeof(BattleWindStyleId), StyleId))
            StyleId = BattleWindStyleId.Original;

        Direction = MathF.Abs(Direction) < 0.05f ? 1.0f : Math.Clamp(Direction, -1f, 1f);
        Speed = Math.Clamp(Speed, 0.1f, 8.0f);
        Intensity = Math.Clamp(Intensity, 0f, 2.5f);
        Density = Math.Clamp(Density, 0.1f, 2.0f);
        Thickness = Math.Clamp(Thickness, 0.2f, 3.0f);
        Length = Math.Clamp(Length, 0.2f, 2.5f);
        Curvature = Math.Clamp(Curvature, -1f, 1f);
        Turbulence = Math.Clamp(Turbulence, 0f, 2.0f);
        ColorHex = NormalizeHex(ColorHex, "#E8D7AE");
        SecondaryColorHex = NormalizeHex(SecondaryColorHex, "#78C8EE");
        Opacity = Math.Clamp(Opacity, 0f, 1.0f);
        Duration = Math.Clamp(Duration, 0f, 10.0f);
        FadeIn = Math.Clamp(FadeIn, 0f, 2.0f);
        FadeOut = Math.Clamp(FadeOut, 0f, 2.0f);
        ZoneRatio = Math.Clamp(ZoneRatio, 0.12f, 0.38f);
        ImpactDelay = Math.Clamp(ImpactDelay, 0.05f, 0.80f);
        Seed = Math.Clamp(Seed, 0, 99999);
    }

    public float EvaluateEnvelope(float elapsedSeconds)
    {
        float t = Math.Max(0f, elapsedSeconds);
        float inFactor = FadeIn <= 0.001f ? 1f : Smoothstep(0f, FadeIn, t);
        if (Duration <= 0.001f)
            return inFactor;

        if (t >= Duration)
            return 0f;

        float outStart = Math.Max(0f, Duration - FadeOut);
        float outFactor = FadeOut <= 0.001f ? 1f : 1f - Smoothstep(outStart, Duration, t);
        if (FadeIn + FadeOut > Duration && Duration > 0.001f)
        {
            float half = Duration * 0.5f;
            return t <= half ? Smoothstep(0f, half, t) : 1f - Smoothstep(half, Duration, t);
        }
        return Math.Clamp(Math.Min(inFactor, outFactor), 0f, 1f);
    }

    private static float Smoothstep(float edge0, float edge1, float x)
    {
        float span = Math.Max(0.0001f, edge1 - edge0);
        float u = Math.Clamp((x - edge0) / span, 0f, 1f);
        return u * u * (3f - 2f * u);
    }

    public static string SanitizeId(string? raw)
    {
        string clean = Regex.Replace((raw ?? "").Trim().ToLowerInvariant(), @"[^a-z0-9_-]+", "_").Trim('_');
        return string.IsNullOrEmpty(clean) ? "custom_wind" : clean;
    }

    private static string NormalizeHex(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        string s = hex.Trim();
        if (!s.StartsWith('#')) s = "#" + s;
        return Regex.IsMatch(s, "^#[0-9a-fA-F]{6}$") ? s.ToUpperInvariant() : fallback;
    }
}

public static class BattleWindLibrary
{
    public static IReadOnlyList<BattleWindPreset> BuiltInPresets { get; } =
    [
        new BattleWindPreset
        {
            Id = "original",
            Name = "00 · Original (Referência)",
            Description = "Rastros retos finos atuais do mosaico (referência base preservada).",
            StyleId = BattleWindStyleId.Original,
            Direction = 1.0f,
            Speed = 2.9f,
            Intensity = 0.85f,
            Density = 0.72f,
            Thickness = 0.90f,
            Length = 1.00f,
            Curvature = 0.0f,
            Turbulence = 0.0f,
            ColorHex = "#E8D7AE",
            SecondaryColorHex = "#FFB84D",
            Opacity = 0.78f,
            Duration = 0.0f,
            FadeIn = 0.14f,
            FadeOut = 0.24f,
            ZoneRatio = 0.17f,
            Seed = 11
        },
        new BattleWindPreset
        {
            Id = "classic_wind",
            Name = "01 · Classic Wind",
            Description = "Lanças de velocidade anime em 3 camadas paralelas com núcleo brilhante afilado.",
            StyleId = BattleWindStyleId.ClassicWind,
            Direction = 1.0f,
            Speed = 3.8f,
            Intensity = 1.35f,
            Density = 1.15f,
            Thickness = 1.15f,
            Length = 1.45f,
            Curvature = 0.18f,
            Turbulence = 0.15f,
            ColorHex = "#F5E9C9",
            SecondaryColorHex = "#7DD2E8",
            Opacity = 0.92f,
            Duration = 0.0f,
            FadeIn = 0.12f,
            FadeOut = 0.25f,
            ZoneRatio = 0.21f,
            Seed = 23
        },
        new BattleWindPreset
        {
            Id = "cinematic_wind",
            Name = "02 · Cinematic Wind",
            Description = "Fitas aerodinâmicas ondulantes estilo Limbus com caudas translúcidas e filamentos.",
            StyleId = BattleWindStyleId.CinematicWind,
            Direction = 1.0f,
            Speed = 2.6f,
            Intensity = 1.45f,
            Density = 1.05f,
            Thickness = 1.55f,
            Length = 1.75f,
            Curvature = 0.42f,
            Turbulence = 0.78f,
            ColorHex = "#B8E8FF",
            SecondaryColorHex = "#F2B63D",
            Opacity = 0.90f,
            Duration = 0.0f,
            FadeIn = 0.18f,
            FadeOut = 0.34f,
            ZoneRatio = 0.23f,
            Seed = 37
        },
        new BattleWindPreset
        {
            Id = "ink_wind",
            Name = "03 · Ink Wind",
            Description = "Pinceladas caligráficas em nanquim preto grosso com bordas osso/coral e respingos.",
            StyleId = BattleWindStyleId.InkWind,
            Direction = 1.0f,
            Speed = 3.1f,
            Intensity = 1.50f,
            Density = 1.10f,
            Thickness = 1.65f,
            Length = 1.40f,
            Curvature = -0.32f,
            Turbulence = 0.65f,
            ColorHex = "#0D1017",
            SecondaryColorHex = "#F2B63D",
            Opacity = 0.96f,
            Duration = 0.0f,
            FadeIn = 0.10f,
            FadeOut = 0.22f,
            ZoneRatio = 0.24f,
            Seed = 53
        },
        new BattleWindPreset
        {
            Id = "pressure_wind",
            Name = "04 · Pressure Wind",
            Description = "Arcos de onda de choque Mach comprimindo topo e base com faixas de vácuo.",
            StyleId = BattleWindStyleId.PressureWind,
            Direction = 1.0f,
            Speed = 4.6f,
            Intensity = 1.60f,
            Density = 1.25f,
            Thickness = 1.35f,
            Length = 1.30f,
            Curvature = 0.78f,
            Turbulence = 0.45f,
            ColorHex = "#FFF3D6",
            SecondaryColorHex = "#5CC8FF",
            Opacity = 0.94f,
            Duration = 0.0f,
            FadeIn = 0.08f,
            FadeOut = 0.20f,
            ZoneRatio = 0.25f,
            Seed = 71
        },
        new BattleWindPreset
        {
            Id = "industrial_wind",
            Name = "05 · Industrial Wind",
            Description = "Correntes angulares chanfradas IAPunk, cortes hazard e fagulhas metálicas quentes.",
            StyleId = BattleWindStyleId.IndustrialWind,
            Direction = 1.0f,
            Speed = 3.4f,
            Intensity = 1.55f,
            Density = 1.20f,
            Thickness = 1.40f,
            Length = 1.25f,
            Curvature = 0.25f,
            Turbulence = 0.52f,
            ColorHex = "#F2B63D",
            SecondaryColorHex = "#D96144",
            Opacity = 0.94f,
            Duration = 0.0f,
            FadeIn = 0.12f,
            FadeOut = 0.26f,
            ZoneRatio = 0.23f,
            Seed = 89
        },
        new BattleWindPreset
        {
            Id = "clash_burst",
            Name = "06 · Clash Burst",
            Description = "Colisão bilateral de dois ventos opostos com raios cinéticos e rasgo central.",
            StyleId = BattleWindStyleId.ClashBurst,
            Direction = 1.0f,
            Speed = 5.2f,
            Intensity = 1.85f,
            Density = 1.40f,
            Thickness = 1.45f,
            Length = 1.55f,
            Curvature = 0.55f,
            Turbulence = 1.15f,
            ColorHex = "#FFB648",
            SecondaryColorHex = "#DC82BE",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.35f,
            ZoneRatio = 0.26f,
            Seed = 107
        },
        new BattleWindPreset
        {
            Id = "clash_nova",
            Name = "07 · Clash Nova",
            Description = "Ventos opostos avançam e detonam uma explosão solar central com dupla onda de choque e raios.",
            StyleId = BattleWindStyleId.ClashNova,
            Direction = 1.0f,
            Speed = 5.0f,
            Intensity = 1.90f,
            Density = 1.35f,
            Thickness = 1.45f,
            Length = 1.50f,
            Curvature = 0.48f,
            Turbulence = 1.05f,
            ColorHex = "#FFB648",
            SecondaryColorHex = "#FF4B5C",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 121
        },
        new BattleWindPreset
        {
            Id = "clash_thunder",
            Name = "08 · Clash Thunder",
            Description = "Ventos colidem no centro e disparam um raio vertical bifurcado com arcos voltaicos.",
            StyleId = BattleWindStyleId.ClashThunder,
            Direction = 1.0f,
            Speed = 5.4f,
            Intensity = 1.95f,
            Density = 1.40f,
            Thickness = 1.40f,
            Length = 1.55f,
            Curvature = 0.42f,
            Turbulence = 1.35f,
            ColorHex = "#5CE1FF",
            SecondaryColorHex = "#C86DFF",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 137
        },
        new BattleWindPreset
        {
            Id = "clash_x_slash",
            Name = "09 · Clash X-Slash",
            Description = "Ventos convergem para um corte cruzado gigante em X incandescente com estilhaços.",
            StyleId = BattleWindStyleId.ClashXSlash,
            Direction = 1.0f,
            Speed = 5.6f,
            Intensity = 1.90f,
            Density = 1.30f,
            Thickness = 1.50f,
            Length = 1.60f,
            Curvature = 0.35f,
            Turbulence = 0.90f,
            ColorHex = "#FFE082",
            SecondaryColorHex = "#FF5CA8",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 149
        },
        new BattleWindPreset
        {
            Id = "clash_vortex",
            Name = "10 · Clash Vortex",
            Description = "Ventos opostos se enrolam no centro em espiral dupla de redemoinho cinético e faíscas.",
            StyleId = BattleWindStyleId.ClashVortex,
            Direction = 1.0f,
            Speed = 4.8f,
            Intensity = 1.85f,
            Density = 1.40f,
            Thickness = 1.45f,
            Length = 1.55f,
            Curvature = 0.65f,
            Turbulence = 1.15f,
            ColorHex = "#42D9FF",
            SecondaryColorHex = "#FF6B35",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 163
        },
        new BattleWindPreset
        {
            Id = "clash_shatter",
            Name = "11 · Clash Shatter",
            Description = "Choque de ventos estilhaça o espaço central com fissuras radiais e cacos prismáticos.",
            StyleId = BattleWindStyleId.ClashShatter,
            Direction = 1.0f,
            Speed = 5.2f,
            Intensity = 1.90f,
            Density = 1.35f,
            Thickness = 1.35f,
            Length = 1.50f,
            Curvature = 0.40f,
            Turbulence = 0.85f,
            ColorHex = "#B8F2FF",
            SecondaryColorHex = "#B47BFF",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 179
        },
        new BattleWindPreset
        {
            Id = "clash_pillar",
            Name = "12 · Clash Pillar",
            Description = "Impacto bilateral ergue um pilar vertical de energia com anéis elípticos de pressão.",
            StyleId = BattleWindStyleId.ClashPillar,
            Direction = 1.0f,
            Speed = 5.0f,
            Intensity = 1.90f,
            Density = 1.35f,
            Thickness = 1.50f,
            Length = 1.50f,
            Curvature = 0.45f,
            Turbulence = 1.00f,
            ColorHex = "#FFD36B",
            SecondaryColorHex = "#6EE7FF",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 193
        },
        new BattleWindPreset
        {
            Id = "clash_singularity",
            Name = "13 · Clash Singularity",
            Description = "Colisão colapsa num eclipse de vácuo escuro cercado por anel de acreção e linhas de sucção.",
            StyleId = BattleWindStyleId.ClashSingularity,
            Direction = 1.0f,
            Speed = 4.7f,
            Intensity = 1.90f,
            Density = 1.40f,
            Thickness = 1.45f,
            Length = 1.55f,
            Curvature = 0.60f,
            Turbulence = 1.10f,
            ColorHex = "#FF7A2F",
            SecondaryColorHex = "#8C52FF",
            Opacity = 0.98f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 211
        },
        new BattleWindPreset
        {
            Id = "clash_ink_impact",
            Name = "14 · Clash Ink Impact",
            Description = "Ventos desencadeiam uma estrela de impacto mangá em nanquim preto e brilho dourado.",
            StyleId = BattleWindStyleId.ClashInkImpact,
            Direction = 1.0f,
            Speed = 5.3f,
            Intensity = 1.95f,
            Density = 1.40f,
            Thickness = 1.55f,
            Length = 1.50f,
            Curvature = 0.45f,
            Turbulence = 1.20f,
            ColorHex = "#111520",
            SecondaryColorHex = "#F2B63D",
            Opacity = 0.98f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 227
        },
        new BattleWindPreset
        {
            Id = "clash_diamond",
            Name = "15 · Clash Diamond",
            Description = "Ventos colidem em ondas geométricas chanfradas IAPunk em losango/octógono e mira tática.",
            StyleId = BattleWindStyleId.ClashDiamond,
            Direction = 1.0f,
            Speed = 5.1f,
            Intensity = 1.85f,
            Density = 1.35f,
            Thickness = 1.45f,
            Length = 1.50f,
            Curvature = 0.35f,
            Turbulence = 0.90f,
            ColorHex = "#F2B63D",
            SecondaryColorHex = "#5ED8F5",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 241
        },
        new BattleWindPreset
        {
            Id = "clash_plasma_beam",
            Name = "16 · Clash Plasma Beam",
            Description = "Dois feixes horizontais opostos avançam e duelam numa esfera pulsante disputada no centro.",
            StyleId = BattleWindStyleId.ClashPlasmaBeam,
            Direction = 1.0f,
            Speed = 5.2f,
            Intensity = 1.92f,
            Density = 1.40f,
            Thickness = 1.50f,
            Length = 1.55f,
            Curvature = 0.40f,
            Turbulence = 1.15f,
            ColorHex = "#38C6FF",
            SecondaryColorHex = "#FF4050",
            Opacity = 0.96f,
            Duration = 1.6f,
            FadeIn = 0.08f,
            FadeOut = 0.32f,
            ZoneRatio = 0.25f,
            ImpactDelay = 0.34f,
            Seed = 257
        }
    ];

    public static BattleWindPreset GetBuiltIn(string id)
    {
        foreach (var preset in BuiltInPresets)
        {
            if (string.Equals(preset.Id, id, StringComparison.OrdinalIgnoreCase))
                return preset.Clone();
        }
        return BuiltInPresets[0].Clone();
    }

    public static void SavePreset(string directory, BattleWindPreset preset)
    {
        preset.Clamp();
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, preset.Id + ".json");
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(preset, BattleWindPreset.JsonOptions));
        File.Move(temp, path, true);
    }

    public static List<BattleWindPreset> LoadPresets(string directory)
    {
        var list = new List<BattleWindPreset>();
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            return list;

        foreach (string file in Directory.GetFiles(directory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var loaded = JsonSerializer.Deserialize<BattleWindPreset>(File.ReadAllText(file), BattleWindPreset.JsonOptions);
                if (loaded is null) continue;
                loaded.Clamp();
                list.Add(loaded);
            }
            catch { }
        }
        return list;
    }

    public static bool DeletePreset(string directory, string id)
    {
        if (string.IsNullOrWhiteSpace(directory)) return false;
        string path = Path.Combine(directory, BattleWindPreset.SanitizeId(id) + ".json");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }
}
