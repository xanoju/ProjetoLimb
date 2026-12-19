using Godot;
using System.Text.Json;
using System.Text.Json.Nodes;

public sealed record VfxCategoryInfo(string Id, string Name, string Blurb, int Count);

public sealed record VfxEffectInfo(
    string Id,
    string Category,
    string Name,
    string Path,
    bool Loop,
    double Duration,
    Vector2I Size,
    Vector2I Origin,
    bool HasAct,
    string Kind);

public sealed record VfxPaletteInfo(string Name, string[] HexColors);

public sealed class VfxPresetData
{
    public string Name { get; set; } = "";
    public string EffectId { get; set; } = "melee/sword-slash";
    public string PalettePreset { get; set; } = "";
    public string[] CustomPaletteHex { get; set; } = ["#1a0b24", "#4b1d6e", "#943be0", "#df8cff", "#ffffff"];
    public int Seed { get; set; } = -1;
    public bool Flip { get; set; }
    public double SpeedScale { get; set; } = 1.0;
    public double AngleDeg { get; set; }
    public double Light { get; set; } = 1.0;
    public int Layer { get; set; } // 0 = BOTH, 1 = BACK, 2 = FRONT
    public bool AdditiveLight { get; set; } = true;
    public int Mode { get; set; } // 0 = BAKED, 1 = LIVE
    public bool ActMode { get; set; }
    public double Zoom { get; set; } = 3.0;

    public VfxPresetData Clone() => new()
    {
        Name = Name,
        EffectId = EffectId,
        PalettePreset = PalettePreset,
        CustomPaletteHex = [.. CustomPaletteHex],
        Seed = Seed,
        Flip = Flip,
        SpeedScale = SpeedScale,
        AngleDeg = AngleDeg,
        Light = Light,
        Layer = Layer,
        AdditiveLight = AdditiveLight,
        Mode = Mode,
        ActMode = ActMode,
        Zoom = Zoom
    };
}

public sealed record VfxExportResult(string OutputDir, string[] Files, int FrameCount, Vector2I FrameSize, double Fps, bool Loop);

/// <summary>Bridge C# <-> GDScript para o catálogo, preview ao vivo e exportação do addon pixelfx.</summary>
internal sealed class PixelFxBridge
{
    public const string CustomPaletteKey = "__custom__";

    private readonly GDScript registryScript;
    private readonly GDScript categoriesScript;
    private readonly GDScript pxScript;
    private readonly GDScript pixelFx2DScript;
    private readonly GDScript pixelFxAct2DScript;
    private readonly GDScript bakerScript;
    private readonly Godot.Collections.Dictionary rawEffects;
    private readonly Godot.Collections.Dictionary rawPalettes;

    public IReadOnlyList<VfxCategoryInfo> Categories { get; }
    public IReadOnlyList<VfxEffectInfo> Effects { get; }
    public IReadOnlyList<VfxPaletteInfo> Palettes { get; }

    public string PresetsDir { get; set; } = ProjectSettings.GlobalizePath("res://Resources/Vfx/Presets");
    public string ExportsDir { get; set; } = ProjectSettings.GlobalizePath("res://Resources/Vfx/Exports");
    public string FramesDir { get; set; } = ProjectSettings.GlobalizePath("res://Resources/Vfx/Frames");

    private static readonly HashSet<string> VerifiedSlicedPacks = new(StringComparer.OrdinalIgnoreCase);

