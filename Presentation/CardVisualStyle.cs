using System;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

/// <summary>
/// Customizable visual style, border frame, central art, and number/text offsets for a skill card (242x235 design space).
/// </summary>
public sealed class CardVisualStyle
{
    public string FramePreset { get; set; } = "default";
    public string BorderTexturePath { get; set; } = "";
    public float BorderThickness { get; set; } = 1.0f;
    public string BorderTintHex { get; set; } = "#FFFFFF";
    public string BackgroundHex { get; set; } = "#29292B";
    public string AccentHex { get; set; } = "#F2B63D";
    public bool UseSkillSpriteArt { get; set; }
    public string ArtTexturePath { get; set; } = "";

    public bool SlotNumberVisible { get; set; } = true;
    public float SlotNumberX { get; set; }
    public float SlotNumberY { get; set; }
    public float SlotNumberScale { get; set; } = 1.0f;
    public string SlotNumberColorHex { get; set; } = "#222324";

    public bool PowerVisible { get; set; } = true;
    public float PowerX { get; set; }
    public float PowerY { get; set; }
    public float PowerScale { get; set; } = 1.0f;
    public string PowerBgHex { get; set; } = "#1D1E1F";
    public string PowerTextHex { get; set; } = "#F0E3C8";

    public float TitleX { get; set; }
    public float TitleY { get; set; }
    public float TitleScale { get; set; } = 1.0f;
    public string TitleColorHex { get; set; } = "#222324";

    public float CoinsX { get; set; }
    public float CoinsY { get; set; }
    public float CoinsScale { get; set; } = 1.0f;

    public CardVisualStyle Clone() => new()
    {
        FramePreset = FramePreset,
        BorderTexturePath = BorderTexturePath,
        BorderThickness = BorderThickness,
        BorderTintHex = BorderTintHex,
        BackgroundHex = BackgroundHex,
        AccentHex = AccentHex,
        UseSkillSpriteArt = UseSkillSpriteArt,
        ArtTexturePath = ArtTexturePath,
        SlotNumberVisible = SlotNumberVisible,
        SlotNumberX = SlotNumberX,
        SlotNumberY = SlotNumberY,
        SlotNumberScale = SlotNumberScale,
        SlotNumberColorHex = SlotNumberColorHex,
        PowerVisible = PowerVisible,
        PowerX = PowerX,
        PowerY = PowerY,
        PowerScale = PowerScale,
        PowerBgHex = PowerBgHex,
        PowerTextHex = PowerTextHex,
        TitleX = TitleX,
        TitleY = TitleY,
        TitleScale = TitleScale,
        TitleColorHex = TitleColorHex,
        CoinsX = CoinsX,
        CoinsY = CoinsY,
        CoinsScale = CoinsScale
    };

    public void Clamp()
    {
        FramePreset = FramePreset is "coral_plate" or "hazard_steel" or "cyan_plate" or "aged_bone" or "custom_border"
            ? FramePreset
            : "default";
        BorderTexturePath = (BorderTexturePath ?? "").Trim();
        ArtTexturePath = (ArtTexturePath ?? "").Trim();
        BorderThickness = Math.Clamp(Finite(BorderThickness, 1.0f), 0.5f, 2.0f);
        BorderTintHex = NormalizeHex(BorderTintHex, "#FFFFFF");
        BackgroundHex = NormalizeHex(BackgroundHex, "#29292B");
        AccentHex = NormalizeHex(AccentHex, "#F2B63D");

        SlotNumberX = Math.Clamp(Finite(SlotNumberX, 0f), -40f, 190f);
        SlotNumberY = Math.Clamp(Finite(SlotNumberY, 0f), -30f, 195f);
        SlotNumberScale = Math.Clamp(Finite(SlotNumberScale, 1.0f), 0.6f, 1.8f);
        SlotNumberColorHex = NormalizeHex(SlotNumberColorHex, "#222324");

        PowerX = Math.Clamp(Finite(PowerX, 0f), -135f, 70f);
        PowerY = Math.Clamp(Finite(PowerY, 0f), -120f, 80f);
        PowerScale = Math.Clamp(Finite(PowerScale, 1.0f), 0.6f, 1.8f);
        PowerBgHex = NormalizeHex(PowerBgHex, "#1D1E1F");
        PowerTextHex = NormalizeHex(PowerTextHex, "#F0E3C8");

        TitleX = Math.Clamp(Finite(TitleX, 0f), -60f, 60f);
        TitleY = Math.Clamp(Finite(TitleY, 0f), -25f, 170f);
        TitleScale = Math.Clamp(Finite(TitleScale, 1.0f), 0.65f, 1.5f);
        TitleColorHex = NormalizeHex(TitleColorHex, "#222324");

        CoinsX = Math.Clamp(Finite(CoinsX, 0f), -60f, 60f);
        CoinsY = Math.Clamp(Finite(CoinsY, 0f), -150f, 30f);
        CoinsScale = Math.Clamp(Finite(CoinsScale, 1.0f), 0.6f, 1.5f);
    }

