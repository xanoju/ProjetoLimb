using Godot;
using System.Globalization;

namespace Threadbound.ShaderLibrary;

/// <summary>
/// Visualizador de efeitos: lista os shaders da biblioteca, toca o efeito escolhido (laço ou golpe único) e gera
/// os controles a partir das variáveis (<c>uniform</c>) que o próprio shader declara — nada além disso.
/// </summary>
internal sealed partial class ShaderLibraryView : Control
{
    public event Action? Closed;

    private const float LoopPause = 0.35f;
    private static readonly string[] Backgrounds = ["Escuro", "Arena", "Xadrez", "Claro"];

    private List<ShaderEffectInfo> all = [];
    private readonly List<ShaderEffectInfo> filtered = [];
    private ShaderEffectInfo? current;
    private ShaderMaterial? material;
    private readonly List<(ShaderEffectInfo Info, ShaderMaterial Material)> tiles = [];

    private float clock;
    private bool playing = true;
    private float speed = 1f;
    private float? frozenProgress;
    private bool gridMode;
    private bool syncingScrub;

    private LineEdit search = null!;
    private OptionButton categoryOption = null!;
    private ItemList list = null!;
    private Label countLabel = null!;
    private Control leftPanel = null!, rightPanel = null!;
    private ShaderStage stage = null!;
    private ColorRect effectRect = null!;
    private TextureRect reference = null!;
    private ScrollContainer gridScroll = null!;
    private HFlowContainer grid = null!;
    private Button playButton = null!, viewButton = null!;
    private HSlider scrub = null!, sizeSlider = null!;
    private Label speedLabel = null!, timeLabel = null!;
    private Label titleLabel = null!, infoLabel = null!;
    private VBoxContainer paramBox = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = StudioWorkbenchUi.Theme();
        Theme.DefaultFontSize = 16;
        BuildLayout();
        all = ShaderLibraryCatalog.Load();
        var categories = all.Select(e => e.Category).Distinct().ToList();
        categoryOption.AddItem($"Todas as categorias ({all.Count})");
        foreach (var c in categories) categoryOption.AddItem($"{c} ({all.Count(e => e.Category == c)})");
        ApplyFilter();
        if (filtered.Count > 0) Select(filtered[0]);
    }

    // ---------------------------------------------------------------- layout

    private void BuildLayout()
    {
        AddChild(new ColorRect { Color = IAPunkTheme.Coal, MouseFilter = MouseFilterEnum.Ignore, AnchorRight = 1, AnchorBottom = 1 });
        var row = new HBoxContainer { AnchorRight = 1, AnchorBottom = 1, OffsetLeft = 10, OffsetTop = 10, OffsetRight = -10, OffsetBottom = -10 };
        row.AddThemeConstantOverride("separation", 10);
        AddChild(row);

        // Left: search + list.
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) };
        leftPanel = left;
        row.AddChild(left);
        var head = new HBoxContainer();
        left.AddChild(head);
        head.AddChild(new Label { Text = "BIBLIOTECA DE EFEITOS", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var close = new Button { Text = "Fechar" };
        close.Pressed += Close;
        head.AddChild(close);
        search = new LineEdit { PlaceholderText = "Buscar efeito…", ClearButtonEnabled = true };
        search.TextChanged += _ => ApplyFilter();
        left.AddChild(search);
        categoryOption = new OptionButton();
        categoryOption.ItemSelected += _ => ApplyFilter();
        left.AddChild(categoryOption);
        list = new ItemList { SizeFlagsVertical = SizeFlags.ExpandFill };
        list.ItemSelected += index => { if (index >= 0 && index < filtered.Count) Select(filtered[(int)index]); };
        left.AddChild(list);
        countLabel = new Label { Modulate = IAPunkTheme.Muted };
        left.AddChild(countLabel);

        // Center: toolbar, stage, transport.
        var center = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(center);
        var tools = new HBoxContainer();
        tools.AddThemeConstantOverride("separation", 8);
        center.AddChild(tools);
        viewButton = new Button { Text = "Ver em grade" };
        viewButton.Pressed += () => SetGridMode(!gridMode);
        tools.AddChild(viewButton);
        tools.AddChild(new Label { Text = "Fundo" });
        var bg = new OptionButton();
        foreach (var b in Backgrounds) bg.AddItem(b);
        bg.ItemSelected += i => { stage.Background = (int)i; stage.QueueRedraw(); };
        tools.AddChild(bg);
        var refCheck = new CheckBox { Text = "Personagem de referência", ButtonPressed = true };
        refCheck.Toggled += on => reference.Visible = on && !gridMode;
        tools.AddChild(refCheck);
        tools.AddChild(new Label { Text = "Tamanho" });
        sizeSlider = new HSlider { MinValue = 0.2, MaxValue = 1.6, Step = 0.01, Value = 0.8, CustomMinimumSize = new Vector2(140, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        sizeSlider.ValueChanged += _ => LayoutStage();
        tools.AddChild(sizeSlider);

        stage = new ShaderStage { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true };
        stage.Resized += LayoutStage;
        center.AddChild(stage);
        reference = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, MouseFilter = MouseFilterEnum.Ignore, Texture = LoadReference() };
        stage.AddChild(reference);
        effectRect = new ColorRect { MouseFilter = MouseFilterEnum.Ignore };
        stage.AddChild(effectRect);
        gridScroll = new ScrollContainer { Visible = false, AnchorRight = 1, AnchorBottom = 1, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        stage.AddChild(gridScroll);
        grid = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 6);
        grid.AddThemeConstantOverride("v_separation", 6);
        gridScroll.AddChild(grid);

        var transport = new HBoxContainer();
        transport.AddThemeConstantOverride("separation", 8);
        center.AddChild(transport);
        playButton = new Button { Text = "Pausar", CustomMinimumSize = new Vector2(90, 0) };
        playButton.Pressed += () => SetPlaying(!playing);
        transport.AddChild(playButton);
        var restart = new Button { Text = "Reiniciar" };
        restart.Pressed += () => { clock = 0; SetPlaying(true); };
        transport.AddChild(restart);
        transport.AddChild(new Label { Text = "Tempo" });
        scrub = new HSlider { MinValue = 0, MaxValue = 1, Step = 0.001, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter };
        scrub.ValueChanged += Scrubbed;
        transport.AddChild(scrub);
        timeLabel = new Label { CustomMinimumSize = new Vector2(70, 0) };
        transport.AddChild(timeLabel);
        transport.AddChild(new Label { Text = "Velocidade" });
        var speedSlider = new HSlider { MinValue = 0.1, MaxValue = 3, Step = 0.05, Value = 1, CustomMinimumSize = new Vector2(120, 0), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        speedSlider.ValueChanged += v => { speed = (float)v; speedLabel.Text = $"{v:0.00}x"; };
        transport.AddChild(speedSlider);
        speedLabel = new Label { Text = "1.00x", CustomMinimumSize = new Vector2(50, 0) };
        transport.AddChild(speedLabel);

        // Right: info + the shader's own parameters.
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(360, 0) };
        rightPanel = right;
        row.AddChild(right);
        titleLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        titleLabel.AddThemeFontSizeOverride("font_size", 22);
        titleLabel.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
        right.AddChild(titleLabel);
        infoLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, Modulate = IAPunkTheme.Muted };
        right.AddChild(infoLabel);
        right.AddChild(new HSeparator());
        var paramsHead = new HBoxContainer();
        right.AddChild(paramsHead);
        paramsHead.AddChild(new Label { Text = "PARÂMETROS DO SHADER", SizeFlagsHorizontal = SizeFlags.ExpandFill });
        var reset = new Button { Text = "Restaurar padrões" };
        reset.Pressed += ResetParams;
        paramsHead.AddChild(reset);
        var paramScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        right.AddChild(paramScroll);
        paramBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        paramBox.AddThemeConstantOverride("separation", 6);
        paramScroll.AddChild(paramBox);
    }

    private static Texture2D? LoadReference()
    {
        // Idle of the duel character, only to give a sense of scale behind the effect.
        const string sheet = "res://CharacterLibrary/paladino_duelo.json";
        using var file = Godot.FileAccess.Open(sheet, Godot.FileAccess.ModeFlags.Read);
        if (file is null) return null;
        try
        {
            var doc = System.Text.Json.Nodes.JsonNode.Parse(file.GetAsText());
            string idle = doc?["idle_animation"]?.GetValue<string>() ?? "";
            var anim = doc?["animations"]?.AsArray().FirstOrDefault(a => a?["id"]?.GetValue<string>() == idle);
            string? sprite = anim?["frames"]?[0]?["sprite"]?.GetValue<string>();
            return sprite is not null && ResourceLoader.Exists(sprite) ? ResourceLoader.Load<Texture2D>(sprite) : null;
        }
        catch (Exception) { return null; }
    }

    private void LayoutStage()
    {
        var size = stage.Size;
        float side = Math.Min(size.X, size.Y) * (float)sizeSlider.Value;
        effectRect.Size = new Vector2(side, side);
        effectRect.Position = (size - effectRect.Size) / 2;
        float h = size.Y * 0.78f;
        reference.Size = new Vector2(h * 960f / 544f, h);
        reference.Position = new Vector2((size.X - reference.Size.X) / 2, size.Y - h - size.Y * 0.04f);
    }

    // ---------------------------------------------------------------- list + selection

    private void ApplyFilter()
    {
        string q = search.Text.Trim();
        int cat = categoryOption.Selected;
        var categories = all.Select(e => e.Category).Distinct().ToList();
        filtered.Clear();
        filtered.AddRange(all.Where(e => (cat <= 0 || e.Category == categories[cat - 1])
            && (q.Length == 0 || e.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
                || e.Description.Contains(q, StringComparison.OrdinalIgnoreCase))));
        list.Clear();
        foreach (var e in filtered) list.AddItem($"{e.Name}   ·  {e.Category}");
        countLabel.Text = $"{filtered.Count} de {all.Count} efeitos";
        int index = current is null ? -1 : filtered.IndexOf(current);
        if (index >= 0) list.Select(index);
        if (gridMode) BuildGrid();
    }

    private void Select(ShaderEffectInfo info)
    {
        current = info;
        var shader = ShaderLibraryCatalog.ShaderOf(info);
        material = shader is null ? null : new ShaderMaterial { Shader = shader };
        effectRect.Material = material;
        effectRect.Color = Colors.White;
        string kind = info.Duration > 0 ? $"Golpe único · {info.Duration.ToString("0.##", CultureInfo.InvariantCulture)} s (repete)" : "Contínuo (laço)";
        titleLabel.Text = info.Name;
        infoLabel.Text = $"{info.Category} · {kind}\n{info.Description}\n{info.Path.Replace("res://", "Game/")}";
        clock = 0;
        BuildParams();
        int index = filtered.IndexOf(info);
        if (index >= 0 && !list.IsSelected(index)) { list.Select(index); list.EnsureCurrentIsVisible(); }
    }

    private void SetGridMode(bool on)
    {
        gridMode = on;
        viewButton.Text = on ? "Ver um efeito" : "Ver em grade";
        gridScroll.Visible = on;
        effectRect.Visible = !on;
        reference.Visible = !on && reference.Texture is not null;
        if (on) BuildGrid();
        else ClearGrid();
    }

    private void ClearGrid()
    {
        foreach (var child in grid.GetChildren()) child.QueueFree();
        tiles.Clear();
    }

    private void BuildGrid(int tileSize = 170)
    {
        ClearGrid();
        foreach (var info in filtered)
        {
            var shader = ShaderLibraryCatalog.ShaderOf(info);
            if (shader is null) continue;
            var box = new VBoxContainer { CustomMinimumSize = new Vector2(tileSize, tileSize + 22) };
            box.AddThemeConstantOverride("separation", 2);
            var bg = new ColorRect { Color = new Color(0.07f, 0.08f, 0.1f), CustomMinimumSize = new Vector2(tileSize, tileSize), MouseFilter = MouseFilterEnum.Stop, TooltipText = info.Description };
            var mat = new ShaderMaterial { Shader = shader };
            var fx = new ColorRect { Material = mat, Color = Colors.White, AnchorRight = 1, AnchorBottom = 1, MouseFilter = MouseFilterEnum.Ignore };
            bg.AddChild(fx);
            var picked = info;
            bg.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) { Select(picked); SetGridMode(false); }
            };
            box.AddChild(bg);
            var name = new Label { Text = info.Name, ClipText = true, CustomMinimumSize = new Vector2(tileSize, 0) };
            name.AddThemeFontSizeOverride("font_size", 12);
            box.AddChild(name);
            grid.AddChild(box);
            tiles.Add((info, mat));
        }
    }

    // ---------------------------------------------------------------- playback

    private void SetPlaying(bool on)
    {
        playing = on;
        frozenProgress = null;
        playButton.Text = on ? "Pausar" : "Tocar";
    }

    private void Scrubbed(double value)
    {
        if (syncingScrub || current is null) return;
        SetPlaying(false);
        float length = current.Duration > 0 ? current.Duration : 4f;
        clock = (float)value * length;
    }

    public override void _Process(double delta)
    {
        if (playing) clock += (float)delta * speed;
        if (material is not null && current is not null) Drive(material, current, clock);
        foreach (var (info, mat) in tiles) Drive(mat, info, clock);
        if (current is null) return;
        float length = current.Duration > 0 ? current.Duration : 4f;
        float shown = current.Duration > 0 ? Progress(current, clock) : clock % length / length;
        syncingScrub = true;
        scrub.Value = shown;
        syncingScrub = false;
        timeLabel.Text = current.Duration > 0 ? $"{shown * current.Duration:0.00} s" : $"{clock:0.0} s";
    }

    private float Progress(ShaderEffectInfo info, float t)
    {
        if (frozenProgress is { } frozen) return frozen;
        if (!playing) return Math.Clamp(t / info.Duration, 0f, 1f);
        float period = info.Duration + LoopPause;
        return Math.Min(t % period / info.Duration, 1f);
    }

    private void Drive(ShaderMaterial mat, ShaderEffectInfo info, float t)
    {
        float time = frozenProgress is { } f ? 0.6f + f * 3f : t;
        mat.SetShaderParameter("fx_time", time);
        mat.SetShaderParameter("time_sec", time);
        mat.SetShaderParameter("flow_time", time);
        if (info.Duration > 0) mat.SetShaderParameter("progress", Progress(info, t));
    }

    // ---------------------------------------------------------------- parameters

    private void ResetParams()
    {
        if (material?.Shader is not { } shader) return;
        foreach (var p in ShaderLibraryCatalog.Params(shader)) material.SetShaderParameter(p.Name, p.Default);
        BuildParams();
    }

    private void BuildParams()
    {
        foreach (var child in paramBox.GetChildren()) child.QueueFree();
        if (material?.Shader is not { } shader || current is null)
        {
            paramBox.AddChild(new Label { Text = "Shader não carregou (veja o log de erros)." });
            return;
        }
        var parameters = ShaderLibraryCatalog.Params(shader);
        if (parameters.Count == 0) paramBox.AddChild(new Label { Text = "Este shader não tem variáveis ajustáveis." });
        foreach (var p in parameters)
        {
            string label = current.Labels.TryGetValue(p.Name, out var l) ? l : p.Name.Replace('_', ' ');
            var value = material.GetShaderParameter(p.Name);
            if (value.VariantType == Variant.Type.Nil) value = p.Default;
            paramBox.AddChild(ParamControl(p, label, value));
        }
    }

    private Control ParamControl(ShaderLibraryCatalog.Param p, string label, Variant value)
    {
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 1);
        var caption = new Label { Text = label, TooltipText = p.Name, MouseFilter = MouseFilterEnum.Pass };
        caption.AddThemeFontSizeOverride("font_size", 14);
        box.AddChild(caption);
        switch (p.Type)
        {
            case Variant.Type.Float:
            case Variant.Type.Int:
            {
                var (min, max, step) = Range(p, value);
                var row = new HBoxContainer();
                var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter, AllowGreater = true, AllowLesser = true };
                var spin = new SpinBox { MinValue = min, MaxValue = max, Step = step, AllowGreater = true, AllowLesser = true, CustomMinimumSize = new Vector2(96, 0) };
                double v = p.Type == Variant.Type.Int ? value.AsInt64() : value.AsDouble();
                slider.Value = v;
                spin.Value = v;
                bool sync = false;
                void Set(double x, Godot.Range other)
                {
                    if (sync) return;
                    sync = true;
                    other.Value = x;
                    sync = false;
                    material?.SetShaderParameter(p.Name, p.Type == Variant.Type.Int ? Variant.From((int)Math.Round(x)) : Variant.From((float)x));
                }
                slider.ValueChanged += x => Set(x, spin);
                spin.ValueChanged += x => Set(x, slider);
                row.AddChild(slider);
                row.AddChild(spin);
                box.AddChild(row);
                break;
            }
            case Variant.Type.Bool:
            {
                var check = new CheckBox { Text = "Ligado", ButtonPressed = value.AsBool() };
                check.Toggled += on => material?.SetShaderParameter(p.Name, on);
                box.AddChild(check);
                break;
            }
            case Variant.Type.Color:
            {
                var picker = new ColorPickerButton { Color = value.AsColor(), CustomMinimumSize = new Vector2(0, 30), EditAlpha = true };
                picker.ColorChanged += c => material?.SetShaderParameter(p.Name, c);
                box.AddChild(picker);
                break;
            }
            case Variant.Type.Vector2:
            case Variant.Type.Vector3:
            case Variant.Type.Vector4:
            {
                int n = p.Type == Variant.Type.Vector2 ? 2 : p.Type == Variant.Type.Vector3 ? 3 : 4;
                float[] parts = n == 2 ? [value.AsVector2().X, value.AsVector2().Y]
                    : n == 3 ? [value.AsVector3().X, value.AsVector3().Y, value.AsVector3().Z]
                    : [value.AsVector4().X, value.AsVector4().Y, value.AsVector4().Z, value.AsVector4().W];
                var row = new HBoxContainer();
                for (int i = 0; i < n; i++)
                {
                    int axis = i;
                    var spin = new SpinBox { MinValue = -1000, MaxValue = 1000, Step = 0.01, Value = parts[i], SizeFlagsHorizontal = SizeFlags.ExpandFill };
                    spin.ValueChanged += x =>
                    {
                        parts[axis] = (float)x;
                        Variant vec = n == 2 ? new Vector2(parts[0], parts[1]) : n == 3 ? new Vector3(parts[0], parts[1], parts[2]) : new Vector4(parts[0], parts[1], parts[2], parts[3]);
                        material?.SetShaderParameter(p.Name, vec);
                    };
                    row.AddChild(spin);
                }
                box.AddChild(row);
                break;
            }
            default:
                box.AddChild(new Label { Text = $"({p.Type} não editável aqui)", Modulate = IAPunkTheme.Muted });
                break;
        }
        return box;
    }

    private static (double Min, double Max, double Step) Range(ShaderLibraryCatalog.Param p, Variant value)
    {
        if (p.Hint == PropertyHint.Range)
        {
            var parts = p.HintString.Split(',');
            double Parse(int i, double fallback) => i < parts.Length && double.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) ? x : fallback;
            return (Parse(0, 0), Parse(1, 1), Parse(2, p.Type == Variant.Type.Int ? 1 : 0.001));
        }
        double v = p.Type == Variant.Type.Int ? value.AsInt64() : value.AsDouble();
        double span = Math.Max(1, Math.Abs(v) * 3);
        return (v < 0 ? -span : 0, span, p.Type == Variant.Type.Int ? 1 : 0.001);
    }

    // ---------------------------------------------------------------- close

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (e is InputEventKey { Pressed: true, Echo: false, Keycode: Key.Escape })
        {
            GetViewport().SetInputAsHandled();
            Close();
        }
    }

    private void Close()
    {
        Closed?.Invoke();
        QueueFree();
    }
}