    public static void EnsureExportedFramesSliced(string exportsRoot, string framesRoot)
    {
        if (!Directory.Exists(exportsRoot)) return;
        Directory.CreateDirectory(framesRoot);
        foreach (string packDir in Directory.GetDirectories(exportsRoot))
        {
            string packName = Path.GetFileName(packDir);
            string cacheKey = framesRoot + "|" + packName;
            if (VerifiedSlicedPacks.Contains(cacheKey)) continue;
            string? jsonPath = Directory.GetFiles(packDir, "*.json").FirstOrDefault();
            if (jsonPath is null) continue;
            JsonNode? root;
            try { root = JsonNode.Parse(File.ReadAllText(jsonPath)); }
            catch { continue; }
            string? imageName = root?["meta"]?["image"]?.ToString();
            var frameArr = root?["frames"] as JsonArray;
            if (string.IsNullOrWhiteSpace(imageName) || frameArr is null || frameArr.Count == 0) continue;
            string sheetPath = Path.Combine(packDir, imageName);
            if (!File.Exists(sheetPath)) continue;

            string outDir = Path.Combine(framesRoot, packName);
            if (Directory.Exists(outDir) && Directory.GetFiles(outDir, "*.png").Length >= frameArr.Count)
            {
                VerifiedSlicedPacks.Add(cacheKey);
                continue;
            }

            using var sheet = Image.LoadFromFile(sheetPath);
            if (sheet is null || sheet.IsEmpty()) continue;
            Directory.CreateDirectory(outDir);
            for (int i = 0; i < frameArr.Count; i++)
            {
                var rectNode = frameArr[i]?["frame"];
                if (rectNode is null) continue;
                int x = rectNode["x"]?.GetValue<int>() ?? 0;
                int y = rectNode["y"]?.GetValue<int>() ?? 0;
                int w = rectNode["w"]?.GetValue<int>() ?? 0;
                int h = rectNode["h"]?.GetValue<int>() ?? 0;
                if (w <= 0 || h <= 0) continue;
                using var crop = sheet.GetRegion(new Rect2I(x, y, w, h));
                crop.SavePng(Path.Combine(outDir, $"{i:000}.png"));
            }
            VerifiedSlicedPacks.Add(cacheKey);
        }
    }

    public PixelFxBridge()
    {
        registryScript = LoadRequiredScript("res://addons/pixelfx/fx/registry.gd");
        categoriesScript = LoadRequiredScript("res://addons/pixelfx/fx/categories.gd");
        pxScript = LoadRequiredScript("res://addons/pixelfx/core/px.gd");
        pixelFx2DScript = LoadRequiredScript("res://addons/pixelfx/nodes/pixel_fx_2d.gd");
        pixelFxAct2DScript = LoadRequiredScript("res://addons/pixelfx/nodes/pixel_fx_act_2d.gd");
        bakerScript = LoadRequiredScript("res://addons/pixelfx/bake/baker.gd");

        rawEffects = registryScript.GetScriptConstantMap()["EFFECTS"].AsGodotDictionary();
        rawPalettes = pxScript.GetScriptConstantMap()["PAL"].AsGodotDictionary();

        var effectsList = new List<VfxEffectInfo>(rawEffects.Count);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in rawEffects)
        {
            string id = entry.Key.AsString();
            var d = entry.Value.AsGodotDictionary();
            string category = id.Contains('/') ? id[..id.IndexOf('/')] : "outros";
            counts[category] = counts.GetValueOrDefault(category) + 1;

            var sizeArr = d["size"].AsGodotArray();
            var originArr = d["origin"].AsGodotArray();
            effectsList.Add(new VfxEffectInfo(
                Id: id,
                Category: category,
                Name: d["name"].AsString(),
                Path: d["path"].AsString(),
                Loop: d["loop"].AsBool(),
                Duration: d["duration"].AsDouble(),
                Size: new Vector2I(sizeArr[0].AsInt32(), sizeArr[1].AsInt32()),
                Origin: new Vector2I(originArr[0].AsInt32(), originArr[1].AsInt32()),
                HasAct: d["act"].AsBool(),
                Kind: d["kind"].AsString()));
        }
        Effects = effectsList;

        var rawCats = categoriesScript.GetScriptConstantMap()["categories"].AsGodotArray();
        var catsList = new List<VfxCategoryInfo>(rawCats.Count);
        foreach (var item in rawCats)
        {
            var d = item.AsGodotDictionary();
            string id = d["id"].AsString();
            catsList.Add(new VfxCategoryInfo(
                Id: id,
                Name: d["name"].AsString(),
                Blurb: d["blurb"].AsString(),
                Count: counts.GetValueOrDefault(id)));
        }
        Categories = catsList;