    public bool IsDefault()
    {
        var c = Clone();
        c.Clamp();
        return c.FramePreset == "default"
            && string.IsNullOrEmpty(c.BorderTexturePath)
            && MathF.Abs(c.BorderThickness - 1.0f) < 0.001f
            && c.BorderTintHex == "#FFFFFF"
            && c.BackgroundHex == "#29292B"
            && c.AccentHex == "#F2B63D"
            && !c.UseSkillSpriteArt
            && string.IsNullOrEmpty(c.ArtTexturePath)
            && c.SlotNumberVisible
            && MathF.Abs(c.SlotNumberX) < 0.01f
            && MathF.Abs(c.SlotNumberY) < 0.01f
            && MathF.Abs(c.SlotNumberScale - 1.0f) < 0.001f
            && c.SlotNumberColorHex == "#222324"
            && c.PowerVisible
            && MathF.Abs(c.PowerX) < 0.01f
            && MathF.Abs(c.PowerY) < 0.01f
            && MathF.Abs(c.PowerScale - 1.0f) < 0.001f
            && c.PowerBgHex == "#1D1E1F"
            && c.PowerTextHex == "#F0E3C8"
            && MathF.Abs(c.TitleX) < 0.01f
            && MathF.Abs(c.TitleY) < 0.01f
            && MathF.Abs(c.TitleScale - 1.0f) < 0.001f
            && c.TitleColorHex == "#222324"
            && MathF.Abs(c.CoinsX) < 0.01f
            && MathF.Abs(c.CoinsY) < 0.01f
            && MathF.Abs(c.CoinsScale - 1.0f) < 0.001f;
    }

    public void ApplyLayoutPreset(string presetId)
    {
        switch (presetId)
        {
            case "power_top_right":
                SlotNumberVisible = true;
                SlotNumberX = 0f;
                SlotNumberY = 0f;
                SlotNumberScale = 1.0f;
                PowerVisible = true;
                PowerX = 4f;
                PowerY = -102f;
                PowerScale = 1.15f;
                TitleX = -14f;
                TitleY = 0f;
                TitleScale = 0.92f;
                CoinsX = 0f;
                CoinsY = 0f;
                CoinsScale = 1.05f;
                break;
            case "power_center_big":
                SlotNumberVisible = true;
                SlotNumberX = 0f;
                SlotNumberY = 0f;
                SlotNumberScale = 1.0f;
                PowerVisible = true;
                PowerX = -56f;
                PowerY = -36f;
                PowerScale = 1.45f;
                TitleX = 0f;
                TitleY = 0f;
                TitleScale = 1.0f;
                CoinsX = 0f;
                CoinsY = 4f;
                CoinsScale = 1.0f;
                break;
            case "compact_square":
                SlotNumberVisible = true;
                SlotNumberX = 0f;
                SlotNumberY = 0f;
                SlotNumberScale = 1.15f;
                PowerVisible = true;
                PowerX = -68f;
                PowerY = -6f;
                PowerScale = 1.25f;
                TitleX = 0f;
                TitleY = -2f;
                TitleScale = 0.95f;
                CoinsX = 0f;
                CoinsY = 2f;
                CoinsScale = 0.92f;
                break;
            default:
                SlotNumberVisible = true;
                SlotNumberX = 0f;
                SlotNumberY = 0f;
                SlotNumberScale = 1.0f;
                PowerVisible = true;
                PowerX = 0f;
                PowerY = 0f;
                PowerScale = 1.0f;
                TitleX = 0f;
                TitleY = 0f;
                TitleScale = 1.0f;
                CoinsX = 0f;
                CoinsY = 0f;
                CoinsScale = 1.0f;
                break;
        }
        Clamp();
    }

    public JsonObject ToJsonObject()
    {
        var s = Clone();
        s.Clamp();
        return new JsonObject
        {
            ["frame_preset"] = s.FramePreset,
            ["border_texture"] = s.BorderTexturePath,
            ["border_thickness"] = MathF.Round(s.BorderThickness, 2),
            ["border_tint"] = s.BorderTintHex,
            ["background_hex"] = s.BackgroundHex,
            ["accent_hex"] = s.AccentHex,
            ["use_skill_sprite_art"] = s.UseSkillSpriteArt,
            ["art_texture"] = s.ArtTexturePath,
            ["slot_number_visible"] = s.SlotNumberVisible,
            ["slot_number_x"] = MathF.Round(s.SlotNumberX, 1),
            ["slot_number_y"] = MathF.Round(s.SlotNumberY, 1),
            ["slot_number_scale"] = MathF.Round(s.SlotNumberScale, 2),
            ["slot_number_color"] = s.SlotNumberColorHex,
            ["power_visible"] = s.PowerVisible,
            ["power_x"] = MathF.Round(s.PowerX, 1),
            ["power_y"] = MathF.Round(s.PowerY, 1),
            ["power_scale"] = MathF.Round(s.PowerScale, 2),
            ["power_bg"] = s.PowerBgHex,
            ["power_text"] = s.PowerTextHex,
            ["title_x"] = MathF.Round(s.TitleX, 1),
            ["title_y"] = MathF.Round(s.TitleY, 1),
            ["title_scale"] = MathF.Round(s.TitleScale, 2),
            ["title_color"] = s.TitleColorHex,
            ["coins_x"] = MathF.Round(s.CoinsX, 1),
            ["coins_y"] = MathF.Round(s.CoinsY, 1),
            ["coins_scale"] = MathF.Round(s.CoinsScale, 2)
        };
    }

