using Godot;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

namespace Threadbound.MapParallaxStudio;

/// <summary>
/// Full-screen multi-layer parallax map composer sharing KitLibrary &amp; IAPunk Art Direction presets,
/// with procedural sky/light/fog/particles and direct export to IAPunkParallaxArena manifests.
/// </summary>
internal sealed partial class MapParallaxStudioView : Control
{
    private static readonly (string Key, string Label)[] MapArtCategories =
    [
        ("map_far_bg", "Fundo / Céu Distante"),
        ("map_midground", "Plano Médio / Chão"),
        ("map_foreground", "Primeiro Plano (Moldura)")
    ];

    private string? customLibraryDir;
    private ArtDirectionCatalog catalog = null!;
    private KitLibraryManifest library = new();
    private MapCompositionDocument document = new();
    private DuelLitAtmosphere? defaultMapLighting;
    private readonly Dictionary<string, Texture2D> pieceTextures = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<SubViewportContainer> layerContainers = [];

    // Top bar
    private LineEdit arenaIdEdit = null!;
    private HSlider panSlider = null!, zoomSlider = null!;
    private Label panValLbl = null!, zoomValLbl = null!, statusLabel = null!;

    // Left panel
    private VBoxContainer parallaxLayersList = null!, libraryListBox = null!;
    private OptionButton libraryCatFilter = null!, layerArtCatOption = null!, layerPassOption = null!, layerTileOption = null!;
    private SpinBox depthXSpin = null!, depthYSpin = null!, zoomWeightSpin = null!, driftSpin = null!;

    // Center stage
    private ArtStudioPreviewCanvas stageCanvas = null!;
    private MapOverlayDraw stageOverlay = null!;

    // Right panel (Atmosphere + Piece Transform + Filters)
    private CheckBox skyEnableCheck = null!, lightEnableCheck = null!;
    private ColorPickerButton skyTopPick = null!, skyBottomPick = null!, horizonPick = null!, lightPick = null!, fogPick = null!, partPick = null!;
    private SpinBox lightXSpin = null!, lightYSpin = null!, lightRadSpin = null!, lightIntSpin = null!;
    private SpinBox fogDensSpin = null!, fogHeightSpin = null!, partCountSpin = null!, partSizeSpin = null!, partSeedSpin = null!;
    private SpinBox itemXSpin = null!, itemYSpin = null!, itemScaleSpin = null!, itemRotSpin = null!, itemOpacitySpin = null!;
    private OptionButton mapLightingPresetOpt = null!, mapParticlesPresetOpt = null!;
    private ColorPickerButton mapPartPrimaryPick = null!, mapPartSecondaryPick = null!, mapPartDustPick = null!;
    private SpinBox mapPartDensitySpin = null!, mapPartSpeedSpin = null!;
    private Button filterPieceBtn = null!, filterLayerBtn = null!;
    private ArtFilterPanel filterPanel = null!;

    private int selectedLayerIndex = 2; // mid_structures default
    private int selectedPieceIndex = -1;
    private bool editPieceFilter;
    private bool draggingPiece;
    private Vector2 dragOffset;
    private bool updatingUi;

    internal event Action? Closed;

    public override void _Ready()
    {
        Theme = IAPunkWorkshopTheme.Shared;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        catalog = ArtKitStore.LoadCatalog();
        library = ArtKitStore.LoadLibrary(customLibraryDir);

        BuildUi();
        RefreshLibraryList();
        SyncLayerInspector();
        RebuildStage();
    }

    public override void _Input(InputEvent @event)
    {
        if (!exporting && @event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            CloseStudio();
            GetViewport().SetInputAsHandled();
        }
    }

    private void CloseStudio()
    {
        if (exporting) return;
        Closed?.Invoke();
        QueueFree();
    }

    private void BuildUi()
    {
        var bg = new ColorRect { Color = IAPunkTheme.Coal, MouseFilter = MouseFilterEnum.Ignore };
        bg.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        AddChild(bg);

        var rootCol = new VBoxContainer();
        rootCol.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        rootCol.AddThemeConstantOverride("separation", 6);
        AddChild(rootCol);

        // Top Bar (2 comfortable rows so controls and sliders stay big & readable)
        var topPanel = new PanelContainer();
        topPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.InkedPlate(IAPunkTheme.PlateDark, 14, 10, 3, 2, 4));
        rootCol.AddChild(topPanel);

        var topCol = new VBoxContainer();
        topCol.AddThemeConstantOverride("separation", 8);
        topPanel.AddChild(topCol);

        var topBar = new HBoxContainer();
        topBar.AddThemeConstantOverride("separation", 10);
        topCol.AddChild(topBar);

        var title = new Label { Text = "MAPAS PARALLAX · IAPUNK" };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", IAPunkTheme.Bone);
        topBar.AddChild(title);

        arenaIdEdit = new LineEdit { Text = document.ArenaId, PlaceholderText = "ID da Arena", CustomMinimumSize = new(190, 40) };
        arenaIdEdit.AddThemeFontSizeOverride("font_size", 15);
        arenaIdEdit.TextChanged += txt => document.ArenaId = ArtFilterShader.ToSafeSlug(txt);
        topBar.AddChild(arenaIdEdit);

        // Camera controls moved to Row 2 below topBar

