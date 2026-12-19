using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

public sealed record CharacterThemeSwatch(string Id, string Label, string Hex);

/// <summary>
/// Presentation-only base theme color per character, driving spiral aura, motion trail ghosts,
/// and directional mosaic wind accents without touching combat rules or Core math.
/// </summary>
public sealed record CharacterThemeColor(
    string Hex,
    bool IsExplicit,
    bool AuraEnabled,
    float AuraIntensity)
{
    public const float MinIntensity = 0.2f;
    public const float MaxIntensity = 2.0f;

    public static IReadOnlyList<CharacterThemeSwatch> Presets { get; } =
    [
        new("azul_ciano", "Azul Ciano", "#22B8FF"),
        new("vermelho_carmesim", "Vermelho Carmesim", "#FF2E43"),
        new("ambar_ouro", "Âmbar Dourado", "#FFB326"),
        new("violeta_arcano", "Violeta Arcano", "#B54CFF"),
        new("esmeralda_neon", "Verde Esmeralda", "#24E68A"),
        new("laranja_forja", "Laranja Forja", "#FF6B1A"),
        new("rosa_plasma", "Rosa Plasma", "#FF3B9A"),
        new("prata_celeste", "Prata Celeste", "#DCEBFF")
    ];

    public static string DefaultHex(string actor = "") =>
        string.Equals(actor, "enemy", StringComparison.OrdinalIgnoreCase) ? "#FF2E43" : "#22B8FF";

    public static bool IsValidHex(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim();
        if (s.StartsWith('#')) s = s[1..];
        if (s.Length is not (6 or 8)) return false;
        foreach (char ch in s)
        {
            bool hex = (ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F');
            if (!hex) return false;
        }
        return true;
    }

    public static string NormalizeHex(string? raw, string fallback = "#22B8FF")
    {
        if (!IsValidHex(raw)) return fallback;
        string s = raw!.Trim();
        if (s.StartsWith('#')) s = s[1..];
        if (s.Length == 8) s = s[..6];
        return "#" + s.ToUpperInvariant();
    }

    public static CharacterThemeColor Read(JsonObject? doc, string actor = "")
    {
        string fallback = DefaultHex(actor);
        var pres = doc?["presentation"] as JsonObject;
        string? rawHex = null;
        if (pres?["theme_color"] is JsonValue hexVal && hexVal.TryGetValue<string>(out var s))
            rawHex = s;

        bool isExplicit = IsValidHex(rawHex);
        string resolvedHex = isExplicit ? NormalizeHex(rawHex, fallback) : fallback;

        bool auraEnabled = true;
        if (pres?["aura_enabled"] is JsonValue enabledVal && enabledVal.TryGetValue<bool>(out bool b))
            auraEnabled = b;

        float intensity = 1.0f;
        if (pres?["aura_intensity"] is JsonValue intVal && intVal.TryGetValue<double>(out double d) && !double.IsNaN(d) && !double.IsInfinity(d))
            intensity = Math.Clamp((float)d, MinIntensity, MaxIntensity);

        return new CharacterThemeColor(resolvedHex, isExplicit, auraEnabled, intensity);
    }

    public static void Write(JsonObject doc, string hex, bool auraEnabled = true, float auraIntensity = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(doc);
        doc["presentation"] ??= new JsonObject();
        var pres = doc["presentation"]!.AsObject();
        pres["theme_color"] = NormalizeHex(hex, "#22B8FF");
        pres["aura_enabled"] = auraEnabled;
        pres["aura_intensity"] = Math.Round(Math.Clamp(auraIntensity, MinIntensity, MaxIntensity), 2);
    }

    public static void Clear(JsonObject doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc["presentation"] is not JsonObject pres) return;
        pres.Remove("theme_color");
        pres.Remove("aura_enabled");
        pres.Remove("aura_intensity");
    }

    public static void Validate(JsonObject? doc)
    {
        var node = doc?["presentation"]?["theme_color"];
        if (node is null) return;
        if (node is not JsonValue v || !v.TryGetValue<string>(out var raw) || !IsValidHex(raw))
            throw new InvalidDataException("Cor base (theme_color) inválida; use formato #RRGGBB.");

        var intNode = doc?["presentation"]?["aura_intensity"];
        if (intNode is not null)
        {
            if (intNode is not JsonValue iv || !iv.TryGetValue<double>(out double d) || double.IsNaN(d) || double.IsInfinity(d) || d < MinIntensity || d > MaxIntensity)
                throw new InvalidDataException($"Intensidade da aura deve ficar entre {MinIntensity:0.0} e {MaxIntensity:0.0}.");
        }
    }
}
