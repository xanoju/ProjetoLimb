using Godot;
using System.Globalization;

/// <summary>Estúdio independente de criação, preview e exportação de VFX procedurais (PixelFX).</summary>
public partial class VfxStudioView : Control
{
    public event Action? Closed;

    private readonly PixelFxBridge bridge = new();
    private readonly VfxPresetData current = new();
    private readonly List<VfxEffectInfo> filteredEffects = [];
    private readonly List<VfxPresetData> savedPresets = [];

    private VfxEffectInfo? activeEffect;
    private Node2D? activeFxNode;
    private int mountGeneration;
    private bool loadingUi;
    private bool manualStopped;
    private bool autoReplay = true;

    private LineEdit searchInput = null!;
    private LineEdit presetNameInput = null!;
    private OptionButton categorySelect = null!;
    private ItemList effectList = null!;
    private ItemList presetList = null!;
    private Label metaLabel = null!;
    private Label statusLabel = null!;
    private Label customPaletteCaption = null!;
    private Label effectCountLabel = null!;

    private Control stageClip = null!;
    private ColorRect stageBgRect = null!;
    private StageGridOverlay gridOverlay = null!;
    private MannequinBackdropControl mannequinBackdrop = null!;
    private Node2D fxAnchor = null!;
    private Godot.Timer replayTimer = null!;

    private Button playBtn = null!;
    private Button stopBtn = null!;
    private CheckButton autoReplayBtn = null!;
    private CheckButton actToggleBtn = null!;
    private OptionButton renderModeSelect = null!;
    private OptionButton bgModeSelect = null!;
    private OptionButton mannequinModeSelect = null!;

    private OptionButton paletteSelect = null!;
    private HBoxContainer paletteSwatchBar = null!;
    private HBoxContainer customColorRow = null!;
    private readonly List<ColorPickerButton> customPickers = [];
    private Button? pixelSavePresetBtn;
    private PanelContainer pixelLeftPanel = null!, pixelCenterPanel = null!, pixelRightPanel = null!;
    private SpinBox zoomSpin = null!;
    private SpinBox seedSpin = null!;
    private SpinBox speedSpin = null!;
    private SpinBox angleSpin = null!;
    private SpinBox lightSpin = null!;
    private OptionButton layerSelect = null!;
    private CheckButton flipCheck = null!;
    private CheckButton additiveCheck = null!;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Stop;
        Theme = StudioWorkbenchUi.Theme();
        Theme.DefaultFontSize = 18;

        replayTimer = new Godot.Timer { Name = "VfxReplayTimer", OneShot = true, WaitTime = 0.45 };
        AddChild(replayTimer);
        replayTimer.Timeout += OnReplayTimerTimeout;

        BuildLayout();
        PopulateCategories();
        PopulatePalettes();
        ApplyFilter();
        RefreshPresetsList();

        string initialId = bridge.FindEffect("melee/sword-slash") is not null
            ? "melee/sword-slash"
            : bridge.Effects.FirstOrDefault()?.Id ?? "";
        if (!string.IsNullOrEmpty(initialId))
            SelectEffectById(initialId);