        var palsList = new List<VfxPaletteInfo>(rawPalettes.Count);
        foreach (var entry in rawPalettes)
        {
            string name = entry.Key.AsString();
            var arr = entry.Value.AsGodotArray();
            palsList.Add(new VfxPaletteInfo(name, arr.Select(v => v.AsString()).ToArray()));
        }
        Palettes = palsList;
    }

    private static GDScript LoadRequiredScript(string resPath)
    {
        var script = GD.Load<GDScript>(resPath);
        return script ?? throw new InvalidOperationException($"Falha ao carregar script PixelFX: {resPath}");
    }

    public VfxEffectInfo? FindEffect(string id) =>
        Effects.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    public Node2D CreatePixelFx2D(VfxPresetData config)
    {
        var node = pixelFx2DScript.New().As<Node2D>()
            ?? throw new InvalidOperationException("Não foi possível instanciar PixelFx2D.");

        node.Set("effect", config.EffectId);
        node.Set("mode", config.Mode);
        node.Set("autoplay", true);
        node.Set("speed_scale", (float)config.SpeedScale);
        node.Set("flip", config.Flip);
        node.Set("seed", config.Seed);
        node.Set("light", (float)config.Light);
        node.Set("fx_angle", Mathf.DegToRad((float)config.AngleDeg));
        node.Set("layer", config.Layer);
        node.Set("additive_light", config.AdditiveLight);
        node.Set("show_actor", false);
        node.Set("free_when_done", false);

        if (config.PalettePreset == CustomPaletteKey)
        {
            var colors = config.CustomPaletteHex.Select(ParseColorSafe).ToArray();
            node.Set("palette", Variant.From(colors));
            node.Set("palette_preset", "");
        }
        else
        {
            node.Set("palette", Variant.From(Array.Empty<Color>()));
            node.Set("palette_preset", config.PalettePreset);
        }

        return node;
    }

    public Node2D CreatePixelFxAct2D(VfxPresetData config, bool showBody = true, bool showTarget = true)
    {
        var node = pixelFxAct2DScript.New().As<Node2D>()
            ?? throw new InvalidOperationException("Não foi possível instanciar PixelFxAct2D.");

        node.Set("effect", config.EffectId);
        node.Set("autoplay", true);
        node.Set("loop_act", true);
        node.Set("speed_scale", (float)config.SpeedScale);
        node.Set("flip", config.Flip);
        node.Set("seed", config.Seed);
        node.Set("show_body", showBody);
        node.Set("show_target", showTarget);

        var extraOpts = new Godot.Collections.Dictionary();
        if (Math.Abs(config.Light - 1.0) > 0.001)
            extraOpts["light"] = config.Light;
        if (Math.Abs(config.AngleDeg) > 0.01)
            extraOpts["angle"] = (double)Mathf.DegToRad((float)config.AngleDeg);

        if (config.PalettePreset == CustomPaletteKey)
        {
            extraOpts["palette"] = new Godot.Collections.Array(
                config.CustomPaletteHex.Select(h => Variant.From(NormalizeHex(h))));
            node.Set("options", extraOpts);
            node.Set("palette_preset", "");
        }
        else
        {
            node.Set("options", extraOpts);
            node.Set("palette_preset", config.PalettePreset);
        }

        return node;
    }

    public Vector2 GetActPivotOffset(Node2D actNode)
    {
        var pivotVar = actNode.Get("_pivot");
        if (pivotVar.VariantType == Variant.Type.Vector2)
            return pivotVar.AsVector2();
        return Vector2.Zero;
    }

    public string DescribeActTiming(string effectId)
    {
        try
        {
            var res = pixelFxAct2DScript.Call("timing", effectId);
            if (res.VariantType != Variant.Type.Dictionary)
                return "";
            var dict = res.AsGodotDictionary();
            double windup = dict.ContainsKey("windup") ? dict["windup"].AsDouble() : 0;
            double recovery = dict.ContainsKey("recovery") ? dict["recovery"].AsDouble() : 0;
            int hitCount = dict.ContainsKey("hits") ? dict["hits"].AsGodotArray().Count : 0;
            return $"Act: windup {windup:0.00}s · hits {hitCount} · recov {recovery:0.00}s";
        }
        catch
        {
            return "";
        }
    }

    public Godot.Collections.Dictionary BuildBakeOptions(VfxPresetData config)
    {
        var opts = new Godot.Collections.Dictionary();
        if (config.Seed >= 0)
            opts["seed"] = (double)config.Seed;
        if (config.PalettePreset == CustomPaletteKey)
        {
            opts["palette"] = new Godot.Collections.Array(
                config.CustomPaletteHex.Select(h => Variant.From(NormalizeHex(h))));
        }
        else if (!string.IsNullOrEmpty(config.PalettePreset) && rawPalettes.ContainsKey(config.PalettePreset))
        {
            opts["palette"] = rawPalettes[config.PalettePreset];
        }
        if (Math.Abs(config.Light - 1.0) > 0.001)
            opts["light"] = config.Light;
        if (Math.Abs(config.AngleDeg) > 0.01)
            opts["angle"] = (double)Mathf.DegToRad((float)config.AngleDeg);
        if (config.Flip)
            opts["flip"] = true;
        return opts;
    }

    public VfxExportResult ExportSpriteSheet(VfxPresetData config, string? targetDirOverride = null, string? baseNameOverride = null)
    {
        var info = FindEffect(config.EffectId)
            ?? throw new InvalidOperationException($"Efeito não encontrado: {config.EffectId}");
        var modScript = GD.Load<Script>(info.Path)
            ?? throw new InvalidOperationException($"Script do efeito não encontrado: {info.Path}");

        string layerStr = config.Layer switch { 1 => "back", 2 => "front", _ => "" };
        var opts = BuildBakeOptions(config);
        var baked = bakerScript.Call("bake", modScript, opts, layerStr).AsGodotDictionary();

        double fps = baked["fps"].AsDouble();
        bool loop = baked["loop"].AsBool();
        Vector2I frameSize = baked["size"].AsVector2I();
        Vector2I origin = baked["origin"].AsVector2I();
        var combined = baked["combined"].AsGodotArray();
        int frameCount = combined.Count;
        if (frameCount <= 0)
            throw new InvalidOperationException("O efeito não gerou frames ao renderizar.");

        int cols = Math.Min(frameCount, 8);
        int rows = (frameCount + cols - 1) / cols;
        using var sheet = Image.CreateEmpty(cols * frameSize.X, rows * frameSize.Y, false, Image.Format.Rgba8);

        for (int i = 0; i < frameCount; i++)
        {
            var img = combined[i].As<Image>();
            if (img is null) continue;
            int cx = i % cols;
            int cy = i / cols;
            sheet.BlitRect(img, new Rect2I(Vector2I.Zero, frameSize), new Vector2I(cx * frameSize.X, cy * frameSize.Y));
        }

        string safeName = SanitizeFileName(string.IsNullOrWhiteSpace(baseNameOverride)
            ? (string.IsNullOrWhiteSpace(config.Name) ? config.EffectId : config.Name)
            : baseNameOverride);
        string outDir = Path.Combine(targetDirOverride ?? ExportsDir, safeName);
        Directory.CreateDirectory(outDir);

        string pngPath = Path.Combine(outDir, safeName + ".png");
        Error saveErr = sheet.SavePng(pngPath);
        if (saveErr != Error.Ok)
            throw new IOException($"Falha ao salvar PNG ({saveErr}): {pngPath}");

        if (targetDirOverride is null)
        {
            string framesOutDir = Path.Combine(FramesDir, safeName);
            Directory.CreateDirectory(framesOutDir);
            for (int i = 0; i < frameCount; i++)
            {
                if (combined[i].As<Image>() is { } frameImg)
                    frameImg.SavePng(Path.Combine(framesOutDir, $"{i:000}.png"));
            }
        }

        string jsonPath = Path.Combine(outDir, safeName + ".json");
        var meta = new JsonObject
        {
            ["effect"] = config.EffectId,
            ["preset_name"] = safeName,
            ["fps"] = fps,
            ["loop"] = loop,
            ["frame_count"] = frameCount,
            ["frame_width"] = frameSize.X,
            ["frame_height"] = frameSize.Y,
            ["columns"] = cols,
            ["rows"] = rows,
            ["origin_x"] = origin.X,
            ["origin_y"] = origin.Y,
            ["layer"] = layerStr,
            ["config"] = JsonSerializer.SerializeToNode(config)
        };
        WriteAllTextAtomic(jsonPath, meta.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        return new VfxExportResult(outDir, [pngPath, jsonPath], frameCount, frameSize, fps, loop);
    }

    public VfxExportResult ExportSpriteFramesTres(VfxPresetData config, string? targetDirOverride = null, string? baseNameOverride = null)
    {
        var info = FindEffect(config.EffectId)
            ?? throw new InvalidOperationException($"Efeito não encontrado: {config.EffectId}");
        var modScript = GD.Load<Script>(info.Path)
            ?? throw new InvalidOperationException($"Script do efeito não encontrado: {info.Path}");

        string layerStr = config.Layer switch { 1 => "back", 2 => "front", _ => "" };
        var opts = BuildBakeOptions(config);
        var baked = bakerScript.Call("bake", modScript, opts, layerStr).AsGodotDictionary();

        double fps = baked["fps"].AsDouble();
        bool loop = baked["loop"].AsBool();
        Vector2I frameSize = baked["size"].AsVector2I();
        int frameCount = baked["n"].AsInt32();

        var spriteFrames = bakerScript.Call("to_sprite_frames", baked, "combined", "default", true).As<SpriteFrames>()
            ?? throw new InvalidOperationException("Baker.to_sprite_frames retornou nulo.");

        string safeName = SanitizeFileName(string.IsNullOrWhiteSpace(baseNameOverride)
            ? (string.IsNullOrWhiteSpace(config.Name) ? config.EffectId : config.Name)
            : baseNameOverride);
        string outDir = Path.Combine(targetDirOverride ?? ExportsDir, safeName);
        Directory.CreateDirectory(outDir);

        string tresPath = Path.Combine(outDir, safeName + ".tres");
        Error err = ResourceSaver.Save(spriteFrames, tresPath.Replace('\\', '/'));
        if (err != Error.Ok)
            throw new IOException($"Falha ao salvar SpriteFrames .tres ({err}): {tresPath}");

        return new VfxExportResult(outDir, [tresPath], frameCount, frameSize, fps, loop);
    }

    public List<VfxPresetData> LoadAllPresets()
    {
        var list = new List<VfxPresetData>();
        if (!Directory.Exists(PresetsDir))
            return list;
        foreach (string file in Directory.GetFiles(PresetsDir, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var p = JsonSerializer.Deserialize<VfxPresetData>(File.ReadAllText(file));
                if (p is not null && !string.IsNullOrWhiteSpace(p.EffectId))
                {
                    if (string.IsNullOrWhiteSpace(p.Name))
                        p.Name = Path.GetFileNameWithoutExtension(file);
                    list.Add(p);
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"Preset VFX inválido ignorado ({file}): {ex.Message}");
            }
        }
        return list;
    }

    public string SavePreset(VfxPresetData config)
    {
        string safeName = SanitizeFileName(string.IsNullOrWhiteSpace(config.Name) ? config.EffectId : config.Name);
        var toSave = config.Clone();
        toSave.Name = string.IsNullOrWhiteSpace(config.Name) ? safeName : config.Name.Trim();
        Directory.CreateDirectory(PresetsDir);
        string path = Path.Combine(PresetsDir, safeName + ".json");
        WriteAllTextAtomic(path, JsonSerializer.Serialize(toSave, new JsonSerializerOptions { WriteIndented = true }));
        return path;
    }

    private static void WriteAllTextAtomic(string path, string content)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content);
            File.Move(temp, path, true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public bool DeletePreset(string presetName)
    {
        string safeName = SanitizeFileName(presetName);
        string path = Path.Combine(PresetsDir, safeName + ".json");
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }

    public static string SanitizeFileName(string raw)
    {
        string replaced = raw.Trim().Replace('/', '_').Replace('\\', '_');
        foreach (char invalid in Path.GetInvalidFileNameChars())
            replaced = replaced.Replace(invalid, '_');
        replaced = string.Join("_", replaced.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(replaced) ? "vfx_preset" : replaced;
    }

    private static Color ParseColorSafe(string hex)
    {
        try { return new Color(NormalizeHex(hex)); }
        catch { return Colors.White; }
    }

    private static string NormalizeHex(string hex)
    {
        string trimmed = hex.Trim();
        if (!trimmed.StartsWith('#')) trimmed = "#" + trimmed;
        return trimmed;
    }
}
