using Godot;
using System.Text.RegularExpressions;

namespace Threadbound.ShaderLibrary;

/// <summary>One effect of the library: a canvas_item shader plus what the viewer reads from its header comments.</summary>
internal sealed class ShaderEffectInfo
{
    public string Path = "";
    public string Name = "";
    public string Category = "";
    public string Description = "";
    /// <summary>Length of one play in seconds for one-shot effects (they expose <c>progress</c>); 0 = continuous loop.</summary>
    public float Duration;
    public bool FromGame;
    public readonly Dictionary<string, string> Labels = new();
    public Shader? Shader;
}

/// <summary>
/// Lists the effects the viewer can show: every <c>.gdshader</c> in <c>res://Shaders/Library/</c> plus the game's own
/// shaders that are used by skills/clashes. Header comments (<c>// @name:</c>, <c>// @category:</c>, <c>// @desc:</c>,
/// <c>// @duration:</c>) and the trailing comment of each uniform (its label) are parsed here.
/// </summary>
internal static class ShaderLibraryCatalog
{
    public const string LibraryFolder = "res://Shaders/Library";

    /// <summary>Uniforms the viewer drives itself (time / playback); they never get a control.</summary>
    public static readonly HashSet<string> Driven = ["progress", "fx_time", "time_sec", "flow_time"];

    private static readonly (string Path, string Name, string Category, string Desc, float Duration)[] GameShaders =
    [
        ("res://Shaders/ShockwaveRing.gdshader", "Anel de choque (jogo)", "Do jogo", "Anel usado nos impactos do duelo.", 0.6f),
        ("res://Shaders/RisingSpiralAura.gdshader", "Aura espiral (jogo)", "Do jogo", "Aura de vitória do Clash.", 0f),
        ("res://Shaders/BattleDirectionalWind.gdshader", "Vento de batalha (jogo)", "Do jogo", "Vento direcional do Clash e da loading screen.", 0f),
    ];

    private static readonly Regex Header = new(@"^//\s*@(\w+)\s*:\s*(.+)$", RegexOptions.Multiline);
    private static readonly Regex UniformLabel = new(@"^\s*uniform\s+\w+\s+(\w+)[^;]*;\s*//\s*(.+?)\s*$", RegexOptions.Multiline);

    public static List<ShaderEffectInfo> Load()
    {
        var result = new List<ShaderEffectInfo>();
        foreach (var (path, name, category, desc, duration) in GameShaders)
            if (Read(path) is { } info)
            {
                info.Name = name; info.Category = category; info.Description = desc; info.Duration = duration; info.FromGame = true;
                result.Add(info);
            }

        using var dir = DirAccess.Open(LibraryFolder);
        if (dir is not null)
            foreach (var file in dir.GetFiles().Where(f => f.EndsWith(".gdshader", StringComparison.Ordinal)).Order(StringComparer.Ordinal))
                if (Read($"{LibraryFolder}/{file}") is { } info) result.Add(info);
        return result;
    }

    private static ShaderEffectInfo? Read(string path)
    {
        using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read);
        if (file is null) return null;
        string text = file.GetAsText();
        var info = new ShaderEffectInfo { Path = path, Name = path.GetFile().GetBaseName(), Category = "Sem categoria" };
        foreach (Match m in Header.Matches(text))
        {
            string value = m.Groups[2].Value.Trim();
            switch (m.Groups[1].Value)
            {
                case "name": info.Name = value; break;
                case "category": info.Category = value; break;
                case "desc": info.Description = value; break;
                case "duration":
                    float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out info.Duration);
                    break;
            }
        }
        foreach (Match m in UniformLabel.Matches(text)) info.Labels[m.Groups[1].Value] = m.Groups[2].Value;
        return info;
    }

    public static Shader? ShaderOf(ShaderEffectInfo info) => info.Shader ??= ResourceLoader.Load<Shader>(info.Path);

    /// <summary>Uniform of a shader as the parameter panel needs it.</summary>
    internal readonly record struct Param(string Name, Variant.Type Type, PropertyHint Hint, string HintString, Variant Default);

    public static List<Param> Params(Shader shader)
    {
        var list = new List<Param>();
        foreach (var entry in shader.GetShaderUniformList())
        {
            var d = entry.AsGodotDictionary();
            string name = d["name"].AsString();
            var usage = (PropertyUsageFlags)d["usage"].AsInt64();
            if (usage.HasFlag(PropertyUsageFlags.Group) || usage.HasFlag(PropertyUsageFlags.Subgroup) || Driven.Contains(name)) continue;
            var type = (Variant.Type)d["type"].AsInt64();
            if (type is Variant.Type.Object or Variant.Type.Nil) continue;
            list.Add(new Param(name, type, (PropertyHint)d["hint"].AsInt64(), d["hint_string"].AsString(),
                RenderingServer.ShaderGetParameterDefault(shader.GetRid(), name)));
        }
        return list;
    }

    public static bool Has(Shader shader, string uniform) =>
        shader.GetShaderUniformList().Any(e => e.AsGodotDictionary()["name"].AsString() == uniform);
}