/// <summary>Background of the preview: dark, arena-like gradient, checkerboard or light.</summary>
internal sealed partial class ShaderStage : Control
{
    public int Background;

    public override void _Draw()
    {
        var r = new Rect2(Vector2.Zero, Size);
        switch (Background)
        {
            case 1:
                for (int i = 0; i < 24; i++)
                {
                    float y0 = Size.Y * i / 24f;
                    var c = new Color(0.10f, 0.11f, 0.16f).Lerp(new Color(0.30f, 0.22f, 0.20f), i / 23f);
                    DrawRect(new Rect2(0, y0, Size.X, Size.Y / 24f + 1), c);
                }
                DrawRect(new Rect2(0, Size.Y * 0.82f, Size.X, Size.Y * 0.18f), new Color(0.12f, 0.10f, 0.10f));
                break;
            case 2:
                const float cell = 24;
                for (int y = 0; y * cell < Size.Y; y++)
                for (int x = 0; x * cell < Size.X; x++)
                    DrawRect(new Rect2(x * cell, y * cell, cell, cell), (x + y) % 2 == 0 ? new Color(0.22f, 0.22f, 0.24f) : new Color(0.30f, 0.30f, 0.32f));
                break;
            case 3:
                DrawRect(r, new Color(0.82f, 0.80f, 0.76f));
                break;
            default:
                DrawRect(r, new Color(0.05f, 0.055f, 0.07f));
                break;
        }
    }
}
