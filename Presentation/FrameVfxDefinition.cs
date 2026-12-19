using System.Text.Json.Nodes;

namespace Threadbound.Presentation;

/// <summary>Per-frame VFX sprite overlay schema ("sprite inside sprite") rendered in editor and duel combat.</summary>
public readonly record struct FrameVfxPlacement(
    double X,
    double Y,
    double ScaleX,
    double ScaleY,
    double RotationDeg,
    double Opacity,
    int Order,
    string Blend);

public static class FrameVfxDefinition
{
    private static double N(JsonNode? n, string k, double fallback) => AnimationUsagePlan.Number(n, k, fallback);

    public static JsonObject Create(
        string sprite,
        double x,
        double y,
        double scaleX = 1.0,
        double scaleY = 1.0,
        double opacity = 1.0,
        int order = 1,
        string blend = "normal",
        double rotation = 0.0) => new()
    {
        ["id"] = "vfx_" + Guid.NewGuid().ToString("N")[..16],
        ["sprite"] = sprite,
        ["x"] = Math.Round(x, 1),
        ["y"] = Math.Round(y, 1),
        ["scale_x"] = Math.Clamp(Math.Round(scaleX, 3), 0.1, 8.0),
        ["scale_y"] = Math.Clamp(Math.Round(scaleY, 3), 0.1, 8.0),
        ["rotation"] = Math.Clamp(Math.Round(rotation, 1), -360.0, 360.0),
        ["opacity"] = Math.Clamp(Math.Round(opacity, 3), 0.05, 1.0),
        ["order"] = Math.Clamp(order, -100, 100),
        ["blend"] = blend == "add" ? "add" : "normal"
    };

    public static FrameVfxPlacement Resolve(JsonNode node, double defaultX, double defaultY)
    {
        double uniform = Math.Clamp(N(node, "scale", 1.0), 0.1, 8.0);
        double sx = Math.Clamp(N(node, "scale_x", uniform), 0.1, 8.0);
        double sy = Math.Clamp(N(node, "scale_y", uniform), 0.1, 8.0);
        double x = N(node, "x", defaultX);
        double y = N(node, "y", defaultY);
        double rot = Math.Clamp(N(node, "rotation", 0.0), -360.0, 360.0);
        double op = Math.Clamp(N(node, "opacity", 1.0), 0.0, 1.0);
        int ord = (int)Math.Clamp(N(node, "order", 1.0), -100, 100);
        string blend = node["blend"]?.ToString() == "add" ? "add" : "normal";
        return new FrameVfxPlacement(x, y, sx, sy, rot, op, ord, blend);
    }

    public static IEnumerable<string> Validate(JsonNode node)
    {
        bool Range(string k, double min, double max, double fallback)
        {
            double v = N(node, k, fallback);
            return double.IsFinite(v) && v >= min && v <= max;
        }
        if (!(node["sprite"]?.ToString().StartsWith("res://", StringComparison.Ordinal) ?? false))
            yield return "Sprite de VFX deve referenciar res://.";
        if (!Range("x", -16384, 16384, 0) || !Range("y", -16384, 16384, 0) ||
            !Range("scale_x", 0.05, 10.0, 1.0) || !Range("scale_y", 0.05, 10.0, 1.0) ||
            !Range("rotation", -360.0, 360.0, 0.0) || !Range("opacity", 0.0, 1.0, 1.0))
            yield return "Transformação do VFX no frame inválida.";
    }
}