        UpdateStatus($"Catálogo carregado: {bridge.Effects.Count} efeitos em {bridge.Categories.Count} categorias.", false);
    }

    public override void _Process(double delta)
    {
        UpdateBattleWind(delta);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            CloseStudio();
            GetViewport().SetInputAsHandled();
        }
    }

    private void CloseStudio()
    {
        replayTimer.Stop();
        ClearFxNode();
        Closed?.Invoke();
        QueueFree();
    }

    private void BuildLayout()
    {
        var workbench = new AuthoringWorkbench { Name = "VfxWorkbench" };
        AddChild(workbench);
        IAPunkWorkshopTheme.Backdrop(workbench);

        var outer = new MarginContainer();
        outer.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        foreach (string side in new[] { "left", "right", "top", "bottom" })
            outer.AddThemeConstantOverride("margin_" + side, 12);
        workbench.AddChild(outer);

        var rootCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rootCol.AddThemeConstantOverride("separation", 10);
        outer.AddChild(rootCol);

        // Top Bar
        var topBar = IAPunkWorkshopTheme.Toolbar(rootCol, "VfxTopBar", IAPunkTile.Clash);
        topBar.AddThemeConstantOverride("separation", 10);

        var titleCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titleCol.AddThemeConstantOverride("separation", 1);
        topBar.AddChild(titleCol);
        var titleLbl = IAPunkWorkshopTheme.Heading(MakeLabel("VFX STUDIO · PIXELFX", 28, IAPunkTheme.Bone));
        titleCol.AddChild(titleLbl);
        effectCountLabel = MakeLabel($"{bridge.Effects.Count} efeitos procedurais · PixelFx2D & SpriteFrames", 13, IAPunkTheme.Muted);
        titleCol.AddChild(effectCountLabel);

        pixelModeBtn = MakeButton("VfxModePixel", "PixelFX (Sprites)", () => SetStudioMode(VfxStudioMode.PixelFx), minW: 158, minH: 44);
        topBar.AddChild(pixelModeBtn);

        battleWindModeBtn = MakeButton("VfxModeBattleWind", "Battle FX · Vento", () => SetStudioMode(VfxStudioMode.BattleWind), minW: 164, minH: 44);
        IAPunkWorkshopTheme.Emphasize(battleWindModeBtn, IAPunkTile.Clash);
        topBar.AddChild(battleWindModeBtn);

        auraModeBtn = MakeButton("VfxModeAura", "Aura Espiral", () => SetStudioMode(VfxStudioMode.SpiralAura), minW: 146, minH: 44);
        IAPunkWorkshopTheme.Emphasize(auraModeBtn, IAPunkTile.Player);
        topBar.AddChild(auraModeBtn);

        presetNameInput = new LineEdit
        {
            Name = "VfxPresetName",
            PlaceholderText = "Nome do preset / export...",
            CustomMinimumSize = new Vector2(230, 44)
        };
        presetNameInput.AddThemeFontSizeOverride("font_size", 20);
        topBar.AddChild(presetNameInput);

        pixelSavePresetBtn = MakeButton("VfxSavePreset", "Salvar preset", SaveCurrentPreset, minW: 164, minH: 46);
        IAPunkWorkshopTheme.Emphasize(pixelSavePresetBtn, IAPunkTile.Player);
        topBar.AddChild(pixelSavePresetBtn);

        var backBtn = MakeButton("VfxBackButton", "Voltar ao menu", CloseStudio, minW: 176, minH: 46);
        topBar.AddChild(backBtn);

        // Main 3-Column Body
        var columns = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        columns.AddThemeConstantOverride("separation", 12);
        rootCol.AddChild(columns);

        BuildLeftCatalogPanel(columns);
        BuildCenterStagePanel(columns);
        BuildRightInspectorPanel(columns);
        BuildBattleWindPanels(columns);
        BuildAuraStudioPanels(columns);
        AuthoringUiStyle.Apply(workbench);
    }

    private void BuildLeftCatalogPanel(HBoxContainer columns)
    {
        pixelLeftPanel = new PanelContainer
        {
            Name = "VfxCatalogPanel",
            CustomMinimumSize = new Vector2(334, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var panel = pixelLeftPanel;
        panel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 12, 10, compact: true));
        columns.AddChild(panel);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        col.AddChild(IAPunkWorkshopTheme.Caption(MakeLabel("CATÁLOGO & PRESETS", 19, IAPunkTheme.InkText)));

        searchInput = new LineEdit
        {
            Name = "VfxSearch",
            PlaceholderText = "Buscar (ex: slash, fire, plasma)...",
            CustomMinimumSize = new Vector2(0, 44),
            ClearButtonEnabled = true
        };
        searchInput.AddThemeFontSizeOverride("font_size", 20);
        searchInput.TextChanged += _ => ApplyFilter();
        col.AddChild(searchInput);

        categorySelect = new OptionButton
        {
            Name = "VfxCategorySelect",
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        categorySelect.AddThemeFontSizeOverride("font_size", 18);
        categorySelect.ItemSelected += _ => ApplyFilter();
        col.AddChild(categorySelect);

        effectList = new ItemList
        {
            Name = "VfxEffectList",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            AllowReselect = true
        };
        effectList.AddThemeFontSizeOverride("font_size", 17);
        effectList.ItemSelected += idx => OnEffectListSelected((int)idx);
        col.AddChild(effectList);

        col.AddChild(new HSeparator());

        col.AddChild(MakeLabel("Presets salvos", 16, IAPunkTheme.Hazard));

        presetList = new ItemList
        {
            Name = "VfxPresetList",
            CustomMinimumSize = new Vector2(0, 132),
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            AllowReselect = true
        };
        presetList.AddThemeFontSizeOverride("font_size", 17);
        presetList.ItemActivated += idx => LoadPresetAt((int)idx);
        col.AddChild(presetList);

        var presetBtns = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        presetBtns.AddThemeConstantOverride("separation", 8);
        col.AddChild(presetBtns);

        var loadBtn = MakeButton("VfxLoadPreset", "Carregar", LoadSelectedPreset, minW: 0, minH: 44);
        loadBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        presetBtns.AddChild(loadBtn);

        var delBtn = MakeButton("VfxDeletePreset", "Excluir", DeleteSelectedPreset, minW: 0, minH: 44);
        delBtn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        presetBtns.AddChild(delBtn);
    }

    private void BuildCenterStagePanel(HBoxContainer columns)
    {
        pixelCenterPanel = new PanelContainer
        {
            Name = "VfxStagePanel",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var panel = pixelCenterPanel;
        panel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Player, 12, 10, compact: true));
        columns.AddChild(panel);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        panel.AddChild(col);

        metaLabel = MakeLabel("Selecione um efeito na lista...", 14, IAPunkTheme.Bone);
        metaLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(metaLabel);

        var stageFrame = new PanelContainer
        {
            Name = "VfxStageFrame",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        stageFrame.AddThemeStyleboxOverride("panel", IAPunkTheme.InkedWell(new Color("0b0d13"), IAPunkTheme.Ink, 4, 4, 3, 4));
        col.AddChild(stageFrame);

        stageClip = new Control
        {
            Name = "VfxStageViewport",
            ClipContents = true,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            MouseFilter = MouseFilterEnum.Stop
        };
        stageClip.Resized += UpdateAnchorTransform;
        stageFrame.AddChild(stageClip);

        stageBgRect = new ColorRect { Color = new Color("0d1018"), MouseFilter = MouseFilterEnum.Ignore };
        stageBgRect.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stageClip.AddChild(stageBgRect);

        gridOverlay = new StageGridOverlay { MouseFilter = MouseFilterEnum.Ignore };
        gridOverlay.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stageClip.AddChild(gridOverlay);

        mannequinBackdrop = new MannequinBackdropControl
        {
            Name = "VfxMannequin",
            Role = "idle",
            Opacity = 0.32f,
            BottomMargin = 56f,
            DrawGroundLine = true,
            Visible = false
        };
        mannequinBackdrop.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        stageClip.AddChild(mannequinBackdrop);

        fxAnchor = new Node2D
        {
            Name = "VfxAnchor",
            TextureFilter = TextureFilterEnum.Nearest
        };
        stageClip.AddChild(fxAnchor);

        // Controls row 1: playback + act
        var row1 = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row1.AddThemeConstantOverride("h_separation", 8);
        row1.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(row1);

        playBtn = MakeButton("VfxPlayBtn", "▶ Replay", ReplayEffect, minW: 136, minH: 44);
        IAPunkWorkshopTheme.Emphasize(playBtn, IAPunkTile.Clash);
        row1.AddChild(playBtn);

        stopBtn = MakeButton("VfxStopBtn", "⏹ Parar", StopEffect, minW: 120, minH: 44);
        row1.AddChild(stopBtn);

        autoReplayBtn = MakeToggle("VfxAutoReplay", "Auto-replay", true, pressed => { autoReplay = pressed; });
        row1.AddChild(autoReplayBtn);

        actToggleBtn = MakeToggle("VfxActToggle", "Act (boneco + alvo)", false, pressed =>
        {
            if (loadingUi) return;
            current.ActMode = pressed;
            MountEffect();
        });
        actToggleBtn.Disabled = true;
        row1.AddChild(actToggleBtn);

        // Controls row 2: mode + bg + mannequin
        var row2 = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row2.AddThemeConstantOverride("h_separation", 8);
        row2.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(row2);

        renderModeSelect = new OptionButton { Name = "VfxRenderMode", CustomMinimumSize = new Vector2(176, 44) };
        renderModeSelect.AddThemeFontSizeOverride("font_size", 18);
        renderModeSelect.AddItem("Modo: BAKED", 0);
        renderModeSelect.AddItem("Modo: LIVE", 1);
        renderModeSelect.ItemSelected += idx =>
        {
            if (loadingUi) return;
            current.Mode = (int)idx;
            MountEffect();
        };
        row2.AddChild(renderModeSelect);

        bgModeSelect = new OptionButton { Name = "VfxBgMode", CustomMinimumSize = new Vector2(210, 44) };
        bgModeSelect.AddThemeFontSizeOverride("font_size", 18);
        bgModeSelect.AddItem("Fundo: Escuro", 0);
        bgModeSelect.AddItem("Fundo: Quadriculado", 1);
        bgModeSelect.AddItem("Fundo: Claro", 2);
        bgModeSelect.ItemSelected += idx => ApplyStageBackground((int)idx);
        row2.AddChild(bgModeSelect);

        mannequinModeSelect = new OptionButton { Name = "VfxMannequinMode", CustomMinimumSize = new Vector2(218, 44) };
        mannequinModeSelect.AddThemeFontSizeOverride("font_size", 18);
        mannequinModeSelect.AddItem("Manequim: Oculto", 0);
        mannequinModeSelect.AddItem("Manequim: Parado", 1);
        mannequinModeSelect.AddItem("Manequim: Dash", 2);
        mannequinModeSelect.ItemSelected += idx => ApplyMannequinMode((int)idx);
        row2.AddChild(mannequinModeSelect);
    }

    private void BuildRightInspectorPanel(HBoxContainer columns)
    {
        pixelRightPanel = new PanelContainer
        {
            Name = "VfxInspectorPanel",
            CustomMinimumSize = new Vector2(388, 0),
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        var panel = pixelRightPanel;
        panel.AddThemeStyleboxOverride("panel", IAPunkWorkshopTheme.Frame(IAPunkTile.Tool, 10, 10, compact: true));
        columns.AddChild(panel);

        var scroller = new ScrollContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill,
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        panel.AddChild(scroller);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        scroller.AddChild(col);

        col.AddChild(IAPunkWorkshopTheme.Caption(MakeLabel("PARÂMETROS & EXPORTAÇÃO", 19, IAPunkTheme.InkText)));

        // Palette Section
        col.AddChild(MakeLabel("Paleta de cores", 16, IAPunkTheme.Hazard));
        paletteSelect = new OptionButton
        {
            Name = "VfxPaletteSelect",
            CustomMinimumSize = new Vector2(0, 44),
            SizeFlagsHorizontal = SizeFlags.ExpandFill
        };
        paletteSelect.AddThemeFontSizeOverride("font_size", 18);
        paletteSelect.ItemSelected += OnPaletteSelected;
        col.AddChild(paletteSelect);

        paletteSwatchBar = new HBoxContainer { CustomMinimumSize = new Vector2(0, 16) };
        paletteSwatchBar.AddThemeConstantOverride("separation", 3);
        col.AddChild(paletteSwatchBar);

        customPaletteCaption = MakeLabel("Rampa personalizada (escuro → brilho):", 13, IAPunkTheme.Muted);
        customPaletteCaption.Visible = false;
        col.AddChild(customPaletteCaption);

        customColorRow = new HBoxContainer { Visible = false };
        customColorRow.AddThemeConstantOverride("separation", 4);
        col.AddChild(customColorRow);

        for (int i = 0; i < current.CustomPaletteHex.Length; i++)
        {
            int colorIdx = i;
            var picker = new ColorPickerButton
            {
                Name = $"VfxCustomColor{i}",
                CustomMinimumSize = new Vector2(46, 44),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Color = new Color(current.CustomPaletteHex[i]),
                EditAlpha = false
            };
            picker.ColorChanged += c =>
            {
                current.CustomPaletteHex[colorIdx] = "#" + c.ToHtml(false);
                UpdatePaletteSwatches();
                if (!loadingUi && current.PalettePreset == PixelFxBridge.CustomPaletteKey)
                    MountEffect();
            };
            customPickers.Add(picker);
            customColorRow.AddChild(picker);
        }

        col.AddChild(new HSeparator());

        // Numeric Parameters
        zoomSpin = AddParamRow(col, "Zoom ×", "VfxZoom", 1.0, 6.0, 0.5, 3.0, v =>
        {
            current.Zoom = v;
            UpdateAnchorTransform();
        });

        // Seed row with Randomize button
        var seedRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        seedRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(seedRow);
        var seedLbl = MakeLabel("Seed (-1 padrão)", 15, IAPunkTheme.Paper);
        seedLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        seedRow.AddChild(seedLbl);
        seedSpin = new SpinBox
        {
            Name = "VfxSeed",
            MinValue = -1,
            MaxValue = 9999,
            Step = 1,
            Value = -1,
            CustomMinimumSize = new Vector2(112, 46)
        };
        seedSpin.ValueChanged += v =>
        {
            if (loadingUi) return;
            current.Seed = (int)v;
            MountEffect();
        };
        seedRow.AddChild(seedSpin);
        var randSeedBtn = MakeButton("VfxRandomSeed", "🎲", () =>
        {
            seedSpin.Value = Random.Shared.Next(1, 9999);
        }, minW: 48, minH: 46);
        randSeedBtn.TooltipText = "Sortear nova seed";
        seedRow.AddChild(randSeedBtn);

        speedSpin = AddParamRow(col, "Velocidade ×", "VfxSpeed", 0.1, 4.0, 0.1, 1.0, v =>
        {
            current.SpeedScale = v;
            if (IsInstanceValid(activeFxNode))
                activeFxNode!.Set("speed_scale", (float)v);
        });

        angleSpin = AddParamRow(col, "Ângulo (°)", "VfxAngle", -180, 180, 5, 0, v =>
        {
            current.AngleDeg = v;
            MountEffect();
        });

        lightSpin = AddParamRow(col, "Brilho (Light)", "VfxLight", 0.0, 3.0, 0.1, 1.0, v =>
        {
            current.Light = v;
            MountEffect();
        });

        var layerRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        layerRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(layerRow);
        var layerLbl = MakeLabel("Camada", 15, IAPunkTheme.Paper);
        layerLbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        layerRow.AddChild(layerLbl);
        layerSelect = new OptionButton { Name = "VfxLayer", CustomMinimumSize = new Vector2(156, 44) };
        layerSelect.AddThemeFontSizeOverride("font_size", 18);
        layerSelect.AddItem("Ambas", 0);
        layerSelect.AddItem("Atrás", 1);
        layerSelect.AddItem("Frente", 2);
        layerSelect.ItemSelected += idx =>
        {
            if (loadingUi) return;
            current.Layer = (int)idx;
            MountEffect();
        };
        layerRow.AddChild(layerSelect);

        flipCheck = MakeToggle("VfxFlip", "Espelhar (Flip)", false, v =>
        {
            if (loadingUi) return;
            current.Flip = v;
            MountEffect();
        });
        col.AddChild(flipCheck);

        additiveCheck = MakeToggle("VfxAdditiveLight", "Luz aditiva separada", true, v =>
        {
            if (loadingUi) return;
            current.AdditiveLight = v;
            MountEffect();
        });
        col.AddChild(additiveCheck);

        var resetBtn = MakeButton("VfxResetParams", "Restaurar parâmetros", ResetParameters, minW: 0, minH: 46);
        col.AddChild(resetBtn);

        col.AddChild(new HSeparator());

        col.AddChild(MakeLabel("Exportar VFX pronto", 16, IAPunkTheme.Hazard));

        var exportSheetBtn = MakeButton("VfxExportSheet", "Exportar Sprite Sheet (PNG + JSON)", ExportSpriteSheet, minW: 0, minH: 46);
        IAPunkWorkshopTheme.Emphasize(exportSheetBtn, IAPunkTile.Player);
        col.AddChild(exportSheetBtn);

        var exportTresBtn = MakeButton("VfxExportTres", "Exportar SpriteFrames (.tres)", ExportSpriteFrames, minW: 0, minH: 46);
        IAPunkWorkshopTheme.Emphasize(exportTresBtn, IAPunkTile.Clash);
        col.AddChild(exportTresBtn);

        statusLabel = MakeLabel("", 13, IAPunkTheme.Muted);
        statusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        col.AddChild(statusLabel);
    }

    private SpinBox AddParamRow(VBoxContainer parent, string labelText, string controlName, double min, double max, double step, double initial, Action<double> onChanged)
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 6);
        parent.AddChild(row);

        var lbl = MakeLabel(labelText, 15, IAPunkTheme.Paper);
        lbl.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        row.AddChild(lbl);

        var spin = new SpinBox
        {
            Name = controlName,
            MinValue = min,
            MaxValue = max,
            Step = step,
            Value = initial,
            CustomMinimumSize = new Vector2(132, 46)
        };
        spin.ValueChanged += v =>
        {
            if (!loadingUi)
                onChanged(v);
        };
        row.AddChild(spin);
        return spin;
    }

    private void PopulateCategories()
    {
        categorySelect.Clear();
        categorySelect.AddItem($"Todas ({bridge.Effects.Count})", 0);
        categorySelect.SetItemMetadata(0, "");
        int idx = 1;
        foreach (var cat in bridge.Categories)
        {
            categorySelect.AddItem($"{cat.Name} ({cat.Count})", idx);
            categorySelect.SetItemMetadata(idx, cat.Id);
            idx++;
        }
    }

    private void PopulatePalettes()
    {
        paletteSelect.Clear();
        paletteSelect.AddItem("(Original do efeito)", 0);
        paletteSelect.SetItemMetadata(0, "");
        int idx = 1;
        foreach (var pal in bridge.Palettes)
        {
            paletteSelect.AddItem(pal.Name, idx);
            paletteSelect.SetItemMetadata(idx, pal.Name);
            idx++;
        }
        paletteSelect.AddItem("Personalizada (5 cores)", idx);
        paletteSelect.SetItemMetadata(idx, PixelFxBridge.CustomPaletteKey);
        UpdatePaletteSwatches();
    }

    private void ApplyFilter()
    {
        string query = searchInput.Text.Trim();
        int selectedCatIdx = Math.Max(0, categorySelect.Selected);
        string selectedCat = categorySelect.ItemCount > 0 ? categorySelect.GetItemMetadata(selectedCatIdx).AsString() : "";

        filteredEffects.Clear();
        effectList.Clear();

        foreach (var fx in bridge.Effects)
        {
            if (!string.IsNullOrEmpty(selectedCat) && !string.Equals(fx.Category, selectedCat, StringComparison.Ordinal))
                continue;
            if (!string.IsNullOrEmpty(query)
                && !fx.Id.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !fx.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                continue;

            filteredEffects.Add(fx);
            string tags = fx.HasAct ? " [ACT]" : fx.Loop ? " [LOOP]" : "";
            int row = effectList.AddItem($"{fx.Id}{tags}");
            effectList.SetItemTooltip(row, $"{fx.Name} · {fx.Size.X}×{fx.Size.Y} · {fx.Duration:0.00}s ({fx.Kind})");
            if (activeEffect is not null && string.Equals(activeEffect.Id, fx.Id, StringComparison.Ordinal))
                effectList.Select(row);
        }
    }

    private void OnEffectListSelected(int index)
    {
        if (index < 0 || index >= filteredEffects.Count) return;
        SelectEffect(filteredEffects[index]);
    }

    public bool SelectEffectById(string effectId)
    {
        var fx = bridge.FindEffect(effectId);
        if (fx is null) return false;
        SelectEffect(fx);
        for (int i = 0; i < filteredEffects.Count; i++)
        {
            if (string.Equals(filteredEffects[i].Id, effectId, StringComparison.Ordinal))
            {
                effectList.Select(i);
                effectList.EnsureCurrentIsVisible();
                break;
            }
        }
        return true;
    }

    private void SelectEffect(VfxEffectInfo info)
    {
        activeEffect = info;
        current.EffectId = info.Id;

        loadingUi = true;
        actToggleBtn.Disabled = !info.HasAct;
        if (!info.HasAct && current.ActMode)
        {
            current.ActMode = false;
            actToggleBtn.ButtonPressed = false;
        }
        loadingUi = false;

        string loopText = info.Loop ? "Loop contínuo" : $"One-shot ({info.Duration:0.00}s)";
        string actText = info.HasAct ? " · " + bridge.DescribeActTiming(info.Id) : "";
        string defaultTag = info.Id == FrameVfxDrawing.DefaultYellowCollisionEffectId ? "  ·  ★ PADRÃO: COLISÃO AMARELA" : "";
        metaLabel.Text = $"{info.Id}  ·  {info.Size.X}×{info.Size.Y} px  ·  {loopText}  ·  {info.Kind}{actText}{defaultTag}";

        MountEffect();
    }

    private void MountEffect()
    {
        if (activeEffect is null) return;
        mountGeneration++;
        int gen = mountGeneration;
        manualStopped = false;
        replayTimer.Stop();
        ClearFxNode();

        Node2D fxNode = current.ActMode && activeEffect.HasAct
            ? bridge.CreatePixelFxAct2D(current, showBody: true, showTarget: true)
            : bridge.CreatePixelFx2D(current);

        fxNode.Connect("finished", Callable.From(() => OnFxFinished(gen)));
        activeFxNode = fxNode;
        fxAnchor.AddChild(fxNode);
        UpdateAnchorTransform();
    }

    private void ClearFxNode()
    {
        if (IsInstanceValid(activeFxNode))
        {
            fxAnchor.RemoveChild(activeFxNode!);
            activeFxNode!.QueueFree();
        }
        activeFxNode = null;
    }

    private void OnFxFinished(int generation)
    {
        if (generation != mountGeneration || manualStopped || !autoReplay)
            return;
        if (activeEffect is null || (activeEffect.Loop && !current.ActMode))
            return;
        replayTimer.Start(0.45);
    }

    private void OnReplayTimerTimeout()
    {
        if (manualStopped || !autoReplay || !IsInstanceValid(activeFxNode))
            return;
        activeFxNode!.Call("play");
    }

    private void ReplayEffect()
    {
        manualStopped = false;
        replayTimer.Stop();
        MountEffect();
    }

    private void StopEffect()
    {
        manualStopped = true;
        replayTimer.Stop();
        if (IsInstanceValid(activeFxNode))
            activeFxNode!.Call("stop");
    }

    private void UpdateAnchorTransform()
    {
        if (!IsInstanceValid(stageClip) || !IsInstanceValid(fxAnchor))
            return;
        float zoom = (float)current.Zoom;
        fxAnchor.Scale = new Vector2(zoom, zoom);

        Vector2 stageCenter = stageClip.Size * 0.5f;
        Vector2 anchorPos = stageCenter;

        if (activeEffect is not null)
        {
            if (current.ActMode && IsInstanceValid(activeFxNode))
            {
                Vector2 pivot = bridge.GetActPivotOffset(activeFxNode!);
                int fw = 240;
                int fh = 150;
                var frameVar = activeFxNode!.Get("_frame");
                if (frameVar.VariantType == Variant.Type.Object && frameVar.AsGodotObject() is { } frameObj)
                {
                    fw = Math.Max(32, frameObj.Get("w").AsInt32());
                    fh = Math.Max(32, frameObj.Get("h").AsInt32());
                }
                Vector2 actLocalCenter = new Vector2(fw * 0.5f, fh * 0.5f) - pivot;
                anchorPos = stageCenter - actLocalCenter * zoom;
            }
            else
            {
                Vector2 localCenter = new Vector2(activeEffect.Size.X * 0.5f, activeEffect.Size.Y * 0.5f)
                    - new Vector2(activeEffect.Origin.X, activeEffect.Origin.Y);
                anchorPos = stageCenter - localCenter * zoom;
            }
        }

        fxAnchor.Position = anchorPos;
        gridOverlay.OriginPoint = anchorPos;
        gridOverlay.QueueRedraw();
    }

    private void ApplyStageBackground(int modeIdx)
    {
        stageBgRect.Color = modeIdx switch
        {
            1 => new Color("1b2029"),
            2 => new Color("cfd5df"),
            _ => new Color("0d1018")
        };
        gridOverlay.CheckerMode = modeIdx == 1;
        gridOverlay.LightBg = modeIdx == 2;
        gridOverlay.QueueRedraw();
    }

    private void ApplyMannequinMode(int modeIdx)
    {
        if (modeIdx == 0)
        {
            mannequinBackdrop.Visible = false;
        }
        else
        {
            mannequinBackdrop.Role = modeIdx == 2 ? "dash" : "idle";
            mannequinBackdrop.Visible = true;
            mannequinBackdrop.QueueRedraw();
        }
    }

    private void OnPaletteSelected(long index)
    {
        string key = paletteSelect.GetItemMetadata((int)index).AsString();
        bool isCustom = key == PixelFxBridge.CustomPaletteKey;
        customPaletteCaption.Visible = isCustom;
        customColorRow.Visible = isCustom;
        if (!loadingUi)
        {
            current.PalettePreset = key;
            UpdatePaletteSwatches();
            MountEffect();
        }
    }

    private void UpdatePaletteSwatches()
    {
        foreach (Node child in paletteSwatchBar.GetChildren())
        {
            paletteSwatchBar.RemoveChild(child);
            child.QueueFree();
        }

        string[]? hexes = current.PalettePreset == PixelFxBridge.CustomPaletteKey
            ? current.CustomPaletteHex
            : bridge.Palettes.FirstOrDefault(p => p.Name == current.PalettePreset)?.HexColors;

        if (hexes is null)
        {
            paletteSwatchBar.Visible = false;
            return;
        }

        paletteSwatchBar.Visible = true;
        foreach (string h in hexes)
        {
            paletteSwatchBar.AddChild(new ColorRect
            {
                Color = new Color(h),
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(12, 12),
                MouseFilter = MouseFilterEnum.Ignore
            });
        }
    }

    private void ResetParameters()
    {
        loadingUi = true;
        current.PalettePreset = "";
        current.Seed = -1;
        current.Flip = false;
        current.SpeedScale = 1.0;
        current.AngleDeg = 0.0;
        current.Light = 1.0;
        current.Layer = 0;
        current.AdditiveLight = true;
        current.Mode = 0;
        current.ActMode = false;
        current.Zoom = 3.0;

        paletteSelect.Select(0);
        customPaletteCaption.Visible = false;
        customColorRow.Visible = false;
        seedSpin.Value = -1;
        speedSpin.Value = 1.0;
        angleSpin.Value = 0.0;
        lightSpin.Value = 1.0;
        layerSelect.Select(0);
        flipCheck.ButtonPressed = false;
        additiveCheck.ButtonPressed = true;
        renderModeSelect.Select(0);
        actToggleBtn.ButtonPressed = false;
        zoomSpin.Value = 3.0;
        loadingUi = false;

        UpdatePaletteSwatches();
        MountEffect();
        UpdateStatus("Parâmetros restaurados para o padrão do efeito.", false);
    }

    private void SyncControlsFromPreset(VfxPresetData preset)
    {
        loadingUi = true;
        current.Name = preset.Name;
        current.EffectId = preset.EffectId;
        current.PalettePreset = preset.PalettePreset;
        current.CustomPaletteHex = [.. preset.CustomPaletteHex];
        current.Seed = preset.Seed;
        current.Flip = preset.Flip;
        current.SpeedScale = preset.SpeedScale;
        current.AngleDeg = preset.AngleDeg;
        current.Light = preset.Light;
        current.Layer = preset.Layer;
        current.AdditiveLight = preset.AdditiveLight;
        current.Mode = preset.Mode;
        current.ActMode = preset.ActMode;
        current.Zoom = preset.Zoom;

        presetNameInput.Text = preset.Name;

        int palIdx = 0;
        for (int i = 0; i < paletteSelect.ItemCount; i++)
        {
            if (paletteSelect.GetItemMetadata(i).AsString() == preset.PalettePreset)
            {
                palIdx = i;
                break;
            }
        }
        paletteSelect.Select(palIdx);
        bool isCustom = preset.PalettePreset == PixelFxBridge.CustomPaletteKey;
        customPaletteCaption.Visible = isCustom;
        customColorRow.Visible = isCustom;
        for (int i = 0; i < customPickers.Count && i < preset.CustomPaletteHex.Length; i++)
            customPickers[i].Color = new Color(preset.CustomPaletteHex[i]);

        seedSpin.Value = preset.Seed;
        speedSpin.Value = preset.SpeedScale;
        angleSpin.Value = preset.AngleDeg;
        lightSpin.Value = preset.Light;
        layerSelect.Select(Math.Clamp(preset.Layer, 0, 2));
        flipCheck.ButtonPressed = preset.Flip;
        additiveCheck.ButtonPressed = preset.AdditiveLight;
        renderModeSelect.Select(Math.Clamp(preset.Mode, 0, 1));
        zoomSpin.Value = preset.Zoom;
        actToggleBtn.ButtonPressed = preset.ActMode;
        loadingUi = false;

        UpdatePaletteSwatches();
        if (!SelectEffectById(preset.EffectId))
            UpdateStatus($"Efeito do preset não encontrado: {preset.EffectId}", true);
        else
            MountEffect();
    }

    private void SaveCurrentPreset()
    {
        if (activeEffect is null) return;
        string name = presetNameInput.Text.Trim();
        if (string.IsNullOrEmpty(name))
        {
            name = activeEffect.Id.Replace('/', '_');
            presetNameInput.Text = name;
        }
        current.Name = name;
        string path = bridge.SavePreset(current);
        RefreshPresetsList(name);
        UpdateStatus($"Preset salvo: {path}", false);
    }

    private void RefreshPresetsList(string? selectName = null)
    {
        savedPresets.Clear();
        savedPresets.AddRange(bridge.LoadAllPresets());
        presetList.Clear();
        for (int i = 0; i < savedPresets.Count; i++)
        {
            var p = savedPresets[i];
            int row = presetList.AddItem($"{p.Name} ({p.EffectId})");
            if (!string.IsNullOrEmpty(selectName) && string.Equals(p.Name, selectName, StringComparison.OrdinalIgnoreCase))
                presetList.Select(row);
        }
    }

    private void LoadSelectedPreset()
    {
        int[] sel = presetList.GetSelectedItems();
        if (sel.Length == 0)
        {
            UpdateStatus("Selecione um preset na lista primeiro.", true);
            return;
        }
        LoadPresetAt(sel[0]);
    }

    private void LoadPresetAt(int index)
    {
        if (index < 0 || index >= savedPresets.Count) return;
        var p = savedPresets[index];
        SyncControlsFromPreset(p);
        UpdateStatus($"Preset carregado: {p.Name}", false);
    }

    private void DeleteSelectedPreset()
    {
        int[] sel = presetList.GetSelectedItems();
        if (sel.Length == 0) return;
        int idx = sel[0];
        if (idx < 0 || idx >= savedPresets.Count) return;
        string name = savedPresets[idx].Name;
        if (bridge.DeletePreset(name))
        {
            RefreshPresetsList();
            UpdateStatus($"Preset excluído: {name}", false);
        }
    }

    private void ExportSpriteSheet()
    {
        if (activeEffect is null) return;
        current.Name = presetNameInput.Text.Trim();
        var res = bridge.ExportSpriteSheet(current);
        UpdateStatus($"Sprite Sheet PNG+JSON exportado ({res.FrameCount} frames {res.FrameSize.X}×{res.FrameSize.Y} @ {res.Fps.ToString("0.#", CultureInfo.InvariantCulture)} fps): {res.OutputDir}", false);
    }

    private void ExportSpriteFrames()
    {
        if (activeEffect is null) return;
        current.Name = presetNameInput.Text.Trim();
        var res = bridge.ExportSpriteFramesTres(current);
        UpdateStatus($"SpriteFrames .tres exportado ({res.FrameCount} frames): {res.Files[0]}", false);
    }

    private void UpdateStatus(string message, bool isError)
    {
        statusLabel.Text = message;
        statusLabel.AddThemeColorOverride("font_color", isError ? new Color("f08a7e") : IAPunkTheme.Muted);
    }

    private static Label MakeLabel(string text, int fontSize, Color color)
    {
        var l = new Label { Text = text, VerticalAlignment = VerticalAlignment.Center };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private static Button MakeButton(string name, string text, Action onPressed, int minW = 112, int minH = 44)
    {
        var b = new Button
        {
            Name = name,
            Text = text,
            CustomMinimumSize = new Vector2(minW, minH),
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        b.AddThemeFontSizeOverride("font_size", 20);
        b.Pressed += onPressed;
        return b;
    }

    private static CheckButton MakeToggle(string name, string text, bool initial, Action<bool> onToggled)
    {
        var t = new CheckButton
        {
            Name = name,
            Text = text,
            ButtonPressed = initial,
            CustomMinimumSize = new Vector2(0, 46),
            MouseDefaultCursorShape = CursorShape.PointingHand
        };
        t.AddThemeFontSizeOverride("font_size", 18);
        var normalBox = IAPunkTheme.InkedPlate(new Color("242933"), 10, 6);
        var hoverBox = IAPunkTheme.InkedPlate(new Color("323947"), 10, 6, outline: IAPunkTheme.Hazard);
        var onBox = IAPunkTheme.InkedPlate(new Color("2b353f"), 10, 6, outline: IAPunkTheme.Hazard);
        var disabledBox = IAPunkTheme.InkedPlate(new Color("1e2229"), 10, 6, outline: new Color("16181d"));
        t.AddThemeStyleboxOverride("normal", normalBox);
        t.AddThemeStyleboxOverride("hover", hoverBox);
        t.AddThemeStyleboxOverride("pressed", onBox);
        t.AddThemeStyleboxOverride("hover_pressed", onBox);
        t.AddThemeStyleboxOverride("disabled", disabledBox);
        t.AddThemeColorOverride("font_color", IAPunkTheme.Paper);
        t.AddThemeColorOverride("font_hover_color", Colors.White);
        t.AddThemeColorOverride("font_pressed_color", IAPunkTheme.Hazard);
        t.AddThemeColorOverride("font_hover_pressed_color", Colors.White);
        t.AddThemeColorOverride("font_focus_color", IAPunkTheme.Paper);
        t.AddThemeColorOverride("font_disabled_color", new Color("7b828c"));
        t.Toggled += v => onToggled(v);
        return t;
    }

    private sealed partial class StageGridOverlay : Control
    {
        public Vector2 OriginPoint { get; set; }
        public bool CheckerMode { get; set; }
        public bool LightBg { get; set; }

        public override void _Draw()
        {
            if (CheckerMode)
            {
                const int cell = 24;
                var a = new Color(1f, 1f, 1f, 0.045f);
                int cols = (int)Math.Ceiling(Size.X / cell);
                int rows = (int)Math.Ceiling(Size.Y / cell);
                for (int y = 0; y < rows; y++)
                {
                    for (int x = 0; x < cols; x++)
                    {
                        if (((x + y) & 1) == 0)
                            DrawRect(new Rect2(x * cell, y * cell, cell, cell), a);
                    }
                }
            }

            if (OriginPoint != Vector2.Zero)
            {
                Color lineCol = LightBg
                    ? new Color(0.15f, 0.2f, 0.28f, 0.24f)
                    : new Color(0.65f, 0.85f, 0.95f, 0.16f);
                DrawLine(new Vector2(0, OriginPoint.Y), new Vector2(Size.X, OriginPoint.Y), lineCol, 1f);
                DrawLine(new Vector2(OriginPoint.X, 0), new Vector2(OriginPoint.X, Size.Y), lineCol, 1f);
                DrawArc(OriginPoint, 4f, 0, Mathf.Tau, 16, new Color(0.95f, 0.72f, 0.25f, 0.45f), 1.5f);
            }
        }
    }
}
