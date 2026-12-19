using Godot;
using Threadbound.ArtStudio;
using Threadbound.Presentation;

namespace Threadbound.HudKitStudio;

/// <summary>
/// Full-screen studio for separating sprite sheets/scenes with SAM 3.1 or quick alpha-slicing,
/// browsing the shared KitLibrary, and composing HUD frames/plates with non-destructive IAPunk filters.
/// </summary>
internal sealed partial class HudKitStudioView : Control
{
    private static readonly (string Key, string Label)[] PieceCategories =
    [
        ("hud_border", "Borda HUD"),
        ("hud_corner", "Canto HUD"),
        ("hud_icon", "Ícone / Moeda"),
        ("building", "Prédio"),
        ("house", "Casa"),
        ("tree", "Árvore"),
        ("prop", "Prop / Objeto"),
        ("other", "Outro")
    ];

    private static readonly (string Key, string Label)[] ArtCategories =
    [
        ("hud_frame", "HUD / Moldura Padrão"),
        ("hud_aged", "Frame Envelhecido"),
        ("icon_coin", "Ícone / Moeda")
    ];

    private string projectRoot = "";
    private string? customLibraryDir;
    private ArtDirectionCatalog catalog = null!;
    private KitLibraryManifest library = new();
    private HudCompositionDocument document = new();
    private readonly Dictionary<string, Texture2D> pieceTextures = new(StringComparer.OrdinalIgnoreCase);

    // Top bar & tab views
    private Button tabCutBtn = null!, tabComposeBtn = null!;
    private Control cutSourceBar = null!, composePresetBar = null!;
    private Control cutWorkspace = null!, composeWorkspace = null!;
    private Label statusLabel = null!;

    // Cut workspace controls
    private ArtStudioPreviewCanvas cutCanvas = null!;
    private Image? loadedSourceImage;
    private Texture2D? loadedSourceTexture;
    private string loadedSourceLabel = "placas.png";
    private OptionButton cutCategoryOption = null!;
    private LineEdit cutNameEdit = null!;
    private LineEdit samPromptEdit = null!;
    private CheckBox samAllInstancesCheck = null!;
    private HSlider samThresholdSlider = null!;
    private Label samThresholdVal = null!;
    private Label samStatusLabel = null!;
    private Label cutPromptReadoutLabel = null!;
    private readonly Dictionary<CutToolMode, Button> cutModeButtons = new();
    private Button samRunBtn = null!, samCancelBtn = null!;
    private VBoxContainer cutLibraryList = null!;
    private OptionButton libraryFilterOption = null!;
    private CancellationTokenSource? samCts;

    // Compose workspace controls
    private ArtStudioPreviewCanvas composeCanvas = null!;
    private SubViewportContainer stageViewportContainer = null!;
    private SubViewport stageViewport = null!;
    private Control stageLayersRoot = null!;
    private ComposeOverlayDraw stageOverlay = null!;
    private VBoxContainer composeLibraryList = null!;
    private VBoxContainer layerListBox = null!;
    private OptionButton hudArtCategoryOption = null!;
    private CheckBox showNineSliceCheck = null!;
    private SpinBox posXSpin = null!, posYSpin = null!, scaleSpin = null!, rotSpin = null!, opacitySpin = null!;
    private VBoxContainer proceduralEditorBox = null!;
    private TextEdit codeTextEdit = null!;
    private Label codeStatusLabel = null!;
    private SpinBox codeScaleSpin = null!;
    private Button applyCodeBtn = null!;
    private Button filterScopePieceBtn = null!, filterScopeGlobalBtn = null!;
    private ArtFilterPanel filterPanel = null!;

    private int selectedLayerIndex = -1;
    private bool editGlobalFilter;
    private bool draggingLayer;
    private Vector2 dragOffset;
    private bool updatingUi;

    internal event Action? Closed;

    internal string ProjectRoot
    {
        get => string.IsNullOrEmpty(projectRoot) ? ProjectSettings.GlobalizePath("res://../") : projectRoot;
        set => projectRoot = value;
    }

    public override void _Ready()
    {
        Theme = IAPunkWorkshopTheme.Shared;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        catalog = ArtKitStore.LoadCatalog();
        library = ArtKitStore.LoadLibrary(customLibraryDir);

        BuildUi();
        TryLoadSourceFromRes("res://Art/IAPunk/UI/placas.png", "placas.png");
        SwitchTab(compose: false);
        RefreshLibraryLists();
        RebuildComposerStage();
    }

    public override void _ExitTree()
    {
        CancelSam();
        loadedSourceImage?.Dispose();
        loadedSourceImage = null;
    }