    public static CardVisualStyle FromJson(JsonObject? node)
    {
        var style = new CardVisualStyle();
        if (node is null) return style;

        style.FramePreset = Str(node, "frame_preset", style.FramePreset);
        style.BorderTexturePath = Str(node, "border_texture", style.BorderTexturePath);
        style.BorderThickness = Flt(node, "border_thickness", style.BorderThickness);
        style.BorderTintHex = Str(node, "border_tint", style.BorderTintHex);
        style.BackgroundHex = Str(node, "background_hex", style.BackgroundHex);
        style.AccentHex = Str(node, "accent_hex", style.AccentHex);
        style.UseSkillSpriteArt = Bool(node, "use_skill_sprite_art", style.UseSkillSpriteArt);
        style.ArtTexturePath = Str(node, "art_texture", style.ArtTexturePath);

        style.SlotNumberVisible = Bool(node, "slot_number_visible", style.SlotNumberVisible);
        style.SlotNumberX = Flt(node, "slot_number_x", style.SlotNumberX);
        style.SlotNumberY = Flt(node, "slot_number_y", style.SlotNumberY);
        style.SlotNumberScale = Flt(node, "slot_number_scale", style.SlotNumberScale);
        style.SlotNumberColorHex = Str(node, "slot_number_color", style.SlotNumberColorHex);

        style.PowerVisible = Bool(node, "power_visible", style.PowerVisible);
        style.PowerX = Flt(node, "power_x", style.PowerX);
        style.PowerY = Flt(node, "power_y", style.PowerY);
        style.PowerScale = Flt(node, "power_scale", style.PowerScale);
        style.PowerBgHex = Str(node, "power_bg", style.PowerBgHex);
        style.PowerTextHex = Str(node, "power_text", style.PowerTextHex);

        style.TitleX = Flt(node, "title_x", style.TitleX);
        style.TitleY = Flt(node, "title_y", style.TitleY);
        style.TitleScale = Flt(node, "title_scale", style.TitleScale);
        style.TitleColorHex = Str(node, "title_color", style.TitleColorHex);

        style.CoinsX = Flt(node, "coins_x", style.CoinsX);
        style.CoinsY = Flt(node, "coins_y", style.CoinsY);
        style.CoinsScale = Flt(node, "coins_scale", style.CoinsScale);

        style.Clamp();
        return style;
    }

    public static CardVisualStyle ReadFromSkill(JsonObject? skill, JsonObject? characterDoc = null)
    {
        if (skill?["card_visual"] is JsonObject skillObj)
            return FromJson(skillObj);
        if (characterDoc?["card_visual_default"] is JsonObject charObj)
            return FromJson(charObj);
        return new CardVisualStyle();
    }

    public void WriteTo(JsonObject target)
    {
        if (IsDefault())
            target.Remove("card_visual");
        else
            target["card_visual"] = ToJsonObject();
    }

    private static float Finite(float v, float fallback) => float.IsFinite(v) ? v : fallback;

    private static string Str(JsonObject obj, string key, string fallback)
    {
        try { return obj[key]?.GetValue<string>() ?? fallback; }
        catch { return fallback; }
    }

    private static bool Bool(JsonObject obj, string key, bool fallback)
    {
        try { return obj[key]?.GetValue<bool>() ?? fallback; }
        catch { return fallback; }
    }

    private static float Flt(JsonObject obj, string key, float fallback)
    {
        try
        {
            if (obj[key] is { } n && double.TryParse(n.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d))
                return (float)d;
        }
        catch { }
        return fallback;
    }

    private static string NormalizeHex(string? hex, string fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        string s = hex.Trim();
        if (!s.StartsWith('#')) s = "#" + s;
        if (s.Length is not (4 or 7 or 9)) return fallback;
        for (int i = 1; i < s.Length; i++)
        {
            char c = s[i];
            bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
            if (!ok) return fallback;
        }
        return s.ToUpperInvariant();
    }
}
