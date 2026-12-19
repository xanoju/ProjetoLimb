using Godot;

/// <summary>Artwork resources for the IA Punk skin. Original atlases stay intact.</summary>
public static class IAPunkArt
{
    public const string Workshop = "res://Art/IAPunk/Environments/oficina.png";
    public const string Cargo = "res://Art/IAPunk/Environments/patio.png";
    public const string ParallaxArena = "res://Art/IAPunk/Environments/ParallaxArena/parallax_manifest.json";
    public const string LegacyDuel = "res://Art/Direction/background.png";
    public const string LegacyLab = "res://Art/VisualLab/background.svg";

    private const string PlateAtlas = "res://Art/IAPunk/UI/placas.png";
    private const string CardAtlas = "res://Art/IAPunk/UI/cartas_moedas.png";
    private static readonly Dictionary<string, Texture2D> loaded = new();
    private static readonly Dictionary<(IAPunkTile, Vector2I), Texture2D> tiles = new();

    public static bool IsParallaxManifestPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) &&
        (path.Equals(ParallaxArena, StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".json", StringComparison.OrdinalIgnoreCase));

    public static string ArenaPath(string path, bool cargo = false) => path switch
    {
        LegacyDuel => cargo ? Cargo : Workshop,
        LegacyLab => Cargo,
        _ => path
    };

    public static Texture2D? Arena(string path, bool cargo = false)
    {
        if (IsParallaxManifestPath(path))
            return IAPunkParallaxArena.PreviewTexture(path) ?? Texture(cargo ? Cargo : Workshop) ?? Texture(Cargo);
        return Texture(ArenaPath(path, cargo)) ?? Texture(path);
    }

    public static bool IsArena(Texture2D? texture) =>
        texture is not null &&
        (texture.ResourcePath == Workshop || texture.ResourcePath == Cargo ||
         IAPunkParallaxArena.IsPreviewTexture(texture));

    public static OptionButton ArenaPicker(string current, Action<string> select, IEnumerable<string>? additional = null)
    {
        var choices = new List<(string Path, string Label)>
        {
            (ParallaxArena, "Pátio Parallax"), (Workshop, "Oficina de Rua"), (Cargo, "Pátio de Carga")
        };
        string selected = ArenaPath(current);
        foreach (string path in (additional ?? []).Append(selected).Select(path => ArenaPath(path)).Distinct())
        {
            if (string.IsNullOrWhiteSpace(path) || choices.Any(choice => choice.Path == path)) continue;
            choices.Add((path, Path.GetFileNameWithoutExtension(path)));
        }
        var picker = new OptionButton
        {
            Name = "IAPunkArena", FitToLongestItem = false,
            CustomMinimumSize = new Vector2(168, 34), TooltipText = "Cenário do encontro"
        };
        foreach (var choice in choices) picker.AddItem(choice.Label);
        picker.Select(Math.Max(0, choices.FindIndex(choice => choice.Path == selected)));
        picker.ItemSelected += index => select(choices[(int)index].Path);
        return picker;
    }

    public static Texture2D? Texture(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (loaded.TryGetValue(path, out var ready)) return ready;
        if (!ResourceLoader.Exists(path, "Texture2D")) return null;
        var texture = ResourceLoader.Load<Texture2D>(path);
        if (texture is not null) loaded[path] = texture;
        return texture;
    }

    public static Texture2D? Tile(IAPunkTile tile) => Tile(tile, Vector2I.Zero);

    internal static Texture2D? Tile(IAPunkTile tile, Vector2I renderSize)
    {
        var key = (tile, renderSize);
        if (tiles.TryGetValue(key, out var ready)) return ready;
        bool isCardAtlas = tile is IAPunkTile.Card or IAPunkTile.Selected or IAPunkTile.Heads or IAPunkTile.Tails;
        var atlas = Texture(isCardAtlas ? CardAtlas : PlateAtlas);
        if (atlas is null) return null;

        // Each region is an independent painted part, with transparent gutters excluded.
        var (region, size) = tile switch
        {
            IAPunkTile.Player => (new Rect2I(60, 8, 1654, 212), new Vector2I(172, 48)),
            IAPunkTile.Rival => (new Rect2I(60, 234, 1654, 207), new Vector2I(172, 48)),
            IAPunkTile.Clash => (new Rect2I(54, 450, 1664, 214), new Vector2I(158, 40)),
            IAPunkTile.Tool => (new Rect2I(58, 674, 1658, 205), new Vector2I(132, 32)),
            IAPunkTile.Card => (new Rect2I(20, 116, 595, 442), new Vector2I(136, 96)),
            IAPunkTile.Selected => (new Rect2I(638, 116, 601, 447), new Vector2I(136, 96)),
            IAPunkTile.Heads => (new Rect2I(98, 697, 441, 443), new Vector2I(128, 128)),
            _ => (new Rect2I(718, 698, 441, 443), new Vector2I(128, 128))
        };
        using var source = atlas.GetImage();
        if (source is null || source.IsEmpty()) return null;
        if (source.IsCompressed() && source.Decompress() != Error.Ok) return null;
        if (region.End.X > source.GetWidth() || region.End.Y > source.GetHeight()) return null;
        using var cropped = source.GetRegion(region);
        if (renderSize != Vector2I.Zero) size = renderSize;
        cropped.Resize(size.X, size.Y, Image.Interpolation.Lanczos);
        return tiles[key] = ImageTexture.CreateFromImage(cropped);
    }
}

public enum IAPunkTile { Player, Rival, Clash, Tool, Card, Selected, Heads, Tails }

