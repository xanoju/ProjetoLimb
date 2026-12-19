using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

/// <summary>
/// Presentation-only Clash Victory Cut-in settings per character.
/// Provides automatic face-framing defaults for any new character while allowing
/// optional custom image, focal eye coordinates, crop zoom, and facing orientation.
/// </summary>
public sealed record CharacterCutInSettings(
    bool Enabled,
    bool IsExplicit,
    string ImagePath,
    float FocusX,
    float FocusY,
    float CropWidth,
    bool LooksLeft)
{
    // Only generic defaults need the image estimate. Hand-framed characters keep their calibration.
    public bool AutoFocus { get; init; }

    public const float MinFocus = 0.05f;
    public const float MaxFocus = 0.95f;
    public const float MinCrop = 0.15f;
    public const float MaxCrop = 1.00f;

    public static CharacterCutInSettings DefaultsFor(string? characterId, string actor = "")
    {
        return characterId switch
        {
            "brawler_robot" => new CharacterCutInSettings(
                Enabled: true, IsExplicit: false, ImagePath: "",
                FocusX: 0.451f, FocusY: 0.490f, CropWidth: 0.540f, LooksLeft: true),
            "paladino_duelo" => new CharacterCutInSettings(
                Enabled: true, IsExplicit: false, ImagePath: "",
                FocusX: 0.657f, FocusY: 0.352f, CropWidth: 0.256f, LooksLeft: false),
            _ => new CharacterCutInSettings(
                Enabled: true, IsExplicit: false, ImagePath: "",
                FocusX: 0.500f, FocusY: 0.360f, CropWidth: 0.550f,
                LooksLeft: string.Equals(actor, "enemy", StringComparison.OrdinalIgnoreCase)) { AutoFocus = true }
        };
    }

    public static CharacterCutInSettings Read(JsonObject? doc, string actor = "")
    {
        string id = "";
        if (doc?["id"] is JsonValue idVal && idVal.TryGetValue<string>(out var s)) id = s;
        var def = DefaultsFor(id, actor);

        if (doc?["presentation"]?["cut_in"] is not JsonObject obj)
            return def;

        bool enabled = def.Enabled;
        if (obj["enabled"] is JsonValue enV && enV.TryGetValue<bool>(out bool en)) enabled = en;

        string imagePath = "";
        if (obj["image"] is JsonValue imV && imV.TryGetValue<string>(out var im) && !string.IsNullOrWhiteSpace(im))
            imagePath = im.Trim();

        float ReadClamped(string key, float fallback, float min, float max)
        {
            if (obj[key] is JsonValue nv && nv.TryGetValue<double>(out double d) && !double.IsNaN(d) && !double.IsInfinity(d))
                return Math.Clamp((float)d, min, max);
            return fallback;
        }

        float fx = ReadClamped("focus_x", def.FocusX, MinFocus, MaxFocus);
        float fy = ReadClamped("focus_y", def.FocusY, MinFocus, MaxFocus);
        float crop = ReadClamped("crop_width", def.CropWidth, MinCrop, MaxCrop);

        bool looksLeft = def.LooksLeft;
        if (obj["looks_left"] is JsonValue llV && llV.TryGetValue<bool>(out bool ll)) looksLeft = ll;

        return new CharacterCutInSettings(enabled, IsExplicit: true, imagePath, fx, fy, crop, looksLeft);
    }

    public static void Write(JsonObject doc, CharacterCutInSettings settings)
    {
        ArgumentNullException.ThrowIfNull(doc);
        doc["presentation"] ??= new JsonObject();
        var pres = doc["presentation"]!.AsObject();
        var cutObj = new JsonObject
        {
            ["enabled"] = settings.Enabled,
            ["focus_x"] = Math.Round(Math.Clamp(settings.FocusX, MinFocus, MaxFocus), 3),
            ["focus_y"] = Math.Round(Math.Clamp(settings.FocusY, MinFocus, MaxFocus), 3),
            ["crop_width"] = Math.Round(Math.Clamp(settings.CropWidth, MinCrop, MaxCrop), 3),
            ["looks_left"] = settings.LooksLeft
        };
        if (!string.IsNullOrWhiteSpace(settings.ImagePath))
            cutObj["image"] = settings.ImagePath.Trim();
        pres["cut_in"] = cutObj;
    }

    public static void Clear(JsonObject doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc["presentation"] is JsonObject pres)
            pres.Remove("cut_in");
    }

    public static void Validate(JsonObject? doc)
    {
        var node = doc?["presentation"]?["cut_in"];
        if (node is null) return;
        if (node is not JsonObject obj)
            throw new InvalidDataException("cut_in deve ser um objeto JSON.");

        static void CheckRange(JsonObject o, string key, float min, float max)
        {
            if (o[key] is null) return;
            if (o[key] is not JsonValue v || !v.TryGetValue<double>(out double d) || double.IsNaN(d) || double.IsInfinity(d) || d < min || d > max)
                throw new InvalidDataException($"{key} fora dos limites ({min:0.00}..{max:0.00}).");
        }

        CheckRange(obj, "focus_x", MinFocus, MaxFocus);
        CheckRange(obj, "focus_y", MinFocus, MaxFocus);
        CheckRange(obj, "crop_width", MinCrop, MaxCrop);

        if (obj["image"] is not null)
        {
            if (obj["image"] is not JsonValue imV || !imV.TryGetValue<string>(out var img))
                throw new InvalidDataException("image de cut_in deve ser texto.");
            if (!string.IsNullOrWhiteSpace(img) && !img.Trim().StartsWith("res://", StringComparison.Ordinal))
                throw new InvalidDataException("image de cut_in deve iniciar com res://.");
        }
    }
}