        statusLabel = new Label
        {
            Text = "Pronto.",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new(120, 0),
            ClipText = true,
            TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis
        };
        statusLabel.AddThemeFontSizeOverride("font_size", 15);
        statusLabel.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);
        topBar.AddChild(statusLabel);

        var btnImportPng = new Button { Text = "+ PNG p/ Kit", CustomMinimumSize = new(138, 42) };
        btnImportPng.AddThemeFontSizeOverride("font_size", 15);
        btnImportPng.Pressed += OpenImportPngDialog;
        topBar.AddChild(btnImportPng);

        var btnExport = IAPunkWorkshopTheme.Emphasize(new Button { Name = "ExportMapBtn", Text = "Exportar Arena", CustomMinimumSize = new(160, 42) }, IAPunkTile.Clash);
        btnExport.AddThemeFontSizeOverride("font_size", 16);
        btnExport.TooltipText = "Escolher uma pasta para o pacote externo. O jogo não será alterado.";
        btnExport.Pressed += ChooseArenaFolder;
        topBar.AddChild(btnExport);

        var btnBack = new Button { Name = "BackToMenuBtn", Text = "Voltar", CustomMinimumSize = new(96, 42) };
        btnBack.AddThemeFontSizeOverride("font_size", 16);
        btnBack.Pressed += CloseStudio;
        topBar.AddChild(btnBack);

        // Row 2: Camera Pan / Zoom preview bar
        var camBar = new HBoxContainer();
        camBar.AddThemeConstantOverride("separation", 10);
        topCol.AddChild(camBar);

        var panLbl = new Label { Text = "Pan Câmera:", VerticalAlignment = VerticalAlignment.Center };
        panLbl.AddThemeFontSizeOverride("font_size", 15);
        camBar.AddChild(panLbl);
        panSlider = new HSlider { MinValue = -1.0, MaxValue = 1.0, Step = 0.02, Value = 0.0, CustomMinimumSize = new(220, 32) };
        panValLbl = new Label { Text = "0%", CustomMinimumSize = new(54, 0), VerticalAlignment = VerticalAlignment.Center };
        panValLbl.AddThemeFontSizeOverride("font_size", 15);
        panSlider.ValueChanged += v => { panValLbl.Text = $"{MathF.Round((float)v * 100f)}%"; UpdateParallaxTransforms(); };
        camBar.AddChild(panSlider);
        camBar.AddChild(panValLbl);

        var zoomLbl = new Label { Text = "Zoom:", VerticalAlignment = VerticalAlignment.Center };
        zoomLbl.AddThemeFontSizeOverride("font_size", 15);
        camBar.AddChild(zoomLbl);
        zoomSlider = new HSlider { MinValue = 0.75, MaxValue = 1.35, Step = 0.02, Value = 1.0, CustomMinimumSize = new(200, 32) };
        zoomValLbl = new Label { Text = "100%", CustomMinimumSize = new(56, 0), VerticalAlignment = VerticalAlignment.Center };
        zoomValLbl.AddThemeFontSizeOverride("font_size", 15);
        zoomSlider.ValueChanged += v => { zoomValLbl.Text = $"{MathF.Round((float)v * 100f)}%"; UpdateParallaxTransforms(); };
        camBar.AddChild(zoomSlider);
        camBar.AddChild(zoomValLbl);

        var resetCamBtn = new Button { Text = "Centralizar Câmera", CustomMinimumSize = new(176, 36), TooltipText = "Centralizar câmera" };
        resetCamBtn.AddThemeFontSizeOverride("font_size", 14);
        resetCamBtn.Pressed += () => { panSlider.Value = 0; zoomSlider.Value = 1; };
        camBar.AddChild(resetCamBtn);

        // Main 3-column layout
        var bodyMargin = new MarginContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        bodyMargin.AddThemeConstantOverride("margin_left", 8);
        bodyMargin.AddThemeConstantOverride("margin_right", 8);
        bodyMargin.AddThemeConstantOverride("margin_bottom", 8);
        rootCol.AddChild(bodyMargin);

        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 8);
        bodyMargin.AddChild(row);

        row.AddChild(BuildLeftPanel());
        row.AddChild(BuildCenterStage());
        row.AddChild(BuildRightPanel());
    }

    private Control BuildLeftPanel()
    {
        var panel = new PanelContainer { CustomMinimumSize = new(345, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 12));

        var leftScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        panel.AddChild(leftScroll);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        leftScroll.AddChild(col);

        col.AddChild(SectionHeader("CAMADAS DO MAPA PARALLAX"));
        parallaxLayersList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        parallaxLayersList.AddThemeConstantOverride("separation", 6);
        col.AddChild(parallaxLayersList);

        col.AddChild(SectionHeader("PROFUNDIDADE & PASSO DA CAMADA"));
        var depthGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        depthGrid.AddThemeConstantOverride("h_separation", 8);
        depthGrid.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(depthGrid);

        SpinBox Spin(string lbl, double min, double max, double step, Action<float> fn)
        {
            var box = new VBoxContainer();
            var t = new Label { Text = lbl };
            t.AddThemeFontSizeOverride("font_size", 14);
            box.AddChild(t);
            var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
            s.ValueChanged += v => { if (!updatingUi) fn((float)v); };
            box.AddChild(s);
            depthGrid.AddChild(box);
            return s;
        }
        depthXSpin = Spin("Depth X", 0, 2.5, 0.02, v => MutateLayer(l => l.DepthX = v, rebuild: false));
        depthYSpin = Spin("Depth Y", 0, 2.5, 0.02, v => MutateLayer(l => l.DepthY = v, rebuild: false));
        zoomWeightSpin = Spin("Peso Zoom", 0, 2.0, 0.05, v => MutateLayer(l => l.ZoomWeight = v, rebuild: false));
        driftSpin = Spin("Deriva Amb.", -40, 40, 0.5, v => MutateLayer(l => l.AmbientDriftX = v, rebuild: false));

        var optRow = new HBoxContainer();
        optRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(optRow);
        layerPassOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        layerPassOption.AddThemeFontSizeOverride("font_size", 14);
        layerPassOption.AddItem("background");
        layerPassOption.AddItem("foreground");
        layerPassOption.ItemSelected += i => MutateLayer(l => l.Pass = i == 1 ? "foreground" : "background", rebuild: true);
        optRow.AddChild(layerPassOption);

        layerTileOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        layerTileOption.AddThemeFontSizeOverride("font_size", 14);
        foreach (var t in new[] { "mirror", "repeat", "clamp", "none" }) layerTileOption.AddItem(t);
        layerTileOption.ItemSelected += i => MutateLayer(l => l.TileX = layerTileOption.GetItemText((int)i), rebuild: false);
        optRow.AddChild(layerTileOption);

        layerArtCatOption = new OptionButton { CustomMinimumSize = new(0, 38) };
        layerArtCatOption.AddThemeFontSizeOverride("font_size", 14);
        foreach (var (_, lbl) in MapArtCategories) layerArtCatOption.AddItem(lbl);
        layerArtCatOption.ItemSelected += i => MutateLayer(l => l.ArtCategory = MapArtCategories[i].Key, rebuild: false);
        col.AddChild(layerArtCatOption);

        col.AddChild(new HSeparator());
        col.AddChild(SectionHeader("PEÇAS DO KIT (PRÉDIOS / ÁRVORES / BORDAS)"));
        libraryCatFilter = new OptionButton { CustomMinimumSize = new(0, 38) };
        libraryCatFilter.AddThemeFontSizeOverride("font_size", 14);
        libraryCatFilter.AddItem("Todas");
        foreach (var k in new[] { "building", "house", "tree", "prop", "hud_border", "hud_corner", "hud_icon", "other" })
            libraryCatFilter.AddItem(k);
        libraryCatFilter.ItemSelected += _ => RefreshLibraryList();
        col.AddChild(libraryCatFilter);

        libraryListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        libraryListBox.AddThemeConstantOverride("separation", 6);
        col.AddChild(libraryListBox);

        return panel;
    }

    private Control BuildCenterStage()
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Ink, IAPunkTheme.Steel, 2, 2));

        stageCanvas = new ArtStudioPreviewCanvas { CuttingMode = false };
        panel.AddChild(stageCanvas);
        stageCanvas.SetStageSize(document.CanvasWidth, document.CanvasHeight, refit: true);

        stageOverlay = new MapOverlayDraw(this) { MouseFilter = MouseFilterEnum.Ignore };
        stageOverlay.Size = new Vector2(document.CanvasWidth, document.CanvasHeight);
        stageCanvas.ContentRoot.AddChild(stageOverlay);

        stageCanvas.ComposerPointerDown += OnStagePointerDown;
        stageCanvas.ComposerPointerDrag += OnStagePointerDrag;
        stageCanvas.ComposerPointerUp += () => draggingPiece = false;

        return panel;
    }

    private Control BuildRightPanel()
    {
        var panel = new PanelContainer { CustomMinimumSize = new(405, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 12));

        var scroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        inspectorTabs = new TabContainer { Name = "MapInspector", SizeFlagsVertical = SizeFlags.ExpandFill };
        panel.AddChild(inspectorTabs);
        scroll.Name = "Camada";
        inspectorTabs.AddChild(scroll);

        var col = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        col.AddThemeConstantOverride("separation", 8);
        scroll.AddChild(col);

        col.AddChild(SectionHeader("ATMOSFERA PROCEDURAL DA CAMADA"));
        var atmoTop = new HBoxContainer();
        atmoTop.AddThemeConstantOverride("separation", 10);
        col.AddChild(atmoTop);
        skyEnableCheck = new CheckBox { Text = "Céu Gradiente", CustomMinimumSize = new(0, 34) };
        skyEnableCheck.AddThemeFontSizeOverride("font_size", 15);
        skyEnableCheck.Toggled += v => MutateAtmo(a => a.EnableSkyGradient = v);
        atmoTop.AddChild(skyEnableCheck);
        lightEnableCheck = new CheckBox { Text = "Halo Luz/Lua", CustomMinimumSize = new(0, 34) };
        lightEnableCheck.AddThemeFontSizeOverride("font_size", 15);
        lightEnableCheck.Toggled += v => MutateAtmo(a => a.LightHaloEnabled = v);
        atmoTop.AddChild(lightEnableCheck);

        var colRow = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        colRow.AddThemeConstantOverride("h_separation", 6);
        colRow.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(colRow);
        ColorPickerButton Pick(string lbl, Action<string> onHex)
        {
            var b = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var l = new Label { Text = lbl }; l.AddThemeFontSizeOverride("font_size", 13);
            b.AddChild(l);
            var p = new ColorPickerButton { CustomMinimumSize = new(44, 34), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            p.ColorChanged += c => { if (!updatingUi) onHex(ArtFilterShader.FormatHex(c)); };
            b.AddChild(p);
            colRow.AddChild(b);
            return p;
        }
        skyTopPick = Pick("Topo", h => MutateAtmo(a => a.SkyTopHex = h));
        skyBottomPick = Pick("Base", h => MutateAtmo(a => a.SkyBottomHex = h));
        horizonPick = Pick("Horizonte", h => MutateAtmo(a => a.HorizonGlowHex = h));
        lightPick = Pick("Luz", h => MutateAtmo(a => a.LightColorHex = h));
        fogPick = Pick("Névoa", h => MutateAtmo(a => a.FogColorHex = h));
        partPick = Pick("Partículas", h => MutateAtmo(a => a.ParticleColorHex = h));

        var atmoGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        atmoGrid.AddThemeConstantOverride("h_separation", 8);
        atmoGrid.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(atmoGrid);
        SpinBox ASpin(string lbl, double min, double max, double step, Action<float> fn)
        {
            var b = new VBoxContainer();
            var t = new Label { Text = lbl }; t.AddThemeFontSizeOverride("font_size", 14);
            b.AddChild(t);
            var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
            s.ValueChanged += v => { if (!updatingUi) fn((float)v); };
            b.AddChild(s);
            atmoGrid.AddChild(b);
            return s;
        }
        lightXSpin = ASpin("Luz X", 0, 1, 0.02, v => MutateAtmo(a => a.LightXNormalized = v));
        lightYSpin = ASpin("Luz Y", 0, 1, 0.02, v => MutateAtmo(a => a.LightYNormalized = v));
        lightRadSpin = ASpin("Raio Luz", 32, 800, 16, v => MutateAtmo(a => a.LightRadiusPx = v));
        lightIntSpin = ASpin("Int. Luz", 0, 1.5, 0.05, v => MutateAtmo(a => a.LightIntensity = v));
        fogDensSpin = ASpin("Névoa %", 0, 0.9, 0.05, v => MutateAtmo(a => a.FogDensity = v));
        fogHeightSpin = ASpin("Alt Névoa", 0.1, 0.9, 0.05, v => MutateAtmo(a => a.FogHeightNormalized = v));
        partCountSpin = ASpin("Partículas", 0, 300, 5, v => MutateAtmo(a => a.ParticleCount = (int)v));
        partSizeSpin = ASpin("Tam Part.", 1, 16, 1, v => MutateAtmo(a => a.ParticleSizePx = v));
        partSeedSpin = ASpin("Seed Part.", 0, 9999, 1, v => MutateAtmo(a => a.ParticleSeed = (int)v));

        var layerCol = col;
        col = BuildClimateTab();

        var mapLightLbl = new Label { Text = "Luz base do duelo (avançado)" };
        mapLightLbl.AddThemeFontSizeOverride("font_size", 14);
        col.AddChild(mapLightLbl);
        mapLightingPresetOpt = new OptionButton { Name = "MapLightingPresetSelect", CustomMinimumSize = new(0, 36), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mapLightingPresetOpt.AddItem("Herdar padrão do jogo (F6)", 0);
        for (int i = 0; i < DuelLitAtmosphere.Presets.Length; i++)
            mapLightingPresetOpt.AddItem(DuelLitAtmosphere.Presets[i].Label, i + 1);
        mapLightingPresetOpt.ItemSelected += idx =>
        {
            if (updatingUi) return;
            int i = (int)idx;
            period = null;
            document.LightingPresetId = i <= 0 ? "" : DuelLitAtmosphere.Presets[i - 1].Id;
            SyncBattleAtmosphereUi();
            RebuildStage();
            Say(string.IsNullOrEmpty(document.LightingPresetId)
                ? "Mapa herdará iluminação padrão do duelo."
                : $"Clima padrão do mapa: {document.LightingPresetId}");
        };
        col.AddChild(mapLightingPresetOpt);

        var mapPartLbl = new Label { Text = "Partículas do mapa" };
        mapPartLbl.AddThemeFontSizeOverride("font_size", 14);
        col.AddChild(mapPartLbl);
        mapParticlesPresetOpt = new OptionButton { Name = "MapParticlesPresetSelect", CustomMinimumSize = new(0, 36), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mapParticlesPresetOpt.AddItem("Herdar do clima", 0);
        for (int i = 0; i < BattleAtmosphereParticles.Presets.Length; i++)
            mapParticlesPresetOpt.AddItem(BattleAtmosphereParticles.Presets[i].Label, i + 1);
        mapParticlesPresetOpt.AddItem("Poeira dourada");
        mapParticlesPresetOpt.AddItem("Chuva leve");
        mapParticlesPresetOpt.AddItem("Chuva intensa");
        mapParticlesPresetOpt.AddItem("Personalizadas");
        mapParticlesPresetOpt.ItemSelected += idx =>
        {
            if (updatingUi) return;
            ChooseParticles((int)idx);
        };
        col.AddChild(mapParticlesPresetOpt);
        AddRainControls(col);

        var mpColorRow = new GridContainer { Columns = 3, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mpColorRow.AddThemeConstantOverride("h_separation", 6);
        mpColorRow.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(mpColorRow);
        ColorPickerButton MapPartPick(string name, string lbl, Action<string> onHex)
        {
            var b = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
            var l = new Label { Text = lbl }; l.AddThemeFontSizeOverride("font_size", 13);
            b.AddChild(l);
            var p = new ColorPickerButton { Name = name, EditAlpha = false, CustomMinimumSize = new(44, 34), SizeFlagsHorizontal = SizeFlags.ExpandFill };
            p.ColorChanged += c =>
            {
                if (updatingUi) return;
                onHex(ArtFilterShader.FormatHex(c));
                RefreshClimateAir();
            };
            b.AddChild(p);
            mpColorRow.AddChild(b);
            return p;
        }
        mapPartPrimaryPick = MapPartPick("MapPartPrimaryPick", "Cor Foco", h => EditMapParticles().PrimaryColorHex = h);
        mapPartSecondaryPick = MapPartPick("MapPartSecondaryPick", "Secundária", h => EditMapParticles().SecondaryColorHex = h);
        mapPartDustPick = MapPartPick("MapPartDustPick", "Névoa / Pó", h => EditMapParticles().DustColorHex = h);

        var mpSpinGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        mpSpinGrid.AddThemeConstantOverride("h_separation", 8);
        mpSpinGrid.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(mpSpinGrid);
        SpinBox MapPartSpin(string name, string lbl, double min, double max, double step, Action<float> fn)
        {
            var b = new VBoxContainer();
            var t = new Label { Text = lbl }; t.AddThemeFontSizeOverride("font_size", 14);
            b.AddChild(t);
            var s = new SpinBox { Name = name, MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
            s.ValueChanged += v => { if (!updatingUi) { fn((float)v); RefreshClimateAir(); } };
            b.AddChild(s);
            mpSpinGrid.AddChild(b);
            return s;
        }
        mapPartDensitySpin = MapPartSpin("MapPartDensitySpin", "Densidade Part.", 0, 2.0, 0.1, v =>
        {
            var particles = EditMapParticles();
            particles.Density = v;
            particles.Enabled = v > .01f;
        });
        mapPartSpeedSpin = MapPartSpin("MapPartSpeedSpin", "Velocidade Vento", 0.2, 2.5, 0.05, v => EditMapParticles().Speed = v);

        FinishClimateTab(col);
        col = layerCol;
        col.AddChild(new HSeparator());
        col.AddChild(SectionHeader("PEÇA SELECIONADA NA CAMADA"));
        var pGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        pGrid.AddThemeConstantOverride("h_separation", 8);
        pGrid.AddThemeConstantOverride("v_separation", 6);
        col.AddChild(pGrid);
        SpinBox PSpin(string lbl, double min, double max, double step, Action<float> fn)
        {
            var b = new VBoxContainer();
            var t = new Label { Text = lbl }; t.AddThemeFontSizeOverride("font_size", 14);
            b.AddChild(t);
            var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
            s.ValueChanged += v => { if (!updatingUi) fn((float)v); };
            b.AddChild(s);
            pGrid.AddChild(b);
            return s;
        }
        itemXSpin = PSpin("X", -1024, 3072, 2, v => MutateSelectedPiece(p => p.X = v));
        itemYSpin = PSpin("Y", -512, 1600, 2, v => MutateSelectedPiece(p => p.Y = v));
        itemScaleSpin = PSpin("Escala", 0.05, 6.0, 0.05, v => MutateSelectedPiece(p => { p.ScaleX = v; p.ScaleY = v; }));
        itemRotSpin = PSpin("Rotação°", -180, 180, 1, v => MutateSelectedPiece(p => p.RotationDeg = v));
        itemOpacitySpin = PSpin("Opacidade", 0, 1, 0.05, v => MutateSelectedPiece(p => p.Opacity = v));

        var pieceBtns = new HBoxContainer();
        pieceBtns.AddThemeConstantOverride("separation", 6);
        col.AddChild(pieceBtns);
        var flipBtn = new Button { Text = "Espelhar H", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        flipBtn.AddThemeFontSizeOverride("font_size", 14);
        flipBtn.Pressed += () => MutateSelectedPiece(p => p.FlipH = !p.FlipH);
        pieceBtns.AddChild(flipBtn);
        var delPieceBtn = new Button { Text = "Remover Peça", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        delPieceBtn.AddThemeFontSizeOverride("font_size", 14);
        delPieceBtn.Pressed += RemoveSelectedPiece;
        pieceBtns.AddChild(delPieceBtn);

        col.AddChild(new HSeparator());
        var scopeRow = new HBoxContainer();
        scopeRow.AddThemeConstantOverride("separation", 6);
        col.AddChild(scopeRow);
        filterLayerBtn = new Button { Text = "Filtro da Camada", ToggleMode = true, ButtonPressed = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        filterLayerBtn.AddThemeFontSizeOverride("font_size", 14);
        filterPieceBtn = new Button { Text = "Filtro da Peça", ToggleMode = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        filterPieceBtn.AddThemeFontSizeOverride("font_size", 14);
        filterLayerBtn.Pressed += () => SetFilterScope(piece: false);
        filterPieceBtn.Pressed += () => SetFilterScope(piece: true);
        scopeRow.AddChild(filterLayerBtn);
        scopeRow.AddChild(filterPieceBtn);

        filterPanel = new ArtFilterPanel(catalog);
        filterPanel.Changed += OnFilterChanged;
        filterPanel.PresetApplied += OnArtPresetApplied;
        col.AddChild(filterPanel);

        return panel;
    }

    private MapParallaxLayerDoc ActiveLayer =>
        document.Layers[Math.Clamp(selectedLayerIndex, 0, Math.Max(0, document.Layers.Count - 1))];

    private MapPlacedPiece? SelectedPiece =>
        selectedPieceIndex >= 0 && selectedPieceIndex < ActiveLayer.Items.Count
            ? ActiveLayer.Items[selectedPieceIndex]
            : null;

    private void MutateLayer(Action<MapParallaxLayerDoc> fn, bool rebuild)
    {
        fn(ActiveLayer);
        if (rebuild) RebuildStage();
        else UpdateParallaxTransforms();
        SyncFilterScope();
    }

    private void MutateAtmo(Action<MapAtmosphereSettings> fn)
    {
        fn(ActiveLayer.Atmosphere);
        RebuildStage();
    }

    private void MutateSelectedPiece(Action<MapPlacedPiece> fn)
    {
        if (SelectedPiece is not { } p) return;
        fn(p);
        RebuildStage();
    }

    private void RemoveSelectedPiece()
    {
        if (SelectedPiece is null) return;
        ActiveLayer.Items.RemoveAt(selectedPieceIndex);
        selectedPieceIndex = Math.Min(selectedPieceIndex, ActiveLayer.Items.Count - 1);
        RebuildStage();
    }

    internal void StampPieceOnActiveLayer(KitPieceEntry piece, float? x = null, float? y = null)
    {
        float availW = document.CanvasWidth * 0.85f;
        float availH = document.CanvasHeight * 0.85f;
        float fit = MathF.Min(1f, MathF.Min(availW / Math.Max(1, piece.Width), availH / Math.Max(1, piece.Height)));
        float drawW = piece.Width * fit;
        float drawH = piece.Height * fit;
        var item = new MapPlacedPiece
        {
            Name = piece.Name,
            KitPieceId = piece.Id,
            X = x ?? MathF.Round((document.CanvasWidth - drawW) * 0.5f),
            Y = y ?? MathF.Round(document.CanvasHeight * document.GroundY - drawH),
            ScaleX = fit,
            ScaleY = fit
        };
        ActiveLayer.Items.Add(item);
        selectedPieceIndex = ActiveLayer.Items.Count - 1;
        RebuildStage();
    }

    private void OnArtPresetApplied(ArtStylePreset preset)
    {
        for (int i = 0; i < MapArtCategories.Length; i++)
        {
            if (string.Equals(MapArtCategories[i].Key, preset.Category, StringComparison.OrdinalIgnoreCase))
            {
                ActiveLayer.ArtCategory = preset.Category;
                layerArtCatOption.Select(i);
                break;
            }
        }
    }

    private void RebuildStage()
    {
        foreach (var c in layerContainers)
        {
            c.GetParent().RemoveChild(c);
            c.QueueFree();
        }
        layerContainers.Clear();

        var map = ClimateActive ? ClimateSnapshot() : document;
        var target = BeginClimatePreview(map);
        for (int i = 0; i < map.Layers.Count; i++)
        {
            var layer = map.Layers[i];
            var svc = new SubViewportContainer
            {
                Name = $"ParallaxLayer_{layer.Id}",
                Position = Vector2.Zero,
                Size = new Vector2(document.CanvasWidth, document.CanvasHeight),
                Visible = layer.Visible,
                MouseFilter = MouseFilterEnum.Ignore
            };
            if (!layer.LayerFilter.IsNeutral())
                svc.Material = ArtFilterShader.CreateMaterial(layer.LayerFilter);

            var sv = new SubViewport
            {
                Size = new Vector2I(document.CanvasWidth, document.CanvasHeight),
                TransparentBg = !layer.Opaque,
                RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
                RenderTargetClearMode = SubViewport.ClearMode.Always
            };
            var root = new Control { Size = new Vector2(document.CanvasWidth, document.CanvasHeight) };
            PopulateParallaxLayer(root, layer, ClimateActive ? period : null);

            sv.AddChild(root);
            svc.AddChild(sv);
            target.AddChild(svc);
            if (ClimateActive) StylePreviewLayer(svc, layer);
            layerContainers.Add(svc);
        }

        if (ClimateActive) FinishClimatePreview();
        stageOverlay.Visible = !ClimateActive;
        stageCanvas.ContentRoot.MoveChild(stageOverlay, stageCanvas.ContentRoot.GetChildCount() - 1);
        UpdateParallaxTransforms();
        RefreshLayersList();
        SyncLayerInspector();
        SyncPieceInspector();
        SyncFilterScope();
        stageOverlay.QueueRedraw();
    }

    private void PopulateParallaxLayer(Control root, MapParallaxLayerDoc layer, Period? skyEffect)
    {
        var atmoTex = ArtFilterShader.RenderAtmosphereTexture(document.CanvasWidth, document.CanvasHeight, layer.Atmosphere);
        if (atmoTex is not null)
        {
            root.AddChild(new TextureRect
            {
                Texture = atmoTex,
                Position = Vector2.Zero,
                Size = new Vector2(document.CanvasWidth, document.CanvasHeight),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore
            });
        }

        foreach (var p in layer.Items)
        {
            var entry = library.Pieces.FirstOrDefault(k => k.Id == p.KitPieceId);
            if (entry is null) continue;
            var tex = ResolvePieceTexture(entry);
            if (tex is null) continue;

            var tr = new TextureRect
            {
                Texture = tex,
                Position = new Vector2(p.X, p.Y),
                Size = tex.GetSize(),
                Scale = new Vector2(p.ScaleX, p.ScaleY),
                RotationDegrees = p.RotationDeg,
                FlipH = p.FlipH,
                Modulate = new Color(1, 1, 1, Math.Clamp(p.Opacity, 0f, 1f)),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore
            };
            if (!p.Filter.IsNeutral())
                tr.Material = ArtFilterShader.CreateMaterial(p.Filter);
            root.AddChild(tr);
        }
        if (layer.Id == "sky" && skyEffect != null) PaintSky(root, skyEffect);
    }

    private void UpdateParallaxTransforms()
    {
        float pan = (float)panSlider.Value;
        float z = (float)zoomSlider.Value;
        for (int i = 0; i < document.Layers.Count && i < layerContainers.Count; i++)
        {
            var layer = document.Layers[i];
            var c = layerContainers[i];
            float zoomScale = 1f + (z - 1f) * layer.ZoomWeight;
            c.PivotOffset = new Vector2(document.CanvasWidth * 0.5f, document.CanvasHeight * document.GroundY);
            c.Scale = new Vector2(zoomScale, zoomScale);
            c.Position = new Vector2(-pan * 260f * layer.DepthX, 0f);
            if (ClimateActive && layer.Pass == "foreground")
            {
                // The duel frames this plane below its upper HUD, independently from the floor.
                c.PivotOffset = new Vector2(document.CanvasWidth * .5f, 0);
                c.Scale = Vector2.One * (1.11f + (z - 1f) * .1f);
                c.Position = new Vector2(-pan * 32f * layer.DepthX, document.CanvasHeight * .105f);
            }
        }
        AlignClimatePreview(pan, z);
        stageOverlay.QueueRedraw();
    }

    private void RefreshLayersList()
    {
        foreach (Node ch in parallaxLayersList.GetChildren()) { parallaxLayersList.RemoveChild(ch); ch.QueueFree(); }
        for (int i = 0; i < document.Layers.Count; i++)
        {
            int idx = i;
            var layer = document.Layers[idx];
            bool sel = idx == selectedLayerIndex;
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 4);

            var vis = new Button { Text = layer.Visible ? "●" : "○", CustomMinimumSize = new(36, 36) };
            vis.AddThemeFontSizeOverride("font_size", 16);
            vis.Pressed += () => { layer.Visible = !layer.Visible; RebuildStage(); };
            r.AddChild(vis);

            var b = new Button
            {
                Text = $"{layer.Label} (dx={layer.DepthX:0.00} · {layer.Items.Count})",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new(0, 36)
            };
            b.AddThemeFontSizeOverride("font_size", 14);
            if (sel) b.AddThemeStyleboxOverride("normal", IAPunkTheme.Flat(IAPunkTheme.PlateSteel, IAPunkTheme.Hazard, 6, 3));
            b.Pressed += () =>
            {
                selectedLayerIndex = idx;
                selectedPieceIndex = layer.Items.Count - 1;
                RefreshLayersList();
                SyncLayerInspector();
                SyncPieceInspector();
                SyncFilterScope();
                stageOverlay.QueueRedraw();
            };
            r.AddChild(b);
            parallaxLayersList.AddChild(r);
        }
    }

    private void RefreshLibraryList()
    {
        foreach (Node ch in libraryListBox.GetChildren()) { libraryListBox.RemoveChild(ch); ch.QueueFree(); }
        int fIdx = libraryCatFilter.Selected;
        string? cat = fIdx > 0 ? libraryCatFilter.GetItemText(fIdx) : null;

        foreach (var piece in library.Pieces)
        {
            if (cat is not null && !string.Equals(piece.Category, cat, StringComparison.OrdinalIgnoreCase))
                continue;
            var tex = ResolvePieceTexture(piece);

            var panel = new PanelContainer();
            panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Well, IAPunkTheme.Steel, 8, 6));
            var r = new HBoxContainer();
            r.AddThemeConstantOverride("separation", 8);
            panel.AddChild(r);

            r.AddChild(new TextureRect
            {
                Texture = tex,
                CustomMinimumSize = new(60, 46),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
            });
            var lbl = new Label { Text = $"{piece.Name}\n{piece.Width}×{piece.Height} · {piece.Category}", SizeFlagsHorizontal = SizeFlags.ExpandFill };
            lbl.AddThemeFontSizeOverride("font_size", 13);
            r.AddChild(lbl);

            var add = new Button { Text = "+", CustomMinimumSize = new(38, 38) };
            add.AddThemeFontSizeOverride("font_size", 18);
            add.Pressed += () => StampPieceOnActiveLayer(piece);
            r.AddChild(add);
            libraryListBox.AddChild(panel);
        }
    }

    private Texture2D? ResolvePieceTexture(KitPieceEntry piece)
    {
        if (pieceTextures.TryGetValue(piece.Id, out var c)) return c;
        var tex = ArtKitStore.LoadPieceTexture(piece, customLibraryDir);
        if (tex is not null) pieceTextures[piece.Id] = tex;
        return tex;
    }

    private void SyncLayerInspector()
    {
        updatingUi = true;
        try
        {
            var l = ActiveLayer;
            depthXSpin.Value = l.DepthX;
            depthYSpin.Value = l.DepthY;
            zoomWeightSpin.Value = l.ZoomWeight;
            driftSpin.Value = l.AmbientDriftX;
            layerPassOption.Select(l.Pass == "foreground" ? 1 : 0);
            for (int i = 0; i < layerTileOption.ItemCount; i++)
                if (layerTileOption.GetItemText(i) == l.TileX) { layerTileOption.Select(i); break; }
            for (int i = 0; i < MapArtCategories.Length; i++)
                if (MapArtCategories[i].Key == l.ArtCategory) { layerArtCatOption.Select(i); break; }

            var a = l.Atmosphere;
            skyEnableCheck.ButtonPressed = a.EnableSkyGradient;
            lightEnableCheck.ButtonPressed = a.LightHaloEnabled;
            skyTopPick.Color = ArtFilterShader.ParseColor(a.SkyTopHex, IAPunkTheme.Coal);
            skyBottomPick.Color = ArtFilterShader.ParseColor(a.SkyBottomHex, IAPunkTheme.PlateSteel);
            horizonPick.Color = ArtFilterShader.ParseColor(a.HorizonGlowHex, IAPunkTheme.Coral);
            lightPick.Color = ArtFilterShader.ParseColor(a.LightColorHex, IAPunkTheme.Hazard);
            fogPick.Color = ArtFilterShader.ParseColor(a.FogColorHex, IAPunkTheme.Steel);
            partPick.Color = ArtFilterShader.ParseColor(a.ParticleColorHex, IAPunkTheme.Paper);

            lightXSpin.Value = a.LightXNormalized;
            lightYSpin.Value = a.LightYNormalized;
            lightRadSpin.Value = a.LightRadiusPx;
            lightIntSpin.Value = a.LightIntensity;
            fogDensSpin.Value = a.FogDensity;
            fogHeightSpin.Value = a.FogHeightNormalized;
            partCountSpin.Value = a.ParticleCount;
            partSizeSpin.Value = a.ParticleSizePx;
            partSeedSpin.Value = a.ParticleSeed;
        }
        finally { updatingUi = false; }
        SyncBattleAtmosphereUi();
    }

    private BattleAtmosphereParticles InheritedMapParticles()
    {
        return period is null ? PreviewLighting().EnsureParticles() : ParticlePreset(period.Air);
    }

    private BattleAtmosphereParticles EditMapParticles()
    {
        var particles = document.BattleParticles ??= InheritedMapParticles();
        if (RainActive) return particles;
        particles.PresetId = "custom";
        mapParticlesPresetOpt.Select(mapParticlesPresetOpt.ItemCount - 1);
        return particles;
    }

    private void SyncBattleAtmosphereUi()
    {
        if (mapLightingPresetOpt is null) return;
        updatingUi = true;
        try
        {
            int lightIdx = 0;
            for (int i = 0; i < DuelLitAtmosphere.Presets.Length; i++)
            {
                if (string.Equals(DuelLitAtmosphere.Presets[i].Id, document.LightingPresetId, StringComparison.OrdinalIgnoreCase))
                {
                    lightIdx = i + 1;
                    break;
                }
            }
            mapLightingPresetOpt.Select(lightIdx);

            var bp = document.BattleParticles ?? InheritedMapParticles();
            bp.Clamp();
            SyncClimateControls(bp);

            mapPartPrimaryPick.Color = ArtFilterShader.ParseColor(bp.PrimaryColorHex, IAPunkTheme.Paper);
            mapPartSecondaryPick.Color = ArtFilterShader.ParseColor(bp.SecondaryColorHex, IAPunkTheme.Paper);
            mapPartDustPick.Color = ArtFilterShader.ParseColor(bp.DustColorHex, IAPunkTheme.Paper);
            mapPartDensitySpin.Value = bp.Density;
            mapPartSpeedSpin.Value = bp.Speed;
        }
        finally { updatingUi = false; }
    }

    private void SyncPieceInspector()
    {
        updatingUi = true;
        try
        {
            if (SelectedPiece is not { } p) return;
            itemXSpin.Value = p.X;
            itemYSpin.Value = p.Y;
            itemScaleSpin.Value = p.ScaleX;
            itemRotSpin.Value = p.RotationDeg;
            itemOpacitySpin.Value = p.Opacity;
        }
        finally { updatingUi = false; }
    }

    private void SetFilterScope(bool piece)
    {
        editPieceFilter = piece;
        filterPieceBtn.ButtonPressed = piece;
        filterLayerBtn.ButtonPressed = !piece;
        SyncFilterScope();
    }

    private void SyncFilterScope()
    {
        if (editPieceFilter && SelectedPiece is { } p)
            filterPanel.LoadSettings(p.Filter, ActiveLayer.ArtCategory);
        else
            filterPanel.LoadSettings(ActiveLayer.LayerFilter, ActiveLayer.ArtCategory);
    }

    private void OnFilterChanged(ArtFilterSettings next)
    {
        if (editPieceFilter && SelectedPiece is { } p)
            p.Filter = next.Clone();
        else
            ActiveLayer.LayerFilter = next.Clone();
        RebuildStage();
    }

    private void OnStagePointerDown(Vector2 canvasPos)
    {
        if (ClimateActive) return;
        var layer = ActiveLayer;
        Vector2 localPos = InverseTransformLayerPoint(layer, canvasPos);
        for (int i = layer.Items.Count - 1; i >= 0; i--)
        {
            var r = PieceLocalBounds(layer.Items[i]);
            if (r.HasPoint(localPos))
            {
                selectedPieceIndex = i;
                draggingPiece = true;
                dragOffset = localPos - new Vector2(layer.Items[i].X, layer.Items[i].Y);
                SyncPieceInspector();
                SyncFilterScope();
                stageOverlay.QueueRedraw();
                return;
            }
        }
    }

    private void OnStagePointerDrag(Vector2 canvasPos)
    {
        if (!draggingPiece || SelectedPiece is not { } p) return;
        Vector2 localPos = InverseTransformLayerPoint(ActiveLayer, canvasPos);
        p.X = MathF.Round(localPos.X - dragOffset.X);
        p.Y = MathF.Round(localPos.Y - dragOffset.Y);
        RebuildStage();
    }

    private Rect2 PieceLocalBounds(MapPlacedPiece p)
    {
        var entry = library.Pieces.FirstOrDefault(k => k.Id == p.KitPieceId);
        var tex = entry is null ? null : ResolvePieceTexture(entry);
        Vector2 sz = tex is null ? new(80, 80) : tex.GetSize() * new Vector2(MathF.Abs(p.ScaleX), MathF.Abs(p.ScaleY));
        return new Rect2(p.X, p.Y, sz.X, sz.Y);
    }

    private Vector2 TransformLayerPoint(MapParallaxLayerDoc layer, Vector2 localPos)
    {
        float pan = (float)panSlider.Value;
        float z = (float)zoomSlider.Value;
        float zoomScale = 1f + (z - 1f) * layer.ZoomWeight;
        Vector2 pivot = new(document.CanvasWidth * 0.5f, document.CanvasHeight * document.GroundY);
        Vector2 offset = new(-pan * 260f * layer.DepthX, 0f);
        return (localPos - pivot) * zoomScale + pivot + offset;
    }

    private Vector2 InverseTransformLayerPoint(MapParallaxLayerDoc layer, Vector2 stagePos)
    {
        float pan = (float)panSlider.Value;
        float z = (float)zoomSlider.Value;
        float zoomScale = MathF.Max(0.05f, 1f + (z - 1f) * layer.ZoomWeight);
        Vector2 pivot = new(document.CanvasWidth * 0.5f, document.CanvasHeight * document.GroundY);
        Vector2 offset = new(-pan * 260f * layer.DepthX, 0f);
        return (stagePos - pivot - offset) / zoomScale + pivot;
    }

    private Rect2 PieceStageBounds(MapParallaxLayerDoc layer, MapPlacedPiece p)
    {
        var local = PieceLocalBounds(p);
        Vector2 tl = TransformLayerPoint(layer, local.Position);
        Vector2 br = TransformLayerPoint(layer, local.End);
        return new Rect2(tl, br - tl);
    }

    private void OpenImportPngDialog()
    {
        NativeFilePicker.Open(
            this,
            FileDialog.FileModeEnum.OpenFile,
            "Importar PNG para Kit Parallax",
            ["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Imagens (PNG, JPG, WEBP, BMP)"],
            files =>
            {
                if (files.Length == 0) return;
                string path = files[0];
                using var img = Image.LoadFromFile(path);
                if (img is not null && !img.IsEmpty())
                {
                    if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);
                    var entry = ArtKitStore.SaveCroppedPiece(
                        img,
                        new Rect2I(0, 0, img.GetWidth(), img.GetHeight()),
                        Path.GetFileNameWithoutExtension(path),
                        "prop",
                        Path.GetFileName(path),
                        "import",
                        customLibraryDir);
                    library = ArtKitStore.LoadLibrary(customLibraryDir);
                    RefreshLibraryList();
                    StampPieceOnActiveLayer(entry);
                    Say($"PNG importado para Kit e aplicado na camada {ActiveLayer.Label}.");
                }
            },
            scope: "art_kit_packs",
            forceInitialDir: ArtKitStore.DefaultKitPackDir);
    }

    private void Say(string msg) => statusLabel.Text = msg;

    private static Label SectionHeader(string text)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", 15);
        l.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
        return l;
    }

    private sealed partial class MapOverlayDraw(MapParallaxStudioView owner) : Control
    {
        public override void _Draw()
        {
            var doc = owner.document;
            float hy = doc.CanvasHeight * doc.HorizonY;
            float gy = doc.CanvasHeight * doc.GroundY;
            DrawLine(new(0, hy), new(doc.CanvasWidth, hy), new Color(IAPunkTheme.Cyan.R, IAPunkTheme.Cyan.G, IAPunkTheme.Cyan.B, 0.45f), 2f);
            DrawLine(new(0, gy), new(doc.CanvasWidth, gy), new Color(IAPunkTheme.Hazard.R, IAPunkTheme.Hazard.G, IAPunkTheme.Hazard.B, 0.55f), 2.5f);

            if (owner.SelectedPiece is { } sel)
                DrawRect(owner.PieceStageBounds(owner.ActiveLayer, sel), IAPunkTheme.Hazard, false, 3f);
        }
    }
}