    public override void _Input(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            CloseStudio();
            GetViewport().SetInputAsHandled();
        }
    }

    private void CloseStudio()
    {
        CancelSam();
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

        // Top Bar (2 comfortable rows so zero crowding at 1440x900)
        var topPanel = new PanelContainer();
        topPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.InkedPlate(IAPunkTheme.PlateDark, 14, 10, 3, 2, 4));
        rootCol.AddChild(topPanel);

        var topCol = new VBoxContainer();
        topCol.AddThemeConstantOverride("separation", 8);
        topPanel.AddChild(topCol);

        var topBar = new HBoxContainer();
        topBar.AddThemeConstantOverride("separation", 10);
        topCol.AddChild(topBar);

        var title = new Label { Text = "SPRITES & HUD (SAM 3.1)" };
        title.AddThemeFontSizeOverride("font_size", 20);
        title.AddThemeColorOverride("font_color", IAPunkTheme.Bone);
        topBar.AddChild(title);

        tabCutBtn = new Button { Name = "TabCutBtn", Text = "1. Recortar Peças", ToggleMode = true, CustomMinimumSize = new(186, 42) };
        tabCutBtn.AddThemeFontSizeOverride("font_size", 16);
        tabCutBtn.Pressed += () => SwitchTab(compose: false);
        topBar.AddChild(tabCutBtn);

        tabComposeBtn = new Button { Name = "TabComposeBtn", Text = "2. Montar HUD / Frames", ToggleMode = true, CustomMinimumSize = new(216, 42) };
        tabComposeBtn.AddThemeFontSizeOverride("font_size", 16);
        tabComposeBtn.Pressed += () => SwitchTab(compose: true);
        topBar.AddChild(tabComposeBtn);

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

        var btnSaveProj = new Button { Text = "Salvar HUD", CustomMinimumSize = new(126, 42) };
        btnSaveProj.AddThemeFontSizeOverride("font_size", 16);
        btnSaveProj.Pressed += SaveHudProject;
        topBar.AddChild(btnSaveProj);

        var btnExport = IAPunkWorkshopTheme.Emphasize(new Button { Name = "ExportHudBtn", Text = "Exportar PNG", CustomMinimumSize = new(152, 42) }, IAPunkTile.Clash);
        btnExport.AddThemeFontSizeOverride("font_size", 16);
        btnExport.Pressed += () => _ = ExportHudAsync();
        topBar.AddChild(btnExport);

        var btnBack = new Button { Name = "BackToMenuBtn", Text = "Voltar", CustomMinimumSize = new(96, 42) };
        btnBack.AddThemeFontSizeOverride("font_size", 16);
        btnBack.Pressed += CloseStudio;
        topBar.AddChild(btnBack);

        // Row 2: Contextual quick actions (Source openers for Cut tab, Size presets + category for Compose tab)
        var subBar = new HBoxContainer();
        subBar.AddThemeConstantOverride("separation", 8);
        topCol.AddChild(subBar);

        var cutRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cutRow.AddThemeConstantOverride("separation", 8);
        subBar.AddChild(cutRow);
        cutSourceBar = cutRow;

        var srcLbl = new Label { Text = "Imagem de Origem:", VerticalAlignment = VerticalAlignment.Center };
        srcLbl.AddThemeFontSizeOverride("font_size", 15);
        srcLbl.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        cutRow.AddChild(srcLbl);

        var btnPlacas = new Button { Text = "Abrir placas.png", CustomMinimumSize = new(146, 38) };
        btnPlacas.AddThemeFontSizeOverride("font_size", 15);
        btnPlacas.Pressed += () => TryLoadSourceFromRes("res://Art/IAPunk/UI/placas.png", "placas.png");
        cutRow.AddChild(btnPlacas);

        var btnCartas = new Button { Text = "Abrir cartas_moedas.png", CustomMinimumSize = new(196, 38) };
        btnCartas.AddThemeFontSizeOverride("font_size", 15);
        btnCartas.Pressed += () => TryLoadSourceFromRes("res://Art/IAPunk/UI/cartas_moedas.png", "cartas_moedas.png");
        cutRow.AddChild(btnCartas);

        var btnOpenPng = IAPunkWorkshopTheme.Emphasize(new Button { Text = "Abrir PNG / Pack01...", CustomMinimumSize = new(186, 38) }, IAPunkTile.Player);
        btnOpenPng.AddThemeFontSizeOverride("font_size", 15);
        btnOpenPng.Pressed += OpenPngFileDialog;
        cutRow.AddChild(btnOpenPng);

        var compRow = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, Visible = false };
        compRow.AddThemeConstantOverride("separation", 8);
        subBar.AddChild(compRow);
        composePresetBar = compRow;

        var szLbl = new Label { Text = "Canvas HUD:", VerticalAlignment = VerticalAlignment.Center };
        szLbl.AddThemeFontSizeOverride("font_size", 15);
        szLbl.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        compRow.AddChild(szLbl);

        void SizePresetBtn(string label, int w, int h)
        {
            var b = new Button { Text = label, CustomMinimumSize = new(132, 38) };
            b.AddThemeFontSizeOverride("font_size", 15);
            b.Pressed += () => SetCanvasSize(w, h);
            compRow.AddChild(b);
        }
        SizePresetBtn("Barra 1200×260", 1200, 260);
        SizePresetBtn("Painel 800×520", 800, 520);
        SizePresetBtn("Carta 640×900", 640, 900);
        SizePresetBtn("Ícone 256×256", 256, 256);

        showNineSliceCheck = new CheckBox { Text = "Guias 9-Slice", ButtonPressed = true, CustomMinimumSize = new(132, 38) };
        showNineSliceCheck.AddThemeFontSizeOverride("font_size", 15);
        showNineSliceCheck.Toggled += _ => stageOverlay.QueueRedraw();
        compRow.AddChild(showNineSliceCheck);

        hudArtCategoryOption = new OptionButton { SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(200, 38) };
        hudArtCategoryOption.AddThemeFontSizeOverride("font_size", 15);
        foreach (var (_, lbl) in ArtCategories) hudArtCategoryOption.AddItem(lbl);
        hudArtCategoryOption.ItemSelected += idx =>
        {
            document.ArtCategory = ArtCategories[idx].Key;
            SyncFilterPanelSelection();
        };
        compRow.AddChild(hudArtCategoryOption);

        // Workspaces stack
        var bodyStack = new MarginContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        bodyStack.AddThemeConstantOverride("margin_left", 8);
        bodyStack.AddThemeConstantOverride("margin_right", 8);
        bodyStack.AddThemeConstantOverride("margin_bottom", 8);
        rootCol.AddChild(bodyStack);

        cutWorkspace = BuildCutWorkspace();
        composeWorkspace = BuildComposeWorkspace();
        bodyStack.AddChild(cutWorkspace);
        bodyStack.AddChild(composeWorkspace);
    }

    private Control BuildCutWorkspace()
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 8);

        // Left: Cutting Tools
        var leftPanel = new PanelContainer { CustomMinimumSize = new(340, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        leftPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 12));
        row.AddChild(leftPanel);

        var leftScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        leftPanel.AddChild(leftScroll);

        var left = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        left.AddThemeConstantOverride("separation", 10);
        leftScroll.AddChild(left);

        left.AddChild(SectionHeader("PARÂMETROS DA PEÇA"));
        cutNameEdit = new LineEdit { Text = "borda", PlaceholderText = "Nome base da peça", CustomMinimumSize = new(0, 38) };
        cutNameEdit.AddThemeFontSizeOverride("font_size", 15);
        left.AddChild(cutNameEdit);

        cutCategoryOption = new OptionButton { CustomMinimumSize = new(0, 38) };
        cutCategoryOption.AddThemeFontSizeOverride("font_size", 15);
        foreach (var (_, lbl) in PieceCategories) cutCategoryOption.AddItem(lbl);
        left.AddChild(cutCategoryOption);

        left.AddChild(new HSeparator());
        left.AddChild(SectionHeader("CORTE RÁPIDO (SEM GPU)"));

        var btnAutoSlice = IAPunkWorkshopTheme.Emphasize(new Button { Name = "AutoSliceBtn", Text = "Auto-Separar Ilhas de Alfa", CustomMinimumSize = new(0, 44) }, IAPunkTile.Player);
        btnAutoSlice.AddThemeFontSizeOverride("font_size", 16);
        btnAutoSlice.Pressed += RunAutoSlice;
        left.AddChild(btnAutoSlice);

        var btnCropBox = new Button { Name = "CropBoxBtn", Text = "Cortar Retângulo Selecionado", CustomMinimumSize = new(0, 40) };
        btnCropBox.AddThemeFontSizeOverride("font_size", 15);
        btnCropBox.Pressed += CropActiveBox;
        left.AddChild(btnCropBox);

        left.AddChild(SectionHeader("MODO DO MOUSE NO CANVAS"));
        var modeGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        modeGrid.AddThemeConstantOverride("h_separation", 6);
        modeGrid.AddThemeConstantOverride("v_separation", 6);
        left.AddChild(modeGrid);

        void ToolBtn(string text, CutToolMode mode)
        {
            var b = new Button { Text = text, ToggleMode = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Pressed += () => SetCutToolMode(mode, text);
            cutModeButtons[mode] = b;
            modeGrid.AddChild(b);
        }
        ToolBtn("Caixa Rápida", CutToolMode.QuickRect);
        ToolBtn("SAM Caixa", CutToolMode.SamBox);
        ToolBtn("SAM + (Incluir)", CutToolMode.SamPositivePoint);
        ToolBtn("SAM - (Excluir)", CutToolMode.SamNegativePoint);

        cutPromptReadoutLabel = new Label { Text = "Caixa: nenhuma · Pontos SAM: +0 / -0", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        cutPromptReadoutLabel.AddThemeFontSizeOverride("font_size", 14);
        cutPromptReadoutLabel.AddThemeColorOverride("font_color", IAPunkTheme.Cyan);
        left.AddChild(cutPromptReadoutLabel);

        var btnClearPrompts = new Button { Text = "Limpar Pontos / Caixa", CustomMinimumSize = new(0, 36) };
        btnClearPrompts.AddThemeFontSizeOverride("font_size", 14);
        btnClearPrompts.Pressed += () =>
        {
            cutCanvas.ActiveBox = null;
            cutCanvas.SamPoints.Clear();
            cutCanvas.PreviewIslands.Clear();
            cutCanvas.RefreshOverlay();
            UpdateCutPromptReadout();
        };
        left.AddChild(btnClearPrompts);

        left.AddChild(new HSeparator());
        left.AddChild(SectionHeader("SAM 3.1 (MULTI-INSTÂNCIA GPU)"));
        samPromptEdit = new LineEdit { PlaceholderText = "Ex: metal frame, building, tree", CustomMinimumSize = new(0, 38) };
        samPromptEdit.AddThemeFontSizeOverride("font_size", 15);
        left.AddChild(samPromptEdit);

        samAllInstancesCheck = new CheckBox { Text = "Separar todas as instâncias", ButtonPressed = true, CustomMinimumSize = new(0, 34) };
        samAllInstancesCheck.AddThemeFontSizeOverride("font_size", 15);
        left.AddChild(samAllInstancesCheck);

        var thrRow = new HBoxContainer();
        thrRow.AddThemeConstantOverride("separation", 8);
        left.AddChild(thrRow);
        var thrLbl = new Label { Text = "Confiança:" };
        thrLbl.AddThemeFontSizeOverride("font_size", 15);
        thrRow.AddChild(thrLbl);
        samThresholdSlider = new HSlider { MinValue = 0.20, MaxValue = 0.85, Step = 0.05, Value = 0.45, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 30) };
        thrRow.AddChild(samThresholdSlider);
        samThresholdVal = new Label { Text = "45%", CustomMinimumSize = new(46, 0), HorizontalAlignment = HorizontalAlignment.Right };
        samThresholdVal.AddThemeFontSizeOverride("font_size", 15);
        samThresholdSlider.ValueChanged += v => samThresholdVal.Text = $"{MathF.Round((float)v * 100f)}%";
        thrRow.AddChild(samThresholdVal);

        var samBtnRow = new HBoxContainer();
        samBtnRow.AddThemeConstantOverride("separation", 8);
        left.AddChild(samBtnRow);
        samRunBtn = IAPunkWorkshopTheme.Emphasize(new Button { Name = "RunSam31Btn", Text = "Rodar SAM 3.1", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 44) }, IAPunkTile.Clash);
        samRunBtn.AddThemeFontSizeOverride("font_size", 16);
        samRunBtn.Pressed += () => _ = RunSam31CutAsync();
        samBtnRow.AddChild(samRunBtn);

        samCancelBtn = new Button { Text = "Cancelar", Disabled = true, CustomMinimumSize = new(96, 44) };
        samCancelBtn.AddThemeFontSizeOverride("font_size", 15);
        samCancelBtn.Pressed += CancelSam;
        samBtnRow.AddChild(samCancelBtn);

        samStatusLabel = new Label { Text = "SAM 3.1 pronto (ou use Corte Rápido sem GPU).", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        samStatusLabel.AddThemeFontSizeOverride("font_size", 14);
        samStatusLabel.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        left.AddChild(samStatusLabel);

        // Center: Cutting Canvas
        var centerPanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        centerPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Ink, IAPunkTheme.Steel, 2, 2));
        row.AddChild(centerPanel);

        cutCanvas = new ArtStudioPreviewCanvas { CuttingMode = true, CutTool = CutToolMode.QuickRect };
        cutCanvas.PromptsChanged += UpdateCutPromptReadout;
        cutCanvas.BoxCompleted += _ => UpdateCutPromptReadout();
        centerPanel.AddChild(cutCanvas);
        SetCutToolMode(CutToolMode.QuickRect);

        // Right: Shared Library Browser
        var rightPanel = new PanelContainer { CustomMinimumSize = new(340, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        rightPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 12));
        row.AddChild(rightPanel);

        var rightCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 8);
        rightPanel.AddChild(rightCol);

        rightCol.AddChild(SectionHeader("BIBLIOTECA COMPARTILHADA (KIT)"));
        libraryFilterOption = new OptionButton { CustomMinimumSize = new(0, 38) };
        libraryFilterOption.AddThemeFontSizeOverride("font_size", 15);
        libraryFilterOption.AddItem("Todas as categorias");
        foreach (var (_, lbl) in PieceCategories) libraryFilterOption.AddItem(lbl);
        libraryFilterOption.ItemSelected += _ => RefreshLibraryLists();
        rightCol.AddChild(libraryFilterOption);

        var libScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        rightCol.AddChild(libScroll);

        cutLibraryList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        cutLibraryList.AddThemeConstantOverride("separation", 8);
        libScroll.AddChild(cutLibraryList);

        var goComposeBtn = IAPunkWorkshopTheme.Emphasize(new Button { Text = "Ir para Montagem HUD →", CustomMinimumSize = new(0, 44) }, IAPunkTile.Clash);
        goComposeBtn.AddThemeFontSizeOverride("font_size", 16);
        goComposeBtn.Pressed += () => SwitchTab(compose: true);
        rightCol.AddChild(goComposeBtn);

        return row;
    }

    private Control BuildComposeWorkspace()
    {
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", 8);

        // Left: Kit Library + Procedural + Layer Stack
        var leftPanel = new PanelContainer { CustomMinimumSize = new(330, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        leftPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 12));
        row.AddChild(leftPanel);

        var leftCol = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        leftCol.AddThemeConstantOverride("separation", 8);
        leftPanel.AddChild(leftCol);

        leftCol.AddChild(SectionHeader("CAMADAS PROCEDURAIS"));
        var procGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        procGrid.AddThemeConstantOverride("h_separation", 6);
        procGrid.AddThemeConstantOverride("v_separation", 6);
        leftCol.AddChild(procGrid);

        var btnAddSvgRet = new Button { Text = "+ SVG Retícula", CustomMinimumSize = new(0, 38) };
        btnAddSvgRet.AddThemeFontSizeOverride("font_size", 14);
        btnAddSvgRet.Pressed += () => AddProceduralLayer("svg", HudLayerItem.DefaultSvgReticle, "SVG Retícula");
        procGrid.AddChild(btnAddSvgRet);

        var btnAddSvgPlate = new Button { Text = "+ SVG Placa", CustomMinimumSize = new(0, 38) };
        btnAddSvgPlate.AddThemeFontSizeOverride("font_size", 14);
        btnAddSvgPlate.Pressed += () => AddProceduralLayer("svg", HudLayerItem.DefaultSvgHazardPlate, "SVG Placa");
        procGrid.AddChild(btnAddSvgPlate);

        var btnAddGrad = new Button { Text = "+ Chapa Base", CustomMinimumSize = new(0, 38) };
        btnAddGrad.AddThemeFontSizeOverride("font_size", 14);
        btnAddGrad.Pressed += () => AddProceduralLayer("gradient_shape", "", "Chapa Chanfrada");
        procGrid.AddChild(btnAddGrad);

        var btnAddPixel = new Button { Text = "+ Selo Pixel", CustomMinimumSize = new(0, 38) };
        btnAddPixel.AddThemeFontSizeOverride("font_size", 14);
        btnAddPixel.Pressed += () => AddProceduralLayer("pixel_grid", "", "Selo Pixel");
        procGrid.AddChild(btnAddPixel);

        leftCol.AddChild(SectionHeader("ADICIONAR PEÇA DO KIT"));
        var kitScroll = new ScrollContainer { CustomMinimumSize = new(0, 210), SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftCol.AddChild(kitScroll);
        composeLibraryList = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        composeLibraryList.AddThemeConstantOverride("separation", 6);
        kitScroll.AddChild(composeLibraryList);

        leftCol.AddChild(SectionHeader("ORDEM DAS CAMADAS"));
        var layerScroll = new ScrollContainer { SizeFlagsVertical = SizeFlags.ExpandFill, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        leftCol.AddChild(layerScroll);
        layerListBox = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        layerListBox.AddThemeConstantOverride("separation", 6);
        layerScroll.AddChild(layerListBox);

        var orderRow = new HBoxContainer();
        orderRow.AddThemeConstantOverride("separation", 6);
        leftCol.AddChild(orderRow);
        void OrderBtn(string txt, Action act)
        {
            var b = new Button { Text = txt, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
            b.AddThemeFontSizeOverride("font_size", 14);
            b.Pressed += act;
            orderRow.AddChild(b);
        }
        OrderBtn("▲", () => MoveSelectedLayer(-1));
        OrderBtn("▼", () => MoveSelectedLayer(1));
        OrderBtn("FlipH", () => FlipSelected(h: true));
        OrderBtn("FlipV", () => FlipSelected(h: false));
        OrderBtn("Excluir", RemoveSelectedLayer);

        // Center: Composer Stage (clean full height — canvas presets live cleanly in header row 2)
        var stagePanel = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill };
        stagePanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Ink, IAPunkTheme.Steel, 2, 2));
        row.AddChild(stagePanel);

        composeCanvas = new ArtStudioPreviewCanvas { CuttingMode = false };
        stagePanel.AddChild(composeCanvas);

        stageViewportContainer = new SubViewportContainer
        {
            Position = Vector2.Zero,
            Size = new Vector2(document.Width, document.Height),
            MouseFilter = MouseFilterEnum.Ignore
        };
        stageViewport = new SubViewport
        {
            Size = new Vector2I(document.Width, document.Height),
            TransparentBg = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Always,
            RenderTargetClearMode = SubViewport.ClearMode.Always
        };
        stageLayersRoot = new Control { Size = new Vector2(document.Width, document.Height) };
        stageViewport.AddChild(stageLayersRoot);
        stageViewportContainer.AddChild(stageViewport);
        composeCanvas.ContentRoot.AddChild(stageViewportContainer);

        stageOverlay = new ComposeOverlayDraw(this) { MouseFilter = MouseFilterEnum.Ignore };
        stageOverlay.Size = new Vector2(document.Width, document.Height);
        composeCanvas.ContentRoot.AddChild(stageOverlay);

        composeCanvas.ComposerPointerDown += OnStagePointerDown;
        composeCanvas.ComposerPointerDrag += OnStagePointerDrag;
        composeCanvas.ComposerPointerUp += () => draggingLayer = false;

        // Right: Transform + Code Editor + Art Director Filter Panel
        var rightPanel = new PanelContainer { CustomMinimumSize = new(405, 0), SizeFlagsVertical = SizeFlags.ExpandFill };
        rightPanel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.PlateDark, IAPunkTheme.Steel, 12, 12));
        row.AddChild(rightPanel);

        var rightScroll = new ScrollContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        rightPanel.AddChild(rightScroll);

        var right = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 8);
        rightScroll.AddChild(right);

        right.AddChild(SectionHeader("TRANSFORM DA CAMADA"));
        var trGrid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        trGrid.AddThemeConstantOverride("h_separation", 8);
        trGrid.AddThemeConstantOverride("v_separation", 6);
        right.AddChild(trGrid);

        SpinBox Spin(string lbl, double min, double max, double step, Action<float> onChange)
        {
            var box = new VBoxContainer();
            var l = new Label { Text = lbl };
            l.AddThemeFontSizeOverride("font_size", 14);
            box.AddChild(l);
            var s = new SpinBox { MinValue = min, MaxValue = max, Step = step, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 36) };
            s.ValueChanged += v => { if (!updatingUi) onChange((float)v); };
            box.AddChild(s);
            trGrid.AddChild(box);
            return s;
        }
        posXSpin = Spin("X", -1024, 3072, 1, v => UpdateSelectedTransform(l => l.X = v));
        posYSpin = Spin("Y", -1024, 3072, 1, v => UpdateSelectedTransform(l => l.Y = v));
        scaleSpin = Spin("Escala", 0.05, 8.0, 0.05, v => UpdateSelectedTransform(l => { l.ScaleX = v; l.ScaleY = v; }));
        rotSpin = Spin("Rotação°", -180, 180, 1, v => UpdateSelectedTransform(l => l.RotationDeg = v));
        opacitySpin = Spin("Opacidade", 0.0, 1.0, 0.05, v => UpdateSelectedTransform(l => l.Opacity = v));

        var fitBtnsRow = new HBoxContainer();
        fitBtnsRow.AddThemeConstantOverride("separation", 6);
        right.AddChild(fitBtnsRow);
        var btnFitPiece = new Button { Text = "Ajustar ao Canvas", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        btnFitPiece.AddThemeFontSizeOverride("font_size", 14);
        btnFitPiece.Pressed += FitSelectedLayerToCanvas;
        fitBtnsRow.AddChild(btnFitPiece);
        var btnResizeCanvasToPiece = new Button { Text = "Canvas = Peça 1:1", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        btnResizeCanvasToPiece.AddThemeFontSizeOverride("font_size", 14);
        btnResizeCanvasToPiece.Pressed += ResizeCanvasToSelectedLayer;
        fitBtnsRow.AddChild(btnResizeCanvasToPiece);

        // Conditional Code/Procedural Inspector
        proceduralEditorBox = new VBoxContainer { Visible = false };
        proceduralEditorBox.AddThemeConstantOverride("separation", 6);
        right.AddChild(proceduralEditorBox);
        proceduralEditorBox.AddChild(SectionHeader("CÓDIGO DA CAMADA (SVG / PIXEL)"));

        var codeScaleRow = new HBoxContainer();
        codeScaleRow.AddThemeConstantOverride("separation", 6);
        var csLbl = new Label { Text = "Escala:", VerticalAlignment = VerticalAlignment.Center };
        csLbl.AddThemeFontSizeOverride("font_size", 14);
        codeScaleRow.AddChild(csLbl);
        codeScaleSpin = new SpinBox { MinValue = 0.5, MaxValue = 24, Step = 0.5, Value = 2, CustomMinimumSize = new(96, 36) };
        codeScaleRow.AddChild(codeScaleSpin);
        applyCodeBtn = new Button { Text = "Aplicar Código", SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        applyCodeBtn.AddThemeFontSizeOverride("font_size", 14);
        applyCodeBtn.Pressed += ApplyProceduralCodeEdit;
        codeScaleRow.AddChild(applyCodeBtn);
        proceduralEditorBox.AddChild(codeScaleRow);

        codeTextEdit = new TextEdit { CustomMinimumSize = new(0, 140) };
        codeTextEdit.AddThemeFontSizeOverride("font_size", 14);
        proceduralEditorBox.AddChild(codeTextEdit);

        codeStatusLabel = new Label { Text = "", AutowrapMode = TextServer.AutowrapMode.WordSmart };
        codeStatusLabel.AddThemeFontSizeOverride("font_size", 13);
        proceduralEditorBox.AddChild(codeStatusLabel);

        right.AddChild(new HSeparator());
        var scopeRow = new HBoxContainer();
        scopeRow.AddThemeConstantOverride("separation", 6);
        right.AddChild(scopeRow);
        filterScopePieceBtn = new Button { Text = "Filtro da Peça", ToggleMode = true, ButtonPressed = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        filterScopePieceBtn.AddThemeFontSizeOverride("font_size", 14);
        filterScopeGlobalBtn = new Button { Text = "Filtro Global Frame", ToggleMode = true, SizeFlagsHorizontal = SizeFlags.ExpandFill, CustomMinimumSize = new(0, 38) };
        filterScopeGlobalBtn.AddThemeFontSizeOverride("font_size", 14);
        filterScopePieceBtn.Pressed += () => SetFilterScope(global: false);
        filterScopeGlobalBtn.Pressed += () => SetFilterScope(global: true);
        scopeRow.AddChild(filterScopePieceBtn);
        scopeRow.AddChild(filterScopeGlobalBtn);

        filterPanel = new ArtFilterPanel(catalog);
        filterPanel.Changed += OnFilterChanged;
        filterPanel.PresetApplied += OnArtPresetApplied;
        right.AddChild(filterPanel);

        return row;
    }

    private void SwitchTab(bool compose)
    {
        cutWorkspace.Visible = !compose;
        composeWorkspace.Visible = compose;
        cutSourceBar.Visible = !compose;
        composePresetBar.Visible = compose;
        tabCutBtn.ButtonPressed = !compose;
        tabComposeBtn.ButtonPressed = compose;
        if (compose)
        {
            composeCanvas.SetStageSize(document.Width, document.Height, refit: true);
            RebuildComposerStage();
        }
        else
        {
            cutCanvas.FitToView();
        }
    }

    private void TryLoadSourceFromRes(string resPath, string label)
    {
        string disk = ProjectSettings.GlobalizePath(resPath);
        if (!File.Exists(disk))
        {
            Say($"Arquivo não encontrado: {resPath}");
            return;
        }
        LoadSourceFile(disk, label);
    }

    private void LoadSourceFile(string diskPath, string label)
    {
        var img = Image.LoadFromFile(diskPath);
        if (img is null || img.IsEmpty())
        {
            Say($"Não foi possível abrir PNG: {label}");
            return;
        }
        if (img.GetFormat() != Image.Format.Rgba8) img.Convert(Image.Format.Rgba8);

        loadedSourceImage?.Dispose();
        loadedSourceImage = img;
        loadedSourceLabel = label;
        loadedSourceTexture = ImageTexture.CreateFromImage(img);
        cutCanvas.SetSourceImage(loadedSourceTexture, img.GetWidth(), img.GetHeight());
        Say($"Imagem carregada: {label} ({img.GetWidth()}×{img.GetHeight()})");
    }

    private void OpenPngFileDialog()
    {
        NativeFilePicker.Open(
            this,
            FileDialog.FileModeEnum.OpenFile,
            "Abrir imagem PNG / Sprite Kit",
            ["*.png,*.jpg,*.jpeg,*.webp,*.bmp ; Imagens (PNG, JPG, WEBP, BMP)"],
            files =>
            {
                if (files.Length > 0)
                    LoadSourceFile(files[0], Path.GetFileName(files[0]));
            },
            scope: "art_kit_packs",
            forceInitialDir: ArtKitStore.DefaultKitPackDir);
    }

    private string SelectedPieceCategory()
    {
        int idx = cutCategoryOption.Selected;
        return idx >= 0 && idx < PieceCategories.Length ? PieceCategories[idx].Key : "hud_border";
    }

    private void RunAutoSlice()
    {
        if (loadedSourceImage is null) { Say("Carregue uma imagem primeiro."); return; }
        string baseName = string.IsNullOrWhiteSpace(cutNameEdit.Text) ? Path.GetFileNameWithoutExtension(loadedSourceLabel) : cutNameEdit.Text.Trim();
        var created = ArtKitStore.AutoSliceIslands(
            loadedSourceImage,
            baseName,
            SelectedPieceCategory(),
            loadedSourceLabel,
            customDir: customLibraryDir);

        cutCanvas.PreviewIslands.Clear();
        cutCanvas.PreviewIslands.AddRange(created.Select(c => c.SourceRect));
        cutCanvas.RefreshOverlay();
        library = ArtKitStore.LoadLibrary(customLibraryDir);
        RefreshLibraryLists();
        Say($"Corte rápido extraiu {created.Count} peça(s) para a Biblioteca Kit.");
    }

    private void SetCutToolMode(CutToolMode mode, string? label = null)
    {
        cutCanvas.CutTool = mode;
        foreach (var (m, btn) in cutModeButtons)
        {
            btn.ButtonPressed = m == mode;
            if (m == mode)
                btn.AddThemeStyleboxOverride("normal", IAPunkTheme.Flat(IAPunkTheme.PlateSteel, IAPunkTheme.Hazard, 6, 4));
            else
                btn.RemoveThemeStyleboxOverride("normal");
        }
        if (!string.IsNullOrEmpty(label))
            Say($"Ferramenta ativa: {label}");
    }

    private void UpdateCutPromptReadout()
    {
        string boxTxt = cutCanvas.ActiveBox is { } b
            ? $"{b.Position.X},{b.Position.Y} ({b.Size.X}×{b.Size.Y})"
            : "nenhuma";
        int pos = cutCanvas.SamPoints.Count(p => p.Positive);
        int neg = cutCanvas.SamPoints.Count(p => !p.Positive);
        cutPromptReadoutLabel.Text = $"Caixa: {boxTxt} · Pontos SAM: +{pos} / -{neg}";
    }

    private void CropActiveBox()
    {
        if (loadedSourceImage is null) { Say("Carregue uma imagem primeiro."); return; }
        if (cutCanvas.ActiveBox is not { } box)
        {
            Say("Desenhe um retângulo no canvas com o modo Caixa Rápida antes de cortar.");
            return;
        }
        string name = string.IsNullOrWhiteSpace(cutNameEdit.Text) ? "recorte" : cutNameEdit.Text.Trim();
        var entry = ArtKitStore.SaveCroppedPiece(
            loadedSourceImage,
            box,
            name,
            SelectedPieceCategory(),
            loadedSourceLabel,
            "rect",
            customLibraryDir);

        library = ArtKitStore.LoadLibrary(customLibraryDir);
        RefreshLibraryLists();
        Say($"Peça '{entry.Name}' ({entry.Width}×{entry.Height}) salva na Biblioteca Kit.");
    }

    private async Task RunSam31CutAsync()
    {
        if (loadedSourceImage is null) { Say("Carregue uma imagem primeiro."); return; }
        if (samCts is not null) { Say("SAM 3.1 já está em execução."); return; }

        samCts = new CancellationTokenSource();
        samRunBtn.Disabled = true;
        samCancelBtn.Disabled = false;
        samStatusLabel.Text = "Iniciando worker SAM 3.1...";
        try
        {
            var created = await ArtKitStore.RunSam31Async(
                ProjectRoot,
                loadedSourceImage,
                loadedSourceLabel,
                SelectedPieceCategory(),
                samPromptEdit.Text,
                cutCanvas.SamPoints.ToList(),
                cutCanvas.ActiveBox,
                samAllInstancesCheck.ButtonPressed,
                (float)samThresholdSlider.Value,
                stage => Callable.From(() =>
                {
                    if (IsInstanceValid(samStatusLabel))
                        samStatusLabel.Text = stage;
                }).CallDeferred(),
                samCts.Token,
                customLibraryDir);

            library = ArtKitStore.LoadLibrary(customLibraryDir);
            RefreshLibraryLists();
            samStatusLabel.Text = $"SAM 3.1 concluído: {created.Count} peça(s) extraída(s).";
            Say(samStatusLabel.Text);
        }
        catch (OperationCanceledException)
        {
            samStatusLabel.Text = "SAM 3.1 cancelado.";
        }
        catch (Exception ex)
        {
            samStatusLabel.Text = $"Erro SAM 3.1: {ex.Message}";
            Say(samStatusLabel.Text);
        }
        finally
        {
            samCts?.Dispose();
            samCts = null;
            if (IsInstanceValid(samRunBtn)) samRunBtn.Disabled = false;
            if (IsInstanceValid(samCancelBtn)) samCancelBtn.Disabled = true;
        }
    }

    private void CancelSam()
    {
        try { samCts?.Cancel(); } catch { }
    }

    private void RefreshLibraryLists()
    {
        foreach (var box in new[] { cutLibraryList, composeLibraryList })
            foreach (Node child in box.GetChildren()) { box.RemoveChild(child); child.QueueFree(); }

        int filterIdx = libraryFilterOption.Selected;
        string? filterCat = filterIdx > 0 && filterIdx - 1 < PieceCategories.Length
            ? PieceCategories[filterIdx - 1].Key
            : null;

        foreach (var piece in library.Pieces)
        {
            if (filterCat is not null && !string.Equals(piece.Category, filterCat, StringComparison.OrdinalIgnoreCase))
                continue;

            var tex = ResolvePieceTexture(piece);
            cutLibraryList.AddChild(BuildPieceCard(piece, tex, allowDelete: true));
            composeLibraryList.AddChild(BuildPieceCard(piece, tex, allowDelete: false));
        }

        if (library.Pieces.Count == 0)
        {
            var empty = new Label { Text = "Nenhuma peça na biblioteca ainda.\nUse Auto-Separar Ilhas ou SAM 3.1.", AutowrapMode = TextServer.AutowrapMode.WordSmart };
            empty.AddThemeFontSizeOverride("font_size", 12);
            cutLibraryList.AddChild(empty);
        }
    }

    private Control BuildPieceCard(KitPieceEntry piece, Texture2D? tex, bool allowDelete)
    {
        var panel = new PanelContainer();
        panel.AddThemeStyleboxOverride("panel", IAPunkTheme.Flat(IAPunkTheme.Well, IAPunkTheme.Steel, 8, 6));

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        panel.AddChild(row);

        var thumb = new TextureRect
        {
            Texture = tex,
            CustomMinimumSize = new(60, 46),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered
        };
        row.AddChild(thumb);

        var info = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var nLbl = new Label { Text = piece.Name, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis };
        nLbl.AddThemeFontSizeOverride("font_size", 14);
        var dLbl = new Label { Text = $"{piece.Width}×{piece.Height} · {piece.Category}" };
        dLbl.AddThemeFontSizeOverride("font_size", 12);
        dLbl.AddThemeColorOverride("font_color", IAPunkTheme.Muted);
        info.AddChild(nLbl);
        info.AddChild(dLbl);
        row.AddChild(info);

        var addBtn = new Button { Text = "+", CustomMinimumSize = new(38, 38), TooltipText = "Adicionar à montagem" };
        addBtn.AddThemeFontSizeOverride("font_size", 18);
        addBtn.Pressed += () => AddPieceToHud(piece);
        row.AddChild(addBtn);

        if (allowDelete)
        {
            var delBtn = new Button { Text = "×", CustomMinimumSize = new(36, 38), TooltipText = "Excluir peça" };
            delBtn.AddThemeFontSizeOverride("font_size", 18);
            delBtn.Pressed += () =>
            {
                ArtKitStore.DeletePiece(piece.Id, customLibraryDir);
                pieceTextures.Remove(piece.Id);
                library = ArtKitStore.LoadLibrary(customLibraryDir);
                RefreshLibraryLists();
            };
            row.AddChild(delBtn);
        }

        return panel;
    }

    private Texture2D? ResolvePieceTexture(KitPieceEntry piece)
    {
        if (pieceTextures.TryGetValue(piece.Id, out var cached)) return cached;
        var tex = ArtKitStore.LoadPieceTexture(piece, customLibraryDir);
        if (tex is not null) pieceTextures[piece.Id] = tex;
        return tex;
    }

    internal void AddPieceToHud(KitPieceEntry piece)
    {
        float availW = MathF.Max(32f, document.Width - 24f);
        float availH = MathF.Max(32f, document.Height - 24f);
        float fit = MathF.Min(1f, MathF.Min(availW / Math.Max(1, piece.Width), availH / Math.Max(1, piece.Height)));
        float drawW = piece.Width * fit;
        float drawH = piece.Height * fit;
        var item = new HudLayerItem
        {
            Name = piece.Name,
            Kind = "piece",
            KitPieceId = piece.Id,
            X = MathF.Round((document.Width - drawW) * 0.5f),
            Y = MathF.Round((document.Height - drawH) * 0.5f),
            ScaleX = fit,
            ScaleY = fit
        };
        document.Layers.Add(item);
        selectedLayerIndex = document.Layers.Count - 1;
        if (!composeWorkspace.Visible) SwitchTab(compose: true);
        else RebuildComposerStage();
    }

    private void FitSelectedLayerToCanvas()
    {
        if (SelectedLayer is not { } l) return;
        var tex = ResolveLayerTexture(l, out _);
        if (tex is null) return;
        Vector2 baseSz = tex.GetSize();
        float availW = MathF.Max(32f, document.Width - 24f);
        float availH = MathF.Max(32f, document.Height - 24f);
        float fit = MathF.Min(1f, MathF.Min(availW / MathF.Max(1f, baseSz.X), availH / MathF.Max(1f, baseSz.Y)));
        l.ScaleX = fit;
        l.ScaleY = fit;
        l.X = MathF.Round((document.Width - baseSz.X * fit) * 0.5f);
        l.Y = MathF.Round((document.Height - baseSz.Y * fit) * 0.5f);
        RebuildComposerStage();
    }

    private void ResizeCanvasToSelectedLayer()
    {
        if (SelectedLayer is not { } l) return;
        var tex = ResolveLayerTexture(l, out _);
        if (tex is null) return;
        Vector2 baseSz = tex.GetSize();
        int targetW = Math.Clamp((int)MathF.Ceiling(baseSz.X) + 24, 64, 4096);
        int targetH = Math.Clamp((int)MathF.Ceiling(baseSz.Y) + 24, 64, 4096);
        l.ScaleX = 1f;
        l.ScaleY = 1f;
        l.X = 12f;
        l.Y = 12f;
        SetCanvasSize(targetW, targetH);
    }

    private void OnArtPresetApplied(ArtStylePreset preset)
    {
        document.ArtCategory = preset.Category;
        for (int i = 0; i < ArtCategories.Length; i++)
        {
            if (string.Equals(ArtCategories[i].Key, preset.Category, StringComparison.OrdinalIgnoreCase))
            {
                hudArtCategoryOption.Select(i);
                break;
            }
        }
    }

    private void AddProceduralLayer(string kind, string svgXml, string title)
    {
        var item = new HudLayerItem
        {
            Name = title,
            Kind = kind,
            X = 60,
            Y = 30
        };
        if (kind == "svg" && !string.IsNullOrEmpty(svgXml))
            item.SvgContent = svgXml;
        document.Layers.Add(item);
        selectedLayerIndex = document.Layers.Count - 1;
        RebuildComposerStage();
    }

    private void SetCanvasSize(int w, int h)
    {
        document.Width = w;
        document.Height = h;
        document.NineSlice = new(Math.Min(36, w / 5), Math.Min(28, h / 5), Math.Min(36, w / 5), Math.Min(28, h / 5));
        composeCanvas.SetStageSize(w, h, refit: true);
        RebuildComposerStage();
    }

    private void RebuildComposerStage()
    {
        stageViewport.Size = new Vector2I(document.Width, document.Height);
        stageViewportContainer.Size = new Vector2(document.Width, document.Height);
        stageLayersRoot.Size = new Vector2(document.Width, document.Height);
        stageOverlay.Size = new Vector2(document.Width, document.Height);

        stageViewportContainer.Material = document.GlobalFilter.IsNeutral()
            ? null
            : ArtFilterShader.CreateMaterial(document.GlobalFilter);

        foreach (Node child in stageLayersRoot.GetChildren())
        {
            stageLayersRoot.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var layer in document.Layers)
        {
            if (!layer.Visible) continue;
            var tex = ResolveLayerTexture(layer, out _);
            if (tex is null) continue;

            Vector2 baseSize = tex.GetSize();
            var tr = new TextureRect
            {
                Texture = tex,
                Position = new Vector2(layer.X, layer.Y),
                Size = baseSize,
                Scale = new Vector2(layer.ScaleX, layer.ScaleY),
                RotationDegrees = layer.RotationDeg,
                FlipH = layer.FlipH,
                FlipV = layer.FlipV,
                Modulate = new Color(1, 1, 1, Math.Clamp(layer.Opacity, 0f, 1f)),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore
            };
            if (!layer.Filter.IsNeutral())
                tr.Material = ArtFilterShader.CreateMaterial(layer.Filter);

            stageLayersRoot.AddChild(tr);
        }

        RefreshLayerListUi();
        SyncTransformAndProceduralEditors();
        SyncFilterPanelSelection();
        stageOverlay.QueueRedraw();
    }

    private Texture2D? ResolveLayerTexture(HudLayerItem layer, out string err)
    {
        err = "";
        switch (layer.Kind)
        {
            case "piece":
                var entry = library.Pieces.FirstOrDefault(p => p.Id == layer.KitPieceId);
                return entry is null ? null : ResolvePieceTexture(entry);
            case "svg":
                return ArtFilterShader.TryRenderSvgTexture(layer.SvgContent, layer.SvgScale, out err);
            case "gradient_shape":
                return ArtFilterShader.RenderGradientShapeTexture(layer);
            case "pixel_grid":
                return ArtFilterShader.RenderPixelGridTexture(layer);
            default:
                return null;
        }
    }

    private void RefreshLayerListUi()
    {
        foreach (Node child in layerListBox.GetChildren()) { layerListBox.RemoveChild(child); child.QueueFree(); }
        for (int i = document.Layers.Count - 1; i >= 0; i--)
        {
            int idx = i;
            var layer = document.Layers[idx];
            bool selected = idx == selectedLayerIndex;

            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 4);

            var visBtn = new Button { Text = layer.Visible ? "●" : "○", CustomMinimumSize = new(36, 36) };
            visBtn.AddThemeFontSizeOverride("font_size", 16);
            visBtn.Pressed += () => { layer.Visible = !layer.Visible; RebuildComposerStage(); };
            row.AddChild(visBtn);

            var selBtn = new Button
            {
                Text = $"[{layer.Kind}] {layer.Name}",
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                Alignment = HorizontalAlignment.Left,
                CustomMinimumSize = new(0, 36)
            };
            selBtn.AddThemeFontSizeOverride("font_size", 14);
            if (selected)
                selBtn.AddThemeStyleboxOverride("normal", IAPunkTheme.Flat(IAPunkTheme.PlateSteel, IAPunkTheme.Hazard, 6, 3));
            selBtn.Pressed += () =>
            {
                selectedLayerIndex = idx;
                RefreshLayerListUi();
                SyncTransformAndProceduralEditors();
                SyncFilterPanelSelection();
                stageOverlay.QueueRedraw();
            };
            row.AddChild(selBtn);
            layerListBox.AddChild(row);
        }
    }

    private HudLayerItem? SelectedLayer =>
        selectedLayerIndex >= 0 && selectedLayerIndex < document.Layers.Count
            ? document.Layers[selectedLayerIndex]
            : null;

    private void SyncTransformAndProceduralEditors()
    {
        updatingUi = true;
        try
        {
            if (SelectedLayer is { } l)
            {
                posXSpin.Value = l.X;
                posYSpin.Value = l.Y;
                scaleSpin.Value = l.ScaleX;
                rotSpin.Value = l.RotationDeg;
                opacitySpin.Value = l.Opacity;

                if (l.Kind == "svg")
                {
                    proceduralEditorBox.Visible = true;
                    codeScaleSpin.Value = l.SvgScale;
                    codeTextEdit.Text = l.SvgContent;
                    codeStatusLabel.Text = "Edite o XML <svg>...</svg> e clique em Aplicar Código.";
                }
                else if (l.Kind == "pixel_grid")
                {
                    proceduralEditorBox.Visible = true;
                    codeScaleSpin.Value = l.PixelSize;
                    codeTextEdit.Text = ArtFilterShader.FormatPixelGridText(l);
                    codeStatusLabel.Text = "Paleta (K=#111318) acima de '---' e matriz de pixels abaixo.";
                }
                else
                {
                    proceduralEditorBox.Visible = false;
                }
            }
            else
            {
                proceduralEditorBox.Visible = false;
            }
        }
        finally { updatingUi = false; }
    }

    private void ApplyProceduralCodeEdit()
    {
        if (SelectedLayer is not { } l) return;
        if (l.Kind == "svg")
        {
            var tex = ArtFilterShader.TryRenderSvgTexture(codeTextEdit.Text, (float)codeScaleSpin.Value, out string err);
            if (tex is null) { codeStatusLabel.Text = err; return; }
            l.SvgContent = codeTextEdit.Text;
            l.SvgScale = (float)codeScaleSpin.Value;
            codeStatusLabel.Text = $"SVG atualizado ({tex.GetWidth()}×{tex.GetHeight()}).";
            RebuildComposerStage();
        }
        else if (l.Kind == "pixel_grid")
        {
            if (!ArtFilterShader.TryParsePixelGridText(codeTextEdit.Text, out var pal, out var rows, out string err))
            {
                codeStatusLabel.Text = err;
                return;
            }
            l.PixelPalette = pal;
            l.PixelRows = rows;
            l.PixelSize = Math.Clamp((int)MathF.Round((float)codeScaleSpin.Value), 1, 64);
            codeStatusLabel.Text = "Grade de pixels atualizada.";
            RebuildComposerStage();
        }
    }

    private void UpdateSelectedTransform(Action<HudLayerItem> mutate)
    {
        if (SelectedLayer is not { } l) return;
        mutate(l);
        RebuildComposerStage();
    }

    private void MoveSelectedLayer(int delta)
    {
        if (SelectedLayer is null) return;
        int target = selectedLayerIndex + delta;
        if (target < 0 || target >= document.Layers.Count) return;
        (document.Layers[selectedLayerIndex], document.Layers[target]) = (document.Layers[target], document.Layers[selectedLayerIndex]);
        selectedLayerIndex = target;
        RebuildComposerStage();
    }

    private void FlipSelected(bool h)
    {
        if (SelectedLayer is not { } l) return;
        if (h) l.FlipH = !l.FlipH;
        else l.FlipV = !l.FlipV;
        RebuildComposerStage();
    }

    private void RemoveSelectedLayer()
    {
        if (SelectedLayer is null) return;
        document.Layers.RemoveAt(selectedLayerIndex);
        selectedLayerIndex = Math.Min(selectedLayerIndex, document.Layers.Count - 1);
        RebuildComposerStage();
    }

    private void SetFilterScope(bool global)
    {
        editGlobalFilter = global;
        filterScopePieceBtn.ButtonPressed = !global;
        filterScopeGlobalBtn.ButtonPressed = global;
        SyncFilterPanelSelection();
    }

    private void SyncFilterPanelSelection()
    {
        if (editGlobalFilter || SelectedLayer is null)
            filterPanel.LoadSettings(document.GlobalFilter, document.ArtCategory);
        else
            filterPanel.LoadSettings(SelectedLayer.Filter, document.ArtCategory);
    }

    private void OnFilterChanged(ArtFilterSettings next)
    {
        if (editGlobalFilter || SelectedLayer is null)
            document.GlobalFilter = next.Clone();
        else
            SelectedLayer.Filter = next.Clone();
        RebuildComposerStage();
    }

    private void OnStagePointerDown(Vector2 canvasPos)
    {
        for (int i = document.Layers.Count - 1; i >= 0; i--)
        {
            var l = document.Layers[i];
            if (!l.Visible) continue;
            var rect = LayerBounds(l);
            if (rect.HasPoint(canvasPos))
            {
                selectedLayerIndex = i;
                draggingLayer = true;
                dragOffset = canvasPos - new Vector2(l.X, l.Y);
                RefreshLayerListUi();
                SyncTransformAndProceduralEditors();
                SyncFilterPanelSelection();
                stageOverlay.QueueRedraw();
                return;
            }
        }
    }

    private void OnStagePointerDrag(Vector2 canvasPos)
    {
        if (!draggingLayer || SelectedLayer is not { } l) return;
        l.X = MathF.Round(canvasPos.X - dragOffset.X);
        l.Y = MathF.Round(canvasPos.Y - dragOffset.Y);
        RebuildComposerStage();
    }

    private Rect2 LayerBounds(HudLayerItem layer)
    {
        var tex = ResolveLayerTexture(layer, out _);
        Vector2 sz = tex is null ? new Vector2(80, 80) : tex.GetSize() * new Vector2(MathF.Abs(layer.ScaleX), MathF.Abs(layer.ScaleY));
        return new Rect2(layer.X, layer.Y, sz.X, sz.Y);
    }

    private void SaveHudProject()
    {
        string dir = ArtKitStore.HudProjectsDir;
        Directory.CreateDirectory(dir);
        string slug = ArtFilterShader.ToSafeSlug(document.Name);
        string path = Path.Combine(dir, slug + ".hud.json");
        File.WriteAllText(path, document.ToJson());
        Say($"Projeto HUD salvo em {path}");
    }

    private async Task<string> ExportHudAsync(string? explicitOutPng = null)
    {
        string dir = explicitOutPng is null ? ArtKitStore.HudProjectsDir : Path.GetDirectoryName(explicitOutPng)!;
        Directory.CreateDirectory(dir);
        string slug = ArtFilterShader.ToSafeSlug(document.Name);
        string pngPath = explicitOutPng ?? Path.Combine(dir, slug + ".png");

        using var baked = await ArtFilterShader.BakeCanvasToImageAsync(
            this,
            document.Width,
            document.Height,
            root =>
            {
                foreach (var layer in document.Layers)
                {
                    if (!layer.Visible) continue;
                    var tex = ResolveLayerTexture(layer, out _);
                    if (tex is null) continue;
                    Vector2 baseSize = tex.GetSize();
                    var tr = new TextureRect
                    {
                        Texture = tex,
                        Position = new Vector2(layer.X, layer.Y),
                        Size = baseSize,
                        Scale = new Vector2(layer.ScaleX, layer.ScaleY),
                        RotationDegrees = layer.RotationDeg,
                        FlipH = layer.FlipH,
                        FlipV = layer.FlipV,
                        Modulate = new Color(1, 1, 1, Math.Clamp(layer.Opacity, 0f, 1f)),
                        ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                        StretchMode = TextureRect.StretchModeEnum.Scale
                    };
                    if (!layer.Filter.IsNeutral())
                        tr.Material = ArtFilterShader.CreateMaterial(layer.Filter);
                    root.AddChild(tr);
                }
            },
            document.GlobalFilter);

        var err = baked.SavePng(pngPath);
        if (err != Error.Ok) throw new IOException($"Falha ao exportar PNG: {err}");

        File.WriteAllText(Path.ChangeExtension(pngPath, ".hud.json"), document.ToJson());
        Say($"HUD exportado: {pngPath}");
        return pngPath;
    }

    private void Say(string msg) => statusLabel.Text = msg;

    private static Label SectionHeader(string text)
    {
        var l = new Label { Text = text };
        l.AddThemeFontSizeOverride("font_size", 15);
        l.AddThemeColorOverride("font_color", IAPunkTheme.Hazard);
        return l;
    }

    private sealed partial class ComposeOverlayDraw(HudKitStudioView owner) : Control
    {
        public override void _Draw()
        {
            var doc = owner.document;
            if (owner.showNineSliceCheck.ButtonPressed)
            {
                Color gCol = new(IAPunkTheme.Cyan.R, IAPunkTheme.Cyan.G, IAPunkTheme.Cyan.B, 0.5f);
                var m = doc.NineSlice;
                DrawLine(new(m.Left, 0), new(m.Left, doc.Height), gCol, 1.5f);
                DrawLine(new(doc.Width - m.Right, 0), new(doc.Width - m.Right, doc.Height), gCol, 1.5f);
                DrawLine(new(0, m.Top), new(doc.Width, m.Top), gCol, 1.5f);
                DrawLine(new(0, doc.Height - m.Bottom), new(doc.Width, doc.Height - m.Bottom), gCol, 1.5f);
            }
            if (owner.SelectedLayer is { } sel)
                DrawRect(owner.LayerBounds(sel), IAPunkTheme.Hazard, false, 2.5f);
        }
    }
}
